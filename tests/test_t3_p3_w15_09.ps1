#requires -Version 7.0
# W15-09: real sell channel, presentation adapters and packet writers; fake clock, game and transport.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$body) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($body, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function RootOf([string]$path) { Parse ([IO.File]::ReadAllText((Join-Path $root $path))) }
function TypeOf($unit, [string]$name, [switch]$AllowPartials) {
    $hits = @($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($AllowPartials -and $hits.Count -gt 1 -and !@($hits | Where-Object { $_.Modifiers.Text -cnotcontains 'partial' }).Count) {
        return $hits
    }
    if ($hits.Count -ne 1) { throw "type $name matched $($hits.Count)" }
    $hits[0]
}
function Parts($type, [string[]]$names) {
    foreach ($n in $names) {
        $m = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or @($_.Declaration.Variables.Identifier.ValueText) -ccontains $n })
        if ($m.Count -ne 1) { throw "member $($type.Identifier).$n matched $($m.Count)" }
        $m[0].ToString()
    }
}
function SourceParts([string]$file, [string]$type, [string[]]$names) {
    Parts (TypeOf (RootOf $file) $type -AllowPartials) $names
}
$presentationFile = 'src/World/EtgMultiplayerSellPresentation.cs'
$delivery = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerSellDelivery.cs'))
$channel = TypeOf (Parse $delivery) SellDeliveryChannel
if ($channel.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $channel.Modifiers.ToString() -cne 'internal sealed' -or
    $delivery -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'SellDeliveryChannel must own the standalone source' }
$pres = RootOf $presentationFile
$shell = TypeOf $pres EtgMultiplayerPlugin
if ($shell.BaseList.Types.ToString() -notmatch 'SellDeliveryChannel\.IHost') { throw 'missing real presentation port' }
$oldText = (& git --no-optional-locks -C $root show "bab24654:$presentationFile") -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'cannot read W15 base presentation' }
$old = Parse $oldText
if (($old.Usings.ToString() -replace '\r','') -cne ($pres.Usings.ToString() -replace '\r','')) { throw 'Harmony lexical imports changed' }
$hooks = 'InstallSellPresentationHooks','SellPickupStartedPostfix','SellPitOpeningPostfix','SellPitDisablePrefix','SellPitDisablePostfix'
$baseHooks = Parts (TypeOf $old EtgMultiplayerPlugin) $hooks
if (Compare-Object ($baseHooks -replace '\r','') (@(Parts $shell $hooks) -replace '\r','') -CaseSensitive) {
    throw 'Harmony methods or registration changed'
}

$wires = SourceParts 'src/Networking/EtgMultiplayerProtocol.cs' WireProtocol @('Revision','CompatibilityRevision','Magic')
$word = SourceParts 'src/Networking/EtgMultiplayerProjectileWire.cs' ProjectileWire @('FloatBits','WriteUInt16','WriteUInt32','WriteSingle')
$port = SourceParts 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs' EconomyPacketAccess @(
    'MsgSellControl','SellBeginAck','SellPitStage','SellPitAck','EnvironmentTriggered','EnvironmentSellPit','Finite')
