using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static int FindObjectOfTypeCalls;
        public static readonly List<object> SceneObjects = new List<object>();
        public bool destroyed;

        public static void Destroy(Object target)
        {
            if (target == null) return;
            GameObject go = target as GameObject;
            if (go != null) go.destroyed = true;
            target.destroyed = true;
        }

        public static GameObject Instantiate(GameObject prefab)
        {
            return prefab == null ? new GameObject() : prefab.ClonePanel();
        }

        public static T FindObjectOfType<T>() where T : class
        {
            FindObjectOfTypeCalls++;
            for (int i = 0; i < SceneObjects.Count; i++)
            {
                T match = SceneObjects[i] as T;
                if (match != null) return match;
            }
            return null;
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name
        {
            get { return gameObject.name; }
            set { gameObject.name = value; }
        }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            return gameObject.GetComponentsInChildren<T>(includeInactive);
        }
    }

    public class MonoBehaviour : Component { }

    public class Transform
    {
        public Vector3 position;
        public string name;
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public GameObject gameObject;

        public void SetParent(Transform newParent, bool worldPositionStays)
        {
            if (parent != null) parent.children.Remove(this);
            parent = newParent;
            if (newParent != null && !newParent.children.Contains(this))
                newParent.children.Add(this);
        }
    }

    public class GameObject : Object
    {
        public string name;
        public readonly Transform transform = new Transform();
        public readonly List<Component> components = new List<Component>();
        public readonly List<GameObject> children = new List<GameObject>();

        public GameObject()
        {
            transform.gameObject = this;
        }

        public T AddComponent<T>() where T : Component, new()
        {
            T c = new T();
            c.gameObject = this;
            components.Add(c);
            return c;
        }

        public T GetComponent<T>() where T : class
        {
            for (int i = 0; i < components.Count; i++)
            {
                T match = components[i] as T;
                if (match != null) return match;
            }
            return null;
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            CollectInChildren(this, found);
            return found.ToArray();
        }

        private static void CollectInChildren<T>(GameObject current, List<T> found) where T : class
        {
            if (current == null) return;
            for (int i = 0; i < current.components.Count; i++)
            {
                T match = current.components[i] as T;
                if (match != null) found.Add(match);
            }
            for (int i = 0; i < current.children.Count; i++)
                CollectInChildren(current.children[i], found);
        }

        public void SetActive(bool value) { }

        public GameObject ClonePanel()
        {
            GameObject copy = new GameObject { name = name };
            dfPanel srcPanel = GetComponent<dfPanel>();
            if (srcPanel != null)
            {
                dfPanel dstPanel = copy.AddComponent<dfPanel>();
                dstPanel.manager = srcPanel.manager;
            }
            for (int i = 0; i < children.Count; i++)
            {
                GameObject child = children[i].ClonePanel();
                child.transform.SetParent(copy.transform, false);
                copy.children.Add(child);
                dfLabel srcLabel = children[i].GetComponent<dfLabel>();
                if (srcLabel != null)
                {
                    dfLabel dstLabel = child.AddComponent<dfLabel>();
                    dstLabel.manager = srcLabel.manager;
                    dstLabel.Font = srcLabel.Font;
                    dstLabel.Atlas = srcLabel.Atlas;
                }
            }
            return copy;
        }
    }

    public struct Vector2
    {
        public static readonly Vector2 zero = new Vector2(0f, 0f);
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public float sqrMagnitude
        {
            get { return x * x + y * y; }
        }

        public static Vector2 operator -(Vector2 a, Vector2 b)
        {
            return new Vector2(a.x - b.x, a.y - b.y);
        }

        public static Vector2 operator +(Vector2 a, Vector2 b)
        {
            return new Vector2(a.x + b.x, a.y + b.y);
        }

        public static implicit operator Vector2(Vector3 v)
        {
            return new Vector2(v.x, v.y);
        }

        public static implicit operator Vector3(Vector2 v)
        {
            return new Vector3(v.x, v.y, 0f);
        }
    }

    public struct Vector3
    {
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static Vector3 operator +(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        }

        public static Vector3 operator -(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        }

        public RoomHandler GetAbsoluteRoom()
        {
            return GameManager.HasInstance && GameManager.Instance != null ? GameManager.Instance.OverrideRoom : null;
        }
    }

    public struct Bounds
    {
        public Vector3 center;
    }

    public static class Mathf
    {
        public static int FloorToInt(float value)
        {
            return (int)Math.Floor(value);
        }

        public static int Clamp(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }

    public static class Time
    {
        public static float timeScale = 1f;
        public static float unscaledTime;
    }
}

public static class VectorExt
{
    public static Vector3 ToVector3ZUp(this Vector2 v, float z)
    {
        return new Vector3(v.x, v.y, z);
    }
}

namespace Dungeonator
{
    public enum CellType
    {
        WALL = 1,
        FLOOR = 2,
        PIT = 4
    }

    public struct IntVector2
    {
        public int x;
        public int y;
        public static readonly IntVector2 One = new IntVector2(1, 1);

        public IntVector2(int x, int y)
        {
            this.x = x;
            this.y = y;
        }
    }

    public sealed class CellArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
    }

    public sealed class RoomHandler
    {
        public CellArea area;
    }

    public sealed class CellData
    {
        public CellType type;
        public bool isOccupied;
        public bool containsTrap;
        public bool isExitCell;
        public RoomHandler parentRoom;
    }

    public sealed class DungeonData
    {
        private readonly CellData[,] cells;
        private readonly int width;
        private readonly int height;

        public DungeonData(int width, int height)
        {
            this.width = width;
            this.height = height;
            cells = new CellData[width, height];
        }

        public void SetCell(int x, int y, CellData cell)
        {
            cells[x, y] = cell;
        }

        public bool CheckInBoundsAndValid(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return false;
            return cells[x, y] != null;
        }

        public CellData this[int x, int y]
        {
            get { return cells[x, y]; }
        }

        public void DistributeComplexSecretPuzzleItems(List<PickupObject> required, RoomHandler room, bool flag)
        {
            if (StaticReferenceManager.AllEnemies == null) return;
            for (int i = 0; i < StaticReferenceManager.AllEnemies.Count && required != null && required.Count > 0; i++)
            {
                AIActor actor = StaticReferenceManager.AllEnemies[i];
                if (actor != null && actor.IsNormalEnemy && !actor.IsHarmlessEnemy && actor.healthHaver != null && !actor.healthHaver.IsDead)
                {
                    actor.AdditionalSimpleItemDrops.Add(required[0]);
                    required.RemoveAt(0);
                }
            }
        }
    }

    public sealed class TileIndices
    {
        public GlobalDungeonData.ValidTilesets tilesetId = GlobalDungeonData.ValidTilesets.CASTLEGEON;
    }

    public sealed class Dungeon
    {
        public DungeonData data;
        public TileIndices tileIndices = new TileIndices();
    }
}

public static class GlobalDungeonData
{
    public enum ValidTilesets
    {
        CASTLEGEON = 1,
        GUNGEON = 2,
        MINEGEON = 3,
        CATACOMBGEON = 4,
        FORGEGEON = 5
    }
}

public static class GlobalItemIds
{
    public const int RatKey = 727;
    public const int RobotArm = 415;
    public const int RobotBalloons = 416;
}

public sealed class tk2dBaseSprite
{
    public Bounds bounds;
    public Bounds GetBounds() { return bounds; }
}

public sealed class tk2dSprite : Component { }
public sealed class tk2dSpriteAnimator : Component { }
public enum GunslingChallengeType { None = 0 }
public sealed class Gun : Component { }

