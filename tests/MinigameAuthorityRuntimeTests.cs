using System;
using System.Collections.Generic;
using System.Linq;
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
        public static T FindObjectOfType<T>() where T : class
        {
            if (typeof(T) == typeof(MetalGearRatRoomController))
                return MetalGearRatRoomController.ActiveRoom as T;
            return null;
        }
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
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }

    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
    }

    public struct Color
    {
        public static Color white { get { return new Color(); } }
    }

    public static class Time { public static float unscaledTime; public static float timeScale = 1f; }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }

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
    public enum CellType { FLOOR, WALL, PIT }
    public class CellData
    {
        public CellType type;
        public bool isOccupied, containsTrap, isExitCell;
        public RoomHandler parentRoom;
    }
    public class DungeonData
    {
        private readonly CellData[,] cells = new CellData[256, 256];
        public DungeonData(RoomHandler room)
        {
            room.area.basePosition = new IntVector2(0, 0);
            room.area.dimensions = new IntVector2(256, 256);
            for (int column = 0; column < 256; column++)
                for (int row = 0; row < 256; row++)
                    cells[column, row] = new CellData { type = CellType.FLOOR, parentRoom = room };
        }
        public bool CheckInBoundsAndValid(int column, int row) { return column >= 0 && row >= 0 && column < 256 && row < 256; }
        public CellData this[int column, int row] { get { return cells[column, row]; } }
    }
    public class Dungeon { public DungeonData data; }
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public readonly List<IPlayerInteractable> registeredInteractables = new List<IPlayerInteractable>();
        public IntVector2 GetCenteredVisibleClearSpot(int x, int y, out bool success, bool restrictive)
        {
            success = true;
            return new IntVector2(area.basePosition.x + 10, area.basePosition.y + 10);
        }
        public void RegisterInteractable(IPlayerInteractable item) { registeredInteractables.Add(item); }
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
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public static IntVector2 operator +(IntVector2 a, IntVector2 b) { return new IntVector2(a.x + b.x, a.y + b.y); }
    public static IntVector2 operator -(IntVector2 a, IntVector2 b) { return new IntVector2(a.x - b.x, a.y - b.y); }
}

public static class IntVector2Extensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 position)
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.Dungeon == null || manager.Dungeon.data == null) return null;
        int column = Mathf.FloorToInt(position.x), row = Mathf.FloorToInt(position.y);
        return manager.Dungeon.data.CheckInBoundsAndValid(column, row) ? manager.Dungeon.data[column, row].parentRoom : null;
    }
}

public interface IPlayerInteractable { }

public class TalkDoerLite : Component, IPlayerInteractable { }
public class DungeonPlaceableBehaviour : Component, IPlayerInteractable { }

public static class GameObjectExtensions
{
    public static T[] GetInterfacesInChildren<T>(this GameObject go) where T : class
    {
        return go == null ? new T[0] : go.GetComponentsInChildren<T>(true);
    }
}

public static class DungeonPlaceableUtility
{
    public static readonly List<GameObject> Spawned = new List<GameObject>();
    public static GameObject InstantiateDungeonPlaceable(GameObject prefab, RoomHandler room,
        IntVector2 pos, bool deferConfiguration)
    {
        if (prefab == null) return null;
        GameObject clone = prefab.Clone(prefab.name);
        Spawned.Add(clone);
        return clone;
    }
}

public class MetalGearRatRoomController : Component
{
    public static MetalGearRatRoomController ActiveRoom;
    public bool destroyedRoom;
    public bool pitfallsEnabled = true;
    public int enablePitfallsCalls;
    public void TransformToDestroyedRoom() { destroyedRoom = true; pitfallsEnabled = true; }
    public void EnablePitfalls(bool value) { pitfallsEnabled = value; enablePitfallsCalls++; }
}

public class HealthHaver : Component
{
    public bool IsDead;
}

public static class GlobalItemIds
{
    public const int RatKey = 727;
    public const int GlassGuonStone = 565;
}

public static class PickupObjectDatabase
{
    public static Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static readonly List<int> Lookups = new List<int>();
    public static PickupObject GetById(int id)
    {
        Lookups.Add(id);
        PickupObject obj;
        return Items.TryGetValue(id, out obj) ? obj : null;
    }
}

public static class LootEngine
{
    public sealed class SpawnRecord
    {
        public GameObject Item;
        public Vector3 Position;
    }
    public static readonly List<SpawnRecord> Spawned = new List<SpawnRecord>();
    public static Component SpawnItem(GameObject item, Vector3 position, Vector2 forceDirection, float force)
    {
        Spawned.Add(new SpawnRecord { Item = item, Position = position });
        return null;
    }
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
    public tk2dSprite CoopCultist;
    public DungeonPlaceableBehaviour PlayerLostNotePrefab;
    public TalkDoerLite PlayerWonRatNPC;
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
    public int teardownCalls;
    public void TeardownPunchout()
    {
        EtgMultiplayer.EtgMultiplayerPlugin.MinigamePunchoutTeardownPrefix(this);
        teardownCalls++;
        EtgMultiplayer.EtgMultiplayerPlugin.MinigamePunchoutTeardownPostfix(this);
    }
    private void PlaceNPC() { }
    private void PlaceNote(GameObject notePrefab) { }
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

public class PickupObject : Component
{
    public int PickupObjectId;
    public static bool RatBeatenAtPunchout;
}

public class Gun : PickupObject { }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }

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
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers = new PlayerController[0];
    public CameraController MainCameraController = new CameraController();
    public bool IsLoadingLevel;
    public bool IsPaused;
    public Dungeon Dungeon;
}

public class PlayerController : Component
{
    public bool IsGhost;
    public HealthHaver healthHaver;
    public RoomHandler CurrentRoom;
    public Vector3 lastWarpedTo;
    public int warpCount;
    public readonly HashSet<string> inputOverrides = new HashSet<string>();
    public void SetInputOverride(string reason) { inputOverrides.Add(reason); }
    public void ClearInputOverride(string reason) { inputOverrides.Remove(reason); }
    public void WarpToPoint(Vector3 target) { lastWarpedTo = target; warpCount++; transform.position = target; }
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

public struct PeerHandle { public int id; }

namespace EtgMultiplayer
{
public partial class EtgMultiplayerPlugin
{
    public int hostFloorCounter = 1;
    public static EtgMultiplayerPlugin Instance;
    public bool IsClient, hosting, localDowned, sessionStarted = true;
    private bool applicationQuitting;
    public byte mySlot;
    public int sent;
    public byte connectedMask = 15;
    public readonly List<byte[]> packets = new List<byte[]>();
    private const byte ProtocolRevision = WireProtocol.Revision;
    private const int MaxPeers = 3;
    private PeerHandle manualPeer;
    private sealed class Peer { public int assignedSlot; public bool transportRecoveryPending; public PeerHandle handle; }
    private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
    public readonly List<PeerHandle> worldUnicasts = new List<PeerHandle>();
    public void AttachPeer(int slot, int id, bool recovering = false)
    {
        PeerHandle handle = new PeerHandle { id = id };
        peers[handle] = new Peer { assignedSlot = slot, handle = handle, transportRecoveryPending = recovering };
    }
    private bool BroadcastWorldPacket(byte[] packet) { sent++; packets.Add(packet); return true; }
    private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent++; packets.Add(packet); worldUnicasts.Add(peer); }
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

