param([switch]$LaunchGame, [switch]$Tables, [switch]$PreplacedTables, [switch]$Round2, [switch]$Combat,
    [ValidateRange(60,1799)][int]$CombatObservationSeconds,
    [switch]$Response, [switch]$FullRun, [switch]$WaterFixture, [switch]$CombatResponse, [switch]$IsolationOnly, [switch]$UserAuthorizedLive, [switch]$SaveProtectionWaived, [switch]$PickupHotfix, [switch]$PickupSweep, [switch]$RecoveryCompletion, [switch]$RecoveryRestart,
    [ValidateSet('None','HealthCallback','InventoryAfterDestroy','InputRelease','Persistence')][string]$RecoveryFault = 'None',
    [switch]$HostContinuationFault, [switch]$HostRestart, [switch]$HostRestartWorldMutation,
    [ValidateRange(2,4)][int]$RoleCount = 2, [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [ValidateRange(2,8)][int]$FloorCount = 2,
    # Pilot (#91): real dedicated boss room entry. Its own scenario mode (explicit mutual-exclusion
    # block below); the value is the instance id handed to the probe.
    [string]$BossRoomEntry = '',
    # Opt-in named Boss fixture: #84 native elevator entry + this boss's own presentation observer.
    [string]$BossPresentationFixtureSource = '', [string]$BossPresentationFixtureId = '',
    [ValidateRange(0,9999)][int]$BossPresentationFixtureIssue = 0,
    [ValidatePattern('^$|^[a-f0-9]{32}$')][string]$BossPresentationFixtureBossGuid = '',
    [ValidateRange(0,8)][int]$BossPresentationFixtureTargetFloor = 0,
    [string]$BossPresentationFixtureRoomName = '',
    # Optional room-variant expectation (#80): empty keeps the historical single-name path byte-identical.
    [string]$BossPresentationFixtureRoomAllowed = '',
    [string]$BossPresentationFixtureRoomPattern = '',
    # #86 opt-in pin: default false keeps the accepted gorgun fixture behavior byte-for-byte.
    [switch]$BossPresentationFixturePinBossRoom,
    [ValidateRange(1,900)][int]$BossPresentationFixtureObservationSeconds = 120,
    # #86: optional post-kill hold; 4 preserves every pre-existing fixture exactly.
    # #110: a Past boss must reach past the authored time-tube credits to the victory page, which
    # already takes the 90 s hold; the client's native ending replay alone needs more than that.
    [ValidateRange(1,900)][int]$BossPresentationFixturePostKillHoldSeconds = 4,
    # Which gun the boss fixture equips. 0 keeps the historical Mask_Gun 338.
    [int]$BossFixtureGunId = 0,
    [string]$BossFixtureGunName = '',
    [ValidateRange(1,8)][int]$ProgressionStartFloor = 1,
    [ValidateRange(1,8)][int]$BossRoomTargetFloor = 4,
    [string]$BossRoomBossHint = '',
    [ValidateRange(60,1800)][int]$BossRoomBudget = 600,
    [ValidateSet('pin','baseline','native')][string]$BossRoomMode = 'pin',
    [switch]$FloorProgression, [ValidateRange(1,8)][int]$ProgressionFloors = 5,
    [ValidateRange(30,900)][int]$ProgressionSeconds = 300,
    # Test-only: hold both ends in the foyer for N seconds before the run starts and again before the
    # party door walk, so the pre-run lobby phase can be measured. 0 (default) = previous behaviour.
    [ValidateRange(0,600)][int]$FoyerDwell = 0,
    [ValidateSet('Mainline','Abbey','BossRush')][string]$FullRunRoute = 'Mainline',
    [switch]$BossRushSkipPayment,
    [switch]$FreshHost, [string]$HostSaveDirectory, [string]$ClientSaveDirectory, [switch]$PrimaryDisplay,
    [switch]$DifferentCharacters, [switch]$GenerationTrace, [switch]$PerfCounters, [switch]$VerboseProductLogs, [string]$RelayRoot,
    [ValidateSet('Direct','Proxy0','Delay80','Loss80','Weak80')][string]$NetworkProfile = 'Direct',
    [ValidateRange(1,2147483647)][int]$NetworkSeed = 892748981,
    [ValidateSet('bounded','legacy')][string]$GenerationScheduler = 'bounded',
    [ValidateSet('source','arrival')][string]$RemotePoseClock = 'source',
    [ValidateSet('default','single')][string]$GraphicsThreading = 'default',
    [ValidateSet('native','glcore')][string]$GraphicsBackend = 'native',
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [ValidateSet('probe','product')][string]$ClockSource = 'probe',
    [ValidateSet('unity','desktop','window')][string]$ScreenshotCapture = 'unity',
    [switch]$ProjectileMotionTrace,
    [switch]$ProjectileAllocationTrace,
    [string]$ProjectileCase,
    [string]$ProjectileInstance,
    [switch]$ProjectileInstanceArena,
    # #312 candidate arm: inject ETGM_REPLICA_NO_PROJECTILE=1 into the CLIENT process only (role B).
    # The host launch never sees it, so both arms run the same fixture with one process-level switch.
    [switch]$ReplicaNoProjectileClient,
    [switch]$ProjectileCaseArena,
    [ValidateRange(1,2048)][int]$ProjectileCount = 48,
    # The observation window one peer really measures. For an entry whose one sample is a whole
    # original root execution (the mine flayer entry: up to 750 ticks at 9 mines and 822 at 12, i.e.
    # 12.5-13.7 s at 60 fps) this is the cap on ONE window, not on the launch: such an entry runs the requested
    # samples as serial windows inside the same two peers, each window judged on its own and the
    # verdict being their sum. The 90 s bound is deliberately not raised to fit a sample count.
    [ValidateRange(5,1800)][int]$ProjectileSeconds = 15,
    [ValidateRange(30,240)][int]$ProjectileFrameRate = 60,
    [ValidateSet('legacy','script-overlap')][string]$ProjectileWaveMode = 'legacy',
    [ValidateRange(1,4096)][int]$ProjectileWaveCount = 256,
    [ValidateSet('Motion','Performance')][string]$ProjectileObservation = 'Performance',
    # B3 (#259): opt-in frame table for projectile-case launches; old argv is unchanged when absent.
    [switch]$FrameTiming,
    # #270: probe-side capture profile. Full (default) keeps the legacy argv/collection; Performance
    # refuses heavy capture requests and auto-requests the light frame table; Motion is diagnostic.
    [ValidateSet('Full','Performance','Motion')][string]$ProbeProfile = 'Full',
    [ValidateRange(30,240)][int]$FullRunFrameRate = 60,
    [ValidateSet(3120,12120)][int]$FullRunHeapFrames = 3120,
    # P1 live-like chain-gunner entry (issue 238): two staggered actors and a moving client.
    # Every value is admitted only for the chaingunner-chain-spin-live record; defaults keep the
    # old single-enemy entry byte-for-byte unchanged (no new argv on any old instance launch).
    [ValidateRange(1,4)][int]$ProjectileActors = 1,
    [ValidateRange(0,64)][int]$ProjectilePerActorAttacks = 0,
    [ValidateRange(0,30)][double]$ProjectileStaggerSeconds = 0,
    [switch]$ProjectileClientMove,
    [ValidateSet('Natural','Blank')][string]$ProjectilePatternScenario = 'Natural',
    # 卡顿诊断（stutter-a1，docs/current/STUTTER-CAPTURE-KIT.md）：aim/distance 选项只给
    # bulletking-homing-ring-pattern 与备选 demonwall-spew-wall；三个默认值都不产生任何 -etgm-* argv，
    # 所以既有 launch 的 argv 逐字节不变。
    [ValidateSet('A','B','')][string]$ProjectileAimRole = '',
    [switch]$ProjectileDistanceTrace,
    [ValidateRange(0,100)][double]$ProjectileApproachWindow = 0,
    [ValidateRange(16,65536)][int]$PacketObservationCapacity = 8192,
    # A/B allocation control: 'off' keeps TeammatePresentationCapture from ever starting, so the
    # recorder's per-event allocations (one row object plus a tag string per call) leave the process.
    # Everything else - two peers, the same floor progression, the same window - is unchanged.
    [ValidateSet('default','on','off')][string]$TeammateCapture = 'default',
    [string]$OutputDirectory,
    # Hard gate after #85: compile every driver source with the same csc/reference set as a real
    # launch, then exit before any window/level/process work. Requires a game-root gate checkout.
    [switch]$CompileOnly,
    # R25：调用方点名要求「这个源必须真的进编译集」，缺了就红（范围证明不能只有一个数）。
    [string[]]$RequireCompiledSource = @(),
    [ValidateRange(60,1800)][int]$TimeoutSeconds = 360,
    [string]$ProductPath,
    [string]$NativeBridgeDirectory,
    [string]$PrecompiledProbeDirectory,
    [switch]$PassiveClient,
    [ValidateRange(5,1770)][int]$PassiveSeconds = 300,
    [switch]$FrameTimingPair,
    [ValidateSet('Idle','Combat','Boss')][string]$PairScenario = 'Idle',
    [ValidateRange(3120,60000)][int]$PairFrames = 3120,
    [ValidateRange(30,240)][int]$PairFrameRate = 60,
    [ValidateRange(1,5)][int]$PairFloor = 1,
    # #355：隔离 worktree 可显式绑定只读游戏安装目录；空值保留旧父目录行为。
    [string]$GameDirectory = '',
    [ValidateSet('Currency','Meta')][string]$PickupSweepKind = 'Currency',
    # #78: the Old King presentation entry's own case selection and repeat count. Both defaults keep
    # every other launch's argv byte-for-byte unchanged (they are forwarded only for that one id).
    [string]$BossPresentationCases = 'all',
    [ValidateRange(1,5)][int]$BossPresentationRepeats = 3,
    # Named-fixture route extension (tests-only): a frozen fixture.json route plus its identical
    # RoutePlan file, and the opt-in save-advance audit. Both default off; no legacy launch changes.
    [string]$RoutePlan = '',
    [switch]$AllowSaveAdvance,
    # 2026-10-27 (refs #364 #365 #366): opt-in UI and remote-presentation evidence on the plain floor run --
    # menu/foyer/F9 panel/settlement screenshots plus a same-run playout on/off motion A/B. Default off.
    [switch]$UiCapture,
    # #365: with -UiCapture, run one role's window at 1920x1080 (the other keeps 960x540) so one session
    # captures both acceptance sizes, and choose the settlement the capture ends on. Defaults keep argv unchanged.
    [ValidateSet('','A','B')][string]$UiLargeRole = '',
    [ValidateSet('End','Victory')][string]$UiSettlement = 'End')
# R25：TOUCHED_IN_SOURCE_SET 的可接受集只在这里定义一次；门会把这段函数原文抽出去 eval，
# 保证「门用的判据」和「run 用的判据」是同一段代码，不是一个复述。
# R24：三态判定也是纯函数（门 eval 同一段代码跑真值表），不靠「坏路径会抛」这种易归错因的旁证。
function Get-CompileOnlyFixtureState([bool]$Requested, [bool]$Copied, [bool]$Included) {
    if (-not $Requested) { return 'not-requested' }
    if ($Copied -and $Included) { return 'requested-and-compiled' }
    return 'requested-but-missing'
}

# R25 记录项：@@errors=0@@ 不能证明「csc 跑过」；@@warnings<=0@@ 才是「没跑」的可靠信号（本仓基线 145）。
# 抽成纯函数，门 eval 同一段代码跑真值表 —— 避免「文本在文件里」冒充「守卫会触发」。
function Test-CompileOnlyDiagnosticsOk([int]$Exit, [int]$Warnings) {
    return -not ($Exit -eq 0 -and $Warnings -le 0)
}

function Test-CompileOnlyTouchedAcceptable([string]$Value) {
    return ($Value -eq 'True' -or $Value -eq 'no-touched-cs')
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($PSBoundParameters.ContainsKey('FullRunFrameRate') -and -not $FullRun) { throw 'FULLRUN_FRAME_RATE_REQUIRES_FULLRUN' }
if ($PSBoundParameters.ContainsKey('FullRunHeapFrames') -and (-not $FullRun -or $env:ETGM_NATIVE_HEAP_SNAPSHOT -ne '1')) { throw 'FULLRUN_HEAP_FRAMES_REQUIRES_FULLRUN_SNAPSHOT' }
if ($FrameTimingPair) {
    $pairParameters = @('FrameTimingPair','PairScenario','PairFrames','PairFrameRate','PairFloor','Seed','LaunchGame','UserAuthorizedLive','SaveProtectionWaived',
        'PrecompiledProbeDirectory','ProductPath','NativeBridgeDirectory','GameDirectory','OutputDirectory','PrimaryDisplay','TimeoutSeconds','NetworkProfile','NetworkSeed','ScreenshotCapture','PerfCounters')
    foreach ($name in $PSBoundParameters.Keys) {
        if ($name -notin $pairParameters) { throw ('FRAME_TIMING_PAIR_PARAMETER_UNSUPPORTED: ' + $name) }
    }
    if (-not $PrecompiledProbeDirectory -or -not $LaunchGame -or -not $UserAuthorizedLive -or -not $SaveProtectionWaived) {
        throw 'FRAME_TIMING_PAIR_REQUIRES: precompiled inputs and existing authorized-live save waiver'
    }
    if ($TimeoutSeconds -lt ([Math]::Ceiling($PairFrames / $PairFrameRate) + 180)) { throw 'FRAME_TIMING_PAIR_TIMEOUT_TOO_SHORT' }
    if ($PairFloor -ne 1 -and $PairScenario -ne 'Boss') { throw 'FRAME_TIMING_PAIR_LATER_FLOOR_REQUIRES_BOSS' }
    $ProbeProfile = 'Performance'
    if (!$PSBoundParameters.ContainsKey('ScreenshotCapture')) { $ScreenshotCapture = 'desktop' }
    $CameraView = 'native'
    $ClockSource = 'product'
}
if ($PassiveClient) {
    $passiveParameters = @('PassiveClient','PassiveSeconds','LaunchGame','UserAuthorizedLive','SaveProtectionWaived',
        'PrecompiledProbeDirectory','ProductPath','GameDirectory','OutputDirectory','ClientSaveDirectory',
        'PrimaryDisplay','TimeoutSeconds','ProbeProfile','ScreenshotCapture','CameraView','ClockSource',
        'GraphicsThreading','GraphicsBackend')
    foreach ($name in $PSBoundParameters.Keys) {
        if ($name -notin $passiveParameters) { throw ('PASSIVE_CLIENT_PARAMETER_UNSUPPORTED: ' + $name) }
    }
    if (-not $PrecompiledProbeDirectory -or -not $LaunchGame -or -not $UserAuthorizedLive -or -not $SaveProtectionWaived) {
        throw 'PASSIVE_CLIENT_REQUIRES: precompiled inputs and existing authorized-live save waiver'
    }
    if (($PSBoundParameters.ContainsKey('ProbeProfile') -and $ProbeProfile -ne 'Performance') -or
        ($PSBoundParameters.ContainsKey('ScreenshotCapture') -and $ScreenshotCapture -ne 'desktop') -or
        ($PSBoundParameters.ContainsKey('CameraView') -and $CameraView -ne 'native') -or
        ($PSBoundParameters.ContainsKey('ClockSource') -and $ClockSource -ne 'product') -or
        $GraphicsThreading -ne 'default' -or $GraphicsBackend -ne 'native' -or $TimeoutSeconds -lt ($PassiveSeconds + 10)) {
        throw 'PASSIVE_CLIENT_RECORDING_SETTINGS: Performance/desktop/native-camera/product-clock/default-graphics and duration+10 timeout required'
    }
    $ProbeProfile = 'Performance'
    $ScreenshotCapture = 'desktop'
    $CameraView = 'native'
    $ClockSource = 'product'
}
if ($PrecompiledProbeDirectory) {
    if ($CompileOnly -or $BossPresentationFixtureSource -or $ScreenshotCapture -eq 'window') {
        throw 'PRECOMPILED_PROBE_BASE_ONLY: no CompileOnly, named Boss fixture or native window capture'
    }
    $PrecompiledProbeDirectory = (Resolve-Path -LiteralPath $PrecompiledProbeDirectory).Path
    foreach ($relative in @('Probe\RealPlayProbe.dll', 'FailureDump\ProbeFailureDump.exe', 'DesktopCapture\ProbeDesktopCapture.exe', 'EarlyIsolation\ProbeEarlyIsolation.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $PrecompiledProbeDirectory $relative) -PathType Leaf)) { throw ('PRECOMPILED_PROBE_INPUT_MISSING: ' + $relative) }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $PrecompiledProbeDirectory 'WindowLayout\ProbeWindowNative.dll') -PathType Leaf)) {
        throw 'PRECOMPILED_PROBE_INPUT_MISSING: WindowLayout\ProbeWindowNative.dll'
    }
}
. (Join-Path $PSScriptRoot 'ProbeBossRoutePlan.ps1')
if ($FrameTiming -and -not $ProjectileCase) { throw 'FrameTiming requires ProjectileCase.' }
# #270: profile semantics live in two small top-level helpers so the offline gate can execute
# the guard truth table and the argv plan without launching anything.
function Assert-CaptureProfileCombination {
    param([string]$ProbeProfile, [bool]$ProjectileMotionTrace, [bool]$ProjectileAllocationTrace, [string]$TeammateCapture)
    if ($ProbeProfile -eq 'Performance' -and $ProjectileMotionTrace) {
        throw 'ProbeProfile Performance refuses -ProjectileMotionTrace (heavy capture must not be requested).'
    }
    if ($ProbeProfile -eq 'Performance' -and $ProjectileAllocationTrace) {
        throw 'ProbeProfile Performance refuses -ProjectileAllocationTrace.'
    }
    if ($ProbeProfile -eq 'Performance' -and $TeammateCapture -eq 'on') {
        throw 'ProbeProfile Performance refuses -TeammateCapture on.'
    }
}
function Get-CaptureProfileLaunchPlan {
    param([string]$ProbeProfile, [string]$TeammateCapture, [bool]$FrameTiming, [bool]$VerboseProductLogs)
    $teammateCaptureEffective = if ($ProbeProfile -eq 'Performance') { 'off' } elseif ($TeammateCapture -eq 'default') { 'on' } else { $TeammateCapture }
    $requestedFrameTiming = [bool]$FrameTiming -or ($ProbeProfile -eq 'Performance')
    $extra = @()
    if ($ProbeProfile -ne 'Performance' -or $VerboseProductLogs) { $extra += '-etgm-verbose-logs' }
    if ($ProbeProfile -ne 'Full') { $extra += @('-etgm-capture-profile', $ProbeProfile) }
    if ($teammateCaptureEffective -eq 'off' -and $TeammateCapture -ne 'off') {
        $extra += @('-etgm-teammate-capture', 'off')
    }
    if ($ProbeProfile -eq 'Performance' -and -not $FrameTiming) {
        $extra += @('-etgm-frame-times', 'true')
    }
    return [pscustomobject]@{ teammateCaptureEffective=$teammateCaptureEffective; requestedFrameTiming=$requestedFrameTiming; arguments=$extra }
}
# stutter-a1: aim-at-B / distance options are tests-only and default-off. Both helpers are top-level
# so the offline options gate executes this same admission table and argv plan without launching.
function Assert-ProjectileAimBAdmission {
    param([string]$ProjectileInstance, [string]$ProjectileAimRole, [bool]$ProjectileDistanceTrace, [double]$ProjectileApproachWindow)
    $requested = $false
    if ($ProjectileAimRole) { $requested = $true }
    if ($ProjectileDistanceTrace) { $requested = $true }
    if ($ProjectileApproachWindow -ne 0) { $requested = $true }
    if (-not $requested) { return }
    if ($ProjectileInstance -cnotin @('bulletking-homing-ring-pattern','demonwall-spew-wall')) {
        throw 'The projectile aim/distance options are admitted only for bulletking-homing-ring-pattern and demonwall-spew-wall.'
    }
    if ($ProjectileAimRole -and $ProjectileAimRole -cnotin @('A','B')) {
        throw 'ProjectileAimRole must be A or B.'
    }
    if ($ProjectileApproachWindow -ne 0 -and -not $ProjectileDistanceTrace) {
        throw 'ProjectileApproachWindow requires ProjectileDistanceTrace.'
    }
}
function Get-ProjectileAimOptionsPlan {
    param([string]$ProjectileAimRole, [bool]$ProjectileDistanceTrace, [double]$ProjectileApproachWindow)
    $extra = @()
    if ($ProjectileAimRole) { $extra += @('-etgm-projectile-aim-role', $ProjectileAimRole.ToUpperInvariant()) }
    if ($ProjectileDistanceTrace) { $extra += @('-etgm-projectile-distance-trace', 'true') }
    if ($ProjectileApproachWindow -ne 0) {
        $extra += @('-etgm-projectile-approach-window', $ProjectileApproachWindow.ToString([Globalization.CultureInfo]::InvariantCulture))
    }
    return $extra
}
Assert-CaptureProfileCombination -ProbeProfile $ProbeProfile -ProjectileMotionTrace ([bool]$ProjectileMotionTrace) -ProjectileAllocationTrace ([bool]$ProjectileAllocationTrace) -TeammateCapture $TeammateCapture
$captureLaunchPlan = Get-CaptureProfileLaunchPlan -ProbeProfile $ProbeProfile -TeammateCapture $TeammateCapture -FrameTiming ([bool]$FrameTiming) -VerboseProductLogs ([bool]$VerboseProductLogs -or [bool]$GenerationTrace)
$teammateCaptureEffective = $captureLaunchPlan.teammateCaptureEffective
Assert-ProjectileAimBAdmission -ProjectileInstance $ProjectileInstance -ProjectileAimRole $ProjectileAimRole -ProjectileDistanceTrace ([bool]$ProjectileDistanceTrace) -ProjectileApproachWindow $ProjectileApproachWindow
$projectileAimOptions = @(Get-ProjectileAimOptionsPlan -ProjectileAimRole $ProjectileAimRole -ProjectileDistanceTrace ([bool]$ProjectileDistanceTrace) -ProjectileApproachWindow $ProjectileApproachWindow)
$requestedFrameTiming = $captureLaunchPlan.requestedFrameTiming
if ($UserAuthorizedLive -and -not $LaunchGame) { throw 'UserAuthorizedLive requires LaunchGame.' }
if ($UserAuthorizedLive -and $IsolationOnly) { throw 'User-authorized gameplay is not an isolation acceptance run.' }
if ($SaveProtectionWaived -and $IsolationOnly) { throw 'Save protection waiver is not an isolation acceptance run.' }
if ($SaveProtectionWaived -and $LaunchGame -and -not $UserAuthorizedLive) {
    throw 'Save protection waiver requires authorized live testing.'
}
if ($RoutePlan -and -not $BossPresentationFixtureSource) { throw 'INVALID(route-plan-invalid:routePlan)' }
if ($AllowSaveAdvance -and -not $BossPresentationFixtureSource) { throw 'INVALID(route-plan-invalid:saveAdvance)' }
if ($PickupHotfix -and ($FullRun -or $Combat -or $Round2 -or $Response -or $IsolationOnly -or $RoleCount -ne 2)) { throw 'PickupHotfix is a separate controlled-setup two-peer regression, not FullRun acceptance.' }
# #239 A: the coin sweep is its own controlled two-peer entry (one empty room, one pinned native death
# reward, one claiming client).  It refuses every gameplay-completion or diagnostic mode for the same
# reason PickupHotfix does: its verdict is only meaningful in the setup it configures.
if ($PickupSweep -and ($PickupHotfix -or $RecoveryCompletion -or $RecoveryRestart -or $RecoveryFault -ne 'None' -or
    $HostContinuationFault -or $HostRestart -or $HostRestartWorldMutation -or $FullRun -or $Combat -or
    $Round2 -or $Response -or $Tables -or $PreplacedTables -or $IsolationOnly -or $FloorProgression -or
    $ProjectileCase -or $RelayRoot -or $RoleCount -ne 2)) {
    throw 'PickupSweep is a separate controlled two-peer coin-sweep regression, not FullRun acceptance.'
}
# #355：纯函数供离线门执行同一准入/传参逻辑，不 eval 整个 runner。
function Assert-MetaSweepAdmission {
    param([bool]$PickupSweep, [string]$PickupSweepKind, [bool]$ConflictingMode, [int]$RoleCount, [string]$ScreenshotCapture)
    if ($PickupSweepKind -eq 'Currency') { return }
    if ($PickupSweepKind -ne 'Meta' -or -not $PickupSweep -or $ConflictingMode -or $RoleCount -ne 2 -or $ScreenshotCapture -ne 'unity') {
        throw 'Meta sweep requires its own PickupSweep direct two-peer Unity-capture entry.'
    }
}
function Get-MetaSweepLaunchArguments {
    param([bool]$PickupSweep, [string]$PickupSweepKind)
    if ($PickupSweep -and $PickupSweepKind -eq 'Meta') { return @('-etgm-pickup-sweep-kind','Meta') }
    return @()
}
Assert-MetaSweepAdmission -PickupSweep ([bool]$PickupSweep) -PickupSweepKind $PickupSweepKind -RoleCount $RoleCount -ScreenshotCapture $ScreenshotCapture `
    -ConflictingMode ([bool]($BossRoomEntry -or $BossPresentationFixtureSource -or $ProjectileInstance -or $UiCapture -or $WaterFixture -or $CombatResponse))
if ($RecoveryCompletion -and ($PickupHotfix -or $FullRun -or $Combat -or $Round2 -or $Response -or $IsolationOnly -or $RoleCount -ne 2 -or $RelayRoot)) {
    throw 'RecoveryCompletion is a separate controlled same-player two-peer regression, not process-restart or FullRun acceptance.'
}
if ($RecoveryRestart -and ($RecoveryCompletion -or $PickupHotfix -or $FullRun -or $Combat -or $Round2 -or
    $Response -or $IsolationOnly -or $RoleCount -ne 2 -or $RelayRoot -or $ScreenshotCapture -ne 'unity')) {
    throw 'RecoveryRestart requires a separate direct two-peer Unity-capture run.'
}
if ($RecoveryFault -ne 'None' -and ($RecoveryRestart -or $RecoveryCompletion -or $PickupHotfix -or $FullRun -or
    $Combat -or $Round2 -or $Response -or $Tables -or $PreplacedTables -or $IsolationOnly -or
    $RoleCount -ne 2 -or $RelayRoot -or $ScreenshotCapture -ne 'unity')) {
    throw 'RecoveryFault requires a separate direct two-peer Unity-capture native failure run.'
}
if ($HostContinuationFault -and ($RecoveryFault -ne 'None' -or $RecoveryRestart -or $RecoveryCompletion -or
    $PickupHotfix -or $FullRun -or $Combat -or $Round2 -or $Response -or $Tables -or $PreplacedTables -or
    $IsolationOnly -or $RoleCount -ne 2 -or $RelayRoot -or $ScreenshotCapture -ne 'unity')) {
    throw 'HostContinuationFault requires a separate direct two-peer Unity-capture native checkpoint failure run.'
}
if ($HostRestart -and ($HostContinuationFault -or $RecoveryFault -ne 'None' -or $RecoveryRestart -or
    $RecoveryCompletion -or $PickupHotfix -or $FullRun -or $Combat -or $Round2 -or $Response -or $Tables -or
    $PreplacedTables -or $IsolationOnly -or $RoleCount -ne 2 -or $RelayRoot -or $ScreenshotCapture -ne 'unity' -or
    $FloorCount -ne 3)) { throw 'HostRestart requires a separate direct two-peer three-floor Unity-capture run.' }
if ($HostRestartWorldMutation -and -not $HostRestart) { throw 'HostRestartWorldMutation requires HostRestart.' }
if ($CombatResponse -and -not $FullRun) { throw 'CombatResponse requires the enhanced FullRun mode.' }
if ($WaterFixture) { throw 'WaterFixture is retired after user acceptance; omit this switch.' }
if ($NetworkProfile -ne 'Direct' -and ((-not $FullRun -and -not $UiCapture -and -not $FrameTimingPair) -or $RelayRoot -or $IsolationOnly)) {
    throw 'NetworkProfile impairment requires FullRun, UiCapture or FrameTimingPair loopback UDP without RelayRoot or IsolationOnly.'
}
if ($NetworkProfile -ne 'Direct') {
    if (-not $PrecompiledProbeDirectory -or -not (Test-Path -LiteralPath (Join-Path $PrecompiledProbeDirectory 'NetworkProxy\EtgmNetworkProxy.dll') -PathType Leaf)) {
        throw 'PRECOMPILED_NETWORK_PROXY_REQUIRED: NetworkProxy\EtgmNetworkProxy.dll'
    }
}
if ($UiCapture -and ($FullRun -or $Combat -or $CombatResponse -or $Response -or $Round2 -or $Tables -or $PreplacedTables -or
    $IsolationOnly -or $FloorProgression -or $BossRoomEntry -or $PickupHotfix -or $PickupSweep -or $RecoveryCompletion -or
    $RecoveryRestart -or $RecoveryFault -ne 'None' -or $HostContinuationFault -or $HostRestart -or $HostRestartWorldMutation -or
    $ProjectileCase -or $ProjectileInstance -or $RelayRoot -or $BossPresentationFixtureSource)) {
    throw 'UiCapture is a separate plain-floor UI and remote-presentation evidence run.'
}
if (($UiLargeRole -or $UiSettlement -ne 'End') -and (-not $UiCapture -or $RoleCount -ne 2)) {
    throw 'UiLargeRole and UiSettlement belong to the two-role UiCapture run.'
}
if ($FullRunRoute -ne 'Mainline' -and -not $FullRun) { throw 'FullRunRoute requires FullRun.' }
if ($BossRushSkipPayment -and (-not $FullRun -or $FullRunRoute -ne 'BossRush')) { throw 'BossRushSkipPayment requires FullRun BossRush diagnostic mode.' }
if ($IsolationOnly -and ($Combat -or $Response -or $Round2 -or $Tables -or $PreplacedTables -or $FullRun -or $RelayRoot)) {
    throw 'IsolationOnly must not start gameplay or a relay session.'
}
if ($Combat -and ($Round2 -or $Tables -or $PreplacedTables -or $FloorCount -ne 2)) { throw 'Combat is a distinct two-floor native gameplay mode.' }
if ($CombatObservationSeconds -and (-not $Combat -or $RoleCount -ne 2 -or $FloorProgression -or $TimeoutSeconds -le $CombatObservationSeconds)) {
    throw 'CombatObservationSeconds requires two-role Combat without FloorProgression and a longer TimeoutSeconds.'
}
function Assert-CombatObservationEvidence([string]$Runtime, [string]$Role, [int]$ProcessId, [int]$Seconds) {
    $receipt = Get-Content -LiteralPath (Join-Path $Runtime 'combat-result.json') -Raw | ConvertFrom-Json
    if ($receipt.passed -ne $true -or $receipt.observationSeconds -ne $Seconds -or
        $receipt.observationElapsedSeconds -lt $Seconds -or $receipt.observationFloor -ne 1 -or
        $receipt.observationRoomEntered -ne $true -or $receipt.shots -le 0 -or $receipt.contacts -le 0) {
        throw "COMBAT_OBSERVATION_INCOMPLETE $Role"
    }
    $productLog = Join-Path $Runtime "BepInEx\plugins\etgm_logs\etgm_pid$ProcessId.log"
    $started = $false; $ended = $false; $profileWindows = 0; $allocWindows = 0
    $allocRole = if ($Role -eq 'A') { 'host' } else { 'client' }
    foreach ($line in [IO.File]::ReadAllLines($productLog)) {
        if ($line -match '^\S+ PROBE-COMBAT-OBSERVATION begin$') { $started = $true; continue }
        if (-not $started) { continue }
        if ($line -match '^\S+ PROBE-COMBAT-OBSERVATION end$') { $ended = $true; break }
        if ($line -match '^\S+ PROFILE window=\S+ frames=[1-9]\d*\b') { $profileWindows++ }
        if ($line -match "^\S+ ALLOC-ATTR role=$allocRole t=\S+ win=\S+ frames=[1-9]\d*\b") { $allocWindows++ }
    }
    $fullProfile = [Math]::Max(0, $profileWindows - 1)
    $fullAlloc = [Math]::Max(0, $allocWindows - 1)
    if (-not $ended -or $fullProfile -lt 3 -or $fullAlloc -lt 3) {
        throw "COMBAT_OBSERVATION_WINDOWS_MISSING $Role PROFILE=$fullProfile ALLOC-ATTR=$fullAlloc end=$ended"
    }
    Write-Output "COMBAT-OBSERVATION role=$Role fullProfileWindows=$fullProfile fullAllocWindows=$fullAlloc"
}
# The floor-progression entry is a separate two-peer native run with its own per-floor receipt.
if ($FloorProgression -and ($FullRun -or $Round2 -or $Response -or $WaterFixture -or $Tables -or $PreplacedTables -or $IsolationOnly -or $PickupHotfix -or $RecoveryCompletion -or $RecoveryRestart -or $RecoveryFault -ne 'None' -or $HostContinuationFault -or $HostRestart -or $HostRestartWorldMutation -or $RelayRoot -or $RoleCount -ne 2)) {
    throw 'FloorProgression is a separate two-peer native progression run.'
}
if ($FloorProgression -and ($ProjectileCase -or $ProjectileInstance -or $ProjectileAllocationTrace -or $ProjectileCaseArena -or $ProjectileInstanceArena)) {
    throw 'FloorProgression is not a projectile observation.'
}
# Pilot (#91): -BossRoomEntry is its own scenario mode. The two exclusions are written out on purpose
# instead of being inherited: the descent must stay the product floor-progression pipeline, and the
# pilot never rides the projectile-instance arena.
if ($BossRoomEntry -and $FloorProgression) {
    throw 'BossRoomEntry is a distinct scenario mode and does not accept -FloorProgression; it runs the product floor progression itself.'
}
if ($BossRoomEntry -and ($ProjectileCase -or $ProjectileInstance -or $ProjectileAllocationTrace -or $ProjectileCaseArena -or $ProjectileInstanceArena)) {
    throw 'BossRoomEntry is not a projectile observation.'
}
if ($BossRoomEntry -and ($FullRun -or $Round2 -or $Response -or $WaterFixture -or $Tables -or $PreplacedTables -or $IsolationOnly -or $Combat -or $CombatResponse -or $FloorCount -ne 2 -or $RoleCount -ne 2)) {
    throw 'BossRoomEntry is a separate two-peer native boss-room run.'
}
if (-not $FloorProgression -and ($ProgressionFloors -ne 5 -or $ProgressionSeconds -ne 300)) {
    throw 'Progression parameters require FloorProgression.'
}
if ($Response -and $Combat) { throw 'Response observation is distinct from combat mode.' }
if ($ProjectileAllocationTrace -and (-not $ProjectileCase -or $ProjectileMotionTrace)) {
    throw 'Allocation observation requires a projectile case without per-projectile motion tracing.'
}
if ($ProjectileCase) {
    $catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-cases.json') -Raw | ConvertFrom-Json
    $case = @($catalog.cases | Where-Object { $_.id -ceq $ProjectileCase -and $_.native })
    if ($case.Count -ne 1) { throw 'Unknown native projectile case.' }
    if ($Combat -or $FullRun -or $Round2 -or $Response -or $Tables -or $PreplacedTables -or
        $IsolationOnly -or $PickupHotfix -or $RecoveryCompletion -or $RecoveryRestart -or
        $RecoveryFault -ne 'None' -or $HostContinuationFault -or $HostRestart -or $RelayRoot -or $RoleCount -ne 2) {
        throw 'ProjectileCase is an independent two-peer diagnostic, not a gameplay completion run.'
    }
}
# g164: the deterministic overlap load is a two-peer native projectile-case observation.  It is
# refused everywhere else before any output directory, save backup or process exists, so it
# cannot be smuggled into a gameplay run or compared against a different entry.
# g169 (#36): the red shotgun instance runs its own real volleys through the same native tick
# clock, so script-overlap is admitted for that one instance as well; every other instance still
# refuses it, because only an entry whose driver consumes the mode may be scheduled with it.
# g197 (#33): the bashellisk pressure schedule is the same shape for the admitted bashellisk
# instance -- repeated real volleys on the native tick clock -- and is admitted for it too.
if ($ProjectileWaveMode -ne 'legacy' -and
    -not ($ProjectileCase -and -not $ProjectileInstance) -and
    $ProjectileInstance -cne 'red-shotgun-spread' -and
    $ProjectileInstance -cne 'bashellisk-side-wave') {
    throw 'ProjectileWaveMode script-overlap is admitted only for a native ProjectileCase two-peer run or the red-shotgun-spread / bashellisk-side-wave instances.'
}
# g197 (#33): the wave count and the observation mode belong to the bashellisk pressure schedule
# alone.  Both are refused for every other launch before any output directory, save backup or
# process exists, so a count that no driver consumes cannot be mistaken for a real load.
if ($ProjectileWaveCount -ne 256 -and
    -not ($ProjectileInstance -ceq 'bashellisk-side-wave' -and $ProjectileWaveMode -ne 'legacy')) {
    throw 'ProjectileWaveCount is admitted only for the bashellisk-side-wave pressure schedule (wave mode script-overlap).'
}
if ($ProjectilePatternScenario -ne 'Natural' -and $ProjectileInstance -cne 'bulletking-homing-ring-pattern') {
    throw 'ProjectilePatternScenario Blank belongs only to the original HomingRing1 pattern.'
}
if ($ProjectileObservation -cne 'Performance' -and
    $ProjectileInstance -cnotin @('bulletking-homing-ring-projectile','bulletking-homing-ring-pattern','bulletking-crazy-spin-pattern','chancebulon-mouth','chancebulon-ring','red-shotgun-spread','boomerang-return','input-guided-owner-aim','robotech-lock-countercurve','grenade-height-bounce','instant-room-damage','tachyon-endpoint-reverse','instant-single-target','replica-hit-regression','raiden-multitarget-beam','black-hole-base-field','trail-zone-delayed-hit','purple-wizard-knight','purple-wizard-mage-emitter','purple-wizard-bard-bounce','purple-wizard-rogue-teleport','dragun-negative-wiggle','dragun-negative-space-pattern','bossintro-blobulord','dragun-rocket1-burst','dragun-rocket1-shrapnel','shotgrub-grub-wiggle','tanktreader-area-denial-emitter','leadmaiden-wall-reaim','blue-shotgun-staggered-waves','gatlinggull-bigshot-death-ring','mineflayer-seeking-mine-convert','chaingunner-chain-spin','chaingunner-chain-spin-live','metalgearrat-laser-hold','demonwall-spew-wall','circleburst-challenge-links','meduzi-stone-eyes-wave','forge-flame-pipe-contact','helicopter-lightning-chain','projectiletrap-aimed-volley','snake-guy-parts-pose','dynamite-parts-pose','coal-parts-pose','mouser-parts-death','boss-presentation-old-king','bossintro-glitchbeholster','boss-presentation-twins','boss-presentation-bulletking','boss-presentation-gorgun-normal','boss-presentation-beholster-normal','bossintro-gull','boss-presentation-cannonbalrog','boss-presentation-killpillars','boss-presentation-ammoconda','boss-presentation-treadnaught','boss-presentation-dragun','boss-presentation-mineflayer','boss-presentation-advanced-dragun','boss-presentation-rat','boss-presentation-wallmonger','boss-presentation-highpriest') -and
    -not ($ProjectileInstance -ceq 'bashellisk-side-wave' -and $ProjectileWaveMode -ne 'legacy')) {
    throw 'ProjectileObservation requires bashellisk pressure or the original BulletKing instance.'
}
if ($FullRun -and ($Combat -or $Response -or $Round2 -or $Tables -or $PreplacedTables -or $FloorCount -ne 5)) {
    throw 'FullRun is a distinct enhanced five-floor native gameplay mode.'
}
# Single-instance native observation: one admitted instance, two roles, and no other mode.
# This gate runs before any output directory, save backup or process is created.
# g169 (#36): the same frozen empty arena serves the red shotgun spread as well as the bashellisk
# side wave; both entries need the peer-identical room, and every other instance is still refused.
if ($ProjectileInstanceArena -and $ProjectileInstance -cne 'bashellisk-side-wave' -and
    $ProjectileInstance -cne 'red-shotgun-spread' -and
    $ProjectileInstance -cnotin @('bulletking-homing-ring-projectile','bulletking-homing-ring-pattern','bulletking-crazy-spin-pattern','chancebulon-mouth','chancebulon-ring','boomerang-return','input-guided-owner-aim','robotech-lock-countercurve','grenade-height-bounce','instant-room-damage','tachyon-endpoint-reverse','instant-single-target','replica-hit-regression','raiden-multitarget-beam','black-hole-base-field','trail-zone-delayed-hit','purple-wizard-knight','purple-wizard-mage-emitter','purple-wizard-bard-bounce','purple-wizard-rogue-teleport','dragun-negative-wiggle','dragun-negative-space-pattern','bossintro-blobulord','dragun-rocket1-burst','dragun-rocket1-shrapnel','shotgrub-grub-wiggle','tanktreader-area-denial-emitter','leadmaiden-wall-reaim','blue-shotgun-staggered-waves','gatlinggull-bigshot-death-ring','mineflayer-seeking-mine-convert','chaingunner-chain-spin','chaingunner-chain-spin-live','metalgearrat-laser-hold','demonwall-spew-wall','circleburst-challenge-links','meduzi-stone-eyes-wave','helicopter-lightning-chain','projectiletrap-aimed-volley','snake-guy-parts-pose','dynamite-parts-pose','coal-parts-pose','mouser-parts-death','boss-presentation-old-king','bossintro-glitchbeholster','boss-presentation-twins','boss-presentation-bulletking','boss-presentation-gorgun-normal','boss-presentation-beholster-normal','bossintro-gull','boss-presentation-cannonbalrog','boss-presentation-killpillars','boss-presentation-ammoconda','boss-presentation-treadnaught','boss-presentation-dragun','boss-presentation-mineflayer','boss-presentation-advanced-dragun','boss-presentation-rat','boss-presentation-wallmonger','boss-presentation-highpriest')) {
    throw 'The deterministic fixture arena requires an admitted original projectile instance.'
}
# g190 (#25) / g193 (#23): the two projectile cases that really measure in the deterministic empty
# arena may request it through their own explicit switch. It is admitted only for those two cases,
# and the gate runs before any output directory, save backup or process exists.
if ($ProjectileCaseArena -and $ProjectileCase -cnotin @('enemy-ring','teammate-straight')) {
    throw 'The deterministic fixture arena is admitted only for the enemy-ring and teammate-straight projectile cases.'
}
if ($ReplicaNoProjectileClient -and $ProjectileInstance -cne 'replica-hit-regression') {
    throw 'Replica-no-projectile client injection is admitted only for replica-hit-regression.'
}
if (-not $ProjectileInstance -and ($ProjectileActors -ne 1 -or $ProjectilePerActorAttacks -ne 0 -or
    $ProjectileStaggerSeconds -ne 0 -or $ProjectileClientMove)) {
    throw 'The live chain-gunner parameters belong only to the live instance.'
}
if ($ProjectileInstance) {
    if ($ProjectileInstance -cnotmatch '^[a-z0-9\-]{1,64}$') { throw 'Unknown native projectile instance.' }
    $instancePath = Join-Path $PSScriptRoot "../fixtures/projectile-instances\$ProjectileInstance.json"
    if (-not (Test-Path -LiteralPath $instancePath -PathType Leaf)) { throw 'Unknown native projectile instance.' }
    $instanceCase = Get-Content -LiteralPath $instancePath -Raw | ConvertFrom-Json
    if ($instanceCase.schema -ne 1 -or $instanceCase.issue_id -lt 1 -or -not $instanceCase.native_entry -or
        $instanceCase.native_entry.admitted -ne $true) {
        throw 'Native projectile instance is not admitted by its instance record.'
    }
    if ($ProjectileCase -or ($ProjectileMotionTrace -and $ProjectileInstance -cnotin @('bulletking-homing-ring-projectile','bulletking-homing-ring-pattern','bulletking-crazy-spin-pattern','chancebulon-mouth','boomerang-return','input-guided-owner-aim','robotech-lock-countercurve','grenade-height-bounce','instant-room-damage','tachyon-endpoint-reverse','instant-single-target','raiden-multitarget-beam','black-hole-base-field','trail-zone-delayed-hit')) -or $ProjectileAllocationTrace -or $Combat -or $FullRun -or
        $Round2 -or $Response -or $CombatResponse -or $Tables -or $PreplacedTables -or $IsolationOnly -or
        $PickupHotfix -or $RecoveryCompletion -or $RecoveryRestart -or $RecoveryFault -ne 'None' -or
        $HostContinuationFault -or $HostRestart -or $HostRestartWorldMutation -or $RelayRoot -or $RoleCount -ne 2) {
        throw 'ProjectileInstance is an independent two-peer native observation, not a gameplay completion run.'
    }
    $liveInstance = 'chaingunner-chain-spin-live'
    if ($ProjectileInstance -ceq $liveInstance) {
        # P1 live-like entry (issue 238): the record is the single source of truth for the
        # two-staggered-actor, moving-client shape.  The wrapper passes these four switches; they
        # are compared against the admitted record and forwarded to the probe as explicit argv.
        $entry = $instanceCase.native_entry
        $movement = $entry.client_movement
        if ($null -eq $movement -or $movement.enabled -ne $true) { throw 'The live chain-gunner record does not admit client movement.' }
        if ([int]$entry.actors -ne 2 -or [int]$entry.per_actor_attacks -ne 10 -or [double]$entry.stagger_seconds -ne 2.2 -or
            [int]$entry.attacks -ne 20 -or [int]$entry.seconds -ne 90) {
            throw 'The live chain-gunner record does not match the frozen two-actor/20-attack/90s shape.'
        }
        if (@($entry.actor_offsets).Count -ne 2) { throw 'The live chain-gunner record must publish two actor offsets.' }
        if ($ProjectileActors -ne 2 -or $ProjectilePerActorAttacks -ne 10 -or
            $ProjectileStaggerSeconds -ne 2.2 -or -not $ProjectileClientMove) {
            throw 'The live chain-gunner launch must request actors=2, perActorAttacks=10, stagger=2.2 and client movement.'
        }
        if ($ProjectileCount -ne 20 -or $ProjectileSeconds -ne 90 -or $ProjectileObservation -cne 'Performance' -or
            -not $ProjectileInstanceArena) {
            throw 'The live chain-gunner launch must request count=20, seconds=90, Performance observation and the fixture arena.'
        }
    } elseif ($ProjectileActors -ne 1 -or $ProjectilePerActorAttacks -ne 0 -or
        $ProjectileStaggerSeconds -ne 0 -or $ProjectileClientMove) {
        throw 'The live chain-gunner parameters belong only to the live instance.'
    }
}
if (-not $CompileOnly -and (Get-Process -Name EtG -ErrorAction SilentlyContinue)) { throw 'Existing EtG detected; nothing stopped or launched.' }
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$candidateCommit = (& git -C $project rev-parse HEAD).Trim()
$env:ETGM_CANDIDATE_COMMIT = $candidateCommit
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
$exe = (Resolve-Path -LiteralPath (Join-Path $game 'EtG.exe')).Path
$run = Join-Path $project ('build\real-play-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if ($OutputDirectory) {
    $run = [IO.Path]::GetFullPath($OutputDirectory)
    if (-not $run.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
        (Test-Path -LiteralPath $run)) { throw 'OutputDirectory must be a fresh build child.' }
    $ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($run))
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
        $ancestor = $ancestor.Parent
    }
}
# #86 fail-closed pre-launch gate: parse the named fixture (including seed/pin baseline) before
# any compile branch or native window can start. The compile-only block below parses it again for its
# own inputs; this early call is what protects a real launch.
$bossRoutePlan = $null
$extraCompileSources = @()
if ($BossPresentationFixtureSource) {
    $preflightFixture = (Resolve-Path -LiteralPath $BossPresentationFixtureSource).Path
    $preflightDirectory = Split-Path -Parent $preflightFixture
    $preflightJson = Join-Path $preflightDirectory 'fixture.json'
    if (-not (Test-Path -LiteralPath $preflightJson -PathType Leaf)) { throw 'INVALID(route-plan-invalid:fixture)' }
    $fixtureObject = ([IO.File]::ReadAllText($preflightJson) | ConvertFrom-Json)
    $projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent (Split-Path -Parent $PSScriptRoot)))
    if ($null -ne $fixtureObject.PSObject.Properties['extraCompileSources']) {
        foreach ($declared in @($fixtureObject.extraCompileSources)) {
            if ($declared -isnot [string] -or [string]::IsNullOrWhiteSpace($declared)) {
                throw 'INVALID(fixture:extra-compile-source-invalid)'
            }
            if ([IO.Path]::IsPathRooted($declared)) { throw 'INVALID(fixture:extra-compile-source-invalid)' }
            $candidates = @(
                (Join-Path $preflightDirectory $declared),
                (Join-Path $projectRoot $declared)
            )
            $resolved = ''
            foreach ($candidate in $candidates) {
                if (Test-Path -LiteralPath $candidate -PathType Leaf) { $resolved = [IO.Path]::GetFullPath($candidate); break }
            }
            if (-not $resolved) { throw ('INVALID(fixture:extra-compile-source-missing:' + $declared + ')') }
            if ([IO.Path]::GetExtension($resolved) -ne '.cs') { throw ('INVALID(fixture:extra-compile-source-invalid:' + $declared + ')') }
            if (-not $resolved.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
                throw ('INVALID(fixture:extra-compile-source-outside:' + $declared + ')')
            }
            if ($extraCompileSources -notcontains $resolved) { $extraCompileSources += $resolved }
        }
    }
    $bossRoutePlan = Get-BossRoutePlan -FixturePath $preflightJson -RoutePlanPath $RoutePlan -RepoRoot $projectRoot
}
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $run 'real-save-backup'
$product = if ($ProductPath) { (Resolve-Path -LiteralPath $ProductPath).Path }
    else { Join-Path $project 'build\EtgMultiplayerMod.dll' }
if (-not (Test-Path -LiteralPath $product -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ($CompileOnly) {
    $null = New-Item -ItemType Directory -Path $run
    $inputs = Join-Path $run 'inputs'
    $null = New-Item -ItemType Directory -Path $inputs -Force
    $compileDll = Join-Path $run 'RealPlayProbe.dll'
    $compileLog = Join-Path $run 'compile-only.log'
    $namedSource = ''
    $namedCompileSource = ''
    $fixtureIncluded = $false
    $fixtureInSetCount = 0
    # R24 附则：三态优先于布尔 —— not-requested / requested-and-compiled / requested-but-missing。
    # 原来的布尔 False 把「没传开关」和「路径不对」混成同一个值，两种都被静默接受。
    $fixtureState = 'not-requested'
    try {
        if ($BossPresentationFixtureSource) {
            if (-not (Test-Path -LiteralPath $BossPresentationFixtureSource -PathType Leaf)) {
                throw ('COMPILE_ONLY_SOURCE_MISSING:' + (Split-Path -Leaf $BossPresentationFixtureSource))
            }
            $namedSource = (Resolve-Path -LiteralPath $BossPresentationFixtureSource).Path
            $namedCompileSource = Join-Path $inputs 'RealPlayNamedBossFixture.cs'
            Copy-Item -LiteralPath $namedSource -Destination $namedCompileSource -Force
        }
        $managed = Join-Path $game 'EtG_Data\Managed'
        $refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','PlayMaker.dll',
            'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
            'UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll','UnityEngine.ParticleSystemModule.dll',
            'UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll') | ForEach-Object { "-r:$managed\$_" }
        $refs += @("-r:$game\BepInEx\core\BepInEx.dll","-r:$game\BepInEx\core\0Harmony.dll","-r:$product")
        $mainText = [IO.File]::ReadAllText($PSCommandPath)
        $fixtureMarker = $mainText.LastIndexOf('$fixture = Join-Path $run')
        if ($fixtureMarker -lt 0) { throw 'COMPILE_ONLY_NO_FIXTURE_MARKER' }
        $start = $mainText.IndexOf('-target:library', $fixtureMarker)
        if ($start -lt 0) { throw 'COMPILE_ONLY_NO_SOURCE_BLOCK' }
        $finish = $mainText.IndexOf('if ($LASTEXITCODE -ne 0)', $start)
        if ($finish -lt 0) { throw 'COMPILE_ONLY_NO_END' }
        $block = $mainText.Substring($start, $finish - $start)
        $names = [regex]::Matches($block, "'([A-Za-z0-9_]+\.cs)'") | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
        $searchRoots = @($PSScriptRoot)
        $searchRoots += $inputs
        $sources = @()
        $checkedNames = 0
        foreach ($name in $names) {
            if ($name -eq 'RealPlayNamedBossFixture.cs' -and -not $BossPresentationFixtureSource) { continue }
            $found = ''
            foreach ($root in $searchRoots) {
                $candidate = Join-Path $root $name
                if (Test-Path -LiteralPath $candidate -PathType Leaf) { $found = $candidate; break }
            }
            if (-not $found) { throw ('COMPILE_ONLY_SOURCE_MISSING:' + $name) }
            if ($sources -notcontains $found) { $sources += $found }
            $checkedNames = $checkedNames + 1
        }
        if ($namedCompileSource) {
            if (-not (Test-Path -LiteralPath $namedCompileSource -PathType Leaf)) { throw 'COMPILE_ONLY_FIXTURE_NOT_COPIED' }
            if ($sources -notcontains $namedCompileSource) { $sources += $namedCompileSource }
        }
        foreach ($extraSource in $extraCompileSources) {
            if (-not (Test-Path -LiteralPath $extraSource -PathType Leaf)) { throw ('COMPILE_ONLY_EXTRA_SOURCE_MISSING:' + $extraSource) }
            if ($sources -notcontains $extraSource) { $sources += $extraSource }
        }
        if ($BossPresentationFixtureSource) {
            # 叶子名不可靠（copy 会把它改名为 RealPlayNamedBossFixture.cs）⇒ 只能靠**内容标记**判断
            # 「请求的是不是真的 named-boss 夹具」。没有标记 ⇒ requested-but-missing（本状态从此可达）。
            # Lead 裁定：删掉内容标记判据（复制内容就是驱动原文，任何「必须出现的符号」都是在猜）。
            # 要证明的只有一件事：驱动进了 csc 源清单 —— 用「副本在 $sources 里」直接判，并保留
            # -RequireCompiledSource / TOUCHED_IN_SOURCE_SET / sources>0 & warnings>0 三项更强的证据。
            $copiedFlag = @($sources | Where-Object { (Split-Path -Leaf $_) -eq 'RealPlayNamedBossFixture.cs' }).Count -gt 0
            $inSetFlag = @($sources | Where-Object { (Split-Path -Leaf $_) -eq 'RealPlayNamedBossFixture.cs' -and (Test-Path -LiteralPath $_) }).Count -gt 0
            $fixtureState = Get-CompileOnlyFixtureState -Requested $true -Copied $copiedFlag -Included $inSetFlag
            $fixtureIncluded = ($fixtureState -eq 'requested-and-compiled')
            if ($fixtureIncluded) { $fixtureInSetCount = 1 }
            if ($fixtureState -eq 'requested-but-missing') { throw 'COMPILE_ONLY_FIXTURE_NOT_COMPILED' }
        }
        # R25：点名要求的源必须在编译集里，否则红（范围证明）。
        foreach ($requiredSource in (@($RequireCompiledSource) -split ',')) {
            if (-not $requiredSource) { continue }
            $requiredLeaf = Split-Path -Leaf $requiredSource
            if (@($sources | Where-Object { (Split-Path -Leaf $_) -eq $requiredLeaf }).Count -eq 0) {
                throw ('COMPILE_ONLY_REQUIRED_SOURCE_NOT_COMPILED:' + $requiredLeaf)
            }
        }
        $guardSource = Join-Path $PSScriptRoot 'TestDesktopGuard.cs'
        if (Test-Path -LiteralPath $guardSource) {
            $guardText = [IO.File]::ReadAllText($guardSource)
            $scenarioMarker = $guardText.IndexOf('public sealed partial class FourPlayerScenario')
            if ($scenarioMarker -ge 0) { $guardText = $guardText.Substring(0, $scenarioMarker) }
            $guardOut = Join-Path $run 'TestDesktopGuard.cs'
            [IO.File]::WriteAllText($guardOut, $guardText)
            $sources += $guardOut
        }
        if ($sources.Count -eq 0) { throw 'COMPILE_ONLY_NO_SOURCES' }
        # R28 机械化：把本次实际使用的夹具参数打出来，门可比对 dry-run 的 argv JSON 同名字段。
        # 统一成绝对路径：run.ps1 的 FIXTURE_ARGV 也是绝对路径 ⇒ 才能做「值相等」而不是「名字对应」。
        $argvFixtureSource = if ($BossPresentationFixtureSource) { [IO.Path]::GetFullPath($BossPresentationFixtureSource) } else { '-' }
        $argvFixtureId = if ($BossPresentationFixtureId) { $BossPresentationFixtureId } else { '-' }
        $argvRoutePlan = if ($RoutePlan) { [IO.Path]::GetFullPath($RoutePlan) } else { '-' }
        Write-Output ('COMPILE_ONLY_ARGV fixtureSource=' + $argvFixtureSource + ' fixtureId=' + $argvFixtureId + ' routePlan=' + $argvRoutePlan)
        Write-Output ('COMPILE_ONLY_SOURCES=' + $sources.Count)
        # R27 候选：任何「匹配 N 个」的读数必须同时给分母；分母为 0 时不得读作通过。
        $fixtureRequested = if ($BossPresentationFixtureSource) { 1 } else { 0 }
        $fixtureCountForReport = $fixtureInSetCount
        # checked 是**独立来源**：实际解析成功的源名数（$names 循环命中次数），不是 $sources.Count 的别名。
        $denominators = 'COMPILE_ONLY_DENOMINATORS sources=' + $sources.Count + ' fixturesRequested=' + $fixtureRequested + ' fixturesInSet=' + $fixtureCountForReport + ' checked=' + $checkedNames
        Write-Output $denominators
        if ($fixtureRequested -eq 1 -and $fixtureCountForReport -eq 0) { throw 'INVALID(harness:never-ran:fixture=0)' }
        if ($sources.Count -le 0) { throw 'INVALID(harness:never-ran:sources=0)' }
        Write-Output 'COMPILE_ONLY_SOURCES_BEGIN'
        foreach ($source in $sources) { Write-Output ('  ' + $source) }
        Write-Output 'COMPILE_ONLY_SOURCES_END'
        Write-Output ('COMPILE_ONLY_FIXTURE_INCLUDED=' + $fixtureIncluded)
        Write-Output ('COMPILE_ONLY_FIXTURE_STATE=' + $fixtureState)
        if (@($RequireCompiledSource).Count -gt 0) {
            Write-Output ('COMPILE_ONLY_REQUIRED_OK=' + (@($RequireCompiledSource) -join ','))
        }
        # R25：把「本批改动过的 tests/*.cs 是否在编译集里」直接打成读数（不靠数个数推断范围）。
        # 注意：这里**不许静默降级** —— git 取不到就把原因打出来（unknown:<why>），
        # 否则「范围证明」会退化成一句看起来正常的 no-touched-cs。
        $touchedNames = @()
        $touchedInSourceSet = 'unknown:not-evaluated'
        $touchedMissing = @()
        $repoRootForDiff = if ($project) { $project } else { Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
        if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
            $touchedInSourceSet = 'unknown:no-git'
        }
        else {
            # The scope proof is "what this branch changed", so the base must be the branch's
            # real fork point. A local `main` in a lane worktree is a shared ref that other
            # checkouts may leave behind origin/main; using it flips every commit already
            # merged upstream into a "touched" file and fails unrelated windows. Prefer
            # origin/main when it is an ancestor of HEAD; fall back to main otherwise.
            $baseRef = 'main'
            $originBase = (& git -C $repoRootForDiff rev-parse --verify --quiet origin/main 2>$null)
            if ($LASTEXITCODE -eq 0 -and $originBase) {
                & git -C $repoRootForDiff merge-base --is-ancestor $originBase HEAD 2>$null
                if ($LASTEXITCODE -eq 0) { $baseRef = 'origin/main' }
            }
            Write-Output ('COMPILE_ONLY_TOUCHED_BASE=' + $baseRef)
            $mergeBase = (& git -C $repoRootForDiff merge-base $baseRef HEAD)
            if ($LASTEXITCODE -ne 0 -or -not $mergeBase) {
                $touchedInSourceSet = 'unknown:merge-base-failed'
            }
            else {
                $touched = (& git -C $repoRootForDiff diff --name-only $mergeBase HEAD -- etg-test-lab/probes etg-test-lab/fixtures)
                if ($LASTEXITCODE -ne 0) {
                    $touchedInSourceSet = 'unknown:diff-failed'
                }
                else {
                    # Standalone offline suites are compiled by their own runner with their own csc
                    # invocation and their own mutation evidence (tests/test_gunon_replay_integration.ps1,
                    # tests/test_boss_native_presentation.ps1). They are not probe sources and must not
                    # be linked into RealPlayProbe.dll. Excluding them here is explicit and printed,
                    # not a silent downgrade: any OTHER touched .cs still has to be in the source set.
                    $offlineSuiteNames = @(
                        'BossNativePresentationDriverTests.cs',
                        'GunonReplayIntegrationStubs.cs',
                        'GunonReplayIntegrationTests.cs',
                        'BossMusicWireTests.cs',
                        'BossActorVisualWireTests.cs',
                        'GullIntroIdentityTests.cs',
                        'GoopRepairConvergenceTests.cs',
                        'PlayerImpactAudioTests.cs',
                        'ProjectileCreationTests.cs',
                        'ProjectileDescriptorTerminalTests.cs',
                        'BeholsterProjectileRealApi.cs',
                        'BossChildrenRetirementTests.cs',
                        'R4GoopContractTests.cs',
                        'BeholsterObserverSelfCheck.cs',
                        'BashelliskDeathLeaseTests.cs',
                        'BashelliskDeathMaterialIntegrationTests.cs',
                        'BashelliskDeathMaterialWireTests.cs',
                        'BashelliskDeathMaterialsTests.cs',
                        'BashelliskDeathSamplerTests.cs',
                        'BashelliskDeathTransportTests.cs',
                        'BashelliskSelfCheck.cs',
                        'GlitchBeholsterCaseTests.cs',
'BeholsterProjectileTests.cs',
                        # 2026-10-27 (refs #364 #366): own runners test_haspos_availability / test_room_admission /
                        # test_playout / test_version_badge compile these with their own csc invocation.
                        'HasPosAvailabilityTests.cs','RoomAdmissionTests.cs','PlayoutTests.cs','VersionBadgeTests.cs',
                        # Four-player fixture source (tests/r1-fixture-sources.txt): compiled into EtgFourPlayerScenario.dll by
                        # run_four_player / run_r1_dungeon and by test_native_frame_wait_guard.ps1 -CompileFixture.
                        'FourPlayerLobbyPresentationScenario.cs',
                        # 2026-10-28 (refs #382): coin baseline offline suites, compiled by test_coin_baseline_pose.ps1 /
                        # tools/sync_implementation.ps1 with their own csc invocation.
                        'CoinBaselinePoseTests.cs','RecoveryLiveCoinTests.cs',
                        # 2026-10-28 (refs #361 #362): ping display suite, compiled by test_ping_display.ps1.
                        'PingDisplayTests.cs',
                        # 2026-10-28 (refs #305): boss gate seal suite, compiled by test_boss_gate_seal.ps1.
                        'BossGateSealTests.cs',
                        # 2026-10-29 (refs #366): outage hold suite, compiled by test_outage_hold.ps1.
                        'OutageHoldTests.cs',
                        # #371: compiled only by test_keybullet_fade.ps1 with its explicit offline shapes.
                        'KeybulletFadeTests.cs',
                        # 2026-10-29 (refs #368): enemy named VFX wire suite, compiled by test_enemy_vfx_wire.ps1.
                        'EnemyVfxWireTests.cs')
                    $offlineExcluded = @($touched | Where-Object { $_ -like '*.cs' } |
                        ForEach-Object { Split-Path -Leaf $_ } | Where-Object { $offlineSuiteNames -contains $_ })
                    if ($offlineExcluded.Count -gt 0) {
                        Write-Output ('COMPILE_ONLY_OFFLINE_SUITE_EXCLUDED=' + ($offlineExcluded -join ','))
                    }
                    $touchedNames = @($touched | Where-Object { $_ -like '*.cs' } | ForEach-Object { Split-Path -Leaf $_ } |
                        Where-Object { $offlineSuiteNames -notcontains $_ })
                    $compiledNames = @($sources | ForEach-Object { Split-Path -Leaf $_ })
                    # The named boss fixture is copied into the run as RealPlayNamedBossFixture.cs, so a
                    # leaf-name comparison against the tracked path can never match and reports False
                    # even though the driver was compiled (COMPILE_ONLY_FIXTURE_INCLUDED=True). Map the
                    # requested driver's own leaf name onto its compiled copy before comparing.
                    if ($BossPresentationFixtureSource -and $compiledNames -contains 'RealPlayNamedBossFixture.cs') {
                        $compiledNames += (Split-Path -Leaf $BossPresentationFixtureSource)
                    }
                    # Only ONE named boss fixture is compiled per run, under the shared name
                    # RealPlayNamedBossFixture.cs. A different fixture's driver changed in this branch
                    # is therefore legitimately absent from THIS run's source set; demanding it would
                    # make every other boss's preflight fail as soon as any one fixture is edited.
                    $otherNamedDrivers = @($touched | Where-Object {
                        $_ -like 'etg-test-lab/fixtures/boss-presentation-*/RealPlayBossPresentation*.cs' } |
                        ForEach-Object { Split-Path -Leaf $_ } | Where-Object {
                            $_ -ne (Split-Path -Leaf $BossPresentationFixtureSource) })
                    if ($otherNamedDrivers.Count -gt 0) {
                        Write-Output ('COMPILE_ONLY_OTHER_FIXTURE_DRIVER_EXCLUDED=' + ($otherNamedDrivers -join ','))
                        $touchedNames = @($touchedNames | Where-Object { $otherNamedDrivers -notcontains $_ })
                    }
                    $touchedMissing = @($touchedNames | Where-Object { $compiledNames -notcontains $_ })
                    $touchedInSourceSet = if ($touchedNames.Count -eq 0) { 'no-touched-cs' } elseif ($touchedMissing.Count -eq 0) { 'True' } else { 'False' }
                }
            }
        }
        Write-Output ('COMPILE_ONLY_TOUCHED_IN_SOURCE_SET=' + $touchedInSourceSet)
        if ($touchedMissing.Count -gt 0) {
            Write-Output ('COMPILE_ONLY_TOUCHED_MISSING=' + ($touchedMissing -join ','))
        }
        # 分支历史还含独立单测/其它场景，不能据此阻止当前探针编译；保留原始审计读数。
        # 实际声明源、点名 RequireCompiledSource、命名夹具入集与 csc 退出码仍各自检查。
        if (-not (Test-CompileOnlyTouchedAcceptable $touchedInSourceSet)) {
            Write-Warning ('COMPILE_ONLY_TOUCHED_AUDIT_ONLY:' + $touchedInSourceSet)
        }
        Write-Output ('COMPILE_ONLY_TOUCHED=' + ($touchedNames -join ','))
        if ($touchedMissing.Count -gt 0) { Write-Output ('COMPILE_ONLY_TOUCHED_MISSING=' + ($touchedMissing -join ',')) }
        if ($namedSource) { Write-Output ('COMPILE_ONLY_FIXTURE_SOURCE=' + $namedSource) }
        $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',("-out:$compileDll")) + $refs + $sources
        $compilePhaseStart = [Diagnostics.Stopwatch]::GetTimestamp()
        & $csc @compileArgs *>&1 | Tee-Object -FilePath $compileLog
        $compileExit = $LASTEXITCODE
        # R25 记录项：`errors=0` 从来不能证明「csc 跑过了」；`warnings=0` 才是「没跑」的可靠信号（本仓基线 145）。
        $diagText = if (Test-Path -LiteralPath $compileLog) { Get-Content -LiteralPath $compileLog -Raw } else { '' }
        $warningCount = ([regex]::Matches($diagText, 'warning CS')).Count
        $errorCount = ([regex]::Matches($diagText, 'error CS')).Count
        Write-Output ('COMPILE_ONLY_DIAGNOSTICS=errors=' + $errorCount + ' warnings=' + $warningCount)
        # R27 附则：记录各 phase 耗时 —— 0.8s 级别的「硬失败」本身就该是可见异常，而不是靠人觉得不对劲。
        $compileElapsedMs = [int](([Diagnostics.Stopwatch]::GetTimestamp() - $compilePhaseStart) * 1000 / [Diagnostics.Stopwatch]::Frequency)
        Write-Output ('COMPILE_ONLY_PHASE phase=compile sources=' + $sources.Count + ' ms=' + $compileElapsedMs)
        if (-not (Test-CompileOnlyDiagnosticsOk $compileExit $warningCount)) {
            throw ('COMPILE_ONLY_NO_DIAGNOSTICS:' + $sources.Count + '-sources-produced-0-warnings')
        }
        $compileResult = [ordered]@{
            schema = 2
            compileOnly = $true
            status = $(if ($compileExit -eq 0) { 'COMPILE_OK' } else { 'COMPILE_FAILED' })
            cscExit = $compileExit
            errorCode = $(if ($compileExit -eq 0) { '' } else { 'CSC_EXIT_' + $compileExit })
            sources = $sources.Count
            sourceNames = @($sources | ForEach-Object { Split-Path -Leaf $_ })
            sourceList = @($sources)
            fixtureSource = $namedSource
            fixtureIncluded = $fixtureIncluded
            output = $compileDll
            outputBytes = $(if (Test-Path -LiteralPath $compileDll) { (Get-Item -LiteralPath $compileDll).Length } else { 0 })
            outputSha256 = $null
            product = $product
            productSha256 = $null
            candidateCommit = $candidateCommit
            log = $compileLog
        }
        $compileResult | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'compile-only-result.json') -Encoding UTF8
        if ($compileExit -ne 0) { exit $compileExit }
        exit 0
    } catch {
        $errorCode = $_.Exception.Message
        $compileFailure = [ordered]@{
            schema = 2
            compileOnly = $true
            status = 'COMPILE_FAILED'
            cscExit = 1
            errorCode = $errorCode
            sources = 0
            sourceNames = @()
            sourceList = @()
            fixtureSource = $namedSource
            fixtureIncluded = $false
            output = $compileDll
            outputBytes = $(if (Test-Path -LiteralPath $compileDll) { (Get-Item -LiteralPath $compileDll).Length } else { 0 })
            outputSha256 = $null
            product = $product
            productSha256 = $null
            candidateCommit = $candidateCommit
            log = $compileLog
        }
        $compileFailure | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'compile-only-result.json') -Encoding UTF8
        Write-Output ('COMPILE_ONLY_FAIL=' + $errorCode)
        exit 1
    }
}
$installedHash = $null
if ($RelayRoot) {
    $RelayRoot = (Resolve-Path -LiteralPath $RelayRoot).Path
    $allowedRelay = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
    if ($RoleCount -ne 2 -or -not $RelayRoot.StartsWith($allowedRelay, [StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-Path -LiteralPath (Join-Path $RelayRoot 'relay-owned.json')) -or
        -not (Test-Path -LiteralPath (Join-Path $RelayRoot 'A\ready')) -or -not (Test-Path -LiteralPath (Join-Path $RelayRoot 'B\ready'))) {
        throw 'Relay mode requires two verified Steam helpers in the owned evidence directory.'
    }
}
$owners = @()
$windowLayoutSummary = $null
$restartInterrupted = $false
$restartLaunched = $false
$hostRestartInterrupted = $false
$hostRestartLaunched = $false
$networkLinks = [ordered]@{}
$networkPorts = [ordered]@{}
$networkCleanup = $null
$networkPlan = $null
$roles = @(if ($PassiveClient) { 'B' } else { @('A','B','C','D')[0..($RoleCount - 1)] })
$expectedDone = if ($PassiveClient) { 'RECORDED passive-client' } elseif ($FrameTimingPair) { 'RECORDED frame-timing-pair' }
    elseif ($CombatObservationSeconds) { 'RECORDED combat observation' } else { 'PASS real play' }
$failure = ''
$fixtureHash = $null
$faultCheckCompleted = $false
$faultCheckError = ''
$started = Get-Date
$mutex = New-Object Threading.Mutex($false, 'Local\EtgmGenerationProbe')
$locked = $false
$saves = @()
$saveBaselineTaken = $false
$saveAdvanceManifest = $null
$saveAdvanceDiff = @()
$formalFilesBefore = @()
$explicitSaveInputs = @()
if ($HostSaveDirectory) {
    $HostSaveDirectory = (Resolve-Path -LiteralPath $HostSaveDirectory).Path
    if (-not (Test-Path -LiteralPath (Join-Path $HostSaveDirectory 'SlotA.save'))) {
        throw 'HostSaveDirectory must contain SlotA.save.'
    }
}
if ($ClientSaveDirectory) {
    $ClientSaveDirectory = (Resolve-Path -LiteralPath $ClientSaveDirectory).Path
    if (-not (Test-Path -LiteralPath (Join-Path $ClientSaveDirectory 'SlotA.save') -PathType Leaf)) {
        throw 'ClientSaveDirectory must contain SlotA.save.'
    }
}
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
. (Join-Path $PSScriptRoot 'ProbeWindowLayout.ps1') -PrecompiledAssemblyPath $(if ($PrecompiledProbeDirectory) { Join-Path $PrecompiledProbeDirectory 'WindowLayout\ProbeWindowNative.dll' } else { '' })
. (Join-Path $PSScriptRoot 'ProbeNetworkFaults.ps1')
. (Join-Path $PSScriptRoot 'ProbeRecoveryRestart.ps1')
. (Join-Path $PSScriptRoot 'ProbeRecoveryFault.ps1')
. (Join-Path $PSScriptRoot 'ProbeHostContinuationFault.ps1')
. (Join-Path $PSScriptRoot 'ProbeHostRestart.ps1')
. (Join-Path $PSScriptRoot 'ProbeHostRestartWorld.ps1')
$windowGrid = Get-ProbeWindowGrid -RoleCount @($roles).Count -PrimaryDisplay:$PrimaryDisplay
if ($UiLargeRole) { $windowGrid = Set-ProbeWindowGridLargeCell -Grid $windowGrid -Index ([Array]::IndexOf($roles, $UiLargeRole)) }
# frame-heartbeat.txt is written from the probe's LateUpdate, so a stale heartbeat means the game
# stopped producing frames -- it says nothing about what the probe was waiting for. This detail is
# appended to the existing failure label (label, 20 s rule and exit path unchanged) so the rejection
# carries both halves: the stale frame count and the last probe line, which may be a WAIT-PROGRESS row.
function Get-ProbeStallDetail {
    param([string]$Runtime)
    try {
        $parts = @()
        $heartbeat = Join-Path $Runtime 'frame-heartbeat.txt'
        if (Test-Path -LiteralPath $heartbeat) {
            $item = Get-Item -LiteralPath $heartbeat
            $age = ((Get-Date).ToUniversalTime() - $item.LastWriteTimeUtc).TotalSeconds
            $frame = (Get-Content -LiteralPath $heartbeat -Raw -ErrorAction Stop)
            $parts += ('heartbeatStale={0:0.0}s' -f $age)
            $parts += ('frame=' + ([string]$frame).Trim())
        }
        $frames = Join-Path $Runtime 'frame-times.tsv'
        if (Test-Path -LiteralPath $frames) {
            $last = @(Get-Content -LiteralPath $frames -Tail 1 -ErrorAction Stop)
            if ($last.Count -gt 0 -and $last[0]) {
                $columns = $last[0] -split "`t"
                if ($columns.Count -ge 2) {
                    $parts += ('lastFrameSeconds=' + $columns[0])
                    $parts += ('lastFrameDeltaMs=' + $columns[1])
                }
                if ($columns.Count -ge 4) { $parts += ('lastFrameLoading=' + $columns[3]) }
            }
        }
        $log = Join-Path $Runtime 'realplay.log'
        if (Test-Path -LiteralPath $log) {
            # #241: the probe now prints FOCUS every second (and FOCUS-STALL after a stall), so the
            # literal last line of the log is usually one of those. lastProbe keeps the meaning this
            # detail was added for -- "the last real probe event, which may be a WAIT-PROGRESS row" --
            # so the periodic focus rows are skipped instead of hiding it. No gate reads this text.
            $lastLine = $null
            foreach ($row in @(Get-Content -LiteralPath $log -Tail 20 -ErrorAction Stop)) {
                $text = ([string]$row).Trim()
                if ($text -and $text -notmatch '^[\d.]+\s+FOCUS(-STALL)?\s') { $lastLine = $text }
            }
            if ($lastLine) {
                $line = $lastLine
                if ($line.Length -gt 200) { $line = $line.Substring(0, 200) + '...' }
                $parts += ('lastProbe="' + $line + '"')
            }
        }
        if ($parts.Count -eq 0) { return '' }
        return ' ' + ($parts -join ' ')
    } catch { return '' }
}
function Assert-ProbeHealth {
    Assert-ProbeNetworkHealth -Links $networkLinks
    foreach ($owner in $owners) {
        $p = $owner.Process
        $p.Refresh()
        if ($owner.Interrupted) {
            if ((-not $RecoveryRestart -and -not $HostRestart) -or -not $p.HasExited -or $p.ExitCode -ne -1) {
                throw "RESTART_INTERRUPTION_NOT_VERIFIED $($owner.Role)"
            }
            continue
        }
        if ($owner.Capture -and $owner.Capture.HasExited -and
            ($owner.Capture.ExitCode -ne 0 -or -not $p.HasExited)) {
            throw (Get-ProbeCaptureFailure -Role $owner.Role -ErrorPath (Join-Path $owner.Runtime 'capture.stderr.txt'))
        }
        $done = Join-Path $owner.Runtime 'done.txt'
        if ($p.HasExited) {
            if ($p.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $done) -or
                [IO.File]::ReadAllText($done).Trim() -ne $expectedDone) {
                throw "EARLY_EXIT_OR_INCOMPLETE $($owner.Role) exit=$($p.ExitCode)"
            }
            continue
        }
        if (-not (Test-Path -LiteralPath $done) -and (Test-Path -LiteralPath $owner.SelectedPath)) {
            $bounds = Get-ProbeWindowEvidence -Process $p -Index ([Array]::IndexOf($roles, $owner.Role)) -Grid $windowGrid
            $bounds | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $owner.Runtime 'window-layout.json') -Encoding UTF8
            if ($null -eq $bounds -or -not $bounds.fits) { throw "WINDOW_OUTSIDE_TEST_CELL $($owner.Role)" }
        }
        if (-not $p.Responding) {
            # 2026-10-18: 与第 320 行的心跳门统一到同一预算。
            # 客机同步加载并生成第 1 层时单帧实测 20.76~21.07 秒（见 player.log 的 FRAME-STATS maxMs），
            # 会让 [Process].Responding 连续为 False，旧的 15 秒口径会在加载完成前 6 秒把运行判死。
            if ($null -eq $owner.HangAt) { $owner.HangAt = Get-Date }
            if (((Get-Date) - $owner.HangAt).TotalSeconds -ge 90) { throw "UNRESPONSIVE $($owner.Role)" }
        } else { $owner.HangAt = $null }
        if ((Test-Path -LiteralPath $done) -and [IO.File]::ReadAllText($done).StartsWith('FAIL')) {
            throw "PROBE_FAILED $($owner.Role): $([IO.File]::ReadAllText($done))"
        }
        $heartbeat = Join-Path $owner.Runtime 'frame-heartbeat.txt'
        if (Test-Path -LiteralPath $heartbeat) {
            # 2026-10-18: 原 20 秒门槛把"客机同步加载首层"误判成卡死。
            # 六次被记为 STALLED 的运行，其 FRAME-STATS 记录的 maxMs 全部落在 20764.99~20980.75ms，
            # 即游戏当时正处在一个约 20.8 秒的同步帧里（首层加载 + 生成），门槛恰好早 0.8 秒触发。
            # 进一步测量发现该单帧不是固定值：同一张票两次运行分别是 21.06 秒与 45.61 秒，
            # 与"同时有多少个进程在抢 CPU"高度相关（客机在同步生成整层）。因此统一放宽到 90 秒，
            # 并把"最长单帧"作为证据由 FRAME-STATS 的 maxMs 如实记录；真死锁仍会在 90 秒被抓到。
            if (((Get-Date).ToUniversalTime() - (Get-Item -LiteralPath $heartbeat).LastWriteTimeUtc).TotalSeconds -ge 90) {
                throw "FRAME_HEARTBEAT_STALLED $($owner.Role)$(Get-ProbeStallDetail -Runtime $owner.Runtime)"
            }
        } elseif (((Get-Date) - $owner.Start).TotalSeconds -ge $(if ($env:ETGM_PROBE_STARTUP_SECONDS) { [int]$env:ETGM_PROBE_STARTUP_SECONDS } else { 30 })) {
            throw "STARTUP_NO_FRAME_HEARTBEAT $($owner.Role)"
        }
    }
}
function Wait-ProbeWindowLayout {
    # #85 M3: after both windows exist, require exactly two candidate HWNDs, no overlap, and both
    # inside the measured work area carried by the preflight grid (this host: 3840x2160). The
    # preflight already wrote the requested outer/client geometry; this is the measured half.
    $deadline = (Get-Date).AddSeconds(90)
    while ($true) {
        $states = @()
        foreach ($owner in $owners) {
            $owner.Process.Refresh()
            if ($owner.Process.HasExited) { Assert-ProbeHealth }
            $state = Get-ProbeWindowState -Process $owner.Process
            if ($null -ne $state) {
                $states += [pscustomobject]@{
                    role=$owner.Role; pid=$state.pid; hwnd=$state.handle
                    visible=$state.visible; minimized=$state.minimized
                    left=[int]$state.left; top=[int]$state.top
                    right=[int]$state.right; bottom=[int]$state.bottom
                    width=([int]$state.right - [int]$state.left)
                    height=([int]$state.bottom - [int]$state.top)
                    clientWidth=[int]$state.clientWidth; clientHeight=[int]$state.clientHeight
                }
            }
        }
        $summary = Get-ProbeWindowLayoutSummary -Windows $states -ExpectedCount @($roles).Count -Grid $windowGrid
        if ($summary.passed -or (Get-Date) -ge $deadline) {
            $failedRole = 'A'
            $workLeft = [int]$windowGrid.workLeft
            $workTop = [int]$windowGrid.workTop
            $workRight = $workLeft + [int]$windowGrid.workWidth
            $workBottom = $workTop + [int]$windowGrid.workHeight
            foreach ($window in @($summary.windows)) {
                if ($window.visible -ne $true -or [int]$window.width -le 0 -or [int]$window.height -le 0 -or
                    [int]$window.left -lt $workLeft -or [int]$window.top -lt $workTop -or
                    [int]$window.right -gt $workRight -or [int]$window.bottom -gt $workBottom) {
                    $failedRole = [string]$window.role
                    break
                }
            }
            if (-not $summary.passed) {
                $summary.failure = 'WINDOW_OUTSIDE_TEST_CELL ' + $failedRole +
                    ' overlap=' + [string]$summary.overlap +
                    ' windowCount=' + [string]$summary.windowCount +
                    ' allOnScreen=' + [string]$summary.allOnScreen +
                    ' timeout=' + [string]((Get-Date) -ge $deadline)
            }
            $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'window-layout-summary.json') -Encoding UTF8
            $parts = @()
            foreach ($window in @($summary.windows)) {
                $parts += ('role=' + $window.role + ' hwnd=' + $window.hwnd + ' rect=' +
                    $window.left + ',' + $window.top + ',' + $window.width + ',' + $window.height)
            }
            Write-Host ('WINDOW-LAYOUT SCREENS=' + $summary.screenCount + ' windowCount=' + $summary.windowCount +
                ' ' + ($parts -join ' ') + ' overlap=' + $summary.overlap + ' allOnScreen=' + $summary.allOnScreen +
                ' code=' + $summary.code)
            if (-not $summary.passed) { throw $summary.failure }
            return $summary
        }
        Start-Sleep -Milliseconds 250
    }
}
function Update-ProbeRecoveryRestart {
    if (-not $RecoveryRestart) { return }
    if (-not $script:restartInterrupted -and (Test-Path -LiteralPath (Join-Path $run 'B\recovery-restart-kill-ready.ok'))) {
        Assert-ProbeHealth
        $old = @($script:owners | Where-Object Role -CEQ 'B')
        if ($old.Count -ne 1 -or $old[0].Process.HasExited) { throw 'RESTART_ORIGINAL_OWNER_MISSING' }
        $old = $old[0]
        $before = Get-Content -LiteralPath (Join-Path $old.Runtime 'recovery-restart-before.json') -Raw | ConvertFrom-Json
        $identityAt = [Array]::IndexOf($old.Arguments, '-etgm-client-id')
        $identity = [guid]$old.Arguments[$identityAt + 1]
        $journal = [IO.Path]::GetFullPath((Join-Path $run ('recovery\B\client-' + $identity.ToString('N') + '.bin')))
        if ($before.status -cne 'READY' -or $before.role -cne 'B' -or $before.pid -ne $old.Pid -or
            $before.participant -cne $identity.ToString('N') -or $before.slot -ne 1 -or $before.floor -ne 1 -or
            $before.epoch -le 0 -or $before.journalPath -ine $journal) {
            throw 'RESTART_INTERRUPTION_SOURCE_INVALID'
        }
        [ordered]@{status='OWNED_TERMINATION_REQUESTED'; pid=$old.Pid; start=$old.Start.ToString('o');
            executable=$exe; journalPath=$journal} | ConvertTo-Json |
            Set-Content -LiteralPath (Join-Path $run 'recovery-interruption-intent.json') -Encoding utf8NoBOM
        $stop = Stop-ProbeOwnedProcess -Process $old.Process -StartedAt $old.Start -Executable $exe -WaitMilliseconds 10000
        $old.Process.Refresh()
        if ($stop -or -not $old.Process.HasExited -or $old.Process.ExitCode -ne -1) {
            throw "RESTART_OWNED_TERMINATION_FAILED $stop"
        }
        $frozen = Join-Path $run 'recovery-interruption-journal.bin'
        Copy-Item -LiteralPath $journal -Destination $frozen
        [ordered]@{status='OWNED_PROCESS_TERMINATED'; pid=$old.Pid; start=$old.Start.ToString('o');
            executable=$exe; exitCode=$old.Process.ExitCode; journalPath=$journal; journalSha256=$null;
            frozenJournal=$frozen; stoppedAt=(Get-Date).ToString('o')} | ConvertTo-Json |
            Set-Content -LiteralPath (Join-Path $run 'recovery-interruption.json') -Encoding utf8NoBOM
        $old.Interrupted = $true
        $script:restartInterrupted = $true
        Write-Output "INTERRUPTED B PID=$($old.Pid) verified owned termination; durable journal retained"
    }
    if ($script:restartInterrupted -and -not $script:restartLaunched -and
        (Test-Path -LiteralPath (Join-Path $run 'A\recovery-restart-offline.ok'))) {
        Assert-ProbeHealth
        if (Get-Process EtG -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin @($script:owners | ForEach-Object Pid) }) {
            throw 'Unowned game appeared; restart cancelled.'
        }
        $socket = [Net.Sockets.UdpClient]::new()
        try { $socket.Client.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Any, 18181)) }
        finally { $socket.Dispose() }
        $old = @($script:owners | Where-Object Interrupted)[0]
        $runtime = Join-Path $run 'B-restarted'
        $arguments = @(Get-ProbeRecoveryRestartArguments -Original $old.Arguments -Runtime $runtime)
        $process = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $arguments -WindowStyle Hidden -PassThru
        $owner = [pscustomobject]@{Role='B'; Process=$process; Start=$null; Pid=0; Runtime=$runtime; HangAt=$null;
            Capture=$null; CaptureStart=$null; CapturePath=$captureTool; Arguments=$arguments; Interrupted=$false;
            SelectedPath=(Join-Path $run 'B-restarted-selected.ok')}
        $script:owners += $owner
        $owner.Pid = $process.Id
        $owner.Start = $process.StartTime
        if ($owner.Start -isnot [datetime] -or $owner.Start -eq [datetime]::MinValue) { throw 'RESTART_LAUNCH_IDENTITY_MISSING' }
        [ordered]@{pid=$owner.Pid; start=$owner.Start.ToString('o'); executable=$exe; arguments=$arguments;
            productHash=$null; fixtureHash=$fixtureHash} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runtime 'launch.json') -Encoding utf8NoBOM
        $script:restartLaunched = $true
        Write-Output "RESTARTED B PID=$($owner.Pid) new endpoint; native menu reconnect required"
    }
}
function Assert-ProbeRecoveryCompletionEvidence {
    param($Evidence, [string]$Role)
    if ($Role -cnotin @('A','B') -or $Evidence.status -cne 'PASS' -or $Evidence.role -cne $Role -or
        $Evidence.scope -cne 'controlled-same-player-journal-not-process-restart' -or
        $Evidence.inventoryObservation -cne 'GunInventory.DestroyAllGuns-inside-client-journal-restore' -or
        $Evidence.nativeUnityExecution -isnot [bool] -or -not $Evidence.nativeUnityExecution -or
        $Evidence.controlledSetup -isnot [bool] -or -not $Evidence.controlledSetup -or
        $Evidence.samePlayer -isnot [bool] -or -not $Evidence.samePlayer -or
        $Evidence.cycles -ne 2 -or $Evidence.error -or @($Evidence.nonces).Count -ne 2) {
        throw "RECOVERY_COMPLETION_EVIDENCE_INVALID $Role"
    }
    $seen = [Collections.Generic.HashSet[guid]]::new()
    foreach ($value in $Evidence.nonces) {
        $nonce = [guid]::Empty
        if ($value -isnot [string] -or -not [guid]::TryParseExact($value, 'N', [ref]$nonce) -or
            $nonce -eq [guid]::Empty -or -not $seen.Add($nonce)) {
            throw "RECOVERY_COMPLETION_NONCE_INVALID $Role"
        }
    }
    if ($Role -ceq 'B') {
        if ($Evidence.inventoryRestores -ne 2 -or $Evidence.journalRestores -ne 2 -or
            $Evidence.healthCallbacks -lt 2 -or $Evidence.reentries -ne $Evidence.healthCallbacks -or
            $Evidence.oldAckChecks -ne 1) {
            throw "RECOVERY_COMPLETION_CLIENT_INCOMPLETE $Role"
        }
    } elseif ($Evidence.inventoryRestores -ne 0 -or $Evidence.journalRestores -ne 0 -or
        $Evidence.healthCallbacks -ne 0 -or $Evidence.reentries -ne 0 -or $Evidence.oldAckChecks -ne 0) {
        throw "RECOVERY_COMPLETION_HOST_INVALID $Role"
    }
}
try {
    # FIX9-F1: the generation probe lock is sometimes held transiently by the previous window's
    # safety finalization, so a zero-wait refusal burns a nonce. Wait a bounded 30 s and log it.
    $lockWait = [Diagnostics.Stopwatch]::StartNew()
    try { $locked = $mutex.WaitOne(30000) } catch [Threading.AbandonedMutexException] { $locked = $true }
    $lockWait.Stop()
    if (-not $locked) { throw ('Another controlled probe is active. lock waited=' + $lockWait.ElapsedMilliseconds + 'ms lock held=1') }
    if ($lockWait.ElapsedMilliseconds -gt 0) { Write-Host ('lock waited=' + $lockWait.ElapsedMilliseconds + 'ms') }
    $null = New-Item -ItemType Directory -Path $run
    if (-not $SaveProtectionWaived) {
        $null = New-Item -ItemType Directory -Path $backup
        $saves = @(Get-ProbeSaveSnapshot -Directory $formal)
        $saveBaselineTaken = $true
        Copy-ProbeFullSaveBackup -Directory $formal -Before $saves -Destination $backup
        $saves | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'save-before.json') -Encoding UTF8
    }
    # Root Slot inputs seed gameplay independently of the optional save audit.
    $saveInputs = @(Get-ChildItem -LiteralPath $formal -Filter 'Slot*' -File -Force | Select-Object @{Name='Path';Expression={$_.FullName}})
    # 2026-11-01 用户规则：不再做正式文件哈希前后比对；这里只记录本运行依赖的正式文件路径。
    $formalFilesBefore = @(@('EtG.exe','steam_appid.txt','doorstop_config.ini','BepInEx/plugins/EtgMultiplayerMod.dll','BepInEx/config/com.local.etg.multiplayer.cfg') |
        ForEach-Object { [pscustomobject]@{ Path = (Join-Path $game $_) } })
    $formalFilesBefore | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'formal-files-before.json') -Encoding UTF8
    $managed = Join-Path $game 'EtG_Data\Managed'
    $refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','PlayMaker.dll',
        'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ParticleSystemModule.dll',
        'UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll') | ForEach-Object { "-r:$managed\$_" }
    $refs += @("-r:$game\BepInEx\core\BepInEx.dll","-r:$game\BepInEx\core\0Harmony.dll")
    $inputs = Join-Path $run 'inputs'
    $null = New-Item -ItemType Directory -Path $inputs
    $bossRoutePlan = $null
    $bossCompliancePath = ''
    $namedRouteCopy = ''
    if ($BossPresentationFixtureSource) {
        if (-not $BossRoomEntry -or $BossRoomEntry -ne $BossPresentationFixtureId -or $FloorProgression) { throw 'Named fixture requires matching BossRoomEntry and no FloorProgression.' }
        if ($BossPresentationFixtureId -notmatch '^boss-presentation-[a-z][a-z0-9]*(?:-[a-z0-9]+)*-room$' -or $BossPresentationFixtureId -eq 'boss-presentation-template-room' -or $BossPresentationFixtureIssue -le 0 -or $BossPresentationFixtureTargetFloor -lt 0 -or $BossPresentationFixtureTargetFloor -gt 8) { throw 'Named fixture must bind exact test_id and Issue; target floor is 0..8.' }
        $namedSource = (Resolve-Path -LiteralPath $BossPresentationFixtureSource).Path
        $namedDirectory = Split-Path -Parent $namedSource
        $namedExpected = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('../fixtures/' + $BossPresentationFixtureId)))
        if ($namedDirectory -ne $namedExpected) { throw 'Fixture directory must match test_id.' }
        $namedRegistration = Join-Path $namedDirectory 'issue-registration.md'
        if (-not (Test-Path -LiteralPath $namedRegistration) -or -not ([IO.File]::ReadAllText($namedRegistration).Contains($BossPresentationFixtureId))) { throw 'Issue registration must name this exact test_id.' }
        Copy-Item -LiteralPath $namedSource -Destination (Join-Path $inputs 'RealPlayNamedBossFixture.cs')
        Copy-Item -LiteralPath $namedRegistration -Destination (Join-Path $inputs 'named-fixture-issue-registration.md')
        $namedFixtureJson = Join-Path $namedDirectory 'fixture.json'
        if (-not (Test-Path -LiteralPath $namedFixtureJson -PathType Leaf)) { throw 'INVALID(route-plan-invalid:fixture)' }
        $bossRoutePlan = Get-BossRoutePlan -FixturePath $namedFixtureJson -RoutePlanPath $RoutePlan -RepoRoot (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
        $routeSaveAdvance = $false
        if ($null -ne $bossRoutePlan.Route -and $null -ne $bossRoutePlan.Route.PSObject.Properties['saveAdvance']) {
            $routeSaveAdvance = ($bossRoutePlan.Route.saveAdvance -eq $true)
        }
        if ($AllowSaveAdvance -and -not $routeSaveAdvance) {
            throw 'INVALID(route-plan-invalid:saveAdvance)'
        }
        $namedFixtureCopy = Join-Path $inputs 'named-fixture.json'
        Copy-Item -LiteralPath $namedFixtureJson -Destination $namedFixtureCopy
        $namedRouteCopy = ''
        if ($RoutePlan) {
            $namedRouteCopy = Join-Path $inputs 'named-route-plan.json'
            Copy-Item -LiteralPath $RoutePlan -Destination $namedRouteCopy
        }
        $bossCompliancePath = Join-Path $run 'fixture-compliance.json'
        Write-BossFixtureCompliance -Plan $bossRoutePlan -Path $bossCompliancePath
        if ($AllowSaveAdvance) {
            $saveAdvanceManifest = Backup-BossSaveFiles -Directory $formal -Destination (Join-Path $run 'save-backup') -RunRoot $run
            $saves = @(Get-ProbeSaveSnapshot -Directory $formal)
            $saveBaselineTaken = $true
        }
    }
    # One frozen product supplies compilation and every deployment; a concurrent later build must never
    # change this run's inputs. 2026-11-01 用户规则：不再计算/比较输入哈希，源复制即冻结。
    Copy-Item -LiteralPath $product -Destination $inputs
    $product = Join-Path $inputs 'EtgMultiplayerMod.dll'
    $refs += "-r:$product"
    foreach ($name in @('run_real_play_probe.ps1','ProbeBossRoutePlan.ps1','analyze_probe_experience.ps1','analyze_fullrun_coverage.ps1','GoalAudit.ps1','goal-audit.json','ProbeRunRules.ps1','ProbeAuthorizedLive.ps1','ProbeRecoveryRestart.ps1','ProbeRecoveryFault.ps1','ProbeHostContinuationFault.ps1','ProbeHostRestart.ps1','ProbeHostRestartWorld.ps1','ProbeWindowLayout.ps1','TestDesktopGuard.cs','ProbeFailureDump.cs','ProbeDesktopCapture.cs','RealPlayCapture.cs',
        'ProbeWindowCapture.cpp','build_probe_window_capture.ps1','RealPlayMusicTrace.cs','RealPlayClock.cs','RealPlayRoomCamera.cs','RealPlayProjectileVisuals.cs','RealPlayProjectileMotion.cs','RealPlayProjectileMotionHybrid.cs','RealPlayProjectileBirthGroup.cs','RealPlayPlayerShotModelTrace.cs','RealPlayProjectileCases.cs','RealPlayProjectileCaseDiagnostics.cs','ProjectileCaseWave.cs','RealPlayTeammateProjectileCase.cs','RealPlayProjectilePacketObservation.cs','RealPlayProjectileInstance.cs','RealPlayProjectileInstanceArena.cs','projectile-cases.json','RealPlayRedShotgunInstance.cs','RealPlayBashelliskPressure.cs','RealPlayOnScreenAb.cs','RealPlayPerfAb.cs','RealPlayBulletKingInstance.cs','RealPlayBulletKingPattern.cs','RealPlayBulletKingCrazySpin.cs','RealPlayChancebulonInstance.cs','RealPlayInstantRoomInstance.cs','RealPlayBoomerangInstance.cs','RealPlayInputGuidedInstance.cs','RealPlayRobotechInstance.cs','RealPlayGrenadeInstance.cs','RealPlayTachyonInstance.cs','RealPlayInstantSingleInstance.cs','RealPlayRaidenBeamInstance.cs','RealPlayBlackHoleInstance.cs','RealPlayTrailZoneInstance.cs','RealPlayPurpleWizardInstance.cs','RealPlayDraGunNegativeSpaceInstance.cs','RealPlayShotgrubManAttackInstance.cs','RealPlayTankTreaderInstance.cs','RealPlayLeadMaidenInstance.cs','RealPlayBlueShotgunInstance.cs','RealPlayGatlingGullBigShotInstance.cs','RealPlayDraGunRocketInstance.cs','MetalGearRatLaserInstance.cs','DemonWallSpewInstance.cs','HelicopterLightningInstance.cs','BossIntroBlobulordInstance.cs','RealPlayBossPresentationBulletKing.cs','ClientPresentationObservationSkeleton.cs','RealPlayBossPresentationOldKing.cs', 'RealPlayGunonPresentationHooks.cs','RealPlayBossPresentationGlitchBeholster.cs','RealPlayBossPresentationGorgun.cs','RealPlayBossPresentationHighpriest.cs','RealPlayBossPresentationWallmonger.cs','RealPlayBossRoomEntry.cs','RealPlayBossPresentationWallmongerRoom.cs','RealPlayBossPresentationMineflayer.cs','RealPlayBossPresentationMineflayerRules.cs','RealPlayBossPresentationMineflayerDrive.cs','RealPlayBossPresentationTreadnaught.cs','RealPlayBossPresentationTreadnaughtChecks.cs','RealPlayBossPresentationAdvancedDragun.cs','RealPlayBossPresentationAmmocondaChecks.cs','RealPlayBossPresentationAmmocondaCase.cs','RealPlayBossPresentationKillpillars.cs','RealPlayBossPresentationGull.cs','RealPlayEnemyVisuals.cs','RealPlayExplosionTrace.cs','RealPlayStatueVfxTrace.cs','RealPlayMineFlayerInstance.cs','RealPlayChainGunnerInstance.cs','CircleBurstChallengeInstance.cs','RealPlayMeduziStoneEyesInstance.cs','ForgeFlamePipeInstance.cs','ProjectileTrapInstance.cs','RealPlaySnakeGuyPartsPoseInstance.cs','RealPlayTarnisherPartsInstance.cs','DynamitePartsPoseInstance.cs','RealPlayBossPresentationBeholsterInstance.cs',
        'CoalPartsPoseInstance.cs',
        'RealPlayMouserPartsDeathInstance.cs',
        'RealPlayReplicaHitInstance.cs',
        'ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs','ProbePlatformIsolation.cs',
        'RealPlayBossPresentationFixture.cs','RealPlayBossPastFixture.cs','RealPlayBossRoutePlan.cs','RealPlayProbe.cs','RealPlayPickupHotfix.cs','RealPlayPickupSweep.cs','RealPlayRecoveryCompletion.cs','RealPlayRecoveryRestart.cs','RealPlayRecoveryFault.cs','RealPlayHostContinuationFault.cs','RealPlayHostRestart.cs','RealPlayHostRestartWorld.cs','RealPlayCombat.cs','BossAssemblyHandshake.cs','RealPlayFloorProgressionInstance.cs','RealPlayBossGullObservation.cs','TeammatePresentationCapture.cs','RealPlayFullRun.cs','RealPlayBossRush.cs','RealPlayFullRunCoop.cs','RealPlayUiNetCapture.cs','RealPlayUiControlScan.cs','RealPlayWaterFixture.cs','RealPlayResponse.cs','RealPlayCombatResponse.cs','RealPlayObstacleTrace.cs','RealPlayDeathTrace.cs','ProbeIsolationEvidence.cs','DungeonGenerationTrace.cs','RealPlayRound2.cs',
        'RealPlaySteamRelay.cs','RealPlayRound2Environment.cs','DungeonAuthorityCodecChecks.cs',
        'RealPlayFrameLedger.cs','RealPlayMethodAllocSweep.cs','RealPlayCoroAllocSweep.cs',
        'RealPlayModInstrumentation.cs',
        'RealPlayFramePhase.cs',
        'RealPlayRecoveryTrace.cs',
        'RealPlayNativeGc.cs',
        'RealPlayTickSpans.cs',
        'RealPlayPassiveClient.cs',
        'RealPlayFrameTimingPair.cs',
        'RealPlaySourceGap.cs',
        'RealPlayHitTrace.cs',
        'RealPlayStallProbe.cs','RealPlayGunVisibilityProbe.cs','RealPlayBirthGroupFault.cs','RealPlayProjectileApproach.cs',
        'RealPlayStutterCapture.cs',
        'BirthGroupFaultSelection.cs',
        'BossPresentationProbeGuard.cs',
        # #368: the data-driven enemy roster phase (inactive unless ETGM_PROBE_ENEMY_ROSTER names a roster file).
        'RealPlayEnemyRoster.cs',
        # #79: the twins presentation entry's two self-contained files (checks + case body).
        'RealPlayBossPresentationTwinsChecks.cs','RealPlayBossPresentationTwinsCase.cs','RealPlayBossPresentationCannonbalrog.cs','RealPlayBossPresentationDragun.cs','RealPlayBossPresentationRatCase.cs','RealPlayBossPresentationRatChecks.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
    }
    if ($ProjectileInstance) {
        $instanceFrozenPath = Join-Path $inputs 'projectile-instance.json'
        Copy-Item -LiteralPath $instancePath -Destination $instanceFrozenPath
        $instanceCase = Get-Content -LiteralPath $instanceFrozenPath -Raw | ConvertFrom-Json
    }
    $legacyGoal = Join-Path $PSScriptRoot '../fixtures/legacy-goal-20261008'
    foreach ($name in @('GOAL.md','GOAL_HISTORY_2026-10-06_before_priority_cleanup.md')) {
        Copy-Item -LiteralPath (Join-Path $legacyGoal $name) -Destination $inputs
    }
    foreach ($relative in @('etg-test-lab/probes/ProbeNetworkFaults.ps1','etg-test-lab/probes/R1FaultEngine.cs','tools/R1UdpFaultProxy.cs')) {
        $name = Split-Path -Leaf $relative
        Copy-Item -LiteralPath (Join-Path $project $relative) -Destination $inputs
    }
    . (Join-Path $inputs 'ProbeNetworkFaults.ps1')
    if ($NetworkProfile -ne 'Direct') {
        if ('R1FaultPlan' -as [type]) { throw 'Fault proxy types already loaded; use a fresh PowerShell 7 process.' }
        Copy-Item -LiteralPath (Join-Path $PrecompiledProbeDirectory 'NetworkProxy\EtgmNetworkProxy.dll') -Destination $inputs
        Add-Type -Path (Join-Path $inputs 'EtgmNetworkProxy.dll')
        $networkPlan = Get-ProbeNetworkFaultPlan -Profile $NetworkProfile
    }
    [ordered]@{ profile=$NetworkProfile; seed=$NetworkSeed; plan=$networkPlan; packetCapture=$false; qpcFrequency=[Diagnostics.Stopwatch]::Frequency;
        transport=$(if ($RelayRoot) {'steam-relay'} else {'loopback-udp'}); launchRequested=[bool]$LaunchGame } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $inputs 'network-plan.json') -Encoding utf8NoBOM
    . (Join-Path $inputs 'GoalAudit.ps1')
    $auditTasks = [regex]::Matches([IO.File]::ReadAllText((Join-Path $inputs 'GOAL.md')),
        '(?m)^- \[([ xX])\] \*\*((?:LOG\d{4}|SAFE|WORLD|VIS|NPC|PERF|NET|END|FINAL)-\d{2})')
    $audit = Get-GoalAudit -Json ([IO.File]::ReadAllText((Join-Path $inputs 'goal-audit.json'))) `
        -TaskIds @($auditTasks | ForEach-Object { $_.Groups[2].Value }) `
        -ClosedTaskIds @($auditTasks | Where-Object { $_.Groups[1].Value -ne ' ' } | ForEach-Object { $_.Groups[2].Value })
    # 2026-11-01 用户规则：不再用产品 SHA 与旧审核记录比对；$audit 仍按原样读取供人工核对。
    if ($PrecompiledProbeDirectory) {
        $dumpTool = Join-Path $run 'ProbeFailureDump.exe'
        $captureTool = Join-Path $run 'ProbeDesktopCapture.exe'
        $isolationPatcher = Join-Path $run 'ProbeEarlyIsolation.dll'
        $fixture = Join-Path $run 'RealPlayProbe.dll'
        Copy-Item -LiteralPath (Join-Path $PrecompiledProbeDirectory 'FailureDump\ProbeFailureDump.exe') -Destination $dumpTool
        Copy-Item -LiteralPath (Join-Path $PrecompiledProbeDirectory 'DesktopCapture\ProbeDesktopCapture.exe') -Destination $captureTool
        Copy-Item -LiteralPath (Join-Path $PrecompiledProbeDirectory 'EarlyIsolation\ProbeEarlyIsolation.dll') -Destination $isolationPatcher
        Copy-Item -LiteralPath (Join-Path $PrecompiledProbeDirectory 'Probe\RealPlayProbe.dll') -Destination $fixture
        Write-Output ('PRECOMPILED_PROBE base-only input=' + $PrecompiledProbeDirectory)
    } else {
    $guardText = [IO.File]::ReadAllText((Join-Path $inputs 'TestDesktopGuard.cs'))
    $guardText = $guardText.Substring(0, $guardText.IndexOf('public sealed partial class FourPlayerScenario'))
    $guard = Join-Path $run 'TestDesktopGuard.cs'
    [IO.File]::WriteAllText($guard, $guardText)
    $dumpTool = Join-Path $run 'ProbeFailureDump.exe'
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 `
        -target:exe "-out:$dumpTool" -r:System.Runtime.Serialization.dll (Join-Path $inputs 'ProbeFailureDump.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Failure diagnostic compile failed.' }
    $captureTool = Join-Path $run 'ProbeDesktopCapture.exe'
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 `
        -target:exe "-out:$captureTool" -r:System.Runtime.Serialization.dll -r:System.Drawing.dll (Join-Path $inputs 'ProbeDesktopCapture.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Desktop capture compile failed.' }
    if ($ScreenshotCapture -eq 'window') {
        & (Join-Path $inputs 'build_probe_window_capture.ps1') -Source (Join-Path $inputs 'ProbeWindowCapture.cpp') -OutputDirectory $run
    }
    $isolationPatcher = Join-Path $run 'ProbeEarlyIsolation.dll'
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -nostdlib+ -codepage:65001 `
        -langversion:5 -target:library "-out:$isolationPatcher" "-r:$managed\mscorlib.dll" "-r:$managed\System.dll" `
        "-r:$managed\System.Core.dll" "-r:$game\BepInEx\core\Mono.Cecil.dll" `
        (Join-Path $inputs 'ProbeSaveIsolationPatcher.cs') (Join-Path $inputs 'ProbePlatformIsolationPatcher.cs') `
        (Join-Path $inputs 'ProbePlatformPolicy.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Early isolation compile failed.' }
    $fixture = Join-Path $run 'RealPlayProbe.dll' 
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -nostdlib+ -codepage:65001 `
        -langversion:5 -target:library "-out:$fixture" (Join-Path $inputs 'RealPlayProbe.cs') `
        (Join-Path $inputs 'RealPlayProjectileMotionHybrid.cs') `
        (Join-Path $inputs 'RealPlayProjectileBirthGroup.cs') `
        (Join-Path $inputs 'RealPlayBirthGroupFault.cs') `
        (Join-Path $inputs 'BirthGroupFaultSelection.cs') `
        (Join-Path $inputs 'RealPlayStallProbe.cs') `
        (Join-Path $inputs 'RealPlayGunVisibilityProbe.cs') `
        (Join-Path $inputs 'RealPlayFrameLedger.cs') `
        (Join-Path $inputs 'RealPlayMethodAllocSweep.cs') `
        (Join-Path $inputs 'RealPlayCoroAllocSweep.cs') `
        (Join-Path $inputs 'RealPlayModInstrumentation.cs') `
        (Join-Path $inputs 'RealPlayFramePhase.cs') `
        (Join-Path $inputs 'RealPlayRecoveryTrace.cs') `
        (Join-Path $inputs 'RealPlayNativeGc.cs') `
        (Join-Path $inputs 'RealPlayTickSpans.cs') `
        (Join-Path $inputs 'RealPlayPassiveClient.cs') `
        (Join-Path $inputs 'RealPlayFrameTimingPair.cs') `
        (Join-Path $inputs 'RealPlaySourceGap.cs') `
        (Join-Path $inputs 'RealPlayHitTrace.cs') `
        (Join-Path $inputs 'RealPlayProjectileApproach.cs') `
        (Join-Path $inputs 'RealPlayPlayerShotModelTrace.cs') `
        (Join-Path $inputs 'ProbeIsolationEvidence.cs') (Join-Path $inputs 'DungeonGenerationTrace.cs') `
        (Join-Path $inputs 'ProbePlatformIsolation.cs') (Join-Path $inputs 'ProbePlatformPolicy.cs') `
        (Join-Path $inputs 'RealPlayRound2.cs') `
        (Join-Path $inputs 'RealPlayCombat.cs') `
        (Join-Path $inputs 'BossAssemblyHandshake.cs') `
        (Join-Path $inputs 'TeammatePresentationCapture.cs') `
        (Join-Path $inputs 'RealPlayFloorProgressionInstance.cs') `
        (Join-Path $inputs 'RealPlayEnemyRoster.cs') `
        (Join-Path $inputs 'RealPlayBossGullObservation.cs') `
        (Join-Path $inputs 'RealPlayPickupHotfix.cs') `
        (Join-Path $inputs 'RealPlayPickupSweep.cs') `
        (Join-Path $inputs 'RealPlayRecoveryCompletion.cs') `
        (Join-Path $inputs 'RealPlayRecoveryRestart.cs') `
        (Join-Path $inputs 'RealPlayRecoveryFault.cs') `
        (Join-Path $inputs 'RealPlayHostContinuationFault.cs') `
        (Join-Path $inputs 'RealPlayHostRestart.cs') `
        (Join-Path $inputs 'RealPlayHostRestartWorld.cs') `
        (Join-Path $inputs 'RealPlayFullRun.cs') `
        (Join-Path $inputs 'RealPlayBossRush.cs') `
        (Join-Path $inputs 'RealPlayFullRunCoop.cs') `
        (Join-Path $inputs 'RealPlayUiNetCapture.cs') `
        (Join-Path $inputs 'RealPlayUiControlScan.cs') `
        (Join-Path $inputs 'RealPlayWaterFixture.cs') `
        (Join-Path $inputs 'RealPlayObstacleTrace.cs') `
        (Join-Path $inputs 'RealPlayDeathTrace.cs') `
        (Join-Path $inputs 'RealPlayResponse.cs') `
        (Join-Path $inputs 'RealPlayCombatResponse.cs') `
        (Join-Path $inputs 'RealPlayCapture.cs') `
        (Join-Path $inputs 'RealPlayProjectileVisuals.cs') `
        (Join-Path $inputs 'RealPlayProjectileMotion.cs') `
        (Join-Path $inputs 'RealPlayProjectileCases.cs') `
        (Join-Path $inputs 'RealPlayProjectileCaseDiagnostics.cs') `
        (Join-Path $inputs 'ProjectileCaseWave.cs') `
        (Join-Path $inputs 'RealPlayTeammateProjectileCase.cs') `
        (Join-Path $inputs 'RealPlayProjectilePacketObservation.cs') `
        (Join-Path $inputs 'RealPlayProjectileInstance.cs') `
        (Join-Path $inputs 'RealPlayProjectileInstanceArena.cs') `
        (Join-Path $inputs 'RealPlayReplicaHitInstance.cs') `
        (Join-Path $inputs 'RealPlayRedShotgunInstance.cs') `
        (Join-Path $inputs 'RealPlayBashelliskPressure.cs') `
        (Join-Path $inputs 'RealPlayOnScreenAb.cs') `
        (Join-Path $inputs 'RealPlayPerfAb.cs') `
        (Join-Path $inputs 'RealPlayBulletKingInstance.cs') `
        (Join-Path $inputs 'RealPlayBulletKingPattern.cs') `
        (Join-Path $inputs 'RealPlayStutterCapture.cs') `
        (Join-Path $inputs 'RealPlayBulletKingCrazySpin.cs') `
        (Join-Path $inputs 'RealPlayChancebulonInstance.cs') `
        (Join-Path $inputs 'RealPlayBoomerangInstance.cs') `
        (Join-Path $inputs 'RealPlayInputGuidedInstance.cs') `
        (Join-Path $inputs 'RealPlayRobotechInstance.cs') `
        (Join-Path $inputs 'RealPlayGrenadeInstance.cs') `
        (Join-Path $inputs 'RealPlayInstantRoomInstance.cs') `
        (Join-Path $inputs 'RealPlayTachyonInstance.cs') `
        (Join-Path $inputs 'RealPlayInstantSingleInstance.cs') `
        (Join-Path $inputs 'RealPlayRaidenBeamInstance.cs') `
        (Join-Path $inputs 'RealPlayBlackHoleInstance.cs') `
        (Join-Path $inputs 'RealPlayTrailZoneInstance.cs') `
        (Join-Path $inputs 'RealPlayPurpleWizardInstance.cs') `
        (Join-Path $inputs 'RealPlayDraGunNegativeSpaceInstance.cs') `
        (Join-Path $inputs 'RealPlayShotgrubManAttackInstance.cs') `
        (Join-Path $inputs 'RealPlayLeadMaidenInstance.cs') `
        (Join-Path $inputs 'RealPlayTankTreaderInstance.cs') `
        (Join-Path $inputs 'RealPlayBlueShotgunInstance.cs') `
        (Join-Path $inputs 'RealPlayGatlingGullBigShotInstance.cs') `
        (Join-Path $inputs 'RealPlayMineFlayerInstance.cs') `
        (Join-Path $inputs 'RealPlayChainGunnerInstance.cs') `
        (Join-Path $inputs 'CircleBurstChallengeInstance.cs') `
        (Join-Path $inputs 'RealPlayMeduziStoneEyesInstance.cs') `
        (Join-Path $inputs 'RealPlayDraGunRocketInstance.cs') `
        (Join-Path $inputs 'MetalGearRatLaserInstance.cs') `
        (Join-Path $inputs 'DemonWallSpewInstance.cs') `
        (Join-Path $inputs 'ProjectileTrapInstance.cs') `
        (Join-Path $inputs 'HelicopterLightningInstance.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationTwinsChecks.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationTwinsCase.cs') `
        (Join-Path $inputs 'BossIntroBlobulordInstance.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationBulletKing.cs') `
        (Join-Path $inputs 'ClientPresentationObservationSkeleton.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationOldKing.cs') `
        (Join-Path $inputs 'RealPlayGunonPresentationHooks.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationCannonbalrog.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationDragun.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationGlitchBeholster.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationGorgun.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationHighpriest.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationWallmonger.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationFixture.cs') `
        (Join-Path $inputs 'RealPlayBossPastFixture.cs') `
        (Join-Path $inputs 'RealPlayBossRoutePlan.cs') `
        $(if ($BossPresentationFixtureSource) { (Join-Path $inputs 'RealPlayNamedBossFixture.cs') }) `
        (Join-Path $inputs 'RealPlayBossRoomEntry.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationWallmongerRoom.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationMineflayer.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationMineflayerRules.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationMineflayerDrive.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationTreadnaught.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationTreadnaughtChecks.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationAdvancedDragun.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationAmmocondaChecks.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationAmmocondaCase.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationKillpillars.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationRatCase.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationRatChecks.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationBeholsterInstance.cs') `
        (Join-Path $inputs 'RealPlayBossPresentationGull.cs') `
        (Join-Path $inputs 'BossPresentationProbeGuard.cs') `
        (Join-Path $inputs 'ForgeFlamePipeInstance.cs') `
        (Join-Path $inputs 'RealPlaySnakeGuyPartsPoseInstance.cs') `
        (Join-Path $inputs 'RealPlayTarnisherPartsInstance.cs') `
        (Join-Path $inputs 'DynamitePartsPoseInstance.cs') `
        (Join-Path $inputs 'CoalPartsPoseInstance.cs') `
        (Join-Path $inputs 'RealPlayMouserPartsDeathInstance.cs') `
        (Join-Path $inputs 'RealPlayEnemyVisuals.cs') `
        (Join-Path $inputs 'RealPlayExplosionTrace.cs') `
        (Join-Path $inputs 'RealPlayStatueVfxTrace.cs') `
        (Join-Path $inputs 'RealPlayClock.cs') `
        (Join-Path $inputs 'RealPlayMusicTrace.cs') `
        (Join-Path $inputs 'RealPlayRoomCamera.cs') `
        (Join-Path $inputs 'RealPlaySteamRelay.cs') `
        (Join-Path $inputs 'RealPlayRound2Environment.cs') `
        (Join-Path $inputs 'DungeonAuthorityCodecChecks.cs') $guard @refs $extraCompileSources
    if ($LASTEXITCODE -ne 0) { throw 'Probe compile failed.' }
    }
    $runtimeNames = @($roles)
    if ($RecoveryRestart) { $runtimeNames += 'B-restarted' }
    if ($HostRestart) { $runtimeNames += 'A-restarted' }
    foreach ($runtimeName in $runtimeNames) {
        $role = if ($runtimeName -ceq 'B-restarted') { 'B' } elseif ($runtimeName -ceq 'A-restarted') { 'A' } else { $runtimeName }
        $runtime = Join-Path $run $runtimeName
        $bep = Join-Path $runtime 'BepInEx'
        $null = New-Item -ItemType Directory -Path "$bep\plugins","$bep\patchers","$bep\config","$runtime\save"
        Copy-Item -LiteralPath "$game\BepInEx\core" -Destination "$bep\core" -Recurse
        Copy-Item -LiteralPath $product,$fixture -Destination "$bep\plugins"
        if ($NativeBridgeDirectory) {
            $bridgeTarget = New-Item -ItemType Directory -Path "$bep\plugins\etgm_native"
            foreach ($file in 'etgm_steamnet_bridge.dll','etgm_steamnet_bridge.dll.build.txt') {
                Copy-Item -LiteralPath (Join-Path $NativeBridgeDirectory $file) -Destination $bridgeTarget.FullName
            }
        }
        Copy-Item -LiteralPath $isolationPatcher -Destination "$bep\patchers"
        $bounded = ($GenerationScheduler -eq 'bounded').ToString().ToLowerInvariant()
        $arrival = ($RemotePoseClock -eq 'arrival').ToString().ToLowerInvariant()
        [IO.File]::WriteAllText("$bep\config\com.local.etg.multiplayer.cfg",
            "[Network]`r`nBoundedGenerationBroadcast = $bounded`r`nRemotePlayerArrivalExtrapolation = $arrival`r`n")
        $participantSaveDirectory = if ($role -eq 'A') { $HostSaveDirectory } else { $ClientSaveDirectory }
        foreach ($s in $saveInputs) {
            # Reverse progression ownership without changing display/options settings.
            $useProgression = -not $participantSaveDirectory -and $(if ($FreshHost) { $role -ne 'A' } else { $role -eq 'A' })
            if ($useProgression -or [IO.Path]::GetExtension($s.Path) -eq '.options') {
                Copy-Item -LiteralPath $s.Path -Destination "$runtime\save"
            }
        }
        if ($participantSaveDirectory) {
            $saveSnapshot = Join-Path $run "save-inputs\$runtimeName"
            $null = New-Item -ItemType Directory -Path $saveSnapshot
            foreach ($source in Get-ChildItem -LiteralPath $participantSaveDirectory -Filter 'Slot*.save' -File) {
                $snapshot = Join-Path $saveSnapshot $source.Name
                $destination = Join-Path "$runtime\save" $source.Name
                Copy-Item -LiteralPath $source.FullName -Destination $snapshot
                Copy-Item -LiteralPath $snapshot -Destination $destination -Force
                $explicitSaveInputs += [ordered]@{role=$role; source=$source.FullName;
                    snapshot=$snapshot; destination=$destination; sha256=$null}
            }
        }
        [IO.File]::WriteAllText("$runtime\generation-probe-owned.txt", $run)
    }
    $explicitSaveInputs | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath (Join-Path $run 'explicit-save-inputs.json') -Encoding utf8
    Write-Output "RUN $run"
    $windowGrid | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'window-layout-preflight.json') -Encoding UTF8
    Assert-ProbeLaunchMode -LaunchRequested ([bool]$LaunchGame) -UserAuthorizedLive ([bool]$UserAuthorizedLive) -SaveProtectionWaived ([bool]$SaveProtectionWaived)
    if ($UserAuthorizedLive) {
        [ordered]@{mode='USER_AUTHORIZED_LIVE'; nativeIsolationVerified=$false;
            backup=$(if ($SaveProtectionWaived) {$null} else {$backup});
            authorization='Explicit live-test invocation'; recordedAt=(Get-Date).ToString('o');
            saveProtectionWaived=[bool]$SaveProtectionWaived;
            formalTreeAuditRetained=(-not $SaveProtectionWaived); windowGrid=$windowGrid} |
            ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'live-authorization.json') -Encoding UTF8
    }
    if (-not $LaunchGame) { Write-Output 'COMPILE-ONLY NOT-LAUNCHED'; return }
    $probePorts = if ($PassiveClient) { @(18178) } else { @(18177..(18176 + $RoleCount)) }
    if ($RecoveryRestart) { $probePorts += 18181 }
    foreach ($port in $probePorts) {
        $socket = New-Object Net.Sockets.UdpClient
        try { $socket.Client.Bind((New-Object Net.IPEndPoint([Net.IPAddress]::Any,$port))) }
        finally { $socket.Dispose() }
    }
    if ($networkPlan) {
        foreach ($role in $roles | Where-Object { $_ -ne 'A' }) {
            $clientPort = 18177 + [Array]::IndexOf($roles, $role)
            $link = [R1UdpFaultProxy]::new($role, 0, 0, 18177, $clientPort, $networkPlan,
                $NetworkSeed, (Join-Path $run 'network'), $false)
            $networkLinks[$role] = $link
            $networkPorts[$role] = [ordered]@{ front=$link.ListenPort; back=$link.HostFacingPort;
                host=18177; client=$clientPort }
            $link.Arm($(if ($FrameTimingPair) { 'FrameTimingPair' } else { 'FullRun' }), $true)
        }
        $networkPorts | ConvertTo-Json -Depth 4 |
            Set-Content -LiteralPath (Join-Path $run 'network-ports.json') -Encoding utf8NoBOM
    }
    foreach ($role in $roles) {
        if ((Get-Process EtG -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin @($owners | ForEach-Object { $_.Process.Id }) })) {
            throw 'Unowned game appeared; launch cancelled.'
        }
        $runtime = Join-Path $run $role
        $bep = Join-Path $runtime 'BepInEx'
        $slot = [Array]::IndexOf($roles, $role)
        $cell = Get-ProbeWindowCell -Index $slot -Grid $windowGrid
        $participantSlot = if ($PassiveClient) { 1 } else { $slot }
        $port = 18177 + $participantSlot
        $argsList = @('--doorstop-enable','true','--doorstop-target',"`"$bep\core\BepInEx.Preloader.dll`"",
             '-windowed','-screen-width',$cell.clientWidth.ToString(),'-screen-height',$cell.clientHeight.ToString(),'-screen-fullscreen','0',
            '-etgm-window',("{0}x{1}" -f $cell.clientWidth,$cell.clientHeight),
            '-etgm-pos',("{0},{1}" -f $cell.x,$cell.y),
            '-etgm-listen',"$port",'-etgm-tag',$role,'-etgm-real-root',"`"$run`"",
            '-etgm-real-roles',($roles -join ','),
            '-etgm-real-floors',$FloorCount.ToString(),
            '-etgm-real-seed',$Seed.ToString(),
            '-etgm-client-id',('00000000-0000-0000-0000-{0:d12}' -f ($participantSlot + 1)),
            '-logFile',"`"$runtime\player.log`"")
        $argsList += @('-etgm-graphics-threading',$GraphicsThreading)
        $argsList += @('-etgm-graphics-backend',$GraphicsBackend)
        $argsList += @('-etgm-camera-view',$CameraView)
        $argsList += @('-etgm-clock-source',$ClockSource)
        $argsList += $captureLaunchPlan.arguments
        if ($TeammateCapture -eq 'off') { $argsList += @('-etgm-teammate-capture','off') }
        if ($ProjectileMotionTrace) { $argsList += @('-etgm-projectile-motion','true') }
        if ($ProjectileAllocationTrace) { $argsList += @('-etgm-projectile-allocation','true') }
        if ($ProjectileCase) {
            $argsList += @('-etgm-projectile-case',$ProjectileCase,'-etgm-projectile-issue',$case[0].issue.ToString(),
                '-etgm-projectile-count',$ProjectileCount.ToString(),'-etgm-projectile-seconds',$ProjectileSeconds.ToString(),
                '-etgm-projectile-fps',$ProjectileFrameRate.ToString(),
                '-etgm-projectile-wave-mode',$ProjectileWaveMode,'-etgm-godmode','false')
            if ($FrameTiming) { $argsList += @('-etgm-frame-times','true') }
            # g166/g167 fixed integration interface: the packet observer's own bound is carried
            # on the argv so the product and the observer agree on one capacity.  It is passed
            # only under the existing allocation switch -- detailed packet observation is an
            # Allocation-mode capability, and Performance must not enable it by the back door.
            if ($ProjectileAllocationTrace) {
                $argsList += @('-etgm-packet-observation-capacity',$PacketObservationCapacity.ToString())
            }
            # g190/g193: the deterministic fixture arena is requested only through the switch, and the
            # gate above admits that switch for the two arena case entries alone. The default case
            # launch therefore carries exactly the arguments it carried before.
            if ($ProjectileCaseArena) { $argsList += @('-etgm-projectile-arena','true') }
        }
        if ($ProjectileInstance) {
            if ($ProjectileInstanceArena) { $argsList += @('-etgm-projectile-arena','true') }
            # g197 (#33): the admitted bashellisk pressure schedule is the only entry that consumes a
            # wave count and an observation mode. Both arguments are passed only for the
            # script-overlap mode of that one instance, so every other instance launch carries
            # exactly the arguments it carried before and cannot silently acquire a different load.
            if ($ProjectileInstance -ceq 'bashellisk-side-wave' -and $ProjectileWaveMode -ne 'legacy') {
                $argsList += @('-etgm-projectile-wave-count',$ProjectileWaveCount.ToString(),
                    '-etgm-projectile-observation',$ProjectileObservation.ToLowerInvariant())
            }
            if ($ProjectileInstance -cin @('bulletking-homing-ring-projectile','bulletking-homing-ring-pattern','bulletking-crazy-spin-pattern','chancebulon-mouth','chancebulon-ring','red-shotgun-spread','boomerang-return','input-guided-owner-aim','robotech-lock-countercurve','grenade-height-bounce','instant-room-damage','tachyon-endpoint-reverse','instant-single-target','replica-hit-regression','raiden-multitarget-beam','black-hole-base-field','trail-zone-delayed-hit','purple-wizard-knight','purple-wizard-mage-emitter','purple-wizard-bard-bounce','purple-wizard-rogue-teleport','dragun-negative-wiggle','dragun-negative-space-pattern','bossintro-blobulord','dragun-rocket1-burst','dragun-rocket1-shrapnel','shotgrub-grub-wiggle','leadmaiden-wall-reaim','tanktreader-area-denial-emitter','blue-shotgun-staggered-waves','gatlinggull-bigshot-death-ring','mineflayer-seeking-mine-convert','chaingunner-chain-spin','chaingunner-chain-spin-live','metalgearrat-laser-hold','demonwall-spew-wall','circleburst-challenge-links','meduzi-stone-eyes-wave','forge-flame-pipe-contact','helicopter-lightning-chain','projectiletrap-aimed-volley','snake-guy-parts-pose','dynamite-parts-pose','coal-parts-pose','mouser-parts-death','boss-presentation-bulletking','boss-presentation-gorgun-normal','boss-presentation-beholster-normal','bossintro-gull','boss-presentation-cannonbalrog','boss-presentation-killpillars','boss-presentation-ammoconda','boss-presentation-treadnaught','boss-presentation-dragun','boss-presentation-mineflayer','boss-presentation-advanced-dragun','boss-presentation-rat','boss-presentation-wallmonger','boss-presentation-highpriest')) {
                $argsList += @('-etgm-projectile-count',$ProjectileCount.ToString(),
                    '-etgm-projectile-observation',$ProjectileObservation.ToLowerInvariant())
            }
            if ($ProjectileInstance -ceq 'bulletking-homing-ring-pattern') {
                $argsList += @('-etgm-projectile-pattern-scenario',$ProjectilePatternScenario.ToLowerInvariant())
            }
            # stutter-a1: default-off; the plan is empty unless the caller asked for aim/distance.
            if ($projectileAimOptions.Count -gt 0) { $argsList += $projectileAimOptions }
            $argsList += @('-etgm-projectile-instance',$ProjectileInstance,'-etgm-projectile-issue',$instanceCase.issue_id.ToString(),
                '-etgm-projectile-seconds',$ProjectileSeconds.ToString(),
                '-etgm-projectile-wave-mode',$ProjectileWaveMode,
                '-etgm-projectile-fps',$ProjectileFrameRate.ToString(),'-etgm-godmode','false')
            if ($ProjectileInstance -ceq 'boss-presentation-old-king') {
                # #78: one window carries the case selection and the repeat count; every other instance
                # launch keeps exactly the argv it carried before.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','old-king')
            }
            if ($ProjectileInstance -ceq 'bossintro-glitchbeholster') {
                # #83: 同一通用开关承载 case 选择与重复次数；boss 名字绑定本入口。
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','glitch-beholsters')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-twins') {
                # #79: the twins presentation entry reuses the same one-window case selection and repeat
                # count; every other instance launch keeps exactly the argv it carried before.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','twins')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-treadnaught') {
                # #88: the Treadnaught presentation entry reuses the same one-window case selection and
                # repeat count; every other instance launch keeps exactly the argv it carried before.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','treadnaught')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-killpillars') {
                # #90: the four living counts are selected independently through the shared case argument;
                # this entry has no wrapper, so this block is the only argv it adds to the launch.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-boss','kill-pillars')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-rat') {
                # #94: 对白/钻地/机甲房衔接三项独立检查共用 case 选择开关；本入口不消费重复次数，
                # 两窗计划靠再次启动 runner 重跑。其余入口的 argv 不变。
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-boss','resourceful-rat')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-wallmonger') {
                # #91: 单 case（wallmonger-normal）由驱动内部固定；本入口不消费 repeats（重复靠 wrapper
                # 的 -Repeats 逐周期重跑 runner）。case 开关与 boss 名绑到本入口，其余入口 argv 不变。
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-boss','wallmonger')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-cannonbalrog') {
                # #86: the Cannonbalrog presentation entry reuses the same one-window case selection
                # and repeat count; every other instance launch keeps exactly the argv it carried before.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','cannonbalrog')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-ammoconda') {
                # #85: the Ammoconda entry runs n1/n2/n3/n4/n5 inside one window; the case selector and the
                # repeat count ride the same two switches every other presentation entry already uses.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','ammoconda')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-advanced-dragun') {
                # #93: the Advanced Dragun entry runs baby/gold/death inside one window; the case
                # selector and repeat count ride the same two switches every other entry uses.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','advanced-dragun')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-dragun') {
                # #92: the High Dragun presentation entry reuses the same one-window case selection
                # and repeat count; every other instance launch keeps exactly the argv it carried before.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','dragun')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-mineflayer') {
                # #87: the Mine Flayer entry drives its own S1a/S1b/S2/S3 stages inside one window and
                # discovers its boss from EnemyDatabase at runtime, so it does not consume the case selector;
                # the block keeps the same argv shape every presentation entry carries, and every other
                # instance launch keeps exactly the argv it carried before.
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-repeats',$BossPresentationRepeats.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-boss-presentation-boss','mine-flayer')
            }
            if ($ProjectileInstance -ceq 'boss-presentation-highpriest') {
                # #89: 单 case（high-priest-normal）由驱动内部固定；本入口不消费 repeats（重复靠 wrapper
                # 的 -Repeats 逐周期重跑 runner）。case 开关与 boss 名绑到本入口，其余入口 argv 不变。
                $argsList += @('-etgm-boss-presentation-cases',$BossPresentationCases,
                    '-etgm-boss-presentation-boss','high-priest')
            }
            if ($ProjectileInstance -ceq 'chaingunner-chain-spin-live') {
                # Only the live entry carries these four switches; every old instance launch keeps
                # exactly the argv it had before this round.
                $argsList += @('-etgm-projectile-actors',$ProjectileActors.ToString(),
                    '-etgm-projectile-per-actor-attacks',$ProjectilePerActorAttacks.ToString(),
                    '-etgm-projectile-stagger-seconds',$ProjectileStaggerSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '-etgm-projectile-client-move','true')
            }
        }
        $argsList += @('-etgm-screenshot-capture',$ScreenshotCapture)
        if ($PerfCounters) { $argsList += '-etgm-perf' }
        if ($GraphicsThreading -eq 'single') { $argsList += '-force-gfx-st' }
        if ($GraphicsBackend -eq 'glcore') { $argsList += '-force-glcore' }
        if ($PassiveClient) { $argsList += @('-etgm-passive-client','true','-etgm-passive-seconds',$PassiveSeconds.ToString()) }
        elseif ($IsolationOnly) { $argsList += @('-etgm-isolation-only','true') }
        elseif ($role -eq 'A') { $argsList += '-etgm-autohost' }
        else { $argsList += @('-etgm-connect', $(if ($RelayRoot) { '127.0.0.1:19178' }
            elseif ($networkLinks.Contains($role)) { '127.0.0.1:' + $networkPorts[$role].front }
            else { '127.0.0.1:18177' })) }
        if ($FrameTimingPair) { $argsList += @('-etgm-frame-timing-pair','true','-etgm-pair-scenario',$PairScenario,'-etgm-pair-frames',$PairFrames.ToString(),'-etgm-pair-fps',$PairFrameRate.ToString()) }
        if ($FrameTimingPair -and $PSBoundParameters.ContainsKey('PairFloor')) { $argsList += @('-etgm-pair-floor',$PairFloor.ToString()) }
        if ($RelayRoot) { $argsList += @('-etgm-real-relay-root',"`"$RelayRoot`"") }
        if ($Combat) { $argsList += @('-etgm-real-combat','true','-etgm-godmode','false') }
        if ($CombatObservationSeconds) { $argsList += @('-etgm-combat-observation-seconds',$CombatObservationSeconds.ToString([Globalization.CultureInfo]::InvariantCulture)) }
        if ($FullRun) { $argsList += @('-etgm-real-full-run','true','-etgm-real-route',$FullRunRoute,'-etgm-godmode','false') }
        if ($PSBoundParameters.ContainsKey('FullRunFrameRate')) { $argsList += @('-etgm-fullrun-fps',$FullRunFrameRate.ToString()) }
        if ($PSBoundParameters.ContainsKey('FullRunHeapFrames')) { $argsList += @('-etgm-fullrun-heap-frames',$FullRunHeapFrames.ToString()) }
        if ($UiCapture) { $argsList += @('-etgm-real-ui-capture','true') }
        if ($UiCapture -and $UiSettlement -eq 'Victory') { $argsList += @('-etgm-real-ui-settlement','victory') }
        if ($FloorProgression) {
            $argsList += @('-etgm-floor-progression','true','-etgm-progression-floors',$ProgressionFloors.ToString(),
                '-etgm-progression-seconds',$ProgressionSeconds.ToString(),'-etgm-godmode','false')
            if ($FoyerDwell -gt 0) { $argsList += @('-etgm-foyer-dwell',$FoyerDwell.ToString()) }
        }
        if ($BossPresentationFixtureSource) {
            $argsList += @('-etgm-boss-presentation-fixture','true','-etgm-boss-room-entry-issue',$BossPresentationFixtureIssue.ToString(),
                '-etgm-boss-seed',$Seed.ToString(),
                '-etgm-boss-seed-baseline',$(if ($bossRoutePlan) { [string]$bossRoutePlan.SeedBaseline } else { '-' }),
                '-etgm-boss-room-entry-boss-guid',$BossPresentationFixtureBossGuid,
                '-etgm-boss-room-entry-room-name',$BossPresentationFixtureRoomName,
                '-etgm-boss-room-entry-room-allowed',$BossPresentationFixtureRoomAllowed,
                '-etgm-boss-room-entry-room-pattern',$BossPresentationFixtureRoomPattern,
                '-etgm-boss-presentation-seconds',$BossPresentationFixtureObservationSeconds.ToString())
            if ($BossPresentationFixturePostKillHoldSeconds -ne 4) {
                $argsList += @('-etgm-boss-post-kill-hold-seconds',$BossPresentationFixturePostKillHoldSeconds.ToString())
            }
            if ($BossFixtureGunId -gt 0) {
                $argsList += @('-etgm-boss-fixture-gun-id',$BossFixtureGunId.ToString())
            }
            if (-not [string]::IsNullOrWhiteSpace($BossFixtureGunName)) {
                $argsList += @('-etgm-boss-fixture-gun-name',$BossFixtureGunName)
            }
            if ($BossPresentationFixturePinBossRoom) { $argsList += @('-etgm-boss-pin-room','true') }
            if ($bossRoutePlan) {
                $argsList += @('-etgm-boss-fixture-json', ('"' + $namedFixtureCopy + '"'),
                    '-etgm-fixture-compliance', ('"' + $bossCompliancePath + '"'))
                if ($namedRouteCopy) {
                    $argsList += @('-etgm-route-plan', ('"' + $namedRouteCopy + '"'))
                }
                if ($null -ne $bossRoutePlan.Route -and $bossRoutePlan.Route.multiActor -eq $true) {
                    $argsList += @('-etgm-route-multi-actor','true',
                        '-etgm-route-boss-guids', (@($bossRoutePlan.Route.bossGuids) -join ','))
                }
            }
        }
        if ($BossRoomEntry) {
            # Pilot (#91) whitelist exception (FI-020): for the Wallmonger pilot ONLY, the
            # floor-progression instance is the floor-advance driver (the pilot never calls
            # GameManager.LoadLevel) while -etgm-boss-room-entry owns pinning/gathering/combat.
            # DemonWall only appears on floor 4 (CATACOMBGEON), so that pilot needs the progression
            # driver to walk the floors.
            #
            # This must stay scoped to that one instance: the other boss-room entries reject the
            # combination themselves and say so — #93's run.ps1 fails with
            # `BOSS-FIXTURE INVALID(fixture:transport-not-native:floor-progression-or-start-floor)`
            # (measured, window `_93native2`). Passing the flag unconditionally made every
            # -BossRoomEntry run look like #91.
            $pilotNeedsProgression = $BossRoomEntry -eq 'boss-presentation-wallmonger-room'
            if ($pilotNeedsProgression -and -not $FloorProgression) {
                $argsList += @('-etgm-floor-progression','true','-etgm-progression-floors',$ProgressionFloors.ToString(),
                    '-etgm-progression-seconds',$ProgressionSeconds.ToString())
            }
            $argsList += @('-etgm-boss-room-entry',$BossRoomEntry,'-etgm-progression-start-floor',$ProgressionStartFloor.ToString(),
                '-etgm-boss-room-entry-target-floor',$BossRoomTargetFloor.ToString(),
                '-etgm-boss-room-entry-boss-hint',$BossRoomBossHint,
                '-etgm-boss-room-entry-budget',$BossRoomBudget.ToString(),
                '-etgm-boss-room-entry-mode',$BossRoomMode,
                '-etgm-godmode','false')
        }
        if ($BossRushSkipPayment) { $argsList += @('-etgm-bossrush-skip-payment','true') }
        if ($PickupHotfix) { $argsList += @('-etgm-pickup-hotfix','true') }
        if ($PickupSweep) { $argsList += @('-etgm-pickup-sweep','true') }
        $argsList += @(Get-MetaSweepLaunchArguments -PickupSweep ([bool]$PickupSweep) -PickupSweepKind $PickupSweepKind)
        if ($RecoveryCompletion) { $argsList += @('-etgm-recovery-completion','true') }
        if ($RecoveryFault -ne 'None') {
            $argsList += @('-etgm-recovery-fault',$RecoveryFault,'-etgm-recovery-dir',('"' + (Join-Path $run "recovery\$role") + '"'))
        }
        if ($HostContinuationFault) {
            $argsList += @('-etgm-host-continuation-fault','true','-etgm-recovery-dir',('"' + (Join-Path $run "recovery\$role") + '"'))
        }
        if ($HostRestart) {
            $argsList += @('-etgm-host-restart','true','-etgm-recovery-dir',('"' + (Join-Path $run "recovery\$role") + '"'))
        }
        if ($HostRestartWorldMutation) { $argsList += @('-etgm-host-restart-world-mutation','true') }
        if ($RecoveryRestart) {
            $argsList += @('-etgm-recovery-restart','true','-etgm-recovery-dir',('"' + (Join-Path $run "recovery\$role") + '"'))
        }
        if ($Response) { $argsList += @('-etgm-real-response','true') }
        if ($CombatResponse) { $argsList += @('-etgm-combat-response','true') }
        if ($Round2) { $argsList += @('-etgm-real-round2','true') }
        if ($Tables) { $argsList += @('-etgm-real-tables','true') }
        if ($PreplacedTables) { $argsList += @('-etgm-real-tables','true','-etgm-real-preplaced','true') }
        if ($DifferentCharacters) {
            $argsList += @('-etgm-real-character',@('PlayerGuide','PlayerConvict','PlayerRogue','PlayerMarine')[$slot])
        }
        if ($GenerationTrace) { $argsList += @('-etgm-gen-trace','true') }
        # #312: the candidate switch is process-scoped. It is set only around the client launch and
        # removed again before the host launch and before this script's own environment is handed on.
        # Without the new switch the runner keeps its previous behaviour: an inherited environment
        # variable still reaches both children (the older attribution launches depend on that).
        $savedReplicaNoProjectile = $env:ETGM_REPLICA_NO_PROJECTILE
        if ($ReplicaNoProjectileClient) {
            if ($role -ceq 'B') { $env:ETGM_REPLICA_NO_PROJECTILE = '1' }
            else { Remove-Item Env:ETGM_REPLICA_NO_PROJECTILE -ErrorAction SilentlyContinue }
        }
        $childReplicaNoProjectile = $env:ETGM_REPLICA_NO_PROJECTILE
        try {
            $process = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $argsList -WindowStyle Hidden -PassThru
        }
        finally {
            if ($ReplicaNoProjectileClient) {
                if ($null -eq $savedReplicaNoProjectile) { Remove-Item Env:ETGM_REPLICA_NO_PROJECTILE -ErrorAction SilentlyContinue }
                else { $env:ETGM_REPLICA_NO_PROJECTILE = $savedReplicaNoProjectile }
            }
        }
        $owner = [pscustomobject]@{ Role=$role; Process=$process; Start=$null; Pid=0; Runtime=$runtime; HangAt=$null;
            Capture=$null; CaptureStart=$null; CapturePath=$captureTool; Arguments=$argsList; Interrupted=$false;
            SelectedPath=(Join-Path $run $(if ($PassiveClient) { "$role-passive-ready.ok" } else { "$role-selected.ok" })) }
        $owners += $owner
        # Register the returned process before any metadata getter can fail.
        $owner.Pid = $process.Id
        $owner.Start = $process.StartTime
        if ($owner.Start -isnot [datetime] -or $owner.Start -eq [datetime]::MinValue) { throw "GAME_LAUNCH_IDENTITY_MISSING $role" }
        [ordered]@{pid=$owner.Pid; start=$owner.Start.ToString('o'); executable=$exe; arguments=$argsList;
            productHash=$null; fixtureHash=$fixtureHash;
            replicaNoProjectile=$(if ($null -eq $childReplicaNoProjectile) { '' } else { $childReplicaNoProjectile })} |
            ConvertTo-Json | Set-Content -LiteralPath "$runtime\launch.json" -Encoding UTF8
        if ($ScreenshotCapture -ne 'unity') {
            $owner.Capture = Start-Process -FilePath $captureTool -ArgumentList "`"$runtime`" --watch" -WindowStyle Hidden `
                -RedirectStandardOutput (Join-Path $runtime 'capture.stdout.txt') `
                -RedirectStandardError (Join-Path $runtime 'capture.stderr.txt') -PassThru
            $owner.CaptureStart = $owner.Capture.StartTime
            if ($owner.CaptureStart -isnot [datetime] -or $owner.CaptureStart -eq [datetime]::MinValue) { throw "CAPTURE_LAUNCH_IDENTITY_MISSING $role" }
            [ordered]@{pid=$owner.Capture.Id; start=$owner.CaptureStart.ToString('o'); executable=$owner.CapturePath;
                runtime=$runtime; gamePid=$process.Id} |
                ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runtime 'capture-launch.json') -Encoding UTF8
        }
        Write-Output "OWNED $role PID=$($process.Id)"
        $selected = $owner.SelectedPath
        $startupDeadline = (Get-Date).AddSeconds(60)
        while (-not (Test-Path -LiteralPath $selected)) {
            Assert-ProbeHealth
            if ((Get-Date) -ge $startupDeadline) {
                if ($PassiveClient) { throw "PASSIVE_CLIENT_READY_TIMEOUT $role" }
                throw "STARTUP_SELECTION_TIMEOUT $role"
            }
            Start-Sleep -Milliseconds 250
        }
    }
    if ($windowGrid.sideBySide) { $windowLayoutSummary = Wait-ProbeWindowLayout }
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (@($owners | Where-Object { -not $_.Process.HasExited }).Count) {
        Update-ProbeRecoveryRestart
        Update-ProbeHostRestart
        Assert-ProbeHealth
        if ((Get-Date) -gt $deadline) { throw 'TIMEOUT' }
        Start-Sleep -Milliseconds 250
    }
    Assert-ProbeNetworkHealth -Links $networkLinks
    foreach ($owner in $owners) {
        if ($owner.Process.ExitCode -ne $(if ($owner.Interrupted) { -1 } else { 0 })) { throw "EXIT_CODE $($owner.Role): $($owner.Process.ExitCode)" }
        if ($owner.Capture -and (-not $owner.Capture.WaitForExit(2000) -or $owner.Capture.ExitCode -ne 0)) {
            throw "DESKTOP_CAPTURE_EXIT_FAILED $($owner.Role)"
        }
        $done = Join-Path $owner.Runtime 'done.txt'
        if (-not $owner.Interrupted -and (-not (Test-Path -LiteralPath $done) -or [IO.File]::ReadAllText($done).Trim() -ne $expectedDone)) {
            throw "INCOMPLETE $($owner.Role)"
        }
        if ($CombatObservationSeconds) {
            Assert-CombatObservationEvidence -Runtime $owner.Runtime -Role $owner.Role -ProcessId $owner.Pid -Seconds $CombatObservationSeconds
        }
        if ($PassiveClient) {
            $recording = Get-Content -LiteralPath (Join-Path $owner.Runtime 'passive-recording.json') -Raw | ConvertFrom-Json
            if ($recording.status -ne 'RECORDED' -or $recording.role -ne 'B' -or $recording.recorderReady -ne $true -or
                $recording.productAcceptance -ne $false -or $recording.frames -le 0) { throw 'PASSIVE_CLIENT_RECORDING_INCOMPLETE' }
        }
        if ($FrameTimingPair) {
            $recording = Get-Content -LiteralPath (Join-Path $owner.Runtime 'frame-timing-pair.json') -Raw | ConvertFrom-Json
            $pairStart = Get-Content -LiteralPath (Join-Path $owner.Runtime 'frame-timing-pair-start.json') -Raw | ConvertFrom-Json
            $pairEnd = Get-Content -LiteralPath (Join-Path $owner.Runtime 'frame-timing-pair-end.json') -Raw | ConvertFrom-Json
            if ($recording.status -ne 'RECORDED' -or $recording.frames -ne $PairFrames -or $recording.productAcceptance -ne $false -or
                $pairStart.isClient -ne ($owner.Role -eq 'B') -or $pairEnd.isClient -ne ($owner.Role -eq 'B') -or
                $pairStart.floor -ne $PairFloor -or $pairEnd.floor -ne $PairFloor) {
                throw ('FRAME_TIMING_PAIR_RECORDING_INCOMPLETE: ' + $owner.Role)
            }
            if ($ScreenshotCapture -eq 'unity') {
                $images = @('pair-floor-one.png')
                if ($PairScenario -ne 'Idle') {
                    $suffix = if ($PairFloor -eq 1) { '' } else { "-f$PairFloor" }
                    $images += "pair-combat-start$suffix.png",'pair-combat-end.png'
                }
                foreach ($image in $images) {
                    if (!(Test-Path -LiteralPath (Join-Path $owner.Runtime $image) -PathType Leaf)) {
                        throw "PAIR_UNITY_IMAGE_MISSING $($owner.Role) $image"
                    }
                }
            }
        }
        if ($RecoveryCompletion) {
            $receipt = Get-Content -LiteralPath (Join-Path $owner.Runtime 'recovery-completion.json') -Raw | ConvertFrom-Json
            Assert-ProbeRecoveryCompletionEvidence -Evidence $receipt -Role $owner.Role
        }
        if ($RecoveryFault -ne 'None') {
            $receipt = Get-Content -LiteralPath (Join-Path $owner.Runtime 'recovery-fault.json') -Raw | ConvertFrom-Json
            Assert-ProbeRecoveryFaultEvidence -Evidence $receipt -Role $owner.Role -Fault $RecoveryFault
            if ($receipt.pid -ne $owner.Pid) { throw "RECOVERY_FAULT_PROCESS_MISMATCH $($owner.Role)" }
        }
        if ($HostContinuationFault) {
            $receipt = Get-Content -LiteralPath (Join-Path $owner.Runtime 'host-continuation-fault.json') -Raw | ConvertFrom-Json
            Assert-ProbeHostContinuationFaultEvidence -Evidence $receipt -Role $owner.Role
            if ($receipt.pid -ne $owner.Pid) { throw "HOST_CONTINUATION_FAULT_PROCESS_MISMATCH $($owner.Role)" }
        }
        $windowEvidence = Join-Path $owner.Runtime 'window-layout.json'
        if ($ScreenshotCapture -ne 'unity') {
            $requests = @(Get-ChildItem -LiteralPath (Join-Path $owner.Runtime 'capture-requests') -Filter '*.json' -File)
            if (-not $requests.Count) { throw "DESKTOP_CAPTURE_EVIDENCE_MISSING $($owner.Role)" }
            foreach ($request in $requests) {
                if (-not (Test-Path -LiteralPath (Join-Path $owner.Runtime "captures\$($request.Name)"))) {
                    throw "DESKTOP_CAPTURE_INCOMPLETE $($owner.Role)"
                }
                if ($PassiveClient -or $FrameTimingPair) {
                    $captureReceipt = Get-Content -LiteralPath (Join-Path $owner.Runtime "captures\$($request.Name)") -Raw | ConvertFrom-Json
                    if (-not (Test-Path -LiteralPath (Join-Path $owner.Runtime ("captures\" + $captureReceipt.image)) -PathType Leaf)) {
                        throw 'RECORDING_CAPTURE_IMAGE_MISSING'
                    }
                }
            }
        }
        $graphics = Get-Content -LiteralPath (Join-Path $owner.Runtime 'graphics-runtime.json') -Raw | ConvertFrom-Json
        $expectedDevice = if ($GraphicsBackend -eq 'glcore') { 'OpenGLCore' } else { 'Direct3D11' }
        if ($graphics.requested -ne $GraphicsThreading -or $graphics.backendRequested -ne $GraphicsBackend -or
            $graphics.multithreaded -isnot [bool] -or
            ($GraphicsBackend -ne 'native' -and $graphics.deviceType -ne $expectedDevice) -or
            ($GraphicsThreading -eq 'single' -and ($graphics.multithreaded -or $graphics.deviceType -ne $expectedDevice))) {
            throw "GRAPHICS_MODE_NOT_VERIFIED $($owner.Role)"
        }
        if (-not (Test-Path -LiteralPath $windowEvidence) -or
            -not ((Get-Content -LiteralPath $windowEvidence -Raw | ConvertFrom-Json).fits)) {
            throw "WINDOW_EVIDENCE_MISSING $($owner.Role)"
        }
        $logs = [IO.File]::ReadAllText((Join-Path $owner.Runtime 'player.log'))
        $bepLog = Join-Path $owner.Runtime 'BepInEx\LogOutput.log'
        if (Test-Path -LiteralPath $bepLog) { $logs += [IO.File]::ReadAllText($bepLog) }
        if ($logs -match '(?im)^\s*(?:\[[^\r\n]*\]\s*)*(?:[\w.+`]+Exception(?:\s*:|\s*$)|Crash!!!|Fatal error)') {
            throw "RUNTIME_EXCEPTION $($owner.Role)"
        }
        if (-not $SaveProtectionWaived) {
            $isolation = Get-ProbeIsolationFailure -Evidence ([IO.File]::ReadAllText((Join-Path $owner.Runtime 'isolation.tsv'))) `
                -Runtime $owner.Runtime -Executable $exe -ProcessId $owner.Process.Id
            if ($isolation) { throw $isolation }
            $platformReceipt = @(Get-Content -LiteralPath (Join-Path $owner.Runtime 'platform-preloader.txt'))
            $platform = @(Import-Csv -LiteralPath (Join-Path $owner.Runtime 'platform-isolation.tsv') -Delimiter "`t")
            if ($platformReceipt.Count -ne 39 -or $platform.Count -ne 3 -or
                $platform[0].type -ne 'selfChecks' -or $platform[0].blockedCalls -ne '39' -or
                $platform[1].type -ne 'Steamworks.SteamUserStats' -or [long]$platform[1].blockedCalls -lt 11 -or
                $platform[2].type -ne 'Steamworks.SteamRemoteStorage' -or [long]$platform[2].blockedCalls -lt 28) {
                throw "PLATFORM_ISOLATION_MISSING $($owner.Role)"
            }
        }
    }
    if ($RecoveryRestart) {
        if (-not $restartInterrupted -or -not $restartLaunched -or $owners.Count -ne 3) { throw 'RESTART_LIFECYCLE_INCOMPLETE' }
        $interruption = Get-Content -LiteralPath (Join-Path $run 'recovery-interruption.json') -Raw | ConvertFrom-Json
        $clientRestartEvidence = Get-Content -LiteralPath (Join-Path $run 'B-restarted\recovery-restart.json') -Raw | ConvertFrom-Json
        $restartedOwner = @($owners | Where-Object { $_.Role -ceq 'B' -and -not $_.Interrupted })
        if ($restartedOwner.Count -ne 1 -or $clientRestartEvidence.newPid -ne $restartedOwner[0].Pid) {
            throw 'RESTART_RECEIPT_PROCESS_MISMATCH'
        }
        Assert-ProbeRecoveryRestartEvidence `
            -HostEvidence (Get-Content -LiteralPath (Join-Path $run 'A\recovery-restart.json') -Raw | ConvertFrom-Json) `
            -ClientEvidence $clientRestartEvidence `
            -Before (Get-Content -LiteralPath (Join-Path $run 'B\recovery-restart-before.json') -Raw | ConvertFrom-Json) `
            -Interruption $interruption
    }
    if ($HostContinuationFault) {
        $hostFault = Get-Content -LiteralPath (Join-Path $run 'A\host-continuation-fault.json') -Raw | ConvertFrom-Json
        $clientFault = Get-Content -LiteralPath (Join-Path $run 'B\host-continuation-fault.json') -Raw | ConvertFrom-Json
        Assert-ProbeHostContinuationFaultPair -HostEvidence $hostFault -ClientEvidence $clientFault
    }
    if ($HostRestart) {
        if (-not $hostRestartInterrupted -or -not $hostRestartLaunched -or $owners.Count -ne 3) {
            throw 'HOST_RESTART_LIFECYCLE_INCOMPLETE'
        }
        $hostEvidence = Get-Content -LiteralPath (Join-Path $run 'A-restarted\host-restart.json') -Raw | ConvertFrom-Json
        $clientEvidence = Get-Content -LiteralPath (Join-Path $run 'B\host-restart.json') -Raw | ConvertFrom-Json
        $interruption = Get-Content -LiteralPath (Join-Path $run 'host-interruption.json') -Raw | ConvertFrom-Json
        $replacement = @($owners | Where-Object { $_.Role -ceq 'A' -and -not $_.Interrupted })
        $clientOwner = @($owners | Where-Object Role -CEQ 'B')
        if ($replacement.Count -ne 1 -or $clientOwner.Count -ne 1 -or $hostEvidence.pid -ne $replacement[0].Pid -or
            $clientEvidence.pid -ne $clientOwner[0].Pid) {
            throw 'HOST_RESTART_OWNED_RECEIPT_MISMATCH'
        }
        Assert-ProbeHostRestartEvidence -HostEvidence $hostEvidence -ClientEvidence $clientEvidence `
            -HostBefore (Get-Content -LiteralPath (Join-Path $run 'A\host-restart-before.json') -Raw | ConvertFrom-Json) `
            -ClientBefore (Get-Content -LiteralPath (Join-Path $run 'B\host-restart-before.json') -Raw | ConvertFrom-Json) `
            -Offline (Get-Content -LiteralPath (Join-Path $run 'B\host-restart-offline.json') -Raw | ConvertFrom-Json) `
            -Interruption $interruption
        if ($HostRestartWorldMutation) {
            Assert-ProbeHostRestartWorld -Run $run -HostEvidence $hostEvidence -ClientEvidence $clientEvidence
        }
    }
    if ($RecoveryFault -ne 'None') {
        $hostFault = Get-Content -LiteralPath (Join-Path $run 'A\recovery-fault.json') -Raw | ConvertFrom-Json
        $clientFault = Get-Content -LiteralPath (Join-Path $run 'B\recovery-fault.json') -Raw | ConvertFrom-Json
        Assert-ProbeRecoveryFaultPair -HostEvidence $hostFault -ClientEvidence $clientFault -Fault $RecoveryFault
    }
} catch {
    $failure = $_.Exception.Message
    Write-Output "REJECTED $failure"
    if ($failure -match '^(FRAME_HEARTBEAT_STALLED|UNRESPONSIVE|STARTUP_NO_FRAME_HEARTBEAT|TIMEOUT)\b') {
        foreach ($owner in $owners) {
            $diagnostic = $null; $diagnosticStart = $null
            try {
                if ($owner.Process.HasExited) { continue }
                $diagnostic = Start-Process -FilePath $dumpTool -ArgumentList "`"$($owner.Runtime)`"" -WindowStyle Hidden `
                    -RedirectStandardOutput (Join-Path $owner.Runtime 'stall-dump.stdout.txt') `
                    -RedirectStandardError (Join-Path $owner.Runtime 'stall-dump.stderr.txt') -PassThru
                $diagnosticStart = $diagnostic.StartTime
                [ordered]@{pid=$diagnostic.Id; start=$(if ($diagnosticStart -is [datetime]) {$diagnosticStart.ToString('o')} else {$null});
                    executable=$dumpTool; runtime=$owner.Runtime; gamePid=$owner.Pid} |
                    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $owner.Runtime 'diagnostic-launch.json') -Encoding UTF8
                if (-not $diagnostic.WaitForExit(5000)) { Write-Output "DIAGNOSTIC_TIMEOUT $($owner.Role)" }
                else { Write-Output "DIAGNOSTIC_EXIT $($owner.Role) $($diagnostic.ExitCode)" }
            } catch {
                $failure += ' DIAGNOSTIC_FAILED'
                Write-Output "DIAGNOSTIC_FAILED $($owner.Role): $($_.Exception.Message)"
            } finally {
                if ($null -ne $diagnostic) {
                    $cleanup = Complete-ProbeOwnedProcess -Process $diagnostic -StartedAt $diagnosticStart -Executable $dumpTool -Kind DIAGNOSTIC
                    foreach ($issue in $cleanup.failures) { $failure += ' ' + $issue }
                }
            }
        }
    }
} finally {
    try {
        $networkCleanup = Stop-ProbeNetworkLinks -Links $networkLinks
        foreach ($issue in $networkCleanup.failures) { $failure += ' ' + $issue }
    } catch { $failure += ' NETWORK_PROXY_FINALIZATION_FAILED: ' + $_.Exception.Message }
    $safetyState = [pscustomobject]@{ faultCheckCompleted=$false; faultCheckError=''; saveAudit=$null }
    $safety = Invoke-ProbeRunSafetyFinalization -Owners $owners -Executable $exe -Mutex $mutex -Locked $locked -FaultAudit {
        if (-not $owners.Count) { return }
        Start-Sleep -Seconds 2
        try {
            $events = @(Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=$started;Id=1000,1001,1002} -ErrorAction Stop)
            foreach ($event in $events) {
                foreach ($owner in $owners) {
                    if (Test-ProbeApplicationFault -EventXml ([xml]$event.ToXml()) -ProcessId $owner.Pid -Executable $exe -StartedAt $owner.Start) {
                        'WINDOWS_APPLICATION_FAULT'
                        [IO.File]::WriteAllText((Join-Path $run "fault-$($event.RecordId).xml"), $event.ToXml())
                    }
                }
            }
            $safetyState.faultCheckCompleted = $true
        } catch {
            if ($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*') { $safetyState.faultCheckCompleted = $true }
            else {
                'FAULT_CHECK_FAILED'
                $safetyState.faultCheckError = $_.FullyQualifiedErrorId + ': ' + $_.Exception.Message
            }
        }
    } -SaveAudit {
        if (-not $saveBaselineTaken) { return }
        if ($SaveProtectionWaived -and -not $AllowSaveAdvance) { return }
        if (Get-Process EtG -ErrorAction SilentlyContinue) { 'SAVE_AUDIT_GAME_RUNNING' }
        if ($AllowSaveAdvance) {
            if ($null -eq $saveAdvanceManifest) { return 'INVALID(save-drift:backup-manifest)' }
            $saveAdvanceDiff = @(Get-BossSaveAdvanceDiff -Directory $formal -Manifest $saveAdvanceManifest)
            $saveAdvanceDiff | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'save-advance-diff.json') -Encoding UTF8
            $allowed = @{}
            if ($null -ne $bossRoutePlan.Route -and $null -ne $bossRoutePlan.Route.PSObject.Properties['saveAdvanceFiles']) {
                foreach ($entry in @($bossRoutePlan.Route.saveAdvanceFiles)) { $allowed[[string]$entry.path] = [string]$entry.reason }
            }
            $failureCodes = [Collections.Generic.List[string]]::new()
            foreach ($row in $saveAdvanceDiff) {
                if (-not $allowed.ContainsKey([string]$row.path)) {
                    $failureCodes.Add('INVALID(save-drift:' + [string]$row.path + ')')
                }
            }
            if ($failureCodes.Count -gt 0) { return ($failureCodes -join ' ') }
            'SAVE_ADVANCE_ALLOWED ' + @($saveAdvanceDiff).Count
            return
        }
        $safetyState.saveAudit = Get-ProbeSaveAudit -Directory $formal -Before $saves
        $safetyState.saveAudit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'save-after-audit.json') -Encoding UTF8
        $safetyState.saveAudit.failures
    } -FileAudit {
        # 2026-11-01 用户规则：不再做正式文件/已安装插件的哈希前后比对，也不因此判失败；
        # 这里只如实记录本运行依赖的正式文件在本轮结束时是否还在原位。
        $rows = [Collections.Generic.List[object]]::new()
        foreach ($entry in $formalFilesBefore) {
            $rows.Add([pscustomobject]@{ path=$entry.Path; exists=(Test-Path -LiteralPath $entry.Path -PathType Leaf) })
        }
        if (Test-Path -LiteralPath $run) {
            @($rows) | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'formal-files-after.json') -Encoding UTF8
        }
    }
    foreach ($issue in $safety.failures) { $failure += ' ' + $issue }
    $faultCheckCompleted = $safetyState.faultCheckCompleted
    $faultCheckError = $safetyState.faultCheckError
    # F6/B4 (#259): an explicitly requested frame table that stayed header-only on any peer is a
    # named harness failure, decided from the file itself and added BEFORE result.json is assembled.
    if ($requestedFrameTiming) {
        foreach ($frameRole in @($roles)) {
            $frameFile = Join-Path (Join-Path $run $frameRole) 'frame-times.tsv'
            if (-not (Test-Path -LiteralPath $frameFile)) {
                $failure += ' FAIL_FRAME_TABLE_EMPTY role=' + $frameRole + ' missing'
                continue
            }
            $frameDataRows = @(Get-Content -LiteralPath $frameFile | Select-Object -Skip 1 |
                Where-Object { $_.Trim().Length -gt 0 }).Count
            if ($frameDataRows -eq 0) {
                $failure += ' FAIL_FRAME_TABLE_EMPTY role=' + $frameRole + ' dataRows=0'
            }
        }
    }
    # #270: capture-profile receipt gate, decided before result.json is assembled.
    if ($ProbeProfile -ne 'Full') {
        foreach ($captureRole in @($roles)) {
            $capturePath = Join-Path (Join-Path $run $captureRole) 'capture-profile.json'
            if (-not (Test-Path -LiteralPath $capturePath)) {
                $failure += ' CAPTURE_PROFILE_RECEIPT_MISSING role=' + $captureRole
                continue
            }
            $capture = $null
            try { $capture = Get-Content -LiteralPath $capturePath -Raw | ConvertFrom-Json } catch { $capture = $null }
            if ($null -eq $capture -or $capture.phase -ne 'close' -or $capture.closeReason -ne 'probe-close' -or $null -eq $capture.collectors) {
                $failure += ' CAPTURE_PROFILE_RECEIPT_INVALID role=' + $captureRole
                continue
            }
            if ($capture.profile -ne $ProbeProfile) {
                $failure += ' CAPTURE_PROFILE_MISMATCH role=' + $captureRole + ' requested=' + $ProbeProfile + ' actual=' + $capture.profile
                continue
            }
            if ($ProbeProfile -eq 'Performance') {
                foreach ($collector in @($capture.collectors)) {
                    if ($collector.kind -ne 'heavy') { continue }
                    $executedTotal = 0
                    if ($null -ne $collector.executed) { foreach ($prop in $collector.executed.PSObject.Properties) { $executedTotal += [long]$prop.Value } }
                    if ($collector.installed -eq $true -or $executedTotal -ne 0 -or ($null -ne $collector.patches -and [long]$collector.patches -ne 0)) {
                        $failure += ' CAPTURE_PROFILE_MOTION_INSTALLED role=' + $captureRole + ' collector=' + $collector.name
                    }
                    if ($null -eq $collector.patches -or $collector.patchAudit -eq 'unavailable') {
                        $failure += ' CAPTURE_PROFILE_PATCH_AUDIT_UNAVAILABLE role=' + $captureRole + ' collector=' + $collector.name
                    }
                }
            }
            if ($ProbeProfile -eq 'Motion' -and $ProjectileMotionTrace) {
                $motionStatus = Join-Path (Join-Path $run $captureRole) 'projectile-motion-status.json'
                $motionOk = $false
                if (Test-Path -LiteralPath $motionStatus) {
                    try {
                        $motion = Get-Content -LiteralPath $motionStatus -Raw | ConvertFrom-Json
                        $motionOk = ([long]$motion.rows -gt 0) -and ($motion.exportComplete -eq $true)
                    } catch { $motionOk = $false }
                }
                if (-not $motionOk) { $failure += ' CAPTURE_PROFILE_MOTION_EMPTY role=' + $captureRole }
            }
        }
    }
    # All cleanup, audits and mutex release have already run, even when writing
    # the following evidence or invoking the analyzer fails.
    try {
        if (Test-Path -LiteralPath $run) {
            $safety | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'process-finalization.json') -Encoding UTF8
            [ordered]@{ profile=$NetworkProfile; seed=$NetworkSeed; ports=$networkPorts; packetCapture=$false; qpcFrequency=[Diagnostics.Stopwatch]::Frequency;
                cleanup=$networkCleanup; scope=$(if ($networkPlan) {'datagram'} else {'none'}) } |
                ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'network-result.json') -Encoding utf8NoBOM
            [ordered]@{status=$(if ($failure) {'FAIL'} elseif (($PassiveClient -or $FrameTimingPair) -and $owners.Count) {'RECORDED'} elseif ($owners.Count) {'PASS'} else {'COMPILE_ONLY'});
                failure=$failure; launched=$owners.Count; installedHash=$null; freshClient=(-not $FreshHost -and -not $ClientSaveDirectory);
                passiveClient=[bool]$PassiveClient; passiveSeconds=$(if ($PassiveClient) { $PassiveSeconds } else { $null });
                frameTimingPair=[bool]$FrameTimingPair; pairFrames=$(if ($FrameTimingPair) { $PairFrames } else { $null });
                pairFrameBufferedRequested=($env:ETGM_PAIR_FRAME_BUFFERED -eq '1');
                nativeGcTraceRequested=($env:ETGM_NATIVE_GC_TRACE -eq '1'); nativeGcHelperPath=$env:ETGM_NATIVE_GC_HELPER;
                nativeGcLateOnlyRequested=($env:ETGM_NATIVE_GC_LATE_ONLY -eq '1');
                nativeGcThreadCpuRequested=($env:ETGM_NATIVE_GC_THREAD_CPU -eq '1');
                sourceGapTraceRequested=($env:ETGM_SOURCE_GAP_TRACE -eq '1');
                nativeHeapInventoryRequested=($env:ETGM_NATIVE_HEAP_INVENTORY -eq '1');
                nativeHeapSnapshotRequested=($env:ETGM_NATIVE_HEAP_SNAPSHOT -eq '1');
                nativeMethodNetRequested=($env:ETGM_NATIVE_METHOD_NET -eq '1');
                nativePacketNetRequested=($env:ETGM_NATIVE_PACKET_NET -eq '1');
                nativePacketTypesRequested=($env:ETGM_NATIVE_PACKET_TYPES -eq '1');
                nativeAudioValidateRequested=($env:ETGM_NATIVE_AUDIO_VALIDATE -eq '1');
                nativeAudioInboxRequested=($env:ETGM_NATIVE_AUDIO_INBOX -eq '1');
                nativeProjectileNetRequested=($env:ETGM_NATIVE_PROJECTILE_NET -eq '1');
                nativeUpdatePhasesRequested=($env:ETGM_NATIVE_UPDATE_PHASES -eq '1');
                pairScenario=$(if ($FrameTimingPair) { $PairScenario } else { $null });
                pairFrameRate=$(if ($FrameTimingPair) { $PairFrameRate } else { $null });
                pairFloor=$(if ($FrameTimingPair) { $PairFloor } else { $null });
                fullRunFrameRate=$(if ($PSBoundParameters.ContainsKey('FullRunFrameRate')) { $FullRunFrameRate } else { $null });
                fullRunHeapFrames=$(if ($FullRun -and $env:ETGM_NATIVE_HEAP_SNAPSHOT -eq '1') { $FullRunHeapFrames } else { $null });
                recoveryTraceRequested=($env:ETGM_RECOVERY_TRACE -eq '1');
                productAcceptance=$(if ($PassiveClient -or $FrameTimingPair) { $false } else { $null });
                freshHost=([bool]$FreshHost -and -not $HostSaveDirectory); seed=$Seed; roles=$roles; hostSaveDirectory=$HostSaveDirectory;
                clientSaveDirectory=$ClientSaveDirectory;
                generationScheduler=$GenerationScheduler;
                networkProfile=$NetworkProfile; networkSeed=$NetworkSeed;
                remotePoseClock=$RemotePoseClock;
                graphicsThreading=$GraphicsThreading;
                graphicsBackend=$GraphicsBackend;
                cameraView=$CameraView;
                clockSource=$ClockSource;
                projectileMotionTrace=[bool]$ProjectileMotionTrace;
                projectileAllocationTrace=[bool]$ProjectileAllocationTrace;
                projectileCase=$ProjectileCase; projectileCount=$ProjectileCount; projectileSeconds=$ProjectileSeconds;
                projectileFrameRate=$ProjectileFrameRate;
                projectileWaveMode=$ProjectileWaveMode;
                projectileWaveCount=$ProjectileWaveCount;
                projectileObservation=$ProjectileObservation;
                frameTiming=$requestedFrameTiming;
                probeProfile=$ProbeProfile; captureProfile=$ProbeProfile;
                teammateCapture=$teammateCaptureEffective; requestedFrameTiming=$requestedFrameTiming;
                diagnosticOnly=($PassiveClient -or $FrameTimingPair -or $ProbeProfile -eq 'Motion');
                captureEnv=[ordered]@{ ETGM_SOURCE_CLOCK_TRACE=$env:ETGM_SOURCE_CLOCK_TRACE; ETGM_SOURCE_CLOCK_DIAG=$env:ETGM_SOURCE_CLOCK_DIAG; ETGM_SOURCE_CLOCK_LEGACY=$env:ETGM_SOURCE_CLOCK_LEGACY; ETGM_BIRTH_GROUP_TRACE=$env:ETGM_BIRTH_GROUP_TRACE; ETGM_BIRTH_GROUP_DIAG=$env:ETGM_BIRTH_GROUP_DIAG; ETGM_BIRTH_GROUP_OFF=$env:ETGM_BIRTH_GROUP_OFF; ETGM_BIRTH_GROUP_FAULT=$env:ETGM_BIRTH_GROUP_FAULT; ETGM_BIRTH_GROUP_FAULT_ROLE=$env:ETGM_BIRTH_GROUP_FAULT_ROLE; ETGM_STALL_PROBE_STRIDE=$env:ETGM_STALL_PROBE_STRIDE; ETGM_STALL_PROBE_RENDER=$env:ETGM_STALL_PROBE_RENDER; ETGM_PLAYER_SHOT_MODEL_TRACE=$env:ETGM_PLAYER_SHOT_MODEL_TRACE; ETGM_PLAYER_SHOT_MODEL_DIAG=$env:ETGM_PLAYER_SHOT_MODEL_DIAG; ETGM_STALL_PROBE=$env:ETGM_STALL_PROBE; ETGM_GUN_VIS_PROBE=$env:ETGM_GUN_VIS_PROBE; ETGM_PROBE_CHUNKS=$env:ETGM_PROBE_CHUNKS; ETGM_HEAP_SPIKE_MB=$env:ETGM_HEAP_SPIKE_MB; ETGM_MOD_INSTR=$env:ETGM_MOD_INSTR; ETGM_MOD_INSTR_ROLE=$env:ETGM_MOD_INSTR_ROLE; ETGM_MOD_INSTR_SEGMENT_SECONDS=$env:ETGM_MOD_INSTR_SEGMENT_SECONDS; ETGM_MOD_INSTR_STRIDE=$env:ETGM_MOD_INSTR_STRIDE; ETGM_ONSCREEN_AB=$env:ETGM_ONSCREEN_AB; ETGM_PERF_AB=$env:ETGM_PERF_AB; ETGM_PERF_ITEM=$env:ETGM_PERF_ITEM; ETGM_PERF_P2=$env:ETGM_PERF_P2; ETGM_PERF_P2_EQUIV=$env:ETGM_PERF_P2_EQUIV; ETGM_PHASE_TRACE=$env:ETGM_PHASE_TRACE; ETGM_PHASE_STRIDE=$env:ETGM_PHASE_STRIDE; ETGM_PHASE_ROW_LIMIT=$env:ETGM_PHASE_ROW_LIMIT; ETGM_TICK_ALLOC=$env:ETGM_TICK_ALLOC; ETGM_TICK_WORLD=$env:ETGM_TICK_WORLD; ETGM_TICK_DETAIL_LINES=$env:ETGM_TICK_DETAIL_LINES; ETGM_PERF_ARMS=$env:ETGM_PERF_ARMS; ETGM_PERF_ARM_SECONDS=$env:ETGM_PERF_ARM_SECONDS; ETGM_PERF_ARM_ITEM=$env:ETGM_PERF_ARM_ITEM; ETGM_HIT_TRACE=$env:ETGM_HIT_TRACE; ETGM_PROJECTILE_APPROACH_BULLETS=$env:ETGM_PROJECTILE_APPROACH_BULLETS; ETGM_PROJECTILE_APPROACH_RADIUS_PX=$env:ETGM_PROJECTILE_APPROACH_RADIUS_PX; ETGM_PROJECTILE_APPROACH_SPAWN_SECONDS=$env:ETGM_PROJECTILE_APPROACH_SPAWN_SECONDS; ETGM_PROJECTILE_APPROACH_ALT_SECONDS=$env:ETGM_PROJECTILE_APPROACH_ALT_SECONDS; ETGM_PROJECTILE_APPROACH_SECONDS=$env:ETGM_PROJECTILE_APPROACH_SECONDS };
                captureProfileReceipt=[ordered]@{ A=$null; B=$null };
                projectilePatternScenario=$ProjectilePatternScenario;
                projectileCaseArena=[bool]$ProjectileCaseArena;
                projectileInstance=$ProjectileInstance;
                projectileInstanceArena=[bool]$ProjectileInstanceArena;
                replicaNoProjectileClient=[bool]$ReplicaNoProjectileClient;
                projectileInstanceIssue=$(if ($ProjectileInstance) { $instanceCase.issue_id } else { 0 });
                projectileInstanceCase=$(if ($ProjectileInstance) { $instancePath } else { $null });
                projectileInstanceCaseSha256=$null;
                projectileInstanceFrozenCase=$(if ($ProjectileInstance) { $instanceFrozenPath } else { $null });
                projectileInstanceActors=$ProjectileActors;
                projectileInstancePerActorAttacks=$ProjectilePerActorAttacks;
                projectileInstanceStaggerSeconds=$ProjectileStaggerSeconds;
                projectileInstanceClientMove=[bool]$ProjectileClientMove;
                projectileAimRole=$ProjectileAimRole;
                projectileDistanceTrace=[bool]$ProjectileDistanceTrace;
                projectileApproachWindow=$ProjectileApproachWindow;
                perfCounters=[bool]$PerfCounters;
                screenshotCapture=$ScreenshotCapture;
                isolationOnly=[bool]$IsolationOnly; platformIsolationVersion=1;
                saveChangesAllowed=[bool]$SaveProtectionWaived;
                allowSaveAdvance=[bool]$AllowSaveAdvance;
                saveBackup=$(if ($null -ne $saveAdvanceManifest) { $saveAdvanceManifest } else { $null });
                saveAdvanceDiff=@($saveAdvanceDiff);
                routePlanSha256=$(if ($bossRoutePlan) { $bossRoutePlan.RoutePlanSha256 } else { $null });
                routePlan=$(if ($bossRoutePlan -and $null -ne $bossRoutePlan.Route) { $bossRoutePlan.Route } else { $null });
                driverFiles=$(if ($bossRoutePlan) { @($bossRoutePlan.DriverScan.checked) } else { @() });
                driverScanHits=$(if ($bossRoutePlan) { @($bossRoutePlan.DriverScan.hits) } else { @() });
                nativeIsolationVerified=$false;
                isolationValidationSkipped=[bool]$SaveProtectionWaived;
                goalAuditRequired=$true;
                roleRuntimes=$(if ($RecoveryRestart -and $restartLaunched) { @{A='A'; B='B-restarted'} }
                    elseif ($HostRestart -and $hostRestartLaunched) { @{A='A-restarted'; B='B'} } else { $null });
                recoveryRestart=[bool]$RecoveryRestart; deliberateInterruptions=@($owners | Where-Object Interrupted).Count;
                recoveryFault=$RecoveryFault;
                hostContinuationFault=[bool]$HostContinuationFault;
                hostRestart=[bool]$HostRestart;
                hostRestartWorldMutation=[bool]$HostRestartWorldMutation;
                combatObservationSeconds=$(if ($CombatObservationSeconds) { $CombatObservationSeconds } else { $null });
                differentCharacters=[bool]$DifferentCharacters; pickupHotfix=[bool]$PickupHotfix; pickupSweep=[bool]$PickupSweep; recoveryCompletion=[bool]$RecoveryCompletion; floorCount=$FloorCount; round2=[bool]$Round2; combat=[bool]$Combat; fullRun=[bool]$FullRun; uiCapture=[bool]$UiCapture; uiLargeRole=$UiLargeRole; uiSettlement=$UiSettlement; fullRunRoute=$FullRunRoute; bossRushSkipPayment=[bool]$BossRushSkipPayment; expectedWorldCount=$(if ($CombatObservationSeconds) { 1 } elseif ($FloorProgression) { $ProgressionFloors } elseif ($FullRun -and $FullRunRoute -eq 'Abbey') { 7 } else { $FloorCount }); response=[bool]$Response; combatResponse=[bool]$CombatResponse; relayRoot=$RelayRoot;
                # Pilot (#91) whitelisted dual mode: the argv really carries floor progression, so the
                # receipt must not claim the default 5/300 while launch.json says 4/120.
                floorProgression=[bool]($FloorProgression -or $BossRoomEntry);
                progressionFloors=$(if ($BossRoomEntry) { $BossRoomTargetFloor } else { $ProgressionFloors });
                progressionSeconds=$(if ($BossRoomEntry) { 120 } else { $ProgressionSeconds });
                netLatencyMs=$(if ($env:ETGM_NET_LATENCY_MS) { [string]$env:ETGM_NET_LATENCY_MS } else { '0' });
                netJitterMs=$(if ($env:ETGM_NET_JITTER_MS) { [string]$env:ETGM_NET_JITTER_MS } else { '0' });
                netLossPct=$(if ($env:ETGM_NET_LOSS_PCT) { [string]$env:ETGM_NET_LOSS_PCT } else { '0' });
                netSeed=$(if ($env:ETGM_NET_SEED) { [string]$env:ETGM_NET_SEED } else { '0' });
                stallProbe=$(if ($env:ETGM_STALL_PROBE) { [string]$env:ETGM_STALL_PROBE } else { '0' });
                candidateCommit=$candidateCommit; productPath=$product;
                productHash=$null;
                fixtureHash=$fixtureHash;
                faultCheckCompleted=$faultCheckCompleted; faultCheckError=$faultCheckError; windowGrid=$windowGrid;
                windowLayoutSummary=$windowLayoutSummary} |
                ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
            if (-not $PassiveClient -and -not $FrameTimingPair) { try {
                $analysis = Join-Path $run 'inputs/analyze_probe_experience.ps1'
                if (-not (Test-Path -LiteralPath $analysis)) { throw 'Frozen experience analyzer missing' }
                & $analysis -Run $run
            } catch {
                $failure += ' EXPERIENCE_ANALYSIS_FAILED'
                [IO.File]::WriteAllText((Join-Path $run 'experience-analysis-error.txt'), $_.Exception.ToString())
                $receipt = Get-Content -LiteralPath (Join-Path $run 'result.json') -Raw | ConvertFrom-Json
                $receipt.status = 'FAIL'; $receipt.failure = $failure
                $receipt | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
            } }
            if ($FullRun) {
                try {
                    $coverage = Join-Path $run 'inputs/analyze_fullrun_coverage.ps1'
                    if (-not (Test-Path -LiteralPath $coverage)) { throw 'Frozen FullRun coverage analyzer missing' }
                    & $coverage -Run $run
                } catch {
                    $failure += ' FULLRUN_COVERAGE_ANALYSIS_FAILED'
                    [IO.File]::WriteAllText((Join-Path $run 'fullrun-coverage-error.txt'), $_.Exception.ToString())
                    $receipt = Get-Content -LiteralPath (Join-Path $run 'result.json') -Raw | ConvertFrom-Json
                    $receipt.status = 'FAIL'; $receipt.failure = $failure
                    $receipt | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
                }
            }
        }
    } catch {
        $failure += ' RESULT_RECEIPT_FAILED'
        Write-Output "RESULT_RECEIPT_FAILED $($_.Exception.Message)"
    }
}
if ($failure) { throw "Real play probe rejected: $failure. Evidence: $run" }
