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
        private static void GoopHotpathCases()
        {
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
            cells.Cells[new IntVector2(4, 0)] = new DeadlyDeadlyGoopManager.CellData { frameGooped = 70, remainingLifespan = 5 };
            cells.Cells[new IntVector2(2, 2)] = new DeadlyDeadlyGoopManager.CellData { frameGooped = 70, remainingLifespan = 5 };
            cells.Cells[new IntVector2(0, 0)] = new DeadlyDeadlyGoopManager.CellData { frameGooped = 69, remainingLifespan = 5 };
            goopLens = new GoopNativeLens { supported = true,
                cells = typeof(DeadlyDeadlyGoopManager).GetField("Cells"),
                frameGooped = typeof(DeadlyDeadlyGoopManager.CellData).GetField("frameGooped"),
                remainingLifespan = typeof(DeadlyDeadlyGoopManager.CellData).GetField("remainingLifespan"),
                setDirty = typeof(DeadlyDeadlyGoopManager).GetMethod("SetDirty",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) };
            int aged = client.GoopNativeAgeCells(cells, line, 2, 5);
            Check(aged == 1 && cells.DirtyCalls == 1 && cells.Cells[new IntVector2(2, 2)].remainingLifespan == 3,
                "hotpath-age-only-current-frame-covered-cell");
            Check(cells.Cells[new IntVector2(4, 0)].remainingLifespan == 5,
                "hotpath-old-line-preserves-same-frame-new-cell-outside-line");
            Check(cells.Cells[new IntVector2(0, 0)].remainingLifespan == 5,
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
                    clientMap.Cells[new IntVector2(2, 2)] = new DeadlyDeadlyGoopManager.CellData
                    {
                        frameGooped = 90,
                        remainingLifespan = 6f
                    };
                };
                byte[] replayPacket = scaledHost.BuildGoopOps(scaledHost.goopJournal, 0, 1, 1, true);
                scaledClient.HandleGoopOps(replayPacket);
                float clientRemaining = clientMap.Cells[new IntVector2(2, 2)].remainingLifespan;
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
    private void SetDirty(IntVector2 cell) { DirtyCalls++; }
}
