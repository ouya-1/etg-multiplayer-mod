using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public bool IsClient, hosting = true, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, logged;
        private sealed class EnemyState { public AIActor actor; public int floor; public Vector3 net; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return enemyStates.Count != 0; } }
        public readonly HashSet<int> tombstones = new HashSet<int>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        public readonly List<string> smokeLogs = new List<string>();
        public bool failLog;
        private void LogBoth(string message)
        {
            if (failLog) throw new InvalidOperationException("test log");
            logged++; smokeLogs.Add(message);
        }
        public void Enroll(int id, AIActor actor, int floor)
        { enemyStates[id] = new EnemyState { actor = actor, floor = floor }; }
        public void NullState(int id) { enemyStates[id] = null; }
        public void Remove(int id) { enemyStates.Remove(id); }
        public void Queue() { TickCannonbalrogSmokeCaptures(); }
        public void Clear() { ClearCannonbalrogSmokeCaptures(); }
        // Test-only fault injection; the sender never receives the writable map.
        private Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture> FixtureCaptures
        {
            get { return SmokeField<Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture>>(SmokeCaptureService, "cannonbalrogSmokeCaptures"); }
        }
        public Coroutine Routine { get { return SmokeField<Coroutine>(SmokeCaptureService, "cannonbalrogSmokeRoutine"); } }
        public int Captures { get { return SmokeCaptureService.Count; } }
        public int Errors { get { return SmokeField<int>(SmokeCaptureService, "cannonbalrogSmokeCaptureErrors"); } }
        public CannonbalrogSmokeCodec.Frame Latest(int id)
        {
            CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture capture;
            return FixtureCaptures.TryGetValue(id, out capture) ? capture.frame : null;
        }
        public bool Released(int id)
        {
            CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture capture;
            return FixtureCaptures.TryGetValue(id, out capture)
                && capture.closed && capture.sampler == null && ReferenceEquals(capture.actor, null);
        }
        public void Sequence(int id, uint value)
        { if (FixtureCaptures.ContainsKey(id)) FixtureCaptures[id].sequence = value; }
        public IEnumerator OldContinuation() { return (IEnumerator)typeof(CannonbalrogSmokeCaptureService)
            .GetMethod("ObserveCannonbalrogSmoke", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Invoke(SmokeCaptureService, new object[] { this, SmokeField<object>(SmokeCaptureService, "cannonbalrogSmokeGeneration") }); }
    }
}