public sealed class HealthHaver
{
    public bool IsBoss;
    public bool IsDead;
}

public sealed class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
}

public sealed class AIActor : Component
{
    public RoomHandler ParentRoom;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
    public readonly List<PickupObject> AdditionalSimpleItemDrops = new List<PickupObject>();
    public bool IsNormalEnemy = true;
    public bool IsHarmlessEnemy;
    public bool IsInReinforcementLayer;
    public bool IsTransmogrified;
    public int WireId = 1;
}

public class PickupObject : Component
{
    public static bool RatBeatenAtPunchout;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
}

public sealed class RobotArmItem : PickupObject { }
public sealed class RobotArmBalloonsItem : PickupObject
{
    public BalloonAttachmentDoer BalloonAttachPrefab = new GameObject().AddComponent<BalloonAttachmentDoer>();
}

public sealed class BalloonAttachmentDoer : Component
{
    public AIActor carrier;
    public void Initialize(AIActor actor) { carrier = actor; }
}

public sealed class DebrisObject : Component { }

public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();

    public static PickupObject GetById(int id)
    {
        PickupObject value;
        return Items.TryGetValue(id, out value) ? value : null;
    }
}

public sealed class SpawnRecord
{
    public GameObject Prefab;
    public Vector3 Position;
}

public static class LootEngine
{
    public static readonly List<SpawnRecord> Spawned = new List<SpawnRecord>();

    public static DebrisObject SpawnItem(GameObject item, Vector3 spawnPosition, Vector2 spawnDirection, float force)
    {
        return SpawnItem(item, spawnPosition, spawnDirection, force, true, false, false);
    }

    public static DebrisObject SpawnItem(GameObject item, Vector3 spawnPosition, Vector2 spawnDirection, float force,
        bool invalidUntilGrounded, bool doDefaultItemPoof)
    {
        return SpawnItem(item, spawnPosition, spawnDirection, force, invalidUntilGrounded, doDefaultItemPoof, false);
    }

    public static DebrisObject SpawnItem(GameObject item, Vector3 spawnPosition, Vector2 spawnDirection, float force,
        bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableDrops)
    {
        Spawned.Add(new SpawnRecord { Prefab = item, Position = spawnPosition });
        GameObject go = new GameObject();
        DebrisObject debris = go.AddComponent<DebrisObject>();
        go.AddComponent<PickupObject>();
        return debris;
    }
}

public static class StaticReferenceManager
{
    public static readonly List<AIActor> AllEnemies = new List<AIActor>();
}

public sealed class MetalGearRatRoomController : Component
{
    public bool PitfallsEnabled = true;
    public void EnablePitfalls(bool enable) { PitfallsEnabled = enable; }
}

public sealed class PlayerController : Component
{
    public RoomHandler CurrentRoom;
    public readonly List<PickupObject> additionalItems = new List<PickupObject>();
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
}

public sealed class PunchoutPlayerController
{
    public float Health = 100f;
    public dfSprite HealthBarUI;
    public dfSprite PlayerUiSprite;
}

public sealed class PunchoutAIActor
{
    public int Phase;
    public int NumKeysDropped;
    public dfSprite HealthBarUI;
    public dfSprite RatUiSprite;
    public readonly List<int> DroppedRewardIds = new List<int>();
}

public sealed class PunchoutController
{
    public PlayerController CoopCultist;
    public dfPanel UiPanel;
    public dfSprite PlayerHealthBarBase;
    public dfSprite RatHealthBarBase;
    public PunchoutPlayerController Player = new PunchoutPlayerController();
    public PunchoutAIActor Opponent = new PunchoutAIActor();
}

public sealed class TalkDoerLite : Component
{
    public RoomHandler ParentRoom;
    public RoomHandler GetAbsoluteParentRoom() { return ParentRoom; }
}

public sealed class PlayMakerFSM : Component { }

public sealed class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public Dungeon Dungeon;
    public PlayerController BestActivePlayer;
    public PlayerController PrimaryPlayer;
    public RoomHandler OverrideRoom;
    public bool IsLoadingLevel;
    public bool IsFoyer;
    public bool IsPaused;
}

public enum GungeonFlags
{
    ITEMSPECIFIC_BOXING_GLOVE,
    RESOURCEFUL_RAT_PUNCHOUT_BEATEN
}

public sealed class GameStatsManager
{
    public static bool HasInstance;
    public static GameStatsManager Instance;
    public void SetFlag(GungeonFlags flag, bool value) { }
}

public class dfAtlas
{
    public string Name;
    public dfAtlas(string name) { Name = name; }
}

public class dfFontBase
{
    public string Name;
    public bool IsValid = true;
    public dfFontBase(string name) { Name = name; }
}

public sealed class dfFont : dfFontBase
{
    public dfAtlas Atlas;
    public dfFont(string name, dfAtlas atlas) : base(name) { Atlas = atlas; }
}

public sealed class dfSprite : Component
{
    public float FillAmount;
    public string SpriteName;
}

public sealed class dfLabel : Component
{
    public static dfFont ChineseFont;
    public static bool ChineseLanguageActive;
    private dfFontBase font;
    private dfAtlas atlas;
    private string textValue = "";
    private bool cachedChinese;

    public dfGUIManager manager;
    public bool AutoSize;
    public float TextScale;
    public Vector3 RelativePosition;
    public bool IsVisible;
    public bool ExplicitDesyncedFontSet;

    public dfFontBase Font
    {
        get { return font != null ? font : (manager != null ? manager.DefaultFont : null); }
        set
        {
            font = value;
            ExplicitDesyncedFontSet = true;
        }
    }

    public dfAtlas Atlas
    {
        get { return atlas != null ? atlas : (manager != null ? manager.DefaultAtlas : null); }
        set
        {
            atlas = value;
            ExplicitDesyncedFontSet = false;
        }
    }

    public string Text
    {
        get { return textValue; }
        set
        {
            textValue = value ?? "";
            CheckFontsForLanguage();
        }
    }

    private void CheckFontsForLanguage()
    {
        if (!ChineseLanguageActive || cachedChinese) return;
        cachedChinese = true;
        if (ChineseFont != null && !ReferenceEquals(Font, ChineseFont))
        {
            font = ChineseFont;
            atlas = ChineseFont.Atlas;
        }
    }
}

public sealed class dfPanel : Component
{
    public dfGUIManager manager;
    public bool IsVisible;
    public Vector3 RelativePosition;

    public T AddControl<T>() where T : Component, new()
    {
        GameObject child = new GameObject();
        child.transform.SetParent(transform, false);
        gameObject.children.Add(child);
        T control = child.AddComponent<T>();
        dfLabel label = control as dfLabel;
        if (label != null) label.manager = manager;
        return control;
    }
}

public sealed class dfGUIManager : Component
{
    public dfFontBase DefaultFont;
    public dfAtlas DefaultAtlas;

    public T AddControl<T>() where T : Component, new()
    {
        GameObject child = new GameObject();
        child.transform.SetParent(transform, false);
        gameObject.children.Add(child);
        T control = child.AddComponent<T>();
        dfPanel panel = control as dfPanel;
        if (panel != null) panel.manager = this;
        dfLabel label = control as dfLabel;
        if (label != null) label.manager = this;
        return control;
    }
}

public sealed class GameUIRoot
{
    public static bool HasInstance;
    public static GameUIRoot Instance;
    public dfGUIManager Manager;
}

namespace EtgMultiplayer
{
    public sealed class PickupState { public int pickupId = 100; }

