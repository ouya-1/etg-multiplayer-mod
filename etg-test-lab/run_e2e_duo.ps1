#requires -Version 7.0
<#
.SYNOPSIS
    一键无感隔离双开自动化 E2E 运行器（整合 DriverPlugin + RuntimeDiffProbe + compare_run.py）
.EXAMPLE
    .\run_e2e_duo.ps1 -Scenario foyer
    .\run_e2e_duo.ps1 -Scenario kickable
#>
param(
    [ValidateSet('foyer','kickable')][string]$Scenario = 'kickable',
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [string]$CandidateDll = '',
    [int]$Seed = 892748981,
    [int]$TimeoutSec = 150,
    [string]$OutDir = '',
    [switch]$SkipCompare
)
$ErrorActionPreference = 'Stop'

$labRoot  = $PSScriptRoot
$modRoot  = Split-Path -Parent $labRoot
$gameRoot = Split-Path -Parent $modRoot
$managed  = Join-Path $gameRoot 'EtG_Data\Managed'
$bepCore  = Join-Path $gameRoot 'BepInEx\core'
$csc      = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not $CandidateDll) { $CandidateDll = Join-Path $modRoot 'build\EtgMultiplayerMod.dll' }
if (-not (Test-Path -LiteralPath $CandidateDll)) { throw "Missing CandidateDll: $CandidateDll" }

if (Get-Process -Name 'EtG' -ErrorAction SilentlyContinue) {
    throw 'Detected existing EtG.exe process; aborting isolated test to avoid disturbing active game.'
}

$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
if (-not $OutDir) { $OutDir = Join-Path $labRoot "runs\${stamp}_${Scenario}" }
$null = New-Item -ItemType Directory -Path $OutDir -Force

$tempRun = Join-Path $env:TEMP ('etg-test-lab-' + [guid]::NewGuid().ToString('N'))
$binDir  = Join-Path $tempRun 'bin'
$null = New-Item -ItemType Directory -Path $binDir -Force

function Compile-ModPlugin([string]$CsPath, [string]$OutDll, [bool]$RefMod) {
    $argsList = @(
        '/nologo','/noconfig','/nostdlib+','/utf8output','/langversion:5','/debug-','/target:library',
        "/out:$OutDll",
        "/r:$managed\mscorlib.dll","/r:$managed\System.dll","/r:$managed\System.Core.dll",
        "/r:$managed\UnityEngine.dll","/r:$managed\UnityEngine.CoreModule.dll",
        "/r:$managed\Assembly-CSharp.dll","/r:$managed\Assembly-CSharp-firstpass.dll",
        "/r:$bepCore\BepInEx.dll","/r:$bepCore\0Harmony.dll"
    )
    if ($RefMod) { $argsList += "/r:$CandidateDll" }
    $argsList += $CsPath
    & $csc @argsList
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $CsPath" }
}

$bgDll      = Join-Path $binDir 'ProbeBackgroundDesktop.dll'
$patcherDll = Join-Path $binDir 'ProbeSaveIsolationPatcher.dll'
$driverDll  = Join-Path $binDir 'DriverPlugin.dll'
$probeDll   = Join-Path $binDir 'RuntimeDiffProbe.dll'

& $csc /nologo /utf8output /langversion:5 /target:library "/out:$bgDll" (Join-Path $modRoot 'tests\ProbeBackgroundDesktop.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeBackgroundDesktop failed' }

& $csc /nologo /noconfig /nostdlib+ /utf8output /langversion:5 /debug- /target:library `
    "/out:$patcherDll" `
    "/r:$managed\mscorlib.dll" "/r:$managed\System.dll" "/r:$managed\System.Core.dll" `
    "/r:$bepCore\Mono.Cecil.dll" `
    (Join-Path $modRoot 'tests\ProbeSaveIsolationPatcher.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeSaveIsolationPatcher failed' }

Compile-ModPlugin (Join-Path $labRoot 'runner\DriverPlugin.cs') $driverDll $true
Compile-ModPlugin (Join-Path $labRoot 'probes\RuntimeDiffProbe.cs') $probeDll $false

