using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal struct GoopDefinitionKey : IEquatable<GoopDefinitionKey>
        {
            public readonly string Name;
            public readonly ulong Content;
            public GoopDefinitionKey(string name, ulong content) { Name = name; Content = content; }
            public bool Equals(GoopDefinitionKey other) { return Name == other.Name && Content == other.Content; }
            public override bool Equals(object value) { return value is GoopDefinitionKey && Equals((GoopDefinitionKey)value); }
            public override int GetHashCode() { return (Name == null ? 0 : Name.GetHashCode()) ^ Content.GetHashCode(); }
        }

        // Other Goop partials and the compatibility API still call these entries. Pass the
        // original cache storage through, including the per-thread fingerprint scratch.
        internal static ulong GoopDefinitionFingerprint(GoopDefinition definition, bool includeAssetNames = true)
        {
            return GoopDefinitionCatalog.Fingerprint(definition, includeAssetNames, ref goopDefinitionPath);
        }

        private static uint MixBits(uint hash, uint value)
        {
            return GoopDefinitionCatalog.MixBits(hash, value);
        }

        internal static GoopDefinition ResolveGoopDefinition(string key, ulong contentHash = 0)
        {
            return GoopDefinitionCatalog.Resolve(key, contentHash, GoopDefinitionCache,
                GoopNamedDefinitionCache, ref goopDefinitionCatalogRefreshPending);
        }

        internal static GoopDefinitionKey VerifyGoopDefinitionForFrame(GoopDefinition definition)
        {
            return GoopDefinitionCatalog.VerifyForFrame(definition, GoopVerifiedDefinitions, ref goopDefinitionVerifiedFrame);
        }

        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        {
            return GoopDefinitionCatalog.IndexFor(goopState, definition);
        }

        private GoopDefinition GoopDefinitionByIndex(ushort index)
        {
            return GoopDefinitionCatalog.ByIndex(goopState, index, ref goopDefinitionCatalogRefreshPending);
        }

        private byte[] BuildGoopDefinitionTable()
        {
            return GoopDefinitionCatalog.BuildTable(goopState, ProtocolRevision);
        }

        internal void NoteCatalogDefinitionNeed() { NoteGoopDefinitionNeed(); }
        internal void LogGoopCatalog(string message) { LogBoth(message); }

        private void HandleGoopDefinitions(byte[] packet)
        {
            if (!GoopDefinitionCatalog.AcceptTable(this, goopState, packet, ProtocolRevision)) return;
            // E6 修复（2026-09-19）：表就绪后若"分片已挂载、但 Begin 从未被接受"（`clientGoopBaselineId == 0`），
            // 说明此前每一次基线传输的 Begin 都被**缺表检查**挡掉了（`HandleGoopBaselineBegin` 的
            // `goopDefinitions.Count == 0` 分支只请求"表/重放"，不会让主机再发一次 Begin）。
            // 实测（弱网 80/20/3，`r1-20260920-020751-385`）B 端 `brej4`、`bwhole5`（已有 5 块收齐）、
            // 日志里**没有任何 `announced:` 行**（Begin 从未被接受）⇒ 组装永远不进入验证/安装（`installs=0`），
            // 用例以 `baseline install matches the host's native cells [deadline expired]` 收场。
            // 这里在表就绪的**同一刻**把"要真实格子"的意图打开（受既有 `GoopBaselineWantAllowed` 限流，
            // 不会造成 P0-1 的快照风暴），让主机重发 Begin + 分片后能真正组装。
            if (clientGoopBaselineId == 0 && clientGoopBaselineParts.Count > 0)
            {
                goopState.ArmKeepingThrottle();
                RequestGoopReplay("baseline-begin-missing");
            }
        }

        private void TickGoopDefinitions()
        {
            if (!sessionStarted) return;
            GoopDefinitionCatalog.TickCatalog(goopState, GoopDefinitionCache, GoopNamedDefinitionCache,
                ref goopDefinitionCatalogLoaded, ref goopDefinitionCatalogScene,
                ref goopDefinitionCatalogRefreshPending, ref goopDefinitionCatalogRetryAt);
            if (hosting) GoopDefinitionCatalog.SendPending(this, goopState);
        }

        private static void GoopRecord(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, float ax, float ay, float bx, float by, float cx, int sourceCause,
            bool suppressSplashes)
        {
            if (!GoopWire.IsGeometryValid(op, ax, ay, bx, by, cx)) return;
            GoopDefinition def = manager.goopDefinition;
            if (def == null) return;
            ushort index = plugin.GoopDefinitionIndexFor(def);
            if (index == 0xFFFF) { plugin.goopState.Capture.RecordDefinitionOverflow(); return; }
            plugin.goopState.goopStamps++;
            bool electric = op == GoopWire.OpElectrifyCircle || op == GoopWire.OpElectrifyLine;
            GoopOp record = plugin.goopState.Capture.TakePublication(electric);
            record.op = op;
            record.definitionIndex = index;
            record.opId = plugin.goopState.Capture.AllocateOpId();
            record.tick = plugin.goopHostTick;
            record.recordedAt = BraveTime.ScaledTimeSinceStartup;
            record.lifespanSeconds = IsGoopTransformKind(op)
                ? GoopTransformLifespanSeconds(op, def)
                : (op != GoopWire.OpRemoveCircle && def.usesLifespan
                    ? def.lifespan + def.fadePeriod : float.MaxValue);
            if (op <= GoopWire.OpRect && plugin.goopState.Capture.PrimitiveBurnRefresh)
                record.burnRefreshSeconds = GoopTransformLifespanSeconds(GoopWire.OpIgniteCell, def);
            if (sourceCause == 0) plugin.goopState.goopSourceCauseZeroCaptured++;
            record.sourceCauseId = GoopWire.EncodeSourceCause(sourceCause);
            // Preserve the host's native suppressSplashes argument for area replay.
            record.suppressSplashes = suppressSplashes;
            record.friendlySource = plugin.goopFriendlyAuthorDepth > 0;
            record.ax = ax; record.ay = ay; record.bx = bx; record.by = by; record.cx = cx;
            GoopAppend(plugin, manager, record);
            // The shape's rounded tick can be wrong on either side of fade.
            // Follow it with the observed cell outcomes: timed for a reset,
            // eternal for a faded neighbor. Both keep the shape's cause.
            if (op <= GoopWire.OpRect && plugin.goopState.goopPrimitiveBurnEvidence.Count != 0)
            {
                foreach (var outcome in plugin.goopState.goopPrimitiveBurnEvidence)
                    GoopRecordCell(plugin, manager, GoopWire.OpAddCell, outcome.cell.x, outcome.cell.y,
                        outcome.fraction, outcome.refreshed, sourceCause);
                plugin.goopState.goopPrimitiveBurnEvidence.Clear();
            }
        }

        // #254: the tail every published op shares.  Journaled the moment the id exists, not when its
        // datagram happens to go out: the live flush is paced across frames (see TickGoop), so an id
        // must already be replayable while the rest of its burst is still being sent - a peer that
        // asks inside that window is answered from the journal instead of a fresh snapshot.  Pruning
        // in runs keeps the List.RemoveAt(0) cost from being paid per captured op.  A per-cell op can
        // come from a static native entry with no manager (ForceClear), hence the null guard.
        private static void GoopAppend(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            GoopOp record)
        {
            record.references = 1;
            // Never evict an unsent head to admit a new op. The journal
            // cursor tracks live work; snapshot-only gaps belong to each peer.
            if (plugin.goopState.Capture.DeferredLiveFrom == 0)
            {
                if (plugin.goopState.goopBatch.Count < GoopLiveLimit)
                {
                    record.references++;
                    plugin.goopState.goopBatch.Add(record);
                }
                else plugin.goopState.Capture.DeferLive(record.opId);
            }
            plugin.goopState.goopJournal.Add(record);
            // A static force-clear can change any manager, including one whose
            // cells have already been sampled. Track it even outside a cut.
            if (manager == null && record.op == GoopWire.OpForceClearCell)
            {
                unchecked { plugin.goopState.goopGlobalClearWatermark++; }
            }
            else if (plugin.goopState.Capture.CutCollecting && manager != null)
                plugin.NoteGoopCutManagerMutation(manager);
            int effectiveJournalCap = plugin.goopCutStage != GoopCutStageIdle
                ? GoopJournalCapacity * 2 : GoopJournalCapacity;
            if (plugin.goopState.goopJournal.Count > effectiveJournalCap + GoopJournalPruneSlack)
            {
                int trim = plugin.goopState.goopJournal.Count - effectiveJournalCap;
                for (int i = 0; i < trim; i++) plugin.goopState.goopJournal[i].Release(plugin.goopState.goopFreeCells);
                plugin.goopState.goopJournal.RemoveRange(0, trim);
                plugin.goopState.Capture.RejectExpired(trim);
            }
            // Batch everything the same frame produced into one datagram.
            if (plugin.goopState.Capture.FlushAt < 0f) plugin.goopState.Capture.ScheduleFlush(Time.unscaledTime);
        }

        // Ignition and a subsequent native burning-oil refresh have independent timers.
        // Do not turn an ordinary AddCell into a finite terrain creation.
        // ForceClear comes from a static entry and applies before definition resolution.
        private static void GoopRecordCell(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, int x, int y, float fraction, bool burnRefresh = false, int? areaSource = null)
        {
            if (!GoopWire.CellCoordinateInRangeForKind(op, x)
                || !GoopWire.CellCoordinateInRangeForKind(op, y))
                return;
            ushort index = 0;
            if (manager != null)
            {
                GoopDefinition definition = manager.goopDefinition;
                if (definition == null) { plugin.goopState.goopCellNoDefinition++; return; }
                index = plugin.GoopDefinitionIndexFor(definition);
                if (index == 0xFFFF) { plugin.goopState.Capture.RecordDefinitionOverflow(); return; }
            }
            GoopOp record = plugin.goopState.goopFreeCells.Count == 0 ? new GoopOp() : plugin.goopState.goopFreeCells.Pop();
            record.burnRefreshSeconds = 0f;
            record.op = op;
            record.definitionIndex = index;
            record.opId = plugin.goopState.Capture.AllocateOpId();
            record.tick = plugin.goopHostTick;
            record.recordedAt = BraveTime.ScaledTimeSinceStartup;
            record.lifespanSeconds = op == GoopWire.OpIgniteCell && manager != null
                ? GoopTransformLifespanSeconds(op, manager.goopDefinition)
                : float.MaxValue;
            if (burnRefresh)
                record.burnRefreshSeconds = GoopTransformLifespanSeconds(GoopWire.OpIgniteCell, manager.goopDefinition);
            // A boundary follow-up must not overwrite the shape's source or splash twice.
            record.sourceCauseId = GoopWire.EncodeSourceCause(areaSource ?? GoopWire.SourceCauseNone);
            record.suppressSplashes = areaSource.HasValue;
            record.friendlySource = plugin.goopFriendlyAuthorDepth > 0;
            record.ax = x; record.ay = y; record.bx = fraction; record.by = 0f; record.cx = 0f;
            GoopAppend(plugin, manager, record);
            if (op == GoopWire.OpAddCell) plugin.goopState.goopCellPublishedAdd++;
            else if (op == GoopWire.OpRemoveCell) plugin.goopState.goopCellPublishedRemove++;
            else if (op == GoopWire.OpIgniteCell) plugin.goopState.goopCellPublishedIgnite++;
            else if (op == GoopWire.OpForceClearCell) plugin.goopState.goopCellPublishedForceClear++;
        }

        // Only a common receipt can trim retained ops. A gap BEFORE the
        // journal is different: it is snapshot-only for each uncovered peer,
        // not a reason to hold back the live suffix (even an Applied can be lost).
        private void PrepareGoopLiveBatch()
        {
            ulong common = ulong.MaxValue;
            ulong first = goopState.Capture.DeferredLiveFrom == 0 ? 0UL : goopState.goopJournal[0].opId;
            ulong lostThrough = first > goopState.Capture.DeferredLiveFrom ? first - 1UL : 0UL;
            goopState.Capture.ClearLiveDebt();
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot >= goopState.goopLiveCoverage.Length) continue;
                GoopLiveCoverage state = goopState.goopLiveCoverage[slot];
                state.Bind(peer, GoopTransferFloor);
                common = Math.Min(common, state.confirmed);
                if (lostThrough > state.confirmed) state.debtThrough = Math.Max(state.debtThrough, lostThrough);
                goopState.goopLiveCoverage[slot] = state;
                if (state.debtThrough == 0) continue;
                // Retry even on an otherwise quiet floor after refusal, expiry
                // or a cut which was pinned too early to cover the whole gap.
                goopState.Capture.NoteLiveDebt();
                if (goopNativeAdapterReady && goopCutStage == GoopCutStageIdle
                    && (!goopState.goopHostRequests[slot].hasBaseline || !goopState.goopHostRequests[slot].freshCut)
                    && Time.unscaledTime - goopBaselineServedAt >= GoopBaselineServedWindowSeconds
                    && CanOpenBaselineTransfers(peer))
                    NoteGoopHostRequest(peer, (ushort)GoopTransferFloor, (uint)Math.Min(state.confirmed, uint.MaxValue),
                        GoopWire.RequestWantBaseline, true, true, false, false);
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
            while (goopState.Capture.DeferredLiveFrom < goopState.nextGoopOpId && goopState.goopBatch.Count < GoopLiveLimit)
            {
                GoopOp record = goopState.goopJournal[(int)(goopState.Capture.DeferredLiveFrom - first)];
                record.references++;
                goopState.goopBatch.Add(record);
                goopState.Capture.AdvanceDeferredLive();
            }
            if (goopState.Capture.DeferredLiveFrom >= goopState.nextGoopOpId) goopState.Capture.ClearDeferredLive();
        }

        private int GoopLiveBudget(int pending)
        {
            if (pending <= GoopJournalCapacity / 4 || goopState.goopReplayJobActive
                || goopState.goopResendQueue.Count != 0) return GoopLiveDatagramsPerFrame;
            for (int i = 1; i < goopState.goopHostRequests.Length; i++)
                if (goopState.goopHostRequests[i].hasReplay)
                    return GoopLiveDatagramsPerFrame;
            return GoopLiveDatagramsPerFrame + 2;
        }

        // Ops keep capture order. The live and resend lanes together never
        // schedule more than four 14-record datagrams in a frame.
        private void TickGoop()
        {
            goopState.Capture.AdvanceSelfTest();
            // #256: flush the bounded request-log ring outside the receive pump.
            FlushGoopPendingLogLines();
            CheckGoopRepairResidual();
            MaybeRunGoopCellCaptureSelfTest();
            TickGoopDefinitions();
            if (goopState.pendingGoopOps.Count != 0) DrainReceivedGoopOps();
            TickGoopPostBurstConvergence();
            if (hosting && sessionStarted)
            {
                TickGoopWatermark();
                if (goopState.goopBatch.Count != 0 || goopState.Capture.DeferredLiveFrom != 0 || goopState.Capture.LiveDebtPending) PrepareGoopLiveBatch();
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
            if (hosting && sessionStarted)
            {
                // Plan 7.3 by construction: a burst bigger than the journal cannot be followed by
                // any receiver from the ops alone, and a receiver that silently resolves the gap is
                // not converged - it is missing real terrain.  Measured: one item's own line laid
                // 1000 cells in one flush against a 512-op journal, and peers ended up holding none
                // of them while asking nothing further.  The real cells are therefore offered
                // without waiting to be asked, throttled so a goop-heavy stretch cannot turn into a
                // baseline storm.
                int pendingOps = goopState.goopBatch.Count - goopState.Capture.BatchSent;
                if (pendingOps > GoopJournalCapacity
                    && Time.unscaledTime - goopState.Capture.BaselineProactiveAt >= GoopBaselineProactiveSeconds)
                {
                    goopState.Capture.OfferBaseline(Time.unscaledTime);
                    LogBoth("Goop backlog of " + pendingOps + " ops exceeds the journal ("
                        + GoopJournalCapacity + "): offering the real cells to every peer");
                    QueueGoopProactiveCutOffer();
                }
                // Round 3: paced.  A floor-start burst used to go out as 10-70 datagrams inside one
                // frame; the receivers are still loading their floor then, their receive pump is past
                // its soft deadline and its bounded backlog is full, and the overflow path DROPS what
                // arrives next - measured on the boss floor (run 20260921-010842-859) as three clients
                // missing the same ids at the same moment (`gap570`, `gl17`, `applied` frozen while
                // `recv` grew by 13k) and differing from the host by the same 192 cells afterwards.
                int datagrams = 0;
                int budget = GoopLiveBudget(pendingOps);
                while (goopState.Capture.BatchSent < goopState.goopBatch.Count && datagrams < budget)
                {
                    int count = Math.Min(GoopWire.MaxOpsPerMessage, goopState.goopBatch.Count - goopState.Capture.BatchSent);
                    goopState.Capture.AdvanceSequence();
                    // Broadcast wraps the inner packet synchronously. Replay
                    // packets may outlive this call and never use this cache.
                    bool needsCut;
                    byte[] packet = BuildGoopOps(goopState.goopBatch, goopState.Capture.BatchSent, count, goopState.Capture.Sequence, false,
                        out needsCut, null, goopState.goopLiveBuffers);
                    if (packet != null) BroadcastWorldPacket(packet);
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
            else if (goopState.Capture.BatchSent >= GoopJournalCapacity && goopState.Capture.BatchSent >= goopState.goopBatch.Count / 2)
            {
                goopState.goopBatch.RemoveRange(0, goopState.Capture.BatchSent);
                goopState.Capture.RestartBatch();
                goopState.Capture.ScheduleFlush(Time.unscaledTime);
            }
        }

        private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay)
        {
            bool needsCut;
            return BuildGoopOps(ops, start, count, sequence, replay, out needsCut);
        }

        private byte[] BuildGoopOps(List<GoopOp> ops, int start, int count, uint sequence, bool replay,
            out bool needsCut, Peer requester = null, byte[][] liveBuffers = null)
        {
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
                if (remaining <= (replay ? 0u : GoopMinimumLiveTicks) && op.MayHaveChargeTail)
                {
                    needsCut = true;
                    if (!replay || requester != null) QueueGoopChargeRepair(op, requester);
                    continue;
                }
                // A live packet can be consumed before Unity starts the seed.
                // Remember its recipients now, but only repair a genuinely late
                // start. An ordinary yield after the first advance is not a start.
                if (op.pendingFloodStarts != 0 && remaining != GoopWire.EternalRemainingTicks
                    && (!replay || requester != null))
                    QueueGoopChargeRepair(op, requester, provisional: true);
                // The validator reserves zero for replay. Live transforms with less than
                // one complete tick left (RemainingTicks rounds up) use the same spent
                // marker as expired ones; the receiver must not restart the native timer.
                entry.remainingTicks = replay ? remaining : Math.Max(GoopMinimumLiveTicks, remaining);
                // Eternal oil has no terrain clock. Use its otherwise eternal remainder
                // for the refreshed burn. Keep one tick even on replay: zero settles the
                // whole shape and would discard any unlit oil the same add created.
                if (op.burnRefreshSeconds > 0f)
                    entry.remainingTicks = Math.Max(GoopMinimumLiveTicks, RemainingTicks(op.recordedAt, op.burnRefreshSeconds));
                wire.Add(entry);
            }
            return wire.Count == 0 ? null : GoopWire.BuildOps(wire, sequence, goopHostTick, replay, ProtocolRevision, liveBuffers);
        }

        // Remaining lifetime as the receiver will need it: a replay must hand over
        // the *real* remainder in scaled game time (matching DeadlyDeadlyGoopManager.LateUpdate,
        // which decrements remainingLifespan by BraveTime.DeltaTime and skips paused/timeScale<=0 frames).
        private uint RemainingTicks(float recordedAt, float lifespanSeconds)
        {
            if (GoopReplayTimingRules.IsEternal(lifespanSeconds)) return GoopWire.EternalRemainingTicks;
            return GoopReplayTimingRules.FiniteRemainingTicks(recordedAt, lifespanSeconds,
                BraveTime.ScaledTimeSinceStartup);
        }
    }
}
