using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public static partial class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public partial struct Vector2 { public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; } public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); } public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); } }
    public partial class Random { public static Vector2 insideUnitCircle { get { return Vector2.zero; } } }
    public struct Color { public static Color white { get { return new Color(); } } public Color WithAlpha(float alpha) { return this; } }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
        public void ApplyActionToNearbyEnemies(Vector2 center, float radius, Action<AIActor, float> action) { throw new NotSupportedException("Area damage is outside single-target scope."); }
    }
    public class DungeonData
    {
        public readonly Dictionary<IntVector2, RoomHandler> rooms = new Dictionary<IntVector2, RoomHandler>();
        public bool CheckInBoundsAndValid(IntVector2 cell) { return rooms.ContainsKey(cell); }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return rooms[cell]; }
    }
}
public partial class Dungeon { public DungeonData data = new DungeonData(); }
public partial class GameActor
{
    public KnockbackDoer knockbackDoer;
    public Vector2 CenterPosition { get { return transform.position.XY(); } }
    public void PlayEffectOnActor(GameObject effect, Vector3 offset, bool attached, bool alreadyMiddleCenter) { FixtureEffects.events.Add("hit-vfx"); }
}
public partial class AIActor { public bool IsNormalEnemy = true; }
public partial class PlayerController { public Vector3 unadjustedAimPoint; }
public partial class SpeculativeRigidbody { public KnockbackDoer knockbackDoer; }
public partial class Projectile
{
    public ProjectileData baseData = new ProjectileData();
    public CoreDamageTypes damageTypes;
    public bool HasFixedKnockbackDirection;
    public float FixedKnockbackDirection;
    public static bool s_delayPlayerDamage;
    public int deaths;
    protected virtual void Move() { }
    public void DieInAir() { deaths++; FixtureEffects.events.Add("die"); UnityEngine.Object.Destroy(this); }
}
public class ChainLightningModifier : BraveBehaviour { }
public class ProjectileData { public float damage = 100, force = 150; }
public partial class KnockbackDoer
{
    public float deathMultiplier = 2;
    public int calls;
    public Vector2 lastDirection;
    public float lastForce;
    public GameObject lastSource;
    public void ApplyKnockback(Vector2 direction, float force) { calls++; lastDirection = direction; lastForce = force; }
    public void ApplySourcedKnockback(Vector2 direction, float force, GameObject source) { calls++; lastDirection = direction; lastForce = force; lastSource = source; }
}
public partial class BraveMathCollege
{
    public static Vector2 DegreesToVector(float degrees) { double radians = degrees * Math.PI / 180; return new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians)); }
}
public static class FixtureEffects { public static readonly List<string> events = new List<string>(); }
public class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public void FadeToColor(float duration, Color color, bool reverse, float delay) { FixtureEffects.events.Add("flash"); }
    public void TimedFreezeFrame(float duration, float delay) { FixtureEffects.events.Add("freeze"); }
}
public partial class StickyFrictionManager
{
    public void RegisterCustomStickyFriction(float duration, float hold, bool falloff) { FixtureEffects.events.Add(falloff ? "sticky" : "camera-sticky"); }
}
public class Exploder : MonoBehaviour
{
    public static void Explode(Vector3 position, ExplosionData data, Vector2 normal,
        Action onExplosionBegin = null, bool ignoreQueues = false,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, bool ignoreDamageCaps = false) { }
}
namespace EtgMultiplayer
{
    internal sealed class ReplicaRootPlayback { internal void Restore() { } }
    public partial class EtgMultiplayerPlugin
    {
        private static int cases, failures, errors;
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; FixtureScheduler.Clear(); Projectile.s_delayPlayerDamage = false; }
        }
        private static InstantDamageOneEnemyProjectile Single(Pair pair)
        {
            InstantDamageOneEnemyProjectile single = new GameObject().AddComponent<InstantDamageOneEnemyProjectile>();
            single.Owner = pair.player; single.DoesWhiteFlash = true; single.DoesStickyFriction = true;
            single.DamagedEnemyVFX = new GameObject(); pair.player.unadjustedAimPoint = new Vector3(3, 4, 0);
            pair.replica.actor.enabled = false;
            return single;
        }
        private static AIActor AddReplica(Pair pair, int id, float horizontal, float vertical, int floor, RoomHandler room)
        {
            AIActor actor = Actor(horizontal, vertical);
            actor.enabled = false;
            actor.knockbackDoer = actor.gameObject.AddComponent<KnockbackDoer>();
            actor.specRigidbody.knockbackDoer = actor.knockbackDoer;
            EnemyState replica = new EnemyState { actor = actor, floor = floor, replica = actor.gameObject.AddComponent<NetworkEnemyReplica>() };
            pair.client.enemyStates.Add(id, replica);
            pair.host.enemyStates.Add(id, new EnemyState { actor = Actor(horizontal, vertical), floor = floor });
            Cell(actor, room);
            return actor;
        }
        private static void HitPacket(Pair pair, int id, Vector2 direction, float force, float damage = 100)
        {
            Require(pair.client.sent.Count == 1, "local single did not select exactly one replica");
            byte[] packet = pair.client.sent[0];
            Require(packet.Length == 36 && packet[4] == MsgEnemyHit && (packet[6] & 0xFC) == 0x3C
                && BitConverter.ToUInt16(packet, 8) == id && Near(BitConverter.ToSingle(packet, 16), damage)
                && Near(BitConverter.ToSingle(packet, 20), direction.x) && Near(BitConverter.ToSingle(packet, 24), direction.y)
                && Near(BitConverter.ToSingle(packet, 32), force), "instant-single packet lost target, damage, impulse, or force");
            Require(ValidateFixtureHitPacket(packet), "actual packet validator rejected the 36-byte force packet");
            byte[] truncated = new byte[35]; Array.Copy(packet, truncated, truncated.Length);
            byte[] extended = new byte[37]; Array.Copy(packet, extended, packet.Length);
            byte[] nanForce = (byte[])packet.Clone(); Buffer.BlockCopy(BitConverter.GetBytes(float.NaN), 0, nanForce, 32, 4);
            Require(!ValidateFixtureHitPacket(truncated) && !ValidateFixtureHitPacket(extended)
                && !ValidateFixtureHitPacket(nanForce), "actual packet validator accepted malformed length or NaN force");
        }
        private static void HostHit(bool deferred, bool fixedDirection, bool boss, float damage = 100, bool delayed = false)
        {
            Pair pair = Setup();
            InstantDamageOneEnemyProjectile single = Single(pair);
            single.baseData.damage = damage;
            AIActor replica = pair.replica.actor;
            replica.healthHaver.IsBoss = boss;
            replica.knockbackDoer = replica.gameObject.AddComponent<KnockbackDoer>();
            replica.specRigidbody.knockbackDoer = replica.knockbackDoer;
            if (fixedDirection) { single.HasFixedKnockbackDirection = true; single.FixedKnockbackDirection = 90; }
            Projectile.s_delayPlayerDamage = delayed;
            Run(single);
            Vector2 impulse = fixedDirection ? Vector2.up : (replica.CenterPosition - pair.player.CenterPosition).normalized;
            float force = delayed ? 0 : replica.knockbackDoer.deathMultiplier * single.baseData.force;
            HitPacket(pair, 1, impulse, force, damage);
            Require(single.deaths == 1 && FixtureEffects.events.Contains("flash") && FixtureEffects.events.Contains("sticky")
                && FixtureEffects.events.Contains("hit-vfx") && FixtureEffects.events.Contains("die"),
                "native Move lost white flash, sticky friction, hit VFX, or same-call death");
            AIActor authority = pair.authority.actor;
            authority.IsGone = true; authority.nativeEngaged = false; authority.specRigidbody = null;
            authority.healthHaver.IsDead = true; authority.healthHaver.IsBoss = boss;
            authority.knockbackDoer = authority.gameObject.AddComponent<KnockbackDoer>();
            pair.player.stats.bossMultiplier = 9;
            Deliver(pair, pair.client.sent[0], deferred);
            HealthHaver health = authority.healthHaver;
            Require(health.calls == 1 && Near(health.lastDamage, damage) && health.lastDirection == Vector2.zero
                && health.lastSource == "primaryplayer" && health.lastCategory == DamageCategory.Normal,
                "host changed native damage amount, source, or zero-vector damage direction");
            Require(authority.knockbackDoer.calls == (delayed ? 0 : 1) && Near(authority.knockbackDoer.lastForce, force)
                && (delayed || (Near(authority.knockbackDoer.lastDirection.x, impulse.x) && Near(authority.knockbackDoer.lastDirection.y, impulse.y))),
                "host lost independent death-multiplied knockback impulse");
            Ack(pair, pair.client.sent[0], damage, 100 - damage);
        }
        private static void RejectHostTarget(bool nonnormal)
        {
            Pair pair = Setup();
            InstantDamageOneEnemyProjectile single = Single(pair); Run(single);
            AIActor authority = pair.authority.actor;
            if (nonnormal) authority.IsNormalEnemy = false;
            else authority.gameObject.activeInHierarchy = false;
            byte[] packet = pair.client.sent[0];
            Deliver(pair, packet, false);
            Require(authority.healthHaver.calls == 0 && authority.knockbackDoer == null,
                "host applied instant damage to a nonnormal or inactive actor");
            Ack(pair, packet, 0, 0);
        }
        private static void RetryAndDuplicate()
        {
            Pair pair = Setup();
            InstantDamageOneEnemyProjectile single = Single(pair);
            pair.replica.actor.knockbackDoer = pair.replica.actor.gameObject.AddComponent<KnockbackDoer>();
            Run(single);
            byte[] packet = pair.client.sent[0];
            Time.unscaledTime = .16f;
            pair.client.RetryFixtureHits();
            Require(pair.client.sent.Count == 2 && BitConverter.ToUInt32(pair.client.sent[1], 12) == BitConverter.ToUInt32(packet, 12),
                "client did not retry the pending instant hit with the same sequence");
            Deliver(pair, packet, false);
            Ack(pair, packet, 100, 0);
            Instance = pair.host;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            Instance = pair.client;
            Require(pair.authority.actor.healthHaver.calls == 1 && pair.host.acks.Count == 2,
                "host retry path reapplied damage or failed to replay its cached acknowledgement");
            byte[] retryAck = pair.host.acks[1];
            Require(retryAck[4] == MsgEnemyHitAck && BitConverter.ToUInt32(retryAck, 8) == BitConverter.ToUInt32(packet, 12)
                && Near(BitConverter.ToSingle(retryAck, 12), 100) && Near(BitConverter.ToSingle(retryAck, 16), 0),
                "host retry did not replay the original applied-damage ACK");
            pair.client.ReceiveFixtureAck(pair.host.acks[1]);
            Require(pair.client.pendingEnemyHits.Count == 0, "cached ACK failed to clear the retried client hit");
        }
        private static void Selection()
        {
            Pair pair = Setup();
            pair.player.unadjustedAimPoint = new Vector3(8, 9, 0);
            pair.replica.actor.knockbackDoer = pair.replica.actor.gameObject.AddComponent<KnockbackDoer>();
            AddReplica(pair, 2, 8, 9, 2, FixtureVectors.Room);
            AddReplica(pair, 3, 9, 9, 1, FixtureVectors.Room);
            AddReplica(pair, 4, 9, 9, 2, FixtureVectors.OtherRoom);
            AIActor nonnormal = AddReplica(pair, 5, 8.1f, 9, 2, FixtureVectors.Room); nonnormal.IsNormalEnemy = false;
            AIActor inactive = AddReplica(pair, 6, 8.05f, 9, 2, FixtureVectors.Room); inactive.gameObject.activeInHierarchy = false;
            AIActor nativeOnly = Actor(8, 9); FixtureVectors.Room.activeEnemies.Add(nativeOnly);
            InstantDamageOneEnemyProjectile single = Single(pair); pair.player.unadjustedAimPoint = new Vector3(8, 9, 0);
            pair.replica.actor.enabled = false;
            Run(single);
            HitPacket(pair, 2, (new Vector2(8, 9) - pair.player.CenterPosition).normalized, 300);
            Require(single.deaths == 1 && pair.client.sent.Count == 1, "native Move did not stop after its one chosen target");
            Pair tie = Setup();
            AIActor tied = AddReplica(tie, 2, 3, 4, 2, FixtureVectors.Room);
            InstantDamageOneEnemyProjectile tieSingle = Single(tie); tie.player.unadjustedAimPoint = new Vector3(3, 4, 0);
            Run(tieSingle);
            Require(tie.client.sent.Count == 1 && BitConverter.ToUInt16(tie.client.sent[0], 8) == 1,
                "equal-distance targets no longer retain native active-list order");
        }
        private static void Offline()
        {
            Pair pair = Setup(); Instance = null;
            pair.replica.actor.enabled = true;
            pair.replica.actor.knockbackDoer = pair.replica.actor.gameObject.AddComponent<KnockbackDoer>();
            pair.replica.actor.specRigidbody.knockbackDoer = pair.replica.actor.knockbackDoer;
            InstantDamageOneEnemyProjectile single = Single(pair); pair.replica.actor.enabled = true;
            Run(single);
            Require(pair.client.sent.Count == 0 && pair.replica.actor.healthHaver.calls == 1
                && Near(pair.replica.actor.healthHaver.lastDamage, 100) && pair.replica.actor.knockbackDoer.calls == 1
                && Near(pair.replica.actor.knockbackDoer.lastForce, 300), "offline native damage/knockback changed: damageCalls="
                + pair.replica.actor.healthHaver.calls + " damage=" + pair.replica.actor.healthHaver.lastDamage
                + " knockCalls=" + pair.replica.actor.knockbackDoer.calls + " force=" + pair.replica.actor.knockbackDoer.lastForce);
        }
        private static void Run(InstantDamageOneEnemyProjectile single)
        { AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "Move").Invoke(single, null); }
        public static int Main(string[] arguments)
        {
            Harmony harmony = new Harmony("etgm.fixture.r18.single");
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            MethodInfo installer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallInstantSingleHooks");
            if (installer != null) installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
            string control = arguments.Length == 0 ? "Current" : arguments[0];
            if (control == "Current" || control == "Baseline" || control == "NoTargets" || control == "DisabledActor")
                Case("selection-own-aim", Selection);
            if (control == "Current")
            {
                Case("host-inline-zero-direction-and-force", delegate { HostHit(false, false, true); });
                Case("host-deferred-fixed-direction-and-force", delegate { HostHit(true, true, false); });
                Case("zero-damage-force", delegate { HostHit(false, false, false, 0); });
                Case("delayed-force-suppression", delegate { HostHit(false, false, false, 100, true); });
                Case("host-normal-active-eligibility", delegate { RejectHostTarget(true); RejectHostTarget(false); });
                Case("retry-duplicate-ack", RetryAndDuplicate);
                Case("offline-native-damage-and-knockback", Offline);
            }
            if (control == "BossMultiply") Case("boss-multiplier-control", delegate { HostHit(false, false, true); });
            if (control == "NoForce") Case("force-field-control", delegate { HostHit(false, false, false); });
            if (control == "WrongDamageDirection") Case("damage-direction-control", delegate { HostHit(false, true, false); });
            Console.WriteLine("INSTANT_SINGLE cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
