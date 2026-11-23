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
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return true; }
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
        private static void WolfMinimum()
        {
            Pair pair = Fresh(false);
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 100;
            AIActor wolf = AIActor.Create(Low, 100, true);
            wolf.CompanionOwner = GameManager.Instance.PrimaryPlayer;
            wolf.TargetRigidbody = pair.replica.specRigidbody;
            AIActorDebuffEffect effect = new AIActorDebuffEffect {
                effectIdentifier = "wolf", HealthMultiplier = 0.5f, KeepHealthPercentage = true,
                duration = 100, AffectsEnemies = true
            };
            WolfCompanionAttackBehavior attack = new WolfCompanionAttackBehavior { EnemyDebuff = effect };
            attack.Bind(wolf);
            EnemyDatabase.prefabs[Low].behaviorSpeculator = new BehaviorSpeculator();
            EnemyDatabase.prefabs[Low].behaviorSpeculator.AttackBehaviors.Add(attack);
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
            Check(pair.authority.ActiveEffects == 1 && ReferenceEquals(pair.authority.ActiveEffect, effect),
                "real Wolf resolver returns configured native debuff");
            Stats(pair.host, 1, 5, 0);
            Ack(pair, 5, 95);
        }
        public static int RunWolfTests()
        {
            Harmony harmony = new Harmony("etgm.wolf.native.offline");
            new EtgMultiplayerPlugin().InstallCombatHooks(harmony);
            Case("native Wolf End damage and percent debuff", WolfMinimum);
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
