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
    // Stand-ins for the native types the observed creation points declare. The observer
    // resolves them by exact signature only and never calls into them, so these carry no
    // Unity behaviour at all.
    public struct Vector3 { }
    public struct Quaternion { }
    public class GameObject { }
    public class Transform { }
    public class MonoBehaviour { }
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
// The native creation entries as the decompiled members declare them: one exact
// 5-parameter survival entry that carries the typed ignoresPools flag, and the pool borrow
// that only creates a fresh instance when it has none despawned. Only the declaring types,
// the exact signatures and the call shapes matter to the observer here.
public class SpawnManager : MonoBehaviour
{
    public static Action spawnBody;
    public static GameObject lastSpawned;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GameObject Spawn(GameObject prefab, Transform parent, bool ignoresPools)
    { return Spawn(prefab, default(Vector3), default(Quaternion), parent, ignoresPools); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent,
        bool ignoresPools)
    {
        if (spawnBody != null) spawnBody();
        lastSpawned = new GameObject();
        return lastSpawned;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject RunSpawn(GameObject prefab, bool ignoresPools)
    { return Spawn(prefab, default(Vector3), default(Quaternion), null, ignoresPools); }
    // The other overload is not observed: a call through it still routes into the exact
    // entry, which is what the record then names.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject RunParentedSpawn(GameObject prefab, bool ignoresPools)
    { return Spawn(prefab, null, ignoresPools); }
}
namespace PathologicalGames
{
    public class PrefabPool
    {
        public readonly List<Transform> despawned = new List<Transform>();
        public readonly List<Transform> spawned = new List<Transform>();
        public static Exception spawnNewFault;
        public static bool spawnNewNull;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Transform SpawnNew() { return SpawnNew(default(Vector3), default(Quaternion)); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Transform SpawnNew(Vector3 pos, Quaternion rot)
        {
            if (spawnNewFault != null) throw spawnNewFault;
            if (spawnNewNull) return null;
            Transform transform = new Transform();
            spawned.Add(transform);
            return transform;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal Transform SpawnInstance(Vector3 pos, Quaternion rot)
        {
            Transform transform;
            if (despawned.Count == 0) transform = SpawnNew(pos, rot);
            else
            {
                transform = despawned[0];
                despawned.RemoveAt(0);
                spawned.Add(transform);
            }
            return transform;
        }
    }
}
namespace EtgMultiplayer
{
    public sealed class NetworkProjectile { public Projectile projectile; }
    public sealed class EtgMultiplayerPlugin
    {
        // The product declares its reflection transport peer as a private nested type of the
        // plugin, so the stand-in mirrors that exact shape: only the declaring type, the name
        // and the send entry's parameter type matter to the observer installer. It stays
        // private here on purpose: the observer must resolve it through the non-public nested
        // type flags, and a public stand-in would let a broken resolver pass unnoticed.
        private sealed class ReflectionTransportPeer { }
        public static Action updateBody, tickRemoteBody;
        public static Action reflectionTransportBody, reflectionHelloBody;
        public static Exception reflectionTransportFault;
        public static int reflectionTransportCalls, reflectionSendCalls;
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
        private void TickEnemyLaserSights(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickMimicBeams(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickDaggerReticles(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickBeholsterCharge(float dt) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickEnemyExplosionVisuals() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickAuthoredAudioTransport() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickStatueEyeGlow() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickGullOutro() { }
        // The real reflection transport the product runs between TickProjectileSync and
        // RefreshResourceTelemetry. Both members are private, exactly as the product declares
        // them, and the send entry takes a typed peer plus its packet. These are explicit
        // test stand-ins, not a native business acceptance of the #17 reflection protocol:
        // they exist so the observer's installation and its call records can be executed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickProjectileReflectionTransport()
        {
            reflectionTransportCalls++;
            if (reflectionTransportFault != null) throw reflectionTransportFault;
            if (reflectionTransportBody != null) reflectionTransportBody();
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool SendReflectionTransportPacket(ReflectionTransportPeer peer, byte[] packet)
        {
            reflectionSendCalls++;
            return peer != null && packet != null;
        }
        // Unpatched drivers for the transport entry and its four real send routes: a Hello, an
        // Offer, an Accept and a storage ACK. They are the routes the send entry is reached
        // through; the driver is not itself observed, so only the shared entry records.
        public void RunTickProjectileReflectionTransport() { TickProjectileReflectionTransport(); }
        public void RunReflectionHello()
        {
            ReflectionTransportPeer peer = new ReflectionTransportPeer();
            SendReflectionTransportPacket(peer, new byte[] { 1 });
            if (reflectionHelloBody != null) reflectionHelloBody();
        }
        public void RunReflectionOffer() { SendReflectionTransportPacket(new ReflectionTransportPeer(), new byte[] { 2 }); }
        public void RunReflectionAccept() { SendReflectionTransportPacket(new ReflectionTransportPeer(), new byte[] { 3 }); }
        public void RunReflectionAck() { SendReflectionTransportPacket(new ReflectionTransportPeer(), new byte[] { 4 }); }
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
        public void RunTelegraphs()
        {
            TickEnemyLaserSights(1f / 60f);
            TickMimicBeams(1f / 60f);
            TickDaggerReticles(1f / 60f);
            TickBeholsterCharge(1f / 60f);
            TickEnemyExplosionVisuals();
            TickAuthoredAudioTransport();
            TickStatueEyeGlow();
            TickGullOutro();
        }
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
        "TickEnemyLaserSights", "TickMimicBeams", "TickDaggerReticles", "TickBeholsterCharge",
        "TickEnemyExplosionVisuals", "TickAuthoredAudioTransport", "TickStatueEyeGlow", "TickGullOutro",
        "AIBulletBank.BulletSpawnedHandler"
    };
    // The low-level native creation points: one exact native entry that carries the typed
    // ignoresPools flag, and the two pool members that show whether a borrow created a
    // fresh instance. They are registered after the high-level set, and they are the only
    // records that stay timing/GC only: heapSampled is false for them.
    private static readonly string[] LowLevelNames = {
        "SpawnManager.Spawn", "PrefabPool.SpawnInstance", "PrefabPool.SpawnNew"
    };
    // The reflection transport the product really runs inside the window between the end of
    // TickProjectileSync and the start of RefreshResourceTelemetry. It is registered after
    // the low-level creation points and is timing/GC only (heapSampled=false, delta NA):
    // naming that interval never claims a cost-free call, a thread allocation or a GC pause.
    private static readonly string[] TransportNames = {
        "TickProjectileReflectionTransport", "SendReflectionTransportPacket"
    };
    private static readonly string[] CaseNames = {
        "allocation-off-records-no-heap-sample", "allocation-on-observes-exact-method-set",
        "one-audit-sample-per-observed-call", "nested-calls-report-depth-and-restore-nesting",
        "low-level-creation-points-record-nesting", "low-level-spawn-flags-are-typed-and-published",
        "low-level-creation-capacity-is-counted", "low-level-creation-phase-gate-drops-clearly",
        "native-exception-propagates-and-is-marked", "observer-failure-is-a-visible-drop",
        "cross-frame-interval-keeps-its-own-frames", "heap-capacity-drops-are-counted",
        "phase-gate-stops-recording-without-silence", "frame-table-keeps-columns-and-counts-overflow",
        "detached-probe-records-nothing",
        "phase-switch-keeps-the-boundary-interval", "phase-zero-restart-arms-a-new-baseline",
        "frame-capacity-overflow-advances-the-baseline", "unarmed-series-publishes-no-interval",
        "first-gc-window-opens-at-the-switch-baseline",
        "reflection-transport-is-observed-by-exact-private-signature",
        "reflection-send-routes-settle-once-each",
        "observer-own-boundaries-contain-the-heap-samples"
    };
    private static readonly Action[] CaseBodies = {
        AllocationOff, AllocationOn, SampleShape, Nested,
        LowLevelNesting, LowLevelSpawnFlags, LowLevelCapacity, LowLevelPhaseGate,
        NativeException, ObserverFailure,
        CrossFrame, HeapCapacity, PhaseGate, FrameSamples, DetachedProbe,
        PhaseSwitchBoundary, PhaseZeroRestart, FrameCapacityBaseline, UnarmedSeriesStart, FirstGcWindow,
        ReflectionTransportExact, ReflectionSendRoutes, ObserverOwnBoundaries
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

    // One real send made from inside the transport tick body, so the tick's own record can be
    // checked for the nesting and containment of the sends it really makes.
    private void pluginAccessorSend()
    { plugin.RunReflectionOffer(); }

    private static MethodInfo BankMethod()
    { return AccessTools.Method(typeof(AIBulletBank), "BulletSpawnedHandler"); }

    // The exact low-level creation members by signature, plus the wrong overloads the
    // installer has to leave untouched.
    private static MethodInfo LowLevelMethod(string name)
    {
        if (name == "SpawnManager.Spawn")
            return AccessTools.Method(typeof(SpawnManager), "Spawn", new Type[] {
                typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Transform), typeof(bool) });
        if (name == "PrefabPool.SpawnInstance")
            return AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnInstance",
                new Type[] { typeof(Vector3), typeof(Quaternion) });
        return AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnNew",
            new Type[] { typeof(Vector3), typeof(Quaternion) });
    }

    private static MethodInfo ParentedSpawnMethod()
    { return AccessTools.Method(typeof(SpawnManager), "Spawn", new Type[] { typeof(GameObject), typeof(Transform), typeof(bool) }); }

    private static MethodInfo ZeroArgumentSpawnNewMethod()
    { return AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnNew", new Type[0]); }

    private static MethodInfo ObservedMethod(string name)
    {
        if (name == "AIBulletBank.BulletSpawnedHandler") return BankMethod();
        if (name == "SpawnManager.Spawn" || name == "PrefabPool.SpawnInstance" || name == "PrefabPool.SpawnNew")
            return LowLevelMethod(name);
        return PluginMethod(name);
    }

    private static string[] AllObservedNames()
    {
        string[] names = new string[ObservedNames.Length + LowLevelNames.Length + TransportNames.Length];
        ObservedNames.CopyTo(names, 0);
        LowLevelNames.CopyTo(names, ObservedNames.Length);
        TransportNames.CopyTo(names, ObservedNames.Length + LowLevelNames.Length);
        return names;
    }

    // The exact private reflection-transport declarations by their real signature: a
    // zero-parameter tick and a send entry that takes the private nested peer type. Both are
    // resolved through the extracted DeclaredMethod and the private nested peer is resolved
    // through the extracted DeclaredNestedType, so a renamed declaration or an added overload
    // fails loudly instead of being picked by discovery order. No local name-only fallback
    // stands in for the observer's own resolution.
    private static MethodInfo ReflectionSendMethod()
    {
        return DeclaredMethod(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "SendReflectionTransportPacket",
            new Type[] { DeclaredNestedType(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                "ReflectionTransportPeer"), typeof(byte[]) });
    }

    // The two fixture owners the real resolvers are pointed at. WithOverloads declares one
    // private nested Peer and two same-name Send overloads, so the peer type must be found and
    // the peer-typed overload must be the one selected. WrongOnly declares the same private
    // nested Peer but only the object-typed overload, so the exact peer-typed signature is
    // genuinely absent and must be refused instead of answered with the overload that exists.
    private sealed class WithOverloads
    {
        private sealed class Peer { }
        private bool Send(Peer peer, byte[] packet) { return peer != null && packet != null; }
        private bool Send(object peer, byte[] packet) { return peer != null && packet != null; }
    }

    private sealed class WrongOnly
    {
        private sealed class Peer { }
        private bool Send(object peer, byte[] packet) { return peer != null && packet != null; }
    }

    // The resolver must refuse a name that is not declared and must not quietly return some
    // other type. These negative controls drive the extracted DeclaredNestedType and
    // DeclaredMethod themselves: both are declared in this same partial class, so they are
    // called directly and no local mirror of the resolution logic stands in for them.
    private static void RequireResolutionNegatives()
    {
        Type owner = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        // Positive control: the real private nested peer resolves through the real resolver.
        // The declaration is private, so a lookup that missed non-public nested types would
        // fail here instead of passing on a public stand-in.
        Type peer = DeclaredNestedType(owner, "ReflectionTransportPeer");
        Require(peer != null && peer.IsNested && peer.DeclaringType == owner && peer.IsNestedPrivate,
            "the transport peer resolves as the product's own declared private nested type");
        // A nested type the product does not declare must be refused, not silently skipped.
        bool missingThrown = false;
        try { DeclaredNestedType(owner, "AbsentTransportPeer"); }
        catch (MissingMethodException) { missingThrown = true; }
        Require(missingThrown, "a nested type the product does not declare is refused by the resolver");
        // The send entry binds the declared peer type by its exact signature.
        MethodInfo send = DeclaredMethod(owner, "SendReflectionTransportPacket",
            new Type[] { peer, typeof(byte[]) });
        Require(send != null && send.GetParameters()[0].ParameterType == peer,
            "the send entry's first parameter is that declared nested peer type, not another type");
        // A wrong first parameter must not resolve to the real entry: the exact-signature
        // lookup refuses it instead of returning whichever two-parameter overload exists.
        bool wrongThrown = false;
        try {
            DeclaredMethod(owner, "SendReflectionTransportPacket",
                new Type[] { typeof(object), typeof(byte[]) });
        }
        catch (MissingMethodException) { wrongThrown = true; }
        Require(wrongThrown,
            "a same-name overload with a different first parameter is not resolved by the exact signature");
        // On fixture metadata that declares a same-name overload set, the private nested Peer
        // is still found and its peer-typed Send is the one selected out of the two overloads.
        Type fixturePeer = DeclaredNestedType(typeof(WithOverloads), "Peer");
        Require(fixturePeer != null && fixturePeer.IsNested && fixturePeer.IsNestedPrivate,
            "a private nested peer is found on an owner that also declares a same-name overload set");
        MethodInfo typed = DeclaredMethod(typeof(WithOverloads), "Send",
            new Type[] { fixturePeer, typeof(byte[]) });
        Require(typed != null && typed.GetParameters()[0].ParameterType == fixturePeer
            && typed.GetParameters()[1].ParameterType == typeof(byte[]),
            "the exact peer-typed overload is selected instead of the object-typed same-name overload");
        // The absent exact signature must raise, so an overload that exists but does not match
        // is never handed back as if it were the requested member.
        bool absentThrown = false;
        try {
            DeclaredMethod(typeof(WrongOnly), "Send",
                new Type[] { DeclaredNestedType(typeof(WrongOnly), "Peer"), typeof(byte[]) });
        }
        catch (MissingMethodException) { absentThrown = true; }
        Require(absentThrown,
            "an owner that only declares the object-typed overload refuses the absent peer-typed signature");
        // A nested name the owner does not declare at all must raise on the fixture owner too.
        bool absentNested = false;
        try { DeclaredNestedType(typeof(WrongOnly), "AbsentPeer"); }
        catch (MissingMethodException) { absentNested = true; }
        Require(absentNested,
            "the fixture owner refuses a nested name it does not declare instead of returning another type");
        // NOT COVERED: a same-name nested-type ambiguity (the AmbiguousMatchException branch of
        // DeclaredNestedType). C# cannot declare two same-name types in one scope (CS0102), so
        // this fixture cannot construct that metadata; the branch is unexercised here and is
        // reported as such rather than claimed as covered.
    }

    private static void RequireTransportSignature()
    {
        MethodInfo tick = PluginMethod("TickProjectileReflectionTransport");
        Require(tick != null && !tick.IsStatic && !tick.IsPublic && tick.GetParameters().Length == 0,
            "the reflection transport tick is one private zero-parameter instance member");
        MethodInfo send = ReflectionSendMethod();
        Require(send != null && !send.IsStatic && !send.IsPublic,
            "the reflection send entry resolves once by its exact private signature");
        ParameterInfo[] parameters = send.GetParameters();
        Require(parameters[0].ParameterType == DeclaredNestedType(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                "ReflectionTransportPeer")
            && parameters[1].ParameterType == typeof(byte[]),
            "the send entry takes the typed transport peer and its packet, not an object[]");
    }

    private static void RequireExactSignature(MethodInfo method, string name, Type[] signature)
    {
        Require(method != null, "the exact overload " + name + " resolves");
        ParameterInfo[] parameters = method.GetParameters();
        Require(parameters.Length == signature.Length, name + " takes " + signature.Length + " parameters");
        for (int i = 0; i < signature.Length; i++)
            Require(parameters[i].ParameterType == signature[i],
                name + " parameter " + i + " is " + parameters[i].ParameterType.Name + ", not " + signature[i].Name);
    }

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

    // The heap prefix is not the only prefix an observed method can carry: the lifecycle
    // observer shares HandleProjectileSnapshot, OnNetworkProjectileDestroyed and
    // DestroyRemoteProjectile. The heap prefix and its settlement finalizer are therefore
    // counted by their own handler names instead of by owner alone.
    private static int OwnedHandlerCount(MethodBase method, string handler, HarmonyPatchType type, string owner)
    {
        Patches patches = Harmony.GetPatchInfo(method);
        if (patches == null) return 0;
        int count = 0;
        foreach (Patch patch in PatchSide(patches, type))
            if (patch.owner == owner && patch.PatchMethod.Name == handler) count++;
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
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionHelloBody = null;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportFault = null;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportCalls = 0;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionSendCalls = 0;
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
        plugin.RunTelegraphs();
        new AIBulletBank().BulletSpawnedHandler(new Brave.BulletScript.Bullet());
        // One real call of each low-level creation point, each one exactly one interval: the
        // exact survival entry, a borrow that already has a despawned instance (so it
        // creates nothing) and a direct fresh-instance call.
        SpawnManager.RunSpawn(new GameObject(), false);
        PathologicalGames.PrefabPool pool = new PathologicalGames.PrefabPool();
        pool.despawned.Add(new Transform());
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        pool.SpawnNew(default(Vector3), default(Quaternion));
        // The real transport tick, then one call through each of the four routes the shared
        // send entry is reached through: Hello, Offer, Accept and a storage ACK.
        plugin.RunTickProjectileReflectionTransport();
        plugin.RunReflectionHello();
        plugin.RunReflectionOffer();
        plugin.RunReflectionAccept();
        plugin.RunReflectionAck();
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
        Require(OwnedPatchCount(LowLevelMethod("SpawnManager.Spawn"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("SpawnManager.Spawn"), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnInstance"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnInstance"), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnNew"), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(LowLevelMethod("PrefabPool.SpawnNew"), HarmonyPatchType.Finalizer, harmony.Id) == 0,
            "allocation off installs no heap patch on the low-level creation points");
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
        plugin.RunTelegraphs();
        plugin.RunHandleProjectileSnapshot(Packet(1));
        new AIBulletBank().BulletSpawnedHandler(new Brave.BulletScript.Bullet());
        SpawnManager.RunSpawn(new GameObject(), false);
        PathologicalGames.PrefabPool offPool = new PathologicalGames.PrefabPool();
        offPool.SpawnInstance(default(Vector3), default(Quaternion));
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
        Require(String.Join(",", probe.caseHeapNames.ToArray()) == String.Join(",", AllObservedNames()),
            "the observed method set is exactly " + String.Join(",", AllObservedNames()));
        Require(probe.caseHeapMethods.Count == AllObservedNames().Length, "every observed method has an index");
        Require(probe.caseHeapSampled.Count == AllObservedNames().Length,
            "every observed method carries its sampling flag");
        for (int i = 0; i < ObservedNames.Length; i++)
            Require(probe.caseHeapSampled[i],
                "the high-level method " + ObservedNames[i] + " keeps its live-heap sample");
        for (int i = 0; i < LowLevelNames.Length; i++)
            Require(!probe.caseHeapSampled[ObservedNames.Length + i],
                "the low-level creation point " + LowLevelNames[i] + " reads no live-heap number");
        RequireExactSignature(LowLevelMethod("SpawnManager.Spawn"), "SpawnManager.Spawn", new Type[] {
            typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Transform), typeof(bool) });
        RequireExactSignature(LowLevelMethod("PrefabPool.SpawnInstance"), "PrefabPool.SpawnInstance",
            new Type[] { typeof(Vector3), typeof(Quaternion) });
        RequireExactSignature(LowLevelMethod("PrefabPool.SpawnNew"), "PrefabPool.SpawnNew",
            new Type[] { typeof(Vector3), typeof(Quaternion) });
        foreach (string name in AllObservedNames())
        {
            MethodInfo method = ObservedMethod(name);
            string prefix = name == "SpawnManager.Spawn" ? "CaseHeapSpawnBefore" : "CaseHeapBefore";
            Require(HasPatch(method, prefix, HarmonyPatchType.Prefix, harmony.Id)
                && OwnedHandlerCount(method, prefix, HarmonyPatchType.Prefix, harmony.Id) == 1
                && HasPatch(method, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id)
                && OwnedHandlerCount(method, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id) == 1,
                "one heap prefix and exactly one settlement finalizer installed on " + name);
        }
        Require(probe.caseHeapMethods.ContainsKey(LowLevelMethod("SpawnManager.Spawn"))
            && probe.caseHeapMethods.ContainsKey(LowLevelMethod("PrefabPool.SpawnInstance"))
            && probe.caseHeapMethods.ContainsKey(LowLevelMethod("PrefabPool.SpawnNew"))
            && !probe.caseHeapMethods.ContainsKey(ParentedSpawnMethod())
            && !probe.caseHeapMethods.ContainsKey(ZeroArgumentSpawnNewMethod()),
            "the exact overloads are registered and the other overloads are not");
        Require(OwnedPatchCount(ParentedSpawnMethod(), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(ParentedSpawnMethod(), HarmonyPatchType.Finalizer, harmony.Id) == 0
            && OwnedPatchCount(ZeroArgumentSpawnNewMethod(), HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedPatchCount(ZeroArgumentSpawnNewMethod(), HarmonyPatchType.Finalizer, harmony.Id) == 0,
            "the wrong overloads are left untouched");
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
        // The high-level set and the low-level creation points are each called once by
        // DriveObserved, and the transport contributes one tick record plus one record per
        // real send route, so the two transport names are counted through those calls rather
        // than as extra single calls.
        int expected = ObservedNames.Length + LowLevelNames.Length + 1 + 4;
        Require(probe.caseHeapSamples.Count == expected,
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
        for (int i = 0; i < ObservedNames.Length; i++)
            Require(probe.caseHeapSamples[i].heapSampled,
                "the high-level row " + ObservedNames[i] + " keeps its live-heap sample");
        for (int i = 0; i < LowLevelNames.Length; i++)
            Require(!probe.caseHeapSamples[ObservedNames.Length + i].heapSampled
                && probe.caseHeapSamples[ObservedNames.Length + i].spawnFlag == (i == 0 ? 1 : 0),
                "the low-level row " + LowLevelNames[i] + " is a timing/GC record only");
        for (int i = 0; i < TransportNames.Length; i++)
            Require(!probe.caseHeapSamples[ObservedNames.Length + LowLevelNames.Length + i].heapSampled
                && probe.caseHeapSamples[ObservedNames.Length + LowLevelNames.Length + i].spawnFlag == 0,
                "the reflection transport row " + TransportNames[i] + " is a timing/GC record only");
        for (int i = 0; i < probe.caseHeapSamples.Count; i++)
        {
            CaseHeapSample sample = probe.caseHeapSamples[i];
            Require(sample.prefixTick != 0 && sample.finalTick != 0,
                "every settled row carries both observer-own boundaries: " + probe.caseHeapNames[sample.method]);
        }
        // The first rows are exactly the high-level set in call order followed by the three
        // low-level creation points; the transport rows then close the table.
        string[] observedPrefix = new string[ObservedNames.Length + LowLevelNames.Length];
        Array.Copy(ObservedNames, 0, observedPrefix, 0, ObservedNames.Length);
        LowLevelNames.CopyTo(observedPrefix, ObservedNames.Length);
        Require(String.Join(",", seen.GetRange(0, observedPrefix.Length).ToArray())
            == String.Join(",", observedPrefix),
            "the recorded coverage opens with exactly the observed set in call order");
        Require(seen.GetRange(observedPrefix.Length, seen.Count - observedPrefix.Length)
                .TrueForAll(delegate(string name) {
                    return name == "SendReflectionTransportPacket" || name == "TickProjectileReflectionTransport"; }),
            "every row after the observed set is a reflection transport row");
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == expected + 1, "the heap table has one row per recorded sample");
        Require(rows[0] == "frame\tphase\tmethod\telapsedMs\tliveHeapDeltaBytes\tgcDelta"
            + "\tstartFrame\tendFrame\tstartTick\tendTick\tdepth\texception\theapSampled\tignoresPools"
            + "\tprefixTick\tfinalTick\tprefixMs\ttailMs",
            "the heap table keeps its published columns and appends the audit columns");
        long startTick, endTick, bankDelta;
        // Rows are located by their published method name: the table closes with the transport
        // rows, and a nested send settles before the tick that contains it, so a fixed offset
        // from the end would silently drift if that nesting changed.
        string[] cells = RowNamed(rows, "AIBulletBank.BulletSpawnedHandler");
        Require(cells.Length == 18 && cells[0] == "100" && cells[2] == "AIBulletBank.BulletSpawnedHandler"
            && cells[6] == "100" && cells[7] == "100" && cells[10] == "0" && cells[11] == "False"
            && cells[12] == "true" && cells[13] == "unknown" && Int64.TryParse(cells[4], out bankDelta)
            && Int64.TryParse(cells[8], out startTick) && Int64.TryParse(cells[9], out endTick)
            && endTick >= startTick,
            "the native bank row carries its real frame, both ticks, depth, exception marker and a sampled delta");
        string[] entryRow = RowNamed(rows, "SpawnManager.Spawn");
        Require(entryRow.Length == 18 && entryRow[2] == "SpawnManager.Spawn" && entryRow[4] == "NA"
            && entryRow[12] == "false" && entryRow[13] == "false",
            "the native entry row publishes its typed ignoresPools=false and never a fake allocation number");
        string[] borrowRow = RowNamed(rows, "PrefabPool.SpawnInstance");
        Require(borrowRow.Length == 18 && borrowRow[2] == "PrefabPool.SpawnInstance" && borrowRow[4] == "NA"
            && borrowRow[12] == "false" && borrowRow[13] == "unknown",
            "the borrow row is timing/GC only and leaves the typed flag unknown");
        string[] freshRow = RowNamed(rows, "PrefabPool.SpawnNew");
        Require(freshRow.Length == 18 && freshRow[2] == "PrefabPool.SpawnNew" && freshRow[4] == "NA"
            && freshRow[12] == "false" && freshRow[13] == "unknown" && freshRow[10] == "0"
            && freshRow[11] == "False" && freshRow[7] == "100",
            "the fresh-instance row publishes heapSampled=false, NA, its depth and its own frame");
        string[] transportRow = RowNamed(rows, "TickProjectileReflectionTransport");
        Require(transportRow.Length == 18 && transportRow[2] == "TickProjectileReflectionTransport"
            && transportRow[4] == "NA" && transportRow[12] == "false" && transportRow[13] == "unknown",
            "the reflection transport tick is published as a timing/GC record with an NA delta");
        List<string[]> sendRows = RowsNamed(rows, "SendReflectionTransportPacket");
        Require(sendRows.Count == 4, "four real send routes each published one send row, got " + sendRows.Count);
        foreach (string[] sendRow in sendRows)
            Require(sendRow.Length == 18 && sendRow[2] == "SendReflectionTransportPacket" && sendRow[4] == "NA"
                && sendRow[12] == "false" && sendRow[13] == "unknown",
                "the shared reflection send entry is published as a timing/GC record with an NA delta");
    }

    // The published row for one method name; zero or several matches is a fixture failure.
    private static string[] RowNamed(string[] rows, string name)
    {
        List<string[]> found = RowsNamed(rows, name);
        Require(found.Count == 1, "exactly one published row for " + name + ", got " + found.Count);
        return found[0];
    }

    private static List<string[]> RowsNamed(string[] rows, string name)
    {
        List<string[]> found = new List<string[]>();
        for (int i = 1; i < rows.Length; i++)
        {
            string[] cells = rows[i].Split('\t');
            if (cells.Length > 2 && cells[2] == name) found.Add(cells);
        }
        return found;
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

    // The low-level points as the native code really nests them: the exact survival entry,
    // the borrow inside it and the creation inside the borrow. Whether a borrow created a
    // fresh instance is read from the recorded call intervals, never from a pool counter,
    // and the two unwinding scopes of a failing creation carry the marker themselves.
    private static void LowLevelNesting()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1200;
        PathologicalGames.PrefabPool pool = new PathologicalGames.PrefabPool();
        Transform borrowed = pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == 2 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "an empty borrow records the borrow and the creation it made, got " + probe.caseHeapSamples.Count);
        CaseHeapSample created = probe.caseHeapSamples[0], borrow = probe.caseHeapSamples[1];
        Require(probe.caseHeapNames[created.method] == "PrefabPool.SpawnNew" && created.depth == 1
            && probe.caseHeapNames[borrow.method] == "PrefabPool.SpawnInstance" && borrow.depth == 0,
            "the creation is one level inside the borrow that made it");
        Require(created.startTick >= borrow.startTick && created.endTick <= borrow.endTick,
            "the creation interval is contained in the borrow interval that contains it");
        Require(borrowed != null && ReferenceEquals(borrowed, pool.spawned[pool.spawned.Count - 1]),
            "the borrow still returns the real object it created, unchanged by the observer");
        pool.despawned.Add(new Transform());
        int settled = probe.caseHeapSamples.Count;
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == settled + 1 && probe.caseHeapDrops == 0,
            "a borrow that reused an instance records exactly its own call, got "
                + (probe.caseHeapSamples.Count - settled));
        CaseHeapSample recycled = probe.caseHeapSamples[settled];
        Require(probe.caseHeapNames[recycled.method] == "PrefabPool.SpawnInstance" && recycled.depth == 0
            && !recycled.exception,
            "no creation interval exists inside a borrow that reused an instance");
        PathologicalGames.PrefabPool chain = new PathologicalGames.PrefabPool();
        SpawnManager.spawnBody = delegate { chain.SpawnInstance(default(Vector3), default(Quaternion)); };
        GameObject spawned = SpawnManager.RunSpawn(new GameObject(), false);
        SpawnManager.spawnBody = null;
        Require(spawned != null && ReferenceEquals(spawned, SpawnManager.lastSpawned),
            "the survival entry still returns what it really spawned");
        Require(probe.caseHeapSamples.Count == settled + 4 && probe.caseHeapNesting == 0,
            "the three-level chain settles exactly three intervals");
        CaseHeapSample deepest = probe.caseHeapSamples[settled + 1];
        CaseHeapSample middle = probe.caseHeapSamples[settled + 2];
        CaseHeapSample outermost = probe.caseHeapSamples[settled + 3];
        Require(probe.caseHeapNames[deepest.method] == "PrefabPool.SpawnNew" && deepest.depth == 2
            && probe.caseHeapNames[middle.method] == "PrefabPool.SpawnInstance" && middle.depth == 1
            && probe.caseHeapNames[outermost.method] == "SpawnManager.Spawn" && outermost.depth == 0,
            "the chain records one unified depth per level");
        Require(outermost.startTick <= middle.startTick && middle.startTick <= deepest.startTick
            && deepest.endTick <= middle.endTick && middle.endTick <= outermost.endTick,
            "every creation interval is contained in the borrow interval that contains it");
        Require(outermost.spawnFlag == 1 && middle.spawnFlag == 0 && deepest.spawnFlag == 0,
            "only the native entry carries the typed ignoresPools value");
        Exception fault = new InvalidOperationException("offline native creation failure");
        PathologicalGames.PrefabPool failing = new PathologicalGames.PrefabPool();
        PathologicalGames.PrefabPool.spawnNewFault = fault;
        int beforeFault = probe.caseHeapSamples.Count;
        bool propagated = false;
        try { failing.SpawnInstance(default(Vector3), default(Quaternion)); }
        catch (InvalidOperationException error) { propagated = ReferenceEquals(error, fault); }
        Require(propagated, "the creation failure object propagates unchanged through the borrow");
        Require(probe.caseHeapSamples.Count == beforeFault + 2 && probe.caseHeapNesting == 0,
            "both scopes of the failing creation settle once and nesting is restored");
        Require(probe.caseHeapSamples[beforeFault].exception
            && probe.caseHeapSamples[beforeFault].depth == 1
            && probe.caseHeapSamples[beforeFault + 1].exception
            && probe.caseHeapSamples[beforeFault + 1].depth == 0,
            "the creation and the borrow it unwound are both marked, deepest first");
        SpawnManager.spawnBody = delegate {
            try { failing.SpawnInstance(default(Vector3), default(Quaternion)); }
            catch (InvalidOperationException) { }
        };
        int handled = probe.caseHeapSamples.Count;
        SpawnManager.RunSpawn(new GameObject(), true);
        SpawnManager.spawnBody = null;
        PathologicalGames.PrefabPool.spawnNewFault = null;
        Require(probe.caseHeapSamples.Count == handled + 3 && probe.caseHeapNesting == 0,
            "the handled failure still records the three real intervals once");
        Require(probe.caseHeapSamples[handled].exception && probe.caseHeapSamples[handled + 1].exception
            && !probe.caseHeapSamples[handled + 2].exception && probe.caseHeapSamples[handled + 2].depth == 0,
            "only the scopes that unwound carry the exception marker");
        Require(probe.caseHeapSamples[handled + 2].spawnFlag == 2,
            "the survival entry recorded its typed ignoresPools=true independent of the failure");
    }

    // The typed ignoresPools value, the two wrong overloads and an honest null result: a
    // recorded call is a call, not a claim that the pool reused or created anything.
    private static void LowLevelSpawnFlags()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1300;
        SpawnManager.RunSpawn(new GameObject(), false);
        SpawnManager.RunSpawn(new GameObject(), true);
        // The parented overload is not observed itself; the real one routes into the exact
        // entry, so a call through it is one record of the exact entry, not two.
        GameObject parented = SpawnManager.RunParentedSpawn(new GameObject(), false);
        PathologicalGames.PrefabPool direct = new PathologicalGames.PrefabPool();
        Transform fresh = direct.SpawnNew();
        Require(parented != null && fresh != null && direct.spawned.Count == 1,
            "the wrong overloads still behave as the native members do");
        Require(probe.caseHeapSamples.Count == 4 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "the observed entry records one interval per real call, got " + probe.caseHeapSamples.Count);
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "SpawnManager.Spawn"
            && probe.caseHeapSamples[0].spawnFlag == 1
            && probe.caseHeapNames[probe.caseHeapSamples[1].method] == "SpawnManager.Spawn"
            && probe.caseHeapSamples[1].spawnFlag == 2
            && probe.caseHeapNames[probe.caseHeapSamples[2].method] == "SpawnManager.Spawn"
            && probe.caseHeapSamples[2].spawnFlag == 1
            && probe.caseHeapNames[probe.caseHeapSamples[3].method] == "PrefabPool.SpawnNew"
            && probe.caseHeapSamples[3].spawnFlag == 0,
            "the typed ignoresPools value is recorded per call and stays unknown elsewhere");
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == 5, "the heap table has the header plus the four real call records");
        string[] pooled = rows[1].Split('\t'), survival = rows[2].Split('\t');
        string[] parentedRow = rows[3].Split('\t'), freshRow = rows[4].Split('\t');
        double elapsedMs;
        Require(pooled.Length == 18 && pooled[2] == "SpawnManager.Spawn" && pooled[13] == "false"
            && pooled[12] == "false" && pooled[4] == "NA"
            && double.TryParse(pooled[3], NumberStyles.Float, CultureInfo.InvariantCulture, out elapsedMs)
            && elapsedMs >= 0,
            "the pooled call publishes ignoresPools=false, heapSampled=false, NA and its own clock");
        Require(survival[13] == "true" && parentedRow[13] == "false" && freshRow[13] == "unknown"
            && freshRow[12] == "false",
            "the survival call publishes true, the parented route its own value and the pool member stays unknown");
        PathologicalGames.PrefabPool.spawnNewNull = true;
        int nulled = probe.caseHeapSamples.Count;
        Transform missing = new PathologicalGames.PrefabPool().SpawnInstance(default(Vector3), default(Quaternion));
        PathologicalGames.PrefabPool.spawnNewNull = false;
        Require(missing == null && probe.caseHeapSamples.Count == nulled + 2 && probe.caseHeapDrops == 0,
            "a borrow that returns nothing records its own call and the creation call it made");
        Require(probe.caseHeapNames[probe.caseHeapSamples[nulled].method] == "PrefabPool.SpawnNew"
            && probe.caseHeapSamples[nulled].depth == 1
            && probe.caseHeapNames[probe.caseHeapSamples[nulled + 1].method] == "PrefabPool.SpawnInstance"
            && !probe.caseHeapSamples[nulled + 1].exception,
            "the null-returning creation is one interval inside the borrow interval, not a reuse record");
    }

