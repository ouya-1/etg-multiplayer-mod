using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FixtureAssertion : Exception { public FixtureAssertion(string message) : base(message) { } }
        private sealed class Pair
        {
            public EtgMultiplayerPlugin client, host;
            public AIActor replica, authority;
            public PlayerController player;
            public Gun gun;
            public Projectile projectile;
            public Peer connection = new Peer();
        }
        private static int cases, failures, errors;
        private static readonly MethodInfo Installer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallSwordDamageHooks");
        private static readonly MethodInfo NativeHit = AccessTools.Method(typeof(Gun), "DealSwordDamageToEnemy");
        private static void Require(bool condition, string message) { if (!condition) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < .0001f; }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; }
        }
        private static AIActor Actor()
        {
            AIActor actor = new AIActor();
            actor.healthHaver = new HealthHaver { gameActor = actor };
            actor.knockbackDoer = new KnockbackDoer { actor = actor };
            return actor;
        }
        private static Pair Setup()
        {
            Time.unscaledTime = 0;
            Pair pair = new Pair { player = new PlayerController(), replica = Actor(), authority = Actor() };
            pair.gun = new Gun(pair.player); pair.player.CurrentGun = pair.gun;
            pair.projectile = new Projectile(); pair.gun.DefaultModule.projectiles.Enqueue(pair.projectile);
            pair.gun.DefaultModule.projectiles.Enqueue(new Projectile { baseData = new ProjectileData { damage = 91, force = 97 } });
            GameManager.Instance = new GameManager { PrimaryPlayer = pair.player };
            pair.client = new EtgMultiplayerPlugin { IsClient = true };
            pair.host = new EtgMultiplayerPlugin { hosting = true, mySlot = 0 };
            pair.client.enemyStates.Add(1, new EnemyState { actor = pair.replica, floor = 2 });
            pair.host.enemyStates.Add(1, new EnemyState { actor = pair.authority, floor = 2 });
            Instance = pair.client; return pair;
        }
        private static float Hit(Pair pair, AIActor actor = null, float damage = -1, float force = -1)
        {
            float result = (float)NativeHit.Invoke(pair.gun, new object[] {
                actor ?? pair.replica, new Vector2(2, 7), new Vector2(-1, 11), 36f, damage, force });
            Require(pair.gun.DefaultModule.calls == 1, "sword selected a second projectile");
            Require(pair.projectile.hitEffects.calls == 1, "native sword impact was lost or duplicated");
            return result;
        }
        private static byte[] Packet(Pair pair, float damage = 5, float force = 13)
        {
            Require(pair.client.sent.Count == 1, "sword did not queue one damage request");
            byte[] packet = pair.client.sent[0];
            Require(packet.Length == 36 && packet[6] == 0x80, "sword force payload missing");
            Require(Near(BitConverter.ToSingle(packet, 32), force) && Near(BitConverter.ToSingle(packet, 16), damage),
                "sword selected force or damage changed");
            Require(Near(BitConverter.ToSingle(packet, 20), -3) && Near(BitConverter.ToSingle(packet, 24), 4)
                && packet[7] == 0 && BitConverter.ToInt32(packet, 28) == 0
                && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue, "sword native damage arguments changed");
            Require(pair.replica.healthHaver.calls == 0, "client applied authoritative damage");
            return packet;
        }
        private static void Deliver(Pair pair, byte[] packet, bool deferred)
        {
            Require(IsCompletePacket(packet), "real IsCompletePacket rejected outgoing hit");
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0, "sword was not deferred once");
                Require(pair.authority.events.Count == 0, "sword applied before queue drain");
                pair.host.DrainDeferredHostHits(1);
            }
        }
        private static void Landed(Pair pair, float damage = 5, float force = 13)
        {
            HealthHaver health = pair.authority.healthHaver; KnockbackDoer knockback = pair.authority.knockbackDoer;
            Require(health.calls == 1 && Near(health.lastDamage, damage) && health.lastSource == "etgm-player-1"
                && Near(health.lastDirection.x, -3) && Near(health.lastDirection.y, 4)
                && health.lastCategory == DamageCategory.Normal && health.lastTypes == CoreDamageTypes.None
                && !health.lastFrames && !health.lastCaps && health.lastCollider == null, "host sword damage changed");
            Require(knockback.calls == 1 && Near(knockback.force, force) && Near(knockback.direction.x, -3)
                && Near(knockback.direction.y, 4), "host sword knockback missing or changed");
            Require(string.Join(",", pair.authority.events) == "damage,knockback", "host native call order changed");
            Require(pair.host.appliedHitOrdinal == 1 && pair.host.applyingHitSlot == -1, "host hit bookkeeping changed");
        }
        private static void Ack(Pair pair, float damage, float remaining)
        {
            Require(pair.host.acks.Count > 0, "host ACK missing");
            byte[] ack = pair.host.acks[pair.host.acks.Count - 1];
            Require(BitConverter.ToUInt32(ack, 8) == 1 && Near(BitConverter.ToSingle(ack, 12), damage)
                && Near(BitConverter.ToSingle(ack, 16), remaining), "host ACK health or sequence changed");
            Instance = pair.client; pair.client.HandleEnemyHitAck(ack);
            Require(pair.client.pendingEnemyHits.Count == 0, "ACK did not clear pending hit");
        }
        private static void Local(bool deferred, float damage = -1, float force = -1, bool boss = false)
        {
            Pair pair = Setup(); pair.replica.healthHaver.IsBoss = pair.authority.healthHaver.IsBoss = boss;
            if (boss) pair.player.ActorName = "primaryplayer";
            float nativeDamage = damage > 0 ? damage : 5, nativeForce = force > 0 ? force : 13;
            Require(Near(Hit(pair, damage: damage, force: force), nativeDamage), "native return damage changed");
            float expected = nativeDamage * (boss ? 3 : 1);
            Deliver(pair, Packet(pair, expected, nativeForce), deferred); Landed(pair, expected, nativeForce);
            Ack(pair, expected, 100 - expected);
        }
        private static void Retry(bool deferred)
        {
            Pair pair = Setup(); Hit(pair);
            byte[] packet = pair.client.sent[0];
            Time.unscaledTime = .16f; pair.client.TickCombat(.16f);
            Require(pair.client.sent.Count == 2 && ReferenceEquals(packet, pair.client.sent[1]), "retry changed the queued request");
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.acks.Count == 0 && pair.host.deferredHostHitCount == 1, "queued retry duplicated work or ACKed early");
                pair.host.DrainDeferredHostHits(1);
            }
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            Landed(pair); Ack(pair, 5, 95);
            Time.unscaledTime = .32f; pair.client.TickCombat(.16f);
            Require(pair.client.sent.Count == 2, "ACK did not stop retry");
        }
        private static void NativeControl(bool host)
        {
            Pair pair = Setup(); Instance = host ? pair.host : null;
            pair.player.ActorName = "primaryplayer";
            pair.authority.healthHaver.IsBoss = true;
            Hit(pair, pair.authority, 7, 23);
            Require(pair.client.sent.Count == 0 && pair.host.sent.Count == 0
                && Near(pair.authority.healthHaver.currentHealth, 79)
                && pair.authority.knockbackDoer.calls == 1 && Near(pair.authority.knockbackDoer.force, 23)
                && string.Join(",", pair.authority.events) == "damage,knockback", "native host or offline semantics changed");
        }
        private static void BossSource(bool deferred, bool overridden, string source = null)
        {
            Pair native = Setup();
            if (source != null) native.player.ActorName = source;
            native.authority.healthHaver.IsBoss = true;
            Instance = native.host;
            float damage = overridden ? 7 : 5, force = overridden ? 23 : 13;
            Require(Near(Hit(native, native.authority, overridden ? damage : -1, overridden ? force : -1), damage),
                "native host sword return damage changed");
            Require(native.authority.healthHaver.lastSource == native.player.ActorName
                && Near(native.authority.healthHaver.currentHealth, 100 - damage)
                && native.client.sent.Count == 0 && native.host.sent.Count == 0,
                "nonprimary native Boss source unexpectedly multiplied or queued");
            Pair client = Setup();
            if (source != null) client.player.ActorName = source;
            Require(client.player.ActorName == native.player.ActorName, "host and client source model differs");
            client.replica.healthHaver.IsBoss = client.authority.healthHaver.IsBoss = true;
            Require(Near(Hit(client, damage: overridden ? damage : -1, force: overridden ? force : -1), damage),
                "native client sword return damage changed");
            Require(client.client.sent.Count == 1, "sword did not queue one damage request");
            byte[] packet = Packet(client, BitConverter.ToSingle(client.client.sent[0], 16), force);
            Deliver(client, packet, deferred);
            Console.WriteLine("SWORD_BOSS_SOURCE source=" + client.player.ActorName + " deferred=" + deferred
                + " override=" + overridden + " nativeHealth=" + native.authority.healthHaver.currentHealth
                + " clientHealth=" + client.authority.healthHaver.currentHealth
                + " wireDamage=" + BitConverter.ToSingle(packet, 16));
            Require(Near(client.authority.healthHaver.currentHealth, native.authority.healthHaver.currentHealth),
                "Boss source host/client health mismatch");
            Landed(client, damage, force);
            Require(Near(client.authority.knockbackDoer.force, native.authority.knockbackDoer.force)
                && string.Join(",", native.authority.events) == "damage,knockback", "Boss source native knockback changed");
            Ack(client, damage, native.authority.healthHaver.currentHealth);
        }
        private static void NonfiniteForce(bool deferred)
        {
            foreach (float force in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Pair pair = Setup(); Hit(pair);
                byte[] packet = new byte[36];
                Array.Copy(pair.client.sent[0], packet, pair.client.sent[0].Length);
                packet[6] = 0x80;
                Buffer.BlockCopy(BitConverter.GetBytes(force), 0, packet, 32, 4);
                Require(IsCompletePacket(packet), "real shape boundary rejected complete nonfinite request");
                Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
                Require(pair.authority.events.Count == 0 && pair.host.deferredHostHitCount == 0
                    && pair.host.hitHistories.Count == 0 && pair.host.acks.Count == 0,
                    "nonfinite sword force reached host damage or queue");
                Buffer.BlockCopy(BitConverter.GetBytes(13f), 0, packet, 32, 4);
                Deliver(pair, packet, deferred); Landed(pair); Ack(pair, 5, 95);
            }
        }
        private static void CompletePacketShape()
        {
            Require(!IsCompletePacket(null), "real IsCompletePacket accepted null");
            for (int flags = 0; flags <= byte.MaxValue; flags++)
                for (int length = 0; length <= 37; length++)
                {
                    byte[] packet = new byte[length];
                    if (length >= 4) Buffer.BlockCopy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
                    if (length >= 5) packet[4] = MsgEnemyHit;
                    if (length >= 7) packet[6] = (byte)flags;
#if NON_AUTHORITY_HIT_PROTOCOLS
                    if (length >= 7 && ((flags & 0xFC) == EnemyHitDevolver || (flags & 0xFC) == EnemyHitFreeze
                        || (flags & 0xFC) == EnemyHitWolf
                        || ((flags & 0xFC) == EnemyHitNativePlayerExplosion && length > 32))) continue;
#endif
                    bool valid = IsCompletePacket(packet);
#if NON_AUTHORITY_HIT_PROTOCOLS
                    if ((flags & 0xFC) == EnemyHitInstantSingle)
                        Require(valid == (length == 36), "real IsCompletePacket changed instant single hit length");
                    else if ((flags & 0xFC) == EnemyHitBlackHoleNova || (flags & 0xFC) == EnemyHitNativeBlueGuon)
                        Require(valid == (length == 32), "real IsCompletePacket changed native 32-byte hit length");
                    else
#endif
                    if (length >= 32 && length < 36 && (flags & 0x80) != 0)
                        Require(!valid, "real IsCompletePacket accepted a short sword packet");
                    else
                        Require(valid == (length >= 32), "real IsCompletePacket changed other hit lengths");
                    if (length >= 4)
                    {
                        packet[0] ^= 0xff;
                        Require(!IsCompletePacket(packet), "real IsCompletePacket accepted foreign magic");
                    }
                }
        }
        private static void RunCases()
        {
            Case("installer", delegate {
                Require(Installer != null, "sword installer is absent");
                Patches patches = Harmony.GetPatchInfo(NativeHit);
                Require(patches != null && patches.Transpilers.Count == 1, "sword transpiler not installed once");
            });
            Case("default-inline", delegate { Local(false); });
            Case("default-deferred", delegate { Local(true); });
            Case("override-inline", delegate { Local(false, 7, 23); });
            Case("override-deferred", delegate { Local(true, 7, 23); });
            Case("nonpositive-override", delegate { Local(false, 0, 0); });
            Case("boss-inline", delegate { Local(false, boss: true); });
            Case("boss-deferred", delegate { Local(true, 7, 23, true); });
            Case("single-random-selection", delegate {
                Pair pair = Setup(); Hit(pair); Deliver(pair, Packet(pair), false); Landed(pair);
            });
            Case("switch-gun", delegate {
                Pair pair = Setup(); pair.gun.DefaultModule.selected = delegate { pair.player.CurrentGun = new Gun(pair.player); };
                Hit(pair); Deliver(pair, Packet(pair), true); Landed(pair);
            });
            Case("retry-inline", delegate { Retry(false); });
            Case("retry-deferred", delegate { Retry(true); });
            Case("zero-and-fatal", delegate {
                foreach (bool deferred in new[] { false, true }) foreach (bool fatal in new[] { false, true })
                {
                    Pair pair = Setup(); pair.authority.healthHaver.vulnerable = fatal;
                    if (fatal) pair.authority.healthHaver.currentHealth = 2;
                    Hit(pair); Deliver(pair, pair.client.sent[0], deferred); Landed(pair); Ack(pair, fatal ? 2 : 0, fatal ? 0 : 100);
                }
            });
            Case("zero-native-force", delegate {
                Pair pair = Setup(); pair.projectile.baseData.force = 0;
                Hit(pair); Deliver(pair, Packet(pair, force: 0), true); Landed(pair, force: 0);
            });
            Case("absent-knockback", delegate {
                Pair pair = Setup(); pair.authority.knockbackDoer = null;
                Hit(pair); Deliver(pair, pair.client.sent[0], true); Ack(pair, 5, 95);
                Require(string.Join(",", pair.authority.events) == "damage", "missing knockback blocked damage");
            });
            Case("host-native", delegate { NativeControl(true); });
            Case("offline-native", delegate { NativeControl(false); });
            Case("ordinary-after-sword", delegate {
                Pair pair = Setup(); Hit(pair); pair.client.sent.Clear();
                pair.replica.healthHaver.IsBoss = pair.authority.healthHaver.IsBoss = true;
                pair.replica.healthHaver.ApplyDamage(4, new Vector2(-3, 4), "primaryplayer");
                byte[] packet = pair.client.sent[0];
                Require(packet.Length == 32 && packet[6] == 0 && Near(BitConverter.ToSingle(packet, 16), 12), "ordinary damage inherited sword data");
                Deliver(pair, packet, false);
                Require(pair.authority.knockbackDoer.calls == 0 && Near(pair.authority.healthHaver.currentHealth, 88), "ordinary host damage or Boss multiplier changed");
            });
            Case("legacy-flags", delegate {
                foreach (byte flag in new byte[] { 4, 8, 16, 32, 64 }) foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); pair.replica.healthHaver.ApplyDamage(5, new Vector2(-3, 4), "primaryplayer");
                    byte[] packet = pair.client.sent[0]; packet[6] = flag;
                    Deliver(pair, packet, deferred);
                    Require(pair.authority.knockbackDoer.calls == 0 && Near(pair.authority.healthHaver.currentHealth, 95), "legacy hit gained sword knockback");
                }
            });
            Case("session-disabled", delegate {
                Pair pair = Setup(); pair.client.sessionStarted = false; Hit(pair);
                Require(pair.client.sent.Count == 0 && pair.replica.healthHaver.calls == 0
                    && pair.replica.knockbackDoer.calls == 1, "inactive client native behavior changed");
            });
            Case("complete-packet-shape", CompletePacketShape);
            Case("nonfinite-force-inline", delegate { NonfiniteForce(false); });
            Case("nonfinite-force-deferred", delegate { NonfiniteForce(true); });
            Case("negative-native-force", delegate {
                Pair pair = Setup(); pair.projectile.baseData.force = -7;
                Hit(pair); Deliver(pair, Packet(pair, force: -7), true); Landed(pair, force: -7);
            });
            Case("native-source-boss-default-inline", delegate { BossSource(false, false); });
            Case("native-source-boss-default-deferred", delegate { BossSource(true, false); });
            Case("native-source-boss-override-inline", delegate { BossSource(false, true); });
            Case("native-source-boss-override-deferred", delegate { BossSource(true, true); });
            Case("nonprimary-source-boss-inline", delegate { BossSource(false, false, "fixture-other-sword-owner"); });
            Case("nonprimary-source-boss-deferred", delegate { BossSource(true, true, "fixture-other-sword-owner"); });
            Case("ordinary-native-source-boss", delegate {
                Pair pair = Setup(); pair.replica.healthHaver.IsBoss = pair.authority.healthHaver.IsBoss = true;
                pair.replica.healthHaver.ApplyDamage(4, new Vector2(-3, 4), pair.player.ActorName);
                Require(pair.client.sent.Count == 1, "ordinary native source did not queue");
                byte[] packet = pair.client.sent[0];
                Require(packet.Length == 32 && packet[6] == 0 && Near(BitConverter.ToSingle(packet, 16), 12),
                    "ordinary flag zero Boss behavior changed");
                Deliver(pair, packet, true);
                Require(pair.authority.knockbackDoer.calls == 0 && Near(pair.authority.healthHaver.currentHealth, 88),
                    "ordinary flag zero gained sword behavior");
                Ack(pair, 12, 88);
            });
        }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.fixture.sword.1329");
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            if (Installer != null) Installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
            RunCases();
            Console.WriteLine("SWORD_DAMAGE cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
