using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace EtgMultiplayer
{
    public struct Vector2 { public static Vector2 zero; }
    public sealed class GameManager
    {
        public enum LevelOverrideState { NONE }
        public static GameManager Instance = new GameManager();
        public LevelOverrideState CurrentLevelOverrideState;
    }
    public sealed class GameStatsManager
    {
        public static GameStatsManager Instance = new GameStatsManager();
        public void RegisterStatChange(TrackedStats stat, float amount) { }
    }
    public enum TrackedStats { NUMBER_DEATHS }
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
        private const byte MsgSettlement = 0x54;
        private const float PeerTimeout = 10f;
        private bool IsClient, settlementFinalized, settlementPending, settlementVisible;
        private bool sessionStarted = true, panelOpen, nativeDeathPageOwnsSettlement;
        private uint sessionTick = 20, statsRevision = 10, settlementRevision, closingStatsRevision;
        private uint settlementFreezeTick, settlementMembershipRevision;
        private long appliedHitOrdinal = 4, settlementCommitCut, settlementIncompleteBacklog;
        private long bossesKilled, settlementIncompleteFreezes, settlementUnconfirmedFreezes;
        private long settlementProtocolRejected, settlementChecksumRejected, settlementCorrectionsApplied;
        private long settlementAckMismatch, settlementViewModelBuilds, roomLedgerEvents, statsCardRefreshUpdates;
        private uint settlementChecksum;
        private Guid settlementId, settlementBranch, runBranchId = Guid.NewGuid();
        private byte settlementReason = 1, settlementConnectedMask, settlementIntegrity;
        private byte settlementMissingSlots, settlementUnconfirmedSlots;
        private int deferredHostHitCount, mySlot = 1, settlementTab, settlementSort;
        private int settlementSelectedSlot = -1, connectedMask = 3;
        private bool settlementSortDescending, settlementCorrectionPublished;
        private float settlementCorrectionResendUntil, settlementDrainStarted = -1f;
        private float runStartUnscaled, closingStableSince, settlementSendTimer, finalReadySendTimer;
        private byte[] finalSettlementPacket;
        private SettlementViewModel settlementView;
        private double worldUnknownDamage, perfReceiveMaxMs;
        private int[] perfReceiveHistogram = new int[1];
        private int perfReceiveSamples, perfReceiveBucketMs;
        private const int PerfReceiveBucketMs = 1;
        private string link = "stub";
        private string[] settlementTabNames = { "总览", "首领", "房间", "联机" };
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, Guid> settlementIdentities = new Dictionary<int, Guid>();
        private readonly HashSet<Guid> settlementAcknowledged = new HashSet<Guid>();
        private readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
        private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();
        private readonly Dictionary<int, object> settlementPortraits = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingEnemyHits = new Dictionary<int, object>();
        private readonly Dictionary<string, RoomLedgerEntry> roomLedger = new Dictionary<string, RoomLedgerEntry>();
        private readonly List<string> roomLedgerOrder = new List<string>();
        private Dictionary<string, RoomLedgerEntry> frozenRoomLedger;
        private List<string> frozenRoomOrder;
        private readonly Dictionary<string, RoomLedgerEntry> remoteRoomLedger = new Dictionary<string, RoomLedgerEntry>();
        private readonly List<string> remoteRoomOrder = new List<string>();
        private long remoteRoomLedgerRevision = -1;
        private int remoteBossesKilled;
        private readonly List<RoomLedgerShare> statsShareScratch = new List<RoomLedgerShare>();
        private sealed class Peer { public int assignedSlot; public float lastRx; }
        private sealed class HitHistory { public readonly List<int> queued = new List<int>(); }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private int ackCalls;
        private byte freezeIntegrity = 1;
        private long freezeBacklog;

        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
        private Guid ParticipantForSlot(int slot) { return runStats[slot].participantId; }
        private bool CoopSlotConnected(int slot) { return (connectedMask & (1 << slot)) != 0; }
        private byte SettlementIntegrityNow(out long backlog) { backlog = freezeBacklog; return freezeIntegrity; }
        private void RefreshCardData() { }
        private void LogRunStatsShares() { }
        private void EndHostCheckpoint() { }
        private void RequestCoopGameOver() { }
        private void FreezeLocalRunControls() { }
        private Guid participantId;
        private void BroadcastRunPacket(byte[] packet) { }
        private void ReceiveHostVictoryOutcome() { throw new NotSupportedException("Victory replay is outside this fixture"); }
        private void ApplyClientCoopPastDuelSettlement() { throw new NotSupportedException("Past duel is outside this fixture"); }
        private void ResetTerminalCoordination() { }
        private void BroadcastCoopLife() { }
        private void SendSettlementAck() { ackCalls++; }
        private void LogBoth(string text) { }
        private void ClearSettlementIconCache() { }
        private string localPlayerName; // joined with the actual DisplayName implementation
        private string FormatDuration(float seconds) { return seconds.ToString(CultureInfo.InvariantCulture); }
        private string SettlementIntegrityText(long backlog) { return "stub"; }
        private int SettlementPendingBacklog() { return deferredHostHitCount; }
        private double PerfQuantile(int[] values, int bucket, int samples, double fraction) { return 0d; }
        private float sinceLastRx;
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

        private long? FrozenBossCount()
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("settlementBossesKilled",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return field == null ? (long?)null : (long)field.GetValue(this);
        }

        private static EtgMultiplayerPlugin Fixture(long count, bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { bossesKilled = count, IsClient = client };
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats = new PlayerRunStats { participantId = Guid.NewGuid(), slot = slot,
                    damageDealt = 20d + slot, kills = 2 + slot, revives = slot, participation = 15f,
                    departed = slot == 1, bosses = 40 + slot, cardItemsText = "223,626", cardResources = "3|1" };
                stats.cardItems.Add(223);
                stats.cardItems.Add(626);
                stats.rooms.Add(new RoomLedgerShare { room = "fixture-room", damage = 20d,
                    kills = 2, bosses = count > 0 && slot == 1 ? 1 : 0 });
                plugin.runStats[slot] = stats;
            }
            plugin.roomLedger["fixture-room"] = new RoomLedgerEntry { room = "fixture-room",
                damage = 80d, kills = 8, bosses = count > 0 ? 1 : 0 };
            plugin.roomLedgerOrder.Add("fixture-room");
            return plugin;
        }

        public static int Main()
        {
            Check(SettlementHeaderSize == 88 && SettlementRecordSize == 268, "header and existing record widths");
            Check(SettlementPacketFits, "existing packet budget predicate");
            Check(WireProtocol.ScopeOf(MsgSettlement) == WireProtocol.ScopeRun, "settlement retains run scope");
            foreach (long count in new long[] { 0, 1, 4, (long)int.MaxValue + 7 })
            {
                string tag = " count=" + count;
                Screen.width = 1280;
                EtgMultiplayerPlugin host = Fixture(count, false);
                host.FreezeSettlement();
                byte[] packet = host.finalSettlementPacket;
                Check(host.FrozenBossCount() == count, "host freeze" + tag);
                Check(packet.Length == 1160 && packet.Length <= WireProtocol.MaxInnerPayload, "packet size" + tag);
                Check(BitConverter.ToInt64(packet, 76) == count, "wire team count" + tag);
                Check(packet[13] == WireProtocol.Revision && packet[6] == 4, "existing header fields" + tag);
                EtgMultiplayerPlugin client = Fixture(0, true);
#if SETTLEMENT_EQUIPMENT_PAGES
                client.HandleSettlement(packet);
                Check(!client.settlementFinalized && client.ackCalls == 0, "table without equipment not accepted" + tag);
#endif
                host.DeliverSettlement(client);
                Check(client.settlementFinalized && client.settlementStats.Count == 4, "real handler accepts table" + tag);
                Check(client.FrozenBossCount() == count && client.bossesKilled == 0, "receiver uses frozen team fact" + tag);
                client.SettlementEnsureView();
                Check(client.settlementView.summaryBosses == count.ToString(CultureInfo.InvariantCulture), "summary" + tag);
                Check(client.settlementView.titleLine.EndsWith("首领 " + count), "title" + tag);
                Check(client.settlementView.bossLine.StartsWith("本局首领 " + count + " 个"), "boss total line" + tag);
                Check(client.settlementView.bossLines.Count == 1 && (count == 0
                    ? client.settlementView.bossLines[0].Contains("本局没有首领被击杀")
                    : client.settlementView.bossLines[0].Contains("首领 1")), "boss list follows frozen total" + tag);
                Check(client.settlementStats[1].revives == 1 && client.settlementStats[1].departed
                    && client.settlementStats[1].participantId == host.runStats[1].participantId
                    && client.settlementStats[1].cardItems[1] == 626, "record layout remains intact" + tag);
                SettlementViewModel cached = client.settlementView;
                client.bossesKilled = 77;
                client.SettlementEnsureView();
                Check(object.ReferenceEquals(cached, client.settlementView), "final cache ignores live local count" + tag);
                Screen.width = 800;
                client.SettlementEnsureView();
                Check(client.settlementView.twoRow && client.settlementView.summaryBosses == count.ToString(), "width rebuild" + tag);
                int previousAcks = client.ackCalls;
                host.DeliverSettlement(client);
                Check(client.FrozenBossCount() == count && client.ackCalls == previousAcks + 1, "same revision retransmit" + tag);
                host.bossesKilled = count + 10;
                Check(BitConverter.ToInt64(host.BuildSettlementPacket(), 76) == count, "host reserialization stays frozen" + tag);
                host.FreezeSettlement();
                Check(host.FrozenBossCount() == count, "second freeze remains frozen" + tag);
                host.SettlementEnsureView();
                Check(host.settlementView.summaryBosses == count.ToString(), "host final view stays frozen" + tag);
                client.ResetSettlement();
                Check(client.FrozenBossCount() == 0 && !client.settlementFinalized && client.settlementView == null
                    && client.settlementStats.Count == 0, "reset frozen fact and cache" + tag);
                Check(client.bossesKilled == 77, "existing live counter reset behavior unchanged" + tag);
            }
            EtgMultiplayerPlugin mixed = Fixture(1, false);
            mixed.roomLedger["ordinary"] = new RoomLedgerEntry { room = "ordinary", kills = 2 };
            mixed.roomLedgerOrder.Insert(0, "ordinary");
            mixed.SettlementEnsureView();
            Check(mixed.settlementView.rooms.Count == 2 && mixed.settlementView.bossLines.Count == 1
                && mixed.settlementView.bossLines[0].StartsWith("fixture-room"), "ordinary room never emits no-boss text alongside a kill");
            foreach (long count in new long[] { 0, 3 })
            {
                EtgMultiplayerPlugin empty = Fixture(count, false);
                empty.roomLedger.Clear();
                empty.roomLedgerOrder.Clear();
                empty.SettlementEnsureView();
                Check(empty.settlementView.rooms.Count == 1 && empty.settlementView.rooms[0].room.Contains("还没有房间入账"),
                    "empty ledger retains room placeholder " + count);
                Check(empty.settlementView.bossLines.Count == (count == 0 ? 1 : 0)
                    && (count != 0 || empty.settlementView.bossLines[0].Contains("本局没有首领被击杀")),
                    "empty ledger neither hides zero nor invents boss rooms " + count);
            }
            EtgMultiplayerPlugin roomHost = Fixture(1, false);
            PlayerRunStats rooms = roomHost.runStats[1];
            foreach (PlayerRunStats player in roomHost.runStats.Values) player.rooms.Clear();
            foreach (string name in new string[] { "gallery", "library", "vault", "hall", "cell" })
                rooms.rooms.Add(new RoomLedgerShare { room = name, damage = 10 - rooms.rooms.Count, kills = 1 });
            foreach (bool corrected in new bool[] { false, true })
            {
                if (corrected) roomHost.RepublishSettlement(); else roomHost.FreezeSettlement();
                EtgMultiplayerPlugin guest = Fixture(0, true);
                roomHost.DeliverSettlement(guest);
                guest.SettlementEnsureView();
                var localRows = roomHost.settlementStats[1].rooms;
                var guestRows = guest.settlementView.rooms;
                var overflow = guestRows.Find(r => r.room == "其它房间");
                Check(overflow != null && overflow.kills == 2 && overflow.damage == 13,
                    "two low-damage rooms stay in the other-rooms bucket; correction=" + corrected);
                Check(guestRows.Count == 4 && localRows.TrueForAll(s => guestRows.Exists(r => r.room == s.room && r.kills == s.kills)),
                    "guest sees the same room identities as the first decoded snapshot; correction=" + corrected);
            }
            // Continue from a cloned decoded row, as a restored host does. The old bucket
            // outweighs an individual room but must not displace a named room on the next write.
            var resumed = CloneRunStats(roomHost.settlementStats[1]);
            var revisited = RoomShareFor(resumed, "gallery");
            revisited.damage += 2;
            Check(resumed.rooms.Count == 4 && revisited.damage == 12, "a revisit credits the decoded named room after cloning");
            var added = RoomShareFor(resumed, "annex");
            added.damage = 20; added.kills = 1; added.bossDamage = 5; added.bosses = 1;
            var bytes = new byte[StatsRecordSize];
            roomHost.WriteRunStatsRecord(bytes, 0, 1, resumed);
            var saved = ReadRunStatsRecord(bytes, 0);
            var other = saved.rooms.Find(s => s.room == "其它房间");
            Check(saved.rooms.Count == 4 && other != null && other.damage == 21 && other.kills == 3,
                "repacked overflow absorbs the displaced vault into the existing bucket");
            var annex = RoomShareFor(saved, "annex");
            Check(annex.damage == 20 && annex.bosses == 1 && annex.bossDamage == 5 && saved.rooms.Count == 4,
                "new named room retains its identity and boss subtotal on the next read");
            var prefixHost = Fixture(0, false);
            foreach (PlayerRunStats player in prefixHost.runStats.Values) player.rooms.Clear();
            // These two distinct wire keys have the same six display digits (dde1c6).
            RoomShareFor(prefixHost.runStats[0], "r13423").damage = 3;
            RoomShareFor(prefixHost.runStats[1], "r15964").damage = 7;
            prefixHost.FreezeSettlement();
            var prefixGuest = Fixture(0, true);
            prefixHost.DeliverSettlement(prefixGuest);
            prefixGuest.SettlementEnsureView();
            Check(prefixGuest.settlementView.rooms.Count == 2 && prefixGuest.settlementView.rooms.Exists(r => r.damage == 3)
                && prefixGuest.settlementView.rooms.Exists(r => r.damage == 7), "short display prefixes do not merge separate rooms");
            // A second game can finish at the same stats revision as the first.
            uint oldRevision = prefixGuest.settlementRevision;
            Guid oldSettlement = prefixGuest.settlementId;
            prefixGuest.ResetSettlement();
            var nextHost = Fixture(1, false);
            nextHost.FreezeSettlement();
            nextHost.DeliverSettlement(prefixGuest);
            prefixGuest.SettlementEnsureView();
            Check(prefixGuest.settlementId != oldSettlement && prefixGuest.settlementRevision == oldRevision
                && prefixGuest.settlementView.rooms.Count == 1 && prefixGuest.settlementView.rooms[0].damage == 80
                && prefixGuest.settlementView.rooms[0].bosses == 1, "new game at the same revision must replace old room details");
            EtgMultiplayerPlugin incomplete = Fixture(7, false);
            incomplete.freezeIntegrity = 2;
            incomplete.freezeBacklog = 2;
            incomplete.connectedMask = 1;
            incomplete.FreezeSettlement();
            EtgMultiplayerPlugin receiver = Fixture(0, true);
            incomplete.DeliverSettlement(receiver);
            receiver.SettlementEnsureView();
            Check(receiver.FrozenBossCount() == 7 && receiver.settlementIncompleteBacklog == 2
                && receiver.settlementConnectedMask == 1 && receiver.settlementView.summaryBosses == "7",
                "incomplete disconnected table keeps actual count");
            EtgMultiplayerPlugin correction = Fixture(3, false);
            correction.FreezeSettlement();
            EtgMultiplayerPlugin finalized = Fixture(0, true);
            correction.DeliverSettlement(finalized);
            uint acceptedRevision = finalized.settlementRevision;
            correction.bossesKilled = 9;
            correction.sessionTick++;
            correction.appliedHitOrdinal++;
            correction.RepublishSettlement();
            Check(correction.FrozenBossCount() == 9 && BitConverter.ToInt64(correction.finalSettlementPacket, 76) == 9
                && correction.settlementRevision > acceptedRevision, "explicit republish freezes current count");
            EtgMultiplayerPlugin fresh = Fixture(0, true);
            correction.DeliverSettlement(fresh);
            fresh.SettlementEnsureView();
            Check(fresh.FrozenBossCount() == 9 && fresh.settlementView.summaryBosses == "9", "fresh receiver accepts republished table");
            long? previousCount = finalized.FrozenBossCount();
            uint previousChecksum = finalized.settlementChecksum;
            int previousAckCalls = finalized.ackCalls;
            correction.DeliverSettlement(finalized);
            finalized.SettlementEnsureView();
            Check(finalized.settlementRevision == correction.settlementRevision && finalized.FrozenBossCount() == 9
                && finalized.settlementView.summaryBosses == "9" && finalized.ackCalls == previousAckCalls + 1,
                "finalized receiver accepts corrected boss count and view");
            Console.WriteLine("OBSERVED finalized_client_correction_rejected="
                + (finalized.settlementRevision == acceptedRevision) + " count=" + previousCount + "->"
                + finalized.FrozenBossCount() + " checksum_unchanged="
                + (previousChecksum == finalized.settlementChecksum) + " ack_delta="
                + (finalized.ackCalls - previousAckCalls) + " native=false");
            Console.WriteLine("SETTLEMENT_BOSSES_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
