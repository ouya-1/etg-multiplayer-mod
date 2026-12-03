using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object target) { }
        public static void DontDestroyOnLoad(Object target) { }
    }
    public class GameObject : Object { }
    public class Renderer : Object { public bool enabled = true; }
    public class Transform : Object
    {
        public Vector3 position;
        public GameObject gameObject = new GameObject();
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero;
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero;
        public static bool operator ==(Vector3 first, Vector3 second) { return first.x == second.x && first.y == second.y && first.z == second.z; }
        public static bool operator !=(Vector3 first, Vector3 second) { return !(first == second); }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public static bool operator ==(Color first, Color second) { return first.r == second.r && first.g == second.g && first.b == second.b && first.a == second.a; }
        public static bool operator !=(Color first, Color second) { return !(first == second); }
        public override bool Equals(object other) { return other is Color && this == (Color)other; }
        public override int GetHashCode() { return r.GetHashCode() ^ g.GetHashCode() ^ b.GetHashCode() ^ a.GetHashCode(); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
        public static implicit operator Color(Color32 value)
        {
            return new Color { r = value.r / 255f, g = value.g / 255f, b = value.b / 255f, a = value.a / 255f };
        }
    }
    public sealed class Coroutine : Object
    {
        public readonly IEnumerator Routine;
        public bool Completed;
        public Coroutine(IEnumerator routine) { Routine = routine; }
        public void Complete() { Completed = true; }
    }
    public sealed class WaitForSeconds
    {
        private float m_Seconds;
        public WaitForSeconds(float seconds) { m_Seconds = seconds; }
    }
    public sealed class WaitForSecondsRealtime
    {
        public float seconds;
        public WaitForSecondsRealtime(float duration) { seconds = duration; }
    }
    public static class Time { public static float unscaledTime, timeScale = 1f; }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public static class Screen { public static int width = 1280; }
}

