// #91 pilot：真实专属 boss 房的「钉房 → 生成审计 → 门口集结 → 产品握手进房」共享 helper（tests-only）。
//
// 只用 vanilla API 与反射（不 using EtgMultiplayer），所以同一份源码可以同时编进
//   * probe 夹具（tests/run_real_play_probe.ps1 的 csc 清单），与
//   * boss 房回卷夹具（tests/run_boss_restore_fixture.ps1 的 $fixtureSources / $compileArgs）。
// 房间生成、boss 投放、boss 门、集合握手与 intro 全由游戏/产品执行；helper 只摆姿势、只读状态。
//
// 边界：不 WarpToPoint 进 boss 房、不直接调 outro/death、不改伤害/碰撞/权限、不写产品配置。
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

// PREREG 7.26（H4 已否证）：夹具的 in-level resolve 必然晚于目标层生成 —— floor 1 的选房发生在
// Dungeon.GenerateDungeonLayoutDeferred 内（LoopFlowBuilder.cs:1035），而我们最早只能在
// native floor 1 ready 之后 resolve（RealPlayBossPresentationFixture.cs:2012-2019），
// 所以「在 Update 里 arm」永远赶不上选房。这里把写入钉在 SelectBossRoom 入口：
// 同一次调用内先写后选 ⇒ 「arm 早于 select」是结构保证，不是时序运气。
public static class BossRoomPinSelectHook
{
    internal static PrototypeDungeonRoom Room;
    // writes = prefix 真写过 pin 的次数；selects = SelectBossRoom 被调用次数（分母）；
    // firstSelectArmed = **第一次** select 时 Room 是否已登记 —— 这才是「arm 早于 select」的事实。
    internal static int Writes;
    internal static int Selects;
    internal static bool FirstSelectArmed;
    internal static int LastSelectFloor = -1;
    internal static float LastArmTime = -1f;
    internal static int TargetFloor = -1;

    private static Harmony harmony;

    // 装钩子并登记被钉原型；从「无」到「有」时清计数，避免同进程多次运行跨 run 累加。
    public static void Arm(PrototypeDungeonRoom room)
    {
        if (Room == null || room == null) Reset();
        Room = room;
        if (harmony != null) return;
        harmony = new Harmony("com.local.etg.boss.pin.select");
        harmony.Patch(AccessTools.Method(typeof(BossManager), "SelectBossRoom"),
            prefix: new HarmonyMethod(typeof(BossRoomPinSelectHook), "Prefix"));
    }

    public static void Disarm()
    {
        Room = null;
    }

    public static void Reset()
    {
        Writes = 0;
        Selects = 0;
        FirstSelectArmed = false;
        LastSelectFloor = -1;
        LastArmTime = -1f;
    }

    private static void Prefix()
    {
        Selects++;
        // 必须在 Room==null 早退之前取：第一次 select 时 Room 是否已登记就是「arm 是否早于 select」。
        if (Selects == 1) FirstSelectArmed = Room != null;
        if (Room == null) return;
        BossManager.PriorFloorSelectedBossRoom = Room;
        Writes++;
        LastArmTime = Time.realtimeSinceStartup;
        // 诚实命名：这是 select 入口那一刻的楼层，不是「目标层」证据（目标层另记 TargetFloor）。
        LastSelectFloor = GameManager.Instance != null ? GameManager.Instance.CurrentFloor : -1;
    }

    // 收据：selects 是分母，writes 是「真写过几次」，firstSelectArmed 才是「arm 是否早于第一次 select」。
    public static string Receipt()
    {
        return "selects=" + Selects.ToString(CultureInfo.InvariantCulture)
            + " writes=" + Writes.ToString(CultureInfo.InvariantCulture)
            + " firstSelectArmed=" + (FirstSelectArmed ? "1" : "0")
            + " selectFloor=" + LastSelectFloor.ToString(CultureInfo.InvariantCulture)
            + " targetFloor=" + TargetFloor.ToString(CultureInfo.InvariantCulture)
            + " t=" + LastArmTime.ToString("F2", CultureInfo.InvariantCulture)
            + " pinned=" + (Room == null ? "-" : Room.name + "/" + Room.GUID);
    }
}

public sealed class BossRoomFingerprint
{
    public string tileset = "-";
    public string guid = "-";
    public string name = "-";
    public int baseX, baseY, width, height;
    public List<string> placed = new List<string>();

