using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // =====================================================================
        // 用户 2026-09-20「为什么四个冰面不一样」——Gorgun/Meduzi 房地面水层的四端一致性
        // ---------------------------------------------------------------------
        // 现象（用户四窗口截图）：同一场 `MeduziRoom01`、同一 Boss，主机（A）地面是满亮度的
        // 冰裂水纹，B/C/D 三端地面偏暗、纹理几乎看不见。
        //
        // 取证（`build/four-player/20260920-232828-615/*/arena-gorgun-arena-entered.png`，
        // 同一屏幕区域、同一亮度带；分析图与读数在 `build/icefloor-forensics-20260921/`）：
        //   * 地面局部纹理幅度（48x48 窗口，只取均值 22..110 的窗口，取中位数）：
        //       A=8.5  B=4.8  C=4.2  D=4.6 ⇒ **恰好 2 倍**；boss 本体/烛台道具/环境光分位同档
        //       ⇒ 不是"某一端整体更亮/更暗"，也不是缺一层 sprite。
        //   * 2 倍正是原生 `MeduziWaterHelper.ToggleToState` 的两个取值：反射开 ⇒
        //     `_LightCausticColor=(0.5,0.5,0.5)`（decompiled/MeduziWaterHelper.cs:48），
        //     反射关 ⇒ `(1,1,1)`（:54）。Gorgun 房整间地板是水，那层"冰裂"就是该材质的
        //     caustics；同一开关还决定倒影四边形的 shader/层（:46 vs :52）。
        //   * 四端本机选项实测相同（`*/save/SlotA.options` 四份都是 `m_realtimeReflections: true`）
        //     ⇒ 分歧不是"谁关了反射"，而是"某端没把当前选项应用上去"。
        //
        // 根因（原生机制）：这层外观只由**本机** `GameManager.Options.RealtimeReflections` 决定，
        // 而它**只在 `Start()`（以及选项变化时那一次 `Update()`）里被应用一次**
        // （`MeduziWaterHelper.cs:19-33`）。本 mod 从未碰过它 ⇒ 只要某端的 helper 没跑到，
        // 那一端就永久停在 room prefab 的默认值/别的档位，而其它端停在另一档。
        //
        // 第 12 轮实跑（`20260921-010842-859`）给出的**新事实**，本文件据此改成两条发现途经：
        //   * 主机 A 端一行都没打 —— 因为原生 `Start()` 成功时会把 helper **自己挂到
        //     `m_room.hierarchyParent` 下**（`MeduziWaterHelper.cs:18`），于是它不再是"活跃敌人的
        //     子物体"，旧版只扫活跃敌人子物体 ⇒ 找不到 ⇒ 提前 return ⇒ 主机静默（不可判）。
        //     ⇒ 现在同时扫"房间层级下的全部子物体"，并在**任何**房间都落一行状态（不再"某端无行"）。
        //   * B/C/D 各 20 行且三端逐字相同：`cached=0`（原生 Start/Update 都没跑）、
        //     `helper had no room` 且位置兜底给出的房间不是 MeduziRoom01 ⇒ 说明**发现到的是
        //     没跑过 Start 的实例**（mod 侧冻结/复制体那一类）。⇒ 现在补 `m_room` 时按**原生语义**
        //     优先取"该 helper 所属 AIActor 的 ParentRoom"，位置兜底降为最后手段并**在日志里标出**
        //     （`roomFrom=`）。
        //   * `applies` 每行 +4（每个 0.5s tick 都在写）—— 因为 `ToggleToState` **不维护**
        //     `m_cachedReflectionsEnabled`，旧版拿它当幂等判据 ⇒ 永远不满足。⇒ 现在用本端自己的
        //     `appliedRefl` 记忆做幂等（值一致且 quad 在 ⇒ 一个字节都不写）。
        //
        // 修法（零协议、零升版、幂等）：每 0.5s 对本端当前 boss 房里的 `MeduziWaterHelper`
        // **复述一次它自己的决策**（只在"本端记忆与当前选项不一致"或"quad 丢了"时真正调用），
        // 并把状态按有界频率写进日志。语义 = "把本机选项重新落到本端房间的水上"：
        //   * 四端选项相同 ⇒ 四端外观相同；某端真的关了反射 ⇒ 该端展示"反射关"那一套（不越权）。
        //
        // 判据（第 13 轮，四端都必须有行）：`[room-pres]` 里 `caustic=`/`quad=`/`found=` 逐字相同、
        // `fail=0`（比较时归一化 `tag=` 与 `src=`，后者按设计就是 host|client）。
        // 能红：去掉本文件时主机必为 `caustic=1.000,1.000,1.000`（本轮图像实测 A=8.5 vs B/C/D≈4.2~4.8
        // = 同一事实）；若发现途经再退化成"只扫活跃敌人子物体"，主机那一路会变成
        // `helper=0 reason=boss-room-no-helper`（照样有行，仍红）。
        // 另有 `[room-events]` 一房一行（**不依赖 helper**）：房间自己的 `RoomEventDefinition` 表，
        // `BECOME_TERRIFYING_AND_DARK` 若挂在这间房上即在此现形
        // （`decompiled/Dungeonator/RoomHandler.cs:704-765`）。

        private const float RoomPresentationInterval = 0.5f;
        private const float RoomPresentationBossLogInterval = 2f;
        private const float RoomPresentationQuietLogInterval = 10f;
        private const float RoomPresentationRescanInterval = 10f;

        private static readonly Type NativeWaterHelperType = ResolveNativeWaterHelperType();
        private static readonly MethodInfo NativeWaterToggle = ResolveNativeWaterToggle();
        private static readonly FieldInfo NativeWaterCachedField = ResolveNativeWaterField("m_cachedReflectionsEnabled");
        private static readonly FieldInfo NativeWaterQuadField = ResolveNativeWaterField("m_quadInstance");
        private static readonly FieldInfo NativeWaterMaterialField = ResolveNativeWaterField("floorWaterMaterial");
        private static readonly FieldInfo NativeWaterRoomField = ResolveNativeWaterField("m_room");

        // 每间房一条。缓存**同时**记住房对象：`RoomHandler` 是普通 C# 类
        // （`decompiled/Dungeonator/RoomHandler.cs:12` 无基类 ⇒ 没有 Unity 假 null），
        // 所以按"房实例相同"判命中，换层后即使新房恰好有相同 basePosition（key 相同）也不会命中旧条目。
        private sealed class RoomWater
        {
            public RoomHandler room;
            public Component helper;      // MonoBehaviour：销毁后 Unity 的 == 判空会生效
            public AIActor owner;         // helper 所属的 AIActor（活跃敌人途经才有）
            public string found = "none"; // actorChildren | roomHierarchy | none
            public string roomFrom = "none"; // nativeStart | ownerActor | parentActor | position | none
            public bool applied;          // 本端已用"当前选项"复述过
            public bool appliedRefl;
            public bool scanned;          // 这间房已经扫过（找不到 helper 时用于冷却，不每 tick 重扫）
            public float nextScanAt;
        }

        // =====================================================================
        // ETGM-DEBUG-BLACK (用户 2026-10-12 主机进地图全黑) 临时取证
        // ---------------------------------------------------------------------
        // 只在收集 Pixelator 遮挡收敛后的静态证据，不改任何游戏状态。
        // 输出节流：每 2s 一行，直到该行"黑格数+最黑房名"稳定。
        private float occDiagNextAt;
        private string occDiagLast = "";
        private int occDiagStable;
        private static long occDiagSamples;

        // 由 `decompiled/Pixelator.cs` 在写 `cellData.occlusionData.cellOcclusion` 之前调用。
        public static void DebugOcclusionApply(CellData cell, float targetOcclusion)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted) return;
                if (occDiagSamples++ % 64 != 0) return; // 抽样：每帧每 64 个格
                CellOcclusionData o = cell.occlusionData;
                plugin.NoteOcclusion(cell, targetOcclusion, o.cellOcclusion,
                    o.cellVisibleTargetOcclusion, o.cellVisitedTargetOcclusion,
                    o.cellRoomVisiblityCount, o.cellRoomVisitedCount);
            }
            catch (Exception) { }
        }

        public static void DebugOcclusionSample(CellData cell, CellData source, RoomHandler parentRoom, float preset)
        {
        }

        private readonly Dictionary<string, int> occDiagByRoom = new Dictionary<string, int>();
        private readonly Dictionary<string, float> occDiagMinTarget = new Dictionary<string, float>();
        private int occDiagBlackCells;
        private int occDiagTotalCells;

        private void NoteOcclusion(CellData cell, float target, float current, float visible, float visited, int visCount, int visitedCount)
        {
            RoomHandler room = cell != null ? cell.parentRoom : null;
            string name = room != null ? room.GetRoomName() : "(no-room)";
            occDiagTotalCells++;
            if (target <= 0.01f && visible <= 0.01f && visited <= 0.01f)
            {
                occDiagBlackCells++;
                int c;
                if (!occDiagByRoom.TryGetValue(name, out c)) c = 0;
                occDiagByRoom[name] = c + 1;
                float m;
                if (!occDiagMinTarget.TryGetValue(name, out m) || target < m) occDiagMinTarget[name] = target;
            }
        }

        private readonly Dictionary<int, RoomWater> roomWaterHelpers = new Dictionary<int, RoomWater>();
        private readonly HashSet<string> roomEventsLogged = new HashSet<string>();
        private float roomPresentationTimer;
        private float roomPresentationLogAt;
        private long roomPresentationScans;
        private long roomPresentationApplies;
        private long roomPresentationFailures;
        private long roomPresentationSuppressed;
        private bool roomPresentationMissingLogged;

        private static Type ResolveNativeWaterHelperType()
        {
            try
            {
                // 字符串查类型：本 mod 对只做呈现的原生组件一律不硬引用（如
                // `EtgMultiplayerBossDeath.cs` 里的 `GetComponent("MeduziDeathController")`）。
                return typeof(AIActor).Assembly.GetType("MeduziWaterHelper");
            }
            catch (Exception) { return null; }
        }

        private static MethodInfo ResolveNativeWaterToggle()
        {
            if (NativeWaterHelperType == null) return null;
            try
            {
                return NativeWaterHelperType.GetMethod("ToggleToState",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch (Exception) { return null; }
        }

        private static FieldInfo ResolveNativeWaterField(string name)
        {
            if (NativeWaterHelperType == null) return null;
            try
            {
                return NativeWaterHelperType.GetField(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch (Exception) { return null; }
        }

        private void TickRoomPresentation(float dt)
        {
            if (!sessionStarted) return;
            roomPresentationTimer -= dt;
            if (roomPresentationTimer > 0f) return;
            roomPresentationTimer = RoomPresentationInterval;
            GameManager gm = GameManager.Instance;
            // `GameManager.Options` 是**静态**属性，不是实例成员：与
            // `EtgMultiplayerEnemyStatus.cs:604` 一样按类型名读。
            if (gm == null || gm.PrimaryPlayer == null || GameManager.Options == null) return;
            if (gm.IsLoadingLevel || Dungeon.IsGenerating) return;
            RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
            if (room == null || room.area == null) return;
            bool bossRoom = room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
            // 只扫 boss 房（地板水只在那里；普通房间不付扫描代价），但**日志任何房间都有**
            // —— "某端一行都没有"是不可判形态，这一条就是为它加的。
            RoomWater entry = bossRoom ? ResolveRoomWater(room) : null;
            bool reflections = GameManager.Options.RealtimeReflections;
            bool applied = entry != null && entry.helper != null
                ? ReassertRoomWaterPresentation(entry, reflections) : false;
            LogRoomPresentation(room, bossRoom, reflections, entry, applied);
            TickOcclusionDiagnostic(room);
        }

        // ETGM-DEBUG-BLACK：周期性把"哪些房是黑的 + 主机 CurrentRoom 名"落进日志。
        private void TickOcclusionDiagnostic(RoomHandler room)
        {
            try
            {
                float now = Time.unscaledTime;
                if (now < occDiagNextAt) return;
                occDiagNextAt = now + 2f;
                string owner = room != null ? room.GetRoomName() : "-";
                // 找最黑的房
                string worst = "-";
                int worstCount = 0;
                foreach (KeyValuePair<string, int> kv in occDiagByRoom)
                {
                    if (kv.Value > worstCount) { worstCount = kv.Value; worst = kv.Key; }
                }
                string line = "black=" + occDiagBlackCells + "/" + occDiagTotalCells
                    + " rooms=" + occDiagByRoom.Count + " worst=" + worst + "x" + worstCount
                    + " ownRoom=" + owner;
                if (line == occDiagLast) { occDiagStable++; }
                else { occDiagStable = 0; occDiagLast = line; }
                LogBoth("[occ-diag] tag=- src="
                    + (IsClient ? "client" : "host") + " " + line + " stable=" + occDiagStable);
                occDiagBlackCells = 0;
                occDiagTotalCells = 0;
                occDiagByRoom.Clear();
                occDiagMinTarget.Clear();
            }
            catch (Exception) { }
        }

        // 发现 helper：两条途经都走，顺序固定、主机与客户端完全一致、且**不依赖"此刻有活跃敌人"**。
        //   ① roomHierarchy：房间层级下的全部子物体 —— 原生 `Start()` 成功后 helper 会把自己挂到
        //      `m_room.hierarchyParent` 下（`MeduziWaterHelper.cs:18`）；这一路不依赖活跃敌人。
        //   ② actorChildren：活跃敌人（含 mod 复制体）的子物体 —— `Start()` 没跑过的实例只能在这一路
        //      命中（第 12 轮 B/C/D 命中的就是这一路）。
        // 实际用哪一路由 `found=` 字段报告。
        private RoomWater ResolveRoomWater(RoomHandler room)
        {
            if (NativeWaterHelperType == null || NativeWaterToggle == null)
            {
                if (!roomPresentationMissingLogged)
                {
                    roomPresentationMissingLogged = true;
                    LogBoth("[room-pres] this build has no MeduziWaterHelper"
                        + " (type=" + (NativeWaterHelperType == null ? "missing" : "ok")
                        + " toggle=" + (NativeWaterToggle == null ? "missing" : "ok")
                        + "): room water keeps native behaviour.");
                }
                return null;
            }
            int key = NetworkRoomKey(room.area.basePosition);
            RoomWater cached;
            if (roomWaterHelpers.TryGetValue(key, out cached) && cached != null && cached.room == room)
            {
                if (cached.helper != null) return cached;
                // 这间房扫过、当前没有 helper：冷却期内不重扫（晚生成的 Boss 由冷却到期的
                // 那一次重扫补上）。冷却 10s ⇒ 找不到 helper 的 boss 房也只有 0.1 次/秒扫描。
                if (cached.scanned && Time.unscaledTime < cached.nextScanAt) return cached;
            }
            if (roomWaterHelpers.Count > 16) roomWaterHelpers.Clear();
            roomPresentationScans++;
            RoomWater entry = cached != null && cached.room == room ? cached : new RoomWater();
            entry.room = room;
            entry.helper = null;
            entry.owner = null;
            entry.found = "none";
            entry.roomFrom = "none";
            entry.applied = false;
            entry.appliedRefl = false;
            entry.helper = ScanForWaterHelper(room, entry);
            entry.scanned = true;
            entry.nextScanAt = Time.unscaledTime + RoomPresentationRescanInterval;
            roomWaterHelpers[key] = entry;
            return entry;
        }

        private Component ScanForWaterHelper(RoomHandler room, RoomWater entry)
        {
            try
            {
                // 先扫房间层级：原生 `Start()` 成功过的 helper 会把自己挂到
                // `m_room.hierarchyParent` 下（`MeduziWaterHelper.cs:18`），那一只才是真正持有
                // 倒影四边形的那一只，而且这一路**不依赖"此刻房间里有活跃敌人"**。
                Transform root = room.hierarchyParent;
                if (root != null)
                {
                    Component[] helpers = root.GetComponentsInChildren(NativeWaterHelperType, true);
                    if (helpers != null && helpers.Length > 0)
                    {
                        entry.found = "roomHierarchy";
                        return helpers[0];
                    }
                }
                // 再扫活跃敌人的子物体：`Start()` 没跑过的实例（mod 冻结/复制体那一类）还挂在
                // AIActor 下面，只有这一路能发现 —— 第 12 轮 B/C/D 命中的就是这一路。
                List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (actors != null)
                {
                    for (int i = 0; i < actors.Count; i++)
                    {
                        AIActor actor = actors[i];
                        if (actor == null) continue;
                        Component[] helpers = actor.GetComponentsInChildren(NativeWaterHelperType, true);
                        if (helpers == null || helpers.Length == 0) continue;
                        entry.owner = actor;
                        entry.found = "actorChildren";
                        return helpers[0];
                    }
                }
            }
            catch (Exception e)
            {
                entry.found = "error:" + e.GetType().Name;
            }
            return null;
        }

        // 幂等门不信 `m_cachedReflectionsEnabled`：原生 `ToggleToState` 不维护它（只有
        // `Start`/`Update` 维护），第 12 轮实测它恒为 0 ⇒ 旧判据永不满足、每 0.5s 重写一次。
        // 现在用本端自己的 `appliedRefl` 记忆 + quad 存活。
        private bool ReassertRoomWaterPresentation(RoomWater entry, bool reflections)
        {
            Component helper = entry.helper;
            AdoptRoomForHelper(entry);
            if (entry.applied && entry.appliedRefl == reflections && QuadAlive(helper)) return false;
            try
            {
                NativeWaterToggle.Invoke(helper, new object[] { reflections });
                entry.applied = true;
                entry.appliedRefl = reflections;
                roomPresentationApplies++;
                return true;
            }
            catch (Exception e)
            {
                entry.applied = false;
                roomPresentationFailures++;
                LogBoth("[room-pres] re-assert failed: " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        // `Start()` 没跑完（或没跑）时 `m_room` 为空，`ToggleToState` 里的 `m_room.GetCenterCell()`
        // 会抛异常 ⇒ 补回 `Start()` 本该写进去的那一个字段（只在为空时写）。取法按原生语义优先：
        //   ① 该 helper 所属 AIActor 的 ParentRoom（= `MeduziWaterHelper.cs:16-17` 的做法）；
        //   ② helper 的父物体上的 AIActor 的 ParentRoom；
        //   ③ 最后才按位置反查（第 12 轮位置兜底给出过错房间，所以它必须在日志里可见：`roomFrom=`）。
        private void AdoptRoomForHelper(RoomWater entry)
        {
            if (NativeWaterRoomField == null) return;
            RoomHandler current = ReadWaterField(NativeWaterRoomField, entry.helper) as RoomHandler;
            if (current != null)
            {
                entry.roomFrom = "nativeStart";
                return;
            }
            RoomHandler resolved = null;
            string how = "none";
            try
            {
                if (entry.owner != null && entry.owner.ParentRoom != null)
                {
                    resolved = entry.owner.ParentRoom;
                    how = "ownerActor";
                }
                if (resolved == null)
                {
                    Transform parent = entry.helper.transform.parent;
                    AIActor parentActor = parent != null ? parent.GetComponent<AIActor>() : null;
                    if (parentActor != null && parentActor.ParentRoom != null)
                    {
                        resolved = parentActor.ParentRoom;
                        how = "parentActor";
                    }
                }
                if (resolved == null)
                {
                    RoomHandler byPosition = entry.helper.transform.position.GetAbsoluteRoom();
                    if (byPosition != null)
                    {
                        resolved = byPosition;
                        how = "position";
                    }
                }
                if (resolved != null)
                {
                    NativeWaterRoomField.SetValue(entry.helper, resolved);
                    LogBoth("[room-pres] helper had no room (its Start did not run): adopted "
                        + resolved.GetRoomName() + " via " + how);
                }
            }
            catch (Exception) { }
            entry.roomFrom = how;
        }

        private void LogRoomPresentation(RoomHandler room, bool bossRoom, bool reflections,
            RoomWater entry, bool applied)
        {
            string roomName = room.GetRoomName();
            if (roomName == null) roomName = "-";
            if (roomEventsLogged.Add(roomName) && room.area.runtimePrototypeData != null)
            {
                // 一房一行，**不依赖 helper**：房间自己的事件表（`RuntimePrototypeRoomData.roomEvents`）。
                List<RoomEventDefinition> events = room.area.runtimePrototypeData.roomEvents;
                StringBuilder list = new StringBuilder();
                if (events != null)
                {
                    for (int i = 0; i < events.Count; i++)
                    {
                        if (events[i] == null) continue;
                        if (list.Length > 0) list.Append(',');
                        list.Append(events[i].condition).Append('>').Append(events[i].action);
                    }
                }
                LogBoth("[room-events] tag=" + PresentationTag() + " src=" + Side()
                    + " room=" + roomName + " cat=" + room.area.PrototypeRoomCategory
                    + " events=[" + (list.Length > 0 ? list.ToString() : "none") + "]");
            }
            float now = Time.unscaledTime;
            float interval = bossRoom ? RoomPresentationBossLogInterval : RoomPresentationQuietLogInterval;
            if (now - roomPresentationLogAt < interval)
            {
                roomPresentationSuppressed++;
                return;
            }
            roomPresentationLogAt = now;
            Component helper = entry != null ? entry.helper : null;
            GameManager gm = GameManager.Instance;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            Pixelator pixelator = Pixelator.Instance;
            LogBoth("[room-pres] tag=" + PresentationTag() + " src=" + Side() + " room=" + roomName
                + " cat=" + room.area.PrototypeRoomCategory + " boss=" + (bossRoom ? 1 : 0)
                + " helper=" + (helper != null ? 1 : 0)
                + " refl=" + (reflections ? 1 : 0)
                + " caustic=" + (helper != null ? FormatColor(Caustic(helper)) : "none")
                + " quad=" + (helper != null ? QuadLabel(helper) : "-")
                + " fail=" + roomPresentationFailures
                + " | found=" + (entry != null ? entry.found : "no-scan")
                + " reason=" + Reason(bossRoom, entry, helper)
                + " roomFrom=" + (entry != null ? entry.roomFrom : "-")
                + " cached=" + (helper != null ? CachedLabel(helper) : "-")
                + " appliedRefl=" + (entry != null && entry.applied ? (entry.appliedRefl ? "1" : "0") : "-")
                + " appliedNow=" + (applied ? 1 : 0)
                + " applies=" + roomPresentationApplies
                + " scans=" + roomPresentationScans
                + " | dark=" + (room.IsDarkAndTerrifying ? 1 : 0)
                + " ambient=" + RenderSettings.ambientIntensity.ToString("0.00")
                + " playerLight=" + (dungeon != null && dungeon.PlayerIsLight ? 1 : 0)
                + "/" + (dungeon != null ? dungeon.PlayerLightRadius.ToString("0.0") : "-")
                + "/" + (dungeon != null ? dungeon.PlayerLightIntensity.ToString("0.0") : "-")
                + " pointLightMult=" + (pixelator != null ? pixelator.pointLightMultiplier.ToString("0.00") : "-")
                + " vis=" + room.visibility
                + (roomPresentationSuppressed > 0 ? " (+" + roomPresentationSuppressed + " suppressed)" : ""));
            roomPresentationSuppressed = 0;
        }

        private static string Reason(bool bossRoom, RoomWater entry, Component helper)
        {
            if (NativeWaterHelperType == null || NativeWaterToggle == null) return "no-helper-type";
            if (!bossRoom) return "not-boss-room";
            if (entry == null) return "not-scanned";
            if (helper == null) return "boss-room-no-helper";
            return "ok";
        }

        private string Side()
        {
            return IsClient ? "client" : "host";
        }

        private string PresentationTag()
        {
            return tag != null && tag.Length > 0 ? tag : "-";
        }

        private string CachedLabel(Component helper)
        {
            object raw = ReadWaterField(NativeWaterCachedField, helper);
            if (!(raw is bool)) return "?";
            return (bool)raw ? "1" : "0";
        }

        // 四边形既给出"在不在"，也给出它处在哪一档（原生 `:46` vs `:52` 就是靠层名区分的）。
        private bool QuadAlive(Component helper)
        {
            Component quad = ReadWaterField(NativeWaterQuadField, helper) as Component;
            return quad != null && quad.gameObject != null;
        }

        private string QuadLabel(Component helper)
        {
            Component quad = ReadWaterField(NativeWaterQuadField, helper) as Component;
            if (quad == null || quad.gameObject == null) return "none";
            string layer = null;
            try { layer = LayerMask.LayerToName(quad.gameObject.layer); } catch (Exception) { }
            if (string.IsNullOrEmpty(layer)) layer = "layer" + quad.gameObject.layer;
            return layer;
        }

        private Color Caustic(Component helper)
        {
            Material material = ReadWaterField(NativeWaterMaterialField, helper) as Material;
            if (material == null) return Color.black;
            try { return material.GetColor("_LightCausticColor"); }
            catch (Exception) { return Color.black; }
        }

        private static object ReadWaterField(FieldInfo field, Component helper)
        {
            if (field == null || helper == null) return null;
            try { return field.GetValue(helper); }
            catch (Exception) { return null; }
        }

        private static string FormatColor(Color c)
        {
            return c.r.ToString("0.000") + "," + c.g.ToString("0.000") + "," + c.b.ToString("0.000");
        }
    }
}
