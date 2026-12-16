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
        private struct GoopHostRequestWork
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
            if (hostFloorCounter <= 0 || sessionEpoch == 0 || Time.unscaledTime < goopWatermarkAt) return;
            goopWatermarkAt = Time.unscaledTime + 1f;
            if (goopWatermarkPacket == null)
                goopWatermarkPacket = GoopWire.BuildRequest((ushort)hostFloorCounter, 0,
                    GoopWire.RequestWantReplay, ProtocolRevision);
            // Operation ids span floors, but old-floor gaps cannot be replayed
            // here. An empty journal means this floor has no published ops.
            ulong head = goopJournal.Count == 0 ? 0UL : nextGoopOpId - 1UL;
            GoopWire.WriteUInt32(goopWatermarkPacket, 8, (uint)Math.Min(head, uint.MaxValue));
            BroadcastWorldPacket(goopWatermarkPacket);
        }

        private void HandleGoopWatermark(byte[] packet)
        {
            byte want;
            uint published;
            ushort floor;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out published, out want, out error)
                || want != GoopWire.RequestWantReplay || floor != myFloor || published < goopWatermarkThrough)
                return;
            goopWatermarkThrough = published;
            if (clientGoopBaselineId != 0 || goopSnapshotRequired) return;
            if (GoopCut() < published)
            {
                // Allow queued or reordered live packets a short head start.
                // Later announcements never postpone an outstanding repair.
                if (!goopBaselineTailPending && !goopRepairPending && goopUnresolvedOpIds.Count == 0)
                    goopRepairNextAt = Math.Max(goopRepairNextAt, Time.unscaledTime + 0.25f);
                goopBaselineTailPending = true;
            }
            else if (published == 0 || !goopTransformBaselineCut.HasValue || published >= goopTransformBaselineCut.Value)
                goopBaselineTailPending = false;
        }

        // D2 (#253): record one "the table is really missing" episode.  The 2s debounce keeps a
        // single lost table from being counted once per refused op; the bit itself is cleared as
        // soon as a request carries it (GoopDefinitionWant), so the host answers at most once.
        private void NoteGoopDefinitionNeed()
        {
            float now = Time.unscaledTime;
            if (!goopDefinitionTableNeed || now - goopDefinitionNeedAt > 2f)
                goopDefinitionNeedEpisodes++;
            goopDefinitionTableNeed = true;
            goopDefinitionNeedAt = now;
        }

        // D2 (#253): the Definitions want bit, consumed on use.  The request itself is unchanged
        // (14 bytes, offset 13 still 0), so the revision stays whatever the GO base carries.
        private byte GoopDefinitionWant()
        {
            if (!goopDefinitionTableNeed) return 0;
            goopDefinitionTableNeed = false;
            goopDefinitionAsks++;
            return GoopWire.RequestWantDefinitions;
        }

        private void TickGoopRequest()
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            if (currentFloorDescriptor == null || clientLoadingFloor != null
                || pendingStartSeen || followLoadTimer >= 0f) return;
            if (myFloor <= 0 || myFloor == goopRequestedFloor) return;
            goopRequestedFloor = myFloor;
            // Replay + the negotiated table: a client that loads the floor after the host's
            // one-shot table send has no way to resolve any op - but only an end that has
            // evidence it lacks the table asks for it (:dr <= :drs <= :dmn).
            if (goopDefinitions.Count == 0) NoteGoopDefinitionNeed();
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant());
            if (goopBaselineRequested && GoopBaselineWantAllowed(Time.unscaledTime)) want |= GoopWire.RequestWantBaseline;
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
                goopRepairBaselineAckWhileBusy++;
                return false;
            }
            if (now - goopBaselineRequestedAt < GoopBaselineRepeatSeconds)
            {
                goopBaselineRequestsSuppressed++;
                return false;
            }
            goopBaselineRequestedAt = now;
            return true;
        }

        // Used by the receiver itself and by the in-case baseline check: keep asking
        // for the snapshot through the bounded repair loop until it is installed.
        private void RequestGoopBaseline(string reason)
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            // P0-1: a fresh escalation should ask promptly, so the throttle is armed
            // to "long ago" whenever the baseline want transitions from off to on.
            if (!goopBaselineRequested) goopBaselineRequestedAt = -1000f;
            goopBaselineRequested = true;
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            RequestGoopReplay(reason);
        }

        // The inverse of NoteGoopUnresolved for an id the host has settled: the terrain it described
        // does not exist on the host any more, so this receiver is not missing anything by not having
        // it, and the cut can move past it.
        private void SettleGoopOp(ulong opId)
        {
            if (!goopUnresolvedAsks.Remove(opId)) return;
            goopUnresolvedOpIds.Remove(opId);
            goopExpiredReplaySettled++;
            // A settle is new information: the host has just said this id needs no delivery, so the
            // covered prefix can move and the next request can ask for a cut the journal now covers.
            // D1: the settle is progress, so the no-progress counter restarts; only when something is
            // still missing is there anything to ask for (otherwise the snapshot want goes with it).
            if (goopUnresolvedOpIds.Count > 0)
            {
                goopRepairNoProgress = 0;
                goopRepairPending = true;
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
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            // Settling an unrelated op gap cannot supply the missing baseline End.
            if (clientGoopBaselineId != 0 && goopBaselineRequested) return;
            goopRepairPending = goopSnapshotRequired;
            goopBaselineRequested = goopSnapshotRequired;
        }

        private void PublishGoopBaselineCut(ulong opCut)
        {
            ResetGoopFloods(); // pre-install writes must never reach the restored terrain
            goopTransformBaselineCut = opCut;
            goopCellBurns.Clear();
            if (goopRestoredBurnId == clientGoopBaselineId)
            {
                foreach (var pair in goopRestoredBurns)
                {
                    GoopTransformTiming.Burn burn = pair.Value;
                    burn.burnOpId = opCut;
                    goopCellBurns[pair.Key] = burn;
                }
            }
            goopRestoredBurns.Clear();
            goopTransformOwners.Clear();
            goopCellCreations.Clear();
            for (int remaining = pendingGoopOps.Count; remaining > 0; remaining--)
            {
                PendingGoopOp pending = pendingGoopOps.Dequeue();
                if (pending.op.opId > opCut) pendingGoopOps.Enqueue(pending);
            }
            // Installation replaces terrain, so pre-cut operations must never replay it.
            // Post-cut traffic is requested afresh after the install barrier releases.
            appliedGoopOpPrefix = opCut;
            goopCutApplied = opCut;
            goopNextExpectedOpId = opCut + 1UL;
            appliedGoopOpIds.Clear();
            appliedGoopOpOrder.Clear();
            goopUnresolvedOpIds.Clear();
            goopUnresolvedAsks.Clear();
            goopSnapshotRequired = false;
            goopBaselineRequested = false;
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            goopWatermarkThrough = 0;
            goopBaselineTailPending = true;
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
            if (!stamped && opId <= goopCutApplied) return;
            // The ask ledger already indexes every tracked hole. Check duplicates
            // before capacity, including repeated refusals while the window is full.
            if (!goopUnresolvedAsks.ContainsKey(opId))
            {
                if (goopUnresolvedOpIds.Count >= GoopUnresolvedCapacity)
                {
                    goopUnresolvedDropped++;
                    // Several small gaps or a dependent op after exactly 512
                    // holes can overflow without tripping the single-gap gate.
                    if (!goopSnapshotRequired)
                    {
                        goopSnapshotRequired = true;
                        RequestGoopBaseline("unresolved-capacity");
                    }
                    return;
                }
                goopUnresolvedOpIds.Add(opId);
                goopUnresolvedAsks.Add(opId, 0);
            }
            goopRepairPending = true;
            if (string.IsNullOrEmpty(goopRepairReason)) goopRepairReason = "new-gap";
        }

        private ulong MinGoopUnresolved()
        {
            ulong lowest = ulong.MaxValue;
            for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
                if (goopUnresolvedOpIds[i] < lowest) lowest = goopUnresolvedOpIds[i];
            return lowest;
        }

        private void RequestGoopReplay(string reason)
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            goopRepairPending = true;
            if (string.IsNullOrEmpty(goopRepairReason)) goopRepairReason = reason;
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
            if (!goopRepairResidualPending) return;
            if (!sessionStarted || myFloor <= 0) { goopRepairResidualPending = false; return; }
            if (myFloor == goopRepairResidualFloor) return;
            goopRepairResidualPending = false;
            goopRepairResidualFloorEnds++;
            LogBoth("Goop repair residual at floor end: unresolved=" + goopRepairResidualUnresolved
                + " cut=" + goopRepairResidualCut + " expected=" + goopRepairResidualExpected
                + " floor=" + goopRepairResidualFloor + " epoch=" + goopRepairResidualEpoch
                + " wire=" + goopRepairResidualWire.ToString("X8"));
        }

        private void TickGoopRepair()
        {
            if (!IsClient || !sessionStarted || sessionEpoch == 0) return;
            // P0-2: re-pull a baseline that was announced but never completed.
            TickGoopBaselineWatchdog();
            // D2: a rejected Begin/chunk is evidence the op stream cannot be followed from the
            // journal (the same reason the unknown-definition branch asks), so it re-arms the
            // table ask; the 2s debounce keeps one rejected baseline from counting as many.
            if (goopBaselineShapeRejects != goopDefinitionShapeSeen)
            {
                goopDefinitionShapeSeen = goopBaselineShapeRejects;
                NoteGoopDefinitionNeed();
            }
            // Ops deferred because this end was still loading the level are the *only* thing that can
            // pin the cut at that moment (`:gl`), and every frame spent waiting is a frame in which
            // the host's journal may trim past them.  The moment the floor is live, ask again instead
            // of waiting for the 0.5 s cadence or for the stall detector to escalate.
            if (goopDeferredPrompt && !(GameManager.Instance != null && GameManager.Instance.IsLoadingLevel))
            {
                goopDeferredPrompt = false;
                goopRepairPending = true;
                goopRepairNoProgress = 0;
                goopRepairNextAt = 0f;
            }
            // A trigger can overtake its live packet. Re-check the observed
            // watermark after draining instead of requesting a redundant replay.
            if (goopBaselineTailPending && goopWatermarkThrough != 0 && GoopCut() >= goopWatermarkThrough
                && (!goopTransformBaselineCut.HasValue || goopWatermarkThrough >= goopTransformBaselineCut.Value))
                goopBaselineTailPending = false;
            if (!goopRepairPending && !goopBaselineTailPending && goopUnresolvedOpIds.Count == 0) return;
            if (myFloor <= 0) return;
            float now = Time.unscaledTime;
            if (now < goopRepairNextAt) return;
            bool busy = clientGoopBaselineId != 0 && clientGoopBaselinePhase != GoopBaselinePhaseIdle;
            // S1 (D1): while a snapshot is in flight, or the gap-capacity flag raised one, a replay
            // cannot apply - every op would be refused by the snapshot gate above.  Only the
            // baseline channel is asked, and only within its 1.5s window, so one episode cannot
            // turn into a request storm. An unconfirmed host transfer can coalesce
            // every ask for 30s. A sent request is not evidence of a replacement.
            if (busy || goopSnapshotRequired)
            {
                goopRepairPending = true;
                goopRepairNextAt = now + GoopReplayRequestSeconds;
                if (goopRepairSnapshotWait >= GoopRepairSnapshotWaitCap)
                {
                    goopRepairSnapshotWait = 0;
                    goopRepairNoProgress = 0;
                    if (goopSnapshotRequired) goopBaselineRequested = true;
                    return;
                }
                if (!goopBaselineRequested) return;
                goopRepairSnapshotWait++;
                if (!GoopBaselineWantAllowed(now))
                {
                    goopRepairWaits++;
                    return;
                }
                goopReplayRequests++;
                byte wantBusy = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant());
                SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, GoopCut(), wantBusy, ProtocolRevision), manualPeer);
                return;
            }
            // S0 (D1): the replay path.  Progress is measured on (lowest unresolved id, cut,
            // expected id, hole count): unchanged across GoopRepairNoProgressLimit attempts means
            // replaying cannot help, and the host's real cells are the only answer left.
            ulong lowest = MinGoopUnresolved();
            uint cut = GoopCut();
            bool changed = lowest != goopRepairSigLowest || cut != goopRepairSigCut
                || goopNextExpectedOpId != goopRepairSigExpected
                || goopUnresolvedOpIds.Count != goopRepairSigCount;
            if (changed)
            {
                goopRepairSigLowest = lowest;
                goopRepairSigCut = cut;
                goopRepairSigExpected = goopNextExpectedOpId;
                goopRepairSigCount = goopUnresolvedOpIds.Count;
                goopRepairNoProgress = 0;
            }
            else if (!goopBaselineTailPending || goopUnresolvedOpIds.Count != 0) goopRepairNoProgress++;
            int capped = 0;
            for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
            {
                byte asked;
                if (goopUnresolvedAsks.TryGetValue(goopUnresolvedOpIds[i], out asked)
                    && asked >= GoopRepairAskPerIdCap) capped++;
            }
            goopRepairAskCapped = capped;
            if (goopUnresolvedOpIds.Count > 0 && cut == goopRepairLastCut) goopRepairStalls++;
            else
            {
                goopRepairStalls = 0;
                goopRepairStallLogged = false;
                goopRepairWaitLogged = false;
            }
            goopRepairLastCut = cut;
            bool escalate = goopRepairNoProgress >= GoopRepairNoProgressLimit
                || (goopUnresolvedOpIds.Count > 0 && capped >= goopUnresolvedOpIds.Count)
                || goopRepairStalls >= GoopRepairStallLimit;
            if (escalate)
            {
                bool stallEvent = goopRepairStalls >= GoopRepairStallLimit;
                goopBaselineRequested = true;
                goopRepairEscalations++;
                goopRepairSnapshotWait = 0;
                if (stallEvent)
                {
                    goopRepairStallEvents++;
                    goopRepairStallAt = now;
                    if (!goopRepairStallLogged)
                    {
                        goopRepairStallLogged = true;
                        LogBoth("Goop replay stalled at cut=" + cut + " for " + goopRepairStalls
                            + " attempts (unresolved=" + goopUnresolvedOpIds.Count
                            + " expected=" + goopNextExpectedOpId
                            + "): asking for the host's real cells instead");
                    }
                }
                goopRepairPending = true;
                goopRepairNextAt = now;      // same tick: the baseline-only request goes out here
                if (GoopBaselineWantAllowed(now))
                {
                    byte wantEscalated = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant());
                    goopReplayRequests++;
                    SendWorldPacket(GoopWire.BuildRequest((ushort)myFloor, cut, wantEscalated, ProtocolRevision), manualPeer);
                    // C10: the escalation ask is the evidence a stall line is paired with; the normal
                    // replay path has its own line but this branch used to send silently.
                    goopRepairWaitLogged = false;
                    LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + goopNextExpectedOpId
                        + " unresolved=" + goopUnresolvedOpIds.Count + " want=" + wantEscalated
                        + " stall=" + (stallEvent ? 1 : 0));
                    if (stallEvent)
                    {
                        long stallMs = (long)((now - goopRepairStallAt) * 1000f);
                        if (stallMs > goopRepairStallToAskMaxMs) goopRepairStallToAskMaxMs = stallMs;
                    }
                }
                else
                {
                    goopRepairWaits++;
                    if (!goopRepairWaitLogged)
                    {
                        goopRepairWaitLogged = true;
                        LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + goopNextExpectedOpId
                            + " unresolved=" + goopUnresolvedOpIds.Count + " wait=1 stall=" + (stallEvent ? 1 : 0));
                    }
                }
                return;
            }
            // Replay: ask for every hole (the host answers with the ids above the cut), counting the
            // per-id asks so one id cannot be asked for more than GoopRepairAskPerIdCap times.
            goopRepairNextAt = now + GoopReplayRequestSeconds;
            goopReplayRequests++;
            long maxAsk = 0;
            for (int i = 0; i < goopUnresolvedOpIds.Count; i++)
            {
                ulong id = goopUnresolvedOpIds[i];
                byte asked;
                goopUnresolvedAsks.TryGetValue(id, out asked);
                if (asked < GoopRepairAskPerIdCap) { asked++; goopUnresolvedAsks[id] = asked; }
                if (asked > maxAsk) maxAsk = asked;
            }
            if (maxAsk > goopRepairAskMax) goopRepairAskMax = maxAsk;
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant());
            // A receiver whose cut is older than the journal, or one told to start
            // from the host's real cells, asks for the baseline instead of a replay
            // it can no longer follow (plan 7.3).  P0-1: the baseline want bit is
            // rate-limited so a stall cannot turn the host into a snapshot pump.
            if (goopBaselineRequested && GoopBaselineWantAllowed(now)) want |= GoopWire.RequestWantBaseline;
            SendResult result = TrySendWorldPacketToPeer(
                GoopWire.BuildRequest((ushort)myFloor, GoopCut(), want, ProtocolRevision), manualPeer);
            // A baseline-tail request has no holes to wake it again after local backpressure.
            goopRepairPending = result != SendResult.Sent && result != SendResult.BufferConsumed;
            if (goopRepairPending && (want & GoopWire.RequestWantDefinitions) != 0)
            {
                goopDefinitionTableNeed = true;
                if (goopDefinitionAsks > 0) goopDefinitionAsks--;
            }
            // Local acceptance is not coverage. Wait for the next host head;
            // a mixed-version host without announcements gets a slow re-poll.
            if (!goopRepairPending && goopBaselineTailPending && goopUnresolvedOpIds.Count == 0
                && GoopCut() >= goopWatermarkThrough)
                goopRepairNextAt = now + GoopBaselineRepeatSeconds;
            if (goopReplayRequests <= 3 || goopReplayRequests % 10 == 0)
                LogBoth("Goop repair " + goopReplayRequests + " (" + goopRepairReason + "): cut=" + GoopCut()
                    + " expected=" + goopNextExpectedOpId + " unresolved=" + goopUnresolvedOpIds.Count
                    + " gaps=" + goopGapDetected);
            if (!goopRepairPending && goopUnresolvedOpIds.Count == 0) goopRepairReason = "";
        }

        // The covered range is the contiguous prefix, not the newest id: after a
        // refusal the op above it applied fine, but the receiver still needs the
        // refused one, and the host never replays at or below the cut.
        private uint GoopCut()
        {
            // A dropped hole is not in the list. Until the host replaces the
            // terrain, only the proved prefix can be advertised as covered.
            if (goopSnapshotRequired) return (uint)Math.Min(appliedGoopOpPrefix, uint.MaxValue);
            ulong newest = goopCutApplied;
            if (goopUnresolvedOpIds.Count > 0)
            {
                ulong lowest = MinGoopUnresolved();
                newest = lowest > 0 ? lowest - 1UL : 0UL;
            }
            return newest > uint.MaxValue ? uint.MaxValue : (uint)newest;
        }
    }
}
