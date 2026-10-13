# Strict red / mutation control batch for the AuthoredAudio playback recovery contract (issue #13 / H).
#
# A variant only counts as "killed" when the whole conjunction holds:
#   * the review child compiled with no error, reached a confirmed terminal state and did not time out,
#   * the review receipt's source fence held (sourceBound, inputs.stable, inputs.changed empty),
#   * the receipt's cleanup held (fixtureRemoved, cleanup.blocked empty),
#   * the only problem the review runner reported is the expected suite failure, and
#   * the expected control names really failed, with the summary count matching the FAIL list.
# Infrastructure faults (bad source fence, blocked cleanup, timeout, compile error) are rejected instead
# of being counted as a kill, and are exercised by -SelfTestFault.
#
# The red source is pinned to one explicit commit and verified blob by blob (git hash-object against
# git rev-parse <commit>:src/<file>), never a drifting HEAD. Each mutant is one private copy of the live
# nine sources with exactly one changed file; the copy is verified against the batch's before-identity so
# a group can never span two source versions. The batch fences the live sources, both runners, the capture
# runner, the extraction tool and the fixture files before and after. Every variant runs through a bounded
# Start-Process with a recorded pid and start time, and cleanup re-checks those pids and the real
# dependents. It never scans old %TEMP%, local/ or build/ content.
param(
    [string]$Label = 'mutation',
    [string]$ResultPath = '',
    [string]$Baseline = '5acebfb8624139c151de01612154e43ca62c906c',
    [int]$ChildTimeoutSeconds = 300,
    [ValidateSet('', 'drift', 'badfence', 'badcleanup', 'timeout', 'compile')][string]$SelfTestFault = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$pwsh = (Get-Process -Id $PID).Path
$guid = [guid]::NewGuid().ToString('N')
if (!$ResultPath) { $ResultPath = Join-Path $project "local/issue13-audio-20261013/mutation-$guid.json" }
$ResultPath = [IO.Path]::GetFullPath($ResultPath)

$problems = New-Object 'System.Collections.Generic.List[string]'
function Add-Problem { param([string]$Text) $script:problems.Add($Text) }

function Assert-SafePath {
    param([string]$Path, [switch]$MustExist)
    $full = [IO.Path]::GetFullPath($Path)
    if (![IO.Path]::IsPathRooted($full)) { throw "not an absolute path: $Path" }
    if (!$full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "path must live under TEMP: $full"
    }
    if ($MustExist -and !(Test-Path -LiteralPath $full)) { throw "path is missing: $full" }
    $probe = New-Object IO.DirectoryInfo($full)
    if (!$MustExist) { $probe = $probe.Parent }
    while ($null -ne $probe) {
        if (($probe.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "reparse point in path ancestry: $($probe.FullName)"
        }
        if ($null -eq $probe.Parent) { break }
        $probe = $probe.Parent
    }
    return $full
}

function Get-Identity {
    param([string[]]$Paths)
    $list = @()
    foreach ($path in $Paths) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            $list += @{ path = $path; bytes = $null; sha256 = 'MISSING' }
            continue
        }
        try {
            $item = Get-Item -LiteralPath $path
            $list += @{ path = $item.FullName; bytes = $item.Length
                sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash }
        } catch {
            $list += @{ path = $path; bytes = $null; sha256 = "UNREADABLE: $($_.Exception.Message)" }
        }
    }
    return ,$list
}

function Compare-Identity {
    param($Before, $After)
    $changed = @()
    foreach ($entry in $Before) {
        $now = @($After | Where-Object { $_.path -eq $entry.path })[0]
        if ($null -eq $now) { $changed += "$($entry.path) vanished"; continue }
        if ($now.sha256 -ne $entry.sha256) { $changed += "$($entry.path) $($entry.sha256) -> $($now.sha256)" }
    }
    # A joined string, so an empty result can never come back as a phantom array element.
    return (@($changed) -join '; ')
}

