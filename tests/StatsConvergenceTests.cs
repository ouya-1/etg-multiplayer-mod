using System;
using System.Collections.Generic;

// Native values and transport acceptance are boundary stubs. Tick/handlers/wire/table are product source.
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer
{
    public class PlayerStats
    {
        public enum StatType { MovementSpeed = 0 }
        public readonly float[] values = new float[31];
        public int recalculations;
        public float GetStatValue(StatType type) { return values[(int)type]; }
        public void RecalculateStats() { recalculations++; }
    }
    public class StatModifier { public float amount; }
    public class PlayerController { public PlayerStats stats; public StatModifier m_turboEnemyBulletModifier; }
    public class GameManager
    {
        public static GameManager Instance;
        public PlayerController PrimaryPlayer;
    }
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true, IsClient, hosting, ready = true, connected = true;
        private int mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1;
        private sealed class Peer { public int assignedSlot; }
        private readonly Dictionary<int, Peer> statsPeers = new Dictionary<int, Peer>();
        private Peer FindPeerBySlot(int slot)
        {
            Peer peer;
            return statsPeers.TryGetValue(slot, out peer) ? peer : null;
        }
        private static readonly System.Reflection.FieldInfo EnemyProjectileTurboModifier =
            typeof(PlayerController).GetField("m_turboEnemyBulletModifier");
        private StatModifier nativeTurboModifier;
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly PlayerStats nativeStats = new PlayerStats();
        private readonly List<byte[]> attempts = new List<byte[]>();
        private readonly List<byte[]> accepted = new List<byte[]>();
        private readonly List<byte[]> snapshots = new List<byte[]>();
        private SendResult sendResult = SendResult.Sent;
        private bool LocalVitalsReady() { return ready; }
        private string DescribeMeterAuthority() { return "stub"; }
        private bool verboseLogs, perfReportAlways;
        private int fixtureMeterRevision, fixtureStealthSlots;
        private long fixtureMeterFaults;
        private readonly List<string> diagnostics = new List<string>();
        private int MeterDiagnosticState(out long faults, out int stealthSlots)
        {
            faults = fixtureMeterFaults;
            stealthSlots = fixtureStealthSlots;
            return fixtureMeterRevision;
        }
        private void LogBoth(string message) { diagnostics.Add(message); }
        private byte[] WrapWorldPacket(byte[] packet) { return connected ? packet : null; }
        private long worldPacketsDroppedNoSession;
        private SendResult TrySendTo(byte[] packet, PeerHandle target)
        {
            attempts.Add(packet);
            if (sendResult == SendResult.Sent || sendResult == SendResult.BufferConsumed) accepted.Add(packet);
            return sendResult;
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            byte[] wrapped = WrapWorldPacket(packet);
            if (wrapped != null) TrySendTo(wrapped, target);
        }
        private bool BroadcastWorldPacket(byte[] packet) { snapshots.Add(packet); return true; }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static float[] Values(float value)
        {
            float[] values = new float[PlayerStatsWire.StatIndexCount];
            for (int i = 0; i < values.Length; i++) values[i] = value + i;
            return values;
        }
        private static EtgMultiplayerPlugin New(bool client, float value)
        {
            EtgMultiplayerPlugin product = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            for (int slot = 1; slot <= MaxPeers; slot++) product.statsPeers[slot] = new Peer { assignedSlot = slot };
            for (int i = 0; i < PlayerStatsWire.StatIndexCount; i++)
                product.nativeStats.values[PlayerStatsWire.StatIndexAt(i)] = value + i;
            return product;
        }
        private void Tick(float dt)
        {
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController {
                stats = nativeStats, m_turboEnemyBulletModifier = nativeTurboModifier } };
            UnityEngine.Time.unscaledTime += dt;
            TickPlayerStats(dt);
        }
        private static byte[] Snapshot(uint revision, int[] slots, float[][] rows)
        {
            return PlayerStatsWire.BuildSnapshot(Magic, revision, ProtocolRevision, slots, rows, slots.Length);
        }
        private static void SteadySnapshotLoss()
        {
            EtgMultiplayerPlugin host = New(false, 10);
            for (int slot = 1; slot <= 3; slot++)
                host.AcceptPlayerStats(slot, host.BuildPlayerStatsPacket(slot, Values(20 + slot)));
            host.Tick(0);
            Check(host.snapshots.Count == 1 && host.snapshots[0].Length == 448, "four-slot initial snapshot is 448 bytes");
            uint revision = BitConverter.ToUInt32(host.snapshots[0], 8);
            EtgMultiplayerPlugin[] clients = new EtgMultiplayerPlugin[3];
            for (int i = 0; i < clients.Length; i++)
            {
                clients[i] = New(true, 20 + i + 1);
                clients[i].mySlot = i + 1;
                clients[i].Tick(0);
            }
            // Client 1 receives the initial snapshot; clients 2/3 lose it entirely.
            clients[0].HandlePlayerStatsSnapshot(host.snapshots[0]);
            host.Tick(0.1f);
            Check(host.snapshots.Count == 1, "stable snapshot is not sent each frame");
            host.Tick(0.11f);
            Check(host.snapshots.Count == 2, "stable table retransmits after the existing 0.2s timer");
            // No manufactured repair packet if the old product fails to broadcast.
            if (host.snapshots.Count > 1)
                for (int i = 0; i < clients.Length; i++) clients[i].HandlePlayerStatsSnapshot(host.snapshots[1]);
            for (int i = 0; i < clients.Length; i++)
            {
                Check(clients[i].hasStatsSnapshot && clients[i].statsSnapshotRevision == revision,
                    "lost final snapshot converges at unchanged revision client " + (i + 1));
                for (int slot = 0; slot <= 3; slot++)
                    Check(SameStatistics(clients[i].statsTable.ValuesFor(slot), host.statsTable.ValuesFor(slot)),
                        "stable mirror contains exact slot " + slot + " client " + (i + 1));
                Check(clients[i].nativeStats.recalculations == 0
                    && clients[i].nativeStats.values[4] == 24 + i + 1, "snapshot never modifies native stats client " + (i + 1));
            }
            Check(clients[0].statsSnapshotsApplied == 1, "duplicate snapshot does not count as a new revision");
            host.Tick(0.21f);
            Check(host.snapshots.Count == 3 && BitConverter.ToUInt32(host.snapshots[host.snapshots.Count - 1], 8) == revision,
                "periodic repair preserves the stable table revision");
        }
        private static void RejectedUplink()
        {
            foreach (SendResult result in new[] { SendResult.WouldBlock, SendResult.NotConnected,
                SendResult.Failed, SendResult.Dropped, SendResult.InvalidPacket })
            {
                EtgMultiplayerPlugin client = New(true, 7);
                client.sendResult = result;
                client.Tick(0);
                Check(client.attempts.Count == 1 && client.accepted.Count == 0 && client.statsReportsSent == 0
                    && !client.statsBaselineSent && !client.statsTable.Has(1), "initial rejected uplink not committed " + result);
                client.sendResult = SendResult.Sent;
                client.Tick(0.1f);
                Check(client.attempts.Count == 1, "rejected uplink retains 0.25s frequency " + result);
                client.Tick(0.16f);
                Check(client.attempts.Count == 2 && client.accepted.Count == 1 && client.statsReportsSent == 1
                    && client.statsBaselineSent && client.statsTable.ValuesFor(1)[0] == 7,
                    "baseline retries after rejection " + result);
            }
            foreach (SendResult result in new[] { SendResult.Sent, SendResult.BufferConsumed })
            {
                EtgMultiplayerPlugin client = New(true, 9);
                client.sendResult = result;
                client.Tick(0);
                Check(client.statsBaselineSent && !client.statsDirty && client.statsReportsSent == 1,
                    "accepted transport outcomes commit send state " + result);
            }
            EtgMultiplayerPlugin changed = New(true, 1);
            changed.Tick(0);
            changed.nativeStats.values[0] = 2;
            changed.NoteLocalStatDirty(); changed.sendResult = SendResult.WouldBlock;
            changed.Tick(0.26f);
            Check(changed.statsDirty && changed.statsLastSent[0] == 1 && changed.statsTable.ValuesFor(1)[0] == 1,
                "changed rejected uplink preserves old sent values and dirty");
            changed.nativeStats.values[0] = 3; changed.sendResult = SendResult.Sent;
            changed.Tick(0.26f);
            Check(changed.statsLastSent[0] == 3 && changed.statsTable.ValuesFor(1)[0] == 3
                && changed.accepted.Count == 2, "retry collects newest native values rather than stale rejected sample");
        }
        private static void SelfDriftRecovery()
        {
            EtgMultiplayerPlugin client = New(true, 5);
            client.Tick(0);
            byte[] stale = Snapshot(10, new[] { 1 }, new[] { Values(3) });
            client.HandlePlayerStatsSnapshot(stale);
            Check(client.statsDirty && !client.statsBaselineSent && client.nativeStats.values[0] == 5,
                "self drift queues forced send without writing native values");
            client.Tick(0.1f);
            Check(client.attempts.Count == 1, "self drift does not bypass minimum send interval");
            client.Tick(0.16f);
            Check(client.accepted.Count == 2 && BitConverter.ToSingle(client.accepted[client.accepted.Count - 1], 9) == 5,
                "unchanged local values really resend after self drift");
            // Transport accepted that corrective report, but UDP can still lose it.
            // A same-revision host snapshot must trigger another correction, not be ignored forever.
            client.HandlePlayerStatsSnapshot(stale);
            client.Tick(0.26f);
            Check(client.accepted.Count == 3 && client.statsSnapshotsApplied == 1,
                "lost corrective uplink recovers from repeated same-revision drift");
            client.HandlePlayerStatsSnapshot(Snapshot(11, new[] { 1 }, new[] { Values(5) }));
            client.Tick(0.26f);
            int acceptedCount = client.accepted.Count;
            client.HandlePlayerStatsSnapshot(Snapshot(11, new[] { 1 }, new[] { Values(5) }));
            client.Tick(0.26f);
            Check(client.accepted.Count == acceptedCount && !client.statsDirty && client.statsBaselineSent,
                "matching self row does not cause periodic upstream echo");
            client.HandlePlayerStatsSnapshot(stale);
            Check(client.statsSnapshotRevision == 11 && !client.statsDirty,
                "strictly older snapshot cannot queue a stale correction");
        }
        private static void GatesDedupReset()
        {
            EtgMultiplayerPlugin client = New(true, 6);
            client.sessionStarted = false; client.Tick(1);
            Check(client.attempts.Count == 0, "session gate blocks baseline");
            client.sessionStarted = true; client.ready = false; client.Tick(1);
            Check(client.attempts.Count == 0, "vitals readiness blocks baseline");
            client.ready = true; client.connected = false; client.Tick(0);
            Check(!client.statsBaselineSent && client.statsReportsSent == 0 && client.attempts.Count == 0,
                "real send wrapper rejection leaves baseline pending");
            client.connected = true; client.Tick(0.26f);
            Check(client.statsBaselineSent && client.accepted.Count == 1, "reconnected wrapper allows pending baseline");
            for (int i = 0; i < 10; i++) client.NoteLocalStatDirty();
            client.Tick(0.26f);
            Check(client.accepted.Count == 1 && !client.statsDirty && client.statsDedupSkipped == 1,
                "ordinary same-value recalculations still deduplicate");
            client.nativeStats.values[0] = 8; client.NoteLocalStatDirty(); client.Tick(0.1f);
            Check(client.accepted.Count == 1, "changed report keeps bounded frequency");
            client.Tick(0.16f);
            Check(client.accepted.Count == 2 && client.statsLastSent[0] == 8, "changed value sends at next eligible tick");
            client.HandlePlayerStatsSnapshot(Snapshot(200, new[] { 0 }, new[] { Values(10) }));
            client.ResetPlayerStatsSession();
            Check(!client.hasStatsSnapshot && !client.statsBaselineSent && client.statsTable.Count == 0
                && client.statsSnapshotRows.Count == 0, "reset clears mirror and both baseline states");
            client.Tick(0);
            Check(client.accepted.Count == 3 && client.statsBaselineSent, "reset sends same native value as fresh baseline");
            client.HandlePlayerStatsSnapshot(Snapshot(1, new[] { 0 }, new[] { Values(11) }));
            Check(client.statsSnapshotRevision == 1 && client.statsTable.ValuesFor(0)[0] == 11,
                "reset admits a lower new-session snapshot revision");
            client.HandlePlayerStatsSnapshot(new byte[12]);
            Check(client.statsSnapshotRejected == 1 && client.statsTable.ValuesFor(0)[0] == 11,
                "malformed snapshot rejected without changing mirror");
            Check(client.nativeStats.recalculations == 0 && client.nativeStats.values[0] == 8,
                "all recovery paths only observe native stats");
            EtgMultiplayerPlugin host = New(false, 1);
            host.AcceptPlayerStats(2, host.BuildPlayerStatsPacket(1, Values(4)));
            Check(host.statsSlotMismatch == 1 && host.statsTable.Has(2) && !host.statsTable.Has(1),
                "host still uses connection slot rather than declared slot");
            host.Tick(0);
            host.AcceptPlayerStats(2, host.BuildPlayerStatsPacket(2, Values(4)));
            Check(host.statsAccepted == 1, "identical host report preserves value deduplication");
        }
        private static void MissingSelfRowRecovery()
        {
            EtgMultiplayerPlugin client = New(true, 5);
            EtgMultiplayerPlugin host = New(false, 10);
            client.Tick(0);
            host.Tick(0);
            client.HandlePlayerStatsSnapshot(host.snapshots[0]);
            Check(client.statsDirty && !client.statsBaselineSent && client.statsTable.ValuesFor(1)[0] == 5,
                "missing self row preserves local mirror and queues baseline after lost initial report");
            client.Tick(0.1f);
            Check(client.accepted.Count == 1, "missing self row preserves minimum send interval");
            client.Tick(0.16f);
            Check(client.accepted.Count == 2, "missing self row resends unchanged native stats");
            host.Tick(0.21f);
            client.HandlePlayerStatsSnapshot(host.snapshots[host.snapshots.Count - 1]);
            client.Tick(0.26f);
            Check(client.accepted.Count == 3 && client.statsSnapshotsApplied == 1,
                "same revision snapshot retries when both initial and corrective reports were lost");
            host.AcceptPlayerStats(1, client.accepted[client.accepted.Count - 1]);
            host.Tick(0.21f);
            client.HandlePlayerStatsSnapshot(host.snapshots[host.snapshots.Count - 1]);
            client.Tick(0.26f);
            Check(client.accepted.Count == 3 && SameStatistics(host.statsTable.ValuesFor(1), client.statsTable.ValuesFor(1)),
                "self row acknowledgement ends resends with converged host values");
            client.HandlePlayerStatsSnapshot(host.snapshots[0]);
            client.Tick(0.26f);
            Check(client.accepted.Count == 3 && !client.statsDirty && client.statsBaselineSent,
                "older missing self snapshot cannot restart resends");
            client.HandlePlayerStatsSnapshot(Snapshot(100, new int[0], new float[0][]));
            client.Tick(0.26f);
            Check(client.accepted.Count == 4 && client.nativeStats.values[0] == 5 && client.nativeStats.recalculations == 0,
                "empty current snapshot requests real local values without native mutation");
        }
        private static void EnemySpeedConvergence()
        {
            EtgMultiplayerPlugin client = New(true, 1);
            EtgMultiplayerPlugin host = New(false, 1);
            client.nativeTurboModifier = new StatModifier { amount = 1.3f };
            client.nativeStats.values[23] = 1.3f * 0.85f;
            client.nativeStats.values[25] = 1.2f;
            client.Tick(0);
            byte[] report = client.accepted[0];
            Check(report.Length == 113 && report[6] == 21 && report[103] == 25 && report[108] == 23,
                "report appends stat23 without moving charge stat25");
            Check(Math.Abs(BitConverter.ToSingle(report, 109) - 0.85f) < 0.00001f
                && BitConverter.ToSingle(report, 104) == 1.2f, "report normalizes Turbo without changing charge");
            host.AcceptPlayerStats(1, report); host.Tick(0);
            client.HandlePlayerStatsSnapshot(host.snapshots[0]); client.Tick(0.26f);
            Check(client.statsSelfDrift == 0 && client.accepted.Count == 1,
                "normalized stat23 snapshot does not create a self-drift loop");
            client.nativeStats.values[23] = 1.3f;
            client.NoteLocalStatDirty(); client.Tick(0.26f);
            Check(client.accepted.Count == 2 && client.statsLastSent[20] == 1f && client.statsLastSent[19] == 1.2f,
                "stat23-only drop updates report while charge is unchanged");
            host.AcceptPlayerStats(1, client.accepted[1]); host.Tick(0.21f);
            client.HandlePlayerStatsSnapshot(host.snapshots[host.snapshots.Count - 1]);
            Check(client.statsTable.ValuesFor(1)[20] == 1f && client.statsSelfDrift == 0,
                "new stat23 value converges without rewriting the native Turbo value");
            Check(client.nativeStats.values[23] == 1.3f && client.nativeStats.recalculations == 0,
                "enemy-speed transport remains observational");
            client.myFloor++;
            client.Tick(0);
            Check(client.accepted.Count == 3 && client.statsBaselineSent && client.statsLastSent[19] == 1.2f,
                "floor change sends a fresh baseline retaining charge");
            host.hostFloorCounter++;
            host.AcceptPlayerStats(1, client.accepted[2]); host.Tick(0);
            Check(host.statsTable.ValuesFor(1)[19] == 1.2f && host.statsTable.ValuesFor(1)[20] == 1f,
                "new-floor report before host tick retains both values");
        }

        private static void QuietDiagnostics()
        {
            EtgMultiplayerPlugin host = New(false, 1);
            host.LogPlayerStatsWindow(10f);
            host.playerStatsSnapshotsSent++;
            host.statsSendSkipped++;
            host.LogPlayerStatsWindow(15f);
            Check(host.diagnostics.Count == 1, "steady snapshot and skip counters do not repeat a stats window");
            host.LogPlayerStatsWindow(70f);
            Check(host.diagnostics.Count == 2 && host.diagnostics[1].Contains(":snap1"), "quiet heartbeat keeps cumulative counters");
            host.statsTable.Apply(0, Values(2));
            host.LogPlayerStatsWindow(75f);
            host.fixtureMeterRevision++;
            host.LogPlayerStatsWindow(80f);
            host.fixtureStealthSlots++;
            host.LogPlayerStatsWindow(85f);
            Check(host.diagnostics.Count == 5, "stats, meter and stealth transitions report without waiting for heartbeat");
            host.statsRejected++;
            host.LogPlayerStatsWindow(90f);
            host.fixtureMeterFaults++;
            host.LogPlayerStatsWindow(95f);
            Check(host.diagnostics.Count == 7 && host.diagnostics[5].Contains(":pktrej1"), "new stats and meter failures are not suppressed");
            host.ResetPlayerStatsSession();
            host.LogPlayerStatsWindow(100f);
            Check(host.diagnostics.Count == 8, "session reset emits a new baseline");
            host.verboseLogs = true;
            host.LogPlayerStatsWindow(105f);
            host.verboseLogs = false;
            host.perfReportAlways = true;
            host.LogPlayerStatsWindow(110f);
            Check(host.diagnostics.Count == 10, "verbose and perf preserve legacy stats cadence");
        }

        public static int Main()
        {
            SteadySnapshotLoss(); RejectedUplink(); SelfDriftRecovery(); GatesDedupReset();
            EnemySpeedConvergence();
            MissingSelfRowRecovery();
            QuietDiagnostics();
            Console.WriteLine("STATS_CONVERGENCE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
