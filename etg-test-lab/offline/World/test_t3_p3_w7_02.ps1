#requires -Version 7
# T3-P3-W7-02 / #2905. Compile the full scope, real ledger and actual plugin bridges in memory.
$ErrorActionPreference = 'Stop'
$world = Join-Path $PSScriptRoot '../../../src/World'
function Source($name) { [IO.File]::ReadAllText((Join-Path $world $name)) }
function Classes($source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Invalid production syntax: $($tree.GetDiagnostics() -join '; ')" }
    $tree.GetRoot().Members.Members
}
$scope = Source 'EtgMultiplayerRoomEntryScope.cs'
$types = @(Classes $scope)
$plugin = @($types | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
$core = @($types | Where-Object { $_.Identifier.ValueText -ceq 'RemoteRoomEntryScopeCore' })
$handlers = @('RemoteRoomEnteredScopePrefix','RemoteRoomEnteredScopeFinalizer','RemoteRoomEnteredPhysicsTranspiler')
if ($types.Count -ne 2 -or $core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne 'internal sealed' -or
    $plugin.Count -ne 1 -or $plugin[0].Members.Count -ne $handlers.Count) { throw 'Unexpected scope owners or non-handler plugin members' }
foreach ($name in $handlers) {
    $m = @($plugin[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1 -or $m[0].Modifiers.ToString() -cne 'public static') { throw "Missing plugin ABI: $name" }
}
$npc = (Classes (Source 'EtgMultiplayerNpcCoopFixes.cs')).Members
$names = 'remoteRoomEntryPhysicsReady','remoteRoomEntryScope','InvokeRemoteRoomEntered','IsSyntheticRemoteRoomEvent','ShouldSkipRemoteRoomEntryPhysics'
$bridge = foreach ($name in $names) {
    $node = @($npc | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($node.Count -ne 1) { throw "Missing unique bridge: $name" }; $node[0].ToString()
}
$ledger = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    (Source 'EtgMultiplayerNetworkRoomApplyLedgerCore.cs')).GetRoot().Members[0].ToString()
$fixture = @"
using UnityEngine;
$scope
$ledger
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
public class PlayerController {}
namespace Dungeonator {
    public class RoomHandler {
        public Action<PlayerController> callback;
        public object OverrideTilemap;
        public bool SetRoomActive() { return true; }
        public void OnEntered(PlayerController player) { callback(player); }
    }
}
public class PhysicsEngine { public object TileMap; public void ClearAllCachedTiles() {} }
public class GameManager {
    public static GameManager Instance { get { return null; } }
    public int CurrentLevelOverrideState { get { return 0; } }
}
namespace HarmonyLib {
    public class Patch { public MethodInfo method; }
    public class Patches { public List<Patch> Prefixes = new List<Patch>(); }
    public static class Harmony {
        public static Patches info;
        public static Patches GetPatchInfo(MethodBase method) { return info; }
    }
    public static class PatchProcessor {
        public static List<MethodInfo> GetSortedPatchMethods(MethodBase method, Patch[] patches) {
            return new List<MethodInfo>(Array.ConvertAll(patches, p => p.method));
        }
    }
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public List<Label> labels = new List<Label>(); public List<object> blocks = new List<object>();
        public CodeInstruction(OpCode op, object arg = null) { opcode = op; operand = arg; }
        public CodeInstruction(CodeInstruction other) : this(other.opcode, other.operand) {
            labels.AddRange(other.labels); blocks.AddRange(other.blocks);
        }
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        public static EtgMultiplayerPlugin Instance;
        private static readonly MethodInfo NativeRoomEntered = typeof(RoomHandler).GetMethod("OnEntered");
        private readonly NetworkRoomApplyLedgerCore networkRoomLedger = new NetworkRoomApplyLedgerCore();
        $($bridge -join [Environment]::NewLine)
        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        static void Reject(Action action, string why) {
            try { action(); } catch (InvalidOperationException e) { Check(e.Message == why, why + ": " + e.Message); return; }
            throw new Exception("accepted: " + why);
        }
        static void TestIL() {
            ILGenerator gen = new DynamicMethod("scopeFixture", typeof(void), Type.EmptyTypes).GetILGenerator();
            var ov = typeof(RoomHandler).GetField("OverrideTilemap"); var tile = typeof(PhysicsEngine).GetField("TileMap");
            var clear = typeof(PhysicsEngine).GetMethod("ClearAllCachedTiles");
            var seq = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Call, typeof(RoomHandler).GetMethod("SetRoomActive")), new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldfld, ov), new CodeInstruction(OpCodes.Ldfld, ov), new CodeInstruction(OpCodes.Ldfld, ov),
                new CodeInstruction(OpCodes.Stfld, tile), new CodeInstruction(OpCodes.Stfld, tile),
                new CodeInstruction(OpCodes.Callvirt, clear), new CodeInstruction(OpCodes.Callvirt, clear),
                new CodeInstruction(OpCodes.Call, typeof(GameManager).GetMethod("get_Instance")),
                new CodeInstruction(OpCodes.Callvirt, typeof(GameManager).GetMethod("get_CurrentLevelOverrideState")) };
            Label first = gen.DefineLabel(), middle = gen.DefineLabel(); seq[2].labels.Add(first); seq[3].labels.Add(middle);
            var code = new List<CodeInstruction>(RemoteRoomEnteredPhysicsTranspiler(seq,gen));
            Check(code.Count == seq.Count+4 && code[2].opcode == OpCodes.Ldarg_0 && code[3].opcode == OpCodes.Ldarg_1, "gate loads original arguments");
            Check(code[4].opcode == OpCodes.Call && (MethodInfo)code[4].operand == typeof(EtgMultiplayerPlugin).GetMethod("ShouldSkipRemoteRoomEntryPhysics") &&
                code[5].opcode == OpCodes.Brtrue && code[13].labels.Contains((Label)code[5].operand), "original physical call signature and continuation");
            Check(code[2].labels.Contains(first) && code[6].labels.Count == 0 && code[7].labels.Contains(middle) && seq[2].labels.Contains(first), "branch labels copied and moved only on output");
            for (int i=0; i<seq.Count; i++) {
                var item=code[i<2 ? i : i+4]; Check(item.opcode==seq[i].opcode && object.Equals(item.operand,seq[i].operand), "original instruction " + i);
            }
            seq.Add(new CodeInstruction(OpCodes.Br, middle));
            Reject(delegate { RemoteRoomEnteredPhysicsTranspiler(seq,gen); }, "Room entry physics patch: external branch into selection block");
            seq[11] = new CodeInstruction(OpCodes.Switch,new Label[]{middle});
            Reject(delegate { RemoteRoomEnteredPhysicsTranspiler(seq,gen); }, "Room entry physics patch: external switch into selection block");
            seq.RemoveAt(11); seq[3].blocks.Add(new object());
            Reject(delegate { RemoteRoomEnteredPhysicsTranspiler(seq,gen); }, "Room entry physics patch: exception region intersects selection block");
            seq[3].blocks.Clear(); seq.RemoveAt(8);
            Reject(delegate { RemoteRoomEnteredPhysicsTranspiler(seq,gen); }, "Room entry physics patch: incomplete native selection block");
        }
        public static int RunScopeFixture() {
            checks=0; var room=new RoomHandler(); var otherRoom=new RoomHandler(); var player=new PlayerController(); var otherPlayer=new PlayerController();
            var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin(); var ex=new ApplicationException(); object state=new object();
            Instance=null; RemoteRoomEnteredScopePrefix(room,player,out state);
            Check(state==null && !ShouldSkipRemoteRoomEntryPhysics(room,player), "no singleton");
            Check(RemoteRoomEnteredScopeFinalizer(ex,new object())==ex && RemoteRoomEnteredScopeFinalizer(null,null)==null, "foreign/null finalization preserves exception");
            Instance=p; remoteRoomEntryPhysicsReady=false;
            Reject(delegate { p.InvokeRemoteRoomEntered(room,player); }, "Remote room entry physics isolation unavailable");
            remoteRoomEntryPhysicsReady=true; Harmony.info=null;
            Reject(delegate { p.InvokeRemoteRoomEntered(room,player); }, "Remote room entry prefix order unavailable");
            Harmony.info=new Patches(); Reject(delegate { p.InvokeRemoteRoomEntered(room,player); }, "Remote room entry has an unsupported earlier prefix");
            Check(!p.IsSyntheticRemoteRoomEvent(), "failed preflight opens no depth");
            var legal=new Patch { method=typeof(EtgMultiplayerPlugin).GetMethod("RemoteRoomEnteredScopePrefix") };
            Harmony.info.Prefixes.Add(legal);
            otherRoom.callback=delegate(PlayerController who) {
                object inner; RemoteRoomEnteredScopePrefix(otherRoom,who,out inner);
                Check(ShouldSkipRemoteRoomEntryPhysics(otherRoom,who) && !ShouldSkipRemoteRoomEntryPhysics(room,player), "nested remote owns only its own pair");
                RemoteRoomEnteredScopeFinalizer(null,inner);
            };
            room.callback=delegate(PlayerController who) {
                Check(p.IsSyntheticRemoteRoomEvent() && !q.IsSyntheticRemoteRoomEvent(), "fallback depth belongs to invoking plugin");
                object local;
                RemoteRoomEnteredScopePrefix(otherRoom,who,out local);
                Check(!p.IsSyntheticRemoteRoomEvent() && !ShouldSkipRemoteRoomEntryPhysics(otherRoom,who), "mismatched room is native");
                RemoteRoomEnteredScopeFinalizer(null,local);
                RemoteRoomEnteredScopePrefix(room,otherPlayer,out local);
                Check(!p.IsSyntheticRemoteRoomEvent() && !ShouldSkipRemoteRoomEntryPhysics(room,otherPlayer), "mismatched player is native");
                RemoteRoomEnteredScopeFinalizer(null,local);
                p.InvokeRemoteRoomEntered(otherRoom,otherPlayer);
                Harmony.info.Prefixes.Insert(0,new Patch());
                Reject(delegate { RemoteRoomEnteredScopePrefix(room,who,out local); }, "Remote room entry has an unsupported earlier prefix");
                Check(local==null, "failed claim has no finalizer state"); Harmony.info.Prefixes.RemoveAt(0);
                object outer; RemoteRoomEnteredScopePrefix(room,who,out outer);
                Check(p.IsSyntheticRemoteRoomEvent() && ShouldSkipRemoteRoomEntryPhysics(room,who) &&
                    !ShouldSkipRemoteRoomEntryPhysics(room,otherPlayer) && !ShouldSkipRemoteRoomEntryPhysics(otherRoom,who), "pending outer restored and matched by both references");
                RemoteRoomEnteredScopePrefix(room,who,out local);
                Check(!p.IsSyntheticRemoteRoomEvent() && !ShouldSkipRemoteRoomEntryPhysics(room,who), "identical native reentry cannot reclaim token");
                Check(RemoteRoomEnteredScopeFinalizer(ex,local)==ex && ShouldSkipRemoteRoomEntryPhysics(room,who), "exception finalizer restores prior scope");
                Instance=q; object other; RemoteRoomEnteredScopePrefix(room,who,out other);
                RemoteRoomEnteredScopeFinalizer(ex,outer); Instance=p;
                Check(!ShouldSkipRemoteRoomEntryPhysics(room,who) && p.IsSyntheticRemoteRoomEvent(), "finalizer follows captured owner across singleton swap");
                Instance=q; Check(!q.IsSyntheticRemoteRoomEvent(), "other plugin isolated"); RemoteRoomEnteredScopeFinalizer(null,other); Instance=p;
                throw ex;
            };
            try { p.InvokeRemoteRoomEntered(room,player); throw new Exception("lost native exception"); }
            catch (TargetInvocationException e) { Check(e.InnerException==ex, "native exception preserved"); }
            Check(!p.IsSyntheticRemoteRoomEvent() && !q.IsSyntheticRemoteRoomEvent(), "outer exception unwinds ledger and scopes");
            RemoteRoomEnteredScopePrefix(room,player,out state);
            Check(!p.IsSyntheticRemoteRoomEvent() && !ShouldSkipRemoteRoomEntryPhysics(room,player), "next native entry has no pending token");
            RemoteRoomEnteredScopeFinalizer(null,state); TestIL(); return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::RunScopeFixture()
Write-Output "PASS T3-P3-W7-02: 3 Harmony entry points; C#5 in-memory checks=$n/$n; no native Unity/Harmony execution."
