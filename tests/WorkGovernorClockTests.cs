using System;
using EtgMultiplayer;

public static partial class WorkGovernorClockTests
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static bool Near(double a, double b) { return Math.Abs(a - b) < 0.000001; }

    public static int Main()
    {
        for (int i = 0; i < Clocks.Length; i++)
        {
            Check(Near(Clocks[i](8f), 8000), Names[i] + " absolute milliseconds");
            Check(Near(Clocks[i](8.0009765625f) - Clocks[i](8f), 0.9765625),
                Names[i] + " elapsed milliseconds");
            Check(!Near(UnscaledMutants[i](8f), 8000), Names[i] + " removed conversion rejected");
            Check(!Near(DoubleScaledMutants[i](8f), 8000), Names[i] + " doubled conversion rejected");
        }
        double step = 1000.0 / 1024;
        var g = new FrameWorkGovernor();
        g.BeginFrame(Begin(8f));
        g.Enter(FrameWorkGovernor.PhaseBusiness, Outer(8f));
        g.Enter(FrameWorkGovernor.PhaseMesh, Smoke(8.0009765625f));
        Check(g.TryReserveWork(FrameWorkGovernor.WorkClassBulk, 0.01,
            SmokeReserve(8.0009765625f)), "live outer clock admits smoke reservation");
        g.SettleWork(FrameWorkGovernor.WorkClassBulk, 0.01, 0.01);
        g.Exit(SmokeExit(8.001953125f));
        g.Exit(OuterExit(8.0029296875f));
        g.EndFrame(End(8.0029296875f), 16);
        Check(Near(g.LastUnionMs, 3 * step), "nested live phases union is milliseconds");
        Check(Near(g.PhaseUnionMs(FrameWorkGovernor.PhaseMesh), step), "nested mesh duration");
        g.BeginFrame(Begin(8f));
        g.Enter(FrameWorkGovernor.PhaseBusiness, Outer(8f));
        Check(g.TryReserveWork(FrameWorkGovernor.WorkClassBulk, 0.01,
            MineReserve(8.0009765625f)), "live outer clock admits Mine reservation");
        g.SettleWork(FrameWorkGovernor.WorkClassBulk, 0.01, 0.01);
        Check(!g.TryReserveWork(FrameWorkGovernor.WorkClassBulk, 0.01,
            MineReserve(8.009765625f)), "open outer work exhausts real budget");
        g.Exit(OuterExit(8.009765625f));
        g.EndFrame(End(8.009765625f), 16);

        g = new FrameWorkGovernor();
        g.NoteStreamWaiting(FrameWorkGovernor.WorkClassBaseline, 1, GoopWait(8f));
        Check(Near(g.StreamWaitMs(FrameWorkGovernor.WorkClassBaseline, 1, 8156.25), 156.25),
            "goop stream age uses milliseconds");
        g.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, 2, CatalogWait(8f));
        Check(Near(g.StreamWaitMs(FrameWorkGovernor.WorkClassBulk, 2, 8156.25), 156.25),
            "catalog stream age uses milliseconds");
        Check(g.TryNotePeerPendingBytes(1, 100, 8), "pending bytes accepts seconds API");
        Check(Near(g.PeerPendingAgeMs(1, 8.15625), 156.25), "pending bytes seconds API unchanged");

        // The original mixed-unit boundary falsely exhausted a nearly empty frame.
        g = new FrameWorkGovernor();
        g.BeginFrame(8);
        g.Enter(FrameWorkGovernor.PhaseBusiness, 8);
        Check(!g.TryReserveWork(FrameWorkGovernor.WorkClassBulk, 0.01, SmokeReserve(8f)),
            "original mixed-unit counterexample");
        g.Exit(8.001953125);
        g.EndFrame(8.001953125, 16);
        Check(Near(g.LastUnionMs, 0.001953125), "original all-seconds underreports 1000-fold");
        Console.WriteLine("Work governor clocks: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
