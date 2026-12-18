using System;
using System.Collections.Generic;
using UnityEngine;
using ChildAnimationView = EtgMultiplayer.EnemyChildAnimation.ChildAnimationView;
using PendingChildAnimation = EtgMultiplayer.EnemyChildAnimation.PendingChildAnimation;

namespace EtgMultiplayer
{
    // #193：DynamiteGuy 的独立子物体相位镜像（0xC6，主机 → 全体，floor 作用域）。
    //
    //   * 主机：与 0x10 同节拍（10 Hz）在 BroadcastEnemySnap() 尾部读注册 GUID 的
    //     `vfx`（tk2dSpriteAnimator 当前 clip 名 hash + frame + 可见性 + 相对 actor 根的
    //     局部位置）与 `spark`（SimpleSparksDoer.enabled 相位 + 局部位置），上限 MaxRecords
    //     分片、逐实体逐轨道 seq 递增后广播；不改变任何原生动画/AI/伤害链。
    //   * 客机：收到后先 Validate 再逐条应用：vfx 只启用 tk2dSpriteAnimator 并按 clipHash
    //     反查本端同名 clip 手工贴 clip/frame（换 clip 才 Play，同 clip 内环距>2 才限流
    //     SetFrame 并同步播放头，间隔至少 0.2 秒）；spark 只写 SimpleSparksDoer.enabled。
    //     根 0x10 一个字节都不改：本通道是加法型，旧端在三处白名单静默丢弃。
    // 线上布局/量化的真源是 EtgMultiplayerEnemyChildPoseWire；本段只做采样/应用与有界计数。
    internal static class EnemyChildPosePlayback
    {
        internal const float SampleInterval = 0.1f;
        private const int EnemyChildPoseFrameDriftMax = 2;
        private const float EnemyChildPoseNudgeSeconds = 0.2f;

        internal static bool BeginSample(ref float lastSample, ref int queued)
        {
            if (Time.unscaledTime - lastSample < SampleInterval) return false;
            lastSample = Time.unscaledTime;
            queued = 0;
            return true;
        }

        internal static void SampleAnimation(EtgMultiplayerPlugin.EnemyChildWirePort wire,
            EtgMultiplayerPlugin.EnemyChildAnimationState state, ushort id, ChildAnimationView view)
        {
            if (state.enemyChildAnimationQueued >= EnemyChildAnimationWire.MaxRecords)
                FlushEnemyChildAnimationBatch(wire, state);
            state.Engine.QueueEnemyChildAnimationRecord(id, view);
        }

        internal static void FlushEnemyChildAnimationBatch(EtgMultiplayerPlugin.EnemyChildWirePort wire,
            EtgMultiplayerPlugin.EnemyChildAnimationState state)
        {
            int queued = state.enemyChildAnimationQueued;
            state.enemyChildAnimationQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyChildAnimationWire.MaxRecords, queued - start);
                byte[] packet = EnemyChildAnimationWire.Build(WireProtocol.Revision,
                    state.enemyChildAnimationBatch, start, count);
                if (packet == null) break;
                if (!wire.Send(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++)
                    state.Engine.CommitEnemyChildAnimationHost(state.enemyChildAnimationBatch[start + i]);
                wire.AnimationSent(count);
                start += count;
            }
        }

        // 客机：Validate 后逐条应用（seq 逐实体拒乱序；复制体未到先挂 pending，TTL 6s）。
        internal static void HandleEnemyChildAnimation(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildAnimationState state, byte[] data)
        {
            if (!EnemyChildAnimationWire.Validate(data, WireProtocol.Revision))
            {
                host.childAnimationInvalid++;
                return;
            }
            int count = data[EnemyChildAnimationWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemyChildAnimationWire.Record record = state.enemyChildAnimationScratch;
                if (!EnemyChildAnimationWire.ReadRecord(data, i, record))
                {
                    host.childAnimationInvalid++;
                    continue;
                }
                host.childAnimationReceived++;
                long key = ((long)record.id << 32) | record.slot;
                uint lastApplied;
                if (state.enemyChildAnimationAppliedSeq.TryGetValue(key, out lastApplied)
                    && !EtgMultiplayerPlugin.ChildAnimationSampleNewer(record.seq, lastApplied))
                {
                    host.childAnimationStale++;
                    continue;
                }
                AIActor actor = host.ChildPoseEnemyActor(record.id);
                if (actor == null)
                {
                    state.Engine.StorePendingEnemyChildAnimation(record);
                    continue;
                }
                ApplyEnemyChildAnimationRecord(host, state, record.id, actor, record, key);
            }
        }

