param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = 'Stop'
$baseline = '6ca081feb5a3d39cb4e3a459e3ac4e065f9e2d45'
$owner = $null
$outputCreated = $false
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = 802; baseline = $baseline; sourceRoot = $Root; output = $Out
    status = 'blocked'; error = $null; compileCommand = $null; compileExitCode = $null
    testCommand = $null; testExitCode = $null; compileLog = $null; testLog = $null
    compileExecuted = $false; testExecuted = $false; cases = @(); namedSummary = $null
    bmpSummary = $null; summary = $null; failures = @(); bmpFailureSamples = @()
    expected = [ordered]@{
        namedCases = 44; namedChecks = 220; bmpInputs = 65536; budgetCount = 6
        budgets = @(-1, 0, 1, 2, 3, 24); comparisons = 393216; bmpChecks = 1966080; totalChecks = 1966300
    }
    extractedClasses = @('SteamRoomText', 'SteamRoomTextBaseline'); suiteStatus = $null
    retiredGeneratedFiles = $retired; cleanup = [ordered]@{ status = 'not-created'; error = $null }
    mutationExecuted = $false; nativeExecuted = $false; windowUsed = $false
    limits = @('Current SteamRoomText and fixed-baseline SteamRoomTextBaseline execute in one CLR assembly.',
        'Both classes are extracted by Roslyn AST Span; only the baseline class identifier is renamed.',
        '65536 UTF-16 code units and six budgets are offline character comparisons, not Unicode user rendering.',
        'No Steam/LAN receipt, allocation bytes, FPS/GC measurement, native test or third mutation.')
}
try {
    $pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
    if ($PSVersionTable.PSVersion.Major -lt 7 -or [Environment]::ProcessPath -ine $pwsh) { throw 'VERIFIED_POWERSHELL_7_REQUIRED' }
    if (-not [IO.Path]::IsPathFullyQualified($Root) -or -not [IO.Path]::IsPathFullyQualified($Out)) { throw 'ROOT_AND_OUT_MUST_BE_ABSOLUTE' }
    $rootPath = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\', '/')
    $build = Join-Path $rootPath 'build'
    $output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
    if ([IO.Path]::GetDirectoryName($output) -ine $build) { throw 'OUT_MUST_BE_NEW_BUILD_DIRECT_CHILD' }
    if (Test-Path -LiteralPath $output) { throw 'OUT_ALREADY_EXISTS' }
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "OUTPUT_ANCESTOR_REPARSE: $ancestor"
            }
        }
    }
    $null = New-Item -ItemType Directory -Path $build -Force
    $null = New-Item -ItemType Directory -Path $output
    $outputCreated = $true
    $owner = (Get-Acl -LiteralPath $output).Owner
    $result.sourceRoot = $rootPath; $result.output = $output
    $result.compileLog = Join-Path $output 'compile.log'
    $result.testLog = Join-Path $output 'test.log'
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $candidateSource = [IO.File]::ReadAllText((Join-Path $rootPath 'src/EtgMultiplayerSteamDirectory.cs'))
    $baselineLines = @(git -C $rootPath show ($baseline + ':src/EtgMultiplayerSteamDirectory.cs') 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'FIXED_BASELINE_DIRECTORY_READ_FAILED' }
    $baselineSource = $baselineLines -join "`n"
    $classes = [Collections.Generic.List[string]]::new()
    foreach ($entry in @(
        [pscustomobject]@{ source = $candidateSource; name = 'SteamRoomText' },
        [pscustomobject]@{ source = $baselineSource; name = 'SteamRoomTextBaseline' }
    )) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($entry.source)
        if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -ceq 'Error' }).Count) { throw 'SOURCE_SYNTAX_ERROR' }
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'SteamRoomText'
        })
        if ($nodes.Count -ne 1) { throw 'STEAM_ROOM_TEXT_CLASS_NOT_UNIQUE' }
        $node = $nodes[0]
        $class = $entry.source.Substring($node.Span.Start, $node.Span.Length)
        if ($entry.name -ceq 'SteamRoomTextBaseline') {
            # Rename only the class identifier; keep the real baseline Clean body unchanged.
            $identifierOffset = $node.Identifier.Span.Start - $node.Span.Start
            $class = $class.Remove($identifierOffset, $node.Identifier.Span.Length).Insert($identifierOffset, $entry.name)
        }
        $classes.Add($class)
    }
    $fixture = [IO.File]::ReadAllText((Join-Path $rootPath 'tests/SteamRoomTextTests.cs'))
    $prepared = $fixture + "`nnamespace EtgMultiplayer {`n" + ($classes -join "`n") + "`n}`n"
    $sourcePath = Join-Path $output 'run.cs'; $exePath = Join-Path $output 'run.exe'
    $generated.Add($sourcePath); $generated.Add($exePath)
    [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $compileArgs = @('-nologo', '-noconfig', '-langversion:5', '-codepage:65001', '-target:exe',
        ('-reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')), ('-out:' + $exePath), $sourcePath)
    $result.compileCommand = @($compiler) + $compileArgs
    $result.compileExecuted = $true
    $compileLines = @(& $compiler @compileArgs 2>&1); $result.compileExitCode = $LASTEXITCODE
    [IO.File]::WriteAllText($result.compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
    if ($result.compileExitCode -ne 0) { $result.status = 'failed'; throw 'COMPILE_FAILED' }
    $result.testCommand = @($exePath)
    $result.testExecuted = $true
    $testLines = @(& $exePath 2>&1); $result.testExitCode = $LASTEXITCODE
    [IO.File]::WriteAllText($result.testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
    $testLines | ForEach-Object { Write-Output $_.ToString() }
    $caseRows = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^CASE\|([^|]+)\|(PASS|FAIL)\|(\d+)\|(\d+)$') {
            [pscustomobject]@{ name = $Matches[1]; status = $Matches[2]; checks = [int]$Matches[3]; failures = [int]$Matches[4] }
        }
    })
    $namedSummaries = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^NAMED_SUMMARY\|(\d+)\|(\d+)\|(\d+)$') {
            [pscustomobject]@{ cases = [int]$Matches[1]; checks = [int]$Matches[2]; failures = [int]$Matches[3] }
        }
    })
    $bmpSummaries = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^BMP_SUMMARY\|(\d+)\|(\d+)\|(\d+)\|(\d+)\|(\d+)\|(\d+)\|(none|U\+[0-9A-F]{4})\|(none|-?\d+)$') {
            [pscustomobject]@{
                inputs = [int]$Matches[1]; budgetCount = [int]$Matches[2]; comparisons = [int]$Matches[3]
                checks = [int]$Matches[4]; failures = [int]$Matches[5]; failedComparisons = [int]$Matches[6]
                firstDifferenceChar = $Matches[7]; firstDifferenceBudget = $Matches[8]
            }
        }
    })
    $summaries = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^SUMMARY\|(\d+)\|(\d+)$') {
            [pscustomobject]@{ checks = [int]$Matches[1]; failures = [int]$Matches[2] }
        }
    })
    $result.cases = $caseRows
    $result.failures = @($caseRows | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
    $result.bmpFailureSamples = @($testLines | Where-Object { $_.ToString().StartsWith('BMP_FAIL|') } | ForEach-Object { $_.ToString() })
    $result.status = 'failed'
    if ($caseRows.Count -ne 44 -or @($caseRows.name | Sort-Object -Unique).Count -ne 44 -or
        $namedSummaries.Count -ne 1 -or $bmpSummaries.Count -ne 1 -or $summaries.Count -ne 1) { throw 'TEST_OUTPUT_INCOMPLETE' }
    $result.namedSummary = $namedSummaries[0]; $result.bmpSummary = $bmpSummaries[0]; $result.summary = $summaries[0]
    $caseCheckCount = ($caseRows | Measure-Object -Property checks -Sum).Sum
    $caseFailureCount = ($caseRows | Measure-Object -Property failures -Sum).Sum
    if ($caseCheckCount -ne 220 -or @($caseRows | Where-Object { $_.checks -ne 5 }).Count -or
        $result.namedSummary.cases -ne 44 -or $result.namedSummary.checks -ne 220 -or
        $result.namedSummary.failures -ne $caseFailureCount -or $result.bmpSummary.inputs -ne 65536 -or
        $result.bmpSummary.budgetCount -ne 6 -or $result.bmpSummary.comparisons -ne 393216 -or
        $result.bmpSummary.checks -ne 1966080 -or $result.summary.checks -ne 1966300 -or
        $result.summary.failures -ne ($result.namedSummary.failures + $result.bmpSummary.failures)) { throw 'TEST_COUNTS_MISMATCH' }
    if ($result.testExitCode -ne 0 -or $result.summary.failures -ne 0 -or $result.failures.Count -ne 0 -or
        $result.bmpSummary.failedComparisons -ne 0) { throw 'TEST_FAILED' }
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    Write-Output ('STEAM_ROOM_TEXT error=' + $result.error)
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    if ($outputCreated) {
        try {
            for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
                if (Test-Path -LiteralPath $ancestor) {
                    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw "OUTPUT_ANCESTOR_REPARSE: $ancestor"
                    }
                }
            }
            if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
            $outputOwned = $true
            $temporary = [Collections.Generic.List[string]]::new()
            # Check every registered leaf before checking consumers or deleting run.cs/run.exe.
            foreach ($path in $generated) {
                if ([IO.Path]::GetDirectoryName($path) -ine $output) { throw "GENERATED_FILE_OUTSIDE_OUTPUT: $path" }
                if (Test-Path -LiteralPath $path) {
                    $item = Get-Item -LiteralPath $path -Force
                    if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                        (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "GENERATED_LEAF_OWNER_OR_PATH_CHANGED: $path" }
                    $temporary.Add($path)
                }
            }
            $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
                $_.ProcessId -ne $PID -and
                (($_.ExecutablePath -and $_.ExecutablePath.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                 ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
            })
            if ($consumers.Count) { throw 'OUTPUT_CONSUMER_ACTIVE' }
            foreach ($path in $temporary) {
                Remove-Item -LiteralPath $path -Force -Confirm:$false
                $retired.Add([IO.Path]::GetFileName($path))
            }
            $result.cleanup.status = 'completed'
        } catch {
            $result.cleanup.status = 'blocked'; $result.cleanup.error = $_.Exception.Message
            if ($result.status -eq 'passed') { $result.status = 'blocked' }
        }
    }
    $json = $result | ConvertTo-Json -Depth 8
    if ($outputOwned) { [IO.File]::WriteAllText((Join-Path $output 'result.json'), $json, [Text.UTF8Encoding]::new($false)) }
    else { Write-Output $json }
}
Write-Output ('STEAM_ROOM_TEXT ' + $result.status + ' output=' + $result.output)
if ($result.status -ne 'passed') { exit 1 }
exit 0
