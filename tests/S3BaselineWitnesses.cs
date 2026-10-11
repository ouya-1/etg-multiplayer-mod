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
    internal static class Time { internal static float unscaledTime, realtimeSinceStartup; }
    internal struct IntVector2
    {
        internal int x, y;
        internal IntVector2(int x, int y) { this.x = x; this.y = y; }
    }
    internal sealed class GoopDefinition { internal string name; }
    internal sealed class GameObjectStub { internal bool activeInHierarchy = true; }
    internal sealed class DeadlyDeadlyGoopManager
    {
        internal readonly Hashtable Cells = new Hashtable();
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
        private bool IsClient = true, sessionStarted = true, pendingStartSeen, applyingNetworkGoop;
        private uint sessionEpoch = 1;
        private int myFloor = 1;
        private object clientLoadingFloor;
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private long goopUnknownDefinitions, goopBaselineUnknownLogged;
        private bool goopBaselineRequested, goopRepairPending, goopRepairExhausted;
        private int goopRepairStalls, goopRepairAttempts;
        private float goopBaselineRequestedAt;
        private string goopRepairReason = "";
        private readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        private ulong appliedGoopOpPrefix, goopCutApplied, goopNextExpectedOpId = 1;
        private readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        private readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private PeerHandle manualPeer = new PeerHandle { id = 100 };
        private sealed class Peer { internal int assignedSlot; }
        private readonly List<byte[]> sent = new List<byte[]>();
        private Action restoreObserver;

        private void LogBoth(string text) { }
        private static ulong GoopDefinitionFingerprint(GoopDefinition definition) { return 1; }
        private GoopDefinition ResolveGoopDefinition(string name)
        {
            foreach (GoopDefinition d in goopDefinitions) if (d != null && d.name == name) return d;
            return null;
        }
        private int GoopNativeRestoreBatch(DeadlyDeadlyGoopManager manager, List<IntVector2> positions,
            List<GoopNativeCell> cells, bool authoritative, int x, int y, HashSet<IntVector2> keep)
        {
            if (restoreObserver != null) restoreObserver();
            HashSet<IntVector2> unique = new HashSet<IntVector2>(positions);
            if (authoritative && !manager.partialWriteOnce)
            {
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
        private IDictionary GoopNativeCells(DeadlyDeadlyGoopManager manager) { return manager.Cells; }
        // The product asks a single position's residency through its own reader; the fixture's
        // native map is the same table the adapter stub above writes into, so "the map holds
        // this position" is exactly `Cells[cell] != null`.
        private bool GoopNativeTryRead(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out GoopNativeCell record)
        {
            record = new GoopNativeCell();
            if (manager == null) return false;
            object data = manager.Cells[cell];
            if (data == null) return false;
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
                Feed(p, data, 0);
                if (p.GoopInstallQueued != 2) return false;
            }
            p.TickGoopBaselineInstall();
            Time.unscaledTime = Time.realtimeSinceStartup = 10;
            p.TickGoopBaselineWatchdog();
            if (scenario == 0) return p.goopBaselineRequested && p.goopBaselineApplied == 0;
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
            if (unknownDefinition)
                Check(client.goopUnknownDefinitions == 1 && client.goopRepairPending,
                    "unknown definition requested replay");
            Check(client.GoopInstallQueued == (unknownDefinition ? 1 : 2), "queue reflects resolver outcome");
            if (missingManager) DeadlyDeadlyGoopManager.Managers.Remove(client.goopDefinitions[1]);
            client.TickGoopBaselineInstall();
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
            int calls = 0;
            bool guarded = true;
            Exception expected = new InvalidOperationException("native restore failure");
            client.restoreObserver = delegate {
                calls++;
                guarded &= client.applyingNetworkGoop;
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
            return calls > 0 && guarded && caught == throws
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

        internal static bool InstallWithheldOnPartialWrite()
        {
            EtgMultiplayerPlugin client = Client(true);
            uint aggregate;
            List<byte[]> data = Snapshot(1, out aggregate);
            DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[1]].partialWriteOnce = true;
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            bool withheld = client.sent.Count == 0
                && client.clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && client.clientGoopBaselineInstallSeen == 2
                && client.clientGoopBaselineInstallWritten == 1
                && client.clientGoopBaselineInstallDropped == 0 && Resident() == 1;
            // Every datagram reached the adapter, but one cell never landed: the
            // adapter's answer, not the queue depth, decides publication.
            client.goopBaselineRequested = false;
            Feed(client, data, 0);
            client.TickGoopBaselineInstall();
            bool published = client.sent.Count == 1 && Resident() == 2
                && client.clientGoopBaselineId == 0;
            Console.WriteLine("INSTALL_PARTIAL seen={0} written={1} packetsFirst={2} packetsAfter={3} " +
                "resident={4} contract={5}",
                client.clientGoopBaselineInstallSeen, client.clientGoopBaselineInstallWritten,
                withheld ? 0 : -1, client.sent.Count, Resident(), (withheld && published) ? "PASS" : "FAIL");
            return withheld && published;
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
            Run("P301_install_withheld_on_partial_write", true, delegate { return EtgMultiplayerPlugin.InstallWithheldOnPartialWrite(); });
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
#endif
            Console.WriteLine("WITNESSES mode={0} checks={1} harnessMismatches={2}; contract FAIL denotes a defect",
                postfixMode ? "postfix" : "prefix", checks, mismatches);
            return mismatches == 0 ? 0 : 1;
        }
    }
}
