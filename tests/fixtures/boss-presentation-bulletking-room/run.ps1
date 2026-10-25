#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(30,1800)][int]$Seconds = 600,
    [ValidateRange(120,2400)][int]$TimeoutSeconds = 1200,
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [switch]$LaunchGame, [switch]$ObserveOnly,
    [string]$RoutePlan = '',
    # R10：夹具声明的每个有运行时效果的键都必须**显式透传**（seed / pinBossRoom / save dirs）。
    [string]$Seed = '',
    # 空串/非法值都由下面的显式守卫统一报 INVALID(fixture:pin-argument-*)：
    # PowerShell 的 ValidateSet 会抢先报通用绑定错误，信息里没有夹具/键/文件三点，故不用它。
    [string]$PinBossRoom = '',
    [string]$HostSaveDirectory = '',
    [string]$ClientSaveDirectory = '',
    # 离线自证开关：只把最终 argv 打出来就退出，**不跑预编译、不跑 runner、不开窗**。
    [switch]$EmitArgvOnly,
    # Optional measured arm: keeps the same real fight/death load, enables the light frame table
    # and PERF CPU counters instead of accepting the default disabled frameTiming receipt.
    [switch]$MeasurePerformance
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
$id = [string]$config.testId
if ($id -ne (Split-Path -Leaf $PSScriptRoot)) { throw 'Fixture directory must equal test_id.' }
if ($config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }
$driver = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot ('RealPlayBossPresentation' + $config.bossType + '.cs'))).Path
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    BossRoomEntry = $id
    ProgressionStartFloor = 1
    BossRoomTargetFloor = [int]$config.targetFloor
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = $id
    BossPresentationFixtureIssue = [int]$config.issue
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = [int]$config.targetFloor
    BossPresentationFixtureRoomName = $config.expectedRoom.name
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    # The default 4 s hold ended the run before the death show could be observed at all:
    # BulletKingDeathController plays 10*0.3 s explosions + big explosion + 1 s throneFallDelay +
    # throne_fall, and only THEN copies the lights and spawns the throne (decompiled lines 36-82).
    # B1 recorded N4 = phase-absent:no-death and the client observer was killed by teardown before it
    # could write any N1..N5. Hold long enough for the whole chain plus its final state.
    BossPresentationFixturePostKillHoldSeconds = 45
    RoutePlan = $(if ($RoutePlan) { [IO.Path]::GetFullPath($RoutePlan) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'route.json') -PathType Leaf) { (Join-Path $PSScriptRoot 'route.json') } else { '' })
    CameraView = $CameraView
    RoleCount = 2
    # Contract: tests/run_real_play_probe.ps1:222 requires boss-room-entry FloorCount exactly 2.
    # Never bind this to targetFloor; floor-1 bosses would fail ValidateRange(2,5).
    FloorCount = 2
    FreshHost = $false   # host save isolation is explicit; no silent switch
    TimeoutSeconds = $TimeoutSeconds
    ProbeProfile = $(if ($MeasurePerformance) { 'Performance' } else { 'Full' })
    PerfCounters = [bool]$MeasurePerformance
}
# R10 透传：夹具声明的 seed / pinBossRoom 必须真的进 $arguments；传了不同的值就红（等价 runner 的 INVALID）。
$fixtureSeed = [int]$config.seed
$effectiveSeed = if ($Seed) { [int]$Seed } else { $fixtureSeed }
if ($effectiveSeed -ne $fixtureSeed) {
    throw ('INVALID(fixture:seed-baseline-diverged) wrapper=' + $effectiveSeed + ' fixture=' + $fixtureSeed)
}
$fixturePin = [bool]$config.pinBossRoom
# minos 2026-10-25：空串既不等于 true 也不等于 false，静默回落 fixture 会让「看起来想覆盖」变成「其实被忽略」。
# 显式守卫保证三态（未传 / true / false）之外的一切都红，并带 fixture + key + wrapper 三点。
$effectivePin = if ($PSBoundParameters.ContainsKey('PinBossRoom')) {
    if ([string]::IsNullOrWhiteSpace($PinBossRoom)) {
        throw ('INVALID(fixture:pin-argument-empty) fixture=' + $id + ' key=PinBossRoom wrapper=' + $PSCommandPath)
    }
    $pinRaw = $PinBossRoom.Trim().ToLowerInvariant()
    if ($pinRaw -ne 'true' -and $pinRaw -ne 'false') {
        throw ('INVALID(fixture:pin-argument-invalid) value=' + $PinBossRoom + ' fixture=' + $id + ' key=PinBossRoom wrapper=' + $PSCommandPath)
    }
    $pinRaw -eq 'true'
} else { $fixturePin }
if ($effectivePin -ne $fixturePin) {
    throw ('INVALID(fixture:pin-not-honoured) wrapper=' + $effectivePin + ' fixture=' + $fixturePin)
}
$arguments.Seed = $effectiveSeed
if ($effectivePin) { $arguments.BossPresentationFixturePinBossRoom = $true }
if ($HostSaveDirectory) { $arguments.HostSaveDirectory = [IO.Path]::GetFullPath($HostSaveDirectory) }
if ($ClientSaveDirectory) { $arguments.ClientSaveDirectory = [IO.Path]::GetFullPath($ClientSaveDirectory) }
if ($EmitArgvOnly) {
    # 只读自证：序列化最终 $arguments 后立刻退出。此处**之前**没有 preflight、没有 runner、没有写 output 目录。
    Write-Output ('FIXTURE_ARGV fixtureSource=' + $arguments.BossPresentationFixtureSource + ' fixtureId=' + $arguments.BossPresentationFixtureId + ' routePlan=' + $arguments.RoutePlan)
    Write-Output 'EMIT_ARGV_ONLY'
    Write-Output ($arguments | ConvertTo-Json -Compress)
    exit 0
}
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = if ($ObserveOnly) { "1" } else { "0" }
$files = @(
    "tests/fixtures/$id/fixture.json",
    "tests/fixtures/$id/route.json",
    "tests/fixtures/$id/RealPlayBossPresentation$($config.bossType).cs",
    "tests/fixtures/$id/issue-registration.md",
    'tests/RealPlayBossPresentationFixture.cs',
    'tests/RealPlayBossRoutePlan.cs',
    'tests/ProbeBossRoutePlan.ps1',
    'tests/RealPlayProbe.cs',
    'tests/run_real_play_probe.ps1'
)
$fileSha = @($files | ForEach-Object { $_ + "=" + (Get-FileHash -LiteralPath (Join-Path $root $_) -Algorithm SHA256).Hash })
# Hard gate after #85: every fixture compiles its exact driver sources before any native window.
$preflightOut = Join-Path $buildRoot ('compile-preflight-' + $id + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$preflightLog = $preflightOut + '.log'
Set-Content -LiteralPath $preflightLog -Value ("COMPILE_PREFLIGHT_FIXTURE=" + $driver) -Encoding UTF8
$preflightArgs = [ordered]@{ CompileOnly = $true; ProductPath = $arguments.ProductPath; OutputDirectory = $preflightOut; BossPresentationFixtureSource = $driver; BossPresentationFixtureId = $id; RoutePlan = $arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflightArgs *>&1 | Tee-Object -FilePath $preflightLog -Append
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
$preview = @("-BossRoomEntry $id", "transport=descend:warp-elevator", "floorProgressionSwitches=(none)", "normal-room-combat=false", "characterAttack=unchanged") -join [Environment]::NewLine
$previewFile = [IO.Path]::GetTempFileName()
$traceFile = [IO.Path]::GetTempFileName()
$runnerError = $null
$precheckText = $null
try {
    [IO.File]::WriteAllText($previewFile, $preview, [Text.UTF8Encoding]::new($false))
    if ($LaunchGame) {
        $arguments.LaunchGame = $true
        $arguments.UserAuthorizedLive = $true
        $arguments.SaveProtectionWaived = $true
        $precheckText = (& (Join-Path $root 'tools/go_precheck.ps1') -Out $outFull -Candidate $arguments.ProductPath -Wrapper $PSCommandPath -FileSha $fileSha -Argv @('-ProductPath','-Out','-Seconds','-TimeoutSeconds','-CameraView','-LaunchGame','-ObserveOnly','-RoutePlan','-Seed','-PinBossRoom','-HostSaveDirectory','-ClientSaveDirectory','-EmitArgvOnly','-MeasurePerformance') -ArgvPreviewFile $previewFile -Json | Out-String)
        if ($LASTEXITCODE -ne 0) { throw 'Precheck refused; no native launch.' }
    }
    try { & (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath $traceFile } catch { $runnerError = $_.Exception.Message }
} finally {
    if (Test-Path -LiteralPath $outFull -PathType Container) {
        $receipts = [ordered]@{}
        foreach ($role in @('A','B')) {
            $path = Join-Path (Join-Path $outFull $role) 'projectile-instance.json'
            if (Test-Path -LiteralPath $path) { $receipts[$role] = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
        }
        $transport = $LaunchGame -and -not $runnerError -and $receipts.Count -eq 2
        $presentation = $false
        if ($receipts.Count -eq 2 -and $receipts.A.roomEntry.room.dungeonSha -ne $receipts.B.roomEntry.room.dungeonSha) { $transport = $false }
        foreach ($receipt in $receipts.Values) {
            $entry = $receipt.roomEntry
            if ($null -eq $entry -or $receipt.test_id -ne $id -or $receipt.issue -ne [int]$config.issue -or
                $entry.targetFloor -ne [int]$config.targetFloor -or $entry.room.roomName -ne $config.expectedRoom.name -or
                $entry.room.bossGuid -ne $config.bossGuid -or $entry.transport.normalRoomsCleared -ne 0 -or
                $entry.transport.pinUsed -ne ($receipt.role -eq 'A') -or $entry.transport.forbidden -ne 'none' -or
                $entry.problem -ne '-' -or $receipt.fourLines.room -ne $true -or
                $receipt.fourLines.gather -ne $true -or $receipt.fourLines.introCardBar -ne $true) { $transport = $false }
        }
        if ($transport -and -not $ObserveOnly) {
            $transport = @($receipts.Values | Where-Object { $_.transportPassed -eq $true }).Count -eq 2
        }
        # The observer deliberately stays INCOMPLETE; only the independent cross-check may grant
        # presentationPassed. Keep productAcceptance/issueClosureEligible false in every case.
        $analysisPath = Join-Path $outFull 'presentation-analysis.json'
        $analysisError = $null
        try {
            & python (Join-Path $root 'tests/analyze_bulletking_receipts.py') --run-dir $outFull --json-out $analysisPath | Out-Null
        } catch { $analysisError = $_.Exception.Message }
        $analysis = if (Test-Path -LiteralPath $analysisPath) { Get-Content -LiteralPath $analysisPath -Raw | ConvertFrom-Json } else { $null }
        $presentation = $transport -and $null -eq $analysisError -and $null -ne $analysis -and $analysis.presentationPassed -eq $true -and @($analysis.problems).Count -eq 0
        $status = if ($runnerError) { 'INCOMPLETE(compile-or-runner-error)' } elseif (-not $LaunchGame) { 'COMPILE_OK_NOT_LAUNCHED' } elseif ($transport -and $presentation) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } elseif ($ObserveOnly) { 'INCOMPLETE(observe-only)' } elseif ($transport) { 'INCOMPLETE(native-presentation-review-required)' } else { 'INCOMPLETE(native-transport-or-runner)' }
        $result = [ordered]@{
            schema = 1; test_id = $id; issue = [int]$config.issue; status = $status
            transportPassed = $transport; presentationPassed = $presentation
            productSha256 = (Get-FileHash -LiteralPath $arguments.ProductPath -Algorithm SHA256).Hash
            launchRequested = [bool]$LaunchGame; observeOnly = [bool]$ObserveOnly
            transport = 'native-elevator-direct-boss-room'; normalRoomsCleared = 0
            characterAttack = 'unchanged #84 native attack'; receipts = $receipts
            runnerError = $(if ($runnerError) { $runnerError } elseif ($analysisError) { $analysisError } else { $null })
            analyzerStatus = $(if ($analysis) { $analysis.status } else { 'MISSING(analyzer)' })
            analyzerProblems = $(if ($analysis) { @($analysis.problems) } else { @('MISSING(analyzer)') })
            productAcceptance = $false; issueClosureEligible = $false
            precheckStatus = if ($precheckText) { ($precheckText | ConvertFrom-Json).status } else { $null }
            screenshotBoundary = 'fixture screenshots outside owned runtime are not presentation acceptance'
        }
        $json = $result | ConvertTo-Json -Depth 18
        [IO.File]::WriteAllText((Join-Path $outFull ($id + ".json")), $json, [Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText((Join-Path $outFull 'wrapper-result.json'), $json, [Text.UTF8Encoding]::new($false))
        if ($precheckText) { [IO.File]::WriteAllText((Join-Path $outFull 'go-precheck.json'), $precheckText, [Text.UTF8Encoding]::new($false)) }
        [IO.File]::WriteAllText((Join-Path $outFull 'argv-preview.txt'), $preview, [Text.UTF8Encoding]::new($false))
        Copy-Item -LiteralPath $traceFile -Destination (Join-Path $outFull ($id + ".trace.log"))
        $result | ConvertTo-Json -Depth 5
    }
    Remove-Item -LiteralPath $previewFile, $traceFile -Force -ErrorAction SilentlyContinue
}
if ($status -eq 'COMPILE_OK_NOT_LAUNCHED' -or $status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1


