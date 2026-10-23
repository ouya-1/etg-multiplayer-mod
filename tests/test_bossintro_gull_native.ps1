#requires -Version 7.0
# #80: Gatling Gull presentation (entrance feathers, landing, crow outro) in one repeatable,
# parameterised two-peer native window. Shape mirrors the sibling boss-presentation entries
# (tests/test_bossintro_blobulord_native.ps1): one window, several independent repeats, each with its
# own receipt, and one wrapper-level summary.
#
# One repeat = one real two-peer launch that drives the original entrance
# (GatlingGullIntroDoer.TriggerSequence), the real death chain (HealthHaver.ApplyDamage) and the
# original outro (GatlingGullOutroDoer.TriggerSequence, the entry BossKillCam.EndSequence calls).
# Default: 3 Performance repeats (the ticket's performance axis) + 1 Motion repeat (phase/spawn detail
# cross-check only; the two axes are never mixed).
#
# Hard bounds: the whole window is capped at 30 minutes. A repeat that is not started before the cap,
# or a repeat whose runner or peer receipts fail, ends the window with INVALID / partial receipts and
# no automatic retry.
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateRange(1,8)][int]$Repeats = 3,
    [ValidateRange(0,4)][int]$MotionRepeats = 1,
    [ValidateRange(15,90)][int]$Seconds = 90,
    [ValidateRange(5,30)][int]$MaxMinutes = 30,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$instance = 'bossintro-gull'
