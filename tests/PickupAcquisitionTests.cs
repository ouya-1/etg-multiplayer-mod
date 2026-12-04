using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
#if ACTIVE_DROP_PENDING
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public int GetInstanceID() { return instanceId; }
#endif
        public bool destroyed;
        public static bool operator ==(Object a, Object b) { return (ReferenceEquals(a, null) || a.destroyed) ? (ReferenceEquals(b, null) || b.destroyed) : ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public static implicit operator bool(Object a) { return a != null; }
        public override bool Equals(object b) { return ReferenceEquals(this, b); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object o) { if (ReferenceEquals(o, null)) return; o.destroyed = true; GameObject go = o as GameObject; if (!ReferenceEquals(go, null) && !ReferenceEquals(go.item, null)) go.item.destroyed = true; }
        public static GameObject Instantiate(GameObject o, Vector3 p, Quaternion q)
        {
#if ACTIVE_DROP_PENDING
            Fixture.instantiateCalls++;
#endif
            if (o.item == null) return new GameObject { vfxSprite = new tk2dSprite() };
            PickupObject item = o.item is GungeonMapItem ? (PickupObject)new GungeonMapItem()
                : o.item is Gun ? (PickupObject)new Gun() : o.item is PlayerItem ? new PlayerItem() : (PickupObject)new PassiveItem();
            item.PickupObjectId = o.item.PickupObjectId;
            item.HasBeenStatProcessed = o.item.HasBeenStatProcessed;
            item.HasProcessedStatMods = o.item.HasProcessedStatMods;
            Gun original = o.item as Gun;
            Gun clone = item as Gun;
            if (clone != null)
            {
                clone.ammo = original.ammo;
                clone.ClipShotsRemaining = original.ClipShotsRemaining;
                clone.baseMaxAmmo = original.baseMaxAmmo;
                clone.HasBeenPickedUp = original.HasBeenPickedUp;
                clone.HasEverBeenAcquiredByPlayer = original.HasEverBeenAcquiredByPlayer;
                clone.singleModule.numberOfShotsInClip = original.singleModule.numberOfShotsInClip;
            }
            Fixture.lastClone = item.gameObject;
            return item.gameObject;
        }
        public static GameObject Instantiate(GameObject original) { return Instantiate(original, Vector3.zero, Quaternion.identity); }
    }
    public class GameObject : Object
    {
        public PickupObject item;
        public tk2dSprite vfxSprite;
        public string name;
        public readonly Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return item as T ?? vfxSprite as T; }
        public T[] GetInterfaces<T>() { return new T[0]; }
        public void SetActive(bool value) { if (value && Fixture.activate != null) Fixture.activate(); }
    }
    public class Transform { public Transform parent; public Vector3 localPosition, position; public GameObject gameObject; }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        public Component() { gameObject.transform.gameObject = gameObject; }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public struct Vector3
    {
        public Vector3(float x, float y, float z) { }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator -(Vector3 value) { return value; }
#if ACTIVE_DROP_PENDING
        public static Vector3 operator +(Vector3 first, Vector3 second) { return first; }
        public static Vector2 operator -(Vector3 first, Vector3 second) { return new Vector2(); }
#endif
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf
    {
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int Min(int first, int second) { return Math.Min(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
#if ACTIVE_DROP_PENDING
        public static float Max(float first, float second) { return Math.Max(first, second); }
#endif
    }
#if ACTIVE_DROP_PENDING
    public struct Vector2
    {
        public float x, y;
        public static Vector2 down { get { return new Vector2(); } }
        public Vector3 ToVector3ZUp() { return Vector3.zero; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Debug { public static void Log(string text) { } public static void LogError(string text) { } }
#endif
}
public static class Fixture
{
    public static Action stats, activate, beforePickup, afterPickup, gain, apply, count;
    public static bool suppressPickup, suppressAdd, suppressActive;
    public static Gun fakeReturn;
    public static GameObject lastClone;
    public static int pickupCalls, addCalls;
#if ACTIVE_DROP_PENDING
    public static int instantiateCalls;
#endif
    public static void Reset() { stats = activate = beforePickup = afterPickup = gain = apply = count = null; suppressPickup = suppressAdd = suppressActive = false; fakeReturn = null; lastClone = null; pickupCalls = addCalls = 0;
#if ACTIVE_DROP_PENDING
        instantiateCalls = 0;
#endif
    }
    public static bool PickupPrefix() { pickupCalls++; if (beforePickup != null) beforePickup(); return !suppressPickup; }
    public static bool AddPrefix(ref Gun __result) { addCalls++; if (!suppressAdd) return true; __result = fakeReturn; return false; }
    public static bool ActivePrefix() { return !suppressActive; }
}
public class PickupObject : Component
{
    public int PickupObjectId;
    public bool HasBeenStatProcessed, HasProcessedStatMods;
    public bool Encountered;
    public int deserializations;
    public virtual void MidGameDeserialize(List<object> values) { deserializations++; }
    public PickupObject() { gameObject.item = this; }
#if ACTIVE_DROP_PENDING
    public string name = "fixture", DisplayName = "fixture";
    public bool IsBeingSold;
    public virtual void MidGameSerialize(List<object> values) { }
#endif
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void Pickup(PlayerController p) { }
}
public partial class Gun : PickupObject
{
#if !ACTIVE_DROP_PENDING
    public string name = "fixture";
#endif
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, reject, IsFiring;
    public bool m_isThrown, m_isBeingEyedByRat;
    public object m_alienPickupColor;
    public int ammo = 10, baseMaxAmmo = 100, ArmorToGainOnPickup;
    public int maxAmmo { get { return baseMaxAmmo; } }
    public bool RequiresFundsToShoot;
    public int CurrencyCostPerShot = 1;
    private GameActor m_owner;
    public GameActor CurrentOwner { get { return m_owner; } }
    public class ModuleShootData { public int numberShotsFired; }
    public Dictionary<ProjectileModule, ModuleShootData> m_moduleData = new Dictionary<ProjectileModule, ModuleShootData>();
    public ProjectileVolleyData Volley;
    public ProjectileModule singleModule = new ProjectileModule();
    public bool enabled = true, InfiniteAmmo, IsMinusOneGun, CanBeDropped = true, CanBeSold = true, UsesRechargeLikeActiveItem;
    public float m_remainingActiveCooldownAmount;
    public string prefabName = string.Empty;
    public Transform PrimaryHandAttachPoint;
    public ProjectileModule DefaultModule { get { return singleModule; } }
    public List<int> DuctTapeMergedGunIDs;
    public int GetBaseMaxAmmo() { return baseMaxAmmo; }
    public bool ShouldBeDestroyedOnExistence(bool notPlayer = false) { return reject; }
    public void GainAmmo(Gun g) { ammo = Math.Min(AdjustedMaxAmmo, ammo + g.ammo); if (Fixture.gain != null) Fixture.gain(); }
    public void GainAmmo(int amount) { ammo = Math.Min(AdjustedMaxAmmo, ammo + amount); }
    public void LoseAmmo(int amount) { ammo = Math.Max(0, ammo - amount); }
    public void HandleSpriteFlip(bool value) { }
    public void DropGun() { }
    public void CeaseAttack() { }
    public void OnSharedPickup() { }
    public void HandleEncounterable(PlayerController p) { }
    public void GetRidOfMinimapIcon() { }
}
public class PassiveItem : PickupObject
{
    protected bool m_pickedUp;
    protected bool m_pickedUpThisRun;
    public readonly tk2dSprite sprite = new tk2dSprite();
    public int encounters;
    protected void HandleEncounterable(PlayerController player) { encounters++; }
    public StatModifier[] passiveStatModifiers = new StatModifier[0];
    [MethodImpl(MethodImplOptions.NoInlining)] public override void Pickup(PlayerController p) { p.passiveItems.Add(this); p.stats.RecalculateStats(p); if (Fixture.afterPickup != null) Fixture.afterPickup(); }
}
public partial class GungeonMapItem : PassiveItem { }
public partial class ItemBlueprintItem : PassiveItem { }
public class tk2dBaseSprite { public enum Anchor { MiddleCenter } }
public class tk2dSprite
{
    public Vector3 WorldCenter;
    public void PlaceAtPositionByAnchor(Vector3 position, tk2dBaseSprite.Anchor anchor) { }
    public void UpdateZDepth() { }
}
public static class BraveResources
{
    public static object Load(string path, Type type) { return new GameObject(); }
}
public class Minimap
{
    public static Minimap Instance;
    public int reveals;
    public bool revealedSecretRooms;
    public void RevealAllRooms(bool revealSecretRooms) { reveals++; revealedSecretRooms = revealSecretRooms; }
}
public partial class PlayerItem : PickupObject
{
    public bool ForceAsExtant, canStack;
    protected bool m_pickedUpThisRun;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown;
    public bool IsCurrentlyActive;
    public int numberOfUses = 1;
    public StatModifier[] passiveStatModifiers = new StatModifier[0];
#if ACTIVE_DROP_PENDING
    public int m_baseSpriteID;
    public bool m_pickedUp;
    public Action OnPreDropEvent;
    public float remainingDamageCooldown, remainingTimeCooldown;
    public int remainingRoomCooldown;
    protected virtual void OnPreDrop(PlayerController player) { }
    public void ResetSprite() { }
    public void CopyStateFrom(PlayerItem source) { }
    public bool CanActuallyBeDropped(PlayerController player) { return true; }
#endif
    [MethodImpl(MethodImplOptions.NoInlining)] public override void Pickup(PlayerController p) { p.GetEquippedWith(this); if (Fixture.afterPickup != null) Fixture.afterPickup(); }
}
public class TeleporterPrototypeItem : PlayerItem { }
public class ChestTeleporterItem : PlayerItem { }
public class BasicStatPickup : PassiveItem { public readonly List<StatModifier> modifiers = new List<StatModifier>(); }
public class CoopPassiveItem : PassiveItem { public readonly List<StatModifier> modifiers = new List<StatModifier>(); }
public class MetronomeItem : PassiveItem { public float GetCurrentMultiplier() { return 1; } }
public class StatHolder : UnityEngine.Object { public bool RequiresPlayerItemActive; public StatModifier[] modifiers = new StatModifier[0]; }
public class StatModifier
{
    public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
    public PlayerStats.StatType statToBoost;
    public float amount;
    public ModifyMethod modifyType;
    public bool hasBeenOwnerlessProcessed;
}
public partial class PlayerStats
{
    public enum StatType { AdditionalItemCapacity, AmmoCapacityMultiplier, AdditionalClipCapacityMultiplier, Health, TarnisherClipCapacityMultiplier, Damage }
    public readonly List<float> BaseStatValues = new List<float> { 0, 0, 0, 3, 0, 1 };
    public readonly List<float> StatValues = new List<float>();
    public float ammoCapacityMultiplier = 1, clipCapacityMultiplier = 1;
    public float GetStatValue(StatType t)
    {
        if (t == StatType.AmmoCapacityMultiplier) return ammoCapacityMultiplier;
        if (t == StatType.AdditionalClipCapacityMultiplier) return clipCapacityMultiplier;
        return t == StatType.TarnisherClipCapacityMultiplier ? 1 : 0;
    }
    public void RecalculateStats(PlayerController p) { RecalculateHealthStats(p); if (Fixture.stats != null) Fixture.stats(); }
}
public partial class HealthHaver : UnityEngine.Object
{
    public float currentHealth = 3, maximumHealth = 3, Armor;
    public bool IsDead, quantizeHealth;
    public float quantizedIncrement = .5f;
    public Action<float, float> OnHealthChanged;
    public float AdjustedMaxHealth { get { return maximumHealth; } }
    public float GetMaxHealth() { return maximumHealth; }
    public float GetCurrentHealthPercentage() { return currentHealth / maximumHealth; }
}
public static class BraveMathCollege { public static float QuantizeFloat(float value, float step) { return (float)Math.Round(value / step) * step; } }
public enum CustomSynergyType { THE_TRUE_HERO }
public class CurrencyPickup : PickupObject { public int currencyValue; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { OneClip, Full, Spread } public AmmoPickupMode mode; }
public interface IGunInheritable { void InheritData(Gun gun); }
public class Projectile { }
public class ChargedProjectile { public Projectile Projectile; }
public partial class ProjectileModule
{
    public int numberOfShotsInClip = 10;
    public enum ShootStyle { Charged, SemiAutomatic }
    public ShootStyle shootStyle;
    public List<Projectile> projectiles;
    public ChargedProjectile GetChargeProjectile(float charge) { return new ChargedProjectile(); }
}
public class ProjectileVolleyData { public readonly List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class AIActor : GameActor { }
public static class DuctTapeItem { public static void DuctTapeGuns(Gun source, Gun target) { throw new NotSupportedException("Merged volleys outside fixture"); } }
public class BoolValue { public bool Value; }
public class GameActor : Component
{
    public virtual Gun CurrentGun { get { return null; } }
    public bool SpriteFlipped;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public Transform GunPivot = new Transform();
}
public partial class GunInventory
{
    public GameActor m_owner;
    public List<Gun> m_guns = new List<Gun>();
    public List<Gun> AllGuns { get { return m_guns; } }
    public List<float> m_perGunDrainData = new List<float>();
    public Dictionary<Gun, float> m_gunStowedTime = new Dictionary<Gun, float>();
    public Gun m_currentGun;
    public int maxGuns, GunCountModified;
    public BoolValue GunLocked = new BoolValue();
    private Gun GetOwnedCopy(Gun g) { return m_guns.Find(delegate(Gun candidate) { return candidate.PickupObjectId == g.PickupObjectId; }); }
    public void ChangeGun(int amt, bool newGun = false) { }
    public void RemoveGunFromInventory(Gun g) { m_guns.Remove(g); }
}
public partial class PlayerController : GameActor
{
    public bool EverHadMap;
    public GunInventory inventory;
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public PlayerStats stats = new PlayerStats();
    public bool CharacterUsesRandomGuns, IsGhost, HasReceivedNewGunThisFloor;
    public Vector3 CenterPosition { get { return Vector3.zero; } }
    public bool m_preventItemSwitching, m_suppressItemSwitchTo;
    public int m_selectedItemIndex, MAX_ITEMS_HELD = 10;
    public object m_currentActiveItemDestructionCoroutine;
    public float m_gunGameElapsed, m_gunGameDamageThreshold;
    public class Consumables { public int Currency; }
    public readonly Consumables carriedConsumables = new Consumables();
    public bool AllowZeroHealthState, ForceZeroHealthState;
    public readonly List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return false; }
    public override Gun CurrentGun { get { return inventory.m_currentGun; } }
    public PlayerItem CurrentItem { get { return activeItems.Count == 0 ? null : activeItems[0]; } }
    public PlayerController() { inventory = new GunInventory { m_owner = this }; }
    public void RemoveActiveItemAt(int i) { activeItems.RemoveAt(i); }
    public void StopCoroutine(object o) { }
#if ACTIVE_DROP_PENDING
    public int maxActiveItemsHeld;
    public List<int> startingActiveItemIds = new List<int>();
    public Vector3 unadjustedAimPoint;
    public readonly FixtureSprite sprite = new FixtureSprite();
    public RoomHandler CurrentRoom;
#else
    public void DropActiveItem(PlayerItem item) { activeItems.Remove(item); }
#endif
    public void PlayEffectOnActor(GameObject go, Vector3 offset) { }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public object Dungeon = new object();
    public bool InTutorial;
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public GameType CurrentGameType;
    public PlayerController PrimaryPlayer;
    public static bool AUDIO_ENABLED;
#if ACTIVE_DROP_PENDING
    public bool IsFoyer, IsLoadingLevel;
#endif
    public enum LevelOverrideState { NONE, END_TIMES, CHARACTER_PAST, TUTORIAL }
    public LevelOverrideState CurrentLevelOverrideState;
    public static void BroadcastRoomTalkDoerFsmEvent(string s) { }
}
public class RoomHandler
{
    public static List<PickupObject> unassignedInteractableObjects = new List<PickupObject>();
#if ACTIVE_DROP_PENDING
    public readonly FixtureRoomArea area = new FixtureRoomArea();
#endif
}
#if ACTIVE_DROP_PENDING
public class FixtureSprite { public Vector2 WorldCenter; }
public class FixtureRoomArea { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SPECIAL } }
public class RobotUnlockTelevisionItem : PlayerItem { }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public static class ArkController { public static bool IsResettingPlayers; }
public class DebrisObject : Component
{
    public bool Static, HasBeenTriggered;
    public Action OnGrounded;
    public T GetComponentInChildren<T>() where T : class { return gameObject.item as T; }
    public void Land() { Static = HasBeenTriggered = true; if (OnGrounded != null) OnGrounded(); }
}
public static class LootEngine
{
    public static DebrisObject SpawnItem(GameObject source, Vector3 position, Vector2 direction, float force)
    {
        GameObject clone = UnityEngine.Object.Instantiate(source);
        return new DebrisObject { gameObject = clone };
    }
}
#endif
public enum TrackedStats { GUNS_PICKED_UP }
public class GameStatsManager { public static GameStatsManager Instance = new GameStatsManager(); public void RegisterStatChange(TrackedStats s, float f) { } }
public static class PileOfDarkSoulsPickup { public static bool IsPileOfDarkSoulsPickup; }
public static class ResourceCache { public static object Acquire(string s) { return null; } }
public static class AkSoundEngine { public static void PostEvent(string s, GameObject go) { } }
public static class PlatformInterface { public static void SetAlienFXColor(object c, float f) { } }
public static class PickupObjectDatabase
{
    public static PickupObject source;
    public static Gun random = new Gun { PickupObjectId = 99 };
    public static PickupObject GetById(int id) { return source; }
    public static Gun GetRandomGun() { return random; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        private bool sessionStarted = true, IsClient, applyingPickupGrant;
        private uint sessionEpoch = 1;
        private int myFloor = 1, hostFloorCounter = 1, applied, counted;
        private bool throwApply;
#if !ACTIVE_DROP_PENDING
        private static int EquipmentKind(PickupObject p) { return p is Gun ? 1 : p is PassiveItem ? 2 : 3; }
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
#endif
        private static void ObserveApplyPrefix(EtgMultiplayerPlugin __instance)
        {
            __instance.applied++;
            if (__instance.throwApply) throw new Exception("state");
        }
        private static void ObserveApplyPostfix() { if (Fixture.apply != null) Fixture.apply(); }
        private void LogBoth(string message) { }
        private static void MarkAcquiredEquipmentEncountered(PickupObject pickup)
        { if (pickup != null) pickup.Encountered = true; }
        private void CountMasteryTokenPickup(PlayerController p, PickupState s) { counted++; if (Fixture.count != null) Fixture.count(); }
        private void ReportNpcInteractionError(Exception error)
        {
#if ACTIVE_DROP_PENDING
            if (error is BoundedActiveLoopStop)
            {
                boundedStopCaught++;
                Console.WriteLine("BOUNDED_ACTIVE_LOOP_STOP caughtByProduct=" + boundedStopCaught);
            }
#endif
        }
        private static int checks, failures;
        private static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        private static EtgMultiplayerPlugin Fresh()
        {
            Fixture.Reset(); pickupAcquisition = null; GameManager.Instance = new GameManager();
            Minimap.Instance = new Minimap(); RoomHandler.unassignedInteractableObjects.Clear();
            return Instance = new EtgMultiplayerPlugin { pickupAcquisitionReady = true };
        }
        private static PickupState State(PickupObject p) { return new PickupState { kind = (byte)EquipmentKind(p), pickupId = p.PickupObjectId, flags = 1, ammo = 7, clip = 3, uses = p is PlayerItem ? ((PlayerItem)p).numberOfUses : 0 }; }
        private static Gun Gun(int id = 1) { return new Gun { PickupObjectId = id }; }
        public static int Main()
        {
            try
            {
                Harmony h = new Harmony("etgm.fixture.acquisition");
                new EtgMultiplayerPlugin().InstallPickupAcquisitionHooks(h);
                h.Patch(AccessTools.Method(typeof(Gun), "Pickup"), prefix: new HarmonyMethod(typeof(Fixture), "PickupPrefix"));
                h.Patch(AccessTools.Method(typeof(PlayerItem), "Pickup"), prefix: new HarmonyMethod(typeof(Fixture), "PickupPrefix"));
                h.Patch(AccessTools.Method(typeof(GunInventory), "AddGunToInventory"), prefix: new HarmonyMethod(typeof(Fixture), "AddPrefix"));
                h.Patch(AccessTools.Method(typeof(PlayerController), "GetEquippedWith"), prefix: new HarmonyMethod(typeof(Fixture), "ActivePrefix"));
                h.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPickupState"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveApplyPrefix"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveApplyPostfix"));
#if ACTIVE_DROP_PENDING
                RunActiveDropPending(h);
#else
                Run();
                RunAcquiredState();
#if PICKUP_ATTEMPT_BOUNDARY
                RunAttemptBoundary();
                RunOneShotPassives(h);
#endif
#endif
            }
            catch (Exception e) { failures++; Console.WriteLine("UNHANDLED " + e); }
            Console.WriteLine("PICKUP-ACQUISITION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
        private static void Run()
        {
            EtgMultiplayerPlugin p = Fresh(); PlayerController player = new PlayerController(); Gun input = Gun(); PickupState s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && player.inventory.AllGuns.Count == 1 && player.inventory.AllGuns[0].ammo == 7, "new gun exact clone");
            Check(p.TryAcquireSharedEquipment(s, null, player) && Fixture.pickupCalls == 1, "completed receipt no duplicate");
            player.inventory.AllGuns.Clear();
            Check(p.TryAcquireSharedEquipment(s, null, player), "completed receipt survives later legitimate consumption");

            p = Fresh(); player = new PlayerController(); Gun owned = Gun(); owned.ammo = 90; player.inventory.AllGuns.Add(owned);
            input = Gun(); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && owned.ammo == 100 && p.applied == 0, "native duplicate ammo not overwritten");
            p = Fresh(); player = new PlayerController(); owned = Gun(); owned.ammo = 100; player.inventory.AllGuns.Add(owned);
            input = Gun(); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && owned.ammo == 100, "full ammo native consume needs no delta");
            p = Fresh(); player = new PlayerController(); player.inventory.AllGuns.Add(Gun()); Fixture.suppressPickup = true; input = Gun(); s = State(input);
            Check(!p.TryAcquireSharedEquipment(s, input, player), "existing id is not successful pickup");
            Check(!p.TryAcquireSharedEquipment(s, input, player) && Fixture.pickupCalls == 1, "rejected outcome not replayed");
            p = Fresh(); player = new PlayerController(); owned = Gun(); player.inventory.AllGuns.Add(owned);
            Fixture.suppressAdd = true; Fixture.fakeReturn = owned; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "suppressed add fabricated result rejected");
            p = Fresh(); player = new PlayerController(); input = Gun(); input.reject = true;
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "native disallowed gun no receipt");

            p = Fresh(); player = new PlayerController(); Fixture.stats = delegate { throw new Exception("postinsert"); }; input = Gun(); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, input, player) && player.inventory.AllGuns.Count == 1, "insert before native callback throw retained");
            Check(p.TryAcquireSharedEquipment(s, null, player) && Fixture.addCalls == 1, "postinsert fault no second add");
            p = Fresh(); player = new PlayerController(); p.throwApply = true; input = Gun(); s = State(input);
            Check(!p.TryAcquireSharedEquipment(s, input, player) && player.inventory.AllGuns.Count == 1
                && p.pickupAcquisitions[s].consumed && !p.pickupAcquisitions[s].completed, "state failure retains grant");
            p.throwApply = false;
            Check(p.TryAcquireSharedEquipment(s, null, player) && Fixture.pickupCalls == 1, "retry only state application");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { player.inventory.AllGuns.Clear(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player) && p.applied == 0, "callback removed clone is not owned receipt");
            Check(!p.TryAcquireSharedEquipment(s, null, player) && Fixture.pickupCalls == 1, "removed clone does not trigger another native grant");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.apply = delegate { player.inventory.AllGuns.Clear(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "state callback removal prevents completion");
            p = Fresh(); player = new PlayerController(); player.inventory.AllGuns.Add(Gun()); Fixture.gain = delegate { throw new Exception("postammo"); }; input = Gun(); s = State(input);
            Check(!p.TryAcquireSharedEquipment(s, input, player) && !p.TryAcquireSharedEquipment(s, input, player) && Fixture.addCalls == 1, "unreturned duplicate mutation quarantined");

            p = Fresh(); player = new PlayerController(); PlayerItem active = new PlayerItem { PickupObjectId = 4 }; s = State(active);
            Check(p.TryAcquireSharedEquipment(s, active, player) && ReferenceEquals(player.activeItems[0], active), "active exact instance");
            p = Fresh(); player = new PlayerController(); PlayerItem prior = new PlayerItem { PickupObjectId = 4, numberOfUses = 2 }; player.activeItems.Add(prior);
            active = new PlayerItem { PickupObjectId = 4, canStack = true, numberOfUses = 3 };
            Check(p.TryAcquireSharedEquipment(State(active), active, player) && prior.numberOfUses == 5, "duplicate active charges consumed");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 };
            Check(p.TryAcquireSharedEquipment(State(active), active, player), "nonstack duplicate native consumed");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 }; Fixture.suppressPickup = true;
            Check(!p.TryAcquireSharedEquipment(State(active), active, player), "suppressed duplicate active not receipt");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 }; Fixture.suppressActive = true;
            Check(!p.TryAcquireSharedEquipment(State(active), active, player), "suppressed native active branch not receipt");
            p = Fresh(); player = new PlayerController(); player.activeItems.Add(new PlayerItem { PickupObjectId = 4 }); active = new PlayerItem { PickupObjectId = 4 }; Fixture.stats = delegate { throw new Exception("afterdestroy"); };
            Check(p.TryAcquireSharedEquipment(State(active), active, player), "destroyed duplicate receipt before stats fault");
            p = Fresh(); player = new PlayerController(); active = new PlayerItem { PickupObjectId = 4 };
            Fixture.stats = delegate { player.activeItems.Clear(); };
            Check(!p.TryAcquireSharedEquipment(State(active), active, player) && p.applied == 0, "removed inserted active cannot be acknowledged");

            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; player.inventory.GunLocked.Value = true; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "random flag with locked switch not success");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true, IsGhost = true }; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "random ghost no grant");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun();
            Check(p.TryAcquireSharedEquipment(State(input), input, player) && player.inventory.AllGuns[0].PickupObjectId == 99 && p.applied == 0, "random native branch actual selected gun");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun(); Fixture.suppressAdd = true;
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "random suppressed add not success");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun(); Fixture.suppressPickup = true;
            Fixture.beforePickup = delegate { player.ChangeToRandomGun(); };
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "unrelated random callback not source branch");
            p = Fresh(); player = new PlayerController { CharacterUsesRandomGuns = true }; input = Gun();
            Fixture.stats = delegate { player.inventory.AllGuns.Clear(); };
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "removed random result is not a completed grant");

            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.beforePickup = delegate { p.sessionEpoch++; };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "epoch invalidation never completes");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.beforePickup = delegate { p.ClearPickupAcquisitions(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "reset generation invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { p.hostFloorCounter++; };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "floor invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { GameManager.Instance.Dungeon = new object(); };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "dungeon replacement invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input);
            Fixture.stats = delegate { player.inventory = new GunInventory { m_owner = player }; };
            Check(!p.TryAcquireSharedEquipment(s, input, player), "inventory replacement invalidation");
            p = Fresh(); player = new PlayerController(); input = Gun(); s = State(input); bool nested = true;
            Fixture.beforePickup = delegate { Gun other = Gun(2); nested = p.TryAcquireSharedEquipment(State(other), other, player); };
            Check(p.TryAcquireSharedEquipment(s, input, player) && !nested && Fixture.pickupCalls == 1, "nested acquisition refused");
            Check(pickupAcquisition == null && !p.applyingPickupGrant, "scope unwound");
            p = Fresh(); player = new PlayerController(); input = Gun(); player.inventory.AllGuns.Add(input);
            Check(!p.TryAcquireSharedEquipment(State(input), input, player), "already owned exact object not new grant");
            p = Fresh(); player = new PlayerController(); PassiveItem passive = new PassiveItem { PickupObjectId = 8 }; Fixture.afterPickup = delegate { throw new Exception("passive"); }; s = State(passive);
            Check(p.TryAcquireSharedEquipment(s, passive, player) && p.counted == 1, "passive exact reference survives callback fault");
            Check(p.TryAcquireSharedEquipment(s, null, player) && p.counted == 1, "passive count once");
            p = Fresh(); player = new PlayerController(); passive = new PassiveItem { PickupObjectId = 8 }; s = State(passive);
            Fixture.count = delegate { throw new Exception("count log"); };
            Check(!p.TryAcquireSharedEquipment(s, passive, player) && p.counted == 1, "mastery callback failure is uncertain");
            Fixture.count = null;
            Check(!p.TryAcquireSharedEquipment(s, null, player) && p.counted == 1, "uncertain mastery count never repeated");
            p = Fresh(); player = new PlayerController(); PickupObjectDatabase.source = Gun(2); input = Gun(2); s = State(input);
            Check(p.TryAcquireSharedEquipment(s, null, player) && player.inventory.AllGuns.Count == 1, "missing ground object reconstructed once");
            p = Fresh(); player = new PlayerController(); p.pickupAcquisitionReady = false; input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player) && Fixture.pickupCalls == 0, "unready hooks refuse grant");
            p = Fresh(); player = new PlayerController(); Fixture.beforePickup = delegate { throw new Exception("unknown"); };
            for (int i = 0; i < 512; i++) { input = Gun(); p.TryAcquireSharedEquipment(State(input), input, player); }
            input = Gun();
            Check(!p.TryAcquireSharedEquipment(State(input), input, player) && p.pickupAcquisitions.Count == 512 && Fixture.pickupCalls == 512, "capacity retains unknown receipts");
            p.ClearPickupAcquisitions();
            Check(p.pickupAcquisitions.Count == 0, "floor reset clears runtime receipts");
            Fresh(); player = new PlayerController(); input = Gun();
            player.inventory.AddGunToInventory(input);
            Check(player.inventory.AllGuns.Count == 1 && pickupAcquisition == null, "unscoped native behavior preserved");
            ShapeTests();
        }

