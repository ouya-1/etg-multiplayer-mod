using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public struct Vector2 { public static readonly Vector2 zero = new Vector2(); }
    public static class Time { public static float unscaledTime = 20f; }
}

public enum TrackedStats { NUMBER_DEATHS }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance;
    public float deaths;
    public int writes;
    public void RegisterStatChange(TrackedStats stat, float value)
    {
        if (stat != TrackedStats.NUMBER_DEATHS || value != 1f) throw new Exception("Unexpected stat write");
        deaths += value;
        writes++;
    }
}
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, FOYER, TUTORIAL, RESOURCEFUL_RAT, END_TIMES, CHARACTER_PAST, DEBUG_TEST }
    public static GameManager Instance = new GameManager();
    public LevelOverrideState CurrentLevelOverrideState;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void ApplyClientCoopPastDuelSettlement() { }
        private const int MaxPeers = 3;
        private const uint Magic = WireProtocol.Magic;
        private bool IsClient, settlementPending, settlementFinalized, settlementVisible;
        private bool nativeDeathPageOwnsSettlement, panelOpen, settlementCorrectionPublished;
        private int mySlot, settlementTab, settlementSort, settlementSelectedSlot;
        private bool settlementSortDescending;
        private Guid participantId, settlementId, settlementBranch, runBranchId;
        private uint sessionTick = 1, statsRevision = 1, settlementRevision, settlementFreezeTick;
        private uint settlementChecksum, settlementMembershipRevision, closingStatsRevision;
        private long appliedHitOrdinal, settlementCommitCut, settlementIncompleteBacklog, deferredHostHitCount;
        private long bossesKilled, settlementBossesKilled;
        private float settlementDurationSeconds = -1f;
        private long settlementIncompleteFreezes, settlementUnconfirmedFreezes, settlementCorrectionsApplied;
        private long settlementProtocolRejected, settlementChecksumRejected, settlementAckMismatch;
        private byte settlementIntegrity, settlementConnectedMask, settlementReason;
        private byte settlementUnconfirmedSlots, settlementMissingSlots;
        private float closingStableSince, settlementDrainStarted, settlementSendTimer, finalReadySendTimer;
        private float runStartUnscaled, settlementCorrectionResendUntil;
        private object settlementView;
        private byte[] finalSettlementPacket;
        private int acknowledgements, frozenControls, broadcasts;
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, Guid> settlementIdentities = new Dictionary<int, Guid>();
        private readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
        private readonly HashSet<Guid> settlementAcknowledged = new HashSet<Guid>();
        private readonly Dictionary<int, object> settlementPortraits = new Dictionary<int, object>();
        private byte connected = 15;

        // Duration and boss/UI aggregation remain model boundaries; the codec is extracted from current source.
        private float RunDurationSeconds() { return -1f; }
        private void RefreshCardData() { }
        private byte SettlementIntegrityNow(out long backlog) { backlog = 0; return 1; }
        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
        private Guid ParticipantForSlot(int slot) { return runStats[slot].participantId; }
        private bool CoopSlotConnected(int slot) { return (connected & (1 << slot)) != 0; }
        private void FreezeRoomLedger() { }
        private void LogRunStatsShares() { }
        private void EndHostCheckpoint() { }
        private void RequestCoopGameOver() { }
        private void FreezeLocalRunControls() { frozenControls++; }
        private void BroadcastRunPacket(byte[] packet) { if (packet[4] == MsgSettlement) broadcasts++; }
        private void BroadcastCoopLife() { }
        private void SendSettlementAck() { acknowledgements++; }
        private void ReceiveHostVictoryOutcome() { ApplyReceivedSettlement(); }
        private void ResetTerminalCoordination() { }
        private void ClearSettlementIconCache() { }
        private void LogBoth(string message) { }
        private static int checks, failures;
        private static void Check(string name, bool success)
        {
            checks++;
            if (!success) failures++;
            Console.WriteLine((success ? "PASS " : "FAIL ") + name);
        }

        private static EtgMultiplayerPlugin Fresh(bool client, int slot, Guid identity)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                IsClient = client, mySlot = slot, participantId = identity,
                runBranchId = Guid.NewGuid(), settlementReason = 1
            };
            for (int member = 0; member <= MaxPeers; member++)
                plugin.runStats[member] = new PlayerRunStats {
                    slot = member, participantId = member == slot ? identity : Guid.NewGuid(),
                    deaths = 8, revives = 3
                };
            return plugin;
        }

        private static EtgMultiplayerPlugin FinalHost(EtgMultiplayerPlugin client, byte reason, byte members,
            Guid? rowOwner = null)
        {
            EtgMultiplayerPlugin host = Fresh(false, 0, Guid.NewGuid());
            PlayerRunStats row = host.runStats[client.mySlot];
            row.participantId = rowOwner ?? client.participantId;
            // Real host inventory input; the fixed table cannot carry this whole list inline.
            ApplyCardItemsText(row, string.Join(",", System.Linq.Enumerable.Range(1000, 50)));
            host.statsRevision = 9; // First frozen table is revision 10; a republish must advance to 11.
            host.settlementReason = reason;
            host.connected = members;
            // Freezing this sender must not charge the receiver's native session stand-in.
            GameStatsManager receiverSession = GameStatsManager.Instance;
            GameStatsManager.Instance = new GameStatsManager();
            host.FreezeSettlement();
            GameStatsManager.Instance = receiverSession;
            return host;
        }

        private static void RefreshPacketChecksum(byte[] packet)
        {
            Array.Copy(BitConverter.GetBytes(SettlementChecksum(packet)), 0, packet, SettlementChecksumOffset, 4);
        }

        public static int Main()
        {
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
            GameStatsManager hostSession = new GameStatsManager { deaths = 12f };
            GameStatsManager.Instance = hostSession;
            EtgMultiplayerPlugin host = Fresh(false, 0, Guid.NewGuid());
            host.FreezeSettlement();
            Check("host-freeze-records-own-final-death-once", hostSession.deaths == 13f && hostSession.writes == 1
                && host.settlementFinalized && host.broadcasts == 1 && host.settlementStats[0].deaths == 8);
            host.FreezeSettlement();
            Check("host-repeat-freeze-does-not-recount", hostSession.writes == 1 && host.broadcasts == 1);
            Guid originalId = host.settlementId;
            host.RepublishSettlement();
            Check("host-republish-changes-id-without-recount", host.settlementId != originalId && hostSession.writes == 1);

            EtgMultiplayerPlugin client = Fresh(true, 2, Guid.NewGuid());
            EtgMultiplayerPlugin sender = FinalHost(client, 1, 15);
            GameStatsManager clientSession = new GameStatsManager { deaths = 4f };
            GameStatsManager.Instance = clientSession;
            sender.DeliverSettlement(client);
            Check("client-final-records-own-death-not-down-count", clientSession.deaths == 5f && clientSession.writes == 1
                && client.settlementStats[2].deaths == 8 && client.acknowledgements == 1
                && client.settlementStats[2].cardItems.Contains(1049));
            sender.DeliverSettlement(client);
            Check("client-repeat-final-acks-without-recount", clientSession.writes == 1 && client.acknowledgements == 2);
            Guid firstId = sender.settlementId;
            ApplyCardItemsText(sender.runStats[2], sender.runStats[2].cardItemsText + ",1050");
            sender.RepublishSettlement();
            sender.DeliverSettlement(client);
            Check("client-new-revision-applied-without-recount", client.settlementRevision == 11
                && client.settlementId != firstId && client.settlementId == sender.settlementId
                && client.settlementStats[2].cardItems.Contains(1050)
                && client.settlementCorrectionsApplied == 1 && clientSession.writes == 1
                && clientSession.deaths == 5f && client.acknowledgements == 3);
            EtgMultiplayerPlugin lateClient = Fresh(true, 2, client.participantId);
            GameStatsManager.Instance = new GameStatsManager();
            sender.DeliverSettlement(lateClient);
            Check("client-first-received-correction-records-once", lateClient.settlementRevision == 11
                && lateClient.settlementId == sender.settlementId && lateClient.settlementStats[2].cardItems.Contains(1050)
                && GameStatsManager.Instance.writes == 1);

            EtgMultiplayerPlugin winner = Fresh(true, 1, Guid.NewGuid());
            GameStatsManager.Instance = new GameStatsManager();
            FinalHost(winner, 2, 15).DeliverSettlement(winner);
            Check("victory-does-not-record-death", winner.settlementFinalized && GameStatsManager.Instance.writes == 0);
            EtgMultiplayerPlugin pending = Fresh(true, 1, Guid.NewGuid());
            pending.settlementPending = true;
            pending.runStats[1].deaths = 5;
            pending.runStats[1].revives = 4;
            Check("no-settlement-does-not-write-stat", GameStatsManager.Instance.writes == 0
                && !pending.settlementDeathRecorded && !pending.settlementFinalized);

            EtgMultiplayerPlugin disconnected = Fresh(true, 3, Guid.NewGuid());
            GameStatsManager.Instance = new GameStatsManager();
            FinalHost(disconnected, 1, 7).DeliverSettlement(disconnected);
            Check("disconnected-own-slot-does-not-record", disconnected.settlementFinalized && GameStatsManager.Instance.writes == 0);
            EtgMultiplayerPlugin foreign = Fresh(true, 1, Guid.NewGuid());
            Guid otherOwner = Guid.NewGuid();
            FinalHost(foreign, 1, 15, otherOwner).DeliverSettlement(foreign);
            Check("foreign-participant-record-does-not-record", foreign.settlementFinalized && GameStatsManager.Instance.writes == 0
                && foreign.settlementStats[foreign.mySlot].participantId == otherOwner
                && foreign.settlementStats[foreign.mySlot].cardItems.Contains(1049));

            GameStatsManager.Instance = clientSession;
            client.RecordLocalSettlementDeath();
            Check("repeated-recording-call-preserves-once-state", client.settlementDeathRecorded && clientSession.writes == 1);
            client.ResetSettlement();
            // Normal run teardown also clears the page inbox in ResetCombatSession (outside this fixture).
            // The next host can reuse revision 10 after the previous host's correction at 11.
            client.settlementEquipment.Clear();
            FinalHost(client, 1, 15).DeliverSettlement(client);
            Check("normal-reset-allows-next-run-death", client.settlementDeathRecorded && clientSession.writes == 2
                && clientSession.deaths == 6f && client.settlementRevision == 10);
            Check("host-does-not-write-remote-session", hostSession.deaths == 13f && hostSession.writes == 1);

            EtgMultiplayerPlugin invalid = Fresh(true, 1, Guid.NewGuid());
            GameStatsManager.Instance = new GameStatsManager();
            EtgMultiplayerPlugin invalidSender = FinalHost(invalid, 1, 15);
            byte[] packet = (byte[])invalidSender.finalSettlementPacket.Clone();
            Array.Copy(BitConverter.GetBytes(-1), 0, packet, SettlementHeaderSize + SettlementRecordSize + 28, 4);
            RefreshPacketChecksum(packet);
            invalidSender.DeliverSettlement(invalid, packet);
            Check("invalid-record-not-admitted-or-written", !invalid.settlementFinalized && GameStatsManager.Instance.writes == 0);
            FinalHost(invalid, 4, 15).DeliverSettlement(invalid);
            Check("out-of-range-reason-not-admitted-or-written", !invalid.settlementFinalized && GameStatsManager.Instance.writes == 0);

            foreach (GameManager.LevelOverrideState level in Enum.GetValues(typeof(GameManager.LevelOverrideState)))
            {
                if (level == GameManager.LevelOverrideState.NONE) continue;
                GameManager.Instance.CurrentLevelOverrideState = level;
                GameStatsManager.Instance = new GameStatsManager();
                EtgMultiplayerPlugin special = Fresh(true, 1, Guid.NewGuid());
                FinalHost(special, 1, 15).DeliverSettlement(special);
                Check("special-level-not-counted-" + level, special.settlementFinalized && GameStatsManager.Instance.writes == 0);
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
