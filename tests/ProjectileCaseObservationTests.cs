using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using UnityEngine;

// Unity, the patched plugin and the native bullet bank are stand-ins for this offline
// host. The observed members are extracted verbatim from tests/RealPlayProjectileCases.cs
// and tests/RealPlayProjectileCaseDiagnostics.cs by the runner, and the patches are
// installed by the real Harmony library. Nothing here measures Unity, the game or a
// native frame.
namespace UnityEngine
{
    public static class Time
    {
        public static int frameCountValue;
        public static float realtimeSinceStartup;
        // One-shot fault injection: the next frame-counter read throws, so an observer
        // failure can be forced inside the prefix or inside the finalizer.
        public static bool frameCountFault;
        public static int frameCount
        {
            get
            {
                if (frameCountFault)
                {
                    frameCountFault = false;
                    throw new InvalidOperationException("fixture frame counter failure");
                }
                return frameCountValue;
            }
            set { frameCountValue = value; }
        }
    }
    public static class Application { public static int targetFrameRate = 60; }
    public static class JsonUtility
    {
        // Public fields only, invariant formatting: the same contract the real evidence
        // class relies on, so a field missing from that class cannot hide behind this stub.
        public static string ToJson(object value, bool prettyPrint)
        {
            StringBuilder text = new StringBuilder("{");
            bool first = true;
            foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!first) text.Append(',');
                first = false;
                object cell = field.GetValue(value);
                text.Append('"').Append(field.Name).Append("\":");
                if (cell is string) text.Append('"').Append(cell).Append('"');
                else if (cell is bool) text.Append(((bool)cell) ? "true" : "false");
                else text.Append(Convert.ToString(cell, CultureInfo.InvariantCulture));
            }
            return text.Append('}').ToString();
        }
    }
}
namespace Brave.BulletScript { public sealed class Bullet { } }
public sealed class Projectile { }
public sealed class AIBulletBank
{
    // The native creation entry the case fixture calls on a real enemy bullet bank. Only
    // its declaring type and name matter to the observer installer; the real member is
    // `System.Void AIBulletBank::BulletSpawnedHandler(Brave.BulletScript.Bullet)`.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void BulletSpawnedHandler(Brave.BulletScript.Bullet bullet) { }
}
namespace EtgMultiplayer
{
    public sealed class NetworkProjectile { public Projectile projectile; }
    public sealed class EtgMultiplayerPlugin
    {
        public static Action updateBody, tickRemoteBody;
        public static Exception snapshotFault;
        public static Projectile remote = new Projectile();
        public static int tickRemoteCalls;
        // Patch targets: the names and the parameter names mirror the product members the
        // observer resolves, including the state field the replica postfix reads.
        // The caller can be JITted before it installs Harmony; keep patch targets as calls.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Update() { if (updateBody != null) updateBody(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PumpReceive() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickProjectileSync(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleProjectileSnapshot(byte[] packet) { if (snapshotFault != null) throw snapshotFault; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool CreateRemoteProjectile(NetworkProjectile state) { state.projectile = remote; return true; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickTeammateShots(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RefreshResourceTelemetry() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template,
            byte module, byte variant) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnNetworkProjectileDestroyed(Projectile projectile) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RemoveHostProjectile(uint id) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickRemoteProjectiles() { tickRemoteCalls++; if (tickRemoteBody != null) tickRemoteBody(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleProjectileRemove(byte[] packet) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DestroyRemoteProjectile(uint id, bool tombstone) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool BroadcastWorldPacket(byte[] packet) { return true; }
        // Unpatched drivers: these names are not part of the observed set, so they add no
        // sample of their own and only the patched member they call is measured.
        public void RunUpdate() { Update(); }
        public void RunPumpReceive() { PumpReceive(); }
        public void RunTickProjectileSync() { TickProjectileSync(1f / 60f); }
        public void RunHandleProjectileSnapshot(byte[] packet) { HandleProjectileSnapshot(packet); }
        public bool RunCreateRemoteProjectile(NetworkProjectile state) { return CreateRemoteProjectile(state); }
        public void RunTickTeammateShots() { TickTeammateShots(1f / 60f); }
        public void RunRefreshResourceTelemetry() { RefreshResourceTelemetry(); }
        public void RunRegisterHostProjectile(Projectile projectile)
        { RegisterHostProjectile(projectile, 1, 0, 1, 0, 0); }
        public void RunOnNetworkProjectileDestroyed(Projectile projectile) { OnNetworkProjectileDestroyed(projectile); }
        public void RunRemoveHostProjectile(uint id) { RemoveHostProjectile(id); }
        public void RunTickRemoteProjectiles() { TickRemoteProjectiles(); }
        public void RunHandleProjectileRemove(byte[] packet) { HandleProjectileRemove(packet); }
        public void RunDestroyRemoteProjectile(uint id, bool tombstone) { DestroyRemoteProjectile(id, tombstone); }
    }
}
public sealed partial class RealPlayProbe
{
    private static RealPlayProbe instance;
    private string output;
    private string role = "A";
    private readonly Dictionary<string, string> fixtureArguments = new Dictionary<string, string>();
    private readonly Dictionary<string, object> fixtureFields = new Dictionary<string, object>();
    private static int checks, failures, cases;
    private static string scratch, selectedCase = "all";
    private static Harmony harmony;
    private static EtgMultiplayer.EtgMultiplayerPlugin plugin;
    private static readonly string[] ObservedNames = {
        "Update", "PumpReceive", "TickProjectileSync", "HandleProjectileSnapshot",
        "CreateRemoteProjectile", "TickTeammateShots", "RefreshResourceTelemetry",
        "RegisterHostProjectile", "OnNetworkProjectileDestroyed", "RemoveHostProjectile",
        "TickRemoteProjectiles", "HandleProjectileRemove", "DestroyRemoteProjectile",
        "AIBulletBank.BulletSpawnedHandler"
    };
    private static readonly string[] CaseNames = {
        "allocation-off-records-no-heap-sample", "allocation-on-observes-exact-method-set",
        "one-audit-sample-per-observed-call", "nested-calls-report-depth-and-restore-nesting",
        "native-exception-propagates-and-is-marked", "observer-failure-is-a-visible-drop",
        "cross-frame-interval-keeps-its-own-frames", "heap-capacity-drops-are-counted",
        "phase-gate-stops-recording-without-silence", "frame-table-keeps-columns-and-counts-overflow",
        "detached-probe-records-nothing"
    };
    private static readonly Action[] CaseBodies = {
        AllocationOff, AllocationOn, SampleShape, Nested, NativeException, ObserverFailure,
        CrossFrame, HeapCapacity, PhaseGate, FrameSamples, DetachedProbe
    };

