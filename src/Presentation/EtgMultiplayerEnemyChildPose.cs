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
    public partial class EtgMultiplayerPlugin
    {
        private const float EnemyChildAnimationSampleInterval = 0.1f;
        private const float EnemyChildAnimationLogSeconds = 10f;
        private const int EnemyChildAnimationLogCap = 24;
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

        internal sealed class EnemyChildAnimationState
        {
            internal readonly EnemyChildAnimation Engine;

            internal EnemyChildAnimationState()
            {
                Engine = new EnemyChildAnimation(this);
            }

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
                if (!childAnimationState.Engine.BindEnemyChildAnimationView(entry.Key, state.actor, out view, ref childAnimationMissing)) continue;
                if (childAnimationState.enemyChildAnimationQueued >= EnemyChildAnimationWire.MaxRecords)
                    FlushEnemyChildAnimationBatch();
                childAnimationState.Engine.QueueEnemyChildAnimationRecord((ushort)entry.Key, view);
            }
            FlushEnemyChildAnimationBatch();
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
                    childAnimationState.Engine.CommitEnemyChildAnimationHost(childAnimationState.enemyChildAnimationBatch[start + i]);
                childAnimationSent += count;
                start += count;
            }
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
                    childAnimationState.Engine.StorePendingEnemyChildAnimation(record);
                    continue;
                }
                ApplyEnemyChildAnimationRecord(record.id, state.actor, record, key);
            }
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
            if (!childAnimationState.Engine.BindEnemyChildAnimationView(id, actor, out view, ref childAnimationMissing))
            {
                childAnimationMissing++;
                return;
            }
            bool clipResolved = childAnimationState.Engine.ApplyEnemyChildAnimation(view, record, ref childAnimationClipResolved,
                ref childAnimationClipUnresolved, ref childAnimationAnimatorEnabled);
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

        private void ResetEnemyChildAnimationState()
        {
            childAnimationState.Engine.ResetEnemyChildAnimationState();
        }

        internal static bool ChildAnimationSampleNewer(uint incoming, uint previous)
        {
            return IsEnemySampleNewer(incoming, previous);
        }

        internal static bool ChildAnimationLoopValid(tk2dSpriteAnimationClip clip)
        {
            return IsReplicaLoopSectionStartValid(clip);
        }

        private const float EnemyChildPoseSampleInterval = 0.1f;
        private const int EnemyChildPoseFrameDriftMax = 2;
        private const float EnemyChildPoseNudgeSeconds = 0.2f;
        private const int EnemyChildPoseMaxViews = 512;
        private const float EnemyChildPoseLogSeconds = 10f;
        private const int EnemyChildPoseLogCap = 24;

        private sealed class ChildPoseView
        {
            public AIActor actor;
            public Transform vfx;
            public Transform spark;
            public tk2dSpriteAnimator vfxAnimator;
            public tk2dBaseSprite vfxSprite;
            public MonoBehaviour sparkDoer;
            public uint vfxSeq;
            public uint sparkSeq;
        }

        // 客机最后应用值：driver 通过反射读 `enemyChildPoseApplied` 作为 C2 的"新通道应用"证据。
        public sealed class AppliedChildPose
        {
            public ushort id;
            public uint childHash;
            public uint clipHash;
            public ushort frame;
            public short x;
            public short y;
            public byte flags;
            public uint seq;
            public float wall;
            public bool clipResolved;
        }

        private sealed class EnemyChildPoseState
        {
            internal readonly Dictionary<int, ChildPoseView> enemyChildPoseViews = new Dictionary<int, ChildPoseView>();
            internal readonly Dictionary<long, AppliedChildPose> enemyChildPoseApplied = new Dictionary<long, AppliedChildPose>();
            internal readonly Dictionary<long, uint> enemyChildPoseAppliedSeq = new Dictionary<long, uint>();
            internal readonly Dictionary<long, float> enemyChildPoseNudgeAt = new Dictionary<long, float>();
            internal readonly List<EnemyChildPoseWire.Record> enemyChildPoseBatch = new List<EnemyChildPoseWire.Record>();
            internal readonly EnemyChildPoseWire.Record enemyChildPoseScratch = new EnemyChildPoseWire.Record();
            internal readonly List<int> enemyChildPoseScratchIds = new List<int>();
            internal readonly List<long> enemyChildPoseScratchKeys = new List<long>();
            internal float enemyChildPoseLastSample;
            internal float enemyChildPoseLogAt;
            internal int enemyChildPoseQueued;
            internal long childPoseLogLines;
        }

        private readonly EnemyChildPoseState childPoseState = new EnemyChildPoseState();
        private long childPoseSent, childPoseReceived, childPoseDrops, childPoseStale;
        private long childPoseInvalid, childPoseMissing, childPoseApplied;
        private long childClipResolved, childClipUnresolved, childAnimatorEnabled, childSparkToggles;

        private static Transform FindEnemyChildPoseChild(Transform root, string path)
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

        private MonoBehaviour FindSimpleSparksDoer(Transform child)
        {
            if (child == null) return null;
            try { return child.GetComponent("SimpleSparksDoer") as MonoBehaviour; }
            catch (Exception) { return null; }
        }

        // 解析/缓存 vfx（tk2dSpriteAnimator + tk2dBaseSprite）与 spark（SimpleSparksDoer）。
        // vfx 必需；spark 缺失时只少一路采样，不臆造挂点、不退化成根动画器。
        private bool BindEnemyChildPoseView(int id, AIActor actor, out ChildPoseView view)
        {
            view = null;
            if (actor == null) return false;
            ChildPoseView cached;
            if (childPoseState.enemyChildPoseViews.TryGetValue(id, out cached) && cached != null
                && ReferenceEquals(cached.actor, actor) && cached.vfx != null && cached.vfxAnimator != null)
            {
                view = cached;
                return true;
            }
            ChildPoseView fresh = new ChildPoseView();
            fresh.actor = actor;
            fresh.vfx = FindEnemyChildPoseChild(actor.transform, EnemyChildPoseWire.VfxPath);
            fresh.spark = FindEnemyChildPoseChild(actor.transform, EnemyChildPoseWire.SparkPath);
            if (fresh.vfx != null)
            {
                try { fresh.vfxAnimator = fresh.vfx.GetComponent<tk2dSpriteAnimator>(); }
                catch (Exception) { fresh.vfxAnimator = null; }
                if (fresh.vfxAnimator == null)
                {
                    try
                    {
                        AIAnimator ai = fresh.vfx.GetComponent<AIAnimator>();
                        if (ai != null) fresh.vfxAnimator = ai.spriteAnimator;
                    }
                    catch (Exception) { fresh.vfxAnimator = null; }
                }
                try { fresh.vfxSprite = fresh.vfx.GetComponent<tk2dBaseSprite>(); }
                catch (Exception) { fresh.vfxSprite = null; }
                if (fresh.vfxSprite == null && fresh.vfxAnimator != null) fresh.vfxSprite = fresh.vfxAnimator.sprite;
            }
            fresh.sparkDoer = FindSimpleSparksDoer(fresh.spark);
            if (fresh.vfx == null || fresh.vfxAnimator == null)
            {
                childPoseMissing++;
                return false;
            }
            if (childPoseState.enemyChildPoseViews.Count < EnemyChildPoseMaxViews) childPoseState.enemyChildPoseViews[id] = fresh;
            view = fresh;
            return true;
        }

        private EnemyChildPoseWire.Record GetEnemyChildPoseRecord(int index)
        {
            while (childPoseState.enemyChildPoseBatch.Count <= index) childPoseState.enemyChildPoseBatch.Add(new EnemyChildPoseWire.Record());
            return childPoseState.enemyChildPoseBatch[index];
        }

        // 主机：与 0x10 同节拍，对 alive 里每个注册实体发 vfx + spark 两条记录。
        private void BroadcastEnemyChildPose(List<KeyValuePair<int, EnemyState>> alive)
        {
            // 计时用墙钟差而不是累加每帧 delta：本方法每 0.1 s 才被调一次（下面是采样节流），
            // 累加 delta 只按调用次数累计 ≈0.016 s/次 ⇒ 10 s 的门要 600 次调用（真正 60 s），
            // 短窗口里这行汇总从来没打出来过（#194 之前所有 0x1xx 窗口都没有该行）。
            if (Time.unscaledTime >= childPoseState.enemyChildPoseLogAt)
            {
                childPoseState.enemyChildPoseLogAt = Time.unscaledTime + EnemyChildPoseLogSeconds;
                LogEnemyChildPose();
            }
            if (!sessionStarted || alive == null || alive.Count == 0) return;
            if (Time.unscaledTime - childPoseState.enemyChildPoseLastSample < EnemyChildPoseSampleInterval) return;
            childPoseState.enemyChildPoseLastSample = Time.unscaledTime;
            childPoseState.enemyChildPoseQueued = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                EnemyState state = alive[i].Value;
                if (state == null || state.actor == null) continue;
                if (!EnemyChildPoseWire.IsRegisteredGuid(state.guid)) continue;
                if (state.floor != hostFloorCounter) continue;
                ChildPoseView view;
                if (!BindEnemyChildPoseView(alive[i].Key, state.actor, out view)) continue;
                QueueEnemyChildPoseRecord((ushort)alive[i].Key, EnemyChildPoseWire.VfxPath, view);
                if (view.sparkDoer != null) QueueEnemyChildPoseRecord((ushort)alive[i].Key, EnemyChildPoseWire.SparkPath, view);
            }
            FlushEnemyChildPoseBatch();
        }

        private void QueueEnemyChildPoseRecord(ushort id, string childName, ChildPoseView view)
        {
            if (childPoseState.enemyChildPoseQueued >= EnemyChildPoseWire.MaxRecords) FlushEnemyChildPoseBatch();
            EnemyChildPoseWire.Record record = GetEnemyChildPoseRecord(childPoseState.enemyChildPoseQueued);
            record.id = id;
            record.childHash = EnemyChildPoseWire.HashText(childName);
            record.flags = 0;
            if (childName == EnemyChildPoseWire.VfxPath)
            {
                Transform child = view.vfx;
                tk2dSpriteAnimator animator = view.vfxAnimator;
                tk2dSpriteAnimationClip clip = animator == null ? null : animator.CurrentClip;
                bool clipPresent = IsReplicaLoopSectionStartValid(clip) && clip.name != null;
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
            childPoseState.enemyChildPoseQueued++;
        }

        private static void FillEnemyChildPoseTransform(EnemyChildPoseWire.Record record, Transform child)
        {
            Vector3 localPosition = child.localPosition;
            record.x = EnemyChildPoseWire.QuantizePosition(localPosition.x);
            record.y = EnemyChildPoseWire.QuantizePosition(localPosition.y);
        }

        private void FlushEnemyChildPoseBatch()
        {
            int queued = childPoseState.enemyChildPoseQueued;
            childPoseState.enemyChildPoseQueued = 0;
            int start = 0;
            while (start < queued)
            {
                int count = Math.Min(EnemyChildPoseWire.MaxRecords, queued - start);
                byte[] packet = EnemyChildPoseWire.Build(ProtocolRevision, childPoseState.enemyChildPoseBatch, start, count);
                if (packet == null) break;
                if (!BroadcastWorldPacket(packet)) break;   // 会话未开：不留账，下一拍重来
                for (int i = 0; i < count; i++) CommitEnemyChildPoseHost(childPoseState.enemyChildPoseBatch[start + i]);
                childPoseSent += count;
                start += count;
            }
        }

        private void CommitEnemyChildPoseHost(EnemyChildPoseWire.Record record)
        {
            ChildPoseView view;
            if (!childPoseState.enemyChildPoseViews.TryGetValue(record.id, out view) || view == null) return;
            if (record.childHash == EnemyChildPoseWire.HashText(EnemyChildPoseWire.VfxPath)) view.vfxSeq = record.seq;
            else view.sparkSeq = record.seq;
        }

        // 客机：Validate 后逐条应用（seq 逐实体逐轨道拒乱序；复制体未到就丢弃，下一拍重发补回）。
        private void HandleEnemyChildPose(byte[] data)
        {
            if (!IsClient) return;
            if (!EnemyChildPoseWire.Validate(data, ProtocolRevision))
            {
                childPoseInvalid++;
                return;
            }
            int count = data[EnemyChildPoseWire.CountOffset];
            for (int i = 0; i < count; i++)
            {
                EnemyChildPoseWire.Record record = childPoseState.enemyChildPoseScratch;
                if (!EnemyChildPoseWire.ReadRecord(data, i, record))
                {
                    childPoseInvalid++;
                    continue;
                }
                childPoseReceived++;
                long key = ((long)record.id << 32) | record.childHash;
                uint lastApplied;
                if (childPoseState.enemyChildPoseAppliedSeq.TryGetValue(key, out lastApplied)
                    && !IsEnemySampleNewer(record.seq, lastApplied))
                {
                    childPoseStale++;
                    continue;
                }
                EnemyState state;
                if (!enemyStates.TryGetValue(record.id, out state) || state == null || state.actor == null)
                {
                    childPoseDrops++;
                    continue;
                }
                ChildPoseView view;
                if (!BindEnemyChildPoseView(record.id, state.actor, out view))
                {
                    childPoseMissing++;
                    continue;
                }
                bool clipResolved = ApplyEnemyChildPose(view, record);
                childPoseState.enemyChildPoseAppliedSeq[key] = record.seq;
                AppliedChildPose applied = new AppliedChildPose();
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
                childPoseState.enemyChildPoseApplied[key] = applied;
                childPoseApplied++;
            }
        }

        private bool ApplyEnemyChildPose(ChildPoseView view, EnemyChildPoseWire.Record record)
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
                        if (enabled) childAnimatorEnabled++;
                    }
                    catch (Exception) { }
                }
                if (record.clipHash != 0u && animator != null)
                {
                    if (!playable)
                    {
                        childClipUnresolved++;
                    }
                    else
                    {
                        childClipResolved++;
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
                                EnemyState state;
                                if (waking && enemyStates.TryGetValue(record.id, out state) && state.actor == view.actor)
                                    waking = state.visible;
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
                                        || !childPoseState.enemyChildPoseNudgeAt.TryGetValue(key, out lastNudge)
                                        || Time.unscaledTime - lastNudge >= EnemyChildPoseNudgeSeconds)
                                    {
                                        childPoseState.enemyChildPoseNudgeAt[key] = Time.unscaledTime;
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
                        catch (Exception) { childClipUnresolved++; }
                    }
                }
                if (renderer != null) ApplyEnemyChildVisibility(record.id, view.actor, renderer, visible);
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
                            childSparkToggles++;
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

        // 客机：每帧推进一次（汇总行挂在这里而不是收包处 —— 记录是"变化即发"，一具敌人
        // 安静下来就没有新包，收包处的门会一直不打）。
        private void TickEnemyChildPoseClient()
        {
            if (!IsClient) return;
            if (Time.unscaledTime >= childPoseState.enemyChildPoseLogAt)
            {
                childPoseState.enemyChildPoseLogAt = Time.unscaledTime + EnemyChildPoseLogSeconds;
                LogEnemyChildPose();
            }
            PruneEnemyChildPoseViews();
        }

        // 实体退场/复用后视图与已应用表就没有意义了：只在表显著大于当前敌人数时扫一次。
        private void PruneEnemyChildPoseViews()
        {
            if (childPoseState.enemyChildPoseViews.Count > enemyStates.Count + 16)
            {
                childPoseState.enemyChildPoseScratchIds.Clear();
                foreach (KeyValuePair<int, ChildPoseView> kv in childPoseState.enemyChildPoseViews)
                    if (!enemyStates.ContainsKey(kv.Key)) childPoseState.enemyChildPoseScratchIds.Add(kv.Key);
                for (int i = 0; i < childPoseState.enemyChildPoseScratchIds.Count; i++)
                    childPoseState.enemyChildPoseViews.Remove(childPoseState.enemyChildPoseScratchIds[i]);
                childPoseState.enemyChildPoseScratchIds.Clear();
            }
            if (childPoseState.enemyChildPoseApplied.Count > enemyStates.Count * 2 + 16)
            {
                childPoseState.enemyChildPoseScratchKeys.Clear();
                foreach (KeyValuePair<long, AppliedChildPose> kv in childPoseState.enemyChildPoseApplied)
                {
                    int id = (int)(kv.Key >> 32);
                    if (!enemyStates.ContainsKey(id)) childPoseState.enemyChildPoseScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < childPoseState.enemyChildPoseScratchKeys.Count; i++)
                    childPoseState.enemyChildPoseApplied.Remove(childPoseState.enemyChildPoseScratchKeys[i]);
                childPoseState.enemyChildPoseScratchKeys.Clear();
            }
        }

        // ClearEnemies() 的同一节点：清掉对已不存在的实体持有的子相位状态。
        private void ClearEnemyChildPoseState()
        {
            childPoseState.enemyChildPoseViews.Clear();
            childPoseState.enemyChildPoseApplied.Clear();
            childPoseState.enemyChildPoseAppliedSeq.Clear();
            childPoseState.enemyChildPoseNudgeAt.Clear();
        }

        private void LogEnemyChildPose()
        {
            if (childPoseState.childPoseLogLines >= EnemyChildPoseLogCap) return;
            childPoseState.childPoseLogLines++;
            LogBoth("ENEMY-CHILD-POSE sent=" + childPoseSent
                + " rx=" + childPoseReceived
                + " applied=" + childPoseApplied
                + " invalid=" + childPoseInvalid
                + " stale=" + childPoseStale
                + " drops=" + childPoseDrops
                + " missing=" + childPoseMissing
                + " clipResolved=" + childClipResolved
                + " clipUnresolved=" + childClipUnresolved
                + " animatorEnabled=" + childAnimatorEnabled
                + " sparkToggles=" + childSparkToggles);
        }
    }
}
