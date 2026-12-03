using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return value * (1f / scale); }
        public static Vector2 Lerp(Vector2 first, Vector2 second, float amount) { return first + (second - first) * amount; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static bool operator ==(Vector3 left, Vector3 right) { return (left - right).sqrMagnitude < 0.00000001f; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector3 && this == (Vector3)value; }
        public override int GetHashCode() { return x.GetHashCode(); }
        public static Vector3 ClampMagnitude(Vector3 value, float maximum) { return value.magnitude > maximum ? value * (maximum / value.magnitude) : value; }
    }
    public class Transform
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public Vector3 position;
        public Vector3 eulerAngles;
        public int GetInstanceID() { return id; }
    }
    public class Component { public Transform transform = new Transform(); }
    public class Camera
    {
        public static Camera main = new Camera();
        public static event Action<Camera> onPreCull;
        public static event Action<Camera> onPostRender;
        public static void Before() { if (onPreCull != null) onPreCull(main); }
        public static void After() { if (onPostRender != null) onPostRender(main); }
    }
    public static class Time { public static float unscaledTime, unscaledDeltaTime = 1f / 60f, timeScale = 1f; public static int frameCount; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Repeat(float value, float length) { return value - (float)Math.Floor(value / length) * length; }
        public static float Pow(float value, float exponent) { return (float)Math.Pow(value, exponent); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float DeltaAngle(float current, float target)
        {
            float delta = (target - current) % 360f;
            if (delta > 180f) delta -= 360f;
            if (delta < -180f) delta += 360f;
            return delta;
        }
    }
}
public static class BraveTime { public static float DeltaTime = 1f / 60f; }
public enum CoreDamageTypes { None }
public enum CollisionLayer { HighObstacle, LowObstacle, EnemyCollider, EnemyHitBox }
public static class CollisionMask { public static int LayerToMask(params CollisionLayer[] layers) { return 0; } }
public class Projectile : Component
{
    public object Owner;
    public bool collidesWithPlayer, enabled, IsBlackBullet, IsReflectedBySword;
    public ProjectileData baseData = new ProjectileData();
    public CoreDamageTypes damageTypes;
    public ProjectileTrailRendererController TrailRendererController;
    public tk2dSprite sprite;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public void UpdateCollisionMask() { }
}
public class ProjectileData { public float damage, speed; }
public class tk2dBaseSprite : Component { }
public class tk2dSprite : tk2dBaseSprite { public int spriteId; public Vector3 scale; public bool FlipX, FlipY; }
public class CustomTrailRenderer { public float lifeTime; public bool emit; }
public class ProjectileTrailRendererController { internal bool isStopping; public CustomTrailRenderer customTrailRenderer; }
public class SpeculativeRigidbody
{
    public bool CollideWithTileMap;
    public Vector2 Velocity;
    public int Reinitializations;
    public void AddCollisionLayerIgnoreOverride(int mask) { }
    public void Reinitialize() { Reinitializations++; }
}
namespace EtgMultiplayer
{
    internal class ProjectileReflectionReplicaState { }
    internal struct ProjectileReflectionObservation { }
    internal class ProjectileReflectionAgunimState { }
    internal class ProjectileReflectionLeaseLookup { }
    internal class ProjectileReflectionMessageDelivery { }
    internal static class AllocA1Pilot
    {
        public const int PlayerShotWireBit = 16;
        public static bool Legacy(int bit) { return false; }
    }
    internal static class BirthCommitSample { public static void Plan(bool seeded, float presentation, float newest) { } }
    internal static class BirthGroupTraceRow { public const byte StageCommit = 1, StageReceive = 2; }
    internal sealed class BirthGroupLedger
    {
        public enum MemberAction { None, Claim, Candidate }
        public MemberAction NoteMember(uint source, uint id, float arrivedAt) { return MemberAction.None; }
        public void NoteCommitTombstoned(uint key, uint id, float now) { }
        public void NoteCommitted(uint key, uint id, float now) { }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const int MaxPeers = 3;
        private const ushort NoRemoteGun = ushort.MaxValue;
        private const byte RoomChallengeProjectileKind = 4;
        private bool IsClient = true;
        private bool replicaStarveDiag, visualOnlyReplicas;
        private int replicaStarveCoalesced;
        private static void TickRemoteProjectilePresentation(Projectile projectile, float delta) { }
        private static void SourceClockCountMode(byte mode) { }
        private static void SourceClockTraceRecord(int channel, int slot, uint id, uint source, float arrived, float display, byte mode, byte flags) { }
        private int mySlot = 1;
        private SourceOffsetEstimator projectileSourceOffset;
        private readonly SourceOffsetEstimator[] playerShotSourceOffset = new SourceOffsetEstimator[MaxPeers + 1];
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, float> lateCreateProjectileIds = new Dictionary<uint, float>();
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly HashSet<ulong> loggedEndedLatchIds = new HashSet<ulong>();
        private int sourceClockAnomalies, sourceClockNetGaps, sourceClockSourceStalls, sourceClockRelocations;
        private int projectileSnapshotShapeRejected, projectileSnapshotsReceived, projectileTombstoneSkips, projectileLateCreateAttempted;
        private int shotHeaderRejected, shotFrameRejected, playerShotSnapshotsReceived, shotEndedLatchDrops;
        private int shotStaleSequenceDrops, shotDescriptionDrops, shotCapacityDrops, casingCalls;
        private long playerShotModelExtrapFrames, playerShotModelHoldFrames, playerShotModelDemotions, playerShotModelBounceReanchors;
        private NetworkProjectile RentClientNetworkProjectile() { return new NetworkProjectile(); }
        private PlayerShot AcquireTeammateShot(PlayerShotOwnerLease lease, int clockCalibration)
        { return new PlayerShot { ownerLease = lease, frame = new NetworkProjectile { clockCalibration = clockCalibration } }; }
        private sealed class PlayerShotOwnerLease { public int slot, floor; public uint binding; }
        private PlayerShotOwnerLease localPlayerShotOwner;
        private uint playerShotSequence;
        private bool PrepareLocalPlayerShotOwner() { return localPlayerShotOwner != null; }
        private static void LogBoth(string text) { }
        private sealed class PlayerShotProductionContext { public object player; }
        private sealed class PlayerShotProductionTarget { public float nextFrameAt; }
        private sealed class PlayerShotProductionEntry
        {
            public uint id, sampleMillis;
            public PlayerShot local;
            public PlayerShotOwnerLease owner;
            public PlayerShotProductionContext context;
            public bool ended;
            public bool modelLinear, modelCorrectionVisual, modelCorrectionAngle, modelCorrectionPosition;
            public bool modelAllowsBounceReanchor;
            public int modelBounceReanchorCount, modelWarmupsLeft;
            public float modelLastReanchorAt;
            public float modelAnchorVx, modelAnchorVy;
            public PlayerShotSendDecision sendDecision;
            public float replayUntil;
            public byte[] header, endHeader, record;
            public readonly List<PlayerShotProductionTarget> targets = new List<PlayerShotProductionTarget>();
        }
        private readonly Dictionary<ulong, PlayerShotProductionEntry> playerShotProduction = new Dictionary<ulong, PlayerShotProductionEntry>();
        private readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>();
        private readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
        private static bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry) { return true; }
        private static bool PlayerShotTrackedByWorld(Projectile projectile) { return false; }
        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile) { return projectile.sprite; }
        private sealed class PlayerShot
        {
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
            public ProjectileMotionHistory motion;
            public SourceSampleClock clock;
            public LinearShotModel model;
            public bool modelLinear;
            public bool shell;
            public float height, firstSeen, replayUntil;
            public Color32 color;
        }
        private static class CompatShotShell
        {
            public const byte Kind = 5, ChargedArt = 32;
            public static byte ArtKind(byte kind, ushort template, byte flags) { return kind; }
        }
        private static ushort FromWireGunId(ushort template) { return template; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsTrapOwner(int owner) { return false; }
        private static float SampleArrivalTime() { return Time.unscaledTime; }
        private static bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease) { return lease != null; }
        private bool TryPlayerShotOwner(byte[] packet, out PlayerShotOwnerLease lease) { lease = new PlayerShotOwnerLease(); return true; }
        private void UpdateTeammateShotModel(PlayerShot shot, bool existing, float mappedSource) { }
        private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { }
        private void SpawnRemoteFireCasing(PlayerShot shot) { casingCalls++; }
        private void ShotMakeLog(bool sending, NetworkProjectile state) { }
        private void ShotDropLog(string channel, string detail) { }
        private void HandleBirthGroupSeal(byte[] packet) { }
        private void ProfileEntityRecords(int count) { }
        private void PruneLateCreateProjectiles() { }
        private sealed class PreparedHideState { public bool projectileEnabled; }
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly Dictionary<uint, PreparedHideState> preparedHideStates = new Dictionary<uint, PreparedHideState>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private int birthGroupCommitTombstoned, birthGroupCommitFrames;
        private double birthGroupCommitEnableTotalMs, birthGroupCommitEnableMaxMs;
        private static double BirthGroupNowMs() { return Time.unscaledTime * 1000.0; }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy) { }
        private void RestorePreparedHideColliders(PreparedHideState hide) { }
        private void RestorePreparedHideRenderers(PreparedHideState hide) { }
        private void ReturnPreparedHideState(PreparedHideState hide) { }
        private void ApplyProjectileVisual(NetworkProjectile state) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void StartRemoteProjectilePresentation(Projectile projectile) { }
        private void PerfDangerSpawn(double milliseconds) { }
        private void PerfRemoteProjectileSpawn() { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint key, int first, int second, int third) { }
    }
}