    public string Json()
    {
        StringBuilder text = new StringBuilder();
        text.Append("{").Append(Q("tileset")).Append(":").Append(Q(Escape(tileset))).Append(",");
        text.Append(Q("guid")).Append(":").Append(Q(Escape(guid))).Append(",");
        text.Append(Q("name")).Append(":").Append(Q(Escape(name))).Append(",");
        text.Append(Q("baseX")).Append(":").Append(baseX.ToString(CultureInfo.InvariantCulture)).Append(",");
        text.Append(Q("baseY")).Append(":").Append(baseY.ToString(CultureInfo.InvariantCulture)).Append(",");
        text.Append(Q("width")).Append(":").Append(width.ToString(CultureInfo.InvariantCulture)).Append(",");
        text.Append(Q("height")).Append(":").Append(height.ToString(CultureInfo.InvariantCulture)).Append(",");
        text.Append(Q("placed")).Append(":[");
        for (int i = 0; i < placed.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append(Q(Escape(placed[i])));
        }
        text.Append("]}");
        return text.ToString();
    }

    public string Describe()
    {
        return tileset + "/" + name + "/" + guid + " at=" + baseX + "," + baseY + " dim=" + width + "x" + height;
    }

    internal static string Q(string value)
    {
        return (char)34 + value + (char)34;
    }

    private static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "-";
        return value.Replace("\\", "\\\\").Replace("\u0022", "\\\u0022");
    }
}

public sealed class BossRoomGatherResult
{
    public bool gathered;
    public bool meetingSatisfied;
    public bool phase2;
    public bool boarded;
    public bool indirect;
    // present/required 是**进入 gather 时的快照**（PREREG 7.28.1），收窗读数另存 *AtClose。
    public int present = -1, required = -1, token = -1;
    public int gateKey = -1, phaseAtClose = -1, presentAtClose = -1, requiredAtClose = -1, tokenAtClose = -1;
    public float playerX, playerY;
    public float gatherSeconds, phaseSeconds, boardSeconds;
    public string visibility = "-";
    public string failure;
}

public static class RealPlayBossRoomEntry
{
    public const float MeetingRadius = 2.5f;
    public const string WallmongerBossGuid = "f3b04a067a65492f8b279130323b41f0";

    public static bool Resolve(GlobalDungeonData.ValidTilesets tileset, string bossGuid,
        out PrototypeDungeonRoom room, out string how)
    {
        return Resolve(tileset, bossGuid, null, out room, out how);
    }

    // #610 Fuselier：`FusebombRoom01` 由注入条目的 `overrideExactRoom` 直接指定，
    // **不经** `BossManager.SelectBossRoom()`（`decompiled/Dungeonator/LoopFlowBuilder.cs:1033-1039`
    // 先判 `UsesGlobalBossData` 再看 `overrideExactRoom`）。所以 `Resolve` 遍历 `BossFloorData`
    // 永远抓不到它，`BossRoomPinSelectHook` 也不会被调用。这里按房间名直接从已加载资源里取原型——
    // 与 `tests/RealPlayProjectileInstanceArena.cs:1683` 用 `FindObjectsOfTypeAll<PrototypeDungeonRoom>`
    // 取房间是同一手法，不新造资源、不改产品。
    public static bool ResolveByName(string roomName, out PrototypeDungeonRoom room, out string how)
    {
        room = null;
        how = "no room named " + roomName;
        PrototypeDungeonRoom[] loaded = Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>();
        int seen = 0;
        foreach (PrototypeDungeonRoom candidate in loaded)
        {
            if (candidate == null || string.IsNullOrEmpty(candidate.name)) continue;
            seen++;
            if (!string.Equals(candidate.name, roomName, StringComparison.OrdinalIgnoreCase)) continue;
            room = candidate;
            how = "resolveByName=" + candidate.name + "/" + candidate.GUID
                + " category=" + candidate.category + " loaded=" + loaded.Length;
            return true;
        }
        how = "no room named " + roomName + " loaded=" + loaded.Length + " named=" + seen;
        return false;
    }

