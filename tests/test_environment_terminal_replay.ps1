param(
    [switch]$TestOriginalDrop,
    [ValidateSet('None', 'Supersession', 'Capacity')][string]$Mutation = 'None',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root ('build/environment-terminal-replay-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$extractor = Join-Path $root 'tools/extract_product_members.ps1'
$manifest = foreach ($file in @((Join-Path $root 'src/EtgMultiplayerEnvironment.cs'),
        (Join-Path $root 'src/EtgMultiplayerEnvironmentColumns.cs'),
        (Join-Path $PSScriptRoot 'EnvironmentTerminalReplayTests.cs'), $PSCommandPath, $extractor)) {
    $snapshot = Join-Path $inputs (Split-Path $file -Leaf)
    Copy-Item -LiteralPath $file -Destination $snapshot
    [ordered]@{ path = $file; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnvironment.cs'))
$start = $source.IndexOf('        private bool EnvironmentReplayAllowed()')
$end = $source.IndexOf('        private bool EnvironmentScanAllowed()', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Replay source boundaries missing' }
$methods = $source.Substring($start, $end - $start)
$handlerStart = $source.IndexOf('        private void HandleEnvironmentState(byte[] packet)')
$handlerEnd = $source.IndexOf('        private bool TryReplayEnvironmentState(byte[] packet,', $handlerStart)
if ($handlerStart -lt 0 -or $handlerEnd -le $handlerStart) { throw 'Handler source boundaries missing' }
$methods += $source.Substring($handlerStart, $handlerEnd - $handlerStart)
$dependencies = Join-Path $inputs 'ColumnReplayDependencies.cs'
& $extractor -Source $inputs -Out $dependencies -Members @{
    'EtgMultiplayerEnvironment.cs' = @('EnvironmentColumn', 'EnvironmentColumnCracked', 'environmentColumnRegressions',
        'EnvironmentReplaysPerFrame', 'EnvironmentReplayDrainPerFrame', 'ResetEnvironmentScanBudget')
    'EtgMultiplayerEnvironmentColumns.cs' = @('IsColumnTerminalStatus')
}
$dependencyTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText($dependencies))
$dependencyClass = @($dependencyTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($dependencyClass.Count -ne 1) { throw 'Missing unique column replay dependency class' }
$methods += ($dependencyClass[0].Members | ForEach-Object { $_.ToFullString() }) -join "`r`n"
$expectedFailure = 'FAIL: new HP replaces the earlier replay episode'
if ($Mutation -eq 'Supersession') {
    $needle = 'ClearPendingEnvironmentReplay(id);'
    if (-not $methods.Contains($needle)) { throw 'Supersession mutation target missing' }
    $methods = $methods.Replace($needle, '')
} elseif ($Mutation -eq 'Capacity') {
    $needle = '!pendingEnvironmentReplays.ContainsKey(id) && pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity'
    if (-not $methods.Contains($needle)) { throw 'Capacity mutation target missing' }
    $methods = $methods.Replace($needle, 'pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity')
    $expectedFailure = 'FAIL: full queue accepts replacement for existing id'
}
if ($TestOriginalDrop) {
    $needle = 'IsColumnTerminalStatus(kind, status)'
    if (-not $methods.Contains($needle)) { throw 'Mutation target missing' }
    $methods = $methods.Replace($needle, '(false && IsColumnTerminalStatus(kind, status))')
}
$harness = [IO.File]::ReadAllText((Join-Path $inputs 'EnvironmentTerminalReplayTests.cs'))
[IO.File]::WriteAllText((Join-Path $out 'Harness.cs'), $harness.Replace('// SOURCE_METHODS', $methods))
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$out/Harness.exe" (Join-Path $out 'Harness.cs')
if ($LASTEXITCODE -ne 0) { throw 'Harness compilation failed' }
$result = & (Join-Path $out 'Harness.exe')
$exitCode = $LASTEXITCODE
$receipt = [ordered]@{ mutation=$Mutation; originalDrop=[bool]$TestOriginalDrop;
    expectRegression=[bool]$ExpectRegression; exitCode=$exitCode; nativeUnityExecution=$false; output=@($result);
    columnDependencies=@{path="$dependencies.identity.json";sha256=(Get-FileHash -LiteralPath "$dependencies.identity.json").Hash} }
$receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$result | Set-Content -LiteralPath (Join-Path $out 'result.txt') -Encoding utf8
$result | Write-Output
if ($TestOriginalDrop) {
    if ($exitCode -ne 1 -or $result -notcontains 'FAIL: retain unresolved terminal kind 1') {
        throw 'Original drop mutation did not produce the expected assertion'
    }
    Write-Output 'Original drop mutation rejected'
} elseif ($ExpectRegression -or $Mutation -ne 'None') {
    if ($exitCode -ne 1 -or $result -notcontains $expectedFailure) {
        throw "Regression did not produce the expected assertion: $expectedFailure"
    }
    Write-Output "Regression rejected: $expectedFailure"
} elseif ($exitCode -ne 0) { throw 'Replay regression failed' }
Write-Output "Evidence: $out"
