using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

// R1 test dungeon (plan section 4.2/4.3).  A fixture-owned TestFloor made of
// exact native rooms.  It follows the Custom Rooms/GungeonAPI mechanism - swap
// the generator's assigned flow right after the LoopDungeonGenerator is
// constructed, controlled by a test flag - but builds every
// PrototypeDungeonRoom in C# instead of loading .room resources, because the
// fixed GungeonAPI/Alexandria reference is not installed in this workspace and
// installing dependencies is out of scope (plan 4.1's "minimum verified
// test-side factory" branch).  Field semantics (enemy GUID + position, exit
// positions/directions, reinforcement layers, category) follow Alexandria's
// RoomFactory.ApplyRoomData; the native generator still owns corridors, doors,
// sealing and unsealing.
public static class TestDungeonFactory
{
    public const string HubRoomName = "T00HUB";
    public const string FlowName = "etgm_test_floor_flow";
    // The floor prefab the test flow may replace.  The party always enters the
    // run through the foyer gate, which loads the castle as floor one; the
    // foyer itself never matches and is therefore never injected (R1-M06).
    public const string DefaultFloorPrefab = "base_castle";

    public static bool Enabled;
    public static bool LoadFailureProbe;
    public static string Layout = "groups";
    public static string FloorPrefab = DefaultFloorPrefab;
    public static bool DumpNativeFlow = true;
    public static int Generations;
    public static int Installs;
    public static int GenerationAttempts;
    public static string LastResult = "not-replaced";
    public static string NativeEntranceName;
    public static string NativeExitName;
    public static readonly List<string> Diagnostics = new List<string>();

    private static Harmony harmony;
    private static DungeonFlow installedFlow;
    private static readonly List<DungeonFlow> ownedFlows = new List<DungeonFlow>();
    private static readonly Dictionary<PrototypeDungeonRoom, string> flowRoomIds =
        new Dictionary<PrototypeDungeonRoom, string>();
    private static TestFlowTopology.Document topology;
    private static System.Diagnostics.Stopwatch generationClock;
    private static int exitPairSearches;
    public static Action<string> TraceSink;
    private static readonly Dictionary<string, PrototypeDungeonRoom> builtRooms =
        new Dictionary<string, PrototypeDungeonRoom>(StringComparer.Ordinal);
    private static readonly List<TestRoomSpec> builtSpecs = new List<TestRoomSpec>();

    // ---------------------------------------------------------------- specs

    public sealed class Anchor
    {
        public string Name;
        // Fractions of the live room rectangle, always measured from the
        // bottom-left corner outward.  Anchors are resolved at runtime against
        // the generated RoomHandler, so a room rotation cannot move them off
        // the fixture's intent (rooms are plain rectangles on purpose).
        public float X;
        public float Y;
        public bool CellCoordinates;
        public Anchor(string name, float x, float y) { Name = name; X = x; Y = y; }
    }

    public sealed class EnemyPlacement
    {
        public string Guid;
        public IntVector2 Cell;
        public EnemyPlacement(string guid, IntVector2 cell) { Guid = guid; Cell = cell; }
    }

    public sealed class TestRoomSpec
    {
        public string Id;
        public int Width;
        public int Height;
        public PrototypeDungeonRoom.RoomCategory Category = PrototypeDungeonRoom.RoomCategory.NORMAL;
        public bool Combat;
        public readonly List<IntVector2> DoorCells = new List<IntVector2>();
        public readonly List<Anchor> Anchors = new List<Anchor>();
        public readonly List<EnemyPlacement> Enemies = new List<EnemyPlacement>();
        public readonly List<Vector2> Pits = new List<Vector2>();
        public string Source = "";
        public string ContentHash = "";
        public PrototypeDungeonRoom Room;
        public TestDungeonAssets.Room Document;
    }

    // One real, low-health enemy that exists in this game build and is already
    // used by the currency fixture; the target rooms only need a body that can
    // be killed natively.
    public const string TargetEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan

    private static void AddAnchors(TestRoomSpec spec, params string[] names)
    {
        // Anchors are declared in a deterministic, rotation-safe order: a ring
        // of increasing radius around the room centre plus the four corners.
        // `ScenarioCoordinator.ResolveAnchor` maps them onto the live rect.
        float[] ringX = new float[] { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f, 0.5f, 0.35f, 0.65f, 0.15f, 0.85f, 0.5f, 0.25f };
        float[] ringY = new float[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.35f, 0.65f, 0.35f, 0.65f, 0.5f, 0.2f, 0.75f };
        for (int i = 0; i < names.Length; i++)
            spec.Anchors.Add(new Anchor(names[i], ringX[i % ringX.Length], ringY[i % ringY.Length]));
    }

    public static List<TestRoomSpec> BuildSpecs(string layout)
    {
        return TestDungeonAssets.LoadSpecs(layout);
    }

