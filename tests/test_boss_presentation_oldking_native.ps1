#requires -Version 7.0
# #78 [Boss表现待核] 旧王 Old King：独立资源绑定及整场表现 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 驱动 tests/RealPlayBossPresentationOldKing.cs 在窗内跑 Cases 选定的阶段、重复 Repeats 个周期，
# 每个周期每个 case 写一份独立收据（<role>/receipts/cycle-<n>/<case>.json；role 目录直接位于 -Out 下，
# 与 tests/RealPlayProbe.cs:103 的 runner 布局一致；analyzer 兼容 direct/native 两种）。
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
    [switch]$CompileOnly,
    # 诊断用：跳过窗后最小证据清理（默认按白名单保留收据/分析/日志/截图，删除大表与隔离运行副本）。
    [switch]$KeepEvidence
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
# C5-3：ValidateOnly 的收据写到系统临时 scratch，不创建、不写入真实 -Out（真实 out 必须留给窗口）。
$scratchOut = if ($ValidateOnly) {
    Join-Path ([IO.Path]::GetTempPath()) ('oldking-validate-' + [guid]::NewGuid().ToString('N'))
} else { $null }

# C5-6：窗后最小证据白名单。保留收据/分析/授权/小日志/截图，删除几百 MB 的帧表、相机表与隔离运行副本。
# 2026-10-24 w2 清理档 A：截图按 (role, phase) 只留 first/middle/last（24 张≈8.85MB）；canonical 只留 cycle1。
function Test-OldKingEvidenceKeep {
    param([string]$RelativePath, [Collections.Generic.HashSet[string]]$ScreenshotKeep)
    $rel = $RelativePath.Replace('\', '/')
    if ($rel -in @('wrapper-result.json', 'result.json', 'oldking-analysis.json', 'oldking-analysis.csv',
            'live-authorization.json', 'source-hashes.json', 'formal-files-before.json', 'formal-files-after.json',
            'process-finalization.json', 'network-result.json', 'capture-summary.json',
            'experience-analysis-error.txt')) { return $true }
    # 档 A：cycle2/3 的 projectile-instance-cycle*.json 与 receipts 冗余，只留 analyzer 要的 cycle1 canonical。
    if ($rel -match '^[AB]/projectile-instance\.json$') { return $true }
    if ($rel -match '^[AB]/receipts/.+\.json$') { return $true }
    # The shared experience analyzer consumes frame-times.tsv; the Old King performance slices
    # use oldking-frames.tsv. Retain both lightweight inputs and any analysis exception.
    if ($rel -match '^[AB]/(capture-profile\.json|frame-times-status\.json|frame-times\.tsv|oldking-frames\.tsv|player\.log|realplay\.log|done\.txt)$') { return $true }
    # experience/ 只保留小的派生化摘要；*-frame-gc.csv 等几十 MB 的原始表在窗后删除。
    if ($rel -match '^experience-[^/]+/[^/]+-(profile-windows|combat-parts|link-samples|combat-windows)\.csv$') { return $true }
    if ($null -ne $ScreenshotKeep -and $ScreenshotKeep.Contains($rel)) { return $true }
    if ($rel -eq 'inputs/projectile-instance.json') { return $true }
    return $false
}
function Invoke-OldKingEvidenceCleanup {
    param([string]$Root)
    [long]$bytesBefore = 0
    [long]$bytesAfter = 0
    $kept = 0
    $deleted = 0
    $errors = [Collections.Generic.List[string]]::new()
    $files = @(Get-ChildItem -LiteralPath $Root -Recurse -Force -File -ErrorAction SilentlyContinue)
    foreach ($file in $files) { $bytesBefore += $file.Length }
    # 档 A 规则 1/3：截图按 (role, phase) 只留 first/middle/last。
    $shotGroups = @{}
    foreach ($file in $files) {
        $rel = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\', '/')
        if ($rel -match '^([AB])/oldking-([^/]+)-([0-9]+)\.png$') {
            $key = $Matches[1] + '/' + $Matches[2]
            if (-not $shotGroups.ContainsKey($key)) { $shotGroups[$key] = [Collections.Generic.List[object]]::new() }
            $shotGroups[$key].Add([pscustomobject]@{ Frame = [int]$Matches[3]; Rel = $rel })
        }
    }
    $screenshotKeep = [Collections.Generic.HashSet[string]]::new()
    foreach ($key in $shotGroups.Keys) {
        $items = @($shotGroups[$key] | Sort-Object Frame)
        $count = @($items).Count
        $pickIndexes = [Collections.Generic.List[int]]::new()
        $pickIndexes.Add(0)
        if ($count -gt 1) {
            $pickIndexes.Add([int][Math]::Floor(($count - 1) / 2.0))
            $pickIndexes.Add($count - 1)
        }
        foreach ($index in @($pickIndexes | Select-Object -Unique)) {
            [void]$screenshotKeep.Add($items[$index].Rel)
        }
    }
    foreach ($file in $files) {
        $rel = [IO.Path]::GetRelativePath($Root, $file.FullName)
        if (Test-OldKingEvidenceKeep $rel -ScreenshotKeep $screenshotKeep) { $kept++; $bytesAfter += $file.Length; continue }
        try { Remove-Item -LiteralPath $file.FullName -Force -ErrorAction Stop; $deleted++ }
        catch { $errors.Add($rel + ': ' + $_.Exception.Message) }
    }
    foreach ($dir in @(Get-ChildItem -LiteralPath $Root -Recurse -Force -Directory -ErrorAction SilentlyContinue |
            Sort-Object { $_.FullName.Length } -Descending)) {
        try {
            if (@(Get-ChildItem -LiteralPath $dir.FullName -Force -ErrorAction SilentlyContinue).Count -eq 0) {
                Remove-Item -LiteralPath $dir.FullName -Force -ErrorAction Stop
            }
        } catch { $errors.Add([IO.Path]::GetRelativePath($Root, $dir.FullName) + ': ' + $_.Exception.Message) }
    }
    return [ordered]@{
        whitelist = 'result.json+wrapper-result.json+analysis{json,csv}+<role>/{receipts/**,projectile-instance.json(cycle1 only),capture-profile.json,frame-times-status.json,frame-times.tsv,oldking-frames.tsv,player.log,done.txt,oldking-*.png(first/middle/last per role+phase)}+experience-analysis-error.txt+activation/hash receipts+inputs/projectile-instance.json'
        bytesBefore = $bytesBefore; bytesAfter = $bytesAfter; filesKept = $kept; filesDeleted = $deleted
        errors = @($errors)
    }
}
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
    # C5-4：authorizationFlags 与 ValidateOnly 同源，运行时 wrapper-result.json 也带三旗布尔值。
    $result.authorizationFlags = [ordered]@{
        LaunchGame = [bool]$runnerArgs.LaunchGame
        UserAuthorizedLive = [bool]$runnerArgs.UserAuthorizedLive
        SaveProtectionWaived = [bool]$runnerArgs.SaveProtectionWaived
    }
    $result.authorizationDelegated = [bool]($launch -and $runnerArgs.LaunchGame -and
        $runnerArgs.UserAuthorizedLive -and $runnerArgs.SaveProtectionWaived)
    if ($ValidateOnly) {
        # 走到这里说明路径解析、实例记录校验、argv 与 runner splat 都已组装完毕；这里才允许离线退出。
        if ($launch -and -not $result.authorizationDelegated) {
            throw 'Live window was assembled without the three authorization flags.'
        }
        $result.runnerArgKeys = @($runnerArgs.Keys | Sort-Object)
        $result.scratchOut = $scratchOut
        $result.status = 'VALIDATION_OK'
        $result.classification = 'offline-only'
        # stdout 回执给离线门直接抓取；finally 再写同一份到 scratch，真实 -Out 不会被创建。
        $result | ConvertTo-Json -Depth 8
        return
    }
    # runner 在 FAIL 时会 throw（tests/run_real_play_probe.ps1:1537），捕获后仍要留下 wrapper 收据，
    # 不能像 w1 那样只留一个 INCOMPLETE。
    $runnerExit = $null
    try {
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $runnerExit = $LASTEXITCODE
    }
    catch {
        $result.runnerError = $_.Exception.Message
        $runnerExit = -1
    }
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
        # 留下 runner 自己的失败串，避免 w1 那种只有一个 INCOMPLETE 的读法。
        $runnerResultPath = Join-Path $outRoot 'result.json'
        if (Test-Path -LiteralPath $runnerResultPath -PathType Leaf) {
            try {
                $runnerResult = Get-Content -LiteralPath $runnerResultPath -Raw | ConvertFrom-Json
                $result.runnerResult = [ordered]@{
                    status = $runnerResult.status; failure = $runnerResult.failure; launched = $runnerResult.launched
                }
            } catch { $result.runnerResult = [ordered]@{ unreadable = $_.Exception.Message } }
        }
        $result.status = 'INVALID(runner-exit)'
        $result.classification = 'INVALID(runner-exit)'
        return
    }
    $missing = [Collections.Generic.List[string]]::new()
    foreach ($role in @('A', 'B')) {
        for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
            foreach ($case in @('n1', 'n2', 'n4', 'n5')) {
                if ($Cases -ne 'all' -and ($Cases -split ',') -cnotcontains $case) { continue }
                $path = Join-Path $outRoot "$role/receipts/cycle-$cycle/$case.json"
                if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $missing.Add($path) }
                else { $result.receipts++ }
            }
        }
        $canonical = Join-Path $outRoot "$role/projectile-instance.json"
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
    if (Test-Path -LiteralPath $json -PathType Leaf) {
        try {
            $analysis = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
            $result.analyzer.status = $analysis.status; $result.analyzer.receipts = $analysis.receipts
            $result.analyzer.failed = $analysis.failed; $result.analyzer.uncovered = $analysis.uncovered
        } catch { $result.analyzer.unreadable = $_.Exception.Message }
    }
    $result.missing = @($missing)
    # analyzer 退出码：0=PASS_OFFLINE、1=FAIL_NATIVE、2=INVALID（收据/证据本身不成立）。
    if ($missing.Count -gt 0) {
        $result.status = 'INVALID(missing-receipts)'
        $result.classification = 'INVALID(missing-receipts)'
    } elseif ($analyzerExit -eq 1) {
        $result.status = 'FAIL_NATIVE'
        $result.classification = 'FAIL_NATIVE'
    } elseif ($analyzerExit -ne 0) {
        $result.status = 'INVALID(analysis)'
        $result.classification = 'INVALID(analysis)'
    } else {
        $result.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
        $result.classification = $null
    }
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    # C5-6：真实窗口跑完后先按白名单清掉大体积证据，再写 wrapper 收据。ValidateOnly/CompileOnly 不清理。
    if (-not $ValidateOnly -and -not $CompileOnly -and $launch -and -not $KeepEvidence -and
        (Test-Path -LiteralPath $outRoot)) {
        try { $result.cleanup = Invoke-OldKingEvidenceCleanup -Root $outRoot }
        catch { $result.cleanup = [ordered]@{ error = $_.Exception.Message } }
    }
    $writeRoot = if ($scratchOut) { $scratchOut } else { $outRoot }
    if (-not (Test-Path -LiteralPath $writeRoot)) { New-Item -ItemType Directory -Path $writeRoot -Force | Out-Null }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $writeRoot 'wrapper-result.json') -Encoding utf8NoBOM
}
if ($result.status -in @('NATIVE_OBSERVED_REVIEW_REQUIRED', 'COMPILE_OK', 'VALIDATION_OK')) { exit 0 }
exit 1
