using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public class GameObject { }
}

public class HealthHaver { }
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
}
public sealed class PlayerController
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
}
public sealed class Gun { public int PickupObjectId; }
public class PassiveItem { }
public class BulletStatusEffectItem : PassiveItem { public bool AppliesFreeze, AppliesDamageOverTime, AppliesFire; }
public class ChaosBulletsItem : PassiveItem { public float FreezeModifierWeight, PoisonModifierWeight, BurnModifierWeight; }
public class DevolverModifier { }
public class GameActorEffect { public string effectIdentifier; }
public class GameActorFreezeEffect : GameActorEffect { public float FreezeAmount; }
public class GameActorHealthEffect : GameActorEffect { }
public class GameActorFireEffect : GameActorHealthEffect { }
public class GameActor
{
    public int nativeFreeze;
    [MethodImpl(MethodImplOptions.NoInlining)] public void ApplyEffect(GameActorEffect effect, float sourcePartialAmount, Projectile projectile)
    { nativeFreeze++; }
}
public sealed class AIActor : GameActor
{
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly string EnemyGuid = "11223344112233445566778899aabbcc";
    public int nativeTransmog;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Transmogrify(AIActor target, GameObject effect) { nativeTransmog++; }
}
public sealed class PlayerOrbital { public PlayerController Owner; }
public sealed class BreakableShieldController { public PlayerController ownerPlayer; }
public sealed class SpeculativeRigidbody
{
    public Projectile projectile;
    public object component;
    public T GetComponent<T>() where T : class { return component as T; }
}
public sealed class CollisionData
{
    public SpeculativeRigidbody OtherRigidbody;
    public AIActor target, replacement;
    public GameActorFreezeEffect freeze;
    public Action head, tail;
}

public class Projectile
{
    public object Owner;
    public bool CanTransmogrify, AppliesCharm, AppliesCheese, AppliesFreeze, AppliesStun, AppliesPoison, AppliesFire;
    public Gun PossibleSourceGun;
    public readonly List<GameActorEffect> statusEffectsToApply = new List<GameActorEffect>();
    public bool collidesWithProjectiles;
    public int projectileHitHealth;
    public T GetComponent<T>() where T : class { return null; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Collide(CollisionData collision) { OnRigidbodyCollision(collision); }
    [MethodImpl(MethodImplOptions.NoInlining)] protected virtual void OnRigidbodyCollision(CollisionData rigidbodyCollision)
    {
        if (rigidbodyCollision.head != null) rigidbodyCollision.head();
        if (rigidbodyCollision.target != null)
        {
            EtgMultiplayer.EtgMultiplayerPlugin.InjectDamage(rigidbodyCollision.target);
            if (rigidbodyCollision.freeze != null)
                rigidbodyCollision.target.ApplyEffect(rigidbodyCollision.freeze, 0.5f, this);
            if (rigidbodyCollision.replacement != null)
                rigidbodyCollision.target.Transmogrify(rigidbodyCollision.replacement, null);
        }
        if (rigidbodyCollision.tail != null) rigidbodyCollision.tail();
    }
}

public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int EnemyId = 37;
        private static EtgMultiplayerPlugin Instance;
        private static int checks, failures;
        private bool hosting, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private bool IsClient = true, sessionStarted = true;
        private int myFloor = 1;
        private uint contactProjectileId;
        private object manualPeer;
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>(), hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private readonly List<string> trace = new List<string>();
        private readonly EnemyState enemy = new EnemyState { floor = 1 };
        private readonly PickupMap pickupWireMap = new PickupMap();
        private sealed class PickupMap { public int ToWirePickupId(int localId) { return localId; } }
        private sealed class PendingEnemyHit { public byte[] packet; }
        private sealed class EnemyState { public int floor; }
        private static void Check(bool match, string name)
        {
            checks++;
            if (!match) failures++;
            Console.WriteLine((match ? "PASS " : "FAIL ") + name);
        }
        private bool TryFindEnemy(HealthHaver health, out int id, out EnemyState state)
        { id = EnemyId; state = enemy; return true; }
        private void QueueEnemyHit(int id, EnemyState state, float damage, Vector2 direction, CoreDamageTypes types,
            DamageCategory category, bool ignoreFrames, object collider, bool ignoreCaps, byte kind)
        {
            byte[] packet = new byte[32];
            packet[6] = kind;
            ProjectileWire.WriteSingle(packet, 8, damage);
            PendingEnemyHit pending = new PendingEnemyHit { packet = packet };
            if (!HoldDevolverHit(id, packet, pending)) SendTo(packet, manualPeer);
        }
        public static void InjectDamage(AIActor actor)
        {
            Instance.QueueEnemyHit(EnemyId, Instance.enemy, 7f, Vector2.zero, CoreDamageTypes.None,
                DamageCategory.Normal, false, null, false, 0);
        }
        private static bool TryDescribeFreezeEffect(GameActorFreezeEffect effect, out FreezeEffectSource source)
        { source = new FreezeEffectSource { pickup = 51 }; return true; }
        private static bool TryDescribeHealthEffect(GameActorHealthEffect effect, out FreezeEffectSource source)
        { source = default(FreezeEffectSource); return false; }
        private static bool TryDescribeDirectGunStatus(Projectile shot, GameActorEffect effect, out FreezeEffectSource source)
        { source = default(FreezeEffectSource); return false; }
        private void TransformDevolverEnemy(AIActor actor, AIActor target, GameObject effect, int slot) { actor.Transmogrify(target, effect); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, object peer) { trace.Add("send"); packets.Add(packet); }
        private void QueueProjectileContact(uint id) { trace.Add("vitals:" + id); }
        private void QueueProjectileContact(uint id, bool shootable) { trace.Add("orbital:" + id + ":" + shootable); }
        private void SendCustomEnvironmentTrapRequest(int id, Vector2 position, byte direction)
        { trace.Add("trap:" + id + ":" + (int)position.x + ":" + direction); }
        private void LogBoth(string text) { }

