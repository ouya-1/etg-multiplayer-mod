using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using PeerHandle = System.Int32;

namespace UnityEngine
{
    public class Object
    {
        public static int instantiated;
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        {
            instantiated++;
            RewardPedestal p = new RewardPedestal();
            p.name = original.component.name + "(Clone)";
            p.transform.position = position;
            p.sprite.bounds = ((RewardPedestal)original.component).sprite.bounds;
            return p.gameObject;
        }
        public static void Destroy(Object value) { }
    }
    public class GameObject : Object
    {
        public Component component;
        public bool activeInHierarchy = true;
        public T GetComponent<T>() where T : class { return component as T; }
        public void SetActive(bool active) { activeInHierarchy = active; }
    }
    public class Component : Object
    {
        public string name;
        public GameObject gameObject;
        public Transform transform = new Transform();
        public Component() { gameObject = new GameObject { component = this }; }
        public int GetInstanceID() { return GetHashCode(); }
    }
    public class Transform { public Vector3 position; }
    public struct Quaternion { public static Quaternion identity; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x,a.y,0); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x,a.y); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a;y=b;z=c; }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
    }
    public struct Bounds
    {
        public Vector3 min,max;
        public void SetMinMax(Vector3 a,Vector3 b) { min=a;max=b; }
    }
    public static class Mathf
    {
        public static float Clamp(float v,float a,float b) { return Math.Max(a,Math.Min(b,v)); }
        public static float Min(float a,float b) { return Math.Min(a,b); }
        public static float Max(float a,float b) { return Math.Max(a,b); }
        public static int CeilToInt(float v) { return (int)Math.Ceiling(v); }
    }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo m,HarmonyMethod prefix=null) {} }
    public class HarmonyMethod { public HarmonyMethod(Type t,string n) {} }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t,string n) { return t.GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static); }
        public static FieldInfo Field(Type t,string n) { return t.GetField(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static); }
    }
}
public struct IntVector2 { public int x,y; public IntVector2(int a,int b) { x=a;y=b; } }
public enum VectorConversions { Floor }
public interface IPlayerInteractable {}
public static class NativeExtensions
{
    public static IntVector2 ToIntVector2(this Vector2 v,VectorConversions mode) { return new IntVector2((int)Math.Floor(v.x),(int)Math.Floor(v.y)); }
    public static IntVector2 IntXY(this Vector3 position) { return ((Vector2)position).ToIntVector2(VectorConversions.Floor); }
    public static RoomHandler GetAbsoluteRoom(this Vector2 v) { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(v.ToIntVector2(VectorConversions.Floor)); }
    public static RoomHandler GetAbsoluteParentRoom(this Component p) { return ((Vector2)p.transform.position).GetAbsoluteRoom(); }
}
namespace Pathfinding { public delegate bool CellValidator(IntVector2 cell); }
namespace Dungeonator
{
    public enum CellTypes { FLOOR }
    public class RoomHandler
    {
        public bool noAvailableCells,openedSecret;
        public int searches;
        public IntVector2 lastFootprint;
        public IntVector2? onlyCandidate;
        public static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public HashSet<IPlayerInteractable> registered = new HashSet<IPlayerInteractable>();
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public void RegisterInteractable(IPlayerInteractable p) { registered.Add(p); }
        public void DeregisterInteractable(IPlayerInteractable p) { registered.Remove(p); }
        public bool IsRegistered(IPlayerInteractable p) { return registered.Contains(p); }
        public IntVector2? GetNearestAvailableCell(Vector2 nearbyPoint,IntVector2? footprint=null,
            CellTypes? passableCellTypes=null,bool canPassOccupied=false,CellValidator cellValidator=null)
        {
            searches++;lastFootprint=footprint.Value;
            if(passableCellTypes!=CellTypes.FLOOR || canPassOccupied || cellValidator==null)
                throw new Exception("FAIL: native floor occupancy validation preserved");
            if(noAvailableCells)return null;
            IntVector2? best=null;float distance=float.MaxValue;
            for(int x=0;x<30;x++)for(int y=0;y<30;y++)
            {
                if(onlyCandidate.HasValue && (x!=onlyCandidate.Value.x || y!=onlyCandidate.Value.y))continue;
                bool valid=true;
                for(int dx=0;dx<footprint.Value.x;dx++)for(int dy=0;dy<footprint.Value.y;dy++)
                    if(!cellValidator(new IntVector2(x+dx,y+dy)))valid=false;
                float d=(new Vector2(x+footprint.Value.x*.5f,y+footprint.Value.y*.5f)-nearbyPoint).sqrMagnitude;
                if(valid && d<distance){distance=d;best=new IntVector2(x,y);}
            }
            return best;
        }
    }
    public class DungeonData
    {
        public RoomHandler first=new RoomHandler(),second=new RoomHandler();
        public bool CheckInBoundsAndValid(IntVector2 c) { return c.x>=0 && c.y>=0 && c.x<100 && c.y<100; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 c) { return !CheckInBoundsAndValid(c)?null:c.x<11?first:second; }
    }
    public class Dungeon
    {
        public DungeonData data=new DungeonData();
        public SharedDungeonSettings sharedSettingsPrefab=new SharedDungeonSettings();
        public int BossMasteryTokenItemId=471;
    }
}
public class WeightedGameObject { public GameObject gameObject; }
public class WeightedGameObjectCollection { public List<WeightedGameObject> elements=new List<WeightedGameObject>(); }
public class SharedDungeonSettings { public WeightedGameObjectCollection ChestsForBosses=new WeightedGameObjectCollection(); }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public Dungeon Dungeon=new Dungeon();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer=new PlayerController();
}
public class HealthHaver { public bool IsDead; }
public class PlayerController { public HealthHaver healthHaver=new HealthHaver(); public bool IsGhost,IsInputOverridden; }
public class PickupObject : Component,IPlayerInteractable { public int PickupObjectId; }
public class MetronomeItem : PickupObject
{
    public virtual void MidGameSerialize(List<object> data) {}
    public virtual void MidGameDeserialize(List<object> data) {}
}
public class NPCCellKeyItem : PickupObject { }
public class DebrisObject : Component { public bool Static; }
public class PickupObjectDatabase
{
    public static bool available=true;
    public static PickupObject GetById(int id) { return available?new PickupObject { PickupObjectId=id }:null; }
}
    public class tk2dBaseSprite : Component
{
    public Bounds bounds=new Bounds { min=new Vector3(-.25f,0,0),max=new Vector3(.25f,.5f,0) };
    public bool throwBounds;
    public Bounds GetBounds() { if(throwBounds)throw new InvalidOperationException("bounds unavailable");return bounds; }
    public void SetSprite(object collection,int id) {}
    public void UpdateZDepth() {}
}
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimationFrame { public object spriteCollection;public int spriteId; }
public class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip GetClipByName(string name) { return null; }
    public void Stop() {}
}
public class Renderer { public bool enabled; }
public class SpeculativeRigidbody { public bool enabled;public void Reinitialize() {} }
public class PhysicsEngine
{
    public static PhysicsEngine Instance=new PhysicsEngine();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody b) {}
}
public class RewardPedestal : Component,IPlayerInteractable
{
    public bool UsesSpecificItem=true,UsesDelayedConfiguration,SpawnsTertiarySet=true,ReturnCoopPlayerOnLand=true;
    public bool pickedUp,IsBossRewardPedestal=true;
    public string MimicGuid="mimic";
    public string spawnAnimName="spawn";
    public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
    public Renderer renderer=new Renderer();
    public GameObject VFX_PreSpawn=new GameObject();
    public PickupObject contents;
    public tk2dBaseSprite sprite=new tk2dBaseSprite(),m_itemDisplaySprite;
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public RoomHandler m_registeredIconRoom;
    public GameObject minimapIconInstance=new GameObject();
    public static bool throwConfiguration;
    public static int rolls,forceCalls;
    public void ConfigureOnPlacement(RoomHandler room) { m_registeredIconRoom=room; }
    public void ForceConfiguration()
    {
        forceCalls++;
        if(contents==null) rolls++;
        if(throwConfiguration) throw new InvalidOperationException("native configuration");
        m_itemDisplaySprite=new tk2dBaseSprite();
    }
    public void Interact(PlayerController p) { throw new Exception("unexpected native grant"); }
    private void DoPickup(PlayerController p) { throw new Exception("unexpected native grant"); }
}
public class Minimap
{
    public static bool HasInstance=true;
    public static Minimap Instance=new Minimap();
    public int deregistered;
    public void DeregisterRoomIcon(RoomHandler room,GameObject icon) { deregistered++; }
}

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap
    {
        internal const int FirstExternal=824;
        internal const byte GroundExternalIdFlag=0x80,GroundExternalGunLinkFlag=0x40;
        internal ulong CatalogStamp { get { return 0; } }
        internal int ToWirePickupId(int id,bool requireGun=false) { return id >= 0 && id < FirstExternal ? id : -1; }
        internal int FromWirePickupId(int id,bool requireGun=false) { return ToWirePickupId(id,requireGun); }
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted=true,IsClient,hosting=true,localDowned,settlementPending,settlementFinalized,ClientRecoveryBlocked,CheckpointLocalBlocked;
        private int mySlot=1,myFloor=2,hostFloorCounter=2;
        private Guid participantId=Guid.NewGuid();
        private bool ready=true,down,fresh=true,grant=true;
        private Vector2 coopPosition=new Vector2(10,10);
        private HashSet<RoomHandler> bossRewardRooms=new HashSet<RoomHandler>();
        private Dictionary<int,NetPickup> netPickupsById=new Dictionary<int,NetPickup>();
        private Dictionary<int,NetPickup> netPickupsByObject=new Dictionary<int,NetPickup>();
        private HashSet<int> retiredPickupObjects=new HashSet<int>();
        private int pickupUnregisterIndexed,pickupUnregisterEntriesAvoided,pickupUnregisterFallbacks,pickupUnregisterEntriesScanned;
        private Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
        private readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
        private Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        private List<string> logs=new List<string>();
        private HashSet<int> publishedPickupIds=new HashSet<int>(),completedPickupGrants=new HashSet<int>(),pickupDefinitionsLogged=new HashSet<int>(),pickupSpawnFailuresLogged=new HashSet<int>();
        private Dictionary<int,byte[]> pendingPickupSpawns=new Dictionary<int,byte[]>();
        private readonly CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
        private Dictionary<int,LocalDrop> pendingLocalDrops=new Dictionary<int,LocalDrop>();
        private Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
        private readonly List<KeyValuePair<int, LocalDrop>> scratchLocalDropSnapshot = new List<KeyValuePair<int, LocalDrop>>();
        private readonly List<KeyValuePair<int, PendingDrop>> scratchPendingDropSnapshot = new List<KeyValuePair<int, PendingDrop>>();
        private Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
        private readonly Dictionary<PickupState,object> pickupAcquisitions=new Dictionary<PickupState,object>();
        private readonly Dictionary<int, object> sellPickupPresentations = new Dictionary<int, object>();
        private readonly Dictionary<int, byte[]> sellPickupRemovals = new Dictionary<int, byte[]>();
        private void SendPickupOutcomePacket(byte[] packet, Peer peer) { SendRunPacket(packet, peer.handle); }
        private int pickupSpawnCursor,grants,claims,groundSpawns;
        private int nextPickupNetId=100,personalBossLootCreated,personalWorldLootCreated,personalLootBackfilled;
        private List<PersonalLootTemplate> personalLootTemplates=new List<PersonalLootTemplate>();
        private float pickupSnapshotTimer,pickupDiagAt;
        private List<byte[]> sent=new List<byte[]>();
        private const float PeerTimeout=10;
        private const int Magic=123,NpcJailKeyId=392;
        private const byte ProtocolRevision=100;
        private const int MaxPeers=3;
        private bool verboseLogs=false;
        private class Peer { public int assignedSlot=1,handle,floor;public float lastRx,lastPacketTime;public bool hasPos;public Guid participantId; }
        private class PlayerVitals { public Vector2 hitboxOffset; }
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsCoopDown(int slot) { return down; }
        private bool TryCoopPosition(int slot,out Vector2 p) { p=coopPosition;return fresh; }
        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private static bool IsOpenedSecretRoom(RoomHandler room) { return room!=null && room.openedSecret; }
        private static byte EquipmentKind(PickupObject p) { return 2; }
        private void LogBoth(string message) { logs.Add(message); }
        private void SendPickupClaim(NetPickup e) { claims++;e.claimSentAt=Time.unscaledTime; }
        private bool TryAcquireSharedPickup(PickupState s,PickupObject p,PlayerController player) { if(grant)grants++;return grant; }
        private Guid ParticipantForSlot(int slot) { return slot==0?participantId:peers.ContainsKey(slot)?peers[slot].participantId:Guid.Empty; }
        private bool ClaimIsInReach(int slot,NetPickup e) { return PedestalClaimInReach(slot,e); }
        private void CommitNpcRewardPickup(PickupObject p) {}
        private void ApplySpreadAmmoToTeammate(PickupState s,byte slot) {}
        private void DestroyGroundPickup(PickupObject p,string reason) {}
        private static byte[] BuildPickupControl(byte type,int id) { byte[] b=new byte[16];b[4]=type;Array.Copy(BitConverter.GetBytes(id),0,b,8,4);return b; }
        private void SendWorldPacket(byte[] packet,int handle) { sent.Add(packet); }
        private void SendRunPacket(byte[] packet,int handle) { sent.Add(packet); }
        private void AlignSharedPickup(NetPickup e) {}
        private void TickNpcRewardDelivery() {}
        private void DrainDeferredPickupOutcomes(int budget) {}
        private void TickPendingDropRetracts() {}
        private void TickPendingDrops() {}
        private void SendPendingDrop(PendingDrop d) {}
        private bool LocalVitalsReady() { return true; }
        private void SendPickupShare(NetPickup e) {}
        private void FinishClientPickupOutcome(int id,PickupOutcome o) {}
        private NetPickup CreateOwnedSharedPickup(int id,PickupState state,Vector2 pos,Guid owner)
        { groundSpawns++;var e=new NetPickup {netId=id,state=state,pickupObjectId=state.pickupId,position=pos,owner=owner,pickup=new PickupObject()};netPickupsById[id]=e;return e; }
        private static Guid ReadParticipantId(byte[] b,int offset) { byte[] id=new byte[16];Array.Copy(b,offset,id,0,16);return new Guid(id); }
        private PickupState RollPersonalRewardState(PickupState state,int slot,string token) { return state; }
        private sealed class RainbowLootGroup { public readonly HashSet<Guid> selectedOwners = new HashSet<Guid>(); }
        // This fixture covers pedestals, not Rainbow choice behavior.
        private void CommitRainbowChoice(NetPickup entry) {}
        private void RegisterOwnedHostPickup(int id,PickupObject original,Guid owner, RainbowLootGroup rainbowGroup = null) { throw new Exception("unexpected ground registration"); }
        /* METHODS */

        private static int checks;
        private static void Check(bool value,string label) { checks++;if(!value)throw new Exception("FAIL: "+label); }
        private static EtgMultiplayerPlugin New(bool client)
        {
            Time.unscaledTime=0;UnityEngine.Object.instantiated=0;RewardPedestal.rolls=RewardPedestal.forceCalls=0;
            RewardPedestal.throwConfiguration=false;PickupObjectDatabase.available=true;
            GameManager.Instance=new GameManager();
            RewardPedestal prefab=new RewardPedestal { name="BossReward" };
            GameManager.Instance.Dungeon.sharedSettingsPrefab.ChestsForBosses.elements.Add(new WeightedGameObject {gameObject=prefab.gameObject});
            var p=new EtgMultiplayerPlugin {IsClient=client,hosting=!client};Instance=p;return p;
        }
        private NetPickup Reward(int id,Guid owner)
        { return CreatePedestalPickup(id,new PickupState {pickupId=132,kind=2},new Vector2(10,10),owner,1,null); }
        private byte[] Packet(int id,Guid owner,byte variant)
        { byte[] b=BuildPickupMessage(MsgPickupSpawn,id,new PickupState{pickupId=132,kind=2},new Vector2(10,10),owner,0);b[23]=variant;return b; }
        private static void Definitions()
        {
            var p=New(false);Guid other=Guid.NewGuid();p.peers[1]=new Peer{participantId=other};
            var e=p.Reward(27,other);
            p.TickSharedPickups(1);
            Check(p.pickupOutcomes.Count==0 && p.netPickupsById.ContainsKey(27),"foreign logical reward survives absent ground object");
            Check(p.sent.Count==1 && p.sent[0][23]==1,"definition preserves native pedestal variant");
            Check(UnityEngine.Object.instantiated==0 && e.pickup==null,"host does not instantiate foreign ground reward");
            p.netPickupsById[30]=new NetPickup {netId=30,pickup=null,state=new PickupState {pickupId=132,kind=2}};
            p.TickSharedPickups(1);
            Check(p.pickupOutcomes.ContainsKey(30) && p.pickupOutcomes.Count==1 && !p.netPickupsById.ContainsKey(30),"missing ordinary ground object still retires");
            var q=New(true);byte[] b=q.Packet(27,q.participantId,1);
            q.HandlePickupSpawn(b);q.HandlePickupSpawn(b);
            Check(q.pendingPickupSpawns.Count==1,"duplicate definition queued once");
            q.DrainPendingPickupSpawns();
            Check(q.groundSpawns==0 && q.netPickupsById[27].pedestalVariant==1,"client definition uses pedestal record");
            q.ready=false;q.TickPedestalViews();Check(q.netPickupsById[27].pedestal==null,"loading keeps view pending");
            q.ready=true;q.TickPedestalViews();e=q.netPickupsById[27];
            Check(e.pedestal!=null && e.pedestal.contents!=null && e.pedestal.contents.PickupObjectId==132,"late native view displays authoritative item");
            Check(e.pedestal.renderer.enabled && e.pedestal.specRigidbody.enabled && !e.pedestal.VFX_PreSpawn.activeInHierarchy,
                "native shell enters landed presentation without spawn coroutine");
            Check(RewardPedestal.rolls==0 && !e.pedestal.UsesSpecificItem && !e.pedestal.SpawnsTertiarySet
                && !e.pedestal.ReturnCoopPlayerOnLand && e.pedestal.MimicGuid==null,"native view cannot roll secondary rewards");
            var first=e.pedestal;q.HandlePickupSpawn(b);Time.unscaledTime=1;q.TickPedestalViews();
            Check(ReferenceEquals(first,e.pedestal) && UnityEngine.Object.instantiated==1,"duplicate does not create another pedestal");
            b[23]=0;q.HandlePickupSpawn(b);Check(e.pedestalVariant==1,"presentation conflict rejected");
            byte[] drop=q.Packet(28,q.participantId,1);drop[4]=MsgPickupDrop;
            int id;Vector2 pos;
            Check(!IsCompletePickupStatePacket(drop) && ReadPickupMessage(drop,out id,out pos)==null,"client drop cannot inject pedestal descriptor");
            drop[23]=0;Check(IsCompletePickupStatePacket(drop),"ordinary drop shape unchanged");
            byte[] old=q.Packet(28,q.participantId,1);old[7]=99;Check(!IsCompletePickupStatePacket(old),"old wire revision rejected");
            q.HandlePickupSpawn(q.Packet(29,Guid.NewGuid(),1));Check(!q.pendingPickupSpawns.ContainsKey(29),"other owner definition ignored");
            q.completedPickupGrants.Add(31);q.HandlePickupSpawn(q.Packet(31,q.participantId,1));
            Check(!q.pendingPickupSpawns.ContainsKey(31),"terminal grant cannot resurrect view");
        }
        private static void NativeAndClaims()
        {
            var p=New(false);var e=p.Reward(1,p.participantId);p.EnsurePedestalView(e);var view=e.pedestal;
            var player=GameManager.Instance.PrimaryPlayer;
            Check(!NetworkPedestalPickup(view),"native direct grant suppressed");
            p.fresh=false;Check(!p.PedestalClaimInReach(1,e),"stale requester rejected");p.fresh=true;
            p.down=true;Check(!p.PedestalClaimInReach(1,e),"downed requester rejected");p.down=false;
            p.coopPosition=new Vector2(float.NaN,10);Check(!p.PedestalClaimInReach(1,e),"nonfinite requester rejected");
            p.coopPosition=new Vector2(11.1f,10.2f);Check(!p.PedestalClaimInReach(1,e),"adjacent room within radius rejected");
            p.coopPosition=new Vector2(8.75f,10.2f);Check(!p.PedestalClaimInReach(1,e),"native strict one unit range");
            p.coopPosition=new Vector2(8.76f,10.2f);Check(p.PedestalClaimInReach(1,e),"native bounds near edge accepted");
            GameManager.Instance.IsLoadingLevel=true;Check(!p.PedestalClaimInReach(1,e),"native loading rejects claim");GameManager.Instance.IsLoadingLevel=false;
            p.settlementPending=true;Check(!p.PedestalClaimInReach(1,e),"settlement rejects claim");p.settlementPending=false;
            p.coopPosition=new Vector2(10,10);p.grant=false;NetworkPedestalInteract(view,player);
            Check(p.pickupOutcomes.Count==0 && !view.pickedUp,"failed acquisition leaves reward intact");
            p.grant=true;NetworkPedestalInteract(view,player);NetworkPedestalInteract(view,player);
            Check(p.grants==1 && p.pickupOutcomes.Count==1 && view.pickedUp,"host repeated interaction delegates one grant");
            Check(view.m_itemDisplaySprite==null && !view.GetAbsoluteParentRoom().IsRegistered(view),"retirement removes display and interaction");
            Check(view.gameObject.activeInHierarchy,"retirement keeps empty native base");
            Check(!NetworkPedestalPickup(view),"retired boss pedestal cannot grant natively");
            p.sessionStarted=false;Check(NetworkPedestalInteract(view,player) && NetworkPedestalPickup(view),"offline native paths preserved");
            p=New(true);e=p.Reward(2,p.participantId);p.EnsurePedestalView(e);view=e.pedestal;player=GameManager.Instance.PrimaryPlayer;
            NetworkPedestalInteract(view,player);NetworkPedestalInteract(view,player);
            Check(p.claims==1 && p.grants==0 && e.pendingClaim,"client waits for authority without duplicate claim");
            Check(!NetworkPedestalInteract(new RewardPedestal(),player),"unbound boss pedestal cannot grant");
            Check(NetworkPedestalInteract(new RewardPedestal {IsBossRewardPedestal=false},player),"unrelated pedestal native path preserved");
            e.pendingClaim=false;player.IsGhost=true;NetworkPedestalInteract(view,player);
            Check(p.claims==1,"ghost cannot request reward");player.IsGhost=false;
            p.ClearPedestalViews();Check(p.pedestalPickups.Count==0 && p.replicaPedestals.Count==0 && e.pedestal==null,"reset clears native view ownership");
        }
        private static void ReplayAndVariants()
        {
            var p=New(true);var e=p.Reward(1,p.participantId);
            var table=GameManager.Instance.Dungeon.sharedSettingsPrefab.ChestsForBosses.elements;
            var prefab=(RewardPedestal)table[0].gameObject.component;
            var native=new RewardPedestal {name="BossReward(Clone)"};
            Check(p.PedestalVariant(native)==1,"authored native variant located without weighted roll");
            table.Add(new WeightedGameObject{gameObject=new RewardPedestal {name="BossReward"}.gameObject});
            Check(p.PedestalVariant(native)==0,"ambiguous native prefab rejected");table.RemoveAt(1);
            Check(p.PedestalPrefab(2)==null && p.PedestalVariant(new RewardPedestal {name="unknown"})==0,"unknown prefab has no visual fallback");
            e.pedestalVariant=2;Check(!p.EnsurePedestalView(e) && p.netPickupsById.ContainsKey(1),"missing asset retains logical reward");
            e.pedestalVariant=1;PickupObjectDatabase.available=false;Check(!p.EnsurePedestalView(e),"late content asset defers");
            PickupObjectDatabase.available=true;RewardPedestal.throwConfiguration=true;
            int icons=Minimap.Instance.deregistered;
            Check(!p.EnsurePedestalView(e) && !p.configuringPedestalView && e.pedestal==null,"native failure resets replay scope");
            Check(Minimap.Instance.deregistered==icons+1,"failed view removes registered minimap icon");
            RewardPedestal.throwConfiguration=false;Check(p.EnsurePedestalView(e),"native replay recovers");
            e.pedestal=null;Time.unscaledTime=1;p.TickPedestalViews();Check(e.pedestal!=null,"lost view is rematerialized not claimed");
            var other=p.Reward(2,Guid.NewGuid());Check(!p.EnsurePedestalView(other),"foreign view stays hidden");
            p.ShowPublishedPickup(other);Check(other.owner==Guid.Empty && other.pedestal!=null,"explicit sharing materializes public pedestal");
            p=New(true);for(int i=1;i<=5;i++)p.Reward(i,p.participantId);
            p.TickPedestalViews();Check(UnityEngine.Object.instantiated==2,"view materialization bounded to two");
            p.TickPedestalViews();Check(UnityEngine.Object.instantiated==2,"view retry throttled");
            Time.unscaledTime=.4f;p.TickPedestalViews();Check(UnityEngine.Object.instantiated==4,"view replay cursor advances");
            Time.unscaledTime=.8f;p.TickPedestalViews();Check(UnityEngine.Object.instantiated==5,"last queued view eventually materializes");
            p=New(true);for(int i=1;i<=5;i++)p.HandlePickupSpawn(p.Packet(i,p.participantId,1));
            p.DrainPendingPickupSpawns();Check(p.netPickupsById.Count==4 && p.pendingPickupSpawns.Count==1,"definition queue budget unchanged");
        }
        private static void RemoteTransactions()
        {
            var p=New(false);Guid owner=Guid.NewGuid(),wrong=Guid.NewGuid();
            p.peers[1]=new Peer {assignedSlot=1,participantId=owner};
            p.peers[2]=new Peer {assignedSlot=2,participantId=wrong};
            var e=p.Reward(27,owner);byte[] claim=BuildPickupControl(MsgPickupClaim,27);
            p.HandlePickupClaim(claim,2);
            Check(p.pickupOutcomes.Count==0 && p.sent[p.sent.Count-1][4]==MsgPickupReject,"host rejects foreign owner pedestal claim");
            p.fresh=false;p.HandlePickupClaim(claim,1);
            Check(p.pickupOutcomes.Count==0,"host rejects stale pedestal claimant");
            p.fresh=true;p.HandlePickupClaim(claim,1);
            Check(p.pickupOutcomes.Count==1 && p.pickupOutcomes[27].winner==owner && p.pickupOutcomes[27].slot==1,
                "host commits logical pedestal to actual peer");
            Check(!p.netPickupsById.ContainsKey(27) && p.grants==0,"remote commitment does not grant on host");
            var outcome=p.pickupOutcomes[27].packet;int sent=p.sent.Count;p.HandlePickupClaim(claim,1);
            Check(p.pickupOutcomes.Count==1 && ReferenceEquals(outcome,p.pickupOutcomes[27].packet)
                && p.sent.Count==sent+1 && ReferenceEquals(outcome,p.sent[p.sent.Count-1]),
                "duplicate remote claim resends immutable outcome");
            int id;Vector2 position;
            Check(outcome[23]==0 && ReadPickupMessage(outcome,out id,out position).pickupId==132,
                "grant outcome preserves state without presentation descriptor");
            p.HandlePickupSpawn(p.Packet(27,p.participantId,1));
            Check(!p.pendingPickupSpawns.ContainsKey(27),"committed pedestal ignores delayed spawn");
        }
        private static void LateJoin()
        {
            var p=New(false);var native=new RewardPedestal {name="BossReward(Clone)"};
            var template=new PersonalLootTemplate {state=new PickupState{pickupId=471,kind=2},position=new Vector2(10,10),
                token="mastery",bossReward=true,pedestalVariant=1,pedestal=native};
            p.personalLootTemplates.Add(template);p.MaterializePersonalLoot(template,0);p.MaterializePersonalLoot(template,1);
            Check(template.materializedOwners.Contains(p.participantId) && !template.materializedOwners.Contains(Guid.Empty),"unregistered slot remains eligible for backfill");
            Check(p.netPickupsById[100].pedestal==native && p.groundSpawns==0,"host retains actual native platform");
            p.peers[1]=new Peer {assignedSlot=1,participantId=Guid.NewGuid()};p.BackfillPersonalLootForLateJoins();
            Check(p.netPickupsById.Count==2 && p.netPickupsById[101].owner==p.peers[1].participantId
                && p.netPickupsById[101].pickup==null,"late participant receives logical pedestal");
            Check(!ReferenceEquals(p.netPickupsById[100].state,p.netPickupsById[101].state),"personal rewards have separate acquisition identities");
            Check((p.netPickupsById[100].position-p.netPickupsById[101].position).sqrMagnitude>1f,
                "personal pedestal positions do not tie after sharing");
            p.BackfillPersonalLootForLateJoins();Check(p.netPickupsById.Count==2 && p.nextPickupNetId==102,"late-join backfill is idempotent");
        }
        private static void PersonalPositions()
        {
            var p=New(false);
            var native=new RewardPedestal {name="BossReward(Clone)"};
            native.sprite.bounds=new Bounds {min=new Vector3(0,1.125f,0),max=new Vector3(1.625f,2.0625f,0)};
            GameManager.Instance.Dungeon.sharedSettingsPrefab.ChestsForBosses.elements[0].gameObject=native.gameObject;
            var template=new PersonalLootTemplate {state=new PickupState {pickupId=132,kind=2},position=new Vector2(5,10),
                pedestalVariant=1,pedestal=native};
            p.personalLootTemplates.Add(template);
            p.MaterializePersonalLoot(template,0);
            for(int slot=1;slot<=3;slot++)
            {
                p.peers[slot]=new Peer {assignedSlot=slot,participantId=Guid.NewGuid()};
                p.MaterializePersonalLoot(template,slot);
            }
            Check(p.netPickupsById.Count==4,"four participants receive separately placed pedestals");
            var room=template.position.GetAbsoluteRoom();
            Check(room.lastFootprint.x>=4 && room.lastFootprint.y>=4,"footprint includes origin shell and interaction apron");
            foreach(var a in p.netPickupsById.Values)
            {
                Check(a.position.GetAbsoluteRoom()==room && (a.position-template.position).sqrMagnitude<=64f,
                    "personal pedestal remains nearby in original room");
                Bounds ba;Check(PedestalPlacementBounds(native,a.position,out ba),"authored bounds available");
                foreach(var b in p.netPickupsById.Values)
                {
                    if(a==b)continue;
                    Bounds bb;PedestalPlacementBounds(native,b.position,out bb);
                    Check(ba.max.x<bb.min.x || bb.max.x<ba.min.x || ba.max.y<bb.min.y || bb.max.y<ba.min.y,
                        "all logical private rewards reserve nonoverlapping public bounds");
                }
                Vector2 before=a.position;
                p.ShowPublishedPickup(a);p.ShowPublishedPickup(a);
                Check((a.position-before).sqrMagnitude==0 && a.pedestal!=null,
                    "sharing does not move a previously published pedestal");
            }
            Check(p.grants==0 && p.pickupOutcomes.Count==0 && RewardPedestal.rolls==0,"placement and sharing never acquire or reroll rewards");
            var entry=p.netPickupsById[101];
            int id;Vector2 wirePosition;
            byte[] packet=p.sent.Find(b=>BitConverter.ToInt32(b,8)==entry.netId);
            ReadPickupMessage(packet,out id,out wirePosition);
            Check((wirePosition-entry.position).sqrMagnitude==0,"initial authority definition transmits assigned position");
            int searches=room.searches;p.BackfillPersonalLootForLateJoins();
            Check(room.searches==searches,"materialized rewards never reallocate on backfill");
            p=New(false);template=new PersonalLootTemplate {state=new PickupState {pickupId=132,kind=2},
                position=new Vector2(5,10),pedestalVariant=1,pedestal=new RewardPedestal()};
            p.peers[1]=new Peer {participantId=Guid.NewGuid()};
            room=template.position.GetAbsoluteRoom();room.noAvailableCells=true;
            p.MaterializePersonalLoot(template,1);
            Check(!template.materializedOwners.Contains(p.peers[1].participantId) && p.netPickupsById.Count==0 && p.nextPickupNetId==100 && p.sent.Count==0,
                "unavailable native floor defers without grant publication or consuming identity");
            searches=room.searches;
            for(int i=0;i<100;i++)p.MaterializePersonalLoot(template,1);
            Check(room.searches==searches,"unavailable placement retries are throttled");
            room.noAvailableCells=false;Time.unscaledTime=1f;p.MaterializePersonalLoot(template,1);
            Check(template.materializedOwners.Contains(p.peers[1].participantId) && p.netPickupsById.Count==1,"late floor availability retries original reward");
            Vector2 output;p.IsClient=true;
            Check(!p.TryPersonalPedestalPosition(template,out output),"client cannot allocate reward positions");
            p.IsClient=false;GameManager.Instance.IsLoadingLevel=true;
            Check(!p.TryPersonalPedestalPosition(template,out output),"loading cannot allocate reward positions");
            GameManager.Instance.IsLoadingLevel=false;
            template.pedestal.sprite.bounds=new Bounds {min=new Vector3(float.NaN,0,0),max=new Vector3(1,1,0)};
            Check(!p.TryPersonalPedestalPosition(template,out output),"nonfinite authored shape rejected");
            template.pedestal.sprite=null;
            Check(!p.TryPersonalPedestalPosition(template,out output),"missing authored shape has no guessed fallback");
            p=New(false);template=new PersonalLootTemplate {position=new Vector2(10,10),pedestalVariant=1,
                pedestal=new RewardPedestal()};
            room=template.position.GetAbsoluteRoom();room.onlyCandidate=new IntVector2(13,10);
            Check(!p.TryPersonalPedestalPosition(template,out output),"foreign-only floor patch rejected");
            var client=New(true);client.participantId=ReadParticipantId(packet,24);
            client.HandlePickupSpawn(packet);client.DrainPendingPickupSpawns();client.TickPedestalViews();
            var replay=client.netPickupsById[entry.netId];
            Check((replay.position-wirePosition).sqrMagnitude==0 && replay.pedestal!=null
                && ((Vector2)replay.pedestal.transform.position-wirePosition).sqrMagnitude==0,
                "client shell replays authority placement without local allocation");
        }
        private static void ClaimDiagnostics()
        {
            var p=New(false);var e=p.Reward(27,p.participantId);p.EnsurePedestalView(e);
            p.coopPosition=new Vector2(8.75f,10.2f);
            p.remotePlayers[1]=new Peer {hasPos=true,floor=2,lastPacketTime=-.25f};
            p.playerVitals[1]=new PlayerVitals {hitboxOffset=new Vector2(.125f,.375f)};
            p.TracePedestalClaim(1,e,"request");string line=p.logs[p.logs.Count-1];
            Check(line.Contains("phase=request") && line.Contains("acceptedRecheck=False")
                && line.Contains("distanceSq=1") && line.Contains("shape=view")
                && line.Contains("minX=9.75") && line.Contains("maxY=10.5"),
                "claim trace records exact native boundary without admitting it");
            Check(line.Contains("x=8.75") && line.Contains("y=10.2")
                && line.Contains("remoteFloor=2") && line.Contains("remoteAge=0.25")
                && line.Contains("offsetX=0.125") && line.Contains("offsetY=0.375"),
                "claim trace preserves position age and hitbox offset");
            Check(p.grants==0 && p.pickupOutcomes.Count==0 && p.claims==0 && !e.claimed && !e.pendingClaim
                && p.netPickupsById[27]==e && UnityEngine.Object.instantiated==1,
                "claim trace is observational");
            e.pedestal=null;p.TracePedestalClaim(1,e,"reject");line=p.logs[p.logs.Count-1];
            Check(line.Contains("shape=prefab") && line.Contains("distanceSq=1"),
                "logical reward trace distinguishes prefab geometry");
            p.fresh=false;p.TracePedestalClaim(1,e,"reject");line=p.logs[p.logs.Count-1];
            Check(line.Contains("positionAvailable=False") && line.Contains("x=unknown")
                && line.Contains("distanceSq=unknown"),"unavailable claim position is not zero");
            p.fresh=true;p.coopPosition=new Vector2(float.NaN,10);p.TracePedestalClaim(1,e,"reject");
            Check(p.logs[p.logs.Count-1].Contains("distanceSq=unknown"),"nonfinite trace distance stays unknown");
            p.coopPosition=new Vector2(11.1f,10.2f);p.TracePedestalClaim(1,e,"reject");
            Check(p.logs[p.logs.Count-1].Contains("sameRoom=False"),"trace exposes room rejection");
            p.coopPosition=new Vector2(10,10);p.settlementPending=true;p.TracePedestalClaim(1,e,"reject");
            Check(p.logs[p.logs.Count-1].Contains("settlementPending=True"),"trace exposes settlement rejection");
            p.settlementPending=false;var prefab=p.PedestalPrefab(1);prefab.sprite=null;p.TracePedestalClaim(1,e,"reject");
            Check(p.logs[p.logs.Count-1].Contains("shape=missing")
                && p.logs[p.logs.Count-1].Contains("minX=unknown"),"missing trace geometry stays unknown");
            prefab.sprite=new tk2dBaseSprite {throwBounds=true};p.TracePedestalClaim(1,e,"reject");
            Check(p.logs[p.logs.Count-1].Contains("unavailable phase=reject")
                && p.logs[p.logs.Count-1].Contains("error=InvalidOperationException"),
                "native diagnostic failure cannot escape");
            p=New(false);Guid owner=Guid.NewGuid();p.peers[1]=new Peer {assignedSlot=1,participantId=owner};
            e=p.Reward(28,owner);p.fresh=false;byte[] claim=BuildPickupControl(MsgPickupClaim,28);
            p.HandlePickupClaim(claim,1);p.HandlePickupClaim(claim,1);
            Check(p.logs.FindAll(x=>x.StartsWith("PEDESTAL-CLAIM-STATE ")).Count==1
                && p.sent.Count==2 && p.pickupOutcomes.Count==0,"rejected claim diagnostic is bounded without suppressing replies");
            p.fresh=true;p.HandlePickupClaim(claim,1);
            Check(p.pickupOutcomes.Count==1 && p.pickupOutcomes[28].winner==owner,"diagnostic preserves later valid acquisition");
        }
        public static int Main()
        {
            try { Definitions();NativeAndClaims();ReplayAndVariants();RemoteTransactions();LateJoin();PersonalPositions();ClaimDiagnostics();Console.WriteLine("PASS checks="+checks);return 0; }
            catch(Exception e) {Console.WriteLine(e.Message);return 1;}
        }
    }
}
