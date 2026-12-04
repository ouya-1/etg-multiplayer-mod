using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public class DwarfConfigurableAttribute : Attribute { }
public class TooltipAttribute : Attribute { public TooltipAttribute(string value) { } }
public class ActionCategoryAttribute : Attribute { public ActionCategoryAttribute(string value) { } }

namespace UnityEngine
{
    public class Object
    {
        public static readonly List<Object> objects = new List<Object>();
        public bool destroyed;
        public Object() { objects.Add(this); }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value)
        {
            if (value == null) return;
            GameObject target = value as GameObject;
            if (target != null)
            {
                foreach (Component component in target.components) component.destroyed = true;
                foreach (Transform child in target.transform.children.ToArray()) Destroy(child.gameObject);
            }
            value.destroyed = true;
        }
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            return objects.OfType<T>().Where(value => !value.destroyed
                && (!(value is Component) || ((Component)(Object)value).gameObject.activeInHierarchy)).ToArray();
        }
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object
        {
            if (original is GameObject)
            {
                GameObject source = (GameObject)(Object)original;
                GameObject clone = new GameObject(source.name + "(Clone)");
                clone.transform.position = position;
                clone.transform.eulerAngles = rotation.angles;
                foreach (Component component in source.components)
                {
                    if (component.destroyed) continue;
                    clone.AddComponent(component.GetType());
                }
                return (T)(Object)clone;
            }
            throw new NotSupportedException("Only prefab cloning is supported.");
        }
        public static T Instantiate<T>(T original) where T : Object { return Instantiate(original, Vector3.zero, Quaternion.identity); }
    }
    public class Component : Object
    {
        public static Component New(Type type) { return (Component)Activator.CreateInstance(type); }
        public GameObject gameObject;
        public Transform transform { get { return gameObject == null ? null : gameObject.transform; } }
        public virtual string name { get { return gameObject.name; } set { gameObject.name = value; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() where T : class { return gameObject.GetComponents<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentInChildren<T>(); }
        public int GetInstanceID() { return gameObject == null ? 0 : gameObject.id; }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public Renderer renderer { get { return GetComponent<Renderer>(); } }
        public Coroutine StartCoroutine(IEnumerator routine) { return Fixture.StartRoutine(routine, this); }
        public void StopCoroutine(Coroutine routine) { Fixture.StopRoutine(routine); }
        public void StopCoroutine(IEnumerator routine) { Fixture.StopRoutine(routine); }
    }
    public partial class GameObject : Object
    {
        private static int nextId;
        public readonly int id = ++nextId;
        public string name;
        public bool activeInHierarchy = true;
        public Scene scene = new Scene { id = 1 };
        public Transform transform = new Transform();
        public readonly List<Component> components = new List<Component>();
        public GameObject(string value = "fixture") { name = value; transform.gameObject = this; }
        public T AddComponent<T>() where T : Component, new()
        {
            return (T)AddComponent(typeof(T));
        }
        public Component AddComponent(Type type)
        {
            Component component = (Component)Activator.CreateInstance(type);
            component.gameObject = this;
            components.Add(component);
            MethodInfo awake = AccessTools.Method(type, "Awake");
            if (awake != null) awake.Invoke(component, null);
            Fixture.PendingStarts.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class { return components.Where(value => !value.destroyed).OfType<T>().FirstOrDefault(); }
        public T GetComponentInChildren<T>() where T : class
        {
            T found = GetComponent<T>();
            if (found != null) return found;
            foreach (Transform child in transform.children)
            {
                found = child.gameObject.GetComponentInChildren<T>();
                if (found != null) return found;
            }
            return null;
        }
        public T[] GetComponents<T>() where T : class { return components.OfType<T>().ToArray(); }
        public void SetActive(bool value) { activeInHierarchy = value; }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Vector3 position;
        public Vector3 eulerAngles;
        public Vector2 right { get { return new Vector2((float)Math.Cos(eulerAngles.z * Math.PI / 180),
            (float)Math.Sin(eulerAngles.z * Math.PI / 180)); } }
        public readonly List<Transform> children = new List<Transform>();
        private Transform parentValue;
        public Transform parent
        {
            get { return parentValue; }
            set
            {
                if (parentValue != null) parentValue.children.Remove(this);
                parentValue = value;
                if (value != null) value.children.Add(this);
            }
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float first, float second) { x = first; y = second; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized { get { float length = (float)Math.Sqrt(sqrMagnitude);
            return length == 0f ? zero : new Vector2(x / length, y / length); } }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * 180 / Math.PI); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y); }
        public Vector3 ToVector3ZUp(float depth = 0f) { return new Vector3(x, y, depth); }
        public IntVector2 ToIntVector2() { return new IntVector2((int)x, (int)y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float first, float second, float third = 0f) { x = first; y = second; z = third; }
        public Vector3 ToVector3ZUp() { return this; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public struct Quaternion
    {
        public Vector3 angles;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth)
        { return new Quaternion { angles = new Vector3(horizontal, vertical, depth) }; }
    }
    public struct Color { public static Color white { get { return new Color(); } } public static Color black { get { return new Color(); } } }
    public class Renderer : Component { public bool enabled = true; }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public static class Time { public static float unscaledTime; public static float unscaledDeltaTime = 0.1f; public static float deltaTime = 0.1f; }
    public static class BraveTime { public static float DeltaTime = 0.1f; }
    public static class Debug { public static void LogError(string message) { throw new InvalidOperationException(message); } }
    public static class Random
    {
        public static float value = 0.5f;
        public static Vector2 insideUnitCircle { get { return new Vector2(0.5f, 0.5f); } }
        public static int Range(int first, int second) { return first; }
        public static float Range(float first, float second) { return first; }
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object
        { return Object.objects.OfType<T>().Where(value => !value.destroyed).ToArray(); }
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int id;
        public bool IsValid() { return id != 0; }
        public static bool operator ==(Scene left, Scene right) { return left.id == right.id; }
        public static bool operator !=(Scene left, Scene right) { return !(left == right); }
        public override bool Equals(object value) { return value is Scene && this == (Scene)value; }
        public override int GetHashCode() { return id; }
    }
}
public partial struct IntVector2
{
    public int x, y;
    public IntVector2(int first, int second) { x = first; y = second; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector3 ToVector3() { return new Vector3(x, y); }
}
public static partial class FixtureExtensions
{
    public static IntVector2 IntXY(this Vector3 value) { return new IntVector2((int)value.x, (int)value.y); }
}
namespace Dungeonator
{
    public enum CellType { FLOOR }
    public class CellData { public CellType type; public bool isOccupied; }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum RewardLocationStyle { Original }
        public RoomArea area = new RoomArea();
        public RoomHandler injectionTarget;
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public int distanceFromEntrance;
        public List<Component> members = new List<Component>();
        public List<T> GetComponentsAbsoluteInRoom<T>() where T : class
        { return members.Where(value => value != null).OfType<T>().ToList(); }
        public IntVector2 GetBestRewardLocation(IntVector2 size, RewardLocationStyle style) { return area.basePosition; }
        public void DeregisterInteractable(object value) { }
    }
    public class DungeonData
    {
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public CellData this[int horizontal, int vertical] { get { return new CellData(); } }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position)
        { return rooms.FirstOrDefault(room => room.area.basePosition.x == (position.x / 100) * 100); }
        public RoomHandler GetRoomFromPosition(IntVector2 position) { return GetAbsoluteRoomFromPosition(position); }
    }
    public class Dungeon
    {
        public GameObject gameObject = new GameObject("dungeon");
        public DungeonData data = new DungeonData();
        public TileIndices tileIndices = new TileIndices();
    }
    public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId = GlobalDungeonData.ValidTilesets.GUNGEON; }
}
public partial class PlayMakerFSM : MonoBehaviour
{
    public Fsm Fsm;
    public string FsmName { get { return Fsm.Name; } }
    public FsmVariables FsmVariables { get { return Fsm.Variables; } }
    public GameObject Owner { get { return gameObject; } }
    public void Start() { if (!Fsm.Started) Fsm.Start(); }
}
namespace HutongGames.PlayMaker
{
    public class FsmInt { public int Value; public static implicit operator FsmInt(int value) { return new FsmInt { Value = value }; } }
    public class FsmFloat { public float Value; public bool UsesVariable; public static implicit operator FsmFloat(float value) { return new FsmFloat { Value = value }; } }
    public class FsmBool { public bool Value; }
    public class FsmString { public string Value; }
    public class FsmEvent { public string Name; public FsmEvent(string name) { Name = name; } }
    public class FsmVariables
    {
        private readonly Dictionary<string, FsmBool> bools = new Dictionary<string, FsmBool>();
        private readonly Dictionary<string, FsmString> strings = new Dictionary<string, FsmString>();
        private readonly Dictionary<string, FsmInt> ints = new Dictionary<string, FsmInt>();
        public FsmBool GetFsmBool(string name)
        { if (!bools.ContainsKey(name)) bools.Add(name, new FsmBool()); return bools[name]; }
        public FsmBool FindFsmBool(string name) { FsmBool value; return bools.TryGetValue(name, out value) ? value : null; }
        public FsmString GetFsmString(string name)
        { if (!strings.ContainsKey(name)) strings.Add(name, new FsmString()); return strings[name]; }
        public FsmString FindFsmString(string name) { FsmString value; return strings.TryGetValue(name, out value) ? value : null; }
        public FsmInt GetFsmInt(string name)
        { if (!ints.ContainsKey(name)) ints.Add(name, new FsmInt()); return ints[name]; }
    }
    public class Fsm
    {
        public string Name = "DODGER Game of Skill FSM";
        public PlayMakerFSM FsmComponent;
        public GameObject Owner { get { return FsmComponent == null ? null : FsmComponent.gameObject; } }
        public FsmVariables Variables = new FsmVariables();
        public FsmState[] States;
        public FsmState ActiveState;
        public bool Started, Initialized, RestartOnEnable = true, Finished, SuppressGlobalTransitions;
        public bool Active { get { return FsmComponent.enabled && FsmComponent.gameObject.activeInHierarchy && !Finished && ActiveState != null; } }
        public void Init(PlayMakerFSM owner)
        {
            FsmComponent = owner;
            if (Initialized) return;
            Initialized = true;
            foreach (FsmState state in States)
                foreach (FsmStateAction action in state.Actions) { action.Init(state); action.Awake(); }
        }
        public void Start() { Started = true; Finished = false; SetState(ActiveState == null ? "Idle" : ActiveState.Name); }
        public void SetState(string name)
        {
            FsmState state = States.First(value => value.Name == name);
            ActiveState = state;
            foreach (FsmStateAction action in state.Actions)
            {
                if (!action.Enabled) continue;
                action.Finished = false; action.Entered = true; action.Init(state); action.OnEnter();
                if (ActiveState != state) break;
            }
        }
        public void Event(FsmEvent value) { if (value != null) Event(value.Name); }
        public readonly List<string> Events = new List<string>();
        public readonly Dictionary<string, string> GlobalTransitions = new Dictionary<string, string>();
        public void Event(string value)
        {
            Events.Add(value);
            string target;
            if (ActiveState != null && ActiveState.Transitions.TryGetValue(value, out target)) SetState(target);
            else if (!SuppressGlobalTransitions && GlobalTransitions.TryGetValue(value, out target)) SetState(target);
        }
    }
    public class FsmState
    {
        public string Name; public Fsm Fsm; public GameObject Owner; public FsmStateAction[] Actions;
        public readonly Dictionary<string, string> Transitions = new Dictionary<string, string>();
    }
    public partial class FsmStateAction
    {
        public GameObject Owner;
        public Fsm Fsm;
        public FsmState State;
        public bool Finished, Entered;
        public bool Enabled = true;
        public void Init(FsmState state) { State = state; Fsm = state.Fsm; Owner = state.Owner ?? Fsm.FsmComponent.gameObject; }
        public virtual void Awake() { }
        public virtual void OnEnter() { }
        public virtual void Reset() { }
        public virtual string ErrorCheck() { return ""; }
        public virtual void OnUpdate() { }
        public void Finish() { Finished = true; }
        protected void FinishAction() { Finish(); }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class TakeConsumable : FsmStateAction { }
    public partial class ModeSwitchboard : FsmStateAction { }
    public partial class SetMode : FsmStateAction { }
    public partial class SpawnArtfulDodgerGun : FsmStateAction { }
    public partial class SetNpcVisibility : FsmStateAction { }
    public class CheckGunslingChallengeComplete : FsmStateAction { public Gun GunToUse; }
    public class SelectGunslingGun : FsmStateAction { public GameObject SelectedObject; }
    public class BeginConversation : FsmStateAction { }
    public class Teleport : FsmStateAction
    {
        public int EnterCount;
        public override void OnEnter() { EnterCount++; Finish(); }
    }

}
namespace EtgMultiplayer
{
public partial class EtgMultiplayerPlugin
    {
        private sealed class ClientJournalRestore
        {
            public ClientRecoveryJournal snapshot;
            public PlayerController player;
            public int floor;
            public readonly List<GameObject> created = new List<GameObject>();
        }
        private sealed class ClientRecoveryJournal
        {
            public int floor;
            public List<NpcWinchesterGame> npcWinchesterGames = new List<NpcWinchesterGame>();
        }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcWinchesterChest
        {
            public GameObject dungeon;
            public Chest chest;
            public bool resumePresentation;
        }
        private static NpcWinchesterChest CaptureNpcWinchesterChest(NpcWinchesterChest value) { return null; }
        private static void WriteNpcWinchesterChest(BinaryWriter writer, NpcWinchesterChest value) { writer.Write(false); }
        private static NpcWinchesterChest ReadNpcWinchesterChest(BinaryReader reader)
        {
            if (reader.ReadBoolean()) throw new InvalidDataException("Opaque chest is unavailable in core runner.");
            return null;
        }
        private NpcWinchesterChest RestoreNpcWinchesterChest(NpcWinchesterChest value, RoomHandler room,
            ClientJournalRestore restore) { return null; }

