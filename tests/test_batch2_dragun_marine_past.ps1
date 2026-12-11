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
$modSrc = Get-Content (Join-Path $Repo "src\EtgMultiplayerMod.cs") -Raw
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatProjectiles"') "CombatProjectiles isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatPlayerShots"') "CombatPlayerShots isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatPlayerMeshes"') "CombatPlayerMeshes isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("CombatRocketsCompat"') "CombatRocketsCompat isolated"
Assert-True ($modSrc -match 'LogUpdatePhaseException\("BossSync"') "BossSync isolated"
Assert-True ($modSrc -match 'UPDATE-EXC phase=') "Rate-limited UPDATE-EXC logger present"

$bossSrc = Get-Content (Join-Path $Repo "src\EtgMultiplayerBosses.cs") -Raw
Assert-True ($bossSrc -match 'actor\.sprite\.renderer != null && actor\.sprite\.renderer\.enabled') "Body renderer guarded"
Assert-True ($bossSrc -match 'shadow\.renderer != null && shadow\.renderer\.enabled') "Shadow renderer guarded"
Assert-True ($bossSrc -match 'LogUpdatePhaseException\("BossParts"') "BossParts isolated"
Assert-True ($bossSrc -match 'LogUpdatePhaseException\("BossChildren"') "BossChildren isolated"
Assert-True ($bossSrc -match 'LogUpdatePhaseException\("BossState"') "BossState isolated"

$projSrc = Get-Content (Join-Path $Repo "src\EtgMultiplayerProjectiles.cs") -Raw
Assert-True ($projSrc -match 'projectile\.baseData != null \? projectile\.baseData\.damage : 0\.5f') "ReadHostProjectile baseData guarded"
Assert-True ($projSrc -match 'rawVelocity = delta / readDt;') "ManualControl velocity synthesis present"

$bsgSrc = Get-Content (Join-Path $Repo "src\EtgMultiplayerBigShotgunPresentation.cs") -Raw
Assert-True ($bsgSrc -match 'if \(local\.Sprite == null \|\| local\.Sprite\.transform == null\) continue;') "BigShotgun Sprite guarded"

$roomSrc = Get-Content (Join-Path $Repo "src\EtgMultiplayerRooms.cs") -Raw
Assert-True ($roomSrc -match 'if \(enemies == 0 && HasLiveBossInRoom\(room\)\) enemies = 1;') "HasLiveBossInRoom guards portal boss room-clear"

$pastSrc = Get-Content (Join-Path $Repo "src\EtgMultiplayerPastSceneVisual.cs") -Raw
Assert-True ($pastSrc -match 'FallbackShadersFor\(string name\)') "Shader fallback helper present"
Assert-True ($pastSrc -match 'Mobile/Particles/Multiply') "Particles/Multiply fallback includes Mobile/Particles/Multiply"
Assert-True ($pastSrc -match 'Particles/Alpha Blended') "Particles/Multiply fallback includes Particles/Alpha Blended"

Write-Host "BATCH2_TESTS_OK passed=$passed"
