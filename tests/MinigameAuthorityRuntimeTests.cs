using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        public static int instancesCreated;
        public string name;
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static T Instantiate<T>(T value) where T : Object
        {
            instancesCreated++;
            if (value == null) return null;
            GameObject source = value as GameObject;
            if (source != null) return (T)(object)source.Clone(source.name);
            Component component = value as Component;
            if (component != null) return (T)(object)component.Clone(component.name);
            return (T)Activator.CreateInstance(typeof(T));
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public bool enabled = true;
        public Transform transform { get { return gameObject == null ? null : gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject == null ? null : gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            return gameObject == null ? new T[0] : gameObject.GetComponentsInChildren<T>(includeInactive);
        }
        public Component Clone(string cloneName)
        {
            GameObject go = gameObject == null ? new GameObject(cloneName) : gameObject.Clone(cloneName);
            return go.GetComponent(GetType()) as Component;
        }
    }

    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 position, eulerAngles;
        public Quaternion rotation;
        public Vector3 localScale = new Vector3(1, 1, 1);
        public Vector3 lossyScale { get { return localScale; } }
        public bool IsChildOf(Transform ancestor)
        {
            for (Transform current = this; current != null; current = current.parent)
                if (current == ancestor) return true;
            return false;
        }
        public void SetParent(Transform ancestor, bool worldPositionStays)
        {
            if (parent != null) parent.children.Remove(this);
            parent = ancestor;
            if (parent != null && !parent.children.Contains(this)) parent.children.Add(this);
        }
        public Transform Find(string childName)
        {
            for (int i = 0; i < children.Count; i++)
                if (children[i] != null && children[i].name == childName) return children[i];
            return null;
        }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }

    public struct Quaternion
    {
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
    }

    public struct Color
    {
        public static Color white { get { return new Color(); } }
    }

    public static class Time { public static float unscaledTime; }

    public sealed class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public bool activeInHierarchy;
        public GameObject(string goName)
        {
            name = goName;
            transform = new Transform { gameObject = this, name = goName };
        }
        public bool activeSelf { get { return activeInHierarchy; } }
        public void SetActive(bool value) { activeInHierarchy = value; }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this, name = name };
            components.Add(value);
            return value;
        }
        public Component AddComponent(Type type)
        {
            Component value = (Component)Activator.CreateInstance(type);
            value.gameObject = this;
            value.name = name;
            components.Add(value);
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            for (int i = 0; i < components.Count; i++) if (components[i] is T) return components[i] as T;
            return null;
        }
        public Component GetComponent(Type type)
        {
            for (int i = 0; i < components.Count; i++) if (type.IsInstanceOfType(components[i])) return components[i];
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> result = new List<T>();
            CollectComponentsInChildren(result);
            return result.ToArray();
        }
        private void CollectComponentsInChildren<T>(List<T> result) where T : class
        {
            for (int i = 0; i < components.Count; i++)
                if (components[i] is T) result.Add(components[i] as T);
            for (int i = 0; i < transform.children.Count; i++)
                if (transform.children[i] != null && transform.children[i].gameObject != null)
                    transform.children[i].gameObject.CollectComponentsInChildren(result);
        }
        public GameObject Clone(string cloneName)
        {
            GameObject clone = new GameObject(cloneName);
            clone.activeInHierarchy = activeInHierarchy;
            clone.transform.position = transform.position;
            clone.transform.localScale = transform.localScale;
            clone.transform.name = cloneName;
            for (int i = 0; i < components.Count; i++)
            {
                Component source = components[i];
                Component copy = clone.AddComponent(source.GetType()) as Component;
                copy.name = cloneName;
                FieldInfo[] fields = source.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
                for (int fieldIndex = 0; fieldIndex < fields.Length; fieldIndex++)
                    if (fields[fieldIndex].Name != "gameObject")
                        fields[fieldIndex].SetValue(copy, fields[fieldIndex].GetValue(source));
            }
            for (int i = 0; i < transform.children.Count; i++)
            {
                Transform child = transform.children[i];
                if (child == null || child.gameObject == null) continue;
                GameObject childClone = child.gameObject.Clone(child.gameObject.name);
                childClone.transform.SetParent(clone.transform, false);
            }
            return clone;
        }
    }

    public sealed class Material : Object { }
    public sealed class Texture2D : Object { }
    public sealed class Renderer : Component { public bool enabled = true; }
    public class BoxCollider2D : Component { }
    public sealed class Resources
    {
        public static Object[] LoadedObjects = new Object[0];
        public static int FindAllCalls;
        public static Object[] FindObjectsOfTypeAll(Type type)
        {
            FindAllCalls++;
            List<Object> matched = new List<Object>();
            for (int i = 0; i < LoadedObjects.Length; i++)
                if (LoadedObjects[i] != null && type.IsInstanceOfType(LoadedObjects[i]))
                    matched.Add(LoadedObjects[i]);
            return matched.ToArray();
        }
    }
}

namespace Dungeonator
{
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
    }
}

public class RoomArea
{
    public IntVector2 basePosition, dimensions;
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}

public static class IntVector2Extensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return null; }
}

public class AIActor : Component
{
    public string EnemyGuid;
    public GameObject ParentRoom;
}