    public sealed class PickupWireMap
    {
        public int ToWirePickupId(int id) { return id; }
        public int FromWirePickupId(int id) { return id; }
    }

    public sealed class PeerHandle { public int id; }

    public sealed class Peer
    {
        public int assignedSlot = 1;
        public Guid participantId = Guid.NewGuid();
        public bool recoveryRequired;
        public PeerHandle handle = new PeerHandle();
    }

    public sealed class EnemyState
    {
        public AIActor actor;
    }

    public sealed class ClientJournalRestore
    {
        public PlayerController player;
        public int floor;
        public object dungeon;
        public bool completed, failed;
        public readonly List<GameObject> created = new List<GameObject>();
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true;
        private bool IsClient;
        private bool sessionStarted = true;
        private bool applicationQuitting;
        private byte mySlot = 1;
        private Guid participantId = Guid.NewGuid();
        private Guid connectionProcessId = Guid.NewGuid();
        private PeerHandle manualPeer = new PeerHandle();
        private PickupWireMap pickupWireMap = new PickupWireMap();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> broadcastPackets = new List<byte[]>();
        private readonly List<byte[]> directPackets = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private int teamOutcomeCalls;
        private PlayerController npcPersonalSpawnPlayer;
        private bool spawningSharedPickup;
        private bool ClientRecoveryBlocked;
        private bool CheckpointLocalBlocked;
        private bool localDowned;
        private int myFloor;

        private void BroadcastWorldPacket(byte[] packet) { broadcastPackets.Add(packet); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { directPackets.Add(packet); }
        private void LogBoth(string text) { logs.Add(text); }
        private void ClearParallelPunchoutLocalInstance() { parallelPunchoutLocal = null; }
        private void ApplyParallelPunchoutTeamOutcome(ParallelPunchoutTerminal terminal) { teamOutcomeCalls++; }
        private byte ConnectedSlotMask() { return 1; }
        private byte[] ConnectedMinigameSlots() { return new byte[] { 0 }; }
        private bool CanCreateEnemyDummies() { return true; }
        private void PersistClientRecovery() { }
        private void RetireNpcOxTakenSources() { }
        private void ApplyNpcOxPersonalProgress(NpcOxProgress progress) { }
        private int EnemyIdForActor(AIActor actor) { return actor == null ? -1 : actor.WireId; }
        private void ApplyPickupState(PickupObject pickup, PickupState state, bool flag) { }
        private PunchoutController PunchoutSource() { return null; }
        private void QueueRecoveryReceive(byte[] packet, PeerHandle peer) { }
        private void RefreshNpcOxProgress() { }
        public static int RunAll(string[] args)
        {
            string sourceDir = args != null && args.Length > 0 ? args[0] : "";

            Run("label_font_syncs_bitmap_atlas", TestLabelFontSyncsBitmapAtlas);
            Run("label_font_non_bitmap_preserves_atlas", TestLabelFontNonBitmapPreservesAtlas);
            Run("label_font_null_safe", TestLabelFontNullSafe);

            Run("drop_valid_floor_preserved", TestDropValidFloorPreserved);
            Run("drop_wall_relocates_to_nearest_floor", TestDropWallRelocatesToNearestFloor);
            Run("drop_pit_and_covered_pit_relocate_to_nearest_floor", TestDropPitAndCoveredPitRelocate);
            Run("drop_out_of_bounds_relocates_to_nearest_floor", TestDropOutOfBoundsRelocates);
            Run("drop_occupied_trap_exit_other_room_relocate_unrecorded", TestDropBlockedFloorRelocatesUnrecorded);
            Run("drop_recorded_floor_preserved_even_if_occupied", TestDropRecordedFloorPreserved);
            Run("drop_no_valid_floor_falls_back_false", TestDropNoValidFloorFallsBackFalse);

            Run("punchout_settle_strict_success_and_angle_bounds", TestPunchoutSettleStrictSuccessAndAngleBounds);
            Run("punchout_no_floor_preserves_pending_then_spawns_once", TestPunchoutSettleDegradesAndFallbackOnce);
            Run("punchout_settle_missing_anchor_settles_once_and_throttles_retry", TestPunchoutSettleMissingAnchorAndThrottle);
            Run("punchout_anchor_requires_data_and_room_before_caching", TestPunchoutAnchorRequiresDataAndRoom);
            Run("punchout_other_room_floor_keeps_pending", TestPunchoutOtherRoomFloorKeepsPending);
            Run("punchout_reset_warns_about_settled_unpaid_loot", TestPunchoutResetWarns);
            Run("punchout_new_session_resolves_or_warns_previous_loot", TestPunchoutNewSessionHandlesPending);
            Run("punchout_pending_retry_pauses", TestPunchoutRetryPauses);
            Run("punchout_loot_bounds_6_keys_8_rewards", TestPunchoutLootBounds);
            Run("punchout_hud_font_atlas_paired", TestPunchoutHudFontAtlasPaired);

            Run("ox_death_unresolved_holds_pending_not_state3", TestOxDeathUnresolvedHoldsPending);
            Run("ox_pending_resolves_once_floor_available", TestOxPendingResolvesOnceFloorAvailable);
            Run("ox_death_resolved_publishes_state3", TestOxDeathResolvedPublishesState3);

            Run("gunsling_recovery_valid_and_pit_relocate", TestGunslingRecoveryValidAndPitRelocate);
            Run("gunsling_recovery_no_floor_retains_pending", TestGunslingRecoveryNoFloorDegrades);

            if (!string.IsNullOrEmpty(sourceDir))
            {
                Run("menu_and_pause_use_label_font_apply", delegate { TestMenuAndPauseUseLabelFontApply(sourceDir); });
                Run("csharp5_syntax_check", delegate { TestCSharp5SyntaxContract(sourceDir); });
            }

            Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 1;
        }

        private static int passed;
        private static int failed;

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + ex.Message);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void AssertApprox(float actual, float expected, string message)
    {
        if (Math.Abs(actual - expected) > 0.001f)
            throw new Exception(message + " expected=" + expected + " actual=" + actual);
    }