# Real dependency check: no process image inside the fixture and no process whose command line still
# references it. It never allow-lists a process by name. Both enumerations are strict: a scan error must
# never be mistaken for "nobody is using the fixture", so it propagates and blocks the cleanup.
function Get-FixtureDependents {
    param([string]$Root)
    $found = @()
    $unreadable = 0
    foreach ($proc in @(Get-Process -ErrorAction Stop)) {
        try {
            if ($proc.Path -and $proc.Path.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase)) {
                $found += "image $($proc.ProcessName):$($proc.Id)"
            }
        } catch { $unreadable++ }
    }
    foreach ($cim in @(Get-CimInstance Win32_Process -ErrorAction Stop)) {
        $line = [string]$cim.CommandLine
        if ($line -and $line.IndexOf($Root, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $found += "commandline $($cim.Name):$($cim.ProcessId)"
        }
    }
    return [ordered]@{
        dependents = (@($found) -join '; ')
        unreadableImagePaths = $unreadable
        scanned = $true
    }
}

# Only "process not found" means gone, and a recycled pid is not our child: the recorded start time must
# match. Any other scan error blocks, it never reads as "no child".
function Test-ProcessGone {
    param([int]$ProcessId, [string]$Started)
    $proc = $null
    try { $proc = Get-Process -Id $ProcessId -ErrorAction Stop }
    catch [Microsoft.PowerShell.Commands.ProcessCommandException] { return $true }
    try { $start = $proc.StartTime.ToString('o') } catch { return $false }
    if ($start -eq $Started) { return $false }
    return $true
}

$names = @(
    'EtgMultiplayerAuthoredAudioCapture.cs', 'EtgMultiplayerAuthoredAudioEmitterLease.cs',
    'EtgMultiplayerAuthoredAudioJournal.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs',
    'EtgMultiplayerAuthoredAudioTransport.cs', 'EtgMultiplayerAuthoredAudioPlayback.cs',
    'EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerSteamBridge.cs'
)
$fixtureFiles = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'AuthoredAudio*.cs' -File |
    ForEach-Object { $_.FullName })
$reviewRunner = Join-Path $PSScriptRoot 'test_authored_audio_review.ps1'
$captureRunner = Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1'
$extractTool = Join-Path $project 'tools/extract_product_members.ps1'
# The batch fences the live sources (New-Variant reads them one by one), both runners, the extraction
# tool and the fixture files, before and after the whole batch.
$watched = @($names | ForEach-Object { Join-Path $project "src/$_" })
$watched += @($reviewRunner, $PSCommandPath, $captureRunner, $extractTool)
$watched += $fixtureFiles

# Each mutant must isolate exactly one changed file, and must be killed by these named controls.
$mutations = @(
    @{ name = 'm1-end-overtakes'
       expect = @('playback-held-end-waits-for-its-own-emitter',
                  'playback-held-position-and-end-order-after-register-failure')
       minFailures = 2
       edits = @{
        'if (authoredAudioPlaybackHold.ContainsKey(frame.EmitterLease))' =
        'if (authoredAudioPlaybackHold.ContainsKey(frame.EmitterLease) && frame.Kind != AuthoredAudioDeliveryWire.End)' } },
    @{ name = 'm2-hold-full-drops'
       expect = @('playback-wire-inbox-saturation-backpressures-and-recovers-without-loss')
       minFailures = 1
       edits = @{
        'if (authoredAudioPlaybackHeld >= AuthoredAudioPlaybackHoldLimit) return false;' =
        'if (authoredAudioPlaybackHeld >= AuthoredAudioPlaybackHoldLimit) { if (!authoredAudioInbox.Retire(stream, frame.Sequence)) return false; authoredAudioDeliveryNeedsBaseline = true; return true; }' } },
    @{ name = 'm3-post-replay'
       expect = @('playback-immutable-peek-and-exact-head-retirement',
                  'playback-budget-is-thirty-two-per-tick')
       minFailures = 8
       edits = @{
        "`n            if (!ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;" =
        "`n            if (!held && !ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;"
        '            return AuthoredAudioPlaybackCurrent(lease, stream);' =
        '            if (!AuthoredAudioPlaybackCurrent(lease, stream)) return false; return ConsumeAuthoredAudioPlayback(stream, frame, held);' } },
    @{ name = 'm4-order-inverted'
       expect = @('playback-held-order-preserved-per-emitter',
                  'playback-held-end-waits-for-its-own-emitter')
       minFailures = 3
       edits = @{ 'frames.Insert(0, packet);' = 'frames.Add(packet);' } },
    @{ name = 'm5-hold-no-rotation'
       expect = @('probe-hold-scheduling-does-not-starve-the-next-lease',
                  'playback-continuously-fed-lease-does-not-starve-other-leases')
       minFailures = 2
       edits = @{
        "`n                    authoredAudioPlaybackHoldOrder.RemoveAt(0);`n                    authoredAudioPlaybackHoldOrder.Add(id);" = '' } }
)
# The pinned red baseline fails the recovery contract it predates; the names below are the ones the
# batch observed and are re-checked on every run.
$redBaselineExpect = @(
    'playback-held-end-waits-for-its-own-emitter',
    'playback-wire-inbox-saturation-backpressures-and-recovers-without-loss',
    'playback-hold-full-applies-real-backpressure',
    'probe-hold-scheduling-does-not-starve-the-next-lease',
    'playback-continuously-fed-lease-does-not-starve-other-leases'
)

