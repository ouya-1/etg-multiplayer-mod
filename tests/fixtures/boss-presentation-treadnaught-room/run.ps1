#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(30,1800)][int]$Seconds = 600,
    [ValidateRange(120,2400)][int]$TimeoutSeconds = 1200,
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [switch]$LaunchGame, [switch]$ObserveOnly,
    [ValidateRange(0,2147483647)][int]$Seed = 0,
    [switch]$BossPresentationFixturePinBossRoom,
    [string]$RoutePlan = ''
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
    BossPresentationFixturePinBossRoom = [bool]$config.pinBossRoom
    RoutePlan = $(if ($RoutePlan) { [IO.Path]::GetFullPath($RoutePlan) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'route.json') -PathType Leaf) { (Join-Path $PSScriptRoot 'route.json') } else { '' })
    CameraView = $CameraView
    RoleCount = 2
    # Contract: tests/run_real_play_probe.ps1:222 requires boss-room-entry FloorCount exactly 2.
    # Never bind this to targetFloor; floor-1 bosses would fail ValidateRange(2,5).
    FloorCount = 2
    FreshHost = $false   # host save isolation is explicit; no silent switch
    TimeoutSeconds = $TimeoutSeconds
}
if ($Seed -gt 0 -and [int]$config.seed -ne $Seed) { throw 'Seed argument contradicts fixture.json.' }
if ($BossPresentationFixturePinBossRoom -and -not [bool]$config.pinBossRoom) { throw 'Pin switch contradicts fixture.json.' }
if ($null -ne $config.PSObject.Properties['postKillHoldSeconds']) {
    $postKillHold = [int]$config.postKillHoldSeconds
    if ($postKillHold -lt 1 -or $postKillHold -gt 120) { throw 'INVALID(fixture:post-kill-hold-invalid)' }
    $arguments.BossPresentationFixturePostKillHoldSeconds = $postKillHold
}
if ($null -ne $config.PSObject.Properties['seed'] -and [int]$config.seed -gt 0) { $arguments.Seed = [int]$config.seed }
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
        $precheckArgv = @('-ProductPath','-Out','-Seconds','-TimeoutSeconds','-CameraView','-LaunchGame','-ObserveOnly','-RoutePlan')
        if ([int]$config.seed -gt 0) { $precheckArgv += '-Seed' }
        if ([bool]$config.pinBossRoom) { $precheckArgv += '-BossPresentationFixturePinBossRoom' }
        $precheckText = (& (Join-Path $root 'tools/go_precheck.ps1') -Out $outFull -Candidate $arguments.ProductPath -Wrapper $PSCommandPath -FileSha $fileSha -Argv $precheckArgv -ArgvPreviewFile $previewFile -Json | Out-String)
        if ($LASTEXITCODE -ne 0) { throw 'Precheck refused; no native launch.' }
    }
    try { & (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath $traceFile } catch { $runnerError = $_.Exception.Message }
# #88: presentation 只能由**观测字段**判定。旧判据要求 observation.status 等于 PASS，
# 而只读观察器的契约就是永不写 PASS（`INCOMPLETE(read-only-sample-only)`）⇒ 无论窗口多完整，
# presentation 恒为 false。这与 #80 gull 的 `Test-GullFieldObserved` 是同一类包装缺陷。
# 判据（本票矩阵）：N1/N2/N4/N5 必须是实测行；N3 在本票**没有原生来源**（票面 line 27 保持 U），
# 因此允许 `unobserved(phase-absent:no-independent-transition-confirmed)`，其它 unobserved 一律拒绝。
function Get-TreadnaughtRowBlock($receipt) {
    if ($null -eq $receipt) { return $null }
    if ($null -ne $receipt.PSObject.Properties['roomEntry'] -and $null -ne $receipt.roomEntry) {
        return $receipt.roomEntry.observation
    }
    if ($null -ne $receipt.PSObject.Properties['observation']) { return $receipt.observation }
    return $null
}
function Test-TreadnaughtFieldObserved($receipt) {
    $block = Get-TreadnaughtRowBlock $receipt
    if ($null -eq $block) { return $false }
    foreach ($name in @('N1', 'N2', 'N4', 'N5')) {
        $text = [string]$block.PSObject.Properties[$name].Value
        if ([string]::IsNullOrWhiteSpace($text)) { return $false }
        if (-not $text.StartsWith('observed(')) { return $false }
        if ($text.Contains('field-missing:') -or $text.Contains('unobserved(phase-absent:')) { return $false }
    }
    $n3 = [string]$block.PSObject.Properties['N3'].Value
    if ([string]::IsNullOrWhiteSpace($n3)) { return $false }
    if (-not ($n3.StartsWith('observed(') -or
        $n3.StartsWith('unobserved(phase-absent:no-independent-transition-confirmed)'))) { return $false }
    # t2/t3：客机 N5 曾用 `replica=seen=1 retired=0` 同时掩盖两件不同的事——
    # 「副本早已被产品回收」和「绑定退回了房敌人表」。正确判据不是「最后一个采样还绑着副本」
    # （副本被回收本来就该解绑），而是**自洽**：
    #   * 说见过副本（seen=1）却报 retired=0 ⇒ 副本要么还在（则绑定必须是副本），要么已走（则 retired 必须为 1）；
    #   * 说 retired=1 ⇒ 这一轮必须真的见过副本，且当前绑定不得仍是副本。
    # 主机行不适用（结构性 host-role）。
    $n5 = [string]$block.PSObject.Properties['N5'].Value
    if ($n5.Contains('bind=not-applicable(host-role)') -or $n5.Contains('replica=not-applicable(host-role)')) { return $true }
    if ($n5.Contains('replica=') -and -not $n5.Contains('replica=not-applicable')) {
        $seen = $n5.Contains('replica=seen=1')
        $retired = $n5.Contains('retired=1')
        $boundToReplica = $n5.Contains('bind=table(') -or $n5.Contains('bind=replica-object(')
        if ($seen -and -not $retired -and -not $boundToReplica) { return $false }
        if ($retired -and -not $seen) { return $false }
        if ($retired -and $boundToReplica) { return $false }
    }
    return $true
}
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
        # 显式取 A/B：OrderedDictionary 的 Keys 在 ConvertFrom-Json 的 PSTypeName 包装下
        # 不保证能按名索引（本机 pwsh 7.6.5 实测 $receipts[$role] 取到 null）。
        foreach ($role in @('A','B')) {
            if (-not $receipts.Contains($role)) { $transport = $false; continue }
            $receipt = $receipts.$role
            $entry = $receipt.roomEntry
            # FullSerializer emits the second fourLines occurrence as {"$ref":...}; fall back
            # to the receipt-level copy before judging, otherwise every pin window looks false.
            $four = if ($null -ne $entry) { $entry.fourLines } else { $null }
            if ($null -eq $four -or $null -eq $four.room) { $four = $receipt.fourLines }
            if ($null -eq $entry -or $receipt.test_id -ne $id -or $receipt.issue -ne [int]$config.issue -or
                $entry.transport.floorAfter -ne [int]$config.targetFloor -or $entry.room.roomName -ne $config.expectedRoom.name -or
                $entry.room.bossGuid -ne $config.bossGuid -or $entry.transport.normalRoomsCleared -ne 0 -or
                # #88 t1：pin 是**主机权威**。共享夹具对客机明写 `pinAuthority=client(n/a)`、
                # pinUsed=false（选房由主机完成，GO-77b3 实测 A=4 / B=0），所以「两端都必须
                # pinUsed == pinBossRoom」这条判据本身就把每一个客机窗判红，与产品无关。
                # 正确契约：主机必须真的用了 pin；客机只要求 pinAuthority 是 client(n/a)。
                ($role -eq 'A' -and $entry.transport.pinUsed -ne [bool]$config.pinBossRoom) -or
                ($role -ne 'A' -and ([string]$entry.transport.pinAuthority) -ne 'client(n/a)') -or
                $entry.transport.forbidden -ne 'none' -or
                $entry.problem -ne '-' -or $four.room -ne $true -or
                $four.gather -ne $true -or $four.introCardBar -ne $true) { $transport = $false }
        }
        if ($transport -and -not $ObserveOnly) {
            $transport = @($receipts.Values | Where-Object { $_.transportPassed -eq $true }).Count -eq 2
        }
        $presentation = $transport -and @($receipts.Values | Where-Object { Test-TreadnaughtFieldObserved $_ }).Count -eq 2
        $status = if ($runnerError) { 'INCOMPLETE(compile-or-runner-error)' } elseif (-not $LaunchGame) { 'COMPILE_OK_NOT_LAUNCHED' } elseif ($transport -and $presentation) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } elseif ($ObserveOnly) { 'INCOMPLETE(observe-only)' } elseif ($transport) { 'INCOMPLETE(native-presentation-not-implemented)' } else { 'INCOMPLETE(native-transport-or-runner)' }
        $result = [ordered]@{
            schema = 1; test_id = $id; issue = [int]$config.issue; status = $status
            transportPassed = $transport; presentationPassed = $presentation
            productSha256 = (Get-FileHash -LiteralPath $arguments.ProductPath -Algorithm SHA256).Hash
            launchRequested = [bool]$LaunchGame; observeOnly = [bool]$ObserveOnly
            transport = 'native-elevator-direct-boss-room'; normalRoomsCleared = 0
            characterAttack = 'unchanged #84 native attack'; receipts = $receipts
            seed = [int]$config.seed; pinBossRoom = [bool]$config.pinBossRoom
            runnerError = $runnerError; productAcceptance = $false; issueClosureEligible = $false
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