        private static bool HasCombinedHit(EtgMultiplayerPlugin plugin, AIActor replacement)
        {
            if (plugin.packets.Count != 1) return false;
            byte[] packet = plugin.packets[0];
            return packet.Length == 72 && (packet[6] & 0xFC) == 0x2C && BitConverter.ToSingle(packet, 8) == 7f
                && packet[32] == 1 && BitConverter.ToUInt16(packet, 33) == 51 && BitConverter.ToSingle(packet, 40) == 30f
                && BitConverter.ToSingle(packet, 44) == 0.5f && packet[52] == 0
                && new Guid(packet.Skip(56).Take(16).ToArray()) == new Guid(replacement.EnemyGuid);
        }

        public static int Run()
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            Harmony harmony = new Harmony("etgm.collision.state.test");
            MethodInfo collision = AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision", new[] { typeof(CollisionData) });
            Exception installFault = null;
            try { plugin.InstallProjectedCollision(harmony); }
            catch (Exception error)
            {
                if (!(error is HarmonyException) && !(error is InvalidProgramException) && !(error is ArgumentException)) throw;
                installFault = error;
                Console.WriteLine("COLLISION_INSTALL " + error);
            }
            Patches table = Harmony.GetPatchInfo(collision);
            Check(table != null && table.Prefixes.Count == 3 && table.Prefixes.Select(patch => patch.PatchMethod.DeclaringType).Distinct().Count() == 3,
                "three unique declaring types");
            Check(installFault == null, "combined Harmony installation");
            if (installFault != null) return Finish();

