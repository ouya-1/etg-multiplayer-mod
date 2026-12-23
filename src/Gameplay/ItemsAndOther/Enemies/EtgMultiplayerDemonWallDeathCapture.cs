using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DemonWallDeathCapture
        {
            public int id;
            public GameObject root;
            public AIActor actorIdentity;
            public DemonWallDeathSampler sampler;
            public DemonWallDeathSampler.Frame frame;
            public uint sequence;
            public bool closed;
            public DemonWallDeathResources resources;
            public Func<int, DemonWallDeathSampler.SpriteState, uint> materialKey;
            public float updatedAt = -1f;
            public float encodedAt = -1f;
            public byte[] packet;
            public uint encodedSequence;
            public readonly uint[] sentSequence = new uint[3];
            public readonly uint[] attemptedSequence = new uint[3];
        }

        private readonly Dictionary<int, DemonWallDeathCapture> demonWallDeathCaptures =
            new Dictionary<int, DemonWallDeathCapture>();
        private sealed class DemonWallDeathCaptureState
        {
            public object demonWallCaptureGeneration = new object();
            public Coroutine demonWallCaptureRoutine;
            public Dungeonator.Dungeon demonWallCaptureWorld;
            public int demonWallCaptureFloor, demonWallCaptureErrors;
            public uint demonWallCaptureEpoch;
            public Guid demonWallCaptureSession;
            public float demonWallCaptureClock = -1f;
        }

        private readonly DemonWallDeathCaptureState demonWallDeathCaptureState = new DemonWallDeathCaptureState();

        private void InstallDemonWallDeathCapture(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DemonWallDeathController), "OnBossDeath"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveDemonWallDeath"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FinishDemonWallDeathObservation"));
        }

        private bool DemonWallCaptureReady(GameManager gm)
        {
            return !IsClient && hosting && sessionStarted && sessionEpoch != 0
                && wireSessionId != Guid.Empty && CanCreateEnemyDummies()
                && gm != null && gm.Dungeon != null && !gm.IsLoadingLevel;
        }

        private bool DemonWallCaptureScopeMatches(Dungeonator.Dungeon world)
        {
            return object.ReferenceEquals(demonWallDeathCaptureState.demonWallCaptureWorld, world)
                && demonWallDeathCaptureState.demonWallCaptureFloor == hostFloorCounter
                && demonWallDeathCaptureState.demonWallCaptureEpoch == sessionEpoch && demonWallDeathCaptureState.demonWallCaptureSession == wireSessionId;
        }

        private bool EnsureDemonWallCaptureScope()
        {
            GameManager gm = GameManager.Instance;
            if (!DemonWallCaptureReady(gm))
            {
                if (!object.ReferenceEquals(demonWallDeathCaptureState.demonWallCaptureWorld, null) || demonWallDeathCaptures.Count != 0
                    || demonWallDeathCaptureState.demonWallCaptureRoutine != null) ClearDemonWallDeathCaptures();
                return false;
            }
            if (!DemonWallCaptureScopeMatches(gm.Dungeon))
            {
                ClearDemonWallDeathCaptures();
                demonWallDeathCaptureState.demonWallCaptureWorld = gm.Dungeon;
                demonWallDeathCaptureState.demonWallCaptureFloor = hostFloorCounter;
                demonWallDeathCaptureState.demonWallCaptureEpoch = sessionEpoch;
                demonWallDeathCaptureState.demonWallCaptureSession = wireSessionId;
            }
            return true;
        }

        private DemonWallDeathCapture BeginDemonWallDeathCapture(DemonWallDeathController controller)
        {
            if (!EnsureDemonWallCaptureScope() || controller == null) return null;
            AIActor actor = controller.GetComponent<AIActor>();
            if (actor == null || actor.EnemyGuid != DemonWallDeathSampler.Guid
                || actor.CompanionOwner != null) return null;
            foreach (var pair in enemyStates)
            {
                if (pair.Key < 0 || pair.Key > ushort.MaxValue || pair.Value == null
                    || pair.Value.floor != hostFloorCounter || IsEnemyTombstoned(pair.Key)
                    || !object.ReferenceEquals(pair.Value.actor, actor)) continue;
                // Closed identities remain reserved until the world/session is cleared.
                if (demonWallDeathCaptures.ContainsKey(pair.Key) || demonWallDeathCaptures.Count >= 32)
                    return null;
                var capture = new DemonWallDeathCapture { id = pair.Key, root = actor.gameObject, actorIdentity = actor };
                demonWallDeathCaptures.Add(pair.Key, capture);
                try
                {
                    capture.sampler = new DemonWallDeathSampler(actor);
                    // Resolve while the native actor and authored references still exist.
                    capture.resources = new DemonWallDeathResources(actor);
                    capture.materialKey = capture.resources.MaterialKey;
                }
                catch
                {
                    EndDemonWallDeathCapture(capture);
                    throw;
                }
                return capture;
            }
            return null;
        }

        private static void ObserveDemonWallDeath(DemonWallDeathController __instance,
            out DemonWallDeathCapture __state)
        {
            __state = null;
            var plugin = Instance;
            if (plugin == null) return;
            try
            {
                __state = plugin.BeginDemonWallDeathCapture(__instance);
                if (__state != null) plugin.TickDemonWallDeathCaptures(true);
            }
            catch (Exception error) { plugin.DemonWallCaptureFailed(error); }
        }

        private static Exception FinishDemonWallDeathObservation(Exception __exception,
            DemonWallDeathCapture __state)
        {
            if (__exception != null && __state != null)
            {
                EndDemonWallDeathCapture(__state);
                var plugin = Instance;
                if (plugin != null) plugin.DemonWallCaptureFailed(__exception);
            }
            return __exception;
        }

        private void DemonWallCaptureFailed(Exception error)
        {
            if (++demonWallDeathCaptureState.demonWallCaptureErrors <= 8)
                try { LogBoth("DemonWall death observation failed: " + error); } catch { }
        }

        private void TickDemonWallDeathCaptures(bool scopeReady = false)
        {
            if ((!scopeReady && !EnsureDemonWallCaptureScope()) || demonWallDeathCaptureState.demonWallCaptureRoutine != null) return;
            foreach (var capture in demonWallDeathCaptures.Values)
                if (!capture.closed)
                {
                    demonWallDeathCaptureState.demonWallCaptureRoutine = StartCoroutine(
                        ObserveDemonWallDeathFrames(demonWallDeathCaptureState.demonWallCaptureGeneration));
                    break;
                }
        }

        private IEnumerator ObserveDemonWallDeathFrames(object generation)
        {
            var endOfFrame = new WaitForEndOfFrame();
            float sampleAt = 0f;
            try
            {
                while (object.ReferenceEquals(generation, demonWallDeathCaptureState.demonWallCaptureGeneration))
                {
                    // Observe native animation and depth updates after the frame has run.
                    yield return endOfFrame;
                    if (!object.ReferenceEquals(generation, demonWallDeathCaptureState.demonWallCaptureGeneration)) yield break;
                    GameManager gm = GameManager.Instance;
                    if (!DemonWallCaptureReady(gm) || !DemonWallCaptureScopeMatches(gm.Dungeon))
                    {
                        demonWallDeathCaptureState.demonWallCaptureRoutine = null;
                        ClearDemonWallDeathCaptures();
                        yield break;
                    }
                    float now = Time.unscaledTime;
                    if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f
                        || now < demonWallDeathCaptureState.demonWallCaptureClock || now < sampleAt) continue;
                    demonWallDeathCaptureState.demonWallCaptureClock = now;
                    sampleAt = now + 0.05f;
                    bool live = false;
                    foreach (var capture in demonWallDeathCaptures.Values)
                    {
                        if (capture.closed) continue;
                        try
                        {
                            EnemyState state;
                            // Removal of AIActor/EnemyState is native corpse retirement,
                            // not visual destruction. Only a different live owner closes it.
                            if (enemyStates.TryGetValue(capture.id, out state) && state != null
                                && state.actor != null
                                && !object.ReferenceEquals(state.actor, capture.actorIdentity))
                            {
                                EndDemonWallDeathCapture(capture);
                                continue;
                            }
                            capture.sampler.Sample(now);
                            if (capture.sampler.Current.Ended) EndDemonWallDeathCapture(capture);
                            else
                            {
                                capture.frame = capture.sampler.Current;
                                capture.updatedAt = now;
                                NextDemonWallDeathSequence(capture);
                                live = true;
                            }
                        }
                        catch (Exception error)
                        {
                            EndDemonWallDeathCapture(capture);
                            DemonWallCaptureFailed(error);
                        }
                    }
                    if (!live) yield break;
                }
            }
            finally
            {
                if (object.ReferenceEquals(generation, demonWallDeathCaptureState.demonWallCaptureGeneration))
                    demonWallDeathCaptureState.demonWallCaptureRoutine = null;
            }
        }

        private static void NextDemonWallDeathSequence(DemonWallDeathCapture capture)
        {
            capture.sequence = unchecked(capture.sequence + 1);
            if (capture.sequence == 0) capture.sequence = 1;
        }

        private static void EndDemonWallDeathCapture(DemonWallDeathCapture capture)
        {
            if (capture.closed) return;
            capture.closed = true;
            float now = Time.unscaledTime;
            capture.updatedAt = DemonWallDeathWire.Finite(now) && now >= 0 ? now : -1f;
            capture.frame = new DemonWallDeathSampler.Frame { Ended = true,
                SampledAt = capture.frame == null ? 0f : capture.frame.SampledAt };
            NextDemonWallDeathSequence(capture);
            capture.sampler = null;
            capture.root = null;
            capture.actorIdentity = null;
            capture.resources = null;
            capture.materialKey = null;
            capture.packet = null;
        }

        private void ClearDemonWallDeathCaptures()
        {
            ClearDemonWallDeathSender();
            Coroutine routine = demonWallDeathCaptureState.demonWallCaptureRoutine;
            demonWallDeathCaptureState.demonWallCaptureGeneration = new object();
            demonWallDeathCaptureState.demonWallCaptureRoutine = null;
            if (routine != null) StopCoroutine(routine);
            foreach (var capture in demonWallDeathCaptures.Values) EndDemonWallDeathCapture(capture);
            demonWallDeathCaptures.Clear();
            demonWallDeathCaptureState.demonWallCaptureWorld = null;
            demonWallDeathCaptureState.demonWallCaptureSession = Guid.Empty;
            demonWallDeathCaptureState.demonWallCaptureEpoch = 0;
            demonWallDeathCaptureState.demonWallCaptureFloor = 0;
            demonWallDeathCaptureState.demonWallCaptureClock = -1f;
            demonWallDeathCaptureState.demonWallCaptureErrors = 0;
        }
    }
}
