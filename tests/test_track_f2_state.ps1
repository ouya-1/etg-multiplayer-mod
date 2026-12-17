#requires -Version 7.0
# Scoped C# 5 differential. No Unity/game DLLs, output files or deployment.
param([string]$Revision = '38454ccd')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Plugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    foreach ($diag in $tree.GetDiagnostics()) { if ($diag.Severity -eq 'Error') { throw $diag.ToString() } }
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
}
function Fields($owner) {
    $map = @{}
    foreach ($member in $owner.Members) {
        if ($member.Kind() -ne 'FieldDeclaration' -or $member.Modifiers.Text -contains 'static' -or
            $member.Modifiers.Text -contains 'const') { continue }
        foreach ($v in $member.Declaration.Variables) {
            $map.Add($v.Identifier.Text, "$($member.Modifiers.Text -contains 'readonly') $($member.Declaration.Type) $($v.Initializer.Value)")
        }
    }
    $map
}
function Logic($owner, $skip) {
    foreach ($m in $owner.Members) {
        if ($m.Kind() -eq 'ClassDeclaration' -and $m.Identifier.Text -ceq $skip) { continue }
        if ($m.Kind() -ne 'FieldDeclaration' -or $m.Modifiers.Text -contains 'const' -or
            $m.Modifiers.Text -contains 'static') { $m.ToString() }
    }
}
$files = 'EtgMultiplayerMineCart','MineCartSeats','EtgMultiplayerDoorLock','EtgMultiplayerShrines','EtgMultiplayerChestCarry'
$counts = 61,25,38,19,18
$base = @()
$current = @()
$net = 0
for ($i = 0; $i -lt $files.Length; $i++) {
    $path = "src/World/$($files[$i]).cs"
    $old = git -C $root show "$($Revision):$path"
    if ($LASTEXITCODE) { throw "Missing $Revision $path" }
    $a = Read-Plugin ($old -join [char]10)
    $b = Read-Plugin ([IO.File]::ReadAllText((Join-Path $root $path)).Replace([string][char]13,''))
    $base += $a
    $current += $b
    $type = ($files[$i] -replace '^EtgMultiplayer','') + 'State'
    $ref = [char]::ToLowerInvariant($type[0]).ToString() + $type.Substring(1)
    $nested = @($b.Members | Where-Object { $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type })
    $before = Fields $a
    $after = Fields $b
    if ($nested.Count -ne 1 -or $nested[0].Modifiers.ToString() -cne 'private sealed' -or
        $after[$ref] -cne "True $type new $type()" -or !$b.ToString().Contains("private readonly $type $ref = new $type();")) {
        throw "Invalid container: $path"
    }
    $inner = Fields $nested[0]
    if ($inner.Count -ne $counts[$i] -or $after.Count + $inner.Count -ne $before.Count + 1) { throw "Count $path" }
    foreach ($name in $before.Keys) {
        if ($inner.ContainsKey($name)) { $sig = $inner[$name] } else { $sig = $after[$name] }
        if ($before[$name] -cne $sig) { throw "Changed declaration or initializer: $name" }
    }
    $oldLogic = (Logic $a '') -join [char]10
    $newLogic = (Logic $b $type) -join [char]10
    if ($oldLogic -cne $newLogic.Replace("$ref.",'')) { throw "Changed logic: $path" }
    foreach ($name in $inner.Keys) {
        if (($newLogic -creplace '//[^\n]*','') -cmatch ('(?<!' + $ref + '\.)\b' + $name + '\b')) { throw "Unqualified: $name" }
    }
    $net += $before.Count - $after.Count
    "$type fields $($before.Count) -> $($after.Count), moved=$($inner.Count)"
}

