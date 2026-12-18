#requires -Version 7.0
# U6 floor progression: a two-peer native 1..5 run. The driver only changes floors through the
# foyer door and the native post-boss elevator/exit door; this wrapper passes the network-degradation
# environment contract to both child processes and records the two ends' NET-EMULATION lines.
#
# -Seconds is the per-floor readiness/observation budget handed to the driver. The runner timeout is
# derived from it (Floors * Seconds + 180, capped at the runner's 1800 s bound); no floor is skipped.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(1,6)][int]$Floors = 5,
    [ValidateRange(30,900)][int]$Seconds = 300,
    # Additive A/B knob: forwarded to the child runner; default 90 keeps ordinary floor runs unchanged.
    [ValidateRange(5,240)][int]$ProjectileSeconds = 90,
    # Additive A/B knob: explicit child timeout override; default 420 is only used when the caller
    # passes this parameter (ordinary runs keep the derived Floors*Seconds+180 bound below).
    [ValidateRange(60,1800)][int]$TimeoutSeconds = 420,
    [ValidateRange(0,60000)][int]$NetLatencyMs = 0,
    [ValidateRange(0,60000)][int]$NetJitterMs = 0,
    [ValidateRange(0,100)][int]$NetLossPct = 0,
    # Test-only: seconds to hold both peers in the foyer before the run starts and again before the
    # party-door walk (applied twice, so the total hold is 2x this value). 0 = previous behaviour.
    [ValidateRange(0,600)][int]$FoyerDwell = 0,
    [int]$NetSeed = 0,
    # 'off' runs the identical floor progression with TeammatePresentationCapture never started; it is
    # the A/B control for the recorder's own allocation share.
    [ValidateSet('on','off')][string]$TeammateCapture = 'on',
    # #269b E1 (additive): pass the #270 probe capture profile through to the child runner.
    # Default Full keeps the argv below byte-for-byte; Performance/Motion only append
    # '-ProbeProfile <value>'. Performance refuses -TeammateCapture on (child runner guard).
    [ValidateSet('Full','Performance','Motion')][string]$ProbeProfile = 'Full',
    # R4 additive: explicitly enable real combat + enemy projectiles on the child. Default off keeps
    # the historical argv unchanged; Full is required because Performance refuses heavy capture.
    [switch]$CombatCapture
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
# #269b E1: fail closed before the save backup / environment contract when the caller asks for
# a capture profile the child runner refuses (etg-test-lab/offline/Infrastructure/run_real_play_probe.ps1 asserts this too).
if ($ProbeProfile -eq 'Performance' -and $TeammateCapture -ne 'off') {
    throw 'ProbeProfile Performance requires -TeammateCapture off; the child runner refuses the combination.'
}
if ($CombatCapture -and $ProbeProfile -ne 'Full') {
    throw 'CombatCapture requires -ProbeProfile Full; Performance refuses heavy capture (run_real_play_probe.ps1:76-80).'
}
$project = (Join-Path $PSScriptRoot '../..')
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing EtG detected; nothing launched.' }
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'ProductPath is not a file.' }
$productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
$runnerTimeout = [Math]::Min(1800, [Math]::Max(360, ($Floors * $Seconds) + 180 + (2 * $FoyerDwell)))
$timeoutOverridden = $PSBoundParameters.ContainsKey('TimeoutSeconds')
$effectiveTimeout = if ($timeoutOverridden) { $TimeoutSeconds } else { $runnerTimeout }
$timeoutClamped = (($Floors * $Seconds) + 180 + (2 * $FoyerDwell)) -gt 1800
$netNames = @('ETGM_NET_LATENCY_MS','ETGM_NET_JITTER_MS','ETGM_NET_LOSS_PCT','ETGM_NET_SEED')
$netRequested = [ordered]@{
    ETGM_NET_LATENCY_MS = $NetLatencyMs
    ETGM_NET_JITTER_MS = $NetJitterMs
    ETGM_NET_LOSS_PCT = $NetLossPct
    ETGM_NET_SEED = $NetSeed
}
$netPrevious = @{}
$receipt = [ordered]@{
    schema = 1; mode = 'NativeFloorProgression'; status = 'INCOMPLETE'
    floors = $Floors; seconds = $Seconds; foyerDwell = $FoyerDwell
    projectileSeconds = $ProjectileSeconds; timeoutSeconds = $effectiveTimeout; timeoutOverride = $timeoutOverridden
    netLatencyMs = $NetLatencyMs; netJitterMs = $NetJitterMs
    netLossPct = $NetLossPct; netSeed = $NetSeed
    netEnvironment = [ordered]@{ contract = 'ETGM_NET_* inherited by both child processes'
        values = $netRequested; restored = $false }
    probeProfile = $ProbeProfile
    profileChoiceDeviation = 'profile-choice: Full+CombatCapture instead of Performance+TeammateCapture-off; same-run A/B overhead is constant across arms, CombatCapture is the on-screen evidence source'
    head = (git -C $project rev-parse HEAD)
    productPath = $ProductPath; productSha256 = $productHash
    wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256 = (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    startedAt = (Get-Date).ToString('o')
    nativeRun = (Join-Path $Out 'native')
    runnerTimeoutSeconds = $effectiveTimeout; runnerTimeoutDerived = $runnerTimeout; runnerTimeoutClamped = $timeoutClamped
    gameLaunched = $false; nativeAcceptance = 'REVIEW_REQUIRED'
    # #245: null on every PASS path; filled from the native logs before any failure throw below.
    failureEvidence = $null
    # #245 lane-b1 (additive): five-floor repro readouts, filled by Update-FiveFloorReproReceipt from
    # etg-test-lab/support/FiveFloorReproEvidence.ps1 on the PASS path and on every failure path. PASS/FAIL, argv,
    # the timeout formula and cameraView are untouched; failureEvidence keeps its own shape.
    runSeed = $null; floor4Seed = $null; floor4Rooms = $null; floor4Fingerprint = $null
    floor4Route = @(); warpEvents = @(); reproPrecondition = $null; failureSignature = $null
    # #245: room-wide camera per the 2026-10-22 22:39 global directive; the wrapper decides, and the
    # probe only echoes cameraView into result.json (zoom/viewport are not recorded -> UNCOVERED).
    cameraView = 'room'
    cameraViewSource = 'wrapper'
    cameraViewNote = 'room-wide per sisyphus 2026-10-22 22:39 global directive; zoom/viewport not recorded by probe (UNCOVERED)'
    nativeCameraView = $null
}
$null = New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
# #245: pure, never-throwing aggregator shared with the offline harness.
. (Join-Path $PSScriptRoot '../offline/World/FloorProgressionFailureEvidence.ps1')
# #245 lane-b1: pure, read-only five-floor repro reader (R2 precondition + R3 verdict); additive.
. (Join-Path $PSScriptRoot '../support/FiveFloorReproEvidence.ps1')
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $Out 'formal-save-backup'
$null = New-Item -ItemType Directory -Path $backup
$before = @(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
# Set the degradation contract only after every pre-launch refusal has passed, and restore it in the
# finally block below so a caller's process environment is not changed by a refused run.
foreach ($name in $netNames) {
    $netPrevious[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    [Environment]::SetEnvironmentVariable($name,
        ([string]$netRequested[$name]), 'Process')
}
function Get-NetEmulationLines([string]$Runtime) {
    $files = [Collections.Generic.List[string]]::new()
    $main = Join-Path $Runtime 'BepInEx/LogOutput.log'
    if (Test-Path -LiteralPath $main) { $files.Add($main) }
    $logDir = Join-Path $Runtime 'BepInEx/plugins/etgm_logs'
    if (Test-Path -LiteralPath $logDir) {
        foreach ($file in @(Get-ChildItem -LiteralPath $logDir -File -Filter '*.log' -ErrorAction SilentlyContinue)) {
            $files.Add($file.FullName)
        }
    }
    $seen = [Collections.Generic.HashSet[string]]::new()
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($file in $files) {
        try {
            foreach ($line in [IO.File]::ReadLines($file)) {
                if ($line -match 'NET-EMULATION' -and $seen.Add($line)) { $lines.Add($line) }
            }
        } catch {
            # A missing/held diagnostic log is recorded as zero lines, never a run failure.
        }
    }
    return @($lines)
}
function Get-NetNumber([string]$Line, [string]$Key) {
    if ([string]::IsNullOrWhiteSpace($Line)) { return $null }
    $match = [regex]::Match($Line, [regex]::Escape($Key) + '=(-?\d+)')
    if ($match.Success) { return [int]$match.Groups[1].Value }
    return $null
}
function Get-NetEmulationReceipt([string]$Runtime) {
    $lines = @(Get-NetEmulationLines $Runtime)
    $enabled = @($lines | Where-Object { $_ -match 'NET-EMULATION enabled side=out ' } | Select-Object -First 1)
    $stats = @($lines | Where-Object { $_ -match 'NET-EMULATION side=out ' } | Select-Object -Last 1)
    $line = if ($enabled.Count) { $enabled[0] } elseif ($stats.Count) { $stats[0] } else { '' }
    $allZero = ($NetLatencyMs -eq 0 -and $NetJitterMs -eq 0 -and $NetLossPct -eq 0)
    $matches = $null
    if (-not $allZero) {
        if ($enabled.Count -eq 0) { $matches = $false }
        else {
            $matches = ((Get-NetNumber $enabled[0] 'latencyMs') -eq $NetLatencyMs) -and
                ((Get-NetNumber $enabled[0] 'jitterMs') -eq $NetJitterMs) -and
                ((Get-NetNumber $enabled[0] 'lossPct') -eq $NetLossPct) -and
                ((Get-NetNumber $enabled[0] 'seed') -eq $NetSeed)
        }
    }
    return [ordered]@{
        present = ($lines.Count -gt 0); lineCount = $lines.Count
        enabled = ($enabled.Count -gt 0); startupLine = $(if ($enabled.Count) { $enabled[0] } else { $null })
        statsLine = $(if ($stats.Count) { $stats[0] } else { $null })
        requestedLatencyMs = (Get-NetNumber $line 'latencyMs')
        requestedJitterMs = (Get-NetNumber $line 'jitterMs')
        requestedLossPct = (Get-NetNumber $line 'lossPct')
        requestedSeed = (Get-NetNumber $line 'seed')
        matchesRequest = $matches
        lines = $lines
    }
}
# The fixture receipt is written through Unity JsonUtility, which silently drops arrays of private
# nested classes: floors[]/departures[]/assemblies[] never appear in floor-progression.json (verified
# on every run so far - build/native237-floors-clean12b native/A/floor-progression.json is 696 bytes
# and has no "floors" key even though the fixture assigns receipt.floors at
# etg-test-lab/offline/World/RealPlayFloorProgressionInstance.cs:832). The same per-floor evidence is published as
# floor-progression.tsv next to the receipt and as PROGRESSION-DEPART lines in realplay.log, so the
# wrapper reads those two instead of the missing JSON arrays.
function Get-FloorProgressionTsv([string]$Runtime, [string]$Role) {
    $path = Join-Path (Join-Path $Runtime $Role) 'floor-progression.tsv'
    if (-not (Test-Path -LiteralPath $path)) { throw "Floor progression TSV missing for $Role." }
    $lines = @(Get-Content -LiteralPath $path)
    if ($lines.Count -lt 2) { throw "Floor progression TSV has no rows for $Role." }
    $names = @($lines[0] -split ([char]9))
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 1; $i -lt $lines.Count; $i++) {
        if ([string]::IsNullOrWhiteSpace($lines[$i])) { continue }
        $cells = @($lines[$i] -split ([char]9))
        if ($cells.Count -ne $names.Count) { throw "Floor progression TSV row $i is malformed for $Role." }
        $row = @{}
        for ($c = 0; $c -lt $names.Count; $c++) { $row[$names[$c]] = $cells[$c] }
        $rows.Add([pscustomobject]@{
            floor = [int]$row['floor']; passed = ($row['passed'] -eq 'True')
            floorCounter = [int]$row['floorCounter']; foyer = ($row['foyer'] -eq 'True')
            nativeFloorReady = ($row['nativeFloorReady'] -eq 'True')
            readyUtc = $row['readyUtc']; peerReadyUtc = $row['peerReadyUtc']; loadingObservedUtc = ''
            fingerprint = $row['fingerprint']; peerFingerprint = $row['peerFingerprint']
            dungeonSha = $row['dungeonSha']; peerDungeonSha = $row['peerDungeonSha']
            descriptorToLoadStartMs = $row['descriptorToLoadStartMs']
            startupTimerMs = $row['startupTimerMs']; startupSnapshotWaitMs = $row['startupSnapshotWaitMs']
            startupPrepareMs = $row['startupPrepareMs']
            hostReadyToClientReadyMs = $row['hostReadyToClientReadyMs']
            criteria = $row['criteria']; failure = ''
            localBuilder = ''; timingHostLine = ''; timingClientLine = ''
            hostPeerReadyLine = ''; clientReadySentLine = ''
            transitionLines = 0; transitionTerminalLine = ''
        })
    }
    return @($rows | Sort-Object floor)
}
function Get-FloorDepartureRows([string]$Runtime, [string]$Role) {
    $log = Join-Path (Join-Path $Runtime $Role) 'realplay.log'
    if (-not (Test-Path -LiteralPath $log)) { return @() }
    $rows = [Collections.Generic.List[object]]::new()
    foreach ($line in [IO.File]::ReadLines($log)) {
        $m = [regex]::Match($line, 'PROGRESSION-DEPART floor=(\d+) role=(\S+) kind=(\S+) object=(\S*) counterAfter=(\S+)')
        if ($m.Success) {
            $rows.Add([pscustomobject]@{ floor = [int]$m.Groups[1].Value; role = $m.Groups[2].Value
                kind = $m.Groups[3].Value; objectName = $m.Groups[4].Value
                counterAfter = $m.Groups[5].Value })
        }
    }
    return @($rows)
}
# #245 lane-b1 additive: refresh the eight repro readouts from the helper. The helper is read-only
# and returns a value on every path, so a helper fault can never change the wrapper's own decision or
# replace its original error text; only a helper fault adds the fiveFloorReproError key.
function Update-FiveFloorReproReceipt {
    try {
        $childExit = 0
        if ($receipt.Contains('childExit')) { $childExit = [int]$receipt.childExit }
        $evidence = Get-FiveFloorReproEvidence -NativeRun $receipt.nativeRun -Out $Out -ChildExit $childExit -RunnerLogPath (Join-Path $Out 'runner.log')
        $receipt.runSeed = $evidence.runSeed
        $receipt.floor4Seed = $evidence.floor4Seed
        $receipt.floor4Rooms = $evidence.floor4Rooms
        $receipt.floor4Fingerprint = $evidence.floor4Fingerprint
        $receipt.floor4Route = @($evidence.floor4Route)
        $receipt.warpEvents = @($evidence.warpEvents)
        $receipt.reproPrecondition = $evidence.reproPrecondition
        $receipt.failureSignature = $evidence.failureSignature
    } catch {
        $receipt.fiveFloorReproError = $_.Exception.Message
    }
}
$pwsh = (Get-Process -Id $PID).Path
if ([string]::IsNullOrWhiteSpace($pwsh) -or -not (Test-Path -LiteralPath $pwsh)) {
    $pwsh = (Get-Command pwsh -ErrorAction Stop).Source
}
try {
    $arguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-FloorProgression','-ProgressionFloors',$Floors,'-ProgressionSeconds',$Seconds,
        '-FoyerDwell',$FoyerDwell,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity',
        '-ProjectileSeconds',$ProjectileSeconds,'-TimeoutSeconds',$effectiveTimeout,'-TeammateCapture',$TeammateCapture)
    # #269b E1: one additive line. With the default Full this is a no-op, so the argv above is
    # byte-for-byte the historical argv; only Performance/Motion append the profile switch.
    if ($ProbeProfile -ne 'Full') { $arguments += @('-ProbeProfile',$ProbeProfile) }
    # R4: forward the two child switches the floor wrapper previously dropped; both are opt-in and
    # add no argv unless -CombatCapture is present, so old launches stay byte-for-byte unchanged.
    if ($CombatCapture) { $arguments += @('-Combat','-ProjectileMotionTrace') }
    & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) {
        $receipt.failureEvidence = Get-FloorProgressionFailureEvidence -NativeRun $receipt.nativeRun -Out $Out -ChildExit ([int]$LASTEXITCODE) -RunnerLogPath (Join-Path $Out 'runner.log')
        Update-FiveFloorReproReceipt
        throw "Native runner exited $LASTEXITCODE; inspect runner.log. failureEvidence $(Format-FloorProgressionFailureEvidenceSummary -Evidence $receipt.failureEvidence)"
    }
    $native = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw | ConvertFrom-Json
    $receipt.nativeCameraView = $native.cameraView
    if ($native.status -ne 'PASS' -or $native.floorProgression -ne $true -or
        $native.progressionFloors -ne $Floors -or $native.progressionSeconds -ne $Seconds) {
        $receipt.failureEvidence = Get-FloorProgressionFailureEvidence -NativeRun $receipt.nativeRun -Out $Out -ChildExit ([int]$receipt.childExit) -RunnerLogPath (Join-Path $Out 'runner.log')
        Update-FiveFloorReproReceipt
        throw "Native runner did not publish the requested floor-progression result: status=$($native.status) failure=$($native.failure) failureEvidence $(Format-FloorProgressionFailureEvidenceSummary -Evidence $receipt.failureEvidence)"
    }
    $receipt.gameLaunched = ([int]$native.launched -eq 2)
    $a = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A/floor-progression.json') -Raw | ConvertFrom-Json
    $b = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B/floor-progression.json') -Raw | ConvertFrom-Json
    $notPass = @($a,$b | Where-Object { $_.status -ne 'PASS' })
    if ($notPass.Count) {
        $receipt.failureEvidence = Get-FloorProgressionFailureEvidence -NativeRun $receipt.nativeRun -Out $Out -ChildExit ([int]$receipt.childExit) -RunnerLogPath (Join-Path $Out 'runner.log')
        Update-FiveFloorReproReceipt
        $details = @($notPass | ForEach-Object {
            "role=$($_.role) floor=$($_.failedFloor) failure=$($_.failure)" }) -join ' | '
        throw "Floor progression receipts are not a complete PASS: $details failureEvidence $(Format-FloorProgressionFailureEvidenceSummary -Evidence $receipt.failureEvidence)"
    }
    foreach ($peer in @($a,$b)) {
        if ($peer.role -notin @('A','B') -or
            [int]$peer.floorsRequested -ne $Floors -or [int]$peer.seconds -ne $Seconds) {
            throw "Floor progression receipt identity differs: role=$($peer.role) floors=$($peer.floorsRequested) seconds=$($peer.seconds)"
        }
        if ([long]$peer.layoutMismatches -ne 0) {
            throw "Floor progression layoutMismatches is not zero: role=$($peer.role) value=$($peer.layoutMismatches)"
        }
    }
    if ($a.role -cne 'A' -or $b.role -cne 'B') { throw 'Floor progression peer roles are not A/B.' }
    # The receipt has no floors[] array (see Get-FloorProgressionTsv); read the per-floor TSV.
    $floorsA = @(Get-FloorProgressionTsv $receipt.nativeRun 'A')
    $floorsB = @(Get-FloorProgressionTsv $receipt.nativeRun 'B')
    if ($floorsA.Count -ne $Floors -or $floorsB.Count -ne $Floors) {
        throw "Floor progression receipt floor count differs: A=$($floorsA.Count) B=$($floorsB.Count) requested=$Floors"
    }
    $perFloor = [Collections.Generic.List[object]]::new()
    for ($index = 0; $index -lt $Floors; $index++) {
        $n = $index + 1
        $fa = $floorsA[$index]
        $fb = $floorsB[$index]
        if ([int]$fa.floor -ne $n -or [int]$fb.floor -ne $n) {
            throw "Floor progression order differs at floor $n."
        }
        if (-not $fa.passed -or -not $fb.passed) {
            throw "Floor $n failed. A[$($fa.criteria)] $($fa.failure) B[$($fb.criteria)] $($fb.failure)"
        }
        if ([int]$fa.floorCounter -ne $n -or -not $fa.nativeFloorReady -or
            [int]$fb.floorCounter -ne $n -or -not $fb.nativeFloorReady) {
            throw "Floor $n did not reach both ends: A[floorCounter=$($fa.floorCounter),nativeFloorReady=$($fa.nativeFloorReady)] B[floorCounter=$($fb.floorCounter),nativeFloorReady=$($fb.nativeFloorReady)]"
        }
        if ($fa.fingerprint -cne $fb.fingerprint -or [string]::IsNullOrWhiteSpace($fa.fingerprint)) {
            throw "Floor $n FLOOR-FINGERPRINT differs: A=$($fa.fingerprint) B=$($fb.fingerprint)"
        }
        $dungeonShaAgree = ($fa.dungeonSha -ceq $fb.dungeonSha -and
            -not [string]::IsNullOrWhiteSpace($fa.dungeonSha))
        # The FLOOR-TIMING line text lives in the receipt's missing floors[] array; the numbers it
        # carries (descriptorToLoadStartMs and the startup split below) survive in the TSV and the
        # per-floor equality that matters is checked right after this block.
        if ([string]::IsNullOrWhiteSpace($fa.descriptorToLoadStartMs) -or
            [string]::IsNullOrWhiteSpace($fa.startupTimerMs) -or
            [string]::IsNullOrWhiteSpace($fa.startupSnapshotWaitMs) -or
            [string]::IsNullOrWhiteSpace($fa.startupPrepareMs)) {
            throw "Floor $n client startup split is incomplete: descriptorToLoadStartMs=$($fa.descriptorToLoadStartMs) timerMs=$($fa.startupTimerMs) snapshotWaitMs=$($fa.startupSnapshotWaitMs) prepareMs=$($fa.startupPrepareMs)"
        }
        if ([string]::IsNullOrWhiteSpace($fa.hostReadyToClientReadyMs) -or
            $fa.hostReadyToClientReadyMs -cne $fb.hostReadyToClientReadyMs) {
            throw "Floor $n host-ready -> client-ready delta differs: A=$($fa.hostReadyToClientReadyMs) B=$($fb.hostReadyToClientReadyMs)"
        }
        $perFloor.Add([ordered]@{
            floor = $n
            hostFloorCounter = [int]$fa.floorCounter; clientFloorCounter = [int]$fb.floorCounter
            hostFoyer = [bool]$fa.foyer; clientFoyer = [bool]$fb.foyer
            hostNativeFloorReady = [bool]$fa.nativeFloorReady; clientNativeFloorReady = [bool]$fb.nativeFloorReady
            hostReadyUtc = $fa.readyUtc; clientReadyUtc = $fb.readyUtc
            hostLoadingObservedUtc = $fa.loadingObservedUtc; clientLoadingObservedUtc = $fb.loadingObservedUtc
            hostReadyToClientReadyMs = $fa.hostReadyToClientReadyMs
            fingerprint = $fa.fingerprint; dungeonSha = $fa.dungeonSha
            dungeonShaAgree = $dungeonShaAgree
            localBuilderHost = $fa.localBuilder; localBuilderClient = $fb.localBuilder
            timingHost = $fa.timingHostLine; timingClient = $fa.timingClientLine
            descriptorToLoadStartMs = $fa.descriptorToLoadStartMs
            startup = [ordered]@{ timerMs = $fa.startupTimerMs; snapshotWaitMs = $fa.startupSnapshotWaitMs
                prepareMs = $fa.startupPrepareMs }
            hostPeerReadyLine = $fa.hostPeerReadyLine; clientReadySentLine = $fa.clientReadySentLine
            transitionLineCount = [int]$fa.transitionLines
            transitionTerminal = $fa.transitionTerminalLine
            criteria = $fa.criteria; passed = $true
        })
    }
    # The receipt has no departures[] array either; the fixture logs PROGRESSION-DEPART per floor.
    $departuresA = @(Get-FloorDepartureRows $receipt.nativeRun 'A')
    $departuresB = @(Get-FloorDepartureRows $receipt.nativeRun 'B')
    if ($Floors -gt 1) {
        if ($departuresA.Count -ne ($Floors - 1) -or $departuresB.Count -ne ($Floors - 1)) {
            throw "Native departure evidence differs: A=$($departuresA.Count) B=$($departuresB.Count) expected=$($Floors - 1)"
        }
        foreach ($departure in @($departuresA + $departuresB)) {
            $allowedKinds = if ($Floors -ge 6 -and [int]$departure.floor -eq 5) {
                @('elevator','exit-door','bullet-hell')
            } else {
                @('elevator','exit-door')
            }
            if ([string]$departure.kind -notin $allowedKinds) {
                throw "Floor $($departure.floor) departure is not a native $($allowedKinds -join '/'): kind=$($departure.kind)"
            }
        }
    }
    $receipt.perFloor = @($perFloor)
    $receipt.departuresA = $departuresA
    $receipt.departuresB = $departuresB
    $receipt.netEmulation = [ordered]@{
        A = (Get-NetEmulationReceipt (Join-Path $receipt.nativeRun 'A'))
        B = (Get-NetEmulationReceipt (Join-Path $receipt.nativeRun 'B'))
    }
    $receipt.peerSummaries = @($a,$b)
    # #245 lane-b1 additive: PASS-path readouts; the helper never throws, so the PASS decision below is unchanged.
    Update-FiveFloorReproReceipt
    $receipt.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
}
catch {
    $receipt.status = 'FAIL_NATIVE'
    $receipt.error = $_.Exception.ToString()
    if (-not $receipt.Contains('childExit')) { $receipt.childExit = 0 }
    $receipt.failureEvidence = Get-FloorProgressionFailureEvidence -NativeRun $receipt.nativeRun -Out $Out -ChildExit ([int]$receipt.childExit) -RunnerLogPath (Join-Path $Out 'runner.log') -ErrorText $_.Exception.Message
    Update-FiveFloorReproReceipt
    throw
}
finally {
    foreach ($name in $netNames) {
        [Environment]::SetEnvironmentVariable($name, $netPrevious[$name], 'Process')
    }
    $receipt.netEnvironment.restored = $true
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit = $audit
    $receipt.backup = $backup
    $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt | ConvertTo-Json -Depth 24
