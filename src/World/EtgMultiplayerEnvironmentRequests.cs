using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static class WorldPacketAccess
        {
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int RoomRecordSize = EtgMultiplayerPlugin.RoomRecordSize;
            internal const int MaxPeers = EtgMultiplayerPlugin.MaxPeers;
            internal const int CorpseMaxRecordsPerPacket = EtgMultiplayerPlugin.CorpseMaxRecordsPerPacket;
            internal const int CorpseRecordSize = EtgMultiplayerPlugin.CorpseRecordSize;
            internal const int CorpseRemovalMaxPerPacket = EtgMultiplayerPlugin.CorpseRemovalMaxPerPacket;
            internal const int CorpseKickRecordSize = EtgMultiplayerPlugin.CorpseKickRecordSize;
            internal const int CorpseBlastFxHeader = EtgMultiplayerPlugin.CorpseBlastFxHeader;
            internal const int CorpseBlastFxMaxPoints = EtgMultiplayerPlugin.CorpseBlastFxMaxPoints;
            internal const int CorpseBlastFxPointSize = EtgMultiplayerPlugin.CorpseBlastFxPointSize;
            internal const int MineCartPacketSize = EtgMultiplayerPlugin.MineCartPacketSize;
            internal const int MineCartRiderCountOffset = EtgMultiplayerPlugin.MineCartRiderCountOffset;
            internal const int MineCartDriverOffset = EtgMultiplayerPlugin.MineCartDriverOffset;
            internal const int MineCartCapacity = EtgMultiplayerPlugin.MineCartCapacity;
            internal const int BossRewardChestPacketSize = EtgMultiplayerPlugin.BossRewardChestPacketSize;
            internal const byte MsgFloorDescriptor = EtgMultiplayerPlugin.MsgFloorDescriptor;
            internal const byte MsgFloorReady = EtgMultiplayerPlugin.MsgFloorReady;
            internal const byte MsgRoomSeal = EtgMultiplayerPlugin.MsgRoomSeal;
            internal const byte MsgGoopOps = EtgMultiplayerPlugin.MsgGoopOps;
            internal const byte MsgGoopRequest = EtgMultiplayerPlugin.MsgGoopRequest;
            internal const byte MsgGoopDefinitions = EtgMultiplayerPlugin.MsgGoopDefinitions;
            internal const byte MsgGoopBaselineBegin = EtgMultiplayerPlugin.MsgGoopBaselineBegin;
            internal const byte MsgGoopChunk = EtgMultiplayerPlugin.MsgGoopChunk;
            internal const byte MsgGoopBaselineEnd = EtgMultiplayerPlugin.MsgGoopBaselineEnd;
            internal const byte MsgRoomState = EtgMultiplayerPlugin.MsgRoomState;
            internal const byte MsgTableFlip = EtgMultiplayerPlugin.MsgTableFlip;
            internal const byte MsgEnvironmentState = EtgMultiplayerPlugin.MsgEnvironmentState;
            internal const byte MsgEnvironmentAck = EtgMultiplayerPlugin.MsgEnvironmentAck;
            internal const byte MsgGoopBaselineApplied = EtgMultiplayerPlugin.MsgGoopBaselineApplied;
            internal const byte MsgCorpseState = EtgMultiplayerPlugin.MsgCorpseState;
            internal const byte MsgCorpseRemove = EtgMultiplayerPlugin.MsgCorpseRemove;
            internal const byte MsgCorpseKick = EtgMultiplayerPlugin.MsgCorpseKick;
            internal const byte MsgCorpseBlastFx = EtgMultiplayerPlugin.MsgCorpseBlastFx;
            internal const byte MsgMineCartRequest = EtgMultiplayerPlugin.MsgMineCartRequest;
            internal const byte MsgMineCartState = EtgMultiplayerPlugin.MsgMineCartState;
            internal const byte MineCartOpBoard = EtgMultiplayerPlugin.MineCartOpBoard;
            internal const byte MineCartOpPose = EtgMultiplayerPlugin.MineCartOpPose;
            internal const byte MineCartKindState = EtgMultiplayerPlugin.MineCartKindState;
            internal const byte MineCartNoDriver = EtgMultiplayerPlugin.MineCartNoDriver;
            internal const byte EnvironmentAckBusy = EtgMultiplayerPlugin.EnvironmentAckBusy;
            internal const byte BigShotgunEnvironmentKind = EtgMultiplayerPlugin.BigShotgunEnvironmentKind;
            internal const byte EnvironmentChest = EtgMultiplayerPlugin.EnvironmentChest;

            internal static void LogGoopOpsAreaOutOfRange(string source, byte kind, ulong opId, float ax, float ay, int length)
            {
                EtgMultiplayerPlugin.LogGoopOpsAreaOutOfRange(source, kind, opId, ax, ay, length);
            }

        }

        // Drains queued host-side request applications, up to two per frame,
        // rotating between connections (least-recently-served first) so one
        // flooding client cannot monopolise the queue.  Two per frame is the
        // same budget the blank queue uses: a legitimate burst (an explosive
        // barrel's chain breaking several props at once) must not leave its
        // last request older than the plan's queue bound (7.1: a message may
        // not sit 200ms just because the queue is not full), and a request
        // whose object is already terminal never reaches this queue at all.
        private void TickHostEnvironmentRequests(bool crestOnly = false)
        {
            int attempts = Math.Min(HostEnvironmentRequestsPerFrame, environmentState.pendingHostEnvironmentCount);
            for (int budget = 0; budget < attempts; budget++)
            {
                if (environmentState.pendingHostEnvironmentCount == 0) return;
                HostEnvironmentQueue queue = null;
                PendingEnvironmentRequest crestRequest = null;
                int scanned = 0;
                int total = environmentState.pendingHostEnvironmentRequests.Count;
                while (scanned <= total && queue == null)
                {
                    environmentState.replayQueue.WrapHostCursor(environmentState.pendingHostEnvironmentRequests.Count);
                    if (environmentState.pendingHostEnvironmentRequests.Count == 0) break;
                    HostEnvironmentQueue candidate = environmentState.pendingHostEnvironmentRequests[environmentState.pendingHostEnvironmentCursor];
                    if (candidate.requests.Count > 0)
                    {
                        if (!crestOnly) { queue = candidate; break; }
                        int queued = candidate.requests.Count;
                        for (int index = 0; index < queued; index++)
                        {
                            PendingEnvironmentRequest candidateRequest = candidate.requests.Dequeue();
                            if (crestRequest == null && candidateRequest.crestOffering != null) crestRequest = candidateRequest;
                            else candidate.requests.Enqueue(candidateRequest);
                        }
                        if (crestRequest != null) { queue = candidate; break; }
                        environmentState.replayQueue.SkipHostQueue();
                        scanned++;
                        continue;
                    }
                    environmentState.pendingHostEnvironmentRequests.RemoveAt(environmentState.pendingHostEnvironmentCursor);
                    environmentState.replayQueue.WrapHostCursor(environmentState.pendingHostEnvironmentRequests.Count);
                    scanned++;
                }
                if (queue == null) return;
                PendingEnvironmentRequest request = crestRequest ?? queue.requests.Dequeue();
                environmentState.replayQueue.HostRequestDequeued(environmentState.pendingHostEnvironmentRequests.Count);
                // The retained Peer can be rebound in place. Do not settle an old
                // request (even as Unknown) against the new ledger or its in-flight count.
                if (request.bigShotgunBinding != 0u && !CurrentBigShotgunOwner(request, queue.connection))
                {
                    environmentState.environmentRequestsStale++;
                    continue;
                }
                // Isolation re-check at apply time: a request admitted before a floor
                // change, a reconnect or a new session must not run against the new
                // world.
                if (request.epoch != sessionEpoch || request.floor != hostFloorCounter
                    || (request.connectionGeneration != 0
                        && (queue.connection == null
                            || queue.connection.connectionGeneration != request.connectionGeneration)))
                {
                    environmentState.environmentRequestsStale++;
                    if (queue.connection != null && queue.connection.environmentInFlight > 0)
                        queue.connection.environmentInFlight--;
                    if (request.crestOffering != null)
                    {
                        CrestOfferingTransaction transaction;
                        if (crestOfferings.TryGetValue(request.crestOffering.operation, out transaction))
                            RejectCrestOffering(transaction);
                        continue;
                    }
                    if (queue.connection != null)
                        queue.connection.environmentLedger.Update(request.txn, EnvironmentAckUnknown);
                    SendEnvironmentAck(request.source, EnvironmentAckUnknown, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                    continue;
                }
                if (queue.connection != null && queue.connection.environmentInFlight > 0)
                    queue.connection.environmentInFlight--;
                long deferredStart = profileClock.ElapsedTicks;
                if (request.crestOffering != null)
                {
                    CrestOfferingTransaction transaction;
                    if (crestOfferings.TryGetValue(request.crestOffering.operation, out transaction))
                        BeginCrestOffering(transaction, request.slot);
                }
                else if (request.packet[25] == EnvironmentChest && request.packet[24] == EnvironmentTruthChestUnsealed)
                {
                    int id = BitConverter.ToInt32(request.packet, 8);
                    byte answer = ApplyTruthChestRequest(id);
                    if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
                    {
                        queue.requests.Enqueue(request);
                        environmentState.replayQueue.HostRequestQueued();
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, id, 0f);
                }
                else if (request.packet[25] == BigShotgunEnvironmentKind)
                {
                    byte answer = ApplyBigShotgunRequest(request.packet, request.slot);
                    if (!CurrentBigShotgunOwner(request, queue.connection)) continue; // Native callbacks can retire the owner.
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == RatTrapdoorWire.EnvironmentKind)
                {
                    byte answer = ApplyRatTrapdoorRequest(RatTrapdoorWire.Read(request.packet));
                    if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
                    {
                        queue.requests.Enqueue(request);
                        environmentState.replayQueue.HostRequestQueued();
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == NpcBlocknerWire.EnvironmentKind)
                {
                    byte answer = ApplyNpcBlocknerRequest(request.packet, request.slot);
                    if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
                    {
                        queue.requests.Enqueue(request);
                        environmentState.replayQueue.HostRequestQueued();
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == FireplaceWire.EnvironmentKind)
                {
                    byte answer = ApplyFireplaceRequest(request.packet, request.slot,
                        Time.unscaledTime - request.receivedAt < FireplacePositionWaitSeconds);
                    if (answer == EnvironmentAckBusy)
                    {
                        queue.requests.Enqueue(request);
                        environmentState.replayQueue.HostRequestQueued();
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == KickableWire.EnvironmentKind)
                {
                    byte answer = ApplyKickableRequest(request.packet, request.slot);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == TorchWire.EnvironmentKind)
                {
                    byte answer = ApplyTorchRequest(request.torch);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, request.torch.Id, 0f);
                }
                else if (request.packet[25] == DemonFaceWaterWire.EnvironmentKind)
                {
                    byte answer = ApplyDemonFaceWaterRequest(request.demonFaceWater);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, request.demonFaceWater.Id, 0f);
                }
                else if (request.packet[25] == CrestDoorWire.EnvironmentKind)
                {
                    queue.connection.environmentLedger.Update(request.txn, EnvironmentAckUnknown);
                    SendEnvironmentAck(request.source, EnvironmentAckUnknown, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[24] == HangingInteractionPolicy.RequestStatus)
                {
                    byte answer = ApplyHangingInteractionRequest(request.packet, request.slot);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.personalVariant != null)
                {
                    byte answer = ApplyNpcPersonalVariant(request.personalVariant, queue.connection.participantId);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, request.personalVariant.source, 0f);
                }
                else if (request.packet[24] == EnvironmentTrapRequest)
                {
                    if (!TryApplyQueuedEnvironmentTrapRequest(request, queue.connection.environmentLedger))
                    {
                        queue.requests.Enqueue(request);
                        environmentState.replayQueue.HostRequestQueued();
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                }
                else
                {
                    byte answer = ApplyEnvironmentRequest(request.packet, request.slot, request.txn, request.source);
                    queue.connection.environmentLedger.Update(request.txn,
                        answer == EnvironmentAckBusy ? EnvironmentLedgerRetryable : answer);
                }
                // The native Break()/damage is 5-8ms and runs here, not in the pump:
                // it belongs to the receive-path budget the gate reads.
                PerfDeferredWork(ProfileSeconds(profileClock.ElapsedTicks - deferredStart) * 1000.0,
                    "env-request");
                PerfBusinessApplied(request.receivedAt, "env-request");
            }
        }

        private void ResetEnvironmentScanBudget()
        {
            environmentState.environmentScansThisFrame = 0;
            environmentState.replayQueue.BeginReceiveFrame();
        }

        // Remaining allowance for the dedicated replay paths; the general queue has its own drain budget.
        private bool EnvironmentReplayAllowed()
        {
            if (environmentState.environmentReplaysThisFrame <= 0 || !EnvironmentSceneReady() || ClientRecoveryEnvironmentHeld()) return false;
            environmentState.replayQueue.ConsumeReplay();
            return true;
        }

        private bool ClientRecoveryEnvironmentHeld()
        {
            return IsClient && (clientRecoveryRequired || clientHostResumeRequired
                || gunSoulWorldRecovering) && !gunSoulWorldRecoveryReady;
        }

        private void DeferEnvironmentReplay(int id, byte[] packet, bool readyForUpdate = false)
        {
            if (!environmentState.pendingEnvironmentReplays.ContainsKey(id))
            {
                if (environmentState.pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity)
                {
                    // Keep the revision for ordering, but let its next snapshot retry admission.
                    // A repeated trap trigger must not start a fresh replay window.
                    EnvironmentState unresolved;
                    if (packet[25] != EnvironmentTrap && environmentState.environmentStates.TryGetValue(id, out unresolved))
                        unresolved.replayOnSnapshotAt = Time.unscaledTime;
                    return;
                }
                environmentState.environmentReplaysDeferred++;
            }
            environmentState.pendingEnvironmentReplays[id] = (byte[])packet.Clone();
            environmentState.pendingEnvironmentReplayDeferredAt[id] = Time.unscaledTime;
            // R3：记这一次尝试。首次排队开始一个"重放 episode"，随后的重排继续累加。
            int replayAttempts;
            if (!environmentState.pendingEnvironmentReplayAttempts.TryGetValue(id, out replayAttempts))
            {
                replayAttempts = 0;
                environmentState.pendingEnvironmentReplayFirstAt[id] = Time.unscaledTime;
            }
            environmentState.pendingEnvironmentReplayAttempts[id] = replayAttempts + 1;
            environmentState.pendingEnvironmentReplayAt[id] = Time.unscaledTime + (readyForUpdate ? 0f : EnvironmentReplayRetrySeconds);
            if (environmentState.pendingEnvironmentReplayAttempts[id] >= EnvironmentReplayMaxAttempts)
                environmentState.pendingEnvironmentReplayAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;
            // Isolation identity at admission: the drain re-checks it before
            // replaying, so a packet parked before a floor change or a new
            // session can never be applied to the next world (review P1-02).
            environmentState.pendingEnvironmentReplayEpoch[id] = sessionEpoch;
            environmentState.pendingEnvironmentReplayFloor[id] = myFloor;
            if (environmentState.pendingEnvironmentReplays.Count > environmentState.environmentReplaysPendingMax)
                environmentState.environmentReplaysPendingMax = environmentState.pendingEnvironmentReplays.Count;
        }

        // 终态另走低频重放。普通状态至少给满时间和次数，再结束这一轮。
        private bool EnvironmentReplayEpisodeExhausted(int id)
        {
            int attempts;
            float first;
            if (!environmentState.pendingEnvironmentReplayAttempts.TryGetValue(id, out attempts)) return false;
            if (!environmentState.pendingEnvironmentReplayFirstAt.TryGetValue(id, out first)) return false;
            if (attempts < EnvironmentReplayMaxAttempts) return false;
            return Time.unscaledTime - first >= EnvironmentReplayAttemptWindowSeconds;
        }

        private void EnvironmentReplayEpisodeClear(int id)
        {
            environmentState.pendingEnvironmentReplayAttempts.Remove(id);
            environmentState.pendingEnvironmentReplayFirstAt.Remove(id);
        }

        private bool DiscardExpiredTrapReplay(int id)
        {
            float first;
            if (!environmentState.pendingEnvironmentReplayFirstAt.TryGetValue(id, out first)) return false;
            if (Time.unscaledTime - first < EnvironmentReplayAttemptWindowSeconds
                && environmentState.environmentStates[id].snapshotReplayCycles == 0) return false;
            environmentState.environmentReplaysStale++;
            EnvironmentReplayEpisodeClear(id);
            return true;
        }

        private void ClearPendingEnvironmentReplay(int id)
        {
            environmentState.pendingEnvironmentReplays.Remove(id);
            environmentState.pendingEnvironmentReplayAt.Remove(id);
            environmentState.pendingEnvironmentReplayDeferredAt.Remove(id);
            environmentState.pendingEnvironmentReplayEpoch.Remove(id);
            environmentState.pendingEnvironmentReplayFloor.Remove(id);
            EnvironmentReplayEpisodeClear(id);
        }

        // Drains parked replays a couple per frame, ahead of the slow 0.75s
        // environment tick, so a room-entry burst is spread over frames instead
        // of landing in one.
        private void DrainEnvironmentReplays(int budget)
        {
            if (ClientRecoveryEnvironmentHeld() || environmentState.pendingEnvironmentReplays.Count == 0) return;
            while (budget > 0 && environmentState.pendingEnvironmentReplays.Count > 0)
            {
                int id = 0;
                bool ready = false;
                foreach (int key in environmentState.pendingEnvironmentReplays.Keys)
                {
                    float due;
                    if (environmentState.pendingEnvironmentReplayAt.TryGetValue(key, out due) && Time.unscaledTime < due) continue;
                    id = key;
                    ready = true;
                    break;
                }
                if (!ready) return;
                byte[] packet = environmentState.pendingEnvironmentReplays[id];
                environmentState.pendingEnvironmentReplays.Remove(id);
                environmentState.pendingEnvironmentReplayAt.Remove(id);
                environmentState.pendingEnvironmentReplayDeferredAt.Remove(id);
                uint pendingEpoch;
                int pendingFloor;
                environmentState.pendingEnvironmentReplayEpoch.TryGetValue(id, out pendingEpoch);
                environmentState.pendingEnvironmentReplayFloor.TryGetValue(id, out pendingFloor);
                environmentState.pendingEnvironmentReplayEpoch.Remove(id);
                environmentState.pendingEnvironmentReplayFloor.Remove(id);
                budget--;
                // Isolation re-check: a replay parked before the floor changed
                // must be dropped, not applied to the new floor's objects.
                if (pendingEpoch != sessionEpoch || pendingFloor != myFloor)
                {
                    environmentState.environmentReplaysStale++;
                    EnvironmentReplayEpisodeClear(id);
                    continue;
                }
                long replayStart = profileClock.ElapsedTicks;
                byte status = packet[24], kind = packet[25];
                bool done;
                if (kind == EnvironmentChest && !TryReplayBossRewardChestBirth(id)) done = false;
                else if (status == EnvironmentSpawned && kind == EnvironmentChest) done = true;
                else if (status == EnvironmentSpawned && kind == EnvironmentTableSpawn)
                    done = TrySpawnFoldingTable(environmentState.environmentStates[id]);
                else if (status == EnvironmentOpened && kind == EnvironmentChest)
                    done = TryReplayChestOpen(id, new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)));
                else if (status == EnvironmentAlive && kind == EnvironmentMajor)
                    done = TryReplayMajorHitPoints(id, new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)),
                        BitConverter.ToSingle(packet, 28));
                else if (status == EnvironmentAlive) done = true;
                else done = TryReplayEnvironmentState(packet);
                if (done) ConfirmEnvironmentApplied(packet);
                // Still not resolvable: park it again unless it is a plain
                // "alive" state, which needs no replay at all.
                if (!done && (kind != EnvironmentTrap || environmentState.pendingEnvironmentReplayFirstAt.ContainsKey(id)))
                {
                    int attempts;
                    if ((IsColumnTerminalStatus(kind, status)
                            || (status == EnvironmentBroken && kind == EnvironmentChest)
                            || (kind == EnvironmentChest && (status == EnvironmentChestCarried
                                || status == EnvironmentChestMimicTransformed || (packet[27] & 12) != 0))
                            || (kind == EnvironmentPedestal && status == EnvironmentBroken))
                        && environmentState.pendingEnvironmentReplayAttempts.TryGetValue(id, out attempts)
                        && attempts >= EnvironmentReplayMaxAttempts)
                    {
                        // Host snapshots repeat the same revision, so dropping an unresolved
                        // break here would make it permanently invisible to the deduplicator.
                        DeferEnvironmentReplay(id, packet);
                        environmentState.pendingEnvironmentReplayAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;
                    }
                    else if (EnvironmentReplayEpisodeExhausted(id))
                    {
                        // R3：掐掉热循环（计数 + 首批 8 条一行日志，之后只计数）。
                        EnvironmentReplayEpisodeClear(id);
                        EnvironmentState unresolved;
                        if (environmentState.environmentStates.TryGetValue(id, out unresolved))
                        {
                            int shift = unresolved.snapshotReplayCycles < 4 ? unresolved.snapshotReplayCycles : 4;
                            float backoff = EnvironmentTerminalReplayRetrySeconds * (1 << shift);
                            if (backoff > EnvironmentSnapshotReplayMaxBackoffSeconds)
                                backoff = EnvironmentSnapshotReplayMaxBackoffSeconds;
                            unresolved.snapshotReplayCycles++;
                            unresolved.replayOnSnapshotAt = Time.unscaledTime + backoff;
                        }
                        environmentState.environmentReplaysGaveUp++;
                        if (environmentState.environmentReplaysGiveUpLogged < EnvironmentReplayGiveUpLogCap)
                        {
                            environmentState.environmentReplaysGiveUpLogged++;
                            LogBoth("ENV-REPLAY-GIVEUP id=" + id + " kind=" + kind + " status=" + status
                                + " attempts=" + EnvironmentReplayMaxAttempts);
                        }
                    }
                    else DeferEnvironmentReplay(id, packet);
                }
                else if (done) EnvironmentReplayEpisodeClear(id);
                PerfDeferredWork(ProfileSeconds(profileClock.ElapsedTicks - replayStart) * 1000.0,
                    "env-replay");
            }
        }

        private bool EnvironmentScanAllowed()
        {
            if (environmentState.environmentScansThisFrame >= EnvironmentScansPerFrame)
            {
                environmentState.environmentScanBudgetHits++;
                return false;
            }
            environmentState.environmentScansThisFrame++;
            return true;
        }

        private void EnvironmentLogThrottled(string channel, string message)
        {
            float last;
            if (environmentState.environmentLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                environmentState.logSuppression.CountSuppressedLog();
                return;
            }
            environmentState.environmentLogLast[channel] = Time.unscaledTime;
            LogBoth(message + environmentState.logSuppression.SuppressionSuffix);
            environmentState.logSuppression.LogEmitted();
        }

        // B-1（第 22 轮裁定）：`PathingTrapController` 读数 —— 本端每 2s 一行（口径同 `[env-vis trap]`，
        // 有界）。判据面：四端 `param`/`index`/`pos` 是否一致；若一致就不必做 B-2 的相位复述。
        // `decompiled/PathingTrapController.cs:78,87,212-260`：它自己由 `PathMover` 沿路径推进，
        // 朝向/动画由 `specRigidbody.Velocity` 决定；`PathMover` 的公开面见 `decompiled/PathMover.cs:8,46,69,137,209,217`。
        private void LogPathingTrapVis()
        {
            if (!verboseLogs || !sessionStarted) return;
            if (Time.unscaledTime - environmentState.pathingTrapVisAt < 2f) return;
            environmentState.pathingTrapVisAt = Time.unscaledTime;
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (dungeon == null || Dungeon.IsGenerating) return;
            if (!ReferenceEquals(environmentState.pathingTrapVisDungeon, dungeon) || environmentState.pathingTrapVisCache == null)
            {
                environmentState.pathingTrapVisDungeon = dungeon;
                environmentState.pathingTrapVisCache = UnityEngine.Object.FindObjectsOfType<PathingTrapController>();
            }
            for (int i = 0; i < environmentState.pathingTrapVisCache.Length; i++)
            {
                PathingTrapController trap = environmentState.pathingTrapVisCache[i];
                if (trap == null) continue;
                PathMover mover = trap.GetComponent<PathMover>();
                if (mover == null) continue;
                Vector2 position = trap.transform.position;
                Vector2 velocity = trap.specRigidbody != null ? trap.specRigidbody.Velocity : Vector2.zero;
                LogBoth("[env-vis pathing] tag=" + EnvVisTag() + " id=" + EnvironmentId(EnvironmentTrap, trap)
                    + " param=" + mover.GetParametrizedPathPosition().ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                    + " index=" + mover.CurrentIndex
                    + " pos=" + position.x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + "," + position.y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " paused=" + (mover.Paused ? 1 : 0)
                    + " vel=" + velocity.magnitude.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " nodes=" + (mover.Path != null && mover.Path.nodes != null ? mover.Path.nodes.Count : 0));
            }
        }
        private static bool IsReceiptTerminal(byte kind, byte status)
        {
            // Triggered traps may repeat; the host additionally checks terminalTrigger on the state.
            const ulong brokenKinds = (1UL << EnvironmentMinor) | (1UL << EnvironmentMajor)
                | (1UL << EnvironmentObject) | (1UL << EnvironmentColumn)
                | (1UL << EnvironmentPedestal) | (1UL << EnvironmentChest);
            const ulong chestStatuses = (1UL << EnvironmentOpened) | (1UL << EnvironmentChestMimicTransformed)
                | (1UL << EnvironmentChestFuseExploded) | (1UL << EnvironmentChestFuseKilled);
            return EnvironmentRefactorRules.IsReceiptTerminal(kind, status, brokenKinds, chestStatuses,
                EnvironmentChest, EnvironmentTrap, EnvironmentBroken, EnvironmentTriggered);
        }

        private static bool IsReceiptTerminal(EnvironmentState state)
        {
            return IsReceiptTerminal(state.kind, state.lastStatus)
                && (state.kind != EnvironmentTrap || state.terminalTrigger);
        }

        private int RefreshTerminalPeers()
        {
            int seenSlots = 0;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot > MaxPeers || peer.lastRx >= PeerTimeout || !PeerSendable(pair.Key)) continue;
                environmentState.ObserveTerminalPeer(peer);
                seenSlots |= 1 << slot;
            }
            return environmentState.FinishTerminalRefresh(seenSlots);
        }

        private void HandleTerminalReceipt(byte[] packet, Peer connection)
        {
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot > MaxPeers || packet[5] != slot) return;
            EnvironmentState state;
            int id = BitConverter.ToInt32(packet, 8);
            if (!environmentState.environmentStates.TryGetValue(id, out state) || !IsReceiptTerminal(state)
                || state.revision != BitConverter.ToUInt32(packet, 12)
                || state.kind != packet[26] || state.lastStatus != packet[27]) return;
            environmentState.RecordTerminalReceipt(connection, id, EnvironmentRefactorRules.TerminalStamp(state.kind, state.lastStatus, state.revision));
        }

        private void ConfirmEnvironmentApplied(byte[] packet)
        {
            if (!IsClient || !IsReceiptTerminal(packet[25], packet[24])) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(BitConverter.ToInt32(packet, 8), out state)
                || state.revision != BitConverter.ToUInt32(packet, 12)
                || state.kind != packet[25] || state.lastStatus != packet[24]) return;
            state.terminalApplied = true;
            if (!HasManualPeer || mySlot == 0 || ClientRecoveryEnvironmentHeld()) return;
            byte[] receipt = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(receipt, 0, Magic);
            receipt[4] = MsgEnvironmentState;
            receipt[5] = mySlot;
            receipt[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(receipt, 8, unchecked((uint)state.id));
            ProjectileWire.WriteUInt32(receipt, 12, state.revision);
            receipt[24] = EnvironmentAppliedReceipt;
            receipt[26] = state.kind;
            receipt[27] = state.lastStatus;
            SendWorldPacket(receipt, manualPeer);
        }


        // Host side: validate a client's environment damage/break/chest request
        // inside the receive pump and queue it.  The native work (a Break() with
        // VFX and debris, measured 5-8ms) runs in ApplyEnvironmentRequest from
        // the per-frame tick, so it cannot inflate the receive budget.
        private void HandleEnvironmentRequest(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            if (IsNpcPersonalVariantPacket(packet))
            {
                HandleNpcPersonalVariantRequest(packet, connection);
                return;
            }
            if (packet == null || packet.Length < EnvironmentPacketSize || packet[7] != ProtocolRevision
                || packet.Length != EnvironmentPacketSize && packet[25] != RatTrapdoorWire.EnvironmentKind) return;
            if (packet[25] == EnvironmentRoomClearDrop)
            {
                HandleRoomClearDrop(packet, connection);
                return;
            }
            if (packet[25] == EnvironmentChestPreview)
            {
                HandleChestPreviewRequest(packet, connection);
                return;
            }
            if (packet.Length == EnvironmentPacketSize && packet[25] == 0 && packet[24] == EnvironmentAppliedReceipt)
            {
                HandleTerminalReceipt(packet, connection);
                return;
            }
            if (packet[25] == RatMazeWire.EnvironmentKind)
            {
                HandleRatMazeInput(packet, connection);
                return;
            }
            bool ratTrapdoor = packet[25] == RatTrapdoorWire.EnvironmentKind;
            if (ratTrapdoor && (packet[24] == RatTrapdoorWire.State || packet[5] != connection.assignedSlot)) return;
            if (packet[25] == EnvironmentCursePot)
            {
                HandleCursePotRequest(packet, connection);
                return;
            }
            bool fireplace = packet[25] == FireplaceWire.EnvironmentKind;
            bool blockner = packet[25] == NpcBlocknerWire.EnvironmentKind;
            bool bigShotgun = packet[25] == BigShotgunEnvironmentKind;
            uint bigShotgunBinding = bigShotgun ? currentEnvelopeBinding : 0u;
            if (bigShotgun && (packet[5] != connection.assignedSlot || bigShotgunBinding == 0u
                || bigShotgunBinding != connection.originBinding)) return;
            if (blockner && (packet[24] != EnvironmentTrapRequest || packet[5] != connection.assignedSlot)) return;
            bool crest = packet[25] == CrestDoorWire.EnvironmentKind;
            if (crest && (packet[24] != CrestDoorWire.RequestStatus
                || packet[5] != connection.assignedSlot)) return;
            bool kickable = packet[25] == KickableWire.EnvironmentKind;
            bool torch = packet[25] == TorchWire.EnvironmentKind;
            TorchEvent torchValue = torch ? TorchWire.Read(packet) : new TorchEvent();
            if (torch && (!torchValue.Request || torchValue.Slot != connection.assignedSlot)) return;
            bool demonFace = packet[25] == DemonFaceWaterWire.EnvironmentKind;
            DemonFaceWaterEvent water = demonFace ? DemonFaceWaterWire.Read(packet) : new DemonFaceWaterEvent();
            if (demonFace && (!water.Request || water.Slot != connection.assignedSlot)) return;
            FireplaceEvent fireplaceValue;
            if (fireplace && (!FireplaceWire.TryRead(packet, Magic, ProtocolRevision, true, out fireplaceValue)
                || fireplaceValue.Slot != connection.assignedSlot)) return;
            KickableEvent kickableValue;
            if (kickable && (!KickableWire.TryRead(packet, Magic, ProtocolRevision, true, out kickableValue)
                || kickableValue.Slot != connection.assignedSlot)) return;
            byte status = packet[24];
            bool hanging = status == HangingInteractionPolicy.RequestStatus;
            if (hanging && (packet[25] != EnvironmentTrap || packet[5] != connection.assignedSlot)) return;
            bool truthChest = packet[25] == EnvironmentChest && status == EnvironmentTruthChestUnsealed;
            if (!torch && !demonFace && !crest && !ratTrapdoor && !hanging && status != EnvironmentDamaged && status != EnvironmentFlipRequest
                && status != EnvironmentTrapRequest && !truthChest) return;
            CrestDoorEvent crestValue = new CrestDoorEvent();
            if (crest && !CrestDoorWire.TryReadRequest(packet, Magic, ProtocolRevision,
                (byte)connection.assignedSlot, out crestValue)) return;
            int id = torch ? torchValue.Id : demonFace ? water.Id : crest ? crestValue.Id
                : BitConverter.ToInt32(packet, 8);
            byte kind = packet[25];
            float damage = torch || demonFace || ratTrapdoor ? 0f : BitConverter.ToSingle(packet, 28);
            uint txn = torch ? torchValue.Revision : demonFace ? water.Sequence : crest ? crestValue.Sequence
                : BitConverter.ToUInt32(packet, 12);
            Vector2 position = torch ? new Vector2(torchValue.X, torchValue.Y)
                : demonFace ? new Vector2(water.X, water.Y)
                : crest ? new Vector2(crestValue.X, crestValue.Y)
                : new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            bool cheeseEat = status == EnvironmentTrapRequest && kind == EnvironmentTrap
                && packet[EnvironmentFlipDirectionOffset] == CheeseWheelEatEnemyTrapAction;
            if (!torch && !demonFace && !crest && !ratTrapdoor && ((cheeseEat ? id < 0 || id > ushort.MaxValue : bigShotgun ? id < 0 : id <= 0) || kind < EnvironmentMinor || (!fireplace && !kickable && !blockner && !bigShotgun && kind > EnvironmentTrap) || txn == 0
                || !IsFinite(position.x) || !IsFinite(position.y))) return;
            if (status == EnvironmentTrapRequest && kind != EnvironmentTrap && !fireplace && !kickable && !demonFace && !blockner && !bigShotgun && !ratTrapdoor) return;
            if (status == EnvironmentFlipRequest)
            {
                // A flip names its object kind and the direction its own trigger resolved; anything else
                // in this status is not a flip and is refused rather than half-applied.
                if (kind != EnvironmentTableSpawn
                    || !IsEnvironmentDirection(packet[EnvironmentFlipDirectionOffset]) || packet[27] > 1
                    || packet[28] > 1) return;
            }
            // Trap/flip actions carry no damage. Only damage requests require a positive amount.
            else if (status == EnvironmentDamaged
                && (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f)) return;
            if (status == EnvironmentDamaged && kind == EnvironmentMajor
                && ((packet[27] & ~7) != 0 || !IsFinite(BitConverter.ToSingle(packet, 32))
                    || !IsFinite(BitConverter.ToSingle(packet, 36)))) return;
            // Transaction de-duplication: the retry loop is allowed to re-send
            // the same request until it is answered, and a duplicated datagram
            // must not damage the object twice.  The ledger answers duplicates
            // without re-applying, and a queue-full rejection is answered
            // "busy" *without* registering the transaction, so the client's
            // retry can still be admitted later (review P1-05 / plan 7.2).
            EnvironmentTransactionLedger ledger = connection.environmentLedger;
            byte known = ledger.StatusOf(txn);
            if (known != EnvironmentLedgerRetryable && (known != TransactionLedger.Unknown
                || !ledger.IsNew(txn) && unchecked(ledger.Highest - txn) >= EnvironmentTransactionLedger.RecentCapacity))
            {
                if (known != TransactionLedger.Unknown)
                {
                    environmentState.environmentRequestDuplicates++;
                    // A retry may be the first ACK the client sees after a near-match open.
                    int resolvedId = 0;
                    if (known == EnvironmentAckApplied && kind == EnvironmentChest && status == EnvironmentDamaged)
                        environmentState.chestIdAliases.TryGetValue(id, out resolvedId);
                    SendEnvironmentAck(connection.handle, known, txn, id, 0f, resolvedId: resolvedId);
                }
                else
                {
                    environmentState.environmentRequestsStale++;
                    SendEnvironmentAck(source: connection.handle, status: EnvironmentAckUnknown, txn: txn, id: id, applied: 0f);
                }
                return;
            }
            // Cheap admission-time classification, before a queue slot is taken.
            // The queued path exists for the *native* work (Break(), measured
            // 5-8ms); a request the apply path would answer with a terminal ACK
            // (the object is already broken here, the id is already known
            // terminal, or a recent lookup proved it missing) is answered right
            // away in the pump.  Without this, the echoes of a break that the
            // host already applied-filled the queue and made a normal tier
            // overflow its reliable capacity (plan 7.2) while honest requests
            // waited a frame each behind dead work.  No native call runs here:
            // every branch is a dictionary lookup or a flag test.
            if (!fireplace && !kickable && !torch && !demonFace && !truthChest && !blockner && !bigShotgun && !crest && !ratTrapdoor && !hanging
                && EnvironmentRequestAnswersWithoutWork(id, kind))
            {
                environmentState.environmentTerminalAtAdmission++;
                byte answer = ReplyEnvironmentTerminalState(id, txn, connection.handle);
                if (answer != EnvironmentAckBusy) ledger.Update(txn, answer);
                return;
            }
            if (environmentState.pendingHostEnvironmentCount >= PendingHostRequestCapacity
                || connection.environmentInFlight >= PendingHostRequestPerConnection)
            {
                environmentState.environmentQueueRejects++;
                SendEnvironmentAck(source: connection.handle, status: EnvironmentAckBusy, txn: txn, id: id, applied: 0f);
                return;
            }
            environmentState.environmentRequestsDeferred++;
            connection.environmentInFlight++;
            ledger.Admit(txn, EnvironmentAckBusy);
            PendingEnvironmentRequest pending = new PendingEnvironmentRequest();
            pending.torch = torchValue;
            pending.demonFaceWater = water;
            pending.packet = (byte[])packet.Clone();
            pending.slot = connection.assignedSlot;
            pending.txn = txn;
            pending.floor = hostFloorCounter;
            pending.epoch = sessionEpoch;
            pending.connectionGeneration = connection.connectionGeneration;
            pending.bigShotgunBinding = bigShotgunBinding;
            pending.receivedAt = Time.unscaledTime;
            pending.source = connection.handle;
            HostEnvironmentQueue queue = HostEnvironmentQueueFor(connection);
            queue.requests.Enqueue(pending);
            environmentState.replayQueue.HostRequestQueued();
        }

        // Drops a departing connection's queued environment requests.
        private void DiscardHostEnvironmentQueue(Peer connection)
        {
            environmentState.ForgetTerminalPeer(connection);
            cursePotReportLedgers.Remove(connection);
            activeEffectsState.pendingCheeseEatsBySlot.Remove(connection.assignedSlot);
            for (int i = environmentState.pendingHostEnvironmentRequests.Count - 1; i >= 0; i--)
            {
                if (environmentState.pendingHostEnvironmentRequests[i].connection != connection) continue;
                environmentState.replayQueue.DiscardHostRequests(environmentState.pendingHostEnvironmentRequests[i].requests.Count);
                environmentState.pendingHostEnvironmentRequests.RemoveAt(i);
                environmentState.replayQueue.WrapHostCursor(environmentState.pendingHostEnvironmentRequests.Count);
            }
        }

        private HostEnvironmentQueue HostEnvironmentQueueFor(Peer connection)
        {
            for (int i = 0; i < environmentState.pendingHostEnvironmentRequests.Count; i++)
                if (environmentState.pendingHostEnvironmentRequests[i].connection == connection)
                    return environmentState.pendingHostEnvironmentRequests[i];
            HostEnvironmentQueue queue = new HostEnvironmentQueue();
            queue.connection = connection;
            environmentState.pendingHostEnvironmentRequests.Add(queue);
            return queue;
        }

        // Precise per-transaction answer.  The old client cleared a pending
        // request when *any* authoritative state arrived within 3 units, so a
        // neighbouring object's update could confirm a request the host never
        // accepted; the ACK names the transaction it answers.
        private void LogChestDiagThrottled(string tag, string message)
        {
            float now = Time.unscaledTime;
            if (now < environmentState.chestDiagLogAt) return;
            environmentState.chestDiagLogAt = now + 0.35f;
            LogBoth(message);
        }

        private void SendEnvironmentAck(PeerHandle source, byte status, uint txn, int id, float applied,
            byte rejectReason = 0, int resolvedId = 0, uint moduleRevision = 0)
        {
            if (source.IsValid == false) return;
            PendingEnvironmentRequest request = environmentState.resolvingEnvironmentTrap;
            if (request != null && request.txn == txn && request.source.Equals(source))
            {
                if (status == EnvironmentAckBusy && !(Time.unscaledTime < request.receivedAt + EnvironmentRequestTotalTimeout))
                    status = EnvironmentAckUnknown;
                request.trapAck = status;
            }
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentAck;
            packet[6] = status;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, txn);
            ProjectileWire.WriteUInt32(packet, 12, unchecked((uint)id));
            ProjectileWire.WriteSingle(packet, 16, applied);
            packet[20] = rejectReason;
            ProjectileWire.WriteUInt32(packet, 21, unchecked((uint)resolvedId));
            ProjectileWire.WriteUInt32(packet, 32, moduleRevision);
            SendWorldPacket(packet, source);
            environmentState.environmentAcksSent++;
        }

        // The authoritative half of a client's table flip.  The host resolves the table in its own world,
        // checks that the reporting player really is at it (the same 4-unit bound the push report uses,
        // and the only bound available: the host has no collider for a remote body and cannot re-derive a
        // roll from a roll vector it never receives), and then runs the game's own `Flip` - whose postfix
        // publishes the authoritative flip to every peer through the contract that already carries table
        // state.  No direction is invented: the requester's own trigger resolved it, and a requester that
        // is not at the table it names is refused instead of being trusted.
        private byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle source)
        {
            byte direction = packet[EnvironmentFlipDirectionOffset];
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            FlippableCover table = FindTable(id, position, EnvironmentSourceHostRequest);
            if (table == null)
            {
                // The object is not (or no longer) in this world: answer with the terminal state so the
                // requester's retry loop stops instead of timing out.
                return ReplyEnvironmentTerminalState(id, txn, source);
            }
            Peer remote;
            bool flipInReach = false;
            if (remotePlayers.TryGetValue(slot, out remote) && remote.hasPos)
            {
                Vector2 playerPos = remote.netPos;
                if (table.specRigidbody != null)
                {
                    Vector2 minimum = table.specRigidbody.UnitBottomLeft;
                    float maxX = minimum.x + table.specRigidbody.UnitDimensions.x;
                    float maxY = minimum.y + table.specRigidbody.UnitDimensions.y;
                    float dx = Math.Max(minimum.x - playerPos.x, Math.Max(0f, playerPos.x - maxX));
                    float dy = Math.Max(minimum.y - playerPos.y, Math.Max(0f, playerPos.y - maxY));
                    flipInReach = dx * dx + dy * dy <= 16f;
                }
                else
                {
                    flipInReach = (playerPos - (Vector2)table.transform.position).sqrMagnitude <= 16f;
                }
            }
            if (!flipInReach)
            {
                environmentState.environmentFlipRejects++;
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            if (table.IsFlipped)
            {
                // Already flipped here (a duplicate, or the authority decided it first): the requester is
                // answered, never flipped twice.
                SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return EnvironmentAckApplied;
            }
            try
            {
                tableFlipOrigins[id] = packet[28] != 0
                    ? new TableFlipOrigin { slot = (byte)slot, binding = remote.originBinding }
                    : new TableFlipOrigin { slot = 255 };
                table.ForceSetFlipper(null);
                if (packet[27] != 0) table.ForceBlank(2f);
                table.Flip((DungeonData.Direction)direction);
                environmentState.environmentFlipsApplied++;
                LogBoth("Environment flip request applied: id=" + id + " slot=" + slot + " direction="
                    + direction + " at " + table.transform.position);
            }
            catch (Exception error)
            {
                LogBoth("Environment flip request failed: " + error.Message);
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return EnvironmentAckApplied;
        }

        private static bool MatchesHostTrapAction(EtgMultiplayerPlugin instance, byte action, byte expectedAction)
        {
            return instance != null && MasteryHiddenFloorRules.MatchesHostTrapAction(
                !instance.IsClient && instance.hosting, instance.sessionStarted, action, expectedAction);
        }

        private bool TryApplyQueuedEnvironmentTrapRequest(PendingEnvironmentRequest request, EnvironmentTransactionLedger ledger)
        {
            float now = Time.unscaledTime;
            if (now < request.trapRetryAt) return false;
            float deadline = request.receivedAt + EnvironmentRequestTotalTimeout;
            byte[] packet = request.packet;
            int id = BitConverter.ToInt32(packet, 8);
            environmentAttribution.Set(request.slot, now);
            PendingEnvironmentRequest previous = environmentState.resolvingEnvironmentTrap;
            request.trapAck = EnvironmentAckBusy;
            environmentState.resolvingEnvironmentTrap = request;
            try
            {
                ApplyEnvironmentTrapRequest(id, request.slot, request.txn, request.source,
                    new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)),
                    packet[EnvironmentFlipDirectionOffset], packet, now < deadline);
            }
            finally { environmentState.resolvingEnvironmentTrap = previous; }
            if (request.trapDeferredToExternalQueue)
            {
                return true;
            }
            if (request.trapAck == EnvironmentAckBusy)
            {
                if (now < deadline)
                {
                    request.trapRetryAt = Math.Min(deadline, trapIndexRefreshAt > now ? trapIndexRefreshAt : now + TrapIndexRefreshSeconds);
                    return false;
                }
                request.trapAck = EnvironmentAckUnknown;
                SendEnvironmentAck(request.source, request.trapAck, request.txn, id, 0f);
            }
            ledger.Update(request.txn, request.trapAck);
            return true;
        }

        private void ClearPredictedCheeseEat(byte[] packet, int id)
        {
            if (packet != null && packet.Length >= EnvironmentPacketSize
                && packet[25] == EnvironmentTrap
                && packet[EnvironmentFlipDirectionOffset] == CheeseWheelEatEnemyTrapAction)
            {
                EnemyState est;
                if (enemyStates.TryGetValue(id, out est) && est != null)
                    est.predictedEaten = false;
            }
        }

        // Host side: a client stepped on (or shot, or rolled through) a trap.  The trap's own
        // *damage* stays local to whichever end it happens on; what the authority owns here is the
        // shared visual state, so every end shows the same trap at the same moment.
        private void ApplyEnvironmentTrapRequest(int id, int slot, uint txn, PeerHandle source, Vector2 position,
            byte direction, byte[] packet, bool retryOnIndexMiss)
        {
            // A retired one-shot trap must not redirect a late request to its nearest neighbor.
            EnvironmentState known;
            environmentState.environmentStates.TryGetValue(id, out known);
            if (known != null && known.kind == EnvironmentTrap && known.terminalTrigger)
            {
                SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return;
            }
            float lookupRefreshAt = trapIndexRefreshAt;
            bool wakeSleeping = MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(!IsClient && hosting, sessionStarted, false);
            bool isBreak;
            float dx, dy;
            Component target;
            // A proximity lookup can wake a room, so select the action's target type first.
            if (TryDecodeBrazierAction(direction, out isBreak, out dx, out dy))
            {
                target = FindFloorTrap(cachedBraziers, id, position, wakeSleeping, lookupRefreshAt, dedicatedAction: true);
            }
            else if (direction == 0 && packet[27] == 1)
            {
                var projectile = FindFloorTrap(cachedBasicTraps, id, position, wakeSleeping, lookupRefreshAt) as ProjectileTrapController;
                target = projectile != null && projectile.triggerMethod != BasicTrapController.TriggerMethod.Timer ? projectile : null;
            }
            else
            {
                target = (Component)FindFloorTrap(cachedBasicTraps, id, position, wakeSleeping, lookupRefreshAt)
                    ?? (Component)FindFloorTrap(cachedCrushDoors, id, position, wakeSleeping, lookupRefreshAt)
                    ?? (Component)FindFloorTrap(cachedMineCartSwitches, id, position, wakeSleeping, lookupRefreshAt)
                    ?? (Component)FindFloorTrap(cachedFlamePipes, id, position, wakeSleeping, lookupRefreshAt)
                    ?? (Component)FindFloorTrap(cachedAlarmMushrooms, id, position, wakeSleeping, lookupRefreshAt)
                    ?? (Component)FindSimpleSecretSwitch(id, position)
                    ?? (Component)FindInteractableDoor(id, position)
                    ?? FindInvisibleBridge(id, position);
            }
            if (target == null)
            {
                if (retryOnIndexMiss && lookupRefreshAt == trapIndexRefreshAt && trapIndexDungeon != null
                    && (known == null || !known.destroyed)) return;
                ReplyEnvironmentTerminalState(id, txn, source);
                return;
            }
            var trap = target as BasicTrapController;
            var crushDoor = target as ForgeCrushDoorController;
            var mineSwitch = target as MineCartSwitch;
            var flamePipe = target as ForgeFlamePipeController;
            var brazier = target as BrazierController;
            var alarm = target as AlarmMushroom;
            var secretSwitch = target as SimpleSecretRoomTrigger;
            var interactableDoor = target as InteractableDoorController;
            var bridge = target as InvisibleBridgeMaker;
            Peer remote;
            float maxDistSq = (mineSwitch != null || flamePipe != null || bridge != null || secretSwitch != null) ? 1600f : 64f;
            bool module = trap is ProjectileTrapController && trap.triggerMethod != BasicTrapController.TriggerMethod.Timer;
            bool blank = module && trap.triggerOnBlank && packet[27] == 1 && packet[36] == 1;
            Vector2 targetPoint = blank ? trap.CenterPoint() : (Vector2)target.transform.position;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || (module ? !ModuleBlankInRange(blank, ((Vector2)remote.netPos - targetPoint).sqrMagnitude)
                    : ((Vector2)remote.netPos - targetPoint).sqrMagnitude > maxDistSq))
            {
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return;
            }
            try
            {
                // The native Ready guard makes a duplicate harmless, so no extra dedup is needed.
                if (trap != null)
                {
                    // Ready may already have been restored after an independent host trigger.
                    if (!(trap is ProjectileTrapController) || trap.triggerMethod == BasicTrapController.TriggerMethod.Timer
                        || known == null || ModuleRequestIsCurrent(known.revision, packet)) trap.Trigger();
                    else if (packet[27] == 1)
                    {
                        SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f, moduleRevision: known.revision);
                        return;
                    }
                }
                else if (crushDoor != null) TryStartCrushDoor(crushDoor);
                else if (mineSwitch != null)
                {
                    RoomHandler room = mineSwitch.GetAbsoluteParentRoom();
                    if (room == null) return;
                    List<PathMover> movers = room.GetComponentsInRoom<PathMover>();
                    bool? alternate = null;
                    for (int i = 0; i < movers.Count; i++)
                    {
                        PathMover mover = movers[i];
                        if (mover == null) continue;
                        mover.IsUsingAlternateTargets = !mover.IsUsingAlternateTargets;
                        if (!alternate.HasValue) alternate = mover.IsUsingAlternateTargets;
                    }
                    if (!alternate.HasValue) return;
                    PublishMineCartSwitchState(mineSwitch, alternate.Value);
                }
                else if (flamePipe != null)
                {
                    if (!flamePipe.m_hasBurst && TryBurstFlamePipe(flamePipe)) PublishFlamePipeBurst(flamePipe);
                }
                // A roll can break an upright brazier while an earlier flip is still queued.
                else if (brazier != null && brazier.specRigidbody != null && brazier.specRigidbody.enabled)
                {
                    if (isBreak)
                    {
                        if (ApplyBrazierBreak(brazier))
                            PublishBrazierState(brazier, BrazierActionBreak, true);
                    }
                    else if (!brazier.m_flipped)
                    {
                        try { ApplyBrazierFlip(brazier, new Vector2(dx, dy), true); }
                        finally
                        {
                            if (brazier.m_flipped)
                            {
                                Vector2 dir = brazier.m_cachedFlipVector;
                                PublishBrazierState(brazier, EncodeBrazierFlipVector(dir.x, dir.y), false);
                            }
                        }
                    }
                }
                else if (alarm != null)
                {
                    TryStartHostAlarmMushroom(alarm);
                }
                else if (secretSwitch != null)
                {
                    bool wasOpen = secretSwitch.referencedSecretRoom != null && secretSwitch.referencedSecretRoom.IsOpen;
                    if (!wasOpen)
                    {
                        if (!ApplySimpleSecretSwitch(secretSwitch)) return;
                        PublishSimpleSecretSwitch(secretSwitch);
                    }
                }
                else if (interactableDoor != null && !InteractableDoorIsOpen(interactableDoor))
                {
                    if (!InteractableDoorCanOpen(interactableDoor) || !ApplyInteractableDoor(interactableDoor))
                    {
                        SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                        return;
                    }
                    PublishInteractableDoor(interactableDoor);
                }
                else if (bridge != null)
                {
                    AdvanceHostInvisibleBridge(bridge);
                }
                LogBoth("Environment trap request applied: id=" + id + " slot=" + slot
                    + " at " + target.transform.position);
            }
            catch (Exception error) { LogBoth("Environment trap request failed: " + error.Message); }
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
        }

        // Host side: apply a client's environment damage/break/chest request
        // through the native path.  The postfix hooks then publish the new
        // authoritative HP or destroyed state to everyone, and the transaction
        // ACK tells the requesting client exactly which request was answered.
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint txn, PeerHandle source)
        {
            int id = BitConverter.ToInt32(packet, 8);
            byte kind = packet[25];
            float damage = BitConverter.ToSingle(packet, 28);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            // Chained effects (an explosive barrel's blast damaging enemies)
            // arrive as unattributed native damage shortly after the request;
            // credit them to the player whose request caused the chain.
            environmentAttribution.Set(slot, Time.unscaledTime);
            if (packet[24] == EnvironmentFlipRequest)
                return ApplyEnvironmentFlipRequest(packet, id, slot, txn, source);
            if (kind == EnvironmentChest)
            {
                bool hasPaidKey = packet[6] != 0;
                int resolvedId;
                ChestRejectReason reason;
                if (IsChestCarrySourceTerminal(id))
                    return ReplyEnvironmentTerminalState(id, txn, source);
                byte answer = OpenChestForClient(id, position, hasPaidKey, slot, txn, source, out resolvedId, out reason);
                EnvironmentState state;
                if ((answer == EnvironmentAckBusy || answer == EnvironmentAckTerminal)
                    && (reason == ChestRejectReason.None
                        || reason == ChestRejectReason.NotFound
                        || reason == ChestRejectReason.Terminal)
                    && environmentState.environmentStates.TryGetValue(resolvedId > 0 ? resolvedId : id, out state)
                    && (state.destroyed || state.lastStatus == EnvironmentOpened || state.lastStatus == EnvironmentChestCarried))
                {
                    return ReplyEnvironmentTerminalState(resolvedId > 0 ? resolvedId : id, txn, source);
                }
                // Only a successful open binds a nearby chest for subsequent requests and duplicate ACKs.
                if (answer == EnvironmentAckApplied)
                {
                    int lookupId = ResolveChestIdAlias(id);
                    if (resolvedId != lookupId)
                    {
                        environmentState.chestIdAliases[id] = resolvedId;
                        if (lookupId != id) environmentState.chestIdAliases[lookupId] = resolvedId;
                    }
                }
                SendEnvironmentAck(source, answer, txn, id, 0f, (byte)reason, resolvedId);
                if (answer == EnvironmentAckApplied) environmentState.environmentRequestsApplied++;
                return answer;
            }
            Component target = FindEnvironmentObject(id, kind, position, EnvironmentSourceHostRequest);
            if (target == null)
            {
                // The client keeps retrying until it hears an authoritative
                // answer or the 5s deadline expires.  An already-terminal
                // object must therefore answer immediately with its terminal
                // state instead of leaving the requester to time out.
                return ReplyEnvironmentTerminalState(id, txn, source);
            }
            float applied = 0f;
            try
            {
                if (kind == EnvironmentMajor)
                {
                    MajorBreakable major = (MajorBreakable)target;
                    if (IsExcludedMajorBreakable(major))
                    {
                        SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                        return EnvironmentAckUnknown;
                    }
                    if (major.IsDestroyed)
                    {
                        SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                        return EnvironmentAckTerminal;
                    }
                    float before = major.HitPoints;
                    Vector2 sourceDirection = new Vector2(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36));
                    byte damageFlags = packet[27];
                    major.ApplyDamage(Mathf.Min(damage, 100000f), sourceDirection, (damageFlags & 1) != 0,
                        (damageFlags & 2) != 0, (damageFlags & 4) != 0);
                    applied = Mathf.Max(0f, before - major.HitPoints);
                }
                else if (kind == EnvironmentMinor)
                {
                    MinorBreakable minor = (MinorBreakable)target;
                    if (minor.IsBroken)
                    {
                        SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                        return EnvironmentAckTerminal;
                    }
                    minor.Break();
                    if (!minor.IsBroken)
                    {
                        SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                        return EnvironmentAckUnknown;
                    }
                    applied = 1f;
                }
                else if (kind == EnvironmentObject)
                {
                    ((BreakableObject)target).Break();
                    applied = 1f;
                }
                else
                {
                    SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                    return EnvironmentAckUnknown;
                }
            }
            catch (Exception e)
            {
                LogBoth("Environment request failed: " + e.Message);
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            environmentState.environmentRequestsApplied++;
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, applied);
            return EnvironmentAckApplied;
        }

        // True when the apply path would answer this request without any native
        // work: an indexed object already in its terminal state, an id whose
        // floor ledger already says destroyed, or an id a recent lookup proved
        // missing.  Everything else (a live object, an id never looked up, a
        // chest, a table spawn) keeps the queued apply path.  All branches are
        // dictionary lookups or flag tests, so this is safe inside the pump.
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind)
        {
            if (kind == EnvironmentChest) return IsChestCarrySourceTerminal(id);
            if (kind == EnvironmentTableSpawn) return false;
            Component indexed;
            if (environmentState.environmentIndex.TryGetValue(id, out indexed))
            {
                MinorBreakable minor = indexed as MinorBreakable;
                if (minor != null) return minor.IsBroken;
                MajorBreakable major = indexed as MajorBreakable;
                if (major != null) return major.IsDestroyed;
                return false;
            }
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state) && state.destroyed) return true;
            float missingUntil;
            if (environmentState.environmentIndexMissingUntil.TryGetValue(id, out missingUntil)
                && Time.unscaledTime < missingUntil) { environmentState.environmentNoWorkMissingCache++; return true; }
            return false;
        }

        // Host side: the requested object is not present locally.  If the
        // floor ledger says it reached a terminal state, replay that state so
        // the client's pending request is acknowledged and cleared at once,
        // instead of the client retrying until the 5s deadline.  An id that
        // was never registered here gets a precise "unknown" ACK: the client
        // can then fail the request visibly instead of retrying blindly.
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source)
        {
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state) && !state.destroyed)
            {
                if (state.lastStatus == EnvironmentOpened || state.lastStatus == EnvironmentChestCarried)
                {
                    PublishEnvironmentState(state, state.lastStatus);
                    SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                    return EnvironmentAckTerminal;
                }
                environmentState.environmentUnknownReplies++;
                EnvironmentLogThrottled("unknown-reply", "Environment request for a non-terminal missing id=" + id);
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            if (state != null)
            {
                environmentState.environmentTerminalReplies++;
                // A late open request must repeat the same terminal as the original chest receipt.
                bool specialChest = state.kind == EnvironmentChest && (state.lastStatus == EnvironmentChestFuseExploded
                    || state.lastStatus == EnvironmentChestMimicTransformed);
                PublishEnvironmentState(state, specialChest ? state.lastStatus : EnvironmentBroken);
                SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                return EnvironmentAckTerminal;
            }
            // 第 26 轮：**索引显示这具对象在本机已碎/已销毁，但终态台账里没有它** —— 这正是
            // `EnvironmentRequestAnswersWithoutWork` 判"无需干活"的那条分支（indexed && IsBroken）。
            // 旧行为落到下面那个 `state == null` 分支回 **Unknown**，请求方 `HandleEnvironmentAck`
            // 收到 Unknown 会立刻停掉重试（`:1735`）⇒ **本端这具永不收敛**（environment 档稳定红的根因，
            // 实测 A 端 `Environment request for an unregistered id=561098486`）。这里补上终态：
            // 用索引里那具对象的当前状态建一条台账并 `PublishEnvironmentState(Broken)` —— 结论与
            // "台账里已有 destroyed 记录"完全一致（Terminal + 广播），请求方据此按既有重放路径把本端
            // 那具也碎掉。**不减任何断言、不放松任何门**：只是把"已知已碎"这件事如实告知请求方。
            Component indexedBroken;
            if (environmentState.environmentIndex.TryGetValue(id, out indexedBroken) && EnvironmentIndexedTerminal(indexedBroken))
            {
                EnvironmentState synthesized = new EnvironmentState();
                synthesized.id = id;
                synthesized.kind = indexedBroken is MajorBreakable ? EnvironmentMajor : EnvironmentMinor;
                synthesized.position = indexedBroken != null ? (Vector2)indexedBroken.transform.position : Vector2.zero;
                synthesized.destroyed = true;
                synthesized.lastStatus = EnvironmentBroken;
                synthesized.revision = 1;
                environmentState.environmentStates[id] = synthesized;
                environmentState.environmentTerminalReplies++;
                EnvironmentLogThrottled("synthesized-terminal", "Environment synthesized terminal id=" + id
                    + " kind=" + synthesized.kind + " txn=" + txn + " revision=" + synthesized.revision);
                PublishEnvironmentState(synthesized, EnvironmentBroken);
                SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                return EnvironmentAckTerminal;
            }
            // A warm miss confirmed after a rebuild ends this transaction. Once the
            // negative cache expires, a later request can discover a late spawn.
            float confirmedMissingUntil;
            if (environmentState.environmentIndexMissingUntil.TryGetValue(id, out confirmedMissingUntil)
                && Time.unscaledTime < confirmedMissingUntil && environmentIdentityStorm.HostMissConfirmed(id))
            {
                environmentState.environmentUnknownReplies++;
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            environmentState.environmentResolveBusyReplies++;
            EnvironmentLogThrottled("resolve-busy", "Environment request for an id not resolvable this frame=" + id);
            SendEnvironmentAck(source, EnvironmentAckBusy, txn, id, 0f);
            return EnvironmentAckBusy;
        }

        // 第 26 轮：与 `EnvironmentRequestAnswersWithoutWork` 的 (a) 分支同义 —— 索引里这具对象在本机已是终态
        // （Minor 已碎 / Major 已销毁）。用于把"索引已知终态但无台账"的请求补成真实的 Terminal+广播。
        private static bool EnvironmentIndexedTerminal(Component indexed)
        {
            if (indexed == null) return false;
            MinorBreakable minor = indexed as MinorBreakable;
            if (minor != null) return minor.IsBroken;
            MajorBreakable major = indexed as MajorBreakable;
            if (major != null) return major.IsDestroyed;
            return false;
        }

        // Client -> host request.  Damage carries the requested amount; the
        // break styles send an unbreakable amount so the host's native path
        // destroys the object in one step.
        private void SendEnvironmentRequest(Component component, byte kind, float damage,
            Vector2 sourceDirection = default(Vector2), bool isSourceEnemy = false, bool isExplosion = false,
            bool forceDamageOverride = false)
        {
            if (component == null || !TransportReady || !HasManualPeer) return;
            int id = EnvironmentId(kind, component);
            if (id <= 0) return;
            Vector2 position = component.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y) || !IsFinite(damage) || damage <= 0f) return;
            bool breakable = IsBreakableEnvironmentKind(kind);
            if (breakable && SuppressBreakableHit(kind, id, damage, forceDamageOverride)) return;
            // Only sent hits belong in the host's rolling transaction window. Pacing,
            // repeated contact and a full queue must not age unrelated requests out.
            uint txn = breakable ? 0u : ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentRequestPacket(id, kind, damage, position, txn, sourceDirection,
                isSourceEnemy, isExplosion, forceDamageOverride);
            DispatchEnvironmentRequest(packet, id, txn);
        }

        internal bool HangingRequestReady
        {
            get { return EnvironmentSceneReady() && TransportReady && HasManualPeer; }
        }

        internal void SendHangingInteractionRequest(HangingObjectController hanging)
        {
            int id = EnvironmentId(EnvironmentTrap, hanging);
            uint transaction = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentTrapRequestPacket(id, hanging.transform.position, transaction);
            packet[24] = HangingInteractionPolicy.RequestStatus;
            DispatchEnvironmentRequest(packet, id, transaction);
        }

        private byte ApplyHangingInteractionRequest(byte[] packet, int slot)
        {
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state) && state.terminalTrigger)
                return EnvironmentAckApplied;
            HangingObjectController hanging = FindHanging(id, position);
            if (hanging == null) return EnvironmentAckUnknown;
            Vector2 playerPosition;
            bool hasPlayerPosition = TryCoopPosition(slot, out playerPosition);
            return HangingInteractionPolicy.CanFall(hanging, hasPlayerPosition, playerPosition) && CallHangingFall(hanging)
                ? EnvironmentAckApplied : EnvironmentAckUnknown;
        }

        // The flip transaction: the same packet shape, the same retry/ACK machinery and the same
        // pacing as the damage/break requests, so a lost datagram is retried until the host answers for
        // this transaction or the deadline expires - a flip the client's own world decided is a real
        // action and cannot be fire-and-forget.
        private void SendEnvironmentTrapRequest(Component trap, byte direction = 0)
        {
            if (trap == null || !TransportReady || !HasManualPeer) return;
            int id = EnvironmentId(EnvironmentTrap, trap);
            if (id <= 0) return;
            Vector2 position = trap.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentTrapRequestPacket(id, position, txn, direction);
            DispatchEnvironmentRequest(packet, id, txn);
        }

        // Defer only a dispatched trigger. Coalesce repeated footprint/blank callbacks for that object.
        private static readonly HashSet<SilencerInstance> relayedModuleBlanks = new HashSet<SilencerInstance>();

        private static void ForgetModuleBlank(SilencerInstance __instance) { relayedModuleBlanks.Remove(__instance); }
        private static BasicTrapController moduleBlankTarget;

        private static IEnumerable<CodeInstruction> ModuleBlankOriginIL(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                MethodInfo m = instruction.operand as MethodInfo;
                if (m != null && m.DeclaringType == typeof(GameObject) && m.Name == "AddComponent"
                    && m.ReturnType == typeof(SilencerInstance))
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "MarkRelayedModuleBlank"));
                }
            }
        }

        private static void MarkRelayedModuleBlank(SilencerInstance silencer)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p != null && p.IsClient && p.sessionStarted) relayedModuleBlanks.Add(silencer);
        }

        private static IEnumerable<CodeInstruction> ModuleBlankRangeIL(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo trigger = AccessTools.Method(typeof(BasicTrapController), "Trigger", Type.EmptyTypes);
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(trigger))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TriggerModuleFromBlank");
                }
                yield return instruction;
            }
        }

        private static void TriggerModuleFromBlank(BasicTrapController trap)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.IsClient || !p.sessionStarted || !p.TransportReady || !p.HasManualPeer
                || !(trap is ProjectileTrapController) || trap.triggerMethod == BasicTrapController.TriggerMethod.Timer
                || p.challengeFlameTraps.ContainsKey(trap)) { trap.Trigger(); return; }
            if (activeHandleSilenceInstance != null && relayedModuleBlanks.Contains(activeHandleSilenceInstance))
                return; // The host runs this same expanding blank. Do not issue a second trap transaction.
            BasicTrapController previous = moduleBlankTarget;
            moduleBlankTarget = trap;
            try { trap.Trigger(); }
            finally { moduleBlankTarget = previous; }
        }

        private static bool ModuleRequestIsCurrent(uint hostRevision, byte[] request)
        {
            return hostRevision == BitConverter.ToUInt32(request, 32);
        }

        private static bool ModuleBlankInRange(bool blank, float distanceSq)
        {
            return blank ? distanceSq < 625f : distanceSq <= 64f;
        }

        private bool RequestModuleTrap(ProjectileTrapController trap, SpeculativeRigidbody actor)
        {
            if (!TransportReady || !HasManualPeer) return false;
            int id = EnvironmentId(EnvironmentTrap, trap);
            Vector2 pos = trap.transform.position;
            if (id <= 0 || !IsFinite(pos.x) || !IsFinite(pos.y)) return false;
            foreach (ClientEnvironmentRequest pending in environmentState.pendingEnvironmentRequests.Values)
                if (pending.id == id && pending.packet[24] == EnvironmentTrapRequest && pending.packet[27] == 1)
                    return true;
            foreach (byte[] queued in environmentState.pendingEnvironmentSends)
                if (queued[24] == EnvironmentTrapRequest && queued[27] == 1 && BitConverter.ToInt32(queued, 8) == id)
                    return true;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentTrapRequestPacket(id, pos, txn);
            packet[27] = 1; // a deferred native module trigger (including revision zero)
            if (moduleBlankTarget == trap) packet[36] = 1;
            EnvironmentState last;
            if (environmentState.environmentStates.TryGetValue(id, out last))
                ProjectileWire.WriteUInt32(packet, 32, last.revision);
            DispatchEnvironmentRequest(packet, id, txn);
            if (!environmentState.pendingEnvironmentRequests.ContainsKey(txn)
                && !environmentState.pendingEnvironmentSends.Contains(packet)) return false;
            // Trigger(null) on replay cannot deliver the local native contact damage.
            if (actor != null && trap.damageMethod == BasicTrapController.DamageMethod.OnTrigger) trap.Damage(actor);
            return true;
        }

        // A definite host miss is not a takeover. Do not manufacture a second shot on an ambiguous timeout.
        private void ReplayRejectedModuleTrigger(ClientEnvironmentRequest pending)
        {
            byte[] packet = pending.packet;
            if (packet[24] != EnvironmentTrapRequest || packet[25] != EnvironmentTrap || packet[27] != 1
                || packet[EnvironmentFlipDirectionOffset] != 0) return;
            EnvironmentState last;
            if (environmentState.environmentStates.TryGetValue(pending.id, out last)
                && last.revision != BitConverter.ToUInt32(packet, 32)) return;
            ProjectileTrapController trap = FindTrap(pending.id, new Vector2(BitConverter.ToSingle(packet, 16),
                BitConverter.ToSingle(packet, 20))) as ProjectileTrapController;
            if (trap == null || trap.triggerMethod == BasicTrapController.TriggerMethod.Timer) return;
            replayingModuleTrap = trap;
            replayingModuleHash = 0;
            try { trap.Trigger(); }
            finally { replayingModuleTrap = null; }
        }

        private byte[] BuildEnvironmentTrapRequestPacket(int id, Vector2 position, uint txn, byte direction = 0)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[5] = mySlot;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, txn);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = EnvironmentTrapRequest;
            packet[25] = EnvironmentTrap;
            if (direction != 0) packet[EnvironmentFlipDirectionOffset] = direction;
            return packet;
        }

        private void SendEnvironmentFlipRequest(FlippableCover cover, byte direction, bool playerMicroBlank)
        {
            if (cover == null || cover.IsFlipped || !TransportReady || !HasManualPeer) return;
            if (!IsEnvironmentDirection(direction)) return;
            int id = TableId(cover);
            if (id <= 0) return;
            Vector2 position = cover.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentFlipRequestPacket(id, direction, position, txn, playerMicroBlank);
            packet[28] = ReferenceEquals(TableNativeFlipper.GetValue(cover), GameManager.Instance.PrimaryPlayer) ? (byte)1 : (byte)0;
            environmentState.environmentFlipRequests++;
            DispatchEnvironmentRequest(packet, id, txn);
        }

        private byte[] BuildEnvironmentFlipRequestPacket(int id, byte direction, Vector2 position, uint txn, bool playerMicroBlank = false)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[5] = mySlot;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, txn);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = EnvironmentFlipRequest;
            packet[25] = EnvironmentTableSpawn;
            packet[EnvironmentFlipDirectionOffset] = direction;
            packet[27] = playerMicroBlank ? (byte)1 : (byte)0;
            return packet;
        }

        private bool IsTerminalEnvironmentRequest(byte[] packet)
        {
            if (packet == null || packet.Length != EnvironmentPacketSize
                || packet[24] != EnvironmentDamaged) return false;
            byte kind = packet[25];
            EnvironmentState state;
            return kind >= EnvironmentMinor && kind <= EnvironmentObject
                && environmentState.environmentStates.TryGetValue(BitConverter.ToInt32(packet, 8), out state)
                && state.kind == kind && state.destroyed && state.revision != 0;
        }

        private bool TryStartBreakableSend(byte[] packet, int id, ref uint txn, bool fromQueue = false)
        {
            if (txn != 0 || !IsBreakableEnvironmentKind(packet[25])) return true;
            if (!fromQueue && packet[25] == EnvironmentMajor)
            {
                foreach (byte[] queued in environmentState.pendingEnvironmentSends)
                    if (queued[25] == EnvironmentMajor && BitConverter.ToInt32(queued, 8) == id) return false;
            }
            // Partial Major hits are independent. Hold the excess in the pacer
            // until an ACK frees space, without merging damage, flags or direction.
            if (packet[25] == EnvironmentMajor && environmentState.pendingEnvironmentRequests.Count >= EnvironmentSendBurst)
            {
                int outstanding = 0;
                foreach (ClientEnvironmentRequest pending in environmentState.pendingEnvironmentRequests.Values)
                {
                    if (pending.id != id || pending.packet[25] != EnvironmentMajor) continue;
                    outstanding++;
                    if (outstanding >= EnvironmentSendBurst) return false;
                }
            }
            txn = ResolveEnvironmentTransaction();
            ProjectileWire.WriteUInt32(packet, 12, txn);
            return true;
        }

        // A snapshot can precede the local interaction or arrive while waiting for a token.
        // Escrow still needs its own ACK.
        private bool IsObsoleteChestOpen(byte[] packet, int id, uint txn)
        {
            return packet[25] == EnvironmentChest && packet[24] == EnvironmentDamaged
                && !HasChestKeyEscrow(txn) && ChestLedgerEnd(id, EnvironmentChest) != ChestEnd.Live;
        }

        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            if (IsObsoleteChestOpen(packet, id, txn) || IsTerminalEnvironmentRequest(packet))
            {
                EnvironmentLogThrottled("terminal-send-suppressed", "Environment terminal suppress source=dispatch id="
                    + id + " txn=" + txn);
                return;
            }
            float now = Time.unscaledTime;
            RefillEnvironmentSendTokens(now);
            if (environmentState.environmentSendTokens >= 1f && TryStartBreakableSend(packet, id, ref txn))
            {
                environmentState.environmentSendTokens -= 1f;
                SendWorldPacket(packet, manualPeer);
                RegisterEnvironmentRequest(packet, id, txn, now);
            }
            else if (environmentState.pendingEnvironmentSends.Count < PendingEnvironmentSendsCapacity)
            {
                // Spread over the next few frames instead of overflowing the
                // host's admission queue in one burst.
                environmentState.pendingEnvironmentSends.Add(packet);
                environmentState.replayQueue.RecordPacedSend();
            }
        }

        private void RefillEnvironmentSendTokens(float now)
        {
            if (environmentState.environmentSendTokenAt <= 0f) environmentState.environmentSendTokenAt = now;
            float elapsed = Mathf.Max(0f, now - environmentState.environmentSendTokenAt);
            environmentState.environmentSendTokenAt = now;
            environmentState.environmentSendTokens = Mathf.Min(EnvironmentSendBurst,
                environmentState.environmentSendTokens + elapsed * EnvironmentSendRatePerSecond);
        }

        // Fire-and-forget loses actions under packet loss; retry until the
        // host's precise ACK for this transaction arrives (or the request
        // expires).  Keyed by transaction, so a second attack on the same
        // object is its own transaction instead of overwriting the first.  The
        // deadline starts when the request is really sent, not when it was
        // queued behind the pacer.
        private void RegisterEnvironmentRequest(byte[] packet, int id, uint txn, float now)
        {
            ClientEnvironmentRequest pending = new ClientEnvironmentRequest();
            pending.packet = packet;
            pending.id = id;
            pending.txn = txn;
            pending.firstSentAt = now;
            pending.nextRetryAt = now + EnvironmentRequestRetryInterval;
            pending.attempts = 1;
            environmentState.pendingEnvironmentRequests[txn] = pending;
        }

        private void TickEnvironmentSends(byte onlyKind = 0)
        {
            if (!IsClient || environmentState.pendingEnvironmentSends.Count == 0) return;
            float now = Time.unscaledTime;
            RefillEnvironmentSendTokens(now);
            for (int index = 0; environmentState.environmentSendTokens >= 1f && index < environmentState.pendingEnvironmentSends.Count;)
            {
                byte[] packet = environmentState.pendingEnvironmentSends[index];
                if (onlyKind != 0 && packet[25] != onlyKind) { index++; continue; }
                int id = BitConverter.ToInt32(packet, 8);
                if (IsBreakableEnvironmentKind(packet[25]) && BreakableInBackoff(packet[25], id))
                {
                    environmentState.pendingEnvironmentSends.RemoveAt(index);
                    continue;
                }
                uint txn = BitConverter.ToUInt32(packet, 12);
                if (IsObsoleteChestOpen(packet, id, txn) || IsTerminalEnvironmentRequest(packet))
                {
                    environmentState.pendingEnvironmentSends.RemoveAt(index);
                    ClearPredictedCheeseEat(packet, id);
                    if (packet[25] == EnvironmentChest)
                        SettleChestKey(txn, EnvironmentAckTerminal);
                    EnvironmentLogThrottled("terminal-send-suppressed", "Environment terminal suppress source=dequeue id="
                        + id + " txn=" + txn);
                    continue;
                }
                if (!TryStartBreakableSend(packet, id, ref txn, fromQueue: true)) { index++; continue; }
                environmentState.environmentSendTokens -= 1f;
                if (!TrySendQueuedEnvironmentRequest(packet)) { index++; continue; }
                environmentState.pendingEnvironmentSends.RemoveAt(index);
                RegisterEnvironmentRequest(packet, id, txn, now);
            }
        }

        private byte[] BuildEnvironmentRequestPacket(int id, byte kind, float damage, Vector2 position, uint txn,
            Vector2 sourceDirection = default(Vector2), bool isSourceEnemy = false, bool isExplosion = false,
            bool forceDamageOverride = false)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[5] = mySlot;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, txn);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = EnvironmentDamaged;
            packet[25] = kind;
            if (kind == EnvironmentMajor)
            {
                packet[27] = (byte)((isSourceEnemy ? 1 : 0) | (isExplosion ? 2 : 0) | (forceDamageOverride ? 4 : 0));
                ProjectileWire.WriteSingle(packet, 32, sourceDirection.x);
                ProjectileWire.WriteSingle(packet, 36, sourceDirection.y);
            }
            ProjectileWire.WriteSingle(packet, 28, damage);
            return packet;
        }

        // Test entry: registers a pending environment request exactly as
        // SendEnvironmentRequest does, without needing a live component.
        private void QueueEnvironmentRequestForTest(int id, byte kind, float damage, Vector2 position)
        {
            QueueEnvironmentRequestForTest(id, kind, damage, position, 0u);
        }

        // P2-3 遗留①（跨层事务反例）：夹具必须能**显式指定事务号**，才能在
        // "旧层被 Admit → 换层 → 新层重发**同一个** txn" 里复用同一号，验证新层的请求
        // 仍然**真执行**（而不是被上一层的终态台账当成重复/过期答案吞掉）。
        // `txn == 0` 保留原有语义（自增取号）。
        private void QueueEnvironmentRequestForTest(int id, byte kind, float damage, Vector2 position, uint txn)
        {
            txn = ResolveEnvironmentTransaction(txn);
            byte[] packet = BuildEnvironmentRequestPacket(id, kind, damage, position, txn);
            ClientEnvironmentRequest pending = new ClientEnvironmentRequest();
            pending.packet = packet;
            pending.id = id;
            pending.txn = txn;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + EnvironmentRequestRetryInterval;
            pending.attempts = 1;
            environmentState.pendingEnvironmentRequests[txn] = pending;
        }

        private void ApplyModuleRevisionAck(ClientEnvironmentRequest pending, byte[] ack)
        {
            uint revision = BitConverter.ToUInt32(ack, 32);
            if (revision == 0 || ack[6] != EnvironmentAckApplied || pending.packet[27] != 1
                || pending.packet[24] != EnvironmentTrapRequest || pending.packet[25] != EnvironmentTrap
                || pending.id != BitConverter.ToInt32(ack, 12)) return;
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(pending.id, out state))
            {
                if (state.kind != EnvironmentTrap || unchecked((int)(revision - state.revision)) <= 0) return;
                ClearPendingEnvironmentReplay(pending.id);
                state.revision = revision;
            }
            else environmentState.environmentStates[pending.id] = new EnvironmentState {
                id = pending.id, kind = EnvironmentTrap, revision = revision,
                position = new Vector2(BitConverter.ToSingle(pending.packet, 16), BitConverter.ToSingle(pending.packet, 20)) };
        }

        private void SendChestAcquisition(RemoteChestAcquisition action)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentAck;
            packet[5] = (byte)action.slot;
            packet[6] = EnvironmentAckApplied;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, action.txn);
            ProjectileWire.WriteUInt32(packet, 12, (uint)action.id);
            packet[25] = EnvironmentChest;
            ProjectileWire.WriteUInt32(packet, 28, action.binding);
            SendWorldPacket(packet, action.source);
        }

        private void ApplyChestAcquisition(byte[] packet, uint txn)
        {
            if (packet[6] != EnvironmentAckApplied || packet[5] != mySlot
                || BitConverter.ToUInt32(packet, 28) != LocalOriginBinding() || !appliedChestAcquisitions.Add(txn)) return;
            GameManager.Instance.PrimaryPlayer.TriggerItemAcquisition();
        }

        private void HandleEnvironmentAck(byte[] packet)
        {
            if (!IsClient || packet.Length < EnvironmentPacketSize || packet[7] != ProtocolRevision) return;
            uint txn = BitConverter.ToUInt32(packet, 8);
            byte status = packet[6];
            if (status < EnvironmentAckApplied || status > EnvironmentAckBusy) return;
            if (packet[25] == EnvironmentChestPreview)
            {
                HandleChestPreviewAck(packet, txn);
                return;
            }
            if (packet[25] == EnvironmentChest)
            {
                ApplyChestAcquisition(packet, txn);
                return;
            }
            ChestRejectReason chestReason = (ChestRejectReason)packet[20];
            int resolvedId = BitConverter.ToInt32(packet, 21);
            ClientEnvironmentRequest pending;
            if (status == EnvironmentAckBusy) return;
            if (!environmentState.pendingEnvironmentRequests.TryGetValue(txn, out pending)) return;
            if (status == EnvironmentAckUnknown && pending.id != BitConverter.ToInt32(packet, 12)) return;
            ApplyModuleRevisionAck(pending, packet);
            environmentState.pendingEnvironmentRequests.Remove(txn);
            environmentState.pendingUnlockedChestOpens.Remove(pending.id);
            if (resolvedId > 0) environmentState.pendingUnlockedChestOpens.Remove(resolvedId);
            if (pending.packet[25] == EnvironmentChest && resolvedId > 0 && resolvedId != pending.id)
            {
                environmentState.chestIdAliases[resolvedId] = pending.id;
                if (status == EnvironmentAckApplied)
                    environmentState.confirmedChestOpenPositions[resolvedId] = new Vector2(
                        BitConverter.ToSingle(pending.packet, 16), BitConverter.ToSingle(pending.packet, 20));
                else environmentState.confirmedChestOpenPositions.Remove(resolvedId);
            }
            SettleChestKey(txn, status);
            if (pending.packet[25] == EnvironmentChest && status != EnvironmentAckApplied)
            {
                LogChestDiagThrottled("ack-rej", "[chest-diag][client] ack status=" + status
                    + " reason=" + chestReason + " id=" + pending.id + " resolvedId=" + resolvedId + " txn=" + txn);
            }
            if (pending.packet[25] == BigShotgunEnvironmentKind) CompleteBigShotgun(txn, status);
            if (IsNpcPersonalVariantPacket(pending.packet)) CompleteNpcPersonalVariant(txn, status);
            if (status == EnvironmentAckApplied || status == EnvironmentAckTerminal)
            {
                environmentState.environmentRequestAcks++;
                return;
            }
            // Unknown can also mean the host found the target but declined the action.
            ReplayRejectedModuleTrigger(pending);
            ClearPredictedCheeseEat(pending.packet, pending.id);
            environmentState.environmentRequestUnknown++;
            RecordKnownUnknownBreakable(pending.packet, pending.id);
            EnvironmentLogThrottled("unknown", "Environment request for unknown id=" + pending.id
                + " was rejected by the host (txn=" + txn + ")");
        }

        private static bool IsBreakableEnvironmentKind(byte kind)
        {
            return kind == EnvironmentMinor || kind == EnvironmentMajor || kind == EnvironmentObject;
        }

        private static long UnknownBreakableKey(byte kind, int id)
        {
            return ((long)kind << 32) | (uint)id;
        }

        private void RecordKnownUnknownBreakable(byte[] packet, int id, bool timedOut = false)
        {
            byte kind = packet[25];
            if (!IsBreakableEnvironmentKind(kind)) return;
            long key = UnknownBreakableKey(kind, id);
            float until;
            if (!environmentState.clientKnownUnknownBreakables.TryGetValue(key, out until)
                && environmentState.clientKnownUnknownBreakables.Count >= EnvironmentIdentityStormCore.MaxTrackedEntries) return;
            float delay = timedOut ? EnvironmentIdentityStormCore.ClientTimeoutBackoffSeconds
                : EnvironmentIdentityStormCore.ClientUnknownBackoffSeconds;
            environmentState.clientKnownUnknownBreakables[key] = Mathf.Max(until, Time.unscaledTime + delay);
            EnvironmentState known;
            if (kind == EnvironmentMajor && environmentState.environmentStates.TryGetValue(id, out known)
                && known.kind == kind)
                environmentIdentityStorm.failedMajorRevisions[id] = known.revision;

            if (!environmentIdentityStorm.TryConsumeClientFailureLog(key)) return;
            Component target;
            bool indexed = environmentState.environmentIndex.TryGetValue(id, out target) && IsLiveEnvironmentTarget(target, id, kind);
            RoomHandler room = indexed ? target.transform.position.GetAbsoluteRoom() : null;
            LogBoth("ENV-REQUEST-FAILED id=" + id + " kind=" + kind + " txn=" + BitConverter.ToUInt32(packet, 12)
                + " name=" + (indexed ? target.name : "?") + " room=" + (room != null ? RoomName(room) : "?")
                + " pos=(" + BitConverter.ToSingle(packet, 16) + "," + BitConverter.ToSingle(packet, 20)
                + ") damage=" + BitConverter.ToSingle(packet, 28) + " reason=" + (timedOut ? "expired" : "host-unknown"));
        }

        private bool BreakableInBackoff(byte kind, int id)
        {
            long key = UnknownBreakableKey(kind, id);
            float until;
            if (environmentState.clientKnownUnknownBreakables.TryGetValue(key, out until))
            {
                // Only Major publishes Alive. The ledger accepts increasing revisions,
                // so a replay of the snapshot present at failure cannot lift backoff.
                EnvironmentState live;
                uint previous;
                bool freshAlive = kind == EnvironmentMajor && environmentState.environmentStates.TryGetValue(id, out live)
                    && live.kind == kind && live.lastStatus == EnvironmentAlive && !live.destroyed && live.revision != 0
                    && (!environmentIdentityStorm.failedMajorRevisions.TryGetValue(id, out previous)
                        || unchecked((int)(live.revision - previous)) > 0);
                if (Time.unscaledTime < until && !freshAlive) return true;
                environmentState.clientKnownUnknownBreakables.Remove(key);
                if (kind == EnvironmentMajor) environmentIdentityStorm.failedMajorRevisions.Remove(id);
            }
            return false;
        }

        private bool SuppressBreakableHit(byte kind, int id, float damage, bool forceDamageOverride)
        {
            if (BreakableInBackoff(kind, id)) return true;
            if (kind == EnvironmentMajor && !EnvironmentRefactorRules.IsForcedMajorBreak(forceDamageOverride, damage))
            {
                // Keep one unresolved target from filling the shared pacer. Beyond
                // one timeout's worth of sends even an otherwise idle link falls behind.
                const int maxQueuedHits = (int)(EnvironmentSendRatePerSecond * EnvironmentRequestTotalTimeout);
                if (environmentState.pendingEnvironmentSends.Count < maxQueuedHits) return false;
                EnvironmentState live;
                if (environmentState.environmentStates.TryGetValue(id, out live)
                    && live.kind == kind && live.lastStatus == EnvironmentAlive) return false;
                int queuedHits = 0;
                foreach (byte[] queued in environmentState.pendingEnvironmentSends)
                {
                    if (queued[25] != kind || BitConverter.ToInt32(queued, 8) != id) continue;
                    queuedHits++;
                    if (queuedHits >= maxQueuedHits) return true;
                }
                return false;
            }
            foreach (ClientEnvironmentRequest pending in environmentState.pendingEnvironmentRequests.Values)
            {
                if (pending.id == id && pending.packet != null && pending.packet.Length == EnvironmentPacketSize
                    && pending.packet[25] == kind
                    && EnvironmentRefactorRules.IsIdempotentBreakRequest(pending.packet, EnvironmentPacketSize,
                        EnvironmentDamaged, EnvironmentMinor, EnvironmentMajor, EnvironmentObject))
                    return true;
            }
            for (int i = 0; i < environmentState.pendingEnvironmentSends.Count; i++)
            {
                byte[] queued = environmentState.pendingEnvironmentSends[i];
                if (queued != null && queued.Length == EnvironmentPacketSize
                    && queued[25] == kind && BitConverter.ToInt32(queued, 8) == id
                    && EnvironmentRefactorRules.IsIdempotentBreakRequest(queued, EnvironmentPacketSize,
                        EnvironmentDamaged, EnvironmentMinor, EnvironmentMajor, EnvironmentObject))
                    return true;
            }
            return false;
        }

        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0, byte trapAction = 0)
        {
            bool alternate;
            int generation;
            // Another player can change the same switch or bridge before our request arrives.
            bool repeatableTrigger = TryDecodeMineCartSwitchDirection(trapAction, out alternate)
                || TryDecodeInvisibleBridgeGeneration(trapAction, out generation);
            // A flip can arrive while the subsequent roll that broke the brazier is still in flight.
            bool brazierFlip = trapAction >= TrapAndFuseRules.BrazierActionFlipNorth
                && trapAction <= TrapAndFuseRules.BrazierActionFlipWest;
            List<uint> answered = environmentState.environmentAnsweredScratch;
            answered.Clear();
            foreach (KeyValuePair<uint, ClientEnvironmentRequest> request in environmentState.pendingEnvironmentRequests)
                if (request.Value.id == id && !IsNpcPersonalVariantPacket(request.Value.packet)
                    && request.Value.packet[25] != BigShotgunEnvironmentKind
                    && !HasChestKeyEscrow(request.Key)
                    && (status == 0 || request.Value.packet[24] == status))
                {
                    byte[] packet = request.Value.packet;
                    if (packet[24] == EnvironmentTrapRequest && packet[25] == EnvironmentTrap)
                    {
                        if (repeatableTrigger) continue;
                        if (brazierFlip && packet[EnvironmentFlipDirectionOffset] == TrapAndFuseRules.BrazierActionBreak) continue;
                    }
                    answered.Add(request.Key);
                }
            int clearedQueued = 0;
            for (int i = environmentState.pendingEnvironmentSends.Count - 1; i >= 0; i--)
            {
                byte[] packet = environmentState.pendingEnvironmentSends[i];
                if (BitConverter.ToInt32(packet, 8) == id
                    && packet[25] != BigShotgunEnvironmentKind
                    && !HasChestKeyEscrow(BitConverter.ToUInt32(packet, 12))
                    && (status != 0 ? packet[24] == status : IsTerminalEnvironmentRequest(packet)))
                {
                    environmentState.pendingEnvironmentSends.RemoveAt(i);
                    clearedQueued++;
                }
            }
            for (int i = 0; i < answered.Count; i++) environmentState.pendingEnvironmentRequests.Remove(answered[i]);
            if (clearedQueued > 0)
                EnvironmentLogThrottled("terminal-queue-cleared", "Environment terminal clear id=" + id
                    + " queued=" + clearedQueued + " sent=" + answered.Count);
        }

        private static int ClassifyEnvironmentRequest(float now, float firstSentAt, float nextRetryAt)
        {
            return EnvironmentRefactorRules.ClassifyRequest(now, firstSentAt, nextRetryAt,
                EnvironmentRequestTotalTimeout, EnvironmentRequestWait, EnvironmentRequestResend, EnvironmentRequestExpire);
        }

        private void TickEnvironmentRequests(byte onlyKind = 0)
        {
            if (!IsClient) return;
            float now = Time.unscaledTime;
            if (onlyKind == 0) CancelUnsentChestKeys(now);
            TickEnvironmentSends(onlyKind);
            List<uint> expired = null;
            foreach (KeyValuePair<uint, ClientEnvironmentRequest> entry in environmentState.pendingEnvironmentRequests)
            {
                ClientEnvironmentRequest request = entry.Value;
                if (onlyKind != 0 && request.packet[25] != onlyKind) continue;
                int action = ClassifyEnvironmentRequest(now, request.firstSentAt, request.nextRetryAt);
                if (action == EnvironmentRequestExpire)
                {
                    if (expired == null) expired = new List<uint>();
                    expired.Add(entry.Key);
                    continue;
                }
                if (action != EnvironmentRequestResend) continue;
                request.attempts++;
                // Retry backoff (plan 8.1 keeps the ~0.35s initial pace and the
                // 5s deadline; only nextRetryAt moves): a request the host has
                // not admitted yet must not keep re-filling the admission queue
                // every 0.35s - that storm is what turned one busy answer into
                // a thousand rejected datagrams.
                float backoff = Mathf.Min(1.6f,
                    EnvironmentRequestRetryInterval * Mathf.Pow(1.6f, request.attempts - 1));
                request.nextRetryAt = now + backoff;
                environmentState.environmentRequestRetries++;
                ProfileRetry();
                SendWorldPacket(request.packet, manualPeer);
            }
            if (expired == null) return;
            for (int i = 0; i < expired.Count; i++)
            {
                ClientEnvironmentRequest request = environmentState.pendingEnvironmentRequests[expired[i]];
                environmentState.pendingEnvironmentRequests.Remove(expired[i]);
                ClearPredictedCheeseEat(request.packet, request.id);
                SettleChestKey(request.txn, 0);
                if (request.packet[25] == BigShotgunEnvironmentKind) CompleteBigShotgun(request.txn, 0);
                if (IsNpcPersonalVariantPacket(request.packet)) CompleteNpcPersonalVariant(request.txn, 0);
                if (EnvironmentRefactorRules.IsBreakablePacket(request.packet))
                    RecordKnownUnknownBreakable(request.packet, request.id, timedOut: true);
                // A request that ran out of time is a failure, not a success:
                // count it and report it without pretending the host answered.
                environmentState.environmentRequestExpired++;
                EnvironmentLogThrottled("expired", "Environment request expired without a host response, id="
                    + request.id + " txn=" + request.txn + " attempts=" + request.attempts);
            }
        }

        // Keep the plugin-facing contract; wire values and decisions belong to TrapAndFuseRules.
        private const byte EnvironmentChestFuseLit = TrapAndFuseRules.EnvironmentChestFuseLit;
        private const byte EnvironmentChestFuseKilled = TrapAndFuseRules.EnvironmentChestFuseKilled;
        private const byte EnvironmentChestFuseExploded = TrapAndFuseRules.EnvironmentChestFuseExploded;
        private const byte EnvironmentChestMimicTransformed = TrapAndFuseRules.EnvironmentChestMimicTransformed;
        internal const byte BrazierActionFlipNorth = TrapAndFuseRules.BrazierActionFlipNorth;
        internal const byte BrazierActionFlipEast = TrapAndFuseRules.BrazierActionFlipEast;
        internal const byte BrazierActionFlipSouth = TrapAndFuseRules.BrazierActionFlipSouth;
        internal const byte BrazierActionFlipWest = TrapAndFuseRules.BrazierActionFlipWest;
        internal const byte BrazierActionBreak = TrapAndFuseRules.BrazierActionBreak;
        internal const byte BabyDragunActionBase = TrapAndFuseRules.BabyDragunActionBase;
        internal const byte BabyDragunActionReleased = TrapAndFuseRules.BabyDragunActionReleased;
        internal const byte InvisibleBridgeActionBase = TrapAndFuseRules.InvisibleBridgeActionBase;
        internal const int InvisibleBridgeGenMod = TrapAndFuseRules.InvisibleBridgeGenMod;
        internal const byte GungeonEggActionHatch = TrapAndFuseRules.GungeonEggActionHatch;
        internal static bool IsChestFuseStatus(byte status)
        {
            return TrapAndFuseRules.IsChestFuseStatus(status);
        }
        internal static int ClassifyBasicTrapReplayState(int currentState, bool isTimerTrap)
        {
            return TrapAndFuseRules.ClassifyBasicTrapReplayState(currentState, isTimerTrap);
        }
        internal static bool ShouldApplyChestFuseTransition(bool chestBroken, bool chestOpen,
            byte currentFuseStatus, byte incomingStatus)
        {
            return TrapAndFuseRules.ShouldApplyChestFuseTransition(chestBroken, chestOpen, currentFuseStatus, incomingStatus);
        }
        internal static byte EncodeMineCartSwitchDirection(bool useAlternate)
        {
            return TrapAndFuseRules.EncodeMineCartSwitchDirection(useAlternate);
        }
        internal static bool TryDecodeMineCartSwitchDirection(byte direction, out bool useAlternate)
        {
            return TrapAndFuseRules.TryDecodeMineCartSwitchDirection(direction, out useAlternate);
        }
        internal static byte EncodeBrazierFlipVector(float dx, float dy)
        {
            return TrapAndFuseRules.EncodeBrazierFlipVector(dx, dy);
        }
        internal static bool TryDecodeBrazierAction(byte action, out bool isBreak, out float dirX, out float dirY)
        {
            return TrapAndFuseRules.TryDecodeBrazierAction(action, out isBreak, out dirX, out dirY);
        }
        internal static byte EncodeBabyDragunJailAction(int itemsEaten, bool released)
        {
            return TrapAndFuseRules.EncodeBabyDragunJailAction(itemsEaten, released);
        }
        internal static bool TryDecodeBabyDragunJailAction(byte action, out int itemsEaten, out bool released)
        {
            return TrapAndFuseRules.TryDecodeBabyDragunJailAction(action, out itemsEaten, out released);
        }
        internal static int ComputeInvisibleBridgeSeed(int floorSeed, int baseX, int baseY, int generation)
        {
            return TrapAndFuseRules.ComputeInvisibleBridgeSeed(floorSeed, baseX, baseY, generation);
        }
        internal static byte EncodeInvisibleBridgeGeneration(int generation)
        {
            return TrapAndFuseRules.EncodeInvisibleBridgeGeneration(generation);
        }
        internal static bool TryDecodeInvisibleBridgeGeneration(byte action, out int generation)
        {
            return TrapAndFuseRules.TryDecodeInvisibleBridgeGeneration(action, out generation);
        }
    }
}