    private static List<TestRoomSpec> LegacyDraftSpecs(string layout)
    {
        List<TestRoomSpec> specs = new List<TestRoomSpec>();

        TestRoomSpec hub = new TestRoomSpec { Id = HubRoomName, Width = 24, Height = 18, Source = "R1 4.3 Hub" };
        // Every exit is two cells wide: native rooms define 2-cell door gaps
        // (measured Castle_Normal_CourtyardOnly_001: exits=4 x2 cells each),
        // and a 1-cell exit makes every composite build fail (measured
        // failsRegen climbing with zero successful generations).
        for (int i = 0; i < 3; i++)
        {
            hub.DoorCells.Add(new IntVector2(6 + i * 6, hub.Height - 1)); // NORTH
            hub.DoorCells.Add(new IntVector2(7 + i * 6, hub.Height - 1));
            hub.DoorCells.Add(new IntVector2(6 + i * 6, 0));              // SOUTH
            hub.DoorCells.Add(new IntVector2(7 + i * 6, 0));
        }
        hub.DoorCells.Add(new IntVector2(0, 5));   // WEST
        hub.DoorCells.Add(new IntVector2(0, 6));
        hub.DoorCells.Add(new IntVector2(0, 13));
        hub.DoorCells.Add(new IntVector2(0, 14));
        hub.DoorCells.Add(new IntVector2(hub.Width - 1, 5));  // EAST
        hub.DoorCells.Add(new IntVector2(hub.Width - 1, 6));
        hub.DoorCells.Add(new IntVector2(hub.Width - 1, 13));
        hub.DoorCells.Add(new IntVector2(hub.Width - 1, 14));
        AddAnchors(hub, "spawn0", "spawn1", "spawn2", "spawn3", "center", "syncMarker", "exitPad", "doorPad");
        specs.Add(hub);

        specs.Add(LeafSpec("T01", 24, 18, false, "R1 4.3 T01 Player; FourPlayerRoutesScenario formation",
            new string[] { "spawn0", "spawn1", "spawn2", "spawn3", "rollPad", "hitPad", "north", "south", "east", "west" }));
        specs.Add(LeafSpec("T02", 36, 24, true, "R1 4.3 T02 Weapon; FourPlayerShots/Meshes scenarios",
            new string[] { "lane0", "lane1", "lane2", "lane3", "laneE0", "laneE1", "laneE2", "laneE3",
                "laneW0", "laneW1", "laneW2", "laneW3", "supply" }, 4, 6f));
        specs.Add(LeafSpec("T03", 32, 24, true, "R1 4.3 T03 Projectile; ProjectileRuntimeTests",
            new string[] { "ownerTerminal", "bounceN", "bounceS", "pierceA", "pierceB", "burst" }));
        specs.Add(LeafSpec("T04", 48, 32, true, "R1 4.3 T04 Enemy; FourPlayerCombat/Boss/EnemyVisual",
            new string[] { "arena0", "arena1", "arena2", "arena3", "arena4", "arena5",
                "sealWest", "bossBay", "lootPad" }, 6, 8f));
        specs.Add(LeafSpec("T05", 28, 20, false, "R1 4.3 T05 Pickup; FourPlayerCurrency/Pickups scenarios",
            new string[] { "coinSource", "walkIn", "consume", "equipA", "equipB", "snapshot" }));
        specs.Add(LeafSpec("T06", 40, 28, false, "R1 4.3 T06 Effects; FourPlayerEnvironmentScenario",
            new string[] { "waterZone", "oilZone", "poisonZone", "iceZone", "tableA", "tableB",
                "breakA", "breakB", "secretDoor" }));
        specs.Add(LeafSpec("T07", 24, 20, false, "R1 4.3 T07 Death/Revive; FourPlayerLifecycleScenario",
            new string[] { "downA", "downB", "rescueNear", "cancelZone", "hurtPad" }));
        specs.Add(LeafSpec("T08", 28, 24, true, "R1 4.3 T08 Reconnect; FourPlayerReconnect/HostContinuation",
            new string[] { "snapshotPad", "outagePad", "lateJoinPad", "resumePad" }, 2, 6f));
        TestRoomSpec stress = LeafSpec("T09", 48, 36, true, "R1 4.3 T09 Stress; FourPlayerStutterScenario",
            new string[] { "arenaCenter", "churnA", "churnB", "ring0", "ring1", "ring2", "ring3",
                "ring4", "ring5", "ring6", "ring7" }, 8, 10f);
        specs.Add(stress);

        // Layout variants (plan 4.3: a few grouping hubs are allowed when the
        // native generator rejects the star).  The room set and case IDs do not
        // change between variants.
        foreach (TestRoomSpec spec in specs) spec.ContentHash = HashSpec(spec);
        return specs;
    }

    private static TestRoomSpec LeafSpec(string id, int width, int height, bool combat, string source,
        string[] anchors, int enemies = 0, float enemyInset = 6f)
    {
        TestRoomSpec spec = new TestRoomSpec { Id = id, Width = width, Height = height, Combat = combat, Source = source };
        // One 2-cell-wide door per leaf room, on the south wall next to the
        // room centre (native rooms never define 1-cell exits).
        spec.DoorCells.Add(new IntVector2(width / 2 - 1, 0));
        spec.DoorCells.Add(new IntVector2(width / 2, 0));
        AddAnchors(spec, anchors);
        if (enemies > 0)
        {
            // Enemies are placed on a symmetric horizontal line so a rotated
            // room keeps them inside the walkable area; the fixture always
            // finds them through the live room's enemy list, never by position.
            float step = (width - 2f * enemyInset) / Mathf.Max(1, enemies - 1);
            for (int i = 0; i < enemies; i++)
            {
                int x = Mathf.RoundToInt(enemyInset + step * i);
                int y = Mathf.RoundToInt(height * 0.5f + ((i % 2 == 0) ? 3f : -3f));
                x = Mathf.Clamp(x, 2, width - 3);
                y = Mathf.Clamp(y, 3, height - 4);
                spec.Enemies.Add(new EnemyPlacement(TargetEnemyGuid, new IntVector2(x, y)));
            }
        }
        return spec;
    }

