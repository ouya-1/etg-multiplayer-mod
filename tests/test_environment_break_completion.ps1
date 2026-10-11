param([switch]$TestOriginalSuccess)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$path = Join-Path $root 'src/EtgMultiplayerEnvironment.cs'
$before = (Get-FileHash -LiteralPath $path).Hash
$out = Join-Path $root ('build/environment-break-completion-' + [Guid]::NewGuid().ToString('N'))
$inputs = (New-Item -ItemType Directory -Path (Join-Path $out 'inputs')).FullName
$extractor = Join-Path $root 'tools/extract_product_members.ps1'
$manifest = foreach ($file in @($path, (Join-Path $PSScriptRoot 'EnvironmentBreakCompletionTests.cs'),
        $PSCommandPath, $extractor)) {
    $snapshot = Join-Path $inputs (Split-Path $file -Leaf)
    Copy-Item -LiteralPath $file -Destination $snapshot
    [ordered]@{path=$file;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
$projected = Join-Path $inputs 'BreakCompletionMembers.cs'
& $extractor -Source $inputs -Out $projected -Members @{
    'EtgMultiplayerEnvironment.cs' = @('EnvironmentColumn','TryReplayEnvironmentState')
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($projected))
$classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($classes.Count -ne 1 -or $classes[0].Members.Count -ne 2) { throw 'Break completion projection differs' }
$methods = ($classes[0].Members | ForEach-Object { $_.ToFullString() }) -join "`r`n"
if ($TestOriginalSuccess) {
    foreach ($needle in @('return minor.IsBroken;', 'return major.IsDestroyed;')) {
        if (-not $methods.Contains($needle)) { throw 'Mutation target missing' }
        $methods = $methods.Replace($needle, 'return true;')
    }
}
$harness = [IO.File]::ReadAllText((Join-Path $inputs 'EnvironmentBreakCompletionTests.cs'))
$text = "using UnityEngine;`nusing HarmonyLib;`n" + $harness.Replace('// SOURCE_METHODS', $methods)
[IO.File]::WriteAllText((Join-Path $out 'Harness.cs'), $text)
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$out/Harness.exe" (Join-Path $out 'Harness.cs')
if ($LASTEXITCODE -ne 0) { throw 'Harness compilation failed' }
$result = & (Join-Path $out 'Harness.exe')
$code = $LASTEXITCODE
$result | Tee-Object -FilePath (Join-Path $out 'result.txt')
[ordered]@{
    originalSuccess=[bool]$TestOriginalSuccess;exitCode=$code;nativeUnityExecution=$false
    nativeExecution='fixture';columnExecution='outside-scope-throws';output=@($result)
    projection=@{path="$projected.identity.json";sha256=(Get-FileHash -LiteralPath "$projected.identity.json").Hash}
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ((Get-FileHash -LiteralPath $path).Hash -ne $before) { throw 'Product source changed during test' }
if ($TestOriginalSuccess) {
    if ($code -ne 1 -or $result -notcontains 'FAIL: blocked major remains pending') {
        throw 'Original success mutation did not produce expected assertion'
    }
    'Original success mutation rejected'
} elseif ($code -ne 0) { throw 'Break completion regression failed' }
"Evidence: $out"
