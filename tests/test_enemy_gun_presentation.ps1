#requires -Version 7.0
<#
Ticket #235 (tests-only candidate A): offline runner for the enemy/boss held-gun
fire/reload/muzzle observation subset.

Data flow (plan v2 §7.1):
  tests/gun-sync/cases.json  ->  manifest.txt (TSV, deterministic)
  manifest.txt + copied read-only inputs  ->  tests/EnemyGunPresentationTests.cs (C#5, csc 4.0)
  fixture output  ->  result.json (productAcceptance=false, nativeNotRun=true)

Modes:
  default      parse -> manifest -> compile -> run assertions -> 10 negative controls
  -CompileOnly compile only, then run the four pure-text negative controls (6/7/9/10);
               result.json carries compileOnly=true and no testExit.

Output root is hardwired to <worktree>/build/lane-235-a1/offline/enemy-gun-<label>-<timestamp>;
the run directory must not exist, ancestor reparse points are rejected, and any write that
would land under local/ or src/ throws.  This runner never starts the game and never writes
to the main tree or to project/local.
#>
[CmdletBinding()]
param(
    [string]$Label = 'candidate',
    [switch]$CompileOnly,
    [string]$CasesPath = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label: use ^[A-Za-z0-9-]+$' }

$project = Split-Path -Parent $PSScriptRoot
$offlineRoot = Join-Path $project 'build\lane-235-a1\offline'
$laneRoot = Join-Path $project 'build\lane-235-a1'
$runStamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$run = Join-Path $offlineRoot ('enemy-gun-' + $Label + '-' + $runStamp)
if (Test-Path -LiteralPath $run) { throw "Evidence directory already exists: $run" }

function Assert-OfflinePath([string]$Path, [string]$Root) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path is outside the offline evidence root: $full"
    }
    foreach ($forbidden in @('local', 'src')) {
        $forbiddenRoot = [IO.Path]::GetFullPath((Join-Path $project $forbidden)).TrimEnd('\') + '\'
        if ($full.StartsWith($forbiddenRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Write path is forbidden (lands under $forbidden/): $full"
        }
    }
    $current = $full
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $current" }
        }
        $current = [IO.Path]::GetDirectoryName($current)
    }
    return $full
}

$null = Assert-OfflinePath $run $offlineRoot

# ---- inputs -------------------------------------------------------------------------
if (!$CasesPath) { $CasesPath = Join-Path $PSScriptRoot 'gun-sync\cases.json' }
$CasesPath = (Resolve-Path -LiteralPath $CasesPath).Path
$catalog = Get-Content -LiteralPath $CasesPath -Raw | ConvertFrom-Json -Depth 40
if ($catalog.schema -ne 1) { throw 'Unsupported gun fixture catalog schema.' }
$case = @($catalog.cases | Where-Object id -CEQ 'gun-sync/enemy-gun-events')
if ($case.Count -ne 1) { throw 'Case gun-sync/enemy-gun-events is missing or duplicated.' }
$case = $case[0]
if ([int]$case.issue -ne 235) { throw 'Case issue is not 235.' }

$inputFiles = @(
    'tests/gun-sync/cases.json',
    'tests/GunSyncFixtureActions.cs',
    'tests/GunSyncFixtureObservers.cs',
    'tests/GunSyncFixture.cs',
    'tests/run_gun_sync_fixture.ps1',
    'tests/analyze_gun_sync_fixture.ps1',
    'tests/test_weapon_presentation.ps1'
)
$inputRows = [Collections.Generic.List[object]]::new()
foreach ($relative in $inputFiles) {
    $path = Join-Path $project $relative
    if (!(Test-Path -LiteralPath $path)) { throw "Missing read-only input: $relative" }
    $inputRows.Add([pscustomobject]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant() })
}

