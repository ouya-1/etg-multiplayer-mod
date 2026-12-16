using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MeduziBodyReplay
        {
            public AIActor actor;
            public AIAnimator animator;
            public string name;
            public float facing;
            public bool facingKnown, lockFacing;
            // Releasing the lease does not rewind this actor's current intro episode.
            public bool introConsumed, introIgnoreTimeScale;
            public float tracedAt = -100f;
            private tk2dSpriteAnimator mutedRoot;
            private bool originalMute;

            public void MuteRoot(tk2dSpriteAnimator root)
            {
                if (mutedRoot == root) return;
                RestoreRootAudio();
                mutedRoot = root;
                originalMute = root.MuteAudio;
                root.MuteAudio = true;
            }

            public void RestoreRootAudio()
            {
                if (mutedRoot != null) mutedRoot.MuteAudio = originalMute;
                mutedRoot = null;
            }
        }
        private sealed class MeduziBodyCommand
        {
            public int kind, flags;
            public float value;
            public float expires;
            public uint key;
        }
        private sealed class MeduziBodyFacing
        {
            public float angle = -1000f;
            public bool locked;
        }
        private readonly Dictionary<int, MeduziBodyReplay> meduziBodyReplays = new Dictionary<int, MeduziBodyReplay>();
        private readonly Dictionary<int, MeduziBodyFacing> meduziBodyFacings = new Dictionary<int, MeduziBodyFacing>();
        private readonly Dictionary<int, List<MeduziBodyCommand>> meduziPendingBody = new Dictionary<int, List<MeduziBodyCommand>>();
        // 一具 Meduzi 的待重放命令队列上限。命令是 10 Hz 级的离散事件（动作结束/朝向/覆盖），
        // 正常路径下复制体在几十毫秒内就位、队列随即清空；复制体长时间不出现时（配额拒绝、
        // 换层途中）原来会按每次事件无限追加，且只在 `DropMeduziRoot` 才清 ⇒ 与 0x1D 的
        // `EnemyChildAnimationPendingMax` 同一类无界增长。满时优先丢最旧的非 BodyEnd，
        // 避免动作终止命令被挤掉导致旧动作残留；全为 BodyEnd 时才丢最旧。
        private const int MeduziPendingBodyMax = 32;
        private const int MeduziPendingBodyOwners = 32, MeduziPendingBodyOwnersPerTick = 4, MeduziPendingBodyPerTick = 8;
        private const float MeduziPendingBodyLifetime = 15f;
        private readonly List<int> meduziPendingBodyKeys = new List<int>();
        private int meduziPendingBodyCursor;
        private readonly HashSet<int> meduziBodyErrors = new HashSet<int>();

        private void InstallMeduziBodyAnimationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "EndAnimationIf"),
                postfix: new HarmonyMethod(GetType(), "MeduziBodyEndIfPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "EndAnimation"),
                postfix: new HarmonyMethod(GetType(), "MeduziBodyEndAllPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "set_LockFacingDirection"),
                postfix: new HarmonyMethod(GetType(), "MeduziBodyLockPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "set_OverrideIdleAnimation"),
                postfix: new HarmonyMethod(GetType(), "MeduziBodyIdlePostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "set_OverrideMoveAnimation"),
                postfix: new HarmonyMethod(GetType(), "MeduziBodyMovePostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIAnimator), "set_FacingDirection"),
                postfix: new HarmonyMethod(GetType(), "MeduziBodyFacingPostfix"));
            // Native attack selection AND ContinuousUpdate run inside this Update.
            // Restricting to UpdateBehaviorClass would omit the outer group's later attacks.
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Update"),
                prefix: new HarmonyMethod(GetType(), "MeduziBodyBehaviorPrefix"),
                finalizer: new HarmonyMethod(GetType(), "MeduziBodyBehaviorFinalizer"));
        }

        public sealed class MeduziBodyBehaviorScope
        {
            public EtgMultiplayerPlugin plugin;
            public int id;
            public string behavior;
        }
        [ThreadStatic] private static MeduziBodyBehaviorScope meduziBodyBehaviorScope;
        public static void MeduziBodyBehaviorPrefix(BehaviorSpeculator __instance,
            out MeduziBodyBehaviorScope __state)
        {
            __state = meduziBodyBehaviorScope; meduziBodyBehaviorScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            AIActor actor = __instance.GetComponent<AIActor>();
            int id;
            if (actor == null || actor.EnemyGuid != MeduziMuzzleGuid || !plugin.TryFindEnemyActor(actor, out id)) return;
            string name = "AttackBehaviors";
            BehaviorBase active = __instance.ActiveContinuousAttackBehavior;
            AttackBehaviorGroup group = active as AttackBehaviorGroup;
            if (group != null && group.CurrentBehavior != null) name = group.CurrentBehavior.GetType().Name;
            else if (active != null) name = active.GetType().Name;
            meduziBodyBehaviorScope = new MeduziBodyBehaviorScope { plugin = plugin, id = id, behavior = name };
        }
        public static void MeduziBodyBehaviorFinalizer(MeduziBodyBehaviorScope __state)
        {
            meduziBodyBehaviorScope = __state;
        }
        public static void MeduziBodyEndIfPostfix(AIAnimator __instance, string name, bool __result)
        {
            MeduziCaptureBodyEnd(__instance, name, __result);
        }
        public static void MeduziBodyEndAllPostfix(AIAnimator __instance)
        {
            MeduziCaptureBodyEnd(__instance, null, true);
        }
        public static void MeduziBodyLockPostfix(AIAnimator __instance)
        {
            MeduziCaptureBodyProperty(__instance, MeduziPresentationWire.BodyFacing, null);
        }
        public static void MeduziBodyFacingPostfix(AIAnimator __instance)
        {
            if (__instance != null && __instance.LockFacingDirection)
                MeduziCaptureBodyProperty(__instance, MeduziPresentationWire.BodyFacing, null);
        }
        public static void MeduziBodyIdlePostfix(AIAnimator __instance, string value)
        {
            MeduziCaptureBodyProperty(__instance, MeduziPresentationWire.BodyIdleOverride, value);
        }
        public static void MeduziBodyMovePostfix(AIAnimator __instance, string value)
        {
            MeduziCaptureBodyProperty(__instance, MeduziPresentationWire.BodyMoveOverride, value);
        }
        private static void MeduziCaptureBodyEnd(AIAnimator animator, string name, bool result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!result || plugin == null || !plugin.hosting || plugin.meduziAnimationReplayDepth > 0) return;
            int id;
            if (!plugin.TryGetMeduziBodyActor(animator, out id)) return;
            plugin.SendMeduziAnimation(id, MeduziPresentationWire.BodyEnd, 0, 0f, name);
        }
        private static void MeduziCaptureBodyProperty(AIAnimator animator, int kind, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.meduziAnimationReplayDepth > 0) return;
            int id;
            if (!plugin.TryGetMeduziBodyActor(animator, out id)) return;
            if (kind == MeduziPresentationWire.BodyFacing)
                plugin.SendMeduziAnimation(id, kind, animator.LockFacingDirection ? 1 : 0, animator.FacingDirection, null);
            else plugin.SendMeduziAnimation(id, kind, 0, 0f, name);
        }
        private bool TryGetMeduziBodyActor(AIAnimator animator, out int id)
        {
            id = -1;
            if (animator == null) return false;
            AIActor actor = animator.GetComponent<AIActor>();
            return actor != null && actor.EnemyGuid == MeduziMuzzleGuid && TryFindEnemyActor(actor, out id);
        }

        private void CaptureMeduziBodyAnimation(int id, AIAnimator animator, string name, bool cancelled,
            bool suppressHitStates, bool played)
        {
            if (!played || animator == null || string.IsNullOrEmpty(name)) return;
            AIActor actor = animator.GetComponent<AIActor>();
            if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) return;
            MeduziBodyBehaviorScope scope = meduziBodyBehaviorScope;
            if (scope == null || !object.ReferenceEquals(scope.plugin, this) || scope.id != id || !animator.enabled) return;
            CaptureMeduziBodyAnimatorState(id, actor);
            int kind = cancelled ? MeduziPresentationWire.BodyCancelled : MeduziPresentationWire.BodyFinished;
            SendMeduziAnimation(id, kind, suppressHitStates ? 1 : 0, 0f, name);
            MeduziBodyReplay replay;
            if (!meduziBodyReplays.TryGetValue(id, out replay)) meduziBodyReplays[id] = replay = new MeduziBodyReplay();
            replay.actor = actor; replay.animator = animator; replay.name = name;
            LogBoth("meduzi body host call id=" + id + " kind=" + kind + " name=" + name
                + " behavior=" + scope.behavior
                + " facing=" + animator.FacingDirection.ToString("F3") + " locked=" + (animator.LockFacingDirection ? 1 : 0));
        }

        private void CaptureMeduziBodyAnimatorState(int id, AIActor actor)
        {
            if (!hosting || actor == null || actor.aiAnimator == null) return;
            AIAnimator animator = actor.aiAnimator;
            MeduziBodyFacing prior;
            bool known = meduziBodyFacings.TryGetValue(id, out prior);
            if (!known) meduziBodyFacings[id] = prior = new MeduziBodyFacing();
            if (!known || prior.angle != animator.FacingDirection || prior.locked != animator.LockFacingDirection)
            {
                prior.angle = animator.FacingDirection; prior.locked = animator.LockFacingDirection;
                SendMeduziAnimation(id, MeduziPresentationWire.BodyFacing, prior.locked ? 1 : 0, prior.angle, null);
            }
            MeduziBodyReplay replay;
            if (MeduziAnimationTraceEnabled && meduziBodyReplays.TryGetValue(id, out replay) && replay.actor == actor
                && Time.unscaledTime - replay.tracedAt >= .05f)
            {
                replay.tracedAt = Time.unscaledTime;
                LogMeduziBodyFrame(id, actor, new MeduziAnimationSample { kind = 4, name = replay.name },
                    animator.IsPlaying(replay.name));
            }
        }

        private static string MeduziBodyLogicalName(AIAnimator animator, uint key)
        {
            if (animator == null || animator.OtherAnimations == null) return null;
            for (int i = 0; i < animator.OtherAnimations.Count; i++)
            {
                AIAnimator.NamedDirectionalAnimation entry = animator.OtherAnimations[i];
                if (entry != null && !string.IsNullOrEmpty(entry.name) && entry.anim != null
                    && entry.anim.Type != DirectionalAnimation.DirectionType.None
                    && BossChildrenWire.Key(entry.name) == key) return entry.name;
            }
            return null;
        }
        private static string MeduziBodyClip(AIAnimator animator, string logicalName, float facing)
        {
            if (animator == null || animator.spriteAnimator == null || animator.spriteAnimator.Library == null
                || animator.spriteAnimator.Library.clips == null || string.IsNullOrEmpty(logicalName)) return null;
            DirectionalAnimation direction = null;
            for (int i = 0; i < animator.OtherAnimations.Count; i++)
                if (animator.OtherAnimations[i] != null && animator.OtherAnimations[i].name == logicalName)
                    direction = animator.OtherAnimations[i].anim;
            string actualName = direction == null ? logicalName
                : direction.GetInfo(facing, frameUpdate: false).name;
            foreach (tk2dSpriteAnimationClip clip in animator.spriteAnimator.Library.clips)
                if (clip != null && clip.name == actualName) return clip.name;
            return null;
        }
        private MeduziBodyReplay MeduziBodyReplayFor(int id, AIActor actor)
        {
            MeduziBodyReplay replay;
            if (!meduziBodyReplays.TryGetValue(id, out replay) || replay.actor != actor)
            {
                if (replay != null) replay.RestoreRootAudio();
                meduziBodyReplays[id] = replay = new MeduziBodyReplay { actor = actor };
            }
            replay.animator = actor.aiAnimator;
            return replay;
        }
        private void ReleaseMeduziRootAudio(int id)
        {
            MeduziBodyReplay replay;
            if (meduziBodyReplays.TryGetValue(id, out replay)) replay.RestoreRootAudio();
        }

        private void ResetClientMeduziIntroEpisode()
        {
            EndClientMeduziIntro();
            foreach (MeduziBodyReplay replay in meduziBodyReplays.Values) replay.introConsumed = false;
        }

        private void EndClientMeduziIntro()
        {
            if (!clientMeduziIntroStarted) return;
            int id = clientMeduziIntroId;
            AIActor actor = clientMeduziIntroActor;
            clientMeduziIntroActor = null;
            clientMeduziIntroId = -1;
            clientMeduziIntroStarted = false;
            try
            {
                if (actor != null && actor.aiAnimator != null) actor.aiAnimator.enabled = true;
                tk2dSpriteAnimator root = actor != null ? actor.spriteAnimator : null;
                MeduziBodyReplay replay;
                if (root != null && meduziBodyReplays.TryGetValue(id, out replay) && replay.actor == actor)
                {
                    root.ignoreTimeScale = replay.introIgnoreTimeScale;
                    // A replacement clip belongs to the next writer, not to the intro.
                    if (root.CurrentClip == null || root.CurrentClip.name == "intro")
                    {
                        try { root.Stop(); }
                        catch (Exception error)
                        {
                            // Native teardown must not interrupt other leases or boss input cleanup.
                            LogBoth("meduzi client intro stop failed id=" + id + ": " + error.Message);
                        }
                    }
                }
            }
            finally { ReleaseMeduziRootAudio(id); }
        }

        private void DropMeduziRoot(int id)
        {
            if (clientMeduziIntroStarted && clientMeduziIntroId == id) EndClientMeduziIntro();
            ReleaseMeduziRootAudio(id);
            meduziBodyReplays.Remove(id);
            meduziPendingBody.Remove(id);
            meduziUnderwaterSamples.Remove(id);
            meduziUnitySamples.Remove(id);
        }

        private bool ApplyMeduziRootFrame(int id, EnemyState state, tk2dSpriteAnimator root,
            tk2dSpriteAnimationClip clip)
        {
            if (hosting || root == null || root != state.actor.spriteAnimator) return false;
            if (state.clientTerminal)
            {
                DropMeduziRoot(id);
                return false;
            }
            bool intro = clientMeduziIntroStarted && clientMeduziIntroId == id;
            if (intro && (!root.enabled || root.CurrentClip == null || root.CurrentClip.name != "intro" || clip.name != "intro"))
            {
                EndClientMeduziIntro();
                intro = false;
            }
            if (!root.enabled)
            {
                ReleaseMeduziRootAudio(id);
                return false;
            }
            AIAnimator body = state.actor.aiAnimator;
            bool action = body != null && body.enabled && (!body.IsIdle()
                || !string.IsNullOrEmpty(body.OverrideIdleAnimation)
                || !string.IsNullOrEmpty(body.OverrideMoveAnimation));
            if (intro || action)
            {
                // The authored audio stream is independent of this local animation.
                if (action) MeduziBodyReplayFor(id, state.actor).MuteRoot(root);
                if (root.CurrentClip == clip && root.ClipFps != state.clipFps) root.ClipFps = state.clipFps;
                return true;
            }
            if (body != null) body.enabled = false;
            root.enabled = false;
            ReleaseMeduziRootAudio(id);
            return false;
        }

        private void HandleMeduziBodyAnimation(int id, int kind, int flags, float value, uint key)
        {
            AIActor actor;
            List<MeduziBodyCommand> pending;
            if (meduziPendingBody.TryGetValue(id, out pending)
                || !TryGetBossChildrenActor(id, out actor) || actor == null || actor.EnemyGuid != MeduziMuzzleGuid
                || actor.aiAnimator == null || actor.spriteAnimator == null)
            {
                if (pending == null)
                {
                    if (meduziPendingBody.Count >= MeduziPendingBodyOwners) return;
                    meduziPendingBody[id] = pending = new List<MeduziBodyCommand>();
                }
                if (pending.Count >= MeduziPendingBodyMax)
                {
                    int drop = 0;
                    for (int i = 0; i < pending.Count; i++)
                    {
                        if (pending[i].kind != MeduziPresentationWire.BodyEnd) { drop = i; break; }
                    }
                    pending.RemoveAt(drop);
                }
                pending.Add(new MeduziBodyCommand { kind = kind, flags = flags, value = value, key = key,
                    expires = Time.unscaledTime + MeduziPendingBodyLifetime });
                return;
            }
            ApplyMeduziBodyCommand(id, actor, kind, flags, value, key);
        }
        private void ApplyMeduziBodyCommand(int id, AIActor actor, int kind, int flags, float value, uint key)
        {
            if (hosting || actor.aiAnimator == null || actor.spriteAnimator == null) return;
            if (kind == MeduziPresentationWire.UnderwaterDisappear || kind == MeduziPresentationWire.UnderwaterReappear)
            {
                if (clientMeduziIntroStarted && clientMeduziIntroId == id) EndClientMeduziIntro();
                MeduziAnimationSample sample = new MeduziAnimationSample {
                    kind = kind, receivedAt = Time.unscaledTime,
                    name = MeduziUnderwaterName(actor, kind) };
                meduziUnderwaterSamples[id] = sample;
                TryApplyMeduziAnimation(id, actor, sample);
                return;
            }
            MeduziBodyReplay replay = MeduziBodyReplayFor(id, actor);
            AIAnimator animator = actor.aiAnimator;
            if (kind == MeduziPresentationWire.VfxPlay || kind == MeduziPresentationWire.VfxStop)
            {
                string vfxName = null;
                for (int i = 0; i < animator.OtherVFX.Count; i++)
                    if (BossChildrenWire.Key(animator.OtherVFX[i].name) == key) vfxName = animator.OtherVFX[i].name;
                if (vfxName == null) return;
                meduziAnimationReplayDepth++;
                try
                {
                    if (kind == MeduziPresentationWire.VfxPlay) animator.PlayVfx(vfxName);
                    else animator.StopVfx(vfxName);
                }
                finally { meduziAnimationReplayDepth--; }
                for (int i = 0; i < animator.OtherVFX.Count; i++)
                    if (animator.OtherVFX[i].name == vfxName)
                        LogBoth("meduzi vfx client id=" + id + " kind=" + kind + " name=" + vfxName
                            + " live=" + MeduziVfxLiveCount(animator.OtherVFX[i].vfxPool));
                return;
            }
            meduziAnimationReplayDepth++;
            try
            {
                if (kind == MeduziPresentationWire.BodyFacing)
                {
                    replay.facing = value; replay.facingKnown = true; replay.lockFacing = (flags & 1) != 0;
                    animator.FacingDirection = value; animator.LockFacingDirection = replay.lockFacing;
                }
                else if (kind == MeduziPresentationWire.BodyIdleOverride || kind == MeduziPresentationWire.BodyMoveOverride)
                {
                    string name = key == 0 ? null : MeduziBodyLogicalName(animator, key);
                    if (key != 0 && name == null) { MeduziBodyMissing(id, kind, key); return; }
                    if (name != null && clientMeduziIntroStarted && clientMeduziIntroId == id) EndClientMeduziIntro();
                    if (kind == MeduziPresentationWire.BodyIdleOverride) animator.OverrideIdleAnimation = name;
                    else animator.OverrideMoveAnimation = name;
                    if (name != null)
                    {
                        replay.MuteRoot(actor.spriteAnimator);
                        animator.enabled = true; actor.spriteAnimator.enabled = true;
                    }
                }
                else if (kind == MeduziPresentationWire.BodyEnd)
                {
                    if (key == 0) animator.EndAnimation();
                    else
                    {
                        string name = MeduziBodyLogicalName(animator, key);
                        if (name == null) { MeduziBodyMissing(id, kind, key); return; }
                        animator.EndAnimationIf(name);
                    }
                    LogBoth("meduzi body client end id=" + id + " key=" + key);
                }
                else
                {
                    string name = MeduziBodyLogicalName(animator, key);
                    if (name == null) { MeduziBodyMissing(id, kind, key); return; }
                    if (clientMeduziIntroStarted && clientMeduziIntroId == id) EndClientMeduziIntro();
                    if (replay.facingKnown) animator.FacingDirection = replay.facing;
                    animator.LockFacingDirection = replay.lockFacing;
                    replay.MuteRoot(actor.spriteAnimator);
                    animator.enabled = true; actor.spriteAnimator.enabled = true;
                    bool suppress = (flags & 1) != 0;
                    bool played = kind == MeduziPresentationWire.BodyFinished
                        ? animator.PlayUntilFinished(name, suppress)
                        : animator.PlayUntilCancelled(name, suppress);
                    if (!played || MeduziBodyClip(animator, name, replay.facingKnown ? replay.facing : animator.FacingDirection) == null)
                    { MeduziBodyMissing(id, kind, key); return; }
                    replay.name = name;
                    LogBoth("meduzi body client call id=" + id + " kind=" + kind + " name=" + name
                        + " facing=" + animator.FacingDirection.ToString("F3") + " locked=" + (animator.LockFacingDirection ? 1 : 0));
                }
            }
            catch (Exception exception)
            {
                if (meduziBodyErrors.Add(id * 32 + kind)) LogBoth("meduzi body replay failed id=" + id + " " + exception);
            }
            finally { meduziAnimationReplayDepth--; }
        }
        private void MeduziBodyMissing(int id, int kind, uint key)
        {
            if (meduziBodyErrors.Add(id * 32 + kind))
                LogBoth("meduzi body replay missing authored clip id=" + id + " kind=" + kind + " key=" + key);
        }
        private void TickMeduziBodyAnimations()
        {
            if (meduziPendingBody.Count != 0)
            {
                meduziPendingBodyKeys.Clear();
                meduziPendingBodyKeys.AddRange(meduziPendingBody.Keys);
                int count = meduziPendingBodyKeys.Count;
                meduziPendingBodyCursor %= count;
                for (int owner = 0; owner < Math.Min(count, MeduziPendingBodyOwnersPerTick); owner++)
                {
                    int id = meduziPendingBodyKeys[meduziPendingBodyCursor];
                    if (++meduziPendingBodyCursor == count) meduziPendingBodyCursor = 0;
                    List<MeduziBodyCommand> pending;
                    if (!meduziPendingBody.TryGetValue(id, out pending)) continue;
                    int expired = 0;
                    while (expired < pending.Count && Time.unscaledTime >= pending[expired].expires) expired++;
                    if (expired != 0) pending.RemoveRange(0, expired);
                    AIActor actor;
                    if (pending.Count != 0 && TryGetBossChildrenActor(id, out actor) && actor != null
                        && actor.EnemyGuid == MeduziMuzzleGuid && actor.aiAnimator != null && actor.spriteAnimator != null)
                    {
                        int budget = Math.Min(pending.Count, MeduziPendingBodyPerTick);
                        for (int index = 0; index < budget; index++)
                        {
                            MeduziBodyCommand command = pending[index];
                            ApplyMeduziBodyCommand(id, actor, command.kind, command.flags, command.value, command.key);
                        }
                        pending.RemoveRange(0, budget);
                    }
                    if (pending.Count == 0) meduziPendingBody.Remove(id);
                }
            }
            if (hosting || !MeduziAnimationTraceEnabled) return;
            foreach (KeyValuePair<int, MeduziBodyReplay> entry in meduziBodyReplays)
            {
                MeduziBodyReplay replay = entry.Value;
                AIActor actor = replay.actor;
                if (actor == null || replay.animator == null || string.IsNullOrEmpty(replay.name)) continue;
                bool playing = replay.animator.IsPlaying(replay.name);
                if (Time.unscaledTime - replay.tracedAt >= .05f)
                {
                    replay.tracedAt = Time.unscaledTime;
                    LogMeduziBodyFrame(entry.Key, actor, new MeduziAnimationSample { kind = 4, name = replay.name }, playing);
                }
            }
        }
        private void ClearMeduziBodyAnimations()
        {
            if (clientMeduziIntroStarted) EndClientMeduziIntro();
            foreach (MeduziBodyReplay replay in meduziBodyReplays.Values) replay.RestoreRootAudio();
            meduziBodyReplays.Clear(); meduziBodyFacings.Clear(); meduziPendingBody.Clear(); meduziBodyErrors.Clear();
            meduziPendingBodyKeys.Clear(); meduziPendingBodyCursor = 0;
            meduziBodyBehaviorScope = null;
        }
    }
}
