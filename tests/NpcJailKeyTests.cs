using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public bool destroyed;
        public string name = "fixture";
        public int GetInstanceID() { return id; }
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second) { return (!first && !second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return id; }
        public static GameObject Instantiate(GameObject original) { return FixtureWorld.Clone(original, Vector3.zero); }
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation) { return FixtureWorld.Clone(original, position); }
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
                MethodInfo cleanup = value.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
                if (cleanup != null) cleanup.Invoke(value, null);
            }
            value.destroyed = true;
        }
    }
    public class GameObject : Object
    {
        public static GameObject Find(string name)
        {
            foreach (GameObject obj in FixtureWorld.objects)
                if (obj != null && obj.activeInHierarchy && obj.name == name) return obj;
            return null;
        }
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public SceneManagement.Scene scene = new SceneManagement.Scene { handle = 1 };
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && !destroyed
            && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject() { transform = new Transform { gameObject = this }; FixtureWorld.objects.Add(this); }
        public void SetActive(bool active)
        {
            Dictionary<GameObject, bool> previous = new Dictionary<GameObject, bool>();
            foreach (GameObject root in FixtureWorld.objects) previous[root] = root.activeInHierarchy;
            activeSelf = active;
            foreach (GameObject root in FixtureWorld.objects.ToArray())
                if (previous[root] != root.activeInHierarchy)
                    foreach (MonoBehaviour behaviour in root.GetComponents<MonoBehaviour>())
                        if (behaviour.enabled) behaviour.Lifecycle(root.activeInHierarchy ? "OnEnable" : "OnDisable");
        }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; components.Add(component); return component; }
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (component && component is T) return component as T; return null; }
        public T[] GetComponents<T>() where T : class
        { List<T> result = new List<T>(); foreach (Component component in components) if (component && component is T) result.Add(component as T); return result.ToArray(); }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : Component
        {
            result.Clear();
            foreach (GameObject root in FixtureWorld.objects)
            {
                if (root == null || root.scene != scene || (!includeInactive && !root.activeInHierarchy)) continue;
                Transform ancestor = root.transform;
                while (ancestor != null && ancestor != transform) ancestor = ancestor.parent;
                if (ancestor == transform)
                    foreach (T component in root.GetComponents<T>()) result.Add(component);
            }
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() where T : class { return gameObject.GetComponents<T>(); }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : class { return GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        private bool active = true;
        public bool enabled
        {
            get { return active; }
            set
            {
                bool changed = active != value; active = value;
                if (changed && gameObject != null && gameObject.activeInHierarchy) Lifecycle(value ? "OnEnable" : "OnDisable");
            }
        }
        public void Lifecycle(string name)
        {
            MethodInfo method = GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (method != null) method.Invoke(this, null);
        }
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : class
        {
            List<T> result = new List<T>();
            foreach (GameObject root in FixtureWorld.objects) if (root) result.AddRange(root.GetComponents<T>());
            return result.ToArray();
        }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position, localPosition;
        public bool IsChildOf(Transform target) { return parent == target || (parent != null && parent.IsChildOf(target)); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized { get { return this; } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public RoomHandler GetAbsoluteRoom() { return FixtureWorld.Room(this); }
        public Vector3 ToVector3ZUp() { return this; }
        public Vector3 ToVector3ZisY() { return this; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator +(Vector3 first, Vector3 second)
        { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public RoomHandler GetAbsoluteRoom() { return FixtureWorld.Room(this); }
        public IntVector2 IntXY(VectorConversions conversion = VectorConversions.Floor)
        { return new IntVector2 { x = (int)Math.Floor(x), y = (int)Math.Floor(y) }; }
    }
    public struct Quaternion { public static Quaternion identity; }
    public struct Color { public static Color black; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
    }
    public class Renderer : Component { public bool enabled = true; }
    public static class Random { public static Vector2 insideUnitCircle { get { return Vector2.zero; } } }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public bool IsValid() { return handle > 0; }
        public void GetRootGameObjects(List<GameObject> result)
        {
            result.Clear();
            foreach (GameObject root in FixtureWorld.objects)
                if (root != null && root.scene == this && root.transform.parent == null) result.Add(root);
        }
        public static bool operator ==(Scene first, Scene second) { return first.handle == second.handle; }
        public static bool operator !=(Scene first, Scene second) { return first.handle != second.handle; }
        public override bool Equals(object other) { return other is Scene && ((Scene)other).handle == handle; }
        public override int GetHashCode() { return handle; }
    }
}

public static class FixtureWorld
{
    public static readonly List<GameObject> objects = new List<GameObject>();
    public static readonly RoomHandler near = new RoomHandler(), far = new RoomHandler();
    public static readonly HashSet<Component> started = new HashSet<Component>();
    public static int encounters, bloops, roomEvents, flagWrites, nativeSpawns;
    public static RoomHandler Room(Vector2 position) { return position.x >= 50 ? far : near; }
    public static void Reset()
    {
        Time.unscaledTime = 0f;
        objects.Clear(); started.Clear(); encounters = bloops = roomEvents = flagWrites = nativeSpawns = 0;
        StaticReferenceManager.AllLocks.Clear(); near.fsms.Clear(); far.fsms.Clear();
        GameStatsManager.Instance = new GameStatsManager(); Minimap.Instance = new Minimap();
        GameManager.Instance = new GameManager(); PickupObjectDatabase.items.Clear();
        NPCCellKeyItem prefab = Key(Vector2.zero, false);
        prefab.gameObject.SetActive(false);
        prefab.gameObject.scene = new UnityEngine.SceneManagement.Scene();
        PickupObjectDatabase.items.Add(392, prefab);
        GameManager.Instance.PrimaryPlayer = Player();
    }
    public static GameObject Root(Vector2 position)
    {
        GameObject root = new GameObject(); root.transform.position = position;
        root.AddComponent<tk2dBaseSprite>(); root.AddComponent<SpeculativeRigidbody>();
        root.AddComponent<Renderer>(); root.AddComponent<tk2dSpriteAnimator>();
        return root;
    }
    public static NPCCellKeyItem Key(Vector2 position, bool debris)
    {
        GameObject root = Root(position);
        NPCCellKeyItem key = root.AddComponent<NPCCellKeyItem>(); key.PickupObjectId = 392; key.RespawnsIfPitfall = true;
        if (debris) root.AddComponent<DebrisObject>();
        return key;
    }
    public static GameObject Clone(GameObject original, Vector3 position)
    {
        PickupObject pickup = original.GetComponent<PickupObject>();
        if (pickup is NPCCellKeyItem) return Key(position, false).gameObject;
        throw new NotSupportedException("Fixture only instantiates 392");
    }
    public static PlayerController Player()
    {
        PlayerController player = Root(Vector2.zero).AddComponent<PlayerController>();
        player.GunPivot = new GameObject().transform; player.GunPivot.parent = player.transform;
        return player;
    }
    public static void StartFrame()
    {
        foreach (GameObject root in objects.ToArray())
            foreach (Component component in root.components.ToArray())
            {
                MonoBehaviour behaviour = component as MonoBehaviour;
                if (!behaviour || !behaviour.enabled || !root.activeInHierarchy || !started.Add(component)) continue;
                MethodInfo start = component.GetType().GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance);
                if (start != null) start.Invoke(component, null);
            }
    }
    public static InteractableLock Jail(Vector2 position)
    {
        InteractableLock jail = Root(position).AddComponent<InteractableLock>();
        jail.IsLocked = true; jail.lockMode = InteractableLock.InteractableLockMode.NPC_JAIL;
        StaticReferenceManager.AllLocks.Add(jail); return jail;
    }
    public static PlayMakerFSM Fsm(Vector2 position, string name)
    {
        PlayMakerFSM fsm = Root(position).AddComponent<PlayMakerFSM>(); fsm.FsmName = name;
        fsm.Fsm.Started = true;
        fsm.Fsm.GlobalTransitions = new[] { new HutongGames.PlayMaker.FsmTransition { EventName = "npcCellUnlocked" } };
        fsm.FsmVariables.strings.Add("currentMode", new HutongGames.PlayMaker.FsmString { Value = "modeBegin" });
        fsm.FsmVariables.bools.Add("talked", new HutongGames.PlayMaker.FsmBool());
        fsm.FsmVariables.bools.Add("hasTalked", new HutongGames.PlayMaker.FsmBool());
        Room(position).fsms.Add(fsm); return fsm;
    }
}
public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector3 ToVector3() { return new Vector3(x, y, 0); }
}
public class CollisionData { }
public sealed class CheckAnimationAttribute : Attribute { public CheckAnimationAttribute(string value) { } }
public class tk2dBaseSprite : Component { public bool outlined; public void UpdateZDepth() { } }
public class tk2dSpriteAnimator : Component
{
    public object CurrentClip;
    public bool IsPlaying(object clip) { return false; }
    public void Play() { }
    public object GetClipByName(string name) { return new object(); }
    public void Play(string name) { }
    public void PlayForDuration(string name, float seconds, string next) { }
    public void PlayAndDisableObject(string name) { gameObject.SetActive(false); }
}
public static class SpriteOutlineManager
{
    public static void RemoveOutlineFromSprite(tk2dBaseSprite sprite, bool deparent = false) { sprite.outlined = false; }
    public static void AddOutlineToSprite(tk2dBaseSprite sprite, Color color) { sprite.outlined = true; }
}
public class SpeculativeRigidbody : MonoBehaviour
{
    public delegate void OnTriggerDelegate(SpeculativeRigidbody other, SpeculativeRigidbody source, CollisionData collision);
    public OnTriggerDelegate OnTriggerCollision;
    public Vector2 UnitCenter { get { return transform.position; } }
    public void Reinitialize() { }
}
public class BraveBehaviour : MonoBehaviour
{
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
    protected virtual void OnDestroy() { }
}
public class PickupObject : BraveBehaviour
{
    public int PickupObjectId;
    public bool IsBeingSold, PreventSaveSerialization, HasBeenStatProcessed, HasProcessedStatMods;
    public bool RespawnsIfPitfall, IgnoredByRat, ClearIgnoredByRatFlagOnPickup;
    public virtual void Pickup(PlayerController player) { }
    public void HandleEncounterable(PlayerController player) { FixtureWorld.encounters++; }
    public void MidGameSerialize(List<object> values) { }
}
public class Gun : PickupObject
{
    public readonly List<int> DuctTapeMergedGunIDs = new List<int>();
    public PlayerController CurrentOwner;
    public bool IsInWorld;
    public bool HasBeenPickedUp, HasEverBeenAcquiredByPlayer, CanGainAmmo, InfiniteAmmo, IsMinusOneGun;
    public int ammo, ClipShotsRemaining, AdjustedMaxAmmo;
    public DebrisObject DropGun(float force) { return gameObject.AddComponent<DebrisObject>(); }
}
public class PassiveItem : PickupObject { private bool m_pickedUpThisRun; public bool PickedUp; public PlayerController Owner; }
public class MetronomeItem : PassiveItem
{
    public void MidGameDeserialize(List<object> values) { throw new NotSupportedException("Metronome is outside the jail fixture."); }
}
public class PlayerItem : PickupObject
{
    private bool m_pickedUpThisRun;
    public bool PickedUp;
    public float CurrentTimeCooldown, CurrentDamageCooldown;
    public int CurrentRoomCooldown, numberOfUses;
}
public class SpecialKeyItem : PassiveItem { public enum SpecialKeyType { RESOURCEFUL_RAT_LAIR } public SpecialKeyType keyType; }
public class CathedralCrestItem : PassiveItem { }
public class CrestDoorController : BraveBehaviour { }
public class HealthPickup : PickupObject { private bool m_pickedUp; public float healAmount; public int armorAmount; public void OnTrigger(SpeculativeRigidbody first, SpeculativeRigidbody second, object collision) { } }
public class AmmoPickup : PickupObject { public enum AmmoPickupMode { ONE_CLIP, FULL_AMMO, SPREAD_AMMO } public AmmoPickupMode mode; public bool pickedUp; }
public class KeyBulletPickup : PickupObject { private bool m_hasBeenPickedUp; public int numberKeyBullets; public bool IsRatKey; }
public class CurrencyPickup : PickupObject { public int currencyValue; public bool IsMetaCurrency; public void ForceSetPickedUp() { } }
public class SilencerItem : PickupObject { public bool ForceAsExtant; }
public class RewardPedestal : BraveBehaviour { }
public class AIActor : BraveBehaviour { }
public class ShopItemController : BraveBehaviour { }
public class Chest : BraveBehaviour { }
public class GunHandController : BraveBehaviour { }
public partial class DebrisObject : BraveBehaviour
{
    public bool Static = true, IsPickupObject = true;
    public Action<DebrisObject> OnGrounded;
    public void ClearVelocity() { }
    public void ForceReinitializePosition() { }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Fall() { MaybeRespawnIfImportant(); UnityEngine.Object.Destroy(gameObject); }
}
public partial class InteractableLock : BraveBehaviour { }
public partial class InteractableDoorController : BraveBehaviour
{
    public void Frame() { Update(); }
}
public static class StaticReferenceManager { public static readonly List<InteractableLock> AllLocks = new List<InteractableLock>(); }
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject item; return items.TryGetValue(id, out item) ? item : null; }
}
public static class LootEngine
{
    public static DebrisObject SpawnItem(GameObject prefab, Vector3 position, Vector2 direction, float force,
        bool invalidUntilGrounded = true, bool doDefaultItemPoof = false, bool disableHeightBoost = false)
    { FixtureWorld.nativeSpawns++; return UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity).AddComponent<DebrisObject>(); }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject owner) { } }
