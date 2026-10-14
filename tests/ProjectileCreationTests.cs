using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Complete product members and governor are compiled unchanged. Native objects,
// prefab resolution and the shared monotonic clock are controlled boundaries.
namespace System.Diagnostics
{
    public static class Stopwatch
    {
        public const long Frequency = 1000000;
        public static long Ticks;
        public static long GetTimestamp() { return Ticks; }
        public static double Milliseconds { get { return Ticks / 1000.0; } }
        public static void Advance(double ms) { Ticks += (long)Math.Round(ms * 1000); }
    }
}
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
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
        public Quaternion rotation { set { eulerAngles = value.angles; } }
    }
    public class MonoBehaviour { public bool enabled = true; }
    public sealed class GameObject
    {
        public bool activeInHierarchy = true;
        public Projectile projectile;
        public readonly MonoBehaviour other = new MonoBehaviour();
        public T GetComponent<T>() where T : class { return projectile as T; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class
        { return (T[])(object)new MonoBehaviour[] { projectile, projectile.specRigidbody, projectile.sprite, other }; }
    }
    public static class Object
    {
        public static int destroyed;
        public static void Destroy(GameObject value) { value.activeInHierarchy = false; destroyed++; }
    }
    public static class Time { public static float unscaledTime; }
}
public static class BraveTime { public static float DeltaTime = 1f / 60; }
public enum CoreDamageTypes { None, Poison }
public static class CollisionLayer
{
    public const int HighObstacle = 1, LowObstacle = 2, EnemyCollider = 3, EnemyHitBox = 4;
}
public static class CollisionMask { public static int LayerToMask(params int[] values) { return 123; } }
public sealed class SpeculativeRigidbody : MonoBehaviour
{
    public Vector2 Velocity;
    public bool CollideWithTileMap = true;
    public int reinitializations, ignoredLayers;
    public void Reinitialize() { reinitializations++; }
    public void AddCollisionLayerIgnoreOverride(int layers) { ignoredLayers = layers; }
}
public sealed class SpriteCollection { public int[] spriteDefinitions = new int[8]; }
public class tk2dBaseSprite : MonoBehaviour
{
    public SpriteCollection Collection = new SpriteCollection();
    public int spriteId;
    public Vector3 scale;
    public bool FlipX, FlipY;
}
public sealed class ProjectileData { public float damage, range, speed; }
public sealed class Projectile : MonoBehaviour
{
    public readonly Transform transform = new Transform();
    public readonly GameObject gameObject;
    public readonly ProjectileData baseData = new ProjectileData();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly tk2dBaseSprite sprite = new tk2dBaseSprite();
    public object Owner, Shooter;
    public CoreDamageTypes damageTypes;
    public bool IsBlackBullet, collidesWithPlayer, collidesWithEnemies = true, collidesWithProjectiles = true;
    public int collisionMaskUpdates, starts;
    public Projectile() { gameObject = new GameObject { projectile = this }; }
    public void Start()
    {
        starts++;
        if (SpawnManager.mode == 3) throw new InvalidOperationException("native Start fixture failure");
    }
    public void UpdateCollisionMask() { collisionMaskUpdates++; }
    public void BecomeBlackBullet() { IsBlackBullet = true; }
    public void ReturnFromBlackBullet() { IsBlackBullet = false; }
}
public sealed class AIActor { public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public static class SpawnManager
{
    public static int mode;
    public static double costMs = .05;
    public static readonly List<Projectile> spawned = new List<Projectile>();
    public static GameObject SpawnProjectile(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    {
        System.Diagnostics.Stopwatch.Advance(costMs);
        if (mode == 1) return null;
        if (mode == 2) throw new InvalidOperationException("native spawn fixture failure");
        Projectile projectile = new Projectile();
        projectile.transform.position = position;
        projectile.transform.rotation = rotation;
        spawned.Add(projectile);
        return projectile.gameObject;
    }
}
namespace EtgMultiplayer
{
    public sealed class ProjectileReflectionReplicaState { }
    public sealed class ProjectileReflectionLeaseLookup { }
    public sealed class ProjectileReflectionMessageDelivery { }
    public partial class EtgMultiplayerPlugin
    {
        private struct ProjectileResourceKey { }
        private sealed class EnemyState { public AIActor actor = new AIActor(); }
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<ProjectileResourceKey, Projectile> enemyBulletTemplates =
            new Dictionary<ProjectileResourceKey, Projectile>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly Projectile prefab = new Projectile();
        private bool worldReady = true;
        private long pendingProjectileTemplateDrops, pendingProjectileOverflowDrops, pendingProjectileTemplateRetries;
        private long trapBulletIndexMisses, deadOwnerBulletSpawns, clientTrapReplicas, projectileCreationFailures;
        private float trapAuthoritySeenAt;
        private static int checks, failures;
        private static string selected = "all";
        private bool CanCreateEnemyDummies() { return worldReady; }
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void ProfileEntityRecords(int count) { }
        private Projectile ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state.template == 99 || (state.template == 98 && (owner == null || owner.actor == null)) ||
                (state.template == 97 && owner != null && owner.actor != null)) return null;
            return prefab;
        }
        private bool ResolveResourceKey(NetworkProjectile state, out ProjectileResourceKey key)
        { key = new ProjectileResourceKey(); return false; }
        private void RememberBulletTemplate(NetworkProjectile state, Projectile value) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void ApplyProjectileReflectionComponents(NetworkProjectile state) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void WatchProjectile(Projectile projectile) { }
        private void PerfDangerSpawn(double ms) { }
        private void PerfRemoteProjectileSpawn() { }
        private void PerfDangerTerminal(double ms) { }
        private void LogBoth(string text) { }

