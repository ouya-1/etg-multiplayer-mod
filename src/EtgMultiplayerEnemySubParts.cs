using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // #203：Tarnisher 的独立子物体相位镜像（0xC3，主机 → 全体，floor 作用域）。
    //
    // 票面 5325 的退回原文：普通敌人身上只有根身体 0x10 的 clip/frame/shadow；子物体自己的
    // clip 名、frame、spriteId 与局部变换从来没有过通道。本文件只做"镜像"：
    //   * 主机：10 Hz 在 BroadcastEnemySnap() 之后读注册 GUID 的 `vfx` / `shadow` 两个子物体
    //     （动画器当前 clip 名 hash + frame + spriteId + 可见性 + 相对 actor 根的局部变换），
    //     上限 MaxRecords 分片、逐实体逐轨道 seq 递增后广播；不改变任何原生动画/AI/伤害链。
    //   * 客机：收到后**先**校验形状、解码进有界 pending，再在 `TickEnemySubParts(dt)` 里
    //     （TickCombat 之后、仅 IsClient）把待应用记录落到本端同一 prefab 的复制体上：
    //     vfx 只启用 `tk2dSpriteAnimator` 并按 clipKey 反查本端同名 clip 手工贴 clip/frame，
    //     不启用 vfx AIAnimator、不跑行为脚本、不重放原生 AI/事件；shadow 只贴 spriteId/
    //     可见性/局部变换。根 0x10 一个字节都不改：本通道是加法型，旧端在两处白名单静默丢弃。
    // 线上布局/量化的真源是 EtgMultiplayerEnemySubPartsWire；本段只做采样/应用与有界计数。
    public partial class EtgMultiplayerPlugin
    {
        // 与 0x10 敌人姿态同频（10 Hz）：主机每一拍对注册实体发当前子相位快照（丢一次下一拍补回）。
        private const float EnemySubPartsSampleInterval = 0.1f;
        // 定义还没到就收到的记录先存有界时间；过期丢弃并计数（不阻塞、不伪造）。
        private const float EnemySubPartsPendingSeconds = 6f;
        private const int EnemySubPartsPendingMax = 4096;
        // 诊断日志：每 10s 最多一行，总行数有界（任务要求的可读口径）。
        private const float EnemySubPartsLogSeconds = 10f;
        private const int EnemySubPartsLogCap = 24;
        // 票面容差：同 clip 内帧差 >2 才手工纠正；≤2 视为在容差内，避免每包重播动画事件。
        private const int EnemySubPartsFrameTolerance = 2;

        // 每具注册实体缓存一次子物体/组件；actor 身份变化（复制体重建）时重新绑定。
        private sealed class SubPartView
        {
            public AIActor actor;
            public Transform vfx;
            public Transform shadow;
            public tk2dSpriteAnimator vfxAnimator;
            public tk2dBaseSprite vfxSprite;
            public tk2dBaseSprite shadowSprite;
            public uint vfxSeq;
            public uint shadowSeq;
        }

        private sealed class PendingSubPart
        {
            public byte flags;
            public uint clipKey;
            public ushort frame;
            public ushort spriteId;
            public short x;
            public short y;
            public short angle;
            public ushort scaleX;
            public ushort scaleY;
            public uint seq;
            public float until;
        }

        private readonly Dictionary<int, SubPartView> enemySubPartViews = new Dictionary<int, SubPartView>();
        private readonly Dictionary<long, PendingSubPart> enemySubPartsPending = new Dictionary<long, PendingSubPart>();
        private readonly Dictionary<long, uint> enemySubPartsAppliedSeq = new Dictionary<long, uint>();
        private readonly List<EnemySubPartsWire.Record> enemySubPartsBatch = new List<EnemySubPartsWire.Record>();
        private readonly EnemySubPartsWire.Record enemySubPartsScratch = new EnemySubPartsWire.Record();
        private readonly List<int> enemySubPartsScratchIds = new List<int>();
        private readonly List<long> enemySubPartsScratchKeys = new List<long>();
        private float enemySubPartsLastSample;
        private float enemySubPartsPendingTimer;
        private float enemySubPartsLogTimer;
        private int enemySubPartsQueued;
        private long enemySubPartsSentRecords, enemySubPartsReceived, enemySubPartsApplied;
        private long enemySubPartsInvalid, enemySubPartsStaleSeq, enemySubPartsMissing;
        private long enemySubPartsClipMissing, enemySubPartsAnimatorEnabled, enemySubPartsShadowApplied;
        private long enemySubPartsSpriteMismatch, enemySubPartsPendingDropped, enemySubPartsResolveFailed;
        private long enemySubPartsLogLines;

        private static Transform FindEnemySubPartChild(Transform root, string path)
        {
            if (root == null || String.IsNullOrEmpty(path)) return null;
            Transform direct = null;
            try { direct = root.Find(path); } catch (Exception) { direct = null; }
            if (direct != null) return direct;
            try
            {
                Transform[] all = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    if (!String.Equals(all[i].name, path, StringComparison.Ordinal)) continue;
                    return all[i];
                }
            }
            catch (Exception) { }
            return null;
        }

        // 解析/缓存 vfx（tk2dSpriteAnimator + tk2dBaseSprite）与 shadow（tk2dBaseSprite）。
        // 找不到就返回 false，下一拍重试；不臆造挂点、不退化成根动画器（票面失败条）。
        private bool BindEnemySubPartView(int id, AIActor actor, out SubPartView view)
        {
            view = null;
            if (actor == null) return false;
            SubPartView cached;
            if (enemySubPartViews.TryGetValue(id, out cached) && cached != null && ReferenceEquals(cached.actor, actor)
                && cached.vfx != null && cached.vfxAnimator != null && cached.vfxSprite != null
                && cached.shadow != null && cached.shadowSprite != null)
            {
                view = cached;
                return true;
            }
            SubPartView fresh = new SubPartView();
            fresh.actor = actor;
            Transform vfx = FindEnemySubPartChild(actor.transform, EnemySubPartsWire.VfxPath);
            Transform shadow = FindEnemySubPartChild(actor.transform, EnemySubPartsWire.ShadowPath);
            if (vfx != null)
            {
                fresh.vfx = vfx;
                try { fresh.vfxAnimator = vfx.GetComponent<tk2dSpriteAnimator>(); }
                catch (Exception) { fresh.vfxAnimator = null; }
                if (fresh.vfxAnimator == null)
                {
                    try
                    {
                        AIAnimator ai = vfx.GetComponent<AIAnimator>();
                        if (ai != null) fresh.vfxAnimator = ai.spriteAnimator;
                    }
                    catch (Exception) { fresh.vfxAnimator = null; }
                }
                try { fresh.vfxSprite = vfx.GetComponent<tk2dBaseSprite>(); }
                catch (Exception) { fresh.vfxSprite = null; }
                if (fresh.vfxSprite == null && fresh.vfxAnimator != null) fresh.vfxSprite = fresh.vfxAnimator.sprite;
            }
            if (shadow != null)
            {
                fresh.shadow = shadow;
                try { fresh.shadowSprite = shadow.GetComponent<tk2dBaseSprite>(); }
                catch (Exception) { fresh.shadowSprite = null; }
            }
            if (fresh.vfx == null || fresh.vfxAnimator == null || fresh.vfxSprite == null
                || fresh.shadow == null || fresh.shadowSprite == null)
            {
                enemySubPartsResolveFailed++;
                return false;
            }
            enemySubPartViews[id] = fresh;
            view = fresh;
            return true;
        }

        private EnemySubPartsWire.Record GetEnemySubPartRecord(int index)
        {
            while (enemySubPartsBatch.Count <= index) enemySubPartsBatch.Add(new EnemySubPartsWire.Record());
            return enemySubPartsBatch[index];
        }

        // 主机：与 0x10 同节拍（0.1s）对每个注册实体发一对记录（vfx / shadow）。
        // 每拍重发当前值，丢包由下一拍补回；seq 逐实体逐轨道递增（接收端只接受更新的）。
        private void BroadcastEnemySubParts()
        {
            enemySubPartsLogTimer += Time.unscaledDeltaTime;
            if (enemySubPartsLogTimer >= EnemySubPartsLogSeconds)
            {
                enemySubPartsLogTimer = 0f;
                LogEnemySubParts();
            }
            if (!sessionStarted) return;
            if (Time.unscaledTime - enemySubPartsLastSample < EnemySubPartsSampleInterval) return;
            enemySubPartsLastSample = Time.unscaledTime;
            PruneEnemySubPartViews();
            if (enemyStates.Count == 0) return;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState state = kv.Value;
                if (state == null || state.actor == null) continue;
                if (!EnemySubPartsWire.IsRegisteredGuid(state.guid)) continue;
                if (state.floor != hostFloorCounter) continue;
                SubPartView view;
                if (!BindEnemySubPartView(kv.Key, state.actor, out view))
                {
                    enemySubPartsMissing++;
                    continue;
                }
                QueueEnemySubPartRecord((ushort)kv.Key, EnemySubPartsWire.PartVfx, view, true);
                QueueEnemySubPartRecord((ushort)kv.Key, EnemySubPartsWire.PartShadow, view, false);
            }
            FlushEnemySubPartsBatch();
        }

        private void QueueEnemySubPartRecord(ushort id, byte part, SubPartView view, bool vfx)
        {
            if (enemySubPartsQueued >= EnemySubPartsWire.MaxRecords) FlushEnemySubPartsBatch();
            EnemySubPartsWire.Record record = GetEnemySubPartRecord(enemySubPartsQueued);
            record.id = id;
            record.part = part;
            if (vfx)
            {
                Transform child = view.vfx;
                tk2dSpriteAnimator animator = view.vfxAnimator;
                tk2dSpriteAnimationClip clip = animator == null ? null : animator.CurrentClip;
                bool clipPresent = clip != null && clip.frames != null && clip.frames.Length > 0
                    && clip.name != null;
                int frame = 0;
                if (clipPresent) frame = Mathf.Clamp(animator.CurrentFrame, 0, clip.frames.Length - 1);
                bool visible = false;
                try
                {
                    visible = view.vfxSprite.renderer != null && view.vfxSprite.renderer.enabled
                        && view.vfxSprite.gameObject.activeInHierarchy;
                }
                catch (Exception) { visible = false; }
                record.flags = (byte)(EnemySubPartsWire.FlagSpritePresent
                    | (clipPresent ? EnemySubPartsWire.FlagClipPresent : 0)
                    | (clipPresent && animator.Playing ? EnemySubPartsWire.FlagPlaying : 0)
                    | (visible ? EnemySubPartsWire.FlagVisible : 0));
                record.clipKey = clipPresent ? EnemySubPartsWire.Key(clip.name) : 0u;
                record.frame = (ushort)frame;
                record.spriteId = (ushort)Math.Max(0, Math.Min(65535, view.vfxSprite.spriteId));
                if (child != null) FillEnemySubPartTransform(record, child);
                else { record.x = 0; record.y = 0; record.angle = 0; record.scaleX = 0; record.scaleY = 0; }
                record.seq = view.vfxSeq + 1u;
            }
            else
            {
                Transform child = view.shadow;
                bool visible = false;
                try
                {
                    visible = view.shadowSprite.renderer != null && view.shadowSprite.renderer.enabled
                        && view.shadowSprite.gameObject.activeInHierarchy;
                }
                catch (Exception) { visible = false; }
                record.flags = (byte)(EnemySubPartsWire.FlagSpritePresent
                    | (visible ? EnemySubPartsWire.FlagVisible : 0));
                record.clipKey = 0u;
                record.frame = 0;
                record.spriteId = (ushort)Math.Max(0, Math.Min(65535, view.shadowSprite.spriteId));
                if (child != null) FillEnemySubPartTransform(record, child);
                else { record.x = 0; record.y = 0; record.angle = 0; record.scaleX = 0; record.scaleY = 0; }
                record.seq = view.shadowSeq + 1u;
            }
            enemySubPartsQueued++;
        }

        private static void FillEnemySubPartTransform(EnemySubPartsWire.Record record, Transform child)
        {
            Vector3 localPosition = child.localPosition;
            Vector3 localEuler = child.localEulerAngles;
            Vector3 localScale = child.localScale;
            record.x = EnemySubPartsWire.QuantizePosition(localPosition.x);
            record.y = EnemySubPartsWire.QuantizePosition(localPosition.y);
            record.angle = EnemySubPartsWire.QuantizeAngle(localEuler.z);
            record.scaleX = EnemySubPartsWire.QuantizeScale(localScale.x);
            record.scaleY = EnemySubPartsWire.QuantizeScale(localScale.y);
        }

        private void FlushEnemySubPartsBatch()
        {
            int queued = enemySubPartsQueued;
            enemySubPartsQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemySubPartsWire.MaxRecords, queued - start);
                byte[] packet = EnemySubPartsWire.Build(ProtocolRevision, enemySubPartsBatch, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++) CommitEnemySubPartHost(enemySubPartsBatch[start + i]);
                enemySubPartsSentRecords += count;
                start += count;
            }
        }

        private void CommitEnemySubPartHost(EnemySubPartsWire.Record record)
        {
            SubPartView view;
            if (!enemySubPartViews.TryGetValue(record.id, out view) || view == null) return;
            if (record.part == EnemySubPartsWire.PartVfx) view.vfxSeq = record.seq;
            else view.shadowSeq = record.seq;
        }

        // 客机：先 Validate 再解码进有界 pending；真正的应用留给 TickEnemySubParts(dt)。
        private void HandleEnemySubParts(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemySubPartsWire.Validate(data, ProtocolRevision))
            {
                enemySubPartsInvalid++;
                return;
            }
            int count = data[EnemySubPartsWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemySubPartsWire.Record record = enemySubPartsScratch;
                if (!EnemySubPartsWire.ReadRecord(data, i, record))
                {
                    enemySubPartsInvalid++;
                    continue;
                }
                enemySubPartsReceived++;
                long key = ((long)record.id << 1) | record.part;
                uint lastApplied;
                if (enemySubPartsAppliedSeq.TryGetValue(key, out lastApplied)
                    && !IsEnemySampleNewer(record.seq, lastApplied))
                {
                    enemySubPartsStaleSeq++;
                    continue;
                }
                PendingSubPart existing;
                if (enemySubPartsPending.TryGetValue(key, out existing))
                {
                    if (!IsEnemySampleNewer(record.seq, existing.seq))
                    {
                        enemySubPartsStaleSeq++;
                        continue;
                    }
                }
                else if (enemySubPartsPending.Count >= EnemySubPartsPendingMax)
                {
                    enemySubPartsPendingDropped++;
                    continue;
                }
                PendingSubPart pending = new PendingSubPart();
                pending.flags = record.flags;
                pending.clipKey = record.clipKey;
                pending.frame = record.frame;
                pending.spriteId = record.spriteId;
                pending.x = record.x;
                pending.y = record.y;
                pending.angle = record.angle;
                pending.scaleX = record.scaleX;
                pending.scaleY = record.scaleY;
                pending.seq = record.seq;
                pending.until = Time.unscaledTime + EnemySubPartsPendingSeconds;
                enemySubPartsPending[key] = pending;
            }
        }

        // 客机每帧（TickCombat 之后）应用待处理记录：仅 IsClient 生效；主机端不做。
        private void TickEnemySubParts(float dt)
        {
            if (!IsClient) return;
            enemySubPartsLogTimer += dt;
            if (enemySubPartsLogTimer >= EnemySubPartsLogSeconds)
            {
                enemySubPartsLogTimer = 0f;
                LogEnemySubParts();
            }
            enemySubPartsPendingTimer += dt;
            if (enemySubPartsPendingTimer >= 0.5f)
            {
                enemySubPartsPendingTimer = 0f;
                PruneEnemySubPartViews();
            }
            if (enemySubPartsPending.Count == 0) return;
            enemySubPartsScratchKeys.Clear();
            foreach (KeyValuePair<long, PendingSubPart> kv in enemySubPartsPending)
                enemySubPartsScratchKeys.Add(kv.Key);
            for (int i = 0; i < enemySubPartsScratchKeys.Count; i++)
            {
                long key = enemySubPartsScratchKeys[i];
                PendingSubPart pending;
                if (!enemySubPartsPending.TryGetValue(key, out pending)) continue;
                int id = (int)(key >> 1);
                byte part = (byte)(key & 1);
                if (ApplyEnemySubPart(id, part, pending)) enemySubPartsPending.Remove(key);
                else if (Time.unscaledTime >= pending.until)
                {
                    enemySubPartsPending.Remove(key);
                    enemySubPartsPendingDropped++;
                }
            }
            enemySubPartsScratchKeys.Clear();
        }

        private bool ApplyEnemySubPart(int id, byte part, PendingSubPart pending)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null) return false;
            SubPartView view;
            if (!BindEnemySubPartView(id, state.actor, out view)) return false;
            if (part == EnemySubPartsWire.PartVfx) ApplyEnemySubPartVfx(view, pending);
            else ApplyEnemySubPartShadow(view, pending);
            long key = ((long)id << 1) | part;
            enemySubPartsAppliedSeq[key] = pending.seq;
            enemySubPartsApplied++;
            return true;
        }

        private void ApplyEnemySubPartVfx(SubPartView view, PendingSubPart pending)
        {
            tk2dSpriteAnimator animator = view.vfxAnimator;
            bool clipPresent = (pending.flags & EnemySubPartsWire.FlagClipPresent) != 0;
            if (clipPresent && animator != null)
            {
                tk2dSpriteAnimationClip clip = FindEnemySubPartClip(animator, pending.clipKey);
                if (clip == null || clip.frames == null || clip.frames.Length == 0)
                {
                    enemySubPartsClipMissing++;
                }
                else
                {
                    if (!animator.enabled)
                    {
                        try { animator.enabled = true; enemySubPartsAnimatorEnabled++; }
                        catch (Exception) { }
                    }
                    int frame = Mathf.Clamp((int)pending.frame, 0, clip.frames.Length - 1);
                    try
                    {
                        // 换 clip 用 Play(clip, frame/clip.fps, 0f)；同 clip 帧差 >2 才 SetFrame，
                        // 避免每包重播动画事件（与 #207 的容差口径一致）。
                        if (animator.CurrentClip != clip)
                            animator.Play(clip, frame / (clip.fps > 0f ? clip.fps : 1f), 0f);
                        else if (Mathf.Abs(animator.CurrentFrame - frame) > EnemySubPartsFrameTolerance)
                            animator.SetFrame(frame, false);
                        if (view.vfxSprite != null && view.vfxSprite.spriteId != (int)pending.spriteId)
                            enemySubPartsSpriteMismatch++;
                    }
                    catch (Exception) { enemySubPartsClipMissing++; }
                }
            }
            if (view.vfxSprite != null && view.vfxSprite.renderer != null)
                view.vfxSprite.renderer.enabled = (pending.flags & EnemySubPartsWire.FlagVisible) != 0;
            ApplyEnemySubPartTransform(view.vfx, pending);
        }

        private void ApplyEnemySubPartShadow(SubPartView view, PendingSubPart pending)
        {
            tk2dBaseSprite sprite = view.shadowSprite;
            if (sprite != null)
            {
                try
                {
                    int spriteId = (int)pending.spriteId;
                    if (sprite.spriteId != spriteId) sprite.SetSprite(spriteId);
                    if (sprite.renderer != null)
                        sprite.renderer.enabled = (pending.flags & EnemySubPartsWire.FlagVisible) != 0;
                }
                catch (Exception) { enemySubPartsSpriteMismatch++; }
            }
            ApplyEnemySubPartTransform(view.shadow, pending);
            enemySubPartsShadowApplied++;
        }

        private static tk2dSpriteAnimationClip FindEnemySubPartClip(tk2dSpriteAnimator animator, uint clipKey)
        {
            if (animator == null || animator.Library == null || animator.Library.clips == null) return null;
            tk2dSpriteAnimationClip[] clips = animator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null || clips[i].name == null) continue;
                if (EnemySubPartsWire.Key(clips[i].name) == clipKey) return clips[i];
            }
            return null;
        }

        private static void ApplyEnemySubPartTransform(Transform child, PendingSubPart pending)
        {
            if (child == null) return;
            Vector3 localPosition = child.localPosition;
            localPosition.x = EnemySubPartsWire.DequantizePosition(pending.x);
            localPosition.y = EnemySubPartsWire.DequantizePosition(pending.y);
            child.localPosition = localPosition;
            child.localRotation = Quaternion.Euler(0f, 0f, EnemySubPartsWire.DequantizeAngle(pending.angle));
            Vector3 localScale = child.localScale;
            localScale.x = EnemySubPartsWire.DequantizeScale(pending.scaleX);
            localScale.y = EnemySubPartsWire.DequantizeScale(pending.scaleY);
            child.localScale = localScale;
        }

        // 实体退场后视图/已应用 seq 就没有意义了：只在表显著大于当前敌人数时扫一次，稳态零成本。
        private void PruneEnemySubPartViews()
        {
            if (enemySubPartViews.Count > enemyStates.Count + 16)
            {
                enemySubPartsScratchIds.Clear();
                foreach (KeyValuePair<int, SubPartView> kv in enemySubPartViews)
                    if (!enemyStates.ContainsKey(kv.Key)) enemySubPartsScratchIds.Add(kv.Key);
                for (int i = 0; i < enemySubPartsScratchIds.Count; i++)
                    enemySubPartViews.Remove(enemySubPartsScratchIds[i]);
                enemySubPartsScratchIds.Clear();
            }
            if (enemySubPartsAppliedSeq.Count > enemyStates.Count * 2 + 16)
            {
                enemySubPartsScratchKeys.Clear();
                foreach (KeyValuePair<long, uint> kv in enemySubPartsAppliedSeq)
                {
                    int id = (int)(kv.Key >> 1);
                    if (!enemyStates.ContainsKey(id)) enemySubPartsScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < enemySubPartsScratchKeys.Count; i++)
                    enemySubPartsAppliedSeq.Remove(enemySubPartsScratchKeys[i]);
                enemySubPartsScratchKeys.Clear();
            }
        }

        private void LogEnemySubParts()
        {
            if (enemySubPartsLogLines >= EnemySubPartsLogCap) return;
            enemySubPartsLogLines++;
            LogBoth("ENEMY-SUB-PARTS sent=" + enemySubPartsSentRecords
                + " rx=" + enemySubPartsReceived
                + " applied=" + enemySubPartsApplied
                + " invalid=" + enemySubPartsInvalid
                + " stale=" + enemySubPartsStaleSeq
                + " missing=" + enemySubPartsMissing
                + " clipMissing=" + enemySubPartsClipMissing
                + " animatorEnabled=" + enemySubPartsAnimatorEnabled
                + " shadowApplied=" + enemySubPartsShadowApplied
                + " spriteMismatch=" + enemySubPartsSpriteMismatch
                + " pending=" + enemySubPartsPending.Count
                + " pendingDropped=" + enemySubPartsPendingDropped
                + " resolveFailed=" + enemySubPartsResolveFailed);
        }
    }
}
