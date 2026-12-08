using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public bool destroyed;
        public int GetInstanceID() { return id; }
        public static bool operator ==(Object left, Object right)
        {
            bool a = ReferenceEquals(left, null) || left.destroyed;
            bool b = ReferenceEquals(right, null) || right.destroyed;
            return a || b ? a == b : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return id; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Dungeonator.RoomHandler GetAbsoluteRoom() { return null; }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public Dungeonator.RoomHandler GetAbsoluteRoom() { return null; }
    }
    public sealed class Transform { public Vector2 position; }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public struct Vector4 { public float x, y, z, w; }
    public sealed class Material
    {
        public Color GetColor(string name) { return Color.white; }
        public Vector4 GetVector(string name) { return new Vector4(); }
    }
    public sealed class Renderer { public bool enabled = true; public Material material = new Material(); }
    public sealed class GameObject { public void SetLayerRecursively(int layer) { } }
    public static class LayerMask { public static int NameToLayer(string name) { return 0; } }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
    }
    public static class Time { public static float unscaledTime = 10f, unscaledDeltaTime = 0.02f; }
}

public static class CompletionNative
{
    public static readonly List<string> Calls = new List<string>();
    public static Action<string> Before, After;
    public static string fail;
    public static bool failAfter;
    public static void Reset()
    { Calls.Clear(); Before = After = null; fail = null; failAfter = false; }
    public static void Run(string name, Action action)
    {
        Calls.Add(name);
        if (Before != null) Before(name);
        if (fail == name && !failAfter) throw new InvalidOperationException("native-before-" + name);
        action();
        if (After != null) After(name);
        if (fail == name && failAfter) throw new InvalidOperationException("native-after-" + name);
    }
}
public enum PlayerInputState { NoInput, AllInput }
public enum ColliderType { HitBox }
public struct IntVector2 { public int x, y; }
namespace Dungeonator { public sealed class RoomHandler { } }
public enum PlayableCharacters { Pilot, Eevee }
public sealed class PlayerConsumables { public int Currency; }
public sealed class PixelCollider
{ public Vector2 UnitCenter; public Vector2 UnitDimensions = new Vector2(1f, 1f); }
public static class PlayerStats { public static int GetTotalCurse() { return 0; } }
public enum CollisionLayer { EnemyHitBox, EnemyCollider }
public static class CollisionMask
{
    public static int LayerToMask(params CollisionLayer[] layers) { return 1; }
}
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { }
}
public static class SpriteOutlineManager
{
    public enum OutlineType { NORMAL, EEVEE }
    public static bool HasOutline(Sprite sprite) { return true; }
    public static void AddOutlineToSprite(Sprite sprite, Color color, float offset, float cutoff, OutlineType type) { }
    public static void ToggleOutlineRenderers(Sprite sprite, bool visible) { }
}
public sealed class HealthHaver : UnityEngine.Object
{
    public PlayerController owner;
    public float health = 3f, maximum = 4f, armor;
    public bool preventDamage = true, vulnerable = true;
    public float invulnerability;
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return maximum; }
    public bool IsDead { get { return health <= 0f && armor <= 0f; } }
    public float Armor
    {
        get { return armor; }
        set
        {
            CompletionNative.Run("armor", delegate {
                if (owner == null || owner.ForceZeroHealthState || !IsDead) armor = value;
            });
        }
    }
    public bool PreventAllDamage
    {
        get { return preventDamage; }
        set { CompletionNative.Run("damage-protection", delegate { preventDamage = value; }); }
    }
    public bool IsVulnerable
    {
        get { return vulnerable; }
        set { CompletionNative.Run("vulnerability", delegate { vulnerable = value; }); }
    }
    public void ForceSetCurrentHealth(float value)
    { CompletionNative.Run("health", delegate { health = Math.Min(value, maximum); }); }
    public void TriggerInvulnerabilityPeriod(float seconds)
    { CompletionNative.Run("invulnerability", delegate { invulnerability = seconds; }); }
}
public sealed class SpeculativeRigidbody : UnityEngine.Object
{
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public delegate void MovementRestrictorDelegate(SpeculativeRigidbody body, IntVector2 previous,
        IntVector2 current, ref bool valid);
    public MovementRestrictorDelegate MovementRestrictor;
    public bool enabled = true, CollideWithTileMap = true;
    public void AddCollisionLayerIgnoreOverride(int mask) { }
    public void RemoveCollisionLayerIgnoreOverride(int mask) { }
    public Vector2 GetUnitCenter(ColliderType type) { return Vector2.zero; }
    public bool collide = true;
    public Vector2 velocity;
    public int reinitializations;
    public bool CollideWithOthers
    {
        get { return collide; }
        set { CompletionNative.Run("collisions", delegate { collide = value; }); }
    }
    public Vector2 Velocity
    {
        get { return velocity; }
        set { CompletionNative.Run("velocity", delegate { velocity = value; }); }
    }
    public void Reinitialize() { CompletionNative.Run("body-reinitialize", delegate { reinitializations++; }); }
}
public class PickupObject : UnityEngine.Object { }
public sealed class PassiveItem : PickupObject { }
public sealed class PlayerItem : PickupObject { }
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id)
    {
        if (id < 0 || id >= 824) throw new NotSupportedException("Only stock fixture equipment is available.");
        return new PassiveItem();
    }
}
public sealed class Gun : PickupObject
{
    public int stopped;
    public void CeaseAttack(bool value) { CompletionNative.Run("gun-stop", delegate { stopped++; }); }
}
public sealed class KnockbackDoer : UnityEngine.Object
{
    public bool immobile;
    public void SetImmobile(bool value, string key)
    { CompletionNative.Run("immobile", delegate { immobile = value; }); }
}
public sealed class Sprite : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public Renderer renderer = new Renderer();
    public Color tint = Color.white;
    public Color color
    {
        get { return tint; }
        set { CompletionNative.Run("color", delegate { tint = value; }); }
    }
}
public sealed class SpriteAnimator : UnityEngine.Object
{
    public bool hasClip = true, playing;
    public object GetClipByName(string name)
    {
        object clip = null;
        CompletionNative.Run("clip-lookup", delegate { if (hasClip) clip = new object(); });
        return clip;
    }
    public void Play(string name) { CompletionNative.Run("animation-play", delegate { playing = true; }); }
    public void Stop() { CompletionNative.Run("animation-stop", delegate { playing = false; }); }
}
public sealed class PlayerInventory
{
    public Gun CurrentGun = new Gun(), CurrentSecondaryGun = new Gun();
}
public sealed class PlayerController : UnityEngine.Object
{
    public PlayerInventory inventory = new PlayerInventory();
    public PlayerConsumables carriedConsumables = new PlayerConsumables();
    public Transform transform = new Transform();
    public Dungeonator.RoomHandler CurrentRoom = new Dungeonator.RoomHandler();
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Gun CurrentGun { get { return IsGhost ? null : inventory.CurrentGun; } }
    public Gun CurrentSecondaryGun { get { return IsGhost ? null : inventory.CurrentSecondaryGun; } }
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public Sprite sprite = new Sprite();
    public SpriteAnimator spriteAnimator = new SpriteAnimator();
    public UnityEngine.Object primaryHand = new UnityEngine.Object(), secondaryHand = new UnityEngine.Object();
    public int DeathsThisRun = 2;
    public bool ForceZeroHealthState, IsFalling, gunVisible = true, handsVisible = true;
    public bool IsGhost, IsVisible = true, FlatColorOverridden, m_handlingQueuedAnimation;
    public bool InExitCell;
    public object CurrentExitCell;
    public Dungeonator.RoomHandler m_currentRoom, m_roomBeforeExit, m_previousExitLinkedRoom;
    public bool m_inExitLastFrame;
    public void Reinitialize() { specRigidbody.Reinitialize(); }
    public void ForceChangeRoom(Dungeonator.RoomHandler room) { CurrentRoom = room; }
    public Color m_ghostChargedColor, m_ghostUnchargedColor, baseFlatColorOverride, outlineColor;
    public PlayableCharacters characterIdentity;
    public Vector2 knockbackComponent, immutableKnockbackComponent, ImpartedVelocity;
    public void ChangeFlatColorOverride(Color color) { CompletionNative.Run("flat-color", delegate { }); }
    public void ChangeSpecialShaderFlag(int flag, float value) { CompletionNative.Run("shader-flag", delegate { }); }
    public void ToggleShadowVisiblity(bool value) { CompletionNative.Run("shadow", delegate { }); }
    public void OnOverrideColorsChanged() { CompletionNative.Run("override-color", delegate { }); }
    public readonly HashSet<string> inputs = new HashSet<string>();
    public PlayerInputState input = PlayerInputState.AllInput;
    public PlayerController() { healthHaver = new HealthHaver { owner = this }; }
    public PlayerInputState CurrentInputState
    {
        get { return input; }
        set { CompletionNative.Run("input-state", delegate { input = value; }); }
    }
    public void SetInputOverride(string name)
    { CompletionNative.Run("set:" + name, delegate { inputs.Add(name); }); }
    public void ClearInputOverride(string name)
    { CompletionNative.Run("clear:" + name, delegate { inputs.Remove(name); }); }
    public void ForceStopDodgeRoll() { CompletionNative.Run("roll-stop", delegate { }); }
    public void ToggleGunRenderers(bool value, string key)
    { CompletionNative.Run("gun-render", delegate { gunVisible = value; }); }
    public void ToggleHandRenderers(bool value, string key)
    { CompletionNative.Run("hand-render", delegate { handsVisible = value; }); }
}
public sealed class Dungeon : UnityEngine.Object { public object data = new object(); }
public sealed class CameraController
{
    public void ForceToPlayerPosition(PlayerController player)
    { throw new NotSupportedException("Gun Soul camera recovery is outside this fixture."); }
}
public sealed class GameManager : UnityEngine.Object
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
    public CameraController MainCameraController = new CameraController();
    public bool IsFoyer, IsLoadingLevel, IsPaused;
}

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap
    {
        internal const int FirstExternal = 824;
        internal int ToWirePickupId(int id) { if (id < 0 || id >= FirstExternal) throw new NotSupportedException("Only stock equipment is modeled."); return id; }
        internal int FromWirePickupId(int id) { return ToWirePickupId(id); }
    }
    public struct PeerHandle
    {
        public int value;
        public PeerHandle(int value) { this.value = value; }
        public bool IsValid { get { return value > 0; } }
    }
    internal enum CoopRevivalKind : byte { Ordinary, FriendshipCookie, HeroSacrifice, Chest, ChestImmediate, Boss }

    public partial class EtgMultiplayerPlugin
    {
        static partial void OnTeleportedPlayerReinitialized(SpeculativeRigidbody playerBody);
        private void ReplayDoctorPresentation(Peer peer) { }
        private void RepublishLocalDoctorPresentation() { }
        private static EtgMultiplayerPlugin Instance;
        private bool localHeroEligible, localHeroFinished, localCloneWaiting, localGunSoulWaiting;
        private void ClearBossRevival() { }
        private void CancelLocalClone() { }
        private void ResetRatMazeRecoveryBaseline() { }
        private bool ApplyRatMazeBaseline() { return true; }
        private object recoveryFlagSearchFoyer;
        private ClientRecoveryJournal recoveryFlagSearchJournal;
        private float recoveryFlagSearchAt;
        private byte[] pendingRecoveryHandshakePacket;
        private PeerHandle pendingRecoveryHandshakePeer;
        private void SendHeartStorageFull() { }
        private void ReplayMeduziCorpseTerminals(PeerHandle peer) { }
        private void TickRecoveryReceive() { }
        private void TickRecoveryFloor() { }
        private bool CompleteClientRecoveryWrite(bool wait) { return true; }
        private void TryLoadBufferedHostCheckpoint() { }
        private void TryLoadBufferedClientJournal() { }
        private bool TryMatchCrossTransportClientJournal() { return false; }
        private void TickClientRecoveryPersistence(float dt) { }
        private void WaitForIncomeRecoveryWrite() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private System.Collections.IEnumerator cookieRevival, heroSacrificeRoutine;
        private void StopCoroutine(System.Collections.IEnumerator routine) { }
        private void ClearHeroSacrifice() { }
        private const float PeerTimeout = 10f;
        private bool IsClient = true, hosting, sessionStarted = true, recoveryRuntimeEnabled = true;
        private bool clientRecoveryRequired = true, clientRecoveryApplied = true, clientJournalRestoreActive;
        private bool clientRecoveryInventoryPrepared = true, receiptCurrent = true, admitted = true, floorReady = true;
        private bool clientRecoveryArkFactoryReset;
        private uint clientGunSoulRecoverySequence, gunSoulWorldOnlineStartSequence, drillRoomAppliedSequence;
        private struct WaitBoundary { public byte Slot; }
        private WaitBoundary reconnectWait; // A restoring client has not taken the reconnect clock.
        private object gunSoulReset;
        private sealed class GunSoulRecovery { public bool waiting; public uint personalSequence; }
        private static class GunSoulResetWire
        {
            public sealed class Frame
            { public uint sequence; public byte members; public Guid participant; public int deaths, cellX, cellY; }
        }
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults = new List<GunSoulResetWire.Frame>();
        private bool GunSoulPeerWorldRecoveryReady(Peer peer) { return true; }
        private bool GunSoulWorldRecoveryReady { get { return true; } }
        private uint? GunSoulWorldRecoveryTopologyCut { get { return null; } }
        private void TickGunSoulRecoveryWorld() { }
        private void TickGunSoulWorldRecovery(bool ready, bool topologyReady) { }
        private void BeginGunSoulWorldRecovery()
        { throw new NotSupportedException("Active Gun Soul reset is outside this fixture."); }
        private void CompleteGunSoulWorldRecovery() { }
        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved, int deaths, int floor,
            uint requested, Vector3 position, out uint sequence)
        {
            if (saved != null || requested != 0)
                throw new NotSupportedException("Gun Soul revival is outside this fixture.");
            sequence = 0;
            return true;
        }
        private bool NpcShopRecoveryReady(ClientRecoveryJournal journal) { return true; }
        private bool NpcWinchesterRecoveryReady(ClientRecoveryJournal journal) { return true; }
        private Guid admissionAttemptId;
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in this fixture.
        private readonly List<object> pendingDrillRoomEvents = new List<object>();
        private readonly List<object> pendingEnemyHits = new List<object>();
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private bool personalPauseActive;
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private void ClearGhosts() { }
        private void ResetMidRunJoinState() { }
        private void ResetMapTeleportPending() { }
        private void BeginDrillRoomReplay(Peer peer) { }
        private void SetCoopChestMode(bool value) { }
        private void ClearGhostShots(int slot)
        { CompletionNative.Run("ghost-restore-entry", delegate { }); }
        private bool clientHostResumeRequired, clientHostResumeApplied, clientHostResumePrepared, clientHostSelectingCharacter;
        private bool hostFloorLoading, hostContinuationPending, hasRosterRevision, CheckpointLocalBlocked;
        private bool settlementPending, settlementFinalized, localDowned, suppressWipeDeathAnimation;
        private bool recoverySavedPreventDamage, coopSavedPreventDamage, coopSavedCollisions = true;
        private bool DebugModeEnabled, DebugGodModeSelected;
        private byte mySlot = 1, localLifePhase;
        private int myFloor = 2, lastFollowedFloor = 2, hostFloorCounter = 2, nextDropId = 2, coopProtectedPlayerId;
        private uint sessionEpoch = 9, localOriginBinding = 4, nextHitSequence = 2, localRescueSequence = 2;
        private uint nextPlayerShotId = 2, nextPlayerMeshId = 2, clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private float localRecoveryStart, vitalsSendTimer = 4f, recoveryHandshakeTimer, clientRecoveryTimer;
        private float clientHostResumeDiagTimer, recoveryHandshakeRejectTimer, sinceLastRx, helloTimer;
        private long clientRecoveryRestores;
        private Vector2 localDownAnchor;
        private float localGhostSpeed, ghostSavedShaderFlag;
        private PlayerController ghostFormPlayer;
        private Color ghostSavedChargedColor, ghostSavedUnchargedColor, ghostSavedFlatColor;
        private static readonly Color GhostFormColor = new Color(0.65f, 0.65f, 0.65f, 1f);
        private static readonly FieldInfo GhostChargedColorField = typeof(PlayerController).GetField("m_ghostChargedColor");
        private static readonly FieldInfo GhostUnchargedColorField = typeof(PlayerController).GetField("m_ghostUnchargedColor");
        private static readonly FieldInfo GhostQueuedAnimationField = typeof(PlayerController).GetField("m_handlingQueuedAnimation");
        private SpeculativeRigidbody ghostMovementBody;
        private Dungeonator.RoomHandler ghostDepartureRoom;
        private static bool IsPermanentSecretRoom(Dungeonator.RoomHandler room) { return false; }
        private void RestrictGhostMovement(SpeculativeRigidbody body, IntVector2 previous,
            IntVector2 current, ref bool valid) { }
        private void ClearGhostExploration(PlayerController player = null) { }
        private void ReleaseGhostCorpse(int slot) { }
        // #413：产品在 `RestoreCoopPlayerNative` 里新调的两个方法。这个切片只投影该函数本体，
        // 而它自己的 stub 世界没有 Unity 类型，所以这里给它们留空实现，让切片的契约不变。
        private void RestoreCoopStatusLayer(PlayerController player) { }
        // 既有缺口：`EtgMultiplayerLifecycle.cs:829` 在投影进来的 `RestoreCoopPlayerNative` 里调它，
        // 而这个切片从没投影过它 —— 在本次改动之前这条切片就已经编译失败。
        private void ClearCoopGunHideKey(PlayerController player, string key) { }
        private void RecoverCoopPitFall(PlayerController player) { }
        private string recoveryHandshakeRejectReason = "", linkError = "", error = "";
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private Guid connectionProcessId = Guid.NewGuid(), hostIdentity = Guid.NewGuid(), clientHostTransfer;
        private PeerHandle manualPeer = new PeerHandle(17);
        private ClientRecoveryJournal pendingClientJournal;
        private ClientInventoryPreparation clientInventoryPreparation;
        private HostCheckpoint clientHostCheckpoint;
        private object clientHostReceiver, checkpointGenerationContext, activeCheckpointNativeRestore;
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor(), clientLoadingFloor;
        private PlayerController recoveryProtectedPlayer, coopProtectedPlayer;
        private Color coopSavedColor = Color.white;
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly Dictionary<Peer, HitHistory> hitHistories = new Dictionary<Peer, HitHistory>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores =
            new Dictionary<PlayerController, ClientJournalRestore>();
        private PlayerVitals localVitals = Vitals(5);
        private readonly StreamFixture blankStreams = new StreamFixture();
        private readonly LogFixture Log = new LogFixture();
        private LinkState link;
        private byte[] sent;
        private int sends, persists, observations;
        private string escaped;
