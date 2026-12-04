using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public bool IsValid() { return handle > 0; }
        public static bool operator ==(Scene first, Scene second) { return first.handle == second.handle; }
        public static bool operator !=(Scene first, Scene second) { return !(first == second); }
        public override bool Equals(object value) { return value is Scene && this == (Scene)value; }
        public override int GetHashCode() { return handle; }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        { return (!first && !second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static GameObject Instantiate(GameObject original) { return FixtureWorld.Clone(original); }
        public static void Destroy(Object value)
        {
            if (!value) return;
            GameObject root = value as GameObject;
            if (root != null)
            {
                foreach (Component component in root.components.ToArray()) Destroy(component);
                root.transform.parent = null;
            }
            else
            {
                MethodInfo cleanup = value.GetType().GetMethod("OnDestroy", BindingFlags.NonPublic | BindingFlags.Instance);
                if (cleanup != null) cleanup.Invoke(value, null);
            }
            value.destroyed = true;
        }
    }
    public partial class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public SceneManagement.Scene scene = new SceneManagement.Scene { handle = 1 };
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && !destroyed; } }
        public GameObject() { transform = new Transform { gameObject = this }; FixtureWorld.objects.Add(this); }
        public GameObject(string name) : this() { }
        public void SetActive(bool value) { activeSelf = value; }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; components.Add(component); return component; }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component && component is T) return component as T;
            return null;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position, localPosition;
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public IntVector2 IntXY(VectorConversions conversion = VectorConversions.Floor)
        { return new IntVector2 { x = (int)Math.Floor(x), y = (int)Math.Floor(y) }; }
        public static Vector3 operator +(Vector3 first, Vector3 second)
        { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector3 ToVector3ZisY(float depth) { return new Vector3(x, y, depth); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
    }
    public struct Color { public static Color black; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public class Renderer : Component { public bool enabled = true; }
    public class Material : Object { }
    public class MeshRenderer : Renderer { public object material; }
    public class MeshFilter : Component { public Mesh mesh; }
    public class Mesh
    {
        public Vector3[] vertices;
        public int[] triangles;
        public Vector2[] uv;
        public Mesh() { if (FixtureWorld.failBalloonMesh) throw new InvalidOperationException("fixture balloon allocation failure"); }
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        {
            List<T> result = new List<T>();
            foreach (GameObject root in FixtureWorld.objects)
                if (root)
                    foreach (Component component in root.components)
                        if (component && component is T) result.Add(component as T);
            return result.ToArray();
        }
    }
}

public static class FixtureWorld
{
    public static readonly List<GameObject> objects = new List<GameObject>();
    private static readonly HashSet<Component> started = new HashSet<Component>();
    public static bool failBalloonMesh;
    public static int startCalls, encounters, notifications, distributions, combinations, grants, flagWrites;
    public static void Reset()
    {
        objects.Clear(); started.Clear(); failBalloonMesh = false;
        startCalls = encounters = notifications = distributions = combinations = grants = flagWrites = 0;
        Dungeonator.RoomHandler.unassignedInteractableObjects.Clear();
        Minimap.Instance = new Minimap();
        GameStatsManager.Instance = new GameStatsManager();
        GameManager.Instance = new GameManager();
        PickupObjectDatabase.items.Clear();
        RobotArmItem arm = Item<RobotArmItem>(GlobalItemIds.RobotArm, 0);
        RobotArmBalloonsItem balloons = Item<RobotArmBalloonsItem>(GlobalItemIds.RobotBalloons, 0);
        balloons.BalloonAttachPrefab = new GameObject().AddComponent<BalloonAttachmentDoer>();
        balloons.BalloonAttachPrefab.gameObject.AddComponent<tk2dSprite>();
        balloons.BalloonAttachPrefab.gameObject.scene = new UnityEngine.SceneManagement.Scene();
        PickupObjectDatabase.items.Add(GlobalItemIds.RobotArm, arm);
        PickupObjectDatabase.items.Add(GlobalItemIds.RobotBalloons, balloons);
    }
    public static T Item<T>(int pickupId, int scene) where T : PickupObject, new()
    {
        GameObject root = new GameObject();
        root.scene = new UnityEngine.SceneManagement.Scene { handle = scene };
        root.AddComponent<tk2dSprite>();
        root.AddComponent<Renderer>();
        root.AddComponent<SpeculativeRigidbody>();
        T item = root.AddComponent<T>();
        item.PickupObjectId = pickupId;
        return item;
    }
    public static GameObject Clone(GameObject original)
    {
        RobotArmItem arm = original.GetComponent<RobotArmItem>();
        if (arm != null) return Item<RobotArmItem>(arm.PickupObjectId, 1).gameObject;
        RobotArmBalloonsItem balloons = original.GetComponent<RobotArmBalloonsItem>();
        if (balloons != null)
        {
            RobotArmBalloonsItem clone = Item<RobotArmBalloonsItem>(balloons.PickupObjectId, 1);
            clone.BalloonAttachPrefab = balloons.BalloonAttachPrefab;
            return clone.gameObject;
        }
        if (original.GetComponent<BalloonAttachmentDoer>() != null)
        {
            GameObject clone = new GameObject();
            clone.AddComponent<BalloonAttachmentDoer>(); clone.AddComponent<tk2dSprite>();
            return clone;
        }
        throw new InvalidOperationException("Unexpected fixture prefab");
    }
    public static PlayerController Player()
    {
        PlayerController player = new GameObject().AddComponent<PlayerController>();
        player.GunPivot = new GameObject().transform;
        player.GunPivot.parent = player.transform;
        return player;
    }
    public static void StartFrame()
    {
        foreach (MonoBehaviour component in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
        {
            if (!component.enabled || !component.gameObject.activeInHierarchy || !component.gameObject.scene.IsValid()
                || !started.Add(component)) continue;
            MethodInfo start = component.GetType().GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            if (start != null) { startCalls++; start.Invoke(component, null); }
        }
    }
    public static bool Picked(PickupObject item)
    { return (bool)item.GetType().GetField("m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(item); }
    public static int Attachments(GameActor actor)
    {
        int count = 0;
        foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
            if (attachment.AttachTarget == actor) count++;
        return count;
    }
}

public enum VectorConversions { Floor }
public struct IntVector2 { public int x, y; }
public class PickupIdentifierAttribute : Attribute { }
public interface IPlayerInteractable { }
public class tk2dBaseSprite : Component { public bool outlined; }
public class tk2dSprite : tk2dBaseSprite { }
public static class SpriteOutlineManager
{
    public static void AddOutlineToSprite(tk2dBaseSprite sprite, Color color) { sprite.outlined = true; }
    public static void RemoveOutlineFromSprite(tk2dBaseSprite sprite, bool deparent = false) { sprite.outlined = false; }
}
public class SpeculativeRigidbody : MonoBehaviour
{
    public delegate void OnTriggerDelegate(SpeculativeRigidbody other, SpeculativeRigidbody source, CollisionData collision);
    public OnTriggerDelegate OnTriggerCollision;
}
public class CollisionData { }
public class BraveBehaviour : MonoBehaviour
{
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    protected virtual void OnDestroy() { }
}
public class PickupObject : BraveBehaviour
{
    public int PickupObjectId;
    public bool PreventSaveSerialization;
    public virtual void Pickup(PlayerController player) { throw new InvalidOperationException("unexpected ordinary pickup"); }
    public void HandleEncounterable(PlayerController player) { FixtureWorld.encounters++; }
}
public class Gun : PickupObject { public List<int> DuctTapeMergedGunIDs; }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class DebrisObject : MonoBehaviour { }
public class GameActor : BraveBehaviour { }
public class AIActor : GameActor { public readonly List<PickupObject> AdditionalSimpleItemDrops = new List<PickupObject>(); }
public partial class BalloonAttachmentDoer : MonoBehaviour { }
public partial class BasicInteractItemGiver : BraveBehaviour, IPlayerInteractable { }
public enum GungeonFlags { NONE, META_SHOP_EVER_SEEN_ROBOT_ARM, META_SHOP_DELIVERED_ROBOT_ARM }
public class GameStatsManager
{
    public static GameStatsManager Instance;
    public int CurrentRobotArmFloor = 5;
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public bool GetFlag(GungeonFlags flag) { return flags.Contains(flag); }
    public void SetFlag(GungeonFlags flag, bool value)
    { FixtureWorld.flagWrites++; if (value) flags.Add(flag); else flags.Remove(flag); }
}
public static class RobotArmQuestController
{
    public static void CombineBalloonsWithArm(PickupObject balloons, PickupObject arm, PlayerController player)
    { FixtureWorld.combinations++; throw new InvalidOperationException("Combination must not run during recovery"); }
}
public static class GlobalItemIds { public static int RobotArm = 415, RobotBalloons = 416; }
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject item; return items.TryGetValue(id, out item) ? item : null; }
}
public static class LootEngine
{
    public static void TryGivePrefabToPlayer(GameObject prefab, PlayerController player, bool attemptForce)
    { FixtureWorld.grants++; UnityEngine.Object.Instantiate(prefab).GetComponent<PickupObject>().Pickup(player); }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject owner) { FixtureWorld.notifications++; } }
public static class BraveResources
{
    public static object Load(string name, string extension = null)
    { return extension == ".mat" ? (object)new Material() : new GameObject(); }
}
public class Minimap
{
    public static Minimap Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public readonly HashSet<GameObject> icons = new HashSet<GameObject>();
    public GameObject RegisterRoomIcon(Dungeonator.RoomHandler room, GameObject prefab)
    { GameObject icon = new GameObject(); icons.Add(icon); return icon; }
    public void DeregisterRoomIcon(Dungeonator.RoomHandler room, GameObject icon) { icons.Remove(icon); UnityEngine.Object.Destroy(icon); }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public void UpdatePlayerConsumables(Consumables consumables) { FixtureWorld.notifications++; }
}
namespace Dungeonator
{
    public enum CellType { FLOOR, PIT }
    public class CellData { public CellType type; }
    public class RoomHandler
    {
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public readonly HashSet<IPlayerInteractable> interactables = new HashSet<IPlayerInteractable>();
        public void RegisterInteractable(IPlayerInteractable item) { interactables.Add(item); }
        public void DeregisterInteractable(IPlayerInteractable item) { interactables.Remove(item); }
    }
    public class DungeonData
    {
        public readonly RoomHandler room = new RoomHandler();
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return true; }
        public CellData this[int horizontal, int vertical] { get { return new CellData(); } }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return room; }
        public void DistributeComplexSecretPuzzleItems(List<PickupObject> items, RoomHandler room, bool preferSignatureEnemies)
        { FixtureWorld.distributions++; }
    }
    public class Dungeon : Component { public DungeonData data = new DungeonData(); }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers { get { return Resources.FindObjectsOfTypeAll<PlayerController>(); } }
    public Dungeonator.Dungeon Dungeon = new GameObject().AddComponent<Dungeonator.Dungeon>();
    public static void BroadcastRoomFsmEvent(string name, Dungeonator.RoomHandler room) { FixtureWorld.notifications++; }
}
public enum PlayableCharacters { Pilot }
public enum ChallengeModeType { None }
public class Bloodthirst : MonoBehaviour { }
public class HealthHaver
{
    public float Armor;
    public float GetCurrentHealth() { return 3f; }
}
public class Consumables { public int KeyBullets, Currency; }
public class GunInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public class PlayerStats
{
    public enum StatType { Health }
    public void ToNextLevel() { }
}
public class StatModifier
{
    public enum ModifyMethod { Additive }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
    public bool ignoredForSaveData;
    public bool isMeatBunBuff;
}
public partial class PlayerController : GameActor
{
    public Transform GunPivot;
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    public GunInventory inventory = new GunInventory();
    public HealthHaver healthHaver = new HealthHaver();
    public Consumables carriedConsumables = new Consumables();
    public PlayerStats stats = new PlayerStats();
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun, HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks, DeathsThisRun;
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public Dungeonator.RoomHandler CurrentRoom { get { return GameManager.Instance.Dungeon.data.room; } }
    private object m_currentRoom, m_lastInteractionTarget;
    private readonly List<int> m_bellygeonDepressedTiles = new List<int>();
    private readonly List<float> m_bellygeonDepressedTileTimers = new List<float>();
    public void BloopItemAboveHead(tk2dBaseSprite sprite, string text) { FixtureWorld.notifications++; }
    public void WarpToPoint(Vector2 position, bool first, bool second) { transform.position = position; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int NpcJailKeyId = 392;
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { }
        private sealed class NpcGunslingTask { }
        private static void RestoreNpcGunslingTasks(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling tasks are outside the Ox fixture.");
        }
        private static void CleanupNpcGunslingRestore(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling task cleanup is outside the Ox fixture.");
        }
        private sealed class NpcShopPersonal { }
        private sealed class NpcShopRecovery { public NpcShopPersonal personal; }
        private static void RestoreNpcShopPersonal(PlayerController player, NpcShopPersonal saved)
        { if (saved != null) throw new NotSupportedException("No personal shop state in Ox fixture"); }
        private void RestoreNpcShopRecovery(ClientJournalRestore restore)
        { if (restore.snapshot.shop != null) throw new NotSupportedException("No shop state in Ox fixture"); }
        private void CancelNpcShopRecovery(ClientJournalRestore restore) { }
        private ClientJournalRestore pendingTeleporterJournalPosition;
        public static EtgMultiplayerPlugin Instance;
        private const byte RecoveryKindNpcHost = 4;
        private const ushort NpcHostJournalFormat = 2;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void AssertNpcTradeInventoryCapture() { }
        private void RestoreNpcOxSources(ClientJournalRestore restore) { }
        private static int CaptureRecoveryChallengeMode() { return 0; }
        private static PickupState CapturePickupStateCore(PickupObject item)
        { throw new NotSupportedException("Ordinary equipment capture is outside the Ox fixture"); }
        private sealed class ClientRecoveryJournal
        {
            public Guid identity, host, incomeBranch;
            public byte slot;
            public uint epoch, hitSequence;
            public int floor, nextDrop;
            public Vector2 position;
            public RecoveryInventory inventory;
            public readonly List<NpcGunslingTask> gunslingTasks = new List<NpcGunslingTask>();
            public NpcShopRecovery shop;
            public readonly List<int> grants = new List<int>();
            public readonly List<int> drops = new List<int>();
        }
        private sealed class FixtureWallet { public Guid PendingBaselineId; }
        private sealed class FixtureVitals { public int deaths; }
        private sealed class PendingDrop { }
        private sealed class ClientJournalRestore
        {
            public PlayerController player;
            public ClientRecoveryJournal snapshot, journal;
            public int floor;
            public bool started, completed, failed;
            public bool positionPending;
            public Vector2 positionBeforeRoomReplay;
            public readonly List<GameObject> created = new List<GameObject>();
            public readonly Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
            public object contributions, trades;
            public FixtureWallet wallet = new FixtureWallet(), walletAfter = new FixtureWallet();
            public FixtureVitals vitals = new FixtureVitals();
        }
        private const int ClientJournalRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private bool clientJournalRestoreActive, clientRecoveryInventoryPrepared, incomeBaselineInstalled, incomeWalletRestored;
        private object clientInventoryPreparation;
        private readonly Guid participantId = Guid.NewGuid(), fixtureHost = Guid.NewGuid();
        private readonly uint sessionEpoch = 3;
        private readonly byte mySlot = 1;
        private int myFloor = 4, nextDropId, inventoryApplies, renewals;
        private uint nextHitSequence;
        private Guid incomeBaselineId, incomeBranchAuthority;
        private FixtureVitals localVitals;
        private bool failManagedInstall;
        private Guid ParticipantForSlot(int slot) { return fixtureHost; }
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        {
            if (journal.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling tasks are outside the Ox fixture.");
            ClientRecoveryJournal snapshot = new ClientRecoveryJournal {
                inventory = DecodeRecoveryInventory(EncodeRecoveryInventory(journal.inventory)), floor = journal.floor,
                position = journal.position, nextDrop = journal.nextDrop, hitSequence = journal.hitSequence, incomeBranch = journal.incomeBranch };
            snapshot.grants.AddRange(journal.grants);
            return new ClientJournalRestore { journal = journal, snapshot = snapshot, player = player, floor = myFloor };
        }
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player) { }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory) { inventoryApplies++; }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore) { }
        private void StageClientRecoveryDrops(ClientJournalRestore restore) { }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return restore.floor == myFloor; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player)
        { return myFloor > restore.floor; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player)
        { restore.floor = myFloor; renewals++; }
        private void InstallNpcContributionRecords(object records)
        { if (failManagedInstall) throw new InvalidOperationException("fixture post-Ox install failure"); }
        private void InstallLocalNpcTrades(object records) { }
        private static void InstallRecoveryWallet(FixtureWallet wallet, FixtureWallet after) { }
        private void LogBoth(string message) { Console.WriteLine("PRODUCT " + message); }

        private static int cases, checks, failures, infrastructure;
        private static string currentCase;
        private static void Check(bool condition, string detail)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + ": " + detail);
        }
        private static void Run(string name, Action test)
        {
            cases++; currentCase = name;
            try { test(); }
            catch (Exception error) { infrastructure++; Console.WriteLine("INFRA " + name + ": " + error); }
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            FixtureWorld.Reset();
            Instance = new EtgMultiplayerPlugin();
            GameManager.Instance.PrimaryPlayer = FixtureWorld.Player();
            return Instance;
        }
        private ClientRecoveryJournal Journal(byte flags)
        {
            RecoveryInventory inventory = CaptureRecoveryInventory(GameManager.Instance.PrimaryPlayer);
            inventory.flags = flags;
            return new ClientRecoveryJournal { identity = participantId, host = fixtureHost, epoch = sessionEpoch,
                slot = mySlot, floor = myFloor, inventory = DecodeRecoveryInventory(EncodeRecoveryInventory(inventory)) };
        }
        private static PickupObject NativeHolding(PlayerController player, byte bit)
        {
            int id = bit == 0x40 ? GlobalItemIds.RobotArm : GlobalItemIds.RobotBalloons;
            PickupObject item = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(id).gameObject).GetComponent<PickupObject>();
            item.gameObject.AddComponent<DebrisObject>();
            FixtureWorld.StartFrame();
            item.Pickup(player);
            return item;
        }
        private static BasicInteractItemGiver Giver(int id, int scene, bool destroy)
        {
            GameObject root = new GameObject();
            root.scene = new UnityEngine.SceneManagement.Scene { handle = scene };
            root.AddComponent<tk2dSprite>();
            BasicInteractItemGiver giver = root.AddComponent<BasicInteractItemGiver>();
            giver.pickupIdToGive = id;
            giver.destroyThisOnAcquisition = destroy;
            giver.flagToSetOnAcquisition = GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM;
            return giver;
        }
        private static byte[] LegacyInventory()
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write((byte)0); writer.Write((byte)0x3f);
                writer.Write(0); writer.Write(0); writer.Write(3f); writer.Write(0f);
                writer.Write(2); writer.Write(17); writer.Write(1); writer.Write(-1); writer.Write(-1);
                writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)0);
                return stream.ToArray();
            }
        }
        private static void CheckSilent(int flags, int notices, int distributions, int encounters)
        {
            Check(FixtureWorld.flagWrites == flags && FixtureWorld.notifications == notices
                && FixtureWorld.distributions == distributions && FixtureWorld.encounters == encounters
                && FixtureWorld.combinations == 0 && FixtureWorld.grants == 0
                && GameStatsManager.Instance.CurrentRobotArmFloor == 5,
                "recovery performs no Pickup, combination, encounter, grant, flag or quest progression");
        }
        private static void RestoreHeld(byte bit)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PlayerController before = GameManager.Instance.PrimaryPlayer;
            NativeHolding(before, bit);
            RecoveryInventory captured = CaptureRecoveryInventory(before);
            Check((captured.flags & 0xc0) == bit, "real capture observes native additionalItems");
            byte[] disk = PackRecoveryFile(2, EncodeRecoveryInventory(captured));
            Check(BitConverter.ToUInt16(disk, 4) == 12, "existing client disk framing stays version 12");
            int flags = FixtureWorld.flagWrites, notices = FixtureWorld.notifications;
            int distributions = FixtureWorld.distributions, encounters = FixtureWorld.encounters;
            foreach (PickupObject item in before.additionalItems) UnityEngine.Object.Destroy(item.gameObject);
            foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
                if (attachment.AttachTarget == before) UnityEngine.Object.Destroy(attachment.gameObject);
            UnityEngine.Object.Destroy(before.gameObject);
            PlayerController player = FixtureWorld.Player();
            GameManager.Instance.PrimaryPlayer = player;
            ClientRecoveryJournal journal = plugin.Journal(0);
            journal.inventory = DecodeRecoveryInventory(UnpackRecoveryFile(2, disk));
            plugin.RestoreClientJournalTransaction(journal);
            Check(CaptureNpcOxItems(player) == bit && player.additionalItems.Count == 1, "same-floor new player regains only the saved item");
            PickupObject held = player.additionalItems.Count == 1 ? player.additionalItems[0] : null;
            Check(held != null && FixtureWorld.Picked(held) && !held.enabled && !held.specRigidbody.enabled && !held.renderer.enabled
                && held.transform.parent == player.GunPivot && !held.sprite.outlined,
                "picked state, hidden collision/render and real Acquire parenting restored");
            int starts = FixtureWorld.startCalls;
            FixtureWorld.StartFrame();
            Check(held != null && FixtureWorld.startCalls == starts && Minimap.Instance.icons.Count == 0 && !held.sprite.outlined,
                "later Start cannot re-add an outline, icon or collision handler");
            Check(FixtureWorld.Attachments(player) == (bit == 0x80 ? 1 : 0), "balloon attachment belongs to the new player exactly once");
            plugin.RestoreClientJournalTransaction(journal);
            Check(player.additionalItems.Count == 1 && ReferenceEquals(player.additionalItems[0], held)
                && plugin.inventoryApplies == 1 && FixtureWorld.Attachments(player) == (bit == 0x80 ? 1 : 0),
                "repeated real transaction does not remount items or balloon");
            CheckSilent(flags, notices, distributions, encounters);
        }
        private static void SourceRetirement(byte bit)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            PlayerController other = FixtureWorld.Player();
            PickupObject otherHeld = NativeHolding(other, bit);
            PickupObject groundArm = FixtureWorld.Item<RobotArmItem>(415, 1);
            RobotArmBalloonsItem groundBalloons = FixtureWorld.Item<RobotArmBalloonsItem>(416, 1);
            groundBalloons.BalloonAttachPrefab = ((RobotArmBalloonsItem)PickupObjectDatabase.GetById(416)).BalloonAttachPrefab;
            PickupObject foreign = bit == 0x40 ? (PickupObject)FixtureWorld.Item<RobotArmItem>(415, 2)
                : FixtureWorld.Item<RobotArmBalloonsItem>(416, 2);
            PickupObject inactive = bit == 0x40 ? (PickupObject)FixtureWorld.Item<RobotArmItem>(415, 1)
                : FixtureWorld.Item<RobotArmBalloonsItem>(416, 1);
            inactive.gameObject.SetActive(false);
            BasicInteractItemGiver armGiver = Giver(415, 1, false);
            BasicInteractItemGiver balloonGiver = Giver(416, 1, false);
            BasicInteractItemGiver destroyGiver = Giver(bit == 0x40 ? 415 : 416, 1, true);
            BasicInteractItemGiver foreignGiver = Giver(bit == 0x40 ? 415 : 416, 2, false);
            BasicInteractItemGiver prefabGiver = Giver(bit == 0x40 ? 415 : 416, 0, false);
            AIActor carrier = new GameObject().AddComponent<AIActor>();
            carrier.AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(415));
            carrier.AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(416));
            AIActor unrelated = new GameObject().AddComponent<AIActor>();
            RobotArmBalloonsItem template = (RobotArmBalloonsItem)PickupObjectDatabase.GetById(416);
            template.AttachBalloonToGameActor(carrier);
            template.AttachBalloonToGameActor(unrelated);
            FixtureWorld.StartFrame();
            int flags = FixtureWorld.flagWrites, notices = FixtureWorld.notifications;
            int distributions = FixtureWorld.distributions, encounters = FixtureWorld.encounters;
            plugin.RestoreClientJournalTransaction(plugin.Journal(bit));
            Check((bit == 0x40 ? groundArm == null && groundBalloons != null : groundArm != null && groundBalloons == null)
                && inactive == null, "retires active and inactive matching ground sources only");
            Check(foreign != null && foreignGiver.enabled && prefabGiver.enabled && otherHeld != null
                && other.additionalItems.Contains(otherHeld), "other scene, database and another holder are preserved");
            Check(PickupObjectDatabase.GetById(415) != null && PickupObjectDatabase.GetById(416) != null
                && !FixtureWorld.Picked(PickupObjectDatabase.GetById(415)) && !FixtureWorld.Picked(PickupObjectDatabase.GetById(416)),
                "database assets remain unmodified");
            BasicInteractItemGiver retired = bit == 0x40 ? armGiver : balloonGiver;
            BasicInteractItemGiver retained = bit == 0x40 ? balloonGiver : armGiver;
            Check((bool)NpcGiverPicked.GetValue(retired) && !retired.enabled && retained.enabled && destroyGiver == null
                && !GameManager.Instance.Dungeon.data.room.interactables.Contains(retired),
                "matching giver retires without marking unrelated giver or acquisition flag");
            retired.Interact(player);
            Check(carrier.AdditionalSimpleItemDrops.Count == 1
                && NpcOxItemFlag(carrier.AdditionalSimpleItemDrops[0]) == (bit == 0x40 ? 0x80 : 0x40),
                "only saved type removed from regenerated enemy drop list");
            Check(FixtureWorld.Attachments(carrier) == (bit == 0x80 ? 0 : 1)
                && FixtureWorld.Attachments(unrelated) == 1
                && FixtureWorld.Attachments(other) == (bit == 0x80 ? 1 : 0),
                "only removed balloon carrier loses its source attachment");
            CheckSilent(flags, notices, distributions, encounters);
        }
        public static int Main()
        {
            Run("legacy disk zero high bits", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                byte[] legacy = LegacyInventory();
                RecoveryInventory inventory = DecodeRecoveryInventory(UnpackRecoveryFile(2, PackRecoveryFile(2, legacy)));
                Check(legacy.Length == 46 && inventory != null && inventory.flags == 0x3f
                    && inventory.keys == 2 && inventory.currency == 17 && inventory.blanks == 1,
                    "old-layout inventory survives unchanged file framing and real decoder");
                PickupObject ground = FixtureWorld.Item<RobotArmItem>(415, 1);
                PickupObject balloons = FixtureWorld.Item<RobotArmBalloonsItem>(416, 1);
                BasicInteractItemGiver giver = Giver(415, 1, false);
                AIActor carrier = new GameObject().AddComponent<AIActor>();
                carrier.AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(415));
                carrier.AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(416));
                ClientRecoveryJournal journal = plugin.Journal(0);
                journal.inventory = inventory;
                plugin.RestoreClientJournalTransaction(journal);
                Check(ground != null && balloons != null && giver.enabled && carrier.AdditionalSimpleItemDrops.Count == 2
                    && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0,
                    "zero high bits neither invent holding nor retire sources");
            });
            Run("capture uses live types rather than IDs", delegate {
                Fresh();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.AcquirePuzzleItem(FixtureWorld.Item<PassiveItem>(415, 1));
                PickupObject retired = FixtureWorld.Item<RobotArmItem>(415, 1);
                player.AcquirePuzzleItem(retired);
                UnityEngine.Object.Destroy(retired.gameObject);
                FixtureWorld.Item<RobotArmBalloonsItem>(416, 1);
                Check(CaptureRecoveryInventory(player).flags == 0,
                    "same-ID ordinary item, destroyed holding and unowned ground are not captured as Ox");
            });
            Run("arm native holding restart", delegate { RestoreHeld(0x40); });
            Run("balloon native holding restart", delegate { RestoreHeld(0x80); });
            Run("arm source retirement", delegate { SourceRetirement(0x40); });
            Run("balloon source retirement", delegate { SourceRetirement(0x80); });
            Run("cross-floor and prepared inventory", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                ClientRecoveryJournal journal = plugin.Journal(0xc0);
                journal.floor--;
                plugin.clientRecoveryInventoryPrepared = true;
                plugin.clientInventoryPreparation = new object();
                PickupObject ground = FixtureWorld.Item<RobotArmItem>(415, 1);
                plugin.RestoreClientJournalTransaction(journal);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && ground != null
                    && plugin.inventoryApplies == 0 && FixtureWorld.Attachments(GameManager.Instance.PrimaryPlayer) == 0,
                    "cross-floor transaction neither installs Ox nor consumes new-floor source after preload");
            });
            Run("same player existing holding", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                PickupObject existing = NativeHolding(player, 0x80);
                ClientRecoveryJournal journal = plugin.Journal(0x80);
                plugin.RestoreClientJournalTransaction(journal);
                Check(player.additionalItems.Count == 1 && ReferenceEquals(player.additionalItems[0], existing)
                    && FixtureWorld.Attachments(player) == 1, "existing held object and attachment are reused");
            });
            Run("both held bits do not combine", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.AcquirePuzzleItem(FixtureWorld.Item<PassiveItem>(999, 1));
                plugin.RestoreClientJournalTransaction(plugin.Journal(0xc0));
                Check(player.additionalItems.Count == 3 && CaptureNpcOxItems(player) == 0xc0
                    && FixtureWorld.Attachments(player) == 1, "two saved types mount without combining or removing unrelated additional item");
                CheckSilent(0, 0, 0, 0);
            });
            Run("native floor clear after completed restore", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                ClientRecoveryJournal journal = plugin.Journal(0x40);
                plugin.RestoreClientJournalTransaction(journal);
                player.ClearPerLevelData();
                plugin.myFloor++;
                plugin.RestoreClientJournalTransaction(journal);
                Check(player.additionalItems.Count == 0 && CaptureRecoveryInventory(player).flags == 0
                    && plugin.inventoryApplies == 1 && plugin.renewals == 1,
                    "native per-level clear stays empty when transaction takes its renewal branch");
            });
            Run("failed attachment uses transaction cleanup", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                ClientRecoveryJournal journal = plugin.Journal(0x80);
                FixtureWorld.failBalloonMesh = true;
                bool failed = false;
                try { plugin.RestoreClientJournalTransaction(journal); }
                catch (InvalidOperationException error) { failed = error.Message == "fixture balloon allocation failure"; }
                Check(failed && plugin.clientJournalRestores[player].failed && player.additionalItems.Count == 0
                    && FixtureWorld.Attachments(player) == 0, "created item and attachment removed from failed attempt");
                if (!failed) return;
                FixtureWorld.failBalloonMesh = false;
                GameManager.Instance.PrimaryPlayer = FixtureWorld.Player();
                plugin.RestoreClientJournalTransaction(journal);
                Check(CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) == 0x80,
                    "fresh player retries through real transaction after failed attempt");
            });
            Run("later transaction failure cleans attached state", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                plugin.failManagedInstall = true;
                bool failed = false;
                try { plugin.RestoreClientJournalTransaction(plugin.Journal(0x80)); }
                catch (InvalidOperationException error) { failed = error.Message == "fixture post-Ox install failure"; }
                Check(failed && player.additionalItems.Count == 0 && FixtureWorld.Attachments(player) == 0
                    && Resources.FindObjectsOfTypeAll<MeshFilter>().Length == 0,
                    "existing failure cleanup removes acquired item, initialized balloon and its native string object");
            });
            Console.WriteLine("NPC-OX-RECOVERY cases=" + cases + " checks=" + checks + " failures=" + failures + " infrastructure=" + infrastructure);
            return infrastructure != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
