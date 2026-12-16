# Issue #8 (R6-P01b) offline evidence driver for this worker's own test
# tests/WorkGovernorClockBudgetTests.cs.
#
# Scope: the product governor source EtgMultiplayerWorkScheduler.cs, the product
# frame site EtgMultiplayerMod.cs (read-only: the Update() interval order and the
# reachability of an aborted frame are extracted from it), the product creation
# consumers, and one private CLR build.  The per-interval time of the clock probe is
# synthetic (allocated in proportion to source span): it measures the clock quantum
# the budget is charged through, not live product timing.  No Unity, no game process,
# no native binary, no build/EtgMultiplayerMod.dll, no deployment.
#
# The fixture directory is created through tools/prune_local_outputs.ps1 so every
# regenerable file produced here is receipted before it exists and can be deleted
# later by tools/prune_local.ps1 schema 3 only.
[CmdletBinding()]
param(
    [string]$OutputRoot = '',
    [switch]$NoOutputReceipts
)

$ErrorActionPreference = 'Stop'

$script:project = Split-Path -Parent $PSScriptRoot
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $script:project 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$script:runner = $PSCommandPath
$script:csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$script:testSource = Join-Path $script:project 'tests\WorkGovernorClockBudgetTests.cs'
$script:govSource = Resolve-EtgmSrc 'EtgMultiplayerWorkScheduler.cs'
$script:modSource = Resolve-EtgmSrc 'EtgMultiplayerMod.cs'
$script:projSource = Resolve-EtgmSrc 'EtgMultiplayerProjectiles.cs'
$modRelative = [IO.Path]::GetRelativePath($script:project, $script:modSource).Replace('\', '/')
$govRelative = [IO.Path]::GetRelativePath($script:project, $script:govSource).Replace('\', '/')
# Every test binary runs under a hard timeout: a source mutation must never be able
# to hang this round (issue #8 round of 2026-10-13: an unbounded while in the test
# let the noquota mutant spin forever).
$script:caseTimeoutMs = 60000

. (Join-Path $script:project 'tools\prune_local_outputs.ps1')

function Get-Sha256([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }

# Generated sources keep the product governor's own line endings and BOM.
$script:govText = Get-Content -LiteralPath $script:govSource -Raw
$script:govEol = if ($script:govText.Contains("`r`n")) { "`r`n" } else { "`n" }
$script:govBom = $false
$script:govBytes = [IO.File]::ReadAllBytes($script:govSource)
if ($script:govBytes.Length -ge 3 -and $script:govBytes[0] -eq 0xEF -and $script:govBytes[1] -eq 0xBB -and $script:govBytes[2] -eq 0xBF) { $script:govBom = $true }
function Write-Mutant([string]$Path, [string[]]$Lines) {
    $joined = ($Lines -join $script:govEol)
    if ($script:govEol -eq "`r`n") { $joined += "`r`n" }
    [IO.File]::WriteAllText($Path, $joined, (New-Object System.Text.UTF8Encoding($script:govBom)))
}

function Get-Capacity([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return [ordered]@{ bytes = 0L; files = 0 } }
    $files = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Force -ErrorAction SilentlyContinue)
    $bytes = 0L
    foreach ($file in $files) { $bytes += $file.Length }
    return [ordered]@{ bytes = $bytes; files = $files.Count }
}

function Get-FirstLine([string[]]$Lines, [string]$Pattern, [int]$From) {
    for ($i = $From; $i -lt $Lines.Count; $i++) { if ($Lines[$i] -match $Pattern) { return $i } }
    return -1
}

function Get-MatchingLines([string[]]$Lines, [string]$Pattern) {
    $hits = New-Object System.Collections.Generic.List[int]
    for ($i = 0; $i -lt $Lines.Count; $i++) { if ($Lines[$i] -match $Pattern) { $hits.Add($i) } }
    return $hits.ToArray()
}

function Get-TestSummary([string]$Text) {
    $match = [regex]::Match($Text, 'WORK-GOVERNOR-CLOCKBUDGET checks=(\d+) failures=(\d+)')
    if (-not $match.Success) { return $null }
    return [ordered]@{ checks = [int]$match.Groups[1].Value; failures = [int]$match.Groups[2].Value }
}

function Get-FailedCases([string]$Text) {
    return @([regex]::Matches($Text, '(?m)^FAIL (\S+)') | ForEach-Object { $_.Groups[1].Value })
}

function Get-CaseVerdicts([string]$Text) {
    return @([regex]::Matches($Text, '(?m)^(PASS|FAIL) (\S+)') | ForEach-Object { $_.Groups[1].Value + ' ' + $_.Groups[2].Value })
}

function Invoke-TestCase([string]$Name, [string]$GovernorSource, [string]$Out, $CompileLog) {
    $exe = Join-Path $Out ($Name + '.exe')
    $logPath = Join-Path $Out ($Name + '.log')
    $cscArgList = @('/nologo', '/utf8output', '/langversion:5', '/warn:1', ('/out:' + $exe),
        $GovernorSource, $script:testSource, (Join-Path $Out 'wgcb-framesource.cs'))
    $compileOutput = & $script:csc @cscArgList 2>&1
    $compileExit = $LASTEXITCODE
    $compileText = ($compileOutput | Out-String)
    $CompileLog.Add('=== ' + $Name + ' compile exit=' + $compileExit + ' governor=' + $GovernorSource + ' ===')
    $CompileLog.Add($compileText.Trim())
    if ($compileExit -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
        Set-Content -LiteralPath $logPath -Value ('COMPILE-FAILED' + "`n" + $compileText) -Encoding UTF8
        return [ordered]@{ name = $Name; compileExit = $compileExit; runExit = $null; timedOut = $false; text = 'COMPILE-FAILED' }
    }
    # Hidden window (CreateNoWindow), both streams captured in memory: no visible
    # console and no extra files beyond the declared single log.
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $exe
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.WorkingDirectory = $Out
    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $startInfo
    [void]$process.Start()
    $casePid = $process.Id
    $startedUtc = [datetime]::UtcNow.ToString('o')
    $outTask = $process.StandardOutput.ReadToEndAsync()
    $errTask = $process.StandardError.ReadToEndAsync()
    $waitWatch = [System.Diagnostics.Stopwatch]::StartNew()
    $exited = $process.WaitForExit($script:caseTimeoutMs)
    $waitWatch.Stop()
    $killVerified = $false
    if (-not $exited) {
        try { $process.Kill(); $killVerified = $true } catch { $killVerified = $false }
        [void]$process.WaitForExit(10000)
    }
    $stdout = ''
    $stderr = ''
    try { $stdout = $outTask.GetAwaiter().GetResult() } catch { $stdout = '' }
    try { $stderr = $errTask.GetAwaiter().GetResult() } catch { $stderr = '' }
    $captured = $stdout
    if ($stderr.Trim().Length -gt 0) { $captured = $captured + "`n[stderr]`n" + $stderr }
    $identity = [ordered]@{ name = $Name; compileExit = $compileExit; pid = $casePid; startedUtc = $startedUtc
        waitMs = [int]$waitWatch.ElapsedMilliseconds; timedOut = (-not $exited); killVerified = $killVerified }
    if (-not $exited) {
        # A terminated process is an infrastructure failure, never a verdict on the
        # mutation: the synthetic text carries no PASS/FAIL line.
        $text = 'TIMEOUT after ' + $script:caseTimeoutMs + ' ms; the process was terminated (pid ' + $casePid + ', killVerified=' + $killVerified + '), so this is not a verdict on the mutation.'
        Set-Content -LiteralPath $logPath -Value ($text + "`n[partial-stdout]`n" + $stdout) -Encoding UTF8
        $identity.runExit = $null
        $identity.text = $text
        $identity.partialText = $captured
        return $identity
    }
    $text = $captured
    Set-Content -LiteralPath $logPath -Value $text -Encoding UTF8
    $identity.runExit = $process.ExitCode
    $identity.text = $text
    return $identity
}

# ---------------------------------------------------------------- fixture ----
$stamp = Get-Date -Format 'yyyyMMdd'
$fixtureName = 'work-governor-clockbudget-' + $stamp + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$out = if (-not [string]::IsNullOrWhiteSpace($OutputRoot)) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $script:project ('local\' + $fixtureName) }
if (Test-Path -LiteralPath $out) { throw ('REFUSING: fixture directory already exists: ' + $out) }
if (-not (Test-Path -LiteralPath $script:csc)) { throw ('csc not found: ' + $script:csc) }
foreach ($source in @($script:testSource, $script:govSource, $script:modSource, $script:projSource)) {
    if (-not (Test-Path -LiteralPath $source)) { throw ('missing source: ' + $source) }
}

$declared = @(
    'wgcb-framesource.cs',
    'wgcb-norearm.cs', 'wgcb-norearm.exe', 'wgcb-norearm.log',
    'wgcb-nopeak.cs', 'wgcb-nopeak.exe', 'wgcb-nopeak.log',
    'wgcb-noquota.cs', 'wgcb-noquota.exe', 'wgcb-noquota.log',
    'wgcb-main.exe', 'wgcb-main.log',
    'wgcb-compile.log')
# Scope-only accounting: shared local/ and build/ totals are deliberately not
# measured this round (other workers write there, and a whole-tree scan invites
# reparse and false-attribution errors).  Only this round's own footprint counts.
$localBefore = $null
$buildBefore = $null

$result = [ordered]@{
    schema = 'issue8-dsh-clockbudget-evidence-v1'
    generatedAtUtc = [datetime]::UtcNow.ToString('o')
    fixture = $out
    scope = $run.record.output
    runId = $run.record.runId
    declared = $declared
    sources = [ordered]@{}
    frameShape = $null
    baseline = $null
    controls = @()
    wiring = $null
    clockPrecision = $null
    capacity = [ordered]@{
        scopeBefore = [ordered]@{ bytes = 0L; files = 0 }
        treeLocalBefore = $null
        treeBuildBefore = $null
        attribution = 'scope figures are this round''s own footprint; shared local/ and build/ totals are deliberately not measured this round'
    }
    cleanup = $null
    receipt = $null
    problems = @()
    boundary = @(
        'offline CLR layer only: csc-compiled test binary against the product governor source',
        'not covered: Unity runtime, EtG process, native Steam bridge, D3D11, four real peers, weak network long session, frozen ABBA performance close',
        'this does not close issue #8 and does not replace any live acceptance run')
}
$problems = New-Object System.Collections.Generic.List[string]
$outcome = 'FAIL'
$blocked = $false
$blockReason = ''
$failure = $null

# Nothing that can throw may sit between the generation receipt and the try below:
# the finally block is what completes the receipt, so an exception in that gap would
# leave a scope with generated files and no completion record.
# 无回执模式（独立复跑入口的 Temp 夹具）：自己建全新绝对根；仍要求不存在，绝不覆盖。
if ($NoOutputReceipts) {
    if (-not [IO.Path]::IsPathFullyQualified($out)) { throw ('TEMP_FIXTURE_ROOT_NOT_ABSOLUTE: ' + $out) }
    if (Test-Path -LiteralPath $out) { throw ('TEMP_FIXTURE_ROOT_EXISTS: ' + $out) }
    $null = New-Item -ItemType Directory -Path $out
}
$run = if ($NoOutputReceipts) { $null } else { Start-PruneOutputRun -Output $out -Producer $script:runner -GeneratedNames $declared }
try {
    foreach ($source in @($script:govSource, $script:modSource, $script:projSource, $script:testSource)) {
        $relative = [IO.Path]::GetRelativePath($script:project, $source).Replace('\', '/')
        $result.sources[$relative] = Get-Sha256 $source
    }
    $result.sources['tests/test_work_governor_clockbudget.ps1'] = Get-Sha256 $script:runner
    $result.sources['tools/prune_local_outputs.ps1'] = Get-Sha256 (Join-Path $script:project 'tools\prune_local_outputs.ps1')
    $result.sources['tools/prune_local.ps1'] = Get-Sha256 (Join-Path $script:project 'tools\prune_local.ps1')
    $cscInfo = Get-Item -LiteralPath $script:csc
    $result.sources['toolchain/csc'] = [ordered]@{
        path = $script:csc; sha256 = Get-Sha256 $script:csc; bytes = $cscInfo.Length
        fileVersion = $cscInfo.VersionInfo.FileVersion; productVersion = $cscInfo.VersionInfo.ProductVersion
    }
    # Ledger first, before anything is generated.
    $ledger = [ordered]@{
        schema = 'issue8-dsh-clockbudget-ledger-v1'
        fixture = $out
        scope = $run.record.output
        purpose = 'offline behaviour evidence for the per-frame creation quota re-arm and for the frame clock quantum'
        capacityBefore = [ordered]@{ scope = $result.capacity.scopeBefore; treeLocal = $null; treeBuild = $null }
        entries = @(
            @{ name = 'wgcb-framesource.cs'; kind = 'generated-cs'; producer = 'tests/test_work_governor_clockbudget.ps1'; regeneration = 'rerun this runner on the same source hashes'; purpose = "Update() interval shape extracted from $modRelative" },
            @{ name = 'wgcb-norearm.cs'; kind = 'generated-cs'; producer = 'tests/test_work_governor_clockbudget.ps1'; regeneration = 'rerun this runner'; purpose = 'pre-fix governor source (re-arm call deleted) used as the negative control' },
            @{ name = 'wgcb-nopeak.cs'; kind = 'generated-cs'; producer = 'tests/test_work_governor_clockbudget.ps1'; regeneration = 'rerun this runner'; purpose = 'governor source with the creation peak publication removed (negative control)' },
            @{ name = 'wgcb-noquota.cs'; kind = 'generated-cs'; producer = 'tests/test_work_governor_clockbudget.ps1'; regeneration = 'rerun this runner'; purpose = 'governor source with the creation quota refusal removed (negative control)' },
            @{ name = 'wgcb-main.exe|wgcb-norearm.exe|wgcb-nopeak.exe|wgcb-noquota.exe'; kind = 'generated-exe'; producer = 'csc v4.0.30319'; regeneration = 'rerun this runner'; purpose = 'private CLR test binaries; not deployed anywhere' },
            @{ name = 'wgcb-main.log|wgcb-norearm.log|wgcb-nopeak.log|wgcb-noquota.log|wgcb-compile.log'; kind = 'generated-log'; producer = 'tests/test_work_governor_clockbudget.ps1'; regeneration = 'rerun this runner'; purpose = 'run and compile output of the four binaries' },
            @{ name = 'run-start.json|run-completed.json|ledger.json|frame-source.json|cleanup.json|result.json'; kind = 'evidence'; producer = 'tests/test_work_governor_clockbudget.ps1'; regeneration = 'not required'; purpose = 'input identity, per-round ledger, cleanup and result records kept in local/' }
        )
        cleanupPlan = 'declared .cs/.exe/.log are regenerable single files under this scope; deletion only through tools/prune_local.ps1 schema 3 after this run completed'
    }
    Set-Content -LiteralPath (Join-Path $out 'ledger.json') -Value ($ledger | ConvertTo-Json -Depth 8) -Encoding UTF8

    # ------------------------------------------------- product frame shape ----
    $modLines = @(Get-Content -LiteralPath $script:modSource)
    $govLines = @(Get-Content -LiteralPath $script:govSource)
    $projLines = @(Get-Content -LiteralPath $script:projSource)

    $phaseNumbers = @{}
    foreach ($line in $govLines) {
        if ($line -match '^\s*public const int (Phase[A-Za-z]+)\s*=\s*(\d+);') {
            $phaseNumbers[$Matches[1]] = [int]$Matches[2]
        }
    }
    if ($phaseNumbers.Count -lt 10) { throw ('phase constants not found in ' + $script:govSource) }

    $updateIdx = Get-FirstLine $modLines 'private void Update\(\)' 0
    if ($updateIdx -lt 0) { throw "Update() not found in $modRelative" }
    $beginIdx = Get-FirstLine $modLines 'workGovernor\.BeginFrame\(' $updateIdx
    $endIdx = Get-FirstLine $modLines 'workGovernor\.EndFrame\(' ($beginIdx + 1)
    if ($beginIdx -lt 0 -or $endIdx -lt 0 -or $endIdx -le $beginIdx) { throw 'frame open/close not found in Update()' }

    $pairs = New-Object System.Collections.Generic.List[object]
    $pending = -1
    $pendingPhase = ''
    for ($i = $beginIdx; $i -lt $endIdx; $i++) {
        $line = $modLines[$i]
        if ($line -match 'workGovernor\.Enter\(FrameWorkGovernor\.(Phase[A-Za-z]+)') {
            if ($pending -ge 0) { throw ('nested Enter without Exit at line ' + ($i + 1)) }
            $pending = $i
            $pendingPhase = $Matches[1]
        } elseif ($line -match 'workGovernor\.Exit\(') {
            if ($pending -lt 0) { throw ('Exit without Enter at line ' + ($i + 1)) }
            $pairs.Add([ordered]@{ phase = $pendingPhase; enterLine = $pending + 1; exitLine = $i + 1; span = ($i - $pending + 1) })
            $pending = -1
        }
    }
    if ($pending -ge 0) { throw 'unclosed Enter in Update()' }
    if ($pairs.Count -lt 8) { throw ('only ' + $pairs.Count + ' Update() intervals extracted') }
    $spanTotal = 0
    foreach ($pair in $pairs) {
        if (-not $phaseNumbers.ContainsKey($pair.phase)) { throw ('unknown phase ' + $pair.phase) }
        $spanTotal += $pair.span
    }

    $frameSource = New-Object System.Text.StringBuilder
    [void]$frameSource.AppendLine("// Generated by tests/test_work_governor_clockbudget.ps1 from $modRelative.")
    [void]$frameSource.AppendLine('// Product Update() shape: phase id and relative source span of every workGovernor.Enter/Exit pair.')
    [void]$frameSource.AppendLine('public static partial class WorkGovernorClockBudgetTests')
    [void]$frameSource.AppendLine('{')
    [void]$frameSource.AppendLine('    private static readonly int[] UpdatePhases = new int[] { ' + (($pairs | ForEach-Object { $phaseNumbers[$_.phase] }) -join ', ') + ' };')
    [void]$frameSource.AppendLine('    private static readonly double[] UpdateSpans = new double[] { ' + (($pairs | ForEach-Object { $_.span }) -join ', ') + ' };')
    [void]$frameSource.AppendLine('    private const double UpdateSpanTotal = ' + $spanTotal + '.0;')
    [void]$frameSource.AppendLine('}')
    Set-Content -LiteralPath (Join-Path $out 'wgcb-framesource.cs') -Value $frameSource.ToString() -Encoding UTF8

    $result.frameShape = [ordered]@{
        modSource = $modRelative
        updateLine = $updateIdx + 1
        beginFrameLine = $beginIdx + 1
        endFrameLine = $endIdx + 1
        intervalCount = $pairs.Count
        spanTotal = $spanTotal
        intervals = $pairs.ToArray()
    }
    Set-Content -LiteralPath (Join-Path $out 'frame-source.json') -Value ($result.frameShape | ConvertTo-Json -Depth 6) -Encoding UTF8

    # --------------------------------------------------------- negative controls ----
    # The re-arm call is located inside the BeginFrame body, so this mutation keeps
    # working when the surrounding comment changes.
    $rearmMethodIdx = Get-FirstLine $govLines '^\s*public void BeginFrame\(double now\)\s*$' 0
    if ($rearmMethodIdx -lt 0) { throw 'MUTATION norearm: BeginFrame not found' }
    $rearmBodyEnd = -1
    for ($i = $rearmMethodIdx + 1; $i -lt $govLines.Count; $i++) {
        if ($govLines[$i] -match '^\s{8}\}\s*$') { $rearmBodyEnd = $i; break }
    }
    if ($rearmBodyEnd -lt 0) { throw 'MUTATION norearm: BeginFrame body end not found' }
    $rearmHits = New-Object System.Collections.Generic.List[int]
    for ($i = $rearmMethodIdx + 1; $i -lt $rearmBodyEnd; $i++) {
        if ($govLines[$i] -match '^\s*PublishCreatePeakAndRearm\(\);\s*$') { $rearmHits.Add($i) }
    }
    if ($rearmHits.Count -ne 1) { throw ('MUTATION norearm: ' + $rearmHits.Count + ' re-arm calls inside BeginFrame') }
    $norearmLines = @($govLines[0..($rearmHits[0] - 1)] + $govLines[($rearmHits[0] + 1)..($govLines.Count - 1)])
    Write-Mutant (Join-Path $out 'wgcb-norearm.cs') $norearmLines

    $peakHits = Get-MatchingLines $govLines '^\s*if \(createUsed\[i\] > createPeakPerFrame\[i\]\) createPeakPerFrame\[i\] = createUsed\[i\];\s*$'
    if ($peakHits.Count -ne 1) { throw ('MUTATION nopeak: anchor matched ' + $peakHits.Count + ' lines') }
    $nopeakLines = @($govLines[0..($peakHits[0] - 1)] + $govLines[($peakHits[0] + 1)..($govLines.Count - 1)])
    Write-Mutant (Join-Path $out 'wgcb-nopeak.cs') $nopeakLines

    $quotaHits = Get-MatchingLines $govLines '^\s*if \(createUsed\[createClass\] >= CreateQuota\[createClass\]\) return false;\s*$'
    if ($quotaHits.Count -ne 1) { throw ('MUTATION noquota: anchor matched ' + $quotaHits.Count + ' lines') }
    $quotaIndent = [regex]::Match($govLines[$quotaHits[0]], '^\s*').Value
    $noquotaLines = @($govLines[0..($quotaHits[0] - 1)] + ($quotaIndent + 'if (false) return false;') + $govLines[($quotaHits[0] + 1)..($govLines.Count - 1)])
    Write-Mutant (Join-Path $out 'wgcb-noquota.cs') $noquotaLines

    # Identity of every generated and compiled input, not just the product sources.
    $result.generatedInputs = [ordered]@{
        framesource = Get-Sha256 (Join-Path $out 'wgcb-framesource.cs')
        norearm = Get-Sha256 (Join-Path $out 'wgcb-norearm.cs')
        nopeak = Get-Sha256 (Join-Path $out 'wgcb-nopeak.cs')
        noquota = Get-Sha256 (Join-Path $out 'wgcb-noquota.cs')
    }
    $frameSourcePath = Join-Path $out 'wgcb-framesource.cs'
    $compiledInputs = [ordered]@{
        baseline = @($script:govSource, $script:testSource, $frameSourcePath)
        norearm = @((Join-Path $out 'wgcb-norearm.cs'), $script:testSource, $frameSourcePath)
        nopeak = @((Join-Path $out 'wgcb-nopeak.cs'), $script:testSource, $frameSourcePath)
        noquota = @((Join-Path $out 'wgcb-noquota.cs'), $script:testSource, $frameSourcePath)
    }
    $result.compiledInputs = [ordered]@{}
    foreach ($key in @($compiledInputs.Keys)) {
        $result.compiledInputs[$key] = @($compiledInputs[$key] | ForEach-Object {
            [ordered]@{ path = ([IO.Path]::GetRelativePath($script:project, $_)).Replace('\', '/'); sha256 = Get-Sha256 $_ }
        })
    }

    # --------------------------------------------------------------- build+run ----
    $compileLog = New-Object System.Collections.Generic.List[string]
    $baseline = Invoke-TestCase 'wgcb-main' $script:govSource $out $compileLog
    $norearmCase = Invoke-TestCase 'wgcb-norearm' (Join-Path $out 'wgcb-norearm.cs') $out $compileLog
    $nopeakCase = Invoke-TestCase 'wgcb-nopeak' (Join-Path $out 'wgcb-nopeak.cs') $out $compileLog
    $noquotaCase = Invoke-TestCase 'wgcb-noquota' (Join-Path $out 'wgcb-noquota.cs') $out $compileLog
    Set-Content -LiteralPath (Join-Path $out 'wgcb-compile.log') -Value ($compileLog.ToArray() -join "`n") -Encoding UTF8

    $baselineSummary = Get-TestSummary $baseline.text
    $result.baseline = [ordered]@{
        governor = "$govRelative (product source, unmodified)"
        compileExit = $baseline.compileExit
        runExit = $baseline.runExit
        checks = if ($baselineSummary) { $baselineSummary.checks } else { $null }
        failures = if ($baselineSummary) { $baselineSummary.failures } else { $null }
        cases = Get-CaseVerdicts $baseline.text
        lines = @($baseline.text -split "`n" | Where-Object { $_.Trim().Length -gt 0 })
    }
    if ($baseline.compileExit -ne 0) { $problems.Add('baseline did not compile') }
    if ($baseline.runExit -ne 0) { $problems.Add('baseline exit code ' + $baseline.runExit) }
    if (-not $baselineSummary) { $problems.Add('baseline produced no summary line') }
    else {
        if ($baselineSummary.checks -ne 8) { $problems.Add('baseline checks=' + $baselineSummary.checks + ' (expected 8)') }
        if ($baselineSummary.failures -ne 0) { $problems.Add('baseline failures=' + $baselineSummary.failures) }
    }

    $controls = New-Object System.Collections.Generic.List[object]
    $norearmFails = Get-FailedCases $norearmCase.text
    $nopeakFails = Get-FailedCases $nopeakCase.text
    $noquotaFails = Get-FailedCases $noquotaCase.text
    $controls.Add([ordered]@{ name = 'norearm (pre-fix governor)'; mutation = 'BeginFrame re-arm call deleted'; runExit = $norearmCase.runExit; timedOut = $norearmCase.timedOut; failedCases = $norearmFails })
    $controls.Add([ordered]@{ name = 'nopeak'; mutation = 'creation peak publication deleted'; runExit = $nopeakCase.runExit; timedOut = $nopeakCase.timedOut; failedCases = $nopeakFails })
    $controls.Add([ordered]@{ name = 'noquota'; mutation = 'creation quota refusal neutralised'; runExit = $noquotaCase.runExit; timedOut = $noquotaCase.timedOut; failedCases = $noquotaFails })
    $result.controls = $controls.ToArray()
    if ($baseline.timedOut -or $norearmCase.timedOut -or $nopeakCase.timedOut -or $noquotaCase.timedOut) {
        $problems.Add('a test binary hit the ' + $script:caseTimeoutMs + ' ms timeout; a terminated run is not a verdict')
    }
    if ($norearmCase.runExit -ne 1 -or @($norearmFails) -notcontains 'create-abort-rearm' -or @($norearmFails) -notcontains 'create-abort-continuous') {
        $problems.Add('negative control norearm did not fail both abort cases (exit=' + $norearmCase.runExit + ' failed=' + (@($norearmFails) -join ',') + ')')
    }
    if ($nopeakCase.runExit -ne 1 -or @($nopeakFails).Count -eq 0) {
        $problems.Add('negative control nopeak failed no case (exit=' + $nopeakCase.runExit + ')')
    }
    if ($noquotaCase.runExit -ne 1 -or @($noquotaFails) -notcontains 'create-quota-positive') {
        $problems.Add('negative control noquota did not fail create-quota-positive (exit=' + $noquotaCase.runExit + ')')
    }

    # ------------------------------------------------------------- wiring checks ----
    $fenceHits = New-Object System.Collections.Generic.List[string]
    for ($i = $beginIdx + 1; $i -lt $endIdx; $i++) {
        $line = $modLines[$i]
        if ($line -match '^\s*return\s*;' -or $line -match '\btry\s*$' -or $line -match '\btry\s*\{' -or
            $line -match '\bcatch\s*\(' -or $line -match '\bfinally\b' -or $line -match '^\s*throw\b') {
            $fenceHits.Add('line ' + ($i + 1) + ': ' + $line.Trim())
        }
    }
    $beginMethodIdx = Get-FirstLine $govLines '^\s*public void BeginFrame\(double now\)\s*$' 0
    $beginFrameRearm = $false
    if ($beginMethodIdx -ge 0) {
        $j = $beginMethodIdx + 1
        while ($j -lt $govLines.Count -and $govLines[$j] -notmatch '^\s{8}\}\s*$') {
            if ($govLines[$j] -match 'PublishCreatePeakAndRearm\(\);') { $beginFrameRearm = $true }
            $j++
        }
    }
    $result.wiring = [ordered]@{
        frameUnfenced = ($fenceHits.Count -eq 0)
        frameFenceHits = $fenceHits.ToArray()
        enemyConsumerLines = @(Get-MatchingLines $modLines 'TryConsumeCreate\(FrameWorkGovernor\.CreateClassEnemy\)')
        projectileConsumerLines = @(Get-MatchingLines $projLines 'TryConsumeCreate\(FrameWorkGovernor\.CreateClassProjectile(?:,\s*createStarted)?\)')
        beginFrameRearm = $beginFrameRearm
        outsideFrameRefusals = @(Get-MatchingLines $govLines '^\s*if \(!frameOpen\) return false;\s*$').Count
        enabledToggles = @(Get-MatchingLines $modLines 'workGovernor\.Enabled\s*=').Count
    }
    if (-not $result.wiring.frameUnfenced) { $problems.Add('Update() frame is now fenced or returns early; the abort trigger of create-abort-rearm must be revisited') }
    if (@($result.wiring.enemyConsumerLines).Count -lt 1 -or @($result.wiring.projectileConsumerLines).Count -lt 1) { $problems.Add('creation consumers not found in the product hooks') }
    if (-not $beginFrameRearm) { $problems.Add('BeginFrame does not re-arm the creation quota: the fix is not wired into the product source') }
    if ($result.wiring.outsideFrameRefusals -lt 1) { $problems.Add('TryConsumeCreate no longer refuses creations outside a frame') }

    # ------------------------------------------------------------ clock evidence ----
    $clockLines = @([regex]::Matches($baseline.text, '(?m)^\s*CLOCK .*$') | ForEach-Object { $_.Value.Trim() })
    $preciseLines = @([regex]::Matches($baseline.text, '(?m)^\s*CLOCK-PRECISE .*$') | ForEach-Object { $_.Value.Trim() })
    $clockPrecision = [ordered]@{
        lines = $clockLines
        preciseLines = $preciseLines
        legacyLongUptime = $null
        preciseLongUptime = $null
        gate = 'not-evaluated'
        requirement = 'the wired precise clock must be uptime-invariant; the legacy float model is kept as a historical red control, so a reproduced legacy defect is evidence about the probe, not about the product'
        model = 'synthetic: each interval gets a share of the frame time proportional to its source span; this is not live product timing'
    }
    $longMatch = [regex]::Match($baseline.text, 'CLOCK uptime=43200 step=(\S+) unionMin=(\S+) unionMax=(\S+) unionMean=(\S+) remainingMin=(\S+) grantsMin=(\d+) grantsMax=(\d+) zeroUnion=(\d+) zeroGrants=(\d+)/(\d+) overStep=(\d+)')
    if ($longMatch.Success) {
        $clockPrecision.legacyLongUptime = [ordered]@{
            uptimeSeconds = 43200
            stepMs = $longMatch.Groups[1].Value
            unionMinMs = $longMatch.Groups[2].Value
            unionMaxMs = $longMatch.Groups[3].Value
            unionMeanMs = $longMatch.Groups[4].Value
            remainingMinMs = $longMatch.Groups[5].Value
            grantsMin = [int]$longMatch.Groups[6].Value
            grantsMax = [int]$longMatch.Groups[7].Value
            invisibleFrames = [int]$longMatch.Groups[8].Value
            unservedFrames = [int]$longMatch.Groups[9].Value
            frames = [int]$longMatch.Groups[10].Value
            overStep = [int]$longMatch.Groups[11].Value
        }
    }
    $preciseMatch = [regex]::Match($baseline.text, 'CLOCK-PRECISE uptime=43200 measuredMs=(\S+) invisible=(\d+)/(\d+) overStep=(\d+) exact=(\w+)')
    if ($preciseMatch.Success) {
        $clockPrecision.preciseLongUptime = [ordered]@{
            uptimeSeconds = 43200
            measuredMs = $preciseMatch.Groups[1].Value
            invisibleFrames = [int]$preciseMatch.Groups[2].Value
            frames = [int]$preciseMatch.Groups[3].Value
            overStep = [int]$preciseMatch.Groups[4].Value
            exact = $preciseMatch.Groups[5].Value
        }
    }
    $legacyShowsDefect = [bool]($clockPrecision.legacyLongUptime -and
        ($clockPrecision.legacyLongUptime.invisibleFrames -gt 0 -or
         ($clockPrecision.legacyLongUptime.grantsMax - $clockPrecision.legacyLongUptime.grantsMin) -gt 0))
    $preciseIsClean = [bool]($clockPrecision.preciseLongUptime -and
        $clockPrecision.preciseLongUptime.exact -eq 'true' -and
        $clockPrecision.preciseLongUptime.invisibleFrames -eq 0 -and
        $clockPrecision.preciseLongUptime.overStep -eq 0)
    if ($legacyShowsDefect -and $preciseIsClean) { $clockPrecision.gate = 'legacy-defect-demonstrated+precise-clean' }
    elseif (-not $clockPrecision.legacyLongUptime -or -not $clockPrecision.preciseLongUptime) { $clockPrecision.gate = 'LINE-MISSING' }
    else { $clockPrecision.gate = 'CONTRAST-FAILED' }
    $result.clockPrecision = $clockPrecision
    if ($clockPrecision.gate -ne 'legacy-defect-demonstrated+precise-clean') { $problems.Add('clock precision contrast ' + $clockPrecision.gate) }

    if ($problems.Count -eq 0) { $outcome = 'PASS' }
} catch {
    $failure = $_.Exception.Message
    $problems.Add('runner exception: ' + $failure)
    $outcome = 'FAIL'
} finally {
    $cleanup = [ordered]@{
        schema = 'issue8-dsh-clockbudget-cleanup-v1'
        fixture = $out
        scope = $run.record.output
        finishedAtUtc = [datetime]::UtcNow.ToString('o')
        fixtureRootResolved = $null
        ancestorReparsePoints = @()
        ownFixtureProcesses = @()
        dependencyDrift = @()
        capacity = [ordered]@{
            scopeBefore = $result.capacity.scopeBefore
            scopeAfter = $null
            treeLocalAfter = $null
            treeBuildAfter = $null
            attribution = 'scope-only: shared local/ and build/ totals are deliberately not measured this round'
        }
        declaredResiduals = @()
        residuals = @()
        blocked = $false
        note = 'declared .cs/.exe/.log stay until tools/prune_local.ps1 schema 3 executes; this runner never deletes'
    }
    try {
        $fixtureFull = [System.IO.Path]::GetFullPath($out)
        $cleanup.fixtureRootResolved = $fixtureFull
        $expectedRoot = [System.IO.Path]::GetFullPath((Join-Path $script:project 'local'))
        if (-not $NoOutputReceipts -and -not $fixtureFull.StartsWith($expectedRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw ('fixture root is not under local/: ' + $fixtureFull)
        }
        $cursor = $fixtureFull
        while ($cursor) {
            $item = Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue
            if ($item -and (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) { $cleanup.ancestorReparsePoints += $cursor }
            $parent = Split-Path -Parent $cursor
            if (-not $parent -or $parent -eq $cursor) { break }
            $cursor = $parent
        }
        $ownProcesses = @()
        try {
            $candidates = @(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop |
                Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.Contains($fixtureName) })
            foreach ($candidate in $candidates) { $ownProcesses += ($candidate.Name + ':' + $candidate.ProcessId) }
        } catch {
            $ownProcesses += ('SCAN-FAILED: ' + $_.Exception.Message)
        }
        $cleanup.ownFixtureProcesses = $ownProcesses
        foreach ($key in @($result.sources.Keys)) {
            $value = $result.sources[$key]
            $sourcePath = $null
            $before = $null
            if ($value -is [string]) { $before = $value; $sourcePath = Join-Path $script:project $key }
            elseif ($value -is [System.Collections.IDictionary]) { $before = $value['sha256']; $sourcePath = $value['path'] }
            if (-not $sourcePath -or -not (Test-Path -LiteralPath $sourcePath)) { continue }
            if ($before -and $before -cne (Get-Sha256 $sourcePath)) { $cleanup.dependencyDrift += ($key + ' changed during the run') }
        }
        $generatedMap = [ordered]@{ framesource = 'wgcb-framesource.cs'; norearm = 'wgcb-norearm.cs'; nopeak = 'wgcb-nopeak.cs'; noquota = 'wgcb-noquota.cs' }
        if ($result.generatedInputs) {
            foreach ($key in @($generatedMap.Keys)) {
                $generatedPath = Join-Path $out $generatedMap[$key]
                if ((Test-Path -LiteralPath $generatedPath) -and (Get-Sha256 $generatedPath) -cne $result.generatedInputs[$key]) {
                    $cleanup.dependencyDrift += ('generated input ' + $key + ' changed during the run')
                }
            }
        }
        foreach ($declaredName in $declared) {
            $path = Join-Path $out $declaredName
            if (Test-Path -LiteralPath $path) {
                if ($NoOutputReceipts) {
                    # Temp 夹具在仓库外，回执身份不可用：就地记录同样的 path/bytes/sha256。
                    $item = Get-Item -LiteralPath $path -Force
                    $cleanup.declaredResiduals += [pscustomobject]@{ path = $path; bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
                } else {
                    $cleanup.declaredResiduals += (Get-PruneOutputIdentity $path $script:project)
                }
            }
        }
        $cleanup.capacity.scopeAfter = Get-Capacity $out
        $result.capacity.scopeAfter = $cleanup.capacity.scopeAfter
        if ($cleanup.ancestorReparsePoints.Count -gt 0) { throw ('reparse point in the fixture ancestry: ' + ($cleanup.ancestorReparsePoints -join ', ')) }
        if (@($ownProcesses | Where-Object { $_ -like 'SCAN-FAILED*' }).Count -gt 0) { throw ('process scan failed: ' + ($ownProcesses -join ', ')) }
        if ($ownProcesses.Count -gt 0) { throw ('a process of this run is still alive: ' + ($ownProcesses -join ', ')) }
        if ($cleanup.dependencyDrift.Count -gt 0) { throw ('source drift during the run: ' + ($cleanup.dependencyDrift -join '; ')) }
    } catch {
        $blocked = $true
        $blockReason = $_.Exception.Message
        $cleanup.blocked = $true
        $outcome = 'FAIL'
    }
    # Each finalisation step is independent: a failure in one must not skip the
    # receipt or the result record, and every failure keeps the run non-zero.
    $finalizeErrors = New-Object System.Collections.Generic.List[string]
    try {
        Set-Content -LiteralPath (Join-Path $out 'cleanup.json') -Value ($cleanup | ConvertTo-Json -Depth 8) -Encoding UTF8
    } catch {
        $finalizeErrors.Add('cleanup.json: ' + $_.Exception.Message)
    }
    $result.cleanup = $cleanup
    try {
        if ($run) { $result.receipt = Complete-PruneOutputRun -Run $run -Outcome $outcome }
    } catch {
        $blocked = $true
        if (-not $blockReason) { $blockReason = 'receipt completion failed' }
        $result.receipt = [ordered]@{ error = $_.Exception.Message }
        $finalizeErrors.Add('receipt: ' + $_.Exception.Message)
    }
    foreach ($finalizeError in $finalizeErrors) { $problems.Add('finalize: ' + $finalizeError) }
    if ($finalizeErrors.Count -gt 0) { $outcome = 'FAIL' }
    $result.problems = $problems.ToArray()
    $result.outcome = $outcome
    try {
        Set-Content -LiteralPath (Join-Path $out 'result.json') -Value ($result | ConvertTo-Json -Depth 8) -Encoding UTF8
    } catch {
        $blocked = $true
        if (-not $blockReason) { $blockReason = 'result.json write failed' }
        $outcome = 'FAIL'
        Write-Host ('FINALIZE-FAILED result.json: ' + $_.Exception.Message)
    }

    Write-Host ''
    Write-Host '== issue #8 clock/budget offline evidence =='
    Write-Host ('fixture        : ' + $out)
    Write-Host ('baseline       : compile=' + $result.baseline.compileExit + ' run=' + $result.baseline.runExit + ' checks=' + $result.baseline.checks + ' failures=' + $result.baseline.failures)
    foreach ($verdict in @($result.baseline.cases)) { Write-Host ('  ' + $verdict) }
    foreach ($control in @($result.controls)) {
        Write-Host ('  control ' + $control.name + ' exit=' + $control.runExit + ' failed=' + ((@($control.failedCases) -join ',')))
    }
    foreach ($line in @($clockLines)) { Write-Host ('  ' + $line) }
    foreach ($line in @($preciseLines)) { Write-Host ('  ' + $line) }
    Write-Host ('wiring         : unfenced=' + $result.wiring.frameUnfenced + ' rearm=' + $result.wiring.beginFrameRearm + ' consumers=' + @($result.wiring.enemyConsumerLines).Count + '/' + @($result.wiring.projectileConsumerLines).Count + ' outsideRefusal=' + $result.wiring.outsideFrameRefusals)
    Write-Host ('cleanup        : scope ' + $cleanup.capacity.scopeBefore.bytes + 'B/' + $cleanup.capacity.scopeBefore.files + 'f -> ' + $cleanup.capacity.scopeAfter.bytes + 'B/' + $cleanup.capacity.scopeAfter.files + 'f (this round only)')
    Write-Host 'tree context   : scope-only this round (shared local/ and build/ totals deliberately not measured)'
    Write-Host ('problems       : ' + $problems.Count)
    foreach ($problem in $problems) { Write-Host ('  - ' + $problem) }
    Write-Host ('outcome        : ' + $outcome)
    if ($blocked) { Write-Host ('BLOCKED        : ' + $blockReason) }
}

if ($blocked) { exit 2 }
if ($outcome -ne 'PASS') { exit 1 }
exit 0
