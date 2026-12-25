using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public struct Vector2
        {
            public readonly float x, y;
            public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
            public float sqrMagnitude { get { return x * x + y * y; } }
            public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
            public Vector2 normalized { get { return new Vector2(x / magnitude, y / magnitude); } }
            public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        }

        static class BraveMathCollege
        {
            public static Vector2 DegreesToVector(float angle)
            {
                double radians = angle * Math.PI / 180;
                return new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));
            }
        }

        public class GameObject { public bool activeInHierarchy = true; }
        public class Behaviour
        {
            public bool replica, isActiveAndEnabled;
            public readonly GameObject gameObject = new GameObject();
        }
        public class SpeculativeRigidbody : Behaviour { }
        static bool IsNetworkEnemyReplica(Behaviour component) { return component.replica; }
        public class Actor : Behaviour { public Vector2 CenterPosition; }
        public class KnockbackDoer { public float deathMultiplier = 3; }
        public class AIActor : Actor
        {
            public readonly KnockbackDoer knockbackDoer = new KnockbackDoer();
            public readonly HealthHaver healthHaver;
            public AIActor() { healthHaver = new HealthHaver { aiActor = this }; }
            public static implicit operator bool(AIActor actor) { return actor != null; }
        }
        public class PlayerStats
        {
            public enum StatType { DamageToBosses }
            public float GetStatValue(StatType stat) { return 2; }
        }
        public class PlayerController : Actor { public readonly PlayerStats stats = new PlayerStats(); }
        class GameManager
        {
            public static readonly GameManager Instance = new GameManager();
            public static bool HasInstance { get { return Instance != null; } }
            public readonly PlayerController PrimaryPlayer = new PlayerController { CenterPosition = new Vector2(1, 2) };
        }
        public class Gun { public Actor CurrentOwner; }
        public class ProjectileData { public float force = 4; }
        public class Projectile
        {
            public static bool s_delayPlayerDamage;
            public Actor Owner;
            public readonly ProjectileData baseData = new ProjectileData();
            public int knockbacks;
            public void HandleKnockback(SpeculativeRigidbody body, PlayerController player, bool killed, bool delayed) { knockbacks++; }
        }
        public class InstantDamageOneEnemyProjectile : Projectile
        {
            public bool HasFixedKnockbackDirection;
            public float FixedKnockbackDirection;
        }
        public class InstantProjectileEffectModifier { public Projectile projectile; }
        public enum CoreDamageTypes { None, Fire }
        public enum DamageCategory { Normal, Special }
        public class PixelCollider { }

        static readonly Vector2 direction = new Vector2(-1, 0);
        static readonly PixelCollider collider = new PixelCollider();
        static PlayerController primary { get { return GameManager.Instance.PrimaryPlayer; } }
        static void Check(bool condition, string scenario)
        {
            if (!condition) throw new InvalidOperationException(scenario);
        }

        public class HealthHaver
        {
            public AIActor aiActor;
            public bool IsBoss, IsDead;
            public int calls;
            public Action onDamage;
            public float GetCurrentHealth() { return 100; }
            public void ApplyDamage(float damage, Vector2 impulse, string source, CoreDamageTypes types,
                DamageCategory category, bool ignoreFrames, PixelCollider pixel, bool ignoreCaps)
            {
                calls++;
                Check(damage == 7 && impulse.Equals(direction) && source == "primaryplayer" && types == CoreDamageTypes.Fire
                    && category == DamageCategory.Special && ignoreFrames && pixel == collider && !ignoreCaps,
                    "native damage arguments changed");
                if (onDamage != null) onDamage();
            }
        }

        public class RoomHandler
        {
            public readonly AIActor native = new AIActor();
            public readonly List<AIActor> replicas = new List<AIActor>();
            public int nativeQueries, replicaQueries;
            public void ApplyActionToNearbyEnemies(Vector2 position, float radius, Action<AIActor, float> action)
            {
                nativeQueries++;
                Check(position.Equals(primary.CenterPosition) && radius == 6, "native query position/radius");
                action(native, 2.5f);
            }
        }
        List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets)
        {
            room.replicaQueries++;
            targets.AddRange(room.replicas);
            return targets;
        }

        static EtgMultiplayerPlugin Instance;
        bool sessionStarted = true, IsClient = true, hosting, CheckpointLocalBlocked, settlementPending, settlementFinalized;
        int mySlot = 1, myFloor = 3, hostFloorCounter = 3, applyingHitSlot = -1, applyingEffectSlot = -1;
        const int MaxPeers = 3;
        const string MineCartCrushSource = "Minecart Damage";
        HealthHaver devolvingHealth;
        class StatusScope { public Guid? DamageParticipant; }
        readonly StatusScope statusDamageScope = new StatusScope();
        static class GlitterProjectileHit { public static bool Matches(HealthHaver health) { return false; } }
        bool IsGhostDamage(HealthHaver health, string source) { return false; }
        bool LocalCartCrushDamage(HealthHaver health) { return false; }
        int SessionPlayerCount() { return 2; }
        int EnvironmentAttributionSlot() { return -1; }
        Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        class EnemyState { public int wireId, floor; public AIActor actor; }
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly Dictionary<AIActor, EnemyState> enemyStatesByActor = new Dictionary<AIActor, EnemyState>();
        readonly AIActor target = new AIActor { replica = true, CenterPosition = new Vector2(4, 6) };
        int requests;
        byte hitKind;
        float hitForce;
        Vector2 hitDirection;

        void Track(AIActor actor, int id)
        {
            var enemy = new EnemyState { wireId = id, floor = myFloor, actor = actor };
            enemyStates.Add(id, enemy);
            enemyStatesByActor.Add(actor, enemy);
        }

        void QueueEnemyHit(int id, EnemyState enemy, float damage, Vector2 impulse, CoreDamageTypes types,
            DamageCategory category, bool ignoreFrames, PixelCollider pixel, bool ignoreCaps,
            byte flags, float force, bool glitter)
        {
            requests++;
            Check(id == 17 && enemy.actor == target && damage == 7 && types == CoreDamageTypes.Fire
                && category == DamageCategory.Special && ignoreFrames && pixel == collider && !ignoreCaps && !glitter,
                "wrong hit request target or payload");
            hitKind = flags;
            hitDirection = impulse;
            hitForce = force;
        }

        void Sword()
        {
            Gun gun = new Gun { CurrentOwner = primary };
            Projectile shot = new Projectile();
            Action<HealthHaver, float> strike = (health, force) => ApplySwordDamage(health, 7, direction, "primaryplayer",
                CoreDamageTypes.Fire, DamageCategory.Special, true, collider, false, gun, shot, force);
            strike(target.healthHaver, 9);
            Check(requests == 1 && hitKind == 0x80 && hitDirection.Equals(direction) && hitForce == 9
                && target.healthHaver.calls == 0, "sword: override force, request only");
            strike(target.healthHaver, 0);
            Check(requests == 2 && hitForce == 4 && target.healthHaver.calls == 0, "sword: projectile force fallback");
            CheckpointLocalBlocked = true;
            strike(target.healthHaver, 9);
            Check(requests == 2 && target.healthHaver.calls == 0, "sword: checkpoint veto");
            CheckpointLocalBlocked = false;
            HealthHaver local = new AIActor().healthHaver;
            strike(local, -1);
            Check(requests == 2 && local.calls == 1, "sword: untracked enemy takes one native hit");
            gun.CurrentOwner = new PlayerController();
            strike(target.healthHaver, 9);
            Check(requests == 2 && target.healthHaver.calls == 1, "sword: other owner stays native");
        }

        void Single()
        {
            var shot = new InstantDamageOneEnemyProjectile { Owner = primary };
            var body = new SpeculativeRigidbody { replica = true };
            Action strike = () => InstantSingleDamage(target.healthHaver, 7, direction, "primaryplayer",
                CoreDamageTypes.Fire, DamageCategory.Special, true, collider, false, shot);
            Check(InstantSingleTargetActive(target, shot), "single: disabled AI on active replica is selectable");
            target.gameObject.activeInHierarchy = false;
            Check(!InstantSingleTargetActive(target, shot), "single: hidden replica");
            target.gameObject.activeInHierarchy = true;
            strike();
            InstantSingleKnockback(shot, body, primary, true, false);
            Check(requests == 1 && hitKind == 0x3C && hitDirection.Equals(new Vector2(0.6f, 0.8f)) && hitForce == 12
                && target.healthHaver.calls == 0 && shot.knockbacks == 0, "single: request only, no local damage or impulse");
            shot.HasFixedKnockbackDirection = true;
            shot.FixedKnockbackDirection = 90;
            Projectile.s_delayPlayerDamage = true;
            strike();
            Projectile.s_delayPlayerDamage = false;
            Check(requests == 2 && Math.Abs(hitDirection.x) < 0.0001f && hitDirection.y == 1 && hitForce == 0
                && target.healthHaver.calls == 0, "single: delayed fixed impulse");
            settlementPending = true;
            strike();
            Check(requests == 2 && target.healthHaver.calls == 0, "single: settlement veto");
            settlementPending = false;
            shot.Owner = new AIActor();
            Check(!InstantSingleTargetActive(target, shot), "single: non-player uses native activity");
            strike();
            InstantSingleKnockback(shot, body, null, false, false);
            Check(requests == 2 && target.healthHaver.calls == 1 && shot.knockbacks == 1, "single: enemy source stays native");
            shot.Owner = new PlayerController();
            strike();
            Check(requests == 2 && target.healthHaver.calls == 2, "single: other player is not local");
        }

        void Effect()
        {
            var room = new RoomHandler();
            Track(room.native, 18);
            room.replicas.Add(target);
            room.replicas.Add(new AIActor { CenterPosition = new Vector2(7, 2) });
            var modifier = new InstantProjectileEffectModifier();
            int callbacks = 0;
            Action<AIActor, float> run = (expected, distance) => {
                int previous = callbacks;
                PlayerInstantEffectEnemyAction(room, primary.CenterPosition, 6, (actor, actual) => {
                    callbacks++;
                    Check(actor == expected && actual == distance, "effect: callback actor and distance");
                    ApplyPlayerInstantEffectDamage(actor.healthHaver, 7, direction, "primaryplayer",
                        CoreDamageTypes.Fire, DamageCategory.Special, true, collider, false, modifier);
                }, modifier);
                Check(callbacks == previous + 1, "effect: callback count");
            };
            run(room.native, 2.5f);
            Check(room.nativeQueries == 1 && room.replicaQueries == 0 && room.native.healthHaver.calls == 1
                && requests == 0, "effect: missing projectile uses native room and damage");
            modifier.projectile = new Projectile { Owner = primary };
            run(target, 5);
            Check(room.nativeQueries == 1 && room.replicaQueries == 1 && requests == 1 && hitKind == 0x20
                && hitDirection.Equals(direction) && target.healthHaver.calls == 0, "effect: client requests once, no second hit");
            CheckpointLocalBlocked = true;
            run(target, 5);
            Check(room.replicaQueries == 2 && requests == 1 && target.healthHaver.calls == 0, "effect: veto after callback");
            CheckpointLocalBlocked = false;
            modifier.projectile.Owner = new PlayerController();
            run(room.native, 2.5f);
            Check(room.nativeQueries == 2 && requests == 1 && room.native.healthHaver.calls == 2, "effect: foreign client projectile");

            hosting = true;
            IsClient = false;
            modifier.projectile.Owner = primary;
            int outer = BeginEffectAttributionScope(2);
            int observed = -1;
            room.native.healthHaver.onDamage = () => observed = SecondaryDamageOwner();
            run(room.native, 2.5f);
            Check(observed == 0 && SecondaryDamageOwner() == 2 && room.native.healthHaver.calls == 3
                && room.nativeQueries == 3 && requests == 1, "effect: host owns nested damage only inside native hit");
            var failure = new ApplicationException("native damage");
            room.native.healthHaver.onDamage = () => { throw failure; };
            Exception caught = null;
            try { run(room.native, 2.5f); }
            catch (ApplicationException error) { caught = error; }
            Check(caught == failure && SecondaryDamageOwner() == 2 && room.native.healthHaver.calls == 4,
                "effect: native exception must escape and restore previous owner");
            modifier.projectile.Owner = new PlayerController();
            room.native.healthHaver.onDamage = () => observed = SecondaryDamageOwner();
            run(room.native, 2.5f);
            Check(observed == 2 && room.native.healthHaver.calls == 5 && requests == 1, "effect: host cannot claim foreign effect");
            EndEffectAttributionScope(outer);
            Check(SecondaryDamageOwner() == -1, "effect: no owner leak into later damage");
        }

        int SecondaryDamageOwner()
        {
            object observation = null;
            Check(BeforeEnemyDamage(target.healthHaver, 1, direction, "chain", CoreDamageTypes.None,
                DamageCategory.Normal, false, null, false, 0, ref observation), "secondary damage denied");
            return ((DamageObservation)observation).slot;
        }

        static EtgMultiplayerPlugin Client()
        {
            Instance = new EtgMultiplayerPlugin();
            Instance.Track(Instance.target, 17);
            return Instance;
        }

        public static void RunPlayerDamageRoutingTests()
        {
            Client().Sword();
            Client().Single();
            Client().Effect();
        }
    }
}
