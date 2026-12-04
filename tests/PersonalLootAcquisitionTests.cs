using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public bool destroyed;
        public int GetInstanceID() { return instanceId; }
        public static bool operator ==(Object first, Object second)
        {
            return (ReferenceEquals(first, null) || first.destroyed)
                ? (ReferenceEquals(second, null) || second.destroyed) : ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public static implicit operator bool(Object value) { return value != null; }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        {
            PickupObject original = source.GetComponent<PickupObject>();
            if (!(original is PassiveItem)) throw new NotSupportedException("Only passive item spawning is exercised.");
            PassiveItem copy = new PassiveItem { PickupObjectId = original.PickupObjectId, quality = original.quality };
            copy.primitives.AddRange(original.primitives);
            copy.transform.position = position;
            return copy.gameObject;
        }
        public static GameObject Instantiate(GameObject source) { throw new NotSupportedException("Pickup VFX is outside this fixture."); }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public readonly List<Component> components = new List<Component>();
        public bool activeInHierarchy = true;
        public void SetActive(bool value) { activeInHierarchy = value; }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components)
                if (component != null && component is T) return component as T;
            return null;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Component() { new GameObject().Attach(this); }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : class { return GetComponent<T>(); }
    }
    public class Transform { public Vector3 position, localPosition; public Transform parent; }
    public class Renderer { public bool enabled = true; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3 { x = value.x, y = value.y }; }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Min(maximum, Math.Max(minimum, value)); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public static class Random { public static int Range(int minimum, int maximum) { return minimum; } }
}
namespace Dungeonator
{
    public class Dungeon { public static bool IsGenerating; public int BossMasteryTokenItemId = 501; public object data; }
    public class RoomHandler
    {
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public bool IsRegistered(IPlayerInteractable item) { return unassignedInteractableObjects.Contains(item); }
        public void RegisterInteractable(IPlayerInteractable item) { unassignedInteractableObjects.Add(item); }
        public void DeregisterInteractable(IPlayerInteractable item) { unassignedInteractableObjects.Remove(item); }
    }
}
public static class PositionExtensions
{
    private static readonly RoomHandler room = new RoomHandler();
    public static RoomHandler GetAbsoluteRoom(this Vector2 value) { return room; }
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return room; }
    public static Vector2 XY(this Vector3 value) { return value; }
}
public interface IPlayerInteractable { }
public class PickupObject : Component, IPlayerInteractable
{
    public enum ItemQuality { EXCLUDED = -100, SPECIAL = -50, COMMON = 0, D, C, B, A, S }
    public int PickupObjectId, nativePickupCalls;
    public ItemQuality quality;
    public ContentSource contentSource;
    public bool HasBeenStatProcessed, HasProcessedStatMods, IgnoredByRat, ClearIgnoredByRatFlagOnPickup;
    public readonly List<object> primitives = new List<object>();
    public readonly Renderer renderer = new Renderer();
    public readonly tk2dSprite sprite = new tk2dSprite();
    public EncounterTrackable encounterTrackable;
    public virtual void Pickup(PlayerController player) { throw new NotSupportedException(); }
    public virtual void MidGameSerialize(List<object> values) { values.AddRange(primitives); }
    public virtual void MidGameDeserialize(List<object> values) { primitives.Clear(); primitives.AddRange(values); }
    public void OnSharedPickup() { nativePickupCalls++; }
    public void GetRidOfMinimapIcon() { }
    public bool ShouldBeDestroyedOnExistence() { return false; }
    public void HandleLootMods(PlayerController player) { }
    public void HandleEncounterable(PlayerController player) { }
}
public partial class PassiveItem : PickupObject
{
    protected bool m_pickedUpThisRun;
    public bool m_pickedUp, m_isBeingEyedByRat, ItemSpansBaseQualityTiers, ItemRespectsHeartMagnificence;
    public bool suppressPickupVFX = true;
    public PlayerController m_owner;
    public Action<PlayerController> OnPickedUp;
    public int ArmorToGainOnInitialPickup;
    public object m_alienPickupColor;
    public StatModifier[] passiveStatModifiers = new StatModifier[0];
}
public class Gun : PickupObject
{
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, IsMinusOneGun, CanBeDropped, CanBeSold;
    public int ammo, ClipShotsRemaining, ClipCapacity;
    public List<int> DuctTapeMergedGunIDs;
    public DebrisObject DropGun(float force) { throw new NotSupportedException(); }
}
public class ChestTeleporterItem : PlayerItem { }
public class PlayerItem : PickupObject
{
    protected bool m_pickedUpThisRun;
    public bool ForceAsExtant;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
}
public class MetronomeItem : PassiveItem { }
public class SpiceItem : PassiveItem { }
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full, Spread, Other } public AmmoPickupMode mode; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public class RewardPedestal : Component { }
public class Chest : Component { }
public class DebrisObject : Component { public bool Static; public Action<DebrisObject> OnGrounded; }
public class SquishyBounceWiggler : Component { }
public class EncounterTrackable : Component
{
    public static bool SuppressNextNotification;
    public bool m_doNotificationOnEncounter;
    public bool PrerequisitesMet() { return true; }
}
public class tk2dBaseSprite { public enum Anchor { MiddleCenter } }
public class tk2dSprite : Component
{
    public Vector3 WorldCenter;
    public void PlaceAtPositionByAnchor(Vector3 position, tk2dBaseSprite.Anchor anchor) { }
    public void UpdateZDepth() { }
}
public static class SpriteOutlineManager { public static void RemoveOutlineFromSprite(tk2dSprite sprite, bool deparent) { } }
public class GameUIRoot
{
    public static readonly GameUIRoot Instance = new GameUIRoot();
    public bool BossHealthBarVisible;
    public readonly NotificationController notificationController = new NotificationController();
    public void AddPassiveItemToDock(PassiveItem item, PlayerController player) { }
}
public class NotificationController { public void DoNotification(EncounterTrackable encounter, bool onlyIfSynergy) { } }
public static class ResourceCache { public static object Acquire(string path) { throw new NotSupportedException(); } }
public static class PileOfDarkSoulsPickup { public static bool IsPileOfDarkSoulsPickup; }
public static class PlatformInterface { public static void SetAlienFXColor(object color, float duration) { } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public static class DuctTapeItem { public static void DuctTapeGuns(Gun source, Gun target) { throw new NotSupportedException(); } }
public class StatModifier { public PlayerStats.StatType statToBoost; public float amount; }
public class PlayerStats
{
    public enum StatType { Health }
    public int recalculations;
    public void RecalculateStats(PlayerController player) { recalculations++; }
}
public class GunInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public class HealthHaver { public float Armor; }
public enum PlayableCharacters { Pilot, Robot }
public partial class PlayerController : Component
{
    public GunInventory inventory = new GunInventory();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Transform GunPivot = new Transform();
    public PlayableCharacters characterIdentity;
    public Vector3 CenterPosition { get { return Vector3.zero; } }
}
public class DungeonPrerequisite { public bool CheckConditionsFulfilled() { return true; } }
public class WeightedGameObject
{
    public GameObject gameObject;
    public float weight = 1;
    public DungeonPrerequisite[] additionalPrerequisites;
}
public class GenericLootTable
{
    public readonly List<WeightedGameObject> items = new List<WeightedGameObject>();
    public List<WeightedGameObject> GetCompiledRawItems() { return items; }
}
public class RewardManager
{
    public static float AdditionalHeartTierMagnificence;
    public int RobotMinCurrencyPerHealthItem, RobotMaxCurrencyPerHealthItem;
    public readonly GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
    public GameObject BowlerNotePostRainbow;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public readonly RewardManager RewardManager = new RewardManager();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
    public bool InTutorial;
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { }
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly Dictionary<int, PickupObject> entries = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        PickupObject pickup;
        return Instance.entries.TryGetValue(id, out pickup) ? pickup : null;
    }
}
public static class LootEngine
{
    public static int spawns;
    public static DebrisObject SpawnItem(GameObject source, Vector2 position, Vector2 direction, float force,
        bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost)
    {
        spawns++;
        GameObject root = UnityEngine.Object.Instantiate(source, position, Quaternion.identity);
        DebrisObject debris = new DebrisObject();
        root.Attach(debris);
        return debris;
    }
    public static void SpawnBowlerNote(GameObject prefab, Vector2 position, RoomHandler room, bool doPoof) { }
    public static void SpawnCurrency(Vector3 position, int amount) { throw new NotSupportedException(); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        private const int MaxPeers = 3, NpcJailKeyId = 392;
        private bool IsClient, spawningSharedPickup, applyingPickupGrant;
        private bool sessionStarted = true, hosting = true;
        private uint sessionEpoch = 1;
        private int myFloor = 1, hostFloorCounter = 1, nextPickupNetId = 1;
        private Guid participantId;
        private int definitions;
        private readonly Dictionary<int, Guid> slots = new Dictionary<int, Guid>();
        private readonly Dictionary<int, object> pickupOutcomes = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly CompatPickupWireMap pickupWireMap = null;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private Guid ParticipantForSlot(int slot) { Guid owner; return slots.TryGetValue(slot, out owner) ? owner : Guid.Empty; }
        private string ParticipantSlots() { return "fixture slots"; }
        private void LogBoth(string message) { }
        private void PublishPickupDefinition(NetPickup entry) { definitions++; }
        private static void AlignSharedPickup(NetPickup entry) { }
        private static void DetachPickupInteraction(PickupObject pickup) { }
        private static bool IsOwnedOrNonGroundPickup(PickupObject pickup)
        {
            return pickup == null || !pickup.gameObject.activeInHierarchy
                || GameManager.Instance.PrimaryPlayer.passiveItems.Contains(pickup as PassiveItem);
        }
        private bool HasHostPickupCapacity() { return true; }
        private static bool IsSecretRoom(RoomHandler room) { return false; }
        private static bool IsOpenedSecretRoom(RoomHandler room) { return false; }
        private void RecordClientSecretRoomSpawn(Vector2 position, int pickupId) { throw new NotSupportedException(); }
        private void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 position, int pickupId, PickupObject pickup)
        { throw new NotSupportedException(); }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { UnityEngine.Object.Destroy(pickup.gameObject); }
        private static void MarkAcquiredEquipmentEncountered(PickupObject pickup) { }
        private void EnsurePedestalView(NetPickup entry) { throw new NotSupportedException(); }
        private bool TryPersonalPedestalPosition(PersonalLootTemplate template, out Vector2 position) { throw new NotSupportedException(); }
        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner, byte variant, RewardPedestal pedestal)
        { throw new NotSupportedException(); }
        private void CommitHostPickup(NetPickup entry, byte slot) { throw new NotSupportedException("Other rainbow menu options are outside this fixture."); }
        private void CountMasteryTokenPickup(PlayerController player, PickupState state) { }
        private void ReportNpcInteractionError(Exception error) { Console.WriteLine("ACQUISITION_ERROR " + error); }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin Fresh(bool lateJoin)
        {
            GameManager.Instance = new GameManager();
            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            RoomHandler.unassignedInteractableObjects.Clear();
            LootEngine.spawns = 0;
            pickupAcquisition = null;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { pickupAcquisitionReady = true };
            plugin.participantId = new Guid("00000000-0000-0000-0000-000000000001");
            plugin.slots[0] = plugin.participantId;
            plugin.slots[1] = new Guid("00000000-0000-0000-0000-000000000002");
            if (!lateJoin) plugin.slots[2] = new Guid("00000000-0000-0000-0000-000000000003");
            return Instance = plugin;
        }
        private NetPickup ForOwner(Guid owner)
        {
            foreach (NetPickup entry in netPickupsById.Values)
                if (entry.owner == owner) return entry;
            throw new InvalidOperationException("Expected a materialized owner share.");
        }
        private static void RunScenario(bool rainbow, bool lateJoin)
        {
            string scenario = (rainbow ? "rainbow" : "fallback") + (lateJoin ? " late" : " connected");
            EtgMultiplayerPlugin plugin = Fresh(lateJoin);
            PassiveItem original = new PassiveItem { PickupObjectId = 1001, quality = PickupObject.ItemQuality.B,
                HasBeenStatProcessed = true, HasProcessedStatMods = true };
            original.primitives.Add(17);
            original.primitives.Add("personal-extra");
            PickupObjectDatabase.Instance.entries[original.PickupObjectId] = original;
            PickupState sourceState = CapturePickupState(original);
            RainbowLootGroup group = rainbow ? new RainbowLootGroup() : null;
            plugin.RegisterPersonalWorldLoot(original, sourceState, false, group);
            PersonalLootTemplate template = plugin.personalLootTemplates[0];
            NetPickup first = plugin.ForOwner(plugin.slots[1]);
            if (lateJoin)
            {
                Check(plugin.netPickupsById.Count == 2 && LootEngine.spawns == 1, scenario + " waits for C registration");
                plugin.CommitPickupSharing(first);
                plugin.slots[2] = new Guid("00000000-0000-0000-0000-000000000003");
                plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.personalLootBackfilled == 1, scenario + " backfills only new owner C");
            }
            NetPickup second = plugin.ForOwner(plugin.slots[2]);
            Check(plugin.netPickupsById.Count == 3 && LootEngine.spawns == 2, scenario + " materializes two remote shares");
            Check(!ReferenceEquals(first.pickup, second.pickup) && first.pickup.PickupObjectId == second.pickup.PickupObjectId,
                scenario + " has two physical instances of the same passive");
            Check(!ReferenceEquals(first.state, second.state) && !ReferenceEquals(first.state, sourceState)
                && !ReferenceEquals(second.state, sourceState), scenario + " has independent acquisition state per share");
            Check(first.state.kind == sourceState.kind && second.state.kind == sourceState.kind
                && first.state.pickupId == sourceState.pickupId && second.state.pickupId == sourceState.pickupId
                && first.state.flags == sourceState.flags && second.state.flags == sourceState.flags
                && first.state.extra.Count == 2 && second.state.extra.Count == 2
                && Equals(first.state.extra[0], 17) && Equals(second.state.extra[1], "personal-extra")
                && !ReferenceEquals(first.state.extra, second.state.extra), scenario + " preserves passive state and separates payload lists");
            if (rainbow) Check(plugin.personalRewardRolls.Count == 0, scenario + " preserves rainbow choice without reroll");
            else Check(ReferenceEquals(plugin.RollPersonalRewardState(sourceState, 1, template.token), sourceState)
                && ReferenceEquals(plugin.RollPersonalRewardState(sourceState, 2, template.token), sourceState),
                scenario + " exercises ordinary roll returning original state");
            plugin.CommitPickupSharing(first);
            plugin.CommitPickupSharing(second);
            Check(first.owner == Guid.Empty && second.owner == Guid.Empty && plugin.pickupSharesCommitted == 2
                && first.pickup.gameObject.activeInHierarchy && second.pickup.gameObject.activeInHierarchy,
                scenario + " shares both owner copies publicly");
            if (rainbow) Check(group.selectedOwners.Contains(plugin.slots[1]) && group.selectedOwners.Contains(plugin.slots[2]),
                scenario + " commits both owners rainbow choices");
            PlayerController host = GameManager.Instance.PrimaryPlayer;
            Check(plugin.TryAcquireSharedEquipment(first.state, first.pickup, host)
                && host.passiveItems.Contains((PassiveItem)first.pickup) && first.pickup.nativePickupCalls == 1,
                scenario + " host acquires first share through native passive Pickup");
            Check(plugin.TryAcquireSharedEquipment(first.state, null, host) && first.pickup.nativePickupCalls == 1
                && host.passiveItems.Count == 1, scenario + " first share retry remains exactly once");
            Check(plugin.TryAcquireSharedEquipment(second.state, second.pickup, host)
                && host.passiveItems.Count == 2 && host.passiveItems.Contains((PassiveItem)second.pickup)
                && second.pickup.nativePickupCalls == 1 && host.stats.recalculations == 2,
                scenario + " host acquires second share through a second native passive Pickup");
            Check(plugin.pickupAcquisitions.Count == 2 && plugin.pickupAcquisitions[first.state].completed
                && plugin.pickupAcquisitions[second.state].completed,
                scenario + " keeps separate completed acquisition receipts");
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Check(plugin.TryAcquireSharedEquipment(first.state, null, host)
                    && plugin.TryAcquireSharedEquipment(second.state, null, host)
                    && first.pickup.nativePickupCalls == 1 && second.pickup.nativePickupCalls == 1
                    && host.passiveItems.Count == 2 && host.stats.recalculations == 2,
                    scenario + " both share retries stay exactly once " + attempt);
            }
            int definitionsBefore = plugin.definitions;
            for (int tick = 0; tick < 3; tick++)
            {
                plugin.MaterializePersonalLoot(template, 1);
                plugin.MaterializePersonalLoot(template, 2);
                plugin.BackfillPersonalLootForLateJoins();
            }
            Check(plugin.netPickupsById.Count == 3 && LootEngine.spawns == 2
                && plugin.definitions == definitionsBefore && template.materializedOwners.Count == 3
                && plugin.personalWorldLootCreated == 3, scenario + " repeated backfill never rematerializes existing shares");
        }
        public static int Main()
        {
            try
            {
                RunScenario(true, false);
                RunScenario(false, false);
                RunScenario(true, true);
                RunScenario(false, true);
            }
            catch (Exception error) { failures++; Console.WriteLine("UNHANDLED " + error); }
            Console.WriteLine("PERSONAL-LOOT-ACQUISITION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
