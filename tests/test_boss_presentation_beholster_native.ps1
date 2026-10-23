#requires -Version 7.0
# #82 [Boss表现待核] 枪弹魔眼 Beholster：六触手、眼睛、充能与停光束 —— 原生 wrapper。
#
# 一个窗口 = 一次 GO：wrapper 内 Repeats 次独立 launch（每次 A=authority/B=client 两端、同一 argv、
# 同一 fixture arena、同一观察窗）。每个 launch 的原始证据在 native-r<k>/，analyzer 从该 launch 的
# A/B 证据重算并写出 5 个阶段 case（intro/combat/transition/death/exit）的独立收据。
# 本文件只做四件事：绑定身份（候选 DLL/记录/driver/analyzer SHA + argv）、静态 barrier 守卫、
# 调用既有 runner（compile-only 不带 -LaunchGame）、调用 tests/analyze_beholster_presentation.py。
# 不改产品、不改夹具、不关票；跑游戏只有 prometheus。
#
# 失败分类（不静默重跑、不刷样本）：INVALID(*)=夹具/收据/入口本身不成立；FAIL_NATIVE=收据成立但判据不成立；
# PARTIAL(budget-truncated)=窗口预算到点，已跑部分保留并标 partial。
# 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；本 wrapper 不碰血量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,240)][int]$Seconds = 60,
    [string]$Cases = 'all',
    [ValidateRange(1,5)][int]$Repeats = 3,
    [ValidateSet('Performance','Motion')][string]$Observation = 'Performance',
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 600,
    [ValidateRange(60,1800)][int]$BudgetSeconds = 1200,
    [switch]$CompileOnly,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$issue = 82
$instance = 'boss-presentation-beholster-normal'
$project = Split-Path $PSScriptRoot -Parent
$recordPath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$fixturePath = Join-Path $PSScriptRoot 'RealPlayBossPresentationBeholsterInstance.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_beholster_presentation.py'
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Beholster instance record is missing.' }
if (-not (Test-Path -LiteralPath $fixturePath -PathType Leaf)) { throw 'Beholster driver is missing.' }
if (-not (Test-Path -LiteralPath $analyzerPath -PathType Leaf)) { throw 'Beholster analyzer is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$fixtureHash = (Get-FileHash -LiteralPath $fixturePath).Hash
$analyzerHash = (Get-FileHash -LiteralPath $analyzerPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne 'boss-presentation/beholster-normal' -or
    $record.instance_id -cne $instance -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'tests/RealPlayBossPresentationBeholsterInstance.cs' -or
    $record.native_entry.wrapper -cne 'tests/test_boss_presentation_beholster_native.ps1') {
    throw 'Beholster instance record is not admitted for this wrapper.'
}
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
    throw 'The runner admits only the basename EtgMultiplayerMod.dll (pre-launch check).'
}
$productPath = [IO.Path]::GetFullPath($ProductPath)
$productSha = (Get-FileHash -LiteralPath $productPath).Hash
$outRoot = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a fresh child of build/ for -Out.'
}
if (-not $ValidateOnly -and (Test-Path -LiteralPath $outRoot)) { throw 'Output directory already exists; use a fresh one.' }
$launch = (-not $CompileOnly) -and (-not $ValidateOnly)
$caseSet = @('intro', 'combat', 'transition', 'death', 'exit')
if ($Cases -cne 'all') {
    $requested = @($Cases -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = @($requested | Where-Object { $caseSet -cnotcontains $_ })
    if ($unknown.Count -gt 0) { throw ('Unknown case(s): ' + ($unknown -join ',')) }
    $caseSet = $requested
}

# Static guard for the w7w21 barrier-timeout failure: every StageBarrier(...) call must sit outside an
# A-only block. A brace-depth walk over the driver file is enough for this file's own structure.
function Assert-BarrierGuard {
    $lines = [IO.File]::ReadAllLines($fixturePath)
    $depth = 0
    $roleDepth = -1
    $barriers = 0
    foreach ($line in $lines) {
        $trim = $line.Trim()
        if ($roleDepth -lt 0 -and $trim -match '^if \(role == "A"\)') { $roleDepth = $depth }
        if ($trim -match 'StageBarrier\("beholster-') {
            $barriers++
            if ($roleDepth -ge 0 -and $depth -gt $roleDepth) { throw ('StageBarrier is inside an A-only block: ' + $trim) }
        }
        $depth += ([regex]::Matches($line, '\{').Count - [regex]::Matches($line, '\}').Count)
        if ($roleDepth -ge 0 -and $depth -le $roleDepth) { $roleDepth = -1 }
    }
    if ($barriers -lt 8) { throw ('Expected at least 8 stage barriers, found ' + $barriers) }
    return $barriers
}

function Resolve-Python {
    $candidates = @()
    $cmd = Get-Command python -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { $candidates += $cmd.Source }
    $cmd = Get-Command py -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { $candidates += $cmd.Source }
    $candidates += 'C:\Users\17559\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe'
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return $candidate }
    }
    return $null
}

