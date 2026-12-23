#requires -Version 7.0
<#
.SYNOPSIS
    一键无感隔离双开自动化 E2E 运行器（整合 DriverPlugin + RuntimeDiffProbe + compare_run.py）
.EXAMPLE
    .\run_e2e_duo.ps1 -Scenario foyer
    .\run_e2e_duo.ps1 -Scenario kickable
#>
param(
    [ValidateSet('foyer','kickable','quarantine','drill','bullat','gun_sweep','synergy_sweep','item_sweep','enemy_sweep','pickup_sweep','shrine_sell_sweep','shrine_pair_sweep','chest_key_sweep','shop_sweep','boss_arena_sweep','companion_sweep','refactor_live_verify','old_king_perf','highlight','gun_goop','gun_p4','volley')][string]$Scenario = 'kickable',
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [string]$CandidateDll = '',
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [ValidateRange(1,3600)][int]$TimeoutSec = 150,
    [string]$OutDir = '',
    [switch]$SkipCompare,
    [switch]$Gunslinger,
    [switch]$ShotTrace,
    [string]$PickupIds = '',
    [string]$ShopCases = '',
    [string]$BossArenaMode = '',
    [string]$BossArenaGuid = '',
    [string]$CompanionCases = '',
    [string]$P4Case = '',
    [string]$P4Ids = '',
    [ValidatePattern('^[0-9a-f]{32}$')][string]$P4ClaimId
)
$ErrorActionPreference = 'Stop'

