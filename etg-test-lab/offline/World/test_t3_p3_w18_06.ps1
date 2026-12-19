#requires -Version 7
# Compile the real reconnect file and owner bindings. Unity/tk2d, world lookup and transport are local doubles.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$root = (Join-Path $PSScriptRoot '../../..')
$c5 = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Read-File([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Tree([string]$s) {
    $t = [CSharpSyntaxTree]::ParseText($s,$c5)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $t
}
function Member($type,[string]$name) {
    $hits = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
        $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($hits.Count -ne 1) { throw "Expected one $name on $($type.Identifier.ValueText), found $($hits.Count)" }
    $hits[0].ToString()
}
function TypeNode([string]$path,[string]$name) {
    $hits = @((Tree (Read-File $path)).GetRoot().DescendantNodes() | Where-Object {
        $_.Identifier.ValueText -ceq $name -and $_.Kind() -in 'ClassDeclaration','StructDeclaration' })
    if ($hits.Count -ne 1) { throw "Expected one $name in $path, found $($hits.Count)" }
    $hits[0]
}
$loot = 'src/Gameplay/ItemsAndOther/Loot/'
$flow = Read-File ($loot + 'EtgMultiplayerCompatChestReconnect.cs')
$ns = (Tree $flow).GetRoot().Members[0]
$f = @($ns.Members | Where-Object { $_.Identifier.ValueText -ceq 'ChestReconnectSnapshotFlow' })
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $f.Count -ne 1 -or $f[0].Modifiers.ToString() -cne 'internal static' -or
    $ns.Members.Identifier.ValueText -ccontains 'EtgMultiplayerPlugin') { throw 'Reconnect flow is not standalone' }
$ownerTree = (Tree (Read-File 'src/World/EtgMultiplayerShrineChestResults.cs')).GetRoot()
$owner = $ownerTree.Members[0].Members[0]
# Compile literal forwarders, explicit adapters, named storage and original base list, without shrine/Harmony dependencies.
$names = 'CompatChestReconnectTailState','compatChestReconnectTailState','TrackHostCompatChestForReconnect','NotifyCompatChestReconnectOpenChanged',
    'ReplayCompatChestReconnectSnapshotsTo','TickCompatChestReconnect','HandleCompatChestReconnectSnapshot','ClearCompatChestReconnectState'
$members = @(
    foreach ($n in $names) { Member $owner $n }
    foreach ($m in $owner.Members) { if ($m.ExplicitInterfaceSpecifier) { $m.ToString() } }
)
$usings = @($ownerTree.Usings | Where-Object { $_.Name.ToString() -cne 'HarmonyLib' } | ForEach-Object { $_.ToString() })
$adapter = ($usings -join [Environment]::NewLine) + [Environment]::NewLine + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin ' +
    $owner.BaseList.ToString() + ' {' + ($members -join [Environment]::NewLine) + '} }'
$envType = TypeNode 'src/World/EtgMultiplayerEnvironment.cs' EtgMultiplayerPlugin
$scene = TypeNode 'src/World/EtgMultiplayerEnvironmentSceneObjects.cs' EtgMultiplayerPlugin
$terminal = @(
    foreach ($n in 'EnvironmentChest','EnvironmentMajor','ChestEnd','ChestTerminalView') { Member $envType $n }
    foreach ($n in 'ChestBreakAnimation','ChestClip','ChestView','StopChestIdle','TrackChestEnd','RepairChestView') { Member $scene $n }
    Member (TypeNode 'src/World/EtgMultiplayerEnvironmentIdentityIndex.cs' EtgMultiplayerPlugin) CurrentChestEnd
    Member (TypeNode 'src/World/EtgMultiplayerRooms.cs' EtgMultiplayerPlugin) NetworkRoomKey
    Member (TypeNode 'src/Gameplay/Combat/EtgMultiplayerCombat.cs' EtgMultiplayerPlugin) IsFinite
)
# Reuse only the game doubles and chest factory, not the retired plugin projection or any legacy entry point.
$fixturePath = 'etg-test-lab/offline/Session/CompatChestReconnectTests.cs'
$old = Read-File $fixturePath
$cut = $old.IndexOf('namespace EtgMultiplayer',[StringComparison]::Ordinal)
if ($cut -le 0) { throw 'Missing end of Unity/game doubles' }
$unity = '#define M6' + [Environment]::NewLine + $old.Substring(0,$cut)
$factory = Member (TypeNode $fixturePath CompatChestReconnectTests) MakeChest
$wire = TypeNode 'src/Networking/EtgMultiplayerProtocol.cs' WireProtocol
$constants = @(foreach ($n in 'Revision','Magic','CompatibilityRevision') { Member $wire $n })
$peer = (TypeNode 'src/Networking/EtgMultiplayerTransport.cs' PeerHandle).ToString()
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Net;
using Dungeonator;
using UnityEngine;

public class MajorBreakable : Component
{
    public bool IsDestroyed, usesTemporaryZeroHitPointsState;
    public int id;
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }

namespace EtgMultiplayer
{
    public static class WireProtocol { __CONSTANTS__ }
    __PEER__
    public partial class EtgMultiplayerPlugin
    {
        internal static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true;
        private uint sessionEpoch = 17;
        private int hostFloorCounter = 3, myFloor = 3;
        private sealed class EnvironmentState { internal bool coopChest; }
        private sealed class World
        {
            internal readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
            internal readonly Dictionary<Chest, ChestTerminalView> chestTerminalViews = new Dictionary<Chest, ChestTerminalView>();
            internal readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
        }
        private readonly World environmentState = new World();
        private static readonly Dictionary<Chest,int> ids = new Dictionary<Chest,int>();
        private static readonly Dictionary<int,Chest> truth = new Dictionary<int,Chest>();
        private readonly Dictionary<int,Chest> carry = new Dictionary<int,Chest>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private readonly List<PeerHandle> targets = new List<PeerHandle>();
        private Vector2 lastLookup;
        private int freezes, carryLookups;
        private static readonly FieldInfo ChestBreakOverride = typeof(Chest).GetField("overrideBreakAnimName");
        private static readonly FieldInfo ChestIsMimicField = typeof(Chest).GetField("IsMimic");
        private ChestEnd ChestLedgerEnd(int id, byte kind) { return ChestEnd.Live; }
        private bool IsChestCarrySourceTerminal(int id) { return false; }
        private void FreezeEnvironmentId(byte kind, Component c) {
            if (kind != EnvironmentChest || !(c is Chest)) throw new Exception("freeze identity");
            freezes++;
        }
        private static int EnvironmentId(byte kind, Component c) {
            if (kind == EnvironmentMajor) return ((MajorBreakable)c).id;
            int id; return kind == EnvironmentChest && ids.TryGetValue((Chest)c,out id) ? id : 0;
        }
        private static Chest FindTruthChest(int id) { Chest c; return truth.TryGetValue(id,out c) ? c : null; }
        private Chest FindChestCarrySource(int id,Vector2 p) {
            lastLookup=p; carryLookups++; Chest c; return carry.TryGetValue(id,out c) ? c : null;
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { packets.Add(packet); targets.Add(target); }

        __TERMINAL__
        __FACTORY__
        private static int checks;
        private static void Check(bool ok,string name) { if (!ok) throw new Exception(name); checks++; }
        private static bool Silent(Chest c) {
            return c.OpenCalls==0 && c.DetermineContentsCalls==0 && c.SpewContentsCalls==0 && c.spriteAnimator.PlayCalls==0;
        }
        private static RoomHandler Room(int x,int y) {
            var r=new RoomHandler(); r.area.basePosition=new IntVector2(x,y); return r;
        }
        private static byte[] Packet(int room,int id,uint rev,bool open,string key) {
            return CompatChestReconnectWire.Build(17,3,room,id,rev,11.5f,22.25f,open,key,WireProtocol.Revision);
        }
        private static bool Cleared(CompatChestReconnectTailState s) {
            return s.hostChestReconnectRecords.Count==0 && s.hostChestReconnectIdByInstance.Count==0 &&
                s.clientChestReconnectStates.Count==0 && s.compatChestReconnectHostBurstRemaining.Count==0 &&
                s.compatChestReconnectClientRetryTimer==0 && s.compatChestReconnectHostBurstTimer==0;
        }
        public static int RunW1806() {
            string key="testing:vault";
            RoomHandler a=Room(10,20), b=Room(50,60);
            int ak=NetworkRoomKey(a.area.basePosition), bk=NetworkRoomKey(b.area.basePosition);
            var pos=new Vector3(11.5f,22.25f,0);
            var pref=MakeChest("shell",80,99,"spawn_custom","open_custom",new Vector3(),null);
            var h=new EtgMultiplayerPlugin(); var c=new EtgMultiplayerPlugin {IsClient=true,hosting=false};
            var hs=h.compatChestReconnectTailState; var cs=c.compatChestReconnectTailState;
            Check(hs.GetType().IsNestedPrivate && hs.GetType().FullName=="EtgMultiplayer.EtgMultiplayerPlugin+CompatChestReconnectTailState"
                && !ReferenceEquals(hs,cs), "private per-plugin census root");
            foreach(string name in new string[]{"hostChestReconnectRecords","hostChestReconnectIdByInstance",
                    "clientChestReconnectStates","compatChestReconnectHostBurstRemaining"}) {
                var field=hs.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);
                Check(field!=null && field.IsInitOnly && field.FieldType.GetGenericTypeDefinition()==typeof(Dictionary<,>)
                    && !ReferenceEquals(field.GetValue(hs),field.GetValue(cs)), "census dictionary "+name);
            }
            Check(!CompatApi.TrackHostChestForReconnect(null,key),"no plugin");
            Check(!CompatApi.RegisterChestReconnectVisual("journal:vault",pref)
                && !CompatChestReconnectVisualRegistry.IsValidKey("journal:vault")
                && Packet(ak,201,1,false,"journal:vault")==null,"reserved catalog and builder");
            Check(CompatApi.RegisterChestReconnectVisual(key,pref) && CompatApi.RegisterChestReconnectVisual(key,pref),"register shell spawn fallback");
            var hostChest=MakeChest("native",10,19,"spawn","open",pos,a); ids[hostChest]=201; Instance=h;
            Check(!CompatApi.TrackHostChestForReconnect(hostChest,"journal:vault") && h.freezes==0,"bad host key before freeze");
            Check(CompatApi.TrackHostChestForReconnect(hostChest,key) && h.freezes==1 && hs.hostChestReconnectIdByInstance[hostChest]==201
                && hs.hostChestReconnectRecords[201].Chest==hostChest && !hs.hostChestReconnectRecords[201].IsOpen,"host track");
            var p1=new PeerHandle{id=31}; var p2=new PeerHandle{id=42};
            hostChest.IsOpen=true; // Physical art is not a new host commit.
            h.ReplayCompatChestReconnectSnapshotsTo(p1); h.ReplayCompatChestReconnectSnapshotsTo(p2);
            Check(h.packets.Count==2 && h.targets[0].Equals(p1) && h.targets[1].Equals(p2)
                && ReferenceEquals(h.packets[0],h.packets[1]),"same committed bytes to two peers");
            var closed=h.packets[0]; CompatChestReconnectSnapshot msg;
            Check(closed.Length==48+key.Length && closed[4]==0x7D && closed[7]==255 && closed[25]==23 && WireProtocol.CompatibilityRevision==410
                && CompatChestReconnectWire.TryDecodeHeader(closed,255,out msg) && msg.ChestId==201 && msg.Revision==1 && msg.SessionEpoch==17
                && msg.FloorGeneration==3 && msg.RoomKey==ak && msg.X==pos.x && msg.Y==pos.y && !msg.IsOpen
                && CompatChestReconnectWire.DecodeKey(closed,msg)==key,"original committed wire");
            h.TickCompatChestReconnect(0); h.TickCompatChestReconnect(0.75f);
            Check(h.packets.Count==4 && hs.compatChestReconnectHostBurstRemaining[p1]==4 && hs.compatChestReconnectHostBurstTimer==0.25f,"host retry timing");
            h.TickCompatChestReconnect(0.25f); h.TickCompatChestReconnect(1f); h.TickCompatChestReconnect(1f); h.TickCompatChestReconnect(1f);
            Check(h.packets.Count==10 && hs.compatChestReconnectHostBurstRemaining.Count==0,"four repeats per peer");
            h.hostFloorCounter++; h.ReplayCompatChestReconnectSnapshotsTo(p1); h.hostFloorCounter--;
            h.sessionEpoch++; h.ReplayCompatChestReconnectSnapshotsTo(p2); h.sessionEpoch--;
            Check(h.packets.Count==10 && !h.HandleCompatChestReconnectSnapshot(closed),"host role and stale replay scope");
            Check(!c.NotifyCompatChestReconnectOpenChanged(201,true) && !c.TrackHostCompatChestForReconnect(hostChest,key),"client cannot commit");
            byte[] forged=(byte[])closed.Clone(); System.Text.Encoding.ASCII.GetBytes("journal:vault").CopyTo(forged,48);
            Check(!CompatChestReconnectWire.TryDecodeHeader(forged,255,out msg) && !c.HandleCompatChestReconnectSnapshot(forged)
                && cs.clientChestReconnectStates.Count==0,"wire reserved journal");
            foreach(byte bad in new byte[]{0,0xff,(byte)'/',(byte)':'}) {
                byte[] malformed=(byte[])closed.Clone(); malformed[57]=bad;
                Check(!CompatChestReconnectWire.TryDecodeHeader(malformed,255,out msg) && !c.HandleCompatChestReconnectSnapshot(malformed)
                    && cs.clientChestReconnectStates.Count==0,"wire bad key byte");
            }
            c.myFloor++;
            Check(!c.HandleCompatChestReconnectSnapshot(closed) && cs.clientChestReconnectStates.Count==0,"foreign floor");
            c.myFloor--; c.sessionEpoch++;
            Check(!c.HandleCompatChestReconnectSnapshot(closed) && cs.clientChestReconnectStates.Count==0,"foreign session");
            c.sessionEpoch--;

            var foreign=new EtgMultiplayerPlugin {IsClient=true,hosting=false};
            var fpos=new Vector3(15,21,0); var fc=MakeChest("other",30,39,"spawn","open",fpos,a);
            ids[fc]=201; foreign.carry[201]=fc;
            Check(!foreign.HandleCompatChestReconnectSnapshot(Packet(bk,201,1,false,key))
                && !foreign.compatChestReconnectTailState.clientChestReconnectStates[201].Applied
                && fc.sprite.spriteId==30 && fc.spriteAnimator.StopCalls==0 && Silent(fc),"wrong room deferred");
            foreign.TickCompatChestReconnect(0);
            RoomPositionExtensions.BindRoom(fpos,b); foreign.TickCompatChestReconnect(0.25f);
            Check(fc.sprite.spriteId==30,"room retry waits");
            foreign.TickCompatChestReconnect(0.25f);
            Check(fc.sprite.spriteId==81 && foreign.compatChestReconnectTailState.clientChestReconnectStates[201].Applied,"changed room retries same pending snapshot");

            var dest=MakeChest("local",10,19,"spawn","open",new Vector3(14,21,0),a);
            var breakClip=dest.spriteAnimator.GetClipByName("break"); ids[dest]=201; c.carry[201]=dest;
            Check(c.HandleCompatChestReconnectSnapshot(closed) && cs.clientChestReconnectStates[201].Applied && cs.clientChestReconnectStates[201].UsedCustomShell
                && dest.sprite.Collection==pref.sprite.Collection && dest.sprite.spriteId==81 && !dest.IsOpen && dest.IsLocked && !dest.pickedUp
                && a.IsRegistered(dest) && Silent(dest),"closed spawn fallback last frame");
            Check(c.lastLookup.x==pos.x && c.lastLookup.y==pos.y && c.environmentState.chestTerminalViews[dest].originalBreak==breakClip,"original instance view retained");
            int stops=dest.spriteAnimator.StopCalls, sets=dest.sprite.SetSpriteCalls;
            Check(c.HandleCompatChestReconnectSnapshot(closed) && dest.spriteAnimator.StopCalls==stops && dest.sprite.SetSpriteCalls==sets,"duplicate snapshot no repaint");
            var local=MakeChest("unknown",20,29,"spawn","open",new Vector3(16,21,0),a); ids[local]=202; truth[202]=local;
            int prevLookups=c.carryLookups;
            Check(c.HandleCompatChestReconnectSnapshot(Packet(ak,202,1,false,"other:missing")) && c.carryLookups==prevLookups
                && !cs.clientChestReconnectStates[202].UsedCustomShell && local.sprite.spriteId==21 && !local.IsOpen && Silent(local),"unregistered closed uses vanilla last frame");
            Check(c.HandleCompatChestReconnectSnapshot(Packet(ak,202,2,true,"other:missing")) && local.sprite.spriteId==29
                && local.IsOpen && Silent(local),"unregistered open uses vanilla terminal");

            Check(h.NotifyCompatChestReconnectOpenChanged(201,true),"commit host open");
            var open=hs.hostChestReconnectRecords[201].CachedPacket; h.ReplayCompatChestReconnectSnapshotsTo(p1);
            Check(!ReferenceEquals(closed,open) && ReferenceEquals(h.packets[h.packets.Count-1],open) && h.NotifyCompatChestReconnectOpenChanged(201,true)
                && ReferenceEquals(hs.hostChestReconnectRecords[201].CachedPacket,open) && CompatChestReconnectWire.TryDecodeHeader(open,255,out msg)
                && msg.Revision==2 && msg.IsOpen,"one revision per commit");
            Check(c.HandleCompatChestReconnectSnapshot(open) && dest.IsOpen && !dest.IsLocked && dest.pickedUp && !a.IsRegistered(dest)
                && !dest.LockAnimator.gameObject.activeSelf && dest.sprite.spriteId==99 && Silent(dest)
                && c.environmentState.chestTerminalViews[dest].end==ChestEnd.Opened && cs.clientChestReconnectStates[201].UsedCustomShell,"open transition without gameplay");
            stops=dest.spriteAnimator.StopCalls; sets=dest.sprite.SetSpriteCalls;
            Check(c.HandleCompatChestReconnectSnapshot(open) && c.HandleCompatChestReconnectSnapshot(closed)
                && stops==dest.spriteAnimator.StopCalls && sets==dest.sprite.SetSpriteCalls && cs.clientChestReconnectStates[201].Revision==2,"duplicate open and stale closed");
            Check(c.HandleCompatChestReconnectSnapshot(Packet(ak,201,3,false,key)) && dest.IsOpen && dest.sprite.spriteId==99
                && cs.clientChestReconnectStates[201].IsOpen && Silent(dest),"later closed cannot regress open");

            var blocked=MakeChest("priority",40,49,"spawn","open",new Vector3(17,21,0),a); c.carry[203]=blocked; ids[blocked]=999;
            var blockedPacket=Packet(ak,203,1,true,key);
            Check(!c.HandleCompatChestReconnectSnapshot(blockedPacket) && blocked.spriteAnimator.StopCalls==0,"wrong instance id");
            ids[blocked]=203; c.environmentState.environmentStates[203]=new EnvironmentState {coopChest=true};
            Check(c.HandleCompatChestReconnectSnapshot(blockedPacket) && !cs.clientChestReconnectStates[203].Applied && !blocked.IsOpen,"duplicate retries without claiming coop chest");
            c.environmentState.environmentStates.Clear(); c.environmentState.completedMimicChestSources.Add(203);
            c.TickCompatChestReconnect(0);
            Check(cs.clientChestReconnectStates[203].Applied && blocked.spriteAnimator.StopCalls==0 && !blocked.IsOpen && Silent(blocked),"retirement owns the art");
            var vh=MakeChest("priority",50,59,"spawn","open",new Vector3(18,21,0),a); c.carry[204]=vh; ids[vh]=204;
            c.ChestView(vh).visualOpen=true;
            Check(c.HandleCompatChestReconnectSnapshot(Packet(ak,204,1,false,key)) && vh.spriteAnimator.StopCalls==0 && vh.sprite.spriteId==50 && !vh.IsOpen,"stronger visual owns closed art");

            hs.hostChestReconnectRecords[201].Revision=uint.MaxValue;
            Check(h.NotifyCompatChestReconnectOpenChanged(201,false) && hs.hostChestReconnectRecords[201].Revision==1,"host revision skips zero");
            var idsBefore=hs.hostChestReconnectIdByInstance; var receivedBefore=cs.clientChestReconnectStates;
            h.ClearCompatChestReconnectState(); h.ClearCompatChestReconnectState(); h.ReplayCompatChestReconnectSnapshotsTo(p1); h.TickCompatChestReconnect(2);
            Check(Cleared(hs) && ReferenceEquals(idsBefore,hs.hostChestReconnectIdByInstance) && cs.clientChestReconnectStates.Count==4 && h.packets.Count==11,"double host cleanup");
            c.ClearCompatChestReconnectState(); c.ClearCompatChestReconnectState(); c.TickCompatChestReconnect(1);
            CompatChestReconnectShellDef def;
            Check(Cleared(cs) && ReferenceEquals(receivedBefore,cs.clientChestReconnectStates) && foreign.compatChestReconnectTailState.clientChestReconnectStates.Count==1
                && CompatApi.ChestReconnectVisuals.TryResolve(key,out def) && def.ShellPrefab==pref,"double client cleanup retains catalog and other owner");
            var idle=new EtgMultiplayerPlugin();
            for(int i=0;i<4096;i++) idle.TickCompatChestReconnect(0.016f);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<65536;i++) idle.TickCompatChestReconnect(0.016f);
            Check(GC.GetAllocatedBytesForCurrentThread()==before,"idle tick allocation");
            return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('__CONSTANTS__',($constants -join ' ')).Replace('__PEER__',$peer).Replace('__TERMINAL__',($terminal -join [Environment]::NewLine)).Replace('__FACTORY__',$factory)
$trees = [SyntaxTree[]]@((Tree $adapter), (Tree $unity), (Tree $fixture), (Tree (Read-File ($loot + 'EtgMultiplayerCompatPickups.cs'))))
$refs = [MetadataReference[]]@([IO.Directory]::GetFiles("$PSHOME/ref",'*.dll') | ForEach-Object { [MetadataReference]::CreateFromFile($_) })
$opts = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([OptimizationLevel]::Release)
$base = [CSharpCompilation]::Create('ChestReconnectW1806',$trees,$refs,$opts)
function Run([string]$name,[string]$subject,[string]$expected) {
    $ms = [IO.MemoryStream]::new()
    try {
        $r = $base.WithAssemblyName('W1806_' + $name).AddSyntaxTrees((Tree $subject)).Emit($ms)
        if (!$r.Success) { throw (($r.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $t = [Reflection.Assembly]::Load($ms.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        try { $n = $t::RunW1806() }
        catch {
            if (!$expected -or $_.Exception.GetBaseException().Message -cne $expected) { throw }
            "CONTROL $name : $expected"; return
        }
        if ($expected) { throw "Undetected control: $name" }
        "PASS W18-06: $n C#5 in-memory checks; wire=255 compat=410 opcode=0x7D kind=23 length=48+key bytes; 65536 idle ticks=0B"
    } finally { $ms.Dispose() }
}
Run current $flow ''
$controls = @(
    ,@('reserved','if (length >= 8','if (false && length >= 8','wire reserved journal')
    ,@('bad_byte','else if (!IsKeyBodyByte(b)) return false;','else if (!IsKeyBodyByte(b)) continue;','wire bad key byte')
    ,@('floor','msg.FloorGeneration != port.ClientFloor','false','foreign floor')
    ,@('room','port.RoomKey(room) != state.RoomKey','false','wrong room deferred')
    ,@('duplicate','if (!state.Applied) TryApply(port, state);','TryApply(port, state);','duplicate snapshot no repaint')
    ,@('closed_fallback','bool useLastFrame = !hasDefClosed || def.ClosedAnimIsSpawnFallback;','bool useLastFrame = hasDefClosed && def.ClosedAnimIsSpawnFallback;','unregistered closed uses vanilla last frame')
    ,@('skip_terminal','applied = port.TrackOpened(chest);','applied = true;','open transition without gameplay')
    ,@('regress_open','state.IsOpen = alreadyOpen || msg.IsOpen;','state.IsOpen = msg.IsOpen;','later closed cannot regress open')
    ,@('leak_mapping','port.InstanceIds.Clear();',';','double host cleanup')
)
foreach ($c in $controls) {
    if ([regex]::Matches($flow,[regex]::Escape($c[1])).Count -ne 1) { throw "Expected one control site: $($c[0])" }
    Run $c[0] ($flow.Replace($c[1],$c[2])) $c[3]
}
"PASS W18-06: $($controls.Count)/$($controls.Count) negative controls; no legacy runner, native SDK, game or saves"