public class MetalGearRatDeathController : Component
{
    public GameObject PunchoutMinigamePrefab;
}

public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> Prefabs = new Dictionary<string, AIActor>();
    public static AIActor GetOrLoadByGuid(string guid)
    {
        AIActor actor;
        return Prefabs.TryGetValue(guid, out actor) ? actor : null;
    }
}

public class BraveBehaviour : Component
{
    public virtual void OnDestroy() { }
}

public class PunchoutGameActor : BraveBehaviour
{
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
}

public class PunchoutAIActor : PunchoutGameActor
{
    public int Phase;
    public int NumKeysDropped;
    public List<int> DroppedRewardIds = new List<int>();
    public float Health = 100f;
    public dfSprite HealthBarUI;
    public dfSprite RatUiSprite;
    public void GoToNextPhase(bool? left, bool super) { }
}

public class PunchoutPlayerController : PunchoutGameActor
{
    public int PlayerID;
    public int Stars;
    public float Health = 100f;
    public dfSprite HealthBarUI;
    public dfSprite PlayerUiSprite;
    private bool WasPressedRaw(int action) { return false; }
}

public class PunchoutController : Component
{
    public static int nativeInitializations;
    public PunchoutPlayerController Player;
    public PunchoutAIActor Opponent;
    public float Timer = 120f;
    public float HideUiAmount;
    public float HideControlsUiAmount;
    public dfPanel UiPanel;
    public dfSprite PlayerHealthBarBase;
    public dfSprite RatHealthBarBase;
    public void Init() { nativeInitializations++; }
    public void DoWinFade(bool skipDelay) { }
    public void DoLoseFade(bool skipDelay) { }
    public void DoBombFade() { }
    public void TeardownPunchout() { }
}

public class dfControl : Component
{
    public bool IsVisible;
    public Vector3 RelativePosition;
    public T AddControl<T>() where T : dfControl, new()
    {
        GameObject child = new GameObject(typeof(T).Name);
        if (transform != null) child.transform.SetParent(transform, false);
        return child.AddComponent<T>();
    }
}

public class dfPanel : dfControl
{
}

public class dfSprite : dfControl
{
    public string SpriteName;
    public float FillAmount;
    public dfAtlas Atlas;
}

public class dfLabel : dfControl
{
    public bool AutoSize;
    public Vector2 Size;
    public float TextScale;
    public Color Color;
    public dfFontBase Font;
    public string Text;
}

public class dfAtlas : UnityEngine.Object { public Material Material; }
public abstract class dfFontBase : UnityEngine.Object { public abstract bool IsValid { get; } }

public class dfGUIManager : Component
{
    public dfFontBase DefaultFont;
    public dfAtlas DefaultAtlas;
    public T AddControl<T>() where T : dfControl, new()
    {
        GameObject child = new GameObject(typeof(T).Name);
        return child.AddComponent<T>();
    }
}

public class GameUIRoot : Component
{
    public static bool HasInstance = true;
    public static GameUIRoot Instance = new GameUIRoot();
    public dfGUIManager Manager = new dfGUIManager();
    public readonly HashSet<string> hiddenCoreReasons = new HashSet<string>();
    public bool lowerPanelsVisible = true;
    public void HideCoreUI(string reason = "") { hiddenCoreReasons.Add(reason ?? string.Empty); }
    public void ShowCoreUI(string reason = "") { hiddenCoreReasons.Remove(reason ?? string.Empty); }
    public void ToggleLowerPanels(bool targetVisible, bool permanent = false, string reason = "")
    {
        lowerPanelsVisible = targetVisible;
    }
}

public class Minimap : Component
{
    public static bool HasInstance = true;
    public static Minimap Instance = new Minimap();
    public bool TemporarilyPreventMinimap;
}

public class CameraController : Component
{
    public Vector3 OverridePosition;
    public bool LockToRoom;
    public bool manualControl;
    public float zoomScale = 1f;
    public void SetManualControl(bool manual, bool shouldLerp = true) { manualControl = manual; }
    public void SetZoomScaleImmediate(float zoom) { zoomScale = zoom; }
}

public class BraveInput : Component
{
    public GungeonActions ActiveActions;
    public static BraveInput GetInstanceForPlayer(int id) { return PlayerInput; }
    public static BraveInput PlayerInput;
}

public class GungeonActions : UnityEngine.Object
{
    public ActionState PunchoutDodgeLeft = new ActionState();
    public ActionState PunchoutDodgeRight = new ActionState();
    public ActionState PunchoutBlock = new ActionState();
    public ActionState PunchoutDuck = new ActionState();
    public ActionState PunchoutPunchLeft = new ActionState();
    public ActionState PunchoutPunchRight = new ActionState();
    public ActionState PunchoutSuper = new ActionState();
}

public class ActionState
{
    public bool WasPressed;
    public bool IsPressed;
}

public enum GungeonFlags
{
    ITEMSPECIFIC_BOXING_GLOVE = 171003,
    RESOURCEFUL_RAT_PUNCHOUT_BEATEN = 20121,
}

public static class PickupObject
{
    public static bool RatBeatenAtPunchout;
}