    // Capacity of the appended records: overflow is counted, never a silent loss, and it
    // never displaces an already kept record.
    private static void LowLevelCapacity()
    {
        RealPlayProbe probe = instance;
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        probe.caseHeapSamples = new List<CaseHeapSample>(1);
        Time.frameCount = 1400;
        PathologicalGames.PrefabPool pool = new PathologicalGames.PrefabPool();
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "the bounded buffer keeps the first settled creation record and counts the borrow as a drop");
        Require(probe.caseHeapNames[probe.caseHeapSamples[0].method] == "PrefabPool.SpawnNew",
            "the kept record is the creation interval that settled first");
        pool.SpawnInstance(default(Vector3), default(Quaternion));
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapDrops == 3 && probe.caseHeapNesting == 0,
            "later creation intervals are counted as drops instead of displacing the kept record");
    }

    // Phase gate for the low-level prefix: outside the active phases nothing is recorded
    // and nothing is dropped, and an interval that closes after the phase ended is a drop.
    private static void LowLevelPhaseGate()
    {
        RealPlayProbe probe = instance;
        ResetSamples(probe);
        probe.projectileCasePhase = 3;
        PathologicalGames.PrefabPool offPool = new PathologicalGames.PrefabPool();
        offPool.SpawnInstance(default(Vector3), default(Quaternion));
        SpawnManager.RunSpawn(new GameObject(), true);
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "outside the active phases the creation points record nothing and drop nothing");
        probe.projectileCasePhase = 2;
        CaseHeapScope scope;
        CaseHeapSpawnBefore(LowLevelMethod("SpawnManager.Spawn"), false, out scope);
        Require(scope.active && scope.spawnFlag == 1 && probe.caseHeapNesting == 1,
            "the spawn prefix returns an active scope with its typed flag inside the active phase");
        probe.projectileCasePhase = 3;
        CaseHeapFinally(scope, null);
        Require(probe.caseHeapSamples.Count == 0 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "a creation interval that closes after the phase ended is a visible drop");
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
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(3);
        probe.projectileCaseFrameDrops = 0;
        probe.projectileCaseStarted = 0f;
        probe.projectileCaseCreated = 4;
        // The real phase entry point arms the series: phase 0 closes whatever ran before, and
        // the switch into phase 2 keeps the still unarmed baseline, so the first sample below
        // arms it without publishing a fabricated interval.
        probe.BeginProjectileCasePhase(0);
        probe.BeginProjectileCasePhase(2);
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
            && row.phase == 2 && row.startPhase == 2 && row.endPhase == 2 && row.startGc0 == 701
            && Math.Abs(row.ms - (float)(1000.0 * 1000.0 / System.Diagnostics.Stopwatch.Frequency)) < .001f,
            "the first kept sample carries its real frame, its own tick interval, both phases and the GC baseline");
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-frames", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 4, "the frame table has a header plus the three kept samples");
        Require(rows[0] == "seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick"
            + "\tstartPhase\tendPhase\tstartGc0",
            "the frame table keeps its published columns and appends the phase and GC-baseline audit columns");
        string[] cells = rows[1].Split('\t');
        Require(cells.Length == 11 && cells[5] == "702" && cells[6] == "1000" && cells[7] == "2000"
            && cells[8] == "2" && cells[9] == "2" && cells[10] == "701",
            "the frame row carries the real frame, both ticks, both phases and the GC baseline");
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

