using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 operator /(Vector2 a, float b) { return a * (1f / b); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { t = Mathf.Clamp(t, 0f, 1f); return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x, a.y, 0); }
    }
    public struct Quaternion
    {
        public Vector3 angles;
        public static Quaternion Euler(float x, float y, float z)
        { return new Quaternion { angles = new Vector3(x, y, z) }; }
    }
    public sealed class Transform
    {
        public Vector3 position, eulerAngles;
        public Quaternion rotation
        {
            get { return Quaternion.Euler(eulerAngles.x, eulerAngles.y, eulerAngles.z); }
            set { eulerAngles = value.angles; }
        }
    }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public static class Object { public static void Destroy(GameObject value) { value.activeInHierarchy = false; } }
    public static class Time
    {
        public static float unscaledTime, unscaledDeltaTime = 1f / 60f, timeScale = 1f;
        public static int frameCount;
    }
    public static class Mathf
    {
        public static float Abs(float a) { return Math.Abs(a); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Clamp(float a, float b, float c) { return Math.Max(b, Math.Min(c, a)); }
        public static int Clamp(int a, int b, int c) { return Math.Max(b, Math.Min(c, a)); }
        public static float Repeat(float a, float b) { return a - (float)Math.Floor(a / b) * b; }
        public static float DeltaAngle(float current, float target) { float num = Repeat(target - current, 360f); if (num > 180f) num -= 360f; return num; }
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
    }
}
public static class BraveTime { public static float DeltaTime = 1f / 60f; }
public enum CoreDamageTypes { None = 0, Poison = 1 }
public sealed class SpeculativeRigidbody
{
    public bool enabled = true;
    public Vector2 Velocity;
    public void Reinitialize() { }
}
public sealed class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[8]; }
public sealed class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public int spriteId;
    public Vector3 scale = new Vector3(1, 1, 1);
    public bool FlipX, FlipY;
}
public sealed class CustomTrailRenderer { public float lifeTime; public bool emit; }
public sealed class ProjectileTrailRendererController
{
    public CustomTrailRenderer customTrailRenderer;
    internal bool isStopping;
    public bool IsStopping { get { return isStopping; } set { isStopping = value; } }
}
public sealed class ProjectileData { public float damage; }
public sealed class Projectile
{
    public GameObject gameObject = new GameObject();
    public Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public ProjectileData baseData = new ProjectileData();
    public ProjectileTrailRendererController TrailRendererController;
    public CoreDamageTypes damageTypes;
    public bool IsBlackBullet, collidesWithPlayer = true, IsReflectedBySword;
    public void UpdateCollisionMask() { }
    public void BecomeBlackBullet() { IsBlackBullet = true; }
    public void ReturnFromBlackBullet() { IsBlackBullet = false; }
}
public sealed class AIActor { }
public static class StaticReferenceManager { public static readonly List<Projectile> AllProjectiles = new List<Projectile>(); }

