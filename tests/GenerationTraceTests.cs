using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace UnityEngine
{
    public class GameObject { }
    public class AsyncOperation { public bool isDone, allowSceneActivation; public float progress; }
    public static class Time
    {
        public static bool failRead;
        private static float value;
        public static float realtimeSinceStartup
        {
            get { if (failRead) throw new InvalidOperationException("clock unavailable"); return value; }
            set { Time.value = value; }
        }
    }
    public static class Random
    {
        public struct State { public int value; }
        public static State state;
    }
}
namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public HarmonyMethod(Type type, string name) { }
        public HarmonyMethod(MethodInfo method) { }
    }
    public class Harmony
    {
        public readonly List<MethodInfo> methods = new List<MethodInfo>();
        public void Patch(MethodInfo method, HarmonyMethod postfix) { methods.Add(method); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] args)
        { return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null); }
    }
}
namespace Dungeonator
{
    public class TileIndices { }
    public class TilemapDecoSettings { }
    public class DungeonData
    {
        public IEnumerator Apply(TileIndices indices, TilemapDecoSettings deco, tk2dTileMap map) { return null; }
    }
    public class Dungeon
    {
        public IEnumerator Regenerate(bool cleanup) { return null; }
        private IEnumerator PostDungeonGenerationCleanup() { return null; }
    }
}
public class tk2dTileMap { }
public class GameLevelDefinition { }
public class TK2DDungeonAssembler
{
    public IEnumerator ConstructTK2DDungeon(Dungeonator.Dungeon dungeon, tk2dTileMap map) { return null; }
}
public class GameManager
{
    private IEnumerator LoadNextLevelAsync_CR(GameLevelDefinition level) { return null; }
    private IEnumerator EndLoadNextLevelAsync_CR(UnityEngine.AsyncOperation operation, UnityEngine.GameObject hierarchy, bool handoff) { return null; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Floor { public int generation = 3; }
        private Floor currentFloorDescriptor = new Floor();
        private uint sessionEpoch = 17;
        private bool sessionStarted = true, generationAssemblyOpen = true;
        private Dungeonator.Dungeon generationAssemblyDungeon;
        private StreamWriter fileLog;
        private static EtgMultiplayerPlugin Instance;
        private void LogBoth(string text) { }
        private static int checks;
        private static void Check(bool value, string name)
        { if (!value) throw new Exception("FAIL: " + name); checks++; }

        private sealed class Native : IEnumerator, IDisposable
        {
            public int moves, currents, disposals, resets, limit = 2;
            public bool failMove, failCurrent, failDispose, failReset;
            public readonly Exception failure = new InvalidOperationException("original native exception");
            public readonly object token = new object();
            public object Current { get { currents++; if (failCurrent) throw failure; return token; } }
            public bool MoveNext()
            {
                moves++;
                UnityEngine.Random.state = new UnityEngine.Random.State { value = UnityEngine.Random.state.value + 3 };
                if (failMove) throw failure;
                return moves <= limit;
            }
            public void Reset() { resets++; if (failReset) throw failure; moves = 0; }
            public void Dispose() { disposals++; if (failDispose) throw failure; }
        }
        private sealed class NonDisposable : IEnumerator
        {
            public object Current { get { return null; } }
            public bool MoveNext() { return false; }
            public void Reset() { }
        }
        private static EtgMultiplayerPlugin Probe(string path)
        {
            UnityEngine.Time.failRead = false;
            UnityEngine.Time.realtimeSinceStartup = 0;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.fileLog = new StreamWriter(path) { AutoFlush = true };
            Instance = p;
            return p;
        }
        private static Exception Caught(Action action)
        { try { action(); return null; } catch (Exception error) { return error; } }

        private static IEnumerator NativeStates()
        {
            for (int i = 0; i < 1000; i++) yield return i;
        }

        private sealed class AsyncWait : IEnumerator
        {
            public UnityEngine.AsyncOperation async;
            public int moves;
            public object Current { get { return null; } }
            public bool MoveNext() { moves++; return true; }
            public void Reset() { }
        }

        private static string NativePc(IEnumerator iterator)
        {
            FieldInfo field = iterator.GetType().GetField("$PC", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? iterator.GetType().GetField("<>1__state", BindingFlags.Instance | BindingFlags.NonPublic);
            return Convert.ToString(field.GetValue(iterator));
        }

        private static void FreshnessTests(string root)
        {
            EtgMultiplayerPlugin p = Probe(Path.Combine(root, "freshness.log"));
            IEnumerator native = NativeStates();
            IEnumerator traced = p.TraceNativeGeneration(native, "end-load", native);
            string before = NativePc(native);
            traced.MoveNext();
            string after = NativePc(native);
            Check(before != after, "native iterator changes state at yield");
            UnityEngine.Time.realtimeSinceStartup = 10;
            string summary = p.NativeGenerationTraceSummary();
            Check(summary.Contains("/pcNow=" + after), "wait summary reads current PC after throttled yield");
            Check(summary.Contains("/pcSample=" + before) && summary.Contains("/pcSampleAge=10.000")
                && summary.Contains("/pcSampleStatus=running"), "cached PC has age and sampling phase");
            Check(summary.Contains("/stepAge=10.000"), "last native step has independent age");
            Check(NativePc(native) == after, "summary does not advance native iterator");
            Check(summary.Contains("/iterator=" + native.GetType().FullName), "summary identifies native iterator type");
            string firstId = p.nativeGenerationSteps[0].instance;
            IEnumerator second = NativeStates();
            p.TraceNativeGeneration(second, "end-load", second);
            Check(p.nativeGenerationSteps[1].instance != firstId, "same-stage instances have distinct identities");
            p.nativeGenerationTraceLines = 64;
            UnityEngine.Time.realtimeSinceStartup = 30;
            traced.MoveNext();
            after = NativePc(native);
            summary = p.NativeGenerationTraceSummary();
            Check(summary.Contains("/pcNow=" + after) && p.nativeGenerationTraceLines == 64,
                "current PC remains readable after output cap");
            Check(summary.Contains("/pcSampleAge=30.000") && summary.Contains("/stepAge=0.000"),
                "capped sample age is distinct from recent native step");
            WeakReference weak = (WeakReference)typeof(NativeGenerationRecord).GetField("native",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p.nativeGenerationSteps[0]);
            weak.Target = null;
            Check(p.NativeGenerationTraceSummary().Contains("/pcNow=collected"), "collected iterator is explicit not stale PC");
            GC.KeepAlive(native); GC.KeepAlive(traced); GC.KeepAlive(second);
            p.ClearNativeGenerationTrace();
            second = NativeStates();
            p.TraceNativeGeneration(second, "end-load", second);
            Check(p.nativeGenerationSteps[0].instance != firstId, "same-floor reset does not reuse instance identity");
            Check(p.NativeGenerationTraceSummary().Contains("/stepAge=unknown"), "unstepped iterator has no invented step time");
            p.nativeGenerationSteps[0].sampleAt = 31;
            Check(p.NativeGenerationTraceSummary().Contains("/pcSampleAge=unknown"), "backwards sample clock is unknown");
            p.nativeGenerationSteps[0].sampleAt = float.NaN;
            Check(p.NativeGenerationTraceSummary().Contains("/pcSampleAge=unknown"), "nonfinite sample clock is unknown");
            p.ClearNativeGenerationTrace();
            AsyncWait wait = new AsyncWait { async = new UnityEngine.AsyncOperation { progress = .9f } };
            p.TraceNativeGeneration(wait, "end-load", wait);
            summary = p.NativeGenerationTraceSummary();
            Check(summary.Contains("/asyncDone=False/activation=False/progress=0.900") && wait.moves == 0,
                "native async wait flags are observed without scheduling");
            wait.async.isDone = true;
            Check(p.NativeGenerationTraceSummary().Contains("/asyncDone=True/activation=False"),
                "async completion does not imply scene activation");
            wait.async.isDone = true; wait.async.allowSceneActivation = true; wait.async.progress = 1;
            Check(p.NativeGenerationTraceSummary().Contains("/asyncDone=True/activation=True/progress=1.000"),
                "async wait observations are current");
            wait.async = null;
            Check(p.NativeGenerationTraceSummary().Contains("/async=none"), "absent async operation is explicit");
            GC.KeepAlive(wait);
            Native fault = new Native();
            IEnumerator faultTrace = p.TraceNativeGeneration(fault, "clock-fault", fault);
            UnityEngine.Time.failRead = true;
            Check(faultTrace.MoveNext() && fault.moves == 1, "diagnostic clock failure does not stop native step");
            fault.failMove = true;
            Check(ReferenceEquals(Caught(delegate { faultTrace.MoveNext(); }), fault.failure),
                "diagnostic clock failure does not replace native exception");
            UnityEngine.Time.failRead = false;
            p.fileLog.Dispose();
        }

        private static void Tests(string root)
        {
            EtgMultiplayerPlugin p = Probe(Path.Combine(root, "normal.log"));
            Native n = new Native();
            IEnumerator e = p.TraceNativeGeneration(n, "apply", n);
            Check(n.moves == 0 && n.currents == 0, "construction does not advance native iterator");
            Check(e.MoveNext() && n.moves == 1 && n.currents == 0, "exactly one native MoveNext per step");
            Check(ReferenceEquals(e.Current, n.token) && n.currents == 1, "Current preserves exact yield token");
            Check(e.MoveNext() && !e.MoveNext() && n.moves == 3, "completion preserves native return sequence");
            Check(p.NativeGenerationTraceSummary().Contains("apply:completed/moves=3"), "completion is observable");
            Check(p.NativeGenerationTraceSummary().Contains("pcSample=unknown"), "unknown program counter is not invented");
            ((IDisposable)e).Dispose();
            Check(n.disposals == 1 && p.NativeGenerationTraceSummary().Contains("completed"), "dispose retains completed status");
            e.Reset();
            Check(n.resets == 1 && e.MoveNext(), "native reset is delegated");
            Check(p.nativeGenerationTraceLines < 8, "ordinary yield logs are throttled");
            p.fileLog.Dispose();

            p = Probe(Path.Combine(root, "faults.log"));
            n = new Native { failMove = true };
            e = p.TraceNativeGeneration(n, "regenerate", n);
            Check(ReferenceEquals(Caught(delegate { e.MoveNext(); }), n.failure), "MoveNext rethrows original exception");
            Check(p.NativeGenerationTraceSummary().Contains("move-fault"), "native move fault retained");
            n.failCurrent = true;
            Check(ReferenceEquals(Caught(delegate { object ignored = e.Current; }), n.failure), "Current rethrows original exception");
            n.failReset = true;
            Check(ReferenceEquals(Caught(delegate { e.Reset(); }), n.failure), "Reset rethrows original exception");
            n.failDispose = true;
            Check(ReferenceEquals(Caught(delegate { ((IDisposable)e).Dispose(); }), n.failure), "Dispose rethrows original exception");
            for (int i = 0; i < 30; i++) Caught(delegate { e.MoveNext(); });
            Check(p.nativeGenerationTraceErrors == 8, "native exception output capped separately");
            p.fileLog.Dispose();
            Check(File.ReadAllText(Path.Combine(root, "faults.log")).Contains("original native exception"), "native exception detail logged");
            Check(ReferenceEquals(Caught(delegate { e.MoveNext(); }), n.failure), "closed logger cannot mask native failure");

            p = Probe(Path.Combine(root, "limits.log"));
            n = new Native { limit = 1000 };
            e = p.TraceNativeGeneration(n, "apply", n);
            for (int i = 0; i < 100; i++) { UnityEngine.Time.realtimeSinceStartup += 6; e.MoveNext(); }
            Check(p.nativeGenerationTraceLines == 64 && n.moves == 100, "line cap does not stop native work");
            for (int i = 0; i < 20; i++) p.TraceNativeGeneration(n, "extra", n);
            Check(p.nativeGenerationSteps.Count == 8, "stage retention is bounded");
            Check(ReferenceEquals(p.TraceNativeGeneration(n, "excess", n), n), "stage cap returns untouched iterator");
            foreach (FieldInfo field in typeof(NativeGenerationRecord).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                Check(!typeof(IEnumerator).IsAssignableFrom(field.FieldType), "retained summary does not own native coroutine");
            p.fileLog.Dispose();

            p = Probe(Path.Combine(root, "scope.log"));
            n = new Native { limit = 100 };
            e = p.TraceNativeGeneration(n, "old", n);
            int lines = p.nativeGenerationTraceLines;
            p.sessionEpoch++;
            e.MoveNext();
            Check(p.nativeGenerationTraceLines == lines && n.moves == 1, "old epoch is silent but native work continues");
            Check(p.NativeGenerationTraceSummary() == "unobserved", "old epoch omitted from summary");
            IEnumerator fresh = p.TraceNativeGeneration(new Native(), "fresh", new Native());
            Check(p.nativeGenerationSteps.Count == 1, "new epoch replaces retained summary");
            p.currentFloorDescriptor.generation++;
            lines = p.nativeGenerationTraceLines;
            fresh.MoveNext();
            Check(p.nativeGenerationTraceLines == lines, "old floor is silent");
            e = p.TraceNativeGeneration(n, "reset-scope", n);
            p.ClearNativeGenerationTrace();
            e.MoveNext();
            Check(p.nativeGenerationSteps.Count == 0 && p.nativeGenerationTraceLines == 0, "reset prevents stale same-floor writes");
            p.sessionStarted = false;
            Check(ReferenceEquals(p.TraceNativeGeneration(n, "offline", n), n), "offline bypass is transparent");
            p.sessionStarted = true; p.currentFloorDescriptor = null;
            Check(ReferenceEquals(p.TraceNativeGeneration(n, "no-floor", n), n), "missing descriptor bypass is transparent");
            Check(p.TraceNativeGeneration(null, "null", null) == null, "null iterator remains null");
            p.fileLog.Dispose();

            p = Probe(Path.Combine(root, "random.log"));
            n = new Native { limit = 1 };
            e = n;
            UnityEngine.Random.state = new UnityEngine.Random.State { value = 10 };
            IsolatePreloadRandom(ref e);
            Check(e.MoveNext() && UnityEngine.Random.state.value == 10, "trace preserves outer random state");
            UnityEngine.Random.state = new UnityEngine.Random.State { value = 90 };
            Check(!e.MoveNext() && UnityEngine.Random.state.value == 90, "trace preserves interleaved outer random state");
            n = new Native { failMove = true }; e = n;
            Dungeonator.Dungeon dungeon = new Dungeonator.Dungeon();
            IsolateRegenerateRandom(dungeon, ref e);
            Check(ReferenceEquals(p.generationAssemblyDungeon, dungeon), "generation assembly ownership unchanged");
            Check(ReferenceEquals(Caught(delegate { e.MoveNext(); }), n.failure) && UnityEngine.Random.state.value == 90,
                "native failure retains random isolation");
            e = new NonDisposable();
            ObserveNativeGeneration(typeof(Dungeonator.DungeonData).GetMethod("Apply"), ref e);
            Check(!e.MoveNext() && Caught(delegate { ((IDisposable)e).Dispose(); }) == null, "optional Dispose stays optional");
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            p.InstallGenerationRandomHooks(harmony);
            Check(harmony.methods.Count == 6, "all six native stages hooked");
            p.fileLog.Dispose();
            FreshnessTests(root);
        }
        public static int Main(string[] args)
        {
            try { Tests(args[0]); Console.WriteLine("GENERATION-TRACE checks=" + checks + " failures=0"); return 0; }
            catch (Exception error) { Console.WriteLine(error); return 1; }
        }
    }
}