    private const int HostAntler = 931, HostBell = 1271, ClientAntler = HostBell, ClientBell = HostAntler;

    private static EtgMultiplayerPlugin Plugin(bool swappedRewards = false)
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
        RoomHandler rewardRoom = new RoomHandler();
        GameManager.Instance.PrimaryPlayer.CurrentRoom = rewardRoom;
        GameManager.Instance.Dungeon = new Dungeon { data = new DungeonData(rewardRoom) };
        GameStatsManager.Instance = new GameStatsManager();
        GameManager.Instance.AllPlayers = new[] { GameManager.Instance.PrimaryPlayer };
        GameUIRoot.HasInstance = true;
        GameUIRoot.Instance = new GameUIRoot {
            Manager = new GameObject("ui-manager").AddComponent<dfGUIManager>()
        };
        Minimap.HasInstance = true;
        Minimap.Instance = new Minimap();
        EnemyDatabase.Prefabs.Clear();
        MetalGearRatRoomController.ActiveRoom = null;
        LootEngine.Spawned.Clear();
        // Distinct native prefab objects per installation, including the old fixture's reward at 101
        // (a stock database hole). Use the product catalog and wire-map builder, not a test converter.
        PickupObjectDatabase.Lookups.Clear();
        PickupObjectDatabase.Items = new Dictionary<int, PickupObject>();
        int antler = swappedRewards ? ClientAntler : HostAntler, bell = swappedRewards ? ClientBell : HostBell;
        var catalog = new CompatPickupCatalog();
        var installed = new PickupObject[Math.Max(antler, bell) + 1];
        foreach (int id in new[] { 17, 18, 42, 101, GlobalItemIds.RatKey, GlobalItemIds.GlassGuonStone, antler, bell })
        {
            string key = id == antler ? "boxing:antler" : id == bell ? "boxing:bell" : id == 101 ? "boxing:old-reward" : null;
            if (key != null && !catalog.Register(key, id)) throw new Exception("Invalid fixture key " + key);
            var item = new GameObject(key ?? ("stock-" + id)).AddComponent<PickupObject>();
            item.PickupObjectId = id;
            PickupObjectDatabase.Items[id] = installed[id] = item;
        }
        SetField(plugin, "pickupWireMap", CompatPickupWireMap.Build(installed.ToList(), catalog));
        PickupObject.RatBeatenAtPunchout = false;
        DungeonPlaceableUtility.Spawned.Clear();
        Resources.LoadedObjects = new UnityEngine.Object[0];
        Resources.FindAllCalls = 0;
        Time.unscaledTime = 0f;
        return plugin;
    }

