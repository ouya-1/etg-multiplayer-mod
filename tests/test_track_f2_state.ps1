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
# Replay only the reviewed owner-migration hunks backwards, in memory. Compare each
# live postimage before replacing it: neither the working copy nor a moving HEAD
# supplies expected code. All other live lines remain for the original differential.
function Project-PriorOwners([string]$root,[string]$file,[string]$source) {
    $path=[IO.Path]::GetRelativePath($root,$file).Replace('\','/')
    $delta=@(git --no-optional-locks -C $root diff --no-ext-diff --no-textconv --no-color --unified=0 380f8a1a 57ca09e67 -- $path)
    if ($LASTEXITCODE) {throw "Cannot inspect owner migration: $path"}
    $changes=@(); $h=$null
    foreach ($line in $delta) {
        if ($line -cmatch '^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@') {
            $n=if($Matches[2] -eq '0'){[int]$Matches[1]}else{[int]$Matches[1]-1}
            $h=@{At=$n; Before=[Collections.Generic.List[string]]::new(); After=[Collections.Generic.List[string]]::new()}
            $changes+=,$h
        } elseif($h -and $line.StartsWith('+')) {$h.After.Add($line.Substring(1))}
        elseif($h -and $line.StartsWith('-')) {$h.Before.Add($line.Substring(1))}
    }
    $lines=[Collections.Generic.List[string]]::new([string[]]($source.Replace([string][char]13,'').Split([char]10)))
    for($k=$changes.Count-1;$k -ge 0;$k--) {
        $h=$changes[$k]
        for($j=0;$j -lt $h.After.Count;$j++) {
            if($lines[$h.At+$j] -cne $h.After[$j]) {throw "Owner migration changed: ${path}:$($h.At+$j+1)"}
        }
        $lines.RemoveRange($h.At,$h.After.Count); $lines.InsertRange($h.At,$h.Before)
    }
    $lines -join [char]10
}
# Check the bodies of out-of-file owners too, not only the new call sites.
function Confirm-Core([string]$root,$files,[string]$leaf,[string]$type) {
    $f=@($files | Where-Object Name -ceq $leaf); if($f.Count -ne 1){throw "Missing $leaf"}
    $path=[IO.Path]::GetRelativePath($root,$f[0].FullName).Replace('\','/')
    $pin=@(git --no-optional-locks -C $root show "57ca09e67:$path"); if($LASTEXITCODE){throw "Missing pinned $path"}
    $code=@(($pin -join [char]10),([IO.File]::ReadAllText($f[0].FullName).Replace([string][char]13,'')))
    $nodes=@(foreach($s in $code) {
        $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s)
        $m=@($t.GetRoot().DescendantNodes() | Where-Object {$_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type})
        if($m.Count -ne 1){throw "Missing $type in $path"}; $m[0]
    })
    $old,$live=$nodes
    if($live.Parent.Kind() -ne 'NamespaceDeclaration' -or $live.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
        $live.Parent.Members.Count -ne 1 -or $live.Modifiers.ToString() -cne 'internal sealed') {throw "Core placement: $type"}
    $delay=$live.Members[0]
    if ($delay.ToString() -cne 'private const float ChestCarryFloorPlanDelay = 1f;') {throw 'Floor plan delay drift'}
    $expected=$old.ToString().Replace("private sealed class $type","internal sealed class $type") -creplace '(?m)^    ',''
    $actual=$live.ToString().Remove($delay.FullSpan.Start-$live.SpanStart,$delay.FullSpan.Length)
    if($expected -cne $actual) {throw "Core implementation drift: $type"}
    $live
}
$planFile=Get-Item -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerChestCarryFloorPlanCore.cs')
$plan=Confirm-Core $root @($planFile) $planFile.Name 'ChestCarryFloorPlanCore'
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
    $file=Join-Path $root $path
    $src=[IO.File]::ReadAllText($file).Replace([string][char]13,'')
    $live=Read-Plugin $src
    $prior=$src
    if($files[$i] -ceq 'EtgMultiplayerChestCarry') {
        # Restore only the moved constant, including its live comment, before replaying the older pinned hunks.
        $anchor='        private const float ChestCarryReannounceDelay = 0.5f;'
        if([regex]::Matches($prior,[regex]::Escape($anchor)).Count -ne 1){throw 'Floor plan constant anchor'}
        $prior=$prior.Replace($anchor, $plan.Members[0].ToFullString()+$anchor)
    }
    $b=Read-Plugin (Project-PriorOwners $root $file $prior)
    $base += $a
    $current += $live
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
// FLOOR_PLAN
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
    if ($label -eq 'After') {
        foreach ($p in $plugins) {
            foreach ($m in $p.Members) {
                if ($m.Identifier.Text -ceq 'DoorStateApplyScopeCore' -or
                    ($m.Kind() -eq 'FieldDeclaration' -and $m.Declaration.Variables[0].Identifier.Text -cin 'doorStateApplyScope','chestCarryFloorPlan')) { $members += $m.ToString() }
            }
        }
    }
    $source = $fixture.Replace('F2Fixture',"F2$label")
    if($label -eq 'After') { $source=$source.Replace('// FLOOR_PLAN',$plan.ToString()) }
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