public static class BraveResources { public static object Load(string name) { return new GameObject(); } }
public class Minimap
{
    public static Minimap Instance;
    public readonly HashSet<GameObject> icons = new HashSet<GameObject>();
    public GameObject RegisterRoomIcon(RoomHandler room, GameObject prefab) { GameObject icon = new GameObject(); icons.Add(icon); return icon; }
    public void DeregisterRoomIcon(RoomHandler room, GameObject icon) { icons.Remove(icon); }
}
public class GameUIRoot { public static GameUIRoot Instance = new GameUIRoot(); public void UpdatePlayerConsumables(Consumables consumables) { } }
public class GameStatsManager
{
    public static GameStatsManager Instance;
    public readonly HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    public void SetFlag(GungeonFlags flag, bool value) { FixtureWorld.flagWrites++; if (value) m_flags.Add(flag); else m_flags.Remove(flag); }
}
namespace Dungeonator
{
    public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
    public class SecretRoomManager { public bool IsOpen; }
    public enum CellType { FLOOR }
    public class CellData { public CellType type; }
    public class CellArea { public IntVector2 basePosition; public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
    public class RoomHandler
    {
        public bool WasEverSecretRoom;
        public SecretRoomManager secretRoomManager;
        public readonly CellArea area = new CellArea();
        public readonly List<PlayMakerFSM> fsms = new List<PlayMakerFSM>();
        public List<T> GetComponentsAbsoluteInRoom<T>() where T : class
        { List<T> result = new List<T>(); foreach (PlayMakerFSM fsm in fsms)
            if (fsm && fsm.gameObject.scene.IsValid() && fsm.gameObject.activeInHierarchy && fsm is T) result.Add(fsm as T); return result; }
        public IntVector2 GetCenteredVisibleClearSpot(int width, int height) { return new IntVector2(); }
    }
    public class DungeonData
    {
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return true; }
        public CellData this[int horizontal, int vertical] { get { return new CellData(); } }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) { return FixtureWorld.Room(position.ToVector2()); }
    }
    public class Dungeon
    { public readonly GameObject gameObject = new GameObject(); public DungeonData data = new DungeonData(); public int BossMasteryTokenItemId = -1; }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public Dungeon Dungeon = new Dungeon();
    public bool IsAnyPlayerInRoom(RoomHandler room) { return PrimaryPlayer.CurrentRoom == room; }
    public static void BroadcastRoomFsmEvent(string name, RoomHandler room)
    {
        FixtureWorld.roomEvents++;
        foreach (PlayMakerFSM fsm in room.fsms) if (fsm.enabled) fsm.SendEvent(name);
    }
}
namespace HutongGames.PlayMaker
{
    public class FsmString { public string Value; }
    public class FsmBool { public bool Value; }
    public class FsmTransition { public string EventName; }
    public class FsmVariables
    {
        public readonly Dictionary<string, FsmString> strings = new Dictionary<string, FsmString>();
        public readonly Dictionary<string, FsmBool> bools = new Dictionary<string, FsmBool>();
        public FsmString FindFsmString(string name) { FsmString value; return strings.TryGetValue(name, out value) ? value : null; }
        public FsmBool FindFsmBool(string name) { FsmBool value; return bools.TryGetValue(name, out value) ? value : null; }
    }
    public class Fsm
    {
        public PlayMakerFSM owner;
        public bool Started, RestartOnEnable = true;
        public FsmTransition[] GlobalTransitions = new FsmTransition[0];
        public string state;
        public void SetState(string next)
        {
            owner.stateEntries++;
            state = next;
            if (next == "Core Switch 3")
            {
                owner.FsmVariables.FindFsmString("currentMode").Value =
                    GameStatsManager.Instance.m_flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_SECOND_DUNGEON) ? "modeThirdDungeon"
                    : GameStatsManager.Instance.m_flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON) ? "modeSecondDungeon"
                    : "modeFirstDungeon";
            }
            if (next == "Set Jail FSM Active")
            {
                owner.jailSelections++;
                foreach (PlayMakerFSM sibling in owner.GetComponents<PlayMakerFSM>())
                    sibling.enabled = sibling.FsmName == "Jail FSM";
                if (owner.jailHiddenProp != null) owner.jailHiddenProp.SetActive(false);
            }
        }
    }
}
public class PlayMakerFSM : MonoBehaviour
{
    public string FsmName;
    public readonly HutongGames.PlayMaker.Fsm Fsm = new HutongGames.PlayMaker.Fsm();
    public readonly HutongGames.PlayMaker.FsmVariables FsmVariables = new HutongGames.PlayMaker.FsmVariables();
    public GameObject jailHiddenProp;
    public int jailSelections, stateEntries;
    public PlayMakerFSM() { Fsm.owner = this; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnEnable()
    {
        if (Fsm.state == null || Fsm.RestartOnEnable)
        {
            Fsm.state = FsmName == "Ledge Goblin Dungeon FSM" ? "Core Switch 3" : "Idle";
            if (Fsm.Started) Fsm.SetState(Fsm.state);
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnDisable() { if (Fsm.RestartOnEnable) Fsm.state = null; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Start()
    {
        if (Fsm.Started) return;
        Fsm.Started = true;
        Fsm.SetState(FsmName == "Ledge Goblin Dungeon FSM" ? "Core Switch 3" : "Idle");
    }
    public void SendEvent(string name)
    {
        if (name != "npcCellUnlocked") return;
        if (FsmName == "Ledge Goblin Dungeon FSM")
        {
            GungeonFlags flag = GameStatsManager.Instance.m_flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON)
                ? GungeonFlags.LEDGEGOBLIN_COMPLETED_SECOND_DUNGEON : GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON;
            GameStatsManager.Instance.SetFlag(flag, true);
        }
        else GameStatsManager.Instance.SetFlag(GungeonFlags.LOST_ADVENTURER_RESCUED_FROM_CELL, true);
    }
}
public enum PlayableCharacters { Pilot }
public enum ChallengeModeType { None }
public enum CustomSynergyType { COIN_KING_OF_HEARTS }
public class Bloodthirst : MonoBehaviour { }
public class StatModifier
{
    public enum ModifyMethod { Additive }
    public PlayerStats.StatType statToBoost; public ModifyMethod modifyType; public float amount; public bool ignoredForSaveData;
    public bool isMeatBunBuff;
}
public class PlayerStats { public enum StatType { Damage } public void ToNextLevel() { } }
public class HealthHaver { public bool IsDead; public float Armor; public float GetCurrentHealth() { return 3; } public float GetMaxHealth() { return 3; } }
public class Consumables { public int KeyBullets, Currency, ResourcefulRatKeys; public bool InfiniteKeys; }
public class GunInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public partial class PlayerController : BraveBehaviour
{
    public Transform GunPivot;
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public GunInventory inventory = new GunInventory(); public HealthHaver healthHaver = new HealthHaver();
    public Consumables carriedConsumables = new Consumables(); public PlayerStats stats = new PlayerStats();
    public Gun CurrentGun; public PlayerItem CurrentItem; public PlayableCharacters characterIdentity;
    public bool IsGhost, HealthAndArmorSwapped, AcceptingAnyInput = true;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun, HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks, DeathsThisRun;
    public RoomHandler CurrentRoom { get { return transform.position.GetAbsoluteRoom(); } }
    public Vector2 CenterPosition { get { return transform.position; } }
    private object m_currentRoom, m_lastInteractionTarget;
    private readonly List<int> m_bellygeonDepressedTiles = new List<int>();
    private readonly List<float> m_bellygeonDepressedTileTimers = new List<float>();
    public void BloopItemAboveHead(tk2dBaseSprite sprite, string text) { FixtureWorld.bloops++; }
    public void RemovePassiveItem(int id) { }
    public bool HasActiveBonusSynergy(CustomSynergyType type) { return false; }
    public void WarpToPoint(Vector2 position, bool first, bool second) { transform.position = position; }
}
public static class SaveManager { public enum SaveSlot { A, B, C, D } public static SaveSlot CurrentSaveSlot; }
public static class ArkController { public static bool IsResettingPlayers; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private CompatPickupWireMap pickupWireMap = BuildFixturePickupMap();

        private static CompatPickupWireMap BuildFixturePickupMap()
        {
            var stock = new List<PickupObject>(new PickupObject[CompatPickupWireMap.FirstExternal]);
            for (int id = 0; id < stock.Count; id++) stock[id] = new PickupObject { PickupObjectId = id };
            var installed = CompatPickupWireMap.Build(stock, new CompatPickupCatalog());
            for (int id = 0; id < stock.Count; id++) if (installed.ToWirePickupId(id) < 0) stock[id] = null;
            foreach (KeyValuePair<int, PickupObject> item in PickupObjectDatabase.items) stock[item.Key] = item.Value;
            return CompatPickupWireMap.Build(stock, new CompatPickupCatalog());
        }
        private bool clientRecoveryDirty;
        private static readonly Dictionary<Gun, object> NativeEnemyGuns = new Dictionary<Gun, object>();
        private void RecordClientSecretRoomSpawn(Vector2 position, int id) { throw new NotSupportedException("Secret-room spawns are outside the jail fixture."); }
        private void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 position, int id, PickupObject exclude) { throw new NotSupportedException("Secret-room cleanup is outside the jail fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3, PersonalLootTemplateCapacity = 256, PeerTimeout = 10;
        private const int PacketSize = 24, PickupHeaderSize = 40, PickupSpawnLength = 71, VitalsRecordSize = 8, WorldEnvelopeSize = 24;
        private const byte MsgPickupAck = 85, MsgPickupClaim = 82, MsgPickupReject = 87, MsgPickupRemove = 83, MsgPickupSpawn = 81, ProtocolRevision = 255, RecoveryKindNpcHost = 4;
        private const uint Magic = 1234;
        private const byte MsgWorldEnvelope = 200, MsgPickupDrop = 80;
        private const ushort NpcHostJournalFormat = 2;
        private bool sessionStarted = true, IsClient, hosting = true, applyingPickupGrant, spawningSharedPickup;
        private bool ClientRecoveryBlocked, CheckpointLocalBlocked, localDowned, localCloneWaiting, settlementPending, settlementFinalized;
        private bool clientJournalRestoreActive, clientRecoveryInventoryPrepared, incomeBaselineInstalled, incomeWalletRestored;
        private object clientInventoryPreparation;
        private int myFloor = 4, hostFloorCounter = 4, nextPickupNetId = 1, nextDropId = 1;
        private byte mySlot = 1;
        private Guid participantId = Guid.NewGuid(), fixtureHost = Guid.NewGuid(), wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid();
        private Guid incomeBaselineId, incomeBranchAuthority;
        private uint sessionEpoch = 3, nextHitSequence, activeItemUseOrdinal, activeItemRestoredOrdinal;
        private bool HasManualPeer { get { return true; } }
        private int activeItemUseSent, activeItemUseInvalid, activeItemStrikeSuppressed;
        private string activeItemUseLast;
        private int manualPeer;
        private int fixtureClaims, fixtureSpread, fixturePublished;
        private readonly List<int> fixtureAcks = new List<int>();
        private static readonly ManualResetEvent allowRecoveryWrite = new ManualResetEvent(true);
        private static readonly RecoveryFileWriter recoveryFileWriter = new RecoveryFileWriter(WriteFixtureRecoveryFile);
        private readonly Dictionary<string, byte[]> failedClientRecoveryWrites = new Dictionary<string, byte[]>();
        private string clientRecoveryPath, recoveryError = "";
        private byte[] lastClientJournalBytes, writingClientJournalBytes;
        private ClientRecoveryJournal availableClientJournal, writingClientJournal;
        private RecoveryFileWriter.Write clientRecoveryWrite;
        private long clientRecoveryWrites, walletPersistAfterLocalChange;
        private float clientRecoveryTimer, sinceLastRx;
        private bool clientRecoveryReloadRequired, recoveryRuntimeEnabled = true;
        private bool applyingRecovery, clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering;
        private object currentFloorDescriptor = new object(), clientLoadingFloor;
        private int lastFollowedFloor { get { return myFloor; } }
        private readonly List<byte[]> sentWorldPackets = new List<byte[]>();
        private readonly Guid[] slots = { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.Empty };
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly List<PersonalLootTemplate> personalLootTemplates = new List<PersonalLootTemplate>();
        private int personalLootTemplateDrops, personalWorldLootCreated, personalBossLootCreated, personalLootBackfilled;
        private int pickupUnregisterIndexed, pickupUnregisterEntriesAvoided;
        private int pickupUnregisterFallbacks, pickupUnregisterEntriesScanned;
        private sealed class Peer
        {
            public bool hasPos = true; public int floor = 4; public Vector3 netPos; public float lastPacketTime, lastRx;
            public int assignedSlot = 1; public Guid participantId;
        }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, object> sellPickupPresentations = new Dictionary<int, object>();
        private readonly Dictionary<int, object> sellPickupRemovals = new Dictionary<int, object>();
        private readonly Dictionary<int, byte[]> pendingPickupSpawns = new Dictionary<int, byte[]>();
        private readonly HashSet<int> pickupDefinitionsLogged = new HashSet<int>(), publishedPickupIds = new HashSet<int>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private sealed class PlayerVitals { public byte flags; public Vector2 hitboxOffset; public uint sequence = 1; public int deaths; public float health, maximum, armor; public string equipText = ""; }
        private PlayerVitals localVitals = new PlayerVitals();
        private sealed class NpcContribution { }
        private sealed class WalletApplication
        {
            public Guid BranchId = Guid.NewGuid(), PendingBaselineId;
            public ulong InMemoryAppliedCommit; public long InMemoryAppliedEarned; public uint WalletRevision;
        }
        private readonly WalletApplication wallet = new WalletApplication();
        private WalletApplication LocalWallet() { return wallet; }
        private sealed class RainbowLootGroup { public readonly HashSet<Guid> selectedOwners = new HashSet<Guid>(); }
        private bool PedestalClaimInReach(int slot, NetPickup entry) { throw new NotSupportedException(); }
        private bool TryPersonalPedestalPosition(PersonalLootTemplate template, out Vector2 position) { position = template.position; return true; }
        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner, byte variant, RewardPedestal pedestal) { throw new NotSupportedException(); }
        private void RetirePedestalView(NetPickup entry) { throw new NotSupportedException(); }
        private static void DetachPickupInteraction(PickupObject pickup) { }
        private string ParticipantSlots() { return "fixture slots"; }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? fixtureHost : slots[slot]; }
        private PickupState RollPersonalRewardState(PickupState state, int slot, string token)
        { if (state.kind != 4) throw new NotSupportedException(); return state; }
        private void PublishPickupDefinition(NetPickup entry) { fixturePublished++; }
        private void CommitNpcRewardPickup(PickupObject pickup) { }
        private void CommitRainbowChoice(NetPickup entry) { }
        private void SendPickupOutcomePacket(byte[] packet, Peer peer) { }
        private void BroadcastRunPacket(byte[] packet) { }
        private void SendWorldPacket(byte[] packet, int peer)
        { sentWorldPackets.Add(packet); if (packet[4] == MsgPickupClaim) fixtureClaims++; }
        private static int ActiveItemWireId(int item) { return item; }
        private void TracePedestalClaim(int slot, NetPickup entry, string phase) { }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] identity = new byte[16]; Array.Copy(packet, offset, identity, 0, 16); return new Guid(identity); }
        private void ShowPublishedPickup(NetPickup entry) { entry.owner = Guid.Empty; }
        private bool DeferSellPickupRemoval(int id, byte[] packet) { return false; }
        private void RemovePendingRetract(int id) { }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool result) { return result; }
        private sealed class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
        private static NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
        private bool CanUseLocalNpc(PlayerController player)
        { throw new NotSupportedException("Personal NPC rewards are outside the jail fixture"); }
        private void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted) { }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { }
        private static void ResetCoinPickupLatch(CurrencyPickup pickup) { }
        private bool TryAcquireSharedEquipment(PickupState state, PickupObject pickup, PlayerController player) { throw new NotSupportedException(); }
        private void ApplyPickupState(PickupObject pickup, PickupState state, bool inventory) { if (state.kind != 4) throw new NotSupportedException(); }
        private void DestroyGroundPickup(PickupObject pickup, string reason = "fixture") { if (pickup) UnityEngine.Object.Destroy(pickup.gameObject); }
        private void ApplySpreadAmmoToTeammate(PickupState state, int slot) { if (state.uses == 2) fixtureSpread++; }
        private bool LocalVitalsReady() { return true; }
        private void SendRunPacket(byte[] packet, int peer)
        {
            int id = BitConverter.ToInt32(packet, 8);
            ClientRecoveryJournal saved = ReadSavedJournal();
            if (packet[4] != MsgPickupAck || peer != manualPeer || saved == null || !saved.grants.Contains(id))
                throw new InvalidOperationException("Pickup ACK does not match a durable grant.");
            fixtureAcks.Add(id);
        }
        private readonly List<string> recoveryLogs = new List<string>();
        private void LogBoth(string text) { recoveryLogs.Add(text); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void AssertNpcTradeInventoryCapture() { }
        private static int CaptureRecoveryChallengeMode() { return 0; }
        private static byte CaptureNpcOxItems(PlayerController player) { return 0; }
        private static void RestoreNpcOxItems(ClientJournalRestore restore) { }
        private sealed class NpcOxProgress { }
        private static class NpcOxSourceWire
        {
            public static bool Valid(NpcOxProgress progress) { throw new NotSupportedException("Ox source state is outside this fixture"); }
        }
        private NpcOxProgress CaptureNpcOxProgress() { return null; }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        { if (progress != null) throw new NotSupportedException("Ox source state is outside this fixture"); }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader) { return null; }
        private void RestoreNpcOxSources(ClientJournalRestore restore) { }
        private sealed class NpcGunslingTask { }
        private static List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        { return new List<NpcGunslingTask>(); }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks, RecoveryPickupRefs refs = null)
        {
            if (tasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the jail fixture.");
            writer.Write(0x47534b31); writer.Write(0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs = null)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcGunslingTask>();
            if (reader.ReadInt32() != 0x47534b31) throw new InvalidDataException("Unexpected Gunsling section.");
            if (reader.ReadInt32() != 0) throw new NotSupportedException("Gunsling tasks are outside the jail fixture.");
            return new List<NpcGunslingTask>();
        }
        private static void RestoreNpcGunslingTasks(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling tasks are outside the jail fixture.");
        }
        private static void CleanupNpcGunslingRestore(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling task cleanup is outside the jail fixture.");
        }
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private void TickTeleporterJournalPosition()
        { if (pendingTeleporterJournalPosition != null) throw new NotSupportedException("No teleporter position in jail fixture"); }
        private static void ValidateNpcContributionJournal(ClientRecoveryJournal journal)
        { if (journal.npcContributions.Count != 0) throw new NotSupportedException(); }
        private static bool ParseConnectTarget(string text, int port, out System.Net.IPEndPoint endpoint)
        { endpoint = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, port); return true; }
        private static class SteamJoinTargets { public static bool IsSteamPeerAddress(string text) { return false; } }
        private static bool IsCompletePacket(byte[] bytes) { throw new NotSupportedException("No escrow in jail fixture"); }
        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery saved, RecoveryPickupRefs refs)
        { WriteNpcShopRecovery(writer, saved); }
        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader, RecoveryPickupRefs refs)
        { return ReadNpcShopRecovery(reader); }
        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> games, RecoveryPickupRefs refs)
        { WriteNpcWinchesterGames(writer, games); }
        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory, RecoveryPickupRefs refs)
        { return ReadNpcWinchesterGames(reader, inventory); }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> entries, RecoveryPickupRefs refs = null)
        { RequireRecovery(entries.Count == 0, "fixture contributions must be empty"); writer.Write((ushort)0); }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader, RecoveryPickupRefs refs = null)
        { RequireRecovery(reader.ReadUInt16() == 0, "fixture contributions must be empty"); return new List<NpcContribution>(); }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return new List<NpcContribution>(); }
        private byte[] CaptureLocalNpcTrades() { return NpcTradeCodec.Empty(); }
        private string ConnectionText(int peer) { return "127.0.0.1:7777"; }
        private static void WriteVitalsRecord(byte[] record, int offset, byte slot, PlayerVitals vitals, string equipment = null)
        {
            Array.Copy(BitConverter.GetBytes(vitals.deaths), 0, record, offset, 4);
        }
        private static PlayerVitals ReadVitalsRecord(byte[] record, int offset)
        { return new PlayerVitals { deaths = BitConverter.ToInt32(record, 0) }; }
        private bool CanCreateEnemyDummies() { return true; }
        private bool QuarantineInvalidEscrows() { return false; }
        private static void WriteFixtureRecoveryFile(string path, byte kind, byte[] payload)
        {
            if (!allowRecoveryWrite.WaitOne(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Fixture did not release the recovery writer.");
            WriteRecoveryFileCore(path, kind, payload);
        }
        private ClientRecoveryJournal ReadSavedJournal()
        {
            return DecodeClientJournal(ReadRecoveryFile(clientRecoveryPath, 2));
        }
        private void CompleteScheduledRecovery()
        {
            TickClientRecoveryPersistence(RecoveryPersistSeconds);
            CompleteClientRecoveryWrite(true);
        }
        private sealed class ClientJournalRestore
        {
            public PlayerController player;
            public ClientRecoveryJournal snapshot, journal;
            public int floor; public bool started, completed, failed;
            public bool positionPending;
            public Vector2 positionBeforeRoomReplay;
            public readonly List<GameObject> created = new List<GameObject>();
            public readonly Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
            public object contributions, trades;
            public WalletApplication wallet = new WalletApplication(), walletAfter = new WalletApplication();
            public PlayerVitals vitals = new PlayerVitals();
        }
        private const int ClientJournalRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        { return new ClientJournalRestore { player = player, journal = journal, snapshot = DecodeClientJournal(EncodeClientJournal(journal)), floor = myFloor }; }
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player) { }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory, GunSoulRecovery gunSoul = null)
        { RequireEmptyGunSoul(gunSoul); }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore) { }
        private void StageClientRecoveryDrops(ClientJournalRestore restore) { }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return restore.floor == myFloor; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { return myFloor > restore.floor; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { restore.floor = myFloor; }
        private void InstallNpcContributionRecords(object records) { }
        private void InstallLocalNpcTrades(object records) { }
        private static void InstallRecoveryWallet(WalletApplication target, WalletApplication after) { }

        private static int cases, checks, failures, infrastructure;
        private static string currentCase;
        private static bool schemaOnly;
        private static void Check(bool condition, string detail)
        {
            checks++; if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + currentCase + ": " + detail);
        }
        private static void Run(string name, Action body)
        {
            if (schemaOnly && name != "old-journal" && name != "current-journal-roundtrip" && name != "journal-format-boundary") return;
            cases++; currentCase = name;
            try { body(); }
            catch (Exception error) { infrastructure++; Console.WriteLine("INFRA " + name + ": " + error); }
        }
        private static EtgMultiplayerPlugin Fresh(bool client)
        {
            FixtureWorld.Reset();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); Instance = plugin;
            plugin.IsClient = client; plugin.hosting = !client;
            plugin.clientRecoveryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "client-" + plugin.participantId.ToString("N") + ".bin");
            if (client) plugin.slots[1] = plugin.participantId;
            else { plugin.fixtureHost = plugin.participantId; plugin.slots[0] = plugin.participantId; }
            return plugin;
        }
        private PickupState KeyState()
        { return CapturePickupState(PickupObjectDatabase.GetById(392)); }
        private ClientRecoveryJournal Journal()
        { return DecodeClientJournal(EncodeClientJournal(CaptureClientJournal())); }
        private void FinishGrant(int id, PickupState state)
        {
            byte[] packet = BuildPickupMessage(MsgPickupRemove, id, state, Vector2.zero, participantId, mySlot);
            HandlePickupRemove(packet);
            TickPickupOutcome();
        }
        private void TickPickupOutcome()
        {
            Time.unscaledTime += PickupRetryInterval;
            DrainDeferredPickupOutcomes(1);
        }
        private static void InvokeUpdate(NPCCellKeyItem key)
        { typeof(NPCCellKeyItem).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(key, null); }

        public static int Main(string[] args)
        {
            try { return args.Length == 1 && args[0].StartsWith("--ordinal-", StringComparison.Ordinal) ? RunOrdinalCrash(args[0]) : RunTests(args); }
            finally { recoveryFileWriter.Stop(); allowRecoveryWrite.Close(); }
        }

        private static int RunOrdinalCrash(string stage)
        {
            Run("ordinal-crash", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                plugin.participantId = new Guid("3544dd22-7dc4-4752-bdb8-76e678892104");
                plugin.fixtureHost = new Guid("3db7ce3a-d37d-4dd4-b1e1-cf18bb9d7497");
                plugin.clientRecoveryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ordinal-crash.bin");
                var item = new PlayerItem { PickupObjectId = 450 };
                if (stage == "--ordinal-before-replace")
                {
                    plugin.SubmitActiveProfile(item, 1, Vector2.zero, true, 0);
                    Check(plugin.sentWorldPackets.Count == 0, "first activation waits for durable reservation");
                    plugin.CompleteScheduledRecovery();
                    plugin.SendActiveItemRequest(plugin.activeItemPending[0]);
                    Check(plugin.clientRecoveryWrites == 1 && plugin.sentWorldPackets.Count == 1
                        && BitConverter.ToUInt32(plugin.sentWorldPackets[0], 12) == 1u, "first durable block releases actual request bytes");
                    plugin.CompleteScheduledRecovery();
                    Check(plugin.clientRecoveryWrites == 1, "steady ordinal use does not rewrite unchanged inventory");
                    uint reserved = plugin.ReadSavedJournal().activeItemUseOrdinal;
                    for (uint expected = 2; expected <= reserved; expected++)
                    {
                        plugin.SubmitActiveProfile(item, 1, Vector2.zero, true, 0);
                        if (BitConverter.ToUInt32(plugin.sentWorldPackets[plugin.sentWorldPackets.Count - 1], 12) != expected)
                            throw new InvalidOperationException("Nonmonotonic request bytes.");
                    }
                    plugin.SubmitActiveProfile(item, 1, Vector2.zero, true, 0);
                    allowRecoveryWrite.Reset();
                    plugin.TickClientRecoveryPersistence(RecoveryPersistSeconds);
                    Check(reserved == 129u && plugin.sentWorldPackets.Count == reserved && plugin.clientRecoveryWrite != null
                        && plugin.ReadSavedJournal().activeItemUseOrdinal == reserved, "queued refill cannot send ordinal 130 before file replacement");
                }
                else
                {
                    plugin.availableClientJournal = plugin.ReadSavedJournal();
                    uint persisted = plugin.availableClientJournal.activeItemUseOrdinal;
                    plugin.RestoreActiveItemOrdinal(persisted);
                    uint next = plugin.SubmitActiveProfile(item, 1, Vector2.zero, true, 0);
                    Check(next == persisted + 1u && plugin.sentWorldPackets.Count == 0, "cold resume skips the full persisted range and waits for a refill");
                    if (stage == "--ordinal-after-replace")
                    {
                        Check(persisted == 129u, "hard kill before replace leaves last durable floor at 129");
                        allowRecoveryWrite.Reset();
                        plugin.TickClientRecoveryPersistence(RecoveryPersistSeconds);
                        allowRecoveryWrite.Set();
                        recoveryFileWriter.Wait(plugin.clientRecoveryWrite);
                        plugin.SendActiveItemRequest(plugin.activeItemPending[0]);
                        Check(plugin.ReadSavedJournal().activeItemUseOrdinal == 258u && plugin.sentWorldPackets.Count == 0,
                            "file replacement alone does not release sends before main-thread completion");
                    }
                    else
                    {
                        Check(persisted == 258u, "hard kill after replace still skips the unpublished range");
                        plugin.CompleteScheduledRecovery();
                        plugin.SendActiveItemRequest(plugin.activeItemPending[0]);
                        Check(plugin.sentWorldPackets.Count == 1 && BitConverter.ToUInt32(plugin.sentWorldPackets[0], 12) == 259u,
                            "new durable future range sends a non-reused ordinal");
                        plugin.sessionEpoch++;
                        plugin.SubmitActiveProfile(item, 1, Vector2.zero, true, 0);
                        Check(plugin.sentWorldPackets.Count == 1, "a new epoch cannot send from an old journal reservation");
                    }
                }
            });
            Console.WriteLine("NPC-JAIL cases=" + cases + " checks=" + checks + " failures=" + failures + " infrastructure=" + infrastructure);
            if (failures != 0 || infrastructure != 0 || stage == "--ordinal-verify")
                return infrastructure != 0 ? 2 : failures == 0 ? 0 : 1;
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, stage + ".ready"), "ready");
            Thread.Sleep(Timeout.Infinite);
            return 2;
        }

        private static int RunTests(string[] args)
        {
            schemaOnly = Array.IndexOf(args, "--schema") >= 0;
            if (!schemaOnly)
            {
                Harmony harmony = new Harmony("etgm.fixture.npc-jail");
                Fresh(false).InstallNpcJailKeyHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(NPCCellKeyItem), "Pickup"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EquipmentPickupPrefix"));
            }
            Run("auto-before-sweep", delegate {
                EtgMultiplayerPlugin plugin = Fresh(false);
                NPCCellKeyItem key = FixtureWorld.Key(new Vector2(100, 0), true);
                FixtureWorld.StartFrame(); InvokeUpdate(key);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Contains(key), "host receives native key");
                Check(plugin.personalLootTemplates.Count == 1 && plugin.netPickupsById.Count == 2, "one original distributes personal copies before sweep");
                Check(FixtureWorld.encounters == 1 && plugin.pickupOutcomes.Count == 1, "one native pickup and one outcome");
                InvokeUpdate(key);
                Check(FixtureWorld.encounters == 1, "native picked latch stops repeated update");
                plugin.slots[3] = Guid.NewGuid(); plugin.BackfillPersonalLootForLateJoins(); plugin.BackfillPersonalLootForLateJoins();
                Check(plugin.netPickupsById.Count == 3, "late participant materialized once");
            });
            Run("client-local-source", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                NPCCellKeyItem key = FixtureWorld.Key(new Vector2(100, 0), true);
                InvokeUpdate(key);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && plugin.personalLootTemplates.Count == 0,
                    "unowned native client source cannot grant or distribute");
            });
            Run("ordinal-write-failure", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                string usablePath = plugin.clientRecoveryPath;
                string invalidParent = usablePath + ".file";
                File.WriteAllText(invalidParent, "not a directory");
                plugin.clientRecoveryPath = Path.Combine(invalidParent, "client.bin");
                var item = new PlayerItem { PickupObjectId = 450 };
                plugin.SubmitActiveProfile(item, 1, Vector2.zero, true, 0);
                PendingActiveItemRequest pending = plugin.activeItemPending[0];
                plugin.CompleteScheduledRecovery();
                Check(pending.waitingForOrdinal && pending.attempts == 0
                    && pending.nextAttemptAt == Time.unscaledTime + 1f && plugin.sentWorldPackets.Count == 0,
                    "failed persistence never sends an unreserved request or consumes an attempt");
                Check(plugin.recoveryError.StartsWith("Cannot save client state:", StringComparison.Ordinal)
                    && plugin.recoveryLogs.Exists(message => message.StartsWith("Recovery: Cannot save client state:", StringComparison.Ordinal)),
                    "real writer failure is reported through the recovery notice and log");
                plugin.TickClientRecoveryPersistence(RecoveryPersistSeconds - 0.25f);
                Check(plugin.clientRecoveryWrite == null, "disk write retries are paced by the existing persistence cadence");
                File.Delete(invalidParent);
                plugin.TickClientRecoveryPersistence(0.25f);
                plugin.CompleteClientRecoveryWrite(true);
                Time.unscaledTime = pending.nextAttemptAt;
                plugin.SendActiveItemRequest(pending);
                Check(plugin.clientRecoveryWrites == 1 && plugin.recoveryError == "" && plugin.sentWorldPackets.Count == 1
                    && BitConverter.ToUInt32(plugin.sentWorldPackets[0], 12) == 1u,
                    "same request sends after the normal disk retry succeeds");
            });
            Run("reach", delegate {
                EtgMultiplayerPlugin plugin = Fresh(false);
                NetPickup entry = new NetPickup { pickup = FixtureWorld.Key(new Vector2(100, 0), true) };
                Peer remote = new Peer { netPos = Vector3.zero }; plugin.remotePlayers.Add(1, remote);
                Check(plugin.ClaimIsInReach(1, entry), "owner outside source room can auto-claim");
                remote.netPos = new Vector3(80, 0, 0);
                Check(!plugin.ClaimIsInReach(1, entry), "same-room distant key cannot auto-claim without a source move");
                remote.netPos = new Vector3(99, 0, 0);
                Check(plugin.ClaimIsInReach(1, entry), "nearby collision claim accepted");
                remote.floor = 3;
                Check(!plugin.ClaimIsInReach(1, entry), "old floor rejected");
                remote.floor = 4; remote.netPos = Vector3.zero;
                KeyBulletPickup ratKey = FixtureWorld.Root(new Vector2(100, 0)).AddComponent<KeyBulletPickup>();
                ratKey.IsRatKey = true;
                NetPickup ratEntry = new NetPickup { pickup = ratKey, owner = plugin.slots[1] };
                Check(plugin.ClaimIsInReach(1, ratEntry), "owned rat key allows cross-room auto-claim");
                remote.netPos = new Vector3(80, 0, 0);
                Check(!plugin.ClaimIsInReach(1, ratEntry), "owned rat key still rejects same-room distant claim");
                remote.netPos = Vector3.zero;
                ratEntry.owner = Guid.Empty;
                Check(!plugin.ClaimIsInReach(1, ratEntry), "unowned rat key rejects cross-room claim");
                ratEntry.owner = Guid.NewGuid();
                Check(!plugin.ClaimIsInReach(1, ratEntry), "foreign-owned rat key rejects cross-room claim");
                ratEntry.owner = plugin.slots[1];
                ratKey.IsRatKey = false;
                Check(!plugin.ClaimIsInReach(1, ratEntry), "non-rat key rejects cross-room claim");
            });
            Run("native-grant", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); PlayerController player = GameManager.Instance.PrimaryPlayer;
                PickupState state = plugin.KeyState(); byte[] bytes = EncodePickupState(state);
                state = DecodePickupState(bytes, 0, bytes.Length);
                Check(state.kind == 4 && (int)state.extra[0] == 4 && state.uses == 0, "kind4 codec retains source floor without ammo semantics");
                plugin.FinishGrant(20, state); FixtureWorld.StartFrame();
                Check(player.additionalItems.Count == 1 && FixtureWorld.encounters == 1, "no-debris grant uses native Acquire exactly once");
                Check(FixtureWorld.objects.FindAll(root => root.GetComponent<NPCCellKeyItem>() != null).Count == 2,
                    "forceExtant prevents hidden prefab clone");
                Check(!player.additionalItems[0].renderer.enabled && !player.additionalItems[0].sprite.outlined && Minimap.Instance.icons.Count == 0,
                    "delayed Start cannot re-add held icon or outline");
                Check(plugin.clientRecoveryDirty && plugin.fixtureAcks.Count == 0 && !File.Exists(plugin.clientRecoveryPath),
                    "grant does not acknowledge before starting a durable write");
                allowRecoveryWrite.Reset();
                try
                {
                    plugin.TickClientRecoveryPersistence(RecoveryPersistSeconds);
                    plugin.FinishGrant(20, state);
                    Check(plugin.clientRecoveryWrite != null && !plugin.CompleteClientRecoveryWrite(false)
                        && plugin.fixtureAcks.Count == 0 && !File.Exists(plugin.clientRecoveryPath)
                        && plugin.pickupOutcomes.ContainsKey(20) && FixtureWorld.encounters == 1,
                        "duplicate while the writer is blocked retains the outcome without pickup or acknowledgement");
                }
                finally { allowRecoveryWrite.Set(); }
                bool durable = plugin.CompleteClientRecoveryWrite(true);
                bool retainedGrant = plugin.completedPickupGrants.Contains(20);
