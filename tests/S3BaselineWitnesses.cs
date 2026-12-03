using System;
using System.Collections;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // ---------------------------------------------------------------------------
    // S3 baseline witnesses: S3-01 (install completion / Applied gate),
    // S3-03 (sent-aggregate history vs live transfers) and S3-04 (assembly
    // watchdog).  Run through tests/test_s3_baseline.ps1.
    //
    // Only game/environment boundaries are doubles: the Unity clock, the goop
    // definition objects, the native cell write, the world send and the plugin
    // log.  The runner extracts the product's baseline receive path, install
    // ledger, wire verification, queue helpers and sent-aggregate bookkeeping
    // verbatim and compiles them against these doubles, so every decision under
    // test (validation, conversion, install bookkeeping, Applied emission,
    // watchdog, aggregate retirement) is product code.
    //
    // Without -PostFix the nine cases below reproduce the third-round review's
    // contracts (C301/C302/C303 controls pass, R301/R302/R303 defect cases report
    // the documented FAIL).  With -PostFix the runner defines POST_FIX, adds the
    // positive cases that only a corrected implementation can satisfy, and all
    // nine defect cases must turn into passes.
    // ---------------------------------------------------------------------------
    internal static class Time { internal static float unscaledTime, realtimeSinceStartup; internal static int frameCount; }
    internal struct IntVector2
    {
        internal int x, y;
        internal IntVector2(int x, int y) { this.x = x; this.y = y; }
    }
    internal sealed class GoopDefinition { internal string name; }
    internal sealed class CompatCustomGoopRegistry
    {
        internal static bool IsWireKey(string name) { return false; }
        internal bool MatchesWireIdentity(GoopDefinition definition, string name, ulong hash) { return false; }
    }
    internal sealed class GameObjectStub { internal bool activeInHierarchy = true; }
    internal sealed class DeadlyDeadlyGoopManager
    {
        internal sealed class FixtureCells : Dictionary<IntVector2, object>
        {
            internal bool Contains(IntVector2 cell) { return ContainsKey(cell); }
        }
        internal readonly FixtureCells Cells = new FixtureCells();
        internal readonly GameObjectStub gameObject = new GameObjectStub();
        internal GoopDefinition goopDefinition;
        // S3-01 boundary: the next restore answers "I wrote one cell fewer than you
        // handed me".  That is the native adapter's own partial-write answer, not a
        // fixture-invented failure, and the install gate must not publish on it.
        internal bool partialWriteOnce;
        internal static readonly Dictionary<GoopDefinition, DeadlyDeadlyGoopManager> Managers =
            new Dictionary<GoopDefinition, DeadlyDeadlyGoopManager>();
        internal static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition definition)
        {
            DeadlyDeadlyGoopManager manager;
            return Managers.TryGetValue(definition, out manager) ? manager : null;
        }
        internal int GetInstanceID() { return GetHashCode(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly HashSet<int> goopCellCreations = new HashSet<int>();
#if TYPED_GOOP_ADAPTER
        private static readonly IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
#endif
        // H2 (#252b): the budgeted manifest sweep keeps the legacy authoritative batch's native
        // install-flag semantics (effects during removals attributed to the install); this is the
        // adapter boundary flag the extracted Baseline code now toggles around its removes.
        private bool IsClient = true, sessionStarted = true, pendingStartSeen, applyingNetworkGoop,
            goopNativeInstalling;
        private uint sessionEpoch = 1;
        private int myFloor = 1;
        // T2 (#252b): boundary value for the extracted GoopTransferFloor property.  hosting is
        // declared by the sender fixture (S3GoopSenderTests.cs) and stays false for clients, so
        // GoopTransferFloor == myFloor in every witness case - the #253 property behaves as before.
        private int hostFloorCounter = 1;
        private object clientLoadingFloor;
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private long goopUnknownDefinitions, goopBaselineUnknownLogged;
        private long goopDefinitionOverflow;
        private bool verboseLogs, perfReportAlways;
        private bool goopBaselineRequested, goopRepairPending, goopRepairExhausted;
        private int goopRepairStalls, goopRepairAttempts;
        private float goopBaselineRequestedAt;
        private string goopRepairReason = "";
        // R1 witness boundaries: the definition-table generation (invalidates the per-claim
        // definition cache) and an injectable GC counter so a GC frame is reproducible.
        private long goopDefinitionTablesReceived;
        private static int goopBaselineGcStub;
        private static int GoopBaselineGcCount() { return goopBaselineGcStub; }
        private readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        private ulong appliedGoopOpPrefix, goopCutApplied, goopNextExpectedOpId = 1;
        private readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        private readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private PeerHandle manualPeer = new PeerHandle { id = 100 };
        // #256 (sisyphus approved, pure addition): the staged host cut reads the peer's
        // incarnation tag and the settle-band start from the connection; the witness double declares
        // them so the extracted production text compiles unchanged instead of being rewritten.
        private sealed class Peer { internal int assignedSlot; internal Guid incarnationId; internal ulong goopBandFirst; }
        private readonly List<byte[]> sent = new List<byte[]>();
        private Action restoreObserver;
        // R2 (A4/A5): per-batch and per-cell native-boundary counters, plus a clock hook the
        // sweep-budget case uses to make one remove unit cost a known number of ms.
        private Action removeObserver;
        private int goopNativeRestoreBatches, goopNativeCollectCalls, goopNativeRemoveCalls, goopNativeMapCalls;
        // R5: counts restore calls that take the authoritative+sweepExtras branch (the only one
        // that can remove world cells).  The warm-up empty batch must never enter it.
        private int goopNativeSweepBatches;

        private void LogBoth(string text) { }
        private CompatCustomGoopRegistry ActiveCustomGoops() { return new CompatCustomGoopRegistry(); }
        // R1 (A3): counts per-cell fingerprint work; the per-claim definition cache must keep
        // this at the number of distinct definitionIndex values, not the number of cells.
        private static int goopDefinitionFingerprintCalls;
        private static ulong GoopDefinitionFingerprint(GoopDefinition definition)
        {
            goopDefinitionFingerprintCalls++;
            return 1;
        }
        private GoopDefinition ResolveGoopDefinition(string name)
        {
            foreach (GoopDefinition d in goopDefinitions) if (d != null && d.name == name) return d;
            return null;
        }
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> positions,
            List<GoopNativeCell> cells, bool authoritative, int x, int y, HashSet<IntVector2> keep)
        {
            return GoopNativeRestoreBatch(manager, positions, cells, authoritative, x, y, keep, true);
        }
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> positions,
            List<GoopNativeCell> cells, bool authoritative, int x, int y, HashSet<IntVector2> keep,
            bool sweepExtras)
        {
            if (restoreObserver != null) restoreObserver();
            goopNativeRestoreBatches++;
            HashSet<IntVector2> unique = new HashSet<IntVector2>(positions);
            if (authoritative && sweepExtras && !manager.partialWriteOnce)
            {
                goopNativeSweepBatches++;
                List<IntVector2> remove = new List<IntVector2>();
                foreach (IntVector2 cell in manager.Cells.Keys)
                    if (!unique.Contains(cell) && (keep == null || !keep.Contains(cell))) remove.Add(cell);
                foreach (IntVector2 cell in remove) manager.Cells.Remove(cell);
            }
            if (manager.partialWriteOnce)
            {
                manager.partialWriteOnce = false;
                int partial = cells.Count > 0 ? cells.Count - 1 : 0;
                for (int i = 0; i < partial; i++) manager.Cells[positions[i]] = cells[i];
                return partial;
            }
            for (int i = 0; i < cells.Count; i++) manager.Cells[positions[i]] = cells[i];
            return unique.Count;
        }
        private Dictionary<IntVector2, object> GoopNativeCells(DeadlyDeadlyGoopManager manager)
        {
            goopNativeMapCalls++;
            if (hosting) goopCutMapCalls++;
            return manager.Cells;
        }
        // R2 (A4): the sliceable sweep the product's Sweep stage uses; keys once per manager,
        // one-cell remove afterwards.  Same terminal map as the legacy per-batch scan.
        private int GoopNativeCollectCells(DeadlyDeadlyGoopManager manager, List<IntVector2> target)
        {
            goopNativeCollectCalls++;
            if (target == null) return manager.Cells.Count;
            target.AddRange(manager.Cells.Keys);
            return target.Count;
        }
        private bool GoopNativeRemoveCell(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            if (removeObserver != null) removeObserver();
            goopNativeRemoveCalls++;
            if (!manager.Cells.ContainsKey(cell)) return false;
            manager.Cells.Remove(cell);
            return true;
        }
        // The product asks a single position's residency through its own reader; the fixture's
        // native map is the same table the adapter stub above writes into, so "the map holds
        // this position" is exactly `Cells[cell] != null`.
        private bool GoopNativeTryRead(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out GoopNativeCell record)
        {
            record = new GoopNativeCell();
            if (manager == null) return false;
            object data;
            if (!manager.Cells.TryGetValue(cell, out data) || data == null) return false;
            record = (GoopNativeCell)data;
            return true;
        }
        private int GoopBaselineRoomId(IntVector2 cell) { return 1; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception("PRECONDITION: " + description);
        }
        private static EtgMultiplayerPlugin Client(bool bothDefinitions)
        {
            Time.unscaledTime = Time.realtimeSinceStartup = 0;
            DeadlyDeadlyGoopManager.Managers.Clear();
#if GOOP_REGISTRY_CUT
            StaticReferenceManager.AllGoops.Clear();
#endif
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            for (int i = 0; i < (bothDefinitions ? 2 : 1); i++)
            {
                GoopDefinition definition = new GoopDefinition { name = "definition-" + i };
                p.goopDefinitions.Add(definition);
#if GOOP_DEFINITION_IDENTITY
                p.goopReceivedDefinitionKeys.Add(new GoopDefinitionKey(definition.name, 1));
#endif
                DeadlyDeadlyGoopManager.Managers[definition] =
                    new DeadlyDeadlyGoopManager { goopDefinition = definition };
#if GOOP_REGISTRY_CUT
                StaticReferenceManager.AllGoops.Add(DeadlyDeadlyGoopManager.Managers[definition]);
#endif
            }
            return p;
        }
        private static List<GoopCellRecord> Raster()
        {
            List<GoopCellRecord> cells = new List<GoopCellRecord>();
            cells.Add(new GoopCellRecord { definitionIndex = 0, strength = 255, remainingLife = 1000 });
            cells.Add(new GoopCellRecord { definitionIndex = 1, strength = 255, remainingLife = 1000 });
            for (int i = 2; i < 256; i++) cells.Add(new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot });
            return cells;
        }
        private static List<GoopCellRecord> MultiPartRaster()
        {
            // 60 distinct non-empty cells: no two are same, so the real encoder cannot
            // run-length them and the part split is the encoder's, not the fixture's.
            List<GoopCellRecord> cells = new List<GoopCellRecord>();
            for (int i = 0; i < 256; i++)
            {
                if (i < 60)
                    cells.Add(new GoopCellRecord { definitionIndex = 0, strength = 255,
                        remainingLife = 1000, sourceId = i });
                else
                    cells.Add(new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot });
            }
            return cells;
        }
        private static List<byte[]> Snapshot(uint id, out uint aggregate)
        {
            List<GoopCellRecord> cells = Raster();
            byte[] encoded = OnePart(cells);
            aggregate = GoopWire.AggregateChunkHash(new List<GoopChunkHash> {
                new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                    partIndex = 0, partCount = 1, payloadHash = GoopWire.HashCells(cells) } });
            return new List<byte[]> {
                GoopWire.BuildBaselineBegin(id, 1, 1, 1, cells.Count, ProtocolRevision),
                GoopWire.BuildChunk(id, 0, 1, 0, 0, 1, 1, cells.Count, encoded, ProtocolRevision),
                GoopWire.BuildBaselineEnd(id, aggregate, ProtocolRevision) };
        }
        private static List<byte[]> SnapshotCut(uint id, ulong cut)
        {
            uint aggregate;
            List<byte[]> data = Snapshot(id, out aggregate);
            System.Reflection.MethodInfo builder = typeof(GoopWire).GetMethod("BuildBaselineBegin");
            object[] args = builder.GetParameters().Length == 7
                ? new object[] { id, 1u, 1, 1UL, 256, ProtocolRevision, cut }
                : new object[] { id, 1u, 1, 1UL, 256, ProtocolRevision };
            data[0] = (byte[])builder.Invoke(null, args);
            return data;
        }
        internal static bool BaselineOperationCut(int scenario)
        {
            EtgMultiplayerPlugin p = Client(true);
            if (scenario == 0)
            {
                Feed(p, SnapshotCut(20, 42), 0);
                p.TickGoopBaselineInstall();
                return p.goopBaselineApplied == 1 && p.IsGoopOpApplied(42)
                    && !p.IsGoopOpApplied(43) && p.goopNextExpectedOpId == 43;
            }
            if (scenario == 1)
            {
                Feed(p, SnapshotCut(20, 42), 0);
                p.TickGoopBaselineInstall();
                Feed(p, SnapshotCut(21, 41), 0);
                p.TickGoopBaselineInstall();
                return p.goopBaselineApplied == 1;
            }
            p.HandleGoopBaselineBegin(SnapshotCut(20, 42)[0]);
            if (scenario == 2)
            {
                p.HandleGoopBaselineBegin(SnapshotCut(19, 42)[0]);
                return p.clientGoopBaselineId == 20;
            }
            p.HandleGoopBaselineBegin(SnapshotCut(20, 99)[0]);
            Feed(p, SnapshotCut(20, 42), 1);
            p.TickGoopBaselineInstall();
            return p.goopBaselineApplied == 1 && p.IsGoopOpApplied(42) && !p.IsGoopOpApplied(43);
        }
        private static List<byte[]> MultiPartSnapshot(uint id, out uint aggregate)
        {
            List<GoopCellRecord> cells = MultiPartRaster();
            int total;
            List<byte[]> parts = EncodeCellParts(cells, out total);
            Check(parts.Count == 2, "distinct raster splits into two real encoded parts");
            List<GoopChunkHash> hashes = new List<GoopChunkHash>();
            List<byte[]> datagrams = new List<byte[]>();
            datagrams.Add(GoopWire.BuildBaselineBegin(id, 1, 1, 1, cells.Count, ProtocolRevision));
            for (int p = 0; p < parts.Count; p++)
            {
                List<GoopCellRecord> decoded = CellsOfPart(parts[p]);
                Check(decoded.Count > 0, "encoded part decodes back to cells");
                hashes.Add(new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                    partIndex = (ushort)p, partCount = (ushort)parts.Count,
                    payloadHash = GoopWire.HashCells(decoded) });
                datagrams.Add(GoopWire.BuildChunk(id, (ushort)p, (ushort)parts.Count, 0, 0, 1, 1,
                    decoded.Count, parts[p], ProtocolRevision));
            }
            aggregate = GoopWire.AggregateChunkHash(hashes);
            datagrams.Add(GoopWire.BuildBaselineEnd(id, aggregate, ProtocolRevision));
            return datagrams;
        }
        private static byte[] OnePart(List<GoopCellRecord> cells)
        {
            int total;
            List<byte[]> parts = EncodeCellParts(cells, out total);
            Check(parts.Count == 1, "raster fits one real encoded part");
            return parts[0];
        }
        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.IsClient = false;
            p.baselineTransfers = new BaselineTransferTracker(new FrameWorkGovernor());
            p.peers[new PeerHandle { id = 1 }] = new Peer { assignedSlot = 1 };
            p.peers[new PeerHandle { id = 2 }] = new Peer { assignedSlot = 2 };
            p.peers[new PeerHandle { id = 3 }] = new Peer { assignedSlot = 3 };
            return p;
        }
        private static int Resident()
        {
            int resident = 0;
            foreach (DeadlyDeadlyGoopManager manager in DeadlyDeadlyGoopManager.Managers.Values)
                resident += manager.Cells.Count;
            return resident;
        }
        private static void Feed(EtgMultiplayerPlugin client, List<byte[]> datagrams, int from)
        {
            for (int i = from; i < datagrams.Count; i++)
            {
                if (i == 0) client.HandleGoopBaselineBegin(datagrams[i]);
                else if (i == datagrams.Count - 1) client.HandleGoopBaselineEnd(datagrams[i]);
                else client.HandleGoopChunk(datagrams[i]);
            }
        }
        private void Submit(uint id, int slot, List<byte[]> datagrams, uint aggregate, double now)
        {
            RememberSentBaselineAggregate(id, aggregate);
            Check(baselineTransfers.TryOpen(new PeerHandle { id = slot }, slot, id, myFloor, datagrams, now),
                "baseline admitted for slot " + slot);
            for (int i = 0; i < datagrams.Count; i++) baselineTransfers.NoteAccepted(slot, now);
            Check(baselineTransfers.IsUnconfirmed(slot), "all datagrams submitted, not yet Applied");
        }

        internal static bool FourthRound(int scenario)
        {
            EtgMultiplayerPlugin p = Client(true);
            uint hash;
            List<byte[]> data = Snapshot(101, out hash);
            if (scenario == 0 || scenario == 1)
            {
                List<GoopCellRecord> cells = Raster();
                for (int i = 0; i < cells.Count; i++)
                {
                    GoopCellRecord cell = cells[i];
                    if (scenario == 0) cell.definitionIndex = 7;
                    else cell = new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot };
                    cells[i] = cell;
                }
                hash = GoopWire.AggregateChunkHash(new List<GoopChunkHash> {
                    new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                        partIndex = 0, partCount = 1, payloadHash = GoopWire.HashCells(cells) } });
                data = new List<byte[]> {
                    GoopWire.BuildBaselineBegin(101, 1, 1, 1, cells.Count, ProtocolRevision),
                    GoopWire.BuildChunk(101, 0, 1, 0, 0, 1, 1, cells.Count, OnePart(cells), ProtocolRevision),
                    GoopWire.BuildBaselineEnd(101, hash, ProtocolRevision) };
                if (scenario == 1)
                    DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]].Cells[new IntVector2(0, 0)] = new GoopNativeCell();
            }
            if (scenario == 3)
            {
                EtgMultiplayerPlugin host = Host();
                host.goopBaselineLastId = 101;
                host.goopBaselineLastDatagrams.AddRange(data);
                host.Submit(101, 1, data, hash, 0);
                byte[] ack = GoopWire.BuildBaselineApplied(101, 1, 2, hash, ProtocolRevision);
                host.HandleGoopBaselineApplied(ack, new PeerHandle { id = 1 });
                Check(host.baselineTransfers.TryOpen(new PeerHandle { id = 2 }, 2, 101, 1, data, 1), "reserve opens");
                for (int i = 0; i < data.Count; i++) host.baselineTransfers.NoteAccepted(2, 1);
                host.HandleGoopBaselineApplied(ack, new PeerHandle { id = 2 });
                return !host.baselineTransfers.IsUnconfirmed(2) && host.goopBaselineHalfReadyRejects == 0;
            }
            Feed(p, data, 0);
            if (scenario == 2)
            {
                // R1 (plan N5): a duplicate Begin/Chunk/End while the block is committing is
                // ignored, so the second copy must neither re-park nor double the claim.
                Feed(p, data, 0);
                if (p.clientGoopBaselinePhase != GoopBaselinePhaseCommitting) return false;
            }
            p.TickGoopBaselineInstall();
            Time.unscaledTime = Time.realtimeSinceStartup = 10;
            p.TickGoopBaselineWatchdog();
            if (scenario == 0) return p.goopBaselineRequested && p.goopBaselineApplied == 0;
            if (scenario == 2)
                return p.goopBaselineApplied == 1 && Resident() == 2
                    && p.goopBaselineInstalledCells == 2;
            return p.goopBaselineApplied == 1 && Resident() == (scenario == 1 ? 0 : 2);
        }

        // ---- third-round review contracts (must hold before and after the fix) ----

        internal static bool InstallContract(bool unknownDefinition, bool missingManager)
        {
            EtgMultiplayerPlugin client = Client(!unknownDefinition);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            EtgMultiplayerPlugin host = Host();
            host.Submit(1, 1, data, aggregate, 0);
            client.HandleGoopBaselineBegin(data[0]);
            client.HandleGoopChunk(data[1]);
            client.HandleGoopBaselineEnd(data[2]);
            Check(client.goopBaselineShapeRejects == 0 && client.goopBaselineAggregateRejects == 0,
                "real wire and aggregate validated");
            Check(client.clientGoopBaselineHash == aggregate, "receiver retains whole snapshot hash");
            // R1 (plan 4.3): the receive handler verifies and parks the block; conversion,
            // queueing and the resolver outcome are the next tick's Commit stage.
            Check(client.clientGoopBaselinePhase == GoopBaselinePhaseCommitting,
                "verified block parked for the commit stage");
            if (missingManager) DeadlyDeadlyGoopManager.Managers.Remove(client.goopDefinitions[1]);
            client.TickGoopBaselineInstall();
            if (unknownDefinition)
                Check(client.goopUnknownDefinitions == 1 && client.goopRepairPending,
                    "unknown definition requested replay");
            // The claim is released on success, so the install's write counter (cumulative, not
            // part of the cleared claim) is what proves the commit converted/enqueued the block.
            Check(client.goopBaselineInstalledCells ==
                ((unknownDefinition || missingManager) ? 1 : 2), "commit installs the whole snapshot");
            int resident = Resident();
            foreach (byte[] ack in client.sent) host.HandleGoopBaselineApplied(ack, new PeerHandle { id = 1 });
            bool retired = !host.baselineTransfers.HasTransfer(1);
            bool contract = resident == 2 || (!retired && client.goopRepairPending);
            Console.WriteLine("INSTALL unknown={0} missingManager={1} expectedCells=2 resident={2} " +
                "appliedPackets={3} hostRetired={4} repairPending={5} contract={6}",
                unknownDefinition, missingManager, resident, client.sent.Count, retired,
                client.goopRepairPending, contract ? "PASS" : "FAIL");
            return contract;
        }

        internal static bool AggregateContract(int newerSnapshots)
        {
            EtgMultiplayerPlugin host = Host();
            uint aHash;
            List<byte[]> a = Snapshot(1, out aHash);
            host.Submit(1, 1, a, aHash, 0);
            for (uint id = 2; id <= newerSnapshots + 1; id++)
            {
                uint hash;
                List<byte[]> data = Snapshot(id, out hash);
                double now = (id - 1) * 2.1;
                host.baselineTransfers.Expire(now);
                host.Submit(id, 2, data, hash, now);
                host.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(id, 1, 2, hash,
                    ProtocolRevision), new PeerHandle { id = 2 });
                Check(!host.baselineTransfers.HasTransfer(id), "fast B acknowledges and retires");
            }
            Check(host.baselineTransfers.IsUnconfirmed(1), "A still owns live confirmation credit");
            bool known = host.goopBaselineSentAggregates.ContainsKey(1);
            host.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(1, 1, 2, aHash,
                ProtocolRevision), new PeerHandle { id = 1 });
            bool retired = !host.baselineTransfers.HasTransfer(1);
            Console.WriteLine("AGGREGATE newer={0} elapsed={1:F1}s activeAHashKnown={2} " +
                "AValidAckRetired={3} halfReadyRejects={4} contract={5}",
                newerSnapshots, newerSnapshots * 2.1, known, retired, host.goopBaselineHalfReadyRejects,
                retired ? "PASS" : "FAIL");
            return retired;
        }

        internal static bool WatchdogContract(int shape)
        {
            EtgMultiplayerPlugin p = Client(true);
            // shape 0: some whole chunks absent; 1: no chunks; 2: each announced
            // chunk exists but its second part is absent; 3: all chunks but no End.
            int announced = shape == 0 ? 2 : 1;
            p.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(7, 1, announced, 1, 256 * announced, ProtocolRevision));
            if (shape != 1)
            {
                List<GoopCellRecord> cells = Raster();
                if (shape == 2)
                    for (int i = 0; i < 44; i++)
                        cells[i] = new GoopCellRecord {
                            definitionIndex = (byte)(i % 2), strength = 255, remainingLife = 1000 };
                int total;
                List<byte[]> parts = EncodeCellParts(cells, out total);
                Check(parts.Count == (shape == 2 ? 2 : 1), "real sender splits intended part count");
                List<GoopCellRecord> firstCells;
                GoopWireError error;
                Check(GoopWire.TryDecodeCells(parts[0], 0, parts[0].Length, out firstCells, out error),
                    "real encoded first part decodes");
                p.HandleGoopChunk(GoopWire.BuildChunk(7, 0, (ushort)parts.Count,
                    0, 0, 1, 1, firstCells.Count, parts[0], ProtocolRevision));
            }
            Check(p.clientGoopBaselineId == 7 && p.clientGoopBaselineHash == 0,
                "announced and never verified");
            Time.unscaledTime = Time.realtimeSinceStartup = 10;
            p.TickGoopBaselineWatchdog();
            bool requested = p.goopBaselineRequested && p.goopRepairPending;
            Console.WriteLine("WATCHDOG shape={0} chunks={1}/{2} elapsed=10s timeouts={3} " +
                "requested={4} contract={5}", shape, p.clientGoopBaselineParts.Count,
                p.clientGoopBaselineChunks, p.goopBaselineAssemblyTimeouts,
                requested, requested ? "PASS" : "FAIL");
            return requested;
        }

