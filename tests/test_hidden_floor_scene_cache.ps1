#requires -Version 7.0
param(
    [switch]$Baseline, [switch]$FirstStaggered, [switch]$Previous, [switch]$FloorSnapshot,
    [string]$GameRoot,
    [ValidateSet('none', 'seal-only', 'allow-even-revision', 'box-revision')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
if (@($Baseline, $FirstStaggered, $Previous, $FloorSnapshot).Where({ $_ }).Count -gt 1) { throw 'Choose only one reference version.' }
$root = Split-Path -Parent $PSScriptRoot
$revision = if ($Baseline) { 'abb850f009a863ea70c8adb1cf8d04c124e6ffe3' } elseif ($FirstStaggered) { '2aed280925f6fb9fc8d015f404ebc16d3d4fb6e1' } elseif ($Previous) { '31e4cd65' } elseif ($FloorSnapshot) { '2957d096' }
if ($revision -and $NegativeControl -ne 'none') { throw 'Negative controls require the current source.' }
if ($NegativeControl -eq 'box-revision' -and !$GameRoot) { throw 'The boxing control requires -GameRoot for Cecil.' }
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
    if (!$revision) { $cache = "#define SCENE_REQUEST_CACHE`n$cache`n" + (Get-Product 'src/EtgMultiplayerFloorScenes.cs') }
    $cache = "#define HOT_PATHS`n$cache"
    $bossTick = Get-Method TickBossFlawlessTracking
    $anchor = $null
    $expectedFailure = $null
    switch ($NegativeControl) {
        'seal-only' {
            $anchor = [regex]::Match($bossTick, '(?s)byte remoteDoorRevision;\s*if \(!room\.IsSealed && \(.*?\) continue;').Value
            $replacement = 'if (!room.IsSealed) continue;'
            $expectedFailure = 'odd remote seal tracks client-only boss participation'
        }
        'allow-even-revision' {
            $anchor = '|| (remoteDoorRevision & 1) == 0'
            $replacement = ''
            $expectedFailure = 'even remote revision does not start boss tracking'
        }
        'box-revision' {
            $anchor = 'room.GetActiveEnemies('
            $replacement = 'GC.KeepAlive((object)room.IsSealed); room.GetActiveEnemies('
            $expectedFailure = 'Boss hot path contains IL Box'
        }
    }
    if ($NegativeControl -ne 'none') {
        if (!$anchor -or !$bossTick.Contains($anchor)) { throw "Missing mutation anchor: $NegativeControl" }
        $bossTick = $bossTick.Replace($anchor, $replacement)
    }
    $members += "`n$bossTick`n" + (Get-Method TickRemoteYellowChamberCharmed)
    $members += "`n" + [regex]::Match($src, '(?ms)^        private sealed class BossFlawlessRoomState\b.*?^        \}').Value
    $members += "`n" + (([regex]::Matches($src, '(?m)^        private (?:readonly )?[^\r\n]+\b(?:bossFlawlessRooms|bossFlawlessEnemiesScratch|remoteYellowChamberFloor|remoteYellowChamberCharmed|remoteYellowChamberSlotsScratch)\s*=[^;]+;') | ForEach-Object Value) -join "`n")
}
$binding = "namespace EtgMultiplayer { using System; using System.Collections.Generic; using UnityEngine; public partial class EtgMultiplayerPlugin { $members } }"
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HiddenFloorSceneCacheTests.cs'))
$rules = Get-Product 'src/EtgMultiplayerMasteryHiddenFloorRules.cs'
$typeDefinition = "$cache`n$fixture`n$binding`n$rules"
if ($GameRoot -and !$revision) {
    Add-Type -LiteralPath (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
    $output = Join-Path $root ('H1ItemsHotPaths-' + [guid]::NewGuid().ToString('N') + '.dll')
    try {
        Add-Type -TypeDefinition $typeDefinition -CompilerOptions @('/langversion:5', '/nowarn:0414') -OutputAssembly $output -WarningAction SilentlyContinue
        $module = [Mono.Cecil.ModuleDefinition]::ReadModule($output)
        try {
            $tick = $module.GetType('EtgMultiplayer.EtgMultiplayerPlugin').Methods | Where-Object Name -eq 'TickBossFlawlessTracking'
            foreach ($instruction in $tick.Body.Instructions) {
                if ($instruction.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Box) { throw 'Boss hot path contains IL Box' }
                if ($instruction.Operand -is [Mono.Cecil.MethodReference] -and
                    $instruction.Operand.DeclaringType.FullName -match '^(System\.(Reflection|Linq)(\.|$)|System\.(Type|Activator|Delegate|RuntimeTypeHandle)$|HarmonyLib\.)') {
                    throw "Boss hot path calls $($instruction.Operand.FullName)"
                }
            }
            Write-Output 'PASS Cecil: extracted Boss tick has no boxing, reflection or LINQ calls'
        } finally { $module.Dispose() }
        $fixtureType = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($output)).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    } catch {
        if ($NegativeControl -ne 'box-revision' -or $_.Exception.Message -ne $expectedFailure) { throw }
        Write-Output "PASS negative control $NegativeControl rejected: $expectedFailure"
        return
    } finally {
        if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
    }
} else {
    Add-Type -TypeDefinition $typeDefinition -CompilerOptions @('/langversion:5', '/nowarn:0414') -WarningAction SilentlyContinue
    $fixtureType = [EtgMultiplayer.EtgMultiplayerPlugin]
}
$fixtureType::RunCacheFixture([bool]$Baseline, [bool]$FirstStaggered)
if (!$Baseline -and !$FirstStaggered) {
    try {
        $fixtureType::RunHotPathsFixture([bool]$Previous, !$revision)
    } catch {
        if ($NegativeControl -eq 'none' -or $_.Exception.InnerException.Message -ne $expectedFailure) { throw }
        Write-Output "PASS negative control $NegativeControl rejected: $expectedFailure"
        return
    }
}
if ($NegativeControl -ne 'none') { throw "Negative control was not detected: $NegativeControl" }
