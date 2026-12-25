using System;
using System.Collections.Generic;
using UnityEngine;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.GoopLiveJournalPort;
using GoopOp = EtgMultiplayer.EtgMultiplayerPlugin.GoopOp;
using GoopLiveCoverage = EtgMultiplayer.EtgMultiplayerPlugin.GoopLiveCoverage;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    internal static class GoopLiveJournalPolicy
    {
        internal static void Record(Port port, DeadlyDeadlyGoopManager manager,
            byte op, float ax, float ay, float bx, float by, float cx, int sourceCause,
            bool suppressSplashes)
        {
            if (!GoopWire.IsGeometryValid(op, ax, ay, bx, by, cx)) return;
            GoopDefinition def = manager.goopDefinition;
            if (def == null) return;
            EtgMultiplayerGoopState goopState = port.State;
            ushort index = GoopDefinitionCatalog.IndexFor(goopState, def);
            if (index == 0xFFFF) { goopState.Capture.RecordDefinitionOverflow(); return; }
            goopState.goopStamps++;
            bool electric = GoopOp.IsElectric(op);
            GoopOp record = !electric && goopState.goopFreeCells.Count != 0
                ? goopState.goopFreeCells.Pop() : goopState.Capture.TakePublication(electric);
            record.op = op;
            record.definitionIndex = index;
            record.opId = goopState.Capture.AllocateOpId();
            record.tick = port.HostTick;
            record.recordedAt = BraveTime.ScaledTimeSinceStartup;
            record.lifespanSeconds = Port.IsTransform(op)
                ? Port.TransformLifespan(op, def)
                : (op != GoopWire.OpRemoveCircle && def.usesLifespan
                    ? def.lifespan + def.fadePeriod : float.MaxValue);
            record.burnRefreshSeconds = op <= GoopWire.OpRect && goopState.Capture.PrimitiveBurnRefresh
                ? Port.TransformLifespan(GoopWire.OpIgniteCell, def) : 0f;
            if (sourceCause == 0) goopState.goopSourceCauseZeroCaptured++;
            record.sourceCauseId = GoopWire.EncodeSourceCause(sourceCause);
            // Preserve the host's native suppressSplashes argument for area replay.
            record.suppressSplashes = suppressSplashes;
            record.friendlySource = port.Friendly;
            record.ax = ax; record.ay = ay; record.bx = bx; record.by = by; record.cx = cx;
            Append(port, manager, record);
            // The shape's rounded tick can be wrong on either side of fade.
            // Follow it with the observed cell outcomes: timed for a reset,
            // eternal for a faded neighbor. Both keep the shape's cause.
            if (op <= GoopWire.OpRect && goopState.goopPrimitiveBurnEvidence.Count != 0)
            {
                foreach (var outcome in goopState.goopPrimitiveBurnEvidence)
                    RecordCell(port, manager, GoopWire.OpAddCell, outcome.cell.x, outcome.cell.y,
                        outcome.fraction, outcome.refreshed, sourceCause);
                goopState.goopPrimitiveBurnEvidence.Clear();
            }
        }

        // #254: the tail every published op shares.  Journaled the moment the id exists, not when its
        // datagram happens to go out: the live flush is paced across frames (see TickGoop), so an id
        // must already be replayable while the rest of its burst is still being sent - a peer that
        // asks inside that window is answered from the journal instead of a fresh snapshot.  Pruning
        // in runs keeps the List.RemoveAt(0) cost from being paid per captured op.  A per-cell op can
        // come from a static native entry with no manager (ForceClear), hence the null guard.
        internal static void Append(Port port, DeadlyDeadlyGoopManager manager,
            GoopOp record)
        {
            EtgMultiplayerGoopState goopState = port.State;
            record.references = 1;
            // Never evict an unsent head to admit a new op. The journal
            // cursor tracks live work; snapshot-only gaps belong to each peer.
            if (goopState.Capture.DeferredLiveFrom == 0)
            {
                if (goopState.goopBatch.Count < Port.LiveLimit)
                {
                    record.references++;
                    goopState.goopBatch.Add(record);
                }
                else goopState.Capture.DeferLive(record.opId);
            }
            goopState.goopJournal.Add(record);
            // A static force-clear can change any manager, including one whose
            // cells have already been sampled. Track it even outside a cut.
            if (manager == null && record.op == GoopWire.OpForceClearCell)
            {
                unchecked { goopState.goopGlobalClearWatermark++; }
            }
            else if (goopState.Capture.CutCollecting && manager != null)
                port.NoteCutMutation(manager);
            int effectiveJournalCap = port.CutActive
                ? Port.JournalCapacity * 2 : Port.JournalCapacity;
            if (goopState.goopJournal.Count > effectiveJournalCap + Port.PruneSlack)
            {
                int trim = goopState.goopJournal.Count - effectiveJournalCap;
                for (int i = 0; i < trim; i++) goopState.goopJournal[i].Release(goopState.goopFreeCells);
                goopState.goopJournal.RemoveRange(0, trim);
                goopState.Capture.RejectExpired(trim);
            }
            // Batch everything the same frame produced into one datagram.
            if (goopState.Capture.FlushAt < 0f) goopState.Capture.ScheduleFlush(Time.unscaledTime);
        }

        // Ignition and a subsequent native burning-oil refresh have independent timers.
        // Do not turn an ordinary AddCell into a finite terrain creation.
        // ForceClear comes from a static entry and applies before definition resolution.
        internal static void RecordCell(Port port, DeadlyDeadlyGoopManager manager,
            byte op, int x, int y, float fraction, bool burnRefresh = false, int? areaSource = null)
        {
            if (!GoopWire.CellCoordinateInRangeForKind(op, x)
                || !GoopWire.CellCoordinateInRangeForKind(op, y))
                return;
            EtgMultiplayerGoopState goopState = port.State;
            ushort index = 0;
            if (manager != null)
            {
                GoopDefinition definition = manager.goopDefinition;
                if (definition == null) { goopState.goopCellNoDefinition++; return; }
                index = GoopDefinitionCatalog.IndexFor(goopState, definition);
                if (index == 0xFFFF) { goopState.Capture.RecordDefinitionOverflow(); return; }
            }
            GoopOp record = goopState.goopFreeCells.Count == 0 ? new GoopOp() : goopState.goopFreeCells.Pop();
            record.burnRefreshSeconds = 0f;
            record.op = op;
            record.definitionIndex = index;
            record.opId = goopState.Capture.AllocateOpId();
            record.tick = port.HostTick;
            record.recordedAt = BraveTime.ScaledTimeSinceStartup;
            record.lifespanSeconds = op == GoopWire.OpIgniteCell && manager != null
                ? Port.TransformLifespan(op, manager.goopDefinition)
                : float.MaxValue;
            if (burnRefresh)
                record.burnRefreshSeconds = Port.TransformLifespan(GoopWire.OpIgniteCell, manager.goopDefinition);
            // A boundary follow-up must not overwrite the shape's source or splash twice.
            record.sourceCauseId = GoopWire.EncodeSourceCause(areaSource ?? GoopWire.SourceCauseNone);
            record.suppressSplashes = areaSource.HasValue;
            record.friendlySource = port.Friendly;
            record.ax = x; record.ay = y; record.bx = fraction; record.by = 0f; record.cx = 0f;
            Append(port, manager, record);
            if (op == GoopWire.OpAddCell) goopState.goopCellPublishedAdd++;
            else if (op == GoopWire.OpRemoveCell) goopState.goopCellPublishedRemove++;
            else if (op == GoopWire.OpIgniteCell) goopState.goopCellPublishedIgnite++;
            else if (op == GoopWire.OpForceClearCell) goopState.goopCellPublishedForceClear++;
        }

        // Only a common receipt can trim retained ops. A gap BEFORE the
        // journal is different: it is snapshot-only for each uncovered peer,
        // not a reason to hold back the live suffix (even an Applied can be lost).
        internal static void Prepare(Port port)
        {
            EtgMultiplayerGoopState goopState = port.State;
            ulong common = ulong.MaxValue;
            ulong first = goopState.Capture.DeferredLiveFrom == 0 ? 0UL : goopState.goopJournal[0].opId;
            ulong lostThrough = first > goopState.Capture.DeferredLiveFrom ? first - 1UL : 0UL;
            goopState.Capture.ClearLiveDebt();
            foreach (KeyValuePair<PeerHandle, Peer> pair in port.Peers)
            {
                Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot >= goopState.goopLiveCoverage.Length) continue;
                GoopLiveCoverage state = goopState.goopLiveCoverage[slot];
                state.Bind(peer, port.TransferFloor);
                common = Math.Min(common, state.confirmed);
                if (lostThrough > state.confirmed) state.debtThrough = Math.Max(state.debtThrough, lostThrough);
                goopState.goopLiveCoverage[slot] = state;
                if (state.debtThrough == 0) continue;
                // Retry even on an otherwise quiet floor after refusal, expiry
                // or a cut which was pinned too early to cover the whole gap.
                goopState.Capture.NoteLiveDebt();
                port.RequestDebtCut(peer, slot, state.confirmed);
            }
            if (common == ulong.MaxValue) common = 0;
            while (goopState.Capture.BatchSent < goopState.goopBatch.Count && goopState.goopBatch[goopState.Capture.BatchSent].opId <= common)
            {
                goopState.goopBatch[goopState.Capture.BatchSent].Release(goopState.goopFreeCells);
                goopState.goopBatch[goopState.Capture.RetireBatchHead()] = null;
            }
            if (goopState.Capture.DeferredLiveFrom == 0) return;
            goopState.Capture.RebaseDeferredLive(first, common);
            if (goopState.Capture.DeferredLiveFrom < goopState.nextGoopOpId) goopState.Capture.ScheduleFlush(Time.unscaledTime);
            // Refill from the exact uncovered suffix. Stop at the hard bound,
            // even if the cut journal temporarily holds twice its normal size.
            while (goopState.Capture.DeferredLiveFrom < goopState.nextGoopOpId && goopState.goopBatch.Count < Port.LiveLimit)
            {
                GoopOp record = goopState.goopJournal[(int)(goopState.Capture.DeferredLiveFrom - first)];
                record.references++;
                goopState.goopBatch.Add(record);
                goopState.Capture.AdvanceDeferredLive();
            }
            if (goopState.Capture.DeferredLiveFrom >= goopState.nextGoopOpId) goopState.Capture.ClearDeferredLive();
        }

        internal static int Budget(EtgMultiplayerGoopState goopState, int pending)
        {
            if (pending <= Port.DatagramsPerFrame * GoopWire.MaxOpsPerMessage || goopState.goopReplayJobActive
                || goopState.goopResendQueue.Count != 0) return Port.DatagramsPerFrame;
            for (int i = 1; i < goopState.goopHostRequests.Length; i++)
                if (goopState.goopHostRequests[i].hasReplay)
                    return Port.DatagramsPerFrame;
            const int electricBudget = Port.DatagramsPerFrame * 4;
            int start = goopState.Capture.BatchSent;
            int end = start + Math.Min(pending, electricBudget * GoopWire.MaxOpsPerMessage);
            for (int index = start; index < end; ++index)
                if (goopState.goopBatch[index].op == GoopWire.OpElectrifyLine) return electricBudget;
            return pending > Port.LiveLimit / 8 ? Port.DatagramsPerFrame + 2 : Port.DatagramsPerFrame;
        }

        internal static void Tick(Port port)
        {
            EtgMultiplayerGoopState goopState = port.State;
            goopState.Capture.AdvanceSelfTest();
            // #256: flush the bounded request-log ring outside the receive pump.
            port.TickBeforeFlush();
            if (port.HostStarted)
            {
                port.TickWatermark();
                if (goopState.goopBatch.Count != 0 || goopState.Capture.DeferredLiveFrom != 0 || goopState.Capture.LiveDebtPending) Prepare(port);
            }
            bool flushDue = goopState.Capture.FlushAt >= 0f && Time.unscaledTime >= goopState.Capture.FlushAt;
            // A paced flush continues on the frames after it started: the batch's ids are already in
            // the journal (GoopRecord), so the rest of the burst is replayable while it is still going
            // out, and the receivers see a bounded number of op datagrams per frame instead of the
            // whole burst in one.
            if (goopState.Capture.BatchSent > 0) flushDue = true;
            if (!flushDue) return;
            goopState.Capture.ConsumeFlush();
            if (goopState.goopBatch.Count == 0) { goopState.Capture.RestartBatch(); return; }
            if (port.HostStarted)
            {
                // Plan 7.3 by construction: a burst bigger than the journal cannot be followed by
                // any receiver from the ops alone, and a receiver that silently resolves the gap is
                // not converged - it is missing real terrain.  Measured: one item's own line laid
                // 1000 cells in one flush against a 512-op journal, and peers ended up holding none
                // of them while asking nothing further.  The real cells are therefore offered
                // without waiting to be asked, throttled so a goop-heavy stretch cannot turn into a
                // baseline storm.
                int pendingOps = goopState.goopBatch.Count - goopState.Capture.BatchSent;
                if (pendingOps > Port.JournalCapacity
                    && Time.unscaledTime - goopState.Capture.BaselineProactiveAt >= Port.ProactiveSeconds)
                {
                    goopState.Capture.OfferBaseline(Time.unscaledTime);
                    port.OfferCut(pendingOps);
                }
                // Round 3: paced.  A floor-start burst used to go out as 10-70 datagrams inside one
                // frame; the receivers are still loading their floor then, their receive pump is past
                // its soft deadline and its bounded backlog is full, and the overflow path DROPS what
                // arrives next - measured on the boss floor (run 20260921-010842-859) as three clients
                // missing the same ids at the same moment (`gap570`, `gl17`, `applied` frozen while
                // `recv` grew by 13k) and differing from the host by the same 192 cells afterwards.
                int datagrams = 0;
                int budget = Budget(goopState, pendingOps);
                while (goopState.Capture.BatchSent < goopState.goopBatch.Count && datagrams < budget)
                {
                    int count = Math.Min(GoopWire.MaxOpsPerMessage, goopState.goopBatch.Count - goopState.Capture.BatchSent);
                    goopState.Capture.AdvanceSequence();
                    // Broadcast wraps the inner packet synchronously. Replay
                    // packets may outlive this call and never use this cache.
                    bool needsCut;
                    byte[] packet = BuildOps(port, goopState.goopBatch, goopState.Capture.BatchSent, count, goopState.Capture.Sequence, false,
                        out needsCut, null, goopState.goopLiveBuffers);
                    if (packet != null) port.Broadcast(packet);
                    for (int index = goopState.Capture.BatchSent; index < goopState.Capture.BatchSent + count; index++)
                    {
                        goopState.goopBatch[index].Release(goopState.goopFreeCells);
                        goopState.goopBatch[index] = null;
                    }
                    goopState.Capture.RecordBatchSent(count);
                    datagrams++;
                }
                if (goopState.Capture.BatchSent > 0 && goopState.Capture.BatchSent < goopState.goopBatch.Count) goopState.goopLiveFlushPaced++;
            }
            if (goopState.Capture.BatchSent >= goopState.goopBatch.Count)
            {
                goopState.goopBatch.Clear();
                goopState.Capture.RestartBatch();
            }
            else if (goopState.Capture.BatchSent >= Port.LiveLimit / 2 && goopState.Capture.BatchSent >= goopState.goopBatch.Count / 2)
            {
                goopState.goopBatch.RemoveRange(0, goopState.Capture.BatchSent);
                goopState.Capture.RestartBatch();
                goopState.Capture.ScheduleFlush(Time.unscaledTime);
            }
        }

        internal static byte[] BuildOps(Port port, List<GoopOp> ops, int start, int count, uint sequence, bool replay,
            out bool needsCut, Peer requester, byte[][] liveBuffers)
        {
            EtgMultiplayerGoopState goopState = port.State;
            needsCut = false;
            List<GoopOpWire> wire = goopState.goopOpWireScratch;
            wire.Clear();
            for (int i = start; i < start + count; i++)
            {
                GoopOp op = ops[i];
                GoopOpWire entry = new GoopOpWire();
                entry.opId = op.opId;
                entry.tick = op.tick;
                entry.definitionIndex = op.definitionIndex;
                entry.sourceCauseId = op.sourceCauseId;
                entry.suppressSplashes = op.suppressSplashes;
                entry.friendlySource = op.friendlySource;
                entry.kind = op.op;
                entry.ax = op.ax; entry.ay = op.ay; entry.bx = op.bx; entry.by = op.by; entry.cx = op.cx;
                uint remaining = RemainingTicks(op.recordedAt, op.lifespanSeconds);
                // One op cannot describe a spent seed and distinct later visits.
                // Never settle this ID or extend the seed to the tail's deadline.
                // The final ID may never be followed by a gap. Retain its repair
                // separately from the best-effort proactive backlog offer.
                if (remaining <= (replay ? 0u : Port.MinimumLiveTicks) && op.MayHaveChargeTail)
                {
                    needsCut = true;
                    if (!replay || requester != null) port.ChargeRepair(op, requester);
                    continue;
                }
                // A live packet can be consumed before Unity starts the seed.
                // Remember its recipients now, but only repair a genuinely late
                // start. An ordinary yield after the first advance is not a start.
                if (op.pendingFloodStarts != 0 && remaining != GoopWire.EternalRemainingTicks
                    && (!replay || requester != null))
                    port.ChargeRepair(op, requester, provisional: true);
                // The validator reserves zero for replay. Live transforms with less than
                // one complete tick left (RemainingTicks rounds up) use the same spent
                // marker as expired ones; the receiver must not restart the native timer.
                entry.remainingTicks = replay ? remaining : Math.Max(Port.MinimumLiveTicks, remaining);
                // Eternal oil has no terrain clock. Use its otherwise eternal remainder
                // for the refreshed burn. Keep one tick even on replay: zero settles the
                // whole shape and would discard any unlit oil the same add created.
                if (op.burnRefreshSeconds > 0f)
                    entry.remainingTicks = Math.Max(Port.MinimumLiveTicks, RemainingTicks(op.recordedAt, op.burnRefreshSeconds));
                wire.Add(entry);
            }
            return wire.Count == 0 ? null : GoopWire.BuildOps(wire, sequence, port.HostTick, replay, Port.Revision, liveBuffers);
        }

        // Remaining lifetime as the receiver will need it: a replay must hand over
        // the *real* remainder in scaled game time (matching DeadlyDeadlyGoopManager.LateUpdate,
        // which decrements remainingLifespan by BraveTime.DeltaTime and skips paused/timeScale<=0 frames).
        internal static uint RemainingTicks(float recordedAt, float lifespanSeconds)
        {
            if (GoopReplayTimingRules.IsEternal(lifespanSeconds)) return GoopWire.EternalRemainingTicks;
            return GoopReplayTimingRules.FiniteRemainingTicks(recordedAt, lifespanSeconds,
                BraveTime.ScaledTimeSinceStartup);
        }
    }
}
