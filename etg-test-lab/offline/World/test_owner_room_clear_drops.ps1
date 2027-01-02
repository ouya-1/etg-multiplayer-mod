#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $root 'src')
$units = @(
    Join-Path $PSScriptRoot 'BottlePickupTests.cs'
    Join-Path $PSScriptRoot 'OwnerGeneratedLootTests.cs'
    Join-Path $PSScriptRoot 'GrappleKeyShopTests.cs'
    Source-File 'PickupWire.cs'
    foreach ($unit in 'PickupGrantAndIdentityCore','SharedPickupSpawnScopeCore','SharedKeysCore','PersonalLootDedupRules','RecoveryPickupState','PickupOutcomeCapacityGateCore') {
        Get-T3Path $unit
    }
)
$source = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayerMod;
using Vector3 = EtgMultiplayer.Vector2;
using BottleContents = EtgMultiplayer.EmptyBottleItem.EmptyBottleContents;
namespace EtgMultiplayer {
'@
$source += Get-T3Members Protocol 'WireProtocol WireEnvelope EnvelopeCodec' ''
$source += Get-T3Members SharedKeys 'SharedKeySettlement SharedKeyBottleBook' ''
$source += 'static class PickupSharingService {' + (Get-T3Members Sharing 'PickupShareRadius WithinRadius Port Authorize Commit' PickupSharingService) + '}'
$source += @'
public class RunDifficultyRules { public int EvaluateRewardTier() { return 0; } }
static class DoorLockWire { public const byte MsgDoorLockRequest = 160, MsgDoorLockState = 161; }
public class RoomHandler {
    public enum ActiveEnemyType { All }
    internal List<AIActor> enemies = new List<AIActor>();
    internal List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return enemies; }
    public bool closed, IsWinchesterArcadeRoom;
    public int distanceFromEntrance;
    public List<RoomHandler> connectedRooms = new List<RoomHandler>();
    public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    public PrototypeDungeonRoom.RoomBossSubCategory PrototypeRoomBossSubcategory;
    public IntVector2 basePosition;
    public RoomHandler area { get { return this; } }
    internal static List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
}
public struct IntVector2 { public int x, y; public IntVector2(int left,int top) { x=left; y=top; } }
public struct Vector2 {
    public static Vector2 operator -(Vector2 left,Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); }
    public float sqrMagnitude { get { return x*x+y*y; } }
    public float x, y;
    public Vector2(float horizontal,float vertical) { x=horizontal; y=vertical; }
    public static Vector2 zero { get { return new Vector2(); } }
    internal RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.RoomAt(x); }
}
public class PrototypeDungeonRoom {
    public enum RoomCategory { NORMAL, BOSS }
    public enum RoomBossSubCategory { NONE, FLOOR_BOSS }
}
class TalkDoerLite { internal string name; internal RoomHandler ParentRoom; }
class DungeonData {
    public RoomHandler Entrance { get { return first; } }
    public RoomHandler first = new RoomHandler(), next = new RoomHandler { basePosition = new IntVector2 { x=20 } };
    public RoomHandler RoomAt(float horizontal) { return horizontal < 20 ? first : next; }
    public bool CheckInBoundsAndValid(int horizontal,int vertical) { return horizontal > 0 && vertical > 0; }
    public Cell this[int horizontal,int vertical] { get { return new Cell(); } }
}
enum CellType { FLOOR, PIT }
class Cell { public CellType type; public bool fallingPrevented; }
class GameManager {
    public static GameManager Instance = new GameManager();
    public static bool HasInstance = true;
    public GameManager Dungeon { get { return this; } }
    public DungeonData data = new DungeonData();
    public bool IsFoyer, IsLoadingLevel;
    public int BossMasteryTokenItemId = -1;
    public PlayerController PrimaryPlayer = new PlayerController();
}
static class Time { public static float unscaledTime; }
static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } public static float Max(float left,float right) { return Math.Max(left,right); } }
static class ArkController { public static bool IsResettingPlayers; }
enum PlayableCharacters { Pilot, Eevee }
public class PlayerController {
    internal PlayableCharacters characterIdentity;
    internal List<int> startingPassiveItemIds = new List<int>();
    public bool IsCapableOfStealing;
    public Vector2 CenterPosition;
    public RoomHandler CurrentRoom=new RoomHandler();
    internal HeartDispenser dispenser;
    internal object GetLastInteractable() { return dispenser; }
    internal List<PlayerItem> activeItems=new List<PlayerItem>();
    internal List<PassiveItem> passiveItems=new List<PassiveItem>();
    public bool IsGhost, IsDead, HasGottenKeyThisRun;
    public PlayerController healthHaver { get { return this; } }
}
public class SpeculativeRigidbody { public PlayerController player; public T GetComponent<T>() where T:class { return player as T; } }
public class Transform { public Vector2 position; public Transform parent; }
public class GameObject {
    public bool activeInHierarchy { get { return active; } }
    public PickupObject pickup;
    public bool active = true;
    public T GetComponent<T>() where T:class { return pickup as T; }
    public T[] GetComponentsInChildren<T>(bool inactive) { return new T[0]; }
    public void SetActive(bool enabled) { active=enabled; }
    public static GameObject FindGameObjectWithTag(string tag) { SellCellController.lookups++; return null; }
}
class SellCellController { public static int lookups; public void AttemptSellItem(PickupObject item) { throw new Exception("sale"); } }
class Renderer { public bool enabled; }
class RewardPedestal {
    public PickupObject contents;
    public void DoMimicTransformation(PickupObject item) { throw new Exception("clear drop cannot spawn a pedestal mimic"); }
}
class RainbowLootGroup {}
interface IPlayerInteractable {}
public class DebrisObject {
    public bool PreventAbsorption, PreventFallingInPits, ForceUpdateIfDisabled, enabled;
    public bool IsPickupObject=true;
    public Transform transform { get { return gameObject.pickup.transform; } }
    public T GetComponent<T>() where T:class { return gameObject.GetComponent<T>(); }
    public GameObject gameObject;
    public bool Static;
    public Action OnGrounded;
    public T GetComponentInChildren<T>() where T:class { return gameObject.GetComponent<T>(); }
}
public class PickupObject {
    internal ShovelGunModifier shovel;
    internal T GetComponent<T>() where T:class { return shovel as T; }
    internal tk2dBaseSprite sprite;
    public bool PreventSaveSerialization;
    public virtual void Pickup(PlayerController player) { player.activeItems.Add((PlayerItem)this); }
    internal T GetComponentInParent<T>() where T:class { return new DebrisObject { gameObject=gameObject } as T; }
    public int PickupObjectId;
    public bool IsBeingSold, HasBeenStatProcessed, HasProcessedStatMods, IgnoredByRat, ClearIgnoredByRatFlagOnPickup, CanBeSold, enabled;
    public Transform transform = new Transform();
    public GameObject gameObject;
    public PickupObject() { gameObject = new GameObject { pickup=this }; }
    public int GetInstanceID() { return GetHashCode(); }
    public virtual void MidGameSerialize(List<object> values) {}
    public virtual void MidGameDeserialize(List<object> values) {}
}
class KeyBulletPickup : PickupObject {
    public int numberKeyBullets = 1, attempts, nativeGrants;
    public bool IsRatKey, latched;
    public void Contact(PlayerController player,bool patched) {
        if (patched && !EtgMultiplayerPlugin.WorldConsumableCollisionPrefix(this,new SpeculativeRigidbody { player=player })) return;
        if (latched || player == null) return;
        latched = true;
        attempts++;
        if (EtgMultiplayerPlugin.EquipmentPickupPrefix(this,player)) nativeGrants++;
    }
}
class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
class AmmoPickup : PickupObject { public enum AmmoPickupMode { FULL_AMMO, SPREAD_AMMO } public AmmoPickupMode mode; }
class CurrencyPickup : PickupObject { public bool IsMetaCurrency; public int currencyValue; }
class SilencerItem : PickupObject {}
class FragileGunItemPiece : PickupObject {}
class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public class PlayerStats { public enum StatType { Curse } }
public class StatModifier {
    public enum ModifyMethod { ADDITIVE }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
}
class PassiveItem : PickupObject { public bool picked; public StatModifier[] passiveStatModifiers; }
class CompanionItem : PassiveItem { public string CompanionGuid; }
class SpawnItemOnRoomClearItem : PassiveItem { public int spawnItemId; }
class EstusFlaskItem : PlayerItem {
    public int numDrinksPerFloor = 2, m_remainingDrinksThisFloor;
    public int RemainingDrinks { get { return m_remainingDrinksThisFloor; } }
    public string HasDrinkSprite, NoDrinkSprite;
}
class MetronomeItem : PassiveItem {}
class PlatinumBulletsItem : PassiveItem {}
public class PlayerItem : PickupObject { public bool picked,ForceAsExtant; public PlayerController LastOwner; public float CurrentTimeCooldown, CurrentDamageCooldown; public int CurrentRoomCooldown, numberOfUses; public StatModifier[] passiveStatModifiers; }
class Gun : PickupObject {
    public PlayerController CurrentOwner;
    public int ClipCapacity; public bool CanBeDropped;
    public StatModifier[] passiveStatModifiers;
    public int ammo, ClipShotsRemaining;
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, IsMinusOneGun;
    public List<int> DuctTapeMergedGunIDs;
    public DebrisObject DropGun(float force) { throw new Exception("unexpected gun"); }
    public void GetRidOfMinimapIcon() {}
}
static class UnityEngine { public static class Object {
    public static GameObject Instantiate(GameObject item,Vector2 position,object rotation) {
        if (!(item.pickup is EmptyBottleItem)) throw new Exception("not bottle");
        return new EmptyBottleItem { PickupObjectId=item.pickup.PickupObjectId }.gameObject;
    }
    public static void Destroy(GameObject item) { item.SetActive(false); }
} }
static class Quaternion { public static object identity; }
static class PickupObjectDatabase {
    public static bool HasInstance = true;
    public static readonly Dictionary<int,PickupObject> items = new Dictionary<int,PickupObject>();
    public static PickupObject GetById(int id) { PickupObject item; return items.TryGetValue(id,out item) ? item : null; }
}
class WeightedGameObject { public float weight; public GameObject gameObject; }
class DogItemFindBehavior {
    public DogItemFindBehavior ItemFindLootTable { get { return this; } }
    public List<WeightedGameObject> items = new List<WeightedGameObject>();
    public List<WeightedGameObject> GetCompiledRawItems() { return items; }
}
class AIActor {
    public DogItemFindBehavior behaviorSpeculator = new DogItemFindBehavior();
    public AIActor encounterTrackable, journalData;
    public string PrimaryDisplayName;
}
static class EnemyDatabase { public static AIActor dog = new AIActor(); public static AIActor GetOrLoadByGuid(string guid) { return guid == "dog" ? dog : null; } }
static class EnemyFormReplication { public static T FindBehavior<T>(object behavior) where T:class { return behavior as T; } }
static class LootEngine {
    public static int calls, birthContacts;
    public static DebrisObject SpawnItem(GameObject item, Vector2 position, Vector2 direction, float force,
        bool invalidUntilGrounded,bool doDefaultItemPoof,bool disableHeightBoost) {
        calls++;
        PickupObject copy = (PickupObject)Activator.CreateInstance(item.pickup.GetType());
        copy.PickupObjectId = item.pickup.PickupObjectId;
        if (copy is HealthPickup) ((HealthPickup)copy).healAmount=((HealthPickup)item.pickup).healAmount;
        if (copy is AmmoPickup) ((AmmoPickup)copy).mode=((AmmoPickup)item.pickup).mode;
        copy.transform.position = position;
        KeyBulletPickup key = copy as KeyBulletPickup;
        if (key != null && !invalidUntilGrounded) {
            birthContacts++;
            key.Contact(GameManager.Instance.PrimaryPlayer,true);
            if (key.latched) throw new Exception("native latch during replica spawn");
        }
        return new DebrisObject { gameObject=copy.gameObject };
    }
}
static class MetaCoinRules { public static bool ShouldBlockMetaCollision(bool player,bool local,bool foyer,bool loading,bool pending) { return false; } }
class CurrencyState {
    public HashSet<int> rejectedCoinObjects = new HashSet<int>();
    public CurrencyState coinIncomeProgress { get { return this; } }
    public void RecordMetaGhostTouch() {}
}
class CompatPickupWireMap {
    public const int FirstExternal = 824;
    public const byte GroundExternalIdFlag = 128, GroundExternalGunLinkFlag = 64;
    public ulong CatalogStamp = 123;
    public int ToWirePickupId(int id,bool gun=false) { return id; }
    public int FromWirePickupId(int id,bool gun=false) { return id; }
}
struct PeerHandle {}
class Peer { public int assignedSlot=1,lastDropOperation,loadedFloor=1,remoteGunId; public Guid participantId; public uint originBinding=11;
    public PeerHandle handle; public float lastRx; public bool contentVerified=true,recoveryRequired; }