        // HandleEnemySpawn 的同一节点：复制体到达后先补应用挂起的子相位，再清 pending。
        internal static void ApplyPendingEnemyChildAnimation(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildAnimationState state, int id, AIActor actor)
        {
            PendingChildAnimation pending;
            if (!state.enemyChildAnimationPending.TryGetValue(id, out pending) || pending == null) return;
            state.enemyChildAnimationPending.Remove(id);
            if (Time.unscaledTime > pending.expiresAt) { host.childAnimationDrops++; return; }
            long key = ((long)pending.record.id << 32) | pending.record.slot;
            uint lastApplied;
            if (state.enemyChildAnimationAppliedSeq.TryGetValue(key, out lastApplied)
                && !EtgMultiplayerPlugin.ChildAnimationSampleNewer(pending.record.seq, lastApplied))
            {
                host.childAnimationStale++;
                return;
            }
            ApplyEnemyChildAnimationRecord(host, state, id, actor, pending.record, key);
        }

        private static void ApplyEnemyChildAnimationRecord(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildAnimationState state,
            int id, AIActor actor,
            EnemyChildAnimationWire.Record record, long key)
        {
            ChildAnimationView view;
            if (!state.Engine.BindEnemyChildAnimationView(id, actor, out view, ref host.childAnimationMissing))
            {
                host.childAnimationMissing++;
                return;
            }
            bool clipResolved = state.Engine.ApplyEnemyChildAnimation(view, record, ref host.childAnimationClipResolved,
                ref host.childAnimationClipUnresolved, ref host.childAnimationAnimatorEnabled);
            state.enemyChildAnimationAppliedSeq[key] = record.seq;
            EtgMultiplayerPlugin.AppliedChildAnimation applied = new EtgMultiplayerPlugin.AppliedChildAnimation();
            applied.id = record.id;
            applied.slot = record.slot;
            applied.flags = record.flags;
            applied.clipName = EnemyChildAnimationWire.ReadName(record);
            // 收到值，不是动画器在阈值/限流之后的实时播放帧。
            applied.frame = record.frame;
            applied.x = record.x;
            applied.y = record.y;
            applied.rotZ = record.rotZ;
            applied.scaleX = record.scaleX;
            applied.scaleY = record.scaleY;
            applied.seq = record.seq;
            applied.wall = Time.unscaledTime;
            applied.clipResolved = clipResolved;
            state.enemyChildAnimationApplied[key] = applied;
            host.childAnimationApplied++;
        }

        // 实体退场/复用后视图与已应用表就没有意义了：只在表显著大于当前敌人数时扫一次。
        internal static void PruneEnemyChildAnimationViews(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildAnimationState state)
        {
            if (state.enemyChildAnimationViews.Count > host.ChildPoseEnemyCount + 16)
            {
                state.enemyChildAnimationScratchIds.Clear();
                foreach (KeyValuePair<int, ChildAnimationView> kv in state.enemyChildAnimationViews)
                    if (!host.HasChildPoseEnemy(kv.Key))
                        state.enemyChildAnimationScratchIds.Add(kv.Key);
                for (int i = 0; i < state.enemyChildAnimationScratchIds.Count; i++)
                    state.enemyChildAnimationViews.Remove(state.enemyChildAnimationScratchIds[i]);
                state.enemyChildAnimationScratchIds.Clear();
            }
            if (state.enemyChildAnimationApplied.Count > host.ChildPoseEnemyCount * 2 + 16)
            {
                state.enemyChildAnimationScratchKeys.Clear();
                foreach (KeyValuePair<long, EtgMultiplayerPlugin.AppliedChildAnimation> kv
                    in state.enemyChildAnimationApplied)
                {
                    int id = (int)(kv.Key >> 32);
                    if (!host.HasChildPoseEnemy(id))
                        state.enemyChildAnimationScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < state.enemyChildAnimationScratchKeys.Count; i++)
                    state.enemyChildAnimationApplied.Remove(state.enemyChildAnimationScratchKeys[i]);
                state.enemyChildAnimationScratchKeys.Clear();
            }
            if (state.enemyChildAnimationPending.Count > 0)
            {
                state.enemyChildAnimationScratchIds.Clear();
                foreach (KeyValuePair<int, PendingChildAnimation> kv
                    in state.enemyChildAnimationPending)
                    if (Time.unscaledTime > kv.Value.expiresAt)
                        state.enemyChildAnimationScratchIds.Add(kv.Key);
                for (int i = 0; i < state.enemyChildAnimationScratchIds.Count; i++)
                {
                    state.enemyChildAnimationPending.Remove(state.enemyChildAnimationScratchIds[i]);
                    host.childAnimationDrops++;
                }
                state.enemyChildAnimationScratchIds.Clear();
            }
        }