#if POST_FIX
        // ---- positive cases that only a corrected implementation satisfies ----

        internal static bool InstallGuard(bool empty, bool previous, bool throws)
        {
            EtgMultiplayerPlugin client = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            if (empty)
            {
                List<GoopCellRecord> cells = Raster();
                for (int i = 0; i < cells.Count; i++)
                    cells[i] = new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot };
                aggregate = GoopWire.AggregateChunkHash(new List<GoopChunkHash> {
                    new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                        partIndex = 0, partCount = 1, payloadHash = GoopWire.HashCells(cells) } });
                data = new List<byte[]> {
                    GoopWire.BuildBaselineBegin(1, 1, 1, 1, cells.Count, ProtocolRevision),
                    GoopWire.BuildChunk(1, 0, 1, 0, 0, 1, 1, cells.Count, OnePart(cells), ProtocolRevision),
                    GoopWire.BuildBaselineEnd(1, aggregate, ProtocolRevision) };
            }
            Feed(client, data, 0);
            // H2 (#252b): the budgeted manifest sweep no longer calls a restore batch, so an empty
            // snapshot needs one resident cell on a manager the claim does not contain - that is
            // the only way to exercise a native mutation in that variant.  (A non-empty snapshot
            // already reaches the guarded drain restore batch.)
            if (empty)
                DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[1]]
                    .Cells[new IntVector2(30, 40)] = new GoopNativeCell { occupied = true };
            int calls = 0;
            int removes = 0;
            bool guarded = true;
            Exception expected = new InvalidOperationException("native restore failure");
            client.restoreObserver = delegate {
                calls++;
                guarded &= client.applyingNetworkGoop;
                if (throws) throw expected;
            };
            // N1: the manifest remove path is contained by the product (the legacy authoritative
            // batch swallowed the same exception), and it must run with both install flags set.
            client.removeObserver = delegate {
                removes++;
                guarded &= client.applyingNetworkGoop && client.goopNativeInstalling;
                if (throws) throw expected;
            };
            client.applyingNetworkGoop = previous;
            bool caught = false;
            try { client.TickGoopBaselineInstall(); }
            catch (Exception error)
            {
                if (!object.ReferenceEquals(error, expected)) throw;
                caught = true;
            }
            // Drain restore exceptions still propagate; manifest removal exceptions must not.
            bool expectedCaught = throws && calls > 0;
            return (calls + removes) > 0 && guarded && caught == expectedCaught
                && client.applyingNetworkGoop == previous;
        }

        internal static bool InstallCompletionClearsSnapshot()
        {
            EtgMultiplayerPlugin client = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            EtgMultiplayerPlugin host = Host();
            host.Submit(1, 1, data, aggregate, 0);
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            foreach (byte[] ack in client.sent) host.HandleGoopBaselineApplied(ack, new PeerHandle { id = 1 });
            bool retired = !host.baselineTransfers.HasTransfer(1);
            bool cleared = client.clientGoopBaselineId == 0
                && client.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && client.clientGoopBaselineHash == 0
                && client.clientGoopBaselineParts.Count == 0
                && client.clientGoopBaselineInstallDropped == 0;
            bool published = client.sent.Count == 1 && Resident() == 2 && retired
                && host.goopBaselineLastAppliedSlot == 1 && host.goopBaselineRetiredReports == 1;
            Console.WriteLine("INSTALL_DONE packets={0} resident={1} hostRetired={2} phase={3} contract={4}",
                client.sent.Count, Resident(), retired, client.clientGoopBaselinePhase,
                (cleared && published) ? "PASS" : "FAIL");
            return cleared && published;
        }

        internal static bool InstallWithheldOnDroppedCell()
        {
            EtgMultiplayerPlugin client = Client(false);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            bool withheld = client.sent.Count == 0
                && client.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && client.clientGoopBaselineInstallId == 1
                && client.clientGoopBaselineInstallExpected == 2
                && client.clientGoopBaselineInstallSeen == 1
                && client.clientGoopBaselineInstallWritten == 1
                && client.clientGoopBaselineInstallDropped == 1
                && client.goopBaselineInstallTimeouts == 1
                && Resident() == 1;
            // The claim stays armed, and the same refusal raised both bounded escalations: the
            // repair path (the definition table and the ops above the cut are what is missing)
            // and the snapshot want - only a re-sent baseline carries the cells this end had to
            // take back out of the queue.  The want is also what the watchdog keys its own re-ask
            // on, so leaving it set is what keeps the escalation from being a one-shot.
            bool escalated = client.goopRepairPending && client.goopBaselineRequested;
            // The assembly watchdog stays out of a draining install - and by phase, not by
            // clock: past the TTL it still must not count a timeout or re-ask behind the
            // claim's back, because the install gate owns this snapshot now.
            Time.unscaledTime = Time.realtimeSinceStartup = 10;
            client.TickGoopBaselineWatchdog();
            bool watchdogExempt = client.goopBaselineAssemblyTimeouts == 0
                && client.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && client.clientGoopBaselineInstallId == 1
                && client.sent.Count == 0;
            Console.WriteLine("INSTALL_HOLD expected={0} seen={1} written={2} dropped={3} packets={4} " +
                "installTimeouts={5} assemblyTimeouts={6} phase={7} claim={8} repair={9} requested={10} " +
                "resident={11} contract={12}",
                client.clientGoopBaselineInstallExpected, client.clientGoopBaselineInstallSeen,
                client.clientGoopBaselineInstallWritten, client.clientGoopBaselineInstallDropped,
                client.sent.Count, client.goopBaselineInstallTimeouts, client.goopBaselineAssemblyTimeouts,
                client.clientGoopBaselinePhase, client.clientGoopBaselineInstallId, client.goopRepairPending,
                client.goopBaselineRequested, Resident(),
                (withheld && escalated && watchdogExempt) ? "PASS" : "FAIL");
            return withheld && escalated && watchdogExempt;
        }

        internal static bool InstallLateDefinitionCompletes()
        {
            EtgMultiplayerPlugin client = Client(false);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            Check(client.sent.Count == 0, "first pass withheld");
            // The definition this end was missing finally arrives, and the host answers
            // the replay with the same snapshot id.
            GoopDefinition definition = new GoopDefinition { name = "definition-1" };
            client.goopDefinitions.Add(definition);
#if GOOP_DEFINITION_IDENTITY
            client.goopReceivedDefinitionKeys.Add(new GoopDefinitionKey(definition.name, 1));
#endif
            DeadlyDeadlyGoopManager.Managers[definition] =
                new DeadlyDeadlyGoopManager { goopDefinition = definition };
            client.goopBaselineRequested = false;
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            bool late = client.sent.Count == 1 && Resident() == 2
                && client.clientGoopBaselineId == 0
                && client.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && client.clientGoopBaselineInstallDropped == 0;
            Console.WriteLine("INSTALL_LATE packets={0} resident={1} phase={2} contract={3}",
                client.sent.Count, Resident(), client.clientGoopBaselinePhase,
                late ? "PASS" : "FAIL");
            return late;
        }

        internal static bool InstallAcceptedOnPartialWrite()
        {
            EtgMultiplayerPlugin client = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[1]].partialWriteOnce = true;
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            // R4 (V3): one of the two cells never landed and its lifespan has not expired; the
            // native add refused it dynamically.  One accepted-removed cell is inside the cap
            // (max(8, 2% of wanted) = 8 here), so the snapshot is published instead of withheld.
            bool applied = client.sent.Count == 1
                && client.goopBaselineApplied == 1
                && client.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && client.goopBaselineClaimAcceptedRemoved == 0
                && client.goopBaselineAcceptedRemovedTotal == 1
                && Resident() == 1;
            Console.WriteLine("INSTALL_PARTIAL_ACCEPTED seen={0} written={1} removed={2}/{3} packets={4} " +
                "resident={5} contract={6}",
                client.clientGoopBaselineInstallSeen, client.clientGoopBaselineInstallWritten,
                client.goopBaselineClaimAcceptedRemoved, client.goopBaselineAcceptedRemovedTotal,
                client.sent.Count, Resident(), applied ? "PASS" : "FAIL");
            return applied;
        }

        internal static bool DuplicateEndAndApplied()
        {
            EtgMultiplayerPlugin client = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            EtgMultiplayerPlugin host = Host();
            host.Submit(1, 1, data, aggregate, 0);
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            int published = client.sent.Count;
            // A duplicated End of an already published snapshot must not restart the
            // assembly, and a duplicated Applied must not retire a transfer twice.
            client.HandleGoopBaselineEnd(data[data.Count - 1]);
            client.TickGoopBaselineInstall();
            foreach (byte[] ack in client.sent) host.HandleGoopBaselineApplied(ack, new PeerHandle { id = 1 });
            host.HandleGoopBaselineApplied(client.sent[0], new PeerHandle { id = 1 });
            bool contract = published == 1 && client.sent.Count == 1
                && host.goopBaselineRetiredReports == 1 && Resident() == 2
                && client.clientGoopBaselinePhase == GoopBaselinePhaseIdle;
            Console.WriteLine("INSTALL_REPEAT packets={0} retiredReports={1} resident={2} contract={3}",
                client.sent.Count, host.goopBaselineRetiredReports, Resident(), contract ? "PASS" : "FAIL");
            return contract;
        }

        internal static bool AggregateSharedSnapshot()
        {
            EtgMultiplayerPlugin host = Host();
            uint aHash;
            List<byte[]> a = Snapshot(1, out aHash);
            host.Submit(1, 1, a, aHash, 0);
            host.Submit(1, 2, a, aHash, 0);
            Check(host.baselineTransfers.IsUnconfirmed(1) && host.baselineTransfers.IsUnconfirmed(2),
                "one snapshot, two live peers");
            host.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(1, 1, 2, aHash, ProtocolRevision),
                new PeerHandle { id = 1 });
            bool firstDone = !host.baselineTransfers.IsUnconfirmed(1) && host.baselineTransfers.IsUnconfirmed(2);
            for (uint id = 2; id <= 9; id++)
            {
                uint hash;
                List<byte[]> data = Snapshot(id, out hash);
                double now = (id - 1) * 2.1;
                host.baselineTransfers.Expire(now);
                host.Submit(id, 3, data, hash, now);
                host.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(id, 1, 2, hash,
                    ProtocolRevision), new PeerHandle { id = 3 });
            }
            host.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(1, 1, 2, aHash, ProtocolRevision),
                new PeerHandle { id = 2 });
            bool secondDone = !host.baselineTransfers.IsUnconfirmed(2);
            bool released = !host.goopBaselineSentAggregates.ContainsKey(1);
            // The load-bearing claims: both of the shared snapshot's confirmations were accepted
            // (id 1's credit outlived eight newer snapshots, so the peer that answered last was
            // not told "unknown hash"), the entry is gone once the last reference ended, and no
            // report was ever counted as bogus.  The exact retirement count is not asserted: the
            // eight newer snapshots retire their own windows too.
            bool contract = firstDone && secondDone && released
                && host.goopBaselineRetiredReports >= 2 && host.goopBaselineHalfReadyRejects == 0;
            Console.WriteLine("AGGREGATE_SHARED firstRetired={0} secondAckRetired={1} " +
                "retiredReports={2} halfReadyRejects={3} releasedAfterLastRef={4} contract={5}",
                firstDone, secondDone, host.goopBaselineRetiredReports, host.goopBaselineHalfReadyRejects,
                released, contract ? "PASS" : "FAIL");
            return contract;
        }

        internal static bool WatchdogSteadyProgress()
        {
            EtgMultiplayerPlugin p = Client(true);
            uint aggregate;
            List<byte[]> data = MultiPartSnapshot(7, out aggregate);
            p.HandleGoopBaselineBegin(data[0]);
            p.HandleGoopChunk(data[1]);
            Time.unscaledTime = Time.realtimeSinceStartup = 2.9f;
            p.HandleGoopChunk(data[2]);
            Time.unscaledTime = Time.realtimeSinceStartup = 3.5f;
            p.TickGoopBaselineWatchdog();
            bool noEarly = p.goopBaselineAssemblyTimeouts == 0;
            // Progress is measured from the last accepted part, so the TTL restarts.
            Time.unscaledTime = Time.realtimeSinceStartup = 6.2f;
            p.TickGoopBaselineWatchdog();
            bool laterFires = p.goopBaselineAssemblyTimeouts == 1 && p.goopBaselineRequested;
            Console.WriteLine("WATCHDOG_PROGRESS earlyTimeouts=0 laterTimeouts={0} parts={1}/{2} contract={3}",
                p.goopBaselineAssemblyTimeouts, p.clientGoopBaselineParts.Count,
                p.clientGoopBaselineChunks, (noEarly && laterFires) ? "PASS" : "FAIL");
            return noEarly && laterFires;
        }

        internal static bool WatchdogDuplicatePart()
        {
            EtgMultiplayerPlugin p = Client(true);
            uint aggregate;
            List<byte[]> data = MultiPartSnapshot(7, out aggregate);
            p.HandleGoopBaselineBegin(data[0]);
            p.HandleGoopChunk(data[1]);
            Time.unscaledTime = Time.realtimeSinceStartup = 2f;
            p.HandleGoopChunk(data[1]);
            bool duplicate = p.goopChunkDuplicateParts == 1;
            Time.unscaledTime = Time.realtimeSinceStartup = 3.5f;
            p.TickGoopBaselineWatchdog();
            bool fires = p.goopBaselineAssemblyTimeouts == 1 && p.goopBaselineRequested;
            Console.WriteLine("WATCHDOG_DUPLICATE duplicates={0} timeouts={1} contract={2}",
                p.goopChunkDuplicateParts, p.goopBaselineAssemblyTimeouts,
                (duplicate && fires) ? "PASS" : "FAIL");
            return duplicate && fires;
        }

        internal static bool SameNameDefinitionInstall()
        {
            EtgMultiplayerPlugin p = Client(true);
            p.goopDefinitions[0].name = p.goopDefinitions[1].name = "shared-name";
#if GOOP_DEFINITION_IDENTITY
            p.goopReceivedDefinitionKeys[0] = new GoopDefinitionKey("shared-name", 1);
            p.goopReceivedDefinitionKeys[1] = new GoopDefinitionKey("shared-name", 1);
#endif
            uint aggregate;
            List<byte[]> data = Snapshot(91, out aggregate);
            Feed(p, data, 0);
            p.TickGoopBaselineInstall();
            DeadlyDeadlyGoopManager a = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            DeadlyDeadlyGoopManager b = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[1]];
            bool correct = a.Cells.Count == 1 && b.Cells.Count == 1 && p.goopBaselineApplied == 1;
            Feed(p, data, 0);
            p.TickGoopBaselineInstall();
            Console.WriteLine("SAME_NAME_INSTALL first={0} second={1} applied={2}",
                a.Cells.Count, b.Cells.Count, p.goopBaselineApplied);
            return correct && a.Cells.Count == 1 && b.Cells.Count == 1 && p.goopBaselineApplied == 1;
        }

        internal static bool FloorChangeClearsAssembly()
        {
            EtgMultiplayerPlugin p = Client(true);
            uint aggregate;
            List<byte[]> data = MultiPartSnapshot(7, out aggregate);
            p.HandleGoopBaselineBegin(data[0]);
            p.HandleGoopChunk(data[1]);
            Check(p.clientGoopBaselineParts.Count == 1, "half assembled");
            p.ClearGoopBaselineFloorState();
            bool cleared = p.clientGoopBaselineId == 0
                && p.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && p.clientGoopBaselineParts.Count == 0
                && p.clientGoopBaselineInstallExpected == 0
                && p.clientGoopBaselineInstallDropped == 0;
            Time.unscaledTime = Time.realtimeSinceStartup = 10f;
            p.TickGoopBaselineWatchdog();
            bool silent = p.goopBaselineAssemblyTimeouts == 0;
            Console.WriteLine("WATCHDOG_FLOOR cleared={0} timeouts={1} contract={2}",
                cleared, p.goopBaselineAssemblyTimeouts, (cleared && silent) ? "PASS" : "FAIL");
            return cleared && silent;
        }

        // ---- R1 (plan 6.1): staged commit / install budget contracts ----

        // Builds a real wire snapshot from an explicit raster so a case can choose the exact
        // cells (definition mix, lifespan sentinel) it needs.
        private static List<byte[]> SnapshotCells(uint id, List<GoopCellRecord> cells)
        {
            int total;
            List<byte[]> parts = EncodeCellParts(cells, out total);
            Check(parts.Count > 0, "explicit raster encodes");
            List<byte[]> data = new List<byte[]>();
            data.Add(GoopWire.BuildBaselineBegin(id, 1, 1, 1, cells.Count, ProtocolRevision));
            List<GoopChunkHash> hashes = new List<GoopChunkHash>();
            for (int part = 0; part < parts.Count; part++)
            {
                List<GoopCellRecord> decoded = CellsOfPart(parts[part]);
                hashes.Add(new GoopChunkHash { chunkX = 0, chunkY = 0, revision = 1,
                    partIndex = (ushort)part, partCount = (ushort)parts.Count,
                    payloadHash = GoopWire.HashCells(decoded) });
                data.Add(GoopWire.BuildChunk(id, (ushort)part, (ushort)parts.Count, 0, 0, 1, 1,
                    decoded.Count, parts[part], ProtocolRevision));
            }
            data.Add(GoopWire.BuildBaselineEnd(id, GoopWire.AggregateChunkHash(hashes), ProtocolRevision));
            return data;
        }

        private static List<GoopCellRecord> TwoCellRaster(bool eternalFirst)
        {
            List<GoopCellRecord> cells = new List<GoopCellRecord>();
            cells.Add(new GoopCellRecord { definitionIndex = 0, strength = 255,
                remainingLife = eternalFirst ? (ushort)ushort.MaxValue : (ushort)1000, sourceId = 0 });
            cells.Add(new GoopCellRecord { definitionIndex = 1, strength = 255,
                remainingLife = 1000, sourceId = 1 });
            for (int i = 2; i < 256; i++) cells.Add(new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot });
            return cells;
        }

        private static List<GoopCellRecord> OneManagerRaster(int cellCount)
        {
            List<GoopCellRecord> cells = new List<GoopCellRecord>();
            for (int i = 0; i < cellCount; i++)
                cells.Add(new GoopCellRecord { definitionIndex = 0, strength = 255,
                    remainingLife = 1000, sourceId = i });
            for (int i = cellCount; i < 256; i++)
                cells.Add(new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot });
            return cells;
        }

        // Drives a two-manager snapshot through Commit/ManifestSweep/Drain under a fake 6 ms
        // per-batch clock, so the tick stops with the claim drained and Cover still pending.
        private static EtgMultiplayerPlugin CoverReady(uint id, bool eternalFirst)
        {
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells(id, TwoCellRaster(eternalFirst)), 0);
            // Two batches x 2 ms = 4 ms: the tick drains and stops at Sweep (soft 3.0, hard 4.5).
            p.restoreObserver = delegate { Time.realtimeSinceStartup += 0.002f; };
            p.TickGoopBaselineInstall();
            p.restoreObserver = null;
            // R2: the drain now hands off to the Sweep stage; run the small map's sweep here so
            // the expiry cases start exactly at Cover (they manipulate the map before it runs).
            int sweepGuard = 0;
            while (p.goopBaselineInstallStage == GoopBaselineStageSweep && sweepGuard++ < 8)
                p.GoopBaselineSweepStep();
            return p;
        }

        internal static bool CommitStageContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            Feed(p, data, 0);
            // A1: End verified and parked the block; it neither converted nor enqueued a cell.
            bool parked = p.clientGoopBaselinePhase == GoopBaselinePhaseCommitting
                && p.clientGoopBaselineId == 1
                && p.clientGoopBaselineHash == aggregate
                && p.GoopInstallQueued == 0
                && p.goopBaselineInstalledCells == 0;
            p.TickGoopBaselineInstall();
            // A2: a consistent aggregate commits/enqueues every claimed cell exactly once.
            bool committed = p.GoopInstallQueued == 0
                && p.goopBaselineInstalledCells == 2
                && p.goopBaselineApplied == 1
                && p.clientGoopBaselinePhase == GoopBaselinePhaseIdle;
            Console.WriteLine("A1_A2 parked={0} committed={1} contract={2}",
                parked, committed, (parked && committed) ? "PASS" : "FAIL");
            return parked && committed;
        }

        internal static bool AggregateRejectCommitContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(2, out aggregate);
            data[2] = GoopWire.BuildBaselineEnd(2, aggregate ^ 0x5A5A5A5Au, ProtocolRevision);
            Feed(p, data, 0);
            bool rejected = p.goopBaselineAggregateRejects == 1
                && p.clientGoopBaselineParts.Count == 0
                && p.clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts
                && p.GoopInstallQueued == 0
                && p.goopRepairPending;
            p.TickGoopBaselineInstall();
            bool silent = p.goopBaselineInstalledCells == 0 && p.sent.Count == 0;
            Console.WriteLine("A2_REJECT rejected={0} silent={1} contract={2}",
                rejected, silent, (rejected && silent) ? "PASS" : "FAIL");
            return rejected && silent;
        }

        internal static bool DefinitionCacheContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            List<GoopCellRecord> cells = new List<GoopCellRecord>();
            for (int i = 0; i < 120; i++)
                cells.Add(new GoopCellRecord { definitionIndex = (byte)(i % 2), strength = 255,
                    remainingLife = 1000, sourceId = i });
            for (int i = 120; i < 256; i++)
                cells.Add(new GoopCellRecord { stateFlags = GoopCellFlags.EmptySlot });
            Feed(p, SnapshotCells(3, cells), 0);
            int before = goopDefinitionFingerprintCalls;
            p.TickGoopBaselineInstall();
            int calls = goopDefinitionFingerprintCalls - before;
            // A3: two distinct definitionIndex values in 120 cells resolve exactly twice.
            bool cached = calls == 2 && p.goopBaselineApplied == 1;
            Console.WriteLine("A3 fingerprintCalls={0} applied={1} contract={2}",
                calls, p.goopBaselineApplied, cached ? "PASS" : "FAIL");
            return cached;
        }

        internal static bool BudgetContract(bool hard)
        {
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells((uint)(hard ? 41 : 40), OneManagerRaster(2)), 0);
            p.restoreObserver = delegate { Time.realtimeSinceStartup += (hard ? 0.006f : 0.004f); };
            p.TickGoopBaselineInstall();
            bool stopped = p.goopBaselineApplied == 0 && p.sent.Count == 0;
            bool overshoot = hard ? p.goopInstallBudgetOvershoots == 1 : p.goopInstallBudgetOvershoots == 0;
            int ticks = 1;
            while (p.clientGoopBaselinePhase != GoopBaselinePhaseIdle && ticks < 8)
            {
                p.TickGoopBaselineInstall();
                ticks++;
            }
            // A5: the soft stop is taken without an overshoot; the hard stop counts exactly one.
            bool completed = p.goopBaselineApplied == 1 && ticks <= 4;
            Console.WriteLine("A5 hard={0} stopped={1} overshoot={2} ticks={3} contract={4}",
                hard, stopped, overshoot, ticks, (stopped && overshoot && completed) ? "PASS" : "FAIL");
            return stopped && overshoot && completed;
        }

        // One manager, N cells, fake 4 ms write batch: the tick drains and stops at Sweep, then
        // the small map's sweep is run manually, leaving the claim at Cover for R4 cases.
        private static EtgMultiplayerPlugin CoverReadyCells(uint id, int cellCount)
        {
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells(id, OneManagerRaster(cellCount)), 0);
            // Drive the extracted stage methods directly: Tick would run Cover/Report as soon as
            // the drain is empty, and this case needs to remove cells before Cover reads them.
            int guard = 0;
            while (p.goopBaselineInstallStage != GoopBaselineStageCover && guard++ < 256)
            {
                if (p.goopBaselineInstallStage == GoopBaselineStageCommit)
                {
                    if (p.GoopBaselineCommitStep()) p.GoopBaselineCompleteCommit();
                }
                else if (p.goopBaselineInstallStage == GoopBaselineStageManifestSweep) p.GoopBaselineManifestSweepStep();
                else if (p.goopBaselineInstallStage == GoopBaselineStageDrain) p.GoopBaselineDrainStep();
                else if (p.goopBaselineInstallStage == GoopBaselineStageSweep) p.GoopBaselineSweepStep();
                else break;
            }
            return p;
        }

        internal static bool RemovalCapContract(bool withinCap)
        {
            EtgMultiplayerPlugin p = CoverReadyCells((uint)(withinCap ? 97 : 98), 16);
            Check(p.clientGoopBaselinePhase != GoopBaselinePhaseIdle, "claim is live");
            Check(p.goopBaselineInstallStage == GoopBaselineStageCover, "drain done, cover pending");
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            List<IntVector2> positions = new List<IntVector2>(p.goopBaselineClaim[manager].Keys);
            int remove = withinCap ? 8 : 9;
            for (int i = 0; i < remove; i++) manager.Cells.Remove(positions[i]);
            Time.realtimeSinceStartup = Time.unscaledTime = 0.01f;
            p.TickGoopBaselineInstall();
            bool ok = withinCap
                ? p.sent.Count == 1 && p.goopBaselineApplied == 1
                    && p.goopBaselineClaimAcceptedRemoved == 0
                    && p.goopBaselineAcceptedRemovedTotal == 8
                    && !p.goopBaselineClaimRemovalCapExceeded
                : p.sent.Count == 0 && p.goopBaselineApplied == 0
                    && p.goopBaselineClaimAcceptedRemoved == 9
                    && p.goopBaselineClaimRemovalCapExceeded
                    && p.goopBaselineInstallTimeouts == 1;
            Console.WriteLine("R4_cap withinCap={0} removed={1} capExceeded={2} applied={3} packets={4} contract={5}",
                withinCap, p.goopBaselineAcceptedRemovedTotal, p.goopBaselineClaimRemovalCapExceeded,
                p.goopBaselineApplied, p.sent.Count, ok ? "PASS" : "FAIL");
            return ok;
        }

        internal static bool ExpiryClassificationContract(int scenario)
        {
            bool eternal = scenario == 3;
            EtgMultiplayerPlugin p = CoverReady((uint)(50 + scenario), eternal);
            Check(p.clientGoopBaselinePhase == GoopBaselinePhaseInstalling, "claim is live");
            Check(p.goopBaselineInstallStage == GoopBaselineStageCover, "drain done, cover pending");
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            IntVector2 cell = new IntVector2(0, 0);
            float expireAt = p.goopBaselineClaim[manager][cell];
            if (eternal && expireAt != float.MaxValue) return false;
            if (scenario != 0) manager.Cells.Remove(cell);
            if (scenario == 1) Time.realtimeSinceStartup = Time.unscaledTime = 1f;
            if (scenario == 2 || eternal)
                Time.realtimeSinceStartup = Time.unscaledTime = expireAt + 0.2f + 0.5f;
            p.TickGoopBaselineInstall();
            if (scenario == 0)
            {
                Console.WriteLine("A6_resident applied={0} accepted={1} contract={2}",
                    p.goopBaselineApplied, p.goopBaselineAcceptedExpiredTotal,
                    p.goopBaselineApplied == 1 ? "PASS" : "FAIL");
                return p.goopBaselineApplied == 1 && p.sent.Count == 1;
            }
            if (scenario == 2)
            {
                // A6/B4: a cell whose writeAt+lifespan (+margin) has passed is accepted-expired,
                // the snapshot still reports, and the ledger counts covered+accepted.
                bool accepted = p.goopBaselineApplied == 1 && p.goopBaselineAcceptedExpiredTotal == 1
                    && p.sent.Count == 1;
                Console.WriteLine("A6_expired applied={0} accepted={1} contract={2}",
                    p.goopBaselineApplied, p.goopBaselineAcceptedExpiredTotal,
                    accepted ? "PASS" : "FAIL");
                return accepted;
            }
            // R4 (V3): a missing cell before its deadline (and an absent eternal cell, whose
            // lifespan never ends) is a dynamic/native removal: accepted-removed within the cap,
            // so the snapshot is published instead of withheld.
            bool removedAccepted = p.sent.Count == 1 && p.goopBaselineApplied == 1
                && p.goopBaselineClaimAcceptedRemoved == 0
                && p.goopBaselineClaimAcceptedExpired == 0
                && p.goopBaselineAcceptedRemovedTotal == 1;
            Console.WriteLine("A6_{0} removed={1} acceptedExpired={2} contract={3}",
                eternal ? "eternal" : "hole", p.goopBaselineAcceptedRemovedTotal,
                p.goopBaselineClaimAcceptedExpired, removedAccepted ? "PASS" : "FAIL");
            return removedAccepted;
        }

        internal static bool EscalationContract()
        {
            EtgMultiplayerPlugin ok = Client(true);
            Feed(ok, SnapshotCells(60, TwoCellRaster(false)), 0);
            ok.TickGoopBaselineInstall();
            int okResident = Resident();
            // A successful install publishes the cut, and the cut publish is itself a
            // RequestGoopReplay("baseline-tail") by design; the escalation this case is about is
            // only the baseline want (RequestGoopBaseline).
            bool silent = ok.goopBaselineApplied == 1 && ok.sent.Count == 1
                && okResident == 2 && !ok.goopBaselineRequested;
            // R4 (V3): a plain hole is now accepted-removed; the escalation case is a systematic
            // failure (accepted-removed over the cap), which still refuses and requests a replay.
            EtgMultiplayerPlugin hole = CoverReadyCells(61, 16);
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Managers[hole.goopDefinitions[0]];
            List<IntVector2> positions = new List<IntVector2>(hole.goopBaselineClaim[manager].Keys);
            for (int i = 0; i < 9; i++) manager.Cells.Remove(positions[i]);
            hole.TickGoopBaselineInstall();
            bool escalated = hole.sent.Count == 0 && hole.goopBaselineRequested
                && hole.goopBaselineInstallTimeouts == 1
                && hole.goopBaselineClaimRemovalCapExceeded;
            Console.WriteLine("A7 applied={0} resident={1} requested={2} silent={3} escalated={4} contract={5}",
                ok.goopBaselineApplied, okResident, ok.goopBaselineRequested,
                silent, escalated, (silent && escalated) ? "PASS" : "FAIL");
            return silent && escalated;
        }

        internal static bool ClaimLifecycleContract()
        {
            EtgMultiplayerPlugin p = Client(false);
            Feed(p, SnapshotCells(70, TwoCellRaster(false)), 0);
            p.TickGoopBaselineInstall();
            // A10: the snapshot is withheld because one cell could not resolve.  The claim keeps
            // wanted=1 (not zero), the escalation fires once, and the queue is empty.
            bool first = p.sent.Count == 0
                && p.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && p.goopBaselineInstallTimeouts == 1
                && p.clientGoopBaselineInstallWanted == 1
                && p.goopBaselineClaimWanted == 1
                && p.GoopInstallQueued == 0
                && p.goopBaselineRequested;
            // A10: the next tick must not rebuild a zero wanted from the empty queue and report
            // (that is exactly the observed 18838/19545 bypass), and it must not re-request.
            p.goopBaselineRequested = false;
            p.goopRepairPending = false;
            p.TickGoopBaselineInstall();
            bool withheld = p.sent.Count == 0 && !p.goopBaselineRequested
                && p.goopBaselineClaimWanted == 1
                && p.clientGoopBaselinePhase == GoopBaselinePhaseInstalling;
            // Only a new Begin (or an abandon) releases the retained claim.
            p.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(70, 1, 1, 1, 256, ProtocolRevision));
            bool replaced = p.goopBaselineClaimWanted == 0
                && p.clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts;
            Console.WriteLine("A10 first={0} withheld={1} replaced={2} contract={3}",
                first, withheld, replaced, (first && withheld && replaced) ? "PASS" : "FAIL");
            return first && withheld && replaced;
        }

        // R5: the one-time warm-up runs in the earliest loading/pending-start window, never in a
        // normal gameplay tick, only once, and it must not change claim/queue/world state.
        internal static bool WarmupContract()
        {
            EtgMultiplayerPlugin cold = Client(true);
            cold.TickGoopBaselineInstall();
            bool coldNoWarm = !cold.goopBaselineWarmupDone && !cold.goopBaselineWarmupAttempted;
            cold.pendingStartSeen = true;
            int residentBefore = Resident();
            int cellsBefore = 0;
            foreach (DeadlyDeadlyGoopManager manager in DeadlyDeadlyGoopManager.Managers.Values)
                cellsBefore += manager.Cells.Count;
#if !TYPED_GOOP_ADAPTER
            int mapCallsBefore = cold.goopNativeMapCalls;
#endif
            int restoreBefore = cold.goopNativeRestoreBatches;
            int sweepBefore = cold.goopNativeSweepBatches;
            int removeBefore = cold.goopNativeRemoveCalls;
            cold.TickGoopBaselineInstall();
            bool warmed = cold.goopBaselineWarmupDone && cold.goopBaselineWarmupConversionsDone
#if !TYPED_GOOP_ADAPTER
                && cold.goopNativeMapCalls > mapCallsBefore
#endif
                && cold.goopNativeRestoreBatches == restoreBefore + 1;
            int cellsAfter = 0;
            foreach (DeadlyDeadlyGoopManager manager in DeadlyDeadlyGoopManager.Managers.Values)
                cellsAfter += manager.Cells.Count;
            bool noState = cold.goopBaselineClaimWanted == 0 && cold.GoopInstallQueued == 0
                && Resident() == residentBefore && cellsAfter == cellsBefore
                && cold.sent.Count == 0
                && cold.clientGoopBaselinePhase == GoopBaselinePhaseIdle
                && cold.goopBaselineInstallStage == GoopBaselineStageIdle
                && cold.goopNativeSweepBatches == sweepBefore
                && cold.goopNativeRemoveCalls == removeBefore;
            int restoreBatches = cold.goopNativeRestoreBatches;
            cold.TickGoopBaselineInstall();
            bool once = cold.goopNativeRestoreBatches == restoreBatches
                && cold.goopBaselineWarmupDone;
            cold.pendingStartSeen = false;
            // A real claim still installs normally in gameplay (no warm-up in that tick).
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells(124, OneManagerRaster(2)), 0);
            p.TickGoopBaselineInstall();
            bool installWorks = p.goopBaselineApplied == 1 && !p.goopBaselineWarmupDone
                && Resident() == 2;
            Console.WriteLine("R5_warmup coldNoWarm={0} warmed={1} noState={2} once={3} install={4} contract={5}",
                coldNoWarm, warmed, noState, once, installWorks,
                (coldNoWarm && warmed && noState && once && installWorks) ? "PASS" : "FAIL");
            return coldNoWarm && warmed && noState && once && installWorks;
        }

        // R5: no manager yet in the loading window -> conversions warm once, the empty batch is
        // retried on later loading frames, and the window closing gives up (never retries in
        // gameplay).  This is the floor1-early-loading case the retry flag exists for.
        internal static bool WarmupNoManagerContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            DeadlyDeadlyGoopManager.Managers.Clear();
            p.pendingStartSeen = true;
            p.TickGoopBaselineInstall();
            bool retrying = !p.goopBaselineWarmupDone && p.goopBaselineWarmupAttempted
                && p.goopBaselineWarmupConversionsDone;
            p.TickGoopBaselineInstall();
            bool stillRetrying = !p.goopBaselineWarmupDone && p.goopNativeRestoreBatches == 0;
            p.pendingStartSeen = false;
            p.TickGoopBaselineInstall();
            bool closed = p.goopBaselineWarmupDone && p.sent.Count == 0;
            Console.WriteLine("R5_warmup_no_manager retrying={0} stillRetrying={1} closed={2} contract={3}",
                retrying, stillRetrying, closed,
                (retrying && stillRetrying && closed) ? "PASS" : "FAIL");
            return retrying && stillRetrying && closed;
        }

        internal static bool GcFrameContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells(80, OneManagerRaster(2)), 0);
            p.restoreObserver = delegate {
                goopBaselineGcStub++;
                Time.realtimeSinceStartup += 0.001f;
            };
            p.TickGoopBaselineInstall();
            bool counted = p.goopInstallGcFrames == 1 && p.goopInstallSampleGc[0] >= 1;
            p.restoreObserver = null;
            Feed(p, SnapshotCells(81, OneManagerRaster(2)), 0);
            p.TickGoopBaselineInstall();
            // A12: a frame without a GC delta is not counted.
            bool stable = p.goopInstallGcFrames == 1;
            Console.WriteLine("A12 gcf={0} sampleGc={1} stable={2} contract={3}",
                p.goopInstallGcFrames, p.goopInstallSampleGc[0], stable,
                (counted && stable) ? "PASS" : "FAIL");
            return counted && stable;
        }

        internal static bool SweepContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells(90, TwoCellRaster(false)), 0);
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            IntVector2 stale = new IntVector2(5, 5);
            manager.Cells[stale] = new GoopNativeCell();
            // Two fake 2 ms write batches (4 ms total) stop the tick right after the drain and
            // before Sweep (soft 3.0, hard 4.5).
            p.restoreObserver = delegate { Time.realtimeSinceStartup += 0.002f; };
            p.TickGoopBaselineInstall();
            p.restoreObserver = null;
            // A4: the write path no longer sweeps; the stale cell survives until the budgeted
            // Sweep stage, which is the only place RemoveGoopedPosition is invoked.
            bool deferred = p.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && p.goopBaselineInstallStage == GoopBaselineStageSweep
                && p.goopBaselineSweepRemoves == 0
                && p.goopNativeRemoveCalls == 0
                && manager.Cells.ContainsKey(stale);
            p.TickGoopBaselineInstall();
            DeadlyDeadlyGoopManager other = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[1]];
            // A4 terminal state: each claim manager's map holds exactly its claim positions -
            // the stale cell is gone and no cell another slice wrote was removed.
            bool swept = p.goopBaselineApplied == 1
                && !manager.Cells.ContainsKey(stale)
                && manager.Cells.ContainsKey(new IntVector2(0, 0))
                && manager.Cells.Count == 1
                && other.Cells.Count == 1
                && p.goopBaselineSweepRemoves == 1
                && p.goopNativeCollectCalls >= 1;
            Console.WriteLine("A4 deferred={0} swept={1} removes={2} collect={3} contract={4}",
                deferred, swept, p.goopBaselineSweepRemoves, p.goopNativeCollectCalls,
                (deferred && swept) ? "PASS" : "FAIL");
            return deferred && swept;
        }

        internal static bool CutCacheContract()
        {
            EtgMultiplayerPlugin p = Client(true);
            p.hosting = true;
            p.IsClient = false;
            p.nextGoopOpId = 43;
            DeadlyDeadlyGoopManager first = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            first.Cells[new IntVector2(0, 0)] = new GoopNativeCell { occupied = true, remainingLifespan = 10 };
            int find0 = UnityEngine.Object.FindObjectsOfTypeCalls;
            int map0 = p.goopCutMapCalls, index0 = p.goopCutIndexCalls;
            p.SendGoopBaseline(null, true);
            List<DeadlyDeadlyGoopManager> firstManagers = p.goopBaselineCutManagers;
            int findFirst = UnityEngine.Object.FindObjectsOfTypeCalls - find0;
            int mapFirst = p.goopCutMapCalls - map0;
            int indexFirst = p.goopCutIndexCalls - index0;
            int lightFirst = p.goopCutLightReadCalls;
            Time.unscaledTime += 30f;
            p.SendGoopBaseline(null, true);
            int findSecond = UnityEngine.Object.FindObjectsOfTypeCalls - find0 - findFirst;
            int mapSecond = p.goopCutMapCalls - map0 - mapFirst;
            int indexSecond = p.goopCutIndexCalls - index0 - indexFirst;
            int lightSecond = p.goopCutLightReadCalls - lightFirst;
            // A9: the second cut reuses the cached manager list (0 scene enumerations) and still
            // resolves map/index once per manager; A8: every cell is read through the light API.
            bool cachedHit = ReferenceEquals(firstManagers, p.goopBaselineCutManagers) && findSecond == 0
#if GOOP_REGISTRY_CUT
                && findFirst == 0
#else
                && findFirst == 1
#endif
                && mapFirst >= 1 && mapSecond == mapFirst
                && indexFirst >= 1 && indexSecond == indexFirst
                && lightFirst > 0 && lightSecond == lightFirst
                && p.goopBaselineCutFresh >= 2;
            StaticReferenceManager.AllGoops.Add(null);
            Time.unscaledTime += 30f;
            p.SendGoopBaseline(null, true);
            int findThird = UnityEngine.Object.FindObjectsOfTypeCalls - find0 - findFirst - findSecond;
            bool rebuilt = !ReferenceEquals(firstManagers, p.goopBaselineCutManagers)
#if GOOP_REGISTRY_CUT
                && findThird == 0;
#else
                && findThird == 1;
#endif
            Console.WriteLine("A8_cut_cache find={0}/{1}/{2} map={3}/{4} index={5}/{6} light={7}/{8} cuts={9} contract={10}",
                findFirst, findSecond, findThird, mapFirst, mapSecond, indexFirst, indexSecond,
                lightFirst, lightSecond, p.goopBaselineCutFresh, (cachedHit && rebuilt) ? "PASS" : "FAIL");
            return cachedHit && rebuilt;
        }

