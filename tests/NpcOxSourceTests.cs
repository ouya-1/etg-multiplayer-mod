using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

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
        public string name = "fixture";
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second)
        {
            if (ReferenceEquals(first, null)) return ReferenceEquals(second, null) || second.destroyed;
            if (ReferenceEquals(second, null)) return first.destroyed;
            return ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static GameObject Instantiate(GameObject original) { return FixtureWorld.Clone(original); }
        public static Object Instantiate(Object original) { return Instantiate((GameObject)original); }
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        { GameObject created = Instantiate(original); created.transform.position = position; return created; }
        public static void Destroy(Object target, float delay = 0f)
        { if (target) FixtureWorld.Current.pending.Add(target); }
        public static T[] FindObjectsOfType<T>() where T : Object
        { return Resources.FindObjectsOfTypeAll<T>().Where(value => !(value is Component) || ((Component)(Object)value).gameObject.scene.IsValid()).ToArray(); }
        public static T FindObjectOfType<T>() where T : Object { return FindObjectsOfType<T>().FirstOrDefault(); }
    }
    public partial class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public SceneManagement.Scene scene = new SceneManagement.Scene { handle = 1 };
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && !destroyed; } }
        public GameObject(string objectName = "fixture")
        { name = objectName; transform = new Transform { gameObject = this }; FixtureWorld.Current.objects.Add(this); }
        public void SetActive(bool active) { activeSelf = active; }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; components.Add(component); return component; }
        public T GetComponent<T>() where T : class
        { return components.FirstOrDefault(component => component && component is T) as T; }
        public void SetLayerRecursively(int layer) { }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public void StartCoroutine(IEnumerator routine) { throw new NotSupportedException("Unity coroutine boundary"); }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position, localPosition;
        public Transform Find(string child) { return FixtureWorld.Current.armPoint; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 up { get { return new Vector2(0, 1); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized { get { float magnitude = (float)Math.Sqrt(sqrMagnitude); return magnitude == 0 ? zero : new Vector2(x / magnitude, y / magnitude); } }
        public Vector3 ToVector3ZUp(float depth = 0) { return new Vector3(x, y, depth); }
        public Vector3 ToVector3ZisY(float depth = 0) { return new Vector3(x, y, depth); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0, 1, 0); } }
        public Vector3 normalized { get { float magnitude = (float)Math.Sqrt(x * x + y * y + z * z); return magnitude == 0 ? zero : this * (1 / magnitude); } }
        public Vector2 XY() { return new Vector2(x, y); }
        public Vector3 WithZ(float depth) { return new Vector3(x, y, depth); }
        public IntVector2 IntXY(VectorConversions conversion = VectorConversions.Floor) { return XY().ToIntVector2(conversion); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.room; }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator *(Vector3 value, float factor) { return new Vector3(value.x * factor, value.y * factor, value.z * factor); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Quaternion
    {
        public static Quaternion identity;
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return identity; }
        public static Vector3 operator *(Quaternion rotation, Vector3 value) { return value; }
    }
    public struct Bounds { public Vector3 center; }
    public struct Color { public static Color black; }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static int Min(int first, int second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
    public static class Random
    {
        public static float value { get { return 0.5f; } }
        public static Vector2 insideUnitCircle { get { return Vector2.up; } }
        public static int Range(int minimum, int maximum) { return minimum; }
    }
    public class Material : Object { public int renderQueue; public object shader; }
    public class Renderer : Component { public bool enabled = true; public int sortingOrder; public Material material = new Material(); }
    public class MeshRenderer : Renderer { }
    public class MeshFilter : Component { public Mesh mesh; }
    public class Mesh { public Vector3[] vertices; public int[] triangles; public Vector2[] uv; }
    public class AnimationCurve { public float Evaluate(float value) { return value; } }
    public static class Time { public static float unscaledTime; }
    public static class LayerMask { public static int NameToLayer(string layer) { return 0; } }
    public static class Debug
    {
        public static void Log(object message) { Console.WriteLine("NATIVE " + message); }
        public static void LogError(object message) { Console.WriteLine("NATIVE_ERROR " + message); }
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        { return FixtureWorld.Current.objects.Where(root => root).SelectMany(root => root.components).Where(component => component && component is T).Cast<T>().ToArray(); }
    }
}

public sealed class FixtureWorld
{
    public static FixtureWorld Current;
    public readonly List<GameObject> objects = new List<GameObject>();
    public readonly List<UnityEngine.Object> pending = new List<UnityEngine.Object>();
    public readonly List<AIActor> enemies = new List<AIActor>();
    public readonly Dictionary<int, PickupObject> prefabs = new Dictionary<int, PickupObject>();
    public GameManager manager;
    public GameStatsManager stats;
    public Minimap minimap = new Minimap();
    public Transform armPoint;
    public int clones, encounters, notices, broadcasts;
    public FixtureWorld(int stage)
    {
        Current = this;
        manager = new GameManager(); stats = new GameStatsManager(); stats.CurrentRobotArmFloor = stage;
        Activate();
        manager.PrimaryPlayer = Player();
        stats.Session.SetStat(TrackedStats.TIMES_CLEARED_FORGE, 1);
        manager.Dungeon.tileIndices.tilesetId = stats.GetCurrentRobotArmTileset();
        prefabs.Add(415, Item<RobotArmItem>(415, 0));
        RobotArmBalloonsItem balloons = Item<RobotArmBalloonsItem>(416, 0);
        GameObject attachment = Visual("balloon"); attachment.scene = new UnityEngine.SceneManagement.Scene();
        balloons.BalloonAttachPrefab = attachment.AddComponent<BalloonAttachmentDoer>(); prefabs.Add(416, balloons);
        prefabs.Add(777, Item<PassiveItem>(777, 0));
        if (stage == 5)
        {
            BaseShopController shop = new GameObject("Blacksmith").AddComponent<BaseShopController>(); shop.name = "Blacksmith";
            armPoint = new GameObject("ArmPoint").transform; armPoint.position = new Vector3(40, 20, 0);
        }
    }
    public void Activate()
    { Current = this; GameManager.Instance = manager; GameStatsManager.Instance = stats; Minimap.Instance = minimap; }
    public static GameObject Visual(string name)
    { GameObject root = new GameObject(name); root.AddComponent<tk2dSprite>(); root.AddComponent<Renderer>(); return root; }
    public static T Item<T>(int identity, int scene) where T : PickupObject, new()
    {
        GameObject root = Visual("item-" + identity); root.scene = new UnityEngine.SceneManagement.Scene { handle = scene };
        root.AddComponent<SpeculativeRigidbody>(); T item = root.AddComponent<T>(); item.PickupObjectId = identity; return item;
    }
    public static PlayerController Player()
    {
        GameObject root = Visual("player"); root.AddComponent<SpeculativeRigidbody>();
        PlayerController player = root.AddComponent<PlayerController>(); player.GunPivot = new GameObject("pivot").transform;
        player.GunPivot.parent = player.transform; return player;
    }
    public AIActor Enemy(int identity, bool signature = true)
    {
        GameObject root = Visual("enemy"); root.AddComponent<SpeculativeRigidbody>(); AIActor actor = root.AddComponent<AIActor>();
        actor.networkId = identity; actor.IsSignatureEnemy = signature; actor.parentRoom = manager.Dungeon.data.room;
        actor.transform.position = new Vector3(identity + 20, identity + 30, 0); enemies.Add(actor); return actor;
    }
    public static GameObject Clone(GameObject original)
    {
        if (!original) throw new InvalidOperationException("Missing prefab");
        Current.clones++;
        PickupObject pickup = original.GetComponent<PickupObject>();
        if (pickup != null)
        {
            PickupObject copy;
            if (pickup is RobotArmItem) copy = Item<RobotArmItem>(pickup.PickupObjectId, 1);
            else if (pickup is RobotArmBalloonsItem)
            {
                RobotArmBalloonsItem balloons = Item<RobotArmBalloonsItem>(pickup.PickupObjectId, 1);
                balloons.BalloonAttachPrefab = ((RobotArmBalloonsItem)pickup).BalloonAttachPrefab; copy = balloons;
            }
            else copy = Item<PassiveItem>(pickup.PickupObjectId, 1);
            copy.RespawnsIfPitfall = pickup.RespawnsIfPitfall;
            copy.sprite.boundsCenter = pickup.sprite.boundsCenter;
            return copy.gameObject;
        }
        GameObject created = Visual(original.name);
        if (original.GetComponent<BalloonAttachmentDoer>() != null) created.AddComponent<BalloonAttachmentDoer>();
        if (original.GetComponent<SimpleAnimationCurveHolder>() != null) created.AddComponent<SimpleAnimationCurveHolder>();
        return created;
    }
    public void FlushDestroy()
    {
        while (pending.Count > 0)
        {
            UnityEngine.Object value = pending[0]; pending.RemoveAt(0);
            if (!value) continue;
            GameObject root = value as GameObject;
            if (root != null)
            {
                foreach (Component component in root.components.ToArray()) Retire(component);
                root.transform.parent = null; root.transform.destroyed = true; root.destroyed = true;
            }
            else Retire(value);
        }
    }
    private static void Retire(UnityEngine.Object value)
    {
        if (!value) return;
        MethodInfo method = value.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
        if (method != null) method.Invoke(value, null);
        value.destroyed = true;
    }
    public static int Ground(int identity)
    {
        return Resources.FindObjectsOfTypeAll<PickupObject>().Count(item => item.PickupObjectId == identity
            && item.gameObject.scene.IsValid() && item.GetComponent<DebrisObject>() != null && item.gameObject.activeSelf);
    }
    public static int Attachments(GameActor target)
    { return Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>().Count(attachment => attachment.AttachTarget == target); }
    public static void Invoke(object target, string method)
    { AccessTools.Method(target.GetType(), method).Invoke(target, null); }
}

public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public Vector2 ToCenterVector2() { return new Vector2(x + .5f, y + .5f); }
    public Vector3 ToVector3() { return new Vector3(x, y, 0); }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public static IntVector2 operator -(IntVector2 first, IntVector2 second) { return new IntVector2(first.x - second.x, first.y - second.y); }
    public static IntVector2 operator *(IntVector2 value, int factor) { return new IntVector2(value.x * factor, value.y * factor); }
}
public static class FixtureExtensions
{
    public static T GetOrAddComponent<T>(this GameObject root) where T : Component, new() { return root.GetComponent<T>() ?? root.AddComponent<T>(); }
}
public class PickupIdentifierAttribute : Attribute { }
public interface IPlayerInteractable { }
public class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public bool outlined, usesOverrideMaterial, IsPerpendicular;
    public float HeightOffGround;
    public object Collection;
    public int spriteId;
    public Vector3 boundsCenter = new Vector3(.25f, .1f, 0);
    public Vector2 WorldCenter { get { return transform.position; } }
    public Bounds GetBounds() { return new Bounds { center = boundsCenter }; }
    public void UpdateZDepth() { }
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor) { transform.position = position; }
}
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
    public bool CollideWithOthers = true;
    public Vector2 UnitCenter { get { return transform.position; } }
    public float UnitBottom { get { return transform.position.y - .5f; } }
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
    public bool PreventSaveSerialization, RespawnsIfPitfall;
    public virtual void Pickup(PlayerController player) { throw new NotSupportedException("Ordinary pickup boundary"); }
    public void HandleEncounterable(PlayerController player) { FixtureWorld.Current.encounters++; }
}
public class Gun : PickupObject
{
    public List<int> DuctTapeMergedGunIDs;
    public int CurrentAmmo, AdjustedMaxAmmo;
    public DebrisObject DropGun(float force) { throw new NotSupportedException("Gun spawn boundary"); }
}
public class PassiveItem : PickupObject { public static bool IsFlagSetAtAll(Type type) { return false; } }
public class PlayerItem : PickupObject { public bool ForceAsExtant; }
public class BankBagItem : PassiveItem { }
public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; public void ForceSetPickedUp() { } }
public class EncounterTrackable : MonoBehaviour { public void HandleEncounter() { } }
public class RewardPedestal : BraveBehaviour { }
public class GameActor : BraveBehaviour
{
    public HealthHaver healthHaver = new HealthHaver();
    public Vector2 CenterPosition { get { return transform.position; } }
}
public partial class AIActor : GameActor
{
    public int networkId;
    public bool IsNormalEnemy = true, IsSignatureEnemy, IsHarmlessEnemy, IsInReinforcementLayer, IsTransmogrified;
    public bool SpawnLootAtRewardChestPos, CanDropCurrency, HasDamagedPlayer, IsBlackPhantom, CanDropItems, CanDropDuplicateItems, IsMimicEnemy;
    public bool SetsFlagOnDeath, SetsCharacterSpecificFlagOnDeath;
    public GungeonFlags FlagToSetOnDeath;
    public CharacterSpecificGungeonFlags CharacterSpecificFlagToSetOnDeath;
    public float AdditionalSingleCoinDropChance, ChanceToDropCustomChest;
    public int AssignedCurrencyToDrop, CustomLootTableMinDrops, CustomLootTableMaxDrops;
    public GenericLootTable CustomChestTable, CustomLootTable;
    public RoomHandler parentRoom;
    public RoomHandler ParentRoom { get { return parentRoom; } }
    public readonly List<PickupObject> AdditionalSimpleItemDrops = new List<PickupObject>();
    public readonly List<PickupObject> AdditionalSafeItemDrops = new List<PickupObject>();
    private bool m_hasGivenRewards;
    public Action OnHandleRewards;
    public void FixtureRewards() { HandleRewards(); }
}
public partial class BalloonAttachmentDoer : MonoBehaviour { }
public partial class BasicInteractItemGiver : BraveBehaviour, IPlayerInteractable { }
public partial class GameStats
{
    private readonly Dictionary<TrackedStats, float> stats = new Dictionary<TrackedStats, float>();
}
public partial class GameStatsManager
{
    public static GameStatsManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public int CurrentRobotArmFloor;
    public bool IsRainbowRun;
    public readonly HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    public readonly Dictionary<PlayableCharacters, GameStats> m_characterStats = new Dictionary<PlayableCharacters, GameStats>();
    private GameStats m_sessionStats = new GameStats();
    private int m_numCharacters;
    public GameStats Session { get { return m_sessionStats; } }
    public FixtureHunt huntProgress = new FixtureHunt();
    public void SetFlag(GungeonFlags flag, bool value) { if (value) m_flags.Add(flag); else m_flags.Remove(flag); }
    public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags flag, bool value) { }
    public void RegisterStatChange(TrackedStats stat, float value) { Session.SetStat(stat, Session.GetStatValue(stat) + value); }
}
public class FixtureHunt { public void ProcessKill(AIActor actor) { } }
public static class GlobalItemIds { public const int RobotArm = 415, RobotBalloons = 416, UnfinishedGun = 251, FinishedGun = 602; }
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int identity)
    { PickupObject item; return FixtureWorld.Current.prefabs.TryGetValue(identity, out item) ? item : null; }
}
public static class StaticReferenceManager { public static List<AIActor> AllEnemies { get { return FixtureWorld.Current.enemies; } } }
public static partial class LootEngine
{
    private static void PostprocessGunSpawn(Gun gun) { throw new NotSupportedException("Gun postprocess boundary"); }
    private static void PostprocessItemSpawn(DebrisObject debris) { }
    public static void SpawnCurrency(Vector2 position, int amount, bool isMetaCurrency, Vector2 direction, float angle, float force, float height)
    { throw new NotSupportedException("Currency rewards disabled in fixture inputs"); }
    public static void SpewLoot(List<GameObject> items, Vector3 position) { throw new NotSupportedException("Custom loot boundary"); }
    public static void SpewLoot(GameObject item, Vector3 position) { throw new NotSupportedException("Inventory overflow boundary"); }
    public static void SpawnBowlerNote(GameObject prefab, Vector2 position, RoomHandler room, bool doPoof) { throw new NotSupportedException("Bowler boundary"); }
}
public static class SpawnManager
{
    public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation) { return UnityEngine.Object.Instantiate(prefab, position, rotation); }
}
public class EphemeralObject { public enum EphemeralPriority { Critical } }
public partial class DebrisObject : BraveBehaviour
{
    public bool isFalling, animatePitFall, shouldUseSRBMotion, canRotate;
    public float additionalHeightBoost, angularVelocity;
    public EphemeralObject.EphemeralPriority Priority;
    public Action<DebrisObject> OnGrounded, OnTouchedGround;
    private Renderer m_renderer;
    private Vector3 m_velocity;
    public bool IsPickupObject { get { return GetComponent<PickupObject>() != null; } }
    public class PitFallPoint { }
    public void Trigger(Vector3 velocity, float height) { m_velocity = velocity; }
    public void AssignFinalWorldDepth(float depth) { }
    public void FadeToOverrideColor(Color color, float duration, float fraction) { }
    private void StartAnimatedPitFall(PitFallPoint[] points, Vector3 velocity) { throw new NotSupportedException("Animated pit boundary"); }
    private IEnumerator HandleSplashDeath() { throw new NotSupportedException("Water pit boundary"); }
    public void FixturePit() { FallIntoPit(); }
}
public static class DepthLookupManager
{
    public enum GungeonSortingLayer { BACKGROUND }
    public static void AssignRendererToSortingLayer(Renderer renderer, GungeonSortingLayer layer) { }
}
public static class ShaderCache { public static object Acquire(string name) { return null; } }
public static class ResourceCache { public static GameObject Acquire(string name) { return (GameObject)BraveResources.Load(name); } }
public static class BraveResources
{
    public static UnityEngine.Object Load(string name, string extension = null)
    {
        if (extension == ".mat") return new Material();
        GameObject asset = FixtureWorld.Visual(name); asset.scene = new UnityEngine.SceneManagement.Scene();
        if (name.Contains("BalloonArmLift")) asset.AddComponent<SimpleAnimationCurveHolder>();
        return asset;
    }
}
public static class BraveUtility { public static Vector2 GetMajorAxis(Vector2 value) { return value; } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject owner) { } }
public class SimpleAnimationCurveHolder : MonoBehaviour { public AnimationCurve curve = new AnimationCurve(); }
namespace DaikonForge.Tween
{
    public class Tween<T> { public Func<float, float> Easing; public float Duration; public void Play() { } }
    public static class TweenExtensions { public static Tween<Vector3> TweenMoveTo(this Transform transform, Vector3 position) { return new Tween<Vector3>(); } }
}
public class Minimap
{
    public static Minimap Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public readonly HashSet<GameObject> icons = new HashSet<GameObject>();
    public GameObject RegisterRoomIcon(RoomHandler room, GameObject prefab) { GameObject icon = new GameObject(); icons.Add(icon); return icon; }
    public void DeregisterRoomIcon(RoomHandler room, GameObject icon) { icons.Remove(icon); UnityEngine.Object.Destroy(icon); }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public UINotificationController notificationController = new UINotificationController();
    public void UpdatePlayerConsumables(Consumables consumables) { }
}
public class UINotificationController
{
    public enum NotificationColor { GOLD }
    public void DoCustomNotification(string header, string body, object collection, int sprite, NotificationColor color) { FixtureWorld.Current.notices++; }
}
public static class StringTableManager { public static string GetString(string key) { return key; } }
public class BaseShopController : BraveBehaviour { public RoomHandler GetAbsoluteParentRoom() { return GameManager.Instance.Dungeon.data.room; } }
public static class DungeonPlaceableUtility
{
    public static GameObject InstantiateDungeonPlaceable(GameObject objectToInstantiate, RoomHandler targetRoom, IntVector2 location, bool deferConfiguration)
    {
        GameObject root = FixtureWorld.Visual("ArmPlaceable"); root.transform.position = location.ToVector3();
        BasicInteractItemGiver giver = root.AddComponent<BasicInteractItemGiver>(); giver.pickupIdToGive = 415;
        giver.destroyThisOnAcquisition = true; FixtureWorld.Invoke(giver, "Start"); return root;
    }
}
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, GUNGEON, MINEGEON, CATACOMBGEON, FORGEGEON, HELLGEON, RATGEON } }
public class TileIndices
{
    public GlobalDungeonData.ValidTilesets tilesetId;
    public bool PitAtPositionIsWater(Vector2 position) { return false; }
}
public class GenericLootTable { public GameObject SelectByWeight() { throw new NotSupportedException("Loot table disabled"); } }
public class FixtureWeight { public int SelectByWeight() { return 0; } }
public class GenericCurrencyDropSettings { public FixtureWeight blackPhantomCoinDropChances = new FixtureWeight(); }
public class SharedSettings
{
    public GenericCurrencyDropSettings currencyDropSettings = new GenericCurrencyDropSettings();
    public List<GameObject> GetCurrencyToDrop(int count) { throw new NotSupportedException("Currency disabled"); }
}
public class Chest : BraveBehaviour
{
    public static Chest Spawn(Chest prefab, IntVector2 position) { throw new NotSupportedException("Custom chest disabled"); }
    public void RegisterChestOnMinimap(RoomHandler room) { }
}
namespace Dungeonator
{
    public enum CellType { FLOOR, PIT }
    public enum CellTypes { FLOOR }
    public class CellData { public CellType type; }
    public class PrototypeData { public IntVector2 rewardChestSpawnPosition; }
    public class RoomArea { public IntVector2 basePosition; public Vector2 UnitBottomLeft; public PrototypeData runtimePrototypeData = new PrototypeData(); }
    public class RoomHandler
    {
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
        public readonly HashSet<IPlayerInteractable> interactables = new HashSet<IPlayerInteractable>();
        public RoomArea area = new RoomArea();
        public bool PlayerHasTakenDamageInThisRoom;
        public void RegisterInteractable(IPlayerInteractable item) { interactables.Add(item); }
        public void DeregisterInteractable(IPlayerInteractable item) { interactables.Remove(item); }
        public bool HasOtherBoss(AIActor actor) { return false; }
        public IntVector2? GetRandomAvailableCell(IntVector2 size, CellTypes cell) { return IntVector2.Zero; }
        public IntVector2 GetBestRewardLocation(IntVector2 size, Vector2 position) { return position.ToIntVector2(VectorConversions.Floor); }
        public IntVector2 GetCenteredVisibleClearSpot(int width, int height) { return new IntVector2(40, 20); }
        public IntVector2 GetCenteredVisibleClearSpot(int width, int height, out bool success, bool restrictive)
        { success = true; return GetCenteredVisibleClearSpot(width, height); }
        public List<T> GetComponentsAbsoluteInRoom<T>() { return new List<T>(); }
    }
    public partial class DungeonData
    {
        public readonly RoomHandler room = new RoomHandler();
        public RoomHandler Entrance { get { return room; } }
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return true; }
        public CellData this[int horizontal, int vertical] { get { return new CellData(); } }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return room; }
        public RoomHandler GetRoomFromPosition(IntVector2 position) { return room; }
    }
    public class Dungeon : Component
    {
        public DungeonData data = new DungeonData();
        public TileIndices tileIndices = new TileIndices();
        public SharedSettings sharedSettingsPrefab = new SharedSettings();
        public bool IsEndTimes;
    }
}
public class GameManager
{
    public enum LevelOverrideState { NONE, FOYER, END_TIMES, CHARACTER_PAST }
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsTurboMode;
    public const float PIT_DEPTH = -5;
    public bool InTutorial;
    public bool IsFoyer { get { return CurrentLevelOverrideState == LevelOverrideState.FOYER; } }
    public LevelOverrideState CurrentLevelOverrideState;
    public GameMode CurrentGameMode;
    public PlayerController PrimaryPlayer;
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public Dungeon Dungeon = new GameObject("dungeon").AddComponent<Dungeon>();
    public RewardManager RewardManager = new RewardManager();
    public static void BroadcastRoomFsmEvent(string name, RoomHandler room) { FixtureWorld.Current.broadcasts++; }
}
public class RewardManager { public RewardData CurrentRewardData = new RewardData(); public GameObject BowlerNoteMimic; }
public class RewardData { public int MinMetaCurrencyFromBoss, MaxMetaCurrencyFromBoss; }
public enum ChallengeModeType { None, ChallengeMegaMode }
public class ChallengeManager { public static bool CHALLENGE_MODE_ACTIVE; public static ChallengeManager Instance; public ChallengeModeType ChallengeMode; }
public class Bloodthirst : MonoBehaviour { }
public class HealthHaver : UnityEngine.Object
{
    public bool IsBoss, IsSubboss, IsDead;
    public bool IsAlive { get { return !IsDead; } }
    public float Armor;
    public float GetCurrentHealth() { return 3; }
    public float GetMaxHealth() { return 3; }
}
public class Consumables { public int KeyBullets, Currency; }
public class GunInventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public int maxGuns = 2;
    public void AddGunToInventory(Gun gun, bool makeActive) { throw new NotSupportedException("Gun grant boundary"); }
}
public class PlayerStats
{
    public enum StatType { Health, MoneyMultiplierFromEnemies }
    public void ToNextLevel() { }
    public float GetStatValue(StatType stat) { return 1; }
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
    public Consumables carriedConsumables = new Consumables();
    public PlayerStats stats = new PlayerStats();
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun, HasFiredNonStartingGun, IsTemporaryEeveeForUnlock, IsDarkSoulsHollow, IsGhost;
    public int MasteryTokensCollectedThisRun, Blanks, DeathsThisRun, maxActiveItemsHeld = 1;
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public RoomHandler CurrentRoom { get { return GameManager.Instance.Dungeon.data.room; } }
    public Vector3 SpriteBottomCenter { get { return transform.position; } }
    private object m_currentRoom, m_lastInteractionTarget;
    private readonly List<int> m_bellygeonDepressedTiles = new List<int>();
    private readonly List<float> m_bellygeonDepressedTileTimers = new List<float>();
    public void BloopItemAboveHead(tk2dBaseSprite sprite, string text) { }
    public void WarpToPoint(Vector2 position, bool first, bool second) { transform.position = position; }
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } public static SaveSlot CurrentSaveSlot; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const int ClientJournalRestoreCapacity = 8;
        private const byte RecoveryKindNpcHost = 4;
        private const ushort NpcHostJournalFormat = 2;
        partial void InstallNpcOxSourceHooks(Harmony harmony);
        private bool IsClient, sessionStarted = true, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private bool genDiagOpen = true, recoveryRuntimeEnabled = true, clientRecoveryRequired, clientRecoveryApplied;
        private bool clientRecoveryInventoryPrepared, clientHostResumeRequired, clientRecoveryArkFactoryReset;
        private bool clientJournalRestoreActive, incomeBaselineInstalled, incomeWalletRestored, settlementFinalized, localDowned, localCloneWaiting, applyingRecovery;
        private int myFloor = 4, nextDropId = 1, lastFollowedFloor = 4, clientRecoveryWrites;
        private uint sessionEpoch = 3, nextHitSequence, currentEnvelopeBinding;
        private byte mySlot;
        private Guid participantId = Guid.NewGuid(), connectionProcessId = Guid.NewGuid(), fixtureHost;
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), incomeBaselineId, incomeBranchAuthority;
        private float clientRecoveryTimer;
        private string recoveryError = "", clientRecoveryPath = "memory-boundary";
        private byte[] lastClientJournalBytes, disk;
        private object clientLoadingFloor;
        private int manualPeer;
        private ClientRecoveryJournal pendingClientJournal, availableClientJournal;
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private PlayerVitals localVitals = new PlayerVitals { sequence = 1, health = 3, maximum = 3, hitboxSize = new Vector2(1, 1) };
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly List<object> pendingLocalDrops = new List<object>();
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<FixturePacket> sent = new List<FixturePacket>();
        private readonly WalletApplication wallet = new WalletApplication();
        private readonly FixtureWorld world;
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor { generation = 4 };
        private GenerationContext checkpointGenerationContext;
        private ClientInventoryPreparation clientInventoryPreparation;
        private int inventoryApplies;
        private bool failManagedInstall;
        private sealed class FloorDescriptor { public int generation; public byte arkReset; }
        private sealed class GenerationContext { public HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>(); public GameStats generationStats = new GameStats(); }
        private sealed class Peer { public Guid participantId, processIdentity; public uint originBinding; public byte assignedSlot; public bool recoveryRequired; public int handle; }
        private sealed class EnemyState { public AIActor actor; }
        private sealed class FixturePacket { public byte[] bytes; public int target; }
        private sealed class PendingDrop { public byte[] packet; public bool rejected; }
        private sealed class NpcGunPayment { }
        private sealed class WalletApplication
        {
            public Guid BranchId = Guid.NewGuid(), PendingBaselineId;
            public ulong InMemoryAppliedCommit;
            public long InMemoryAppliedEarned;
            public uint WalletRevision;
        }
        private sealed class ClientInventoryPreparation
        {
            public PlayerController player;
            public object inventory, consumables;
            public ClientRecoveryJournal journal;
            public Guid wire, run, participant, host;
            public uint epoch;
            public byte slot;
            public int floor;
            public byte[] bytes;
            public bool completed;
        }
        private sealed class ClientJournalRestore
        {
            public PlayerController player;
            public ClientRecoveryJournal snapshot, journal;
            public int floor;
            public bool started, completed, failed, positionPending;
            public Vector2 positionBeforeRoomReplay;
            public readonly List<GameObject> created = new List<GameObject>();
            public readonly Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
            public object contributions, trades;
            public WalletApplication wallet, walletAfter;
            public PlayerVitals vitals;
        }
        private EtgMultiplayerPlugin(FixtureWorld endpoint, bool client, Guid host)
        {
            world = endpoint; IsClient = client; mySlot = client ? (byte)1 : (byte)0; fixtureHost = host;
            Activate();
        }
        private void Activate() { world.Activate(); Instance = this; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private bool CanCreateEnemyDummies() { return true; }
        private int EnemyIdForActor(AIActor actor) { return actor.networkId; }
        private void SendWorldPacket(byte[] packet, int target) { sent.Add(new FixturePacket { bytes = packet, target = target }); }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? fixtureHost : participantId; }
        private string ConnectionText(int connection) { return "127.0.0.1:7777"; }
        private WalletApplication LocalWallet() { return wallet; }
        private void AssertNpcTradeInventoryCapture() { }
        private static int CaptureRecoveryChallengeMode() { return (int)ChallengeModeType.None; }
        private static PickupState CapturePickupStateCore(PickupObject item)
        { throw new NotSupportedException("Ordinary equipment capture is outside Ox fixture"); }
        private NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private sealed class NpcGunslingTask { public object king; }
        private readonly List<NpcGunslingTask> npcGunslingTasks = new List<NpcGunslingTask>();
        private List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        {
            if (npcGunslingTasks.Count != 0) throw new NotSupportedException("Gunsling gameplay is outside the Ox fixture.");
            return new List<NpcGunslingTask>();
        }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks)
        {
            if (tasks.Count != 0) throw new NotSupportedException("Gunsling gameplay is outside the Ox fixture.");
            writer.Write(0x47534b31); writer.Write(0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcGunslingTask>();
            if (reader.ReadInt32() != 0x47534b31) throw new InvalidDataException("Unexpected Gunsling section.");
            if (reader.ReadInt32() != 0) throw new NotSupportedException("Gunsling gameplay is outside the Ox fixture.");
            return new List<NpcGunslingTask>();
        }
        private static void RestoreNpcGunslingTasks(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0) throw new NotSupportedException("Gunsling restoration is outside the Ox fixture.");
        }
        private static void CleanupNpcGunslingRestore(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0) throw new NotSupportedException("Gunsling cleanup is outside the Ox fixture.");
        }
        private static void NpcGunslingFsmDestroyed(object machine)
        { throw new NotSupportedException("Gunsling FSM lifecycle is outside the Ox fixture."); }
        private void TickTeleporterJournalPosition()
        {
            if (pendingTeleporterJournalPosition != null) throw new NotSupportedException("Teleporter replay is outside the Ox fixture.");
        }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return new List<NpcContribution>(); }
        private byte[] CaptureLocalNpcTrades() { return NpcTradeCodec.Empty(); }
        private static bool IsCompletePacket(byte[] packet) { throw new NotSupportedException("Outer envelope is a static boundary"); }
        private static Guid ReadParticipantId(byte[] packet, int offset) { throw new NotSupportedException("No escrow inputs"); }
        private static PickupState ReadPickupMessage(byte[] packet, out int identity, out Vector2 position)
        { throw new NotSupportedException("No escrow inputs"); }
        private static void WriteRecoveryFile(string path, byte kind, byte[] payload) { Instance.disk = PackRecoveryFile(kind, payload); }
        private bool QuarantineInvalidEscrows() { return false; }
        private void SetRecoveryError(string error) { recoveryError = error; Console.WriteLine("PRODUCT_ERROR " + error); }
        private void LogBoth(string message) { Console.WriteLine("PRODUCT " + message); }
        private bool NativePlayerInputReady(PlayerController player) { return player != null; }
        private void ValidateClientRecoveryAssets(ClientRecoveryJournal journal) { ValidateClientJournal(journal); }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player)
        { throw new NotSupportedException("Prepared cross-floor inventory boundary"); }
        private bool ClientInventoryPreparationMatches(ClientInventoryPreparation prepared, ClientRecoveryJournal journal, PlayerController player)
        { return prepared.player == player && prepared.journal == journal; }
        private void ResetArkPlayer(PlayerController player, byte mode) { throw new NotSupportedException("Ark excluded from Ox inputs"); }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory, GunSoulRecovery gunSoul = null)
        {
            RequireEmptyGunSoul(gunSoul);
            RequireRecovery(inventory.guns.Count == 0 && inventory.passives.Count == 0 && inventory.actives.Count == 0,
                "Fixture supports only additional Ox items during inventory mounting.");
            inventoryApplies++;
        }
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        {
            ClientRecoveryJournal snapshot = DecodeClientJournal(EncodeClientJournal(journal));
            RequireRecovery(snapshot != null, "Fixture snapshot codec failed.");
            return new ClientJournalRestore { journal = journal, snapshot = snapshot, player = player, floor = myFloor,
                wallet = wallet, walletAfter = wallet, vitals = snapshot.vitals };
        }
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { ValidateClientJournal(restore.snapshot); }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore)
        { RequireRecovery(restore.player == GameManager.Instance.PrimaryPlayer, "Fixture player changed during restore."); }
        private void StageClientRecoveryDrops(ClientJournalRestore restore)
        { RequireRecovery(restore.snapshot.drops.Count == 0, "Escrow mount boundary"); }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return restore.floor == myFloor; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { return myFloor > restore.floor; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { restore.floor = myFloor; }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { RequireRecovery(restore.snapshot.jail == null, "Jail mount boundary"); }
        private void InstallNpcContributionRecords(object records)
        { if (failManagedInstall) throw new InvalidOperationException("fixture managed install fault"); }
        private void InstallLocalNpcTrades(object records) { }
        private static void InstallRecoveryWallet(WalletApplication target, WalletApplication after) { }
        public static void FixtureNoDeath() { }

        private object localNpcGunslingTarget;
        private uint challengeSnapshotSequence, receivedChallengeSnapshot, roomStateSequence;
        private float roomStateTimer, roomObservationTimer;
        private readonly List<int> ghostExploredRooms = new List<int>(), networkRooms = new List<int>(), publishedRoomSignatures = new List<int>(),
            observedPlayerRooms = new List<int>(), activatedPlayerRooms = new List<int>(), occupiedNetworkRooms = new List<int>(),
            awakeNetworkRooms = new List<int>(), revealedMapRooms = new List<int>(), admittedCombatRooms = new List<int>(),
            deferredRoomEngagement = new List<int>(), finishedRoomEngagement = new List<int>(), ownRoomClearArmed = new List<int>(), ownRoomClearsApplied = new List<int>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearForgeHammers() { }
        private void ClearGripMasterBanish() { }
        private void ClearBelloReactions() { }
        private void ClearDoctorPresentation() { }
        private void ClearGhostExploration() { }
        private void ResetNpcWinchesterGames() { }
        private void ClearDrillRooms() { }
        private void ClearRoomLightingObservation() { }
        private void ClearBossWalls() { }
        private void ClearClientRoomMusic() { }
        private void ResetRemotePoseSpatialState(Peer peer) { }

        private sealed class Pair
        {
            internal EtgMultiplayerPlugin host, client;
            internal Peer peer;
            internal Pair(int stage = 4)
            {
                FixtureWorld hostWorld = new FixtureWorld(stage);
                host = new EtgMultiplayerPlugin(hostWorld, false, Guid.Empty); host.fixtureHost = host.participantId;
                hostWorld.stats.m_flags.Add(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM);
                AIActor first = hostWorld.Enemy(11); AIActor second = hostWorld.Enemy(12);
                first.AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(777));
                hostWorld.Enemy(13, false).IsHarmlessEnemy = true;
                hostWorld.Enemy(14, false).IsInReinforcementLayer = true;
                FixtureWorld clientWorld = new FixtureWorld(stage);
                client = new EtgMultiplayerPlugin(clientWorld, true, host.participantId);
                foreach (AIActor actor in hostWorld.enemies)
                    client.enemyStates.Add(actor.networkId, new EnemyState { actor = clientWorld.Enemy(actor.networkId) });
                peer = new Peer { participantId = client.participantId, processIdentity = client.connectionProcessId,
                    originBinding = 17, assignedSlot = 1, handle = 101 };
                host.peers.Add(peer.handle, peer);
            }
            internal void Setup() { client.Activate(); RobotArmQuestController.HandlePuzzleSetup(); }
            internal byte[] Report()
            {
                client.Activate(); client.sent.Clear(); client.TickNpcOxSources(1);
                FixturePacket packet = client.sent.Single();
                if (!NpcOxSourceWire.IsValid(packet.bytes, ProtocolRevision)) throw new InvalidDataException("Actual report invalid");
                return packet.bytes;
            }
            internal void Accept(byte[] packet, uint binding = 17)
            {
                host.Activate(); host.currentEnvelopeBinding = binding;
                host.HandleClientNpcOxSource(packet, peer);
            }
            internal byte[] Snapshot()
            {
                host.Activate(); host.sent.Clear(); host.TickNpcOxSources(1);
                FixturePacket packet = host.sent.Single(message => message.target == peer.handle);
                if (!NpcOxSourceWire.IsValid(packet.bytes, ProtocolRevision)) throw new InvalidDataException("Actual snapshot invalid");
                return packet.bytes;
            }
            internal void Deliver(byte[] packet)
            { client.Activate(); if (!NpcOxSourceWire.IsValid(packet, ProtocolRevision)) throw new InvalidDataException("Invalid fixture delivery"); client.HandleNpcOxSource(packet); }
            internal void Exchange() { Accept(Report()); Deliver(Snapshot()); }
            internal void Rewards()
            {
                host.Activate();
                foreach (AIActor actor in host.world.enemies.Where(actor => actor.networkId == 11 || actor.networkId == 12))
                { actor.healthHaver.IsDead = true; actor.FixtureRewards(); }
            }
            internal NpcOxProgress Owned { get { return host.npcOxOwners[peer.participantId].Progress; } }
        }

        private static int cases, checks, failures, infrastructure;
        private static string currentCase;
        private static bool Check(bool condition, string detail)
        {
            checks++; if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + ": " + detail);
            return condition;
        }
        private static void Run(string name, Action action)
        {
            cases++; currentCase = name;
            try { action(); }
            catch (Exception error) { infrastructure++; Console.WriteLine("INFRA " + name + ": " + error); }
        }
        private static bool ReadyGround(Pair pair)
        {
            pair.Setup(); pair.Exchange(); pair.Rewards(); pair.Deliver(pair.Snapshot());
            return Check(pair.client.npcOxArmDrop != null && pair.client.npcOxBalloonDrop != null, "precondition both real source drops exist");
        }
        private static void Authority()
        {
            Pair pair = new Pair(); EtgMultiplayerPlugin plugin = pair.client; plugin.Activate();
            plugin.generationAssemblyOpen = true; plugin.clientGenAuthorityFloor = 4; plugin.clientGenAuthorityEpoch = plugin.sessionEpoch;
            plugin.clientGenAuthority[GenAuthorityKeyFlag(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM)] = "1";
            plugin.clientGenAuthority[GenAuthorityKeyStat(TrackedStats.TIMES_CLEARED_FORGE)] = "0";
            Check(GameStatsManager.Instance.GetFlag(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM)
                && GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 0, "ordinary generation reads host overlay");
            RobotArmQuestController.HandlePuzzleSetup();
            Check(plugin.npcOxLocal != null && plugin.npcOxLocal.Requested == 3, "Ox setup ignores host delivered flag");
            Check(!GameStatsManager.Instance.m_flags.Contains(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM), "overlay leaves local flag storage alone");
            plugin.ClearNetworkRooms(); plugin.generationAssemblyOpen = false;
            plugin.checkpointGenerationContext = new GenerationContext();
            plugin.checkpointGenerationContext.flags.Add(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM);
            Check(GameStatsManager.Instance.GetFlag(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM)
                && GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 0, "checkpoint overlay is active for ordinary reads");
            RobotArmQuestController.HandlePuzzleSetup();
            Check(plugin.npcOxLocal != null && plugin.npcOxLocal.Requested == 3, "named Ox reads bypass checkpoint overlay");
            plugin.ClearNetworkRooms(); plugin.checkpointGenerationContext.flags.Clear();
            plugin.checkpointGenerationContext.generationStats.SetStat(TrackedStats.TIMES_CLEARED_FORGE, 8);
            GameStatsManager.Instance.m_flags.Add(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM);
            RobotArmQuestController.HandlePuzzleSetup();
            Check(plugin.npcOxLocal.Requested == 0, "local delivered participant does not inherit host unfinished quest");
            plugin.ClearNetworkRooms(); GameStatsManager.Instance.m_flags.Clear();
            GameStatsManager.Instance.Session.SetStat(TrackedStats.TIMES_CLEARED_FORGE, 0);
            RobotArmQuestController.HandlePuzzleSetup();
            Check(plugin.npcOxLocal.Requested == 0, "ineligible local participant does not borrow host eligibility");
            plugin.checkpointGenerationContext = null; plugin.sessionStarted = false;
            GameStatsManager.Instance.Session.SetStat(TrackedStats.TIMES_CLEARED_FORGE, 1);
            RobotArmQuestController.HandlePuzzleSetup();
            Check(plugin.world.enemies.Sum(actor => actor.AdditionalSimpleItemDrops.Count) == 2, "outside session actual native distribution remains available");
        }
        private static void Native()
        {
            Pair pair = new Pair(); pair.Setup();
            byte[] report = pair.Report(); pair.Accept(report, 99);
            Check(!pair.host.npcOxOwners.ContainsKey(pair.peer.participantId), "source handler rejects mismatched admitted binding");
            pair.Accept(report); byte[] carrier = pair.Snapshot(); pair.Deliver(carrier);
            if (!Check(pair.Owned.Arm.State == 2 && pair.Owned.Balloons.State == 2, "precondition native allocator selected both carriers")) return;
            Check(pair.Owned.Arm.Enemy == 11 && pair.Owned.Balloons.Enemy == 12, "signature enemies selected before harmless and reinforcement entries");
            Check(pair.host.world.enemies.Sum(actor => actor.AdditionalSimpleItemDrops.Count) == 1, "allocation removes only its new Ox drops and preserves ordinary drop");
            pair.client.Activate();
            Check(FixtureWorld.Ground(415) == 0 && FixtureWorld.Ground(416) == 0, "carrier sources cannot be picked before rewards");
            AIActor visualCarrier = pair.client.enemyStates[pair.Owned.Balloons.Enemy].actor;
            Check(FixtureWorld.Attachments(visualCarrier) == 1, "client balloon marks its assigned carrier");
            pair.Accept(report); pair.Accept(report); pair.Snapshot();
            Check(pair.Owned.Arm.Enemy == 11 && pair.Owned.Balloons.Enemy == 12, "report retry keeps same carriers");
            pair.Rewards();
            if (!Check(pair.Owned.Arm.State == 3 && pair.Owned.Balloons.State == 3, "actual rewards release assigned sources")) return;
            pair.host.Activate();
            Check(FixtureWorld.Ground(415) == 0 && FixtureWorld.Ground(416) == 0 && FixtureWorld.Ground(777) == 1, "client private sources do not become host ordinary loot");
            pair.Rewards();
            Check(FixtureWorld.Ground(777) == 1, "native reward guard prevents repeated ordinary drops");
            byte[] ground = pair.Snapshot(); pair.Deliver(ground);
            PickupObject arm = pair.client.npcOxArmDrop, balloon = pair.client.npcOxBalloonDrop;
            if (!Check(arm != null && balloon != null, "precondition actual client LootEngine spawned both")) return;
            Check(arm.transform.position.x == 30.75f && arm.transform.position.y == 41
                && balloon.transform.position.x == 31.75f && balloon.transform.position.y == 42, "source position uses native enemy center and prefab sprite offset");
            Check(!arm.RespawnsIfPitfall && !balloon.RespawnsIfPitfall, "spawn does not introduce native pit protection");
            pair.Deliver(ground); pair.Deliver(carrier);
            Check(ReferenceEquals(arm, pair.client.npcOxArmDrop) && ReferenceEquals(balloon, pair.client.npcOxBalloonDrop), "duplicate and late carrier snapshot preserve existing ground instances");
            pair.client.world.FlushDestroy();
            Check(FixtureWorld.Attachments(visualCarrier) == 0, "ground snapshot retires carrier balloon and native string cleanup");
            arm.Pickup(GameManager.Instance.PrimaryPlayer);
            pair.client.world.FlushDestroy();
            Check(CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) == NpcOxArmHeld && (pair.client.npcOxLocal.Taken & 1) != 0,
                "actual arm Pickup and Acquire record held and consumed source");
            balloon.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 3 && pair.client.npcOxLocal.Taken == 3
                && (pair.client.npcOxLocal.Flags & NpcOxSourceWire.Completed) != 0 && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0,
                "actual CheckForCombination consumes both and decrements stage once");
            pair.Exchange(); pair.Exchange();
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 3 && FixtureWorld.Ground(415) == 0 && FixtureWorld.Ground(416) == 0,
                "consumed sources remain absent after retry");
            Check(pair.host.world.stats.CurrentRobotArmFloor == 4 && !pair.host.world.stats.m_flags.Contains(GungeonFlags.META_SHOP_EVER_SEEN_ROBOT_ARM),
                "client progression leaves host own flags and stage untouched");
        }
        private static void ReverseOrder(int stage)
        {
            Pair pair = new Pair(stage);
            if (!ReadyGround(pair)) return;
            pair.client.npcOxBalloonDrop.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            Check(CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) == NpcOxBalloonsHeld && FixtureWorld.Attachments(GameManager.Instance.PrimaryPlayer) == 1,
                "native balloon first mounts one player attachment");
            pair.client.npcOxArmDrop.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == stage - 1 && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0
                && FixtureWorld.Attachments(GameManager.Instance.PrimaryPlayer) == 0, "reverse Pickup order combines exactly once");
        }
        private static void FirstArm()
        {
            Pair pair = new Pair(5); pair.Setup();
            Check(pair.client.npcOxLocal.Requested == 0, "first forge setup has no balloon request");
            BasicInteractItemGiver giver = Resources.FindObjectsOfTypeAll<BasicInteractItemGiver>().Single();
            giver.Interact(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            Check(GameStatsManager.Instance.m_flags.Contains(GungeonFlags.META_SHOP_EVER_SEEN_ROBOT_ARM)
                && pair.client.world.broadcasts == 1 && pair.client.npcOxLocal.Requested == 2
                && CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) == NpcOxArmHeld,
                "real giver grant and native first Pickup request personal balloon");
            pair.Exchange();
            Check(pair.Owned.Balloons.State == 2 && pair.Owned.Arm.State == 0, "dynamic wire request assigns only missing balloon");
            pair.Rewards(); pair.Deliver(pair.Snapshot());
            if (!Check(pair.client.npcOxBalloonDrop != null, "precondition first-stage balloon dropped")) return;
            pair.client.npcOxBalloonDrop.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 4 && pair.client.world.notices == 1, "first-stage native combination progresses once");
        }
        private static void NativeUnmanagedDrops()
        {
            Pair pair = new Pair(); pair.host.Activate();
            pair.host.world.enemies[0].AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(415));
            pair.host.world.enemies[1].AdditionalSimpleItemDrops.Add(PickupObjectDatabase.GetById(416));
            pair.Setup(); pair.Exchange();
            Check(pair.host.world.enemies[0].AdditionalSimpleItemDrops.Count == 2
                && pair.host.world.enemies[1].AdditionalSimpleItemDrops.Count == 1,
                "allocation retains preexisting same-ID native drops");
            pair.Rewards(); pair.host.Activate();
            if (!Check(FixtureWorld.Ground(415) == 1 && FixtureWorld.Ground(416) == 1 && FixtureWorld.Ground(777) == 1,
                "actual native pinata runs both 415 and 416 SpawnItem branches and ordinary debris branch")) return;
            PickupObject arm = Resources.FindObjectsOfTypeAll<RobotArmItem>().Single(item => item.gameObject.scene.IsValid());
            PickupObject balloons = Resources.FindObjectsOfTypeAll<RobotArmBalloonsItem>().Single(item => item.gameObject.scene.IsValid());
            Check(arm.transform.position.x == 30.75f && balloons.transform.position.x == 31.75f,
                "native pinata position agrees with product source position");
            pair.Deliver(pair.Snapshot());
            Check(pair.client.npcOxArmDrop != null && pair.client.npcOxBalloonDrop != null,
                "preserved host native drops do not suppress private client sources");
        }
        private static EtgMultiplayerPlugin Restart(Pair pair, byte[] bytes, int nativeStage, bool clearFirst)
        {
            EtgMultiplayerPlugin old = pair.client;
            FixtureWorld replacement = new FixtureWorld(nativeStage);
            replacement.manager.Dungeon.tileIndices.tilesetId = pair.host.world.manager.Dungeon.tileIndices.tilesetId;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(replacement, true, pair.host.participantId);
            plugin.participantId = old.participantId;
            plugin.pendingClientJournal = DecodeClientJournal(UnpackRecoveryFile(2, bytes));
            if (!Check(plugin.pendingClientJournal != null, "precondition real framed journal decodes")) return null;
            plugin.clientRecoveryRequired = true; plugin.ClientRecoveryBlocked = true;
            pair.client = plugin; pair.peer.processIdentity = plugin.connectionProcessId;
            if (!Check(plugin.PrepareRecoveryForFloorLoad(), "precondition actual preload accepts authorized journal")) return null;
            if (clearFirst) plugin.ClearNetworkRooms();
            RobotArmQuestController.HandlePuzzleSetup();
            plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal);
            plugin.world.FlushDestroy();
            plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal);
            plugin.clientRecoveryApplied = true; plugin.ClientRecoveryBlocked = false;
            return plugin;
        }
        private static byte[] Save(EtgMultiplayerPlugin plugin)
        {
            plugin.Activate();
            if (!plugin.PersistClientRecovery() || plugin.disk == null) throw new InvalidDataException("Actual persistence failed: " + plugin.recoveryError);
            return (byte[])plugin.disk.Clone();
        }
        private static void RestoreHeld(byte heldBit)
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            PickupObject picked = heldBit == NpcOxArmHeld ? pair.client.npcOxArmDrop : pair.client.npcOxBalloonDrop;
            picked.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            byte[] saved = Save(pair.client); int notices = pair.client.world.notices;
            EtgMultiplayerPlugin plugin = Restart(pair, saved, 4, true); if (plugin == null) return;
            Check(CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) == heldBit && plugin.inventoryApplies == 1,
                "actual restore transaction mounts saved item once across duplicate restore");
            Check(plugin.world.broadcasts == 0 && plugin.world.encounters == 0 && plugin.world.notices == 0 && notices == 0,
                "held restore does not replay Pickup or combination side effects");
            Check(plugin.npcOxArmDrop == null && plugin.npcOxBalloonDrop == null, "restored source waits for live host confirmation");
            pair.Exchange();
            PickupObject remaining = heldBit == NpcOxArmHeld ? plugin.npcOxBalloonDrop : plugin.npcOxArmDrop;
            Check(remaining != null && (heldBit == NpcOxArmHeld ? plugin.npcOxArmDrop == null : plugin.npcOxBalloonDrop == null)
                && plugin.npcOxLocal.Arm.State != NpcOxSourceWire.SourceGone && plugin.npcOxLocal.Balloons.State != NpcOxSourceWire.SourceGone,
                "held cleanup preserves other ground source without misclassifying held item as gone");
            if (!Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 1 && remaining != null, "precondition restored held item and other source")) return;
            PickupObject held = GameManager.Instance.PrimaryPlayer.additionalItems[0];
            plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal);
            Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 1 && ReferenceEquals(held, GameManager.Instance.PrimaryPlayer.additionalItems[0]), "same restore reuses held instance");
            Check(FixtureWorld.Attachments(GameManager.Instance.PrimaryPlayer) == (heldBit == NpcOxBalloonsHeld ? 1 : 0), "held recovery attachment belongs to current player once");
            remaining.Pickup(GameManager.Instance.PrimaryPlayer); plugin.world.FlushDestroy();
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 3, "native remaining Pickup combines after restart");
        }
        private static void TwoOwners()
        {
            Pair pair = new Pair(); pair.Setup(); pair.Exchange();
            EtgMultiplayerPlugin other = new EtgMultiplayerPlugin(new FixtureWorld(4), true, pair.host.participantId);
            other.mySlot = 2;
            Peer peer = new Peer { participantId = other.participantId, processIdentity = other.connectionProcessId,
                assignedSlot = 2, originBinding = 18, handle = 102 };
            pair.host.peers.Add(peer.handle, peer);
            RobotArmQuestController.HandlePuzzleSetup(); other.TickNpcOxSources(1);
            byte[] otherReport = other.sent.Single().bytes;
            pair.host.Activate(); pair.host.currentEnvelopeBinding = peer.originBinding;
            pair.host.HandleClientNpcOxSource(otherReport, peer);
            pair.Snapshot();
            Check(pair.host.sent.Count == 2 && pair.host.sent.Any(packet => packet.target == 101) && pair.host.sent.Any(packet => packet.target == 102),
                "real send loop addresses each participant peer separately");
            pair.Rewards(); pair.Snapshot();
            byte[] first = pair.host.sent.Single(packet => packet.target == 101).bytes;
            byte[] second = pair.host.sent.Single(packet => packet.target == 102).bytes;
            pair.Deliver(first); other.Activate(); other.HandleNpcOxSource(second);
            if (!Check(other.npcOxArmDrop != null && pair.client.npcOxArmDrop != null, "precondition both owners received native death sources")) return;
            pair.client.Activate(); pair.client.npcOxArmDrop.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            pair.Accept(pair.Report());
            other.Activate();
            Check(other.npcOxLocal.Taken == 0 && other.npcOxArmDrop != null
                && !GameStatsManager.Instance.m_flags.Contains(GungeonFlags.META_SHOP_EVER_SEEN_ROBOT_ARM),
                "one owner Pickup leaves another owner item and local flag intact");
            Check(pair.host.npcOxOwners[peer.participantId].Progress.Taken == 0 && (pair.Owned.Taken & 1) != 0,
                "host keeps consumption under participant identity");
        }
        private static void RestoreCombined()
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            pair.client.npcOxArmDrop.Pickup(GameManager.Instance.PrimaryPlayer);
            pair.client.npcOxBalloonDrop.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            byte[] saved = Save(pair.client);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(new FixtureWorld(4), true, pair.host.participantId);
            plugin.participantId = pair.client.participantId; plugin.pendingClientJournal = DecodeClientJournal(UnpackRecoveryFile(2, saved));
            plugin.clientRecoveryRequired = true; plugin.ClientRecoveryBlocked = true;
            if (!Check(plugin.pendingClientJournal != null && plugin.PrepareRecoveryForFloorLoad(), "precondition combined journal preload")) return;
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 3, "preload restores stage before native setup");
            RobotArmQuestController.HandlePuzzleSetup(); plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal);
            plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal);
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 3 && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0
                && (plugin.npcOxLocal.Flags & NpcOxSourceWire.Completed) != 0, "combined journal cannot replay consumption against older native save");
            Check(plugin.npcOxArmDrop == null && plugin.npcOxBalloonDrop == null && plugin.world.notices == 0, "completed restore creates no sources or combination notice");
            EtgMultiplayerPlugin newer = Restart(pair, saved, 2, false); if (newer == null) return;
            Check(GameStatsManager.Instance.CurrentRobotArmFloor == 2 && newer.npcOxLocal.Taken == 3, "newer native stage does not regress to journal");
        }
        private static void RestoreGroundAndClear()
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            PickupObject original = pair.client.npcOxArmDrop;
            pair.client.ClientRecoveryBlocked = true; pair.client.TickNpcOxSources(1);
            pair.client.ClientRecoveryBlocked = false; pair.Exchange();
            Check(ReferenceEquals(original, pair.client.npcOxArmDrop), "short reconnect retains living instance");
            byte[] saved = Save(pair.client);
            EtgMultiplayerPlugin plugin = Restart(pair, saved, 4, true); if (plugin == null) return;
            Check(plugin.npcOxLocal.Arm.State == 3 && plugin.npcOxArmDrop == null, "new CSharp-null field is not natural source loss");
            pair.Exchange(); original = plugin.npcOxArmDrop;
            Check(original != null && original.transform.position.x == 30.75f && FixtureWorld.Ground(415) == 1, "fresh process replays ground once at native death position");
            pair.Exchange(); Check(ReferenceEquals(original, plugin.npcOxArmDrop), "repeated confirmation does not clone ground source");
            plugin.ClearNetworkRooms(); plugin.world.FlushDestroy();
            Check(plugin.npcOxLocal == null && plugin.npcOxOwners.Count == 0 && plugin.npcOxArmDrop == null && plugin.npcOxBalloonDrop == null,
                "room cleanup clears source state");
            Check(original == null && GameStatsManager.Instance.CurrentRobotArmFloor == 4, "floor cleanup destroys ground without changing native stage");
            GameManager.Instance.PrimaryPlayer.ClearPerLevelData();
            plugin.myFloor++; plugin.currentFloorDescriptor.generation++; plugin.pendingClientJournal.floor = 4;
            plugin.clientJournalRestores.Clear(); plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal);
            Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && plugin.npcOxLocal == null, "cross-floor transaction does not revive previous sources");
        }
        private static void RestoreFailure()
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            pair.client.npcOxBalloonDrop.Pickup(GameManager.Instance.PrimaryPlayer); pair.client.world.FlushDestroy();
            byte[] saved = Save(pair.client);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(new FixtureWorld(4), true, pair.host.participantId);
            plugin.participantId = pair.client.participantId;
            plugin.pendingClientJournal = DecodeClientJournal(UnpackRecoveryFile(2, saved));
            plugin.clientRecoveryRequired = true; plugin.ClientRecoveryBlocked = true;
            if (!Check(plugin.pendingClientJournal != null && plugin.PrepareRecoveryForFloorLoad(), "precondition failure-cleanup journal")) return;
            plugin.failManagedInstall = true; bool caught = false;
            try { plugin.RestoreClientJournalTransaction(plugin.pendingClientJournal); }
            catch (InvalidOperationException error) { if (error.Message != "fixture managed install fault") throw; caught = true; }
            plugin.world.FlushDestroy();
            Check(caught && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && FixtureWorld.Attachments(GameManager.Instance.PrimaryPlayer) == 0,
                "actual failed transaction cleans created held object and native attachment string");
            Check(plugin.npcOxLocal.Arm.State == 3 && plugin.npcOxLocal.Balloons.State != NpcOxSourceWire.SourceGone,
                "restore-created cleanup does not invent natural disappearance");
        }
        private static void Loss(bool captureFirst)
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            PickupObject arm = pair.client.npcOxArmDrop, balloons = pair.client.npcOxBalloonDrop;
            byte[] oldGround = pair.Snapshot(); pair.client.Activate();
            byte flags = pair.client.npcOxLocal.Flags; byte stage = pair.client.npcOxLocal.Stage;
            arm.GetComponent<DebrisObject>().FixturePit(); balloons.GetComponent<DebrisObject>().FixturePit();
            pair.client.ShowNpcOxSources();
            Check(arm != null && balloons != null && pair.client.npcOxLocal.Arm.State == 3, "delayed Destroy remains live until simulated frame boundary");
            pair.client.world.FlushDestroy();
            if (!Check(!ReferenceEquals(arm, null) && arm == null && !ReferenceEquals(balloons, null) && balloons == null,
                "precondition Unity destroyed references differ from CSharp null")) return;
            if (captureFirst)
            {
                ClientRecoveryJournal captured = pair.client.CaptureClientJournal();
                Check(captured.ox.Arm.State == NpcOxSourceWire.SourceGone && captured.ox.Balloons.State == NpcOxSourceWire.SourceGone,
                    "capture observes loss before show");
            }
            else
            {
                pair.client.ShowNpcOxSources();
                Check(pair.client.npcOxLocal.Arm.State == NpcOxSourceWire.SourceGone && pair.client.npcOxLocal.Balloons.State == NpcOxSourceWire.SourceGone,
                    "destroyed source is terminal");
            }
            int afterLoss = pair.client.world.clones;
            pair.client.ShowNpcOxSources(); pair.client.ShowNpcOxSources();
            Check(pair.client.world.clones == afterLoss && FixtureWorld.Ground(415) == 0 && FixtureWorld.Ground(416) == 0, "terminal loss cannot spawn on repeated show");
            Check(pair.client.npcOxLocal.Taken == 0 && pair.client.npcOxLocal.Stage == stage && pair.client.npcOxLocal.Flags == flags,
                "pit loss does not imply pickup completion flags or progression");
            byte[] saved = Save(pair.client);
            pair.Deliver(oldGround);
            Check(pair.client.npcOxLocal.Arm.State == NpcOxSourceWire.SourceGone && pair.client.npcOxArmDrop == null, "old snapshot cannot resurrect lost source");
            EtgMultiplayerPlugin restarted = Restart(pair, saved, 4, true); if (restarted == null) return;
            pair.Exchange(); pair.Exchange();
            Check(restarted.npcOxLocal.Arm.State == NpcOxSourceWire.SourceGone && restarted.npcOxLocal.Balloons.State == NpcOxSourceWire.SourceGone
                && restarted.npcOxArmDrop == null && restarted.npcOxBalloonDrop == null, "journal terminal survives new process and repeated confirmation");
        }
        private static void LossReport()
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            byte[] oldReport = pair.Report();
            pair.client.npcOxArmDrop.GetComponent<DebrisObject>().FixturePit(); pair.client.world.FlushDestroy(); pair.client.ShowNpcOxSources();
            pair.Accept(pair.Report());
            Check(pair.Owned.Arm.State == NpcOxSourceWire.SourceGone, "host accepts terminal report");
            Check(pair.Owned.Balloons.State == 3 && pair.Owned.Taken == 0, "terminal report preserves other source and pickup bits");
            pair.Accept(oldReport);
            Check(pair.Owned.Arm.State == NpcOxSourceWire.SourceGone, "old report cannot lower accepted terminal");
            pair.Deliver(pair.Snapshot());
            Check(pair.client.npcOxArmDrop == null && pair.client.npcOxBalloonDrop != null, "owner snapshot preserves only living source");
            byte[] oldJournal = Save(pair.client);
            ClientRecoveryJournal decoded = DecodeClientJournal(UnpackRecoveryFile(2, oldJournal));
            decoded.ox.Arm.State = 3;
            EtgMultiplayerPlugin plugin = Restart(pair, PackRecoveryFile(2, EncodeClientJournal(decoded)), 4, true); if (plugin == null) return;
            pair.Exchange();
            Check(plugin.npcOxLocal.Arm.State == NpcOxSourceWire.SourceGone && plugin.npcOxArmDrop == null,
                "live host terminal corrects older journal before source spawn");
        }
        private static void Codec()
        {
            Pair pair = new Pair(); if (!ReadyGround(pair)) return;
            ClientRecoveryJournal journal = pair.client.CaptureClientJournal();
            journal.jail = new NpcJailRecovery { held = 1 }; journal.jail.unlocked.Add(23);
            journal.jail.flags.Add(GungeonFlags.SHOP_KEY_ACTIVE);
            journal.inventory.passives.Add(new RecoveryEquipment { state = new PickupState { kind = 2, pickupId = 777 } });
            byte[] encoded = EncodeClientJournal(journal);
            ClientRecoveryJournal decoded = DecodeClientJournal(UnpackRecoveryFile(2, PackRecoveryFile(2, encoded)));
            if (!Check(decoded != null, "actual common codecs accept generated current payload")) return;
            Check(decoded.inventory.passives.Single().state.pickupId == 777 && decoded.jail.held == 1 && decoded.jail.unlocked.Single() == 23
                && decoded.ox.Stage == 4 && decoded.ox.Arm.State == 3 && decoded.ox.Balloons.State == 3, "pickup inventory jail and both Ox sources coexist");
            Check(NpcTradeCodec.Decode(decoded.npcTransactions).Count == 0 && decoded.vitals.sequence == 1 && decoded.vitals.hitboxSize.x == 1,
                "real nested empty trade and full vitals records survive journal");
            byte[] equipment;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                WriteRecoveryEquipment(writer, new List<RecoveryEquipment> {
                    new RecoveryEquipment { state = new PickupState { kind = 1, pickupId = 15 } } }, 1);
                equipment = stream.ToArray();
            }
            NpcTrade trade = new NpcTrade { id = Guid.NewGuid(), host = journal.host, branch = Guid.NewGuid(),
                participant = journal.identity, service = Guid.NewGuid(), epoch = journal.epoch, floor = journal.floor, kind = 1 };
            trade.payments.Add(new NpcTradePayment { id = Guid.NewGuid(), equipment = equipment,
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting });
            journal.npcTransactions = NpcTradeCodec.Encode(new List<NpcTrade> { trade });
            decoded = DecodeClientJournal(EncodeClientJournal(journal));
            if (!Check(decoded != null, "precondition nonempty real nested transaction decodes")) return;
            Check(NpcTradeCodec.Decode(decoded.npcTransactions).Single().participant == journal.identity
                && decoded.ox.Balloons.State == 3 && decoded.jail.held == 1, "nested transaction owner jail and Ox survive together");
            trade.participant = Guid.NewGuid(); journal.npcTransactions = NpcTradeCodec.Encode(new List<NpcTrade> { trade });
            bool rejectedOwner = false;
            try { EncodeClientJournal(journal); }
            catch (InvalidDataException error)
            { if (error.Message != "NPC trade: recipient journal binding") throw; rejectedOwner = true; }
            Check(rejectedOwner, "actual nested transaction owner validation remains active");
            byte[] corrupt = PackRecoveryFile(2, encoded); corrupt[corrupt.Length - 1] ^= 1;
            Check(UnpackRecoveryFile(2, corrupt) == null, "product disk checksum still rejects corruption");
            byte[] suffix = encoded.Concat(new byte[] { 1 }).ToArray();
            Check(DecodeClientJournal(suffix) == null, "journal rejects suffix");
            Check(DecodeClientJournal(encoded.Take(encoded.Length - 1).ToArray()) == null, "journal rejects truncated Ox state");
            foreach (byte kind in new[] { NpcOxSourceWire.Report, NpcOxSourceWire.Snapshot })
            {
                byte[] packet = NpcOxSourceWire.Write(decoded.ox, kind, ProtocolRevision);
                Check(NpcOxSourceWire.IsValid(packet, ProtocolRevision) && packet.Length == (kind == NpcOxSourceWire.Report ? 18 : 40), "actual wire roundtrip kind " + kind);
                byte[] malformed = (byte[])packet.Clone(); malformed[5] = 9;
                Check(!NpcOxSourceWire.IsValid(malformed, ProtocolRevision), "wire rejects kind " + kind);
                malformed = (byte[])packet.Clone(); malformed[6] = 1;
                Check(!NpcOxSourceWire.IsValid(malformed, ProtocolRevision), "wire rejects header padding " + kind);
                malformed = (byte[])packet.Clone(); malformed[12] = 6;
                Check(!NpcOxSourceWire.IsValid(malformed, ProtocolRevision), "wire rejects stage " + kind);
                malformed = (byte[])packet.Clone(); malformed[13] = 32;
                Check(!NpcOxSourceWire.IsValid(malformed, ProtocolRevision), "wire rejects flags " + kind);
                malformed = (byte[])packet.Clone(); malformed[16] = 5;
                Check(!NpcOxSourceWire.IsValid(malformed, ProtocolRevision), "wire rejects source state " + kind);
                Check(!NpcOxSourceWire.IsValid(packet.Take(packet.Length - 1).ToArray(), ProtocolRevision), "wire rejects length " + kind);
            }
            NpcOxProgress invalid = decoded.ox.Copy(); invalid.Arm.X = float.NaN;
            Check(!NpcOxSourceWire.IsValid(NpcOxSourceWire.Write(invalid, NpcOxSourceWire.Snapshot, ProtocolRevision), ProtocolRevision), "wire rejects NaN coordinates");
            invalid.Arm.X = 0; invalid.Balloons.Y = float.PositiveInfinity;
            Check(!NpcOxSourceWire.IsValid(NpcOxSourceWire.Write(invalid, NpcOxSourceWire.Snapshot, ProtocolRevision), ProtocolRevision), "wire rejects infinite coordinates");
        }
        public static int Main(string[] arguments)
        {
            string selected = arguments.Length == 0 ? "All" : arguments[0];
            try
            {
                Harmony harmony = new Harmony("etgm.tests.ox.sources");
                EtgMultiplayerPlugin setup = new EtgMultiplayerPlugin(new FixtureWorld(4), true, Guid.NewGuid());
                setup.InstallNpcOxSourceHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "GetFlag"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GenAuthOverrideFlag"));
                harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "GetPlayerStatValue"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GenAuthOverrideStat"));
                harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "GetFlag"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CheckpointGenerationFlagPrefix"));
                harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "GetPlayerStatValue"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CheckpointGenerationStatPrefix"));
                if (selected == "All" || selected == "Authority") Run("authority", Authority);
                if (selected == "All" || selected == "Native")
                {
                    Run("native", Native); Run("native-existing-drops", NativeUnmanagedDrops);
                    Run("first-arm", FirstArm); Run("two-owners", TwoOwners);
                    foreach (int stage in new[] { 4, 3, 2, 1 }) Run("reverse-stage-" + stage, () => ReverseOrder(stage));
                }
                if (selected == "All" || selected == "Restore")
                {
                    Run("restore-held-arm", () => RestoreHeld(NpcOxArmHeld));
                    Run("restore-held-balloon", () => RestoreHeld(NpcOxBalloonsHeld)); Run("restore-combined", RestoreCombined);
                    Run("restore-clear", RestoreGroundAndClear); Run("restore-failure", RestoreFailure);
                }
                if (selected == "All" || selected == "Loss")
                { Run("loss-show", () => Loss(false)); Run("loss-capture", () => Loss(true)); Run("loss-report", LossReport); }
                if (selected == "All" || selected == "Codec") Run("codec", Codec);
            }
            catch (Exception error) { infrastructure++; Console.WriteLine("INFRA setup: " + error); }
            Console.WriteLine("NPC-OX-SOURCES cases=" + cases + " checks=" + checks + " failures=" + failures + " infrastructure=" + infrastructure);
            return infrastructure != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