$labRoot  = $PSScriptRoot
$modRoot  = Split-Path -Parent $labRoot
$gameRoot = Split-Path -Parent $modRoot
$managed  = Join-Path $gameRoot 'EtG_Data\Managed'
$bepCore  = Join-Path $gameRoot 'BepInEx\core'
$csc      = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not $CandidateDll) { $CandidateDll = Join-Path $modRoot 'build\EtgMultiplayerMod.dll' }
function Assert-LocalPath([string]$Path) {
    if ($Path -notmatch '^[a-z]:\\' -or $Path.Substring(2).Contains(':') -or $Path -match '(?i)\\(\.codex|userdata|remote|steamcloud)(\\|$)') {
        throw "Forbidden lab path: $Path"
    }
    for ($p = $Path; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -Force -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse point not permitted: $p"
        }
    }
}
$Scenario = $Scenario.ToLowerInvariant()
if ($Scenario -eq 'shrine_sell_sweep' -and -not $SkipCompare) {
    throw 'Run sweep\run_shrine_sell_sweep.ps1 for Cleanse and SellPit analysis.'
}
if ($Scenario -eq 'refactor_live_verify' -and $env:ETG_LAB_REFACTOR_CASE -cnotin @('deploy_hooks','lifecycle_revive','map_teleport_dwell','exit_foyer_cleanup')) {
    throw 'Select cases through sweep\run_refactor_live_verify.ps1.'
}
if ($Scenario -in @('shrine_pair_sweep','chest_key_sweep','refactor_live_verify') -and -not $SkipCompare) {
    throw "Run sweep\run_$Scenario.ps1 for scenario-specific analysis."
}
if ($Scenario -eq 'pickup_sweep') {
    if (-not $SkipCompare) { throw 'Run sweep\run_pickup_sweep.ps1 for pickup-specific analysis.' }
    if (-not $PickupIds) { $PickupIds = '67,68,73,120,78' }
    $orderedPickupIds = @($PickupIds.Split(',') | ForEach-Object {
        $id = 0
        if ($_ -cnotmatch '^(0|[1-9][0-9]{0,9})$' -or -not [int]::TryParse($_, [ref]$id)) {
            throw "Invalid PickupObjectId: $_"
        }
        $id
    })
    if ($orderedPickupIds.Count -gt 64 -or @($orderedPickupIds | Select-Object -Unique).Count -ne $orderedPickupIds.Count) {
        throw 'Supply 1–64 distinct PickupObjectIds in order.'
    }
} elseif ($PickupIds) { throw '-PickupIds is only valid for pickup_sweep.' }
$previousP4Case = $env:ETG_LAB_P4_CASE
$previousSweepIds = $env:ETG_LAB_SWEEP_IDS
if ($Scenario -eq 'gun_p4') {
    if (-not $SkipCompare -or $P4Case -cnotin @('non_tk2d','charged_melee','lifecycle')) {
        throw 'Select a case through sweep\run_gun_p4.ps1 for P4 analysis.'
    }
    $orderedP4Ids = @($P4Ids.Split(',') | ForEach-Object {
        $id = 0
        if ($_ -cnotmatch '^(0|[1-9][0-9]{0,9})$' -or -not [int]::TryParse($_, [ref]$id)) {
            throw "Invalid P4 fixture ID: $_"
        }
        $id
    })
    if ($orderedP4Ids.Count -gt 64 -or @($orderedP4Ids | Select-Object -Unique).Count -ne $orderedP4Ids.Count) {
        throw 'Supply 1–64 distinct P4 fixture IDs in order.'
    }
} elseif ($P4Case -or $P4Ids) { throw '-P4Case and -P4Ids are only valid for gun_p4.' }
$previousPickupIds = $env:ETG_LAB_PICKUP_IDS
$previousShopCases = $env:ETG_LAB_SHOP_CASES
$previousCompanionCases = $env:ETG_LAB_COMPANION_CASES
if ($Scenario -eq 'companion_sweep') {
    if (-not $SkipCompare) { throw 'Use sweep\run_companion_sweep.ps1 for paired companion analysis.' }
    $allowed = @('simple_turtle','portable_turret','gatling_gull','payday')
    if (-not $PSBoundParameters.ContainsKey('CompanionCases')) {
        $CompanionCases = if ($previousCompanionCases) { $previousCompanionCases } else { $allowed -join ',' }
    }
    $selectedCompanions = $CompanionCases.Split(',')
    if (@($selectedCompanions | Where-Object { $_ -cnotin $allowed }).Count -or
        @($selectedCompanions | Select-Object -Unique).Count -ne $selectedCompanions.Count) {
        throw 'Invalid companion selection. Use sweep\run_companion_sweep.ps1.'
    }
} elseif ($CompanionCases) { throw '-CompanionCases is only valid for companion_sweep.' }
$previousArenaMode = $env:ETG_LAB_BOSS_ARENA_MODE
$previousArenaGuid = $env:ETG_LAB_BOSS_ARENA_GUID
if ($Scenario -eq 'shop_sweep') {
    if (-not $SkipCompare) { throw 'Use sweep\run_shop_sweep.ps1 for paired shop analysis.' }
    $allCases = @('shop_insuff_shells','shop_buy_dedup','shop_key_buy','shop_flynt_keypay')
    if (-not $PSBoundParameters.ContainsKey('ShopCases')) {
        $ShopCases = if ($previousShopCases) { $previousShopCases } else { $allCases -join ',' }
    }
    $orderedCases = @($allCases | Where-Object { $_ -cin $ShopCases.Split(',') })
    if (-not $orderedCases.Count -or ($orderedCases -join ',') -cne $ShopCases) {
        throw 'Invalid shop selection. Use sweep\run_shop_sweep.ps1.'
    }
    $driver = Join-Path $labRoot 'runner\DriverPlugin.cs'
    Assert-LocalPath $driver
    if ($orderedCases.Count -lt $allCases.Count -and [IO.File]::ReadAllText($driver) -cnotmatch '(?:ETG_LAB_|Env\(")SHOP_CASES"') {
        throw 'This Driver runs a fixed four-case suite. Refusing to launch extra cases.'
    }
} elseif ($ShopCases) { throw '-ShopCases is only valid for shop_sweep.' }
if ($Scenario -eq 'boss_arena_sweep') {
    if (-not $SkipCompare) { throw 'Use -SkipCompare and the boss arena analyzer, not compare_run.py.' }
    if (-not $PSBoundParameters.ContainsKey('BossArenaMode')) {
        $BossArenaMode = if ($previousArenaMode) { $previousArenaMode } else { 'large_arena' }
    }
    if (-not $PSBoundParameters.ContainsKey('BossArenaGuid')) { $BossArenaGuid = [string]$previousArenaGuid }
    if ($BossArenaMode -cnotin @('large_arena','catacombs','forge','bullethell','past_pilot')) {
        throw 'Invalid boss arena mode.'
    }
    if ($BossArenaGuid) {
        $guids = @($BossArenaGuid.Split(',') | ForEach-Object { $_.Trim().ToLowerInvariant() })
        if (($guids -notmatch '\A[0-9a-f]{32}\z').Count -or ($guids | Select-Object -Unique).Count -ne $guids.Count -or
            ($BossArenaMode -eq 'catacombs' -and $guids.Count -ne 1)) { throw 'Invalid boss arena GUID selection.' }
        $BossArenaGuid = $guids -join ','
    }
} elseif ($BossArenaMode -or $BossArenaGuid) { throw '-BossArenaMode and -BossArenaGuid are only valid for boss_arena_sweep.' }
$CandidateDll = [IO.Path]::GetFullPath($CandidateDll, $PWD.ProviderPath)
Assert-LocalPath $CandidateDll
if (-not $CandidateDll.StartsWith($modRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    -not (Test-Path -LiteralPath $CandidateDll -PathType Leaf)) { throw "Invalid candidate: $CandidateDll" }

$tempBase = [IO.Path]::GetFullPath($env:TEMP)
Assert-LocalPath $tempBase
if ($tempBase -match '\\(Steam|steamapps)(\\|$)') { throw 'Use isolated non-Steam TEMP.' }
$lockPath = Join-Path $tempBase 'etg-test-lab.lock'
Assert-LocalPath $lockPath
# The OS lock, not a racy PID lookup, is authoritative. A crashed owner releases
# its handle; an orphan file can only be reclaimed after exclusive open succeeds.
try {
    $lock = [IO.FileStream]::new($lockPath, [IO.FileMode]::OpenOrCreate,
        [IO.FileAccess]::ReadWrite, [IO.FileShare]::None, 4096, [IO.FileOptions]::DeleteOnClose)
} catch { throw "Cannot acquire exclusive ETG lab lock: $lockPath ($($_.Exception.Message))" }
$tempRun = $null
$claim = $null
$residual = $null
try {
$lock.SetLength(0)
$pidBytes = [Text.Encoding]::ASCII.GetBytes("$PID")
$lock.Write($pidBytes, 0, $pidBytes.Length)
$lock.Flush()
if ([Diagnostics.Process]::GetProcessesByName('EtG').Length -ne 0) {
    throw 'EtG already running; do not interrupt another session.'
}
$runs = Join-Path $labRoot 'runs'
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
if (-not $OutDir) { $OutDir = Join-Path $runs ($stamp + '_' + $Scenario) }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ne $runs -or [IO.Path]::GetFileName($OutDir) -notmatch '^[a-z0-9_-][a-z0-9_.-]*[a-z0-9_-]$') {
    throw 'OutDir must be a single named child of etg-test-lab\runs.'
}
Assert-LocalPath $OutDir
if (Test-Path -LiteralPath $OutDir) {
    if ($Scenario -eq 'gun_p4') { throw 'P4 requires a fresh OutDir.' }
    if (-not [IO.Directory]::Exists($OutDir) -or @(Get-ChildItem -LiteralPath $OutDir -Force).Count) { throw 'OutDir must be empty.' }
} else { $null = [IO.Directory]::CreateDirectory($OutDir) }
# Claim the canonical child even across different TEMP roots. Never reclaim an
# existing claim; keep it as a receipt so a delayed contender cannot reuse it.
Assert-LocalPath $OutDir
$claimPath = Join-Path $OutDir '.lab-claim'
try {
    $claim = [IO.FileStream]::new($claimPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
} catch { throw "Cannot exclusively claim OutDir: $OutDir ($($_.Exception.Message))" }
Assert-LocalPath $OutDir
if (@(Get-ChildItem -LiteralPath $OutDir -Force | Where-Object { $_.Name -ne '.lab-claim' }).Count) {
    throw 'OutDir changed during claim; use a new directory.'
}
$runId = if ($Scenario -eq 'gun_p4' -and $P4ClaimId) { $P4ClaimId } else { [guid]::NewGuid().ToString('N') }
$receipt = [Text.Encoding]::ASCII.GetBytes($runId)
$claim.Write($receipt, 0, $receipt.Length)
$claim.Flush()

function Write-NewEvidence([string]$Path, [string]$Text) {
    $file = [IO.FileStream]::new($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Text + [Environment]::NewLine)
        $file.Write($bytes, 0, $bytes.Length)
    } finally { $file.Dispose() }
}
$rtPath = Join-Path $tempBase ('etg-test-lab-' + $runId)
$null = New-Item -ItemType Directory -Path $rtPath
$tempRun = $rtPath
$binDir = Join-Path $tempRun 'bin'
$null = New-Item -ItemType Directory -Path $binDir
# Freeze exactly the candidate used by the compiler and both role copies.
$snapshot = Join-Path $binDir 'EtgMultiplayerMod.dll'
Copy-Item -LiteralPath $CandidateDll -Destination $snapshot
$modSha256 = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash

function Compile-ModPlugin([string[]]$CsPaths, [string]$OutDll, [bool]$RefMod) {
    $argsList = @(
        '/nologo','/noconfig','/nostdlib+','/utf8output','/langversion:5','/debug-','/target:library',
        "/out:$OutDll",
        "/r:$managed\mscorlib.dll","/r:$managed\System.dll","/r:$managed\System.Core.dll",
        "/r:$managed\UnityEngine.dll","/r:$managed\UnityEngine.CoreModule.dll",
        "/r:$managed\UnityEngine.ScreenCaptureModule.dll","/r:$managed\UnityEngine.ImageConversionModule.dll",
        "/r:$managed\Assembly-CSharp.dll","/r:$managed\Assembly-CSharp-firstpass.dll",
        "/r:$bepCore\BepInEx.dll","/r:$bepCore\0Harmony.dll"
    )
    if ($RefMod) { $argsList += "/r:$snapshot" }
    $argsList += $CsPaths
    & $csc @argsList
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $($CsPaths -join ', ')" }
}

$bgDll      = Join-Path $binDir 'ProbeBackgroundDesktop.dll'
$patcherDll = Join-Path $binDir 'ProbeSaveIsolationPatcher.dll'
$driverDll  = Join-Path $binDir 'DriverPlugin.dll'
$probeDll   = Join-Path $binDir 'RuntimeDiffProbe.dll'

& $csc /nologo /utf8output /langversion:5 /target:library "/out:$bgDll" (Join-Path $modRoot 'etg-test-lab\probes\ProbeBackgroundDesktop.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeBackgroundDesktop failed' }

& $csc /nologo /noconfig /nostdlib+ /utf8output /langversion:5 /debug- /target:library `
    "/out:$patcherDll" `
    "/r:$managed\mscorlib.dll" "/r:$managed\System.dll" "/r:$managed\System.Core.dll" `
    "/r:$bepCore\Mono.Cecil.dll" `
    (Join-Path $modRoot 'etg-test-lab\probes\ProbeSaveIsolationPatcher.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeSaveIsolationPatcher failed' }

$driverSources = @(Get-ChildItem -LiteralPath (Join-Path $labRoot 'runner') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$probeSources = foreach ($source in 'CheeseGoopProbe.cs','ChestVolleyProbe.cs','PerfOutlineProbe.cs','GunNoSpriteWitness.cs','RuntimeDiffProbe.cs') {
    Join-Path $labRoot "probes\$source"
}
Compile-ModPlugin $driverSources $driverDll $true
Compile-ModPlugin $probeSources $probeDll $false

Add-Type -Path $bgDll

function New-RoleRuntime([string]$RoleName) {
    $rt   = Join-Path $tempRun $RoleName
    $bep  = Join-Path $rt 'BepInEx'
    $save = Join-Path $rt 'save'
    $null = New-Item -ItemType Directory -Path "$bep\plugins","$bep\patchers","$bep\config", $save, "$rt\save-legacy" -Force
    Copy-Item "$bepCore" "$bep\core" -Recurse -Force
    Copy-Item -LiteralPath $snapshot -Destination "$bep\plugins\EtgMultiplayerMod.dll" -Force
    Copy-Item $driverDll "$bep\plugins\DriverPlugin.dll" -Force
    Copy-Item $probeDll "$bep\plugins\RuntimeDiffProbe.dll" -Force
    Copy-Item $patcherDll "$bep\patchers\ProbeSaveIsolationPatcher.dll" -Force
    [IO.File]::WriteAllText((Join-Path $rt 'generation-probe-owned.txt'), $tempRun)
    return @{
        Rt = $rt; Bep = $bep; Save = $save;
        Events = (Join-Path $rt 'events.ndjson');
        State  = (Join-Path $rt 'driver-state.json');
        UnityLog = (Join-Path $rt 'unity.log');
        BepLog = (Join-Path $bep 'LogOutput.log')
    }
}

[IO.File]::WriteAllText((Join-Path $tempRun 'lab-owned.txt'), $tempRun)
if ($Scenario -in @('gun_sweep','synergy_sweep','item_sweep','enemy_sweep','pickup_sweep','shrine_sell_sweep','shrine_pair_sweep','chest_key_sweep','shop_sweep','boss_arena_sweep','companion_sweep','refactor_live_verify')) { Write-NewEvidence (Join-Path $tempRun 'sweep-output.txt') $OutDir }
$hostRt = New-RoleRuntime 'host'
$cliRt  = New-RoleRuntime 'client'
if ($Scenario -eq 'gun_sweep' -and $Gunslinger) { Write-NewEvidence (Join-Path $tempRun 'gunslinger.test') $runId }
if (($Scenario -eq 'gun_sweep' -and $ShotTrace) -or $Scenario -eq 'gun_p4') {
    foreach ($runtime in $hostRt, $cliRt) { Write-NewEvidence (Join-Path $runtime.Rt 'shot-trace.test') $runId }
}
if ($Mode -eq 'desktop' -and $Scenario -in 'gun_sweep','gun_goop','gun_p4') {
    Write-NewEvidence (Join-Path $tempRun 'capture.test') $runId
}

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
$runnerError = $null
$hostExit  = -1
$cliExit   = -1

try {
    $env:ETG_LAB_RUN_ID = $runId
    $env:ETG_LAB_SCENARIO = $Scenario
    $env:ETG_LAB_SEED = "$Seed"
    $env:ETG_LAB_TIMEOUT_SEC = "$TimeoutSec"
    if ($Scenario -eq 'gun_p4') {
        $env:ETG_LAB_P4_CASE = $P4Case
        $env:ETG_LAB_SWEEP_IDS = $orderedP4Ids -join ','
    }
    if ($Scenario -eq 'pickup_sweep') { $env:ETG_LAB_PICKUP_IDS = $orderedPickupIds -join ',' }
    if ($Scenario -eq 'shop_sweep') { $env:ETG_LAB_SHOP_CASES = $ShopCases }
    if ($Scenario -eq 'companion_sweep') { $env:ETG_LAB_COMPANION_CASES = $CompanionCases }
    if ($Scenario -eq 'boss_arena_sweep') {
        $env:ETG_LAB_BOSS_ARENA_MODE = $BossArenaMode
        $env:ETG_LAB_BOSS_ARENA_GUID = $BossArenaGuid
    }

    $env:ETG_LAB_ROLE = 'host'
    $env:ETG_LAB_OUT_DIR = $hostRt.Rt
    $env:ETG_LAB_EVENTS_FILE = $hostRt.Events
    $env:ETG_LAB_DRIVER_STATE_FILE = $hostRt.State
    $hostArgs = "$modeFlags --doorstop-enable true --doorstop-target `"$($hostRt.Bep)\core\BepInEx.Preloader.dll`" -etgm-probe-save-dir `"$($hostRt.Save)`" -etgm-listen $hostPort -etgm-autohost -logFile `"$($hostRt.UnityLog)`""
    # Fail closed on enumeration errors; only "no matching name" means zero.
    try { $existing = @(Get-Process -Name EtG -ErrorAction Stop) }
    catch {
        if ($_.FullyQualifiedErrorId -ne 'NoProcessFoundForGivenName,Microsoft.PowerShell.Commands.GetProcessCommand') { throw }
        $existing = @()
    }
    if ($existing.Count -ne 0) { throw 'EtG started during setup; leaving that session untouched.' }
    $hostOwner = [ProbeBackgroundDesktop]::Start((Join-Path $gameRoot 'EtG.exe'), $hostArgs, $gameRoot)

    $listening = $false
    # Wait up to 60s for Host UDP Listening in BepInEx log
    $listenDeadline = [DateTime]::UtcNow.AddSeconds(60)
    while ([DateTime]::UtcNow -lt $listenDeadline) {
        if ($hostOwner.Process.HasExited) { throw "Host exited before readiness: $($hostOwner.Process.ExitCode)" }
        if (Test-Path -LiteralPath $hostRt.BepLog) {
            $txt = Get-Content -LiteralPath $hostRt.BepLog -Raw -ErrorAction SilentlyContinue
            if ($txt -and $txt.Contains('link=Listening') -and (Test-Path -LiteralPath $hostRt.State)) {
                $status = Get-Content -LiteralPath $hostRt.State -Raw | ConvertFrom-Json
                if ($status.ready -eq $true -and $status.stage -eq 'host_ready') { $listening = $true; break }
                if ($status.stage -eq 'scenario_failed') { throw 'Host driver failed before readiness.' }
            }
        }
        Start-Sleep -Milliseconds 300
    }

    if (-not $listening -or $hostOwner.Process.HasExited) { throw 'Host not ready; client not started.' }
    $env:ETG_LAB_ROLE = 'client'
    $env:ETG_LAB_OUT_DIR = $cliRt.Rt
    $env:ETG_LAB_EVENTS_FILE = $cliRt.Events
    $env:ETG_LAB_DRIVER_STATE_FILE = $cliRt.State
    $cliArgs = "$modeFlags --doorstop-enable true --doorstop-target `"$($cliRt.Bep)\core\BepInEx.Preloader.dll`" -etgm-probe-save-dir `"$($cliRt.Save)`" -etgm-listen $cliPort -etgm-connect 127.0.0.1:$hostPort -logFile `"$($cliRt.UnityLog)`""
    if ($hostOwner.Process.HasExited) { throw "Host exited before client start." }
    $cliOwner = [ProbeBackgroundDesktop]::Start((Join-Path $gameRoot 'EtG.exe'), $cliArgs, $gameRoot)

    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSec + 20)
    while ([DateTime]::UtcNow -lt $deadline) {
        if ($hostOwner.Process.HasExited -and $cliOwner.Process.HasExited) { break }
        Start-Sleep -Milliseconds 400
    }

    if ($hostOwner.Process.HasExited) { $hostExit = $hostOwner.Process.ExitCode }
    if ($cliOwner.Process.HasExited)  { $cliExit  = $cliOwner.Process.ExitCode }
    if (-not $hostOwner.Process.HasExited -or -not $cliOwner.Process.HasExited) { throw 'Duo timeout.' }
} catch {
    $runnerError = $_.Exception.Message
} finally {
    # Dispose closes only this job's handles. Never kill by name, PID or command-line substring.
    foreach ($owner in @($hostOwner, $cliOwner)) {
        if ($null -ne $owner) {
            try { $owner.Dispose() } catch { $runnerError = "Owned job cleanup: $($_.Exception.Message)" }
        }
    }
    $check = [Diagnostics.Stopwatch]::StartNew()
    do {
        try { $residual = [Diagnostics.Process]::GetProcessesByName('EtG').Length }
        catch { $residual = $null; $runnerError = "EtG count unavailable: $($_.Exception.Message)"; break }
        if ($residual -eq 0 -or $check.ElapsedMilliseconds -ge 5000) { break }
        Start-Sleep -Milliseconds 100
    } while ($true)
    Assert-LocalPath $OutDir
    $checkpoint = Join-Path $tempRun 'checkpoint.json'
    if ($Scenario -eq 'gun_sweep' -and (Test-Path -LiteralPath $checkpoint -PathType Leaf)) {
        Assert-LocalPath $checkpoint
        [IO.File]::Copy($checkpoint, (Join-Path $OutDir 'checkpoint.json'), $false)
    }
    foreach ($roleName in 'host', 'client') {
        $rt = if ($roleName -eq 'host') { $hostRt } else { $cliRt }
        if ($Mode -eq 'desktop' -and $Scenario -in 'gun_sweep','gun_goop','gun_p4') {
            foreach ($image in Get-ChildItem -LiteralPath $rt.Rt -Filter 'view_*.png' -File) {
                Assert-LocalPath $image.FullName
                [IO.File]::Copy($image.FullName, (Join-Path $OutDir "$roleName.$($image.Name)"), $false)
            }
        }
        $sources = @{ 'events.ndjson' = $rt.Events; 'driver.json' = $rt.State; 'BepInEx.log' = $rt.BepLog; 'unity.log' = $rt.UnityLog }
        $sources['site7_summary.ndjson'] = $rt.Events + '.site7_summary.ndjson'
        foreach ($suffix in $sources.Keys) {
            if (Test-Path -LiteralPath $sources[$suffix] -PathType Leaf) {
                [IO.File]::Copy($sources[$suffix], (Join-Path $OutDir "$roleName.$suffix"), $false)
            }
        }
    }
}
$sw.Stop()
Write-Output "RESIDUAL_ETG=$residual"

$runObj = [ordered]@{
    scenario = $Scenario
    mode = $Mode
    candidateDll = $CandidateDll
    modSha256 = $modSha256
    runnerError = $runnerError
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
if ($Scenario -eq 'refactor_live_verify') {
    $runObj['refactorCase'] = $env:ETG_LAB_REFACTOR_CASE
    $runObj['timeoutSec'] = $TimeoutSec
}
if ($Scenario -eq 'gun_p4') {
    $runObj['runId'] = $runId
    $runObj['p4Case'] = $P4Case
    $runObj['p4Ids'] = $orderedP4Ids
    $runObj['timeoutSec'] = $TimeoutSec
}
if ($Scenario -eq 'pickup_sweep') { $runObj['pickupIds'] = $orderedPickupIds }
if ($Scenario -eq 'shop_sweep') { $runObj['shopCases'] = $orderedCases }
if ($Scenario -eq 'companion_sweep') { $runObj['companionCases'] = $selectedCompanions }
if ($Scenario -eq 'boss_arena_sweep') {
    $runObj['bossArenaMode'] = $BossArenaMode
    $runObj['bossArenaGuid'] = $BossArenaGuid
}
$runJsonPath = Join-Path $OutDir 'run.json'
Write-NewEvidence $runJsonPath ($runObj | ConvertTo-Json -Depth 5)

Write-Output ("=== E2E DUO DONE: scenario={0} elapsed={1}s hostExit={2} clientExit={3} residual={4} ===" -f $Scenario, $runObj.elapsedSec, $hostExit, $cliExit, $residual)
Write-Output "OutDir: $OutDir"

if ($runnerError -or $null -eq $residual -or $residual -ne 0 -or $hostExit -ne 0 -or $cliExit -ne 0) {
    Write-Warning "Invalid duo: $runnerError (see run.json)"
    exit 2
}
if (-not $SkipCompare) {
    $cmp = Join-Path $labRoot 'compare\compare_run.py'
    $report = & python $cmp --run-dir $OutDir --scenario $Scenario --out -
    $compareExit = $LASTEXITCODE
    if (-not $report) { throw 'Comparator returned no report.' }
    Write-NewEvidence (Join-Path $OutDir 'result.json') ($report -join [Environment]::NewLine)
    Write-Output $report
    exit $compareExit
}
exit 0
} finally {
    try {
        Remove-Item Env:ETG_LAB_RUN_ID, Env:ETG_LAB_ROLE, Env:ETG_LAB_SCENARIO, Env:ETG_LAB_OUT_DIR, Env:ETG_LAB_EVENTS_FILE, Env:ETG_LAB_DRIVER_STATE_FILE, Env:ETG_LAB_SEED, Env:ETG_LAB_TIMEOUT_SEC -ErrorAction SilentlyContinue
        if ($Scenario -eq 'gun_p4') {
            $env:ETG_LAB_P4_CASE = $previousP4Case
            $env:ETG_LAB_SWEEP_IDS = $previousSweepIds
        }
        if ($Scenario -eq 'pickup_sweep') {
            if ($null -eq $previousPickupIds) { Remove-Item Env:ETG_LAB_PICKUP_IDS -ErrorAction SilentlyContinue }
            else { $env:ETG_LAB_PICKUP_IDS = $previousPickupIds }
        }
        if ($Scenario -eq 'shop_sweep') { $env:ETG_LAB_SHOP_CASES = $previousShopCases }
        if ($Scenario -eq 'companion_sweep') { $env:ETG_LAB_COMPANION_CASES = $previousCompanionCases }
        if ($Scenario -eq 'boss_arena_sweep') {
            $env:ETG_LAB_BOSS_ARENA_MODE = $previousArenaMode
            $env:ETG_LAB_BOSS_ARENA_GUID = $previousArenaGuid
        }
        if ($tempRun -and $residual -eq 0) {
            Assert-LocalPath $tempRun
            if ([IO.File]::ReadAllText((Join-Path $tempRun 'lab-owned.txt')) -eq $tempRun) {
                Remove-Item -LiteralPath $tempRun -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    } finally {
        try { if ($null -ne $claim) { $claim.Dispose() } }
        finally { $lock.Dispose() }
    }
}
