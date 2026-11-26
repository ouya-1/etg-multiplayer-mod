param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
if (-not [IO.Path]::IsPathFullyQualified($Root)) { throw 'ROOT_MUST_BE_ABSOLUTE' }
$rootPath = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\', '/')
$build = Join-Path $rootPath 'build'
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $build) { throw 'OUT_MUST_BE_A_NEW_BUILD_SUBDIRECTORY' }
if (Test-Path -LiteralPath $output) { throw 'OUT_ALREADY_EXISTS' }
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner) {
        if (-not (Test-Path -LiteralPath $output -PathType Container)) { throw 'Output directory disappeared.' }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
    }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$runs = [Collections.Generic.List[object]]::new()
$caseNames = @('host-unready-stage0', 'host-ready-stage0', 'host-unready-stage1', 'host-ready-stage1',
    'host-unready-stage2', 'host-ready-stage2', 'client-unready-stage0', 'client-ready-stage0',
    'client-unready-stage1', 'client-ready-stage1', 'client-unready-stage2', 'client-ready-stage2',
    'client-pending', 'client-epoch0', 'client-slot0', 'client-unknown-unready', 'client-unknown-ready',
    'client-no-click', 'client-cancel-restores-gui', 'host-readonly-preserves-gui', 'client-stage0-preserves-gui',
    'outside-local-foyer', 'session-started', 'not-connected-click')