public enum PlayableCharacters { Guide, Convict, Eevee }
public enum GungeonFlags { GUNSLINGER_UNLOCKED }
public enum TrackedStats { NUMBER_DEATHS }
public enum PlayerInputState { AllInput, NoInput }
public class QuickRestartOptions { }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static bool operator ==(IntVector2 first, IntVector2 second) { return first.x == second.x && first.y == second.y; }
    public static bool operator !=(IntVector2 first, IntVector2 second) { return !(first == second); }
    public override bool Equals(object other) { return other is IntVector2 && this == (IntVector2)other; }
    public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
}
public class RoomArea { public IntVector2 basePosition; }
public class Room { public RoomArea area = new RoomArea(); }
public class DungeonData
{
    public Room room = new Room();
    public bool CheckInBoundsAndValid(IntVector2 cell) { return true; }
    public Room GetAbsoluteRoomFromPosition(IntVector2 cell) { return room; }
}
public class Dungeon { public DungeonData data = new DungeonData(); }
public class AIActor : UnityEngine.Object
{
    public Room ParentRoom;
    public Transform transform = new Transform();
}
public class HealthHaver { public bool IsDead, PreventAllDamage; }
public class SpeculativeRigidbody { public Vector2 Velocity; }
public class Gun { public void CeaseAttack(bool value) { } }
public class Sprite { public Vector2 WorldCenter; public Renderer renderer = new Renderer(); }
public class PlayerController : UnityEngine.Object
{
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Gun CurrentGun;
    public Sprite sprite = new Sprite();
    public Room CurrentRoom = new Room();
    public bool IsGhost, IsVisible = true;
    public PlayerInputState CurrentInputState;
    public PlayableCharacters characterIdentity;
    public readonly HashSet<string> inputs = new HashSet<string>();
    public void SetInputOverride(string reason) { inputs.Add(reason); }
    public void ClearInputOverride(string reason) { inputs.Remove(reason); }
    public void ForceStopDodgeRoll() { }
}
public class CameraController : UnityEngine.Object
{
    public Transform transform = new Transform();
    public bool ManualControl;
    public Vector3 OverridePosition;
    public float OverrideZoomScale, CurrentZoomScale;
    public void StartTrackingPlayer() { ManualControl = false; }
    public void SetManualControl(bool manual, bool interpolate) { ManualControl = manual; }
}
public class Pixelator : UnityEngine.Object
{
    public static Pixelator Instance = new Pixelator();
    public static bool HasInstance { get { return Instance != null; } }
    public float fade;
    public Color FadeColor;
    public void ClearFreezeFrame() { }
}
public class GameUIRoot : UnityEngine.Object
{
    public void HideCoreUI(string reason) { }
    public void ShowCoreUI(string reason) { }
    public void ToggleLowerPanels(bool visible, bool permanent, string reason) { }
    public static GameUIRoot Instance = new GameUIRoot();
    public void ToggleUICamera(bool enable) { }
}
public static class BraveTime
{
    public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } }
    public static void ClearMultiplier(GameObject target) { }
}
public class GameManager : UnityEngine.Object
{
    public enum GameMode { NORMAL, BOSSRUSH, SUPERBOSSRUSH }
    public enum LevelOverrideState { NONE, END_TIMES }
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsBossIntro;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers;
    public CameraController MainCameraController = new CameraController();
    public bool IsLoadingLevel, PreventPausing, IsPaused;
    public int pauses, restarts;
    public bool pauseSawDeathViewLock;
    public GameMode CurrentGameMode;
    public LevelOverrideState CurrentLevelOverrideState;
    public GameObject gameObject = new GameObject();
    public readonly List<string> events = new List<string>();
    public GameManager() { AllPlayers = new PlayerController[] { PrimaryPlayer }; }
    public void PauseRaw(bool preventUnpausing)
    {
        events.Add("Pause");
        pauseSawDeathViewLock = PrimaryPlayer.inputs.Contains("etgm-boss-death-view") || PreventPausing;
        pauses++;
        IsPaused = true;
    }
    public void QuickRestart(QuickRestartOptions options) { restarts++; }
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool GetFlag(GungeonFlags flag) { return false; }
    public int deathStatWrites;
    public void RegisterStatChange(TrackedStats stat, float value) { deathStatWrites++; }
}
public class TimeTubeCreditsController
{
    public static bool IsTimeTubing;
    public IEnumerator HandleTimeTubeCredits(Vector2 position, bool skipCredits, object source, int index)
    {
        yield return null;
    }
}
public class GuidePastController : UnityEngine.Object { public GameObject gameObject = new GameObject(); }
public class AnimationClip { public string name; }
public class SpriteAnimator { public AnimationClip CurrentClip; }
public class AIAnimator { public SpriteAnimator spriteAnimator = new SpriteAnimator(); }
public class TalkDoer { public AIAnimator aiAnimator = new AIAnimator(); }
public class CarController
{
    public AnimationClip CurrentClip;
    public Transform transform = new Transform();
}
public class ConvictPastController : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public CarController Car = new CarController();
    public TalkDoer BaldoBossTalkDoer = new TalkDoer();
}
public class AmmonomiconController
{
    public static AmmonomiconController ForceInstance = new AmmonomiconController();
    public static AmmonomiconController Instance { get { return ForceInstance; } }
    public int opens;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OpenAmmonomicon(bool isDeath, bool isVictory)
    {
        opens++;
        GameManager.Instance.events.Add("Open");
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public partial class EtgMultiplayerPlugin
    {
        static partial void OnPastSceneObstacleReinitialized(object obstacle);
        private static string MenuText(string english, string chinese) { return chinese; }
        private bool TryAdvanceToNextQueuedPast() { return false; }
        private void ApplyHostDirectedGhostWait() { }
        private void ApplyClientCoopPastDuelSettlement() { }
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3, PacketSize = 24;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 10f;
        private bool IsClient, hosting, sessionStarted = true;
        private bool settlementPending, settlementFinalized, settlementVisible, panelOpen;
        private bool nativeDeathPageOwnsSettlement, victorySettlementRequested;
        private bool settlementDeathRecorded;
        private bool gameOverRequested, hostFloorLoading, localDowned, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private int teamCloneSlot;
        private string deathSummaryOpenReport;
        private long gameOverRequests, gameOverRequestFailures;
        private uint statsRevision = 10, sessionTick = 20, rosterRevision = 5, sessionEpoch = 1;
        private uint settlementRevision, settlementChecksum, settlementFreezeTick, settlementMembershipRevision;
        private uint closingStatsRevision;
        private Guid settlementId, settlementBranch, runBranchId = Guid.NewGuid();
        private Guid participantId;
        private byte settlementReason, settlementConnectedMask, settlementIntegrity, settlementMissingSlots, settlementUnconfirmedSlots;
        private long settlementCommitCut, settlementBossesKilled, settlementIncompleteBacklog;
        private long settlementUnconfirmedFreezes, settlementIncompleteFreezes, settlementProtocolRejected, settlementChecksumRejected;
        private long settlementCorrectionsApplied, settlementCorrectionsSent, settlementCorrectionEvents, settlementCorrectionResends;
        private long settlementAckMismatch, settlementAckIdMismatch;
        private long settlementCorrectionCut = -1;
        private bool settlementCorrectionPublished;
        private float settlementDurationSeconds = -1f, settlementDrainStarted = -1f, runStartUnscaled = -1f;
        private float closingStableSince = -1f, settlementSendTimer, finalReadySendTimer, settlementCorrectionResendUntil = -1f;
        private long appliedHitOrdinal = 4, bossesKilled;
        private int deferredHostHitCount;
        private byte mySlot = 1;
        private int myFloor = 6, hostFloorCounter = 6;
        private bool coopChestMode;
        private uint coopLifeRevision, receivedCoopLifeRevision;
        private bool hasCoopLifeRevision;
        private long coopLifeStaleSlots;
        private enum CoopRevivalKind { Ordinary, FriendshipCookie, HeroSacrifice, Chest, ChestImmediate, Boss }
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
        private sealed class FloorDescriptor { public string scene; }
        private FloorDescriptor currentFloorDescriptor;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Guid> settlementIdentities = new Dictionary<int, Guid>();
        private readonly HashSet<Guid> settlementAcknowledged = new HashSet<Guid>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private PlayerVitals localVitals = new PlayerVitals { sequence = 1 };
        private readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
        private readonly Dictionary<int, object> rescueChannels = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingEnemyHits = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingProjectileContacts = new Dictionary<int, object>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly List<RoomLedgerShare> statsShareScratch = new List<RoomLedgerShare>();
        private readonly Dictionary<string, RoomLedgerEntry> roomLedger = new Dictionary<string, RoomLedgerEntry>();
        private readonly List<string> roomLedgerOrder = new List<string>();
        private Dictionary<string, RoomLedgerEntry> frozenRoomLedger;
        private List<string> frozenRoomOrder;
        private readonly Dictionary<string, RoomLedgerEntry> remoteRoomLedger = new Dictionary<string, RoomLedgerEntry>();
        private readonly List<string> remoteRoomOrder = new List<string>();
        private long remoteRoomLedgerRevision = -1;
        private int remoteBossesKilled;
        private SettlementViewModel settlementView;
        private long settlementViewModelBuilds, roomLedgerEvents, statsCardRefreshUpdates;
        private int settlementTab, settlementSort, settlementSelectedSlot = -1;
        private bool settlementSortDescending;
        private double worldUnknownDamage;
        private int[] perfReceiveHistogram = new int[1];
        private const int PerfReceiveBucketMs = 1;
        private int perfReceiveSamples;
        private double perfReceiveMaxMs;
        private float sinceLastRx;
        private string link = "fixture";
        private readonly string[] settlementTabNames = new string[] { "总览", "首领", "房间", "联机" };
        private byte[] finalSettlementPacket;
        private PeerHandle manualPeer = new PeerHandle { id = 2 };
        private readonly List<byte[]> sentRun = new List<byte[]>(), sentWorld = new List<byte[]>();
        private bool pastSceneActive, pastSceneApplyingControl;
        private bool clientBossIntro, bossCameraLeaseApplied, bossHostManualCamera;
        private bool bossMusicPlaying, bossMusicVictoryEnding, hostEndingWatchdogActive;
        private string bossMusicTrack;
        private int bossMusicStops;
        private float bossMusicNextSendAt;
        private float pastSceneDiscoverAt;
        private uint pastSceneSequence;
        private long pastSceneReceived, pastSceneSent, pastBodyFramesClient, pastBodyPackets;
        private readonly PastSceneWire.Assembler pastSceneAssembler = new PastSceneWire.Assembler();
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, byte[][]> pastSceneLatestStates = new Dictionary<uint, byte[][]>();
        private sealed class PastSceneVisual
        {
            public bool Alive;
            public bool IsAlive() { return Alive; }
        }
        private readonly Dictionary<uint, PastSceneVisual> pastSceneViews = new Dictionary<uint, PastSceneVisual>();
        private Guid ParticipantForSlot(int slot) { return runStats[slot].participantId; }
        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
        private bool ParticipantSlotReserved(int slot) { return slot <= 1; }
        private bool CoopSlotConnected(int slot) { return slot <= 1; }
        private bool LocalVitalsReady() { return true; }
        private void CaptureSettlementPortraits() { }
        private void CaptureRuntimeWeaponIcons() { }
        private void ProtectCoopPlayer(PlayerController player) { }
        private void PrepareSettlementItemIcons() { }
        private void EndHostCheckpoint() { }
        private void LogRunStatsShares() { }
        private bool TryBeginHeroSacrifice() { return false; }
        private bool TryBeginTeamClone() { return false; }
        private bool TryBeginGunSoulReset() { return false; }
        private void UpdateCoopChestMode() { }
        private void SetCoopChestMode(bool enabled) { coopChestMode = enabled; }
        private void ApplyHeroSacrificePause() { }
        private void ApplyLocalCoopRevival() { }
        private void LogBoth(string text) { }
        private List<int> CheckpointCardItems(int slot) { return new List<int>(runStats[slot].cardItems); }
        private string CheckpointCardResources(int slot) { return runStats[slot].cardResources; }
        private string CardItemsSourceOf(int slot) { return "fixture-native-input"; }
        private string DisplayName(int slot) { return "P" + slot; }
        private string FormatDuration(float seconds) { return seconds.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        private double PerfQuantile(int[] histogram, int bucket, int samples, double quantile) { return 0d; }
        private void SendRunPacket(byte[] packet, PeerHandle target) { sentRun.Add(packet); }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentWorld.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { sentWorld.Add(packet); return true; }
        private void BroadcastRunPacket(byte[] packet) { sentRun.Add(packet); }
        private void ClearPastScene()
        {
            GameManager.Instance.events.Add("ClearPastScene");
            pastSceneActive = false;
        }
        private IEnumerator HostEndingSettlementWatchdogCR(int floorAtStart, uint epochAtStart)
        { throw new NotSupportedException("Host ending watchdog is outside the terminal fixture."); }
        private Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(routine); }
        private void StopCoroutine(Coroutine coroutine) { }
    }
}