    // The same real sequence the case driver runs: close whatever series was active, arm a
    // fresh one through the real phase entry point and re-point the bounded buffer the driver
    // allocates. Nothing here reimplements the sampler: every row below is written by it.
    private static RealPlayProbe FreshFrameSeries(int capacity)
    {
        RealPlayProbe probe = Fresh(false);
        probe.BeginProjectileCasePhase(0);
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(capacity);
        probe.projectileCaseFrameDrops = 0;
        probe.projectileCaseStarted = 0f;
        probe.BeginProjectileCasePhase(1);
        return probe;
    }

    private static void PhaseSwitchBoundary()
    {
        RealPlayProbe probe = FreshFrameSeries(16);
        Time.realtimeSinceStartup = 1f;
        Time.frameCount = 900;
        probe.ObserveProjectileCaseFrame(1000L, 70);
        Require(probe.projectileCaseFrames.Count == 0 && probe.projectileCaseFrameDrops == 0,
            "the first sample of a series only arms its baseline");
        Time.frameCount = 901;
        probe.ObserveProjectileCaseFrame(2000L, 70);
        probe.BeginProjectileCasePhase(2);
        Time.frameCount = 902;
        probe.ObserveProjectileCaseFrame(3000L, 71);
        Time.frameCount = 903;
        probe.ObserveProjectileCaseFrame(4000L, 71);
        probe.BeginProjectileCasePhase(3);
        Time.frameCount = 904;
        probe.ObserveProjectileCaseFrame(5000L, 72);
        Require(probe.projectileCaseFrames.Count == 4 && probe.projectileCaseFrameDrops == 0,
            "every interval of the series is published once, got " + probe.projectileCaseFrames.Count);
        for (int i = 1; i < probe.projectileCaseFrames.Count; i++)
            Require(probe.projectileCaseFrames[i - 1].endTick == probe.projectileCaseFrames[i].startTick,
                "consecutive intervals keep the real LateUpdate ticks across a phase switch");
        ProjectileCaseFrame before = probe.projectileCaseFrames[0];
        ProjectileCaseFrame atSwitch = probe.projectileCaseFrames[1];
        ProjectileCaseFrame afterSwitch = probe.projectileCaseFrames[2];
        ProjectileCaseFrame tail = probe.projectileCaseFrames[3];
        Require(before.startPhase == 1 && before.endPhase == 1 && before.phase == 1
            && before.startGc0 == 70 && before.gc0 == 70 && before.frame == 901,
            "the interval before the switch names phase 1 as both of its phases");
        Require(atSwitch.startPhase == 1 && atSwitch.endPhase == 2 && atSwitch.phase == 2
            && atSwitch.startTick == 2000 && atSwitch.endTick == 3000 && atSwitch.startGc0 == 70
            && atSwitch.gc0 == 71 && atSwitch.frame == 902,
            "the interval that contains the switch keeps its ticks, its own frame, both real phases and its GC baseline");
        Require(afterSwitch.startPhase == 2 && afterSwitch.endPhase == 2 && afterSwitch.phase == 2
            && afterSwitch.startTick == 3000 && afterSwitch.endTick == 4000 && afterSwitch.startGc0 == 71,
            "the first full phase-2 interval starts where the switch interval ended");
        Require(tail.startPhase == 2 && tail.endPhase == 3 && tail.phase == 3
            && tail.startTick == 4000 && tail.endTick == 5000 && tail.startGc0 == 71 && tail.gc0 == 72,
            "the interval that leaves phase 2 is published with phase 2 as its start phase");
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-phase-switch", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 5, "the frame table holds a header plus the four published intervals");
        string[] cells = rows[2].Split('\t');
        Require(cells.Length == 11 && cells[1] == "2" && cells[5] == "902" && cells[6] == "2000"
            && cells[7] == "3000" && cells[8] == "1" && cells[9] == "2" && cells[10] == "70",
            "the switch row carries its real frame, both ticks, both phases and its GC baseline");
        string evidence = File.ReadAllText(Path.Combine(scratch, "projectile-case.json"));
        Require(evidence.Contains("\"frames\":2") && evidence.Contains("\"gc0\":1"),
            "the switch interval counts as an active frame and opens the GC window: " + evidence);
    }

