using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- request ------------------------------------------------------
        // ---- #256 host request outbox -------------------------------------------------
        // The receive handler only parses, applies the arrival-time gates and records work here.
        // TickGoopBaselineCut owns the snapshot cut, TickGoopDefinitions owns the cached table
        // broadcast and TickGoopResend owns the replay datagram build, so the receive pump
        // is never held by a snapshot.
        internal struct GoopHostRequestWork
        {
            public Peer peer;
            public int slot;
            public Guid incarnation;
            public ushort floor;
            public uint cut;
            public byte want;
            public bool hasBaseline;
            public bool freshCut;
            public bool hasReplay;
            public float firstAt;
            public float lastAt;
            public int arrivals;
        }

        private void TickGoopWatermark()
        {
            if (hostFloorCounter <= 0 || sessionEpoch == 0 || Time.unscaledTime < goopState.goopWatermarkAt) return;
            goopState.goopWatermarkAt = Time.unscaledTime + 1f;
            if (goopState.goopWatermarkPacket == null)
                goopState.goopWatermarkPacket = GoopWire.BuildRequest((ushort)hostFloorCounter, 0,
                    GoopWire.RequestWantReplay, ProtocolRevision);
            // Operation ids span floors, but old-floor gaps cannot be replayed
            // here. An empty journal means this floor has no published ops.
            ulong head = goopState.goopJournal.Count == 0 ? 0UL : goopState.nextGoopOpId - 1UL;
            GoopWire.WriteUInt32(goopState.goopWatermarkPacket, 8, (uint)Math.Min(head, uint.MaxValue));
            BroadcastWorldPacket(goopState.goopWatermarkPacket);
        }

        private void HandleGoopWatermark(byte[] packet)
        {
            byte want;
            uint published;
            ushort floor;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out published, out want, out error)
                || want != GoopWire.RequestWantReplay || floor != myFloor || published < goopState.goopWatermarkThrough)
                return;
            goopState.goopWatermarkThrough = published;
            if (clientGoopBaselineId != 0 || goopState.goopSnapshotRequired) return;
            if (GoopCut() < published)
            {
                // Allow queued or reordered live packets a short head start.
                // Later announcements never postpone an outstanding repair.
                if (!goopState.goopBaselineTailPending && !goopState.goopRepairPending && goopState.goopUnresolvedOpIds.Count == 0)
                    goopState.goopRepairNextAt = Math.Max(goopState.goopRepairNextAt, Time.unscaledTime + 0.25f);
                goopState.goopBaselineTailPending = true;
            }
            else if (published == 0 || !goopState.goopTransformBaselineCut.HasValue || published >= goopState.goopTransformBaselineCut.Value)
                goopState.goopBaselineTailPending = false;
        }

        // D2 (#253): record one "the table is really missing" episode.  The 2s debounce keeps a
        // single lost table from being counted once per refused op; the bit itself is cleared as
        // soon as a request carries it (GoopDefinitionWant), so the host answers at most once.
        private void NoteGoopDefinitionNeed()
        {
            float now = Time.unscaledTime;
            if (!goopState.goopDefinitionTableNeed || now - goopState.goopDefinitionNeedAt > 2f)
                goopState.goopDefinitionNeedEpisodes++;
            goopState.goopDefinitionTableNeed = true;
            goopState.goopDefinitionNeedAt = now;
        }

        // D2 (#253): the Definitions want bit, consumed on use.  The request itself is unchanged
        // (14 bytes, offset 13 still 0), so the revision stays whatever the GO base carries.
        private byte GoopDefinitionWant()
        {
            if (!goopState.goopDefinitionTableNeed) return 0;
            goopState.goopDefinitionTableNeed = false;
            goopState.goopDefinitionAsks++;
            return GoopWire.RequestWantDefinitions;
        }

        private void TickGoopRequest()
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            if (currentFloorDescriptor == null || clientLoadingFloor != null
                || pendingStartSeen || followLoadTimer >= 0f) return;
            if (myFloor <= 0 || myFloor == goopState.goopRequestedFloor) return;
            goopState.goopRequestedFloor = myFloor;
            // Replay + the negotiated table: a client that loads the floor after the host's
            // one-shot table send has no way to resolve any op - but only an end that has
            // evidence it lacks the table asks for it (:dr <= :drs <= :dmn).
            if (goopState.goopDefinitions.Count == 0) NoteGoopDefinitionNeed();
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant());
            if (goopState.goopBaselineRequested && GoopBaselineWantAllowed(Time.unscaledTime)) want |= GoopWire.RequestWantBaseline;
            SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision), manualPeer);
        }

        // P0-1: allow the baseline want bit at most once per GoopBaselineRepeatSeconds.
        // The throttle is armed by the first request and by every granted request, so
        // the receiver keeps its original prompt ask but cannot re-ask while the host
        // is still assembling/sending the answer.
        private bool GoopBaselineWantAllowed(float now)
        {
            // D3 (#253): a snapshot whose install is in progress IS the answer in flight; asking
            // for another one only makes the host cut again.  The suppression covers exactly
            // Installing/Committing (Committing is #252's new phase, matched by symbol - never by
            // a numeric phase value) and leaves AwaitingParts/AwaitingEnd free so the watchdog can
            // still re-ask on an assembly timeout.
            if (clientGoopBaselineId != 0
                && (clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                    || clientGoopBaselinePhase == GoopBaselinePhaseCommitting))
            {
                goopState.goopRepairBaselineAckWhileBusy++;
                return false;
            }
            if (now - goopState.goopBaselineRequestedAt < GoopBaselineRepeatSeconds)
            {
                goopState.goopBaselineRequestsSuppressed++;
                return false;
            }
            goopState.goopBaselineRequestedAt = now;
            return true;
        }

        // Used by the receiver itself and by the in-case baseline check: keep asking
        // for the snapshot through the bounded repair loop until it is installed.
        private void RequestGoopBaseline(string reason)
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            // P0-1: a fresh escalation should ask promptly, so the throttle is armed
            // to "long ago" whenever the baseline want transitions from off to on.
            if (!goopState.goopBaselineRequested) goopState.goopBaselineRequestedAt = -1000f;
            goopState.goopBaselineRequested = true;
            goopState.goopRepairNoProgress = 0;
            goopState.goopRepairSnapshotWait = 0;
            RequestGoopReplay(reason);
        }

        // The inverse of NoteGoopUnresolved for an id the host has settled: the terrain it described
        // does not exist on the host any more, so this receiver is not missing anything by not having
        // it, and the cut can move past it.
        private void SettleGoopOp(ulong opId)
        {
            if (!goopState.goopUnresolvedAsks.Remove(opId)) return;
            goopState.goopUnresolvedOpIds.Remove(opId);
            goopState.goopExpiredReplaySettled++;
            // A settle is new information: the host has just said this id needs no delivery, so the
            // covered prefix can move and the next request can ask for a cut the journal now covers.
            // D1: the settle is progress, so the no-progress counter restarts; only when something is
            // still missing is there anything to ask for (otherwise the snapshot want goes with it).
            if (goopState.goopUnresolvedOpIds.Count > 0)
            {
                goopState.goopRepairNoProgress = 0;
                goopState.goopRepairPending = true;
            }
            else GoopRepairSettled();
        }

        // The receiver's op stream is whole again: stop asking for bulk snapshots.  The want bit does not
        // clear itself (`RequestGoopBaseline` sets it; only a floor change or this reset clears it), so
        // one stalled repair kept every later request dragging a fresh snapshot with it: measured on the
        // boss floor as `bparts3062` on a client and ~34 snapshots of 26 chunks inside one fight, each
        // re-queueing 4077 cells and 90-odd datagrams.  That flood shares the link with the op replay
        // that is trying to close the same gap, so it starves the very channel it was meant to unblock.
        private void GoopRepairSettled()
        {
            goopState.goopRepairNoProgress = 0;
            goopState.goopRepairSnapshotWait = 0;
            // Settling an unrelated op gap cannot supply the missing baseline End.
            if (clientGoopBaselineId != 0 && goopState.goopBaselineRequested) return;
            goopState.goopRepairPending = goopState.goopSnapshotRequired;
            goopState.goopBaselineRequested = goopState.goopSnapshotRequired;
        }

        private void PublishGoopBaselineCut(ulong opCut)
        {
            ResetGoopFloods(); // pre-install writes must never reach the restored terrain
            goopState.goopTransformBaselineCut = opCut;
            goopState.goopCellBurns.Clear();
            if (goopState.goopRestoredBurnId == clientGoopBaselineId)
            {
                foreach (var pair in goopState.goopRestoredBurns)
                {
                    GoopTransformTiming.Burn burn = pair.Value;
                    burn.burnOpId = opCut;
                    goopState.goopCellBurns[pair.Key] = burn;
                }
            }
            goopState.goopRestoredBurns.Clear();
            goopState.goopTransformOwners.Clear();
            goopCellCreations.Clear();
            for (int remaining = goopState.pendingGoopOps.Count; remaining > 0; remaining--)
            {
                PendingGoopOp pending = goopState.pendingGoopOps.Dequeue();
                if (pending.op.opId > opCut) goopState.pendingGoopOps.Enqueue(pending);
            }
            // Installation replaces terrain, so pre-cut operations must never replay it.
            // Post-cut traffic is requested afresh after the install barrier releases.
            goopState.appliedGoopOpPrefix = opCut;
            goopState.goopCutApplied = opCut;
            goopState.goopNextExpectedOpId = opCut + 1UL;
            goopState.appliedGoopOpIds.Clear();
            goopState.appliedGoopOpOrder.Clear();
            goopState.goopUnresolvedOpIds.Clear();
            goopState.goopUnresolvedAsks.Clear();
            goopState.goopSnapshotRequired = false;
            goopState.goopBaselineRequested = false;
            goopState.goopRepairNoProgress = 0;
            goopState.goopRepairSnapshotWait = 0;
            goopState.goopWatermarkThrough = 0;
            goopState.goopBaselineTailPending = true;
            RequestGoopReplay("baseline-tail");
        }

        private void NoteGoopUnresolved(ulong opId, bool stamped)
        {
            // E6 实验记录（2026-09-19）：曾把这里的早退条件从 `opId <= goopCutApplied` 改成
            // `IsGoopOpApplied(opId)`，试图让"定义缺失时被拒、随后 cut 前移"的 op 继续参与重放。
            // 结果：**弱网下计数逐字不变**（`r1-20260920-014357-092` 与修前同签名），
            // 而**干净链路出现回归**——同用例 `r1-20260920-014924-129` 变成 `infra=INVALID`
            // （`coordinator T06-01/024-reset-clean: not all roles completed their predicate`），
            // 改动前 `r1-20260920-004239-633` 是 `infra=PASS product=PASS`。
            // ⇒ 对**被拒**的 op 仍用原判据（`goopCutApplied` 是"已应用的最大 id"）：被拒的 id 在旧实现里
            // 可能属于主机再也投不出的世代（每层重置 id + 两端各自清账），把这类 id 记成缺口会让
            // 收敛判据永远不满足——这正是当时那次回归的机理。id 空间改成整场会话单调（见 `ClearGoopState`）
            // 且 `IsGoopOpApplied` 变成按构造为真之后，被拒的 id 也一定可被投递，这条保守判据就只是保守，
            // 不再是正确性必需；要放开它，得先用 `T06-01/024-reset-clean` 当门。
            // 但**收包缺口**（`stamped`）是另一回事：它夹在两个本端已收到的 id 之间，主机必然盖过这个
            // 号，因此一定可被投递（日志重放，或日志裁掉后由 settle band/snapshot 收尾），记下来才是
            // 安全的——否则 `goopCutApplied` 已经越过它时会被静默丢弃，cut 直接跳过这个真实的洞，
            // 而 cut 是唯一能指名要 id 的通道（见 `GoopCut()`/`BuildRequest`）。已应用的 id 由**调用方**
            // 用 `IsGoopOpApplied` 过滤掉：把一个已应用的 id 记成缺口，等于让 cut 永远停在它下面
            // （它的重放只会被判重），那种洞谁也填不上。
            if (!stamped && opId <= goopState.goopCutApplied) return;
            // The ask ledger already indexes every tracked hole. Check duplicates
            // before capacity, including repeated refusals while the window is full.
            if (!goopState.goopUnresolvedAsks.ContainsKey(opId))
            {
                if (goopState.goopUnresolvedOpIds.Count >= GoopUnresolvedCapacity)
                {
                    goopState.goopUnresolvedDropped++;
                    // Several small gaps or a dependent op after exactly 512
                    // holes can overflow without tripping the single-gap gate.
                    if (!goopState.goopSnapshotRequired)
                    {
                        goopState.goopSnapshotRequired = true;
                        RequestGoopBaseline("unresolved-capacity");
                    }
                    return;
                }
                goopState.goopUnresolvedOpIds.Add(opId);
                goopState.goopUnresolvedAsks.Add(opId, 0);
            }
            goopState.goopRepairPending = true;
            if (string.IsNullOrEmpty(goopState.goopRepairReason)) goopState.goopRepairReason = "new-gap";
        }

        private ulong MinGoopUnresolved()
        {
            ulong lowest = ulong.MaxValue;
            for (int i = 0; i < goopState.goopUnresolvedOpIds.Count; i++)
                if (goopState.goopUnresolvedOpIds[i] < lowest) lowest = goopState.goopUnresolvedOpIds[i];
            return lowest;
        }

        private void RequestGoopReplay(string reason)
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            goopState.goopRepairPending = true;
            if (string.IsNullOrEmpty(goopState.goopRepairReason)) goopState.goopRepairReason = reason;
        }

        // Bounded repair: while the covered prefix is broken, ask for the table
        // and for everything above the cut.  Every answer keeps the original op
        // ids, so a repair that overlaps what already arrived is a no-op there.
        // N7: an integer token for the wire session (first four Guid bytes as 8 hex digits); the
        // diag and log lines carry integers only, never a variable-length string.
        private uint GoopResidualWireToken()
        {
            byte[] raw = wireSessionId.ToByteArray();
            return raw.Length >= 4 ? System.BitConverter.ToUInt32(raw, 0) : 0u;
        }

        // S7/§6.1: one fixed-length checkpoint per floor end so both ends can be aligned by
        // (floor, epoch) - the digest is the same one the periodic diag publishes.
        private void LogGoopConvergenceCheckpoint(string stage, int floor)
        {
            DescribeGoopCellDigest();
            LogBoth("Goop convergence checkpoint " + stage + " floor=" + floor + " epoch=" + sessionEpoch
                + " cells=" + goopDigestCells + "/" + goopDigestSum.ToString("X8")
                + " raw" + goopDigestRawCells + "/" + goopDigestRawSum.ToString("X8")
                + " managers=" + goopDigestManagers + " samples=" + goopDigestSampleCount);
        }

        // S8: the pending residual is settled on the next floor's first client tick, never counted
        // from the floor that produced it (a teardown is counted in ClearGoopState instead).
        private void CheckGoopRepairResidual()
        {
            if (!goopState.goopRepairResidualPending) return;
            if (!sessionStarted || myFloor <= 0) { goopState.goopRepairResidualPending = false; return; }
            if (myFloor == goopState.goopRepairResidualFloor) return;
            goopState.goopRepairResidualPending = false;
            goopState.goopRepairResidualFloorEnds++;
            LogBoth("Goop repair residual at floor end: unresolved=" + goopState.goopRepairResidualUnresolved
                + " cut=" + goopState.goopRepairResidualCut + " expected=" + goopState.goopRepairResidualExpected
                + " floor=" + goopState.goopRepairResidualFloor + " epoch=" + goopState.goopRepairResidualEpoch
                + " wire=" + goopState.goopRepairResidualWire.ToString("X8"));
        }

        private void TickGoopRepair()
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            // P0-2: re-pull a baseline that was announced but never completed.
            TickGoopBaselineWatchdog();
            // D2: a rejected Begin/chunk is evidence the op stream cannot be followed from the
            // journal (the same reason the unknown-definition branch asks), so it re-arms the
            // table ask; the 2s debounce keeps one rejected baseline from counting as many.
            if (goopBaselineShapeRejects != goopState.goopDefinitionShapeSeen)
            {
                goopState.goopDefinitionShapeSeen = goopBaselineShapeRejects;
                NoteGoopDefinitionNeed();
            }
            // Ops deferred because this end was still loading the level are the *only* thing that can
            // pin the cut at that moment (`:gl`), and every frame spent waiting is a frame in which
            // the host's journal may trim past them.  The moment the floor is live, ask again instead
            // of waiting for the 0.5 s cadence or for the stall detector to escalate.
            if (goopState.goopDeferredPrompt && !(GameManager.Instance != null && GameManager.Instance.IsLoadingLevel))
            {
                goopState.goopDeferredPrompt = false;
                goopState.goopRepairPending = true;
                goopState.goopRepairNoProgress = 0;
                goopState.goopRepairNextAt = 0f;
            }
            // A trigger can overtake its live packet. Re-check the observed
            // watermark after draining instead of requesting a redundant replay.
            if (goopState.goopBaselineTailPending && goopState.goopWatermarkThrough != 0 && GoopCut() >= goopState.goopWatermarkThrough
                && (!goopState.goopTransformBaselineCut.HasValue || goopState.goopWatermarkThrough >= goopState.goopTransformBaselineCut.Value))
                goopState.goopBaselineTailPending = false;
            if (!goopState.goopRepairPending && !goopState.goopBaselineTailPending && goopState.goopUnresolvedOpIds.Count == 0) return;
            if (myFloor <= 0) return;
            float now = Time.unscaledTime;
            if (now < goopState.goopRepairNextAt) return;
            bool busy = clientGoopBaselineId != 0 && clientGoopBaselinePhase != GoopBaselinePhaseIdle;
            // S1 (D1): while a snapshot is in flight, or the gap-capacity flag raised one, a replay
            // cannot apply - every op would be refused by the snapshot gate above.  Only the
            // baseline channel is asked, and only within its 1.5s window, so one episode cannot
            // turn into a request storm. An unconfirmed host transfer can coalesce
            // every ask for 30s. A sent request is not evidence of a replacement.
            if (busy || goopState.goopSnapshotRequired)
            {
                goopState.goopRepairPending = true;
                goopState.goopRepairNextAt = now + GoopReplayRequestSeconds;
                if (goopState.goopRepairSnapshotWait >= GoopRepairSnapshotWaitCap)
                {
                    goopState.goopRepairSnapshotWait = 0;
                    goopState.goopRepairNoProgress = 0;
                    if (goopState.goopSnapshotRequired) goopState.goopBaselineRequested = true;
                    return;
                }
                if (!goopState.goopBaselineRequested) return;
                goopState.goopRepairSnapshotWait++;
                if (!GoopBaselineWantAllowed(now))
                {
                    goopState.goopRepairWaits++;
                    return;
                }
                goopState.goopReplayRequests++;
                byte wantBusy = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant());
                SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, GoopCut(), wantBusy, ProtocolRevision), manualPeer);
                return;
            }
            // S0 (D1): the replay path.  Progress is measured on (lowest unresolved id, cut,
            // expected id, hole count): unchanged across GoopRepairNoProgressLimit attempts means
            // replaying cannot help, and the host's real cells are the only answer left.
            ulong lowest = MinGoopUnresolved();
            uint cut = GoopCut();
            bool changed = lowest != goopState.goopRepairSigLowest || cut != goopState.goopRepairSigCut
                || goopState.goopNextExpectedOpId != goopState.goopRepairSigExpected
                || goopState.goopUnresolvedOpIds.Count != goopState.goopRepairSigCount;
            if (changed)
            {
                goopState.goopRepairSigLowest = lowest;
                goopState.goopRepairSigCut = cut;
                goopState.goopRepairSigExpected = goopState.goopNextExpectedOpId;
                goopState.goopRepairSigCount = goopState.goopUnresolvedOpIds.Count;
                goopState.goopRepairNoProgress = 0;
            }
            else if (!goopState.goopBaselineTailPending || goopState.goopUnresolvedOpIds.Count != 0) goopState.goopRepairNoProgress++;
            int capped = 0;
            for (int i = 0; i < goopState.goopUnresolvedOpIds.Count; i++)
            {
                byte asked;
                if (goopState.goopUnresolvedAsks.TryGetValue(goopState.goopUnresolvedOpIds[i], out asked)
                    && asked >= GoopRepairAskPerIdCap) capped++;
            }
            goopState.goopRepairAskCapped = capped;
            if (goopState.goopUnresolvedOpIds.Count > 0 && cut == goopState.goopRepairLastCut) goopState.goopRepairStalls++;
            else
            {
                goopState.goopRepairStalls = 0;
                goopState.goopRepairStallLogged = false;
                goopState.goopRepairWaitLogged = false;
            }
            goopState.goopRepairLastCut = cut;
            bool escalate = goopState.goopRepairNoProgress >= GoopRepairNoProgressLimit
                || (goopState.goopUnresolvedOpIds.Count > 0 && capped >= goopState.goopUnresolvedOpIds.Count)
                || goopState.goopRepairStalls >= GoopRepairStallLimit;
            if (escalate)
            {
                bool stallEvent = goopState.goopRepairStalls >= GoopRepairStallLimit;
                goopState.goopBaselineRequested = true;
                goopState.goopRepairEscalations++;
                goopState.goopRepairSnapshotWait = 0;
                if (stallEvent)
                {
                    goopState.goopRepairStallEvents++;
                    goopState.goopRepairStallAt = now;
                    if (!goopState.goopRepairStallLogged)
                    {
                        goopState.goopRepairStallLogged = true;
                        LogBoth("Goop replay stalled at cut=" + cut + " for " + goopState.goopRepairStalls
                            + " attempts (unresolved=" + goopState.goopUnresolvedOpIds.Count
                            + " expected=" + goopState.goopNextExpectedOpId
                            + "): asking for the host's real cells instead");
                    }
                }
                goopState.goopRepairPending = true;
                goopState.goopRepairNextAt = now;      // same tick: the baseline-only request goes out here
                if (GoopBaselineWantAllowed(now))
                {
                    byte wantEscalated = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant());
                    goopState.goopReplayRequests++;
                    SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, cut, wantEscalated, ProtocolRevision), manualPeer);
                    // C10: the escalation ask is the evidence a stall line is paired with; the normal
                    // replay path has its own line but this branch used to send silently.
                    goopState.goopRepairWaitLogged = false;
                    LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + goopState.goopNextExpectedOpId
                        + " unresolved=" + goopState.goopUnresolvedOpIds.Count + " want=" + wantEscalated
                        + " stall=" + (stallEvent ? 1 : 0));
                    if (stallEvent)
                    {
                        long stallMs = (long)((now - goopState.goopRepairStallAt) * 1000f);
                        if (stallMs > goopState.goopRepairStallToAskMaxMs) goopState.goopRepairStallToAskMaxMs = stallMs;
                    }
                }
                else
                {
                    goopState.goopRepairWaits++;
                    if (!goopState.goopRepairWaitLogged)
                    {
                        goopState.goopRepairWaitLogged = true;
                        LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + goopState.goopNextExpectedOpId
                            + " unresolved=" + goopState.goopUnresolvedOpIds.Count + " wait=1 stall=" + (stallEvent ? 1 : 0));
                    }
                }
                return;
            }
            // Replay: ask for every hole (the host answers with the ids above the cut), counting the
            // per-id asks so one id cannot be asked for more than GoopRepairAskPerIdCap times.
            goopState.goopRepairNextAt = now + GoopReplayRequestSeconds;
            goopState.goopReplayRequests++;
            long maxAsk = 0;
            for (int i = 0; i < goopState.goopUnresolvedOpIds.Count; i++)
            {
                ulong id = goopState.goopUnresolvedOpIds[i];
                byte asked;
                goopState.goopUnresolvedAsks.TryGetValue(id, out asked);
                if (asked < GoopRepairAskPerIdCap) { asked++; goopState.goopUnresolvedAsks[id] = asked; }
                if (asked > maxAsk) maxAsk = asked;
            }
            if (maxAsk > goopState.goopRepairAskMax) goopState.goopRepairAskMax = maxAsk;
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant());
            // A receiver whose cut is older than the journal, or one told to start
            // from the host's real cells, asks for the baseline instead of a replay
            // it can no longer follow (plan 7.3).  P0-1: the baseline want bit is
            // rate-limited so a stall cannot turn the host into a snapshot pump.
            if (goopState.goopBaselineRequested && GoopBaselineWantAllowed(now)) want |= GoopWire.RequestWantBaseline;
            SendResult result = TrySendWorldPacketToPeer(
                GoopWire.BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision), manualPeer);
            // A baseline-tail request has no holes to wake it again after local backpressure.
            goopState.goopRepairPending = result != SendResult.Sent && result != SendResult.BufferConsumed;
            if (goopState.goopRepairPending && (want & GoopWire.RequestWantDefinitions) != 0)
            {
                goopState.goopDefinitionTableNeed = true;
                if (goopState.goopDefinitionAsks > 0) goopState.goopDefinitionAsks--;
            }
            // Local acceptance is not coverage. Wait for the next host head;
            // a mixed-version host without announcements gets a slow re-poll.
            if (!goopState.goopRepairPending && goopState.goopBaselineTailPending && goopState.goopUnresolvedOpIds.Count == 0
                && GoopCut() >= goopState.goopWatermarkThrough)
                goopState.goopRepairNextAt = now + GoopBaselineRepeatSeconds;
            if (goopState.goopReplayRequests <= 3 || goopState.goopReplayRequests % 10 == 0)
                LogBoth("Goop repair " + goopState.goopReplayRequests + " (" + goopState.goopRepairReason + "): cut=" + GoopCut()
                    + " expected=" + goopState.goopNextExpectedOpId + " unresolved=" + goopState.goopUnresolvedOpIds.Count
                    + " gaps=" + goopState.goopGapDetected);
            if (!goopState.goopRepairPending && goopState.goopUnresolvedOpIds.Count == 0) goopState.goopRepairReason = "";
        }

        // The covered range is the contiguous prefix, not the newest id: after a
        // refusal the op above it applied fine, but the receiver still needs the
        // refused one, and the host never replays at or below the cut.
        private uint GoopCut()
        {
            // A dropped hole is not in the list. Until the host replaces the
            // terrain, only the proved prefix can be advertised as covered.
            if (goopState.goopSnapshotRequired) return (uint)Math.Min(goopState.appliedGoopOpPrefix, uint.MaxValue);
            ulong newest = goopState.goopCutApplied;
            if (goopState.goopUnresolvedOpIds.Count > 0)
            {
                ulong lowest = MinGoopUnresolved();
                newest = lowest > 0 ? lowest - 1UL : 0UL;
            }
            return newest > uint.MaxValue ? uint.MaxValue : (uint)newest;
        }
    }
}
