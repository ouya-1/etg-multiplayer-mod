# W19-08 offline C# 5: production flow, owner, wire, journals and coin pump; no game/network/filesystem effects.
$ErrorActionPreference='Stop'
$root=(Join-Path $PSScriptRoot '../../..')
foreach($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'){
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($dll+'.dll')))
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source($p){[IO.File]::ReadAllText((Join-Path $root ('src/'+$p)))}
function Tree($s){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$s,$opts)}
function One($nodes,$name){
    $match=@($nodes | Where-Object { $_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
    if($match.Count -ne 1){throw "Expected one $name; found $($match.Count)"}
    $match[0]
}
function Decl($file,$name){One ((Tree (Source $file)).GetRoot().Members[0].Members) $name}
$flow=Source 'World/EtgMultiplayerNpcTradeNetwork.cs'
$hub=Source 'World/EtgMultiplayerNpcCoopFixes.cs'
foreach($s in @($flow,$hub)){
    $errors=@((Tree $s).GetDiagnostics() | Where-Object Severity -eq Error)
    if($errors.Count){throw ($errors -join [Environment]::NewLine)}
}
$class=(Tree $flow).GetRoot().Members[0].Members
if($class.Count -ne 1 -or $class[0].Identifier.ValueText -cne 'NpcTradeMessageFlow' -or
    $class[0].Modifiers.ToString() -cne 'internal static'){throw 'Expected only the standalone NPC message flow'}
$owner=(Tree $hub).GetRoot().Members[0].Members[0]
$first=One $owner.Members 'CoinBaselineDelivery'
$last=One $owner.Members 'NpcTradeMessagePort'
$adapters='using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+
    $hub.Substring($first.Span.Start,$last.Span.End-$first.Span.Start)+'} }'
$wire=Decl 'Networking/EtgMultiplayerProtocol.cs' 'WireProtocol'
$wireConstants=foreach($n in 'Magic','Revision','CompatibilityRevision','DatagramBudget','EnvelopeSize','MaxInnerPayload'){(One $wire.Members $n).ToString()}
# Both layouts use the same native mapping methods. Require a unique production method, never a fallback stub.
$idMembers=foreach($p in 'Networking/EtgMultiplayerWeaponDescriptorWire.cs','Presentation/EtgMultiplayerPlayerMeshes.cs'){
    foreach($type in (Tree (Source $p)).GetRoot().Members[0].Members){
        if($type.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){$type.Members}
    }
}
$nativeIds=[pscustomobject]@{Members=$idMembers}
$storage=Decl 'World/EtgMultiplayerNpcTradeStorage.cs' 'NpcTradeStorageFlow'
$econ='Gameplay/ItemsAndOther/Economy/'
$context='using System; using System.Collections.Generic; using System.Net; using System.IO; namespace EtgMultiplayer {'+
    'public static class WireProtocol {'+($wireConstants -join [Environment]::NewLine)+'}'+
    (Decl 'Networking/EtgMultiplayerTransport.cs' 'PeerHandle').ToString()+
    (Decl 'Networking/EtgMultiplayerTransport.cs' 'SendResult').ToString()+
    (Decl ($econ+'EtgMultiplayerIncome.cs') 'CoinTerminalState').ToString()+
    (Decl ($econ+'EtgMultiplayerIncome.cs') 'CoinTerminalLedger').ToString()+
    'internal static class NpcTradeStorageFlow {'+(One $storage.Members 'MergeLocalEvidence').ToString()+
    (One $storage.Members 'RequireRecovery').ToString()+'}'+
    'public partial class EtgMultiplayerPlugin {'+(One $nativeIds.Members 'ToWireGunId').ToString()+
    (One $nativeIds.Members 'FromWireGunId').ToString()+'} }'
$native=@'
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace UnityEngine {
    public static class Time {public static float unscaledTime;}
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator *(Vector2 a,float m){return new Vector2(a.x*m,a.y*m);}
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static implicit operator Vector2(Vector3 p){return new Vector2(p.x,p.y);}
        public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
    }
    public struct Bounds {public Vector3 center,size;
        public Vector3 min {get{return new Vector3(center.x-size.x/2,center.y-size.y/2,center.z-size.z/2);}}}
    public class Transform {public Vector3 position;}
    public class GameObject {public bool activeSelf=true;}
    public class Component {
        public GameObject gameObject=new GameObject(); public Transform transform=new Transform();
        public Component attachment; public TalkDoerLite[] children=new TalkDoerLite[0];
        public T GetComponent<T>() where T:class {return this as T ?? attachment as T;}
        public T[] GetComponentsInChildren<T>() where T:class {return (T[])(object)children;}
    }
}
public class PlayMakerFSM:Component {public FsmState[] FsmStates;}
public class FsmState {public HutongGames.PlayMaker.FsmStateAction[] Actions;}
namespace HutongGames.PlayMaker {public class FsmStateAction{}}
namespace HutongGames.PlayMaker.Actions {public class TossCurrentGunInPot:HutongGames.PlayMaker.FsmStateAction{}}
public class WitchCauldronController:Component {}
public class TalkDoerLite:Component {
    public float Radius=3; public float GetOverrideMaxDistance(){return Radius;}
    public bool usesOverrideInteractionRegion=true; public Vector2 overrideRegionOffset,overrideRegionDimensions;
    public Body specRigidbody; public Sprite sprite; public PlayerController TalkingPlayer;
}
public class Body {public Collider PrimaryPixelCollider;}
public class Collider {public Vector2 UnitBottomLeft,UnitDimensions;}
public class Sprite:Component {public Bounds bounds; public Bounds GetBounds(){return bounds;}}
public static class BraveMathCollege {
    public static float DistToRectangle(Vector2 p,Vector2 min,Vector2 size) {
        float dx=Math.Max(0,Math.Max(min.x-p.x,p.x-min.x-size.x)),dy=Math.Max(0,Math.Max(min.y-p.y,p.y-min.y-size.y));
        return (float)Math.Sqrt(dx*dx+dy*dy);
    }
}
public class Gun {public byte[] receipt;}
public static class PickupObjectDatabase {public static object GetById(int id){return id==7 || id==8 ? new Gun():null;}}
public class GunInventory {public List<Gun> AllGuns=new List<Gun>();}
public class PlayerController {public Vector2 CenterPosition; public GunInventory inventory=new GunInventory(); public Gun CurrentGun;}
public class GameManager {public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController();}
namespace EtgMultiplayer {
    internal class CompatPickupWireMap {
        internal int ToWirePickupId(int id,bool gun){return id==250 ? -1 : id==5 || id==6 ? id+50:id;}
        internal int FromWirePickupId(int id,bool gun){return id==250 ? -1 : id==55 || id==56 ? id-50:id;}
    }
    internal class EtgMultiplayerCurrencyState {
        internal readonly List<uint> pendingCoinExpirations=new List<uint>();
        internal readonly Dictionary<uint,EtgMultiplayerPlugin.WorldCoin> worldCoins=new Dictionary<uint,EtgMultiplayerPlugin.WorldCoin>();
        internal readonly CoinTerminalLedger coinTerminals=new CoinTerminalLedger();
        internal readonly CoinIncomeProgressCore coinIncomeProgress=new CoinIncomeProgressCore();
        internal bool incomeBaselineInstalled;
        internal void InvalidatePair(){incomeBaselineInstalled=false;}
    }
    public partial class EtgMultiplayerPlugin {
        private const ushort NoRemoteGun=0xffff; private const byte CoinPhaseGrounded=1; private const float CoinBaselineRequestSeconds=2f;
        private bool hosting,IsClient,sessionStarted=true,npcTradeHostInventoryMismatch,localCanUse=true,walletReady,failInstall;
        private uint sessionEpoch=11,currentEnvelopeBinding=17,localOriginBinding=9;
        private int hostFloorCounter=2,myFloor=2,mySlot=1,nextPickupNetId=75;
        private Guid participantId=H,wireSessionId=K(4),branch=B,announcedHost=H;
        private PeerHandle manualPeer=new PeerHandle{id=17};
        private readonly NpcTradeJournalManager npcTradeJournal=new NpcTradeJournalManager();
        private CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
        internal sealed class Peer {
            public Guid participantId,incarnationId; public uint originBinding; public int assignedSlot,floor,remoteGunId;
            public bool recoveryRequired,hasPos; public Vector3 netPos; public float lastPacketTime; public PeerHandle handle;
        }
        internal sealed class WorldCoin {public uint coinId,revision; public byte phase; public int floor; public Vector2 position;}
        private sealed class PlayerVitals {public int flags; public Vector2 hitboxOffset;}
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        private sealed class Readiness {public bool GameplayAllowed=true; public void CancelInstall(string reason){}}
        private readonly Readiness recoveryReadiness=new Readiness();
        private sealed class Ids {public int last; public void ObserveTradePickup(int id){last=id;}}
        private readonly Ids pickupGrantAndIdentity=new Ids();
        private sealed class NpcTradeAction {public Guid operation,payment; public bool nativeDebitEntered,nativeStarted,rejected,admitted;}
        private readonly Dictionary<object,NpcTradeAction> npcTradeActions=new Dictionary<object,NpcTradeAction>();
        private readonly EtgMultiplayerCurrencyState currencyState=new EtgMultiplayerCurrencyState();
        private readonly List<byte[]> sent=new List<byte[]>(),queued=new List<byte[]>();
        private readonly List<PeerHandle> targets=new List<PeerHandle>();
        private readonly List<Exception> reports=new List<Exception>();
        private int commits,persists,resolves,coinInstalls; private uint installedBoundary; private byte[] installed;
        private Component service=new TalkDoerLite();
        private Guid CurrentBranchId(){return branch;} private Guid NpcAuthorityBranch(){return branch;}
        private Guid ParticipantForSlot(int slot){if(slot!=0)throw new Exception("wrong host seat");return announcedHost;}
        private bool EnsureNpcHostTransactions(){return hosting && sessionStarted;}
        private bool CommitNpcHostTransactions(List<NpcTrade> next){commits++;return npcTradeJournal.TryPublish(npcTradeJournal.Generation,next);}
        private bool PersistLocalNpcTrades(){persists++;return true;}
        private Component ResolveNpcService(NpcTrade trade){resolves++;return service;}
        private void CancelNpcTradeAction(NpcTradeAction a){a.rejected=true;}
        private void SetNpcTradeAdmission(NpcTradeAction a,NpcTrade t){a.admitted=true;}
        private void ReportNpcInteractionError(Exception e){reports.Add(e);}
        private void SendRunPacket(byte[] b,PeerHandle dest){sent.Add(b);targets.Add(dest);}
        private void QueueRecoveryReceive(byte[] b,PeerHandle source){queued.Add(b);targets.Add(source);}
        private bool CanUseLocalNpc(PlayerController p){return localCanUse && p!=null;}
        private static bool IsFinite(float n){return !float.IsNaN(n)&&!float.IsInfinity(n);}
        private sealed class PickupState {public int pickupId;public List<int> mergedGunIds=new List<int>();}
        private sealed class RecoveryEquipment {public PickupState state=new PickupState();public List<int> mergedGuns=new List<int>();public byte[] raw;}
        // Only native equipment IO is synthetic. The actual mapper owns both the ID loops and the receipt cache.
        private static RecoveryEquipment DecodeNpcTradeEquipment(byte[] b){
            if(b==null || b.Length<2 || b[1]>b.Length-2)throw new InvalidDataException("fixture receipt");
            var e=new RecoveryEquipment{raw=(byte[])b.Clone()};e.state.pickupId=b[0];
            for(int i=0;i<b[1];i++){e.mergedGuns.Add(b[2+i]);e.state.mergedGunIds.Add(b[2+i]);}return e;
        }
        private static byte[] EncodeNpcTradeEquipment(RecoveryEquipment e){
            var b=(byte[])e.raw.Clone();b[0]=(byte)e.state.pickupId;
            for(int i=0;i<e.mergedGuns.Count;i++){if(e.mergedGuns[i]!=e.state.mergedGunIds[i])throw new Exception("merged order");b[2+i]=(byte)e.mergedGuns[i];}
            return b;
        }
        private static RecoveryEquipment CaptureRecoveryEquipment(Gun g){return DecodeNpcTradeEquipment(g.receipt);}
        private void TryRolloverHostCoins(){} private byte[] BuildCoinBaseline(){return CoinPayload(0);}
        private Peer FindPeerBySlot(int slot){Peer p;remotePlayers.TryGetValue(slot,out p);return p;}
        private byte[] WrapRunPacket(byte[] p){return p;}
        private SendResult TrySendTo(byte[] p,PeerHandle dest){SendRunPacket(p,dest);return SendResult.Sent;}
        private void RequestIncomeBaseline(string reason){} private Guid IncomeBranch(){return branch;}
        private bool IncomeApplicationReady(bool installing){return walletReady;}
        private void HandleCoinBaseline(byte[] p){
            if(!coinSnapshotApplying)throw new Exception("wallet install flag absent");
            if(failInstall)throw new InvalidOperationException("fixture install unavailable");
            installedBoundary=coinSnapshotRevisionBoundary;installed=p;coinInstalls++;
        }
    }
}
'@
$spec=@'
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static int checks;
        private static readonly Guid H=K(1),C=K(2),B=K(3);
        private static Guid K(int i){return new Guid(i,0,0,new byte[8]);}
        private static void Check(bool b,string name){if(!b)throw new Exception("W19-08: "+name);checks++;}
        private static void Invalid(Action action,string label,string error){
            try{action();}catch(InvalidDataException e){Check(e.Message==error,label);return;}throw new Exception("Missing rejection: "+label);
        }
        private static PeerHandle D(int id){return new PeerHandle{id=id};}
        private static byte[] Receipt(int size,int gun,params int[] merged){
            byte[] b=new byte[size]; b[0]=(byte)gun;b[1]=(byte)merged.Length;
            for(int i=0;i<merged.Length;i++)b[2+i]=(byte)merged[i];return b;
        }
        private static NpcTrade Trade(int n,int size){
            var t=new NpcTrade{id=K(n),branch=B,participant=C,host=H,service=K(20000+n),kind=3,epoch=11,floor=2};
            t.payments.Add(new NpcTradePayment{id=K(30000+n),equipment=Receipt(size,7),stage=NpcTradePaymentStage.Reserved});
            return t;
        }
        private static List<byte[]> Pack(NpcTrade t,Guid payment,NpcTradeCommand op,byte type){
            return NpcTradeWire.Encode(type,op,NpcTradeWire.Payload(t,payment));
        }
        private static EtgMultiplayerPlugin Client(){return new EtgMultiplayerPlugin{IsClient=true,participantId=C};}
        private static EtgMultiplayerPlugin Host(){
            var p=new EtgMultiplayerPlugin{hosting=true};
            var peer=new Peer{participantId=C,incarnationId=K(19),assignedSlot=1,originBinding=17,floor=2,hasPos=true,
                lastPacketTime=Time.unscaledTime,remoteGunId=7,handle=D(4)};
            p.peers.Add(peer.handle,peer);p.remotePlayers.Add(1,peer);p.playerVitals.Add(1,new PlayerVitals());return p;
        }
        private static void OwnershipAndMapping(){
            var p=Client();var q=Client();
            Check(!ReferenceEquals(p.npcTradeInbox,q.npcTradeInbox) && !ReferenceEquals(p.npcTradeOutgoing,q.npcTradeOutgoing)
                && !ReferenceEquals(p.npcTradeNextSend,q.npcTradeNextSend),"queues, inbox and clocks are per plugin");
            Check(ReferenceEquals(p.NpcTradeEquipmentProjection,p.NpcTradeEquipmentProjection)
                && !ReferenceEquals(p.NpcTradeEquipmentProjection,q.NpcTradeEquipmentProjection),"projection belongs to the owner");
            byte[] unchanged=Receipt(8,7,9), local=Receipt(8,5,6,7), image=(byte[])local.Clone();
            Check(ReferenceEquals(unchanged,p.TryMapNpcTradeEquipment(unchanged,true)),"unchanged mapping keeps caller buffer");
            byte[] wire=p.TryMapNpcTradeEquipment(local,true);
            Check(wire[0]==55 && wire[2]==56 && wire[3]==7 && NpcTradeCodec.Same(local,image),"map root and merges without mutating source");
            local[0]=99;
            Check(NpcTradeCodec.Same(p.TryMapNpcTradeEquipment(wire,false),image),"reverse cache owns the local snapshot");
            Check(ReferenceEquals(wire,p.TryMapNpcTradeEquipment(image,true)),"same receipt reuses projected image");
            p.pickupWireMap=null;
            Check(p.TryMapNpcTradeEquipment(image,true)==null,"map replacement invalidates cache");
            Check(q.TryMapNpcTradeEquipment(Receipt(2,250),true)==null && q.TryMapNpcTradeEquipment(Receipt(3,7,250),true)==null,
                "unknown primary and merged outbound IDs");
            Check(q.TryMapNpcTradeEquipment(Receipt(3,55,250),false)==null,"unknown merged inbound ID");
            var bad=Trade(10,2);bad.payments[0].equipment=Receipt(2,250);
            Invalid(delegate{q.QueueNpcTradeRequest(bad,NpcTradeCommand.Reserve,bad.payments[0].id);},
                "invalid mapping rejects before enqueue","NPC trade: unknown gun in equipment receipt");
            Check(q.npcTradeOutgoing.Count==0 && q.npcTradeNextSend.Count==0,"invalid map never occupies capacity or retry window");
        }

        private static NpcTrade Large(int n,int target){
            var t=Trade(n,2);t.payments.Clear();int left=target-140-24*128;
            for(int i=0;i<128;i++){
                int size=Math.Min(8192,left-2*(127-i));left-=size;
                t.payments.Add(new NpcTradePayment{id=K(100000+n*128+i),stage=NpcTradePaymentStage.Reserved,equipment=Receipt(size,7)});
            }
            Check(left==0 && NpcTradeWire.Payload(t,Guid.Empty).Length==target,"legal payload exactly "+target);return t;
        }
        private static void Queues(){
            var p=Client();var t=Trade(20,2);var a=t.payments[0].id;
            Check(p.QueueNpcTradeMessage(t,NpcTradeCommand.Reserve,a,D(1),0xB3),"enqueue first");
            Check(!p.QueueNpcTradeMessage(t,NpcTradeCommand.Reserve,a,D(1),0xB3),"full duplicate tuple");
            Check(p.QueueNpcTradeMessage(t,NpcTradeCommand.Reserve,a,D(2),0xB3),"separate destination");
            Check(p.QueueNpcTradeMessage(t,NpcTradeCommand.Query,a,D(1),0xB3),"separate command");
            Check(p.QueueNpcTradeMessage(t,NpcTradeCommand.Reserve,a,D(1),0xB4),"separate role lane");
            Check(p.QueueNpcTradeMessage(t,NpcTradeCommand.Reserve,K(88),D(1),0xB3),"separate payment");
            p.TickNpcTradeNetwork();Check(p.sent.Count==4 && p.npcTradeOutgoing.Count==1 && p.targets[1].Equals(D(2)),"four fragments per tick, first-in first-out");
            p.TickNpcTradeNetwork();Check(p.sent.Count==5 && p.npcTradeOutgoing.Count==0,"drain next tick");
            bool filled=true;
            for(int i=0;i<64;i++){var row=Trade(200+i,2);filled &= p.QueueNpcTradeMessage(row,NpcTradeCommand.Query,Guid.Empty,D(1),0xB3);}
            Check(filled && p.npcTradeOutgoing.Count==64,"64 legal messages admitted");
            Check(!p.QueueNpcTradeMessage(t,NpcTradeCommand.Query,Guid.Empty,D(2),0xB3) && p.npcTradeOutgoing.Count==64,"65th refused");
            var q=Client();int max=NpcTradeCodec.MaxBytes;int small=NpcTradeWire.Payload(t,a).Length;
            Check(q.QueueNpcTradeMessage(Large(30,max),NpcTradeCommand.Query,Guid.Empty,D(1),0xB3),"max payload");
            Check(q.QueueNpcTradeMessage(Large(31,max-small),NpcTradeCommand.Query,Guid.Empty,D(1),0xB3),"near-full queue");
            Check(!q.QueueNpcTradeMessage(Trade(32,3),NpcTradeCommand.Query,Guid.Empty,D(1),0xB3) && q.npcTradeOutgoing.Count==2,"one byte above aggregate bound refused");
            Check(q.QueueNpcTradeMessage(t,NpcTradeCommand.Query,a,D(1),0xB3) && q.npcTradeOutgoing.Count==3,"exactly 2 MiB admitted");
            q=Client();Time.unscaledTime=10; p=Client();var k=Trade(33,5000);a=k.payments[0].id;
            Check(q.QueueNpcTradeRequest(k,NpcTradeCommand.Reserve,a) && p.QueueNpcTradeRequest(k,NpcTradeCommand.Reserve,a),"independent resend clocks");
            Check(!q.QueueNpcTradeRequest(k,NpcTradeCommand.Reserve,a),"duplicate request suppressed");
            q.TickNpcTradeNetwork();Check(q.sent.Count==4 && q.npcTradeOutgoing[0].index==4,"fragment cursor survives tick");
            q.TickNpcTradeNetwork();Check(q.sent.Count==5 && q.npcTradeOutgoing.Count==0 && q.targets[4].Equals(q.manualPeer),"last fragment sent to same peer");
            Time.unscaledTime=10.999f;Check(!q.QueueNpcTradeRequest(k,NpcTradeCommand.Reserve,a),"early retry");
            Time.unscaledTime=11;Check(q.QueueNpcTradeRequest(k,NpcTradeCommand.Reserve,a),"exact retry instant");
            q.IsClient=false;Check(!q.QueueNpcTradeRequest(Trade(34,2),NpcTradeCommand.Query,Guid.Empty),"host cannot queue client request");
        }
        private static void Fragments(){
            var p=Client();var other=Client();var t=Trade(40,2401);var pay=t.payments[0].id;
            Check(p.QueueNpcTradeRequest(t,NpcTradeCommand.Reserve,pay),"real request forwarder");
            var packets=p.npcTradeOutgoing[0].packets;Check(packets.Count==3 && packets[0].Length==1164 && packets[1].Length==1164 && packets[2].Length==429,
                "B3 fragment lengths for 2565-byte payload");
            foreach(var pkt in packets)Check(pkt[4]==0xB3 && pkt[5]==1 && NpcTradeWire.Complete(pkt),"B3 wire header");
            var inbox=other.npcTradeInbox;NpcTradeCommand cmd;
            Check(inbox.Accept(C,17,packets[2],0,out cmd)==null && inbox.Accept(C,17,packets[2],0,out cmd)==null,"out of order and duplicate final fragment");
            Check(inbox.Accept(C,18,packets[0],0,out cmd)==null && inbox.Accept(K(50),17,packets[0],0,out cmd)==null,"foreign binding and sender isolated");
            Check(p.npcTradeInbox.Accept(C,17,packets[0],0,out cmd)==null,"another plugin cannot finish transfer");
            Check(inbox.Accept(C,17,packets[1],0,out cmd)==null,"no mixed completion");
            byte[] data=inbox.Accept(C,17,packets[0],0,out cmd);Guid got;var copy=NpcTradeWire.ReadPayload(data,out got);
            Check(cmd==NpcTradeCommand.Reserve && got==pay && NpcTradeCodec.SameIdentity(copy,t) && NpcTradeCodec.Same(copy.payments[0].equipment,t.payments[0].equipment),"one reconstructed payment and operation");
        }
        private static void Distances(){
            Time.unscaledTime=9;var p=Host();var t=Trade(70,2);var pay=t.payments[0];var peer=p.remotePlayers[1];var vit=p.playerVitals[1];var talk=(TalkDoerLite)p.service;
            Func<bool> ok=delegate{return p.ValidateNpcReservationNative(t,pay,1);};
            peer.netPos=new Vector3(2,0,0);vit.hitboxOffset=new Vector2(1,0);peer.lastPacketTime=7.5f;
            Check(ok(),"exact distance and 1.5s pose age");peer.netPos.x=2.002f;Check(!ok(),"distance includes hitbox offset");peer.netPos.x=2;
            peer.lastPacketTime=7.49f;Check(!ok(),"stale pose");peer.lastPacketTime=9.1f;Check(!ok(),"future pose");peer.lastPacketTime=9;
            peer.hasPos=false;Check(!ok(),"missing pose");peer.hasPos=true;peer.floor=1;Check(!ok(),"wrong floor");peer.floor=2;
            p.playerVitals.Clear();Check(!ok(),"missing vitals");p.playerVitals[1]=vit;vit.flags=1;Check(!ok(),"downed remote");vit.flags=0;
            peer.remoteGunId=9;Check(!ok(),"wrong held gun");peer.remoteGunId=7;talk.gameObject.activeSelf=false;Check(!ok(),"inactive service");talk.gameObject.activeSelf=true;
            talk.Radius=0;Check(!ok(),"zero radius");talk.Radius=float.NaN;Check(!ok(),"nonfinite radius");talk.Radius=-1;Check(ok(),"default three-unit radius");
            var player=GameManager.Instance.PrimaryPlayer;var gun=new Gun{receipt=pay.equipment};
            player.inventory.AllGuns.Clear();player.inventory.AllGuns.Add(gun);player.CurrentGun=gun;
            Check(!p.ValidateNpcReservationNative(t,pay,0),"host payer needs active conversation");
            talk.TalkingPlayer=player;Check(p.ValidateNpcReservationNative(t,pay,0),"host slot zero uses exact native inventory");
            player.CurrentGun=new Gun{receipt=pay.equipment};Check(!p.ValidateNpcReservationNative(t,pay,0),"distinct native gun reference refused");player.CurrentGun=gun;
            gun.receipt=Receipt(2,8);Check(!p.ValidateNpcReservationNative(t,pay,0),"local receipt mismatch");gun.receipt=pay.equipment;
            p.localCanUse=false;Check(!p.ValidateNpcReservationNative(t,pay,0),"ineligible local player");
            talk.overrideRegionOffset=new Vector2(16,0);talk.overrideRegionDimensions=new Vector2(32,16);
            Check(NpcServiceDistance(talk,new Vector2(4,0))==1,"override region uses sixteenths");
            talk.usesOverrideInteractionRegion=false;talk.specRigidbody=new Body{PrimaryPixelCollider=new Collider{UnitDimensions=new Vector2(3,1)}};
            Check(NpcServiceDistance(talk,new Vector2(5,0))==2,"collider distance fallback");
            talk.specRigidbody=null;Check(float.IsPositiveInfinity(NpcServiceDistance(talk,new Vector2())),"missing collider and sprite");
            talk.sprite=new Sprite{bounds=new Bounds{size=new Vector3(2,2,0)}};talk.sprite.transform.position=new Vector3(9,0,0);
            Check(NpcServiceDistance(talk,new Vector2(12,0))==2,"sprite bounds use world position");
        }
        private static void Gate(EtgMultiplayerPlugin p,byte[] pkt,PeerHandle src,string why){
            p.ProcessReceivedNpcTradeRequest(pkt,src);
            Check(p.npcTradeOutgoing.Count==0 && p.npcTradeJournal.Count==0 && p.resolves==0 && p.reports.Count==0,"ingress "+why);
        }
        private static void IngressAndAuthority(){
            Time.unscaledTime=20;var p=Host();var peer=p.remotePlayers[1];var src=peer.handle;
            var t=Trade(80,2);var pay=t.payments[0].id;var pkt=Pack(t,pay,NpcTradeCommand.Reserve,0xB3)[0];
            p.HandleNpcTradeRequest(pkt,src);Check(p.queued.Count==1 && ReferenceEquals(pkt,p.queued[0]) && p.targets[0].Equals(src) && p.commits==0,"request queued, no inline processing");
            p.hosting=false;Gate(p,pkt,src,"not host");p.hosting=true;p.IsClient=true;Gate(p,pkt,src,"client role");p.IsClient=false;
            p.sessionStarted=false;Gate(p,pkt,src,"not started");p.sessionStarted=true;Gate(p,pkt,D(99),"unbound source");
            peer.assignedSlot=0;Gate(p,pkt,src,"unassigned seat zero");peer.assignedSlot=1;
            peer.participantId=Guid.Empty;Gate(p,pkt,src,"empty participant");peer.participantId=C;
            p.currentEnvelopeBinding=0;Gate(p,pkt,src,"empty binding");p.currentEnvelopeBinding=16;Gate(p,pkt,src,"stale binding");p.currentEnvelopeBinding=17;
            peer.recoveryRequired=true;Gate(p,pkt,src,"recovering seat");peer.recoveryRequired=false;
            p.recoveryReadiness.GameplayAllowed=false;Gate(p,pkt,src,"blocked gameplay");p.recoveryReadiness.GameplayAllowed=true;
            peer.hasPos=false;p.ProcessReceivedNpcTradeRequest(pkt,src);
            Check(p.npcTradeOutgoing.Count==1 && p.npcTradeOutgoing[0].command==NpcTradeCommand.Deferred && p.reports.Count==0 && p.commits==0,"stale native pose defers without debit or diagnostics");
            p.TickNpcTradeNetwork();peer.hasPos=true;p.ProcessReceivedNpcTradeRequest(pkt,src);
            Check(p.commits==1 && p.npcTradeJournal.Count==1 && p.npcTradeJournal.At(0).Payment(pay).authorized,"host commits reservation for bound peer");
            var answer=p.npcTradeOutgoing[0];Check(answer.destination.Equals(src) && answer.packets[0][4]==0xB4 && answer.command==NpcTradeCommand.Reserve,"B4 reply identity and opcode");
            int probes=p.resolves;var accepted=p.ProcessNpcTradeCommand(t,NpcTradeCommand.Reserve,pay,C,1);
            Check(accepted!=null && p.commits==1 && p.resolves==probes && accepted.payments.Count==1,"duplicate reserve cannot perform another native check or grant");
            var changed=NpcTradeCodec.Copy(t);changed.payments[0].inventoryIndex=2;
            Check(p.ProcessNpcTradeCommand(changed,NpcTradeCommand.Query,pay,C,1)==null,"changed payment identity refused");
            Check(p.ProcessNpcTradeCommand(t,NpcTradeCommand.Query,pay,H,1)==null,"participant differs");
            int gen=p.npcTradeJournal.Generation;var query=p.ProcessNpcTradeCommand(t,NpcTradeCommand.Query,pay,C,1);
            Check(query!=null && !ReferenceEquals(query,p.npcTradeJournal.At(0)) && p.npcTradeJournal.Generation==gen,"query reads a detached copy");
            var paid=NpcTradeCodec.Copy(accepted);paid.Payment(pay).local=NpcTradeLocalPayment.Paid;
            var settled=p.ProcessNpcTradeCommand(paid,NpcTradeCommand.Payment,pay,C,1);
            Check(settled!=null && settled.Payment(pay).stage==NpcTradePaymentStage.Paid,"authorized receipt settles");
            Check(p.ProcessNpcTradeCommand(paid,NpcTradeCommand.Payment,pay,C,1).payments.Count==1 && p.npcTradeJournal.Count==1,"duplicate payment does not append a receipt or operation");
            var late=NpcTradeCodec.Copy(accepted);late.Payment(pay).local=NpcTradeLocalPayment.Cancelled;
            Check(p.ProcessNpcTradeCommand(late,NpcTradeCommand.Payment,pay,C,1)==null && p.npcTradeJournal.At(0).Payment(pay).stage==NpcTradePaymentStage.Paid,"contradictory receipt cannot undo payment");
            settled.proposedResult=Receipt(2,8);settled.rewardX=12.001f;
            Check(p.ProcessNpcTradeCommand(settled,NpcTradeCommand.Result,Guid.Empty,C,1)==null,"reward too far");settled.rewardX=12;
            var result=p.ProcessNpcTradeCommand(settled,NpcTradeCommand.Result,Guid.Empty,C,1);
            Check(result!=null && result.pickupId==75 && p.pickupGrantAndIdentity.last==75,"exact 12-unit result boundary");
            p.npcTradeHostInventoryMismatch=true;p.hostFloorCounter=3;p.service=null;gen=p.npcTradeJournal.Generation;probes=p.resolves;
            var replay=p.ProcessNpcTradeCommand(settled,NpcTradeCommand.Result,Guid.Empty,C,1);
            Check(replay!=null && replay.pickupId==75 && p.npcTradeJournal.Generation==gen && p.resolves==probes,"durable result replay without service, unchanged journal");
            settled.rewardX=11;Check(p.ProcessNpcTradeCommand(settled,NpcTradeCommand.Result,Guid.Empty,C,1)==null,"replay with changed reward refused");
            p.npcTradeHostInventoryMismatch=false;p.hostFloorCounter=2;
            peer.netPos=new Vector3(8.99f,0,0);Check(p.ProcessNpcTradeCommand(result,NpcTradeCommand.Claim,Guid.Empty,C,1)==null,"outside claim radius");
            peer.netPos.x=9;var claim=p.ProcessNpcTradeCommand(result,NpcTradeCommand.Claim,Guid.Empty,C,1);Check(claim!=null && claim.claim==NpcTradeClaim.Committed,"exact claim radius");
            claim.localClaim=NpcTradeLocalClaim.Applied;var ack=p.ProcessNpcTradeCommand(claim,NpcTradeCommand.Ack,Guid.Empty,C,1);
            Check(ack!=null && ack.claim==NpcTradeClaim.Acknowledged && p.reports.Count==0,"receipt acknowledgement");
            Invalid(delegate{NpcTradeCodec.Validate(new List<NpcTrade>{t,NpcTradeCodec.Copy(t)});},"duplicate ledger operation","NPC trade: duplicate or empty operation");
            var mixed=Trade(81,2);mixed.payments[0].id=pay;
            Invalid(delegate{NpcTradeCodec.Validate(new List<NpcTrade>{t,mixed});},"duplicate ledger payment","NPC trade: payment identity");
        }
        private static void Reply(EtgMultiplayerPlugin p,NpcTrade t,Guid pay,NpcTradeCommand cmd){
            foreach(var pkt in Pack(t,pay,cmd,0xB4))p.ProcessReceivedNpcTradeReply(pkt);
        }
        private static void ReplyAndRetry(){
            Time.unscaledTime=24;var p=Client();var t=Trade(90,2401);var a=t.payments[0].id;
            p.npcTradeJournal.BeginRestore(new List<NpcTrade>{t});
            var pending=new NpcTradeAction{operation=t.id,payment=a};
            var started=new NpcTradeAction{operation=t.id,payment=a,nativeStarted=true,nativeDebitEntered=true};
            p.npcTradeActions.Add(1,pending);p.npcTradeActions.Add(2,started);
            var reply=NpcTradeCodec.Copy(t);reply.Payment(a).authorized=true;
            var first=Pack(reply,a,NpcTradeCommand.Reserve,0xB4)[0];p.HandleNpcTradeReply(first);
            Check(p.queued.Count==1 && ReferenceEquals(p.queued[0],first) && p.targets[0].Equals(p.manualPeer) && p.persists==0,"reply queued from manual peer");
            p.IsClient=false;Reply(p,reply,a,NpcTradeCommand.Reserve);p.IsClient=true;
            p.sessionStarted=false;Reply(p,reply,a,NpcTradeCommand.Reserve);p.sessionStarted=true;
            Check(p.persists==0 && !pending.admitted,"wrong roles never admit");
            foreach(int n in new int[]{0,1,2,3,4,5}){
                var foreign=NpcTradeCodec.Copy(reply);Guid requested=a;
                if(n==0)foreign.host=K(101);else if(n==1)foreign.participant=K(102);else if(n==2)foreign.branch=K(103);
                else if(n==3)foreign.epoch++;else if(n==4)foreign.floor++;else requested=K(104);
                Reply(p,foreign,requested,NpcTradeCommand.Reserve);Check(!pending.admitted && p.persists==0,"reject reply scope/payment "+n);
            }
            Reply(p,reply,a,NpcTradeCommand.Deferred);Check(!pending.rejected && !pending.admitted && p.persists==0,"deferred keeps local action");
            Reply(p,reply,a,NpcTradeCommand.Reserve);
            Check(pending.admitted && !started.admitted && p.npcTradeJournal.At(0).Payment(a).authorized && p.persists==1,"real client reassembly publishes once, filters native-started actions");
            var q=Client();var cancel=Trade(91,2);a=cancel.payments[0].id;
            cancel.Payment(a).local=NpcTradeLocalPayment.Cancelled;q.npcTradeJournal.BeginRestore(new List<NpcTrade>{cancel});
            pending=new NpcTradeAction{operation=cancel.id,payment=a};started=new NpcTradeAction{operation=cancel.id,payment=a,nativeDebitEntered=true};
            q.npcTradeActions.Add(1,pending);q.npcTradeActions.Add(2,started);
            q.QueueNpcTradeRequest(cancel,NpcTradeCommand.Payment,a);q.QueueNpcTradeRequest(cancel,NpcTradeCommand.Query,Guid.Empty);
            var other=Trade(92,2);q.QueueNpcTradeRequest(other,NpcTradeCommand.Query,Guid.Empty);
            Reply(q,cancel,a,NpcTradeCommand.Rejected);
            Check(pending.rejected && !started.rejected && q.npcTradeNextSend.Count==3 && cancel.Payment(a).stage==NpcTradePaymentStage.Reserved,"rejection preserves unconfirmed terminal and other actions");
            Reply(q,cancel,a,NpcTradeCommand.CapacityRefused);
            Check(cancel.Payment(a).stage==NpcTradePaymentStage.Cancelled && q.npcTradeNextSend.Count==1 &&
                q.npcTradeNextSend.ContainsKey(other.id.ToString("N")+":6:"+Guid.Empty.ToString("N")),"capacity terminal clears retries for that operation only");
        }
        private static byte[] CoinPayload(int coins){
            byte[] b=new byte[54+36*coins];Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),b,4);
            b[4]=CoinBaselineWire.Message;b[5]=WireProtocol.Revision;Array.Copy(BitConverter.GetBytes((ushort)coins),0,b,44,2);
            Array.Copy(BitConverter.GetBytes(7UL),0,b,b.Length-8,8);return b;
        }
        private static void CoinReset(){
            Time.unscaledTime=40;var p=Client();var q=Client();var port=new CoinBaselinePort(p);var pay=CoinPayload(35);
            var shot=new CoinBaselineWire.Snapshot(pay,5,2,17);Check(shot.Count==2 && shot.Packet(0).Length==1088,"real two-fragment coin snapshot");
            var recipient=new Peer{assignedSlot=1,incarnationId=K(55),handle=D(3)};
            port.Enqueue(1,recipient,shot);port.CommitSequence();var old=p.coinBaselineReceiver;
            p.HandleCoinBaselineChunk(shot.Packet(0));Check(port.HasCurrentWindow() && !port.HasPayload && !port.RetryDue(40),"window starts on first chunk");
            p.HandleCoinBaselineChunk(shot.Packet(1));Check(port.HasPayload && p.coinInstalls==0,"completed bytes retained while wallet unavailable");
            p.coinSnapshotRevisionBoundary=32;p.coinSnapshotApplying=true;p.ResetCoinBaselineTransfers();
            Check(!ReferenceEquals(old,p.coinBaselineReceiver) && !ReferenceEquals(q.coinBaselineReceiver,p.coinBaselineReceiver),"receiver replaced per instance");
            Check(!port.DeliveryAt(1).Exists && port.PreparedSequence==1 && !p.coinSnapshotApplying && p.coinSnapshotRevisionBoundary==0,"deliveries, sequence and install flags reset");
            Check(!p.MatchesCoinBaselineSnapshot(old,p.wireSessionId,p.sessionEpoch,p.localOriginBinding,p.myFloor,p.branch) && !port.HasCurrentWindow(),"pre-reset completed payload no longer belongs to receiver");
            p.walletReady=true;p.TickCoinBaselineRecovery(43);Check(p.coinInstalls==0,"no pre-reset wallet install");
            p.HandleCoinBaselineChunk(shot.Packet(1));p.HandleCoinBaselineChunk(shot.Packet(0));
            Check(p.coinInstalls==1 && p.installedBoundary==17 && NpcTradeCodec.Same(pay,p.installed)
                && !p.coinSnapshotApplying && !port.HasCurrentWindow(),"fresh reassembly installs once using receiver frontier");
            p.HandleCoinBaselineChunk(shot.Packet(0));Check(p.coinInstalls==1 && q.coinInstalls==0,"old duplicate ignored; second wallet unaffected");
            p.failInstall=true;bool threw=false;
            try{p.ApplyPendingCoinSnapshot(pay);}catch(InvalidOperationException){threw=true;}
            Check(threw && !p.coinSnapshotApplying,"install flag unwinds after native failure");
        }
        public static int RunW1908(){
            Check(MsgNpcTradeRequest==0xB3 && MsgNpcTradeReply==0xB4 && WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==411,"wire and admission constants");
            OwnershipAndMapping();Queues();Fragments();Distances();IngressAndAuthority();ReplyAndRetry();CoinReset();return checks;
        }
    }
}
'@
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach($s in @($flow,$adapters,$context,$native,$spec,(Source 'Networking/NpcTradeWire.cs'),(Source 'World/NpcTradeLedger.cs'),
    (Source 'World/EtgMultiplayerNpcTradeJournalManager.cs'),(Source 'World/EtgMultiplayerNpcCheckpoint.cs'),
    (Source 'Networking/EtgMultiplayerCoinBaselineWire.cs'),(Source 'Networking/EtgMultiplayerPacketSlice.cs'),
    (Source ($econ+'EtgMultiplayerCoinBaselineSnapshotStateCore.cs')),(Source ($econ+'EtgMultiplayerCoinBaselineTransfer.cs')),
    (Source ($econ+'EtgMultiplayerCoinIncomeProgressCore.cs')),(Source ($econ+'EtgMultiplayerCoinAnnounceRingRules.cs')),
    (Source ($econ+'EtgMultiplayerPersonalCoinRules.cs')))){
    $trees.Add((Tree $s))
}
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($f in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)){
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f))
}
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NpcTradeMessageFlow_W19_08',$trees,$refs,$options)
$out=[IO.MemoryStream]::new()
try {
    $result=$c.Emit($out)
    if(!$result.Success){throw (($result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine)}
    $assembly=[Reflection.Assembly]::Load($out.ToArray())
    $n=$assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunW1908').Invoke($null,$null)
    Write-Host "PASS W19-08: $n checks; C#5 in-memory, production flow/adapters/ledger/inbox/coin pump; B3/B4 header64+chunk<=1100, outstanding64/2097152B, wire255/compat411."
} finally {$out.Dispose()}