        internal static void SamplePose(EtgMultiplayerPlugin.EnemyChildWirePort wire,
            EtgMultiplayerPlugin.EnemyChildPoseState state, ushort id, EtgMultiplayerPlugin.ChildPoseView view)
        {
            QueueEnemyChildPoseRecord(wire, state, id, EnemyChildPoseWire.VfxPath, view);
            if (view.sparkDoer != null)
                QueueEnemyChildPoseRecord(wire, state, id, EnemyChildPoseWire.SparkPath, view);
        }

        private static EnemyChildPoseWire.Record GetEnemyChildPoseRecord(EtgMultiplayerPlugin.EnemyChildPoseState state, int index)
        {
            while (state.enemyChildPoseBatch.Count <= index) state.enemyChildPoseBatch.Add(new EnemyChildPoseWire.Record());
            return state.enemyChildPoseBatch[index];
        }

        private static void QueueEnemyChildPoseRecord(EtgMultiplayerPlugin.EnemyChildWirePort wire,
            EtgMultiplayerPlugin.EnemyChildPoseState state,
            ushort id, string childName, EtgMultiplayerPlugin.ChildPoseView view)
        {
            if (state.enemyChildPoseQueued >= EnemyChildPoseWire.MaxRecords) FlushEnemyChildPoseBatch(wire, state);
            EnemyChildPoseWire.Record record = GetEnemyChildPoseRecord(state, state.enemyChildPoseQueued);
            record.id = id;
            record.childHash = EnemyChildPoseWire.HashText(childName);
            record.flags = 0;
            if (childName == EnemyChildPoseWire.VfxPath)
            {
                Transform child = view.vfx;
                tk2dSpriteAnimator animator = view.vfxAnimator;
                tk2dSpriteAnimationClip clip = animator == null ? null : animator.CurrentClip;
                bool clipPresent = EtgMultiplayerPlugin.ChildAnimationLoopValid(clip) && clip.name != null;
                int frame = 0;
                if (clipPresent) frame = Mathf.Clamp(animator.CurrentFrame, 0, clip.frames.Length - 1);
                bool visible = false;
                try
                {
                    visible = view.vfxSprite != null && view.vfxSprite.renderer != null
                        && view.vfxSprite.renderer.enabled && view.vfxSprite.gameObject.activeInHierarchy;
                }
                catch (Exception) { visible = false; }
                record.flags = (byte)((visible ? EnemyChildPoseWire.FlagVisible : 0)
                    | (animator != null && animator.enabled ? EnemyChildPoseWire.FlagEnabled : 0));
                record.clipHash = clipPresent ? EnemyChildPoseWire.HashText(clip.name) : 0u;
                record.frame = (ushort)frame;
                // 主机当前的**实际**播放速率（冻结/奶酪等会把快照里的原生 `FpsScale` 乘进去，
                // 见 `decompiled/AIAnimator.cs:284-289`）。不带它，客机只会按 clip 自带 fps 走，
                // 被冻住的敌人子特效在客机上照常全速播。
                record.clipFps = clipPresent && animator != null ? animator.ClipFps : 0f;
                if (child != null) FillEnemyChildPoseTransform(record, child);
                else { record.x = 0; record.y = 0; }
                record.seq = view.vfxSeq + 1u;
            }
            else
            {
                Transform child = view.spark;
                MonoBehaviour doer = view.sparkDoer;
                bool enabled = doer != null && doer.enabled;
                record.flags = (byte)((enabled ? EnemyChildPoseWire.FlagVisible : 0)
                    | (enabled ? EnemyChildPoseWire.FlagEnabled : 0));
                record.clipHash = 0u;
                record.frame = 0;
                record.clipFps = 0f;
                if (child != null) FillEnemyChildPoseTransform(record, child);
                else { record.x = 0; record.y = 0; }
                record.seq = view.sparkSeq + 1u;
            }
            state.enemyChildPoseQueued++;
        }