public static partial class CannonbalrogSmokeTests
{
    static EtgMultiplayerPlugin CaptureHost(Fixture f, int id)
    {
        Time.unscaledTime = 1f;
        var host = new EtgMultiplayerPlugin();
        host.Enroll(id, f.actor, host.hostFloorCounter);
        for (int kind = 0; kind < 3; kind++) f.systems[kind].live = new[] { Native(kind + 1) };
        return host;
    }
    static void EndFrame(EtgMultiplayerPlugin host, float time)
    {
        Time.unscaledTime = time;
        if (host.Routine != null) host.Routine.Advance();
    }
    static void CaptureCases()
    {
        var f = new Fixture(); var host = CaptureHost(f, 12);
        host.Queue(); Coroutine routine = host.Routine;
        Check(routine != null && routine.routine.Current is WaitForEndOfFrame
            && f.systems[0].reads == 0 && host.Latest(12) == null, "capture waits until end of frame");
        host.Queue(); host.Queue();
        Check(host.starts == 1 && ReferenceEquals(routine, host.Routine), "capture single coroutine");
        for (int k = 0; k < 3; k++) f.systems[k].live[0] = Native(100 + k);
        EndFrame(host, 1);
        var frame = host.Latest(12);
        Check(frame != null && frame.Sequence == 1 && frame.EnemyId == 12 && !frame.Ended
            && frame.Systems[0].Particles[0].Position.x == 100
            && frame.Systems[1].Particles[0].Position.x == 101
            && frame.Systems[2].Particles[0].Position.x == 102, "capture finalized three system state");
        Check(f.systems[0].sets == 0 && f.systems[0].plays == 0
            && f.systems[0].simulations == 0, "capture never executes native simulation");
        var codec = new CannonbalrogSmokeCodec(); byte[] bytes;
        CannonbalrogSmokeCodec.Frame decoded;
        bool roundtrip = codec.TryEncode(frame, out bytes) && codec.TryDecode(bytes, out decoded);
        Check(roundtrip, "capture codec valid frame");
        EndFrame(host, 1.01f);
        Check(f.systems[0].reads == 1 && host.Latest(12) != null
            && host.Latest(12).Sequence == 1, "capture bounded sample cadence");
        EndFrame(host, float.NaN);
        Check(f.systems[0].reads == 1, "capture invalid clock does not sample");
        EndFrame(host, float.PositiveInfinity);
        EndFrame(host, float.NegativeInfinity);
        Check(f.systems[0].reads == 1, "capture infinite clock does not sample");
        EndFrame(host, 1.06f);
        Check(f.systems[0].reads == 2 && ReferenceEquals(frame, host.Latest(12))
            && frame != null && frame.Sequence == 2, "capture frame and buffer reuse");
        host.Sequence(12, uint.MaxValue); EndFrame(host, 1.12f);
        Check(host.Latest(12) != null && host.Latest(12).Sequence == 1, "capture nonzero sequence wrap");
        f.main.GetComponent<ParticleSystemRenderer>().enabled = false;
        EndFrame(host, 1.18f);
        Check(host.Latest(12) != null && !host.Latest(12).Ended
            && host.Latest(12).Systems[0].Count == 0 && f.systems[0].reads == 3,
            "capture hidden is empty not ended");
        f.main.GetComponent<ParticleSystemRenderer>().enabled = true;
        EndFrame(host, 1.24f);
        Check(host.Latest(12) != null && host.Latest(12).Systems[0].Count == 1, "capture hidden resumes");
        host.tombstones.Add(12); EndFrame(host, 1.30f);
        uint endedSequence = host.Latest(12) == null ? 0 : host.Latest(12).Sequence;
        Check(host.Latest(12) != null && host.Latest(12).Ended && host.Released(12),
            "capture tombstone ends and releases");
        host.tombstones.Clear(); EndFrame(host, 1.36f);
        Check(host.Latest(12) != null && host.Latest(12).Ended
            && host.Latest(12).Sequence == endedSequence && host.Errors == 0,
            "capture end once no resurrection");
        host.Clear();
        Check(host.Captures == 0 && host.Routine == null && routine != null
            && routine.stopped && host.stopCalls == 1, "capture clear stops owned coroutine");

        // Each condition is exercised both before enrollment and after a sample.
        for (int condition = 0; condition < 14; condition++)
        {
            f = new Fixture(); host = CaptureHost(f, 0);
            if (condition < 4)
            {
                ChangeCaptureSession(host, condition);
                host.Queue();
                Check(host.Routine == null && host.starts == 0, "capture session admission " + condition);
                host.IsClient = false; host.hosting = host.sessionStarted = host.ready = true;
            }
            else
            {
                ChangeCaptureOwner(host, f, condition);
                host.Queue(); EndFrame(host, 1);
                Check(host.Captures == 0 && f.systems[0].reads == 0, "capture owner admission " + condition);
                host.Clear();
                f = new Fixture(); host = CaptureHost(f, 0);
            }
            host.Queue(); EndFrame(host, 2);
            var before = host.Latest(0);
            if (condition < 4) ChangeCaptureSession(host, condition);
            else ChangeCaptureOwner(host, f, condition);
            EndFrame(host, 2.1f);
            Check(before != null && host.Latest(0) != null && host.Latest(0).Ended
                && host.Released(0), "capture invalidation " + condition);
            host.Clear();
        }
        for (int badId = 0; badId < 2; badId++)
        {
            f = new Fixture(); host = CaptureHost(f, badId == 0 ? -1 : 65536);
            host.Queue(); EndFrame(host, 1);
            Check(host.Captures == 0, "capture owner id bounds " + badId);
            host.Clear();
        }
        f = new Fixture(); host = CaptureHost(f, 65535);
        host.Queue(); EndFrame(host, 1);
        Check(host.Latest(65535) != null && host.Latest(65535).EnemyId == 65535,
            "capture maximum owner accepted");
        host.Clear();

        f = new Fixture(); host = CaptureHost(f, 3);
        host.Queue(); EndFrame(host, 1);
        var replacement = new Fixture();
        host.Enroll(3, replacement.actor, host.hostFloorCounter); EndFrame(host, 1.1f);
        Check(host.Latest(3) != null && host.Latest(3).Ended && host.Released(3)
            && replacement.systems[0].reads == 0, "capture actor replacement closes old slot");
        host.Clear(); host.Queue(); EndFrame(host, 2);
        Check(host.Latest(3) != null && !host.Latest(3).Ended,
            "capture new world can reuse identity");
        host.Clear();

        f = new Fixture(); host = CaptureHost(f, 4);
        host.Queue(); EndFrame(host, 1);
        f.systems[2].returnedCount = 2; EndFrame(host, 1.1f);
        Check(host.Latest(4) != null && host.Latest(4).Ended && host.Released(4)
            && host.Errors == 1 && host.logged == 1, "capture failure closes atomic frame");
        f.systems[2].returnedCount = -1; EndFrame(host, 1.2f);
        Check(host.Errors == 1 && host.Latest(4) != null && host.Latest(4).Ended,
            "capture failed source not retried");
        host.Clear();

        f = new Fixture(); host = CaptureHost(f, 5);
        host.Queue(); EndFrame(host, 1);
        host.hostFloorCounter++;
        host.Enroll(5, f.actor, host.hostFloorCounter); EndFrame(host, 1.1f);
        Check(host.Latest(5) != null && host.Latest(5).Ended && host.Released(5),
            "capture world changes despite reenrollment");
        EndFrame(host, 1.2f);
        Check(host.Latest(5) != null && host.Latest(5).Ended && f.systems[0].reads == 1,
            "capture changed world stays closed until clear");
        host.Clear();
        host.Queue(); EndFrame(host, 2);
        Check(host.Latest(5) != null && !host.Latest(5).Ended,
            "capture clear admits reenrolled world");
        host.Clear();

        for (int component = 0; component < 2; component++)
        {
            f = new Fixture(); host = CaptureHost(f, 6);
            host.Queue(); EndFrame(host, 1);
            if (component == 0) f.systems[2].destroyed = true;
            else f.room.GetComponent<ParticleSystemRenderer>().destroyed = true;
            EndFrame(host, 1.1f);
            Check(host.Latest(6) != null && host.Latest(6).Ended
                && host.Released(6) && host.Errors == 1,
                "capture destroyed source ends " + component);
            host.Clear();
        }

        host = new EtgMultiplayerPlugin(); Time.unscaledTime = 1;
        for (int id = 0; id < 33; id++)
        {
            f = new Fixture(); f.main.AddComponent<Collider>();
            host.Enroll(id, f.actor, host.hostFloorCounter);
        }
        host.Queue(); EndFrame(host, 1);
        Check(host.Captures == 32 && host.Errors == 32 && host.logged == 8,
            "capture closed capacity and bounded errors");
        EndFrame(host, 1.1f);
        Check(host.Errors == 32 && host.Captures == 32, "capture invalid resources not retried");
        host.Clear();
        Check(host.Errors == 0 && host.Captures == 0, "capture error counters reset");

        f = new Fixture(); host = CaptureHost(f, 8);
        IEnumerator old = host.OldContinuation(); old.MoveNext();
        host.Queue(); host.Clear(); host.Queue();
        Coroutine current = host.Routine;
        bool oldContinued = old.MoveNext();
        Check(!oldContinued && f.systems[0].reads == 0, "capture old continuation cannot sample");
        Check(current != null && ReferenceEquals(current, host.Routine),
            "capture old finally cannot erase new coroutine");
        EndFrame(host, 2);
        Check(host.Latest(8) != null && host.Latest(8).Sequence == 1,
            "capture replacement coroutine runs");
        host.Clear();

        // A clear must mint a fresh generation token, never reuse null: a continuation
        // bound while the token was null would otherwise survive the next clear and
        // keep sampling the replacement captures.
        f = new Fixture(); host = CaptureHost(f, 9);
        host.Clear();
        IEnumerator stale = host.OldContinuation();
        stale.MoveNext();
        host.Queue(); host.Clear();
        bool staleContinued = stale.MoveNext();
        Check(!staleContinued && f.systems[0].reads == 0 && host.Captures == 0,
            "capture generation token never null across clears");
        host.Clear();
    }
    static void ChangeCaptureSession(EtgMultiplayerPlugin host, int condition)
    {
        if (condition == 0) host.IsClient = true;
        if (condition == 1) host.hosting = false;
        if (condition == 2) host.sessionStarted = false;
        if (condition == 3) host.ready = false;
    }
    static void ChangeCaptureOwner(EtgMultiplayerPlugin host, Fixture f, int condition)
    {
        switch (condition)
        {
            case 4: host.Enroll(0, f.actor, host.hostFloorCounter + 1); break;
            case 5: host.tombstones.Add(0); break;
            case 6: f.actor.EnemyGuid += "x"; break;
            case 7: f.actor.CompanionOwner = new Component(); break;
            case 8: f.actor.IsGone = true; break;
            case 9: f.actor.healthHaver = new HealthHaver { IsDead = true }; break;
            case 10: f.actor.destroyed = true; break;
            case 11: host.NullState(0); break;
            case 12: host.Remove(0); break;
            case 13: host.Enroll(0, null, host.hostFloorCounter); break;
        }
    }
}
