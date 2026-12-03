using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void GoopReceiveSchedulingCases()
        {
            EtgMultiplayerPlugin client = Client();
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            manager.goopDefinition.usesLifespan = true;
            List<ulong> entered = new List<ulong>();
            manager.OnEntry = delegate
            {
                entered.Add(client.goopApplyingOpId);
                manager.m_goopedCells[new IntVector2(2, 2)] = new DeadlyDeadlyGoopManager.GoopPositionData
                { frameGooped = Time.frameCount, remainingLifespan = 5f };
            };
            int packetSize = GoopWire.MaxOpsPerMessage;
            for (int packet = 0; packet < 5; packet++)
            {
                List<GoopOpWire> ops = new List<GoopOpWire>();
                for (int index = 0; index < packetSize; index++)
                {
                    GoopOpWire op = Op((ulong)(packet * packetSize + index + 1), GoopWire.OpCircle);
                    op.remainingTicks = 2 * GoopWire.TicksPerSecond;
                    ops.Add(op);
                }
                bool replay = packet == 4;
                client.HandleGoopOps(GoopWire.BuildOps(ops, replay ? 1u : (uint)packet + 1u, 1, replay, ProtocolRevision));
            }
            byte[] stale = GoopWire.BuildOps(new List<GoopOpWire> { Op(71, GoopWire.OpCircle) }, 3, 1, false, ProtocolRevision);
            client.HandleGoopOps(stale);
            stale[5] ^= 1;
            client.HandleGoopOps(stale);
            Check(entered.Count == 0 && client.appliedGoopOpPrefix == 0 && client.goopNextExpectedOpId == 1
                && client.pendingGoopOps.Count == 70 && client.goopOpsReceived == 70,
                "receive admits work without running native ops or advancing the applied cut");
            Check(client.goopStaleDatagramDrops == 1 && client.goopInvalidDrops == 1,
                "invalid and stale packets do not enqueue or disturb the accepted replay");
            client.TickGoop();
            Check(entered.Count == 56 && client.goopOpsApplied == 56 && client.GoopCut() == 56
                && client.pendingGoopOps.Count == 14 && client.goopReplayAgedOps == 0,
                "TickGoop drains only 56 warm ops and leaves the replay untouched");
            client.DrainReceivedGoopOps();
            bool ordered = entered.Count == 70;
            for (int index = 0; index < entered.Count; index++) ordered &= entered[index] == (ulong)index + 1;
            Check(ordered && client.pendingGoopOps.Count == 0 && client.GoopCut() == 70
                && client.goopReplayAgedOps == packetSize,
                "deferred replay retains FIFO order and its age flag across datagrams");

            client = Client();
            manager = DeadlyDeadlyGoopManager.Current;
            client.goopDefinitions.Add(new GoopDefinition());
            client.goopDefinitions.Add(new GoopDefinition());
            GoopOpWire coldFirst = Op(2, GoopWire.OpRing); coldFirst.definitionIndex = 1;
            GoopOpWire coldSecond = Op(4, GoopWire.OpRing); coldSecond.definitionIndex = 2;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(1, GoopWire.OpCircle), coldFirst,
                Op(3, GoopWire.OpCircle), coldSecond, Op(5, GoopWire.OpCircle) }, 1, 1, false, ProtocolRevision));
            Check(StaticReferenceManager.AllGoops.Count == 1 && manager.Calls.Count == 0,
                "receive does not resolve a cold native manager");
            client.DrainReceivedGoopOps();
            Check(StaticReferenceManager.AllGoops.Count == 2 && manager.Calls.Count == 1
                && StaticReferenceManager.AllGoops[1].Calls.Count == 1
                && client.GoopCut() == 2 && client.pendingGoopOps.Count == 3,
                "first cold manager stops the frame after preceding warm work");
            client.DrainReceivedGoopOps();
            Check(StaticReferenceManager.AllGoops.Count == 3 && manager.Calls.Count == 2
                && StaticReferenceManager.AllGoops[1].Calls.Count == 1 && StaticReferenceManager.AllGoops[2].Calls.Count == 1
                && client.GoopCut() == 4 && client.pendingGoopOps.Count == 1,
                "next frame resumes FIFO and stops at the next cold manager");
            client.DrainReceivedGoopOps();
            Check(StaticReferenceManager.AllGoops.Count == 3 && manager.Calls.Count == 3
                && client.GoopCut() == 5 && client.pendingGoopOps.Count == 0,
                "remaining warm work drains once without creating more managers");

            client = Client();
            manager = DeadlyDeadlyGoopManager.Current;
            manager.ThrowNext = true;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(1, GoopWire.OpCircle), Op(2, GoopWire.OpRing) },
                1, 1, false, ProtocolRevision));
            client.DrainReceivedGoopOps();
            Check(manager.Calls.Count == 0 && client.goopOpApplyFaults == 1 && !client.applyingNetworkGoop
                && client.goopUnresolvedOpIds.Contains(1) && client.pendingGoopOps.Count == 1 && client.goopOpsSkipped == 1,
                "native fault retains its repair hole and leaves later ops for the next drain");
            client.DrainReceivedGoopOps();
            Check(manager.Calls.Count == 1 && manager.Calls[0] == GoopWire.OpRing && client.IsGoopOpApplied(2)
                && client.GoopCut() == 0 && client.pendingGoopOps.Count == 0,
                "next drain applies independent terrain without settling the failed op");
            client.Receive(1, true, Op(1, GoopWire.OpCircle));
            Check(client.GoopCut() == 2 && client.goopUnresolvedOpIds.Count == 0,
                "old replay repairs a deferred fault without disturbing the later op");

            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(3, GoopWire.OpCircle) }, 9, 1, false, ProtocolRevision));
            Check(client.pendingGoopOps.Count == 1, "clear test has undrained work");
            client.ResetFixtureGoopReceiveState();
            client.TickGoop();
            Check(client.pendingGoopOps.Count == 0 && client.receivedGoopOps.Count == 0 && manager.Calls.Count == 2,
                "floor clear drops queued work and reusable decode entries without applying them");
            client.Receive(1, false, Op(4, GoopWire.OpCircle));
            Check(manager.Calls.Count == 3 && client.IsGoopOpApplied(4) && !client.IsGoopOpApplied(3),
                "post-clear datagram restarts sequence without replaying the old queue");

            client = Client();
            manager = DeadlyDeadlyGoopManager.Current;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(1, GoopWire.OpCircle) }, 1, 1, false, ProtocolRevision));
            GameManager.Instance.IsLoadingLevel = true;
            client.TickGoop();
            Check(manager.Calls.Count == 0 && client.goopOpsDeferredWhileLoading == 1
                && client.goopUnresolvedOpIds.Contains(1) && !client.IsGoopOpApplied(1),
                "loading started after receipt still defers native mutation at drain");
            GameManager.Instance.IsLoadingLevel = false;
            client.Receive(1, true, Op(1, GoopWire.OpCircle));
            Check(manager.Calls.Count == 1 && client.GoopCut() == 1 && !client.goopRepairPending,
                "replay repairs an op refused after deferred receipt");
        }

        private static void GoopQueueOverflowCases()
        {
            EtgMultiplayerPlugin client = Client();
            uint sequence = 1;
            for (int start = 1; start <= GoopJournalCapacity; start += GoopWire.MaxOpsPerMessage)
            {
                List<GoopOpWire> ops = new List<GoopOpWire>();
                int end = Math.Min(start + GoopWire.MaxOpsPerMessage, GoopJournalCapacity + 1);
                for (int id = start; id < end; id++) ops.Add(Op((ulong)id, GoopWire.OpCircle));
                client.HandleGoopOps(GoopWire.BuildOps(ops, sequence++, 1, false, ProtocolRevision));
            }
            Check(client.pendingGoopOps.Count == GoopJournalCapacity && !client.goopSnapshotRequired,
                "receive queue reaches its limit without asking for a snapshot");
            ulong next = (ulong)GoopJournalCapacity + 1;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(next, GoopWire.OpCircle), Op(next + 1, GoopWire.OpCircle) },
                sequence++, 1, false, ProtocolRevision));
            Check(client.pendingGoopOps.Count == GoopJournalCapacity && client.pendingGoopOps.Peek().op.opId == 3
                && client.goopSnapshotRequired && client.goopBaselineRequested && client.goopRepairPending
                && client.goopRepairReason == "receive-capacity" && client.GoopCut() == 0,
                "overflow drops the two oldest entries and arms a baseline without advancing the cut");
            client.goopRepairSnapshotWait = 1;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(next + 2, GoopWire.OpCircle) },
                sequence, 1, false, ProtocolRevision));
            ulong expected = 4;
            bool ordered = true;
            foreach (PendingGoopOp pending in client.pendingGoopOps) ordered &= pending.op.opId == expected++;
            Check(ordered && client.pendingGoopOps.Count == GoopJournalCapacity && expected == next + 3
                && client.goopRepairSnapshotWait == 1, "repeated overflow preserves FIFO and the ongoing baseline retry");
            List<ulong> entered = new List<ulong>();
            DeadlyDeadlyGoopManager.Current.OnEntry = delegate { entered.Add(client.goopApplyingOpId); };
            client.TickGoop();
            Check(entered.Count == GoopReceiveOpsPerFrame && entered[0] == 4
                && entered[entered.Count - 1] == 3 + (ulong)GoopReceiveOpsPerFrame
                && client.GoopCut() == 0 && client.goopSnapshotRequired,
                "after overflow the drain resumes in FIFO order while the dropped prefix still needs repair");
        }

        private static void GoopBaselineQueueCases()
        {
            EtgMultiplayerPlugin client = Client();
            GoopOpWire expired = Op(3, GoopWire.OpCircle);
            expired.remainingTicks = 1;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(5, GoopWire.OpCircle), expired,
                Op(4, GoopWire.OpCircle), Op(6, GoopWire.OpCircle), Op(2, GoopWire.OpCircle) },
                1, 1, true, ProtocolRevision));
            Time.unscaledTime += 1f;
            client.PublishGoopBaselineCut(4);
            PendingGoopOp[] retained = client.pendingGoopOps.ToArray();
            Check(retained.Length == 2 && retained[0].op.opId == 5 && retained[1].op.opId == 6
                && retained[0].replay && retained[1].replay && retained[0].admittedAt == 1f
                && retained[1].admittedAt == 1f, "baseline prunes interleaved entries through its cut and retains tail order and timing");
            List<ulong> entered = new List<ulong>();
            DeadlyDeadlyGoopManager.Current.OnEntry = delegate { entered.Add(client.goopApplyingOpId); };
            client.TickGoop();
            Check(string.Join(",", entered) == "5,6" && client.goopExpiredDistinctIds == 0 && client.goopRepairPending,
                "covered queue work never reaches native replay or clears the tail request");

            client = Client();
            client.PublishGoopBaselineCut(4);
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { expired }, 1, 1, true, ProtocolRevision));
            Time.unscaledTime += 1f;
            client.TickGoop();
            Check(client.goopReplayDuplicates == 1 && client.goopExpiredReplayRejects == 0 && client.goopRepairPending,
                "late covered op that expires in the queue is rejected as a duplicate before expiry handling");

            client = Client();
            client.PublishGoopBaselineCut(4);
            expired.opId = 5;
            expired.remainingTicks = GoopWire.MissingRemainingTicks;
            client.Receive(1, true, expired);
            Check(client.IsGoopOpApplied(5) && client.goopExpiredDistinctIds == 1 && client.goopExpiredReplaySettled == 0
                && client.goopRepairPending && client.goopRepairReason == "baseline-tail",
                "untracked expiry advances the cut without settling the pending tail request");

            client = Client();
            client.NoteGoopUnresolved(1, true);
            client.goopUnresolvedAsks[1] = 1;
            expired.opId = 1;
            GoopOpWire second = expired;
            second.opId = 2;
            List<DeadlyDeadlyGoopManager> managers = StaticReferenceManager.AllGoops;
            StaticReferenceManager.AllGoops = null;
            try
            {
                client.Receive(1, true, expired, second);
                Check(client.GoopCut() == 2 && client.pendingGoopOps.Count == 0 && client.goopExpiredDistinctIds == 2,
                    "terminal receive work drains without a native manager list");
                Check(client.goopUnresolvedOpIds.Count == 0 && !client.goopUnresolvedAsks.ContainsKey(1)
                    && client.goopExpiredReplaySettled == 1 && !client.goopRepairPending,
                    "settling a tracked expiry clears its ask and closes the completed repair");
            }
            catch (NullReferenceException)
            {
                Check(false, "terminal receive work drains without a native manager list");
            }
            finally { StaticReferenceManager.AllGoops = managers; }
        }

        private static void GoopReorderedTailCases()
        {
            foreach (bool expired in new[] { false, true })
            {
                EtgMultiplayerPlugin client = Client();
                client.PublishGoopBaselineCut(100);
                List<ulong> entered = new List<ulong>();
                DeadlyDeadlyGoopManager.Current.OnEntry = delegate { entered.Add(client.goopApplyingOpId); };
                GoopOpWire late = Op(101, GoopWire.OpCircle);
                if (expired) late.remainingTicks = GoopWire.MissingRemainingTicks;
                client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { Op(102, GoopWire.OpCircle) },
                    2, 1, false, ProtocolRevision));
                client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { late }, 1, 1, true, ProtocolRevision));
                client.TickGoop();
                Check(string.Join(",", entered) == (expired ? "102" : "102,101") && client.GoopCut() == 102
                    && client.goopGapDetected == 1 && client.goopUnresolvedOpIds.Count == 0
                    && client.goopUnresolvedAsks.Count == 0 && client.goopBaselineTailPending,
                    "reordered 102 then 101 settles the gap and ask without losing the installed tail, expired=" + expired);
                client.ResetFixtureGoopReceiveState();
                Check(!client.goopBaselineTailPending,
                    "floor reset drops the unsent baseline tail, expired=" + expired);
            }
        }

        private static void GoopQueueDwellCases()
        {
            goopNativeAdapterReady = true;
            foreach (float elapsed in new[] { 0f, .125f, .5f })
            {
                EtgMultiplayerPlugin client = Client();
                DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
                manager.goopDefinition.usesLifespan = true;
                manager.goopDefinition.lifespan = 5f;
                GoopOpWire shortLife = Op(2, GoopWire.OpCircle);
                shortLife.remainingTicks = 25;
                GoopOpWire remove = Op(4, GoopWire.OpRemoveCircle);
                GoopOpWire electrify = Op(5, GoopWire.OpElectrifyCircle);
                remove.remainingTicks = electrify.remainingTicks = 1;
                client.goopDefinitions.Add(new GoopDefinition());
                GoopOpWire cold = Op(1, GoopWire.OpCircle);
                cold.definitionIndex = 1;
                IntVector2 cell = new IntVector2(2, 2);
                float lifeBeforeRemove = -1f;
                List<ulong> entered = new List<ulong>();
                manager.OnEntry = delegate
                {
                    ulong id = client.goopApplyingOpId;
                    entered.Add(id);
                    if (id == 2)
                        manager.m_goopedCells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData
                        { frameGooped = Time.frameCount, remainingLifespan = 5f };
                    if (id == 4 && manager.m_goopedCells.ContainsKey(cell))
                        lifeBeforeRemove = manager.m_goopedCells[cell].remainingLifespan;
                };
                try
                {
                    BraveTime.scaledTime = 10f;
                    client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { cold, shortLife,
                        Op(3, GoopWire.OpCircle), remove, electrify }, 1, 1, false, ProtocolRevision));
                    client.TickGoop();
                    Check(entered.Count == 0 && client.pendingGoopOps.Count == 4 && client.GoopCut() == 1,
                        "cold creation leaves the finite op queued for another frame elapsed=" + elapsed);
                    Time.frameCount++;
                    Time.unscaledTime += 10f;
                    BraveTime.scaledTime = 10f + elapsed;
                    client.TickGoop();
                    bool expired = elapsed == .5f;
                    Check(string.Join(",", entered) == (expired ? "3,4,5" : "2,3,4,5")
                        && client.GoopCut() == 5 && client.goopUnresolvedOpIds.Count == 0,
                        "queue dwell settles only expired finite creations and retains native FIFO elapsed=" + elapsed);
                    Check(expired ? client.goopExpiredDistinctIds == 1 && lifeBeforeRemove == -1f
                        : client.goopExpiredDistinctIds == 0 && Math.Abs(lifeBeforeRemove - (5f - elapsed)) < .001f,
                        "live creation loses only scaled queue dwell, not sender age or wall time elapsed=" + elapsed);
                }
                finally { BraveTime.scaledTime = null; }
            }
        }

        private static void GoopHotpathCases()
        {
            GoopQueueDwellCases();
            GoopQueueOverflowCases();
            GoopBaselineQueueCases();
            GoopReorderedTailCases();
            foreach (int production in new[] { 40, 100 })
            {
                EtgMultiplayerPlugin host = Client();
                host.hosting = true;
                DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
                bool ordered = true, budgeted = true, retained = true, compacted = false, paced = true;
                bool retired = true, unread = true, journalIntact = true;
                int produced = 0, delivered = 0, lastCompact = 0;
                for (int tick = 0; tick < 180; tick++)
                {
                    Time.unscaledTime = 10f + tick * 0.05f;
                    for (int index = 0; index < production; index++)
                    {
                        GoopRecord(host, manager, GoopWire.OpCircle, 1, 1, 1, 0, 0, -1, false);
                        produced++;
                    }
                    int beforeSent = host.goopBatchSent;
                    host.TickGoop();
                    budgeted &= host.sent.Count == GoopLiveDatagramsPerFrame;
                    foreach (byte[] packet in host.sent)
                    {
                        uint sequence;
                        List<GoopOpWire> operations;
                        GoopWireError error;
                        bool decoded = GoopWire.TryReadOps(packet, ProtocolRevision, 1, out sequence, out operations, out error);
                        ordered &= decoded;
                        if (!decoded) continue;
                        foreach (GoopOpWire operation in operations) ordered &= operation.opId == (ulong)++delivered;
                    }
                    host.sent.Clear();
                    retained &= host.goopBatch.Count - host.goopBatchSent == produced - delivered;
                    for (int index = 0; index < host.goopBatchSent; index++)
                        retired &= host.goopBatch[index] == null;
                    for (int index = host.goopBatchSent; index < host.goopBatch.Count; index++)
                        unread &= host.goopBatch[index] != null
                            && host.goopBatch[index].opId == (ulong)(delivered + index - host.goopBatchSent + 1);
                    journalIntact &= host.goopJournal.Count >= Math.Min(produced, GoopJournalCapacity)
                        && host.goopJournal.Count <= GoopJournalCapacity + GoopJournalPruneSlack;
                    for (int index = 0; index < host.goopJournal.Count; index++)
                        journalIntact &= host.goopJournal[index] != null
                            && host.goopJournal[index].opId == (ulong)(produced - host.goopJournal.Count + index + 1);
                    if (host.goopBatchSent < beforeSent)
                    {
                        compacted = true;
                        paced &= delivered - lastCompact >= GoopJournalCapacity
                            && beforeSent + 28 >= (host.goopBatch.Count + beforeSent + 28) / 2
                            && host.goopBatchSent == 0 && host.goopFlushAt == Time.unscaledTime;
                        lastCompact = delivered;
                    }
                }
                Check(ordered && delivered == 180 * 28 && retained, "hotpath-continuous-order-and-unread-" + production);
                Check(retired, "hotpath-continuous-consumed-slots-release-records-" + production);
                Check(unread, "hotpath-continuous-unread-records-remain-in-order-" + production);
                Check(journalIntact, "hotpath-continuous-journal-retains-latest-512-" + production);
                Check(budgeted, "hotpath-continuous-two-datagram-budget-" + production);
                Check((production == 40 ? compacted : !compacted) && paced,
                    "hotpath-compaction-waits-for-large-prefix-share-" + production);
                Check(host.baselines >= 3 && host.baselines <= 5, "hotpath-growing-batch-proactive-offers-" + production);
                GoopOp[] journalBeforeDrain = host.goopJournal.ToArray();
                retired = true;
                int drains = 0;
                while (host.goopBatch.Count > 0 && drains++ < 1000)
                {
                    Time.unscaledTime += 0.05f;
                    int beforeSent = host.goopBatchSent;
                    int beforeCount = host.goopBatch.Count;
                    host.TickGoop();
                    if (host.goopBatchSent < beforeSent && host.goopBatch.Count != 0)
                    {
                        compacted = true;
                        paced &= beforeSent + 28 >= GoopJournalCapacity && beforeSent + 28 >= beforeCount / 2
                            && host.goopBatchSent == 0 && host.goopFlushAt == Time.unscaledTime;
                    }
                    budgeted &= host.sent.Count <= GoopLiveDatagramsPerFrame;
                    foreach (byte[] packet in host.sent)
                    {
                        uint sequence;
                        List<GoopOpWire> operations;
                        GoopWireError error;
                        bool decoded = GoopWire.TryReadOps(packet, ProtocolRevision, 1, out sequence, out operations, out error);
                        ordered &= decoded;
                        if (!decoded) continue;
                        foreach (GoopOpWire operation in operations) ordered &= operation.opId == (ulong)++delivered;
                    }
                    host.sent.Clear();
                    for (int index = 0; index < host.goopBatchSent; index++)
                        retired &= host.goopBatch[index] == null;
                }
                Check(ordered && budgeted && delivered == produced && host.goopBatch.Count == 0
                    && host.goopBatchSent == 0, "hotpath-stopped-production-drains-all-" + production);
                Check(retired, "hotpath-draining-consumed-slots-release-records-" + production);
                bool journalPreserved = host.goopJournal.Count == journalBeforeDrain.Length;
                for (int index = 0; index < host.goopJournal.Count && index < journalBeforeDrain.Length; index++)
                    journalPreserved &= ReferenceEquals(host.goopJournal[index], journalBeforeDrain[index]);
                Check(journalPreserved, "hotpath-draining-preserves-journal-references-" + production);
                bool replayable = true;
                int replayed = 0;
                for (int start = host.goopJournal.Count - GoopJournalCapacity; start < host.goopJournal.Count;
                    start += GoopWire.MaxOpsPerMessage)
                {
                    int count = Math.Min(GoopWire.MaxOpsPerMessage, host.goopJournal.Count - start);
                    byte[] packet = host.BuildGoopOps(host.goopJournal, start, count, 1, true);
                    uint sequence;
                    List<GoopOpWire> operations;
                    GoopWireError error;
                    bool decoded = GoopWire.TryReadOps(packet, ProtocolRevision, 1, out sequence, out operations, out error);
                    replayable &= decoded;
                    if (!decoded) continue;
                    foreach (GoopOpWire operation in operations)
                        replayable &= operation.opId == (ulong)(produced - GoopJournalCapacity + ++replayed);
                }
                Check(replayable && replayed == GoopJournalCapacity,
                    "hotpath-drained-journal-replays-latest-512-" + production);
                Check(compacted && paced, "hotpath-prefix-retired-in-large-batches-" + production);
                host.TickGoop();
                Check(host.sent.Count == 0, "hotpath-drained-queue-idle-" + production);
            }

            EtgMultiplayerPlugin pending = Client();
            pending.hosting = true;
            for (int index = 0; index < 600; index++)
                GoopRecord(pending, DeadlyDeadlyGoopManager.Current, GoopWire.OpCircle, 1, 1, 1, 0, 0, -1, false);
            pending.goopBatchSent = 100;
            pending.TickGoop();
            Check(pending.baselines == 0, "hotpath-proactive-counts-only-unread");
            for (int index = 0; index < 200; index++)
                GoopRecord(pending, DeadlyDeadlyGoopManager.Current, GoopWire.OpCircle, 1, 1, 1, 0, 0, -1, false);
            pending.TickGoop();
            Check(pending.baselines == 1, "hotpath-proactive-can-start-mid-batch");
            Time.unscaledTime += 1.99f;
            pending.TickGoop();
            Check(pending.baselines == 1, "hotpath-proactive-respects-two-seconds");
            Time.unscaledTime += 0.02f;
            pending.TickGoop();
            Check(pending.baselines == 2, "hotpath-proactive-repeats-while-still-backlogged");

            GoopOpWire line = new GoopOpWire { kind = GoopWire.OpLine, ax = 0, ay = 0, bx = 1, by = 1, cx = 0.25f };
            float grid = DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            Check(GoopOpCoversCell(line, new IntVector2(2, 2), grid), "hotpath-line-diagonal-inside");
            Check(!GoopOpCoversCell(line, new IntVector2(4, 0), grid), "hotpath-line-box-corner-outside");
            Check(!GoopOpCoversCell(line, new IntVector2(-1, 0), grid), "hotpath-line-start-radius-strict");
            Check(!GoopOpCoversCell(line, new IntVector2(5, 4), grid), "hotpath-line-end-radius-strict");
            Check(GoopOpCoversCell(line, new IntVector2(0, 0), grid)
                && GoopOpCoversCell(line, new IntVector2(4, 4), grid), "hotpath-line-endpoints-inside");
            int minX, maxX, minY, maxY;
            Check(GoopOpBox(line, grid, out minX, out maxX, out minY, out maxY)
                && minX == -1 && minY == -1 && maxX == 4 && maxY == 4, "hotpath-line-native-exclusive-max");
            GoopOpWire reverse = line;
            reverse.ax = line.bx; reverse.ay = line.by; reverse.bx = line.ax; reverse.by = line.ay;
            bool symmetric = true;
            for (int cellX = -2; cellX <= 6; cellX++)
                for (int cellY = -2; cellY <= 6; cellY++)
                    symmetric &= GoopOpCoversCell(line, new IntVector2(cellX, cellY), grid)
                        == GoopOpCoversCell(reverse, new IntVector2(cellX, cellY), grid);
            Check(symmetric, "hotpath-line-reversed-segment");
            GoopOpWire point = line;
            point.ax = point.bx = 0.25f; point.ay = point.by = -0.25f;
            Check(GoopOpCoversCell(point, new IntVector2(1, -1), grid)
                && !GoopOpCoversCell(point, new IntVector2(2, -1), grid)
                && !GoopOpCoversCell(point, new IntVector2(2, 0), grid), "hotpath-line-degenerate-point");
            GoopOpWire horizontal = line;
            horizontal.by = 0;
            Check(GoopOpCoversCell(horizontal, new IntVector2(2, 0), grid)
                && !GoopOpCoversCell(horizontal, new IntVector2(2, 1), grid), "hotpath-line-side-radius-strict");
            GoopOpWire fraction = new GoopOpWire { kind = GoopWire.OpLine, ax = -0.1f, ay = -0.1f,
                bx = 0.6f, by = 0.6f, cx = 0.2f };
            Check(GoopOpCoversCell(fraction, new IntVector2(0, 0), grid)
                && !GoopOpCoversCell(fraction, new IntVector2(2, -1), grid), "hotpath-line-fractional-grid");

            EtgMultiplayerPlugin client = Client();
            DeadlyDeadlyGoopManager cells = DeadlyDeadlyGoopManager.Current;
            Time.frameCount = 70;
            cells.m_goopedCells[new IntVector2(4, 0)] = new DeadlyDeadlyGoopManager.GoopPositionData { frameGooped = 70, remainingLifespan = 5 };
            cells.m_goopedCells[new IntVector2(2, 2)] = new DeadlyDeadlyGoopManager.GoopPositionData { frameGooped = 70, remainingLifespan = 5 };
            cells.m_goopedCells[new IntVector2(0, 0)] = new DeadlyDeadlyGoopManager.GoopPositionData { frameGooped = 69, remainingLifespan = 5 };
            goopNativeAdapterReady = true;
            int aged = client.GoopNativeAgeCells(cells, line, 2, 5);
            Check(aged == 1 && cells.DirtyCalls == 1 && cells.m_goopedCells[new IntVector2(2, 2)].remainingLifespan == 3,
                "hotpath-age-only-current-frame-covered-cell");
            Check(cells.m_goopedCells[new IntVector2(4, 0)].remainingLifespan == 5,
                "hotpath-old-line-preserves-same-frame-new-cell-outside-line");
            Check(cells.m_goopedCells[new IntVector2(0, 0)].remainingLifespan == 5,
                "hotpath-age-preserves-older-frame-cell");

            // #1484: Goop remaining lifespan uses BraveTime.ScaledTimeSinceStartup so slow motion
            // and pause/time-stop keep host RemainingTicks aligned with native DeadlyDeadlyGoopManager.
            try
            {
                EtgMultiplayerPlugin scaledHost = Client();
                scaledHost.hosting = true;
                DeadlyDeadlyGoopManager scaledManager = DeadlyDeadlyGoopManager.Current;
                scaledManager.goopDefinition.usesLifespan = true;
                scaledManager.goopDefinition.lifespan = 5f;
                scaledManager.goopDefinition.fadePeriod = 1f;
                Time.unscaledTime = 10f;
                BraveTime.scaledTime = 100f;
                GoopRecord(scaledHost, scaledManager, GoopWire.OpCircle, 0.5f, 0.5f, 0.5f, 0, 0, -1, false);
                GoopOp recorded = scaledHost.goopJournal[0];
                Check(Math.Abs(recorded.recordedAt - 100f) < 0.0001f && Math.Abs(recorded.lifespanSeconds - 6f) < 0.0001f,
                    "lifespan-record-uses-scaled-clock");

                // Pause / time-stop: wall clock advances 20s (> 6s lifespan) while scaled clock is frozen.
                Time.unscaledTime = 30f;
                uint pausedTicks = scaledHost.RemainingTicks(recorded.recordedAt, recorded.lifespanSeconds);
                Check(pausedTicks == (uint)(6.0 * GoopWire.TicksPerSecond) + 1u && pausedTicks != GoopWire.MissingRemainingTicks,
                    "lifespan-pause-does-not-decay-or-expire");

                // Slow motion (0.5x): 4s wall clock = 2s scaled -> 4s remaining (not expired by wall clock).
                Time.unscaledTime = 34f;
                BraveTime.scaledTime = 102f;
                uint slowTicks = scaledHost.RemainingTicks(recorded.recordedAt, recorded.lifespanSeconds);
                Check(slowTicks == (uint)(4.0 * GoopWire.TicksPerSecond) + 1u && slowTicks != GoopWire.MissingRemainingTicks,
                    "lifespan-slowmo-uses-scaled-elapsed");

                // Client replay under slowmo ages by ~2s (6 - 4.02 = 1.98s), leaving ~4.02s on cell.
                EtgMultiplayerPlugin scaledClient = Client();
                scaledClient.goopDefinitions[0].usesLifespan = true;
                scaledClient.goopDefinitions[0].lifespan = 5f;
                scaledClient.goopDefinitions[0].fadePeriod = 1f;
                DeadlyDeadlyGoopManager clientMap = DeadlyDeadlyGoopManager.Current;
                Time.frameCount = 90;
                clientMap.OnEntry = delegate
                {
                    clientMap.m_goopedCells[new IntVector2(2, 2)] = new DeadlyDeadlyGoopManager.GoopPositionData
                    {
                        frameGooped = 90,
                        remainingLifespan = 6f
                    };
                };
                byte[] replayPacket = scaledHost.BuildGoopOps(scaledHost.goopJournal, 0, 1, 1, true);
                scaledClient.ReceiveAndDrain(replayPacket);
                float clientRemaining = clientMap.m_goopedCells[new IntVector2(2, 2)].remainingLifespan;
                Check(scaledClient.goopExpiredReplayRejects == 0 && Math.Abs(clientRemaining - 4.02f) < 0.03f,
                    "lifespan-slowmo-replay-ages-by-scaled-delta");

                // True expiry happens only when scaled clock reaches recordedAt + lifespanSeconds.
                BraveTime.scaledTime = 106f;
                Check(scaledHost.RemainingTicks(recorded.recordedAt, recorded.lifespanSeconds) == GoopWire.MissingRemainingTicks,
                    "lifespan-expires-when-scaled-clock-elapses");
                Check(scaledHost.RemainingTicks(recorded.recordedAt, float.MaxValue) == GoopWire.EternalRemainingTicks,
                    "lifespan-eternal-sentinel-preserved");
            }
            finally
            {
                BraveTime.scaledTime = null;
            }
        }
    }
}

public partial class DeadlyDeadlyGoopManager
{
    public int DirtyCalls;
    public void SetDirty(IntVector2 cell) { DirtyCalls++; }
}

public sealed class IntVector2EqualityComparer : IEqualityComparer<IntVector2>
{
    public bool Equals(IntVector2 first, IntVector2 second) { return first.x == second.x && first.y == second.y; }
    public int GetHashCode(IntVector2 value) { return unchecked(value.x * 397 ^ value.y); }
}