# PREREG §2 keeps the shared-gate base/landing SHA; the fixture compares the live hash
# against this record so a rebase only updates the PREREG, never this runner.
$preregPath = Join-Path $laneRoot 'PREREG-235-a1.md'
if (!(Test-Path -LiteralPath $preregPath)) { throw "PREREG is missing: $preregPath" }
$preregGate = $null
foreach ($line in ([IO.File]::ReadAllLines($preregPath))) {
    if ($line -notmatch 'tests/test_weapon_presentation\.ps1') { continue }
    $hashes = @([regex]::Matches($line, '\b[0-9A-Fa-f]{64}\b') | ForEach-Object { $_.Value })
    if ($hashes.Count -gt 0) { $preregGate = $hashes[$hashes.Count - 1] }
}
if (!$preregGate) { throw 'PREREG shared-gate SHA256 record is missing.' }

# declaredUncovered: exactly U1-U12 (plan §9).  Every reason carries a file:line fragment.
$declaredUncovered = @(
    [pscustomobject]@{ id = 'U1'; reason = '敌人 0x10 无相位/事件字节且 16B 已满（Mod.cs:150、EnemyChildPoseWire.cs:9-10）；footer PhaseReload 只玩家（Weapons.cs:591-610）' },
    [pscustomobject]@{ id = 'U2'; reason = 'Gun.cs:4976-4986 只在主机枪实例上发生；客机无消费者' },
    [pscustomobject]@{ id = 'U3'; reason = '每发 SpawnAtPosition（Gun.cs:3315）只在主机；#217 明确排除敌人枪（Weapons.cs:3195-3201）' },
    [pscustomobject]@{ id = 'U4'; reason = '需 operation 起止边（Gun.cs:3313-3320/:3183-3187）；玩家通道 per-slot（GunPresentation.cs:204-214）' },
    [pscustomobject]@{ id = 'U5'; reason = '枪帧无字段；0x10 frame 是身体（Mod.cs:3544-3548）' },
    [pscustomobject]@{ id = 'U6'; reason = 'EnemyDatabase.GetOrLoadByName 只实机可判；夹具 fail-closed（Actions.cs:417-421）' },
    [pscustomobject]@{ id = 'U7'; reason = '只有 Beholster prefab 内 BeholsterTentacleController（BeholsterTentacleController.cs:145-152）存在时才成立' },
    [pscustomobject]@{ id = 'U8'; reason = '走 volleyShootVfx（AIShooter.cs:253-255/:281-283/:487-501），客机无通道' },
    [pscustomobject]@{ id = 'U9'; reason = 'Gun.HandleOutOfAmmo 可移库存（Gun.cs:3262），AI ammo 无限（AIShooter.cs:576）⇒ 实机路径未知' },
    [pscustomobject]@{ id = 'U10'; reason = '需实机（prometheus）；本票只读+离线（截图入口每 1s：GunSyncFixtureObservers.cs:894-899）' },
    [pscustomobject]@{ id = 'U11'; reason = '冻结范围只确认 AIShooter/PlayerHandController（EnemyVisuals.cs:24）' },
    [pscustomobject]@{ id = 'U12'; reason = '是否都有 AIShooter（初始化/枪库存：AIShooter.cs:565-596）、是否换枪：只读不可判' }
)

# ---- manifest -----------------------------------------------------------------------
$caseCount = @($catalog.cases).Count
$guns = @($case.gunIds | Sort-Object { [int]$_ })
$variants = @($case.variants)
$bindings = @($case.variantBindings)
$manifestLines = [Collections.Generic.List[string]]::new()
$manifestLines.Add(('case' + "`t" + $case.id + "`t" + [int]$case.issue + "`t" + (@($case.ownerRoles) -join ',') +
    "`t" + ([bool]$case.enemyGuidAllowed).ToString().ToLowerInvariant() +
    "`t" + ([bool]$case.nativeExecuted).ToString().ToLowerInvariant() +
    "`t" + $guns.Count + "`t" + $variants.Count + "`t" + $bindings.Count))