$fixture = Join-Path $tempRoot "i13-mut-$guid"
$null = Assert-SafePath -Path $fixture
$null = New-Item -ItemType Directory -Path $fixture
$fixture = Assert-SafePath -Path $fixture -MustExist

$started = Get-Date
$baselineCommit = ''; $baselinePins = @(); $baselinePinError = $null
$before = @(); $after = @(); $changed = ''; $identityError = $null
$runs = @(); $expectations = @(); $variantPins = @(); $batchError = $null
$startedPids = @()
$cleanupDone = $false; $resultDone = $false; $processScan = $null
$cleanupBlocked = @(); $fixtureRemoved = $false; $fixtureBytes = 0
$resultWritten = $false; $resultError = $null

function New-Variant {
    param([string]$Name, $Edits, [string[]]$Expect, [int]$MinFailures)
    $dir = Join-Path $script:fixture "$Name/src"
    $null = New-Item -ItemType Directory -Path $dir -Force
    foreach ($file in $names) { Copy-Item -LiteralPath (Join-Path $script:project "src/$file") -Destination $dir }
    # Every copy must match the batch's before-identity: a mid-copy source change would otherwise let one
    # group span two versions.
    $copied = @()
    foreach ($file in $names) {
        $copy = Join-Path $dir $file
        $hash = (Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash
        $origin = @($script:before | Where-Object { $_.path -eq (Join-Path $script:project "src/$file") })[0]
        $same = ($null -ne $origin -and $origin.sha256 -eq $hash)
        $copied += @{ file = $file; copied = $hash; live = if ($null -eq $origin) { $null } else { $origin.sha256 }
            matchesLive = $same }
    }
    $mismatch = @($copied | Where-Object { !$_.matchesLive })
    if ($mismatch.Count -gt 0) {
        throw "$Name copy does not match the batch before-identity: $($mismatch[0].file)"
    }
    $target = Join-Path $dir 'EtgMultiplayerAuthoredAudioPlayback.cs'
    $text = [IO.File]::ReadAllText($target)
    foreach ($entry in $Edits.GetEnumerator()) {
        $anchor = [regex]::Escape([string]$entry.Key)
        if (([regex]::Matches($text, $anchor)).Count -ne 1) {
            throw "$Name anchor not unique: $($entry.Key)"
        }
        $text = $text.Replace([string]$entry.Key, [string]$entry.Value)
    }
    if ($script:SelfTestFault -eq 'compile') {
        # Rejection control: the variant must fail to compile and therefore must not count as a kill.
        $text += "`nthis is not valid C#;`n"
    }
    [IO.File]::WriteAllText($target, $text, (New-Object Text.UTF8Encoding($false)))
    # After the edit exactly one file may differ from the live set, and it must be the mutation target.
    $differ = @()
    foreach ($file in $names) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $dir $file) -Algorithm SHA256).Hash
        $origin = @($script:before | Where-Object { $_.path -eq (Join-Path $script:project "src/$file") })[0]
        if ($null -eq $origin -or $hash -ne $origin.sha256) { $differ += $file }
    }
    $script:variantPins += [ordered]@{ name = $Name; files = $copied; changed = @($differ) }
    if ($differ.Count -ne 1 -or $differ[0] -ne 'EtgMultiplayerAuthoredAudioPlayback.cs') {
        throw "$Name does not isolate one variable: changed=$(@($differ) -join ',')"
    }
    return $dir
}

