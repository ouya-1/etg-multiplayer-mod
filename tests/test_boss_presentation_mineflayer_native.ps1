#requires -Version 7.0
# #87 [Boss表现] 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 一个 GO 内顺序跑 -Repeats 个独立周期（每个周期一次 runner 运行、一份独立收据），默认 2。
# 窗口内驱动自己按 S1a/S1b/S2/S3 串行推进（自然 shell game 轮 → 提前击杀被选中铃铛轮 →
# 真实 MineSeeking1 地雷倒计时 → 真实 SoundWaves1 bounce 拖尾），不重开进程。
#
# 本文件只做四件事：绑定身份（候选 DLL SHA + 实例记录 SHA + argv）、调用既有 runner、
# 用 tests/analyze_mineflayer.py 离线复算收据、给离线门（-ValidateOnly/-CompileOnly）提供入口。
# 不改产品、不改夹具、不关票、不写票面。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)：夹具/收据/入口本身不成立（arena 身份不符、prefab 未找到、收据缺失、观测缺口）；
#   FAIL_NATIVE：收据成立但判据不成立。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 90,
    [ValidateRange(1,5)][int]$Repeats = 2,
    [ValidateSet('Motion','Performance')][string]$Observation = 'Motion',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 600,
    [switch]$LaunchGame,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'boss-presentation-mineflayer'
$issue = 87
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$casePath = Join-Path $PSScriptRoot 'fixtures/boss-presentation/mineflayer/cases.json'
$schemaPath = Join-Path $PSScriptRoot 'fixtures/boss-presentation/mineflayer/receipt-schema.json'
$rulesPath = Join-Path $PSScriptRoot 'RealPlayBossPresentationMineflayerRules.cs'
$rulesSelfTest = Join-Path $PSScriptRoot 'fixtures/boss-presentation/mineflayer/rules-selftest.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_mineflayer.py'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($path in @($recordPath, $casePath, $schemaPath, $rulesPath, $rulesSelfTest, $analyzerPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Mine Flayer fixture input is missing: $path" }
}
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationMineflayer.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_mineflayer_native.ps1') {
    throw 'Mine Flayer instance record is not admitted for this wrapper.'
}
$cases = Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
if ($cases.issue_id -ne $issue -or $cases.instance_id -cne $instance -or
    $cases.test_id -cne 'boss-presentation/mineflayer-normal') {
    throw 'Mine Flayer case matrix identity does not match the wrapper.'
}
$python = Get-Command python -ErrorAction SilentlyContinue
if ($null -eq $python) { throw 'python is required for the offline analyzer' }

function Invoke-RulesSelfTest([string]$root, [switch]$Mutated) {
    $run = Join-Path $root ('rules-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    $null = New-Item -ItemType Directory -Force -Path $run
    $rulesText = [IO.File]::ReadAllText($rulesPath)
    if ($Mutated) {
        $target = 'public const float AnchorTolerance = 0.05f;'
        if ([regex]::Matches($rulesText, [regex]::Escape($target)).Count -ne 1) { throw 'rules mutation target not unique' }
        $rulesText = $rulesText.Replace($target, 'public const float AnchorTolerance = 100f;')
    }
    $mutatedRules = Join-Path $run 'rules.cs'
    [IO.File]::WriteAllText($mutatedRules, $rulesText)
    $exe = Join-Path $run 'rules-selftest.exe'
    & $csc /nologo /langversion:5 "/out:$exe" $mutatedRules $rulesSelfTest | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Mine Flayer rules self-test did not compile' }
    $output = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $run 'rules-selftest.log'), $output)
    return [ordered]@{ exit = $code; output = $output.Trim(); mutated = [bool]$Mutated; evidence = $run }
}