#if PICKUP_ATTEMPT_BOUNDARY
        private static void RunOneShotPassives(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GungeonMapItem), "Pickup"), prefix: new HarmonyMethod(typeof(Fixture), "PickupPrefix"));
            var plugin = Fresh(); plugin.IsClient = true;
            var player = new PlayerController();
            var map = new GungeonMapItem { PickupObjectId = 137 };
            var state = State(map);
            RoomHandler.unassignedInteractableObjects.Add(map);
            Check(plugin.TryAcquireSharedEquipment(state, map, player) && player.EverHadMap
                && Minimap.Instance.reveals == 1 && Minimap.Instance.revealedSecretRooms
                && player.passiveItems.Count == 0 && map.destroyed && map.encounters == 1
                && !RoomHandler.unassignedInteractableObjects.Contains(map)
                && plugin.pickupAcquisitions[state].consumed && !plugin.pickupAcquisitions[state].rejected,
                "native map is consumed and granted without inventory insertion");
            Check(plugin.TryAcquireSharedEquipment(state, null, player) && Minimap.Instance.reveals == 1 && Fixture.pickupCalls == 1,
                "native map receipt prevents reapplying its reveal");

            PickupObjectDatabase.source = new GungeonMapItem { PickupObjectId = 137 };
            state = State(PickupObjectDatabase.source);
            Check(plugin.TryAcquireSharedEquipment(state, null, player) && Minimap.Instance.reveals == 2
                && Fixture.lastClone.destroyed && player.passiveItems.Count == 0,
                "a distinct reconstructed map grants even when EverHadMap is already set");

            var blueprint = new ItemBlueprintItem { PickupObjectId = 138 };
            state = State(blueprint);
            Check(plugin.TryAcquireSharedEquipment(state, blueprint, player) && blueprint.destroyed && blueprint.encounters == 1
                && player.passiveItems.Count == 0 && plugin.pickupAcquisitions[state].consumed,
                "native blueprint also consumes without inventory insertion");

            Fixture.suppressPickup = true;
            var refused = new GungeonMapItem { PickupObjectId = 137 };
            state = State(refused);
            Check(!plugin.TryAcquireSharedEquipment(state, refused, player) && !refused.destroyed
                && Minimap.Instance.reveals == 2 && plugin.pickupAcquisitions[state].rejected && !plugin.pickupAcquisitions[state].consumed,
                "suppressed map does not gain a consumption receipt from its type or EverHadMap");
        }

        private static void RunAttemptBoundary()
        {
            var plugin = Fresh();
            var player = new PlayerController();
            var state = State(Gun(2));
            PickupObjectDatabase.source = Gun(3);
            Check(!plugin.TryAcquireSharedEquipment(state, null, player) && Fixture.lastClone.destroyed
                && !plugin.pickupAcquisitions[state].attempted && Fixture.pickupCalls == 0,
                "invalid reconstructed object remains retryable and is destroyed");
            PickupObjectDatabase.source = Gun(2);
            Check(plugin.TryAcquireSharedEquipment(state, null, player) && Fixture.pickupCalls == 1,
                "valid reconstruction retries the same state exactly once");

            plugin = Fresh(); player = new PlayerController();
            plugin.throwApply = true;
            Check(!plugin.TryAcquireSharedEquipment(state, null, player) && Fixture.lastClone.destroyed
                && !plugin.pickupAcquisitions[state].attempted && Fixture.pickupCalls == 0,
                "pre-call state failure releases the staged object without attempting Pickup");
            plugin.throwApply = false;
            Check(plugin.TryAcquireSharedEquipment(state, null, player) && Fixture.pickupCalls == 1,
                "pre-call state failure retries the same grant");

            plugin = Fresh(); player = new PlayerController();
            Gun input = Gun(2);
            Fixture.activate = delegate { throw new Exception("activation"); };
            Check(!plugin.TryAcquireSharedEquipment(state, input, player) && !input.destroyed
                && !plugin.pickupAcquisitions[state].attempted && Fixture.pickupCalls == 0,
                "activation fault does not attempt Pickup or destroy the supplied object");
            Fixture.activate = null;
            Check(plugin.TryAcquireSharedEquipment(state, input, player) && Fixture.pickupCalls == 1,
                "activation fault retries the same object");

            plugin = Fresh(); player = new PlayerController(); input = Gun(2);
            Fixture.activate = delegate { player.inventory = new GunInventory { m_owner = player }; };
            Check(!plugin.TryAcquireSharedEquipment(state, input, player) && !plugin.pickupAcquisitions.ContainsKey(state)
                && Fixture.pickupCalls == 0, "inventory invalidation before Pickup discards the stale binding");
            Fixture.activate = null;
            Check(plugin.TryAcquireSharedEquipment(state, input, player) && Fixture.pickupCalls == 1,
                "pre-call invalidation retries against the replacement inventory");

            plugin = Fresh(); player = new PlayerController();
            Fixture.suppressPickup = true;
            bool acquired = plugin.TryAcquireSharedEquipment(state, null, player);
            PickupAcquisition attempt = plugin.pickupAcquisitions[state];
            Check(!acquired && attempt.attempted && attempt.rejected && !attempt.consumed && !attempt.completed
                && Fixture.lastClone.destroyed && !plugin.TryAcquireSharedEquipment(state, null, player)
                && Fixture.pickupCalls == 1, "native rejection is terminal without a consumption receipt");

            plugin = Fresh(); player = new PlayerController(); input = Gun(2);
            player.inventory.AllGuns.Add(input);
            acquired = plugin.TryAcquireSharedEquipment(state, input, player);
            attempt = plugin.pickupAcquisitions[state];
            Check(!acquired && !attempt.attempted && attempt.rejected && !attempt.consumed && !input.destroyed
                && Fixture.pickupCalls == 0, "already owned exact object settles without a pickup or consumption");

            plugin = Fresh(); player = new PlayerController();
            Fixture.beforePickup = delegate { throw new Exception("unknown"); };
            acquired = plugin.TryAcquireSharedEquipment(state, Gun(2), player);
            attempt = plugin.pickupAcquisitions[state];
            Check(!acquired && attempt.attempted && !attempt.rejected && !attempt.consumed
                && !plugin.TryAcquireSharedEquipment(state, null, player) && Fixture.pickupCalls == 1,
                "native exception without proof is unresolved and never replayed");
        }
