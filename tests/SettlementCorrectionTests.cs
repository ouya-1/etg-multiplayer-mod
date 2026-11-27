using System;
using System.Collections.Generic;
using System.Globalization;

namespace UnityEngine
{
    public static class Object
    {
        public static void DontDestroyOnLoad(object target) { }
    }
}

namespace EtgMultiplayer
{
    public struct Vector2
    {
        public static Vector2 zero;
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Vector3 { public float x, y, z; public static Vector3 zero; }
    public sealed class HealthHaver { public bool IsDead; }
    public sealed class PlayerController
    {
        public HealthHaver healthHaver = new HealthHaver();
        public readonly HashSet<string> inputs = new HashSet<string>();
        public void ClearInputOverride(string name) { inputs.Remove(name); }
    }
    public struct PeerHandle { public int id; }
    public static class Screen { public static int width = 1280; }
    public static class Time { public static float unscaledTime = 30f; }
    public class BossNativePresentationDriver
    {
        public enum Exit { Completed }
        public Exit Result;
    }
    public static class PastSceneWire
    {
        public const byte Outcome = 13;
        public sealed class Frame { public byte Kind; public uint Id; public float[] Values; }
    }
    public sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public int pauses, gameOvers;
        public bool IsPaused, IsFoyer, IsLoadingLevel;
        public static bool throwOnGameOver;
        public PlayerController PrimaryPlayer = new PlayerController();
        public object gameObject = new object();
        public void PauseRaw(bool preventUnpausing) { pauses++; IsPaused = true; }
        public void DoGameOver()
        {
            if (!EtgMultiplayerPlugin.CoopGameOverPrefix()) return;
            if (throwOnGameOver) throw new InvalidOperationException("fixture native game-over failure");
            gameOvers++;
            PauseRaw(true);
        }
        public void ForceUnpause() { IsPaused = false; }
    }
    public sealed class AmmonomiconController
    {
        public static AmmonomiconController ForceInstance = new AmmonomiconController();
        public static int opens;
        public void OpenAmmonomicon(bool death, bool victory)
        { if (EtgMultiplayerPlugin.CoopVictoryPagePrefix(death, victory)) opens++; }
    }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void ApplyClientCoopPastDuelSettlement() { }
        private const int MaxPeers = 3;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 10f;
        private const int PerfReceiveBucketMs = 1;
        private bool IsClient, hosting, settlementFinalized, settlementPending, settlementVisible;
        private bool testSlotOneConnected = true;
        private bool sessionStarted = true, panelOpen, nativeDeathPageOwnsSettlement, gameOverRequested;
        private bool nativeGameOverEntryPending;
        private bool victorySettlementRequested, hostFloorLoading;
        private bool pastSceneActive;
        private bool pastSceneApplyingControl;
        private int teamCloneSlot;
        private long gameOverRequests, gameOverRequestFailures;
        private uint rosterRevision = 5;
        private string deathSummaryOpenReport;
        private readonly Dictionary<int, object> rescueChannels = new Dictionary<int, object>();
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
        private bool CoopSlotConnected(int slot) { return slot == 0 || slot == 1 && testSlotOneConnected; }
        private bool testTeamWiped = true, ClientRecoveryBlocked;
        private bool CoopTeamWiped(int fallingSlot) { return testTeamWiped; }
        private string CoopSlotSummary() { return "fixture"; }
        private long coopWipeReleases;
        private long coopWipeStateReleases;
        private string coopWipeVerdictSnapshot;
        private float wipeHoldSeconds;
        private bool ParticipantSlotReserved(int slot) { return slot <= 1; }
        private bool LocalVitalsReady() { return true; }
        private bool RosterAllDead() { return false; }
        private bool testHeroClaims;
        private bool TryBeginHeroSacrifice()
        {
            bool claims = testHeroClaims;
            testHeroClaims = false;
            return claims;
        }
        private bool testCloneClaims;
        private bool TryBeginTeamClone()
        {
            bool claims = testCloneClaims;
            testCloneClaims = false;
            return claims;
        }
        private bool testGunSoulClaims;
        private bool TryBeginGunSoulReset() { return testGunSoulClaims; }
        private void CaptureSettlementPortraits() { }
        private void CaptureRuntimeWeaponIcons() { }
        private void RecordLocalSettlementDeath() { }
        private void RefreshCardData() { }
        private void LogRunStatsShares() { }
        private void EndHostCheckpoint() { }
        private void FreezeLocalRunControls() { controlFreezes++; GameManager.Instance.PrimaryPlayer.inputs.Add(CoopResultsInput); }
        private void ClearPastScene() { pastSceneActive = false; }
        private void ClearBossDeathView() { }
#if !TERMINAL_COORDINATION
        private bool clientVictoryPageOpening;
#endif
        private int guideEndingMoveNextDepth, convictEndingMoveNextDepth;
        private long guideEndingCompleted, convictEndingCompleted;
        private sealed class EndingReplayLease
        {
            public bool Finished, NativeVictoryReached;
            public BossNativePresentationDriver Driver;
        }
        private EndingReplayLease guideEndingReplay, convictEndingReplay;
        private sealed class FloorDescriptor { public string scene; }
        private FloorDescriptor currentFloorDescriptor;
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private void PublishPastScene(PastSceneWire.Frame frame, bool control)
        {
            pastSceneControls[frame.Id] = new byte[0][];
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private uint receivedCoopLifeRevision;
        private bool hasCoopLifeRevision;
        private int myFloor = 6;
        private long coopLifeStaleSlots;
        private enum CoopRevivalKind { Ordinary, FriendshipCookie, HeroSacrifice, Chest, ChestImmediate, Boss }
        private void SetCoopChestMode(bool enabled) { }
        private void ApplyHeroSacrificePause() { }
        private void ApplyLocalCoopRevival() { }
        private void PrepareSettlementItemIcons() { }
        private void BroadcastCoopLife() { }
        private void SendRunPacket(byte[] packet, PeerHandle target) { sentPackets.Add(packet); sentTargets.Add(target); }
        private void BroadcastRunPacket(byte[] packet)
        {
            foreach (Peer peer in peers.Values) SendRunPacket(packet, peer.handle);
        }
        private void LogBoth(string text) { }
        private void DownLocalPlayer(PlayerController player) { }
        private string DisplayName(int slot) { return "P" + slot; }
        private string FormatDuration(float seconds) { return seconds.ToString(CultureInfo.InvariantCulture); }
        private double PerfQuantile(int[] values, int bucket, int samples, double fraction) { return 0d; }
        private void BuildCardStats(SettlementViewRow row, PlayerRunStats stats, int slot) { }
        private int SettlementRowCompare(SettlementViewRow first, SettlementViewRow second)
        {
            return first.slot.CompareTo(second.slot);
        }

        private static int checks, failures;
        private static bool originalsReady;
        private static bool originalHosting, originalSessionStarted;
        private static EtgMultiplayerPlugin originalInstance;

        private static void CaptureOriginals(EtgMultiplayerPlugin plugin)
        {
            if (originalsReady) return;
            originalsReady = true;
            originalInstance = EtgMultiplayerPlugin.Instance;
            originalHosting = plugin.hosting;
            originalSessionStarted = plugin.sessionStarted;
        }

        private static void RestoreOriginals(EtgMultiplayerPlugin plugin)
        {
            EtgMultiplayerPlugin.Instance = originalInstance;
            plugin.hosting = originalHosting;
            plugin.sessionStarted = originalSessionStarted;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Fixture(bool client, byte reason)
        {
            CaptureOriginals(new EtgMultiplayerPlugin());
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client,
                settlementReason = reason };
            EtgMultiplayerPlugin.Instance = plugin;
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
            Array.Copy(BitConverter.GetBytes(123d), 0, packet, SettlementHeaderSize + 8, 8);
            if (kind == 0) packet[SettlementHeaderSize + StatsRecordSize] = 0;
            else Array.Copy(BitConverter.GetBytes(-1d), 0, packet, SettlementHeaderSize + StatsRecordSize + 8, 8);
            Array.Copy(BitConverter.GetBytes(SettlementChecksum(packet)), 0, packet, SettlementChecksumOffset, 4);
            return packet;
        }

        private static void CheckEntryAndClosing()
        {
            foreach (byte reason in new byte[] { 2, 3 })
            {
                Time.unscaledTime = 20f;
                GameManager.Instance = new GameManager();
                EtgMultiplayerPlugin host = Fixture(false, 0);
                host.rescueChannels[1] = new object();
                int pausesBefore = GameManager.Instance.pauses;
                host.RequestVictorySettlement(reason);
                Guid ending = host.settlementId;
                Check(host.settlementPending && host.settlementVisible
                    && !host.nativeDeathPageOwnsSettlement && ending != Guid.Empty
                    && host.settlementReason == reason && host.settlementBranch == host.runBranchId
                    && host.settlementMembershipRevision == 5 && host.settlementDrainStarted == 20f
                    && host.finalReadyVitals.Count == 0 && host.rescueChannels.Count == 0
                    && GameManager.Instance.pauses == pausesBefore + 1 && host.controlFreezes == 1,
                    "direct host entry keeps the custom page and ledger reason=" + reason);
                Time.unscaledTime = 21f;
                host.RequestVictorySettlement(reason);
                Check(host.settlementId == ending && host.settlementDrainStarted == 20f
                    && GameManager.Instance.pauses == pausesBefore + 1 && host.controlFreezes == 1,
                    "repeated entry preserves custom page and ledger reason=" + reason);

                EtgMultiplayerPlugin client = Fixture(true, 0);
                pausesBefore = GameManager.Instance.pauses;
                client.RequestVictorySettlement(reason);
                Check(client.settlementPending && client.settlementVisible
                    && !client.nativeDeathPageOwnsSettlement && client.settlementId == Guid.Empty
                    && client.settlementDrainStarted == -1f
                    && GameManager.Instance.pauses == pausesBefore + 1 && client.controlFreezes == 1,
                    "direct client entry keeps the custom page without authority ledger reason=" + reason);
                client.localVitals.sequence = 1;
                client.TickSettlement(0.2f);
                byte[] ready = client.sentPackets[client.sentPackets.Count - 1];
                Check(ready[4] == MsgFinalStatsReady && BitConverter.ToUInt32(ready, 8) == 1,
                    "client tick sends actual ready packet reason=" + reason);
                host.HandleFinalStatsReady(ready, new PeerHandle { id = 2 });
                host.TickSettlement(0.1f);
                Time.unscaledTime = 21.1f;
                host.TickSettlement(0.1f);
                Time.unscaledTime = 21.7f;
                host.TickSettlement(0.6f);
                Check(host.settlementFinalized && host.settlementIntegrity == SettlementIntegrityDrained
                    && host.settlementId == ending && host.settlementReason == reason,
                    "stable confirmed run closes before deadline reason=" + reason);
                host.DeliverSettlement(client);
                Check(client.settlementFinalized && client.settlementReason == reason
                    && client.settlementId == ending && !client.settlementPending,
                    "waiting client receives host final table reason=" + reason);
            }

            foreach (float start in new float[] { 0f, 40f })
            foreach (byte reason in new byte[] { 1, 2, 3 })
            foreach (string disturbance in new[] { "revision", "ready", "backlog", "unconfirmed", "missing", "missing-backlog", "unconfirmed-backlog" })
            {
                Time.unscaledTime = start;
                EtgMultiplayerPlugin host = Fixture(false, 0);
                host.BeginSettlement(reason);
                Guid ending = host.settlementId;
                PeerHandle source = new PeerHandle { id = 2 };
                bool missing = disturbance.StartsWith("missing", StringComparison.Ordinal);
                bool backlog = disturbance.Contains("backlog");
                bool unconfirmed = disturbance.StartsWith("unconfirmed", StringComparison.Ordinal);
                if (missing)
                {
                    host.testSlotOneConnected = false;
                    host.peers.Remove(source);
                }
                else if (!unconfirmed)
                {
                    byte[] ready = BuildPacket(MsgFinalStatsReady, 1, Vector3.zero);
                    Array.Copy(BitConverter.GetBytes(1u), 0, ready, 8, 4);
                    host.HandleFinalStatsReady(ready, source);
                }
                if (backlog) host.deferredHostHitCount = 2;
                string tag = " start=" + start + " reason=" + reason + " disturbance=" + disturbance;
                bool earlyFinal = false;
                for (int step = 1; step <= 24; step++)
                {
                    Time.unscaledTime = start + step * 0.25f;
                    if (disturbance == "revision") host.statsRevision++;
                    if (disturbance == "ready")
                    {
                        uint sequence = (uint)step + 1;
                        host.playerVitals[1].sequence = sequence;
                        byte[] ready = BuildPacket(MsgFinalStatsReady, 1, Vector3.zero);
                        Array.Copy(BitConverter.GetBytes(sequence), 0, ready, 8, 4);
                        host.HandleFinalStatsReady(ready, source);
                    }
                    host.TickSettlement(0.25f);
                    if (step < 24 && host.settlementFinalized) earlyFinal = true;
                }
                bool waitsForAbsoluteDeadline = disturbance == "revision" || disturbance == "ready" || unconfirmed;
                Check(!waitsForAbsoluteDeadline || !earlyFinal,
                    "unsettled run waits until original deadline" + tag);
                Check(host.settlementFinalized && !host.settlementPending && host.settlementId == ending
                    && host.settlementReason == reason && host.finalSettlementPacket != null,
                    "absolute closing deadline is not postponed" + tag);
                if (host.finalSettlementPacket == null) continue;
                Check(((host.settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0) == unconfirmed
                    && ((host.settlementIntegrity & SettlementIntegrityMissingEnd) != 0) == missing
                    && host.settlementMissingSlots == (missing ? 2 : 0)
                    && host.settlementUnconfirmedSlots == (unconfirmed ? 2 : 0)
                    && host.settlementIncompleteBacklog == (backlog ? 2 : 0),
                    "deadline preserves actual missing and backlog status" + tag
                    + " actual=integrity:" + host.settlementIntegrity + ",missing:" + host.settlementMissingSlots
                    + ",backlog:" + host.settlementIncompleteBacklog);
                EtgMultiplayerPlugin client = Fixture(true, 0);
                host.DeliverSettlement(client);
                Check(client.settlementFinalized && client.settlementReason == reason
                    && client.settlementIntegrity == host.settlementIntegrity
                    && client.settlementMissingSlots == host.settlementMissingSlots
                    && client.settlementUnconfirmedSlots == host.settlementUnconfirmedSlots
                    && client.settlementIncompleteBacklog == host.settlementIncompleteBacklog,
                    "deadline final table decodes at client" + tag);
                if (backlog)
                {
                    host.deferredHostHitCount = 0;
                    host.appliedHitOrdinal++;
                    host.TickSettlement(0.35f);
                    host.DeliverSettlement(client);
                    Check(host.settlementCorrectionsSent == 1 && host.settlementIncompleteBacklog == 0
                        && ((host.settlementIntegrity & SettlementIntegrityUnconfirmedEnds) != 0) == unconfirmed
                        && ((host.settlementIntegrity & SettlementIntegrityMissingEnd) != 0) == missing
                        && host.settlementMissingSlots == (missing ? 2 : 0)
                        && host.settlementUnconfirmedSlots == (unconfirmed ? 2 : 0)
                        && client.settlementCorrectionsApplied == 1 && client.settlementIncompleteBacklog == 0
                        && client.settlementIntegrity == host.settlementIntegrity
                        && client.settlementMissingSlots == host.settlementMissingSlots
                        && client.settlementUnconfirmedSlots == host.settlementUnconfirmedSlots,
                        "backlog correction retains separate missing and unconfirmed facts" + tag);
                }
            }
        }

        private static void CheckNativeResultBoundary()
        {
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin stateHost = Fixture(false, 1);
            stateHost.TickTeamWipeRelease(0.25f);
            Check(!stateHost.gameOverRequested && !stateHost.settlementPending,
                "simultaneous deaths wait for the existing state hold");
            stateHost.testTeamWiped = false;
            stateHost.TickTeamWipeRelease(0.3f);
            Check(stateHost.wipeHoldSeconds == 0f && !stateHost.gameOverRequested,
                "a living teammate resets state hold without settlement");
            stateHost.testTeamWiped = true;
            stateHost.TickTeamWipeRelease(0.25f);
            stateHost.TickTeamWipeRelease(0.25f);
            Check(stateHost.gameOverRequested && stateHost.settlementPending && stateHost.settlementVisible
                && GameManager.Instance.gameOvers == 0 && GameManager.Instance.IsPaused,
                "simultaneous death state path enters custom settlement");
            stateHost.TickTeamWipeRelease(1f);
            Check(stateHost.gameOverRequests == 1 && GameManager.Instance.pauses == 1,
                "state hold does not reenter registered settlement");
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin stateClient = Fixture(true, 1);
            stateClient.TickTeamWipeRelease(0.6f);
            Check(!stateClient.gameOverRequested, "client state hold waits for host announcement");
            stateClient.settlementPending = true;
            stateClient.ClientRecoveryBlocked = true;
            stateClient.TickTeamWipeRelease(0.6f);
            Check(!stateClient.gameOverRequested, "recovery blocks state handoff");
            stateClient.ClientRecoveryBlocked = false;
            stateClient.TickTeamWipeRelease(0.6f);
            Check(stateClient.gameOverRequested && stateClient.settlementVisible && GameManager.Instance.gameOvers == 0,
                "client state handoff follows authority after recovery clears");
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin host = Fixture(false, 2);
            int pausesBefore = GameManager.Instance.pauses;
            bool victoryAllowed = EtgMultiplayerPlugin.CoopVictoryPagePrefix(true, true);
            Check(victoryAllowed && host.nativeDeathPageOwnsSettlement && !host.settlementVisible
                && host.victorySettlementRequested && host.settlementPending,
                "victory prefix allows native page and starts background settlement");
            Check(GameManager.Instance.pauses == pausesBefore && host.controlFreezes == 0,
                "victory prefix does not pause or freeze input");
            Check(host.deathSummaryOpenReport == "native-victory",
                "victory prefix establishes native ownership before other first-priority prefixes");

            host = Fixture(false, 1);
            host.gameOverRequested = false;
            int oversBefore = GameManager.Instance.gameOvers;
            int pausesAtWipe = GameManager.Instance.pauses;
            bool gameOverAllowed = EtgMultiplayerPlugin.CoopGameOverPrefix();
            Check(!gameOverAllowed && !host.gameOverRequested
                && GameManager.Instance.gameOvers == oversBefore,
                "unregistered native DoGameOver stays blocked on a wipe");
            Check(host.controlFreezes == 0 && GameManager.Instance.pauses == pausesAtWipe,
                "blocked native DoGameOver leaves pause and input alone");
            GameManager.Instance.IsPaused = true;
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
            bool retryAllowed = EtgMultiplayerPlugin.CoopGameOverPrefix();
            Check(!retryAllowed && !GameManager.Instance.IsPaused,
                "blocked death retry restores input instead of leaving the pause");
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = false;

            host = Fixture(false, 1);
            host.gameOverRequested = false;
            oversBefore = GameManager.Instance.gameOvers;
            int pausesAtDeath = GameManager.Instance.pauses;
            host.RequestCoopGameOver();
            Check(host.gameOverRequested && host.gameOverRequests == 1
                && GameManager.Instance.gameOvers == oversBefore
                && GameManager.Instance.pauses == pausesAtDeath + 1 && host.controlFreezes == 1,
                "player-death helper pauses custom settlement without opening native book");
            Check(host.settlementPending && host.settlementVisible && !host.nativeDeathPageOwnsSettlement
                && host.deathSummaryOpenReport == "custom-game-over" && host.settlementReason == 1,
                "player-death helper starts host table and shows multiplayer result");
            Guid deathTable = host.settlementId;
            float drainStart = host.settlementDrainStarted;
            host.RequestCoopGameOver();
            Check(GameManager.Instance.gameOvers == oversBefore && host.gameOverRequests == 1
                && GameManager.Instance.pauses == pausesAtDeath + 1 && host.controlFreezes == 1
                && host.settlementId == deathTable && host.settlementDrainStarted == drainStart,
                "repeat death cannot restart table deadline or presentation");
            int pausesAtReentry = GameManager.Instance.pauses;
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
            Check(!EtgMultiplayerPlugin.CoopGameOverPrefix(),
                "a later bare native entry is blocked by the native prefix");
            Check(GameManager.Instance.gameOvers == oversBefore && GameManager.Instance.IsPaused
                && GameManager.Instance.pauses == pausesAtReentry,
                "a later bare native entry preserves custom result pause");

            host = Fixture(false, 1);
            host.gameOverRequested = false;
            oversBefore = GameManager.Instance.gameOvers;
            Check(!EtgMultiplayerPlugin.CoopGameOverPrefix() && !host.gameOverRequested
                && GameManager.Instance.gameOvers == oversBefore,
                "unregistered native DoGameOver stays blocked even on a wipe");

            host = Fixture(false, 1);
            host.testCloneClaims = true;
            oversBefore = GameManager.Instance.gameOvers;
            Check(!EtgMultiplayerPlugin.CoopGameOverPrefix() && !host.gameOverRequested
                && GameManager.Instance.gameOvers == oversBefore,
                "team wipe prefix blocks native book while Clone owns the handoff");
            host.testCloneClaims = true;
            host.RequestCoopGameOver();
            Check(!host.gameOverRequested && GameManager.Instance.gameOvers == oversBefore,
                "player-death helper stays closed while Clone owns the wipe");

            host = Fixture(false, 1);
            host.testHeroClaims = true;
            oversBefore = GameManager.Instance.gameOvers;
            Check(!EtgMultiplayerPlugin.CoopGameOverPrefix() && !host.gameOverRequested
                && GameManager.Instance.gameOvers == oversBefore,
                "team wipe prefix blocks native book while Hero owns the handoff");
            host.testHeroClaims = true;
            host.RequestCoopGameOver();
            Check(!host.gameOverRequested && GameManager.Instance.gameOvers == oversBefore,
                "player-death helper stays closed while Hero owns the wipe");

            host = Fixture(false, 1);
            host.testGunSoulClaims = true;
            host.RequestCoopGameOver();
            Check(!host.gameOverRequested && !host.settlementPending,
                "Gun Soul reset takes priority over death settlement");
            foreach (bool loading in new[] { false, true })
            {
                host = Fixture(false, 1);
                host.hostFloorLoading = loading;
                host.teamCloneSlot = loading ? 0 : 1;
                host.RequestCoopGameOver();
                Check(!host.gameOverRequested && !host.settlementPending,
                    "loading and active Clone hold death settlement loading=" + loading);
            }
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin deathClient = Fixture(true, 1);
            deathClient.RequestCoopGameOver();
            Check(!deathClient.gameOverRequested && !deathClient.settlementPending
                && GameManager.Instance.pauses == 0 && deathClient.controlFreezes == 0,
                "client local wipe cannot invent host settlement");
            foreach (bool finalized in new[] { false, true })
            {
                host = Fixture(false, 1);
                host.RequestCoopGameOver();
                host.FreezeSettlement();
                GameManager.Instance = new GameManager();
                deathClient = Fixture(true, 1);
                if (finalized) host.DeliverSettlement(deathClient);
                else
                {
                    byte[] lifePacket = new byte[16];
                    lifePacket[7] = 1;
                    Array.Copy(BitConverter.GetBytes(1u), 0, lifePacket, 8, 4);
                    Array.Copy(BitConverter.GetBytes(6), 0, lifePacket, 12, 4);
                    deathClient.HandleCoopLife(lifePacket);
                }
                deathClient.RequestCoopGameOver();
                Check(deathClient.gameOverRequested && deathClient.settlementVisible
                    && !deathClient.nativeDeathPageOwnsSettlement && deathClient.controlFreezes == 1
                    && GameManager.Instance.IsPaused && GameManager.Instance.gameOvers == 0,
                    "authoritative death announcement opens client custom result finalized=" + finalized);
                host.DeliverSettlement(deathClient);
                Guid receivedTable = deathClient.settlementId;
                deathClient.RequestCoopGameOver();
                Check(deathClient.settlementFinalized && deathClient.settlementId == receivedTable
                    && receivedTable == host.settlementId && deathClient.gameOverRequests == 1
                    && GameManager.Instance.pauses == 1,
                    "client final table and repeated request preserve one result finalized=" + finalized);
            }

            host = Fixture(false, 1);
            host.sessionStarted = false;
            Check(CoopGameOverPrefix(), "offline native death remains unchanged");
            host.sessionStarted = true;
            Check(CoopVictoryPagePrefix(false, false) && !host.settlementPending,
                "ordinary journal remains unchanged");

            EtgMultiplayerPlugin pastClient = Fixture(true, 2);
            pastClient.pastSceneActive = true;
            AmmonomiconController.opens = 0;
            Check(!CoopVictoryPagePrefix(true, true) && !pastClient.victorySettlementRequested
                && !pastClient.nativeDeathPageOwnsSettlement,
                "first-priority client native prefix cannot register an unauthorized Past ending");
            pastClient.OpenClientPastVictoryPage();
            Check(pastClient.nativeDeathPageOwnsSettlement && !pastClient.settlementVisible
                && pastClient.deathSummaryOpenReport == "native-victory" && pastClient.settlementPending
                && pastClient.controlFreezes == 0 && AmmonomiconController.opens == 1,
                "client Past opener keeps the native book in front and does not freeze input");
            AmmonomiconController.ForceInstance = null;
            foreach (bool finalized in new[] { false, true })
            {
                AmmonomiconController.ForceInstance = new AmmonomiconController();
                pastClient = Fixture(true, 2);
                AmmonomiconController.opens = 0;
                byte[] lifePacket = new byte[16];
                lifePacket[7] = 1;
                Array.Copy(BitConverter.GetBytes(1u), 0, lifePacket, 8, 4);
                Array.Copy(BitConverter.GetBytes(6), 0, lifePacket, 12, 4);
                pastClient.HandleCoopLife(lifePacket);
                Check(pastClient.settlementPending, "real CoopLife receipt precedes victory outcome finalized=" + finalized);
                Guid table = pastClient.settlementId;
                if (finalized)
                {
                    EtgMultiplayerPlugin authority = Fixture(false, 2);
                    authority.FreezeSettlement();
                    Instance = pastClient;
                    authority.DeliverSettlement(pastClient);
                    table = pastClient.settlementId;
                    pastClient.TickSettlement(0.1f);
                    GameManager.Instance.PrimaryPlayer.inputs.Add("native-book");
                }
                pastClient.OpenClientPastVictoryPage();
                pastClient.OpenClientPastVictoryPage();
                Check(AmmonomiconController.opens == 1 && pastClient.nativeDeathPageOwnsSettlement
                    && !pastClient.settlementVisible && pastClient.victorySettlementRequested,
                    "late victory outcome takes native page once finalized=" + finalized);
                Check(pastClient.settlementFinalized == finalized && pastClient.settlementId == table,
                    "native handoff preserves received settlement finalized=" + finalized);
                Check(!GameManager.Instance.PrimaryPlayer.inputs.Contains(CoopResultsInput)
                    && (!finalized || GameManager.Instance.PrimaryPlayer.inputs.Contains("native-book")),
                    "native handoff clears only custom result input finalized=" + finalized);
            }
            AmmonomiconController.ForceInstance = null;
            pastClient = Fixture(true, 2);
            AmmonomiconController.opens = 0;
            pastClient.OpenClientPastVictoryPage();
            Check(!pastClient.nativeDeathPageOwnsSettlement && pastClient.settlementVisible
                && pastClient.deathSummaryOpenReport == "custom-victory" && AmmonomiconController.opens == 0,
                "client Past opener falls back to the custom table when the book is absent");
            AmmonomiconController.ForceInstance = new AmmonomiconController();
        }

        private static void CheckFinalBeforeLife()
        {
            foreach (byte reason in new byte[] { 1, 2 })
            {
                EtgMultiplayerPlugin host = Fixture(false, reason);
                host.FreezeSettlement();
                GameManager.Instance = new GameManager();
                AmmonomiconController.opens = 0;
                EtgMultiplayerPlugin client = Fixture(true, reason);
                client.testTeamWiped = false;
                byte[] lifePacket = new byte[16 + CoopLifeRecordSize];
                lifePacket[6] = 1;
                Array.Copy(BitConverter.GetBytes(1u), 0, lifePacket, 8, 4);
                Array.Copy(BitConverter.GetBytes(client.myFloor), 0, lifePacket, 12, 4);
                lifePacket[17] = LifePhaseAlive;
                lifePacket[18] = 255;
                Array.Copy(BitConverter.GetBytes(1u), 0, lifePacket, 48, 4);
                client.HandleCoopLife(lifePacket);
                Check(client.coopLives[0].phase == LifePhaseAlive && !client.CoopTeamWiped(-1)
                    && !client.settlementPending, "final-first starts with an alive teammate reason=" + reason);
                host.DeliverSettlement(client);
                client.TickTeamWipeRelease(WipeHoldSeconds);
                bool death = reason == 1;
#if TERMINAL_COORDINATION
                Check(client.settlementFinalized && !client.settlementPending && client.settlementVisible == death
#else
                Check(client.settlementFinalized && !client.settlementPending && client.settlementVisible
#endif
                    && client.coopLives[0].phase == LifePhaseAlive,
                    "final-first accepts authority before teammate life catches up reason=" + reason);
#if TERMINAL_COORDINATION
                Check(client.gameOverRequested == death && GameManager.Instance.IsPaused
#else
                Check(client.gameOverRequested == death && GameManager.Instance.IsPaused == death
#endif
                    && client.controlFreezes == (death ? 1 : 0)
                    && GameManager.Instance.PrimaryPlayer.inputs.Contains(CoopResultsInput) == death,
                    "final-first pauses death without waiting for local wipe and preserves victory reason=" + reason);
#if TERMINAL_COORDINATION
                Check(GameManager.Instance.gameOvers == 0 && AmmonomiconController.opens == (death ? 0 : 1),
#else
                Check(GameManager.Instance.gameOvers == 0 && AmmonomiconController.opens == 0,
#endif
                    "final-first opens only an authoritative victory book reason=" + reason);
                Guid ending = client.settlementId;
                host.DeliverSettlement(client);
                Check(client.settlementId == ending && client.settlementCorrectionsApplied == 0,
                    "final-first retransmit keeps the accepted table reason=" + reason);
                host.RepublishSettlement();
                host.DeliverSettlement(client);
                Check(client.settlementId == host.settlementId && client.settlementId != ending
                    && client.settlementCorrectionsApplied == 1
                    && client.gameOverRequests == (death ? 1 : 0)
#if TERMINAL_COORDINATION
                    && GameManager.Instance.pauses == 1,
#else
                    && GameManager.Instance.pauses == (death ? 1 : 0),
#endif
                    "final-first retry and correction preserve a single handoff reason=" + reason);
                lifePacket[7] = 1;
                Array.Copy(BitConverter.GetBytes(2u), 0, lifePacket, 8, 4);
                lifePacket[17] = LifePhaseDowned;
                Array.Copy(BitConverter.GetBytes(1), 0, lifePacket, 20, 4);
                Array.Copy(BitConverter.GetBytes(2u), 0, lifePacket, 48, 4);
                lifePacket[65] = 1;
                client.HandleCoopLife(lifePacket);
                Check(client.coopLives[0].downed && client.settlementFinalized && !client.settlementPending
                    && client.gameOverRequests == (death ? 1 : 0)
#if TERMINAL_COORDINATION
                    && GameManager.Instance.pauses == 1,
#else
                    && GameManager.Instance.pauses == (death ? 1 : 0),
#endif
                    "late life packet preserves final handoff reason=" + reason);
                if (!death)
                {
#if TERMINAL_COORDINATION
                    Check(!CoopVictoryPagePrefix(true, true) && client.nativeDeathPageOwnsSettlement
                        && !client.gameOverRequested && GameManager.Instance.IsPaused,
#else
                    Check(CoopVictoryPagePrefix(true, true) && client.nativeDeathPageOwnsSettlement
                        && !client.gameOverRequested && !GameManager.Instance.IsPaused,
#endif
                        "final-first victory retains native page handoff");
                }
            }
        }

        public static int Main()
        {
            CheckEntryAndClosing();
            CheckNativeResultBoundary();
            CheckFinalBeforeLife();
            Check(SettlementHeaderSize == 88 && StatsRecordSize == 268, "boss-and-duration header and existing records");
            foreach (byte reason in new byte[] { 1, 2 })
            {
                string tag = " reason=" + reason;
                EtgMultiplayerPlugin host = Fixture(false, reason);
                EtgMultiplayerPlugin client = Fixture(true, reason);
                host.deferredHostHitCount = 2;
                host.FreezeSettlement();
                byte[] original = host.finalSettlementPacket;
#if SETTLEMENT_EQUIPMENT_PAGES
                client.HandleSettlement(original);
                Check(client.finalSettlementPacket == null && client.sentPackets.Count == 0, "missing equipment cannot ACK a new final" + tag);
#endif
                host.DeliverSettlement(client);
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
                int correctionStart = host.sentPackets.Count;
                host.TickSettlement(0.35f);
                byte[] updated = host.sentPackets[host.sentPackets.Count - 1];
                Check(updated[4] == MsgSettlement && updated.Length == original.Length
                    && host.sentTargets[host.sentTargets.Count - 1].id == 2, "actual tick send reaches stub boundary" + tag);
                Check(host.settlementRevision == oldRevision + 1 && host.settlementCorrectionsSent == 1
                    && host.settlementCorrectionEvents == 2 && host.settlementIncompleteBacklog == 0,
                    "MaybePublish creates one new complete table" + tag);
                SettlementViewModel previousView = client.settlementView;
                // Deliver only pages actually emitted to this peer by the correction tick above.
#if SETTLEMENT_EQUIPMENT_PAGES
                for (int i = correctionStart; i < host.sentPackets.Count; i++)
                    if (host.sentTargets[i].id == peer.handle.id && host.sentPackets[i][4] == MsgRunStats)
                        client.HandleStatsEquipment(host.sentPackets[i]);
#endif
                client.HandleSettlement(updated);
                client.SettlementEnsureView();
                Check(client.settlementRevision == host.settlementRevision && client.settlementCorrectionsApplied == 1,
                    "already finalized client accepts new revision" + tag);
                Check(client.settlementFinalized && !client.settlementPending,
                    "correction remains a finalized final table" + tag);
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
                Time.unscaledTime += 4f;
                int sent = host.sentPackets.Count;
                host.TickSettlement(0.35f);
                Check(host.sentPackets.Count == sent && host.settlementCorrectionsSent == 1,
                    "acknowledged correction does not republish after resend period" + tag);
                // Supply matching pages even for these bad tables: the bad row, not a missing page, must reject them.
                host.RepublishSettlement();
                foreach (int kind in new int[] { 0, 1 })
                {
                    uint beforeRevision = client.settlementRevision;
                    uint beforeChecksum = client.settlementChecksum;
                    Guid beforeId = client.settlementId;
                    double firstDamage = client.settlementStats[0].damageDealt;
                    double secondDamage = client.settlementStats[1].damageDealt;
                    corrections = client.settlementCorrectionsApplied;
                    previousView = client.settlementView;
                    host.DeliverSettlement(client, RewriteRecord(host.finalSettlementPacket, kind));
                    client.SettlementEnsureView();
                    Check(client.settlementFinalized && !client.settlementPending
                        && client.settlementRevision == beforeRevision && client.settlementId == beforeId
                        && client.settlementChecksum == beforeChecksum && client.settlementStats.Count == 4
                        && client.settlementStats[0].damageDealt == firstDamage
                        && client.settlementStats[1].damageDealt == secondDamage
                        && client.settlementCorrectionsApplied == corrections && client.sentPackets.Count == ackCount
                        && object.ReferenceEquals(previousView, client.settlementView), "bad new record keeps final table kind=" + kind + tag);
                }
                host.DeliverSettlement(client);
                Check(client.settlementId == host.settlementId && client.settlementRevision == host.settlementRevision,
                    "undamaged next table with the same pages is accepted" + tag);
            }
            Console.WriteLine("BOUNDARY synthetic_stat_inputs=true native_damage=false network_send=stub ui_renderer=stub");
            Console.WriteLine("SETTLEMENT_CORRECTION_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
