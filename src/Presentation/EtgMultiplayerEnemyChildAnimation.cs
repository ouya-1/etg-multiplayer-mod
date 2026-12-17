using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // #196：CoalGuy 的独立子物体相位镜像（0x1D，主机 → 全体，floor 作用域）。
    //
    //   * 主机：与 0x10 同节拍（10 Hz）读注册 GUID 的 `CoalGuyController.eyes`
    //     （tk2dSpriteAnimator 当前 clip 名 + frame + 可见性 + 相对 actor 根的局部
    //     position/rotation/scale），上限 MaxRecords 分片、逐实体 seq 递增后广播；
    //     不改变任何原生动画/AI/伤害链。
    //   * 客机：收到后先 Validate 再逐条应用：只启用 eyes 的 tk2dSpriteAnimator 并按
    //     clip 名反查本端同名 clip 手工贴 clip/frame（换 clip 才 Play，同 clip 内漂移>2 才
    //     限流 SetFrame，阈值 2 来自票面）；SetActive 可见性；poseValid 时写回
    //     localPosition/localRotation/localScale。根 0x10 一个字节都不改。
    // 线上布局/字段的真源是 EtgMultiplayerEnemyChildAnimationWire；本段只做采样/应用与有界计数。
    public partial class EtgMultiplayerPlugin
    {
        private const float EnemyChildAnimationSampleInterval = 0.1f;
        private const int EnemyChildAnimationFrameDriftMax = 2;
        private const float EnemyChildAnimationNudgeSeconds = 0.2f;
        private const int EnemyChildAnimationMaxViews = 256;
        private const float EnemyChildAnimationLogSeconds = 10f;
        private const int EnemyChildAnimationLogCap = 24;
        private const float EnemyChildAnimationPendingTtl = 6f;
        // 与同族 0xD2 的 `EnemyChildPendingMax` 同口径：TTL 之外还得有容量拒绝，
        // 否则「复制体一直不来」时每个新 id 都能占一条待重放记录。
        private const int EnemyChildAnimationPendingMax = 256;

        private sealed class ChildAnimationView
        {
            public AIActor actor;
            public tk2dSpriteAnimator eyes;
            public tk2dBaseSprite eyesSprite;
            public uint seq;
        }

        private sealed class PendingChildAnimation
        {
            public EnemyChildAnimationWire.Record record;
            public float expiresAt;
        }

        // 客机最后应用值：driver 通过反射读 `enemyChildAnimationApplied` 作为新通道应用证据。
        public sealed class AppliedChildAnimation
        {
            public ushort id;
            public byte slot;
            public byte flags;
            public string clipName;
            public ushort frame;
            public float x;
            public float y;
            public float rotZ;
            public float scaleX;
            public float scaleY;
            public uint seq;
            public float wall;
            public bool clipResolved;
        }

        private sealed class EnemyChildAnimationState
        {
            internal readonly Dictionary<int, ChildAnimationView> enemyChildAnimationViews = new Dictionary<int, ChildAnimationView>();
            internal readonly Dictionary<long, AppliedChildAnimation> enemyChildAnimationApplied = new Dictionary<long, AppliedChildAnimation>();
            internal readonly Dictionary<long, uint> enemyChildAnimationAppliedSeq = new Dictionary<long, uint>();
            internal readonly Dictionary<long, float> enemyChildAnimationNudgeAt = new Dictionary<long, float>();
            internal readonly Dictionary<int, PendingChildAnimation> enemyChildAnimationPending = new Dictionary<int, PendingChildAnimation>();
            internal readonly List<EnemyChildAnimationWire.Record> enemyChildAnimationBatch = new List<EnemyChildAnimationWire.Record>();
            internal readonly EnemyChildAnimationWire.Record enemyChildAnimationScratch = new EnemyChildAnimationWire.Record();
            internal readonly List<int> enemyChildAnimationScratchIds = new List<int>();
            internal readonly List<long> enemyChildAnimationScratchKeys = new List<long>();
            internal float enemyChildAnimationLastSample;
            internal float enemyChildAnimationLogTimer;
            internal int enemyChildAnimationQueued;
            internal long childAnimationPendingOverflow;
            internal long childAnimationLogLines;
        }

        private readonly EnemyChildAnimationState childAnimationState = new EnemyChildAnimationState();
        private long childAnimationSent, childAnimationReceived, childAnimationDrops, childAnimationStale;
        private long childAnimationInvalid, childAnimationMissing, childAnimationApplied;
        private long childAnimationClipResolved, childAnimationClipUnresolved, childAnimationAnimatorEnabled;

        private static Transform FindEnemyChildAnimationChild(Transform rootTransform, string path)
        {
            if (rootTransform == null || String.IsNullOrEmpty(path)) return null;
            Transform direct = null;
            try { direct = rootTransform.Find(path); } catch (Exception) { direct = null; }
            if (direct != null) return direct;
            try
            {
                Transform[] all = rootTransform.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                    if (all[i] != null
                        && String.Equals(all[i].name, path, StringComparison.Ordinal)) return all[i];
            }
            catch (Exception) { }
            return null;
        }

        // eyes 绑定的唯一来源是 `CoalGuyController.eyes`（票面唯一具名子物体控制器）；
        // 副本组件被冻结但字段引用仍有效。缺失时退到按名找子物体，绝不退化成根动画器。
        private bool BindEnemyChildAnimationView(int id, AIActor actor, out ChildAnimationView view)
        {
            view = null;
            if (actor == null) return false;
            ChildAnimationView cached;
            if (childAnimationState.enemyChildAnimationViews.TryGetValue(id, out cached) && cached != null
                && ReferenceEquals(cached.actor, actor) && cached.eyes != null)
            {
                view = cached;
                return true;
            }
            tk2dSpriteAnimator eyes = null;
            try
            {
                CoalGuyController controller = actor.GetComponent<CoalGuyController>();
                if (controller != null) eyes = controller.eyes;
            }
            catch (Exception) { eyes = null; }
            if (eyes == null)
            {
                Transform fallback = FindEnemyChildAnimationChild(actor.transform,
                    EnemyChildAnimationWire.EyesPath);
                if (fallback != null)
                {
                    try { eyes = fallback.GetComponent<tk2dSpriteAnimator>(); }
                    catch (Exception) { eyes = null; }
                }
            }
            if (eyes == null)
            {
                childAnimationMissing++;
                return false;
            }
            ChildAnimationView fresh = new ChildAnimationView();
            fresh.actor = actor;
            fresh.eyes = eyes;
            try { fresh.eyesSprite = eyes.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { fresh.eyesSprite = null; }
            if (fresh.eyesSprite == null) fresh.eyesSprite = eyes.sprite;
            if (childAnimationState.enemyChildAnimationViews.Count < EnemyChildAnimationMaxViews) childAnimationState.enemyChildAnimationViews[id] = fresh;
            view = fresh;
            return true;
        }

        private EnemyChildAnimationWire.Record GetEnemyChildAnimationRecord(int index)
        {
            while (childAnimationState.enemyChildAnimationBatch.Count <= index)
                childAnimationState.enemyChildAnimationBatch.Add(new EnemyChildAnimationWire.Record());
            return childAnimationState.enemyChildAnimationBatch[index];
        }

        // 主机：与 0x10 同节拍，对 alive 里每个注册实体发一条 eyes 记录。
        private void BroadcastEnemyChildAnimation(Dictionary<int, EnemyState> alive)
        {
            childAnimationState.enemyChildAnimationLogTimer += Time.unscaledDeltaTime;
            if (childAnimationState.enemyChildAnimationLogTimer >= EnemyChildAnimationLogSeconds)
            {
                childAnimationState.enemyChildAnimationLogTimer = 0f;
                LogEnemyChildAnimation();
            }
            if (!sessionStarted || alive == null || alive.Count == 0) return;
            if (Time.unscaledTime - childAnimationState.enemyChildAnimationLastSample
                < EnemyChildAnimationSampleInterval) return;
            childAnimationState.enemyChildAnimationLastSample = Time.unscaledTime;
            childAnimationState.enemyChildAnimationQueued = 0;
            foreach (KeyValuePair<int, EnemyState> entry in alive)
            {
                EnemyState state = entry.Value;
                if (state == null || state.actor == null) continue;
                if (!EnemyChildAnimationWire.IsRegisteredGuid(state.guid)) continue;
                if (state.floor != hostFloorCounter) continue;
                ChildAnimationView view;
                if (!BindEnemyChildAnimationView(entry.Key, state.actor, out view)) continue;
                QueueEnemyChildAnimationRecord((ushort)entry.Key, view);
            }
            FlushEnemyChildAnimationBatch();
        }

        private void QueueEnemyChildAnimationRecord(ushort id, ChildAnimationView view)
        {
            if (childAnimationState.enemyChildAnimationQueued >= EnemyChildAnimationWire.MaxRecords)
                FlushEnemyChildAnimationBatch();
            EnemyChildAnimationWire.Record record = GetEnemyChildAnimationRecord(childAnimationState.enemyChildAnimationQueued);
            record.id = id;
            record.slot = EnemyChildAnimationWire.SlotEyes;
            record.flags = 0;
            tk2dSpriteAnimator animator = view.eyes;
            tk2dSpriteAnimationClip clip = null;
            try { clip = animator == null ? null : animator.CurrentClip; }
            catch (Exception) { clip = null; }
            bool clipPresent = IsReplicaLoopSectionStartValid(clip) && clip.name != null;
            int frame = 0;
            if (clipPresent)
            {
                try { frame = Mathf.Clamp(animator.CurrentFrame, 0, clip.frames.Length - 1); }
                catch (Exception) { frame = 0; }
            }
            bool visible = false;
            try
            {
                visible = animator != null && animator.gameObject != null
                    && animator.gameObject.activeInHierarchy
                    && view.eyesSprite != null && view.eyesSprite.renderer != null
                    && view.eyesSprite.renderer.enabled;
            }
            catch (Exception) { visible = false; }
            record.flags = (byte)((visible ? EnemyChildAnimationWire.FlagVisible : 0)
                | (clipPresent ? EnemyChildAnimationWire.FlagClipPresent : 0));
            if (!EnemyChildAnimationWire.WriteName(record, clipPresent ? clip.name : null))
            {
                record.flags = (byte)(record.flags & ~EnemyChildAnimationWire.FlagClipPresent);
                record.nameLength = 0;
                Array.Clear(record.name, 0, record.name.Length);
            }
            bool poseValid = animator != null && animator.transform != null;
            if (poseValid)
            {
                Transform eyesTransform = animator.transform;
                Vector3 localPosition = eyesTransform.localPosition;
                Vector3 localEuler = eyesTransform.localEulerAngles;
                Vector3 localScale = eyesTransform.localScale;
                record.flags = (byte)(record.flags | EnemyChildAnimationWire.FlagPoseValid);
                record.x = localPosition.x;
                record.y = localPosition.y;
                record.rotZ = localEuler.z;
                record.scaleX = localScale.x;
                record.scaleY = localScale.y;
            }
            record.frame = (ushort)(clipPresent ? frame : 0);
            record.seq = view.seq + 1u;
            childAnimationState.enemyChildAnimationQueued++;
        }

        private void FlushEnemyChildAnimationBatch()
        {
            int queued = childAnimationState.enemyChildAnimationQueued;
            childAnimationState.enemyChildAnimationQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyChildAnimationWire.MaxRecords, queued - start);
                byte[] packet = EnemyChildAnimationWire.Build(ProtocolRevision,
                    childAnimationState.enemyChildAnimationBatch, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++)
                    CommitEnemyChildAnimationHost(childAnimationState.enemyChildAnimationBatch[start + i]);
                childAnimationSent += count;
                start += count;
            }
        }

        private void CommitEnemyChildAnimationHost(EnemyChildAnimationWire.Record record)
        {
            ChildAnimationView view;
            if (!childAnimationState.enemyChildAnimationViews.TryGetValue(record.id, out view) || view == null) return;
            if (record.slot == EnemyChildAnimationWire.SlotEyes) view.seq = record.seq;
        }

        // 客机：Validate 后逐条应用（seq 逐实体拒乱序；复制体未到先挂 pending，TTL 6s）。
        private void HandleEnemyChildAnimation(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyChildAnimationWire.Validate(data, ProtocolRevision))
            {
                childAnimationInvalid++;
                return;
            }
            int count = data[EnemyChildAnimationWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemyChildAnimationWire.Record record = childAnimationState.enemyChildAnimationScratch;
                if (!EnemyChildAnimationWire.ReadRecord(data, i, record))
                {
                    childAnimationInvalid++;
                    continue;
                }
                childAnimationReceived++;
                long key = ((long)record.id << 32) | record.slot;
                uint lastApplied;
                if (childAnimationState.enemyChildAnimationAppliedSeq.TryGetValue(key, out lastApplied)
                    && !IsEnemySampleNewer(record.seq, lastApplied))
                {
                    childAnimationStale++;
                    continue;
                }
                EnemyState state;
                if (!enemyStates.TryGetValue(record.id, out state)
                    || state == null || state.actor == null)
                {
                    StorePendingEnemyChildAnimation(record);
                    continue;
                }
                ApplyEnemyChildAnimationRecord(record.id, state.actor, record, key);
            }
        }

        private void StorePendingEnemyChildAnimation(EnemyChildAnimationWire.Record record)
        {
            if (record == null) return;
            PendingChildAnimation existing;
            bool known = childAnimationState.enemyChildAnimationPending.TryGetValue(record.id, out existing);
            if (known && !IsEnemySampleNewer(record.seq, existing.record.seq)) return;
            // 刷新已知 id 不增长表；只有新 id 会占位，所以上限只拦新 id（与 0xD2 同口径）。
            if (!known && childAnimationState.enemyChildAnimationPending.Count >= EnemyChildAnimationPendingMax)
            {
                childAnimationState.childAnimationPendingOverflow++;
                return;
            }
            PendingChildAnimation pending = new PendingChildAnimation();
            pending.record = new EnemyChildAnimationWire.Record();
            pending.record.id = record.id;
            pending.record.slot = record.slot;
            pending.record.flags = record.flags;
            pending.record.nameLength = record.nameLength;
            Array.Copy(record.name, pending.record.name, record.name.Length);
            pending.record.x = record.x;
            pending.record.y = record.y;
            pending.record.rotZ = record.rotZ;
            pending.record.scaleX = record.scaleX;
            pending.record.scaleY = record.scaleY;
            pending.record.frame = record.frame;
            pending.record.seq = record.seq;
            pending.expiresAt = Time.unscaledTime + EnemyChildAnimationPendingTtl;
            childAnimationState.enemyChildAnimationPending[record.id] = pending;
        }

        // HandleEnemySpawn 的同一节点：复制体到达后先补应用挂起的子相位，再清 pending。
        private void ApplyPendingEnemyChildAnimation(int id, AIActor actor)
        {
            if (hosting || actor == null) return;
            PendingChildAnimation pending;
            if (!childAnimationState.enemyChildAnimationPending.TryGetValue(id, out pending) || pending == null) return;
            childAnimationState.enemyChildAnimationPending.Remove(id);
            if (Time.unscaledTime > pending.expiresAt) { childAnimationDrops++; return; }
            long key = ((long)pending.record.id << 32) | pending.record.slot;
            uint lastApplied;
            if (childAnimationState.enemyChildAnimationAppliedSeq.TryGetValue(key, out lastApplied)
                && !IsEnemySampleNewer(pending.record.seq, lastApplied))
            {
                childAnimationStale++;
                return;
            }
            ApplyEnemyChildAnimationRecord(id, actor, pending.record, key);
        }

        private void ApplyEnemyChildAnimationRecord(int id, AIActor actor,
            EnemyChildAnimationWire.Record record, long key)
        {
            ChildAnimationView view;
            if (!BindEnemyChildAnimationView(id, actor, out view))
            {
                childAnimationMissing++;
                return;
            }
            bool clipResolved = ApplyEnemyChildAnimation(view, record);
            childAnimationState.enemyChildAnimationAppliedSeq[key] = record.seq;
            AppliedChildAnimation applied = new AppliedChildAnimation();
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
            childAnimationState.enemyChildAnimationApplied[key] = applied;
            childAnimationApplied++;
        }

        private static bool PrepareEnemyChildReplicaAnimator(tk2dSpriteAnimator animator,
            tk2dSpriteAnimationClip clip)
        {
            // The wire owns playback. Native Start must not start an unchecked default clip.
            animator.playAutomatically = false;
            bool playable = IsReplicaLoopSectionStartValid(clip);
            if (animator.Playing && (!playable || !IsReplicaLoopSectionStartValid(animator.CurrentClip)))
            {
                // Keep the last sprite, but let the next valid sample re-prime even the same clip.
                animator.Stop();
                animator.ForceClearCurrentClip();
            }
            return playable;
        }

        private static bool ShouldCorrectShortChildLoop(int currentFrame, int hostFrame,
            tk2dSpriteAnimationClip clip, bool waking)
        {
            // The shortest circular distance in any 2–5 frame Loop never exceeds two.
            return clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Loop
                && clip.frames.Length >= 2 && clip.frames.Length <= 5
                && (waking || currentFrame != hostFrame);
        }

        private static bool ShouldResumeShortChildLoop(tk2dSpriteAnimator animator,
            tk2dSpriteAnimationClip clip, bool shouldPlay)
        {
            return shouldPlay && animator.Playing && animator.Paused && !tk2dSpriteAnimator.g_Paused
                && ShouldCorrectShortChildLoop(0, 0, clip, true);
        }

        private static void AlignShortChildLoopFrame(tk2dSpriteAnimator animator, tk2dBaseSprite sprite,
            tk2dSpriteAnimationClip clip, int frame)
        {
            EnemyChildPlayback.Seek(animator, frame, false);
            // Native SetFrame may skip a repeated frame even if it was only cached offscreen.
            tk2dSpriteAnimationFrame pose = clip.frames[frame];
            if (sprite != null && pose != null && pose.spriteCollection != null
                && (sprite.Collection != pose.spriteCollection || sprite.spriteId != pose.spriteId))
                sprite.SetSprite(pose.spriteCollection, pose.spriteId);
        }

        private bool ApplyEnemyChildAnimation(ChildAnimationView view,
            EnemyChildAnimationWire.Record record)
        {
            if (view == null || view.eyes == null) return false;
            bool clipResolved = false;
            tk2dSpriteAnimator animator = view.eyes;
            bool visible = (record.flags & EnemyChildAnimationWire.FlagVisible) != 0;
            bool clipPresent = (record.flags & EnemyChildAnimationWire.FlagClipPresent) != 0;
            tk2dSpriteAnimationClip clip = clipPresent
                ? FindEnemyChildAnimationClip(animator, EnemyChildAnimationWire.ReadName(record)) : null;
            bool playable = PrepareEnemyChildReplicaAnimator(animator, clip);
            bool waking = false;
            try
            {
                if (animator.gameObject != null
                    && animator.gameObject.activeSelf != visible)
                {
                    waking = visible;
                    animator.gameObject.SetActive(visible);
                }
            }
            catch (Exception) { }
            if (clipPresent)
            {
                if (!playable)
                {
                    childAnimationClipUnresolved++;
                }
                else
                {
                    childAnimationClipResolved++;
                    clipResolved = true;
                    if (!animator.enabled)
                    {
                        try { animator.enabled = true; childAnimationAnimatorEnabled++; }
                        catch (Exception) { }
                    }
                    try
                    {
                        int frame = Mathf.Clamp((int)record.frame, 0, clip.frames.Length - 1);
                        long key = ((long)record.id << 32) | record.slot;
                        if (animator.CurrentClip != clip)
                        {
                            float startTime = clip.fps > 0f && frame > 0
                                ? Mathf.Min(frame / clip.fps,
                                    (clip.frames.Length - 0.01f) / clip.fps)
                                : 0f;
                            animator.Play(clip, startTime, 0f);
                            if (ShouldCorrectShortChildLoop(frame, frame, clip, true))
                                AlignShortChildLoopFrame(animator, view.eyesSprite, clip, frame);
                        }
                        else
                        {
                            int currentFrame = EnemyChildPlayback.ReadFrame(animator);
                            bool stopped = visible && !animator.Playing;
                            bool resuming = ShouldResumeShortChildLoop(animator, clip, visible);
                            bool shortCorrection = ShouldCorrectShortChildLoop(currentFrame, frame, clip,
                                waking || stopped || resuming);
                            if (shortCorrection || EnemyChildPlayback.Drift(currentFrame, frame, clip)
                                > EnemyChildAnimationFrameDriftMax)
                            {
                                float lastNudge;
                                if ((shortCorrection && (waking || resuming))
                                    || !childAnimationState.enemyChildAnimationNudgeAt.TryGetValue(key, out lastNudge)
                                    || Time.unscaledTime - lastNudge >= EnemyChildAnimationNudgeSeconds)
                                {
                                    childAnimationState.enemyChildAnimationNudgeAt[key] = Time.unscaledTime;
                                    if (shortCorrection)
                                    {
                                        if (stopped) animator.Play(clip, 0f, 0f, true);
                                        AlignShortChildLoopFrame(animator, view.eyesSprite, clip, frame);
                                    }
                                    else
                                    {
                                        animator.clipTime = frame;
                                        animator.SetFrame(frame, false);
                                    }
                                }
                            }
                        }
                        if (ShouldResumeShortChildLoop(animator, clip, visible)) animator.Resume();
                    }
                    catch (Exception) { childAnimationClipUnresolved++; }
                }
            }
            if ((record.flags & EnemyChildAnimationWire.FlagPoseValid) != 0)
            {
                Transform eyesTransform = animator.transform;
                if (eyesTransform != null)
                {
                    Vector3 localPosition = eyesTransform.localPosition;
                    localPosition.x = record.x;
                    localPosition.y = record.y;
                    eyesTransform.localPosition = localPosition;
                    Vector3 localEuler = eyesTransform.localEulerAngles;
                    localEuler.z = record.rotZ;
                    eyesTransform.localEulerAngles = localEuler;
                    Vector3 localScale = eyesTransform.localScale;
                    localScale.x = record.scaleX;
                    localScale.y = record.scaleY;
                    eyesTransform.localScale = localScale;
                }
            }
            return clipResolved;
        }

        private static tk2dSpriteAnimationClip FindEnemyChildAnimationClip(
            tk2dSpriteAnimator animator, string clipName)
        {
            if (animator == null || String.IsNullOrEmpty(clipName)) return null;
            if (animator.Library != null && animator.Library.clips != null)
            {
                tk2dSpriteAnimationClip[] clips = animator.Library.clips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] == null || clips[i].name == null) continue;
                    if (String.Equals(clips[i].name, clipName, StringComparison.Ordinal))
                        return clips[i];
                }
            }
            try { return animator.GetClipByName(clipName); }
            catch (Exception) { return null; }
        }

        // 实体退场/复用后视图与已应用表就没有意义了：只在表显著大于当前敌人数时扫一次。
        private void PruneEnemyChildAnimationViews()
        {
            if (childAnimationState.enemyChildAnimationViews.Count > enemyStates.Count + 16)
            {
                childAnimationState.enemyChildAnimationScratchIds.Clear();
                foreach (KeyValuePair<int, ChildAnimationView> kv in childAnimationState.enemyChildAnimationViews)
                    if (!enemyStates.ContainsKey(kv.Key))
                        childAnimationState.enemyChildAnimationScratchIds.Add(kv.Key);
                for (int i = 0; i < childAnimationState.enemyChildAnimationScratchIds.Count; i++)
                    childAnimationState.enemyChildAnimationViews.Remove(childAnimationState.enemyChildAnimationScratchIds[i]);
                childAnimationState.enemyChildAnimationScratchIds.Clear();
            }
            if (childAnimationState.enemyChildAnimationApplied.Count > enemyStates.Count * 2 + 16)
            {
                childAnimationState.enemyChildAnimationScratchKeys.Clear();
                foreach (KeyValuePair<long, AppliedChildAnimation> kv
                    in childAnimationState.enemyChildAnimationApplied)
                {
                    int id = (int)(kv.Key >> 32);
                    if (!enemyStates.ContainsKey(id))
                        childAnimationState.enemyChildAnimationScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < childAnimationState.enemyChildAnimationScratchKeys.Count; i++)
                    childAnimationState.enemyChildAnimationApplied.Remove(childAnimationState.enemyChildAnimationScratchKeys[i]);
                childAnimationState.enemyChildAnimationScratchKeys.Clear();
            }
            if (childAnimationState.enemyChildAnimationPending.Count > 0)
            {
                childAnimationState.enemyChildAnimationScratchIds.Clear();
                foreach (KeyValuePair<int, PendingChildAnimation> kv
                    in childAnimationState.enemyChildAnimationPending)
                    if (Time.unscaledTime > kv.Value.expiresAt)
                        childAnimationState.enemyChildAnimationScratchIds.Add(kv.Key);
                for (int i = 0; i < childAnimationState.enemyChildAnimationScratchIds.Count; i++)
                {
                    childAnimationState.enemyChildAnimationPending.Remove(childAnimationState.enemyChildAnimationScratchIds[i]);
                    childAnimationDrops++;
                }
                childAnimationState.enemyChildAnimationScratchIds.Clear();
            }
        }

        // ClearEnemies() 的同一节点：清掉对已不存在的实体持有的子相位状态。
        private void ResetEnemyChildAnimationState()
        {
            childAnimationState.enemyChildAnimationViews.Clear();
            childAnimationState.enemyChildAnimationApplied.Clear();
            childAnimationState.enemyChildAnimationAppliedSeq.Clear();
            childAnimationState.enemyChildAnimationNudgeAt.Clear();
            childAnimationState.enemyChildAnimationPending.Clear();
            childAnimationState.childAnimationPendingOverflow = 0;
        }

        // TickEnemySync(hosting) 的同一节点：按 10 Hz 节拍采样并分片广播。
        private void TickEnemyChildAnimation()
        {
            if (!hosting || !sessionStarted || enemyStates.Count == 0)
            {
                PruneEnemyChildAnimationViews();
                return;
            }
            if (Time.unscaledTime - childAnimationState.enemyChildAnimationLastSample
                < EnemyChildAnimationSampleInterval)
            {
                PruneEnemyChildAnimationViews();
                return;
            }
            BroadcastEnemyChildAnimation(enemyStates);
            PruneEnemyChildAnimationViews();
        }

        // TickEnemySync(client) 的同一节点：让 pending 读数按寿命过期。
        private void TickPendingEnemyChildAnimation(float dt)
        {
            if (!IsClient) return;
            PruneEnemyChildAnimationViews();
        }

        private void LogEnemyChildAnimation()
        {
            if (childAnimationState.childAnimationLogLines >= EnemyChildAnimationLogCap) return;
            childAnimationState.childAnimationLogLines++;
            LogBoth("ENEMY-CHILD-ANIM sent=" + childAnimationSent
                + " rx=" + childAnimationReceived
                + " applied=" + childAnimationApplied
                + " invalid=" + childAnimationInvalid
                + " stale=" + childAnimationStale
                + " drops=" + childAnimationDrops
                + " pendingOverflow=" + childAnimationState.childAnimationPendingOverflow
                + " missing=" + childAnimationMissing
                + " clipResolved=" + childAnimationClipResolved
                + " clipUnresolved=" + childAnimationClipUnresolved
                + " animatorEnabled=" + childAnimationAnimatorEnabled);
        }
    }
}
