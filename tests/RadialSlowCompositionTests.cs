using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull && rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
    }
    public class MonoBehaviour : Object { public GameObject gameObject; }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, MonoBehaviour> components = new Dictionary<Type, MonoBehaviour>();
        public T GetComponent<T>() where T : MonoBehaviour
        {
            MonoBehaviour value;
            return components.TryGetValue(typeof(T), out value) ? (T)value : null;
        }
        public T GetOrAddComponent<T>() where T : MonoBehaviour, new()
        {
            T value = GetComponent<T>();
            if (value == null)
            {
                value = new T();
                value.gameObject = this;
                components[typeof(T)] = value;
            }
            return value;
        }
    }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Lerp(float first, float second, float amount)
        {
            return first + (second - first) * Math.Max(0f, Math.Min(1f, amount));
        }
    }
}

public static class BraveTime { public static float DeltaTime; }
public sealed class HealthHaver : UnityEngine.Object { public bool IsDead; }
public sealed class AIActor : MonoBehaviour
{
    public float LocalTimeScale = 1.2f;
    public HealthHaver healthHaver = new HealthHaver();
    public AIActor() { gameObject = new GameObject(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        internal bool sessionStarted = true;
        internal bool hosting = true;
        internal bool IsClient;

        internal IEnumerator RunSlow(AIActor target, float inTime, float holdTime, float outTime, float modifier)
        {
            return Wrap(target, RadialSlowProgram(target, inTime, holdTime, outTime, modifier));
        }
        internal IEnumerator OriginalSlow(AIActor target, float inTime, float holdTime, float outTime, float modifier)
        {
            return RadialSlowProgram(target, inTime, holdTime, outTime, modifier);
        }
        internal IEnumerator Wrap(AIActor target, IEnumerator routine)
        {
#if COMPOSED_RADIAL_SLOW
            return ComposeRadialSlow(target, routine);
#else
            return routine;
#endif
        }
    }
}

public sealed class WrittenSource : IEnumerator
{
    private readonly AIActor target;
    private readonly float[] values;
    private readonly object[] labels;
    private int index = -1;
    public int moves;
    public WrittenSource(AIActor target, float[] values, params object[] labels)
    {
        this.target = target;
        this.values = values;
        this.labels = labels;
    }
    public object Current { get { return labels[index]; } }
    public bool MoveNext()
    {
        moves++;
        index++;
        bool running = index < values.Length;
        target.LocalTimeScale = running ? values[index] : 1f;
        return running;
    }
    public void Reset() { throw new NotSupportedException(); }
}

public static class RadialSlowCompositionTests
{
    private const float Delta = 0.125f;
    private static int checks;
    private static int failures;