Add-Type -Path $bgDll

function New-RoleRuntime([string]$RoleName) {
    $rt   = Join-Path $tempRun $RoleName
    $bep  = Join-Path $rt 'BepInEx'
    $save = Join-Path $rt 'save'
    $null = New-Item -ItemType Directory -Path "$bep\plugins","$bep\patchers","$bep\config",$save -Force
    Copy-Item "$bepCore" "$bep\core" -Recurse -Force
    Copy-Item $CandidateDll "$bep\plugins\EtgMultiplayerMod.dll" -Force
    Copy-Item $driverDll "$bep\plugins\DriverPlugin.dll" -Force
    Copy-Item $probeDll "$bep\plugins\RuntimeDiffProbe.dll" -Force
    Copy-Item $patcherDll "$bep\patchers\ProbeSaveIsolationPatcher.dll" -Force
    [IO.File]::WriteAllText((Join-Path $rt 'generation-probe-owned.txt'), $tempRun)
    [IO.File]::WriteAllText((Join-Path $rt 'save-preloader.txt'), 'ProbeSaveIsolationPatcher')
    return @{
        Rt = $rt; Bep = $bep; Save = $save;
        Events = (Join-Path $rt 'events.ndjson');
        State  = (Join-Path $rt 'driver-state.json');
        UnityLog = (Join-Path $OutDir "$RoleName.unity.log");
        BepLog = (Join-Path $bep 'LogOutput.log')
    }
}

[IO.File]::WriteAllText((Join-Path $tempRun 'lab-owned.txt'), $tempRun)
$hostRt = New-RoleRuntime 'host'
$cliRt  = New-RoleRuntime 'client'

$hostPort = 28101
$cliPort  = 28102
$modeFlags = if ($Mode -eq 'headless') {
    '-batchmode -nographics'
} else {
    '-windowed -screen-width 1280 -screen-height 720 -screen-fullscreen 0'
}

$startedUtc = [DateTime]::UtcNow.ToString('o')
$sw = [Diagnostics.Stopwatch]::StartNew()
$hostOwner = $null
$cliOwner  = $null
$hostExit  = -1
$cliExit   = -1

