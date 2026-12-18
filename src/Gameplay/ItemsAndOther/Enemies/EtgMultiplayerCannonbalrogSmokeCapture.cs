using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class CannonbalrogSmokeCaptureService
    {
        internal interface IHost
        {
            bool CanCapture();
            bool HasLiveBosses { get; }
            int Floor { get; }
            bool IsTombstoned(int id);
            bool TryGetOwner(int id, out Owner state);
            void SampleOwners(CannonbalrogSmokeCaptureService service);
            Coroutine Start(IEnumerator routine);
            void Stop(Coroutine routine);
            void Log(string message);
        }

        internal struct Owner
        {
            internal readonly bool present;
            internal readonly int floor;
            internal readonly AIActor actor;
            internal Owner(int floor, AIActor actor)
            { this.present = true; this.floor = floor; this.actor = actor; }
        }

        internal sealed class CannonbalrogSmokeCapture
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

        private readonly Dictionary<int, CannonbalrogSmokeCapture> cannonbalrogSmokeCaptures;

        internal CannonbalrogSmokeCaptureService(Dictionary<int, CannonbalrogSmokeCapture> captures)
        {
            cannonbalrogSmokeCaptures = captures;
        }

        internal int Count { get { return cannonbalrogSmokeCaptures.Count; } }
        internal Dictionary<int, CannonbalrogSmokeCapture>.ValueCollection Values
        { get { return cannonbalrogSmokeCaptures.Values; } }
        private object cannonbalrogSmokeGeneration = new object();
        private Coroutine cannonbalrogSmokeRoutine;
        private int cannonbalrogSmokeCaptureErrors;

        private static bool CannonbalrogSmokeOwner(IHost host, int id, Owner state)
        {
            if (id < 0 || id > ushort.MaxValue || !state.present
                || state.floor != host.Floor || host.IsTombstoned(id)) return false;
            AIActor actor = state.actor;
            return actor != null && actor.EnemyGuid == CannonbalrogSmokeResources.Guid
                && actor.CompanionOwner == null && !actor.IsGone
                && (actor.healthHaver == null || !actor.healthHaver.IsDead);
        }

        internal void TickCannonbalrogSmokeCaptures(IHost host)
        {
            if (!host.HasLiveBosses || cannonbalrogSmokeRoutine != null || !host.CanCapture()) return;
            cannonbalrogSmokeRoutine = host.Start(
                ObserveCannonbalrogSmoke(host, cannonbalrogSmokeGeneration));
        }

        private IEnumerator ObserveCannonbalrogSmoke(IHost host, object generation)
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
                    if (!host.CanCapture())
                    {
                        foreach (var capture in cannonbalrogSmokeCaptures.Values)
                            EndCannonbalrogSmokeCapture(capture);
                        yield break;
                    }
                    float now = Time.unscaledTime;
                    if (float.IsNaN(now) || float.IsInfinity(now)) continue;
                    if (now < sampleAt) continue;
                    sampleAt = now + 0.05f;
                    SampleCannonbalrogSmokeCaptures(host);
                    if (!host.HasLiveBosses) yield break;
                }
            }
            finally
            {
                if (object.ReferenceEquals(generation, cannonbalrogSmokeGeneration))
                    cannonbalrogSmokeRoutine = null;
            }
        }

        private void SampleCannonbalrogSmokeCaptures(IHost host)
        {
            foreach (var capture in cannonbalrogSmokeCaptures.Values)
            {
                Owner state;
                if (!capture.closed && (capture.floor != host.Floor
                    || !host.TryGetOwner(capture.id, out state)
                    || !CannonbalrogSmokeOwner(host, capture.id, state)
                    || !object.ReferenceEquals(state.actor, capture.actor)))
                    EndCannonbalrogSmokeCapture(capture);
            }
            host.SampleOwners(this);
        }

        internal void SampleOwner(IHost host, int id, Owner state)
        {
            if (!CannonbalrogSmokeOwner(host, id, state)) return;
            CannonbalrogSmokeCapture capture;
            if (!cannonbalrogSmokeCaptures.TryGetValue(id, out capture))
            {
                // Closed slots also count: a same-world ID cannot resurrect.
                if (cannonbalrogSmokeCaptures.Count >= 32) return;
                capture = new CannonbalrogSmokeCapture {
                    id = id, floor = host.Floor, actor = state.actor
                };
                cannonbalrogSmokeCaptures.Add(id, capture);
            }
            if (capture.closed) return;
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
                    try { host.Log("Cannonbalrog smoke observation failed: " + error); } catch { }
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

        internal void ClearCannonbalrogSmokeCaptures(IHost host)
        {
            Coroutine routine = cannonbalrogSmokeRoutine;
            cannonbalrogSmokeGeneration = new object();
            cannonbalrogSmokeRoutine = null;
            if (routine != null) host.Stop(routine);
            foreach (var capture in cannonbalrogSmokeCaptures.Values)
                EndCannonbalrogSmokeCapture(capture);
            cannonbalrogSmokeCaptures.Clear();
            cannonbalrogSmokeCaptureErrors = 0;
        }
    }
}
