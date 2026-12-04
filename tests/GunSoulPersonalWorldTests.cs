using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        internal bool destroyed;
        internal static readonly List<Object> pendingDestroy = new List<Object>();
        public int GetInstanceID() { return instanceId; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null);
            bool rightNull = ReferenceEquals(right, null);
            if (leftNull && rightNull) return true;
            if (leftNull) return right.destroyed;
            if (rightNull) return left.destroyed;
            return ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other)
        {
            if (!ReferenceEquals(other, null) && !(other is Object)) return false;
            return this == other as Object;
        }
        public override int GetHashCode() { return instanceId; }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        {
            if (source == null || source.factory == null) throw new InvalidOperationException("Missing fixture asset factory.");
            GameObject result = source.factory();
            result.transform.position = position;
            return result;
        }
        public static GameObject Instantiate(GameObject source) { return Instantiate(source, Vector3.zero, Quaternion.identity); }
        public static void Destroy(Object value) { if (value != null && !pendingDestroy.Contains(value)) pendingDestroy.Add(value); }
        public static void FlushDestroy()
        {
            foreach (Object value in pendingDestroy.ToArray())
            {
                GameObject root = value as GameObject;
                IEnumerable<Component> components = root != null ? root.components.ToArray() : new[] { value as Component };
                foreach (Component component in components)
                {
                    if (component == null) continue;
                    MethodInfo method = component.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (method != null) method.Invoke(component, null);
                }
                foreach (Component component in components) if (component != null) component.destroyed = true;
                value.destroyed = true;
            }
            pendingDestroy.Clear();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : class { return GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    }
    public class Transform
    {
        public Vector3 position, localPosition;
        public Transform parent;
    }
    public struct Scene : IEquatable<Scene>
    {
        private int handle;
        public static implicit operator Scene(int value) { return new Scene { handle = value }; }
        public bool IsValid() { return handle > 0; }
        public bool Equals(Scene other) { return handle == other.handle; }
        public override bool Equals(object other) { return other is Scene && Equals((Scene)other); }
        public override int GetHashCode() { return handle; }
        public static bool operator ==(Scene left, Scene right) { return left.Equals(right); }
        public static bool operator !=(Scene left, Scene right) { return !left.Equals(right); }
    }
    public partial class GameObject : Object
    {
        internal static readonly List<GameObject> all = new List<GameObject>();
        internal readonly List<Component> components = new List<Component>();
        public string name;
        public Scene scene = 1;
        public bool activeSelf = true;
        public readonly Transform transform = new Transform();
        public Func<GameObject> factory;
        public GameObject(string label = "object") { name = label; all.Add(this); }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            components.Add(component);
            if (activeSelf)
            {
                MethodInfo awake = typeof(T).GetMethod("Awake", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (awake != null) awake.Invoke(component, null);
            }
            return component;
        }
        public T GetComponent<T>() where T : class { return components.Where(value => value != null).OfType<T>().FirstOrDefault(); }
        public void SetActive(bool value) { activeSelf = value; }
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Component
        { return GameObject.all.Where(root => root != null).SelectMany(root => root.components).Where(value => value != null).OfType<T>().ToArray(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public Vector3 ToVector3() { return this; }
        public Vector3 ToVector3ZUp() { return this; }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2(Mathf.FloorToInt(x), Mathf.FloorToInt(y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2(Mathf.FloorToInt(x), Mathf.FloorToInt(y))); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public struct Color { public static Color black { get { return new Color(); } } }
    public static class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
    public static class Random { public static int Range(int minimum, int maximum) { throw new NotSupportedException("Robot first-pickup currency is outside this fixture."); } }
    public static class Debug { public static void LogError(string value) { throw new InvalidOperationException(value); } }
    public class Renderer : Component { public bool enabled = true; }
}
public enum VectorConversions { Floor }
public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector3 ToVector3() { return new Vector3(x, y, 0); }
    public static IntVector2 operator +(IntVector2 left, IntVector2 right) { return new IntVector2(left.x + right.x, left.y + right.y); }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.Equals(right); }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !left.Equals(right); }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object other) { return other is IntVector2 && Equals((IntVector2)other); }
    public override int GetHashCode() { return x * 397 ^ y; }
}
namespace Dungeonator
{
    public class Dungeon
    {
        public static bool IsGenerating;
        public readonly GameObject gameObject = new GameObject("dungeon");
        public DungeonData data = new DungeonData();
        public int BossMasteryTokenItemId = -1;
    }
    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public bool CheckInBoundsAndValid(IntVector2 cell) { return GetAbsoluteRoomFromPosition(cell) != null; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        { return rooms.Find(room => cell.x >= room.area.basePosition.x && cell.x < room.area.basePosition.x + 10 && cell.y >= room.area.basePosition.y && cell.y < room.area.basePosition.y + 10); }
    }
    public class RoomArea
    {
        public IntVector2 basePosition;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.EXIT;
        public PrototypeDungeonRoom.RoomSpecialSubCategory PrototypeRoomSpecialSubcategory;
    }
    public class RoomHandler
    {
        public bool WasEverSecretRoom;
        public SecretRoomManager secretRoomManager;
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public readonly RoomArea area = new RoomArea();
        public readonly HashSet<IPlayerInteractable> registered = new HashSet<IPlayerInteractable>();
        public bool IsRegistered(IPlayerInteractable value) { return registered.Contains(value); }
        public void DeregisterInteractable(IPlayerInteractable value) { registered.Remove(value); }
        public IntVector2 GetBestRewardLocation(IntVector2 size, Vector2 position, bool giveChestBuffer) { return area.basePosition + new IntVector2(2, 2); }
        public IntVector2 GetCenteredVisibleClearSpot(int width, int height, out bool success) { success = true; return area.basePosition + new IntVector2(3, 3); }
    }
}
public class SecretRoomManager { public bool IsOpen; }
public class PrototypeDungeonRoom
{
    public enum RoomCategory { SPECIAL, EXIT, SECRET }
    public enum RoomSpecialSubCategory { STANDARD_SHOP }
}
public interface IPlayerInteractable { }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel, InTutorial;
    public int CurrentLevelOverrideState;
    public RewardManager RewardManager = new RewardManager();
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { throw new NotSupportedException("Tutorial is outside this fixture."); }
}
public class RewardManager
{
    public static float AdditionalHeartTierMagnificence;
    public int RobotMinCurrencyPerHealthItem, RobotMaxCurrencyPerHealthItem;
}
public partial class HealthHaver
{
    private float m_curseHealthMaximum = float.MaxValue;
    private float currentHealth = 0.5f;
    private float maximumHealth = 5f;
    public float Armor;
    public bool IsDead { get { return currentHealth <= 0; } }
    public Action<float, float> OnHealthChanged;
    public Action<Vector2> OnPreDeath;
}
public class Consumables { public int Currency; }
public class SpeculativeRigidbody : Component { public Vector2 UnitBottomLeft; }
public class DebrisObject : MonoBehaviour { public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } } }
public class SquishyBounceWiggler : Component { }
public class tk2dBaseSprite : Component { public enum Anchor { MiddleCenter } }
public class tk2dSprite : tk2dBaseSprite
{
    public Vector2 WorldCenter { get { return transform.position; } }
    public void PlaceAtPositionByAnchor(Vector2 position, Anchor anchor) { transform.position = position; }
    public void UpdateZDepth() { }
}
public static class SpriteOutlineManager
{
    public static void RemoveOutlineFromSprite(tk2dSprite sprite, bool deparent = false) { }
    public static void AddOutlineToSprite(tk2dSprite sprite, Color color, float width) { }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject root) { } }
