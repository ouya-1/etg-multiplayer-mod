#Requires -Version 7.0
# #93 Advanced Dragun native wrapper -- switched 2026-10-25 to the real-door route.
# Reason: M3b proved the fixture pin works and Lead ruled the wrapper must use the real door.
# Old instance-record entry is RETIRED but kept for the evidence chain (see PREREG 12.1):
#   tests/projectile-instances/boss-presentation-advanced-dragun.json  (retired record)
#   tests/RealPlayBossPresentationAdvancedDragun.cs                    (retired driver)
# Rollback: git checkout <sha-before-switch> -- tests/test_boss_presentation_advanced_dragun_native.ps1
#
# This wrapper only orchestrates: binding -> fixture run.ps1 (real elevator -> real boss door ->
# 2/2 gather -> enter -> full fight) -> offline gates. It never spawns, warps, teleports, writes
# health or touches the save. Analyzer exit-code semantics: 0=all green; 1=structural failure;
# 3=positive-control not covered (NOT a failure).
[CmdletBinding()]
param(
    [string]$ProductPath = 'G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/EtgMultiplayerMod.dll',
    [string]$Out = '',
    # #93：换体后目标是 5199.6 血的高级体，实测约 6 血/秒 ⇒ 需要约 900s 才打得到死亡。
    # 上限从 240 提到 1200，与 BudgetSeconds/TimeoutSeconds 的上限对齐。
    [ValidateRange(5,1200)][int]$Seconds = 180,
    [ValidateRange(1,5)][int]$Repeats = 2,
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 1200,
    [ValidateRange(60,1800)][int]$BudgetSeconds = 1200,
    # #93 GO-93-P ②：击杀后观察窗。默认 4s 太短——`enemy tick` 每 300 tick 才打一行、
    # `snap rx` 每 50 包才打一行，4s 内两个都到不了下一个打印点，于是「计数降到 0」
    # 这个待判状态没有任何观测（实测 adv93-perf3 死到关进程只有 4.8s）。
    # 判 GO-93-P ② 时传 60。
    [ValidateRange(1,900)][int]$PostKillHoldSeconds = 4,
    [switch]$CompileOnly,
    [switch]$ValidateOnly,
    [switch]$LaunchGame
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'INVALID(shell:needs=pwsh7)' }
$issue = 93
$fixtureId = 'boss-presentation-advanced-dragun-room'
$fixtureDir = Join-Path $PSScriptRoot ('fixtures/' + $fixtureId)
$fixtureRun = Join-Path $fixtureDir 'run.ps1'
$fixtureJson = Join-Path $fixtureDir 'fixture.json'
$fixtureRoute = Join-Path $fixtureDir 'route.json'
$fixtureDriver = Join-Path $fixtureDir 'RealPlayBossPresentationAdvancedDragun.cs'
$fixtureGate = Join-Path $fixtureDir 'observation-gate.ps1'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_advanced_dragun.py'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$retiredRecord = Join-Path $PSScriptRoot 'projectile-instances/boss-presentation-advanced-dragun.json'
$retiredDriver = Join-Path $PSScriptRoot 'RealPlayBossPresentationAdvancedDragun.cs'
foreach ($pair in @(@('fixture run.ps1', $fixtureRun), @('fixture.json', $fixtureJson), @('route.json', $fixtureRoute),
        @('fixture driver', $fixtureDriver), @('observation gate', $fixtureGate), @('analyzer', $analyzerPath),
        @('runner', $runnerPath))) {
    if (-not (Test-Path -LiteralPath $pair[1] -PathType Leaf)) { throw ('INVALID(binding:missing=' + $pair[0] + ')') }
}
$productPath = [IO.Path]::GetFullPath($ProductPath)
if (-not (Test-Path -LiteralPath $productPath -PathType Leaf)) { throw 'INVALID(product:missing)' }
$config = Get-Content -LiteralPath $fixtureJson -Raw | ConvertFrom-Json
if ([string]$config.testId -cne $fixtureId) { throw 'INVALID(fixture:testId)' }
if ([int]$config.issue -ne $issue) { throw 'INVALID(fixture:issue)' }
if ([int]$config.targetFloor -ne 5 -or [string]$config.expectedRoom.name -cne 'DraGunRoom01') { throw 'INVALID(fixture:floor-or-room)' }
if ([string]$config.bossGuid -cne '465da2bb086a4a88a803f79fe3a27677') { throw 'INVALID(fixture:guid)' }
$buildRoot = [IO.Path]::GetFullPath((Join-Path (Split-Path $PSScriptRoot -Parent) 'build'))
if ([string]::IsNullOrEmpty($Out)) { $Out = Join-Path $buildRoot ('lane-93-a3/go93-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$outRoot = [IO.Path]::GetFullPath($Out)
if (-not $outRoot.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'INVALID(out:not-under-build)' }
if (Test-Path -LiteralPath $outRoot) { throw 'INVALID(out:exists)' }
New-Item -ItemType Directory -Path $outRoot -Force | Out-Null
function Resolve-Python {
    $cmd = Get-Command python -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { return $cmd.Source }
    $candidate = 'C:/Users/17559/.dsh/dsh-runtimes/dsh-primary-runtime/dependencies/python/python.exe'
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    return $null
}
function Invoke-Child {
    param([string]$ScriptPath, [hashtable]$Arguments, [string]$Label, [int]$GuardSeconds)
    $pwsh = Join-Path $PSHOME 'pwsh.exe'
    if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { $pwsh = (Get-Process -Id $PID).Path }
    $list = New-Object System.Collections.Generic.List[string]
    $list.Add('-NoProfile'); $list.Add('-File'); $list.Add($ScriptPath)
    foreach ($key in $Arguments.Keys) {
        $value = $Arguments[$key]
        if ($null -eq $value) { continue }
        if ($value -is [bool]) { if ($value) { $list.Add('-' + $key) }; continue }
        $list.Add('-' + $key); $list.Add([string]$value)
    }
    $argLine = ($list | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $started = Get-Date
    $process = Start-Process -FilePath $pwsh -ArgumentList $argLine -PassThru -NoNewWindow
    $nextDiag = $started.AddSeconds(5)
    while (-not $process.HasExited) {
        Start-Sleep -Milliseconds 250
        $elapsed = ((Get-Date) - $started).TotalSeconds
        if ((Get-Date) -ge $nextDiag) { Write-Host ('DIAG {0} pid={1} elapsed={2:N1}s' -f $Label, $process.Id, $elapsed); $nextDiag = (Get-Date).AddSeconds(5) }
        if ($elapsed -gt $GuardSeconds) {
            try { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue } catch { }
            throw ('INVALID(child:label={0},elapsed={1:N0}s>guard={2}s)' -f $Label, $elapsed, $GuardSeconds)
        }
    }
    return [int]$process.ExitCode
}
$result = [ordered]@{
    schema = 1; issue = $issue; fixtureId = $fixtureId; wrapper = 'tests/test_boss_presentation_advanced_dragun_native.ps1'
    switchDate = '2026-10-25'; retiredInstanceEntry = $true
    retiredRecord = 'tests/projectile-instances/boss-presentation-advanced-dragun.json'
    retiredDriver = 'tests/RealPlayBossPresentationAdvancedDragun.cs'
    retiredRecordSha256 = (Get-FileHash -LiteralPath $retiredRecord -Algorithm SHA256).Hash
    retiredDriverSha256 = (Get-FileHash -LiteralPath $retiredDriver -Algorithm SHA256).Hash
    productPath = $productPath; productSha256 = (Get-FileHash -LiteralPath $productPath -Algorithm SHA256).Hash
    wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
    fixtureJsonSha256 = (Get-FileHash -LiteralPath $fixtureJson -Algorithm SHA256).Hash
    fixtureRouteSha256 = (Get-FileHash -LiteralPath $fixtureRoute -Algorithm SHA256).Hash
    fixtureDriverSha256 = (Get-FileHash -LiteralPath $fixtureDriver -Algorithm SHA256).Hash
    analyzerSha256 = (Get-FileHash -LiteralPath $analyzerPath -Algorithm SHA256).Hash
    seconds = $Seconds; repeats = $Repeats; timeoutSeconds = $TimeoutSeconds; budgetSeconds = $BudgetSeconds
    compileOnly = [bool]$CompileOnly; validateOnly = [bool]$ValidateOnly; launchRequested = [bool]$LaunchGame
    status = 'INCOMPLETE'; classification = $null; repeatsRun = 0; receipts = @(); out = $outRoot
}
try {
    if ($ValidateOnly) {
        $gateOut = Join-Path $outRoot 'observation-gate'
        $gateText = (& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File $fixtureGate -Out $gateOut 2>&1 | Out-String)
        $gateExit = $LASTEXITCODE
        $result.observationGate = [ordered]@{ exit = $gateExit; out = $gateOut; line = (($gateText -split "`n" | Where-Object { $_ -match 'OBSERVATION-GATE-CHECKS' }) -join ' ').Trim() }
        if ($gateExit -ne 0) { throw ('INVALID(observation-gate:exit=' + $gateExit + ')') }
        $python = Resolve-Python
        if ($null -eq $python) { throw 'INVALID(python:missing)' }
        $selfOut = Join-Path $outRoot 'analyzer-selftest.json'
        & $python $analyzerPath --self-test --json $selfOut | Out-Null
        $selfExit = $LASTEXITCODE
        $result.analyzerSelfTest = [ordered]@{ exit = $selfExit; json = $selfOut; semantics = '0=all-green;1=structural-failure;3=positive-control-not-covered(not-a-failure)' }
        if ($selfExit -ne 0 -and $selfExit -ne 3) { throw ('INVALID(analyzer-selftest:exit=' + $selfExit + ')') }
        $result.status = 'VALIDATION_OK'; $result.classification = 'offline-only'
    }
    elseif ($CompileOnly) {
        $compileOut = Join-Path $outRoot 'compile'
        $compileArgs = @{ CompileOnly = $true; ProductPath = $productPath; OutputDirectory = $compileOut
            BossPresentationFixtureSource = $fixtureDriver; BossPresentationFixtureId = $fixtureId; RoutePlan = $fixtureRoute }
        $result.runnerExit = Invoke-Child -ScriptPath $runnerPath -Arguments $compileArgs -Label 'compile' -GuardSeconds $BudgetSeconds
        $compileJson = Join-Path $compileOut 'compile-only-result.json'
        if (-not (Test-Path -LiteralPath $compileJson -PathType Leaf)) { throw ('INVALID(compile:no-result,runner-exit=' + $result.runnerExit + ')') }
        $compileResult = Get-Content -LiteralPath $compileJson -Raw | ConvertFrom-Json
        $result.compile = [ordered]@{ status = [string]$compileResult.status; cscExit = [int]$compileResult.cscExit; sources = [int]$compileResult.sources; fixtureIncluded = [bool]$compileResult.fixtureIncluded; errorCode = [string]$compileResult.errorCode }
        if ([string]$compileResult.status -cne 'COMPILE_OK' -or [int]$compileResult.cscExit -ne 0) { throw ('INVALID(compile:status=' + $compileResult.status + ')') }
        $result.status = 'COMPILE_OK'; $result.classification = 'offline-only'
    }
    else {
        if (-not $LaunchGame) { throw 'INVALID(launch:no-launchgame-flag)' }
        $env:ETGM_CANDIDATE_SHA = $result.productSha256
        $env:ETGM_CANDIDATE_PATH = $productPath
        $deadline = (Get-Date).AddSeconds($BudgetSeconds)
        for ($cycle = 1; $cycle -le $Repeats; $cycle++) {
            $remaining = [int][math]::Floor(($deadline - (Get-Date)).TotalSeconds)
            if ($remaining -lt 150) { $result.status = 'PARTIAL(budget-truncated)'; break }
            $perTimeout = [math]::Min($TimeoutSeconds, $remaining - 60)
            if ($perTimeout -lt 60) { $result.status = 'PARTIAL(budget-truncated)'; break }
            $cycleOut = Join-Path $outRoot ('native-r' + $cycle)
            $runArgs = @{ ProductPath = $productPath; Out = $cycleOut; Seconds = $Seconds; TimeoutSeconds = $perTimeout; CameraView = 'room'; LaunchGame = $true
                PostKillHoldSeconds = $PostKillHoldSeconds }
            $fixtureExit = Invoke-Child -ScriptPath $fixtureRun -Arguments $runArgs -Label ('native-r' + $cycle) -GuardSeconds ($perTimeout + 120)
            $result.repeatsRun = $cycle
            $cycleResult = [ordered]@{ cycle = $cycle; out = $cycleOut; fixtureExit = $fixtureExit; roles = @() }
            foreach ($role in @('A','B')) {
                $receipt = Join-Path (Join-Path $cycleOut $role) 'projectile-instance.json'
                $cycleResult.roles += [ordered]@{ role = $role; receipt = $receipt; exists = (Test-Path -LiteralPath $receipt -PathType Leaf) }
            }
            $result.receipts += $cycleResult
            if ($fixtureExit -ne 0) { $result.status = ('INVALID(fixture-exit:' + $fixtureExit + ')'); break }
        }
        if ($result.status -eq 'INCOMPLETE') { $result.status = 'INCOMPLETE(window-not-judged: fixture receipts await analyzer mapping)' }
        $result.classification = $result.status
    }
}
catch { $result.status = $_.Exception.Message; $result.classification = 'INVALID' }
finally {
    Remove-Item Env:ETGM_CANDIDATE_SHA -ErrorAction SilentlyContinue
    Remove-Item Env:ETGM_CANDIDATE_PATH -ErrorAction SilentlyContinue
}
$resultJson = Join-Path $outRoot 'wrapper-result.json'
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $resultJson -Encoding utf8NoBOM
Write-Output ('WRAPPER-STATUS=' + $result.status)
Write-Output ('WRAPPER-RESULT=' + $resultJson)
if ($result.status -like 'INVALID*') { exit 2 }
if ($result.status -eq 'FAIL_NATIVE') { exit 1 }
exit 0