#requires -Version 7.0
# #78 [Boss表现待核] 旧王 Old King：独立资源绑定及整场表现 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 驱动 tests/RealPlayBossPresentationOldKing.cs 在窗内跑 Cases 选定的阶段、重复 Repeats 个周期，
# 每个周期每个 case 写一份独立收据（native/<role>/receipts/cycle-<n>/<case>.json）。
# 本文件只做三件事：绑定身份（候选 DLL SHA + 实例记录 SHA + argv）、调用既有 runner、
# 用 tests/analyze_old_king.py 离线复算收据。不改产品、不改夹具、不关票。
#
# 产品窗三旗（#78 a3）：本文件在 runner splat 处显式委派 LaunchGame/UserAuthorizedLive/
# SaveProtectionWaived，并在 argv 里保留三旗字面量。缺 UserAuthorizedLive/SaveProtectionWaived
# 会被 ProbeAuthorizedLive.ps1:5-9 挡回 NATIVE_STORAGE_ISOLATION_UNVERIFIED。
# 离线门：-ValidateOnly 走到参数组装与路径解析之后才退出，输出 authorizationDelegated。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)：夹具/收据/入口本身不成立（例如 arena 身份不符、prefab 未找到、收据缺失）；
#   FAIL_NATIVE：收据成立但判据不成立。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 90,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 3,
    # 两套轴：Performance（默认，只要求轻量表）与 Motion（诊断轴，驱动会把 measurement 标成 Motion）。
    # runner 的 -ProjectileObservation 校验里 boss-presentation-old-king 已入 allowlist。
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 480,
    [switch]$LaunchGame,
    [switch]$ValidateOnly,
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'boss-presentation-old-king'
$issue = 78
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Old King instance record is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationOldKing.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_oldking_native.ps1') {
    throw 'Old King instance record is not admitted for this wrapper.'
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$productSha = (Get-FileHash -LiteralPath $ProductPath).Hash
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (-not $ValidateOnly -and (Test-Path -LiteralPath $outRoot)) { throw 'Output directory already exists; use a fresh one.' }
if ($ValidateOnly -and $CompileOnly) { throw 'Choose at most one of -ValidateOnly or -CompileOnly.' }
# ValidateOnly 不调用 runner，但 $launch 仍按真实窗口计算：gate 用 -LaunchGame 验证三旗委派。
$launch = $LaunchGame -and -not $CompileOnly
# 这里不能预建 $outRoot：tests/run_real_play_probe.ps1:321-322 要求 OutputDirectory 是不存在的新 build
# 子目录。目录由 runner 自己建；本 wrapper 只在 finally 里保证它存在后再写结果。
# 收据的候选身份：runner 不转发自定义 argv，因此用环境变量（子进程继承）把候选 SHA/路径交给驱动。
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
$env:ETGM_CANDIDATE_SHA = $productSha
$env:ETGM_CANDIDATE_PATH = [IO.Path]::GetFullPath($ProductPath)
$result = [ordered]@{
    schema = 1; issue = $issue; testId = 'boss-presentation/old-king-abbey'; instance = $instance
    wrapper = 'tests/test_boss_presentation_oldking_native.ps1'
    driver = 'tests/RealPlayBossPresentationOldKing.cs'
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    instanceRecordSha256 = $recordHash
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-BossPresentationCases', $Cases,
        '-BossPresentationRepeats', $Repeats.ToString(), '-CameraView', 'room',
        '-ProjectileObservation', $Observation) +
        $(if ($launch) { @('-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived') } else { @() })
    launchRequested = $launch; compileOnly = [bool]$CompileOnly; validateOnly = [bool]$ValidateOnly
    authorizationDelegated = $false
    status = 'INCOMPLETE'; classification = $null; analyzer = $null; receipts = 0
    out = $outRoot
}
try {
    $runnerArgs = @{
        ProductPath = [IO.Path]::GetFullPath($ProductPath)
        OutputDirectory = $outRoot
        ProjectileInstance = $instance
        ProjectileInstanceArena = $true
        ProjectileSeconds = $Seconds
        BossPresentationCases = $Cases
        BossPresentationRepeats = $Repeats
        CameraView = 'room'
        ProbeProfile = if ($Observation -eq 'Motion') { 'Motion' } else { 'Performance' }
        ProjectileObservation = $Observation
        TimeoutSeconds = $TimeoutSeconds
    }
    # 三旗显式委派：与 argv 里的 -LaunchGame/-UserAuthorizedLive/-SaveProtectionWaived 字面量一一对应。
    # 缺 UserAuthorizedLive/SaveProtectionWaived 会撞 ProbeRunRules.ps1:5-14 的 NATIVE_STORAGE_ISOLATION_UNVERIFIED。
    if ($launch) {
        $runnerArgs.LaunchGame = $true
        $runnerArgs.UserAuthorizedLive = $true
        $runnerArgs.SaveProtectionWaived = $true
    }
    if ($ValidateOnly) {
        # 走到这里说明路径解析、实例记录校验、argv 与 runner splat 都已组装完毕；这里才允许离线退出。
        if ($launch -and -not ($runnerArgs.LaunchGame -eq $true -and $runnerArgs.UserAuthorizedLive -eq $true -and
                $runnerArgs.SaveProtectionWaived -eq $true)) {
            throw 'Live window was assembled without the three authorization flags.'
        }
        $result.runnerArgKeys = @($runnerArgs.Keys | Sort-Object)
        $result.authorizationFlags = [ordered]@{
            LaunchGame = [bool]$runnerArgs.LaunchGame
            UserAuthorizedLive = [bool]$runnerArgs.UserAuthorizedLive
            SaveProtectionWaived = [bool]$runnerArgs.SaveProtectionWaived
        }
        $result.authorizationDelegated = [bool]($launch -and $runnerArgs.LaunchGame -and
            $runnerArgs.UserAuthorizedLive -and $runnerArgs.SaveProtectionWaived)
        $result.status = 'VALIDATION_OK'
        $result.classification = 'offline-only'
        return
    }
    $result.authorizationDelegated = [bool]$launch
    & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
    $runnerExit = $LASTEXITCODE
    $result.runnerExit = $runnerExit
    if ($CompileOnly) {
        $fixture = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $fixture; exists = (Test-Path -LiteralPath $fixture) }
        # 编译判据只看 csc 产物：csc 失败不会留下 RealPlayProbe.dll。runner 在 compile-only 下仍会因
        # 「没有帧表/没有捕获收据」把自身结果判成拒绝，那不是编译失败，不能覆盖这里的判据。
        $result.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        $result.classification = if ($result.status -eq 'COMPILE_OK') { 'offline-only' } else { 'INVALID(compile)' }
        return
    }
    if ($runnerExit -ne 0) {
        $result.status = 'INVALID(runner-exit)'
        $result.classification = 'INVALID(runner-exit)'
        return
    }
    $missing = [Collections.Generic.List[string]]::new()
    foreach ($role in @('A', 'B')) {
        for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
            foreach ($case in @('n1', 'n2', 'n4', 'n5')) {
                if ($Cases -ne 'all' -and ($Cases -split ',') -cnotcontains $case) { continue }
                $path = Join-Path $outRoot "native/$role/receipts/cycle-$cycle/$case.json"
                if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $missing.Add($path) }
                else { $result.receipts++ }
            }
        }
        $canonical = Join-Path $outRoot "native/$role/projectile-instance.json"
        if (-not (Test-Path -LiteralPath $canonical -PathType Leaf)) { $missing.Add($canonical) }
    }
    $csv = Join-Path $outRoot 'oldking-analysis.csv'
    $json = Join-Path $outRoot 'oldking-analysis.json'
    $python = Get-Command python -ErrorAction SilentlyContinue
    if ($null -eq $python) {
        $result.status = 'INVALID(no-python)'
        $result.classification = 'INVALID(no-python)'
        $result.missing = @($missing)
        return
    }
    & $python.Source (Join-Path $PSScriptRoot 'analyze_old_king.py') $outRoot --csv $csv --json $json
    $analyzerExit = $LASTEXITCODE
    $result.analyzer = [ordered]@{ exit = $analyzerExit; csv = $csv; json = $json }
    $result.missing = @($missing)
    if ($missing.Count -gt 0 -or $analyzerExit -ne 0) {
        $result.status = if ($analyzerExit -ne 0) { 'FAIL_NATIVE' } else { 'INVALID(missing-receipts)' }
        $result.classification = if ($analyzerExit -ne 0) { 'FAIL_NATIVE' } else { 'INVALID(missing-receipts)' }
    } else {
        $result.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
        $result.classification = $null
    }
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    if (-not (Test-Path -LiteralPath $outRoot)) { New-Item -ItemType Directory -Path $outRoot | Out-Null }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
}
if ($result.status -in @('NATIVE_OBSERVED_REVIEW_REQUIRED', 'COMPILE_OK', 'VALIDATION_OK')) { exit 0 }
exit 1