$manifestLines.Add('catalog' + "`t" + $caseCount)
foreach ($gunId in $guns) { $manifestLines.Add('gun' + "`t" + [int]$gunId) }
foreach ($variant in $variants) { $manifestLines.Add('variant' + "`t" + $variant) }
foreach ($variant in $variants) {
    foreach ($binding in @($bindings | Where-Object { $_.variant -ceq $variant } | Sort-Object { [int]$_.gunId })) {
        $manifestLines.Add('binding' + "`t" + $binding.variant + "`t" + [int]$binding.gunId + "`t" +
            $binding.enemyClass + "`t" + $binding.enemyName + "`t" + [int]$binding.shouldUseGunReload + "`t" +
            $binding.resourceIdentity + "`t" + $binding.guidResolution)
    }
}
$limitations = (@($case.limitations) | Where-Object { $_ }) -join ' | '
$manifestLines.Add('limitations' + "`t" + $limitations)
foreach ($entry in $declaredUncovered) {
    $manifestLines.Add('declaredUncovered' + "`t" + $entry.id + "`t" + $entry.reason)
}
foreach ($row in $inputRows) { $manifestLines.Add('input' + "`t" + $row.path + "`t" + $row.sha256) }
$manifestLines.Add('prereg-shared-gate' + "`t" + $preregGate)
$manifestLines.Add('lane-write' + "`t" + '2' + "`t" + 'tests/EnemyGunPresentationTests.cs' + "`t" + 'tests/test_enemy_gun_presentation.ps1')

# ---- evidence layout ----------------------------------------------------------------
$null = New-Item -ItemType Directory -Path $run
$null = Assert-OfflinePath $run $offlineRoot
$inputsDir = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputsDir
$null = Assert-OfflinePath $inputsDir $offlineRoot
foreach ($row in $inputRows) {
    $source = Join-Path $project $row.path
    $destination = Join-Path $inputsDir ([IO.Path]::GetFileName($row.path))
    $null = Assert-OfflinePath $destination $offlineRoot
    Copy-Item -LiteralPath $source -Destination $destination
}
$manifestPath = Join-Path $run 'manifest.txt'
$null = Assert-OfflinePath $manifestPath $offlineRoot
$manifestText = ($manifestLines -join "`n") + "`n"
[IO.File]::WriteAllText($manifestPath, $manifestText, [Text.UTF8Encoding]::new($false))

# ---- compile (C#5, csc 4.0) ---------------------------------------------------------
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw "csc 4.0 is missing: $csc" }
$testFile = Join-Path $PSScriptRoot 'EnemyGunPresentationTests.cs'
if (!(Test-Path -LiteralPath $testFile)) { throw "Fixture source is missing: $testFile" }
$compiledDir = Join-Path $run 'compiled'
$null = New-Item -ItemType Directory -Path $compiledDir
$null = Assert-OfflinePath $compiledDir $offlineRoot
$exe = Join-Path $compiledDir 'EnemyGunPresentationTests.exe'
$compileLog = Join-Path $run 'compile.log'
$fixtureLog = Join-Path $run 'fixture.log'
$compileArgs = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/target:exe',
    ('/out:' + $exe),'/reference:System.dll','/reference:System.Core.dll',$testFile)
$compileWatch = [Diagnostics.Stopwatch]::StartNew()
$compileOutput = & $csc @compileArgs 2>&1
$compileExit = $LASTEXITCODE
$compileWatch.Stop()
[IO.File]::WriteAllText($compileLog, ((@($compileOutput) | Out-String) + "`nexit=$compileExit`n"), [Text.UTF8Encoding]::new($false))

$compiledBytes = 0
$compiledSha256 = ''
if (Test-Path -LiteralPath $exe) {
    $compiledBytes = (Get-Item -LiteralPath $exe).Length
    $compiledSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToUpperInvariant()
}

$groups = [ordered]@{}
foreach ($group in 'A','B','C','D','E','F') { $groups[$group] = [ordered]@{ total = 0; passed = 0; failed = 0 } }
$negativeControls = [Collections.Generic.List[object]]::new()
$fixtureExit = $null
$fixtureOutput = @()
$fixtureWatch = [Diagnostics.Stopwatch]::StartNew()
if ($compileExit -eq 0) {
    if ($CompileOnly) { $fixtureOutput = & $exe '--negatives-only' $inputsDir 2>&1 }
    else { $fixtureOutput = & $exe $manifestPath $inputsDir 2>&1 }
    $fixtureExit = $LASTEXITCODE
}
$fixtureWatch.Stop()
[IO.File]::WriteAllText($fixtureLog, ((@($fixtureOutput) | Out-String) + "`nexit=$fixtureExit`n"), [Text.UTF8Encoding]::new($false))

