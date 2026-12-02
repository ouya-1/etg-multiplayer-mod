using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public int GetInstanceID() { return id; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
        public static T Instantiate<T>(T value, Vector3 position, Quaternion rotation) where T : Object { return value; }
        public static void Destroy(Object value) { }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public bool activeInHierarchy = true;
        public PickupObject pickup;
        public GameObject() { }
        public GameObject(string name) { }
        public T GetComponent<T>() where T : class { return pickup as T; }
        public void SetActive(bool active) { activeInHierarchy = active; }
        public static GameObject FindGameObjectWithTag(string name) { return null; }
    }
    public class Transform { public Vector3 position, localScale; public Transform parent; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return 0; } }
        public static Vector2 zero, down;
        public static Vector2 operator -(Vector2 left, Vector2 right) { return left; }
    }
    public struct Vector3
    {
        public float x, y;
        public static Vector3 zero;
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 XY() { return new Vector2(); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3 { x = value.x, y = value.y }; }
    }
    public struct Quaternion { public static Quaternion identity; }
    public sealed class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float duration) { seconds = duration; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
}
namespace Dungeonator
{
    public class Dungeon : UnityEngine.Object
    {
        public int BossMasteryTokenItemId = -1;
        public readonly DungeonData data = new DungeonData();
        public void StartCoroutine(IEnumerator routine) { NativeClock.Start(routine); }
    }
    public enum CellType { FLOOR, PIT }
    public sealed class Cell { public CellType type; public bool fallingPrevented; }
    public sealed class DungeonData
    {
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return true; }
        public Cell this[int horizontal, int vertical] { get { return new Cell(); } }
    }
    public class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType kind) { return null; }
    }
}
namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(MethodInfo value) { method = value; }
    }
    public sealed class Harmony
    {
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null)
        {
            NativeHooks.methods[original.Name] = new[] { prefix == null ? null : prefix.method,
                postfix == null ? null : postfix.method };
            if (transpiler != null)
            {
                List<CodeInstruction> input = new List<CodeInstruction> { new CodeInstruction {
                    operand = typeof(LootEngine).GetMethod("SpawnItem") } };
                IEnumerable<CodeInstruction> output = (IEnumerable<CodeInstruction>)transpiler.method.Invoke(null, new object[] { input });
                foreach (CodeInstruction instruction in output) NativeHooks.spawnReplacement = instruction.operand as MethodInfo;
            }
        }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        { return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance,
            null, parameters, null); }
        public static MethodInfo Method(Type type, string name)
        { return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance); }
        public static MethodInfo EnumeratorMoveNext(MethodInfo factory) { return typeof(NativeHooks).GetMethod("MoveNext"); }
    }
    public sealed class CodeInstruction
    {
        public object operand;
        public bool Calls(MethodInfo method) { return Equals(operand, method); }
    }
}
public static class NativeHooks
{
    public static readonly Dictionary<string, MethodInfo[]> methods = new Dictionary<string, MethodInfo[]>();
    public static MethodInfo spawnReplacement;
    public static void MoveNext() { }
    public static IEnumerator WrapDelayed(IEnumerator routine)
    {
        MethodInfo[] hooks;
        if (!methods.TryGetValue("DelayedSpawnHalfHeart", out hooks) || hooks[1] == null) return routine;
        object[] arguments = { routine };
        hooks[1].Invoke(null, arguments);
        return (IEnumerator)arguments[0];
    }
    public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
        bool invalidUntilGrounded = true, bool doDefaultItemPoof = false, bool disableHeightBoost = false)
    {
        if (spawnReplacement == null) return LootEngine.SpawnItem(item, position, direction, force,
            invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost);
        return (DebrisObject)spawnReplacement.Invoke(null, new object[] { item, position, direction, force,
            invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost });
    }
    public static int BeforeSet()
    {
        MethodInfo[] hooks;
        if (!methods.TryGetValue("set_CurrentHalfHeartsStored", out hooks) || hooks[0] == null) return -1;
        object[] arguments = { 0 };
        hooks[0].Invoke(null, arguments);
        return (int)arguments[0];
    }
    public static void AfterSet(int state)
    {
        MethodInfo[] hooks;
        if (methods.TryGetValue("set_CurrentHalfHeartsStored", out hooks) && hooks[1] != null)
            hooks[1].Invoke(null, new object[] { state });
    }
    public static void Clear(bool before)
    {
        MethodInfo[] hooks;
        if (methods.TryGetValue("ClearPerLevelData", out hooks) && hooks[before ? 0 : 1] != null)
            hooks[before ? 0 : 1].Invoke(null, new object[0]);
    }
}
public static class NativeClock
{
    private sealed class Work { public IEnumerator routine; public float due; }
    private static readonly List<Work> work = new List<Work>();
    public static void Reset() { work.Clear(); Time.unscaledTime = 0; LootEngine.spawned = 0; LootEngine.products.Clear(); }
    public static void Start(IEnumerator routine)
    {
        if (routine.MoveNext()) work.Add(new Work { routine = routine,
            due = Time.unscaledTime + ((WaitForSeconds)routine.Current).seconds });
    }
    public static void Advance(float time)
    {
        Time.unscaledTime = time;
        foreach (Work entry in work.ToArray())
            if (entry.due <= time) { entry.routine.MoveNext(); work.Remove(entry); }
    }
}
public class SpriteAnimator
{
    public void PlayForDuration(string clip, float duration, string after) { }
    public void PlayAndDestroyObject(string clip) { }
}
public class Bounds { public Vector3 extents; }
public class tk2dSpriteCollectionData : UnityEngine.Object { }
public class tk2dBaseSprite : UnityEngine.Object
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public Bounds GetBounds() { return new Bounds(); }
}
public class tk2dSprite : tk2dBaseSprite
{
    public static tk2dSprite AddComponent(GameObject target, tk2dSpriteCollectionData collection, int spriteId)
    { return new tk2dSprite(); }
}
public class Collider { public Vector2 UnitCenter; }
public class SpecRigidbody { public readonly Collider PrimaryPixelCollider = new Collider(); }
public class DungeonPlaceableBehaviour : UnityEngine.Object
{
    public readonly SpriteAnimator spriteAnimator = new SpriteAnimator();
    public readonly Transform transform = new Transform();
    public readonly SpecRigidbody specRigidbody = new SpecRigidbody();
    public void StartCoroutine(IEnumerator routine) { NativeClock.Start(routine); }
}
public interface IPlayerInteractable { }
public class PickupObject : UnityEngine.Object
{
    public readonly GameObject gameObject = new GameObject();
    public readonly tk2dBaseSprite sprite = new tk2dBaseSprite();
    public readonly Transform transform = new Transform();
    public readonly SpriteAnimator spriteAnimator = new SpriteAnimator();
    public string name = "fixture pickup";
    public int PickupObjectId = 73;
    public bool IgnoredByRat, ClearIgnoredByRatFlagOnPickup, IsBeingSold;
    public DebrisObject debris;
    public PickupObject() { gameObject.pickup = this; }
    public T GetComponent<T>() where T : class { return debris as T; }
    public T GetComponentInParent<T>() where T : class { return debris as T; }
}
public partial class HealthPickup : PickupObject
{
    public float healAmount, armorAmount;
    private bool m_pickedUp;
    private void ToggleLabel(bool enabledValue) { }
}
public sealed class HealthHaver
{
    public float percentage = 0.5f;
    public bool IsDead;
    public float GetMaxHealth() { return 3f; }
    public float GetCurrentHealthPercentage() { return percentage; }
}
public class PlayerController : UnityEngine.Object
{
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Dungeonator.RoomHandler CurrentRoom = new Dungeonator.RoomHandler();
    public Vector2 CenterPosition;
    public IPlayerInteractable interactable;
    public bool IsGhost;
    public PlayerInventory inventory = new PlayerInventory();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public IPlayerInteractable GetLastInteractable() { return interactable; }
}
public partial class HeartDispenser : DungeonPlaceableBehaviour, IPlayerInteractable
{
    public HeartDispenser() { specRigidbody.PrimaryPixelCollider.UnitCenter = new Vector2(4, 4); }
    public int halfHeartId = 73;
    public readonly GameObject dustVFX = new GameObject();
    public static bool DispenserOnFloor;
    private static int m_currentHalfHeartsStored;
    private string m_currentBaseAnimation = "heart_dispenser_idle_empty";
}
public partial class EmptyBottleItem : PickupObject
{
    public enum EmptyBottleContents { NONE, HALF_HEART, FULL_HEART, AMMO, FAIRY, ENEMY_SOUL, SPREAD_AMMO, BLANK, KEY }
    public EmptyBottleContents Contents;
    public int otherEffects;
    public void Use(PlayerController player) { DoEffect(player); }
    private bool BottleFullCanBeConsumed(PlayerController user) { return false; }
    private void UseContainedItem(PlayerController user) { otherEffects++; }
    private void ThrowContainedItem(PlayerController user) { otherEffects++; }
    private IEnumerator HandleSuck(tk2dSprite sprite) { yield break; }
}
public class AmmoPickup : PickupObject
{
    public enum AmmoPickupMode { NORMAL, SPREAD_AMMO }
    public AmmoPickupMode mode;
    public bool pickedUp;
}
public class KeyBulletPickup : PickupObject { }
public class SilencerItem : PickupObject { }
public class DebrisObject : UnityEngine.Object
{
    public bool IsPickupObject;
    public bool Static, HasBeenTriggered = true;
    public readonly GameObject gameObject = new GameObject();
    public PickupObject pickup;
    public event Action OnGrounded;
    public readonly Transform transform = new Transform();
    public T GetComponent<T>() where T : class { return pickup as T; }
    public T GetComponentInChildren<T>() where T : class { return pickup as T; }
    public void Ground() { Static = true; if (OnGrounded != null) OnGrounded(); }
}
public static class StaticReferenceManager { public static List<DebrisObject> AllDebris; }
public class JournalData { public string PrimaryDisplayName; }
public class EncounterTrackable : UnityEngine.Object { public readonly JournalData journalData = new JournalData(); }
public class AIActor : PickupObject
{
    public readonly EncounterTrackable encounterTrackable = new EncounterTrackable();
    public void EraseFromExistence() { }
}
public static class PickupObjectDatabase
{ public static PickupObject GetById(int id) { return new HealthPickup { PickupObjectId = id, healAmount = 0.5f }; } }
public static class LootEngine
{
    public static int spawned;
    public static readonly List<DebrisObject> products = new List<DebrisObject>();
    public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
        bool invalidUntilGrounded = true, bool doDefaultItemPoof = false, bool disableHeightBoost = false)
    {
        spawned++;
        HealthPickup pickup = new HealthPickup { healAmount = 0.5f };
        pickup.transform.position = position;
        DebrisObject debris = new DebrisObject { pickup = pickup };
        debris.transform.position = position;
        pickup.debris = debris; products.Add(debris);
        return debris;
    }
}
public static class AkSoundEngine { public static void PostEvent(string sound, GameObject target) { } }
public sealed class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public bool IsFoyer, IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
public static class ArkController { public static bool IsResettingPlayers; }
public class Gun : PickupObject
{
    public object CurrentOwner;
    public bool IsInWorld, HasBeenPickedUp;
    public DebrisObject DropGun(float force) { return new DebrisObject(); }
}
public class PlayerInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public class PlayerItem : PickupObject { public bool PickedUp; }
public class PassiveItem : PickupObject { public bool PickedUp; public PlayerController Owner; }
public class MetronomeItem : PassiveItem
{
    public virtual void MidGameSerialize(List<object> values) { }
    public virtual void MidGameDeserialize(List<object> values) { }
}
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class RewardPedestal { }
public class ShopItemController { }
public class Chest { }
public class GunHandController { }
public class NPCCellKeyItem : PickupObject { }
public class SellCellController : PickupObject { public void AttemptSellItem(PickupObject pickup) { } }

