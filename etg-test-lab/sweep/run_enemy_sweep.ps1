#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Guids = '',
    [ValidateSet('Pilot','NormalEnemies','BossesPilot')]
    [string]$Suite = 'Pilot',
    [ValidateRange(0,99)][int]$ShardIndex = 0,
    [ValidateRange(1,100)][int]$ShardCount = 1,
    [string]$OutDir = '',
    [ValidateRange(1,3600)][int]$TimeoutSec = 180
)
$ErrorActionPreference = 'Stop'
if ($ShardIndex -ge $ShardCount) { throw "ShardIndex ($ShardIndex) must be < ShardCount ($ShardCount)." }
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$catalog = Join-Path $lab 'catalog\catalog.json'
$analyzer = Join-Path $PSScriptRoot 'analyze_enemy_sweep.py'

# Exclude container-bound mimics, boss-tab/room-scripted actors, dummy/pit-only actors from generic Floor-1 room spawn
$excludePatterns = @('Mimic','Boss','DraGun','Lich','Rat','Wallmonger','Dummy','Tank','MineFlayer','HighPriest','KillPillars','Cannonbalrog','Treadnaught','OldKing','Agunim','Gunon','Turret','Pit','Phaser','GripMaster')

if (!$Guids) {
    $catObj = Get-Content -Raw -LiteralPath $catalog | ConvertFrom-Json
    if ($Suite -eq 'Pilot') {
        $pilotNames = @('BulletMan','Blobulon','Blizzbulon','BulletKin_Red','ShotgunKin_Red','ShotgunKin_Blue','RubberKin','Bullat')
        $picked = [Collections.Generic.List[string]]::new()
        foreach ($n in $pilotNames) {
            $m = $catObj.enemies | Where-Object { $_.name -eq $n -and $_.isNormalEnemy -and -not $_.isInBossTab } | Select-Object -First 1
            if ($m -and $picked.Count -lt 5) { $picked.Add([string]$m.myGuid) }
        }
        if ($picked.Count -lt 5) {
            foreach ($e in ($catObj.enemies | Sort-Object myGuid)) {
                if ($e.isNormalEnemy -and -not $e.isInBossTab -and ($picked -notcontains $e.myGuid)) {
                    $bad = $false
                    foreach ($pat in $excludePatterns) { if ($e.name -match $pat) { $bad = $true; break } }
                    if (!$bad) { $picked.Add([string]$e.myGuid) }
                }
                if ($picked.Count -ge 5) { break }
            }
        }
        $Guids = $picked -join ','
    } elseif ($Suite -eq 'NormalEnemies') {
        $gen = [Collections.Generic.List[string]]::new()
        foreach ($e in ($catObj.enemies | Sort-Object myGuid)) {
            if (-not $e.isNormalEnemy -or $e.isInBossTab) { continue }
            $bad = $false
            foreach ($pat in $excludePatterns) { if ($e.name -match $pat) { $bad = $true; break } }
            if ($bad) { continue }
            $gen.Add([string]$e.myGuid)
        }
        $sliced = [Collections.Generic.List[string]]::new()
        for ($i = 0; $i -lt $gen.Count; $i++) {
            if (($i % $ShardCount) -eq $ShardIndex) { $sliced.Add($gen[$i]) }
        }
        if ($sliced.Count -eq 0) { throw "No guids selected for Suite=$Suite Shard=$ShardIndex/$ShardCount" }
        $Guids = $sliced -join ','
    } elseif ($Suite -eq 'BossesPilot') {
        $bossNames = @('BulletKing','GatlingGull','TriggerTwins_Smiley')
        $picked = [Collections.Generic.List[string]]::new()
        foreach ($n in $bossNames) {
            $m = $catObj.bosses | Where-Object { $_.name -match $n } | Select-Object -First 1
            if ($m) { $picked.Add([string]$m.myGuid) }
        }
        if ($picked.Count -eq 0) { throw 'No bosses matched BossesPilot.' }
        $Guids = $picked -join ','
    }
}

$seen = [Collections.Generic.HashSet[string]]::new()
$guidsArray = @(foreach ($g in $Guids.Split(',')) {
    $g = $g.Trim()
    if ($g -notmatch '^[0-9a-fA-F]{32}$') { throw "Invalid enemy guid: $g" }
    if (!$seen.Add($g)) { throw "Duplicate enemy guid: $g" }
    $g
})
$Guids = $guidsArray -join ','

if (!$OutDir) {
    $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + "_enemy_sweep_${Suite}_s${ShardIndex}of${ShardCount}")
}
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of lab\runs.' }

$prevGuids = $env:ETG_LAB_ENEMY_GUIDS
$env:ETG_LAB_ENEMY_GUIDS = $Guids
try {
    & $launcher -Scenario enemy_sweep -Mode headless -TimeoutSec $TimeoutSec -OutDir $OutDir -SkipCompare
    $launchExit = $LASTEXITCODE
} finally {
    if ($null -eq $prevGuids) { Remove-Item Env:ETG_LAB_ENEMY_GUIDS -ErrorAction SilentlyContinue }
    else { $env:ETG_LAB_ENEMY_GUIDS = $prevGuids }
}

Write-Host "Launcher exit=$launchExit OutDir=$OutDir"
python $analyzer --run-dir $OutDir --catalog $catalog --guids $Guids --suite $Suite --shard-index $ShardIndex --shard-count $ShardCount
exit $LASTEXITCODE
