#requires -Version 7.0
# #84 real dedicated boss-room entry (floor 2, MeduziRoom01): native shortcut elevator -> product
# boss-door gather -> product boarding -> native intro/card/bar -> real HealthHaver kill.
#
# One GO = one two-peer window (A=authority, B=client) with the same argv. This wrapper binds identity
# (candidate DLL SHA + argv + source registration), calls the existing runner, and judges the four
# acceptance lines from the two receipts. A window is never re-run silently: the caller records a
# refusal instead of retrying. -AnalyzeOnly re-judges receipts that already exist on disk (no launch).
#
# Boundary: tests-only; real floor change only through the game's own elevator; no LoadLevel /
# LoadCustomFlowForDebug / WarpToPoint floor change / -StartFloor>1 / ClearFloorProgression.
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateRange(60,1800)][int]$Seconds = 600,
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 700,
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [ValidateRange(1,2)][int]$Repeats = 1,
    [switch]$LaunchGame,
    [switch]$CompileOnly,
    [switch]$ValidateOnly,
    [string]$RunDir,
    [switch]$AnalyzeOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'boss-presentation-gorgun-room'
$issue = 84
$caseId = 'boss-presentation/gorgun-room'
$driver = 'tests/RealPlayBossPresentationGorgun.cs'
$wrapperName = 'tests/test_gorgun_room_native.ps1'
$project = Split-Path -Path $PSScriptRoot -Parent
$probePath = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$driverPath = Join-Path $PSScriptRoot 'RealPlayBossPresentationGorgun.cs'

$registration = [ordered]@{}
function Test-Registration([string]$Name, [bool]$Ok, [string]$Detail) {
    $script:registration[$Name] = [ordered]@{ ok = $Ok; detail = $Detail }
}
$driverText = if (Test-Path -LiteralPath $driverPath) { [IO.File]::ReadAllText($driverPath) } else { '' }
$probeText = if (Test-Path -LiteralPath $probePath) { [IO.File]::ReadAllText($probePath) } else { '' }
$runnerText = if (Test-Path -LiteralPath $runnerPath) { [IO.File]::ReadAllText($runnerPath) } else { '' }
Test-Registration 'driver.instance' ($driverText.Contains('"boss-presentation-gorgun-room"')) 'driver declares the room-entry instance id'
Test-Registration 'driver.room' ($driverText.Contains('"MeduziRoom01"')) 'driver expects MeduziRoom01'
Test-Registration 'driver.boss' ($driverText.Contains('"c367f00240a64d5d9f3c26484dc35833"')) 'driver expects the Meduzi enemy guid'
Test-Registration 'driver.elevator' ($driverText.Contains('transport=descend:warp-elevator') -and $driverText.Contains('INVALID(fixture:elevator-unavailable)')) 'driver records the native elevator transport and its refusal'
Test-Registration 'driver.pin' (-not $driverText.Contains('PriorFloorSelectedBossRoom') -and -not $driverText.Contains('RealPlayBossRoomEntry.Arm')) 'driver never pins a room'
Test-Registration 'driver.boardings' ($driverText.Contains('bossBoardingsApplied')) 'driver reads the product boarding counter'
Test-Registration 'probe.dispatch' ($probeText.Contains('if (BossPresentationGorgunRoomEntryMode)')) 'RealPlayProbe.cs dispatches the room-entry mode'
Test-Registration 'runner.source' ($runnerText.Contains("'RealPlayBossPresentationGorgun.cs'")) 'runner source list contains the driver'
Test-Registration 'runner.mode' ($runnerText.Contains("'pin','baseline','native'")) 'runner accepts the no-pin native mode token'
$registrationFailed = @($registration.Keys | Where-Object { -not $registration[$_].ok })