namespace EtgMultiplayer
{
#if HEART_STORAGE_R11
    internal sealed class CompatPickupCatalog
    {
        internal bool TryGetKey(int id, out string key) { key = null; return false; }
    }
#endif
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted, TransportReady, HasManualPeer;
        private bool localDowned, verboseLogs, clientRecoveryDirty;
        private byte mySlot;
        private sealed class Peer { public int assignedSlot, lastDropOperation; public Guid participantId; }
        private struct PeerHandle { public int value; }
        private Peer manualPeer;
        private sealed class NetPickup
        {
            public int netId, pickupObjectId, groundObjectId;
            public byte pedestalVariant;
            public bool claimed;
            public PickupObject pickup;
            public DebrisObject debris;
            public PickupState state;
            public Guid owner;
            public Vector2 position;
        }
        private sealed class PickupState
        {
            public static readonly Dictionary<Type, bool> NativeMetronomeSubclasses = new Dictionary<Type, bool>();
            public int pickupId;
            public byte kind, flags;
            public float timeCooldown, damageCooldown;
            public int roomCooldown, ammo, clip, uses;
            public readonly List<int> mergedGunIds = new List<int>();
            public readonly List<object> extra = new List<object>();
        }
        private sealed class LocalDrop
        {
            public PickupObject pickup;
            public DebrisObject debris;
            public uint epoch, heartStorageTransaction;
            public int floor;
        }
        private sealed class PendingDrop
        {
            public byte[] packet;
            public float sentAt, retractAt;
            public LocalDrop escrow;
            public PickupState state;
            public bool rejected, durable;
            public int retractNetId, retractAttempts;
        }
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly Dictionary<string, int> seenDropKeys = new Dictionary<string, int>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private static readonly Dictionary<Gun, object> NativeEnemyGuns = new Dictionary<Gun, object>();
        private static readonly FieldInfo HealthPickedUpField = typeof(HealthPickup).GetField("m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo KeyPickedUpField = null;
#if HEART_STORAGE_R11
        private readonly CompatPickupWireMap pickupWireMap = CreateStockPickupWireMap();

        private static CompatPickupWireMap CreateStockPickupWireMap()
        {
            List<PickupObject> stock = new List<PickupObject>(new PickupObject[74]);
            stock[73] = PickupObjectDatabase.GetById(73);
            return CompatPickupWireMap.Build(stock, new CompatPickupCatalog());
        }
#endif
        private readonly Dictionary<int, byte[]> pendingPickupSpawns = new Dictionary<int, byte[]>();
        private readonly HashSet<int> pickupDefinitionsLogged = new HashSet<int>(), completedPickupGrants = new HashSet<int>(),
            publishedPickupIds = new HashSet<int>(), retiredPickupObjects = new HashSet<int>();
        private readonly Dictionary<int, object> pickupOutcomes = new Dictionary<int, object>(), sellPickupRemovals = new Dictionary<int, object>();
        private bool spawningSharedPickup, droppingGunSoulIntoPile, pendingStartSeen;
        private object clientLoadingFloor, hostCheckpointBarrier;
        private float followLoadTimer = -1;
        private uint sessionEpoch = 91;
        private int myFloor = 1, hostFloorCounter = 1, nextDropId = 1, nextPickupNetId = 1;
        private int dropRejectedByGateTotal, dropGateLogCount, localDropsObserved, localDropLogCount, localDropsGrounded, dropAckKeptLocal;
        private const int MaxPeers = 3, PickupHeaderSize = 40, MaxPickupStateBytes = 900, PickupStateMinimum = 31,
            PickupSpawnLength = 71, NpcJailKeyId = 392;
        private const byte MsgPickupDrop = 0x50, MsgPickupSpawn = 0x51, MsgPickupRemove = 0x53, MsgPickupDropAck = 0x56;
        private const uint Magic = 0x4D475445;
        private const float PickupRetractResendInterval = 0.5f;
        private Guid participantId = Guid.NewGuid();
        private readonly List<byte[]> runPackets = new List<byte[]>(), pickupPackets = new List<byte[]>();
        private int persistCalls, destroyedEscrows, privateDrops, personalCopies;
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly List<byte[]> sent = new List<byte[]>(), broadcasts = new List<byte[]>();
        private int removals;
        private void SendWorldPacket(byte[] packet, Peer peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void LogBoth(string message) { }
        private void CommitHostPickup(NetPickup pickup, byte winner) { pickup.claimed = true; removals++; }
        private bool IsNetworkGroundPickup(HealthPickup pickup) { return netPickupsByObject.ContainsKey(pickup.GetInstanceID()); }
        private static bool EquipmentPickupPrefix(HealthPickup pickup, PlayerController player) { return false; }
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        private static byte EquipmentKind(PickupObject pickup) { return pickup is HealthPickup ? (byte)4 : (byte)0; }
        private void TraceNpcRewardOrigin(PickupObject pickup, string stage, DebrisObject debris) { }
        private void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled) { }
        private void FlushNpcRewardReceipt(PickupObject pickup) { }
        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state) { return false; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool boss) { personalCopies += 4; }
        private void RegisterOwnedHostPickup(int id, PickupObject pickup, Guid owner) { privateDrops++; }
        private static PickupState CapturePickupState(PickupObject pickup)
        {
            HealthPickup heart = pickup as HealthPickup;
            return new PickupState { kind = 4, pickupId = pickup.PickupObjectId,
                timeCooldown = heart == null ? 0 : heart.healAmount };
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static byte[] BuildPickupControl(byte type, int id)
        { byte[] packet = new byte[20]; packet[4] = type; Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4); return packet; }
        private byte[] WrapRunPacket(byte[] packet) { return packet; }
        private bool PersistClientRecovery() { persistCalls++; return true; }
        private void SendTo(byte[] packet, Peer peer) { runPackets.Add(packet); }
        private void SendRunPacket(byte[] packet, PeerHandle peer) { runPackets.Add(packet); }
        private void DetachPickupInteraction(PickupObject pickup) { }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { destroyedEscrows++; pickup.gameObject.SetActive(false); }
        private bool CanCreateEnemyDummies() { return true; }
        private NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 position, Guid owner)
        {
            NetPickup entry = new NetPickup { netId = id, state = state, position = position, owner = owner,
                pickupObjectId = state.pickupId, pickup = new HealthPickup { healAmount = state.timeCooldown } };
            netPickupsById[id] = entry; privateDrops++; return entry;
        }
        private void PublishPickupDefinition(NetPickup entry)
        { pickupPackets.Add(BuildPickupMessage(MsgPickupSpawn, entry.netId, entry.state, entry.position, entry.owner, 0)); }
        private bool LocalGameReclaimed(PickupObject pickup) { return false; }
        private void SendPickupRetract(int netId, int operation) { }
        private static Guid ReadParticipantId(byte[] packet, int at) { byte[] bytes = new byte[16]; Array.Copy(packet, at, bytes, 0, 16); return new Guid(bytes); }
        private void ShowPublishedPickup(NetPickup entry) { }
        private static void AlignSharedPickup(NetPickup entry) { }

        private static readonly List<string> failures = new List<string>();
        private static readonly List<string> results = new List<string>();
        private static void Check(string name, bool passed, string detail)
        {
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name + " | " + detail);
            results.Add("{\"name\":" + Quote(name) + ",\"passed\":" + (passed ? "true" : "false")
                + ",\"detail\":" + Quote(detail) + "}");
            if (!passed) failures.Add(name);
        }
        private static string Quote(string value)
        { return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\""; }
        private static void Run(string name, Action scenario)
        {
            Instance = null;
            NativeHooks.methods.Clear();
            NativeHooks.spawnReplacement = null;
            NativeClock.Reset();
            HeartDispenser.CurrentHalfHeartsStored = 0;
            HeartDispenser.DispenserOnFloor = true;
            StaticReferenceManager.AllDebris = null;
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager();
            HeartStorageAuthorityEnabled = true;
            try { scenario(); }
            catch (Exception error) { Check(name + ".exception", false, error.ToString()); }
        }
        private static EtgMultiplayerPlugin Host()
        { return new EtgMultiplayerPlugin { hosting = true, sessionStarted = true, TransportReady = true, HasManualPeer = true }; }
        private static EtgMultiplayerPlugin Client(byte slot)
        { return new EtgMultiplayerPlugin { IsClient = true, mySlot = slot, sessionStarted = true,
            TransportReady = true, HasManualPeer = true, manualPeer = new Peer { assignedSlot = slot } }; }
        private static void Activate(EtgMultiplayerPlugin plugin)
        {
            Instance = plugin;
            NativeHooks.methods.Clear();
            NativeHooks.spawnReplacement = null;
            plugin.InstallHeartStorageHooks(new HarmonyLib.Harmony());
        }
        private static void Seed(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, int value)
        {
            host.heartHalfHearts[client.mySlot] = value;
            host.heartStorageRevision = 1;
            host.SendHeartStorageFull();
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            Activate(client);
            client.HeartStorageMirrorToNative();
        }
        private static void Dispatch(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, int index)
        {
            byte[] packet = client.sent[index];
            if (packet[4] == 0x99) host.HandleHeartDepositPacket(packet, new Peer { assignedSlot = client.mySlot });
            else host.HandleHeartWithdrawPacket(packet, new Peer { assignedSlot = client.mySlot });
        }
        private static string State(EtgMultiplayerPlugin plugin)
        { return plugin.DescribeHeartStorage() + " native=" + HeartDispenser.CurrentHalfHeartsStored
            + " sends=" + plugin.sent.Count + " drops=" + LootEngine.spawned; }

        private static void DelayedDispenser()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 1);
            HeartDispenser dispenser = new HeartDispenser();
            PlayerController player = new PlayerController();
            dispenser.Interact(player);
            Check("TARGET.dispenser.immediate-debt", client.pendingHeartRequests.Count == 1 && client.sent.Count == 1
                && HeartDispenser.CurrentHalfHeartsStored == 0 && LootEngine.spawned == 0, State(client));
            NativeClock.Advance(0.1f);
            client.TickHeartStorage(0.1f);
            dispenser.Interact(player);
            NativeClock.Advance(1.124f);
            Check("native.delay-before-1125", LootEngine.spawned == 0, State(client));
            NativeClock.Advance(1.125f);
            Check("native.delay-at-1125", LootEngine.spawned == 1, State(client));
            NativeClock.Advance(1.3f);
            Check("TARGET.dispenser.tick-cannot-mint-second-heart", LootEngine.spawned == 1
                && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
            Dispatch(host, client, 0);
            Dispatch(host, client, 0);
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            client.TickHeartStorage(0.1f);
            Check("normal.withdraw-ack-once", host.heartHalfHearts[1] == 0 && host.heartWithdrawsApplied == 1
                && client.pendingHeartRequests.Count == 0 && LootEngine.spawned == 1, State(client));
        }

        private static void BottleAndDispenser()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 2);
            HeartDispenser dispenser = new HeartDispenser();
            PlayerController player = new PlayerController { interactable = dispenser };
            EmptyBottleItem bottle = new EmptyBottleItem();
            bottle.Use(player);
            Check("TARGET.bottle.one-native-change-two-debits", bottle.Contents == EmptyBottleItem.EmptyBottleContents.FULL_HEART
                && client.sent.Count == 2 && client.pendingHeartRequests.Count == 2 && HeartDispenser.CurrentHalfHeartsStored == 0,
                State(client));
            client.TickHeartStorage(0.1f);
            EmptyBottleItem second = new EmptyBottleItem();
            second.Use(player);
            dispenser.Interact(player);
            NativeClock.Advance(1.125f);
            Check("TARGET.bottle.tick-cannot-refill-or-dispense", second.Contents == EmptyBottleItem.EmptyBottleContents.NONE
                && LootEngine.spawned == 0 && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
            Dispatch(host, client, 1);
            Dispatch(host, client, 0);
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 2]);
            client.TickHeartStorage(0.1f);
            Check("normal.bottle-ack-reverse", host.heartHalfHearts[1] == 0 && host.heartWithdrawsApplied == 2
                && client.pendingHeartRequests.Count == 0 && bottle.Contents == EmptyBottleItem.EmptyBottleContents.FULL_HEART,
                State(client));
            host = Host(); client = Client(1); Seed(host, client, 2);
            dispenser.Interact(player);
            bottle = new EmptyBottleItem(); bottle.Use(player);
            Check("TARGET.mixed.dispenser-then-half-bottle", bottle.Contents == EmptyBottleItem.EmptyBottleContents.HALF_HEART
                && client.sent.Count == 2 && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
        }

        private static void DepositsAndNativeOrder()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 0);
            HealthPickup pickup = new HealthPickup { healAmount = 1f };
            NetPickup entry = new NetPickup { pickup = pickup, netId = 81 };
            host.netPickupsById[81] = entry;
            client.netPickupsByObject[pickup.GetInstanceID()] = entry;
            PlayerController player = new PlayerController(); player.healthHaver.percentage = 1;
            bool original = WorldHeartStoragePrefix(pickup, player);
            if (original) pickup.Interact(player);
            Dispatch(host, client, 0);
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            client.TickHeartStorage(0.1f);
            Check("normal.network-deposit-prefix-no-double-count", !original && host.heartHalfHearts[1] == 2
                && host.heartDepositsApplied == 1 && client.sent.Count == 1 && host.removals == 1, State(client));
            HealthPickup local = new HealthPickup { healAmount = 0.5f };
            local.Interact(player);
            Check("TARGET.native-local-deposit-immediate", client.sent.Count == 2 && client.sent[1][4] == 0x99
                && BitConverter.ToUInt32(client.sent[1], 13) == 0 && HeartDispenser.CurrentHalfHeartsStored == 2, State(client));
            HeartDispenser dispenser = new HeartDispenser(); player.healthHaver.percentage = 0.5f;
            dispenser.Interact(player);
            local = new HealthPickup { healAmount = 0.5f }; player.healthHaver.percentage = 1;
            local.Interact(player);
            Check("TARGET.same-frame-deposit-withdraw-not-netted", client.sent.Count == 4
                && client.sent[2][4] == 0x9A && client.sent[3][4] == 0x99, State(client));
            for (int index = 1; index < client.sent.Count; index++) Dispatch(host, client, index);
            foreach (byte[] packet in host.broadcasts) client.HandleHeartStoragePacket(packet);
            client.TickHeartStorage(0.1f);
            Check("normal.local-and-network-conserve", host.heartHalfHearts[1] == 3 && client.heartHalfHearts[1] == 3
                && client.pendingHeartRequests.Count == 0 && HeartDispenser.CurrentHalfHeartsStored == 3, State(client));
        }

        private static void FullAndDeltaOrder()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 2);
            byte[] oldFull = host.broadcasts[0];
            new HeartDispenser().Interact(new PlayerController());
            client.TickHeartStorage(0.1f);
            Dispatch(host, client, 0);
            client.HandleHeartStoragePacket(host.broadcasts[1]);
            client.HandleHeartStoragePacket(oldFull);
            client.TickHeartStorage(0.1f);
            Check("TARGET.full-old-cannot-restore-consumed-credit", HeartDispenser.CurrentHalfHeartsStored == 1
                && client.heartHalfHearts[1] == 1 && client.heartStorageRevision == 2, State(client));
            new HeartDispenser().Interact(new PlayerController());
            client.TickHeartStorage(0.1f);
            Dispatch(host, client, client.sent.Count - 1);
            host.SendHeartStorageFull();
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            client.TickHeartStorage(0.1f);
            Check("normal.full-does-not-ack-debt", client.pendingHeartRequests.Count == 1
                && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 2]);
            client.TickHeartStorage(0.1f);
            Check("normal.equal-ack-settles-without-rollback", client.pendingHeartRequests.Count == 0
                && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
            client.HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorageSlot(255, 10, 2, 5));
            client.HandleHeartStoragePacket(EtgMultiplayerHeartStorageWire.BuildStorage(255, 8, 4,
                new[] { 0, 1, 2, 3 }, new[] { 0, 4, 2, 0 }, true));
            Check("TARGET.full-updates-only-older-slots", client.heartHalfHearts[1] == 4
                && client.heartHalfHearts[2] == 5 && client.heartStorageRevision == 10, State(client));
        }

        private static void LostAckAndOldDuplicate()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 1);
            HeartDispenser dispenser = new HeartDispenser();
            dispenser.Interact(new PlayerController());
            client.TickHeartStorage(0.1f);
            Dispatch(host, client, 0);
            NativeClock.Advance(5.1f);
            client.TickHeartStorage(0.1f);
            dispenser.Interact(new PlayerController());
            NativeClock.Advance(6.3f);