            PlayerController player = GameManager.Instance.PrimaryPlayer;
            AIActor target = new AIActor(), replacement = new AIActor();
            Projectile statusShot = new Projectile { Owner = player, AppliesFreeze = true, CanTransmogrify = true };
            CollisionData statusCollision = new CollisionData { OtherRigidbody = new SpeculativeRigidbody(), target = target,
                replacement = replacement, freeze = new GameActorFreezeEffect { FreezeAmount = 30f },
                head = delegate { Check(plugin.devolverScope != null && plugin.devolverScope.projectile == statusShot, "status scope starts before collision body"); },
                tail = delegate { Check(plugin.packets.Count == 0 && plugin.devolverScope != null, "hit withheld until native collision tail"); plugin.trace.Add("tail"); } };
            statusShot.Collide(statusCollision);
            Check(HasCombinedHit(plugin, replacement), "wire contains damage then freeze and selected transmog");
            Check(target.nativeFreeze == 0 && target.nativeTransmog == 0, "no status side effects on client replica");
            Check(plugin.trace.SequenceEqual(new[] { "tail", "send" }) && plugin.devolverScope == null, "callback precedes single flush and scope clears");

            plugin.trace.Clear();
            Projectile hostile = new Projectile();
            plugin.remoteProjectileIds.Add(hostile, 123u);
            hostile.Collide(new CollisionData { OtherRigidbody = player.specRigidbody,
                head = delegate { Check(plugin.contactProjectileId == 123u, "player hit has vitals id during native collision"); },
                tail = delegate { plugin.trace.Add("tail"); plugin.remoteProjectileIds.Remove(hostile); } });
            Check(plugin.trace.SequenceEqual(new[] { "tail", "vitals:123" }) && plugin.localProjectileContacts.Contains(123u), "vitals queues retired contact after native tail");
            Check(plugin.contactProjectileId == 0u, "vitals clears after successful collision");

            plugin.trace.Clear();
            plugin.remoteProjectileIds.Add(hostile, 124u);
            hostile.Collide(new CollisionData { OtherRigidbody = new SpeculativeRigidbody { component = new PlayerOrbital { Owner = player } },
                tail = delegate { plugin.trace.Add("tail"); plugin.remoteProjectileIds.Remove(hostile); } });
            Check(plugin.trace.SequenceEqual(new[] { "tail", "orbital:124:False" }), "orbital queues distinct blocker contact after tail");
            plugin.trace.Clear();
            plugin.remoteProjectileIds.Add(hostile, 125u);
            hostile.collidesWithProjectiles = true;
            hostile.projectileHitHealth = 5;
            hostile.Collide(new CollisionData { OtherRigidbody = new SpeculativeRigidbody { projectile = statusShot },
                tail = delegate { plugin.trace.Add("tail"); hostile.projectileHitHealth -= 3; } });
            Check(plugin.trace.SequenceEqual(new[] { "tail", "trap:125:3:190" }), "shootable path reports native health delta without destruction");

            plugin.trace.Clear();
            plugin.packets.Clear();
            Exception fault = new InvalidOperationException("collision fixture body fault");
            Exception observed = null;
            try
            {
                hostile.Collide(new CollisionData { OtherRigidbody = player.specRigidbody, tail = delegate {
                    statusShot.Collide(statusCollision);
                    Check(plugin.contactProjectileId == 125u && plugin.devolverScope == null, "nested status hit preserves outer contact scope");
                    plugin.remoteProjectileIds.Remove(hostile);
                    throw fault;
                } });
            }
            catch (Exception error) { observed = error; }
            Check(ReferenceEquals(fault, observed), "same original exception propagates through all groups");
            Check(plugin.contactProjectileId == 0u, "thrown collision restores vitals id");
            Check(plugin.devolverScope == null && HasCombinedHit(plugin, replacement) && !plugin.trace.Contains("vitals:125"),
                "exception skips success-only contact but keeps nested status packet");

            observed = null;
            try { statusShot.Collide(new CollisionData { OtherRigidbody = new SpeculativeRigidbody(), tail = delegate { throw fault; } }); }
            catch (Exception error) { observed = error; }
            Check(ReferenceEquals(fault, observed) && plugin.devolverScope == null, "status scope unwinds its own thrown native collision");
            return Finish();
        }

        private static int Finish()
        {
            Console.WriteLine("COLLISION_STATE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class ProjectileCollisionStateEntry
    {
        public static int Main(string[] arguments)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string path = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            return EtgMultiplayerPlugin.Run();
        }
    }
}
