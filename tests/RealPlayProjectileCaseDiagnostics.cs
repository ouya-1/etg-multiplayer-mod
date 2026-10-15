using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;

public sealed partial class RealPlayProbe
{
    private static readonly string[] CaseEventNames = {
        "source_created", "snapshot_sent", "snapshot_received", "replica_created",
        "native_destruction", "script_vanish", "remove_received", "replica_expired"
    };
    private struct CaseEvent
    {
        public uint id;
        public int stage, frame, wave, ordinal;
        public float seconds;
    }
    // Struct state, no allocation on the observed path: the prefix fills it and the
    // finalizer is the single settlement point for that invocation (no postfix exists).
    public struct CaseHeapScope
    {
        public int method, phase, gc, depth, startFrame;
        public long bytes, tick;
        public bool active;
    }
    // The published columns keep their meaning; start/end frame and tick, depth and the
    // exception marker are the audit fields for that boundary.
    private struct CaseHeapSample
    {
        public int method, phase, frame, gc, startFrame, endFrame, depth;
        public bool exception;
        public long delta, startTick, endTick;
        public double ms;
    }
    private Dictionary<uint, int> caseEventMask;
    private List<CaseEvent> caseEvents;
    private List<CaseHeapSample> caseHeapSamples;
    private readonly Dictionary<MethodBase, int> caseHeapMethods = new Dictionary<MethodBase, int>();
    private readonly List<string> caseHeapNames = new List<string>();
    private IDictionary<Projectile, uint> caseObjectIds;
    private FieldInfo caseStateProjectile;
    private bool caseHeapEnabled;
    private int caseIdentityCapacity, caseEventDrops, caseHeapDrops, caseHeapNesting;

