using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    using BirthHost = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost;
    using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
    using BirthBatchMember = EtgMultiplayer.EtgMultiplayerPlugin.BirthBatchMember;
    using PreparedHideState = EtgMultiplayer.EtgMultiplayerPlugin.PreparedHideState;

    internal static class ProjectileBirthGroupFlow
    {
        // ==================================================================
        // #248 出生组：发送帧批/flush/封口；接收账本接线/prepare/commit/清理/TRACE/计数
        // ==================================================================
        internal static void BirthGroupTraceRecord(EtgMultiplayerProjectilesState projectilesState, byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex)
        {
            if (!BirthHost.TraceEnabled) return;
            BirthGroupTraceRow row = new BirthGroupTraceRow();
            row.stage = stage;
            row.frame = BirthHost.Frame;
            row.id = id;
            row.groupKey = groupKey;
            row.ordinal = ordinal;
            row.total = total;
            row.chunkIndex = chunkIndex;
            row.time = BirthHost.Now;
            projectilesState.birthGroupTraceRows[projectilesState.birthGroupTraceHead] = row;
            projectilesState.birthGroupTraceHead++;
            if (projectilesState.birthGroupTraceHead >= EtgMultiplayerPlugin.BirthGroupTraceCapacity) projectilesState.birthGroupTraceHead = 0;
            if (projectilesState.birthGroupTraceCount < EtgMultiplayerPlugin.BirthGroupTraceCapacity) projectilesState.birthGroupTraceCount++;
        }

        // 发送端捕获快照：记录 52B 字节 + captureMillis，入当前帧批；不即时广播（同帧末 flush）。
        internal static void CaptureBirthGroupMember(BirthHost host, NetworkProjectile state, uint captureMillis)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (state == null) return;
            if (projectilesState.birthBatchMembers.Count >= BirthGroupPolicy.MaxGroupMembers)
            {
                // A duplicate of the 512th member is not a new sub-batch.
                if (state.birthBatchPending) return;
                // F17：一帧 >512 按捕获序拆子批（先 flush 当前子批），不截断/不减弹。
                projectilesState.birthGroupOversizeSplits++;
                FlushBirthGroupBatch(host, false);
            }
            if (!projectilesState.birthBatchPlan.TryAdd(state.id, captureMillis, true)) return;
            int ordinal = projectilesState.birthBatchMembers.Count;
            BirthBatchMember member = projectilesState.birthSlots[ordinal];
            if (member == null) projectilesState.birthSlots[ordinal] = member = new BirthBatchMember();
            member.id = state.id;
            member.ordinal = ordinal;
            member.captureFrame = BirthHost.Frame;
            member.captureMillis = captureMillis;
            host.WriteRecord(member.record, state);
            projectilesState.birthBatchMembers.Add(member);
            state.birthBatchPending = true;
            BirthGroupTraceRecord(projectilesState, BirthGroupTraceRow.StageCapture, state.id, projectilesState.birthBatchPlan.BatchKey,
                member.ordinal, projectilesState.birthBatchMembers.Count, -1);
        }

        // 帧尾 flush：成员包（22 记录/包，共用批源时刻）+ 16B count=0 封口（不占 projectileSequence）。
        // 失败整组放弃、不重试（避免序号已消耗导致成员首见序号漂移），成员交下一 tick 普通包。
        internal static bool FlushBirthGroupBatch(BirthHost host, bool fallback)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (EtgMultiplayerPlugin.birthGroupOff || projectilesState.birthBatchMembers.Count == 0) return false;
            if (fallback) projectilesState.birthGroupFallbackFlushes++;
            double started = BirthHost.NowMs();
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
                int chunks = (total + EtgMultiplayerPlugin.MaxProjectileSnapshotRecords - 1) / EtgMultiplayerPlugin.MaxProjectileSnapshotRecords;
                for (int chunk = 0; chunk < chunks && ok; chunk++)
                {
                    int start = chunk * EtgMultiplayerPlugin.MaxProjectileSnapshotRecords;
                    int count = total - start;
                    if (count > EtgMultiplayerPlugin.MaxProjectileSnapshotRecords) count = EtgMultiplayerPlugin.MaxProjectileSnapshotRecords;
                    byte[] packet = host.ChunkScratch(count);
                    ProjectileWire.WriteUInt32(packet, 0, BirthHost.Magic);
                    packet[4] = BirthHost.SnapshotType;
                    packet[5] = BirthHost.Revision;
                    packet[6] = (byte)count;
                    packet[7] = ShotRecordLayout.BirthMemberPacket;
                    ProjectileWire.WriteUInt32(packet, 8, projectilesState.captureLedger.NextSequence());
                    ProjectileWire.WriteUInt32(packet, BirthHost.SourceOffset, batchKey);
                    for (int i = 0; i < count; i++)
                    {
                        BirthBatchMember member = projectilesState.scratchBirthBatchMembers[start + i];
                        Array.Copy(member.record, 0, packet, EtgMultiplayerPlugin.ProjectileHeaderSize + i * EtgMultiplayerPlugin.ProjectileRecordSize,
                            EtgMultiplayerPlugin.ProjectileRecordSize);
                        BirthGroupTraceRecord(projectilesState, BirthGroupTraceRow.StageSend, member.id, batchKey,
                            member.ordinal, total, chunk);
                    }
                    if (!host.Broadcast(packet)) { ok = false; break; }
                    packets++;
                    bytes += packet.Length;
                }
                if (ok)
                {
                    if (projectilesState.birthBatchPlan.WriteSealPacket(projectilesState.birthGroupSealScratch, BirthHost.Revision, total)
                        == BirthGroupPolicy.SealPacketSize && host.Broadcast(projectilesState.birthGroupSealScratch))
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
                double elapsed = BirthHost.NowMs() - started;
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
        internal static void HandleBirthGroupSeal(EtgMultiplayerProjectilesState projectilesState, byte[] packet)
        {
            uint groupKey;
            int total;
            if (!BirthGroupPolicy.TryDecodeSeal(packet, BirthHost.Revision, out groupKey, out total))
            {
                projectilesState.birthGroupSealsRejected++;
                return;
            }
            projectilesState.birthGroupSealsReceived++;
            BirthGroupLedger.SealAction action = projectilesState.birthGroupLedger.NoteSeal(groupKey, total, BirthHost.Now);
            if (action == BirthGroupLedger.SealAction.RejectedTotal
                || action == BirthGroupLedger.SealAction.RejectedStale
                || action == BirthGroupLedger.SealAction.RejectedInconsistent)
                projectilesState.birthGroupSealsRejected++;
            else if (action == BirthGroupLedger.SealAction.LateIgnored) projectilesState.birthGroupSealLateIgnored++;
        }

        // 接收端组处理（每帧在普通 pending pass 之前）：逐组决策 prepare/commit/释放/结束。
        internal static void TickBirthGroups(BirthHost host)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            float now = BirthHost.Now;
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
                CommitBirthGroupMembers(host, projectilesState.scratchBirthGroupKeys[i], now, true, ref frameCommitted);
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
                    int preparedNow = PrepareBirthGroupMembers(host, key, now);
                    decision = projectilesState.birthGroupLedger.DecideGroup(key, now);
                    if (preparedNow == 0 && decision != BirthGroupLedger.GroupDecision.CommitSameFrame
                        && decision != BirthGroupLedger.GroupDecision.CommitPartial
                        && decision != BirthGroupLedger.GroupDecision.CommitUnsealed) continue;
                }
                if (decision == BirthGroupLedger.GroupDecision.CommitSameFrame)
                    CommitBirthGroupMembers(host, key, now, false, ref frameCommitted);
                else if (decision == BirthGroupLedger.GroupDecision.CommitPartial
                    || decision == BirthGroupLedger.GroupDecision.CommitUnsealed)
                    CommitBirthGroupMembers(host, key, now, true, ref frameCommitted);
            }
        }

        private static int PrepareBirthGroupMembers(BirthHost host, uint key, float now)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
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
                    host.ReturnState(state);
                    continue;
                }
                if (PrepareRemoteProjectile(host, state)) preparedNow++;
                else if (projectilesState.captureLedger.CreationDeferred)
                {
                    // 创建配额不足：保留待 prepare 状态，下一帧继续（按组序，不插队）。
                    projectilesState.birthGroupPrepareSpreadFrames++;
                    break;
                }
                else if (state.birthGroupKey == key)
                {
                    // 模板缺失已单独释放；其他创建失败退回普通 pending。
                    ReleaseBirthGroupMember(projectilesState, state, false);
                }
            }
            return preparedNow;
        }

        private static bool PrepareRemoteProjectile(BirthHost host, NetworkProjectile state)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (state == null || state.projectile != null) return false;
            projectilesState.captureLedger.BeginPrepare();
            bool ok = host.CreatePrepared(state);
            if (!ok)
            {
                if (projectilesState.captureLedger.CreationDeferred || state.birthGroupKey == 0u) return false;
                projectilesState.captureLedger.RecordPrepareFailure();
                return false;
            }
            if (state.projectile == null)
            {
                // auditNoReplicaCreation 等环境开关：没有对象可 prepare，按失败处理。
                projectilesState.captureLedger.RecordPrepareFailure();
                return false;
            }
            projectilesState.pendingProjectiles.Remove(state.id);
            projectilesState.birthGroupLedger.NotePrepared(state.birthGroupKey, state.id, BirthHost.Now);
            BirthGroupTraceRecord(projectilesState, BirthGroupTraceRow.StagePrepare, state.id, state.birthGroupKey, 0, 0, 0);
            return true;
        }

        // 未 prepare/未提交成员释放回普通 pending：保留 state/id/已收样本，清除组键，由旧路径创建。
        internal static void ReleaseBirthGroupMember(EtgMultiplayerProjectilesState projectilesState, NetworkProjectile state, bool templateDeferred)
        {
            if (state == null) return;
            uint key = state.birthGroupKey;
            if (key == 0u) return;
            state.birthGroupKey = 0u;
            if (templateDeferred) projectilesState.birthGroupLedger.NoteTemplateDeferred(key, state.id, BirthHost.Now);
            else projectilesState.birthGroupLedger.NoteReleased(key, state.id, BirthHost.Now);
        }

        private static void CommitBirthGroupMembers(BirthHost host, uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (!releaseUnprepared && !projectilesState.birthGroupLedger.GroupReceivedComplete(key)) return;
            host.CommitWithLeaseDeferral(key, now, releaseUnprepared, ref frameCommitted);
        }

        internal static void CommitBirthGroupBatch(BirthHost host, uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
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
            double groupStart = admitted && ready > 0 ? BirthHost.NowMs() : 0.0;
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
                        AbandonPreparedProjectile(host, state, false);
                    }
                    else CommitPreparedGroupMember(host, state, now);
                    continue;
                }
                // 正常结束和超时结束都要清掉残留 pending 的组键，释放不占提交预算。
                if (projectilesState.pendingProjectiles.TryGetValue(id, out state) && state != null && state.birthGroupKey == key)
                {
                    ReleaseBirthGroupMember(projectilesState, state, false);
                    continue;
                }
                // 账本标为 Prepared 但本地已无对应对象时按失败核销，避免 GroupPreparedOutstanding 卡正。
                if (projectilesState.birthGroupLedger.IsMemberPrepared(key, id))
                    projectilesState.birthGroupLedger.NotePrepareFailed(key, id, now);
            }
            if (projectilesState.birthGroupLedger.GroupPreparedOutstanding(key) == 0) projectilesState.birthGroupLedger.NoteGroupFinished(key);
            if (admitted && ready > 0)
            {
                double elapsed = BirthHost.NowMs() - groupStart;
                projectilesState.birthGroupCommitBatchKey = key;
                projectilesState.birthGroupCommitBatchMembers = ready;
                projectilesState.birthGroupCommitBatchLastMs = elapsed;
                if (elapsed > projectilesState.birthGroupCommitBatchMaxMs) projectilesState.birthGroupCommitBatchMaxMs = elapsed;
            }
        }


        private static bool CommitPreparedGroupMember(BirthHost host, NetworkProjectile state, float now)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (state == null || state.projectile == null) return false;
            uint id = state.id;
            uint committedKey = state.birthGroupKey;
            double started = BirthHost.NowMs();
            if (projectilesState.removedProjectileIds.Contains(id))
            {
                projectilesState.birthGroupCommitTombstoned++;
                projectilesState.birthGroupLedger.NoteCommitTombstoned(state.birthGroupKey, id, now);
                AbandonPreparedProjectile(host, state, true);
                return false;
            }
            Projectile projectile = state.projectile;
            PreparedHideState hide;
            projectilesState.preparedHideStates.TryGetValue(id, out hide);
            // B19/§19.4-2：commit 必须按当前 displayTime/最新样本重新取样，不沿用 prepare 时采样。
            float newest = state.motion.Count > 0 ? state.motion.NewestTime : 0f;
            BirthCommitSample.Plan(state.clock.Seeded, projectilesState.replicaPresentationTime, newest);
            if (!state.clock.Seeded) state.clock.Align(projectilesState.replicaPresentationTime);
            state.clock.Advance(BirthHost.Now - ProjectileMotionHistory.Delay,
                BirthHost.UnpausedDelta, BirthHost.Frame);
            float x, y, z;
            state.clock.SampleTarget(ref state.motion, BirthHost.ExtrapolationLimit,
                state.velocity.x, state.velocity.y, out x, out y, out z);
            Vector2 initialVelocity = BirthHost.InitialVelocity(state, new Vector3(x, y, z));
            state.clientSmoothVel = initialVelocity;
            state.clientSnapped = false;
            state.clientHasPendingSample = false;
            state.clientPendingSampleTime = 0f;
            state.clientVisualAngle = state.angle;
            state.clientVisualAngleInit = true;
            projectile.transform.position = new Vector3(x, y, z);
            state.committedFrame = BirthHost.Frame;
            // F4 恢复顺序（P2 pin）：collider/rb -> 掩码/Reinitialize -> renderer -> projectile.enabled 最后。
            RestorePreparedHideColliders(hide);
            projectile.collidesWithPlayer = (state.flags & 2) != 0;
            int commitIgnoreMask = CollisionMask.LayerToMask(
                CollisionLayer.HighObstacle, CollisionLayer.LowObstacle, CollisionLayer.EnemyCollider,
                CollisionLayer.EnemyHitBox);
            if (!projectile.collidesWithPlayer)
                commitIgnoreMask |= CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox);
            host.IgnoreCollisionLayers(projectile, commitIgnoreMask);
            projectile.UpdateCollisionMask();
            SpeculativeRigidbody rigidbody = projectile.specRigidbody;
            rigidbody.CollideWithTileMap = false;
            rigidbody.Velocity = initialVelocity;
            rigidbody.Reinitialize();
            RestorePreparedHideRenderers(hide);
            host.ApplyVisual(state);
            if (hide != null) projectile.enabled = hide.projectileEnabled;
            else projectile.enabled = true;
            projectilesState.preparedHideStates.Remove(id);
            ReturnPreparedHideState(projectilesState, hide);
            projectilesState.preparedProjectiles.Remove(id);
            projectilesState.preparedProjectileIds.Remove(projectile);
            // #266 F1：提交成功必须记账；漏调 NoteCommitted ⇒ group.Committed 恒 0 ⇒ 组永不 finish。
            projectilesState.birthGroupLedger.NoteCommitted(state.birthGroupKey, id, now); // key 在下一行被清 0，必须先取
            state.birthGroupKey = 0u;
            projectilesState.remoteProjectiles[id] = state;
            projectilesState.remoteProjectileIds[projectile] = id;
            host.StartPresentation(projectile, id);
            host.RecordSpawn(state, now);
            BirthGroupTraceRecord(projectilesState, BirthGroupTraceRow.StageCommit, id, committedKey, 0, 0, 0);
            double enableMs = BirthHost.NowMs() - started;
            projectilesState.birthGroupCommitFrames++;
            projectilesState.birthGroupCommitEnableTotalMs += enableMs;
            if (enableMs > projectilesState.birthGroupCommitEnableMaxMs) projectilesState.birthGroupCommitEnableMaxMs = enableMs;
            // A lease flush may re-enter. Publish and finish the whole commit first.
            if (projectile.IsReflectedBySword) PrefetchTier0Reflection(host, state, projectile);
            return true;
        }

        // The first visual pass combines the host 0x40 bit with the native tier probe.
        internal static void PrefetchTier0Reflection(BirthHost host, NetworkProjectile state, Projectile projectile)
        {
            state.isTier0Reflectable = true;
            state.reflectionLeaseNativeSource = true;
            host.QueueTier0(state, projectile);
        }

        // F4：准备期额外隐藏（只记录本端关掉的项）；g179 tracked 列表保持独立。
        internal static void ApplyPreparedHide(EtgMultiplayerProjectilesState projectilesState, NetworkProjectile state, Projectile projectile, GameObject go)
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

        private static void RestorePreparedHideColliders(PreparedHideState hide, bool restoreRigidbodyEnabled = true)
        {
            if (hide == null) return;
            for (int i = 0; i < hide.colliders.Count; i++)
                if (hide.colliders[i] != null) hide.colliders[i].enabled = true;
            for (int i = 0; i < hide.bodies.Count; i++)
                if (hide.bodies[i] != null) hide.bodies[i].simulated = true;
            if (restoreRigidbodyEnabled && hide.projectile != null && hide.projectile.specRigidbody != null)
                hide.projectile.specRigidbody.enabled = hide.rigidbodyEnabled;
        }

        private static void RestorePreparedHideRenderers(PreparedHideState hide)
        {
            if (hide == null) return;
            for (int i = 0; i < hide.renderers.Count; i++)
                if (hide.renderers[i] != null) hide.renderers[i].enabled = true;
        }

        private static void ReturnPreparedHideState(EtgMultiplayerProjectilesState projectilesState, PreparedHideState hide)
        {
            if (hide == null) return;
            hide.projectile = null;
            hide.renderers.Clear();
            hide.colliders.Clear();
            hide.bodies.Clear();
            projectilesState.preparedHidePool.Push(hide);
        }

        // abort/abandon：先恢复 F4 隐藏项，再 RestoreReusedComponentState（tracked 列表），最后归还池/销毁。
        internal static void AbandonPreparedHideState(EtgMultiplayerProjectilesState projectilesState, uint id, Projectile projectile, bool restoreRigidbodyEnabled = true)
        {
            PreparedHideState hide;
            if (!projectilesState.preparedHideStates.TryGetValue(id, out hide)) return;
            projectilesState.preparedHideStates.Remove(id);
            if (hide == null || !ReferenceEquals(hide.projectile, projectile)) return;
            RestorePreparedHideColliders(hide, restoreRigidbodyEnabled);
            RestorePreparedHideRenderers(hide);
            hide.projectile.enabled = hide.projectileEnabled;
            ReturnPreparedHideState(projectilesState, hide);
        }

        internal static void RestorePreparedDestroyedState(BirthHost host, uint preparedId, Projectile projectile)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            AbandonPreparedHideState(projectilesState, preparedId, projectile, false);
            host.StopPresentation(preparedId, projectile, true);
            host.RestoreReused(projectile);
        }

        internal static void AbandonPreparedProjectile(BirthHost host, NetworkProjectile state, bool destroy)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (state == null) return;
            Projectile projectile = state.projectile;
            if (projectile != null)
            {
                if (projectilesState.cachedOnNetworkProjectileDestroyed != null)
                    projectile.OnDestruction -= projectilesState.cachedOnNetworkProjectileDestroyed;
                projectilesState.watchedProjectiles.Remove(projectile);
                AbandonPreparedHideState(projectilesState, state.id, projectile);
                host.StopPresentation(state.id, projectile, false);
                host.RestoreRange(projectile);
                if (projectile is ArcProjectile) projectile.OnDespawned();
                host.RestoreReused(projectile);
                projectilesState.preparedProjectileIds.Remove(projectile);
            }
            projectilesState.preparedProjectiles.Remove(state.id);
            state.projectile = null;
            if (projectile != null)
            {
                host.RecycleOrDestroy(projectile, destroy);
            }
            host.ReturnState(state);
        }

        internal static void ClearBirthGroupState(BirthHost host)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            // 先恢复 F4 隐藏 + tracked 组件再归还池/销毁（P2 pin abort 顺序）。
            projectilesState.scratchBirthGroupStates.Clear();
            foreach (NetworkProjectile state in projectilesState.preparedProjectiles.Values) projectilesState.scratchBirthGroupStates.Add(state);
            for (int i = 0; i < projectilesState.scratchBirthGroupStates.Count; i++) AbandonPreparedProjectile(host, projectilesState.scratchBirthGroupStates[i], false);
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
            projectilesState.captureLedger.ResetRemoveBatch();
            projectilesState.bankProjectileComponents.Clear();
            projectilesState.captureLedger.ClearBank();
            foreach (NetworkProjectile state in projectilesState.pendingProjectiles.Values) state.birthGroupKey = 0u;
            projectilesState.birthGroupLedger.Reset();
            projectilesState.birthGroupLedger.SetEnabled(!EtgMultiplayerPlugin.birthGroupOff);
            projectilesState.birthGroupTraceHead = 0;
            projectilesState.birthGroupTraceCount = 0;
            projectilesState.birthGroupDiagAt = 0f;
            projectilesState.captureLedger.ResetBirthFlags();
            projectilesState.birthGroupSealsReceived = projectilesState.birthGroupSealsRejected = projectilesState.birthGroupSealLateIgnored = 0;
            projectilesState.birthGroupPrepareSpreadFrames = 0;
            projectilesState.captureLedger.ResetPrepareFailures();
            projectilesState.birthGroupCommitTombstoned = 0;
            projectilesState.birthGroupCommitEnableTotalMs = projectilesState.birthGroupCommitEnableMaxMs = 0.0;
            projectilesState.birthGroupCommitFrames = 0;
            projectilesState.birthGroupCommitBatchKey = 0u;
            projectilesState.birthGroupCommitBatchMembers = 0;
            projectilesState.birthGroupCommitBatchLastMs = projectilesState.birthGroupCommitBatchMaxMs = 0.0;
            projectilesState.birthGroupBatchesSent = projectilesState.birthGroupMembersSent = projectilesState.birthGroupPacketsSent = 0;
            projectilesState.captureLedger.ResetLateCaptures();
            projectilesState.birthGroupSealsSent = projectilesState.birthGroupBytesSent = projectilesState.birthGroupMaxBatch = 0;
            projectilesState.birthGroupFlushFailures = projectilesState.birthGroupFlushAbandoned = projectilesState.birthGroupFallbackFlushes = 0;
            projectilesState.birthGroupOversizeSplits = 0;
            projectilesState.birthGroupLastBatchMillis = 0f;
        }

        internal static void BirthGroupDiagLog(BirthHost host)
        {
            EtgMultiplayerProjectilesState projectilesState = host.State;
            if (!BirthHost.DiagEnabled) return;
            float now = BirthHost.Now;
            if (now - projectilesState.birthGroupDiagAt < 1f) return;
            projectilesState.birthGroupDiagAt = now;
            host.Log("[diag] birthgroup send= batches/" + projectilesState.birthGroupBatchesSent + " members/" + projectilesState.birthGroupMembersSent
                + " packets/" + projectilesState.birthGroupPacketsSent + " seals/" + projectilesState.birthGroupSealsSent + " bytes/" + projectilesState.birthGroupBytesSent
                + " maxBatch/" + projectilesState.birthGroupMaxBatch + " fallback/" + projectilesState.birthGroupFallbackFlushes
                + " lateCaptures/" + projectilesState.captureLedger.LateCaptures + " flushFail/" + projectilesState.birthGroupFlushFailures
                + " flushMs/" + projectilesState.birthGroupLastBatchMillis.ToString("0.00")
                + " | recv= seals/" + projectilesState.birthGroupSealsReceived + " sealRej/" + projectilesState.birthGroupSealsRejected
                + " groups/" + projectilesState.birthGroupLedger.GroupsOpened + " prepares/" + projectilesState.birthGroupLedger.CommittedMembers
                + " prepareFail/" + projectilesState.captureLedger.PrepareFailures + " tombstone/" + projectilesState.birthGroupCommitTombstoned
                + " overflowGroups/" + projectilesState.birthGroupLedger.OverflowEvictedGroups + " overflowMembers/" + projectilesState.birthGroupLedger.OverflowEvictedMembers
                + " missing/" + projectilesState.birthGroupLedger.MissingMembers + " unsealed/" + projectilesState.birthGroupLedger.UnsealedGroups
                + " unprepared/" + projectilesState.birthGroupLedger.UnpreparedAtDeadline
                + " split/" + projectilesState.birthGroupLedger.SplitMembers + "/" + projectilesState.birthGroupLedger.SplitFrames
                + " held/" + projectilesState.birthGroupLedger.HeldInPendingCount + " prepared/" + projectilesState.preparedProjectiles.Count
                + " commitMs/" + projectilesState.birthGroupCommitEnableMaxMs.ToString("0.00")
                + " groupMaxMs/" + projectilesState.birthGroupCommitBatchMaxMs.ToString("0.00"));
        }

        // native 诊断桥（#25 tombstone 计数先例）：返回一行有界计数，不改变行为。
        internal static string ProjectileBirthGroupCounters(EtgMultiplayerProjectilesState projectilesState)
        {
            return "off=" + (EtgMultiplayerPlugin.birthGroupOff ? 1 : 0)
                + ";batches=" + projectilesState.birthGroupBatchesSent + ";members=" + projectilesState.birthGroupMembersSent
                + ";packets=" + projectilesState.birthGroupPacketsSent + ";sealsSent=" + projectilesState.birthGroupSealsSent
                + ";bytes=" + projectilesState.birthGroupBytesSent + ";maxBatch=" + projectilesState.birthGroupMaxBatch
                + ";fallback=" + projectilesState.birthGroupFallbackFlushes + ";lateCaptures=" + projectilesState.captureLedger.LateCaptures
                + ";flushFail=" + projectilesState.birthGroupFlushFailures + ";abandoned=" + projectilesState.birthGroupFlushAbandoned
                + ";sealsRecv=" + projectilesState.birthGroupSealsReceived + ";sealsRej=" + projectilesState.birthGroupSealsRejected
                + ";ledgerSeals=" + projectilesState.birthGroupLedger.SealsAccepted
                + ";groups=" + projectilesState.birthGroupLedger.GroupsOpened
                + ";committedGroups=" + projectilesState.birthGroupLedger.CommittedGroups
                + ";committedMembers=" + projectilesState.birthGroupLedger.CommittedMembers
                + ";overflowGroups=" + projectilesState.birthGroupLedger.OverflowEvictedGroups + ";overflowMembers=" + projectilesState.birthGroupLedger.OverflowEvictedMembers
                + ";missing=" + projectilesState.birthGroupLedger.MissingMembers
                + ";unsealed=" + projectilesState.birthGroupLedger.UnsealedGroups
                + ";prepareFail=" + projectilesState.captureLedger.PrepareFailures
                + ";tombstone=" + projectilesState.birthGroupCommitTombstoned
                + ";unprepared=" + projectilesState.birthGroupLedger.UnpreparedAtDeadline
                + ";splitMembers=" + projectilesState.birthGroupLedger.SplitMembers
                + ";splitFrames=" + projectilesState.birthGroupLedger.SplitFrames
                + ";prepared=" + projectilesState.preparedProjectiles.Count
                + ";held=" + projectilesState.birthGroupLedger.HeldInPendingCount
                + ";commitMaxMs=" + projectilesState.birthGroupCommitEnableMaxMs.ToString("0.00")
                + ";groupKey=" + projectilesState.birthGroupCommitBatchKey
                + ";groupReady=" + projectilesState.birthGroupCommitBatchMembers
                + ";groupMs=" + projectilesState.birthGroupCommitBatchLastMs.ToString("0.00")
                + ";groupMaxMs=" + projectilesState.birthGroupCommitBatchMaxMs.ToString("0.00");
        }
    }
}
