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
            if (actor == null || actor.EnemyGuid != MeduziMuzzle.Guid || !plugin.TryFindEnemyActor(actor, out id)) return;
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
            if (!result || plugin == null || !plugin.hosting || plugin.meduziReplayCore.IsReplaying) return;
            int id;
            if (!plugin.TryGetMeduziBodyActor(animator, out id)) return;
            plugin.SendMeduziAnimation(id, MeduziPresentationWire.BodyEnd, 0, 0f, name);
        }
        private static void MeduziCaptureBodyProperty(AIAnimator animator, int kind, string name)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.meduziReplayCore.IsReplaying) return;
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
            return actor != null && actor.EnemyGuid == MeduziMuzzle.Guid && TryFindEnemyActor(actor, out id);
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
            AIActor actor;
            int id;
            if (!meduziIntroCore.TryTake(out actor, out id)) return;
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
            if (meduziIntroCore.Matches(id)) EndClientMeduziIntro();
            ReleaseMeduziRootAudio(id);
            meduziBodyReplays.Remove(id);
            meduziPendingBody.Remove(id);
            meduziReplayCore.Drop(id);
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
            bool intro = meduziIntroCore.Matches(id);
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
                || !TryGetBossChildrenActor(id, out actor) || actor == null || actor.EnemyGuid != MeduziMuzzle.Guid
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
                if (meduziIntroCore.Matches(id)) EndClientMeduziIntro();
                MeduziAnimationSample sample = new MeduziAnimationSample {
                    kind = kind, receivedAt = Time.unscaledTime,
                    name = MeduziUnderwaterName(actor, kind) };
                meduziReplayCore.StoreUnderwater(id, sample);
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
                meduziReplayCore.EnterReplay();
                try
                {
                    if (kind == MeduziPresentationWire.VfxPlay) animator.PlayVfx(vfxName);
                    else animator.StopVfx(vfxName);
                }
                finally { meduziReplayCore.ExitReplay(); }
                for (int i = 0; i < animator.OtherVFX.Count; i++)
                    if (animator.OtherVFX[i].name == vfxName)
                        LogBoth("meduzi vfx client id=" + id + " kind=" + kind + " name=" + vfxName
                            + " live=" + MeduziMuzzle.LiveVfxCount(animator.OtherVFX[i].vfxPool));
                return;
            }
            meduziReplayCore.EnterReplay();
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
                    if (name != null && meduziIntroCore.Matches(id)) EndClientMeduziIntro();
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
                    if (meduziIntroCore.Matches(id)) EndClientMeduziIntro();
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
            finally { meduziReplayCore.ExitReplay(); }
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
                        && actor.EnemyGuid == MeduziMuzzle.Guid && actor.aiAnimator != null && actor.spriteAnimator != null)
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
            if (meduziIntroCore.Started) EndClientMeduziIntro();
            foreach (MeduziBodyReplay replay in meduziBodyReplays.Values) replay.RestoreRootAudio();
            meduziBodyReplays.Clear(); meduziBodyFacings.Clear(); meduziPendingBody.Clear(); meduziBodyErrors.Clear();
            meduziPendingBodyKeys.Clear(); meduziPendingBodyCursor = 0;
            meduziBodyBehaviorScope = null;
        }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
        // Typed ports preserve EnemyState's existing private identity and field ownership.
        // These ports are values; visiting an actor or candidate does not allocate a delegate.
        private readonly global::EtgMultiplayer.ReplicaPlaybackFlow replicaPlaybackFlow =
            new global::EtgMultiplayer.ReplicaPlaybackFlow();

        internal struct ReplicaEnemyPort
        {
            private readonly global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState Value;
            internal ReplicaEnemyPort(object value) { Value = (global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState)value; }
            internal bool IsMissing { get { return Value == null; } }
            internal object Identity { get { return Value; } }
            internal global::AIActor actor { get { return Value.actor; } }
            internal global::tk2dSpriteAnimator animator { get { return Value.animator; } set { Value.animator = value; } }
            internal bool bodyFrameRewound { get { return Value.bodyFrameRewound; } set { Value.bodyFrameRewound = value; } }
            internal float bodyHeight { get { return Value.bodyHeight; } }
            internal global::AIActor childAnimActor { get { return Value.childAnimActor; } set { Value.childAnimActor = value; } }
            internal global::tk2dSpriteAnimator childAnimAnimator { get { return Value.childAnimAnimator; } set { Value.childAnimAnimator = value; } }
            internal uint childAnimAppliedUtcMs { get { return Value.childAnimAppliedUtcMs; } set { Value.childAnimAppliedUtcMs = value; } }
            internal uint childAnimClipHash { get { return Value.childAnimClipHash; } set { Value.childAnimClipHash = value; } }
            internal byte childAnimClipIndex { get { return Value.childAnimClipIndex; } set { Value.childAnimClipIndex = value; } }
            internal byte childAnimFrame { get { return Value.childAnimFrame; } set { Value.childAnimFrame = value; } }
            internal uint childAnimHostUtcMs { get { return Value.childAnimHostUtcMs; } set { Value.childAnimHostUtcMs = value; } }
            internal global::tk2dSpriteAnimationClip childAnimLastClip { get { return Value.childAnimLastClip; } set { Value.childAnimLastClip = value; } }
            internal uint childAnimLastClipHash { get { return Value.childAnimLastClipHash; } set { Value.childAnimLastClipHash = value; } }
            internal byte childAnimLastClipIndex { get { return Value.childAnimLastClipIndex; } set { Value.childAnimLastClipIndex = value; } }
            internal string childAnimLastClipName { get { return Value.childAnimLastClipName; } set { Value.childAnimLastClipName = value; } }
            internal global::tk2dSpriteAnimationClip[] childAnimLastClips { get { return Value.childAnimLastClips; } set { Value.childAnimLastClips = value; } }
            internal uint childAnimPathHash { get { return Value.childAnimPathHash; } set { Value.childAnimPathHash = value; } }
            internal bool childAnimPrimed { get { return Value.childAnimPrimed; } set { Value.childAnimPrimed = value; } }
            internal short childAnimRot { get { return Value.childAnimRot; } set { Value.childAnimRot = value; } }
            internal short childAnimScale { get { return Value.childAnimScale; } set { Value.childAnimScale = value; } }
            internal int childAnimSentFrame { get { return Value.childAnimSentFrame; } set { Value.childAnimSentFrame = value; } }
            internal uint childAnimSeq { get { return Value.childAnimSeq; } set { Value.childAnimSeq = value; } }
            internal global::tk2dBaseSprite childAnimSprite { get { return Value.childAnimSprite; } set { Value.childAnimSprite = value; } }
            internal global::UnityEngine.Transform childAnimTransform { get { return Value.childAnimTransform; } set { Value.childAnimTransform = value; } }
            internal bool childAnimVisible { get { return Value.childAnimVisible; } set { Value.childAnimVisible = value; } }
            internal short childAnimX { get { return Value.childAnimX; } set { Value.childAnimX = value; } }
            internal short childAnimY { get { return Value.childAnimY; } set { Value.childAnimY = value; } }
            internal short childAnimZ { get { return Value.childAnimZ; } set { Value.childAnimZ = value; } }
            internal bool clientTerminal { get { return Value.clientTerminal; } }
            internal float clipFps { get { return Value.clipFps; } }
            internal byte clipIndex { get { return Value.clipIndex; } }
            internal int floor { get { return Value.floor; } }
            internal byte frameIndex { get { return Value.frameIndex; } }
            internal string guid { get { return Value.guid; } }
            internal string hostChildAnimPath { get { return Value.hostChildAnimPath; } set { Value.hostChildAnimPath = value; } }
            internal bool inactive { get { return Value.inactive; } }
            internal float lastPacket { get { return Value.lastPacket; } }
            internal global::EtgMultiplayer.NetworkEnemyReplica replica { get { return Value.replica; } }
            internal float replicaFrameNudgeAt { get { return Value.replicaFrameNudgeAt; } set { Value.replicaFrameNudgeAt = value; } }
            internal float rootTimeScale { get { return Value.rootTimeScale; } }
            internal bool visibilityApplied { get { return Value.visibilityApplied; } set { Value.visibilityApplied = value; } }
            internal global::UnityEngine.Renderer[] visibilityBodyRenderers { get { return Value.visibilityBodyRenderers; } set { Value.visibilityBodyRenderers = value; } }
            internal global::System.Collections.Generic.Dictionary<global::UnityEngine.Renderer, bool> visibilityChildren { get { return Value.visibilityChildren; } set { Value.visibilityChildren = value; } }
            internal float visibilityDepthOffset { get { return Value.visibilityDepthOffset; } set { Value.visibilityDepthOffset = value; } }
            internal global::UnityEngine.Vector3 visibilityDepthPosition { get { return Value.visibilityDepthPosition; } set { Value.visibilityDepthPosition = value; } }
            internal bool visibilityHasGunHandController { get { return Value.visibilityHasGunHandController; } set { Value.visibilityHasGunHandController = value; } }
            internal bool visibilityHasShooter { get { return Value.visibilityHasShooter; } set { Value.visibilityHasShooter = value; } }
            internal int visibilityHierarchyCount { get { return Value.visibilityHierarchyCount; } set { Value.visibilityHierarchyCount = value; } }
            internal global::UnityEngine.Renderer visibilityOutline { get { return Value.visibilityOutline; } set { Value.visibilityOutline = value; } }
            internal bool visibilityPrimed { get { return Value.visibilityPrimed; } set { Value.visibilityPrimed = value; } }
            internal float visibilityRefreshAt { get { return Value.visibilityRefreshAt; } set { Value.visibilityRefreshAt = value; } }
            internal global::UnityEngine.Renderer[] visibilityRenderers { get { return Value.visibilityRenderers; } set { Value.visibilityRenderers = value; } }
            internal global::System.Collections.Generic.List<global::UnityEngine.Renderer> visibilityScratch { get { return Value.visibilityScratch; } }
            internal global::UnityEngine.Renderer visibilityShadow { get { return Value.visibilityShadow; } set { Value.visibilityShadow = value; } }
            internal global::UnityEngine.GameObject visibilityShadowObject { get { return Value.visibilityShadowObject; } set { Value.visibilityShadowObject = value; } }
            internal global::tk2dBaseSprite visibilitySprite { get { return Value.visibilitySprite; } set { Value.visibilitySprite = value; } }
            internal bool visible { get { return Value.visible; } }
        }

        internal struct ReplicaCandidateEnumerator
        {
            private global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState>.Enumerator iterator;
            internal ReplicaCandidateEnumerator(object source)
            {
                iterator = ((global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState>)source).GetEnumerator();
            }
            public ReplicaCandidateEnumerator GetEnumerator() { return this; }
            public bool MoveNext() { return iterator.MoveNext(); }
            public global::System.Collections.Generic.KeyValuePair<int, ReplicaEnemyPort> Current
            {
                get
                {
                    return new global::System.Collections.Generic.KeyValuePair<int, ReplicaEnemyPort>(
                        iterator.Current.Key, new ReplicaEnemyPort(iterator.Current.Value));
                }
            }
        }

        internal bool ReplicaFindEnemy(int id, out ReplicaEnemyPort result)
        {
            global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            result = new ReplicaEnemyPort(state);
            return found;
        }

        internal ReplicaCandidateEnumerator ReplicaCandidates() { return new ReplicaCandidateEnumerator(hostEnemyChildAnimCandidates); }
        internal int ReplicaCandidateCount { get { return hostEnemyChildAnimCandidates.Count; } }
        internal void ReplicaClearCandidates() { hostEnemyChildAnimCandidates.Clear(); }
        internal void ReplicaRegisterCandidate(int id, ReplicaEnemyPort state)
        { hostEnemyChildAnimCandidates[id] = (global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState)state.Identity; }
        internal bool ReplicaIsClient { get { return IsClient; } }
        internal bool ReplicaHosting { get { return hosting; } }
        internal bool ReplicaSessionStarted { get { return sessionStarted; } }
        internal int ReplicaHostFloor { get { return hostFloorCounter; } }
        internal static byte ReplicaProtocolRevision { get { return ProtocolRevision; } }
        internal static global::System.Reflection.MethodInfo ReplicaNativeShadowBuilder { get { return GameActorBlobShadowBuilder; } }
        internal static bool ReplicaSequenceIsNewer(uint incoming, uint previous) { return IsEnemySampleNewer(incoming, previous); }
        internal void ReplicaLog(string message) { LogBoth(message); }
        internal void ReplicaTrackBoss(ReplicaEnemyPort state)
        { TrackClientBossPlayCandidate((global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState)state.Identity); }
        internal void ReplicaTrackAlternateChild(ushort id, string guid) { TrackHostEnemyChildAnimator(id, guid); }
        internal bool ReplicaBroadcast(byte[] packet) { return BroadcastWorldPacket(packet); }
        internal bool ReplicaApplyMeduzi(int id, ReplicaEnemyPort state, global::tk2dSpriteAnimator root, global::tk2dSpriteAnimationClip clip)
        { return ApplyMeduziRootFrame(id, (global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState)state.Identity, root, clip); }

        internal global::System.Collections.Generic.HashSet<int> ReplicaEnemyBodyDiagReported { get { return enemyBodyDiagReported; } }
        internal global::System.Collections.Generic.List<global::EtgMultiplayer.EnemyChildAnimWire.Record> ReplicaEnemyChildAnimBatch { get { return enemyChildAnimBatch; } }
        internal global::EtgMultiplayer.EnemyChildAnimWire.Record ReplicaEnemyChildAnimScratchRecord { get { return enemyChildAnimScratchRecord; } }
        internal global::System.Collections.Generic.Dictionary<int, PendingEnemyChildAnim> ReplicaEnemyChildAnimPending { get { return enemyChildAnimPending; } }
        internal global::System.Collections.Generic.List<int> ReplicaEnemyChildAnimScratch { get { return enemyChildAnimScratch; } }
        internal global::System.Collections.Generic.Dictionary<int, float> ReplicaEnemyChildAnimLogAt { get { return enemyChildAnimLogAt; } }

        internal sealed class PendingEnemyChildAnim
        {
            public uint pathHash;
            public uint clipHash;
            public byte clipIndex;
            public byte frame;
            public byte flags;
            public short x;
            public short y;
            public short z;
            public short rot;
            public short scale;
            public uint seq;
            public uint hostUtcMs;
            public float until;
        }

        private static global::System.Reflection.MethodInfo ResolveBlobShadowBuilder()
        { return global::EtgMultiplayer.ReplicaPlaybackFlow.ResolveBlobShadowBuilder(); }

        private static global::UnityEngine.GameObject BuildReplicaBlobShadow(global::AIActor actor)
        { return global::EtgMultiplayer.ReplicaPlaybackFlow.BuildReplicaBlobShadow(actor); }

        private void RestoreReplicaNativeVisuals(global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState state)
        { replicaPlaybackFlow.RestoreReplicaNativeVisuals(this, new ReplicaEnemyPort(state)); }

        private void ApplyEnemyChildVisibility(int id, global::AIActor actor, global::UnityEngine.Renderer renderer, bool visible)
        { replicaPlaybackFlow.ApplyEnemyChildVisibility(this, id, actor, renderer, visible); }

        private static void ApplyEnemyVisibility(global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState state)
        { global::EtgMultiplayer.ReplicaPlaybackFlow.ApplyEnemyVisibility(new ReplicaEnemyPort(state)); }

        private static global::UnityEngine.Vector3 InterpEntity(global::UnityEngine.Vector3 prev, global::UnityEngine.Vector3 net, float lastPacketTime, float interval)
        { return global::EtgMultiplayer.ReplicaPlaybackFlow.InterpEntity(prev, net, lastPacketTime, interval); }

        private static global::UnityEngine.Vector3 InterpEntityHistory(global::EtgMultiplayer.PositionSampleHistory history, global::UnityEngine.Vector3 prev, global::UnityEngine.Vector3 net, float lastPacketTime, float interval)
        { return global::EtgMultiplayer.ReplicaPlaybackFlow.InterpEntityHistory(history, prev, net, lastPacketTime, interval); }

        private void MeasureReplicaPresentation(global::tk2dBaseSprite spr, global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState st)
        { replicaPlaybackFlow.MeasureReplicaPresentation(spr, new ReplicaEnemyPort(st)); }

        private string DescribeReplicaPresentation()
        { return replicaPlaybackFlow.DescribeReplicaPresentation(); }

        private static bool IsReplicaLoopSectionStartValid(global::tk2dSpriteAnimationClip clip)
        { return global::EtgMultiplayer.ReplicaPlaybackFlow.IsReplicaLoopSectionStartValid(clip); }

        private void ApplyEnemyBodyFrame(int enemyId, global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState st, global::tk2dBaseSprite spr)
        { replicaPlaybackFlow.ApplyEnemyBodyFrame(this, enemyId, new ReplicaEnemyPort(st), spr); }

        private void TrackHostEnemyChild(int id, global::EtgMultiplayer.EtgMultiplayerPlugin.EnemyState state)
        { replicaPlaybackFlow.TrackHostEnemyChild(this, id, new ReplicaEnemyPort(state)); }

        private void TickEnemyChildAnim()
        { replicaPlaybackFlow.TickEnemyChildAnim(this); }

        private void HandleEnemyChildAnim(byte[] data)
        { replicaPlaybackFlow.HandleEnemyChildAnim(this, data); }

        private void ApplyPendingEnemyChildAnim(int id, global::AIActor actor)
        { replicaPlaybackFlow.ApplyPendingEnemyChildAnim(this, id, actor); }

        private void TickPendingEnemyChildAnim(float dt)
        { replicaPlaybackFlow.TickPendingEnemyChildAnim(this, dt); }

        private void ResetEnemyChildAnimState()
        { replicaPlaybackFlow.ResetEnemyChildAnimState(this); }

        private string DescribeEnemyChildAnim()
        { return replicaPlaybackFlow.DescribeEnemyChildAnim(this); }

        private long replicaShadowReflectionOk { get { return replicaPlaybackFlow.replicaShadowReflectionOk; } }
        private long replicaShadowReflectionMissing { get { return replicaPlaybackFlow.replicaShadowReflectionMissing; } }
        private long replicaShadowFallbackOk { get { return replicaPlaybackFlow.replicaShadowFallbackOk; } }
        private long replicaShadowFallbackFailed { get { return replicaPlaybackFlow.replicaShadowFallbackFailed; } }
        private long replicaShadowSkippedNoHasShadow { get { return replicaPlaybackFlow.replicaShadowSkippedNoHasShadow; } }
        private long replicaShadowInnateFlight { get { return replicaPlaybackFlow.replicaShadowInnateFlight; } }
        private long replicaOutlinesRestored { get { return replicaPlaybackFlow.replicaOutlinesRestored; } }
        private long replicaOutlineFailures { get { return replicaPlaybackFlow.replicaOutlineFailures; } }
        private long replicaOutlineExceptions { get { return replicaPlaybackFlow.replicaOutlineExceptions; } }
        private long replicaAnimatorLookups { get { return replicaPlaybackFlow.replicaAnimatorLookups; } }
        private long replicaReinitializes { get { return replicaPlaybackFlow.replicaReinitializes; } set { replicaPlaybackFlow.replicaReinitializes = value; } }
        private long replicaFrameNudges { get { return replicaPlaybackFlow.replicaFrameNudges; } }
        private long replicaAnimatorEnabled { get { return replicaPlaybackFlow.replicaAnimatorEnabled; } }
#endif
    }
}
