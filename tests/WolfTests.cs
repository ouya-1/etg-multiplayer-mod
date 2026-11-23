using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public class LongNumericEnumAttribute : Attribute { }
public enum CustomSynergyType { WolfDebuff }
public enum BehaviorResult { Continue, RunContinuous }
public enum ContinuousBehaviorResult { Continue, Finished }
public sealed class WolfAnimator : AIAnimator { public bool LockFacingDirection; }
public class BehaviorBase
{
    protected AIActor m_aiActor;
    protected WolfAnimator m_aiAnimator = new WolfAnimator();
    protected bool m_updateEveryFrame;
    protected float m_deltaTime;
    public void Bind(AIActor actor) { m_aiActor = actor; }
    public virtual void EndContinuousUpdate() { }
}
public class AttackBehaviorBase : BehaviorBase { }
public partial class AIActor
{
    public PlayerController CompanionOwner;
    public SpeculativeRigidbody TargetRigidbody;
    public Dungeonator.CellTypes PathableTiles;
    public bool DoDustUps;
}
public partial class BehaviorSpeculator
{
    public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>();
}
public partial class PlayerController
{
    public Action synergyQuery;
    public bool wolfSynergy = true;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy)
    {
        if (synergyQuery != null) synergyQuery();
        return wolfSynergy;
    }
}
public partial class SpeculativeRigidbody
{
    public Action<SpeculativeRigidbody> OnPreMovement;
}
public partial class HealthHaver
{
    public bool quantizeHealth;
    public float quantizedIncrement = 0.5f;
    public Action<float, float> OnHealthChanged;
    protected float AdjustedMaxHealth { get { return maximumHealth; } }
}
namespace Dungeonator { [Flags] public enum CellTypes { FLOOR = 1, PIT = 2 } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static WolfCompanionAttackBehavior WolfAttack(Pair pair, bool host = false)
        {
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 100;
            AIActor wolf = AIActor.Create(Low, 100, true);
            wolf.CompanionOwner = GameManager.Instance.PrimaryPlayer;
            wolf.TargetRigidbody = (host ? pair.authority : pair.replica).specRigidbody;
            AIActorDebuffEffect effect = new AIActorDebuffEffect {
                effectIdentifier = "wolf", HealthMultiplier = 0.5f, KeepHealthPercentage = true,
                duration = 100, AffectsEnemies = true
            };
            WolfCompanionAttackBehavior attack = new WolfCompanionAttackBehavior { EnemyDebuff = effect };
            attack.Bind(wolf);
            EnemyDatabase.prefabs[Low].behaviorSpeculator = new BehaviorSpeculator();
            EnemyDatabase.prefabs[Low].behaviorSpeculator.AttackBehaviors.Add(attack);
            return attack;
        }
        private static void WolfStats(EtgMultiplayerPlugin plugin, int slot, double damage, int kills = 0)
        {
            PlayerRunStats stats = plugin.GetRunStats(slot);
            RoomLedgerEntry room = plugin.RoomLedgerFor("fixture-room");
            RoomLedgerShare share = RoomShareFor(stats, "fixture-room");
            Check(stats.damageDealt == damage && room.damage == damage && share.damage == damage,
                "Wolf direct damage alone credits player and room");
            Check(stats.kills == kills && room.kills == kills && share.kills == kills,
                "Wolf direct death credit is counted once");
            Check(plugin.worldUnknownDamage == 0, "Wolf produces no unknown damage");
        }
        private static void WolfAck(Pair pair, int index, float damage, float remaining, int id)
        {
            byte[] ack = pair.host.acks[index];
            Check(BitConverter.ToSingle(ack, 12) == damage && BitConverter.ToSingle(ack, 16) == remaining,
                "Wolf ACK preserves direct damage and health before debuff");
            Check(BitConverter.ToUInt16(ack, 20) == id, "Wolf ACK preserves actual target ID");
            Instance = pair.client;
            pair.client.HandleEnemyHitAck(ack);
        }
        private static void WolfMinimum()
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Check(pair.client.sent.Count == 1, "native Wolf End sends one combined request");
            Check(pair.replica.healthHaver.calls.Count == 0 && pair.replica.ActiveEffects == 0,
                "Wolf replica applies neither damage nor debuff");
            byte[] packet = pair.client.sent[0];
            Check(packet.Length == 52 && (packet[6] & 0xFC) == 0x30 && packet[32] == 8,
                "Wolf packet carries native companion GUID action");
            Check(IsCompletePacket(packet), "actual Mod admits Wolf transaction");
            Receive(pair, packet, false);
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].damage == 5,
                "native Wolf direct damage is five once");
            Check(pair.authority.healthHaver.currentHealth == 47.5f && pair.authority.healthHaver.maximumHealth == 50,
                "native health maximum preserves 95 percent after direct five");
            Check(pair.authority.ActiveEffects == 1 && ReferenceEquals(pair.authority.ActiveEffect, attack.EnemyDebuff),
                "real Wolf resolver returns configured native debuff");
            WolfStats(pair.host, 1, 5);
            WolfAck(pair, 0, 5, 95, 0);
            Check(pair.client.pendingEnemyHits.Count == 0, "Wolf ACK retires pending request");
        }
        private static void WolfSwitch(bool deferred)
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            AIActor wolf = (AIActor)AccessTools.Field(typeof(BehaviorBase), "m_aiActor").GetValue(attack);
            AIActor secondReplica = AIActor.Create(Other, 80, false);
            AIActor secondAuthority = AIActor.Create(Other, 80, true);
            secondReplica.healthHaver.maximumHealth = secondAuthority.healthHaver.maximumHealth = 80;
            pair.client.enemyStates.Add(1, new EnemyState { actor = secondReplica });
            pair.host.enemyStates.Add(1, new EnemyState { actor = secondAuthority });
            GameManager.Instance.PrimaryPlayer.synergyQuery = delegate { wolf.TargetRigidbody = secondReplica.specRigidbody; };
            bool completeBeforeSend = true;
            pair.client.onSend = delegate { completeBeforeSend &= wolf.PathableTiles == Dungeonator.CellTypes.FLOOR && !wolf.BehaviorOverridesVelocity; };
            wolf.BehaviorOverridesVelocity = true;
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Check(pair.client.sent.Count == 2 && completeBeforeSend, "Wolf split targets flush only after native End resets state");
            byte[] first = pair.client.sent[0], second = pair.client.sent[1];
            Check(first.Length == 32 && BitConverter.ToSingle(first, 16) == 5 && second.Length == 52 && BitConverter.ToSingle(second, 16) == 0,
                "Wolf target reread emits damage A and effect-only B");
            Check(pair.replica.healthHaver.calls.Count == 0 && secondReplica.healthHaver.calls.Count == 0 && secondReplica.ActiveEffects == 0,
                "Wolf split request never mutates replica health or effects");
            Instance = pair.host;
            pair.host.hostHitBudget = deferred ? 0 : 8;
            foreach (byte[] packet in new[] { first, second })
            {
                Check(IsCompletePacket(packet), "actual Mod admits split Wolf target transaction");
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            }
            if (deferred)
            {
                Check(pair.host.deferredHostHitCount == 2 && pair.host.acks.Count == 0 && pair.authority.healthHaver.calls.Count == 0 && secondAuthority.ActiveEffects == 0,
                    "Wolf split queued retry retains two targets without early effects");
                pair.host.DrainDeferredHostHits(2);
            }
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.currentHealth == 95 && pair.authority.ActiveEffects == 0,
                "Wolf target A receives exactly one direct five");
            Check(secondAuthority.healthHaver.calls.Count == 0 && secondAuthority.healthHaver.currentHealth == 40 && secondAuthority.healthHaver.maximumHealth == 40 && secondAuthority.ActiveEffects == 1,
                "Wolf effect-only B never fabricates ApplyDamage zero");
            WolfStats(pair.host, 1, 5);
            int firstAck = 0, secondAck = deferred ? 1 : 2;
            WolfAck(pair, firstAck, 5, 95, 0);
            WolfAck(pair, secondAck, 0, 80, 1);
            Check(pair.client.pendingEnemyHits.Count == 0, "Wolf split ACKs retire both requests");
            Instance = pair.host;
            pair.host.HandleEnemyHit(first, new PeerHandle(), pair.peer);
            pair.host.HandleEnemyHit(second, new PeerHandle(), pair.peer);
            Check(pair.authority.healthHaver.calls.Count == 1 && secondAuthority.healthHaver.calls.Count == 0 && secondAuthority.healthHaver.maximumHealth == 40,
                "Wolf completed retries apply neither damage nor health multiplier twice");
        }
        private static void WolfDeferredAndHost(bool host)
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair, host);
            Instance = host ? pair.host : pair.client;
            int oldSlot = pair.host.applyingEffectAttributionSlot = 2;
            attack.EndContinuousUpdate();
            if (!host)
            {
                byte[] packet = pair.client.sent[0];
                Receive(pair, packet, true);
                WolfAck(pair, 0, 5, 95, 0);
            }
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].source == "Wolf" && pair.authority.healthHaver.currentHealth == 47.5f,
                "Wolf host and deferred native source preserve direct five then percentage");
            Check(pair.host.applyingEffectAttributionSlot == oldSlot && pair.host.sent.Count == 0,
                "Wolf host scope restores prior attribution without emitting request");
            WolfStats(pair.host, host ? 0 : 1, 5);
        }
        public static int RunWolfTests()
        {
            Harmony harmony = new Harmony("etgm.wolf.native.offline");
            new EtgMultiplayerPlugin().InstallCombatHooks(harmony);
            Case("native Wolf End damage and percent debuff", WolfMinimum);
            foreach (bool deferred in new[] { false, true })
                Case("native Wolf target reread " + deferred, delegate { WolfSwitch(deferred); });
            Case("Wolf deferred", delegate { WolfDeferredAndHost(false); });
            Case("Wolf host local", delegate { WolfDeferredAndHost(true); });
            Console.WriteLine("WOLF checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class WolfEntry
{
    public static int Main(string[] arguments)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunWolfTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
