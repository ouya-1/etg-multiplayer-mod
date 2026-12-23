using System;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.GoopRecoveryPort;

namespace EtgMultiplayer
{
    internal static class GoopRecoveryFlow
    {
        internal static void TickGoopWatermark(Port port)
        {
            if (port.hostFloorCounter <= 0 || port.sessionEpoch == 0) return;
            port.BroadcastWatermark(port.Now);
        }

        internal static void HandleGoopWatermark(Port port, byte[] packet)
        {
            byte want;
            uint published;
            ushort floor;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, Port.ProtocolRevision, out floor, out published, out want, out error)
                || want != GoopWire.RequestWantReplay || floor != port.myFloor || !port.State.Repair.AcceptWatermark(published))
                return;
            if (port.clientGoopBaselineId != 0 || port.State.Capture.SnapshotRequired) return;
            port.State.Repair.CheckTail(GoopCut(port), port.State.goopUnresolvedOpIds.Count, port.Now);
        }

        // D2 (#253): record one "the table is really missing" episode.  The 2s debounce keeps a
        // single lost table from being counted once per refused op; the bit itself is cleared as
        // soon as a request carries it (GoopDefinitionWant), so the host answers at most once.
        internal static void NoteGoopDefinitionNeed(Port port)
        {
            float now = port.Now;
            if (port.State.Repair.NoteDefinitionNeed(port.State.Capture.DefinitionTableNeed, now))
                port.State.goopDefinitionNeedEpisodes++;
            port.State.Capture.RequireDefinitions();
        }

        // D2 (#253): the Definitions want bit, consumed on use.  The request itself is unchanged
        // (14 bytes, offset 13 still 0), so the revision stays whatever the GO base carries.
        internal static byte GoopDefinitionWant(Port port)
        {
            if (!port.State.Capture.DefinitionTableNeed) return 0;
            port.State.Capture.ClearDefinitionNeed();
            port.State.goopDefinitionAsks++;
            return GoopWire.RequestWantDefinitions;
        }

        internal static void TickGoopRequest(Port port)
        {
            if (!port.IsClient || !port.sessionStarted || port.sessionEpoch == 0) return;
            if (port.BlockedFloor) return;
            if (!port.State.Repair.TryBeginFloorRequest(port.myFloor)) return;
            // Replay + the negotiated table: a client that loads the floor after the host's
            // one-shot table send has no way to resolve any op - but only an end that has
            // evidence it lacks the table asks for it (:dr <= :drs <= :dmn).
            if (port.State.goopDefinitions.Count == 0) NoteGoopDefinitionNeed(port);
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant(port));
            if (port.State.goopBaselineRequested && GoopBaselineWantAllowed(port, port.Now)) want |= GoopWire.RequestWantBaseline;
            port.Send(GoopWire.BuildRequest((ushort)port.myFloor, GoopCut(port), want, Port.ProtocolRevision));
        }

        // P0-1: allow the baseline want bit at most once per GoopBaselineRepeatSeconds.
        // The throttle is armed by the first request and by every granted request, so
        // the receiver keeps its original prompt ask but cannot re-ask while the host
        // is still assembling/sending the answer.
        internal static bool GoopBaselineWantAllowed(Port port, float now)
        {
            // D3 (#253): a snapshot whose install is in progress IS the answer in flight; asking
            // for another one only makes the host cut again.  The suppression covers exactly
            // Installing/Committing (Committing is #252's new phase, matched by symbol - never by
            // a numeric phase value) and leaves AwaitingParts/AwaitingEnd free so the watchdog can
            // still re-ask on an assembly timeout.
            if (port.clientGoopBaselineId != 0
                && (port.clientGoopBaselinePhase == Port.GoopBaselinePhaseInstalling
                    || port.clientGoopBaselinePhase == Port.GoopBaselinePhaseCommitting))
            {
                port.State.goopRepairBaselineAckWhileBusy++;
                return false;
            }
            if (!port.State.TryTakeWant(now, Port.GoopBaselineRepeatSeconds))
            {
                port.State.goopBaselineRequestsSuppressed++;
                return false;
            }
            return true;
        }

        // Used by the receiver itself and by the in-case baseline check: keep asking
        // for the snapshot through the bounded repair loop until it is installed.
        internal static void RequestGoopBaseline(Port port, string reason)
        {
            if (!port.IsClient || !port.sessionStarted || port.sessionEpoch == 0) return;
            // P0-1: a fresh escalation should ask promptly, so the throttle is armed
            // to "long ago" whenever the baseline want transitions from off to on.
            port.State.RequestPromptly();
            port.State.Repair.RestartAttempts();
            RequestGoopReplay(port, reason);
        }

        // The inverse of NoteGoopUnresolved for an id the host has settled: the terrain it described
        // does not exist on the host any more, so this receiver is not missing anything by not having
        // it, and the cut can move past it.
        internal static void SettleGoopOp(Port port, ulong opId)
        {
            if (!port.State.goopUnresolvedAsks.Remove(opId)) return;
            port.State.goopUnresolvedOpIds.Remove(opId);
            port.State.goopExpiredReplaySettled++;
            // A settle is new information: the host has just said this id needs no delivery, so the
            // covered prefix can move and the next request can ask for a cut the journal now covers.
            // D1: the settle is progress, so the no-progress counter restarts; only when something is
            // still missing is there anything to ask for (otherwise the snapshot want goes with it).
            if (port.State.goopUnresolvedOpIds.Count > 0)
                port.State.Repair.GapNarrowed();
            else GoopRepairSettled(port);
        }

        // The receiver's op stream is whole again: stop asking for bulk snapshots.  The want bit does not
        // clear itself (`RequestGoopBaseline` sets it; only a floor change or this reset clears it), so
        // one stalled repair kept every later request dragging a fresh snapshot with it: measured on the
        // boss floor as `bparts3062` on a client and ~34 snapshots of 26 chunks inside one fight, each
        // re-queueing 4077 cells and 90-odd datagrams.  That flood shares the link with the op replay
        // that is trying to close the same gap, so it starves the very channel it was meant to unblock.
        internal static void GoopRepairSettled(Port port)
        {
            port.State.Repair.RestartAttempts();
            // Settling an unrelated op gap cannot supply the missing baseline End.
            if (port.clientGoopBaselineId != 0 && port.State.goopBaselineRequested) return;
            port.State.Repair.GapSettled(port.State.Capture.SnapshotRequired);
            port.State.SettleGap(port.State.Capture.SnapshotRequired);
        }

        internal static void PublishGoopBaselineCut(Port port, ulong opCut)
        {
            port.ResetGoopFloods(); // pre-install writes must never reach the restored terrain
            port.State.Repair.PublishTransformCut(opCut);
            port.State.goopCellBurns.Clear();
            if (port.State.Capture.RestoredBurnId == port.clientGoopBaselineId)
            {
                foreach (var pair in port.State.goopRestoredBurns)
                {
                    var burn = pair.Value;
                    burn.burnOpId = opCut;
                    port.State.goopCellBurns[pair.Key] = burn;
                }
            }
            port.State.goopRestoredBurns.Clear();
            port.State.goopTransformOwners.Clear();
            port.State.Causality.Clear();
            for (int remaining = port.State.pendingGoopOps.Count; remaining > 0; remaining--)
            {
                var pending = port.State.pendingGoopOps.Dequeue();
                if (pending.op.opId > opCut) port.State.pendingGoopOps.Enqueue(pending);
            }
            // Installation replaces terrain, so pre-cut operations must never replay it.
            // Post-cut traffic is requested afresh after the install barrier releases.
            port.State.Capture.InstallBaselineCut(opCut);
            port.State.appliedGoopOpIds.Clear();
            port.State.appliedGoopOpOrder.Clear();
            port.State.goopUnresolvedOpIds.Clear();
            port.State.goopUnresolvedAsks.Clear();
            port.State.Capture.CompleteSnapshot();
            port.State.PublishCut();
            port.State.Repair.AwaitBaselineTail();
            RequestGoopReplay(port, "baseline-tail");
        }

        internal static void NoteGoopUnresolved(Port port, ulong opId, bool stamped)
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
            if (!stamped && opId <= port.State.Capture.CutApplied) return;
            // The ask ledger already indexes every tracked hole. Check duplicates
            // before capacity, including repeated refusals while the window is full.
            if (!port.State.goopUnresolvedAsks.ContainsKey(opId))
            {
                if (port.State.goopUnresolvedOpIds.Count >= Port.GoopUnresolvedCapacity)
                {
                    port.State.Repair.DropUnresolved();
                    // Several small gaps or a dependent op after exactly 512
                    // holes can overflow without tripping the single-gap gate.
                    if (!port.State.Capture.SnapshotRequired)
                    {
                        port.State.Capture.RequireSnapshot();
                        RequestGoopBaseline(port, "unresolved-capacity");
                    }
                    return;
                }
                port.State.goopUnresolvedOpIds.Add(opId);
                port.State.goopUnresolvedAsks.Add(opId, 0);
            }
            port.State.Repair.RequestReplay("new-gap");
        }

        internal static ulong MinGoopUnresolved(Port port)
        {
            ulong lowest = ulong.MaxValue;
            for (int i = 0; i < port.State.goopUnresolvedOpIds.Count; i++)
                if (port.State.goopUnresolvedOpIds[i] < lowest) lowest = port.State.goopUnresolvedOpIds[i];
            return lowest;
        }

        internal static void RequestGoopReplay(Port port, string reason)
        {
            if (!port.IsClient || !port.sessionStarted || port.sessionEpoch == 0) return;
            port.State.Repair.RequestReplay(reason);
        }

        // Bounded repair: while the covered prefix is broken, ask for the table
        // and for everything above the cut.  Every answer keeps the original op
        // ids, so a repair that overlaps what already arrived is a no-op there.
        // N7: an integer token for the wire session (first four Guid bytes as 8 hex digits); the
        // diag and log lines carry integers only, never a variable-length string.
        internal static uint GoopResidualWireToken(Port port)
        {
            byte[] raw = port.wireSessionId.ToByteArray();
            return raw.Length >= 4 ? System.BitConverter.ToUInt32(raw, 0) : 0u;
        }

        // S7/§6.1: one fixed-length checkpoint per floor end so both ends can be aligned by
        // (floor, epoch) - the digest is the same one the periodic diag publishes.
        internal static void LogGoopConvergenceCheckpoint(Port port, string stage, int floor)
        {
            port.DescribeGoopCellDigest();
            port.LogBoth("Goop convergence checkpoint " + stage + " floor=" + floor + " epoch=" + port.sessionEpoch
                + " cells=" + port.goopDigestCells + "/" + port.goopDigestSum.ToString("X8")
                + " raw" + port.goopDigestRawCells + "/" + port.goopDigestRawSum.ToString("X8")
                + " managers=" + port.goopDigestManagers + " samples=" + port.goopDigestSampleCount);
        }

        // S8: the pending residual is settled on the next floor's first client tick, never counted
        // from the floor that produced it (a teardown is counted in ClearGoopState instead).
        internal static void CheckGoopRepairResidual(Port port)
        {
            if (!port.State.Repair.TakeResidual(port.sessionStarted, port.myFloor, port.State.goopRepairResidualFloor)) return;
            port.State.goopRepairResidualFloorEnds++;
            port.LogBoth("Goop repair residual at floor end: unresolved=" + port.State.goopRepairResidualUnresolved
                + " cut=" + port.State.goopRepairResidualCut + " expected=" + port.State.goopRepairResidualExpected
                + " floor=" + port.State.goopRepairResidualFloor + " epoch=" + port.State.goopRepairResidualEpoch
                + " wire=" + port.State.goopRepairResidualWire.ToString("X8"));
        }

        internal static void TickGoopRepair(Port port)
        {
            if (!port.IsClient || !port.sessionStarted || port.sessionEpoch == 0) return;
            // P0-2: re-pull a baseline that was announced but never completed.
            port.TickGoopBaselineWatchdog();
            // D2: a rejected Begin/chunk is evidence the op stream cannot be followed from the
            // journal (the same reason the unknown-definition branch asks), so it re-arms the
            // table ask; the 2s debounce keeps one rejected baseline from counting as many.
            var repair = port.State.Repair;
            if (repair.ObserveShapeRejects(port.goopBaselineShapeRejects)) NoteGoopDefinitionNeed(port);
            // Ops deferred because this end was still loading the level are the *only* thing that can
            // pin the cut at that moment (`:gl`), and every frame spent waiting is a frame in which
            // the host's journal may trim past them.  The moment the floor is live, ask again instead
            // of waiting for the 0.5 s cadence or for the stall detector to escalate.
            if (port.State.Capture.DeferredPrompt && !port.LoadingLevel)
            {
                port.State.Capture.ClearDeferredPrompt();
                repair.ResumeDeferred();
            }
            // A trigger can overtake its live packet. Re-check the observed
            // watermark after draining instead of requesting a redundant replay.
            if (repair.TailPending && repair.Through != 0) repair.CheckTail(GoopCut(port), port.State.goopUnresolvedOpIds.Count, port.Now);
            if (!repair.Pending && !repair.TailPending && port.State.goopUnresolvedOpIds.Count == 0) return;
            if (port.myFloor <= 0) return;
            float now = port.Now;
            if (now < repair.NextAt) return;
            bool busy = port.clientGoopBaselineId != 0 && port.clientGoopBaselinePhase != Port.GoopBaselinePhaseIdle;
            // S1 (D1): while a snapshot is in flight, or the gap-capacity flag raised one, a replay
            // cannot apply - every op would be refused by the snapshot gate above.  Only the
            // baseline channel is asked, and only within its 1.5s window, so one episode cannot
            // turn into a request storm. An unconfirmed host transfer can coalesce
            // every ask for 30s. A sent request is not evidence of a replacement.
            if (busy || port.State.Capture.SnapshotRequired)
            {
                if (!repair.BeginSnapshotPoll(now, port.State.goopBaselineRequested))
                {
                    if (port.State.Capture.SnapshotRequired) port.State.ArmKeepingThrottle();
                    return;
                }
                if (!port.State.goopBaselineRequested) return;
                if (!GoopBaselineWantAllowed(port, now))
                {
                    port.State.goopRepairWaits++;
                    return;
                }
                port.State.goopReplayRequests++;
                byte wantBusy = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant(port));
                port.Send(GoopWire.BuildRequest((ushort)port.myFloor, GoopCut(port), wantBusy, Port.ProtocolRevision));
                return;
            }
            // S0 (D1): the replay path.  Progress is measured on (lowest unresolved id, cut,
            // expected id, hole count): unchanged across GoopRepairNoProgressLimit attempts means
            // replaying cannot help, and the host's real cells are the only answer left.
            ulong lowest = MinGoopUnresolved(port);
            uint cut = GoopCut(port);
            repair.ObserveProgress(port.State.ObserveRepairSignature(lowest, cut), port.State.goopUnresolvedOpIds.Count);
            int capped = 0;
            for (int i = 0; i < port.State.goopUnresolvedOpIds.Count; i++)
            {
                byte asked;
                if (port.State.goopUnresolvedAsks.TryGetValue(port.State.goopUnresolvedOpIds[i], out asked)
                    && asked >= Port.GoopRepairAskPerIdCap) capped++;
            }
            port.State.goopRepairAskCapped = capped;
            port.State.Capture.ObserveRepair(repair.ObserveStall(cut, port.State.goopUnresolvedOpIds.Count));
            bool escalate = repair.NoProgress
                || (port.State.goopUnresolvedOpIds.Count > 0 && capped >= port.State.goopUnresolvedOpIds.Count)
                || port.State.Capture.RepairStalls >= Port.GoopRepairStallLimit;
            if (escalate)
            {
                bool stallEvent = port.State.Capture.RepairStalls >= Port.GoopRepairStallLimit;
                port.State.ArmKeepingThrottle();
                port.State.goopRepairEscalations++;
                repair.RestartSnapshotWait();
                if (stallEvent)
                {
                    port.State.goopRepairStallEvents++;
                    if (repair.NoteStall(now))
                    {
                        port.LogBoth("Goop replay stalled at cut=" + cut + " for " + port.State.Capture.RepairStalls
                            + " attempts (unresolved=" + port.State.goopUnresolvedOpIds.Count
                            + " expected=" + port.State.goopNextExpectedOpId
                            + "): asking for the host's real cells instead");
                    }
                }
                repair.EscalateNow(now); // same tick: send the baseline-only request
                if (GoopBaselineWantAllowed(port, now))
                {
                    byte wantEscalated = (byte)(GoopWire.RequestWantBaseline | GoopDefinitionWant(port));
                    port.State.goopReplayRequests++;
                    port.Send(GoopWire.BuildRequest((ushort)port.myFloor, cut, wantEscalated, Port.ProtocolRevision));
                    // C10: the escalation ask is the evidence a stall line is paired with; the normal
                    // replay path has its own line but this branch used to send silently.
                    repair.EscalationSent();
                    port.LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + port.State.goopNextExpectedOpId
                        + " unresolved=" + port.State.goopUnresolvedOpIds.Count + " want=" + wantEscalated
                        + " stall=" + (stallEvent ? 1 : 0));
                    if (stallEvent)
                    {
                        long stallMs = (long)((now - repair.StallAt) * 1000f);
                        if (stallMs > port.State.goopRepairStallToAskMaxMs) port.State.goopRepairStallToAskMaxMs = stallMs;
                    }
                }
                else
                {
                    port.State.goopRepairWaits++;
                    if (repair.NoteEscalationWait())
                    {
                        port.LogBoth("Goop repair escalate (stall): cut=" + cut + " expected=" + port.State.goopNextExpectedOpId
                            + " unresolved=" + port.State.goopUnresolvedOpIds.Count + " wait=1 stall=" + (stallEvent ? 1 : 0));
                    }
                }
                return;
            }
            // Replay: ask for every hole (the host answers with the ids above the cut), counting the
            // per-id asks so one id cannot be asked for more than GoopRepairAskPerIdCap times.
            repair.ScheduleReplay(now);
            port.State.goopReplayRequests++;
            long maxAsk = 0;
            for (int i = 0; i < port.State.goopUnresolvedOpIds.Count; i++)
            {
                ulong id = port.State.goopUnresolvedOpIds[i];
                byte asked;
                port.State.goopUnresolvedAsks.TryGetValue(id, out asked);
                if (asked < Port.GoopRepairAskPerIdCap) { asked++; port.State.goopUnresolvedAsks[id] = asked; }
                if (asked > maxAsk) maxAsk = asked;
            }
            if (maxAsk > port.State.goopRepairAskMax) port.State.goopRepairAskMax = maxAsk;
            byte want = (byte)(GoopWire.RequestWantReplay | GoopDefinitionWant(port));
            // A receiver whose cut is older than the journal, or one told to start
            // from the host's real cells, asks for the baseline instead of a replay
            // it can no longer follow (plan 7.3).  P0-1: the baseline want bit is
            // rate-limited so a stall cannot turn the host into a snapshot pump.
            if (port.State.goopBaselineRequested && GoopBaselineWantAllowed(port, now)) want |= GoopWire.RequestWantBaseline;
            SendResult result = port.TrySend(
                GoopWire.BuildRequest((ushort)port.myFloor, GoopCut(port), want, Port.ProtocolRevision));
            // A baseline-tail request has no holes to wake it again after local backpressure.
            repair.ReplaySent(result);
            if (repair.Pending && (want & GoopWire.RequestWantDefinitions) != 0)
            {
                port.State.Capture.RequireDefinitions();
                if (port.State.goopDefinitionAsks > 0) port.State.goopDefinitionAsks--;
            }
            // Local acceptance is not coverage. Wait for the next host head;
            // a mixed-version host without announcements gets a slow re-poll.
            if (!repair.Pending && repair.TailPending && port.State.goopUnresolvedOpIds.Count == 0
                && GoopCut(port) >= repair.Through)
                repair.AwaitNextHead(now);
            if (port.State.goopReplayRequests <= 3 || port.State.goopReplayRequests % 10 == 0)
                port.LogBoth("Goop repair " + port.State.goopReplayRequests + " (" + repair.Reason + "): cut=" + GoopCut(port)
                    + " expected=" + port.State.goopNextExpectedOpId + " unresolved=" + port.State.goopUnresolvedOpIds.Count
                    + " gaps=" + port.State.goopGapDetected);
            if (!repair.Pending && port.State.goopUnresolvedOpIds.Count == 0) repair.FinishReplay();
        }

        // The covered range is the contiguous prefix, not the newest id: after a
        // refusal the op above it applied fine, but the receiver still needs the
        // refused one, and the host never replays at or below the cut.
        internal static uint GoopCut(Port port)
        {
            // A dropped hole is not in the list. Until the host replaces the
            // terrain, only the proved prefix can be advertised as covered.
            if (port.State.Capture.SnapshotRequired) return (uint)Math.Min(port.State.Capture.AppliedGoopOpPrefix, uint.MaxValue);
            ulong newest = port.State.Capture.CutApplied;
            if (port.State.goopUnresolvedOpIds.Count > 0)
            {
                ulong lowest = MinGoopUnresolved(port);
                newest = lowest > 0 ? lowest - 1UL : 0UL;
            }
            return newest > uint.MaxValue ? uint.MaxValue : (uint)newest;
        }
    }
}
