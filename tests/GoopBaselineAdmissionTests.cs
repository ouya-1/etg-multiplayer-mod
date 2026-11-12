using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Reuse the complete S3 native-map/clock/catalog doubles and the unchanged product
        // Prepare/Encode/Finalize and receiver/install slices. Marking id 21 below is an
        // explicit metadata boundary, NOT a live Flush/ApplyGoopOp simulation or tail proof.
        internal static void AdmissionPreparedCut()
        {
            EtgMultiplayerPlugin host = Client(true);
            host.hosting = true;
            host.IsClient = false;
            host.nextGoopOpId = 21;
            DeadlyDeadlyGoopManager source = DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[0]];
            source.Cells[new IntVector2(0, 0)] =
                new GoopNativeCell { occupied = true, remainingLifespan = 10 };
            host.SendGoopBaseline(null, true);
            Check(host.openedSnapshot.Count >= 3, "actual staged host produced Begin/Chunk/End");
            List<byte[]> snapshot = new List<byte[]>(host.openedSnapshot);
            ulong cut = GoopWire.ReadUInt64(snapshot[0], 28);
            Check(cut == 20, "actual Prepare fixed N=20 before Encode/Finalize");

            EtgMultiplayerPlugin client = Client(true);
            for (ulong id = 1; id <= 10; id++) client.MarkGoopOpApplied(id);
            client.NoteGoopUnresolved(11, true);
            client.MarkGoopOpApplied(21);
            Check(client.appliedGoopOpPrefix == 10 && client.goopCutApplied == 21
                && client.goopUnresolvedOpIds.Contains(11), "P=10 <= N=20 < M=21 with a real tracked hole");
            client.goopBaselineRequested = true;
            DeadlyDeadlyGoopManager target = DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[0]];
            // This extra is a native-map double input; it is not claimed to be a live op.
            IntVector2 extra = new IntVector2(88, 88);
            target.Cells[extra] = new GoopNativeCell { occupied = true };
            client.HandleGoopBaselineBegin(snapshot[0]);
            Console.WriteLine("ADMISSION P={0} N={1} M={2} holes={3} beginAccepted={4} stale={5}",
                client.appliedGoopOpPrefix, cut, client.goopCutApplied,
                client.goopUnresolvedOpIds.Count, client.clientGoopBaselineId != 0,
                client.goopBaselineStaleDrops);
            if (client.clientGoopBaselineId == 0)
                throw new Exception("TARGET obsolete-highest-gate-rejected-P<=N<M");
            Feed(client, snapshot, 1);
            for (int tick = 0; tick < 40 && client.clientGoopBaselinePhase != GoopBaselinePhaseIdle; tick++)
                client.TickGoopBaselineInstall();
            Check(client.goopBaselineApplied == 1 && client.clientGoopBaselinePhase == GoopBaselinePhaseIdle,
                "accepted cut installed through actual report barrier");
            Check(target.Cells.Count == 1 && target.Cells.Contains(new IntVector2(0, 0))
                && !target.Cells.Contains(extra), "actual install kept snapshot cell and swept modeled extra");
            Check(client.appliedGoopOpPrefix == 20 && client.goopCutApplied == 20
                && client.goopNextExpectedOpId == 21 && client.goopUnresolvedOpIds.Count == 0
                && client.appliedGoopOpIds.Count == 0 && !client.IsGoopOpApplied(21)
                && client.goopRepairPending, "Publish reset windows/holes and armed tail without proving delivery");
            Console.WriteLine("INSTALL P={0} M={1} expected={2} holes={3} occupancy={4} tailPending={5}",
                client.appliedGoopOpPrefix, client.goopCutApplied, client.goopNextExpectedOpId,
                client.goopUnresolvedOpIds.Count, target.Cells.Count, client.goopRepairPending);
        }

        internal static void AdmissionControls()
        {
            EtgMultiplayerPlugin lower = Client(true);
            for (ulong id = 1; id <= 10; id++) lower.MarkGoopOpApplied(id);
            lower.HandleGoopBaselineBegin(SnapshotCut(20, 9)[0]);
            Check(lower.clientGoopBaselineId == 0 && lower.goopBaselineStaleDrops == 1,
                "true lower cut N<P remains rejected");
            Console.WriteLine("PASS true-lowercut");

            EtgMultiplayerPlugin older = Client(true);
            older.HandleGoopBaselineBegin(SnapshotCut(20, 42)[0]);
            older.HandleGoopBaselineBegin(SnapshotCut(19, 42)[0]);
            Check(older.clientGoopBaselineId == 20 && older.goopBaselineStaleDrops == 1,
                "older baseline id remains rejected");
            Console.WriteLine("PASS older-baseline-id");

            EtgMultiplayerPlugin shape = Client(true);
            shape.HandleGoopBaselineBegin(SnapshotCut(20, 42)[0]);
            shape.HandleGoopBaselineBegin(SnapshotCut(20, 99)[0]);
            Check(shape.clientGoopBaselineId == 20 && shape.clientGoopBaselineOpCut == 42
                && shape.goopBaselineShapeRejects == 1, "same-id changed cut remains rejected");
            Console.WriteLine("PASS same-id-shape");

            EtgMultiplayerPlugin installed = Client(true);
            List<byte[]> original = SnapshotCut(20, 42);
            Feed(installed, original, 0);
            for (int tick = 0; tick < 40 && installed.clientGoopBaselinePhase != GoopBaselinePhaseIdle; tick++)
                installed.TickGoopBaselineInstall();
            Check(installed.goopBaselineApplied == 1 && installed.appliedGoopOpPrefix == 42,
                "previous installed cut reached actual publication");
            Feed(installed, SnapshotCut(21, 41), 0);
            installed.TickGoopBaselineInstall();
            Check(installed.goopBaselineApplied == 1 && installed.appliedGoopOpPrefix == 42
                && installed.goopBaselineStaleDrops > 0, "previous installed cut protects against a newer-id lower cut");
            Console.WriteLine("PASS previous-installed-cut");
            int occupancy = Resident();
            Feed(installed, original, 0);
            installed.TickGoopBaselineInstall();
            Check(installed.goopBaselineApplied == 1 && Resident() == occupancy
                && installed.GoopInstallQueued == 0 && installed.appliedGoopOpPrefix == 42,
                "duplicate completed baseline neither duplicates terrain nor republishes");
            Console.WriteLine("PASS duplicate-completed-baseline");

            EtgMultiplayerPlugin saturated = Client(true);
            for (ulong id = 1; id <= (ulong)GoopUnresolvedCapacity; id++)
                saturated.NoteGoopUnresolved(id, true);
            saturated.MarkGoopOpApplied((ulong)GoopUnresolvedCapacity + 40UL);
            Check(saturated.goopUnresolvedOpIds.Count == GoopUnresolvedCapacity
                && saturated.appliedGoopOpPrefix == 0,
                "actual unresolved list saturated without inventing a converged prefix");
            saturated.goopBaselineRequested = true;
            Feed(saturated, SnapshotCut(30, 20), 0);
            for (int tick = 0; tick < 40 && saturated.clientGoopBaselinePhase != GoopBaselinePhaseIdle; tick++)
                saturated.TickGoopBaselineInstall();
            Check(saturated.goopBaselineApplied == 1 && saturated.appliedGoopOpPrefix == 20
                && saturated.goopCutApplied == 20 && saturated.goopNextExpectedOpId == 21
                && saturated.goopUnresolvedOpIds.Count == 0 && Resident() == 2,
                "saturated holes reset only after actual snapshot terrain installed");
            Console.WriteLine("PASS saturated-holes-install occupancy={0} P={1} expected={2}",
                Resident(), saturated.appliedGoopOpPrefix, saturated.goopNextExpectedOpId);
        }
    }

    internal static class GoopBaselineAdmissionMain
    {
        private static int Main()
        {
            Console.WriteLine("BOUNDARY S3 native maps, clock, allocation/catalog and sender acceptance are doubles; actual host cut and receiver/install methods are slices");
            Console.WriteLine("NOTRUN actual-live-Flush/Encode/client-Apply; host-tail-request/start/drain/send/client-replay; settled/evicted-marker terrain; Unity/VFX/pixels/Steam");
            try
            {
                EtgMultiplayerPlugin.AdmissionPreparedCut();
            }
            catch (Exception error)
            {
                Console.WriteLine("FAIL prepared-cut-admission-install " + error);
                Console.WriteLine("NOTRUN remaining-controls (first case stopped)");
                return 1;
            }
            Console.WriteLine("PASS prepared-cut-admission-install");
            try
            {
                EtgMultiplayerPlugin.AdmissionControls();
            }
            catch (Exception error)
            {
                Console.WriteLine("FAIL admission-controls " + error);
                return 1;
            }
            Console.WriteLine("GOOP853_ADMISSION passed; full Issue853 NOTRUN");
            return 0;
        }
    }
}
