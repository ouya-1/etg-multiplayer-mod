using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 point, float scale) { return new Vector2(point.x * scale, point.y * scale); }
        public static implicit operator Vector2(Vector3 point) { return new Vector2(point.x, point.y); }
    }
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject { }
    public static class Time { public static int frameCount; public static float unscaledTime, realtimeSinceStartup; }
}
public sealed class HealthHaver { public bool PreventAllDamage, IsDead; }
public sealed class PlayerController
{
    public byte characterIdentity;
    public GameObject gameObject = new GameObject();
    public Transform transform = new Transform();
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost;
    public readonly HashSet<string> inputs = new HashSet<string>();
    public void ClearInputOverride(string reason) { inputs.Remove(reason); }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsFoyer, IsLoadingLevel, IsPaused;
    public int menuLoads, unpauses;
    public void LoadMainMenu() { menuLoads++; }
    public void ForceUnpause() { unpauses++; IsPaused = false; }
}
public static class Foyer { public static bool DoMainMenu; }
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter; }
public sealed class FoyerGungeonDoor
{
    public bool LoadsCustomLevel, LoadsCharacterSelect, ReturnToFoyerFromTutorial, southernDoor;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
}
namespace EtgMultiplayer
{
    public struct PeerHandle
    {
        public int value;
        public bool IsValid { get { return value != 0; } }
        public override string ToString() { return value.ToString(); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f, ExitGateRadius = 3f, LobbyReconnectHoldSeconds = 30f;
        private const string RecoveryInput = "etgm-reconnect";
        private bool hosting, sessionStarted, HasManualPeer, listenFailed, localSessionLeftNatively, nativeSessionExitTeardownPending;
        private PeerHandle manualPeer;
        private byte mySlot, lastSentIdentity = 255;
        private uint sessionEpoch, localOriginBinding, blankTransactionCounter, rosterRevision;
        private uint clientReadyAdvertisedEpoch;
        private int clientReadyAdvertisedFloor = -1;
        private Guid participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid(), admissionAttemptId = Guid.NewGuid();
        private int hostFloorCounter, myFloor;
        private bool pendingStartSeen, hasRosterRevision;
        private float followLoadTimer, startLoadTimer, sinceLastRx, helloTimer;
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private enum TransportKind { Udp, Steam }
        private LinkState link;
        private TransportKind activeTransportKind;
        private string linkError;
        private sealed class Peer
        {
            public Guid participantId;
            public PeerHandle handle;
            public int assignedSlot, charIdentity, floor;
            public bool contentVerified, recoveryRequired, hostResumeRequired, hasIdentity, hasPos;
            public object hostResumeSender;
            public float lastRx, lastPacketTime;
            public Vector2 netPos;
            public uint binding = 17;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private sealed class SavedInput { public bool ended; public int money = 800; }
        private sealed class ClientRecoveryJournal
        { public bool ended; public string address; public SavedInput inventory = new SavedInput(); }
        private ClientRecoveryJournal pendingClientJournal, availableClientJournal;
        private SavedInput continuingHostCheckpoint, clientHostCheckpoint, availableHostCheckpoint;
        private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
        private bool clientRecoveryRequired, clientRecoveryApplied, recoverySelectingCharacter;
        private bool clientHostResumeRequired, clientHostResumePrepared, clientHostResumeApplied, clientHostSelectingCharacter;
        private bool clientRecoveryInventoryPrepared, clientRecoveryArkFactoryReset;
        private uint clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private uint clientGunSoulRecoverySequence;
        private object gunSoulReset;
        private Guid clientHostTransfer;
        private object clientRecoveryHandshake, clientHostReceiver, checkpointGenerationContext, clientInventoryPreparation;
        private object activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore, clientLoadingFloor;
        private readonly Dictionary<int, object> checkpointNativeRestores = new Dictionary<int, object>();
        private readonly Dictionary<int, object> clientJournalRestores = new Dictionary<int, object>(), clientRecoveryCompletions = new Dictionary<int, object>();
        private byte[] lastClientJournalBytes;
        private PlayerController recoveryProtectedPlayer, coopProtectedPlayer;
        private bool recoverySavedPreventDamage, localDowned, DebugModeEnabled, DebugGodModeSelected;
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private uint lobbyEpoch, lobbyRevision, lobbyStartId, lobbySeenRevision, lobbyRequestId, lobbyRetiredEpoch;
        private byte lobbyMembers, lobbyReady, lobbyAcks, lobbyStage, lobbySeconds, lobbyFoyerMask, lobbyConflictMask, lobbyHoldMask;
        private byte lobbyRules = FoyerLobbyRules.DefaultRules, lobbyLocalCharacter = 255;
        private readonly byte[] lobbyCharacterMask = new byte[4], lobbyHoldSeconds = new byte[4];
        private readonly uint[] lobbyAcknowledgedRequests = new uint[4];
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly List<string> foyerLobbyEvents = new List<string>(), foyerLanAddresses = new List<string>();
        private bool lobbyReadyPending, lobbyReadyDesired, lobbyReturning, foyerLobbyCollapsed, foyerLanScanned;
        private bool teamEntryCommitted, clientTeamEntryGranted, teamRoomJoined;
        private int teamOwnSlot, foyerLanIndex;
        private float teamLeaveConfirmUntil, lobbyHostLostAt = -1f;
        private float lobbyRequestAt, lobbyBroadcastAt, lobbyPrepareAt, lobbyCountdownAt, lobbyNameAt, lobbyFoyerAt;
        private float foyerGateDiagnosticAt, lobbyStartDiagnosticAt, lobbyReadyEpochDiagnosticAt, foyerReadyEpochDiagnosticAt, lobbyStateEpochDiagnosticAt;
        private FoyerGungeonDoor foyerPartyDoor;
        private bool SteamHasLobby;
        private NetworkMenuView networkMenuView;
        private int networkMenuBackFrame = -1;
        private bool steamJoining, connectionFromBrowser;
        private NetworkMenuView formOrigin;
        private string steamJoinLobbyTarget;
#if STEAM_PENDING
        private SteamLobbySession steamLobby;
#else
        private enum SteamLobbyPhase { Unavailable, Idle, CreatingLobby, SessionHandshake }
        private sealed class SteamLobby { public string CurrentLobbyId = ""; public SteamLobbyPhase Phase; }
        private SteamLobby steamLobby;
#endif
        private readonly List<string> events = new List<string>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<PeerHandle> destinations = new List<PeerHandle>();
        private Action<byte[], PeerHandle> sendEndpoint;
        private Action<string> steamLeaveEndpoint;
        private int starts, combatResets, steamLeaves, menuCloses, teamLeaves, diskWrites, endWrites, protections;
        private long peerLeaveRequests, peerSeatsReleased;
        private object crestConversation, clientFloorWait;
        private Guid clientFloorWaitWire;
        private byte clientFloorWaitSlot;
        private readonly Dictionary<int, int> statsSlotOwners = new Dictionary<int, int>(), playerVitals = new Dictionary<int, int>(), statsTable = new Dictionary<int, int>(), curseBySlot = new Dictionary<int, int>(), coopLives = new Dictionary<int, int>(), rescueSequences = new Dictionary<int, int>(), finalReadyVitals = new Dictionary<int, int>();
        private readonly Dictionary<Guid, int> statsLastSentRevision = new Dictionary<Guid, int>();
        private readonly Dictionary<Peer, int> hitHistories = new Dictionary<Peer, int>();
        private sealed class PickupOutcome { public readonly HashSet<Guid> acknowledged = new HashSet<Guid>(); }
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in this fixture.
        private readonly List<int> pendingEnemyHits = new List<int>(), pendingDrillRoomEvents = new List<int>();
        private sealed class Streams { public int DropAll() { return 0; } public string Describe() { return "fixture"; } }
        private readonly Streams blankStreams = new Streams();
        private sealed class Logger { public void LogInfo(string value) { } }
        private readonly Logger Log = new Logger();
        private static void LogBoth(string text) { }
        private static string MenuText(string english, string chinese) { return english; }
        private void SendTo(byte[] packet, PeerHandle target)
        { sent.Add(packet); destinations.Add(target); events.Add("send"); if (sendEndpoint != null) sendEndpoint(packet, target); }
        private void ClearPeerState()
        { events.Add("clear-peers"); peers.Clear(); participants.Clear(); remotePlayers.Clear(); mySlot = 0; ResetFoyerLobby(); }
        private void ResetCombatSession() { combatResets++; events.Add("reset"); }
        private void ResetFloorDescriptors() { clientLoadingFloor = null; }
        private void CloseCrestConversation(object value) { }
        private void TickNpcResponses(bool force) { }
        private void TickNpcConversationLocks(bool force) { }
        private void ResetNpcContributions() { }
        private void ResetNpcGunActions() { }
        private void ResetNpcShopRecovery() { }
        private void ResetNpcWinchesterGames() { }
        private void ClearHostChestCarries() { }
        private void ResetIncomeState() { }
        private void BeginGunSoulWorldRecovery() { }
        private void ResetRoomCapacityState() { }
        private void ClearEnemies() { }
        private void RefreshHuntProgressRun() { }
        private void RefreshEnemyKillProgressRun() { }
        private void RefreshBossFlagProgressRun() { }
        private void SetNetworkMenuView(NetworkMenuView view) { events.Add("view"); networkMenuView = view; }
        private void CloseNativeNetworkMenu(bool show) { menuCloses++; networkMenuView = NetworkMenuView.Closed; }
        private void LeaveTeamRoom() { teamLeaves++; }
#if !STEAM_PENDING
        private void LeaveSteamLobby(string reason)
        {
            if (steamLeaveEndpoint != null) steamLeaveEndpoint(reason);
            if (reason == "menu-cancel")
                Check(!HasManualPeer && !hosting && !sessionStarted, "Steam leave enters with local session already cleared");
            steamLeaves++; events.Add("steam");
            if (steamLobby != null) steamLobby.CurrentLobbyId = "";
        }
#endif
        private bool ConnectionMatches(PeerHandle peer, string address) { return peer.ToString() == address; }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void ClearAuthoredAudioPlayback() { }
        private void SetCoopChestMode(bool value) { }
        private int heroSacrificeSlot = -1;
        private void ClearHeroSacrifice() { }
        private void ProtectForRecovery() { protections++; }
        private void EndClientRecovery() { endWrites++; if (availableClientJournal != null) availableClientJournal.ended = true; }
        private void EndHostCheckpoint() { endWrites++; if (availableHostCheckpoint != null) availableHostCheckpoint.ended = true; }
        private void WriteRecoveryFile(string path, byte kind, byte[] payload) { diskWrites++; }
        private void ReleaseSteamParticipant(Guid identity) { events.Add("release-steam-seat"); }
        private void InvalidatePingSlot(int slot) { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void RemoveDoctorParticipant(int slot) { events.Add("doctor-remove:" + slot); }
        private void DiscardConnectionWork(Peer peer) { events.Add("discard"); }
        private void DumpLinkLedger(Peer peer, string reason) { }
        private void ClearPingSnapshot() { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private bool localDowned;
        private bool localMidRunGhostWaiting;
        private void ClearGhosts() { }
        private void ResetMidRunJoinState(bool preserveLocalGhostWait = false) { }
        private void EndClientBossIntro() { }
        private void ClearClientDisconnectExtras() { }
        private void ClearBossDeathView() { }
        private void ResetCameraZoomLeases() { }
        private void ClearBossMusicState() { }
        private void ClearTreadnaughtPresentation() { }
        private void RotateConnectionProcessId(string reason) { }
        private void ReleaseGhostMinimapForSlot(int slot) { }
        private void ResetMapTeleportPending() { }
        private void EnsureWireSession() { }
        private uint BindPeerOrigin(Peer peer) { return peer.binding; }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }
        private bool AcceptWireSession(Guid wire) { bool changed = wireSessionId != wire; wireSessionId = wire; return changed; }
        private void RotateLocalIncarnation(string reason) { }
        private void ClearStatusCrystals() { }
        private void ResetRemotePoseState(string reason) { }
        private void BeginRecoveryBarrier(string reason, int stage) { }
        private void ResetFoyerRushEntry() { }
        private void FreezeFoyerRushEntry() { }
        private bool UseFoyerRushAssembly() { return false; }
        private byte FoyerRushAssemblyMask() { return 0; }
        private bool SetSteamRoomJoinable(bool value, string phase) { return true; }
        private string SteamIdOfPeer(PeerHandle handle) { return handle.ToString(); }
#if !STEAM_PENDING
        private bool IsExpectedSteamMember(string identity) { return true; }
#endif
        private void SendLobbyState() { }
        private void SendLobbyReadyRequest() { }
        private void SendOwnLobbyName() { }
        private void SendOwnFoyerReady() { }
        private void HideFoyerLobby() { }
        private void TickTeamRoom() { }
        private void StartSession() { starts++; sessionStarted = true; }
        private void BroadcastSessionState() { }
        private void LeaveMultiplayerToMainMenu() { throw new InvalidOperationException("Unexpected lobby timeout endpoint"); }
    }
}
