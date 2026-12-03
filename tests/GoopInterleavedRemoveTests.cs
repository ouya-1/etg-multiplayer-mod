#if GOOP_REMOVE_ORDER
using System;
using UnityEngine;

namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        // #860 diagnostic only: Client/Receive/Op and all journal/build/apply/repair members
        // are the existing fixture or actual product spans selected by the runner. No product
        // ordering logic is copied here. Exists/Cells model fully overlapping native operations
        // at (1,1); partial geometry, multiple managers and the world grid are not covered.
        static void InterleavedRemoveTrace(string scenario, byte kind, string stage,
            EtgMultiplayerPlugin p, DeadlyDeadlyGoopManager m)
        {
            bool nativeExists, onFire;
            bool readable = p.GoopNativeCellState(m, new IntVector2(1, 1), out nativeExists, out onFire);
            Console.WriteLine("GOOP_INTERLEAVED_STATE scenario=" + scenario + " kind=" + kind + " stage=" + stage
                + " nativeCalls=" + m.Calls.Count + " order=" + string.Join(",", m.Calls)
                + " exists=" + m.Exists + " cells=" + m.Cells.Count
                + " nativeReadable=" + readable + " nativeExists=" + nativeExists + " onFire=" + onFire
                + " applied1=" + p.IsGoopOpApplied(1) + " applied2=" + p.IsGoopOpApplied(2)
                + " applied3=" + p.IsGoopOpApplied(3) + " applied4=" + p.IsGoopOpApplied(4)
                + " prefix=" + p.appliedGoopOpPrefix + " unresolved=" + string.Join(",", p.goopUnresolvedOpIds)
                + " cut=" + p.GoopCut() + " appliedMax=" + p.goopCutApplied
                + " nextExpected=" + p.goopNextExpectedOpId + " repairPending=" + p.goopRepairPending
                + " baselineRequested=" + p.goopBaselineRequested + " duplicates=" + p.goopReplayDuplicates
                + " applyFaults=" + p.goopOpApplyFaults + " cellFaults=" + p.goopCellFaults);
        }

        static void InterleavedRemoveCases()
        {
            Console.WriteLine("GOOP_INTERLEAVED_MODEL fully-overlapping Exists/Cells native boundary; "
                + "partialGeometry=false multiManager=false worldGrid=false productFix=false");
            foreach (byte remove in new byte[] { GoopWire.OpRemoveCircle, GoopWire.OpRemoveCell,
                GoopWire.OpForceClearCell })
            {
                byte add = remove == GoopWire.OpRemoveCircle ? GoopWire.OpCircle : GoopWire.OpAddCell;
                EtgMultiplayerPlugin p = Client();
                DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.hosting = true; host.goopDefinitions.Add(m.goopDefinition);
                if (add == GoopWire.OpCircle)
                {
                    GoopRecord(host, m, add, 1, 1, 2, 0, 0, GoopWire.SourceCauseNone, false);
                    GoopRecord(host, m, remove, 1, 1, 2, 0, 0, GoopWire.SourceCauseNone, false);
                    GoopRecord(host, m, add, 1, 1, 2, 0, 0, GoopWire.SourceCauseNone, false);
                }
                else
                {
                    GoopRecordCell(host, m, add, 1, 1, .5f);
                    GoopRecordCell(host, remove == GoopWire.OpForceClearCell ? null : m, remove, 1, 1, 0);
                    GoopRecordCell(host, m, add, 1, 1, .5f);
                }
                Check(host.goopJournal.Count == 3 && host.goopBatch.Count == 3
                    && host.goopJournal[0].opId == 1 && host.goopJournal[0].op == add
                    && host.goopJournal[1].opId == 2 && host.goopJournal[1].op == remove
                    && host.goopJournal[2].opId == 3 && host.goopJournal[2].op == add,
                    "actual journal records Add1/Remove2/Add3 kind=" + remove);
                uint sequence; System.Collections.Generic.List<GoopOpWire> wire; GoopWireError error;
                byte[] replay = host.BuildGoopOps(host.goopJournal, 0, 2, 1, true);
                bool decoded = GoopWire.TryReadOps(replay, ProtocolRevision, 1, out sequence, out wire, out error);
                Check(decoded && sequence == 1 && wire.Count == 2 && wire[0].opId == 1 && wire[0].kind == add
                    && wire[1].opId == 2 && wire[1].kind == remove
                    && wire[0].remainingTicks == GoopWire.EternalRemainingTicks
                    && wire[1].remainingTicks == GoopWire.EternalRemainingTicks,
                    "actual replay retains original eternal Add1/Remove2 kind=" + remove);

                // TARGET: the newer Add3 really enters before older replay closes the holes.
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 1, 1, 2, false));
                InterleavedRemoveTrace("target", remove, "liveRemove2", p, m);
                Check(m.Calls.Count == 0 && !m.Exists && m.Cells.Count == 0
                    && !p.IsGoopOpApplied(1) && !p.IsGoopOpApplied(2) && !p.IsGoopOpApplied(3)
                    && p.appliedGoopOpPrefix == 0 && p.GoopCut() == 0
                    && p.goopUnresolvedOpIds.Count == 2 && p.goopUnresolvedOpIds.Contains(1)
                    && p.goopUnresolvedOpIds.Contains(2) && p.goopRepairPending,
                    "target early Remove2 waits with both holes kind=" + remove);
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 3, false));
                InterleavedRemoveTrace("target", remove, "liveAdd3", p, m);
                bool nativeExists, onFire;
                Check(m.Calls.Count == 1 && m.Calls[0] == add && m.Exists
                    && p.GoopNativeCellState(m, new IntVector2(1, 1), out nativeExists, out onFire) && nativeExists
                    && p.IsGoopOpApplied(3) && !p.IsGoopOpApplied(1) && !p.IsGoopOpApplied(2)
                    && p.appliedGoopOpPrefix == 0 && p.GoopCut() == 0 && p.goopCutApplied == 3
                    && p.goopUnresolvedOpIds.Count == 2 && p.goopUnresolvedOpIds.Contains(1)
                    && p.goopUnresolvedOpIds.Contains(2) && p.goopRepairPending,
                    "target Add3 is native-live while older holes remain kind=" + remove);
                p.ReceiveAndDrain(replay);
                InterleavedRemoveTrace("target", remove, "replayAdd1Remove2", p, m);
                Check(p.IsGoopOpApplied(1) && p.IsGoopOpApplied(2) && p.IsGoopOpApplied(3)
                    && p.appliedGoopOpPrefix == 3 && p.GoopCut() == 3 && p.goopUnresolvedOpIds.Count == 0
                    && !p.goopRepairPending && !p.goopBaselineRequested,
                    "target bookkeeping only: prefix/cut 3 is not terrain acceptance kind=" + remove);
                int beforeDuplicate = m.Calls.Count;
                long duplicates = p.goopReplayDuplicates;
                // A fresh live datagram sequence exercises op-id deduplication, not the stale filter.
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 4, false));
                InterleavedRemoveTrace("target", remove, "duplicateAdd3", p, m);
                Check(m.Calls.Count == beforeDuplicate && p.goopReplayDuplicates == duplicates + 1
                    && p.IsGoopOpApplied(3) && p.appliedGoopOpPrefix == 3 && p.GoopCut() == 3
                    && p.goopUnresolvedOpIds.Count == 0,
                    "target duplicate Add3 cannot add a native call kind=" + remove);
                bool terrainPresent = m.Exists && m.Cells.ContainsKey(new IntVector2(1, 1));
                Check(terrainPresent, "TARGET kind=" + remove + " expecting-new-terrain");
                if (!terrainPresent)
                    Console.Error.WriteLine("TARGET kind=" + remove
                        + " expecting-new-terrain error=older-replay-erased-newer-Add3");

                // Independent control: normal Add1 -> Remove2 -> Add3 and then Remove4.
                p = Client(); m = DeadlyDeadlyGoopManager.Current;
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 0, 1, 1, false));
                InterleavedRemoveTrace("in-order", remove, "liveAdd1", p, m);
                Check(m.Calls.Count == 1 && m.Calls[0] == add && m.Exists && p.IsGoopOpApplied(1)
                    && p.appliedGoopOpPrefix == 1 && p.GoopCut() == 1 && p.goopUnresolvedOpIds.Count == 0,
                    "in-order Add1 creates native terrain kind=" + remove);
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 1, 1, 2, false));
                InterleavedRemoveTrace("in-order", remove, "liveRemove2", p, m);
                Check(m.Calls.Count == 2 && m.Calls[1] == remove && !m.Exists && m.Cells.Count == 0
                    && p.IsGoopOpApplied(2) && p.appliedGoopOpPrefix == 2 && p.GoopCut() == 2
                    && p.goopUnresolvedOpIds.Count == 0,
                    "in-order Remove2 removes native terrain kind=" + remove);
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 3, false));
                InterleavedRemoveTrace("in-order", remove, "liveAdd3", p, m);
                Check(m.Calls.Count == 3 && m.Calls[0] == add && m.Calls[1] == remove && m.Calls[2] == add
                    && m.Exists && m.Cells.ContainsKey(new IntVector2(1, 1))
                    && p.IsGoopOpApplied(1) && p.IsGoopOpApplied(2) && p.IsGoopOpApplied(3)
                    && p.appliedGoopOpPrefix == 3 && p.GoopCut() == 3 && p.goopUnresolvedOpIds.Count == 0
                    && !p.goopRepairPending,
                    "in-order Add3 restores native terrain kind=" + remove);
                duplicates = p.goopReplayDuplicates;
                p.Receive(4, false, Op(3, add));
                InterleavedRemoveTrace("in-order", remove, "duplicateAdd3", p, m);
                Check(m.Calls.Count == 3 && m.Exists && p.goopReplayDuplicates == duplicates + 1,
                    "in-order duplicate Add3 has no extra native entry kind=" + remove);
                p.Receive(5, false, Op(4, remove));
                InterleavedRemoveTrace("in-order", remove, "normalRemove4", p, m);
                Check(m.Calls.Count == 4 && m.Calls[3] == remove && !m.Exists && m.Cells.Count == 0
                    && p.IsGoopOpApplied(4) && p.appliedGoopOpPrefix == 4 && p.GoopCut() == 4
                    && p.goopUnresolvedOpIds.Count == 0 && !p.goopRepairPending,
                    "normal Remove4 can delete newer Add3 terrain kind=" + remove);

                // Independent #848 control: repair Add1/Remove2 before admitting the new Add3.
                p = Client(); m = DeadlyDeadlyGoopManager.Current;
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 1, 1, 2, false));
                InterleavedRemoveTrace("repair848", remove, "liveRemove2", p, m);
                Check(m.Calls.Count == 0 && !p.IsGoopOpApplied(2) && p.appliedGoopOpPrefix == 0
                    && p.GoopCut() == 0 && p.goopUnresolvedOpIds.Count == 2
                    && p.goopUnresolvedOpIds.Contains(1) && p.goopUnresolvedOpIds.Contains(2) && p.goopRepairPending,
                    "848 control early Remove2 waits for Add1 kind=" + remove);
                p.ReceiveAndDrain(replay);
                InterleavedRemoveTrace("repair848", remove, "replayAdd1Remove2", p, m);
                Check(m.Calls.Count == 2 && m.Calls[0] == add && m.Calls[1] == remove && !m.Exists
                    && m.Cells.Count == 0 && p.IsGoopOpApplied(1) && p.IsGoopOpApplied(2)
                    && p.appliedGoopOpPrefix == 2 && p.GoopCut() == 2 && p.goopUnresolvedOpIds.Count == 0
                    && !p.goopRepairPending && !p.goopBaselineRequested,
                    "848 control repairs creation before removal kind=" + remove);
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 3, false));
                InterleavedRemoveTrace("repair848", remove, "liveAdd3", p, m);
                Check(m.Calls.Count == 3 && m.Calls[2] == add && m.Exists
                    && m.Cells.ContainsKey(new IntVector2(1, 1)) && p.IsGoopOpApplied(3)
                    && p.appliedGoopOpPrefix == 3 && p.GoopCut() == 3 && p.goopUnresolvedOpIds.Count == 0
                    && !p.goopRepairPending,
                    "848 control accepts Add3 after older repair kind=" + remove);
                duplicates = p.goopReplayDuplicates;
                p.Receive(4, false, Op(3, add));
                InterleavedRemoveTrace("repair848", remove, "duplicateAdd3", p, m);
                Check(m.Calls.Count == 3 && m.Exists && p.goopReplayDuplicates == duplicates + 1,
                    "848 control duplicate Add3 has no extra native entry kind=" + remove);
            }
        }
    }
}
#endif
