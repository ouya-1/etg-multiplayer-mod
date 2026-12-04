using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : new Vector2(x/magnitude,y/magnitude); } }
        public static Vector2 operator *(Vector2 value,float scale) { return new Vector2(value.x*scale,value.y*scale); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static Vector2 operator -(Vector2 value) { return new Vector2(-value.x,-value.y); }
        public static explicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a;y=b;z=c; }
    }
    public class GameObject
    {
        public bool activeInHierarchy=true,activeSelf=true;
        public int ActiveWrites;
        public void SetActive(bool active) { activeSelf=active;ActiveWrites++; }
    }
    public class Transform { public Vector3 position; }
    public class Component
    {
        private static int next;
        private int instance=++next;
        public Transform transform=new Transform();
        public GameObject gameObject=new GameObject();
        public MinorBreakable minor;
        public SpeculativeRigidbody specRigidbody;
        public bool enabled=true;
        public Renderer renderer=new Renderer();
        public int GetInstanceID() { return instance; }
        public T GetComponent<T>() where T:class
        { return this is SpeculativeRigidbody && typeof(T)==typeof(Projectile) ? ((SpeculativeRigidbody)this).projectile as T : minor as T; }
    }
    public class Renderer { public bool isVisible=true; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Sign(float value) { return value >= 0 ? 1 : -1; }
        public static float Min(float first,float second) { return Math.Min(first,second); }
    }
}
namespace Dungeonator
{
    public class Dungeon { public DungeonData data=new DungeonData(); }
    public class DungeonData { }
    public class RoomHandler
    {
        public static List<KickableObject> unassignedInteractableObjects=new List<KickableObject>();
        public HashSet<KickableObject> registered=new HashSet<KickableObject>();
        public bool IsRegistered(KickableObject item) { return registered.Contains(item); }
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type,string name)
        { foreach(var method in type.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static)) if(method.Name==name)return method;return null; }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type,string name) { } }
    public class Harmony
    {
        public void Patch(MethodInfo method,HarmonyMethod prefix=null,HarmonyMethod postfix=null)
        { if(method==null) throw new Exception("missing native boundary"); }
    }
}
public struct IntVector2
{
    public int x,y;
    public IntVector2(int a,int b) { x=a;y=b; }
    public static readonly IntVector2[] Cardinals={new IntVector2(0,1),new IntVector2(1,0),new IntVector2(0,-1),new IntVector2(-1,0)};
}
public static class BraveMathCollege
{
    public static float ActualSign(float value) { return Math.Sign(value); }
    public static int Calls;
    public static int VectorToQuadrant(Vector2 v)
    { Calls++; return Math.Abs(v.x)>Math.Abs(v.y)?(v.x>0?1:3):(v.y>0?0:2); }
}
public class SpeculativeRigidbody:Component
{
    public Projectile projectile;
    public object gameActor;
    public MinorBreakable minorBreakable { get { return minor; } }
    public delegate void OnPreRigidbodyCollisionDelegate(SpeculativeRigidbody own,PixelCollider ownCollider,SpeculativeRigidbody other,PixelCollider otherCollider);
    public OnPreRigidbodyCollisionDelegate OnPreRigidbodyCollision;
    public Vector2 Velocity,UnitCenter;
    public int Reinitializations;
    public void Reinitialize() { Reinitializations++; }
}
public partial class PixelCollider { }
public static partial class PhysicsEngine { public static bool SkipCollision; public static object PendingCastResult; }
public static class LinearCastResult
{
    public static class Pool { public static void Free(ref object result) { result=null; } }
}
public class Projectile
{
    public object Owner;
    public static explicit operator bool(Projectile projectile) { return projectile!=null; }
}
public class CollisionData
{
    public enum CollisionType { Rigidbody, TileMap }
    public CollisionType collisionType;
    public SpeculativeRigidbody OtherRigidbody;
    public Vector2 Normal, Contact;
}
public class SpriteCollection { public object[] spriteDefinitions=new object[600]; }
public class Sprite
{
    public int spriteId=3;
    public bool hasOffScreenCachedUpdate;
    public int offScreenCachedID;
    public SpriteCollection Collection=new SpriteCollection();
    public void SetSprite(int id) { spriteId=id; }
}
public class tk2dSpriteAnimationFrame
{
    public SpriteCollection spriteCollection;
    public int spriteId;
}
public class tk2dSpriteAnimationClip
{
    public string name;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class Animator
{
    public int Stops;
    public tk2dSpriteAnimation Library;
    public void Stop() { Stops++; }
}
public partial class MinorBreakable:Component
{
    public bool OnlyBrokenByCode,OnlyBreaksOnScreen,onlyVulnerableToGunfire,OnlyPlayerProjectilesCanBreak;
    public bool isInvulnerableToGameActors,isImpermeableToGameActors,stopsBullets;
    private bool m_isBroken { get { return IsBroken; } }
    public bool IsBroken,goopsOnBreak=true,canSpawnFairy=true,FailBreak;
    public bool destroyOnBreak=true,makeParallelOnBreak=true,explodesOnBreak=true;
    public string breakAnimName="red_barrel_explode_idle",BrokenAnimation;
    public int BreakCalls;
    public Vector3 BrokenAt;
    public void Break() { BreakCalls++; if(FailBreak)return; IsBroken=true;BrokenAt=transform.position;BrokenAnimation=breakAnimName; }
    public void Break(Vector2 direction) { Break(); }
}
public class HealthHaver { public bool IsDead; }
public class PlayerController
{
    public HealthHaver healthHaver=new HealthHaver();
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public Vector2 CenterPosition;
    public bool IsGhost,IsInputOverridden,IsFalling,IsEthereal,IsDodgeRolling;
}
public class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon=new Dungeon();
    public PlayerController PrimaryPlayer=new PlayerController();
}
public static class NativeRoomLookup
{
    public static RoomHandler Room=new RoomHandler(),Other=new RoomHandler();
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return position.x>100?Other:Room; }
}
public partial class KickableObject:Component
{
    public int Stops;
    private void OnPlayerCollision(CollisionData collision) { }
    public bool ThrowKick;
    public int Kicks,Deregistrations,LastQuadrant;
    public Sprite sprite=new Sprite();
    public Animator spriteAnimator=new Animator();
    public GameObject timerVFX;
    public bool RollingDestroysSafely=true;
    public string RollingBreakAnim="red_barrel_break";
    public string[] impactAnimations={"red_barrel_explode_north","red_barrel_explode_right","red_barrel_explode_south","red_barrel_explode_left"};
    public KickableObject()
    {
        specRigidbody=new SpeculativeRigidbody();
        minor=new MinorBreakable();minor.transform=transform;specRigidbody.minor=minor;
        var clips=new List<tk2dSpriteAnimationClip>();
        string[] names={"red_barrel_explode_right","red_barrel_explode_left","red_barrel_explode_north","red_barrel_explode_south","red_barrel_explode_idle","red_barrel_break"};
        int[][] sprites={new[]{339,354},new[]{339,354},new[]{320,345},new[]{320,345},new[]{359,361},new[]{360}};
        for(int index=0;index<names.Length;index++)
        {
            var frames=new List<tk2dSpriteAnimationFrame>();
            foreach(int spriteId in sprites[index]) frames.Add(new tk2dSpriteAnimationFrame { spriteCollection=sprite.Collection,spriteId=spriteId });
            clips.Add(new tk2dSpriteAnimationClip { name=names[index],frames=frames.ToArray() });
        }
        spriteAnimator.Library=new tk2dSpriteAnimation { clips=clips.ToArray() };
    }
    public float GetDistanceToPoint(Vector2 p) { return (float)Math.Sqrt((p.x-transform.position.x)*(p.x-transform.position.x)+(p.y-transform.position.y)*(p.y-transform.position.y)); }
    public void ForceDeregister() { Deregistrations++;NativeRoomLookup.Room.registered.Remove(this);RoomHandler.unassignedInteractableObjects.Remove(this); }
    public void Start() { }
    public void StopRolling() { specRigidbody.Velocity=Vector2.zero; }
    public void StopRolling(bool bounceBack) { Stops++;StopRolling();EtgMultiplayer.EtgMultiplayerPlugin.KickableMotionPostfix(this); }
    public void Interact(PlayerController p)
    {
        if(!EtgMultiplayer.EtgMultiplayerPlugin.KickableInteractPrefix(this,p))return;
        ForceDeregister();Kick(p.specRigidbody);
    }
    public void Kick(SpeculativeRigidbody kicker)
    {
        if(!EtgMultiplayer.EtgMultiplayerPlugin.KickableKickPrefix(this))return;
        Kicks++; if(ThrowKick)throw new Exception("native kick failed");
        int quadrant;
        IntVector2 direction=GetFlipDirection(kicker,out quadrant);
        LastQuadrant=quadrant;specRigidbody.Velocity=new Vector2(direction.x*3,direction.y*3);
        EtgMultiplayer.EtgMultiplayerPlugin.KickableMotionPostfix(this);
    }
    public IntVector2 GetFlipDirection(SpeculativeRigidbody kicker,out int quadrant)
    {
        quadrant=0;IntVector2 direction=new IntVector2();
        if(!EtgMultiplayer.EtgMultiplayerPlugin.KickableDirectionPrefix(this,ref quadrant,ref direction))return direction;
        quadrant=BraveMathCollege.VectorToQuadrant(specRigidbody.UnitCenter-kicker.UnitCenter);
        return IntVector2.Cardinals[quadrant];
    }
}
namespace EtgMultiplayer
{
    public struct FireplaceEvent { public int Slot; }
    public static class FireplaceWire
    {
        public const byte EnvironmentKind=9;
        public static bool TryRead(byte[] p,uint m,byte r,bool request,out FireplaceEvent value)
        { value=new FireplaceEvent();return false; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Blockner requests are outside the kickable fixture."); }
        private sealed class NpcPersonalVariant { public int source; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the kickable fixture."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        { throw new NotSupportedException("Personal NPC execution is outside the kickable fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic=0x4D475445;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private const byte ProtocolRevision=/*REVISION*/99,EnvironmentMinor=1,EnvironmentTableSpawn=4,EnvironmentTrap=6;
        private const byte EnvironmentDamaged=4,EnvironmentFlipRequest=5,EnvironmentTrapRequest=6;
        private const byte EnvironmentAckApplied=1,EnvironmentAckUnknown=3,EnvironmentAckBusy=4;
        private const int EnvironmentPacketSize=40,EnvironmentFlipDirectionOffset=26;
        private bool IsClient,sessionStarted=true,hosting=true,localDowned,ready=true,TransportReady=true,HasManualPeer=true;
        private bool remoteFresh=true,remoteDown,replayingEnvironment,replayingTrap;
        private int mySlot=1,hostFloorCounter=1,genericApplies;
        private int clearedReplayId;
        private uint environmentRequestCounter,sessionEpoch=1;
        private Vector2 remotePosition;
        private sealed class ClientEnvironmentRequest { public int id;public byte[] packet; }
        private readonly Dictionary<uint,ClientEnvironmentRequest> pendingEnvironmentRequests=new Dictionary<uint,ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends=new List<byte[]>(),broadcasts=new List<byte[]>();
        private readonly List<byte> acknowledgements=new List<byte>();
        private readonly System.Diagnostics.Stopwatch profileClock=System.Diagnostics.Stopwatch.StartNew();
        private struct PeerHandle { }
        private sealed class Peer
        {
            public byte remoteGunState;
            public bool hasPos=true;
            public int floor=1;
            public float lastPacketTime;
            public Guid participantId;
            public int assignedSlot=1,environmentInFlight;
            public uint connectionGeneration=1;
            public PeerHandle handle;
            public EnvironmentTransactionLedger environmentLedger=new EnvironmentTransactionLedger();
        }
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies=new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<int, Peer> remotePlayers=new Dictionary<int, Peer>();
        // QUEUE_SOURCE
        // MINOR_REPLAY_SOURCE
        private byte ApplyFireplaceRequest(byte[] packet,int slot,bool waitForPosition = false) { throw new Exception("wrong fireplace dispatcher"); }
        private byte ApplyTorchRequest(TorchEvent value) { throw new Exception("wrong torch dispatcher"); }
        private byte ApplyTruthChestRequest(int id)
        { throw new NotSupportedException("Truth chest requests are outside the kickable fixture."); }
        private void HandleCursePotRequest(byte[] packet,Peer connection) { throw new Exception("wrong curse-pot dispatcher"); }
        private void ClearPendingEnvironmentReplay(int id) { clearedReplayId=id; }
        private bool EnvironmentRequestAnswersWithoutWork(int id,byte kind) { throw new Exception("kickable entered generic fast path"); }
        private byte ReplyEnvironmentTerminalState(int id,uint txn,PeerHandle source) { throw new Exception("wrong terminal dispatcher"); }
        private void SendEnvironmentAck(PeerHandle source,byte status,uint txn,int id,float applied) { acknowledgements.Add(status); }
        private byte ApplyEnvironmentRequest(byte[] packet,int slot,uint txn,PeerHandle source) { genericApplies++; return EnvironmentAckApplied; }
        private const byte EnvironmentLedgerRetryable = 5;
        private static bool IsEnvironmentDirection(byte value) { return value%2==0&&value<=6; }
        private static double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double ms,string name) { }
        private void PerfBusinessApplied(float start,string name) { }
        private bool EnvironmentSceneReady() { return ready; }
        private bool IsCoopDown(int slot) { return remoteDown; }
        private bool TryCoopPosition(int slot,out Vector2 p) { p=remotePosition;return remoteFresh; }
        private static bool IsFinite(float value) { return !float.IsNaN(value)&&!float.IsInfinity(value); }
        private static int ComputeEnvironmentId(byte kind,Component item) { return 123+(int)item.transform.position.x*100; }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void EnvironmentLogThrottled(string key,string message) { }
        // #642：`KickableInteractPrefix` 现在会调这条采集。本夹具切的是 kick 的方向/重放面，
        // 声通道由 test_kickable_kick_audio_*.ps1 三套单独覆盖；这里只补一个计数桩，
        // 让切片能编译，且能把「主机会采一次、客机不采」也断出来。
        private int kickAudioCaptures;
        private void CaptureKickableKickAudio(KickableBinding binding,int requesterSlot) { kickAudioCaptures++; }
        private void DispatchEnvironmentRequest(byte[] packet,int id,uint txn)
        { pendingEnvironmentRequests.Add(txn,new ClientEnvironmentRequest { id=id,packet=packet }); }
        private bool TryReplayEnvironmentState(byte[] packet)
        {
            KickableBinding binding=FindKickable(BitConverter.ToInt32(packet,8));
            if(binding==null)return false;
            MinorBreakable minor=binding.minor;
            Vector2 position=new Vector2(BitConverter.ToSingle(packet,16),BitConverter.ToSingle(packet,20));
            return ReplayMinorForTest(minor,position);
        }
        private static int checks;
        private static void Check(bool value,string label) { checks++;if(!value)throw new Exception("FAIL: "+label); }
        private static EtgMultiplayerPlugin Setup(bool client,out KickableObject item)
        {
            kickableBindings.Clear();RoomHandler.unassignedInteractableObjects.Clear();
            Instance=new EtgMultiplayerPlugin { IsClient=client,remotePosition=new Vector2(-0.5f,0) };
            GameManager.Instance=new GameManager();NativeRoomLookup.Room=new RoomHandler();
            item=new KickableObject();NativeRoomLookup.Room.registered.Add(item);
            KickableStartPostfix(item);
            return Instance;
        }
        private static byte[] Request(uint sequence)
        { return KickableWire.Build(Magic,ProtocolRevision,true,new KickableEvent { Id=123,Sequence=sequence,Slot=1 }); }
        private static byte[] State(uint sequence,float x,byte flags)
        { return KickableWire.Build(Magic,ProtocolRevision,false,new KickableEvent { Id=123,Sequence=sequence,X=x,Y=2,Z=7,Flags=flags,Sprite=(flags&KickableWire.Broken)!=0?359:4 }); }
        private static void WireTests()
        {
            KickableEvent value;
            Check(KickableWire.TryRead(State(1,5,1),Magic,ProtocolRevision,false,out value)&&value.Z==7&&value.Sprite==4,"state wire round trip");
            Check(KickableWire.TryRead(Request(1),Magic,ProtocolRevision,true,out value)&&value.Slot==1,"request wire round trip");
            foreach(int offset in new int[]{0,4,5,6,7,24,25,26,27,36,37,38,39})
            { byte[] packet=State(1,5,1);packet[offset]=offset==7?(byte)(ProtocolRevision-1):(byte)255;Check(!KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value),"invalid state field "+offset); }
            foreach(int offset in new int[]{16,20,28})
            { byte[] packet=State(1,5,1);Array.Copy(BitConverter.GetBytes(float.NaN),0,packet,offset,4);Check(!KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value),"nonfinite state "+offset); }
            Check(!KickableWire.TryRead(null,Magic,ProtocolRevision,false,out value),"null rejected");
            Check(!KickableWire.TryRead(new byte[39],Magic,ProtocolRevision,false,out value),"short rejected");
            Check(!KickableWire.TryRead(State(0,5,0),Magic,ProtocolRevision,false,out value),"zero sequence rejected");
            var previous=new KickableEvent { Id=123,Sequence=uint.MaxValue,Flags=0 };
            var next=new KickableEvent { Id=123,Sequence=1,Flags=2 };
            Check(KickableWire.Supersedes(previous,next),"serial wrap advances");
            previous=next;next.Sequence=2;next.Flags=0;
            Check(!KickableWire.Supersedes(previous,next),"broken cannot become alive");
            next.Flags=2;next.Sequence=1;
            Check(!KickableWire.Supersedes(previous,next),"duplicate not newer");
        }
        private static void RuntimeTests()
        {
            KickableObject item;
            var p=Setup(true,out item);
            item.Interact(GameManager.Instance.PrimaryPlayer);item.Kick(GameManager.Instance.PrimaryPlayer.specRigidbody);
            Check(item.Kicks==0&&item.Deregistrations==0,"client never runs native kick");
            Check(p.pendingEnvironmentRequests.Count==1,"client queues request");
            item.Interact(GameManager.Instance.PrimaryPlayer);
            Check(p.pendingEnvironmentRequests.Count==1,"pending kick deduplicated");
            kickableBindings.Clear();
            item.Interact(GameManager.Instance.PrimaryPlayer);item.Kick(GameManager.Instance.PrimaryPlayer.specRigidbody);
            Check(item.Kicks==0&&p.pendingEnvironmentRequests.Count==1,"native initialization gap never enables client physics");
            KickableStartPostfix(item);
            item.transform.position=new Vector3(8,0,0);
            Check(KickableEnvironmentId(item.minor)==123,"authored identity survives movement");
            p.ClearKickables();
            Check(KickableEnvironmentId(item.minor)==123,"network reset preserves native identity");
            GameManager.Instance.Dungeon=new Dungeon();
            Check(KickableEnvironmentId(item.minor)==0,"old world binding rejected");
            p=Setup(false,out item);
            GameManager.Instance.PrimaryPlayer.specRigidbody.UnitCenter=new Vector2(0,10);
            Check(p.ApplyKickableRequest(Request(1),1)==EnvironmentAckApplied&&item.LastQuadrant==1,"remote direction uses native quadrant with remote center");
            Check(GameManager.Instance.PrimaryPlayer.specRigidbody.UnitCenter.y==10,"request never moves host player");
            Check(p.requestedKickable==null,"success releases direction scope");
            Check(p.ApplyKickableRequest(Request(2),1)==EnvironmentAckUnknown&&item.Kicks==1,"moving object not kicked twice");
            item.StopRolling();p.remotePosition=new Vector2(-1,0);
            Check(p.ApplyKickableRequest(Request(3),1)==EnvironmentAckUnknown,"strict range boundary");
            p.remotePosition=new Vector2(101,0);
            Check(p.ApplyKickableRequest(Request(4),1)==EnvironmentAckUnknown,"different native room rejected");
            p.remotePosition=new Vector2(-0.5f,0);p.remoteFresh=false;
            Check(p.ApplyKickableRequest(Request(5),1)==EnvironmentAckUnknown,"stale peer pose rejected");
            p.remoteFresh=true;p.remoteDown=true;
            Check(p.ApplyKickableRequest(Request(6),1)==EnvironmentAckUnknown,"downed peer rejected");
            p.remoteDown=false;item.ThrowKick=true;
            Check(p.ApplyKickableRequest(Request(7),1)==EnvironmentAckUnknown&&p.requestedKickable==null,"failure releases direction scope");
            p=Setup(true,out item);
            p.HandleKickableState(State(1,5,1));p.TickKickables(0.1f);
            Check(item.transform.position.x==5&&item.transform.position.z==7&&item.specRigidbody.Velocity.sqrMagnitude==0,"authoritative pose without client physics");
            Check(item.Kicks==0&&item.sprite.spriteId==4&&item.spriteAnimator.Stops==1,"sprite pose without native kick");
            Check(item.Deregistrations==1,"moving replica not interactable");
            p.HandleKickableState(State(2,6,0));p.TickKickables(0.1f);
            Check(RoomHandler.unassignedInteractableObjects.Contains(item),"native stopped interactable membership restored");
            int reinitializations=item.specRigidbody.Reinitializations;
            p.HandleKickableState(State(1,3,1));p.TickKickables(0.1f);
            Check(item.transform.position.x==6&&item.specRigidbody.Reinitializations==reinitializations,"old pose cannot overwrite newer stop");
            p.HandleKickableState(State(3,9,2));p.TickKickables(0.1f);
            Check(item.minor.IsBroken&&item.minor.BrokenAt.x==9,"break occurs at authoritative final position");
            Check(!item.minor.goopsOnBreak&&item.minor.canSpawnFairy,"delayed break cannot produce duplicate gameplay goop");
            p.HandleKickableState(State(4,2,0));p.TickKickables(0.1f);
            Check(item.transform.position.x==9&&item.minor.BreakCalls==1,"late alive cannot resurrect broken replica");
            p.HandleKickableState(State(5,9,2));p.TickKickables(0.1f);
            Check(item.minor.BreakCalls==1,"repeated terminal does not break twice");
            p=Setup(true,out item);
            Check(!p.ReplayMinorForTest(item.minor,new Vector2(31,2))&&item.minor.BreakCalls==0,
                "generic break waits for the authored terminal sprite");
            p.HandleKickableState(State(1,31,2));
            Check(p.ReplayMinorForTest(item.minor,new Vector2(31,2))&&item.minor.BrokenAt.x==31&&item.minor.BrokenAt.z==7,
                "generic break arriving first uses authoritative final position");
            p.TickKickables(0.1f);
            p.HandleKickableState(State(2,4,1));p.TickKickables(0.1f);
            Check(item.transform.position.x==31&&item.minor.BreakCalls==1,
                "late rolling snapshot cannot move generic broken replica");
            p=Setup(true,out item);item.minor.FailBreak=true;
            p.HandleKickableState(State(1,9,2));p.TickKickables(0.1f);
            Check(!item.minor.IsBroken&&item.minor.goopsOnBreak&&p.kickableSnapshots[123].applied==0,"failed native break remains retryable without field corruption");
            item.minor.FailBreak=false;p.TickKickables(0.1f);
            Check(item.minor.IsBroken,"native break retry succeeds");
            p=Setup(true,out item);kickableBindings.Clear();
            p.HandleKickableState(State(1,9,2));p.TickKickables(10f);
            Check(p.kickableSnapshots.Count==1&&p.kickableSnapshots[123].applied==0,"missing binding retained");
            KickableStartPostfix(item);p.TickKickables(0.1f);
            Check(item.minor.IsBroken,"late native start replays terminal");
            p=Setup(false,out item);item.minor.IsBroken=true;
            p.CaptureKickableBreak(item.minor);int sent=p.broadcasts.Count;kickableBindings.Clear();
            p.TickKickables(1f);
            Check(p.broadcasts.Count==sent+1,"destroyed native object terminal retained");
            p.ClearKickables();p.TickKickables(1f);
            Check(p.kickableSnapshots.Count==0&&p.broadcasts.Count==sent+1,"floor reset clears terminal replay");
            p=Setup(true,out item);
            for(int i=0;i<KickableCapacity+1;i++)
            {
                byte[] packet=State((uint)i+1,4,0);
                Array.Copy(BitConverter.GetBytes(i+1),0,packet,8,4);
                p.HandleKickableState(packet);
            }
            Check(p.kickableSnapshots.Count==KickableCapacity,"snapshot capacity bounded");
            byte[] newer=State(500,9,2);Array.Copy(BitConverter.GetBytes(1),0,newer,8,4);
            p.HandleKickableState(newer);
            Check(p.kickableSnapshots[1].value.Sequence==500,"full capacity permits existing identity update");
            p=Setup(true,out item);
            KickableObject duplicate=new KickableObject();KickableStartPostfix(duplicate);
            p.HandleKickableState(State(1,4,1));p.TickKickables(1f);
            Check(item.transform.position.x==0&&duplicate.transform.position.x==0,"ambiguous authored identity not replayed");
            p=Setup(true,out item);
            var many=new List<KickableObject> { item };
            for(int i=1;i<17;i++)
            {
                var nextItem=new KickableObject();
                nextItem.transform.position=new Vector3(i,0,0);
                KickableStartPostfix(nextItem);many.Add(nextItem);
            }
            for(int i=0;i<17;i++)
            {
                byte[] packet=State(1,50+i,1);
                Array.Copy(BitConverter.GetBytes(123+i*100),0,packet,8,4);
                p.HandleKickableState(packet);
            }
            p.TickKickables(0.1f);
            int moved=0;
            foreach(var nextItem in many)if(nextItem.specRigidbody.Reinitializations>0)moved++;
            Check(moved==16,"client replay obeys sixteen-operation frame budget");
            p.TickKickables(0.1f);moved=0;
            foreach(var nextItem in many)if(nextItem.specRigidbody.Reinitializations>0)moved++;
            Check(moved==17,"budget-deferred snapshot replays on next tick");
        }
        private static void BreakAnimationTests()
        {
            int[] sprites={359,361,320,345,339,354,360};
            string[] clips={"red_barrel_explode_idle","red_barrel_explode_idle","red_barrel_explode_north","red_barrel_explode_north","red_barrel_explode_right","red_barrel_explode_right","red_barrel_break"};
            for(int index=0;index<sprites.Length;index++)
            {
                KickableObject item;
                var plugin=Setup(true,out item);
                item.minor.breakAnimName="red_barrel_break";
                item.minor.makeParallelOnBreak=false;item.minor.explodesOnBreak=false;
                byte[] packet=State(1,17,2);
                Array.Copy(BitConverter.GetBytes(sprites[index]),0,packet,32,4);
                plugin.HandleKickableState(packet);plugin.TickKickables(0.1f);
                Check(item.minor.IsBroken&&item.minor.BrokenAnimation==clips[index],"terminal sprite selects native break clip "+sprites[index]);
                bool safe=sprites[index]==360;
                Check(item.minor.destroyOnBreak&&item.minor.makeParallelOnBreak==!safe&&item.minor.explodesOnBreak==!safe,
                    "terminal clip preserves authored or safe break branch "+sprites[index]);
                Check(item.Kicks==0&&!item.minor.goopsOnBreak,"terminal animation adds no client physics or goop "+sprites[index]);
                Check(plugin.clearedReplayId==123,"terminal animation retires generic pending replay "+sprites[index]);
                plugin.HandleKickableState(packet);plugin.TickKickables(0.1f);
                Check(item.minor.BreakCalls==1,"terminal animation does not repeat "+sprites[index]);
            }
            KickableObject waiting;
            var pending=Setup(true,out waiting);
            pending.HandleKickableState(State(1,5,1));
            Check(!pending.ReplayMinorForTest(waiting.minor,new Vector2(17,2))&&waiting.minor.BreakCalls==0,
                "rolling snapshot cannot authorize terminal animation");
            byte[] unmatched=State(2,17,2);
            Array.Copy(BitConverter.GetBytes(500),0,unmatched,32,4);
            pending.HandleKickableState(unmatched);pending.TickKickables(0.1f);
            Check(waiting.minor.BreakCalls==0&&waiting.minor.breakAnimName=="red_barrel_explode_idle"
                &&waiting.minor.explodesOnBreak,"unmatched sprite does not consume or replace native break");
            pending.HandleKickableState(State(3,17,2));pending.TickKickables(0.1f);
            Check(waiting.minor.IsBroken&&waiting.minor.BreakCalls==1,"later valid terminal completes pending animation");
            pending=Setup(true,out waiting);
            pending.HandleKickableState(State(1,17,2));pending.ClearKickables();
            Check(!pending.ReplayMinorForTest(waiting.minor,new Vector2(17,2)),"reset removes prior terminal animation input");
            var ordinary=new MinorBreakable();
            Check(pending.ReplayMinorForTest(ordinary,new Vector2(17,2))&&ordinary.IsBroken,
                "non-kickable keeps native generic break");
            var host=Setup(false,out waiting);
            waiting.minor.IsBroken=true;waiting.sprite.spriteId=4;
            waiting.sprite.hasOffScreenCachedUpdate=true;waiting.sprite.offScreenCachedID=360;
            host.CaptureKickableBreak(waiting.minor);
            Check(host.kickableSnapshots[123].value.Sprite==360,
                "offscreen terminal captures native cached break frame");
            waiting.minor.IsBroken=false;waiting.specRigidbody.Velocity=new Vector2(3,0);
            host.CaptureKickable(FindKickable(waiting),true);
            Check(host.kickableSnapshots[123].value.Sprite==4,
                "offscreen terminal capture leaves rolling sampling unchanged");
        }
        private static void QueueTests()
        {
            KickableObject item;
            var p=Setup(false,out item);var peer=new Peer();
            p.HandleEnvironmentRequest(Request(1),peer);p.HandleEnvironmentRequest(Request(1),peer);
            Check(item.Kicks==0&&p.pendingHostEnvironmentCount==1&&p.acknowledgements[0]==EnvironmentAckBusy,"pending duplicate not acknowledged as executed");
            p.TickHostEnvironmentRequests();
            Check(item.Kicks==1&&p.genericApplies==0&&peer.environmentInFlight==0,"queue uses native kick dispatcher");
            p.HandleEnvironmentRequest(Request(1),peer);
            Check(p.acknowledgements[p.acknowledgements.Count-1]==EnvironmentAckApplied&&item.Kicks==1,"completed duplicate returns committed result");
            foreach(string stale in new[]{"epoch","floor","generation"})
            {
                p=Setup(false,out item);peer=new Peer();p.HandleEnvironmentRequest(Request(1),peer);
                if(stale=="epoch")p.sessionEpoch++;else if(stale=="floor")p.hostFloorCounter++;else peer.connectionGeneration++;
                p.TickHostEnvironmentRequests();
                Check(item.Kicks==0&&peer.environmentInFlight==0&&p.acknowledgements[0]==EnvironmentAckUnknown,"queued identity rejected "+stale);
                p.HandleEnvironmentRequest(Request(1),peer);
                Check(p.acknowledgements[1]==EnvironmentAckUnknown,"stale duplicate remains terminal");
            }
            p=Setup(false,out item);peer=new Peer();byte[] wrong=Request(1);wrong[6]=2;
            p.HandleEnvironmentRequest(wrong,peer);
            Check(p.pendingHostEnvironmentCount==0,"transport slot spoof rejected");
            p.pendingHostEnvironmentCount=PendingHostRequestCapacity;p.HandleEnvironmentRequest(Request(1),peer);
            Check(peer.environmentLedger.IsNew(1)&&p.acknowledgements[0]==EnvironmentAckBusy,"full queue leaves transaction retryable");
            p.pendingHostEnvironmentCount=0;p.HandleEnvironmentRequest(Request(1),peer);p.TickHostEnvironmentRequests();
            Check(item.Kicks==1,"capacity retry executes");
        }
        private static void FuseTests()
        {
            const byte fuseFlag=4;
            KickableEvent value;
            foreach(byte flags in new byte[]{0,1,2,4,5,6})
                Check(KickableWire.TryRead(State(1,5,flags),Magic,ProtocolRevision,false,out value)&&value.Flags==flags,
                    "fuse flags round trip "+flags);
            foreach(byte flags in new byte[]{3,7,8})
                Check(!KickableWire.TryRead(State(1,5,flags),Magic,ProtocolRevision,false,out value),"invalid fuse combination "+flags);
            byte[] request=Request(1);request[26]=fuseFlag;
            Check(!KickableWire.TryRead(request,Magic,ProtocolRevision,true,out value),"request cannot supply a fuse state");
            KickableObject item;
            var host=Setup(false,out item);
            item.specRigidbody.Velocity=new Vector2(3,0);
            host.CaptureKickable(FindKickable(item),true);
            byte[] packet=host.broadcasts[host.broadcasts.Count-1];
            Check(KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value)&&value.Flags==KickableWire.Rolling,
                "ordinary rolling does not invent a fuse");
            item.timerVFX=new GameObject { activeSelf=false };
            host.CaptureKickable(FindKickable(item),true);packet=host.broadcasts[host.broadcasts.Count-1];
            Check(KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value)&&value.Flags==KickableWire.Rolling,
                "inactive spark stays absent despite rolling");
            item.timerVFX.SetActive(true);
            host.CaptureKickable(FindKickable(item),true);packet=host.broadcasts[host.broadcasts.Count-1];
            Check(KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value)&&value.Flags==(KickableWire.Rolling|fuseFlag),
                "capture reads the actual active spark");
            Check(Math.Abs(host.kickableSnapshots[123].publishAt-host.kickableClock-.05f)<.00001f,
                "fusing rolling retains fifty millisecond cadence");
            var client=Setup(true,out item);item.timerVFX=new GameObject { activeSelf=false };
            client.HandleKickableState(packet);client.TickKickables(.1f);
            Check(item.timerVFX.activeSelf&&item.Kicks==0&&item.minor.BreakCalls==0,
                "real captured packet activates existing spark without kick or break");
            int activeWrites=item.timerVFX.ActiveWrites;
            client.HandleKickableState(packet);client.TickKickables(.1f);
            Check(item.timerVFX.ActiveWrites==activeWrites,"duplicate snapshot does not restart spark");
            client.HandleKickableState(State(4,5,fuseFlag));client.TickKickables(.1f);
            Check(item.timerVFX.activeSelf&&item.minor.BreakCalls==0,"stopped fusing spark stays active");
            client.HandleKickableState(State(5,5,0));client.TickKickables(.1f);
            Check(!item.timerVFX.activeSelf,"actual cleared spark bit deactivates existing child");
            host=Setup(false,out item);item.timerVFX=new GameObject { activeSelf=true };
            host.CaptureKickable(FindKickable(item),true);packet=host.broadcasts[host.broadcasts.Count-1];
            Check(KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value)&&value.Flags==fuseFlag,
                "capture retains spark after rolling stops");
            item.minor.IsBroken=true;item.specRigidbody.Velocity=new Vector2(3,0);item.sprite.spriteId=359;
            host.CaptureKickableBreak(item.minor);packet=host.broadcasts[host.broadcasts.Count-1];
            Check(KickableWire.TryRead(packet,Magic,ProtocolRevision,false,out value)&&value.Flags==(KickableWire.Broken|fuseFlag),
                "broken capture retains actual spark and excludes rolling");
            client=Setup(true,out item);item.timerVFX=new GameObject { activeSelf=false };
            client.HandleKickableState(State(1,31,KickableWire.Broken));
            Check(client.ReplayMinorForTest(item.minor,new Vector2(31,2)),"generic first break reaches real minor replay body");
            // Retire the authorizing pose so this case reaches the broken replay guard, not Supersedes.
            client.ClearKickables();item.timerVFX.SetActive(true);
            client.HandleKickableState(State(2,5,KickableWire.Rolling));client.TickKickables(.1f);
            Check(item.timerVFX.activeSelf,"late alive snapshot does not regress a generic broken spark");
            client=Setup(true,out item);item.timerVFX=new GameObject { activeSelf=false };
            client.HandleKickableState(State(1,31,KickableWire.Broken));
            client.ReplayMinorForTest(item.minor,new Vector2(31,2));
            client.HandleKickableState(packet);client.TickKickables(.1f);
            Check(item.timerVFX.activeSelf&&item.minor.BreakCalls==1&&item.transform.position.x==31,
                "generic first broken snapshot still applies spark without moving or breaking twice");
            client.HandleKickableState(State(3,5,KickableWire.Broken));client.TickKickables(.1f);
            Check(!item.timerVFX.activeSelf&&item.minor.BreakCalls==1,"new terminal spark clear does not break twice");
            client=Setup(true,out item);item.timerVFX=new GameObject { activeSelf=false };
            client.HandleKickableState(State(1,9,(byte)(KickableWire.Broken|fuseFlag)));client.TickKickables(.1f);
            Check(item.timerVFX.activeSelf&&item.minor.BreakCalls==1,"special first applies spark before normal break");
            client=Setup(true,out item);item.timerVFX=new GameObject { activeSelf=false };kickableBindings.Clear();
            client.HandleKickableState(State(1,5,(byte)(KickableWire.Rolling|fuseFlag)));client.TickKickables(.1f);
            Check(!item.timerVFX.activeSelf&&client.kickableSnapshots[123].applied==0,"missing binding does not fabricate spark");
            KickableStartPostfix(item);client.TickKickables(.1f);
            Check(item.timerVFX.activeSelf,"late binding consumes retained actual spark state");
            client.ClearKickables();activeWrites=item.timerVFX.ActiveWrites;client.TickKickables(.1f);
            Check(item.timerVFX.ActiveWrites==activeWrites&&client.kickableSnapshots.Count==0,"cleared state does not replay old spark");
            client=Setup(true,out item);
            client.HandleKickableState(State(1,5,(byte)(KickableWire.Rolling|fuseFlag)));client.TickKickables(.1f);
            Check(item.timerVFX==null&&item.Kicks==0,"no authored spark means no new object");
        }
        public static int Main()
        {
            try { RemoteCollisionTests();WireTests();RuntimeTests();FuseTests();BreakAnimationTests();QueueTests();Console.WriteLine("PASS kickable checks="+checks);return 0; }
            catch(Exception e) { Console.WriteLine(e.Message);return 1; }
        }
    }
}
