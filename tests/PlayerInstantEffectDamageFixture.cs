using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public static partial class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public struct Color { public static Color white { get { return new Color(); } } }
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
        public List<AIActor> activeEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
    }
    public class DungeonData
    {
        public readonly Dictionary<IntVector2, RoomHandler> rooms = new Dictionary<IntVector2, RoomHandler>();
        public bool CheckInBoundsAndValid(IntVector2 cell) { return rooms.ContainsKey(cell); }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return rooms[cell]; }
    }
}
public partial class Dungeon { public DungeonData data = new DungeonData(); }
public partial class AIActor
{
    public bool IsNormalEnemy = true;
    public Vector2 CenterPosition { get { return transform.position.XY(); } }
}
public partial class Projectile
{
    public ProjectileData baseData = new ProjectileData();
    public CoreDamageTypes damageTypes;
    public int deaths;
    public void DieInAir() { deaths++; FixtureEffects.events.Add("die"); UnityEngine.Object.Destroy(this); }
}
public class ProjectileData { public float damage = 7; }
public static class FixtureEffects { public static readonly List<string> events = new List<string>(); }
public class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public void FadeToColor(float duration, Color color, bool reverse, float delay) { FixtureEffects.events.Add("flash"); }
}
public class VFXPool { public void SpawnAtPosition(Vector2 position) { FixtureEffects.events.Add("vfx"); } }
public class ScreenShakeSettings { }
public partial class CameraController
{
    public void DoScreenShake(ScreenShakeSettings settings, Vector2 position, bool isPlayerGun)
    { FixtureEffects.events.Add("shake"); }
}
public class RadialBurstInterface
{
    public PlayerController owner;
    public Action onBurst;
    public void DoBurst(PlayerController player)
    { owner = player; FixtureEffects.events.Add("radial"); if (onBurst != null) onBurst(); }
}
public class ChainLightningModifier : BraveBehaviour { }
public class Exploder : MonoBehaviour
{
    public static void Explode(Vector3 position, ExplosionData data, Vector2 normal,
        Action onExplosionBegin = null, bool ignoreQueues = false,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, bool ignoreDamageCaps = false)
    {
        throw new NotSupportedException("Explosion execution is outside the instant effect fixture.");
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FixtureAssertion : Exception { public FixtureAssertion(string message) : base(message) { } }
        private const string HarmonyId = "etgm.fixture.instant-effect.1142";
        private static int cases, failures, errors;
        private static readonly MethodInfo StartMethod = AccessTools.Method(typeof(InstantProjectileEffectModifier), "Start");
        private static readonly MethodInfo Installer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallPlayerInstantEffectDamageHooks");
        private sealed class Pair
        {
            public EtgMultiplayerPlugin client, host;
            public EnemyState replica, authority;
            public PlayerController player;
            public Peer connection = new Peer();
        }
        private static void Require(bool condition, string message) { if (!condition) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < .0001f; }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.GetType().FullName + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; FixtureScheduler.Clear(); }
        }
        private static AIActor Actor(float horizontal, float vertical)
        {
            AIActor actor = new GameObject().AddComponent<AIActor>();
            actor.transform.position = new Vector3(horizontal, vertical, 0);
            actor.healthHaver = actor.gameObject.AddComponent<HealthHaver>();
            actor.healthHaver.aiActor = actor; actor.healthHaver.gameActor = actor;
            actor.specRigidbody = actor.gameObject.AddComponent<SpeculativeRigidbody>();
            actor.specRigidbody.UnitCenter = actor.CenterPosition;
            actor.healthHaver.specRigidbody = actor.specRigidbody;
            return actor;
        }
        private static void Cell(AIActor actor, RoomHandler room)
        {
            Vector2 center = actor.CenterPosition;
            GameManager.Instance.Dungeon.data.rooms[new IntVector2(Mathf.FloorToInt(center.x), Mathf.FloorToInt(center.y))] = room;
        }
        private static Pair Setup()
        {
            FixtureScheduler.Clear(); FixtureEffects.events.Clear(); Time.unscaledTime = 0;
            FixtureVectors.Room.activeEnemies.Clear(); FixtureVectors.OtherRoom.activeEnemies.Clear();
            Pair pair = new Pair();
            pair.player = new GameObject().AddComponent<PlayerController>(); pair.player.CurrentGun = new Gun();
            GameManager.Instance = new GameManager { PrimaryPlayer = pair.player, MainCameraController = new CameraController() };
            pair.client = new EtgMultiplayerPlugin { IsClient = true };
            pair.host = new EtgMultiplayerPlugin { hosting = true, mySlot = 0 };
            AIActor replica = Actor(3, 4), authority = Actor(3, 4);
            pair.replica = new EnemyState { actor = replica, floor = 2, replica = replica.gameObject.AddComponent<NetworkEnemyReplica>() };
            pair.authority = new EnemyState { actor = authority, floor = 2 };
            pair.client.enemyStates.Add(1, pair.replica); pair.host.enemyStates.Add(1, pair.authority);
            Cell(replica, FixtureVectors.Room); Instance = pair.client;
            return pair;
        }
        private static InstantProjectileEffectModifier Modifier(Pair pair)
        {
            GameObject root = new GameObject(); Projectile projectile = root.AddComponent<Projectile>();
            projectile.Owner = pair.player; projectile.baseData.damage = 12.5f; projectile.damageTypes = CoreDamageTypes.Fire | CoreDamageTypes.Ice;
            InstantProjectileEffectModifier modifier = root.AddComponent<InstantProjectileEffectModifier>();
            modifier.attachedProjectile = projectile; modifier.AdditionalVFX = new VFXPool();
            modifier.AdditionalScreenShake = new ScreenShakeSettings(); modifier.RadialModule = new RadialBurstInterface();
            return modifier;
        }
        private static IEnumerator Begin(InstantProjectileEffectModifier modifier)
        {
            int effectsBefore = FixtureEffects.events.Count;
            IEnumerator iterator = (IEnumerator)StartMethod.Invoke(modifier, null);
            Require(iterator.MoveNext() && iterator.Current == null, "native Start lost its initial one-frame yield");
            Require(FixtureEffects.events.Count == effectsBefore && modifier.projectile.deaths == 0, "effects ran before initial yield");
            return iterator;
        }
        private static void Finish(IEnumerator iterator)
        { Require(!iterator.MoveNext(), "native Start gained an extra yield"); }
        private static void Run(InstantProjectileEffectModifier modifier) { Finish(Begin(modifier)); }
        private static byte[] RawHit(byte flags, uint sequence = 1)
        {
            byte[] packet = new byte[32];
            Buffer.BlockCopy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgEnemyHit; packet[5] = 1; packet[6] = flags;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, packet, 8, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(ushort.MaxValue), 0, packet, 10, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(sequence), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(12.5f), 0, packet, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((int)(CoreDamageTypes.Fire | CoreDamageTypes.Ice)), 0, packet, 28, 4);
            return packet;
        }
        private static void Deliver(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.acks.Count == 0 && pair.host.deferredHostHitCount == 1, "valid request was not deferred");
                pair.host.DrainDeferredHostHits(1);
            }
            Instance = pair.client;
        }
        private static void Ack(Pair pair, byte[] packet, float applied, float remaining)
        {
            Require(pair.host.acks.Count == 1, "host did not emit exactly one ACK");
            byte[] ack = pair.host.acks[0];
            Require(ack[4] == MsgEnemyHitAck && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(packet, 12)
                && BitConverter.ToUInt16(ack, 20) == 1 && Near(BitConverter.ToSingle(ack, 12), applied)
                && Near(BitConverter.ToSingle(ack, 16), remaining), "ACK lost sequence entity or actual modeled health delta");
            pair.client.ReceiveFixtureAck(ack);
            Require(pair.client.pendingEnemyHits.Count == 0, "actual ACK dispatch did not release pending request");
        }
        private static void Packet(Pair pair)
        {
            Require(pair.client.sent.Count == 1, "local instant effect did not queue one request");
            byte[] packet = pair.client.sent[0];
            Require(packet.Length == 32 && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgEnemyHit
                && packet[5] == 1 && packet[6] == 0x20 && packet[7] == 0 && BitConverter.ToUInt16(packet, 8) == 1
                && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue && Near(BitConverter.ToSingle(packet, 16), 12.5f)
                && Near(BitConverter.ToSingle(packet, 20), 0) && Near(BitConverter.ToSingle(packet, 24), 0)
                && BitConverter.ToInt32(packet, 28) == (int)(CoreDamageTypes.Fire | CoreDamageTypes.Ice),
                "instant damage types amount category or default flags changed");
            PendingEnemyHit pending = pair.client.pendingEnemyHits[BitConverter.ToUInt32(packet, 12)];
            Require(pending.epoch == pair.client.sessionEpoch && pending.floor == pair.client.myFloor
                && Near(pending.nextSend, .15f) && Near(pending.expires, 4), "pending metadata changed");
            Require(pair.replica.actor.healthHaver.calls == 0, "replica took authoritative damage");
        }
        private static void NativeArguments(HealthHaver health)
        {
            Require(health.calls == 1 && Near(health.lastDamage, 12.5f) && health.lastSource == "projectile"
                && health.lastDirection == Vector2.zero && health.lastTypes == (CoreDamageTypes.Fire | CoreDamageTypes.Ice)
                && health.lastCategory == DamageCategory.Normal && !health.lastFrames && health.lastCollider == null
                && !health.lastCaps, "instant native damage arguments changed");
        }
        private static void Adapter(InstantProjectileEffectModifier modifier, Vector2 position, float radius, Action<AIActor, float> action)
        {
            MethodInfo method = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerInstantEffectEnemyAction");
            Require(method != null, "instant room adapter is absent");
            method.Invoke(null, new object[] { FixtureVectors.Room, position, radius, action, modifier });
        }
        private static void Local(bool deferred)
        {
            Pair pair = Setup(); Run(Modifier(pair)); Packet(pair);
            pair.authority.actor.IsGone = true; pair.authority.actor.nativeEngaged = false;
            pair.authority.actor.specRigidbody = null;
            Deliver(pair, pair.client.sent[0], deferred); NativeArguments(pair.authority.actor.healthHaver);
            Ack(pair, pair.client.sent[0], 12.5f, 87.5f);
        }
        private static void RunCases()
        {
            Case("installer-roslyn-movenext-and-outer-callback", delegate {
                Require(Installer != null, "instant installer is absent");
                MethodInfo moveNext = AccessTools.EnumeratorMoveNext(StartMethod);
                MethodInfo[] callbacks = PatchProcessor.GetOriginalInstructions(moveNext)
                    .Where(instruction => instruction.opcode == OpCodes.Ldftn).Select(instruction => instruction.operand as MethodInfo)
                    .Where(method => method.GetParameters().Length == 2 && method.GetParameters()[0].ParameterType == typeof(AIActor)).ToArray();
                Require(callbacks.Length == 1 && callbacks[0].DeclaringType == typeof(InstantProjectileEffectModifier)
                    && moveNext.DeclaringType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        .Any(field => field.Name == "<>4__this" && field.FieldType == typeof(InstantProjectileEffectModifier)),
                    "Roslyn iterator or outer callback shape changed");
                foreach (MethodInfo method in new[] { moveNext, callbacks[0] })
                    Require(Harmony.GetPatchInfo(method).Transpilers.Count(patch => patch.owner == HarmonyId) == 1,
                        "installer missed real Roslyn MoveNext or callback");
                var range = PatchProcessor.GetCurrentInstructions(moveNext);
                var damage = PatchProcessor.GetCurrentInstructions(callbacks[0]);
                Require(range.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerInstantEffectEnemyAction"))) == 1
                    && !range.Any(instruction => instruction.Calls(AccessTools.Method(typeof(RoomHandler), "ApplyActionToNearbyEnemies")))
                    && damage.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerInstantEffectDamage"))) == 1
                    && !damage.Any(instruction => instruction.Calls(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"))),
                    "installer did not replace the real range and damage calls");
            });
            Case("yield-move-to-other-room", delegate {
                Pair pair = Setup(); InstantProjectileEffectModifier modifier = Modifier(pair); IEnumerator iterator = Begin(modifier);
                Require(pair.client.sent.Count == 0, "request sent before initial yield");
                pair.player.CurrentRoom = FixtureVectors.Room;
                modifier.transform.position = new Vector3(100, 0, 0);
                pair.replica.actor.transform.position = new Vector3(103, 4, 0); Cell(pair.replica.actor, FixtureVectors.OtherRoom);
                Finish(iterator); Packet(pair);
            });
            Case("local-inline-ack", delegate { Local(false); });
            Case("local-deferred-ack", delegate { Local(true); });
            Case("strict-radius-ten", delegate {
                Pair pair = Setup(); InstantProjectileEffectModifier modifier = Modifier(pair);
                pair.replica.actor.transform.position = new Vector3(6, 8, 0); Cell(pair.replica.actor, FixtureVectors.Room);
                Run(modifier); Require(pair.client.sent.Count == 0, "exact radius ten was included");
                pair.replica.actor.transform.position = new Vector3(5.999f, 8, 0); Cell(pair.replica.actor, FixtureVectors.Room);
                Run(Modifier(pair)); Packet(pair);
            });
            Case("negative-radius-native-start", delegate {
                Pair pair = Setup(); pair.replica.actor.transform.position = new Vector3(40, 40, 0); Cell(pair.replica.actor, FixtureVectors.Room);
                InstantProjectileEffectModifier modifier = Modifier(pair); modifier.RoomDamageRadius = -1; Run(modifier); Packet(pair);
            });
            Case("adapter-linear-distance", delegate {
                Pair pair = Setup(); float distance = -1; int calls = 0;
                Adapter(Modifier(pair), Vector2.zero, 10, delegate(AIActor actor, float actual) { calls++; distance = actual; });
                Require(calls == 1 && Near(distance, 5), "range callback did not receive linear distance five");
            });
            Case("room-floor-nonreplica-and-parent-marker", delegate {
                Pair pair = Setup();
                for (int index = 2; index <= 5; index++)
                {
                    AIActor actor = Actor(index, 1); Cell(actor, index == 2 ? FixtureVectors.OtherRoom : FixtureVectors.Room);
                    if (index != 4) actor.gameObject.AddComponent<NetworkEnemyReplica>();
                    pair.client.enemyStates.Add(index, new EnemyState { actor = actor, floor = index == 3 ? 9 : 2 });
                    if (index == 5) GameManager.Instance.Dungeon.data.rooms.Remove(new IntVector2(5, 1));
                }
                pair.replica.replica.destroyed = true;
                GameObject parent = new GameObject(); parent.AddComponent<NetworkEnemyReplica>(); pair.replica.actor.transform.parent = parent.transform;
                Run(Modifier(pair)); Packet(pair);
            });
            Case("native-normal-health-gone-rules", delegate {
                Pair pair = Setup(); pair.replica.actor.IsNormalEnemy = false; Run(Modifier(pair));
                Require(pair.client.sent.Count == 0, "native lambda accepted nonnormal enemy");
                pair.replica.actor.IsNormalEnemy = true; HealthHaver health = pair.replica.actor.healthHaver;
                pair.replica.actor.healthHaver = null; Run(Modifier(pair));
                Require(pair.client.sent.Count == 0, "native lambda accepted missing health");
                pair.replica.actor.healthHaver = health; pair.replica.actor.IsGone = true;
                pair.replica.actor.specRigidbody = null; Run(Modifier(pair)); Packet(pair);
            });
            Case("boss-modified-damage-no-extra-multiplier", delegate {
                Pair pair = Setup(); pair.replica.actor.healthHaver.IsBoss = true; pair.player.stats.bossMultiplier = 9;
                Run(Modifier(pair)); Packet(pair); Deliver(pair, pair.client.sent[0], false);
                NativeArguments(pair.authority.actor.healthHaver); Ack(pair, pair.client.sent[0], 12.5f, 87.5f);
            });
            Case("resource390-execution-time-modified-damage", delegate {
                Pair pair = Setup(); InstantProjectileEffectModifier modifier = Modifier(pair);
                modifier.projectile.baseData.damage = 36; modifier.projectile.damageTypes = CoreDamageTypes.None;
                modifier.DoesWhiteFlash = modifier.DoesAdditionalScreenShake = modifier.DoesRadialProjectileModule = true;
                pair.replica.actor.healthHaver.IsBoss = true; pair.player.stats.bossMultiplier = 9;
                IEnumerator iterator = Begin(modifier); modifier.projectile.baseData.damage = 54;
                Finish(iterator);
                Require(pair.client.sent.Count == 1, "execution-time instant damage request is absent");
                byte[] packet = pair.client.sent[0];
                Require(packet[6] == 0x20 && Near(BitConverter.ToSingle(packet, 16), modifier.projectile.ModifiedDamage)
                    && Near(BitConverter.ToSingle(packet, 16), 54) && BitConverter.ToInt32(packet, 28) == 0,
                    "instant damage cached resource36 or multiplied Boss instead of reading execution-time ModifiedDamage");
                Deliver(pair, packet, false); Ack(pair, packet, 54, 46);
                Require(pair.authority.actor.healthHaver.lastSource == "projectile"
                    && pair.authority.actor.healthHaver.lastTypes == CoreDamageTypes.None
                    && string.Join(",", FixtureEffects.events) == "flash,vfx,shake,radial,die",
                    "resource390 source types or effect order changed");
            });
            Case("host-native-control", delegate {
                Pair pair = Setup(); Instance = pair.host; FixtureVectors.Room.activeEnemies.Add(pair.authority.actor);
                pair.authority.actor.IsGone = true; Run(Modifier(pair)); NativeArguments(pair.authority.actor.healthHaver);
                Require(pair.host.sent.Count == 0, "host local effect queued a client request");
            });
            Case("offline-native-control", delegate {
                Pair pair = Setup(); Instance = null; FixtureVectors.Room.activeEnemies.Add(pair.replica.actor);
                Run(Modifier(pair)); NativeArguments(pair.replica.actor.healthHaver);
            });
            Case("foreign-null-nonplayer-owner", delegate {
                foreach (int kind in new[] { 0, 1, 2 })
                {
                    Pair pair = Setup(); AIActor native = Actor(1, 1); FixtureVectors.Room.activeEnemies.Add(native);
                    InstantProjectileEffectModifier modifier = Modifier(pair);
                    modifier.projectile.Owner = kind == 0 ? (GameActor)new GameObject().AddComponent<PlayerController>()
                        : kind == 1 ? null : (GameActor)Actor(0, 0);
                    Run(modifier); NativeArguments(native.healthHaver);
                    Require(pair.client.sent.Count == 0 && pair.replica.actor.healthHaver.calls == 0, "foreign owner used local replica selection");
                }
            });
            Case("session-disabled-native-control", delegate {
                Pair pair = Setup(); pair.client.sessionStarted = false;
                AIActor native = Actor(1, 1); FixtureVectors.Room.activeEnemies.Add(native);
                Run(Modifier(pair)); NativeArguments(native.healthHaver); Require(pair.client.sent.Count == 0, "inactive session sent hit");
            });
            Case("yield-vfx-radial-die-preserved", delegate {
                Pair pair = Setup(); InstantProjectileEffectModifier modifier = Modifier(pair);
                modifier.DoesWhiteFlash = true; modifier.DoesAdditionalScreenShake = true; modifier.DoesRadialProjectileModule = true;
                modifier.RadialModule.onBurst = delegate {
                    pair.replica.actor.healthHaver.ApplyDamage(2, Vector2.zero, "primaryplayer");
                };
                Run(modifier);
                Require(string.Join(",", FixtureEffects.events) == "flash,vfx,shake,radial,die"
                    && modifier.RadialModule.owner == pair.player && modifier.projectile.deaths == 1,
                    "native effects radial ownership or death order changed");
                Require(pair.client.sent.Count == 2 && pair.client.sent[0][6] == 0x20 && pair.client.sent[1][6] == 0,
                    "instant scope leaked into radial ordinary damage or instant request missing");
            });
            Case("radial-nonplayer-guard-control", delegate {
                Pair pair = Setup(); InstantProjectileEffectModifier modifier = Modifier(pair);
                modifier.DoesRadialProjectileModule = true; modifier.projectile.Owner = Actor(0, 0); Run(modifier);
                Require(string.Join(",", FixtureEffects.events) == "vfx,die" && modifier.RadialModule.owner == null,
                    "native radial player-owner guard changed");
            });
            Case("host-flag32-inline-admission", delegate { HostAdmission(false); });
            Case("host-flag32-deferred-admission", delegate { HostAdmission(true); });
            Case("host-flag32-source-inline-deferred", delegate {
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); Deliver(pair, RawHit(0x20), deferred);
                    NativeArguments(pair.authority.actor.healthHaver); Ack(pair, RawHit(0x20), 12.5f, 87.5f);
                }
            });
            Case("host-nonnormal-zero-ack", delegate {
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); pair.authority.actor.IsNormalEnemy = false;
                    Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
                    pair.host.HandleEnemyHit(RawHit(0x20), new PeerHandle(), pair.connection); pair.host.DrainDeferredHostHits(1);
                    Require(pair.authority.actor.healthHaver.calls == 0 && pair.host.deferredHostHitCount == 0,
                        "host accepted nonnormal instant enemy");
                    Ack(pair, RawHit(0x20), 0, 0);
                }
            });
            Case("host-dead-health-floor-controls", delegate {
                foreach (int kind in new[] { 0, 1, 2 })
                {
                    Pair pair = Setup(); HealthHaver health = pair.authority.actor.healthHaver;
                    if (kind == 0) health.IsDead = true;
                    if (kind == 1) pair.authority.actor.healthHaver = null;
                    if (kind == 2) pair.authority.floor = 9;
                    Deliver(pair, RawHit(0x20), false);
                    Require(health.calls == 0, "host accepted dead missing-health or wrong-floor target"); Ack(pair, RawHit(0x20), 0, 0);
                }
            });
            Case("deferred-normal-recheck", delegate { Recheck(0); });
            Case("deferred-health-floor-recheck-controls", delegate { Recheck(1); Recheck(2); Recheck(3); });
            Case("queued-and-applied-duplicate", delegate {
                Pair pair = Setup(); Run(Modifier(pair)); Packet(pair); byte[] packet = pair.client.sent[0];
                Instance = pair.host; pair.host.hostHitBudget = 0;
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0, "queued duplicate produced early ACK or duplicate queue");
                pair.host.DrainDeferredHostHits(1); pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                Require(pair.authority.actor.healthHaver.calls == 1 && pair.host.acks.Count == 2
                    && pair.host.acks.All(ack => Near(BitConverter.ToSingle(ack, 12), 12.5f)), "duplicate changed cached ACK or repeated damage");
                pair.client.ReceiveFixtureAck(pair.host.acks[0]); pair.client.ReceiveFixtureAck(pair.host.acks[1]);
                Require(pair.client.pendingEnemyHits.Count == 0, "duplicate ACK changed pending state");
            });
            Case("zero-and-fatal-ack", delegate {
                foreach (bool fatal in new[] { false, true })
                {
                    Pair pair = Setup(); Run(Modifier(pair)); Packet(pair);
                    pair.authority.actor.healthHaver.vulnerable = fatal;
                    if (fatal) pair.authority.actor.healthHaver.currentHealth = 4;
                    Deliver(pair, pair.client.sent[0], true); Ack(pair, pair.client.sent[0], fatal ? 4 : 0, fatal ? 0 : 100);
                }
            });
            Case("ordinary-flags-multiplier-regression", delegate {
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); pair.replica.actor.healthHaver.IsBoss = true;
                    PixelCollider collider = new PixelCollider(); pair.replica.actor.specRigidbody.PixelColliders.Add(collider);
                    pair.authority.actor.specRigidbody.PixelColliders.Add(collider);
                    pair.replica.actor.healthHaver.ApplyDamage(7, new Vector2(3, 4), "primaryplayer", CoreDamageTypes.Ice,
                        DamageCategory.Unstoppable, true, collider, true);
                    Require(pair.client.sent.Count == 1 && pair.client.sent[0][6] == 3 && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 21),
                        "ordinary flags or Boss multiplier changed");
                    Deliver(pair, pair.client.sent[0], deferred); Ack(pair, pair.client.sent[0], 21, 79);
                    HealthHaver health = pair.authority.actor.healthHaver;
                    Require(health.lastSource == "etgm-player-1" && health.lastFrames && health.lastCaps && health.lastCollider == collider
                        && health.lastDirection == new Vector2(3, 4) && health.lastCategory == DamageCategory.Unstoppable,
                        "ordinary arguments changed");
                }
            });
            Case("explosion-flag4-regression", delegate { LegacyFlag(4); });
            Case("chain-flag8-regression", delegate { LegacyFlag(8); });
            Case("lifeorb-flag16-regression", delegate { LegacyFlag(16); });