#if TYPED_GOOP_ADAPTER
        internal static bool TypedCutCursorContract()
        {
            EtgMultiplayerPlugin host = Client(false);
            host.hosting = true;
            host.IsClient = false;
            host.nextGoopOpId = 80;
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[0]];
            for (int index = 0; index < GoopCutCollectBatchCells + 2; index++)
                manager.Cells[new IntVector2(index, 0)] = new GoopNativeCell { occupied = true, remainingLifespan = 10f };
            host.StartGoopCutJob(0, null, true);
            host.GoopBaselineCutCollectStep();
            Check(host.goopCutManagerKeys.Count == GoopCutCollectBatchCells + 2 && host.goopCutManagerKeyIndex == 0
                && host.goopCutManagerWmStart[0] == 79, "typed cut snapshots keys and watermark");
            host.GoopBaselineCutCollectStep();
            Check(host.goopCutManagerKeyIndex == GoopCutCollectBatchCells && host.goopCutTotalCells == GoopCutCollectBatchCells,
                "typed cut yields and preserves its exact cursor");
            IntVector2 removed = host.goopCutManagerKeys[GoopCutCollectBatchCells], added = new IntVector2(-1, 1);
            manager.Cells.Remove(removed);
            manager.Cells[added] = new GoopNativeCell { occupied = true, remainingLifespan = 10f };
            host.NoteGoopCutManagerOp(manager, host.nextGoopOpId++);
            host.GoopBaselineCutCollectStep();
            Check(host.goopCutManagerRetries[0] == 1 && host.goopCutTotalCells == 0 && host.goopCutManagerKeys == null,
                "typed cut drops staging when a newer op invalidates the watermark");
            host.GoopBaselineCutCollectStep();
            Check(host.goopCutManagerWmStart[0] == 80 && host.goopCutManagerKeys.Contains(added)
                && !host.goopCutManagerKeys.Contains(removed), "typed cut retries with a fresh key snapshot");
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutCollectStep();
            return host.goopCutManagerReadDone[0] && host.goopCutTotalCells == manager.Cells.Count
                && new HashSet<IntVector2>(host.goopCutManagerPositions[0]).SetEquals(manager.Cells.Keys);
        }