#endif
        private static PickupObject HealthItem(bool active, int id)
        {
            StatModifier modifier = new StatModifier { statToBoost = PlayerStats.StatType.Health,
                amount = 1, modifyType = StatModifier.ModifyMethod.ADDITIVE };
            return active ? (PickupObject)new PlayerItem { PickupObjectId = id, passiveStatModifiers = new[] { modifier } }
                : new PassiveItem { PickupObjectId = id, passiveStatModifiers = new[] { modifier } };
        }
        private static void RunAcquiredState()
        {
            foreach (bool clipMultiplier in new[] { false, true })
            {
                Fresh();
                PlayerController nativePlayer = new PlayerController();
                nativePlayer.stats.ammoCapacityMultiplier = clipMultiplier ? 1 : 1.5f;
                nativePlayer.stats.clipCapacityMultiplier = clipMultiplier ? 2 : 1;
                Gun prototype = Gun(20); prototype.ammo = 40;
                Gun native = nativePlayer.inventory.AddGunToInventory(prototype);
                string property = clipMultiplier ? "clip" : "ammo";
                Check(native != null && native.ammo == (clipMultiplier ? 40 : 60)
                    && native.ClipShotsRemaining == (clipMultiplier ? 20 : 10),
                    "native new gun " + property + " capacity branch");

                EtgMultiplayerPlugin plugin = Fresh();
                PlayerController player = new PlayerController();
                player.stats.ammoCapacityMultiplier = nativePlayer.stats.ammoCapacityMultiplier;
                player.stats.clipCapacityMultiplier = nativePlayer.stats.clipCapacityMultiplier;
                Gun input = Gun(20); input.ammo = 40;
                PickupState state = State(input); state.flags = 0; state.ammo = 40; state.clip = 10;
                plugin.ApplyPickupState(input, state, false);
                Check(!input.HasBeenPickedUp && input.ammo == 40, "new gun " + property + " ground remains unowned");
                Check(plugin.TryAcquireSharedEquipment(state, input, player), "acquired new gun " + property + " receipt completes");
                Gun acquired = player.inventory.AllGuns.Find(delegate(Gun candidate) { return candidate.PickupObjectId == 20; });
                Check(acquired != null && acquired.ammo == native.ammo && acquired.ClipShotsRemaining == native.ClipShotsRemaining,
                    "acquired new gun preserves native " + property + " capacity result");
                Check(plugin.TryAcquireSharedEquipment(state, null, player) && Fixture.addCalls == 1
                    && player.inventory.AllGuns.Count == 1, "acquired new gun " + property + " receipt replay is idempotent");
            }

            EtgMultiplayerPlugin retryPlugin = Fresh(); PlayerController retryPlayer = new PlayerController();
            retryPlayer.stats.ammoCapacityMultiplier = 1.5f; retryPlayer.stats.clipCapacityMultiplier = 2;
            Gun retryInput = Gun(21); retryInput.ammo = 40;
            PickupState retryState = State(retryInput); retryState.flags = 0; retryState.ammo = 40; retryState.clip = 10;
            retryPlugin.ApplyPickupState(retryInput, retryState, false);
            retryPlugin.throwApply = true;
            Check(!retryPlugin.TryAcquireSharedEquipment(retryState, retryInput, retryPlayer)
                && retryPlayer.inventory.AllGuns.Count == 1, "acquired capacity state failure retains native grant");
            retryPlugin.throwApply = false;
            Check(retryPlugin.TryAcquireSharedEquipment(retryState, null, retryPlayer)
                && Fixture.pickupCalls == 1 && Fixture.addCalls == 1, "acquired capacity retry does not repeat native pickup");
            Gun retryGun = retryPlayer.inventory.AllGuns.Find(delegate(Gun candidate) { return candidate.PickupObjectId == 21; });
            Check(retryGun != null && retryGun.ammo == 60 && retryGun.ClipShotsRemaining == 20,
                "acquired capacity retry preserves native ammo and clip");

            EtgMultiplayerPlugin dropPlugin = Fresh(); PlayerController dropPlayer = new PlayerController();
            dropPlayer.stats.ammoCapacityMultiplier = 1.5f; dropPlayer.stats.clipCapacityMultiplier = 2;
            Gun dropped = Gun(22); dropped.ammo = 40;
            PickupState dropState = State(dropped); dropState.flags = 11; dropState.ammo = 17; dropState.clip = 4;
            dropPlugin.ApplyPickupState(dropped, dropState, false);
            Check(dropped.HasBeenPickedUp && dropped.HasEverBeenAcquiredByPlayer && dropped.HasBeenStatProcessed
                && dropped.ammo == 17 && dropped.deserializations == 1, "dropped gun ground restores prior ownership and ammo");
            Check(dropPlugin.TryAcquireSharedEquipment(dropState, dropped, dropPlayer), "dropped gun receipt completes");
            Gun reowned = dropPlayer.inventory.AllGuns.Find(delegate(Gun candidate) { return candidate.PickupObjectId == 22; });
            Check(reowned != null && reowned.ammo == 17 && reowned.ClipShotsRemaining == 4,
                "dropped gun receipt preserves exact ammo and clip despite capacity modifiers");

            EtgMultiplayerPlugin recoveryPlugin = Fresh(); PlayerController recoveryPlayer = new PlayerController();
            recoveryPlayer.stats.ammoCapacityMultiplier = 1.5f; recoveryPlayer.stats.clipCapacityMultiplier = 2;
            Gun recoverySource = Gun(23); recoverySource.ammo = 40; recoverySource.HasBeenStatProcessed = true;
            PickupObjectDatabase.source = recoverySource;
            PickupState recoveryState = State(recoverySource); recoveryState.flags = 0; recoveryState.ammo = 17; recoveryState.clip = 4;
            Gun restored = recoveryPlugin.MountRecoveryGun(new RecoveryEquipment { state = recoveryState }, recoveryPlayer);
            Check(restored != null && restored.ammo == 17 && restored.ClipShotsRemaining == 4,
                "inventory recovery with unowned snapshot still restores exact ammo and clip");
            Check(restored != null && restored.HasBeenPickedUp && !restored.HasBeenStatProcessed && restored.deserializations == 1,
                "inventory recovery uses default acquired false and restores processed state");

            foreach (bool active in new[] { false, true })
            {
                string kind = active ? "active" : "passive";
                Fresh(); PlayerController nativePlayer = new PlayerController();
                PickupObject nativeFirst = HealthItem(active, 30), nativeSecond = HealthItem(active, 31);
                nativeFirst.Pickup(nativePlayer);
                Check(nativePlayer.healthHaver.maximumHealth == 4 && nativePlayer.healthHaver.currentHealth == 4
                    && nativeFirst.HasBeenStatProcessed, "native " + kind + " first health item processed");
                nativePlayer.healthHaver.currentHealth = 2;
                nativeSecond.Pickup(nativePlayer);
                Check(nativePlayer.healthHaver.maximumHealth == 5 && nativePlayer.healthHaver.currentHealth == 3,
                    "native " + kind + " second health item heals only its own increment");

                EtgMultiplayerPlugin plugin = Fresh(); PlayerController player = new PlayerController();
                PickupObject first = HealthItem(active, 30), second = HealthItem(active, 31);
                PickupState firstState = State(first), secondState = State(second);
                firstState.flags = secondState.flags = 0;
                plugin.ApplyPickupState(first, firstState, false);
                Check(plugin.TryAcquireSharedEquipment(firstState, first, player)
                    && player.healthHaver.maximumHealth == 4 && player.healthHaver.currentHealth == 4,
                    "acquired " + kind + " first health item completes");
                Check(first.HasBeenStatProcessed, "acquired " + kind + " retains native processed flag");
                player.healthHaver.currentHealth = 2;
                plugin.ApplyPickupState(second, secondState, false);
                Check(plugin.TryAcquireSharedEquipment(secondState, second, player)
                    && player.healthHaver.maximumHealth == 5, "acquired " + kind + " second health item changes maximum");
                Check(player.healthHaver.currentHealth == nativePlayer.healthHaver.currentHealth,
                    "acquired " + kind + " second health item does not heal the first item twice");
                float completedHealth = player.healthHaver.currentHealth;
                Check(plugin.TryAcquireSharedEquipment(firstState, null, player)
                    && plugin.TryAcquireSharedEquipment(secondState, null, player)
                    && player.healthHaver.currentHealth == completedHealth,
                    "acquired " + kind + " completed receipts do not regrant health");

                plugin = Fresh(); player = new PlayerController();
                PickupObject saved = active ? (PickupObject)new PlayerItem { PickupObjectId = 32 } : new PassiveItem { PickupObjectId = 32 };
                PickupState savedState = State(saved); savedState.flags = 6;
                savedState.timeCooldown = 12; savedState.damageCooldown = 23; savedState.roomCooldown = 2; savedState.uses = 3;
                plugin.ApplyPickupState(saved, savedState, false);
                Check(saved.HasBeenStatProcessed && saved.HasProcessedStatMods,
                    kind + " ground state restores processed flags");
                savedState.flags = 0;
                plugin.ApplyPickupState(saved, savedState, false);
                Check(!saved.HasBeenStatProcessed && !saved.HasProcessedStatMods,
                    kind + " ground state clears processed flags when snapshot is unprocessed");
                PickupObjectDatabase.source = saved;
                RecoveryEquipment equipment = new RecoveryEquipment { state = savedState };
                PickupObject prepared = plugin.CreateRecoveryItem(equipment, player);
                Check(plugin.MountRecoveryItem(prepared, equipment, player) && RecoveryItemMounted(prepared, player)
                    && !prepared.HasBeenStatProcessed && !prepared.HasProcessedStatMods,
                    kind + " inventory recovery restores snapshot flags after native processing");
                PlayerItem restoredActive = prepared as PlayerItem;
                FieldInfo pickedField = active ? ActivePickedThisRun : PassivePickedThisRun;
                Check((bool)pickedField.GetValue(prepared) && (!active || (restoredActive != null && restoredActive.CurrentTimeCooldown == 12
                    && restoredActive.CurrentDamageCooldown == 23 && restoredActive.CurrentRoomCooldown == 2 && restoredActive.numberOfUses == 3)),
                    kind + " recovery restores inventory flag and applicable active cooldowns and uses");
            }
        }
