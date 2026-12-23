using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class HelicopterDeathCapture
        {
            public int Enemy;
            public int Floor;
            public AIActor Actor;
            public HelicopterDeathController Controller;
            public int Generation;
            public uint Sequence;
            public ushort NextEffect;
            public float StartedAt;
            public bool Ended;
            public readonly List<HelicopterDeathEffect> Effects = new List<HelicopterDeathEffect>();
        }

        private sealed class HelicopterDeathEffect
        {
            public GameObject Instance;
            public byte Channel;
            public ushort Source;
        }

        private sealed class HelicopterDeathLease
        {
            public AIActor Actor;
            public Component Controller;
            public int Token;
            public uint LastSequence;
            public float LastFrameAt;
            public bool Started;
            public bool Retired;
            public bool Ended;
            public readonly List<HelicopterDeathEffect> Effects = new List<HelicopterDeathEffect>();
        }

        private const float HelicopterDeathDeadlineSeconds = 20f;

        private sealed class HelicopterDeathState
        {
            internal readonly Dictionary<int, HelicopterDeathCapture> helicopterCaptures =
                new Dictionary<int, HelicopterDeathCapture>();
            internal readonly List<HelicopterDeathLease> helicopterEnded = new List<HelicopterDeathLease>();
            internal readonly List<HelicopterDeathLease> helicopterLeaseScratch = new List<HelicopterDeathLease>();
            internal readonly List<int> helicopterExpired = new List<int>();
            internal readonly List<HelicopterDeathWire.Record> helicopterSamples = new List<HelicopterDeathWire.Record>();
            internal readonly VisualWireScratch<HelicopterDeathWire.Record> helicopterBuffer =
                new VisualWireScratch<HelicopterDeathWire.Record>(HelicopterDeathWire.MaxRecords);
            internal int helicopterCaptureGeneration;
            internal uint helicopterSequence;
            internal long helicopterShows, helicopterFrames, helicopterSent, helicopterInvalid;
            internal long helicopterReceived, helicopterReplayed, helicopterRetired;
            internal bool helicopterReplayHooksInstalled;
        }

        private readonly HelicopterDeathState helicopterDeathState = new HelicopterDeathState();
        private readonly Dictionary<int, HelicopterDeathLease> helicopterDeaths =
            new Dictionary<int, HelicopterDeathLease>();
        [ThreadStatic] private static HelicopterDeathCapture helicopterCaptureScope;
        private static readonly MethodInfo HelicopterDeathRoutine = AccessTools.Method(
            typeof(HelicopterDeathController), "HandleBossDeath");
        private static readonly MethodInfo HelicopterLittleRoutine = AccessTools.Method(
            typeof(HelicopterDeathController), "HandleLittleExplosionsCR");
        private static readonly MethodInfo HelicopterBigRoutine = AccessTools.Method(
            typeof(HelicopterDeathController), "HandleBigExplosionsCR");
        private static readonly MethodInfo HelicopterSinkRoutine = AccessTools.Method(
            typeof(HelicopterDeathController), "SinkCR");

        private void InstallHelicopterDeathCapture(Harmony harmony)
        {
            MethodInfo onBossDeath = AccessTools.Method(typeof(HelicopterDeathController), "OnBossDeath",
                new Type[] { typeof(Vector2) });
            if (onBossDeath == null || HelicopterDeathRoutine == null || HelicopterLittleRoutine == null
                || HelicopterBigRoutine == null || HelicopterSinkRoutine == null)
                throw new MissingMemberException("HelicopterDeathController death coroutines");
            harmony.Patch(onBossDeath, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "HelicopterDeathEntryPrefix"));
            harmony.Patch(HelicopterDeathRoutine, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "HelicopterDeathIteratorPostfix"));
            harmony.Patch(HelicopterLittleRoutine, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "HelicopterLittleIteratorPostfix"));
            harmony.Patch(HelicopterBigRoutine, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "HelicopterBigIteratorPostfix"));
            harmony.Patch(HelicopterSinkRoutine, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "HelicopterSinkIteratorPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HelicopterDeathEffectPostfix"));
            helicopterDeathState.helicopterReplayHooksInstalled = true;
        }

        private static void HelicopterDeathEntryPrefix(HelicopterDeathController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try { plugin.PrepareHelicopterDeath(__instance); }
            catch (Exception error) { plugin.HelicopterCaptureFailed(error); }
        }

        private static void HelicopterDeathIteratorPostfix(HelicopterDeathController __instance,
            ref IEnumerator __result)
        {
            HelicopterObserveIterator(__instance, 0, ref __result);
        }

        private static void HelicopterLittleIteratorPostfix(HelicopterDeathController __instance,
            ref IEnumerator __result)
        {
            HelicopterObserveIterator(__instance, 1, ref __result);
        }

        private static void HelicopterBigIteratorPostfix(HelicopterDeathController __instance,
            ref IEnumerator __result)
        {
            HelicopterObserveIterator(__instance, 2, ref __result);
        }

        private static void HelicopterSinkIteratorPostfix(HelicopterDeathController __instance,
            ref IEnumerator __result)
        {
            HelicopterObserveIterator(__instance, 3, ref __result);
        }

        private static void HelicopterObserveIterator(HelicopterDeathController controller, int role,
            ref IEnumerator result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || controller == null || result == null) return;
            try
            {
                HelicopterDeathCapture capture = plugin.BeginHelicopterCapture(controller);
                if (capture == null) return;
                IEnumerator native = result;
                IEnumerator sampled = new LightingEnumerator(native, delegate(bool completed)
                {
                    plugin.SampleHelicopterDeath(capture, role == 2 && completed);
                }, delegate(Exception error) { plugin.HelicopterCaptureFailed(error); });
                result = new ScopedNativeIterator<HelicopterDeathCapture>(sampled, capture,
                    delegate { return helicopterCaptureScope; },
                    delegate(HelicopterDeathCapture value) { helicopterCaptureScope = value; }, null);
            }
            catch (Exception error) { plugin.HelicopterCaptureFailed(error); }
        }

        private void PrepareHelicopterDeath(HelicopterDeathController controller)
        {
            if (helicopterCaptureScope != null || IsClient || !hosting || !sessionStarted || controller == null) return;
            AIActor actor = controller.GetComponent<AIActor>();
            if (actor == null) return;
            int id = EnemyIdForActor(actor);
            if (id < 0) return;
            if (helicopterDeathState.helicopterCaptures.ContainsKey(id)) return;
            helicopterDeathState.helicopterCaptures[id] = new HelicopterDeathCapture {
                Enemy = id, Floor = hostFloorCounter, Actor = actor, Controller = controller,
                Generation = helicopterDeathState.helicopterCaptureGeneration, Sequence = NextHelicopterSequence(),
                StartedAt = Time.unscaledTime
            };
            ++helicopterDeathState.helicopterShows;
        }

        private HelicopterDeathCapture BeginHelicopterCapture(HelicopterDeathController controller)
        {
            if (controller == null || IsClient || !hosting || !sessionStarted) return null;
            AIActor actor = controller.GetComponent<AIActor>();
            if (actor == null) return null;
            int id = EnemyIdForActor(actor);
            if (id < 0) return null;
            HelicopterDeathCapture capture;
            if (!helicopterDeathState.helicopterCaptures.TryGetValue(id, out capture)) PrepareHelicopterDeath(controller);
            if (!helicopterDeathState.helicopterCaptures.TryGetValue(id, out capture)) return null;
            if (!ReferenceEquals(capture.Actor, actor)) return null;
            return capture;
        }

        private bool HelicopterCaptureCurrent(HelicopterDeathCapture capture)
        {
            return capture != null && !capture.Ended && !IsClient && hosting && sessionStarted
                && capture.Generation == helicopterDeathState.helicopterCaptureGeneration && capture.Floor == hostFloorCounter
                && capture.Actor != null && capture.Actor.gameObject != null;
        }

        private void SampleHelicopterDeath(HelicopterDeathCapture capture, bool ended)
        {
            if (capture == null || capture.Ended || IsClient || !hosting || !sessionStarted
                || capture.Generation != helicopterDeathState.helicopterCaptureGeneration || capture.Floor != hostFloorCounter)
                return;
            HelicopterDeathWire.Record[] records = HelicopterDeathRecords(capture);
            if (records.Length > 0)
            {
                FrameHelicopterDeath(capture, records, false);
                ++helicopterDeathState.helicopterFrames;
            }
            if (!ended) return;
            capture.Ended = true;
            helicopterDeathState.helicopterCaptures.Remove(capture.Enemy);
            FrameHelicopterDeath(capture, helicopterDeathState.helicopterBuffer.Get(0), true);
        }

        private HelicopterDeathWire.Record[] HelicopterDeathRecords(HelicopterDeathCapture capture)
        {
            List<HelicopterDeathWire.Record> records = helicopterDeathState.helicopterSamples;
            records.Clear();
            AIActor actor = capture.Actor;
            if (actor != null && actor.gameObject != null)
            {
                Vector3 at = actor.transform.position;
                string clip = HelicopterClip(actor);
                records.Add(new HelicopterDeathWire.Record {
                    kind = HelicopterDeathWire.FrameKind,
                    channel = clip == "death" ? HelicopterDeathWire.ClipDeath : HelicopterDeathWire.ClipSink,
                    sequence = NextHelicopterSequence(), x = at.x, y = at.y, z = at.z,
                    angle = actor.transform.eulerAngles.z, scaleX = actor.transform.lossyScale.x,
                    scaleY = actor.transform.lossyScale.y, height = actor.sprite == null ? 0f : actor.sprite.HeightOffGround,
                    visible = actor.sprite != null && actor.sprite.renderer.enabled && actor.gameObject.activeInHierarchy,
                    age = Time.unscaledTime - capture.StartedAt, clip = clip,
                    frame = HelicopterFrame(actor)
                });
                if (actor.ShadowObject != null)
                {
                    Vector3 shadow = actor.ShadowObject.transform.localPosition;
                    records.Add(new HelicopterDeathWire.Record {
                        kind = HelicopterDeathWire.Shadow, channel = HelicopterDeathWire.ShadowLocal,
                        sequence = NextHelicopterSequence(), x = shadow.x, y = shadow.y, z = shadow.z,
                        scaleX = 1f, scaleY = 1f, visible = actor.ShadowObject.activeInHierarchy
                    });
                }
            }
            if (records.Count + capture.Effects.Count > HelicopterDeathWire.MaxRecords) return helicopterDeathState.helicopterBuffer.Copy(records);
            for (int index = 0; index < capture.Effects.Count; index++)
            {
                HelicopterDeathEffect effect = capture.Effects[index];
                if (effect == null || effect.Instance == null) continue;
                GameObject instance = effect.Instance;
                tk2dBaseSprite sprite = instance.GetComponent<tk2dBaseSprite>();
                tk2dSpriteAnimator animator = instance.GetComponent<tk2dSpriteAnimator>();
                Vector3 at = instance.transform.position;
                records.Add(new HelicopterDeathWire.Record {
                    kind = HelicopterDeathWire.Effect, channel = effect.Channel, source = effect.Source,
                    sequence = NextHelicopterSequence(), x = at.x, y = at.y, z = at.z,
                    angle = instance.transform.eulerAngles.z, scaleX = instance.transform.lossyScale.x,
                    scaleY = instance.transform.lossyScale.y,
                    height = sprite == null ? 0f : sprite.HeightOffGround,
                    visible = sprite != null && sprite.renderer.enabled && instance.activeInHierarchy,
                    age = Time.unscaledTime - capture.StartedAt,
                    clip = animator == null || animator.CurrentClip == null ? "" : animator.CurrentClip.name,
                    frame = animator == null ? 0 : animator.CurrentFrame
                });
            }
            capture.Effects.Clear();
            return helicopterDeathState.helicopterBuffer.Copy(records);
        }

        private static int HelicopterFrame(AIActor actor)
        {
            try
            {
                tk2dSpriteAnimator animator = actor.spriteAnimator;
                return animator == null ? 0 : animator.CurrentFrame;
            }
            catch (Exception) { return 0; }
        }

        private static string HelicopterClip(AIActor actor)
        {
            try
            {
                tk2dSpriteAnimator animator = actor.spriteAnimator;
                if (animator != null && animator.CurrentClip != null) return animator.CurrentClip.name;
            }
            catch (Exception) { }
            return "-";
        }

        private uint NextHelicopterSequence()
        {
            if (++helicopterDeathState.helicopterSequence == 0) ++helicopterDeathState.helicopterSequence;
            return helicopterDeathState.helicopterSequence;
        }

        private void FrameHelicopterDeath(HelicopterDeathCapture capture,
            HelicopterDeathWire.Record[] records, bool ended)
        {
            if (records == null || records.Length > HelicopterDeathWire.MaxRecords) return;
            Vector3 at = capture.Actor != null ? capture.Actor.transform.position : Vector3.zero;
            HelicopterDeathWire.Frame frame = new HelicopterDeathWire.Frame {
                Enemy = (ushort)capture.Enemy, Sequence = NextHelicopterSequence(),
                X = at.x, Y = at.y, Z = at.z, Angle = capture.Actor == null ? 0f : capture.Actor.transform.eulerAngles.z,
                ScaleX = capture.Actor == null ? 1f : capture.Actor.transform.lossyScale.x,
                ScaleY = capture.Actor == null ? 1f : capture.Actor.transform.lossyScale.y,
                Height = capture.Actor == null || capture.Actor.sprite == null ? 0f : capture.Actor.sprite.HeightOffGround,
                Visible = capture.Actor != null && capture.Actor.sprite != null && capture.Actor.sprite.renderer.enabled,
                Flags = ended ? HelicopterDeathWire.EndFrame : (byte)0,
                StartedMs = unchecked((uint)Environment.TickCount), Records = records
            };
            byte[] data = HelicopterDeathWire.Encode(frame, ProtocolRevision);
            if (data == null || !BroadcastWorldPacket(data)) return;
            ++helicopterDeathState.helicopterSent;
        }

        private void HelicopterCaptureFailed(Exception error)
        {
            if (++helicopterDeathState.helicopterInvalid <= 8) LogBoth("Helicopter death capture failed: " + error);
        }

        private static void HelicopterDeathEffectPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            HelicopterDeathCapture capture = helicopterCaptureScope;
            if (plugin == null || __result == null || !plugin.HelicopterCaptureCurrent(capture)) return;
            HelicopterDeathController controller = capture.Controller;
            byte channel = ReferenceEquals(prefab, controller.explosionVfx) ? HelicopterDeathWire.EffectSmall
                : ReferenceEquals(prefab, controller.bigExplosionVfx) ? HelicopterDeathWire.EffectBig : (byte)0;
            if (channel == 0) return;
            capture.Effects.Add(new HelicopterDeathEffect {
                Instance = __result, Channel = channel, Source = capture.NextEffect++
            });
        }

        private void ReplayHelicopterDeathShow(AIActor actor, Component controller, int token)
        {
            if (!IsClient) throw new InvalidOperationException("Helicopter replay is a client replica path");
            if (!helicopterDeathState.helicopterReplayHooksInstalled)
                throw new InvalidOperationException("Helicopter death capture hooks are not installed");
            if (actor == null || controller == null) throw new ArgumentNullException("actor");
            EnemyState state = null;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Value != null && ReferenceEquals(pair.Value.actor, actor)) { state = pair.Value; break; }
            int id = state == null ? 0 : state.wireId;
            HelicopterDeathLease lease = new HelicopterDeathLease {
                Actor = actor, Controller = controller, Token = token, LastFrameAt = Time.unscaledTime
            };
            helicopterDeaths[id] = lease;
            ++helicopterDeathState.helicopterReceived;
            if (actor.aiAnimator != null)
            {
                actor.aiAnimator.enabled = true;
                if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                actor.aiAnimator.PlayUntilCancelled("death", suppressHitStates: true);
                lease.Started = true;
            }
        }

        private void BeginHelicopterDeathReplay(EnemyState state)
        {
            if (state == null || state.actor == null) return;
            int id = state.wireId;
            if (helicopterDeaths.ContainsKey(id)) return;
            AIActor actor = state.actor;
            if (actor.gameObject == null) return;
            if (!retiringVisuals.Begin(actor.gameObject.GetInstanceID(), Time.unscaledTime)) return;
            if (actor.healthHaver != null) actor.healthHaver.ManualDeathHandling = true;
            HelicopterDeathLease lease = new HelicopterDeathLease {
                Actor = actor, Controller = actor.GetComponent("HelicopterDeathController"),
                Token = actor.gameObject.GetInstanceID(), LastFrameAt = Time.unscaledTime
            };
            helicopterDeaths[id] = lease;
            ++helicopterDeathState.helicopterReceived;
            if (actor.aiAnimator != null)
            {
                actor.aiAnimator.enabled = true;
                if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                actor.aiAnimator.PlayUntilCancelled("death", suppressHitStates: true);
                lease.Started = true;
            }
        }

        private void ApplyHelicopterDeath(byte[] data)
        {
            if (!IsClient) return;
            HelicopterDeathWire.Frame frame;
            if (!HelicopterDeathWire.TryRead(data, ProtocolRevision, out frame)) { ++helicopterDeathState.helicopterInvalid; return; }
            HelicopterDeathLease lease;
            if (!helicopterDeaths.TryGetValue(frame.Enemy, out lease))
            {
                EnemyState state;
                if (!enemyStates.TryGetValue(frame.Enemy, out state)) return;
                BeginHelicopterDeathReplay(state);
                if (!helicopterDeaths.TryGetValue(frame.Enemy, out lease)) return;
            }
            if (frame.Sequence <= lease.LastSequence) return;
            lease.LastSequence = frame.Sequence;
            lease.LastFrameAt = Time.unscaledTime;
            for (int index = 0; index < frame.Records.Length; index++)
                ApplyHelicopterRecord(lease, frame.Records[index]);
            if ((frame.Flags & HelicopterDeathWire.EndFrame) != 0)
            {
                helicopterDeaths.Remove(frame.Enemy);
                lease.Ended = true;
                helicopterDeathState.helicopterEnded.Add(lease);
                RetireBossBody(lease.Actor, lease.Token, RetiringVisualReason.ClipDone);
                ++helicopterDeathState.helicopterRetired;
            }
            ++helicopterDeathState.helicopterReplayed;
        }

        private void ApplyHelicopterRecord(HelicopterDeathLease lease, HelicopterDeathWire.Record record)
        {
            AIActor actor = lease.Actor;
            if (actor == null || actor.gameObject == null) return;
            if (record.kind == HelicopterDeathWire.FrameKind)
            {
                actor.transform.position = new Vector3(record.x, record.y, record.z);
                actor.transform.rotation = Quaternion.Euler(0f, 0f, record.angle);
                actor.transform.localScale = new Vector3(record.scaleX, record.scaleY, 1f);
                tk2dSpriteAnimator animator = actor.spriteAnimator;
                if (animator != null && !string.IsNullOrEmpty(record.clip))
                {
                    string playing = animator.CurrentClip == null ? "" : animator.CurrentClip.name;
                    if (playing != record.clip || animator.CurrentFrame != record.frame)
                        animator.PlayFromFrame(record.clip, record.frame);
                }
                if (actor.sprite != null)
                {
                    actor.sprite.HeightOffGround = record.height;
                    actor.sprite.renderer.enabled = record.visible;
                    actor.sprite.UpdateZDepth();
                }
                return;
            }
            if (record.kind == HelicopterDeathWire.Shadow)
            {
                if (actor.ShadowObject != null)
                {
                    actor.ShadowObject.transform.localPosition = new Vector3(record.x, record.y, record.z);
                    actor.ShadowObject.SetActive(record.visible);
                }
                return;
            }
            if (record.kind == HelicopterDeathWire.Effect)
            {
                ReplayHelicopterEffect(lease, record, actor);
                return;
            }
        }

        private void ReplayHelicopterEffect(HelicopterDeathLease lease, HelicopterDeathWire.Record record,
            AIActor actor)
        {
            HelicopterDeathController controller = lease.Controller as HelicopterDeathController;
            GameObject prefab = controller == null ? null : record.channel == HelicopterDeathWire.EffectBig
                ? controller.bigExplosionVfx : controller.explosionVfx;
            if (prefab == null) return;
            HelicopterDeathEffect live = null;
            for (int index = 0; index < lease.Effects.Count; index++)
                if (lease.Effects[index].Source == record.source) { live = lease.Effects[index]; break; }
            GameObject effect = live == null ? null : live.Instance;
            bool created = false;
            if (effect == null)
            {
                effect = SpawnManager.SpawnVFX(prefab, new Vector3(record.x, record.y, record.z),
                    Quaternion.Euler(0f, 0f, record.angle), ignoresPools: record.channel == HelicopterDeathWire.EffectSmall);
                if (effect == null) return;
                live = new HelicopterDeathEffect {
                    Instance = effect, Channel = record.channel, Source = record.source
                };
                lease.Effects.Add(live);
                created = true;
            }
            if (effect == null) return;
            effect.transform.position = new Vector3(record.x, record.y, record.z);
            effect.transform.rotation = Quaternion.Euler(0f, 0f, record.angle);
            tk2dBaseSprite sprite = effect.GetComponent<tk2dBaseSprite>();
            if (sprite != null && actor.sprite != null)
            {
                sprite.HeightOffGround = record.height;
                actor.sprite.AttachRenderer(sprite);
                actor.sprite.UpdateZDepth();
            }
            tk2dSpriteAnimator animator = effect.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && created)
            {
                tk2dSpriteAnimationClip clip = animator.GetClipByName(record.clip);
                if (clip != null) animator.PlayFromFrame(clip, record.frame);
            }
        }

        private void StepHelicopterDeaths()
        {
            if (helicopterDeaths.Count == 0) return;
            float now = Time.unscaledTime;
            List<int> expired = helicopterDeathState.helicopterExpired;
            expired.Clear();
            foreach (KeyValuePair<int, HelicopterDeathLease> pair in helicopterDeaths)
            {
                HelicopterDeathLease lease = pair.Value;
                if (lease.Actor == null || lease.Actor.gameObject == null
                    || now - lease.LastFrameAt > HelicopterDeathDeadlineSeconds)
                {
                    expired.Add(pair.Key);
                }
            }
            if (expired.Count == 0) return;
            for (int index = 0; index < expired.Count; index++)
            {
                HelicopterDeathLease lease;
                if (helicopterDeaths.TryGetValue(expired[index], out lease)) RetireHelicopterDeath(lease);
            }
        }

        private void RetireHelicopterDeath(HelicopterDeathLease lease)
        {
            if (lease == null || lease.Retired) return;
            lease.Retired = true;
            int id = -1;
            foreach (KeyValuePair<int, HelicopterDeathLease> pair in helicopterDeaths)
                if (ReferenceEquals(pair.Value, lease)) { id = pair.Key; break; }
            if (id >= 0) helicopterDeaths.Remove(id);
            lease.Ended = true;
            foreach (HelicopterDeathEffect effect in lease.Effects)
                if (effect.Instance != null) UnityEngine.Object.Destroy(effect.Instance);
            lease.Effects.Clear();
            RetireBossBody(lease.Actor, lease.Token, RetiringVisualReason.ClipDone);
            ++helicopterDeathState.helicopterRetired;
        }

        private void ClearHelicopterDeaths()
        {
            helicopterCaptureScope = null;
            helicopterDeathState.helicopterCaptures.Clear();
            ++helicopterDeathState.helicopterCaptureGeneration;
            List<HelicopterDeathLease> leases = helicopterDeathState.helicopterLeaseScratch;
            leases.Clear();
            leases.AddRange(helicopterDeaths.Values);
            leases.AddRange(helicopterDeathState.helicopterEnded);
            for (int index = 0; index < leases.Count; index++)
            {
                HelicopterDeathLease lease = leases[index];
                for (int effect = 0; effect < lease.Effects.Count; effect++)
                    if (lease.Effects[effect] != null && lease.Effects[effect].Instance != null)
                        UnityEngine.Object.Destroy(lease.Effects[effect].Instance);
                if (!lease.Ended) RetireHelicopterDeath(lease);
            }
            helicopterDeaths.Clear();
            helicopterDeathState.helicopterEnded.Clear();
            leases.Clear();
        }

        private string DescribeHelicopterDeath()
        {
            return "heli[show=" + helicopterDeathState.helicopterShows + ":frames=" + helicopterDeathState.helicopterFrames
                + ":tx=" + helicopterDeathState.helicopterSent + ":rx=" + helicopterDeathState.helicopterReceived
                + ":app=" + helicopterDeathState.helicopterReplayed + ":ret=" + helicopterDeathState.helicopterRetired
                + ":bad=" + helicopterDeathState.helicopterInvalid + ":cap=" + helicopterDeathState.helicopterCaptures.Count
                + ":live=" + helicopterDeaths.Count + "]";
        }
    }
}