public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly Dictionary<GungeonFlags, bool> flags = new Dictionary<GungeonFlags, bool>();
    public void SetFlag(GungeonFlags flag, bool value) { flags[flag] = value; }
    public bool GetFlag(GungeonFlags flag) { bool value; return flags.TryGetValue(flag, out value) && value; }
}

public class GameManager : Component
{
    public static GameManager Instance = new GameManager();
    // 与原生 `GameManager.cs:373` 同名同语义：实例存在才算有 manager。
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers = new PlayerController[0];
    public CameraController MainCameraController = new CameraController();
}

public class PlayerController : Component
{
    public readonly HashSet<string> inputOverrides = new HashSet<string>();
    public void SetInputOverride(string reason) { inputOverrides.Add(reason); }
    public void ClearInputOverride(string reason) { inputOverrides.Remove(reason); }
}

public class tk2dSpriteDefinition
{
    public GameObject gameObject;
}

public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public tk2dSpriteDefinition[] spriteDefinitions;
}

public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipX, FlipY;
    public float HeightOffGround;
    public Renderer renderer;
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    {
        Collection = collection;
        spriteId = id;
    }
    public void SetSprite(int id) { spriteId = id; }
    public void UpdateZDepth() { }
    public static tk2dBaseSprite AddComponent(GameObject go, tk2dSpriteCollectionData collection, int id)
    {
        tk2dBaseSprite sprite = go.AddComponent<tk2dBaseSprite>();
        sprite.Collection = collection;
        sprite.spriteId = id;
        return sprite;
    }
}

public class tk2dSprite : tk2dBaseSprite
{
    public new static tk2dSprite AddComponent(GameObject go, tk2dSpriteCollectionData collection, int id)
    {
        tk2dSprite sprite = go.AddComponent<tk2dSprite>();
        sprite.Collection = collection;
        sprite.spriteId = id;
        sprite.renderer = go.AddComponent<Renderer>();
        return sprite;
    }
}

public class tk2dSpriteAnimator : Component
{
    public float clipTime;
}

public class tk2dTextMesh : Component { public string text; }

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public HarmonyMethod(Type type, string name) { }
        public HarmonyMethod(MethodInfo method) { }
    }
    public class Harmony
    {
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}

public struct PeerHandle { }

namespace EtgMultiplayer
{
public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool IsClient, hosting, sessionStarted = true;
    public byte mySlot;
    public int sent;
    public byte connectedMask = 15;
    public readonly List<byte[]> packets = new List<byte[]>();
    private const byte ProtocolRevision = 216;
    private const int MaxPeers = 3;
    private PeerHandle manualPeer;
    private bool BroadcastWorldPacket(byte[] packet) { sent++; packets.Add(packet); return true; }
    private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent++; packets.Add(packet); }
    private bool CoopSlotConnected(byte slot) { return slot < 4 && (connectedMask & (1 << slot)) != 0; }
    private void LogBoth(string text) { }
}
}

