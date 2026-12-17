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
        // Mule 的根可以保持关闭而原生 Start 创建的影子仍单独显示。仅镜像实际 ShadowObject，
        // 不让影子、轮廓或其它子节点反过来点亮 0x10 的身体。
        private const string BulletMlMuleGuid = "98e52539e1964749a8bbce0fe6a85d6b";
        // 定义还没到就收到的记录先存有界时间；过期丢弃并计数（不阻塞、不伪造）。
        private const float EnemySubPartsPendingSeconds = 6f;
        private const int EnemySubPartsPendingMax = 4096;
        // 诊断日志：每 10s 最多一行，总行数有界（任务要求的可读口径）。
        private const float EnemySubPartsLogSeconds = 10f;
        private const int EnemySubPartsLogCap = 24;
        // 票面容差：同 clip 内帧差 >2 才手工纠正；≤2 视为在容差内，避免每包重播动画事件。
        private const int EnemySubPartsFrameTolerance = 2;
        // #77 尾巴：侍从权杖（part 2）。客户端超过这个秒数既收不到该权杖记录、其 parent 又已不是
        // actor 根，就清掉本端视图（有界陈旧清理，避免丢包留下永久幽灵权杖）。
        // N 与清理行为已写进 PREREG（§0.1-3 裁定③、§11 交付记录）。
        private const float ToadieScepterStaleSeconds = 2.5f;
        // part 2 的 pending 上限：侍从每房 1–2 个，留足余量且不无界增长。
        private const int ToadieScepterPendingMax = 64;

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
            public bool? independentShadowVisible;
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
            public float clipFps;
        }

        // #77：侍从权杖的独立视图。它与 SubPartView 分开，既有 vfx/shadow 绑定路径一个字都不改。
        private sealed class ToadieScepterView
        {
            public AIActor actor;
            public Transform scepter;
            public tk2dSpriteAnimator animator;
            public tk2dBaseSprite sprite;
            public uint seq;
            public float lastSeenAt;
            public bool stopped;
        }

        private sealed class EnemySubPartsState
        {
            internal readonly Dictionary<int, SubPartView> enemySubPartViews = new Dictionary<int, SubPartView>();
            internal readonly Dictionary<long, PendingSubPart> enemySubPartsPending = new Dictionary<long, PendingSubPart>();
            internal readonly Dictionary<long, uint> enemySubPartsAppliedSeq = new Dictionary<long, uint>();
            // #77 part 2 的三张独立表：**绝不**复用 (id<<1)|part 的既有键（part=2 会与 id+1 的 part=0 撞键）。
            internal readonly Dictionary<int, ToadieScepterView> toadieScepterViews =
                new Dictionary<int, ToadieScepterView>();
            internal readonly Dictionary<int, PendingSubPart> toadieScepterPending =
                new Dictionary<int, PendingSubPart>();
            internal readonly Dictionary<int, uint> toadieScepterAppliedSeq = new Dictionary<int, uint>();
            internal readonly List<EnemySubPartsWire.Record> enemySubPartsBatch = new List<EnemySubPartsWire.Record>();
            internal readonly EnemySubPartsWire.Record enemySubPartsScratch = new EnemySubPartsWire.Record();
            internal readonly List<int> enemySubPartsScratchIds = new List<int>();
            internal readonly List<long> enemySubPartsScratchKeys = new List<long>();
            internal readonly List<int> enemySubPartsScratchKeysToadie = new List<int>();
            internal float enemySubPartsLastSample;
            internal float enemySubPartsPendingTimer;
            internal float enemySubPartsLogTimer;
            internal int enemySubPartsQueued;
            internal long toadieSceptersSent, toadieSceptersApplied, toadieSceptersStopped;
            internal long toadieSceptersDetached, toadieSceptersStale, toadieSceptersClipMissing;
            internal long enemySubPartsLogLines;
        }

        private readonly EnemySubPartsState partsState = new EnemySubPartsState();
        private long enemySubPartsSentRecords, enemySubPartsReceived, enemySubPartsApplied;
        private long enemySubPartsInvalid, enemySubPartsStaleSeq, enemySubPartsMissing;
        private long enemySubPartsClipMissing, enemySubPartsAnimatorEnabled, enemySubPartsShadowApplied;
        private long enemySubPartsSpriteMismatch, enemySubPartsPendingDropped, enemySubPartsResolveFailed;

        // 0xC3 的缓存、序号和待发记录都属于当前楼层；新楼层会从同一 id / seq=1 重建。
        // 视图只借用 actor 的原生子物体，不拥有 sprite；reparent 后的权杖由 0xCE 专线负责。
        private void ClearEnemySubPartsState()
        {
            partsState.enemySubPartViews.Clear();
            partsState.enemySubPartsPending.Clear();
            partsState.enemySubPartsAppliedSeq.Clear();
            partsState.toadieScepterViews.Clear();
            partsState.toadieScepterPending.Clear();
            partsState.toadieScepterAppliedSeq.Clear();
            partsState.enemySubPartsBatch.Clear();
            partsState.enemySubPartsQueued = 0;
            partsState.enemySubPartsScratchIds.Clear();
            partsState.enemySubPartsScratchKeys.Clear();
            partsState.enemySubPartsScratchKeysToadie.Clear();
            partsState.enemySubPartsLastSample = 0f;
            partsState.enemySubPartsPendingTimer = 0f;
            partsState.enemySubPartsLogTimer = 0f;
        }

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
        private bool BindEnemySubPartView(int id, AIActor actor, bool shadowOnly, out SubPartView view)
        {
            view = null;
            if (actor == null) return false;
            SubPartView cached;
            if (partsState.enemySubPartViews.TryGetValue(id, out cached) && cached != null && ReferenceEquals(cached.actor, actor)
                && cached.shadow != null && cached.shadowSprite != null
                && (shadowOnly ? cached.shadow.gameObject == actor.ShadowObject
                    : cached.vfx != null && cached.vfxAnimator != null && cached.vfxSprite != null))
            {
                view = cached;
                return true;
            }
            if (shadowOnly && actor.ShadowObject == null) return false;
            SubPartView fresh = new SubPartView();
            fresh.actor = actor;
            if (shadowOnly && cached != null && cached.actor == actor) fresh.shadowSeq = cached.shadowSeq;
            Transform vfx = shadowOnly ? null : FindEnemySubPartChild(actor.transform, EnemySubPartsWire.VfxPath);
            Transform shadow = shadowOnly ? actor.ShadowObject.transform
                : FindEnemySubPartChild(actor.transform, EnemySubPartsWire.ShadowPath);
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
            if ((!shadowOnly && (fresh.vfx == null || fresh.vfxAnimator == null || fresh.vfxSprite == null))
                || fresh.shadow == null || fresh.shadowSprite == null)
            {
                enemySubPartsResolveFailed++;
                return false;
            }
            partsState.enemySubPartViews[id] = fresh;
            view = fresh;
            return true;
        }

        private EnemySubPartsWire.Record GetEnemySubPartRecord(int index)
        {
            while (partsState.enemySubPartsBatch.Count <= index) partsState.enemySubPartsBatch.Add(new EnemySubPartsWire.Record());
            return partsState.enemySubPartsBatch[index];
        }

        // 主机：与 0x10 同节拍（0.1s）对每个注册实体发一对记录（vfx / shadow）。
        // 每拍重发当前值，丢包由下一拍补回；seq 逐实体逐轨道递增（接收端只接受更新的）。
        private void BroadcastEnemySubParts()
        {
            partsState.enemySubPartsLogTimer += Time.unscaledDeltaTime;
            if (partsState.enemySubPartsLogTimer >= EnemySubPartsLogSeconds)
            {
                partsState.enemySubPartsLogTimer = 0f;
                LogEnemySubParts();
            }
            if (!sessionStarted) return;
            if (Time.unscaledTime - partsState.enemySubPartsLastSample < EnemySubPartsSampleInterval) return;
            partsState.enemySubPartsLastSample = Time.unscaledTime;
            PruneEnemySubPartViews();
            if (enemyStates.Count == 0) return;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState state = kv.Value;
                if (state == null || state.actor == null) continue;
                // #77：侍从权杖走独立的 part 2 轨道；不进既有 vfx/shadow 绑定路径（裁定④）。
                if (String.Equals(state.guid, EnemySubPartsWire.ToadieGuid, StringComparison.OrdinalIgnoreCase))
                {
                    if (state.floor == hostFloorCounter) QueueToadieScepterRecord(kv.Key, state.actor);
                    continue;
                }
                bool shadowOnly = String.Equals(state.guid, BulletMlMuleGuid, StringComparison.OrdinalIgnoreCase);
                if (!shadowOnly && !EnemySubPartsWire.IsRegisteredGuid(state.guid)) continue;
                if (state.floor != hostFloorCounter) continue;
                SubPartView view;
                if (!BindEnemySubPartView(kv.Key, state.actor, shadowOnly, out view))
                {
                    enemySubPartsMissing++;
                    continue;
                }
                if (!shadowOnly) QueueEnemySubPartRecord((ushort)kv.Key, EnemySubPartsWire.PartVfx, view, true);
                QueueEnemySubPartRecord((ushort)kv.Key, EnemySubPartsWire.PartShadow, view, false);
            }
            FlushEnemySubPartsBatch();
        }

        private void QueueEnemySubPartRecord(ushort id, byte part, SubPartView view, bool vfx)
        {
            if (partsState.enemySubPartsQueued >= EnemySubPartsWire.MaxRecords) FlushEnemySubPartsBatch();
            EnemySubPartsWire.Record record = GetEnemySubPartRecord(partsState.enemySubPartsQueued);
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
                record.clipFps = clipPresent ? animator.ClipFps : 0f;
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
                record.clipFps = 0f;
                record.frame = 0;
                record.spriteId = (ushort)Math.Max(0, Math.Min(65535, view.shadowSprite.spriteId));
                if (child != null) FillEnemySubPartTransform(record, child);
                else { record.x = 0; record.y = 0; record.angle = 0; record.scaleX = 0; record.scaleY = 0; }
                record.seq = view.shadowSeq + 1u;
            }
            partsState.enemySubPartsQueued++;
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
            int queued = partsState.enemySubPartsQueued;
            partsState.enemySubPartsQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemySubPartsWire.MaxRecords, queued - start);
                byte[] packet = EnemySubPartsWire.Build(ProtocolRevision, partsState.enemySubPartsBatch, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++) CommitEnemySubPartHost(partsState.enemySubPartsBatch[start + i]);
                enemySubPartsSentRecords += count;
                start += count;
            }
        }

        private void CommitEnemySubPartHost(EnemySubPartsWire.Record record)
        {
            SubPartView view;
            if (!partsState.enemySubPartViews.TryGetValue(record.id, out view) || view == null) return;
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
                EnemySubPartsWire.Record record = partsState.enemySubPartsScratch;
                if (!EnemySubPartsWire.ReadRecord(data, i, record))
                {
                    enemySubPartsInvalid++;
                    continue;
                }
                enemySubPartsReceived++;
                // #77：part 2 走独立 pending 表，不参与既有的 (id<<1)|part 键打包。
                if (record.part == EnemySubPartsWire.PartToadieScepter)
                {
                    AcceptToadieScepterRecord(record);
                    continue;
                }
                long key = ((long)record.id << 1) | record.part;
                uint lastApplied;
                if (partsState.enemySubPartsAppliedSeq.TryGetValue(key, out lastApplied)
                    && !IsEnemySampleNewer(record.seq, lastApplied))
                {
                    enemySubPartsStaleSeq++;
                    continue;
                }
                PendingSubPart existing;
                if (partsState.enemySubPartsPending.TryGetValue(key, out existing))
                {
                    if (!IsEnemySampleNewer(record.seq, existing.seq))
                    {
                        enemySubPartsStaleSeq++;
                        continue;
                    }
                }
                else if (partsState.enemySubPartsPending.Count >= EnemySubPartsPendingMax)
                {
                    enemySubPartsPendingDropped++;
                    continue;
                }
                PendingSubPart pending = new PendingSubPart();
                pending.flags = record.flags;
                pending.clipKey = record.clipKey;
                pending.clipFps = record.clipFps;
                pending.frame = record.frame;
                pending.spriteId = record.spriteId;
                pending.x = record.x;
                pending.y = record.y;
                pending.angle = record.angle;
                pending.scaleX = record.scaleX;
                pending.scaleY = record.scaleY;
                pending.seq = record.seq;
                pending.until = Time.unscaledTime + EnemySubPartsPendingSeconds;
                partsState.enemySubPartsPending[key] = pending;
            }
        }

        // 终态可能在本帧直接把身体交给尸体宽限，不能等下一次按 id 刷新子部件。
        private static void HideTerminalMuleShadow(EnemyState state)
        {
            if (!String.Equals(state.guid, BulletMlMuleGuid, StringComparison.OrdinalIgnoreCase)) return;
            GameObject shadow = state.actor.ShadowObject;
            if (shadow == null) return;
            Renderer renderer = shadow.GetComponent<Renderer>();
            if (renderer != null && renderer.enabled) renderer.enabled = false;
        }

        // 客机每帧（TickCombat 之后）应用待处理记录：仅 IsClient 生效；主机端不做。
        private void TickEnemySubParts(float dt)
        {
            if (!IsClient) return;
            partsState.enemySubPartsLogTimer += dt;
            if (partsState.enemySubPartsLogTimer >= EnemySubPartsLogSeconds)
            {
                partsState.enemySubPartsLogTimer = 0f;
                LogEnemySubParts();
            }
            partsState.enemySubPartsPendingTimer += dt;
            if (partsState.enemySubPartsPendingTimer >= 0.5f)
            {
                partsState.enemySubPartsPendingTimer = 0f;
                PruneEnemySubPartViews();
            }
            TickToadieScepterParts();
            if (partsState.enemySubPartsPending.Count != 0) ApplyPendingEnemySubParts();
            // 根姿态刷新和剪影栈都可能重写影子；两者之后只恢复独立轨道的可见位。
            foreach (KeyValuePair<int, SubPartView> pair in partsState.enemySubPartViews)
            {
                SubPartView view = pair.Value;
                EnemyState state;
                if (!view.independentShadowVisible.HasValue || view.shadowSprite == null
                    || !enemyStates.TryGetValue(pair.Key, out state) || state.actor == null
                    || !ReferenceEquals(state.actor, view.actor)
                    || view.shadowSprite.gameObject != state.actor.ShadowObject) continue;
                Renderer renderer = view.shadowSprite.renderer;
                bool show = view.independentShadowVisible.Value && state.hasSampleSeq
                    && !state.inactive && !state.gone && !state.clientTerminal;
                if (renderer != null && renderer.enabled != show) renderer.enabled = show;
            }
        }

        private void ApplyPendingEnemySubParts()
        {
            partsState.enemySubPartsScratchKeys.Clear();
            foreach (KeyValuePair<long, PendingSubPart> kv in partsState.enemySubPartsPending)
                partsState.enemySubPartsScratchKeys.Add(kv.Key);
            for (int i = 0; i < partsState.enemySubPartsScratchKeys.Count; i++)
            {
                long key = partsState.enemySubPartsScratchKeys[i];
                PendingSubPart pending;
                if (!partsState.enemySubPartsPending.TryGetValue(key, out pending)) continue;
                int id = (int)(key >> 1);
                byte part = (byte)(key & 1);
                if (ApplyEnemySubPart(id, part, pending)) partsState.enemySubPartsPending.Remove(key);
                else if (Time.unscaledTime >= pending.until)
                {
                    partsState.enemySubPartsPending.Remove(key);
                    enemySubPartsPendingDropped++;
                }
            }
            partsState.enemySubPartsScratchKeys.Clear();
        }

        private bool ApplyEnemySubPart(int id, byte part, PendingSubPart pending)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null) return false;
            bool shadowOnly = String.Equals(state.guid, BulletMlMuleGuid, StringComparison.OrdinalIgnoreCase);
            if (shadowOnly && part != EnemySubPartsWire.PartShadow) return false;
            SubPartView view;
            if (!BindEnemySubPartView(id, state.actor, shadowOnly, out view)) return false;
            if (shadowOnly)
                view.independentShadowVisible = (pending.flags & EnemySubPartsWire.FlagVisible) != 0;
            else if (part == EnemySubPartsWire.PartVfx) ApplyEnemySubPartVfx(view, pending);
            else ApplyEnemySubPartShadow(view, pending);
            long key = ((long)id << 1) | part;
            partsState.enemySubPartsAppliedSeq[key] = pending.seq;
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
                        else if (!animator.Playing && (pending.flags & EnemySubPartsWire.FlagPlaying) != 0
                            && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && frame < clip.frames.Length - 1
                            && (pending.clipFps < clip.fps || animator.ClipFps < clip.fps))
                        {
                            animator.Play(clip, 0f, pending.clipFps, true);
                            EnemyChildPlayback.Seek(animator, frame, false);
                        }
                        else if (Mathf.Abs(animator.CurrentFrame - frame) > EnemySubPartsFrameTolerance
                            || (pending.clipFps > 0f && pending.clipFps <= 0.001f && animator.ClipFps != pending.clipFps
                                && animator.CurrentFrame != frame))
                            EnemyChildPlayback.Seek(animator, frame, true);
                        animator.ClipFps = pending.clipFps;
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
            if (partsState.enemySubPartViews.Count > enemyStates.Count + 16)
            {
                partsState.enemySubPartsScratchIds.Clear();
                foreach (KeyValuePair<int, SubPartView> kv in partsState.enemySubPartViews)
                    if (!enemyStates.ContainsKey(kv.Key)) partsState.enemySubPartsScratchIds.Add(kv.Key);
                for (int i = 0; i < partsState.enemySubPartsScratchIds.Count; i++)
                    partsState.enemySubPartViews.Remove(partsState.enemySubPartsScratchIds[i]);
                partsState.enemySubPartsScratchIds.Clear();
            }
            if (partsState.enemySubPartsAppliedSeq.Count > enemyStates.Count * 2 + 16)
            {
                partsState.enemySubPartsScratchKeys.Clear();
                foreach (KeyValuePair<long, uint> kv in partsState.enemySubPartsAppliedSeq)
                {
                    int id = (int)(kv.Key >> 1);
                    if (!enemyStates.ContainsKey(id)) partsState.enemySubPartsScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < partsState.enemySubPartsScratchKeys.Count; i++)
                    partsState.enemySubPartsAppliedSeq.Remove(partsState.enemySubPartsScratchKeys[i]);
                partsState.enemySubPartsScratchKeys.Clear();
            }
        }

        // ===== #77 尾巴：子弹王侍从的权杖相位（0xC3 part 2）=====

        // 解析/缓存权杖：优先序列化字段 BulletKingToadieController.scepterAnimator（两端同一来源，
        // 不靠名字猜挂点），名字只做兜底核对；解析不到下一拍重试，不伪造挂点（#203 失败条）。
        private bool BindToadieScepterView(int id, AIActor actor, out ToadieScepterView view)
        {
            view = null;
            if (actor == null) return false;
            ToadieScepterView cached;
            if (partsState.toadieScepterViews.TryGetValue(id, out cached) && cached != null
                && ReferenceEquals(cached.actor, actor) && cached.scepter != null
                && cached.animator != null && cached.sprite != null)
            {
                view = cached;
                return true;
            }
            ToadieScepterView fresh = new ToadieScepterView();
            fresh.actor = actor;
            tk2dSpriteAnimator animator = null;
            try
            {
                BulletKingToadieController controller = actor.GetComponent<BulletKingToadieController>();
                if (controller != null) animator = controller.scepterAnimator;
            }
            catch (Exception) { animator = null; }
            if (animator == null)
            {
                Transform named = FindEnemySubPartChild(actor.transform, EnemySubPartsWire.ToadieScepterPath);
                if (named != null)
                {
                    try { animator = named.GetComponent<tk2dSpriteAnimator>(); }
                    catch (Exception) { animator = null; }
                }
            }
            if (animator == null)
            {
                enemySubPartsResolveFailed++;
                return false;
            }
            fresh.animator = animator;
            fresh.scepter = animator.transform;
            try { fresh.sprite = animator.sprite; }
            catch (Exception) { fresh.sprite = null; }
            if (fresh.sprite == null && fresh.scepter != null)
            {
                try { fresh.sprite = fresh.scepter.GetComponent<tk2dBaseSprite>(); }
                catch (Exception) { fresh.sprite = null; }
            }
            if (fresh.scepter == null || fresh.sprite == null)
            {
                enemySubPartsResolveFailed++;
                return false;
            }
            fresh.lastSeenAt = Time.unscaledTime;
            partsState.toadieScepterViews[id] = fresh;
            view = fresh;
            return true;
        }

        // 主机：每拍发一条 part 2 记录（clip 名 hash + frame + spriteId + 局部变换 + 可见性）。
        // 权杖一旦被 DropScepter reparent 到 SpawnManager.VFX，本轨道立刻停采——落地后的可见性
        // 与 scepter_drop 由 0xCE 通道负责，两条通道不交叉（裁定②）。
        private void QueueToadieScepterRecord(int id, AIActor actor)
        {
            ToadieScepterView view;
            if (!BindToadieScepterView(id, actor, out view))
            {
                enemySubPartsMissing++;
                return;
            }
            if (view.stopped || view.scepter == null) return;
            if (view.scepter.parent != actor.transform)
            {
                view.stopped = true;
                partsState.toadieSceptersStopped++;
                if (partsState.enemySubPartsLogLines < EnemySubPartsLogCap)
                    LogBoth("ENEMY-SUB-PARTS toadie-scepter stopped id=" + id + " reason=reparent");
                return;
            }
            tk2dSpriteAnimator animator = view.animator;
            if (animator == null) { enemySubPartsMissing++; return; }
            if (partsState.enemySubPartsQueued >= EnemySubPartsWire.MaxRecords) FlushEnemySubPartsBatch();
            EnemySubPartsWire.Record record = GetEnemySubPartRecord(partsState.enemySubPartsQueued);
            record.id = (ushort)id;
            record.part = EnemySubPartsWire.PartToadieScepter;
            record.clipFps = 0f;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            bool clipPresent = clip != null && clip.frames != null && clip.frames.Length > 0 && clip.name != null;
            int frame = 0;
            if (clipPresent) frame = Mathf.Clamp(animator.CurrentFrame, 0, clip.frames.Length - 1);
            bool visible = false;
            try
            {
                visible = view.sprite.renderer != null && view.sprite.renderer.enabled
                    && view.sprite.gameObject.activeInHierarchy;
            }
            catch (Exception) { visible = false; }
            record.flags = (byte)(EnemySubPartsWire.FlagSpritePresent
                | (clipPresent ? EnemySubPartsWire.FlagClipPresent : 0)
                | (clipPresent && animator.Playing ? EnemySubPartsWire.FlagPlaying : 0)
                | (visible ? EnemySubPartsWire.FlagVisible : 0));
            record.clipKey = clipPresent ? EnemySubPartsWire.Key(clip.name) : 0u;
            record.frame = (ushort)frame;
            record.spriteId = (ushort)Math.Max(0, Math.Min(65535, view.sprite.spriteId));
            FillEnemySubPartTransform(record, view.scepter);
            view.seq++;
            record.seq = view.seq;
            partsState.enemySubPartsQueued++;
            partsState.toadieSceptersSent++;
        }

        // 客机：part 2 记录进独立的有界 pending（时间窗与既有 pending 一致）。
        private void AcceptToadieScepterRecord(EnemySubPartsWire.Record record)
        {
            int id = record.id;
            if (record.seq == 0)
            {
                enemySubPartsInvalid++;
                return;
            }
            uint lastApplied;
            if (partsState.toadieScepterAppliedSeq.TryGetValue(id, out lastApplied)
                && !IsEnemySampleNewer(record.seq, lastApplied))
            {
                enemySubPartsStaleSeq++;
                return;
            }
            PendingSubPart existing;
            if (partsState.toadieScepterPending.TryGetValue(id, out existing))
            {
                if (!IsEnemySampleNewer(record.seq, existing.seq))
                {
                    enemySubPartsStaleSeq++;
                    return;
                }
            }
            else if (partsState.toadieScepterPending.Count >= ToadieScepterPendingMax)
            {
                enemySubPartsPendingDropped++;
                return;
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
            partsState.toadieScepterPending[id] = pending;
        }

        private void TickToadieScepterParts()
        {
            if (!IsClient) return;
            if (partsState.toadieScepterPending.Count > 0)
            {
                partsState.enemySubPartsScratchIds.Clear();
                foreach (KeyValuePair<int, PendingSubPart> kv in partsState.toadieScepterPending)
                    partsState.enemySubPartsScratchIds.Add(kv.Key);
                for (int i = 0; i < partsState.enemySubPartsScratchIds.Count; i++)
                {
                    int id = partsState.enemySubPartsScratchIds[i];
                    PendingSubPart pending;
                    if (!partsState.toadieScepterPending.TryGetValue(id, out pending)) continue;
                    if (ApplyToadieScepterPart(id, pending)) partsState.toadieScepterPending.Remove(id);
                    else if (Time.unscaledTime >= pending.until)
                    {
                        partsState.toadieScepterPending.Remove(id);
                        enemySubPartsPendingDropped++;
                    }
                }
                partsState.enemySubPartsScratchIds.Clear();
            }
            PruneStaleToadieScepters();
        }

        private bool ApplyToadieScepterPart(int id, PendingSubPart pending)
        {
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null) return false;
            ToadieScepterView view;
            if (!BindToadieScepterView(id, state.actor, out view)) return false;
            if (view.scepter == null) return false;
            // 本端已经先收到 0xCE 并让权杖落地：不再把它拽回侍从身上（两条通道不交叉）。
            if (view.scepter.parent != state.actor.transform)
            {
                partsState.toadieSceptersDetached++;
                partsState.toadieScepterAppliedSeq[id] = pending.seq;
                return true;
            }
            bool clipPresent = (pending.flags & EnemySubPartsWire.FlagClipPresent) != 0;
            if (clipPresent && view.animator != null)
            {
                tk2dSpriteAnimationClip clip = FindEnemySubPartClip(view.animator, pending.clipKey);
                if (clip == null || clip.frames == null || clip.frames.Length == 0)
                {
                    partsState.toadieSceptersClipMissing++;
                    enemySubPartsClipMissing++;
                }
                else
                {
                    if (!view.animator.enabled)
                    {
                        try { view.animator.enabled = true; enemySubPartsAnimatorEnabled++; }
                        catch (Exception) { }
                    }
                    int frame = Mathf.Clamp((int)pending.frame, 0, clip.frames.Length - 1);
                    try
                    {
                        // 与 vfx 轨道同一容差口径：换 clip 用 Play，同 clip 帧差 >2 才 SetFrame。
                        if (view.animator.CurrentClip != clip)
                            view.animator.Play(clip, frame / (clip.fps > 0f ? clip.fps : 1f), 0f);
                        else if (EnemyChildPlayback.Drift(view.animator.CurrentFrame, frame, clip) > EnemySubPartsFrameTolerance)
                            EnemyChildPlayback.Seek(view.animator, frame, true);
                    }
                    catch (Exception) { partsState.toadieSceptersClipMissing++; }
                }
            }
            if (view.sprite.renderer != null)
                view.sprite.renderer.enabled = (pending.flags & EnemySubPartsWire.FlagVisible) != 0;
            ApplyEnemySubPartTransform(view.scepter, pending);
            view.lastSeenAt = Time.unscaledTime;
            partsState.toadieScepterAppliedSeq[id] = pending.seq;
            partsState.toadieSceptersApplied++;
            enemySubPartsApplied++;
            return true;
        }

        // 有界陈旧清理（裁定③）：既收不到该权杖记录、parent 又已不是 actor 根（或实体已退场），
        // 超过 ToadieScepterStaleSeconds 就清掉本端视图与已应用 seq；只清视图，不销毁任何对象，
        // 因此落地后的权杖仍由 0xCE 通道负责显示。
        private void PruneStaleToadieScepters()
        {
            if (partsState.toadieScepterViews.Count == 0 && partsState.toadieScepterAppliedSeq.Count == 0) return;
            float now = Time.unscaledTime;
            partsState.enemySubPartsScratchIds.Clear();
            foreach (KeyValuePair<int, ToadieScepterView> kv in partsState.toadieScepterViews)
            {
                ToadieScepterView view = kv.Value;
                if (view == null)
                {
                    partsState.enemySubPartsScratchIds.Add(kv.Key);
                    continue;
                }
                AIActor actor = null;
                EnemyState state;
                if (enemyStates.TryGetValue(kv.Key, out state) && state != null) actor = state.actor;
                bool detached = view.scepter == null || actor == null || view.scepter.parent != actor.transform;
                if (detached && now - view.lastSeenAt >= ToadieScepterStaleSeconds)
                    partsState.enemySubPartsScratchIds.Add(kv.Key);
            }
            for (int i = 0; i < partsState.enemySubPartsScratchIds.Count; i++)
            {
                int id = partsState.enemySubPartsScratchIds[i];
                partsState.toadieScepterViews.Remove(id);
                partsState.toadieScepterAppliedSeq.Remove(id);
                partsState.toadieSceptersStale++;
                if (partsState.enemySubPartsLogLines < EnemySubPartsLogCap)
                    LogBoth("ENEMY-SUB-PARTS toadie-scepter stale-cleared id=" + id
                        + " after=" + ToadieScepterStaleSeconds);
            }
            partsState.enemySubPartsScratchIds.Clear();
            if (partsState.toadieScepterAppliedSeq.Count > enemyStates.Count * 2 + 16)
            {
                foreach (KeyValuePair<int, uint> kv in partsState.toadieScepterAppliedSeq)
                    if (!enemyStates.ContainsKey(kv.Key)) partsState.enemySubPartsScratchKeysToadie.Add(kv.Key);
                for (int i = 0; i < partsState.enemySubPartsScratchKeysToadie.Count; i++)
                    partsState.toadieScepterAppliedSeq.Remove(partsState.enemySubPartsScratchKeysToadie[i]);
                partsState.enemySubPartsScratchKeysToadie.Clear();
            }
        }

        private void LogEnemySubParts()
        {
            if (partsState.enemySubPartsLogLines >= EnemySubPartsLogCap) return;
            partsState.enemySubPartsLogLines++;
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
                + " pending=" + partsState.enemySubPartsPending.Count
                + " pendingDropped=" + enemySubPartsPendingDropped
                + " resolveFailed=" + enemySubPartsResolveFailed
                + " toadieScepterSent=" + partsState.toadieSceptersSent
                + " toadieScepterApplied=" + partsState.toadieSceptersApplied
                + " toadieScepterStopped=" + partsState.toadieSceptersStopped
                + " toadieScepterDetached=" + partsState.toadieSceptersDetached
                + " toadieScepterStale=" + partsState.toadieSceptersStale
                + " toadieScepterClipMissing=" + partsState.toadieSceptersClipMissing);
        }
    }
}
