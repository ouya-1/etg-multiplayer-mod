using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GenerationTraceTailState
        {
            internal readonly List<NativeGenerationRecord> nativeGenerationSteps = new List<NativeGenerationRecord>();
            internal long nativeGenerationTraceSerial;
            internal uint nativeGenerationTraceEpoch;
            internal int nativeGenerationTraceFloor, nativeGenerationTraceLines, nativeGenerationTraceErrors;
        }
        private readonly GenerationTraceTailState generationTraceTailState = new GenerationTraceTailState();
        private int NativeGenerationFloor { get { return currentFloorDescriptor == null ? 0 : currentFloorDescriptor.generation; } }

        private void InstallNativeGenerationTraceHooks(Harmony harmony)
        {
            MethodInfo[] methods = {
                AccessTools.Method(typeof(Dungeonator.DungeonData), "Apply",
                    new Type[] { typeof(Dungeonator.TileIndices), typeof(Dungeonator.TilemapDecoSettings), typeof(tk2dTileMap) }),
                AccessTools.Method(typeof(TK2DDungeonAssembler), "ConstructTK2DDungeon",
                    new Type[] { typeof(Dungeonator.Dungeon), typeof(tk2dTileMap) }),
                AccessTools.Method(typeof(Dungeonator.Dungeon), "PostDungeonGenerationCleanup", Type.EmptyTypes),
                AccessTools.Method(typeof(GameManager), "EndLoadNextLevelAsync_CR",
                    new Type[] { typeof(AsyncOperation), typeof(GameObject), typeof(bool) })
            };
            foreach (MethodInfo method in methods)
            {
                if (method == null || method.ReturnType != typeof(IEnumerator))
                    throw new MissingMethodException("Native generation trace target missing or not IEnumerator.");
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveNativeGeneration"));
            }
        }

        public static void ObserveNativeGeneration(MethodBase __originalMethod, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            __result = plugin.TraceNativeGeneration(__result,
                __originalMethod.DeclaringType.Name + "." + __originalMethod.Name, __result);
        }

        private void ClearNativeGenerationTrace()
        {
            generationTraceTailState.nativeGenerationTraceSerial++;
            generationTraceTailState.nativeGenerationSteps.Clear();
            generationTraceTailState.nativeGenerationTraceLines = generationTraceTailState.nativeGenerationTraceErrors = 0;
            generationTraceTailState.nativeGenerationTraceEpoch = sessionEpoch;
            generationTraceTailState.nativeGenerationTraceFloor = NativeGenerationFloor;
        }

        private IEnumerator TraceNativeGeneration(IEnumerator inner, string stage, IEnumerator native)
        {
            if (inner == null || !sessionStarted || NativeGenerationFloor <= 0) return inner;
            // Observation must never prevent the original coroutine from being scheduled.
            try
            {
                if (generationTraceTailState.nativeGenerationTraceEpoch != sessionEpoch || generationTraceTailState.nativeGenerationTraceFloor != NativeGenerationFloor)
                    ClearNativeGenerationTrace();
                if (generationTraceTailState.nativeGenerationSteps.Count >= 8) return inner;
                NativeGenerationStep step = new NativeGenerationStep(this, inner, native, stage);
                generationTraceTailState.nativeGenerationSteps.Add(step.record);
                step.Observe("created", null, true);
                return step;
            }
            catch (Exception) { return inner; }
        }

        private string NativeGenerationTraceSummary()
        {
            try
            {
                StringBuilder text = new StringBuilder();
                foreach (NativeGenerationRecord step in generationTraceTailState.nativeGenerationSteps)
                {
                    if (!sessionStarted || step.epoch != sessionEpoch || step.floor != NativeGenerationFloor) continue;
                    if (text.Length > 0) text.Append(';');
                    text.Append(step.stage).Append(':').Append(step.status)
                        .Append("/moves=").Append(step.moves).Append("/pcSample=").Append(step.pc)
                        .Append("/pcSampleAge=").Append(step.Age(step.sampleAt))
                        .Append("/pcSampleStatus=").Append(step.sampleStatus)
                        .Append("/stepAge=").Append(step.Age(step.lastStepAt))
                        .Append("/instance=").Append(step.instance)
                        .Append("/iterator=").Append(step.iterator)
                        .Append('/').Append(step.ReadNativeState());
                }
                return text.Length == 0 ? "unobserved" : text.ToString();
            }
            catch (Exception) { return "unavailable"; }
        }

        private sealed class NativeGenerationRecord
        {
            public string stage, status = "created", pc = "unknown";
            public string sampleStatus = "unobserved", instance, iterator;
            public float sampleAt = -1f, lastStepAt = -1f;
            public long moves;
            public uint epoch;
            public int floor;
            private readonly WeakReference native;
            private readonly FieldInfo programCounter, asyncOperation;

            public NativeGenerationRecord(IEnumerator iterator)
            {
                native = new WeakReference(iterator);
                Type type = iterator.GetType();
                this.iterator = type.FullName;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                programCounter = type.GetField("$PC", flags) ?? type.GetField("<>1__state", flags);
                asyncOperation = type.GetField("async", flags);
                if (asyncOperation != null && asyncOperation.FieldType != typeof(AsyncOperation)) asyncOperation = null;
            }

            public string Age(float observedAt)
            {
                float age = Time.realtimeSinceStartup - observedAt;
                return observedAt < 0f || age < 0f || float.IsNaN(age) || float.IsInfinity(age)
                    ? "unknown" : age.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            }

            public string ProgramCounter(object target)
            {
                try { return programCounter == null ? "unknown" : Convert.ToString(programCounter.GetValue(target)); }
                catch (Exception) { return "unavailable"; }
            }

            public string ReadNativeState()
            {
                // A wait summary can outlive the coroutine; never retain its dungeon graph.
                object target = native.Target;
                if (target == null) return "pcNow=collected/async=collected";
                string state = "pcNow=" + ProgramCounter(target);
                if (asyncOperation == null) return state + "/async=n/a";
                try
                {
                    AsyncOperation operation = asyncOperation.GetValue(target) as AsyncOperation;
                    return state + (operation == null ? "/async=none" : "/asyncDone=" + operation.isDone
                        + "/activation=" + operation.allowSceneActivation + "/progress="
                        + operation.progress.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
                }
                catch (Exception) { return state + "/async=unavailable"; }
            }
        }

        private sealed class NativeGenerationStep : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin owner;
            private readonly IEnumerator inner, native;
            private readonly long serial;
            private readonly uint epoch;
            private readonly int floor;
            private readonly float started;
            private float nextLog;
            public readonly NativeGenerationRecord record;

            public NativeGenerationStep(EtgMultiplayerPlugin owner, IEnumerator inner, IEnumerator native, string stage)
            {
                this.owner = owner; this.inner = inner; this.native = native;
                serial = owner.generationTraceTailState.nativeGenerationTraceSerial; epoch = owner.sessionEpoch; floor = owner.NativeGenerationFloor;
                record = new NativeGenerationRecord(native) { stage = stage, epoch = epoch, floor = floor,
                    instance = serial + "." + (owner.generationTraceTailState.nativeGenerationSteps.Count + 1) };
                started = Time.realtimeSinceStartup;
            }

            public bool Active
            {
                get { return owner.sessionStarted && owner.sessionEpoch == epoch && owner.NativeGenerationFloor == floor
                    && owner.generationTraceTailState.nativeGenerationTraceSerial == serial; }
            }

            public string ProgramCounter()
            {
                return record.ProgramCounter(native);
            }

            public void Observe(string state, Exception error, bool force)
            {
                if (!Active) return;
                record.status = state;
                try
                {
                    float now = Time.realtimeSinceStartup;
                    if (error != null)
                    {
                        if (owner.generationTraceTailState.nativeGenerationTraceErrors >= 8) return;
                        owner.generationTraceTailState.nativeGenerationTraceErrors++;
                    }
                    else
                    {
                        if ((!force && now < nextLog) || owner.generationTraceTailState.nativeGenerationTraceLines >= 64) return;
                        owner.generationTraceTailState.nativeGenerationTraceLines++;
                    }
                    nextLog = now + 5f;
                    record.pc = ProgramCounter();
                    record.sampleAt = now;
                    record.sampleStatus = state;
                    if (owner.fileLog == null) return;
                    // Write directly: Unity's error callback must not recursively log this event.
                    owner.fileLog.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")
                        + " FLOOR-NATIVE-STAGE floor=" + floor + " epoch=" + epoch + " stage=" + record.stage
                        + " status=" + record.status + " moves=" + record.moves + " pc=" + record.pc
                        + " instance=" + record.instance
                        + " elapsed=" + (now - started).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                        + " iterator=" + native.GetType().FullName);
                    if (error != null)
                    {
                        string detail = error.ToString();
                        owner.fileLog.WriteLine(detail.Length <= 4096 ? detail : detail.Substring(0, 4096));
                    }
                    owner.fileLog.Flush();
                }
                catch (Exception) { }
            }

            public object Current
            {
                get
                {
                    try { return inner.Current; }
                    catch (Exception error) { Observe("current-fault", error, true); throw; }
                }
            }

            private void ObserveStepTime()
            {
                if (!Active) return;
                try { record.lastStepAt = Time.realtimeSinceStartup; }
                catch (Exception) { }
            }

            public bool MoveNext()
            {
                if (Active) record.moves++;
                ObserveStepTime();
                Observe("running", null, record.moves == 1);
                try
                {
                    bool more = inner.MoveNext();
                    Observe(more ? "yielded" : "completed", null, !more);
                    return more;
                }
                catch (Exception error) { Observe("move-fault", error, true); throw; }
                finally { ObserveStepTime(); }
            }

            public void Reset()
            {
                try { inner.Reset(); Observe("reset", null, true); }
                catch (Exception error) { Observe("reset-fault", error, true); throw; }
            }

            public void Dispose()
            {
                try
                {
                    IDisposable disposable = inner as IDisposable;
                    if (disposable != null) disposable.Dispose();
                    if (record.status != "completed" && !record.status.EndsWith("-fault")) Observe("disposed", null, true);
                }
                catch (Exception error) { Observe("dispose-fault", error, true); throw; }
            }
        }
    }
}
