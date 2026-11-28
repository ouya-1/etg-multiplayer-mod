using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public sealed class Coroutine { }
    public sealed class SerializeField : Attribute { }
    public sealed class HideInInspector : Attribute { }
    public sealed class ParticleSystem : Component { }
    public sealed class AnimationCurve { public float Evaluate(float time) { return 0; } }
    public partial class MonoBehaviour
    {
        public Coroutine StartCoroutine(IEnumerator iterator) { return FixtureScheduler.Start(iterator); }
    }
    public partial class Object
    {
        public static void Destroy(Object value, float delay) { Destroy(value); }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = !left, rightNull = !right;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
    }
    public partial class Transform
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public Transform Find(string name) { return null; }
    }
    public partial class Component
    {
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class { return new T[0]; }
    }
    public partial class GameObject
    {
        public bool activeSelf = true;
        public GameObject(string name = "fixture", params Type[] types)
        {
            this.name = name; transform.gameObject = this;
            foreach (Type type in types)
            {
                Component component = (Component)Activator.CreateInstance(type); component.gameObject = this; components.Add(component);
            }
        }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class { return new T[0]; }
    }
    public partial struct Vector2
    {
        public static Vector2 up { get { return new Vector2(0, 1); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
        public static float Dot(Vector2 left, Vector2 right) { return left.x * right.x + left.y * right.y; }
        public static Vector2 operator *(float scale, Vector2 value) { return value * scale; }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public partial struct Vector3 { public Vector3 WithZ(float value) { return new Vector3(x, y, value); } }
}
public sealed partial class CollisionData { public Vector2 Contact; }
public sealed class ScreenShakeSettings { }
public sealed class ExplosionRadiusDefiner : Component { public float Radius; }
public static partial class FixtureScheduler
{
    public static void ResumeNewest()
    {
        Job job = jobs[jobs.Count - 1];
        if (!Resume(job)) jobs.Remove(job);
    }
}
public enum TrackedStats { ENEMIES_KILLED_WITH_CHANDELIERS }
public class GameActorHealthEffect : GameActorEffect { }
public static class ExplosionVectors
{
    public static readonly RoomHandler Room = new RoomHandler(), OtherRoom = new RoomHandler();
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return value.x > 50 ? OtherRoom : Room; }
    public static Vector2 PositionVector2(this Transform value) { return value.position.XY(); }
}
namespace Dungeonator
{
    public partial class RoomHandler { public RoomArea area = new RoomArea(); }
    public sealed class RoomArea { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
    public sealed class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, BOSS } }
}
public partial class PassiveItem
{
    public static readonly Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
}
public partial class PixelCollider { public Vector2 UnitBottomLeft; }
public partial class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
}
public partial class HealthHaver
{
    public KnockbackDoer knockbackDoer;
    public int NumBodyRigidbodies { get { return 1; } }
    public SpeculativeRigidbody GetBodyRigidbody(int index) { return specRigidbody; }
}
public partial class Projectile
{
    public Vector2 LastVelocity;
    public void DieInAir() { UnityEngine.Object.Destroy(gameObject); }
}
public partial class AIActor
{
    public bool UniquePlayerTargetFlag;
    public GameActor CompanionOwner;
    public bool nativeEngaged = true;
    public bool HasBeenEngaged { [MethodImpl(MethodImplOptions.NoInlining)] get { return nativeEngaged; } set { nativeEngaged = value; } }
}
public partial class BehaviorSpeculator { public void Interrupt() { } }
public partial class PlayerController
{
    public Gun CurrentGun;
    public bool DodgeRollIsBlink, IsDodgeRolling, IsEthereal;
    public void ForceBlank(float radius, float duration, bool silent, bool breaksWalls, Vector2 position) { }
}
public partial class CerebralBoreProjectile : Projectile { }
public partial class MatterAntimatterProjectileModifier : BraveBehaviour { }
public class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public void FadeToColor(float duration, Color color, bool reverse, float delay) { }
}
public static class PhysicsEngine { public static bool SkipCollision; }
public partial class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public LevelOverrideState CurrentLevelOverrideState;
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public CameraController MainCameraController;
}
public static partial class StaticReferenceManager
{
    public static readonly List<HealthHaver> AllHealthHavers = new List<HealthHaver>();
    public static List<MinorBreakable> AllMinorBreakables;
    public static List<MajorBreakable> AllMajorBreakables;
    public static readonly List<RatTrapdoor> AllRatTrapdoors = new List<RatTrapdoor>();
}
public partial class MinorBreakable
{
    public bool resistsExplosions, OnlyBrokenByCode;
    public Vector2 CenterPoint;
    public void Break(Vector2 direction) { }
}
public partial class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation) { return new GameObject(); }
}
public partial class BraveMathCollege { public static float Atan2Degrees(Vector2 value) { return value.ToAngle(); } }
public partial class Exploder
{
    public static Action afterTargets;
    private IEnumerator HandleCurrentExplosionNotification(float time) { yield break; }
    private IEnumerator HandleBulletDeletionFrames(Vector3 center, float radius, float duration) { yield break; }
    private static bool IsPlayerBlockedByWall(PlayerController player, Vector3 position) { return false; }
    public static void DoRadialPush(Vector3 position, float force, float radius) { if (afterTargets != null) afterTargets(); }
    public static void DoDistortionWave(Vector3 position, float intensity, float radius, float maximum, float duration) { }
}