#endif


        internal static bool SweepBudgetContract(bool hard)
        {
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells((uint)(hard ? 95 : 94), OneManagerRaster(2)), 0);
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            for (int i = 0; i < 300; i++)
                manager.Cells[new IntVector2(20 + i, 30)] = new GoopNativeCell();
            // 0.03 ms / 0.04 ms per remove: 128 removes are 3.84 ms (soft only) / 5.12 ms
            // (hard overshoot) against the R4 budgets 3.0 / 4.5.
            p.removeObserver = delegate { Time.realtimeSinceStartup += (hard ? 0.00004f : 0.00003f); };
            p.TickGoopBaselineInstall();
            bool stopped = p.goopBaselineApplied == 0 && p.sent.Count == 0
                && p.goopBaselineInstallStage == GoopBaselineStageSweep
                && p.goopBaselineSweepRemoves > 0 && p.goopBaselineSweepRemoves < 300;
            bool overshoot = hard ? p.goopInstallBudgetOvershoots == 1 : p.goopInstallBudgetOvershoots == 0;
            int ticks = 1;
            while (p.clientGoopBaselinePhase != GoopBaselinePhaseIdle && ticks < 20)
            {
                p.TickGoopBaselineInstall();
                ticks++;
            }
            bool sweptAll = p.goopBaselineApplied == 1 && p.goopBaselineSweepRemoves == 300;
            Console.WriteLine("A5_sweep hard={0} stopped={1} overshoot={2} removes={3} ticks={4} contract={5}",
                hard, stopped, overshoot, p.goopBaselineSweepRemoves, ticks,
                (stopped && overshoot && sweptAll) ? "PASS" : "FAIL");
            return stopped && overshoot && sweptAll;
        }

        // A1 (#252b): a manager the snapshot does not contain must be cleared by the manifest
        // sweep through the budgeted collect/remove API, one bounded step per tick, ending in the
        // same terminal state as the legacy authoritative whole-map clear (map empty).
        internal static bool ManifestSweepStepwiseContract()
        {
            const int extras = 300;
            // Mirrors the product cap asserted by the budget gate; a smaller (N2-tuned) product
            // step still satisfies the upper bound.
            const int manifestRemovesPerStep = 128;
            EtgMultiplayerPlugin p = Client(true);
            Feed(p, SnapshotCells(96, OneManagerRaster(2)), 0);
            DeadlyDeadlyGoopManager claimManager = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[0]];
            DeadlyDeadlyGoopManager extraManager = DeadlyDeadlyGoopManager.Managers[p.goopDefinitions[1]];
            for (int i = 0; i < extras; i++)
                extraManager.Cells[new IntVector2(20 + i, 40)] = new GoopNativeCell { occupied = true };
            p.TickGoopBaselineInstall();
            int removedFirstTick = extras - extraManager.Cells.Count;
            int ticks = 1;
            while (p.clientGoopBaselinePhase != GoopBaselinePhaseIdle && ticks < 40)
            {
                p.TickGoopBaselineInstall();
                ticks++;
            }
            bool stepwise = removedFirstTick > 0 && removedFirstTick <= manifestRemovesPerStep;
            bool noWholeClear = p.goopNativeSweepBatches == 0;
            bool terminal = p.goopBaselineApplied == 1 && extraManager.Cells.Count == 0;
            bool budgetedApi = p.goopNativeRemoveCalls >= extras;
            bool claimKept = claimManager.Cells.Count == 2 && p.sent.Count >= 1;
            Console.WriteLine("A1_manifest extras={0} first={1} cap={2} sweepBatches={3} removes={4} applied={5} extraLeft={6} claimLeft={7} ticks={8} contract={9}",
                extras, removedFirstTick, manifestRemovesPerStep, p.goopNativeSweepBatches,
                p.goopNativeRemoveCalls, p.goopBaselineApplied, extraManager.Cells.Count,
                claimManager.Cells.Count, ticks,
                (stepwise && noWholeClear && terminal && budgetedApi && claimKept) ? "PASS" : "FAIL");
            return stepwise && noWholeClear && terminal && budgetedApi && claimKept;
        }
