using System;
using System.Collections.Generic;
using EtgMultiplayer;

namespace EtgMultiplayerTests
{
    public static class Batch1GoopRecoveryTests
    {
        private static int checks;
        private static int failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition)
            {
                failures++;
                Console.WriteLine("FAIL " + name);
            }
        }

        private static GoopOpWire MakeOp(ulong opId, byte kind, float ax, float ay, float bx)
        {
            GoopOpWire op = new GoopOpWire();
            op.opId = opId;
            op.tick = 1u;
            op.remainingTicks = GoopWire.EternalRemainingTicks;
            op.definitionIndex = 0;
            op.sourceCauseId = GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone);
            op.kind = kind;
            op.ax = ax;
            op.ay = ay;
            op.bx = bx;
            op.by = 0f;
            op.cx = 0f;
            return op;
        }

        private static void TestBug01GoopCellDomainsAndDiagnostics()
        {
            byte rev = WireProtocol.Revision;
            // Sub-cell ops (AddCell/RemoveCell/IgniteCell): +/- 16384 valid (x=4322 -> world 1080.5)
            byte[] addHigh = GoopWire.BuildOps(new List<GoopOpWire> { MakeOp(101UL, GoopWire.OpAddCell, 4322f, -16384f, 0.5f) }, 1u, 1u, false, rev);
            GoopWireError err;
            byte kind;
            ulong opId;
            float ax, ay;
            Check(GoopWire.ValidateOpsRange(addHigh, 0, addHigh.Length, rev, 4, out err, out kind, out opId, out ax, out ay)
                && err == GoopWireError.None, "b01-add-subcell-4322-and-16384-valid");

            byte[] remHigh = GoopWire.BuildOps(new List<GoopOpWire> { MakeOp(102UL, GoopWire.OpRemoveCell, 16384f, 4322f, 0f) }, 2u, 1u, false, rev);
            Check(GoopWire.ValidateOpsRange(remHigh, 0, remHigh.Length, rev, 4, out err, out kind, out opId, out ax, out ay)
                && err == GoopWireError.None, "b01-remove-subcell-16384-valid");

            byte[] ignHigh = GoopWire.BuildOps(new List<GoopOpWire> { MakeOp(103UL, GoopWire.OpIgniteCell, -16384f, 5000f, 0f) }, 3u, 1u, false, rev);
            Check(GoopWire.ValidateOpsRange(ignHigh, 0, ignHigh.Length, rev, 4, out err, out kind, out opId, out ax, out ay)
                && err == GoopWireError.None, "b01-ignite-subcell-16384-valid");

            // Sub-cell > 16384 rejected with exact diagnostic fields
            byte[] addOob = GoopWire.BuildOps(new List<GoopOpWire> { MakeOp(104UL, GoopWire.OpAddCell, 16385f, 12f, 0.25f) }, 4u, 1u, false, rev);
            Check(!GoopWire.ValidateOpsRange(addOob, 0, addOob.Length, rev, 4, out err, out kind, out opId, out ax, out ay)
                && err == GoopWireError.AreaOutOfRange
                && kind == GoopWire.OpAddCell && opId == 104UL && ax == 16385f && ay == 12f,
                "b01-add-subcell-16385-rejected-with-exact-diag");

            // ForceClearCell stays +/- 4096 (whole tile units)
            byte[] fcOk = GoopWire.BuildOps(new List<GoopOpWire> { MakeOp(105UL, GoopWire.OpForceClearCell, 4096f, -4096f, 0f) }, 5u, 1u, false, rev);
            Check(GoopWire.ValidateOpsRange(fcOk, 0, fcOk.Length, rev, 4, out err, out kind, out opId, out ax, out ay)
                && err == GoopWireError.None, "b01-force-clear-4096-valid");

            byte[] fcOob = GoopWire.BuildOps(new List<GoopOpWire> { MakeOp(106UL, GoopWire.OpForceClearCell, 4322f, 8f, 0f) }, 6u, 1u, false, rev);
            Check(!GoopWire.ValidateOpsRange(fcOob, 0, fcOob.Length, rev, 4, out err, out kind, out opId, out ax, out ay)
                && err == GoopWireError.AreaOutOfRange
                && kind == GoopWire.OpForceClearCell && opId == 106UL && ax == 4322f && ay == 8f,
                "b01-force-clear-4322-rejected-with-exact-diag");

            // IsGeometryValid parity for cell kinds
            Check(GoopWire.IsGeometryValid(GoopWire.OpAddCell, 16384f, -16384f, 0.5f, 0f, 0f), "b01-geom-add-subcell-16384-valid");
            Check(!GoopWire.IsGeometryValid(GoopWire.OpAddCell, 16385f, 0f, 0.5f, 0f, 0f), "b01-geom-add-subcell-16385-invalid");
            Check(GoopWire.IsGeometryValid(GoopWire.OpForceClearCell, 4096f, -4096f, 0f, 0f, 0f), "b01-geom-force-clear-4096-valid");
            Check(!GoopWire.IsGeometryValid(GoopWire.OpForceClearCell, 4097f, 0f, 0f, 0f, 0f), "b01-geom-force-clear-4097-invalid");
        }

        private static void TestBug05BaselineRefusedReceiptAndTracker()
        {
            byte rev = WireProtocol.Revision;
            byte[] refusedPkt = GoopWire.BuildBaselineRefused(77u, 3, 0xCAFEBABEu, rev);
            uint id, hash;
            ushort floor;
            int cells;
            GoopWireError err;
            Check(GoopWire.ValidateShape(refusedPkt, rev), "b05-refused-packet-passes-validate-shape");
            Check(GoopWire.ValidateBaselineApplied(refusedPkt, rev, out id, out floor, out cells, out hash, out err)
                && err == GoopWireError.None
                && id == 77u && floor == 3 && cells == GoopWire.BaselineRefusedCells && hash == 0xCAFEBABEu
                && GoopWire.IsBaselineRefusedCells(cells),
                "b05-refused-packet-roundtrip-sentinel");

            // Negative values below -1 must still be rejected
            byte[] badNeg = GoopWire.BuildBaselineApplied(77u, 3, -2, 0xCAFEBABEu, rev);
            Check(!GoopWire.ValidateBaselineApplied(badNeg, rev, out id, out floor, out cells, out hash, out err)
                && err == GoopWireError.BadRequest, "b05-cells-minus-2-still-rejected");

            // Normal cells=0 applied is NOT refused
            byte[] okApplied = GoopWire.BuildBaselineApplied(77u, 3, 0, 0xCAFEBABEu, rev);
            Check(GoopWire.ValidateBaselineApplied(okApplied, rev, out id, out floor, out cells, out hash, out err)
                && !GoopWire.IsBaselineRefusedCells(cells), "b05-applied-zero-cells-not-refused");

            // BaselineTransferTracker: NoteRefused frees the peer slot immediately without counting AppliedReports
            FrameWorkGovernor gov = new FrameWorkGovernor();
            BaselineTransferTracker tracker = new BaselineTransferTracker(gov);
            PeerHandle peer1 = new PeerHandle { id = 101 };
            PeerHandle peer2 = new PeerHandle { id = 102 };
            List<byte[]> dgrams = new List<byte[]> { new byte[128], new byte[128] };

            Check(tracker.TryOpen(peer1, 1, 50u, 2, dgrams, 10.0, 36), "b05-tracker-open-transfer");
            tracker.NoteAccepted(1, 10.1);
            tracker.NoteAccepted(1, 10.2);
            Check(tracker.IsUnconfirmed(1), "b05-tracker-unconfirmed-after-send");
            Check(!tracker.CanOpen(peer1, 1, 2), "b05-tracker-blocks-reopen-while-unconfirmed");

            // Stale transferId or wrong peer must not retire the live transfer
            Check(!tracker.NoteRefused(peer1, 1, 49u, 2), "b05-tracker-rejects-wrong-transfer-id");
            Check(!tracker.NoteRefused(peer2, 1, 50u, 2), "b05-tracker-rejects-wrong-peer");
            Check(!tracker.CanOpen(peer1, 1, 2), "b05-tracker-still-blocked-after-stale-refusal");

            // Matching refusal immediately retires slot and increments RefusedReports, NOT AppliedReports
            Check(tracker.NoteRefused(peer1, 1, 50u, 2), "b05-tracker-accepts-matching-refusal");
            Check(tracker.RefusedReports == 1L && tracker.AppliedReports == 0L, "b05-tracker-separates-refused-from-applied");
            Check(tracker.CanOpen(peer1, 1, 2), "b05-tracker-immediately-reopenable-after-refusal");
            Check(tracker.TryOpen(peer1, 1, 51u, 2, dgrams, 10.5, 36), "b05-tracker-reopens-immediately-without-30s-wait");
        }

        private static void TestBug06TimedOutFloorGate()
        {
            Guid wire1 = Guid.NewGuid();
            Guid wire2 = Guid.NewGuid();
            EtgMultiplayerPlugin.TimedOutFloorGate gate = new EtgMultiplayerPlugin.TimedOutFloorGate();

            // Initially inactive
            Check(!gate.ShouldSuppressAndUpdate(100u, 8, wire1), "b06-inactive-gate-allows");

            // Arm on timed-out (epoch=100, gen=8, wire1)
            gate.Arm(100u, 8, wire1);
            Check(gate.active, "b06-gate-armed");

            // Same (epoch, gen, wire) suppressed repeatedly
            Check(gate.ShouldSuppressAndUpdate(100u, 8, wire1), "b06-same-epoch-gen-suppressed-1");
            Check(gate.ShouldSuppressAndUpdate(100u, 8, wire1), "b06-same-epoch-gen-suppressed-2");
            // Older generation in same epoch also suppressed without clearing
            Check(gate.ShouldSuppressAndUpdate(100u, 7, wire1), "b06-older-gen-same-epoch-suppressed");
            // Older/stale epoch (e.g. delayed E-1 packet) must also be suppressed WITHOUT clearing gate
            Check(gate.ShouldSuppressAndUpdate(99u, 1, wire1), "b06-stale-older-epoch-suppressed");
            Check(gate.active, "b06-gate-remains-active-after-suppression");
            Check(gate.ShouldSuppressAndUpdate(100u, 8, wire1), "b06-same-epoch-still-suppressed-after-stale-epoch");

            // Newer generation in same epoch clears gate and allows
            Check(!gate.ShouldSuppressAndUpdate(100u, 9, wire1), "b06-newer-gen-clears-and-allows");
            Check(!gate.active, "b06-gate-cleared-after-newer-gen");

            // New epoch (e.g. new run started in foyer) clears gate and allows
            gate.Arm(100u, 8, wire1);
            Check(!gate.ShouldSuppressAndUpdate(101u, 1, wire1), "b06-new-epoch-clears-and-allows");
            Check(!gate.active, "b06-gate-cleared-after-new-epoch");

            // New wire session (reconnect / different room) clears gate and allows even same epoch/gen
            gate.Arm(100u, 8, wire1);
            Check(!gate.ShouldSuppressAndUpdate(100u, 8, wire2), "b06-new-wire-session-clears-and-allows");
            Check(!gate.active, "b06-gate-cleared-after-wire-change");
        }

        public static int Main()
        {
            TestBug01GoopCellDomainsAndDiagnostics();
            TestBug05BaselineRefusedReceiptAndTracker();
            TestBug06TimedOutFloorGate();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
