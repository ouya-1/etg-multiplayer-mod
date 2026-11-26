param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$build = Join-Path $root 'build'
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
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
$baselineCommit = '5c0ec0f163dcbfcf4d66d92a417de6aa04e3168e'
# All cases append the same real, later product options. Expected legacy
# failures are fixed here before compilation; compiler errors never count.
$cases = @(
    @{ name = 'valid-default'; target = '192.0.2.1'; address = '192.0.2.1'; port = 7777; warnings = 0; legacy = @() },
    @{ name = 'valid-port-1'; target = '192.0.2.1:1'; address = '192.0.2.1'; port = 1; warnings = 0; legacy = @() },
    @{ name = 'valid-port-65535'; target = '192.0.2.1:65535'; address = '192.0.2.1'; port = 65535; warnings = 0; legacy = @() },
    @{ name = 'valid-trim'; target = '192.0.2.1:7777 '; address = '192.0.2.1'; port = 7777; warnings = 0; legacy = @() },
    @{ name = 'invalid-abc'; target = '192.0.2.1:abc'; address = '-'; port = 0; warnings = 1; legacy = @('endpoint', 'ipField', 'link', 'warning.count') },
    @{ name = 'invalid-zero'; target = '192.0.2.1:0'; address = '-'; port = 0; warnings = 1; legacy = @('endpoint', 'ipField', 'link', 'warning.count') },
    @{ name = 'invalid-negative'; target = '192.0.2.1:-1'; address = '-'; port = 0; warnings = 1; legacy = @('tag', 'listen') },
    @{ name = 'invalid-70000'; target = '192.0.2.1:70000'; address = '-'; port = 0; warnings = 1; legacy = @('tag', 'listen') },
    @{ name = 'invalid-multiple-colon'; target = '192.0.2.1:7777:ignored'; address = '-'; port = 0; warnings = 1; legacy = @('endpoint', 'ipField', 'link', 'warning.count') },
    @{ name = 'invalid-ipv6'; target = '::1'; address = '-'; port = 0; warnings = 1; legacy = @('warning.count') },
    @{ name = 'invalid-hostname'; target = 'localhost'; address = '-'; port = 0; warnings = 1; legacy = @('warning.count') },
    @{ name = 'no-connect'; target = $null; address = '-'; port = 0; warnings = 0; legacy = @() },
    @{ name = 'ordered-valid-invalid'; target = '192.0.2.1:abc'; first = '192.0.2.2:8888'; address = '192.0.2.2'; port = 8888; warnings = 1; legacy = @('endpoint', 'ipField', 'warning.count') },
    @{ name = 'ordered-invalid-valid'; target = '192.0.2.2:8888'; first = '192.0.2.1:abc'; address = '192.0.2.2'; port = 8888; warnings = 1; legacy = @('warning.count') }
)
$checkSuffixes = @('endpoint', 'ipField', 'link', 'tag', 'listen', 'warning.count', 'warning.message')
$result = [ordered]@{
    issue = 784; sourceRoot = $root; output = $output; baselineCommit = $baselineCommit
    fixture = (Join-Path $root 'tests/LanCommandLineTests.cs')
    productFile = (Join-Path $root 'src/EtgMultiplayerMod.cs')
    extractedMembers = @('ParseArgs', 'ParseConnectTarget'); realCommandLine = $true
    scenarios = @($cases | ForEach-Object { $_.name }); assertionsPerVariant = 98
    expectedLegacyFailures = @($cases | ForEach-Object { $case = $_; $case.legacy | ForEach-Object { $case.name + '.' + $_ } })
    baselineSourceCommand = $null; baselineSourceExitCode = $null
    runs = $runs; status = 'blocked'; error = $null; checkStatus = $null
    cleanup = [ordered]@{ status = 'pending'; error = $null }; retiredGeneratedFiles = $retired
    nativeExecuted = $false; windowUsed = $false
    limits = @('Only the real ParseArgs and ParseConnectTarget CLR slices execute; other members are boundary stubs.',
        'No socket, UDP binding, deferred handle allocation, Unity or Steam execution is tested.',
        'Baseline uses git show at the fixed accepted commit and the same fixture.',
        'no-shared restores only the real baseline connect statement inside candidate ParseArgs.',
        'Baseline/control have the same old connect logic, not two independent product defects.',
        'Only candidate requires the new warning wording; baseline/control accept the old outer-catch warning.')
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $fixture = [IO.File]::ReadAllText($result.fixture)
    $candidateSource = [IO.File]::ReadAllText($result.productFile)
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $baselineArgs = @('-C', $root, 'show', ($baselineCommit + ':src/EtgMultiplayerMod.cs'))
    $result.baselineSourceCommand = @($git) + $baselineArgs
    $baselineLines = @(& $git @baselineArgs 2>&1)
    $result.baselineSourceExitCode = $LASTEXITCODE
    if ($result.baselineSourceExitCode -ne 0) {
        [IO.File]::WriteAllText((Join-Path $output 'baseline-read.log'), ($baselineLines -join "`n"))
        throw 'BASELINE_SOURCE_READ_FAILED'
    }
    $baselineSource = $baselineLines -join "`n"
    function Method([string]$source, [string]$name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq $name
        })
        if ($found.Count -ne 1) { throw ('PRODUCT_METHOD_NOT_UNIQUE_' + $name) }
        return $found[0]
    }
    function ConnectStatement($method) {
        $found = @($method.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'IfStatementSyntax' -and $_.Condition.ToString().Contains('"-etgm-connect"')
        })
        if ($found.Count -ne 1) { throw 'CONNECT_STATEMENT_NOT_UNIQUE' }
        return $found[0].Statement
    }
    $candidateArgs = Method $candidateSource 'ParseArgs'
    $baselineParseArgs = Method $baselineSource 'ParseArgs'
    $candidateParser = (Method $candidateSource 'ParseConnectTarget').ToString()
    $baselineParser = (Method $baselineSource 'ParseConnectTarget').ToString()
    $connect = ConnectStatement $candidateArgs
    $oldConnect = ConnectStatement $baselineParseArgs
    $controlArgs = $candidateArgs.ToString().Remove($connect.SpanStart - $candidateArgs.SpanStart, $connect.Span.Length)
    $controlArgs = $controlArgs.Insert($connect.SpanStart - $candidateArgs.SpanStart, $oldConnect.ToString())
    $variants = @(
        @{ name = 'candidate'; parseArgs = $candidateArgs.ToString(); parser = $candidateParser },
        @{ name = 'baseline'; parseArgs = $baselineParseArgs.ToString(); parser = $baselineParser },
        @{ name = 'no-shared'; parseArgs = $controlArgs; parser = $candidateParser }
    )
    foreach ($variant in $variants) {
        $sourcePath = Join-Path $output ($variant.name + '.generated.cs')
        $exePath = Join-Path $output ($variant.name + '.exe')
        $compileLog = Join-Path $output ($variant.name + '.compile.log')
        $generated.Add($sourcePath)
        $generated.Add($exePath)
        $prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            $variant.parseArgs + "`n" + $variant.parser + "`n} }`n"
        [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
        $compileArgs = @('/nologo', '/noconfig', '/target:exe',
            ('/reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')),
            ('/out:' + $exePath), $sourcePath)
        $tests = [Collections.Generic.List[object]]::new()
        $receipt = [ordered]@{
            variant = $variant.name; compileCommand = @($compiler) + $compileArgs
            compileExitCode = $null; compileLog = $compileLog; tests = $tests
            checks = 0; failures = 0; accepted = $false
        }
        $runs.Add($receipt)
        $compileLines = @(& $compiler @compileArgs 2>&1)
        $receipt.compileExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
        if ($receipt.compileExitCode -ne 0) { throw ('COMPILE_FAILED_' + $variant.name) }
        foreach ($case in $cases) {
            [string[]]$testArgs = @('cli-test', $case.name, $case.address, [string]$case.port, [string]$case.warnings, $variant.name)
            if ($case.first) { $testArgs += @('-etgm-connect', $case.first) }
            if ($null -ne $case.target) { $testArgs += @('-etgm-connect', $case.target) }
            $testArgs += @('-etgm-tag', 'demo', '-etgm-listen', '7778')
            $testLog = Join-Path $output ($variant.name + '.' + $case.name + '.test.log')
            $testLines = @(& $exePath @testArgs 2>&1)
            $testExit = $LASTEXITCODE
            [IO.File]::WriteAllText($testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
            $rows = @($testLines | ForEach-Object {
                if ($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$') {
                    [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] }
                }
            })
            $failed = @($rows | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
            $wantedNames = @($checkSuffixes | ForEach-Object { $case.name + '.' + $_ })
            [string[]]$expectedFailures = @()
            if ($variant.name -cne 'candidate') {
                $expectedFailures = @($case.legacy | ForEach-Object { $case.name + '.' + $_ })
            }
            $expectedExit = if ($expectedFailures.Count) { 1 } else { 0 }
            $summary = 'SUMMARY|' + $case.name + '|7|' + $failed.Count
            $complete = $rows.Count -eq 7 -and ($rows.name -join "`n") -ceq ($wantedNames -join "`n") -and
                @($testLines | Where-Object { $_.ToString() -ceq $summary }).Count -eq 1
            $accepted = $complete -and $testExit -eq $expectedExit -and
                ($failed -join "`n") -ceq ($expectedFailures -join "`n")
            $tests.Add([ordered]@{ scenario = $case.name; command = @($exePath) + $testArgs
                exitCode = $testExit; stdoutLog = $testLog; checks = $rows.Count; failures = $failed; accepted = $accepted })
            $receipt.checks += $rows.Count
            $receipt.failures += $failed.Count
            Write-Output ('LAN_COMMAND_LINE ' + $variant.name + '.' + $case.name + ' checks=' + $rows.Count +
                ' failed=' + $failed.Count + ' exit=' + $testExit)
        }
        $receipt.accepted = $receipt.checks -eq 98 -and @($tests | Where-Object { -not $_.accepted }).Count -eq 0
    }
    $result.status = if (@($runs | Where-Object { -not $_.accepted }).Count -eq 0) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
    $result.status = if (@($runs | Where-Object { $null -ne $_.compileExitCode -and $_.compileExitCode -ne 0 }).Count) { 'failed' } else { 'blocked' }
} finally {
    $result.checkStatus = $result.status
    $outputOwned = $false
    try {
        # Same accepted cleanup pattern as test_lan_address_family.ps1:
        # verify ancestors, owner, every temporary path and active consumers
        # before deleting any owned generated slice/executable. Keep raw logs.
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
        foreach ($path in $temporary) {
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $retired.Add([IO.Path]::GetFileName($path))
        }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        $result.status = 'blocked'
    }
    $resultJson = $result | ConvertTo-Json -Depth 8
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else { Write-Output $resultJson }
}
Write-Output ('LAN_COMMAND_LINE ' + $result.status + ' output=' + $output)
if ($result.status -ne 'passed') { exit 1 }
