using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CannonbalrogSmokeCapture
        {
            public int id, floor;
            public AIActor actor;
            public CannonbalrogSmokeSampler sampler;
            public CannonbalrogSmokeCodec.Frame frame;
            public uint sequence, queuedSequence;
            public float sampledAt;
            public bool closed;
            public long samples;
            public int peakMain, peakTrail, peakRoom;
        }

        private readonly Dictionary<int, CannonbalrogSmokeCapture> cannonbalrogSmokeCaptures =
            new Dictionary<int, CannonbalrogSmokeCapture>();
        private object cannonbalrogSmokeGeneration = new object();
        private Coroutine cannonbalrogSmokeRoutine;
        private int cannonbalrogSmokeCaptureErrors;

        private bool CanCaptureCannonbalrogSmoke()
        {
            return !IsClient && hosting && sessionStarted && CanCreateEnemyDummies();
        }

        private bool CannonbalrogSmokeOwner(int id, EnemyState state)
        {
            if (id < 0 || id > ushort.MaxValue || state == null
                || state.floor != hostFloorCounter || IsEnemyTombstoned(id)) return false;
            AIActor actor = state.actor;
            return actor != null && actor.EnemyGuid == CannonbalrogSmokeResources.Guid
                && actor.CompanionOwner == null && !actor.IsGone
                && (actor.healthHaver == null || !actor.healthHaver.IsDead);
        }

        private void TickCannonbalrogSmokeCaptures()
        {
            if (!HasLiveBosses || cannonbalrogSmokeRoutine != null || !CanCaptureCannonbalrogSmoke()) return;
            cannonbalrogSmokeRoutine = StartCoroutine(
                ObserveCannonbalrogSmoke(cannonbalrogSmokeGeneration));
        }

        private IEnumerator ObserveCannonbalrogSmoke(object generation)
        {
            var endOfFrame = new WaitForEndOfFrame();
            float sampleAt = 0f;
            try
            {
                while (object.ReferenceEquals(generation, cannonbalrogSmokeGeneration))
                {
                    // Both native controller LateUpdates and the intro's manual
                    // simulation must finish before the three-system snapshot.
                    yield return endOfFrame;
                    if (!object.ReferenceEquals(generation, cannonbalrogSmokeGeneration)) yield break;
                    if (!CanCaptureCannonbalrogSmoke())
                    {
                        foreach (var capture in cannonbalrogSmokeCaptures.Values)
                            EndCannonbalrogSmokeCapture(capture);
                        yield break;
                    }
                    float now = Time.unscaledTime;
                    if (float.IsNaN(now) || float.IsInfinity(now)) continue;
                    if (now < sampleAt) continue;
                    sampleAt = now + 0.05f;
                    SampleCannonbalrogSmokeCaptures();
                    if (!HasLiveBosses) yield break;
                }
            }
            finally
            {
                if (object.ReferenceEquals(generation, cannonbalrogSmokeGeneration))
                    cannonbalrogSmokeRoutine = null;
            }
        }

        private void SampleCannonbalrogSmokeCaptures()
        {
            foreach (var capture in cannonbalrogSmokeCaptures.Values)
            {
                EnemyState state;
                if (!capture.closed && (capture.floor != hostFloorCounter
                    || !enemyStates.TryGetValue(capture.id, out state)
                    || !CannonbalrogSmokeOwner(capture.id, state)
                    || !object.ReferenceEquals(state.actor, capture.actor)))
                    EndCannonbalrogSmokeCapture(capture);
            }
            foreach (var pair in enemyStates)
            {
                if (!CannonbalrogSmokeOwner(pair.Key, pair.Value)) continue;
                CannonbalrogSmokeCapture capture;
                if (!cannonbalrogSmokeCaptures.TryGetValue(pair.Key, out capture))
                {
                    // Closed slots also count: a same-world ID cannot resurrect.
                    if (cannonbalrogSmokeCaptures.Count >= 32) continue;
                    capture = new CannonbalrogSmokeCapture {
                        id = pair.Key, floor = hostFloorCounter, actor = pair.Value.actor
                    };
                    cannonbalrogSmokeCaptures.Add(pair.Key, capture);
                }
                if (capture.closed) continue;
                try
                {
                    if (capture.sampler == null)
                        capture.sampler = new CannonbalrogSmokeSampler(
                            new CannonbalrogSmokeResources(capture.actor));
                    capture.sampler.Sample();
                    if (capture.frame == null)
                        capture.frame = new CannonbalrogSmokeCodec.Frame {
                            EnemyId = (ushort)capture.id,
                            Systems = new CannonbalrogSmokeSampler.SystemSnapshot[3]
                        };
                    for (int kind = 0; kind < 3; kind++)
                        capture.frame.Systems[kind] = capture.sampler.GetSnapshot(kind);
                    capture.frame.Sequence = NextCannonbalrogSmokeSequence(capture);
                    capture.sampledAt = Time.unscaledTime;
                    capture.samples++;
                    capture.peakMain = Math.Max(capture.peakMain, capture.frame.Systems[0].Count);
                    capture.peakTrail = Math.Max(capture.peakTrail, capture.frame.Systems[1].Count);
                    capture.peakRoom = Math.Max(capture.peakRoom, capture.frame.Systems[2].Count);
                }
                catch (Exception error)
                {
                    EndCannonbalrogSmokeCapture(capture);
                    if (++cannonbalrogSmokeCaptureErrors <= 8)
                        try { LogBoth("Cannonbalrog smoke observation failed: " + error); } catch { }
                }
            }
        }

        private static uint NextCannonbalrogSmokeSequence(CannonbalrogSmokeCapture capture)
        {
            capture.sequence = unchecked(capture.sequence + 1);
            if (capture.sequence == 0) capture.sequence = 1;
            return capture.sequence;
        }

        private static void EndCannonbalrogSmokeCapture(CannonbalrogSmokeCapture capture)
        {
            if (capture.closed) return;
            capture.closed = true;
            capture.frame = new CannonbalrogSmokeCodec.Frame {
                EnemyId = (ushort)capture.id,
                Sequence = NextCannonbalrogSmokeSequence(capture), Ended = true
            };
            capture.sampledAt = Time.unscaledTime;
            capture.sampler = null;
            capture.actor = null;
        }

        private void ClearCannonbalrogSmokeCaptures()
        {
            Coroutine routine = cannonbalrogSmokeRoutine;
            cannonbalrogSmokeGeneration = new object();
            cannonbalrogSmokeRoutine = null;
            if (routine != null) StopCoroutine(routine);
            foreach (var capture in cannonbalrogSmokeCaptures.Values)
                EndCannonbalrogSmokeCapture(capture);
            cannonbalrogSmokeCaptures.Clear();
            cannonbalrogSmokeCaptureErrors = 0;
        }
    }
}