        private static EtgMultiplayerPlugin Fresh()
        {
            SpawnManager.mode = 0;
            SpawnManager.costMs = .05;
            SpawnManager.spawned.Clear();
            UnityEngine.Object.destroyed = 0;
            System.Diagnostics.Stopwatch.Ticks = 10000000;
            Time.unscaledTime = 10;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.enemyStates[1] = new EnemyState();
            return plugin;
        }
        private void Begin(int frame = 0)
        {
            System.Diagnostics.Stopwatch.Ticks = 10000000 + frame * 16667;
            Time.unscaledTime = 10 + frame / 60f;
            workGovernor.BeginFrame(System.Diagnostics.Stopwatch.Milliseconds);
            workGovernor.Enter(FrameWorkGovernor.PhaseState, System.Diagnostics.Stopwatch.Milliseconds);
        }
        private void End()
        {
            workGovernor.Exit(System.Diagnostics.Stopwatch.Milliseconds);
            workGovernor.EndFrame(System.Diagnostics.Stopwatch.Milliseconds, 1000.0 / 60);
        }
        private int Depth()
        {
            return (int)typeof(FrameWorkGovernor).GetField("depth",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(workGovernor);
        }
        private NetworkProjectile State(uint id, ushort template = 1)
        {
            return new NetworkProjectile { id = id, owner = 1, template = template, flags = 2,
                position = new Vector3(id, 0, -1), velocity = new Vector2(3, 0), damage = 7,
                damageTypes = CoreDamageTypes.Poison, lastPacket = Time.unscaledTime,
                receivedAt = Time.unscaledTime };
        }
        private void Receive(uint id, uint sequence = 1)
        {
            byte[] packet = new byte[60];
            packet[4] = 0x30;
            packet[6] = 1;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 12, 4);
            packet[16] = 1;
            packet[19] = 2;
            packet[20] = 1;
            Array.Copy(BitConverter.GetBytes((float)id), 0, packet, 24, 4);
            Array.Copy(BitConverter.GetBytes(7f), 0, packet, 40, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, 52, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, 56, 4);
            HandleProjectileSnapshot(packet);
        }
        private static void Check(string name, Action body)
        {
            if (selected != "all" && selected != name) return;
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); }
        }
        private static void Require(bool ok, string detail)
        { if (!ok) throw new InvalidOperationException(detail); }

        public static int Main(string[] args)
        {
            if (args.Length > 0) selected = args[0];
            Check("snapshots-do-not-jump-pending", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[1] = p.State(1);
                p.Begin();
                p.Receive(2);
                Require(SpawnManager.spawned.Count == 0 && p.pendingProjectiles.Count == 2,
                    "snapshot materialized ahead of the pending drain");
            });
            Check("refresh-keeps-original-arrival", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.worldReady = false;
                p.Receive(1);
                Time.unscaledTime = 10.1f;
                p.Receive(1, 2);
                Require(p.pendingProjectiles[1].receivedAt == 10 && p.pendingProjectiles[1].sequence == 2,
                    "refresh reset queue age");
            });
            Check("older-pending-first", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[2] = p.State(2);
                NetworkProjectile old = p.State(1);
                old.receivedAt -= .1f;
                p.pendingProjectiles[1] = old;
                p.Begin();
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count > 0 && SpawnManager.spawned[0].transform.position.x == 1,
                    "dictionary slot order won over arrival order");
            });
            Check("missing-prefix-does-not-starve-ready", delegate {
                EtgMultiplayerPlugin p = Fresh();
                for (uint id = 1; id <= 24; id++) p.pendingProjectiles[id] = p.State(id, 99);
                p.pendingProjectiles[25] = p.State(25);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(p.remoteProjectiles.ContainsKey(25), "ready entry behind 24 missing templates was not considered");
            });
            Check("missing-template-does-not-spend-create-slot", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1, 99)), "missing template created");
                Require(p.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile) == 0,
                    "failed resolution spent a materialization slot");
            });
            Check("live-owner-only-template-enters-pending-drain", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[1] = p.State(1, 98);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(p.remoteProjectiles.ContainsKey(1) && p.pendingProjectiles.Count == 0,
                    "pending preflight ignored the live owner's runtime bullet bank");
            });
            Check("live-owner-miss-can-use-resource-template", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[1] = p.State(1, 97);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(p.remoteProjectiles.ContainsKey(1) && p.pendingProjectiles.Count == 0,
                    "live-owner lookup prevented the existing resource fallback");
            });
            Check("shared-budget-exhausted-before-create", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)) && SpawnManager.spawned.Count == 0,
                    "creation started after the shared burst budget was spent");
            });
            Check("deferred-ownerless-create-is-not-counted-as-spawn", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.enemyStates.Clear();
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)) && p.deadOwnerBulletSpawns == 0,
                    "budget deferral inflated the ownerless spawn counter");
            });
            Check("deferred-replacement-keeps-existing-replica", delegate {
                EtgMultiplayerPlugin p = Fresh();
                NetworkProjectile old = p.State(1);
                old.projectile = new Projectile();
                p.remoteProjectiles[1] = old;
                p.remoteProjectileIds[old.projectile] = 1;
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)) && ReferenceEquals(p.remoteProjectiles[1], old) &&
                    UnityEngine.Object.destroyed == 0, "refused replacement destroyed the existing replica");
            });
            Check("next-frame-rearms-but-closed-frame-refuses", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)), "spent frame granted creation");
                p.End();
                Require(!p.CreateRemoteProjectile(p.State(1)), "closed frame granted creation");
                p.Begin(1);
                Require(p.CreateRemoteProjectile(p.State(1)), "next frame did not rearm creation");
            });
            Check("creation-requires-open-enabled-frame", delegate {
                EtgMultiplayerPlugin p = Fresh();
                Require(!p.CreateRemoteProjectile(p.State(1)), "creation before first frame");
                p.Begin();
                p.End();
                Require(!p.CreateRemoteProjectile(p.State(1)), "unused closed frame granted creation");
                p.Begin(1);
                p.workGovernor.Enabled = false;
                Require(!p.CreateRemoteProjectile(p.State(1)) && SpawnManager.spawned.Count == 0 &&
                    p.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile) == 0,
                    "disabled governor granted or counted creation");
            });
            Check("slow-native-create-stops-batch", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.costMs = 6;
                for (uint id = 1; id <= 12; id++) p.pendingProjectiles[id] = p.State(id);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == 1 && p.pendingProjectiles.Count == 11,
                    "more native work started after one indivisible overrun");
                Require(p.Depth() == 1, "creation phase leaked into caller");
            });
            Check("null-native-create-closes-phase", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.mode = 1;
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1)), "null spawn reported success");
                Require(p.Depth() == 1, "null spawn left a create phase open");
            });
            Check("throwing-native-create-closes-phase", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.mode = 2;
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1)), "throwing spawn reported success");
                Require(p.Depth() == 1 && p.projectileCreationFailures == 1, "spawn exception lost phase/error accounting");
            });
            Check("failed-start-removes-half-created-replica", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.mode = 3;
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1)), "failed Start reported success");
                Require(p.remoteProjectiles.Count == 0 && p.remoteProjectileIds.Count == 0 &&
                    UnityEngine.Object.destroyed == 1 && p.Depth() == 1, "half-created object or timing scope survived");
            });
            Check("terminal-before-create-never-revives", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.worldReady = false;
                p.Receive(1);
                p.DestroyRemoteProjectile(1, true);
                p.worldReady = true;
                p.Begin();
                p.Receive(1, 2);
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == 0 && p.pendingProjectiles.Count == 0 &&
                    p.removedProjectileIds.Contains(1), "late snapshot revived a terminal");
            });
            Check("damage-owner-collision-and-visual-preserved", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                NetworkProjectile state = p.State(1);
                state.flags = 15;
                state.spriteId = 3;
                Require(p.CreateRemoteProjectile(state), "valid replica not created");
                Projectile projectile = state.projectile;
                Require(projectile.baseData.damage == 7 && projectile.damageTypes == CoreDamageTypes.Poison &&
                    ReferenceEquals(projectile.Owner, p.enemyStates[1].actor) &&
                    ReferenceEquals(projectile.Shooter, p.enemyStates[1].actor.specRigidbody) &&
                    projectile.collidesWithPlayer && !projectile.collidesWithEnemies && !projectile.collidesWithProjectiles &&
                    projectile.specRigidbody.enabled && projectile.specRigidbody.reinitializations == 1 &&
                    projectile.IsBlackBullet && projectile.sprite.spriteId == 3 && projectile.sprite.FlipX &&
                    projectile.sprite.FlipY && !projectile.gameObject.other.enabled, "native initialization contract changed");
                Require(p.Depth() == 1, "successful create phase leaked");
            });
            Check("512-cheap-replicas-drain-within-12-model-frames", delegate {
                EtgMultiplayerPlugin p = Fresh();
                for (uint id = 1; id <= 512; id++) p.pendingProjectiles[id] = p.State(id);
                int frames = 0;
                while (p.pendingProjectiles.Count > 0 && frames < 12)
                {
                    p.Begin(frames++);
                    foreach (NetworkProjectile state in p.pendingProjectiles.Values) state.lastPacket = Time.unscaledTime;
                    p.TickRemoteProjectiles();
                    p.End();
                }
                Console.WriteLine("MODEL created=" + p.remoteProjectiles.Count + " frames=" + frames +
                    " nativeCostMs=0.05 peak=" + p.workGovernor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassProjectile) +
                    " maxUnionMs=" + p.workGovernor.MaxUnionMs);
                Require(p.remoteProjectiles.Count == 512 && p.pendingProjectiles.Count == 0,
                    "cheap known-template burst is still constrained by eight replicas per frame");
                Require(p.workGovernor.MaxUnionMs <= FrameWorkGovernor.BurstBudgetMs + .05,
                    "batch escaped the measured shared budget");
            });
            Check("zero-cost-still-has-hard-count-limit", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.costMs = 0;
                int limit = p.workGovernor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile);
                for (uint id = 1; id <= limit + 2; id++) p.pendingProjectiles[id] = p.State(id);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == limit && p.pendingProjectiles.Count == 2,
                    "zero-clock batch lost the count guard");
                p.pendingProjectiles[(uint)(limit + 3)] = p.State((uint)(limit + 3));
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == limit && p.pendingProjectiles.Count == 3,
                    "a repeated drain obtained a second quota in the same frame");
            });
            Console.WriteLine("PROJECTILE_CREATION checks=" + checks + " failures=" + failures);
            return checks == 0 || failures != 0 ? 1 : 0;
        }
    }
}
