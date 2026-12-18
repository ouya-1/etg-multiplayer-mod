using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    /// <summary>
    /// Issue #21 取证的只读有界诊断。四个轴：房间处理 gate / 角色脚点 / visibility / 遮挡。
    ///
    /// 语义边界（推导与历史见 docs/current/issue21-dsh-visibility-review-20261012.md）：
    ///  - Harmony prefix 只表示"这个观察点被执行了"，不表示原生方法体一定会跑；
    ///    原生体是否被跳过要看 __runOriginal。
    ///  - scope 深度只表示"当前栈上有一层 HandleRoomProcessing 开着"，是上下文，
    ///    不构成"直接调用者是谁"的证明。
    ///  - 诊断自身的任何失败都必须止步于诊断边界，不得改变游戏原返回值或异常语义。
    /// </summary>
    public partial class EtgMultiplayerPlugin : IEtgDiagnosticsSink
    {
        // Bind the existing per-instance logger without allocating a proxy or a delegate.
        void IEtgDiagnosticsSink.LogBoth(string message) { LogBoth(message); }

        // 惰性解析：静态字段初始化器会在任何静态成员被触碰时运行，而 Harmony handler
        // 全是静态方法——写在那里等于让关闭态也背上一次 Unity 元数据访问。
        private static FieldInfo nativeCurrentlyVisible;

        private static FieldInfo NativeCurrentlyVisible
        {
            get
            {
                if (nativeCurrentlyVisible == null)
                {
                    nativeCurrentlyVisible = AccessTools.Field(typeof(RoomHandler), "m_currentlyVisible");
                }
                return nativeCurrentlyVisible;
            }
        }

        // 供 Harmony prefix 使用的静态只读镜像：避免每帧取 Instance 和装箱。
        private static volatile bool RoomVisibilityDiagEnabledStatic;

        // --- 诊断开关：默认关。关闭时整条诊断路径只做一次布尔判断后返回。 ---
        private bool RoomVisibilityDiagnosticsEnabled;

        private const int RoomVisDiagRingLimit = 32;

        private sealed class RoomVisibilityDiagnosticsTailState
        {
            internal readonly List<string> roomVisDiagRing = new List<string>();
            internal float roomVisDiagNextAt;
            internal long roomVisDiagDropped;
            internal long roomVisProcessingEntries;
            internal long roomVisProcessingExits;
            internal long roomVisTransitionsInScope;
            internal long roomVisTransitionsOutOfScope;
        }
        private readonly RoomVisibilityDiagnosticsTailState roomVisTail = new RoomVisibilityDiagnosticsTailState();

        // 计数器字段名即语义：只留真实接线的，没接线的一律不声明，
        // 免得 0 被当成"观测到 0 次"。
        private readonly EtgMultiplayerRoomVisibilityCountersCore roomVisCounters = new EtgMultiplayerRoomVisibilityCountersCore();

        // 作用域令牌：一次 HandleRoomProcessing 调用 = 一个令牌实例。
        // 深度增减由令牌上的原子计数驱动，postfix / finalizer 必须是
        // 同一个令牌才允许 Close，因此"外层还开着、来源却被判成 external"
        // 这类配对错位在结构上不可能发生（__state 由 Harmony 逐调用传递）。
        internal sealed class RoomProcessingScope
        {
            private int closed;
            public int Depth;
            public RoomProcessingScope() { Depth = Interlocked.Increment(ref scopeDepth); }
            public bool Close()
            {
                if (Interlocked.Exchange(ref closed, 1) != 0) return false;
                Interlocked.Decrement(ref scopeDepth);
                return true;
            }
        }

        private static int scopeDepth;
        private static int scopeDepthMax;

        private static void TrackScopeDepth(int depth)
        {
            int seen = scopeDepthMax;
            while (depth > seen)
            {
                int prior = Interlocked.CompareExchange(ref scopeDepthMax, depth, seen);
                if (prior == seen) return;
                seen = prior;
            }
        }

        private void InitRoomVisibilityDiagnostics()
        {
            try
            {
                RoomVisibilityDiagnosticsEnabled =
                    Config != null && Config.Bind("Debug", "RoomVisibilityDiagnostics", false,
                        "Issue #21 取证：记录房间处理 gate/脚点/visibility/遮挡四个轴（默认关，只读不改状态）。").Value;
            }
            catch (Exception) { RoomVisibilityDiagnosticsEnabled = false; }
            RoomVisibilityDiagEnabledStatic = RoomVisibilityDiagnosticsEnabled;
        }

        // 仅供离线夹具注入"记录失败"（默认 null，产品运行时恒为 null）。
        // 用途：证明记录路径抛异常时不会传播进原生 prefix / postfix，
        // 原返回值与原异常语义不变。
        internal static Action RoomVisibilityRecordFault;

        /// <summary>
        /// 诊断发射的唯一出口。任何异常必须在此止步：调用方（含原生
        /// prefix / postfix）的返回值与异常语义不得因诊断失败而改变。
        /// </summary>
        internal static void TryRecordRoomVisibility(EtgMultiplayerPlugin plugin, string axis, string detail)
        {
            try { if (plugin != null) plugin.RecordRoomVisibility(axis, detail); }
            catch (Exception) { }
        }

        private void RecordRoomVisibility(string axis, string detail)
        {
            if (!RoomVisibilityDiagnosticsEnabled) return;
            // 环形缓冲的 RemoveAt/Add 会分配、会抛（容量、OOM 等）。这条路径
            // 直接从原生 prefix 里调用，所以异常必须就地吞掉。
            try
            {
                Action fault = RoomVisibilityRecordFault;
                if (fault != null) fault();
                if (roomVisTail.roomVisDiagRing.Count >= RoomVisDiagRingLimit)
                {
                    roomVisTail.roomVisDiagRing.RemoveAt(0);
                    roomVisTail.roomVisDiagDropped++;
                }
                roomVisTail.roomVisDiagRing.Add(axis + " " + detail);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// prefix 侧：产出本次调用的作用域令牌，并把它作为 __state 交给
        /// postfix / finalizer。任何异常都在本方法内部吞掉并回传 null，
        /// 保证诊断自身的失败不会波及原生调用。
        /// </summary>
        internal static RoomProcessingScope NoteRoomProcessingEnter(string loadingLevel, string gameLoading,
            PlayerController instance)
        {
            RoomProcessingScope scope = null;
            try
            {
                scope = new RoomProcessingScope();
                TrackScopeDepth(scope.Depth);
                if (!RoomVisibilityDiagEnabledStatic) return scope;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null) return scope;
                plugin.roomVisTail.roomVisProcessingEntries++;
                // 无状态字段：只记录本次调用的真实观测量。
                plugin.RecordRoomVisibility("gate",
                    "phase=HandleRoomProcessing.enter"
                    + " braveIsLoadingLevel=" + loadingLevel
                    + " gmIsLoadingLevel=" + gameLoading
                    + " depth=" + scope.Depth
                    + " roomAtEntry=" + SafeRoomName(instance == null ? null : instance.CurrentRoom));
            }
            catch (Exception) { }
            return scope;
        }

        /// <summary>
        /// postfix 侧：只有拿到自己那个令牌才关闭。Harmony 成功路径同样会执行
        /// postfix，因此这里的关闭是正常路径，不是异常补偿。
        /// </summary>
        internal static void NoteRoomProcessingExit(RoomProcessingScope __state, PlayerController instance,
            bool runOriginal)
        {
            bool closed = false;
            try { closed = __state != null && __state.Close(); }
            catch (Exception) { }
            if (!closed || !RoomVisibilityDiagEnabledStatic) return;
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null) return;
                plugin.roomVisTail.roomVisProcessingExits++;
                plugin.RecordRoomVisibility("gate",
                    "phase=HandleRoomProcessing.exit"
                    + " runOriginal=" + runOriginal
                    + " depth=" + scopeDepth
                    + " roomAtExit=" + SafeRoomName(instance == null ? null : instance.CurrentRoom));
            }
            catch (Exception) { }
        }

        /// <summary>
        /// finalizer 侧：Harmony 在成功路径也会调用 finalizer，所以它必须依赖
        /// 幂等的 Close（同一令牌只能关一次），不能假设"跑到这里就是异常"。
        /// 本方法不改动、不吞掉 __exception，原异常语义保持不变。
        /// </summary>
        internal static void RoomProcessingFinalizer(RoomProcessingScope __state)
        {
            try { if (__state != null) __state.Close(); }
            catch (Exception) { }
        }

        /// <summary>
        /// PlayerEnter / PlayerExit 的观察点。scope 深度只表示"当前栈上有一层
        /// HandleRoomProcessing 打开着"，是上下文，**不是直接调用者的证明**；
        /// runOriginal 才说明原生方法体是否会被跳过。两者都不做栈回溯。
        /// </summary>
        internal static void NoteRoomTransition(string kind, RoomHandler room, bool runOriginal)
        {
            if (!RoomVisibilityDiagEnabledStatic) return;
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null) return;
                bool inScope = scopeDepth > 0;
                if (inScope) plugin.roomVisTail.roomVisTransitionsInScope++;
                else plugin.roomVisTail.roomVisTransitionsOutOfScope++;
                plugin.RecordRoomVisibility("gate",
                    "phase=" + kind
                    + " runOriginal=" + runOriginal
                    + " scopeContext=" + (inScope ? "inside-handle-room-processing" : "outside")
                    + " depth=" + scopeDepth
                    + " room=" + SafeRoomName(room));
            }
            catch (Exception) { }
        }

        // --- Harmony 入口。全部只观察，不返回 bool，因此不改变原生方法的
        // 执行与否、返回值或异常传播。默认关闭时只做一次静态布尔判断。 ---

        // Cecil 复核的真实 IL 前门（Assembly-CSharp.dll，PlayerController.HandleRoomProcessing）：
        //   0000 call  BraveUtility.get_isLoadingLevel
        //   0005 brtrue 0019            -> 命中则 ret（加载中，直接返回，不切房）
        //   000A call  GameManager.get_Instance
        //   000F callvirt GameManager.get_IsLoadingLevel
        //   0014 brfalse 001A           -> 不加载时才继续走房间切换
        // 注意：这两个才是真实的加载 gate。此前记录的
        // "gm.CurrentLevelOverrideState != None" 既不在这两个分支里，也不是它们的等价物，
        // 属于脑补，已删除。
        // 返回合同：prefix 只能是 void 或 bool，令牌必须走 out __state。
        // 返回值形态经 Framework 4 宿主实测会被 Harmony 直接拒绝安装
        // （HarmonyException: IL Compile Error），不是"装了拿不到"，而是非法。
        internal static void RoomProcessingEnterPrefix(PlayerController __instance,
            out RoomProcessingScope __state)
        {
            if (!RoomVisibilityDiagEnabledStatic) { __state = null; return; }
            // 这两个 gate 是只读观测：读失败必须报 unknown，不能让 false 冒充
            // 「确实没在加载」——原生分支会因此被误读。
            string loadingLevel;
            try { loadingLevel = BraveUtility.isLoadingLevel.ToString(); }
            catch (Exception e) { loadingLevel = "unknown(" + e.GetType().Name + ")"; }
            string gameLoading;
            try
            {
                GameManager gm = GameManager.Instance;
                gameLoading = gm == null ? "unknown(null-gm)" : gm.IsLoadingLevel.ToString();
            }
            catch (Exception e) { gameLoading = "unknown(" + e.GetType().Name + ")"; }
            __state = NoteRoomProcessingEnter(loadingLevel, gameLoading, __instance);
        }

        internal static void RoomProcessingExitPostfix(RoomProcessingScope __state, PlayerController __instance,
            bool __runOriginal)
        {
            NoteRoomProcessingExit(__state, __instance, __runOriginal);
        }

        internal static void PlayerEnterTransitionPrefix(RoomHandler __instance, bool __runOriginal)
        {
            NoteRoomTransition("PlayerEnter", __instance, __runOriginal);
        }

        internal static void PlayerExitTransitionPrefix(RoomHandler __instance, bool __runOriginal)
        {
            NoteRoomTransition("PlayerExit", __instance, __runOriginal);
        }

        /// <summary>
        /// 脚点轴。四个角各自记录原始字段，并如实标注这是首次准入（previous=null），
        /// 与"原生候选房 / 历史占用"不是同一语义。
        /// </summary>
        private string DescribeLocalFootprint()
        {
            GameManager gm = GameManager.Instance;
            PlayerController local = gm == null ? null : gm.PrimaryPlayer;
            if (local == null) return "nopc";
            RoomFootprint footprint = SampleRoomFootprint(local);
            RoomHandler resolved = ResolveFootprintRoom(footprint, null);
            RoomHandler current = local.CurrentRoom;
            return "foot=" + (footprint.Present
                    ? footprint.MinX + "," + footprint.MinY + "-" + footprint.MaxX + "," + footprint.MaxY
                    : "absent")
                + " footRoom(firstAdmission)=" + SafeRoomName(resolved)
                + " curRoom=" + SafeRoomName(current)
                + " living=" + IsLivingLocalRoomOccupant(local)
                + " footMatchesCur=" + (resolved != null && resolved == current)
                + " " + DescribeFootprintCorners(footprint);
        }

        private string DescribeFootprintCorners(RoomFootprint footprint)
        {
            GameManager gm = GameManager.Instance;
            if (!footprint.Present || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
                return "corners=na";
            DungeonData data = gm.Dungeon.data;
            string ll = DescribeCorner(data, "ll", footprint.MinX, footprint.MinY);
            string lr = DescribeCorner(data, "lr", footprint.MaxX, footprint.MinY);
            string ul = DescribeCorner(data, "ul", footprint.MinX, footprint.MaxY);
            string ur = DescribeCorner(data, "ur", footprint.MaxX, footprint.MaxY);
            return "corners[" + ll + " " + lr + " " + ul + " " + ur + "]";
        }

        private string DescribeCorner(DungeonData data, string tag, int x, int y)
        {
            CellData cell = FootprintCell(data, x, y);
            if (cell == null) return tag + "=null";
            return tag + "{room=" + SafeRoomName(cell.parentRoom)
                + " exit=" + cell.isExitCell
                + " door=" + cell.isDoorFrameCell
                + " internal=" + cell.isRoomInternal
                + " conn=" + SafeRoomName(cell.connectedRoom1) + "/" + SafeRoomName(cell.connectedRoom2)
                + "}";
        }

        private string DescribeVisibility(RoomHandler room)
        {
            if (room == null) return "vis=na";
            // m_currentlyVisible 是私有字段，反射失败 / 字段类型变化时必须报 unknown，
            // 不能塌缩成 false —— false 与「读不到」在取证上是两种结论。
            string currentlyVisible;
            if (NativeCurrentlyVisible == null)
            {
                currentlyVisible = "unknown(no-field)";
            }
            else
            {
                try
                {
                    object raw = NativeCurrentlyVisible.GetValue(room);
                    currentlyVisible = raw is bool ? ((bool)raw).ToString() : "unknown(not-bool)";
                }
                catch (Exception e)
                {
                    currentlyVisible = "unknown(" + e.GetType().Name + ")";
                }
            }
            string isVisible;
            try { isVisible = room.IsVisible.ToString(); }
            catch (Exception e) { isVisible = "unknown(" + e.GetType().Name + ")"; }
            return "vis=" + room.visibility + " m_currentlyVisible=" + currentlyVisible + " IsVisible=" + isVisible;
        }

        /// <summary>
        /// 遮挡轴：真实读数，不是预测。分两栏，绝不混用：
        ///   raw[...]      = CellOcclusionData 的实测字段原值（结构体快照，只读）。
        ///   derived[...]  = 按 Pixelator 决策链算出的期望 target，只是推导，不是事实。
        ///
        /// 严禁用 cellOcclusionDirty==false 判定「已收敛」：该标志至少有四种互不可区分的成因
        /// （Pixelator.cs:805 浮点严格相等命中；CellOcclusionData 构造初值 false 且 cellOcclusion=1f；
        /// Pixelator.cs:813-816 override 硬写 0 后的状态残留；Dungeon.cs:2066 chunk 复制新建格从未参与迭代）。
        /// 因此本诊断只报 raw 差值 occl-vs-derived，不下 converged/unconverged 判词。
        /// </summary>
        private string DescribeOcclusionMeasured(PlayerController local)
        {
            GameManager gm = GameManager.Instance;
            if (local == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
                return "occ=unknown(no-dungeon)";
            RoomFootprint footprint = SampleRoomFootprint(local);
            if (!footprint.Present) return "occ=unknown(no-footprint)";
            DungeonData data = gm.Dungeon.data;
            CellData a = FootprintCell(data, footprint.MinX, footprint.MinY);
            CellData b = FootprintCell(data, footprint.MaxX, footprint.MinY);
            CellData c = FootprintCell(data, footprint.MinX, footprint.MaxY);
            CellData d = FootprintCell(data, footprint.MaxX, footprint.MaxY);

            int cells = 0, cornersResolved = 0, dirty = 0, overrides = 0, unmapped = 0, delayed = 0, shared = 0;
            int minInterval = int.MaxValue, maxInterval = int.MinValue;
            float minOcclusion = float.MaxValue, maxOcclusion = float.MinValue;
            float minTarget = float.MaxValue, maxTarget = float.MinValue;
            float maxDelta = 0f;
            // 去重：四角常常落在同一格。
            CellData[] corners = new CellData[] { a, b, c, d };
            for (int i = 0; i < corners.Length; i++)
            {
                CellData cell = corners[i];
                if (cell == null) continue;
                cornersResolved++;
                bool duplicate = false;
                for (int j = 0; j < i; j++)
                {
                    if (ReferenceEquals(corners[j], cell)) { duplicate = true; break; }
                }
                if (duplicate) continue;
                cells++;
                CellOcclusionData occ = cell.occlusionData;
                // derived：与原生 Pixelator.cs:775-799 同构的最简分支。
                // 刻意不覆盖 overrideOcclusion 的 0f，也刻意不并入 raw 计数，
                // 见本方法头部注释「raw 与 derived 分离」。
                float target = cell.parentRoom != null && cell.parentRoom.visibility != RoomHandler.VisibilityStatus.CURRENT
                    ? occ.cellVisitedTargetOcclusion
                    : occ.cellVisibleTargetOcclusion;
                if (occ.overrideOcclusion) overrides++;
                if (occ.cellOcclusionDirty) dirty++;
                if (occ.remainingDelay > 0f) delayed++;
                if (occ.sharedRoomAndExitCell) shared++;
                if (cell.parentRoom == null) unmapped++;
                if (occ.cellRoomVisiblityCount < minInterval) minInterval = occ.cellRoomVisiblityCount;
                if (occ.cellRoomVisiblityCount > maxInterval) maxInterval = occ.cellRoomVisiblityCount;
                if (occ.cellOcclusion < minOcclusion) minOcclusion = occ.cellOcclusion;
                if (occ.cellOcclusion > maxOcclusion) maxOcclusion = occ.cellOcclusion;
                if (target < minTarget) minTarget = target;
                if (target > maxTarget) maxTarget = target;
                float delta = occ.cellOcclusion - target;
                if (delta < 0f) delta = -delta;
                if (delta > maxDelta) maxDelta = delta;
            }
            if (cells == 0) return "occ=unknown(no-cells)";

            return "occ{"
                + " raw[cells=" + cells
                + " occl=" + F(minOcclusion) + ".." + F(maxOcclusion)
                + " dirty=" + dirty
                + " override=" + overrides
                + " delay=" + delayed
                + " shared=" + shared
                + " visCount=" + (minInterval == int.MaxValue ? "?" : minInterval + ".." + maxInterval)
                + " unmapped=" + unmapped + "]"
                + " derived[corners=" + cornersResolved + "/4"
                + " target=" + F(minTarget) + ".." + F(maxTarget)
                + " maxDelta=" + F(maxDelta) + "]"
                + "}";
        }

        private static string F(float v)
        {
            return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void TickRoomVisibilityDiagnostic()
        {
            if (!RoomVisibilityDiagnosticsEnabled) return;
            try
            {
                float now = Time.unscaledTime;
                if (now < roomVisTail.roomVisDiagNextAt) return;
                roomVisTail.roomVisDiagNextAt = now + 2f;

                GameManager gm = GameManager.Instance;
                PlayerController local = gm == null ? null : gm.PrimaryPlayer;
                RoomHandler own = local == null ? null : local.CurrentRoom;

                string ring = RoomVisibilityDiagnosticReport.FormatRing(roomVisTail.roomVisDiagRing);
                RoomVisibilityDiagnosticReport.Write(this, "[room-vis-diag] role=" + (IsClient ? "client" : "host")
                    + " session=" + sessionStarted
                    + " hosting=" + hosting
                    + " " + DescribeLocalFootprint()
                    + " " + DescribeVisibility(own)
                    + " " + DescribeOcclusionMeasured(local)
                    + " suppressed[PlayerExit=" + roomVisCounters.SuppressedOnPlayerExit
                    + " OnBecameInvisible=" + roomVisCounters.SuppressedOnInvisible
                    + " unknownTarget=" + roomVisCounters.SuppressedUnknownTarget + "]"
                    + " occupancyForced=" + roomVisCounters.OccupancyForced
                    + " processing=" + roomVisTail.roomVisProcessingEntries + "/" + roomVisTail.roomVisProcessingExits
                    + " transitions[inScope=" + roomVisTail.roomVisTransitionsInScope
                    + " outOfScope=" + roomVisTail.roomVisTransitionsOutOfScope + "]"
                    + " ring=" + roomVisTail.roomVisDiagRing.Count
                    + " dropped=" + roomVisTail.roomVisDiagDropped, ring);

                roomVisTail.roomVisDiagRing.Clear();
                roomVisTail.roomVisDiagDropped = 0;
                roomVisCounters.ResetWindow();
                roomVisTail.roomVisProcessingEntries = 0;
                roomVisTail.roomVisProcessingExits = 0;
                roomVisTail.roomVisTransitionsInScope = 0;
                roomVisTail.roomVisTransitionsOutOfScope = 0;
            }
            catch (Exception) { }
        }

        private static string SafeRoomName(RoomHandler room)
        {
            if (room == null) return "-";
            try { return room.GetRoomName(); }
            catch (Exception) { return "(err)"; }
        }
    }

    internal static class RoomVisibilityDiagnosticReport
    {
        internal static string FormatRing(List<string> entries)
        {
            if (entries.Count == 0) return "-";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(entries[i]);
            }
            return sb.ToString();
        }

        internal static void Write(IEtgDiagnosticsSink sink, string window, string ring)
        {
            sink.LogBoth(window + " last=[" + ring + "]");
        }
    }
}
