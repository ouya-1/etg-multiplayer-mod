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
        private object demonWallCaptureGeneration = new object();
        private Coroutine demonWallCaptureRoutine;
        private Dungeonator.Dungeon demonWallCaptureWorld;
        private int demonWallCaptureFloor, demonWallCaptureErrors;
        private uint demonWallCaptureEpoch;
        private Guid demonWallCaptureSession;
        private float demonWallCaptureClock = -1f;

        private void InstallDemonWallDeathCapture(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DemonWallDeathController), "OnBossDeath"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveDemonWallDeath"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FinishDemonWallDeathObservation"));
        }

        private bool DemonWallCaptureReady()
        {
            var gm = GameManager.Instance;
            return !IsClient && hosting && sessionStarted && sessionEpoch != 0
                && wireSessionId != Guid.Empty && CanCreateEnemyDummies()
                && gm != null && gm.Dungeon != null && !gm.IsLoadingLevel;
        }

        private bool DemonWallCaptureScopeCurrent()
        {
            return DemonWallCaptureReady()
                && object.ReferenceEquals(demonWallCaptureWorld, GameManager.Instance.Dungeon)
                && demonWallCaptureFloor == hostFloorCounter
                && demonWallCaptureEpoch == sessionEpoch && demonWallCaptureSession == wireSessionId;
        }

        private bool EnsureDemonWallCaptureScope()
        {
            if (!DemonWallCaptureReady())
            {
                if (!object.ReferenceEquals(demonWallCaptureWorld, null) || demonWallDeathCaptures.Count != 0
                    || demonWallCaptureRoutine != null) ClearDemonWallDeathCaptures();
                return false;
            }
            if (!DemonWallCaptureScopeCurrent())
            {
                ClearDemonWallDeathCaptures();
                demonWallCaptureWorld = GameManager.Instance.Dungeon;
                demonWallCaptureFloor = hostFloorCounter;
                demonWallCaptureEpoch = sessionEpoch;
                demonWallCaptureSession = wireSessionId;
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
                if (__state != null) plugin.TickDemonWallDeathCaptures();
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
            if (++demonWallCaptureErrors <= 8)
                try { LogBoth("DemonWall death observation failed: " + error); } catch { }
        }

        private void TickDemonWallDeathCaptures()
        {
            if (!EnsureDemonWallCaptureScope() || demonWallCaptureRoutine != null) return;
            foreach (var capture in demonWallDeathCaptures.Values)
                if (!capture.closed)
                {
                    demonWallCaptureRoutine = StartCoroutine(
                        ObserveDemonWallDeathFrames(demonWallCaptureGeneration));
                    break;
                }
        }

        private IEnumerator ObserveDemonWallDeathFrames(object generation)
        {
            var endOfFrame = new WaitForEndOfFrame();
            float sampleAt = 0f;
            try
            {
                while (object.ReferenceEquals(generation, demonWallCaptureGeneration))
                {
                    // Observe native animation and depth updates after the frame has run.
                    yield return endOfFrame;
                    if (!object.ReferenceEquals(generation, demonWallCaptureGeneration)) yield break;
                    if (!DemonWallCaptureScopeCurrent())
                    {
                        demonWallCaptureRoutine = null;
                        ClearDemonWallDeathCaptures();
                        yield break;
                    }
                    float now = Time.unscaledTime;
                    if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f
                        || now < demonWallCaptureClock || now < sampleAt) continue;
                    demonWallCaptureClock = now;
                    sampleAt = now + 0.05f;
                    bool live = false;
                    foreach (var capture in demonWallDeathCaptures.Values)
                    {
                        if (capture.closed) continue;
                        try
                        {
                            EnemyState state;
                            // 原生死亡演出的最后一步就是 Destroy(aiActor)（DemonWallDeathController.cs:92）。
                            // actorIdentity 是 Unity 组件，被销毁后 `== null` 成立；这是主机侧唯一能观测到的
                            // 「演出结束」，没有它 capture 永远不 closed，客机也就永远收不到 Ended 帧。
                            if (capture.actorIdentity == null)
                            {
                                EndDemonWallDeathCapture(capture);
                                continue;
                            }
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
                if (object.ReferenceEquals(generation, demonWallCaptureGeneration))
                    demonWallCaptureRoutine = null;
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
            Coroutine routine = demonWallCaptureRoutine;
            demonWallCaptureGeneration = new object();
            demonWallCaptureRoutine = null;
            if (routine != null) StopCoroutine(routine);
            foreach (var capture in demonWallDeathCaptures.Values) EndDemonWallDeathCapture(capture);
            demonWallDeathCaptures.Clear();
            demonWallCaptureWorld = null;
            demonWallCaptureSession = Guid.Empty;
            demonWallCaptureEpoch = 0;
            demonWallCaptureFloor = 0;
            demonWallCaptureClock = -1f;
            demonWallCaptureErrors = 0;
        }
    }
}