    private static void ResetWorld(int width, int height, out RoomHandler room, out DungeonData data)
    {
        UnityEngine.Object.SceneObjects.Clear();
        UnityEngine.Object.FindObjectOfTypeCalls = 0;
        LootEngine.Spawned.Clear();
        PickupObjectDatabase.Items.Clear();
        StaticReferenceManager.AllEnemies.Clear();
        GameUIRoot.HasInstance = false;
        GameUIRoot.Instance = null;
        GameStatsManager.HasInstance = false;
        GameStatsManager.Instance = null;
        Time.unscaledTime = 0f;
        Time.timeScale = 1f;

        room = new RoomHandler();
        int roomWidth = width == 12 ? 6 : width - 4;
        int roomHeight = height == 12 ? 6 : height - 4;
        room.area = new CellArea
        {
            basePosition = new IntVector2(2, 2),
            dimensions = new IntVector2(roomWidth, roomHeight)
        };
        data = new DungeonData(width, height);
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                bool inside = x >= 2 && x < 2 + roomWidth && y >= 2 && y < 2 + roomHeight;
                data.SetCell(x, y, new CellData
                {
                    type = inside ? CellType.FLOOR : CellType.WALL,
                    parentRoom = inside ? room : null
                });
            }
        }
        GameManager.HasInstance = true;
        GameManager.Instance = new GameManager
        {
            Dungeon = new Dungeon { data = data },
            OverrideRoom = room,
            PrimaryPlayer = new GameObject().AddComponent<PlayerController>()
        };
        GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
        PickupObjectDatabase.Items[GlobalItemIds.RatKey] = new GameObject().AddComponent<PickupObject>();
        for (int id = 100; id <= 120; id++) PickupObjectDatabase.Items[id] = new GameObject().AddComponent<PickupObject>();
        PickupObjectDatabase.Items[GlobalItemIds.RobotArm] = new GameObject().AddComponent<RobotArmItem>();
        PickupObjectDatabase.Items[GlobalItemIds.RobotBalloons] = new GameObject().AddComponent<RobotArmBalloonsItem>();
    }

    private static RoomHandler BuildTestDungeon(out DungeonData data)
    {
        RoomHandler room;
        ResetWorld(12, 12, out room, out data);
        return room;
    }

    private static void TestLabelFontSyncsBitmapAtlas()
    {
        dfAtlas englishAtlas = new dfAtlas("EnglishAtlas");
        dfAtlas chineseAtlas = new dfAtlas("ChineseAtlas");
        dfFont chineseFont = new dfFont("ChineseBitmapFont", chineseAtlas);
        dfLabel label = new dfLabel { Font = new dfFont("EnglishFont", englishAtlas), Atlas = englishAtlas };

        LabelFont.Apply(label, chineseFont);
        Assert(ReferenceEquals(label.Font, chineseFont), "Font was not updated to chineseFont.");
        Assert(ReferenceEquals(label.Atlas, chineseAtlas), "Atlas was not synced to chineseFont.Atlas.");
    }

    private static void TestLabelFontNonBitmapPreservesAtlas()
    {
        dfAtlas existingAtlas = new dfAtlas("ExistingAtlas");
        dfFontBase dynamicFont = new dfFontBase("DynamicFont");
        dfLabel label = new dfLabel { Atlas = existingAtlas };

        LabelFont.Apply(label, dynamicFont);
        Assert(ReferenceEquals(label.Font, dynamicFont), "Font was not updated to dynamicFont.");
        Assert(ReferenceEquals(label.Atlas, existingAtlas), "Atlas should remain untouched for non-bitmap dfFontBase.");
    }

    private static void TestLabelFontNullSafe()
    {
        dfAtlas existingAtlas = new dfAtlas("ExistingAtlas");
        dfFont existingFont = new dfFont("ExistingFont", existingAtlas);
        dfLabel label = new dfLabel { Font = existingFont, Atlas = existingAtlas };

        LabelFont.Apply(null, existingFont);
        LabelFont.Apply(label, null);
        Assert(ReferenceEquals(label.Font, existingFont), "Null font should not clear existing Font.");
        Assert(ReferenceEquals(label.Atlas, existingAtlas), "Null font should not clear existing Atlas.");
    }

    private static void TestDropValidFloorPreserved()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        Vector2 requested = new Vector2(4.25f, 5.75f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(ok, "Valid FLOOR cell should resolve true.");
        AssertApprox(resolved.x, requested.x, "Valid FLOOR x should be preserved.");
        AssertApprox(resolved.y, requested.y, "Valid FLOOR y should be preserved.");
    }

    private static void TestDropWallRelocatesToNearestFloor()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        data[2, 2].type = CellType.WALL;
        data[2, 3].type = CellType.WALL;
        data[3, 2].type = CellType.WALL;
        Vector2 requested = new Vector2(1.4f, 2.3f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(ok, "WALL drop should relocate to nearest FLOOR.");
        int cx = Mathf.FloorToInt(resolved.x);
        int cy = Mathf.FloorToInt(resolved.y);
        Assert(data[cx, cy].type == CellType.FLOOR, "Relocated cell must be CellType.FLOOR.");
        AssertApprox(resolved.x, 3.5f, "Nearest floor x");
        AssertApprox(resolved.y, 3.5f, "Nearest floor y");
    }

    private static void TestDropPitAndCoveredPitRelocate()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        data[4, 4].type = CellType.PIT;
        data[4, 4].isOccupied = false;
        data[4, 4].containsTrap = false;
        Vector2 requested = new Vector2(4.5f, 4.5f);

        Vector2 unrecordedResolved;
        bool okUnrecorded = GroundDropPosition.TryResolve(room, requested, false, out unrecordedResolved);
        Assert(okUnrecorded, "Unrecorded PIT drop should relocate.");
        int ux = Mathf.FloorToInt(unrecordedResolved.x);
        int uy = Mathf.FloorToInt(unrecordedResolved.y);
        Assert(data[ux, uy].type == CellType.FLOOR, "Unrecorded PIT drop must land on FLOOR, not PIT.");
        Assert(!(ux == 4 && uy == 4), "Unrecorded PIT drop must move off (4,4).");

        Vector2 recordedResolved;
        bool okRecorded = GroundDropPosition.TryResolve(room, requested, true, out recordedResolved);
        Assert(okRecorded, "Recorded PIT drop (Ox/Gunsling) should relocate.");
        int rx = Mathf.FloorToInt(recordedResolved.x);
        int ry = Mathf.FloorToInt(recordedResolved.y);
        Assert(data[rx, ry].type == CellType.FLOOR, "Recorded PIT drop must land on real FLOOR, not covered PIT.");
        Assert(!(rx == 4 && ry == 4), "Recorded PIT drop must move off (4,4).");

        for (int x = 2; x < 8; x++)
            for (int y = 2; y < 8; y++)
                data[x, y].type = CellType.PIT;
        data[7, 7].type = CellType.FLOOR;

        Vector2 scanResolved;
        bool okScan = GroundDropPosition.TryResolve(room, new Vector2(2.5f, 2.5f), false, out scanResolved);
        Assert(okScan, "Room with single FLOOR among PITs should find that FLOOR.");
        AssertApprox(scanResolved.x, 7.5f, "Scan must skip PIT cells and pick (7,7) x");
        AssertApprox(scanResolved.y, 7.5f, "Scan must skip PIT cells and pick (7,7) y");
    }

    private static void TestDropOutOfBoundsRelocates()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        Vector2 requested = new Vector2(-5.0f, 3.2f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(ok, "Out-of-bounds drop should relocate into room FLOOR.");
        AssertApprox(resolved.x, 2.5f, "Nearest in-room floor x");
        AssertApprox(resolved.y, 3.5f, "Nearest in-room floor y");
    }

    private static void TestDropBlockedFloorRelocatesUnrecorded()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        RoomHandler otherRoom = new RoomHandler();

        data[4, 4].isOccupied = true;
        data[4, 5].containsTrap = true;
        data[5, 4].isExitCell = true;
        data[3, 4].parentRoom = otherRoom;

        Vector2 resolved;
        Assert(GroundDropPosition.TryResolve(room, new Vector2(4.5f, 4.5f), false, out resolved), "Occupied floor should relocate.");
        int cx = Mathf.FloorToInt(resolved.x);
        int cy = Mathf.FloorToInt(resolved.y);
        Assert(!data[cx, cy].isOccupied && !data[cx, cy].containsTrap && !data[cx, cy].isExitCell && data[cx, cy].parentRoom == room,
            "Relocated unrecorded cell must be clean FLOOR in target room.");
        AssertApprox(resolved.x, 4.5f, "Expected (4,3) x");
        AssertApprox(resolved.y, 3.5f, "Expected (4,3) y");
    }

    private static void TestDropRecordedFloorPreserved()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        data[5, 5].isOccupied = true;
        data[5, 5].containsTrap = true;
        Vector2 requested = new Vector2(5.2f, 5.8f);
        Vector2 resolved;

        bool ok = GroundDropPosition.TryResolve(room, requested, true, out resolved);
        Assert(ok, "Recorded FLOOR position should stay valid even if occupied/trap.");
        AssertApprox(resolved.x, requested.x, "Recorded FLOOR x preserved");
        AssertApprox(resolved.y, requested.y, "Recorded FLOOR y preserved");
    }

    private static void TestDropNoValidFloorFallsBackFalse()
    {
        DungeonData data;
        RoomHandler room = BuildTestDungeon(out data);
        for (int x = 2; x < 8; x++)
            for (int y = 2; y < 8; y++)
                data[x, y].type = (x + y) % 2 == 0 ? CellType.WALL : CellType.PIT;

        Vector2 requested = new Vector2(4.1f, 4.9f);
        Vector2 resolved;
        bool ok = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(!ok, "Room with no valid FLOOR must return false.");
        AssertApprox(resolved.x, requested.x, "Fallback x must equal requested.");
        AssertApprox(resolved.y, requested.y, "Fallback y must equal requested.");

        bool okNullRoom = GroundDropPosition.TryResolve(null, new Vector2(0.5f, 0.5f), false, out resolved);
        Assert(!okNullRoom, "Null room with WALL cell must return false.");

        GameManager.Instance = null;
        bool okNoDungeon = GroundDropPosition.TryResolve(room, requested, false, out resolved);
        Assert(!okNoDungeon, "Missing GameManager/Dungeon must return false.");
    }

    private static EtgMultiplayerPlugin StartPunchoutSession(byte keys, int[] rewards)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.hosting = true;
        plugin.sessionStarted = true;
        plugin.parallelPunchoutPitfallHeld = true;
        plugin.parallelPunchoutState.Begin(1, new byte[] { 0 }, 1);
        plugin.parallelPunchoutState.ApplyReport(0, 1, true, false, MinigameOutcome.PunchoutWin, 2, 100, keys, rewards);
        return plugin;
    }

    private static void TestPunchoutSettleStrictSuccessAndAngleBounds()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        MetalGearRatRoomController ratRoom = new GameObject().AddComponent<MetalGearRatRoomController>();
        ratRoom.transform.position = new Vector3(4f, 4f, 0f);
        UnityEngine.Object.SceneObjects.Add(ratRoom);

        EtgMultiplayerPlugin plugin = StartPunchoutSession(4, new[] { 100, 101, 102, 103, 104, 105 });
        plugin.TickParallelPunchout(0.016f);

        Assert(plugin.parallelPunchoutState.IsSettled, "Parallel punchout must settle.");
        Assert(!plugin.parallelPunchoutPitfallHeld && ratRoom.PitfallsEnabled, "Pitfalls must be released.");
        Assert(plugin.broadcastPackets.Count == 1 && plugin.teamOutcomeCalls == 1, "Terminal must broadcast once.");
        Assert(!plugin.parallelPunchoutLootPending, "Loot must not remain pending after success.");
        Assert(LootEngine.Spawned.Count == 10, "Expected 4 keys + 6 rewards spawned.");
        AssertPunchoutDropCells(data, room);
        Vector2 center = new Vector2(4f + 22.25f, 4f + 14.5f);
        for (int i = 4; i < LootEngine.Spawned.Count; i++)
        {
            Vector2 delta = (Vector2)LootEngine.Spawned[i].Position - center;
            double radius = Math.Sqrt(delta.sqrMagnitude);
            Assert(Math.Abs(radius - 11.0) < 0.05, "Reward radius must match 11 units.");
            double angle = Math.Atan2(delta.y, delta.x);
            double offsetFromAxis = Math.Min(Math.Abs(angle), Math.Min(Math.Abs(angle - Math.PI), Math.Abs(angle + Math.PI)));
            Assert(offsetFromAxis <= Math.PI / 6.0 + 0.01, "Reward angle must remain within +/-30 deg.");
        }
    }

    private static void TestPunchoutSettleDegradesAndFallbackOnce()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        MetalGearRatRoomController ratRoom = new GameObject().AddComponent<MetalGearRatRoomController>();
        ratRoom.transform.position = new Vector3(4f, 4f, 0f);
        UnityEngine.Object.SceneObjects.Add(ratRoom);

        // Case A: All FLOOR cells marked occupied -> strict fails, recorded=true succeeds on FLOOR.
        for (int x = 2; x < 58; x++)
            for (int y = 2; y < 38; y++)
                data[x, y].isOccupied = true;

        EtgMultiplayerPlugin plugin = StartPunchoutSession(2, new[] { 100, 101 });
        plugin.SettleHostParallelPunchout();
        plugin.SettleHostParallelPunchout(); // second call must be a no-op
        Assert(plugin.parallelPunchoutState.IsSettled && plugin.broadcastPackets.Count == 1 && plugin.teamOutcomeCalls == 1,
            "Degraded recorded-floor settlement must run exactly once.");
        Assert(LootEngine.Spawned.Count == 4, "Expected 2 keys + 2 rewards spawned once.");
        AssertPunchoutDropCells(data, room);

        LootEngine.Spawned.Clear();
        for (int x = 2; x < 58; x++)
            for (int y = 2; y < 38; y++)
                data[x, y].type = CellType.PIT;

        EtgMultiplayerPlugin fallbackPlugin = StartPunchoutSession(1, new[] { 100 });
        fallbackPlugin.TickParallelPunchout(0.016f);
        Time.unscaledTime = 0.5f;
        fallbackPlugin.TickParallelPunchout(0.5f);
        Assert(fallbackPlugin.parallelPunchoutState.IsSettled && fallbackPlugin.parallelPunchoutLootPending,
            "No FLOOR must settle while retaining pending loot.");
        Assert(!fallbackPlugin.parallelPunchoutPitfallHeld && fallbackPlugin.parallelWaitingLabel == null,
            "No FLOOR must release pitfalls and waiting HUD.");
        Assert(fallbackPlugin.broadcastPackets.Count == 1 && LootEngine.Spawned.Count == 0,
            "No FLOOR must broadcast once and never spawn in PIT.");
        data[6, 6].type = CellType.FLOOR;
        data[6, 6].isOccupied = false;
        Time.unscaledTime = 0.7f;
        fallbackPlugin.TickParallelPunchout(0.2f);
        Assert(fallbackPlugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 0,
            "Retry must wait the full 0.35 seconds after the failed attempt.");
        Time.unscaledTime = 0.9f;
        fallbackPlugin.TickParallelPunchout(0.2f);
        Assert(!fallbackPlugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 2,
            "Returning FLOOR must spawn the exact pending reward count.");
        AssertPunchoutDropCells(data, room);
        Time.unscaledTime = 2f;
        fallbackPlugin.TickParallelPunchout(1f);
        Assert(LootEngine.Spawned.Count == 2 && fallbackPlugin.broadcastPackets.Count == 1,
            "Completed rewards and terminal must not duplicate.");
    }

    private static void AssertPunchoutDropCells(DungeonData data, RoomHandler room)
    {
        foreach (SpawnRecord drop in LootEngine.Spawned)
        {
            int column = Mathf.FloorToInt(drop.Position.x);
            int row = Mathf.FloorToInt(drop.Position.y);
            Assert(data.CheckInBoundsAndValid(column, row), "Spawned drop must be inside dungeon data.");
            Assert(data[column, row].type == CellType.FLOOR && data[column, row].parentRoom == room,
                "Every actual spawn cell must be FLOOR in the target room.");
        }
    }

    private static void TestPunchoutAnchorRequiresDataAndRoom()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        GameManager gm = GameManager.Instance;
        gm.BestActivePlayer = new GameObject().AddComponent<PlayerController>();
        gm.BestActivePlayer.CurrentRoom = room;
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        RoomHandler resolvedRoom;
        Vector3 basePosition;
        Vector2 fallback;
        gm.Dungeon.data = null;
        Assert(!plugin.TryResolveParallelPunchoutAnchor(out resolvedRoom, out basePosition, out fallback)
            && !plugin.parallelPunchoutHasCachedAnchor && plugin.parallelPunchoutCachedRoom == null,
            "Missing data must not create an anchor cache.");
        gm.Dungeon.data = data;
        gm.BestActivePlayer.CurrentRoom = null;
        Assert(!plugin.TryResolveParallelPunchoutAnchor(out resolvedRoom, out basePosition, out fallback)
            && !plugin.parallelPunchoutHasCachedAnchor, "Missing player room must not cache success.");
        MetalGearRatRoomController ratRoom = new GameObject().AddComponent<MetalGearRatRoomController>();
        UnityEngine.Object.SceneObjects.Add(ratRoom);
        gm.OverrideRoom = null;
        Assert(!plugin.SpawnParallelPunchoutLoot(1, new[] { 100 })
            && !plugin.parallelPunchoutHasCachedAnchor && LootEngine.Spawned.Count == 0,
            "Unresolved rat room must not create cached anchor or loot.");
        gm.OverrideRoom = room;
        Assert(plugin.SpawnParallelPunchoutLoot(1, new[] { 100 }) && plugin.parallelPunchoutHasCachedAnchor,
            "Valid data and room must recover without a poisoned anchor.");
        Assert(LootEngine.Spawned.Count == 2, "Valid anchor must produce exact requested rewards.");
        AssertPunchoutDropCells(data, room);
    }

    private static void TestPunchoutOtherRoomFloorKeepsPending()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        MetalGearRatRoomController ratRoom = new GameObject().AddComponent<MetalGearRatRoomController>();
        ratRoom.transform.position = new Vector3(4f, 4f, 0f);
        UnityEngine.Object.SceneObjects.Add(ratRoom);
        RoomHandler other = new RoomHandler();
        for (int column = 2; column < 58; column++)
            for (int row = 2; row < 38; row++) data[column, row].parentRoom = other;
        EtgMultiplayerPlugin plugin = StartPunchoutSession(1, new[] { 100 });
        plugin.SettleHostParallelPunchout();
        Assert(plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 0,
            "Recorded fallback must not spawn in another room.");
        data[6, 6].parentRoom = room;
        Time.unscaledTime = 0.4f;
        plugin.TickParallelPunchout(0.4f);
        Assert(!plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 2,
            "Target room FLOOR must resolve pending rewards.");
        AssertPunchoutDropCells(data, room);
    }

    private static void TestPunchoutResetWarns()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        EtgMultiplayerPlugin plugin = StartPunchoutSession(1, new[] { 100 });
        plugin.SettleHostParallelPunchout();
        Assert(plugin.parallelPunchoutLootPending, "Setup requires settled unpaid loot.");
        plugin.ClearParallelPunchoutRuntime(true);
        Assert(!plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 0,
            "Runtime reset explicitly retires unpaid loot.");
        Assert(plugin.logs.Exists(delegate(string text) { return text.Contains("PARALLEL-PUNCHOUT-LOOT-ABANDONED")
            && text.Contains("settled but unpaid") && text.Contains("session=1"); }),
            "Reset must identify the settled unpaid session.");
    }

    private static void TestPunchoutNewSessionHandlesPending()
    {
        for (int available = 0; available <= 1; available++)
        {
            RoomHandler room;
            DungeonData data;
            ResetWorld(60, 40, out room, out data);
            EtgMultiplayerPlugin plugin = StartPunchoutSession(1, new[] { 100 });
            plugin.parallelPunchoutSessionCounter = 1;
            plugin.SettleHostParallelPunchout();
            if (available == 1)
            {
                GameManager.Instance.BestActivePlayer = GameManager.Instance.PrimaryPlayer;
                GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(25f, 20f, 0f);
            }
            plugin.StartHostParallelPunchout(new PunchoutController());
            Assert(plugin.parallelPunchoutState.SessionId == 2 && plugin.parallelPunchoutState.IsActive,
                "New session must begin after previous reward disposition.");
            Assert(!plugin.parallelPunchoutLootPending && !plugin.parallelPunchoutHasCachedAnchor,
                "New session must not retain previous reward or anchor.");
            Assert(LootEngine.Spawned.Count == available * 2, "Only available previous rewards may spawn.");
            Assert(plugin.logs.Exists(delegate(string text) { return text.Contains("PARALLEL-PUNCHOUT-LOOT-NEW-SESSION"); }),
                "New-session handling must be explicit.");
            bool abandoned = plugin.logs.Exists(delegate(string text) { return text.Contains("PARALLEL-PUNCHOUT-LOOT-ABANDONED"); });
            Assert(abandoned == (available == 0), "Unavailable previous rewards require an abandonment warning.");
            AssertPunchoutDropCells(data, room);
        }
    }

    private static void TestPunchoutRetryPauses()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        EtgMultiplayerPlugin plugin = StartPunchoutSession(1, new[] { 100 });
        plugin.SettleHostParallelPunchout();
        GameManager.Instance.BestActivePlayer = GameManager.Instance.PrimaryPlayer;
        GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(25f, 20f, 0f);
        float retryAt = plugin.parallelPunchoutLootRetryAt;
        Time.unscaledTime = 10f;
        GameManager.Instance.IsPaused = true;
        plugin.TickParallelPunchout(0f);
        Assert(plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 0
            && plugin.parallelPunchoutLootRetryAt == retryAt, "Paused retries must not advance or spawn.");
        GameManager.Instance.IsPaused = false;
        Time.timeScale = 0f;
        plugin.TickParallelPunchout(0f);
        Assert(plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 0,
            "Zero time scale must suspend retries.");
        Time.timeScale = 0.01f;
        plugin.TickParallelPunchout(0.0001f);
        Assert(!plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 2,
            "Unscaled retry must work in slow motion once unpaused.");
        AssertPunchoutDropCells(data, room);
    }

    private static void TestPunchoutSettleMissingAnchorAndThrottle()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        GameManager.Instance.BestActivePlayer = null; // No MetalGearRatRoomController and no BestActivePlayer initially.

        EtgMultiplayerPlugin plugin = StartPunchoutSession(2, new[] { 100, 101 });
        Time.unscaledTime = 1.0f;
        plugin.TickParallelPunchout(0.016f);

        Assert(plugin.parallelPunchoutState.IsSettled, "Missing loot anchor must NEVER block MarkSettled().");
        Assert(!plugin.parallelPunchoutPitfallHeld, "Pitfalls must be released immediately on settle.");
        Assert(plugin.parallelWaitingLabel == null, "Waiting HUD must be hidden immediately on settle.");
        Assert(plugin.broadcastPackets.Count == 1 && plugin.teamOutcomeCalls == 1, "Terminal must broadcast once on settle.");
        Assert(plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 0, "Loot must remain pending until anchor resolves.");

        // Before 0.35s throttle expires, ticks must NOT scan FindObjectOfType or spawn.
        UnityEngine.Object.FindObjectOfTypeCalls = 0;
        for (int frame = 0; frame < 10; frame++)
        {
            Time.unscaledTime = 1.0f + frame * 0.03f;
            plugin.TickParallelPunchout(0.03f);
        }
        Assert(UnityEngine.Object.FindObjectOfTypeCalls == 0,
            "Throttled loot retry must not call FindObjectOfType before retry window.");

        // Now add room controller and advance past 0.35s: spawns strictly once and clears pending.
        MetalGearRatRoomController ratRoom = new GameObject().AddComponent<MetalGearRatRoomController>();
        ratRoom.transform.position = new Vector3(4f, 4f, 0f);
        UnityEngine.Object.SceneObjects.Add(ratRoom);
        Time.unscaledTime = 1.40f;
        plugin.TickParallelPunchout(0.05f);
        Assert(!plugin.parallelPunchoutLootPending && LootEngine.Spawned.Count == 4,
            "Retry after throttle window must spawn loot once and clear pending.");
        AssertPunchoutDropCells(data, room);
        Assert(plugin.broadcastPackets.Count == 1 && plugin.teamOutcomeCalls == 1,
            "Retry must not re-broadcast terminal or re-apply team outcome.");

        int findsAfterSuccess = UnityEngine.Object.FindObjectOfTypeCalls;
        for (int frame = 0; frame < 5; frame++)
        {
            Time.unscaledTime = 2.0f + frame * 0.5f;
            plugin.TickParallelPunchout(0.5f);
        }
        Assert(LootEngine.Spawned.Count == 4 && UnityEngine.Object.FindObjectOfTypeCalls == findsAfterSuccess,
            "Post-retry ticks must neither duplicate loot nor rescan FindObjectOfType.");
    }

    private static void TestPunchoutLootBounds()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(60, 40, out room, out data);
        MetalGearRatRoomController ratRoom = new GameObject().AddComponent<MetalGearRatRoomController>();
        ratRoom.transform.position = new Vector3(4f, 4f, 0f);
        UnityEngine.Object.SceneObjects.Add(ratRoom);

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        int[] overRewards = new int[] { 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111 };
        Assert(plugin.SpawnParallelPunchoutLoot(9, overRewards), "Bounded spawn should succeed.");
        Assert(LootEngine.Spawned.Count == 14, "Loot must cap at 6 keys + 8 rewards = 14 total.");
    }

    private static void AssertLabelPaired(dfLabel label, dfFont chineseFont, string name)
    {
        Assert(label != null, "Missing label " + name);
        Assert(!label.ExplicitDesyncedFontSet, name + " had .Font explicitly assigned without syncing .Atlas.");
        dfFont bitmap = label.Font as dfFont;
        Assert(bitmap != null && ReferenceEquals(bitmap, chineseFont), name + " did not receive Chinese font.");
        Assert(ReferenceEquals(label.Atlas, chineseFont.Atlas), name + " Atlas does not match Font.Atlas.");
    }

    private static void TestPunchoutHudFontAtlasPaired()
    {
        dfAtlas englishAtlas = new dfAtlas("EnglishAtlas");
        dfAtlas chineseAtlas = new dfAtlas("ChineseAtlas");
        dfFont englishFont = new dfFont("EnglishFont", englishAtlas);
        dfFont chineseFont = new dfFont("ChineseFont", chineseAtlas);
        dfLabel.ChineseFont = chineseFont;
        dfLabel.ChineseLanguageActive = true;

        GameObject mgrGo = new GameObject();
        dfGUIManager manager = mgrGo.AddComponent<dfGUIManager>();
        manager.DefaultFont = englishFont;
        manager.DefaultAtlas = englishAtlas;
        GameUIRoot.HasInstance = true;
        GameUIRoot.Instance = new GameUIRoot { Manager = manager };

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        MinigamePunchoutSnapshot snap = new MinigamePunchoutSnapshot { HudVisible = 1, PlayerHealth = 100f, OpponentHealth = 100f };
        plugin.ApplyPunchoutHud(snap);
        AssertLabelPaired(plugin.minigameView.stars, chineseFont, "EtgmPunchoutStars");
        AssertLabelPaired(plugin.minigameView.role, chineseFont, "EtgmPunchoutRole");

        plugin.UpdateParallelPunchoutWaitingHud(new ParallelPunchoutStatus { ParticipantsMask = 3, DoneMask = 1, BestKeys = 2 });
        AssertLabelPaired(plugin.parallelWaitingLabel, chineseFont, "EtgmPunchoutWaiting");

        plugin.ShowParallelMinigameResult(new ParallelPunchoutTerminal
        {
            TeamOutcome = MinigameOutcome.PunchoutWin,
            WinnerSlot = 0,
            TeamKeys = 3,
            Rewards = new[] { 100 }
        });
        AssertLabelPaired(plugin.minigameResultLabel, chineseFont, "EtgmPunchoutResult");
    }

    private static void TestOxDeathUnresolvedHoldsPending()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(12, 12, out room, out data);
        for (int x = 2; x < 10; x++)
            for (int y = 2; y < 10; y++)
                data[x, y].type = CellType.PIT;

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
        EtgMultiplayerPlugin.Instance = plugin;
        AIActor carrier = new GameObject().AddComponent<AIActor>();
        carrier.ParentRoom = room;
        carrier.transform.position = new Vector3(4.5f, 4.5f, 0f);
        carrier.specRigidbody.UnitCenter = new Vector2(4.5f, 4.5f);

        Guid ownerId = Guid.NewGuid();
        var owner = new EtgMultiplayerPlugin.NpcOxOwner
        {
            Progress = new NpcOxProgress { Stage = 1, Flags = NpcOxSourceWire.Eligible, Requested = 1 },
            ArmCarrier = carrier
        };
        owner.Progress.Arm.State = 2;
        owner.Progress.Arm.Enemy = 1;
        plugin.npcOxOwners[ownerId] = owner;

        EtgMultiplayerPlugin.NpcOxDeathPostfix(carrier);
        Assert(owner.Progress.Arm.State != 3 && owner.Progress.Arm.State == 1,
            "Unresolved Ox drop must NOT advance to State = 3.");
        Assert(owner.ArmCarrier == null && owner.PendingArmDrop.Pending,
            "Unresolved Ox drop must clear dead carrier and hold pending drop.");

        // ShowNpcOxSources must not spawn anything while State != 3, and AssignNpcOxCarriers must not reassign.
        plugin.npcOxLocal = owner.Progress.Copy();
        plugin.ShowNpcOxSources();
        Assert(LootEngine.Spawned.Count == 0, "State != 3 must not spawn drop on ground.");
        AIActor spare = new GameObject().AddComponent<AIActor>();
        spare.ParentRoom = room;
        StaticReferenceManager.AllEnemies.Add(spare);
        plugin.AssignNpcOxCarriers(owner);
        Assert(owner.ArmCarrier == null && spare.AdditionalSimpleItemDrops.Count == 0,
            "Pending Ox drop must not assign a second carrier.");
    }

    private static void TestOxPendingResolvesOnceFloorAvailable()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(12, 12, out room, out data);
        for (int x = 2; x < 10; x++)
            for (int y = 2; y < 10; y++)
                data[x, y].type = CellType.PIT;

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
        EtgMultiplayerPlugin.Instance = plugin;
        AIActor carrier = new GameObject().AddComponent<AIActor>();
        carrier.ParentRoom = room;
        carrier.specRigidbody.UnitCenter = new Vector2(4.5f, 4.5f);

        var owner = new EtgMultiplayerPlugin.NpcOxOwner
        {
            Progress = new NpcOxProgress { Stage = 1, Flags = NpcOxSourceWire.Eligible, Requested = 1 },
            ArmCarrier = carrier
        };
        owner.Progress.Arm.State = 2;
        plugin.npcOxOwners[Guid.NewGuid()] = owner;

        EtgMultiplayerPlugin.NpcOxDeathPostfix(carrier);
        Assert(owner.Progress.Arm.State == 1 && owner.PendingArmDrop.Pending, "Expected pending drop before floor exists.");

        // Make one FLOOR cell available and resolve pending drop.
        data[6, 6].type = CellType.FLOOR;
        EtgMultiplayerPlugin.ResolvePendingNpcOxDrops(owner);
        Assert(owner.Progress.Arm.State == 3 && !owner.PendingArmDrop.Pending,
            "Pending Ox drop must advance to State = 3 once FLOOR resolves.");
        int cx = Mathf.FloorToInt(owner.Progress.Arm.X);
        int cy = Mathf.FloorToInt(owner.Progress.Arm.Y);
        Assert(data[cx, cy].type == CellType.FLOOR && cx == 6 && cy == 6,
            "Resolved Ox drop coordinates must lie on the FLOOR cell.");

        plugin.npcOxLocal = owner.Progress.Copy();
        plugin.ShowNpcOxSources();
        Assert(LootEngine.Spawned.Count == 1, "Resolved State=3 Ox drop must spawn once.");
    }

    private static void TestOxDeathResolvedPublishesState3()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(12, 12, out room, out data);
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
        EtgMultiplayerPlugin.Instance = plugin;
        AIActor carrier = new GameObject().AddComponent<AIActor>();
        carrier.ParentRoom = room;
        carrier.specRigidbody.UnitCenter = new Vector2(5.25f, 5.25f);

        var owner = new EtgMultiplayerPlugin.NpcOxOwner
        {
            Progress = new NpcOxProgress { Stage = 1, Flags = NpcOxSourceWire.Eligible, Requested = 2 },
            BalloonCarrier = carrier
        };
        owner.Progress.Balloons.State = 2;
        plugin.npcOxOwners[Guid.NewGuid()] = owner;

        EtgMultiplayerPlugin.NpcOxDeathPostfix(carrier);
        Assert(owner.Progress.Balloons.State == 3 && !owner.PendingBalloonDrop.Pending,
            "Valid FLOOR Ox death must immediately publish State = 3.");
        AssertApprox(owner.Progress.Balloons.X, 5.25f, "Valid FLOOR Ox x");
        AssertApprox(owner.Progress.Balloons.Y, 5.25f, "Valid FLOOR Ox y");
    }

    private static void TestGunslingRecoveryValidAndPitRelocate()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(12, 12, out room, out data);
        data[4, 4].type = CellType.PIT;

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        TalkDoerLite king = new GameObject().AddComponent<TalkDoerLite>();
        king.ParentRoom = room;
        PlayMakerFSM fsm = king.gameObject.AddComponent<PlayMakerFSM>();
        var task = new EtgMultiplayerPlugin.NpcGunslingTask
        {
            king = fsm,
            groundPosition = new Vector2(4.5f, 4.5f),
            groundState = new PickupState { pickupId = 100 }
        };
        var restore = new ClientJournalRestore { player = new GameObject().AddComponent<PlayerController>() };
        restore.player.CurrentRoom = room;
        plugin.RestoreNpcGunslingGround(task, restore);

        Assert(LootEngine.Spawned.Count == 1 && restore.created.Count == 1, "Gunsling ground drop should spawn.");
        int rx = Mathf.FloorToInt(LootEngine.Spawned[0].Position.x);
        int ry = Mathf.FloorToInt(LootEngine.Spawned[0].Position.y);
        Assert(data[rx, ry].type == CellType.FLOOR && !(rx == 4 && ry == 4),
            "Gunsling pit coordinate must relocate onto valid FLOOR.");
    }

    private static void TestGunslingRecoveryNoFloorDegrades()
    {
        RoomHandler room;
        DungeonData data;
        ResetWorld(12, 12, out room, out data);
        for (int x = 2; x < 10; x++)
            for (int y = 2; y < 10; y++)
                data[x, y].type = CellType.WALL;

        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        TalkDoerLite king = new GameObject().AddComponent<TalkDoerLite>();
        king.ParentRoom = room;
        PlayMakerFSM fsm = king.gameObject.AddComponent<PlayMakerFSM>();
        var task = new EtgMultiplayerPlugin.NpcGunslingTask
        {
            king = fsm,
            groundPosition = new Vector2(4.5f, 4.5f),
            groundState = new PickupState { pickupId = 100 }
        };
        var restore = new ClientJournalRestore { player = new GameObject().AddComponent<PlayerController>() };
        restore.player.CurrentRoom = room;
        restore.player.transform.position = new Vector3(5.5f, 5.5f, 0f);

        plugin.RestoreNpcGunslingGround(task, restore);
        Assert(LootEngine.Spawned.Count == 0 && restore.created.Count == 0
            && task.groundRestore == restore && task.ground == null,
            "No-floor gunsling recovery must retain pending with no inaccessible drop.");
        restore.completed = true;
        restore.dungeon = GameManager.Instance.Dungeon;
        plugin.npcGunslingTasks.Add(task);
        data[6, 6].type = CellType.FLOOR;
        Time.unscaledTime = 0.4f;
        plugin.TickNpcGunslingGroundRecovery();
        Assert(LootEngine.Spawned.Count == 1 && task.groundRestore == null && task.ground != null,
            "Pending Gunsling reward must complete once FLOOR exists.");
        AssertPunchoutDropCells(data, room);
        plugin.TickNpcGunslingGroundRecovery();
        Assert(LootEngine.Spawned.Count == 1, "Completed Gunsling reward must not spawn twice.");
    }

    private static string ReadSource(string sourceDir, string fileName)
    {
        string path = Path.Combine(sourceDir, fileName);
        Assert(File.Exists(path), "Missing source file: " + path);
        return File.ReadAllText(path);
    }

    private static void TestMenuAndPauseUseLabelFontApply(string sourceDir)
    {
        string menu = ReadSource(sourceDir, "EtgMultiplayerMenu.cs");
        Assert(menu.Contains("LabelFont.Apply(label, source.Font);"), "EtgMultiplayerMenu.cs must use LabelFont.Apply(label, source.Font).");
        Assert(!menu.Contains("label.Font = source.Font;"), "EtgMultiplayerMenu.cs must not assign label.Font directly.");

        string pause = ReadSource(sourceDir, "EtgMultiplayerPersonalPause.cs");
        Assert(pause.Contains("LabelFont.Apply(notice, font.Font);"), "EtgMultiplayerPersonalPause.cs must use LabelFont.Apply(notice, font.Font).");
        Assert(!pause.Contains("notice.Font = font.Font;"), "EtgMultiplayerPersonalPause.cs must not assign notice.Font directly.");
    }

    private static void TestCSharp5SyntaxContract(string sourceDir)
    {
        string[] files = new[]
        {
            "EtgMultiplayerLabelFont.cs",
            "EtgMultiplayerGroundDropPosition.cs"
        };
        for (int i = 0; i < files.Length; i++)
        {
            string text = ReadSource(sourceDir, files[i]);
            Assert(!text.Contains("?."), files[i] + " uses C# 6 null-conditional operator.");
            Assert(!text.Contains("$\""), files[i] + " uses C# 6 string interpolation.");
            Assert(!text.Contains("nameof("), files[i] + " uses C# 6 nameof.");
            Assert(!text.Contains("=>"), files[i] + " uses expression-bodied syntax/lambda.");
        }
    }
    }
}

public static class ThreePlayerBatch3Tests
{
    public static int Main(string[] args)
    {
        return EtgMultiplayerPlugin.RunAll(args);
    }
}
