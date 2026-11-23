using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public Vector2 WithX(float value) { return new Vector2(value, y); }
        public Vector3 ToVector3ZUp(float depth) { return new Vector3(x, y, depth); }
    }
}
public partial class tk2dBaseSprite { public Vector2 WorldTopCenter = new Vector2(2, 4); }
public partial class SpawnManager
{
    public static int stunDespawns;
    public static void Despawn(GameObject root) { stunDespawns++; UnityEngine.Object.Destroy(root); }
}
public partial class AIActor
{
    public int stunVfx;
    public GameObject PlayEffectOnActor(GameObject effect, Vector3 offset, bool attached, bool alreadyMiddleCenter)
    {
        stunVfx++;
        GameObject root = new GameObject(); root.AddComponent<tk2dSpriteAnimator>(); return root;
    }
}
public class BehaviorBase
{
    public bool overridable = true;
    public int ends, preDeaths;
    public bool IsOverridable() { return overridable; }
    public virtual void EndContinuousUpdate() { ends++; }
    public void OnActorPreDeath() { preDeaths++; }
}
public class AttackBehaviorBase : BehaviorBase
{
    protected AIActor m_aiActor;
    protected bool m_updateEveryFrame;
}
public partial class ExplodeInRadius : AttackBehaviorBase
{
    public ExplodeInRadius(AIActor actor) { m_aiActor = actor; }
}
public sealed class ThrowingBehavior : BehaviorBase
{
    public override void EndContinuousUpdate() { throw new InvalidOperationException("native interruption boundary failure"); }
}
public partial class HealthHaver { public bool PreventAllDamage; }
public partial class ExplodeOnDeath
{
    public bool LinearChainExplosion, ChainIsReversed;
    public ProjectileData explosionData = new ProjectileData();
}
public partial class BehaviorSpeculator
{
    public readonly IList OverrideBehaviors = new ArrayList(), TargetBehaviors = new ArrayList(),
        MovementBehaviors = new ArrayList(), AttackBehaviors = new ArrayList(), OtherBehaviors = new ArrayList();
    public float LocalDeltaTime { get { return BraveTime.DeltaTime; } }
    public float Timer { get { return m_stunTimer; } }
    public bool HasStunVfx { get { return m_extantStunVFX != null; } }
    public int nativeStunCalls;
    public bool lastCreateVfx;
    public void Bind(AIActor actor)
    {
        aiActor = actor; healthHaver = actor.healthHaver; actor.behaviorSpeculator = this;
        actor.healthHaver.OnPreDeath += OnPreDeath;
    }
    public BehaviorBase Running(bool interruptable, bool classSpecific)
    {
        BehaviorBase behavior = new BehaviorBase { overridable = interruptable };
        m_behaviors.Add(behavior);
        if (classSpecific) m_classSpecificContinuousBehavior.Add(AttackBehaviors, behavior);
        else m_activeContinuousBehavior = behavior;
        return behavior;
    }
    public void Running(BehaviorBase behavior)
    {
        m_behaviors.Add(behavior); m_activeContinuousBehavior = behavior;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool pendingStartSeen;
        private float followLoadTimer = -1;
        public static void ObserveStun(BehaviorSpeculator __instance, bool createVFX)
        {
            __instance.nativeStunCalls++; __instance.lastCreateVfx = createVFX;
            __instance.aiActor.nativeEvents.Add("stun");
        }
        private static Pair StunPair(float damage = 12)
        {
            Pair pair = FreezePair(damage);
            pair.projectile.AppliesFreeze = false;
            pair.projectile.AppliesStun = true; pair.projectile.StunApplyChance = 0.3f;
            pair.projectile.AppliedStunDuration = 3;
            pair.replica.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.replica);
            pair.authority.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.authority);
            SpawnManager.stunDespawns = 0;
            return pair;
        }
        private static byte[] StunShoot(Pair pair)
        {
            Instance = pair.client;
            int before = pair.client.sent.Count;
            pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody);
            Check(pair.client.sent.Count == before + 1, "stun collision sends one complete request");
            Check(pair.replica.behaviorSpeculator.nativeStunCalls == 0 && !pair.replica.behaviorSpeculator.IsStunned &&
                pair.replica.pathClears == 0 && pair.replica.stunVfx == 0, "replica never executes native stun");
            return pair.client.sent[pair.client.sent.Count - 1];
        }
        private static BasicBeamController StunBeam(Pair pair, bool ready = true)
        {
            pair.projectile.StunApplyChance = 1;
            BasicBeamController beam = new BasicBeamController {
                projectile = pair.projectile, TimeToStatus = 0.5f, statusEffectChance = 0.6f,
                statusEffectAccumulateMultiplier = 0.2f, chargeDelay = 0.6f
            };
            pair.replica.BeamStatusAmount = ready ? 0.5f : 0;
            beam.targets.Add(pair.replica.specRigidbody);
            return beam;
        }
        private static void StunSingle(bool deferred)
        {
            Pair pair = StunPair();
            bool callback = false, tail = false, sentAfter = true;
            pair.projectile.OnHitEnemy += delegate { callback = true; };
            pair.projectile.collisionTail = delegate { tail = true; };
            pair.client.onSend = delegate { sentAfter &= callback && tail; };
            byte[] packet = StunShoot(pair);
            Check(packet.Length == 52 && packet[32] == 3 && packet[33] == 1 && BitConverter.ToSingle(packet, 40) == 3,
                "ordinary kind3 carries native duration and createVFX only");
            Check(sentAfter && BitConverter.ToUInt16(packet, 8) == 0, "ID zero first send follows complete native callbacks");
            Time.unscaledTime = 1; pair.client.TickCombat(0.2f);
            Check(pair.client.sent.Count == 2 && pair.client.sent[1].Length == 52 &&
                BitConverter.ToUInt32(pair.client.sent[1], 12) == 1, "stun retry retains action and sequence");
            Receive(pair, packet, deferred);
            Check(pair.authority.behaviorSpeculator.nativeStunCalls == 1 && pair.authority.behaviorSpeculator.Timer == 3,
                deferred ? "deferred native stun applied once" : "inline native stun applied once");
            Check(pair.authority.stunVfx == 1 && pair.authority.behaviorSpeculator.HasStunVfx, "native stun creates one requested VFX");
            Check(pair.authority.pathClears == 1 && pair.authority.healthHaver.currentHealth == 88, "native stun clears path after direct damage");
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(pair.authority.behaviorSpeculator.nativeStunCalls == 1 && DirectCalls(pair.authority.healthHaver) == 1,
                "completed retry deduplicates damage and stun");
            Stats(pair.host, 1, 12, 0); Ack(pair, 12, 88);
        }
        private static void StunTimersAndInterrupt()
        {
            Pair pair = StunPair(0);
            BehaviorSpeculator behavior = pair.authority.behaviorSpeculator;
            BehaviorBase continuous = behavior.Running(true, false), specific = behavior.Running(true, true);
            Receive(pair, StunShoot(pair), false);
            Check(continuous.ends == 1 && specific.ends == 1 && behavior.IsInterruptable, "native Interrupt ends both continuous behavior classes");
            BraveTime.DeltaTime = 1; behavior.TickNativeStun();
            Check(behavior.Timer == 2 && behavior.HasStunVfx, "native timer decrements by local delta");
            pair.projectile.AppliedStunDuration = 1; Receive(pair, StunShoot(pair), false);
            Check(behavior.Timer == 2, "native stun timer takes max rather than adding");
            pair.projectile.AppliedStunDuration = 5; Receive(pair, StunShoot(pair), false);
            Check(behavior.Timer == 5 && pair.authority.stunVfx == 1, "longer stun replaces timer and reuses live VFX");
            BraveTime.DeltaTime = 6; behavior.TickNativeStun();
            Check(behavior.Timer == 0 && !behavior.IsStunned && !behavior.HasStunVfx && SpawnManager.stunDespawns == 1,
                "native expiry clamps zero and despawns VFX once");
            behavior.TickNativeStun(); Check(SpawnManager.stunDespawns == 1, "expired timer does not despawn twice");
            Receive(pair, StunShoot(pair), false); behavior.EndStun();
            Check(!behavior.IsStunned && !behavior.HasStunVfx && SpawnManager.stunDespawns == 2, "native explicit EndStun clears timer and VFX");
            foreach (bool classSpecific in new[] { false, true })
            {
                Pair blocked = StunPair(0); BehaviorBase running = blocked.authority.behaviorSpeculator.Running(false, classSpecific);
                Receive(blocked, StunShoot(blocked), true);
                Check(!blocked.authority.behaviorSpeculator.IsInterruptable && running.ends == 0, "nonoverridable behavior remains active");
                Check(blocked.authority.behaviorSpeculator.Timer == 3 && blocked.authority.stunVfx == 1 && blocked.authority.pathClears == 1,
                    "uninterruptible behavior still receives timer VFX and path clear");
            }
        }
        private static void StunGates()
        {
            foreach (string gate in new[] { "boss", "immune", "invulnerable", "animation" })
            {
                Pair pair = StunPair();
                if (gate == "boss") pair.authority.healthHaver.IsBoss = true;
                if (gate == "immune") pair.authority.behaviorSpeculator.ImmuneToStun = true;
                if (gate == "invulnerable") pair.authority.healthHaver.IsVulnerable = false;
                if (gate == "animation") pair.authority.healthHaver.spriteAnimator.invulnerable = true;
                Receive(pair, StunShoot(pair), true);
                Check(pair.authority.behaviorSpeculator.nativeStunCalls == 1 && !pair.authority.behaviorSpeculator.IsStunned &&
                    pair.authority.pathClears == 0 && pair.authority.stunVfx == 0, "native stun rejects " + gate);
            }
            Pair miss = StunPair(); UnityEngine.Random.sample = 0.31f;
            byte[] packet = StunShoot(miss); Receive(miss, packet, false);
            Check(packet.Length == 32 && miss.authority.behaviorSpeculator.nativeStunCalls == 0 && miss.authority.healthHaver.currentHealth == 88,
                "native projectile probability miss retains damage only");
            Pair edge = StunPair(); UnityEngine.Random.sample = 0.3f;
            Check(StunShoot(edge).Length == 32, "native probability strict less-than rejects equality");
            Pair ordinary = StunPair(); ordinary.projectile.AppliesStun = false;
            bool noScope = false; ordinary.projectile.collisionTail = delegate { noScope = ordinary.client.devolverScope == null; };
            Check(StunShoot(ordinary).Length == 32 && noScope, "ordinary projectile without effects allocates no capture scope");
        }
        private static void StunZeroDelayedAndLethal()
        {
            Pair zero = StunPair(0); byte[] packet = StunShoot(zero); Receive(zero, packet, true);
            Check(packet.Length == 52 && BitConverter.ToSingle(packet, 16) == 0 && DirectCalls(zero.authority.healthHaver) == 0 &&
                zero.authority.behaviorSpeculator.Timer == 3, "zero damage stun does not forge ApplyDamage");
            Pair delayed = StunPair(150); delayed.projectile.DelayedDamageToExploders = true;
            delayed.replica.gameObject.AddComponent<ExplodeOnDeath>();
            byte[] effect = StunShoot(delayed); Receive(delayed, effect, true);
            Check(delayed.authority.behaviorSpeculator.Timer == 3 && DirectCalls(delayed.authority.healthHaver) == 0,
                "delayed native damage sends stun effect first");
            Instance = delayed.client; delayed.replica.specRigidbody.ResumeDelayed();
            byte[] damage = delayed.client.sent[delayed.client.sent.Count - 1]; Receive(delayed, damage, false);
            Check(damage.Length == 32 && delayed.authority.healthHaver.IsDead && delayed.authority.behaviorSpeculator.nativeStunCalls == 1,
                "delayed lethal damage does not repeat stun");
            Check(!delayed.authority.behaviorSpeculator.IsStunned && !delayed.authority.behaviorSpeculator.HasStunVfx,
                "native OnPreDeath clears stun timer and VFX");
            foreach (bool deferred in new[] { false, true })
            {
                Pair lethal = StunPair(150); Receive(lethal, StunShoot(lethal), deferred);
                Check(lethal.authority.healthHaver.IsDead && lethal.authority.behaviorSpeculator.nativeStunCalls == 0,
                    "ordinary lethal receiver suppresses stun");
            }
        }
        private static void StunBeamPaths()
        {
            foreach (bool lethal in new[] { false, true }) foreach (bool deferred in new[] { false, true })
            {
                Pair pair = StunPair(lethal ? 1500 : 60); BasicBeamController beam = StunBeam(pair);
                bool tail = false, late = true; beam.tail = delegate { tail = true; }; pair.client.onSend = delegate { late &= tail; };
                Instance = pair.client; beam.FrameUpdate(); byte[] packet = pair.client.sent[0];
                Check(pair.replica.behaviorSpeculator.nativeStunCalls == 0 && pair.replica.stunVfx == 0, "beam replica never executes native stun");
                Check(packet.Length == 52 && packet[32] == 3 && packet[33] == 3 && late, "beam kind3 retains after-lethal flag and batches until frame tail");
                Receive(pair, packet, deferred);
                if (lethal) Check(pair.authority.healthHaver.IsDead && pair.authority.behaviorSpeculator.nativeStunCalls == 1 &&
                    !pair.authority.behaviorSpeculator.IsStunned, "lethal beam reaches native stun which rejects dead invulnerable target");
                else Check(pair.authority.behaviorSpeculator.Timer == 3 && pair.authority.healthHaver.currentHealth == 94,
                    "beam native hit applies direct delta-scaled damage then stun");
                Ack(pair, lethal ? 100 : 6, lethal ? 0 : 94);
            }
            Pair miss = StunPair(26); BasicBeamController chance = StunBeam(miss);
            UnityEngine.Random.sample = 0.2f; chance.FrameUpdate();
            Check(miss.client.sent[0].Length == 32 && miss.replica.behaviorSpeculator.nativeStunCalls == 0,
                "Gun331 beam uses sliced controller probability rather than projectile chance or freeze multiplier");
            Pair hit = StunPair(26); BasicBeamController success = StunBeam(hit);
            UnityEngine.Random.sample = BraveMathCollege.SliceProbability(0.6f, 0.1f) / 2; success.FrameUpdate();
            Check(hit.client.sent[0].Length == 52, "Gun331 sliced probability success captures native stun");
        }
        private static void StunBeamDecay()
        {
            Pair pair = StunPair(26);
            BasicBeamController clientBeam = StunBeam(pair, false), hostBeam = StunBeam(pair, false);
            hostBeam.targets.Clear(); hostBeam.targets.Add(pair.authority.specRigidbody);
            clientBeam.State = hostBeam.State = BasicBeamController.BeamState.Charging;
            for (int tick = 0; tick < 6; tick++)
            {
                Instance = pair.client; pair.client.TickBeamClientBoundary(); clientBeam.FrameUpdate();
                Instance = pair.host; pair.authority.TickNativeBeamStatus(); hostBeam.FrameUpdate();
                Check(pair.client.sent.Count == 0 && pair.authority.behaviorSpeculator.nativeStunCalls == 0,
                    "Gun331 native charging gate suppresses hits tick " + tick);
            }
            Check(clientBeam.State == BasicBeamController.BeamState.Firing && hostBeam.State == BasicBeamController.BeamState.Firing,
                "Gun331 chargeDelay transitions at 0.6 seconds in bounded driver");
            for (int contact = 1; contact <= 5; contact++)
            {
                Instance = pair.client; pair.client.TickBeamClientBoundary(); clientBeam.FrameUpdate();
                Instance = pair.host; pair.authority.TickNativeBeamStatus(); hostBeam.FrameUpdate();
                Check(Math.Abs(pair.replica.BeamStatusAmount - pair.authority.BeamStatusAmount) < 0.00001f,
                    "replica production decay matches native accumulation every tick");
                Check((pair.client.sent[contact - 1].Length == 52) == (contact == 5) &&
                    pair.authority.behaviorSpeculator.nativeStunCalls == (contact == 5 ? 1 : 0),
                    "native and replica TimeToStatus crossing agrees contact " + contact);
            }
            for (int tick = 0; tick < 20; tick++) { pair.client.TickBeamClientBoundary(); pair.authority.TickNativeBeamStatus(); }
            Check(pair.replica.BeamStatusAmount == 0 && pair.authority.BeamStatusAmount == 0,
                "stopped beam decays accumulated status to zero on both paths");
            for (int contact = 1; contact <= 5; contact++)
            {
                Instance = pair.client; pair.client.TickBeamClientBoundary(); clientBeam.FrameUpdate();
                Instance = pair.host; pair.authority.TickNativeBeamStatus(); hostBeam.FrameUpdate();
                Check((pair.client.sent[4 + contact].Length == 52) == (contact == 5) &&
                    pair.authority.behaviorSpeculator.nativeStunCalls == (contact == 5 ? 2 : 1),
                    "recontact requires fresh native accumulation contact " + contact);
            }
            float before = pair.authority.BeamStatusAmount; pair.host.TickBeamClientBoundary();
            Check(pair.authority.BeamStatusAmount == before, "host does not run extra replica decay");
            pair.client.pendingStartSeen = true; before = pair.replica.BeamStatusAmount; pair.client.TickBeamClientBoundary();
            Check(pair.replica.BeamStatusAmount == before, "actual client tick start guard retained");
            pair.client.pendingStartSeen = false; GameManager.Instance.IsLoadingLevel = true; pair.client.TickBeamClientBoundary();
            Check(pair.replica.BeamStatusAmount == before, "actual client tick loading guard retained");
            GameManager.Instance.IsLoadingLevel = false; pair.client.followLoadTimer = 0; pair.client.TickBeamClientBoundary();
            Check(pair.replica.BeamStatusAmount == before, "actual client tick follow-load guard retained");
        }
        private static void StunInterruptionDamage()
        {
            foreach (string mode in new[] { "inline", "deferred", "host" })
            {
                Pair pair = StunPair(); pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 15;
                pair.authority.behaviorSpeculator.Running(new ExplodeInRadius(pair.authority));
                int slot = mode == "host" ? 0 : 1;
                if (mode == "host") { Instance = pair.host; pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody); }
                else Receive(pair, StunShoot(pair), mode == "deferred");
                Check(pair.authority.healthHaver.IsDead && pair.authority.healthHaver.calls.Count == 2 &&
                    pair.authority.healthHaver.calls[1].source == "self-immolation" && pair.authority.healthHaver.calls[1].damage == float.MaxValue,
                    "real ExplodeInRadius interruption self-immolates remaining three HP " + mode);
                PlayerRunStats stats = pair.host.GetRunStats(slot);
                RoomLedgerEntry room = pair.host.RoomLedgerFor("fixture-room");
                RoomLedgerShare share = RoomShareFor(stats, "fixture-room");
                Check(stats.damageDealt == 15 && stats.kills == 1 && room.damage == 15 && room.kills == 1 &&
                    share.damage == 15 && share.kills == 1 && pair.host.worldUnknownDamage == 0,
                    "native self-immolation credits requester damage15 kill1 without unknown");
                Check(pair.host.applyingEffectAttributionSlot == -1 && pair.host.applyingHitSlot == -1,
                    "stun interruption restores prior attribution scope " + mode);
                if (mode != "host") Ack(pair, 12, 3);
                else Check(pair.host.sent.Count == 0, "host self-immolation stays native without request");
                Check(pair.replica.healthHaver.currentHealth == 15 && pair.replica.behaviorSpeculator.nativeStunCalls == 0,
                    "replica never runs explosive interruption");
            }
            foreach (bool host in new[] { false, true })
            {
                Pair pair = StunPair(); pair.authority.behaviorSpeculator.Running(new ThrowingBehavior());
                pair.host.applyingEffectAttributionSlot = 2;
                bool threw = false;
                try
                {
                    if (host) { Instance = pair.host; pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody); }
                    else Receive(pair, StunShoot(pair), false);
                }
                catch (InvalidOperationException) { threw = true; }
                Check(threw && pair.host.applyingEffectAttributionSlot == 2 && pair.host.applyingHitSlot == -1 && pair.host.devolverScope == null,
                    "native interrupt exception restores attribution and hit scopes " + host);
            }
        }
        private static void StunInterruptionStatusList()
        {
            foreach (string mode in new[] { "host", "inline", "deferred", "direct-lethal" })
            {
                Pair pair = StunPair(mode == "direct-lethal" ? 20 : 12);
                pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 15;
                pair.authority.behaviorSpeculator.Running(new ExplodeInRadius(pair.authority));
                GameActorFreezeEffect effect = Configured(33);
                FreezeEffectSource source = new FreezeEffectSource { pickup = 278, kind = 3 };
                configuredSources[effect] = source; configuredTemplates[SourceKey(source)] = effect;
                pair.projectile.statusEffectsToApply.Add(effect);
                if (mode == "host") { Instance = pair.host; pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody); }
                else
                {
                    byte[] packet = StunShoot(pair); FreezeHitAction[] actions = ReadFreezeHitActions(packet);
                    Check(actions.Length == 2 && actions[0].kind == 3 && actions[1].kind == 1 && actions[1].source.pickup == 278,
                        "Gun539 configured Frost Bullets status list follows stun in native HandleDamage");
                    Receive(pair, packet, mode == "deferred");
                }
                if (mode == "direct-lethal")
                    Check(pair.authority.applied == 0 && pair.authority.behaviorSpeculator.nativeStunCalls == 0,
                        "ordinary direct lethal still rejects the entire status block");
                else
                {
                    Check(pair.authority.healthHaver.IsDead && string.Join(",", pair.authority.nativeEvents.ToArray()) == "stun,freeze" &&
                        pair.authority.applied == 1 && pair.authority.ActiveEffects == 1,
                        "ordinary status list freeze still invokes native effect after stun self-immolation");
                    Check(pair.replica.applied == 0 && pair.replica.forcedDeaths == 0, "post-interruption status never applies to replica");
                    if (mode != "host") Ack(pair, 12, 3);
                }
            }
        }
        private static void StunMixedOrder(bool beam)
        {
            Pair pair = StunPair(beam ? 60 : 6); pair.projectile.AppliesFreeze = true;
            AddModifier(pair.projectile, Low, Middle, High);
            byte[] packet;
            if (beam) { StunBeam(pair).FrameUpdate(); packet = pair.client.sent[0]; }
            else packet = StunShoot(pair);
            FreezeHitAction[] actions = ReadFreezeHitActions(packet);
            Check(actions.Length == 3 && actions[0].kind == (beam ? 0 : 1) && actions[1].kind == 3 && actions[2].kind == (beam ? 2 : 0),
                "mixed packet preserves native action order " + beam);
            Receive(pair, packet, true);
            Check(string.Join(",", pair.authority.nativeEvents.ToArray()) == (beam ? "devolve,stun,freeze" : "freeze,stun,devolve"),
                beam ? "host mixed beam order devolve stun freeze" : "host mixed ordinary order freeze stun devolve");
            Check(pair.replica.applied == 0 && pair.replica.behaviorSpeculator.nativeStunCalls == 0 && pair.replica.forcedDeaths == 0,
                "mixed replica performs no effects or force death");
            Check(pair.authority.rewards == 1 && AIActor.spawned.Count == 1, "mixed native replacement reward and spawn sinks fire once");
            Stats(pair.host, 1, 6, 1); Ack(pair, 6, 94);
        }
        private static void StunHostAndException()
        {
            foreach (bool beam in new[] { false, true }) foreach (bool lethal in new[] { false, true })
            {
                Pair pair = StunPair(lethal ? 1500 : 6); Instance = pair.host;
                if (beam)
                {
                    BasicBeamController controller = StunBeam(pair); controller.targets.Clear(); controller.targets.Add(pair.authority.specRigidbody);
                    pair.authority.BeamStatusAmount = 0.5f; controller.FrameUpdate();
                }
                else pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody);
                Check(pair.host.sent.Count == 0 && pair.host.devolverScope == null, "host local native hit sends no request " + beam + "/" + lethal);
                Check(pair.authority.behaviorSpeculator.nativeStunCalls == (lethal && !beam ? 0 : 1) &&
                    pair.authority.behaviorSpeculator.IsStunned == !lethal, "host native ordinary and beam lethal gates retained " + beam + "/" + lethal);
            }
            Pair failure = StunPair(); failure.projectile.OnHitEnemy += delegate { throw new InvalidOperationException("stun fixture callback"); };
            bool threw = false; try { StunShoot(failure); } catch (InvalidOperationException) { threw = true; }
            Check(threw && failure.client.devolverScope == null && failure.client.sent.Count == 1,
                "native callback exception finalizer restores scope and flushes captured action once");
        }
        private static void StunWire()
        {
            Check(WireProtocol.CompatibilityRevision == new Version(PluginVersion).Minor && WireProtocol.Revision == 255,
                "stun plugin version matches compatibility and wire255 retained");
            Pair pair = StunPair(); byte[] valid = StunShoot(pair);
            Check(IsCompletePacket(valid), "actual Mod admits kind3 packet");
            FreezeHitAction action = ReadFreezeHitActions(valid)[0];
            Check(action.kind == 3 && action.stunFlags == 1 && action.stunDuration == 3, "actual receiver decodes flags and duration");
            foreach (int offset in new[] { 34, 35, 36, 37, 38, 39, 44, 45, 46, 47, 48, 49, 50, 51 })
            {
                byte[] bad = (byte[])valid.Clone(); bad[offset] = 1; Check(!IsCompletePacket(bad), "kind3 rejects reserved byte " + offset);
            }
            foreach (byte flags in new byte[] { 4, 128, 255 })
            {
                byte[] bad = (byte[])valid.Clone(); bad[33] = flags; Check(!IsCompletePacket(bad), "kind3 rejects flag " + flags);
            }
            foreach (float duration in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] bad = (byte[])valid.Clone(); Array.Copy(BitConverter.GetBytes(duration), 0, bad, 40, 4);
                Check(!IsCompletePacket(bad), "kind3 rejects nonfinite duration " + duration);
            }
            foreach (int length in new[] { 32, 51, 53, 71, 1172 }) Check(!IsCompletePacket(Shape(length, 0x2C)), "kind3 action shape rejects length " + length);
            byte[] unknown = (byte[])valid.Clone(); unknown[32] = 4; Check(!IsCompletePacket(unknown), "unknown kind4 rejected");
            Pair noVfx = StunPair(0); byte[] silent = StunShoot(noVfx); silent[33] = 0;
            Receive(noVfx, silent, true);
            Check(noVfx.authority.behaviorSpeculator.Timer == 3 && !noVfx.authority.behaviorSpeculator.lastCreateVfx && noVfx.authority.stunVfx == 0,
                "decoded createVFX false reaches native Stun unchanged");
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunStunTests()
        {
            Harmony harmony = new Harmony("etgm.stun.offline");
            new EtgMultiplayerPlugin().InstallCombatHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveStun"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeApplied"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "Transmogrify"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeTransform"));
            Case("stun wire", StunWire);
            Case("inline stun", delegate { StunSingle(false); }); Case("deferred stun", delegate { StunSingle(true); });
            Case("native timers and Interrupt", StunTimersAndInterrupt);
            Case("native gates and probability", StunGates);
            Case("zero delayed and ordinary lethal", StunZeroDelayedAndLethal);
            Case("beam native calls", StunBeamPaths);
            Case("beam native and replica decay", StunBeamDecay);
            Case("native stun interruption damage", StunInterruptionDamage);
            Case("native status list after stun interruption", StunInterruptionStatusList);
            Case("ordinary mixed order", delegate { StunMixedOrder(false); });
            Case("beam mixed order", delegate { StunMixedOrder(true); });
            Case("host local and finalizer", StunHostAndException);
            Console.WriteLine("STUN checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class StunEntry
{
    public static int Main(string[] arguments)
    {
        string core = arguments[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunStunTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