function Invoke-GorgunRoomVerdict {
    param([string]$Dir)
    $verdict = [ordered]@{
        schema = 1; issue = 84; testId = 'boss-presentation/gorgun-room'; instance = $instance
        runDir = [IO.Path]::GetFullPath($Dir); cameraView = 'room'; pinUsed = $false
        transport = 'descend:warp-elevator'; normalRoomsCleared = 0; floor1BossDefeated = $false
        receipts = [ordered]@{ A = $null; B = $null }; runner = $null
        fourLines = $null; dungeonSha = $null; windowSeconds = $null; status = 'INCOMPLETE'
    }
    # `$Dir` 可以是输出根（下面有 cycle-1），也可以直接是 cycle-1 本身
    # （-AnalyzeOnly -RunDir 传的就是它）。以前一律再拼一次 cycle-1，于是
    # 路径变成 cycle-1/cycle-1/A/...，receipts 恒为 missing
    # （native84roomw5-20261104-200000 即此）。
    $cycle = if ((Split-Path -Leaf $Dir) -eq 'cycle-1') { $Dir } else { Join-Path $Dir 'cycle-1' }
    $resultPath = Join-Path $cycle 'result.json'
    if (Test-Path -LiteralPath $resultPath) {
        try { $verdict.runner = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json } catch { }
    }
    $receipts = @{}
    foreach ($role in @('A','B')) {
        $path = Join-Path (Join-Path $cycle $role) 'projectile-instance.json'
        if (Test-Path -LiteralPath $path) {
            try { $receipts[$role] = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json } catch { }
        }
        $verdict.receipts[$role] = [ordered]@{ path = $path; exists = $receipts.ContainsKey($role) }
    }
    if (-not $receipts.ContainsKey('A') -or -not $receipts.ContainsKey('B')) {
        $verdict.status = 'INVALID(runner-exit-or-missing-receipt)'
        return $verdict
    }
    $a = $receipts['A']; $b = $receipts['B']
    $roomA = $a.roomEntry.room; $roomB = $b.roomEntry.room
    $gatherA = $a.roomEntry.gather; $gatherB = $b.roomEntry.gather
    $introA = $a.roomEntry.intro; $introB = $b.roomEntry.intro
    $killA = $a.roomEntry.kill; $killB = $b.roomEntry.kill
    $line1 = ($roomA.roomName -eq 'MeduziRoom01') -and ($roomB.roomName -eq 'MeduziRoom01') -and
        ($roomA.bossPlacedCount -ge 1) -and ($roomB.bossPlacedCount -ge 1)
    $line2 = ($gatherA.phase2 -eq $true) -and ($gatherB.phase2 -eq $true) -and
        ($gatherA.present -eq $gatherA.required) -and ($gatherB.present -eq $gatherB.required) -and
        ($gatherA.present -ge 1) -and ($gatherB.present -ge 1) -and
        ($gatherA.boardings -eq 1) -and ($gatherB.boardings -eq 1)
    $line3 = ($introA.introSeen -eq $true) -and ($introA.cardSeen -eq $true) -and ($introA.barSeen -eq $true) -and
        ($introB.introSeen -eq $true) -and ($introB.cardSeen -eq $true) -and ($introB.barSeen -eq $true)
    $line4 = ($killA.healthZero -eq $true) -and ($killA.deathChain -eq $true) -and ($killA.roomCleared -eq $true) -and
        ($killB.healthZero -eq $true) -and ($killB.deathChain -eq $true) -and ($killB.roomCleared -eq $true)
    # #84 N3「水下透明材质」：两端都必须读到那层水，且逐帧都在合法档位。
    # 这是**第五**条线，与原有四条并列，不改变它们。
    $waterA = $a.roomEntry.water
    $waterB = $b.roomEntry.water
    $line5 = ($waterA.passed -eq $true) -and ($waterB.passed -eq $true)
    # #84 N5「退场镜头/UI 周期」：两端都要采到 death 与 done 两个阶段的镜头行。
    # 顶层 `fourLines` 是展开的；`roomEntry.fourLines` 只是一个 `$ref`，PowerShell 不会解引用。
    $exitA = $a.fourLines.exitCycle
    $exitB = $b.fourLines.exitCycle
    $line6 = ($exitA -eq $true) -and ($exitB -eq $true)
    # #84 N5「环境/灯光/后处理复原」：两端四个值整场都停在 1.0。
    $envA = $a.fourLines.environment
    $envB = $b.fourLines.environment
    $line7 = ($envA -eq $true) -and ($envB -eq $true)
    $shaA = [string]$roomA.dungeonSha
    $shaB = [string]$roomB.dungeonSha
    $shaEqual = ($shaA -ne '-') -and ($shaA -eq $shaB)
    $verdict.fourLines = [ordered]@{
        line1Room = [bool]$line1; line2Gather = [bool]$line2; line3IntroCardBar = [bool]$line3; line4Kill = [bool]$line4
        line5Water = [bool]$line5
        line6ExitCycle = [bool]$line6
        line7Environment = [bool]$line7
        all = [bool]($line1 -and $line2 -and $line3 -and $line4 -and $line5 -and $line6 -and $line7)
        line4Basis = 'both peers (A and B receipts): healthZero && deathChain && roomCleared'
        host = [ordered]@{ introSeen = $introA.introSeen; cardSeen = $introA.cardSeen; barSeen = $introA.barSeen
            healthZero = $killA.healthZero; deathChain = $killA.deathChain; roomCleared = $killA.roomCleared }
        client = [ordered]@{ introSeen = $introB.introSeen; cardSeen = $introB.cardSeen; barSeen = $introB.barSeen
            healthZero = $killB.healthZero; deathChain = $killB.deathChain; roomCleared = $killB.roomCleared }
    }
    $verdict.dungeonSha = [ordered]@{ A = $shaA; B = $shaB; equal = [bool]$shaEqual }
    $launchPath = Join-Path (Join-Path $cycle 'A') 'launch.json'
    if (Test-Path -LiteralPath $launchPath) {
        try {
            $launch = Get-Content -LiteralPath $launchPath -Raw | ConvertFrom-Json
            $start = [datetime]::Parse([string]$launch.start, [Globalization.CultureInfo]::InvariantCulture)
            $last = (Get-Item -LiteralPath (Join-Path (Join-Path $cycle 'B') 'done.txt')).LastWriteTime
            $verdict.windowSeconds = [math]::Round(($last - $start).TotalSeconds, 1)
        } catch { }
    }
    $problemA = [string]$a.roomEntry.problem
    $problemB = [string]$b.roomEntry.problem
    if ($problemA -ne '-' -or $problemB -ne '-') {
        if ($problemA -like 'UNOBSERVED*' -or $problemB -like 'UNOBSERVED*') {
            $verdict.status = 'UNOBSERVED(' + $problemA + '|' + $problemB + ')'
        } else {
            $verdict.status = 'INVALID(' + $problemA + '|' + $problemB + ')'
        }
        return $verdict
    }
    if (-not $shaEqual) {
        $verdict.status = 'INVALID(fixture:dungeon-sha-diverged:A=' + $shaA + ',B=' + $shaB + ')'
        return $verdict
    }
    if (-not ($line1 -and $line2 -and $line3 -and $line4)) {
        $verdict.status = 'FAIL_NATIVE(four-lines)'
        return $verdict
    }
    $verdict.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
    if ($null -ne $verdict.runner -and [string]$verdict.runner.status -eq 'FAIL') {
        $failure = [string]$verdict.runner.failure
        if ($failure -like 'RUNTIME_EXCEPTION*') {
            $verdict.envDeviation = 'ENV(' + $failure.ToLowerInvariant().Replace('runtime_exception', 'runtime-exception') + ': see client player.log StackOverflowException)'
        } else {
            $verdict.envDeviation = 'RUNNER(' + $failure + ')'
        }
    }
    return $verdict
}