    private static void PhaseZeroRestart()
    {
        RealPlayProbe probe = FreshFrameSeries(8);
        Time.realtimeSinceStartup = 1f;
        Time.frameCount = 970;
        probe.ObserveProjectileCaseFrame(1000L, 70);
        probe.ObserveProjectileCaseFrame(2000L, 70);
        Require(probe.projectileCaseFrames.Count == 1 && probe.projectileCaseFrames[0].startTick == 1000,
            "the first series published its own interval");
        probe.BeginProjectileCasePhase(0);
        Time.frameCount = 971;
        probe.ObserveProjectileCaseFrame(9000L, 70);
        Require(probe.projectileCaseFrames.Count == 1 && probe.projectileCaseFrameDrops == 0,
            "phase zero publishes nothing and drops nothing");
        probe.projectileCaseFrames.Clear();
        probe.projectileCaseFrameDrops = 0;
        Time.realtimeSinceStartup = 6f;
        probe.projectileCaseStarted = 5f;
        probe.BeginProjectileCasePhase(1);
        probe.ObserveProjectileCaseFrame(20000L, 80);
        Require(probe.projectileCaseFrames.Count == 0, "the restarted series arms a baseline of its own");
        probe.ObserveProjectileCaseFrame(21000L, 81);
        Require(probe.projectileCaseFrames.Count == 1, "the restarted series publishes its own first interval");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.startTick == 20000 && row.endTick == 21000 && row.startGc0 == 80 && row.gc0 == 81
            && row.seconds == 1f && row.startPhase == 1 && row.endPhase == 1,
            "the restarted interval starts at the new series' first sample, never at the closed series' tick");
    }

    private static void FrameCapacityBaseline()
    {
        RealPlayProbe probe = FreshFrameSeries(2);
        Time.realtimeSinceStartup = 1f;
        for (int i = 1; i <= 4; i++)
        {
            Time.frameCount = 960 + i;
            probe.ObserveProjectileCaseFrame(1000L * i, 70 + i);
        }
        Require(probe.projectileCaseFrames.Count == 2 && probe.projectileCaseFrameDrops == 1,
            "the bounded frame buffer keeps two intervals and counts the overflow");
        Require(probe.projectileCaseFrames[0].startTick == 1000 && probe.projectileCaseFrames[1].endTick == 3000,
            "the kept intervals are the first ones in tick order");
        // Only the buffer is bounded: the baseline advanced with the dropped sample, so the
        // next kept interval starts where the drop ended instead of being stretched over it.
        probe.projectileCaseFrames = new List<ProjectileCaseFrame>(4);
        probe.ObserveProjectileCaseFrame(5000L, 75);
        Require(probe.projectileCaseFrames.Count == 1 && probe.projectileCaseFrameDrops == 1,
            "the first interval after the overflow is kept without another drop");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.startTick == 4000 && row.endTick == 5000 && row.startGc0 == 74 && row.gc0 == 75
            && row.startPhase == 1 && row.endPhase == 1,
            "the interval after an overflow starts at the dropped sample's tick and GC baseline");
    }

    private static void UnarmedSeriesStart()
    {
        RealPlayProbe probe = FreshFrameSeries(4);
        Time.realtimeSinceStartup = 1f;
        Time.frameCount = 950;
        probe.ObserveProjectileCaseFrame(1000L, 70);
        Require(probe.projectileCaseFrames.Count == 0 && probe.projectileCaseFrameDrops == 0,
            "an unarmed series publishes no interval instead of a fabricated start tick");
        // A tick the probe really reported as zero is a real sample value: it arms the
        // baseline and the next interval is published from it, so an interval is never lost
        // to the sentinel the baseline used to be compared against.
        probe.BeginProjectileCasePhase(0);
        probe.BeginProjectileCasePhase(1);
        probe.ObserveProjectileCaseFrame(0L, 71);
        Require(probe.projectileCaseFrames.Count == 0, "a zero tick arms the baseline without publishing a row");
        probe.ObserveProjectileCaseFrame(1500L, 71);
        Require(probe.projectileCaseFrames.Count == 1, "the interval that opens on a real zero tick is published");
        ProjectileCaseFrame row = probe.projectileCaseFrames[0];
        Require(row.startTick == 0 && row.endTick == 1500 && row.gc0 == 71 && row.ms > 0f
            && row.startPhase == 1 && row.endPhase == 1,
            "the published interval carries the sampled ticks and never a fabricated one");
    }

    private static void FirstGcWindow()
    {
        RealPlayProbe probe = FreshFrameSeries(8);
        Time.realtimeSinceStartup = 1f;
        probe.ObserveProjectileCaseFrame(1000L, 40);
        probe.ObserveProjectileCaseFrame(2000L, 41);
        probe.BeginProjectileCasePhase(2);
        probe.ObserveProjectileCaseFrame(3000L, 42);
        probe.ObserveProjectileCaseFrame(4000L, 43);
        probe.BeginProjectileCasePhase(3);
        probe.ObserveProjectileCaseFrame(5000L, 44);
        probe.WriteProjectileCaseEvidence("OBSERVED_OFFLINE", "offline-first-gc-window", 4, 25);
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-frames.tsv"));
        Require(rows.Length == 5,
            "the table holds the phase-1 interval, the switch interval, the phase-2 interval and the phase-3 tail");
        string[] switchCells = rows[2].Split('\t');
        Require(switchCells[8] == "1" && switchCells[9] == "2",
            "the switch interval names phase 1 as its start and phase 2 as its end");
        Require(rows[4].Split('\t')[8] == "2" && rows[4].Split('\t')[9] == "3",
            "the tail row leaves phase 2 visibly instead of being dropped or mislabelled");
        string evidence = File.ReadAllText(Path.Combine(scratch, "projectile-case.json"));
        Require(evidence.Contains("\"gc0\":2"),
            "the GC window opens at the baseline of the interval that contains the switch and closes on the last"
                + " phase-2 interval, so the collection inside the switch interval counts and the tail does not: " + evidence);
        Require(evidence.Contains("\"frames\":2"),
            "the active distribution covers the switch interval and the first full phase-2 interval");
        Require(evidence.Contains("\"framesOver50\":0"), "short offline intervals are not reported as long frames");
    }

    // The reflection transport the product really runs between the end of TickProjectileSync
    // and the start of RefreshResourceTelemetry: one private zero-parameter tick and one
    // shared send entry whose first parameter is the private nested peer type. Both are
    // resolved by their exact declared signature, installed once each with the single shared
    // finalizer, and registered as timing/GC-only rows. This is an explicit offline stand-in:
    // it says nothing about a native reflection business run.
    private static void ReflectionTransportExact()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.transport");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        RequireTransportSignature();
        RequireResolutionNegatives();
        Require(probe.caseHeapNames[ObservedNames.Length + LowLevelNames.Length]
                == "TickProjectileReflectionTransport"
            && probe.caseHeapNames[ObservedNames.Length + LowLevelNames.Length + 1]
                == "SendReflectionTransportPacket",
            "the reflection transport is registered after the low-level creation points");
        Require(!probe.caseHeapSampled[ObservedNames.Length + LowLevelNames.Length]
            && !probe.caseHeapSampled[ObservedNames.Length + LowLevelNames.Length + 1],
            "both reflection transport members record the clock and the GC boundary only");
        MethodInfo tick = PluginMethod("TickProjectileReflectionTransport");
        MethodInfo send = ReflectionSendMethod();
        Require(probe.caseHeapMethods.ContainsKey(tick) && probe.caseHeapMethods.ContainsKey(send),
            "both exact reflection transport members are registered by their own MethodInfo");
        Require(HasPatch(tick, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id)
            && OwnedHandlerCount(tick, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id) == 1
            && OwnedHandlerCount(tick, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id) == 1,
            "the transport tick carries exactly one prefix and one settlement finalizer");
        Require(HasPatch(send, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id)
            && OwnedHandlerCount(send, "CaseHeapBefore", HarmonyPatchType.Prefix, harmony.Id) == 1
            && OwnedHandlerCount(send, "CaseHeapFinally", HarmonyPatchType.Finalizer, harmony.Id) == 1,
            "the shared send entry carries exactly one prefix and one settlement finalizer");
        Require(OwnedHandlerCount(tick, "CaseHeapSpawnBefore", HarmonyPatchType.Prefix, harmony.Id) == 0
            && OwnedHandlerCount(send, "CaseHeapSpawnBefore", HarmonyPatchType.Prefix, harmony.Id) == 0,
            "the typed spawn prefix is not bound onto a member that does not declare that parameter");
        Require(OwnedPatchCount(tick, HarmonyPatchType.Postfix, harmony.Id) == 0
            && OwnedPatchCount(send, HarmonyPatchType.Postfix, harmony.Id) == 0,
            "the reflection transport observer installs no postfix");
        // Allocation off installs neither transport hook.
        RealPlayProbe off = Fresh(false);
        Harmony offHarmony = new Harmony("etgm.tests.projectile-case-observation.transport-off");
        off.InstallProjectileCaseDiagnostics(offHarmony);
        Require(OwnedPatchCount(tick, HarmonyPatchType.Prefix, offHarmony.Id) == 0
            && OwnedPatchCount(tick, HarmonyPatchType.Finalizer, offHarmony.Id) == 0
            && OwnedPatchCount(send, HarmonyPatchType.Prefix, offHarmony.Id) == 0
            && OwnedPatchCount(send, HarmonyPatchType.Finalizer, offHarmony.Id) == 0,
            "allocation off installs no reflection transport hook");
        offHarmony.UnpatchSelf();
        harmony.UnpatchSelf();
    }

    // The four real send routes the shared entry is reached through. The entry is measured
    // once per real send regardless of which route called it, and the route that deliberately
    // faults still settles its own record and propagates its own exception object.
    private static void ReflectionSendRoutes()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.transport-routes");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1600;
        plugin.RunReflectionHello();
        plugin.RunReflectionOffer();
        plugin.RunReflectionAccept();
        plugin.RunReflectionAck();
        Require(EtgMultiplayer.EtgMultiplayerPlugin.reflectionSendCalls == 4,
            "the four real routes reached the shared send entry once each");
        Require(probe.caseHeapSamples.Count == 4 && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "each real send settled exactly one record, got " + probe.caseHeapSamples.Count);
        foreach (CaseHeapSample sample in probe.caseHeapSamples)
        {
            Require(probe.caseHeapNames[sample.method] == "SendReflectionTransportPacket"
                && !sample.heapSampled && !sample.exception && sample.depth == 0 && sample.frame == 1600,
                "every route's send is one timing/GC record with no live-heap number");
        }
        // The tick itself is one record, plus one record for the single send it really makes.
        int beforeTick = probe.caseHeapSamples.Count;
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = delegate {
            instance.pluginAccessorSend();
        };
        plugin.RunTickProjectileReflectionTransport();
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = null;
        Require(probe.caseHeapSamples.Count == beforeTick + 2 && probe.caseHeapDrops == 0,
            "the tick plus the one send it made settle two records, got "
                + (probe.caseHeapSamples.Count - beforeTick));
        Require(probe.caseHeapNames[probe.caseHeapSamples[beforeTick].method] == "SendReflectionTransportPacket"
            && probe.caseHeapSamples[beforeTick].depth == 1
            && probe.caseHeapNames[probe.caseHeapSamples[beforeTick + 1].method] == "TickProjectileReflectionTransport"
            && probe.caseHeapSamples[beforeTick + 1].depth == 0,
            "the send made inside the tick is nested one level below it");
        CaseHeapSample outer = probe.caseHeapSamples[beforeTick + 1];
        Require(probe.caseHeapSamples[beforeTick].startTick >= outer.startTick
            && probe.caseHeapSamples[beforeTick].endTick <= outer.endTick,
            "the transport tick interval contains the send it really made");
        // A faulting transport still settles its own record and keeps its exception object.
        Exception fault = new InvalidOperationException("offline reflection transport failure");
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportFault = fault;
        int beforeFault = probe.caseHeapSamples.Count;
        bool propagated = false;
        try { plugin.RunTickProjectileReflectionTransport(); }
        catch (InvalidOperationException error) { propagated = ReferenceEquals(error, fault); }
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportFault = null;
        Require(propagated, "the transport fault object propagates unchanged through prefix and finalizer");
        Require(probe.caseHeapSamples.Count == beforeFault + 1 && probe.caseHeapSamples[beforeFault].exception
            && probe.caseHeapNames[probe.caseHeapSamples[beforeFault].method] == "TickProjectileReflectionTransport"
            && probe.caseHeapNesting == 0,
            "the unwinding transport call is one marked record and nesting is restored");
        // Phase gate: outside the active phases the transport records nothing at all.
        probe.projectileCasePhase = 3;
        int offline = probe.caseHeapSamples.Count;
        plugin.RunTickProjectileReflectionTransport();
        plugin.RunReflectionHello();
        Require(probe.caseHeapSamples.Count == offline && probe.caseHeapDrops == 0 && probe.caseHeapNesting == 0,
            "outside the active phases the reflection transport records nothing and drops nothing");
        // Capacity: overflow of the bounded buffer is counted, never a silent loss.
        probe.projectileCasePhase = 2;
        probe.caseHeapSamples = new List<CaseHeapSample>(1);
        probe.caseHeapDrops = 0;
        plugin.RunReflectionHello();
        plugin.RunReflectionOffer();
        Require(probe.caseHeapSamples.Count == 1 && probe.caseHeapDrops == 1 && probe.caseHeapNesting == 0,
            "the bounded buffer keeps one send record and counts the overflow as a drop");
        probe.WriteProjectileCaseDiagnostics();
        harmony.UnpatchSelf();
    }

    // The observer's own two previously untimed regions: the head a prefix spends before it
    // publishes its start tick and the tail a finalizer spends after it captures the end
    // tick, both on the same Stopwatch clock. Containment is asserted, so a boundary that
    // drifted outside its own row could not pass.
    private static void ObserverOwnBoundaries()
    {
        RealPlayProbe probe = Fresh(true);
        harmony = new Harmony("etgm.tests.projectile-case-observation.boundaries");
        probe.InstallProjectileCaseDiagnostics(harmony);
        probe.PrepareProjectileCaseDiagnostics(4, 5);
        probe.projectileCasePhase = 2;
        ResetSamples(probe);
        Time.frameCount = 1700;
        DriveObserved();
        int expected = ObservedNames.Length + LowLevelNames.Length + 1 + 4;
        Require(probe.caseHeapSamples.Count == expected && probe.caseHeapDrops == 0,
            "every observed call settled exactly one row for the boundary check, got "
                + probe.caseHeapSamples.Count);
        foreach (CaseHeapSample sample in probe.caseHeapSamples)
        {
            string name = probe.caseHeapNames[sample.method];
            Require(sample.prefixTick <= sample.startTick && sample.startTick <= sample.endTick
                && sample.endTick <= sample.finalTick,
                "the observer-own boundaries frame the recorded interval exactly for " + name);
            Require(sample.startTick - sample.prefixTick >= 0 && sample.finalTick - sample.endTick >= 0,
                "the observer-own head and tail are both non-negative for " + name);
        }
        // Containment across nesting: an inner row's whole boundary span is inside its caller's.
        ResetSamples(probe);
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = delegate {
            instance.pluginAccessorSend();
        };
        plugin.RunTickProjectileReflectionTransport();
        EtgMultiplayer.EtgMultiplayerPlugin.reflectionTransportBody = null;
        Require(probe.caseHeapSamples.Count == 2, "the nested transport series settled two rows");
        CaseHeapSample inner = probe.caseHeapSamples[0];
        CaseHeapSample outer = probe.caseHeapSamples[1];
        Require(inner.prefixTick >= outer.prefixTick && outer.finalTick >= inner.finalTick,
            "the outer row's observer-own boundaries contain the nested row's boundaries");
        // The published table carries the same boundaries, with the original 14 columns first.
        probe.WriteProjectileCaseDiagnostics();
        string[] rows = File.ReadAllLines(Path.Combine(scratch, "projectile-case-heap.tsv"));
        Require(rows.Length == 3, "the boundary table holds a header plus the two nested rows");
        string[] outerCells = rows[2].Split('\t');
        Require(outerCells.Length == 18
            && outerCells[2] == "TickProjectileReflectionTransport"
            && outerCells[9] == outer.endTick.ToString(CultureInfo.InvariantCulture)
            && outerCells[14] == outer.prefixTick.ToString(CultureInfo.InvariantCulture)
            && outerCells[15] == outer.finalTick.ToString(CultureInfo.InvariantCulture),
            "the published row names the same end tick and both observer-own boundaries");
        double prefixMs, tailMs, elapsedMs;
        Require(double.TryParse(outerCells[3], NumberStyles.Float, CultureInfo.InvariantCulture, out elapsedMs)
            && double.TryParse(outerCells[16], NumberStyles.Float, CultureInfo.InvariantCulture, out prefixMs)
            && double.TryParse(outerCells[17], NumberStyles.Float, CultureInfo.InvariantCulture, out tailMs)
            && prefixMs >= 0 && tailMs >= 0 && elapsedMs >= 0,
            "the published head, body and tail are all published as real non-negative milliseconds");
        harmony.UnpatchSelf();
    }
}