public partial class EtgMultiplayerPlugin {
'@
$source += Get-T3Members WorldLoot 'WorldLootSpawnPostfix OwnerRoomClear recentOwnerClears ClientWorldRewardGuard RecordRoomClearOwners CompanionClearDrop PassiveClearDrop
    CaptureDogRoomClear RunDogRoomClear EnvironmentRoomClearDrop incomingRoomClear HandleRoomClearDrop
    OwnerRoomClearDrop pendingRoomClearDrops SpawnOwnerRoomClearDrop RetryOwnerRoomClearDrops ResolveOwnerRoomClearDrop
    MatchesRoomClearReward IsNetworkGroundPickup WorldConsumableCollisionPrefix'
$source += Get-T3Members WorldLoot 'ShovelDrop BottleReturn DispenserReturn NpcPersonalKeyDrop diggingGun throwingBottle dispenserBottles DigBudget digBudgets
    OwnerDigPostfix ObserveDig BottleThrowPrefix BottleThrowFinalizer RegisterGeneratedLoot ResolveGeneratedLoot QueueOwnerLootDrop'
$source += Get-T3Members NpcPersonalRewards 'CaptureNpcPersonalGroundState RestoreNpcPersonalGroundKey HasNpcPersonalKeySource'
$source += Get-T3Members SharedKeys 'SharedKeySnapshot DispenserBottlePostfix'
$source += Get-T3Members Rooms 'NetworkRoom NetworkRoomKey observedPlayerRooms networkRooms remoteEntryDoorRevisions RoomCombatPending TimedWavePending notifyingRoomClear'
$source += Get-T3Members Environment 'MsgEnvironmentState EnvironmentPacketSize'
$entry = Get-T3Member EnvironmentRequests HandleEnvironmentRequest
$source += 'void ReceiveEnvironment(byte[] packet, Peer connection) {'
$source += Get-T3Statements $entry 'if:packet == null || packet.Length < EnvironmentPacketSize || packet[7] != ProtocolRevision || packet.Length != EnvironmentPacketSize && packet[25] != RatTrapdoorWire.EnvironmentKind' 'if:packet[25] == EnvironmentRoomClearDrop'
$source += 'throw new Exception("wrong environment kind"); } static class RatTrapdoorWire { public const byte EnvironmentKind=19; }'
$source += Get-T3Member Reconnect ClientRecoveryBlocked
$source += Get-T3Members Pickups 'paradoxStartingPassive PickupStartingPassive
    MsgPickupDrop MsgPickupDropAck MsgPickupSpawn MsgPickupRemove MsgPickupClaim MsgPickupReject
    PickupHeaderSize PickupSpawnLength PickupRetryInterval PickupWaitTtl PickupSpawnRetryLimit PickupSpawnCapacity
    PickupDropJournalCapacity DropReceiptWindowSize DropReceiptPeerCapacity PickupRetractResendInterval
    SharedKeyChimeClaim RememberSharedKeyChimeClaim NetPickup LocalDrop PendingDrop PickupOutcome DropReceiptWindow PickupWait
    netPickupsById netPickupsByObject pendingLocalDrops pendingDrops dropReceiptWindows pendingPickupSpawns pickupSpawnRetryAt
    PickupsLocalState pickupsLocalState pickupDefinitionsLogged pickupSpawnFailuresLogged pickupSpawnCursor pickupOutcomes
    completedPickupGrants retiredPickupObjects pickupGrantAndIdentity nextDropId spawningSharedPickup applyingPickupGrant
    CanAdmitLocalPickupDrop PickupWireBytes BuildPickupMessage ReadPickupMessage IsCompletePickupStatePacket BuildPickupControl
    HandlePickupDrop SendPickupDropReceipt HandlePickupDropAck HandlePickupSpawn DrainPendingPickupSpawns CreateOwnedSharedPickup
    TrackPickup EquipmentPickupPrefix FilterEquipmentPickup ClaimNpcPersonalKey CompleteNpcPersonalKey SendPickupClaim HandlePickupClaim HandlePickupReject CommitHostPickup'
$source += Get-T3Members PickupState 'MaxPickupStateBytes PickupStateMinimum PickupState EquipmentKind WasPlayerEquipment EquipmentModifiers AppendedCurse CapturePickupState
    CapturePickupStateCore PickupStateEncodedSize TryMetronomeLayout TryMetronomeGun EncodePickupStateCore DecodePickupStateCore'
$source += Get-T3Members SharedKeys 'IsOrdinarySharedKey OrdinarySharedKey CreditSharedKeyPickup NoteSharedKeyCollected'
$source += Get-T3Members Pickups 'RetireBottlePickup RecordHostPickupOutcome pickupOutcomeCapacityGate UnregisterPickup RegisterOwnedHostPickup'
$source += Get-T3Members PickupState 'EncodePickupState ApplyPickupState pickupStateReplay PickupStateReplayScopeCore'
$source += Get-T3Members RecoveryState 'RecoveryEquipment CaptureRecoveryEquipment WriteRecoveryEquipment ReadRecoveryEquipment
    CreateRecoveryItem MountRecoveryItem DeserializeRecoveryItem RecoveryItemMounted RequireRecovery EncodeRecoveryPickupState DecodeRecoveryPickupState'
$source += Get-T3Members HostCheckpointState 'SharedKeyCheckpointMagic WriteSharedKeyCheckpoint ReadSharedKeyCheckpoint ReadCheckpointBool ReadCheckpointBytes' HostCheckpointCodecAndState
$source += Get-T3Members SharedKeys 'SharedKeyBottleDrinkPrefix SharedKeyBottleCopyPostfix ExportSharedKeyCheckpoint ImportSharedKeyCheckpoint'
$source += Get-T3Members SharedKeys 'SharedKeyShopHooks SharedKeyStealing SharedKeyStock SharedKeyStockGen DescribeSharedKeyOrder
    sharedKeyReplaying VerifySharedKeyStock CreditSharedKeyShop SettleSharedKeys ReserveSharedKeys'
$source += Get-T3Members SharedKeys 'GroundBottleContents SharedKeyBottleFillPrefix BottleOrderPending CompleteBottleOrder SharedKeyOrder SharedKeyTransactionIdCore
    sharedKeyTransactionIds QueueSharedKeyOrder sharedKeyOrders TryHandleSharedKeyPacketFromClient TryHandleSharedKeyPacketFromHost
    SharedKeyLease sharedKeyLeases SharedKeyPaid SharedKeyCheckStock SharedKeyAvailability SharedKeyShelf TickSharedKeys'
$source += Get-T3Members HeartStorageDrops 'HeartStorageDropSource IsHeartStorageDrop'
$source += Get-T3Members HeartStorage 'CurrentHeartOrDropReceipt HeartDepositDecision'
$source += Get-T3Members World 'WrapWithScope WrapRunPacket SendRunPacket'
$source += Get-T3Members Identity 'ReadParticipantId' ParticipantIdentityFlow
$source += Get-T3Members PacketEconomy IsPickupState PacketEconomy
$source += @'
    static EtgMultiplayerPlugin Instance;
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = WireProtocol.Revision;
    const int MaxPeers=3, NpcJailKeyId=392;
    static FieldInfo PlatinumProgress { get { throw new NotSupportedException(); } }
    static MethodInfo PlatinumRebuild { get { throw new NotSupportedException(); } }
    static readonly FieldInfo PassivePickedThisRun = typeof(PassiveItem).GetField("picked"), ActivePickedThisRun = typeof(PlayerItem).GetField("picked"), KeyPickedUpField = typeof(KeyBulletPickup).GetField("latched");
    readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    readonly HashSet<int> publishedPickupIds = new HashSet<int>();
    readonly Dictionary<int,int> sellPickupRemovals = new Dictionary<int,int>();
    readonly List<int> pendingHeartStorageDropSpawns = new List<int>();
    readonly Dictionary<PickupState,int> pickupAcquisitions = new Dictionary<PickupState,int>();
    readonly SharedKeyLedger sharedKeyLedger = new SharedKeyLedger();
    readonly CurrencyState currencyState = new CurrencyState();
    readonly PeerHandle manualPeer = new PeerHandle();
    static readonly Guid wireSessionId = Guid.NewGuid();
    Guid participantId = Guid.NewGuid();
    uint sessionEpoch=8, localOriginBinding=11, currentEnvelopeBinding=11;
    bool clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, recoveryRuntimeEnabled=true;
    float sinceLastRx;
    bool sessionStarted=true, hosting, IsClient, CheckpointLocalBlocked, verboseLogs,
        pendingStartSeen, localDowned, settlementPending, settlementFinalized;
    byte mySlot=1;
    int myFloor=1,hostFloorCounter=1,pickupOutcomeScene,directPrefabGrantDepth,dropAckKeptLocal;
    float followLoadTimer=-1;
    object hostCheckpointBarrier, clientLoadingFloor;
    enum ClientGameplayReadiness { Ready, Waiting }
    ClientGameplayReadiness clientGameplayReadiness;
    class NpcPersonalRewardSource { public Guid owner; public PlayerController player; public int keyOperation; }
    static readonly Dictionary<PickupObject,NpcPersonalRewardSource> personalSources = new Dictionary<PickupObject,NpcPersonalRewardSource>();
    bool recoveryWritable=true;
    bool PersistClientRecovery() { recoveryWrites++; return recoveryWritable; }
    bool ready=true;
    string held="300";
    int sends, publications, credits, nativePickups;
    byte[] sent, definition, claim;
    void CollectPersonalSlotOwnedIds(int slot,HashSet<int> target) { if (slot==1) PersonalLootDedupRules.ParseEquipmentIds(held,target); }
    Guid ParticipantForSlot(int slot) { return slot==0 ? participantId : peers[manualPeer].participantId; }
    bool IsNetworkRoomAuthoritativelyCleared(RoomHandler room) { return room != null && !room.closed; }
    static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    static byte[] BuildPacket(byte type,byte slot,Vector2 position) {
        byte[] packet = new byte[WireProtocol.BasePacketSize];
        PickupWireBytes.Write(packet,0,unchecked((int)Magic)); packet[4]=type; packet[5]=slot; packet[7]=ProtocolRevision;
        return packet;
    }
    static void Check(bool condition,string label) { if (!condition) throw new Exception(label); }
    void LogBoth(string message) { if (message.StartsWith("Pickup arbitration failed")) throw new Exception(message); }
    void EnsureWireSession() {}
    uint LocalOriginBinding() { return localOriginBinding; }
    void SendTo(byte[] packet,PeerHandle target) {
        WireEnvelope envelope; string reason;
        Check(EnvelopeCodec.TryRead(packet,packet.Length,out envelope,out reason),"envelope "+reason);
        Check(envelope.Scope==WireProtocol.ScopeRun && envelope.OriginBindingId==11 && envelope.SessionEpoch==8 && envelope.WireSessionId==wireSessionId,"run binding");
        sent=new byte[envelope.InnerLength]; Array.Copy(packet,envelope.InnerOffset,sent,0,sent.Length); sends++;
        if (sent[4]==MsgPickupDrop) Check(IsPickupState(sent,0,sent.Length,MsgPickupDrop) && IsCompletePickupStatePacket(sent),"packet admission");
    }
    void SendWorldPacket(byte[] packet,PeerHandle target) {
        if(packet[4]==MsgEnvironmentState) { sent=packet; sends++; }
        else claim=packet;
    }
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer peer) { return false; }
    bool HeartStorageOn() { return paidHearts.Count>0; }
    Dictionary<uint,int> HeartLedger(Peer peer,uint binding) { return binding==peer.originBinding ? paidHearts : null; }
    bool CanCreateEnemyDummies() { return ready; }
    bool HasHostPickupCapacity(bool replacing=false) { return true; }
    void DetachPickupInteraction(PickupObject item) {}
    bool LocalGameReclaimed(PickupObject item) { return false; }
    void SendPickupRetract(int net,int operation) { throw new Exception("retract"); }
    int recoveryWrites;
    void MarkClientRecoveryDirty() { recoveryWrites++; }
    void DestroyGroundPickup(PickupObject item,string reason,DebrisObject debris=null) {
        retiredPickupObjects.Add(item.GetInstanceID());
        item.gameObject.SetActive(false);
    }
    void AlignSharedPickup(NetPickup entry) {}
    bool IsSecretRoom(RoomHandler room) { return false; }
    void RecordClientSecretRoomSpawn(Vector2 position,int id) {}
    void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 position,int id,PickupObject pickup) {}
    bool ShouldAllowHostRatTheft(NetPickup entry) { return false; }
    void MarkFloorLootSummaryDirty() {}
    void PublishPickupDefinition(NetPickup entry) {
        publications++;
        definition=BuildPickupMessage(MsgPickupSpawn,entry.netId,entry.state,entry.position,entry.owner,0);
        Check(IsPickupState(definition,0,definition.Length,MsgPickupSpawn),"spawn shape");
    }
    void ShowPublishedPickup(NetPickup entry) { throw new Exception("republication"); }
    NetPickup CreatePedestalPickup(int id,PickupState state,Vector2 position,Guid owner,byte variant,object pedestal) { throw new Exception(); }
    bool ContainsAnnouncedCoin(int id) { return false; }
    static bool IsOpenedSecretRoom(RoomHandler room) { return false; }
    static NpcPersonalRewardSource NpcPersonalSource(PickupObject item) {
        NpcPersonalRewardSource source;
        personalSources.TryGetValue(item, out source);
        return source;
    }
    bool CanUseLocalNpc(PlayerController player) { return player == GameManager.Instance.PrimaryPlayer && !player.IsDead; }
    void NpcRewardPickupGate(PickupObject item,ref bool blocked) {}
    void FilterAuthorizedNpcPickup(PickupObject item,PlayerController player,ref bool handled) {}
    void AuthorizeNpcNestedPickup(PickupObject item,PlayerController player,ref bool admitted) {}
    bool RecordNpcPickupDecision(PickupObject item,bool allowed) { return allowed; }
    void ResetCoinPickupLatch(CurrencyPickup item) {}
    void ReclaimUnsentDrop(int operation,PendingDrop drop,PlayerController player) { throw new Exception(); }
    bool IsPendingPersonalLoot(PickupObject item) { return false; }
    void LogPickupStateBlockThrottled(PickupObject item) { throw new Exception(); }
    void RegisterPersonalWorldLoot(PickupObject item,PickupState state,bool boss) { throw new Exception("unexpected local adoption"); }
    bool CanCollectWorldConsumable(PickupObject item,PlayerController player) { return true; }
    bool TryAcquireSharedPickup(PickupState state,PickupObject item,PlayerController player) { nativePickups++; return true; }
    void TracePedestalClaim(int slot,NetPickup entry,string action) {}
    bool inReach=true;
    bool ClaimIsInReach(int slot,NetPickup entry) { return inReach; }
    void SendPickupOutcomePacket(byte[] packet,Peer connection) {}
    bool SharedKeyHostReady() { return hosting && ready; }
    void BroadcastSharedKeySnapshot() { credits++; }
    void NotifyHostPickupClaimedForRatTheft(NetPickup entry,byte slot) {}
    void ApplySpreadAmmoTeammateShare() {}
    void CommitNpcRewardPickup(PickupObject item) {}
    void PlaySharedGroundKeyPickupChime() {}
    void BroadcastPickupOutcome(PickupOutcome outcome) {}
    void CommitRainbowChoice(NetPickup entry) {}
    static PickupObject Add(PickupObject item,int id) {
        item.PickupObjectId=id; PickupObjectDatabase.items.Add(id,item); return item;
    }
    static readonly Vector2 origin = new Vector2(6,7);
    DebrisObject Drop(PickupObject item,int tag) {
        Instance=this;
        networkRooms.TryGetValue(0,out notifyingRoomClear);
        try { return SpawnOwnerRoomClearDrop(item.gameObject,origin,Vector2.zero,1f,true,false,false,tag); }
        finally { notifyingRoomClear=null; }
    }
    IEnumerator DogDelay(PickupObject item) {
        yield return null;
        SpawnOwnerRoomClearDrop(item.gameObject,origin,Vector2.zero,1f,true,false,false,CompanionClearDrop);
    }
    void Receive(byte[] packet) {
        Instance=this;
        if (packet[4]==MsgEnvironmentState) ReceiveEnvironment(packet,peers[manualPeer]);
        else HandlePickupDrop(packet,manualPeer);
    }
    void Clear(RoomHandler room,EtgMultiplayerPlugin client, byte stamp, uint sequence) {
        Instance=this;
        observedPlayerRooms[1]=room;
        RecordRoomClearOwners(room,stamp,sequence);
        client.networkRooms[0]=new NetworkRoom {origin=room.basePosition,sequence=sequence,clearStamp=stamp};
        Check(ClientWorldRewardGuard(room),"host native room rewards");
    }
    byte[] Request(int operation,PickupState state) {
        Instance=this;
        byte[] packet=BuildPickupMessage(MsgPickupDrop,operation,state,origin,participantId,mySlot);
        PickupWireBytes.Write(packet,5,(ushort)myFloor);
        return packet;
    }
    public static void Run() {
        var key=(KeyBulletPickup)Add(new KeyBulletPickup(),67);
        var heart=Add(new HealthPickup { healAmount=.5f },73);
        var ammo=Add(new AmmoPickup { mode=(AmmoPickup.AmmoPickupMode)2 },78);
        var coin=Add(new CurrencyPickup(),68);
        Add(new CompanionItem { CompanionGuid="dog" },300);
        Add(new CompanionItem { CompanionGuid="other" },301);
        Add(new SpawnItemOnRoomClearItem { spawnItemId=73 },164);
        Add(new PassiveItem(),450);
        Add(new NPCCellKeyItem(),NpcJailKeyId);
        EnemyDatabase.dog.behaviorSpeculator.items.Add(new WeightedGameObject { gameObject=key.gameObject,weight=1 });
        EnemyDatabase.dog.behaviorSpeculator.items.Add(new WeightedGameObject { gameObject=ammo.gameObject,weight=1 });
        EnemyDatabase.dog.behaviorSpeculator.items.Add(new WeightedGameObject { gameObject=coin.gameObject,weight=1 });
        var client=new EtgMultiplayerPlugin { IsClient=true };
        var host=new EtgMultiplayerPlugin { hosting=true,held="300,164" };
        host.peers[host.manualPeer]=new Peer { participantId=client.participantId };
        host.sharedKeyLedger.ResetForNewRun(Guid.NewGuid(),0);
        RoomHandler room=origin.GetAbsoluteRoom();
        PlayerController player=GameManager.Instance.PrimaryPlayer;
        Instance=client;
        var oldKey=new KeyBulletPickup { PickupObjectId=67 };
        oldKey.Contact(player,false); oldKey.Contact(player,false);
        Check(oldKey.latched && oldKey.attempts==1 && oldKey.nativeGrants==0,"baseline latch reproduced");
        key.Contact(player,true); key.Contact(player,true);
        Check(!key.latched && key.attempts==0 && client.claim==null && client.sends==0,"unregistered key stays unlatched");
        Check(!ClientWorldRewardGuard(room),"client does not roll base loot");
        client.sessionStarted=false;
        Check(client.Drop(key,CompanionClearDrop)!=null,"offline native");
        client.sessionStarted=true;
        Check(host.Drop(key,CompanionClearDrop)!=null && host.sends==0,"host native");
        Check(client.Drop(coin,CompanionClearDrop)!=null && client.sends==0 && LootEngine.calls==3,"coin stays native");
        client.networkRooms[0]=new NetworkRoom { remoteDoorRevision=1 };
        Check(client.Drop(key,CompanionClearDrop)==null && client.sends==0,"wave gap not a clear");
        client.networkRooms[0].remoteDoorRevision=2;
        host.Clear(room,client,18,10);
        host.observedPlayerRooms[1]=GameManager.Instance.data.next;
        host.held="";
        Check(client.Drop(key,CompanionClearDrop)==null && client.sends==1 && LootEngine.calls==3 && client.pendingDrops.Count==0,"one request, no local copy or escrow");
        byte[] request=client.sent;
        int operation; Vector2 point;
        operation=BitConverter.ToInt32(request,8);
        Check(request.Length==40 && request[4]==MsgEnvironmentState && request[6]==4 && request[25]==EnvironmentRoomClearDrop
            && BitConverter.ToUInt16(request,26)==67 && BitConverter.ToInt32(request,28)==CompanionClearDrop
            && operation==1 && BitConverter.ToSingle(request,16)==6 && request[24]==18
            && BitConverter.ToUInt32(request,12)==10,"clear provenance on floor wire");
        byte[] cut=(byte[])request.Clone(); Array.Resize(ref cut,39); host.Receive(cut);
        byte[] malformed=(byte[])request.Clone(); malformed[6]=5; host.Receive(malformed);
        malformed[6]=4; malformed[5]=3; host.Receive(malformed);
        Check(host.sends==0 && host.publications==0,"truncated clear request");
        host.currentEnvelopeBinding=12; host.Receive(request); host.currentEnvelopeBinding=11;
        Check(host.sends==0 && host.publications==0,"unbound sender denied");
        host.remoteEntryDoorRevisions[room]=1;
        host.Receive(request);
        Check(host.sends==0 && host.publications==0,"late clear state defers");
        host.remoteEntryDoorRevisions[room]=2;
        Time.unscaledTime=1;
        Instance=client; client.RetryOwnerRoomClearDrops();
        Check(client.sends==2 && BitConverter.ToInt32(client.sent,8)==operation,"same operation retry");
        host.Receive(client.sent);
        Check(host.publications==1 && host.netPickupsById.Count==1 && SellCellController.lookups==0,"host authors once after departure");
        int net=BitConverter.ToInt32(host.sent,12);
        NetPickup ground=host.netPickupsById[net];
        Check(ground.owner==Guid.Empty && ground.state.clip==1 && ground.state.extra.Count==0 && ground.position.x==6,"public canonical key, request stripped");
        host.Receive(request);
        Check(BitConverter.ToInt32(host.sent,12)==net && host.publications==1,"lost ACK replay");
        Instance=client; client.currentEnvelopeBinding=17; client.HandlePickupDropAck(host.sent);
        Check(client.pendingRoomClearDrops.Count==1,"foreign receipt");
        client.currentEnvelopeBinding=11; client.HandlePickupDropAck(host.sent);
        Check(client.pendingRoomClearDrops.Count==0,"receipt ends retry");
        client.HandlePickupSpawn(host.definition); client.DrainPendingPickupSpawns();
        client.HandlePickupSpawn(host.definition); client.DrainPendingPickupSpawns();
        var replica=(KeyBulletPickup)client.netPickupsById[net].pickup;
        Check(!replica.latched && LootEngine.birthContacts==2 && LootEngine.calls==5,"exactly one per endpoint, no birth latch");
        replica.Contact(player,true);
        Check(client.claim[4]==MsgPickupClaim && BitConverter.ToInt32(client.claim,8)==net && !replica.latched,"registered contact claims before latch");
        Instance=host; host.inReach=false; host.HandlePickupClaim(client.claim,host.manualPeer);
        Check(host.claim[4]==MsgPickupReject && host.credits==0,"reach rejection");
        Instance=client; client.HandlePickupReject(host.claim); client.claim=null; replica.Contact(player,true);
        Check(client.claim!=null && replica.nativeGrants==0,"retry contact remains possible");
        Instance=host; host.inReach=true; host.HandlePickupClaim(client.claim,host.manualPeer); host.HandlePickupClaim(client.claim,host.manualPeer);
        host.Receive(request);
        Check(host.credits==1 && host.sharedKeyLedger.SharedKeyCount==1 && host.publications==1 && host.netPickupsById.Count==0,"one shared credit, no resurrection");
        Instance=host;
        Check(ClientWorldRewardGuard(room),"repeat base reward callback");
        client.Drop(ammo,CompanionClearDrop); host.Receive(client.sent);
        Check(host.publications==1 && BitConverter.ToInt32(host.sent,12)==0,"new operation same source and clear denied");
        Instance=client; client.HandlePickupDropAck(host.sent);
        client.Drop(heart,PassiveClearDrop); host.Receive(client.sent);
        var personal=host.netPickupsById[BitConverter.ToInt32(host.sent,12)];
        Check(host.publications==2 && personal.owner==client.participantId && personal.state.timeCooldown==.5f && !IsHeartStorageDrop(personal.state),"passive reward independent of dog and dispenser");
        Instance=client; client.HandlePickupDropAck(host.sent);
        Time.unscaledTime=20;
        host.held="301"; host.Clear(room,client,34,20);
        client.Drop(ammo,CompanionClearDrop); host.Receive(client.sent);
        Check(host.publications==2,"unrelated companion");
        host.held="300"; host.Receive(client.sent);
        Check(host.publications==3 && host.netPickupsById[BitConverter.ToInt32(host.sent,12)].state.uses==2,"delayed equipment snapshot, dog ammo");
        Instance=client; client.HandlePickupDropAck(host.sent);
        Time.unscaledTime=40;
        host.Clear(room,client,50,30);
        var wrongRoom=client.Request(31,new PickupState { pickupId=67,kind=4,extra={CompanionClearDrop} });
        PickupWireBytes.Write(wrongRoom,12,24f);
        host.Receive(wrongRoom);
        var wrongFloor=client.Request(32,new PickupState { pickupId=67,kind=4,extra={CompanionClearDrop} });
        PickupWireBytes.Write(wrongFloor,5,(ushort)2);
        host.Receive(wrongFloor);
        host.Receive(client.Request(33,new PickupState { pickupId=67,kind=4,extra={CompanionClearDrop,1} }));
        Check(host.publications==3 && BitConverter.ToInt32(host.sent,12)==0,"wrong room, floor or extended marker denied");
        client.Drop(heart,CompanionClearDrop); host.Receive(client.sent);
        client.Drop(key,PassiveClearDrop); host.Receive(client.sent);
        Check(host.publications==3,"not in finder table or passive");
        Time.unscaledTime=55;
        Instance=client; client.RetryOwnerRoomClearDrops();
        Check(client.pendingRoomClearDrops.Count==0 && client.pendingDrops.Count==0,"timeout creates neither escrow nor fallback");
        host.Receive(client.Request(40,new PickupState { pickupId=67,kind=4 }));
        host.Receive(client.Request(41,new PickupState { pickupId=67,kind=4,extra={-123} }));
        host.Receive(client.Request(42,new PickupState { pickupId=68,kind=4,extra={CompanionClearDrop} }));
        host.Receive(client.Request(43,new PickupState { pickupId=73,kind=4,timeCooldown=.5f,extra={HeartStorageDropSource,1} }));
        var jail=client.Request(44,new PickupState { pickupId=NpcJailKeyId,kind=4,extra={CompanionClearDrop} });
        Check(ReadPickupMessage(jail,out operation,out point)==null,"jail key extra is floor-only");
        Check(host.publications==3,"unknown, currency and dispenser packets do not mint");
        var ordinary=client.Request(45,new PickupState { pickupId=450,kind=2,flags=1,extra={CompanionClearDrop} });
        host.Receive(ordinary); host.Receive(ordinary);
        var equipment=host.netPickupsById[BitConverter.ToInt32(host.sent,12)];
        Check(host.publications==4 && SellCellController.lookups==1 && equipment.owner==client.participantId
            && (int)equipment.state.extra[0]==CompanionClearDrop,"owned equipment retains its own data and sale path");
        var forged=client.Request(46,new PickupState { pickupId=67,kind=4,clip=99,extra={CompanionClearDrop} });
        host.Receive(forged);
        Check(host.publications==4,"expired clear cannot issue a key");
        host.Clear(room,client,66,50); host.Receive(forged);
        Check(host.publications==4,"unstamped legacy request cannot borrow fresh clear");
        client.Drop(key,CompanionClearDrop); host.Receive(client.sent);
        var canonical=host.netPickupsById[BitConverter.ToInt32(host.sent,12)];
        Check(canonical.state.clip==1 && canonical.state.extra.Count==0,"host ignores client key amount");
        ((KeyBulletPickup)canonical.pickup).Contact(player,true);
        Check(host.sharedKeyLedger.SharedKeyCount==2 && host.credits==2 && host.nativePickups==0,"host contact uses shared key authority");
        Time.unscaledTime=70;
        host.held="300,164";
        host.Clear(room,client,18,71);
        client.Drop(heart,PassiveClearDrop);
        byte[] previous=client.sent;
        client.notifyingRoomClear=client.networkRooms[0];
        IEnumerator dog=client.DogDelay(key);
        CaptureDogRoomClear(ref dog);
        client.notifyingRoomClear=null;
        Check(dog.MoveNext() && client.notifyingRoomClear==null,"dog suspended");
        int published=host.publications;
        Time.unscaledTime=71;
        host.Clear(room,client,34,72);
        host.Receive(previous);
        Check(host.publications==published,"late clear request consumed the new cycle");
        Instance=client;
        Check(!dog.MoveNext() && client.sent[24]==18 && client.notifyingRoomClear==null,"delayed dog captures old source");
        host.Receive(client.sent);
        Check(host.publications==published,"old dog spent new cycle");
        var alias=(byte[])previous.Clone(); alias[24]=34;
        PickupWireBytes.Write(alias,8,61); host.Receive(alias);
        Check(host.publications==published,"stamp wrap still requires newer room sequence");
        var wrongOrigin=(byte[])alias.Clone(); PickupWireBytes.Write(wrongOrigin,8,62);
        PickupWireBytes.Write(wrongOrigin,12,72); PickupWireBytes.Write(wrongOrigin,32,(ushort)20);
        host.Receive(wrongOrigin);
        Check(host.publications==published,"other room cannot spend this cycle");
        client.Drop(heart,PassiveClearDrop); host.Receive(client.sent); host.Receive(client.sent);
        Check(host.publications==published+1,"new cycle still pays exactly once");
        Console.WriteLine("PASS owner room-clear drops: admission, delivery, arbitration, shared credit and isolation");
        TestBottlePickups();
        TestKeyBottles();
        TestGeneratedLoot();
        TestPersonalKeys();
        TestGrappleKeyShop();
        TestParadoxStartingPassive();
    }
}
}
'@
Invoke-H2Fixture -Name OwnerRoomClearDrops -Fixture $source -Units $units -Library
