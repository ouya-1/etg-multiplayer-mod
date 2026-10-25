#requires -Version 7.0
# #79 [Boss表现待核] 扳机双子 Trigger Twins：双体、两种单存活者与狂暴 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 驱动 tests/RealPlayBossPresentationTwinsCase.cs 在一个窗内跑完全部 selector：
#   twins-pair x1 + twins-smiley-enraged xRepeats + twins-shades-enraged xRepeats，
# 每个 sub-run 两端各写一份独立收据（<Out>/twins/twins-<case>-<n>-<role>.json）。
# 本文件只做三件事：绑定身份（候选 DLL SHA + 实例记录 SHA + argv）、调用既有 runner、
# 用 tests/analyze_twins_receipts.py 从原始数值复算收据。不改产品、不改夹具、不关票。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)：夹具/收据/入口本身不成立（arena 身份不符、prefab 未解析、收据缺失、无 python）；
#   FAIL_NATIVE：收据成立但判据不成立。
# 血量口径（#314）：上限 100、掉血不补；本用例不抬玩家血、不写 ETGM_FIXTURE_HEALTH。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 240,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 3,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 900,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [switch]$LaunchGame,
    [switch]$CompileOnly,
    [switch]$KeepEvidence
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'boss-presentation-twins'
$issue = 79
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Twins instance record is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationTwinsCase.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_twins_native.ps1') {
    throw 'Twins instance record is not admitted for this wrapper.'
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
if (Test-Path -LiteralPath $outRoot) { throw 'Output directory already exists; use a fresh one.' }
$launch = $LaunchGame -and -not $CompileOnly
# runner 要求 OutputDirectory 是不存在的新 build 子目录：目录由 runner 自己建，本 wrapper 只在 finally 里补建。
# runner 不转发自定义 argv，候选身份经环境变量（子进程继承）交给驱动写进收据。
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
$env:ETGM_CANDIDATE_SHA = $productSha
$env:ETGM_CANDIDATE_PATH = [IO.Path]::GetFullPath($ProductPath)
$result = [ordered]@{
    schema = 1; issue = $issue; testId = 'boss-presentation/twins-pair'; instance = $instance
    wrapper = 'tests/test_boss_presentation_twins_native.ps1'
    driver = 'tests/RealPlayBossPresentationTwinsCase.cs'
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    instanceRecordSha256 = $recordHash
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-BossPresentationCases', $Cases,
        '-BossPresentationRepeats', $Repeats.ToString(), '-CameraView', 'room',
        '-ProjectileObservation', $Observation) +
        $(if ($launch) { @('-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived') } else { @() })
    authorizationDelegated = [bool]$launch
    cameraView = 'room'; peers = 2
    launchRequested = $launch; compileOnly = [bool]$CompileOnly
    status = 'INCOMPLETE'; classification = $null; analyzer = $null; receipts = 0
    uncovered = @('enrage-audio(not-independently-isolated)','post-enrage-speed-on-client(indirect)')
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
        Seed = $Seed
    }
    if ($launch) {
        $runnerArgs.LaunchGame = $true
        $runnerArgs.UserAuthorizedLive = $true
        $runnerArgs.SaveProtectionWaived = $true
    }
    & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
    $runnerExit = $LASTEXITCODE
    $result.runnerExit = $runnerExit
    if ($launch -and -not $result.authorizationDelegated) { throw 'Live launch lost authorization delegation.' }
    if ($CompileOnly) {
        $fixture = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $fixture; exists = (Test-Path -LiteralPath $fixture) }
        # 编译判据只看 csc 产物；compile-only 下 runner 自身结果会因没有帧表被判拒绝，那不是编译失败。
        $result.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        $result.classification = if ($result.status -eq 'COMPILE_OK') { 'offline-only' } else { 'INVALID(compile)' }
        return
    }
    if ($runnerExit -ne 0) {
        $result.status = 'INVALID(runner-exit)'
        $result.classification = 'INVALID(runner-exit)'
        return
    }
    $selected = @('twins-pair','twins-smiley-enraged','twins-shades-enraged')
    if ($Cases -ne 'all') { $selected = @($Cases -split ',' | ForEach-Object { $_.Trim() }) }
    $missing = [Collections.Generic.List[string]]::new()
    $window = Join-Path $outRoot 'twins'
    foreach ($role in @('A','B')) {
        foreach ($case in $selected) {
            $times = if ($case -ceq 'twins-pair') { 1 } else { $Repeats }
            for ($n = 1; $n -le $times; $n++) {
                $path = Join-Path $outRoot ($role + "/twins/twins-" + $case + "-" + $n + "-" + $role + ".json")
                if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $missing.Add($path) } else { $result.receipts++ }
            }
        }
    }
    # Resolve a real executable path: `Get-Command python` can yield an ApplicationInfo whose
    # FullName is empty (t34), so `& $python.FullName ...` failed with "expression after '&'
    # ... was not valid" and the analyzer never ran although every receipt was PASS.
    $pythonPath = $null
    $python = Get-Command python -ErrorAction SilentlyContinue
    if ($null -ne $python) {
        if (-not [string]::IsNullOrEmpty($python.Source)) { $pythonPath = $python.Source }
        elseif (-not [string]::IsNullOrEmpty($python.Path)) { $pythonPath = $python.Path }
        elseif (-not [string]::IsNullOrEmpty($python.Definition)) { $pythonPath = $python.Definition }
    }
    if ($null -eq $pythonPath) {
        $bundled = 'C:\Users\17559\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe'
        if (Test-Path -LiteralPath $bundled) { $pythonPath = $bundled }
    }
    if ($null -eq $pythonPath) {
        $result.status = 'INVALID(no-python)'
        $result.classification = 'INVALID(no-python)'
        $result.missing = @($missing)
        return
    }
    # The analyzer pairs A and B receipts per case+repeat into ONE window, so gathering both
    # peer directories is required. Running it once per role reported "missing-peer:B" on every
    # case (t35) even though all four receipts were PASS.
    $analysis = Join-Path $outRoot 'twins-analysis.tsv'
    $paired = Join-Path $outRoot 'twins-paired'
    if (Test-Path -LiteralPath $paired) { Remove-Item -LiteralPath $paired -Recurse -Force }
    New-Item -ItemType Directory -Path $paired | Out-Null
    foreach ($role in @('A','B')) {
        $peerWindow = Join-Path $outRoot ($role + '/twins')
        if (Test-Path -LiteralPath $peerWindow) {
            foreach ($receipt in @(Get-ChildItem -LiteralPath $peerWindow -Filter 'twins-*.json' -File)) {
                Copy-Item -LiteralPath $receipt.FullName -Destination (Join-Path $paired $receipt.Name) -Force
            }
        }
    }
    & $pythonPath (Join-Path $PSScriptRoot 'analyze_twins_receipts.py') --root $paired --write
    $analyzerExit = $LASTEXITCODE
    $pairedAnalysis = Join-Path $paired 'twins-analysis.tsv'
    if (Test-Path -LiteralPath $pairedAnalysis) { Copy-Item -LiteralPath $pairedAnalysis -Destination $analysis -Force }
    Remove-Item -LiteralPath $paired -Recurse -Force
    $result.analyzer = [ordered]@{ exit = $analyzerExit; tsv = $analysis; inputs = 'A/twins+B/twins' }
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
    if ($launch -and -not $KeepEvidence -and (Test-Path -LiteralPath $outRoot)) {
        $before = (Get-ChildItem -LiteralPath $outRoot -Recurse -Force -File | Measure-Object Length -Sum).Sum
        $keep = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($name in @('wrapper-result.json','result.json','twins-analysis.tsv','process-finalization.json','network-result.json','source-hashes.json','formal-files-before.json','formal-files-after.json','experience-analysis-error.txt')) { [void]$keep.Add($name) }
        foreach ($file in @(Get-ChildItem -LiteralPath $outRoot -Recurse -Force -File)) {
            $rel = [IO.Path]::GetRelativePath($outRoot,$file.FullName).Replace('\','/')
            if ($keep.Contains($rel) -or $rel -match '^[AB]/(receipts|twins)/.+\.(json|tsv|txt)$' -or
                $rel -match '^[AB]/(player\.log|realplay\.log|done\.txt|frame-times-status\.json|frame-times\.tsv)$' -or
                $rel -eq 'inputs/projectile-instance.json') { continue }
            try { Remove-Item -LiteralPath $file.FullName -Force -ErrorAction Stop } catch { }
        }
        foreach ($dir in @(Get-ChildItem -LiteralPath $outRoot -Recurse -Force -Directory | Sort-Object { $_.FullName.Length } -Descending)) {
            if (@(Get-ChildItem -LiteralPath $dir.FullName -Force).Count -eq 0) { Remove-Item -LiteralPath $dir.FullName -Force }
        }
        $after = (Get-ChildItem -LiteralPath $outRoot -Recurse -Force -File | Measure-Object Length -Sum).Sum
        $result.cleanup = [ordered]@{ bytesBefore=$before; bytesAfter=$after; scope='receipts+analysis+logs+identity+frame tables; remove isolated runtime copies and caches' }
    }
    if (-not (Test-Path -LiteralPath $outRoot)) { New-Item -ItemType Directory -Path $outRoot | Out-Null }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
}
if ($result.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
if ($result.status -eq 'COMPILE_OK') { exit 0 }
exit 1