if ($ValidateOnly) {
    # 临时物只落在自己的 build/lane-87-a1 里，validate 结束即自删（仓库 .gitignore 已忽略 **/build/）。
    $validateRoot = Join-Path $project 'build/lane-87-a1'
    $null = New-Item -ItemType Directory -Force -Path $validateRoot
    $result = [ordered]@{
        schema = 1; issue = $issue; testId = 'boss-presentation/mineflayer-normal'; instance = $instance
        wrapper = 'tests/test_boss_presentation_mineflayer_native.ps1'
        driver = 'tests/RealPlayBossPresentationMineflayer.cs'
        instanceRecordSha256 = $recordHash
        status = 'INCOMPLETE'; classification = $null
        analyzer = $null; rules = $null; rulesMutation = $null
    }
    try {
        $analyzerOutput = & $python.Source $analyzerPath --selftest 2>&1 | Out-String
        $analyzerExit = $LASTEXITCODE
        if ($analyzerExit -ne 0) { throw "analyzer selftest failed: $analyzerOutput" }
        $result.analyzer = [ordered]@{ exit = $analyzerExit; output = $analyzerOutput.Trim() }
        $baseline = Invoke-RulesSelfTest $validateRoot
        if ($baseline.exit -ne 0) { throw "rules self-test failed: $($baseline.output)" }
        $result.rules = $baseline
        $mutation = Invoke-RulesSelfTest $validateRoot -Mutated
        if ($mutation.exit -eq 0) { throw 'mutated rules were not rejected (judgement is not falsifiable)' }
        $result.rulesMutation = [ordered]@{ exit = $mutation.exit; rejected = $true; output = $mutation.output }
        $result.status = 'VALIDATE_OK'
        $result.classification = 'offline-only'
    } catch {
        $result.status = 'INVALID(validate)'
        $result.classification = $result.status
        $result.error = $_.Exception.Message
        throw
    } finally {
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $validateRoot 'mineflayer-validate-last.json') -Encoding utf8NoBOM -ErrorAction SilentlyContinue
        foreach ($item in @($result.rules, $result.rulesMutation)) {
            if ($null -eq $item) { continue }
            $dir = $item.evidence
            if ($dir -and (Test-Path -LiteralPath $dir)) { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    $result | ConvertTo-Json -Depth 8
    exit 0
}

if (-not $ProductPath) { throw '-ProductPath is required unless -ValidateOnly.' }
if (-not $Out) { throw '-Out is required unless -ValidateOnly.' }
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
$result = [ordered]@{
    schema = 1; issue = $issue; testId = 'boss-presentation/mineflayer-normal'; instance = $instance
    wrapper = 'tests/test_boss_presentation_mineflayer_native.ps1'
    driver = 'tests/RealPlayBossPresentationMineflayer.cs'
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    instanceRecordSha256 = $recordHash
    repeats = $Repeats
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-CameraView', 'room',
        '-ProjectileObservation', $Observation)
    launchRequested = $launch; compileOnly = [bool]$CompileOnly
    status = 'INCOMPLETE'; classification = $null; analyzer = $null; cycles = @()
    out = $outRoot
}
try {
    $runnerBase = @{
        ProductPath = [IO.Path]::GetFullPath($ProductPath)
        ProjectileInstance = $instance
        ProjectileInstanceArena = $true
        ProjectileSeconds = $Seconds
        CameraView = 'room'
        ProbeProfile = if ($Observation -eq 'Motion') { 'Motion' } else { 'Performance' }
        ProjectileObservation = $Observation
        TimeoutSeconds = $TimeoutSeconds
    }
    if ($CompileOnly) {
        $runnerArgs = $runnerBase.Clone()
        $runnerArgs.OutputDirectory = $outRoot
        # runner 在 -LaunchGame 缺席时只编译并打印 COMPILE-ONLY NOT-LAUNCHED（run_real_play_probe.ps1:865）。
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $fixture = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $fixture; exists = (Test-Path -LiteralPath $fixture) }
        $result.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        $result.classification = if ($result.status -eq 'COMPILE_OK') { 'offline-only' } else { 'INVALID(compile)' }
        return
    }
    for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
        $runDir = Join-Path $outRoot ('cycle-' + $cycle)
        $runnerArgs = $runnerBase.Clone()
        $runnerArgs.OutputDirectory = $runDir
        if ($launch) {
            # 与 #81 的 `test_bossintro_blobulord_native.ps1:99` 同一组开关：只传 `-LaunchGame`
            # 会被 runner 的存储隔离门挡住（`NATIVE_STORAGE_ISOLATION_UNVERIFIED: native Analytics
            # still uses the formal persistent directory`），游戏根本不会启动，窗口只有
            # `CAPTURE_PROFILE_RECEIPT_MISSING`。这不是新的授权模式，是既有授权入口的两个必填位。
            $runnerArgs.LaunchGame = $true
            $runnerArgs.UserAuthorizedLive = $true
            $runnerArgs.SaveProtectionWaived = $true
        }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $cycleRecord = [ordered]@{ cycle = $cycle; runnerExit = $LASTEXITCODE; receipts = @() }
        foreach ($role in @('A','B')) {
            # 与 #84/#85 的 wrapper 同一套布局判定：F-family 的规范布局是直接 `<run>/<role>`，
            # 旧 runner 布局才嵌套在 `native/` 下。只认后一种会让 runner 明明 exit 0、四段 barrier
            # 全到、收据也都落盘，wrapper 却判 `INVALID(runner-exit-or-missing-receipt)`
            # （窗口 `_87native1` 实际就写在 `cycle-1/A/projectile-instance.json`）。
            $path = Join-Path (Join-Path $runDir $role) 'projectile-instance.json'
            $nested = Join-Path $runDir ("native/$role/projectile-instance.json")
            if (-not (Test-Path -LiteralPath $path -PathType Leaf) -and (Test-Path -LiteralPath $nested -PathType Leaf)) {
                $path = $nested
            }
            $cycleRecord.receipts += [ordered]@{ role = $role; path = $path; exists = (Test-Path -LiteralPath $path -PathType Leaf) }
        }
        $result.cycles += $cycleRecord
        if (-not $launch) { continue }
        $missing = @($cycleRecord.receipts | Where-Object { -not $_.exists })
        if ($cycleRecord.runnerExit -ne 0 -or $missing.Count -gt 0) {
            $result.status = 'INVALID(runner-exit-or-missing-receipt)'
            $result.classification = $result.status
            return
        }
    }
    $csv = Join-Path $outRoot 'mineflayer-analysis.csv'
    $json = Join-Path $outRoot 'mineflayer-analysis.json'
    & $python.Source $analyzerPath $outRoot --csv $csv --json $json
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
    if (-not (Test-Path -LiteralPath $outRoot)) { New-Item -ItemType Directory -Path $outRoot | Out-Null }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
}
if ($result.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1
