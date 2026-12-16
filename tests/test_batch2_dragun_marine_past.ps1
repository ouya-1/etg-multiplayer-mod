function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = "Stop"
$Repo = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $Repo "build\EtgMultiplayerMod.dll"
if (-not (Test-Path $dll)) { throw "Missing $dll" }

$passed = 0
function Assert-True([bool]$cond, [string]$msg) {
    if (-not $cond) { throw "ASSERT FAILED: $msg" }
    $script:passed++
}

# Static & source invariants for Batch 2
$modSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerMod.cs') -Raw
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatProjectiles"') "CombatProjectiles isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatPlayerShots"') "CombatPlayerShots isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatPlayerMeshes"') "CombatPlayerMeshes isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatRocketsCompat"') "CombatRocketsCompat isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("BossSync"') "BossSync isolated"
Assert-True ($modSrc -match 'UPDATE-EXC phase=') "Rate-limited UPDATE-EXC logger present"

$bossSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerBosses.cs') -Raw
Assert-True ($bossSrc -match 'actor\.sprite\.renderer != null && actor\.sprite\.renderer\.enabled') "Body renderer guarded"
Assert-True ($bossSrc -match 'shadow\.renderer != null && shadow\.renderer\.enabled') "Shadow renderer guarded"
Assert-True ($bossSrc -match 'LogUpdatePhaseException\("BossParts"') "BossParts isolated"
Assert-True ($bossSrc -match 'LogUpdatePhaseException\("BossChildren"') "BossChildren isolated"
Assert-True ($bossSrc -match 'LogUpdatePhaseException\("BossState"') "BossState isolated"

$projSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerProjectileNativeCapture.cs') -Raw
Assert-True ($projSrc -match 'projectile\.baseData != null \? projectile\.baseData\.damage : 0\.5f') "ReadHostProjectile baseData guarded"
Assert-True ($projSrc -match 'synthesizedVelocity = delta / readDt;') "ManualControl velocity synthesis present"
Assert-True ($projSrc -match 'deltaSqr > 0\.0001f && deltaSqr <= 25f') "ManualControl teleport delta capped"
Assert-True ($projSrc -match 'synthesizedWallVelocity\s*\?\s*synthesizedVelocity') "ManualControl velocity avoids double timeScale"
Assert-True ($projSrc -match 'state\.hostPaused = true;[\s\S]{0,220}state\.hostLastReadPos = \(Vector2\)state\.position;') "Pause refreshes hostLastReadPos"

$bsgSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerBigShotgunPresentation.cs') -Raw
Assert-True ($bsgSrc -match 'if \(local\.Sprite == null \|\| local\.Sprite\.transform == null\) continue;') "BigShotgun Sprite guarded"

$roomSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerRooms.cs') -Raw
Assert-True ($roomSrc -match 'bool liveBossFallback = enemies == 0 && room\.IsSealed && HasLiveBossInRoom\(room\);') "HasLiveBossInRoom gated by room.IsSealed"
Assert-True ($roomSrc -match 'bool hasAnyActive = room\.HasActiveEnemies\(RoomHandler\.ActiveEnemyType\.All\) \|\| liveBossFallback;') "flags bit 4 synced with liveBossFallback"
Assert-True ($roomSrc -match '!actor\.IgnoreForRoomClear && !actor\.IsHarmlessEnemy[\s\S]{0,120}actor\.healthHaver\.IsBoss') "HasLiveBossInRoom filters non-boss / harmless / ignored"

$pastSrc = Get-Content (Resolve-EtgmSrc $Repo 'EtgMultiplayerPastSceneVisual.cs') -Raw
Assert-True ($pastSrc -match 'FallbackShadersFor\(string name\)') "Shader fallback helper present"
Assert-True ($pastSrc -match 'Mobile/Particles/Multiply') "Particles/Multiply fallback includes Mobile/Particles/Multiply"
Assert-True ($pastSrc -match 'Legacy Shaders/Particles/Multiply') "Particles/Multiply fallback includes Legacy Shaders/Particles/Multiply"
Assert-True (-not ($pastSrc -match 'FallbackShadersFor[\s\S]{0,300}Particles/Alpha Blended')) "Multiply fallback does not mix incompatible Alpha Blended"
Assert-True ($pastSrc -match 'pastSceneShaders\.Record\(fb, fbShader, now\)') "Fallback cached under fallback key without poisoning exact key"

Write-Host "BATCH2_TESTS_OK passed=$passed"