    private static EtgMultiplayerPlugin LegacyPlugin()
    {
        EtgMultiplayerPlugin plugin = Plugin();
        SetField(plugin, "parallelPunchoutMode", false);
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
        EtgMultiplayerPlugin plugin = LegacyPlugin();
        tk2dSpriteCollectionData player = Collection("punch-player", 1);
        tk2dSpriteCollectionData rat = Collection("punch-rat", 1);
        PunchoutController controller = Punchout(0, player, rat);
        Invoke(plugin, "HandlePunchoutInit", controller);
        Check(plugin.packets.Count == 1 && MinigameAuthorityWire.Valid(plugin.packets[0], WireProtocol.Revision),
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
        EtgMultiplayerPlugin plugin = LegacyPlugin();
        PunchoutController controller = Punchout(0, Collection("player", 1), Collection("rat", 1));
        Invoke(plugin, "HandlePunchoutInit", controller);
        controller.Opponent.Phase = 1;
        plugin.TickMinigameAuthority(0.2f);
        byte round = State(plugin).Round;
        byte[] punch = MinigameAuthorityWire.BuildAction(30, WireProtocol.Revision, MinigameKind.Punchout,
            1, 1 << 4, round);
        plugin.HandleMinigameAction(punch, 2);
        Check(!Field<bool[]>(plugin, "minigamePressed")[4],
            "packet slot cannot override the connection assigned slot");
        plugin.HandleMinigameAction(punch, 1);
        plugin.HandleMinigameAction(MinigameAuthorityWire.BuildAction(31, WireProtocol.Revision, MinigameKind.Punchout,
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
        plugin.HandleMinigameAction(MinigameAuthorityWire.BuildAction(32, WireProtocol.Revision, MinigameKind.Punchout,
            1, 1 << 3, round), 1);
        controller.Opponent.Phase = 2;
        plugin.TickMinigameAuthority(0.2f);
        plugin.HandleMinigameAction(MinigameAuthorityWire.BuildAction(33, WireProtocol.Revision, MinigameKind.Punchout,
            2, 1 << 4, State(plugin).Round), 2);
        result = true;
        EtgMultiplayerPlugin.MinigamePunchoutInputPostfix(controller.Player, new object[] { 3 }, ref result);
        Check(!result, "an unconsumed prior-controller press cannot leak into the next native phase");
    }

    private static void TerminalWaitsForActualTeardown()
    {
        EtgMultiplayerPlugin plugin = LegacyPlugin();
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
        Check(MinigameAuthorityWire.Valid(terminal, WireProtocol.Revision)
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
        EtgMultiplayerPlugin plugin = LegacyPlugin();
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
        Check(MinigameAuthorityWire.Valid(current, WireProtocol.Revision) && current[6] == 13 && current[18] == 12,
            "host state publishes the rebuilt connected and spectator masks");
    }

    private static void ClientUsesPureSpritesAndPreservesOutcome()
    {
        EtgMultiplayerPlugin host = LegacyPlugin();
        tk2dSpriteCollectionData playerCollection = Collection("punch-player", 1);
        tk2dSpriteCollectionData ratCollection = Collection("punch-rat", 1);
        PunchoutController controller = Punchout(0, playerCollection, ratCollection);
        controller.HideUiAmount = 1f;
        controller.Player.sprite.transform.position = new Vector3(12f, 13f, 14f);
        controller.Player.sprite.FlipX = true;
        Invoke(host, "HandlePunchoutInit", controller);
        byte[] snapshot = host.packets[0];
        EtgMultiplayerPlugin client = LegacyPlugin();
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
        byte[] hiddenState = MinigameAuthorityWire.BuildState(39, WireProtocol.Revision, MinigameKind.Punchout,
            1, 0, 14, 1, 15, 0, 0, 1, 1, 100f, 100f, 120f, hidden);
        client.HandleMinigameAuthority(hiddenState);
        object opponentView = Field<object>(view, "opponent");
        Check(!sprite.renderer.enabled && !Field<tk2dSprite>(opponentView, "sprite").renderer.enabled,
            "host dual-invisible state hides both existing pure sprites rather than only HUD");
        byte[] terminal = MinigameAuthorityWire.BuildTerminal(40, WireProtocol.Revision, MinigameKind.Punchout,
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
        client.HandleMinigameAuthority(MinigameAuthorityWire.BuildTerminal(41, WireProtocol.Revision, MinigameKind.Punchout,
            MinigameOutcome.Aborted, 255, 2, 11, 0, null));
        Check(!GameStatsManager.Instance.GetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE),
            "aborted punchout terminal does not set ITEMSPECIFIC_BOXING_GLOVE");
        GameStatsManager.Instance = null;
        client.HandleMinigameAuthority(MinigameAuthorityWire.BuildTerminal(42, WireProtocol.Revision, MinigameKind.Punchout,
            MinigameOutcome.PunchoutWin, 0, 0, 14, 1, null));
        GameStatsManager.Instance = new GameStatsManager();
        client.ClearMinigameAuthority(true);
    }

    private static void SourceCollectionsAreReferencesOnly()
    {
        EtgMultiplayerPlugin plugin = LegacyPlugin();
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
        EtgMultiplayerPlugin client = LegacyPlugin();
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
        EtgMultiplayerPlugin host = LegacyPlugin();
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

        EtgMultiplayerPlugin client = LegacyPlugin();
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

        byte[] turnPacket = MinigameAuthorityWire.BuildState(55, WireProtocol.Revision, MinigameKind.Punchout,
            1, 3, 7, 2, 15, 0, 0, 1, 1, 50f, 25f, 100f, MinigameAuthorityWire.ReadSnapshot(initial));
        client.HandleMinigameAuthority(turnPacket);
        Check(role.Text == "YOUR TURN (P4)", "role HUD label updates when local slot gains control");

        client.HandleMinigameAuthority(MinigameAuthorityWire.BuildTerminal(56, WireProtocol.Revision, MinigameKind.Punchout,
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
        EtgMultiplayerPlugin host = LegacyPlugin();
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

    private static PunchoutController SetupParallelEnvironment(EtgMultiplayerPlugin plugin,
        MetalGearRatRoomController room, out AIActor ratPrefab)
    {
        tk2dSpriteCollectionData playerCollection = Collection("parallel-player", 1);
        tk2dSpriteCollectionData ratCollection = Collection("parallel-rat", 1);
        PunchoutController sourcePrefab = Punchout(0, playerCollection, ratCollection);
        sourcePrefab.CoopCultist = tk2dSprite.AddComponent(new GameObject("cultist"), playerCollection, 0);
        sourcePrefab.CoopCultist.gameObject.SetActive(false);
        sourcePrefab.PlayerWonRatNPC = new GameObject("rat-won-npc").AddComponent<TalkDoerLite>();
        sourcePrefab.PlayerLostNotePrefab = new GameObject("rat-lost-note").AddComponent<DungeonPlaceableBehaviour>();
        ratPrefab = new GameObject("rat-prefab").AddComponent<AIActor>();
        ratPrefab.gameObject.AddComponent<MetalGearRatDeathController>().PunchoutMinigamePrefab = sourcePrefab.gameObject;
        EnemyDatabase.Prefabs["4d164ba3f62648809a4a82c90fc22cae"] = ratPrefab;
        MetalGearRatRoomController.ActiveRoom = room;
        PickupObject ratKey = new GameObject("rat-key").AddComponent<PickupObject>();
        ratKey.PickupObjectId = GlobalItemIds.RatKey;
        PickupObjectDatabase.Items[GlobalItemIds.RatKey] = ratKey;
        PickupObject rewardA = new GameObject("reward-101").AddComponent<PickupObject>();
        rewardA.PickupObjectId = 101;
        PickupObjectDatabase.Items[101] = rewardA;
        GameManager.Instance.PrimaryPlayer.healthHaver = new GameObject("hh").AddComponent<HealthHaver>();
        return sourcePrefab;
    }

    private static void ParallelIneligiblePlayersSkip()
    {
        foreach (string condition in new[] { "downed", "ghost", "dead", "missing" })
        {
            EtgMultiplayerPlugin host = Plugin();
            host.connectedMask = 3;
            MetalGearRatRoomController room = new GameObject("skip-room").AddComponent<MetalGearRatRoomController>();
            AIActor rat;
            PunchoutController fight = SetupParallelEnvironment(host, room, out rat);
            host.localDowned = condition == "downed";
            GameManager.Instance.PrimaryPlayer.IsGhost = condition == "ghost";
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = condition == "dead";
            if (condition == "missing") GameManager.Instance.PrimaryPlayer = null;
            Invoke(host, "HandlePunchoutInit", fight);
            ParallelPunchoutState state = Field<ParallelPunchoutState>(host, "parallelPunchoutState");
            Check(Field<PunchoutController>(host, "parallelPunchoutLocal") == null && fight.teardownCalls == 1,
                "ineligible host tears down own fight: " + condition);
            ParallelPunchoutStatus status = MinigameAuthorityWire.ReadParallelStatus(host.packets.Last());
            ParallelPunchoutSlotRecord[] slots = Field<ParallelPunchoutSlotRecord[]>(state, "slots");
            Check(status.DoneMask == 1 && slots[0].Skipped && slots[0].Finished
                && !state.AllDone && state.ParticipantMask == 3,
                "ineligible host reports finished while living client remains: " + condition);
            byte[] start = host.packets[0];
            Check(start[13] == (byte)MinigameFrame.ParallelStart && host.IsParallelPunchoutPitfallHeld(),
                "ineligible host still broadcasts start and holds pitfall: " + condition);

            EtgMultiplayerPlugin client = Plugin();
            client.IsClient = true; client.hosting = false; client.mySlot = 1;
            SetupParallelEnvironment(client, room, out rat);
            client.HandleMinigameAuthority(start);
            Check(Field<PunchoutController>(client, "parallelPunchoutLocal") != null,
                "living client starts despite host ineligibility: " + condition);
            host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(10, WireProtocol.Revision,
                new ParallelPunchoutReport { SessionId = state.SessionId, Slot = 1,
                    Flags = MinigameAuthorityWire.ReportFlagFinished, Outcome = MinigameOutcome.PunchoutWin,
                    Phase = 3, HealthPct = 100, KeysDropped = 0 }), 1);
            Check(!host.IsParallelPunchoutActive(), "skipped host does not block settlement: " + condition);

            client = Plugin(); client.IsClient = true; client.hosting = false; client.mySlot = 1;
            SetupParallelEnvironment(client, room, out rat);
            client.localDowned = condition == "downed";
            GameManager.Instance.PrimaryPlayer.IsGhost = condition == "ghost";
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = condition == "dead";
            if (condition == "missing") GameManager.Instance.PrimaryPlayer = null;
            int initialized = PunchoutController.nativeInitializations;
            client.HandleMinigameAuthority(start);
            ParallelPunchoutReport report = MinigameAuthorityWire.ReadParallelReport(client.packets.Last());
            Check(Field<PunchoutController>(client, "parallelPunchoutLocal") == null
                && PunchoutController.nativeInitializations == initialized
                && report.Flags == (MinigameAuthorityWire.ReportFlagFinished | MinigameAuthorityWire.ReportFlagSkipped)
                && report.Outcome == MinigameOutcome.Aborted,
                "ineligible client skips native fight and reports finished: " + condition);
            int count = client.packets.Count;
            client.HandleMinigameAuthority(start);
            Check(client.packets.Count == count, "duplicate start does not reenter skipped client: " + condition);
            client.TickMinigameAuthority(1.1f);
            Check(client.packets.Count > count && MinigameAuthorityWire.ReadParallelReport(client.packets.Last()).Flags == report.Flags,
                "skipped client retries terminal report: " + condition);
        }
    }

    private static void ParallelTwoPlayerBestKeyWinsAndSpawnsOnce()
    {
        EtgMultiplayerPlugin host = Plugin();
        host.connectedMask = 3;
        MetalGearRatRoomController hostRoom = new GameObject("host-rat-room").AddComponent<MetalGearRatRoomController>();
        hostRoom.transform.position = new Vector3(100f, 200f, 0f);
        AIActor hostRat;
        PunchoutController hostFight = SetupParallelEnvironment(host, hostRoom, out hostRat);
        PunchoutController hostLocal = Punchout(0, Collection("p0", 1), Collection("r0", 1));
        hostLocal.CoopCultist = tk2dSprite.AddComponent(new GameObject("host-cultist"), Collection("p0", 1), 0);
        hostLocal.PlayerWonRatNPC = hostFight.PlayerWonRatNPC;
        hostLocal.PlayerLostNotePrefab = hostFight.PlayerLostNotePrefab;

        Invoke(host, "HandlePunchoutInit", hostLocal);
        Check(host.IsParallelPunchoutActive() && host.IsParallelPunchoutPitfallHeld() && !hostRoom.pitfallsEnabled,
            "host parallel punchout activates and holds mech pitfall closed");
        Check(hostLocal.CoopCultist.gameObject.activeSelf, "multiplayer parallel fight activates CoopCultist");

        byte[] startPacket = host.packets[0];
        Check(MinigameAuthorityWire.Valid(startPacket, WireProtocol.Revision)
            && startPacket[13] == (byte)MinigameFrame.ParallelStart,
            "host broadcasts ParallelStart packet on init");

        // Host finishes early by losing with 2 keys.
        EtgMultiplayerPlugin.MinigamePunchoutLosePostfix(hostLocal);
        Check(!EtgMultiplayerPlugin.MinigamePunchoutPlaceNotePrefix(hostLocal),
            "losers PlaceNote is suppressed before team settlement");
        hostLocal.Opponent.NumKeysDropped = 2;
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPrefix(hostLocal);
        Check(hostLocal.Opponent.NumKeysDropped == 0,
            "host local teardown suppresses vanilla duplicate key drop");
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPostfix(hostLocal);
        Check(host.IsParallelPunchoutPitfallHeld() && LootEngine.Spawned.Count == 0
            && Field<dfLabel>(host, "parallelWaitingLabel") != null,
            "host waits with pitfall closed and zero early loot until client finishes");

        // Client runs locally with zero latency and finishes later winning with 6 keys + reward 101.
        EtgMultiplayerPlugin client = Plugin();
        client.IsClient = true;
        client.hosting = false;
        client.mySlot = 1;
        MetalGearRatRoomController clientRoom = new GameObject("client-rat-room").AddComponent<MetalGearRatRoomController>();
        clientRoom.transform.position = new Vector3(100f, 200f, 0f);
        AIActor clientRat;
        SetupParallelEnvironment(client, clientRoom, out clientRat);
        int initBefore = PunchoutController.nativeInitializations;
        client.HandleMinigameAuthority(startPacket);
        PunchoutController clientLocal = Field<PunchoutController>(client, "parallelPunchoutLocal");
        Check(clientLocal != null && PunchoutController.nativeInitializations == initBefore + 1
            && clientRoom.destroyedRoom && !clientRoom.pitfallsEnabled,
            "client starts local zero-latency PunchoutController and holds client pitfall");

        EtgMultiplayerPlugin.MinigamePunchoutWinPostfix(clientLocal);
        Check(!EtgMultiplayerPlugin.MinigamePunchoutPlaceNpcPrefix(clientLocal),
            "winner PlaceNPC is suppressed until team settlement");
        clientLocal.Opponent.NumKeysDropped = 6;
        clientLocal.Opponent.DroppedRewardIds.Add(101);
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPrefix(clientLocal);
        Check(clientLocal.Opponent.NumKeysDropped == 0 && clientLocal.Opponent.DroppedRewardIds.Count == 0,
            "client local teardown suppresses vanilla duplicate drops");
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPostfix(clientLocal);

        byte[] reportPacket = client.packets[client.packets.Count - 1];
        Check(reportPacket[13] == (byte)MinigameFrame.ParallelReport
            && MinigameAuthorityWire.ReadParallelReport(reportPacket).KeysDropped == 6,
            "client reports finished win and 6 keys");

        // Host receives client report and settles once for team.
        MetalGearRatRoomController.ActiveRoom = hostRoom;
        DungeonPlaceableUtility.Spawned.Clear();
        host.HandleMinigameAction(reportPacket, 1);
        Check(!host.IsParallelPunchoutActive() && !host.IsParallelPunchoutPitfallHeld() && hostRoom.pitfallsEnabled,
            "host settlement opens pitfall to reward room");
        Check(LootEngine.Spawned.Count == 7,
            "host spawns team-best 6 rat keys plus 1 pooled reward once via LootEngine");
        Check(DungeonPlaceableUtility.Spawned.Count == 1
            && DungeonPlaceableUtility.Spawned[0].name == "rat-won-npc",
            "host spawns WonNPC once at team settlement");

        byte[] terminalPacket = host.packets[host.packets.Count - 1];
        Check(terminalPacket[13] == (byte)MinigameFrame.ParallelTerminal
            && MinigameAuthorityWire.ReadParallelTerminal(terminalPacket).TeamKeys == 6,
            "host broadcasts ParallelTerminal with 6 team keys");

        // Client applies terminal cleanly without double-spawning LootEngine items.
        MetalGearRatRoomController.ActiveRoom = clientRoom;
        LootEngine.Spawned.Clear();
        DungeonPlaceableUtility.Spawned.Clear();
        client.HandleMinigameAuthority(terminalPacket);
        Check(!client.IsParallelPunchoutPitfallHeld() && clientRoom.pitfallsEnabled
            && LootEngine.Spawned.Count == 0
            && GameStatsManager.Instance.GetFlag(GungeonFlags.RESOURCEFUL_RAT_PUNCHOUT_BEATEN)
            && PickupObject.RatBeatenAtPunchout,
            "client opens pitfall, unlocks punchout beaten flag, and does not spawn LootEngine items locally");
        Check(Field<dfLabel>(client, "parallelWaitingLabel") == null
            && Field<dfLabel>(client, "minigameResultLabel").Text.Contains("TEAM WIN"),
            "waiting HUD clears and team result banner renders");
        client.TickMinigameAuthority(5.1f);
        Check(Field<dfLabel>(client, "minigameResultLabel") == null,
            "team result banner auto-dismisses after 5 seconds");
    }

    private static void ParallelHostFinishesLastTeardownOnce()
    {
        foreach (byte mask in new byte[] { 1, 3 })
        {
            EtgMultiplayerPlugin host = Plugin();
            host.connectedMask = mask;
            MetalGearRatRoomController room = new GameObject("last-host-room").AddComponent<MetalGearRatRoomController>();
            AIActor rat;
            PunchoutController prefab = SetupParallelEnvironment(host, room, out rat);
            PunchoutController local = Punchout(0, Collection("last-host-player", 1), Collection("last-host-rat", 1));
            local.CoopCultist = tk2dSprite.AddComponent(new GameObject("last-host-cultist"), Collection("cultist", 1), 0);
            local.PlayerWonRatNPC = prefab.PlayerWonRatNPC;
            local.PlayerLostNotePrefab = prefab.PlayerLostNotePrefab;
            Invoke(host, "HandlePunchoutInit", local);
            byte session = Field<byte>(host, "parallelPunchoutActiveSessionId");
            if (mask == 3)
            {
                byte[] report = MinigameAuthorityWire.BuildParallelReport(20, WireProtocol.Revision, new ParallelPunchoutReport {
                    SessionId = session, Slot = 1, Flags = MinigameAuthorityWire.ReportFlagFinished,
                    Outcome = MinigameOutcome.PunchoutLose, HealthPct = 0, KeysDropped = 1
                });
                host.HandleMinigameAction(report, 1);
            }
            EtgMultiplayerPlugin.MinigamePunchoutLosePostfix(local);
            local.Opponent.NumKeysDropped = 2;
            local.TeardownPunchout();
            Check(local.teardownCalls == 1, "host last teardown executes once mask=" + mask);
            Check(!host.IsParallelPunchoutActive() && room.pitfallsEnabled && LootEngine.Spawned.Count == 2,
                "host last teardown settles after native completion mask=" + mask);
        }
    }

    private static void ParallelLocalInputIsZeroLatencyPassthrough()
    {
        EtgMultiplayerPlugin client = Plugin();
        client.IsClient = true;
        client.hosting = false;
        client.mySlot = 1;
        PunchoutController local = Punchout(0, Collection("in-p", 1), Collection("in-r", 1));
        SetField(client, "parallelPunchoutLocal", local);
        bool pressed = true;
        EtgMultiplayerPlugin.MinigamePunchoutInputPostfix(local.Player, new object[] { 4 }, ref pressed);
        Check(pressed, "parallel mode passes local WasPressedRaw directly with zero network latency");
    }

    private static void ParallelDeadClientSkipsAndNeverBlocksTeam()
    {
        EtgMultiplayerPlugin client = Plugin();
        client.IsClient = true;
        client.hosting = false;
        client.mySlot = 2;
        GameManager.Instance.PrimaryPlayer.healthHaver = new GameObject("hh-dead").AddComponent<HealthHaver>();
        GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
        int initBefore = PunchoutController.nativeInitializations;
        byte[] start = MinigameAuthorityWire.BuildParallelStart(10, WireProtocol.Revision, 4, 5, 0);
        client.HandleMinigameAuthority(start);
        Check(PunchoutController.nativeInitializations == initBefore
            && Field<PunchoutController>(client, "parallelPunchoutLocal") == null
            && Field<bool>(client, "parallelPunchoutClientFinished")
            && client.packets.Count == 1
            && (MinigameAuthorityWire.ReadParallelReport(client.packets[0]).Flags
                & (MinigameAuthorityWire.ReportFlagFinished | MinigameAuthorityWire.ReportFlagSkipped)) != 0,
            "dead client auto-skips local PunchOut cleanly and emits skipped finished report");
    }

    private static void ParallelDisconnectAndTimeoutAndSpoofProtection()
    {
        EtgMultiplayerPlugin host = Plugin();
        host.connectedMask = 7;
        MetalGearRatRoomController room = new GameObject("d-room").AddComponent<MetalGearRatRoomController>();
        AIActor rat;
        SetupParallelEnvironment(host, room, out rat);
        PunchoutController local = Punchout(0, Collection("dp0", 1), Collection("dr0", 1));
        Invoke(host, "HandlePunchoutInit", local);
        byte sessionId = Field<byte>(host, "parallelPunchoutActiveSessionId");

        // Reject spoofed report where data[17] != assignedSlot.
        byte[] spoofed = MinigameAuthorityWire.BuildParallelReport(20, WireProtocol.Revision, new ParallelPunchoutReport
        {
            SessionId = sessionId,
            Slot = 1,
            Flags = MinigameAuthorityWire.ReportFlagFinished,
            Outcome = MinigameOutcome.PunchoutWin,
            Phase = 2,
            HealthPct = 100,
            KeysDropped = 6,
        });
        host.HandleMinigameAction(spoofed, 2);
        Check(host.IsParallelPunchoutActive(), "spoofed ParallelReport slot does not settle or alter state");

        // Host finishes with 3 keys, slot 1 disconnects, slot 2 times out.
        EtgMultiplayerPlugin.MinigamePunchoutWinPostfix(local);
        local.Opponent.NumKeysDropped = 3;
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPrefix(local);
        EtgMultiplayerPlugin.MinigamePunchoutTeardownPostfix(local);
        Check(host.IsParallelPunchoutActive(), "still waits for slots 1 and 2");

        host.connectedMask = 5; // slot 1 disconnects
        host.TickMinigameAuthority(1.0f);
        Check(host.IsParallelPunchoutActive(), "disconnected slot 1 pruned, still waits for slot 2");

        host.TickMinigameAuthority(140.0f); // exceeds ParallelPunchoutMaxWaitAfterFirstSeconds=135
        Check(!host.IsParallelPunchoutActive() && !host.IsParallelPunchoutPitfallHeld() && LootEngine.Spawned.Count == 3,
            "timeout failsafe completes stuck peer and releases pitfall with host's 3 keys");
    }

    private static void ParallelLiveTutorialAndPauseReportsDoNotAbort()
    {
        EtgMultiplayerPlugin host = Plugin();
        host.connectedMask = 7;
        MetalGearRatRoomController room = new GameObject("live-room").AddComponent<MetalGearRatRoomController>();
        AIActor rat;
        SetupParallelEnvironment(host, room, out rat);
        PunchoutController local = Punchout(0, Collection("live-player", 1), Collection("live-rat", 1));
        Invoke(host, "HandlePunchoutInit", local);
        byte sessionId = Field<byte>(host, "parallelPunchoutActiveSessionId");
        uint sequence = 100;
        for (int step = 0; step < 600; step++)
        {
            foreach (byte slot in new byte[] { 1, 2 })
                host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(++sequence, WireProtocol.Revision,
                    new ParallelPunchoutReport { SessionId = sessionId, Slot = slot,
                        Outcome = MinigameOutcome.None, HealthPct = 100 }), slot);
            host.TickMinigameAuthority(0.5f);
        }
        Check(host.IsParallelPunchoutActive() && local.teardownCalls == 0 && !room.pitfallsEnabled,
            "host and unchanged remote tutorial reports survive 300 unscaled seconds without teardown");

        EtgMultiplayerPlugin.MinigamePunchoutWinPostfix(local);
        local.Opponent.NumKeysDropped = 3;
        local.TeardownPunchout();
        for (int step = 0; step < 600; step++)
        {
            foreach (byte slot in new byte[] { 1, 2 })
                host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(++sequence, WireProtocol.Revision,
                    new ParallelPunchoutReport { SessionId = sessionId, Slot = slot,
                        Outcome = MinigameOutcome.None, HealthPct = 100 }), slot);
            host.TickMinigameAuthority(0.5f);
        }
        Check(host.IsParallelPunchoutActive() && !room.pitfallsEnabled && LootEngine.Spawned.Count == 0,
            "host completion does not turn reporting paused clients into 135-second aborts");
        for (int step = 0; step < 270; step++)
        {
            host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(++sequence, WireProtocol.Revision,
                new ParallelPunchoutReport { SessionId = sessionId, Slot = 1,
                    Outcome = MinigameOutcome.None, HealthPct = 100 }), 1);
            host.TickMinigameAuthority(0.5f);
        }
        Check(host.IsParallelPunchoutActive() && !room.pitfallsEnabled,
            "one silent peer expires without terminating the other live client's match");
        host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(++sequence, WireProtocol.Revision,
            new ParallelPunchoutReport { SessionId = sessionId, Slot = 1,
                Flags = MinigameAuthorityWire.ReportFlagFinished, Outcome = MinigameOutcome.PunchoutWin,
                Phase = 2, HealthPct = 100, KeysDropped = 6 }), 1);
        Check(!host.IsParallelPunchoutActive() && room.pitfallsEnabled && LootEngine.Spawned.Count == 6,
            "native final report after long wait settles once with the actual best keys");
    }

    // Corrupt only the final counted reference. This is a real local pickup on both
    // installations, but not a negotiated wire ID; all preceding references stay valid.
    private static byte[] WithUnknownTail(byte[] packet, int count)
    {
        byte[] bad = (byte[])packet.Clone();
        BitConverter.GetBytes(HostBell).CopyTo(bad, 24 + (count - 1) * 4);
        Check(MinigameAuthorityWire.Valid(bad, WireProtocol.Revision), "unknown tail passes structural checks");
        return bad;
    }

    private static void ParallelNamedRewardRoundTrip()
    {
        const int wireAntler = CompatPickupWireMap.FirstExternal, wireBell = wireAntler + 1;
        const int glass = GlobalItemIds.GlassGuonStone, key = GlobalItemIds.RatKey;
        EtgMultiplayerPlugin host = Plugin();
        host.connectedMask = 3;
        var hostRoom = new GameObject("host-boxing").AddComponent<MetalGearRatRoomController>();
        var hostItems = PickupObjectDatabase.Items;
        var hostStats = GameStatsManager.Instance;
        AIActor rat;
        var hostFight = SetupParallelEnvironment(host, hostRoom, out rat);
        EtgMultiplayerPlugin.MinigamePunchoutInitPostfix(hostFight);
        byte[] start = host.packets[0];
        // Feed observations to production hooks, never call Settle/ComputeTerminal/Spawn.
        EtgMultiplayerPlugin.MinigamePunchoutEscapePostfix(hostFight);
        hostFight.Opponent.NumKeysDropped = 2;
        hostFight.TeardownPunchout();
        var state = Field<ParallelPunchoutState>(host, "parallelPunchoutState");
        Check(state.IsActive && state.BuildStatus().DoneMask == 1 && LootEngine.Spawned.Count == 0,
            "host teardown waits for the actual remote report");

        EtgMultiplayerPlugin client = Plugin(true);
        client.hosting = false; client.IsClient = true; client.mySlot = 1;
        var clientRoom = new GameObject("client-boxing").AddComponent<MetalGearRatRoomController>();
        var clientItems = PickupObjectDatabase.Items;
        var clientStats = GameStatsManager.Instance;
        SetupParallelEnvironment(client, clientRoom, out rat);
        client.HandleMinigameAuthority(start);
        var fight = Field<PunchoutController>(client, "parallelPunchoutLocal");
        fight.Opponent.NumKeysDropped = 9;
        // One unregistered drop between named rewards; the four stock glass stones exceed the cap of three.
        fight.Opponent.DroppedRewardIds.AddRange(new[] { ClientBell, 9999, ClientAntler, glass, glass, glass, glass });
        EtgMultiplayerPlugin.MinigamePunchoutLosePostfix(fight);
        fight.TeardownPunchout();
        byte[] first = client.packets.Last();
        var report = MinigameAuthorityWire.ReadParallelReport(first);
        Check(first[13] == (byte)MinigameFrame.ParallelReport && report.Slot == 1
            && report.Flags == MinigameAuthorityWire.ReportFlagFinished && report.Outcome == MinigameOutcome.PunchoutLose
            && report.KeysDropped == 6 && report.Rewards.Where(id => id != glass).SequenceEqual(new[] { wireBell, wireAntler }),
            "finished report must send named wire IDs " + wireBell + "," + wireAntler + " and omit unregistered drop; got "
                + string.Join(",", report.Rewards));
        Check(fight.Opponent.DroppedRewardIds.Count == 0 && fight.Opponent.NumKeysDropped == 0,
            "teardown consumes local native drop list and keys before retry");
        int before = client.packets.Count;
        client.TickMinigameAuthority(1.1f);
        byte[] retry = client.packets.Last();
        var resent = MinigameAuthorityWire.ReadParallelReport(retry);
        Check(client.packets.Count == before + 1 && BitConverter.ToUInt32(retry, 8) > BitConverter.ToUInt32(first, 8)
            && retry[13] == first[13] && resent.SessionId == report.SessionId && resent.Slot == report.Slot
            && resent.Flags == report.Flags && resent.Outcome == report.Outcome && resent.KeysDropped == report.KeysDropped
            && resent.Rewards.SequenceEqual(report.Rewards), "send timer retries the same facts in wire space");

        EtgMultiplayerPlugin.Instance = host;
        MetalGearRatRoomController.ActiveRoom = hostRoom;
        PickupObjectDatabase.Items = hostItems;
        GameStatsManager.Instance = hostStats;
        before = host.packets.Count;
        foreach (int seat in new[] { 0, 1 })
        {
            // Deliver the intact report on the wrong seat, then the bad tail on the right seat.
            host.HandleMinigameAction(seat == 0 ? first : WithUnknownTail(first, first[23]), seat);
            var status = state.BuildStatus();
            Check(state.IsActive && !state.AllReported && status.DoneMask == 1 && status.Slots[1].Keys == 0
                && host.packets.Count == before && !hostRoom.pitfallsEnabled && !hostStats.flags.Any()
                && DungeonPlaceableUtility.Spawned.Count == 0 && PickupObjectDatabase.Lookups.Count == 0
                && LootEngine.Spawned.Count == 0, "whole report rejected before state, lookup or loot: "
                    + (seat == 0 ? "wrong assigned seat" : "unknown last reference"));
        }

        host.HandleMinigameAction(retry, 1);
        Check(state.IsSettled && state.BuildStatus().DoneMask == 3 && hostRoom.pitfallsEnabled,
            "valid retry completes both seats through the host receive/settlement path");
        byte[] terminal = host.packets.Last();
        var result = MinigameAuthorityWire.ReadParallelTerminal(terminal);
        int[] pooledWire = { wireBell, wireAntler, glass, glass, glass };
        Check(terminal[13] == (byte)MinigameFrame.ParallelTerminal && result.TeamOutcome == MinigameOutcome.PunchoutLose
            && result.WinnerSlot == 1 && result.WinMask == 0 && result.TeamKeys == 6 && result.Rewards.SequenceEqual(pooledWire),
            "terminal carries best keys (not sum), three glass stones and wire references without a win");
        var awards = LootEngine.Spawned.Select(s => s.Item).ToArray();
        Check(awards.Take(6).Count(o => o == hostItems[key].gameObject) == 6
            && awards.Skip(6).SequenceEqual(new[] { HostBell, HostAntler, glass, glass, glass }.Select(id => hostItems[id].gameObject))
            && PickupObjectDatabase.Lookups.Count(id => id == HostBell) == 1 && PickupObjectDatabase.Lookups.Count(id => id == HostAntler) == 1
            && PickupObjectDatabase.Lookups.All(id => id == key || id == glass || id == HostBell || id == HostAntler),
            "GetById uses host slots; SpawnItem receives each host named prefab once in order, plus capped stock loot");
        int lookups = PickupObjectDatabase.Lookups.Count;
        before = host.packets.Count;
        host.HandleMinigameAction(first, 1);
        Check(host.packets.Count == before && LootEngine.Spawned.Count == awards.Length && PickupObjectDatabase.Lookups.Count == lookups,
            "late first copy cannot settle or spawn twice");
        Time.unscaledTime = 20f;
        host.AttachPeer(1, 31);
        host.AttachPeer(2, 32);
        ParallelPunchoutReport wrongSession = report;
        wrongSession.SessionId = (byte)(report.SessionId == 1 ? 2 : 1);
        ParallelPunchoutReport notBoarded = report;
        notBoarded.Slot = 2;
        host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(300u, WireProtocol.Revision, wrongSession), 1);
        host.HandleMinigameAction(MinigameAuthorityWire.BuildParallelReport(301u, WireProtocol.Revision, notBoarded), 2);
        host.HandleMinigameAction(WithUnknownTail(first, first[23]), 1);
        host.HandleMinigameAction(first, 2);
        Check(host.packets.Count == before, "settled session rejects stale session, unboarded slot, spoof and unknown reward");
        int unicast = host.worldUnicasts.Count;
        host.HandleMinigameAction(retry, 1);
        byte[] recovered = host.packets.Last();
        Check(host.packets.Count == before + 1 && host.worldUnicasts.Count == unicast + 1
            && host.worldUnicasts.Last().id == 31 && MinigameAuthorityWire.ReadParallelTerminal(recovered).Rewards.SequenceEqual(pooledWire),
            "lost terminal recovered only to authenticated reporting slot");
        host.HandleMinigameAction(first, 1);
        Check(host.packets.Count == before + 1, "same-slot terminal recovery is throttled");
        Time.unscaledTime += 0.5f;
        host.HandleMinigameAction(first, 1);
        Check(host.packets.Count == before + 2 && host.worldUnicasts.Count == unicast + 2
            && LootEngine.Spawned.Count == awards.Length && PickupObjectDatabase.Lookups.Count == lookups,
            "second lost terminal recovers without re-settling rewards");
        before = host.packets.Count;
        Invoke(host, "ReplayParallelPunchoutTo", new PeerHandle());
        byte[] replay = host.packets.Last();
        Check(host.packets.Count == before + 1 && replay[13] == terminal[13]
            && MinigameAuthorityWire.ReadParallelTerminal(replay).Rewards.SequenceEqual(pooledWire),
            "late peer terminal replay preserves wire references");

        EtgMultiplayerPlugin.Instance = client;
        MetalGearRatRoomController.ActiveRoom = clientRoom;
        PickupObjectDatabase.Items = clientItems;
        GameStatsManager.Instance = clientStats;
        int notes = DungeonPlaceableUtility.Spawned.Count;
        client.HandleMinigameAuthority(WithUnknownTail(terminal, terminal[22]));
        Check(!clientRoom.pitfallsEnabled && Field<bool>(client, "parallelPunchoutClientFinished")
            && Field<dfLabel>(client, "parallelWaitingLabel") != null && Field<dfLabel>(client, "minigameResultLabel") == null
            && Field<int[]>(client, "minigameTerminalRewards") == null && !clientStats.flags.Any()
            && DungeonPlaceableUtility.Spawned.Count == notes && LootEngine.Spawned.Count == awards.Length
            && PickupObjectDatabase.Lookups.Count == lookups,
            "unknown parallel terminal tail does not retire waiting state, present results or apply stock outcome");
        client.HandleMinigameAuthority(recovered);
        client.HandleMinigameAuthority(replay);
        Check(clientRoom.pitfallsEnabled && Field<int[]>(client, "minigameTerminalRewards").SequenceEqual(
            new[] { ClientBell, ClientAntler, glass, glass, glass }) && clientStats.GetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE)
            && !clientStats.GetFlag(GungeonFlags.RESOURCEFUL_RAT_PUNCHOUT_BEATEN) && DungeonPlaceableUtility.Spawned.Count == notes + 1
            && LootEngine.Spawned.Count == awards.Length && PickupObjectDatabase.Lookups.Count == lookups,
            "client resolves its own named slots; original/replayed terminal never awards client loot or repeats note");
    }

