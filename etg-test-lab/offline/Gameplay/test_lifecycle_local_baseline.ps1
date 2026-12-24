#requires -Version 7.0
# #2419. Run in a fresh pwsh. No game assemblies, sockets, git or disk output.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp

. (Join-Path $PSScriptRoot '../../support/t3/Life/Sources.ps1')
# Map legacy lookups to their current owners without modifying the shared fixture.
$revivalProjection = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../support/t3/Life/Revival.ps1'))
$oldLookup = "Take TerminalCoordination 'TerminalReplaySettlementCore terminalReplaySettlement terminalSettlementPhase'"
$newLookup = @'
Take-CoreSlice TerminalCoordination TerminalVictoryCoordinator 'Phase AcceptLifecyclePhase hostVictoryReceived clientEndingStartDeadline
        ReplayAborted AbortReplay ReceiveHostVictoryOutcome TryCompleteClientVictory'
    Take ResultRestart 'terminalReplaySettlement terminalSettlementPhase clientEndingReplayAborted TerminalVictoryRequested
        HasTerminalEndingReplay ClientEndingReplayReady ClientEndingReplayRequired ReceiveHostVictoryOutcome TryCompleteClientVictory
        TickTerminalCoordination TryOpenTerminalVictoryPage ReleaseSettledEndingReplays ApplyPendingTerminalSettlement'
'@
if ([regex]::Matches($revivalProjection,[regex]::Escape($oldLookup)).Count -ne 1) { throw 'Ambiguous terminal settlement projection' }
$revivalProjection = $revivalProjection.Replace($oldLookup,$newLookup)
$oldGhostOwner = "Take GhostShots 'ghostShotReceiveSequence'"
if ([regex]::Matches($revivalProjection,[regex]::Escape($oldGhostOwner)).Count -ne 1) { throw 'Ambiguous ghost sequence owner projection' }
$revivalProjection = $revivalProjection.Replace($oldGhostOwner,"Take GhostDamage 'ghostShotReceiveSequence'")
$oldScoreboard = "Take Scoreboard 'SettlementDisplayStateCore settlementDisplay settlementPending settlementFinalized'"
$newScoreboard = @'
Take Scoreboard $null SettlementScoreboard
    (Take DeathSummaryRegistry 'settlementDisplay').Replace('EtgMultiplayer.SettlementScoreboard', 'SettlementScoreboard')
    Take DeathSummaryRegistry 'settlementPending settlementFinalized'
'@
if ([regex]::Matches($revivalProjection,[regex]::Escape($oldScoreboard)).Count -ne 1) { throw 'Ambiguous settlement display projection' }
$revivalProjection = $revivalProjection.Replace($oldScoreboard,$newScoreboard)
$oldIdentity = "Take Identity 'ReadParticipantId'"
$newIdentity = @'
(Take SessionAuthorityAccess 'ReadParticipantId').Replace('EtgMultiplayer.ParticipantIdentityFlow', 'ParticipantIdentityFlow')
    'static class ParticipantIdentityFlow {'
    Take Identity 'ReadParticipantId' ParticipantIdentityFlow
    '}'
'@
if ([regex]::Matches($revivalProjection,[regex]::Escape($oldIdentity)).Count -ne 1) { throw 'Ambiguous participant identity projection' }
$revivalProjection = $revivalProjection.Replace($oldIdentity,$newIdentity)
$oldInteraction = "Take CoopRecoveryInteractionCore 'CoopRecoveryInteractionCore coopRecoveryInteraction'"
$newInteraction = @'
Take CoopRecoveryInteractionCore $null CoopRecoveryInteractionCore
    Take RecoveryCompletion 'coopRecoveryInteraction'