namespace EtgMultiplayer
{
    public sealed class ReplicaRootPlayback { public void Restore() { } }
    public partial class EtgMultiplayerPlugin
    {
        private Guid wireSessionId = new Guid("12345678-1234-1234-1234-123456789abc");
        private static readonly Dictionary<GameActor, float> healthAtFreeze = new Dictionary<GameActor, float>();
        private static HealthHaver throwOnDamage;
        public static void ObserveExplosionFreeze(GameActor actor) { healthAtFreeze[actor] = actor.healthHaver.GetCurrentHealth(); }
        public static void ExplosionDamageException(HealthHaver __instance)
        {
            if (ReferenceEquals(__instance, throwOnDamage)) throw new InvalidOperationException("fixture native damage boundary exception");
        }
        private static Pair ExplosionPair(float distance = 1)
        {
            FixtureScheduler.Clear(); StaticReferenceManager.AllHealthHavers.Clear();
            Exploder.OnExplosionTriggered = null; Exploder.afterTargets = null; ExplosionManager.Instance = new ExplosionManager();
            healthAtFreeze.Clear(); throwOnDamage = null;
            Pair pair = FreezePair(0);
            pair.projectile.AppliesFreeze = false;
            pair.projectile.specRigidbody.projectile = pair.projectile;
            GameManager.Instance.PrimaryPlayer.CurrentRoom = ExplosionVectors.Room;
            GameManager.Instance.PrimaryPlayer.gameObject = new GameObject();
            pair.replica.nativeEngaged = false;
            pair.replica.gameObject.AddComponent<NetworkEnemyReplica>().engaged = true;
            PlaceExplosionTarget(pair.replica, distance); PlaceExplosionTarget(pair.authority, distance);
            StaticReferenceManager.AllHealthHavers.Add(pair.replica.healthHaver);
            return pair;
        }
        private static void PlaceExplosionTarget(AIActor actor, float distance)
        {
            actor.sprite = actor.gameObject.AddComponent<tk2dSprite>();
            actor.spriteAnimator = actor.gameObject.AddComponent<tk2dSpriteAnimator>();
            actor.healthHaver.spriteAnimator = actor.spriteAnimator;
            actor.transform.position = new Vector3(distance + 0.25f, 0, 0);
            actor.specRigidbody.UnitCenter = new Vector2(distance + 0.25f, 0);
            PixelCollider hitbox = actor.specRigidbody.PixelColliders[0];
            hitbox.UnitCenter = actor.specRigidbody.UnitCenter; hitbox.UnitBottomLeft = new Vector2(distance, -0.25f);
            hitbox.UnitDimensions = new Vector2(0.5f, 0.5f);
        }
        private static ExplosionData ExplosionConfig(bool pure = false, float amount = 30)
        {
            return new ExplosionData {
                doDamage = !pure, doForce = true, damage = 12, damageRadius = 3, freezeRadius = 3,
                isFreezeExplosion = true, freezeEffect = Configured(amount), explosionDelay = 0.1f,
                ignoreList = new List<SpeculativeRigidbody>(), doDestroyProjectiles = false,
                doScreenShake = false, doStickyFriction = false
            };
        }
        private static ExplosionData ResourceExplosion(ushort pickup)
        {
            bool lawgiver = pickup == 184;
            ExplosionData data = ExplosionConfig(lawgiver, lawgiver ? 101 : pickup == 130 ? 55 : 70);
            data.damage = lawgiver ? 25 : 6; data.damageRadius = lawgiver ? 4.5f : 2;
            data.pushRadius = 3; data.force = lawgiver ? 10 : 8;
            data.freezeEffect.duration = lawgiver ? 12 : 10; data.freezeEffect.UnfreezeDamagePercent = 0.3333f;
            data.freezeEffect.AffectsPlayers = false;
            data.effect = new GameObject("VFX_Frost_Explosion_Small boundary");
            data.effect.AddComponent<ExplosionRadiusDefiner>().Radius = 3;
            FreezeEffectSource source = new FreezeEffectSource { pickup = pickup, kind = 6, projectileKind = 1,
                module = lawgiver ? (byte)1 : (byte)0, variant = lawgiver ? (byte)2 : (byte)0, component = 0 };
            configuredSources[data.freezeEffect] = source; configuredTemplates[SourceKey(source)] = data.freezeEffect;
            return data;
        }
        private static ExplosiveModifier ExplosionModifier(Pair pair, ExplosionData data)
        {
            ExplosiveModifier modifier = pair.projectile.gameObject.AddComponent<ExplosiveModifier>();
            modifier.projectile = pair.projectile; modifier.specRigidbody = pair.projectile.specRigidbody; modifier.explosionData = data;
            return modifier;
        }
        private static void FinishExplosion()
        {
            for (int step = 0; step < 16 && FixtureScheduler.Count > 0; step++) FixtureScheduler.Step(0.25f);
            Check(FixtureScheduler.Count == 0, "native explosion iterator finishes on bounded scheduler");
        }
        private static byte[] ExplosionShoot(Pair pair, ExplosionData data)
        {
            Instance = pair.client; int sent = pair.client.sent.Count;
            ExplosionModifier(pair, data).Explode(Vector2.up, true); FinishExplosion();
            Check(pair.client.sent.Count == sent + 1, "native explosion sends one combined target request");
            Check(pair.replica.healthHaver.calls.Count == 0 && pair.replica.applied == 0 && pair.replica.ActiveEffects == 0,
                "replica never applies explosion damage or native freeze");
            return pair.client.sent[pair.client.sent.Count - 1];
        }
        private static void ExplosionSingle(bool pure, bool deferred)
        {
            Pair pair = ExplosionPair(); bool tail = false, late = true;
            Exploder.afterTargets = delegate { tail = true; };
            pair.client.onSend = delegate { late &= tail; };
            byte[] packet = ExplosionShoot(pair, ExplosionConfig(pure));
            Check(packet.Length == 52 && (packet[6] & 0xFC) == 4 && packet[32] == 1 && BitConverter.ToSingle(packet, 16) == (pure ? 0 : 12),
                "explosion retains 0x04 and one freeze action with actual damage");
            Check(late && BitConverter.ToUInt16(packet, 8) == 0, "explosion first send waits for complete native target iteration");
            Receive(pair, packet, deferred);
            Check(pair.authority.applied == 1 && pair.authority.FreezeAmount == 30,
                deferred ? "deferred explosion retains native freeze" : "inline explosion applies native freeze");
            Check(DirectCalls(pair.authority.healthHaver) == (pure ? 0 : 1), "pure explosion freeze never fabricates damage call");
            Check(pair.authority.healthHaver.currentHealth == (pure ? 100 : 88), "explosion actual damage precedes freeze");
            Check(healthAtFreeze[pair.authority] == (pure ? 100 : 88), "native OnEffectApplied observes post-hit health");
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(pair.authority.applied == 1 && pair.authority.accumulated == 0, "explosion duplicate cannot apply freeze twice");
            Ack(pair, pure ? 0 : 12, pure ? 100 : 88);
        }
        private static void ExplosionResourceRadii()
        {
            foreach (ushort pickup in new ushort[] { 130, 184, 659 })
            {
                Pair pair = ExplosionPair(2.5f); ExplosionData data = ResourceExplosion(pickup);
                Check(data.GetDefinedDamageRadius() == 3 && !data.forceUseThisRadius,
                    "native ExplosionData uses actual Frost VFX definer radius3 " + pickup);
                byte[] packet = ExplosionShoot(pair, data); Receive(pair, packet, true);
                Check(pair.authority.healthHaver.currentHealth == (pickup == 184 ? 100 : 94),
                    "resource blast radius3 includes distance2.5 target " + pickup);
                Check(pair.authority.FreezeAmount == (pickup == 184 ? 101 : pickup == 130 ? 55 : 70),
                    "actual configured resource amount reaches native accumulation " + pickup);
                FreezeHitAction action = ReadFreezeHitActions(packet)[0];
                Check(action.source.pickup == pickup && action.source.kind == 6 && action.source.module == (pickup == 184 ? 1 : 0) &&
                    action.source.variant == (pickup == 184 ? 2 : 0) && resolvedAmount == data.freezeEffect.FreezeAmount,
                    "production receiver decodes configured explosive source address " + pickup);
                Check(pair.authority.ActiveEffect.duration == (pickup == 184 ? 12 : 10), "resource effect duration survives resolution boundary " + pickup);
            }
            Pair swapped = ExplosionPair(2.5f);
            swapped.host.pickupWireMap = FreezeMap(true);
            ExplosionData clientBlast = ResourceExplosion(1000), hostBlast = ResourceExplosion(1001);
            byte[] named = ExplosionShoot(swapped, clientBlast);
            Receive(swapped, named, true);
            Check(BitConverter.ToUInt16(named, 33) == 824 && swapped.authority.ActiveEffects == 1 &&
                ReferenceEquals(((GameActorFreezeEffect)swapped.authority.ActiveEffect).FreezeCrystals, hostBlast.freezeEffect.FreezeCrystals),
                "native explosion applies the receiving gun's template rather than its same-slot neighbor");
            Pair edge = ExplosionPair(3); ExplosionData strict = ResourceExplosion(130);
            ExplosionModifier(edge, strict).Explode(Vector2.up); FinishExplosion();
            Check(edge.client.sent.Count == 0 && edge.replica.applied == 0, "native explosion strict radius excludes distance3 boundary");
            Pair synthetic = ExplosionPair(2.5f); ExplosionData widerFreeze = ExplosionConfig(); widerFreeze.damageRadius = 2;
            byte[] outer = ExplosionShoot(synthetic, widerFreeze); Receive(synthetic, outer, false);
            Check(BitConverter.ToSingle(outer, 16) == 0 && DirectCalls(synthetic.authority.healthHaver) == 0 && synthetic.authority.FreezeAmount == 30,
                "synthetic wider-freeze branch sends effect only outside damage radius");
            Pair forced = ExplosionPair(2.5f); ExplosionData forcedRadius = ResourceExplosion(130); forcedRadius.forceUseThisRadius = true;
            byte[] forcedPacket = ExplosionShoot(forced, forcedRadius); Receive(forced, forcedPacket, false);
            Check(forcedRadius.GetDefinedDamageRadius() == 2 && forced.authority.healthHaver.currentHealth == 100,
                "synthetic forceUseThisRadius overrides effect definer through native method");
        }
        private static void ExplosionDefaultIce()
        {
            foreach (bool statusList in new[] { false, true }) foreach (float distance in new[] { 1f, 2.5f })
            {
                Pair pair = ExplosionPair(distance); ExplosionData data = ResourceExplosion(130);
                data.isFreezeExplosion = false; data.freezeEffect = null;
                GameActorFreezeEffect defaultEffect = Configured(120); defaultEffect.UnfreezeDamagePercent = 0.3333f;
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultFreezeExplosionEffect = defaultEffect;
                if (statusList) pair.projectile.statusEffectsToApply.Add(Configured(33)); else pair.projectile.AppliesFreeze = true;
                byte[] packet = ExplosionShoot(pair, data); Receive(pair, packet, false);
                Check((int)CoreDamageTypes.Ice == 8 && data.freezeRadius == 2 && ReferenceEquals(data.freezeEffect, defaultEffect),
                    "native modifier Ice conversion selects default effect and raw radius2");
                Check(data.GetDefinedDamageRadius() == 3 && pair.authority.healthHaver.currentHealth == 94 &&
                    pair.authority.FreezeAmount == (distance < 2 ? 120 : 0) && packet.Length == (distance < 2 ? 52 : 32),
                    "default Ice keeps damage radius3 distinct from freeze radius2");
            }
            Pair defaults = ExplosionPair(); ExplosionData caller = ExplosionConfig(); caller.useDefaultExplosion = true;
            GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = ResourceExplosion(130);
            byte[] packetDefault = ExplosionShoot(defaults, caller); Receive(defaults, packetDefault, true);
            Check(defaults.authority.FreezeAmount == 55 && defaults.authority.healthHaver.currentHealth == 94,
                "native default explosion factory retains captured player source");
        }
        private static void ExplosionDelayedSource()
        {
            Pair pair = ExplosionPair(); ExplosionData data = ResourceExplosion(184); data.usesComprehensiveDelay = true; data.comprehensiveDelay = 0.5f;
            ExplosionModifier(pair, data).Explode(Vector2.up);
            Check(pair.client.sent.Count == 0 && activePlayerExplosionSource == null && pendingPlayerExplosionSource == null,
                "comprehensive delay yields with no leaked source or early packet");
            pair.projectile.DieInAir();
            Check(!pair.projectile && pair.projectile == null, "destroyed source obeys Unity object truthiness boundary");
            FixtureScheduler.Step(0.25f); Check(pair.client.sent.Count == 0, "native comprehensive delay remains pending before deadline");
            ExplosionManager.Instance.ready = false; FixtureScheduler.Step(0.25f);
            Check(pair.client.sent.Count == 0 && ExplosionManager.Instance.QueueCount == 1, "native explosion queue preserves source while waiting");
            ExplosionManager.Instance.ready = true; FixtureScheduler.Step(0.25f);
            Check(pair.client.sent.Count == 0, "native explosionDelay is a second independent yield");
            FinishExplosion();
            Check(pair.client.sent.Count == 1 && activePlayerExplosionSource == null, "destroyed projectile retains source across all native yields");
            byte[] packet = pair.client.sent[0]; Receive(pair, packet, true);
            Check(pair.authority.FreezeAmount == 101, "delayed destroyed-source pure freeze applies on authority");
            Instance = pair.client; Time.unscaledTime += 0.2f; pair.client.TickCombat(0.2f);
            Check(pair.client.sent.Count == 2 && pair.client.sent[1].Length == 52 && BitConverter.ToUInt32(pair.client.sent[1], 12) == 1,
                "actual explosion retry retains combined packet and sequence");
            Instance = pair.host; pair.host.HandleEnemyHit(pair.client.sent[1], new PeerHandle(), pair.peer);
            Check(pair.authority.applied == 1 && pair.authority.accumulated == 0, "delayed explosion retry has one native application"); Ack(pair, 0, 100);
        }
        private static void ExplosionEligibility()
        {
            foreach (string gate in new[] { "unengaged", "ignore", "other-room", "no-damage-no-force" })
            {
                Pair pair = ExplosionPair(); ExplosionData data = ResourceExplosion(184);
                if (gate == "unengaged") pair.replica.GetComponent<NetworkEnemyReplica>().engaged = false;
                if (gate == "ignore") data.ignoreList.Add(pair.replica.specRigidbody);
                if (gate == "other-room") pair.replica.transform.position = new Vector3(60, 0, 0);
                if (gate == "no-damage-no-force") data.doForce = false;
                ExplosionModifier(pair, data).Explode(Vector2.up); FinishExplosion();
                Check(pair.client.sent.Count == 0 && pair.replica.applied == 0, "native selection rejects " + gate);
            }
            foreach (bool deferred in new[] { false, true }) foreach (string gate in new[] { "gone", "unengaged", "lethal", "disabled-body", "immune" })
            {
                Pair pair = ExplosionPair(); byte[] packet = ExplosionShoot(pair, ResourceExplosion(130));
                if (gate == "gone") pair.authority.IsGone = true;
                if (gate == "unengaged") pair.authority.HasBeenEngaged = false;
                if (gate == "lethal") pair.authority.healthHaver.currentHealth = 5;
                if (gate == "disabled-body") { pair.authority.specRigidbody.enabled = false; pair.authority.specRigidbody.CollideWithOthers = false; }
                if (gate == "immune") pair.authority.ImmuneToAllEffects = true;
                Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8; pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                if (deferred) pair.host.DrainDeferredHostHits(1);
                if (gate == "gone") Check(pair.authority.healthHaver.currentHealth == 94 && pair.authority.applied == 0,
                    "explosion damages gone target but rejects freeze");
                if (gate == "unengaged") Check(pair.authority.healthHaver.currentHealth == 100 && pair.authority.applied == 0, "host explosion requires engaged target");
                if (gate == "lethal") Check(pair.authority.healthHaver.IsDead && pair.authority.applied == 0, "lethal explosion never invokes native freeze");
                if (gate == "disabled-body") Check(pair.authority.healthHaver.currentHealth == 94 && pair.authority.applied == 1,
                    "explosion receiver retains native eligibility with disabled collider");
                if (gate == "immune") Check(pair.authority.healthHaver.currentHealth == 94 && pair.authority.applied == 0, "native ApplyEffect retains all-effect immunity");
            }
            Pair later = ExplosionPair(); byte[] queued = ExplosionShoot(later, ResourceExplosion(130)); Instance = later.host;
            later.host.hostHitBudget = 0; later.host.HandleEnemyHit(queued, new PeerHandle(), later.peer); later.authority.HasBeenEngaged = false;
            later.host.DrainDeferredHostHits(1);
            Check(later.authority.healthHaver.currentHealth == 100 && later.authority.applied == 0, "deferred explosion rechecks current engagement");
            Pair nativeGone = ExplosionPair(); nativeGone.replica.IsGone = true; byte[] damageOnly = ExplosionShoot(nativeGone, ResourceExplosion(130));
            Check(damageOnly.Length == 32, "native gone branch preserves damage-only packet");
        }
        private static void ExplosionNestedAndException()
        {
            Pair pair = ExplosionPair(); ExplosionData outerData = ResourceExplosion(130), innerData = ResourceExplosion(659);
            bool restored = false, sendsInsideSource = true;
            pair.client.onSend = delegate { sendsInsideSource &= activePlayerExplosionSource != null; };
            Exploder.afterTargets = delegate {
                PlayerExplosionSource outer = activePlayerExplosionSource; Exploder.afterTargets = null;
                ExplosionModifier(pair, innerData).Explode(Vector2.up); FixtureScheduler.ResumeNewest();
                restored = ReferenceEquals(activePlayerExplosionSource, outer);
            };
            ExplosionModifier(pair, outerData).Explode(Vector2.up); FinishExplosion();
            Check(restored && sendsInsideSource && activePlayerExplosionSource == null && pair.client.sent.Count == 2,
                "nested native explosions flush inside finalizer before wrapper restores outer scope");
            Check(BitConverter.ToSingle(pair.client.sent[0], 40) == 70 && BitConverter.ToSingle(pair.client.sent[1], 40) == 55 &&
                BitConverter.ToUInt32(pair.client.sent[0], 12) != BitConverter.ToUInt32(pair.client.sent[1], 12),
                "nested same-target requests keep separate amount and sequence");
            foreach (byte[] packet in pair.client.sent) Receive(pair, packet, false);
            Check(pair.authority.FreezeAmount == 125 && pair.authority.applied == 1 && pair.authority.accumulated == 1,
                "nested explosions stack exactly once each on authority");
            Pair unrelated = ExplosionPair(); bool cleared = false, resumed = false;
            Exploder.afterTargets = delegate {
                PlayerExplosionSource outer = activePlayerExplosionSource; Exploder.afterTargets = null;
                Exploder.OnExplosionTriggered = delegate { cleared = activePlayerExplosionSource == null; };
                ExplosionData empty = ExplosionConfig(); empty.doDamage = empty.doForce = false;
                Exploder.Explode(Vector3.zero, empty, Vector2.zero); FixtureScheduler.ResumeNewest();
                resumed = ReferenceEquals(activePlayerExplosionSource, outer);
            };
            ExplosionShoot(unrelated, ResourceExplosion(130));
            Check(cleared && resumed && unrelated.client.sent.Count == 1, "unowned nested explosion temporarily clears inherited source");
            Pair failure = ExplosionPair(); bool threw = false, sentInScope = false;
            failure.client.onSend = delegate { sentInScope = activePlayerExplosionSource != null; };
            Exploder.afterTargets = delegate { throw new InvalidOperationException("native tail boundary exception"); };
            ExplosionModifier(failure, ResourceExplosion(130)).Explode(Vector2.up);
            try { FixtureScheduler.Step(0.25f); } catch (InvalidOperationException) { threw = true; }
            Check(threw && failure.client.sent.Count == 1 && sentInScope && activePlayerExplosionSource == null,
                "exception MoveNext finalizer flushes completed target before scope restoration");
            FixtureScheduler.Clear(); Exploder.afterTargets = null;
            Receive(failure, failure.client.sent[0], false);
            Check(failure.authority.FreezeAmount == 55, "exception flush retains complete freeze action");
        }
        private static void ExplosionMultipleTargets()
        {
            Pair pair = ExplosionPair(); AIActor replicaSecond = AIActor.Create(High, 100, false), hostSecond = AIActor.Create(High, 100, true);
            PlaceExplosionTarget(replicaSecond, 2.5f); PlaceExplosionTarget(hostSecond, 2.5f);
            replicaSecond.nativeEngaged = false; replicaSecond.gameObject.AddComponent<NetworkEnemyReplica>().engaged = true;
            pair.client.enemyStates.Add(7, new EnemyState { actor = replicaSecond }); pair.host.enemyStates.Add(7, new EnemyState { actor = hostSecond });
            StaticReferenceManager.AllHealthHavers.Add(replicaSecond.healthHaver); pair.authority.healthHaver.currentHealth = 5;
            bool completed = false, late = true; Exploder.afterTargets = delegate { completed = true; };
            pair.client.onSend = delegate { late &= completed; };
            ExplosionModifier(pair, ResourceExplosion(130)).Explode(Vector2.up); FinishExplosion();
            Check(late && pair.client.sent.Count == 2 && BitConverter.ToUInt16(pair.client.sent[0], 8) == 0 && BitConverter.ToUInt16(pair.client.sent[1], 8) == 7,
                "native health-list order preserves separate targets and sends after full iterator tail");
            Instance = pair.host; pair.host.hostHitBudget = 0;
            foreach (byte[] packet in pair.client.sent) pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(pair.host.deferredHostHitCount == 2 && pair.authority.healthHaver.currentHealth == 5 && hostSecond.applied == 0,
                "two explosion targets remain distinct in deferred queue");
            pair.host.DrainDeferredHostHits(2);
            Check(pair.authority.healthHaver.IsDead && pair.authority.applied == 0 && hostSecond.healthHaver.currentHealth == 94 && hostSecond.FreezeAmount == 55,
                "same explosion lethal A does not suppress nonlethal B freeze");
            Check(pair.host.acks.Count == 2 && BitConverter.ToSingle(pair.host.acks[0], 12) == 5 && BitConverter.ToSingle(pair.host.acks[1], 12) == 6,
                "per-target ACK retains actual capped damage");
            Check(pair.replica.applied == 0 && replicaSecond.applied == 0 && pair.host.GetRunStats(1).damageDealt == 11 && pair.host.GetRunStats(1).kills == 1,
                "multi-target explosion credits direct damage and kill once");
            foreach (byte[] packet in pair.client.sent) pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(hostSecond.applied == 1 && hostSecond.accumulated == 0 && pair.host.GetRunStats(1).kills == 1,
                "multi-target retries do not repeat effect or kill credit");
        }
        private static void ExplosionThawAndHost()
        {
            foreach (string mode in new[] { "inline", "deferred", "host" })
            {
                Pair pair = ExplosionPair(); ExplosionData data = ResourceExplosion(130);
                int slot = mode == "host" ? 0 : 1;
                if (mode == "host") { Instance = pair.host; StaticReferenceManager.AllHealthHavers.Clear(); StaticReferenceManager.AllHealthHavers.Add(pair.authority.healthHaver); }
                for (int hit = 0; hit < 2; hit++)
                {
                    if (mode == "host") { ExplosionModifier(pair, data).Explode(Vector2.up); FinishExplosion(); }
                    else if (mode == "deferred")
                    {
                        byte[] packet = ExplosionShoot(pair, data); Instance = pair.host;
                        int damageBefore = pair.authority.healthHaver.calls.Count, ackBefore = pair.host.acks.Count;
                        int effectBefore = pair.authority.applied + pair.authority.accumulated;
                        pair.host.hostHitBudget = 0; pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                        pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                        Check(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == ackBefore &&
                            pair.authority.healthHaver.calls.Count == damageBefore && pair.authority.applied + pair.authority.accumulated == effectBefore,
                            "repeated deferred explosion has no new damage effect or ACK before drain");
                        pair.host.DrainDeferredHostHits(1);
                        Check(pair.authority.healthHaver.calls.Count == damageBefore + 1 && pair.host.acks.Count == ackBefore + 1 &&
                            pair.authority.applied + pair.authority.accumulated == effectBefore + 1,
                            "deferred drain adds exactly one damage effect and ACK for this request");
                    }
                    else Receive(pair, ExplosionShoot(pair, data), false);
                }
                Instance = pair.host; pair.authority.TickNativeEffects();
                Check(pair.authority.IsFrozen && pair.authority.FreezeAmount == 100, "actual native explosion accumulation reaches frozen state " + mode);
                Check(pair.host.freezeHitOwners.Count == 1 && pair.host.freezeHitOwners[pair.authority.ActiveData].slot == slot,
                    "explosion runtime freeze records actual requester " + mode);
                BraveTime.DeltaTime = 6; pair.authority.TickNativeEffects();
                Check(!pair.authority.IsFrozen && pair.authority.ActiveEffects == 0 && pair.host.freezeHitOwners.Count == 0,
                    "natural explosion thaw removes runtime and attribution entry " + mode);
                Check(Math.Abs(pair.host.GetRunStats(slot).damageDealt - 45.33) < 0.001 &&
                    Math.Abs(pair.host.RoomLedgerFor("fixture-room").damage - 45.33) < 0.001 && pair.host.worldUnknownDamage == 0,
                    "direct explosion and natural thaw credit requester and room");
                Check(pair.host.applyingEffectAttributionSlot == -1 && pair.host.applyingFreezeHitSlot == -1 && pair.replica.applied == 0,
                    "explosion thaw restores scope and replica has no effects");
                if (mode == "host") Check(pair.host.sent.Count == 0 && activePlayerExplosionSource == null, "host local explosion stays native without request");
            }
            Pair callback = ExplosionPair(); Instance = callback.host; StaticReferenceManager.AllHealthHavers.Clear(); StaticReferenceManager.AllHealthHavers.Add(callback.authority.healthHaver);
            Exploder.OnExplosionTriggered = delegate { callback.authority.healthHaver.ApplyDamage(2, Vector2.zero, "unrelated callback"); };
            ExplosionModifier(callback, ResourceExplosion(130)).Explode(Vector2.up); FinishExplosion();
            Check(callback.host.GetRunStats(0).damageDealt == 6 && callback.host.worldUnknownDamage == 2 && callback.host.RoomLedgerFor("fixture-room").damage == 8,
                "host explosion direct-call attribution does not claim unrelated callback damage");
            Pair error = ExplosionPair(); Instance = error.host; StaticReferenceManager.AllHealthHavers.Clear(); StaticReferenceManager.AllHealthHavers.Add(error.authority.healthHaver);
            error.host.applyingEffectAttributionSlot = 2; throwOnDamage = error.authority.healthHaver;
            ExplosionModifier(error, ResourceExplosion(130)).Explode(Vector2.up); bool threw = false;
            try { FixtureScheduler.Step(0.25f); } catch (InvalidOperationException) { threw = true; }
            Check(threw && error.host.applyingEffectAttributionSlot == 2 && activePlayerExplosionSource == null,
                "host native damage exception restores prior attribution and iterator scope");
            throwOnDamage = null; FixtureScheduler.Clear();
        }
        private static void ExplosionWire()
        {
            Check(new Version(PluginVersion).Minor == WireProtocol.CompatibilityRevision && WireProtocol.Revision == 255,
                "explosion freeze compatibility matches plugin and wire255");
            Pair pair = ExplosionPair(); byte[] valid = ExplosionShoot(pair, ResourceExplosion(184));
            Check(IsCompletePacket(valid) && ReadFreezeHitActions(valid)[0].source.kind == 6, "actual Mod accepts one kind1 explosive source record");
            foreach (int size in new[] { 31, 33, 48, 51, 53, 72 }) Check(!IsCompletePacket(Shape(size, 4)), "actual explosion packet rejects size " + size);
            foreach (int offset in new[] { 40, 44 }) foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] bad = (byte[])valid.Clone(); Array.Copy(BitConverter.GetBytes(invalid), 0, bad, offset, 4);
                Check(!IsCompletePacket(bad), "explosion action rejects nonfinite field " + offset + "/" + invalid);
            }
            foreach (byte kind in new byte[] { 0, 2, 3, 4 }) { byte[] bad = (byte[])valid.Clone(); bad[32] = kind; Check(!IsCompletePacket(bad), "explosion permits only action kind1 " + kind); }
            foreach (int offset in new[] { 35, 48, 49, 50, 51 }) { byte[] bad = (byte[])valid.Clone(); bad[offset] = 7; Check(!IsCompletePacket(bad), "explosion rejects invalid source or reserved byte " + offset); }
            byte[] legacyZero = new byte[32]; Array.Copy(valid, legacyZero, 32); Instance = pair.host;
            Check(IsCompletePacket(legacyZero), "old32 explosion still passes shape admission");
            pair.host.HandleEnemyHit(legacyZero, new PeerHandle(), pair.peer);
            Check(pair.host.acks.Count == 0 && pair.authority.healthHaver.calls.Count == 0 && pair.authority.applied == 0,
                "legacy32 zero damage cannot impersonate pure freeze request");
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunExplosionFreezeTests()
        {
            Harmony harmony = new Harmony("etgm.explosion.freeze.offline");
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); plugin.InstallCombatHooks(harmony); plugin.InstallPlayerExplosionDamageHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeApplied"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnDarkSoulsAccumulate"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeAccumulate"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveExplosionFreeze"));
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ExplosionDamageException"));
            foreach (bool pure in new[] { false, true }) foreach (bool deferred in new[] { false, true })
            {
                bool currentPure = pure, currentDeferred = deferred;
                Case("explosion " + pure + "/" + deferred, delegate { ExplosionSingle(currentPure, currentDeferred); });
            }
            Case("actual resource radius and synthetic branches", ExplosionResourceRadii);
            Case("default Ice conversion", ExplosionDefaultIce);
            Case("destroyed source across native yields", ExplosionDelayedSource);
            Case("native and receiver eligibility", ExplosionEligibility);
            Case("nested and exception finalizers", ExplosionNestedAndException);
            Case("native multi-target order", ExplosionMultipleTargets);
            Case("host and thaw attribution", ExplosionThawAndHost);
            Case("explosion actual wire admission", ExplosionWire);
            Console.WriteLine("EXPLOSIONFREEZE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class ExplosionFreezeEntry
{
    public static int Main(string[] arguments)
    {
        string core = arguments[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunExplosionFreezeTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
