#requires -Version 7.0
# #80: Gatling Gull presentation (entrance feathers, landing, crow outro) in one repeatable,
# parameterised two-peer native window.
#
# One repeat = one real two-peer launch that drives the original entrance
# (GatlingGullIntroDoer.TriggerSequence), the real death chain (HealthHaver.ApplyDamage) and the
# original outro (GatlingGullOutroDoer.TriggerSequence, the entry BossKillCam.EndSequence calls).
# Default: 3 Performance repeats (the ticket's performance axis) + 1 Motion repeat (phase/spawn detail
# cross-check only; the two axes are never mixed).
#
# This wrapper only binds identities (candidate DLL SHA, instance record SHA, argv), calls the existing
# runner, and re-checks the two peer receipts. It does not deploy, does not modify the product, does not
# join or close the ticket, and never retries an INVALID window automatically.
#
# 失败分类：INVALID(*)=夹具/收据/入口不成立（arena 身份、prefab 未找到、收据缺失、runner exit、期间超限）；
#          FAIL_NATIVE=收据成立但判据不成立。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
# 夹具侧 instrumented（非产品行为）：显式入场/退场触发、供给侧 coop 落点、真实 HealthHaver 死亡、
#          夹具血量 100；逐条发布在 receipt.json.instrumented，产品通道只观察不驱动。
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateRange(15,90)][int]$Seconds = 90,
    [ValidateRange(1,8)][int]$Repeats = 3,
    [ValidateRange(0,4)][int]$MotionRepeats = 1,
    [ValidateRange(5,30)][int]$MaxMinutes = 30,
    [ValidateRange(60,900)][int]$TimeoutSeconds = 600,
    [switch]$LaunchGame,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$issue = 80