#if NPC_JAIL_PICKUP_CAPACITY
                retainedGrant &= !plugin.pickupOutcomes.ContainsKey(20);
#endif
                Check(durable && plugin.clientRecoveryWrites == 1 && plugin.fixtureAcks.Count == 1
                    && plugin.fixtureAcks[0] == 20 && plugin.fixtureSpread == 0 && retainedGrant,
                    "grant persisted before acknowledgement");
                plugin.FinishGrant(20, state);
#if !NPC_JAIL_PICKUP_CAPACITY
                plugin.CompleteScheduledRecovery();
#endif
                Check(player.additionalItems.Count == 1 && FixtureWorld.encounters == 1 && plugin.clientRecoveryWrites == 1
                    && plugin.fixtureAcks.Count == 2 && plugin.fixtureAcks[1] == 20,
                    "duplicate terminal packet only reacknowledges");
            });
            Run("claim-owner", delegate {
                EtgMultiplayerPlugin plugin = Fresh(false);
                Guid owner = plugin.slots[1];
                NetPickup entry = plugin.CreateOwnedSharedPickup(100, plugin.KeyState(), new Vector2(100, 0), owner);
                Peer peer = new Peer { participantId = Guid.NewGuid(), assignedSlot = 1 };
                plugin.peers.Add(7, peer); plugin.remotePlayers.Add(1, peer);
                byte[] claim = BuildPickupControl(MsgPickupClaim, 100);
                Array.Copy(BitConverter.GetBytes(30f), 0, claim, 12, 4);
                plugin.HandlePickupClaim(claim, 7);
                Check(plugin.netPickupsById.ContainsKey(100) && entry.pickup.transform.position.x == 100,
                    "foreign claimant cannot move or consume personal key");
                peer.participantId = owner;
                Array.Copy(BitConverter.GetBytes(100f), 0, claim, 12, 4);
                plugin.HandlePickupClaim(claim, 7); plugin.HandlePickupClaim(claim, 7);
                Check(plugin.pickupOutcomes.Count == 1 && plugin.pickupOutcomes[100].winner == owner,
                    "authorized distant claim commits one owner result");
            });
            Run("destroying-key", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); NPCCellKeyItem key = FixtureWorld.Key(Vector2.zero, true);
                key.IsBeingDestroyed = true;
                Check(!plugin.TryAcquireWorldConsumable(plugin.KeyState(), key, GameManager.Instance.PrimaryPlayer), "native no-op is not a completed grant");
                plugin.IsClient = false;
                plugin.RegisterPersonalWorldLoot(key, plugin.KeyState(), false);
                Check(plugin.personalLootTemplates.Count == 0, "pitfall corpse cannot become a second personal source");
            });
            Run("pitfall-owner", delegate {
                EtgMultiplayerPlugin plugin = Fresh(false);
                NPCCellKeyItem key = FixtureWorld.Key(new Vector2(100, 0), true);
                plugin.RegisterPersonalWorldLoot(key, plugin.KeyState(), false);
                NetPickup original = plugin.netPickupsByObject[key.GetInstanceID()];
                int count = plugin.netPickupsById.Count; Guid owner = original.owner;
                original.debris.Fall();
                NetPickup replacement = plugin.netPickupsById[original.netId];
                Check(replacement.pickup != key && replacement.owner == owner && replacement.netId == original.netId,
                    "native respawn preserves personal identity");
                Check(plugin.personalLootTemplates.Count == 1 && plugin.netPickupsById.Count == count,
                    "pitfall does not mint another participant batch");
                replacement.pickup.Pickup(GameManager.Instance.PrimaryPlayer);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Contains(replacement.pickup), "replacement remains acquirable");
            });
            Run("old-floor-outcome", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); PickupState state = plugin.KeyState(); plugin.myFloor = 5;
                plugin.FinishGrant(30, state);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && plugin.completedPickupGrants.Contains(30), "old floor outcome completes without key installation");
                plugin.CompleteScheduledRecovery();
                Check(plugin.fixtureAcks.Count == 1 && plugin.fixtureAcks[0] == 30, "expired outcome still acknowledged");
                plugin.myFloor = 3; plugin.FinishGrant(31, state);
                Check(!plugin.completedPickupGrants.Contains(31), "future floor waits instead of losing grant");
                plugin.myFloor = 4; plugin.TickPickupOutcome();
                Check(plugin.completedPickupGrants.Contains(31) && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 1,
                    "retained future outcome grants after matching floor becomes ready");
            });
            Run("client-pitfall-snapshot", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                NetPickup entry = plugin.CreateOwnedSharedPickup(105, plugin.KeyState(), new Vector2(100, 0), plugin.participantId);
                entry.debris.Fall(); NetPickup replacement = plugin.netPickupsById[105];
                plugin.HandlePickupSpawn(BuildPickupMessage(MsgPickupSpawn, 105, entry.state, new Vector2(100, 0), plugin.participantId, 1));
                Check(replacement.position.x == 0 && replacement.pickup.transform.position.x == 0,
                    "old host position does not undo client native pit return");
            });
            Run("claim-source-position", delegate {
                EtgMultiplayerPlugin host = Fresh(false);
                Guid owner = host.slots[1];
                NetPickup hostEntry = host.CreateOwnedSharedPickup(106, host.KeyState(), new Vector2(100, 0), owner);
                Peer remote = new Peer { participantId = owner, netPos = new Vector3(80, 17, 0) };
                host.peers.Add(7, remote); host.remotePlayers.Add(1, remote);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, participantId = owner };
                client.slots[1] = owner; Instance = client;
                GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(80, 17, 0);
                NetPickup clientEntry = client.CreateOwnedSharedPickup(106, client.KeyState(), new Vector2(100, 0), owner);
                client.SendPickupClaim(clientEntry);
                Instance = host; host.HandlePickupClaim(client.sentWorldPackets[0], 7);
                Check(!host.pickupOutcomes.ContainsKey(106) && hostEntry.pickup.transform.position.x == 100,
                    "actual claim packet rejects same-room distant unchanged source");
                Instance = client; clientEntry.debris.Fall();
                NetPickup replacement = client.netPickupsById[106];
                Check(hostEntry.pickup.transform.position.x == 100 && replacement.pickup.transform.position.x == 80
                    && replacement.pickup.transform.position.y == 17,
                    "client native pitfall creates real divergence from inactive host copy");
                replacement.pickup.Pickup(GameManager.Instance.PrimaryPlayer);
                byte[] movedClaim = client.sentWorldPackets[client.sentWorldPackets.Count - 1];
                Check(movedClaim.Length == PacketSize && BitConverter.ToSingle(movedClaim, 12) == 80
                    && BitConverter.ToSingle(movedClaim, 16) == 17,
                    "actual SendPickupClaim carries owner replacement source position");
                HealthPickup ordinary = FixtureWorld.Root(new Vector2(65, 17)).AddComponent<HealthPickup>();
                client.SendPickupClaim(new NetPickup { netId = 107, pickup = ordinary });
                byte[] ordinaryClaim = client.sentWorldPackets[client.sentWorldPackets.Count - 1];
                Check(BitConverter.ToSingle(ordinaryClaim, 12) == 0 && BitConverter.ToSingle(ordinaryClaim, 16) == 0,
                    "ordinary pickup claims retain zero position fields");
                Instance = host; host.HandlePickupClaim(movedClaim, 7); host.HandlePickupClaim(movedClaim, 7);
                Check(hostEntry.position.x == 80 && hostEntry.position.y == 17
                    && hostEntry.pickup.transform.position.x == 80 && hostEntry.pickup.transform.position.y == 17,
                    "host updates both source position and hidden object before reach check");
                Check(host.pickupOutcomes.Count == 1 && host.pickupOutcomes[106].winner == owner,
                    "near replacement commits once without an unlimited-distance exception");
                Instance = client; client.HandlePickupRemove(host.pickupOutcomes[106].packet);
                client.TickPickupOutcome();
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Contains(replacement.pickup),
                    "native replacement is acquired through actual owner outcome");
            });
            Run("held-restart", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); plugin.FinishGrant(40, plugin.KeyState());
                plugin.gunSoulCompletedSequence = 37;
                plugin.activeItemUseOrdinal = 79;
                plugin.CompleteScheduledRecovery();
                ClientRecoveryJournal journal = plugin.ReadSavedJournal();
                Check(journal != null && journal.gunSoulWorldSequence == 37 && journal.gunSoul.personalSequence == 0,
                    "journal captures team world sequence independently of personal revival");
                plugin.completedPickupGrants.Clear();
                plugin.activeItemUseOrdinal = 0;
                GameManager.Instance.PrimaryPlayer = FixtureWorld.Player();
                plugin.gunSoulWorldOnlineStartSequence = 91;
                int encounters = FixtureWorld.encounters;
                plugin.RestoreClientJournalTransaction(journal); FixtureWorld.StartFrame();
                Check(plugin.gunSoulWorldOnlineStartSequence == 37,
                    "held key transaction restores the saved team world sequence");
                Check(journal.activeItemUseOrdinal == 207 && plugin.activeItemUseOrdinal == 207,
                    "active item reservation survives file read and inventory commit");
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 1 && FixtureWorld.encounters == encounters,
                    "saved key restored without pickup");
                plugin.RestoreClientJournalTransaction(journal);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 1, "same receipt does not install twice");
                Check(plugin.completedPickupGrants.Contains(40), "grant dedup restored alongside holding");
                plugin.FinishGrant(40, plugin.KeyState());
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 1 && FixtureWorld.encounters == encounters,
                    "replayed host outcome cannot duplicate restored holding");
            });
            Run("consumed-restart", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); plugin.FinishGrant(50, plugin.KeyState());
                plugin.CompleteScheduledRecovery();
                ClientRecoveryJournal saved = plugin.ReadSavedJournal();
                Check(saved != null && saved.grants.Contains(50) && saved.jail != null && saved.jail.held == 1,
                    "initial durable journal contains the granted key");
                InteractableLock jail = FixtureWorld.Jail(new Vector2(4, 0));
                PlayMakerFSM fsm = FixtureWorld.Fsm(new Vector2(5, 0), "Ledge Goblin Dungeon FSM");
                jail.Interact(GameManager.Instance.PrimaryPlayer);
                saved = plugin.ReadSavedJournal();
                Check(saved != null && saved.jail != null && saved.jail.held == 0 && saved.jail.unlocked.Count == 1
                    && plugin.clientRecoveryWrites == 2, "native consumption and unlock saved together");
                fsm.FsmVariables.FindFsmString("currentMode").Value = "modeFirstDungeon";
                fsm.FsmVariables.FindFsmBool("talked").Value = true;
                plugin.CompleteScheduledRecovery();
                ClientRecoveryJournal journal = plugin.ReadSavedJournal();
                plugin.completedPickupGrants.Clear();
                StaticReferenceManager.AllLocks.Clear(); FixtureWorld.near.fsms.Clear();
                UnityEngine.Object.Destroy(fsm.gameObject);
                GameManager.Instance.PrimaryPlayer = FixtureWorld.Player();
                InteractableLock regenerated = FixtureWorld.Jail(new Vector2(4, 0));
                InteractableLock other = FixtureWorld.Jail(new Vector2(8, 0));
                InteractableDoorController door = FixtureWorld.Root(new Vector2(4, 0)).AddComponent<InteractableDoorController>();
                door.WorldLocks = new List<InteractableLock> { regenerated }; door.OpensAutomaticallyOnUnlocked = true;
                PlayMakerFSM regeneratedFsm = FixtureWorld.Fsm(new Vector2(5, 0), "Ledge Goblin Dungeon FSM");
                regeneratedFsm.FsmVariables.FindFsmString("currentMode").Value = "modeSecondDungeon";
                GameStatsManager.Instance = new GameStatsManager(); int events = FixtureWorld.roomEvents;
                plugin.RestoreClientJournalTransaction(journal);
                door.Frame();
                Check(!regenerated.IsLocked && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0, "consumed key stays consumed and same local lock opens");
                Check(other.IsLocked, "different stable lock identity remains locked");
                Check(!door.specRigidbody.enabled, "native door Update opens collider after restored lock");
                Check(FixtureWorld.roomEvents == events && GameStatsManager.Instance.m_flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON)
                    && !GameStatsManager.Instance.m_flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_SECOND_DUNGEON), "recovery does not advance Ledge event again");
                Check(regeneratedFsm.FsmVariables.FindFsmString("currentMode").Value == "modeFirstDungeon"
                    && regeneratedFsm.FsmVariables.FindFsmBool("talked").Value, "NPC mode and conversation state restored");
                plugin.FinishGrant(50, plugin.KeyState());
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0, "replayed consumed grant cannot refill jail key");
            });
            Run("multiple-held-keys", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); plugin.FinishGrant(51, plugin.KeyState()); plugin.FinishGrant(52, plugin.KeyState());
                ClientRecoveryJournal journal = plugin.Journal();
                GameManager.Instance.PrimaryPlayer = FixtureWorld.Player();
                plugin.RestoreClientJournalTransaction(journal);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 2, "held count preserves two independent key grants");
            });
            Run("restore-cleanup", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); plugin.FinishGrant(53, plugin.KeyState());
                ClientRecoveryJournal journal = plugin.Journal();
                GameManager.Instance.PrimaryPlayer = FixtureWorld.Player();
                ClientJournalRestore restore = plugin.CaptureClientJournalRestore(journal, GameManager.Instance.PrimaryPlayer);
                plugin.RestoreNpcJailRecovery(restore); plugin.CleanupClientRecoveryStage(restore);
                Check(restore.created.Count == 1 && !restore.created[0]
                    && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0, "existing failure cleanup retires restored key and holding");
            });
            Run("jail-fsm-selection", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); InteractableLock jail = FixtureWorld.Jail(new Vector2(4, 0)); jail.IsLocked = false;
                PlayMakerFSM jailFsm = FixtureWorld.Fsm(new Vector2(5, 0), "Jail FSM");
                var roomsHost = new GameObject { name = "_Rooms", scene = new UnityEngine.SceneManagement.Scene { handle = 2 } };
                jailFsm.gameObject.scene = roomsHost.scene;
                PlayMakerFSM foreign = FixtureWorld.Fsm(new Vector2(6, 0), "Jail FSM");
                foreign.gameObject.scene = new UnityEngine.SceneManagement.Scene { handle = 3 };
                plugin.CollectNpcJailFsms(GameManager.Instance.Dungeon, true);
                Check(plugin.npcJailFsms.Contains(jailFsm) && !plugin.npcJailFsms.Contains(foreign), "index additional scene but not foreign FSM");
                plugin.TrackNpcJailFsm(foreign);
                Check(!plugin.npcJailFsms.Contains(foreign), "late foreign FSM not admitted");
                jailFsm.FsmVariables.FindFsmBool("hasTalked").Value = true;
                ClientRecoveryJournal journal = plugin.Journal();
                jail.IsLocked = true; jailFsm.enabled = false;
                PlayMakerFSM chooser = jailFsm.gameObject.AddComponent<PlayMakerFSM>(); chooser.FsmName = "Location Check FSM";
                chooser.jailHiddenProp = new GameObject();
                PlayMakerFSM dungeonFsm = jailFsm.gameObject.AddComponent<PlayMakerFSM>(); dungeonFsm.FsmName = "Dungeon FSM";
                plugin.RestoreClientJournalTransaction(journal);
                Check(jailFsm.enabled && !chooser.enabled && !dungeonFsm.enabled, "saved jail FSM wins over regenerated delayed selector");
                Check(chooser.jailSelections == 1, "native selector terminal branch chosen without flag retest");
                Check(!chooser.jailHiddenProp.activeSelf, "audited Vampire jail terminal branch restores hidden prop");
                Check(jailFsm.FsmVariables.FindFsmBool("hasTalked").Value && FixtureWorld.roomEvents == 0,
                    "conversation result restored without rescue event");
            });
            Run("live-unlocked-npc", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); InteractableLock jail = FixtureWorld.Jail(new Vector2(4, 0)); jail.IsLocked = false;
                PlayMakerFSM fsm = FixtureWorld.Fsm(new Vector2(5, 0), "Ledge Goblin Dungeon FSM");
                ClientRecoveryJournal journal = plugin.Journal();
                fsm.FsmVariables.FindFsmString("currentMode").Value = "liveConversation";
                plugin.RestoreClientJournalTransaction(journal);
                Check(fsm.FsmVariables.FindFsmString("currentMode").Value == "liveConversation",
                    "same live unlocked NPC keeps current conversation");
            });
            Run("inactive-jail-lifecycle", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                InteractableLock jail = FixtureWorld.Jail(new Vector2(100, 0)); jail.IsLocked = false;
                GameObject hierarchy = new GameObject();
                PlayMakerFSM ledge = FixtureWorld.Fsm(new Vector2(101, 0), "Ledge Goblin Dungeon FSM");
                ledge.transform.parent = hierarchy.transform;
                ledge.FsmVariables.FindFsmString("currentMode").Value = "modeFirstDungeon";
                ledge.FsmVariables.FindFsmBool("talked").Value = true;
                PlayMakerFSM lost = FixtureWorld.Fsm(new Vector2(102, 0), "Jail FSM"); lost.transform.parent = hierarchy.transform;
                lost.FsmVariables.FindFsmBool("hasTalked").Value = true;
                GameStatsManager.Instance.m_flags.Add(GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON);
                PlayMakerFSM prefab = FixtureWorld.Fsm(new Vector2(101, 0), "Ledge Goblin Dungeon FSM");
                prefab.gameObject.scene = new UnityEngine.SceneManagement.Scene();
                hierarchy.SetActive(false);
                Check(FixtureWorld.far.GetComponentsAbsoluteInRoom<PlayMakerFSM>().Count == 0,
                    "room enumeration excludes inactive hierarchy in fixture");
                ClientRecoveryJournal journal = plugin.Journal();
                Check(journal.jail.npcs.Count == 2 && journal.jail.npcs[0].mode == "modeFirstDungeon",
                    "capture includes inactive scene NPCs and excludes prefab asset");
                UnityEngine.Object.Destroy(ledge.gameObject); UnityEngine.Object.Destroy(lost.gameObject);
                jail.IsLocked = true;
                PlayMakerFSM restored = FixtureWorld.Fsm(new Vector2(101, 0), "Ledge Goblin Dungeon FSM");
                restored.transform.parent = hierarchy.transform; restored.Fsm.Started = false;
                PlayMakerFSM restoredLost = FixtureWorld.Fsm(new Vector2(102, 0), "Jail FSM");
                restoredLost.transform.parent = hierarchy.transform; restoredLost.Fsm.Started = false;
                PlayMakerFSM chooser = restoredLost.gameObject.AddComponent<PlayMakerFSM>(); chooser.FsmName = "Location Check FSM";
                plugin.RestoreClientJournalTransaction(journal);
                Check(!hierarchy.activeSelf && !chooser.enabled && !jail.IsLocked,
                    "restore leaves distant hierarchy inactive and disables delayed chooser");
                ClientRecoveryJournal deferred = plugin.Journal();
                Check(deferred.jail.npcs.Count > 0 && deferred.jail.npcs[0].mode == "modeFirstDungeon",
                    "journal recapture preserves deferred saved mode before first activation");
                hierarchy.SetActive(true); FixtureWorld.StartFrame();
                Check(restored.FsmVariables.FindFsmString("currentMode").Value == "modeFirstDungeon"
                    && restored.FsmVariables.FindFsmBool("talked").Value
                    && restoredLost.FsmVariables.FindFsmBool("hasTalked").Value,
                    "first native Start is followed by saved mode and conversation restoration");
                restored.FsmVariables.FindFsmString("currentMode").Value = "modeDone";
                restored.FsmVariables.FindFsmBool("talked").Value = false;
                restoredLost.FsmVariables.FindFsmBool("hasTalked").Value = false;
                restored.Fsm.SetState("Done here.");
                restoredLost.Fsm.SetState("Small Talk");
                int entries = restored.stateEntries + restoredLost.stateEntries;
                hierarchy.SetActive(false); hierarchy.SetActive(true);
                Check(restored.FsmVariables.FindFsmString("currentMode").Value == "modeDone"
                    && !restored.FsmVariables.FindFsmBool("talked").Value
                    && !restoredLost.FsmVariables.FindFsmBool("hasTalked").Value,
                    "later OnEnable preserves latest conversation instead of replaying original snapshot");
                Check(restored.Fsm.state == "Done here." && restoredLost.Fsm.state == "Small Talk"
                    && restored.stateEntries + restoredLost.stateEntries == entries,
                    "later activation preserves current native states without Idle or action reentry");
                ClientRecoveryJournal latest = plugin.Journal();
                Check(latest.jail.npcs.Count == 2 && latest.jail.npcs[0].mode == "modeDone"
                    && !latest.jail.npcs[0].talked && !latest.jail.npcs[1].hasTalked,
                    "recapture uses actual updated variables after first restoration");
                Check(FixtureWorld.roomEvents == 0 && !GameStatsManager.Instance.m_flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_SECOND_DUNGEON),
                    "inactive lifecycle never replays rescue advancement");
                UnityEngine.Object.Destroy(restored.gameObject);
                hierarchy.SetActive(false); hierarchy.SetActive(true);
                Check(!restored && plugin.Journal().jail.npcs.Count == 1,
                    "destroyed restored NPC is neither reactivated nor recaptured");
            });
            Run("cross-floor-restore", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); plugin.FinishGrant(60, plugin.KeyState()); ClientRecoveryJournal journal = plugin.Journal();
                GameManager.Instance.PrimaryPlayer.ClearPerLevelData(); plugin.myFloor++;
                InteractableLock nextFloor = FixtureWorld.Jail(new Vector2(4, 0));
                plugin.RestoreClientJournalTransaction(journal);
                Check(GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0 && nextFloor.IsLocked,
                    "native floor clear is not undone by older journal");
            });
            Run("synergrace-jail", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                InteractableLock jail = FixtureWorld.Jail(new Vector2(4, 0)); jail.IsLocked = false;
                PlayMakerFSM fsm = FixtureWorld.Fsm(new Vector2(5, 0), "Jail FSM");
                fsm.gameObject.name = "NPC_Synergrace(Clone)";
                fsm.Fsm.GlobalTransitions = new HutongGames.PlayMaker.FsmTransition[0];
                ClientRecoveryJournal untalked = plugin.Journal();
                Check(untalked.jail.npcs.Count == 1 && !untalked.jail.flags.Contains(GungeonFlags.SYNERGRACE_UNLOCKED),
                    "event-free Jail FSM captured without inventing conversation flag");
                GameStatsManager.Instance.SetFlag(GungeonFlags.SYNERGRACE_UNLOCKED, true);
                ClientRecoveryJournal talked = plugin.Journal();
                GameStatsManager.Instance = new GameStatsManager();
                jail.IsLocked = true; fsm.enabled = false;
                PlayMakerFSM chooser = fsm.gameObject.AddComponent<PlayMakerFSM>(); chooser.FsmName = "Location Check FSM";
                PlayMakerFSM dungeon = fsm.gameObject.AddComponent<PlayMakerFSM>(); dungeon.FsmName = "Dungeon FSM";
                plugin.RestoreClientJournalTransaction(talked);
                Check(fsm.enabled && !chooser.enabled && !dungeon.enabled && !jail.IsLocked,
                    "Synergrace keeps saved Jail branch after regeneration");
                Check(GameStatsManager.Instance.m_flags.Contains(GungeonFlags.SYNERGRACE_UNLOCKED)
                    && !GameStatsManager.Instance.m_flags.Contains(GungeonFlags.SYNERGRACE_EVER_PAID)
                    && FixtureWorld.roomEvents == 0, "only real rescue conversation flag restored");
            });
            Run("old-journal", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); ClientRecoveryJournal before = plugin.CaptureClientJournal();
                before.grants.Add(94);
                byte[] legacy = EncodeLegacyClientJournal12(before);
                byte[] framed = PackLegacyRecoveryFile12(2, legacy);
                Check(BitConverter.ToUInt16(framed, 4) == 12 && ClientJournalFormat == 18,
                    "historical encoder produces actual v12 file distinct from current stock v18");
                ClientRecoveryJournal journal = DecodeClientJournal(UnpackRecoveryFile(2, framed));
                Check(journal != null && journal.jail == null && journal.identity == before.identity
                    && journal.nativeSaveSlot == before.nativeSaveSlot && journal.incomeCommit == before.incomeCommit
                    && journal.grants.Contains(94), "v12 without extension retains existing fields and unknown jail state");
                Check(journal.activeItemUseOrdinal == 0, "legacy file has no active item ordinal");
                Check(journal != null && journal.npcTransactions.Length >= 4
                    && NpcTradeCodec.Decode(journal.npcTransactions).Count == 0,
                    "v12 nested empty trade journal passes real codec and owner validation");
                NPCCellKeyItem source = FixtureWorld.Key(new Vector2(10, 0), true);
                plugin.gunSoulWorldOnlineStartSequence = 91;
                plugin.RestoreClientJournalTransaction(journal);
                Check(!journal.gunSoulWorldSequence.HasValue && plugin.gunSoulWorldOnlineStartSequence == 0,
                    "legacy journal resets team world sequence to zero without inferring personal revival");
                Check(source && GameManager.Instance.PrimaryPlayer.additionalItems.Count == 0, "unknown old holding does not clear or invent key sources");
            });
            Run("current-journal-roundtrip", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true);
                Gun equipment = FixtureWorld.Root(Vector2.zero).AddComponent<Gun>();
                equipment.PickupObjectId = 15;
                PickupObjectDatabase.items.Add(equipment.PickupObjectId, equipment);
                plugin.pickupWireMap = BuildFixturePickupMap();
                plugin.localVitals.equipText = "15";
                GameManager.Instance.PrimaryPlayer.AcquirePuzzleItem(FixtureWorld.Key(Vector2.zero, false));
                InteractableLock jail = FixtureWorld.Jail(new Vector2(4, 0)); jail.IsLocked = false;
                PlayMakerFSM fsm = FixtureWorld.Fsm(new Vector2(5, 0), "Ledge Goblin Dungeon FSM");
                fsm.FsmVariables.FindFsmString("currentMode").Value = "modeFirstDungeon";
                fsm.FsmVariables.FindFsmBool("talked").Value = true;
                fsm.FsmVariables.FindFsmBool("hasTalked").Value = true;
                GameStatsManager.Instance.m_flags.Add(GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON);
                ClientRecoveryJournal before = plugin.CaptureClientJournal();
                byte[] payload = EncodeClientJournal(before), framed = PackRecoveryFile(2, payload);
                ClientRecoveryJournal journal = DecodeClientJournal(UnpackRecoveryFile(2, framed));
                Check(BitConverter.ToUInt16(framed, 4) == 18 && journal != null && journal.jail != null,
                    "current encoder writes stock v18 header and roundtrips jail extension without tasks");
                Check(journal != null && journal.npcTransactions.Length >= 4
                    && NpcTradeCodec.Decode(journal.npcTransactions).Count == 0,
                    "current nested empty trade journal passes real codec and owner validation");
                Check(journal != null && journal.jail != null && journal.jail.held == 1
                    && journal.jail.unlocked.Count == 1 && journal.jail.unlocked[0] == before.jail.unlocked[0]
                    && journal.jail.flags.Contains(GungeonFlags.LEDGEGOBLIN_COMPLETED_FIRST_DUNGEON),
                    "current journal retains held count stable lock identity and actual true flag");
                Check(journal != null && journal.jail != null && journal.jail.npcs.Count == 1
                    && journal.jail.npcs[0].mode == "modeFirstDungeon" && journal.jail.npcs[0].talked && journal.jail.npcs[0].hasTalked,
                    "current journal retains saved NPC mode and conversation fields");
                Check(journal != null && journal.vitals.equipText == "15", "current journal roundtrips a nonempty equipment suffix");
                Array.Resize(ref payload, payload.Length - 1);
                byte[] unpacked = UnpackRecoveryFile(2, PackRecoveryFile(2, payload));
                Check(unpacked != null && DecodeClientJournal(unpacked) == null,
                    "partially truncated current journal suffix is rejected after valid file framing");
            });
            Run("journal-format-boundary", delegate {
                EtgMultiplayerPlugin plugin = Fresh(true); ClientRecoveryJournal journal = plugin.CaptureClientJournal();
                byte[] legacy = PackLegacyRecoveryFile12(2, EncodeLegacyClientJournal12(journal));
                byte[] current = PackRecoveryFile(2, EncodeClientJournal(journal));
                byte[] rejected = (byte[])legacy.Clone(); rejected[4] = 11;
                Check(UnpackRecoveryFile(2, rejected) == null, "client v11 remains rejected");
                rejected = (byte[])current.Clone(); rejected[4] = 15;
                Check(UnpackRecoveryFile(2, rejected) == null, "unsupported client v15 remains rejected");
                rejected = (byte[])current.Clone(); rejected[4] = 20;
                Check(UnpackRecoveryFile(2, rejected) == null, "unknown future client format remains rejected");
                foreach (byte kind in new byte[] { 1, 3, RecoveryKindNpcHost })
                {
                    byte[] framed = PackRecoveryFile(kind, new byte[0]);
                    ushort expected = kind == 1 ? HostCheckpointFormat : kind == RecoveryKindNpcHost ? NpcHostJournalFormat : RecoveryFormat;
                    Check(BitConverter.ToUInt16(framed, 4) == expected && UnpackRecoveryFile(kind, framed) != null,
                        "other kind retains its existing framing " + kind);
                    framed[4] = 12; framed[5] = 0;
                    Check(UnpackRecoveryFile(kind, framed) == null, "legacy client v12 admission is not shared with kind " + kind);
                }
                foreach (byte[] framed in new byte[][] { legacy, current })
                {
                    int format = BitConverter.ToUInt16(framed, 4);
                    byte[] damaged = (byte[])framed.Clone(); damaged[damaged.Length - 1] ^= 1;
                    Check(UnpackRecoveryFile(2, damaged) == null, "payload corruption rejected for client v" + format);
                    byte[] truncated = (byte[])framed.Clone(); Array.Resize(ref truncated, truncated.Length - 1);
                    Check(UnpackRecoveryFile(2, truncated) == null, "file truncation rejected for client v" + format);
                }
            });
            Console.WriteLine("NPC-JAIL cases=" + cases + " checks=" + checks + " failures=" + failures + " infrastructure=" + infrastructure);
            return infrastructure != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}
