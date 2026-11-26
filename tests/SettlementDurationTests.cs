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
    public static class Time
    {
        private static float now;
        public static float stepPerRead;
        public static float unscaledTime
        {
            get { float sampled = now; now += stepPerRead; return sampled; }
            set { now = value; }
        }
    }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private void ApplyClientCoopPastDuelSettlement() { }
        private const int MaxPeers = 3;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const byte MsgSettlement = 0x54;
        private const float PeerTimeout = 10f;
        private const int PerfReceiveBucketMs = 1;
        private bool IsClient, settlementFinalized, settlementPending, settlementVisible;
        private bool sessionStarted = true, panelOpen, nativeDeathPageOwnsSettlement;
        private uint sessionTick = 20, statsRevision = 10, settlementRevision, closingStatsRevision;
        private uint settlementFreezeTick, settlementMembershipRevision;
        private long appliedHitOrdinal = 4, settlementCommitCut, settlementIncompleteBacklog, bossesKilled;
        private long settlementIncompleteFreezes, settlementUnconfirmedFreezes, settlementProtocolRejected;
        private long settlementChecksumRejected, settlementCorrectionsApplied, settlementAckMismatch;
        private long settlementViewModelBuilds, roomLedgerEvents, statsCardRefreshUpdates;
        private uint settlementChecksum;
        private Guid settlementId, settlementBranch, runBranchId = Guid.NewGuid();
        private byte settlementReason = 1, settlementConnectedMask, settlementIntegrity;
        private byte settlementMissingSlots, settlementUnconfirmedSlots;
        private int deferredHostHitCount, mySlot = 1, settlementTab, settlementSort;
        private int settlementSelectedSlot = -1;
        private bool settlementSortDescending, settlementCorrectionPublished;
        private float settlementCorrectionResendUntil, settlementDrainStarted = -1f;
        private float runStartUnscaled = 0f, closingStableSince, settlementSendTimer, finalReadySendTimer;
        private byte[] finalSettlementPacket;
        private SettlementViewModel settlementView;
        private double worldUnknownDamage, perfReceiveMaxMs;
        private int[] perfReceiveHistogram = new int[1];
        private int perfReceiveSamples;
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
        private float sinceLastRx;
        private int ackCalls;
        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
        private Guid ParticipantForSlot(int slot) { return runStats[slot].participantId; }
        private bool CoopSlotConnected(int slot) { return slot <= 1; }
        private byte SettlementIntegrityNow(out long backlog) { backlog = deferredHostHitCount; return backlog > 0 ? (byte)2 : (byte)1; }
        private void RefreshCardData() { }
        private void LogRunStatsShares() { }
        private void EndHostCheckpoint() { }
        private void RequestCoopGameOver() { }
        private void FreezeLocalRunControls() { }
        private Guid participantId;
        private void BroadcastRunPacket(byte[] packet) { }
        private void BroadcastCoopLife() { }
        private void SendSettlementAck() { ackCalls++; }
#if TERMINAL_COORDINATION
        private void ReceiveHostVictoryOutcome() { ApplyReceivedSettlement(); }
