using System;
using EtgMultiplayer;

// 契约：所有 governor 预算时间参数都来自同一口精确单调钟
// （System.Diagnostics.Stopwatch 的绝对 ticks 形式，见 tests/test_work_governor_clocks.ps1
// 的源级正控）。本文件验证该钟的数学与 governor 语义，并保留接线前的历史红例。
public static partial class WorkGovernorClockTests
{
    private static int checks, failures;
    private static readonly long Freq = System.Diagnostics.Stopwatch.Frequency;

    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static bool Near(double a, double b, double tol) { return Math.Abs(a - b) <= tol; }

    // 接线后产品钟的忠实模型：绝对 ticks -> 绝对毫秒。
    private static double PreciseMs(long ticks) { return ticks * 1000.0 / Freq; }
    private static double PreciseSeconds(long ticks) { return ticks / (double)Freq; }
    // 接线前产品钟（历史红例）：float 秒 * 1000.0。
    private static double LegacyFloatMs(double seconds) { return (double)(float)seconds * 1000.0; }
    // 历史红例：float 钟在该运行时长下的最小可分辨步长（ULP），逐级放大 eps 直到进位。
    private static double LegacyStepMs(double seconds)
    {
        double before = (double)(float)seconds * 1000.0;
        for (double eps = 1e-6; eps <= 1.0; eps *= 2.0)
        {
            double after = (double)(float)(seconds + eps) * 1000.0;
            if (after > before) { return after - before; }
        }
        return 0.0;
    }

    private static long Ticks(double seconds) { return (long)Math.Round(seconds * Freq); }

    // 与 src/EtgMultiplayerMod.cs 的 Update 同形：4 个相位区间，工作总量 workTicks。
    private static FrameWorkGovernor RunFrame(long uptimeTicks, long workTicks, double frameMs)
    {
        var g = new FrameWorkGovernor();
        long t = uptimeTicks;
        long span = workTicks / 4;
        g.BeginFrame(PreciseMs(t));
        g.Enter(FrameWorkGovernor.PhaseBusiness, PreciseMs(t)); t += span; g.Exit(PreciseMs(t));
        g.Enter(FrameWorkGovernor.PhaseState, PreciseMs(t)); t += span; g.Exit(PreciseMs(t));
        g.Enter(FrameWorkGovernor.PhaseBusiness, PreciseMs(t)); t += span; g.Exit(PreciseMs(t));
        g.Enter(FrameWorkGovernor.PhaseOther, PreciseMs(t)); t += span; g.Exit(PreciseMs(t));
        g.EndFrame(PreciseMs(t), frameMs);
        return g;
    }

    public static int Main()
    {
        // 1. 精确钟在 12h 运行时长下对任意小间隔都精确（1e-6ms = 1ns 容差）。
        long t12 = Ticks(12.0 * 3600.0);
        foreach (double ms in new double[] { 0.25, 1.0, 1.2, 2.0, 4.0, 16.7 })
        {
            long dt = Ticks(ms / 1000.0);
            Check(Near(PreciseMs(t12 + dt) - PreciseMs(t12), dt * 1000.0 / Freq, 1e-6),
                "precise clock exact at 12h for " + ms + "ms");
        }

        // 2. 历史红例：接线前的 float 钟在长时长下量子超过预算，1.2ms 工作直接不可见。
        double step8h = LegacyStepMs(8.0 * 3600.0);
        double step12h = LegacyStepMs(12.0 * 3600.0);
        Check(step8h > 1.0, "legacy float step at 8h exceeds 1ms (historical red)");
        Check(step12h > FrameWorkGovernor.SoftBudgetMs,
            "legacy float step at 12h exceeds SoftBudgetMs (historical red)");
        Check(Near(LegacyFloatMs(12.0 * 3600.0 + 0.0012) - LegacyFloatMs(12.0 * 3600.0), 0.0, 1e-12),
            "legacy float clock cannot see 1.2ms of work at 12h (historical red)");

        // 3. 同一份工作在不同运行时长下测得完全相同（float 钟做不到）。
        long work = Ticks(0.0012);
        var g8 = RunFrame(Ticks(8.0 * 3600.0), work, 16.7);
        var g12 = RunFrame(t12, work, 16.7);
        Check(Near(g8.LastUnionMs, g12.LastUnionMs, 1e-6),
            "frame union independent of uptime under precise clock");
        Check(Near(g12.LastUnionMs, work * 1000.0 / Freq, 1e-6),
            "frame union equals real work under precise clock");
        Check(Near(g12.RemainingMsAt(PreciseMs(t12 + work)), g8.RemainingMsAt(PreciseMs(Ticks(8.0 * 3600.0) + work)), 1e-6),
            "remaining budget independent of uptime under precise clock");
        Check(g12.BurstFrames == 0 && g12.OverBudgetFrames == 0,
            "1.2ms frame is not reported as over budget");

        // 4. 秒域同样精确（peer ledger / tracker 输入）。
        long dtSec = Ticks(0.15625);
        Check(Near(PreciseSeconds(t12 + dtSec) - PreciseSeconds(t12), dtSec / (double)Freq, 1e-9),
            "precise seconds clock exact at 12h");
        var gp = new FrameWorkGovernor();
        Check(gp.TryNotePeerPendingBytes(1, 100, PreciseSeconds(t12)), "pending bytes accepts precise seconds");
        Check(Near(gp.PeerPendingAgeMs(1, PreciseSeconds(t12 + dtSec)), 156.25, 1e-6),
            "pending bytes age uses precise seconds");

        // 5. 历史红例：整帧全用「秒」喂毫秒 API，而保留位用毫秒值时误判预算耗尽。
        var gm = new FrameWorkGovernor();
        gm.BeginFrame(8);
        gm.Enter(FrameWorkGovernor.PhaseBusiness, 8);
        Check(!gm.TryReserveWork(FrameWorkGovernor.WorkClassBulk, 0.01, 8000.0),
            "original mixed-unit counterexample still refuses");
        gm.Exit(8.001953125);
        gm.EndFrame(8.001953125, 16);
        Check(Near(gm.LastUnionMs, 0.001953125, 1e-9), "original all-seconds underreports 1000-fold (historical red)");

        Console.WriteLine("Work governor clocks: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
