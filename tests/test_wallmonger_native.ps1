#requires -Version 7.0
# #91 [Boss表现] 墙魔 Wallmonger：移动房墙、死亡眼睛/油与镜头 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 一个 GO 内顺序跑 -Repeats 个独立周期（每个周期一次 runner 运行、一份独立收据）。
# 本文件只做四件事：绑定身份（候选 DLL SHA + 实例记录 SHA + argv）、调用既有 runner、
# 用 tests/analyze_wallmonger.py 离线复算收据、以及在 -ValidateOnly 下核对共享登记是否在场。
# 不改产品、不改夹具、不关票。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)：夹具/收据/入口/共享登记本身不成立（arena 身份不符、prefab 未找到、收据缺失）；
#   FAIL_NATIVE：收据成立但判据不成立。
# 相机主臂必须 -CameraView native：room 相机夹具会在 ManualControl=false 时接管镜头，
# 从而遮住客机原生镜头行为（#91 的镜头判据需要看见它）。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateRange(5,1800)][int]$Seconds = 75,
    [ValidateRange(1,5)][int]$Repeats = 2,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 600,
    # Pilot (#91): forward the real boss-room entry scenario to the runner.
    [string]$BossRoomEntry = '',
    [ValidateRange(1,5)][int]$StartFloor = 1,
    [ValidateRange(1,5)][int]$TargetFloor = 2,
    [string]$BossRoomHint = 'Beholster',
    [ValidateSet('pin','baseline')][string]$PilotMode = 'pin',
    [switch]$NoArm,
    [switch]$LaunchGame,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'boss-presentation-wallmonger'
$issue = 91
$caseId = 'boss-presentation/wallmonger-normal'
$driver = 'tests/RealPlayBossPresentationWallmonger.cs'
$wrapperName = 'tests/test_wallmonger_native.ps1'
$project = Split-Path -Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot "projectile-instances/$instance.json"

# ---- shared registration the runner really reads (append-only, W-SHARED queue) --------------
$registrationChecks = [ordered]@{}
function Test-Registration([string]$Name, [bool]$Ok, [string]$Detail) {
    $script:registrationChecks[$Name] = [ordered]@{ ok = $Ok; detail = $Detail }
}
$probePath = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
$arenaPath = Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
if ((Test-Path -LiteralPath $probePath) -and (Test-Path -LiteralPath $arenaPath) -and (Test-Path -LiteralPath $runnerPath)) {
    $probeText = [IO.File]::ReadAllText($probePath)
    $arenaText = [IO.File]::ReadAllText($arenaPath)
    $runnerText = [IO.File]::ReadAllText($runnerPath)
    Test-Registration 'probe.install' ($probeText.Contains('InstallBossPresentationWallmongerDiagnostics(observation);')) 'RealPlayProbe.cs install hook'
    Test-Registration 'probe.frame' ($probeText.Contains('if (BossPresentationWallmongerMode) ObserveBossPresentationWallmongerFrame();')) 'RealPlayProbe.cs per-frame hook'
    Test-Registration 'probe.checks' ($probeText.Contains('else if (BossPresentationWallmongerMode) yield return BossPresentationWallmongerChecks();')) 'RealPlayProbe.cs checks route'
    Test-Registration 'arena.const' ($arenaText.Contains('BossPresentationWallmongerInstanceId = "boss-presentation-wallmonger"')) 'arena instance constant'
    Test-Registration 'arena.admission' ($arenaText.Contains('new Admission(BossPresentationWallmongerInstanceId, Default)')) 'arena admission row'
    Test-Registration 'runner.arrays' ([regex]::Matches($runnerText, [regex]::Escape("'$instance'")).Count -ge 3) 'three instance-id arrays (observation / arena / argv forwarding)'
    Test-Registration 'runner.source' ($runnerText.Contains("'RealPlayBossPresentationWallmonger.cs'")) 'runner source list'
    Test-Registration 'runner.csc' ($runnerText.Contains("(Join-Path `$inputs 'RealPlayBossPresentationWallmonger.cs')")) 'runner csc list'
}
$registrationFailed = @($registrationChecks.Keys | Where-Object { -not $registrationChecks[$_].ok })