#endif
    }

    internal static class S3BaselineMain
    {
        private static int checks, mismatches;
        private static bool postfixMode;
        private static void Run(string name, bool prefixContract, Func<bool> test)
        {
            checks++;
            bool expected = postfixMode ? true : prefixContract;
            try
            {
                bool actual = test();
                if (actual != expected) throw new Exception("unexpected contract result " + actual);
                Console.WriteLine("{0} {1}", name, actual ? "CONTROL_PASS" : "DEFECT_REPRODUCED");
            }
            catch (Exception error)
            {
                mismatches++;
                Console.WriteLine("{0} HARNESS_FAIL {1}", name, error);
            }
        }
        private static int Main(string[] args)
        {
            bool prefix = args != null && args.Length > 0 && args[0] == "--prefix";
#if POST_FIX
            postfixMode = true;
#endif
            if (prefix && postfixMode) Console.WriteLine("WITNESSES_NOTE prefix flag ignored in postfix build");
            Run("C301_complete_install", true, delegate { return EtgMultiplayerPlugin.InstallContract(false, false); });
            Run("R301_unknown_definition", false, delegate { return EtgMultiplayerPlugin.InstallContract(true, false); });
            Run("R301_missing_manager", false, delegate { return EtgMultiplayerPlugin.InstallContract(false, true); });
            Run("C302_seven_newer", true, delegate { return EtgMultiplayerPlugin.AggregateContract(7); });
            Run("R302_eight_newer", false, delegate { return EtgMultiplayerPlugin.AggregateContract(8); });
            Run("C303_missing_chunk", true, delegate { return EtgMultiplayerPlugin.WatchdogContract(0); });
            Run("R303_zero_chunks", false, delegate { return EtgMultiplayerPlugin.WatchdogContract(1); });
            Run("R303_missing_part", false, delegate { return EtgMultiplayerPlugin.WatchdogContract(2); });
            Run("R303_missing_end", false, delegate { return EtgMultiplayerPlugin.WatchdogContract(3); });
#if POST_FIX
            // Positive cases that only the corrected tree satisfies.  In postfix mode `Run`
            // expects every one of them to pass, so a "fix" that merely makes the defect cases
            // pass by weakening what they assert still fails here.
            Run("P301_install_completion_clears_snapshot", true, delegate { return EtgMultiplayerPlugin.InstallCompletionClearsSnapshot(); });
            Run("P301_install_withheld_on_dropped_cell", true, delegate { return EtgMultiplayerPlugin.InstallWithheldOnDroppedCell(); });
            Run("P301_install_late_definition_completes", true, delegate { return EtgMultiplayerPlugin.InstallLateDefinitionCompletes(); });
            Run("P301_install_accepted_on_partial_write", true, delegate { return EtgMultiplayerPlugin.InstallAcceptedOnPartialWrite(); });
            Run("P301_duplicate_end_and_applied", true, delegate { return EtgMultiplayerPlugin.DuplicateEndAndApplied(); });
            Run("P303_aggregate_shared_snapshot", true, delegate { return EtgMultiplayerPlugin.AggregateSharedSnapshot(); });
            Run("P304_watchdog_steady_progress", true, delegate { return EtgMultiplayerPlugin.WatchdogSteadyProgress(); });
            Run("P304_watchdog_duplicate_part", true, delegate { return EtgMultiplayerPlugin.WatchdogDuplicatePart(); });
            Run("P304_floor_change_clears_assembly", true, delegate { return EtgMultiplayerPlugin.FloorChangeClearsAssembly(); });
            Run("same_name_definition_install", true, delegate { return EtgMultiplayerPlugin.SameNameDefinitionInstall(); });
            for (int i = 0; i < 4; i++)
            {
                int scenario = i;
                Run("baseline_operation_cut_" + i, true,
                    delegate { return EtgMultiplayerPlugin.BaselineOperationCut(scenario); });
            }
            for (int i = 0; i < 11; i++)
            {
                int scenario = i;
                Run("baseline_real_sender_" + i, true,
                    delegate { return EtgMultiplayerPlugin.SenderContract(scenario); });
            }
            Run("S4_unknown_only", true, delegate { return EtgMultiplayerPlugin.FourthRound(0); });
            Run("S4_empty_clears_old_cells", true, delegate { return EtgMultiplayerPlugin.FourthRound(1); });
            Run("S4_install_duplicate", true, delegate { return EtgMultiplayerPlugin.FourthRound(2); });
            Run("S4_cache_reopen", true, delegate { return EtgMultiplayerPlugin.FourthRound(3); });
            for (int mask = 0; mask < 8; mask++)
            {
                int flags = mask;
                Run("goop_install_guard_" + flags, true, delegate {
                    return EtgMultiplayerPlugin.InstallGuard((flags & 1) != 0,
                        (flags & 2) != 0, (flags & 4) != 0);
                });
            }
            // R1 (plan 6.1): staged commit/install framing contracts.
            Run("R1_commit_stage", true, delegate { return EtgMultiplayerPlugin.CommitStageContract(); });
            Run("R1_aggregate_reject", true, delegate { return EtgMultiplayerPlugin.AggregateRejectCommitContract(); });
            Run("R1_definition_cache", true, delegate { return EtgMultiplayerPlugin.DefinitionCacheContract(); });
            Run("R1_budget_soft", true, delegate { return EtgMultiplayerPlugin.BudgetContract(false); });
            Run("R1_budget_hard", true, delegate { return EtgMultiplayerPlugin.BudgetContract(true); });
            for (int scenario = 0; scenario < 4; scenario++)
            {
                int expiry = scenario;
                Run("R1_expiry_" + expiry, true,
                    delegate { return EtgMultiplayerPlugin.ExpiryClassificationContract(expiry); });
            }
            Run("R1_escalation", true, delegate { return EtgMultiplayerPlugin.EscalationContract(); });
            Run("R1_claim_lifecycle", true, delegate { return EtgMultiplayerPlugin.ClaimLifecycleContract(); });
            Run("R1_gc_frame", true, delegate { return EtgMultiplayerPlugin.GcFrameContract(); });
            // R2 (plan 6.1): budgeted Sweep contracts.
            Run("R2_sweep", true, delegate { return EtgMultiplayerPlugin.SweepContract(); });
            Run("R2_sweep_budget_soft", true, delegate { return EtgMultiplayerPlugin.SweepBudgetContract(false); });
            Run("R2_sweep_budget_hard", true, delegate { return EtgMultiplayerPlugin.SweepBudgetContract(true); });
            // A1 (#252b): manifest sweep extras are budgeted and drop the legacy whole-map clear.
            Run("A1_manifest_sweep_stepwise", true, delegate { return EtgMultiplayerPlugin.ManifestSweepStepwiseContract(); });
            // R3 (plan 4.4/A8/A9): cut manager cache + light-read contract.
            Run("R3_cut_cache", true, delegate { return EtgMultiplayerPlugin.CutCacheContract(); });
#if TYPED_GOOP_ADAPTER
            Run("D_typed_cut_cursor", true, delegate { return EtgMultiplayerPlugin.TypedCutCursorContract(); });
#endif
            // R4 (V3): accepted-removed within the cap publishes; over the cap still refuses.
            Run("R4_accepted_removed", true, delegate { return EtgMultiplayerPlugin.RemovalCapContract(true); });
            Run("R4_removal_cap", true, delegate { return EtgMultiplayerPlugin.RemovalCapContract(false); });
            // R5: one-time bounded JIT warm-up in the loading/pending window.
            Run("R5_warmup", true, delegate { return EtgMultiplayerPlugin.WarmupContract(); });
            Run("R5_warmup_no_manager", true, delegate { return EtgMultiplayerPlugin.WarmupNoManagerContract(); });
#endif
            Console.WriteLine("WITNESSES mode={0} checks={1} harnessMismatches={2}; contract FAIL denotes a defect",
                postfixMode ? "postfix" : "prefix", checks, mismatches);
            return mismatches == 0 ? 0 : 1;
        }
    }
}