namespace EtgMultiplayer
{
    internal static class DrawSmoothing
    {
        public static int Calls;
        public static float LastCallTime;
        public static Vector2 LastDrawnAt, LastExact;
        public static void Reset() { Calls = 0; LastCallTime = 0f; LastDrawnAt = Vector2.zero; LastExact = Vector2.zero; }
        public static void Corrected(object c, Vector2 drawnAt, Vector2 exact)
        {
            Calls++;
            LastCallTime = Time.unscaledTime;
            LastDrawnAt = drawnAt;
            LastExact = exact;
        }
        public static void Clear(object c) { }
    }
    internal static class PerfArms { public static bool Candidate(string name) { return false; } }
    internal enum ProjectileReflectionPhase { None, AwaitingApplication }
    internal sealed class ProjectileReflectionAuthority { public ProjectileReflectionPhase Phase; public int Holder; public int CurrentLease; }
    internal sealed class ProjectileReflectionEndpoint { public bool CanSimulate; }
    internal sealed class HostProjectileReflection { public ProjectileReflectionAuthority authority; public ProjectileReflectionEndpoint endpoint; }
    internal sealed class ReflectionTransportRoute { public int Remote; public bool Contains(int lease) { return false; } }
    internal sealed class ReflectionTransportDelivery { public bool Closed; public ReflectionTransportRoute Route; }
    internal sealed class ReflectionTransportPeer { public bool ready; public ReflectionTransportDelivery delivery; }
    internal sealed class ProjectileReflectionReplicaState { }
    internal struct ProjectileReflectionObservation { }
    internal sealed class ProjectileReflectionAgunimState { }
    internal sealed class ProjectileReflectionLeaseLookup { }
    internal sealed class ProjectileReflectionMessageDelivery { }
    internal sealed class EnemyState { public AIActor actor; }
    internal struct BirthGroupTraceRow { public const byte StageReceive = 0; }
    internal static class BirthGroupPolicy
    {
        public static bool IsOff(string value) { return true; }
        public const int SealPacketSize = 16;
    }
    internal sealed class BirthGroupLedger
    {
        public enum MemberAction { None, Claim, Candidate }
        public int HeldInPendingCount { get { return 0; } }
        public MemberAction NoteMember(uint key, uint id, float arrivedAt) { return MemberAction.None; }
        public void NoteReleased(uint key, uint id, float now) { }
        public void NoteCommitTombstoned(uint key, uint id, float now) { }
    }
    internal static class PendingProjectilePolicy
    {
        public const int PendingCapacity = 64;
        public enum Decision { Keep, DropTemplateMissing, DropOverflow }
        public static Decision Decide(bool resolved, float age, int count) { return Decision.Keep; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4554474Du;
        private const byte ProtocolRevision = 135;
        private const byte RoomChallengeProjectileKind = 4;
        private bool hosting;
        private bool IsClient = true;
        private bool birthGroupScanCapture;
        private readonly Dictionary<Projectile, HostProjectileReflection> hostProjectileReflections = new Dictionary<Projectile, HostProjectileReflection>();
        private readonly Dictionary<int, ReflectionTransportPeer> reflectionTransportPeers = new Dictionary<int, ReflectionTransportPeer>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private long sourceClockRelocations, sourceClockAnomalies, sourceClockNetGaps, sourceClockSourceStalls;
        private long projectileTombstoneSkips;
        private float replicaStarveSince, replicaStarveMaxAge;
        private int replicaStarveEvents, replicaStarveFrames, replicaStarveCoalesced, replicaStarveLogs;
        private long pendingProjectileTemplateDrops, pendingProjectileOverflowDrops, pendingProjectileTemplateRetries;
        private long trapBulletIndexMisses;
        private int broadcastCount;
        private byte[] lastBroadcast;

        private bool CanCreateEnemyDummies() { return true; }
        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private uint SourceMillisNow() { return SourceClock.ToMillis(Time.unscaledTime); }
        private void SourceClockDiagLog() { }
        private void SourceClockCountMode(byte mode) { }
        private void LogBoth(string message) { }
        private void LogTrapAuthority() { }
        private void BirthGroupDiagLog() { }
        private bool FlushBirthGroupBatch(bool fallback) { return false; }
        private void TickBirthGroups() { }
        private void HandleBirthGroupSeal(byte[] packet) { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex) { }
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void TickMeduziProjectileVisuals() { }
        private void TickRemoteProjectilePresentation(Projectile projectile, float delta) { }
        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint sourceMillis, float receivedAt, float displayTime, byte mode, byte flags) { }
        private void ApplyProjectileReflectionComponents(NetworkProjectile state) { }
        private void ProfileEntityRecords(int count) { }
        private void CaptureEnemyProjectile(Projectile projectile) { }
        private void RemoveHostProjectile(uint id) { hostProjectiles.Remove(id); }
        private bool HostReflectionCurrent(HostProjectileReflection r) { return false; }
        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer p) { return false; }
        private object ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner) { return new object(); }
        private bool CreateRemoteProjectile(NetworkProjectile state) { return false; }
        private void BroadcastWorldPacket(byte[] packet) { broadcastCount++; lastBroadcast = packet; }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void PerfDangerTerminal(double ms) { }
        private void RememberClientReflectionProjection(Projectile p, uint id) { }
        private void StopRemoteProjectilePresentation(Projectile p, bool tombstone, byte effects) { }
        private void RestoreReusedComponentState(Projectile p) { }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile s, byte effects) { }
        private void AbandonPreparedProjectile(NetworkProjectile s, bool destroy) { }
        private void RecordClientTerminalEffects(NetworkProjectile s, byte effects) { }
        private void PlayClientTerminalEffects(NetworkProjectile s, byte effects) { }
        private void ForgetProjectileReflection(Projectile p) { }
        private void ForgetProjectileReflectionById(uint id) { }
        private void ForgetProjectileReflectionLease(uint id) { }
        private bool RetireEnemyProjectile(Projectile p) { return false; }
        private void ForgetReusedProjectileIdentity(Projectile p, uint id) { }
        private bool TryReturnProjectileToPool(Projectile p) { return false; }
        private void DestroyRemoteProjectile(uint id, bool tombstone) { DestroyRemoteProjectile(id, tombstone, 0); }

        private NetworkProjectile MakeReplica(uint id, float x, float y, float vx, float vy, float angle)
        {
            NetworkProjectile state = new NetworkProjectile
            {
                id = id,
                projectile = new Projectile(),
                position = new Vector3(x, y, -1f),
                velocity = new Vector2(vx, vy),
                scale = Vector2.one,
                angle = angle,
                flags = 2,
                damage = 0.5f,
                lastPacket = Time.unscaledTime,
                clientSmoothVel = new Vector2(vx, vy),
                clientVisualAngle = angle,
                clientVisualAngleInit = true
            };
            state.projectile.transform.position = new Vector3(x, y, -1f);
            state.projectile.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            state.projectile.specRigidbody.Velocity = new Vector2(vx, vy);
            remoteProjectiles[id] = state;
            remoteProjectileIds[state.projectile] = id;
            return state;
        }

        private void ReceivePacket(uint id, uint seq, float x, float y, float vx, float vy, float angle, float now)
        {
            Time.unscaledTime = now;
            byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileSnapshot;
            packet[5] = ProtocolRevision;
            packet[6] = 1;
            packet[7] = 0;
            ProjectileWire.WriteUInt32(packet, 8, seq);
            ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, SourceClock.ToMillis(now));
            int o = ProjectileHeaderSize;
            ProjectileWire.WriteUInt32(packet, o + 0, id);
            packet[o + 6] = 1;
            packet[o + 7] = 2;
            ProjectileWire.WriteSingle(packet, o + 12, x);
            ProjectileWire.WriteSingle(packet, o + 16, y);
            ProjectileWire.WriteSingle(packet, o + 20, vx);
            ProjectileWire.WriteSingle(packet, o + 24, vy);
            ProjectileWire.WriteSingle(packet, o + 28, 0.5f);
            ushort qAngle = (ushort)(Mathf.Repeat(angle, 360f) * 65535f / 360f);
            packet[o + 38] = (byte)(qAngle & 0xFF);
            packet[o + 39] = (byte)((qAngle >> 8) & 0xFF);
            ProjectileWire.WriteSingle(packet, o + 40, 1f);
            ProjectileWire.WriteSingle(packet, o + 44, 1f);
            HandleProjectileSnapshot(packet);
        }

        private void StepClient(float now, float dt, bool quantizePixels)
        {
            Time.unscaledTime = now;
            BraveTime.DeltaTime = dt;
            Time.unscaledDeltaTime = dt;
            Time.frameCount++;
            TickProjectileSync(dt);
            foreach (NetworkProjectile state in remoteProjectiles.Values)
            {
                Projectile p = state.projectile;
                Vector2 delta = p.specRigidbody.Velocity * dt;
                float nx = p.transform.position.x + delta.x;
                float ny = p.transform.position.y + delta.y;
                if (quantizePixels)
                {
                    nx = (float)Math.Round(nx * 16.0) / 16f;
                    ny = (float)Math.Round(ny * 16.0) / 16f;
                }
                p.transform.position = new Vector3(nx, ny, p.transform.position.z);
            }
        }

        private static int checks, failures;
        private static void Require(bool cond, string msg) { if (!cond) throw new InvalidOperationException(msg); }
        private static void Case(string name, Action body)
        {
            checks++;
            try { Time.unscaledTime = 10f; BraveTime.DeltaTime = 1f / 60f; DrawSmoothing.Reset(); body(); Console.WriteLine("PASS " + name); }
            catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
        }

        public static int Main()
        {
            Case("single-sample-extrapolates-without-freeze-or-pullback", delegate {
                // Direct ProjectileMotionHistory.Extrapolate with count == 1
                ProjectileMotionHistory h = new ProjectileMotionHistory();
                h.Add(1.0f, 2.0f, -1f, 10.0f, 1u);
                float ex, ey, ez;
                h.Extrapolate(0.05f, 12.0f, -6.0f, out ex, out ey, out ez);
                Require(Math.Abs(ex - 1.6f) < 0.0001f && Math.Abs(ey - 1.7f) < 0.0001f && ez == -1f,
                    "count==1 Extrapolate did not advance by fallback velocity: got (" + ex + "," + ey + ")");

                // Full client single-packet straight flight (0 freeze after displayTime passes newest, 0 pullback)
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.MakeReplica(1, 0f, 0f, 12f, 0f, 0f);
                p.ReceivePacket(1, 1u, 0f, 0f, 12f, 0f, 0f, 10.00f);
                // Advance displayTime past newest (10.00 + 0.055)
                float prevX = 0f;
                for (int f = 1; f <= 60; f++)
                {
                    float now = 10.00f + f / 60f;
                    p.StepClient(now, 1f / 60f, false);
                    float curX = s.projectile.transform.position.x;
                    Require(curX >= prevX - 0.0001f, "Pullback detected at frame " + f + ": " + prevX + " -> " + curX);
                    prevX = curX;
                }
                float expectedEnd = 12f * (10.00f + 60f / 60f - ProjectileMotionHistory.Delay - 10.00f);
                Require(Math.Abs(prevX - expectedEnd) < 0.05f,
                    "Single-packet straight bullet did not cruise smoothly: got " + prevX + ", expected " + expectedEnd);

                // BirthGroup commit scenario: committed after 60ms delay with count == 1
                EtgMultiplayerPlugin bg = new EtgMultiplayerPlugin();
                NetworkProjectile bgs = bg.MakeReplica(2, 0f, 0f, 10f, 0f, 0f);
                bg.ReceivePacket(2, 1u, 0f, 0f, 10f, 0f, 0f, 10.00f);
                bgs.clock.Align(10.01f); // displayTime > newest (10.00)
                float bx, by, bz;
                bgs.clock.SampleTarget(bgs.motion, RemoteProjectileExtrapolationLimit, bgs.velocity.x, bgs.velocity.y, out bx, out by, out bz);
                Require(Math.Abs(bx - 0.10f) < 0.001f, "BirthGroup commit count==1 sample froze at origin: " + bx);
                bgs.projectile.transform.position = new Vector3(bx, by, bz);
                bgs.projectile.specRigidbody.Velocity = bgs.velocity;
                float bgPrev = bx;
                for (int f = 1; f <= 30; f++)
                {
                    float now = 10.065f + f / 60f;
                    bg.StepClient(now, 1f / 60f, false);
                    float cur = bgs.projectile.transform.position.x;
                    Require(cur >= bgPrev - 0.0001f, "BirthGroup pullback at frame " + f + ": " + bgPrev + " -> " + cur);
                    bgPrev = cur;
                }
                Require(bgPrev > bx + 4.5f, "BirthGroup bullet failed to advance after commit: " + bgPrev);
            });

            Case("straight-bullet-one-packet-saves-66-7-percent", delegate {
                NetworkProjectile s = new NetworkProjectile
                {
                    id = 1,
                    position = new Vector3(0f, 0f, 0f),
                    velocity = new Vector2(10f, 0f),
                    flags = 2,
                    scale = Vector2.one,
                    angle = 0f
                };
                // Birth send (packet #1)
                Require(HostProjectileNeedsSend(s, 10.00f), "Birth packet must send.");
                MarkHostProjectileSent(s, 10.00f);
                int totalSends = 1;
                // 3 seconds at 60 Hz (180 frames)
                for (int f = 1; f <= 180; f++)
                {
                    float now = 10.00f + f / 60f;
                    s.position = new Vector3(10f * (now - 10.00f), 0f, 0f);
                    if (HostProjectileNeedsSend(s, now))
                    {
                        MarkHostProjectileSent(s, now);
                        totalSends++;
                    }
                }
                Require(totalSends == 1, "Expected exactly 1 total packet for 3s straight flight, got " + totalSends);
                double savingPct = (3.0 - totalSends) / 3.0 * 100.0;
                Console.WriteLine("METRIC straight_old_packets=3 straight_new_packets=" + totalSends
                    + " saving_pct=" + savingPct.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            });

            Case("curve-and-accel-drift-018-triggers-immediately-and-30hz-cap", delegate {
                // Accelerating bullet: x = 0.5 * a * t^2, a = 40 u/s^2, v0 = 0
                // Drift exceeds 0.18 when 20 * t^2 > 0.18 => t > 0.0949s (~frame 6 at 60Hz, t=0.100s)
                NetworkProjectile s = new NetworkProjectile
                {
                    id = 2,
                    position = new Vector3(0f, 0f, 0f),
                    velocity = Vector2.zero,
                    flags = 2,
                    scale = Vector2.one
                };
                MarkHostProjectileSent(s, 10.00f);
                int firstDriftFrame = -1;
                float lastSendTime = 10.00f;
                int sends = 0;
                for (int f = 1; f <= 60; f++)
                {
                    float dtFromBirth = f / 60f;
                    float now = 10.00f + dtFromBirth;
                    s.position = new Vector3(20f * dtFromBirth * dtFromBirth, 0f, 0f);
                    if (HostProjectileNeedsSend(s, now))
                    {
                        float gap = now - lastSendTime;
                        Require(gap >= 0.0329f, "30 Hz per-projectile cap violated: gap=" + gap);
                        if (firstDriftFrame < 0) firstDriftFrame = f;
                        MarkHostProjectileSent(s, now);
                        lastSendTime = now;
                        sends++;
                    }
                }
                // At frame 6 (100ms): x = 0.20 > 0.18 -> must fire immediately on frame 6 (NOT wait for 100ms/150ms 20Hz bucket)
                Require(firstDriftFrame == 6, "Expected immediate 0.18f drift trigger on frame 6, got frame " + firstDriftFrame);
                Require(sends <= 30, "30 Hz cap exceeded over 1 second: sends=" + sends);

                // Direct 30 Hz rate-limit test: 1 frame (16.7ms) after send must be blocked even with huge drift
                NetworkProjectile cap = new NetworkProjectile
                {
                    id = 3,
                    position = new Vector3(0f, 0f, 0f),
                    velocity = new Vector2(10f, 0f),
                    flags = 2,
                    scale = Vector2.one
                };
                MarkHostProjectileSent(cap, 10.00f);
                cap.position = new Vector3(5f, 5f, 0f); // huge drift
                Require(!HostProjectileNeedsSend(cap, 10.00f + 1f / 60f), "16.7ms frame must be rate-limited by 30 Hz cap.");
                Require(HostProjectileNeedsSend(cap, 10.00f + 2f / 60f), "33.3ms frame must pass 30 Hz cap and fire immediately.");
            });

            Case("draw-smoothing-aligned-with-55ms-buffer", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.MakeReplica(10, 0f, 0f, 10f, 0f, 0f);
                // Establish steady-state straight cruise through t=10.20 (clientSmoothVel settled at ~10 u/s)
                p.ReceivePacket(10, 1u, 0f, 0f, 10f, 0f, 0f, 10.00f);
                p.ReceivePacket(10, 2u, 0.5f, 0f, 10f, 0f, 0f, 10.05f);
                p.ReceivePacket(10, 3u, 1.0f, 0f, 10f, 0f, 0f, 10.10f);
                p.ReceivePacket(10, 4u, 1.5f, 0f, 10f, 0f, 0f, 10.15f);
                p.ReceivePacket(10, 5u, 2.0f, 0f, 10f, 0f, 0f, 10.20f);
                for (int f = 1; f <= 14; f++) p.StepClient(10.00f + f / 60f, 1f / 60f, false);
                DrawSmoothing.Reset();

                // At t=10.25 (f=15), deliver a sharp lateral jump packet at mappedTime=10.25: (x=2.5, y=0.6)
                // Because displayTime is 10.195 (55ms behind 10.25), on t=10.25 it is STILL interpolating [10.15..10.20] (y=0)!
                p.ReceivePacket(10, 6u, 2.5f, 0.6f, 10f, 12f, 45f, 10.25f);
                p.StepClient(10.25f, 1f / 60f, false);
                Require(DrawSmoothing.Calls == 0 && s.clientHasPendingSample,
                    "DrawSmoothing fired or consumed prematurely on arrival frame before 55ms buffer reached new sample.");

                // Advance frames through the 55ms buffer until displayTime crosses 10.20..10.25 where lateral jump takes effect
                int callsBeforeReach = DrawSmoothing.Calls;
                for (int f = 1; f <= 10; f++)
                {
                    p.StepClient(10.25f + f / 60f, 1f / 60f, false);
                }
                Require(DrawSmoothing.Calls > callsBeforeReach,
                    "DrawSmoothing never fired when the buffered correction actually took effect.");
                Require(!s.clientHasPendingSample,
                    "clientHasPendingSample was not cleared after displayTime passed pendingSampleTime.");
            });

            Case("straight-bullet-no-pixel-snap-jitter", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.MakeReplica(11, 0f, 0f, 10f, 0f, 0f);
                p.ReceivePacket(11, 1u, 0f, 0f, 10f, 0f, 0f, 10.00f);
                // Advance past 55ms buffer so bullet is cruising in single-sample ModeExtrap
                for (int f = 1; f <= 10; f++) p.StepClient(10.00f + f / 60f, 1f / 60f, true);
                float maxVelDeviation = 0f;
                for (int f = 11; f <= 60; f++)
                {
                    p.StepClient(10.00f + f / 60f, 1f / 60f, true);
                    float dev = Math.Abs(s.projectile.specRigidbody.Velocity.x - 10f);
                    if (dev > maxVelDeviation) maxVelDeviation = dev;
                }
                Require(maxVelDeviation < 1.0f,
                    "Pixel-quantized straight bullet had excessive velocity jitter: maxDev=" + maxVelDeviation);
            });

            Case("rotation-smooth-lerp-and-90deg-snap", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.MakeReplica(12, 0f, 0f, 10f, 0f, 10f);
                s.clientVisualAngleInit = false;
                p.ApplyProjectileVisual(s);
                Require(Math.Abs(s.projectile.transform.eulerAngles.z - 10f) < 0.001f, "Initial angle did not snap.");

                // Smooth turn: 10 -> 40 deg (diff = 30 <= 90)
                s.angle = 40f;
                p.ApplyProjectileVisual(s);
                float frame1 = s.projectile.transform.eulerAngles.z;
                Require(frame1 > 15f && frame1 < 35f, "Expected smooth angle lerp on 30 deg turn, got " + frame1);
                for (int f = 0; f < 20; f++) p.ApplyProjectileVisual(s);
                Require(Math.Abs(Mathf.DeltaAngle(s.projectile.transform.eulerAngles.z, 40f)) < 0.1f,
                    "Smoothed angle did not converge to 40 deg: " + s.projectile.transform.eulerAngles.z);

                // Shortest-arc wrap across 0/360: 350 -> 10 deg (diff = +20)
                s.clientVisualAngle = 350f;
                s.angle = 10f;
                p.ApplyProjectileVisual(s);
                float wrapped = s.projectile.transform.eulerAngles.z;
                Require(Math.Abs(Mathf.DeltaAngle(wrapped, 357f)) < 0.1f,
                    "Wrap-around lerp took wrong arc: got " + wrapped);

                // Large jump > 90 deg: 10 -> 130 deg (diff = 120 > 90) -> immediate snap
                s.clientVisualAngle = 10f;
                s.angle = 130f;
                p.ApplyProjectileVisual(s);
                Require(Math.Abs(s.projectile.transform.eulerAngles.z - 130f) < 0.001f,
                    "Large angle jump (>90 deg) did not snap immediately: got " + s.projectile.transform.eulerAngles.z);
            });

            Case("hot-path-zero-extra-gc", delegate {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                for (uint i = 1; i <= 256; i++)
                {
                    client.MakeReplica(i, 0f, i, 10f, 0f, 15f);
                    client.ReceivePacket(i, 1u, 0f, i, 10f, 0f, 15f, 10.00f);
                }
                // Warm up
                for (int f = 1; f <= 10; f++) client.StepClient(10.00f + f / 60f, 1f / 60f, false);

                NetworkProjectile[] hostBullets = new NetworkProjectile[256];
                for (int i = 0; i < 256; i++)
                {
                    hostBullets[i] = new NetworkProjectile
                    {
                        id = (uint)(i + 1),
                        position = new Vector3(0f, i, 0f),
                        velocity = new Vector2(10f, 0f),
                        flags = 2,
                        scale = Vector2.one
                    };
                    MarkHostProjectileSent(hostBullets[i], 10.00f);
                }

                // Warm up 1 combined frame so JIT/scratch buffers are settled before measuring GC
                {
                    float warmNow = 10.00f + 11f / 60f;
                    client.StepClient(warmNow, 1f / 60f, false);
                    for (int i = 0; i < 256; i++)
                    {
                        NetworkProjectile hb = hostBullets[i];
                        hb.position = new Vector3(10f * (warmNow - 10.00f), i, 0f);
                        if (HostProjectileNeedsSend(hb, warmNow)) MarkHostProjectileSent(hb, warmNow);
                    }
                }
                long before = GC.GetTotalMemory(true);
                for (int f = 12; f <= 251; f++)
                {
                    float now = 10.00f + f / 60f;
                    client.StepClient(now, 1f / 60f, false);
                    for (int i = 0; i < 256; i++)
                    {
                        NetworkProjectile hb = hostBullets[i];
                        hb.position = new Vector3(10f * (now - 10.00f), i, 0f);
                        if (HostProjectileNeedsSend(hb, now)) MarkHostProjectileSent(hb, now);
                    }
                }
                long after = GC.GetTotalMemory(false);
                long alloc = Math.Max(0L, after - before);
                Console.WriteLine("PERF hotPathAllocatedBytes=" + alloc);
                Require(alloc == 0L, "Hot path allocated " + alloc + " bytes (expected 0).");
            });

            Console.WriteLine("PROJECTILE_SMOOTH_LOW_BW checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