#if ACTIVE_DROP_PENDING
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private const int NpcJailKeyId = 392;
        private bool droppingGunSoulIntoPile, localDowned, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private bool ClientRecoveryBlocked, spawningSharedPickup, pendingStartSeen, shareKeyConsumed;
        private bool recoveryRuntimeEnabled = true, applyingRecovery, npcWinchesterRewardAdvancing;
        private int npcShopPurchasing, lastFollowedFloor = 1, nextDropId = 1;
        private float followLoadTimer = -1f, clientRecoveryTimer;
        private object clientLoadingFloor, currentFloorDescriptor = new object();
        private byte mySlot = 1;
        private Guid participantId = Guid.NewGuid();
        private readonly object manualPeer = new object();
        private string clientRecoveryPath = "fixture-memory", recoveryError;
        private byte[] lastClientJournalBytes;
        private long clientRecoveryWrites, dropRejectedByGateTotal, localDropsObserved, localDropsGrounded;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private int dropGateLogCount, localDropLogCount, writeCalls, sends;
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
#if HEART_DROP_FIXTURE
        private readonly HashSet<HeartStorageDropOrigin> pendingHeartStorageDropSpawns = new HashSet<HeartStorageDropOrigin>();
#endif
        private sealed class Vitals { public uint sequence = 1; }
        private readonly Vitals localVitals = new Vitals();
        private sealed class ClientRecoveryJournal { public bool ended; public int[] activeIds; public int escrowCount; }
        private ClientRecoveryJournal availableClientJournal;
        private static bool ReadShareKey(bool down) { return false; }
        private object PrivatePickupToShare() { return null; }
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        private static bool IsOwnedOrNonGroundPickup(PickupObject pickup)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            return pickup == null || pickup.IsBeingSold || player.inventory.AllGuns.Contains(pickup as Gun)
                || player.activeItems.Contains(pickup as PlayerItem) || player.passiveItems.Contains(pickup as PassiveItem);
        }
        private void TraceNpcRewardOrigin(PickupObject pickup, string reason, DebrisObject debris) { }
        private void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled) { }
        private void FlushNpcRewardReceipt(PickupObject pickup) { }
        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state) { return false; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool boss) { }
        private void RegisterOwnedHostPickup(int id, PickupObject pickup, Guid owner) { }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { UnityEngine.Object.Destroy(pickup); }
        private void DetachPickupInteraction(PickupObject pickup) { }
        private byte[] WrapRunPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, object peer) { sends++; }
        private bool CanCreateEnemyDummies() { return true; }
        private Guid ParticipantForSlot(int slot) { return participantId; }
        private bool QuarantineInvalidEscrows() { return false; }
        private void SetRecoveryError(string error) { recoveryError = error; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private ClientRecoveryJournal CaptureClientJournal()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            List<int> ids = new List<int>();
            foreach (PlayerItem item in player.activeItems) ids.Add(item.PickupObjectId);
            return new ClientRecoveryJournal { activeIds = ids.ToArray(), escrowCount = pendingDrops.Count };
        }
        private byte[] EncodeClientJournal(ClientRecoveryJournal journal)
        {
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream())
            using (System.IO.BinaryWriter writer = new System.IO.BinaryWriter(stream))
            {
                writer.Write(journal.activeIds.Length);
                foreach (int id in journal.activeIds) writer.Write(id);
                writer.Write(journal.escrowCount);
                return stream.ToArray();
            }
        }
        private void WriteRecoveryFile(string path, byte kind, byte[] bytes) { writeCalls++; }
