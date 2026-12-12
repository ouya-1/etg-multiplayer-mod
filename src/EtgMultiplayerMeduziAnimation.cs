using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgMeduziAnimation = MeduziPresentationWire.AnimationMessage;
        private static readonly bool MeduziAnimationTraceEnabled =
            Environment.GetEnvironmentVariable("ETGM_MEDUZI_ANIMATION_TRACE") == "1";
        private sealed class MeduziAnimationSample
        {
            public int kind, direction;
            public float time, receivedAt;
            public string name;
            public bool applied, completed, observedClip;
            public float lastTraceAt = -100f;
        }
        // A Unity sample is consumed once, never converted into a per-frame Animation.Play.
        // Water transitions have their own slot so a shot cannot erase a running dive/surface.
        private readonly Dictionary<int, MeduziAnimationSample> meduziUnderwaterSamples = new Dictionary<int, MeduziAnimationSample>();
        private readonly Dictionary<int, MeduziAnimationSample> meduziUnitySamples = new Dictionary<int, MeduziAnimationSample>();
        private readonly Dictionary<int, uint> meduziAnimationSequences = new Dictionary<int, uint>();
        private readonly Dictionary<int, uint> meduziCommandSequences = new Dictionary<int, uint>();
        private readonly HashSet<int> meduziAnimationLogs = new HashSet<int>();
        private readonly List<int> meduziAnimationExpired = new List<int>();
        private int meduziAnimationReplayDepth;

        private sealed class MeduziUnityPoseState
        {
            public Transform[] transforms;
            public Vector3[] positions;
            public Quaternion[] rotations;
            public Vector3[] scales;
        }
        private readonly Dictionary<int, MeduziUnityPoseState> meduziUnityPoses = new Dictionary<int, MeduziUnityPoseState>();

        private void InstallMeduziAnimationHooks(Harmony harmony)
        {
            Type clipType = AccessTools.TypeByName("UnityEngine.AnimationClip");
            if (clipType == null) throw new InvalidOperationException("native UnityEngine.AnimationClip is missing");
            harmony.Patch(AccessTools.Method(clipType, "SampleAnimation",
                new Type[] { typeof(GameObject), typeof(float) }), postfix: new HarmonyMethod(GetType(), "MeduziUnityAnimationSamplePostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "PlayUntilCancelled"),
                postfix: new HarmonyMethod(GetType(), "MeduziAiPlayUntilCancelledPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "PlayUntilFinished"),
                postfix: new HarmonyMethod(GetType(), "MeduziAiPlayUntilFinishedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "PlayVfx"),
                postfix: new HarmonyMethod(GetType(), "MeduziVfxPlayPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "StopVfx"),
                postfix: new HarmonyMethod(GetType(), "MeduziVfxStopPostfix"));
            InstallMeduziBodyAnimationHooks(harmony);
        }


        // SpinAttackBehavior.spinVfx is a NamedVFXPool entry, not a bullet-bank pool.
        private static bool MeduziVfxActor(AIAnimator animator, out AIActor actor, out int id)
        {
            actor = null; id = -1;
            EtgMultiplayerPlugin plugin = Instance;
            if (animator == null || plugin == null || !plugin.sessionStarted || plugin.meduziAnimationReplayDepth > 0) return false;
            actor = animator.GetComponent<AIActor>();
            return actor != null && actor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833"
                && plugin.TryFindEnemyActor(actor, out id);
        }
        public static void MeduziVfxPlayPostfix(AIAnimator __instance, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            AIActor actor; int id;
            if (MeduziVfxActor(__instance, out actor, out id))
                plugin.SendMeduziAnimation(id, MeduziPresentationWire.VfxPlay, 0, 0f, name);
        }
        public static void MeduziVfxStopPostfix(AIAnimator __instance, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            AIActor actor; int id;
            if (MeduziVfxActor(__instance, out actor, out id))
                plugin.SendMeduziAnimation(id, MeduziPresentationWire.VfxStop, 0, 0f, name);
        }

        public static void MeduziUnityAnimationSamplePostfix(UnityEngine.Object __instance, GameObject __0, float __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.meduziAnimationReplayDepth > 0 || __instance == null || __0 == null) return;
            AIActor actor = __0.GetComponentInParent<AIActor>();
            int id;
            if (actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833" || !plugin.TryFindEnemyActor(actor, out id)) return;
            int direction = __instance.name == "MeduziFireLeft" ? 1 : __instance.name == "MeduziFireRight" ? 2 : __instance.name == "MeduziFireDown" ? 3 : 0;
            if (direction == 0) return;
            plugin.SendMeduziAnimation(id, MeduziPresentationWire.UnityAnimation, direction, __1, __instance.name);
            plugin.TraceMeduziUnityPose(id, __0, __instance.name, __1);
        }

        public static void MeduziAiPlayUntilCancelledPostfix(AIAnimator __instance, string name, bool suppressHitStates, bool __result)
        {
            MeduziCaptureAiAnimation(__instance, name, MeduziPresentationWire.UnderwaterDisappear, suppressHitStates, __result);
        }
        public static void MeduziAiPlayUntilFinishedPostfix(AIAnimator __instance, string name, bool suppressHitStates, bool __result)
        {
            MeduziCaptureAiAnimation(__instance, name, MeduziPresentationWire.UnderwaterReappear, suppressHitStates, __result);
        }
        private static void MeduziCaptureAiAnimation(AIAnimator animator, string name, int kind, bool suppressHitStates, bool played)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.meduziAnimationReplayDepth > 0 || animator == null || name == null) return;
            AIActor actor = animator.GetComponent<AIActor>(); int id;
            if (actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833" || !plugin.TryFindEnemyActor(actor, out id)) return;
            // This hook also sees idle, death and other AIAnimator users.  Accept only the
            // configured clip of the actual native underwater state which just called it.
            bool found = false;
            List<MeduziUnderwaterBehavior> behaviors = FindMeduziUnderwaters(actor);
            for (int i = 0; i < behaviors.Count; i++)
            {
                MeduziUnderwaterBehavior behavior = behaviors[i];
                if (IsMeduziUnderwaterCapture(behavior, kind, name)) { found = true; break; }
            }
            if (found)
            {
                plugin.SendMeduziAnimation(id, kind, 0, 0f, name);
                return;
            }
            plugin.CaptureMeduziBodyAnimation(id, animator, name,
                kind == MeduziPresentationWire.UnderwaterDisappear, suppressHitStates, played);
        }

        private static bool IsMeduziUnderwaterCapture(MeduziUnderwaterBehavior behavior, int kind, string name)
        {
            // Wire Reappear=2 is NOT native UnderwaterState.Gone=2. Native Reappear=3
            // is assigned before PlayUntilFinished; Disappear=1 precedes PlayUntilCancelled.
            if (behavior == null) return false;
            int nativeState = kind == MeduziPresentationWire.UnderwaterReappear ? 3 : 1;
            string authored = kind == MeduziPresentationWire.UnderwaterDisappear
                ? behavior.disappearAnim : behavior.reappearAnim;
            return MeduziState(behavior) == nativeState && authored == name;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct MeduziAnimationBytes
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal ushort H;
            [FieldOffset(0)] internal float F;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write2(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            internal void Write4(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        private void SendMeduziAnimation(int id, int kind, int direction, float time, string name)
        {
            if (id < 0 || id > ushort.MaxValue) return;
            byte[] packet = new byte[MeduziPresentationWire.AnimationSize];
            new MeduziAnimationBytes { U = WireProtocol.Magic }.Write4(packet, 0);
            packet[4] = kind == MeduziPresentationWire.UnityAnimation
                ? MsgMeduziAnimation : MeduziPresentationWire.EventMessage;
            packet[7] = ProtocolRevision;
            new MeduziAnimationBytes { U = ++meduziSequence }.Write4(packet, 8);
            new MeduziAnimationBytes { H = (ushort)id }.Write2(packet, 12);
            packet[14] = (byte)kind; packet[15] = (byte)direction;
            new MeduziAnimationBytes { F = time }.Write4(packet, 16);
            if (kind >= MeduziPresentationWire.BodyCancelled)
                new MeduziAnimationBytes { U = string.IsNullOrEmpty(name) ? 0u : BossChildrenWire.Key(name) }.Write4(packet, 20);
            BroadcastWorldPacket(packet);
            if (kind != MeduziPresentationWire.UnityAnimation || MeduziAnimationTraceEnabled)
                LogBoth("meduzi animation host id=" + id + " kind=" + kind + " direction=" + direction
                    + " name=" + (name ?? "-") + " time=" + time.ToString("F4"));
        }

        private void HandleMeduziAnimation(byte[] packet)
        {
            if (!MeduziPresentationWire.ValidAnimation(packet, ProtocolRevision)
                && !MeduziPresentationWire.ValidAnimationCommand(packet, ProtocolRevision)) return;
            int id = BitConverter.ToUInt16(packet, 12); uint sequence = BitConverter.ToUInt32(packet, 8), old;
            int kind = packet[14];
            Dictionary<int, uint> sequences = kind == MeduziPresentationWire.UnityAnimation
                ? meduziAnimationSequences : meduziCommandSequences;
            if (IsEnemyTombstoned(id) || sequences.TryGetValue(id, out old)
                && !BossChildrenWire.IsNewer(sequence, old)) return;
            sequences[id] = sequence;
            if (kind != MeduziPresentationWire.UnityAnimation)
            {
                HandleMeduziBodyAnimation(id, kind, packet[15], BitConverter.ToSingle(packet, 16), BitConverter.ToUInt32(packet, 20));
                return;
            }
            MeduziAnimationSample sample = new MeduziAnimationSample {
                kind = kind, direction = packet[15], time = BitConverter.ToSingle(packet, 16),
                receivedAt = Time.unscaledTime,
                name = MeduziUnityName(packet[15]) };
            meduziUnitySamples[id] = sample;
            AIActor actor;
            if (TryGetBossChildrenActor(id, out actor) && actor != null)
                TryApplyMeduziAnimation(id, actor, sample);
        }

        private static string MeduziUnityName(int direction)
        {
            return direction == 1 ? "MeduziFireLeft" : direction == 2 ? "MeduziFireRight" : "MeduziFireDown";
        }

        private static string MeduziUnderwaterName(AIActor actor, int kind)
        {
            // The event kind is authoritative. A replica may still be in None/Gone while
            // starting the new transition; selecting the clip bound to that old state can
            // restart dive again after surface. Do not infer a transition from State or a
            // same-named idle fallback; native supplied dive/surface for these events.
            return kind == MeduziPresentationWire.UnderwaterDisappear ? "dive" : "surface";
        }

        private bool TryApplyMeduziAnimation(int id, AIActor actor, MeduziAnimationSample sample)
        {
            if (sample.applied || sample.completed) return true;
            if (actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return false;
            // Expiry drops an unavailable sample; it does not cause a periodic replay.
            if (Time.unscaledTime - sample.receivedAt > 5f) { sample.completed = true; return false; }
            meduziAnimationReplayDepth++;
            try
            {
                if (sample.kind == MeduziPresentationWire.UnityAnimation)
                {
                    // Native MeduziUziFire1 uses SampleAnimation directly, with no Play.
                    // Use the same bullet-bank Animation and GameObject, at the captured time.
                    if (actor.bulletBank == null) return false;
                    Animation animation = actor.bulletBank.GetUnityAnimation();
                    if (animation == null) return false;
                    string name = MeduziUnityName(sample.direction);
                    AnimationState state = animation[name];
                    if (state == null || state.clip == null) return false;
                    GameObject target = animation.gameObject;
                    state.clip.SampleAnimation(target, sample.time);
                    sample.applied = true;
                    if (MeduziAnimationTraceEnabled)
                        LogBoth("meduzi animation client kind=unity name=" + name
                            + " clip=" + state.clip.name + " object=" + target.name + " time=" + sample.time.ToString("F4"));
                    TraceMeduziUnityPose(id, target, name, sample.time);
                }
                else
                {
                    if (actor.aiAnimator == null || actor.spriteAnimator == null) return false;
                    string name = MeduziUnderwaterName(actor, sample.kind);
                    MeduziBodyReplayFor(id, actor).MuteRoot(actor.spriteAnimator);
                    actor.aiAnimator.enabled = true;
                    actor.spriteAnimator.enabled = true;
                    bool played = sample.kind == MeduziPresentationWire.UnderwaterDisappear
                        ? actor.aiAnimator.PlayUntilCancelled(name, suppressHitStates: true)
                        : actor.aiAnimator.PlayUntilFinished(name, suppressHitStates: true);
                    sample.applied = true;
                    sample.name = name;
                    sample.lastTraceAt = Time.unscaledTime;
                    LogBoth("meduzi animation client kind=" + sample.kind + " name=" + name
                        + " played=" + (played ? 1 : 0)
                        + " clip=" + (actor.spriteAnimator.CurrentClip == null ? "-" : actor.spriteAnimator.CurrentClip.name));
                }
                return true;
            }
            catch (Exception exception)
            {
                if (meduziAnimationLogs.Add(id * 16 + sample.kind))
                    LogBoth("meduzi animation replay failed: " + exception);
                return false;
            }
            finally { meduziAnimationReplayDepth--; }
        }

        private void TickMeduziAnimations()
        {
            TickMeduziAnimationSamples(meduziUnderwaterSamples);
            TickMeduziAnimationSamples(meduziUnitySamples);
            TickMeduziBodyAnimations();
        }

        private void TickMeduziAnimationSamples(Dictionary<int, MeduziAnimationSample> samples)
        {
            foreach (KeyValuePair<int, MeduziAnimationSample> entry in samples)
            {
                int id = entry.Key;
                MeduziAnimationSample sample = entry.Value;
                AIActor actor;
                if (!TryGetBossChildrenActor(id, out actor) || actor == null) continue;
                // This is only a bounded pending-application retry.  Once applied, the native
                // AIAnimator advances on its own; no PlayUntil* call occurs in this loop.
                if (!sample.applied) TryApplyMeduziAnimation(id, actor, sample);
                if (sample.kind != MeduziPresentationWire.UnityAnimation)
                {
                    tk2dSpriteAnimator animator = actor.spriteAnimator;
                    string clip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
                    bool playing = animator != null && animator.IsPlaying(sample.name);
                    if (sample.applied && clip == sample.name) sample.observedClip = true;
                    if (sample.applied && sample.observedClip && !playing) sample.completed = true;
                    if (MeduziAnimationTraceEnabled && Time.unscaledTime - sample.lastTraceAt >= 0.05f)
                    {
                        sample.lastTraceAt = Time.unscaledTime;
                        LogMeduziBodyFrame(id, actor, sample, playing);
                    }
                }
                if (sample.completed || Time.unscaledTime - sample.receivedAt > 5f)
                    meduziAnimationExpired.Add(id);
            }
            for (int i = 0; i < meduziAnimationExpired.Count; i++) samples.Remove(meduziAnimationExpired[i]);
            meduziAnimationExpired.Clear();
        }

        private void LogMeduziBodyFrame(int id, AIActor actor, MeduziAnimationSample sample)
        {
            if (!MeduziAnimationTraceEnabled) return;
            bool playing = sample.kind != 0 && actor.spriteAnimator != null && actor.spriteAnimator.IsPlaying(sample.name);
            LogMeduziBodyFrame(id, actor, sample, playing);
        }

        private void LogMeduziBodyFrame(int id, AIActor actor, MeduziAnimationSample sample, bool playing)
        {
            if (!MeduziAnimationTraceEnabled) return;
            tk2dSpriteAnimator animator = actor.spriteAnimator;
            string clip = animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "-";
            int frame = -1;
            float seconds = -1f;
            try { if (animator != null && animator.CurrentClip != null) { frame = animator.CurrentFrame; seconds = animator.ClipTimeSeconds; } }
            catch (Exception) { }
            bool body = actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled;
            Renderer shadowRenderer = actor.ShadowObject == null ? null : actor.ShadowObject.GetComponent<Renderer>();
            bool shadow = shadowRenderer != null && shadowRenderer.enabled;
            bool gun = actor.aiShooter != null && actor.aiShooter.CurrentGun != null && actor.aiShooter.CurrentGun.sprite != null
                && actor.aiShooter.CurrentGun.sprite.renderer != null && actor.aiShooter.CurrentGun.sprite.renderer.enabled;
            bool crawl = false;
            BossChildren parts;
            if (bossChildren != null && bossChildren.TryGetValue(id, out parts) && parts.actor == actor)
                foreach (KeyValuePair<uint, BossChildView> pair in parts.parts)
                    if (pair.Value.path == "$etgm-meduzi/crawl/" && pair.Value.sprite != null)
                        crawl |= pair.Value.sprite.gameObject.activeInHierarchy;
            LogBoth("meduzi animation frame id=" + id + " kind=" + sample.kind + " name=" + sample.name
                + " clip=" + clip + " frame=" + frame + " seconds=" + seconds.ToString("F4")
                + " playing=" + (playing ? 1 : 0) + " observedClip=" + (sample.observedClip ? 1 : 0)
                + " applied=" + (sample.applied ? 1 : 0)
                + " completed=" + (sample.completed ? 1 : 0) + " body=" + (body ? 1 : 0)
                + " crawl=" + (crawl ? 1 : 0) + " shadow=" + (shadow ? 1 : 0) + " gun=" + (gun ? 1 : 0)
                + " t=" + Time.unscaledTime.ToString("F4"));
        }

        private void TraceMeduziUnityPose(int id, GameObject root, string name, float time)
        {
            if (!MeduziAnimationTraceEnabled) return;
            // The observation is taken after the original/replayed SampleAnimation call.  It
            // identifies actual changed child transforms, not just a clip name on the wire.
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            MeduziUnityPoseState previous;
            if (!meduziUnityPoses.TryGetValue(id, out previous) || previous.transforms.Length != children.Length)
            {
                previous = new MeduziUnityPoseState { transforms = children, positions = new Vector3[children.Length],
                    rotations = new Quaternion[children.Length], scales = new Vector3[children.Length] };
                meduziUnityPoses[id] = previous;
            }
            for (int i = 0; i < children.Length; i++)
            {
                Transform child = children[i];
                Vector3 position = child.localPosition;
                Quaternion rotation = child.localRotation;
                Vector3 scale = child.localScale;
                if (previous.transforms[i] != child || previous.positions[i] != position
                    || previous.rotations[i] != rotation || previous.scales[i] != scale)
                    LogBoth("meduzi unity pose id=" + id + " name=" + name + " time=" + time.ToString("F4")
                        + " child=" + child.name + " pos=" + position.ToString("F4")
                        + " rot=" + rotation.eulerAngles.ToString("F3") + " scale=" + scale.ToString("F4"));
                previous.transforms[i] = child; previous.positions[i] = position;
                previous.rotations[i] = rotation; previous.scales[i] = scale;
            }
        }

        private void ClearMeduziAnimations()
        {
            meduziUnderwaterSamples.Clear(); meduziUnitySamples.Clear(); meduziAnimationSequences.Clear();
            meduziCommandSequences.Clear();
            meduziAnimationLogs.Clear(); meduziAnimationExpired.Clear(); meduziUnityPoses.Clear();
            ClearMeduziBodyAnimations();
        }
    }
}
