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
        public int method, phase, gc, depth, startFrame, spawnFlag;
        public long bytes, tick;
        // Observer-own pre-tick boundary, taken after the scope is accepted and before the
        // existing heap read: prefixTick..tick is the observer's own pre-tick cost, not the
        // labelled method's work. Zero on a rejected scope.
        public long prefixTick;
        public bool active, heapSampled;
    }
    // The published columns keep their meaning; start/end frame and tick, depth and the
    // exception marker are the audit fields for that boundary. heapSampled says whether
    // the live-heap delta is a real sample at all, and spawnFlag carries the native
    // creation entry's own typed ignoresPools value (0: not that entry).
    private struct CaseHeapSample
    {
        public int method, phase, frame, gc, startFrame, endFrame, depth, spawnFlag;
        public bool exception, heapSampled;
        public long delta, startTick, endTick;
        // Observer-own boundaries around the existing heap read only: prefixTick..startTick
        // head and endTick..finalTick tail. They exclude the earlier gate and GC count and all
        // later capacity/Add or Harmony overhead, and carry no label cost of their own.
        public long prefixTick, finalTick;
        public double ms;
    }
    private Dictionary<uint, int> caseEventMask;
    private List<CaseEvent> caseEvents;
    private List<CaseHeapSample> caseHeapSamples;
    private readonly Dictionary<MethodBase, int> caseHeapMethods = new Dictionary<MethodBase, int>();
    private readonly List<string> caseHeapNames = new List<string>();
    // true: the interval also carries a live-heap delta. false: the native creation
    // points keep the clock and the GC boundary only and publish no allocation number.
    private readonly List<bool> caseHeapSampled = new List<bool>();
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
            ObserveCaseHeapMethod(observation, method, name, true, "CaseHeapBefore");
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
        ObserveCaseHeapMethod(observation, spawned, "AIBulletBank.BulletSpawnedHandler", true, "CaseHeapBefore");
        // Low-level native creation points, resolved by their exact declared signature so a
        // missing or ambiguous overload fails loudly instead of being guessed by name.
        // These three keep the clock and the GC boundary and read no live-heap number: a
        // pooled borrow and a fresh instance are told apart by their recorded call
        // interval, not by reading a pool counter, and a call that returns nothing is still
        // exactly one call record. An unsampled interval is published as NA, never as a
        // zero that would read as measured allocations. The rows are call records: they
        // claim neither cost-free observation, nor a GC pause, nor a fix.
        ObserveCaseHeapMethod(observation, DeclaredMethod(typeof(SpawnManager), "Spawn", new Type[] {
            typeof(UnityEngine.GameObject), typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion),
            typeof(UnityEngine.Transform), typeof(bool) }),
            "SpawnManager.Spawn", false, "CaseHeapSpawnBefore");
        ObserveCaseHeapMethod(observation, DeclaredMethod(typeof(PathologicalGames.PrefabPool), "SpawnInstance",
            new Type[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion) }),
            "PrefabPool.SpawnInstance", false, "CaseHeapBefore");
        ObserveCaseHeapMethod(observation, DeclaredMethod(typeof(PathologicalGames.PrefabPool), "SpawnNew",
            new Type[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion) }),
            "PrefabPool.SpawnNew", false, "CaseHeapBefore");
        // The reflection transport that really runs between the end of TickProjectileSync and
        // the start of RefreshResourceTelemetry. Both are private exact declared members
        // resolved by signature: a missing or ambiguous one fails loudly instead of being
        // guessed. They are timing and GC-boundary recorders only (heapSampled=false, delta
        // NA) and read no live-heap number, so this names the interval without claiming a
        // cost-free call, a thread allocation or a GC pause. SendReflectionTransportPacket is
        // one shared send entry reached by the Hello, Offer, Accept and ACK paths; installing
        // it does not make Flush a unique send path and does not re-scope the #17 business.
        ObserveCaseHeapMethod(observation, DeclaredMethod(product, "TickProjectileReflectionTransport", Type.EmptyTypes),
            "TickProjectileReflectionTransport", false, "CaseHeapBefore");
        ObserveCaseHeapMethod(observation, DeclaredMethod(product, "SendReflectionTransportPacket",
            new Type[] { DeclaredNestedType(product, "ReflectionTransportPeer"), typeof(byte[]) }),
            "SendReflectionTransportPacket", false, "CaseHeapBefore");
    }

    // The transport peer is a real private nested type of the product, so it is resolved as
    // that declared nested type by name and never copied from whichever overload is found
    // first. Zero or several declarations are refused, so an added same-name overload with a
    // different first parameter cannot be silently observed instead of the real member.
    // The lookup asks for public and non-public nested types explicitly: a public-only or
    // non-public-only query would each miss a real declaration. GetNestedTypes returns only
    // the nested types this type declares, so Public | NonPublic is the clear, complete
    // enumeration of them and needs no wider binding-flag set.
    private static Type DeclaredNestedType(Type owner, string name)
    {
        Type match = null;
        foreach (Type nested in owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (nested.Name != name) continue;
            if (match != null)
                throw new AmbiguousMatchException("Projectile allocation observer: nested type "
                    + owner.FullName + "." + name);
            match = nested;
        }
        if (match == null)
            throw new MissingMethodException("Projectile allocation observer: nested type "
                + owner.FullName + "." + name);
        return match;
    }

    // Exact declared-signature lookup for a native creation point: zero or several matches
    // are refused, and no overload is picked by name or by order of discovery.
    private static MethodInfo DeclaredMethod(Type type, string name, Type[] signature)
    {
        MethodInfo match = null;
        foreach (MethodInfo candidate in AccessTools.GetDeclaredMethods(type))
        {
            if (candidate.Name != name) continue;
            ParameterInfo[] parameters = candidate.GetParameters();
            if (parameters.Length != signature.Length) continue;
            bool exact = true;
            for (int i = 0; i < signature.Length; i++)
                if (parameters[i].ParameterType != signature[i]) { exact = false; break; }
            if (!exact) continue;
            if (match != null)
                throw new AmbiguousMatchException("Projectile allocation observer: " + type.FullName + "." + name);
            match = candidate;
        }
        if (match == null)
            throw new MissingMethodException("Projectile allocation observer: " + type.FullName + "." + name);
        return match;
    }

    // One prefix and one finalizer per observed method, and no postfix: the finalizer is
    // the only place that settles an interval, so no invocation can be recorded twice. The
    // native creation entry keeps that same settlement point but needs its own prefix: the
    // typed ignoresPools argument exists only on that one signature, and a parameter the
    // other observed methods do not declare would fail to bind on them.
    private void ObserveCaseHeapMethod(Harmony observation, MethodInfo method, string name, bool heapSampled,
        string prefix)
    {
        caseHeapMethods.Add(method, caseHeapNames.Count);
        caseHeapNames.Add(name);
        caseHeapSampled.Add(heapSampled);
        observation.Patch(method,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), prefix),
            finalizer: new HarmonyMethod(typeof(RealPlayProbe), "CaseHeapFinally"));
    }

    private void PrepareProjectileCaseDiagnostics(int count, int seconds)
    {
        // The identity capacity has to cover the load that really runs.  The legacy schedule
        // fits count * (seconds/3.25 + 1) waves; the deterministic overlap schedule always
        // dispatches its fixed wave count regardless of the wall-clock seconds, so deriving
        // the capacity from seconds alone would under-size it and turn a real run's events
        // into counted drops.  The plan is asked for its own total in both modes.
        ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create(waveMode, count, seconds);
        long waves = plan.Overlaps ? plan.waves : (long)Math.Ceiling(seconds / 3.25) + 1;
        long expected = (long)count * waves;
        if (expected < 0 || expected > int.MaxValue - 256)
            throw new InvalidOperationException("Projectile case identity capacity overflow.");
        caseIdentityCapacity = (int)expected + 256;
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
        // #246（Revision 135）：0x30 头 12→16B；id 记录自 16 起（[12..15] 源时刻）。
        if (!CaseDiagnosticsActive || packet == null || packet.Length < 16 || packet[4] != 0x30) return;
        int count, next, step;
        if (!ProjectileObservationIds(packet,out count,out next,out step)) { caseEventDrops++; return; }
        for (int i = 0; i < count; i++)
            RecordCaseEvent(BitConverter.ToUInt32(packet,i == 0 ? 16 : next + (i - 1) * step), stage, -1, -1);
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
            // Taken only once this scope is accepted, before the existing live-heap read, so a
            // rejected or detached call never reads the new clock either.
            __state.prefixTick = Stopwatch.GetTimestamp();
            // The process-wide live-heap read stays on the high-level methods. The native
            // creation points are timing and GC-boundary recorders: they never call
            // GC.GetTotalMemory, so their delta stays unpublished instead of a fake zero.
            __state.heapSampled = probe.caseHeapSampled[method];
            if (__state.heapSampled) __state.bytes = GC.GetTotalMemory(false);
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

    // The one native creation entry whose own typed argument selects the route: false is
    // the pooled borrow, true is the survival path that ignores the pools. It is bound by
    // index (__4) so a future rename of that parameter in the game assembly cannot silently
    // drop the flag, and it is still settled by the shared, single finalizer.
    public static void CaseHeapSpawnBefore(MethodBase __originalMethod, bool __4, out CaseHeapScope __state)
    {
        CaseHeapBefore(__originalMethod, out __state);
        if (__state.active) __state.spawnFlag = __4 ? 2 : 1;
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
        long tick = Stopwatch.GetTimestamp(), bytes = 0;
        if (scope.heapSampled) bytes = GC.GetTotalMemory(false);
        int gc = GC.CollectionCount(0), endFrame = UnityEngine.Time.frameCount;
        // Observer-own read span, not its whole settlement cost: tick precedes the existing heap
        // read, finalTick follows the GC count and frame read, so the span covers just those reads
        // and not the later capacity check, the Add, the finally nesting restore or the Harmony wrapper.
        long finalTick = Stopwatch.GetTimestamp();
        if (caseHeapSamples.Count >= caseHeapSamples.Capacity) { caseHeapDrops++; return; }
        caseHeapSamples.Add(new CaseHeapSample { method = scope.method, phase = scope.phase,
            frame = endFrame, startFrame = scope.startFrame, endFrame = endFrame, depth = scope.depth,
            exception = exception, startTick = scope.tick, endTick = tick, prefixTick = scope.prefixTick,
            finalTick = finalTick,
            delta = scope.heapSampled ? bytes - scope.bytes : 0, heapSampled = scope.heapSampled,
            spawnFlag = scope.spawnFlag, gc = gc - scope.gc,
            ms = (tick - scope.tick) * 1000.0 / Stopwatch.Frequency });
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
            // finalizer, so it also covers nested calls and other patches' postfixes. The
            // appending columns say whether that delta is a real sample at all and, for the
            // native creation entry, its typed ignoresPools value, so an unsampled row
            // publishes NA instead of a zero that would read as measured allocations. The
            // last four columns are appended after the original 14, whose semantics and order
            // are unchanged: prefixTick/finalTick are the observer's own pre/post boundaries
            // on the same Stopwatch clock as startTick/endTick, and the two derived
            // milliseconds name the observer's own untimed head and tail. They are observer
            // overhead, not thread allocation, not the labelled method's cost and not GC pause.
            writer.WriteLine("frame\tphase\tmethod\telapsedMs\tliveHeapDeltaBytes\tgcDelta"
                + "\tstartFrame\tendFrame\tstartTick\tendTick\tdepth\texception\theapSampled\tignoresPools"
                + "\tprefixTick\tfinalTick\tprefixMs\ttailMs");
            foreach (CaseHeapSample row in caseHeapSamples)
                writer.WriteLine(row.frame + "\t" + row.phase + "\t" + caseHeapNames[row.method] + "\t"
                    + row.ms.ToString("F5", CultureInfo.InvariantCulture) + "\t"
                    + (row.heapSampled ? row.delta.ToString(CultureInfo.InvariantCulture) : "NA") + "\t" + row.gc
                    + "\t" + row.startFrame + "\t" + row.endFrame + "\t" + row.startTick + "\t" + row.endTick
                    + "\t" + row.depth + "\t" + (row.exception ? "True" : "False")
                    + "\t" + (row.heapSampled ? "true" : "false")
                    + "\t" + (row.spawnFlag == 2 ? "true" : row.spawnFlag == 1 ? "false" : "unknown")
                    + "\t" + row.prefixTick + "\t" + row.finalTick + "\t"
                    + ((row.startTick - row.prefixTick) * 1000.0 / Stopwatch.Frequency)
                        .ToString("F5", CultureInfo.InvariantCulture) + "\t"
                    + ((row.finalTick - row.endTick) * 1000.0 / Stopwatch.Frequency)
                        .ToString("F5", CultureInfo.InvariantCulture));
        }
    }
}
