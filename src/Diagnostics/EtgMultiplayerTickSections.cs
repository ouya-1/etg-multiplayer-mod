using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // 逐 tick 耗时归因：把 `session` / `tail` 两个**聚合相位**拆成逐调用明细。
    //
    // 背景（已实测，不重测）：客机在 boss 战期间每帧有固定 CPU 开销，主机没有 ——
    //   session（客机 p50 13.1ms / 主机 0.2ms）、tail（客机 7.7ms / 主机 0.1ms），
    //   合计约 21ms/帧，而目标是 33ms/帧。`PROFILE   phases:` 只给出这两个聚合值，
    //   回答不了"21ms 里是谁花的"，也看不出"客机在做实活、主机直接早退"。
    //
    // 本文件把两个聚合区间内部的**每一个 tick 调用**各记一个 slot，命名
    // `sess:<TickX>` / `tail:<TickX>`，按**同一个 10s 窗口**（`ProfileFrame` 的窗口节拍）
    // 输出 n / p50 / p95 / max / avg / share，主机与客机各自打自己的一份
    // （`role=host|client`），可直接逐行 diff 对比。
    //
    // 纯观测：不改 tick 顺序、不改节流、不改提前返回、不改协议。既有埋点保持原样 ——
    // `ProfileMark("session")` / `ProfileMark("tail")` 的**聚合值不变**，
    // `PROFILE` / `STALL-OURS`（任务书里写作 FRAME-SPIKE）/ `BURST-PLUGIN` 的字段含义不变；
    // 本文件只**增加**一条 `TICKS` 输出（每窗口 1 行汇总 + 每个 slot 1 行明细）。
    //
    // 埋点自身开销（硬约束，逐条）：
    //   * 读时钟：每个 slot 两次 `profileClock.ElapsedTicks`，读法与既有 `ProfileMark` 相同
    //     （Stopwatch.GetTimestamp -> QueryPerformanceCounter，Windows 上约 20–50ns/次）。
    //     区间内共 36 个 slot ⇒ 每帧约 72 次读 ≈ 1.4–3.6µs/帧，约等于 33ms 帧预算的 0.01%。
    //   * 记录：只写预分配数组，**零分配**；ETGM_TICK_ALLOC=1 另读净used与探针耗时、
    //     不构造字符串、不进字典；字符串只在每 10s 出窗口时构造。
    //   * 结构体总量：44 slot × 96 桶及逐槽计数器，7个pre槽与1个nested槽不参与36槽时间份额，
    //     构造期一次性分配，之后只读写。
    //   * `profileEnabled == false` 时 `TickSectionBegin` 连时钟都不读（一次 bool 判断后返回
    //     0），`TickSectionEnd` 首行即返回 —— 与既有 `ProfileMark` 的关闭语义一致。
    //   * 输出成本：每窗口最多 `SlotCount + 1` = 37 行；累计**明细行**硬上限
    //     `DetailLineBudget`（400 行可容纳 10 个窗口），之后自动降级为每窗口 1 行汇总，
    //     因此日志增长有界（每 10s 至多 37 行、长跑至多 1 行）。
    public partial class EtgMultiplayerPlugin : FloorTransitionTrace.IOutput
    {
        // ---- slot 定义 -------------------------------------------------------
        // slot id 的**数值顺序就是 Update 里的调用顺序**，也是输出顺序：两条链上
        // 每个 tick 都占一行（即使 n=0 也打），这样主机与客机的日志可以逐行对齐 diff。
        // 区间口径与 `EtgMultiplayerMod.cs` 的 `ProfileMark` 边界严格一致：
        //   session = `ProfileMark("net")` 之后到 `ProfileMark("session")` 之前的全部 tick；
        //   tail    = `ProfileMark("world")` 之后到 `ProfileMark("tail")` 之前的全部 tick。
        // `tests/test_tick_sections.ps1` 会校验"区间内每个 tick 都被埋点、顺序与名字一致"。
        private const int TickSlotNativeSessionExit = 0;
        private const int TickSlotNativeSessionExitTeardown = 1;
        private const int TickSlotPeerMaintenance = 2;
        private const int TickSlotRecoveryBarrier = 3;
        private const int TickSlotParticipantHello = 4;
        private const int TickSlotClientRecovery = 5;
        private const int TickSlotHostCheckpoints = 6;
        private const int TickSlotNetworkEmulation = 7;
        private const int TickSlotSend = 8;
        private const int TickSlotSession = 9;
        private const int TickSlotSteamBridge = 10;
        private const int TickSlotGroundLootSweep = 11;
        private const int TickSlotFoyerLobby = 12;
        private const int TickSlotFoyerGate = 13;
        private const int TickSlotPlayerName = 14;
        private const int TickSlotPauseMenuLabel = 15;
        private const int TickSlotReopenNetworkMenu = 16;
        private const int TickSlotFoyerRestart = 17;
        private const int TickSlotNativeKeyRebind = 18;
        private const int TickSlotExitGate = 19;
        private const int TickSlotMasteryAndHiddenFloor = 20;
        private const int TickSlotSharedPickups = 21;
        private const int TickSlotCurrency = 22;
        private const int TickSlotGoop = 23;
        private const int TickSlotGoopResend = 24;
        private const int TickSlotGoopRequest = 25;
        private const int TickSlotGoopRepair = 26;
        private const int TickSlotGoopBaselineOutbox = 27;
        private const int TickSlotServiceCatalogBroadcast = 28;
        private const int TickSlotGoopBaselineInstall = 29;
        private const int TickSlotPickupSharingInput = 30;
        private const int TickSlotDropInfoText = 31;
        private const int TickSlotPickupHighlight = 32;
        private const int TickSlotSettlement = 33;
        private const int TickSlotFlipMonitor = 34;
        private const int TickSlotProcessTransportRecovery = 35;
        // session 段是 [0, SessionCount)，tail 段是 [SessionCount, Count)。
        private const int TickSlotSessionCount = 14;
        private const int TickSlotCount = 36;
        private const int TickAllocSlotWindow = 36;
        private const int TickAllocSlotKeyConflictNotice = 37;
        private const int TickAllocSlotGodMode = 38;
        private const int TickAllocSlotSteamSocketsFlow = 39;
        private const int TickAllocSlotRecoveryBeforeReceive = 40;
        private const int TickAllocSlotPumpReceive = 41;
        private const int TickAllocSlotRecoveryAfterReceive = 42;
        private const int TickSectionNonNestedSlotCount = 43;
        private const int TickAllocSlotCheckpointLayoutHash = 43;
        private const int TickSectionSlotCount = 44;
        private static readonly bool tickSectionAllocEnabled =
            Environment.GetEnvironmentVariable("ETGM_TICK_ALLOC") == "1";
        private static readonly string[] preTickSectionNames = new string[]
        {
            "pre:EnforceWindowArrangement", "pre:TickKeyConflictNotice", "pre:TickGodMode",
            "pre:TickSteamSocketsFlow", "pre:ProcessTransportRecoveryBeforeReceive",
            "pre:PumpReceive", "pre:ProcessTransportRecoveryAfterReceive"
        };

        private static readonly string[] tickSectionNames = new string[]
        {
            "sess:TickNativeSessionExit",
            "sess:TickNativeSessionExitTeardown",
            "sess:TickPeerMaintenance",
            "sess:TickRecoveryBarrier",
            "sess:TickParticipantHello",
            "sess:TickClientRecovery",
            "sess:TickHostCheckpoints",
            "sess:TickNetworkEmulation",
            "sess:TickSend",
            "sess:TickSession",
            "sess:TickSteamBridge",
            "sess:TickGroundLootSweep",
            "sess:TickFoyerLobby",
            "sess:TickFoyerGate",
            "tail:TickPlayerName",
            "tail:TickPauseMenuLabel",
            "tail:TickReopenNetworkMenu",
            "tail:TickFoyerRestart",
            "tail:TickNativeKeyRebind",
            "tail:TickExitGate",
            "tail:TickMasteryAndHiddenFloor",
            "tail:TickSharedPickups",
            "tail:TickCurrency",
            "tail:TickGoop",
            "tail:TickGoopResend",
            "tail:TickGoopRequest",
            "tail:TickGoopRepair",
            "tail:TickGoopBaselineOutbox",
            "tail:ServiceCatalogBroadcast",
            "tail:TickGoopBaselineInstall",
            "tail:TickPickupSharingInput",
            "tail:TickDropInfoText",
            "tail:TickPickupHighlight",
            "tail:TickSettlement",
            "tail:TickFlipMonitor",
            "tail:ProcessTransportRecovery"
        };

        // ---- 存储（全部预分配，记录路径零分配） ------------------------------
        // 每个 slot：样本数 n、累计 ticks、最大 ticks，以及 0.25ms × 96 桶的直方图
        // （0–24ms，末桶表示"≥24ms"；真实最大值另有精确的 max 字段，不受分桶影响）。
        // 0.25ms 的桶宽与 `PerfReceiveBucketMs` 同口径，足以把亚毫秒级 tick 与
        // 毫秒级 tick 分开，也不至于让直方图本身变成负担。
        private const double TickSectionBucketMs = 0.25;
        private const int TickSectionBuckets = 96;

        private sealed class TickSectionsTailState
        {
            internal readonly FloorTransitionTrace.State floorTrace = new FloorTransitionTrace.State();

            internal readonly long[] tickSectionSamples = new long[TickSectionSlotCount];
            internal readonly long[] tickSectionTicks = new long[TickSectionSlotCount];
            internal readonly long[] tickSectionMaxTicks = new long[TickSectionSlotCount];
            internal readonly long[] tickSectionHistogram = new long[TickSectionSlotCount * TickSectionBuckets];
            internal readonly long[] tickSectionHeapPositive = new long[TickSectionSlotCount];
            internal readonly long[] tickSectionHeapSigned = new long[TickSectionSlotCount];
            internal readonly long[] tickSectionHeapNegativeCalls = new long[TickSectionSlotCount];
            internal long tickSectionHeapStart, tickSectionHeapProbeTicks, tickSectionHeapReads;
            internal int tickSectionHeapFirstFrame = -1;
            internal int tickSectionHeapLastFrame = -1;
            internal long tickSectionHeapFrames;
            internal long tickSectionDetailLines;
            // 出窗口时的行缓冲（复用，避免每行一个 StringBuilder；`ToString()` 每行一次不可避免）。
            internal readonly StringBuilder tickSectionLine = new StringBuilder(256);

            internal readonly long[] worldTickSamples = new long[WorldTickSlotCount];
            internal readonly long[] worldTickTicks = new long[WorldTickSlotCount];
            internal readonly long[] worldTickMaxTicks = new long[WorldTickSlotCount];
            internal readonly long[] worldTickHistogram = new long[WorldTickSlotCount * WorldTickSectionBuckets];
            internal long worldTickDetailLines;
            internal readonly StringBuilder worldTickLine = new StringBuilder(256);
        }
        private readonly TickSectionsTailState tickTail = new TickSectionsTailState();

        private void BeginFloorTransitionTrace(FloorDescriptor floor)
        {
            TraceFloorTransition("superseded", true);
            if (!IsClient || !sessionStarted || floor == null) return;
            FloorTransitionTrace.Begin(tickTail.floorTrace, floor.epoch, floor.generation, floor.scene, wireSessionId);
            TraceFloorTransition("descriptor-accepted");
        }

        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate)
        {
            FloorTransitionTrace.Packet(tickTail.floorTrace, type, gate);
        }

        private void TraceFloorTransition(string stage, bool terminal = false)
        {
            FloorTransitionTrace.Record(tickTail.floorTrace, stage, terminal, this);
        }

        void FloorTransitionTrace.IOutput.WriteFloorTransition(string line, int tracedFloor)
        {
            string details;
            try
            {
                details = " snapshotFloor=" + clientGenAuthFloor + " snapshotEpoch=" + clientGenAuthEpoch
                    + " chunks=" + clientGenAuthReceived + "/" + (clientGenAuthChunks == null ? 0 : clientGenAuthChunks.Length)
                    + " snapshotComplete=" + clientGenAuthComplete
                    + " snapshotReady=" + ClientGenAuthorityReadyForFloor(tracedFloor)
                    + FloorTransitionTrace.MissingChunks(clientGenAuthChunks)
                    + " followDelay=" + followLoadTimer.ToString("0.000", CultureInfo.InvariantCulture)
                    + " nativeLoad=" + (clientLoadingFloor != null)
                    + " lastFollowed=" + lastFollowedFloor + " pendingStart=" + pendingStartSeen
                    + " " + NativeFloorReadyBreakdown(currentFloorDescriptor)
                    + " nativeStages=[" + NativeGenerationTraceSummary() + "]";
            }
            catch (Exception error) { details = " detailError=" + error.GetType().Name; }
            LogBoth(line + details);
        }

        // 明细行的累计行数上限：400 行可容纳 10 个窗口 × 37 行。用完即只留汇总行。
        // `ETGM_TICK_DETAIL_LINES` 只决定运行时用哪个上限，不设时逐位等于本常量（#272m / C1）。
        private const int TickSectionDetailLineBudget = 400;
        private static readonly int tickSectionDetailLineBudget = ResolveTickDetailLineBudget();
        private static int ResolveTickDetailLineBudget()
        {
            string raw = Environment.GetEnvironmentVariable("ETGM_TICK_DETAIL_LINES");
            int lines;
            if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, out lines) && lines >= 0 && lines <= 4000)
                return lines;
            return TickSectionDetailLineBudget;
        }

        // ---- world 段（#272m / C2-c；默认关：ETGM_TICK_WORLD=1 才启用） --------------------
        // session|tail 的 slot、名字表、明细预算与 `worst=` 语义独立：这里是
        // 一套平行结构，输出独立的 `TICKSW …` 行。env 未设 ⇒ 不读时钟、不记账、不出行。
        // 只覆盖 `ProfileMark("rooms")` -> `ProfileMark("world")` 之间的 tick。`TickNetworkRooms` /
        // `TickRoomVisibilityDiagnostic` 落在上一段 `rooms` 相位，**不在此段**（否则 residualW 偏小）。
        // 常量名以 `WorldTickSlot` 开头，名字表用 `worldSlotNames`：两者都不含 `TickSlot`/
        // `tickSectionNames` 字样，避免被 `tests/test_tick_sections.ps1` 的形状检查误命中。
        private static readonly bool worldTickSectionEnabled =
            Environment.GetEnvironmentVariable("ETGM_TICK_WORLD") == "1";
        private const int WorldTickSlotBossAssemblies = 0;
        private const int WorldTickSlotRoomPresentation = 1;
        private const int WorldTickSlotEnvironment = 2;
        private const int WorldTickSlotShrines = 3;
        private const int WorldTickSlotHeartStorage = 4;
        private const int WorldTickSlotMineCart = 5;
        private const int WorldTickSlotDoorLock = 6;
        private const int WorldTickSlotChestCarry = 7;
        private const int WorldTickSlotMapTeleport = 8;
        private const int WorldTickSlotDeferredBlanks = 9;
        private const int WorldTickSlotActiveItemRequests = 10;
        private const int WorldTickSlotActiveItemShield = 11;
        private const int WorldTickSlotDamageCredit = 12;
        private const int WorldTickSlotPrune = 13;
        private const int WorldTickSlotSummonedEntities = 14;
        private const int WorldTickSlotFlushSlowHandler = 15;
        private const int WorldTickSlotBlankRelay = 16;
        private const int WorldTickSlotSpectrePhase = 17;
        private const int WorldTickSlotCount = 18;
        private const int WorldTickSectionBuckets = 96;
        private const double WorldTickSectionBucketMs = 0.25;
        private const int WorldTickDetailLineBudget = 400;   // 19 行/窗 ⇒ 21 窗；独立于既有预算
        private static readonly string[] worldSlotNames = new string[]
        {
            "world:TickBossAssemblies", "world:TickRoomPresentation", "world:TickEnvironment",
            "world:TickShrines", "world:TickHeartStorage", "world:TickMineCart",
            "world:TickDoorLock", "world:TickChestCarry", "world:TickMapTeleport",
            "world:TickDeferredBlanks", "world:TickActiveItemRequests", "world:TickActiveItemShieldBlock",
            "world:TickDamageCreditLedger", "world:Prune", "world:TickSummonedEntities",
            "world:FlushSlowHandlerSamples", "world:TickBlankRelay", "world:TickSpectrePhase"
        };

        // 关闭时连时钟都不读：env 与 `profileEnabled` 的判断在读取之前（同一表达式短路）。
        private long WorldTickSectionBegin()
        {
            return worldTickSectionEnabled && profileEnabled ? profileClock.ElapsedTicks : 0L;
        }

        private void WorldTickSectionEnd(int slot, long startTicks)
        {
            if (!worldTickSectionEnabled || !profileEnabled) return;
            long now = profileClock.ElapsedTicks;
            if (slot < 0 || slot >= WorldTickSlotCount) return;
            long delta = now - startTicks;
            if (delta < 0L) delta = 0L;
            tickTail.worldTickSamples[slot]++;
            tickTail.worldTickTicks[slot] += delta;
            if (delta > tickTail.worldTickMaxTicks[slot]) tickTail.worldTickMaxTicks[slot] = delta;
            int bucket = (int)(TickSectionMs(delta) / WorldTickSectionBucketMs);
            if (bucket < 0) bucket = 0;
            if (bucket >= WorldTickSectionBuckets) bucket = WorldTickSectionBuckets - 1;
            tickTail.worldTickHistogram[slot * WorldTickSectionBuckets + bucket]++;
        }

        private double WorldTickQuantile(int slot, double quantile)
        {
            long total = tickTail.worldTickSamples[slot];
            if (total <= 0L) return 0.0;
            long target = (long)Math.Ceiling(total * quantile);
            long seen = 0L;
            int offset = slot * WorldTickSectionBuckets;
            for (int i = 0; i < WorldTickSectionBuckets; i++)
            {
                seen += tickTail.worldTickHistogram[offset + i];
                if (seen >= target) return i * WorldTickSectionBucketMs;
            }
            return (WorldTickSectionBuckets - 1) * WorldTickSectionBucketMs;
        }

        // env 关：首行返回（不出行、不记账、不动预算）；env 开：每窗 1 行汇总 + 至多 18 行明细。
        // share 分母 = worldTicks（不并入既有 allTicks，避免改变既有 share 口径）。
        private void ReportWorldTickSection(double window)
        {
            if (!worldTickSectionEnabled || !profileEnabled) return;
            long worldTicks = 0L;
            long active = 0L;
            int worst = -1;
            for (int i = 0; i < WorldTickSlotCount; i++)
            {
                long ticks = tickTail.worldTickTicks[i];
                worldTicks += ticks;
                if (tickTail.worldTickSamples[i] > 0L) active++;
                if (worst < 0 || ticks > tickTail.worldTickTicks[worst]) worst = i;
            }
            double worldTickMs = TickSectionMs(worldTicks);
            double worldPhaseMs = TickSectionPhaseMs("world");
            bool detail = tickTail.worldTickDetailLines + (WorldTickSlotCount + 1) <= WorldTickDetailLineBudget;
            tickTail.worldTickLine.Length = 0;
            tickTail.worldTickLine.Append("TICKSW window=")
                .Append(window.ToString("0.0", CultureInfo.InvariantCulture)).Append('s')
                .Append(" role=").Append(IsClient ? "client" : "host")
                .Append(" frames=").Append(profileFrames)
                .Append(" detail=").Append(detail ? "on" : "off")
                .Append(" worldTick=").Append(worldTickMs.ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms worldPhase=").Append(worldPhaseMs.ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms residualW=").Append((worldPhaseMs - worldTickMs).ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms active=").Append(active).Append('/').Append(WorldTickSlotCount);
            if (worst >= 0 && tickTail.worldTickSamples[worst] > 0L)
                tickTail.worldTickLine.Append(" worstW=").Append(worldSlotNames[worst])
                    .Append(" avg=").Append((TickSectionMs(tickTail.worldTickTicks[worst])
                        / tickTail.worldTickSamples[worst]).ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms share=").Append((worldTicks > 0L
                        ? tickTail.worldTickTicks[worst] * 100.0 / worldTicks : 0.0)
                        .ToString("0.0", CultureInfo.InvariantCulture)).Append('%');
            LogBoth(tickTail.worldTickLine.ToString());
            if (!detail) return;
            tickTail.worldTickDetailLines += WorldTickSlotCount + 1;
            for (int i = 0; i < WorldTickSlotCount; i++)
            {
                long samples = tickTail.worldTickSamples[i];
                double avgMs = samples > 0L ? TickSectionMs(tickTail.worldTickTicks[i]) / samples : 0.0;
                double share = worldTicks > 0L ? tickTail.worldTickTicks[i] * 100.0 / worldTicks : 0.0;
                tickTail.worldTickLine.Length = 0;
                tickTail.worldTickLine.Append("TICKSW  ").Append(worldSlotNames[i])
                    .Append(" n=").Append(samples)
                    .Append(" p50=").Append(WorldTickQuantile(i, 0.5).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms p95=").Append(WorldTickQuantile(i, 0.95).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms max=").Append(TickSectionMs(tickTail.worldTickMaxTicks[i])
                        .ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms avg=").Append(avgMs.ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms share=").Append(share.ToString("0.0", CultureInfo.InvariantCulture))
                    .Append('%');
                LogBoth(tickTail.worldTickLine.ToString());
            }
        }

        // ---- 记录 -----------------------------------------------------------
        // 调用形态（每个 tick 三件事，顺序即代码顺序，纯观测）：
        //   tickMark = TickSectionBegin(); TickX(...); TickSectionEnd(TickSlotX, tickMark);
        // 两条链上的 tick 之间的语句（例如 net 劣化层的 LogBoth、`ProfileMark("ui")`）
        // **不被计入任何 slot**：它们落在 residual 里，由汇总行显式给出。
        private long TickSectionBegin()
        {
            return TickSectionBegin(out tickTail.tickSectionHeapStart);
        }

        private long TickSectionBegin(out long heapStart)
        {
            heapStart = 0L;
            if (profileEnabled && tickSectionAllocEnabled)
            {
                long probeStart = profileClock.ElapsedTicks;
                heapStart = GC.GetTotalMemory(false);
                long startTicks = profileClock.ElapsedTicks;
                tickTail.tickSectionHeapProbeTicks += startTicks - probeStart;
                tickTail.tickSectionHeapReads++;
                if (tickTail.tickSectionHeapFirstFrame < 0) tickTail.tickSectionHeapFirstFrame = Time.frameCount;
                if (tickTail.tickSectionHeapLastFrame != Time.frameCount)
                {
                    tickTail.tickSectionHeapLastFrame = Time.frameCount;
                    tickTail.tickSectionHeapFrames++;
                }
                return startTicks;
            }
            // 关闭时连时钟都不读：一次 bool 判断后返回 0（`TickSectionEnd` 首行即返回）。
            return profileEnabled ? profileClock.ElapsedTicks : 0L;
        }

        private void TickSectionEnd(int slot, long startTicks)
        {
            TickSectionEnd(slot, startTicks, tickTail.tickSectionHeapStart);
        }

        private void TickSectionEnd(int slot, long startTicks, long heapStart)
        {
            if (!profileEnabled || (slot >= TickSlotCount && !tickSectionAllocEnabled)) return;
            long now = profileClock.ElapsedTicks;
            if (slot < 0 || slot >= TickSectionSlotCount) return;
            if (tickSectionAllocEnabled)
            {
                long heapEnd = GC.GetTotalMemory(false);
                tickTail.tickSectionHeapProbeTicks += profileClock.ElapsedTicks - now;
                tickTail.tickSectionHeapReads++;
                long heapDelta = heapEnd - heapStart;
                tickTail.tickSectionHeapSigned[slot] += heapDelta;
                if (heapDelta < 0L) tickTail.tickSectionHeapNegativeCalls[slot]++;
                else tickTail.tickSectionHeapPositive[slot] += heapDelta;
            }
            long delta = now - startTicks;
            if (delta < 0L) delta = 0L;
            tickTail.tickSectionSamples[slot]++;
            tickTail.tickSectionTicks[slot] += delta;
            if (delta > tickTail.tickSectionMaxTicks[slot]) tickTail.tickSectionMaxTicks[slot] = delta;
            int bucket = (int)(TickSectionMs(delta) / TickSectionBucketMs);
            if (bucket < 0) bucket = 0;
            if (bucket >= TickSectionBuckets) bucket = TickSectionBuckets - 1;
            tickTail.tickSectionHistogram[slot * TickSectionBuckets + bucket]++;
        }

        // 与既有相位完全同一口径：`ProfileSeconds(ticks) * 1000`（见 `ProfileMark`）。
        private double TickSectionMs(long ticks)
        {
            return ProfileSeconds(ticks) * 1000.0;
        }

        // 与 `PerfQuantile` 同一取法：ceil(n*q) 后按桶累加，桶宽 0.25ms。
        private double TickSectionQuantile(int slot, double quantile)
        {
            long total = tickTail.tickSectionSamples[slot];
            if (total <= 0L) return 0.0;
            long target = (long)Math.Ceiling(total * quantile);
            long seen = 0L;
            int offset = slot * TickSectionBuckets;
            for (int i = 0; i < TickSectionBuckets; i++)
            {
                seen += tickTail.tickSectionHistogram[offset + i];
                if (seen >= target) return i * TickSectionBucketMs;
            }
            return (TickSectionBuckets - 1) * TickSectionBucketMs;
        }

        // ---- 出窗口（由 `ProfileFrame` 在既有 10s 窗口边界调用，先于 `Reset()`） -----
        // 汇总行 = 该窗口两条链的可归因总量 + 既有聚合相位值 + residual（相位内未被
        // 任何 slot 覆盖的时间：tick 之间的语句、`ProfileMark` 自身、workGovernor 的
        // Exit 调用）。residual 与聚合值的差就是"加法关系"的直接证据。
        // 明细行 = 每个 slot 一行（固定顺序 = Update 调用顺序），含 n / p50 / p95 / max /
        // avg（每帧均摊，3 位小数，主机侧 0.004ms 这种量级也能看见）/ share。
        private void ReportTickSections(double window)
        {
            if (!profileEnabled) return;
            long sessionTicks = 0L;
            long tailTicks = 0L;
            long active = 0L;
            int worst = -1;
            for (int i = 0; i < TickSlotCount; i++)
            {
                long ticks = tickTail.tickSectionTicks[i];
                if (i < TickSlotSessionCount) sessionTicks += ticks;
                else tailTicks += ticks;
                if (tickTail.tickSectionSamples[i] > 0L) active++;
                if (worst < 0 || ticks > tickTail.tickSectionTicks[worst]) worst = i;
            }
            long allTicks = sessionTicks + tailTicks;
            double sessionMs = TickSectionMs(sessionTicks);
            double tailMs = TickSectionMs(tailTicks);
            double sessionPhaseMs = TickSectionPhaseMs("session");
            double tailPhaseMs = TickSectionPhaseMs("tail");
            bool detail = tickTail.tickSectionDetailLines + (TickSlotCount + 1)
                + (tickSectionAllocEnabled ? TickSectionSlotCount - TickSlotCount : 0) <= tickSectionDetailLineBudget;
            tickTail.tickSectionLine.Length = 0;
            tickTail.tickSectionLine.Append("TICKS window=")
                .Append(window.ToString("0.0", CultureInfo.InvariantCulture)).Append('s')
                .Append(" role=").Append(IsClient ? "client" : "host")
                .Append(" frames=").Append(profileFrames)
                .Append(" detail=").Append(detail ? "on" : "off")
                .Append(" sessTick=").Append(sessionMs.ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms tailTick=").Append(tailMs.ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms sessPhase=").Append(sessionPhaseMs.ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms tailPhase=").Append(tailPhaseMs.ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms residual=").Append((sessionPhaseMs + tailPhaseMs - sessionMs - tailMs)
                    .ToString("0.0", CultureInfo.InvariantCulture))
                .Append("ms active=").Append(active).Append('/').Append(TickSlotCount);
            if (worst >= 0 && tickTail.tickSectionSamples[worst] > 0L && tickSectionNames[worst] != null)
                tickTail.tickSectionLine.Append(" worst=").Append(tickSectionNames[worst])
                    .Append(" avg=").Append((TickSectionMs(tickTail.tickSectionTicks[worst])
                        / tickTail.tickSectionSamples[worst]).ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms share=").Append((allTicks > 0L
                        ? tickTail.tickSectionTicks[worst] * 100.0 / allTicks : 0.0)
                        .ToString("0.0", CultureInfo.InvariantCulture)).Append('%');
            if (tickSectionAllocEnabled)
            {
                long heapPositive = 0L;
                long heapSigned = 0L;
                long heapNegativeCalls = 0L;
                long heapCalls = 0L;
                int heapWorst = 0;
                long preTicks = 0L;
                for (int slotIndex = 0; slotIndex < TickSectionNonNestedSlotCount; slotIndex++)
                {
                    heapPositive += tickTail.tickSectionHeapPositive[slotIndex];
                    heapSigned += tickTail.tickSectionHeapSigned[slotIndex];
                    heapNegativeCalls += tickTail.tickSectionHeapNegativeCalls[slotIndex];
                    heapCalls += tickTail.tickSectionSamples[slotIndex];
                    if (tickTail.tickSectionHeapPositive[slotIndex] > tickTail.tickSectionHeapPositive[heapWorst]) heapWorst = slotIndex;
                    if (slotIndex >= TickSlotCount) preTicks += tickTail.tickSectionTicks[slotIndex];
                }
                double frameDivisor = tickTail.tickSectionHeapFrames > 0L ? tickTail.tickSectionHeapFrames : 1;
                tickTail.tickSectionLine.Append(" heap=net-used t=")
                    .Append(Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture))
                    .Append(" firstFrame=").Append(tickTail.tickSectionHeapFirstFrame)
                    .Append(" frame=").Append(Time.frameCount)
                    .Append(" preTick=").Append(TickSectionMs(preTicks).ToString("0.0", CultureInfo.InvariantCulture)).Append("ms")
                    .Append(" netPosKB/f=").Append((heapPositive / 1024.0 / frameDivisor).ToString("0.000", CultureInfo.InvariantCulture))
                    .Append(" netKB/f=").Append((heapSigned / 1024.0 / frameDivisor).ToString("0.000", CultureInfo.InvariantCulture))
                    .Append(" negCalls=").Append(heapNegativeCalls)
                    .Append(" heapFrames=").Append(tickTail.tickSectionHeapFrames)
                    .Append(" heapCalls=").Append(heapCalls)
                    .Append(" nestedCalls=").Append(tickTail.tickSectionSamples[TickAllocSlotCheckpointLayoutHash])
                    .Append(" heapReads=").Append(tickTail.tickSectionHeapReads)
                    .Append(" heapProbeMs=").Append(TickSectionMs(tickTail.tickSectionHeapProbeTicks).ToString("0.000", CultureInfo.InvariantCulture))
                    .Append(" netWorst=").Append(heapWorst < TickSlotCount ? tickSectionNames[heapWorst]
                        : preTickSectionNames[heapWorst - TickSlotCount]);
            }
            LogBoth(tickTail.tickSectionLine.ToString());
            if (!detail) return;
            tickTail.tickSectionDetailLines += TickSlotCount + 1;
            for (int i = 0; i < TickSlotCount; i++)
            {
                if (tickSectionNames[i] == null) continue;
                long samples = tickTail.tickSectionSamples[i];
                double avgMs = samples > 0L ? TickSectionMs(tickTail.tickSectionTicks[i]) / samples : 0.0;
                double share = allTicks > 0L ? tickTail.tickSectionTicks[i] * 100.0 / allTicks : 0.0;
                tickTail.tickSectionLine.Length = 0;
                tickTail.tickSectionLine.Append("TICKS   ").Append(tickSectionNames[i])
                    .Append(" n=").Append(samples)
                    .Append(" p50=").Append(TickSectionQuantile(i, 0.5).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms p95=").Append(TickSectionQuantile(i, 0.95).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms max=").Append(TickSectionMs(tickTail.tickSectionMaxTicks[i])
                        .ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms avg=").Append(avgMs.ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms share=").Append(share.ToString("0.0", CultureInfo.InvariantCulture))
                    .Append('%');
                if (tickSectionAllocEnabled) AppendTickSectionHeap(i);
                LogBoth(tickTail.tickSectionLine.ToString());
            }
            if (!tickSectionAllocEnabled) return;
            tickTail.tickSectionDetailLines += TickSectionSlotCount - TickSlotCount;
            for (int slotIndex = TickSlotCount; slotIndex < TickSectionNonNestedSlotCount; slotIndex++)
            {
                long samples = tickTail.tickSectionSamples[slotIndex];
                tickTail.tickSectionLine.Length = 0;
                tickTail.tickSectionLine.Append("TICKS   ").Append(preTickSectionNames[slotIndex - TickSlotCount])
                    .Append(" n=").Append(samples)
                    .Append(" p50=").Append(TickSectionQuantile(slotIndex, 0.5).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms p95=").Append(TickSectionQuantile(slotIndex, 0.95).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms max=").Append(TickSectionMs(tickTail.tickSectionMaxTicks[slotIndex]).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms avg=").Append((samples > 0L ? TickSectionMs(tickTail.tickSectionTicks[slotIndex]) / samples : 0.0)
                        .ToString("0.000", CultureInfo.InvariantCulture)).Append("ms scope=pre");
                AppendTickSectionHeap(slotIndex);
                LogBoth(tickTail.tickSectionLine.ToString());
            }
            tickTail.tickSectionLine.Length = 0;
            tickTail.tickSectionLine.Append("TICKS   nested:CheckpointLayoutHash n=")
                .Append(tickTail.tickSectionSamples[TickAllocSlotCheckpointLayoutHash])
                .Append(" p50=").Append(TickSectionQuantile(TickAllocSlotCheckpointLayoutHash, 0.5)
                    .ToString("0.00", CultureInfo.InvariantCulture))
                .Append("ms p95=").Append(TickSectionQuantile(TickAllocSlotCheckpointLayoutHash, 0.95)
                    .ToString("0.00", CultureInfo.InvariantCulture))
                .Append("ms max=").Append(TickSectionMs(tickTail.tickSectionMaxTicks[TickAllocSlotCheckpointLayoutHash])
                    .ToString("0.00", CultureInfo.InvariantCulture))
                .Append("ms avg=").Append((tickTail.tickSectionSamples[TickAllocSlotCheckpointLayoutHash] > 0L
                    ? TickSectionMs(tickTail.tickSectionTicks[TickAllocSlotCheckpointLayoutHash])
                        / tickTail.tickSectionSamples[TickAllocSlotCheckpointLayoutHash] : 0.0)
                    .ToString("0.000", CultureInfo.InvariantCulture))
                .Append("ms scope=nested parent=sess:TickSession");
            AppendTickSectionHeap(TickAllocSlotCheckpointLayoutHash);
            LogBoth(tickTail.tickSectionLine.ToString());
        }

        private void AppendTickSectionHeap(int slot)
        {
            double calls = tickTail.tickSectionSamples[slot] > 0L ? tickTail.tickSectionSamples[slot] : 1;
            double frames = tickTail.tickSectionHeapFrames > 0L ? tickTail.tickSectionHeapFrames : 1;
            tickTail.tickSectionLine.Append(" netPosKB/call=")
                .Append((tickTail.tickSectionHeapPositive[slot] / 1024.0 / calls).ToString("0.000", CultureInfo.InvariantCulture))
                .Append(" netPosKB/f=").Append((tickTail.tickSectionHeapPositive[slot] / 1024.0 / frames).ToString("0.000", CultureInfo.InvariantCulture))
                .Append(" netKB/f=").Append((tickTail.tickSectionHeapSigned[slot] / 1024.0 / frames).ToString("0.000", CultureInfo.InvariantCulture))
                .Append(" negCalls=").Append(tickTail.tickSectionHeapNegativeCalls[slot]);
        }

        // 既有 `ProfileMark` 聚合相位的窗口值（秒 -> ms）；未记录时为 0。
        private double TickSectionPhaseMs(string phase)
        {
            double seconds;
            return profileTotals.TryGetValue(phase, out seconds) ? seconds * 1000.0 : 0.0;
        }

        // 与其它窗口计数器一起在 `Reset()` 里清空（`ProfileFrame` 的 10s 边界）。
        private void ResetTickSectionWindow()
        {
            for (int i = 0; i < TickSectionSlotCount; i++)
            {
                tickTail.tickSectionSamples[i] = 0L;
                tickTail.tickSectionTicks[i] = 0L;
                tickTail.tickSectionMaxTicks[i] = 0L;
                tickTail.tickSectionHeapPositive[i] = 0L;
                tickTail.tickSectionHeapSigned[i] = 0L;
                tickTail.tickSectionHeapNegativeCalls[i] = 0L;
            }
            tickTail.tickSectionHeapProbeTicks = 0L;
            tickTail.tickSectionHeapReads = 0L;
            tickTail.tickSectionHeapFirstFrame = -1;
            tickTail.tickSectionHeapLastFrame = -1;
            tickTail.tickSectionHeapFrames = 0L;
            Array.Clear(tickTail.tickSectionHistogram, 0, tickTail.tickSectionHistogram.Length);
            if (!worldTickSectionEnabled) return;
            for (int i = 0; i < WorldTickSlotCount; i++)
            {
                tickTail.worldTickSamples[i] = 0L;
                tickTail.worldTickTicks[i] = 0L;
                tickTail.worldTickMaxTicks[i] = 0L;
            }
            Array.Clear(tickTail.worldTickHistogram, 0, tickTail.worldTickHistogram.Length);
        }
    }
}