    private static void LegacyNamedTerminal()
    {
        var host = LegacyPlugin();
        var fight = Punchout(0, Collection("legacy-player", 1), Collection("legacy-rat", 1));
        EtgMultiplayerPlugin.MinigamePunchoutInitPostfix(fight);
        byte[] start = host.packets[0];
        fight.Opponent.NumKeysDropped = 2;
        fight.Opponent.DroppedRewardIds.AddRange(new[] { HostBell, 9999, HostAntler });
        EtgMultiplayerPlugin.MinigamePunchoutEscapePostfix(fight);
        fight.TeardownPunchout();
        byte[] terminal = host.packets.Last();
        Check(terminal[13] == (byte)MinigameFrame.Terminal && terminal[21] == 2
            && BitConverter.ToInt32(terminal, 24) == CompatPickupWireMap.FirstExternal + 1
            && BitConverter.ToInt32(terminal, 28) == CompatPickupWireMap.FirstExternal,
            "legacy teardown terminal should emit two named wire IDs, got count=" + terminal[21]
                + " first=" + BitConverter.ToInt32(terminal, 24));
        var client = Plugin(true);
        SetField(client, "parallelPunchoutMode", false);
        client.IsClient = true; client.hosting = false; client.mySlot = 1;
        client.HandleMinigameAuthority(start);
        client.HandleMinigameAuthority(WithUnknownTail(terminal, terminal[21]));
        Check(State(client).IsActive && Field<byte>(client, "minigameTerminalOutcome") == 0
            && Field<byte>(client, "minigameTerminalKeys") == 0 && Field<int[]>(client, "minigameTerminalRewards") == null
            && Field<dfLabel>(client, "minigameResultLabel") == null && !GameStatsManager.Instance.flags.Any(),
            "legacy terminal with unknown tail commits neither its prefix nor any result/outcome");
        client.HandleMinigameAuthority(terminal);
        Check(!State(client).IsActive && Field<byte>(client, "minigameTerminalOutcome") == (byte)MinigameOutcome.PunchoutEscape
            && Field<byte>(client, "minigameTerminalKeys") == 2
            && Field<int[]>(client, "minigameTerminalRewards").SequenceEqual(new[] { ClientBell, ClientAntler })
            && PickupObjectDatabase.Lookups.Count == 0 && LootEngine.Spawned.Count == 0,
            "legacy client receives local reward identities without spawning them");
    }