# Compile real session/door/seat resets, duplicate observations, transaction IDs and floor-load branches.
$fixture = @'
using System;
using System.Collections.Generic;
namespace F2FixtureScope {
namespace UnityEngine { public class Object {} }
class Vector2 {} class SerializedPath {} class Dungeon {} class RoomHandler {}
class SpeculativeRigidbody {} class IntVector2 {} class DungeonDoorController {}
class GameObject {} class InteractableLock {} class CheckpointNativeContext {}
class MineCartController { public int GetInstanceID() { return 3; } }
class GameManager { public static bool HasInstance; public static GameManager Instance; public object PrimaryPlayer; }
class ChestTeleporterItem { public object LastOwner; }
class CachedChestData {} class NpcPersonalChestData : CachedChestData {}
class ChestCarryWire { public class Record {} }
class Time { public const float unscaledTime = 12f; }
public class F2Fixture {
    class MineCartHandle {} class EmptyCartAuthState {} class PendingDoorLockRequest {}
    class PendingDoorLockState {} class PendingDoorLockApply {}
    bool IsClient = true;
    int hostFloorCounter = 3;
    List<CachedChestData> ChestCarryChestos(ChestTeleporterItem item) { return null; }
    bool LocalHasDoubleTeleporters(object o) { return false; }
    void RegisterHostLocalCarry(object i, object s, bool b) {}
    void ReleaseLocalCartRole(object p) {}
    // PRODUCT
    public string Run() {
        var cart = new MineCartController();
        var trace = new List<object> { M.cartSavedKnockbackMultiplier, D.ratLairSpecialKeyItemId, D.doorSnapshotFloor };
        for (int i = 0; i < 2; i++) {
            cartRestateCalls[3] = 6;
            trace.Add(CartRestateCallDelta(1, cart));
            trace.Add(CartRestateCallDelta(1, cart));
            T.cartSeatRidden.Add(2);
            T.cartSeatPlayers = 3;
            D.doorSnapshotFloor = 9;
            D.doorStateOrder.Add(4);
            ClearMineCartState();
            ClearDoorLockState();
            trace.Add(T.cartSeatRidden.Count);
            trace.Add(T.cartSeatPlayers);
            trace.Add(D.doorStateOrder.Count);
            trace.Add(D.doorSnapshotFloor);
            trace.Add(NextShrineTxn());
            OnChestCarryFloorLoaded(null);
            trace.Add(C.chestCarryReannouncePending);
            trace.Add(C.chestCarryReannounceAt);
        }
        return string.Join("|", trace);
    }
}
}
'@
$selected = 'ClearMineCartState','ClearMineCartSeats','ClearDoorLockState','CartRestateCallDelta','NextShrineTxn','OnChestCarryFloorLoaded'
$otherFields = 'MineCartRoleNone','ChestCarryReannounceDelay','ChestCarryFloorPlanDelay','cartInstanceInitialKey','cartInstanceInitialPath','cartSeatManagedList','cartRiders','cartDrivers','cartPoseStep','cartRestateFrame','cartRestateCount','cartRestateCalls','cartRestateBails','cartRestateLastFrame','mineCartHandles','mineCartMissAt','cartSeatPendingStaticStart','cartSeatDriftSince','ratRefundPendingById','pendingDoorStates','doorStateById','doorObjectById','applyingDoorState','chestCarryFloor','chestCarryPlanAt','chestCarryScratch'
function Probe($plugins, $label) {
    $members = foreach ($p in $plugins) {
        foreach ($m in $p.Members) {
            if ($m.Kind() -eq 'MethodDeclaration' -and $m.Identifier.Text -cin $selected) { $m.ToString() }
            if ($m.Kind() -eq 'FieldDeclaration' -and $m.Declaration.Variables[0].Identifier.ValueText -cin $otherFields) { $m.ToString() }
        }
    }
    $source = $fixture.Replace('F2Fixture',"F2$label")
    $prefix = 'M.','T.','D.','S.','C.'
    for ($i = 0; $i -lt 5; $i++) {
        $type = ($files[$i] -replace '^EtgMultiplayer','') + 'State'
        $ref = [char]::ToLowerInvariant($type[0]).ToString() + $type.Substring(1)
        $state = $current[$i].Members | Where-Object { $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type }
        if ($label -eq 'After') {
            $members += $state.ToString()
            $members += "private readonly $type $ref = new $type();"
            $source = $source.Replace($prefix[$i],"$ref.")
        } else {
            $names = Fields $state
            foreach ($f in $plugins[$i].Members) {
                if ($f.Kind() -ne 'FieldDeclaration') { continue }
                foreach ($v in $f.Declaration.Variables) {
                    if ($names.ContainsKey($v.Identifier.Text)) { $members += "private $($f.Declaration.Type) $v;" }
                }
            }
            $source = $source.Replace($prefix[$i],'')
        }
    }
    $code = $source.Replace('// PRODUCT', ($members -join [char]10))
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
    (New-Object "F2${label}Scope.F2$label").Run()
}
$left = Probe $base Before
$right = Probe $current After
if (!$left -or $left -cne $right -or $net -ne 156) { throw "Differential failed: $left vs $right" }
"PASS net=$net; C#5 offline trace=$right"
