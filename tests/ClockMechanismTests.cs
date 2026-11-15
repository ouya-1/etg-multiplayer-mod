using System;
using System.Collections.Generic;
using UnityEngine;

// Native position containers only; decoding, admission, history and display are extracted product members.
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public static Vector3 operator *(Vector3 a, float b) { return new Vector3(a.x*b,a.y*b,a.z*b); }
        public static Vector3 operator /(Vector3 a, float b) { return a * (1f/b); }
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) { return a + (b-a)*t; }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { return LerpUnclamped(a,b,Math.Max(0,Math.Min(1,t))); }
        public float sqrMagnitude { get { return x*x+y*y+z*z; } }
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a,b); }
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
        public static float Exp(float value) { return (float)Math.Exp(value); }
        public static float Abs(float value) { return Math.Abs(value); }
    }
}
#if !AUTHORITY_EVENTS && !CLOCK_TICK
public sealed class AIActor { }
public sealed class tk2dSpriteAnimator { }
#endif
namespace EtgMultiplayer
{
    internal sealed class NetworkEnemyReplica { public bool engaged; }
    public partial class EtgMultiplayerPlugin
    {
        private bool listenFailed;
        private double currentDatagramQueueDelay;
        private int snapRxCount, snapInvalidCount, snapUndefinedFlagCount, enemyPoseRejects,
            enemyMissingClears, enemyStaleRejects, unseenSnapWarnings;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>(), tombstones = new HashSet<int>();
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void ProfileEntityRecords(int count) { }
        private void ProfileInvalidPacket(byte type) { }
        private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { }
        private void LogBoth(string text) { }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++; if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        }
        private static bool Near(float a, float b) { return Math.Abs(a - b) < .001f; }
        private static Vector3 RenderEnemy(EnemyState state)
        {
#if CLOCK_TICK
            EtgMultiplayerPlugin driver = new EtgMultiplayerPlugin();
            driver.enemyStates.Add(1, state);
            driver.TickEnemyGhosts(1f);
            return state.actor.transform.position;
#else
            var method = typeof(EtgMultiplayerPlugin).GetMethod("InterpEnemyHistory",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            return method == null
                ? InterpEntityHistory(state.history, state.prev, state.net, state.lastPacket, .1f)
                : (Vector3)method.Invoke(null, new object[] { state, .1f });
#endif
        }
        private EnemyState Add(int id)
        {
            EnemyState state = new EnemyState(); state.actor = new AIActor();
            state.replica = new NetworkEnemyReplica();
            enemyStates[id] = state; return state;
        }
        private void Receive(int id, uint seq, float x, float arrival, float apply, byte clip = 0, byte frame = 0)
        {
            Time.unscaledTime = apply; currentDatagramQueueDelay = apply - arrival;
            byte[] packet = new byte[8 + EnemySnapshotRecordSize]; packet[6] = 1;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)id), 0, packet, 8, 2);
            Buffer.BlockCopy(BitConverter.GetBytes((short)(x * 16)), 0, packet, 10, 2);
            packet[14] = EnemySnapFlagVisible;
            packet[15] = clip; packet[16] = frame;
            Buffer.BlockCopy(BitConverter.GetBytes(seq), 0, packet, 18, 4);
            HandleEnemySnap(packet);
        }
        public static int Main(string[] args)
        {
#if AUTHORITY_EVENTS
            AuthorityChecks(args);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
#else
            EtgMultiplayerPlugin regular = new EtgMultiplayerPlugin(), queued = new EtgMultiplayerPlugin();
            EnemyState a = regular.Add(1), b = queued.Add(1);
            for (int i = 0; i < 3; i++)
            {
                regular.Receive(1, (uint)i + 1, i * .25f, 10f + i * .1f, 10f + i * .1f);
                queued.Receive(1, (uint)i + 1, i * .25f, 10f + i * .1f, 10f + i);
            }
            float x, y, vx, vy, qx, qy, qvx, qvy;
            a.history.TrySample(10.3f, out x, out y, out vx, out vy);
            b.history.TrySample(10.3f, out qx, out qy, out qvx, out qvy);
            Check(Near(vx, 2.5f) && Near(qvx, vx), "queue-delay-does-not-change-arrival-segment-velocity");
            Check(Near(b.lastPacket, 10.2f) && Near(b.lastPoseAt, 12f),
                "arrival-freshness-and-application-diagnostics-remain-distinct");
            Time.unscaledTime = 12f;
            Vector3 rendered = InterpEntityHistory(b.history, b.prev, b.net, b.lastPacket, .1f);
            Check(Near(rendered.x, 1.125f), "delayed-display-predicts-with-arrival-spacing-and-bounded-horizon");
            Console.WriteLine("CLOCK source=unavailable send=unavailable arrival=10.2 queue=1.8 apply=12 display=12"
                + " speed=" + qvx + " target=" + rendered.x);
            queued.Receive(1, 2, 7f, 12f, 12f);
            queued.Receive(1, 3, 8f, 12f, 12f);
            Check(b.sampleSeq == 3 && Near(b.net.x, .5f) && Near(b.lastPacket, 10.2f),
                "reorder-and-conflicting-duplicate-do-not-refresh-age");
            int pooled = queued.enemySamplePool.Count;
            queued.Receive(1, 4, .75f, 12.1f, 12.1f);
            Check(queued.enemySamplePool.Count == pooled, "decoder-reuses-sample-pool");
            b.sampleSeq = uint.MaxValue; b.history.Clear();
            queued.Receive(1, 0, 1f, 13f, 13f);
            queued.Receive(1, 1, 1.25f, 13.1f, 13.1f);
            Check(b.sampleSeq == 1 && b.history.Count == 2, "enemy-sequence-wrap-keeps-forward-history");

            EnemyState burst = queued.Add(2);
            for (int i = 0; i < 3; i++) queued.Receive(2, (uint)i + 1, i*.25f, 20f, 20f);
            burst.history.TrySample(21f, out x, out y, out vx, out vy);
            Check(Near(vx, 2.5f), "same-frame-minimum-spacing-is-preserved");
            Check(Near(x, 1.125f), "same-frame-extrapolation-remains-capped");
            EnemyState deepBurst = queued.Add(6);
            for (int i = 0; i < 20; i++) queued.Receive(6, (uint)i + 1, i * .25f, 100f, 100f);
            Time.unscaledTime = 100.15f;
            Check(Near(RenderEnemy(deepBurst).x, 5.125f),
                "burst-future-history-does-not-freeze-receiver-age-prediction");
            Check(Near(InterpEntityHistory(deepBurst.history, deepBurst.prev, deepBurst.net,
                deepBurst.lastPacket, .1f).x, 4.75f),
                "shared-player-render-clock-remains-independent");
            queued.Receive(6, 21, 5f, 100.1f, 100.1f);
            Time.unscaledTime = 100.15f;
            Check(Near(RenderEnemy(deepBurst).x, 5.125f),
                "normal-arrivals-resume-before-compensated-clock-catches-up");
            Time.unscaledTime = 101f;
            Check(Near(RenderEnemy(deepBurst).x, 5.625f), "burst-prediction-age-still-capped");
            Time.unscaledTime = 99f;
            Check(Near(RenderEnemy(deepBurst).x, 5f), "receiver-clock-rollback-never-extrapolates-backward");
            queued.Receive(6, 22, 30f, 101f, 101f);
            Time.unscaledTime = 101.1f;
            Check(Near(RenderEnemy(deepBurst).x, 30f), "teleport-exception-does-not-invent-enemy-velocity");
            deepBurst.history.Clear();
            queued.Receive(6, 23, 0f, 102f, 102f);
            queued.Receive(6, 24, .25f, 102.1f, 102.1f);
            queued.Receive(6, 25, 0f, 102.2f, 102.2f);
            Time.unscaledTime = 102.3f;
            Check(Near(RenderEnemy(deepBurst).x, 0f), "opposed-segments-do-not-predict-through-direction-reversal");
            Console.WriteLine("CLOCK_BURST samples=20 retained=" + deepBurst.history.Count
                + " cadence=0.1 predictionHorizon=0.25 nativeCausality=false");
            EnemyState loss = queued.Add(3);
            queued.Receive(3, 1, 0f, 30f, 30f);
            queued.Receive(3, 4, .75f, 30.3f, 30.3f);
            loss.history.TrySample(30.4f, out x, out y, out vx, out vy);
            Check(Near(vx, 2.5f), "loss-gap-uses-elapsed-time-not-one-cadence");
            queued.Receive(4, 1, 0f, 40f, 42f);
            Check(Near(queued.pendingEnemyPoses[4].receivedAt, 40f), "missing-owner-pending-keeps-arrival-clock");
            queued.tombstones.Add(5); queued.Receive(5, 1, 0f, 40f, 42f);
            Check(!queued.pendingEnemyPoses.ContainsKey(5), "terminal-owner-never-reenters-pending");
            for (int i = 10; i < MaxPendingEnemyPoses + 12; i++) queued.Receive(i, 1, 0f, 50f, 50f);
            Check(queued.pendingEnemyPoses.Count == MaxPendingEnemyPoses && queued.enemyPoseRejects > 0,
                "pending-saturation-respects-cap");
            PositionSampleHistory revision = new PositionSampleHistory(.05f);
            revision.Add(0, 0, 1, 1); revision.Add(.25f, 0, 1.05f, 2);
            revision.Add(.5f, 0, 99, 2);
            revision.TrySample(1.05f, out x, out y, out vx, out vy);
            Check(Near(vx, 10f), "player-same-source-revision-preserves-original-render-time");
            revision.Clear(); revision.Add(7, 0, 70, 1);
            Check(revision.Count == 1, "new-namespace-cleared-history-has-no-old-velocity");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
#endif
        }
    }
}