$members = @(
    Parts $shell @('MsgSellControl','SellBeginAck','EnvironmentSellPit','SellPickupPresentation','sellPickupRemovals',
        'sellPickupPresentations','sellPitApplied','sellPickupRetired','sellDelivery','SellDelivery','Peers','AckTarget','NewControl',
        'TryApplyStage','IsCompleteSellControlPacket','SendSellControlAck','HandleSellControl','DeferSellPickupRemoval',
        'SendPickupOutcomePacket','SendSellPitSnapshot','TickSellPresentation','PublishSellPitState','HandleSellPitState','ClearSellPresentation')
    SourceParts 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs' EtgMultiplayerPlugin @('PickupRetryInterval','PickupWireBytes','BuildPickupControl')
    SourceParts 'src/Runtime/EtgMultiplayerMod.cs' EtgMultiplayerPlugin @('Magic','PacketSize','BuildPacket','WritePacketHeader')
    SourceParts 'src/Session/EtgMultiplayerIdentity.cs' ParticipantIdentityFlow @('ProtocolRevision')
    SourceParts 'src/Session/EtgMultiplayerSession.cs' EtgMultiplayerPlugin @('PeerTimeout')
    SourceParts 'src/World/EtgMultiplayerEnvironment.cs' EtgMultiplayerPlugin @('EnvironmentTriggered')
    SourceParts 'src/Gameplay/Combat/EtgMultiplayerCombat.cs' EtgMultiplayerPlugin @('IsFinite')
)
$nl = [Environment]::NewLine
$source = @"
$delivery
namespace UnityEngine
{
    public static class Time { public static int frameCount; public static float unscaledTime; }
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
        public float sqrMagnitude {get {return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    }
    public class Transform { public Vector2 position; public Vector3 localScale; }
    public class GameObject {
        public static GameObject Tagged; public object component;
        public static GameObject FindGameObjectWithTag(string tag){if(tag!="SellCellController")throw new Exception(tag);return Tagged;}
        public T GetComponent<T>() where T:class {return component as T;}
    }
}
namespace EtgMultiplayer
{
    static class BraveTime { public static float DeltaTime; }
    struct PeerHandle { internal int Value; internal PeerHandle(int value){Value=value;} }
    class PickupState {}
    class PickupObject { internal bool IsBeingSold; internal Transform transform=new Transform(); }
    class SellCellController {
        internal int id; internal Transform transform=new Transform();
        internal class Dweller {internal int Count; internal void SendPlaymakerEvent(string s){if(s!="playerSoldSomething")throw new Exception(s);Count++;}}
        internal readonly Dweller SellPitDweller=new Dweller();
    }
    public static class WireProtocol { $($wires -join $nl) }
    static class ProjectileWire { $($word -join $nl) }
    public partial class EtgMultiplayerPlugin : SellDeliveryChannel.IHost
    {
        internal static class EconomyPacketAccess { $($port -join $nl) }
        $($members -join $nl)
"@
$source += @'
        internal sealed class Peer { public PeerHandle handle; public Guid participantId; public int assignedSlot; public float lastRx; public uint originBinding; }
        internal sealed class EnvironmentState { public int id; public byte kind, lastStatus; public uint revision; public Vector2 position; public float hitPoints; public bool terminalTrigger; }
        sealed class Environments { public readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>(); }
        sealed class NetPickup { public bool claimed; public PickupObject pickup; }
        sealed class PickupOutcome { public byte[] packet, removalPacket; public readonly HashSet<Guid> beneficiaries=new HashSet<Guid>(); }
        readonly Environments environmentState=new Environments();
        readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
        readonly HashSet<int> completedPickupGrants=new HashSet<int>();
        readonly Dictionary<int,NetPickup> netPickupsById=new Dictionary<int,NetPickup>();
        readonly HashSet<int> pendingPickupSpawns=new HashSet<int>(),pickupSpawnRetryAt=new HashSet<int>();
        bool hosting,IsClient,allowApply;
        int hostFloorCounter,myFloor,detached,applyAttempts;
        Guid participantId=Guid.NewGuid();
        PeerHandle manualPeer=new PeerHandle(77);
        readonly List<float> applied=new List<float>();
        sealed class Sent { internal byte[] Packet; internal PeerHandle Target; internal bool World; }
        readonly List<Sent> sent=new List<Sent>();
        void SendWorldPacket(byte[] p,PeerHandle to){sent.Add(new Sent{Packet=p,Target=to,World=true});}
        void SendRunPacket(byte[] p,PeerHandle to){sent.Add(new Sent{Packet=p,Target=to,World=false});}
        void ApplySellPitState(EnvironmentState s){applyAttempts++;if(allowApply){s.terminalTrigger=true;applied.Add(s.hitPoints);}}
        void DetachPickupInteraction(PickupObject item){detached++;}
        int EnvironmentId(byte kind,SellCellController seller){if(kind!=16)throw new Exception("pit kind");return seller.id;}
        void PublishEnvironmentState(EnvironmentState s,byte status){if(status!=5)throw new Exception("env status");}
        void ApplySellPickup(SellPickupPresentation s){throw new Exception("unexpected sale tick");}
        void HandlePickupRemove(byte[] p){throw new Exception("unexpected remove");}
        void CommitHostPickup(NetPickup p,int slot){throw new Exception("unexpected commit");}
        bool PublishSellPickup(SellPickupPresentation p){throw new Exception("unexpected publish");}
        void BroadcastWorldPacket(byte[] p){throw new Exception("unexpected broadcast");}
        static int checks, rejects;
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static void Put(byte[] p,int at,byte[] value){Buffer.BlockCopy(value,0,p,at,value.Length);}
        static byte[] Expected(byte kind,int id,uint seq,float phase) {
            bool stage=kind==2;
            byte[] p=new byte[stage?40:24];
            p[0]=0x45;p[1]=0x54;p[2]=0x47;p[3]=0x4d;p[4]=0x64;p[6]=kind;p[7]=255;
            Put(p,8,BitConverter.GetBytes(id));Put(p,12,BitConverter.GetBytes(seq));
            if(stage){Put(p,16,BitConverter.GetBytes(-3.25f));Put(p,20,BitConverter.GetBytes(7.5f));p[24]=5;p[25]=16;Put(p,28,BitConverter.GetBytes(phase));}
            return p;
        }
        static bool Same(byte[] a,byte[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        static void Bad(byte[] p,string why){Check(!IsCompleteSellControlPacket(p),why);rejects++;}
        static byte[] With(byte[] p,int at,byte[] v){p=(byte[])p.Clone();Put(p,at,v);return p;}
        static byte[] Resized(byte[] p,int n){Array.Resize(ref p,n);return p;}
        static void Shape() {
            Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==410,"wire/compat");
            foreach(byte kind in new byte[]{1,2,3}) {
                for(uint seq=0;seq<=4;seq++) {
                    var p=Expected(kind,13,seq,2);
                    if(seq>=1&&seq<=(kind==1?1:3))Check(IsCompleteSellControlPacket(p),"valid control");
                    else Bad(p,"revision range");
                }
                var ok=Expected(kind,13,1,2);
                Bad(Resized(ok,ok.Length-1),"short");Bad(Resized(ok,ok.Length+1),"long");
                Bad(With(ok,8,BitConverter.GetBytes(0)),"zero id");Bad(With(ok,8,BitConverter.GetBytes(-1)),"negative id");
                Bad(With(ok,7,new byte[]{254}),"wire byte");Bad(With(ok,6,new byte[]{4}),"kind");
            }
            var s=Expected(2,13,1,3);
            Bad(With(s,24,new byte[]{4}),"status");Bad(With(s,25,new byte[]{15}),"env kind");
            foreach(float v in new float[]{float.NaN,float.NegativeInfinity,float.PositiveInfinity}) {
                Bad(With(s,16,BitConverter.GetBytes(v)),"x");Bad(With(s,20,BitConverter.GetBytes(v)),"y");Bad(With(s,28,BitConverter.GetBytes(v)),"phase");
            }
            Bad(With(s,28,BitConverter.GetBytes(0f)),"phase zero");Bad(With(s,28,BitConverter.GetBytes(2.25f)),"fractional phase");
            Check(IsCompleteSellControlPacket(s),"phase need not equal the revision");
        }
        Peer Add(int key,uint binding,int slot,float age) {
            var p=new Peer{handle=new PeerHandle(key),originBinding=binding,assignedSlot=slot,lastRx=age,participantId=Guid.NewGuid()};
            peers.Add(p.handle,p);return p;
        }
        void Tick(float now,int frame,float dt) { Time.unscaledTime=now;Time.frameCount=frame;BraveTime.DeltaTime=dt;TickSellPresentation(); }
        void Receive(byte[] p,PeerHandle from) {HandleSellControl(p,from);}
        byte[] One(byte kind,int id,uint seq,float phase,PeerHandle target,string why) {
            Check(sent.Count==1&&sent[0].World&&sent[0].Target.Value==target.Value&&Same(sent[0].Packet,Expected(kind,id,seq,phase)),why);
            var p=sent[0].Packet;sent.Clear();return p;
        }
        void None(string why){Check(sent.Count==0,why);}
        static byte[][] HostDelivery() {
            var h=new EtgMultiplayerPlugin{hosting=true};
            Peer first=h.Add(1,10,1,0), expired=h.Add(2,11,2,8f), spectator=h.Add(3,12,0,0);
            var pit=new SellCellController{id=711};pit.transform.position=new Vector2(-3.25f,7.5f);
            var outputs=new byte[3][];
            h.PublishSellPitState(pit,1);h.PublishSellPitState(pit,1);
            var state=h.environmentState.environmentStates[pit.id];
            Check(state.revision==1&&state.hitPoints==1&&state.terminalTrigger,"publish monotonic");
            Peer late=h.Add(4,13,3,0);
            h.Tick(1f,1,0);outputs[0]=h.One(2,pit.id,1,1,first.handle,"first stage and frozen audience");
            var snap=new byte[]{9};h.SendSellPitSnapshot(state,snap);h.None("nonterminal snapshot excluded");
            h.Receive(Expected(3,pit.id,2,0),first.handle); // Not offered.
            h.Receive(Expected(3,pit.id,1,0),late.handle); // Not captured at first publish.
            h.Receive(Expected(3,pit.id,1,0),spectator.handle);
            h.Receive(Expected(3,pit.id,1,0),new PeerHandle(99));
            h.hosting=false;h.Receive(Expected(3,pit.id,1,0),first.handle);h.hosting=true;
            h.Tick(1.2f,2,0);h.None("not yet due");
            h.Tick(1.5f,3,0);
            Check(Object.ReferenceEquals(outputs[0],h.One(2,pit.id,1,1,first.handle,"bad ACKs cannot skip stage 1")),"resends cached bytes");
            h.Receive(Expected(3,pit.id,1,0),first.handle);h.Receive(Expected(3,pit.id,1,0),first.handle);
            h.Tick(2f,4,0);h.None("duplicate ACK does not create work");
            h.PublishSellPitState(pit,2);
            h.Receive(Expected(3,pit.id,3,0),first.handle);h.Receive(Expected(3,pit.id,1,0),first.handle);
            expired.lastRx=0; // Became live later but still not a stage recipient.
            h.Tick(2.01f,5,0);outputs[1]=h.One(2,pit.id,2,2,first.handle,"reset retry, no future advance, one live original binding");
            h.Receive(Expected(3,pit.id,2,0),first.handle);h.Receive(Expected(3,pit.id,1,0),first.handle);
            h.Tick(3f,6,0);h.None("old ACK does not rewind");
            h.PublishSellPitState(pit,3);
            first.lastRx=8f;h.Tick(3.01f,7,0);h.None("current live peer filter");
            first.lastRx=0;h.Tick(4f,8,0);outputs[2]=h.One(2,pit.id,3,3,first.handle,"terminal stage");
            h.SendSellPitSnapshot(state,snap);
            Check(h.sent.Count==2&&h.sent.TrueForAll(delegate(Sent x){return x.World&&Object.ReferenceEquals(x.Packet,snap);})&&
                h.sent.Exists(delegate(Sent x){return x.Target.Value==late.handle.Value;})&&h.sent.Exists(delegate(Sent x){return x.Target.Value==expired.handle.Value;}),"terminal snapshot only to new live bindings");
            h.sent.Clear();
            var tables=h.SellDelivery;
            h.ClearSellPresentation();h.Tick(5f,9,0);h.None("clear drops unacknowledged delivery");
            Check(Object.ReferenceEquals(tables,h.SellDelivery),"host reset keeps channel identity");
            expired.lastRx=8;late.assignedSlot=0;
            h.environmentState.environmentStates.Clear();h.PublishSellPitState(pit,1);h.Tick(5.01f,10,0);h.One(2,pit.id,1,1,first.handle,"id reusable after reset");
            return outputs;
        }
        static void ClientReplay(byte[][] p) {
            const int id=711;
            var c=new EtgMultiplayerPlugin{IsClient=true};
            var other=new EtgMultiplayerPlugin{IsClient=true,allowApply=true};var authority=c.manualPeer;
            other.Receive(p[0],authority);
            c.Receive(p[1],authority);c.Receive(p[2],authority);c.Tick(1f,10,0);c.None("stage 2 before 1 waits");Check(c.applyAttempts==0,"no out of order native call");
            c.Receive(p[0],authority);c.Tick(1f,10,0);Check(c.applyAttempts==0,"no second pass this frame");
            c.Tick(2f,11,0);Check(c.applyAttempts==2&&c.applied.Count==0,"native replay not terminal; initial plus retry");c.None("no ACK before application");
            c.Tick(2f,11,0);Check(c.applyAttempts==2,"unapplied entry is tried once per pass");
            c.allowApply=true;c.Tick(3f,12,0);Check(c.applied.Count==1&&c.applied[0]==1,"only stage 1 committed");
            c.Receive(p[0],authority);c.Receive(p[1],authority);c.Tick(3f,12,1f);c.None("suppress duplicates while ACK pending");
            c.Tick(4f,13,0);c.One(3,id,1,0,authority,"stage 1 ACK next frame");Check(c.applied.Count==2&&c.applied[1]==2,"stage 2 follows 1");
            c.Tick(4f,13,.25f);c.Receive(p[1],authority);c.None("cannot bypass phase 2 hold in the same frame");
            c.Tick(5f,14,.125f);c.None("half hold elapsed");c.Tick(5f,14,.125f);c.None("double tick cannot spend hold twice");Check(c.applied.Count==2,"stage 3 still waits");
            c.manualPeer=new PeerHandle(88);
            c.Tick(6f,15,.125f);c.One(3,id,2,0,c.manualPeer,"ACK at exactly 0.25s to current target");
            Check(c.applied.Count==3&&c.applied[2]==3,"stage 3 follows phase 2 hold");
            c.Tick(6f,15,1f);c.None("stage 3 ACK follows on another frame");c.Tick(7f,16,0);c.One(3,id,3,0,c.manualPeer,"stage 3 ACK");
            c.Receive(p[0],authority);c.One(3,id,3,0,c.manualPeer,"late duplicate repeats cumulative ACK");Check(c.applied.Count==3,"no duplicate native application");
            var channel=c.SellDelivery;c.ClearSellPresentation();Check(Object.ReferenceEquals(channel,c.SellDelivery),"client clear same channel");
            c.Receive(p[1],authority);c.Tick(8f,17,1f);c.None("after clear stage 2 waits again");Check(c.applied.Count==3,"clear erased replay watermark");
            c.ClearSellPresentation();c.environmentState.environmentStates.Clear();
            c.Receive(p[0],authority);c.Tick(9f,18,0);Check(c.applied.Count==4&&c.applied[3]==1,"fresh stage 1 with reused id");
            c.Tick(10f,19,0);c.One(3,id,1,0,c.manualPeer,"new session first ACK");Check(c.applied.Count==4,"prior pending stage 2 cleared");
            other.Tick(10f,19,0);Check(other.applied.Count==1&&!Object.ReferenceEquals(c.SellDelivery,other.SellDelivery),"peer instances and pending tables isolated");
        }
        static void Recipients() {
            const int id=37;
            var h=new EtgMultiplayerPlugin{hosting=true,hostFloorCounter=0xc192,myFloor=0xc192};
            Peer a=h.Add(1,41,1,0), b=h.Add(2,42,1,0);
            var outcome=new PickupOutcome {packet=new byte[48]};for(int i=0;i<48;i++)outcome.packet[i]=(byte)(i+1);
            Put(outcome.packet,8,BitConverter.GetBytes(id));h.pickupOutcomes.Add(id,outcome);
            var original=(byte[])outcome.packet.Clone();var incoming=(byte[])original.Clone();incoming[40]^=128;
            var unmodified=(byte[])incoming.Clone();var sale=new SellPickupPresentation{id=id};
            h.sellPickupPresentations.Add(id,sale);sale.recipients.Add(a.originBinding);
            h.SendSellControlAck(1,id,1);h.One(1,id,1,0,h.manualPeer,"begin ACK header");
            var begin=Expected(1,id,1,0);
            h.Receive(begin,b.handle);h.hosting=false;h.Receive(begin,a.handle);h.hosting=true;
            int slot=a.assignedSlot;a.assignedSlot=0;h.Receive(begin,a.handle);a.assignedSlot=slot;
            Check(sale.acknowledged.Count==0,"begin ACK restricted to active host/slot/recipient binding");
            h.Receive(begin,a.handle);h.Receive(begin,a.handle);Check(sale.acknowledged.SetEquals(new uint[]{41}),"begin ACK idempotent");
            foreach(bool beneficiary in new bool[]{false,true})foreach(bool included in new bool[]{false,true}) {
                sale.recipients.Clear();if(included)sale.recipients.Add(a.originBinding);
                outcome.beneficiaries.Clear();if(beneficiary)outcome.beneficiaries.Add(a.participantId);
                h.SendPickupOutcomePacket(incoming,a);
                var expected=beneficiary?(byte[])incoming.Clone():(byte[])original.Clone();
                if(!beneficiary){expected[22]=255;Array.Clear(expected,24,16);}
                if(included){expected[23]=1;expected[5]=0x92;expected[6]=0xc1;}
                Check(h.sent.Count==1&&!h.sent[0].World&&h.sent[0].Target.Value==1&&Same(expected,h.sent[0].Packet),"outcome recipient matrix");
                Check(included?!Object.ReferenceEquals(h.sent[0].Packet,beneficiary?incoming:outcome.removalPacket):Object.ReferenceEquals(h.sent[0].Packet,beneficiary?incoming:outcome.removalPacket),"tag clones; untagged reuses exact packet");
                h.sent.Clear();
            }
            Check(Same(original,outcome.packet)&&Same(unmodified,incoming)&&outcome.removalPacket[23]==original[23],"redaction never mutates grant or incoming/cached floor tag");
            var terminal=(byte[])original.Clone();terminal[23]=1;terminal[5]=0x92;terminal[6]=0xc1;
            h.pendingPickupSpawns.Add(id);h.pickupSpawnRetryAt.Add(id);
            var pickup=new PickupObject();h.netPickupsById[id]=new NetPickup{pickup=pickup};
            Check(!h.DeferSellPickupRemoval(id,With(terminal,23,new byte[]{0}))&&!h.DeferSellPickupRemoval(id,With(terminal,5,new byte[]{0}))&&h.sellPickupRemovals.Count==0,"non-sale and other floor are not deferred");
            Check(h.DeferSellPickupRemoval(id,terminal)&&Object.ReferenceEquals(h.sellPickupRemovals[id],terminal)&&!h.pendingPickupSpawns.Contains(id)&&!h.pickupSpawnRetryAt.Contains(id)&&pickup.IsBeingSold&&h.detached==1,"same deferred table and native pickup branch");
            var seller=new SellCellController();GameObject.Tagged=new GameObject{component=seller};sale.owner=h.participantId;sale.beginAcknowledged=true;sale.displayScale=.01f;
            Check(!h.DeferSellPickupRemoval(id,terminal)&&h.sellPickupRemovals.Count==0&&seller.SellPitDweller.Count==1,"finished local sale releases and notifies");
            sale.owner=Guid.Empty;Check(!h.DeferSellPickupRemoval(id,terminal)&&seller.SellPitDweller.Count==1,"not another owner's native sale event");
            h.sellPickupRemovals[id]=terminal;h.sellPitApplied[id]=2;h.sellPickupRetired.Add(id);
            h.ClearSellPresentation();
            Check(h.sellPickupPresentations.Count==0&&h.sellPickupRemovals.Count==0&&h.sellPitApplied.Count==0&&h.sellPickupRetired.Count==0,"clear presentation and pickup dictionary");
        }
        public static string RunSellDeliveryContract(){
            Shape();ClientReplay(HostDelivery());Recipients();
            return "W15-09 PASS checks="+checks+" rejected packet shapes="+rejects+" ACK=24 stage=40 wire="+WireProtocol.Revision+" compat="+WireProtocol.CompatibilityRevision;
        }
    }
}
'@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunSellDeliveryContract()
