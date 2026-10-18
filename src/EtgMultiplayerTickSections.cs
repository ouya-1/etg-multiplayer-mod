using System;
using System.Globalization;
using System.Text;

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
    //     区间内共 35 个 slot ⇒ 每帧约 70 次读 ≈ 1.4–3.5µs/帧，约等于 33ms 帧预算的 0.01%。
    //   * 记录：只写 4 个预分配 long 数组（samples / ticks / max / 直方图），**零分配**、
    //     不构造字符串、不进字典；字符串只在每 10s 出窗口时构造。
    //   * 结构体总量：35 slot × 96 桶 = 3360 个 long ≈ 26KB（另加 3×35 个计数器），
    //     构造期一次性分配，之后只读写。
    //   * `profileEnabled == false` 时 `TickSectionBegin` 连时钟都不读（一次 bool 判断后返回
    //     0），`TickSectionEnd` 首行即返回 —— 与既有 `ProfileMark` 的关闭语义一致。
    //   * 输出成本：每窗口最多 `SlotCount + 1` = 36 行；累计**明细行**硬上限
    //     `DetailLineBudget`（400 行 ≈ 11 个窗口），之后自动降级为每窗口 1 行汇总，
    //     因此日志增长有界（每 10s 至多 36 行、长跑至多 1 行）。
    public partial class EtgMultiplayerPlugin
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
        private const int TickSlotSharedPickups = 20;
        private const int TickSlotCurrency = 21;
        private const int TickSlotGoop = 22;
        private const int TickSlotGoopResend = 23;
        private const int TickSlotGoopRequest = 24;
        private const int TickSlotGoopRepair = 25;
        private const int TickSlotGoopBaselineOutbox = 26;
        private const int TickSlotServiceCatalogBroadcast = 27;
        private const int TickSlotGoopBaselineInstall = 28;
        private const int TickSlotPickupSharingInput = 29;
        private const int TickSlotDropInfoText = 30;
        private const int TickSlotPickupHighlight = 31;
        private const int TickSlotSettlement = 32;
        private const int TickSlotFlipMonitor = 33;
        private const int TickSlotProcessTransportRecovery = 34;
        // session 段是 [0, SessionCount)，tail 段是 [SessionCount, Count)。
        private const int TickSlotSessionCount = 14;
        private const int TickSlotCount = 35;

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
        private readonly long[] tickSectionSamples = new long[TickSlotCount];
        private readonly long[] tickSectionTicks = new long[TickSlotCount];
        private readonly long[] tickSectionMaxTicks = new long[TickSlotCount];
        private readonly long[] tickSectionHistogram = new long[TickSlotCount * TickSectionBuckets];
        // 明细行的累计行数上限：400 行 ≈ 11 个窗口 × 36 行。用完即只留汇总行。
        private const int TickSectionDetailLineBudget = 400;
        private long tickSectionDetailLines;
        // 出窗口时的行缓冲（复用，避免每行一个 StringBuilder；`ToString()` 每行一次不可避免）。
        private readonly StringBuilder tickSectionLine = new StringBuilder(256);

        // ---- 记录 -----------------------------------------------------------
        // 调用形态（每个 tick 三件事，顺序即代码顺序，纯观测）：
        //   tickMark = TickSectionBegin(); TickX(...); TickSectionEnd(TickSlotX, tickMark);
        // 两条链上的 tick 之间的语句（例如 net 劣化层的 LogBoth、`ProfileMark("ui")`）
        // **不被计入任何 slot**：它们落在 residual 里，由汇总行显式给出。
        private long TickSectionBegin()
        {
            // 关闭时连时钟都不读：一次 bool 判断后返回 0（`TickSectionEnd` 首行即返回）。
            return profileEnabled ? profileClock.ElapsedTicks : 0L;
        }

        private void TickSectionEnd(int slot, long startTicks)
        {
            if (!profileEnabled) return;
            long now = profileClock.ElapsedTicks;
            if (slot < 0 || slot >= TickSlotCount) return;
            long delta = now - startTicks;
            if (delta < 0L) delta = 0L;
            tickSectionSamples[slot]++;
            tickSectionTicks[slot] += delta;
            if (delta > tickSectionMaxTicks[slot]) tickSectionMaxTicks[slot] = delta;
            int bucket = (int)(TickSectionMs(delta) / TickSectionBucketMs);
            if (bucket < 0) bucket = 0;
            if (bucket >= TickSectionBuckets) bucket = TickSectionBuckets - 1;
            tickSectionHistogram[slot * TickSectionBuckets + bucket]++;
        }

        // 与既有相位完全同一口径：`ProfileSeconds(ticks) * 1000`（见 `ProfileMark`）。
        private double TickSectionMs(long ticks)
        {
            return ProfileSeconds(ticks) * 1000.0;
        }

        // 与 `PerfQuantile` 同一取法：ceil(n*q) 后按桶累加，桶宽 0.25ms。
        private double TickSectionQuantile(int slot, double quantile)
        {
            long total = tickSectionSamples[slot];
            if (total <= 0L) return 0.0;
            long target = (long)Math.Ceiling(total * quantile);
            long seen = 0L;
            int offset = slot * TickSectionBuckets;
            for (int i = 0; i < TickSectionBuckets; i++)
            {
                seen += tickSectionHistogram[offset + i];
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
                long ticks = tickSectionTicks[i];
                if (i < TickSlotSessionCount) sessionTicks += ticks;
                else tailTicks += ticks;
                if (tickSectionSamples[i] > 0L) active++;
                if (worst < 0 || ticks > tickSectionTicks[worst]) worst = i;
            }
            long allTicks = sessionTicks + tailTicks;
            double sessionMs = TickSectionMs(sessionTicks);
            double tailMs = TickSectionMs(tailTicks);
            double sessionPhaseMs = TickSectionPhaseMs("session");
            double tailPhaseMs = TickSectionPhaseMs("tail");
            bool detail = tickSectionDetailLines + (TickSlotCount + 1) <= TickSectionDetailLineBudget;
            tickSectionLine.Length = 0;
            tickSectionLine.Append("TICKS window=")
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
            if (worst >= 0 && tickSectionSamples[worst] > 0L && tickSectionNames[worst] != null)
                tickSectionLine.Append(" worst=").Append(tickSectionNames[worst])
                    .Append(" avg=").Append((TickSectionMs(tickSectionTicks[worst])
                        / tickSectionSamples[worst]).ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms share=").Append((allTicks > 0L
                        ? tickSectionTicks[worst] * 100.0 / allTicks : 0.0)
                        .ToString("0.0", CultureInfo.InvariantCulture)).Append('%');
            LogBoth(tickSectionLine.ToString());
            if (!detail) return;
            tickSectionDetailLines += TickSlotCount + 1;
            for (int i = 0; i < TickSlotCount; i++)
            {
                if (tickSectionNames[i] == null) continue;
                long samples = tickSectionSamples[i];
                double avgMs = samples > 0L ? TickSectionMs(tickSectionTicks[i]) / samples : 0.0;
                double share = allTicks > 0L ? tickSectionTicks[i] * 100.0 / allTicks : 0.0;
                tickSectionLine.Length = 0;
                tickSectionLine.Append("TICKS   ").Append(tickSectionNames[i])
                    .Append(" n=").Append(samples)
                    .Append(" p50=").Append(TickSectionQuantile(i, 0.5).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms p95=").Append(TickSectionQuantile(i, 0.95).ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms max=").Append(TickSectionMs(tickSectionMaxTicks[i])
                        .ToString("0.00", CultureInfo.InvariantCulture))
                    .Append("ms avg=").Append(avgMs.ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms share=").Append(share.ToString("0.0", CultureInfo.InvariantCulture))
                    .Append('%');
                LogBoth(tickSectionLine.ToString());
            }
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
            for (int i = 0; i < TickSlotCount; i++)
            {
                tickSectionSamples[i] = 0L;
                tickSectionTicks[i] = 0L;
                tickSectionMaxTicks[i] = 0L;
            }
            Array.Clear(tickSectionHistogram, 0, tickSectionHistogram.Length);
        }
    }
}
