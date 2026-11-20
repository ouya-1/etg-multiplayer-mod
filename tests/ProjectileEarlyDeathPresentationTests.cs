using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector3 ToVector3ZUp(float height = 0f) { return new Vector3(x, y, height); }
        public float ToAngle() { return 0f; }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { angle = z }; }
    }
    public sealed class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public GameObject gameObject;
        public Transform Find(string name) { throw new NotSupportedException("Scorch is outside this suite."); }
    }
    public sealed class GameObject
    {
        public Transform transform = new Transform();
        public BraveBehaviour behaviour;
        public GameObject(string name = "") { }
        public T GetComponent<T>() where T : class { return behaviour as T; }
        public T[] GetComponentsInChildren<T>() { throw new NotSupportedException("Explosion is outside this suite."); }
        public void SetLayerRecursively(int layer) { throw new NotSupportedException("Scorch is outside this suite."); }
    }
    public static class Mathf
    {
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float Abs(float value) { return Math.Abs(value); }
    }
    public static class Random { public static float value = 0.5f; }
    public static class LayerMask { public static int NameToLayer(string name) { throw new NotSupportedException(); } }
    public static class Object { public static void Destroy(GameObject target, float delay) { throw new NotSupportedException(); } }
}
public sealed class Sprite { public bool FlipX, FlipY; public float HeightOffGround; }
public sealed class DebrisObject
{
    public int triggers;
    public void Trigger(Vector3 velocity, float height) { triggers++; }
}
public sealed class BraveBehaviour { public Sprite sprite = new Sprite(); public DebrisObject debris = new DebrisObject(); }
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter, Velocity; }
public sealed class Projectile
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
    public Sprite sprite = new Sprite();
    public HitEffectHandler hitEffects = new HitEffectHandler();
    public bool SuppressHitEffects;
    public T GetComponent<T>() where T : class { throw new NotSupportedException("Explosion is outside this suite."); }
}
public sealed class HitEffectHandler
{
    public GameObject overrideEarlyDeathVfx, overrideMidairDeathVFX;
    public bool suppressMidairDeathVfx, alwaysUseMidair, midairInheritsRotation, midairInheritsFlip,
        midairInheritsVelocity, suppressHitEffectsIfOffscreen, HasProjectileDeathVFX;
    public int overrideMidairZHeight = -1;
    public int fallbackCalls, deathCalls;
    public Vector3 fallbackPosition;
    public Vector2 fallbackVelocity;
    public void HandleTileMapImpactVertical(Vector3 position, float height, float rotation, Vector2 normal,
        Vector2 velocity, bool death)
    {
        fallbackCalls++;
        fallbackPosition = position;
        fallbackVelocity = velocity;
        if (death) throw new NotSupportedException("Collision is outside this suite.");
    }
    public void HandleTileMapImpactHorizontal(Vector3 position, float rotation, Vector2 normal, Vector2 velocity, bool death)
    { throw new NotSupportedException("Collision is outside this suite."); }
    public void HandleEnemyImpact(Vector3 position, float height, object actor, Vector2 normal, Vector2 velocity, bool death)
    { throw new NotSupportedException("Collision is outside this suite."); }
    public void HandleProjectileDeathVFX(Vector3 position, float height, object actor, Vector2 normal, Vector2 velocity)
    { deathCalls++; }
}
public static class SpawnManager
{
    public static readonly List<GameObject> sources = new List<GameObject>();
    public static Vector3 position;
    public static Quaternion rotation;
    public static GameObject visual;
    public static GameObject SpawnVFX(GameObject source, Vector3 at, Quaternion facing)
    {
        sources.Add(source);
        position = at;
        rotation = facing;
        return visual;
    }
}
public sealed class ExplosionData { public bool useDefaultExplosion, rotateEffectToNormal, playDefaultSFX; public GameObject effect; }
public sealed class ExplosiveModifier { public bool doExplosion; public ExplosionData explosionData; }
public sealed class ExplosionDebrisLauncher
{
    public void Launch() { throw new NotSupportedException(); }
    public void Launch(Vector2 normal) { throw new NotSupportedException(); }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon;
}
public sealed class Dungeon { public SharedSettings sharedSettingsPrefab; }
public sealed class SharedSettings { public ExplosionData DefaultExplosionData; }
public static class AkSoundEngine
{
    public static void PostEvent(string name, GameObject target) { throw new NotSupportedException(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile
        {
            public RemoteProjectileCollision terminalCollision;
            public RemoteProjectileExplosion terminalExplosion;
        }
        private sealed class RemoteProjectileCollision
        {
            public float normalX, normalY;
            public Vector2 Contact;
        }
        private sealed class RemoteProjectileExplosion { public Vector2 position, sourceNormal; }
        private readonly Dictionary<Projectile, uint> remoteProjectilePresentationIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private sealed class AssertionFailure : Exception { internal AssertionFailure(string message) : base(message) { } }
        private static int cases, failures, errors;
        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }
        private static void Case(string name, Action action)
        {
            cases++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }

        public static int RunPresentationCases()
        {
            foreach (string route in new[] { "terminal", "direct" })
            {
                foreach (string mode in new[] { "early", "early-suppressed", "ordinary", "ordinary-suppressed",
                    "early-missing", "early-missing-suppressed", "fallback", "early-fallback", "always-midair",
                    "no-effects", "early-bit-only", "no-bits", "death-only" })
                {
                    if (route == "direct" && (mode == "early-bit-only" || mode == "no-bits" || mode == "death-only")) continue;
                    Case("presentation-" + route + "-" + mode, delegate {
                        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                        Projectile projectile = new Projectile();
                        projectile.transform.position = new Vector3(3f, 5f, -1f);
                        projectile.transform.rotation = Quaternion.Euler(0f, 0f, 37f);
                        projectile.specRigidbody.Velocity = new Vector2(7f, 9f);
                        projectile.sprite.FlipX = true;
                        HitEffectHandler effects = projectile.hitEffects;
                        GameObject earlyVisual = new GameObject("early");
                        GameObject ordinaryVisual = new GameObject("ordinary");
                        effects.overrideEarlyDeathVfx = earlyVisual;
                        effects.overrideMidairDeathVFX = ordinaryVisual;
                        effects.midairInheritsRotation = true;
                        effects.midairInheritsFlip = true;
                        effects.overrideMidairZHeight = 4;
                        effects.HasProjectileDeathVFX = true;
                        effects.suppressMidairDeathVfx = mode.Contains("suppressed");
                        bool early = mode.StartsWith("early");
                        if (mode.StartsWith("early-missing") || mode == "early-fallback") effects.overrideEarlyDeathVfx = null;
                        if (mode == "fallback" || mode == "early-fallback" || mode == "always-midair")
                            effects.overrideMidairDeathVFX = null;
                        effects.alwaysUseMidair = mode == "always-midair";
                        if (mode == "no-effects") projectile.hitEffects = null;
                        byte bits = (byte)(early ? 130 : 2);
                        bool enabled = mode != "early-bit-only" && mode != "no-bits" && mode != "death-only";
                        if (mode == "early-bit-only") bits = 128;
                        if (mode == "no-bits") bits = 0;
                        if (mode == "death-only") bits = 4;
                        SpawnManager.sources.Clear();
                        SpawnManager.visual = new GameObject { behaviour = new BraveBehaviour() };
                        if (route == "terminal") plugin.ReplayRemoteProjectileTerminal(projectile, bits);
                        else if (enabled)
                        {
                            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("ReplayRemoteProjectileMidair",
                                BindingFlags.NonPublic | BindingFlags.Instance);
                            method.Invoke(plugin, method.GetParameters().Length == 2
                                ? new object[] { projectile, early } : new object[] { projectile });
                        }
                        bool spawnEarly = enabled && (mode == "early" || mode == "early-suppressed");
                        bool spawnOrdinary = mode == "ordinary" || mode == "early-missing" || mode == "always-midair";
                        bool fallback = mode == "fallback" || mode == "early-fallback";
                        Require(SpawnManager.sources.Count == (spawnEarly || spawnOrdinary ? 1 : 0),
                            "Midair selection produced the wrong spawn count.");
                        if (spawnEarly || spawnOrdinary)
                        {
                            Require(ReferenceEquals(SpawnManager.sources[0], spawnEarly ? earlyVisual
                                : mode == "always-midair" ? null : ordinaryVisual), "Midair selection chose the wrong prefab.");
                            Require(SpawnManager.position.x == 3f && SpawnManager.position.y == 5f && SpawnManager.position.z == -1f,
                                "Midair spawn lost projectile position.");
                            Require(SpawnManager.rotation.angle == (spawnEarly ? 0f : 37f), "Midair spawn chose the wrong rotation.");
                            BraveBehaviour visual = SpawnManager.visual.behaviour;
                            Require(visual.sprite.FlipX == !spawnEarly && !visual.sprite.FlipY
                                && visual.sprite.HeightOffGround == (spawnEarly ? 0f : 4f)
                                && visual.debris.triggers == (spawnEarly ? 0 : 1), "Midair branch applied the wrong visual tail.");
                        }
                        Require(effects.fallbackCalls == (fallback ? 1 : 0), "Midair fallback count changed.");
                        if (fallback) Require(effects.fallbackPosition.x == 3f && effects.fallbackPosition.z == -1f
                            && effects.fallbackVelocity.x == 7f && effects.fallbackVelocity.y == 9f, "Fallback arguments changed.");
                        Require(effects.deathCalls == (route == "terminal" && mode == "death-only" ? 1 : 0),
                            "Early bit unexpectedly replayed projectile death VFX.");
                    });
                }
            }
            Console.WriteLine("EARLY_PRESENTATION cases=" + cases + " failures=" + failures + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
public static class ProjectileEarlyDeathPresentationTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunPresentationCases(); }
}
