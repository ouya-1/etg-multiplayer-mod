using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Assertion : Exception { public Assertion(string text) : base(text) { } }
        private sealed class NativeFailure : Exception { }
        private static int cases, failures, errors;
        private static readonly Guid HostIdentity = new Guid("00000000-0000-0000-0000-000000000010");
        private static void Require(bool value, string text) { if (!value) throw new Assertion(text); }
        private static bool Near(double actual, double expected) { return Math.Abs(actual - expected) < .0001; }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Assertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; GameManager.Instance = null; }
        }
        private static EtgMultiplayerPlugin Setup()
        {
            Time.unscaledTime = 10;
            GameManager.Instance = new GameManager { PrimaryPlayer = new GameObject().AddComponent<PlayerController>() };
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { participantId = HostIdentity };
            for (int slot = 1; slot <= MaxPeers; slot++)
                plugin.participants.Add(slot, new Peer { assignedSlot = slot, participantId = new Guid(slot, 0, 0, new byte[8]) });
            Instance = plugin;
            return plugin;
        }
        private EnemyState Enemy(float health = 100, bool boss = false, string room = "knife-room")
        {
            GameObject root = new GameObject();
            AIActor actor = root.AddComponent<AIActor>();
            actor.ParentRoom.name = room;
            actor.healthHaver = root.AddComponent<HealthHaver>();
            actor.healthHaver.gameActor = actor; actor.healthHaver.currentHealth = health; actor.healthHaver.IsBoss = boss;
            root.AddComponent<SpeculativeRigidbody>();
            EnemyState enemy = new EnemyState { actor = actor };
            enemyStates.Add(enemyStates.Count + 1, enemy);
            return enemy;
        }
        private static void Knife(EnemyState enemy, PlayerController owner, float damage = 5)
        { new KnifeShieldEffect().FixtureCollision(owner, enemy.actor, damage); }
        private static void LocalKnife(EnemyState enemy, float damage = 5)
        { Knife(enemy, GameManager.Instance.PrimaryPlayer, damage); }
        private static void Raw(EnemyState enemy, float damage = 2)
        { enemy.actor.healthHaver.ApplyDamage(damage, Vector2.zero, "Knife Shield"); }
        private double Damage(int slot) { PlayerRunStats stats; return runStats.TryGetValue(slot, out stats) ? stats.damageDealt : 0; }
        private double RoomDamage(int slot, string room = "knife-room")
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats)) return 0;
            foreach (RoomLedgerShare share in stats.rooms) if (share.room == room) return share.damage;
            return 0;
        }
        private void Credited(int slot, double damage, string message)
        {
            Require(Near(Damage(slot), damage) && Near(RoomDamage(slot), damage)
                && Near(worldUnknownDamage, 0) && runStats[slot].participantId == ParticipantForSlot(slot), message);
        }
        private static void NativeArguments(HealthHaver health, float damage)
        {
            Require(health.calls == 1 && Near(health.lastDamage, damage) && health.lastSource == "Knife Shield"
                && Near(health.lastDirection.x, 0) && Near(health.lastDirection.y, 0)
                && health.lastTypes == CoreDamageTypes.None && health.lastCategory == DamageCategory.Normal
                && !health.lastFrames && !health.lastCaps && health.lastCollider == null, "native knife arguments changed");
        }
        private static void HostOrdinary(bool boss)
        {
            EtgMultiplayerPlugin plugin = Setup(); EnemyState enemy = plugin.Enemy(100, boss);
            LocalKnife(enemy); NativeArguments(enemy.actor.healthHaver, 5);
            Require(Near(enemy.actor.healthHaver.currentHealth, 95), "native damage or boss multiplier changed");
            plugin.Credited(0, 5, "host damage and room share missing");
            Require(Near(plugin.runStats[0].rooms[0].bossDamage, boss ? 5 : 0)
                && plugin.runStats[0].kills == 0 && !enemy.deathObserved, "nonlethal boss or death ledger changed");
            Require(plugin.damagePostfixCalls == 1 && plugin.roomLedgerEvents == 1
                && Near(plugin.roomLedger["knife-room"].damage, 5) && plugin.sent.Count == 0
                && plugin.applyingEffectAttributionSlot == -1, "host hit duplicated or scope leaked");
        }
        private static void Fatal()
        {
            EtgMultiplayerPlugin plugin = Setup(); EnemyState enemy = plugin.Enemy(3, true);
            LocalKnife(enemy);
            Require(enemy.deathObserved && enemy.deathParticipant == HostIdentity, "host lethal identity missing");
            plugin.Credited(0, 3, "fatal damage did not use applied health delta");
            PlayerRunStats stats = plugin.runStats[0];
            Require(stats.kills == 1 && stats.rooms[0].kills == 1 && stats.rooms[0].bosses == 1
                && Near(stats.rooms[0].bossDamage, 3) && plugin.roomLedger["knife-room"].kills == 1
                && plugin.roomLedger["knife-room"].bosses == 1, "fatal room and total credit diverged");
            plugin.RecordEnemyRoomDeath(enemy, enemy.actor.healthHaver, true);
            LocalKnife(enemy);
            Require(stats.kills == 1 && stats.rooms[0].kills == 1 && Near(stats.damageDealt, 3), "dead enemy was credited twice");
        }
        private static void Environment()
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.environmentActorSlot = 2; plugin.environmentActorExpiresAt = 14;
            EnemyState enemy = plugin.Enemy(3); LocalKnife(enemy);
            plugin.Credited(0, 3, "environment stole local knife credit");
            Require(enemy.deathParticipant == HostIdentity && plugin.Damage(2) == 0, "environment stole local kill");
            Require(plugin.EnvironmentAttributionSlot() == 2 && plugin.applyingEffectAttributionSlot == -1, "environment scope changed");
            Raw(plugin.Enemy()); plugin.Credited(2, 2, "following environment hit lost its owner");
            Require(plugin.runStats[2].kills == 0, "environment inherited knife kill");
        }
        private static void EffectContexts()
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.applyingEffectSlot = 2;
            plugin.effectCauseSlot = 3; plugin.effectCauseUntil = 20;
            LocalKnife(plugin.Enemy());
            plugin.Credited(0, 5, "effect context stole local knife credit");
            Require(plugin.applyingEffectSlot == 2 && plugin.effectCauseSlot == 3 && Near(plugin.effectCauseUntil, 20), "effect context was overwritten");
            Raw(plugin.Enemy()); plugin.Credited(2, 2, "explicit effect owner was not preserved");
            plugin.applyingEffectSlot = -1;
            Raw(plugin.Enemy()); plugin.Credited(3, 2, "delayed effect owner was not preserved");
        }
        private static void ExistingScope()
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.applyingEffectAttributionSlot = 2;
            LocalKnife(plugin.Enemy());
            plugin.Credited(0, 5, "outer attribution stole local knife credit");
            Require(plugin.applyingEffectAttributionSlot == 2, "outer attribution was not restored");
            Raw(plugin.Enemy()); plugin.Credited(2, 2, "restored attribution was not used");
        }
        private static void Nested(bool foreignScope)
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.applyingEffectAttributionSlot = 2;
            EnemyState outer = plugin.Enemy(100, false, "outer-room"), inner = plugin.Enemy(3);
            int afterInner = -99;
            outer.actor.healthHaver.duringApply = delegate {
                if (!foreignScope) LocalKnife(inner);
                else
                {
                    int previous = plugin.applyingEffectAttributionSlot;
                    plugin.applyingEffectAttributionSlot = 1;
                    try { Raw(inner, 5); }
                    finally { plugin.applyingEffectAttributionSlot = previous; }
                }
                afterInner = plugin.applyingEffectAttributionSlot;
            };
            LocalKnife(outer);
            Require(outer.actor.healthHaver.attributionSeen == 0 && afterInner == 0
                && plugin.applyingEffectAttributionSlot == 2, "nested knife scope was not restored");
            Require(Near(plugin.Damage(0), foreignScope ? 5 : 8) && Near(plugin.RoomDamage(0, "outer-room"), 5)
                && Near(plugin.RoomDamage(foreignScope ? 1 : 0), 3)
                && inner.deathParticipant == plugin.ParticipantForSlot(foreignScope ? 1 : 0)
                && plugin.runStats[foreignScope ? 1 : 0].kills == 1
                && Near(plugin.worldUnknownDamage, 0), "nested postfix changed outer room or death owner");
        }
        private static void ExceptionScope(bool nested)
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.applyingEffectAttributionSlot = 2;
            EnemyState outer = plugin.Enemy(), inner = nested ? plugin.Enemy() : outer;
            NativeFailure expected = new NativeFailure(); Exception caught = null;
            inner.actor.healthHaver.duringApply = delegate { throw expected; };
            if (nested) outer.actor.healthHaver.duringApply = delegate { LocalKnife(inner); };
            try { LocalKnife(outer); } catch (NativeFailure error) { caught = error; }
            Require(ReferenceEquals(caught, expected) && plugin.applyingEffectAttributionSlot == 2, "native exception or outer scope was lost");
            Require(outer.actor.healthHaver.attributionSeen == 0 && inner.actor.healthHaver.attributionSeen == 0,
                "throwing knife did not enter owner scope");
            Raw(plugin.Enemy()); plugin.Credited(2, 2, "exception leaked knife owner to following hit");
            Require(plugin.Damage(0) == 0, "throwing health call manufactured successful postfix credit");
        }
        private static void NoSession(string mode)
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.applyingEffectAttributionSlot = 2;
            plugin.hosting = mode == "session-disabled";
            plugin.sessionStarted = mode == "non-host";
            EnemyState enemy = plugin.Enemy(); LocalKnife(enemy);
            NativeArguments(enemy.actor.healthHaver, 5);
            Require(enemy.actor.healthHaver.attributionSeen == 2 && plugin.applyingEffectAttributionSlot == 2
                && plugin.runStats.Count == 0 && plugin.roomLedger.Count == 0 && plugin.sent.Count == 0
                && Near(enemy.actor.healthHaver.currentHealth, 95), "offline or inactive host acquired owner scope");
        }
        private static void OtherOwner(string mode)
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.environmentActorSlot = 2; plugin.environmentActorExpiresAt = 14;
            PlayerController owner = mode == "null-owner" ? null : new GameObject().AddComponent<PlayerController>();
            if (mode == "manager-missing") { owner = GameManager.Instance.PrimaryPlayer; GameManager.Instance = null; }
            EnemyState enemy = plugin.Enemy(3); Knife(enemy, owner);
            plugin.Credited(2, 3, "nonlocal owner stole slot zero");
            Require(plugin.Damage(0) == 0 && enemy.deathParticipant == plugin.ParticipantForSlot(2)
                && plugin.runStats[2].kills == 1 && enemy.actor.healthHaver.attributionSeen == -1
                && plugin.applyingEffectAttributionSlot == -1, "nonlocal owner altered native attribution");
        }
        private static void Client(string mode)
        {
            EtgMultiplayerPlugin plugin = Setup(); plugin.IsClient = true; plugin.hosting = false; plugin.mySlot = 1;
            plugin.applyingEffectAttributionSlot = 2; plugin.sessionStarted = mode != "disabled";
            PlayerController owner = mode == "foreign" ? new GameObject().AddComponent<PlayerController>()
                : mode == "null" ? null : GameManager.Instance.PrimaryPlayer;
            EnemyState enemy = plugin.Enemy(100, mode == "boss"); Knife(enemy, owner);
            bool queued = mode == "local" || mode == "boss";
            Require(enemy.actor.healthHaver.calls == 0 && Near(enemy.actor.healthHaver.currentHealth, 100)
                && plugin.sent.Count == (queued ? 1 : 0) && plugin.pendingEnemyHits.Count == (queued ? 1 : 0)
                && plugin.runStats.Count == 0 && plugin.roomLedger.Count == 0
                && plugin.applyingEffectAttributionSlot == 2, "client authority or queue changed");
            if (!queued) return;
            byte[] packet = plugin.sent[0];
            Require(packet.Length == 32 && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgEnemyHit
                && packet[5] == 1 && packet[6] == 0x40 && packet[7] == (byte)DamageCategory.Normal
                && BitConverter.ToUInt16(packet, 8) == 1 && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue
                && Near(BitConverter.ToSingle(packet, 16), 5) && Near(BitConverter.ToSingle(packet, 20), 0)
                && Near(BitConverter.ToSingle(packet, 24), 0) && BitConverter.ToInt32(packet, 28) == 0,
                "client native knife request changed");
        }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.fixture.knife-attribution");
            new EtgMultiplayerPlugin().InstallKnifeDamageHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePostfix"));
            Case("host-ordinary", delegate { HostOrdinary(false); });
            Case("host-boss", delegate { HostOrdinary(true); });
            Case("host-lethal", Fatal);
            Case("foreign-environment", Environment);
            Case("effect-contexts", EffectContexts);
            Case("existing-attribution", ExistingScope);
            Case("nested-knives", delegate { Nested(false); });
            Case("nested-other-scope", delegate { Nested(true); });
            Case("exception-restore", delegate { ExceptionScope(false); });
            Case("nested-exception", delegate { ExceptionScope(true); });
            Case("zero-applied", delegate {
                EtgMultiplayerPlugin plugin = Setup(); plugin.applyingEffectAttributionSlot = 2;
                EnemyState enemy = plugin.Enemy(); enemy.actor.healthHaver.vulnerable = false; LocalKnife(enemy);
                Require(plugin.runStats.Count == 0 && plugin.roomLedger.Count == 0 && !enemy.deathObserved
                    && plugin.damagePostfixZeroApplied == 1 && plugin.applyingEffectAttributionSlot == 2, "zero damage produced credit or leaked scope");
            });
            Case("offline", delegate { NoSession("offline"); });
            Case("session-disabled", delegate { NoSession("session-disabled"); });
            Case("non-host", delegate { NoSession("non-host"); });
            Case("foreign-owner", delegate { OtherOwner("foreign-owner"); });
            Case("null-owner", delegate { OtherOwner("null-owner"); });
            Case("manager-missing", delegate { OtherOwner("manager-missing"); });
            Case("plugin-missing", delegate {
                EtgMultiplayerPlugin plugin = Setup(); EnemyState enemy = plugin.Enemy(); Instance = null; LocalKnife(enemy);
                NativeArguments(enemy.actor.healthHaver, 5);
                Require(Near(enemy.actor.healthHaver.currentHealth, 95) && plugin.runStats.Count == 0, "missing plugin changed native damage");
            });
            Case("client-local", delegate { Client("local"); });
            Case("client-boss", delegate { Client("boss"); });
            Case("client-foreign", delegate { Client("foreign"); });
            Case("client-null", delegate { Client("null"); });
            Case("client-disabled", delegate { Client("disabled"); });
            Case("source-string-only", delegate {
                EtgMultiplayerPlugin plugin = Setup(); Raw(plugin.Enemy());
                Require(plugin.runStats.Count == 0 && Near(plugin.worldUnknownDamage, 2)
                    && Near(plugin.roomLedger["knife-room"].damage, 2), "source name granted host owner authority");
                plugin = Setup(); plugin.IsClient = true; plugin.hosting = false; plugin.mySlot = 1;
                EnemyState enemy = plugin.Enemy(); Raw(enemy);
                Require(plugin.sent.Count == 0 && enemy.actor.healthHaver.calls == 0, "source name granted client request authority");
            });
            Case("remote-hit-priority", delegate {
                EtgMultiplayerPlugin plugin = Setup(); plugin.applyingHitSlot = 1; plugin.applyingEffectAttributionSlot = 2;
                LocalKnife(plugin.Enemy()); plugin.Credited(1, 5, "existing remote-hit precedence changed");
                Require(plugin.applyingHitSlot == 1 && plugin.applyingEffectAttributionSlot == 2 && plugin.Damage(0) == 0,
                    "knife scope changed remote-hit owner");
            });
            Case("settlement-gate", delegate {
                EtgMultiplayerPlugin plugin = Setup(); plugin.settlementPending = true; plugin.applyingEffectAttributionSlot = 2;
                EnemyState enemy = plugin.Enemy(); LocalKnife(enemy);
                Require(enemy.actor.healthHaver.calls == 0 && plugin.runStats.Count == 0
                    && plugin.applyingEffectAttributionSlot == 2, "attribution scope lifted settlement damage gate");
            });
            Console.WriteLine("KNIFE_ATTRIBUTION cases=" + cases + " failures=" + failures + " errors=" + errors);
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
