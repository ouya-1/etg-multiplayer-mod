using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

public static class Time { public static float realtimeSinceStartup = 12.5f; }
public sealed class PlayerController { public bool IsInputOverridden; }
public sealed class DungeonData { }
public sealed class KickableObject { }
public sealed class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool suppressSystemClock;
}
public sealed class TestWriter : StreamWriter
{
    public int writes, closes;
    public bool closed, failWrite, failClose;
    public Action onClose;
    public string last;
    public TestWriter() : base(new MemoryStream()) { }
    public override void WriteLine(string text)
    {
        if (closed) throw new ObjectDisposedException("test writer");
        if (failWrite) throw new IOException("active write failed");
        writes++; last = text;
    }
    protected override void Dispose(bool disposing)
    {
        closes++;
        closed = true;
        if (onClose != null) onClose();
        base.Dispose(disposing);
        if (failClose) throw new IOException("close failed");
    }
}
public partial class RealPlayProbe
{
    private StreamWriter trace, frameTiming;
    private DungeonData fullRunBarrelObservationData;
    private readonly List<KickableObject> fullRunObservedBarrels = new List<KickableObject>();
    private bool probeClockInitialized, ordinaryClockPrevious, useProductClock;
    private string probeClockLabel;
    private EtgMultiplayerPlugin ordinaryClockOwner;
    private FieldInfo ordinaryClockField;
    private readonly Dictionary<string, object> fields = new Dictionary<string, object>();
    private T Field<T>(string name) { return (T)fields[name]; }
    private static int checks, failures;
    private static void Assert(bool ok, string name)
    {
        checks++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }
    private static bool Fails<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return true; }
        return false;
    }
    public static int Main()
    {
        RealPlayProbe p = new RealPlayProbe();
        EtgMultiplayerPlugin ordinary = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = ordinary;
        p.probeClockInitialized = true; p.probeClockLabel = "H 12:34:56.789";
        p.RefreshProbeClockOwner();
        Assert(ordinary.suppressSystemClock, "active probe owns clock suppression");
        TestWriter log = new TestWriter(), frames = new TestWriter();
        p.trace = log; p.frameTiming = frames;
        p.fullRunBarrelObservationData = new DungeonData();
        p.fullRunObservedBarrels.Add(new KickableObject());
        p.Log("final result");
        Assert(log.writes == 1 && log.last == "12.50 final result", "active log retains result");
        log.onClose = delegate {
            Assert(!ordinary.suppressSystemClock && !p.probeClockInitialized && p.probeClockLabel == null,
                "ordinary clock restored before disposal callback");
            Assert(p.trace == null && p.frameTiming == null, "references detached before disposal callback");
            Assert(p.fullRunBarrelObservationData == null && p.fullRunObservedBarrels.Count == 0,
                "barrel observation cleared before disposal callback");
            p.Log("callback while closing");
        };
        bool closeFailed = false;
        try { p.CloseProbeLogs(); } catch (ObjectDisposedException) { closeFailed = true; }
        Assert(!closeFailed, "closing callback never touches disposed stream");
        bool lateFailed = false;
        try { p.Log("late candle callback"); } catch (ObjectDisposedException) { lateFailed = true; }
        Assert(!lateFailed && log.writes == 1, "post-finish callback does not write");
        bool repeatFailed = false;
        try { p.CloseProbeLogs(); } catch (ObjectDisposedException) { repeatFailed = true; }
        Assert(!repeatFailed && log.closes == 1 && frames.closes == 1, "close is idempotent");
        Assert(!ordinary.suppressSystemClock && p.ordinaryClockOwner == null,
            "repeated close leaves no clock ownership");
        TestWriter failed = new TestWriter { failWrite = true };
        p.trace = failed;
        Assert(Fails<IOException>(delegate { p.Log("active failure"); }), "active I/O errors are not swallowed");
        p.CloseProbeLogs();
        log = new TestWriter { failClose = true }; frames = new TestWriter();
        p.probeClockInitialized = true; p.probeClockLabel = "H 12:35:00.000";
        p.RefreshProbeClockOwner();
        p.trace = log; p.frameTiming = frames;
        p.fullRunBarrelObservationData = new DungeonData();
        p.fullRunObservedBarrels.Add(new KickableObject());
        Assert(Fails<IOException>(delegate { p.CloseProbeLogs(); }), "disposal error is not swallowed");
        Assert(p.fullRunBarrelObservationData == null && p.fullRunObservedBarrels.Count == 0,
            "barrel observation cleared even when disposal fails");
        Assert(!ordinary.suppressSystemClock && !p.probeClockInitialized,
            "clock restored even when disposal fails");
        Assert(p.trace == null && p.frameTiming == null && frames.closes == 1,
            "frame stream closes even if log disposal fails");

        p.useProductClock = true;
        p.probeClockInitialized = true;
        ordinary.suppressSystemClock = true;
        p.RefreshProbeClockOwner();
        log = new TestWriter(); frames = new TestWriter();
        p.trace = log; p.frameTiming = frames;
        log.onClose = delegate {
            Assert(ordinary.suppressSystemClock && p.ordinaryClockOwner == null
                && !p.probeClockInitialized && p.probeClockLabel == null,
                "product clock external state preserved before disposal callback");
        };
        p.CloseProbeLogs();
        p.CloseProbeLogs();
        Assert(log.closes == 1 && frames.closes == 1 && ordinary.suppressSystemClock,
            "product clock log cleanup is idempotent");

        PlayerController player = new PlayerController { IsInputOverridden = true };
        foreach (string name in new[] { "localDowned", "recoverySavedPreventDamage", "hostContinuationPending",
            "clientHostResumeRequired", "settlementPending", "settlementFinalized", "victorySettlementRequested" })
            p.fields[name] = false;
        p.fields["recoveryProtectedPlayer"] = null;
        p.fields["hostCheckpointBarrier"] = null;
        p.fields["clientCheckpointBarrier"] = null;
        string context = p.CombatProtectionContext(player);
        Assert(context.Contains("recoveryOwner=False") && context.Contains("hostCheckpoint=False")
            && context.Contains("settlementFinalized=False") && context.Contains("overridden=True"),
            "unowned protection context is explicit");
        p.fields["recoveryProtectedPlayer"] = player;
        p.fields["recoverySavedPreventDamage"] = true;
        p.fields["hostCheckpointBarrier"] = new object();
        p.fields["clientCheckpointBarrier"] = new object();
        p.fields["hostContinuationPending"] = true;
        p.fields["clientHostResumeRequired"] = true;
        p.fields["settlementPending"] = true;
        p.fields["settlementFinalized"] = true;
        p.fields["victorySettlementRequested"] = true;
        context = p.CombatProtectionContext(player);
        Assert(context.Contains("recoveryOwner=True") && context.Contains("recoverySaved=True")
            && context.Contains("hostCheckpoint=True") && context.Contains("clientCheckpoint=True")
            && context.Contains("hostContinuation=True") && context.Contains("clientHostResume=True")
            && context.Contains("settlementPending=True") && context.Contains("settlementFinalized=True")
            && context.Contains("victoryRequested=True"), "protection owners and stages retained");
        p.fields["recoveryProtectedPlayer"] = new PlayerController();
        Assert(p.CombatProtectionContext(player).Contains("recoveryOwner=False"), "other player is not protection owner");
        p.fields.Remove("localDowned");
        Assert(p.CombatProtectionContext(player).StartsWith("protectionContextUnavailable=KeyNotFoundException:"),
            "missing diagnostic is unknown not unprotected");
        Console.WriteLine("LOG-LIFETIME checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
