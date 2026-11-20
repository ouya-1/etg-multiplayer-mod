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
            public EnemyState replica, authority;
            public PlayerController player;
            public Peer connection = new Peer();
        }
        private static int cases, failures, errors;
        private static readonly MethodInfo Installer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallKnifeDamageHooks");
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
        private static AIActor Actor(bool body = true)
        {
            GameObject root = new GameObject(); AIActor actor = root.AddComponent<AIActor>();
            actor.healthHaver = root.AddComponent<HealthHaver>(); actor.healthHaver.gameActor = actor;
            if (body) root.AddComponent<SpeculativeRigidbody>();
            return actor;
        }
        private static Pair Setup()
        {
            Time.unscaledTime = 0;
            Pair pair = new Pair(); pair.player = new GameObject().AddComponent<PlayerController>();
            GameManager.Instance = new GameManager { PrimaryPlayer = pair.player };
            pair.client = new EtgMultiplayerPlugin { IsClient = true };
            pair.host = new EtgMultiplayerPlugin { hosting = true, mySlot = 0 };
            pair.replica = new EnemyState { actor = Actor(), floor = 2 };
            pair.authority = new EnemyState { actor = Actor(), floor = 2 };
            pair.client.enemyStates.Add(1, pair.replica); pair.host.enemyStates.Add(1, pair.authority);
            Instance = pair.client; return pair;
        }
        private static KnifeShieldItem Item(PlayerController player, bool light = false, bool dual = false)
        {
            if (light) player.synergies.Add(CustomSynergyType.LIGHTKNIVES);
            if (dual) player.synergies.Add(CustomSynergyType.TWO_BLADES);
            KnifeShieldItem item = new GameObject().AddComponent<KnifeShieldItem>();
            item.knifePrefab = new GameObject(); item.knifeDeathVFX = new GameObject(); item.knifeDamage = 5;
            AccessTools.Method(typeof(KnifeShieldItem), "DoEffect").Invoke(item, new object[] { player });
            return item;
        }
        private static KnifeShieldEffect Effect(KnifeShieldItem item, bool secondary = false)
        { return (KnifeShieldEffect)AccessTools.Field(typeof(KnifeShieldItem), secondary ? "m_secondaryEffect" : "m_extantEffect").GetValue(item); }
        private static SpeculativeRigidbody[] Knives(KnifeShieldEffect effect)
        { return (SpeculativeRigidbody[])AccessTools.Field(typeof(KnifeShieldEffect), "m_knives").GetValue(effect); }
        private static SpeculativeRigidbody Hit(KnifeShieldEffect effect, SpeculativeRigidbody target, int index = 0)
        {
            SpeculativeRigidbody knife = Knives(effect)[index]; knife.Collide(target); return knife;
        }
        private static void Consumed(KnifeShieldEffect effect, SpeculativeRigidbody knife, int index = 0)
        {
            Require(Knives(effect)[index] == null && knife.gameObject.destroyed && knife.sprite.effects == 1,
                "native collision did not consume exactly one knife and emit one death effect");
            Require(Knives(effect)[1] != null && !Knives(effect)[1].gameObject.destroyed, "collision consumed another knife");
        }
        private static byte[] Packet(Pair pair, float expected = 5, int index = 0)
        {
            Require(pair.client.sent.Count > index, "local knife did not queue one request");
            byte[] packet = pair.client.sent[index];
            Require(packet.Length == 32 && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgEnemyHit
                && packet[5] == 1 && packet[6] == 0x40 && packet[7] == 0 && BitConverter.ToUInt16(packet, 8) == 1
                && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue && Near(BitConverter.ToSingle(packet, 16), expected)
                && Near(BitConverter.ToSingle(packet, 20), 0) && Near(BitConverter.ToSingle(packet, 24), 0)
                && BitConverter.ToInt32(packet, 28) == 0, "knife packet changed native damage arguments or dedicated flag");
            PendingEnemyHit pending = pair.client.pendingEnemyHits[BitConverter.ToUInt32(packet, 12)];
            Require(pending.epoch == 1 && pending.floor == 2 && Near(pending.nextSend, .15f) && Near(pending.expires, 4), "pending request metadata changed");
            Require(pair.replica.actor.healthHaver.calls == 0 && Near(pair.replica.actor.healthHaver.currentHealth, 100), "client applied authoritative knife damage");
            Require(ValidateFixturePacket(packet), "production packet validation rejected knife flag");
            return packet;
        }
        private static byte[] RawHit(byte flags = 0x40)
        {
            byte[] packet = new byte[32]; Buffer.BlockCopy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgEnemyHit; packet[5] = 1; packet[6] = flags;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, packet, 8, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(ushort.MaxValue), 0, packet, 10, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(1u), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(5f), 0, packet, 16, 4); return packet;
        }
        private static void Deliver(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0, "valid knife hit was not deferred");
                pair.host.DrainDeferredHostHits(1);
            }
            Instance = pair.client;
        }
        private static void Ack(Pair pair, byte[] packet, float applied, float remaining)
        {
            Require(pair.host.acks.Count == 1, "host did not emit exactly one acknowledgement");
            byte[] ack = pair.host.acks[0];
            Require(ack[4] == MsgEnemyHitAck && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(packet, 12)
                && BitConverter.ToUInt16(ack, 20) == 1 && Near(BitConverter.ToSingle(ack, 12), applied)
                && Near(BitConverter.ToSingle(ack, 16), remaining), "ACK sequence entity or health delta changed");
            pair.client.HandleEnemyHitAck(ack);
            Require(!pair.client.pendingEnemyHits.ContainsKey(BitConverter.ToUInt32(packet, 12)), "ACK left the request pending");
        }
        private static void NativeArguments(HealthHaver health, float damage)
        {
            Require(health.calls == 1 && Near(health.lastDamage, damage) && health.lastSource == "Knife Shield"
                && Near(health.lastDirection.x, 0) && Near(health.lastDirection.y, 0)
                && health.lastTypes == CoreDamageTypes.None && health.lastCategory == DamageCategory.Normal
                && !health.lastFrames && health.lastCollider == null && !health.lastCaps, "native knife arguments changed");
        }
        private static void Local(bool light, bool deferred, bool thrown = false)
        {
            Pair pair = Setup(); KnifeShieldItem item = Item(pair.player, light); KnifeShieldEffect effect = Effect(item);
            if (thrown)
            {
                AccessTools.Method(typeof(KnifeShieldItem), "DoOnCooldownEffect").Invoke(item, new object[] { pair.player });
                Require(!effect.IsActive && Knives(effect)[0].CollideWithTileMap, "native throw did not enter thrown state");
            }
            Consumed(effect, Hit(effect, pair.replica.actor.specRigidbody));
            float damage = light ? 15 : 5; byte[] packet = Packet(pair, damage);
            Require(pair.client.sent.Count == 1, "collision queued duplicate knife requests");
            Deliver(pair, packet, deferred); NativeArguments(pair.authority.actor.healthHaver, damage); Ack(pair, packet, damage, 100 - damage);
        }
        private static void Dual()
        {
            foreach (bool light in new[] { false, true })
            {
                Pair pair = Setup(); KnifeShieldItem item = Item(pair.player, light, true);
                KnifeShieldEffect first = Effect(item), second = Effect(item, true);
                Require(first != second && Near(second.circleRadius, first.circleRadius * 1.25f)
                    && Near(second.rotationDegreesPerSecond, -first.rotationDegreesPerSecond), "native TWO_BLADES configuration changed");
                AccessTools.Method(typeof(KnifeShieldItem), "DoOnCooldownEffect").Invoke(item, new object[] { pair.player });
                Require(!first.IsActive && !second.IsActive, "native dual throw left a ring active");
                Consumed(first, Hit(first, pair.replica.actor.specRigidbody));
                Consumed(second, Hit(second, pair.replica.actor.specRigidbody));
                float damage = light ? 15 : 5;
                byte[] firstPacket = Packet(pair, damage), secondPacket = Packet(pair, damage, 1);
                Require(pair.client.sent.Count == 2 && BitConverter.ToUInt32(firstPacket, 12) != BitConverter.ToUInt32(secondPacket, 12), "dual rings lost distinct sequences");
                Deliver(pair, firstPacket, false); Ack(pair, firstPacket, damage, 100 - damage); pair.host.acks.Clear();
                Deliver(pair, secondPacket, true); Ack(pair, secondPacket, damage, 100 - damage * 2);
                Require(pair.authority.actor.healthHaver.calls == 2, "dual rings lost an authoritative hit");
            }
        }
        private static void Retry(bool deferred)
        {
            Pair pair = Setup(); KnifeShieldEffect effect = Effect(Item(pair.player));
            Consumed(effect, Hit(effect, pair.replica.actor.specRigidbody)); byte[] packet = Packet(pair);
            Time.unscaledTime = .16f; pair.client.TickCombat(.16f);
            Require(pair.client.sent.Count == 2 && BitConverter.ToUInt32(pair.client.sent[1], 12) == BitConverter.ToUInt32(packet, 12), "production retry lost its sequence");
            Instance = pair.host; pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            pair.host.HandleEnemyHit(pair.client.sent[1], new PeerHandle(), pair.connection);
            if (deferred)
            {
                Require(pair.host.acks.Count == 0 && pair.host.deferredHostHitCount == 1, "queued retry produced a zero ACK or duplicate work");
                pair.host.DrainDeferredHostHits(1);
            }
            else Require(pair.host.acks.Count == 2, "applied retry did not replay ACK");
            pair.host.acks.Clear(); pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.connection);
            NativeArguments(pair.authority.actor.healthHaver, 5); Ack(pair, packet, 5, 95);
            Time.unscaledTime = .32f; pair.client.TickCombat(.16f);
            Require(pair.client.sent.Count == 2, "ACK did not stop production retries");
        }
        private static void HostAdmission(bool deferred)
        {
            Pair pair = Setup(); pair.authority.actor = Actor(false); pair.authority.actor.IsGone = true;
            Deliver(pair, RawHit(), deferred);
            Require(pair.authority.actor.healthHaver.calls == 1, "knife host added Gone engagement or body gates");
            NativeArguments(pair.authority.actor.healthHaver, 5); Ack(pair, RawHit(), 5, 95);
        }
        private static void RunCases()
        {
            Case("installer", delegate {
                Require(Installer != null, "knife installer is absent");
                Patches patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(KnifeShieldEffect), "HandleCollision"));
                Require(patches != null && patches.Transpilers.Count == 1, "actual collision transpiler was not installed once");
            });
            Case("ordinary-inline", delegate { Local(false, false); });
            Case("ordinary-deferred", delegate { Local(false, true); });
            Case("light-inline", delegate { Local(true, false); });
            Case("light-deferred", delegate { Local(true, true); });
            Case("thrown-normal-light", delegate { Local(false, false, true); Local(true, true, true); });
            Case("two-blades", Dual);
            Case("boss-no-extra-multiplier", delegate {
                foreach (bool light in new[] { false, true }) foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); pair.replica.actor.healthHaver.IsBoss = pair.authority.actor.healthHaver.IsBoss = true;
                    Hit(Effect(Item(pair.player, light)), pair.replica.actor.specRigidbody);
                    float damage = light ? 15 : 5; byte[] packet = Packet(pair, damage); Deliver(pair, packet, deferred);
                    NativeArguments(pair.authority.actor.healthHaver, damage); Ack(pair, packet, damage, 100 - damage);
                }
            });
            Case("foreign-null-owner", delegate {
                foreach (bool absent in new[] { false, true })
                {
                    Pair pair = Setup(); PlayerController foreign = new GameObject().AddComponent<PlayerController>();
                    KnifeShieldEffect effect = Effect(Item(foreign));
                    if (absent) AccessTools.Field(typeof(KnifeShieldEffect), "m_player").SetValue(effect, null);
                    Consumed(effect, Hit(effect, pair.replica.actor.specRigidbody));
                    Require(pair.client.sent.Count == 0 && pair.replica.actor.healthHaver.calls == 0, "foreign knife gained local damage authority");
                }
            });
            Case("host-native", delegate {
                Pair pair = Setup(); Instance = pair.host; KnifeShieldEffect effect = Effect(Item(pair.player, true));
                pair.authority.actor.healthHaver.IsBoss = true; Consumed(effect, Hit(effect, pair.authority.actor.specRigidbody));
                NativeArguments(pair.authority.actor.healthHaver, 15);
                Require(pair.host.sent.Count == 0 && Near(pair.authority.actor.healthHaver.currentHealth, 85), "host knife routing or Boss semantics changed");
            });
            Case("offline-native", delegate {
                Pair pair = Setup(); Instance = null; KnifeShieldEffect effect = Effect(Item(pair.player));
                Consumed(effect, Hit(effect, pair.authority.actor.specRigidbody)); NativeArguments(pair.authority.actor.healthHaver, 5);
                Require(pair.client.sent.Count == 0, "offline knife queued a request");
            });
            Case("session-disabled", delegate {
                Pair pair = Setup(); pair.client.sessionStarted = false;
                Hit(Effect(Item(pair.player)), pair.replica.actor.specRigidbody);
                Require(pair.client.sent.Count == 0 && pair.replica.actor.healthHaver.calls == 0, "inactive client changed existing tracked-enemy authority");
            });
            Case("source-string-not-authority", delegate {
                Pair pair = Setup(); pair.replica.actor.healthHaver.ApplyDamage(5, Vector2.zero, "Knife Shield");
                Require(pair.client.sent.Count == 0 && pair.replica.actor.healthHaver.calls == 0, "source string alone gained knife authority");
            });
            Case("native-collision-filters", delegate {
                Pair pair = Setup(); KnifeShieldEffect effect = Effect(Item(pair.player));
                pair.replica.actor.IsNormalEnemy = false; SpeculativeRigidbody knife = Hit(effect, pair.replica.actor.specRigidbody);
                Require(PhysicsEngine.SkipCollision && !knife.gameObject.destroyed && Knives(effect)[0] == knife && pair.client.sent.Count == 0, "native nonnormal enemy filter changed");
                SpeculativeRigidbody playerBody = pair.player.gameObject.AddComponent<SpeculativeRigidbody>(); Hit(effect, playerBody);
                Require(PhysicsEngine.SkipCollision && !knife.gameObject.destroyed, "native player collision filter changed");
            });
            Case("native-knife-consumption", delegate {
                Pair pair = Setup(); KnifeShieldEffect effect = Effect(Item(pair.player));
                Consumed(effect, Hit(effect, pair.replica.actor.specRigidbody));
                Require(pair.replica.actor.healthHaver.calls == 0, "native collision damaged client replica");
            });
            Case("projectile-native-control", delegate {
                foreach (bool light in new[] { false, true })
                {
                    Pair pair = Setup(); KnifeShieldEffect effect = Effect(Item(pair.player, light));
                    GameObject root = new GameObject(); Projectile projectile = root.AddComponent<Projectile>();
                    SpeculativeRigidbody body = root.AddComponent<SpeculativeRigidbody>();
                    SpeculativeRigidbody knife = Hit(effect, body);
                    Require(pair.client.sent.Count == 0 && projectile.deaths == (light ? 0 : 1)
                        && knife.gameObject.destroyed, "knife projectile branch changed");
                    if (light) Require(projectile.Owner == pair.player, "LIGHTKNIVES reflection owner changed");
                }
            });
            Case("host-no-extra-gates-inline", delegate { HostAdmission(false); });
            Case("host-no-extra-gates-deferred", delegate { HostAdmission(true); });
            Case("host-source-inline-deferred", delegate {
                foreach (bool deferred in new[] { false, true }) { Pair pair = Setup(); Deliver(pair, RawHit(), deferred); NativeArguments(pair.authority.actor.healthHaver, 5); }
            });
            Case("host-nonnormal", delegate {
                Pair pair = Setup(); pair.authority.actor.IsNormalEnemy = false; Deliver(pair, RawHit(), false);
                Require(pair.authority.actor.healthHaver.calls == 0, "host accepted nonnormal knife enemy"); Ack(pair, RawHit(), 0, 0);
            });
            Case("deferred-nonnormal-recheck", delegate {
                Pair pair = Setup(); Instance = pair.host; pair.host.hostHitBudget = 0;
                pair.host.HandleEnemyHit(RawHit(), new PeerHandle(), pair.connection);
                Require(pair.host.deferredHostHitCount == 1, "recheck hit was not queued");
                pair.authority.actor.IsNormalEnemy = false; pair.host.DrainDeferredHostHits(1);
                Require(pair.authority.actor.healthHaver.calls == 0, "deferred knife ignored normal-enemy state"); Ack(pair, RawHit(), 0, 0);
            });
            Case("host-health-floor-controls", delegate {
                for (int kind = 0; kind < 3; kind++)
                {
                    Pair pair = Setup(); HealthHaver health = pair.authority.actor.healthHaver;
                    if (kind == 0) pair.authority.floor = 3; else if (kind == 1) health.IsDead = true; else pair.authority.actor.healthHaver = null;
                    Deliver(pair, RawHit(), false); Require(health.calls == 0, "host health or floor gate changed"); Ack(pair, RawHit(), 0, 0);
                }
            });
            Case("deferred-health-floor-controls", delegate {
                for (int kind = 0; kind < 3; kind++)
                {
                    Pair pair = Setup(); Instance = pair.host; pair.host.hostHitBudget = 0;
                    pair.host.HandleEnemyHit(RawHit(), new PeerHandle(), pair.connection); HealthHaver health = pair.authority.actor.healthHaver;
                    if (kind == 0) pair.authority.floor = 3; else if (kind == 1) health.IsDead = true; else pair.authority.actor.healthHaver = null;
                    pair.host.DrainDeferredHostHits(1); Require(health.calls == 0, "deferred health or floor gate changed"); Ack(pair, RawHit(), 0, 0);
                }
            });
            Case("retry-inline", delegate { Retry(false); });
            Case("retry-deferred", delegate { Retry(true); });
            Case("zero-and-fatal-ack", delegate {
                foreach (bool fatal in new[] { false, true })
                {
                    Pair pair = Setup(); Hit(Effect(Item(pair.player)), pair.replica.actor.specRigidbody); byte[] packet = Packet(pair);
                    pair.authority.actor.healthHaver.currentHealth = fatal ? 2 : 100; pair.authority.actor.healthHaver.vulnerable = fatal;
                    Deliver(pair, packet, fatal); Ack(pair, packet, fatal ? 2 : 0, fatal ? 0 : 100);
                }
            });
            Case("ordinary-boss-regression", delegate {
                Pair pair = Setup(); pair.replica.actor.healthHaver.IsBoss = true;
                pair.replica.actor.healthHaver.ApplyDamage(5, Vector2.zero, "primaryplayer");
                Require(pair.client.sent.Count == 1 && pair.client.sent[0][6] == 0 && Near(BitConverter.ToSingle(pair.client.sent[0], 16), 15), "ordinary Boss multiplier changed");
                Deliver(pair, pair.client.sent[0], false); Ack(pair, pair.client.sent[0], 15, 85);
            });
            Case("legacy-flags", delegate {
                foreach (byte flag in new byte[] { 4, 8, 16, 32 }) foreach (bool deferred in new[] { false, true })
                {
                    Pair pair = Setup(); pair.authority.actor.HasBeenEngaged = true; Deliver(pair, RawHit(flag), deferred);
                    string source = flag == 4 ? "#EXPLOSION" : flag == 8 ? "Chain Lightning" : flag == 16 ? "etgm-player-1" : "projectile";
                    Require(pair.authority.actor.healthHaver.lastSource == source, "legacy damage source changed"); Ack(pair, RawHit(flag), 5, 95);
                }
            });
            Case("production-packet-validation", delegate {
                byte[] shortPacket = new byte[31]; shortPacket[4] = MsgEnemyHit;
                Require(ValidateFixturePacket(RawHit()) && !ValidateFixturePacket(shortPacket), "production EnemyHit length validation changed");
            });
        }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.fixture.knife.1326");
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            if (Installer != null) Installer.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
            RunCases();
            Console.WriteLine("KNIFE_DAMAGE cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