#if BLACK_HOLE_NOVA
            Case("black-hole-nova-inline-and-deferred", delegate {
                foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup();
                    pair.authority.actor.nativeEngaged = false;
                    pair.authority.actor.specRigidbody = null;
                    Deliver(pair, RawHit(0x38), deferred);
                    Require(pair.authority.actor.healthHaver.calls == 1,
                        "black hole nova incorrectly requires engagement or an enabled collider");
                    NativeArguments(pair.authority.actor.healthHaver);
                    Ack(pair, RawHit(0x38), 12.5f, 87.5f);
                }
            });
            Case("black-hole-nova-native-targets", delegate {
                foreach (bool gone in new[] { false, true })
                {
                    Pair pair = Setup();
                    pair.authority.actor.IsGone = gone;
                    pair.authority.actor.IsNormalEnemy = gone;
                    Instance = pair.host; pair.host.hostHitBudget = 8;
                    pair.host.HandleEnemyHit(RawHit(0x38), new PeerHandle(), pair.connection);
                    Require(pair.authority.actor.healthHaver.calls == 0,
                        "black hole nova accepted a gone or nonnormal enemy");
                }
                Pair dead = Setup(); dead.authority.actor.healthHaver.IsDead = true;
                Deliver(dead, RawHit(0x38), false);
                Require(dead.authority.actor.healthHaver.calls == 1,
                    "black hole nova added a dead-state filter before native health evaluation");
            });
            Case("black-hole-nova-deferred-recheck", delegate {
                foreach (bool gone in new[] { false, true })
                {
                    Pair pair = Setup();
                    Instance = pair.host; pair.host.hostHitBudget = 0;
                    pair.host.HandleEnemyHit(RawHit(0x38), new PeerHandle(), pair.connection);
                    Require(pair.host.deferredHostHitCount == 1, "black hole nova did not enter actual deferred queue");
                    pair.authority.actor.IsGone = gone;
                    pair.authority.actor.IsNormalEnemy = gone;
                    pair.host.DrainDeferredHostHits(1);
                    Require(pair.authority.actor.healthHaver.calls == 0,
                        "deferred black hole nova ignored native target conditions");
                }
            });