$result = [ordered]@{
    schema = 1; issue = $issue; testId = 'boss-presentation/beholster-normal'; instance = $instance
    wrapper = 'tests/test_boss_presentation_beholster_native.ps1'
    driver = 'tests/RealPlayBossPresentationBeholsterInstance.cs'
    analyzer = 'tests/analyze_beholster_presentation.py'
    productPath = $productPath; productSha256 = $productSha; instanceRecordSha256 = $recordHash
    driverSha256 = $fixtureHash; analyzerSha256 = $analyzerHash
    seconds = $Seconds; cases = @($caseSet); repeats = $Repeats; observation = $Observation
    cameraView = 'room'; budgetSeconds = $BudgetSeconds; timeoutSeconds = $TimeoutSeconds
    argv = @('-ProjectileInstance', $instance, '-ProjectileInstanceArena', 'true',
        '-ProjectileSeconds', $Seconds.ToString(), '-ProjectileObservation', $Observation,
        '-ProjectileFrameRate', '60', '-CameraView', 'room', '-RoleCount', '2', '-DifferentCharacters',
        '-ClockSource', 'product', '-GraphicsBackend', 'native', '-GraphicsThreading', 'default',
        '-ScreenshotCapture', 'unity', '-TimeoutSeconds', $TimeoutSeconds.ToString())
    launchRequested = $launch; compileOnly = [bool]$CompileOnly; validateOnly = [bool]$ValidateOnly
    status = 'INCOMPLETE'; classification = $null; repeatsRun = 0; truncated = $false
    receipts = @(); analyzerRun = $null; out = $outRoot
}
$previousSha = $env:ETGM_CANDIDATE_SHA
$previousPath = $env:ETGM_CANDIDATE_PATH
try {
    if ($ValidateOnly) {
        $result.barriers = Assert-BarrierGuard
        $python = Resolve-Python
        if ($null -eq $python) { throw 'No python interpreter is available for the analyzer self-test.' }
        $selfOut = Join-Path ([IO.Path]::GetTempPath()) ('beholster-selftest-' + [guid]::NewGuid().ToString('N') + '.json')
        & $python $analyzerPath --self-test --json $selfOut
        if ($LASTEXITCODE -ne 0) { throw ('Analyzer self-test failed with exit ' + $LASTEXITCODE) }
        $result.analyzerSelfTest = Get-Content -LiteralPath $selfOut -Raw | ConvertFrom-Json
        Remove-Item -LiteralPath $selfOut -Force -ErrorAction SilentlyContinue
        $result.status = 'VALIDATION_OK'
        $result.classification = 'offline-only'
    }
    elseif ($CompileOnly) {
        $result.barriers = Assert-BarrierGuard
        $runnerArgs = @{
            ProductPath = $productPath; OutputDirectory = $outRoot
            ProjectileInstance = $instance; ProjectileInstanceArena = $true
            ProjectileSeconds = $Seconds; ProjectileObservation = $Observation
            ProjectileFrameRate = 60; CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
            ClockSource = 'product'; GraphicsBackend = 'native'; GraphicsThreading = 'default'
            ScreenshotCapture = 'unity'; TimeoutSeconds = $TimeoutSeconds
        }
        if ($Observation -eq 'Motion') { $runnerArgs.ProbeProfile = 'Motion' } else { $runnerArgs.ProbeProfile = 'Performance' }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        $result.runnerExit = $LASTEXITCODE
        $compiled = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $compiled; exists = (Test-Path -LiteralPath $compiled -PathType Leaf) }
        if (Test-Path -LiteralPath $compiled -PathType Leaf) {
            $result.status = 'COMPILE_OK'; $result.classification = 'offline-only'
        }
        else {
            $result.status = 'INVALID(compile)'; $result.classification = 'INVALID(compile)'
        }
    }
    else {
        $env:ETGM_CANDIDATE_SHA = $productSha
        $env:ETGM_CANDIDATE_PATH = $productPath
        $deadline = (Get-Date).AddSeconds($BudgetSeconds)
        for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
            $remaining = [int][math]::Floor(($deadline - (Get-Date)).TotalSeconds)
            if ($remaining -lt 150) { $result.truncated = $true; break }
            $perTimeout = [math]::Min($TimeoutSeconds, $remaining - 60)
            if ($perTimeout -lt 60) { $result.truncated = $true; break }
            $cycleOut = Join-Path $outRoot ('native-r' + $cycle)
            $runnerArgs = @{
                ProductPath = $productPath; OutputDirectory = $cycleOut
                ProjectileInstance = $instance; ProjectileInstanceArena = $true
                ProjectileSeconds = $Seconds; ProjectileObservation = $Observation
                ProjectileFrameRate = 60; CameraView = 'room'; RoleCount = 2; DifferentCharacters = $true
                ClockSource = 'product'; GraphicsBackend = 'native'; GraphicsThreading = 'default'
                ScreenshotCapture = 'unity'; TimeoutSeconds = $perTimeout
                LaunchGame = $true; UserAuthorizedLive = $true; SaveProtectionWaived = $true
            }
            if ($Observation -eq 'Motion') { $runnerArgs.ProbeProfile = 'Motion' } else { $runnerArgs.ProbeProfile = 'Performance' }
            & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
            $runnerExit = $LASTEXITCODE
            $repeat = [ordered]@{ cycle = $cycle; out = $cycleOut; runnerExit = $runnerExit; status = 'INCOMPLETE'; cases = @($caseSet) }
            if ($runnerExit -ne 0) {
                $repeat.status = 'INVALID(runner-exit)'
                $result.receipts += $repeat
                $result.status = 'INVALID(runner-exit)'
                break
            }
            $missing = @()
            foreach ($peer in @('A', 'B')) {
                $peerJson = Join-Path $cycleOut ('native\' + $peer + '\projectile-instance.json')
                if (-not (Test-Path -LiteralPath $peerJson -PathType Leaf)) { $missing += $peerJson }
            }
            if ($missing.Count -gt 0) {
                $repeat.status = 'INVALID(missing-evidence)'
                $repeat.missing = $missing
                $result.receipts += $repeat
                $result.status = 'INVALID(missing-evidence)'
                break
            }
            $python = Resolve-Python
            if ($null -eq $python) {
                $repeat.status = 'INVALID(no-python)'
                $result.receipts += $repeat
                $result.status = 'INVALID(no-python)'
                break
            }
            $csv = Join-Path $cycleOut 'beholster-analysis.csv'
            $json = Join-Path $cycleOut 'beholster-analysis.json'
            & $python $analyzerPath $cycleOut --cases ($caseSet -join ',') --csv $csv --json $json
            $analyzerExit = $LASTEXITCODE
            $repeat.analyzerExit = $analyzerExit
            $repeat.csv = $csv
            $repeat.json = $json
            $repeat.receipts = if (Test-Path -LiteralPath $json -PathType Leaf) {
                @((Get-Content -LiteralPath $json -Raw | ConvertFrom-Json).receipts).Count } else { 0 }
            if ($analyzerExit -eq 0) {
                $repeat.status = 'OBSERVED_REVIEW_REQUIRED'
                $result.receipts += $repeat
                $result.repeatsRun = $cycle
            }
            else {
                $repeat.status = 'FAIL_NATIVE'
                $result.receipts += $repeat
                $result.repeatsRun = $cycle
                $result.status = 'FAIL_NATIVE'
                break
            }
        }
        if ($result.status -eq 'INCOMPLETE') {
            if ($result.truncated) {
                $result.status = 'PARTIAL(budget-truncated)'
                $result.classification = 'PARTIAL(budget-truncated)'
            }
            else {
                $result.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
            }
        }
    }
}
catch {
    $result.status = 'INVALID(exception)'
    $result.classification = 'INVALID(exception)'
    $result.error = $_.Exception.ToString()
}
finally {
    $env:ETGM_CANDIDATE_SHA = $previousSha
    $env:ETGM_CANDIDATE_PATH = $previousPath
    if (-not (Test-Path -LiteralPath $outRoot)) { $null = New-Item -ItemType Directory -Path $outRoot }
    $result.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $result.completedAt = (Get-Date).ToString('o')
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
}
if ($result.status -in @('COMPILE_OK', 'VALIDATION_OK', 'NATIVE_OBSERVED_REVIEW_REQUIRED')) { exit 0 }
exit 1