#if !RECOVERY_COMPLETION
        private bool clientRecoveryCompletionActive;
#endif
        private enum LinkState { Connected, Connecting }
        private sealed class StreamFixture
        { public int DropAll() { return 1; } public string Describe() { return "fixture"; } }
        private sealed class LogFixture { public void LogInfo(string message) { } }
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot, lastDropOperation, loadedFloor;
            public uint originBinding, connectionGeneration, highestPlayerShotId, highestPlayerMeshId;
            public Guid participantId, processIdentity;
            public bool transportRecoveryPending, recoveryRequired, hostResumeRequired;
            public object hostResumeSender;
            public float lastRx;
        }
        private sealed class PickupOutcome { public HashSet<Guid> acknowledged = new HashSet<Guid>(); }
        private sealed class HitHistory { public bool hasHighest; public uint highest; }
        private sealed class FloorDescriptor { public int generation = 2; public string scene = "tt_castle"; }
        private sealed class Inventory { public byte character; }
        private sealed class CheckpointPlayer { public Inventory inventory = new Inventory(); }
        private sealed class HostCheckpoint
        {
            public Guid id = Guid.NewGuid();
            public uint epoch = 8, layout = 99;
            public Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
#if !CLONE_RECOVERY
        private sealed class ClientRecoveryJournal
        {
            public uint epoch; public Guid identity, host; public int slot, floor;
            public PlayerVitals vitals = Vitals(5);
            public GunSoulRecovery gunSoul;
            public uint? gunSoulWorldSequence;
        }
        private object pendingTeleporterJournalPosition;
        private sealed class ClientJournalRestore
        { public ClientRecoveryJournal journal; public bool completed = true, failed; }
#endif

        // Inventory reconstruction, admission and persistence are explicit boundaries.
        private bool ClientRecoveryBlocked { get { return clientRecoveryRequired || clientHostResumeRequired; } }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? hostIdentity : participantId; }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer identity)
        {
            Peer current;
            return admitted && slot == 0 && binding != 0 && remotePlayers.TryGetValue(0, out current)
                && ReferenceEquals(current, identity) && identity.originBinding == binding
                && identity.participantId == hostIdentity;
        }