#endif
        }
        private static void HostAdmission(bool deferred)
        {
            Pair pair = Setup(); pair.authority.actor.IsGone = true; pair.authority.actor.nativeEngaged = false;
            pair.authority.actor.specRigidbody = null; Deliver(pair, RawHit(0x20), deferred);
            Require(pair.authority.actor.healthHaver.calls == 1, "instant host incorrectly required Gone engagement or collider");
            NativeArguments(pair.authority.actor.healthHaver); Ack(pair, RawHit(0x20), 12.5f, 87.5f);
        }
        private static void Recheck(int kind)
        {
            Pair pair = Setup(); Instance = pair.host; pair.host.hostHitBudget = 0;
            pair.host.HandleEnemyHit(RawHit(0x20), new PeerHandle(), pair.connection);
            Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0, "recheck request was not queued");
            HealthHaver health = pair.authority.actor.healthHaver;
            if (kind == 0) pair.authority.actor.IsNormalEnemy = false;
            if (kind == 1) health.IsDead = true;
            if (kind == 2) pair.authority.floor = 9;
            if (kind == 3) pair.authority.actor.healthHaver = null;
            pair.host.DrainDeferredHostHits(1);
            Require(health.calls == 0, kind == 0 ? "deferred instant ignored current normal-enemy state" : "deferred health or floor gate changed");
            Ack(pair, RawHit(0x20), 0, 0);
        }
        private static void LegacyFlag(byte flag)
        {
            foreach (bool deferred in new[] { false, true })
            {
                Pair pair = Setup(); pair.replica.actor.healthHaver.IsBoss = true;
                HealthHaver target = pair.replica.actor.healthHaver;
                if (flag == 4)
                {
                    activePlayerExplosionSource = new PlayerExplosionSource {
                        player = pair.player, session = pair.client.wireSessionId, epoch = pair.client.sessionEpoch, floor = pair.client.myFloor };
                    ApplyPlayerExplosionDamage(target, 12.5f, Vector2.zero, "#EXPLOSION", CoreDamageTypes.Fire,
                        DamageCategory.Normal, false, null, false); activePlayerExplosionSource = null;
                }
                else if (flag == 8)
                {
                    ChainLightningModifier modifier = new GameObject().AddComponent<ChainLightningModifier>();
                    modifier.attachedProjectile = Modifier(pair).projectile;
                    ApplyPlayerChainLightningDamage(target, 12.5f, Vector2.zero, "Chain Lightning", CoreDamageTypes.Fire,
                        DamageCategory.Normal, false, null, false, modifier);
                }
                else ApplyPlayerLifeOrbBurstDamage(target, 12.5f, Vector2.zero, "Player ID 0", CoreDamageTypes.Fire,
                    DamageCategory.Normal, false, null, false, pair.player);
                Require(pair.client.sent.Count == 1 && pair.client.sent[0][6] == flag
                    && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 12.5f), "legacy adapter flag or Boss amount changed");
                pair.authority.actor.nativeEngaged = true; pair.authority.actor.specRigidbody = null;
                if (flag != 16) pair.authority.actor.IsGone = true;
                Deliver(pair, pair.client.sent[0], deferred); Ack(pair, pair.client.sent[0], 12.5f, 87.5f);
                Require(pair.authority.actor.healthHaver.lastSource == (flag == 4 ? "#EXPLOSION" : flag == 8 ? "Chain Lightning" : "etgm-player-1"),
                    "legacy host source changed");
                pair = Setup(); pair.authority.actor.nativeEngaged = false;
                if (flag == 16) pair.authority.actor.IsGone = true;
                Deliver(pair, RawHit(flag), false); Require(pair.authority.actor.healthHaver.calls == 0, "legacy admission gate changed");
                pair = Setup(); pair.authority.actor.nativeEngaged = true; Instance = pair.host; pair.host.hostHitBudget = 0;
                pair.host.HandleEnemyHit(RawHit(flag), new PeerHandle(), pair.connection);
                if (flag == 16) pair.authority.actor.IsNormalEnemy = false; else pair.authority.actor.nativeEngaged = false;
                pair.host.DrainDeferredHostHits(1); Require(pair.authority.actor.healthHaver.calls == 0, "legacy deferred gate changed");
            }
        }
        public static int Main()
        {
            Harmony harmony = new Harmony(HarmonyId);
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            if (Installer != null) Installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
            RunCases();
            Console.WriteLine("PLAYER_INSTANT_EFFECT cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