        private static void FillEnemyChildPoseTransform(EnemyChildPoseWire.Record record, Transform child)
        {
            Vector3 localPosition = child.localPosition;
            record.x = EnemyChildPoseWire.QuantizePosition(localPosition.x);
            record.y = EnemyChildPoseWire.QuantizePosition(localPosition.y);
        }

        internal static void FlushEnemyChildPoseBatch(EtgMultiplayerPlugin.EnemyChildWirePort wire,
            EtgMultiplayerPlugin.EnemyChildPoseState state)
        {
            int queued = state.enemyChildPoseQueued;
            state.enemyChildPoseQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyChildPoseWire.MaxRecords, queued - start);
                byte[] packet = EnemyChildPoseWire.Build(WireProtocol.Revision, state.enemyChildPoseBatch, start, count);
                if (packet == null) break;
                if (!wire.Send(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++) CommitEnemyChildPoseHost(state, state.enemyChildPoseBatch[start + i]);
                wire.PoseSent(count);
                start += count;
            }
        }

        private static void CommitEnemyChildPoseHost(EtgMultiplayerPlugin.EnemyChildPoseState state, EnemyChildPoseWire.Record record)
        {
            EtgMultiplayerPlugin.ChildPoseView view;
            if (!state.enemyChildPoseViews.TryGetValue(record.id, out view) || view == null) return;
            if (record.childHash == EnemyChildPoseWire.HashText(EnemyChildPoseWire.VfxPath)) view.vfxSeq = record.seq;
            else view.sparkSeq = record.seq;
        }

        // 客机：Validate 后逐条应用（seq 逐实体逐轨道拒乱序；复制体未到就丢弃，下一拍重发补回）。
        internal static void HandleEnemyChildPose(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildPoseState state, byte[] data)
        {
            if (!EnemyChildPoseWire.Validate(data, WireProtocol.Revision))
            {
                host.childPoseInvalid++;
                return;
            }
            int count = data[EnemyChildPoseWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemyChildPoseWire.Record record = state.enemyChildPoseScratch;
                if (!EnemyChildPoseWire.ReadRecord(data, i, record))
                {
                    host.childPoseInvalid++;
                    continue;
                }
                host.childPoseReceived++;
                long key = ((long)record.id << 32) | record.childHash;
                uint lastApplied;
                if (state.enemyChildPoseAppliedSeq.TryGetValue(key, out lastApplied)
                    && !EtgMultiplayerPlugin.ChildAnimationSampleNewer(record.seq, lastApplied))
                {
                    host.childPoseStale++;
                    continue;
                }
                AIActor actor = host.ChildPoseEnemyActor(record.id);
                if (actor == null)
                {
                    host.childPoseDrops++;
                    continue;
                }
                EtgMultiplayerPlugin.ChildPoseView view;
                if (!host.BindEnemyChildPoseView(record.id, actor, out view))
                {
                    host.childPoseMissing++;
                    continue;
                }
                bool clipResolved = ApplyEnemyChildPose(host, state, view, record);
                state.enemyChildPoseAppliedSeq[key] = record.seq;
                EtgMultiplayerPlugin.AppliedChildPose applied = new EtgMultiplayerPlugin.AppliedChildPose();
                applied.id = record.id;
                applied.childHash = record.childHash;
                applied.clipHash = record.clipHash;
                // 收到值；实际播放头仍受本通道原来的阈值/限流约束。
                applied.frame = record.frame;
                applied.x = record.x;
                applied.y = record.y;
                applied.flags = record.flags;
                applied.seq = record.seq;
                applied.wall = Time.unscaledTime;
                applied.clipResolved = clipResolved;
                state.enemyChildPoseApplied[key] = applied;
                host.childPoseApplied++;
            }
        }

        private static bool ApplyEnemyChildPose(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildPoseState state,
            EtgMultiplayerPlugin.ChildPoseView view, EnemyChildPoseWire.Record record)
        {
            bool clipResolved = false;
            if (record.childHash == EnemyChildPoseWire.HashText(EnemyChildPoseWire.VfxPath))
            {
                tk2dSpriteAnimator animator = view.vfxAnimator;
                bool enabled = (record.flags & EnemyChildPoseWire.FlagEnabled) != 0;
                bool visible = (record.flags & EnemyChildPoseWire.FlagVisible) != 0;
                Renderer renderer = view.vfxSprite != null ? view.vfxSprite.renderer : null;
                tk2dSpriteAnimationClip clip = animator != null && record.clipHash != 0u
                    ? FindEnemyChildPoseClip(animator, record.clipHash) : null;
                bool playable = animator != null && EnemyChildAnimation.PrepareEnemyChildReplicaAnimator(animator, clip);
                bool enableChanged = false;
                if (animator != null && animator.enabled != enabled)
                {
                    try
                    {
                        animator.enabled = enabled;
                        enableChanged = true;
                        if (enabled) host.childAnimatorEnabled++;
                    }
                    catch (Exception) { }
                }
                if (record.clipHash != 0u && animator != null)
                {
                    if (!playable)
                    {
                        host.childClipUnresolved++;
                    }
                    else
                    {
                        host.childClipResolved++;
                        clipResolved = true;
                        int frame = Mathf.Clamp((int)record.frame, 0, clip.frames.Length - 1);
                        try
                        {
                            // 播放速率跟主机走（0 = 老发送端没带，保持 clip 自带的 fps）。
                            // 换 clip 时必须是**同一句 `Play` 的第三参**：`Play(clip, 秒, 0f)`
                            // 会无条件把 `clipFps` 写成 `clip.fps`（decompiled/tk2dSpriteAnimator.cs:625），
                            // 先赋值再 Play 等于被清掉。
                            bool fpsKnown = record.clipFps > 0f;
                            if (animator.CurrentClip != clip)
                            {
                                float effectiveFps = fpsKnown ? record.clipFps : clip.fps;
                                float startTime = (effectiveFps > 0f && frame > 0)
                                    ? Mathf.Min(frame / effectiveFps, (clip.frames.Length - 0.01f) / effectiveFps)
                                    : 0f;
                                animator.Play(clip, startTime, fpsKnown ? record.clipFps : 0f, !enabled);
                                if (EnemyChildAnimation.ShouldCorrectShortChildLoop(frame, frame, clip, true))
                                    EnemyChildAnimation.AlignShortChildLoopFrame(animator, view.vfxSprite, clip, frame);
                            }
                            else
                            {
                                if (fpsKnown && animator.ClipFps != record.clipFps)
                                    animator.ClipFps = record.clipFps;
                                int currentFrame = EnemyChildPlayback.ReadFrame(animator);
                                bool waking = visible && renderer != null && !renderer.enabled;
                                // Parent visibility can keep a wire-visible vfx hidden across many samples.
                                if (waking) waking = host.ChildPoseParentVisible(record.id, view.actor);
                                bool stopped = enabled && visible && !animator.Playing;
                                bool resuming = EnemyChildAnimation.ShouldResumeShortChildLoop(animator, clip, enabled && visible);
                                bool shortCorrection = EnemyChildAnimation.ShouldCorrectShortChildLoop(currentFrame, frame, clip,
                                    enableChanged || waking || stopped || resuming);
                                if (enableChanged || shortCorrection || EnemyChildPlayback.Drift(currentFrame, frame, clip)
                                    > EnemyChildPoseFrameDriftMax)
                                {
                                    long key = ((long)record.id << 32) | record.childHash;
                                    float lastNudge;
                                    if (enableChanged || (shortCorrection && (waking || resuming))
                                        || !state.enemyChildPoseNudgeAt.TryGetValue(key, out lastNudge)
                                        || Time.unscaledTime - lastNudge >= EnemyChildPoseNudgeSeconds)
                                    {
                                        state.enemyChildPoseNudgeAt[key] = Time.unscaledTime;
                                        if (shortCorrection)
                                        {
                                            if (stopped) animator.Play(clip, 0f, fpsKnown ? record.clipFps : 0f, true);
                                            EnemyChildAnimation.AlignShortChildLoopFrame(animator, view.vfxSprite, clip, frame);
                                        }
                                        else
                                        {
                                            animator.clipTime = frame;
                                            animator.SetFrame(frame, false);
                                        }
                                    }
                                }
                            }
                            if (EnemyChildAnimation.ShouldResumeShortChildLoop(animator, clip, enabled && visible)) animator.Resume();
                        }
                        catch (Exception) { host.childClipUnresolved++; }
                    }
                }
                if (renderer != null) host.SetChildPoseVisibility(record.id, view.actor, renderer, visible);
                ApplyEnemyChildPoseTransform(view.vfx, record);
            }
            else
            {
                MonoBehaviour doer = view.sparkDoer;
                bool enabled = (record.flags & EnemyChildPoseWire.FlagEnabled) != 0;
                if (doer != null)
                {
                    try
                    {
                        if (doer.enabled != enabled)
                        {
                            doer.enabled = enabled;
                            host.childSparkToggles++;
                        }
                    }
                    catch (Exception) { }
                }
                ApplyEnemyChildPoseTransform(view.spark, record);
            }
            return clipResolved;
        }

        private static tk2dSpriteAnimationClip FindEnemyChildPoseClip(tk2dSpriteAnimator animator, uint clipHash)
        {
            if (animator == null || animator.Library == null || animator.Library.clips == null) return null;
            tk2dSpriteAnimationClip[] clips = animator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null || clips[i].name == null) continue;
                if (EnemyChildPoseWire.HashText(clips[i].name) == clipHash) return clips[i];
            }
            return null;
        }

        private static void ApplyEnemyChildPoseTransform(Transform child, EnemyChildPoseWire.Record record)
        {
            if (child == null) return;
            Vector3 localPosition = child.localPosition;
            localPosition.x = EnemyChildPoseWire.DequantizePosition(record.x);
            localPosition.y = EnemyChildPoseWire.DequantizePosition(record.y);
            child.localPosition = localPosition;
        }

        // 实体退场/复用后视图与已应用表就没有意义了：只在表显著大于当前敌人数时扫一次。
        internal static void PruneEnemyChildPoseViews(EtgMultiplayerPlugin host,
            EtgMultiplayerPlugin.EnemyChildPoseState state)
        {
            if (state.enemyChildPoseViews.Count > host.ChildPoseEnemyCount + 16)
            {
                state.enemyChildPoseScratchIds.Clear();
                foreach (KeyValuePair<int, EtgMultiplayerPlugin.ChildPoseView> kv in state.enemyChildPoseViews)
                    if (!host.HasChildPoseEnemy(kv.Key)) state.enemyChildPoseScratchIds.Add(kv.Key);
                for (int i = 0; i < state.enemyChildPoseScratchIds.Count; i++)
                    state.enemyChildPoseViews.Remove(state.enemyChildPoseScratchIds[i]);
                state.enemyChildPoseScratchIds.Clear();
            }
            if (state.enemyChildPoseApplied.Count > host.ChildPoseEnemyCount * 2 + 16)
            {
                state.enemyChildPoseScratchKeys.Clear();
                foreach (KeyValuePair<long, EtgMultiplayerPlugin.AppliedChildPose> kv in state.enemyChildPoseApplied)
                {
                    int id = (int)(kv.Key >> 32);
                    if (!host.HasChildPoseEnemy(id)) state.enemyChildPoseScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < state.enemyChildPoseScratchKeys.Count; i++)
                    state.enemyChildPoseApplied.Remove(state.enemyChildPoseScratchKeys[i]);
                state.enemyChildPoseScratchKeys.Clear();
            }
        }

        // ClearEnemies() 的同一节点：清掉对已不存在的实体持有的子相位状态。
        internal static void ClearEnemyChildPoseState(EtgMultiplayerPlugin.EnemyChildPoseState state)
        {
            state.enemyChildPoseViews.Clear();
            state.enemyChildPoseApplied.Clear();
            state.enemyChildPoseAppliedSeq.Clear();
            state.enemyChildPoseNudgeAt.Clear();
        }
    }
}
