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
            birthGroupTraceRows[birthGroupTraceHead] = row;
            birthGroupTraceHead++;
            if (birthGroupTraceHead >= BirthGroupTraceCapacity) birthGroupTraceHead = 0;
            if (birthGroupTraceCount < BirthGroupTraceCapacity) birthGroupTraceCount++;
        }

        // 发送端捕获快照：记录 52B 字节 + captureMillis，入当前帧批；不即时广播（同帧末 flush）。
        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis)
        {
            if (state == null) return;
            if (birthBatchMembers.Count >= BirthGroupPolicy.MaxGroupMembers)
            {
                // F17：一帧 >512 按捕获序拆子批（先 flush 当前子批），不截断/不减弹。
                birthGroupOversizeSplits++;
                FlushBirthGroupBatch(false);
            }
            if (!birthBatchPlan.TryAdd(state.id, captureMillis, true)) return;
            int ordinal = birthBatchMembers.Count;
            BirthBatchMember member = birthSlots[ordinal];
            if (member == null) birthSlots[ordinal] = member = new BirthBatchMember();
            member.id = state.id;
            member.ordinal = ordinal;
            member.captureFrame = Time.frameCount;
            member.captureMillis = captureMillis;
            WriteProjectileRecord(member.record, 0, state);
            birthBatchMembers.Add(member);
            state.birthBatchPending = true;
            BirthGroupTraceRecord(BirthGroupTraceRow.StageCapture, state.id, birthBatchPlan.BatchKey,
                member.ordinal, birthBatchMembers.Count, -1);
        }

        // 帧尾 flush：成员包（22 记录/包，共用批源时刻）+ 16B count=0 封口（不占 projectileSequence）。
        // 失败整组放弃、不重试（避免序号已消耗导致成员首见序号漂移），成员交下一 tick 普通包。
        private bool FlushBirthGroupBatch(bool fallback)
        {
            if (birthGroupOff || birthBatchMembers.Count == 0) return false;
            if (fallback) birthGroupFallbackFlushes++;
            double started = BirthGroupNowMs();
            scratchBirthBatchMembers.Clear();
            for (int i = 0; i < birthBatchMembers.Count; i++)
            {
                BirthBatchMember member = birthBatchMembers[i];
                NetworkProjectile live;
                if (!hostProjectiles.TryGetValue(member.id, out live) || live.projectile == null) continue;
                scratchBirthBatchMembers.Add(member);
            }
            int total = scratchBirthBatchMembers.Count;
            uint batchKey = birthBatchPlan.BatchKey;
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
                    ProjectileWire.WriteUInt32(packet, 8, ++projectileSequence);
                    ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, batchKey);
                    for (int i = 0; i < count; i++)
                    {
                        BirthBatchMember member = scratchBirthBatchMembers[start + i];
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
                    if (birthBatchPlan.WriteSealPacket(birthGroupSealScratch, ProtocolRevision, total)
                        == BirthGroupPolicy.SealPacketSize && BroadcastProjectilePacket(birthGroupSealScratch))
                    {
                        birthGroupSealsSent++;
                        bytes += BirthGroupPolicy.SealPacketSize;
                    }
                    else ok = false;
                }
            }
            // 无论成败，成员的首发标记都要清掉（失败时交下一 tick 普通分包）。
            for (int i = 0; i < birthBatchMembers.Count; i++)
            {
                NetworkProjectile state;
                if (hostProjectiles.TryGetValue(birthBatchMembers[i].id, out state)) state.birthBatchPending = false;
            }
            if (ok)
            {
                birthGroupBatchesSent++;
                birthGroupMembersSent += total;
                birthGroupPacketsSent += packets;
                birthGroupBytesSent += bytes;
                if (total > birthGroupMaxBatch) birthGroupMaxBatch = total;
                double elapsed = BirthGroupNowMs() - started;
                if (elapsed > birthGroupLastBatchMillis) birthGroupLastBatchMillis = (float)elapsed;
            }
            else
            {
                birthGroupFlushFailures++;
                if (total > 0) birthGroupFlushAbandoned++;
            }
            birthBatchPlan.ResetBatch();
            birthBatchMembers.Clear();
            scratchBirthBatchMembers.Clear();
            return ok;
        }

        // 接收端封口分支（在形状门之后、ProfileEntityRecords/Observe/Classify 之前调用）。
        private void HandleBirthGroupSeal(byte[] packet)
        {
            uint groupKey;
            int total;
            if (!BirthGroupPolicy.TryDecodeSeal(packet, ProtocolRevision, out groupKey, out total))
            {
                birthGroupSealsRejected++;
                return;
            }
            birthGroupSealsReceived++;
            BirthGroupLedger.SealAction action = birthGroupLedger.NoteSeal(groupKey, total, Time.unscaledTime);
            if (action == BirthGroupLedger.SealAction.RejectedTotal
                || action == BirthGroupLedger.SealAction.RejectedStale
                || action == BirthGroupLedger.SealAction.RejectedInconsistent)
                birthGroupSealsRejected++;
            else if (action == BirthGroupLedger.SealAction.LateIgnored) birthGroupSealLateIgnored++;
        }

        // 接收端组处理（每帧在普通 pending pass 之前）：逐组决策 prepare/commit/释放/结束。
        private void TickBirthGroups()
        {
            float now = Time.unscaledTime;
            int frameCommitted = 0;
            // Pending members return immediately, even when admission is full.
            scratchEvictedMemberIds.Clear();
            birthGroupLedger.CopyEvictedMemberIds(scratchEvictedMemberIds);
            birthGroupLedger.ClearEvictedMemberIds();
            for (int i = 0; i < scratchEvictedMemberIds.Count; i++)
            {
                uint id = scratchEvictedMemberIds[i];
                NetworkProjectile state;
                if (pendingProjectiles.TryGetValue(id, out state) && state != null
                    && state.birthGroupKey != 0u && !birthGroupLedger.IsPending(state.birthGroupKey, id))
                    state.birthGroupKey = 0u;
            }
            // Eviction closes collection, not the group accounting. Drain FIFO
            // ahead of open groups, sharing their exact admission and frame budget.
            scratchBirthGroupKeys.Clear();
            birthGroupLedger.CopyEvictedGroupKeys(scratchBirthGroupKeys);
            for (int i = 0; i < scratchBirthGroupKeys.Count; i++)
            {
                if (frameCommitted >= BirthGroupPolicy.CommitWindowPerFrame) break;
                CommitBirthGroupMembers(scratchBirthGroupKeys[i], now, true, ref frameCommitted);
            }
            scratchBirthGroupKeys.Clear();
            birthGroupLedger.CopyOpenGroupKeys(scratchBirthGroupKeys);
            for (int i = 0; i < scratchBirthGroupKeys.Count; i++)
            {
                uint key = scratchBirthGroupKeys[i];
                BirthGroupLedger.GroupDecision decision = birthGroupLedger.DecideGroup(key, now);
                if (decision == BirthGroupLedger.GroupDecision.Absent
                    || decision == BirthGroupLedger.GroupDecision.WaitOlder) continue;
                if (decision == BirthGroupLedger.GroupDecision.WaitSeal
                    || decision == BirthGroupLedger.GroupDecision.WaitMissing
                    || decision == BirthGroupLedger.GroupDecision.ContinuePrepare)
                {
                    int preparedNow = PrepareBirthGroupMembers(key, now);
                    decision = birthGroupLedger.DecideGroup(key, now);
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
            scratchBirthGroupMemberIds.Clear();
            birthGroupLedger.CopyGroupMemberIds(key, scratchBirthGroupMemberIds);
            int preparedNow = 0;
            for (int i = 0; i < scratchBirthGroupMemberIds.Count; i++)
            {
                uint id = scratchBirthGroupMemberIds[i];
                if (!birthGroupLedger.IsPending(key, id) || preparedProjectiles.ContainsKey(id)) continue;
                NetworkProjectile state;
                if (!pendingProjectiles.TryGetValue(id, out state) || state == null || state.birthGroupKey != key) continue;
                if (state.projectile != null) continue;
                if (removedProjectileIds.Contains(id))
                {
                    birthGroupLedger.NoteCommitTombstoned(key, id, now);
                    pendingProjectiles.Remove(id);
                    ReturnClientNetworkProjectile(state);
                    continue;
                }
                if (PrepareRemoteProjectile(state)) preparedNow++;
                else if (birthGroupLastCreateDeferred)
                {
                    // 创建配额不足：保留待 prepare 状态，下一帧继续（按组序，不插队）。
                    birthGroupPrepareSpreadFrames++;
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
            birthGroupLastCreateDeferred = false;
            bool ok = CreateRemoteProjectileCore(state, true);
            if (!ok)
            {
                if (birthGroupLastCreateDeferred || state.birthGroupKey == 0u) return false;
                birthGroupPrepareFailures++;
                return false;
            }
            if (state.projectile == null)
            {
                // auditNoReplicaCreation 等环境开关：没有对象可 prepare，按失败处理。
                birthGroupPrepareFailures++;
                return false;
            }
            pendingProjectiles.Remove(state.id);
            birthGroupLedger.NotePrepared(state.birthGroupKey, state.id, Time.unscaledTime);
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
            if (templateDeferred) birthGroupLedger.NoteTemplateDeferred(key, state.id, Time.unscaledTime);
            else birthGroupLedger.NoteReleased(key, state.id, Time.unscaledTime);
        }

        private void CommitBirthGroupMembers(uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            if (!releaseUnprepared && !birthGroupLedger.GroupReceivedComplete(key)) return;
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
            int ready = birthGroupLedger.GroupPreparedOutstanding(key);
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
            scratchBirthGroupMemberIds.Clear();
            birthGroupLedger.CopyGroupMemberIds(key, scratchBirthGroupMemberIds);
            for (int i = 0; i < scratchBirthGroupMemberIds.Count; i++)
            {
                uint id = scratchBirthGroupMemberIds[i];
                NetworkProjectile state;
                if (preparedProjectiles.TryGetValue(id, out state) && state == null)
                {
                    birthGroupOrphanPreparedNullStates++;
                    preparedProjectiles.Remove(id);
                }
                if (state != null && state.birthGroupKey == key)
                {
                    if (!admitted) continue;
                    if (state.projectile == null)
                    {
                        birthGroupOrphanPreparedMissingProjectiles++;
                        birthGroupLedger.NotePrepareFailed(key, id, now);
                        AbandonPreparedProjectile(state, false);
                    }
                    else CommitPreparedGroupMember(state, now);
                    continue;
                }
                // 正常结束和超时结束都要清掉残留 pending 的组键，释放不占提交预算。
                if (pendingProjectiles.TryGetValue(id, out state) && state != null && state.birthGroupKey == key)
                {
                    ReleaseBirthGroupMember(state, false);
                    continue;
                }
                // 账本标为 Prepared 但本地已无对应对象时按失败核销，避免 GroupPreparedOutstanding 卡正。
                if (birthGroupLedger.IsMemberPrepared(key, id))
                    birthGroupLedger.NotePrepareFailed(key, id, now);
            }
            if (birthGroupLedger.GroupPreparedOutstanding(key) == 0) birthGroupLedger.NoteGroupFinished(key);
        }


        private bool CommitPreparedGroupMember(NetworkProjectile state, float now)
        {
            if (state == null || state.projectile == null) return false;
            uint id = state.id;
            uint committedKey = state.birthGroupKey;
            double started = BirthGroupNowMs();
            if (removedProjectileIds.Contains(id))
            {
                birthGroupCommitTombstoned++;
                birthGroupLedger.NoteCommitTombstoned(state.birthGroupKey, id, now);
                AbandonPreparedProjectile(state, true);
                return false;
            }
            Projectile projectile = state.projectile;
            PreparedHideState hide;
            preparedHideStates.TryGetValue(id, out hide);
            // B19/§19.4-2：commit 必须按当前 displayTime/最新样本重新取样，不沿用 prepare 时采样。
            float newest = state.motion.Count > 0 ? state.motion.NewestTime : 0f;
            BirthCommitSample.Plan(state.clock.Seeded, replicaPresentationTime, newest);
            if (!state.clock.Seeded) state.clock.Align(replicaPresentationTime);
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
            projectile.specRigidbody.CollideWithTileMap = false;
            projectile.specRigidbody.Velocity = initialVelocity;
            projectile.specRigidbody.Reinitialize();
            RestorePreparedHideRenderers(hide);
            ApplyProjectileVisual(state);
            if (hide != null) projectile.enabled = hide.projectileEnabled;
            else projectile.enabled = true;
            preparedHideStates.Remove(id);
            ReturnPreparedHideState(hide);
            preparedProjectiles.Remove(id);
            preparedProjectileIds.Remove(projectile);
            // #266 F1：提交成功必须记账；漏调 NoteCommitted ⇒ group.Committed 恒 0 ⇒ 组永不 finish。
            birthGroupLedger.NoteCommitted(state.birthGroupKey, id, now); // key 在下一行被清 0，必须先取
            state.birthGroupKey = 0u;
            remoteProjectiles[id] = state;
            remoteProjectileIds[projectile] = id;
            RememberClientReflectionProjection(projectile, id);
            StartRemoteProjectilePresentation(projectile);
            if (state.receivedAt > 0f) PerfDangerSpawn((now - state.receivedAt) * 1000.0);
            PerfRemoteProjectileSpawn();
            BirthGroupTraceRecord(BirthGroupTraceRow.StageCommit, id, committedKey, 0, 0, 0);
            double enableMs = BirthGroupNowMs() - started;
            birthGroupCommitFrames++;
            birthGroupCommitEnableTotalMs += enableMs;
            if (enableMs > birthGroupCommitEnableMaxMs) birthGroupCommitEnableMaxMs = enableMs;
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
            PreparedHideState hide = preparedHidePool.Count > 0 ? preparedHidePool.Pop() : new PreparedHideState();
            hide.projectile = projectile;
            hide.projectileEnabled = projectile.enabled;
            hide.rigidbodyEnabled = projectile.specRigidbody != null && projectile.specRigidbody.enabled;
            preparedHideStates[state.id] = hide;
            go.GetComponentsInChildren<Renderer>(true, scratchProjectileRenderers);
            for (int i = 0; i < scratchProjectileRenderers.Count; i++)
            {
                Renderer renderer = scratchProjectileRenderers[i];
                if (!renderer.enabled) continue;
                hide.renderers.Add(renderer);
                renderer.enabled = false;
            }
            scratchProjectileRenderers.Clear();
            go.GetComponentsInChildren<Collider>(true, scratchProjectileColliders);
            for (int i = 0; i < scratchProjectileColliders.Count; i++)
            {
                Collider collider = scratchProjectileColliders[i];
                if (!collider.enabled) continue;
                hide.colliders.Add(collider);
                collider.enabled = false;
            }
            scratchProjectileColliders.Clear();
            go.GetComponentsInChildren<Rigidbody2D>(true, scratchProjectileRigidbodies);
            for (int i = 0; i < scratchProjectileRigidbodies.Count; i++)
            {
                Rigidbody2D body = scratchProjectileRigidbodies[i];
                if (!body.simulated) continue;
                hide.bodies.Add(body);
                body.simulated = false;
            }
            scratchProjectileRigidbodies.Clear();
            if (projectile.specRigidbody != null)
            {
                projectile.specRigidbody.enabled = false;
                projectile.specRigidbody.Velocity = Vector2.zero;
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
            preparedHidePool.Push(hide);
        }

        // abort/abandon：先恢复 F4 隐藏项，再 RestoreReusedComponentState（tracked 列表），最后归还池/销毁。
        private void AbandonPreparedHideState(uint id, Projectile projectile, bool restoreRigidbodyEnabled = true)
        {
            PreparedHideState hide;
            if (!preparedHideStates.TryGetValue(id, out hide)) return;
            preparedHideStates.Remove(id);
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
                if (cachedOnNetworkProjectileDestroyed != null)
                    projectile.OnDestruction -= cachedOnNetworkProjectileDestroyed;
                watchedProjectiles.Remove(projectile);
                AbandonPreparedHideState(state.id, projectile);
                RetireMeduziArc(state.id, projectile);
                StopRemoteProjectilePresentation(projectile, false, 0);
                RestoreProjectileRange(projectile);
                if (projectile is ArcProjectile) projectile.OnDespawned();
                RestoreReusedComponentState(projectile);
                preparedProjectileIds.Remove(projectile);
            }
            preparedProjectiles.Remove(state.id);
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
            scratchBirthGroupStates.Clear();
            foreach (NetworkProjectile state in preparedProjectiles.Values) scratchBirthGroupStates.Add(state);
            for (int i = 0; i < scratchBirthGroupStates.Count; i++) AbandonPreparedProjectile(scratchBirthGroupStates[i], false);
            preparedProjectiles.Clear();
            preparedProjectileIds.Clear();
            preparedHideStates.Clear();
            scratchBirthGroupStates.Clear();
            for (int i = 0; i < birthBatchMembers.Count; i++)
            {
                NetworkProjectile state;
                if (hostProjectiles.TryGetValue(birthBatchMembers[i].id, out state)) state.birthBatchPending = false;
            }
            birthBatchMembers.Clear();
            scratchBirthBatchMembers.Clear();
            birthBatchPlan.Reset();
            foreach (NetworkProjectile state in pendingProjectiles.Values) state.birthGroupKey = 0u;
            birthGroupLedger.Reset();
            birthGroupLedger.SetEnabled(!birthGroupOff);
            birthGroupTraceHead = 0;
            birthGroupTraceCount = 0;
            birthGroupDiagAt = 0f;
            birthGroupScanCapture = false;
            birthGroupLastCreateDeferred = false;
            birthGroupSealsReceived = birthGroupSealsRejected = birthGroupSealLateIgnored = 0;
            birthGroupPrepareFailures = birthGroupPrepareSpreadFrames = 0;
            birthGroupCommitTombstoned = 0;
            birthGroupCommitEnableTotalMs = birthGroupCommitEnableMaxMs = 0.0;
            birthGroupCommitFrames = 0;
            birthGroupBatchesSent = birthGroupMembersSent = birthGroupPacketsSent = 0;
            birthGroupSealsSent = birthGroupBytesSent = birthGroupMaxBatch = birthGroupLateCaptures = 0;
            birthGroupFlushFailures = birthGroupFlushAbandoned = birthGroupFallbackFlushes = 0;
            birthGroupOversizeSplits = 0;
            birthGroupLastBatchMillis = 0f;
        }

        private void BirthGroupDiagLog()
        {
            if (!birthGroupDiag) return;
            float now = Time.unscaledTime;
            if (now - birthGroupDiagAt < 1f) return;
            birthGroupDiagAt = now;
            LogBoth("[diag] birthgroup send= batches/" + birthGroupBatchesSent + " members/" + birthGroupMembersSent
                + " packets/" + birthGroupPacketsSent + " seals/" + birthGroupSealsSent + " bytes/" + birthGroupBytesSent
                + " maxBatch/" + birthGroupMaxBatch + " fallback/" + birthGroupFallbackFlushes
                + " lateCaptures/" + birthGroupLateCaptures + " flushFail/" + birthGroupFlushFailures
                + " flushMs/" + birthGroupLastBatchMillis.ToString("0.00")
                + " | recv= seals/" + birthGroupSealsReceived + " sealRej/" + birthGroupSealsRejected
                + " groups/" + birthGroupLedger.GroupsOpened + " prepares/" + birthGroupLedger.CommittedMembers
                + " prepareFail/" + birthGroupPrepareFailures + " tombstone/" + birthGroupCommitTombstoned
                + " overflowGroups/" + birthGroupLedger.OverflowEvictedGroups + " overflowMembers/" + birthGroupLedger.OverflowEvictedMembers
                + " missing/" + birthGroupLedger.MissingMembers + " unsealed/" + birthGroupLedger.UnsealedGroups
                + " unprepared/" + birthGroupLedger.UnpreparedAtDeadline
                + " split/" + birthGroupCommitSplitMembers + "/" + birthGroupCommitSplitFrames
                + " held/" + birthGroupLedger.HeldInPendingCount + " prepared/" + preparedProjectiles.Count
                + " commitMs/" + birthGroupCommitEnableMaxMs.ToString("0.00"));
        }

        // native 诊断桥（#25 tombstone 计数先例）：返回一行有界计数，不改变行为。
        internal static string ProjectileBirthGroupCounters()
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return null;
            return "off=" + (birthGroupOff ? 1 : 0)
                + ";batches=" + inst.birthGroupBatchesSent + ";members=" + inst.birthGroupMembersSent
                + ";packets=" + inst.birthGroupPacketsSent + ";sealsSent=" + inst.birthGroupSealsSent
                + ";bytes=" + inst.birthGroupBytesSent + ";maxBatch=" + inst.birthGroupMaxBatch
                + ";fallback=" + inst.birthGroupFallbackFlushes + ";lateCaptures=" + inst.birthGroupLateCaptures
                + ";flushFail=" + inst.birthGroupFlushFailures + ";abandoned=" + inst.birthGroupFlushAbandoned
                + ";sealsRecv=" + inst.birthGroupSealsReceived + ";sealsRej=" + inst.birthGroupSealsRejected
                + ";ledgerSeals=" + inst.birthGroupLedger.SealsAccepted
                + ";groups=" + inst.birthGroupLedger.GroupsOpened
                + ";committedGroups=" + inst.birthGroupLedger.CommittedGroups
                + ";committedMembers=" + inst.birthGroupLedger.CommittedMembers
                + ";overflowGroups=" + inst.birthGroupLedger.OverflowEvictedGroups + ";overflowMembers=" + inst.birthGroupLedger.OverflowEvictedMembers
                + ";missing=" + inst.birthGroupLedger.MissingMembers
                + ";unsealed=" + inst.birthGroupLedger.UnsealedGroups
                + ";prepareFail=" + inst.birthGroupPrepareFailures
                + ";tombstone=" + inst.birthGroupCommitTombstoned
                + ";unprepared=" + inst.birthGroupLedger.UnpreparedAtDeadline
                + ";splitMembers=" + inst.birthGroupCommitSplitMembers
                + ";splitFrames=" + inst.birthGroupCommitSplitFrames
                + ";prepared=" + inst.preparedProjectiles.Count
                + ";held=" + inst.birthGroupLedger.HeldInPendingCount
                + ";commitMaxMs=" + inst.birthGroupCommitEnableMaxMs.ToString("0.00");
        }
    }
}