'@
if ([regex]::Matches($revivalProjection,[regex]::Escape($oldInteraction)).Count -ne 1) { throw 'Ambiguous interaction core projection' }
$oldGhostWait = "Take MidRunJoin 'MidRunGhostWaitFlagCore midRunGhostWait localMidRunGhostWaiting'"
$newGhostWait = @'
    (Take GhostEquipment 'MidRunLife') -replace 'UnityEngine\.|EtgMultiplayer\.', ''
    'internal struct MidRunJoinPort {'
    (Take GhostEquipment 'owner MidRunJoinPort LifeReasonMidRunWait LifePhaseDowned LifePhaseReviveCommitted LifePhaseRecovering LifePhaseAlive
        IsClient SessionStarted SettlementFinalized SettlementPending LocalSlot LocalId LocalDowned Deaths LoadingClientFloor FollowedFloor LocalFloor
        TryGetLife GetLife RecoverCoopPitFall AnchorDownedPlayerAt Explore SampleGhostSpeed ProtectCoopPlayer SetLocalDowned ApplyCoopDowningNative
        ShowGhostRoom SetLocalLifePhase RestoreCoopPlayer SetLocalAliveAndClearRecoveryStart BroadcastCoopLife CommitCoopRevival LogBoth' MidRunJoinPort) -replace 'UnityEngine\.|EtgMultiplayer\.|Dungeonator\.', ''
    '}'
    Take-CoreSlice MidRunJoinWarpIntentCore MidRunJoinWarpIntentCore 'clientHotJoinWarpPending Pending RetirePending'
    'private sealed class MidRunJoinFlow {'
    (Take MidRunJoin 'localMidRunGhostWaiting Waiting BeginHostDirectedWait EndWait PublishDownedRecovery ResetJoinState
        midRunJoinWarpIntent ApplyHostDirectedGhostWait ReleaseMidRunGhostWait' MidRunJoinFlow) -creplace '\bPort\b','MidRunJoinPort' -creplace 'CoopLife life','MidRunLife life'
    '}'
    (Take GhostEquipment 'MidRunGhostWaitFlagCore').Replace('EtgMultiplayer.MidRunJoinFlow', 'MidRunJoinFlow')
    (Take GhostEquipment 'midRunGhostWait localMidRunGhostWaiting MidRunJoin MidRunPort ApplyHostDirectedGhostWait ReleaseMidRunGhostWait') -replace 'EtgMultiplayer\.', ''
    Take ReconnectWait $null ReconnectWait
'@
if ([regex]::Matches($revivalProjection,[regex]::Escape($oldGhostWait)).Count -ne 1) { throw 'Ambiguous ghost wait owner projection' }
$revivalProjection = $revivalProjection.Replace('GhostSpeed ClearGhostSpeed', 'GhostSpeed SampleGhostSpeed ClearGhostSpeed')
. ([scriptblock]::Create($revivalProjection.Replace($oldGhostWait,$newGhostWait).Replace($oldInteraction,$newInteraction)))
$product += [Environment]::NewLine + (@(
    Take Session 'PeerTimeout FloorLoadPeerTimeout EffectivePeerTimeout'
    Take Lifecycle 'LifecycleTailState'
    Take Lifecycle 'lifecycleTailState OwnsCoopPlayerDeath CoopSlotConnected HasLivingRecoveringPeer CoopTeamWiped
        coopWipeReleases coopDeathVerdict coopWipeVerdictSnapshot WipeHoldSeconds TickTeamWipeRelease
        CoopSlotSummary IsCoopDown RequestCoopGameOver'
    (Take Lifecycle 'CoopPlayerDeathPrefix').Replace('public static', 'internal static')
    Take HeroSacrifice 'heroSacrificePlayer'
    Take DeathSummaryRegistry 'RosterAllDead'
    Take Lifecycle 'OpenClientPastVictoryPage RequestVictorySettlement'
    Take ResultExit 'ApplyClientCoopPastDuelSettlement'
    'static class SettlementFlowRules {'
    Take SettlementFlowRules 'ShouldApplyClientCoopPastDuelSettlement' SettlementFlowRules
    '}'
    Take DifficultyRules $null DifficultyPresetId
    'static class DifficultySettlementFormat {'
    Take Scoreboard 'ModeBitChallengeStandard ModeBitChallengeDouble' DifficultySettlementFormat
    '}'
    Take Combat 'StatsIdentityOffset StatsRecordSize StatsSharesSize StatsMaxShares StatsShareSize StatsCardSize StatsCardItemsSize
        StatsCardItemsTextBytes StatsCardResourceBytes StatsMaxCardItems StatsParticipationOffset StatsSharesOffset StatsCardOffset
        StatsFlagDeparted StatsFlagRetired PlayerRunStats RoomLedgerShare ReadCardText ReadRunStatsRecord CloneRunStats runStats'
    Take-CoreSlice DeathSummaryRegistry ScoreboardState 'settlementChecksumRejected settlementCorrectionsApplied remoteRoomLedgerRevision'
    Take DeathSummaryRegistry 'scoreboardState settlementStats settlementIdentities settlementReason settlementRevision settlementConnectedMask
        settlementChecksum settlementFreezeTick settlementCommitCut settlementBossesKilled settlementDurationSeconds FrozenDifficultyPresetId
        FrozenDifficultyModesMask settlementMembershipRevision settlementId settlementBranch settlementIntegrity settlementIncompleteBacklog
        settlementUnconfirmedSlots settlementMissingSlots ScoreboardRowSize ScoreboardPeerLimit ScoreboardMagic ScoreboardProtocol
        SettlementAckSize SettlementAckCutOffset SettlementAckIdOffset SettlementAckBranchOffset MsgSettlementAck SettlementIdentityOffset
        SendSettlementAck BuildSettlementPacket ApplyReceivedSettlement'
    (Take DeathSummaryRegistry 'SettlementWirePort SettlementRecordSize SettlementHeaderSize SettlementChecksumOffset SettlementProtocolOffset
        SettlementIntegrityOffset SettlementFreezeTickOffset SettlementCommitCutOffset SettlementMembershipOffset SettlementIdOffset
        SettlementBranchOffset SettlementBacklogOffset SettlementBossesOffset SettlementDurationOffset SettlementDifficultyPresetOffset
        SettlementDifficultyModesOffset SettlementUnconfirmedOffset SettlementMissingOffset SettlementChecksum HandleSettlement') -replace 'EtgMultiplayer\.', ''
) -join [Environment]::NewLine)

# b3584e4d (Lifecycle blob 6657978a): only the storage and its accessors
# differ between the two projections. Both run the same real lifecycle paths.
$prior = @'
    private bool localDowned;
    private byte localLifePhase = LifePhaseAlive;
    private float localRecoveryStart;
    private void SetLocalDowned(bool downed) { localDowned = downed; }
    private void SetLocalLifePhase(byte phase) { localLifePhase = phase; }
    private void SetLocalRecoveryStart(float startTime) { localRecoveryStart = startTime; }
'@

if ($capture -cnotmatch 'completion\.completedAt\s*=\s*Time\.unscaledTime\s*;' -or
    $publish -cnotmatch 'BeginLocalRecoveryAt\s*\(\s*completion\.completedAt\s*\)') {
    throw 'Reconnect recovery no longer uses the completion timestamp'
}


$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Mathf = System.Math;

using PlayerController = LocalLifecycle2419.PlayerController;
using Color = LocalLifecycle2419.Color;
/* PROTECTION */
public sealed partial class LocalLifecycle2419
{
    /* PRODUCT */
    /* STORAGE */

    // Observable native seams. The clock, HealthHaver and animator are independent inputs.
    internal static class Time { public static float unscaledTime; }
    static LocalLifecycle2419 Instance;
    static class Dungeonator { internal static class Dungeon { public static bool IsGenerating; } }
    static class UnityEngine { internal static class Object { public static void DontDestroyOnLoad(object target) {} } }
    internal class GameManager {
        public static GameManager Instance;
        public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer = new PlayerController();
        public bool IsPaused, IsLoadingLevel, IsFoyer;
        public object gameObject;
        public CameraController MainCameraController;
        public void PauseRaw(bool paused) { IsPaused = paused; }
    }
    internal class HealthHaver {
        public bool IsDead = true, IsVulnerable = true, PreventAllDamage;
        public float hp, Armor, lastPeriod;
        public int periods;
        public float GetMaxHealth() { return 3f; }
        public void ForceSetCurrentHealth(float value) { hp = value; }
        public void TriggerInvulnerabilityPeriod(float seconds) { periods++; lastPeriod = seconds; IsVulnerable = false; }
    }
    internal class Animator {
        public bool invulnerable;
        public bool QueryInvulnerabilityFrame() { return invulnerable; }
        public void Stop() {}
    }
    internal class RoomHandler {}
    internal struct Vector2 {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero;
        public float sqrMagnitude { get { return x*x + y*y; } }
        public RoomHandler GetAbsoluteRoom() { return new RoomHandler(); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x, a.y-b.y); }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector2 && this == (Vector2)o; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    internal struct Vector3 {
        public static Vector3 zero;
        public float x, y;
        public static implicit operator Vector3(Vector2 v) { return new Vector3 { x=v.x, y=v.y }; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3 { x=a.x+b.x, y=a.y+b.y }; }
    }
    internal enum ColliderType { HitBox }
    internal enum CollisionLayer { EnemyHitBox, EnemyCollider }
    internal static class CollisionMask { public static int LayerToMask(CollisionLayer a, CollisionLayer b) { return 1; } }
    internal class Body {
        public Vector3 position;
        public Vector2 Velocity;
        public bool CollideWithOthers, enabled, CollideWithTileMap;
        public Action MovementRestrictor, onReset;
        public int resets;
        public Vector2 GetUnitCenter(ColliderType t) { return new Vector2(position.x, position.y); }
        public void Reinitialize() { resets++; if (onReset != null) onReset(); }
        public void AddCollisionLayerIgnoreOverride(int mask) {}
        public void RemoveCollisionLayerIgnoreOverride(int mask) {}
    }
    internal class PhysicsEngine {
        public static PhysicsEngine Instance = new PhysicsEngine();
        public void RegisterOverlappingGhostCollisionExceptions(Body b) {}
    }
    internal struct Color {
        public static Color white;
        public Color(float r, float g, float b, float a) {}
    }
    internal class Material {
        public Color GetColor(string name) { return Color.white; }
        public Vector2 GetVector(string name) { return Vector2.zero; }
    }
    internal class Sprite {
        public Sprite renderer { get { return this; } }
        public Sprite gameObject { get { return this; } }
        public bool enabled;
        public Color color;
        public Material material = new Material();
        public void SetLayerRecursively(int layer) {}
    }
    internal static class LayerMask { public static int NameToLayer(string key) { return 1; } }
    internal static class SpriteOutlineManager {
        public enum OutlineType { EEVEE, NORMAL }
        public static bool HasOutline(Sprite s) { return true; }
        public static void AddOutlineToSprite(Sprite s, Color c, float a, float b, OutlineType t) {}
        public static void ToggleOutlineRenderers(Sprite s, bool enabled) {}
    }
    internal static class AccessTools { public static FieldInfo Field(Type t, string key) { return t.GetField(key); } }
    internal enum PlayableCharacters { Pilot, Eevee, Robot }
    internal enum PlayerInputState { NoInput, AllInput }
    internal class Gun { public void CeaseAttack(bool b) {} }
    internal class Knockback { public void SetImmobile(bool b, string key) {} }
    internal class PassiveItem {}
    internal class CompanionItem : PassiveItem {
        public CompanionItem ExtantCompanion;
        public string DisplayName;
        public Component GetComponent<Component>() where Component : class { return this as Component; }
    }
    internal class CompanionController { public string name; }
    internal class SackKnightController {
        public enum SackKnightPhase { HOLY_KNIGHT }
        public SackKnightPhase CurrentForm;
    }
    internal class PlayerController {
        public PassiveItem[] passiveItems = new PassiveItem[0];
        public int id = 42, DeathsThisRun;
        public int GetInstanceID() { return id; }
        public HealthHaver healthHaver = new HealthHaver();
        public Animator spriteAnimator = new Animator();
        public Body specRigidbody = new Body();
        public Body transform { get { return specRigidbody; } }
        public Sprite sprite = new Sprite();
        public RoomHandler m_currentRoom = new RoomHandler(), m_roomBeforeExit, m_previousExitLinkedRoom;
        public RoomHandler CurrentRoom { get { return m_currentRoom; } }
        public bool InExitCell, m_inExitLastFrame, m_handlingQueuedAnimation, IsFalling, IsGhost, IsVisible;
        public object CurrentExitCell;
        public bool IsCurrentlyCoopReviving, FlatColorOverridden, ForceZeroHealthState, IsOnFire, IsFrozen, IsEthereal;
        public float CurrentFireMeterValue, CurrentPoisonMeterValue, CurrentCurseMeterValue, CurrentDrainMeterValue;
        public float CurrentStoneGunTimer, FreezeAmount;
        public Gun CurrentGun, CurrentSecondaryGun;
        public Knockback knockbackDoer;
        public Vector2 knockbackComponent, immutableKnockbackComponent, ImpartedVelocity;
        public Color m_ghostChargedColor, m_ghostUnchargedColor, baseFlatColorOverride, outlineColor;
        public PlayableCharacters characterIdentity;
        public PlayerInputState CurrentInputState;
        public void ClearDeadFlags() { healthHaver.IsDead = false; }
        public int downClears, warps;
        public bool waitLocked, gunHidden;
        public Vector2 CenterPosition { get { return specRigidbody.GetUnitCenter(ColliderType.HitBox); } }
        public void WarpToPoint(Vector2 target, bool poof, bool followers) { warps++; transform.position=target; specRigidbody.Reinitialize(); }
        public void ForceChangeRoom(RoomHandler room) { m_currentRoom=room; }
        public void ClearInputOverride(string key) {
            if (key == CoopDownInput) downClears++;
            if (key == ReconnectWait.InputKey) waitLocked=false;
        }
        public void ForceStopDodgeRoll() {}
        public void ToggleGunRenderers(bool on, string key) { if (key == CoopDownInput) gunHidden = !on; }
        public void ToggleHandRenderers(bool on, string key) {}
        public void ChangeSpecialShaderFlag(int i, float f) {}
        public void ChangeFlatColorOverride(Color c) {}
        public void ToggleShadowVisiblity(bool on) {}
        public void OnOverrideColorsChanged() {}
        public void DidUnstealthyAction() {}
    }

    // Non-lifecycle collaborators. Use a non-default half-heart rescue to distinguish floor healing.
    internal class VitalsEquipmentWire { public class Page {} }
    internal class RunDifficultyRules { public int DuoRescueMs=3000, TeamRescueMs=3500, RescueHalfHearts=1, RescueArmor=1; }
    static RunDifficultyRules GetActiveFloorDifficultyRules() { return new RunDifficultyRules(); }
    static int GetActiveFloorPlayerCount() { return 3; }
    static readonly Guid owner = new Guid("10000000-0000-0000-0000-000000000001");
    Guid participantId, seat = owner, joiner;
    Guid ParticipantForSlot(int slot) { return slot == 1 ? seat : slot == 0 ? participantId : slot == 3 ? joiner : Guid.Empty; }
    readonly ReconnectWait reconnectWait = new ReconnectWait();
    bool IsClient, hosting = true, sessionStarted = true;
    bool personalPauseActive;
    bool pendingStartSeen, recoveryRuntimeEnabled = true;
    bool clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, recoverySavedPreventDamage;
    byte mySlot;
    byte[] sent;
    int hostFloorCounter = 3, myFloor = 3, releases, traces;
    float sinceLastRx, followLoadTimer = -1f;
    object gunSoulReset;
    PlayerController recoveryProtectedPlayer;
    List<int> coopSignals = new List<int>();
    List<RoomHandler> ghostExploredRooms = new List<RoomHandler>();
    void BroadcastRunPacket(byte[] packet) { sent = packet; }
    void BeginRevivalTraversalTrace() { traces++; }
    void ReleaseGhostCorpse(int slot) { releases++; }
    void SetCoopChestMode(bool on) { chestRevivalContext.ChangeMode(on); }
    static bool IsPermanentSecretRoom(RoomHandler room) { return false; }
    class Peer {
        internal int assignedSlot, loadedFloor = 3;
        internal float lastRx;
        internal bool recoveryRequired;
    }
    Dictionary<int, Peer> peers = new Dictionary<int, Peer>(), remotePlayers = new Dictionary<int, Peer>();
    Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
    bool hostFloorLoading;
    object clientLoadingFloor;
    int teamCloneSlot, starts;
    byte lastReason;
    class Opening {
        internal int victories, duels;
        internal void GameOver() {}
        internal void Victory(byte reason, bool native) { victories++; }
        internal void ClientDuel() { duels++; }
    }
    Opening deathSummaryOpening = new Opening();
    bool CoopPastDuelClaimsDeath(PlayerController player) { return false; }
    bool CoopPastDuelActive() { return false; }
    bool IsSequentialPastTransitionLocked() { return false; }
    bool TryBeginHeroSacrifice() { return false; }
    bool TryBeginTeamClone() { return false; }
    bool TryBeginGunSoulReset() { return false; }
    void AbortSequentialPastQueue(string reason) {}
    void BeginSettlement(byte reason) { starts++; lastReason = reason; settlementDisplay.BeginDisplay(); }
    void CaptureSettlementPortraits() {} void CaptureRuntimeWeaponIcons() {} void FreezeLocalRunControls() {}
    PlayerRunStats GetRunStats(int slot) { throw new Exception("Unexpected rescuer"); }
    IEnumerator RunHeroSacrifice(PlayerController p) { throw new Exception("Unexpected hero"); }
    IEnumerator RunCookieRevival(PlayerController p) { throw new Exception("Unexpected cookie"); }
    IEnumerator RunChestRevival(PlayerController p, Vector2 v, bool chest) { throw new Exception("Unexpected chest"); }
    IEnumerator RunBossRevival(PlayerController p) { throw new Exception("Unexpected boss"); }
    void StartCoroutine(IEnumerator routine) { throw new Exception("Unexpected coroutine"); }
    void StopCoroutine(IEnumerator routine) { throw new Exception("Unexpected coroutine"); }
    void RecoverCoopPitFall(PlayerController p) {}
    void ForceCleanupCheeseWheel(PlayerController p, object arg) {}
    void RestrictGhostMovement() {}
    void ClearCoopGunHideKey(PlayerController p, string key) {}
    void OnTeleportedPlayerReinitialized(Body body) {}
    void LogBoth(string text) {}
    // Inject the same non-default timer and lost native reference, retaining its original ID.
    void SeedVitalsCountdown(float value) { typeof(LocalRecoveryVitalsCore).GetField("vitalsSendTimer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(localRecoveryVitals, value); }
    void LoseProtectedPlayerReference() { typeof(CoopProtectionManager).GetField("coopProtectedPlayer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(coopProtection, null); }
    void ResetBossMetaRewardDedup() {} void CancelLocalClone() {} void ResetSequentialPastQueue() {}
    void ClearGhostMinimapIcons() {} void ResetSettlement() {}
    void ClearBossRevival() {} void ClearChestRevival() {} void ClearCookieRevival() {}
    void ClearGhostShots(int slot = -1) {} void ClearGhostExploration(PlayerController p = null) {}
    void ClearGhostCorpses() {} void ReleaseMinimapMarkers() {} void ClearRevivalTraversalTrace() {}
    void ClearHeroSacrifice() {} void ClearGunSoulReset() {} void ClearGunSoulRecoveryWorld() {}
    void UpdateCoopChestMode() {} void ApplyHeroSacrificePause() {}
    void EndPersonalBook() {} void HandoffPersonalPause() {} void TraceSettlementVisible() {}
    void TickCoopStrandedGunHide() {} void TickCoopDodgeEndGunHide() {} void TickRevivalTraversalTrace() {}
    void TickLocalRescueInput(float dt) {} void TickHostRescues(float dt) {}

    static PlayerController Player { get { return GameManager.Instance.PrimaryPlayer; } }
    static LocalLifecycle2419 Down(int prior = 0) {
        GameManager.Instance = new GameManager();
        Time.unscaledTime = 8f;
        Player.transform.position = new Vector2(3f, 5f);
        var c = new LocalLifecycle2419 { IsClient=true, hosting=false, mySlot=1, participantId=owner };
        c.localVitals.deaths = prior;
        c.SeedVitalsCountdown(1f);
        c.DownLocalPlayer(Player);
        return c;
    }
    static LocalLifecycle2419 Host(int death = 1) {
        var h = new LocalLifecycle2419();
        h.ObserveCoopVitals(1, death, true, new Vector2(9f, 4f), 2f);
        if (!h.CommitCoopRevival(1, death, -1, 3)) throw new Exception("Host did not commit");
        return h;
    }
    static int checks, failures;
    static readonly List<string> groups = new List<string>();
    static void Check(bool ok, string what) {
        checks++;
        if (ok) return;
        failures++;
        Console.WriteLine("FAIL " + what);
    }
    static void Group(string name, Action test) {
        int before = checks;
        test();
        groups.Add(name + "=" + (checks-before));
    }

    static void TeamWipe() {
        foreach (string scenario in new[] { "reattached", "swapped", "two returning", "ready", "reserved", "all down", "expired" })
        foreach (bool edge in new[] { true, false }) {
            GameManager.Instance = new GameManager();
            var host = Instance = new LocalLifecycle2419();
            int returning = scenario == "swapped" ? 1 : 2;
            int fallen = 3 - returning;
            host.peers[fallen] = new Peer { assignedSlot = fallen };
            host.ObserveCoopVitals(fallen, 1, true, new Vector2(3f, 5f), 2f);
            host.ObserveCoopVitals(returning, 0, false, null, 2f);
            var seat = new Peer { assignedSlot = returning, recoveryRequired = scenario != "ready" };
            if (scenario != "reserved") host.peers[returning] = seat;
            if (scenario == "expired") seat.lastRx = 8f;
            if (scenario == "two returning") {
                host.peers[3] = new Peer { assignedSlot = 3, recoveryRequired = true };
                host.ObserveCoopVitals(3, 0, false, null, 2f);
            }
            if (scenario == "all down" || scenario == "two returning")
                host.ObserveCoopVitals(returning, 1, true, new Vector2(4f, 5f), 2f);
            bool wipe = scenario == "all down" || scenario == "reserved" || scenario == "expired";
            string label = scenario + (edge ? " lethal" : " sustained");
            if (edge) Check(!CoopPlayerDeathPrefix(Player), label + " intercept");
            else {
                host.DownLocalPlayer(Player);
                host.TickCoopLifecycle(0.25f);
                Check(!host.gameOverRequested, label + " below hold");
                host.TickCoopLifecycle(0.26f);
            }
            Check(Player.IsGhost && Player.DeathsThisRun == 1 && host.coopLives[0].downed, label + " real down");
            Check(host.RosterAllDead() == wipe, label + " statistics");
            Check(host.gameOverRequested == wipe && host.starts == (wipe ? 1 : 0)
                && (!wipe || host.lastReason == 1) && GameManager.Instance.IsPaused == wipe, label + " settlement");
            Check(host.lifecycleTailState.coopWipeStateReleases == (!edge && wipe ? 1 : 0), label + " timer");
            host.TickCoopLifecycle(0.51f);
            Check(host.starts == (wipe ? 1 : 0), label + " no delayed or duplicate request");
        }
    }

    static void DuplicateDown() {
        var c = Down();
        Check(c.localDowned && c.localLifePhase == LifePhaseDowned && Player.IsGhost, "first down");
        Check(c.localVitals.sequence == 1 && c.localVitals.deaths == 1 && Player.DeathsThisRun == 1, "death once");
        Check(c.vitalsSendTimer == 0f && c.coopProtectedPlayer == Player && Player.healthHaver.PreventAllDamage, "protection");
        Player.transform.position = new Vector2(10f, 11f);
        c.SeedVitalsCountdown(.125f);
        c.DownLocalPlayer(Player);
        Check(c.localDownAnchor == new Vector2(3f, 5f) && Player.specRigidbody.resets == 1, "frozen anchor, no native re-entry");
        Check(c.localVitals.sequence == 1 && c.localVitals.deaths == 1 && Player.DeathsThisRun == 1
            && c.vitalsSendTimer == .125f, "no duplicate publish");
        GameManager.Instance = new GameManager();
        var h = new LocalLifecycle2419();
        h.DownLocalPlayer(Player);
        h.DownLocalPlayer(Player);
        CoopLife l = h.GetCoopLife(0);
        Check(l.phase == LifePhaseDowned && l.reason == LifeReasonLethal && l.downed && l.deaths == 1
            && l.lifeRevision == 1 && l.anchor == h.localDownAnchor, "host observes one episode");
    }

    static void StaleReceipts() {
        foreach (string mismatch in new[] { "identity", "prior death", "deaths", "revivedDeaths", "floor" }) {
            var c = Down(1);
            var h = Host(mismatch == "prior death" ? 1 : 2);
            CoopLife l = h.GetCoopLife(1);
            if (mismatch == "identity") h.seat = new Guid("20000000-0000-0000-0000-000000000002");
            if (mismatch == "deaths") l.deaths++;
            if (mismatch == "revivedDeaths") l.revivedDeaths--;
            if (mismatch == "floor") l.reviveFloor--;
            c.HandleCoopLife(h.BuildCoopLifePacket());
            Check(c.hasCoopLifeRevision && c.coopLives[1].phase == LifePhaseReviveCommitted, mismatch + " installed");
            Check(c.localDowned && c.localLifePhase == LifePhaseDowned && c.localVitals.sequence == 1
                && c.coopReviveCameraFeedback == 0 && Player.specRigidbody.resets == 1, mismatch + " not consumed");
            h.seat = owner; l.deaths = l.revivedDeaths = 2; l.reviveFloor = 3;
            c.HandleCoopLife(h.BuildCoopLifePacket());
            Check(!c.localDowned && c.localLifePhase == LifePhaseRecovering && c.releases == 1, mismatch + " corrected");
        }
        var client = Down();
        var host = Host();
        client.WaitFor(2);
        client.HandleCoopLife(host.sent);
        CoopLife life = host.GetCoopLife(1);
        SetLifePhase(life, LifePhaseRecovering, LifeReasonCommitted);
        client.HandleCoopLife(host.BuildCoopLifePacket());
        client.HandleCoopLife(host.sent);
        Check(client.receivedCoopLifeRevision == 2 && client.coopLives[1].phase == LifePhaseRecovering,
            "older packet cannot roll back receipt");
        life.lifeRevision--; life.phase = LifePhaseReviveCommitted;
        client.HandleCoopLife(host.BuildCoopLifePacket());
        Check(client.receivedCoopLifeRevision == 3 && client.coopLifeStaleSlots == 1
            && client.coopLives[1].phase == LifePhaseRecovering, "newer packet with older slot revision");
        client.TickCoopLifecycle(.1f);
        Check(client.localDowned && client.releases == 0 && Player.specRigidbody.resets == 1, "wait defers restore");
        client.WaitFor(0);
        client.TickCoopLifecycle(.1f);
        Check(!client.localDowned && client.releases == 1 && client.coopReviveCameraFeedback == 1,
            "release consumes cached recovering receipt");
    }

    static void Retry() {
        var c = Down();
        var h = Host();
        var original = Player;
        // Lose both references after LocalVitalsReady, at the position reset. The
        // real RestoreCoopPlayer must decline; no test double writes localDowned.
        original.specRigidbody.onReset = delegate {
            original.specRigidbody.onReset = null;
            c.LoseProtectedPlayerReference();
            GameManager.Instance.PrimaryPlayer = null;
        };
        c.HandleCoopLife(h.sent);
        Check(c.coopReviveRetries == 1 && c.localDowned && c.localLifePhase == LifePhaseDowned, "restore failed");
        Check(c.localVitals.sequence == 1 && c.coopReviveCameraFeedback == 0 && c.traces == 0
            && c.releases == 0 && original.healthHaver.periods == 0, "no false success");
        SetLifePhase(h.GetCoopLife(1), LifePhaseAlive, LifeReasonRecovered);
        byte[] latest = h.BuildCoopLifePacket();
        c.HandleCoopLife(latest);
        Check(c.coopLives[1].phase == LifePhaseAlive && c.localDowned && c.coopReviveRetries == 1,
            "new phase retained while readiness blocks");
        GameManager.Instance.PrimaryPlayer = original;
        Time.unscaledTime = 16f;
        c.TickCoopLifecycle(.1f);
        Check(!c.localDowned && c.localLifePhase == LifePhaseRecovering && c.localRecoveryStart == 16f,
            "retry succeeds without another packet; starts local clock");
        Check(!Player.IsGhost && !Player.healthHaver.IsDead && !Player.healthHaver.PreventAllDamage
            && Player.healthHaver.hp == .5f && Player.healthHaver.lastPeriod == 2f, "ordinary native arguments");
        Check(Player.transform.position.x == 9f && Player.transform.position.y == 4f, "anchor restored without drift");
        c.HandleCoopLife(latest);
        c.HandleCoopLife(h.BuildCoopLifePacket());
        c.TickCoopLifecycle(.1f);
        Check(c.coopReviveCameraFeedback == 1 && c.releases == 1 && c.traces == 1 && c.localVitals.sequence == 2
            && Player.healthHaver.periods == 1 && c.coopReviveRetries == 1, "success only once");
    }

    static void FloorLoad() {
        GameManager.Instance = new GameManager();
        var h = new LocalLifecycle2419();
        h.DownLocalPlayer(Player);
        h.ObserveCoopVitals(1, 1, true, new Vector2(9f, 4f), 2f);
        h.hostFloorCounter = 4;
        h.PrepareCoopFloorLoad(4);
        Check(!h.localDowned && h.localLifePhase == LifePhaseAlive && h.localRecoveryStart == 0f
            && h.coopReviveCameraFeedback == 0 && Player.healthHaver.hp == 1f, "host carried directly alive");
        CoopLife l = h.GetCoopLife(1);
        Check(l.phase == LifePhaseAlive && l.reason == LifeReasonFloorLoad && l.revivedDeaths == 1
            && l.reviveFloor == 4 && l.anchor == Vector2.zero && !l.downed, "authoritative floor receipt");
        var c = Down();
        c.myFloor = 4;
        c.HandleCoopLife(h.BuildCoopLifePacket());
        Check(!c.localDowned && c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 0f
            && !Player.healthHaver.IsVulnerable, "floor receipt skips recovery window");
        Check(Player.transform.position.x == 3f && Player.transform.position.y == 5f && Player.healthHaver.hp == 1f
            && c.coopReviveCameraFeedback == 1, "no corpse teleport or field heal");
        c = Down();
        c.HandleCoopLife(Host().sent);
        Check(c.localLifePhase == LifePhaseRecovering && c.localRecoveryStart == 8f, "recovery before floor change");
        c.PrepareCoopFloorLoad(4);
        Check(c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 0f && c.releases == 1,
            "floor change clears a running recovery");
    }

    static void FloorAuthority() {
        GameManager.Instance = new GameManager();
        var h = new LocalLifecycle2419();
        h.DownLocalPlayer(Player);
        h.SetLocalRecoveryStart(2f);
        var l = h.GetCoopLife(0);
        uint revision = l.lifeRevision;
        h.PrepareCoopFloorLoad(null);
        Check(l.lifeRevision == revision && l.downed && l.revivedDeaths == 0 && l.reviveFloor == 0,
            "null floor does not manufacture a host receipt");
        Check(h.localDowned && h.localLifePhase == LifePhaseDowned && h.localRecoveryStart == 2f
            && Player.IsGhost && h.releases == 0, "null floor does not carry the local body");
        h.ResetCoopSession();
        Check(l.lifeRevision == revision && l.downed && h.coopLives.Count == 0
            && !h.localDowned && h.localLifePhase == LifePhaseAlive && h.localRecoveryStart == 0f,
            "session reset drops the ledger without carrying it");

        var c = Down();
        l = c.GetCoopLife(1);
        l.deaths = 1;
        SetLifePhase(l, LifePhaseDowned, LifeReasonLethal);
        revision = l.lifeRevision;
        c.PrepareCoopFloorLoad(4);
        Check(l.lifeRevision == revision && l.downed && l.revivedDeaths == 0 && l.reviveFloor == 0,
            "client does not author a floor receipt");
        Check(!c.localDowned && c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 0f,
            "client restores its own body independently");
    }

    static void Threshold() {
        var c = Down();
        c.HandleCoopLife(Host().sent);
        Player.healthHaver.IsVulnerable = true;
        Time.unscaledTime = MathF.BitDecrement(8.75f);
        c.UpdateLocalRecovery();
        Check(c.localLifePhase == LifePhaseRecovering, "one float below 0.75s");
        Time.unscaledTime = 8.75f;
        c.UpdateLocalRecovery();
        Check(c.localLifePhase == LifePhaseAlive, "exactly 0.75s");
        Check(c.localRecoveryStart == 8f, "completion retains recovery start");
        Player.healthHaver.IsVulnerable = false;
        c.UpdateLocalRecovery();
        Check(c.localLifePhase == LifePhaseAlive && c.coopReviveCameraFeedback == 1, "completion is sticky");
    }

    static void LocalTransitions() {
        GameManager.Instance = new GameManager();
        var c = new LocalLifecycle2419 { IsClient=true, hosting=false, mySlot=1, participantId=owner };
        Check(!c.localDowned && c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 0f, "initial state");
        Time.unscaledTime = 21f;
        c.BeginLocalRecoveryAt(20.5f);
        Check(c.localLifePhase == LifePhaseRecovering && c.localRecoveryStart == 20.5f, "captured start, not now");
        c.UpdateLocalRecovery();
        Check(c.localLifePhase == LifePhaseRecovering, "captured clock before threshold");
        Time.unscaledTime = 21.25f;
        c.UpdateLocalRecovery();
        Check(c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 20.5f, "captured clock at threshold");
        c.ApplyLocalDowning(Player, false);
        Check(c.localDowned && c.localLifePhase == LifePhaseDowned && c.localRecoveryStart == 20.5f
            && c.localVitals.sequence == 1 && c.localVitals.deaths == 0 && Player.DeathsThisRun == 0, "non-death down");
        c.RestoreCoopPlayer(false);
        Check(!c.localDowned && c.localLifePhase == LifePhaseDowned && c.localRecoveryStart == 20.5f,
            "native restore alone only clears downed");
        c.BeginLocalRecovery();
        Check(c.localLifePhase == LifePhaseRecovering && c.localRecoveryStart == 21.25f, "special revival uses now");
        c.ResetCoopSession();
        Check(!c.localDowned && c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 0f, "reset during recovery");

        c = Down();
        c.SetLocalRecoveryStart(2f);
        c.LoseProtectedPlayerReference();
        GameManager.Instance.PrimaryPlayer = null;
        c.PrepareCoopFloorLoad(4);
        Check(c.localDowned && c.localLifePhase == LifePhaseDowned && c.localRecoveryStart == 0f,
            "failed floor restore still clears clock");
        c.ResetCoopSession();
        Check(!c.localDowned && c.localLifePhase == LifePhaseAlive && c.localRecoveryStart == 0f, "reset while downed");
    }

    static void Invulnerability() {
        foreach (bool native in new[] { false, true })
        foreach (bool animation in new[] { false, true }) {
            var c = Down();
            c.HandleCoopLife(Host().sent);
            Player.healthHaver.IsVulnerable = !native;
            Player.spriteAnimator.invulnerable = animation;
            Time.unscaledTime = 10f;
            c.UpdateLocalRecovery();
            Check(c.localLifePhase == (native || animation ? LifePhaseRecovering : LifePhaseAlive),
                "native=" + native + " animation=" + animation);
            Player.healthHaver.IsVulnerable = true;
            c.UpdateLocalRecovery();
            Check(c.localLifePhase == (animation ? LifePhaseRecovering : LifePhaseAlive), "animation independent");
            Player.spriteAnimator.invulnerable = false;
            c.UpdateLocalRecovery();
            Check(c.localLifePhase == LifePhaseAlive, "both clear");
        }
        var withoutAnimator = Down();
        withoutAnimator.HandleCoopLife(Host().sent);
        Player.spriteAnimator = null;
        Player.healthHaver.IsVulnerable = true;
        Time.unscaledTime = 8.75f;
        withoutAnimator.UpdateLocalRecovery();
        Check(withoutAnimator.localLifePhase == LifePhaseAlive, "no animator");
    }

    // Compare every intermediate local triple, including the exact float bits.
    public static string[] Trace() {
        var rows = new List<string>();
        var c = Down();
        Action<string> sample = delegate(string label) {
            rows.Add(label + ":" + c.localDowned + ":" + c.localLifePhase + ":"
                + BitConverter.SingleToInt32Bits(c.localRecoveryStart));
        };
        sample("down");
        c.DownLocalPlayer(Player);
        sample("duplicate");
        c.HandleCoopLife(Host().sent);
        sample("ordinary");
        Time.unscaledTime = 8.75f;
        Player.spriteAnimator.invulnerable = true;
        c.UpdateLocalRecovery();
        sample("native+animation");
        Player.healthHaver.IsVulnerable = true;
        c.UpdateLocalRecovery();
        sample("animation");
        Player.spriteAnimator.invulnerable = false;
        c.UpdateLocalRecovery();
        sample("recovered");
        Time.unscaledTime = 25f;
        c.BeginLocalRecovery();
        sample("special");
        c.BeginLocalRecoveryAt(24.5f);
        sample("reconnect");
        c.UpdateLocalRecovery();
        sample("captured-before");
        Time.unscaledTime = 25.25f;
        c.UpdateLocalRecovery();
        sample("captured-exact");
        c.PrepareCoopFloorLoad(4);
        sample("floor");
        c = Down();
        c.SetLocalRecoveryStart(3f);
        c.PrepareCoopFloorLoad(null);
        sample("null-floor");
        c.LoseProtectedPlayerReference();
        GameManager.Instance.PrimaryPlayer = null;
        c.PrepareCoopFloorLoad(5);
        sample("missing-player");
        c.ResetCoopSession();
        sample("reset");
        return rows.ToArray();
    }

    public static void Run() {
        Group("teamWipe", TeamWipe);
        Group("terminal", TerminalOrders);
        Group("ghostWait", GhostWaitRelease);
        Group("duplicateDown", DuplicateDown);
        Group("staleReceipt", StaleReceipts);
        Group("retry", Retry);
        Group("floor", FloorLoad);
        Group("floorAuthority", FloorAuthority);
        Group("threshold", Threshold);
        Group("transitions", LocalTransitions);
        Group("invulnerability", Invulnerability);
        Console.WriteLine("LIFECYCLE_LOCAL_BASELINE " + string.Join(" ", groups)
            + " checks=" + checks + " passed=" + (checks-failures) + " failures=" + failures);
        if (failures != 0) throw new Exception("Lifecycle baseline failed");
    }
}
'@
$common = $fixture.Replace('/* PROTECTION */', $protection).Replace('/* PRODUCT */', $product.Replace('EtgMultiplayerPlugin', 'LocalLifecycle2419').Replace('SpeculativeRigidbody', 'Body'))
$common += [Environment]::NewLine + [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'LifecycleSettlementTests.cs'))
$common += [Environment]::NewLine + [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MidRunGhostWaitTests.cs'))
$options = '/langversion:5','/nowarn:0649,0414'
Add-Type -TypeDefinition ($common.Replace('/* STORAGE */', $prior).Replace('LocalLifecycle2419', 'PriorLifecycle2419').Replace('CoopProtectionManager', 'PriorCoopProtectionManager')) -CompilerOptions $options
Add-Type -TypeDefinition ($common.Replace('/* STORAGE */', $current) + [Environment]::NewLine + $state) -CompilerOptions $options

$flags = [Reflection.BindingFlags]'NonPublic,Instance'
if (![LocalLifecycle2419].GetField('localLifeState', $flags).IsInitOnly) { throw 'State reference must be readonly' }
foreach ($name in 'localDowned','localLifePhase','localRecoveryStart') {
    $property = [LocalLifecycle2419].GetProperty($name, $flags)
    if (!$property -or $property.CanWrite) { throw "Expected read-only property $name" }
}
[LocalLifecycle2419]::Run()
$before = [PriorLifecycle2419]::Trace()
$after = [LocalLifecycle2419]::Trace()
if (!$before.Length -or $before.Length -ne $after.Length) { throw 'Trace length mismatch' }
for ($i = 0; $i -lt $before.Length; $i++) {
    if ($before[$i] -cne $after[$i]) { throw "Trace mismatch: $($before[$i]) vs $($after[$i])" }
}
Write-Output "LOCAL_LIFE_DIFF baseline=b3584e4d samples=$($before.Length) differences=0"