#if HEART_STORAGE_COLD_RECOVERY
            Check("TARGET.timeout-keeps-debt-and-same-request", client.pendingHeartRequests.Count == 0
                && client.coldHeartWithdrawals.Count == 1 && client.heartWithdrawalDebt[1] == 1
                && client.sent.Count == 1 && HeartDispenser.CurrentHalfHeartsStored == 0 && LootEngine.spawned == 1, State(client));
            host.SendHeartStorageFull();
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            Check("normal.lost-ack-full-replays-exact-cold-request", client.sent.Count == 2
                && ReferenceEquals(client.sent[0], client.sent[1]) && client.coldHeartWithdrawals.Count == 1, State(client));
#else
            Check("TARGET.timeout-keeps-debt-and-same-request", client.pendingHeartRequests.Count == 1
                && client.sent.Count >= 2 && ReferenceEquals(client.sent[0], client.sent[1])
                && HeartDispenser.CurrentHalfHeartsStored == 0 && LootEngine.spawned == 1, State(client));
#endif
            int originalIndex = client.sent.Count - 1;
            Dispatch(host, client, originalIndex);
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            client.TickHeartStorage(0.1f);
            Check("normal.late-ack-no-extra-effect", client.pendingHeartRequests.Count == 0
                && host.heartWithdrawsApplied == 1 && LootEngine.spawned == 1, State(client));
            for (uint transaction = 2; transaction <= 12; transaction++)
                host.HandleHeartDepositPacket(EtgMultiplayerHeartStorageWire.BuildDeposit(255, 1, 1, transaction, 0),
                    new Peer { assignedSlot = 1 });
            int before = host.heartHalfHearts[1]; uint revision = host.heartStorageRevision;
            Dispatch(host, client, 0);
            Check("TARGET.dedup-survives-more-than-eight-transactions", host.heartHalfHearts[1] == before
                && host.heartStorageRevision == revision && host.heartWithdrawsApplied == 1, State(host));
        }

        private static void OfflineConsumer()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 2);
            client.TransportReady = false; client.HasManualPeer = false;
            EmptyBottleItem bottle = new EmptyBottleItem();
            bottle.Use(new PlayerController { interactable = new HeartDispenser() });
            client.TickHeartStorage(0.1f);
            Check("TARGET.transport-down-keeps-native-debit", client.pendingHeartRequests.Count == 2
                && client.sent.Count == 0 && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
            client.TransportReady = true; client.HasManualPeer = true;
            NativeClock.Advance(6f); client.TickHeartStorage(0.1f);
#if HEART_STORAGE_COLD_RECOVERY
            Check("normal.offline-bottle-not-refilled-after-expiry", client.pendingHeartRequests.Count == 0 && client.sent.Count == 0
                && client.coldHeartWithdrawals.Count == 2 && HeartDispenser.CurrentHalfHeartsStored == 0
                && bottle.Contents == EmptyBottleItem.EmptyBottleContents.FULL_HEART, State(client));
            host.SendHeartStorageFull();
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
#endif
            Check("TARGET.recovery-resends-unconfirmed-real-change", client.sent.Count == 2, State(client));
            if (client.sent.Count == 2)
            {
                Dispatch(host, client, 1); Dispatch(host, client, 0);
                foreach (byte[] packet in host.broadcasts) client.HandleHeartStoragePacket(packet);
                client.TickHeartStorage(0.1f);
                Check("normal.recovery-settles-without-refill", host.heartHalfHearts[1] == 0
                    && client.pendingHeartRequests.Count == 0 && bottle.Contents == EmptyBottleItem.EmptyBottleContents.FULL_HEART,
                    State(client));
            }
        }

        private static void GateAndNativeControls()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 2);
            new HeartDispenser().Interact(new PlayerController { healthHaver = { percentage = 1 } });
            Check("normal.full-health-dispenser-does-not-debit", client.sent.Count == 0
                && HeartDispenser.CurrentHalfHeartsStored == 2, State(client));
            HeartStorageAuthorityEnabled = false;
            int broadcasts = host.broadcasts.Count;
            host.SendHeartStorageFull();
            new HeartDispenser().Interact(new PlayerController());
            client.TickHeartStorage(0.1f);
            Check("TARGET.default-off-new-full-call-is-silent", host.broadcasts.Count == broadcasts, State(host));
            Check("normal.feature-off-native-consumption", client.sent.Count == 0
                && HeartDispenser.CurrentHalfHeartsStored == 1, State(client));
        }

        private static void FloorAndSession()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 3);
            new HeartDispenser().Interact(new PlayerController());
            client.TickHeartStorage(0.1f);