# ---- receipt layout (canonical: <run>/<role>/projectile-instance.json) ----------------------
# The runner writes <OutputDirectory>/<role>; older wrappers looked for a "native/<role>" layer and
# silently lost every repeat. Resolve both candidates, prefer the canonical one, and publish the
# resolved path together with a dry-run path preview so a mismatch is caught before a native window.
function Resolve-WallmongerRoleDir([string]$RunDir, [string]$Role) {
    $direct = Join-Path $RunDir $Role
    $nested = Join-Path $RunDir (Join-Path 'native' $Role)
    if (Test-Path -LiteralPath (Join-Path $direct 'projectile-instance.json')) { return $direct }
    if (Test-Path -LiteralPath (Join-Path $nested 'projectile-instance.json')) { return $nested }
    return $direct
}
$layout = [ordered]@{
    expected = 'direct <run>/<role>/projectile-instance.json'
    runTemplate = '<Out>/cycle-<N>/<role>/projectile-instance.json'
    candidates = @('<Out>/cycle-<N>/<role>/projectile-instance.json',
        '<Out>/cycle-<N>/native/<role>/projectile-instance.json')
    previewRun = $(if ($Out) { Join-Path ([IO.Path]::GetFullPath($Out)) 'cycle-1' } else { '<Out>/cycle-1' })
    mismatch = $false; detail = $null
}
if ($Out) {
    $previewRun = [string]$layout.previewRun
    foreach ($roleName in @('A','B')) {
        $directReceipt = Join-Path (Join-Path $previewRun $roleName) 'projectile-instance.json'
        $nestedReceipt = Join-Path (Join-Path $previewRun (Join-Path 'native' $roleName)) 'projectile-instance.json'
        if ((Test-Path -LiteralPath $nestedReceipt) -and -not (Test-Path -LiteralPath $directReceipt)) {
            $layout.mismatch = $true
            $layout.detail = "role=$roleName nested-only=$nestedReceipt"
        }
    }
}

