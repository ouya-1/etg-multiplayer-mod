#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(30,1800)][int]$Seconds = 600,
    [ValidateRange(120,2400)][int]$TimeoutSeconds = 1200,
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [switch]$LaunchGame, [switch]$ObserveOnly,
    [string]$RoutePlan = '',
    [string]$HostSaveDirectory = '',
    [string]$ClientSaveDirectory = ''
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
if ($null -ne $config.PSObject.Properties['seed'] -and [int]$config.seed -gt 0) { $arguments.Seed = [int]$config.seed }
if ($null -ne $config.PSObject.Properties['postKillHoldSeconds']) {
    $postKillHold = [int]$config.postKillHoldSeconds
    if ($postKillHold -lt 1 -or $postKillHold -gt 120) { throw 'INVALID(fixture:post-kill-hold-invalid)' }
    $arguments.BossPresentationFixturePostKillHoldSeconds = $postKillHold
}
if (-not [string]::IsNullOrWhiteSpace($HostSaveDirectory)) { $arguments.HostSaveDirectory = [IO.Path]::GetFullPath($HostSaveDirectory) }
if (-not [string]::IsNullOrWhiteSpace($ClientSaveDirectory)) { $arguments.ClientSaveDirectory = [IO.Path]::GetFullPath($ClientSaveDirectory) }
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
function Get-DragunRowBlock($receipt) {
    if ($null -eq $receipt) { return $null }
    if ($null -ne $receipt.PSObject.Properties['roomEntry'] -and $null -ne $receipt.roomEntry) {
        return $receipt.roomEntry.observation
    }
    if ($null -ne $receipt.PSObject.Properties['observation']) { return $receipt.observation }
    return $null
}
# 判在字段上，不判 status：观察器的 status 写死为 `INCOMPLETE(... need per-cell judgment)`，
# 任何真实窗都不等于 PASS（#88/#89 同一缺陷，会把每个好窗判红）。判据对齐
# DragunObservationSummary.WindowVerdict 的 RequiredPhases（tests/RealPlayBossPresentationDragun.cs 的
# `RequiredPhases = { 1, 2, 3, 4 }`）：N1..N4 必须存在且每个字段都是实测值；N5（退场）允许
# `unobserved(phase-absent)` —— 观察窗可以在 Boss 退休前结束，但不能用它冒充已观察。
function Test-DragunFieldObserved($receipt, [string]$role) {
    $block = Get-DragunRowBlock $receipt
    if ($null -eq $block) { return $false }
    $status = [string]$block.PSObject.Properties['status'].Value
    if ($status -eq 'INCOMPLETE(input-missing)') { return $false }
    if ($status -eq 'INCOMPLETE(role-unknown)') { return $false }
    # 观察器自己按端裁剪字段清单并发布一行 WindowVerdict；包装只读这一行，不在 PowerShell 里
    # 重新实现一遍判据（两处判据必然漂移）。主机与客机的字段清单不同（各 29 / 17 项），
    # 用同一套字段名判两端会把客机每个窗都判红。
    $verdict = [string]$block.PSObject.Properties['notes2'].Value
    if ([string]::IsNullOrWhiteSpace($verdict)) { return $false }
    $wantRole = if ($role -eq 'B') { 'role=B' } else { 'role=A' }
    if (-not $verdict.StartsWith($wantRole + ' ')) { return $false }
    if (-not $verdict.Contains('verdict=PASS')) { return $false }
    if (-not $verdict.Contains('inputMissing=0')) { return $false }
    # 两端各自的字段清单必须与分母同时出现：少一项则 arithmetic 会露出来。
    $fields = if ($role -eq 'B') { 'fields=17' } else { 'fields=29' }
    if (-not $verdict.Contains($fields + ' ')) { return $false }
    # N5 允许 phase-absent（窗可在 Boss 退休前结束），但必须明示，不能缺失。
    if (-not ($verdict.Contains('n5=observed') -or $verdict.Contains('n5=phase-absent:5'))) { return $false }
    foreach ($name in @('N1', 'N2', 'N3', 'N4')) {
        $text = [string]$block.PSObject.Properties[$name].Value
        if ([string]::IsNullOrWhiteSpace($text)) { return $false }
        if ($text.StartsWith('unobserved(')) { return $false }
        if ($text.Contains('input-missing:')) { return $false }
    }
    $n5 = [string]$block.PSObject.Properties['N5'].Value
    if ([string]::IsNullOrWhiteSpace($n5)) { return $false }
    if ($n5.Contains('input-missing:')) { return $false }
    return $true
}
try {
    [IO.File]::WriteAllText($previewFile, $preview, [Text.UTF8Encoding]::new($false))
    if ($LaunchGame) {
        $arguments.LaunchGame = $true
        $arguments.UserAuthorizedLive = $true
        $arguments.SaveProtectionWaived = $true
        $precheckText = (& (Join-Path $root 'tools/go_precheck.ps1') -Out $outFull -Candidate $arguments.ProductPath -Wrapper $PSCommandPath -FileSha $fileSha -Argv @('-ProductPath','-Out','-Seconds','-TimeoutSeconds','-CameraView','-LaunchGame','-ObserveOnly','-RoutePlan','-HostSaveDirectory','-ClientSaveDirectory') -ArgvPreviewFile $previewFile -Json | Out-String)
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
        # 显式取 A/B：OrderedDictionary 在 ConvertFrom-Json 的 PSTypeName 包装下不保证按名索引
        # （本机 pwsh 7.6.5 实测 $receipts[$role] 取到 null）。
        foreach ($role in @('A','B')) {
            if (-not $receipts.Contains($role)) { $transport = $false; continue }
            $receipt = $receipts.$role
            $entry = $receipt.roomEntry
            # FullSerializer 把同一字典的第二次出现写成 {"$ref":"1"}；不回退到回执级完整副本，
            # 每个 pin 窗都会被判 false（#80/#88/#89 同一缺陷）。
            $four = if ($null -ne $entry) { $entry.fourLines } else { $null }
            if ($null -eq $four -or $null -eq $four.PSObject.Properties['room'] -or $null -eq $four.room) { $four = $receipt.fourLines }
            if ($null -eq $entry -or $receipt.test_id -ne $id -or $receipt.issue -ne [int]$config.issue -or
                $entry.transport.floorAfter -ne [int]$config.targetFloor -or $entry.room.roomName -ne $config.expectedRoom.name -or
                $entry.room.bossGuid -ne $config.bossGuid -or $entry.transport.normalRoomsCleared -ne 0 -or
                # pin 是**主机权威**：共享夹具对客机明写 `pinAuthority=client(n/a)`、pinUsed=false
                # （选房由主机完成）。旧判据「两端 pinUsed 都必须等于 pinBossRoom」会把每一个客机窗判红，
                # 与产品无关；本票 pinBossRoom=true，主机侧仍是硬判据。
                ($role -eq 'A' -and $entry.transport.pinUsed -ne [bool]$config.pinBossRoom) -or
                # 客机只能报 client(n/a)；真正要拒绝的只有「客机声称自己是 host」。
                ($role -ne 'A' -and ([string]$entry.transport.pinAuthority) -eq 'host') -or
                $entry.transport.forbidden -ne 'none' -or
                $entry.problem -ne '-' -or $four.room -ne $true -or
                $four.gather -ne $true -or $four.introCardBar -ne $true) { $transport = $false }
        }
        if ($transport -and -not $ObserveOnly) {
            $transport = @($receipts.Values | Where-Object { $_.transportPassed -eq $true }).Count -eq 2
        }
        # 两端都要过：主机与客机各判自己的清单，缺任一端都不算表现通过。
        $presentation = $transport -and (Test-DragunFieldObserved $receipts.A 'A') -and (Test-DragunFieldObserved $receipts.B 'B')
        $status = if ($runnerError) { 'INCOMPLETE(compile-or-runner-error)' } elseif (-not $LaunchGame) { 'COMPILE_OK_NOT_LAUNCHED' } elseif ($transport -and $presentation) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } elseif ($ObserveOnly) { 'INCOMPLETE(observe-only)' } elseif ($transport) { 'INCOMPLETE(native-presentation-not-implemented)' } else { 'INCOMPLETE(native-transport-or-runner)' }
        $result = [ordered]@{
            schema = 1; test_id = $id; issue = [int]$config.issue; status = $status
            transportPassed = $transport; presentationPassed = $presentation
            productSha256 = (Get-FileHash -LiteralPath $arguments.ProductPath -Algorithm SHA256).Hash
            launchRequested = [bool]$LaunchGame; observeOnly = [bool]$ObserveOnly
            transport = 'native-elevator-direct-boss-room'; normalRoomsCleared = 0
            characterAttack = 'unchanged #84 native attack'; receipts = $receipts
            runnerError = $runnerError; productAcceptance = $false; issueClosureEligible = $false
            precheckStatus = if ($precheckText) { ($precheckText | ConvertFrom-Json).status } else { $null }
            saveIsolation = if (-not [string]::IsNullOrWhiteSpace($HostSaveDirectory) -or -not [string]::IsNullOrWhiteSpace($ClientSaveDirectory)) { 'explicit-dirs' } else { 'runner-default(no-explicit-dirs)' }
            pinUsed = if ($receipts.Count -eq 2 -and $null -ne $receipts.A.roomEntry) { [bool]$receipts.A.roomEntry.transport.pinUsed } else { 'unobserved(no-receipts)' }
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