    // Room-hint fallback (#82: the Beholster room is picked by name when no guid is known yet).
    public static bool Resolve(GlobalDungeonData.ValidTilesets tileset, string bossGuid, string roomHint,
        out PrototypeDungeonRoom room, out string how)
    {        room = null;
        how = "BossManager unavailable";
        BossManager manager = null;
        try
        {
            manager = GameManager.Instance == null ? null : GameManager.Instance.BossManager;
        }
        catch (Exception error)
        {
            how = "BossManager threw " + error.GetType().Name + ": " + error.Message;
            return false;
        }
        if (manager == null || manager.BossFloorData == null)
        {
            how = "BossManager.BossFloorData missing";
            return false;
        }
        BossFloorEntry entry = null;
        for (int i = 0; i < manager.BossFloorData.Count; i++)
        {
            BossFloorEntry candidate = manager.BossFloorData[i];
            if (candidate == null) continue;
            if ((candidate.AssociatedTilesets | tileset) == candidate.AssociatedTilesets) entry = candidate;
        }
        if (entry == null)
        {
            how = "no BossFloorEntry for tileset " + tileset;
            return false;
        }
        StringBuilder scan = new StringBuilder();
        StringBuilder diag = new StringBuilder();
        int rooms = 0;
        int hits = 0;
        PrototypeDungeonRoom byPlaced = null, byName = null;
        if (entry.Bosses != null)
        {
            for (int b = 0; b < entry.Bosses.Count; b++)
            {
                IndividualBossFloorEntry boss = entry.Bosses[b];
                if (boss == null || boss.TargetRoomTable == null) continue;
                List<WeightedRoom> list = boss.TargetRoomTable.GetCompiledList();
                for (int r = 0; r < list.Count; r++)
                {
                    PrototypeDungeonRoom candidate = list[r] == null ? null : list[r].room;
                    if (candidate == null) continue;
                    rooms++;
                    int placedHits = PlacedGuidCount(candidate, bossGuid);
                    bool hintHit = !string.IsNullOrEmpty(roomHint) && candidate.name != null
                        && candidate.name.IndexOf(roomHint, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (placedHits > 0)
                    {
                        if (scan.Length > 0) scan.Append(" | ");
                        scan.Append("room=").Append(candidate.name).Append(" guid=").Append(candidate.GUID)
                            .Append(" placedHits=").Append(placedHits);
                    }
                    if (diag.Length < 700)
                    {
                        if (diag.Length > 0) diag.Append(", ");
                        diag.Append(candidate.name).Append(":hits=").Append(placedHits);
                    }
                    // Tier 1 (strict): a room whose placed list contains the target boss guid.
                    if (placedHits > hits && candidate.category == PrototypeDungeonRoom.RoomCategory.BOSS)
                    {
                        hits = placedHits;
                        byPlaced = candidate;
                    }
                    // Tier 2 (fallback): name hint on a BOSS room. The name alone never proves the pin, so
                    // the receipt records resolveBasis=name+subtype and the conclusion must say so.
                    if (byName == null && hintHit && candidate.category == PrototypeDungeonRoom.RoomCategory.BOSS)
                    {
                        byName = candidate;
                    }
                }
            }
        }
        room = byPlaced != null ? byPlaced : byName;
        string basis = byPlaced != null ? "placed-guid" : (byName != null ? "name+subtype" : "none");
        how = "resolveBasis=" + basis + " tileset=" + tileset + " rooms=" + rooms + " bestPlacedHits=" + hits
            + (room == null ? " match=none" : " match=" + room.name + "/" + room.GUID)
            + " resolve-candidates room=" + (diag.Length == 0 ? "<none>" : diag.ToString())
            + (scan.Length > 0 ? " scan:" + scan : " scan:(no room places the boss guid)");
        return room != null;
    }

    // Opt-in named-fixture entry point. It is deliberately only a thin, auditable wrapper around
    // Resolve: the caller gets the exact prototype and the resolveBasis/how string for the receipt.
    public static bool SelectBossRoom(GlobalDungeonData.ValidTilesets tileset, string bossGuid,
        string roomHint, out PrototypeDungeonRoom room, out string how)
    {
        return Resolve(tileset, bossGuid, roomHint, out room, out how);
    }

    public static bool SelectBossRoom(GlobalDungeonData.ValidTilesets tileset, string bossGuid,
        out PrototypeDungeonRoom room, out string how)
    {
        return Resolve(tileset, bossGuid, out room, out how);
    }

    // 每帧钉住：Dungeonator/Dungeon.cs:499 与 GameManager.ClearPerLevelData() 都会把它清空。
    public static void Arm(PrototypeDungeonRoom room, ref int writes)
    {
        if (room == null) return;
        BossManager.PriorFloorSelectedBossRoom = room;
        writes++;
    }

    public static void Disarm()
    {
        BossManager.PriorFloorSelectedBossRoom = null;
    }

    // Same operation as Disarm; the public name is used by the opt-in fixture flow and receipts.
    public static void Clear()
    {
        Disarm();
    }

    public static BossRoomFingerprint Fingerprint(RoomHandler room)
    {
        BossRoomFingerprint fp = new BossRoomFingerprint();
        if (room == null || room.area == null) return fp;
        PrototypeDungeonRoom proto = room.area.prototypeRoom;
        fp.tileset = room.area.PrototypeRoomCategory.ToString();
        fp.baseX = room.area.basePosition.x;
        fp.baseY = room.area.basePosition.y;
        fp.width = room.area.dimensions.x;
        fp.height = room.area.dimensions.y;
        string guid = proto != null && !string.IsNullOrEmpty(proto.GUID) ? proto.GUID : null;
        if (string.IsNullOrEmpty(guid))
        {
            RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
            if (runtime != null && !string.IsNullOrEmpty(runtime.GUID)) guid = runtime.GUID;
        }
        fp.guid = string.IsNullOrEmpty(guid) ? "-" : guid;
        fp.name = proto != null && !string.IsNullOrEmpty(proto.name) ? proto.name : "-";
        if (proto != null) fp.placed = PlacedGuids(proto);
        return fp;
    }

    // 生成后审计：本层真的生成了 FLOOR_BOSS 房，且它就是钉住的那一间（prototypeRoom 被清后回落 runtimePrototypeData）。
    public static RoomHandler AuditFloor(PrototypeDungeonRoom pinned, out BossRoomFingerprint fp, out string how)
    {
        fp = new BossRoomFingerprint();
        how = "Dungeon.data missing";
        Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
        if (dungeon == null || dungeon.data == null || dungeon.data.rooms == null) return null;
        RoomHandler found = null;
        StringBuilder scan = new StringBuilder();
        int bossRooms = 0;
        for (int i = 0; i < dungeon.data.rooms.Count; i++)
        {
            RoomHandler room = dungeon.data.rooms[i];
            if (room == null || room.area == null) continue;
            if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) continue;
            bossRooms++;
            PrototypeDungeonRoom proto = room.area.prototypeRoom;
            string guid = proto != null && !string.IsNullOrEmpty(proto.GUID) ? proto.GUID : null;
            if (string.IsNullOrEmpty(guid))
            {
                RuntimePrototypeRoomData runtime = room.area.runtimePrototypeData;
                if (runtime != null && !string.IsNullOrEmpty(runtime.GUID)) guid = runtime.GUID;
            }
            string name = proto != null && !string.IsNullOrEmpty(proto.name) ? proto.name : "-";
            bool match = pinned != null && !string.IsNullOrEmpty(guid)
                && string.Equals(guid, pinned.GUID, StringComparison.OrdinalIgnoreCase);
            if (scan.Length > 0) scan.Append(" | ");
            scan.Append("room=").Append(name).Append(" guid=").Append(guid)
                .Append(" sub=").Append(room.area.PrototypeRoomBossSubcategory)
                .Append(" at=").Append(room.area.basePosition).Append(" pinned=").Append(match ? 1 : 0);
            if (room.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) continue;
            if (found == null || match) found = room;
        }
        fp = Fingerprint(found);
        how = "bossRooms=" + bossRooms + " picked=" + (found == null ? "null" : fp.Describe()) + " scan:" + scan;
        return found;
    }