#if HEART_STORAGE_R11
            Activate(host); host.ResetHeartStorageFloor();
            Activate(client); client.ResetHeartStorageFloor();
#else
            host.OnHeartFloorCleared(); client.OnHeartFloorCleared();
#endif
            Check("TARGET.namespace-clears-client-balance-and-pending", client.heartHalfHearts[1] == 0
                && client.pendingHeartRequests.Count == 0 && HeartDispenser.CurrentHalfHeartsStored == 0, State(client));
            host.heartHalfHearts[1] = 2; host.heartStorageRevision++;
            host.SendHeartStorageFull();
            client.HandleHeartStoragePacket(host.broadcasts[host.broadcasts.Count - 1]);
            client.TickHeartStorage(0.1f);
            int sent = client.sent.Count;
            HeartDispenser.ClearPerLevelData();
            client.TickHeartStorage(0.1f);
            Check("TARGET.native-late-clear-keeps-new-floor-state", HeartDispenser.CurrentHalfHeartsStored == 2
                && client.heartHalfHearts[1] == 2 && client.sent.Count == sent, State(client));
#if HEART_STORAGE_R11
            HeartDispenser.DispenserOnFloor = true;
            host.HeartTxnRecord(1, 1);
            host.ResetHeartStorageSlot(1);
            host.HandleHeartDepositPacket(EtgMultiplayerHeartStorageWire.BuildDeposit(255, 1, 1, 1, 0),
                new Peer { assignedSlot = 1 });
            Check("normal.new-seat-may-start-txn-one", host.heartHalfHearts[1] == 1, State(host));
            HeartStorageAuthorityEnabled = false;
            int native = HeartDispenser.CurrentHalfHeartsStored;
            client.ResetHeartStorageSession();
            Check("normal.disabled-session-reset-leaves-native", HeartDispenser.CurrentHalfHeartsStored == native
                && client.heartRequestCounter == 0 && client.heartHalfHearts[1] == 0, State(client));