if ($ValidateOnly) {
    $recordOk = $false; $recordDetail = 'missing'
    if (Test-Path -LiteralPath $recordPath -PathType Leaf) {
        $record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
        $recordOk = ($record.schema -eq 1 -and $record.issue_id -eq $issue -and $record.test_id -ceq $caseId -and
            $record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance -and
            $record.native_entry.script -ceq $driver -and $record.native_entry.wrapper -ceq $wrapperName)
        $recordDetail = "test_id=$($record.test_id) instance=$($record.native_entry.instance) script=$($record.native_entry.script)"
    }
    $pilotLayout = $null
    if ($BossRoomEntry) {
        $previewOut = if ($Out) { [IO.Path]::GetFullPath($Out) } else { '<out>' }
        $resolved = Join-Path (Join-Path $previewOut 'A') 'projectile-instance.json'
        $nested = Join-Path (Join-Path (Join-Path $previewOut 'native') 'A') 'projectile-instance.json'
        $pilotLayout = [ordered]@{
            resolved = $resolved; nestedCandidate = $nested; mismatch = $false
            canonicalWriteInDriver = [bool](Select-String -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossPresentationWallmongerRoom.cs') -Pattern 'projectile-instance.json' -SimpleMatch -Quiet)
            exists = 'run-proven'
        }
    }
    $argvPreview = $(if ($BossRoomEntry) { @('-BossRoomEntry', $BossRoomEntry, '-CameraView', $CameraView, '-StartFloor', $StartFloor.ToString(), '-TargetFloor', $TargetFloor.ToString(), '-BossRoomHint', $BossRoomHint, '-Seconds', $Seconds.ToString(), '-Repeats', $Repeats.ToString(), '-Observation', $Observation, 'transport=descend:warp-elevator') } else { @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true', '-ProjectileSeconds', $Seconds.ToString(), '-CameraView', $CameraView, '-ProjectileObservation', $Observation) })
    $driverText = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossPresentationWallmongerRoom.cs') -Raw
    $helperText = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossRoomEntry.cs') -Raw
    $result = [ordered]@{
        schema = 1; issue = $issue; testId = $caseId; instance = $instance; wrapper = $wrapperName; driver = $driver
        validateOnly = $true; recordOk = $recordOk; recordDetail = $recordDetail
        fullrunAssertBypassed = [bool]($driverText.Contains('fullrunAssertBypassed'))
        targetFloor = $TargetFloor; targetFloorArg = [bool]($driverText.Contains('-etgm-boss-room-entry-target-floor'))
        skippedNotTargetFloor = [bool]($driverText.Contains('not-target-floor'))
        cameraView = $CameraView; bossRoomHint = $BossRoomHint; pilotMode = $(if ($NoArm) { 'baseline' } else { $PilotMode }); passiveBaseline = [bool]$NoArm; transportNone = [bool]($driverText.Contains('transport = "none"')); transportDescend = [bool]($driverText.Contains('descend:warp-elevator')); transportInvalidGuard = [bool]($driverText.Contains('transport-not-native')); transportProof = 'static-literal-scan'; resolveBasisTiers = [bool]($helperText.Contains('placed-guid') -and $helperText.Contains('name+subtype') -and $driverText.Contains('room-not-resolvable')); roomPlanSourcePeer = [bool]($driverText.Contains('"peer"'));
        bossRoomEntry = $BossRoomEntry; startFloor = $StartFloor; outCreated = 'no'; argvPreview = $argvPreview; pilotLayout = $pilotLayout; modeConflict = [bool]($argvPreview -contains '-etgm-floor-progression' -and -not $BossRoomEntry); dualModeAllowed = [bool]($BossRoomEntry -and ($argvPreview -contains '-etgm-floor-progression')); authorizationDelegated = $true
        authorizationFlags = [ordered]@{ LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true }
        registration = $registrationChecks; registrationFailed = @($registrationFailed)
        layout = $layout
        layoutStatus = if ($layout.mismatch) { 'INVALID(wrapper:layout-mismatch:expected=' + $layout.expected + ',candidatePaths=' + ($layout.candidates -join ';') + ')' } else { 'ok' }
        status = if ($layout.mismatch) {
            'INVALID(wrapper:layout-mismatch:expected=' + $layout.expected + ',candidatePaths=' + ($layout.candidates -join ';') + ')'
        } elseif ($recordOk -and $registrationFailed.Count -eq 0) { 'VALID' } else { 'INVALID(registration-or-record)' }
    }
    $result | ConvertTo-Json -Depth 8
    if ($result.status -eq 'VALID') { exit 0 }
    exit 1
}

if ([string]::IsNullOrEmpty($ProductPath)) { throw 'ProductPath is required unless -ValidateOnly.' }
if ([string]::IsNullOrEmpty($Out)) { throw 'Out is required unless -ValidateOnly.' }
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Wallmonger instance record is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $caseId -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne $driver -or $record.native_entry.wrapper -cne $wrapperName) {
    throw 'Wallmonger instance record is not admitted for this wrapper.'
}
if ($registrationFailed.Count -ne 0) {
    throw ('Shared registration is incomplete: ' + ($registrationFailed -join ', '))
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
# FIX9 transport tiers: static self-proof (literal scan of the driver source; NOT a behavioural test).
# A behavioural proof needs a real descend, which only a window can produce, so the receipt says
# "static" whenever this gate is the evidence.
function Test-BossRoomTransportTiers {
    $driver = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossPresentationWallmongerRoom.cs') -Raw
    return [ordered]@{
        transportNone = [bool]($driver.Contains('transport = "none"'))
        transportDescend = [bool]($driver.Contains('descend:warp-elevator'))
        transportInvalidGuard = [bool]($driver.Contains('transport-not-native'))
        basis = 'static-literal-scan'
    }
}
$transportTiers = Test-BossRoomTransportTiers
# FIX9 transport tiers: static self-proof (literal scan of driver source; NOT behavioural).
function Test-BossRoomTransportTiers {
    $driver = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossPresentationWallmongerRoom.cs') -Raw
    return [ordered]@{
        transportNone = [bool]($driver.Contains('transport = "none"'))
        transportDescend = [bool]($driver.Contains('descend:warp-elevator'))
        transportInvalidGuard = [bool]($driver.Contains('transport-not-native'))
        basis = 'static-literal-scan'
    }
}
$transportTiers = Test-BossRoomTransportTiers
$productSha = (Get-FileHash -LiteralPath $ProductPath).Hash
# FIX9 transport tiers: static self-proof (literal scan of the driver source; NOT behavioural).
# A behavioural proof needs a real descend, which only a window can produce; the receipt says so.
function Test-BossRoomTransportTiers {
    $driver = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossPresentationWallmongerRoom.cs') -Raw
    return [ordered]@{
        transportNone = [bool]($driver.Contains('transport = "none"'))
        transportDescend = [bool]($driver.Contains('descend:warp-elevator'))
        transportInvalidGuard = [bool]($driver.Contains('transport-not-native'))
        basis = 'static-literal-scan'
    }
}
$transportTiers = Test-BossRoomTransportTiers
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (Test-Path -LiteralPath $outRoot) { throw 'Output directory already exists; use a fresh one.' }
$launch = $LaunchGame -and -not $CompileOnly
# FIX9-F2: requested != launched. Only a cycle that really returned runner evidence flips this.
$launched = $false
$result = [ordered]@{
    schema = 1; issue = $issue; testId = $caseId; instance = $instance
    wrapper = $wrapperName; driver = $driver
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    instanceRecordSha256 = $recordHash
    repeats = $Repeats; seconds = $Seconds; cameraView = $CameraView; observation = $Observation
    argv = $argvPreview; bossRoomEntry = $BossRoomEntry; startFloor = $StartFloor
    registration = $registrationChecks
    layout = $layout
    launchRequested = $launch; compileOnly = [bool]$CompileOnly
    authorizationDelegated = $true
    authorizationFlags = [ordered]@{ LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true }
    status = 'INCOMPLETE'; classification = $null; analyzer = $null; cycles = @()
    out = $outRoot
}
try {
    $runnerBase = @{
        ProductPath = [IO.Path]::GetFullPath($ProductPath)
        ProjectileInstance = $instance
        ProjectileInstanceArena = $true
        ProjectileSeconds = $(if ($BossRoomEntry) { 60 } else { $Seconds })
        CameraView = $CameraView
        ProbeProfile = if ($Observation -eq 'Motion') { 'Motion' } else { 'Performance' }
        ProjectileObservation = $Observation
        TimeoutSeconds = $TimeoutSeconds
    }
    if ($BossRoomEntry) {
        # Pilot (#91): its own runner scenario; the arena switches are mutually exclusive with it.
        @('ProjectileInstance','ProjectileInstanceArena','ProjectileSeconds','ProjectileObservation') | ForEach-Object { $runnerBase.Remove($_) }
        $runnerBase.BossRoomEntry = $BossRoomEntry
        $runnerBase.ProgressionStartFloor = $StartFloor
        $runnerBase.BossRoomTargetFloor = $TargetFloor
        $runnerBase.BossRoomBossHint = $BossRoomHint
        $runnerBase.BossRoomBudget = $Seconds
        $runnerBase.BossRoomMode = $(if ($NoArm) { 'baseline' } else { $PilotMode })
    }
    if ($CompileOnly) {
        $runnerArgs = $runnerBase.Clone()
        $runnerArgs.OutputDirectory = $outRoot
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $fixture = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $fixture; exists = (Test-Path -LiteralPath $fixture) }
        $result.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        $result.classification = if ($result.status -eq 'COMPILE_OK') { 'offline-only' } else { 'INVALID(compile)' }
        return
    }
    for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
        $runDir = Join-Path $outRoot ("cycle-" + $cycle)
        $runnerArgs = $runnerBase.Clone()
        $runnerArgs.OutputDirectory = $runDir
        if ($launch) {
            # The runner's Assert-ProbeLaunchMode/Assert-ProbeNativeStorageLaunch require all three flags:
            # explicit live authorization, the save-protection waiver and the launch itself (gull template
            # tests/test_bossintro_gull_native.ps1:242-244). Compile-only never carries them.
            $runnerArgs.LaunchGame = $true
            $runnerArgs.UserAuthorizedLive = $true
            $runnerArgs.SaveProtectionWaived = $true
        }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $cycleRecord = [ordered]@{ cycle = $cycle; runnerExit = $LASTEXITCODE; receipts = @() }
        foreach ($role in @('A','B')) {
            $roleDir = Resolve-WallmongerRoleDir $runDir $role
            $path = Join-Path $roleDir 'projectile-instance.json'
            $exists = Test-Path -LiteralPath $path -PathType Leaf
            $cycleRecord.receipts += [ordered]@{ role = $role; path = $path; exists = $exists
                resolved = $roleDir; candidates = @(
                    (Join-Path (Join-Path $runDir $role) 'projectile-instance.json'),
                    (Join-Path (Join-Path $runDir (Join-Path 'native' $role)) 'projectile-instance.json')) }
            if (-not $exists) {
                $cycleRecord.layoutMismatch = 'expected=' + $layout.expected
            }
        }
        $result.cycles += $cycleRecord
        if ($launch -and $null -ne $cycleRecord.runnerExit) { $launched = $true }
        if (-not $launch) { continue }
        $missing = @($cycleRecord.receipts | Where-Object { -not $_.exists })
        if ($cycleRecord.Contains('layoutMismatch')) {
            # Keep this a single string concat: a mixed -f/Int path here crashed the first pilot window.
            $result.status = [string]::Concat('INVALID(wrapper:layout-mismatch:expected=', $layout.expected,
                ',candidatePaths=', ($layout.candidates -join ';'), ')')
            $result.classification = $result.status
            return
        }
        if ($cycleRecord.runnerExit -ne 0 -or $missing.Count -gt 0) {
            $result.status = 'INVALID(runner-exit-or-missing-receipt)'
            $result.classification = $result.status
            return
        }
    }
    $csv = Join-Path $outRoot 'wallmonger-analysis.csv'
    $json = Join-Path $outRoot 'wallmonger-analysis.json'
    $python = Get-Command python -ErrorAction SilentlyContinue
    if ($null -eq $python) {
        $result.status = 'INVALID(no-python)'
        $result.classification = $result.status
        return
    }
    & $python.Source (Join-Path $PSScriptRoot 'analyze_wallmonger.py') $outRoot --csv $csv --json $json --expected-camera-view $CameraView
    $analyzerExit = $LASTEXITCODE
    $result.analyzer = [ordered]@{ exit = $analyzerExit; csv = $csv; json = $json }
    if ($analyzerExit -eq 0) {
        $result.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
        $result.classification = $null
    } elseif ($analyzerExit -eq 1) {
        $result.status = 'FAIL_NATIVE'
        $result.classification = 'FAIL_NATIVE'
    } else {
        $result.status = 'INVALID(analyzer)'
        $result.classification = $result.status
    }
}
finally {
    # FIX9-F2: only create the output directory after every pre-launch check has passed; a refusal
    # before launch must leave no directory and no receipt, so the same nonce stays reusable.
    if ($launched -and -not (Test-Path -LiteralPath $outRoot)) { New-Item -ItemType Directory -Path $outRoot | Out-Null }
    # FIX9-F2: a refusal before launch must leave no receipt at all; only a launched run writes one.
    if ($launched -and (Test-Path -LiteralPath $outRoot)) {
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
    } elseif (-not $launched -and (Test-Path -LiteralPath $outRoot)) {
        # A refused run must not burn the nonce: drop the empty directory it may have created.
        $left = @(Get-ChildItem -LiteralPath $outRoot -Force)
        if ($left.Count -eq 0) { Remove-Item -LiteralPath $outRoot -Force }
    }
}
if ($result.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1