function Invoke-Variant {
    param([string]$Name, [string]$SourceDirectory, [bool]$MustFail, [string[]]$Expect, [int]$MinFailures)
    $resultFile = Join-Path $script:fixture "$Name.review.json"
    $stdout = Join-Path $script:fixture "$Name.review.out.log"
    $stderr = Join-Path $script:fixture "$Name.review.err.log"
    $timeout = $script:ChildTimeoutSeconds
    $extra = @()
    if ($script:SelfTestFault -eq 'badfence') { $extra = @('-SelfTestFault', 'binding') }
    elseif ($script:SelfTestFault -eq 'badcleanup') { $extra = @('-SelfTestFault', 'cleanup') }
    elseif ($script:SelfTestFault -eq 'timeout') { $timeout = 1 }
    $callArgs = @('-NoProfile', '-File', $script:reviewRunner, '-SourceDirectory', $SourceDirectory,
        '-Label', $Name, '-ResultPath', $resultFile, '-ChildTimeoutSeconds', $timeout) + $extra
    $quoted = @($callArgs | ForEach-Object { '"' + $_ + '"' })
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process -FilePath $script:pwsh -ArgumentList $quoted -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $reviewPid = $proc.Id
    $script:startedPids += [ordered]@{ name = $Name; pid = $reviewPid; started = $proc.StartTime.ToString('o') }
    # The review runner bounds its own child; this outer bound only stops a hung driver.
    $outerMs = ($timeout * 1000) + 180000
    $driverTerminal = $proc.WaitForExit($outerMs)
    if (!$driverTerminal) {
        Add-Problem "review driver for $Name exceeded $([int]($outerMs / 1000)) s and was killed"
        try { $proc.Kill($true) } catch { }
        $driverTerminal = $proc.WaitForExit(10000)
        if (!$driverTerminal) { Add-Problem "review driver for $Name still alive after kill: terminal state unconfirmed" }
    }
    $exit = $proc.ExitCode
    $watch.Stop()
    $lines = @(Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue) +
        @(Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue)
    $record = $null
    if (Test-Path -LiteralPath $resultFile) {
        try { $record = Get-Content -LiteralPath $resultFile -Raw | ConvertFrom-Json }
        catch { Add-Problem "variant $Name receipt unreadable: $($_.Exception.Message)" }
    }
    # --- strict acceptance -------------------------------------------------------------------
    $failNames = @()
    $problems = @()
    $infraProblems = @()
    $compileOk = $false; $terminalOk = $false; $fenceOk = $false; $cleanupOk = $false
    $infraOk = $false; $summaryOk = $false; $expectedOk = $false; $summary = ''
    if ($null -ne $record) {
        $failNames = @($record.failures | ForEach-Object { [regex]::Match("$_", '^FAIL\s+(\S+)').Groups[1].Value } |
            Where-Object { $_ })
        $problems = @($record.problems)
        $compileErrors = @($record.compileErrors)
        $compileOk = ($null -ne $record.childResult) -and ($record.childResult.compileExit -eq 0) -and
            ($compileErrors.Count -eq 0)
        $terminalOk = ($record.childTerminal -eq $true) -and ($record.childTimedOut -eq $false)
        $fenceOk = ($record.sourceBound -eq $true) -and ($record.inputs.stable -eq $true) -and
            [string]::IsNullOrEmpty([string]$record.inputs.changed)
        $cleanupOk = ($record.fixtureRemoved -eq $true) -and (@($record.cleanup.blocked).Count -eq 0)
        $summary = [string]$record.summary
        # A killed mutant legitimately makes the suite fail, which also makes the child exit non-zero.
        # Those problems are expected; every other problem is infrastructure and rejects the kill.
        $allowed = @('child exit code 1', 'child result testExit 1')
        $infraProblems = @($problems | Where-Object {
            $_ -notmatch '^suite reported failures:' -and !($MustFail -and ($allowed -contains $_)) })
        $infraOk = ($infraProblems.Count -eq 0)
        $summaryMatch = [regex]::Match($summary, 'failures=(\d+)')
        $summaryOk = ($summaryMatch.Success -and [int]$summaryMatch.Groups[1].Value -eq $failNames.Count)
        $missing = @($Expect | Where-Object { $failNames -notcontains $_ })
        $expectedOk = ($missing.Count -eq 0)
        if ($failNames.Count -lt $MinFailures) { $expectedOk = $false }
    } else {
        $missing = @($Expect)
    }
    $infraOk = $infraOk -and $driverTerminal
    $met = if ($MustFail) {
        ($exit -ne 0) -and ($failNames.Count -gt 0) -and $expectedOk -and $compileOk -and
        $terminalOk -and $fenceOk -and $cleanupOk -and $infraOk -and $summaryOk
    } else {
        ($exit -eq 0) -and ($failNames.Count -eq 0) -and $compileOk -and $terminalOk -and
        $fenceOk -and $cleanupOk -and $infraOk -and $summaryOk
    }
    $script:runs += [ordered]@{
        name = $Name; sourceDirectory = $SourceDirectory; reviewPid = $reviewPid
        reviewExit = $exit; reviewResult = $resultFile; reviewSeconds = [math]::Round($watch.Elapsed.TotalSeconds, 3)
        driverTerminal = $driverTerminal
        summary = $summary
        failures = [string[]]@($failNames)
        expected = [string[]]@($Expect)
        missingExpected = [string[]]@($missing)
        minFailures = $MinFailures
        compileOk = $compileOk; terminalOk = $terminalOk; fenceOk = $fenceOk; cleanupOk = $cleanupOk
        infraOk = $infraOk; summaryOk = $summaryOk; expectedOk = $expectedOk
        sourceBound = if ($null -eq $record) { $null } else { $record.sourceBound }
        fixtureRemoved = if ($null -eq $record) { $null } else { $record.fixtureRemoved }
        problems = [string[]]@($problems)
        infraProblems = [string[]]@($infraProblems)
    }
    $script:expectations += [ordered]@{ name = $Name; mustFail = $MustFail; failures = $failNames.Count
        exit = $exit; met = $met }
    Write-Output ("VARIANT {0} failures={1} exit={2} mustFail={3} met={4} compile={5} terminal={6} fence={7} cleanup={8} infra={9} expected={10}" -f `
        $Name, $failNames.Count, $exit, $MustFail, $met, $compileOk, $terminalOk, $fenceOk, $cleanupOk, $infraOk, $expectedOk)
    foreach ($line in @($failNames | Select-Object -First 4)) { Write-Output "  FAILNAME $line" }
    if ($missing.Count -gt 0) { Write-Output "  MISSING $(@($missing) -join ',')" }
    foreach ($line in @($problems | Where-Object { $_ -notmatch '^suite reported failures:' } |
        Select-Object -First 2)) { Write-Output "  INFRA $line" }
}

# --- stage 1: pinned baseline + batch fence before ------------------------------------------
try {
    $baselineCommit = (& git -C $project rev-parse "$Baseline^{commit}").Trim()
    if ($LASTEXITCODE -ne 0 -or !$baselineCommit) { throw "cannot resolve baseline $Baseline" }
    $paths = @($names | ForEach-Object { "src/$_" })
    $tar = Join-Path $fixture 'baseline.tar'
    & git -C $project archive --format=tar -o $tar $baselineCommit -- @paths
    if ($LASTEXITCODE -ne 0) { throw "git archive $baselineCommit failed" }
    $baselineDir = Join-Path $fixture 'baseline'
    $null = New-Item -ItemType Directory -Path $baselineDir
    & tar -xf $tar -C $baselineDir
    if ($LASTEXITCODE -ne 0) { throw 'tar extract failed' }
    $baselineSrc = Join-Path $baselineDir 'src'
    foreach ($name in $names) {
        $blob = (& git -C $project rev-parse "$baselineCommit`:src/$name").Trim()
        $file = Join-Path $baselineSrc $name
        if (!(Test-Path -LiteralPath $file)) { $baselinePins += @{ file = $name; blob = $blob; match = $false }; continue }
        $actual = (& git -C $project hash-object $file).Trim()
        $match = ($actual -eq $blob)
        $baselinePins += @{ file = $name; blob = $blob; actual = $actual; match = $match }
        if (!$match) { Add-Problem "baseline blob mismatch for $name" }
    }
    $before = Get-Identity -Paths $watched
    foreach ($entry in $before) {
        if ($entry.sha256 -eq 'MISSING') { Add-Problem "watched input missing before batch: $($entry.path)" }
        elseif ($entry.sha256 -like 'UNREADABLE*') { Add-Problem "watched input unreadable before batch: $($entry.path)" }
    }
    if ($SelfTestFault -eq 'drift') {
        # Rejection control for the batch fence itself: tamper with the recorded before-identity so the
        # after-comparison must report a drift. The live file is not touched.
        if ($before.Count -gt 0) { $before[0].sha256 = 'SELFTEST-TAMPERED' }
        else { Add-Problem 'selftest drift unavailable: no watched inputs' }
    }
} catch {
    $baselinePinError = $_.Exception.Message
    Add-Problem "baseline stage failed: $baselinePinError"
}