    private string Arg(string name)
    { string value; return fixtureArguments.TryGetValue(name, out value) ? value : null; }

    private T Field<T>(string name)
    { object value; return fixtureFields.TryGetValue(name, out value) ? (T)value : default(T); }

    private static void Require(bool condition, string text)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(text);
    }

    private static void Case(string name, Action body)
    {
        cases++;
        try { body(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
    }

    public static int Main(string[] args)
    {
        // Harmony and MonoMod live beside the game, not beside this exe, and no Harmony type
        // may be JIT'd before this resolver is registered.
        string core = args.Length > 0 ? args[0] : null;
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            if (core == null) return null;
            string path = Path.Combine(core, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run(args);
    }

    private static int Run(string[] args)
    {
        scratch = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "etgm-projectile-case-observation");
        if (args.Length > 2) selectedCase = args[2];
        if (!Directory.Exists(scratch)) Directory.CreateDirectory(scratch);
        if (selectedCase == "list")
        {
            foreach (string name in CaseNames) Console.WriteLine(name);
            return 0;
        }
        for (int i = 0; i < CaseNames.Length; i++)
        {
            if (selectedCase != "all" && selectedCase != CaseNames[i]) continue;
            Case(CaseNames[i], CaseBodies[i]);
        }
        Console.WriteLine("PROJECTILE_CASE_OBSERVATION cases=" + cases + " checks=" + checks + " failures=" + failures
            + " harmony=1 unity=0 native=false case=" + selectedCase);
        return failures == 0 ? 0 : 1;
    }

    private static MethodInfo PluginMethod(string name)
    { return AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), name); }