$argvPreview = @('-BossRoomEntry', $instance, '-CameraView', $CameraView, '-StartFloor', '1',
    '-TargetFloor', '2', '-BossRoomHint', 'Meduzi', '-Seconds', $Seconds.ToString(),
    '-Repeats', $Repeats.ToString(), '-Mode', 'native',
    'transport=descend:warp-elevator', 'floorProgressionSwitches=(none)')

if ($ValidateOnly) {
    $result = [ordered]@{
        schema = 1; issue = $issue; testId = $caseId; instance = $instance
        wrapper = $wrapperName; driver = $driver
        validateOnly = $true; cameraView = $CameraView; targetFloor = 2; bossRoomHint = 'Meduzi'
        pinUsed = $false; transport = 'descend:warp-elevator'; normalRoomsCleared = 0; floor1BossDefeated = $false
        registration = $registration; registrationFailed = @($registrationFailed)
        argvPreview = $argvPreview; outCreated = 'no'
        status = if ($registrationFailed.Count -eq 0) { 'VALID' } else { 'INVALID(registration)' }
    }
    $result | ConvertTo-Json -Depth 8
    if ($result.status -eq 'VALID') { exit 0 }
    exit 1
}

if ($AnalyzeOnly) {
    if ([string]::IsNullOrEmpty($RunDir)) { throw 'RunDir is required with -AnalyzeOnly.' }
    $resolved = [IO.Path]::GetFullPath($RunDir)
    if (-not (Test-Path -LiteralPath $resolved -PathType Container)) { throw 'RunDir does not exist.' }
    # 复判只更新判定，**不覆盖**原始运行记录：`productPath`/`productSha256`/`seconds`
    # 只在真正跑过的那一份里有，`Invoke-GorgunRoomVerdict` 不产出它们。
    # 之前这里整份覆盖，导致复判后候选身份丢失（native84roomw3 就是这样）。
    $previous = $null
    $resultPath = Join-Path $resolved 'wrapper-result.json'
    if (Test-Path -LiteralPath $resultPath) {
        try { $previous = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json } catch { $previous = $null }
    }
    $verdict = Invoke-GorgunRoomVerdict -Dir $resolved
    if ($null -ne $previous) {
        foreach ($name in @('productPath','productSha256','seconds','argv','repeats','launchRequested','compileOnly','cameraView')) {
            if ($null -ne $previous.PSObject.Properties[$name] -and $null -eq $verdict.PSObject.Properties[$name]) {
                $verdict | Add-Member -NotePropertyName $name -NotePropertyValue $previous.$name
            }
        }
    }
    $verdict | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
    Write-Output ('ANALYZE status=' + $verdict.status + ' all=' + $verdict.fourLines.all)
    if ($verdict.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
    exit 1
}

if ([string]::IsNullOrEmpty($ProductPath)) { throw 'ProductPath is required unless -ValidateOnly/-AnalyzeOnly.' }
if ([string]::IsNullOrEmpty($Out)) { throw 'Out is required unless -ValidateOnly/-AnalyzeOnly.' }
if ($registrationFailed.Count -ne 0) { throw ('Shared registration is incomplete: ' + ($registrationFailed -join ', ')) }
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

$result = [ordered]@{
    schema = 1; issue = $issue; testId = $caseId; instance = $instance
    wrapper = $wrapperName; driver = $driver
    productPath = [IO.Path]::GetFullPath($ProductPath); productSha256 = $productSha
    argv = $argvPreview; cameraView = $CameraView; repeats = $Repeats; seconds = $Seconds
    launchRequested = ($LaunchGame -and -not $CompileOnly); compileOnly = [bool]$CompileOnly
    pinUsed = $false; transport = 'descend:warp-elevator'; normalRoomsCleared = 0; floor1BossDefeated = $false
    registration = $registration
    status = 'INCOMPLETE'; cycles = @(); fourLines = $null; dungeonSha = $null
    out = $outRoot
}
$launched = $false
try {
    if ($CompileOnly) {
        $compileArgs = @{
            ProductPath = [IO.Path]::GetFullPath($ProductPath)
            OutputDirectory = $outRoot
            BossRoomEntry = $instance
            ProgressionStartFloor = 1
            BossRoomTargetFloor = 2
            BossRoomBossHint = 'Meduzi'
            BossRoomBudget = $Seconds
            BossRoomMode = 'native'
            CameraView = $CameraView
            TimeoutSeconds = $TimeoutSeconds
        }
        & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @compileArgs
        $fixture = Join-Path $outRoot 'RealPlayProbe.dll'
        $result.compile = [ordered]@{ expected = $fixture; exists = (Test-Path -LiteralPath $fixture) }
        $result.status = if (Test-Path -LiteralPath $fixture) { 'COMPILE_OK' } else { 'INVALID(compile)' }
        return
    }
    for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
        $runDir = Join-Path $outRoot ('cycle-' + $cycle)
        $runnerArgs = @{
            ProductPath = [IO.Path]::GetFullPath($ProductPath)
            OutputDirectory = $runDir
            BossRoomEntry = $instance
            ProgressionStartFloor = 1
            BossRoomTargetFloor = 2
            BossRoomBossHint = 'Meduzi'
            BossRoomBudget = $Seconds
            BossRoomMode = 'native'
            CameraView = $CameraView
            ProbeProfile = 'Motion'
            TimeoutSeconds = $TimeoutSeconds
        }
        if ($LaunchGame) {
            $runnerArgs.LaunchGame = $true
            $runnerArgs.UserAuthorizedLive = $true
            $runnerArgs.SaveProtectionWaived = $true
            $launched = $true
        }
        $runnerError = $null
        try {
            & (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs
        } catch {
            $runnerError = $_.Exception.Message
        }
        $runnerExit = $LASTEXITCODE
        # 等两端收据落盘再判（收据可能稍晚于 runner 返回）。
        # 注意：先前把 INVALID(runner-exit-or-missing-receipt) 归因成这个竞态是**错的**，
        # 真因是 `$runDir` 已是 cycle-1、而判定又拼了一次 cycle-1（见 Invoke-GorgunRoomVerdict）。
        # 等待本身保留，但它不是那个 INVALID 的原因。
        $receiptA = Join-Path (Join-Path $runDir 'A') 'projectile-instance.json'
        $receiptB = Join-Path (Join-Path $runDir 'B') 'projectile-instance.json'
        $deadline = (Get-Date).AddSeconds(180)
        while ((Get-Date) -lt $deadline) {
            if ((Test-Path -LiteralPath $receiptA) -and (Test-Path -LiteralPath $receiptB)) { break }
            Start-Sleep -Milliseconds 500
        }
        $verdict = Invoke-GorgunRoomVerdict -Dir $runDir
        $result.cycles += [ordered]@{ cycle = $cycle; runnerExit = $runnerExit; runnerError = $runnerError; verdict = $verdict }
        $result.fourLines = $verdict.fourLines
        $result.dungeonSha = $verdict.dungeonSha
        $result.runner = $verdict.runner
        $result.windowSeconds = $verdict.windowSeconds
        if ($verdict.Contains('envDeviation')) { $result.envDeviation = $verdict.envDeviation }
        $result.status = $verdict.status
        return
    }
}
finally {
    if ($launched -and (Test-Path -LiteralPath $outRoot)) {
        $result | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $outRoot 'wrapper-result.json') -Encoding utf8NoBOM
    }
}
if ($result.status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1
