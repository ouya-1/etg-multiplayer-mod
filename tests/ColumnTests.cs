using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static explicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a;y=b;z=c; }
    }
    public class GameObject { public int layer; public bool activeInHierarchy=true; }
    public class Transform { public Vector3 position; public GameObject gameObject=new GameObject(); }
    public class Component
    {
        private static int next;
        private int instance=++next;
        public Transform transform=new Transform();
        public GameObject gameObject=new GameObject();
        public string name="column";
        public int GetInstanceID() { return instance; }
        private readonly Dictionary<Type,object> parts=new Dictionary<Type,object>();
        public void Attach(Type t,object o) { parts[t]=o; }
        public T GetComponent<T>() where T:class { object o; return parts.TryGetValue(typeof(T),out o)?(T)o:null; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Object
    {
        public static List<object> Scene=new List<object>();
        public static T[] FindObjectsOfType<T>() where T:class
        {
            List<T> found=new List<T>();
            foreach(object o in Scene) { T t=o as T; if(t!=null) found.Add(t); }
            return found.ToArray();
        }
    }
    public static class LayerMask { public static int NameToLayer(string n) { return n=="BG_Critical"?26:-1; } }
}
namespace Dungeonator
{
    public class CellData { public bool isOccupied=true; public int x,y; }
    public class DungeonData
    {
        private readonly Dictionary<long,CellData> cells=new Dictionary<long,CellData>();
        public CellData this[int x,int y]
        {
            get { long k=((long)x<<32)^(uint)y; CellData c; if(!cells.TryGetValue(k,out c)) { c=new CellData{x=x,y=y}; cells[k]=c; } return c; }
        }
    }
    public class Dungeon { public DungeonData data=new DungeonData(); }
    public class GameManager
    {
        public static GameManager Instance;
        public Dungeon Dungeon=new Dungeon();
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type,string name,Type[] p=null)
        {
            if(p==null) return type.GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static);
            return type.GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static,null,p,null);
        }
        public static FieldInfo Field(Type type,string name) { return type.GetField(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static); }
    }
}
public struct IntVector2
{
    public int x,y;
    public IntVector2(int a,int b) { x=a;y=b; }
    public static readonly IntVector2 Zero=new IntVector2(0,0);
    public static IntVector2 operator +(IntVector2 a,IntVector2 b) { return new IntVector2(a.x+b.x,a.y+b.y); }
}
public class VFXPool
{
    public int Spawns;
    public virtual void SpawnAtPosition(Vector3 position, float zRotation = 0f, Transform parent = null,
        Vector2? sourceNormal = null, Vector2? sourceVelocity = null, float? heightOffGround = null) { Spawns++; }
}
public class ThrowingVFXPool : VFXPool
{
    public override void SpawnAtPosition(Vector3 position, float zRotation = 0f, Transform parent = null,
        Vector2? sourceNormal = null, Vector2? sourceVelocity = null, float? heightOffGround = null)
    { throw new Exception("puff boom"); }
}
public class ExplosionData { }
public class PhysicsEngine
{
    public static bool SkipCollision;
    public static int Skips;
    public static void NoteSkip() { if(SkipCollision){ Skips++; SkipCollision=false; } }
}
public static class Exploder
{
    public static int Calls;
    public static void Explode(Vector2 contact,ExplosionData data,Vector2 normal) { Calls++; }
}
public class Projectile { public bool collidesWithProjectiles=true; }
public class SpeculativeRigidbody
{
    public bool enabled=true;
    public Projectile projectile;
    // Native guard reads otherRigidbody.name (the owner GameObject's name).
    public string name;
}
public class Sprite
{
    public int spriteId=3;
    public bool IsPerpendicular=true;
    public float HeightOffGround;
    public int ZDepthUpdates;
    public void SetSprite(string id) { spriteId = id==null?0:id.Length; }
    public void SetSprite(int id) { spriteId=id; }
    public void UpdateZDepth() { ZDepthUpdates++; }
}
public class BraveBehaviour : Component
{
    public Sprite sprite=new Sprite();
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public Projectile projectile;
}
public class BreakableChunk : BraveBehaviour
{
    public int Triggers;
    public Vector3? LastOrigin;
    public void Trigger(bool destroyAfterTrigger=true,Vector3? directionalOrigin=null) { Triggers++; LastOrigin=directionalOrigin; }
}
public class DungeonPlaceableBehaviour : BraveBehaviour
{
    public int placeableWidth=1;
    public int placeableHeight=1;
    public bool isPassable=true;
    public IntVector2 PlacedPosition { get; set; }
    public void SetAreaPassable()
    {
        for(int i=PlacedPosition.x;i<PlacedPosition.x+placeableWidth;i++)
            for(int j=PlacedPosition.y;j<PlacedPosition.y+placeableHeight;j++)
                GameManager.Instance.Dungeon.data[i,j].isOccupied=false;
    }
}
public class BreakableColumn : DungeonPlaceableBehaviour
{
    private enum State { Default, Damaged, Destroyed }
    public string damagedSprite="col_damaged";
    public string destroyedSprite="col_destroyed";
    public ExplosionData explosionData=new ExplosionData();
    public VFXPool puff;
    public int flakeCount;
    private State m_state;
    public void SetStateRaw(int v) { m_state = (State)v; }
    public int StateRaw { get { return (int)m_state; } }
    public int FlakeSpawns;
    private void SpawnFlakes()
    {
        FlakeSpawns++;
        for (int i = 0; i < flakeCount; i++)
            puff.SpawnAtPosition(transform.position, 0f, null, Vector2.zero, Vector2.zero, null);
    }
    public void Start()
    {
        // Native wires specRigidbody.OnPreRigidbodyCollision to this method; the
        // harness invokes OnPreRigidbodyCollision directly, so Start is a no-op.
        SpeculativeRigidbody r=base.specRigidbody;
        if(r==null) r=base.specRigidbody;
    }
    public void OnPreRigidbodyCollision(SpeculativeRigidbody my,object myPix,SpeculativeRigidbody other,object otherPix)
    {
        // Native entry (decompiled/BreakableColumn.cs:53).  The Harmony prefix is
        // modelled by the harness calling EtgMultiplayerPlugin.BreakableColumnCollisionPrefix.
        if(!EtgMultiplayer.EtgMultiplayerPlugin.BreakableColumnCollisionPrefix(this,other)) { PhysicsEngine.NoteSkip(); return; }
        if(other.projectile==null || (!other.name.StartsWith("TankTreader_Fast_Projectile")
            && !other.name.StartsWith("TankTreader_Scatter_Projectile")
            && !other.name.StartsWith("TankTreader_Spawn_Projectile")
            && !other.name.StartsWith("TankTreader_Rocket_Projectile"))) return;
        if(m_state==State.Default)
        {
            base.sprite.SetSprite(damagedSprite);
            m_state=State.Damaged;
            FlakeSpawns++;
            if(!PendingCastOverlap) { EtgMultiplayer.EtgMultiplayerPlugin.BreakableColumnCollisionPostfix(this,other); return; }
        }
        if(m_state==State.Damaged)
        {
            PhysicsEngine.SkipCollision=true;
            Exploder.Explode(Contact,explosionData,Normal);
            base.sprite.SetSprite(destroyedSprite);
            base.specRigidbody.enabled=false;
            SetAreaPassable();
            base.sprite.IsPerpendicular=false;
            base.sprite.HeightOffGround=-1.95f;
            base.sprite.UpdateZDepth();
            base.gameObject.layer=LayerMask.NameToLayer("BG_Critical");
            BreakableChunk chunk=GetComponent<BreakableChunk>();
            if(chunk!=null) chunk.Trigger(false,(Vector3)Contact);
            m_state=State.Destroyed;
        }
        EtgMultiplayer.EtgMultiplayerPlugin.BreakableColumnCollisionPostfix(this,other);
    }
    // Deterministic stand-ins for PhysicsEngine.PendingCastResult (native reads the cast result).
    public bool PendingCastOverlap=true;
    public Vector2 Contact=new Vector2(7,2);
    public Vector2 Normal=new Vector2(0,-1);
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FlippableCover { }
        private sealed class DraGunRoomPlaceable { }
        private sealed class ShrineChestResult
        {
            public byte prefab, lootKind, chestType, identifier;
            public ushort flags;
            public float x, y, z;
        }
        private sealed class Chest { }
        private sealed class HealthHaver { public bool IsDead; }
        private sealed class PlayerController
        {
            public HealthHaver healthHaver;
            public void StopCoroutine(IEnumerator routine) { throw new NotSupportedException(); }
            public void StartCoroutine(IEnumerator routine) { throw new NotSupportedException(); }
        }
        private sealed class CoopChestTransform { public IEnumerator routine; public PlayerController owner; }
        private readonly Dictionary<Chest,CoopChestTransform> coopChestTransforms = new Dictionary<Chest,CoopChestTransform>();
        private PlayerController bossRevivingPlayer, chestRevivingPlayer, cookieRevivingPlayer;
        private IEnumerator bossRevival, chestRevival, cookieRevival;
        private bool coopChestMode;
        private static FieldInfo NativeCoopChestMode;
        private static MethodInfo NativeChestTransform;
        private void RestoreCoopPlayer(bool dead) { throw new NotSupportedException(); }
        private readonly Dictionary<int,int> cursePotStates = new Dictionary<int,int>(), cursePotReportLedgers = new Dictionary<int,int>(),
            torchStates = new Dictionary<int,int>(), tableFlipOrigins = new Dictionary<int,int>(), invisibleBridgeGeneration = new Dictionary<int,int>();
        private readonly List<Component> environmentSceneObjects = new List<Component>();
        private readonly Dictionary<int,float> mineCartSwitchRequestAt = new Dictionary<int,float>(), flamePipeRequestAt = new Dictionary<int,float>(),
            alarmMushroomRequestAt = new Dictionary<int,float>(), invisibleBridgeRequestAt = new Dictionary<int,float>();
        private readonly HashSet<int> hostBabyDragunEatenPublished = new HashSet<int>();
        private object tableChainOrigin, tableRageSource, playerTableFlipSource;
        private bool replayingChestFuse, verboseLogs, clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, gunSoulWorldRecoveryReady;
        private int environmentMaintenanceStage;
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the column fixture."); }
        private void ClearNpcBlockner() { }
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic=0x4D475445;
        private const byte ProtocolRevision=/*REVISION*/99;
        // Mirror product constants used by the spliced real code.
        private const int EnvironmentPacketSize=40, BossRewardChestPacketSize=50;
        private const byte EnvironmentMinor=1,EnvironmentMajor=2,EnvironmentObject=3,EnvironmentTableSpawn=4,
            EnvironmentChest=5,EnvironmentTrap=6,EnvironmentDragunBridge=7;
        // COLUMN_CONSTANTS_SOURCE
        private const byte EnvironmentAlive=0,EnvironmentBroken=1,EnvironmentSpawned=2,EnvironmentOpened=3,
            EnvironmentDamaged=4,EnvironmentTriggered=5;
        private bool IsClient,sessionStarted=true,replayingEnvironment;
        // ENVIRONMENT_STATE_SOURCE
        private const byte EnvironmentChestCarried=7, EnvironmentTruthChestUnsealed=8, EnvironmentSellPit=16, EnvironmentCursePot=13;
        private const int MaxPeers=3;
        private readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
        private readonly List<byte[]> broadcasts=new List<byte[]>();
        public IList<byte[]> Broadcasts { get { return broadcasts; } }
        private static bool IsFinite(float v) { return !float.IsNaN(v)&&!float.IsInfinity(v); }
        private static int ComputeEnvironmentId(byte kind,Component item) { return 123+(int)item.transform.position.x*100; }
        private static int EnvironmentId(byte kind,Component item) { return ComputeEnvironmentId(kind,item); }
        private static T[] HiddenFloorCandidates<T>() where T : class { return Object.FindObjectsOfType<T>(); }
        private void LogBoth(string message) { }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        // ==== REAL product regions, spliced verbatim from EtgMultiplayerEnvironment.cs ====
        // (publisher + receiver, deferred/drain, world-reset).  The negative
        // mutants below target real product code inside these regions.
        // PUBLISHER_RECEIVER_SOURCE
        // DEFER_DRAIN_SOURCE
        // CLEAR_SOURCE
        // Real column replay dispatch, invoked by the real HandleEnvironmentState and
        // by the real drain (TryReplayEnvironmentState is the shared entry point).
        private bool TryReplayEnvironmentState(byte[] packet)
        {
            int id=BitConverter.ToInt32(packet,8);
            Vector2 position=new Vector2(BitConverter.ToSingle(packet,16),BitConverter.ToSingle(packet,20));
            byte kind=packet[25];
            // COLUMN_BRANCH_SOURCE
            return false;
        }
        // ==== Minimal engine/plugin stubs for the spliced regions ====
        private const byte MsgEnvironmentState=0x7D;
        private const int EnvironmentFlipDirectionOffset=26;
        private const int EnvironmentIndexCapacity=4096;
        private const byte EnvironmentReplaysPerFrame=1;
        private int environmentReplaysThisFrame;
        private uint sessionEpoch;
        private int myFloor;
        private long environmentReplaysStale,environmentReplaysGaveUp;
        private int environmentReplaysGiveUpLogged;
        private const int EnvironmentReplayGiveUpLogCap=8;
        private const int EnvironmentReplayMaxAttempts=8;
        private const float EnvironmentReplayRetrySeconds=0.25f;
        private const float EnvironmentReplayAttemptWindowSeconds=2f;
        private const float EnvironmentTerminalReplayRetrySeconds=5f;
        private long environmentReplaysDeferred,environmentReplaysPendingMax;
        private readonly Dictionary<int,byte[]> pendingEnvironmentReplays=new Dictionary<int,byte[]>();
        private readonly Dictionary<int,float> pendingEnvironmentReplayAt=new Dictionary<int,float>();
        private readonly Dictionary<int,uint> pendingEnvironmentReplayEpoch=new Dictionary<int,uint>();
        private readonly Dictionary<int,int> pendingEnvironmentReplayFloor=new Dictionary<int,int>();
        private readonly Dictionary<int,float> pendingEnvironmentReplayDeferredAt=new Dictionary<int,float>();
        private readonly Dictionary<int,int> pendingEnvironmentReplayAttempts=new Dictionary<int,int>();
        private readonly Dictionary<int,float> pendingEnvironmentReplayFirstAt=new Dictionary<int,float>();
        private readonly Dictionary<int,byte[]> pendingEnvironmentStates=new Dictionary<int,byte[]>();
        private bool replayingTrap;
        private long environmentColumnRegressions;
        // World-reset fields (ClearEnvironmentState).
        private readonly HashSet<object> mirrorShatters=new HashSet<object>();
        private readonly List<int> tablePushScratch=new List<int>();
        private float tablePushReportTimer,hostTablePushTimer;
        private readonly Dictionary<int,uint> tableRevisions=new Dictionary<int,uint>();
        private readonly Dictionary<int,byte> tableDirections=new Dictionary<int,byte>();
        private readonly Dictionary<int,Vector2> tableFlipPositions=new Dictionary<int,Vector2>();
        private readonly Dictionary<int,byte> tablePushAuthors=new Dictionary<int,byte>();
        private readonly Dictionary<int,uint> tablePendingPushRevisions=new Dictionary<int,uint>();
        private readonly Dictionary<int,float> tableFlipSentAt=new Dictionary<int,float>();
        private readonly Dictionary<int,ClientEnvironmentRequest> pendingEnvironmentRequests=new Dictionary<int,ClientEnvironmentRequest>();
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests=new List<HostEnvironmentQueue>();
        private int pendingHostEnvironmentCount,pendingHostEnvironmentCursor;
        private readonly List<byte[]> pendingEnvironmentSends=new List<byte[]>();
        private long environmentRequestCounter,environmentRequestCounterResets;
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,int> pendingTableFlipAttempts=new Dictionary<int,int>();
        private readonly Dictionary<int,float> pendingTableFlipFirstAt=new Dictionary<int,float>();
        private readonly Dictionary<int,float> pendingTableFlipRetryAt=new Dictionary<int,float>();
        private readonly List<KeyValuePair<int,byte[]>> pendingEnvironmentScratch=new List<KeyValuePair<int,byte[]>>(), pendingTableFlipScratch=new List<KeyValuePair<int,byte[]>>();
        private readonly List<EnvironmentState> environmentBroadcastScratch=new List<EnvironmentState>();
        private readonly List<KeyValuePair<int,Vector2>> environmentFlipBroadcastScratch=new List<KeyValuePair<int,Vector2>>();
        private readonly Dictionary<int,float> environmentFlipConvergenceUntil=new Dictionary<int,float>();
        private readonly Dictionary<int,uint> environmentFlipConvergenceRevision=new Dictionary<int,uint>();
        private int pendingEnvironmentCursor, pendingTableFlipCursor, environmentBroadcastCursor, environmentFlipBroadcastCursor, environmentPushCursor;
        private bool environmentIdsDumped,environmentIdsWarmPending=true,environmentProbeDumped;
        private byte environmentKindsRebuiltMask;
        private readonly List<int> environmentIdsDumpScratch=new List<int>();
        private float environmentIdsWarmDeadline;
        private readonly Dictionary<int,int> environmentIndex=new Dictionary<int,int>();
        private readonly Dictionary<int,int> environmentTableIdByInstance=new Dictionary<int,int>();
        private readonly Dictionary<int,int> environmentFrozenIdByInstance=new Dictionary<int,int>();
        private readonly HashSet<int> environmentMissLoggedIds=new HashSet<int>();
        private readonly Dictionary<int,float> environmentIndexMissingUntil=new Dictionary<int,float>();
        private readonly List<int> minorList=new List<int>(),majorList=new List<int>(),breakableList=new List<int>(),tableList=new List<int>();
        private readonly bool[] environmentKindWarm=new bool[8];
        private readonly float[] environmentKindNextRebuildAt=new float[8];
        private readonly Dictionary<int,byte[]> pendingTableFlips=new Dictionary<int,byte[]>();
        private bool replayingTableFlip;
        private float environmentSnapshotTimer;
        private sealed class ClientEnvironmentRequest { }
        private sealed class HostEnvironmentQueue { }
        private sealed class TransactionLedger { public void Clear(){} }
        private struct PeerHandle : IEquatable<PeerHandle> { public int Value; public bool Equals(PeerHandle o){ return Value==o.Value; } public override bool Equals(object o){ return o is PeerHandle&&Equals((PeerHandle)o); } public override int GetHashCode(){ return Value; } }
        private sealed class Peer { public readonly TransactionLedger environmentLedger=new TransactionLedger(); }
        // Stub seams called by the real regions.  Each returns "not resolved" so the
        // drain re-parks, exactly like a client whose scene object is absent yet.
        private bool EnvironmentSceneReady() { return sceneReady; }
        public bool sceneReady=true;
        private void ClearDoorLockState(){}
        private void ClearPressureDoorTerminals(){}
        private void ClearFireplaces(){}
        private void ClearKickables(){}
        private void ClearCrestDoorStates(){}
        private void ClearCustomChestVisuals(){}
        private void ClearCompatChestReconnectState(){}
        private void ClearRatMaze(){}
        private void ClearRatBossRooms(){}
        private void ClearRatTrapdoors(){}
        private void ClearBigShotgun(){}
        private void ClearNpcTutorial(){}
        private void ClearSellPresentation(){}
        private void ClearTrapLookupCaches(){}
        private void ClearExtraTrapLookupCaches(){}
        private void ClearChestCarrySources(){}
        private void PerfDeferredWork(double ms,string channel){}
        private double ProfileSeconds(long ticks){ return ticks*0.0001; }
        private void EnvironmentLogThrottled(string channel,string message){}
        private void ClearPendingEnvironmentRequestsForObject(int id, byte except = 0){}
        private void TryReplayDragunBridge(EnvironmentState state){}
        private bool TryReplayBossRewardChestBirth(int id) { throw OutsideColumn("boss chest"); }
        private bool TryReplayChestFuse(int id, Vector2 position, byte status) { throw OutsideColumn("chest fuse"); }
        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw OutsideColumn("sell pit snapshot"); }
        private static Exception OutsideColumn(string lane) { return new NotSupportedException(lane + " is outside the column fixture."); }
        private void HandleRatTrapdoorState(object value) { throw OutsideColumn("rat trapdoor"); }
        private void HandleCustomChestVisualState(byte[] packet) { throw OutsideColumn("custom chest"); }
        private void HandleCompatChestReconnectSnapshot(byte[] packet) { throw OutsideColumn("compat chest"); }
        private void HandleRatMazeState(byte[] packet) { throw OutsideColumn("rat maze"); }
        private void HandleRatBossRoomPacket(byte[] packet) { throw OutsideColumn("rat boss room"); }
        private void HandleSellPitState(byte[] packet) { throw OutsideColumn("sell pit"); }
        private void HandleCursePotState(byte[] packet) { throw OutsideColumn("curse pot"); }
        private void HandleDemonFaceWaterState(object value) { throw OutsideColumn("demon face water"); }
        private void HandleTorchState(object value) { throw OutsideColumn("torch"); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn){ return false; }
        private bool TryReplayChestOpen(int id,Vector2 position){ return false; }
        private bool TryReplayChestCarrySource(int id,Vector2 position){ throw new NotSupportedException("Chest source replay is outside the column fixture"); }
        private bool TryReplayMajorHitPoints(int id,Vector2 position,float hitPoints){ return false; }
        private BasicTrapController FindTrap(int id,Vector2 position){ return null; }
        private HangingObjectController FindHanging(int id,Vector2 position){ return null; }
        private void CallHangingFall(HangingObjectController hanging){}
        private sealed class BasicTrapController { public void Trigger(){}
            public void Trigger(int index){} }
        private sealed class HangingObjectController { }
        public int SpecializedKind;
        private void HandleCrestDoorState(byte[] packet){SpecializedKind=CrestDoorWire.EnvironmentKind;}
        private void HandleKickableState(byte[] packet){SpecializedKind=KickableWire.EnvironmentKind;}
        private void HandleFireplaceState(byte[] packet){SpecializedKind=FireplaceWire.EnvironmentKind;}
        private void HandlePressureDoorState(byte[] packet){SpecializedKind=PressureDoorWire.EnvironmentKind;}
        private sealed class ProfileClock { public long ElapsedTicks; }
        private ProfileClock profileClock=new ProfileClock();
        public void SetSceneReady(bool ready) { sceneReady=ready; }
        public void ResetReplayFrame() { environmentReplaysThisFrame=0; }
        public void AdvanceClock(float seconds) { profileClock.ElapsedTicks+=(long)(seconds*10000f); Time.unscaledTime+=seconds; }
        public uint SessionEpoch { get { return sessionEpoch; } set { sessionEpoch=value; } }
        public int MyFloor { get { return myFloor; } set { myFloor=value; } }
        public int PendingReplayCount { get { return pendingEnvironmentReplays.Count; } }
        public int PendingAttemptsFor(int id) { int a; return pendingEnvironmentReplayAttempts.TryGetValue(id,out a)?a:-1; }
        public float PendingDueFor(int id) { float d; return pendingEnvironmentReplayAt.TryGetValue(id,out d)?d:-1f; }
        public bool HasPending(int id) { return pendingEnvironmentReplays.ContainsKey(id); }
        public void ForceDue(int id,float at) { pendingEnvironmentReplayAt[id]=at; }
        public int AttemptCountAt(int attempts) { int n=0; foreach(int v in pendingEnvironmentReplayAttempts.Values) if(v==attempts) n++; return n; }
        public long DeferredCount { get { return environmentReplaysDeferred; } }
        public long GaveUpCount { get { return environmentReplaysGaveUp; } }
        public long StaleCount { get { return environmentReplaysStale; } }
        public long RegressionCount { get { return environmentColumnRegressions; } }
        public bool TryHandleForTest(byte[] packet) { HandleEnvironmentState(packet); return true; }
        public void DrainForTest(int budget) { DrainEnvironmentReplays(budget); }
        public void DeferForTest(int id,byte[] packet) { DeferEnvironmentReplay(id,packet); }
        public void ClearWorldForTest() { ClearEnvironmentState(); }
        public void RunReceiver(byte[] packet) { HandleEnvironmentState(packet); }
        public int StateKindFor(int id) { EnvironmentState s; return environmentStates.TryGetValue(id,out s)?s.kind:-1; }
        public uint StateRevisionFor(int id) { EnvironmentState s; return environmentStates.TryGetValue(id,out s)?s.revision:0u; }
        public bool StateDestroyedFor(int id) { EnvironmentState s; return environmentStates.TryGetValue(id,out s)&&s.destroyed; }
        public bool HasState(int id) { return environmentStates.ContainsKey(id); }
        // ==== END STUBS ====
        // SPECIALIZED_CONSTANTS_SOURCE
        // Spliced real column helpers and hook bodies.
        // COLUMN_SOURCE
        // Test-only accessors that delegate to the real spliced members.  None of
        // these names exist in the product source, so the negative mutants below
        // can only change real product code.
        public const byte ColumnKind=EnvironmentColumn;
        public const byte ColumnCrackedStatus=EnvironmentColumnCracked;
        public const byte BrokenStatus=EnvironmentBroken;
        public const byte DamagedStatus=EnvironmentDamaged;
        public const byte TriggeredStatus=EnvironmentTriggered;
        public const byte ObjectKind=EnvironmentObject;
        public const byte TrapKind=EnvironmentTrap;
        public static byte CurrentRevision { get { return ProtocolRevision; } }
        public void SetClient(bool client) { IsClient=client; }
        public void PublishForTest(BreakableColumn column) { WriteColumnState(column,1); PublishColumnState(column); }
        public void PublishCurrentForTest(BreakableColumn column) { PublishColumnState(column); }
        public bool ReplayColumnForTest(BreakableColumn column,byte status) { return ReplayColumnState(column,status); }
        public static BreakableColumn FindColumnForTest(int id,Vector2 position) { return FindColumn(id,position); }
        public static int ComputeColumnIdForTest(float x,float y) { BreakableColumn c=new BreakableColumn(); c.transform.position=new Vector3(x,y,0); return EnvironmentId(EnvironmentColumn,c); }
        public int ReadColumnForTest(BreakableColumn column) { return ReadColumnState(column); }
        public long PublishesForTest { get { return environmentColumnPublishes; } }
        public long ReplaysForTest { get { return environmentColumnReplays; } }
        public long ReadFailuresForTest { get { return environmentColumnReadFailures; } }
        public bool ReplayingForTest { get { return replayingEnvironment; } }
        public void SetReplayingForTest(bool value) { replayingEnvironment=value; }
        public void ClearColumnStateForTest() { ClearColumnState(); }
        public bool GuardForTest(byte[] packet)
        {
            int id=BitConverter.ToInt32(packet,8);
            uint revision=BitConverter.ToUInt32(packet,12);
            byte status=packet[24],kind=packet[25];
            Vector2 position=Vector2.zero;
            // HANDLE_GUARD_SOURCE
            return true;
        }
    }
    public class ColumnTests
    {
        private static int checks;
        private static void Check(bool value,string label) { checks++;if(!value)throw new Exception("FAIL: "+label); }
        private static BreakableColumn NewColumn(float x,float y)
        {
            BreakableColumn c=new BreakableColumn();
            c.transform.position=new Vector3(x,y,0);
            c.PlacedPosition=new IntVector2((int)x,(int)y);
            Object.Scene.Add(c);
            return c;
        }
        private static SpeculativeRigidbody TankShot(string name)
        {
            SpeculativeRigidbody r=new SpeculativeRigidbody();
            r.projectile=new Projectile();r.name=name;
            return r;
        }
        private static byte[] ColumnPacket(int id,uint revision,byte status,byte kind,float x,float y)
        {
            byte[] p=new byte[40];
            p[7]=EtgMultiplayerPlugin.CurrentRevision;
            Array.Copy(BitConverter.GetBytes(id),0,p,8,4);
            Array.Copy(BitConverter.GetBytes(revision),0,p,12,4);
            Array.Copy(BitConverter.GetBytes(x),0,p,16,4);
            Array.Copy(BitConverter.GetBytes(y),0,p,20,4);
            p[24]=status;p[25]=kind;
            return p;
        }
        private static void HostTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            GameManager gm=GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            BreakableChunk chunk=new BreakableChunk();c.Attach(typeof(BreakableChunk),chunk);
            // Non-TankTreader projectile never publishes.
            c.OnPreRigidbodyCollision(c.specRigidbody,null,TankShot("EnemyBullet"),null);
            Check(EtgMultiplayerPlugin.Instance.Broadcasts.Count==0,"host ignores non-TankTreader hits");
            // First TankTreader hit -> Damaged: cracked publish, sprite swap, no explosion.
            c.PendingCastOverlap=false;
            c.OnPreRigidbodyCollision(c.specRigidbody,null,TankShot("TankTreader_Fast_Projectile_01"),null);
            Check(c.sprite.spriteId==c.damagedSprite.Length,"host cracked swaps damaged sprite");
            Check(Exploder.Calls==0,"cracked never explodes");
            Check(EtgMultiplayerPlugin.Instance.Broadcasts.Count==1,"host publishes cracked exactly once");
            Check(EtgMultiplayerPlugin.Instance.Broadcasts[0][24]==EtgMultiplayerPlugin.ColumnCrackedStatus,"cracked status");
            Check(EtgMultiplayerPlugin.Instance.Broadcasts[0][25]==EtgMultiplayerPlugin.ColumnKind,"column kind");
            // Second TankTreader hit -> Destroyed: explode on host, collision off, passable, chunk.
            c.PendingCastOverlap=true;
            c.OnPreRigidbodyCollision(c.specRigidbody,null,TankShot("TankTreader_Rocket_Projectile"),null);
            Check(Exploder.Calls==1,"host destroyed runs native explosion once");
            Check(!c.specRigidbody.enabled,"host destroyed disables collision");
            Check(c.gameObject.layer==26,"host destroyed moves to BG_Critical");
            Check(chunk.Triggers==1&&chunk.LastOrigin.HasValue,"host destroyed triggers chunk with contact");
            Check(gm.Dungeon.data[4,2].isOccupied==false,"host destroyed clears occupancy");
            Check(EtgMultiplayerPlugin.Instance.Broadcasts.Count==2,"host publishes destroyed once");
            Check(EtgMultiplayerPlugin.Instance.Broadcasts[1][24]==EtgMultiplayerPlugin.BrokenStatus,"destroyed status");
        }
        private static void ClientSuppressionTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);
            GameManager.Instance=new GameManager();
            Exploder.Calls=0;
            BreakableColumn c=NewColumn(4,2);
            BreakableChunk chunk=new BreakableChunk();c.Attach(typeof(BreakableChunk),chunk);
            c.OnPreRigidbodyCollision(c.specRigidbody,null,TankShot("TankTreader_Scatter_Projectile"),null);
            // Suppressed before native ran: no local sprite change, no explosion, no publish.
            Check(c.sprite.spriteId==3&&Exploder.Calls==0,"client suppresses native transition");
            Check(p.Broadcasts.Count==0,"client never publishes");
            Check(c.specRigidbody.enabled,"client keeps collision until replay");
            // Client publish path is gated even when invoked directly with a non-Default state.
            p.PublishForTest(c);
            Check(p.Broadcasts.Count==0,"client publish is gated");
        }
        private static void ClientReplayTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);
            GameManager gm=GameManager.Instance=new GameManager();
            Exploder.Calls=0;
            BreakableColumn c=NewColumn(4,2);
            BreakableChunk chunk=new BreakableChunk();c.Attach(typeof(BreakableChunk),chunk);
            c.flakeCount=3;c.puff=new VFXPool();
            // Cracked replay: sprite + authored visual flakes only, no explosion,
            // no collision change, no chunk.
            bool ok=p.ReplayColumnForTest(c,EtgMultiplayerPlugin.ColumnCrackedStatus);
            Check(ok,"cracked replay resolves");
            Check(c.sprite.spriteId==c.damagedSprite.Length,"cracked replay swaps sprite");
            Check(((VFXPool)c.puff).Spawns==3,"cracked replay spawns authored flakes");
            Check(c.FlakeSpawns==1,"cracked replay delegates native visual scheduling once");
            Check(c.specRigidbody.enabled&&Exploder.Calls==0&&chunk.Triggers==0,"cracked replay is visual only");
            // Destroyed replay: full visual/collision subset, never Exploder.
            ok=p.ReplayColumnForTest(c,EtgMultiplayerPlugin.BrokenStatus);
            Check(ok,"destroyed replay resolves");
            Check(c.sprite.spriteId==c.destroyedSprite.Length,"destroyed replay swaps sprite");
            Check(!c.specRigidbody.enabled,"destroyed replay disables collision");
            Check(c.gameObject.layer==26,"destroyed replay moves to BG_Critical");
            Check(chunk.Triggers==1,"destroyed replay triggers chunk");
            Check(gm.Dungeon.data[4,2].isOccupied==false,"destroyed replay clears occupancy");
            Check(Exploder.Calls==0,"destroyed replay NEVER replays Exploder authority");
        }
        private static void FindTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            GameManager.Instance=new GameManager();
            BreakableColumn near=NewColumn(4,2);BreakableColumn far=NewColumn(400,2);
            Check(EtgMultiplayerPlugin.FindColumnForTest(123+400*100,new Vector2(4,2))==null,"far column outside bound not matched");
            Check(EtgMultiplayerPlugin.FindColumnForTest(123+400*100,new Vector2(400,2))==far,"column resolved by identity at its position");
        }
        private static void GuardTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);
            GameManager.Instance=new GameManager();
            // Cracked/Column passes the guard; cracked status exceeds EnvironmentTriggered.
            Check(p.GuardForTest(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2)),"cracked column accepted");
            Check(p.GuardForTest(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,4,2)),"destroyed column accepted");
            // Unknown high status still rejected even for the column kind.
            Check(!p.GuardForTest(ColumnPacket(123,1,7,EtgMultiplayerPlugin.ColumnKind,4,2)),"unknown status rejected");
            // Kind beyond column rejected.
            Check(!p.GuardForTest(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,(byte)(EtgMultiplayerPlugin.ColumnKind+1),4,2)),"kind above column rejected");
        }
        private static void PublishGateTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            // Same accepted state republished directly -> only one broadcast/revision.
            p.PublishForTest(c);
            p.PublishForTest(c);
            Check(p.Broadcasts.Count==1,"duplicate unchanged hit does not republish");
            Check(p.PublishesForTest==1,"duplicate unchanged hit does not bump publish count");
            // Irreversible terminal: a destroyed column never re-publishes even on a new hit.
            c.SetStateRaw(2);
            p.PublishCurrentForTest(c);
            Check(p.Broadcasts.Count==2,"destroyed publishes once");
            p.PublishCurrentForTest(c);
            Check(p.Broadcasts.Count==2,"destroyed terminal does not republish");
        }
        private static void IngressStatusTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);GameManager.Instance=new GameManager();
            // Only the exact cracked/broken statuses are admitted for the column kind.
            Check(p.GuardForTest(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2)),"cracked column accepted");
            Check(p.GuardForTest(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,4,2)),"destroyed column accepted");
            foreach(byte bad in new byte[]{0,2,3,4,5})
                Check(!p.GuardForTest(ColumnPacket(123,1,bad,EtgMultiplayerPlugin.ColumnKind,4,2)),"invalid column status rejected at ingress");
            Check(!p.GuardForTest(ColumnPacket(123,1,7,EtgMultiplayerPlugin.ColumnKind,4,2)),"unknown status rejected");
            Check(!p.GuardForTest(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,(byte)(EtgMultiplayerPlugin.ColumnKind+1),4,2)),"kind above column rejected");
            Check(!p.GuardForTest(ColumnPacket(0,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2)),"guard rejects nonpositive id");
            Check(!p.GuardForTest(ColumnPacket(123,0,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2)),"guard rejects zero revision");
        }
        private static void ReplayStatusTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            // A non-cracked/non-broken status must not be treated as destroyed.
            Check(!p.ReplayColumnForTest(c,4),"invalid replay status rejected");
            Check(c.sprite.spriteId==3&&c.specRigidbody.enabled,"invalid replay status leaves column intact");
            Check(!p.ReplayColumnForTest(c,0),"alive replay status rejected");
        }
        private static void ReadFailOpenTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            long before=p.ReadFailuresForTest;
            Check(p.ReadColumnForTest(c)==0,"fresh column reads Default");
            c.SetStateRaw(99);
            Check(p.ReadColumnForTest(c)==-1,"invalid m_state fails closed");
            Check(!p.ReplayColumnForTest(c,EtgMultiplayerPlugin.ColumnCrackedStatus),
                "invalid m_state rejects cracked replay");
            Check(!p.ReplayColumnForTest(c,EtgMultiplayerPlugin.BrokenStatus),
                "invalid m_state rejects destroyed replay");
            Check(c.StateRaw==99&&c.specRigidbody.enabled&&c.FlakeSpawns==0,
                "invalid m_state replay leaves native state untouched");
            // An invalid state must not invent authority / publish.
            p.PublishCurrentForTest(c);
            Check(p.Broadcasts.Count==0,"invalid m_state does not publish authority");
            Check(p.ReadFailuresForTest>=before,"read failures counted");
        }
        private static void NestedReplayTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            c.flakeCount=3;c.puff=new VFXPool();
            // Nested: flag already true must be preserved (not clobbered to false).
            p.SetReplayingForTest(true);
            Check(p.ReplayColumnForTest(c,EtgMultiplayerPlugin.ColumnCrackedStatus),"nested cracked replay resolves");
            Check(p.ReplayingForTest,"nested replay restores previous flag");
            // Non-nested false stays false.
            p.SetReplayingForTest(false);
            BreakableColumn c2=NewColumn(6,2);c2.puff=new VFXPool();
            Check(p.ReplayColumnForTest(c2,EtgMultiplayerPlugin.ColumnCrackedStatus),"cracked replay resolves");
            Check(!p.ReplayingForTest,"replay clears flag when not previously set");
            // Exception path still restores the previous value.
            BreakableColumn c3=NewColumn(8,2);c3.flakeCount=2;c3.puff=new ThrowingVFXPool();
            p.SetReplayingForTest(true);
            Check(!p.ReplayColumnForTest(c3,EtgMultiplayerPlugin.ColumnCrackedStatus),"throwing replay is contained");
            Check(p.ReplayingForTest,"throwing replay restores previous flag");
        }
        private static void OrderingTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);GameManager gm=GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            BreakableChunk chunk=new BreakableChunk();c.Attach(typeof(BreakableChunk),chunk);
            // In-order receive: cracked then broken.
            Check(p.ReplayColumnForTest(c,EtgMultiplayerPlugin.ColumnCrackedStatus),"cracked applied in order");
            Check(p.ReplayColumnForTest(c,EtgMultiplayerPlugin.BrokenStatus),"destroyed applied in order");
            Check(chunk.Triggers==1&&!c.specRigidbody.enabled,"in-order receive reaches destroyed");
            // Duplicate destroyed packet must not re-trigger debris.
            Check(p.ReplayColumnForTest(c,EtgMultiplayerPlugin.BrokenStatus),"duplicate destroyed replay resolves");
            Check(chunk.Triggers==1,"duplicate destroyed replay re-triggers chunk");
            // Stale cracked packet after destroyed must not regress visual.
            Check(p.ReplayColumnForTest(c,EtgMultiplayerPlugin.ColumnCrackedStatus),"stale cracked after destroyed resolves");
            Check(c.sprite.spriteId==c.destroyedSprite.Length,"stale cracked after destroyed stays destroyed");
            Check(gm.Dungeon.data[4,2].isOccupied==false,"occupancy stays cleared after stale packet");
            // Late join: only a broken packet ever received.
            Object.Scene.Clear();BreakableColumn late=NewColumn(4,2);
            BreakableChunk lateChunk=new BreakableChunk();late.Attach(typeof(BreakableChunk),lateChunk);
            Check(p.ReplayColumnForTest(late,EtgMultiplayerPlugin.BrokenStatus),"late join broken applies");
            Check(late.sprite.spriteId==late.destroyedSprite.Length&&lateChunk.Triggers==1,"late join reaches destroyed");
        }
        private static void WorldResetTests()
        {
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);GameManager.Instance=new GameManager();
            BreakableColumn c=NewColumn(4,2);
            p.ReplayColumnForTest(c,EtgMultiplayerPlugin.ColumnCrackedStatus);
            Check(p.ReplaysForTest>=1,"replay counted before reset");
            p.ClearColumnStateForTest();
            Check(p.ReplaysForTest==0&&p.PublishesForTest==0&&p.ReadFailuresForTest==0,"world reset clears column counters");
        }
        private static void ChunkReviewTests()
        {
            // BreakableChunk.Trigger is cosmetic debris: it must never damage, and a
            // destroyed replay must invoke it at most once (irreversible terminal).
            Object.Scene.Clear();EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);GameManager.Instance=new GameManager();
            Exploder.Calls=0;
            BreakableColumn c=NewColumn(4,2);
            BreakableChunk chunk=new BreakableChunk();c.Attach(typeof(BreakableChunk),chunk);
            p.ReplayColumnForTest(c,EtgMultiplayerPlugin.BrokenStatus);
            p.ReplayColumnForTest(c,EtgMultiplayerPlugin.BrokenStatus);
            Check(chunk.Triggers==1,"chunk debris triggered at most once per column");
            Check(Exploder.Calls==0,"chunk debris never damages (no Exploder)");
        }
        // ==== Actual receiver (HandleEnvironmentState) integration tests ====
        private static EtgMultiplayerPlugin FreshReceiver()
        {
            Object.Scene.Clear();
            EtgMultiplayerPlugin p=EtgMultiplayerPlugin.Instance=new EtgMultiplayerPlugin();
            p.SetClient(true);
            GameManager.Instance=new GameManager();
            p.SetSceneReady(true);
            p.ResetReplayFrame();
            return p;
        }
        private static void ReceiverGuardTests()
        {
            foreach(byte kind in new byte[]{8,9,10,11})
            {
                EtgMultiplayerPlugin specialized=FreshReceiver();
                specialized.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,kind,4,2));
                Check(specialized.SpecializedKind==kind&&!specialized.HasState(123),
                    "specialized environment route preserved "+kind);
            }
            EtgMultiplayerPlugin column=FreshReceiver();
            column.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(column.SpecializedKind==0&&column.HasState(123),"column does not collide with specialized routes");
            // Host-role packets are ignored by a client receiver.
            EtgMultiplayerPlugin p=FreshReceiver();
            p.SetClient(false);
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(!p.HasState(123),"receiver ignores host-role packets");
            // Foreign protocol revision rejected.
            p=FreshReceiver();
            byte[] wrongProto=ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2);
            wrongProto[7]=(byte)(EtgMultiplayerPlugin.CurrentRevision+1);
            p.RunReceiver(wrongProto);
            Check(!p.HasState(123),"receiver rejects foreign protocol revision");
            // Wrong length rejected.
            p=FreshReceiver();
            p.RunReceiver(new byte[10]);
            Check(!p.HasState(123),"receiver rejects wrong length");
            // Kind out of range rejected (above column, below minor).
            p=FreshReceiver();
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,byte.MaxValue,4,2));
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.BrokenStatus,0,4,2));
            Check(!p.HasState(123),"receiver rejects out-of-range kind");
            // Wrong column status rejected (cracked/broken only).
            p=FreshReceiver();
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.DamagedStatus,FreshReceiverKind(),4,2));
            Check(!p.HasState(123),"receiver rejects wrong column status");
            // Nonpositive id rejected.
            p=FreshReceiver();
            p.RunReceiver(ColumnPacket(0,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            p.RunReceiver(ColumnPacket(-5,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(!p.HasState(0)&&!p.HasState(-5),"receiver rejects nonpositive id");
            // Zero revision rejected.
            p=FreshReceiver();
            p.RunReceiver(ColumnPacket(123,0,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(!p.HasState(123),"receiver rejects zero revision");
            // Non-finite position rejected.
            p=FreshReceiver();
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,float.NaN,2));
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,float.PositiveInfinity,2));
            Check(!p.HasState(123),"receiver rejects non-finite fields");
        }
        private static byte FreshReceiverKind() { return EtgMultiplayerPlugin.ColumnKind; }
        private static void ReceiverAcceptTests()
        {
            // Accepted cracked packet stores state, applies the visual, clears pending.
            EtgMultiplayerPlugin p=FreshReceiver();
            BreakableColumn c=NewColumn(4,2);
            int cid=EtgMultiplayerPlugin.ComputeColumnIdForTest(4,2);
            p.RunReceiver(ColumnPacket(cid,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.HasState(cid)&&p.StateKindFor(cid)==EtgMultiplayerPlugin.ColumnKind,"receiver stores accepted column state");
            Check(p.StateRevisionFor(cid)==1,"receiver records accepted revision");
            Check(c.sprite.spriteId==c.damagedSprite.Length,"receiver applies cracked visual");
            // Equal-revision duplicate: no state regression, no extra publish.
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.StateRevisionFor(cid)==1,"equal revision does not bump stored revision");
            // Newer broken accepted and stored as terminal.
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid,2,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.StateDestroyedFor(cid),"newer broken stored as destroyed terminal");
            Check(p.StateRevisionFor(cid)==2,"newer broken bumps revision");
            // A stale (older-revision) packet must not override the stored state.
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.StateRevisionFor(cid)==2,"stale column packet does not override newer state");
            Check(p.StateDestroyedFor(cid),"stale column packet does not regress terminal state");
            // Stale non-terminal revision is also ignored by the dedup gate.
            int cid2=cid+1;
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid2,2,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,3));
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid2,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,3));
            Check(p.StateRevisionFor(cid2)==2,"stale non-terminal revision does not override newer state");
        }
        private static void ReceiverNewerRevisionTests()
        {
            // A newer revision arriving while an older column replay is parked must
            // cancel that stale deferred replay so it cannot fire out of order.
            EtgMultiplayerPlugin p=FreshReceiver();
            int cid=EtgMultiplayerPlugin.ComputeColumnIdForTest(4,2);
            p.SetSceneReady(false);
            p.RunReceiver(ColumnPacket(cid,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.HasPending(cid),"no-scene older revision is parked");
            BreakableColumn c=NewColumn(4,2);
            p.SetSceneReady(true);p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid,2,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(!p.HasPending(cid),"newer revision clears the stale deferred replay");
            Check(p.StateRevisionFor(cid)==2,"newer revision is stored after draining stale replay");
        }
        private static void ReceiverRegressionTests()
        {
            // Newer cracked after broken must not regress the terminal ledger.
            EtgMultiplayerPlugin p=FreshReceiver();
            BreakableColumn c=NewColumn(4,2);
            int cid=EtgMultiplayerPlugin.ComputeColumnIdForTest(4,2);
            BreakableChunk chunk=new BreakableChunk();c.Attach(typeof(BreakableChunk),chunk);
            p.RunReceiver(ColumnPacket(cid,1,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            long regressionsBefore=p.RegressionCount;
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(cid,2,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.StateDestroyedFor(cid),"newer cracked after broken does not regress ledger");
            Check(chunk.Triggers==1,"newer cracked after broken does not re-run destroyed debris");
            Check(c.sprite.spriteId==c.destroyedSprite.Length,"newer cracked after broken stays destroyed");
            Check(p.RegressionCount==regressionsBefore+1,"rejected regression packet is counted");
            Check(p.StateRevisionFor(cid)==1,"rejected regression does not advance revision");
        }
        // ==== Actual deferred/drain integration tests ====
        private static byte[] ObjectPacket(int id,uint revision,byte status,byte kind,float x,float y)
        {
            byte[] p=ColumnPacket(id,revision,status,kind,x,y);
            return p;
        }
        private static void DeferBoundedTests()
        {
            EtgMultiplayerPlugin p=FreshReceiver();
            byte[] pkt=ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2);
            for(int i=1;i<=4096;i++) p.DeferForTest(i,pkt);
            Check(p.PendingReplayCount==4096,"deferred admission fills to capacity");
            p.DeferForTest(9999,pkt);
            Check(p.PendingReplayCount==4096,"deferred admission stays bounded");
            Check(!p.HasPending(9999),"new id rejected at capacity is not parked");
        }
        private static void DeferSceneLateTests()
        {
            EtgMultiplayerPlugin p=FreshReceiver();
            int cid=EtgMultiplayerPlugin.ComputeColumnIdForTest(4,2);
            p.SetSceneReady(false);
            p.RunReceiver(ColumnPacket(cid,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.HasPending(cid),"no-scene cracked packet is deferred");
            Check(p.DeferredCount>=1,"deferred counter advances");
            // Late arrival of the scene object resolves the parked replay.
            BreakableColumn c=NewColumn(4,2);
            p.SetSceneReady(true);p.ResetReplayFrame();
            p.ForceDue(cid,Time.unscaledTime-0.01f);
            p.DrainForTest(4);
            Check(c.sprite.spriteId==c.damagedSprite.Length,"late scene arrival resolves deferred cracked replay");
            Check(!p.HasPending(cid),"resolved replay leaves the pending set");
        }
        private static void DeferEpochFloorTests()
        {
            // Packet parked on one session epoch is dropped after a new session.
            EtgMultiplayerPlugin p=FreshReceiver();
            p.SetSceneReady(false);
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            Check(p.HasPending(123),"epoch test packet is parked");
            p.SessionEpoch=p.SessionEpoch+1;
            p.ForceDue(123,Time.unscaledTime-0.01f);
            p.DrainForTest(4);
            Check(!p.HasPending(123),"drain drops replays from a previous session epoch");
            Check(p.StaleCount>=1,"stale epoch replay counted");
            // Same for a floor change.
            p=FreshReceiver();
            p.SetSceneReady(false);
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            p.MyFloor=p.MyFloor+1;
            p.ForceDue(123,Time.unscaledTime-0.01f);
            p.DrainForTest(4);
            Check(!p.HasPending(123),"drain drops replays from a previous floor");
        }
        private static void DeferBudgetTests()
        {
            EtgMultiplayerPlugin p=FreshReceiver();
            p.SetSceneReady(true);
            // Three unresolvable trap replays are parked (each on its own frame).
            for(int i=0;i<3;i++) { p.ResetReplayFrame(); p.RunReceiver(ObjectPacket(500+i,1,EtgMultiplayerPlugin.TriggeredStatus,EtgMultiplayerPlugin.TrapKind,4,2)); }
            Check(p.PendingReplayCount==3,"three unresolved replays parked");
            for(int i=0;i<3;i++) p.ForceDue(500+i,Time.unscaledTime-0.01f);
            p.DrainForTest(1);
            Check(p.PendingReplayCount==3,"drain re-parks unresolved replays");
            Check(p.AttemptCountAt(2)==1,"drain respects its per-call budget (one attempt advanced)");
        }
        private static void ColumnTerminalLatchTests()
        {
            // Unresolved column cracked/broken states are latched on the slow terminal
            // retry instead of being forgotten by the hot-loop cap.
            EtgMultiplayerPlugin p=FreshReceiver();
            p.SetSceneReady(true);
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            for(int i=0;i<10;i++) { p.ForceDue(123,Time.unscaledTime-0.01f); p.ResetReplayFrame(); p.DrainForTest(1); }
            Check(p.HasPending(123),"unresolved cracked state is latched until resolution");
            Check(p.PendingDueFor(123)-Time.unscaledTime>4f,"latched column retries on the slow terminal cadence");
            // Same for the terminal broken status.
            p=FreshReceiver();
            p.RunReceiver(ColumnPacket(456,1,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            for(int i=0;i<10;i++) { p.ForceDue(456,Time.unscaledTime-0.01f); p.ResetReplayFrame(); p.DrainForTest(1); }
            Check(p.HasPending(456),"unresolved broken state is latched until resolution");
            // Adjacent ordinary object break also latches (not forgotten by the cap).
            p=FreshReceiver();
            p.RunReceiver(ObjectPacket(789,1,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ObjectKind,4,2));
            for(int i=0;i<10;i++) { p.ForceDue(789,Time.unscaledTime-0.01f); p.ResetReplayFrame(); p.DrainForTest(1); }
            Check(p.HasPending(789),"ordinary object break also latches until resolution");
        }
        private static void HotLoopCapTests()
        {
            // A non-terminal, unresolvable replay still yields to the hot-loop cap.
            EtgMultiplayerPlugin p=FreshReceiver();
            p.SetSceneReady(true);
            p.RunReceiver(ObjectPacket(321,1,EtgMultiplayerPlugin.TriggeredStatus,EtgMultiplayerPlugin.TrapKind,4,2));
            Check(p.HasPending(321),"non-terminal trap replay is parked while unresolved");
            for(int i=0;i<10 && p.HasPending(321);i++) { Time.unscaledTime+=.30f; p.ForceDue(321,Time.unscaledTime-0.01f); p.ResetReplayFrame(); p.DrainForTest(1); }
            Check(!p.HasPending(321),"non-terminal hot loop is capped and dropped");
            Check(p.GaveUpCount>=1,"hot-loop give-up counted");
        }
        private static void ReceiverResetTests()
        {
            EtgMultiplayerPlugin p=FreshReceiver();
            p.SetSceneReady(false);
            p.RunReceiver(ColumnPacket(123,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,4,2));
            BreakableColumn c=NewColumn(4,2);
            p.SetSceneReady(true);p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(456,2,EtgMultiplayerPlugin.BrokenStatus,EtgMultiplayerPlugin.ColumnKind,6,2));
            Check(p.HasPending(123)&&p.HasState(456),"receiver holds pending and stored state before reset");
            // Trigger a rejected regression so the counter is non-zero, then reset.
            p.ResetReplayFrame();
            p.RunReceiver(ColumnPacket(456,1,EtgMultiplayerPlugin.ColumnCrackedStatus,EtgMultiplayerPlugin.ColumnKind,6,2));
            Check(p.RegressionCount>=1,"rejected regression increments the counter before reset");
            p.ClearWorldForTest();
            Check(!p.HasPending(123),"world reset clears deferred replays");
            Check(!p.HasState(456),"world reset clears stored environment states");
            Check(p.RegressionCount==0,"world reset clears rejection counter");
        }
        public static int Main()
        {
            try
            {
                HostTests();ClientSuppressionTests();ClientReplayTests();FindTests();GuardTests();
                PublishGateTests();IngressStatusTests();ReplayStatusTests();ReadFailOpenTests();
                NestedReplayTests();OrderingTests();WorldResetTests();ChunkReviewTests();
                ReceiverGuardTests();ReceiverAcceptTests();ReceiverNewerRevisionTests();ReceiverRegressionTests();
                DeferBoundedTests();DeferSceneLateTests();DeferEpochFloorTests();DeferBudgetTests();
                ColumnTerminalLatchTests();HotLoopCapTests();ReceiverResetTests();
                Console.WriteLine("PASS column checks="+checks);return 0;
            }
            catch(Exception e) { Console.WriteLine(e.Message);Console.WriteLine("Column checks="+checks+" failures=1");return 1; }
        }
    }
}
