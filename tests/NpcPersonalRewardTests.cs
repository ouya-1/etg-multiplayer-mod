using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    public class Object
    {
        public bool destroyed;
        public virtual string name { get; set; }
        public static implicit operator bool(Object value)
        {
#if NPC_RAT_FIXTURE
            Component component = value as Component;
            return value != null && !value.destroyed && (component == null || component.gameObject == null || !component.gameObject.destroyed);
#else
            return value != null && !value.destroyed;
#endif
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object
        {
            if (LootEngine.ThrowOnInstantiate) throw new InvalidOperationException("fixture spawn failure");
            GameObject clone = ((GameObject)(object)original).Clone();
            clone.transform.position = position;
            return (T)(object)clone;
        }
        public static T Instantiate<T>(T original) where T : Object { return Instantiate(original, Vector3.zero, Quaternion.identity); }
        public static T[] FindObjectsOfType<T>() where T : Component
        {
            return Fixture.spawnedObjects.Where(value => !value.destroyed && value.activeInHierarchy)
                .SelectMany(value => value.GetComponents<T>()).ToArray();
        }
        public static void Destroy(Object value)
        {
            value.destroyed = true;
            GameObject gameObject = value as GameObject;
            foreach (IEnumerator routine in Fixture.coroutines.Where(entry => ReferenceEquals(entry.Value, value)
                || (gameObject != null && ReferenceEquals(entry.Value.gameObject, gameObject)))
                .Select(entry => entry.Key).ToArray()) Fixture.coroutines.Remove(routine);
            if (gameObject != null)
            {
                Chest chest = gameObject.GetComponent<Chest>();
                if (chest != null) StaticReferenceManager.AllChests.Remove(chest);
            }
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public override string name { get { return gameObject.name; } set { gameObject.name = value; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() where T : class { return gameObject.GetComponents<T>(); }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : class
        {
#if NPC_RAT_FIXTURE
            for (Transform parent = transform; parent != null; parent = parent.parent)
            {
                T found = parent.gameObject == null ? null : parent.gameObject.GetComponent<T>();
                if (found != null) return found;
            }
            return null;
#else
            return GetComponent<T>();
#endif
        }
        public T[] GetComponentsInChildren<T>() where T : class
        {
            T component = GetComponent<T>(); return component == null ? new T[0] : new T[] { component };
        }
        public int GetInstanceID() { return gameObject.id; }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public Renderer renderer = new Renderer();
        public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) Fixture.coroutines.Add(routine, this); }
    }
    public partial class GameObject : Object
    {
        private static int next;
        public readonly int id = ++next;
        private readonly List<Component> components = new List<Component>();
        public bool activeInHierarchy = true;
        public Transform transform;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T(); component.gameObject = this; components.Add(component); return component;
        }
        public T GetComponent<T>() where T : class { return components.Where(value => !value.destroyed).OfType<T>().FirstOrDefault(); }
        public T[] GetComponents<T>() where T : class { return components.Where(value => !value.destroyed).OfType<T>().ToArray(); }
        public T GetOrAddComponent<T>() where T : Component, new() { return GetComponent<T>() ?? AddComponent<T>(); }
        public T[] GetInterfaces<T>() { return new T[0]; }
        public void SetActive(bool value) { activeInHierarchy = value; }
        public GameObject Clone()
        {
            GameObject result = new GameObject { name = name + "(Clone)" };
            foreach (Component source in components)
            {
                if (source.destroyed) continue;
                Component copy = (Component)Activator.CreateInstance(source.GetType());
                for (Type type = source.GetType(); type != typeof(Component); type = type.BaseType)
                    foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (!field.IsInitOnly && !field.IsNotSerialized
                            && (field.IsPublic || field.IsDefined(typeof(SerializeField), false))
                            && !typeof(Delegate).IsAssignableFrom(field.FieldType))
                        {
                            object value = field.GetValue(source);
                            IList list = value as IList;
                            if (list != null && !field.FieldType.IsArray)
                            {
                                IList copied = (IList)Activator.CreateInstance(field.FieldType);
                                foreach (object entry in list) copied.Add(entry);
                                value = copied;
                            }
                            if (!(value is Sprite) && !(value is SpeculativeRigidbody) && !(value is Renderer))
                                field.SetValue(copy, value);
                        }
                copy.gameObject = result; result.components.Add(copy);
            }
#if NPC_RAT_FIXTURE
            Fixture.CloneRatFsm(result);
#endif
            Fixture.spawnedObjects.Add(result);
            Chest chest = result.GetComponent<Chest>();
            if (chest != null) StaticReferenceManager.AllChests.Add(chest);
            return result;
        }
    }
    public partial class Transform { public GameObject gameObject; public Transform parent; public Vector3 position, localPosition; }
    public class Renderer : Component { public bool enabled = true; }
    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public static Vector2 up { get { return new Vector2(0, 1); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3 { x = value.x, y = value.y }; }
    }
    public partial struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 down { get { return new Vector3 { y = -1 }; } }
        public static Vector3 operator *(Vector3 value, float amount) { return new Vector3 { x = value.x * amount, y = value.y * amount, z = value.z * amount }; }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3 { x = first.x + second.x, y = first.y + second.y }; }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3 { x = first.x - second.x, y = first.y - second.y }; }
        public static Vector3 operator -(Vector3 value) { return new Vector3 { x = -value.x, y = -value.y, z = -value.z }; }
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float first, float second, float third) { return identity; }
        public static Vector3 operator *(Quaternion rotation, Vector3 value) { return value; }
    }
    public struct Bounds { public Vector3 extents; }
    public static class Time { public static float unscaledTime, unscaledDeltaTime = 0.1f; }
    public static class Debug { public static void LogError(string message) { throw new Exception(message); } public static void Log(string message) { } }
    public struct Color { public static Color black; }
    public static class Mathf
    {
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
    }
    public static class Shader
    {
        public static float mapActive;
        public static void SetGlobalFloat(string name, float value) { mapActive = value; }
    }
}
public enum VectorConversions { Floor }
public partial struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
    public Vector3 ToVector3() { return new Vector3 { x = x, y = y }; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
public static partial class FixtureExtensions
{
    public static IntVector2 IntXY(this Vector3 value, VectorConversions mode) { return new IntVector2((int)value.x, (int)value.y); }
    public static Vector3 WithZ(this Vector3 value, float height) { value.z = height; return value; }
    public static Vector2 XY(this Vector3 value) { return value; }
    public static Vector3 ToVector3ZUp(this Vector2 value) { return value; }
    public static IntVector2 ToIntVector2(this Vector2 value, VectorConversions mode) { return new IntVector2((int)value.x, (int)value.y); }
    public static RoomHandler GetAbsoluteRoom(this Vector2 value) { return GameManager.Instance.Dungeon.data.Entrance; }
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return GameManager.Instance.Dungeon.data.Entrance; }
}
public class Sprite : Component
{
    public bool enabled = true;
    public Renderer renderer = new Renderer();
    public Vector2 WorldCenter;
    public Bounds GetBounds() { return new Bounds(); }
    public void UpdateZDepth() { }
    public void ForceBuild() { }
}
public class tk2dBaseSprite { public enum Anchor { MiddleCenter } }
public class tk2dSprite : Sprite { public void PlaceAtPositionByAnchor(Vector2 position, tk2dBaseSprite.Anchor anchor) { } }
public class SquishyBounceWiggler : Component { }
public class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter, UnitBottomLeft, UnitTopRight;
    public bool CollideWithOthers;
    public void Initialize() { }
    public void Reinitialize() { }
}
public static class PhysicsEngine { public static Vector2 PixelToUnit(IntVector2 value) { return new Vector2(value.x / 16f, value.y / 16f); } }
public class EphemeralObject { public enum EphemeralPriority { Critical } }
public class DebrisObject : Component
{
    public bool Static, HasBeenTriggered, PreventFallingInPits, shouldUseSRBMotion, canRotate;
    public float additionalHeightBoost, angularVelocity;
    public EphemeralObject.EphemeralPriority Priority;
    public Sprite sprite = new Sprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Action<DebrisObject> OnGrounded, OnTouchedGround;
    public void AssignFinalWorldDepth(float value) { }
    public void FlagAsPickup() { }
    public void Trigger(Vector3 velocity, float height) { HasBeenTriggered = true; Static = true; }
}
public class HealthHaver
{
    public bool IsDead;
    public float Armor;
    public void ForceSetCurrentHealth(float value) { }
}
public class FixtureAnimator
{
    public void Play(string animation = null) { }
}
public class BraveBehaviour : MonoBehaviour
{
    public Sprite sprite = new Sprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public FixtureAnimator spriteAnimator = new FixtureAnimator();
    public MajorBreakable majorBreakable { get { return GetComponent<MajorBreakable>(); } }
}
public class GameActor : BraveBehaviour
{
    public Gun CurrentGun;
    public Transform GunPivot = new Transform();
    public bool SpriteFlipped;
    public HealthHaver healthHaver = new HealthHaver();
}
public partial class AIActor : GameActor
{
    public enum AwakenAnimationType { Default }
    public static AIActor last;
    public List<PickupObject> AdditionalSafeItemDrops = new List<PickupObject>();
    public bool HasDonePlayerEnterCheck, IsMimicEnemy = true;
    public RoomHandler parentRoom;
    public static AIActor Spawn(AIActor prefab, IntVector2 position, RoomHandler room, bool correctForWalls = false,
        AwakenAnimationType awakenAnimType = AwakenAnimationType.Default, bool autoEngage = true)
    {
        AIActor actor = new GameObject().AddComponent<AIActor>();
        actor.parentRoom = room;
        actor.transform.position = position.ToVector3();
        last = actor; Fixture.actorsSpawned++;
        if (EtgMultiplayer.EtgMultiplayerPlugin.Instance.IsClient) Fixture.clientActors++;
        return actor;
    }
}
public static class EnemyDatabase { public static AIActor GetOrLoadByGuid(string guid) { return new GameObject().AddComponent<AIActor>(); } }
public static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
public enum PlayableCharacters { Pilot, Eevee, Gunslinger }
public class PlayerStats
{
    public enum StatType { AdditionalItemCapacity }
    public void RecalculateStats(PlayerController player, bool first = false, bool second = false)
    {
        if (Fixture.onRecalculate != null) Fixture.onRecalculate(player);
    }
}
public class StatModifier { public enum ModifyMethod { ADDITIVE } public PlayerStats.StatType statToBoost; public ModifyMethod modifyType; public float amount; public bool isMeatBunBuff; }
public class Consumables { public int KeyBullets, Currency; }
public partial class PlayerController : GameActor
{
    public bool IsGhost, PastAccessible;
    public bool HasReceivedNewGunThisFloor, CharacterUsesRandomGuns, IsTemporaryEeveeForUnlock, HasTakenDamageThisRun, HasFiredNonStartingGun, IsUsingAlternateCostume;
    public PlayableCharacters characterIdentity;
    public int Blanks, MasteryTokensCollectedThisRun, DeathsThisRun;
    public int maxActiveItemsHeld = 1;
    public Consumables carriedConsumables = new Consumables();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    public List<int> startingActiveItemIds, startingPassiveItemIds;
    public Vector3 unadjustedAimPoint;
    public Vector3 LockedApproximateSpriteCenter;
    public PlayerStats stats = new PlayerStats();
    public RoomHandler CurrentRoom = new RoomHandler();
    public Vector2 CenterPosition;
    public GunInventory inventory;
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public Action<PlayerController> OnNewFloorLoaded;
    public PlayerController() { inventory = new GunInventory(this); }
    public void GetEquippedWith(PlayerItem item) { activeItems.Add(item); }
    public void RemoveAllPassiveItems() { foreach (PassiveItem item in passiveItems) UnityEngine.Object.Destroy(item.gameObject); passiveItems.Clear(); }
    public void RemoveAllActiveItems() { foreach (PlayerItem item in activeItems) UnityEngine.Object.Destroy(item.gameObject); activeItems.Clear(); }
    public void ChangeToRandomGun() { }
    public void PlayEffectOnActor(GameObject effect, Vector3 offset) { }
    public void DoVibration(Vibration.Time time, Vibration.Strength strength) { }
    public void SwapToAlternateCostume() { IsUsingAlternateCostume = !IsUsingAlternateCostume; }
    private void DontDontDestroyOnLoad(GameObject item) { }
    public int purchases;
    public void HandleItemPurchased(object value) { purchases++; }
    public void TriggerItemAcquisition() { }
}
public partial class PickupObject : BraveBehaviour
{
    public enum ItemQuality { EXCLUDED = -100, SPECIAL = -50, COMMON = 0, D, C, B, A, S }
    public int PickupObjectId;
    [NonSerialized] public bool IsBeingSold, HasBeenStatProcessed, HasProcessedStatMods, ClearIgnoredByRatFlagOnPickup;
    public bool IgnoredByRat, ItemSpansBaseQualityTiers;
    public string DisplayName = "fixture";
    public EncounterTrackable encounterTrackable;
    protected bool m_isBeingEyedByRat;
    protected Color m_alienPickupColor;
#if !NPC_RAT_FIXTURE
    public void OnSharedPickup() { }
#endif
    public bool ShouldBeDestroyedOnExistence(bool ignore = false) { return false; }
    public void HandleEncounterable(PlayerController player) { }
    public void HandleLootMods(PlayerController player) { }
    public void GetRidOfMinimapIcon() { }
    public bool CanActuallyBeDropped(PlayerController player) { return true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void Pickup(PlayerController player) { }
    public virtual void MidGameSerialize(List<object> data) { }
    public virtual void MidGameDeserialize(List<object> data)
    {
        if (this is ChestTeleporterItem) Fixture.deserializations++;
    }
}
public interface IGunInheritable { void InheritData(Gun gun); }
public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public static class ArkController { public static bool IsResettingPlayers; }
public class Projectile { }
public class ProjectileModule
{
    public enum ShootStyle { Charged, SemiAutomatic }
    public ShootStyle shootStyle;
    public List<Projectile> projectiles;
    public ProjectileModule GetChargeProjectile(float value) { return this; }
    public Projectile Projectile;
}
public partial class Gun : PickupObject
{
    [NonSerialized] public bool HasEverBeenAcquiredByPlayer;
    public bool HasBeenPickedUp, InfiniteAmmo;
    public bool IsMinusOneGun { get; set; }
    public bool CanBeDropped = true, CanBeSold = true;
    private bool m_isThrown;
    public int ammo, ArmorToGainOnPickup, AdjustedMaxAmmo, ClipShotsRemaining, ClipCapacity;
    public int CurrentAmmo { get { return ammo; } }
    public List<int> DuctTapeMergedGunIDs;
    public string prefabName = "";
    public Transform PrimaryHandAttachPoint;
    public ProjectileModule DefaultModule;
    public bool UsesRechargeLikeActiveItem;
    private float m_remainingActiveCooldownAmount;
    public void Initialize(GameActor owner) { }
    public int GetBaseMaxAmmo() { return 1; }
    public void GainAmmo(int value) { ammo += value; }
    public void GainAmmo(Gun other) { ammo += other.ammo; }
    public void LoseAmmo(int value) { ammo -= value; }
    public void HandleSpriteFlip(bool flipped) { }
    public void CeaseAttack(bool value) { }
    [MethodImpl(MethodImplOptions.NoInlining)] public DebrisObject DropGun(float force = 4f)
    {
        DebrisObject debris = gameObject.GetOrAddComponent<DebrisObject>();
        debris.Trigger(Vector3.zero, 0.5f); return debris;
    }
}
public partial class GunInventory
{
    private GameActor m_owner;
    private readonly List<Gun> m_guns = new List<Gun>();
    private readonly List<float> m_perGunDrainData = new List<float>();
    private readonly Dictionary<Gun, float> m_gunStowedTime = new Dictionary<Gun, float>();
    private Gun m_currentGun;
    public int maxGuns = 10;
    public GunInventory(GameActor owner) { m_owner = owner; }
    public int GunCountModified { get { return m_guns.Count; } }
    public List<Gun> AllGuns { get { return m_guns; } }
    private Gun GetOwnedCopy(Gun input) { return m_guns.FirstOrDefault(gun => gun.PickupObjectId == input.PickupObjectId); }
    public void RemoveGunFromInventory(Gun gun) { m_guns.Remove(gun); }
    public void ChangeGun(int amount, bool newGun = false, bool unused = false) { }
    public Gun GetTargetGunWithChange(int amount) { return m_guns.FirstOrDefault(); }
    public void DestroyAllGuns() { foreach (Gun gun in m_guns) UnityEngine.Object.Destroy(gun.gameObject); m_guns.Clear(); }
}
public partial class PassiveItem : PickupObject
{
    [NonSerialized] protected bool m_pickedUpThisRun, m_pickedUp;
    protected PlayerController m_owner;
    protected void DisableEffect(PlayerController player) { }
    protected void RegisterMinimapIcon() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public override void Pickup(PlayerController player)
    {
        player.passiveItems.Add(this); m_pickedUpThisRun = m_pickedUp = true;
    }
}
public partial class BulletThatCanKillThePast : PassiveItem { }
public class ChestBrokenImprovementItem : PassiveItem { }
public class SimpleSpriteRotator : Component { }
public partial class PlayerItem : PickupObject
{
    [NonSerialized] protected bool m_pickedUpThisRun, m_pickedUp;
    [NonSerialized] public PlayerController LastOwner;
    [NonSerialized] public bool ForceAsExtant;
    private int m_baseSpriteID, remainingRoomCooldown;
    private float remainingDamageCooldown, remainingTimeCooldown;
    public int numberOfUses = 1;
    public Action OnPreDropEvent;
    public Action<PlayerController> OnPickedUp;
    public float CurrentTimeCooldown { get { return remainingTimeCooldown; } set { remainingTimeCooldown = value; } }
    public float CurrentDamageCooldown { get { return remainingDamageCooldown; } set { remainingDamageCooldown = value; } }
    public int CurrentRoomCooldown { get { return remainingRoomCooldown; } set { remainingRoomCooldown = value; } }
    protected virtual void OnPreDrop(PlayerController player) { }
    protected void ResetSprite() { }
}
public class RobotUnlockTelevisionItem : PlayerItem { }
public class CurrencyPickup : PickupObject { public int currencyValue; public bool IsMetaCurrency; }
public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Normal } public AmmoPickupMode mode; }
public class SilencerItem : PlayerItem { }
public class MetronomeItem : PassiveItem { }
public class Bloodthirst : Component { }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public partial class EncounterTrackable : UnityEngine.Object
{
    public static bool SuppressNextNotification;
    public bool m_doNotificationOnEncounter;
    public void HandleEncounter() { }
}
public static class PileOfDarkSoulsPickup { public static bool IsPileOfDarkSoulsPickup; }
public static class PlatformInterface { public static void SetAlienFXColor(Color color, float value) { } }
public class FixturePlatform { public void AchievementUnlock(Achievement achievement) { } }
public enum Achievement { PREFIRE_ON_MIMIC }
public static class Vibration { public enum Time { Quick } public enum Strength { Medium } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject source) { } }
public static class ResourceCache
{
    public static UnityEngine.Object Acquire(string name) { GameObject effect = new GameObject(); effect.AddComponent<tk2dSprite>(); return effect; }
}
public static class SpriteOutlineManager
{
    public static void RemoveOutlineFromSprite(Sprite sprite, bool deparent) { }
    public static void AddOutlineToSprite(Sprite sprite, Color color, float size) { }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public bool BossHealthBarVisible;
    public GameUIRoot notificationController { get { return this; } }
    public void DoNotification(EncounterTrackable trackable, bool onlyIfSynergy) { }
    public void RemovePassiveItemFromDock(PassiveItem item) { }
}
public class MidGameSaveData
{
    public static bool IsInitializingPlayerData;
    [MethodImpl(MethodImplOptions.NoInlining)] public void InitializePlayerData(PlayerController player) { }
}
public static class DuctTapeItem { public static void DuctTapeGuns(Gun first, Gun second) { } }
public class GenericLootTable
{
    public bool CompletesSynergy;
    public GameObject item;
    public GameObject SelectByWeightWithoutDuplicatesFullPrereqs(object context) { return item; }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject item; return items.TryGetValue(id, out item) ? item : null; }
}
public enum GungeonFlags { ITEMSPECIFIC_AMMONOMICON_COMPLETE }
public enum TrackedStats { GUNS_PICKED_UP, ITEMS_TAKEN_BY_RAT }
public static class GlobalItemIds { public const int UnfinishedGun = 1, FinishedGun = 2, Key = 67; }
public partial class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public static bool HasInstance { get { return true; } }
    public bool IsRainbowRun;
    public bool GetFlag(GungeonFlags flag) { return false; }
    public void RegisterStatChange(TrackedStats stat, float value)
    {
#if NPC_RAT_FIXTURE
        if (stat == TrackedStats.ITEMS_TAKEN_BY_RAT) ratThefts += value;
#endif
    }
}
public partial class RewardManager
{
    public Chest Synergy_Chest, S_Chest, A_Chest, B_Chest, C_Chest, D_Chest;
    public object BowlerNoteOtherSource, BowlerNoteChest, BowlerNoteMimic;
    public int daveReward = 100;
    public GameObject GetRewardObjectDaveStyle(PlayerController player) { return PickupObjectDatabase.items[daveReward].gameObject; }
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public static List<object> unassignedInteractableObjects = new List<object>();
        public partial class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
        public Area area = new Area();
        public Chest nearest;
        public readonly HashSet<Chest> interactables = new HashSet<Chest>();
        public object GetNearestInteractable(Vector2 position, float distance, PlayerController player) { return nearest; }
        public void DeregisterInteractable(Chest chest)
        {
            if (!interactables.Remove(chest)) throw new InvalidOperationException("unregistered chest deregistered");
        }
        public enum RewardLocationStyle { Original }
        public IntVector2 GetBestRewardLocation(IntVector2 size, RewardLocationStyle style, bool giveChestBuffer) { return IntVector2.One; }
        public IntVector2 GetBestRewardLocation(IntVector2 size, Vector2 position) { return IntVector2.One; }
    }
    public partial class Dungeon : MonoBehaviour { public DungeonData data = new DungeonData(); public int BossMasteryTokenItemId; }
    public class DungeonData
    {
        public RoomHandler Entrance = new RoomHandler();
        public bool missingMimicRoom;
        public RoomHandler GetRoomFromPosition(IntVector2 position) { return missingMimicRoom ? null : Entrance; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return Entrance; }
        public class Cell { public bool isOccupied; }
        private readonly Dictionary<IntVector2, Cell> cells = new Dictionary<IntVector2, Cell>();
        public Cell this[IntVector2 cell]
        {
            get { Cell value; if (!cells.TryGetValue(cell, out value)) cells[cell] = value = new Cell(); return value; }
        }
    }
}
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SPECIAL } }
public partial class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum LevelOverrideState { NONE, CHARACTER_PAST, FOYER, END_TIMES, TUTORIAL }
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsFoyer, IsLoadingLevel;
    public bool InTutorial;
    public static bool AUDIO_ENABLED;
    public static void BroadcastRoomTalkDoerFsmEvent(string name) { }
    public LevelOverrideState CurrentLevelOverrideState;
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public Dungeon Dungeon = new GameObject().AddComponent<Dungeon>();
    public RewardManager RewardManager = new RewardManager();
    public GameType CurrentGameType { [MethodImpl(MethodImplOptions.NoInlining)] get { return GameType.SINGLE_PLAYER; } }
    public int NumberOfLivingPlayers { get { return 1; } }
    public PlayerController GetOtherPlayer(PlayerController player) { return SecondaryPlayer; }
    public string InjectedFlowPath;
    public FixturePlatform platformInterface = new FixturePlatform();
    public void DelayedLoadNextLevel(float delay) { Fixture.floorLoads++; }
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public void FadeToBlack(float delay) { Fixture.fades++; }
}
public partial class TalkDoerLite : Component
{
    public PlayerController TalkingPlayer;
    public Sprite sprite = new Sprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
namespace HutongGames.PlayMaker.Actions
{
    public class FsmInt { public int Value; }
    public partial class Fsm { public string Name; }
    public partial class FsmState { public string Name; }
    public class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm = new Fsm();
        public FsmState State = new FsmState();
        public bool finished;
        public virtual void Awake() { }
        public virtual void OnLateUpdate() { }
        public virtual void OnEnter() { }
        public void Finish() { finished = true; }
    }
    public class BraveFsmStateAction : FsmStateAction
    {
        public SynergraceTestCompletionPossible selection;
        protected T FindActionOfType<T>() where T : class { return selection as T; }
    }
    public class SynergraceTestCompletionPossible { public GameObject SelectedPickupGameObject; }
    public partial class SynergraceGiveSelectedPickup : BraveFsmStateAction { }
    public partial class SpawnPickup : FsmStateAction
    {
        public enum Mode { SpecifyPickup, LootTable, DaveStyleFloorReward }
        public enum SpawnLocation { GiveToPlayer, AtPlayer, AtTalkDoer, OffsetFromPlayer, OffsetFromTalkDoer, RoomSpawnPoint, GiveToBothPlayers }
        public Mode mode;
        public FsmInt pickupId = new FsmInt();
        public SpawnLocation spawnLocation;
        public GenericLootTable lootTable;
        public Vector2 spawnOffset;
    }
    public class TestCoopMode : FsmStateAction { }
    public partial class ThievingRatGrabby : FsmStateAction
    {
        public PickupObject TargetObject;
#if !NPC_RAT_FIXTURE
        private IEnumerator HandleGrabby() { yield break; }
#endif
    }
}
public class ShopItemController { public void Interact(PlayerController player) { } }
public class BasicInteractItemGiver { public void Interact(PlayerController player) { } }
public class CrestDoorController { public void Interact(PlayerController player) { } }
public class GunberMuncherController { public void TossPlayerEquippedGun(PlayerController player) { } }
public class WitchCauldronController { public void TossPlayerEquippedGun(PlayerController player) { } }
public class FlippableCover : Component { }
public class MajorBreakable : Component
{
    public bool IsDestroyed;
    public bool TemporarilyInvulnerable, usesTemporaryZeroHitPointsState;
    public float HitPoints = 10;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Break(Vector2 direction)
    {
        IsDestroyed = true; Chest chest = GetComponent<Chest>(); if (chest != null) chest.OnBroken();
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ApplyDamage(float damage, Vector2 direction, bool first, bool second, bool third)
    {
        HitPoints -= damage; if (HitPoints <= 0) Break(direction);
    }
}
public class Minimap
{
    public static Minimap Instance = new Minimap();
    public void DeregisterRoomIcon(RoomHandler room, object icon) { }
}
public partial class Chest : BraveBehaviour
{
    public enum SpecialChestIdentifier { NORMAL, SECRET_RAINBOW }
    public static Chest last;
    public static bool m_IsCoopMode;
    public bool IsLocked, IsOpen, IsRainbowChest, m_isGlitchChest, m_forceDropOkayForRainbowRun, pickedUp, m_temporarilyUnopenable, IsMimic;
    public bool IsGlitched { get { return m_isGlitchChest; } set { m_isGlitchChest = value; } }
    public IntVector2 mimicOffset;
    public string MimicGuid, overrideOpenAnimName, openAnimName;
    public bool AlwaysBroadcastsOpenEvent, IsMirrorChest, IsTruthChest;
    private RoomHandler m_registeredIconRoom;
    private object minimapIconInstance;
    public bool m_isMimic { get { return IsMimic; } set { IsMimic = value; } }
    public FixtureAnimator[] SubAnimators = new FixtureAnimator[0];
    public RoomHandler m_room;
    public SpecialChestIdentifier ChestIdentifier;
    public List<int> forceContentIds;
    public GenericLootTable lootTable = new GenericLootTable();
    public List<PickupObject> contents = new List<PickupObject>();
    public Transform spawnTransform;
    public int spawnEnvironmentId;
    public RoomHandler GetAbsoluteParentRoom() { return m_room; }
    public void DeregisterChestOnMinimap() { }
    public void ForceKillFuse() { }
    public void GetRidOfBowler() { }
    public void RevealSecretRainbow() { }
    public void HandleGeneratedMagnificence() { }
    private IEnumerator GiveCoopPartnerBack(bool doDelay = true) { Fixture.revivals++; yield break; }
    private void DetermineContents(PlayerController player)
    {
        if (forceContentIds != null) contents = forceContentIds.Select(PickupObjectDatabase.GetById).ToList();
    }
    private IEnumerator HandleSynergyGambleChest(PlayerController player)
    {
        DetermineContents(player);
        yield return null;
        StartCoroutine(PresentItem());
    }
    public static Chest Spawn(Chest prefab, IntVector2 position) { return Spawn(prefab, position, new RoomHandler(), false); }
    public static Chest Spawn(Chest prefab, IntVector2 position, RoomHandler room, bool forceNoMimic)
    {
        return Spawn(prefab, position.ToVector3(), room, forceNoMimic);
    }
    private void HandleSpawnBehavior()
    {
        last = this; spawnEnvironmentId = EtgMultiplayer.EtgMultiplayerPlugin.EnvironmentProbe(this);
        m_room.interactables.Add(this);
        StartCoroutine(SpawnBehavior_CR());
    }
    private IEnumerator SpawnBehavior_CR()
    {
        if (m_IsCoopMode && !IsOpen) Fixture.coopVisuals++;
        yield return null;
        if (m_IsCoopMode && !IsOpen) Fixture.coopVisuals++;
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void RoomEntered(PlayerController player)
    {
        if (!m_IsCoopMode) Fixture.fuseChecks++;
    }
    public void OnBroken() { StartCoroutine(PresentItem()); }
    public void DamageMimic() { OnDamaged(1f); }
    private IEnumerator MimicIdleAnimCR()
    {
        while (m_IsCoopMode && IsMimic) yield return null;
        Fixture.mimicBreaths++;
    }
    public void BreatheMimic() { StartCoroutine(MimicIdleAnimCR()); }
    private IEnumerator PresentItem()
    {
        yield return null;
        SpewContentsOntoGround(contents.Select(item => new Transform()).ToList());
    }
    protected void BecomeViableItem(DebrisObject debris) { }
    [MethodImpl(MethodImplOptions.NoInlining)] private IEnumerator HandleRainbowRunLootProcessing(List<DebrisObject> items)
    {
        Fixture.rainbowNative++; yield break;
    }
}
public class ArtfulDodgerRoomController
{
    public PlayerController gamePlayingPlayer;
    public Chest prefab;
    public IEnumerator HandleReward()
    {
        yield return null;
        Chest.Spawn(prefab, new IntVector2(3, 4), new RoomHandler(), true);
    }
}
public partial class CachedChestData
{
    private bool m_glitch, m_rainbow, m_synergy, m_isLocked;
    private PickupObject.ItemQuality chestQuality = PickupObject.ItemQuality.D;
    public CachedChestData(string data) { Deserialize(data); }
    public void SpawnChest()
    {
        RewardManager rewards = GameManager.Instance.RewardManager;
        Chest prefab = m_synergy ? rewards.Synergy_Chest : chestQuality == PickupObject.ItemQuality.S ? rewards.S_Chest
            : chestQuality == PickupObject.ItemQuality.A ? rewards.A_Chest : chestQuality == PickupObject.ItemQuality.B ? rewards.B_Chest
            : chestQuality == PickupObject.ItemQuality.C ? rewards.C_Chest : rewards.D_Chest;
        Chest chest = Chest.Spawn(prefab, IntVector2.One);
        chest.IsLocked = m_isLocked;
        chest.IsGlitched = m_glitch;
        chest.IsRainbowChest = m_rainbow;
    }
}
public partial class ChestTeleporterItem : PlayerItem
{
    private List<CachedChestData> m_chestos = new List<CachedChestData>();
    private bool m_isSpawning;
    public bool failPlacement;
    public List<CachedChestData> Cached { get { return m_chestos; } }
    public bool IsSpawning { get { return m_isSpawning; } }
    [MethodImpl(MethodImplOptions.NoInlining)] public void DoEffect(PlayerController player) { }
    private IEnumerator LaunchChestSpawns()
    {
        if (m_isSpawning) yield break;
        m_isSpawning = true;
        yield return null;
        if (!failPlacement)
        {
            foreach (CachedChestData cached in m_chestos) cached.SpawnChest();
            m_chestos.Clear();
        }
        m_isSpawning = false;
    }
}
public static partial class LootEngine
{
    public static bool ThrowOnInstantiate;
    public static readonly List<PickupObject> spawned = new List<PickupObject>();
    public static int fallback, notes, poofs;
    [MethodImpl(MethodImplOptions.NoInlining)] private static DebrisObject SpawnInternal(GameObject item, Vector3 position,
        Vector2 direction, float force, bool invalid, bool poof, bool disablePostprocessing, bool disableHeightBoost)
    {
        PickupObject pickup = item.GetComponent<PickupObject>(); spawned.Add(pickup);
        Gun gun = pickup as Gun;
        if (gun != null) return gun.DropGun(force);
        DebrisObject debris = item.GetOrAddComponent<DebrisObject>(); debris.Trigger(Vector3.zero, 0.5f); return debris;
    }
    public static void PostprocessGunSpawn(Gun gun) { spawned.Add(gun); }
    public static void PostprocessItemSpawn(DebrisObject debris) { }
    public static DebrisObject DropItemWithoutInstantiating(GameObject item, Vector2 position, Vector2 direction, float force)
    {
        DebrisObject debris = item.GetOrAddComponent<DebrisObject>(); debris.Trigger(Vector3.zero, 0.5f); return debris;
    }
    public static void SpawnBowlerNote(object prefab, Vector2 position, RoomHandler room, bool poof) { notes++; }
    public static void DoDefaultItemPoof(Vector2 position) { poofs++; }
}
namespace EtgMultiplayer
{
    public static class WireProtocol { public const int MaxInnerPayload = 1164; }
    public struct PeerHandle { public int value; public bool IsValid { get { return value != 0; } } }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecovery { }
        private bool localGunSoulWaiting;
        private const byte BigShotgunEnvironmentKind = 18;
        private void CompleteBigShotgun(uint request, byte outcome)
        { throw new NotSupportedException("Big Shotgun is outside the personal reward fixture."); }
        private void CompleteGunSoulWorldRecovery()
        {
            if (localGunSoulWaiting) throw new NotSupportedException("Gun Soul is outside the personal reward fixture.");
        }
        private void InstallNpcWinchesterChestRecoveryHooks(Harmony harmony) { }
        private sealed class NpcWinchesterChestItem { public PickupObject pickup; }
        private sealed class NpcWinchesterChest
        { public readonly List<NpcWinchesterChestItem> ground = new List<NpcWinchesterChestItem>(); }
        private sealed class NpcWinchesterGame { public NpcWinchesterChest rewardChest; }
        private readonly List<NpcWinchesterGame> npcWinchesterGames = new List<NpcWinchesterGame>();
        private static void TrackNpcWinchesterChest(Chest chest, Chest prefab, RoomHandler room) { }
        private static void TrackNpcWinchesterChestLoot(Chest chest, int count, List<DebrisObject> spawned) { }
        private static void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("Gun Soul is outside the personal reward fixture.");
        }
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, IsClient, spawningSharedPickup, droppingGunSoulIntoPile, hosting;
        public bool localDowned, localCloneWaiting, settlementPending, settlementFinalized, ClientRecoveryBlocked, CheckpointLocalBlocked;
        public bool applyingPickupGrant, pendingStartSeen, replayingEnvironment, coopChestMode, replayingCoopChestBreak;
        public float followLoadTimer = -1;
        public object clientLoadingFloor;
        public uint sessionEpoch = 1;
        public int myFloor = 1, hostFloorCounter = 1, nextDropId = 1;
        public byte mySlot = 1;
        public Guid participantId = Guid.NewGuid();
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid();
        private bool applyingPickupState, applyingRecovery;
        private bool clientRecoveryRequired, clientHostResumeRequired, hostContinuationPending;
        private const int EnvironmentPacketSize = 40, PendingEnvironmentSendsCapacity = 256,
            PendingHostRequestCapacity = 96, PendingHostRequestPerConnection = 32;
        private const byte MsgEnvironmentState = 0x7D, EnvironmentDamaged = 4, ProtocolRevision = 255,
            EnvironmentAckApplied = 1, EnvironmentAckTerminal = 2, EnvironmentAckUnknown = 3, EnvironmentAckBusy = 4;
        private const uint Magic = 0x4D475445;
        private const float EnvironmentRequestTotalTimeout = 5f, EnvironmentRequestRetryInterval = 0.35f;
        private const int EnvironmentRequestWait = 0, EnvironmentRequestResend = 1, EnvironmentRequestExpire = 2;
        private long environmentRequestAcks, environmentRequestUnknown, environmentRequestRetries, environmentRequestExpired;
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
        private PeerHandle manualPeer;
        private bool TransportReady = true, HasManualPeer = true;
        private uint environmentRequestCounter;
        private int pendingHostEnvironmentCount;
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        public readonly List<byte[]> variantPackets = new List<byte[]>();
        public readonly List<byte> variantAnswers = new List<byte>();
        public readonly List<Guid> rewardOwners = new List<Guid>();
        private class Peer
        {
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public Guid participantId;
            public PeerHandle handle = new PeerHandle { value = 1 };
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private class PendingEnvironmentRequest
        {
            public NpcPersonalVariant personalVariant;
            public byte[] packet;
            public int slot, floor;
            public uint txn, epoch, connectionGeneration;
            public float receivedAt;
            public PeerHandle source;
        }
        private class HostEnvironmentQueue { public readonly Queue<PendingEnvironmentRequest> requests = new Queue<PendingEnvironmentRequest>(); }
        private readonly HostEnvironmentQueue variantQueue = new HostEnvironmentQueue();
        private readonly Peer variantPeer = new Peer();
        private HostEnvironmentQueue HostEnvironmentQueueFor(Peer connection) { return variantQueue; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            SendWorldPacket(packet, manualPeer); requests++;
            RegisterEnvironmentRequest(packet, id, txn, Time.unscaledTime);
        }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { variantPackets.Add(packet); }
        private void TickEnvironmentSends(byte onlyKind = 0) { }
        private void ProfileRetry() { }
        private void EnvironmentLogThrottled(string category, string message) { }
        private void SendEnvironmentAck(PeerHandle peer, byte status, uint txn, int source, float applied) { variantAnswers.Add(status); }
        public void ReceiveVariant(byte[] packet, Guid owner)
        {
            if (!ValidNpcPersonalVariantPacket(packet)) return;
            variantPeer.participantId = owner;
            HandleNpcPersonalVariantRequest(packet, variantPeer);
        }
        public void ApplyVariantQueue()
        {
            while (variantQueue.requests.Count > 0)
            {
                PendingEnvironmentRequest pending = variantQueue.requests.Dequeue();
                pendingHostEnvironmentCount--; variantPeer.environmentInFlight--;
                byte answer = pending.floor == hostFloorCounter && pending.epoch == sessionEpoch
                    ? ApplyNpcPersonalVariant(pending.personalVariant, variantPeer.participantId) : EnvironmentAckUnknown;
                variantPeer.environmentLedger.Update(pending.txn, answer);
                SendEnvironmentAck(variantPeer.handle, answer, pending.txn, pending.personalVariant.source, 0f);
            }
        }
        public void AcknowledgeVariant(byte[] packet, byte outcome)
        {
            byte[] reply = new byte[EnvironmentPacketSize];
            reply[6] = outcome; reply[7] = ProtocolRevision;
            BitConverter.GetBytes(BitConverter.ToUInt32(packet, 12)).CopyTo(reply, 8);
            HandleEnvironmentAck(reply);
        }
        public void AdvanceVariantRequests(float now) { Time.unscaledTime = now; TickEnvironmentRequests(); }
        public int PendingVariants { get { return pendingEnvironmentRequests.Count; } }
        public void SetVariantQueueFull(bool full) { pendingHostEnvironmentCount = full ? PendingHostRequestCapacity : 0; }
        public void EvictVariantTransactions()
        {
            for (uint request = 2; request < 100; request++) variantPeer.environmentLedger.Admit(request, EnvironmentAckApplied);
        }
        private bool fixtureHostCompletionReady;
        private uint nextHitSequence, localRescueSequence, nextPlayerShotId, nextPlayerMeshId;
        private uint clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch;
        private float localGhostSpeed, localRecoveryStart, vitalsSendTimer;
        private Vector2 localDownAnchor;
        private PlayerController coopProtectedPlayer, recoveryProtectedPlayer;
        private int coopProtectedPlayerId;
        private bool coopSavedPreventDamage, coopSavedCollisions;
        private Color coopSavedColor;
        private byte localLifePhase;
        private const byte LifeReasonFloorLoad = 1, LifePhaseAlive = 1, LifePhaseRecovering = 2;
        private object clientHostCheckpoint, pendingClientJournal, clientRecoveryHandshake;
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private readonly Dictionary<PlayerController, object> clientJournalRestores = new Dictionary<PlayerController, object>();
        private readonly Dictionary<PlayerController, ClientRecoveryCompletion> clientRecoveryCompletions = new Dictionary<PlayerController, ClientRecoveryCompletion>();
        private class PlayerVitals
        {
            public uint sequence;
            public byte flags;
            public float health, maximum, armor, damageTaken, armorLost;
            public int deaths;
        }
        private class CoopLife { public Vector2 anchor; public float ghostSpeed; public byte phase, reason; }
        private class ClientRecoveryHandshake { public bool hostResume; }
        private class ClientRecoveryCompletion
        {
            public PlayerController player;
            public uint nextHit, nextRescue, nextShot, nextMesh;
            public int nextDrop, playerId;
            public PlayerVitals after = new PlayerVitals();
            public CoopLife lifeBefore = new CoopLife();
            public ClientRecoveryHandshake handshake = new ClientRecoveryHandshake();
            public bool nextDowned, nextCoopDamage, nextCoopCollisions, restoredAlive, debug, godMode, completed;
            public Color nextCoopColor;
            public float completedAt;
            public object journalReceipt;
        }
        private PlayerVitals localVitals = new PlayerVitals();
        private float groundLootSweepTimer;
        private long groundLootSweeps, groundLootSweepAdopted, groundLootSweepErrors, metaCoinsAdopted;
        private static long groundLootTracePickups;
        private static long groundLootTraceLines;
        public static string groundLootTracePath;
        private readonly Dictionary<int, int> coinIdByObject = new Dictionary<int, int>();
        public static readonly List<string> sweepTrace = new List<string>();
        private static readonly FieldInfo RecoverySelectedItem = null;
        private readonly List<PlayerController> recoveryInventoryQuarantine = new List<PlayerController>();
        public int shared, destroyed, requests, publications, coins, coinEntryErrors;
        public int droppedPersonalCaches;
        public long localDropsObserved, localDropLogCount, localDropsGrounded, dropRejectedByGateTotal, dropGateLogCount;
        private static readonly FieldInfo PassivePickedThisRun = AccessTools.Field(typeof(PassiveItem), "m_pickedUpThisRun");
        private static readonly FieldInfo ActivePickedThisRun = AccessTools.Field(typeof(PlayerItem), "m_pickedUpThisRun");
        private static readonly FieldInfo NativeCoopChestMode = AccessTools.Field(typeof(Chest), "m_IsCoopMode");
        private static readonly FieldInfo NpcGiverPicked = AccessTools.Field(typeof(Fixture), "checks");
        private static readonly FieldInfo NpcGiverRoom = NpcGiverPicked;
        private static FieldInfo chestCarryChestosField, chestCarryIsSpawningField;
        private static bool chestCarryAuthorityEnabled = true;
        private const float ChestCarryReannounceDelay = 0.1f, ChestCarryFloorPlanDelay = 0.1f;
        private float chestCarryReannounceAt, chestCarryPlanAt;
        private int chestCarryFloor;
        private bool chestCarryReannouncePending;
        private class PendingChestCarry { public int sourceId; public bool sourceAccepted; }
        private readonly Dictionary<uint, PendingChestCarry> pendingChestCarries = new Dictionary<uint, PendingChestCarry>();
        private readonly List<CachedChestData> chestCarryScratch = new List<CachedChestData>();
        private readonly HashSet<CachedChestData> fixtureHostCarryRegistrations = new HashSet<CachedChestData>();
        private readonly HashSet<CachedChestData> fixtureClientCarryAnnouncements = new HashSet<CachedChestData>();
        private const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3, EnvironmentChest = 5,
            EnvironmentTableSpawn = 6, EnvironmentOpened = 2, EnvironmentBroken = 3, EnvironmentAlive = 1, MsgPickupDrop = 0x50;
        private class LocalDrop { public PickupObject pickup; public DebrisObject debris; public uint epoch; public int floor; }
        private class PendingDrop { public PickupState state; public LocalDrop escrow; public byte[] packet; }
        private class NetPickup
        {
            public RainbowLootGroup rainbowGroup;
            public Guid owner; public PickupState state; public bool claimed, pendingClaim;
            public int netId, pickupObjectId, groundObjectId;
            public PickupObject pickup;
            public DebrisObject debris;
            public Vector2 position;
        }
        private class EnvironmentState
        {
            public int id; public byte kind; public Vector2 position; public uint revision;
            public bool chestRevival, coopChest, truthChest, destroyed; public float hitPoints;
        }
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private int nextPickupNetId = 1;
        private sealed class RainbowLootGroup { }
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        public int Pending { get { return pendingLocalDrops.Count + pendingDrops.Count; } }
        public void Install(Harmony harmony)
        {
            InstallNpcInteractionHooks(harmony);
            foreach (Type type in new Type[] { typeof(Gun), typeof(PassiveItem), typeof(PlayerItem), typeof(PickupObject), typeof(BulletThatCanKillThePast), typeof(ChestTeleporterItem) })
                harmony.Patch(AccessTools.Method(type, "Pickup"), prefix: new HarmonyMethod(GetType(), "EquipmentPickupPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Gun), "DropGun"), postfix: new HarmonyMethod(GetType(), "GunDroppedPostfix"));
            foreach (string method in new string[] { "DropActiveItem", "DropPassiveItem" })
                harmony.Patch(AccessTools.Method(typeof(PlayerController), method), postfix: new HarmonyMethod(GetType(), "EquipmentDroppedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "Open"), prefix: new HarmonyMethod(GetType(), "ChestOpenPrefix"),
                postfix: new HarmonyMethod(GetType(), "ChestOpenPostfix"), transpiler: new HarmonyMethod(GetType(), "CoopChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(MajorBreakable), "Break"), prefix: new HarmonyMethod(GetType(), "MajorBreakPrefix"),
                postfix: new HarmonyMethod(GetType(), "MajorBreakPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MajorBreakable), "ApplyDamage"), prefix: new HarmonyMethod(GetType(), "MajorDamagePrefix"),
                postfix: new HarmonyMethod(GetType(), "MajorDamagePostfix"));
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "SpawnItem"), postfix: new HarmonyMethod(GetType(), "WorldLootSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "HandleRainbowRunLootProcessing"), prefix: new HarmonyMethod(GetType(), "RainbowLootProcessingPrefix"));
            InstallChestCarryHooks(harmony);
        }
        public static bool NpcInteractionPrefix() { return true; }
        public static bool NpcEquipmentGiverPrefix() { return true; }
        public static bool NpcOldManCoopPrefix() { return true; }
        public static int EnvironmentProbe(Component component) { return EnvironmentId(EnvironmentChest, component); }
        public void Scan(PickupObject pickup)
        {
            if (IsClient) ObserveLocalDrop(pickup, pickup.GetComponent<DebrisObject>());
            else { groundLootSweepTimer = 0f; TickGroundLootSweep(); }
        }
        private void BackfillPersonalLootForLateJoins() { }
        private bool ContainsAnnouncedCoin(int instance) { return false; }
        private void ObserveWorldCoin(CurrencyPickup coin) { coins++; coinIdByObject[coin.GetInstanceID()] = 1; }
        private static void SweepTrace(string value)
        {
            if (groundLootTraceLines >= 600) return;
            groundLootTraceLines++;
            sweepTrace.Add(value);
        }
        private static byte[] EncodePickupState(PickupState state) { return new byte[0]; }
        private static void ReconstructMergedVolley(Gun gun, PickupState state) { }
        private static void RequireRecovery(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        private static void ValidateRecoveryInventory(RecoveryInventory inventory) { }
        private static void AlignSharedPickup(NetPickup pickup) { }
        public PickupObject GroundCopy(PickupObject source, Guid owner)
        {
            return CreateOwnedSharedPickup(10 + netPickupsById.Count, CapturePickupState(source), Vector2.zero, owner).pickup;
        }
        public void Recover(PickupObject saved, PlayerController player)
        {
            if (IsClient) clientRecoveryRequired = true;
            else hostContinuationPending = true;
            RecoveryInventory inventory = new RecoveryInventory();
            inventory.character = (byte)player.characterIdentity;
            inventory.actives.Add(new RecoveryEquipment { state = CapturePickupState(saved) });
            ApplyRecoveryInventory(player, inventory);
        }
        private static void RequireClientRecoveryCompletion(ClientRecoveryCompletion completion)
        {
            RequireRecovery(completion.player == GameManager.Instance.PrimaryPlayer, "fixture completion owner changed");
        }
        private void ClearClientInventoryPreparation() { }
        [MethodImpl(MethodImplOptions.NoInlining)] private void TickHostContinuation()
        {
            if (fixtureHostCompletionReady) hostContinuationPending = false;
        }
        public void CompleteRecovery(bool ready)
        {
            if (IsClient)
            {
                if (ready) PublishClientRecoveryCompletion(new ClientRecoveryCompletion {
                    player = GameManager.Instance.PrimaryPlayer, nextDrop = nextDropId });
            }
            else
            {
                fixtureHostCompletionReady = ready;
                TickHostContinuation();
            }
        }
        public int CapturedFlags(PickupObject pickup) { return CapturePickupState(pickup).flags; }
        public void ApplyGrantedPickup(PickupObject pickup, PlayerController player)
        {
            applyingPickupGrant = true;
            try { pickup.Pickup(player); }
            finally { applyingPickupGrant = false; }
        }
        private void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled) { }
        private void TraceNpcRewardOrigin(PickupObject pickup, string stage, DebrisObject debris) { }
        private void FlushNpcRewardReceipt(PickupObject pickup) { }
        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state) { return false; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool boss)
        {
            shared++;
            if (pickup != null) netPickupsByObject[pickup.GetInstanceID()] = new NetPickup { pickup = pickup };
        }
        private void PublishPickupDefinition(NetPickup entry)
        {
            shared++;
            rewardOwners.Add(entry.owner);
            droppedPersonalCaches += entry.state.extra.OfType<string>()
                .Count(value => value.EndsWith("|npc-personal", StringComparison.Ordinal));
        }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { destroyed++; UnityEngine.Object.Destroy(pickup.gameObject); }
        private byte[] BuildPickupMessage(byte kind, int id, PickupState state, Vector3 position, Guid owner, int slot) { return new byte[32]; }
        private byte[] WrapRunPacket(byte[] packet) { return packet; }
        private void DetachPickupInteraction(PickupObject pickup) { }
        private void SendPendingDrop(PendingDrop drop)
        {
            requests++;
            droppedPersonalCaches += drop.state.extra.OfType<string>()
                .Count(value => value.EndsWith("|npc-personal", StringComparison.Ordinal));
        }
        private void LogBoth(string text) { }
        private void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted) { }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool admitted) { return admitted; }
        private void ResetCoinPickupLatch(CurrencyPickup coin) { }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { }
        private bool CanCollectWorldConsumable(PickupObject pickup, PlayerController player) { return true; }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player) { return true; }
        private void CommitHostPickup(NetPickup pickup, int slot) { }
        private void SendPickupClaim(NetPickup pickup) { requests++; }
        private static int KickableEnvironmentId(Component component) { return 0; }
        private static int TableId(FlippableCover cover) { return 1; }
        private int FrozenEnvironmentIdOf(byte kind, Component component) { return 0; }
        private static int ComputeEnvironmentId(byte kind, Component component) { return component.GetInstanceID(); }
        private bool IsChestCarrySourceTerminal(int id) { return false; }
        private bool LocalHasDoubleTeleporters(PlayerController player) { return false; }
        private bool HasLiveCarry(CachedChestData data) { return fixtureClientCarryAnnouncements.Contains(data); }
        private void AnnounceChestCarry(ChestTeleporterItem item, List<CachedChestData> cached, bool doubleTeleporters, Chest source = null)
        {
            foreach (CachedChestData chest in cached) fixtureClientCarryAnnouncements.Add(chest);
            requests += cached.Count;
        }
        private void RegisterHostLocalCarry(ChestTeleporterItem item, List<CachedChestData> cached, bool doubleTeleporters, Chest source = null)
        {
            foreach (CachedChestData chest in cached)
                if (fixtureHostCarryRegistrations.Add(chest)) shared++;
        }
        private static void RetireChestCarrySource(Chest source, ChestTeleporterItem item)
        {
            source.GetAbsoluteParentRoom().DeregisterInteractable(source);
            UnityEngine.Object.Destroy(source.gameObject);
        }
        private bool EnvironmentSceneReady() { return true; }
        private void UpdateCoopChestMode() { }
        private void SendEnvironmentRequest(Component component, byte kind, float damage) { requests++; }
        private void SendEnvironmentRequest(Component component, byte kind, float damage, Vector2 direction, bool first, bool second, bool third) { requests++; }
        private void PublishEnvironmentState(EnvironmentState state, byte status) { publications++; }
        private bool IsLoadingLevelForCoins() { return false; }
        public void ObserveCurrencyNow(PickupObject pickup) { coins++; }
        private IEnumerator RegisterRainbowLoot(Chest chest, List<DebrisObject> items) { shared++; yield break; }
        public static GameManager.GameType CoopChestInitializationGameType(GameManager game) { return GameManager.GameType.COOP_2_PLAYER; }
        public static int CoopChestLivingPlayers(GameManager game) { return 1; }
        public static PlayerController CoopChestGlitchPartner(GameManager game, PlayerController player) { return player; }
        public static bool CoopChestGlitchGhost(PlayerController player) { return false; }
    }
}
public static partial class Fixture
{
    public static int checks, failures, errors, revivals, rainbowNative, coopVisuals, fuseChecks;
    public static int deserializations;
    public static int actorsSpawned, clientActors, floorLoads, fades, mimicBreaths;
    public static Action<PlayerController> onRecalculate;
    public static readonly Dictionary<IEnumerator, MonoBehaviour> coroutines = new Dictionary<IEnumerator, MonoBehaviour>();
    private static void Check(bool condition, string name)
    {
        checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static void Drain()
    {
        for (int round = 0; round < 8 && coroutines.Count > 0; round++)
            foreach (IEnumerator routine in coroutines.Keys.ToArray())
                if (coroutines.ContainsKey(routine) && !routine.MoveNext()) coroutines.Remove(routine);
    }
    private static T Item<T>(int id) where T : PickupObject, new()
    {
        T item = new GameObject { name = typeof(T).Name }.AddComponent<T>();
        item.gameObject.AddComponent<Renderer>();
        item.PickupObjectId = id; PickupObjectDatabase.items[id] = item; return item;
    }
    private static EtgMultiplayer.EtgMultiplayerPlugin Reset(bool client)
    {
        coroutines.Clear(); spawnedObjects.Clear(); LootEngine.spawned.Clear(); LootEngine.ThrowOnInstantiate = false;
        EtgMultiplayer.EtgMultiplayerPlugin.sweepTrace.Clear();
        typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("groundLootTraceLines",
            BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0L);
        EtgMultiplayer.EtgMultiplayerPlugin.groundLootTracePath = "memory-trace";
        GameStatsManager.Instance.IsRainbowRun = false; revivals = rainbowNative = LootEngine.fallback = LootEngine.notes = 0;
        Shader.mapActive = 0;
        Chest.m_IsCoopMode = false; coopVisuals = fuseChecks = 0;
        Chest.last = null;
        StaticReferenceManager.AllChests.Clear();
        actorsSpawned = clientActors = floorLoads = fades = mimicBreaths = 0;
        Time.unscaledTime = 0f;
        GameManager.Instance = new GameManager();
        deserializations = 0; onRecalculate = null;
        GameManager.Instance.PrimaryPlayer = new GameObject().AddComponent<PlayerController>();
        Chest prefab = new GameObject { name = "service_chest" }.AddComponent<Chest>();
        prefab.lootTable.CompletesSynergy = true;
        prefab.gameObject.AddComponent<MajorBreakable>();
        GameManager.Instance.RewardManager.Synergy_Chest = prefab;
        RewardManager rewards = GameManager.Instance.RewardManager;
        rewards.S_Chest = new GameObject { name = "black" }.AddComponent<Chest>();
        rewards.A_Chest = new GameObject { name = "red" }.AddComponent<Chest>();
        rewards.B_Chest = new GameObject { name = "green" }.AddComponent<Chest>();
        rewards.C_Chest = new GameObject { name = "blue" }.AddComponent<Chest>();
        rewards.D_Chest = new GameObject { name = "brown" }.AddComponent<Chest>();
        foreach (Chest chest in new[] { rewards.S_Chest, rewards.A_Chest, rewards.B_Chest, rewards.C_Chest, rewards.D_Chest })
        {
            chest.MimicGuid = "abfb454340294a0992f4173d6e5898a8";
            chest.gameObject.AddComponent<MajorBreakable>();
        }
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin { IsClient = client };
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
        return plugin;
    }
    private static List<PickupObject> Inventory(PlayerController player)
    {
        return player.inventory.AllGuns.Cast<PickupObject>().Concat(player.passiveItems).Concat(player.activeItems).ToList();
    }
    private static GameObject Talker(string name)
    {
        GameObject talker = new GameObject { name = name };
        talker.AddComponent<TalkDoerLite>().TalkingPlayer = GameManager.Instance.PrimaryPlayer; return talker;
    }
    private static Chest Synergy(int id)
    {
        SynergraceGiveSelectedPickup action = new SynergraceGiveSelectedPickup { Owner = Talker("NPC_Synergrace"),
            selection = new SynergraceTestCompletionPossible { SelectedPickupGameObject = PickupObjectDatabase.GetById(id).gameObject } };
        action.OnEnter();
        Check(action.finished && action.selection.SelectedPickupGameObject == null, "native Synergrace Finish and selection consumed");
        Check(GameManager.Instance.PrimaryPlayer.purchases == 1, "native purchase callback preserved");
        return Chest.last;
    }
    private static void Services(bool client)
    {
        foreach (int id in new int[] { 100, 101, 102 })
        foreach (bool broken in new bool[] { false, true })
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
            Chest.m_IsCoopMode = true;
            Chest chest = Synergy(id);
            Check(chest.spawnEnvironmentId == 0, "source exists before chest HandleSpawnBehavior " + id);
            Check(!chest.IsLocked && chest.forceContentIds.SequenceEqual(new int[] { id }), "native selected reward retained");
            chest.contents = new List<PickupObject> { PickupObjectDatabase.GetById(id) };
            plugin.coopChestMode = true;
            if (broken) chest.majorBreakable.ApplyDamage(12, Vector2.zero, false, false, false);
            else chest.Open(GameManager.Instance.PrimaryPlayer);
            Drain();
            chest.RoomEntered(GameManager.Instance.PrimaryPlayer);
            Check(coopVisuals == 0 && fuseChecks == 1, "personal spawn and room entry keep native non-revival behavior");
            Check(broken ? chest.majorBreakable.IsDestroyed : chest.IsOpen, "personal chest native open/break on both roles");
            Check(revivals == 0 && plugin.requests == 0 && plugin.publications == 0, "personal chest has no team revival/environment route");
            PickupObject pickup = id == 100 ? LootEngine.spawned.LastOrDefault() : FindFixturePickup(chest);
            Check(pickup != null, "delayed service reward exists " + id);
            if (pickup == null) continue;
            plugin.Scan(pickup);
            Check(client || EtgMultiplayer.EtgMultiplayerPlugin.sweepTrace.Any(value => value.Contains("pickup id=" + id + " ")
                && value.Contains("verdict=npc-personal")), "host ground sweep identifies personal source " + id);
            Check(!pickup.gameObject.destroyed && plugin.Pending == 0 && plugin.shared == 0, "service reward survives ground scan " + id);
            PlayerController stranger = new GameObject().AddComponent<PlayerController>();
            pickup.Pickup(stranger);
            Check(Inventory(stranger).Count == 0, "only service recipient can acquire");
            plugin.localDowned = true; pickup.Pickup(GameManager.Instance.PrimaryPlayer);
            Check(Inventory(GameManager.Instance.PrimaryPlayer).Count == 0, "downed admission retained");
            plugin.localDowned = false; pickup.Pickup(GameManager.Instance.PrimaryPlayer);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            PickupObject acquired = Inventory(player).SingleOrDefault(value => value.PickupObjectId == id);
            Check(acquired != null, "recipient native acquisition " + id);
            if (acquired == null) continue;
            Gun gun = acquired as Gun;
            if (gun != null)
            {
                Check(!ReferenceEquals(gun, pickup) && pickup.gameObject.destroyed && gun.HasBeenPickedUp
                    && !gun.HasEverBeenAcquiredByPlayer, "native gun inventory clone resets transient acquisition flag");
                Check(gun.gameObject.GetComponents<Component>().Count(value => value.GetType().Name == "NpcPersonalRewardSource") == 1,
                    "gun inventory clone retains its source component while acquisition retires its effect");
                Check((plugin.CapturedFlags(gun) & 1) != 0, "captured gun retains durable pickup flag");
                player.inventory.RemoveGunFromInventory(gun);
                gun.DropGun(0);
            }
            else if (acquired is PlayerItem)
            {
                DebrisObject dropped = player.DropActiveItem((PlayerItem)acquired);
                Check(dropped != null && !ReferenceEquals(dropped.GetComponent<PlayerItem>(), acquired)
                    && acquired.gameObject.destroyed, "native active drop clones before observation");
                Check(dropped != null && (plugin.CapturedFlags(dropped.GetComponent<PlayerItem>()) & 1) != 0,
                    "native active Drop restores acquired state on its new ground clone");
            }
            else player.DropPassiveItem((PassiveItem)acquired);
            Check(client ? plugin.requests == 1 : plugin.shared == 1, "acquired service reward reenters sharing " + id);
        }
    }
    private static PickupObject FindFixturePickup(Chest chest)
    {
        return spawnedObjects.Select(value => value.GetComponent<PickupObject>())
            .LastOrDefault(value => value != null && value.PickupObjectId == chest.contents[0].PickupObjectId);
    }
    public static readonly List<GameObject> spawnedObjects = new List<GameObject>();
    private static void OtherSources(bool client)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
        ArtfulDodgerRoomController dodger = new ArtfulDodgerRoomController { gamePlayingPlayer = GameManager.Instance.PrimaryPlayer,
            prefab = GameManager.Instance.RewardManager.Synergy_Chest };
        IEnumerator reward = dodger.HandleReward(); reward.MoveNext();
        Check(reward.MoveNext() == false && Chest.last.spawnEnvironmentId == 0, "Dodger source applied after yield");
        Chest.last.contents = new List<PickupObject> { PickupObjectDatabase.GetById(100) };
        Chest.last.Open(GameManager.Instance.PrimaryPlayer); Drain();
        Check(LootEngine.spawned.Count == 1 && !LootEngine.spawned[0].gameObject.destroyed, "Dodger gun survives synchronous DropGun observer");
        foreach (string owner in new string[] { "NPC_Blacksmith", "NPC_Blacksmith(Clone)", "NPC_Other" })
        {
            plugin = Reset(client);
            SpawnPickup action = new SpawnPickup { Owner = Talker(owner), mode = SpawnPickup.Mode.SpecifyPickup,
                pickupId = new FsmInt { Value = 303 }, spawnLocation = SpawnPickup.SpawnLocation.OffsetFromTalkDoer };
            action.OnEnter(); PickupObject pickup = LootEngine.spawned.Last(); plugin.Scan(pickup);
            bool personal = owner != "NPC_Other";
            Check(personal ? plugin.shared == 0 && !pickup.gameObject.destroyed : client ? plugin.destroyed == 1 : plugin.shared == 1,
                "303 classification follows named source " + owner);
            if (personal)
            {
                pickup.Pickup(new GameObject().AddComponent<PlayerController>());
                Check(!GameManager.Instance.PrimaryPlayer.PastAccessible && Shader.mapActive == 0,
                    "foreign 303 pickup cannot run native subclass effects");
                pickup.Pickup(GameManager.Instance.PrimaryPlayer);
                Check(Inventory(GameManager.Instance.PrimaryPlayer).Contains(pickup)
                    && GameManager.Instance.PrimaryPlayer.PastAccessible && Shader.mapActive == 1,
                    "Blacksmith 303 native subclass effects and acquisition without reroll");
            }
        }
        plugin = Reset(client);
        Chest ordinary = Chest.Spawn(GameManager.Instance.RewardManager.Synergy_Chest, IntVector2.One);
        ordinary.contents = new List<PickupObject> { PickupObjectDatabase.GetById(100) };
        ordinary.Open(GameManager.Instance.PrimaryPlayer); Drain();
        Check(client ? !ordinary.IsOpen && plugin.requests == 1 : ordinary.IsOpen && plugin.publications == 1 && plugin.shared == 1,
            "ordinary/shrine-style chest remains on environment and world loot route");
        plugin = Reset(client); GameManager.Instance.RewardManager.Synergy_Chest = null;
        Synergy(101);
        Check(Inventory(GameManager.Instance.PrimaryPlayer).Count == 1,
            "Synergrace failed Chest.Spawn keeps TryGivePrefab fallback");
        plugin = Reset(client);
        LootEngine.ThrowOnInstantiate = true;
        try { Synergy(100); } catch (InvalidOperationException) { }
        LootEngine.ThrowOnInstantiate = false;
        PickupObject unrelated = LootEngine.SpawnItem(PickupObjectDatabase.GetById(100).gameObject, Vector3.zero, Vector2.zero, 0).GetComponent<PickupObject>();
        Check(client ? unrelated.gameObject.destroyed : plugin.shared == 1, "spawn scope unwinds after exception; other NPC/world rewards unchanged");
        plugin = Reset(client);
        Chest coinChest = Synergy(103); coinChest.Open(GameManager.Instance.PrimaryPlayer); Drain();
        PickupObject coin = FindFixturePickup(coinChest);
        Check(coin != null && EtgMultiplayer.EtgMultiplayerPlugin.EnvironmentProbe(coin) != 0, "native currency is not marked personal equipment");
        LootEngine.SpawnItem(PickupObjectDatabase.GetById(103).gameObject, Vector3.zero, Vector2.zero, 0);
        Check(plugin.coins == 1, "native SpawnItem currency observation preserved");
        plugin = Reset(client);
        Chest rainbow = Synergy(100); rainbow.IsRainbowChest = true; GameStatsManager.Instance.IsRainbowRun = true;
        rainbow.Open(GameManager.Instance.PrimaryPlayer); Drain();
        Check(rainbowNative == 1 && plugin.shared == 0, "personal rainbow keeps native choice processing");
        plugin = Reset(client); plugin.sessionStarted = false;
        Chest offline = Synergy(100);
        Check(offline.spawnEnvironmentId != 0, "offline service does not get multiplayer marker");
    }
    private static void NativeEdges(string path)
    {
        using (Mono.Cecil.AssemblyDefinition assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
        {
            Func<string, Mono.Cecil.TypeDefinition> type = name => assembly.MainModule.Types.Single(value => value.FullName == name);
            Func<Mono.Cecil.MethodDefinition, string, string, bool> calls = (method, owner, name) => method.HasBody &&
                method.Body.Instructions.Any(instruction => { Mono.Cecil.MethodReference target = instruction.Operand as Mono.Cecil.MethodReference;
                    return target != null && target.DeclaringType.FullName == owner && target.Name == name; });
            Func<Mono.Cecil.TypeDefinition, string, Mono.Cecil.MethodDefinition> methodNamed = (owner, name) => owner.Methods.Single(method => method.Name == name);
            Mono.Cecil.TypeDefinition chest = type("Chest");
            Check(calls(methodNamed(type("HutongGames.PlayMaker.Actions.SynergraceGiveSelectedPickup"), "OnEnter"), "Chest", "Spawn"), "IL Synergrace Chest.Spawn");
            Check(calls(methodNamed(type("HutongGames.PlayMaker.Actions.SynergraceGiveSelectedPickup"), "OnEnter"), "LootEngine", "TryGivePrefabToPlayer"), "IL Synergrace fallback");
            Check(calls(methodNamed(type("HutongGames.PlayMaker.Actions.SpawnPickup"), "OnEnter"), "LootEngine", "SpawnItem"), "IL SpawnPickup world branch");
            Mono.Cecil.TypeDefinition dodger = type("ArtfulDodgerRoomController").NestedTypes.Single(value => value.Name.StartsWith("<HandleReward>"));
            Check(calls(methodNamed(dodger, "MoveNext"), "Chest", "Spawn"), "IL Dodger iterator spawn");
            Check(dodger.Fields.Count(field => field.FieldType.FullName == "ArtfulDodgerRoomController") == 1, "IL Dodger iterator owner");
            Check(calls(methodNamed(chest, "Open"), "Chest", "PresentItem"), "IL Open deferred presentation");
            Check(calls(methodNamed(chest, "OnBroken"), "Chest", "PresentItem"), "IL Break deferred presentation");
            Mono.Cecil.TypeDefinition presentation = chest.NestedTypes.Single(value => value.Name.StartsWith("<PresentItem>"));
            Check(calls(methodNamed(presentation, "MoveNext"), "Chest", "SpewContentsOntoGround"), "IL presentation to SpewContentsOntoGround");
            Check(calls(methodNamed(chest, "SpewContentsOntoGround"), "LootEngine", "SpewLoot"), "IL chest native loot list");
            Mono.Cecil.MethodDefinition listSpew = type("LootEngine").Methods.Single(value => value.Name == "SpewLoot" && value.Parameters[0].ParameterType.FullName.StartsWith("System.Collections.Generic.List"));
            Check(calls(listSpew, "Gun", "DropGun"), "IL gun observation inside SpewLoot");
            Check(calls(methodNamed(type("LootEngine"), "SpawnItem"), "LootEngine", "SpawnInternal"), "IL SpawnItem clone-to-internal edge");
            Check(calls(methodNamed(type("CachedChestData"), "SpawnChest"), "Chest", "Spawn"), "IL cached source materializes through Chest.Spawn");
            Check(calls(methodNamed(type("Gun"), "Pickup"), "GunInventory", "AddGunToInventory")
                && calls(methodNamed(type("GunInventory"), "AddGunToInventory"), "GunInventory", "CreateGunForAdd"),
                "IL gun native pickup reaches inventory cloning");
            Check(type("Gun").Fields.Single(field => field.Name == "HasEverBeenAcquiredByPlayer").IsNotSerialized
                && !type("Gun").Fields.Single(field => field.Name == "HasBeenPickedUp").IsNotSerialized,
                "IL gun acquisition flags have distinct serialization lifetimes");
            Mono.Cecil.TypeDefinition active = type("PlayerItem");
            Check(calls(methodNamed(active, "Drop"), "LootEngine", "SpawnItem")
                && calls(methodNamed(active, "Drop"), "PlayerItem", "CopyStateFrom"), "IL active drop clones then copies state");
            Mono.Cecil.FieldDefinition cargo = type("ChestTeleporterItem").Fields.Single(field => field.Name == "m_chestos");
            Check(cargo.IsPrivate && !cargo.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "SerializeField")
                && !type("ChestTeleporterItem").Methods.Any(method => method.Name == "CopyStateFrom"),
                "IL teleporter cargo is not Unity-cloned and has no native copy override");
            Check(calls(methodNamed(type("PlayerController"), "DropActiveItem"), "PlayerItem", "Drop"),
                "IL active drop observes the returned carrier after native Drop");
            Check(calls(methodNamed(type("HutongGames.PlayMaker.Actions.SpawnPickup"), "OnEnter"), "LootEngine", "TryGivePrefabToPlayer")
                && calls(methodNamed(type("LootEngine"), "TryGivePrefabToPlayer"), "LootEngine", "SpewLoot"),
                "IL named FSM GiveToPlayer reaches native full inventory debris");
            Mono.Cecil.MethodDefinition singleSpew = type("LootEngine").Methods.Single(value => value.Name == "SpewLoot"
                && value.Parameters[0].ParameterType.FullName == "UnityEngine.GameObject");
            Check(calls(singleSpew, "UnityEngine.Object", "Instantiate") && calls(singleSpew, "Gun", "DropGun"),
                "IL single SpewLoot clone precedes synchronous gun observation");
            Check(calls(methodNamed(chest, "OnDamaged"), "Chest", "DoMimicTransformation")
                && calls(methodNamed(chest, "DoMimicTransformation"), "AIActor", "Spawn"),
                "IL native damage and transformation reach authoritative AI spawn hook");
            Mono.Cecil.MethodDefinition pinata = methodNamed(type("AIActor"), "HandleLootPinata");
            int safeSpawns = 0;
            bool safeItem = false;
            foreach (Mono.Cecil.Cil.Instruction instruction in pinata.Body.Instructions)
            {
                Mono.Cecil.FieldReference field = instruction.Operand as Mono.Cecil.FieldReference;
                if (field != null && field.Name == "AdditionalSafeItemDrops") safeItem = true;
                Mono.Cecil.MethodReference called = instruction.Operand as Mono.Cecil.MethodReference;
                if (safeItem && called != null && called.DeclaringType.FullName == "LootEngine" && called.Name == "SpawnItem")
                {
                    safeSpawns++; safeItem = false;
                }
            }
            Check(safeSpawns == 2, "IL AI native safe reward loop has both hooked SpawnItem branches");
            Check(calls(methodNamed(chest, "Open"), "GameManager", "set_InjectedFlowPath")
                && calls(methodNamed(chest, "Open"), "GameManager", "DelayedLoadNextLevel"),
                "IL glitch Open sets injection and schedules native next level");
            Mono.Cecil.TypeDefinition delay = type("GameManager").NestedTypes.Single(value => value.Name.StartsWith("<DelayedLoadNextLevel_CR>"));
            Mono.Cecil.TypeDefinition load = type("GameManager").NestedTypes.Single(value => value.Name.StartsWith("<LoadNextLevelAsync_CR>"));
            Check(calls(methodNamed(delay, "MoveNext"), "GameManager", "LoadNextLevel"),
                "IL delayed route reaches hooked native LoadNextLevel");
            Check(calls(methodNamed(load, "MoveNext"), "Dungeonator.LoopDungeonGenerator", "AssignFlow")
                && calls(methodNamed(load, "MoveNext"), "Dungeonator.LoopDungeonGenerator", "GenerateDungeonLayoutDeferred"),
                "IL native async load applies injection before layout hook");
        }
    }
    private static ChestTeleporterItem HeldCarrier(PlayerController player)
    {
        ChestTeleporterItem item = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(573).gameObject)
            .GetComponent<ChestTeleporterItem>();
        item.ForceAsExtant = true;
        item.Pickup(player);
        return item;
    }
    private static ChestTeleporterItem PersonalCarrier(PlayerController player)
    {
        Chest source = Synergy(100);
        player.CurrentRoom = source.GetAbsoluteParentRoom(); player.CurrentRoom.nearest = source;
        ChestTeleporterItem item = HeldCarrier(player);
        item.DoEffect(player);
        Drain();
        return item;
    }
    private static int SpawnedChests()
    {
        return spawnedObjects.Count(value => !value.destroyed && value.GetComponent<Chest>() != null);
    }
    private static void Carry(bool client)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
        Chest source = Synergy(100);
        Check(coroutines.Count(entry => ReferenceEquals(entry.Value, source)) == 1,
            "source chest owns its pending spawn animation independently of carrier");
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.CurrentRoom = source.GetAbsoluteParentRoom(); player.CurrentRoom.nearest = source;
        ChestTeleporterItem item = HeldCarrier(player);
        item.DoEffect(player);
        Check(source.gameObject.destroyed && item.Cached.Count == 1, "personal teleporter captures and retires its own source");
        Check(!coroutines.Values.Contains(source) && !coroutines.Values.Contains(item) && !item.IsSpawning,
            "retired source cancels its animation without starting carrier placement");
        Check(plugin.shared == 0 && plugin.requests == 0 && plugin.publications == 0, "personal capture emits no shared carry/environment request");
        if (item.Cached.Count != 1) return;
        string encoded = item.Cached[0].Serialize();
        Check(encoded.EndsWith("|npc-personal", StringComparison.Ordinal), "personal source follows existing serialized item state");
        CachedChestData ordinary = new CachedChestData("D|False|False|False|False");
        item.Cached.Add(ordinary);
        item.failPlacement = true;
        player.OnNewFloorLoaded(player);
        Check(item.IsSpawning && coroutines.Count(entry => ReferenceEquals(entry.Value, item)) == 1,
            "first floor callback sets native spawning flag before StartCoroutine returns");
        Check(item.Cached.Count == 2, "yielded native carry keeps pending objects available to serialization");
        player.OnNewFloorLoaded(player);
        Check(item.IsSpawning && coroutines.Count(entry => ReferenceEquals(entry.Value, item)) == 1,
            "repeated floor callback shares native spawning flag");
        Drain();
        Check(!item.IsSpawning && !coroutines.Values.Contains(item),
            "completed native placement clears spawning flag and carrier routine");
        Check(item.Cached.Count == 2 && item.Cached.Contains(ordinary),
            "failed personal native placement preserves retry and ordinary cache");
        Check(client ? plugin.shared == 0 : plugin.shared == 1, "ordinary cache remains on preexisting host channel");
        item.failPlacement = false; player.OnNewFloorLoaded(player); Drain();
        Check(item.Cached.Count == 1 && ReferenceEquals(item.Cached[0], ordinary), "successful personal carry removes only its cache");
        Check(Chest.last.spawnEnvironmentId == 0, "personal source reaches chest before carried spawn hooks");
        Chest.last.contents = new List<PickupObject> { PickupObjectDatabase.GetById(100) };
        Chest.last.Open(player); Drain();
        Check(!LootEngine.spawned.Last().gameObject.destroyed, "carried personal chest still yields claimable reward");
        plugin = Reset(client);
        ChestTeleporterItem restored = HeldCarrier(GameManager.Instance.PrimaryPlayer);
        restored.MidGameDeserialize(new List<object> { 1, encoded }); Drain();
        Check(restored.Cached.Count == 1 && SpawnedChests() == 0 && coroutines.Count == 0,
            "even held carrier deserialization only restores data");
        Chest normal = Chest.Spawn(GameManager.Instance.RewardManager.Synergy_Chest, IntVector2.One);
        player = GameManager.Instance.PrimaryPlayer; player.CurrentRoom = normal.GetAbsoluteParentRoom(); player.CurrentRoom.nearest = normal;
        restored.DoEffect(player);
        Check(client ? plugin.requests == 1 : plugin.shared == 1, "ordinary source capture still reaches original carry channel");
    }
    private static void CarryRecovery(bool client)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
        ChestTeleporterItem saved = PersonalCarrier(GameManager.Instance.PrimaryPlayer);
        plugin = Reset(client);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int prematureRoutines = 0;
        onRecalculate = owner => { prematureRoutines += coroutines.Count; };
        plugin.Recover(saved, player);
        onRecalculate = null;
        ChestTeleporterItem restored = player.activeItems.OfType<ChestTeleporterItem>().Single();
        Check(deserializations == 2, "recovery executes creation deserialize and mounted second deserialize");
        Check(prematureRoutines == 0 && SpawnedChests() == 0 && coroutines.Count == 0,
            "inventory preparation alone starts no personal routine");
        player.OnNewFloorLoaded(player);
        plugin.CompleteRecovery(false);
        Drain();
        Check(SpawnedChests() == 0 && restored.Cached.Count == 1 && coroutines.Count == 0,
            "pre-load floor callback and incomplete recovery retain personal cargo");
        plugin.CompleteRecovery(true);
        Check(restored.LastOwner == player && restored.Cached.Count == 1 && coroutines.Count == 1,
            "published local recovery completion starts one held personal routine");
        Drain();
        Check(restored.Cached.Count == 0 && SpawnedChests() == 1 && Chest.last.spawnEnvironmentId == 0,
            "two-stage recovery produces exactly one personal chest");
        Check(plugin.requests == 0 && plugin.shared == 0 && plugin.publications == 0,
            "personal recovery uses no shared carry or environment channel");
        plugin = Reset(client);
        onRecalculate = owner => { throw new InvalidOperationException("fixture inventory finalization failed"); };
        try { plugin.Recover(saved, GameManager.Instance.PrimaryPlayer); }
        catch (InvalidOperationException) { }
        onRecalculate = null;
        Drain();
        Check(SpawnedChests() == 0 && coroutines.Count == 0,
            "failed recovery finalization cannot publish personal cargo");
        plugin = Reset(client);
        player = new GameObject().AddComponent<PlayerController>();
        Check(player != GameManager.Instance.PrimaryPlayer, "remote recovery uses a distinct player");
        ChestTeleporterItem foreign = HeldCarrier(player);
        foreign.MidGameDeserialize(new List<object> { 1, saved.Cached[0].Serialize() });
        new MidGameSaveData().InitializePlayerData(player);
        Drain();
        Check(SpawnedChests() == 0 && foreign.Cached.Count == 1,
            "native recovery completion cannot spawn a remote player's cargo");
        plugin = Reset(client);
        player = GameManager.Instance.PrimaryPlayer;
        ChestTeleporterItem nativeRestored = HeldCarrier(player);
        nativeRestored.MidGameDeserialize(new List<object> { 1, saved.Cached[0].Serialize() });
        Check(coroutines.Count == 0, "native restore waits for completion callback");
        new MidGameSaveData().InitializePlayerData(player);
        Drain();
        Check(SpawnedChests() == 1 && nativeRestored.Cached.Count == 0,
            "native restore completion hook reaches held personal cargo");
    }
    private static void CarryDropAndGroundCopies(bool client)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        ChestTeleporterItem held = PersonalCarrier(player);
        ChestTeleporterItem rawClone = UnityEngine.Object.Instantiate(held.gameObject).GetComponent<ChestTeleporterItem>();
        Check(rawClone.Cached.Count == 0 && rawClone.LastOwner == null,
            "Unity-style clone excludes private cargo and transient LastOwner");
        DebrisObject debris = player.DropActiveItem(held);
        ChestTeleporterItem dropped = debris.GetComponent<ChestTeleporterItem>();
        Check(!ReferenceEquals(held, dropped) && held.gameObject.destroyed && dropped.LastOwner == null,
            "teleporter native Drop returns a distinct unowned ground carrier");
        bool cacheTransferred = dropped.Cached.Count == 1 && held.Cached.Count == 0;
        Check(cacheTransferred,
            "teleporter CopyStateFrom transfers personal cache before drop observation");
        if (!cacheTransferred) return;
        Check(client ? plugin.requests == 1 : plugin.shared == 1,
            "dropped carrier enters existing equipment sharing with its cache");
        Check(plugin.droppedPersonalCaches == 1 && deserializations == 0,
            "drop observer captures transferred cache once without MidGameDeserialize");
        Check(SpawnedChests() == 0 && coroutines.Count == 0,
            "dropping cached carrier never invokes spawn deserialization");
        plugin = Reset(client);
        player = GameManager.Instance.PrimaryPlayer;
        ChestTeleporterItem remote = (ChestTeleporterItem)plugin.GroundCopy(dropped, Guid.NewGuid());
        ChestTeleporterItem ground = (ChestTeleporterItem)plugin.GroundCopy(dropped, Guid.Empty);
        Drain();
        Check(deserializations == 2 && remote.Cached.Count == 1 && ground.Cached.Count == 1,
            "owned remote and public ground copies deserialize real captured cargo");
        Check(SpawnedChests() == 0 && coroutines.Count == 0 && plugin.requests == 0 && plugin.shared == 0,
            "ground and remote carrier deserialization is data-only");
        remote.Pickup(player);
        Check(player.activeItems.Count == 0, "remote-owned carrier cannot mount on local player");
        plugin.ApplyGrantedPickup(ground, player);
        Check(player.activeItems.Contains(ground) && ground.LastOwner == player && ground.Cached.Count == 1
            && SpawnedChests() == 0 && coroutines.Count == 0,
            "granted carrier mounts through native Pickup without spending cached boxes");
        player.OnNewFloorLoaded(player);
        Drain();
        Check(SpawnedChests() == 1 && ground.Cached.Count == 0 && remote.Cached.Count == 1,
            "only local held cargo spawns on native floor callback");
        Chest.last.contents = new List<PickupObject> { PickupObjectDatabase.GetById(100) };
        Chest.last.Open(player); Drain();
        PickupObject reward = LootEngine.spawned.Last();
        reward.Pickup(player);
        Check(player.inventory.AllGuns.Count == 1 && player.inventory.AllGuns[0].HasBeenPickedUp,
            "transferred carrier reward reaches recipient native gun inventory clone");
        plugin = Reset(client);
        player = GameManager.Instance.PrimaryPlayer;
        held = PersonalCarrier(player);
        player.OnNewFloorLoaded(player);
        dropped = player.DropActiveItem(held).GetComponent<ChestTeleporterItem>();
        Drain();
        Check(SpawnedChests() == 0 && dropped.Cached.Count == 1 && held.Cached.Count == 0,
            "dropping while native replay waits transfers cargo without spawning from old carrier");
    }
    private static void OrdinaryCarryDeserialize(bool client)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
        ChestTeleporterItem ordinary = HeldCarrier(GameManager.Instance.PrimaryPlayer);
        ordinary.MidGameDeserialize(new List<object> { 1, "D|False|False|False|False" });
        Drain();
        Check(ordinary.Cached.Count == 1 && SpawnedChests() == 0,
            "ordinary cache does not use personal native placement");
        Check(client ? plugin.requests == 1 : plugin.shared == 1,
            "ordinary deserialize preserves preexisting shared carry registration");
    }
    private static void FullInventoryGifts(bool client)
    {
        foreach (bool doctor in new[] { true, false })
        foreach (bool full in new[] { false, true })
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (full) player.activeItems.Add(new GameObject().AddComponent<PlayerItem>());
            GameManager.Instance.RewardManager.daveReward = 558;
            SpawnPickup action = new SpawnPickup {
                Owner = Talker(doctor ? "NPC_Doctor_Greet" : "NPC_LostAdventurer"),
                Fsm = new Fsm { Name = "Dungeon FSM" }, State = new FsmState { Name = doctor ? "Empty Bottle" : "Gift" },
                mode = doctor ? SpawnPickup.Mode.SpecifyPickup : SpawnPickup.Mode.DaveStyleFloorReward,
                pickupId = new FsmInt { Value = doctor ? 558 : 15 }, spawnLocation = SpawnPickup.SpawnLocation.GiveToPlayer };
            action.OnEnter();
            Check(action.finished, "named gift retains native Finish");
            if (!full)
            {
                Check(player.activeItems.Count == 1 && player.activeItems[0].PickupObjectId == 558,
                    "named gift enters available active inventory");
                continue;
            }
            PickupObject debris = spawnedObjects.Select(value => value.GetComponent<PickupObject>())
                .Last(value => value != null && value.PickupObjectId == 558);
            plugin.Scan(debris);
            bool personalGift = !debris.gameObject.destroyed && plugin.shared == 0 && plugin.Pending == 0;
            Check(personalGift,
                "named full-inventory gift retains personal source");
            if (!personalGift) continue;
            PlayerController stranger = new GameObject().AddComponent<PlayerController>();
            debris.Pickup(stranger);
            Check(stranger.activeItems.Count == 0, "full-inventory gift rejects stranger");
            player.activeItems.Clear(); debris.Pickup(player);
            Check(player.activeItems.Contains((PlayerItem)debris), "full-inventory gift remains claimable by recipient");
            player.DropActiveItem((PlayerItem)debris);
            Check(client ? plugin.requests == 1 : plugin.shared == 1, "claimed gift can enter normal sharing");
        }
        EtgMultiplayer.EtgMultiplayerPlugin ordinaryPlugin = Reset(client);
        GameManager.Instance.PrimaryPlayer.activeItems.Add(new GameObject().AddComponent<PlayerItem>());
        SpawnPickup unrelated = new SpawnPickup { Owner = Talker("NPC_Other"),
            Fsm = new Fsm { Name = "Dungeon FSM" }, State = new FsmState { Name = "Empty Bottle" },
            pickupId = new FsmInt { Value = 558 }, spawnLocation = SpawnPickup.SpawnLocation.GiveToPlayer };
        unrelated.OnEnter();
        PickupObject ordinary = spawnedObjects.Select(value => value.GetComponent<PickupObject>()).Last(value => value != null);
        ordinaryPlugin.Scan(ordinary);
        Check(client ? ordinary.gameObject.destroyed : ordinaryPlugin.shared == 1, "558 outside named source keeps world route");
        foreach (bool matchingState in new[] { false, true })
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
            GameManager.Instance.PrimaryPlayer.activeItems.Add(new GameObject().AddComponent<PlayerItem>());
            SpawnPickup action = new SpawnPickup { Owner = Talker("NPC_Doctor_Greet"), pickupId = new FsmInt { Value = 558 },
                Fsm = new Fsm { Name = matchingState ? "Other FSM" : "Dungeon FSM" },
                State = new FsmState { Name = matchingState ? "Empty Bottle" : "Other State" } };
            action.OnEnter();
            PickupObject dropped = spawnedObjects.Select(value => value.GetComponent<PickupObject>())
                .Last(value => value != null && value.PickupObjectId == 558);
            plugin.Scan(dropped);
            Check(client ? dropped.gameObject.destroyed : plugin.shared == 1, "doctor gift identity includes FSM and state");
        }
        EtgMultiplayer.EtgMultiplayerPlugin lostPlugin = Reset(client);
        GameStatsManager.Instance.IsRainbowRun = true;
        SpawnPickup lost = new SpawnPickup { Owner = Talker("NPC_LostAdventurer"), mode = SpawnPickup.Mode.DaveStyleFloorReward,
            Fsm = new Fsm { Name = "Dungeon FSM" }, State = new FsmState { Name = "Gift" } };
        lost.OnEnter();
        Check(LootEngine.notes == 1 && Inventory(GameManager.Instance.PrimaryPlayer).Count == 0 && lostPlugin.shared == 0,
            "Lost Gift keeps native rainbow note branch");
    }
    private static void NamedDaveGifts(bool client, string npcName, string fsmName, string stateName)
    {
        foreach (string owner in new[] { npcName, npcName + "(Clone)" })
        foreach (bool full in new[] { false, true })
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
            PlayerController previousTalker = GameManager.Instance.PrimaryPlayer;
            SpawnPickup action = new SpawnPickup { Owner = Talker(owner),
                Fsm = new Fsm { Name = fsmName }, State = new FsmState { Name = stateName },
                mode = SpawnPickup.Mode.DaveStyleFloorReward, spawnLocation = SpawnPickup.SpawnLocation.GiveToPlayer };
            PlayerController player = new GameObject().AddComponent<PlayerController>();
            GameManager.Instance.PrimaryPlayer = player;
            action.Owner.GetComponent<TalkDoerLite>().TalkingPlayer = player;
            GameManager.Instance.RewardManager.daveReward = 108;
            PlayerItem held = null;
            if (full)
            {
                bool filled = LootEngine.TryGivePrefabToPlayer(PickupObjectDatabase.GetById(102).gameObject, player);
                Check(filled && player.activeItems.Count == player.maxActiveItemsHeld,
                    npcName + " recipient starts with a natively acquired full active slot");
                if (!filled || player.activeItems.Count != player.maxActiveItemsHeld) continue;
                held = player.activeItems[0];
            }
            action.OnEnter();
            Check(action.finished && previousTalker.activeItems.Count == 0,
                npcName + " native gift finishes without rewarding previous talker");
            if (!full)
            {
                Check(player.activeItems.Count == 1 && player.activeItems[0].PickupObjectId == 108
                    && player.activeItems[0].LastOwner == player && plugin.shared == 0 && plugin.requests == 0,
                    npcName + " available slot receives native gift for current talker");
                continue;
            }
            PlayerItem gift = spawnedObjects.Select(value => value.GetComponent<PlayerItem>())
                .LastOrDefault(value => value != null && value.PickupObjectId == 108);
            Check(gift != null && gift.GetComponent<DebrisObject>() != null
                && player.activeItems.Count == 1 && player.activeItems.Contains(held),
                npcName + " full active slot spews new reward and retains held item");
            if (gift == null || gift.GetComponent<DebrisObject>() == null) continue;
            EtgMultiplayer.NpcPersonalRewardSource source = gift.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>();
            Check(source != null && source.player == player && source.owner == Guid.Empty,
                npcName + " overflow source is current talker before scan");
            plugin.Scan(gift);
            bool survived = !gift.gameObject.destroyed && plugin.Pending == 0 && plugin.shared == 0;
            Check(survived, npcName + " full active gift survives personal ground routing");
            if (!client)
                Check(EtgMultiplayer.EtgMultiplayerPlugin.sweepTrace.Any(value => value.Contains("pickup id=108 ")
                    && value.Contains("verdict=npc-personal")), npcName + " host sweep excludes named gift");
            if (!survived) continue;
            gift.Pickup(previousTalker);
            Check(previousTalker.activeItems.Count == 0 && gift.LastOwner == null,
                npcName + " previous talker cannot claim current talker's gift");
            DebrisObject oldDrop = player.DropActiveItem(held);
            Check(oldDrop != null && player.activeItems.Count == 0,
                npcName + " recipient frees active slot through native Drop");
            if (oldDrop == null || player.activeItems.Count != 0) continue;
            gift.Pickup(player);
            bool acquired = player.activeItems.Contains(gift) && gift.LastOwner == player;
            Check(acquired, npcName + " current talker claims native overflow reward");
            if (!acquired) continue;
            int sharedBefore = plugin.shared, requestsBefore = plugin.requests;
            DebrisObject dropped = player.DropActiveItem(gift);
            PlayerItem droppedGift = dropped != null ? dropped.GetComponent<PlayerItem>() : null;
            Check(droppedGift != null && !ReferenceEquals(droppedGift, gift) && gift.gameObject.destroyed
                && player.activeItems.Count == 0,
                npcName + " claimed active Drop uses native clone and retires inventory object");
            if (droppedGift == null) continue;
            Check((plugin.CapturedFlags(droppedGift) & 1) != 0,
                npcName + " dropped clone retains native acquired flag");
            Check(client ? plugin.requests == requestsBefore + 1 : plugin.shared == sharedBefore + 1,
                npcName + " claimed reward reenters normal sharing");
        }
        foreach (string mismatch in new[] { "owner", "fsm", "state", "mode", "location", "talker" })
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(client);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (mismatch == "talker") player = new GameObject().AddComponent<PlayerController>();
            bool filled = LootEngine.TryGivePrefabToPlayer(PickupObjectDatabase.GetById(102).gameObject, player);
            Check(filled && player.activeItems.Count == player.maxActiveItemsHeld,
                npcName + " unmatched case starts at native active capacity " + mismatch);
            if (!filled || player.activeItems.Count != player.maxActiveItemsHeld) continue;
            GameManager.Instance.RewardManager.daveReward = 108;
            SpawnPickup action = new SpawnPickup {
                Owner = Talker(mismatch == "owner" ? npcName + "_Jailed" : npcName),
                Fsm = new Fsm { Name = mismatch == "fsm" ? "Foyer FSM" : fsmName },
                State = new FsmState { Name = mismatch == "state" ? "Reward" : stateName },
                mode = mismatch == "mode" ? SpawnPickup.Mode.SpecifyPickup : SpawnPickup.Mode.DaveStyleFloorReward,
                pickupId = new FsmInt { Value = 108 },
                spawnLocation = mismatch == "location" ? SpawnPickup.SpawnLocation.AtPlayer : SpawnPickup.SpawnLocation.GiveToPlayer };
            action.Owner.GetComponent<TalkDoerLite>().TalkingPlayer = player;
            action.OnEnter();
            PlayerItem gift = spawnedObjects.Select(value => value.GetComponent<PlayerItem>())
                .LastOrDefault(value => value != null && value.PickupObjectId == 108);
            Check(action.finished && gift != null, npcName + " unmatched source still executes native gift " + mismatch);
            if (gift == null) continue;
            Check(gift.GetComponent<EtgMultiplayer.NpcPersonalRewardSource>() == null,
                npcName + " identity boundary leaves same item unmarked " + mismatch);
            plugin.Scan(gift);
            Check(client ? gift.gameObject.destroyed : plugin.shared == 1,
                npcName + " unmatched source retains world routing " + mismatch);
        }
        EtgMultiplayer.EtgMultiplayerPlugin rainbowPlugin = Reset(client);
        PlayerController rainbowPlayer = GameManager.Instance.PrimaryPlayer;
        bool rainbowFilled = LootEngine.TryGivePrefabToPlayer(PickupObjectDatabase.GetById(102).gameObject, rainbowPlayer);
        Check(rainbowFilled && rainbowPlayer.activeItems.Count == rainbowPlayer.maxActiveItemsHeld,
            npcName + " Rainbow case starts at native active capacity");
        if (!rainbowFilled || rainbowPlayer.activeItems.Count != rainbowPlayer.maxActiveItemsHeld) return;
        GameManager.Instance.RewardManager.daveReward = 108;
        GameStatsManager.Instance.IsRainbowRun = true;
        SpawnPickup rainbow = new SpawnPickup { Owner = Talker(npcName),
            Fsm = new Fsm { Name = fsmName }, State = new FsmState { Name = stateName },
            mode = SpawnPickup.Mode.DaveStyleFloorReward, spawnLocation = SpawnPickup.SpawnLocation.GiveToPlayer };
        rainbow.OnEnter();
        Check(rainbow.finished && LootEngine.notes == 1 && rainbowPlayer.activeItems.Count == 1
            && rainbowPlayer.activeItems[0].PickupObjectId == 102
            && !spawnedObjects.Any(value => value.GetComponent<PlayerItem>() != null
                && value.GetComponent<PlayerItem>().PickupObjectId == 108)
            && rainbowPlugin.shared == 0 && rainbowPlugin.requests == 0,
            npcName + " Rainbow retains native note without overflow equipment");
    }
    private static Chest PersonalVariant(bool glitch)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
        Chest source = Synergy(100);
        source.name = GameManager.Instance.RewardManager.B_Chest.name + "(Clone)";
        source.MimicGuid = GameManager.Instance.RewardManager.B_Chest.MimicGuid;
        source.IsMimic = !glitch; source.IsGlitched = glitch;
        source.forceContentIds = new List<int> { 100, 102 };
        source.contents = new List<PickupObject> { PickupObjectDatabase.GetById(100), PickupObjectDatabase.GetById(102) };
        Drain();
        return source;
    }
    private static void Variants()
    {
        foreach (bool glitch in new[] { false, true })
        foreach (bool damage in new[] { false, true })
        {
            if (glitch && damage) continue;
            EtgMultiplayer.EtgMultiplayerPlugin client = Reset(true);
            Chest source = PersonalVariant(glitch);
            Chest.m_IsCoopMode = true;
            if (!glitch)
            {
                source.BreatheMimic();
                Check(mimicBreaths == 1, "personal mimic breathing ignores unrelated coop revival state");
            }
            if (damage) source.DamageMimic(); else source.Open(GameManager.Instance.PrimaryPlayer);
            Check(client.variantPackets.Count == 1 && clientActors == 0 && floorLoads == 0 && fades == 0,
                "personal variant delegates before client AI or floor side effects");
            Check(!source.gameObject.destroyed, "personal variant source survives until host application acknowledgement");
            source.Open(GameManager.Instance.PrimaryPlayer);
            Check(client.variantPackets.Count == 1, "personal source reentry retains the same request");
            byte[] packet = client.variantPackets.Single();
            PlayerController caller = GameManager.Instance.PrimaryPlayer;
            caller.CurrentRoom = source.GetAbsoluteParentRoom(); caller.CurrentRoom.nearest = source;
            ChestTeleporterItem pendingCarrier = HeldCarrier(caller);
            pendingCarrier.DoEffect(caller);
            Check(pendingCarrier.Cached.Count == 0, "pending variant cannot be duplicated into teleporter cargo");
            Guid owner = client.participantId;
            EtgMultiplayer.EtgMultiplayerPlugin host = Reset(false);
            if (glitch) host.localDowned = true;
            GameManager.Instance.Dungeon.data[new IntVector2(0, 0)].isOccupied = true;
            RoomHandler hostRoom = GameManager.Instance.Dungeon.data.Entrance;
            Chest unrelated = new GameObject().AddComponent<Chest>();
            hostRoom.interactables.Add(unrelated);
            byte[] malformed = (byte[])packet.Clone(); malformed[7] = 0;
            host.ReceiveVariant(malformed, owner);
            Check(host.variantAnswers.Count == 0, "packet boundary rejects invalid revision before parsing");
            host.SetVariantQueueFull(true); host.ReceiveVariant(packet, owner);
            Check(host.variantAnswers.Last() == 4, "full host queue replies Busy without admission");
            host.SetVariantQueueFull(false);
            host.ReceiveVariant(packet, owner); host.ReceiveVariant(packet, owner);
            Check(host.variantAnswers.Last() == 4, "queued duplicate receives Busy before native execution");
            host.ApplyVariantQueue(); host.ReceiveVariant(packet, owner);
            Check(host.variantAnswers.Last() == 1, "applied duplicate receives existing answer");
            Check(GameManager.Instance.Dungeon.data[new IntVector2(0, 0)].isOccupied
                && hostRoom.interactables.SetEquals(new[] { unrelated }) && StaticReferenceManager.AllChests.Count == 0,
                "host native source retires without changing unrelated occupancy or interaction registration");
            if (glitch)
            {
                Check(floorLoads == 1 && GameManager.Instance.InjectedFlowPath == "Core Game Flows/Secret_DoubleBeholster_Flow",
                    "personal glitch host executes native route once");
                Console.WriteLine("BOUNDARY glitch: native Open executed; DelayedLoadNextLevel observed; floor descriptor/checkpoint/layout transport and Replay not executed");
            }
            else
            {
                Check(actorsSpawned == 1 && AIActor.last.AdditionalSafeItemDrops.Select(value => value.PickupObjectId)
                    .SequenceEqual(new[] { 100, 102 }), "personal mimic host receives exact native contents once");
                AIActor.last.HandleLootPinata(damage);
                bool personalDropsOwned = host.rewardOwners.Count == 2 && host.rewardOwners.All(value => value == owner);
                Check(personalDropsOwned,
                    "mimic native safe drops retain only original participant ownership");
                if (!personalDropsOwned) continue;
                Check(host.coins == 1, "mimic native currency remains on currency path");
                Check(host.publications == 0, "personal variant emits no generic chest environment event");
                PickupObject[] personalDrops = LootEngine.spawned.Where(pickup => pickup.PickupObjectId != 103).ToArray();
                foreach (PickupObject pickup in personalDrops)
                {
                    pickup.Pickup(GameManager.Instance.PrimaryPlayer);
                    Check(Inventory(GameManager.Instance.PrimaryPlayer).Count == 0, "host cannot claim remote mimic reward");
                }
                EtgMultiplayer.EtgMultiplayerPlugin recipient = new EtgMultiplayer.EtgMultiplayerPlugin { IsClient = true, participantId = owner };
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = recipient;
                foreach (PickupObject pickup in personalDrops)
                {
                    PickupObject replica = recipient.GroundCopy(pickup, owner);
                    int claims = recipient.requests;
                    replica.Pickup(GameManager.Instance.PrimaryPlayer);
                    Check(recipient.requests == claims + 1 && Inventory(GameManager.Instance.PrimaryPlayer).Count == 0,
                        "mimic recipient requests existing owner pickup grant");
                    recipient.ApplyGrantedPickup(replica, GameManager.Instance.PrimaryPlayer);
                    PickupObject acquired = Inventory(GameManager.Instance.PrimaryPlayer).Single(value => value.PickupObjectId == pickup.PickupObjectId);
                    Gun gun = acquired as Gun;
                    if (gun != null)
                    {
                        Check(!ReferenceEquals(gun, replica) && gun.HasBeenPickedUp, "mimic granted gun uses native inventory clone");
                        GameManager.Instance.PrimaryPlayer.inventory.RemoveGunFromInventory(gun);
                        gun.DropGun();
                    }
                    else GameManager.Instance.PrimaryPlayer.DropActiveItem((PlayerItem)acquired);
                    Check(recipient.requests == claims + 2, "claimed mimic reward rejoins existing drop sharing");
                }
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = host;
            }
            host.EvictVariantTransactions(); host.ReceiveVariant(packet, owner); host.ApplyVariantQueue();
            Check(host.variantAnswers.Last() == 3 && (glitch ? floorLoads == 1 : actorsSpawned == 1),
                "evicted result remains Unknown without repeating native work");
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = client;
            StaticReferenceManager.AllChests.Add(source);
            GameManager.Instance.Dungeon.data[new IntVector2(0, 0)].isOccupied = true;
            client.AcknowledgeVariant(packet, 1);
            Check(source.gameObject.destroyed && !source.GetAbsoluteParentRoom().interactables.Contains(source)
                && !GameManager.Instance.Dungeon.data[new IntVector2(0, 0)].isOccupied,
                "host application acknowledgement retires exact personal source");
        }
        EtgMultiplayer.EtgMultiplayerPlugin local = Reset(false);
        Chest hostChest = PersonalVariant(false);
        hostChest.Open(GameManager.Instance.PrimaryPlayer);
        AIActor.last.HandleLootPinata(false);
        Check(local.rewardOwners.Count == 2 && local.rewardOwners.All(value => value == local.participantId),
            "host-local mimic carries personal source through native transformation");
        local = Reset(false); hostChest = PersonalVariant(false);
        hostChest.Open(GameManager.Instance.PrimaryPlayer);
        GameStatsManager.Instance.IsRainbowRun = true;
        AIActor.last.HandleLootPinata(false);
        Check(local.rewardOwners.Count == 0 && LootEngine.notes == 1, "mimic rainbow native note still replaces safe rewards");
        EtgMultiplayer.EtgMultiplayerPlugin retry = Reset(true);
        Chest rejected = PersonalVariant(true);
        rejected.Open(GameManager.Instance.PrimaryPlayer);
        retry.AcknowledgeVariant(retry.variantPackets.Single(), 3);
        Check(!rejected.gameObject.destroyed && rejected.m_temporarilyUnopenable && retry.PendingVariants == 0,
            "Unknown preserves unconfirmed source without assuming no native execution");
        rejected.Open(GameManager.Instance.PrimaryPlayer);
        Check(retry.variantPackets.Count == 1, "Unknown cannot create a replacement transaction");
        retry = Reset(true); rejected = PersonalVariant(false);
        rejected.Open(GameManager.Instance.PrimaryPlayer);
        byte[] initial = retry.variantPackets.Single();
        retry.AcknowledgeVariant(initial, 4);
        retry.AdvanceVariantRequests(0.4f);
        Check(retry.variantPackets.Count == 2 && retry.variantPackets.All(packet => BitConverter.ToUInt32(packet, 12)
            == BitConverter.ToUInt32(initial, 12)), "Busy retries the same transaction within ordinary deadline");
        retry.AdvanceVariantRequests(5.1f);
        rejected.Open(GameManager.Instance.PrimaryPlayer);
        Check(retry.PendingVariants == 0 && retry.variantPackets.Count == 2 && !rejected.gameObject.destroyed,
            "personal variant expires at ordinary five second deadline without reauthoring");
        EtgMultiplayer.EtgMultiplayerPlugin staleHost = Reset(false);
        staleHost.ReceiveVariant(initial, retry.participantId);
        staleHost.hostFloorCounter++;
        staleHost.ApplyVariantQueue();
        Check(staleHost.variantAnswers.Single() == 3 && actorsSpawned == 0 && floorLoads == 0,
            "request admitted before floor change cannot execute in new world");
        EtgMultiplayer.EtgMultiplayerPlugin ordinaryHost = Reset(false);
        Chest ordinaryMimic = Chest.Spawn(GameManager.Instance.RewardManager.B_Chest, IntVector2.One);
        ordinaryMimic.IsMimic = true;
        ordinaryMimic.contents.Add(PickupObjectDatabase.GetById(100));
        ordinaryMimic.Open(GameManager.Instance.PrimaryPlayer);
        AIActor.last.HandleLootPinata(false);
        Check(ordinaryHost.rewardOwners.Count == 0 && ordinaryHost.shared == 1,
            "ordinary mimic reward remains on existing world loot route");
        EtgMultiplayer.EtgMultiplayerPlugin ordinaryClient = Reset(true);
        Chest ordinaryGlitch = Chest.Spawn(GameManager.Instance.RewardManager.B_Chest, IntVector2.One);
        ordinaryGlitch.IsGlitched = true;
        ordinaryGlitch.Open(GameManager.Instance.PrimaryPlayer);
        Check(ordinaryClient.variantPackets.Count == 0 && floorLoads == 0,
            "ordinary client glitch retains existing route policy");
    }
    public static int Main(string[] args)
    {
        try
        {
            Item<Gun>(100); Item<PassiveItem>(101); Item<PlayerItem>(102); Item<CurrencyPickup>(103); Item<BulletThatCanKillThePast>(303); Item<ChestTeleporterItem>(573); Item<PlayerItem>(558);
            EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(false);
            plugin.Install(new Harmony("etgm.npc.personal.fixture"));
            string selectedCase = args.Length > 1 ? args[1] : "all";
            if (selectedCase == "manservantes")
            {
                Item<PlayerItem>(108);
                NamedDaveGifts(false, "NPC_Manservantes", "Dungeon FSM", "Gift and End");
                NamedDaveGifts(true, "NPC_Manservantes", "Dungeon FSM", "Gift and End");
            }
            else if (selectedCase == "manuel")
            {
                Item<PlayerItem>(108);
                NamedDaveGifts(false, "NPC_Monster_Manuel", "Tutorial Knight Intro FSM", "Set Mode");
                NamedDaveGifts(true, "NPC_Monster_Manuel", "Tutorial Knight Intro FSM", "Set Mode");
            }
#if NPC_RAT_FIXTURE
            else if (selectedCase == "rat")
            {
                RatRewards(args[0]);
            }
#endif
            else if (selectedCase == "all")
            {
                Services(false); Services(true); OtherSources(false); OtherSources(true); Carry(false); Carry(true);
                CarryRecovery(false); CarryRecovery(true); CarryDropAndGroundCopies(false); CarryDropAndGroundCopies(true);
                OrdinaryCarryDeserialize(false); OrdinaryCarryDeserialize(true);
                FullInventoryGifts(false); FullInventoryGifts(true); Variants();
                NativeEdges(args[0]);
            }
            else throw new ArgumentException("Unknown fixture case: " + selectedCase);
        }
        catch (Exception error) { errors++; Console.WriteLine("ERROR " + error); }
        Console.WriteLine("NPC-PERSONAL checks=" + checks + " failures=" + failures + " errors=" + errors);
        return failures == 0 && errors == 0 ? 0 : 1;
    }
}
