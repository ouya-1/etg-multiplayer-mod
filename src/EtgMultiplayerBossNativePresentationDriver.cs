using System;
using System.Collections;

namespace EtgMultiplayer
{
    // Advances a native presentation enumerator without replacing its yield instructions.
    // In particular, WaitForSeconds still belongs to Unity: this class never decides that
    // such a wait elapsed. MoveNext proves liveness only; false is the sole completion edge.
    public sealed class BossNativePresentationDriver
    {
        public const float DefaultStallSeconds = 30f;
        public const float DefaultMaximumSeconds = 180f;

        public enum Exit
        {
            Running = 0,
            Completed = 1,
            Stalled = 2,
            TimedOut = 3,
            SourceDestroyed = 4,
            Failed = 5,
            Aborted = 6
        }

        private readonly BossNativePresentationScheduler scheduler;
        private readonly Func<bool> sourceAlive;
        private readonly Func<float> unscaledNow;
        private readonly Func<float> timeScale;
        // A native `yield return StartCoroutine(...)` hands a whole child coroutine to Unity. The
        // parent cannot MoveNext until that child finishes, so wall-clock silence there is progress
        // in flight, not a stall. Only the caller knows which instruction that is; without a
        // predicate every instruction keeps the plain MoveNext liveness rule.
        private readonly Func<object, bool> UnityOwnedWait;
        private readonly float stallSeconds;
        private readonly float maximumSeconds;
        private float startedAt = -1f;
        private float lastProgressAt;
        private float lastTickAt = -1f;
        private float lastProgressElapsed;
        private float elapsed;
        private int steps;
        private bool finished;
        private object current;

        public BossNativePresentationDriver(IEnumerator routine, Func<bool> sourceAlive,
            Func<float> unscaledNow, Func<float> timeScale,
            float stallSeconds = DefaultStallSeconds,
            float maximumSeconds = DefaultMaximumSeconds)
            : this(routine, sourceAlive, unscaledNow, timeScale, null, stallSeconds, maximumSeconds)
        {
        }

        public BossNativePresentationDriver(IEnumerator routine, Func<bool> sourceAlive,
            Func<float> unscaledNow, Func<float> timeScale, Func<object, bool> resumed,
            float stallSeconds, float maximumSeconds, Func<object, bool> unityOwnedWait)
            : this(routine, sourceAlive, unscaledNow, timeScale, resumed, stallSeconds, maximumSeconds)
        {
            UnityOwnedWait = unityOwnedWait;
        }

        public BossNativePresentationDriver(IEnumerator routine, Func<bool> sourceAlive,
            Func<float> unscaledNow, Func<float> timeScale, Func<object, bool> resumed,
            float stallSeconds = DefaultStallSeconds,
            float maximumSeconds = DefaultMaximumSeconds)
        {
            if (routine == null) throw new ArgumentNullException("routine");
            if (sourceAlive == null) throw new ArgumentNullException("sourceAlive");
            if (unscaledNow == null) throw new ArgumentNullException("unscaledNow");
            if (timeScale == null) throw new ArgumentNullException("timeScale");
            if (!FinitePositive(stallSeconds) || !FinitePositive(maximumSeconds)
                || maximumSeconds < stallSeconds) throw new ArgumentOutOfRangeException("maximumSeconds");
            if (routine == null) throw new ArgumentNullException("routine");
            this.scheduler = new BossNativePresentationScheduler(routine, resumed ?? (value => true));
            this.sourceAlive = sourceAlive;
            this.unscaledNow = unscaledNow;
            this.timeScale = timeScale;
            this.stallSeconds = stallSeconds;
            this.maximumSeconds = maximumSeconds;
        }

        public int Steps { get { return steps; } }
        public float StartedAt { get { return startedAt; } }
        public float LastProgressAt { get { return lastProgressAt; } }
        public float Elapsed { get { return elapsed; } }
        public float LastProgressElapsed { get { return lastProgressElapsed; } }
        public bool Finished { get { return finished; } }
        public Exit Result { get; private set; }
        public object Current { get { return current; } }
        public Exception Error { get; private set; }

        public bool Tick() { return Tick(true); }

        public bool Tick(bool allowAdvance)
        {
            if (finished) return false;
            float now = unscaledNow();
            if (!FiniteNonnegative(now)) return Finish(Exit.Failed);
            if (startedAt < 0f) startedAt = lastProgressAt = now;
            // Progress is deliberately recorded only after a successful native MoveNext.
            if (now < lastProgressAt) return Finish(Exit.Failed);
            if (lastTickAt >= 0f)
            {
                if (now < lastTickAt) return Finish(Exit.Failed);
                // A native WaitForSeconds is genuinely suspended at zero time scale. Do not
                // manufacture completion, MoveNext or a timeout during that pause; null-yield
                // loops still receive an unscaled watchdog budget.
                bool unityOwned = UnityOwnedWait != null && current != null && UnityOwnedWait(current);
                if (unityOwned)
                {
                    // Unity runs that child coroutine itself; the only wall clock that still applies
                    // is the overall budget, which is checked below.
                    elapsed += now - lastTickAt;
                }
                else if (!(current is UnityEngine.WaitForSeconds) || !ScaledWaitSuspended())
                {
                    float delta = now - lastTickAt;
                    elapsed += delta;
                    lastProgressElapsed += delta;
                }
            }
            lastTickAt = now;
            // ScaledWaitSuspended() can fail the run on its own (NaN/negative time scale). It returns
            // true there so the caller skips the scaled-wait accumulation, which is correct, but the
            // status it recorded must not be thrown away: without this check Tick would answer "still
            // running" for one more frame while Finished is already set.
            if (finished) return false;
            if (elapsed >= maximumSeconds) return Finish(Exit.TimedOut);
            if (lastProgressElapsed >= stallSeconds) return Finish(Exit.Stalled);
            bool alive;
            try { alive = sourceAlive(); }
            catch (Exception error) { Error = error; return Finish(Exit.Failed); }
            if (!alive) return Finish(Exit.SourceDestroyed);
            if (!allowAdvance) return true;
            try
            {
                int advancesBefore = scheduler.AdvanceCalls;
                bool running;
                if (!scheduler.Tick(true, out running))
                {
                    current = null;
                    return Finish(Exit.Failed);
                }
                if (!running) return Finish(Exit.Completed);
                if (scheduler.AdvanceCalls != advancesBefore)
                {
                    current = scheduler.Current;
                    steps++;
                    lastProgressAt = now; // PROGRESS_MARK: only successful MoveNext refreshes liveness.
                    lastProgressElapsed = 0f;
                }
                return true;
            }
            catch (Exception error)
            {
                Error = error;
                return Finish(Exit.Failed);
            }
        }

        public void Abort()
        {
            if (!finished) Finish(Exit.Aborted);
        }

        private bool Finish(Exit result)
        {
            Result = result;
            finished = true;
            current = null;
            return false;
        }

        private bool ScaledWaitSuspended()
        {
            try
            {
                float scale = timeScale();
                if (float.IsNaN(scale) || float.IsInfinity(scale) || scale < 0f)
                {
                    Error = new InvalidOperationException("Invalid Unity time scale");
                    Finish(Exit.Failed);
                    return true;
                }
                return scale == 0f;
            }
            catch (Exception error)
            {
                Error = error;
                Finish(Exit.Failed);
                return true;
            }
        }

        private static bool FinitePositive(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f;
        }

        private static bool FiniteNonnegative(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        }
    }
}
