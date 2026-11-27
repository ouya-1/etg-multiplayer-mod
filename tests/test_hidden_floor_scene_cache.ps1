#requires -Version 7.0
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$mastery = 'src/EtgMultiplayerMasteryHiddenFloor.cs'
if ($Baseline) {
    $src = (git -C $root show "abb850f009a863ea70c8adb1cf8d04c124e6ffe3:$mastery") -join "`n"
    if ($LASTEXITCODE) { throw 'Cannot read the pre-1903 baseline.' }
} else {
    $src = [IO.File]::ReadAllText((Join-Path $root $mastery))
}
function Get-Method([string]$name) {
    $m = [regex]::Match($src, "(?ms)^        private (?:static )?\w+ $name\([^)]*\)\s*\{.*?^        \}")
    if (!$m.Success) { throw "Cannot bind product method $name" }
    $m.Value
}
# Run the real tick, eligibility, eight wake loops and the independent sell request. Only
# check the four transition inputs here: the fixture does not execute any level transitions.
$entryInputs = [regex]::Matches((Get-Method TickRemoteHiddenFloorEntries), 'i < (cached\w+)\.Length') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object
if (($entryInputs -join ',') -ne 'cachedCrestDoors,cachedHellDragZones,cachedSecretInteractables,cachedSellCells') {
    throw "Unexpected transition consumers: $entryInputs"
}
$methods = 'TickMasteryAndHiddenFloor', 'TryLivingRemotePos', 'AnyLivingRemoteInRoom', 'WakeOccupiedHiddenFloorRooms', 'WakeSellCellBeforePickupDropPrefix'
$members = ($methods | ForEach-Object { Get-Method $_ }) -join "`n"
if ($Baseline) {
    $cache = ''
    $members += "`n" + ([regex]::Matches($src, '(?m)^        private (?:\w+\[\] cached\w+ = new \w+\[0\]|int hiddenFloorCacheFloor = int.MinValue|float nextHiddenFloorCacheAt);') -join "`n")
    $members += "`n" + (Get-Method RefreshHiddenFloorCacheIfNeeded)
} else {
    $cache = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerHiddenFloorSceneCache.cs'))
}
$binding = "namespace EtgMultiplayer { using UnityEngine; public partial class EtgMultiplayerPlugin { $members } }"
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HiddenFloorSceneCacheTests.cs'))
Add-Type -TypeDefinition "$cache`n$fixture`n$binding" -WarningAction SilentlyContinue
[EtgMultiplayer.EtgMultiplayerPlugin]::RunCacheFixture([bool]$Baseline)