    public static int PlacedGuidCount(PrototypeDungeonRoom room, string bossGuid)
    {
        if (room == null || string.IsNullOrEmpty(bossGuid)) return 0;
        int count = CountInList(room.placedObjects, bossGuid);
        if (room.additionalObjectLayers != null)
        {
            for (int i = 0; i < room.additionalObjectLayers.Count; i++)
            {
                if (room.additionalObjectLayers[i] != null)
                    count += CountInList(room.additionalObjectLayers[i].placedObjects, bossGuid);
            }
        }
        return count;
    }

    private static int CountInList(List<PrototypePlacedObjectData> placed, string bossGuid)
    {
        if (placed == null) return 0;
        int count = 0;
        for (int i = 0; i < placed.Count; i++)
        {
            PrototypePlacedObjectData entry = placed[i];
            if (entry == null || string.IsNullOrEmpty(entry.enemyBehaviourGuid)) continue;
            if (string.Equals(entry.enemyBehaviourGuid, bossGuid, StringComparison.OrdinalIgnoreCase)) count++;
        }
        return count;
    }

    private static List<string> PlacedGuids(PrototypeDungeonRoom room)
    {
        List<string> guids = new List<string>();
        if (room == null) return guids;
        CollectGuids(room.placedObjects, guids);
        if (room.additionalObjectLayers != null)
        {
            for (int i = 0; i < room.additionalObjectLayers.Count; i++)
            {
                if (room.additionalObjectLayers[i] != null) CollectGuids(room.additionalObjectLayers[i].placedObjects, guids);
            }
        }
        return guids;
    }