public static class MinigameAuthorityRuntimeTests
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception(name);
    }

    private static tk2dSpriteCollectionData Collection(string name, int count)
    {
        return new tk2dSpriteCollectionData { name = name, spriteDefinitions = new tk2dSpriteDefinition[count] };
    }

    private static PunchoutController Punchout(int phase, tk2dSpriteCollectionData player,
        tk2dSpriteCollectionData opponent)
    {
        GameObject root = new GameObject("punchout");
        PunchoutController controller = root.AddComponent<PunchoutController>();
        controller.Player = new GameObject("player").AddComponent<PunchoutPlayerController>();
        controller.Opponent = new GameObject("rat").AddComponent<PunchoutAIActor>();
        controller.Player.gameObject.SetActive(true);
        controller.Opponent.gameObject.SetActive(true);
        controller.Opponent.Phase = phase;
        controller.Player.PlayerID = 3;
        controller.Player.sprite = tk2dSprite.AddComponent(new GameObject("player-sprite"), player, 0);
        controller.Player.sprite.gameObject.SetActive(true);
        controller.Opponent.sprite = tk2dSprite.AddComponent(new GameObject("rat-sprite"), opponent, 0);
        controller.Opponent.sprite.gameObject.SetActive(true);
        controller.Player.spriteAnimator = controller.Player.sprite.gameObject.AddComponent<tk2dSpriteAnimator>();
        controller.Opponent.spriteAnimator = controller.Opponent.sprite.gameObject.AddComponent<tk2dSpriteAnimator>();
        controller.UiPanel = new GameObject("ui").AddComponent<dfPanel>();
        controller.PlayerHealthBarBase = new GameObject("player-health").AddComponent<dfSprite>();
        controller.RatHealthBarBase = new GameObject("rat-health").AddComponent<dfSprite>();
        return controller;
    }

    private static EtgMultiplayerPlugin Plugin()
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin
        {
            IsClient = false,
            hosting = true,
            sessionStarted = true,
        };
        EtgMultiplayerPlugin.Instance = plugin;
        GameManager.Instance = new GameManager {
            PrimaryPlayer = new GameObject("local-player").AddComponent<PlayerController>()
        };
        GameStatsManager.Instance = new GameStatsManager();
        GameManager.Instance.AllPlayers = new[] { GameManager.Instance.PrimaryPlayer };
        GameUIRoot.HasInstance = true;
        GameUIRoot.Instance = new GameUIRoot {
            Manager = new GameObject("ui-manager").AddComponent<dfGUIManager>()
        };
        Minimap.HasInstance = true;
        Minimap.Instance = new Minimap();
        EnemyDatabase.Prefabs.Clear();
        Resources.LoadedObjects = new UnityEngine.Object[0];
        Resources.FindAllCalls = 0;
        Time.unscaledTime = 0f;
        return plugin;
    }

    private static T Field<T>(object value, string name)
    {
        return (T)value.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(value);
    }

    private static void SetField(object value, string name, object fieldValue)
    {
        value.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(value, fieldValue);
    }

    private static object Invoke(EtgMultiplayerPlugin plugin, string name, params object[] args)
    {
        return typeof(EtgMultiplayerPlugin).GetMethod(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(plugin, args);
    }

    private static MinigameAuthorityState State(EtgMultiplayerPlugin plugin)
    {
        return Field<MinigameAuthorityState>(plugin, "minigameAuthority");
    }

    private static void PhaseRotation()
    {
        EtgMultiplayerPlugin plugin = Plugin();
        tk2dSpriteCollectionData player = Collection("punch-player", 1);
        tk2dSpriteCollectionData rat = Collection("punch-rat", 1);
        PunchoutController controller = Punchout(0, player, rat);
        Invoke(plugin, "HandlePunchoutInit", controller);
        Check(plugin.packets.Count == 1 && MinigameAuthorityWire.Valid(plugin.packets[0], 216),
            "initial host state is a valid actual product packet");
        Check(State(plugin).ControllerSlot == 0 && State(plugin).SpectatorMask == 14,
            "native raw phase zero starts host control and explicit three spectators");
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).ControllerSlot == 0 && State(plugin).Round == 1,
            "tick with unchanged native phase never rotates");
        controller.Opponent.Phase = 1;
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).ControllerSlot == 1 && State(plugin).Round == 2 && State(plugin).Phase == 2,
            "actual tick observes committed raw phase one and rotates the controller");
        byte[] phaseOne = plugin.packets[plugin.packets.Count - 1];
        Check(MinigameAuthorityWire.ReadSnapshot(phaseOne).OpponentPhase == 1,
            "snapshot retains native raw phase separately from wire phase");
        controller.Opponent.Phase = 2;
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).ControllerSlot == 2 && State(plugin).Round == 3
            && State(plugin).SpectatorMask == 11,
            "raw phase two rotates to slot two while slot three remains explicit spectator");
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).Round == 3 && State(plugin).ControllerSlot == 2,
            "repeated phase observation does not invent another round");
    }

    private static void AssignedSlotActionsAreConsumedOnce()
    {
        EtgMultiplayerPlugin plugin = Plugin();
        PunchoutController controller = Punchout(0, Collection("player", 1), Collection("rat", 1));
        Invoke(plugin, "HandlePunchoutInit", controller);
        controller.Opponent.Phase = 1;
        plugin.TickMinigameAuthority(0.2f);
        byte round = State(plugin).Round;
        byte[] punch = MinigameAuthorityWire.BuildAction(30, 216, MinigameKind.Punchout,
            1, 1 << 4, round);
        plugin.HandleMinigameAction(punch, 2);
        Check(!Field<bool[]>(plugin, "minigamePressed")[4],
            "packet slot cannot override the connection assigned slot");
        plugin.HandleMinigameAction(punch, 1);
        plugin.HandleMinigameAction(MinigameAuthorityWire.BuildAction(31, 216, MinigameKind.Punchout,
            1, 1 << 2, round), 1);
        bool result = true;
        EtgMultiplayerPlugin.MinigamePunchoutInputPostfix(controller.Player, new object[] { 4 }, ref result);
        Check(result, "one raw punch event reaches the remote-controlled native actor");
        result = true;
        EtgMultiplayerPlugin.MinigamePunchoutInputPostfix(controller.Player, new object[] { 4 }, ref result);
        Check(!result, "the same raw event is consumed once rather than held across native frames");
        result = false;
        EtgMultiplayerPlugin.MinigamePunchoutInputPostfix(controller.Player, new object[] { 2 }, ref result);
        Check(result, "multiple action packets in one host tick preserve both distinct pressed bits");
        plugin.HandleMinigameAction(MinigameAuthorityWire.BuildAction(32, 216, MinigameKind.Punchout,
            1, 1 << 3, round), 1);
        controller.Opponent.Phase = 2;
        plugin.TickMinigameAuthority(0.2f);
        plugin.HandleMinigameAction(MinigameAuthorityWire.BuildAction(33, 216, MinigameKind.Punchout,
            2, 1 << 4, State(plugin).Round), 2);
        result = true;
        EtgMultiplayerPlugin.MinigamePunchoutInputPostfix(controller.Player, new object[] { 3 }, ref result);
        Check(!result, "an unconsumed prior-controller press cannot leak into the next native phase");
    }

    private static void TerminalWaitsForActualTeardown()
    {
        EtgMultiplayerPlugin plugin = Plugin();
        PunchoutController controller = Punchout(0, Collection("player", 1), Collection("rat", 1));
        Invoke(plugin, "HandlePunchoutInit", controller);
        controller.Opponent.NumKeysDropped = 3;
        controller.Opponent.DroppedRewardIds.AddRange(new[] { 17, 18 });
        int beforeFade = plugin.packets.Count;
        EtgMultiplayerPlugin.MinigamePunchoutWinPostfix(controller);
        Check(State(plugin).IsActive && plugin.packets.Count == beforeFade,
            "starting native win fade only records pending outcome without retiring the scene");
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).IsActive && plugin.packets[plugin.packets.Count - 1][13]
            == (byte)MinigameFrame.State, "host keeps publishing scene state during the native fade tail");
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPostfix(controller);
        byte[] terminal = plugin.packets[plugin.packets.Count - 1];
        Check(MinigameAuthorityWire.Valid(terminal, 216)
            && terminal[13] == (byte)MinigameFrame.Terminal
            && terminal[16] == (byte)MinigameOutcome.PunchoutWin,
            "only actual teardown emits the host terminal outcome");
        Check(terminal[20] == 3 && terminal[21] == 2
            && BitConverter.ToInt32(terminal, 24) == 17 && BitConverter.ToInt32(terminal, 28) == 18,
            "terminal carries actual native key and reward facts");
        Check(!State(plugin).IsActive && Field<PunchoutController>(plugin, "minigamePunchout") == null,
            "teardown ends only this module's native ownership");
        int packetCount = plugin.packets.Count;
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPostfix(controller);
        Check(plugin.packets.Count == packetCount, "teardown cannot emit the outcome twice");
    }

    private static void DisconnectRebuildsOnlyActualRoster()
    {
        EtgMultiplayerPlugin plugin = Plugin();
        PunchoutController controller = Punchout(0, Collection("player", 1), Collection("rat", 1));
        Invoke(plugin, "HandlePunchoutInit", controller);
        controller.Opponent.Phase = 1;
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).ControllerSlot == 1, "disconnect case has a real remote controller");
        plugin.connectedMask = 13;
        plugin.TickMinigameAuthority(0.2f);
        Check(State(plugin).ControllerSlot == 0 && State(plugin).ConnectedMask == 13
            && State(plugin).SpectatorMask == 12,
            "disconnect rotates authority and removes the absent slot from the actual roster");
        byte[] current = plugin.packets[plugin.packets.Count - 1];
        Check(MinigameAuthorityWire.Valid(current, 216) && current[6] == 13 && current[18] == 12,
            "host state publishes the rebuilt connected and spectator masks");
    }

    private static void ClientUsesPureSpritesAndPreservesOutcome()
    {
        EtgMultiplayerPlugin host = Plugin();
        tk2dSpriteCollectionData playerCollection = Collection("punch-player", 1);
        tk2dSpriteCollectionData ratCollection = Collection("punch-rat", 1);
        PunchoutController controller = Punchout(0, playerCollection, ratCollection);
        controller.HideUiAmount = 1f;
        controller.Player.sprite.transform.position = new Vector3(12f, 13f, 14f);
        controller.Player.sprite.FlipX = true;
        Invoke(host, "HandlePunchoutInit", controller);
        byte[] snapshot = host.packets[0];
        EtgMultiplayerPlugin client = Plugin();
        client.IsClient = true;
        client.hosting = false;
        client.mySlot = 3;
        List<tk2dSpriteCollectionData> collections = Field<List<tk2dSpriteCollectionData>>(client,
            "minigameCollections");
        collections.Add(playerCollection);
        collections.Add(ratCollection);
        int nativeCount = PunchoutController.nativeInitializations;
        client.HandleMinigameAuthority(snapshot);
        object view = Field<object>(client, "minigameView");
        object playerView = Field<object>(view, "player");
        tk2dSprite sprite = Field<tk2dSprite>(playerView, "sprite");
        Check(sprite != null && sprite.spriteId == 0 && sprite.FlipX
            && sprite.transform.position.x == 12f, "client applies native zero sprite id, pose and flip facts");
        Check(Field<GameObject>(playerView, "root").GetComponent<PunchoutController>() == null
            && PunchoutController.nativeInitializations == nativeCount,
            "client view never instantiates or initializes a native punchout controller");
        Check(GameManager.Instance.PrimaryPlayer.inputOverrides.Contains("etgm-minigame"),
            "client state owns one local input override for controller and spectator roles");
        client.TickMinigameAuthority(0.2f);
        Check(client.packets.Count == 0, "explicit spectator never submits punchout actions");
        MinigamePunchoutSnapshot hidden = MinigameAuthorityWire.ReadSnapshot(snapshot);
        hidden.PlayerVisible = 0;
        hidden.OpponentVisible = 0;
        byte[] hiddenState = MinigameAuthorityWire.BuildState(39, 216, MinigameKind.Punchout,
            1, 0, 14, 1, 15, 0, 0, 1, 1, 100f, 100f, 120f, hidden);
        client.HandleMinigameAuthority(hiddenState);
        object opponentView = Field<object>(view, "opponent");
        Check(!sprite.renderer.enabled && !Field<tk2dSprite>(opponentView, "sprite").renderer.enabled,
            "host dual-invisible state hides both existing pure sprites rather than only HUD");
        byte[] terminal = MinigameAuthorityWire.BuildTerminal(40, 216, MinigameKind.Punchout,
            MinigameOutcome.PunchoutEscape, 255, 2, 11, 2, new[] { 42 });
        client.HandleMinigameAuthority(terminal);
        Check(Field<byte>(client, "minigameTerminalOutcome") == (byte)MinigameOutcome.PunchoutEscape
            && Field<byte>(client, "minigameTerminalKeys") == 2
            && Field<int[]>(client, "minigameTerminalRewards")[0] == 42,
            "client preserves actual host escape, key and reward result without locally awarding it");
        Check(GameStatsManager.Instance.GetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE),
            "non-aborted punchout terminal sets client ITEMSPECIFIC_BOXING_GLOVE flag");
        Check(!State(client).IsActive && Field<object>(client, "minigameView") == null
            && !GameManager.Instance.PrimaryPlayer.inputOverrides.Contains("etgm-minigame"),
            "terminal retires pure client view and releases its own input override");
        dfLabel resultLabel = Field<dfLabel>(client, "minigameResultLabel");
        Check(resultLabel != null && resultLabel.IsVisible && resultLabel.Text.Contains("PUNCHOUT ESCAPE")
            && resultLabel.Text.Contains("KEYS 2") && resultLabel.Text.Contains("REWARDS 1"),
            "host outcome has an actual client result label consumer");
        client.ClearMinigameAuthority(true);
        Check(resultLabel.gameObject.destroyed && Field<dfLabel>(client, "minigameResultLabel") == null,
            "session or floor cleanup reclaims the owned result label");
        GameStatsManager.Instance = new GameStatsManager();
        client.HandleMinigameAuthority(MinigameAuthorityWire.BuildTerminal(41, 216, MinigameKind.Punchout,
            MinigameOutcome.Aborted, 255, 2, 11, 0, null));
        Check(!GameStatsManager.Instance.GetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE),
            "aborted punchout terminal does not set ITEMSPECIFIC_BOXING_GLOVE");
        GameStatsManager.Instance = null;
        client.HandleMinigameAuthority(MinigameAuthorityWire.BuildTerminal(42, 216, MinigameKind.Punchout,
            MinigameOutcome.PunchoutWin, 0, 0, 14, 1, null));
        GameStatsManager.Instance = new GameStatsManager();
        client.ClearMinigameAuthority(true);
    }

    private static void SourceCollectionsAreReferencesOnly()
    {
        EtgMultiplayerPlugin plugin = Plugin();
        tk2dSpriteCollectionData collection = Collection("source-punch-player", 1);
        GameObject prefab = new GameObject("punchout-prefab");
        tk2dSprite.AddComponent(prefab, collection, 0);
        PunchoutController source = prefab.AddComponent<PunchoutController>();
        source.UiPanel = new GameObject("source-ui").AddComponent<dfPanel>();
        source.UiPanel.gameObject.SetActive(false);
        SetField(plugin, "minigameSourcePrefab", prefab);
        int instances = UnityEngine.Object.instancesCreated;
        object resolved = Invoke(plugin, "ResolveMinigameCollection", BossChildrenWire.Key(collection.name));
        Check(object.ReferenceEquals(resolved, collection)
            && UnityEngine.Object.instancesCreated == instances,
            "source collection discovery uses the prefab reference without native instantiation");
        Check(object.ReferenceEquals(Invoke(plugin, "PunchoutSource"), source)
            && !source.UiPanel.gameObject.activeSelf,
            "reading the native source never activates its serialized UI prefab");
    }

    private static void CollectionCacheRetainsAndSkipsRescan()
    {
        EtgMultiplayerPlugin client = Plugin();
        client.IsClient = true;
        client.hosting = false;
        tk2dSpriteCollectionData alpha = Collection("punch-cache-alpha", 2);
        tk2dSpriteCollectionData beta = Collection("punch-cache-beta", 2);
        tk2dSpriteCollectionData gamma = Collection("punch-cache-gamma", 2);
        Resources.LoadedObjects = new UnityEngine.Object[] { alpha, beta, gamma };
        Resources.FindAllCalls = 0;
        Time.unscaledTime = 1f;
        object resolvedAlpha = Invoke(client, "ResolveMinigameCollection", BossChildrenWire.Key(alpha.name));
        Check(object.ReferenceEquals(resolvedAlpha, alpha) && Resources.FindAllCalls == 1,
            "first cache miss scans loaded sprite collections once");
        Time.unscaledTime = 2.5f;
        object resolvedBeta = Invoke(client, "ResolveMinigameCollection", BossChildrenWire.Key(beta.name));
        object resolvedAlphaAgain = Invoke(client, "ResolveMinigameCollection", BossChildrenWire.Key(alpha.name));
        Check(object.ReferenceEquals(resolvedBeta, beta)
            && object.ReferenceEquals(resolvedAlphaAgain, alpha)
            && Resources.FindAllCalls == 1,
            "loaded collections are retained in cache without clearing or rescanning");
    }

    private static PunchoutController RealisticPunchoutPrefab(tk2dSpriteCollectionData playerCollection,
        tk2dSpriteCollectionData ratCollection, tk2dSpriteCollectionData arenaCollection)
    {
        PunchoutController prefab = Punchout(0, playerCollection, ratCollection);
        prefab.transform.position = new Vector3(0f, 0f, 0f);
        prefab.Opponent.sprite.transform.position = new Vector3(15f, 10f, 0f);
        prefab.Player.sprite.transform.position = new Vector3(15f, 6f, 0f);
        GameObject uiRoot = prefab.UiPanel.gameObject;
        uiRoot.SetActive(false);
        GameObject playerGroup = new GameObject("PlayerGroup");
        playerGroup.transform.SetParent(uiRoot.transform, false);
        GameObject playerFillGo = new GameObject("FillBar");
        playerFillGo.transform.SetParent(playerGroup.transform, false);
        dfSprite playerFill = playerFillGo.AddComponent<dfSprite>();
        GameObject playerPortraitGo = new GameObject("Portrait");
        playerPortraitGo.transform.SetParent(playerGroup.transform, false);
        dfSprite playerPortrait = playerPortraitGo.AddComponent<dfSprite>();
        GameObject ratGroup = new GameObject("RatGroup");
        ratGroup.transform.SetParent(uiRoot.transform, false);
        GameObject ratFillGo = new GameObject("FillBar");
        ratFillGo.transform.SetParent(ratGroup.transform, false);
        dfSprite ratFill = ratFillGo.AddComponent<dfSprite>();
        GameObject ratPortraitGo = new GameObject("Portrait");
        ratPortraitGo.transform.SetParent(ratGroup.transform, false);
        dfSprite ratPortrait = ratPortraitGo.AddComponent<dfSprite>();
        prefab.Player.HealthBarUI = playerFill;
        prefab.Player.PlayerUiSprite = playerPortrait;
        prefab.Opponent.HealthBarUI = ratFill;
        prefab.Opponent.RatUiSprite = ratPortrait;
        GameObject arenaGo = new GameObject("arena");
        arenaGo.transform.SetParent(prefab.transform, false);
        arenaGo.transform.position = new Vector3(0f, 0f, 0f);
        tk2dSprite.AddComponent(arenaGo, arenaCollection, 0);
        arenaGo.AddComponent<BoxCollider2D>();
        return prefab;
    }

    private static void HudBindingArenaCameraAndResultAutoDismiss()
    {
        EtgMultiplayerPlugin host = Plugin();
        tk2dSpriteCollectionData playerCollection = Collection("realistic-player", 2);
        tk2dSpriteCollectionData ratCollection = Collection("realistic-rat", 2);
        tk2dSpriteCollectionData arenaCollection = Collection("realistic-arena", 2);
        PunchoutController sourcePrefab = RealisticPunchoutPrefab(playerCollection, ratCollection, arenaCollection);
        PunchoutController active = RealisticPunchoutPrefab(playerCollection, ratCollection, arenaCollection);
        active.Player.PlayerID = 1;
        active.Player.Stars = 2;
        active.Player.Health = 50f;
        active.Opponent.Health = 25f;
        active.HideUiAmount = 0f;
        active.Player.sprite.transform.position = new Vector3(115f, 106f, 0f);
        active.Opponent.sprite.transform.position = new Vector3(115f, 110f, 0f);
        Invoke(host, "HandlePunchoutInit", active);
        byte[] initial = host.packets[0];

        EtgMultiplayerPlugin client = Plugin();
        client.IsClient = true;
        client.hosting = false;
        client.mySlot = 3;
        AIActor ratPrefab = new GameObject("rat-prefab").AddComponent<AIActor>();
        ratPrefab.gameObject.AddComponent<MetalGearRatDeathController>().PunchoutMinigamePrefab = sourcePrefab.gameObject;
        EnemyDatabase.Prefabs["4d164ba3f62648809a4a82c90fc22cae"] = ratPrefab;

        client.HandleMinigameAuthority(initial);
        object view = Field<object>(client, "minigameView");
        dfSprite playerHealth = Field<dfSprite>(view, "playerHealth");
        dfSprite ratHealth = Field<dfSprite>(view, "ratHealth");
        dfSprite playerPortrait = Field<dfSprite>(view, "playerPortrait");
        dfSprite ratPortrait = Field<dfSprite>(view, "ratPortrait");
        dfLabel stars = Field<dfLabel>(view, "stars");
        dfLabel role = Field<dfLabel>(view, "role");
        Check(playerHealth != null && ratHealth != null && playerPortrait != null && ratPortrait != null
            && !object.ReferenceEquals(playerHealth, ratHealth)
            && !object.ReferenceEquals(playerPortrait, ratPortrait),
            "UiPanel relative paths disambiguate colliding child sprite names");
        Check(Math.Abs(playerHealth.FillAmount - 0.5f) < 0.01f
            && Math.Abs(ratHealth.FillAmount - 0.25f) < 0.01f
            && playerPortrait.SpriteName == "punch_player_health_hunter_002"
            && ratPortrait.SpriteName == "punch_boss_health_rat_001",
            "bound HUD health bars and portraits reflect live snapshot values");
        Check(stars != null && stars.Text == "STARS 2/3" && role != null && role.Text == "SPECTATING P1",
            "HUD displays player star count and current spectator/turn status");

        GameObject arena = Field<GameObject>(view, "arena");
        Check(arena != null && arena.activeSelf && Math.Abs(arena.transform.position.x - 100f) < 0.01f
            && Math.Abs(arena.transform.position.y - 100f) < 0.01f,
            "client clones arena background and aligns it to live sprite world anchor");
        Check(arena.GetComponent<BoxCollider2D>() == null || arena.GetComponent<BoxCollider2D>().destroyed,
            "arena clone strips collider scripts while keeping visual sprites");
        Check(Minimap.Instance.TemporarilyPreventMinimap
            && GameUIRoot.Instance.hiddenCoreReasons.Contains("etgm-punchout")
            && !GameUIRoot.Instance.lowerPanelsVisible
            && GameManager.Instance.MainCameraController.manualControl
            && GameManager.Instance.MainCameraController.LockToRoom
            && Math.Abs(GameManager.Instance.MainCameraController.zoomScale - 1.6f) < 0.01f,
            "client punchout locks zoomed camera and hides CoreUI and minimap");

        active.Opponent.sprite.transform.position = new Vector3(115f, 85f, 0f);
        active.Player.sprite.transform.position = new Vector3(115f, 81f, 0f);
        host.TickMinigameAuthority(0.05f);
        client.HandleMinigameAuthority(host.packets[host.packets.Count - 1]);
        Check(Math.Abs(arena.transform.position.y - 75f) < 0.01f,
            "arena and camera follow InitPunchout -25f relocation");

        byte[] turnPacket = MinigameAuthorityWire.BuildState(55, 216, MinigameKind.Punchout,
            1, 3, 7, 2, 15, 0, 0, 1, 1, 50f, 25f, 100f, MinigameAuthorityWire.ReadSnapshot(initial));
        client.HandleMinigameAuthority(turnPacket);
        Check(role.Text == "YOUR TURN (P4)", "role HUD label updates when local slot gains control");

        client.HandleMinigameAuthority(MinigameAuthorityWire.BuildTerminal(56, 216, MinigameKind.Punchout,
            MinigameOutcome.PunchoutWin, 3, 3, 7, 6, new[] { 17 }));
        Check(!Minimap.Instance.TemporarilyPreventMinimap
            && GameUIRoot.Instance.hiddenCoreReasons.Count == 0
            && GameUIRoot.Instance.lowerPanelsVisible
            && !GameManager.Instance.MainCameraController.manualControl
            && !GameManager.Instance.MainCameraController.LockToRoom
            && Math.Abs(GameManager.Instance.MainCameraController.zoomScale - 1f) < 0.01f,
            "terminal restores client camera, CoreUI and minimap");

        dfLabel resultLabel = Field<dfLabel>(client, "minigameResultLabel");
        Check(resultLabel != null && resultLabel.IsVisible, "terminal creates visible result label");
        client.TickMinigameAuthority(2.5f);
        Check(Field<dfLabel>(client, "minigameResultLabel") != null && !resultLabel.gameObject.destroyed,
            "result label stays visible before 5 second timeout");
        client.TickMinigameAuthority(2.6f);
        Check(Field<dfLabel>(client, "minigameResultLabel") == null && resultLabel.gameObject.destroyed,
            "result label auto-dismisses after 5 seconds even after minigame becomes inactive");
    }

    private static void HostSkipsZeroCollectionTicksAndBroadcasts30Hz()
    {
        EtgMultiplayerPlugin host = Plugin();
        PunchoutController controller = Punchout(0, Collection("p-host", 1), Collection("r-host", 1));
        Invoke(host, "HandlePunchoutInit", controller);
        int count = host.packets.Count;
        controller.Player.sprite.Collection = null;
        host.TickMinigameAuthority(0.04f);
        Check(host.packets.Count == count, "periodic host tick skips uninitialized Collection == 0 frames");
        controller.Player.sprite.Collection = Collection("p-host-ready", 1);
        host.TickMinigameAuthority(0.035f);
        Check(host.packets.Count == count + 1, "periodic host tick resumes at ~30Hz once collections are valid");
    }

    public static int Main()
    {
        try
        {
            PhaseRotation();
            AssignedSlotActionsAreConsumedOnce();
            TerminalWaitsForActualTeardown();
            DisconnectRebuildsOnlyActualRoster();
            ClientUsesPureSpritesAndPreservesOutcome();
            SourceCollectionsAreReferencesOnly();
            CollectionCacheRetainsAndSkipsRescan();
            HudBindingArenaCameraAndResultAutoDismiss();
            HostSkipsZeroCollectionTicksAndBroadcasts30Hz();
            Console.WriteLine("MINIGAME_AUTHORITY_RUNTIME PASS checks=" + checks);
            return 0;
        }
        catch (Exception error)
        {
            Exception detail = error.InnerException ?? error;
            Console.Error.WriteLine("MINIGAME_AUTHORITY_RUNTIME FAIL checks=" + checks
                + " " + detail.GetType().Name + ": " + detail.Message);
            return 1;
        }
    }
}

