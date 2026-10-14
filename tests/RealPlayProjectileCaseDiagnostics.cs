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
    public struct CaseHeapScope
    {
        public int method, phase, gc;
        public long bytes, tick;
        public bool active;
    }
    private struct CaseHeapSample
    {
        public int method, phase, frame, gc;
        public long delta;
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
    private int caseIdentityCapacity, caseEventDrops, caseHeapDrops;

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
            "HandleProjectileSnapshot", "CreateRemoteProjectile", "TickTeammateShots", "RefreshResourceTelemetry" })
        {
            MethodInfo method = AccessTools.Method(product, name);
            if (method == null) throw new MissingMethodException("Projectile allocation observer: " + name);
            caseHeapMethods.Add(method, caseHeapNames.Count);
            caseHeapNames.Add(name);
            observation.Patch(method,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "CaseHeapBefore"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "CaseHeapAfter"));
        }
    }

    private void PrepareProjectileCaseDiagnostics(int count, int seconds)
    {
        caseIdentityCapacity = count * ((int)Math.Ceiling(seconds / 3.25) + 1) + 256;
        caseEventMask = new Dictionary<uint, int>(caseIdentityCapacity);
        caseEvents = new List<CaseEvent>(caseIdentityCapacity * CaseEventNames.Length);
        caseObjectIds = Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (caseHeapEnabled) caseHeapSamples = new List<CaseHeapSample>(200000);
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
        __state = new CaseHeapScope();
        RealPlayProbe probe = instance;
        int method;
        if (probe == null || probe.caseHeapSamples == null || probe.projectileCasePhase < 1
            || probe.projectileCasePhase > 2 || !probe.caseHeapMethods.TryGetValue(__originalMethod, out method)) return;
        __state.method = method;
        __state.phase = probe.projectileCasePhase;
        __state.gc = GC.CollectionCount(0);
        __state.bytes = GC.GetTotalMemory(false);
        __state.tick = Stopwatch.GetTimestamp();
        __state.active = true;
    }

    public static void CaseHeapAfter(CaseHeapScope __state)
    {
        if (!__state.active) return;
        long tick = Stopwatch.GetTimestamp(), bytes = GC.GetTotalMemory(false);
        int gc = GC.CollectionCount(0);
        RealPlayProbe probe = instance;
        if (probe == null || probe.projectileCasePhase != __state.phase) return;
        if (probe.caseHeapSamples.Count >= probe.caseHeapSamples.Capacity) { probe.caseHeapDrops++; return; }
        probe.caseHeapSamples.Add(new CaseHeapSample { method = __state.method, phase = __state.phase,
            frame = UnityEngine.Time.frameCount, delta = bytes - __state.bytes, gc = gc - __state.gc,
            ms = (tick - __state.tick) * 1000.0 / Stopwatch.Frequency });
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
            // Inclusive process-wide live-heap deltas, not thread allocation bytes.
            // GC-crossing intervals and nested methods must not be summed as allocations.
            writer.WriteLine("frame\tphase\tmethod\telapsedMs\tliveHeapDeltaBytes\tgcDelta");
            foreach (CaseHeapSample row in caseHeapSamples)
                writer.WriteLine(row.frame + "\t" + row.phase + "\t" + caseHeapNames[row.method] + "\t"
                    + row.ms.ToString("F5", CultureInfo.InvariantCulture) + "\t" + row.delta + "\t" + row.gc);
        }
    }
}
