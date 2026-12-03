#requires -Version 7.0
param([switch]$Baseline, [switch]$FirstStaggered, [switch]$Previous, [switch]$FloorSnapshot)
$ErrorActionPreference = 'Stop'
if (@($Baseline, $FirstStaggered, $Previous, $FloorSnapshot).Where({ $_ }).Count -gt 1) { throw 'Choose only one reference version.' }
$root = Split-Path -Parent $PSScriptRoot
$revision = if ($Baseline) { 'abb850f009a863ea70c8adb1cf8d04c124e6ffe3' } elseif ($FirstStaggered) { '2aed280925f6fb9fc8d015f404ebc16d3d4fb6e1' } elseif ($Previous) { '31e4cd65' } elseif ($FloorSnapshot) { '2957d096' }
function Get-Product([string]$path) {
    if (!$revision) { return [IO.File]::ReadAllText((Join-Path $root $path)) }
    $text = (git -C $root show "${revision}:$path") -join "`n"
    if ($LASTEXITCODE) { throw "Cannot read ${revision}:$path" }
    $text
}
$src = Get-Product 'src/EtgMultiplayerMasteryHiddenFloor.cs'
function Get-Method([string]$name) {
    $m = [regex]::Match($src, "(?ms)^        private (?:static )?\w+ $name\([^)]*\)\s*\{.*?^        \}")
    if (!$m.Success) { throw "Cannot bind product method $name" }
    $m.Value
}
# Run the real tick, eligibility, eight wake loops and the independent sell request. Only
# check the four transition inputs here: the fixture does not execute any level transitions.
$entryInputs = [regex]::Matches((Get-Method TickRemoteHiddenFloorEntries), 'i < (?:cached|hiddenFloorCache\.)(\w+)\.Length') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object
if (($entryInputs -join ',') -ne 'CrestDoors,HellDragZones,SecretInteractables,SellCells') {
    throw "Unexpected transition consumers: $entryInputs"
}
$methods = 'TickMasteryAndHiddenFloor', 'TryLivingRemotePos', 'AnyLivingRemoteInRoom', 'WakeOccupiedHiddenFloorRooms', 'WakeSellCellBeforePickupDropPrefix', 'ClearMasteryAndHiddenFloorState'
$members = ($methods | ForEach-Object { Get-Method $_ }) -join "`n"
if (!$revision) {
    $floorFields = [regex]::Match($src, '(?ms)^        private int remoteMimicPassiveTrackedFloor\b.*?(?=^        private void InstallMasteryAndHiddenFloorHooks)').Value
    $clearState = Get-Method ClearMasteryAndHiddenFloorState
    $members += "`n" + (([regex]::Matches($floorFields, '(?m)^        private [^\r\n]+;') |
        Where-Object {
            $field = [regex]::Match($_.Value, '\s(\w+)\s*(?:=|;)').Groups[1].Value
            $_.Value -notmatch '\bremoteYellowChamber(?:Floor|Charmed|SlotsScratch)\b' -and
                $clearState -match ('\b' + $field + '\b')
        } |
        ForEach-Object Value) -join "`n")
}
if ($Baseline) {
    $cache = "#define BASELINE`n"
    $members += "`n" + ([regex]::Matches($src, '(?m)^        private (?:\w+\[\] cached\w+ = new \w+\[0\]|int hiddenFloorCacheFloor = int.MinValue|float nextHiddenFloorCacheAt);') -join "`n")
    $members += "`n" + (Get-Method RefreshHiddenFloorCacheIfNeeded)
} elseif ($FirstStaggered) {
    $cache = "#define FIRST_STAGGERED`n" + (Get-Product 'src/EtgMultiplayerHiddenFloorSceneCache.cs')
} else {
    $cache = Get-Product 'src/EtgMultiplayerHiddenFloorSceneCache.cs'
    $members += "`n" + [regex]::Match($src, '(?m)^        private readonly HiddenFloorSceneCache hiddenFloorCache = [^;]+;').Value
    $members += "`n" + (Get-Method TickHiddenFloorForLivingRemotes) + "`n" + (Get-Method WakeSellCellsInRoom)
    if (!$Previous) {
        $cache = "#define FLOOR_SNAPSHOT`n$cache"
        $members += "`n" + [regex]::Match($src, '(?m)^        private bool hiddenFloorHadLivingRemote;').Value
    }
    if (!$revision) { $cache = "#define SCENE_REQUEST_CACHE`n$cache" }
    $cache = "#define HOT_PATHS`n$cache"
    $members += "`n" + ((@('TickBossFlawlessTracking', 'TickRemoteYellowChamberCharmed') | ForEach-Object { Get-Method $_ }) -join "`n")
    $members += "`n" + [regex]::Match($src, '(?ms)^        private sealed class BossFlawlessRoomState\b.*?^        \}').Value
    $members += "`n" + (([regex]::Matches($src, '(?m)^        private (?:readonly )?[^\r\n]+\b(?:bossFlawlessRooms|bossFlawlessEnemiesScratch|remoteYellowChamberFloor|remoteYellowChamberCharmed|remoteYellowChamberSlotsScratch)\s*=[^;]+;') | ForEach-Object Value) -join "`n")
}
$binding = "namespace EtgMultiplayer { using System; using System.Collections.Generic; using UnityEngine; public partial class EtgMultiplayerPlugin { $members } }"
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HiddenFloorSceneCacheTests.cs'))
$rules = Get-Product 'src/EtgMultiplayerMasteryHiddenFloorRules.cs'
Add-Type -TypeDefinition "$cache`n$fixture`n$binding`n$rules" -CompilerOptions '/nowarn:0414' -WarningAction SilentlyContinue
[EtgMultiplayer.EtgMultiplayerPlugin]::RunCacheFixture([bool]$Baseline, [bool]$FirstStaggered)
if (!$Baseline -and !$FirstStaggered) {
    [EtgMultiplayer.EtgMultiplayerPlugin]::RunHotPathsFixture([bool]$Previous)
}