    private static void CollectGuids(List<PrototypePlacedObjectData> placed, List<string> guids)
    {
        if (placed == null) return;
        for (int i = 0; i < placed.Count; i++)
        {
            PrototypePlacedObjectData entry = placed[i];
            if (entry == null || string.IsNullOrEmpty(entry.enemyBehaviourGuid)) continue;
            if (!guids.Contains(entry.enemyBehaviourGuid)) guids.Add(entry.enemyBehaviourGuid);
        }
    }

    // ------------------------------------------------------------------ 产品集合门（反射；不编译依赖产品程序集）
    private static Type PluginType()
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type type = assemblies[i].GetType("EtgMultiplayer.EtgMultiplayerPlugin", false);
            if (type != null) return type;
        }
        return null;
    }

    private static object PluginInstance()
    {
        Type type = PluginType();
        if (type == null) return null;
        PropertyInfo property = type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null && property.CanRead) return property.GetValue(null, null);
        FieldInfo field = type.GetField("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(null);
    }

    private static object Invoke(object target, string name, object[] arguments)
    {
        if (target == null) return null;
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null) return null;
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException) { return null; }
        catch (Exception) { return null; }
    }

    public static object Gate(RoomHandler room)
    {
        return Invoke(PluginInstance(), "GetBossAssembly", new object[] { room });
    }

    private static object GateMember(object gate, string name)
    {
        if (gate == null) return null;
        Type type = gate.GetType();
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null && property.CanRead) return property.GetValue(gate, null);
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(gate);
    }

    private static int GateInt(object gate, string name)
    {
        object value = GateMember(gate, name);
        return value == null ? -1 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    // 实例与时点透明化（PREREG 7.28.1 修法 2）：一行即可分辨「换实例」与「换时点」。
    private static string GateTrace(object gate, PlayerController player)
    {
        string text = "gateKey=" + GateInt(gate, "key")
            + " token=" + GateInt(gate, "token")
            + " phase=" + GateInt(gate, "phase")
            + " present/required=" + GateInt(gate, "present") + "/" + GateInt(gate, "required");
        if (player != null)
            text += " player=" + player.CenterPosition.x.ToString("0.0", CultureInfo.InvariantCulture)
                + "," + player.CenterPosition.y.ToString("0.0", CultureInfo.InvariantCulture);
        return text;
    }

    private static void SnapshotGate(RoomHandler bossRoom, BossRoomGatherResult result)
    {
        if (result == null) return;
        object gate = Gate(bossRoom);
        result.gateKey = GateInt(gate, "key");
        result.tokenAtClose = GateInt(gate, "token");
        result.phaseAtClose = GateInt(gate, "phase");
        result.presentAtClose = GateInt(gate, "present");
        result.requiredAtClose = GateInt(gate, "required");
        PlayerController player = LocalPlayer();
        if (player != null) { result.playerX = player.CenterPosition.x; result.playerY = player.CenterPosition.y; }
    }

    private static Vector2 GateVector(object gate, string name)
    {
        object value = GateMember(gate, name);
        return value is Vector2 ? (Vector2)value : Vector2.zero;
    }

    public static Vector2 GateLanding(object gate, int slot)
    {
        Vector2[] landings = GateMember(gate, "landing") as Vector2[];
        return landings != null && slot >= 0 && slot < landings.Length ? landings[slot] : Vector2.zero;
    }

    public static string GateSummary(object gate)
    {
        if (gate == null) return "gate=null";
        return "phase=" + GateInt(gate, "phase") + ";present=" + GateInt(gate, "present")
            + ";required=" + GateInt(gate, "required") + ";token=" + GateInt(gate, "token")
            + ";meeting=" + GateVector(gate, "meeting");
    }

    private static PlayerController LocalPlayer()
    {
        return GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
    }

    public static bool PlayerInBossRoom()
    {
        PlayerController player = LocalPlayer();
        if (player == null || player.CurrentRoom == null || player.CurrentRoom.area == null) return false;
        return player.CurrentRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
    }

    public static bool PlayerInRoom(RoomHandler room)
    {
        PlayerController player = LocalPlayer();
        return player != null && room != null && player.CurrentRoom == room;
    }

    private static DungeonDoorController BossDoor()
    {
        DungeonDoorController[] doors = UnityEngine.Object.FindObjectsOfType<DungeonDoorController>();
        for (int i = 0; i < doors.Length; i++)
        {
            DungeonDoorController door = doors[i];
            if (door == null) continue;
            if (door.Mode == DungeonDoorController.DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS
                || door.Mode == DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR) return door;
        }
        return null;
    }

    // 门口集结：两端只传送到 gate.meeting（读不到 gate 时用产品 boss 门位置做间接判据），
    // 随后等产品自己的集合握手：present==required → phase==2 → boarding。全程不传进 boss 房。
    public static IEnumerator Gather(MonoBehaviour host, RoomHandler bossRoom, string role, int slot,
        float timeoutSeconds, Action<string> log, BossRoomGatherResult result)
    {
        PlayerController player = LocalPlayer();
        if (result == null) result = new BossRoomGatherResult();
        if (bossRoom == null || player == null)
        {
            result.failure = "INVALID(boss-assembly:gate-unavailable:role=" + role + ";player-or-room-null)";
            yield break;
        }
        object gate = Gate(bossRoom);
        result.indirect = gate == null;
        log("room-entry gather role=" + role + " " + GateSummary(gate)
            + ";currentRoom=" + (player.CurrentRoom == null ? "null" : player.CurrentRoom.area.basePosition.ToString()));
        Vector2 meeting;
        if (result.indirect)
        {
            DungeonDoorController door = BossDoor();
            if (door == null)
            {
                result.failure = "INVALID(boss-assembly:gate-unavailable:role=" + role + ";gate=null;door=null)";
                yield break;
            }
            meeting = (Vector2)door.transform.position;
        }
        else
        {
            meeting = GateVector(gate, "meeting");
            result.present = GateInt(gate, "present");
            result.required = GateInt(gate, "required");
            result.token = GateInt(gate, "token");
        }
        log("gather-at-close meeting role=" + role + " t=" + Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture)
            + " frame=" + Time.frameCount + " indirect=" + result.indirect + " " + GateTrace(gate, player) + " meeting=" + meeting
            + " landing=" + GateLanding(gate, slot) + " radius=" + MeetingRadius.ToString("0.0", CultureInfo.InvariantCulture));
        player.WarpToPoint(meeting, false, true);
        yield return null;
        float started = Time.realtimeSinceStartup;
        float nextLog = started;
        while (true)
        {
            player = LocalPlayer();
            object liveGate = Gate(bossRoom);
            // PREREG 7.28.1 修法 1：产品权威信号优先。产品 boarding 会把玩家 WarpToPoint 到房内落点，
            // 之后再要求「玩家离 meeting <= 2.5」等于要求玩家撤掉产品刚做的传送 ⇒ 必然假超时。
            bool productGathered = !result.indirect
                && GateInt(liveGate, "phase") >= 1
                && GateInt(liveGate, "present") > 0
                && GateInt(liveGate, "present") == GateInt(liveGate, "required");
            bool inCircle = player != null && Vector2.Distance(player.CenterPosition, meeting) <= MeetingRadius;
            if (productGathered || inCircle)
            {
                result.meetingSatisfied = true;
                log("gather-at-close meeting satisfied role=" + role + " by=" + (productGathered ? "product-gate" : "player-in-circle")
                    + " t=" + Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture)
                    + " frame=" + Time.frameCount + " " + GateTrace(liveGate, player));
                break;
            }
            if (Time.realtimeSinceStartup - started > timeoutSeconds)
            {
                SnapshotGate(bossRoom, result);
                result.failure = "INVALID(boss-assembly:meeting-timeout:role=" + role + ";meeting=" + meeting
                    + ";gate=" + GateInt(liveGate, "key") + ";phase=" + GateInt(liveGate, "phase")
                    + ";present=" + GateInt(liveGate, "present") + "/" + GateInt(liveGate, "required") + ")";
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                log("wait room-entry meeting role=" + role + " "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + GateTrace(liveGate, player) + " " + GateSummary(liveGate));
            }
            yield return null;
        }
        result.gathered = true;
        result.gatherSeconds = Time.realtimeSinceStartup - started;
        log("room-entry meeting satisfied role=" + role + " seconds=" + result.gatherSeconds.ToString("0.0", CultureInfo.InvariantCulture));
        float phaseStarted = Time.realtimeSinceStartup;
        nextLog = phaseStarted;
        while (!result.indirect)
        {
            gate = Gate(bossRoom);
            int phase = GateInt(gate, "phase");
            result.present = GateInt(gate, "present");
            result.required = GateInt(gate, "required");
            if (phase == 2)
            {
                result.phase2 = true;
                SnapshotGate(bossRoom, result);
                break;
            }
            if (Time.realtimeSinceStartup - phaseStarted > timeoutSeconds)
            {
                result.failure = "INVALID(boss-assembly:phase2-timeout:role=" + role + ";" + GateSummary(gate) + ")";
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                log("wait room-entry phase2 role=" + role + " phase=" + phase + " " + GateSummary(gate));
            }
            yield return null;
        }
        if (result.indirect) result.phase2 = true;
        result.phaseSeconds = Time.realtimeSinceStartup - phaseStarted;
        float boardStarted = Time.realtimeSinceStartup;
        nextLog = boardStarted;
        while (true)
        {
            if (PlayerInRoom(bossRoom) && bossRoom.visibility.ToString() != "OBSCURED")
            {
                result.boarded = true;
                break;
            }
            if (Time.realtimeSinceStartup - boardStarted > timeoutSeconds)
            {
                result.failure = "INVALID(boss-assembly:landing-wrong-room:role=" + role
                    + ";visibility=" + bossRoom.visibility.ToString() + ")";
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                log("wait room-entry boarding role=" + role + " visibility=" + bossRoom.visibility.ToString());
            }
            yield return null;
        }
        result.boardSeconds = Time.realtimeSinceStartup - boardStarted;
        result.visibility = bossRoom.visibility.ToString();
        SnapshotGate(bossRoom, result);
        log("room-entry boarded role=" + role + " frame=" + Time.frameCount + " visibility=" + result.visibility);
    }

    // ------------------------------------------------------------------ 房间计划文件：两端必须钉同一间
    public static void Publish(BossRoomFingerprint fp, string directory)
    {
        if (fp == null) return;
        if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "room-plan.json"), fp.Json() + "\n", new UTF8Encoding(false));
    }

    public static bool Adopt(BossRoomFingerprint self, string directory, out string detail)
    {
        detail = "room-plan.json missing";
        string path = Path.Combine(directory, "room-plan.json");
        if (!File.Exists(path) || self == null) return false;
        string text = File.ReadAllText(path);
        string guid = Field(text, "guid");
        string name = Field(text, "name");
        detail = "plan=" + name + "/" + guid + " self=" + self.name + "/" + self.guid;
        return string.Equals(self.guid, guid, StringComparison.OrdinalIgnoreCase)
            && string.Equals(self.name, name, StringComparison.Ordinal);
    }

    private static string Field(string text, string key)
    {
        string token = BossRoomFingerprint.Q(key) + ":";
        int index = text.IndexOf(token, StringComparison.Ordinal);
        if (index < 0) return "-";
        int start = index + token.Length;
        if (start < text.Length && text[start] == (char)34)
        {
            int end = text.IndexOf((char)34, start + 1);
            return end < 0 ? "-" : text.Substring(start + 1, end - start - 1);
        }
        int stop = start;
        while (stop < text.Length && (char.IsDigit(text[stop]) || text[stop] == '-')) stop++;
        return stop == start ? "-" : text.Substring(start, stop - start);
    }
}