#if !CLONE_RECOVERY
        private bool ClientJournalRestoreCommitted(ClientRecoveryJournal journal)
        {
            ClientJournalRestore receipt;
            return receiptCurrent && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                && clientJournalRestores.TryGetValue(GameManager.Instance.PrimaryPlayer, out receipt)
                && receipt.completed && !receipt.failed && ReferenceEquals(receipt.journal, journal);
        }
#endif
        private void RestoreClientJournal(ClientRecoveryJournal journal) { }
        private bool NpcGunslingRecoveryReady(ClientRecoveryJournal journal)
        {
#if CLONE_RECOVERY
            if (journal.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling tasks are outside the Clone recovery fixture.");
#endif
            return true;
        }
        private void TickNpcHostJournal(float dt) { }
        private void SelectRecoveredCharacter() { }
        private bool SelectCheckpointCharacter(byte character) { return true; }
        private bool NativeFloorReady(FloorDescriptor descriptor) { return floorReady && descriptor != null; }
        private string NativeFloorReadyBreakdown(FloorDescriptor descriptor) { return "fixture"; }
        private uint CheckpointLayoutHash() { return 99; }
        private void ProtectForRecovery() { }
        private CoopLife GetCoopLife(int slot) { return coopLives[slot]; }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed) { observations++; }
        private void PersistClientRecovery() { persists++; }
        private void ReplayRecentDeathDescriptors() { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void SetRecoveryError(string message) { error = message; }
        private void LogBoth(string message) { }
        private void SendTo(byte[] packet, PeerHandle target) { sent = (byte[])packet.Clone(); sends++; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void RequireRecovery(bool valid, string message)
        { if (!valid) throw new InvalidDataException(message); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }

        private static PlayerVitals Vitals(uint sequence)
        {
            return new PlayerVitals { sequence = sequence, health = 3f, maximum = 4f, armor = 0f,
                damageTaken = 4d, armorLost = 2d, deaths = 2, hitboxSize = new Vector2(1f, 1f),
                hitboxOffset = new Vector2(0.1f, 0.2f), equipText = "fixture", curse = 3, statusBits = 1 };
        }
        private static void Prepare(EtgMultiplayerPlugin p, string mode, bool resume)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            p.recoveryProtectedPlayer = player;
            p.recoverySavedPreventDamage = false;
            p.clientRecoveryRequired = p.clientRecoveryApplied = !resume;
            p.clientHostResumeRequired = p.clientHostResumeApplied = p.clientHostResumePrepared = resume;
            p.clientRecoveryInventoryPrepared = true;
            p.clientInventoryPreparation = new ClientInventoryPreparation { player = player, completed = true };
            player.inputs.Add(RecoveryInput);
            player.healthHaver.preventDamage = true;
            p.coopLives[p.mySlot] = new CoopLife { identity = p.participantId, deaths = 3, revivedDeaths = 3 };
            p.pendingClientJournal = null;
            p.clientHostCheckpoint = null;
            p.coopProtectedPlayer = null; p.coopProtectedPlayerId = 0; p.localDowned = false;
            if (resume)
            {
                p.clientHostCheckpoint = new HostCheckpoint();
                p.clientHostCheckpoint.players.Add(p.mySlot, new CheckpointPlayer());
                p.clientHostTransfer = Guid.NewGuid();
            }
            else
            {
                Check(!p.clientJournalRestores.ContainsKey(player), "A successful journal receipt still occupies this player.");
                p.pendingClientJournal = new ClientRecoveryJournal { identity = p.participantId,
                    host = p.hostIdentity, epoch = p.sessionEpoch, slot = p.mySlot, floor = p.myFloor };
                p.clientJournalRestores.Add(player, new ClientJournalRestore { journal = p.pendingClientJournal });
            }
            if (mode == "down")
            {
                p.coopLives[p.mySlot].downed = true;
                p.coopLives[p.mySlot].phase = LifePhaseDowned;
                p.coopLives[p.mySlot].revivedDeaths = 2;
                p.coopLives[p.mySlot].ghostSpeed = 12f;
            }
            else if (mode == "revive" || mode == "robot" || mode == "already-alive" || mode == "armor-only")
            {
                p.localDowned = true; p.localLifePhase = LifePhaseDowned;
                p.coopProtectedPlayer = player; p.coopProtectedPlayerId = player.GetInstanceID();
                p.coopSavedPreventDamage = false; p.coopSavedCollisions = true;
                p.coopSavedColor = new Color(0.3f, 0.7f, 0.8f, 1f);
                p.recoverySavedPreventDamage = true;
                player.healthHaver.health = mode == "already-alive" ? 3f : 0f;
                player.specRigidbody.collide = false;
                player.sprite.tint = new Color(0.65f, 0.65f, 0.65f, 1f);
                player.gunVisible = player.handsVisible = false; player.knockbackDoer.immobile = true;
                player.inputs.Add(CoopDownInput); player.inputs.Add(CoopResultsInput);
                player.input = PlayerInputState.NoInput; player.spriteAnimator.playing = true;
                player.IsGhost = true;
                p.ghostFormPlayer = player;
                if (mode == "robot") { player.ForceZeroHealthState = true; player.healthHaver.maximum = 0f; }
            }
        }
        private static EtgMultiplayerPlugin Scene(string mode, bool resume)
        {
            CompletionNative.Reset();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Instance = p; GameManager.Instance = new GameManager(); Time.unscaledTime = 10f;
            p.peers.Add(p.manualPeer, new Peer { handle = p.manualPeer, assignedSlot = 0,
                connectionGeneration = 7, originBinding = 8 });
            p.remotePlayers.Add(0, new Peer { handle = p.manualPeer, assignedSlot = 0,
                connectionGeneration = 3, originBinding = 10, participantId = p.hostIdentity });
            Prepare(p, mode, resume);
            return p;
        }
        private static byte[] Ack(EtgMultiplayerPlugin p, string mode)
        {
            p.SendClientRecoveryHandshake();
            Check(p.sent != null, "The current owner did not send a recovery request.");
            byte[] ack = BuildRecoveryHandshake(2, p.mySlot, p.sessionEpoch, p.myFloor, p.connectionProcessId);
            Array.Copy(p.sent, RecoveryHandshakeNonceOffset, ack, RecoveryHandshakeNonceOffset, 16);
            Array.Copy(BitConverter.GetBytes(21u), 0, ack, 32, 4);
            Array.Copy(BitConverter.GetBytes(31), 0, ack, 36, 4);
            Array.Copy(BitConverter.GetBytes(41u), 0, ack, 96, 4);
            Array.Copy(BitConverter.GetBytes(51u), 0, ack, 100, 4);
            Array.Copy(BitConverter.GetBytes(61u), 0, ack, 104, 4);
            PlayerVitals authority = Vitals(10);
            authority.health = mode == "revive" || mode == "robot" || mode == "armor-only" ? 0f : 2f;
            authority.armor = mode == "revive" || mode == "robot" ? 0f : 1f;
            authority.damageTaken = 9d; authority.armorLost = 5d; authority.deaths = 3;
            WriteVitalsCoreRecord(ack, RecoveryHandshakeVitalsOffset, p.mySlot, authority);
            return ack;
        }
        private static string Managed(EtgMultiplayerPlugin p)
        {
            return p.nextHitSequence + ":" + p.nextDropId + ":" + p.localRescueSequence + ":"
                + p.nextPlayerShotId + ":" + p.nextPlayerMeshId + ":" + p.localVitals.sequence + ":"
                + p.localVitals.deaths + ":" + p.localVitals.damageTaken + ":" + p.localVitals.armorLost + ":"
                + p.clientRecoveryRequired + ":" + p.clientHostResumeRequired + ":" + p.clientRecoveryCompletedEpoch
                + ":" + p.clientHostResumeCompletedEpoch + ":" + p.localDowned + ":" + p.localLifePhase + ":"
                + p.vitalsSendTimer + ":" + p.persists + ":" + (p.pendingClientJournal == null) + ":"
                + (p.clientHostCheckpoint == null) + ":" + (p.recoveryProtectedPlayer == null) + ":"
                + (p.coopProtectedPlayer == null) + ":" + p.clientRecoveryInventoryPrepared + ":"
                + (p.clientInventoryPreparation == null) + ":" + p.localVitals.flags + ":" + p.localCloneWaiting;
        }
        private static void Deliver(EtgMultiplayerPlugin p, byte[] ack)
        {
            try { p.HandleRecoveryHandshake(ack, p.manualPeer); p.TickPendingRecoveryHandshake(); }
            catch (Exception error) { p.escaped = error.GetType().Name + ": " + error.Message; }
        }
        private static void Completed(EtgMultiplayerPlugin p)
        {
            Check(!p.clientRecoveryRequired && !p.clientHostResumeRequired && p.pendingClientJournal == null
                && p.clientHostCheckpoint == null && p.clientRecoveryCompletedEpoch == p.sessionEpoch,
                "Recovery did not complete: " + p.error + " " + p.escaped);
            Check(p.nextHitSequence == 21 && p.nextDropId == 31 && p.localRescueSequence == 41
                && p.nextPlayerShotId == 51 && p.nextPlayerMeshId == 61 && p.persists == 1,
                "Completion counters or persistence were not published once.");
            Check(p.recoveryProtectedPlayer == null && !p.clientRecoveryInventoryPrepared
                && p.clientInventoryPreparation == null, "Successful recovery retained its preparation owner.");
            Check(!p.clientJournalRestores.ContainsKey(GameManager.Instance.PrimaryPlayer),
                "Successful recovery retained its journal receipt.");
        }
        private static int checks, failures, observationsRun, observationFailures;
        private sealed class CompletionAssertion : Exception
        { public CompletionAssertion(string message) : base(message) { } }
        private static void Check(bool valid, string message) { if (!valid) throw new CompletionAssertion(message); }
        private static void Case(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (CompletionAssertion error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private static bool CompletionFailed(EtgMultiplayerPlugin p)
        {
#if RECOVERY_COMPLETION
            ClientRecoveryCompletion receipt;
            return p.clientRecoveryCompletions.TryGetValue(GameManager.Instance.PrimaryPlayer, out receipt)
                && receipt.started && receipt.failed && !receipt.completed && !p.clientRecoveryCompletionActive;
#else
            return false;
#endif
        }
        private static void FaultCase(string mode, string point, bool after)
        {
            Case("completion-fault-" + mode + "-" + point + "-" + (after ? "after" : "before"), delegate {
                EtgMultiplayerPlugin p = Scene(mode, false); byte[] ack = Ack(p, mode);
                string before = Managed(p);
                CompletionNative.fail = point; CompletionNative.failAfter = after;
                Deliver(p, ack);
                Check(CompletionNative.Calls.Contains(point), "Fault boundary was not reached.");
                Check(Managed(p) == before, "Failed native completion published managed state.");
                Check(GameManager.Instance.PrimaryPlayer.inputs.Contains(RecoveryInput),
                    "Failed native completion returned without the recovery input lock.");
                Check(GameManager.Instance.PrimaryPlayer.healthHaver.PreventAllDamage,
                    "Failed native completion returned without damage protection.");
                Check(CompletionFailed(p), "Failed native completion lost its terminal receipt.");
                int calls = CompletionNative.Calls.Count;
                CompletionNative.fail = null;
                Deliver(p, ack);
                Check(CompletionNative.Calls.Count == calls && Managed(p) == before,
                    "A failed native attempt was replayed.");
                p.ResetClientHostContinuation();
                byte[] retry = Ack(p, mode);
                Deliver(p, retry);
                Check(CompletionNative.Calls.Count == calls && Managed(p) == before,
                    "A new nonce replayed the same failed native player.");
            });
        }
        private static void Retire(string name, Action<EtgMultiplayerPlugin> change,
            string mode = "alive", string nativePoint = "health", bool resume = false, string limitation = null)
        {
            Action run = delegate {
                EtgMultiplayerPlugin p = Scene(mode, resume); byte[] ack = Ack(p, mode);
                bool observed = false; string after = null; int boundary = 0;
                CompletionNative.After = delegate(string point) {
                    if (point != nativePoint) return;
                    CompletionNative.After = null; observed = true;
                    change(p); after = Managed(p); boundary = CompletionNative.Calls.Count;
                };
                Deliver(p, ack);
                if (limitation != null)
                {
                    int completedCalls = CompletionNative.Calls.Count;
                    bool managedUnchanged = Managed(p) == after;
                    bool unpublished = p.persists == 0 && CompletionFailed(p);
                    string continued = boundary <= completedCalls
                        ? string.Join(",", CompletionNative.Calls.GetRange(boundary, completedCalls - boundary).ToArray()) : "invalid";
                    Deliver(p, ack);
                    bool replayed = CompletionNative.Calls.Count != completedCalls || Managed(p) != after;
                    bool valid = observed && managedUnchanged && unpublished && !replayed;
                    if (!valid) observationFailures++;
                    Console.WriteLine("OBSERVATION completion-retire-" + name
                        + " status=" + (valid ? "KNOWN_SYNTHETIC_LIMITATION" : "UNEXPECTED_FAILURE")
                        + " callbackReached=" + observed + " strictImmediateStop=" + (observed && completedCalls == boundary)
                        + " oldAssertion=" + (observed && managedUnchanged && completedCalls == boundary ? "PASS" : "FAIL")
                        + " continuedCalls=" + continued + " managedUnchanged=" + managedUnchanged
                        + " unpublished=" + unpublished + " replayed=" + replayed + " reason=" + limitation);
                    return;
                }
                Check(observed, "Retirement callback was not reached.");
                Check(Managed(p) == after && CompletionNative.Calls.Count == boundary,
                    "A retired lease continued native work or published managed state.");
                Check(p.persists == 0, "A retired completion persisted a playable state.");
            };
            if (limitation == null) Case("completion-retire-" + name, run);
            else
            {
                observationsRun++;
                try { run(); }
                catch (Exception error)
                {
                    observationFailures++;
                    Console.WriteLine("ERROR observation-completion-retire-" + name + " " + error);
                }
            }
        }

        private static void DamageProtectionCase(string mode, bool resume, string protection)
        {
            Case("completion-damage-order-" + mode + "-" + (resume ? "checkpoint" : "journal") + "-" + protection, delegate {
                EtgMultiplayerPlugin plugin = Scene(mode, resume);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (protection == "saved") plugin.coopSavedPreventDamage = true;
                if (protection == "god") plugin.DebugModeEnabled = plugin.DebugGodModeSelected = true;
                if (protection == "unowned-saved" || protection == "unowned-clear")
                {
                    plugin.coopProtectedPlayer = null; plugin.coopProtectedPlayerId = 0;
                    plugin.recoverySavedPreventDamage = protection == "unowned-saved";
                }
                bool expectedFinal = protection == "saved" || protection == "god" || protection == "unowned-saved";
                Check(player.IsGhost && player.healthHaver.PreventAllDamage,
                    "Test must enter real ghost restoration under recovery protection.");
                byte[] packet = Ack(plugin, mode);
                string before = Managed(plugin);
                bool earlyRelease = false, leaked = false, ghostEntry = false, ghostRestored = false;
                int finalWrites = 0, callbacks = 0;
                Action<string, bool> inspect = delegate(string point, bool after) {
                    callbacks++;
                    leaked |= Managed(plugin) != before;
                    bool finalWrite = point == "damage-protection" && !player.inputs.Contains(RecoveryInput);
                    if (finalWrite)
                    {
                        if (after) finalWrites++;
                        earlyRelease |= player.healthHaver.PreventAllDamage != (after ? expectedFinal : true);
                    }
                    else earlyRelease |= !player.healthHaver.PreventAllDamage;
                    if (point == "ghost-restore-entry") ghostEntry |= player.IsGhost;
                    if (point == "input-state" && after && !player.IsGhost) ghostRestored = true;
                };
                CompletionNative.Before = delegate(string point) { inspect(point, false); };
                CompletionNative.After = delegate(string point) { inspect(point, true); };
                Deliver(plugin, packet);
                CompletionNative.Before = CompletionNative.After = null;
                Completed(plugin);
                Check(ghostEntry && ghostRestored && callbacks > 0 && finalWrites == 1,
                    "Ghost entry/exit or unique final protection write was not reached.");
                Check(!earlyRelease && !leaked, "Protection released before the final write or managed state published inside native work.");
                Check(!player.IsGhost && !plugin.localDowned && player.healthHaver.PreventAllDamage == expectedFinal
                    && !player.inputs.Contains(RecoveryInput), "Final saved/debug protection or ghost release differs.");
                string done = Managed(plugin); int calls = CompletionNative.Calls.Count;
                Deliver(plugin, packet);
                Check(done == Managed(plugin) && calls == CompletionNative.Calls.Count,
                    "Duplicate acknowledgement replayed successful protection restoration.");
            });
        }

        private static void DamageProtectionFailure(string point, bool after, bool resume)
        {
            Case("completion-damage-failure-" + point + "-" + (after ? "after" : "before")
                + "-" + (resume ? "checkpoint" : "journal"), delegate {
                EtgMultiplayerPlugin plugin = Scene("revive", resume);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                byte[] packet = Ack(plugin, "revive"); string before = Managed(plugin);
                bool reached = false, protectedAtFault = false;
                Action<string> inject = delegate(string current) {
                    bool target = point == "final-protection"
                        ? current == "damage-protection" && !player.inputs.Contains(RecoveryInput) : current == point;
                    if (!target || reached) return;
                    reached = true; protectedAtFault = player.healthHaver.PreventAllDamage;
                    CompletionNative.Before = CompletionNative.After = null;
                    throw new InvalidOperationException("damage-order-injected-" + point);
                };
                if (after) CompletionNative.After = inject;
                else CompletionNative.Before = inject;
                Deliver(plugin, packet);
                CompletionNative.Before = CompletionNative.After = null;
                Check(reached && plugin.error.Contains("damage-order-injected-" + point), "Requested failure boundary was not reached.");
                Check(protectedAtFault == !(point == "final-protection" && after),
                    "Protection had the wrong value at the injected boundary.");
                Check(Managed(plugin) == before && plugin.persists == 0 && CompletionFailed(plugin)
                    && player.healthHaver.PreventAllDamage, "Failure published state or lost protection/quarantine.");
                if (point != "final-protection" || after)
                    Check(player.inputs.Contains(RecoveryInput), "Current failed lease did not retain recovery input.");
                else Check(!player.inputs.Contains(RecoveryInput)
                    && plugin.error.Contains("recovery protection: Recovery native state changed during completion."),
                    "Synthetic before-field-write failure did not preserve the known lease-mismatch boundary.");
                int calls = CompletionNative.Calls.Count;
                Deliver(plugin, packet);
                Check(Managed(plugin) == before && calls == CompletionNative.Calls.Count,
                    "Failed native player was replayed by the duplicate acknowledgement.");
                plugin.ResetClientHostContinuation();
                if (resume)
                {
                    plugin.clientHostResumeRequired = plugin.clientHostResumeApplied = plugin.clientHostResumePrepared = true;
                    plugin.clientHostCheckpoint = new HostCheckpoint();
                    plugin.clientHostCheckpoint.players.Add(plugin.mySlot, new CheckpointPlayer());
                    plugin.clientHostTransfer = Guid.NewGuid();
                }
                byte[] retry = Ack(plugin, "revive");
                string retryBefore = Managed(plugin);
                Deliver(plugin, retry);
                Check(calls == CompletionNative.Calls.Count && Managed(plugin) == retryBefore
                    && plugin.persists == 0 && CompletionFailed(plugin),
                    "A new handshake replayed the failed native player.");
            });
        }

        private static object Different(FieldInfo field, object value)
        {
            if (field.FieldType == typeof(uint)) return (uint)value + 1;
            if (field.FieldType == typeof(int)) return (int)value + 1;
            if (field.FieldType == typeof(byte)) return (byte)((byte)value + 1);
            if (field.FieldType == typeof(float)) return (float)value + 1f;
            if (field.FieldType == typeof(double)) return (double)value + 1d;
            if (field.FieldType == typeof(bool)) return !(bool)value;
            if (field.FieldType == typeof(Guid)) return Guid.NewGuid();
            if (field.FieldType == typeof(string)) return (string)value + "-changed";
            if (field.FieldType == typeof(Vector2)) return new Vector2(7f, 8f);
            if (field.FieldType.IsEnum) return Enum.ToObject(field.FieldType, Convert.ToInt32(value) + 1);
            throw new Exception("Missing field mutation for " + field.Name);
        }

        public static int RunRecoveryCompletionCases()
        {
#if !CLONE_RECOVERY
            RunSpecialRevivalRecoveryCases();
#endif
            foreach (bool resume in new[] { false, true })
            {
                foreach (string mode in new[] { "revive", "robot", "already-alive", "armor-only" })
                    DamageProtectionCase(mode, resume, "normal");
                foreach (string protection in new[] { "saved", "god", "unowned-saved", "unowned-clear" })
                    DamageProtectionCase("revive", resume, protection);
                DamageProtectionFailure("ghost-restore-entry", false, resume);
                DamageProtectionFailure("ghost-restore-entry", true, resume);
                DamageProtectionFailure("input-state", true, resume);
                DamageProtectionFailure("invulnerability", true, resume);
                DamageProtectionFailure("clear:etgm-reconnect", true, resume);
                DamageProtectionFailure("final-protection", false, resume);
                DamageProtectionFailure("final-protection", true, resume);
            }
            foreach (bool resume in new[] { false, true })
            {
                bool checkpoint = resume;
                Case("completion-client-empty-run-id-" + (checkpoint ? "checkpoint" : "journal"), delegate {
                    EtgMultiplayerPlugin p = Scene("alive", checkpoint);
                    p.runId = Guid.Empty;
                    Deliver(p, Ack(p, "alive")); Completed(p);
                    Check(!GameManager.Instance.PrimaryPlayer.inputs.Contains(RecoveryInput),
                        "Client recovery kept the input lock without a host-local run ID.");
                });
            }
            foreach (string mode in new[] { "alive", "down", "revive", "robot", "already-alive", "armor-only" })
            {
                string route = mode;
                foreach (bool resume in new[] { false, true })
                {
                    bool checkpoint = resume;
                    Case("completion-current-" + route + "-" + (checkpoint ? "checkpoint" : "journal"), delegate {
                        EtgMultiplayerPlugin p = Scene(route, checkpoint); PlayerController player = GameManager.Instance.PrimaryPlayer;
                        PlayerVitals alias = p.localVitals; byte[] ack = Ack(p, route); Deliver(p, ack); Completed(p);
                        Check(ReferenceEquals(alias, p.localVitals), "Completion discarded existing vitals aliases.");
                        Check(!player.inputs.Contains(RecoveryInput), "Recovery input lock was retained.");
                        Check(p.localDowned == (route == "down"), "Native life reconciliation chose the wrong state.");
                        if (route == "down")
                        {
                            Check(player.healthHaver.IsDead && player.healthHaver.PreventAllDamage
                                && player.IsGhost && player.specRigidbody.collide && !player.gunVisible && !player.handsVisible
                                && !player.knockbackDoer.immobile && !player.inputs.Contains(CoopDownInput)
                                && p.localGhostSpeed == 12f && player.CurrentGun == null && player.inventory.CurrentGun != null,
                                "Downed presentation or protection was incomplete.");
                        }
                        else if (route != "alive")
                        {
                            Check(!player.healthHaver.IsDead && !player.healthHaver.PreventAllDamage
                                && !player.IsGhost
                                && player.specRigidbody.collide && player.gunVisible && player.handsVisible
                                && !player.knockbackDoer.immobile && player.input == PlayerInputState.AllInput
                                && !player.inputs.Contains(CoopDownInput) && !player.inputs.Contains(CoopResultsInput)
                                && player.sprite.tint.Equals(p.coopSavedColor), "Revival presentation or input was incomplete.");
                        }
                        if (route == "armor-only")
                            Check(player.healthHaver.health == 0f && player.healthHaver.armor == 1f,
                                "Armor-only recovery changed the authoritative native vitals.");
                        string done = Managed(p); int calls = CompletionNative.Calls.Count;
                        Deliver(p, ack);
                        Check(Managed(p) == done && CompletionNative.Calls.Count == calls, "A duplicate completion replayed.");
                    });
                }
            }
            Case("completion-staged-until-native-end", delegate {
                EtgMultiplayerPlugin p = Scene("down", false); byte[] ack = Ack(p, "down");
                string before = Managed(p); bool leaked = false; int callbacks = 0;
                CompletionNative.After = delegate(string point) { callbacks++; leaked |= Managed(p) != before; };
                Deliver(p, ack); CompletionNative.After = null;
                Check(callbacks >= 10 && !leaked, "Native callbacks observed partially published recovery state.");
                Completed(p);
            });
            Case("completion-reentry", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive");
                bool observed = false, nestedPublished = false; int nestedCalls = -1, nestedSends = -1;
                CompletionNative.After = delegate(string point) {
                    CompletionNative.After = null; observed = true;
                    int calls = CompletionNative.Calls.Count, sends = p.sends;
                    Deliver(p, ack); p.TickClientRecovery(0.1f); p.TickClientHostContinuation(0.1f);
                    p.SendClientRecoveryHandshake();
                    nestedPublished = p.persists != 0 || !p.clientRecoveryRequired;
                    nestedCalls = CompletionNative.Calls.Count - calls; nestedSends = p.sends - sends;
                };
                Deliver(p, ack);
                Check(observed && !nestedPublished && nestedCalls == 0 && nestedSends == 0,
                    "A native callback reentered recovery or sent another request.");
                Completed(p);
            });
            Case("completion-frozen-packet", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive");
                CompletionNative.After = delegate(string point) { CompletionNative.After = null; Array.Clear(ack, 0, ack.Length); };
                Deliver(p, ack); Completed(p);
                Check(p.localVitals.deaths == 3 && p.localVitals.damageTaken == 9d, "Callback changed the staged payload.");
            });
            Case("completion-future-journal-receipt", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); PlayerController player = GameManager.Instance.PrimaryPlayer;
                Deliver(p, Ack(p, "alive")); Completed(p);
                Prepare(p, "alive", false); p.persists = 0;
                Deliver(p, Ack(p, "alive")); Completed(p);
                Check(ReferenceEquals(player, GameManager.Instance.PrimaryPlayer), "Fixture replaced the native owner.");
            });
            Case("completion-absent-core", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive");
                Array.Clear(ack, RecoveryHandshakeVitalsOffset, VitalsCoreSize);
                Deliver(p, ack); Completed(p);
                Check(p.localVitals.sequence == 6 && !CompletionNative.Calls.Contains("health"),
                    "Absent vitals changed native health or failed to advance the local sequence.");
            });
            foreach (string fault in new[] { "malformed-core", "wrong-core-slot", "drop-zero", "drop-negative" })
            {
                string bad = fault;
                Case("completion-reject-" + bad, delegate {
                    EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive"), valid = (byte[])ack.Clone();
                    if (bad == "malformed-core") Array.Clear(ack, RecoveryHandshakeVitalsOffset + 4, 4);
                    else if (bad == "wrong-core-slot") ack[RecoveryHandshakeVitalsOffset] = 2;
                    else Array.Copy(BitConverter.GetBytes(bad == "drop-zero" ? 0 : -1), 0, ack, 36, 4);
                    string before = Managed(p); Deliver(p, ack);
                    Check(Managed(p) == before && CompletionNative.Calls.Count == 0, "Malformed completion caused effects.");
                    Deliver(p, valid); Completed(p);
                });
            }
            foreach (bool absent in new[] { false, true })
            {
                bool noCore = absent;
                Case("completion-sequence-wrap-" + (noCore ? "absent" : "newer"), delegate {
                    EtgMultiplayerPlugin p = Scene("alive", false); p.localVitals.sequence = uint.MaxValue;
                    byte[] ack = Ack(p, "alive");
                    if (noCore) Array.Clear(ack, RecoveryHandshakeVitalsOffset, VitalsCoreSize);
                    else Array.Copy(BitConverter.GetBytes(1u), 0, ack, RecoveryHandshakeVitalsOffset + 4, 4);
                    Deliver(p, ack); Completed(p);
                    Check(p.localVitals.sequence == (noCore ? 1u : 2u), "Serial wrap produced a stale or zero sequence.");
                });
            }
            string[] downPoints = { "health", "armor", "clear:etgm-down", "roll-stop", "gun-stop", "gun-render",
                "hand-render", "damage-protection", "velocity", "collisions", "immobile",
                "flat-color", "shader-flag", "shadow", "animation-stop", "input-state", "clear:etgm-reconnect" };
            string[] revivePoints = { "health", "armor", "vulnerability", "damage-protection", "clear:etgm-down",
                "clear:etgm-results", "gun-render", "hand-render", "collisions", "velocity", "body-reinitialize",
                "immobile", "color", "animation-stop", "input-state", "invulnerability", "clear:etgm-reconnect" };
            foreach (string point in downPoints) { FaultCase("down", point, false); FaultCase("down", point, true); }
            foreach (string point in revivePoints) { FaultCase("revive", point, false); FaultCase("revive", point, true); }
            foreach (string point in downPoints)
            {
                string limitation = point == "collisions" ? "native-field-has-no-callback"
                    : point == "flat-color" || point == "shader-flag" ? "material-group-validates-at-end"
                    : point == "animation-stop" ? "native-stop-state-then-input-group" : null;
                Retire("boundary-down-" + point, p => p.sessionEpoch++, "down", point, false, limitation);
            }
            foreach (string point in revivePoints)
                Retire("boundary-revive-" + point, p => p.sessionEpoch++, "revive", point, false,
                    point == "hand-render" ? "ghostliness-shadow-input-group-validates-at-end" : null);
            Retire("player-after-input-release", p => GameManager.Instance.PrimaryPlayer = new PlayerController(),
                "alive", "clear:etgm-reconnect");
            Retire("health-after-input-release", p => GameManager.Instance.PrimaryPlayer.healthHaver = new HealthHaver(),
                "alive", "clear:etgm-reconnect");
            Retire("owner-after-input-release", p => p.recoveryProtectedPlayer = new PlayerController(),
                "alive", "clear:etgm-reconnect");
            Retire("floor-after-input-release", p => p.myFloor++, "alive", "clear:etgm-reconnect");
            Case("completion-failure-protection-reentry", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive");
                string before = Managed(p); bool observed = false; int nestedCalls = -1, nestedSends = -1;
                CompletionNative.fail = "clear:etgm-reconnect"; CompletionNative.failAfter = true;
                CompletionNative.After = delegate(string point) {
                    if (point != "set:etgm-reconnect") return;
                    CompletionNative.After = null; observed = true;
                    int calls = CompletionNative.Calls.Count, sends = p.sends;
                    Deliver(p, ack); p.TickClientRecovery(0.1f); p.TickClientHostContinuation(0.1f);
                    p.SendClientRecoveryHandshake();
                    nestedCalls = CompletionNative.Calls.Count - calls; nestedSends = p.sends - sends;
                };
                Deliver(p, ack); CompletionNative.After = null; CompletionNative.fail = null;
                Check(observed && nestedCalls == 0 && nestedSends == 0 && Managed(p) == before,
                    "Failure protection was absent or its callback reentered recovery.");
                Check(GameManager.Instance.PrimaryPlayer.inputs.Contains(RecoveryInput)
                    && GameManager.Instance.PrimaryPlayer.healthHaver.PreventAllDamage && p.persists == 0,
                    "Failure protection published or released a failed completion.");
            });
            Case("completion-failure-protection-retired-during-input", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive");
                bool observed = false; string retired = null; int boundary = -1;
                CompletionNative.fail = "clear:etgm-reconnect"; CompletionNative.failAfter = true;
                CompletionNative.After = delegate(string point) {
                    if (point != "set:etgm-reconnect") return;
                    CompletionNative.After = null; observed = true; p.myFloor++;
                    retired = Managed(p); boundary = CompletionNative.Calls.Count;
                };
                Deliver(p, ack); CompletionNative.After = null; CompletionNative.fail = null;
                Check(observed && Managed(p) == retired && CompletionNative.Calls.Count == boundary,
                    "Failure protection continued after its input callback retired the lease.");
                Check(CompletionFailed(p) && p.persists == 0,
                    "Retired failure protection lost its quarantine or persisted completion.");
            });
            Case("completion-failure-protection-failed", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); byte[] ack = Ack(p, "alive");
                string before = Managed(p); bool observed = false;
                CompletionNative.fail = "clear:etgm-reconnect"; CompletionNative.failAfter = true;
                CompletionNative.After = delegate(string point) {
                    if (point != "set:etgm-reconnect") return;
                    CompletionNative.After = null; observed = true;
                    throw new InvalidOperationException("protection-after-input");
                };
                Deliver(p, ack); CompletionNative.After = null; CompletionNative.fail = null;
                Check(observed && Managed(p) == before && CompletionFailed(p) && p.persists == 0
                    && p.error.Contains("native-after-clear:etgm-reconnect")
                    && p.error.Contains("recovery protection: protection-after-input"),
                    "A secondary protection failure hid the original error or lost quarantine.");
                int calls = CompletionNative.Calls.Count;
                Deliver(p, ack);
                Check(CompletionNative.Calls.Count == calls && Managed(p) == before,
                    "A secondary protection failure allowed native replay.");
            });
            Retire("ticket", p => p.clientRecoveryHandshake = new ClientRecoveryHandshake());
            Retire("nonce", p => p.clientRecoveryHandshake.nonce = Guid.NewGuid());
            Retire("checkpoint", p => p.clientHostCheckpoint = new HostCheckpoint(), "alive", "health", true);
            Retire("checkpoint-id", p => p.clientHostCheckpoint.id = Guid.NewGuid(), "alive", "health", true);
            Retire("checkpoint-epoch", p => p.clientHostCheckpoint.epoch++, "alive", "health", true);
            Retire("checkpoint-layout", p => p.clientHostCheckpoint.layout++, "alive", "health", true);
            Retire("checkpoint-transfer", p => p.clientHostTransfer = Guid.NewGuid(), "alive", "health", true);
            Retire("checkpoint-prepared", p => p.clientHostResumePrepared = false, "alive", "health", true);
            Retire("instance", p => Instance = new EtgMultiplayerPlugin());
            Retire("player", p => GameManager.Instance.PrimaryPlayer = new PlayerController());
            Retire("player-destroyed", p => GameManager.Instance.PrimaryPlayer.destroyed = true);
            Retire("health", p => GameManager.Instance.PrimaryPlayer.healthHaver = new HealthHaver());
            Retire("health-destroyed", p => GameManager.Instance.PrimaryPlayer.healthHaver.destroyed = true);
            Retire("inventory", p => GameManager.Instance.PrimaryPlayer.inventory = new PlayerInventory());
            Retire("consumables", p => GameManager.Instance.PrimaryPlayer.carriedConsumables = new PlayerConsumables());
            Retire("manager", p => GameManager.Instance = new GameManager {
                PrimaryPlayer = GameManager.Instance.PrimaryPlayer, Dungeon = GameManager.Instance.Dungeon });
            Retire("dungeon", p => GameManager.Instance.Dungeon = new Dungeon { data = GameManager.Instance.Dungeon.data });
            Retire("data", p => GameManager.Instance.Dungeon.data = new object());
            Retire("descriptor", p => p.currentFloorDescriptor = new FloorDescriptor());
            Retire("loading", p => GameManager.Instance.IsLoadingLevel = true);
            Retire("wire", p => p.wireSessionId = Guid.NewGuid());
            Retire("run", p => p.runId = Guid.NewGuid());
            Retire("epoch", p => p.sessionEpoch++);
            Retire("binding", p => p.localOriginBinding++);
            Retire("floor", p => p.myFloor++);
            Retire("transport-generation", p => p.peers[p.manualPeer].connectionGeneration++);
            Retire("identity-generation", p => p.remotePlayers[0].connectionGeneration++);
            Retire("identity-binding", p => p.remotePlayers[0].originBinding++);
            Retire("admission", p => p.admitted = false);
            Retire("journal", p => p.pendingClientJournal = new ClientRecoveryJournal());
            Retire("receipt", p => p.clientJournalRestores[GameManager.Instance.PrimaryPlayer] =
                new ClientJournalRestore { journal = p.pendingClientJournal });
            Retire("preparation", p => p.clientInventoryPreparation = new ClientInventoryPreparation());
            Retire("preparation-flag", p => p.clientRecoveryInventoryPrepared = false);
            Retire("recovery-owner", p => p.recoveryProtectedPlayer = new PlayerController());
            Retire("recovery-damage", p => p.recoverySavedPreventDamage = true);
            Retire("coop-owner", p => p.coopProtectedPlayer = new PlayerController());
            Retire("coop-id", p => p.coopProtectedPlayerId++);
            Retire("coop-damage", p => p.coopSavedPreventDamage = true);
            Retire("coop-collisions", p => p.coopSavedCollisions = false);
            Retire("coop-color", p => p.coopSavedColor = new Color());
            Retire("downed", p => p.localDowned = true);
            Retire("phase", p => p.localLifePhase++);
            Retire("recovery-start", p => p.localRecoveryStart++);
            Retire("send-timer", p => p.vitalsSendTimer++);
            Retire("debug", p => p.DebugModeEnabled = true);
            Retire("god-mode", p => p.DebugGodModeSelected = true);
            Retire("god-member", p => p.godModePlayers.Add(GameManager.Instance.PrimaryPlayer));
            Retire("suppress-animation", p => p.suppressWipeDeathAnimation = true);
            Retire("settlement-pending", p => p.settlementPending = true);
            Retire("settlement-final", p => p.settlementFinalized = true);
            Retire("hit", p => p.nextHitSequence++);
            Retire("drop", p => p.nextDropId++);
            Retire("rescue", p => p.localRescueSequence++);
            Retire("shot", p => p.nextPlayerShotId++);
            Retire("mesh", p => p.nextPlayerMeshId++);
            Retire("completed-epoch", p => p.clientRecoveryCompletedEpoch++);
            Retire("host-completed-epoch", p => p.clientHostResumeCompletedEpoch++);
            Retire("vitals-owner", p => p.localVitals = CopyRecoveryVitals(p.localVitals));
            Retire("life-owner", p => {
                CoopLife copy = new CoopLife();
                foreach (FieldInfo field in typeof(CoopLife).GetFields(BindingFlags.Instance | BindingFlags.Public))
                    field.SetValue(copy, field.GetValue(p.coopLives[p.mySlot]));
                p.coopLives[p.mySlot] = copy;
            });
            Retire("native-health", p => GameManager.Instance.PrimaryPlayer.healthHaver.health++);
            Retire("native-armor", p => GameManager.Instance.PrimaryPlayer.healthHaver.armor++);
            Retire("native-maximum", p => GameManager.Instance.PrimaryPlayer.healthHaver.maximum++);
            Retire("native-damage", p => GameManager.Instance.PrimaryPlayer.healthHaver.preventDamage = false);
            Retire("native-deaths", p => GameManager.Instance.PrimaryPlayer.DeathsThisRun++);
            Retire("native-force-zero", p => GameManager.Instance.PrimaryPlayer.ForceZeroHealthState = true);
            foreach (string member in new[] { "specRigidbody",
                "knockbackDoer", "sprite", "spriteAnimator", "primaryHand", "secondaryHand" })
            {
                string fieldName = member;
                Retire("native-" + fieldName, p => {
                    FieldInfo field = typeof(PlayerController).GetField(fieldName);
                    field.SetValue(GameManager.Instance.PrimaryPlayer, Activator.CreateInstance(field.FieldType));
                });
                Retire("destroyed-" + fieldName, p =>
                    ((UnityEngine.Object)typeof(PlayerController).GetField(fieldName).GetValue(GameManager.Instance.PrimaryPlayer)).destroyed = true);
            }
            foreach (string member in new[] { "CurrentGun", "CurrentSecondaryGun" })
            {
                string fieldName = member;
                Retire("native-" + fieldName, p => typeof(PlayerInventory).GetField(fieldName)
                    .SetValue(GameManager.Instance.PrimaryPlayer.inventory, new Gun()));
                Retire("destroyed-" + fieldName, p => ((Gun)typeof(PlayerInventory).GetField(fieldName)
                    .GetValue(GameManager.Instance.PrimaryPlayer.inventory)).destroyed = true);
            }
            foreach (FieldInfo field in typeof(PlayerVitals).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                FieldInfo member = field;
                Retire("vitals-" + member.Name, p => member.SetValue(p.localVitals, Different(member, member.GetValue(p.localVitals))));
            }
            foreach (FieldInfo field in typeof(CoopLife).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                FieldInfo member = field;
                Retire("life-" + member.Name, p => {
                    CoopLife life = p.coopLives[p.mySlot]; member.SetValue(life, Different(member, member.GetValue(life)));
                });
            }
            Case("completion-capacity-and-destroyed-owner", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); PlayerController first = GameManager.Instance.PrimaryPlayer;
                CompletionNative.fail = "health";
                for (int i = 0; i < 8; i++)
                {
                    if (i != 0) { GameManager.Instance.PrimaryPlayer = new PlayerController(); Prepare(p, "alive", false); }
                    Deliver(p, Ack(p, "alive"));
                }
                Check(CompletionNative.Calls.Count == 8, "Exact-player failure attempts were not reserved once.");
                GameManager.Instance.PrimaryPlayer = new PlayerController(); Prepare(p, "alive", false);
                byte[] ninth = Ack(p, "alive"); CompletionNative.fail = null; Deliver(p, ninth);
                Check(CompletionNative.Calls.Count == 8 && p.persists == 0, "Capacity overflow entered native work.");
                first.destroyed = true; Deliver(p, ninth); Completed(p);
            });
            foreach (bool god in new[] { false, true })
            {
                bool enabled = god;
                Case("completion-protection-" + (enabled ? "god" : "saved"), delegate {
                    EtgMultiplayerPlugin p = Scene("alive", false);
                    p.DebugModeEnabled = p.DebugGodModeSelected = enabled;
                    p.recoverySavedPreventDamage = !enabled;
                    Deliver(p, Ack(p, "alive")); Completed(p);
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    Check(player.healthHaver.PreventAllDamage && p.godModePlayers.Contains(player) == enabled,
                        "Completion discarded existing damage protection.");
                });
            }
            Case("ordinary-down-and-revive", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); PlayerController player = GameManager.Instance.PrimaryPlayer;
                p.ReleaseRecoveryProtection();
                player.healthHaver.health = 0; player.healthHaver.preventDamage = false; player.inputs.Clear();
                p.IsClient = false; p.ApplyLocalDowning(player, true);
                Check(p.localDowned && p.localVitals.deaths == 3 && player.DeathsThisRun == 3
                    && p.observations == 1 && player.IsGhost && player.specRigidbody.collide && !player.gunVisible,
                    "Ordinary downing changed behavior.");
                p.RestoreCoopPlayer(true);
                Check(!p.localDowned && p.coopProtectedPlayer == null && player.healthHaver.health == 1
                    && !player.healthHaver.PreventAllDamage && player.specRigidbody.collide && player.gunVisible
                    && player.handsVisible && player.healthHaver.invulnerability == 2f,
                    "Ordinary revival changed behavior.");
            });
            Case("ordinary-replacement-does-not-inherit-snapshot", delegate {
                EtgMultiplayerPlugin p = Scene("alive", false); PlayerController old = GameManager.Instance.PrimaryPlayer;
                old.healthHaver.health = 0; p.ApplyLocalDowning(old, false); p.coopProtectedPlayer = null;
                PlayerController replacement = new PlayerController();
                replacement.healthHaver.preventDamage = true; replacement.specRigidbody.collide = false;
                replacement.sprite.tint = new Color(0.8f, 0.2f, 0.1f, 1f);
                GameManager.Instance.PrimaryPlayer = replacement; p.RestoreCoopPlayer(true);
                Check(!p.localDowned && replacement.healthHaver.PreventAllDamage && !replacement.specRigidbody.collide
                    && replacement.sprite.tint.Equals(new Color(0.8f, 0.2f, 0.1f, 1f)),
                    "Replacement inherited another player's snapshot.");
            });
            Console.WriteLine("RECOVERY-COMPLETION checks=" + checks + " failures=" + failures
                + " native=fixture unity=0 journal=receipt-boundary lifecycle=product persistence=boundary");
            Console.WriteLine("RECOVERY-OBSERVATIONS count=" + observationsRun + " failures=" + observationFailures
                + " classification=known-synthetic-limitations-not-passes");
            return failures == 0 && observationFailures == 0 ? 0 : 1;
        }
    }
}
public static class RecoveryCompletionMain
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunRecoveryCompletionCases(); }
}