# Cleanup and the result are functions so one outer try/finally can guarantee both. Each stays
# independently fenced: an internal throw becomes a recorded problem, never an escape.
function Invoke-MutationCleanup {
    $script:cleanupDone = $true
    try {
        $script:fixture = Assert-SafePath -Path $script:fixture -MustExist
        $reparse = @(Get-ChildItem -LiteralPath $script:fixture -Recurse -Force -ErrorAction Stop |
            Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
        if ($reparse.Count -gt 0) { $script:cleanupBlocked += "reparse point inside fixture: $($reparse[0].FullName)" }
        $scan = Get-FixtureDependents -Root $script:fixture
        $script:processScan = $scan
        if ($scan.dependents) { $script:cleanupBlocked += "active dependent: $($scan.dependents)" }
        foreach ($child in $script:startedPids) {
            if (!(Test-ProcessGone -ProcessId $child.pid -Started $child.started)) {
                $script:cleanupBlocked += "started child $($child.name):$($child.pid) is still alive (terminal state unconfirmed)"
            }
        }
        $script:fixtureBytes = [int64](Get-ChildItem -LiteralPath $script:fixture -Recurse -File -ErrorAction Stop |
            Measure-Object -Property Length -Sum).Sum
        if ($script:cleanupBlocked.Count -eq 0) {
            Remove-Item -LiteralPath $script:fixture -Recurse -Force -ErrorAction Stop
        }
        if (Test-Path -LiteralPath $script:fixture) { $script:cleanupBlocked += 'fixture residue remains' }
        else { $script:fixtureRemoved = $true }
    } catch {
        $script:cleanupBlocked += "cleanup stage failed: $($_.Exception.Message)"
        if (Test-Path -LiteralPath $script:fixture) { $script:cleanupBlocked += 'fixture residue remains' }
    }
    foreach ($entry in $script:cleanupBlocked) { Add-Problem "cleanup blocked: $entry" }
}

function Write-MutationResult {
    $script:resultDone = $true
    try {
        $result = [ordered]@{
            schema = 'issue13-dsh-audio-mutation-run-v3'
            label = $script:Label
            guid = $script:guid
            started = $script:started.ToString('o')
            finished = (Get-Date).ToString('o')
            baseline = $script:baselineCommit
            baselineRequested = $script:Baseline
            baselinePins = $script:baselinePins
            baselineError = $script:baselinePinError
            selfTestFault = $script:SelfTestFault
            fixture = $script:fixture
            fixtureRemoved = $script:fixtureRemoved
            fixtureBytes = $script:fixtureBytes
            batchError = $script:batchError
            startedPids = $script:startedPids
            inputs = [ordered]@{ before = $script:before; after = $script:after
                changed = $script:changed; stable = [string]::IsNullOrEmpty($script:changed)
                error = $script:identityError }
            variantPins = $script:variantPins
            runs = $script:runs
            expectations = $script:expectations
            cleanup = [ordered]@{ verified = ($script:cleanupBlocked.Count -eq 0); removed = $script:fixtureRemoved
                bytes = $script:fixtureBytes; blocked = @($script:cleanupBlocked); processScan = $script:processScan }
            problems = @($script:problems)
            passed = ($script:problems.Count -eq 0)
            entryPoint = 'tests/test_authored_audio_mutation.ps1'
            scope = 'Offline CLR only: baseline sources pinned to one commit and verified blob by blob, plus private single-variable mutations, each compiled with .NET Framework csc and run in process. A variant only counts as killed when compile, terminal state, source fence, cleanup and the expected control names all hold. No Unity/Wwise native execution, no game start, no deployment, no DLL copy into local/. Old TEMP/local/build content is never scanned.'
        }
        $json = $result | ConvertTo-Json -Depth 8
        $stream = [IO.File]::Open($script:ResultPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($json)
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush()
        } finally { $stream.Dispose() }
        $script:resultWritten = $true
    } catch {
        $script:resultError = $_.Exception.Message
        Add-Problem "result stage failed: $script:resultError"
    }
}

# --- stages 2-4: one outer try/finally guarantees cleanup and the result --------------------
try {
    # --- stage 2: the variants --------------------------------------------------------------
    try {
        if ($baselinePinError) { throw "baseline unavailable: $baselinePinError" }
        Invoke-Variant -Name 'green-current' -SourceDirectory (Join-Path $project 'src') -MustFail $false `
            -Expect @() -MinFailures 0
        Invoke-Variant -Name 'red-baseline' -SourceDirectory $baselineSrc -MustFail $true `
            -Expect $redBaselineExpect -MinFailures 16
        foreach ($variant in $mutations) {
            $dir = New-Variant -Name $variant.name -Edits $variant.edits -Expect $variant.expect `
                -MinFailures $variant.minFailures
            Invoke-Variant -Name $variant.name -SourceDirectory $dir -MustFail $true `
                -Expect $variant.expect -MinFailures $variant.minFailures
        }
    } catch {
        $batchError = $_.Exception.Message
        Add-Problem "variant stage failed: $batchError"
    }
    foreach ($entry in @($expectations | Where-Object { !$_.met })) {
        Add-Problem "variant expectation unmet: $($entry.name) failures=$($entry.failures) exit=$($entry.exit)"
    }

    # --- stage 3: batch fence after, drift is fatal -----------------------------------------
    try {
        $after = Get-Identity -Paths $watched
        $changed = Compare-Identity -Before $before -After $after
        if ($changed) { Add-Problem "watched input drifted during the batch: $changed" }
    } catch {
        $identityError = $_.Exception.Message
        Add-Problem "batch fence stage (after) failed: $identityError"
    }

    Invoke-MutationCleanup
    Write-MutationResult
} catch {
    Add-Problem "unhandled stage error: $($_.Exception.Message)"
} finally {
    # The outer finally is the guarantee: even an unhandled stage error still cleans the fixture
    # and still writes the result receipt.
    if (!$cleanupDone) { Invoke-MutationCleanup }
    if (!$resultDone) { Write-MutationResult }
}

if ($resultWritten) { Write-Output "MUTATION_RESULT $ResultPath" }
$problems | ForEach-Object { Write-Output "PROBLEM $_" }
if ($problems.Count -gt 0) {
    Write-Error "mutation batch failed: $($problems.Count) problem(s); first=$($problems[0])"
    exit 1
}
if (!$resultWritten) {
    Write-Error "mutation batch failed: result not written ($resultError)"
    exit 1
}
exit 0