public static class PlatformInterface { public static void SetAlienFXColor(Color color, float duration) { } }
public class EncounterTrackable : Component
{
    public static bool SuppressNextNotification;
    public bool m_doNotificationOnEncounter;
}
public class Notifications { public void DoNotification(EncounterTrackable encounter, bool onlyIfSynergy = false) { } }
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public bool BossHealthBarVisible;
    public Notifications notificationController = new Notifications();
    public void AddPassiveItemToDock(PassiveItem item, PlayerController player) { }
    public void RemovePassiveItemFromDock(PassiveItem item) { }
}
public static class ResourceCache { public static UnityEngine.Object Acquire(string path) { throw new NotSupportedException("Pickup VFX unexpectedly requested."); } }
public class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public int registrations;
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body)
    { if (body == null) throw new InvalidOperationException("Bonfire prefab missing body."); registrations++; }
}
public class PlayerStats
{
    public enum StatType { Health }
    public void RecalculateStats(PlayerController player)
    { foreach (PassiveItem item in player.passiveItems) item.HasBeenStatProcessed = true; }
}
public class StatModifier { public PlayerStats.StatType statToBoost; public float amount; }
public enum PlayableCharacters { Pilot, Robot, Eevee }
public enum CustomSynergyType { THE_REAL_DARK_SOULS }
public partial class PlayerController : MonoBehaviour
{
    public int PlayerIDX = 7;
    public HealthHaver healthHaver = new HealthHaver();
    public Consumables carriedConsumables = new Consumables();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<int> startingPassiveItemIds = new List<int>();
    public PlayerStats stats = new PlayerStats();
    public Transform GunPivot = new Transform();
    public RoomHandler CurrentRoom;
    public PlayableCharacters characterIdentity;
    public bool IsDarkSoulsHollow, IsGhost, synergy = true;
    public Vector2 CenterPosition { get { return transform.position; } }
    public Vector2 LockedApproximateSpriteCenter { get { return transform.position; } }
    public Vector2 unadjustedAimPoint { get { return transform.position; } }
    public void HandleDarkSoulsHollowTransition(bool isHollow = true) { IsDarkSoulsHollow = isHollow; }
    public void ChangeGun(int direction) { }
    private void DontDontDestroyOnLoad(GameObject target) { target.transform.parent = null; }
    public bool HasActiveBonusSynergy(CustomSynergyType synergyType) { return synergy; }
}
public abstract partial class PickupObject : MonoBehaviour
{
    public int PickupObjectId;
    public bool PreventSaveSerialization, HasBeenStatProcessed, HasProcessedStatMods, PersistsOnDeath;
    public bool IsBeingSold, IgnoredByRat, ClearIgnoredByRatFlagOnPickup, ItemSpansBaseQualityTiers, ItemRespectsHeartMagnificence;
    protected Color m_alienPickupColor;
    public string DisplayName { get { return name; } }
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
    public EncounterTrackable encounterTrackable { get { return GetComponent<EncounterTrackable>(); } }
    public abstract void Pickup(PlayerController player);
    public virtual bool ShouldBeDestroyedOnExistence() { return false; }
    public bool CanActuallyBeDropped(PlayerController player) { return true; }
    protected virtual void Update() { }
    protected virtual void OnDestroy() { }
    protected void HandleLootMods(PlayerController player) { throw new NotSupportedException("A saved pile item must not run first-pickup rewards."); }
    protected void HandleEncounterable(PlayerController player) { throw new NotSupportedException("A saved pile item must not repeat its encounter."); }
}
public partial class PassiveItem : PickupObject, IPlayerInteractable
{
    protected bool m_pickedUp, m_pickedUpThisRun, m_isBeingEyedByRat;
    protected PlayerController m_owner;
    public bool suppressPickupVFX = true;
    public StatModifier[] passiveStatModifiers = new StatModifier[0];
    public int ArmorToGainOnInitialPickup;
    public Action<PlayerController> OnPickedUp, OnDisabled;
    public PlayerController Owner { get { return m_owner; } }
    public void GetRidOfMinimapIcon() { }
    public void RegisterMinimapIcon() { }
}
public partial class ExtraLifeItem : PassiveItem
{
    public enum ExtraLifeMode { ESCAPE_ROPE, DARK_SOULS, CLONE }
    public ExtraLifeMode extraLifeMode = ExtraLifeMode.DARK_SOULS;
    public bool DoesBonfireSynergy = true;
    public GameObject BonfireSynergyBonfire;
    private void HandlePreDeath(Vector2 direction) { throw new NotSupportedException("Death execution is outside the private-world fixture."); }
}
public partial class PileOfDarkSoulsPickup : PickupObject, IPlayerInteractable
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    protected override void OnDestroy() { base.OnDestroy(); }
}
public class ChestTeleporterItem : PlayerItem { }
public class PlayerItem : PickupObject
{
    protected bool m_pickedUpThisRun;
    public bool ForceAsExtant;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
    public override void Pickup(PlayerController player) { throw new NotSupportedException("Active items cannot be in a native Gun Soul pile."); }
    public void GetRidOfMinimapIcon() { }
}
public class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs;
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, IsMinusOneGun, CanBeDropped, CanBeSold;
    public int ammo, ClipShotsRemaining, ClipCapacity;
    public override void Pickup(PlayerController player) { throw new NotSupportedException("Guns cannot be in a native Gun Soul pile."); }
    public void GetRidOfMinimapIcon() { }
}
public class MetronomeItem : PassiveItem { }
public class CurrencyPickup : PlayerItem { public int currencyValue; public bool IsMetaCurrency; }
public class KeyBulletPickup : PlayerItem { public int numberKeyBullets; }
public class HealthPickup : PlayerItem { public float healAmount; public int armorAmount; }
public class AmmoPickup : PlayerItem { public enum AmmoPickupMode { All, Current, Spread } public AmmoPickupMode mode; }
public class SilencerItem : PlayerItem { }
public class NPCCellKeyItem : PlayerItem { public bool IsBeingDestroyed; }
public static class DuctTapeItem { public static void DuctTapeGuns(Gun source, Gun target) { throw new NotSupportedException(); } }
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> entries = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int identifier) { PickupObject value; entries.TryGetValue(identifier, out value); return value; }
}
public static class BraveResources
{
    public static GameObject pilePrefab;
    public static UnityEngine.Object Load(string path)
    { if (path != "Global Prefabs/PileOfSouls") throw new NotSupportedException(path); return pilePrefab; }
}
public static class LootEngine
{
    public static DebrisObject DropItemWithoutInstantiating(GameObject root, Vector2 position, Vector2 direction, float force)
    {
        root.transform.parent = null;
        root.transform.position = position;
        PassiveItem item = root.GetComponent<PassiveItem>();
        RoomHandler.unassignedInteractableObjects.Add(item);
        return root.GetComponent<DebrisObject>() ?? root.AddComponent<DebrisObject>();
    }
    public static void DoDefaultSynergyPoof(Vector2 position) { }
    public static void SpawnCurrency(Vector2 position, int amount) { throw new NotSupportedException("Pile pickup must not mint income."); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        private bool sessionStarted = true, IsClient = true, localDowned, localGunSoulWaiting, applyingRecovery, applyingPickupGrant;
        private bool ClientRecoveryBlocked, CheckpointLocalBlocked, settlementPending, settlementFinalized, hosting;
        private int myFloor = 3, hostFloorCounter = 3, mySlot = 2, localGunSoulCursedMaximum;
        private uint sessionEpoch = 4;
        private CompatPickupWireMap pickupWireMap;
        private GameObject observedGunSoulBonfire;
        private RoomHandler networkGunSoulBonfire;
        private byte[] pendingGunSoulBonfire;
        private float gunSoulBonfireSendAt;
        private Guid participantId = Guid.NewGuid();
        private static long pickupDetachOutOfBounds, pickupDetachIndexed, pickupDetachRoomsAvoided, pickupDetachNotRegistered;
        private static long pickupDetachFallbacks, pickupDetachRoomsScanned;
        private long pickupUnregisterIndexed, pickupUnregisterEntriesAvoided;
        private long pickupUnregisterFallbacks, pickupUnregisterEntriesScanned;
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private sealed class PendingDrop { public LocalDrop escrow; }
        private sealed class LocalDrop { public PickupObject pickup; }
        private sealed class NetPickup
        {
            public int netId, pickupObjectId, groundObjectId;
            public byte pedestalVariant;
            public Guid owner;
            public PickupObject pickup;
            public PickupState state;
            public bool claimed, pendingClaim;
        }
        private sealed class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
        private static class ArkController { public static bool IsResettingPlayers; }
        private static NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
        private bool CanUseLocalNpc(PlayerController player) { throw new NotSupportedException(); }
        private void ResetCoinPickupLatch(CurrencyPickup coin) { throw new NotSupportedException(); }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { }
        private void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted) { }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool allowed) { return allowed; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool reward) { throw new NotSupportedException(); }
        private bool CanCollectWorldConsumable(PickupObject pickup, PlayerController player) { throw new NotSupportedException(); }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player) { throw new NotSupportedException(); }
        private void CommitHostPickup(NetPickup pickup, byte slot) { throw new NotSupportedException(); }
        private void SendPickupClaim(NetPickup pickup) { throw new NotSupportedException("Private pile must not send a public pickup claim."); }
        private void RetirePedestalView(NetPickup pickup) { throw new NotSupportedException(); }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { throw new NotSupportedException(); }
        private void LogBoth(string text) { Console.WriteLine("TRACE " + text); }
        private string recoveryError;
        private void SetRecoveryError(string text) { recoveryError = text; }
        private int persistCalls, blockedCaptures;
        private GunSoulRecovery persisted;
        private bool PersistClientRecovery()
        {
            persistCalls++;
            persisted = CaptureGunSoulRecovery(GameManager.Instance.PrimaryPlayer, 8);
            return true;
        }
        private static int cases, checks, failures, errors, pileCreates, itemCreates, fireCreates;
        private static string scenario;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + scenario + ": " + label);
        }
        private static GameObject Body(string name)
        {
            GameObject root = new GameObject(name);
            root.AddComponent<tk2dSprite>(); root.AddComponent<Renderer>(); root.AddComponent<SpeculativeRigidbody>();
            return root;
        }
        private static EtgMultiplayerPlugin Fixture()
        {
            UnityEngine.Object.pendingDestroy.Clear(); GameObject.all.Clear(); RoomHandler.unassignedInteractableObjects.Clear();
            GunSoulRecoveryPile.LiveInstances.Clear();
            GunSoulRecoveryBonfire.LiveInstances.Clear();
            PickupObjectDatabase.entries.Clear(); ExtraLifeItem.ClearPerLevelData();
            PileOfDarkSoulsPickup.IsPileOfDarkSoulsPickup = false; EncounterTrackable.SuppressNextNotification = false;
            pileCreates = itemCreates = fireCreates = 0;
            GameManager.Instance = new GameManager(); PhysicsEngine.Instance = new PhysicsEngine();
            PlayerController player = Body("player").AddComponent<PlayerController>();
            GameManager.Instance.PrimaryPlayer = player;
            RoomHandler room = Room(10, 20);
            player.CurrentRoom = room; player.transform.position = new Vector3(12, 22, 0);
            player.specRigidbody.UnitBottomLeft = player.transform.position;
            GameObject fireAsset = new GameObject("bonfire-asset") { scene = -1 };
            fireAsset.factory = delegate { fireCreates++; return Body("bonfire"); };
            GameObject itemAsset = Body("gun-soul-asset"); itemAsset.scene = -1;
            ExtraLifeItem template = itemAsset.AddComponent<ExtraLifeItem>(); template.PickupObjectId = 489; template.BonfireSynergyBonfire = fireAsset;
            itemAsset.factory = delegate {
                itemCreates++;
                GameObject root = Body("gun-soul"); ExtraLifeItem item = root.AddComponent<ExtraLifeItem>();
                item.PickupObjectId = 489; item.BonfireSynergyBonfire = fireAsset; return root;
            };
            PickupObjectDatabase.entries.Add(489, template);
            BraveResources.pilePrefab = new GameObject("pile-asset") { scene = -1 };
            BraveResources.pilePrefab.factory = delegate { pileCreates++; GameObject root = Body("pile"); root.AddComponent<PileOfDarkSoulsPickup>(); return root; };
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); Instance = plugin;
            var stock = new List<PickupObject>(new PickupObject[490]);
            stock[489] = template;
            plugin.pickupWireMap = CompatPickupWireMap.Build(stock, new CompatPickupCatalog());
            return plugin;
        }
        private static RoomHandler Room(int horizontal, int vertical)
        {
            RoomHandler room = new RoomHandler(); room.area.basePosition = new IntVector2(horizontal, vertical);
            GameManager.Instance.Dungeon.data.rooms.Add(room); return room;
        }
        private static ExtraLifeItem Acquire()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            ExtraLifeItem item = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(489).gameObject,
                player.transform.position, Quaternion.identity).GetComponent<ExtraLifeItem>();
            PassivePickedThisRun.SetValue(item, true);
            Instance.applyingPickupGrant = true;
            try { item.Pickup(player); }
            finally { Instance.applyingPickupGrant = false; }
            return item;
        }
        private static PileOfDarkSoulsPickup Drop(int count)
        {
            for (int index = 0; index < count; index++) Acquire();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.carriedConsumables.Currency = 71; player.DropPileOfSouls();
            player.HandleDarkSoulsHollowTransition(); player.healthHaver.CursedMaximum = 1f;
            return Resources.FindObjectsOfTypeAll<PileOfDarkSoulsPickup>().Last();
        }
        private static void RemoveWorld()
        {
            foreach (PileOfDarkSoulsPickup pile in Resources.FindObjectsOfTypeAll<PileOfDarkSoulsPickup>())
            {
                foreach (PassiveItem item in pile.passiveItems) UnityEngine.Object.Destroy(item.gameObject);
                UnityEngine.Object.Destroy(pile.gameObject);
            }
            foreach (GunSoulRecoveryBonfire fire in Resources.FindObjectsOfTypeAll<GunSoulRecoveryBonfire>()) UnityEngine.Object.Destroy(fire.gameObject);
            UnityEngine.Object.FlushDestroy(); ExtraLifeItem.ClearPerLevelData();
        }
        private static void NativeBonfireUpdate(ExtraLifeItem item)
        { AccessTools.Method(typeof(ExtraLifeItem), "Update").Invoke(item, null); }
        private static void CaptureCase()
        {
            EtgMultiplayerPlugin plugin = Fixture(); PileOfDarkSoulsPickup own = Drop(2);
            PileOfDarkSoulsPickup foreign = UnityEngine.Object.Instantiate(BraveResources.pilePrefab, own.transform.position, Quaternion.identity).GetComponent<PileOfDarkSoulsPickup>();
            foreign.TargetPlayerID = 1;
            PileOfDarkSoulsPickup otherScene = UnityEngine.Object.Instantiate(BraveResources.pilePrefab, own.transform.position, Quaternion.identity).GetComponent<PileOfDarkSoulsPickup>();
            otherScene.TargetPlayerID = 7; otherScene.gameObject.scene = 2;
            plugin.localDowned = plugin.localGunSoulWaiting = true; plugin.localGunSoulCursedMaximum = 2;
            GunSoulRecovery saved = plugin.CaptureGunSoulRecovery(GameManager.Instance.PrimaryPlayer, 8);
            Check(saved.piles.Count == 1 && saved.piles[0].passives.Count == 2 && saved.piles[0].currency == 71, "capture owns native PlayerIDX, preserves two 489 instances and money");
            Check(saved.piles[0].passives.All(item => item.state.pickupId == 489 && (item.state.flags & 3) == 3), "capture uses actual dropped passive flags");
            Check(saved.waiting && saved.pendingCursedMaximum == 2 && saved.hollow && saved.cursedMaximum == 1 && saved.personalSequence == 8, "capture retains personal state");
            int identity = saved.piles[0].id;
            Check(plugin.CaptureGunSoulRecovery(GameManager.Instance.PrimaryPlayer, 8).piles[0].id == identity, "repeat capture keeps pile identity");
            plugin.droppingGunSoulIntoPile = true;
            bool rejected = false;
            try { plugin.CaptureGunSoulRecovery(GameManager.Instance.PrimaryPlayer, 8); }
            catch (InvalidDataException) { rejected = true; }
            finally { plugin.droppingGunSoulIntoPile = false; }
            Check(rejected, "capture rejects transfer in progress");
        }
        private static void RestoreCase()
        {
            EtgMultiplayerPlugin plugin = Fixture(); PileOfDarkSoulsPickup original = Drop(2);
            PassiveItem originalPassive = original.passiveItems[0];
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulRecovery saved = plugin.CaptureGunSoulRecovery(player, 8); RemoveWorld();
            Check(original == null && originalPassive == null && !original.Equals(originalPassive)
                && !original.Equals(new object()) && original.Equals(original),
                "destroyed Unity references retain distinct identities while comparing null");
            int before = pileCreates;
            plugin.QueueGunSoulRecoveryWorld(saved, 3, player);
            GameManager.Instance.IsLoadingLevel = true; plugin.TickGunSoulRecoveryWorld();
            Check(pileCreates == before, "loading defers materialization");
            GameManager.Instance.IsLoadingLevel = false; plugin.TickGunSoulRecoveryWorld();
            PileOfDarkSoulsPickup pile = Resources.FindObjectsOfTypeAll<PileOfDarkSoulsPickup>().Single();
            Check(pileCreates == before + 1 && pile.TargetPlayerID == player.PlayerIDX && pile.TargetPlayerID != plugin.mySlot, "restored pile uses native index, not network slot");
            Check(pile.passiveItems.Count == 2 && !ReferenceEquals(pile.passiveItems[0], pile.passiveItems[1])
                && pile.passiveItems.All(item => !item.gameObject.activeSelf && item.Owner == null)
                && player.passiveItems.Count == 0, "restored pile holds distinct hidden passive instances without granting them");
            Check(RoomHandler.unassignedInteractableObjects.Contains(pile)
                && pile.passiveItems.All(item => !RoomHandler.unassignedInteractableObjects.Contains(item)), "only the pile is interactable");
            plugin.TickGunSoulRecoveryWorld();
            Check(pileCreates == before + 1 && plugin.pendingGunSoulRecoveryWorld == null, "repeat tick does not duplicate private objects");
            PlayerController wrongPlayer = Body("other-player").AddComponent<PlayerController>(); wrongPlayer.PlayerIDX = 1;
            pile.Interact(wrongPlayer);
            Check(player.passiveItems.Count == 0 && player.carriedConsumables.Currency == 0 && plugin.persistCalls == 0, "native Interact rejects a different PlayerIDX");
            foreach (PassiveItem item in pile.passiveItems)
                item.OnPickedUp += delegate {
                    try { plugin.CaptureGunSoulRecovery(player, 8); }
                    catch (InvalidDataException) { plugin.blockedCaptures++; }
                };
            pile.Pickup(player);
            Check(player.passiveItems.Count == 2 && player.passiveItems.All(item => item.PickupObjectId == 489 && item.Owner == player), "real native pickup returns both saved 489 instances");
            Check(player.carriedConsumables.Currency == 71 && !player.IsDarkSoulsHollow
                && player.healthHaver.CursedMaximum == float.MaxValue && player.healthHaver.GetCurrentHealth() == 0.5f, "pickup returns money and cap without healing current health");
            Check(plugin.blockedCaptures == 2 && !plugin.gunSoulRecoveryPickupActive
                && plugin.persisted != null && plugin.persisted.piles.Count == 0, "pickup persists only after transfer and omits consumed pile before Destroy flush");
            pile.Pickup(player);
            Check(player.passiveItems.Count == 2 && player.carriedConsumables.Currency == 71 && plugin.persistCalls == 1, "duplicate native pickup does not grant or persist twice");
            Check(RoomHandler.unassignedInteractableObjects.Any(value => ReferenceEquals(value, pile)),
                "direct native Pickup leaves its binding registered until OnDestroy");
            UnityEngine.Object.FlushDestroy();
            Check(!RoomHandler.unassignedInteractableObjects.Contains(pile)
                && !RoomHandler.unassignedInteractableObjects.Any(value => ReferenceEquals(value, pile)), "destroyed pile retires interaction binding");
        }
        private static void PendingCase()
        {
            EtgMultiplayerPlugin plugin = Fixture(); Drop(1);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            GunSoulRecovery saved = plugin.CaptureGunSoulRecovery(player, 8); RemoveWorld();
            GameManager.Instance.Dungeon.data.rooms.Clear();
            plugin.QueueGunSoulRecoveryWorld(saved, 3, player); plugin.TickGunSoulRecoveryWorld();
            GunSoulRecovery pending = plugin.CaptureGunSoulRecovery(player, 8);
            Check(pending.piles.Count == 1 && pending.piles[0].currency == 71 && plugin.pendingGunSoulRecoveryWorld != null, "missing room retains pending pile in the next capture");
            Room(10, 20); plugin.TickGunSoulRecoveryWorld();
            Check(Resources.FindObjectsOfTypeAll<PileOfDarkSoulsPickup>().Length == 1
                && plugin.CaptureGunSoulRecovery(player, 8).piles.Count == 1, "room arrival materializes pending pile once");
            int before = pileCreates; plugin.QueueGunSoulRecoveryWorld(saved, 3, player); plugin.TickGunSoulRecoveryWorld();
            Check(pileCreates == before, "queue retains existing same-id live pile");
            RemoveWorld(); plugin.QueueGunSoulRecoveryWorld(saved, 2, player); plugin.TickGunSoulRecoveryWorld();
            Check(plugin.pendingGunSoulRecoveryWorld == null && pileCreates == before, "old floor does not restore private objects");
            foreach (string replacement in new[] { "epoch", "floor", "data", "player" })
            {
                plugin = Fixture(); player = GameManager.Instance.PrimaryPlayer;
                plugin.QueueGunSoulRecoveryWorld(saved, 3, player);
                if (replacement == "epoch") plugin.sessionEpoch++;
                if (replacement == "floor") plugin.myFloor++;
                if (replacement == "data") GameManager.Instance.Dungeon.data = new DungeonData();
                if (replacement == "player") GameManager.Instance.PrimaryPlayer = Body("replacement").AddComponent<PlayerController>();
                plugin.TickGunSoulRecoveryWorld();
                Check(plugin.pendingGunSoulRecoveryWorld == null && pileCreates == 0, "pending ownership retires on " + replacement);
            }
        }
        private static void BonfireCase(bool newer)
        {
            EtgMultiplayerPlugin plugin = Fixture(); ExtraLifeItem item = Acquire();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            NativeBonfireUpdate(item);
            GunSoulRecovery saved = plugin.CaptureGunSoulRecovery(player, 8);
            Check(saved.bonfires.Count == 1 && saved.bonfiredRooms.Count == 1 && saved.lastBonfire == 0
                && saved.bonfireSequence == 1 && saved.bonfirePending, "native Update plus real hooks records latest fire and pending notification");
            RemoveWorld(); plugin.QueueGunSoulRecoveryWorld(saved, 3, player);
            if (newer)
            {
                player.CurrentRoom = Room(30, 40); player.transform.position = new Vector3(32, 42, 0);
                NativeBonfireUpdate(item);
                GameObject latest = ExtraLifeItem.LastActivatedBonfire;
                Check(plugin.localBonfireSequence == 2, "new native bonfire advances local sequence");
                plugin.TickGunSoulRecoveryWorld();
                Check(ExtraLifeItem.LastActivatedBonfire == latest && plugin.observedGunSoulBonfire == latest,
                    "older pending fire cannot overwrite newer latest");
            }
            else
            {
                int before = fireCreates;
                NativeBonfireUpdate(item);
                Check(fireCreates == before, "pending room suppresses duplicate native bonfire creation");
                plugin.TickGunSoulRecoveryWorld();
                Check(fireCreates == before + 1 && ExtraLifeItem.LastActivatedBonfire != null
                    && plugin.observedGunSoulBonfire == ExtraLifeItem.LastActivatedBonfire, "saved bonfire materializes and installs latest without a new notification");
                Check(plugin.pendingGunSoulBonfire != null && BitConverter.ToUInt32(plugin.pendingGunSoulBonfire, 8) == 1
                    && BitConverter.ToInt16(plugin.pendingGunSoulBonfire, 12) == 10 && BitConverter.ToInt16(plugin.pendingGunSoulBonfire, 14) == 20,
                    "queue reconstructs the saved bonfire request");
            }
            int stable = fireCreates; plugin.TickGunSoulRecoveryWorld();
            GunSoulRecovery after = plugin.CaptureGunSoulRecovery(player, 8);
            Check(fireCreates == stable && after.bonfires.Count == (newer ? 2 : 1)
                && after.bonfiredRooms.Count == (newer ? 2 : 1), "bonfire recapture merges live and pending without duplicates");
        }
        private static void RetiredPickupCase()
        {
            EtgMultiplayerPlugin plugin = Fixture(); ExtraLifeItem item = Acquire();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            NetPickup entry = new NetPickup { netId = 19, pickupObjectId = 489, pickup = item, groundObjectId = item.GetInstanceID() };
            plugin.netPickupsById.Add(entry.netId, entry); plugin.netPickupsByObject.Add(item.GetInstanceID(), entry);
            plugin.UnregisterPickup(entry, true);
            Check(plugin.retiredPickupObjects.Contains(item.GetInstanceID()), "actual UnregisterPickup retains the acquired passive instance as retired");
            player.startingPassiveItemIds.Add(489);
            DebrisObject refused = DropGunSoulIntoPile(player, item);
            Check(refused == null && player.passiveItems.Contains(item) && plugin.retiredPickupObjects.Contains(item.GetInstanceID())
                && !plugin.droppingGunSoulIntoPile, "refused native drop preserves retirement and clears the transfer scope");
            player.startingPassiveItemIds.Clear();
            player.carriedConsumables.Currency = 71; player.DropPileOfSouls();
            PileOfDarkSoulsPickup pile = Resources.FindObjectsOfTypeAll<PileOfDarkSoulsPickup>().Single();
            Check(pile.passiveItems.Count == 1 && ReferenceEquals(pile.passiveItems[0], item), "native drop keeps the original retired passive in its pile");
            GunSoulRecovery saved = plugin.CaptureGunSoulRecovery(player, 8);
            int before = pileCreates;
            plugin.QueueGunSoulRecoveryWorld(saved, 3, player); plugin.TickGunSoulRecoveryWorld();
            Check(pileCreates == before && ReferenceEquals(pile.passiveItems[0], item), "hot recovery retains the existing pile and passive instance");
            pile.Interact(player);
            Check(player.passiveItems.Count == 1 && ReferenceEquals(player.passiveItems[0], item), "retired private GunSoul returns to inventory through the actual pickup filter");
            Check(player.carriedConsumables.Currency == 71 && (bool)GunSoulPilePickedUp.GetValue(pile), "native pile completes money transfer and marks itself consumed");
        }
        private static void Run(string name, Action body)
        {
            cases++; scenario = name;
            try { body(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + ": " + error); }
        }
        public static int Main(string[] arguments)
        {
            string selected = arguments.Length == 0 ? "all" : arguments[0];
            try
            {
                Harmony harmony = new Harmony("etgm.tests.gunsoul.personal.world");
                Type hooks = typeof(EtgMultiplayerPlugin);
                harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "ToggleItems"),
                    postfix: new HarmonyMethod(hooks, "GunSoulRecoveryPileSeen"));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(PileOfDarkSoulsPickup), "OnDestroy"),
                    prefix: new HarmonyMethod(hooks, "GunSoulRecoveryPileRemoved"));
                harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "Pickup"),
                    prefix: new HarmonyMethod(hooks, "GunSoulRecoveryPickupPrefix"),
                    postfix: new HarmonyMethod(hooks, "GunSoulRecoveryPickupPostfix"),
                    finalizer: new HarmonyMethod(hooks, "GunSoulRecoveryPickupFinished"));
                foreach (Type type in new[] { typeof(ExtraLifeItem), typeof(PassiveItem) })
                    harmony.Patch(AccessTools.DeclaredMethod(type, "Pickup"), prefix: new HarmonyMethod(hooks, "EquipmentPickupPrefix"));
                harmony.Patch(AccessTools.Method(typeof(PlayerController), "DropPileOfSouls"), transpiler: new HarmonyMethod(hooks, "GunSoulPileTranspiler"));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ExtraLifeItem), "Update"),
                    prefix: new HarmonyMethod(hooks, "GunSoulRecoveryBonfirePrefix"),
                    postfix: new HarmonyMethod(hooks, "GunSoulBonfirePostfix"),
                    finalizer: new HarmonyMethod(hooks, "GunSoulRecoveryBonfireFinished"));
            }
            catch (Exception error) { Console.WriteLine("ERROR hooks: " + error); errors++; }
            if (errors == 0)
            {
                if (selected == "all" || selected == "capture") Run("capture", CaptureCase);
                if (selected == "all" || selected == "restore") Run("restore", RestoreCase);
                if (selected == "all" || selected == "pending") Run("pending", PendingCase);
                if (selected == "all" || selected == "bonfire")
                { Run("bonfire-pending", delegate { BonfireCase(false); }); Run("bonfire-latest", delegate { BonfireCase(true); }); }
                if (selected == "all" || selected == "retired") Run("retired-pickup", RetiredPickupCase);
            }
            Console.WriteLine("GUNSOUL-PERSONAL cases=" + cases + " checks=" + checks + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