$recordPath = Join-Path $PSScriptRoot 'projectile-instances\bossintro-gull.json'
$driverPath = Join-Path $PSScriptRoot 'RealPlayBossPresentationGull.cs'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.issue_id -ne 80 -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.native_entry.seconds -ne 90) {
    throw 'Gull presentation native entry is not admitted as recorded.'
}
if ([string]::IsNullOrEmpty($record.native_entry.wrapper) -or
    $record.native_entry.wrapper -cne 'tests/test_bossintro_gull_native.ps1') {
    throw 'The record does not name this wrapper.'
}
$static = [ordered]@{
    schema = 1; issue = 80; projectileId = 'PRJ-BOSS-PRESENTATION-GULL-NORMAL'; case = $instance
    branch = 'gull-normal'; seconds = $Seconds; repeats = $Repeats; motionRepeats = $MotionRepeats
    instanceCaseSha256 = $recordHash
    wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256 = (Get-FileHash -LiteralPath $runnerPath).Hash
    driverSha256 = (Get-FileHash -LiteralPath $driverPath).Hash
    driverPresent = (Test-Path -LiteralPath $driverPath)
    measurements = @('Performance', 'Motion')
}
if ($ValidateOnly) {
    $static.status = 'VALIDATED_NOT_RUN'
    $static.recordNativeStatus = $record.native_status
    $static.recordVerification = $record.verification
    $static | ConvertTo-Json -Depth 8
    return
}
if ([string]::IsNullOrEmpty($ProductPath) -or [string]::IsNullOrEmpty($Out)) {
    throw 'ProductPath and Out are required for a launch window.'
}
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
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash) {
    throw 'ProductPath must match its successful retained source-bound manifest.'
}
foreach ($name in @('GIT_CONFIG_KEY_0', 'GIT_CONFIG_VALUE_0', 'GIT_CONFIG_COUNT')) {
    [Environment]::SetEnvironmentVariable($name, $null, 'Process')
}
$null = New-Item -ItemType Directory -Path $Out
$null = New-Item -ItemType Directory -Path (Join-Path $Out 'runs')
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $Out 'formal-save-backup'
$null = New-Item -ItemType Directory -Path $backup
$before = @(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
$deadline = (Get-Date).AddMinutes($MaxMinutes)
$receipt = [ordered]@{
    schema = 1; issue = 80; projectileId = 'PRJ-BOSS-PRESENTATION-GULL-NORMAL'; case = $instance
    mode = 'Native'; status = 'INCOMPLETE'; seconds = $Seconds; repeats = $Repeats; motionRepeats = $MotionRepeats
    head = (git -C $project rev-parse HEAD)
    productSourceCommit = $manifest.baseline.head; productPath = $ProductPath; productSha256 = $productHash
    productManifest = @{ path = $manifestPath; sha256 = (Get-FileHash -LiteralPath $manifestPath).Hash
        sources = $manifest.identityFence.sources.digest; sourceCount = $manifest.identityFence.sources.count }
    instanceCaseSha256 = $recordHash; wrapperSha256 = $static.wrapperSha256
    runnerSha256 = $static.runnerSha256; driverSha256 = $static.driverSha256
    startedAt = (Get-Date).ToString('o'); deadline = $deadline.ToString('o')
    instrumented = @(
        'explicit GatlingGullIntroDoer.TriggerSequence entry (arena is an ENTRANCE room with no boss trigger zone)',
        'the fixture supplies the native coop landing spots (m_idealStartingPositions) because the arena has no connected neighbour; no room graph, exit definition or trigger zone is fabricated',
        'explicit GatlingGullOutroDoer.TriggerSequence entry (arena has no kill cam)',
        'the boss is killed only through HealthHaver.ApplyDamage(allowCorpse: true)',
        'fixture health is exactly 100, never refilled, and is restored at teardown',
        'these are harness-side accommodations, not product behavior; the product channel itself is observed, never driven'
    )
    externalMonitoring = [ordered]@{ mode = 'none'; started = $false
        note = 'No WPR / PresentMon / sampler process is started by this wrapper; the runner receipts carry no external monitoring.' }
    runs = @()
}
function Test-GullPeerReceipt {
    param($Peer, [string]$Measurement)
    if ($Peer.schema -ne 1 -or $Peer.issue -ne 80 -or $Peer.instanceId -cne $instance) {
        throw "Peer $($Peer.role) published an unexpected receipt identity."
    }
    if ($Peer.performance.measurement -cne $Measurement) {
        throw "Peer $($Peer.role) measured '$($Peer.performance.measurement)' but this repeat asked for '$Measurement'."
    }
    if (-not $Peer.validated -or -not $Peer.passed -or $Peer.harnessFailed) {
        throw "Peer $($Peer.role) presentation checks failed (harness=$($Peer.harnessFailed) reason=$($Peer.harnessReason))."
    }
    if (-not ($Peer.arenaRequested -and $Peer.arenaIdentityOk -and $Peer.arenaEntrance)) {
        throw "Peer $($Peer.role) did not run in its own verified fixture arena."
    }
    foreach ($name in @('objectExists', 'screenVisible', 'peersSync', 'performance')) {
        $group = $Peer.groups.$name
        if ($null -eq $group) { throw "Peer $($Peer.role) published no '$name' conclusion group." }
        if (-not $group.passed) { throw "Peer $($Peer.role) conclusion group '$name' did not pass." }
        if (@($group.checks).Count -eq 0) { throw "Peer $($Peer.role) conclusion group '$name' has no checks." }
    }
    if (@($Peer.unobserved).Count -ne 0) {
        throw "Peer $($Peer.role) left required observations unobserved: $((@($Peer.unobserved)) -join '; ')"
    }
    if ([int]$Peer.performance.frameDrops -ne 0) {
        throw "Peer $($Peer.role) dropped $($Peer.performance.frameDrops) frame row(s)."
    }
    if ($Peer.capturesTruncated) { throw "Peer $($Peer.role) exhausted its capture budget." }
}
$repeatIndex = 0
$run = $null
try {
    foreach ($measurement in @(@{ Name = 'Performance'; Count = $Repeats }, @{ Name = 'Motion'; Count = $MotionRepeats })) {
        for ($i = 0; $i -lt [int]$measurement.Count; $i++) {
            if ((Get-Date) -ge $deadline) {
                $receipt.status = 'INVALID'
                $receipt.truncated = $true
                $receipt.truncationReason = "window cap ($MaxMinutes min) reached before repeat $($repeatIndex + 1)"
                break
            }
            $repeatIndex++
            $tag = ('r{0:D2}-{1}' -f $repeatIndex, $measurement.Name.ToLowerInvariant())
            $runOut = Join-Path (Join-Path $Out 'runs') $tag
            $run = [ordered]@{
                runId = [guid]::NewGuid().ToString('N'); index = $repeatIndex; measurement = $measurement.Name
                startedAt = (Get-Date).ToString('o'); status = 'RUNNING'; nativeRun = (Join-Path $runOut 'native')
                argv = @(); candidateSha256 = $productHash; deployedSha256 = $null; cameraView = $null
                windowSeconds = $Seconds; roles = @(); drops = $null; inputRestored = $null
                externalMonitoring = $receipt.externalMonitoring; instrumented = $receipt.instrumented
                uncovered = @(); peerSummaries = $null
            }
            $arguments = @('-NoProfile', '-File', $runnerPath,
                '-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived', '-ProductPath', $ProductPath,
                '-ProjectileInstance', $instance, '-ProjectileInstanceArena', '-ProjectileSeconds', $Seconds,
                '-ProjectileCount', 1, '-ProjectileObservation', $measurement.Name, '-ProjectileFrameRate', 60,
                '-OutputDirectory', $run.nativeRun, '-RoleCount', 2, '-DifferentCharacters',
                '-ClockSource', 'product', '-CameraView', 'room', '-GraphicsBackend', 'native',
                '-GraphicsThreading', 'default', '-ScreenshotCapture', 'unity', '-TimeoutSeconds', 600)
            $run.argv = $arguments
            & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $runOut 'runner.log')
            $childExit = $LASTEXITCODE
            $run.childExit = $childExit
            if ($childExit -ne 0) { throw "Native runner exited $childExit in $tag; inspect its runner.log." }
            $native = Get-Content -LiteralPath (Join-Path $run.nativeRun 'result.json') -Raw | ConvertFrom-Json
            if ((Get-FileHash -LiteralPath (Join-Path $run.nativeRun 'inputs\projectile-instance.json')).Hash -cne $recordHash -or
                (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash) { throw 'Frozen input changed.' }
            $run.cameraView = $native.cameraView
            $run.deployedSha256 = $native.installedHash
            $run.roles = @($native.roles)
            $a = Get-Content -LiteralPath (Join-Path $run.nativeRun 'A\projectile-instance.json') -Raw | ConvertFrom-Json
            $b = Get-Content -LiteralPath (Join-Path $run.nativeRun 'B\projectile-instance.json') -Raw | ConvertFrom-Json
            Test-GullPeerReceipt -Peer $a -Measurement $measurement.Name
            Test-GullPeerReceipt -Peer $b -Measurement $measurement.Name
            if ($a.role -cne 'A' -or $b.role -cne 'B') { throw 'Native peer roles are not A/B.' }
            if ($a.arenaLayoutHash -cne $b.arenaLayoutHash -or $a.arenaIdentity -cne $b.arenaIdentity -or
                $a.arenaRoomIndex -ne $b.arenaRoomIndex) { throw 'Native peer arena identities differ.' }
            if (-not $a.triggerExplicit -or [int]$a.triggerFrame -lt 0 -or -not $a.deathSeen -or -not $a.deathViaHealthHaver) {
                throw 'The authority did not record the explicit entrance trigger and the real HealthHaver death.'
            }
            if ([int]$a.introPhaseMax -lt 14) { throw "The native entrance did not reach phase 14 (max=$($a.introPhaseMax))." }
            if ([int]$a.introPhaseRowsDropped -ne 0 -or [int]$a.introUnknownPhase -ne 0) {
                throw 'The entrance phase counter left its own range or dropped a phase row.'
            }
            if ([int]$a.crowSpawned -ne 100 -or -not $a.outroPresent -or -not $a.outroTriggered) {
                throw "The original outro did not spawn its 100 crows from a real corpse (spawned=$($a.crowSpawned))."
            }
            if (-not $a.outroEnded -or -not $a.outroBodyHidden) {
                throw 'The authority outro did not end with a hidden body inside the window.'
            }
            if (-not $a.landingShakeSeen -or -not $a.featherShakeSeen) {
                throw 'The authority never observed its own phase 9 landing shake and/or phase 11 feather shake.'
            }
            if ((@($a.audio | Where-Object { $_.event -ceq 'Play_ANM_Gull_Outro_01' })).Count -lt 1) {
                throw 'The authority never observed the original outro audio event.'
            }
            if ([int]$a.hostBossFramesProduced -lt 1 -or [int]$a.hostOutroFramesProduced -lt 1) {
                throw 'The authority produced no boss state frames and/or no gull outro frames.'
            }
            if (-not ([int]$b.clientIntroFrames -gt 0) -or [int]$b.clientBossFrames -lt 1 -or [int]$b.clientOutroFrames -lt 1) {
                throw 'The client received no intro/outro presentation frames from the product.'
            }
            if ([int]$b.clientNativeRunningFrames -ne 0) {
                throw "The client ran the original GatlingGullIntroDoer itself (frames=$($b.clientNativeRunningFrames))."
            }
            if ([math]::Abs([int]$a.introPhaseMax - [int]$b.clientPhaseSeen) -gt 1) {
                throw "The client's highest replicated phase $($b.clientPhaseSeen) is more than one behind the authority's $($a.introPhaseMax)."
            }
            if ([int]$b.clientBirdsPeak -lt 1 -or -not $b.clientBodyHidden) {
                throw "The client never drew the crow replica or never hid the body (peak=$($b.clientBirdsPeak) hidden=$($b.clientBodyHidden))."
            }
            if (-not ($b.clientLifetimeEnded -or [int]$b.clientBirdsFinal -eq 0)) {
                throw 'The client outro replica never ended inside the window.'
            }
            if ([int]$b.clientOutroErrors -ne 0) { throw "The client outro decoder reported $($b.clientOutroErrors) error(s)." }
            # Crow positions at peak are sampled on both peers for the wrapper's cross-peer delta.
            $hostPositions = @($a.crows)
            $clientPositions = @()
            if (@($b.clientCrowSamples).Count -gt 0) { $clientPositions = @((@($b.clientCrowSamples)[0]).positions) }
            $run.crowPeakHost = [int]$a.crowSpawned
            $run.crowPeakClient = [int]$b.clientBirdsPeak
            $run.crowPositionRows = @{ host = $hostPositions.Count; client = $clientPositions.Count }
            $run.drops = @{ A = [int]$a.performance.frameDrops; B = [int]$b.performance.frameDrops }
            $run.inputRestored = (@(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count -eq 0)
            $run.uncovered = @((@($a.uncovered) + @($b.uncovered)) | Select-Object -Unique)
            $run.peerSummaries = @(
                [ordered]@{ role = 'A'; status = $a.status; phaseMax = [int]$a.introPhaseMax; crowSpawned = [int]$a.crowSpawned
                    p95 = [double]$a.performance.p95; max = [double]$a.performance.max
                    landingShake = $a.landingShakeSeen; featherShake = $a.featherShakeSeen
                    captures = @(@($a.captures | Where-Object landed).Count) }
                [ordered]@{ role = 'B'; status = $b.status; clientPhaseSeen = [int]$b.clientPhaseSeen
                    birdsPeak = [int]$b.clientBirdsPeak; bodyHidden = $b.clientBodyHidden
                    lifetimeEnded = $b.clientLifetimeEnded; outroErrors = [int]$b.clientOutroErrors }
            )
            $run.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
            $run.completedAt = (Get-Date).ToString('o')
            $run | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $runOut 'case-result.json') -Encoding utf8NoBOM
            $receipt.runs += $run
        }
        if ($receipt.status -eq 'INVALID') { break }
    }
    if ($receipt.status -ne 'INVALID') { $receipt.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
} catch {
    $receipt.status = 'INVALID'
    $receipt.error = $_.Exception.ToString()
    if ($repeatIndex -gt 0 -and $receipt.runs.Count -lt $repeatIndex -and $null -ne $run) {
        $run.status = 'INVALID'
        $run.error = $_.Exception.Message
        $receipt.runs += $run
    }
    throw
} finally {
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit = $audit; $receipt.backup = $backup
    $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 22 | Set-Content -LiteralPath (Join-Path $Out 'receipt.json') -Encoding utf8NoBOM
    if ($receipt.status -ne 'NATIVE_OBSERVED_REVIEW_REQUIRED') { throw "Gull native window ended $($receipt.status)." }
}
$receipt | ConvertTo-Json -Depth 22