    private static string HashSpec(TestRoomSpec spec)
    {
        StringBuilder text = new StringBuilder();
        text.Append(spec.Id).Append('|').Append(spec.Width).Append('x').Append(spec.Height)
            .Append('|').Append(spec.Combat ? "combat" : "plain");
        foreach (IntVector2 door in spec.DoorCells) text.Append("|d").Append(door.x).Append(',').Append(door.y);
        foreach (Anchor anchor in spec.Anchors) text.Append("|a").Append(anchor.Name).Append(':')
            .Append(anchor.X.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
            .Append(anchor.Y.ToString("0.###", CultureInfo.InvariantCulture));
        foreach (EnemyPlacement enemy in spec.Enemies) text.Append("|e").Append(enemy.Guid).Append('@')
            .Append(enemy.Cell.x).Append(',').Append(enemy.Cell.y);
        uint hash = 2166136261;
        foreach (byte value in Encoding.UTF8.GetBytes(text.ToString()))
            hash = unchecked((hash ^ value) * 16777619);
        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------ room build

    public static PrototypeDungeonRoom BuildRoom(TestRoomSpec spec)
    {
        PrototypeDungeonRoom room = ScriptableObject.CreateInstance<PrototypeDungeonRoom>();
        room.name = spec.Id;
        room.category = spec.Category;
        room.Width = spec.Width;
        room.Height = spec.Height;
        room.RoomId = 1900000000 + int.Parse(TestRoomManifest.Fnv(spec.Id).Substring(0, 6), NumberStyles.HexNumber);
        room.allowFloorDecoration = false;
        room.allowWallDecoration = false;
        // A hand-built room has no serialized asset behind it, so every
        // reference field the native builder touches must be initialised here:
        // NotifyPlacedRoomData dereferences injectionFlags
        // (RuntimeInjectionFlags.Merge NullReferenceException, measured
        // 2026-09-13 05:35) and CheckPrerequisites dereferences prerequisites.
        // A null here does not fail loudly - it kills the generation coroutine
        // and the floor stays loading forever.
        room.pits = new List<PrototypeRoomPitEntry>();
        room.placedObjects = new List<PrototypePlacedObjectData>();
        room.placedObjectPositions = new List<Vector2>();
        room.eventTriggerAreas = new List<PrototypeEventTriggerArea>();
        room.prerequisites = new List<DungeonPrerequisite>();
        room.excludedOtherRooms = new List<PrototypeDungeonRoom>();
        room.injectionFlags = new RuntimeInjectionFlags();
        room.additionalObjectLayers = new List<PrototypeRoomObjectLayer>();
        room.paths = new List<SerializedPath>();
        room.rectangularFeatures = new List<PrototypeRectangularFeature>();
        PrototypeDungeonRoomCellData[] cells = new PrototypeDungeonRoomCellData[spec.Width * spec.Height];
        for (int y = 0; y < spec.Height; y++)
        {
            for (int x = 0; x < spec.Width; x++)
            {
                bool border = spec.Document != null && !TestDungeonAssets.Walkable(spec.Document, x, y);
                bool pit = false;
                foreach (Vector2 candidate in spec.Pits)
                    if (Mathf.RoundToInt(candidate.x) == x && Mathf.RoundToInt(candidate.y) == y) pit = true;
                PrototypeDungeonRoomCellData cell = new PrototypeDungeonRoomCellData(string.Empty,
                    pit ? CellType.PIT : border ? CellType.WALL : CellType.FLOOR);
                cell.appearance = new PrototypeDungeonRoomCellAppearance
                {
                    OverrideFloorType = CellVisualData.CellFloorType.Stone
                };
                cells[y * spec.Width + x] = cell;
            }
        }
        room.FullCellData = cells;
        room.exitData = new PrototypeRoomExitData { exits = new List<PrototypeRoomExit>() };
        if (spec.Document != null) TestDungeonAssets.Populate(room, spec);
        foreach (IntVector2 door in spec.DoorCells)
        {
            // AddExitPosition takes the room-space cell that touches floor; the
            // native representation derives the outward exit direction from it.
            room.exitData.AddExitPosition(door.x, door.y, room);
        }
        if (spec.Enemies.Count > 0)
        {
            foreach (EnemyPlacement enemy in spec.Enemies)
            {
                PrototypePlacedObjectData placed = TestDungeonAssets.EnemyObject(enemy.Guid, enemy.Cell.x, enemy.Cell.y);
                // RoomHandler instantiates each populated source independently.
                // EnemyObject already supplies a placeable; a second GUID
                // would spawn a second, unowned actor at the same position.
                placed.layer = 0;
                placed.spawnChance = 1f;
                placed.contentsBasePosition = enemy.Cell.ToVector2();
                placed.xMPxOffset = 0;
                placed.yMPxOffset = 0;
                placed.fieldData = new List<PrototypePlacedObjectFieldData>();
                placed.instancePrerequisites = new DungeonPrerequisite[0];
                placed.linkedTriggerAreaIDs = new List<int>();
                room.placedObjects.Add(placed);
                room.placedObjectPositions.Add(enemy.Cell.ToVector2());
            }
        }
        room.roomEvents = new List<RoomEventDefinition>();
        if (spec.Combat)
        {
            room.roomEvents.Add(new RoomEventDefinition(RoomEventTriggerCondition.ON_ENTER_WITH_ENEMIES,
                RoomEventTriggerAction.SEAL_ROOM));
            room.roomEvents.Add(new RoomEventDefinition(RoomEventTriggerCondition.ON_ENEMIES_CLEARED,
                RoomEventTriggerAction.UNSEAL_ROOM));
        }
        room.UpdatePrecalculatedData();
        spec.Room = room;
        return room;
    }

    public static List<TestRoomSpec> CurrentSpecs()
    {
        if (builtSpecs.Count == 0) BuildAll(Layout);
        return builtSpecs;
    }

    public static PrototypeDungeonRoom RoomById(string id)
    {
        if (builtRooms.Count == 0) BuildAll(Layout);
        PrototypeDungeonRoom room;
        return builtRooms.TryGetValue(id, out room) ? room : null;
    }

    public static PrototypeDungeonRoom FlowPrototype(string id)
    {
        PrototypeDungeonRoom room;
        if (builtRooms.TryGetValue(id, out room)) return room;
        if (installedFlow == null) return null;
        string nativeName = id == "ENTRANCE" ? NativeEntranceName : id == "EXIT" ? NativeExitName : null;
        foreach (DungeonFlowNode node in installedFlow.AllNodes)
            if (node.overrideExactRoom != null && node.overrideExactRoom.name == nativeName) return node.overrideExactRoom;
        return null;
    }

    // P5-21②c：房间 JSON 里声明、但**不能**经 `room.placedObjects` 落地的物件在这里补生成。
    // 目前只有 `pickup`：`DungeonPlaceable` 的非数据库 prefab 通道只认
    // `DungeonPlaceableBehaviour`（宝箱有、拾取物没有），所以改用**原生投放路径**
    // `LootEngine.SpawnItem`（游戏自己往地上丢东西用的就是它）。位置来自房间 JSON 的锚点、
    // prefab 来自 `PickupObjectDatabase` 的 item id ⇒ 四端仍然逐字节一致地得到同一个物件。
    // P5-23①d：吊灯/锯片/滚木/塌方这四类**不能**经 `room.placedObjects` 落地（生成期 NRE，见 F.59/F.60），
    // 所以直连 `Instantiate` 到锚点并按原生契约调用 `ConfigureOnPlacement(room)`。
    // 摆放位置与 prefab 仍由房间 JSON 决定（确定性），只是绕开原型放置期对尺寸/层的依赖。
    public static List<Component> MaterializeDeferredTrapFamilies(string roomId)
    {
        List<Component> spawned = new List<Component>();
        DeferredDiagnostics.Clear();
        RoomHandler room = ScenarioOracle.Room(roomId);
        foreach (TestRoomSpec spec in builtSpecs)
        {
            if (spec.Id != roomId || spec.Document == null) continue;
            foreach (TestDungeonAssets.Placeable item in spec.Document.placeables ?? new TestDungeonAssets.Placeable[0])
            {
                if (!TestDungeonAssets.IsDeferredPlaceable(item.kind)) continue;
                GameObject prefab;
                try { prefab = TestDungeonAssets.ResolvePlaceable(item); }
                catch (Exception error)
                {
                    // 硬种类（F.61/F.66 的四类）：prefab 缺失必须让设施判红。
                    if (!TestDungeonAssets.IsSoftPlaceable(item.kind)) throw;
                    // 软种类（P5-22/P5-23 的新增探针）：如实记录"夹具构造不出来"，由用例降级，
                    // 绝不用夹具缺口把产品判红。
                    DeferredDiagnostics.Add(item.id + "=" + item.kind + ":unavailable(" + error.Message + ")");
                    continue;
                }
                Vector2 position;
                string problem;
                if (!ScenarioOracle.TryAnchor(roomId, item.anchor, out position, out problem))
                    throw new InvalidDataException(problem);
                // 软种类（P5-22/P5-23 的探针类）：物化**全过程**（Instantiate / ConfigureOnPlacement /
                // 悬挂触发区登记）都不许把整跑判红 —— 任何一步失败都记成"这一件夹具构造不出来"的证据，
                // 并把半成品销毁，绝不留下脏对象影响后面的用例。
                GameObject clone = null;
                try
                {
                    clone = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
                    clone.name = prefab.name + "(Deferred)";
                    DungeonPlaceableBehaviour behaviour = clone.GetComponent<DungeonPlaceableBehaviour>();
                    if (behaviour == null) behaviour = clone.GetComponentInChildren<DungeonPlaceableBehaviour>(true);
                    if (behaviour != null && room != null)
                    {
                        System.Reflection.MethodInfo configure = behaviour.GetType().GetMethod("ConfigureOnPlacement",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public,
                            null, new Type[] { typeof(RoomHandler) }, null);
                        if (configure != null) configure.Invoke(behaviour, new object[] { room });
                    }
                    // P5-23①e'：悬挂物（吊灯/塌方）**必须**有房间的"事件触发区"才会生成触发物。
                    // 原生登记在房间装配期：`prototypePlacedObjectData.linkedTriggerAreaIDs`
                    // → `eventTriggerAreas[key].AddGameObject(go)`（`decompiled/Dungeonator/RoomHandler.cs:2594-2601`）。
                    // 缺它的后果（F.62 实测）：`HangingObjectController.Start()` 在
                    // `m_room.GetEventTriggerAreaFromObject(this)` 处直接 return
                    // （`decompiled/HangingObjectController.cs:78-101`）⇒ "链子上的开关"不存在 ⇒ 永不下落，
                    // 用例只能记 `armed=False`。夹具按原生语义补一个区，这条链路才有判据。
                    HangingObjectController hanging = clone.GetComponentInChildren<HangingObjectController>(true);
                    if (hanging != null) RegisterHangingTriggerArea(room, clone, position);
                    spawned.Add(behaviour != null ? (Component)behaviour : (Component)clone.transform);
                }
                catch (Exception error)
                {
                    if (clone != null) UnityEngine.Object.Destroy(clone);
                    if (!TestDungeonAssets.IsSoftPlaceable(item.kind)) throw;
                    DeferredDiagnostics.Add(item.id + "=" + item.kind + ":unavailable("
                        + error.GetType().Name + ":" + error.Message + ")");
                }
            }
        }
        return spawned;
    }

    // 软种类在延迟物化里失败的**确切原因**（用例读它写 PHASE-DEGRADED 证据）。
    public static readonly List<string> DeferredDiagnostics = new List<string>();

    // P5-23①e'：等价于原生房间原型的 `linkedTriggerAreaIDs` 登记。触发区的作用有两层：
    // `Start()` 用 `initialPosition` 生成那件 `MinorBreakable`（打破它 → `TriggerFallBroken`），
    // 以及 `tempDataObject` 让同一区里的多个悬挂物共享同一个开关。
    private static readonly FieldInfo RoomEventTriggerAreas = typeof(RoomHandler).GetField("eventTriggerAreas",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static void RegisterHangingTriggerArea(RoomHandler room, GameObject clone, Vector2 position)
    {
        if (room == null) throw new InvalidDataException("R1 hanging object has no room to register on");
        if (RoomEventTriggerAreas == null)
            throw new InvalidDataException("R1 RoomHandler.eventTriggerAreas field is missing");
        List<RoomEventTriggerArea> areas = RoomEventTriggerAreas.GetValue(room) as List<RoomEventTriggerArea>;
        if (areas == null) throw new InvalidDataException("R1 room exposes no event trigger area list");
        IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
        // `AddGameObject` 会对 `initialPosition + (0..1, 0..2)` 这 6 格写戳记 ⇒ 起点必须留出余量。
        IntVector2 min = room.area.basePosition;
        IntVector2 last = min + room.area.dimensions - new IntVector2(2, 3);
        if (last.x < min.x) last.x = min.x;
        if (last.y < min.y) last.y = min.y;
        if (cell.x < min.x) cell.x = min.x;
        if (cell.y < min.y) cell.y = min.y;
        if (cell.x > last.x) cell.x = last.x;
        if (cell.y > last.y) cell.y = last.y;
        RoomEventTriggerArea area = new RoomEventTriggerArea();
        area.initialPosition = cell;
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 3; j++) area.triggerCells.Add(cell + new IntVector2(i, j));
        area.AddGameObject(clone);
        areas.Add(area);
        Diagnostics.Add("hanging-trigger-area\t" + room.GetRoomName() + "\t" + cell.x + "," + cell.y
            + "\tevents=" + area.events.Count);
    }

    public static List<PickupObject> MaterializeDeferredPlaceables(string roomId)
    {
        List<PickupObject> spawned = new List<PickupObject>();
        foreach (TestRoomSpec spec in builtSpecs)
        {
            if (spec.Id != roomId || spec.Document == null) continue;
            foreach (TestDungeonAssets.Placeable item in spec.Document.placeables ?? new TestDungeonAssets.Placeable[0])
            {
                if (item.kind != "pickup") continue;
                PickupObject source = PickupObjectDatabase.GetById(item.item);
                if (source == null || source.gameObject == null)
                    throw new InvalidDataException("R1 pickup id " + item.item + " is unavailable");
                Vector2 position;
                string problem;
                if (!ScenarioOracle.TryAnchor(roomId, item.anchor, out position, out problem))
                    throw new InvalidDataException(problem);
                DebrisObject debris = LootEngine.SpawnItem(source.gameObject, position, Vector2.zero, 0f,
                    false, false, true);
                if (debris == null) throw new InvalidDataException("R1 pickup spawn failed " + roomId + "/" + item.id);
                PickupObject pickup = debris.GetComponent<PickupObject>();
                if (pickup == null) pickup = debris.GetComponentInChildren<PickupObject>();
                if (pickup == null) throw new InvalidDataException("R1 spawned pickup has no PickupObject " + roomId + "/" + item.id);
                spawned.Add(pickup);
            }
        }
        return spawned;
    }

    private static void BuildAll(string layout)
    {
        builtRooms.Clear();
        builtSpecs.Clear();
        List<TestRoomSpec> specs = BuildSpecs(layout);
        foreach (TestRoomSpec spec in specs)
        {
            builtRooms[spec.Id] = BuildRoom(spec);
            builtSpecs.Add(spec);
        }
    }

    // -------------------------------------------------------------- the flow

    public static DungeonFlow BuildFlow(Dungeon dungeon)
    {
        TestDungeonAssets.NativeDungeon = dungeon;
        DungeonFlow native = dungeon.PatternSettings.flows[0];
        DungeonFlow flow = ScriptableObject.CreateInstance<DungeonFlow>();
        ownedFlows.Add(flow);
        flow.name = FlowName;
        flow.subtypeRestrictions = new List<DungeonFlowSubtypeRestriction>();
        flow.flowInjectionData = new List<ProceduralFlowModifierData>();
        flow.sharedInjectionData = new List<SharedInjectionData>();
        flow.fallbackRoomTable = native.fallbackRoomTable;
        flow.evolvedRoomTable = native.fallbackRoomTable;
        flow.phantomRoomTable = native.fallbackRoomTable;
        flow.Initialize();
        PrototypeDungeonRoom entranceRoom = ResolveEntranceRoom(dungeon, native);
        PrototypeDungeonRoom exitRoom = ResolveExitRoom(dungeon, native);
        if (entranceRoom == null || exitRoom == null) throw new InvalidDataException("R1 missing native entrance/exit");
        NativeEntranceName = entranceRoom.name;
        NativeExitName = exitRoom.name;
        Diag("native entrance " + DescribeRoomExits(entranceRoom));
        Diag("native exit " + DescribeRoomExits(exitRoom));
        Dictionary<string, DungeonFlowNode> nodes = new Dictionary<string, DungeonFlowNode>();
        DungeonFlowNode entrance = ExactNode(flow, entranceRoom);
        entrance.roomCategory = entranceRoom.category;
        flow.AddNodeToFlow(entrance, null);
        flow.FirstNode = entrance;
        DungeonFlowNode exit = ExactNode(flow, exitRoom);
        exit.roomCategory = exitRoom.category;
        foreach (TestRoomSpec spec in CurrentSpecs())
        {
            DungeonFlowNode node = ExactNode(flow, RoomById(spec.Id));
            node.roomCategory = spec.Category;
            DeclareChildren(node, 0);
            nodes.Add(spec.Id, node);
        }
        if (LoadFailureProbe) throw new InvalidDataException("R1_SELFTEST_LOAD_FAILURE after owned room/flow allocation");
        DeclareChildren(exit, 0);
        if (Layout == "probe")
        {
            topology = null;
            flow.AddNodeToFlow(exit, entrance);
            flow.AddNodeToFlow(nodes[HubRoomName], entrance);
            flow.AddNodeToFlow(nodes["T01"], nodes[HubRoomName]);
            DeclareChildren(entrance, 2);
            DeclareChildren(nodes[HubRoomName], 1);
        }
        else
        {
            nodes.Add("ENTRANCE", entrance);
            nodes.Add("EXIT", exit);
            Dictionary<string, PrototypeDungeonRoom> prototypes = new Dictionary<string, PrototypeDungeonRoom>();
            flowRoomIds.Clear();
            foreach (KeyValuePair<string, DungeonFlowNode> pair in nodes)
            {
                prototypes.Add(pair.Key, pair.Value.overrideExactRoom);
                flowRoomIds.Add(pair.Value.overrideExactRoom, pair.Key);
            }
            topology = TestFlowTopology.Load();
            Dictionary<string, IntVector2> placement = TestFlowTopology.Validate(topology, prototypes);
            foreach (TestFlowTopology.Edge edge in topology.edges)
                flow.AddNodeToFlow(nodes[edge.child], nodes[edge.parent]);
            foreach (DungeonFlowNode node in flow.AllNodes) DeclareChildren(node, node.childNodeGuids.Count);
            foreach (KeyValuePair<string, IntVector2> planned in placement)
                Diag("planned " + planned.Key + " base=" + planned.Value);
        }
        foreach (DungeonFlowNode node in flow.AllNodes)
        {
            int degree = node.childNodeGuids.Count + (node == entrance ? 0 : 1);
            int exits = node.overrideExactRoom.exitData.exits.Count;
            if (degree > exits) throw new InvalidDataException("R1 node " + node.overrideExactRoom.name
                + ": " + degree + " connections require more than " + exits + " exits");
        }
        LastResult = Layout == "probe" ? "probe" : "groups";
        Diag(DescribeFlow(flow));
        return flow;
    }

    private static DungeonFlow LegacyDraftFlow(Dungeon dungeon)
    {
        DungeonFlow baseFlow = null;
        try
        {
            if (dungeon != null && dungeon.PatternSettings != null && dungeon.PatternSettings.flows != null
                && dungeon.PatternSettings.flows.Count > 0) baseFlow = dungeon.PatternSettings.flows[0];
        }
        catch (Exception e) { Diag("base flow lookup failed: " + e.Message); }

        DungeonFlow flow = ScriptableObject.CreateInstance<DungeonFlow>();
        flow.name = FlowName;
        // NO subtype restrictions: the default DungeonFlowSubtypeRestriction
        // means "at most 1 NORMAL room" (baseCategoryRestriction=NORMAL,
        // maximumRoomsOfSubtype=1), so the first placed room zeroes the budget
        // and every later NORMAL room - including the corridor fillers the
        // builder pulls from the fallback table - gets excluded, which fails
        // every composite build (measured: endless "Failed generation
        // iteration" with failsRegen climbing).
        flow.subtypeRestrictions = new List<DungeonFlowSubtypeRestriction>();
        flow.flowInjectionData = new List<ProceduralFlowModifierData>();
        flow.sharedInjectionData = new List<SharedInjectionData>();
        if (baseFlow != null)
        {
            flow.fallbackRoomTable = baseFlow.fallbackRoomTable;
            flow.evolvedRoomTable = baseFlow.evolvedRoomTable != null ? baseFlow.evolvedRoomTable : baseFlow.fallbackRoomTable;
            flow.phantomRoomTable = baseFlow.phantomRoomTable != null ? baseFlow.phantomRoomTable : baseFlow.fallbackRoomTable;
        }
        flow.Initialize();

        PrototypeDungeonRoom entranceRoom = ResolveEntranceRoom(dungeon, baseFlow);
        Diag("entrance room resolved=" + (entranceRoom != null ? (entranceRoom.name + " cat=" + entranceRoom.category) : "<none>"));
        if (entranceRoom == null)
        {
            LastResult = "invalid: no native entrance room asset";
            return null;
        }
        // The native floor generator only finishes a floor whose flow reaches a
        // real EXIT room (that is where it places the run elevator); without
        // one the generator spins forever and the floor never leaves loading
        // (measured 2026-09-13: four processes stuck loading, failsRegen=0).
        // The reference CreateEntranceExitFlow/CreateDebugFlow both hang the
        // exit room off the entrance node, and so does this fixture.
        PrototypeDungeonRoom exitRoom = ResolveExitRoom(dungeon, baseFlow);
        Diag("exit room resolved=" + (exitRoom != null ? (exitRoom.name + " cat=" + exitRoom.category) : "<none>"));
        if (exitRoom == null)
        {
            LastResult = "invalid: no native exit room asset";
            return null;
        }

        DungeonFlowNode entrance = new DungeonFlowNode(flow) { overrideExactRoom = entranceRoom };
        flow.FirstNode = entrance;
        flow.AddNodeToFlow(entrance, null);
        DungeonFlowNode exitNode = new DungeonFlowNode(flow) { overrideExactRoom = exitRoom };
        flow.AddNodeToFlow(exitNode, entrance);
        DeclareChildren(entrance, 2);

        List<TestRoomSpec> specs = CurrentSpecs();
        string layout = Layout == null ? "star" : Layout.ToLowerInvariant();
        if (layout == "chain")
        {
            // Reference-faithful fallback: one hub between every pair of rooms.
            DungeonFlowNode last = entrance;
            foreach (TestRoomSpec spec in specs)
            {
                if (spec.Id == HubRoomName) continue;
                DungeonFlowNode child = ExactNode(flow, RoomById(spec.Id));
                DeclareChildren(child, 1);
                flow.AddNodeToFlow(child, last);
                DeclareChildren(last, 1);
                last = child;
            }
            DeclareChildren(last, 0);
            LastResult = "chain";
            return flow;
        }

        int groupCount = layout == "groups" ? 3 : 1;
        List<TestRoomSpec> leaves = new List<TestRoomSpec>();
        foreach (TestRoomSpec spec in specs) if (spec.Id != HubRoomName) leaves.Add(spec);
        if (layout == "probe")
        {
            // Compatibility experiment (plan 4.1/4.8 step 2): the smallest
            // useful exact-room test - entrance -> hub -> two leaves.
            List<TestRoomSpec> probe = new List<TestRoomSpec>();
            foreach (TestRoomSpec spec in leaves)
                if (spec.Id == "T01" || spec.Id == "T05") probe.Add(spec);
            leaves = probe;
            layout = "star";
        }
        if (DumpNativeFlow)
        {
            Diag("hub exits: " + DescribeRoomExits(RoomById(HubRoomName)));
            Diag("T01 exits: " + DescribeRoomExits(RoomById("T01")));
            Diag("T09 exits: " + DescribeRoomExits(RoomById("T09")));
            // A native NORMAL room from the same fallback table, for an
            // exit-semantics side-by-side (cell count per exit, door flag,
            // exit type): a 1-cell exit or a wrong type is exactly the kind of
            // difference that makes every composite build fail.
            PrototypeDungeonRoom native = FindTableRoom(baseFlow, PrototypeDungeonRoom.RoomCategory.NORMAL);
            if (native != null) Diag("native-normal exits: " + DescribeRoomExits(native));
        }
        int perGroup = Mathf.CeilToInt(leaves.Count / (float)groupCount);
        if (layout == "groups")
        {
            List<DungeonFlowNode> groups = new List<DungeonFlowNode>();
            for (int g = 0; g < groupCount; g++)
            {
                TestRoomSpec groupSpec = new TestRoomSpec
                {
                    Id = "T00G" + (g + 1),
                    Width = 20,
                    Height = 16,
                    Source = "R1 4.3 grouping hub"
                };
                groupSpec.DoorCells.Add(new IntVector2(9, 0));
                groupSpec.DoorCells.Add(new IntVector2(10, 0));
                groupSpec.DoorCells.Add(new IntVector2(0, 8));
                groupSpec.DoorCells.Add(new IntVector2(19, 8));
                groupSpec.DoorCells.Add(new IntVector2(9, 15));
                groupSpec.DoorCells.Add(new IntVector2(10, 15));
                groupSpec.ContentHash = HashSpec(groupSpec);
                PrototypeDungeonRoom groupRoom = BuildRoom(groupSpec);
                builtRooms[groupSpec.Id] = groupRoom;
                DungeonFlowNode groupNode = ExactNode(flow, groupRoom);
                groups.Add(groupNode);
            }
            DungeonFlowNode hub = ExactNode(flow, RoomById(HubRoomName));
            flow.AddNodeToFlow(hub, entrance);
            DeclareChildren(hub, groups.Count);
            int groupIndex = 0;
            foreach (DungeonFlowNode groupNode in groups)
            {
                flow.AddNodeToFlow(groupNode, hub);
                int members = 0;
                for (int i = groupIndex * perGroup; i < Math.Min(leaves.Count, (groupIndex + 1) * perGroup); i++)
                {
                    TestRoomSpec spec = leaves[i];
                    DungeonFlowNode child = ExactNode(flow, RoomById(spec.Id));
                    flow.AddNodeToFlow(child, groupNode);
                    DeclareChildren(child, 0);
                    members++;
                }
                DeclareChildren(groupNode, members);
                groupIndex++;
            }
            LastResult = "groups";
            return flow;
        }

        DungeonFlowNode hubNode = ExactNode(flow, RoomById(HubRoomName));
        flow.AddNodeToFlow(hubNode, entrance);
        DeclareChildren(hubNode, leaves.Count);
        foreach (TestRoomSpec spec in leaves)
        {
            DungeonFlowNode child = ExactNode(flow, RoomById(spec.Id));
            flow.AddNodeToFlow(child, hubNode);
            DeclareChildren(child, 0);
        }
        LastResult = "star";
        return flow;
    }

    private static DungeonFlowNode ExactNode(DungeonFlow flow, PrototypeDungeonRoom room)
    {
        DungeonFlowNode node = new DungeonFlowNode(flow) { overrideExactRoom = room };
        byte[] identity;
        using (System.Security.Cryptography.SHA256 hash = System.Security.Cryptography.SHA256.Create())
            identity = hash.ComputeHash(Encoding.UTF8.GetBytes(FlowName + "/" + room.name));
        byte[] guid = new byte[16];
        Array.Copy(identity, guid, guid.Length);
        node.guidAsString = new Guid(guid).ToString();
        node.roomCategory = PrototypeDungeonRoom.RoomCategory.NORMAL;
        return node;
    }

    // The flow builder only builds as many children as maxChildrenToBuild
    // allows, so a room with nine doors has to declare nine children - a leaf
    // must declare none, or the builder keeps trying to attach a room to it.
    private static void DeclareChildren(DungeonFlowNode node, int childCount)
    {
        node.minChildrenToBuild = childCount;
        node.maxChildrenToBuild = childCount;
    }

    private static PrototypeDungeonRoom ResolveNativeRoom(params string[] nameFragments)
    {
        // The native entrance room ships inside the game's own resources; the
        // fixture only reads it.  FindObjectsOfTypeAll covers assets already
        // loaded by the level/dungeon prefab, which is the case here because
        // the flow that references them is loaded too.
        PrototypeDungeonRoom[] loaded = Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>();
        PrototypeDungeonRoom best = null;
        foreach (PrototypeDungeonRoom room in loaded)
        {
            if (room == null || string.IsNullOrEmpty(room.name)) continue;
            string lower = room.name.ToLowerInvariant();
            bool match = true;
            foreach (string fragment in nameFragments)
                if (lower.IndexOf(fragment, StringComparison.Ordinal) < 0) match = false;
            if (!match) continue;
            if (best == null || room.name.Length < best.name.Length) best = room;
        }
        return best;
    }

    // The entrance room is whatever the native generator itself would use: the
    // ENTRANCE-category room referenced by the assigned flow, by any flow of
    // the dungeon pattern, or by the fallback room table.  Only if every one of
    // those is absent does the fixture report an explicit INVALID difference
    // (plan 4.1) instead of inventing a replacement room.
    private static PrototypeDungeonRoom ResolveEntranceRoom(Dungeon dungeon, DungeonFlow baseFlow)
    {
        PrototypeDungeonRoom byName = ResolveNativeRoom("elevator", "entrance");
        if (byName != null) return byName;
        PrototypeDungeonRoom room = FindCategoryRoom(baseFlow, PrototypeDungeonRoom.RoomCategory.ENTRANCE);
        if (room != null) return room;
        try
        {
            if (dungeon != null && dungeon.PatternSettings != null && dungeon.PatternSettings.flows != null)
                foreach (DungeonFlow candidate in dungeon.PatternSettings.flows)
                {
                    room = FindCategoryRoom(candidate, PrototypeDungeonRoom.RoomCategory.ENTRANCE);
                    if (room != null) return room;
                }
        }
        catch (Exception e) { Diag("pattern flow scan failed: " + e.Message); }
        room = FindTableRoom(baseFlow, PrototypeDungeonRoom.RoomCategory.ENTRANCE);
        if (room != null) return room;
        try
        {
            if (dungeon != null && dungeon.PatternSettings != null && dungeon.PatternSettings.flows != null)
                foreach (DungeonFlow candidate in dungeon.PatternSettings.flows)
                {
                    room = FindTableRoom(candidate, PrototypeDungeonRoom.RoomCategory.ENTRANCE);
                    if (room != null) return room;
                }
        }
        catch (Exception e) { Diag("pattern table scan failed: " + e.Message); }
        return null;
    }

    // The exit room is the native room the generator turns into the run
    // elevator (castle ships "exit_room_basic").  Only a genuine EXIT-category
    // native room is accepted; inventing one is an INVALID facility, never a
    // silent substitution.
    private static PrototypeDungeonRoom ResolveExitRoom(Dungeon dungeon, DungeonFlow baseFlow)
    {
        PrototypeDungeonRoom basic = ResolveNativeRoom("exit_room", "basic");
        if (basic != null) return basic;
        PrototypeDungeonRoom room = ResolveNativeRoom("exit_room");
        if (room != null) return room;
        room = FindCategoryRoom(baseFlow, PrototypeDungeonRoom.RoomCategory.EXIT);
        if (room != null) return room;
        try
        {
            if (dungeon != null && dungeon.PatternSettings != null && dungeon.PatternSettings.flows != null)
                foreach (DungeonFlow candidate in dungeon.PatternSettings.flows)
                {
                    room = FindCategoryRoom(candidate, PrototypeDungeonRoom.RoomCategory.EXIT);
                    if (room != null) return room;
                }
        }
        catch (Exception e) { Diag("pattern exit scan failed: " + e.Message); }
        return FindTableRoom(baseFlow, PrototypeDungeonRoom.RoomCategory.EXIT);
    }

    private static PrototypeDungeonRoom FindCategoryRoom(DungeonFlow flow, PrototypeDungeonRoom.RoomCategory category)
    {
        if (flow == null) return null;
        try
        {
            if (flow.AllNodes != null)
                foreach (DungeonFlowNode node in flow.AllNodes)
                {
                    if (node == null || node.overrideExactRoom == null) continue;
                    if (node.overrideExactRoom.category == category) return node.overrideExactRoom;
                }
        }
        catch (Exception e) { Diag("node scan failed: " + e.Message); }
        return null;
    }

    private static PrototypeDungeonRoom FindTableRoom(DungeonFlow flow, PrototypeDungeonRoom.RoomCategory category)
    {
        if (flow == null || flow.fallbackRoomTable == null || flow.fallbackRoomTable.includedRooms == null) return null;
        List<WeightedRoom> elements = flow.fallbackRoomTable.includedRooms.elements;
        if (elements == null) return null;
        try
        {
            foreach (WeightedRoom weighted in elements)
                if (weighted != null && weighted.room != null && weighted.room.category == category) return weighted.room;
        }
        catch (Exception e) { Diag("room table scan failed: " + e.Message); }
        return null;
    }

    public static string DescribeLoadedRooms()
    {
        PrototypeDungeonRoom[] loaded = Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>();
        StringBuilder text = new StringBuilder();
        text.Append("loaded prototype rooms=").Append(loaded.Length);
        int shown = 0;
        foreach (PrototypeDungeonRoom room in loaded)
        {
            if (room == null) continue;
            if (shown++ >= 40) break;
            if (room.category != PrototypeDungeonRoom.RoomCategory.NORMAL)
                text.Append(" | ").Append(room.name).Append('(').Append(room.category).Append(')');
        }
        return text.ToString();
    }

    public static DungeonFlow AssignedFlow(LoopDungeonGenerator generator)
    {
        try
        {
            FieldInfo field = typeof(LoopDungeonGenerator).GetField("m_assignedFlow",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return field != null ? (DungeonFlow)field.GetValue(generator) : null;
        }
        catch { return null; }
    }

    public static string DescribeRoomExits(PrototypeDungeonRoom room)
    {
        if (room == null) return "room=null";
        StringBuilder text = new StringBuilder();
        text.Append(room.name).Append(' ').Append(room.Width).Append('x').Append(room.Height);
        try
        {
            if (room.exitData == null || room.exitData.exits == null) return text.Append(" exits=<none>").ToString();
            text.Append(" exits=").Append(room.exitData.exits.Count);
            foreach (PrototypeRoomExit exit in room.exitData.exits)
            {
                if (exit == null) continue;
                text.Append(" [").Append(exit.exitDirection).Append('/').Append(exit.containedCells.Count)
                    .Append(exit.containsDoor ? "/door" : "/open");
                foreach (Vector2 cell in exit.containedCells) text.Append('@').Append(cell.x).Append(',').Append(cell.y);
                text.Append(']');
            }
            text.Append(" walkable=");
            int walkable = 0;
            PrototypeDungeonRoomCellData[] cells = room.FullCellData;
            if (cells != null)
                foreach (PrototypeDungeonRoomCellData cell in cells)
                    if (cell != null && cell.state == CellType.FLOOR) walkable++;
            text.Append(walkable);
        }
        catch (Exception e) { text.Append(" dump failed: ").Append(e.Message); }
        return text.ToString();
    }

    public static string DescribeFlow(DungeonFlow flow)
    {
        if (flow == null) return "flow=null";
        StringBuilder text = new StringBuilder();
        text.Append("flow=").Append(flow.name);
        try
        {
            text.Append(" nodes=").Append(flow.AllNodes != null ? flow.AllNodes.Count : -1);
            text.Append(" fallback=").Append(flow.fallbackRoomTable != null ? flow.fallbackRoomTable.name : "<none>");
            int shown = 0;
            if (flow.AllNodes != null)
                foreach (DungeonFlowNode node in flow.AllNodes)
                {
                    if (node == null || shown++ >= 12) continue;
                    text.Append(" | n").Append(shown).Append(':').Append(node.nodeType)
                        .Append('/').Append(node.roomCategory).Append('/')
                        .Append(node.overrideExactRoom != null ? node.overrideExactRoom.name : "-")
                        .Append(" children=").Append(node.childNodeGuids != null ? node.childNodeGuids.Count : 0)
                        .Append(" priority=").Append(node.priority);
                }
        }
        catch (Exception e) { text.Append(" dump failed: ").Append(e.Message); }
        return text.ToString();
    }

    // ------------------------------------------------------- hook lifecycle

    public static void Install()
    {
        if (harmony != null) return;
        harmony = new Harmony("com.local.etg.multiplayer.fourtest.testdungeon");
        ConstructorInfo ctor = typeof(LoopDungeonGenerator).GetConstructor(new Type[] { typeof(Dungeon), typeof(int) });
        if (ctor == null)
        {
            Diag("LoopDungeonGenerator(Dungeon,int) constructor not found: test flow stays disabled");
            return;
        }
        harmony.Patch(ctor, null, new HarmonyMethod(typeof(TestDungeonFactory).GetMethod("Postfix")), null);
        harmony.Patch(AccessTools.Method(typeof(LoopFlowBuilder), "DeferredBuild"),
            prefix: new HarmonyMethod(typeof(TestDungeonFactory), "GuardGeneration"));
        harmony.Patch(AccessTools.Method(typeof(LoopBuilderComposite), "Build"),
            postfix: new HarmonyMethod(typeof(TestDungeonFactory), "ObserveComposite"));
        harmony.Patch(AccessTools.Method(typeof(LoopBuilderComposite), "GetExitPairsSimple"),
            postfix: new HarmonyMethod(typeof(TestDungeonFactory), "FilterExitPairs"));
        Installs++;
        Diag("test dungeon hook installed (layout=" + Layout + ")");
    }

    public static void Uninstall()
    {
        if (harmony == null) return;
        harmony.UnpatchSelf();
        harmony = null;
        Enabled = false;
        LoadFailureProbe = false;
        foreach (DungeonFlow flow in ownedFlows) if (flow != null) UnityEngine.Object.Destroy(flow);
        ownedFlows.Clear();
        installedFlow = null;
        topology = null;
        NativeEntranceName = NativeExitName = null;
        flowRoomIds.Clear();
        foreach (PrototypeDungeonRoom room in builtRooms.Values)
            if (room != null) UnityEngine.Object.Destroy(room);
        builtRooms.Clear();
        builtSpecs.Clear();
        foreach (UnityEngine.Object owned in TestDungeonAssets.Owned)
            if (owned != null) UnityEngine.Object.Destroy(owned);
        TestDungeonAssets.Owned.Clear();
        TestDungeonAssets.ResourceBindings.Clear();
        TestDungeonAssets.NativeDungeon = null;
        Diag("test dungeon hook removed");
    }

    public static UnityEngine.Object[] OwnedResourceSnapshot()
    {
        List<UnityEngine.Object> resources = new List<UnityEngine.Object>();
        foreach (DungeonFlow flow in ownedFlows) resources.Add(flow);
        foreach (PrototypeDungeonRoom room in builtRooms.Values) resources.Add(room);
        resources.AddRange(TestDungeonAssets.Owned);
        return resources.ToArray();
    }

    public static void Postfix(LoopDungeonGenerator __instance, Dungeon __0)
    {
        if (!Enabled || __instance == null) return;
        Generations++;
        GameManager gm = GameManager.Instance;
        if (__0 == null || __0.name.IndexOf("foyer", StringComparison.OrdinalIgnoreCase) >= 0
            || (gm != null && GameManager.IsReturningToFoyerWithPlayer))
        {
            LastResult = "skipped-foyer";
            return;
        }
        if (__0.name.IndexOf("base_castle", StringComparison.OrdinalIgnoreCase) < 0
            && __0.name.IndexOf("base_gungeon", StringComparison.OrdinalIgnoreCase) < 0)
        {
            LastResult = "skipped-prefab:" + __0.name;
            return;
        }
        try
        {
            DungeonFlow nativeFlow = AssignedFlow(__instance);
            if (DumpNativeFlow)
            {
                Diag(DescribeFlow(nativeFlow));
                Diag(DescribeLoadedRooms());
            }
            DungeonFlow flow = BuildFlow(__0);
            if (flow == null)
            {
                Diag("test flow build failed: " + LastResult);
                Diag(DescribeFlow(nativeFlow));
                Diag(DescribeLoadedRooms());
                return;
            }
            installedFlow = flow;
            GenerationAttempts = 0;
            exitPairSearches = 0;
            generationClock = System.Diagnostics.Stopwatch.StartNew();
            __instance.AssignFlow(flow);
            Diag("test flow assigned for " + (__0 != null ? __0.name : "<null>") + " layout=" + LastResult);
        }
        catch (Exception e)
        {
            LastResult = "invalid-exception";
            Diag("test flow assignment failed: " + e);
        }
    }

    public static void FilterExitPairs(BuilderFlowNode parentNode, BuilderFlowNode currentNode,
        ref List<Tuple<RuntimeRoomExitData, RuntimeRoomExitData>> __result)
    {
        if (!Enabled || installedFlow == null || topology == null
            || parentNode.assignedPrototypeRoom == null || currentNode.assignedPrototypeRoom == null) return;
        string parent, child;
        if (!flowRoomIds.TryGetValue(parentNode.assignedPrototypeRoom, out parent)
            || !flowRoomIds.TryGetValue(currentNode.assignedPrototypeRoom, out child)) return;
        if (++exitPairSearches > 256 || generationClock.Elapsed.TotalSeconds > 15)
        {
            LastResult = "invalid-layout-search-budget";
            __result.Clear();
            return;
        }
        foreach (TestFlowTopology.Edge edge in topology.edges)
        {
            bool forward = edge.parent == parent && edge.child == child;
            bool reverse = edge.child == parent && edge.parent == child;
            if (!forward && !reverse) continue;
            string first = forward ? edge.parentExit : edge.childExit;
            string second = forward ? edge.childExit : edge.parentExit;
            PrototypeRoomExit firstExit = TestFlowTopology.Exit(parentNode.assignedPrototypeRoom, first,
                forward ? edge.parentExitIndex : edge.childExitIndex);
            PrototypeRoomExit secondExit = TestFlowTopology.Exit(currentNode.assignedPrototypeRoom, second,
                forward ? edge.childExitIndex : edge.parentExitIndex);
            __result.RemoveAll(delegate(Tuple<RuntimeRoomExitData, RuntimeRoomExitData> pair)
            { return pair.First.referencedExit != firstExit || pair.Second.referencedExit != secondExit; });
            return;
        }
        LastResult = "invalid-unplanned-native-edge";
        __result.Clear();
    }

    public static bool GuardGeneration(LoopFlowBuilder __instance, ref IEnumerable __result)
    {
        if (!Enabled || installedFlow == null
            || !object.ReferenceEquals(AccessTools.Field(typeof(LoopFlowBuilder), "m_flow").GetValue(__instance), installedFlow)) return true;
        GenerationAttempts++;
        if (GenerationAttempts <= 4) return true;
        LastResult = "invalid-generation-attempt-limit";
        __result = new object[0];
        return false;
    }

    public static void ObserveComposite(LoopBuilderComposite __instance, ref IEnumerable __result)
    {
        if (Enabled && installedFlow != null) __result = TraceComposite(__instance, __result);
    }

    private static IEnumerable TraceComposite(LoopBuilderComposite composite, IEnumerable original)
    {
        foreach (object step in original) yield return step;
        if (!composite.RequiresRegeneration || GenerationAttempts > 4) yield break;
        StringBuilder detail = new StringBuilder("composite rejected: ");
        foreach (BuilderFlowNode node in composite.Nodes)
            if (node.assignedPrototypeRoom != null)
                detail.Append(node.assignedPrototypeRoom.name).Append("(degree=")
                    .Append(node.Connectivity).Append(") ");
        Diag(detail.ToString());
    }

    // ----------------------------------------------------- runtime discovery

    public static bool DidReplaceFlow()
    {
        return LastResult == "groups" || LastResult == "probe";
    }

    public static Dictionary<string, RoomHandler> MapGeneratedRooms()
    {
        Dictionary<string, RoomHandler> map = new Dictionary<string, RoomHandler>(StringComparer.Ordinal);
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return map;
        foreach (RoomHandler room in gm.Dungeon.data.rooms)
        {
            if (room == null || room.area == null) continue;
            string name = room.area.PrototypeRoomName;
            if (string.IsNullOrEmpty(name) && room.area.prototypeRoom != null) name = room.area.prototypeRoom.name;
            if (string.IsNullOrEmpty(name)) continue;
            if (!map.ContainsKey(name)) map[name] = room;
            if (name == NativeEntranceName) map["ENTRANCE"] = room;
            if (name == NativeExitName) map["EXIT"] = room;
        }
        return map;
    }

    public static void Diag(string message)
    {
        string line = DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + message;
        Diagnostics.Add(line);
        if (Diagnostics.Count > 512) Diagnostics.RemoveAt(0);
        if (TraceSink != null) TraceSink(line);
        Debug.Log("[test-dungeon] " + line);
    }
}