    private static void ParallelDisconnectClearTearsDownLocalPunchout()
    {
        EtgMultiplayerPlugin host = Plugin();
        MetalGearRatRoomController room = new MetalGearRatRoomController();
        MetalGearRatRoomController.ActiveRoom = room;
        PunchoutController fight = Punchout(0, Collection("clear-p", 1), Collection("clear-r", 1));
        EtgMultiplayerPlugin.MinigamePunchoutInitPostfix(fight);
        fight.Opponent.NumKeysDropped = 2;
        fight.Opponent.DroppedRewardIds.Add(42);
        Check(!room.pitfallsEnabled && object.ReferenceEquals(Field<PunchoutController>(host, "parallelPunchoutLocal"), fight),
            "parallel fight starts with pitfalls held and local punchout active");
        host.ClearMinigameAuthority(true);
        Check(fight.teardownCalls == 1 && fight.Opponent.NumKeysDropped == 0
            && fight.Opponent.DroppedRewardIds.Count == 0
            && room.pitfallsEnabled && Field<PunchoutController>(host, "parallelPunchoutLocal") == null
            && !host.IsParallelPunchoutActive(),
            "clear minigame authority tears down active parallel punchout and releases pitfalls");

        EtgMultiplayerPlugin quitting = Plugin();
        MetalGearRatRoomController quittingRoom = new MetalGearRatRoomController();
        MetalGearRatRoomController.ActiveRoom = quittingRoom;
        PunchoutController quittingFight = Punchout(0, Collection("quit-p", 1), Collection("quit-r", 1));
        EtgMultiplayerPlugin.MinigamePunchoutInitPostfix(quittingFight);
        SetField(quitting, "applicationQuitting", true);
        quitting.ClearMinigameAuthority(true);
        Check(quittingFight.teardownCalls == 0 && Field<PunchoutController>(quitting, "parallelPunchoutLocal") == null
            && !quitting.IsParallelPunchoutActive(),
            "clear minigame authority skips native teardown while application is quitting");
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
            ParallelTwoPlayerBestKeyWinsAndSpawnsOnce();
            ParallelIneligiblePlayersSkip();
            ParallelHostFinishesLastTeardownOnce();
            ParallelLocalInputIsZeroLatencyPassthrough();
            ParallelDeadClientSkipsAndNeverBlocksTeam();
            ParallelDisconnectAndTimeoutAndSpoofProtection();
            ParallelLiveTutorialAndPauseReportsDoNotAbort();
            Console.WriteLine("MINIGAME_AUTHORITY_ESTABLISHED PASS checks=" + checks);
            ParallelNamedRewardRoundTrip();
            LegacyNamedTerminal();
            ParallelDisconnectClearTearsDownLocalPunchout();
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