        public static EtgMultiplayerPlugin Instance;
        private Coroutine StartCoroutine(IEnumerator routine) { return Fixture.StartRoutine(routine, null); }
        private void StopCoroutine(Coroutine routine) { Fixture.StopRoutine(routine); }
        partial void InstallNpcWinchesterHooks(Harmony harmony);
        private bool sessionStarted = true, IsClient = true, ClientRecoveryBlocked;
        private int myFloor = 1;
        private readonly Guid participantId = new Guid("11111111-1111-1111-1111-111111111111");
        private readonly Guid fixtureHost = new Guid("22222222-2222-2222-2222-222222222222");
        private static int NetworkRoomKey(IntVector2 position) { return position.x; }
        private static void RequireRecovery(bool valid, string reason) { if (!valid) throw new InvalidDataException(reason); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private FixtureSave lastSave;
        private int persistCalls;
        private bool PersistClientRecovery()
        {
            lastSave = SaveFixture();
            persistCalls++;
            return true;
        }
        private void LogBoth(string message) { Console.WriteLine("PRODUCT " + message); }
    }
}
public class PlayerConsumables
{
    public int Currency;
    public int KeyBullets;
    public bool InfiniteKeys;
}
public class GameActor : UnityEngine.MonoBehaviour { }
public class tk2dBaseSprite : UnityEngine.MonoBehaviour
{
    public enum Anchor { MiddleCenter }
    public Vector2 WorldCenter { get { return transform.position; } }
    public void SetSprite(int id) { }
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor) { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator : UnityEngine.MonoBehaviour
{
    public bool IsPlaying(string clip) { return false; }
    public void Play(string clip) { }
    public void ForceClearCurrentClip() { }
}
public class SpeculativeRigidbody : UnityEngine.MonoBehaviour
{
    public Vector2 Velocity;
    public Vector2 UnitCenter;
    public Vector2 UnitBottomLeft;
    public Vector2 UnitTopRight;
    public SpeculativeRigidbody.PushedRigidbodyData[] PushedRigidbodies;
    public delegate void OnRigidbodyCollisionDelegate(CollisionData data);
    public OnRigidbodyCollisionDelegate OnRigidbodyCollision;
    public Projectile projectile;
    public struct PushedRigidbodyData { }
    public void Reinitialize() { }
}
public struct CollisionData
{
    public SpeculativeRigidbody OtherRigidbody;
}
public class PathMover : UnityEngine.MonoBehaviour
{
    public bool Paused;
    public SerializedPath Path;
    public Vector3 GetPositionOfNode(int index) { return Path.nodes[index]; }
}
public class SerializedPath { public readonly List<Vector2> nodes = new List<Vector2>(); }
public class ProjectileData { public float range = 10f; public float speed = 10f; public float force; }
public class BraveBehaviour : UnityEngine.MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
}
public partial class Projectile : BraveBehaviour
{
    public PlayerController Owner;
    public SpeculativeRigidbody Shooter;
    public Gun PossibleSourceGun;
    public ProjectileData baseData = new ProjectileData();
    private float m_currentSpeed;
    private Vector2 m_currentDirection;
    private float m_distanceElapsed;
    private bool m_initialized;
    private Transform m_transform;
    private float m_timeElapsed;
    public bool shouldRotate = true;
    public Vector3 LastPosition;
    public float LocalTimeScale { get { return 1f; } }
    public FixtureMotionModule OverrideMotionModule;
    public int StartCalls, ScheduledStarts;
    public float distanceElapsed
    {
        get { return m_distanceElapsed; }
        set { m_distanceElapsed = value; }
    }
    public void SetFixtureMotion(float speed, Vector2 direction)
    {
        m_currentSpeed = speed;
        m_currentDirection = direction;
    }
    public event Action<Projectile> OnDestruction;
    public void DieInAir()
    {
        Action<Projectile> callback = OnDestruction;
        if (callback != null) callback(this);
        destroyed = true;
    }
}
public class FixtureMotionModule
{
    public void SentInDirection(ProjectileData data, Transform transform, tk2dBaseSprite sprite,
        SpeculativeRigidbody body, ref float time, ref Vector2 current, bool rotate, Vector2 direction,
        bool reset, bool updateRotation) { throw new NotSupportedException(); }
}
public class ProjectileModule
{
    public readonly List<Projectile> projectiles = new List<Projectile>();
    public Projectile projectile;
    public Projectile GetCurrentProjectile()
    { return projectile; }
}
public class BounceProjModifier : UnityEngine.MonoBehaviour { public int numberOfBounces; }
public class PierceProjModifier : UnityEngine.MonoBehaviour
{
    public int penetration;
    public bool penetratesBreakables;
    public enum BeastModeStatus { NOT_BEAST_MODE }
    public BeastModeStatus BeastModeLevel;
}
public static class SpriteOutlineManager
{
    public static int Added, Removed;
    public static void AddOutlineToSprite(tk2dBaseSprite sprite, Color color) { Added++; }
    public static void RemoveOutlineFromSprite(tk2dBaseSprite sprite) { Removed++; }
}
public class NpcPersonalRewardSource : UnityEngine.MonoBehaviour
{
    public PlayerController player;
    public Guid owner;
}
public static class StaticReferenceManager { public static readonly List<Chest> AllChests = new List<Chest>(); }
public static class LootEngine
{
    public static void DoDefaultItemPoof(Vector2 position) { }
    public static bool TryGivePrefabToPlayer(GameObject item, PlayerController player, bool attemptForce = false)
    {
        if (item.GetComponent<Gun>() == null || item.GetComponent<Gun>().PickupObjectId != 251)
            throw new NotSupportedException("Fixture only models the Winchester gun prefab.");
        Fixture.GiveGun(player);
        return true;
    }
}
public static class SpawnManager
{
    public static GameObject SpawnProjectile(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools = true)
    {
        GameObject root = (GameObject)UnityEngine.Object.Instantiate(prefab, position, rotation);
        Projectile projectile = root.GetComponent<Projectile>();
        if (projectile != null) projectile.transform.position = position;
        return root;
    }
    public static void SpawnVFX(GameObject prefab, Vector2 position, Quaternion rotation) { }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        PickupObject value;
        return Items.TryGetValue(id, out value) ? value : null;
    }
}
public class DungeonFloorMusicController
{
    public int ArcadeStarted, ArcadeSwitched;
    public void StartArcadeGame() { ArcadeStarted++; }
    public void SwitchToArcadeMusic() { ArcadeSwitched++; }
}
public class WaitForSeconds
{
    private readonly float m_Seconds;
    public float Seconds { get { return m_Seconds; } }
    public WaitForSeconds(float seconds) { m_Seconds = seconds; }
}
public class PickupObject : UnityEngine.MonoBehaviour
{
    public enum ItemQuality { D, C, B, A, S, SPECIAL }
    public int PickupObjectId;
    public bool PreventSaveSerialization;
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public EncounterTrackable encounterTrackable = new EncounterTrackable();
    public virtual void Pickup(PlayerController player) { }
}
public class EncounterTrackable : UnityEngine.Object { }
public class GenericLootTableData { public List<PickupObject.ItemQuality> overrideItemQualities = new List<PickupObject.ItemQuality>(); }
public class BravePlayMakerUtility
{
    public enum ConsumableType { Currency, Keys, Hearts, HeartContainers, MetaCurrency, Blanks, Armor }
    public static float GetConsumableValue(PlayerController player, ConsumableType type)
    { if (type != ConsumableType.Currency) throw new NotSupportedException("Currency only"); return player.carriedConsumables.Currency; }
    public static void SetConsumableValue(PlayerController player, ConsumableType type, float value)
    {
        if (type != ConsumableType.Currency) throw new NotSupportedException("Currency only");
        Fixture.Debits++; player.carriedConsumables.Currency = (int)value;
    }
    public static string CheckCurrentModeVariable(Fsm fsm) { return ""; }
    public static string CheckEventExists(Fsm fsm, string name) { return ""; }
    public static string CheckGlobalTransitionExists(Fsm fsm, string name) { return ""; }
}
public class GenericLootTable : UnityEngine.Object { public GameObject SelectByWeightWithoutDuplicatesFullPrereqs(List<GameObject> extant)
    { throw new NotSupportedException(); } }
public class MimicGunController : UnityEngine.MonoBehaviour
{ public void ForceClearMimic(bool instant) { } }
public partial class ArtfulDodgerProjectileController : UnityEngine.MonoBehaviour
{ public bool hitTarget; }
public class MimicGunMimicModifier : UnityEngine.MonoBehaviour { }
public class Gun : PickupObject
{
    public GunClass gunClass;
    public int ammo = 25;
    public bool DoubleWideLaserSight;
    public bool IsMinusOneGun;
    public bool HasBeenPickedUp;
    public bool PreventStartingOwnerFromDropping;
    public bool CanBeDropped = true;
    public bool CanBeSold = true;
    public bool PersistsOnDeath;
    public bool RespawnsIfPitfall;
    public GameActor owner;
    public GameActor CurrentOwner { get { return owner; } }
    public int CurrentAmmo { get { return ammo; } set { ammo = value; } }
    public Action<Projectile> PostProcessProjectile;
    public Projectile LastProjectile;
    public ProjectileModule DefaultModule;
}
public enum GunClass { NONE, SHOTGUN }
public enum CustomSynergyType { SHOTGUN_SPEED }
public class GunInventory
{
    public List<Gun> AllGuns = new List<Gun>();
    public Gun CurrentGun;
    public int maxGuns = 10;
    public void DestroyGun(Gun gun)
    {
        AllGuns.Remove(gun); if (CurrentGun == gun) CurrentGun = null;
        Fixture.PendingDestroy.Add(gun.gameObject);
    }
}
public class HealthHaver : UnityEngine.Object
{
    public bool IsAlive = true;
    public float GetCurrentHealth() { return 3f; }
    public float GetMaxHealth() { return 3f; }
    public float Armor;
}
public class PlayerController : GameActor
{
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return false; }
    public PlayerConsumables carriedConsumables = new PlayerConsumables();
    public GunInventory inventory = new GunInventory();
    public HealthHaver healthHaver = new HealthHaver();
    public PlayerStats stats = new PlayerStats();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public RoomHandler CurrentRoom;
    public PlayerController CurrentGunOwner { get { return this; } }
    public Gun CurrentGun { get { return inventory.CurrentGun; } }
    public PlayerItem CurrentItem { get { return activeItems.Count == 0 ? null : activeItems[0]; } }
    public int Blanks, DeathsThisRun, maxActiveItemsHeld, MasteryTokensCollectedThisRun;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun, HasFiredNonStartingGun;
    public bool IsTemporaryEeveeForUnlock, IsGhost;
    public bool HighAccuracyAimMode, SuppressThisClick;
    public PlayableCharacters characterIdentity;
    public Vector2 CenterPosition;
    public Action OnNewFloorLoaded;
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public GameObject Owner { get { return gameObject; } }
}
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class StatModifier { public object statToBoost; public object modifyType; public float amount; }
public class PlayerStats
{
    public enum StatType { AdditionalShotPiercing, AdditionalShotBounces }
    public float AdditionalBounces;
    public float GetStatValue(StatType type) { return type == StatType.AdditionalShotBounces ? AdditionalBounces : 0f; }
    public void RecalculateStats(PlayerController player, bool first, bool second) { }
}
public class RecoveryInventory
{
    public readonly List<RecoveryEquipment> guns = new List<RecoveryEquipment>();
}
public class RecoveryEquipment { public PickupState state; }
public class PickupState { public int pickupId; }
public enum GunslingChallengeType { SPECIFIC_GUN }
public static class SaveManager { public enum SaveSlot { A, B, C, D } }
public enum TrackedStats { WINCHESTER_GAMES_PLAYED, WINCHESTER_GAMES_ACED, WINCHESTER_SHOTS_FIRED, WINCHESTER_SHOTS_HIT }
[Flags] public enum GungeonFlags { WINCHESTER_ACED_ONCE = 1 }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public readonly Dictionary<TrackedStats, float> Stats = new Dictionary<TrackedStats, float>();
    public readonly Dictionary<GungeonFlags, bool> Flags = new Dictionary<GungeonFlags, bool>();
    public int FlagWrites;
    public bool IsRainbowRun;
    public float Get(TrackedStats stat) { float value; return Stats.TryGetValue(stat, out value) ? value : 0; }
    public void RegisterStatChange(TrackedStats stat, float value) { Stats[stat] = Get(stat) + value; }
    public void SetFlag(GungeonFlags flag, bool value) { Flags[flag] = value; FlagWrites++; }
}
public enum PlayableCharacters { PlayerBullet }
public enum ChallengeModeType { None }
public static class ChallengeManager { public static ChallengeModeType ChallengeModeType; }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public PlayerController[] AllPlayers;
    public PlayerController BestActivePlayer;
    public RewardManager RewardManager = new RewardManager();
    public DungeonFloorMusicController DungeonMusicController = new DungeonFloorMusicController();
    public static void BroadcastRoomFsmEvent(string name, RoomHandler room)
    {
        Fixture.RewardEvents.Add(name);
        foreach (PlayMakerFSM machine in room.GetComponentsAbsoluteInRoom<PlayMakerFSM>()) machine.Fsm.Event(name);
    }
    public static GameManager get_Instance() { return Instance; }
}
public class RewardManager
{
    public Chest D_Chest = Fixture.NewChest("D"), C_Chest = Fixture.NewChest("C"), B_Chest = Fixture.NewChest("B"),
        A_Chest = Fixture.NewChest("A"), S_Chest = Fixture.NewChest("S"), Synergy_Chest = Fixture.NewChest("Synergy");
}
public class Chest : UnityEngine.MonoBehaviour
{
    private IEnumerator PresentItem() { yield break; }
    public enum GeneralChestType { WOODEN, STEEL, SYNERGY }
    public enum SpecialChestIdentifier { NONE, GLITCHED, RAINBOW }
    public bool pickedUp, IsOpen, IsBroken, IsLocked, IsRainbowChest;
    public IntVector2 mimicOffset;
    public string MimicGuid;
    public List<PickupObject> contents = new List<PickupObject>();
    public List<int> forceContentIds = new List<int>();
    public GeneralChestType ChestType;
    public SpecialChestIdentifier ChestIdentifier;
    public bool IsGlitched, IsLockBroken, IsSealed, PreventFuse;
    public float GeneratedMagnificence;
    public GenericLootTableData lootTable = new GenericLootTableData();
    private bool m_secretRainbowRevealed, m_forceDropOkayForRainbowRun;
    private RoomHandler m_room;
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public MajorBreakable majorBreakable = new MajorBreakable();
    public RoomHandler room { get { return m_room; } set { m_room = value; } }
    public static Chest Spawn(Chest prefab, IntVector2 position, RoomHandler room, bool ForceNoMimic)
    {
        Fixture.ChestsSpawned++;
        Chest chest = Fixture.NewChest(prefab.name + "(Clone)");
        chest.transform.position = position.ToVector3();
        chest.room = room;
        chest.gameObject.scene = new Scene { id = 1 };
        room.members.Add(chest);
        StaticReferenceManager.AllChests.Add(chest);
        Fixture.Chests.Add(chest);
        return chest;
    }
    public RoomHandler GetAbsoluteParentRoom() { return room; }
    public void RegisterChestOnMinimap(RoomHandler room) { }
    public void ForceUnlock() { IsLocked = false; }
    public void Open(PlayerController player)
    {
        if (IsLocked || IsOpen || IsBroken) return;
        IsOpen = true; pickedUp = true;
    }
    public void Break()
    {
        IsBroken = true;
    }
    public void RevealSecretRainbow() { m_secretRainbowRevealed = true; }
    public void MaybeBecomeMimic() { }
    public void HandleSpawnBehavior() { }
}
public class MajorBreakable : UnityEngine.Object { public bool TemporarilyInvulnerable; }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class ActivePlayerManager : UnityEngine.Object { }
public class DebrisObject : UnityEngine.MonoBehaviour
{
    public bool PreventFallingInPits;
    public PickupObject pickup;
}
public static class MimicGunMimicModifierExtensions { }
public static class Fixture
{
    public static readonly List<Coroutine> Routines = new List<Coroutine>();
    public static readonly List<Component> PendingStarts = new List<Component>();
    public static readonly List<GameObject> PendingDestroy = new List<GameObject>();
    public static int Debits, GunsGiven;
    public static int ChestsSpawned;
    public static readonly List<Chest> Chests = new List<Chest>();
    public static readonly List<string> RewardEvents = new List<string>();
    public static readonly Dictionary<GameObject, RoomHandler> Rooms = new Dictionary<GameObject, RoomHandler>();
    public static RoomHandler RoomOf(GameObject value) { RoomHandler room; return Rooms.TryGetValue(value, out room) ? room : null; }
    public static Coroutine StartRoutine(IEnumerator routine, MonoBehaviour owner)
    {
        Coroutine coroutine = new Coroutine { owner = owner };
        coroutine.stack.Push(routine);
        Routines.Add(coroutine);
        Advance(coroutine);
        return coroutine;
    }
    public static void StopRoutine(Coroutine routine) { if (routine != null) Routines.Remove(routine); }
    public static void StopRoutine(IEnumerator routine)
    {
        foreach (Coroutine coroutine in Routines.ToArray())
            if (coroutine.stack.Contains(routine)) Routines.Remove(coroutine);
    }
    private static void Advance(Coroutine coroutine)
    {
        for (int guard = 0; guard < 1000; guard++)
        {
            if (coroutine.stack.Count == 0) { Routines.Remove(coroutine); return; }
            IEnumerator routine = coroutine.stack.Peek();
            if (!routine.MoveNext()) { coroutine.stack.Pop(); continue; }
            IEnumerator nested = routine.Current as IEnumerator;
            if (nested != null) { coroutine.stack.Push(nested); continue; }
            WaitForSeconds wait = routine.Current as WaitForSeconds;
            coroutine.remaining = wait == null ? 0f : wait.Seconds;
            return;
        }
        throw new InvalidOperationException("Coroutine did not yield within fixture bound.");
    }
    public static void StartPending()
    {
        Component[] pending = PendingStarts.ToArray();
        PendingStarts.Clear();
        foreach (Component component in pending)
        {
            if (component == null || !component.gameObject.scene.IsValid()) continue;
            if (!component.gameObject.activeInHierarchy) { PendingStarts.Add(component); continue; }
            MethodInfo start = AccessTools.Method(component.GetType(), "Start");
            if (start != null)
            {
                Projectile projectile = component as Projectile;
                if (projectile != null) projectile.ScheduledStarts++;
                IEnumerator routine = start.Invoke(component, null) as IEnumerator;
                if (routine != null) StartRoutine(routine, (MonoBehaviour)component);
            }
        }
    }
    public static void Frame(float delta = 0.05f, float braveDelta = -1f)
    {
        Time.deltaTime = Time.unscaledDeltaTime = delta;
        BraveTime.DeltaTime = braveDelta < 0f ? delta : braveDelta;
        Time.unscaledTime += delta;
        StartPending();
        foreach (Coroutine coroutine in Routines.ToArray())
        {
            if (!Routines.Contains(coroutine)) continue;
            if (!ReferenceEquals(coroutine.owner, null) && coroutine.owner == null)
            {
                Routines.Remove(coroutine); continue;
            }
            coroutine.remaining -= delta;
            if (coroutine.remaining <= 0f) Advance(coroutine);
        }
        foreach (GameObject pending in PendingDestroy.ToArray()) Object.Destroy(pending);
        PendingDestroy.Clear();
    }
    public static void Frames(int count) { for (int index = 0; index < count; index++) Frame(); }
    public static Gun GiveGun(PlayerController player)
    {
        GameObject root = new GameObject("ArtfulDodger(Clone)");
        root.transform.position = player.transform.position;
        root.transform.parent = player.transform;
        root.AddComponent<Renderer>(); root.AddComponent<tk2dSprite>(); root.AddComponent<SpeculativeRigidbody>();
        Gun gun = root.AddComponent<Gun>();
        gun.PickupObjectId = 251; gun.owner = player;
        player.inventory.AllGuns.Add(gun); player.inventory.CurrentGun = gun;
        root.AddComponent<ArtfulDodgerGunController>();
        GunsGiven++;
        return gun;
    }
    public static Chest NewChest(string name)
    {
        GameObject root = new GameObject(name);
        root.scene = new Scene();
        root.AddComponent<Renderer>(); root.AddComponent<tk2dSprite>(); root.AddComponent<SpeculativeRigidbody>();
        return root.AddComponent<Chest>();
    }
    public static void Reset()
    {
        Object.objects.Clear();
        Rooms.Clear();
        Routines.Clear();
        PendingStarts.Clear(); PendingDestroy.Clear();
        StaticReferenceManager.AllChests.Clear(); PickupObjectDatabase.Items.Clear();
        RewardEvents.Clear();
        Chests.Clear();
        ChestsSpawned = 0;
        Debits = GunsGiven = 0;
        Time.unscaledTime = 0f;
        Time.deltaTime = Time.unscaledDeltaTime = BraveTime.DeltaTime = 0.05f;
    }
}
public class Coroutine
{
    public readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    public float remaining;
    public MonoBehaviour owner;
}
public class WaftingDebrisObject : UnityEngine.MonoBehaviour
{
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
    public void Trigger(Vector3 direction, float first, float second) { }
}
public static class GlobalDungeonData
{
    public enum ValidTilesets { GUNGEON, CASTLEGEON, MINEGEON, CATACOMBGEON, FORGEGEON, HELLGEON }
}
public static class DungeonMusicController { }
public static class BraveResources
{
    public static T Load<T>(string path) where T : UnityEngine.Object
    {
        if (typeof(T) == typeof(GameObject)) return (T)(object)new GameObject(path);
        throw new NotSupportedException(path);
    }
    public static UnityEngine.Object Load(string path)
    {
        if (!path.StartsWith("Global VFX/Confetti_")) throw new NotSupportedException(path);
        GameObject prefab = new GameObject(path);
        prefab.scene = new Scene();
        prefab.AddComponent<Renderer>(); prefab.AddComponent<tk2dSprite>(); prefab.AddComponent<WaftingDebrisObject>();
        return prefab;
    }
}
public partial class ArtfulDodgerCameraManipulator : DungeonPlaceableBehaviour
{
    public float OverrideZoomScale = 0.75f;
    public bool Active;
    private ArtfulDodgerRoomController m_dodgerRoom;
    protected RoomHandler m_room;
}
public class DungeonPlaceableBehaviour : UnityEngine.MonoBehaviour
{
    public IntVector2 PlacedPosition { get; set; }
    public tk2dBaseSprite sprite;
    public SpeculativeRigidbody specRigidbody;
    public virtual RoomHandler GetAbsoluteParentRoom() { return Fixture.RoomOf(gameObject); }
    protected virtual void OnDestroy() { }
}
public interface IPlaceConfigurable { }
public partial class ArtfulDodgerRoomController : DungeonPlaceableBehaviour, IPlaceConfigurable
{
    public RoomHandler FixtureRoom;
    public override RoomHandler GetAbsoluteParentRoom() { return FixtureRoom ?? base.GetAbsoluteParentRoom(); }
    public List<ArtfulDodgerTargetController> Targets { get { return m_targets; } }
    public bool FixtureCompleted { get { return m_rewardHandled; } }
    protected void FixtureOnDestroy() { OnDestroy(); }
}
public class ResumeGlobalTransitions : HutongGames.PlayMaker.FsmStateAction { }
public partial class ArtfulDodgerTargetController : DungeonPlaceableBehaviour
{
    public RoomHandler FixtureRoom;
    public override RoomHandler GetAbsoluteParentRoom() { return FixtureRoom ?? base.GetAbsoluteParentRoom(); }
    public void FixtureStart() { Start(); }
}
public partial class ArtfulDodgerGunController : UnityEngine.MonoBehaviour
{
    public void FixtureAwake() { Awake(); }
    public void FixtureStart() { Start(); }
    public void FixtureUpdate() { Update(); }
}
public class TalkDoerLite : UnityEngine.MonoBehaviour
{
    public bool ShowOutlines;
    public GameObject shadow;
    public MonoBehaviour ultraFortunesFavor;
    public RoomHandler room;
    public PlayerController TalkingPlayer;
    public PlayerController CompletedTalkingPlayer;
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public RoomHandler GetAbsoluteParentRoom() { return room; }
}
public static class CollisionMask { public static int LayerToMask(CollisionLayer layer) { return 1; } }
public enum CollisionLayer { PlayerCollider }
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body, int mask) { }
}
public static class EndConversation { public static void ForceEndConversation(TalkDoerLite npc) { } }
public class SpriteOutlineManagerState { }
public class SerializedPathMover { }
public class ArtfulDodgerBumperController : UnityEngine.MonoBehaviour { }
public partial class PostShootProjectileModifier : UnityEngine.MonoBehaviour { }
public class FixtureAction : FsmStateAction
{
    public Action<FixtureAction> Run;
    public override void OnEnter() { Run(this); Finish(); }
}
