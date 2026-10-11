using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static int ReviewCases()
        {
            int reproduced = 0;
            EtgMultiplayerPlugin p = Client(false);
            List<GoopCellRecord> cells = Raster();
            for (int i = 0; i < 2; i++)
            {
                GoopCellRecord cell = cells[i];
                cell.definitionIndex = 7;
                cells[i] = cell;
            }
            uint hash = GoopWire.AggregateChunkHash(new List<GoopChunkHash> {
                new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                    partIndex = 0, partCount = 1, payloadHash = GoopWire.HashCells(cells) } });
            Feed(p, new List<byte[]> {
                GoopWire.BuildBaselineBegin(1, 1, 1, 1, cells.Count, ProtocolRevision),
                GoopWire.BuildChunk(1, 0, 1, 0, 0, 1, 1, cells.Count, OnePart(cells), ProtocolRevision),
                GoopWire.BuildBaselineEnd(1, hash, ProtocolRevision) }, 0);
            Check(p.goopBaselineShapeRejects == 0 && p.goopBaselineAggregateRejects == 0,
                "unknown-only snapshot passes real wire validation");
            Time.unscaledTime = Time.realtimeSinceStartup = 10;
            p.TickGoopBaselineInstall();
            p.TickGoopBaselineWatchdog();
            bool stuck = p.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && p.GoopInstallQueued == 0 && !p.goopBaselineRequested
                && p.goopBaselineApplied == 0;
            Console.WriteLine("S4_UNKNOWN_ONLY stuck={0} expected={1} dropped={2} queued={3} requested={4} applied={5}",
                stuck, p.clientGoopBaselineInstallExpected, p.clientGoopBaselineInstallDropped,
                p.GoopInstallQueued, p.goopBaselineRequested, p.goopBaselineApplied);
            if (stuck) reproduced++;

            p = Client(true);
            cells = Raster();
            for (int i = 0; i < cells.Count; i++)
                cells[i] = new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot };
            hash = GoopWire.AggregateChunkHash(new List<GoopChunkHash> {
                new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                    partIndex = 0, partCount = 1, payloadHash = GoopWire.HashCells(cells) } });
            Feed(p, new List<byte[]> {
                GoopWire.BuildBaselineBegin(2, 1, 1, 1, cells.Count, ProtocolRevision),
                GoopWire.BuildChunk(2, 0, 1, 0, 0, 1, 1, cells.Count, OnePart(cells), ProtocolRevision),
                GoopWire.BuildBaselineEnd(2, hash, ProtocolRevision) }, 0);
            Check(p.goopBaselineShapeRejects == 0 && p.goopBaselineAggregateRejects == 0,
                "empty snapshot passes real wire validation");
            Time.unscaledTime = Time.realtimeSinceStartup = 10;
            p.TickGoopBaselineInstall();
            p.TickGoopBaselineWatchdog();
            stuck = p.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && p.goopBaselineApplied == 0;
            Console.WriteLine("S4_EMPTY stuck={0} phase={1} queued={2} applied={3}",
                stuck, p.clientGoopBaselinePhase, p.GoopInstallQueued, p.goopBaselineApplied);
            if (stuck) reproduced++;

            p = Client(true);
            List<byte[]> data = Snapshot(3, out hash);
            Feed(p, data, 0);
            int before = p.GoopInstallQueued;
            Feed(p, data, 0);
            int after = p.GoopInstallQueued;
            p.TickGoopBaselineInstall();
            bool duplicated = before == 2 && after == 4 && p.goopBaselineApplied == 1;
            Console.WriteLine("S4_REPEAT before={0} after={1} nativeWrites={2} resident={3} applied={4}",
                before, after, p.goopBaselineInstalledCells, Resident(), p.goopBaselineApplied);
            if (duplicated) reproduced++;

            EtgMultiplayerPlugin host = Host();
            data = Snapshot(4, out hash);
            host.Submit(4, 1, data, hash, 0);
            byte[] applied = GoopWire.BuildBaselineApplied(4, 1, 2, hash, ProtocolRevision);
            host.HandleGoopBaselineApplied(applied, new PeerHandle { id = 1 });
            Check(!host.goopBaselineSentAggregates.ContainsKey(4), "last receipt retires aggregate");
            // Model the existing reserve branch: it opens the cached datagrams without
            // calling RememberSentBaselineAggregate. The full SendGoopBaseline is not extracted.
            Check(host.baselineTransfers.TryOpen(new PeerHandle { id = 2 }, 2, 4, 1, data, 1),
                "cached snapshot can reopen for another peer");
            for (int i = 0; i < data.Count; i++) host.baselineTransfers.NoteAccepted(2, 1);
            host.HandleGoopBaselineApplied(applied, new PeerHandle { id = 2 });
            bool lostHash = host.baselineTransfers.IsUnconfirmed(2) && host.goopBaselineHalfReadyRejects == 1;
            Console.WriteLine("S4_CACHE_REOPEN unconfirmed={0} hashKnown={1} halfRejects={2}",
                host.baselineTransfers.IsUnconfirmed(2), host.goopBaselineSentAggregates.ContainsKey(4),
                host.goopBaselineHalfReadyRejects);
            if (lostHash) reproduced++;
            Console.WriteLine("S4_REPRODUCED {0}/4 (exit zero means defects observed, not product PASS)", reproduced);
            return reproduced == 4 ? 0 : 1;
        }
    }
    internal static class ReviewMain
    {
        private static int Main() { return EtgMultiplayerPlugin.ReviewCases(); }
    }
}