    private void InstallProjectileCaseDiagnostics(Harmony observation)
    {
        if (!ProjectileCaseMode) return;
        Type product = typeof(EtgMultiplayerPlugin);
        observation.Patch(AccessTools.Method(product, "BroadcastWorldPacket"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CaseSnapshotSent"));
        observation.Patch(AccessTools.Method(product, "HandleProjectileSnapshot"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CaseSnapshotReceived"));
        MethodInfo create = AccessTools.Method(product, "CreateRemoteProjectile");
        caseStateProjectile = AccessTools.Field(create.GetParameters()[0].ParameterType, "projectile");
        observation.Patch(create, postfix: new HarmonyMethod(typeof(RealPlayProbe), "CaseReplicaCreated"));
        observation.Patch(AccessTools.Method(product, "OnNetworkProjectileDestroyed"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CaseNativeDestruction"));
        observation.Patch(AccessTools.Method(product, "DestroyRemoteProjectile"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CaseRemoteRemove"));
        caseHeapEnabled = Arg("-etgm-projectile-allocation") == "true";
        if (!caseHeapEnabled) return;
        foreach (string name in new string[] { "Update", "PumpReceive", "TickProjectileSync",
            "HandleProjectileSnapshot", "CreateRemoteProjectile", "TickTeammateShots", "RefreshResourceTelemetry",
            "RegisterHostProjectile", "OnNetworkProjectileDestroyed", "RemoveHostProjectile",
            "TickRemoteProjectiles", "HandleProjectileRemove", "DestroyRemoteProjectile",
            "TickEnemyLaserSights", "TickMimicBeams", "TickDaggerReticles", "TickBeholsterCharge",
            "TickEnemyExplosionVisuals", "TickAuthoredAudioTransport", "TickStatueEyeGlow", "TickGullOutro" })
        {
            MethodInfo method = AccessTools.Method(product, name);
            if (method == null) throw new MissingMethodException("Projectile allocation observer: " + name);
            ObserveCaseHeapMethod(observation, method, name);
        }
        // Native bullet creation entry: the product only calls it. Declared methods only,
        // and an ambiguous name is refused instead of patching an arbitrary overload.
        MethodInfo spawned = null;
        foreach (MethodInfo candidate in AccessTools.GetDeclaredMethods(typeof(AIBulletBank)))
        {
            if (candidate.Name != "BulletSpawnedHandler") continue;
            if (spawned != null)
                throw new AmbiguousMatchException("Projectile allocation observer: AIBulletBank.BulletSpawnedHandler");
            spawned = candidate;
        }
        if (spawned == null)
            throw new MissingMethodException("Projectile allocation observer: AIBulletBank.BulletSpawnedHandler");
        ObserveCaseHeapMethod(observation, spawned, "AIBulletBank.BulletSpawnedHandler");
    }

    // One prefix and one finalizer per observed method, and no postfix: the finalizer is
    // the only place that settles an interval, so no invocation can be recorded twice.
    private void ObserveCaseHeapMethod(Harmony observation, MethodInfo method, string name)
    {
        caseHeapMethods.Add(method, caseHeapNames.Count);
        caseHeapNames.Add(name);
        observation.Patch(method,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CaseHeapBefore"),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "CaseHeapFinally"));
    }

    private void PrepareProjectileCaseDiagnostics(int count, int seconds)
    {
        caseIdentityCapacity = count * ((int)Math.Ceiling(seconds / 3.25) + 1) + 256;
        caseEventMask = new Dictionary<uint, int>(caseIdentityCapacity);
        caseEvents = new List<CaseEvent>(caseIdentityCapacity * CaseEventNames.Length);
        caseObjectIds = Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        caseEventDrops = 0; caseHeapDrops = 0; caseHeapNesting = 0;
        if (!caseHeapEnabled) return;
        // Bounded preallocation: overflow of this list is counted in heapObservationDrops,
        // never silently dropped.
        caseHeapSamples = new List<CaseHeapSample>(200000);
    }

    private bool CaseDiagnosticsActive
    {
        get { return projectileCasePhase >= 2 && caseEventMask != null; }
    }

    private void RecordCaseEvent(uint id, int stage, int wave, int ordinal)
    {
        if (!CaseDiagnosticsActive) return;
        int mask;
        if (!caseEventMask.TryGetValue(id, out mask) && caseEventMask.Count >= caseIdentityCapacity)
        { caseEventDrops++; return; }
        if ((mask & (1 << stage)) != 0) return;
        caseEventMask[id] = mask | (1 << stage);
        caseEvents.Add(new CaseEvent { id = id, stage = stage, frame = UnityEngine.Time.frameCount,
            seconds = UnityEngine.Time.realtimeSinceStartup - projectileCaseStarted, wave = wave, ordinal = ordinal });
    }

    private void RecordCaseCreated(Projectile projectile, int wave, int ordinal)
    {
        uint id;
        if (!caseObjectIds.TryGetValue(projectile, out id))
            throw new InvalidOperationException("Native source projectile has no product ID at " + wave + "/" + ordinal);
        RecordCaseEvent(id, 0, wave, ordinal);
    }

    private void RecordCasePacket(byte[] packet, int stage)
    {
        if (!CaseDiagnosticsActive || packet == null || packet.Length < 12 || packet[4] != 0x30) return;
        if (packet.Length < 12 + packet[6] * 48) { caseEventDrops++; return; }
        for (int i = 0; i < packet[6]; i++)
            RecordCaseEvent(BitConverter.ToUInt32(packet, 12 + i * 48), stage, -1, -1);
    }

    public static void CaseSnapshotSent(byte[] packet)
    { if (instance != null) instance.RecordCasePacket(packet, 1); }

    public static void CaseSnapshotReceived(byte[] packet)
    { if (instance != null) instance.RecordCasePacket(packet, 2); }

    public static void CaseReplicaCreated(object state, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.CaseDiagnosticsActive || !__result) return;
        Projectile projectile = probe.caseStateProjectile.GetValue(state) as Projectile;
        uint id;
        if (projectile != null && probe.caseObjectIds.TryGetValue(projectile, out id))
            probe.RecordCaseEvent(id, 3, -1, -1);
    }

    public static void CaseNativeDestruction(Projectile projectile)
    {
        RealPlayProbe probe = instance;
        uint id;
        if (probe != null && probe.CaseDiagnosticsActive && probe.caseObjectIds.TryGetValue(projectile, out id))
            probe.RecordCaseEvent(id, 4, -1, -1);
    }

    public static void CaseScriptVanish(Projectile projectile)
    {
        RealPlayProbe probe = instance;
        uint id;
        if (probe != null && probe.CaseDiagnosticsActive && probe.caseObjectIds.TryGetValue(projectile, out id))
            probe.RecordCaseEvent(id, 5, -1, -1);
    }

    public static void CaseRemoteRemove(uint id, bool tombstone)
    {
        if (instance != null) instance.RecordCaseEvent(id, tombstone ? 6 : 7, -1, -1);
    }

    public static void CaseHeapBefore(MethodBase __originalMethod, out CaseHeapScope __state)
    {
        // Struct state, no allocation on the observed path. Nothing is settled here: the
        // finalizer of this same invocation records the interval exactly once.
        __state = new CaseHeapScope();
        RealPlayProbe probe = instance;
        if (probe == null || probe.caseHeapSamples == null
            || probe.projectileCasePhase < 1 || probe.projectileCasePhase > 2) return;
        try
        {
            int method;
            if (!probe.caseHeapMethods.TryGetValue(__originalMethod, out method)) return;
            __state.method = method;
            __state.phase = probe.projectileCasePhase;
            __state.depth = probe.caseHeapNesting;
            __state.startFrame = UnityEngine.Time.frameCount;
            __state.gc = GC.CollectionCount(0);
            __state.bytes = GC.GetTotalMemory(false);
            __state.tick = Stopwatch.GetTimestamp();
            // Advanced only once the state is complete, so a failure above leaves nothing to
            // restore and no active state for the finalizer.
            __state.active = true;
            probe.caseHeapNesting++;
        }
        catch (Exception)
        {
            probe.caseHeapDrops++;
            __state.active = false;
        }
    }

    public static Exception CaseHeapFinally(CaseHeapScope __state, Exception __exception)
    {
        if (!__state.active) return __exception;
        RealPlayProbe probe = instance;
        if (probe == null) return __exception;
        try
        {
            // Single settlement point: this call's own postfixes and any other patch's have
            // run, and the sample carries the exception marker when the call is unwinding.
            probe.RecordCaseHeapSample(__state, __exception != null);
        }
        catch (Exception)
        {
            // An observer failure must not replace the native exception: count a drop.
            probe.caseHeapDrops++;
        }
        finally
        {
            probe.caseHeapNesting = __state.depth;
        }
        return __exception;
    }

    private void RecordCaseHeapSample(CaseHeapScope scope, bool exception)
    {
        // An active scope whose buffer is gone is a drop, never a silent loss, and this
        // guard also keeps an observer failure from masking the native exception.
        if (caseHeapSamples == null) { caseHeapDrops++; return; }
        if (projectileCasePhase != scope.phase) { caseHeapDrops++; return; }
        long tick = Stopwatch.GetTimestamp(), bytes = GC.GetTotalMemory(false);
        int gc = GC.CollectionCount(0), endFrame = UnityEngine.Time.frameCount;
        if (caseHeapSamples.Count >= caseHeapSamples.Capacity) { caseHeapDrops++; return; }
        caseHeapSamples.Add(new CaseHeapSample { method = scope.method, phase = scope.phase,
            frame = endFrame, startFrame = scope.startFrame, endFrame = endFrame, depth = scope.depth,
            exception = exception, startTick = scope.tick, endTick = tick, delta = bytes - scope.bytes,
            gc = gc - scope.gc, ms = (tick - scope.tick) * 1000.0 / Stopwatch.Frequency });
    }

    private void WriteProjectileCaseDiagnostics()
    {
        if (caseEvents == null) return;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "projectile-case-events.tsv")))
        {
            writer.WriteLine("id\tstage\tframe\tseconds\twave\tordinal");
            foreach (CaseEvent row in caseEvents)
                writer.WriteLine(row.id + "\t" + CaseEventNames[row.stage] + "\t" + row.frame + "\t"
                    + row.seconds.ToString("F5", CultureInfo.InvariantCulture) + "\t" + row.wave + "\t" + row.ordinal);
        }
        if (caseHeapSamples == null) return;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "projectile-case-heap.tsv")))
        {
            // Inclusive process-wide live-heap deltas, not thread allocation bytes and not
            // the labelled method's own cost: a row is settled by that invocation's
            // finalizer, so it also covers nested calls and other patches' postfixes.
            writer.WriteLine("frame\tphase\tmethod\telapsedMs\tliveHeapDeltaBytes\tgcDelta"
                + "\tstartFrame\tendFrame\tstartTick\tendTick\tdepth\texception");
            foreach (CaseHeapSample row in caseHeapSamples)
                writer.WriteLine(row.frame + "\t" + row.phase + "\t" + caseHeapNames[row.method] + "\t"
                    + row.ms.ToString("F5", CultureInfo.InvariantCulture) + "\t" + row.delta + "\t" + row.gc
                    + "\t" + row.startFrame + "\t" + row.endFrame + "\t" + row.startTick + "\t" + row.endTick
                    + "\t" + row.depth + "\t" + (row.exception ? "True" : "False"));
        }
    }
}
