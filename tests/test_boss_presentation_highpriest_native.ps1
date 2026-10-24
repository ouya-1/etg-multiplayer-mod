#requires -Version 7.0
# #89 [Boss表现] 大祭司 High Priest：独立头部、项链与黑房状态 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：两进程（A=authority、B=client）同一 argv、同一 fixture arena、同一观测窗。
# 一个 GO 内顺序跑 -Repeats 个独立周期（每个周期一次 runner 运行、一份独立收据），默认 3。
# 本文件只做四件事：绑定身份（候选 DLL SHA + 实例记录 SHA + argv）、调用既有 runner、
# 用 tests/analyze_highpriest.py 离线复算收据（含 measurement 转发校验）、报告结果。
# 不改产品、不改夹具、不关票。
#
# 失败分类（不静默重跑、不刷样本）：
#   INVALID(*)：夹具/收据/入口本身不成立（arena 身份不符、prefab 未找到、收据缺失、measurement 未转发）；
#   FAIL_NATIVE：收据成立但判据不成立。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 90,
    [ValidateRange(1,5)][int]$Repeats = 3,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 600,
    [switch]$LaunchGame,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'boss-presentation-highpriest'
$issue = 89
# Split-Path's -LiteralPath and -Parent live in mutually exclusive parameter sets (combining them
# throws AmbiguousParameterSet), so the parent is resolved through the .NET API instead.
$project = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PSScriptRoot))
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'High Priest instance record is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationHighpriest.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_highpriest_native.ps1') {
    throw 'High Priest instance record is not admitted for this wrapper.'
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$productSha = (Get-FileHash -LiteralPath $ProductPath).Hash
# Authorization is delegated to the runner (tests/ProbeAuthorizedLive.ps1 Assert-ProbeLaunchMode): this
# wrapper owns identity/argv/analysis only. A native window therefore has to carry all three literals
# below; the runner then applies its own save-protection and storage gates. Compile-only never does.
if ($ValidateOnly) {
    [ordered]@{
        schema = 1; issue = $issue; instance = $instance
        wrapper = 'tests/test_boss_presentation_highpriest_native.ps1'
        status = 'VALIDATED_NOT_RUN'
        authorizationDelegated = $true
        launchGame = [bool]$LaunchGame
        userAuthorizedLive = [bool]$UserAuthorizedLive
        saveProtectionWaived = [bool]$SaveProtectionWaived
        compileOnly = [bool]$CompileOnly
        # The native delegation is fixed: a launch always carries these three literals.
        requiredLaunchArgv = @('-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived')
        productSha256 = $productSha
        instanceRecordSha256 = $recordHash
        argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
            '-ProjectileSeconds', $Seconds.ToString(), '-CameraView', 'room',
            '-ProjectileObservation', $Observation)
    } | ConvertTo-Json -Depth 6
    return
}
if ($LaunchGame -and -not $CompileOnly -and (-not $UserAuthorizedLive -or -not $SaveProtectionWaived)) {
    throw 'A native window needs -UserAuthorizedLive and -SaveProtectionWaived; the runner rejects a launch without them (NATIVE_STORAGE_ISOLATION_UNVERIFIED).'
}
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (Test-Path -LiteralPath $outRoot) { throw 'Output directory already exists; use a fresh one.' }
$launch = $LaunchGame -and -not $CompileOnly
$result = [ordered]@{
    schema = 1; issue = $issue; testId = 'boss-presentation/high-priest-normal'; instance = $instance
    wrapper = 'tests/test_boss_presentation_highpriest_native.ps1'
    driver = 'tests/RealPlayBossPresentationHighpriest.cs'
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    instanceRecordSha256 = $recordHash
    repeats = $Repeats
    observation = $Observation
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-CameraView', 'room',
        '-ProjectileObservation', $Observation)
    # Grep-able delegation proof: the runner switches this wrapper hands over for a native window
    # (empty under -CompileOnly/-ValidateOnly, where no launch is requested).
    runnerArgv = if ($launch) {
        @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
          '-ProjectileSeconds', $Seconds.ToString(), '-CameraView', 'room',
          '-ProjectileObservation', $Observation,
          '-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived')
    } else { @() }
    launchRequested = $launch; compileOnly = [bool]$CompileOnly
    authorizationDelegated = $true
    userAuthorizedLive = [bool]$UserAuthorizedLive; saveProtectionWaived = [bool]$SaveProtectionWaived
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
            $runnerArgs.LaunchGame = $true
            $runnerArgs.UserAuthorizedLive = $true
            $runnerArgs.SaveProtectionWaived = $true
        }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $cycleRecord = [ordered]@{ cycle = $cycle; runnerExit = $LASTEXITCODE; receipts = @() }
        foreach ($role in @('A','B')) {
            # F-family canonical layout is direct <run>/<role>; the older runner layout nests it under native/.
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
    $csv = Join-Path $outRoot 'highpriest-analysis.csv'
    $json = Join-Path $outRoot 'highpriest-analysis.json'
    $python = Get-Command python -ErrorAction SilentlyContinue
    if ($null -eq $python) {
        $result.status = 'INVALID(no-python)'
        $result.classification = $result.status
        return
    }
    & $python.Source (Join-Path $PSScriptRoot 'analyze_highpriest.py') $outRoot --csv $csv --json $json --expect-observation $Observation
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