$instance = 'bossintro-gull'
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot 'projectile-instances\bossintro-gull.json'
$driverPath = Join-Path $PSScriptRoot 'RealPlayBossPresentationGull.cs'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Gull instance record is missing.' }
if (-not (Test-Path -LiteralPath $driverPath -PathType Leaf)) { throw 'Gull driver is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.wrapper -cne 'tests/test_bossintro_gull_native.ps1' -or
    [int]$record.native_entry.seconds -ne 90) {
    throw 'Gull instance record is not admitted for this wrapper.'
}
$static = [ordered]@{
    schema = 1; issue = $issue; projectileId = 'PRJ-BOSS-PRESENTATION-GULL-NORMAL'; case = $instance
    branch = 'gull-normal'; seconds = $Seconds; repeats = $Repeats; motionRepeats = $MotionRepeats
    instanceCaseSha256 = $recordHash
    wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256 = (Get-FileHash -LiteralPath $runnerPath).Hash
    driverSha256 = (Get-FileHash -LiteralPath $driverPath).Hash
}
if ($ValidateOnly) {
    $static.status = 'VALIDATED_NOT_RUN'
    $static.recordNativeStatus = $record.native_status
    $static.recordVerification = $record.verification
    $static | ConvertTo-Json -Depth 8
    return
}
if ([string]::IsNullOrEmpty($ProductPath) -or [string]::IsNullOrEmpty($Out)) {
    throw 'ProductPath and Out are required for a compile or launch window.'
}
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$productSha = (Get-FileHash -LiteralPath $ProductPath).Hash
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (Test-Path -LiteralPath $outRoot) { throw 'Output directory already exists; use a fresh one.' }
$deadline = (Get-Date).AddMinutes($MaxMinutes)
$instrumented = @(
    'explicit GatlingGullIntroDoer.TriggerSequence entry (arena is an ENTRANCE room with no boss trigger zone)',
    'the fixture supplies the native coop landing spots (m_idealStartingPositions) because the arena has no connected neighbour; no room graph, exit definition or trigger zone is fabricated',
    'explicit GatlingGullOutroDoer.TriggerSequence entry (arena has no kill cam)',
    'the boss is killed only through HealthHaver.ApplyDamage(allowCorpse: true)',
    'fixture health is exactly 100, never refilled, and is restored at teardown',
    'these are harness-side accommodations, not product behavior; the product channel itself is observed, never driven'
)
$receipt = [ordered]@{
    schema = 1; issue = $issue; projectileId = 'PRJ-BOSS-PRESENTATION-GULL-NORMAL'; case = $instance
    mode = if ($CompileOnly) { 'CompileOnly' } else { 'Native' }; status = 'INCOMPLETE'
    seconds = $Seconds; repeats = $Repeats; motionRepeats = $MotionRepeats
    head = (git -C $project rev-parse HEAD)
    productPath = $ProductPath; productSha256 = $productSha
    instanceCaseSha256 = $recordHash; wrapperSha256 = $static.wrapperSha256
    runnerSha256 = $static.runnerSha256; driverSha256 = $static.driverSha256
    startedAt = (Get-Date).ToString('o'); deadline = $deadline.ToString('o')
    instrumented = $instrumented
    externalMonitoring = [ordered]@{ mode = 'none'; started = $false
        note = 'No WPR / PresentMon / sampler process is started by this wrapper; the runner receipts carry no external monitoring.' }
    runs = @()
}
function Test-GullPeerReceipt {
    param($Peer, [string]$Measurement)
    $role = $Peer.role
    if ($Peer.schema -ne 1 -or $Peer.issue -ne $issue -or $Peer.instanceId -cne $instance) {
        throw "Peer $role published an unexpected receipt identity."
    }
    if ($Peer.performance.measurement -ine $Measurement) {
        throw "Peer $role measured '$($Peer.performance.measurement)' but this repeat asked for '$Measurement'."
    }
    if (-not $Peer.validated -or -not $Peer.passed -or $Peer.harnessFailed) {
        throw "Peer $role presentation checks failed (harness=$($Peer.harnessFailed) reason=$($Peer.harnessReason))."
    }
    if (-not ($Peer.arenaRequested -and $Peer.arenaIdentityOk -and $Peer.arenaEntrance)) {
        throw "Peer $role did not run in its own verified fixture arena."
    }
    foreach ($name in @('objectExists', 'screenVisible', 'peersSync', 'performance')) {
        $group = $Peer.groups.$name
        if ($null -eq $group) { throw "Peer $role published no '$name' conclusion group." }
        if (-not $group.passed) { throw "Peer $role conclusion group '$name' did not pass." }
        if (@($group.checks).Count -eq 0) { throw "Peer $role conclusion group '$name' has no checks." }
    }
    if (@($Peer.unobserved).Count -ne 0) {
        throw "Peer $role left required observations unobserved: $((@($Peer.unobserved)) -join '; ')"
    }
    if ([int]$Peer.performance.frameDrops -ne 0) {
        throw "Peer $role dropped $([int]$Peer.performance.frameDrops) frame row(s)."
    }
    if ($Peer.capturesTruncated) { throw "Peer $role exhausted its capture budget." }
    if ([int]$Peer.introPhaseRowsDropped -ne 0 -or [int]$Peer.introUnknownPhase -ne 0) {
        throw "Peer $role dropped or invented an entrance phase row."
    }
}
function Assert-GullPairReceipts {
    param($A, $B, [string]$Measurement)
    if ($A.role -cne 'A' -or $B.role -cne 'B') { throw 'Native peer roles are not A/B.' }
    Test-GullPeerReceipt -Peer $A -Measurement $Measurement
    Test-GullPeerReceipt -Peer $B -Measurement $Measurement
    if ($A.arenaLayoutHash -cne $B.arenaLayoutHash -or $A.arenaIdentity -cne $B.arenaIdentity -or
        [int]$A.arenaRoomIndex -ne [int]$B.arenaRoomIndex) { throw 'Native peer arena identities differ.' }
    if (-not $A.triggerExplicit -or [int]$A.triggerFrame -lt 0 -or -not $A.deathSeen -or -not $A.deathViaHealthHaver) {
        throw 'The authority did not record the explicit entrance trigger and the real HealthHaver death.'
    }
    if ([int]$A.introPhaseMax -lt 14) { throw "The native entrance did not reach phase 14 (max=$($A.introPhaseMax))." }
    if ([int]$A.crowSpawned -ne 100 -or -not $A.outroPresent -or -not $A.outroTriggered) {
        throw "The original outro did not spawn its 100 crows from a real corpse (spawned=$($A.crowSpawned))."
    }
    if (-not $A.outroEnded -or -not $A.outroBodyHidden) {
        throw 'The authority outro did not end with a hidden body inside the window.'
    }
    if (-not $A.landingShakeSeen -or -not $A.featherShakeSeen) {
        throw 'The authority never observed its own phase 9 landing shake and/or phase 11 feather shake.'
    }
    if (@($A.audio | Where-Object { $_.event -ceq 'Play_ANM_Gull_Outro_01' }).Count -lt 1) {
        throw 'The authority never observed the original outro audio event.'
    }
    if ([int]$A.hostBossFramesProduced -lt 1 -or [int]$A.hostOutroFramesProduced -lt 1) {
        throw 'The authority produced no boss state frames and/or no gull outro frames.'
    }
    if (-not ([int]$B.clientIntroFrames -gt 0) -or [int]$B.clientBossFrames -lt 1 -or [int]$B.clientOutroFrames -lt 1) {
        throw 'The client received no intro/outro presentation frames from the product.'
    }
    if ([int]$B.clientNativeRunningFrames -ne 0) {
        throw "The client ran the original GatlingGullIntroDoer itself (frames=$($B.clientNativeRunningFrames))."
    }
    if ([math]::Abs([int]$A.introPhaseMax - [int]$B.clientPhaseSeen) -gt 1) {
        throw "The client's highest replicated phase $($B.clientPhaseSeen) is more than one behind the authority's $($A.introPhaseMax)."
    }
    if ([int]$B.clientBirdsPeak -lt 1 -or -not $B.clientBodyHidden) {
        throw "The client never drew the crow replica or never hid the body (peak=$($B.clientBirdsPeak) hidden=$($B.clientBodyHidden))."
    }
    # Termination itself is part of the peer's own verdict (peersSync requires clientLifetimeEnded or
    # a drained replica table). The product removes the replica when its lifetime finishes, so a probe
    # sample can legitimately miss the finished flag; accepting the drained case here must not become
    # an independent pass — the peer verdict above already failed if neither was observed.
    if (-not $B.clientLifetimeEnded -and [int]$B.clientOutroFrames -lt 1) {
        throw 'The client outro replica never produced frames inside the window.'
    }
    if ([int]$B.clientOutroErrors -ne 0) { throw "The client outro decoder reported $([int]$B.clientOutroErrors) error(s)." }
}
function Invoke-GullRunner {
    param([string]$RunDir, [string]$Measurement)
    $runnerArgs = @{
        ProductPath = $ProductPath
        OutputDirectory = $RunDir
        ProjectileInstance = $instance
        ProjectileInstanceArena = $true
        ProjectileSeconds = $Seconds
        ProjectileCount = 1
        ProjectileObservation = $Measurement
        ProbeProfile = $Measurement
        ProjectileFrameRate = 60
        RoleCount = 2
        DifferentCharacters = $true
        ClockSource = 'product'
        CameraView = 'room'
        GraphicsBackend = 'native'
        GraphicsThreading = 'default'
        ScreenshotCapture = 'unity'
        TimeoutSeconds = $TimeoutSeconds
    }
    if (-not $CompileOnly) {
        $runnerArgs.LaunchGame = $true
        $runnerArgs.UserAuthorizedLive = $true
        $runnerArgs.SaveProtectionWaived = $true
    }
    & $runnerPath @runnerArgs
}
$runnerExit = $null
$run = $null
try {
    $null = New-Item -ItemType Directory -Path $outRoot
    if ($CompileOnly) {
        $compileDir = Join-Path $outRoot 'compile'
        Invoke-GullRunner -RunDir $compileDir -Measurement 'Performance'
        $runnerExit = $LASTEXITCODE
        $fixture = Join-Path $compileDir 'RealPlayProbe.dll'
        $receipt.runnerExit = $runnerExit
        $receipt.compile = [ordered]@{
            expected = $fixture; exists = (Test-Path -LiteralPath $fixture)
            sha256 = if (Test-Path -LiteralPath $fixture) { (Get-FileHash -LiteralPath $fixture).Hash } else { $null }
            bytes = if (Test-Path -LiteralPath $fixture) { (Get-Item -LiteralPath $fixture).Length } else { $null }
        }
        # The compile verdict is the csc artefact only; runner-level rejection for missing run evidence
        # under compile-only is not a compile failure.
        $receipt.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        return
    }
    $null = New-Item -ItemType Directory -Path (Join-Path $outRoot 'runs')
    $repeatIndex = 0
    $plans = @(
        [pscustomobject]@{ Measurement = 'Performance'; Count = $Repeats },
        [pscustomobject]@{ Measurement = 'Motion'; Count = $MotionRepeats }
    )
    foreach ($plan in $plans) {
        for ($i = 0; $i -lt [int]$plan.Count; $i++) {
            if ((Get-Date) -ge $deadline) {
                $receipt.status = 'INVALID(truncated)'
                $receipt.truncated = $true
                $receipt.truncationReason = "window cap ($MaxMinutes min) reached before repeat $($repeatIndex + 1)"
                break
            }
            $repeatIndex++
            $tag = ('r{0:D2}-{1}' -f $repeatIndex, $plan.Measurement.ToLowerInvariant())
            $runDir = Join-Path (Join-Path $outRoot 'runs') $tag
            $run = [ordered]@{
                runId = [guid]::NewGuid().ToString('N'); index = $repeatIndex; measurement = $plan.Measurement
                startedAt = (Get-Date).ToString('o'); status = 'RUNNING'; nativeRun = (Join-Path $runDir 'native')
                seconds = $Seconds; candidateSha256 = $productSha; deployedSha256 = $null
                cameraView = 'room'; roles = @('A','B'); drops = $null; inputRestored = $null
                externalMonitoring = $receipt.externalMonitoring; instrumented = $receipt.instrumented
                uncovered = @(); peerSummaries = $null; runnerExit = $null; error = $null
            }
            $receipt.runs += $run
            Invoke-GullRunner -RunDir $runDir -Measurement $plan.Measurement
            $runnerExit = $LASTEXITCODE
            $run.runnerExit = $runnerExit
            # $LASTEXITCODE is recorded only for the ledger; the runner's own result.json is the gate
            # because an in-process script call reports failures as terminating errors, not exit codes.
            $nativePath = Join-Path $run.nativeRun 'result.json'
            if (-not (Test-Path -LiteralPath $nativePath)) {
                $run.status = 'INVALID(runner-result-missing)'
                throw "Native runner left no result.json in $tag."
            }
            $native = Get-Content -LiteralPath $nativePath -Raw | ConvertFrom-Json
            # Programmatic exit codes are not trustworthy across an in-process script call (a throw in
            # the runner propagates here instead), so the runner's own receipt is the gate.
            if ($native.status -ne 'PASS') {
                $run.status = 'INVALID(runner-status)'
                throw "Native runner reported status '$($native.status)' in $tag; inspect its result.json."
            }
            $run.cameraView = $native.cameraView
            $run.deployedSha256 = $native.installedHash
            $run.roles = @($native.roles)
            $frozenCase = Join-Path $run.nativeRun 'inputs\projectile-instance.json'
            if (-not (Test-Path -LiteralPath $frozenCase) -or
                (Get-FileHash -LiteralPath $frozenCase).Hash -cne $recordHash -or
                (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productSha) {
                $run.status = 'INVALID(input-drift)'
                throw 'Frozen input changed between the wrapper and the runner.'
            }
            $a = Get-Content -LiteralPath (Join-Path $run.nativeRun 'A\projectile-instance.json') -Raw | ConvertFrom-Json
            $b = Get-Content -LiteralPath (Join-Path $run.nativeRun 'B\projectile-instance.json') -Raw | ConvertFrom-Json
            Assert-GullPairReceipts -A $a -B $b -Measurement $plan.Measurement
            $run.crowPeakHost = [int]$a.crowSpawned
            $run.crowPeakClient = [int]$b.clientBirdsPeak
            $run.crowPositionRows = @{ host = @($a.crows).Count; client = @($b.clientCrowSamples).Count }
            $run.drops = @{ A = [int]$a.performance.frameDrops; B = [int]$b.performance.frameDrops }
            $run.inputRestored = (@(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count -eq 0)
            $run.uncovered = @((@($a.uncovered) + @($b.uncovered)) | Select-Object -Unique)
            $run.peerSummaries = @(
                [ordered]@{ role = 'A'; status = $a.status; phaseMax = [int]$a.introPhaseMax
                    crowSpawned = [int]$a.crowSpawned; p95 = [double]$a.performance.p95
                    max = [double]$a.performance.max; landingShake = $a.landingShakeSeen
                    featherShake = $a.featherShakeSeen
                    captures = @(@($a.captures | Where-Object landed).Count) }
                [ordered]@{ role = 'B'; status = $b.status; clientPhaseSeen = [int]$b.clientPhaseSeen
                    birdsPeak = [int]$b.clientBirdsPeak; bodyHidden = $b.clientBodyHidden
                    lifetimeEnded = $b.clientLifetimeEnded; outroErrors = [int]$b.clientOutroErrors }
            )
            $run.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
            $run.completedAt = (Get-Date).ToString('o')
            $run | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $runDir 'case-result.json') -Encoding utf8NoBOM
        }
        if ($receipt.status -eq 'INVALID(truncated)') { break }
    }
    if ($receipt.status -ne 'INVALID(truncated)') { $receipt.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
} catch {
    if ($receipt.status -eq 'INCOMPLETE') { $receipt.status = 'INVALID' }
    $receipt.error = $_.Exception.ToString()
    if ($null -ne $run) {
        $run.status = 'INVALID'
        $run.error = $_.Exception.Message
        $casePath = Join-Path (Join-Path $outRoot 'runs') ('r{0:D2}-{1}' -f $run.index, $run.measurement.ToLowerInvariant())
        if (Test-Path -LiteralPath $casePath) {
            $run | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $casePath 'case-result.json') -Encoding utf8NoBOM -ErrorAction SilentlyContinue
        }
    }
} finally {
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    if (Test-Path -LiteralPath $outRoot) {
        $receipt | ConvertTo-Json -Depth 22 | Set-Content -LiteralPath (Join-Path $outRoot 'receipt.json') -Encoding utf8NoBOM
    }
}
if ($receipt.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1
