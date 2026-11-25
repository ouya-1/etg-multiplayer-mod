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
        private const uint Magic = 0x4554474d;
        private const byte ProtocolRevision = 255;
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
        private void BroadcastRunPacket(byte[] packet) { broadcasts++; }
        private void BroadcastCoopLife() { }
        private void SendSettlementAck() { acknowledgements++; }
        private void ReceiveHostVictoryOutcome() { ApplyReceivedSettlement(); }
        private void ResetTerminalCoordination() { }
        private void ClearSettlementIconCache() { }
        private void LogBoth(string message) { }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] identity = new byte[16];
            Array.Copy(packet, offset, identity, 0, identity.Length);
            return new Guid(identity);
        }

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

        private static byte[] FinalPacket(EtgMultiplayerPlugin client, byte reason, byte members)
        {
            EtgMultiplayerPlugin host = Fresh(false, 0, Guid.NewGuid());
            host.runStats[client.mySlot].participantId = client.participantId;
            host.settlementReason = reason;
            host.settlementRevision = 10;
            host.settlementConnectedMask = members;
            host.settlementId = Guid.NewGuid();
            host.settlementBranch = host.runBranchId;
            for (int member = 0; member <= MaxPeers; member++)
            {
                host.settlementStats[member] = host.runStats[member];
                host.settlementIdentities[member] = host.ParticipantForSlot(member);
            }
            return host.BuildSettlementPacket();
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
            byte[] packet = FinalPacket(client, 1, 15);
            GameStatsManager clientSession = new GameStatsManager { deaths = 4f };
            GameStatsManager.Instance = clientSession;
            client.HandleSettlement(packet);
            Check("client-final-records-own-death-not-down-count", clientSession.deaths == 5f && clientSession.writes == 1
                && client.settlementStats[2].deaths == 8 && client.acknowledgements == 1);
            client.HandleSettlement(packet);
            Check("client-repeat-final-acks-without-recount", clientSession.writes == 1 && client.acknowledgements == 2);
            byte[] correction = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(11u), 0, correction, 8, 4);
            Array.Copy(Guid.NewGuid().ToByteArray(), 0, correction, SettlementIdOffset, 16);
            RefreshPacketChecksum(correction);
            client.HandleSettlement(correction);
            Check("client-new-revision-applied-without-recount", client.settlementRevision == 11
                && client.settlementCorrectionsApplied == 1 && clientSession.writes == 1
                && clientSession.deaths == 5f && client.acknowledgements == 3);
            EtgMultiplayerPlugin lateClient = Fresh(true, 2, client.participantId);
            GameStatsManager.Instance = new GameStatsManager();
            lateClient.HandleSettlement(correction);
            Check("client-first-received-correction-records-once", lateClient.settlementRevision == 11
                && GameStatsManager.Instance.writes == 1);

            EtgMultiplayerPlugin winner = Fresh(true, 1, Guid.NewGuid());
            GameStatsManager.Instance = new GameStatsManager();
            winner.HandleSettlement(FinalPacket(winner, 2, 15));
            Check("victory-does-not-record-death", winner.settlementFinalized && GameStatsManager.Instance.writes == 0);
            EtgMultiplayerPlugin pending = Fresh(true, 1, Guid.NewGuid());
            pending.settlementPending = true;
            pending.runStats[1].deaths = 5;
            pending.runStats[1].revives = 4;
            Check("no-settlement-does-not-write-stat", GameStatsManager.Instance.writes == 0
                && !pending.settlementDeathRecorded && !pending.settlementFinalized);

            EtgMultiplayerPlugin disconnected = Fresh(true, 3, Guid.NewGuid());
            GameStatsManager.Instance = new GameStatsManager();
            disconnected.HandleSettlement(FinalPacket(disconnected, 1, 7));
            Check("disconnected-own-slot-does-not-record", disconnected.settlementFinalized && GameStatsManager.Instance.writes == 0);
            EtgMultiplayerPlugin foreign = Fresh(true, 1, Guid.NewGuid());
            packet = FinalPacket(foreign, 1, 15);
            Array.Copy(Guid.NewGuid().ToByteArray(), 0, packet,
                SettlementHeaderSize + foreign.mySlot * SettlementRecordSize + SettlementIdentityOffset, 16);
            RefreshPacketChecksum(packet);
            foreign.HandleSettlement(packet);
            Check("foreign-participant-record-does-not-record", foreign.settlementFinalized && GameStatsManager.Instance.writes == 0);

            GameStatsManager.Instance = clientSession;
            client.RecordLocalSettlementDeath();
            Check("repeated-recording-call-preserves-once-state", client.settlementDeathRecorded && clientSession.writes == 1);
            client.ResetSettlement();
            client.HandleSettlement(FinalPacket(client, 1, 15));
            Check("normal-reset-allows-next-run-death", client.settlementDeathRecorded && clientSession.writes == 2
                && clientSession.deaths == 6f);
            Check("host-does-not-write-remote-session", hostSession.deaths == 13f && hostSession.writes == 1);

            EtgMultiplayerPlugin invalid = Fresh(true, 1, Guid.NewGuid());
            GameStatsManager.Instance = new GameStatsManager();
            packet = FinalPacket(invalid, 1, 15);
            Array.Copy(BitConverter.GetBytes(-1), 0, packet, SettlementHeaderSize + SettlementRecordSize + 28, 4);
            RefreshPacketChecksum(packet);
            invalid.HandleSettlement(packet);
            Check("invalid-record-not-admitted-or-written", !invalid.settlementFinalized && GameStatsManager.Instance.writes == 0);
            invalid.HandleSettlement(FinalPacket(invalid, 4, 15));
            Check("out-of-range-reason-not-admitted-or-written", !invalid.settlementFinalized && GameStatsManager.Instance.writes == 0);

            foreach (GameManager.LevelOverrideState level in Enum.GetValues(typeof(GameManager.LevelOverrideState)))
            {
                if (level == GameManager.LevelOverrideState.NONE) continue;
                GameManager.Instance.CurrentLevelOverrideState = level;
                GameStatsManager.Instance = new GameStatsManager();
                EtgMultiplayerPlugin special = Fresh(true, 1, Guid.NewGuid());
                special.HandleSettlement(FinalPacket(special, 1, 15));
                Check("special-level-not-counted-" + level, special.settlementFinalized && GameStatsManager.Instance.writes == 0);
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