try {
    $env:ETG_LAB_SCENARIO = $Scenario
    $env:ETG_LAB_SEED = "$Seed"
    $env:ETG_LAB_TIMEOUT_SEC = "$TimeoutSec"

    $env:ETG_LAB_ROLE = 'host'
    $env:ETG_LAB_OUT_DIR = $hostRt.Rt
    $env:ETG_LAB_EVENTS_FILE = $hostRt.Events
    $env:ETG_LAB_DRIVER_STATE_FILE = $hostRt.State
    $hostArgs = "$modeFlags --doorstop-enable true --doorstop-target `"$($hostRt.Bep)\core\BepInEx.Preloader.dll`" -etgm-probe-save-dir `"$($hostRt.Save)`" -etgm-listen $hostPort -etgm-autohost -logFile `"$($hostRt.UnityLog)`""
    $hostOwner = [ProbeBackgroundDesktop]::Start((Join-Path $gameRoot 'EtG.exe'), $hostArgs, $gameRoot)

    # Wait up to 20s for Host UDP Listening in BepInEx log
    $listenDeadline = [DateTime]::UtcNow.AddSeconds(20)
    while ([DateTime]::UtcNow -lt $listenDeadline) {
        if ($hostOwner.Process.HasExited) { break }
        if (Test-Path -LiteralPath $hostRt.BepLog) {
            $txt = Get-Content -LiteralPath $hostRt.BepLog -Raw -ErrorAction SilentlyContinue
            if ($txt -and $txt.Contains('link=Listening')) { break }
        }
        Start-Sleep -Milliseconds 300
    }

    $env:ETG_LAB_ROLE = 'client'
    $env:ETG_LAB_OUT_DIR = $cliRt.Rt
    $env:ETG_LAB_EVENTS_FILE = $cliRt.Events
    $env:ETG_LAB_DRIVER_STATE_FILE = $cliRt.State
    $cliArgs = "$modeFlags --doorstop-enable true --doorstop-target `"$($cliRt.Bep)\core\BepInEx.Preloader.dll`" -etgm-probe-save-dir `"$($cliRt.Save)`" -etgm-listen $cliPort -etgm-connect 127.0.0.1:$hostPort -logFile `"$($cliRt.UnityLog)`""
    $cliOwner = [ProbeBackgroundDesktop]::Start((Join-Path $gameRoot 'EtG.exe'), $cliArgs, $gameRoot)

    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSec + 20)
    while ([DateTime]::UtcNow -lt $deadline) {
        if ($hostOwner.Process.HasExited -and $cliOwner.Process.HasExited) { break }
        Start-Sleep -Milliseconds 400
    }

    if ($hostOwner.Process.HasExited) { $hostExit = $hostOwner.Process.ExitCode }
    if ($cliOwner.Process.HasExited)  { $cliExit  = $cliOwner.Process.ExitCode }
} finally {
    if ($hostOwner) { $hostOwner.Dispose() }
    if ($cliOwner)  { $cliOwner.Dispose() }
    Start-Sleep -Milliseconds 500
    Get-CimInstance Win32_Process -Filter "Name = 'EtG.exe'" -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.CommandLine -and $_.CommandLine.Contains($tempRun)) {
            Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $hostRt.Events) { Copy-Item $hostRt.Events (Join-Path $OutDir 'host.events.ndjson') -Force }
    if (Test-Path -LiteralPath $cliRt.Events)  { Copy-Item $cliRt.Events  (Join-Path $OutDir 'client.events.ndjson') -Force }
    if (Test-Path -LiteralPath $hostRt.State)  { Copy-Item $hostRt.State  (Join-Path $OutDir 'host.driver.json') -Force }
    if (Test-Path -LiteralPath $cliRt.State)   { Copy-Item $cliRt.State   (Join-Path $OutDir 'client.driver.json') -Force }
    if (Test-Path -LiteralPath $hostRt.BepLog) { Copy-Item $hostRt.BepLog (Join-Path $OutDir 'host.BepInEx.log') -Force }
    if (Test-Path -LiteralPath $cliRt.BepLog)  { Copy-Item $cliRt.BepLog  (Join-Path $OutDir 'client.BepInEx.log') -Force }
    Remove-Item Env:ETG_LAB_ROLE, Env:ETG_LAB_SCENARIO, Env:ETG_LAB_OUT_DIR, Env:ETG_LAB_EVENTS_FILE, Env:ETG_LAB_DRIVER_STATE_FILE, Env:ETG_LAB_SEED, Env:ETG_LAB_TIMEOUT_SEC -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $tempRun -Recurse -Force -ErrorAction SilentlyContinue
}
$sw.Stop()
$residual = @(Get-Process -Name 'EtG' -ErrorAction SilentlyContinue).Count

$runObj = [ordered]@{
    scenario = $Scenario
    mode = $Mode
    candidateDll = $CandidateDll
    seed = $Seed
    startedAtUtc = $startedUtc
    finishedAtUtc = [DateTime]::UtcNow.ToString('o')
    elapsedSec = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
    roles = [ordered]@{
        host = [ordered]@{ exitCode = $hostExit; eventsFile = 'host.events.ndjson'; logFile = 'host.BepInEx.log' }
        client = [ordered]@{ exitCode = $cliExit; eventsFile = 'client.events.ndjson'; logFile = 'client.BepInEx.log' }
    }
    residualEtgCount = $residual
}
$runJsonPath = Join-Path $OutDir 'run.json'
$runObj | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $runJsonPath -Encoding UTF8

Write-Output ("=== E2E DUO DONE: scenario={0} elapsed={1}s hostExit={2} clientExit={3} residual={4} ===" -f $Scenario, $runObj.elapsedSec, $hostExit, $cliExit, $residual)
Write-Output "OutDir: $OutDir"

if (-not $SkipCompare) {
    $cmp = Join-Path $labRoot 'compare\compare_run.py'
    & python $cmp --run-dir $OutDir --scenario $Scenario --out (Join-Path $OutDir 'result.json')
    exit $LASTEXITCODE
}