#endif
        }

        private static void SpawnToAuthoritativeAck()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1), observer = Client(2);
            Seed(host, client, 3);
            HeartDispenser dispenser = new HeartDispenser();
            PlayerController player = new PlayerController { interactable = dispenser };
            dispenser.Interact(player);
            EmptyBottleItem bottle = new EmptyBottleItem(); bottle.Use(player);
            NativeClock.Advance(1.125f);
            Check("TARGET.spawn-enters-real-observe", client.pendingLocalDrops.Count == 1
                && client.localDropsObserved == 1 && client.pendingDrops.Count == 0, State(client));
            DebrisObject actual = LootEngine.products[0];
            actual.Ground();
            Check("TARGET.real-ground-creates-escrow-no-inventory-flag", client.pendingDrops.Count == 1
                && !actual.gameObject.activeInHierarchy && client.runPackets.Count == 1, State(client));
            if (client.pendingDrops.Count == 0) return;
            PendingDrop pending = client.pendingDrops[1];
            Check("normal.delayed-origin-is-dispenser-not-later-bottle", pending.state.flags == 0
                && pending.state.extra.Count == 2 && (int)pending.state.extra[1] == 1
                && bottle.Contents == EmptyBottleItem.EmptyBottleContents.FULL_HEART
                && client.persistCalls == 0 && !pending.durable, State(client));
            Check("normal.real-drop-codec-accepts-provenance-without-owned-bit", IsCompletePickupStatePacket(pending.packet)
                && pending.packet[PickupHeaderSize + 3] == 0, "actual Build/Read/Encode/Decode pickup methods");
            PeerHandle connection = new PeerHandle { value = 1 };
            host.peers[connection] = new Peer { assignedSlot = 1, participantId = client.participantId };
            client.SendPendingDrop(pending);
            Check("normal.escrow-retry-reuses-same-packet", client.runPackets.Count == 2
                && ReferenceEquals(client.runPackets[0], client.runPackets[1]), "actual SendPendingDrop retry");
            host.HandlePickupDrop(client.runPackets[1], connection);
            Check("normal.drop-before-debit-waits-without-terminal-refusal", host.runPackets.Count == 0
                && host.seenDropKeys.Count == 0 && host.netPickupsById.Count == 0, State(host));
            Dispatch(host, client, 0);
            host.HandlePickupDrop(client.runPackets[0], connection);
            Check("normal.paid-drop-registered-and-broadcast", host.netPickupsById.Count == 1
                && host.privateDrops == 1 && host.personalCopies == 0 && host.pickupPackets.Count == 1
                && host.runPackets.Count == 1 && BitConverter.ToInt32(host.runPackets[0], 12) == 1, State(host));
            host.HandlePickupDrop(client.runPackets[0], connection);
            byte[] laterOperation = (byte[])client.runPackets[0].Clone();
            Array.Copy(BitConverter.GetBytes(90), 0, laterOperation, 8, 4);
            host.HandlePickupDrop(laterOperation, connection);
            Check("normal.duplicate-operation-and-origin-materialize-once", host.privateDrops == 1
                && host.netPickupsById.Count == 1 && host.runPackets.Count == 3
                && BitConverter.ToInt32(host.runPackets[2], 12) == 1, State(host));
            client.HandlePickupSpawn(host.pickupPackets[0]);
            observer.HandlePickupSpawn(host.pickupPackets[0]);
            Check("normal.broadcast-admitted-for-payer", client.pendingPickupSpawns.ContainsKey(1)
                && observer.pendingPickupSpawns.Count == 0, "real HandlePickupSpawn; owned heart belongs to payer");
            client.HandlePickupDropAck(host.runPackets[0]);
            client.HandlePickupDropAck(host.runPackets[1]);
            Check("normal.ack-retires-only-original-escrow-once", client.pendingDrops.Count == 0
                && client.destroyedEscrows == 1 && client.pendingPickupSpawns.ContainsKey(1), State(client));
            Dispatch(host, client, 1); Dispatch(host, client, 2);
            Check("normal.bottle-and-physical-drop-conserve-three-units", host.heartHalfHearts[1] == 0
                && host.heartWithdrawsApplied == 3 && host.privateDrops == 1, State(host));
        }

        private static void SpawnLeaseAndHostOwnership()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 1);
            new HeartDispenser().Interact(new PlayerController());
            client.myFloor = 2;
