using System;
using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    public struct Vector2 { public static Vector2 zero; }
    public struct Vector3 { public float x, y, z; public static Vector3 zero; }
    public struct PeerHandle { public int id; }
    public static class Screen { public static int width = 1280; }
    public static class Time { public static float unscaledTime = 30f; }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 10f;
        private const int PerfReceiveBucketMs = 1;
        private bool IsClient, hosting, settlementFinalized, settlementPending, settlementVisible;
        private bool sessionStarted = true, panelOpen, nativeDeathPageOwnsSettlement, gameOverRequested;
        private uint sessionTick = 20, statsRevision = 10, settlementRevision, closingStatsRevision;
        private uint settlementFreezeTick, settlementMembershipRevision;
        private long appliedHitOrdinal = 4, settlementCommitCut, settlementIncompleteBacklog, bossesKilled;
        private long settlementIncompleteFreezes, settlementUnconfirmedFreezes, settlementAckIdMismatch;
        private long settlementProtocolRejected, settlementChecksumRejected, settlementCorrectionsApplied;
        private long settlementAckMismatch, settlementViewModelBuilds, roomLedgerEvents, statsCardRefreshUpdates;
        private long settlementCorrectionsSent, settlementCorrectionEvents, settlementCorrectionResends;
        private long settlementCorrectionCut = -1;
        private uint settlementChecksum;
        private Guid settlementId, settlementBranch, runBranchId = Guid.NewGuid();
        private byte settlementReason = 1, settlementConnectedMask, settlementIntegrity;
        private byte settlementMissingSlots, settlementUnconfirmedSlots;
        private int deferredHostHitCount, settlementTab, settlementSort;
        private byte mySlot = 1;
        private int settlementSelectedSlot = -1;
        private bool settlementSortDescending, settlementCorrectionPublished;
        private float settlementCorrectionResendUntil = -1f, settlementDrainStarted = -1f;
        private float runStartUnscaled, closingStableSince, settlementSendTimer, finalReadySendTimer;
        private byte[] finalSettlementPacket;
        private SettlementViewModel settlementView;
        private double worldUnknownDamage, perfReceiveMaxMs;
        private int[] perfReceiveHistogram = new int[1];
        private int perfReceiveSamples;
        private float sinceLastRx;
        private string link = "stub";
        private string[] settlementTabNames = { "总览", "首领", "房间", "联机" };
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, Guid> settlementIdentities = new Dictionary<int, Guid>();
        private readonly HashSet<Guid> settlementAcknowledged = new HashSet<Guid>();
        private readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
        private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();
        private readonly Dictionary<int, object> pendingEnemyHits = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingProjectileContacts = new Dictionary<int, object>();
        private readonly Dictionary<string, RoomLedgerEntry> roomLedger = new Dictionary<string, RoomLedgerEntry>();
        private readonly List<string> roomLedgerOrder = new List<string>();
        private Dictionary<string, RoomLedgerEntry> frozenRoomLedger;
        private List<string> frozenRoomOrder;
        private readonly Dictionary<string, RoomLedgerEntry> remoteRoomLedger = new Dictionary<string, RoomLedgerEntry>();
        private readonly List<string> remoteRoomOrder = new List<string>();
        private long remoteRoomLedgerRevision = -1;
        private int remoteBossesKilled;
        private readonly List<RoomLedgerShare> statsShareScratch = new List<RoomLedgerShare>();
        private sealed class Peer
        {
            public int assignedSlot;
            public Guid participantId;
            public PeerHandle handle;
            public float lastRx;
            public bool recoveryRequired;
        }
        private sealed class HitHistory { public readonly HashSet<uint> queued = new HashSet<uint>(); }
        private sealed class PlayerVitals { public uint sequence; }
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private PlayerVitals localVitals = new PlayerVitals();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private readonly List<PeerHandle> sentTargets = new List<PeerHandle>();
        private int controlFreezes;
        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
        private Guid ParticipantForSlot(int slot) { return runStats[slot].participantId; }
        private bool CoopSlotConnected(int slot) { return slot <= 1; }
        private bool ParticipantSlotReserved(int slot) { return slot <= 1; }
        private bool LocalVitalsReady() { return true; }
        private bool RosterAllDead() { return false; }
        private bool FinalReportsReady() { return true; }
        private void BeginSettlement(byte reason) { throw new InvalidOperationException("Unexpected pending fixture path"); }
        private void RefreshCardData() { }
        private void LogRunStatsShares() { }
        private void EndHostCheckpoint() { }
        private void FreezeLocalRunControls() { controlFreezes++; }
        private void PrepareSettlementItemIcons() { }
        private void BroadcastCoopLife() { }
        private void SendRunPacket(byte[] packet, PeerHandle target) { sentPackets.Add(packet); sentTargets.Add(target); }
        private void BroadcastRunPacket(byte[] packet)
        {
            foreach (Peer peer in peers.Values) SendRunPacket(packet, peer.handle);
        }
        private void LogBoth(string text) { }
        private string DisplayName(int slot) { return "P" + slot; }
        private string FormatDuration(float seconds) { return seconds.ToString(CultureInfo.InvariantCulture); }
        private double PerfQuantile(int[] values, int bucket, int samples, double fraction) { return 0d; }
        private void BuildCardStats(SettlementViewRow row, PlayerRunStats stats, int slot) { }
        private int SettlementRowCompare(SettlementViewRow first, SettlementViewRow second)
        {
            return first.slot.CompareTo(second.slot);
        }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Fixture(bool client, byte reason)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client,
                settlementReason = reason };
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats = new PlayerRunStats { participantId = Guid.NewGuid(), slot = slot,
                    damageDealt = 20d + slot, kills = 2 + slot, participation = 15f };
                stats.rooms.Add(new RoomLedgerShare { room = "fixture-room", damage = 20d, kills = 2 });
                plugin.runStats[slot] = stats;
                plugin.playerVitals[slot] = new PlayerVitals { sequence = 1 };
                plugin.finalReadyVitals[slot] = 1;
            }
            Peer peer = new Peer { assignedSlot = 1, participantId = plugin.runStats[1].participantId,
                handle = new PeerHandle { id = 2 } };
            plugin.peers[peer.handle] = peer;
            plugin.roomLedger["fixture-room"] = new RoomLedgerEntry { room = "fixture-room", damage = 80d, kills = 8 };
            plugin.roomLedgerOrder.Add("fixture-room");
            return plugin;
        }
        private static byte[] RewriteRecord(byte[] original, int kind)
        {
            byte[] packet = (byte[])original.Clone();
            uint revision = BitConverter.ToUInt32(packet, 8) + 1;
            Array.Copy(BitConverter.GetBytes(revision), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(123d), 0, packet, SettlementHeaderSize + 8, 8);
            if (kind == 0) packet[SettlementHeaderSize + StatsRecordSize] = 0;
            else Array.Copy(BitConverter.GetBytes(-1d), 0, packet, SettlementHeaderSize + StatsRecordSize + 8, 8);
            Array.Copy(BitConverter.GetBytes(SettlementChecksum(packet)), 0, packet, SettlementChecksumOffset, 4);
            return packet;
        }
        public static int Main()
        {
            Check(WireProtocol.Revision == 151 && SettlementHeaderSize == 76 && StatsRecordSize == 268,
                "unchanged protocol and table layout");
            foreach (byte reason in new byte[] { 1, 2 })
            {
                string tag = " reason=" + reason;
                EtgMultiplayerPlugin host = Fixture(false, reason);
                EtgMultiplayerPlugin client = Fixture(true, reason);
                host.deferredHostHitCount = 2;
                host.FreezeSettlement();
                byte[] original = host.finalSettlementPacket;
                client.HandleSettlement(original);
                client.SettlementEnsureView();
                Check(client.settlementFinalized && client.settlementIncompleteBacklog == 2
                    && client.settlementView.summaryDamage == "86", "first final table" + tag);
                byte[] oldAck = client.sentPackets[client.sentPackets.Count - 1];
                Peer peer = host.peers[new PeerHandle { id = 2 }];
                host.HandleSettlementAck(oldAck, peer.handle);
                Check(host.settlementAcknowledged.Contains(peer.participantId), "first real ACK consumer" + tag);
                uint oldRevision = host.settlementRevision;
                host.TickSettlement(0.35f);
                Check(host.settlementCorrectionsSent == 0 && host.settlementRevision == oldRevision,
                    "remaining backlog does not publish correction" + tag);
                host.deferredHostHitCount = 0;
                host.runStats[1].damageDealt = 99d;
                host.runStats[1].kills = 5;
                host.runStats[1].revives = 2;
                host.sessionTick += 10;
                host.appliedHitOrdinal++;
                host.TickSettlement(0.35f);
                byte[] updated = host.sentPackets[host.sentPackets.Count - 1];
                Check(updated[4] == MsgSettlement && updated.Length == original.Length
                    && host.sentTargets[host.sentTargets.Count - 1].id == 2, "actual tick send reaches stub boundary" + tag);
                Check(host.settlementRevision == oldRevision + 1 && host.settlementCorrectionsSent == 1
                    && host.settlementCorrectionEvents == 2 && host.settlementIncompleteBacklog == 0,
                    "MaybePublish creates one new complete table" + tag);
                SettlementViewModel previousView = client.settlementView;
                client.HandleSettlement(updated);
                client.SettlementEnsureView();
                Check(client.settlementRevision == host.settlementRevision && client.settlementCorrectionsApplied == 1,
                    "already finalized client accepts new revision" + tag);
                Check(client.settlementFinalized && !client.settlementPending && client.settlementVisible,
                    "correction remains a visible final table" + tag);
                Check(client.settlementCommitCut == host.settlementCommitCut && client.settlementId == host.settlementId
                    && client.settlementFreezeTick == host.settlementFreezeTick, "new coordinates consumed" + tag);
                Check(client.settlementIntegrity == SettlementIntegrityDrained && client.settlementIncompleteBacklog == 0,
                    "complete status replaces old incomplete status" + tag);
                Check(client.settlementStats[1].damageDealt == 99d && client.runStats[1].kills == 5
                    && client.settlementStats[1].revives == 2, "new statistics consumed" + tag);
                Check(!object.ReferenceEquals(previousView, client.settlementView)
                    && client.settlementView.summaryDamage == "164"
                    && client.settlementView.scopeLine.Contains("数据完整性 完整"), "cached visible summary rebuilt" + tag);
                byte[] currentAck = client.sentPackets[client.sentPackets.Count - 1];
                Check(currentAck.Length == SettlementAckSize && currentAck[4] == MsgSettlementAck
                    && currentAck[7] == ProtocolRevision && BitConverter.ToUInt32(currentAck, 8) == host.settlementRevision
                    && ReadParticipantId(currentAck, SettlementAckIdOffset) == host.settlementId
                    && BitConverter.ToInt64(currentAck, SettlementAckCutOffset) == host.settlementCommitCut,
                    "actual ACK encoder names new table" + tag);
                host.HandleSettlementAck(oldAck, peer.handle);
                Check(host.settlementAcknowledged.Count == 0, "old ACK cannot acknowledge new table" + tag);
                host.HandleSettlementAck(currentAck, peer.handle);
                Check(host.settlementAcknowledged.Contains(peer.participantId), "host accepts new encoded ACK" + tag);
                int ackCount = client.sentPackets.Count;
                long corrections = client.settlementCorrectionsApplied;
                client.HandleSettlement(updated);
                Check(client.sentPackets.Count == ackCount + 1 && client.settlementCorrectionsApplied == corrections,
                    "same revision retransmit only ACKs" + tag);
                ackCount = client.sentPackets.Count;
                client.HandleSettlement(original);
                Check(client.sentPackets.Count == ackCount && client.settlementRevision == host.settlementRevision
                    && client.settlementStats[1].damageDealt == 99d, "late old table does not undo final values" + tag);
                foreach (int kind in new int[] { 0, 1 })
                {
                    uint beforeRevision = client.settlementRevision;
                    uint beforeChecksum = client.settlementChecksum;
                    Guid beforeId = client.settlementId;
                    double firstDamage = client.settlementStats[0].damageDealt;
                    double secondDamage = client.settlementStats[1].damageDealt;
                    corrections = client.settlementCorrectionsApplied;
                    previousView = client.settlementView;
                    client.HandleSettlement(RewriteRecord(updated, kind));
                    client.SettlementEnsureView();
                    Check(client.settlementFinalized && !client.settlementPending
                        && client.settlementRevision == beforeRevision && client.settlementId == beforeId
                        && client.settlementChecksum == beforeChecksum && client.settlementStats.Count == 4
                        && client.settlementStats[0].damageDealt == firstDamage
                        && client.settlementStats[1].damageDealt == secondDamage
                        && client.settlementCorrectionsApplied == corrections && client.sentPackets.Count == ackCount
                        && object.ReferenceEquals(previousView, client.settlementView), "bad new record keeps final table kind=" + kind + tag);
                }
                Time.unscaledTime += 4f;
                int sent = host.sentPackets.Count;
                host.TickSettlement(0.35f);
                Check(host.sentPackets.Count == sent && host.settlementCorrectionsSent == 1,
                    "acknowledged correction does not republish after resend period" + tag);
            }
            Console.WriteLine("BOUNDARY synthetic_stat_inputs=true native_damage=false network_send=stub ui_renderer=stub");
            Console.WriteLine("SETTLEMENT_CORRECTION_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
