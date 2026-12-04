using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        private static int sequence;
        private readonly int id = ++sequence;
        public bool destroyed;
        public int GetInstanceID() { return id; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second) { return (!first && !second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return id; }
        public static void Destroy(Object value)
        {
            if (!value) return;
            value.destroyed = true;
            GameObject root = value as GameObject;
            if (ReferenceEquals(root, null)) return;
            foreach (Component component in root.components) component.destroyed = true;
            foreach (Transform child in root.transform.children) Destroy(child.gameObject);
        }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        { return LootEngine.Create(source, position).gameObject; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : new Vector2(x/magnitude, y/magnitude); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x+second.x, first.y+second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x-second.x, first.y-second.y); }
        public static Vector2 operator *(Vector2 value, float amount) { return new Vector2(value.x*amount, value.y*amount); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x,value.y,0); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float horizontal,float vertical,float depth) { x=horizontal; y=vertical; z=depth; }
        public static Vector3 one { get { return new Vector3(1,1,1); } }
        public static Vector3 operator +(Vector3 first,Vector3 second) { return new Vector3(first.x+second.x,first.y+second.y,first.z+second.z); }
        public static Vector3 operator -(Vector3 first,Vector3 second) { return new Vector3(first.x-second.x,first.y-second.y,first.z-second.z); }
        public static Vector3 operator /(Vector3 value,float amount) { return new Vector3(value.x/amount,value.y/amount,value.z/amount); }
        public static Vector3 Lerp(Vector3 first,Vector3 second,float amount) { return first+(Vector3)(((Vector2)(second-first))*amount); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x,value.y); }
        public Vector2 XY() { return this; }
        public RoomHandler GetAbsoluteRoom() { return ((Vector2)this).GetAbsoluteRoom(); }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 localPosition, localScale = Vector3.one;
        public Vector3 position { get { return parent == null ? localPosition : parent.position+localPosition; }
            set { localPosition = parent == null ? value : value-parent.position; } }
    }
    public class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        public GameObject() { transform = new Transform { gameObject=this }; }
        public void SetActive(bool active) { activeInHierarchy=active; }
        public T Add<T>() where T:Component,new() { var result=new T { gameObject=this }; components.Add(result); return result; }
        public T GetComponent<T>() where T:class { foreach(Component value in components) if(value is T) return value as T; return null; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class
        {
            var result=new List<T>();
            foreach(Component value in components) if(value is T) result.Add(value as T);
            foreach(Transform child in transform.children) result.AddRange(child.gameObject.GetComponentsInChildren<T>(inactive));
            return result.ToArray();
        }
        public static GameObject FindGameObjectWithTag(string name) { return null; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public bool enabled=true;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T:class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T:class { var matches=gameObject.GetComponentsInChildren<T>(false); return matches.Length==0?null:matches[0]; }
        public T GetComponentInParent<T>() where T:class
        { for(Transform cursor=transform;cursor!=null;cursor=cursor.parent) { T match=cursor.gameObject.GetComponent<T>(); if(match!=null)return match; } return null; }
    }
    public class Renderer : Component { }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public static class Random { public static float value { get { return 0; } } public static int Range(int first,int last) { return first; } }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator
{
    public enum CellType { FLOOR,PIT,WALL }
    public class CellData { public CellType type; public bool fallingPrevented; }
    public class DungeonData
    {
        public readonly RoomHandler room=new RoomHandler();
        public bool CheckInBoundsAndValid(int horizontal,int vertical) { return horizontal>=0 && vertical>=0 && horizontal<100 && vertical<100; }
        public CellData this[int horizontal,int vertical] { get { return new CellData(); } }
    }
    public class Dungeon { public static bool IsGenerating; public readonly DungeonData data=new DungeonData(); public int BossMasteryTokenItemId=-1; }
    public class RoomHandler
    {
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        public readonly List<RoomHandler> connectedRooms=new List<RoomHandler>();
        public bool IsRegistered(IPlayerInteractable item) { return unassignedInteractableObjects.Contains(item); }
        public void RegisterInteractable(IPlayerInteractable item) { unassignedInteractableObjects.Add(item); }
    }
}
public interface IPlayerInteractable { }
public class tk2dSpriteAnimator { public void PlayForDuration(string clip,float time,string next) { } public bool IsPlaying(string clip) { return false; } }
public class tk2dBaseSprite : Component
{
    public Vector2 WorldCenter { get { return transform.position; } }
    public readonly tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
    public void UpdateZDepth() { }
}
public class PickupObject : Component
{
    public int PickupObjectId=38;
    public bool CanBeSold=true,IsBeingSold,IgnoredByRat,ClearIgnoredByRatFlagOnPickup;
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
    public void GetRidOfMinimapIcon() { }
}
public class Gun : PickupObject,IPlayerInteractable { public bool minimapIcon; public DebrisObject DropGun(float amount) { minimapIcon=true;return GetComponentInParent<DebrisObject>(); } public void RegisterMinimapIcon() { minimapIcon=true; } public new void GetRidOfMinimapIcon() { minimapIcon=false; } }
public class PassiveItem : PickupObject,IPlayerInteractable { }
public class PlayerItem : PickupObject,IPlayerInteractable { }
public class CurrencyPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class HealthPickup : PickupObject { }
public class GungeonEggItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
    public void Reinitialize() { }
    public bool ContainsPoint(Vector2 point,int mask,bool collideWithTriggers) { return point.x>=10 && point.x<14 && point.y>=10 && point.y<14; }
}
public partial class DebrisObject : Component
{
    public bool IsPickupObject=true,m_hasBeenTriggered=true,doesDecay,canRotate,isStatic;
    public bool Static { get { return isStatic; } }
    public float angularVelocity,inertialMass=1;
    public Vector3 m_currentPosition,m_velocity;
    public Action<DebrisObject> OnGrounded;
    public readonly SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public void ClearVelocity() { m_velocity=new Vector3(); }
    public void ForceReinitializePosition() { m_currentPosition=transform.position; m_currentPosition.z=0; }
    public void IntegrateAndLand()
    {
        transform.position+=m_velocity;
        isStatic=true; m_currentPosition=transform.position;
        if(OnGrounded!=null)OnGrounded(this);
    }
}
public class HealthHaver { public bool IsDead; }
public class PlayerController
{
    public bool IsGhost;
    public RoomHandler CurrentRoom;
    public readonly HealthHaver healthHaver=new HealthHaver();
    public void RemoveBrokenInteractable(IPlayerInteractable item) { }
}
public class GameManager
{
    public static GameManager Instance=new GameManager();
    public static bool HasInstance { get { return Instance!=null; } }
    public readonly Dungeon Dungeon=new Dungeon();
    public readonly PlayerController PrimaryPlayer=new PlayerController();
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers { get { return new[]{PrimaryPlayer}; } }
}
public class TalkDoerLite : Component,IPlayerInteractable { public string name="unused"; public readonly SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(); }
public static class StaticReferenceManager
{
    public static readonly List<DebrisObject> AllDebris=new List<DebrisObject>();
    public static readonly List<TalkDoerLite> AllNpcs=new List<TalkDoerLite>();
}
public static class BraveTime { public static float DeltaTime { get { return 0.25f; } } }
public static class AkSoundEngine { public static void PostEvent(string name,GameObject owner) { } }
public static class PickupObjectDatabase { public static PickupObject template; public static PickupObject GetById(int id) { return template; } }
public static class LootEngine
{
    public static PickupObject Create(GameObject source,Vector3 position)
    {
        GameObject root=new GameObject(); root.transform.position=position; var debris=root.Add<DebrisObject>();
        GameObject child=new GameObject(); child.transform.parent=root.transform; root.transform.children.Add(child.transform);
        PickupObject item=source.GetComponent<Gun>()!=null ? (PickupObject)child.Add<Gun>() : child.Add<PassiveItem>();
        child.Add<tk2dBaseSprite>(); child.Add<Renderer>(); child.Add<Renderer>().enabled=false;
        item.transform.position=position+new Vector3(0.5f,0.5f,0);
        StaticReferenceManager.AllDebris.Add(debris); return item;
    }
    public static DebrisObject SpawnItem(GameObject source,Vector3 position,Vector2 direction,float force,bool invalidUntilGrounded,bool doDefaultItemPoof,bool disableHeightBoost)
    { return Create(source,position).GetComponentInParent<DebrisObject>(); }
    public static void GivePrefabToPlayer(GameObject prefab,PlayerController player) { }
    public static void DoDefaultPurplePoof(Vector2 position) { }
}
public class SellCellController : Component { public void AttemptSellItem(PickupObject item) { } }
public partial class BabyDragunJailController : Component
{
    public RoomHandler m_room;
    public int m_itemsEaten,RequiredItems=4,ItemID;
    public bool m_currentlySellingAnItem;
    public readonly SpeculativeRigidbody SellRegionRigidbody=new SpeculativeRigidbody();
    public tk2dBaseSprite CagedBabyDragun;
    private readonly List<IEnumerator> routines=new List<IEnumerator>();
    public void StartCoroutine(IEnumerator routine) { if(routine.MoveNext())routines.Add(routine); }
    public IEnumerator EatCorpse(TalkDoerLite corpse) { yield break; }
    public void NativeUpdate() { Update(); }
    public void Drain() { for(int tick=0;tick<16;tick++)foreach(var routine in new List<IEnumerator>(routines))if(!routine.MoveNext())routines.Remove(routine); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private sealed class PickupState { public int pickupId=38; public byte kind=1,flags=1; public int ammo; public readonly List<int> extra=new List<int>(); }
        private sealed class Peer { public Guid participantId=Guid.NewGuid(); public int assignedSlot=1,lastDropOperation; public float lastRx; public RoomHandler room; public int handle; }
        private sealed class PickupOutcome { public PickupState state; public byte slot; public Guid winner; public byte[] packet; public readonly HashSet<Guid> beneficiaries=new HashSet<Guid>(); }
        private sealed class PickupWait { public float until; }
        private sealed class LocalDrop { public PickupObject pickup; }
        private sealed class PendingDrop { public LocalDrop escrow; }
        private sealed class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
        private class RewardPedestal { }
        private class RainbowLootGroup { }
        private bool IsClient,hosting=true,sessionStarted=true,spawningSharedPickup,localDowned,settlementPending,settlementFinalized,ClientRecoveryBlocked,CheckpointLocalBlocked,pickupOutcomeCapacityBlocked;
        private int mySlot=1,myFloor=1,hostFloorCounter=1,nextPickupNetId=1,definitions,removals,grants,receipts;
        private long pickupUnregisterIndexed,pickupUnregisterEntriesAvoided,pickupUnregisterFallbacks,pickupUnregisterEntriesScanned;
        private Guid participantId=Guid.NewGuid();
        private float pickupSnapshotTimer;
        private object hostCheckpointBarrier;
        private bool HeartStorageOn() { return false; }
        private const int MaxPeers=3,PickupSpawnCapacity=512;
        private const float PeerTimeout=30,PickupWaitTtl=12;
        private const byte MsgPickupDropAck=1,MsgPickupSpawn=2,MsgPickupRemove=3;
        private readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>(),remotePlayers=new Dictionary<int,Peer>(),participants=new Dictionary<int,Peer>();
        private readonly Dictionary<int,NetPickup> netPickupsById=new Dictionary<int,NetPickup>(),netPickupsByObject=new Dictionary<int,NetPickup>();
        private readonly Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
        private readonly Dictionary<int,LocalDrop> pendingLocalDrops=new Dictionary<int,LocalDrop>();
        private readonly Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
        private readonly Dictionary<Guid,DropReceiptWindow> dropReceiptWindows=new Dictionary<Guid,DropReceiptWindow>();
        private readonly Dictionary<ulong,int> heartStoragePaidDrops=new Dictionary<ulong,int>();
        private readonly Dictionary<PickupState,int> pickupAcquisitions=new Dictionary<PickupState,int>();
        private readonly HashSet<int> retiredPickupObjects=new HashSet<int>(),publishedPickupIds=new HashSet<int>(),completedPickupGrants=new HashSet<int>(),pickupDefinitionsLogged=new HashSet<int>();
        private readonly Dictionary<int,byte[]> pendingPickupSpawns=new Dictionary<int,byte[]>(),sellPickupRemovals=new Dictionary<int,byte[]>();
        private readonly Dictionary<int,PickupWait> pickupSpawnRetryAt=new Dictionary<int,PickupWait>();
        private readonly List<NetPickup> scratchPickupSnapshot=new List<NetPickup>();
        private readonly List<byte[]> sent=new List<byte[]>();
        private bool HasHostPickupCapacity() { return true; }
        private bool CanCreateEnemyDummies() { return true; }
        private static byte EquipmentKind(PickupObject item) { return item is Gun ? (byte)1 : (byte)2; }
        private void ApplyPickupState(PickupObject item,PickupState state,bool inventory) { }
        private static bool IsHeartStorageDrop(PickupState state) { return false; }
        private bool TryValidateHeartStorageDrop(Peer peer,PickupState state,out ulong source,out int netId) { source=0;netId=-1;return false; }
        private void LogBoth(string text) { }
        private static bool IsSecretRoom(RoomHandler room) { return false; }
        private static bool IsOpenedSecretRoom(RoomHandler room) { return false; }
        private void RecordClientSecretRoomSpawn(Vector2 position,int id) { }
        private void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 position,int id,PickupObject item) { }
        private static void DetachPickupInteraction(PickupObject item) { RoomHandler.unassignedInteractableObjects.Remove(item as IPlayerInteractable); }
        private void ResetCoinPickupLatch(CurrencyPickup coin) { }
        private NpcPersonalRewardSource NpcPersonalSource(PickupObject item) { return null; }
        private bool CanUseLocalNpc(PlayerController player) { return true; }
        private void NpcRewardPickupGate(PickupObject item,ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject item,PlayerController player,ref bool handled) { }
        private bool IsPendingPersonalLoot(PickupObject item) { return false; }
        private PickupState CapturePickupState(PickupObject item) { return new PickupState(); }
        private void RegisterPersonalWorldLoot(PickupObject item,PickupState state,bool reward) { throw new Exception("unexpected personal allocation"); }
        private bool CanCollectWorldConsumable(PickupObject item,PlayerController player) { return true; }
        private bool TryAcquireSharedPickup(PickupState state,PickupObject item,PlayerController player) { grants++;return true; }
        private void SendPickupClaim(NetPickup entry) { }
        private void EnsurePedestalView(NetPickup entry) { }
        private void RetirePedestalView(NetPickup entry) { }
        private void CommitNpcRewardPickup(PickupObject item) { }
        private void CommitRainbowChoice(NetPickup entry) { grants++; }
        private void DestroyGroundPickup(PickupObject item,string reason) { if(item!=null)UnityEngine.Object.Destroy(item.gameObject); }
        private Guid ParticipantForSlot(int slot) { return slot==0?participantId:peers[slot].participantId; }
        private void SendPickupOutcomePacket(byte[] packet,Peer peer) { removals++;sent.Add(packet); }
        private void SendWorldPacket(byte[] packet,int handle) { definitions++;sent.Add(packet); }
        private void SendRunPacket(byte[] packet,int handle) { receipts++; }
        private static byte[] BuildPickupControl(byte kind,int id) { return new byte[48]; }
        private static byte[] BuildPickupMessage(byte kind,int id,PickupState state,Vector2 position,Guid owner,byte slot)
        {
            byte[] packet=new byte[48]; packet[0]=kind;packet[1]=slot;
            Array.Copy(BitConverter.GetBytes(id),0,packet,8,4);Array.Copy(BitConverter.GetBytes(position.x),0,packet,12,4);
            Array.Copy(BitConverter.GetBytes(position.y),0,packet,16,4);Array.Copy(owner.ToByteArray(),0,packet,24,16);return packet;
        }
        private static PickupState ReadPickupMessage(byte[] packet,out int id,out Vector2 position)
        { id=BitConverter.ToInt32(packet,8);position=new Vector2(BitConverter.ToSingle(packet,12),BitConverter.ToSingle(packet,16));return new PickupState(); }
        private static Guid ReadParticipantId(byte[] packet,int offset) { byte[] bytes=new byte[16];Array.Copy(packet,offset,bytes,0,16);return new Guid(bytes); }
        private static bool IsNetworkGhost(PlayerController player) { return false; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
        private static int checks,failures;
        private static void Check(bool condition,string name) { checks++;Console.WriteLine((condition?"PASS ":"FAIL ")+name);if(!condition)failures++; }
        private static bool At(NetPickup entry,float horizontal,float vertical) { return (((Vector2)entry.pickup.transform.position)-new Vector2(horizontal,vertical)).sqrMagnitude<0.0001f; }
        private static EtgMultiplayerPlugin Host()
        {
            StaticReferenceManager.AllDebris.Clear();RoomHandler.unassignedInteractableObjects.Clear();
            GameManager.Instance=new GameManager();var plugin=Instance=new EtgMultiplayerPlugin();
            for(int slot=1;slot<=2;slot++){var peer=new Peer{assignedSlot=slot,handle=slot,room=GameManager.Instance.Dungeon.data.room};plugin.peers.Add(slot,peer);plugin.remotePlayers.Add(slot,peer);}
            GameObject prefab=new GameObject();PickupObjectDatabase.template=prefab.Add<Gun>();return plugin;
        }
        private NetPickup Drop(int operation,Vector2 position)
        {
            byte[] packet=BuildPickupMessage(0,operation,new PickupState(),position,peers[1].participantId,1);
            Array.Copy(BitConverter.GetBytes((ushort)1),0,packet,5,2);HandlePickupDrop(packet,1);return netPickupsById[operation];
        }
        private static BabyDragunJailController Jail()
        {
            var jail=new GameObject().Add<BabyDragunJailController>();jail.m_room=GameManager.Instance.Dungeon.data.room;
            jail.CagedBabyDragun=new GameObject().Add<tk2dBaseSprite>();jail.CagedBabyDragun.transform.position=new Vector3(12,12,0);return jail;
        }
        public static int Main()
        {
            var host=Host();var item=host.Drop(1,new Vector2(8,11));
            Check(item.debris.gameObject.activeInHierarchy,"remote drop stays active on host");
            Check(!item.pickup.GetComponent<Renderer>().enabled,"non-owner renderer remains hidden");
            Check(!host.FilterEquipmentPickup(item.pickup,GameManager.Instance.PrimaryPlayer) && host.grants==0,"non-owner cannot collect active physical copy");
            Check(item.owner==host.peers[1].participantId && host.definitions==1,"private drop definition reaches its owner only");
            item.debris.transform.position+=new Vector3(0.5f,0.5f,0);host.Snapshot(0.75f);
            Check(item.position.x==8 && item.position.y==11,"snapshot preserves birth target before landing");
            item.debris.IntegrateAndLand();Check(At(item,8,11) && !item.pendingGroundAlignment,"first landing retains normal alignment");
            Exploder.DoRadialPush(item.debris.transform.position-new Vector3(1,0,0),3,10);item.debris.IntegrateAndLand();
            float moved=item.pickup.transform.position.x;
            Check(moved>10 && item.position.x==moved,"repeat ground preserves host movement");
            item.debris.ClearVelocity();item.debris.IntegrateAndLand();Check(item.pickup.transform.position.x==moved,"duplicate ground callback preserves settled position");
            host.sent.Clear();host.Snapshot(0.75f);Check(host.sent.Count==1 && BitConverter.ToSingle(host.sent[0],12)==moved,"0.75s snapshot publishes pushed position to owner");
            var client=Instance=new EtgMultiplayerPlugin{IsClient=true,participantId=host.peers[1].participantId};
            var replica=client.CreateOwnedSharedPickup(1,new PickupState(),new Vector2(8,11),client.participantId);replica.debris.IntegrateAndLand();
            client.HandlePickupSpawn(host.sent[0]);Check(replica.position.x==moved && replica.pickup.transform.position.x==moved,"owner snapshot follows host physical position");
            var observer=new EtgMultiplayerPlugin{IsClient=true,participantId=host.peers[2].participantId};observer.HandlePickupSpawn(host.sent[0]);
            Check(observer.pendingPickupSpawns.Count==0,"other client does not materialize private drop");
            var jail=Jail();Check(!BabyDragunJailUpdatePrefix(jail),"client cannot run native feeding scan");
            Instance=host;StaticReferenceManager.AllDebris.Remove(replica.debris);
            if(BabyDragunJailUpdatePrefix(jail))jail.NativeUpdate();jail.Drain();
            Check(jail.m_itemsEaten==1 && !item.pickup,"native remote-only feeding consumes once");
            host.Snapshot(0.75f);PickupOutcome consumed;Check(host.pickupOutcomes.TryGetValue(1,out consumed) && consumed.slot==255 && host.grants==0,"native consumption keeps terminal winner 255");
            int removed=host.removals;host.Snapshot(0.75f);Check(removed==2 && host.removals==removed && !host.netPickupsById.ContainsKey(1),"consumed pickup retires once for both clients");
            host=Host();item=host.Drop(1,new Vector2(8,11));item.debris.IntegrateAndLand();
            Exploder.DoRadialPush(item.debris.transform.position-new Vector3(1,0,0),3,10);item.debris.IntegrateAndLand();moved=item.pickup.transform.position.x;
            host.ShowPublishedPickup(item);var renderers=item.pickup.gameObject.GetComponentsInChildren<Renderer>(true);
            Check(renderers[0].enabled && !renderers[1].enabled && item.owner==Guid.Empty && item.pickup.transform.position.x==moved,"explicit sharing restores only hidden renderers");
            var privateReward=host.CreateOwnedSharedPickup(4,new PickupState{flags=0},new Vector2(11,11),host.peers[1].participantId);
            Check(!privateReward.debris.gameObject.activeInHierarchy && privateReward.hiddenDropRenderers==null,"private reward keeps its inactive host copy");
            var personal=host.CreateOwnedSharedPickup(5,new PickupState(),new Vector2(4,4),host.participantId);personal.debris.IntegrateAndLand();
            Exploder.DoRadialPush(personal.debris.transform.position-new Vector3(1,0,0),3,10);personal.debris.IntegrateAndLand();Check(personal.pickup.transform.position.x>4,"ordinary host pickup remains pushable outside serpent room");
            host=Host();item=host.Drop(1,new Vector2(11,11));item.debris.IntegrateAndLand();GameManager.Instance.PrimaryPlayer.CurrentRoom=GameManager.Instance.Dungeon.data.room;jail=Jail();
            if(BabyDragunJailUpdatePrefix(jail))jail.NativeUpdate();jail.Drain();Check(jail.m_itemsEaten==1,"native feeding also works with local host present");
            Console.WriteLine("SERPENT checks="+checks+" failures="+failures+" nativeUnityExecution=false");return failures==0?0:1;
        }
    }
}
