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
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 ClampMagnitude(Vector2 value, float limit)
        { return value.magnitude > limit ? value * (limit / value.magnitude) : value; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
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
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Clamp(float value, float min, float max)
        { return Math.Max(min, Math.Min(max, value)); }
        public static int Clamp(int value, int min, int max)
        { return Math.Max(min, Math.Min(max, value)); }
    }
}

[Flags]
public enum CoreDamageTypes { None = 0, Poison = 1 }
public class GameActor { }
public sealed class PlayerController : GameActor { }
public sealed class SpeculativeRigidbody
{
    public Vector2 Velocity;
    public bool enabled = true;
    public int reinitializations;
    public void Reinitialize() { reinitializations++; }
}
public sealed class ProjectileData { public float damage; }
public sealed class SpriteCollection { public object[] spriteDefinitions = new object[8]; }
public sealed class Sprite
{
    public SpriteCollection Collection = new SpriteCollection();
    public int spriteId;
    public Vector3 scale = new Vector3(1f, 1f, 1f);
    public bool FlipX, FlipY;
}
public sealed class CustomTrailRenderer
{
    public float lifeTime;
    public bool emit;
}
public sealed class ProjectileTrailRendererController
{
    private bool isStopping;
    public CustomTrailRenderer customTrailRenderer;
}
public sealed class Projectile
{
    public readonly GameObject gameObject = new GameObject();
    public readonly Transform transform = new Transform();
    public readonly ProjectileData baseData = new ProjectileData();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Sprite sprite = new Sprite();
    public ProjectileTrailRendererController TrailRendererController;
    public GameActor Owner;
    public SpeculativeRigidbody Shooter;
    public CoreDamageTypes damageTypes;
    public bool IsBlackBullet, collidesWithPlayer = true, collidesWithEnemies;
    public int collisionMaskUpdates;
    public void UpdateCollisionMask() { collisionMaskUpdates++; }
    public void BecomeBlackBullet() { IsBlackBullet = true; }
    public void ReturnFromBlackBullet() { IsBlackBullet = false; }
}
public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool hosting, IsClient;
        private long pendingProjectileTemplateDrops, pendingProjectileOverflowDrops;
        private long pendingProjectileTemplateRetries, trapBulletIndexMisses;
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly List<NetworkProjectile> published = new List<NetworkProjectile>();
        private static int checks, failed;

        private void LogTrapAuthority() { }
        // This legacy authority fixture does not create Meduzi presentation entries.
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }
        // This legacy sample fixture does not construct a host native-call lease.
        private bool HostReflectionAllowsUpdate(Projectile p) { return true; }
        private void ApplyProjectileReflectionComponents(NetworkProjectile state)
        {
#if REFLECTION_REPLICA_STATE
            Require(state.reflection == null, "Legacy before-authority fixture unexpectedly acquired a replica result.");
#endif
        }
        private bool CanCreateEnemyDummies() { return true; }
        private Projectile ResolveProjectilePrefab(NetworkProjectile state, object owner)
        { throw new InvalidOperationException("Template resolution is outside this fixture."); }
        private bool CreateRemoteProjectile(NetworkProjectile state)
        { throw new InvalidOperationException("Native creation is outside this fixture."); }
        private void CaptureEnemyProjectile(Projectile projectile)
        { throw new InvalidOperationException("Native capture is outside this fixture."); }
        private void RemoveHostProjectile(uint id)
        { throw new InvalidOperationException("Native terminal production is outside this fixture."); }
        private void DestroyRemoteProjectile(uint id, bool removed)
        { throw new InvalidOperationException("Native destruction is outside this fixture."); }
        // #248 F13 (a2)：产品 #246 把 sourceMillis 传入分包（13 行签名后 4 参）；本夹具只观察发布边界。
        private void BroadcastProjectileChunk(List<NetworkProjectile> states, int start, int count,
            uint sourceMillis)
        { for (int i = start; i < start + count; i++) published.Add(states[i]); }

        // #248 F13 (a2) 最小桩：抽取的 host 发送成员引用下列 #246/#248 产品成员；本夹具不复制
        // 产品实现，权威断言仍走抽取的 TickProjectileSync/ReadHostProjectile 真实成员。
        private const int MaxProjectileSnapshotRecords = 22;
        private bool birthGroupScanCapture;
        private uint SourceMillisNow() { return 0u; }
        private void AdvanceReplicaPresentationClock() { }
        private void SourceClockDiagLog() { }
        private void BirthGroupDiagLog() { }
        private bool FlushBirthGroupBatch(bool fallback) { return true; }
        private void TickRemoteProjectiles() { }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Near(float actual, float expected, string label)
        {
            Require(Math.Abs(actual - expected) < 0.0001f,
                label + ": actual=" + actual + " expected=" + expected);
        }
        private static void Case(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception error)
            {
                failed++;
                Console.WriteLine("FAIL " + name + ": " + error.Message);
            }
        }
        private static EtgMultiplayerPlugin NewPlugin(bool client)
        {
            Time.unscaledTime = 10f;
            StaticReferenceManager.AllProjectiles.Clear();
            Instance = new EtgMultiplayerPlugin { hosting = !client, IsClient = client };
            return Instance;
        }
        private static NetworkProjectile Incoming(EtgMultiplayerPlugin plugin, float age)
        {
            Projectile projectile = new Projectile { Owner = new GameActor() };
            projectile.Shooter = new SpeculativeRigidbody();
            projectile.baseData.damage = 1f;
            projectile.specRigidbody.Velocity = new Vector2(10f, 0f);
            NetworkProjectile state = new NetworkProjectile {
                id = 7, owner = 42, projectile = projectile, damage = 1f,
                velocity = new Vector2(10f, 0f), flags = 2, scale = Vector2.one,
                lastPacket = Time.unscaledTime - age
            };
            if (plugin.IsClient)
            {
                plugin.remoteProjectiles.Add(state.id, state);
                plugin.remoteProjectileIds.Add(projectile, state.id);
            }
            else
            {
                plugin.hostProjectiles.Add(state.id, state);
                plugin.hostProjectileIds.Add(projectile, state.id);
            }
            return state;
        }

        // Explicit post-reflection state, not an implementation of the native reflector.
        private static void ReflectedStateFixture(Projectile projectile)
        {
            projectile.Owner = new PlayerController();
            projectile.Shooter = new SpeculativeRigidbody();
            projectile.specRigidbody.Velocity = new Vector2(-15f, 0f);
            projectile.baseData.damage = 15f;
            projectile.damageTypes = CoreDamageTypes.Poison;
            projectile.collidesWithPlayer = false;
            projectile.collidesWithEnemies = true;
            projectile.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
            projectile.sprite.scale = new Vector3(1.5f, 1.5f, 1f);
            projectile.sprite.spriteId = 3;
        }

        private static void Controls()
        {
            Case("standalone-update-remains-native", delegate {
                Instance = null;
                Require(NetworkProjectileUpdate(new Projectile()), "Standalone Update was blocked.");
            });
            Case("world-replica-update-is-network-driven", delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, 0f);
                Require(!NetworkProjectileUpdate(state.projectile), "Replica Update unexpectedly ran.");
                Require(NetworkProjectileUpdate(new Projectile()), "Unregistered projectile Update was blocked.");
            });
            Case("ordinary-world-frame-keeps-incoming-state", delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, 0f);
                p.TickProjectileSync(0.05f);
                Near(state.projectile.specRigidbody.Velocity.x, 10f, "velocity");
                Near(state.projectile.baseData.damage, 1f, "damage");
                Require(state.projectile.collidesWithPlayer, "Incoming player collision was lost.");
            });
            Case("host-reflection-read-carries-native-result", delegate {
                EtgMultiplayerPlugin p = NewPlugin(false);
                NetworkProjectile state = Incoming(p, 0f);
                ReflectedStateFixture(state.projectile);
                p.ReadHostProjectile(state);
                Near(state.velocity.x, -15f, "velocity");
                Near(state.damage, 15f, "damage");
                Near(state.scale.x, 1.5f, "scale");
                Near(state.angle, 180f, "angle");
                Require(state.damageTypes == CoreDamageTypes.Poison && (state.flags & 2) == 0
                    && state.spriteId == 3 && state.owner == 42,
                    "Reflected values or stable resource descriptor were lost.");
            });
            Case("host-tick-publishes-reflected-state", delegate {
                EtgMultiplayerPlugin p = NewPlugin(false);
                NetworkProjectile state = Incoming(p, 0f);
                ReflectedStateFixture(state.projectile);
                p.TickProjectileSync(0.05f);
                Require(p.published.Count == 1 && p.published[0].id == state.id, "Wrong publication.");
                Near(p.published[0].velocity.x, -15f, "published velocity");
                Near(p.published[0].damage, 15f, "published damage");
                Require((p.published[0].flags & 2) == 0, "Published player collision remained enabled.");
            });
            Case("authoritative-reflection-frame-converges", delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, 0f);
                state.velocity = new Vector2(-15f, 0f);
                state.damage = 15f;
                state.damageTypes = CoreDamageTypes.Poison;
                state.flags = 0;
                state.scale = new Vector2(1.5f, 1.5f);
                state.spriteId = 3;
                state.angle = 180f;
                p.TickProjectileSync(0.05f);
                Near(state.projectile.specRigidbody.Velocity.x, -15f, "velocity");
                Near(state.projectile.baseData.damage, 15f, "damage");
                Near(state.projectile.sprite.scale.x, 1.5f, "scale");
                Require(!state.projectile.collidesWithPlayer, "Reflected player collision was lost.");
            });
        }

        private static void ReflectionBeforeAuthorityResult(float age, string suffix)
        {
            Case("client-reflection-velocity-before-result-" + suffix, delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, age);
                ReflectedStateFixture(state.projectile);
                p.TickProjectileSync(0.05f);
                Require(state.projectile.specRigidbody.Velocity.x < 0f,
                    "Pre-reflection sample reversed the reflected velocity: "
                    + state.projectile.specRigidbody.Velocity.x);
            });
            Case("client-reflection-damage-before-result-" + suffix, delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, age);
                ReflectedStateFixture(state.projectile);
                p.TickProjectileSync(0.05f);
                Near(state.projectile.baseData.damage, 15f, "reflected damage");
                Require(state.projectile.damageTypes == CoreDamageTypes.Poison, "Reflected damage type was lost.");
            });
            Case("client-reflection-collision-before-result-" + suffix, delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, age);
                ReflectedStateFixture(state.projectile);
                p.TickProjectileSync(0.05f);
                Require(!state.projectile.collidesWithPlayer,
                    "Pre-reflection sample re-enabled player collision with a player Owner.");
            });
            Case("client-reflection-scale-before-result-" + suffix, delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, age);
                ReflectedStateFixture(state.projectile);
                p.TickProjectileSync(0.05f);
                Near(state.projectile.sprite.scale.x, 1.5f, "reflected scale");
            });
            Case("client-reflection-presentation-before-result-" + suffix, delegate {
                EtgMultiplayerPlugin p = NewPlugin(true);
                NetworkProjectile state = Incoming(p, age);
                ReflectedStateFixture(state.projectile);
                p.TickProjectileSync(0.05f);
                Near(state.projectile.transform.eulerAngles.z, 180f, "reflected angle");
                Require(state.projectile.sprite.spriteId == 3, "Reflected sprite was lost.");
            });
        }

        public static int Main()
        {
            Controls();
            ReflectionBeforeAuthorityResult(0f, "same-tick");
            ReflectionBeforeAuthorityResult(0.1f, "packet-gap");
            Console.WriteLine("REFLECTION_AUTHORITY_CHECKS=" + checks + " FAIL=" + failed
                + " UNITY=0 NATIVE_REFLECTION=0 HARMONY=0");
            return failed == 0 ? 0 : 1;
        }
    }
}