foreach ($line in @($fixtureOutput)) {
    $fields = ([string]$line) -split "`t"
    if ($fields.Count -eq 4 -and $fields[0] -ceq 'CHECK') {
        $group = $fields[1]; $result = $fields[3]
        if (!$groups.Contains($group)) { continue }
        $groups[$group].total++
        if ($result -ceq 'PASS') { $groups[$group].passed++ } else { $groups[$group].failed++ }
    }
    elseif ($fields.Count -eq 3 -and $fields[0] -ceq 'NEGCTL') {
        $negativeControls.Add([pscustomobject]@{ name = $fields[1]; expected = 'FAIL'; observed = $fields[2] })
    }
}
$weakNegativeControls = @($negativeControls | Where-Object { $_.observed -cne 'FAIL' }).Count
$checksTotal = 0; $checksFailed = 0
foreach ($group in $groups.Keys) { $checksTotal += $groups[$group].total; $checksFailed += $groups[$group].failed }
$compileOnlyPassed = $false
if ($CompileOnly) {
    # Pure-text negative controls only; no assertion groups, no testExit.
    $compileOnlyPassed = ($compileExit -eq 0 -and $fixtureExit -eq 0 -and $negativeControls.Count -ge 4 -and $weakNegativeControls -eq 0)
}

# The compiled binary is a regenerable artefact: record its identity, then remove it.
$compiledRemoved = $false
if (Test-Path -LiteralPath $exe) {
    Remove-Item -LiteralPath $exe -Force
    $compiledRemoved = -not (Test-Path -LiteralPath $exe)
}

$counters = [ordered]@{
    label = $Label
    catalogCases = $caseCount
    guns = $guns.Count
    variants = $variants.Count
    bindings = $bindings.Count
    declaredUncovered = $declaredUncovered.Count
    inputs = $inputRows.Count
    checksTotal = $checksTotal
    checksFailed = $checksFailed
    negativeControls = $negativeControls.Count
    negativeControlsWeak = $weakNegativeControls
    compileMs = [int]$compileWatch.ElapsedMilliseconds
    fixtureMs = [int]$fixtureWatch.ElapsedMilliseconds
    compiledBytes = [long]$compiledBytes
    compiledSha256 = $compiledSha256
    compiledRemoved = $compiledRemoved
    preregSharedGateRecorded = [bool]$preregGate
}
$boundaries = 'Offline-only gate: no native Unity execution, no product acceptance; productAcceptance=false and nativeNotRun=true. ' +
    'Declared UNCOVERED U1-U12 remain UNCOVERED (no enemy gun fire/reload/muzzle wire or product consumer exists).'
$result = [ordered]@{
    label = $Label
    runRoot = $run
    compileExit = $compileExit
    groups = $groups
    negativeControls = $negativeControls
    counters = $counters
    inputs = @($inputRows)
    declaredUncovered = @($declaredUncovered)
    nativeNotRun = $true
    nativeUnityExecution = $false
    productAcceptance = $false
    boundaries = $boundaries
}
if ($CompileOnly) { $result.compileOnly = $true } else { $result.testExit = $fixtureExit }
$resultPath = Join-Path $run 'result.json'
$null = Assert-OfflinePath $resultPath $offlineRoot
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $resultPath -Encoding utf8

$failed = ($compileExit -ne 0)
if ($CompileOnly) { $failed = $failed -or (-not $compileOnlyPassed) }
else { $failed = $failed -or ($fixtureExit -ne 0) -or ($checksFailed -ne 0) -or ($weakNegativeControls -ne 0) }

if ($failed) {
    Write-Output ('OFFLINE_ENEMY_GUN_PRESENTATION_FAIL ' + $run)
    throw 'Enemy gun presentation offline gate failed; evidence retained.'
}
Write-Output ('OFFLINE_ENEMY_GUN_PRESENTATION_PASS ' + $run)
