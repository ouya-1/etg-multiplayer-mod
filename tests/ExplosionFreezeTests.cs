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
        public float sqrMagnitude { get { return x * x + y * y; } }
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
public sealed class CollisionData { public Vector2 Contact; }
public sealed class ScreenShakeSettings { }
public sealed class ExplosionRadiusDefiner : Component { public float Radius; }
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
    public Projectile projectile { get { return GetComponent<Projectile>(); } }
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
    public RoomHandler CurrentRoom = ExplosionVectors.Room;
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
    public Dungeon Dungeon = new Dungeon();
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
        private static Pair ExplosionPair(float distance = 1)
        {
            FixtureScheduler.Clear(); StaticReferenceManager.AllHealthHavers.Clear();
            Exploder.OnExplosionTriggered = null; Exploder.afterTargets = null; ExplosionManager.Instance = new ExplosionManager();
            Pair pair = FreezePair(0);
            pair.projectile.AppliesFreeze = false;
            GameManager.Instance.PrimaryPlayer.gameObject = new GameObject();
            pair.replica.nativeEngaged = false;
            pair.replica.gameObject.AddComponent<NetworkEnemyReplica>().engaged = true;
            PlaceExplosionTarget(pair.replica, distance); PlaceExplosionTarget(pair.authority, distance);
            StaticReferenceManager.AllHealthHavers.Add(pair.replica.healthHaver);
            return pair;
        }
        private static void PlaceExplosionTarget(AIActor actor, float distance)
        {
            actor.transform.position = new Vector3(distance + 0.25f, 0, 0);
            actor.specRigidbody.UnitCenter = new Vector2(distance + 0.25f, 0);
            PixelCollider hitbox = actor.specRigidbody.PixelColliders[0];
            hitbox.UnitCenter = actor.specRigidbody.UnitCenter; hitbox.UnitBottomLeft = new Vector2(distance, -0.25f);
            hitbox.UnitDimensions = new Vector2(0.5f, 0.5f);
        }
        private static ExplosionData ExplosionConfig(bool pure = false, float amount = 30)
        {
            return new ExplosionData {
                doDamage = !pure, doForce = true, damage = 12, damageRadius = 2, freezeRadius = 3,
                isFreezeExplosion = true, freezeEffect = Configured(amount), explosionDelay = 0.1f,
                ignoreList = new List<SpeculativeRigidbody>(), doDestroyProjectiles = false,
                doScreenShake = false, doStickyFriction = false
            };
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
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(pair.authority.applied == 1 && pair.authority.accumulated == 0, "explosion duplicate cannot apply freeze twice");
            Ack(pair, pure ? 0 : 12, pure ? 100 : 88);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunExplosionFreezeTests()
        {
            Harmony harmony = new Harmony("etgm.explosion.freeze.offline");
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); plugin.InstallCombatHooks(harmony); plugin.InstallPlayerExplosionDamageHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeApplied"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnDarkSoulsAccumulate"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeAccumulate"));
            foreach (bool pure in new[] { false, true }) foreach (bool deferred in new[] { false, true })
            {
                bool currentPure = pure, currentDeferred = deferred;
                Case("explosion " + pure + "/" + deferred, delegate { ExplosionSingle(currentPure, currentDeferred); });
            }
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