    private static MethodInfo BankMethod()
    { return AccessTools.Method(typeof(AIBulletBank), "BulletSpawnedHandler"); }

    private static bool HasPatch(MethodBase method, string handler, HarmonyPatchType type, string owner)
    {
        Patches patches = Harmony.GetPatchInfo(method);
        if (patches == null) return false;
        foreach (Patch patch in PatchSide(patches, type))
            if (patch.owner == owner && patch.PatchMethod.Name == handler) return true;
        return false;
    }

    private static int OwnedPatchCount(MethodBase method, HarmonyPatchType type, string owner)
    {
        Patches patches = Harmony.GetPatchInfo(method);
        if (patches == null) return 0;
        int count = 0;
        foreach (Patch patch in PatchSide(patches, type)) if (patch.owner == owner) count++;
        return count;
    }

    private static IEnumerable<Patch> PatchSide(Patches patches, HarmonyPatchType type)
    {
        return type == HarmonyPatchType.Prefix ? (IEnumerable<Patch>)patches.Prefixes
            : type == HarmonyPatchType.Postfix ? patches.Postfixes : patches.Finalizers;
    }

    // The lifecycle observer reads the count and nonzero IDs from each 48-byte record.
    private static byte[] Packet(byte count)
    {
        byte[] packet = new byte[12 + count * 48];
        packet[4] = 0x30;
        packet[6] = count;
        for (int i = 0; i < count; i++)
            BitConverter.GetBytes((uint)(i + 1)).CopyTo(packet, 12 + i * 48);
        return packet;
    }

    private static RealPlayProbe Fresh(bool allocation)
    {
        RealPlayProbe probe = new RealPlayProbe();
        probe.output = scratch;
        probe.role = "A";
        probe.projectileCaseName = "offline-" + (allocation ? "allocation" : "lifecycle");
        if (allocation) probe.fixtureArguments["-etgm-projectile-allocation"] = "true";
        probe.fixtureFields["hostProjectileIds"] = new Dictionary<Projectile, uint>();
        plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.snapshotFault = null;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteCalls = 0;
        Time.frameCountFault = false;
        instance = probe;
        return probe;
    }

    private static void DriveObserved()
    {
        plugin.RunUpdate();
        plugin.RunPumpReceive();
        plugin.RunTickProjectileSync();
        plugin.RunHandleProjectileSnapshot(Packet(0));
        plugin.RunCreateRemoteProjectile(new EtgMultiplayer.NetworkProjectile());
        plugin.RunTickTeammateShots();
        plugin.RunRefreshResourceTelemetry();
        plugin.RunRegisterHostProjectile(new Projectile());
        plugin.RunOnNetworkProjectileDestroyed(new Projectile());
        plugin.RunRemoveHostProjectile(7);
        plugin.RunTickRemoteProjectiles();
        plugin.RunHandleProjectileRemove(Packet(0));
        plugin.RunDestroyRemoteProjectile(8, true);
        new AIBulletBank().BulletSpawnedHandler(new Brave.BulletScript.Bullet());
    }

    private static void ResetSamples(RealPlayProbe probe)
    {
        probe.caseHeapSamples = new List<CaseHeapSample>(200000);
        probe.caseHeapDrops = 0;
        probe.caseHeapNesting = 0;
    }

