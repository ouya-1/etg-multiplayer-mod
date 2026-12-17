#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Specs = '',
    [ValidateSet('Pilot','Actives','PassivesCompanions','PassivesAll')]
    [string]$Suite = 'Pilot',
    [ValidateSet('Host','Client')]
    [string]$ActorRole = 'Host',
    [ValidateSet('','enemy','corpse')]
    [string]$TargetMode = '',
    [ValidateRange(0,99)][int]$ShardIndex = 0,
    [ValidateRange(1,100)][int]$ShardCount = 1,
    [string]$OutDir = '',
    [ValidateRange(1,3600)][int]$TimeoutSec = 180,
    [string]$CandidateDll = '',
    [ValidateRange(1,2147483647)][int]$Seed = 892748981
)
$ErrorActionPreference = 'Stop'
if ($ShardIndex -ge $ShardCount) { throw "ShardIndex ($ShardIndex) must be < ShardCount ($ShardCount)." }
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$catalog = Join-Path $lab 'catalog\catalog.json'
$analyzer = Join-Path $PSScriptRoot 'analyze_item_sweep.py'

# Quarantined item IDs (floor warps, irreversible run/inventory mutations, death-trigger/quest items)
$quarantineIds = @(
    306, 449, 573, 625, 356, # EscapeRope, TeleporterPrototype, ChestTeleporter, Drill, Lockpicks
    239, 276, 485, 291, 637, 77, 525, # DuctTape, Spice, Orange, MeatBun, GungeonEgg, SupplyDrop, LamentBox
    412, 351, 409, 272, 203, # FriendshipCookie, ArcaneGunpowder, Television, IronCoin, Cigarettes
    311, 489, 451, 243, 244, 245, 246, 247, 248, 316, 467, 468, 469, 470, 471, 664, # Clone, GunSoul, Pig, RatNotes, RatKey, MasterRounds, BabyMimic
    137, 296, 418, 429, 497, 501, 575, 578, # Self-destructing maps/blueprints (Map, Blueprints) & Sprun
    187, 473 # Pilot starter passives (Disarming Personality, Hidden Compartment) already owned by Host at spawn
)

if (!$Specs) {
    if ($Suite -eq 'Pilot') {
        # Active: 64 Potion of Lead Skin (shield), 63 Medkit (heal); Passive: 300 Dog (companion), 249 Owl (orbital), 241 Scattershot (proj mod)
        $Specs = 'active:64,active:63,passive:300,passive:249,passive:241'
    } else {
        $catObj = Get-Content -Raw -LiteralPath $catalog | ConvertFrom-Json
        $gen = [Collections.Generic.List[string]]::new()
        if ($Suite -eq 'Actives') {
            foreach ($x in ($catObj.active_items | Sort-Object pickupObjectId)) {
                if ($quarantineIds -contains [int]$x.pickupObjectId) { continue }
                $gen.Add("active:$($x.pickupObjectId)")
            }
        } elseif ($Suite -eq 'PassivesCompanions') {
            $compTypes = @('CompanionItem','PlayerOrbitalItem','IounStoneOrbitalItem')
            foreach ($x in ($catObj.passive_items | Sort-Object pickupObjectId)) {
                if ($quarantineIds -contains [int]$x.pickupObjectId) { continue }
                if ($compTypes -contains $x.type) { $gen.Add("passive:$($x.pickupObjectId)") }
            }
        } elseif ($Suite -eq 'PassivesAll') {
            foreach ($x in ($catObj.passive_items | Sort-Object pickupObjectId)) {
                if ($quarantineIds -contains [int]$x.pickupObjectId) { continue }
                $gen.Add("passive:$($x.pickupObjectId)")
            }
        }
        $sliced = [Collections.Generic.List[string]]::new()
        for ($i = 0; $i -lt $gen.Count; $i++) {
            if (($i % $ShardCount) -eq $ShardIndex) { $sliced.Add($gen[$i]) }
        }
        if ($sliced.Count -eq 0) { throw "No specs selected for Suite=$Suite Shard=$ShardIndex/$ShardCount" }
        $Specs = $sliced -join ','
    }
}

$seen = [Collections.Generic.HashSet[string]]::new()
$specsArray = @(foreach ($s in $Specs.Split(',')) {
    $s = $s.Trim()
    if ($s -notmatch '^(active|passive):(0|[1-9][0-9]*)$') { throw "Invalid item spec: $s" }
    if (!$seen.Add($s)) { throw "Duplicate item spec: $s" }
    $s
})
$Specs = $specsArray -join ','

if (!$OutDir) {
    $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + "_item_sweep_${Suite}_${ActorRole}_s${ShardIndex}of${ShardCount}")
}
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of lab\runs.' }

$prevSpec = $env:ETG_LAB_ITEM_SPEC
$prevActor = $env:ETG_LAB_ITEM_ACTOR
$prevTarget = $env:ETG_LAB_ITEM_TARGET
$env:ETG_LAB_ITEM_SPEC = $Specs
$env:ETG_LAB_ITEM_ACTOR = $ActorRole.ToLowerInvariant()
if (!$TargetMode -and $Specs -eq 'active:662') { $TargetMode = 'enemy' }
$env:ETG_LAB_ITEM_TARGET = $TargetMode.ToLowerInvariant()
try {
    & $launcher -Scenario item_sweep -Mode headless -TimeoutSec $TimeoutSec -OutDir $OutDir -SkipCompare -CandidateDll $CandidateDll -Seed $Seed
    $launchExit = $LASTEXITCODE
} finally {
    if ($null -eq $prevSpec) { Remove-Item Env:ETG_LAB_ITEM_SPEC -ErrorAction SilentlyContinue }
    else { $env:ETG_LAB_ITEM_SPEC = $prevSpec }
    if ($null -eq $prevActor) { Remove-Item Env:ETG_LAB_ITEM_ACTOR -ErrorAction SilentlyContinue }
    else { $env:ETG_LAB_ITEM_ACTOR = $prevActor }
    if ($null -eq $prevTarget) { Remove-Item Env:ETG_LAB_ITEM_TARGET -ErrorAction SilentlyContinue }
    else { $env:ETG_LAB_ITEM_TARGET = $prevTarget }
}

Write-Host "Launcher exit=$launchExit OutDir=$OutDir"
python $analyzer --run-dir $OutDir --catalog $catalog --specs $Specs --suite $Suite --actor-role $ActorRole.ToLowerInvariant() --shard-index $ShardIndex --shard-count $ShardCount --launcher-exit $launchExit --seed $Seed
exit $LASTEXITCODE
