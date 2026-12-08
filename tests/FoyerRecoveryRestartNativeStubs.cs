using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static FoyerCharacterSelectFlag[] flags = new FoyerCharacterSelectFlag[0];
        public static T[] FindObjectsOfType<T>() where T : class { return flags as T[]; }
        public static void Destroy(Object value) { }
    }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject : Object
    {
        public PlayerController player;
        public Transform transform = new Transform();
        public GameObject(string name = "fixture") { }
        public T GetComponent<T>() where T : class { return player as T; }
        public T AddComponent<T>() where T : new() { return new T(); }
        public void SetActive(bool active) { }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3 { x = value.x, y = value.y }; }
    }
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
    public struct Color { public static Color white { get { return new Color(); } } }
    public static class Time { public static float unscaledTime; }
}

public enum PlayableCharacters { Pilot = 0, Convict = 1, Robot = 2, Eevee = 9, Gunslinger = 10 }
public enum GungeonFlags { GUNSLINGER_UNLOCKED }
public sealed class HealthHaver { public bool PreventAllDamage, IsDead; }
public sealed class PlayerController
{
    public PlayableCharacters characterIdentity;
    public GameObject gameObject;
    public Transform transform = new Transform();
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost;
    public HashSet<string> inputs = new HashSet<string>();
    public PlayerController(PlayableCharacters character)
    { characterIdentity = character; gameObject = new GameObject { player = this }; }
    public void ClearInputOverride(string reason) { inputs.Remove(reason); }
}
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter; }
public sealed class FoyerGungeonDoor
{
    public bool LoadsCustomLevel, LoadsCharacterSelect, ReturnToFoyerFromTutorial, southernDoor;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
}
public sealed class FoyerCharacterSelectFlag : UnityEngine.Object
{
    public string CharacterPrefabPath;
    public bool IsAlternateCostume, IsEevee, IsGunslinger, available = true;
    public Transform transform = new Transform();
    public bool PrerequisitesFulfilled() { return available; }
}
public static class CharacterSelectController
{
    public static string GetCharacterPathFromIdentity(PlayableCharacters character) { return "Player" + character; }
}
public sealed class Foyer
{
    public static Foyer Instance;
    public static bool DoMainMenu;
    public FoyerCharacterSelectFlag CurrentSelectedCharacterFlag;
    public int selections;
    public bool sawEeveeFlag, sawGunslingerFlag;
    public IEnumerator OnSelectedCharacter(float delay, FoyerCharacterSelectFlag flag)
    {
        selections++;
        sawEeveeFlag = flag.IsEevee; sawGunslingerFlag = flag.IsGunslinger;
        CurrentSelectedCharacterFlag = flag;
        GameManager.LastUsedPlayerPrefab = (GameObject)ResourceCache.Acquire(flag.CharacterPrefabPath);
        GameManager.Instance.PrimaryPlayer = new PlayerController(GameManager.LastUsedPlayerPrefab.player.characterIdentity);
        yield break;
    }
    public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
}
public sealed class GameStatsManager
{
    public static GameStatsManager Instance;
    public bool unlocked;
    public bool GetFlag(GungeonFlags flag) { return unlocked; }
}
public static class ResourceCache
{
    public static object Acquire(string path)
    { return new PlayerController((PlayableCharacters)Enum.Parse(typeof(PlayableCharacters), path.Substring(6))).gameObject; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static GameObject LastUsedPlayerPrefab;
    public PlayerController PrimaryPlayer;
    public bool IsFoyer, IsLoadingLevel, IsPaused;
    public int TargetQuickRestartLevel = 5, restartCalls, targetAtRestart = -1, mainMenuCalls;
    public Action onRestart;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void QuickRestart()
    {
        restartCalls++;
        targetAtRestart = TargetQuickRestartLevel;
        if (onRestart != null) onRestart();
        IsFoyer = TargetQuickRestartLevel == 0;
        if (LastUsedPlayerPrefab != null) PrimaryPlayer = new PlayerController(LastUsedPlayerPrefab.player.characterIdentity);
    }
    public void ForceUnpause() { IsPaused = false; }
    public void LoadMainMenu() { mainMenuCalls++; Foyer.DoMainMenu = true; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle
    {
        public int value;
        public bool IsValid { get { return value != 0; } }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3, PacketSize = 32, NativeLeaveSendCount = 3;
        private const float PeerTimeout = 8f, ExitGateRadius = 3f, LobbyReconnectHoldSeconds = 30f;
        private const byte MsgLeaveSession = 9, LifePhaseAlive = 0;
        private const string RecoveryInput = "etgm-reconnect";
        private bool IsClient, hosting, sessionStarted, gunslingerRelayPending, personalPauseActive;
        private byte mySlot;
        private uint sessionEpoch;
        private Guid participantId, wireSessionId, runId;
        private PeerHandle manualPeer;
        private bool HasManualPeer { get { return manualPeer.IsValid; } }
        private sealed class Peer
        {
            public Guid participantId;
            public PeerHandle handle;
            public int assignedSlot, floor, charIdentity;
            public uint binding, connectionGeneration;
            public float lastRx, lastPacketTime;
            public bool recoveryRequired, hostResumeRequired, contentVerified, hasIdentity, hasPos, hasClover;
            public bool hasChestFriendship, hasBankBag;
            public object hostResumeSender;
            public byte spiceStage;
            public uint spiceSequence, cloverSequence;
            public Vector2 netPos;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private sealed class RecoveryInventory { public byte character; public int money; }
        private sealed class ClientRecoveryJournal
        { public Guid identity, host; public byte slot; public RecoveryInventory inventory; }
        private sealed class CheckpointPlayer { public Guid identity; public RecoveryInventory inventory; }
        private sealed class HostCheckpoint
        { public Guid host; public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>(); }
        private HostCheckpoint continuingHostCheckpoint, clientHostCheckpoint, availableHostCheckpoint;
        private ClientRecoveryJournal pendingClientJournal, availableClientJournal;
        private bool hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
        private bool clientRecoveryRequired, clientRecoveryApplied, recoverySelectingCharacter;
        private bool clientHostResumeRequired, clientHostResumePrepared, clientHostResumeApplied, clientHostSelectingCharacter;
        private bool clientRecoveryInventoryPrepared, clientRecoveryArkFactoryReset;
        private uint clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private Guid clientHostTransfer;
        private object clientRecoveryHandshake, clientHostReceiver, checkpointGenerationContext, clientInventoryPreparation;
        private object activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore, clientLoadingFloor;
        private readonly Dictionary<int, object> checkpointNativeRestores = new Dictionary<int, object>();
        private readonly Dictionary<int, object> clientJournalRestores = new Dictionary<int, object>();
        private readonly Dictionary<int, object> clientRecoveryCompletions = new Dictionary<int, object>();
        private string recoveryError = "old-recovery-failure", hostCheckpointError = "old-checkpoint-failure";
        private PlayerController recoveryProtectedPlayer, coopProtectedPlayer;
        private bool recoverySavedPreventDamage, DebugModeEnabled, DebugGodModeSelected;
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private int hostFloorCounter, myFloor;
        private bool pendingStartSeen, hasPendingRoomSeal;
        private float startLoadTimer, followLoadTimer;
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
        private enum TransportKind { Lan, Steam }
        private TransportKind activeTransportKind;
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private LinkState link;
        private bool listenFailed, localSessionLeftNatively, nativeSessionExitTeardownPending, leavingSession, reopenNetworkMenuAfterLeave;
        private string linkError;
        private object crestConversation;
        private Foyer recoveryFlagSearchFoyer;
        private ClientRecoveryJournal recoveryFlagSearchJournal;
        private float recoveryFlagSearchAt;
        private byte lobbySteamOriginMask, lastPublishedLobbyHoldMask;
        private readonly List<int> statsEquipment = new List<int>(), settlementEquipment = new List<int>();
        private readonly List<int> statsEquipmentPages = new List<int>(), settlementEquipmentPages = new List<int>();
        private readonly List<int> statsLastSentEquipRevision = new List<int>(), coopSignals = new List<int>();
        private readonly List<int> stateCoalescer = new List<int>();
        private void ResetSequentialPastQueue() { }
        private void ResetHeartStorageSession() { }
        private bool FlushRecoveryWrites(bool client = false, bool host = false) { return true; }
        private bool IsSteamPeerHandle(PeerHandle handle) { return activeTransportKind == TransportKind.Steam; }
        private int coopResets, combatResets, snapshots, starts, broadcasts, sentLeaves, floorResets, steamTeardowns;
        private readonly List<string> events = new List<string>(), logs = new List<string>();
        private byte[] lastBroadcast;

        private byte spiceStage;
        private uint spiceReportSequence, spiceStateSequence, cloverReportSequence, nextHitSequence, statsRevision;
        private float spiceSendTimer, cloverReportTimer, statsTimer, effectCauseUntil;
        private bool generationRemoteClover, hasReceivedStats, statsRetiredDirty;
        private int deferredHostHitCount, deferredHostHitCursor, recordedRoomDeathFloor, roomLedgerEvents;
        private int statsSnapshotTick, lastStatsSlots, lastStatsHistory, applyingEffectSlot, effectCauseSlot;
        private long statsDepartureFlagUpdates, effectAttributedDamageEvents, worldUnknownDamageEvents;
        private double effectAttributedDamage, worldUnknownDamage;
        private string applyingEffectCause;
        private object frozenRoomLedger, frozenRoomOrder;
        private System.Text.StringBuilder cardRefreshDiag = new System.Text.StringBuilder();
        private readonly List<int> pendingEnemyHits = new List<int>(), hitHistories = new List<int>(), deferredHostHitQueues = new List<int>();
        private readonly List<int> runStats = new List<int>(), roomLedger = new List<int>(), recordedRoomDeathBodies = new List<int>(), roomLedgerOrder = new List<int>();
        private readonly List<int> participantHistory = new List<int>(), statsSlotOwners = new List<int>(), statsLastSentRevision = new List<int>();
        private readonly List<int> statsSendScratch = new List<int>(), statsRecordScratch = new List<int>();
        private uint receivedGhostShotSequence, coopLifeRevision, receivedCoopLifeRevision, localRescueSequence;
        private int coopProtectedPlayerId, preparedCloneFloor, localRescueTarget;
        private bool localDowned, localCloneWaiting, clonePreparationPending, gameOverRequested, victorySettlementRequested;
        private bool suppressWipeDeathAnimation, hasCoopLifeRevision;
        private Vector2 localDownAnchor;
        private byte localLifePhase, teamCloneSlot, localCloneSlot;
        private float localGhostSpeed, localRecoveryStart, wipeHoldSeconds, rescueSendTimer, coopLifeSendTimer;
        private readonly List<int> ghostExploredRooms = new List<int>(), coopLives = new List<int>(), rescueChannels = new List<int>(), rescueSequences = new List<int>();

        private void LogBoth(string message) { logs.Add(message); }
        private static string MenuText(string english, string chinese) { return english; }
        private void SetRecoveryError(string message) { recoveryError = message; }
        private byte[] BuildPacket(byte kind, byte slot, Vector3 position)
        { byte[] packet = new byte[PacketSize]; packet[4] = kind; packet[5] = slot; return packet; }
        private void BroadcastPacket(byte[] packet) { broadcasts++; lastBroadcast = (byte[])packet.Clone(); }
        private bool NormalLichParadoxReached { get { return false; } }
        private void ApplyNormalLichParadoxProgress() { throw new InvalidOperationException("Unexpected Paradox completion in the foyer recovery fixture."); }
        private void SendTo(byte[] packet, PeerHandle handle) { if (packet[4] == MsgLeaveSession) sentLeaves++; }
        private void TickGunslingerRelay() { }
        private void ResetFloorDescriptors() { floorResets++; clientLoadingFloor = null; }
        private void ResetRoomCapacityState() { }
        private void ClearEnemies() { }
        private void ResetFoyerRushEntry() { }
        private void FreezeFoyerRushEntry() { events.Add("prepare"); }
        private bool UseFoyerRushAssembly() { return false; }
        private byte FoyerRushAssemblyMask() { return 0; }
        private bool foyerRushFrozen { get { return false; } }
        private FoyerRushChoice? foyerRushSelection;
        private FoyerRushElevator foyerRushElevator;
        private struct FoyerRushChoice
        {
            public bool IsBossRush, IsSuperBossRush;
        }
        private sealed class FoyerRushElevator
        {
            public object TriggerShortcut() { throw new InvalidOperationException("Unexpected Rush departure in the foyer recovery fixture."); }
            public void StartCoroutine(object routine) { throw new InvalidOperationException("Unexpected Rush coroutine in the foyer recovery fixture."); }
        }
        private bool SetSteamRoomJoinable(bool joinable, string phase) { events.Add(phase); return true; }
        private string SteamIdOfPeer(PeerHandle handle) { return handle.value.ToString(); }
        private bool IsExpectedSteamMember(string steamId) { return false; }
        private uint BindPeerOrigin(Peer peer) { return peer.binding; }
        private void SendLobbyState() { snapshots++; }
        private void SendLobbyReadyRequest() { }
        private void SendOwnLobbyName() { }
        private void SendOwnFoyerReady() { }
        private void HideFoyerLobby() { }
        private void TickTeamRoom() { }
        private void StartSession() { starts++; sessionStarted = true; }
        private void BroadcastSessionState() { }
        private void DumpFrameSeries() { }
        private void SteamSessionTeardown(string reason) { steamTeardowns++; }
        private void CloseCrestConversation(object conversation) { }
        private void TickNpcResponses(bool force) { }
        private void TickNpcConversationLocks(bool force) { }
        private void ResetNpcContributions() { }
        private void ResetNpcGunActions() { }
        private void ResetNpcShopRecovery() { }
        private void ResetNpcWinchesterGames() { }
        private void ClearHostChestCarries() { }
        private void ResetIncomeState() { }
        private uint clientGunSoulRecoverySequence;
        private bool nativeGameOverEntryPending;
        private void ClearGunSoulRecoveryWorld() { }
        private void ClearPeerState() { peers.Clear(); participants.Clear(); remotePlayers.Clear(); }
        private void ClearManualPeer() { manualPeer = default(PeerHandle); }
        private void ReleaseSteamParticipant(Guid identity) { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void RefreshHuntProgressRun() { }
        private void RefreshEnemyKillProgressRun() { }
        private void RefreshBossFlagProgressRun() { }
        private void ResetPickupSession() { }
        private void ResetVitalsSession() { }
        private void ClearNpcJailKeyFloorState() { }
        private void ResetConsumablesHudSession() { }
        private void CancelLocalClone() { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool enabled) { }
        private void ClearHeroSacrifice() { }
        private void ClearGunSoulReset() { }
        private void ClearGhostShots() { }
        private void ClearGhostCorpses() { }
        private void ResetMapTeleportPending() { }
        private void ReleaseMinimapMarkers() { }
        private void ClearGhostExploration() { }
        private void ClearRevivalTraversalTrace() { }
        private void RestoreCoopPlayer(bool dead) { }
        private void RestoreCoopPlayerNative(PlayerController player, bool first, bool second, bool third, bool fourth, Color color, object source) { }
        private void ResetSettlement() { }
    }
}
