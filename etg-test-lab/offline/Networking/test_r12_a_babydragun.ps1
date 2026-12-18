#requires -Version 7.0
# No game, network or Harmony patching. Simulate only the engine, transport
# endpoints and the call from HandleClientWorldPacket to its postfix.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$byLeaf = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $root 'src')) {
    if ($byLeaf.ContainsKey($file.Name)) { throw "Ambiguous source: $($file.Name)" }
    $byLeaf[$file.Name] = $file.FullName
}
function Product([string]$name) {
    $leaf = if ($name -eq 'PoseBufferSlot') { 'PoseBufferSlot.cs' } else { "EtgMultiplayer$name.cs" }
    if (!$byLeaf.ContainsKey($leaf)) { throw "Missing source: $leaf" }
    $path = (Get-TestInputPlainItem $byLeaf[$leaf]).FullName
    [IO.File]::ReadAllText($path).Replace("`r`n","`n")
}
function Slice($file, $start, $end) {
    $i = $file.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $file.IndexOf($end,$i,[StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing $end" }
    $file.Substring($i,$j-$i)
}
function Block($file, $start) {
    (Slice $file $start "`n        }") + "`n        }"
}
$c = Product 'Companions'
$w = Product 'World'
if (!$c.Contains('harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleClientWorldPacket")') -or
    !$c.Contains('"CompanionBabyReceiptPostfix"') -or !$c.Contains('RememberBabyDragunOrbital(entry.key, orbital)') -or
    !$w.Contains('private void HandleClientWorldPacket(byte[] packet, PeerHandle source)')) {
    throw 'Missing production route or signature'
}
$wire = foreach ($name in 'Protocol','PacketSlice','ProjectileWire','CompanionsWire','BabyDragunWire','Playout','SampleHistory','BabyDragun') {
    $raw = Product $name
    if ($name -eq 'Protocol') { $raw=(Slice $raw 'namespace EtgMultiplayer' 'public sealed class RemotePoseGate') + '}' }
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer'))
}
$wire += Product PoseBufferSlot
$wire += Product EnemyReplicaAdmissionRuntimeCore
$parts = @(
    (Slice $c 'private const byte MsgCompanionState' 'private const string CompanionVariantItem')
    (Slice $c 'private sealed class CompanionCursor' 'private sealed class OwnedHover')
    (Slice $c 'private long companionHoverRegistered' 'private void TickCompanions')
    (Block $c 'private void ReleaseLocalCompanions(')
    (Slice $c 'private const float CompanionStationaryIntervalSeconds' 'private void ApplyCompanionHoverRecord(')
    (Slice $c 'private void SetCompanionProxyVisible(' 'private void ClearCompanionProxies(')
    (Block $c 'private void TickCompanionProxies(')
    (Block $c 'private static string ReadAscii(')
    (Block $w 'private bool IsWorldSessionEnvelopeReady(')
    (Block $w 'private ushort CurrentWorldFloor(')
    (Block $w 'private SendResult SendWrappedPoseForOrigin(')
    (Slice (Product BossFlagProgress) 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress')
    (Slice $w 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided')
    (Block (Product Blanks) 'private sealed class WorldReplayOriginContextCore')
    (Block $w 'private void DispatchWorldEnvelope(')
    (Block $w 'private bool AdmitWorldEnvelope(')
    (Block $w 'private void DeliverWorldInner(')
    (Block (Product ModReplicaPlayback) 'internal static bool IsReplicaLoopSectionStartValid(')
    ([regex]::Match((Product DoorLockWire),'const byte MsgDoorLockRequest = [^;]+;').Value.Insert(0,'class DoorLockWire { public ')+'}')
    ([regex]::Match((Product SharedKeysCore).Split('public static class SharedKeyWire')[-1],'const int Size = [^;]+;').Value.Insert(0,'class SharedKeyWire { public ')+'}')
    'void DriveClone820(CompanionProxy proxy){throw new Exception("Unexpected clone");}'
    (Block $w 'private bool TryGetClientWorldSender(')
)
$fixture = @'
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
using UnityEngine;
using Dungeonator;
using EtgMultiplayer;
namespace UnityEngine {
    class Object {
        public bool destroyed;
        public static GameObject candidate, pending;
        public static Object Instantiate(GameObject src,Vector3 p,Quaternion q) { return pending=candidate; }
        public static T FindObjectOfType<T>() where T:class {
            return pending==null || !pending.activeInHierarchy ? null : pending.GetComponent<T>();
        }
        // Destroy is deliberately deferred. SetActive must happen before the next poll.
        public static void Destroy(Object obj) { obj.destroyed=true; }
    }
    struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public static implicit operator Vector3(Vector2 v){return new Vector3(v.x,v.y,0);}
    }
    struct Vector3 {
        public float x,y,z;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public IntVector2 IntXY(VectorConversions k){return new IntVector2();}
    }
    struct Quaternion { public static Quaternion Euler(float x,float y,float z){return new Quaternion();} }
    class Component:Object {
        public GameObject gameObject;
        public Transform transform { get {return gameObject.transform;} }
        public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
    }
    class Transform:Component {
        public Vector3 position,localScale,lossyScale,eulerAngles;
        public Quaternion rotation;
        public void SetParent(Transform p,bool world){}
    }
    class MonoBehaviour:Component {public bool enabled=true;}
    class Material:Object {}
    class Renderer:Object {public bool enabled=true; public int sortingLayerID,sortingOrder; public Material sharedMaterial;}
    class GameObject:Object {
        public string name;
        public int layer;
        public bool activeInHierarchy=true;
        public Transform transform;
        readonly List<Component> components=new List<Component>();
        public GameObject(string n="go"){name=n; transform=Add(new Transform());}
        public T Add<T>(T value) where T:Component {value.gameObject=this; components.Add(value); return value;}
        public T GetComponent<T>() where T:class {
            foreach (Component c in components) if(c is T)return (T)(object)c;
            return null;
        }
        public T GetComponentInChildren<T>(bool active) where T:class {return GetComponent<T>();}
        public T[] GetComponentsInChildren<T>(bool active) where T:class {
            if(typeof(T)==typeof(Renderer))return new T[]{GetComponent<tk2dBaseSprite>().renderer as T};
            List<T> a=new List<T>(); foreach(Component c in components)if(c is T)a.Add(c as T);
            return a.ToArray();
        }
        public void SetActive(bool b){activeInHierarchy=b;}
    }
    static class Time { public static float unscaledTime; }
}
namespace Dungeonator {
    enum VectorConversions { Floor }
    struct IntVector2 { public int x,y; }
    static class GlobalDungeonData { public enum ValidTilesets { FORGEGEON } }
    class RoomHandler {
        public enum ActiveEnemyType { All }
        public RoomHandler area {get{return this;}}
        public IntVector2 basePosition;
        public List<AIActor> enemies=new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType t){return enemies;}
    }
    class Dungeon {
        public Dungeon data {get{return this;}}
        public Dungeon tileIndices {get{return this;}}
        public GlobalDungeonData.ValidTilesets tilesetId;
        public RoomHandler room=new RoomHandler();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){return room;}
    }
}
class GameManager {
    public static bool HasInstance=true;
    public static GameManager Instance=new GameManager();
    public PlayerController PrimaryPlayer=new PlayerController();
    public Dungeon Dungeon=new Dungeon();
}
class PlayerController {
    public List<PlayerOrbital> orbitals=new List<PlayerOrbital>();
    public RoomHandler CurrentRoom=new RoomHandler();
}
class PlayerOrbital:Component {
    PlayerController m_owner;
    public PlayerController Owner {get{return m_owner;}}
    public PickupObject SourceItem;
    public int decouples;
    public void Initialize(PlayerController p){m_owner=p;p.orbitals.Add(this);}
    public void DecoupleBabyDragun(){decouples++;m_owner.orbitals.Remove(this);}
}
class AIActor:Component {public bool HasBeenEngaged=true; public RoomHandler ParentRoom=new RoomHandler();}
class DraGunController:Component {public AIActor aiActor; public bool isAdvanced,HasConvertedBaby;}
class BabyDragunController:Component {
    public DraGunController Parent;
    public bool IsEnemy;
    public AIAnimator HeadAnimator;
    public List<Transform> Segments=new List<Transform>();
}
class AIAnimator:MonoBehaviour {public tk2dBaseSprite sprite;}
class tk2dSpriteAnimator:MonoBehaviour {}
class tk2dSpriteAnimationClip {}
class SpeculativeRigidbody:MonoBehaviour {public bool CollideWithOthers=true;}
class Sheet {public int[] spriteDefinitions=new int[128];}
class tk2dBaseSprite:Component {
    public Renderer renderer=new Renderer();
    public int spriteId,AdditionalFlatForwardPercentage,AdditionalPerpForwardPercentage,color;
    public float HeightOffGround;
    public Sheet Collection=new Sheet();
    public bool FlipX,FlipY,usesOverrideMaterial,IsPerpendicular,independentOrientation,ignoresTiltworldDepth,
        depthUsesTrimmedBounds,automaticallyManagesDepth;
    public void SetSprite(int id){spriteId=id;}
}
class tk2dSprite:tk2dBaseSprite {
    public static tk2dSprite AddComponent(GameObject go,Sheet sheet,int id) {
        return go.Add(new tk2dSprite{Collection=sheet,spriteId=id});
    }
}
class PlayerOrbitalItem:PickupObject {public PlayerOrbital OrbitalPrefab;}
class PickupObject {public int PickupObjectId;}
static class PickupObjectDatabase {
    public static PickupObject item;
    public static PickupObject GetById(int id){return item;}
}
class SceneAssetCache<T,K> {
    public bool TryGet(T obj,float t,out K k){k=default(K);return false;}
    public void Record(T obj,K k,float t){}
    public void Clear(){}
}
static class BraveTime { public static float ScaledTimeSinceStartup; }
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        const byte ProtocolRevision=WireProtocol.Revision;
        const uint Magic=WireProtocol.Magic;
        const float PeerTimeout=10f;
        class PeerHandle {}
        class Peer {
            public PeerHandle handle=new PeerHandle();
            public uint originBinding,connectionGeneration=1;
            public int assignedSlot;
            public float lastRx;
            public bool recoveryRequired,transportRecoveryPending;
        }
        class Map {
            public int ToWirePickupId(int id){return id;}
            public int FromWirePickupId(int id,bool hover=false){return id;}
        }
        class Ready {public bool ready=true; public bool GameplayAllowed {get{return ready;}}}
        class Reset {
            public bool worldStarted;
            public Reset frame { get {return this;} }
            public int phase;
        }
        Reset gunSoulReset;
        Ready recoveryReadiness=new Ready();
        Map pickupWireMap=new Map();
        readonly EnemyReplicaAdmissionRuntimeCore enemyReplicaAdmission = new EnemyReplicaAdmissionRuntimeCore();
        bool spawningDummy { get { return enemyReplicaAdmission.IsSpawningDummy; } }
        bool IsClient,ClientRecoveryBlocked,localSessionLeftNatively,companionReplicaHooksInstalled=true;
        bool hosting=true,sessionStarted=true,TransportReady=true,anchored=true;
        class FlippableCover {}
        readonly WorldReplayOriginContextCore worldReplayOrigin = new WorldReplayOriginContextCore();
        uint currentEnvelopeBinding { get { return worldReplayOrigin.EnvelopeBinding; } }
        uint sessionEpoch=9,binding=77;
        byte mySlot;
        int myFloor=5,hostFloorCounter=5;
        Guid wireSessionId=new Guid("19844b4c-c7fd-4c1b-8043-86295a2965be");
        Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        PeerHandle manualPeer=new PeerHandle();
        uint LocalOriginBinding(){return binding;}
        int CompanionOwnerSlot(){return mySlot;}
        bool PeerSendable(PeerHandle handle){return !peers[handle].transportRecoveryPending;}
        void LogBoth(string s){}
        void LogCompanionProxy(CompanionProxy p){}
        static GameObject prefab;
        bool TryResolveCompanionPrefab(byte k,string g,int id,string v,out GameObject go){go=prefab;return true;}
        bool TryCompanionAnchor(int slot,out Vector2 p){p=new Vector2();return anchored;}
        bool TryCompanionHoverAnchor(int slot,out Vector2 p){p=new Vector2();return false;}
        bool IsKnifeProxy(CompanionProxy p){return false;}
        void BuildKnifeProxy(CompanionProxy p,int f){throw new Exception();}
        void BuildCompanionProxy(CompanionProxy p,GameObject go){p.go=new GameObject();p.sineMotion=p.itemId==123;}
        void ApplyCompanionHoverRecord(CompanionProxy p,byte flags,int gun,int id,float a,float x,float y,byte j,byte k){throw new Exception();}
        void ApplyCompanionFrame(CompanionProxy p){}
        void DriveCompanionProxy(CompanionProxy p,Vector2 a,float dt){}
        void DriveCompanionHoverProxy(CompanionProxy p,Vector2 a,float dt){}
        int CompanionFrameDrift(tk2dSpriteAnimationClip c,int a,int b){return 0;}
        // Unrelated opcodes/diagnostics referenced by the real envelope dispatch.
        const byte MsgPlayerState=1, MsgGoopChunk=2,MsgGoopBaselineBegin=3,MsgGoopBaselineEnd=4,MsgEnemyDeath=5,
            MsgEnemyRemove=6,MsgGoopOps=7,MsgPlayerViewport=8,MsgActiveItemUse=9,MsgGoopBaselineApplied=10;
        enum FloorPacketTraceGate{Epoch,Wire,Floor,PoseRoute,Source,Dispatch}
        int envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,envEndEpochRejectsEver,
            envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,
            envChunkWireRejectsEver,envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,
            envFloorRejectsChunk,envChunkFloorRejectsEver,envBeginFloorRejectsEver,envEndFloorRejectsEver,
            envFloorGoopOpRejects,envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
        void TraceFloorTransitionPacket(byte t,FloorPacketTraceGate g){}
        void ViewportGateRejected(string t,string s){}
        void ApplyEnvelopedRemotePose(byte[] p,PeerHandle src,WireEnvelope e){throw new Exception();}
        void DispatchStateCoalescedBatch(byte[] p,PeerHandle src,bool client,int count){throw new Exception();}
        bool CanBorrowEnvelopeInner(byte type){return false;}
        byte[] BorrowEnvelopeInnerBuffer(int n){throw new Exception();}
        static byte[] CopyPacket(byte[] p,int at,int n){byte[] r=new byte[n];Buffer.BlockCopy(p,at,r,0,n);return r;}
        void DispatchClientWorldPacket(byte[] p,PeerHandle src){HandleBabyDragun(p);}
        void HandleClientWorldPacket(byte[] p,PeerHandle src){
            Peer q;
            TryGetClientWorldSender(src,p[4],out q);
            CompanionBabyReceiptPostfix(this,p,src);
        }
        enum SendResult { Sent,BufferConsumed,Failed }
        bool failSend;
        int[] sends=new int[4];
        byte[][] last=new byte[4][];
        byte[] echo,pose,page1,page2;
        int pages;
        SendResult SendTo(byte[] p,PeerHandle target) {
            if(failSend)return SendResult.Failed;
            int slot=peers[target].assignedSlot;
            if(last[slot]==null || last[slot].Length!=p.Length)last[slot]=new byte[p.Length];
            Buffer.BlockCopy(p,0,last[slot],0,p.Length); sends[slot]++;
            return SendResult.Sent;
        }
        void SendWorldPacket(byte[] p,PeerHandle target) {
            if(p[4]==BabyDragunWire.Message)echo=p;
            else if(p[4]==MsgCompanionState){if(pages++==0)page1=p;else page2=p;}
        }
        bool BroadcastWorldPacket(byte[] p){if(p[4]==BabyDragunWire.MsgBabyDragunPose)pose=p;else SendWorldPacket(p,null);return true;}
        void Deliver(byte[] packet,PeerHandle src) {
            WireEnvelope e;string error;
            if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out error) ||
                !BabyDragunWire.ValidRange(packet,e.InnerOffset,e.InnerLength,255))throw new Exception("bad envelope "+error);
            DispatchWorldEnvelope(packet,src,e,null,0);
        }
        byte[] EchoPacket(){return EnvelopeCodec.Write(echo,WireProtocol.ScopeFloor,CurrentWorldFloor(),sessionEpoch,wireSessionId,binding);}
        static int checks;
        static void Check(bool ok,string name) {
            checks++;
            if (!ok)throw new Exception("FAILED: "+name);
        }
        static GameObject Baby(int count) {
            GameObject go=new GameObject("baby");
            go.Add(new PlayerOrbital());
            BabyDragunController b=go.Add(new BabyDragunController());
            b.HeadAnimator=go.Add(new AIAnimator());
            b.HeadAnimator.sprite=go.Add(new tk2dSprite());
            go.Add(new SpeculativeRigidbody());
            for(int i=0;i<count;i++){
                GameObject part=new GameObject("part");
                part.Add(new tk2dSprite{spriteId=i+1});
                b.Segments.Add(part.transform);
            }
            return go;
        }
        Peer Connect(int slot,uint id){
            Peer p=new Peer{assignedSlot=slot,originBinding=id};
            peers.Add(p.handle,p);
            remotePlayers[slot]=p;
            return p;
        }
        static EtgMultiplayerPlugin Client(byte slot,uint id) {
            var c=new EtgMultiplayerPlugin{IsClient=true,hosting=false,mySlot=slot,binding=id};
            c.worldReplayOrigin.AdmitWorldEnvelope(88);
            c.remotePlayers[0]=new Peer{originBinding=77};
            c.remotePlayers[1]=new Peer{originBinding=88};
            return c;
        }
        static byte[] Header(bool end,uint sequence,int count,int size,byte slot,uint origin){
            var p=new byte[size];
            ProjectileWire.WriteUInt32(p,0,Magic);p[4]=end?MsgCompanionEnds:MsgCompanionState;
            p[5]=slot;p[6]=(byte)count;p[7]=ProtocolRevision;
            ProjectileWire.WriteUInt32(p,8,sequence);ProjectileWire.WriteUInt32(p,12,5);
            ProjectileWire.WriteUInt32(p,16,origin);
            return p;
        }
        static byte[] State(uint sequence,uint key,uint origin=88,int item=123,byte frame=0){
            byte[] p=Header(false,sequence,1,48,1,origin);
            CompanionsWire.WriteRecord(p,26,key,9,2,0,frame,0,BitConverter.GetBytes(item),4);
            return p;
        }
        static byte[] End(uint sequence,uint key,uint origin=88){
            var p=Header(true,sequence,1,24,1,origin);ProjectileWire.WriteUInt32(p,20,key);return p;
        }
        static EtgMultiplayerPlugin Pending(out GameObject go) {
            Time.unscaledTime=0;
            var h=new EtgMultiplayerPlugin();
            h.Connect(1,88);h.Connect(2,99);
            h.HandleCompanionState(State(1,7));
            var p=h.companionProxies[1][7];
            p.visible=false;
            UnityEngine.Object.pending=null;
            go=UnityEngine.Object.candidate=Baby(20);
            var previous=p.go;
            h.PrepareRemoteBabyDragun();
            Check(previous.destroyed && !previous.activeInHierarchy && p.go==go,"LateUpdate replaced presentation");
            Check(go.GetComponent<PlayerOrbital>().Owner==null && go.activeInHierarchy &&
                !go.GetComponent<AIAnimator>().enabled && !go.GetComponent<tk2dSprite>().renderer.enabled,
                "pending, never initialized, still managed");
            return h;
        }
        static void Cancellation(){
            for(int i=0;i<6;i++){
                GameObject go;
                var h=Pending(out go);
                if(i==0)h.HandleCompanionEnds(End(2,7));
                if(i==1){h.remotePlayers[1]=new Peer{originBinding=115};h.HandleCompanionState(State(1,9,115));}
                if(i==2){h.remotePlayers.Remove(1);h.TickCompanionProxies(0);}
                if(i==3){Time.unscaledTime=1.61f;h.TickCompanionProxies(0);}
                if(i==4)h.HandleCompanionState(State(2,7,88,124));
                if(i==5){h.anchored=false;h.TickCompanionProxies(0);}
                Check(!go.activeInHierarchy && go.destroyed &&
                    UnityEngine.Object.FindObjectOfType<BabyDragunController>()==null,"no deferred Boss pickup");
                Check(go.GetComponent<PlayerOrbital>().decouples==0,"cancel is not conversion");
            }
        }
        static EtgMultiplayerPlugin Convert(bool fail){
            GameObject go;
            var h=Pending(out go);
            var b=go.GetComponent<BabyDragunController>();
            var o=go.GetComponent<PlayerOrbital>();
            h.CaptureConvertedBabyDragun(b);
            h.RegisterConvertedBabyDragun(b);
            Check(o.Owner==null && h.companionProxies[1][7].go==go,"unsuccessful conversion keeps custody");
            h.CaptureConvertedBabyDragun(b);
            Check(o.Owner==GameManager.Instance.PrimaryPlayer,"temporary native owner");
            o.DecoupleBabyDragun();b.IsEnemy=true;
            b.Parent=GameManager.Instance.Dungeon.room.enemies[0].GetComponent<DraGunController>();
            h.failSend=fail;
            h.RegisterConvertedBabyDragun(b);
            Check(o.Owner==null && !h.companionProxies.ContainsKey(1) && go.activeInHierarchy && !go.destroyed &&
                b.HeadAnimator.enabled && b.HeadAnimator.sprite.renderer.enabled,"successful handoff restores owner and visibility");
            h.HandleCompanionEnds(End(2,7));h.HandleCompanionState(State(3,7));
            Check(!go.destroyed && !h.companionProxies.ContainsKey(1),"superseded companion cannot reclaim native");
            return h;
        }
        PlayerOrbital Equip(uint key){
            PlayerOrbital o=Baby(20).GetComponent<PlayerOrbital>();
            o.Initialize(GameManager.Instance.PrimaryPlayer);
            companionLocalLive.Add(new LocalCompanion{key=key,target=o,itemId=123});
            RememberBabyDragunOrbital(key,o);
            return o;
        }
        static bool Same(byte[] a,byte[] b){
            if(a==null || b==null || a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
            return true;
        }
        static void Delivery(){
            var h=Convert(false);var p=h.remotePlayers[1];var q=h.remotePlayers[2];
            var c=Client(1,88);var o=c.Equip(7);
            Check(h.sends[1]==1 && h.last[1].Length==WireProtocol.EnvelopeSize+36,"initial birth");
            byte[] birth=(byte[])h.last[1].Clone();
            var life=h.babyDragunHost.life;
            // Drop the initial Birth; Pose by itself has no prefab or room information.
            c.HandleBabyDragun(h.pose);
            Check(o.decouples==0 && c.babyDragunView==null,"no invented birth");
            Time.unscaledTime=.34f;h.TickBabyDragun();Check(h.sends[1]==1,"retry paced");
            Time.unscaledTime=.36f;h.TickBabyDragun();Check(h.sends[1]==2 && Same(birth,h.last[1]),"lost Birth replay");
            c.Deliver(birth,new PeerHandle());Check(c.echo==null,"not from host");
            var item=PickupObjectDatabase.item;PickupObjectDatabase.item=null;
            c.Deliver(birth,c.manualPeer);Check(c.echo==null && o.decouples==0,"no ACK for failed view");
            PickupObjectDatabase.item=item;
            c.Deliver(h.last[1],c.manualPeer);
            Check(o.decouples==1 && o.gameObject.destroyed && c.babyDragunView!=null && Same(c.echo,life.packet),
                "installed Birth and owner detached");
            c.HandleBabyDragun(h.pose);
            var v=c.babyDragunView;
            Check(v.hasPose && v.root.activeInHierarchy,"pose accepted");
            // Drop the ACK, then duplicate Birth should neither recreate nor touch the owner.
            Time.unscaledTime=.72f;h.TickBabyDragun();c.Deliver(h.last[1],c.manualPeer);
            Check(h.sends[1]==3 && c.babyDragunView==v && v.lastPoseAt==.36f && o.decouples==1,"re-ACK only");
            byte[] ack=c.EchoPacket();
            h.Deliver(ack,new PeerHandle());h.Deliver(ack,q.handle);
            for(int i=0;i<5;i++){
                byte[] bad=(byte[])ack.Clone();
                int at=i==0?WireProtocol.OffsetFloor:i==1?WireProtocol.OffsetSessionEpoch:
                    i==2?WireProtocol.OffsetWireSessionId:i==3?WireProtocol.OffsetOriginBinding:WireProtocol.EnvelopeSize+28;
                bad[at]^=1;h.Deliver(bad,p.handle);
            }
            p.recoveryRequired=true;h.Deliver(ack,p.handle);p.recoveryRequired=false;
            h.recoveryReadiness.ready=false;h.Deliver(ack,p.handle);h.recoveryReadiness.ready=true;
            Check(!life.receipts[1].confirmed && !life.receipts[2].confirmed,"source/namespace/content/recovery gates");
            h.Deliver(ack,p.handle);Check(life.receipts[1].confirmed,"exact echo confirms one recipient");
            Time.unscaledTime=1.1f;h.TickBabyDragun();
            Check(h.sends[1]==3 && h.sends[2]==4,"independent retransmission");
            p.originBinding=108;p.connectionGeneration++;
            h.TickBabyDragun();h.Deliver(ack,p.handle);
            Check(h.sends[1]==4 && !life.receipts[1].confirmed,"reconnect replays Birth and rejects prior ACK");
            c.binding=108;c.Deliver(h.last[1],c.manualPeer);h.Deliver(c.EchoPacket(),p.handle);
            Check(life.receipts[1].confirmed,"new binding confirms");
            p.connectionGeneration++;h.TickBabyDragun();
            Check(h.sends[1]==5 && !life.receipts[1].confirmed,"new connection generation");
            Time.unscaledTime=2.1f;c.TickBabyDragun();
            Check(v.root.destroyed && c.babyDragunView==null,"pose timeout");
            c.Deliver(birth,c.manualPeer);Check(c.babyDragunView==null,"duplicate Birth cannot fake freshness");
            h.TickBabyDragun();c.HandleBabyDragun(h.pose);
            Check(c.babyDragunView!=null && c.babyDragunView.hasPose && o.decouples==1,"fresh pose resumes cached Birth");
            byte[] delayedPose=(byte[])h.pose.Clone();
            var current=c.babyDragunView;
            h.babyDragunHost.controller=null;h.TickBabyDragun();
            byte[] terminal=(byte[])h.last[1].Clone();
            Check(h.babyDragunHost==null && terminal.Length==WireProtocol.EnvelopeSize+24,"Terminal retained");
            h.Deliver(c.EchoPacket(),p.handle);
            Check(!life.receipts[1].confirmed,"Birth ACK cannot settle Terminal");
            int before=h.sends[1];Time.unscaledTime=2.5f;h.TickBabyDragun();
            Check(h.sends[1]==before+1 && Same(h.last[1],terminal),"Terminal retry after host gone");
            c.Deliver(terminal,c.manualPeer);h.Deliver(c.EchoPacket(),p.handle);
            Check(life.receipts[1].confirmed && current.root.destroyed && c.babyDragunView==null,"Terminal receipt");
            c.Deliver(birth,c.manualPeer);c.HandleBabyDragun(delayedPose);
            Check(c.babyDragunView==null && o.decouples==1,"late Birth and Pose rejected");
            p.originBinding=118;p.connectionGeneration++;
            h.TickBabyDragun();Check(h.sends[1]==before+2 && Same(h.last[1],terminal),"reconnect replays Terminal");
            var waiting=Client(1,88);waiting.Deliver(terminal,waiting.manualPeer);
            Check(waiting.echo==null && waiting.babyDragunView==null,"no owner confirmation without evidence");
            var lateOwner=waiting.Equip(7);waiting.Deliver(terminal,waiting.manualPeer);
            Check(waiting.echo!=null && lateOwner.decouples==1,"retry settles delayed owner evidence");
            var early=Client(1,88);var original=early.Equip(7);
            early.ReleaseLocalCompanions("recovery");early.binding=118;
            early.Deliver(terminal,early.manualPeer);early.Deliver(terminal,early.manualPeer);
            early.Deliver(birth,early.manualPeer);
            Check(early.babyDragunView==null && original.decouples==1 && Same(early.echo,life.packet),
                "Terminal before Birth detaches exact surviving pre-rebind owner once");
            var other=Client(1,118);var replacement=other.Equip(7);
            other.Deliver(terminal,other.manualPeer);Check(replacement.decouples==0,"replacement binding protected");
            var observer=Client(2,99);
            observer.Deliver(terminal,observer.manualPeer);
            observer.HandleCompanionState(State(23,7));
            Check(!observer.companionProxies.ContainsKey(1),"Terminal blocks delayed companion");
            observer.remotePlayers[1].originBinding=188;observer.HandleCompanionState(State(1,7,188));
            Check(observer.companionProxies[1].ContainsKey(7),"slot reuse after transfer");
            observer.HandleBabyDragun(BabyDragunWire.BuildBirth(1,2,9,123,20,0,0,1,255));
            observer.Deliver(terminal,observer.manualPeer);observer.Deliver(birth,observer.manualPeer);
            Check(observer.babyDragunView.instanceKey==2,"older instance cannot replace newer");
            observer.sessionEpoch++;observer.TickBabyDragun();
            Check(observer.babyDragunView==null && observer.babyDragunLives.Count==0,"client epoch reset");
            h.hostFloorCounter++;h.TickBabyDragun();
            Check(h.babyDragunLives.Count==0 && h.sends[1]==before+2,"no old retries on new floor");
            h=Convert(true);life=h.babyDragunHost.life;
            h.worldReplayOrigin.AdmitWorldEnvelope(88);
            CompanionBabyReceiptPostfix(h,life.packet,h.remotePlayers[1].handle);
            Check(!life.receipts[1].confirmed && h.babyDragunHost!=null,"failed first send retained, not receipted");
            h.failSend=false;Time.unscaledTime=1;h.TickBabyDragun();
            Check(h.sends[1]==1 && life.receipts[1].offered,"retry after local failure");
            for(int i=0;i<3;i++){Time.unscaledTime+=.4f;h.TickBabyDragun();}
            Check(life.receipts[1].attempts==5,"four quick retries, including initial local failure");
            before=h.sends[1];Time.unscaledTime+=1.8f;h.TickBabyDragun();
            Check(h.sends[1]==before && !life.receipts[1].confirmed,"legacy no-ACK backoff");
            Time.unscaledTime+=.3f;h.TickBabyDragun();Check(h.sends[1]==before+1,"legacy slow replay");
            var legacy=Client(1,88);var old=legacy.Equip(7);legacy.worldReplayOrigin.AdmitWorldEnvelope(77);
            legacy.HandleBabyDragun(life.packet);Check(old.decouples==1,"old host binding still accepted");
        }
        static EtgMultiplayerPlugin Sender(){
            var s=Client(1,88);
            for(uint i=1;i<=32;i++){
                var def=i<=20?BitConverter.GetBytes(123):Encoding.ASCII.GetBytes(new string('a',32));
                s.companionLocalLive.Add(new LocalCompanion{kind=i<=20?(byte)2:(byte)1,key=i,
                    flags=8,definition=def,definitionLength=def.Length});
            }
            return s;
        }
        void Emit(){
            pages=0;companionNextDefinitionAt=0;SendCompanionState();
        }
        static void Paging(){
            var s=Sender();var r=Client(2,99);
            s.Emit();
            Check(s.pages==2 && s.page1.Length==466 && s.page2.Length==626,"466/626 real sender split");
            r.HandleCompanionState(s.page2);r.HandleCompanionState(s.page1);
            var map=r.companionProxies[1];
            Check(map.Count==32 && map[1].itemId==123 && map[32].guid.Length==32 && map[20].go!=null,"reversed pages");
            r.HandleCompanionState(State(8,1,88,123,8));
            r.HandleCompanionEnds(End(7,1));Check(map[1].wireFrame==8,"stale end ignored");
            r.HandleCompanionEnds(End(6,2));
            Time.unscaledTime+=.1f;s.companionLocalLive[2].frame=19;
            s.Emit();r.HandleCompanionState(s.page1);
            Check(!map.ContainsKey(2) && map[1].wireFrame==8 && map[3].wireFrame==19 &&
                map[3].lastStateAt==Time.unscaledTime,"mixed stale/fresh keys");
            var aged=Client(2,99);
            aged.HandleCompanionEnds(End(10,5));aged.HandleCompanionState(State(9,5));
            Check(!aged.companionProxies.ContainsKey(1),"end before map prevents late state");
            aged.HandleCompanionState(Header(false,13,0,26,1,88));aged.HandleCompanionState(State(12,8));
            Check(!aged.companionProxies.ContainsKey(1),"empty global barrier");
            aged.HandleCompanionState(State(14,8));aged.HandleCompanionState(State(14,8,88,123,5));
            Check(aged.companionProxies[1][8].wireFrame==0,"duplicate sequence");
            aged.remotePlayers[1].originBinding=104;
            aged.HandleCompanionState(State(uint.MaxValue,7,104));aged.HandleCompanionState(State(0,7,104,123,42));
            aged.HandleCompanionEnds(End(uint.MaxValue,7,104));
            Check(aged.companionProxies[1][7].wireFrame==42,"binding reset and sequence wrap");
            for(uint i=1;i<=300;i++)aged.HandleCompanionEnds(End(i,i+100,104));
            aged.HandleCompanionState(State(0,101,104));
            Check(!aged.companionProxies[1].ContainsKey(101),"bounded eviction keeps closed prefix");
        }
        static void Warm(){
            var h=Convert(false);var c=Client(1,88);c.Equip(7);
            c.Deliver(h.last[1],c.manualPeer);
            byte[] fact=h.babyDragunHost.life.packet;
            h.Deliver(c.EchoPacket(),h.remotePlayers[1].handle);
            var s=Sender();var r=Client(2,99);
            var host=h.babyDragunHost;
            for(int pass=0;pass<2;pass++){
                int n=pass==0?512:8192;
                int before=h.sends[2];
#if MEASURE
                long start=GC.GetAllocatedBytesForCurrentThread();
#endif
                for(int i=0;i<n;i++){
                    Time.unscaledTime+=.125f;
                    var sprite=host.controller.HeadAnimator.sprite;
                    sprite.spriteId=i%100;sprite.FlipX=(i%2)==0;sprite.HeightOffGround=i*.5f;
                    sprite.transform.position=new Vector3(i,-i,.25f);
                    sprite.transform.lossyScale=new Vector3(1f,2f,3f);
                    host.controller.Segments[19].eulerAngles=new Vector3(0,0,i%360);
                    h.TickBabyDragun();c.HandleBabyDragun(h.pose);c.TickBabyDragun();
                    c.HandleBabyDragun(fact);
                    h.worldReplayOrigin.AdmitWorldEnvelope(88);
                    CompanionBabyReceiptPostfix(h,c.echo,h.remotePlayers[1].handle);
                    s.Emit();r.HandleCompanionState(s.page2);r.HandleCompanionState(s.page1);r.TickCompanionProxies(0);
                }
#if MEASURE
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                if(pass==1){
                    Console.WriteLine("warm iterations={0} allocatedBytes={1} (21 parts, retries/ACK, 466+626 B definitions)",n,bytes);
                    Check(bytes==0,"warm allocations");
                }
#endif
                Check(h.sends[1]==1 && h.sends[2]>before && r.companionProxies[1].Count==32 &&
                    c.babyDragunView.sprites[0].transform.position.x==n-1 && c.babyDragunView.sequence==host.sequence,
                    "measured work really applied");
                Check(Same(h.pose,BabyDragunWire.BuildPose(host.sequence,host.instanceKey,host.companionKey,
                    host.parts,21,1,255)),"reused pose parity");
            }
        }
        public static int Main(){
            try { Run(); return 0; }
            catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
        static void Run(){
            Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410,"protocol");
            var enemy=new GameObject();
            var ai=enemy.Add(new AIActor());enemy.Add(new DraGunController{aiActor=ai});
            GameManager.Instance.Dungeon.room.enemies.Add(ai);
            prefab=Baby(20);
            PickupObjectDatabase.item=new PlayerOrbitalItem{OrbitalPrefab=prefab.GetComponent<PlayerOrbital>()};
            Cancellation();Paging();Delivery();Warm();
            Console.WriteLine("PASS R12A checks={0} failures=0 wire=255 compat=410 offline=true",checks);
        }
'@
$fixture = $fixture.Replace('class tk2dSpriteAnimationClip {}','class tk2dSpriteAnimationClip { public enum WrapMode{Once,LoopSection} public WrapMode wrapMode; public int loopStart; public object[] frames; }')
$wire += 'class HoveringGunController {} class KageBunshinController {}'
$code = $fixture + "`n" + ($parts -join "`n") + "`n    }`n}`n" + ($wire -join "`n")
# Both compilations use strict C# 5. The framework pass exercises the real csc
# target; GC.GetAllocatedBytesForCurrentThread is measured on CoreCLR only.
$tmp0=$env:TMP; $temp0=$env:TEMP
$scratch=Join-Path ([IO.Path]::GetTempPath()) ('.r12a-' + [guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $scratch -ErrorAction Stop
try {
    $env:TMP=$env:TEMP=$scratch
    $path=Join-Path $scratch 'Probe.cs'
    $exe=Join-Path $scratch 'Probe.exe'
    [IO.File]::WriteAllText($path,$code,[Text.UTF8Encoding]::new($true))
    $csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $csc /nologo /langversion:5 /utf8output /optimize+ /warn:0 "/out:$exe" $path
    if ($LASTEXITCODE) { throw "Framework csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Framework fixture failed: $LASTEXITCODE" }
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0','/optimize+','/define:MEASURE'
    if([EtgMultiplayer.EtgMultiplayerPlugin]::Main() -ne 0){throw 'CoreCLR fixture failed'}
} finally {
    $env:TMP=$tmp0; $env:TEMP=$temp0
    $dir=Get-Item -LiteralPath $scratch -Force
    if ($dir.FullName -ne $scratch -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw 'Unexpected scratch directory'}
    foreach($f in Get-ChildItem -LiteralPath $scratch -Force) {
        if($f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $f.Name -notin 'Probe.cs','Probe.exe'){throw 'Unexpected scratch file'}
        [IO.File]::Delete($f.FullName)
    }
    [IO.Directory]::Delete($scratch)
}