$suffixes = @('label.count', 'label.text', 'button.count', 'button.text', 'button.enabled', 'setOwn.count', 'setOwn.desired', 'gui.enabled')
$expectedChecks = @($caseNames | ForEach-Object { $name = $_; $suffixes | ForEach-Object { $name + '.' + $_ } })
$baselineCommit = 'bbed96dc88ec955b60a9988e4e32c462723445a9'
$result = [ordered]@{
    issue = 793; sourceRoot = $rootPath; output = $output; baselineCommit = $baselineCommit
    fixture = (Join-Path $rootPath 'tests/FoyerReadyPanelTests.cs'); productFile = (Join-Path $rootPath 'src/EtgMultiplayerMod.cs')
    extractedStatement = 'DrawPanel: (hosting || IsClient) && !sessionStarted && LocalFoyerReady()'
    baselineSourceCommand = $null; baselineSourceExitCode = $null
    scenarios = $caseNames; checksPerVariant = $expectedChecks.Count; runs = $runs
    status = 'blocked'; suiteStatus = $null; error = $null
    cleanup = [ordered]@{ status = 'pending'; error = $null }; retiredGeneratedFiles = $retired
    nativeExecuted = $false; windowUsed = $false
    limits = @('Only the verbatim ready-panel if statement executes in a temporary partial plugin method.',
        'GUI/GUILayout, state queries and SetOwnLobbyReady are boundary stubs, not Unity pixels or real ready network effects.',
        'Host start/cancel controls outside this statement do not execute; cancellation is not a permanent opt-out.',
        'The same fixture executes once each for candidate and fixed git-show baseline; no product source is mutated.')
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $fixture = [IO.File]::ReadAllText($result.fixture)
    $actualMod = [IO.File]::ReadAllText($result.productFile)
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $baselineArgs = @('-C', $rootPath, 'show', ($baselineCommit + ':src/EtgMultiplayerMod.cs'))
    $result.baselineSourceCommand = @($git) + $baselineArgs
    $baselineLines = @(& $git @baselineArgs 2>&1)
    $result.baselineSourceExitCode = $LASTEXITCODE
    if ($result.baselineSourceExitCode -ne 0) {
        [IO.File]::WriteAllText((Join-Path $output 'baseline-read.log'), ($baselineLines -join "`n"))
        throw 'BASELINE_SOURCE_READ_FAILED'
    }
    $variants = @(@{ name = 'candidate'; source = $actualMod }, @{ name = 'baseline'; source = $baselineLines -join "`n" })
    foreach ($variant in $variants) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($variant.source)
        $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'DrawPanel'
        })
        if ($methods.Count -ne 1) { throw 'DRAW_PANEL_NOT_UNIQUE' }
        $statements = @($methods[0].DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'IfStatementSyntax' -and
            ($_.Condition.ToString() -replace '\s', '') -ceq '(hosting||IsClient)&&!sessionStarted&&LocalFoyerReady()'
        })
        if ($statements.Count -ne 1) { throw 'READY_STATEMENT_NOT_UNIQUE' }
        $statement = $variant.source.Substring($statements[0].SpanStart, $statements[0].Span.Length)
        $prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { public void DrawReadySlice() {`n" + $statement + "`n} } }`n"
        $sourcePath = Join-Path $output ($variant.name + '.generated.cs')
        $exePath = Join-Path $output ($variant.name + '.exe')
        $generated.Add($sourcePath); $generated.Add($exePath)
        [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
        $compileArgs = @('/nologo', '/noconfig', '/target:exe',
            ('/reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')), ('/out:' + $exePath), $sourcePath)
        $receipt = [ordered]@{
            variant = $variant.name; compileCommand = @($compiler) + $compileArgs; compileExitCode = $null
            compileLog = (Join-Path $output ($variant.name + '.compile.log')); testCommand = @($exePath); testExitCode = $null
            testLog = (Join-Path $output ($variant.name + '.test.log')); checks = @(); failures = @(); expectedBaselineFailures = @(); accepted = $false
        }
        $runs.Add($receipt)
        $compileLines = @(& $compiler @compileArgs 2>&1)
        $receipt.compileExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($receipt.compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
        if ($receipt.compileExitCode -ne 0) { throw ('COMPILE_FAILED_' + $variant.name) }
        $testLines = @(& $exePath 2>&1)
        $receipt.testExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($receipt.testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
        $receipt.checks = @($testLines | ForEach-Object {
            if ($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$') { [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] } }
        })
        $receipt.failures = @($receipt.checks | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
        $receipt.expectedBaselineFailures = @($testLines | ForEach-Object {
            if ($_.ToString() -cmatch '^EXPECT_BASELINE_FAIL\|([^|]+)$') { $Matches[1] }
        })
        $caseRows = @($testLines | ForEach-Object {
            if ($_.ToString() -cmatch '^CASE\|([^|]+)\|8\|(\d+)$') { [pscustomobject]@{ name = $Matches[1]; failures = [int]$Matches[2] } }
        })
        $summary = @($testLines | ForEach-Object {
            if ($_.ToString() -cmatch '^SUMMARY\|(\d+)\|(\d+)$') { [pscustomobject]@{ checks = [int]$Matches[1]; failures = [int]$Matches[2] } }
        })
        $complete = $receipt.checks.Count -eq $expectedChecks.Count -and
            (($receipt.checks.name | Sort-Object) -join '|') -ceq (($expectedChecks | Sort-Object) -join '|') -and
            $caseRows.Count -eq $caseNames.Count -and (($caseRows.name | Sort-Object) -join '|') -ceq (($caseNames | Sort-Object) -join '|') -and
            $summary.Count -eq 1 -and $summary[0].checks -eq $expectedChecks.Count -and $summary[0].failures -eq $receipt.failures.Count -and
            ($caseRows | Measure-Object -Property failures -Sum).Sum -eq $receipt.failures.Count
        if ($variant.name -ceq 'candidate') {
            $receipt.accepted = $complete -and $receipt.testExitCode -eq 0 -and $receipt.failures.Count -eq 0
        } else {
            $expected = $runs[0].expectedBaselineFailures
            $receipt.accepted = $complete -and $receipt.testExitCode -eq 1 -and $expected.Count -gt 0 -and
                (($expected | Sort-Object) -join '|') -ceq (($receipt.expectedBaselineFailures | Sort-Object) -join '|') -and
                (($expected | Sort-Object) -join '|') -ceq (($receipt.failures | Sort-Object) -join '|')
        }
        Write-Output ('FOYER_READY_PANEL ' + $variant.name + ' checks=' + $receipt.checks.Count + ' failed=' + $receipt.failures.Count + ' exit=' + $receipt.testExitCode)
        foreach ($failure in $receipt.failures) { Write-Output ('FOYER_READY_PANEL ' + $variant.name + ' failure=' + $failure) }
    }
    $result.status = if (@($runs | Where-Object { -not $_.accepted }).Count -eq 0) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
    $result.status = if (@($runs | Where-Object { $null -ne $_.compileExitCode -and $_.compileExitCode -ne 0 }).Count) { 'failed' } else { 'blocked' }
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    try {
        Assert-OutputOwnership
        $outputOwned = $true
        $temporary = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName($path) -ine $output) { throw "Generated file is outside output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                $temporary.Add($path)
            }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) { Remove-Item -LiteralPath $path -Force -Confirm:$false; $retired.Add([IO.Path]::GetFileName($path)) }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'; $result.cleanup.error = $_.Exception.Message
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
        Write-Output ('FOYER_READY_PANEL cleanup blocked: ' + $result.cleanup.error)
    }
    $resultJson = $result | ConvertTo-Json -Depth 8
    if ($outputOwned) { [IO.File]::WriteAllText((Join-Path $output 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false)) }
    else { Write-Output $resultJson }
}
Write-Output ('FOYER_READY_PANEL ' + $result.status + ' output=' + $output)
if ($result.status -ne 'passed') { exit 1 }
exit 0
