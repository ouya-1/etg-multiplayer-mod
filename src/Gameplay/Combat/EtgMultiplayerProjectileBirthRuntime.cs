using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ==================================================================
        // #248 出生组：发送帧批/flush/封口；接收账本接线/prepare/commit/清理/TRACE/计数
        // ==================================================================
        private static double BirthGroupNowMs()
        {
            return System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex)
        {
            if (!birthGroupTrace) return;
            BirthGroupTraceRow row = new BirthGroupTraceRow();
            row.stage = stage;
            row.frame = Time.frameCount;
            row.id = id;
            row.groupKey = groupKey;
            row.ordinal = ordinal;
            row.total = total;
            row.chunkIndex = chunkIndex;
            row.time = Time.unscaledTime;
            projectilesState.birthGroupTraceRows[projectilesState.birthGroupTraceHead] = row;
            projectilesState.birthGroupTraceHead++;
            if (projectilesState.birthGroupTraceHead >= BirthGroupTraceCapacity) projectilesState.birthGroupTraceHead = 0;
            if (projectilesState.birthGroupTraceCount < BirthGroupTraceCapacity) projectilesState.birthGroupTraceCount++;
        }

        // 发送端捕获快照：记录 52B 字节 + captureMillis，入当前帧批；不即时广播（同帧末 flush）。
        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis)
        {
            if (state == null) return;
            if (projectilesState.birthBatchMembers.Count >= BirthGroupPolicy.MaxGroupMembers)
            {
                // A duplicate of the 512th member is not a new sub-batch.
                if (state.birthBatchPending) return;
                // F17：一帧 >512 按捕获序拆子批（先 flush 当前子批），不截断/不减弹。
                projectilesState.birthGroupOversizeSplits++;
                FlushBirthGroupBatch(false);
            }
            if (!projectilesState.birthBatchPlan.TryAdd(state.id, captureMillis, true)) return;
            int ordinal = projectilesState.birthBatchMembers.Count;
            BirthBatchMember member = projectilesState.birthSlots[ordinal];
            if (member == null) projectilesState.birthSlots[ordinal] = member = new BirthBatchMember();
            member.id = state.id;
            member.ordinal = ordinal;
            member.captureFrame = Time.frameCount;
            member.captureMillis = captureMillis;
            WriteProjectileRecord(member.record, 0, state);
            projectilesState.birthBatchMembers.Add(member);
            state.birthBatchPending = true;
            BirthGroupTraceRecord(BirthGroupTraceRow.StageCapture, state.id, projectilesState.birthBatchPlan.BatchKey,
                member.ordinal, projectilesState.birthBatchMembers.Count, -1);
        }

        // 帧尾 flush：成员包（22 记录/包，共用批源时刻）+ 16B count=0 封口（不占 projectileSequence）。
        // 失败整组放弃、不重试（避免序号已消耗导致成员首见序号漂移），成员交下一 tick 普通包。
        private bool FlushBirthGroupBatch(bool fallback)
        {
            if (birthGroupOff || projectilesState.birthBatchMembers.Count == 0) return false;
            if (fallback) projectilesState.birthGroupFallbackFlushes++;
            double started = BirthGroupNowMs();
            projectilesState.scratchBirthBatchMembers.Clear();
            for (int i = 0; i < projectilesState.birthBatchMembers.Count; i++)
            {
                BirthBatchMember member = projectilesState.birthBatchMembers[i];
                NetworkProjectile live;
                if (!projectilesState.hostProjectiles.TryGetValue(member.id, out live) || live.projectile == null) continue;
                projectilesState.scratchBirthBatchMembers.Add(member);
            }
            int total = projectilesState.scratchBirthBatchMembers.Count;
            uint batchKey = projectilesState.birthBatchPlan.BatchKey;
            bool ok = total > 0;
            int packets = 0;
            int bytes = 0;
            if (ok)
            {
                int chunks = (total + MaxProjectileSnapshotRecords - 1) / MaxProjectileSnapshotRecords;
                for (int chunk = 0; chunk < chunks && ok; chunk++)
                {
                    int start = chunk * MaxProjectileSnapshotRecords;
                    int count = total - start;
                    if (count > MaxProjectileSnapshotRecords) count = MaxProjectileSnapshotRecords;
                    byte[] packet = ProjectileChunkScratch(count);
                    ProjectileWire.WriteUInt32(packet, 0, Magic);
                    packet[4] = MsgProjectileSnapshot;
                    packet[5] = ProtocolRevision;
                    packet[6] = (byte)count;
                    packet[7] = ShotRecordLayout.BirthMemberPacket;
                    ProjectileWire.WriteUInt32(packet, 8, ++projectilesState.projectileSequence);
                    ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, batchKey);
                    for (int i = 0; i < count; i++)
                    {
                        BirthBatchMember member = projectilesState.scratchBirthBatchMembers[start + i];
                        Array.Copy(member.record, 0, packet, ProjectileHeaderSize + i * ProjectileRecordSize,
                            ProjectileRecordSize);
                        BirthGroupTraceRecord(BirthGroupTraceRow.StageSend, member.id, batchKey,
                            member.ordinal, total, chunk);
                    }
                    if (!BroadcastProjectilePacket(packet)) { ok = false; break; }
                    packets++;
                    bytes += packet.Length;
                }
                if (ok)
                {
                    if (projectilesState.birthBatchPlan.WriteSealPacket(projectilesState.birthGroupSealScratch, ProtocolRevision, total)
                        == BirthGroupPolicy.SealPacketSize && BroadcastProjectilePacket(projectilesState.birthGroupSealScratch))
                    {
                        projectilesState.birthGroupSealsSent++;
                        bytes += BirthGroupPolicy.SealPacketSize;
                    }
                    else ok = false;
                }
            }
            // 无论成败，成员的首发标记都要清掉（失败时交下一 tick 普通分包）。
            for (int i = 0; i < projectilesState.birthBatchMembers.Count; i++)
            {
                NetworkProjectile state;
                if (projectilesState.hostProjectiles.TryGetValue(projectilesState.birthBatchMembers[i].id, out state)) state.birthBatchPending = false;
            }
            if (ok)
            {
                projectilesState.birthGroupBatchesSent++;
                projectilesState.birthGroupMembersSent += total;
                projectilesState.birthGroupPacketsSent += packets;
                projectilesState.birthGroupBytesSent += bytes;
                if (total > projectilesState.birthGroupMaxBatch) projectilesState.birthGroupMaxBatch = total;
                double elapsed = BirthGroupNowMs() - started;
                if (elapsed > projectilesState.birthGroupLastBatchMillis) projectilesState.birthGroupLastBatchMillis = (float)elapsed;
            }
            else
            {
                projectilesState.birthGroupFlushFailures++;
                if (total > 0) projectilesState.birthGroupFlushAbandoned++;
            }
            projectilesState.birthBatchPlan.ResetBatch();
            projectilesState.birthBatchMembers.Clear();
            projectilesState.scratchBirthBatchMembers.Clear();
            return ok;
        }

        // 接收端封口分支（在形状门之后、ProfileEntityRecords/Observe/Classify 之前调用）。
        private void HandleBirthGroupSeal(byte[] packet)
        {
            uint groupKey;
            int total;
            if (!BirthGroupPolicy.TryDecodeSeal(packet, ProtocolRevision, out groupKey, out total))
            {
                projectilesState.birthGroupSealsRejected++;
                return;
            }
            projectilesState.birthGroupSealsReceived++;
            BirthGroupLedger.SealAction action = projectilesState.birthGroupLedger.NoteSeal(groupKey, total, Time.unscaledTime);
            if (action == BirthGroupLedger.SealAction.RejectedTotal
                || action == BirthGroupLedger.SealAction.RejectedStale
                || action == BirthGroupLedger.SealAction.RejectedInconsistent)
                projectilesState.birthGroupSealsRejected++;
            else if (action == BirthGroupLedger.SealAction.LateIgnored) projectilesState.birthGroupSealLateIgnored++;
        }

        // 接收端组处理（每帧在普通 pending pass 之前）：逐组决策 prepare/commit/释放/结束。
        private void TickBirthGroups()
        {
            float now = Time.unscaledTime;
            int frameCommitted = 0;
            // Pending members return immediately, even when admission is full.
            projectilesState.scratchEvictedMemberIds.Clear();
            projectilesState.birthGroupLedger.CopyEvictedMemberIds(projectilesState.scratchEvictedMemberIds);
            projectilesState.birthGroupLedger.ClearEvictedMemberIds();
            for (int i = 0; i < projectilesState.scratchEvictedMemberIds.Count; i++)
            {
                uint id = projectilesState.scratchEvictedMemberIds[i];
                NetworkProjectile state;
                if (projectilesState.pendingProjectiles.TryGetValue(id, out state) && state != null
                    && state.birthGroupKey != 0u && !projectilesState.birthGroupLedger.IsPending(state.birthGroupKey, id))
                    state.birthGroupKey = 0u;
            }
            // Eviction closes collection, not the group accounting. Drain FIFO
            // ahead of open groups, sharing their exact admission and frame budget.
            projectilesState.scratchBirthGroupKeys.Clear();
            projectilesState.birthGroupLedger.CopyEvictedGroupKeys(projectilesState.scratchBirthGroupKeys);
            for (int i = 0; i < projectilesState.scratchBirthGroupKeys.Count; i++)
            {
                if (frameCommitted >= BirthGroupPolicy.CommitWindowPerFrame) break;
                CommitBirthGroupMembers(projectilesState.scratchBirthGroupKeys[i], now, true, ref frameCommitted);
            }
            projectilesState.scratchBirthGroupKeys.Clear();
            projectilesState.birthGroupLedger.CopyOpenGroupKeys(projectilesState.scratchBirthGroupKeys);
            for (int i = 0; i < projectilesState.scratchBirthGroupKeys.Count; i++)
            {
                uint key = projectilesState.scratchBirthGroupKeys[i];
                BirthGroupLedger.GroupDecision decision = projectilesState.birthGroupLedger.DecideGroup(key, now);
                if (decision == BirthGroupLedger.GroupDecision.Absent
                    || decision == BirthGroupLedger.GroupDecision.WaitOlder) continue;
                if (decision == BirthGroupLedger.GroupDecision.WaitSeal
                    || decision == BirthGroupLedger.GroupDecision.WaitMissing
                    || decision == BirthGroupLedger.GroupDecision.ContinuePrepare)
                {
                    int preparedNow = PrepareBirthGroupMembers(key, now);
                    decision = projectilesState.birthGroupLedger.DecideGroup(key, now);
                    if (preparedNow == 0 && decision != BirthGroupLedger.GroupDecision.CommitSameFrame
                        && decision != BirthGroupLedger.GroupDecision.CommitPartial
                        && decision != BirthGroupLedger.GroupDecision.CommitUnsealed) continue;
                }
                if (decision == BirthGroupLedger.GroupDecision.CommitSameFrame)
                    CommitBirthGroupMembers(key, now, false, ref frameCommitted);
                else if (decision == BirthGroupLedger.GroupDecision.CommitPartial
                    || decision == BirthGroupLedger.GroupDecision.CommitUnsealed)
                    CommitBirthGroupMembers(key, now, true, ref frameCommitted);
            }
        }

        private int PrepareBirthGroupMembers(uint key, float now)
        {
            projectilesState.scratchBirthGroupMemberIds.Clear();
            projectilesState.birthGroupLedger.CopyGroupMemberIds(key, projectilesState.scratchBirthGroupMemberIds);
            int preparedNow = 0;
            for (int i = 0; i < projectilesState.scratchBirthGroupMemberIds.Count; i++)
            {
                uint id = projectilesState.scratchBirthGroupMemberIds[i];
                if (!projectilesState.birthGroupLedger.IsPending(key, id) || projectilesState.preparedProjectiles.ContainsKey(id)) continue;
                NetworkProjectile state;
                if (!projectilesState.pendingProjectiles.TryGetValue(id, out state) || state == null || state.birthGroupKey != key) continue;
                if (state.projectile != null) continue;
                if (projectilesState.removedProjectileIds.Contains(id))
                {
                    projectilesState.birthGroupLedger.NoteCommitTombstoned(key, id, now);
                    projectilesState.pendingProjectiles.Remove(id);
                    ReturnClientNetworkProjectile(state);
                    continue;
                }
                if (PrepareRemoteProjectile(state)) preparedNow++;
                else if (projectilesState.birthGroupLastCreateDeferred)
                {
                    // 创建配额不足：保留待 prepare 状态，下一帧继续（按组序，不插队）。
                    projectilesState.birthGroupPrepareSpreadFrames++;
                    break;
                }
                else if (state.birthGroupKey == key)
                {
                    // 模板缺失已单独释放；其他创建失败退回普通 pending。
                    ReleaseBirthGroupMember(state, false);
                }
            }
            return preparedNow;
        }

        private bool PrepareRemoteProjectile(NetworkProjectile state)
        {
            if (state == null || state.projectile != null) return false;
            projectilesState.birthGroupLastCreateDeferred = false;
            bool ok = CreateRemoteProjectileCore(state, true);
            if (!ok)
            {
                if (projectilesState.birthGroupLastCreateDeferred || state.birthGroupKey == 0u) return false;
                projectilesState.birthGroupPrepareFailures++;
                return false;
            }
            if (state.projectile == null)
            {
                // auditNoReplicaCreation 等环境开关：没有对象可 prepare，按失败处理。
                projectilesState.birthGroupPrepareFailures++;
                return false;
            }
            projectilesState.pendingProjectiles.Remove(state.id);
            projectilesState.birthGroupLedger.NotePrepared(state.birthGroupKey, state.id, Time.unscaledTime);
            BirthGroupTraceRecord(BirthGroupTraceRow.StagePrepare, state.id, state.birthGroupKey, 0, 0, 0);
            return true;
        }

        // 未 prepare/未提交成员释放回普通 pending：保留 state/id/已收样本，清除组键，由旧路径创建。
        private void ReleaseBirthGroupMember(NetworkProjectile state, bool templateDeferred)
        {
            if (state == null) return;
            uint key = state.birthGroupKey;
            if (key == 0u) return;
            state.birthGroupKey = 0u;
            if (templateDeferred) projectilesState.birthGroupLedger.NoteTemplateDeferred(key, state.id, Time.unscaledTime);
            else projectilesState.birthGroupLedger.NoteReleased(key, state.id, Time.unscaledTime);
        }

        private void CommitBirthGroupMembers(uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            if (!releaseUnprepared && !projectilesState.birthGroupLedger.GroupReceivedComplete(key)) return;
            bool nested = deferTier0LeaseFlush;
            deferTier0LeaseFlush = true;
            ReflectionTransportPeer queued;
            try
            {
                CommitBirthGroupBatch(key, now, releaseUnprepared, ref frameCommitted);
                queued = pendingTier0LeaseFlush;
            }
            finally
            {
                deferTier0LeaseFlush = nested;
                if (!nested) pendingTier0LeaseFlush = null;
            }
            // Only the client's current authority can receive lease queries.
            // A send can re-enter: finish the ledger and leave the batch first.
            if (!nested && queued != null && ReflectionTransportPeerCurrent(queued))
                FlushReflectionTransportBatch(queued.handle, 4);
        }

        private void CommitBirthGroupBatch(uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            int ready = projectilesState.birthGroupLedger.GroupPreparedOutstanding(key);
            bool admitted = BirthGroupPolicy.CanCommitWholeGroup(frameCommitted, ready);
            // Leave a deferred group hidden and intact. Reserve the rest of this
            // frame so smaller groups cannot continually jump ahead. Deadline
            // releases still happen now, even if presentation must wait.
            if (!admitted)
            {
                if (frameCommitted < BirthGroupPolicy.CommitWindowPerFrame)
                    frameCommitted = BirthGroupPolicy.CommitWindowPerFrame;
                if (!releaseUnprepared) return;
            }
            else frameCommitted += ready; // Charge attempts, including tombstones.
            // Measure the complete first-visibility pass, not just its slowest member.
            double groupStart = admitted && ready > 0 ? BirthGroupNowMs() : 0.0;
            projectilesState.scratchBirthGroupMemberIds.Clear();
            projectilesState.birthGroupLedger.CopyGroupMemberIds(key, projectilesState.scratchBirthGroupMemberIds);
            for (int i = 0; i < projectilesState.scratchBirthGroupMemberIds.Count; i++)
            {
                uint id = projectilesState.scratchBirthGroupMemberIds[i];
                NetworkProjectile state;
                if (projectilesState.preparedProjectiles.TryGetValue(id, out state) && state == null)
                {
                    projectilesState.birthGroupOrphanPreparedNullStates++;
                    projectilesState.preparedProjectiles.Remove(id);
                }
                if (state != null && state.birthGroupKey == key)
                {
                    if (!admitted) continue;
                    if (state.projectile == null)
                    {
                        projectilesState.birthGroupOrphanPreparedMissingProjectiles++;
                        projectilesState.birthGroupLedger.NotePrepareFailed(key, id, now);
                        AbandonPreparedProjectile(state, false);
                    }
                    else CommitPreparedGroupMember(state, now);
                    continue;
                }
                // 正常结束和超时结束都要清掉残留 pending 的组键，释放不占提交预算。
                if (projectilesState.pendingProjectiles.TryGetValue(id, out state) && state != null && state.birthGroupKey == key)
                {
                    ReleaseBirthGroupMember(state, false);
                    continue;
                }
                // 账本标为 Prepared 但本地已无对应对象时按失败核销，避免 GroupPreparedOutstanding 卡正。
                if (projectilesState.birthGroupLedger.IsMemberPrepared(key, id))
                    projectilesState.birthGroupLedger.NotePrepareFailed(key, id, now);
            }
            if (projectilesState.birthGroupLedger.GroupPreparedOutstanding(key) == 0) projectilesState.birthGroupLedger.NoteGroupFinished(key);
            if (admitted && ready > 0)
            {
                double elapsed = BirthGroupNowMs() - groupStart;
                projectilesState.birthGroupCommitBatchKey = key;
                projectilesState.birthGroupCommitBatchMembers = ready;
                projectilesState.birthGroupCommitBatchLastMs = elapsed;
                if (elapsed > projectilesState.birthGroupCommitBatchMaxMs) projectilesState.birthGroupCommitBatchMaxMs = elapsed;
            }
        }


        private bool CommitPreparedGroupMember(NetworkProjectile state, float now)
        {
            if (state == null || state.projectile == null) return false;
            uint id = state.id;
            uint committedKey = state.birthGroupKey;
            double started = BirthGroupNowMs();
            if (projectilesState.removedProjectileIds.Contains(id))
            {
                projectilesState.birthGroupCommitTombstoned++;
                projectilesState.birthGroupLedger.NoteCommitTombstoned(state.birthGroupKey, id, now);
                AbandonPreparedProjectile(state, true);
                return false;
            }
            Projectile projectile = state.projectile;
            PreparedHideState hide;
            projectilesState.preparedHideStates.TryGetValue(id, out hide);
            // B19/§19.4-2：commit 必须按当前 displayTime/最新样本重新取样，不沿用 prepare 时采样。
            float newest = state.motion.Count > 0 ? state.motion.NewestTime : 0f;
            BirthCommitSample.Plan(state.clock.Seeded, projectilesState.replicaPresentationTime, newest);
            if (!state.clock.Seeded) state.clock.Align(projectilesState.replicaPresentationTime);
            state.clock.Advance(Time.unscaledTime - ProjectileMotionHistory.Delay,
                BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f, Time.frameCount);
            float x, y, z;
            state.clock.SampleTarget(ref state.motion, RemoteProjectileExtrapolationLimit,
                state.velocity.x, state.velocity.y, out x, out y, out z);
            Vector2 initialVelocity = InitialRemoteProjectileVelocity(state, new Vector3(x, y, z));
            state.clientSmoothVel = initialVelocity;
            state.clientSnapped = false;
            state.clientHasPendingSample = false;
            state.clientPendingSampleTime = 0f;
            state.clientVisualAngle = state.angle;
            state.clientVisualAngleInit = true;
            projectile.transform.position = new Vector3(x, y, z);
            state.committedFrame = Time.frameCount;
            // F4 恢复顺序（P2 pin）：collider/rb -> 掩码/Reinitialize -> renderer -> projectile.enabled 最后。
            RestorePreparedHideColliders(hide);
            projectile.collidesWithPlayer = (state.flags & 2) != 0;
            int commitIgnoreMask = CollisionMask.LayerToMask(
                CollisionLayer.HighObstacle, CollisionLayer.LowObstacle, CollisionLayer.EnemyCollider,
                CollisionLayer.EnemyHitBox);
            if (!projectile.collidesWithPlayer)
                commitIgnoreMask |= CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox);
            AddTrackedCollisionLayerIgnoreOverride(projectile, commitIgnoreMask);
            projectile.UpdateCollisionMask();
            SpeculativeRigidbody rigidbody = projectile.specRigidbody;
            rigidbody.CollideWithTileMap = false;
            rigidbody.Velocity = initialVelocity;
            rigidbody.Reinitialize();
            RestorePreparedHideRenderers(hide);
            ApplyProjectileVisual(state);
            if (hide != null) projectile.enabled = hide.projectileEnabled;
            else projectile.enabled = true;
            projectilesState.preparedHideStates.Remove(id);
            ReturnPreparedHideState(hide);
            projectilesState.preparedProjectiles.Remove(id);
            projectilesState.preparedProjectileIds.Remove(projectile);
            // #266 F1：提交成功必须记账；漏调 NoteCommitted ⇒ group.Committed 恒 0 ⇒ 组永不 finish。
            projectilesState.birthGroupLedger.NoteCommitted(state.birthGroupKey, id, now); // key 在下一行被清 0，必须先取
            state.birthGroupKey = 0u;
            projectilesState.remoteProjectiles[id] = state;
            projectilesState.remoteProjectileIds[projectile] = id;
            RememberClientReflectionProjection(projectile, id);
            StartRemoteProjectilePresentation(projectile);
            if (state.receivedAt > 0f) PerfDangerSpawn((now - state.receivedAt) * 1000.0);
            PerfRemoteProjectileSpawn();
            BirthGroupTraceRecord(BirthGroupTraceRow.StageCommit, id, committedKey, 0, 0, 0);
            double enableMs = BirthGroupNowMs() - started;
            projectilesState.birthGroupCommitFrames++;
            projectilesState.birthGroupCommitEnableTotalMs += enableMs;
            if (enableMs > projectilesState.birthGroupCommitEnableMaxMs) projectilesState.birthGroupCommitEnableMaxMs = enableMs;
            // A lease flush may re-enter. Publish and finish the whole commit first.
            if (projectile.IsReflectedBySword) PrefetchTier0Reflection(state, projectile);
            return true;
        }

        // The first visual pass combines the host 0x40 bit with the native tier probe.
        private void PrefetchTier0Reflection(NetworkProjectile state, Projectile projectile)
        {
            state.isTier0Reflectable = true;
            state.reflectionLeaseNativeSource = true;
            NoteProjectileReflectionLeaseDemand(state.id, projectile);
            TryEnqueueImmediateTier0LeaseQuery(state);
        }

        // F4：准备期额外隐藏（只记录本端关掉的项）；g179 tracked 列表保持独立。
        private void ApplyPreparedHide(NetworkProjectile state, Projectile projectile, GameObject go)
        {
            PreparedHideState hide = projectilesState.preparedHidePool.Count > 0 ? projectilesState.preparedHidePool.Pop() : new PreparedHideState();
            hide.projectile = projectile;
            hide.projectileEnabled = projectile.enabled;
            SpeculativeRigidbody rigidbody = projectile.specRigidbody;
            hide.rigidbodyEnabled = rigidbody != null && rigidbody.enabled;
            projectilesState.preparedHideStates[state.id] = hide;
            go.GetComponentsInChildren<Renderer>(true, projectilesState.scratchProjectileRenderers);
            for (int i = 0; i < projectilesState.scratchProjectileRenderers.Count; i++)
            {
                Renderer renderer = projectilesState.scratchProjectileRenderers[i];
                if (!renderer.enabled) continue;
                hide.renderers.Add(renderer);
                renderer.enabled = false;
            }
            projectilesState.scratchProjectileRenderers.Clear();
            go.GetComponentsInChildren<Collider>(true, projectilesState.scratchProjectileColliders);
            for (int i = 0; i < projectilesState.scratchProjectileColliders.Count; i++)
            {
                Collider collider = projectilesState.scratchProjectileColliders[i];
                if (!collider.enabled) continue;
                hide.colliders.Add(collider);
                collider.enabled = false;
            }
            projectilesState.scratchProjectileColliders.Clear();
            go.GetComponentsInChildren<Rigidbody2D>(true, projectilesState.scratchProjectileRigidbodies);
            for (int i = 0; i < projectilesState.scratchProjectileRigidbodies.Count; i++)
            {
                Rigidbody2D body = projectilesState.scratchProjectileRigidbodies[i];
                if (!body.simulated) continue;
                hide.bodies.Add(body);
                body.simulated = false;
            }
            projectilesState.scratchProjectileRigidbodies.Clear();
            if (rigidbody != null)
            {
                rigidbody.enabled = false;
                rigidbody.Velocity = Vector2.zero;
            }
            projectile.collidesWithPlayer = false;
            projectile.enabled = false;
        }

        private void RestorePreparedHideColliders(PreparedHideState hide, bool restoreRigidbodyEnabled = true)
        {
            if (hide == null) return;
            for (int i = 0; i < hide.colliders.Count; i++)
                if (hide.colliders[i] != null) hide.colliders[i].enabled = true;
            for (int i = 0; i < hide.bodies.Count; i++)
                if (hide.bodies[i] != null) hide.bodies[i].simulated = true;
            if (restoreRigidbodyEnabled && hide.projectile != null && hide.projectile.specRigidbody != null)
                hide.projectile.specRigidbody.enabled = hide.rigidbodyEnabled;
        }

        private void RestorePreparedHideRenderers(PreparedHideState hide)
        {
            if (hide == null) return;
            for (int i = 0; i < hide.renderers.Count; i++)
                if (hide.renderers[i] != null) hide.renderers[i].enabled = true;
        }

        private void ReturnPreparedHideState(PreparedHideState hide)
        {
            if (hide == null) return;
            hide.projectile = null;
            hide.renderers.Clear();
            hide.colliders.Clear();
            hide.bodies.Clear();
            projectilesState.preparedHidePool.Push(hide);
        }

        // abort/abandon：先恢复 F4 隐藏项，再 RestoreReusedComponentState（tracked 列表），最后归还池/销毁。
        private void AbandonPreparedHideState(uint id, Projectile projectile, bool restoreRigidbodyEnabled = true)
        {
            PreparedHideState hide;
            if (!projectilesState.preparedHideStates.TryGetValue(id, out hide)) return;
            projectilesState.preparedHideStates.Remove(id);
            if (hide == null || !ReferenceEquals(hide.projectile, projectile)) return;
            RestorePreparedHideColliders(hide, restoreRigidbodyEnabled);
            RestorePreparedHideRenderers(hide);
            hide.projectile.enabled = hide.projectileEnabled;
            ReturnPreparedHideState(hide);
        }

        private void RestorePreparedDestroyedState(uint preparedId, Projectile projectile)
        {
            AbandonPreparedHideState(preparedId, projectile, false);
            RetireMeduziArc(preparedId, projectile);
            StopRemoteProjectilePresentation(projectile, false, 0, true);
            RestoreReusedComponentState(projectile);
        }

        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy)
        {
            if (state == null) return;
            Projectile projectile = state.projectile;
            if (projectile != null)
            {
                if (projectilesState.cachedOnNetworkProjectileDestroyed != null)
                    projectile.OnDestruction -= projectilesState.cachedOnNetworkProjectileDestroyed;
                projectilesState.watchedProjectiles.Remove(projectile);
                AbandonPreparedHideState(state.id, projectile);
                RetireMeduziArc(state.id, projectile);
                StopRemoteProjectilePresentation(projectile, false, 0);
                RestoreProjectileRange(projectile);
                if (projectile is ArcProjectile) projectile.OnDespawned();
                RestoreReusedComponentState(projectile);
                projectilesState.preparedProjectileIds.Remove(projectile);
            }
            projectilesState.preparedProjectiles.Remove(state.id);
            state.projectile = null;
            if (projectile != null)
            {
                if (destroy) UnityEngine.Object.Destroy(projectile.gameObject);
                else if (!TryReturnProjectileToPool(projectile)) UnityEngine.Object.Destroy(projectile.gameObject);
            }
            ReturnClientNetworkProjectile(state);
        }

        private void ClearBirthGroupState()
        {
            // 先恢复 F4 隐藏 + tracked 组件再归还池/销毁（P2 pin abort 顺序）。
            projectilesState.scratchBirthGroupStates.Clear();
            foreach (NetworkProjectile state in projectilesState.preparedProjectiles.Values) projectilesState.scratchBirthGroupStates.Add(state);
            for (int i = 0; i < projectilesState.scratchBirthGroupStates.Count; i++) AbandonPreparedProjectile(projectilesState.scratchBirthGroupStates[i], false);
            projectilesState.preparedProjectiles.Clear();
            projectilesState.preparedProjectileIds.Clear();
            projectilesState.preparedHideStates.Clear();
            projectilesState.scratchBirthGroupStates.Clear();
            for (int i = 0; i < projectilesState.birthBatchMembers.Count; i++)
            {
                NetworkProjectile state;
                if (projectilesState.hostProjectiles.TryGetValue(projectilesState.birthBatchMembers[i].id, out state)) state.birthBatchPending = false;
            }
            projectilesState.birthBatchMembers.Clear();
            projectilesState.scratchBirthBatchMembers.Clear();
            projectilesState.birthBatchPlan.Reset();
            // A new floor may reuse the same IDs. Do not send the old floor's 0x31 tail into it.
            projectilesState.scratchPlainRemoveIds.Clear();
            projectilesState.plainRemoveFrame = -1;
            projectilesState.bankProjectileComponents.Clear();
            projectilesState.inspectedBank = null;
            projectilesState.bankHammer = null;
            projectilesState.bankStatue = null;
            foreach (NetworkProjectile state in projectilesState.pendingProjectiles.Values) state.birthGroupKey = 0u;
            projectilesState.birthGroupLedger.Reset();
            projectilesState.birthGroupLedger.SetEnabled(!birthGroupOff);
            projectilesState.birthGroupTraceHead = 0;
            projectilesState.birthGroupTraceCount = 0;
            projectilesState.birthGroupDiagAt = 0f;
            projectilesState.birthGroupScanCapture = false;
            projectilesState.birthGroupLastCreateDeferred = false;
            projectilesState.birthGroupSealsReceived = projectilesState.birthGroupSealsRejected = projectilesState.birthGroupSealLateIgnored = 0;
            projectilesState.birthGroupPrepareFailures = projectilesState.birthGroupPrepareSpreadFrames = 0;
            projectilesState.birthGroupCommitTombstoned = 0;
            projectilesState.birthGroupCommitEnableTotalMs = projectilesState.birthGroupCommitEnableMaxMs = 0.0;
            projectilesState.birthGroupCommitFrames = 0;
            projectilesState.birthGroupCommitBatchKey = 0u;
            projectilesState.birthGroupCommitBatchMembers = 0;
            projectilesState.birthGroupCommitBatchLastMs = projectilesState.birthGroupCommitBatchMaxMs = 0.0;
            projectilesState.birthGroupBatchesSent = projectilesState.birthGroupMembersSent = projectilesState.birthGroupPacketsSent = 0;
            projectilesState.birthGroupSealsSent = projectilesState.birthGroupBytesSent = projectilesState.birthGroupMaxBatch = projectilesState.birthGroupLateCaptures = 0;
            projectilesState.birthGroupFlushFailures = projectilesState.birthGroupFlushAbandoned = projectilesState.birthGroupFallbackFlushes = 0;
            projectilesState.birthGroupOversizeSplits = 0;
            projectilesState.birthGroupLastBatchMillis = 0f;
        }

        private void BirthGroupDiagLog()
        {
            if (!birthGroupDiag) return;
            float now = Time.unscaledTime;
            if (now - projectilesState.birthGroupDiagAt < 1f) return;
            projectilesState.birthGroupDiagAt = now;
            LogBoth("[diag] birthgroup send= batches/" + projectilesState.birthGroupBatchesSent + " members/" + projectilesState.birthGroupMembersSent
                + " packets/" + projectilesState.birthGroupPacketsSent + " seals/" + projectilesState.birthGroupSealsSent + " bytes/" + projectilesState.birthGroupBytesSent
                + " maxBatch/" + projectilesState.birthGroupMaxBatch + " fallback/" + projectilesState.birthGroupFallbackFlushes
                + " lateCaptures/" + projectilesState.birthGroupLateCaptures + " flushFail/" + projectilesState.birthGroupFlushFailures
                + " flushMs/" + projectilesState.birthGroupLastBatchMillis.ToString("0.00")
                + " | recv= seals/" + projectilesState.birthGroupSealsReceived + " sealRej/" + projectilesState.birthGroupSealsRejected
                + " groups/" + projectilesState.birthGroupLedger.GroupsOpened + " prepares/" + projectilesState.birthGroupLedger.CommittedMembers
                + " prepareFail/" + projectilesState.birthGroupPrepareFailures + " tombstone/" + projectilesState.birthGroupCommitTombstoned
                + " overflowGroups/" + projectilesState.birthGroupLedger.OverflowEvictedGroups + " overflowMembers/" + projectilesState.birthGroupLedger.OverflowEvictedMembers
                + " missing/" + projectilesState.birthGroupLedger.MissingMembers + " unsealed/" + projectilesState.birthGroupLedger.UnsealedGroups
                + " unprepared/" + projectilesState.birthGroupLedger.UnpreparedAtDeadline
                + " split/" + birthGroupCommitSplitMembers + "/" + birthGroupCommitSplitFrames
                + " held/" + projectilesState.birthGroupLedger.HeldInPendingCount + " prepared/" + projectilesState.preparedProjectiles.Count
                + " commitMs/" + projectilesState.birthGroupCommitEnableMaxMs.ToString("0.00")
                + " groupMaxMs/" + projectilesState.birthGroupCommitBatchMaxMs.ToString("0.00"));
        }

        // native 诊断桥（#25 tombstone 计数先例）：返回一行有界计数，不改变行为。
        internal static string ProjectileBirthGroupCounters()
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return null;
            return "off=" + (birthGroupOff ? 1 : 0)
                + ";batches=" + inst.projectilesState.birthGroupBatchesSent + ";members=" + inst.projectilesState.birthGroupMembersSent
                + ";packets=" + inst.projectilesState.birthGroupPacketsSent + ";sealsSent=" + inst.projectilesState.birthGroupSealsSent
                + ";bytes=" + inst.projectilesState.birthGroupBytesSent + ";maxBatch=" + inst.projectilesState.birthGroupMaxBatch
                + ";fallback=" + inst.projectilesState.birthGroupFallbackFlushes + ";lateCaptures=" + inst.projectilesState.birthGroupLateCaptures
                + ";flushFail=" + inst.projectilesState.birthGroupFlushFailures + ";abandoned=" + inst.projectilesState.birthGroupFlushAbandoned
                + ";sealsRecv=" + inst.projectilesState.birthGroupSealsReceived + ";sealsRej=" + inst.projectilesState.birthGroupSealsRejected
                + ";ledgerSeals=" + inst.projectilesState.birthGroupLedger.SealsAccepted
                + ";groups=" + inst.projectilesState.birthGroupLedger.GroupsOpened
                + ";committedGroups=" + inst.projectilesState.birthGroupLedger.CommittedGroups
                + ";committedMembers=" + inst.projectilesState.birthGroupLedger.CommittedMembers
                + ";overflowGroups=" + inst.projectilesState.birthGroupLedger.OverflowEvictedGroups + ";overflowMembers=" + inst.projectilesState.birthGroupLedger.OverflowEvictedMembers
                + ";missing=" + inst.projectilesState.birthGroupLedger.MissingMembers
                + ";unsealed=" + inst.projectilesState.birthGroupLedger.UnsealedGroups
                + ";prepareFail=" + inst.projectilesState.birthGroupPrepareFailures
                + ";tombstone=" + inst.projectilesState.birthGroupCommitTombstoned
                + ";unprepared=" + inst.projectilesState.birthGroupLedger.UnpreparedAtDeadline
                + ";splitMembers=" + inst.birthGroupCommitSplitMembers
                + ";splitFrames=" + inst.birthGroupCommitSplitFrames
                + ";prepared=" + inst.projectilesState.preparedProjectiles.Count
                + ";held=" + inst.projectilesState.birthGroupLedger.HeldInPendingCount
                + ";commitMaxMs=" + inst.projectilesState.birthGroupCommitEnableMaxMs.ToString("0.00")
                + ";groupKey=" + inst.projectilesState.birthGroupCommitBatchKey
                + ";groupReady=" + inst.projectilesState.birthGroupCommitBatchMembers
                + ";groupMs=" + inst.projectilesState.birthGroupCommitBatchLastMs.ToString("0.00")
                + ";groupMaxMs=" + inst.projectilesState.birthGroupCommitBatchMaxMs.ToString("0.00");
        }
    }
}