#if ASYNC_PICKUP_RECOVERY_FIXTURE
        private const float RecoveryPersistSeconds = 0.5f;
        private bool hosting, clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, clientRecoveryDirty;
        private float sinceLastRx;
        private byte[] clientRecoveryWrite, writingClientJournalBytes;
        private ClientRecoveryJournal writingClientJournal;
        private readonly Dictionary<string, byte[]> failedClientRecoveryWrites = new Dictionary<string, byte[]>();
        private readonly FixtureRecoveryWriter recoveryFileWriter = new FixtureRecoveryWriter();
        private sealed class FixtureRecoveryWriter
        {
            public byte[] Enqueue(string path, byte kind, byte[] payload) { return payload; }
        }
        private bool CompleteClientRecoveryWrite(bool wait)
        {
            if (clientRecoveryWrite == null) return true;
            if (!wait) return false;
            WriteRecoveryFile(clientRecoveryPath, 2, clientRecoveryWrite);
            lastClientJournalBytes = writingClientJournalBytes;
            availableClientJournal = writingClientJournal;
            clientRecoveryWrite = null;
            return true;
        }
        private void AcknowledgeDurablePickupGrants(ClientRecoveryJournal journal) { }
#endif
        private sealed class BoundedActiveLoopStop : Exception { }
        private static int blockedBeforeOverflow, blockedDuringOverflow, successfulDrops, boundedStopCaught;
        private static int blockedOverflowCount;
        private static PlayerItem blockedOverflowItem;
        private static bool overflowInventoryStable;
        private static bool inCapacityOverflow, boundedLoopObserved;
        private static void CapacityObserve(PlayerController __instance)
        {
            if (__instance.activeItems.Count > 2) inCapacityOverflow = true;
        }
        private static void DropObserve(PlayerController __instance, PlayerItem __0, DebrisObject __result)
        {
            if (__result != null) { successfulDrops++; return; }
            if (!__instance.activeItems.Contains(__0)) return;
            if (!inCapacityOverflow) { blockedBeforeOverflow++; return; }
            if (blockedDuringOverflow == 0)
            {
                blockedOverflowCount = __instance.activeItems.Count;
                blockedOverflowItem = __0;
            }
            else if (blockedOverflowCount != __instance.activeItems.Count || !ReferenceEquals(blockedOverflowItem, __0))
                overflowInventoryStable = false;
            blockedDuringOverflow++;
            if (blockedDuringOverflow == 3)
            {
                boundedLoopObserved = true;
                Console.WriteLine("BOUNDED_ACTIVE_LOOP beforeOverflow=" + blockedBeforeOverflow
                    + " overflowRejected=" + blockedDuringOverflow + " count=" + __instance.activeItems.Count
                    + " capacity=2 inventoryStable=" + overflowInventoryStable);
                throw new BoundedActiveLoopStop();
            }
        }
        private static EtgMultiplayerPlugin ActiveScene(bool client)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            plugin.IsClient = client;
            PlayerController player = new PlayerController { MAX_ITEMS_HELD = 2 };
            GameManager.Instance.PrimaryPlayer = player;
            blockedBeforeOverflow = blockedDuringOverflow = successfulDrops = boundedStopCaught = 0;
            blockedOverflowCount = 0; blockedOverflowItem = null; overflowInventoryStable = true;
            inCapacityOverflow = boundedLoopObserved = false;
            for (int index = 0; index < 2; index++)
            {
                PlayerItem original = new PlayerItem { PickupObjectId = 200 + index };
                if (!plugin.TryAcquireSharedEquipment(State(original), original, player))
                    throw new InvalidOperationException("Initial inventory was not acquired normally.");
            }
            return plugin;
        }
        private static void RunActiveDropPending(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "DropActiveItem"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EquipmentDropAllowedPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EquipmentDroppedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "DropActiveItem"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DropObserve"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "UpdateInventoryMaxItems"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CapacityObserve"));
            EtgMultiplayerPlugin plugin = ActiveScene(true);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(player.activeItems.Count == 2 && plugin.pendingLocalDrops.Count == 0,
                "active pending setup owns two normally acquired items");
            PlayerItem first = new PlayerItem { PickupObjectId = 210 }, second = new PlayerItem { PickupObjectId = 211 };
            PickupState firstState = State(first), secondState = State(second);
            Check(plugin.TryAcquireSharedEquipment(firstState, first, player) && player.activeItems.Count == 2,
                "active pending first replacement completes at capacity two");
            Check(successfulDrops == 1 && plugin.pendingLocalDrops.Count == 1 && plugin.writeCalls == 1,
                "active pending native first drop saves then creates airborne pending");
            int calls = Fixture.pickupCalls;
            Check(!plugin.PersistClientRecovery() && plugin.writeCalls == 1,
                "active pending real persistence refuses while airborne");
            bool secondComplete = plugin.TryAcquireSharedEquipment(secondState, second, player);
            PickupAcquisition attempt = plugin.pickupAcquisitions[secondState];
            Check(!secondComplete && !attempt.attempted && Fixture.pickupCalls == calls && !second.destroyed,
                "active pending second acquisition defers before native");
            Check(player.activeItems.Count == 2 && !boundedLoopObserved && blockedBeforeOverflow == 0,
                "active pending capacity stays bounded without blocked loop");
            Check(!plugin.applyingPickupGrant && pickupAcquisition == null && !attempt.busy,
                "active pending deferral releases acquisition scope");
            PickupObjectDatabase.source = second;
            int clones = Fixture.instantiateCalls;
            Check(!plugin.TryAcquireSharedEquipment(secondState, null, player) && !attempt.attempted
                && Fixture.pickupCalls == calls && Fixture.instantiateCalls == clones,
                "active pending null pickup defers before instantiate on same receipt");
            if (!boundedLoopObserved)
            {
                LocalDrop airborne = new List<LocalDrop>(plugin.pendingLocalDrops.Values)[0];
                airborne.debris.Land();
                Check(plugin.pendingLocalDrops.Count == 0 && plugin.pendingDrops.Count == 1
                    && plugin.pendingDrops[1].durable && plugin.sends == 1 && plugin.writeCalls == 2,
                    "active pending landing persists escrow before send");
                Check(plugin.TryAcquireSharedEquipment(secondState, second, player) && player.activeItems.Count == 2
                    && Fixture.pickupCalls == calls + 1 && plugin.pendingLocalDrops.Count == 1,
                    "active pending same deferred receipt acquires after landing");
                calls = Fixture.pickupCalls;
                Check(plugin.TryAcquireSharedEquipment(secondState, null, player) && Fixture.pickupCalls == calls,
                    "active pending completed receipt remains usable with new airborne drop");
            }
            else
            {
                Console.WriteLine("NOT_OBSERVED_AFTER_BOUNDED_STOP landing persists escrow; deferred receipt resumes; completed receipt replays.");
                Check(false, "active pending landing persists escrow before send");
                Check(false, "active pending same deferred receipt acquires after landing");
                Check(false, "active pending completed receipt remains usable with new airborne drop");
            }

            plugin = ActiveScene(true); player = GameManager.Instance.PrimaryPlayer;
            first = new PlayerItem { PickupObjectId = 220 }; firstState = State(first);
            plugin.throwApply = true;
            Check(!plugin.TryAcquireSharedEquipment(firstState, first, player)
                && plugin.pickupAcquisitions[firstState].attempted && plugin.pendingLocalDrops.Count == 1,
                "active pending inserted receipt waits only for state application");
            calls = Fixture.pickupCalls;
            plugin.throwApply = false;
            Check(plugin.TryAcquireSharedEquipment(firstState, null, player) && Fixture.pickupCalls == calls
                && player.activeItems.Contains(first) && player.activeItems.Count == 2,
                "active pending attempted receipt retries state with airborne drop");

            plugin = ActiveScene(false); player = GameManager.Instance.PrimaryPlayer;
            first = new PlayerItem { PickupObjectId = 230 }; second = new PlayerItem { PickupObjectId = 231 };
            Check(plugin.TryAcquireSharedEquipment(State(first), first, player) && plugin.pendingLocalDrops.Count == 1,
                "active pending host first replacement creates pending drop");
            Check(plugin.TryAcquireSharedEquipment(State(second), second, player) && player.activeItems.Count == 2
                && plugin.pendingLocalDrops.Count == 2 && successfulDrops == 2 && plugin.writeCalls == 0,
                "active pending host is not deferred by client pending rule");
            Console.WriteLine("BOUNDARIES real acquisition/drop/persistence gates and native GetEquippedWith/Drop/UpdateInventoryMaxItems; "
                + "native health and capacity statement slices; fixture inventory/escrow journal capture and binary codec, write counter in memory; "
                + "Unity spawn and NPC/transport sinks; no game or durable disk receipt.");
        }
#endif
        private static void ShapeTests()
        {
            MethodInfo add = AccessTools.Method(typeof(List<Gun>), "Add");
            CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, add);
            call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            call.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            List<CodeInstruction> output = new List<CodeInstruction>(PickupGunAcquisitionTranspiler(
                new CodeInstruction[] { call, new CodeInstruction(OpCodes.Ret) }));
            Check(call.blocks.Count == 2 && call.opcode == OpCodes.Callvirt && output[0].blocks.Count == 1 && output[2].blocks.Count == 1, "transpiler preserves input and exception boundary");
            bool refused = false;
            try { new List<CodeInstruction>(PickupGunAcquisitionTranspiler(new CodeInstruction[] { new CodeInstruction(OpCodes.Ret) })); } catch (InvalidOperationException) { refused = true; }
            Check(refused, "missing native insertion refuses install");
            refused = false;
            try { new List<CodeInstruction>(PickupGunAcquisitionTranspiler(new CodeInstruction[] { call, call, new CodeInstruction(OpCodes.Ret) })); } catch (InvalidOperationException) { refused = true; }
            Check(refused, "ambiguous native insertion refuses install");
        }
    }
}