#if HEART_STORAGE_R11
            client.ResetHeartStorageFloor();
#endif
            NativeClock.Advance(1.125f);
            Check("TARGET.old-coroutine-cannot-spawn-in-new-floor", LootEngine.spawned == 0
                && client.pendingLocalDrops.Count == 0 && client.pendingDrops.Count == 0, State(client));
            NativeClock.Reset();
            host = Host(); Activate(host); host.heartHalfHearts[0] = 1;
            host.HeartStorageMirrorToNative();
            new HeartDispenser().Interact(new PlayerController());
            NativeClock.Advance(1.125f);
            LootEngine.products[0].Ground();
            Check("TARGET.host-physical-heart-is-paid-personal-drop", host.privateDrops == 1
                && host.personalCopies == 0 && host.heartHalfHearts[0] == 0, State(host));
        }

        private static void UnassignedSlotRecovery()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 1);
            new HeartDispenser().Interact(new PlayerController());
            client.TickHeartStorage(0.1f);
            client.mySlot = 0; client.heartHalfHearts[0] = 9;
            client.TickHeartStorage(0.1f);
            Check("TARGET.reconnect-no-slot-does-not-mirror-host-balance", HeartDispenser.CurrentHalfHeartsStored == 0
                && client.pendingHeartRequests.Count == 1, State(client));
            client.mySlot = 1;
            client.TickHeartStorage(0.1f);
            Check("normal.reassignment-retains-unconfirmed-debt", HeartDispenser.CurrentHalfHeartsStored == 0
                && client.pendingHeartRequests.Count == 1, State(client));
        }

        private static void OrdinaryDropsAndMultipleSpawns()
        {
            EtgMultiplayerPlugin host = Host(), client = Client(1);
            Seed(host, client, 2);
            DebrisObject ordinary = LootEngine.SpawnItem(PickupObjectDatabase.GetById(73).gameObject,
                new Vector3 { x = 4, y = 4 }, new Vector2(), 1);
            client.ObserveLocalDrop(ordinary.pickup, ordinary);
            ordinary.Ground();
            Check("normal.unpaid-world-heart-does-not-bypass-drop-source", client.pendingDrops.Count == 0
                && client.destroyedEscrows == 1 && client.runPackets.Count == 0, State(client));
            HeartDispenser dispenser = new HeartDispenser();
            dispenser.Interact(new PlayerController());
            dispenser.Interact(new PlayerController());
            NativeClock.Advance(1.125f);
            LootEngine.products[1].Ground(); LootEngine.products[2].Ground();
            Check("TARGET.two-delayed-spawns-own-distinct-debit-transactions", client.pendingDrops.Count == 2,
                State(client));
            if (client.pendingDrops.Count == 2)
            {
                PendingDrop first = client.pendingDrops[1], second = client.pendingDrops[2];
                Check("normal.concurrent-coroutine-origins-one-and-two", (int)first.state.extra[1] == 1
                    && (int)second.state.extra[1] == 2 && first.state.flags == 0 && second.state.flags == 0, State(client));
#if HEART_STORAGE_R11
                client.myFloor = 2; client.ResetHeartStorageFloor();
                Check("normal.new-floor-retires-only-heart-escrows", client.pendingDrops.Count == 0
                    && client.destroyedEscrows == 3 && client.pendingHeartRequests.Count == 0, State(client));
#endif
            }
        }

        public static int Main(string[] arguments)
        {
            bool defaultOff = !HeartStorageAuthorityEnabled;
#if HEART_STORAGE_R11
            Check("normal.current-default-enabled", !defaultOff, "captured current product default before enabling test scenarios");
#else
            Check("normal.default-false", defaultOff, "captured before enabling test scenarios");
#endif
            Run("dispenser", DelayedDispenser);
            Run("bottle", BottleAndDispenser);
            Run("deposits", DepositsAndNativeOrder);
            Run("ordering", FullAndDeltaOrder);
            Run("loss", LostAckAndOldDuplicate);
            Run("offline", OfflineConsumer);
            Run("gate", GateAndNativeControls);
            Run("floor", FloorAndSession);
            Run("physical-drop", SpawnToAuthoritativeAck);
            Run("drop-lease", SpawnLeaseAndHostOwnership);
            Run("slot-assignment", UnassignedSlotRecovery);
            Run("ordinary-and-concurrent", OrdinaryDropsAndMultipleSpawns);
            string result = "{\"checks\":[" + string.Join(",", results.ToArray()) + "],\"failures\":["
                + string.Join(",", failures.ConvertAll(Quote).ToArray()) + "],\"limitations\":["
                + "\"native method bodies extracted from decompiled; modeled setter hook dispatch\","
                + "\"actual ObserveLocalDrop/GroundedLocalDrop/SendPendingDrop/HandlePickupDrop/Ack/Spawn executed\","
                + "\"actual PickupState Encode/Decode and Build/Read pickup packet methods executed\","
                + "\"Unity, clock, hook dispatch, PickupState capture, host materialization and delivery are substitutes\","
                + "\"live-process reconnect only; restarting a process loses pending heart transactions\","
                + "\"shared namespace/floor-ready/recovery wiring is integrated and reviewed by main thread\","
                + "\"no game, Unity, Wwise, Steam, deployment or WINDOW\"]}";
            File.WriteAllText(arguments[0], result, new UTF8Encoding(false));
            Console.WriteLine("RESULT checks=" + results.Count + " failures=" + failures.Count);
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
