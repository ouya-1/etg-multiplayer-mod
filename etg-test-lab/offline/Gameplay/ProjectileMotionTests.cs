using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;

// Only containers and native physics integration are fixtures. The packet decoder
// and complete host/client sync members are extracted verbatim by the runner.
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
        public Vector2 normalized { get { return magnitude > 0 ? this / magnitude : zero; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 operator /(Vector2 a, float b) { return a * (1f / b); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
        public static Vector2 ClampMagnitude(Vector2 a, float b) { return a.magnitude > b ? a * (b / a.magnitude) : a; }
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
public static class BraveTime { public static float DeltaTime = 1f / 60; }
public enum CoreDamageTypes { None = 0, Poison = 1 }
public sealed class SpeculativeRigidbody
{
    public Vector2 Velocity;
    public bool enabled = true;
    public int reinitializations;
    public void Reinitialize() { reinitializations++; }
}
public sealed class ProjectileData { public float damage, speed; }
public sealed class AIActor { }
public sealed class tk2dSpriteAnimationClip { public float fps; public Sprite[] frames; }
public enum CollisionLayer { PlayerHitBox }
public static class CollisionMask { public static int LayerToMask(CollisionLayer layer) { return 1; } }
public sealed class SpriteCollection { public int[] spriteDefinitions = new int[8]; }
public sealed class Sprite
{
    public SpriteCollection Collection = new SpriteCollection();
    public int spriteId;
    public Vector3 scale = new Vector3(1, 1, 1);
    public bool FlipX, FlipY;
}
public sealed class CustomTrailRenderer
{
    public float lifeTime;
    public bool emit;
}
public sealed class ProjectileTrailRendererController
{
    internal bool isStopping;
    public CustomTrailRenderer customTrailRenderer;
}
public sealed class Projectile
{
    public readonly Transform transform = new Transform();
    public readonly GameObject gameObject = new GameObject();
    public readonly ProjectileData baseData = new ProjectileData();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly Sprite sprite = new Sprite();
    public bool IsReflectedBySword;
    public int LastReflectedSlashId;
    public Action<Projectile> OnDestruction;
    public ProjectileTrailRendererController TrailRendererController;
    public CoreDamageTypes damageTypes;
    public bool IsBlackBullet, collidesWithPlayer = true;
    public void UpdateCollisionMask() { }
    public void BecomeBlackBullet() { IsBlackBullet = true; }
    public void ReturnFromBlackBullet() { IsBlackBullet = false; }
}
public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}
namespace EtgMultiplayer
{
    internal static class DrawSmoothing
    {
        public static void Corrected(object c, Vector2 a, Vector2 b) { }
        public static void Clear(object c) { }
    }
    public sealed class ProjectileReflectionReplicaState { }
    public sealed class ProjectileReflectionObservation { }
    public sealed class ProjectileReflectionAgunimState { }
    public sealed class ProjectileReflectionLeaseLookup { }
    public sealed class ProjectileReflectionMessageDelivery { }
    internal static class ProjectileReflectionAgunimNative
    {
        internal static bool IsReflectable(Projectile projectile) { return false; }
    }
    internal sealed partial class ProjectileReplicaLifecycle
    {
        private static tk2dSpriteAnimationClip FindLoop(NetworkProjectile state, int id, bool host, out int index)
        { index = 0; return null; }
        private Projectile ResolveProjectilePrefab(Port port, NetworkProjectile state, object owner)
        { return port.Fixture.ResolveProjectilePrefab(state, owner); }
        private bool CreateRemoteProjectile(Port port, NetworkProjectile state)
        { return port.Fixture.CreateRemoteProjectile(state); }
        private void TickRemoteProjectilePresentation(Port port, Projectile projectile, float delta) { }
        private void ReplayPreparedRemoteProjectileTerminal(Port port, uint id, NetworkProjectile state, byte effects)
        { port.Fixture.ReplayPreparedRemoteProjectileTerminal(id, state, effects); }
        private void StopRemoteProjectilePresentation(Port port, Projectile projectile, bool tombstone, byte effects)
        { port.Fixture.StopRemoteProjectilePresentation(projectile, tombstone, effects); }
    }
    public partial class EtgMultiplayerPlugin
    {
        internal partial struct ProjectileLifecyclePort
        {
            internal EtgMultiplayerPlugin Fixture { get { return owner; } }
            internal static bool LoopHasFrame(tk2dSpriteAnimationClip clip, int id) { throw new NotSupportedException(); }
            internal static bool MatchesCorpseSprite(SpriteCollection collection, uint key, int id) { throw new NotSupportedException(); }
            internal static uint TrapBulletHash(NetworkProjectile state) { throw new NotSupportedException(); }
            internal object ResolveCorpseCollection(NetworkProjectile state, object actor) { throw new NotSupportedException(); }
            internal bool TickClientReflectionPrediction(NetworkProjectile state, Projectile projectile, float now, float delta) { throw new NotSupportedException(); }
            internal void AbortClientReflectionPrediction(NetworkProjectile state, string reason) { throw new NotSupportedException(); }
            internal float Tier0ReflectionPresentationDelay() { throw new NotSupportedException(); }
            internal void RestoreProjectileRange(Projectile projectile) { }
            internal void AddTrackedCollisionLayerIgnoreOverride(Projectile projectile, int mask) { }
        }
        private enum ProjectileReflectionPhase { AwaitingApplication }
        private sealed class HostProjectileReflection
        {
            public ReflectionAuthority authority;
            public ReflectionEndpoint endpoint;
            public float applicationDeadline, nextStoppedSample;
        }
        private sealed class ReflectionAuthority
        {
            public ProjectileReflectionPhase Phase;
            public object Holder, CurrentLease;
        }
        private sealed class ReflectionEndpoint { public bool CanSimulate; }
        private sealed class ReflectionTransportPeer
        {
            public bool ready;
            public ReflectionTransportDelivery delivery;
        }
        private sealed class ReflectionTransportDelivery
        {
            public bool Closed;
            public ReflectionTransportRoute Route;
        }
        private sealed class ReflectionTransportRoute
        {
            public object Remote;
            public bool Contains(object lease) { return false; }
        }
        private readonly Dictionary<Projectile, HostProjectileReflection> hostProjectileReflections =
            new Dictionary<Projectile, HostProjectileReflection>();
        private readonly Dictionary<int, ReflectionTransportPeer> reflectionTransportPeers =
            new Dictionary<int, ReflectionTransportPeer>();
        private bool HostReflectionCurrent(HostProjectileReflection state) { return false; }
        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer peer) { return false; }
        // #246：生成路径引用的 Lease.cs 诊断/时钟成员在 PlayerShotLease.cs（不在本编译集），按边界补齐。
        private void SourceClockDiagLog() { }
        private static uint SourceMillisNow() { return 0u; }
        private void SourceClockCountMode(byte mode) { }
        private void LogBoth(string message) { }
        // #920：snapshot/remove/TTL/pending 分支抽取产品成员；原生创建与终点效果仍是边界夹具。
        // 多变量声明字段未进抽取名单，按产品签名补最小 stub（星饥饿诊断分支，本夹具不判读数）。
        private bool hosting, IsClient = true;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        // Challenge bank resolution is not instantiated by this general motion fixture.
        private const byte RoomChallengeProjectileKind = 4;
        private double currentDatagramQueueDelay;
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private static int checks, failures;
        private static string selectedCase = "all";
        private static bool listCases;
        private byte[] published;
        private void LogTrapAuthority() { }
        // No Meduzi view or presentation registry is created by these motion fixtures.
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void TickMeduziProjectileVisuals() { }
        // Exercise the normal packet writer, not the optional performance experiment.
        private static class PerfArms { public static bool Candidate(string name) { return false; } }
        // #246：提取的 HandleProjectileSnapshot 调 Lease 文件的 trace 记录；本测不编译 Lease，最小 stub。
        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint sourceMillis, float receivedAt,
            float displayTime, byte mode, byte flags) { }
        private void ApplyProjectileReflectionComponents(NetworkProjectile state) { }
        private bool CanCreateEnemyDummies() { return true; }
        private void ProfileEntityRecords(int count) { }
        private float SampleArrivalTime() { return Time.unscaledTime - (float)currentDatagramQueueDelay; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private bool fixtureCreationEnabled;
        private int fixtureCreates, fixtureLiveTerminals, fixturePreparedTerminals, fixtureRetiredProjections;
        private int fixtureRestores, fixturePoolReturns;
        private byte fixtureTerminalEffects;
        private readonly Projectile fixturePrefab = new Projectile();
        internal Projectile ResolveProjectilePrefab(NetworkProjectile state, object owner)
        {
            if (!fixtureCreationEnabled) throw new InvalidOperationException("Unexpected native template resolution");
            return fixturePrefab;
        }
        internal bool CreateRemoteProjectile(NetworkProjectile state)
        {
            if (!fixtureCreationEnabled) throw new InvalidOperationException("Unexpected native create");
            state.projectile = new Projectile();
            state.createdAt = Time.unscaledTime;
            projectilesState.remoteProjectiles.Add(state.id, state);
            projectilesState.remoteProjectileIds.Add(state.projectile, state.id);
            ApplyProjectileVisual(state);
            fixtureCreates++;
            return true;
        }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void PerfDangerTerminal(double milliseconds) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { fixtureRetiredProjections++; }
        internal void StopRemoteProjectilePresentation(Projectile projectile, bool tombstone, byte terminalEffects)
        {
            fixtureLiveTerminals++; fixtureTerminalEffects = terminalEffects;
            projectile.gameObject.activeInHierarchy = false; projectile.collidesWithPlayer = false;
        }
        private void RestoreReusedComponentState(Projectile projectile) { fixtureRestores++; }
        private bool TryReturnProjectileToPool(Projectile projectile) { fixturePoolReturns++; return true; }
        internal void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte terminalEffects)
        { fixturePreparedTerminals++; fixtureTerminalEffects = terminalEffects; }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy)
        {
            state.projectile.gameObject.activeInHierarchy = false; state.projectile.collidesWithPlayer = false;
            projectilesState.preparedProjectiles.Remove(state.id);
        }
        private void RecycleHostProjectileStates() { }
        private void RescanEnemyProjectiles() { throw new NotSupportedException(); }
        private void RemoveHostProjectilesBatched(List<uint> removed) { throw new NotSupportedException(); }
        private bool BroadcastWorldPacket(byte[] packet) { published = packet; return true; }
        // #248 夹具 stub：本测不验证原生组调度，仅验证 handler 对三类映射的既有终点分支。
        private void BirthGroupDiagLog() { }
        private bool FlushBirthGroupBatch(bool fallback) { return false; }
        private void TickBirthGroups() { }
        private void HandleBirthGroupSeal(byte[] packet) { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex) { }
        private NetworkProjectile Replica(uint id, float x = 0, float y = 0)
        {
            NetworkProjectile state = new NetworkProjectile { id = id, projectile = new Projectile() };
            state.projectile.transform.position = new Vector3(x, y, -1);
            projectilesState.remoteProjectiles.Add(id, state);
            projectilesState.remoteProjectileIds.Add(state.projectile, id);
            return state;
        }
        private void Receive(uint id, uint sequence, float x, float y, float vx, float vy, float arrival, float apply,
            float departure = -1f, byte flags = 2)
        {
            Time.unscaledTime = apply;
            currentDatagramQueueDelay = apply - arrival;
            // #246（Revision 135）：0x30 头 12→16B（[5]=Revision、[7]=0、[12..15] 源时刻）；记录起点 +4。
            byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            packet[4] = 0x30; packet[5] = ProtocolRevision; packet[6] = 1; packet[7] = 0;
            // 旧轨迹用例默认无网络延迟（departure=arrival）；弱网用例显式给真实发车时刻，
            // 不把 50→500ms 的网络延迟写进 sourceMillis，也不把排队 apply 当 arrival。
            Array.Copy(BitConverter.GetBytes(SourceClock.ToMillis(departure < 0f ? arrival : departure)), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 16, 4);
            packet[22] = 1; packet[23] = flags;
            Array.Copy(BitConverter.GetBytes(x), 0, packet, 28, 4);
            Array.Copy(BitConverter.GetBytes(y), 0, packet, 32, 4);
            Array.Copy(BitConverter.GetBytes(vx), 0, packet, 36, 4);
            Array.Copy(BitConverter.GetBytes(vy), 0, packet, 40, 4);
            Array.Copy(BitConverter.GetBytes(0.5f), 0, packet, 44, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, 56, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, 60, 4);
            HandleProjectileSnapshot(packet);
        }
        private void Step(float now, float dt, float timeScale = 1)
        {
            Time.unscaledTime = now;
            BraveTime.DeltaTime = dt * timeScale;
            Time.unscaledDeltaTime = dt;
            Time.frameCount++;
            TickProjectileSync(dt);
            foreach (NetworkProjectile state in projectilesState.remoteProjectiles.Values)
            {
                Projectile p = state.projectile;
                Vector2 delta = p.specRigidbody.Velocity * BraveTime.DeltaTime;
                p.transform.position = new Vector3(p.transform.position.x + delta.x,
                    p.transform.position.y + delta.y, p.transform.position.z);
            }
        }
        // #246：产品表现钟按帧追赶（Advance 每帧最多 step*rate），而夹具在 Receive 时才给 Time 赋值；
        // 若收完包直接断言首帧，displayTime 还停在拿包时刻的 seed（旧样本之前）→ 会读成 HOLD。
        // 这里按真实收端节奏补一段“收包后的帧”，让表现钟走到 Time−Delay 再断言。
        private static void WarmFrames(EtgMultiplayerPlugin p, float start, int frames, float scale = 1f)
        {
            for (int i = 0; i < frames; i++) p.Step(start + i / 60f, 1f / 60f, scale);
        }
        private static void Require(bool condition, string text)
        { if (!condition) throw new InvalidOperationException(text); }
        private static void Case(string name, Action body)
        {
            if (listCases) { Console.WriteLine(name); return; }
            if (selectedCase != "all" && selectedCase != name) return;
            checks++;
            try { Time.unscaledTime = 10; BraveTime.DeltaTime = 1f / 60; body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        public static int Main(string[] args)
        {
            if (args.Length > 1) return 2;
            if (args.Length == 1) selectedCase = args[0];
            listCases = selectedCase == "--list";
            // Moved from the legacy reflection fixture: client motion must run here,
            // with an authoritative position sample rather than velocity alone.
            Case("authoritative-reflection-frame-converges", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                NetworkProjectile source = new NetworkProjectile { id = 1, kind = 1,
                    position = new Vector3(-.75f, 0f, -1f), velocity = new Vector2(-15f, 0f),
                    damage = 15f, damageTypes = CoreDamageTypes.Poison, flags = 0,
                    scale = new Vector2(1.5f, 1.5f), spriteId = 3, angle = 180f };
                host.BroadcastProjectileChunk(new List<NetworkProjectile> { source }, 0, 1, 10000u);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                NetworkProjectile replica = client.Replica(1);
                replica.projectile.specRigidbody.Velocity = new Vector2(10f, 0f);
                replica.projectile.baseData.damage = 1f;
                client.HandleProjectileSnapshot(host.published);
                Require(replica.motion.Count == 1 && replica.sourceMillis == 10000u,
                    "Reflected position did not enter the real sample history.");
                client.Step(10f, .05f);
                Require(Math.Abs(replica.projectile.specRigidbody.Velocity.x + 15f) < .0001f,
                    "Reflected authoritative position did not converge at -15 velocity.");
                Require(Math.Abs(replica.projectile.transform.position.x + .75f) < .0001f,
                    "Client physics did not reach the reflected position.");
                Require(replica.projectile.baseData.damage == 15f
                    && replica.projectile.damageTypes == CoreDamageTypes.Poison,
                    "Reflected damage or damage type was lost.");
                Require(replica.projectile.sprite.scale.x == 1.5f
                    && !replica.projectile.collidesWithPlayer && replica.projectile.sprite.spriteId == 3
                    && Math.Abs(replica.projectile.transform.eulerAngles.z - 180f) < .01f,
                    "Reflected collision, scale or sprite was lost.");
            });
            Case("trail-stop-capture-wire-and-terminal", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                NetworkProjectile source = new NetworkProjectile { id = 1, projectile = new Projectile() };
                source.projectile.TrailRendererController = new ProjectileTrailRendererController {
                    customTrailRenderer = new CustomTrailRenderer { lifeTime = .125f, emit = true }
                };
                source.projectile.TrailRendererController.isStopping = true;
                host.ReadHostProjectile(source);
                Require((source.flags & 0x30) == 0x30 && source.stoppingTrailLifetime == .125f,
                    "Host did not sample the active native stopping phase.");
                host.BroadcastProjectileChunk(new List<NetworkProjectile> { source }, 0, 1, 10000u);
                Require(host.published.Length == 68 && BitConverter.ToSingle(host.published, 64) == .125f,
                    "Stopping lifetime missing from the 52-byte record.");
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                NetworkProjectile replica = client.Replica(1);
                replica.projectile.TrailRendererController = new ProjectileTrailRendererController {
                    customTrailRenderer = new CustomTrailRenderer { lifeTime = .8f, emit = false }
                };
                client.HandleProjectileSnapshot(host.published);
                client.ApplyProjectileVisual(replica);
                Require(replica.projectile.TrailRendererController.isStopping
                    && replica.projectile.TrailRendererController.customTrailRenderer.lifeTime == .125f
                    && replica.projectile.TrailRendererController.customTrailRenderer.emit,
                    "Client did not apply the sampled stopping phase.");
                source.projectile.TrailRendererController.customTrailRenderer.lifeTime = 0f;
                source.projectile.TrailRendererController.customTrailRenderer.emit = false;
                host.ReadHostProjectile(source);
                byte[] previous = (byte[])host.published.Clone();
                host.BroadcastProjectileChunk(new List<NetworkProjectile> { source }, 0, 1, 10000u);
                client.HandleProjectileSnapshot(host.published);
                client.ApplyProjectileVisual(replica);
                client.HandleProjectileSnapshot(previous);
                client.ApplyProjectileVisual(replica);
                Require(replica.projectile.TrailRendererController.customTrailRenderer.lifeTime == 0f
                    && !replica.projectile.TrailRendererController.customTrailRenderer.emit
                    && client.projectilesState.remoteProjectiles.ContainsKey(1),
                    "Terminal stop was restarted by a stale packet or retired the live projectile.");
            });
            Case("trail-stop-lifetime-boundary-rejects-invalid-values", delegate {
                foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
                {
                    EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                    NetworkProjectile source = new NetworkProjectile { id = 1, flags = 0x30,
                        scale = Vector2.one, stoppingTrailLifetime = invalid };
                    host.BroadcastProjectileChunk(new List<NetworkProjectile> { source }, 0, 1, 10000u);
                    EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
                    NetworkProjectile replica = client.Replica(1);
                    client.HandleProjectileSnapshot(host.published);
                    Require(replica.sequence == 0 && replica.flags == 0 && replica.stoppingTrailLifetime == 0f,
                        "An invalid stopping lifetime reached the replica.");
                }
            });
            Case("ordinary-trail-keeps-native-length-and-emission", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile source = new NetworkProjectile { projectile = new Projectile() };
                source.projectile.TrailRendererController = new ProjectileTrailRendererController {
                    customTrailRenderer = new CustomTrailRenderer { lifeTime = .4f, emit = true }
                };
                p.ReadHostProjectile(source);
                Require((source.flags & 0x30) == 0 && source.stoppingTrailLifetime == 0f,
                    "Ordinary trail was published as stopping.");
                p.ApplyProjectileVisual(source);
                Require(source.projectile.TrailRendererController.customTrailRenderer.lifeTime == .4f
                    && source.projectile.TrailRendererController.customTrailRenderer.emit,
                    "Non-stopping visual apply replaced the native trail values.");
            });
            Case("zero-native-velocity-follows-authoritative-positions", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int n = 0; n < 4; n++) p.Receive(1, (uint)n + 1, n, 0, 0, 0, 10 + n * .05f, 10 + n * .05f);
                WarmFrames(p, 10f, 10);
                p.Step(10.15f, 1f / 60);
                Require(s.projectile.transform.position.x > .5f && s.projectile.transform.position.x <= 3,
                    "A moving script bullet stayed pinned because its instantaneous velocity was zero.");
            });
            Case("script-correction-velocity-is-not-extrapolated", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int f = 0; f < 24; f++)
                {
                    float now = 10 + f / 60f;
                    if (f % 3 == 0) p.Receive(1, (uint)f + 1, f * .25f, 0,
                        f % 2 == 0 ? 260 : 0, -44, now, now);
                    p.Step(now, 1f / 60);
                    Require(s.projectile.transform.position.x <= s.position.x + .001f
                        && Math.Abs(s.projectile.transform.position.y) < .001f
                        && s.projectile.specRigidbody.reinitializations == 0,
                        "Instantaneous script correction became free flight or a position teleport.");
                }
            });
            Case("ring-spacing-independent-of-native-velocity", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                const int count = 48;
                for (uint i = 0; i < count; i++) p.Replica(i + 1,
                    6 * (float)Math.Cos(i * 2 * Math.PI / count), 6 * (float)Math.Sin(i * 2 * Math.PI / count));
                for (int n = 0; n < 3; n++)
                    for (uint i = 0; i < count; i++)
                    {
                        double angle = i * 2 * Math.PI / count + n * .05;
                        p.Receive(i + 1, (uint)n + 1, 6 * (float)Math.Cos(angle), 6 * (float)Math.Sin(angle),
                            i % 2 == 0 ? 260 : 0, i % 3 == 0 ? -44 : 0, 10 + n * .05f, 10 + n * .05f);
                    }
                p.Step(10.12f, 1f / 60);
                foreach (NetworkProjectile s in p.projectilesState.remoteProjectiles.Values)
                {
                    Vector2 xy = s.projectile.transform.position;
                    Require(xy.magnitude > 5.98f && xy.magnitude < 6.01f, "Uniform ring was deformed by per-bullet velocity.");
                }
            });
            Case("stop-go-resumes-without-rewind", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                float previous = 0;
                for (int f = 0; f < 90; f++)
                {
                    float now = 10 + f / 60f;
                    if (f % 3 == 0)
                    {
                        float position = f < 30 ? f / 15f : f < 60 ? 2 : 2 + (f - 60) / 15f;
                        p.Receive(1, (uint)f + 1, position, 0, f % 2 == 0 ? 260 : 0, 0, now, now);
                    }
                    p.Step(now, 1f / 60);
                    float current = s.projectile.transform.position.x;
                    Require(current >= previous - .001f && current - previous < .15f,
                        "Stop/go motion rewound or jumped.");
                    if (f >= 37 && f < 60) Require(Math.Abs(current - 2) < .001f, "Stopped bullet drifted.");
                    previous = current;
                }
                Require(previous > 3.5f, "The resumed part was not exercised.");
            });
            Case("accelerating-trajectory-follows-position-samples", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int f = 0; f < 72; f++)
                {
                    float now = 10 + f / 60f;
                    if (f % 3 == 0)
                    {
                        float t = f / 60f;
                        p.Receive(1, (uint)f + 1, 4 * t * t, 0, f % 2 == 0 ? 260 : 0, 0, now, now);
                    }
                    p.Step(now, 1f / 60);
                    float tDisplay = Math.Max(0, f / 60f - ProjectileMotionHistory.Delay);
                    Require(Math.Abs(s.projectile.transform.position.x - 4 * tDisplay * tDisplay) < .004f,
                        "Accelerating bullet diverged from the delayed authoritative curve.");
                }
            });
            Case("turning-trajectory-preserves-the-corner", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int f = 0; f < 72; f++)
                {
                    float now = 10 + f / 60f;
                    if (f % 3 == 0)
                    {
                        float t = f / 60f;
                        p.Receive(1, (uint)f + 1, Math.Min(t, .5f) * 6, Math.Max(0, t - .5f) * 6,
                            f % 2 == 0 ? 260 : 0, -44, now, now);
                    }
                    p.Step(now, 1f / 60);
                    float display = Math.Max(0, f / 60f - ProjectileMotionHistory.Delay);
                    Vector3 actual = s.projectile.transform.position;
                    Require(Math.Abs(actual.x - Math.Min(display, .5f) * 6) < .002f
                        && Math.Abs(actual.y - Math.Max(0, display - .5f) * 6) < .002f,
                        "A turning bullet cut across or overshot its sampled corner.");
                }
            });
            Case("black-bullet-transition-keeps-motion-and-damage", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int n = 0; n < 4; n++) p.Receive(1, (uint)n + 1, n, 0, 260, -44,
                    10 + n * .05f, 10 + n * .05f);
                s.flags |= 1;
                WarmFrames(p, 10f, 10);
                p.Step(10.15f, 1f / 60);
                Require(s.projectile.IsBlackBullet && s.projectile.collidesWithPlayer
                    && s.projectile.baseData.damage == .5f
                    && Math.Abs(s.projectile.transform.position.x - 20f * (0.15f - ProjectileMotionHistory.Delay)) < .002f,
                    "Black-bullet presentation changed trajectory or combat state.");
                s.flags &= 0xFE;
                p.Step(10.17f, 1f / 60);
                Require(!s.projectile.IsBlackBullet, "The black-bullet state did not clear.");
            });
            Case("coalesced-arrivals-do-not-create-future-time", delegate {
                ProjectileMotionHistory history = new ProjectileMotionHistory();
                history.Add(0, 0, 0, 10, 1);
                history.Add(1, 0, 0, 10, 2);
                history.Add(2, 0, 0, 9.9f, 3);
                float x, y, z;
                Require(history.Count == 1 && history.TrySample(10, out x, out y, out z) && x == 2,
                    "Coalesced packets invented an elapsed duration or a future timestamp.");
                history.Add(3, 0, 0, 10.05f, 4);
                Require(history.TrySample(10.025f, out x, out y, out z) && Math.Abs(x - 2.5f) < .002f,
                    "The stream did not recover after coalesced arrivals.");
            });
            Case("late-recovery-does-not-rewind-monotonic-motion", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                p.Receive(1, 1, 0, 0, 260, 0, 10, 10);
                p.Receive(1, 2, 1, 0, 0, 0, 10.05f, 10.05f);
                float previous = 0;
                for (int f = 6; f < 40; f++)
                {
                    float now = 10 + f / 60f;
                    if (f == 24)
                    {
                        p.Receive(1, 3, 2, 0, 260, 0, 10.1f, now);
                        p.Receive(1, 4, 3, 0, 0, 0, 10.15f, now);
                    }
                    p.Step(now, 1f / 60);
                    float current = s.projectile.transform.position.x;
                    // #246：迟到的权威样本仍可能落在表现钟之后 → 允许 ≤120ms 有界外推
                    // （末段速度 20px/s ⇒ 上界 3 + 20*0.12 = 5.4），但不得回退/瞬移。
                    Require(current >= previous - .001f && current <= 3f + 20f * RemoteProjectileExtrapolationLimit + .01f
                        && s.projectile.specRigidbody.reinitializations == 0,
                        "Late recovery rewound, extrapolated past limit, or wrote a transform teleport.");
                    previous = current;
                }
                Require(previous >= 3f - .001f, "Late recovery never reached the last authoritative point.");
            });
            Case("ordered-delay-50-to-500ms-keeps-history-and-positive-drift-gate", delegate {
                Require(!SourceClock.Legacy && !legacyReplicaClock, "This case requires the default source/display clocks.");
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                int sample = 0, negativeDrifts = 0;
                float now = 0f, previousDisplay = 0f;
                for (int frame = 0; frame <= 150; frame++)
                {
                    now = 10.05f + frame / 60f;
                    while (sample < 40)
                    {
                        float departure = 10f + sample * .05f;
                        float arrival = departure + (sample < 10 ? .05f : .5f);
                        if (arrival > now + .00001f) break;
                        if (s.clock.Seeded && departure + .05f - s.clock.DisplayTime < -SourceSampleClock.ClockAnomalyLimit)
                            negativeDrifts++;
                        p.Receive(1, (uint)sample + 1, sample * .25f, 0, 0, 0, arrival, now, departure);
                        Require(s.sequence == (uint)sample + 1 && s.sourceMillis == SourceClock.ToMillis(departure)
                            && s.position.x == sample * .25f && s.motion.Count == Math.Min(sample + 1, 8)
                            && Math.Abs(s.motion.NewestTime - SourceClock.Map(s.sourceMillis, p.projectilesState.projectileSourceOffset.Offset)) < .001f,
                            "An ordered delayed sample failed to update the complete handler's sequence/source/history.");
                        sample++;
                    }
                    p.Step(now, 1f / 60f);
                    Require(s.clock.DisplayTime >= previousDisplay && p.projectilesState.remoteProjectiles.ContainsKey(1),
                        "The 60Hz display clock rewound or the delayed live replica expired.");
                    previousDisplay = s.clock.DisplayTime;
                }
                Require(sample == 40 && negativeDrifts > 0 && p.playerShotSourceClock.Anomalies == 0,
                    "The stream did not exercise accepted negative drift beyond 250ms.");
                uint sequence = s.sequence, sourceMillis = s.sourceMillis;
                float newest = s.motion.NewestTime, position = s.position.x, lastPacket = s.lastPacket;
                p.Receive(1, sequence + 1, 999, 0, 0, 0, now + .01f, now + .01f, now + 1f);
                Require(s.sequence == sequence && s.sourceMillis == sourceMillis && s.position.x == position
                    && s.motion.NewestTime == newest && p.playerShotSourceClock.Anomalies == 1
                    && s.lastPacket == lastPacket && p.projectilesState.projectileSourceOffset.RejectedAges == 1,
                    "A future sample changed accepted state or refreshed freshness.");
                p.Receive(1, sequence + 2, 1000, 0, 0, 0, now + .02f, now + .02f, now + 1f, 0x82);
                Require(s.sequence == sequence && s.lastPacket == lastPacket && s.motion.NewestTime == newest
                    && !s.relocateFrame && p.playerShotSourceClock.Relocations == 0 && p.playerShotSourceClock.Anomalies == 2,
                    "Relocation bypassed the packet source-clock gate.");
                p.Receive(1, sequence + 3, 1000, 0, 0, 0, now + .03f, now + .03f, now - .02f, 0x82);
                Require(s.sequence == sequence + 3 && s.position.x == 1000 && s.relocateFrame
                    && p.playerShotSourceClock.Relocations == 1 && p.playerShotSourceClock.Anomalies == 2
                    && Math.Abs(s.clock.DisplayTime - (now + .03f - ProjectileMotionHistory.Delay)) < .001f,
                    "Valid relocation did not realign the display clock.");
            });
            Case("unknown-reliable-remove-before-snapshot-never-creates-live-bullet", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { fixtureCreationEnabled = true };
                p.DestroyRemoteProjectile(1, true, 8);
                foreach (float arrival in new[] { 10.05f, 12.1f })
                {
                    p.Receive(1, arrival < 11f ? 1u : 2u, 7, 0, 20, 0, arrival, arrival, 10f);
                    p.Step(arrival, 1f / 60f);
                    Require(p.projectilesState.removedProjectileIds.Contains(1) && p.projectilesState.pendingProjectiles.Count == 0
                        && p.projectilesState.preparedProjectiles.Count == 0 && p.projectilesState.remoteProjectiles.Count == 0
                        && p.projectilesState.remoteProjectileIds.Count == 0 && p.fixtureCreates == 0,
                        "A snapshot after the unknown terminal remove created pending/live damage, including after 2s.");
                }
                Require(p.projectilesState.projectileUnknownRemovals == 1 && p.projectilesState.captureLedger.TombstoneSkips == 2
                    && p.projectilesState.lateCreateProjectileIds.Count == 0 && p.projectilesState.captureLedger.LateCreateAttempts == 0
                    && p.projectilesState.projectileLateCreateRecovered == 0 && p.fixtureLiveTerminals == 0 && p.fixturePreparedTerminals == 0,
                    "Unknown removal fabricated a recovered create or a terminal object.");
            });
            Case("reliable-remove-preserves-live-pending-prepared-endpoints", delegate {
                foreach (string stage in new[] { "live", "pending", "prepared" })
                {
                    EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { fixtureCreationEnabled = true };
                    p.Receive(1, 7, 3, 0, 20, 0, 10, 10);
                    NetworkProjectile state = p.projectilesState.pendingProjectiles[1];
                    state.birthGroupKey = 0; // Ordinary pending boundary; native birth-group scheduling is outside this fixture.
                    if (stage == "live")
                    {
                        p.Step(10, 1f / 60f);
                        Require(p.fixtureCreates == 1 && state.projectile.gameObject.activeInHierarchy
                            && state.projectile.collidesWithPlayer && state.projectile.baseData.damage == .5f,
                            "The fixture did not exercise a damaging live creation before removal.");
                    }
                    else if (stage == "prepared")
                    {
                        p.projectilesState.pendingProjectiles.Remove(1);
                        state.projectile = new Projectile();
                        p.projectilesState.preparedProjectiles.Add(1, state);
                    }
                    Projectile retired = state.projectile;
                    Time.unscaledTime = 10.01f;
                    p.DestroyRemoteProjectile(1, true, 8);
                    p.Receive(1, 8, 99, 0, 20, 0, 10.02f, 10.02f);
                    p.Step(10.02f, 1f / 60f);
                    Require(p.projectilesState.removedProjectileIds.Contains(1) && p.projectilesState.pendingProjectiles.Count == 0
                        && p.projectilesState.preparedProjectiles.Count == 0 && p.projectilesState.remoteProjectiles.Count == 0
                        && p.projectilesState.remoteProjectileIds.Count == 0 && p.projectilesState.projectileUnknownRemovals == 0
                        && p.fixtureCreates == (stage == "live" ? 1 : 0),
                        stage + " terminal did not close all mappings or allowed a stale snapshot resurrection.");
                    Require(p.fixtureLiveTerminals == (stage == "live" ? 1 : 0)
                        && p.fixturePreparedTerminals == (stage == "prepared" ? 1 : 0)
                        && p.fixtureRetiredProjections == (stage == "live" ? 1 : 0)
                        && p.fixtureRestores == (stage == "live" ? 1 : 0)
                        && p.fixturePoolReturns == (stage == "live" ? 1 : 0)
                        && (stage == "pending" || (p.fixtureTerminalEffects == 8
                            && !retired.gameObject.activeInHierarchy && !retired.collidesWithPlayer)),
                        stage + " lost its existing terminal callback/retirement path.");
                    if (stage != "prepared")
                        Require(state.projectile == null && state.id == 0 && p.projectilesState.clientProjectileStatePool.Peek() == state,
                            stage + " did not reset and release the detached state.");
                }
            });
            Case("queued-packets-use-arrival-not-drain-time", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int n = 0; n < 4; n++) p.Receive(1, (uint)n + 1, n, 0, 0, 0, 10 + n * .05f, 10.3f);
                WarmFrames(p, 10f, 19);
                p.Step(10.3f, 1f / 60);
                Require(s.projectile.transform.position.x > 2.9f, "Queue drain invented a future playback clock.");
                Require(Math.Abs(s.lastPacket - 10.15f) < .001f, "Queue delay extended sample freshness.");
            });
            Case("stale-and-duplicate-packets-do-not-rewind", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                p.Receive(1, 8, 3, 0, 0, 0, 10, 10);
                p.Receive(1, 7, -8, 0, 100, 0, 10.1f, 10.1f);
                p.Receive(1, 8, -9, 0, 100, 0, 10.2f, 10.2f);
                Require(s.position.x == 3 && s.sequence == 8 && s.lastPacket == 10, "Stale sample changed authority.");
            });
            Case("physics-time-scale-preserves-trajectory", delegate {
                foreach (float scale in new[] { .25f, 1f, 2f })
                {
                    EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                    NetworkProjectile s = p.Replica(1);
                    for (int n = 0; n < 4; n++) p.Receive(1, (uint)n + 1, n, 0, 0, 0, 10 + n * .05f, 10 + n * .05f);
                    WarmFrames(p, 10f, 10); // 先按 1x 走帧让表现钟追上，再在 Step 上施加 timeScale
                    p.Step(10.15f, 1f / 60, scale);
                    Require(s.projectile.transform.position.x > .5f && s.projectile.transform.position.x <= 3,
                        "Unscaled render delta was used for native physics displacement.");
                }
            });
            Case("paused-physics-does-not-accumulate-velocity", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                p.Receive(1, 1, 0, 0, 260, -44, 10, 10);
                p.Step(10.05f, 1f / 60, 0);
                Require(s.projectile.specRigidbody.Velocity.sqrMagnitude == 0, "Pause retained an obsolete correction velocity.");
            });
            Case("new-projectile-seeds-from-paused-presentation-clock", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                p.Replica(1);
                p.Receive(1, 1, 0, 0, 0, 0, 10f, 10f);
                p.Step(10.05f, 1f / 60f);
                p.Step(10.10f, 1f / 60f, 0f);
                float pausedDisplayTime = p.projectilesState.replicaPresentationTime;
                NetworkProjectile arriving = p.Replica(2);
                p.Receive(2, 1, 12, 0, 0, 0, 10.30f, 10.30f);
                Require(arriving.clock.DisplayTime == pausedDisplayTime,
                    "A new projectile clock advanced on wall time during local hit-stop.");
            });
            Case("paused-presentation-clock-accepts-current-projectile-samples", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile state = p.Replica(1);
                p.Receive(1, 1, 0, 0, 0, 0, 10f, 10f);
                p.Step(10.05f, 1f / 60f);
                p.Step(10.10f, 1f / 60f, 0f);
                p.Receive(1, 2, 1, 0, 0, 0, 10.40f, 10.40f, 10.35f);
                Require(state.sequence == 2 && state.motion.Count == 2 && p.playerShotSourceClock.Anomalies == 0,
                    "A current source sample was rejected against the frozen local presentation clock.");
                Require(state.clock.DisplayTime < 10.0f,
                    "Receiving an authoritative sample advanced presentation during local hit-stop.");
            });
            Case("missing-samples-stop-without-overshoot", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                for (int n = 0; n < 3; n++) p.Receive(1, (uint)n + 1, n, 0, 20, 0, 10 + n * .05f, 10 + n * .05f);
                Require(RemoteProjectileExtrapolationLimit == .5f, "Unexpected extrapolation horizon.");
                for (int frame = 0; frame < 60; frame++)
                {
                    p.Step(10.1f + frame / 60f, 1f / 60);
                    if (frame < 15) continue;
                    float expected = 2f + 20f * Math.Min(.5f, s.clock.DisplayTime - 10.1f);
                    Require(Math.Abs(s.projectile.transform.position.x - expected) < .05f,
                        "Missing-sample cruise failed to extrapolate then hold at frame " + frame);
                }
                Require(Math.Abs(s.projectile.transform.position.x - 12f) < .02f && s.projectile.specRigidbody.Velocity.x == 0f,
                    "The replica did not hold at the 0.5s horizon during 1s silence.");
                // 超过 RemoteProjectileExtrapolationLimit 上限后封顶 HOLD。
                s.clock.Align(10.10f + RemoteProjectileExtrapolationLimit + 1.0f);
                float cx, cy, cz;
                s.clock.SampleTarget(s.motion, RemoteProjectileExtrapolationLimit, out cx, out cy, out cz);
                Require(Math.Abs(cx - (2f + 20f * RemoteProjectileExtrapolationLimit)) < .02f,
                    "Bounded extrapolation exceeded limit.");
                Require(s.projectile.collidesWithPlayer && s.projectile.baseData.damage == .5f,
                    "Motion smoothing changed damage or collision.");
            });
            Case("host-straight-bullet-zero-hz-after-seed", delegate {
                NetworkProjectile s = new NetworkProjectile {
                    id = 1, position = new Vector3(0, 0, 0), velocity = new Vector2(10, 0), flags = 2, scale = new Vector2(1, 1)
                };
                EtgMultiplayerPlugin.MarkHostProjectileSent(s, 10.00f);
                Require(HostProjectileKeepaliveSeconds == .4f, "Unexpected keepalive interval.");
                ResetEnemySendReasons();
                int sends = 0;
                for (int tick = 1; tick <= 60; tick++)
                {
                    float now = 10.00f + tick * 0.05f;
                    s.position = new Vector3(10f * (now - 10.00f), 0f, 0f);
                    bool due = EtgMultiplayerPlugin.HostProjectileNeedsSend(s, now);
                    Require(due == (tick > 1 && tick % 8 == 1), "Unexpected straight-flight send decision at tick " + tick);
                    if (due)
                    {
                        EtgMultiplayerPlugin.MarkHostProjectileSent(s, now);
                        sends++;
                    }
                }
                Require(sends == 7 && enemySendReasons.keepalive == sends, "Straight flight sent a non-keepalive update.");
                Vector3 turnOrigin = new Vector3(30.0f, 0f, 0f);
                s.velocity = new Vector2(0, 10);
                int turnSends = 0;
                for (int tick = 61; tick <= 80; tick++)
                {
                    float now = 10.00f + tick * 0.05f;
                    s.position = new Vector3(turnOrigin.x, 10f * (now - 13.00f), 0f);
                    bool due = EtgMultiplayerPlugin.HostProjectileNeedsSend(s, now);
                    Require(due == (tick <= 62 || tick % 8 == 1), "Unexpected turn send decision at tick " + tick);
                    if (due)
                    {
                        EtgMultiplayerPlugin.MarkHostProjectileSent(s, now);
                        turnSends++;
                    }
                }
                Require(turnSends == 4 && enemySendReasons.velocity == 1 && enemySendReasons.confirm == 1
                    && enemySendReasons.keepalive == 9, "Expected one turn and one confirmation in addition to the scheduled keepalives.");
                s.position = new Vector3(30.5f, 10f, 0f);
                Require(HostProjectileNeedsSend(s, 14.05f) && enemySendReasons.drift == 1,
                    "A position-only turn did not send the drift correction immediately.");
                MarkHostProjectileSent(s, 14.05f);
                s.position = new Vector3(30.5f, 10.5f, 0f);
                Require(HostProjectileNeedsSend(s, 14.10f) && enemySendReasons.confirm == 2,
                    "Drift correction did not trigger the follow-up confirmation.");
            });
            Case("wire-layout-remains-compatible", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                p.Receive(1, 1, 7.25f, -2.5f, 260, -44, 10, 10);
                s.owner = 42; s.template = 36; s.spriteId = 3;
                p.BroadcastProjectileChunk(new List<NetworkProjectile> { s }, 0, 1, 0u);
                Require(p.published.Length == 68 && p.published[4] == 0x30
                    && BitConverter.ToSingle(p.published, 28) == 7.25f
                    && BitConverter.ToSingle(p.published, 36) == 260f
                    && BitConverter.ToUInt16(p.published, 20) == 42,
                    "Motion rendering changed the established wire layout.");
            });
            Case("snapshot-writer-preserves-every-byte-and-buffer", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                List<NetworkProjectile> states = new List<NetworkProjectile>();
                float[] values = { -0f, -12345.125f, float.MaxValue, float.MinValue, float.Epsilon, .000125f };
                for (int i = 0; i < 25; i++)
                    states.Add(new NetworkProjectile {
                        id = 0xFDFCFB00u + (uint)i, owner = 65535 - i, template = (ushort)(65535 - i),
                        kind = (byte)(i % 3), flags = (byte)(i & 15), module = (byte)(250 - i), variant = (byte)i,
                        position = new Vector3(values[i % values.Length], values[(i + 1) % values.Length], 99),
                        velocity = new Vector2(values[(i + 2) % values.Length], values[(i + 3) % values.Length]),
                        damage = values[(i + 4) % values.Length], damageTypes = (CoreDamageTypes)(-1 - i),
                        spriteId = (ushort)(65535 - i), angle = -720.25f + i * 37.125f,
                        scale = new Vector2(-.5f + i, 1.25f + i), stoppingTrailLifetime = .03125f * i
                    });
                typeof(ProjectileCaptureLedgerCore).GetField("projectileSequence",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(p.projectilesState.captureLedger, uint.MaxValue - 1);
                byte[] held = null, heldExpected = null;
                foreach (int count in new[] { 1, 2, 22 })
                {
                    uint sequence = unchecked(p.projectilesState.projectileSequence + 1);
                    byte[] expected;
                    using (MemoryStream stream = new MemoryStream())
                    using (BinaryWriter writer = new BinaryWriter(stream))
                    {
                        writer.Write(Magic); writer.Write((byte)0x30); writer.Write(ProtocolRevision);
                        writer.Write((byte)count); writer.Write((byte)0); writer.Write(sequence); writer.Write(0u);
                        for (int i = 1; i <= count; i++)
                        {
                            NetworkProjectile s = states[i];
                            writer.Write(s.id); writer.Write((ushort)s.owner); writer.Write(s.kind); writer.Write(s.flags);
                            writer.Write(s.template); writer.Write(s.module); writer.Write(s.variant);
                            writer.Write(s.position.x); writer.Write(s.position.y); writer.Write(s.velocity.x); writer.Write(s.velocity.y);
                            writer.Write(s.damage); writer.Write((int)s.damageTypes); writer.Write(s.spriteId);
                            writer.Write((ushort)(Mathf.Repeat(s.angle, 360f) * 65535f / 360f));
                            writer.Write(s.scale.x); writer.Write(s.scale.y); writer.Write(s.stoppingTrailLifetime);
                        }
                        expected = stream.ToArray();
                    }
                    p.BroadcastProjectileChunk(states, 1, count, 0u);
                    Require(p.published.Length == expected.Length, "Snapshot length changed.");
                    for (int i = 0; i < expected.Length; i++)
                        Require(p.published[i] == expected[i], "Snapshot byte changed at " + i);
                    if (held != null)
                    {
                        Require(!ReferenceEquals(held, p.published), "Snapshot buffer was reused after publication.");
                        for (int i = 0; i < held.Length; i++)
                            Require(held[i] == heldExpected[i], "An earlier published snapshot was overwritten.");
                    }
                    held = p.published;
                    heldExpected = expected;
                }
            });
            Case("snapshot-writer-allocates-only-the-published-packet", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                List<NetworkProjectile> states = new List<NetworkProjectile>();
                for (uint i = 1; i <= 24; i++) states.Add(new NetworkProjectile {
                    id = i, owner = 42, position = new Vector3(i, -2.5f, 0),
                    velocity = new Vector2(260, -44), damage = .5f, scale = Vector2.one
                });
                for (int i = 0; i < 40; i++) p.BroadcastProjectileChunk(states, 0, 22, 0u);
                var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
                Require(method != null, "CLR allocation counter is unavailable; allocation acceptance was not measured.");
                Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
                const int packets = 4000;
                long before = allocated();
                for (int i = 0; i < packets; i++) p.BroadcastProjectileChunk(states, 0, 22, 0u);
                long bytes = allocated() - before;
                long budget = (p.published.Length + 64L) * packets;
                Console.WriteLine("PERF snapshotPackets=" + packets + " recordsPerPacket=22 allocatedBytes=" + bytes
                    + " packetOnlyBudgetBytes=" + budget + " downstreamTransport=false");
                Require(bytes <= budget, "Snapshot scalar encoding allocated temporary arrays: " + bytes);
            });
            Case("dense-sync-keeps-hot-loop-allocation-bounded", delegate {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                for (uint i = 1; i <= 1024; i++)
                {
                    p.Replica(i);
                    p.Receive(i, 1, 0, 0, 0, 0, 10, 10);
                }
                for (int i = 0; i < 40; i++) p.Step(10.1f, 1f / 60);
                var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
                Require(method != null, "CLR allocation counter is unavailable; dense-sync allocations were not measured.");
                Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
                long before = allocated();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < 240; i++) p.Step(10.1f, 1f / 60);
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                long bytes = allocated() - before;
                Console.WriteLine("PERF replicas=1024 frames=240 milliseconds=" + ms + " allocatedBytes=" + bytes
                    + " nativePhysics=false nativeRendering=false");
                Require(bytes < 1024, "The steady-state sync loop allocated per-frame collections: " + bytes);
            });
            // #279：distance-ring 长帧拆分预算（PLAN-279-A1 rev5 §4 O1–O8；行为断言，不读 private splitActive）。
            // 夹具事实：Step(now,dt) 先 BraveTime.DeltaTime=dt*timeScale 再 TickProjectileSync(dt)，mover 按 Velocity*BraveTime 积分
            // => 单帧位移 = 裁剪后的 |target-pos|。ProjectileMotionHistory.Capacity=8，样本必须随测试时钟流式喂入
            // （50ms 间隔、newest>=now），否则 displayTime 会走出历史覆盖进 HOLD/EXTRAP（momus 复核）。
            // clock 首包 seed=Time.unscaledTime-Delay=9.925；正常帧 target 前进 n=1.4/60。
            // 长帧（B4）：now 与 dt 同时 +0.1 => displayTime 前进 0.1 => target 前移 0.14。
            // HEAD（legacy）：long limit=2*recentSpeed*dt=0.28 不咬合，step=0.14；候选 cap=max(1.45*n,1.05*n,0.02)=0.033833。
            Case("long-frame-split-budget", delegate {
                const float normalStep = 1.4f / 60f;
                const float cap = 1.45f * normalStep;
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                uint seqNo = 0;
                int sampleIndex = 0;
                System.Action<float> feed = delegate(float until)
                {
                    while (10f + 0.05f * sampleIndex <= until)
                    {
                        float t = 10f + 0.05f * sampleIndex;
                        sampleIndex++;
                        p.Receive(1, ++seqNo, 1.4f * (t - 10f), 0f, 0f, 0f, t, t);
                    }
                };
                feed(10.5f);
                // O4：预热 60 帧（末 12 帧稳态；前段 displayTime<最老样本时允许 HOLD，不作断言）。
                float[] steady = new float[12];
                float now = 0f;
                for (int i = 0; i < 60; i++)
                {
                    now = 10.1f + i / 60f;
                    feed(now);
                    float beforeWarm = s.projectile.transform.position.x;
                    p.Step(now, 1f / 60f);
                    if (i >= 48) steady[i - 48] = s.projectile.transform.position.x - beforeWarm;
                }
                for (int i = 0; i < 12; i++)
                    Require(Math.Abs(steady[i] - normalStep) <= 5e-6f,
                        "O4 steady-state frame step differs from 1.4/60: " + steady[i]);

                // O1/O2：长帧当帧（now 与 dt 都 +0.1）。
                float nowAfterWarm = 10.1f + 59f / 60f;
                feed(nowAfterWarm + 0.1f);
                float previous = s.projectile.transform.position.x;
                p.Step(nowAfterWarm + 0.1f, 0.1f);
                float longFrameStep = s.projectile.transform.position.x - previous;
                Console.WriteLine("INFO O1/O2 longFrameStep=" + longFrameStep.ToString("F6") + " cap=" + cap.ToString("F6"));
                Require(longFrameStep <= 0.035f + 1e-4f,
                    "O1 long-frame step exceeded 1.5x peak-normal: " + longFrameStep);
                Require(Math.Abs(longFrameStep - cap) <= 5e-4f,
                    "O2 split budget mismatch (expected 1.45*n=" + cap.ToString("F6") + "): " + longFrameStep);

                now = nowAfterWarm + 0.1f;
                int caught = 0;
                float maxCatchStep = 0f;
                float previousX = s.projectile.transform.position.x;
                for (int k = 1; k <= 60; k++)
                {
                    now += 1f / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                    float x = s.projectile.transform.position.x;
                    float step = x - previousX;
                    previousX = x;
                    if (step > maxCatchStep) maxCatchStep = step;
                    float budget = k < 8 ? cap : 2f * normalStep;
                    float remaining = 1.4f * (s.clock.DisplayTime - 10f) - (x - step);
                    Require(Math.Abs(step - Math.Min(remaining, budget)) <= 5e-4f,
                        "O3 catch-up step did not follow the eight-frame budget at frame " + k + ": " + step);
                    Require(step >= -1e-6f, "O3 position moved backwards during catch-up: " + step);
                    float targetX = 1.4f * (s.clock.DisplayTime - 10f);
                    if (Math.Abs(x - targetX) <= 2e-3f) { caught = k; break; }
                }
                Console.WriteLine("INFO O3 catchUpFrames=" + caught + " maxStep=" + maxCatchStep.ToString("F6"));
                Require(caught == 9, "O3 expected convergence after eight split frames and bounded catch-up.");

                // O4b：追平循环最后一帧（distance≤limit 的 exit 帧）会把 target 一次对齐，step 略大于自然步；
                // 先走 2 帧 settle（继续喂包、不断言），再从下一帧起断言连续 10 帧 step==1.4/60。
                for (int k = 0; k < 2; k++)
                {
                    now += 1f / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                }
                for (int k = 0; k < 10; k++)
                {
                    now += 1f / 60f;
                    feed(now);
                    float before = s.projectile.transform.position.x;
                    p.Step(now, 1f / 60f);
                    Require(Math.Abs((s.projectile.transform.position.x - before) - normalStep) <= 5e-6f,
                        "O4 post-catch normal frame step differs from 1.4/60.");
                }

                EtgMultiplayerPlugin p2 = new EtgMultiplayerPlugin();
                NetworkProjectile s2 = p2.Replica(1);
                uint seq2 = 0;
                int idx2 = 0;
                System.Action<float> feed2 = delegate(float until)
                {
                    while (10f + 0.05f * idx2 <= until)
                    {
                        float t = 10f + 0.05f * idx2;
                        idx2++;
                        p2.Receive(1, ++seq2, 1.4f * (t - 10f), 0f, 0f, 0f, t, t);
                    }
                };
                feed2(12.05f);
                s2.clock.Reset();
                float beforeCold = s2.projectile.transform.position.x;
                p2.Step(12.05f, 0.1f);
                float coldStep = s2.projectile.transform.position.x - beforeCold;
                Console.WriteLine("INFO O5 coldClockStep=" + coldStep.ToString("F6"));
                Require(!float.IsNaN(coldStep) && !float.IsInfinity(coldStep), "O5 cold-clock step is not finite.");
                Require(Math.Abs(coldStep - 2f * 1.4f / 30f) <= 1e-3f,
                    "O5 cold-clock step did not use the 1/30s first-frame bound: " + coldStep);

                // O6：Reset() 清拆分状态 => 立刻长帧走 legacy（不做 split cap）；再流动预热 30 帧后可重新触发拆分。
                s.clock.Reset();
                now += 1f / 60f;
                feed(now);
                float beforeResetFrame = s.projectile.transform.position.x;
                p.Step(now, 0.1f);
                float resetStep = s.projectile.transform.position.x - beforeResetFrame;
                Console.WriteLine("INFO O6 resetLongFrameStep=" + resetStep.ToString("F6"));
                Require(Math.Abs(resetStep - cap) > 1e-3f, "O6 Reset did not clear the split state.");
                Require(!float.IsNaN(resetStep) && !float.IsInfinity(resetStep) && resetStep <= 2f * 1.4f / 30f + 1e-3f,
                    "O6 reset long-frame step is not legacy behavior: " + resetStep);
                for (int k = 0; k < 30; k++)
                {
                    now += 1f / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                }
                now += 0.1f;
                feed(now);
                float beforeRebuilt = s.projectile.transform.position.x;
                p.Step(now, 0.1f);
                float rebuiltStep = s.projectile.transform.position.x - beforeRebuilt;
                Console.WriteLine("INFO O6 rebuiltSplitStep=" + rebuiltStep.ToString("F6"));
                Require(Math.Abs(rebuiltStep - cap) <= 5e-4f,
                    "O6 split state was not rebuilt after re-sampling: " + rebuiltStep);
                for (int k = 0; k < 60; k++)
                {
                    now += 1f / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                    float targetX = 1.4f * (s.clock.DisplayTime - 10f);
                    if (Math.Abs(s.projectile.transform.position.x - targetX) <= 2e-3f) break;
                }

                // O7：零速/静止 replica（pos=target=5）长帧后不瞬移。
                EtgMultiplayerPlugin p3 = new EtgMultiplayerPlugin();
                NetworkProjectile s3 = p3.Replica(1, 5f, 0f);
                uint seq3 = 0;
                int idx3 = 0;
                System.Action<float> feed3 = delegate(float until)
                {
                    while (10f + 0.05f * idx3 <= until)
                    {
                        float t = 10f + 0.05f * idx3;
                        idx3++;
                        p3.Receive(1, ++seq3, 5f, 0f, 0f, 0f, t, t);
                    }
                };
                feed3(10.5f);
                for (int k = 0; k < 30; k++)
                {
                    float t3 = 10f + (k + 1) / 60f;
                    feed3(t3);
                    p3.Step(t3, 1f / 60f);
                }
                float now3 = 10f + 30f / 60f;
                feed3(now3 + 0.1f);
                float beforeStatic = s3.projectile.transform.position.x;
                p3.Step(now3 + 0.1f, 0.1f);
                float staticStep = s3.projectile.transform.position.x - beforeStatic;
                Console.WriteLine("INFO O7 staticLongFrameStep=" + staticStep.ToString("F6"));
                Require(Math.Abs(staticStep) <= 1e-3f, "O7 static replica moved on a long frame: " + staticStep);

                // O8：连续长帧=帧率阶跃不拆。第 1 帧 split cap；第 2 帧 frameRateStep 清拆分 => legacy 0.106167（>cap、≤0.14）。
                now += 0.05f;
                feed(now);
                float beforeStep1 = s.projectile.transform.position.x;
                p.Step(now, 0.05f);
                float frameRateFirst = s.projectile.transform.position.x - beforeStep1;
                Require(Math.Abs(frameRateFirst - cap) <= 5e-4f,
                    "O8 first short long-frame did not use split cap: " + frameRateFirst);
                now += 0.05f;
                feed(now);
                float beforeStep2 = s.projectile.transform.position.x;
                p.Step(now, 0.05f);
                float frameRateSecond = s.projectile.transform.position.x - beforeStep2;
                Console.WriteLine("INFO O8 secondLongFrameStep=" + frameRateSecond.ToString("F6"));
                Require(frameRateSecond > cap + 1e-3f && frameRateSecond <= 0.14f + 1e-3f,
                    "O8 frame-rate-step frame was clamped by the old split budget: " + frameRateSecond);
                Require(Math.Abs(frameRateSecond - 0.106167f) <= 2e-3f,
                    "O8 frame-rate-step legacy value mismatch: " + frameRateSecond);
                for (int k = 0; k < 30; k++)
                {
                    now += 1f / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                }
                now += 0.1f;
                feed(now);
                float beforeEpisode = s.projectile.transform.position.x;
                p.Step(now, 0.1f);
                float episodeStep = s.projectile.transform.position.x - beforeEpisode;
                Console.WriteLine("INFO O8 postEpisodeLongFrameStep=" + episodeStep.ToString("F6"));
                Require(Math.Abs(episodeStep - cap) <= 5e-4f,
                    "O8 split budget was not rebuilt after the frame-rate-step episode: " + episodeStep);
            });

            // #279b O9：31-40ms 灰区样本不得进入预算（红/绿判别；momus OFFLINE-TEST-DRAFT-279B）。
            // 预热 60 帧常态步长 1.4/60 填满 12 槽；灰帧 dt=0.033s（0.030<dt<=0.04）天然步长=1.4*0.033=0.0462，
            // legacyLimit=2*1.4*0.033=0.0924 不咬合；旧采样(dt<=0.04)把它当 N_max => cap_old=1.05*0.0462=0.04851
            // > gate=1.5*normalStep=0.035；新采样(SplitNormalMin..Max=0.004..0.030)排除它 =>
            // 长帧 cap 仍=1.45*normalStep=0.0338333。
            Case("long-frame-gray-zone-not-in-budget", delegate {
                const float normalStep = 1.4f / 60f;
                const float grayDt = 0.033f;
                const float cap = 1.45f * normalStep;
                const float gate = 1.5f * normalStep;
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                uint seqNo = 0;
                int sampleIndex = 0;
                System.Action<float> feed = delegate(float until)
                {
                    while (10f + 0.05f * sampleIndex <= until)
                    {
                        float t = 10f + 0.05f * sampleIndex;
                        sampleIndex++;
                        p.Receive(1, ++seqNo, 1.4f * (t - 10f), 0f, 0f, 0f, t, t);
                    }
                };
                feed(10.5f);
                float now = 0f;
                for (int i = 0; i < 60; i++)
                {
                    now = 10.1f + i / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                }
                // 灰区帧：game dt=0.033（<0.04 不触发；>0.030 不入环）。
                now += grayDt;
                feed(now);
                float beforeGray = s.projectile.transform.position.x;
                p.Step(now, grayDt);
                float grayStep = s.projectile.transform.position.x - beforeGray;
                Console.WriteLine("INFO O9 grayRingStep=" + grayStep.ToString("F6")
                    + " capFix=" + cap.ToString("F6")
                    + " capOldIfSampled=" + (1.05f * 1.4f * grayDt).ToString("F6")
                    + " gate=" + gate.ToString("F6"));
                Require(Math.Abs(grayStep - 1.4f * grayDt) <= 1e-3f,
                    "O9 gray-zone frame was clamped although dt<0.04: " + grayStep);
                // 真长帧：cap 必须仍是 1.45*normalStep（灰区样本未进环），且 <= gate。
                now += 0.1f;
                feed(now);
                float beforeLong = s.projectile.transform.position.x;
                p.Step(now, 0.1f);
                float longStep = s.projectile.transform.position.x - beforeLong;
                Console.WriteLine("INFO O9 longFrameStep=" + longStep.ToString("F6"));
                Require(Math.Abs(longStep - cap) <= 5e-4f,
                    "O9 gray-zone sample leaked into split budget (cap differs from 1.45*normalStep): " + longStep);
                Require(longStep <= gate + 1e-4f, "O9 long-frame step above PREREG P1 gate.");
            });

            // #279b O10：产品采样窗口上界外（dt=0.031）的灰样本也不入环。
            // 1.4*0.031=0.0434；旧若收 => cap_old=1.05*0.0434=0.04557；修复 => cap=0.0338333。
            Case("long-frame-gray-upper-bound-not-in-budget", delegate {
                const float normalStep = 1.4f / 60f;
                const float grayDt = 0.031f;
                const float cap = 1.45f * normalStep;
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                uint seqNo = 0;
                int sampleIndex = 0;
                System.Action<float> feed = delegate(float until)
                {
                    while (10f + 0.05f * sampleIndex <= until)
                    {
                        float t = 10f + 0.05f * sampleIndex;
                        sampleIndex++;
                        p.Receive(1, ++seqNo, 1.4f * (t - 10f), 0f, 0f, 0f, t, t);
                    }
                };
                feed(10.5f);
                float now = 0f;
                for (int i = 0; i < 60; i++)
                {
                    now = 10.1f + i / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                }
                now += grayDt;
                feed(now);
                p.Step(now, grayDt);
                now += 0.1f;
                feed(now);
                float beforeLong = s.projectile.transform.position.x;
                p.Step(now, 0.1f);
                float longStep = s.projectile.transform.position.x - beforeLong;
                Console.WriteLine("INFO O10 upperBoundLongFrameStep=" + longStep.ToString("F6")
                    + " capFix=" + cap.ToString("F6")
                    + " capOldIfSampled=" + (1.05f * 1.4f * grayDt).ToString("F6"));
                Require(Math.Abs(longStep - cap) <= 5e-4f,
                    "O10 dt=0.031 gray sample leaked into split budget: " + longStep);
            });

            // #279b O11（下界 4ms，行为可观测版）：dt<0.004 的亚毫帧不得进入 4-30ms 常态环。
            // 数学（产品 NormalStepMedian 取上中位数 scratch[n/2]，n=12 => index 6 = 第 7 小）：
            //   预热 60 帧后环满 12 个 0.0233333；随后连续 8 帧 dt=0.003（step=1.4*0.003=0.0042）。
            //   旧无下界规则收 8 个小样本 => 环=8*0.0042+4*0.0233333，index6=0.0042，
            //     cap_old=max(1.45*0.0042, 1.05*0.0233333, 0.02)=max(0.00609,0.0245,0.02)=0.0245；
            //   修复排除小样本 => 环=12*0.0233333，cap_fix=1.45*0.0233333=0.0338333。
            // 为什么不是 6 帧：6 小+6 大时 index6=0.0233333（上中位数），cap 与修复值相同、不可判；
            //   必须 >=7 个小样本才移动产品中位数，取 8 帧留边界余量。
            Case("long-frame-sub-4ms-not-in-ring", delegate {
                const float normalStep = 1.4f / 60f;
                const float cap = 1.45f * normalStep;
                const float tinyDt = 0.003f;
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                NetworkProjectile s = p.Replica(1);
                uint seqNo = 0;
                int sampleIndex = 0;
                System.Action<float> feed = delegate(float until)
                {
                    while (10f + 0.05f * sampleIndex <= until)
                    {
                        float t = 10f + 0.05f * sampleIndex;
                        sampleIndex++;
                        p.Receive(1, ++seqNo, 1.4f * (t - 10f), 0f, 0f, 0f, t, t);
                    }
                };
                feed(10.5f);
                float now = 0f;
                for (int i = 0; i < 60; i++)
                {
                    now = 10.1f + i / 60f;
                    feed(now);
                    p.Step(now, 1f / 60f);
                }
                for (int i = 0; i < 8; i++)
                {
                    now += tinyDt;
                    feed(now);
                    p.Step(now, tinyDt);
                }
                now += 0.1f;
                feed(now);
                float beforeLong = s.projectile.transform.position.x;
                p.Step(now, 0.1f);
                float longStep = s.projectile.transform.position.x - beforeLong;
                float tinyStep = 1.4f * tinyDt;
                float capOld = 1.45f * tinyStep;
                float peakOld = 1.05f * normalStep;
                if (peakOld > capOld) capOld = peakOld;
                if (capOld < 0.02f) capOld = 0.02f;
                Console.WriteLine("INFO O11 longFrameStep=" + longStep.ToString("F6")
                    + " capFix=" + cap.ToString("F6")
                    + " capOldNoLowerBound=" + capOld.ToString("F6")
                    + " tinyStep=" + tinyStep.ToString("F6"));
                Require(Math.Abs(longStep - cap) <= 5e-4f,
                    "O11 sub-4ms samples polluted the normal-step ring: " + longStep);
                Require(capOld <= cap - 5e-3f,
                    "O11 construction cannot distinguish old-no-lower-bound cap from fixed cap.");
            });
            if (listCases) return 0;
            if (checks == 0) { Console.WriteLine("Unknown case: " + selectedCase); return 2; }
            Console.WriteLine("PROJECTILE_MOTION checks=" + checks + " failures=" + failures + " unity=0 case=" + selectedCase);
            return failures == 0 ? 0 : 1;
        }
    }
}
