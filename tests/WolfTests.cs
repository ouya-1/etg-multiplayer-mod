using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public class LongNumericEnumAttribute : Attribute { }
public enum CustomSynergyType { WolfDebuff }
public static class WolfVfxBoundary
{
    public static T Instantiate<T>(T original) where T : UnityEngine.Object
    {
        GameObject root = new GameObject();
        root.AddComponent<tk2dSprite>();
        return (T)(UnityEngine.Object)root;
    }
}
public partial class AIAnimator
{
    public bool LockFacingDirection, charging;
    public float FacingDirection;
    public string durationAnimation, finishedAnimation;
    public float requestedDuration;
    public bool durationSuppressesHitStates, finishedSuppressesHitStates;
    public void PlayForDuration(string animation, float duration, bool suppressHitStates)
    {
        durationAnimation = animation;
        requestedDuration = duration;
        durationSuppressesHitStates = suppressHitStates;
        charging = true;
    }
    public bool IsPlaying(string animation) { return charging; }
    public void PlayUntilFinished(string animation, bool suppressHitStates)
    {
        finishedAnimation = animation;
        finishedSuppressesHitStates = suppressHitStates;
    }
}
public enum ColliderType { HitBox }
public static partial class BraveUtility
{
    public enum LogVerbosity { IMPORTANT }
    public static void Log(string text, Color color, LogVerbosity verbosity) { throw new InvalidOperationException(text); }
}
namespace UnityEngine
{
    public partial struct Color { public static Color red { get { return new Color(1, 0, 0, 1); } } }
    public partial struct Vector2
    {
        public static float Distance(Vector2 first, Vector2 second) { return (first - second).magnitude; }
        public static Vector2 Lerp(Vector2 first, Vector2 second, float amount) { return first + (second - first) * amount; }
    }
}
public partial class AIActor
{
    public PlayerController CompanionOwner;
    public SpeculativeRigidbody TargetRigidbody;
    public Dungeonator.CellTypes PathableTiles;
    public bool DoDustUps;
    public Vector2 BehaviorVelocity;
}
public partial class BehaviorSpeculator
{
    private AIActor m_aiActor;
    public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>();
    public List<BehaviorBase> OverrideBehaviors = new List<BehaviorBase>(), TargetBehaviors = new List<BehaviorBase>(),
        MovementBehaviors = new List<BehaviorBase>(), OtherBehaviors = new List<BehaviorBase>();
    public bool PreventMovement;
    public float LocalDeltaTime;
    public void StartWolf(WolfCompanionAttackBehavior attack)
    {
        m_aiActor = aiActor;
        AttackBehaviors.Add(attack);
        RegisterBehaviors(AttackBehaviors);
        StartBehaviors();
    }
    public void TickWolf(float delta)
    {
        m_tickTimer = LocalDeltaTime = delta;
        UpkeepBehaviors(true);
        UpdateBehaviors(true, false);
    }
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
    public Vector2 UnitCenter;
    public SpeculativeRigidbody specRigidbody { get { return this; } }
    public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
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
        private readonly List<byte[]> healthPackets = new List<byte[]>();
        private bool BroadcastWorldPacket(byte[] packet) { healthPackets.Add((byte[])packet.Clone()); return true; }
        private static WolfCompanionAttackBehavior WolfAttack(Pair pair, bool host = false)
        {
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 100;
            AIActor wolf = AIActor.Create(Low, 100, true);
            wolf.aiAnimator = wolf.gameObject.AddComponent<AIAnimator>();
            wolf.CompanionOwner = GameManager.Instance.PrimaryPlayer;
            wolf.TargetRigidbody = (host ? pair.authority : pair.replica).specRigidbody;
            GameObject overhead = new GameObject();
            overhead.AddComponent<tk2dSprite>();
            AIActorDebuffEffect effect = new AIActorDebuffEffect {
                effectIdentifier = "effect", HealthMultiplier = 0.5f, KeepHealthPercentage = true,
                SpeedMultiplier = 0.5f, duration = 5, AffectsEnemies = true, AffectsPlayers = false,
                OverheadVFX = overhead
            };
            WolfCompanionAttackBehavior attack = new WolfCompanionAttackBehavior {
                EnemyDebuff = effect, leapDistance = 2f, leapTime = 0.3f, leadAmount = 1f,
                maximumChargeTime = 0.25f, chargeAnim = "bark", leapAnim = "attack"
            };
            attack.Init(wolf.gameObject, wolf, null);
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
            Check(attack.leapDistance == 2f && attack.leapTime == 0.3f && attack.leadAmount == 1f
                && attack.maximumChargeTime == 0.25f && attack.chargeAnim == "bark" && attack.leapAnim == "attack"
                && attack.EnemyDebuff.effectIdentifier == "effect" && attack.EnemyDebuff.duration == 5f
                && attack.EnemyDebuff.HealthMultiplier == 0.5f && attack.EnemyDebuff.SpeedMultiplier == 0.5f
                && !attack.EnemyDebuff.AffectsPlayers && attack.EnemyDebuff.OverheadVFX != null,
                "native Wolf resource parameters and nonempty VFX boundary");
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Check(pair.client.sent.Count == 1, "native Wolf End sends one combined request");
            Check(pair.replica.healthHaver.calls.Count == 0 && pair.replica.ActiveEffects == 0,
                "Wolf replica applies neither damage nor debuff");
            if (pair.client.sent.Count != 1) return;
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
            if (pair.client.sent.Count != 2) return;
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
        private static void WolfNatural(bool interrupt)
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            AIActor wolf = (AIActor)AccessTools.Field(typeof(BehaviorBase), "m_aiActor").GetValue(attack);
            wolf.TargetRigidbody.UnitCenter = new Vector2(1.5f, 0);
            wolf.TargetRigidbody.Velocity = Vector2.zero;
            BehaviorSpeculator scheduler = wolf.gameObject.AddComponent<BehaviorSpeculator>();
            scheduler.aiActor = wolf;
            wolf.behaviorSpeculator = scheduler;
            scheduler.StartWolf(attack);
            Instance = pair.client;
            scheduler.TickWolf(0.1f);
            Check(wolf.BehaviorOverridesVelocity && attack.UpdateEveryFrame() && pair.client.sent.Count == 0,
                "native Speculator Update enters Wolf charging without sending hit");
            Check(wolf.aiAnimator.durationAnimation == "bark" && wolf.aiAnimator.requestedDuration == 0.25f
                && wolf.aiAnimator.durationSuppressesHitStates,
                "native Wolf requests bark for quarter second with hit states suppressed");
            if (interrupt) scheduler.Interrupt();
            else
            {
                wolf.aiAnimator.charging = false;
                scheduler.TickWolf(0.1f);
                Check(wolf.BehaviorVelocity.magnitude > 0 && wolf.PathableTiles == (Dungeonator.CellTypes.FLOOR | Dungeonator.CellTypes.PIT),
                    "native Wolf charging transitions to leap velocity");
                Check(wolf.aiAnimator.finishedAnimation == "attack" && wolf.aiAnimator.finishedSuppressesHitStates,
                    "native Wolf requests attack until finished with hit states suppressed");
                scheduler.TickWolf(attack.leapTime - 0.1f);
                Check(pair.client.sent.Count == 0, "native Wolf leap does not finish before elapsed timer");
                scheduler.TickWolf(0.1f);
            }
            Check(pair.client.sent.Count == 1 && !attack.UpdateEveryFrame() && !wolf.BehaviorOverridesVelocity,
                "native Speculator completion or interrupt calls patched Wolf End once");
            Receive(pair, pair.client.sent[0], false);
            Check(pair.authority.healthHaver.currentHealth == 47.5f && pair.authority.ActiveEffects == 1,
                "scheduled Wolf transaction applies native damage and debuff");
            Instance = pair.client;
            scheduler.Interrupt();
            Check(pair.client.sent.Count == 1, "native ended behavior cannot be interrupted twice");
        }
        private static void WolfLifecycleAndHealth()
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Receive(pair, pair.client.sent[0], false);
            WolfAck(pair, 0, 5, 95, 0);
            Check(pair.replica.healthHaver.currentHealth == 100 && pair.replica.ActiveEffects == 0,
                "Wolf ACK never pretends to apply final debuffed health");
            Instance = pair.host;
            pair.host.TickEnemyHealth(0.1f);
            Check(pair.host.healthPackets.Count == 1, "production health sampler emits Wolf final state");
            byte[] healthPacket = pair.host.healthPackets[0];
            Check(IsCompletePacket(healthPacket), "actual Mod admits enemy health channel packet");
            Instance = pair.client;
            pair.client.HandleEnemyHealth(healthPacket);
            Check(pair.replica.healthHaver.currentHealth == 47.5f && pair.replica.healthHaver.maximumHealth == 50 && pair.replica.ActiveEffects == 0 && pair.replica.healthHaver.calls.Count == 0,
                "actual health receiver writes 47.5 of 50 without damage or effect replay");
            Instance = pair.host;
            SpeculativeRigidbody body = pair.authority.specRigidbody;
            body.Velocity = new Vector2(6, 0);
            body.OnPreMovement(body);
            Check(body.Velocity.x == 3, "native debuff installs half speed modifier");
            BraveTime.DeltaTime = 4.9f;
            pair.authority.TickNativeEffects();
            Check(pair.authority.ActiveEffects == 1, "native five second debuff remains before expiry");
            BraveTime.DeltaTime = 0.2f;
            pair.authority.TickNativeEffects();
            Check(pair.authority.ActiveEffects == 0 && pair.authority.healthHaver.currentHealth == 95 && pair.authority.healthHaver.maximumHealth == 100 && body.OnPreMovement == null,
                "native expiry removes speed callback and restores percentage health");
            WolfStats(pair.host, 1, 5);
            pair.host.TickEnemyHealth(0.1f);
            Instance = pair.client;
            pair.client.HandleEnemyHealth(pair.host.healthPackets[1]);
            pair.client.HandleEnemyHealth(healthPacket);
            Check(pair.replica.healthHaver.currentHealth == 95 && pair.replica.healthHaver.maximumHealth == 100 && pair.client.enemyHealthStale == 1,
                "production health delta restores expiry state and rejects stale debuffed snapshot");
        }
        private static void WolfLethalAndZero(bool deferred, bool immune)
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            pair.authority.healthHaver.currentHealth = immune ? 100 : 3;
            pair.authority.healthHaver.spriteAnimator.invulnerable = immune;
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Receive(pair, pair.client.sent[0], deferred);
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].damage == 5,
                "Wolf native request remains five for zero actual or lethal damage");
            Check(pair.authority.ActiveEffects == 1 && pair.authority.healthHaver.maximumHealth == 50,
                "Wolf native debuff call remains eligible after lethal direct damage");
            Check(pair.authority.healthHaver.currentHealth == (immune ? 50 : 0),
                "Wolf percentage mutation is distinct from actual direct damage");
            WolfAck(pair, 0, immune ? 0 : 3, immune ? 100 : 0, 0);
            if (immune) Check(pair.host.GetRunStats(1).damageDealt == 0 && pair.host.worldUnknownDamage == 0,
                "Wolf iframe zero damage never credits max-health reduction");
            else WolfStats(pair.host, 1, 3, 1);
        }
        private static void WolfRefreshAndRetry()
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            Instance = pair.client; attack.EndContinuousUpdate();
            byte[] first = pair.client.sent[0];
            Time.unscaledTime = 0.2f; pair.client.TickCombat(0.2f);
            Check(pair.client.sent.Count == 2 && pair.client.sent[1].Length == 52 && ReadFreezeHitActions(pair.client.sent[1])[0].target == new Guid(Low),
                "Wolf reliable timer resends complete debuff action");
            Receive(pair, pair.client.sent[1], false);
            RuntimeGameActorEffectData runtime = pair.authority.ActiveData;
            Instance = pair.host;
            BraveTime.DeltaTime = 3; pair.authority.TickNativeEffects();
            Instance = pair.client; attack.EndContinuousUpdate();
            byte[] second = pair.client.sent[2];
            Instance = pair.host;
            pair.host.hostHitBudget = 8;
            pair.host.HandleEnemyHit(second, new PeerHandle(), pair.peer);
            Check(ReferenceEquals(runtime, pair.authority.ActiveData) && pair.authority.ActiveData.elapsed == 0 && pair.authority.healthHaver.maximumHealth == 50 && pair.authority.healthHaver.currentHealth == 42.5f,
                "second Wolf hit refreshes native runtime without halving maximum again");
            Check(pair.authority.specRigidbody.OnPreMovement.GetInvocationList().Length == 1,
                "native refresh does not duplicate speed callback");
            GameObject vfx = pair.authority.ActiveData.instanceOverheadVFX.gameObject;
            Check(!ReferenceEquals(vfx, attack.EnemyDebuff.OverheadVFX) && !vfx.destroyRequested && !attack.EnemyDebuff.AffectsPlayers,
                "native debuff runtime owns distinct VFX boundary and excludes players");
            pair.host.HandleEnemyHit(first, new PeerHandle(), pair.peer);
            pair.host.HandleEnemyHit(second, new PeerHandle(), pair.peer);
            Check(pair.authority.healthHaver.calls.Count == 2 && pair.authority.healthHaver.currentHealth == 42.5f,
                "completed first and second Wolf retries never reapply either transaction");
            pair.host.TickEnemyHealth(0.1f);
            Instance = pair.client;
            pair.client.HandleEnemyHealth(pair.host.healthPackets[0]);
            Check(pair.replica.healthHaver.currentHealth == 42.5f && pair.replica.healthHaver.maximumHealth == 50,
                "second Wolf hit publishes refreshed current and maximum before expiry");
            Instance = pair.host;
            SpeculativeRigidbody body = pair.authority.specRigidbody;
            body.Velocity = new Vector2(6, 0);
            body.OnPreMovement(body);
            Check(body.Velocity.x == 3, "refreshed Wolf debuff halves fresh movement speed once");
            BraveTime.DeltaTime = 4.9f;
            pair.authority.TickNativeEffects();
            Check(pair.authority.ActiveEffects == 1 && pair.authority.healthHaver.currentHealth == 42.5f,
                "native refresh extends the existing runtime for five more seconds");
            BraveTime.DeltaTime = 0.1f;
            pair.authority.TickNativeEffects();
            body.Velocity = new Vector2(6, 0);
            if (body.OnPreMovement != null) body.OnPreMovement(body);
            Check(pair.authority.ActiveEffects == 0 && pair.authority.healthHaver.currentHealth == 85 && pair.authority.healthHaver.maximumHealth == 100 && body.Velocity.x == 6 && body.OnPreMovement == null,
                "native refreshed expiry restores 85 of 100 and fresh speed six");
            Check(vfx.destroyRequested && !attack.EnemyDebuff.OverheadVFX.destroyRequested,
                "native removal destroys only runtime VFX boundary");
            Instance = pair.host;
            int healthPacketsBeforeExpiry = pair.host.healthPackets.Count;
            pair.host.TickEnemyHealth(0.1f);
            Check(pair.host.healthPackets.Count == healthPacketsBeforeExpiry + 1,
                "production health channel emits second-attack expiry delta");
            byte[] expiryPacket = pair.host.healthPackets[pair.host.healthPackets.Count - 1];
            Check(IsCompletePacket(expiryPacket) && expiryPacket[5] == EnemyHealthWire.ModeDelta,
                "actual Mod admits refreshed expiry health delta");
            Instance = pair.client;
            pair.client.HandleEnemyHealth(expiryPacket);
            Check(pair.replica.healthHaver.currentHealth == 85 && pair.replica.healthHaver.maximumHealth == 100 && pair.replica.ActiveEffects == 0 && pair.replica.healthHaver.calls.Count == 0,
                "second Wolf attack expiry health channel publishes 85 of 100 without replay");
            WolfStats(pair.host, 1, 10);
        }
        private static void WolfFinalizer()
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            GameManager.Instance.PrimaryPlayer.synergyQuery = delegate { throw new InvalidOperationException("synthetic synergy failure"); };
            Instance = pair.client;
            bool threw = false;
            try { attack.EndContinuousUpdate(); }
            catch (InvalidOperationException error) { threw = error.Message == "synthetic synergy failure"; }
            Check(threw && pair.client.sent.Count == 1 && pair.client.sent[0].Length == 32,
                "Wolf finalizer flushes captured damage when native End throws before debuff");
            Check(pair.client.wolfHitScope == null, "Wolf exception finalizer restores previous capture scope");
            GameManager.Instance.PrimaryPlayer.synergyQuery = null;
            Receive(pair, pair.client.sent[0], false);
            Check(pair.authority.healthHaver.currentHealth == 95 && pair.authority.ActiveEffects == 0,
                "exception transaction contains no invented debuff");
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Check(pair.client.sent.Count == 2 && pair.client.sent[1].Length == 52 && pair.client.wolfHitScope == null,
                "Wolf capture remains reusable after exception");
        }
        private static void WolfOwnerReread()
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            AIActor wolf = (AIActor)AccessTools.Field(typeof(BehaviorBase), "m_aiActor").GetValue(attack);
            AIActor localTarget = AIActor.Create(Other, 100, true);
            GameManager.Instance.PrimaryPlayer.synergyQuery = delegate {
                wolf.CompanionOwner = new PlayerController();
                wolf.TargetRigidbody = localTarget.specRigidbody;
            };
            Instance = pair.client;
            attack.EndContinuousUpdate();
            Check(pair.client.sent.Count == 1 && pair.client.sent[0].Length == 32,
                "Wolf call edge rereads owner before appending debuff to earlier scope");
            Check(localTarget.ActiveEffects == 1 && localTarget.healthHaver.currentHealth == 50 && pair.replica.ActiveEffects == 0,
                "changed owner and local target preserve original native debuff fallback");
            Receive(pair, pair.client.sent[0], false);
            Check(pair.authority.healthHaver.currentHealth == 95 && pair.authority.ActiveEffects == 0,
                "owner-change driver forwards only the captured direct hit");
        }
        private static void WolfEndTargetAndWire()
        {
            Pair pair = Fresh(false);
            WolfCompanionAttackBehavior attack = WolfAttack(pair);
            GameManager.Instance.PrimaryPlayer.wolfSynergy = false;
            Instance = pair.client; attack.EndContinuousUpdate();
            Check(pair.client.sent.Count == 1 && pair.client.sent[0].Length == 32 && IsCompletePacket(pair.client.sent[0]),
                "Wolf without synergy emits ordinary native five request");
            Receive(pair, pair.client.sent[0], false);
            Check(pair.authority.healthHaver.currentHealth == 95 && pair.authority.ActiveEffects == 0,
                "Wolf without synergy applies no debuff");
            GameManager.Instance.PrimaryPlayer.wolfSynergy = true;
            Instance = pair.client; attack.EndContinuousUpdate();
            byte[] packet = pair.client.sent[1];
            Check(ReadFreezeHitActions(packet)[0].target == new Guid(Low),
                "Wolf wire carries actual configured companion GUID");
            foreach (int size in new[] { 31, 33, 51, 53, 72 })
            {
                byte[] malformed = new byte[size]; Array.Copy(packet, malformed, Math.Min(size, packet.Length));
                Check(!IsCompletePacket(malformed), "Wolf rejects invalid action packet length " + size);
            }
            foreach (int offset in new[] { 32, 33, 34, 35 })
            {
                byte[] malformed = (byte[])packet.Clone(); malformed[offset] = offset == 32 ? (byte)7 : (byte)1;
                Check(!IsCompletePacket(malformed), "Wolf rejects foreign action or reserved byte " + offset);
            }
            byte[] freezeKind = (byte[])packet.Clone(); freezeKind[6] = 0x2C;
            Check(!IsCompletePacket(freezeKind), "ordinary status wire rejects Wolf-only action eight");
            Check(new Version(PluginVersion).Minor == WireProtocol.CompatibilityRevision && WireProtocol.Revision == 255,
                "Wolf suite uses current plugin compatibility and wire255");
        }
        public static int RunWolfTests(string control)
        {
            Harmony harmony = new Harmony("etgm.wolf.native.offline");
            new EtgMultiplayerPlugin().InstallCombatHooks(harmony);
            Case("native Wolf End damage and percent debuff", WolfMinimum);
            if (control == "missing-hook" || control == "missing-damage-transpiler" || control == "early-send")
            {
                Console.WriteLine("WOLF checks=" + checks + " failures=" + failures);
                return failures == 0 ? 0 : 1;
            }
            foreach (bool deferred in new[] { false, true })
                Case("native Wolf target reread " + deferred, delegate { WolfSwitch(deferred); });
            Case("Wolf deferred", delegate { WolfDeferredAndHost(false); });
            Case("Wolf host local", delegate { WolfDeferredAndHost(true); });
            Case("Wolf native natural completion", delegate { WolfNatural(false); });
            Case("Wolf native interruption", delegate { WolfNatural(true); });
            Case("Wolf lifecycle and health channel", WolfLifecycleAndHealth);
            foreach (bool deferred in new[] { false, true }) foreach (bool immune in new[] { false, true })
                Case("Wolf lethal or zero " + deferred + "/" + immune, delegate { WolfLethalAndZero(deferred, immune); });
            Case("Wolf native refresh and reliable retries", WolfRefreshAndRetry);
            Case("Wolf exception finalizer", WolfFinalizer);
            Case("Wolf synthetic owner reread", WolfOwnerReread);
            Case("Wolf native no synergy and wire", WolfEndTargetAndWire);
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
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunWolfTests(arguments.Length > 1 ? arguments[1] : "none"); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