    private static void AllocationOff()
    {
        RealPlayProbe probe = Fresh(false);
        harmony = new Harmony("etgm.tests.projectile-case-observation.off");
        probe.InstallProjectileCaseDiagnostics(harmony);
        Require(!probe.caseHeapEnabled && probe.caseHeapSamples == null,
            "allocation off leaves no heap observation buffer");
        Require(probe.caseHeapNames.Count == 0 && probe.caseHeapMethods.Count == 0,
            "allocation off registers no allocation method");
        Require(OwnedPatchCount(PluginMethod("Update"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("Update"), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("TickRemoteProjectiles"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(BankMethod(), HarmonyPatchType.Finalizer, harmony.Id) == 0,
            "allocation off installs no heap patch on the observed methods");
        Require(HasPatch(PluginMethod("OnNetworkProjectileDestroyed"), "CaseNativeDestruction",
                HarmonyPatchType.Prefix, harmony.Id)
            && HasPatch(PluginMethod("CreateRemoteProjectile"), "CaseReplicaCreated",
                HarmonyPatchType.Postfix, harmony.Id),
            "allocation off keeps the lifecycle observer installed");
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        Require(probe.caseHeapSamples == null, "allocation off preallocates no heap observation");
        probe.projectileCasePhase = 2;
        plugin.RunUpdate();
        plugin.RunTickRemoteProjectiles();
        plugin.RunRefreshResourceTelemetry();
        plugin.RunHandleProjectileSnapshot(Packet(1));
        new AIBulletBank().BulletSpawnedHandler(new Brave.BulletScript.Bullet());
        Require(probe.caseHeapSamples == null && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "allocation off records no heap sample for observed methods");
        Require(probe.caseEventMask.Count == 1 && probe.caseEventMask.ContainsKey(1u),
            "allocation off still records the lifecycle observation for a valid world ID");
        probe.WriteProjectileCaseDiagnostics();
        Require(File.Exists(Path.Combine(scratch, "projectile-case-events.tsv"))
            && !File.Exists(Path.Combine(scratch, "projectile-case-heap.tsv")),
            "allocation off writes the lifecycle table only");
        harmony.UnpatchSelf();
    }

    private static void AllocationOn()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.on");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        Require(typeof(CaseHeapScope).IsValueType, "the heap scope is a non-allocating struct");
        Require(probe.caseHeapEnabled && probe.caseHeapSamples != null && probe.caseHeapSamples.Capacity == 200000,
            "allocation on preallocates the bounded sample list");
        Require(String.Join(",", probe.caseHeapNames.ToArray()) == String.Join(",", ObservedNames),
            "the observed method set is exactly " + String.Join(",", probe.caseHeapNames.ToArray()));
        Require(probe.caseHeapMethods.Count == ObservedNames.Length, "every observed method has an index");
        foreach (string name in ObservedNames)
        {
            MethodInfo method = name.StartsWith("AIBulletBank.", StringComparison.Ordinal)
                ? BankMethod() : PluginMethod(name);
            Require(HasPatch(method, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id)
                && HasPatch(method, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id)
                && OwnedPatchCount(method, HarmonyPatchType.Finalizer, harmony.Id) == 1,
                "one heap prefix and exactly one settlement finalizer installed on " + name);
        }
        Require(OwnedPatchCount(PluginMethod("Update"), HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("TickRemoteProjectiles"), HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("HandleProjectileSnapshot"), HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(PluginMethod("CreateRemoteProjectile"), HarmonyPatchType.Postfix, harmony.Id) == 1
            && HasPatch(PluginMethod("CreateRemoteProjectile"), "CaseReplicaCreated",
                HarmonyPatchType.Postfix, harmony.Id),
            "the heap observer installs no postfix; the only owned postfix is the lifecycle replica hook");
    }

    private static void SampleShape()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 100;
        DriveObserved();
        Require(probe.caseHeapSamples.Count == ObservedNames.Length,
            "one heap sample per observed call, got " + probe.caseHeapSamples.Count);
        Require(probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "no heap sample was dropped and nesting was restored");
        List<string> seen = new List<string>();
        foreach (CaseHeapSample sample in probe.caseHeapSamples)
        {
            seen.Add(probe.caseHeapNames[sample.method]);
            Require(!sample.exception && sample.depth == 0 && sample.startFrame == 100 && sample.endFrame == 100
                && sample.frame == 100 && sample.endTick >= sample.startTick && sample.ms >= 0,
                "audit fields of the sample for " + probe.caseHeapNames[sample.method]);
        }
        Require(String.Join(",", seen.ToArray()) == String.Join(",", ObservedNames),
            "the recorded coverage is exactly the observed set in call order");
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == ObservedNames.Length + 1, "the heap table has one row per recorded sample");
        Require(rows[0] == "frame\tphase\tmethod\telapsedMs\tliveHeapDeltaBytes\tgcDelta"
            + "\tstartFrame\tendFrame\tstartTick\tendTick\tdepth\texception",
            "the heap table keeps its published columns and appends the audit columns");
        string[] cells = rows[rows.Length - 1].Split('\t');
        long startTick, endTick;
        Require(cells.Length == 12 && cells[0] == "100" && cells[2] == "AIBulletBank.BulletSpawnedHandler"
            && cells[6] == "100" && cells[7] == "100" && cells[10] == "0" && cells[11] == "False"
            && Int64.TryParse(cells[8], out startTick) && Int64.TryParse(cells[9], out endTick)
            && endTick >= startTick,
            "the native bank row carries its real frame, both ticks, depth and exception marker");
    }

    private static void Nested()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 200;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteBody = delegate {
            Require(instance.caseHeapNesting == 2, "nesting counted two levels inside the middle call");
            plugin.RunRegisterHostProjectile(new Projectile());
        };
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = delegate {
            Require(instance.caseHeapNesting == 1, "nesting counted one level inside the outer call");
            plugin.RunTickRemoteProjectiles();
        };
        plugin.RunUpdate();
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteBody = null;
        Require(probe.caseHeapSamples.Count == 3, "three nested observed calls settled exactly once each");
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "RegisterHostProjectile"
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "TickRemoteProjectiles"
            && probe.caseHeapNames[probe.caseHeapSamples[2].method] == "Update",
            "samples are settled in the order the calls completed");
        CaseHeapSample inner = probe.caseHeapSamples[0];
        CaseHeapSample middle = probe.caseHeapSamples[1];
        CaseHeapSample outer = probe.caseHeapSamples[2];
        Require(inner.depth == 2 && middle.depth == 1 && outer.depth == 0,
            "every scope records its own nesting depth");
        Require(outer.startTick <= middle.startTick && middle.startTick <= inner.startTick
            && inner.endTick <= middle.endTick && middle.endTick <= outer.endTick,
            "each nested interval is contained in the interval that called it");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored after nested calls");
    }

    private static void NativeException()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 300;
        Exception fault = new InvalidOperationException("offline native snapshot failure");
        EtgMultiplayer.EtgMultiplayerPlugin.snapshotFault = fault;
        bool propagated = false;
        try { plugin.RunHandleProjectileSnapshot(Packet(0)); }
        catch (InvalidOperationException error) { propagated = ReferenceEquals(error, fault); }
        Require(propagated, "the native exception object propagates unchanged through prefix and finalizer");
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapSamples[0].exception
            && probe.caseHeapNames[probe.caseHeapSamples[0].method] == "HandleProjectileSnapshot"
            && probe.caseHeapSamples[0].depth == 0 && probe.caseHeapSamples[0].startFrame == 300
            && probe.caseHeapSamples[0].endFrame == 300,
            "the unwinding call is recorded once, with frames, depth and the exception marker");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored by the finalizer");
        CaseHeapScope idle = new CaseHeapScope();
        Require(ReferenceEquals(CaseHeapFinally(idle, fault), fault) && probe.caseHeapSamples.Count == 1,
            "an inactive scope returns the native exception unchanged and records nothing");
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = delegate {
            try { plugin.RunHandleProjectileSnapshot(Packet(0)); } catch (InvalidOperationException) { }
        };
        plugin.RunUpdate();
        EtgMultiplayer.EtgMultiplayerPlugin.updateBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.snapshotFault = null;
        Require(probe.caseHeapSamples.Count == 3
            && probe.caseHeapSamples[1].exception && probe.caseHeapSamples[1].depth == 1
            && !probe.caseHeapSamples[2].exception && probe.caseHeapSamples[2].depth == 0
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "HandleProjectileSnapshot"
            && probe.caseHeapNames[probe.caseHeapSamples[2].method] == "Update",
            "a handled nested native fault is marked on the inner scope only");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored after an exceptional nested call");
    }

    private static void ObserverFailure()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 600;
        // A prefix failure must not change the observed call and must leave no stale state.
        int before = EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteCalls;
        Time.frameCountFault = true;
        plugin.RunTickRemoteProjectiles();
        Require(EtgMultiplayer.EtgMultiplayerPlugin.tickRemoteCalls == before + 1,
            "an observer failure in the prefix did not stop the observed call");
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "an observer failure in the prefix is one visible drop with no stale nesting");
        // A finalizer failure must not replace the native exception, and it still has to
        // restore that scope's nesting level.
        Exception fault = new InvalidOperationException("offline observer failure");
        CaseHeapScope scope;
        CaseHeapBefore(PluginMethod("TickRemoteProjectiles"), out scope);
        Require(scope.active && probe.caseHeapNesting == 1, "the directly driven prefix returned an active scope");
        Time.frameCountFault = true;
        Require(ReferenceEquals(CaseHeapFinally(scope, fault), fault),
            "an observer failure in the finalizer cannot replace the native exception");
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 2 && probe.caseHeapNesting == 0,
            "the failed interval is a visible drop and its nesting level is restored");
        // An active scope whose sample buffer is gone must be counted as a drop.
        CaseHeapBefore(PluginMethod("TickRemoteProjectiles"), out scope);
        Require(scope.active, "the prefix returned an active scope before the buffer was removed");
        probe.caseHeapSamples = null;
        Require(CaseHeapFinally(scope, null) == null && probe.caseHeapDrops == 3 && probe.caseHeapNesting == 0,
            "an active scope with no sample buffer is a visible drop, not a silent loss");
        probe.caseHeapSamples = new List<CaseHeapSample>(200000);
        Require(probe.caseHeapSamples.Count == 0, "the sample buffer is restored for the remaining cases");
    }

    private static void CrossFrame()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        MethodBase update = PluginMethod("Update");
        Time.frameCount = 400;
        CaseHeapScope outer, inner;
        CaseHeapBefore(update, out outer);
        Require(outer.active && outer.depth == 0 && probe.caseHeapNesting == 1,
            "the prefix returned the outermost active state");
        CaseHeapBefore(update, out inner);
        Require(inner.active && inner.depth == 1 && probe.caseHeapNesting == 2,
            "a nested prefix returns its own state, not a shared one");
        Time.frameCount = 403;
        CaseHeapFinally(inner, null);
        Require(probe.caseHeapNesting == 1, "the inner finalizer restores the previous nesting level");
        Time.frameCount = 405;
        CaseHeapFinally(outer, null);
        Require(probe.caseHeapNesting == 0, "the outer finalizer restores the outermost level");
        Require(probe.caseHeapSamples.Count == 2, "each directly driven interval was settled exactly once");
        CaseHeapSample innerRow = probe.caseHeapSamples[0], outerRow = probe.caseHeapSamples[1];
        Require(innerRow.startFrame == 400 && innerRow.endFrame == 403 && innerRow.frame == 403
            && innerRow.depth == 1 && !innerRow.exception && innerRow.endTick >= innerRow.startTick,
            "the nested interval keeps its own start and end frame and tick");
        Require(outerRow.startFrame == 400 && outerRow.endFrame == 405 && outerRow.frame == 405
            && outerRow.depth == 0 && !outerRow.exception && outerRow.endTick >= outerRow.startTick,
            "a cross-frame interval keeps its own start and end frame and tick");
    }

    private static void HeapCapacity()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        probe.caseHeapSamples = new List<CaseHeapSample>(2);
        Time.frameCount = 500;
        plugin.RunUpdate();
        plugin.RunPumpReceive();
        plugin.RunTickProjectileSync();
        plugin.RunRefreshResourceTelemetry();
        plugin.RunTickRemoteProjectiles();
        Require(probe.caseHeapSamples.Count == 2 && probe.caseHeapDrops == 3,
            "the bounded sample list keeps two intervals and counts three drops");
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "Update"
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "PumpReceive",
            "the kept intervals are the first ones, not an arbitrary subset");
        Require(probe.caseHeapNesting == 0, "nesting counter is restored across capacity drops");
    }

    private static void PhaseGate()
    {
        RealPlayProbe probe = instance;
        ResetSamples(probe);
        probe.projectileCasePhase = 3;
        plugin.RunUpdate();
        plugin.RunTickRemoteProjectiles();
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "outside the active phase nothing is recorded and nothing is dropped");
        probe.projectileCasePhase = 0;
        plugin.RunUpdate();
        Require(probe.caseHeapSamples.Count == 0, "phase zero records nothing");
        probe.projectileCasePhase = 2;
        CaseHeapScope scope;
        CaseHeapBefore(PluginMethod("Update"), out scope);
        Require(scope.active, "the prefix returned an active state inside the active phase");
        probe.projectileCasePhase = 3;
        CaseHeapFinally(scope, null);
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "an interval that closes after the phase ended is counted as a drop, not lost");
    }

    private static void FrameSamples()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(3);
        probe.projectileCaseFrameDrops = 0;
        probe.projectileCasePreviousTick = 0;
        probe.projectileCaseStarted = 0f;
        probe.projectileCaseCreated = 4;
        Time.realtimeSinceStartup = 1f;
        for (int i = 1; i <= 6; i++)
        {
            Time.frameCount = 700 + i;
            probe.ObserveProjectileCaseFrame(1000L * i, 700 + i);
        }
        Require(probe.projectileCaseFrames.Count == 3 && probe.projectileCaseFrameDrops == 2,
            "the bounded frame buffer keeps three samples and counts two drops");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.frame == 702 && row.startTick == 1000 && row.endTick == 2000 && row.gc0 == 702
            && row.phase == 2 && Math.Abs(row.ms - (float)(1000.0 * 1000.0 / System.Diagnostics.Stopwatch.Frequency)) < .001f,
            "the first kept sample carries its real frame and its own tick interval");
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-frames", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 4, "the frame table has a header plus the three kept samples");
        Require(rows[0] == "seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick",
            "the frame table keeps its published columns and appends frame/startTick/endTick");
        string[] cells = rows[1].Split('\t');
        Require(cells.Length == 8 && cells[5] == "702" && cells[6] == "1000" && cells[7] == "2000",
            "the frame row carries the real frame and both ticks");
        string evidence = File.ReadAllText(Path.Combine(scratch, "projectile-case.json"));
        Require(evidence.Contains("\"frameObservationDrops\":2")
            && evidence.Contains("\"caseId\":\"offline-frames\"")
            && evidence.Contains("\"heapObservationDrops\":"),
            "the evidence record reports the frame drops instead of losing them");
    }

    private static void DetachedProbe()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        instance = null;
        plugin.RunUpdate();
        plugin.RunTickRemoteProjectiles();
        plugin.RunHandleProjectileSnapshot(Packet(0));
        instance = probe;
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "without an active probe the observed methods record nothing");
    }
}