#endif
        private void ResetTerminalCoordination() { }
        private void LogBoth(string text) { }
        private void ClearSettlementIconCache() { }
        private string DisplayName(int slot) { return "P" + slot; }
        private string SettlementIntegrityText(long backlog) { return "stub"; }
        private int SettlementPendingBacklog() { return deferredHostHitCount; }
        private double PerfQuantile(int[] values, int bucket, int samples, double fraction) { return 0d; }
        private void BuildCardStats(SettlementViewRow row, PlayerRunStats stats, int slot) { }
        private int SettlementRowCompare(SettlementViewRow first, SettlementViewRow second) { return first.slot.CompareTo(second.slot); }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private float? FrozenDuration()
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("settlementDurationSeconds",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return field == null ? (float?)null : (float)field.GetValue(this);
        }
        private static EtgMultiplayerPlugin Fixture(bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client };
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerRunStats stats = new PlayerRunStats { participantId = Guid.NewGuid(), slot = slot,
                    damageDealt = 20d + slot, kills = 2 + slot, revives = slot, participation = 15f,
                    cardItemsText = "223,626", cardResources = "3|1" };
                stats.cardItems.Add(223);
                stats.cardItems.Add(626);
                plugin.runStats[slot] = stats;
            }
            return plugin;
        }
        public static int Main()
        {
            Check(SettlementHeaderSize == 88 && StatsRecordSize == 268,
                "table widths");
            Check(SettlementPacketFits && SettlementAckSize == 60, "existing packet budget and unchanged ACK width");
            Check(FormatDuration(0f) == "0:00:00", "literal zero duration format");
            Check(FormatDuration(123.75f) == "0:02:03", "literal nonzero duration format");
            foreach (float elapsed in new float[] { 0f, 123.75f, -1f })
            {
                string tag = " elapsed=" + elapsed;
                Screen.width = 1280;
                Time.unscaledTime = 200f;
                EtgMultiplayerPlugin host = Fixture(false);
                host.runStartUnscaled = elapsed < 0f ? -1f : 200f - elapsed;
                Check(host.FrozenDuration() == -1f, "initial unknown frozen value" + tag);
                host.FreezeSettlement();
                byte[] packet = host.finalSettlementPacket;
                string display = elapsed < 0f ? "未知" : FormatDuration(elapsed);
                Check(host.FrozenDuration() == elapsed && host.RunDurationSeconds() == elapsed, "first host freeze" + tag);
                Check(packet.Length == 1160 && BitConverter.ToSingle(packet, 84) == elapsed, "wire duration" + tag);
                Time.unscaledTime = 270f;
                EtgMultiplayerPlugin client = Fixture(true);
                client.runStartUnscaled = 250f;
                host.DeliverSettlement(client);
                client.SettlementEnsureView();
                Check(client.settlementFinalized && client.FrozenDuration() == elapsed, "different local start receives host duration" + tag);
                Check(client.settlementView.summaryDuration == display && client.RunDurationSeconds() == elapsed,
                    "visible final summary" + tag);
                string title = client.settlementView.titleLine;
                string bossLine = client.settlementView.bossLine;
                client.sessionStarted = false;
                Time.unscaledTime = 370f;
                Screen.width = 800;
                client.playerNames[1] = "renamed";
                client.settlementSort = 1;
                client.SettlementEnsureView();
                Check(client.settlementView.twoRow && client.settlementView.summaryDuration == display
                    && client.settlementView.titleLine == title && client.settlementView.bossLine == bossLine,
                    "stopped session and real input rebuild stay frozen" + tag);
                int previousAck = client.ackCalls;
                host.DeliverSettlement(client);
                Check(client.FrozenDuration() == elapsed && client.ackCalls == previousAck + 1,
                    "same revision retransmit stays frozen" + tag);
                host.RepublishSettlement();
                Check(host.FrozenDuration() == elapsed && BitConverter.ToSingle(host.finalSettlementPacket, 84) == elapsed,
                    "stat correction retains first ending duration" + tag);
                EtgMultiplayerPlugin fresh = Fixture(true);
                fresh.runStartUnscaled = Time.unscaledTime;
                host.DeliverSettlement(fresh);
                Check(fresh.FrozenDuration() == elapsed && fresh.RunDurationSeconds() == elapsed,
                    "fresh client first receives republished duration" + tag);
                Check(client.settlementStats[1].revives == 1 && client.settlementStats[1].cardItems[1] == 626
                    && client.settlementStats[1].participantId == host.runStats[1].participantId,
                    "record data remains correctly placed" + tag);
                client.ResetSettlement();
                Check(client.FrozenDuration() == -1f && !client.settlementFinalized && client.settlementView == null,
                    "reset restores unknown" + tag);
                client.IsClient = false;
                client.sessionStarted = true;
                client.runStartUnscaled = 360f;
                client.FreezeSettlement();
                Check(client.FrozenDuration() == 10f, "new ending captures new elapsed" + tag);
            }
            Time.unscaledTime = 22f;
            Time.stepPerRead = 2f;
            EtgMultiplayerPlugin ticking = Fixture(false);
            ticking.runStartUnscaled = 20f;
            ticking.SettlementEnsureView();
            Time.stepPerRead = 0f;
            Check(ticking.settlementView.titleLine.Contains("战斗时长 2s")
                && ticking.settlementView.bossLine.EndsWith("战斗时长 2s"), "one elapsed-time sample for both view titles");
            Time.unscaledTime = 20f;
            EtgMultiplayerPlugin pending = Fixture(false);
            pending.runStartUnscaled = 10f;
            Check(pending.RunDurationSeconds() == 10f, "pending elapsed uses existing local definition");
            Time.unscaledTime = 25f;
            Check(pending.RunDurationSeconds() == 15f, "pre-final elapsed continues normally");
            pending.runStartUnscaled = -1f;
            pending.settlementDrainStarted = 20f;
            Check(pending.RunDurationSeconds() == 5f, "existing drain-start fallback retained");
            Time.unscaledTime = 50f;
            EtgMultiplayerPlugin recordHost = Fixture(false);
            recordHost.FreezeSettlement();
            byte[] badRecord = (byte[])recordHost.finalSettlementPacket.Clone();
            Array.Copy(BitConverter.GetBytes(33f), 0, badRecord, 84, 4);
            Array.Copy(BitConverter.GetBytes(123d), 0, badRecord, SettlementHeaderSize + 8, 8);
            Array.Copy(BitConverter.GetBytes(-1d), 0, badRecord, SettlementHeaderSize + StatsRecordSize + 8, 8);
            Array.Copy(BitConverter.GetBytes(SettlementChecksum(badRecord)), 0, badRecord, SettlementChecksumOffset, 4);
            EtgMultiplayerPlugin recordClient = Fixture(true);
            recordHost.DeliverSettlement(recordClient, badRecord);
            Check(!recordClient.settlementFinalized && recordClient.settlementStats.Count == 0
                && recordClient.FrozenDuration() == -1f && recordClient.runStats[0].damageDealt == 20d
                && recordClient.runStats[1].damageDealt == 21d && recordClient.settlementChecksum == 0
                && recordClient.ackCalls == 0, "valid duration with later bad record cannot partially apply");
            recordHost.DeliverSettlement(recordClient);
            Check(recordClient.settlementFinalized && recordClient.FrozenDuration() == 50f
                && recordClient.settlementStats.Count == 4, "valid table after bad record remains acceptable");
            foreach (float invalid in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -0.5f, -2f })
            {
                Time.unscaledTime = 50f;
                EtgMultiplayerPlugin host = Fixture(false);
                host.FreezeSettlement();
                byte[] invalidPacket = (byte[])host.finalSettlementPacket.Clone();
                Array.Copy(BitConverter.GetBytes(invalid), 0, invalidPacket, 84, 4);
                Array.Copy(BitConverter.GetBytes(SettlementChecksum(invalidPacket)), 0, invalidPacket, SettlementChecksumOffset, 4);
                EtgMultiplayerPlugin client = Fixture(true);
                host.DeliverSettlement(client, invalidPacket);
                Check(!client.settlementFinalized && client.settlementStats.Count == 0 && client.ackCalls == 0
                    && client.FrozenDuration() == -1f, "invalid new duration rejected " + invalid);
                host.DeliverSettlement(client);
                uint checksum = client.settlementChecksum;
                host.DeliverSettlement(client, invalidPacket);
                Check(client.settlementFinalized && client.FrozenDuration() == 50f && client.settlementStats.Count == 4
                    && client.settlementChecksum == checksum && client.ackCalls == 1,
                    "invalid retransmit cannot pollute accepted duration " + invalid);
            }
            Console.WriteLine("BOUNDARY run_elapsed_not_native_TIME_PLAYED=true game_network_ui=stub correction_finalized_receiver_not_verified=true");
            Console.WriteLine("SETTLEMENT_DURATION_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