    private static void Check(string name, bool condition)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static void Approx(string name, float actual, float expected)
    {
        Check(name, Math.Abs(actual - expected) < 0.00001f);
        if (Math.Abs(actual - expected) >= 0.00001f)
            Console.WriteLine("VALUE actual=" + actual.ToString("R") + " expected=" + expected.ToString("R"));
    }
    private static void SingleSource()
    {
        float[][] programmes = {
            new float[] { 0f, 4.5f, 2f, 0f },
            new float[] { 0.25f, 0.25f, 0.25f, 0.5f },
            new float[] { 0f, 0.25f, 0f, 1.2f }
        };
        for (int programme = 0; programme < programmes.Length; programme++)
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
            AIActor originalTarget = new AIActor();
            AIActor wrappedTarget = new AIActor();
            float[] fields = programmes[programme];
            IEnumerator original = plugin.OriginalSlow(originalTarget, fields[0], fields[1], fields[2], fields[3]);
            IEnumerator wrapped = plugin.RunSlow(wrappedTarget, fields[0], fields[1], fields[2], fields[3]);
            int mismatches = 0;
            int yields = 0;
            for (int step = 0; step < 60; step++)
            {
                BraveTime.DeltaTime = Delta;
                bool originalRunning = original.MoveNext();
                bool wrappedRunning = wrapped.MoveNext();
                if (originalRunning != wrappedRunning || originalTarget.LocalTimeScale != wrappedTarget.LocalTimeScale)
                    mismatches++;
                if (originalRunning && wrappedRunning && !ReferenceEquals(original.Current, wrapped.Current)) mismatches++;
                if (!originalRunning && !wrappedRunning) break;
                yields++;
            }
            Check("single-original-programme-" + programme, mismatches == 0);
            Check("single-original-duration-" + programme, yields == (programme == 0 ? 52 : programme == 1 ? 6 : 2));
            Approx("single-terminal-" + programme, wrappedTarget.LocalTimeScale, 1f);
        }
    }
    private static void Bells()
    {
        for (int order = 0; order < 2; order++)
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
            AIActor target = new AIActor();
            IEnumerator first = plugin.RunSlow(target, 0f, 4.5f, 2f, 0f);
            IEnumerator second = plugin.RunSlow(target, 0f, 4.5f, 2f, 0f);
            bool firstRunning = true;
            bool secondRunning = false;
            for (int frame = 0; frame <= 68; frame++)
            {
                BraveTime.DeltaTime = Delta;
                if (frame == 16) secondRunning = true;
                if (order == 0 && secondRunning) secondRunning = second.MoveNext();
                if (firstRunning) firstRunning = first.MoveNext();
                if (order == 1 && secondRunning) secondRunning = second.MoveNext();
                if (frame == 36) Approx("bells-first-out-second-hold-order-" + order, target.LocalTimeScale, 0f);
                if (frame == 52) Approx("bells-first-terminal-second-out-order-" + order, target.LocalTimeScale, 0.0625f);
            }
            Check("bells-both-terminal-order-" + order, !firstRunning && !secondRunning);
            Approx("bells-final-restore-order-" + order, target.LocalTimeScale, 1f);
        }
    }
    private static void StrengthOrder()
    {
        for (int order = 0; order < 2; order++)
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
            AIActor target = new AIActor();
            IEnumerator strong = plugin.RunSlow(target, 0f, 0.5f, 0f, 0.2f);
            IEnumerator weak = plugin.RunSlow(target, 0f, 0.5f, 0f, 0.8f);
            BraveTime.DeltaTime = Delta;
            if (order == 0) { strong.MoveNext(); weak.MoveNext(); }
            else { weak.MoveNext(); strong.MoveNext(); }
            Approx("strength-min-order-" + order, target.LocalTimeScale, 0.2f);
        }
    }
    private static void Withdraw()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        AIActor target = new AIActor();
        IEnumerator[] routines = {
            plugin.RunSlow(target, 0f, 0.25f, 0f, 0.2f),
            plugin.RunSlow(target, 0f, 0.5f, 0f, 0.4f),
            plugin.RunSlow(target, 0f, 0.75f, 0f, 0.6f)
        };
        bool[] running = { true, true, true };
        for (int frame = 0; frame <= 6; frame++)
        {
            BraveTime.DeltaTime = Delta;
            for (int source = 0; source < routines.Length; source++)
                if (running[source]) running[source] = routines[source].MoveNext();
            if (frame == 0) Approx("three-sources-min", target.LocalTimeScale, 0.2f);
            if (frame == 2) Approx("first-withdraw-keeps-second", target.LocalTimeScale, 0.4f);
            if (frame == 4) Approx("second-withdraw-keeps-third", target.LocalTimeScale, 0.6f);
        }
        Approx("last-withdraw-restores", target.LocalTimeScale, 1f);
    }
    private static void ZeroAndOutside()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        AIActor emptyTarget = new AIActor();
        IEnumerator empty = plugin.RunSlow(emptyTarget, 0f, 0f, 0f, 0f);
        Check("zero-duration-false", !empty.MoveNext());
        Approx("zero-duration-empty-restore", emptyTarget.LocalTimeScale, 1f);
        AIActor target = new AIActor();
        object holdLabel = new object();
        object outsideLabel = new object();
        IEnumerator hold = plugin.Wrap(target, new WrittenSource(target, new float[] { 0f, 0f }, holdLabel, holdLabel));
        IEnumerator outside = plugin.Wrap(target, new WrittenSource(target, new float[] { 1f }, outsideLabel));
        Check("hold-current-preserved", hold.MoveNext() && ReferenceEquals(hold.Current, holdLabel));
        IEnumerator zero = plugin.RunSlow(target, 0f, 0f, 0f, 0f);
        Check("zero-with-live-source-false", !zero.MoveNext());
        Approx("zero-does-not-release-live-source", target.LocalTimeScale, 0f);
        Check("outside-current-preserved", outside.MoveNext() && ReferenceEquals(outside.Current, outsideLabel));
        Approx("outside-one-does-not-release-hold", target.LocalTimeScale, 0f);
        Check("outside-terminal-false", !outside.MoveNext());
        Approx("outside-terminal-keeps-hold", target.LocalTimeScale, 0f);
        Check("hold-second-current", hold.MoveNext() && ReferenceEquals(hold.Current, holdLabel));
        Check("hold-terminal-false", !hold.MoveNext());
        Approx("last-source-restores", target.LocalTimeScale, 1f);
    }
#if COMPOSED_RADIAL_SLOW
    private static void NativeGateAndLifetime()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        for (int gate = 0; gate < 5; gate++)
        {
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = gate == 0 ? null : plugin;
            plugin.sessionStarted = gate != 1;
            plugin.hosting = gate != 2;
            plugin.IsClient = gate == 3;
            AIActor target = new AIActor();
            object label = new object();
            WrittenSource original = new WrittenSource(target, new float[] { 0.25f }, label);
            IEnumerator result = original;
            EtgMultiplayer.EtgMultiplayerPlugin.NativeRadialSlowPostfix(target, ref result);
            Check("native-gate-" + gate, ReferenceEquals(result, original) == (gate != 4));
            if (gate == 4)
            {
                Check("native-gate-lazy", original.moves == 0);
                Check("native-gate-yield", result.MoveNext() && ReferenceEquals(result.Current, label));
                target.destroyed = true;
                Check("destroyed-target-no-advance", !result.MoveNext() && original.moves == 1);
                Approx("destroyed-target-no-write", target.LocalTimeScale, 0.25f);
            }
        }
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
    }
#endif
    public static int Main()
    {
        SingleSource();
        Bells();
        StrengthOrder();
        Withdraw();
        ZeroAndOutside();
        int commonChecks = checks;
        int commonFailures = failures;
#if COMPOSED_RADIAL_SLOW
        NativeGateAndLifetime();
#endif
        Console.WriteLine("RADIAL-SLOW-COMPOSITION checks=" + checks + " failures=" + failures
            + " commonChecks=" + commonChecks + " commonFailures=" + commonFailures
            + " syntheticFakes=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
