using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public static partial class Random { public static readonly Queue<float> samples = new Queue<float>(); }
    public static partial class Mathf
    {
        public static float Min(params float[] values) { float result = float.PositiveInfinity; foreach (float value in values) result = Math.Min(result, value); return result; }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Floor(float value) { return (float)Math.Floor(value); }
    }
    public partial struct Vector2
    {
        public static Vector2 Min(Vector2 left, Vector2 right) { return new Vector2(Math.Min(left.x, right.x), Math.Min(left.y, right.y)); }
        public static Vector2 Max(Vector2 left, Vector2 right) { return new Vector2(Math.Max(left.x, right.x), Math.Max(left.y, right.y)); }
    }
}
public partial class tk2dSpriteAnimationClip { public float fps = 12; }
public partial class tk2dSpriteAnimator
{
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> AnimationCompleted;
    public void Play(tk2dSpriteAnimationClip clip, float start, float rate) { }
}
public partial class PixelCollider
{
    public enum PixelColliderGeneration { Manual, Automatic }
    public PixelColliderGeneration ColliderGenerationMode;
    public Vector2 UnitBottomLeft, UnitTopRight;
}
public enum ColliderType { Ground }
public partial class SpeculativeRigidbody { public PixelCollider GetPixelCollider(ColliderType type) { return null; } }
public class GameOptions
{
    public enum GenericHighMedLowOption { HIGH, MEDIUM, LOW }
    public GenericHighMedLowOption ShaderQuality = GenericHighMedLowOption.LOW;
}
public partial class GameManager { public static GameOptions Options = new GameOptions(); }
public partial class PlayerController { public bool IsOnFire; }
public static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING, STRAIGHT_UP_FIRE, STRAIGHT_UP_GREEN_FIRE }
    public static void DoRandomParticleBurst(int count, Vector2 minimum, Vector2 maximum, Vector3 direction,
        float angle, float magnitude, float? lifetime, float? size, Color? color, SparksType type) { }
}
public static class DeadlyDeadlyGoopManager
{
    public static int ignitions;
    public static Action onIgnite;
    public static void IgniteGoopsCircle(Vector2 point, float radius) { ignitions++; if (onIgnite != null) onIgnite(); }
}
public partial class GameActor
{
    public RuntimeGameActorEffectData EffectDataAt(int index) { return m_activeEffectData[index]; }
    public GameActorEffect EffectAt(int index) { return m_activeEffects[index]; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool pendingStartSeen;
        private float followLoadTimer = -1;
        private static readonly Dictionary<GameActorHealthEffect, FreezeEffectSource> healthSources = new Dictionary<GameActorHealthEffect, FreezeEffectSource>();
        private static readonly Dictionary<string, GameActorHealthEffect> healthTemplates = new Dictionary<string, GameActorHealthEffect>();
        private sealed class HealthEffectCall
        {
            public GameActor actor;
            public GameActorEffect effect;
            public float partial;
        }
        private static readonly List<HealthEffectCall> healthCalls = new List<HealthEffectCall>();
        public static void ObserveHealthEffect(GameActor __instance, GameActorEffect effect, float sourcePartialAmount)
        {
            if (Instance != null && Instance.hosting)
            {
                healthCalls.Add(new HealthEffectCall { actor = __instance, effect = effect, partial = sourcePartialAmount });
                __instance.nativeEvents.Add("apply:" + effect.effectIdentifier);
            }
        }
        private static bool TryDescribeHealthEffect(GameActorHealthEffect effect, out FreezeEffectSource source)
        { return healthSources.TryGetValue(effect, out source); }
        private static GameActorHealthEffect ResolveHealthEffect(FreezeEffectSource source, bool fire)
        {
            GameActorHealthEffect effect;
            return healthTemplates.TryGetValue(SourceKey(source), out effect) && (effect is GameActorFireEffect) == fire ? effect : null;
        }
        private static GameActorHealthEffect HealthTemplate(bool fire, ushort pickup = 0, byte sourceKind = 3)
        {
            GameActorHealthEffect effect = fire ? new GameActorFireEffect { FlameVfx = new List<GameObject>() } : new GameActorHealthEffect();
            effect.DamagePerSecondToEnemies = fire ? 4 : 3; effect.duration = fire ? 4 : 2.5f;
            effect.effectIdentifier = fire ? "fire" : "poison";
            effect.resistanceType = EffectResistanceType.None; effect.stackMode = GameActorEffect.EffectStackingMode.Refresh;
            effect.ignitesGoops = fire;
            FreezeEffectSource source = new FreezeEffectSource { pickup = pickup == 0 ? (ushort)(fire ? 295 : 204) : pickup, kind = sourceKind };
            healthSources[effect] = source; healthTemplates[SourceKey(source)] = effect;
            return effect;
        }
        private static Pair HealthPair(bool fire, float damage)
        {
            Pair pair = Fresh(false);
            healthSources.Clear(); healthTemplates.Clear();
            configuredSources.Clear(); configuredTemplates.Clear();
            UnityEngine.Random.samples.Clear(); healthCalls.Clear(); DeadlyDeadlyGoopManager.onIgnite = null;
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 100;
            pair.projectile.baseData.damage = damage;
            pair.projectile.statusEffectsToApply.Add(HealthTemplate(fire));
            BraveTime.DeltaTime = 0.5f; DeadlyDeadlyGoopManager.ignitions = 0;
            return pair;
        }
        private static void HealthDirect(Pair pair, bool fire)
        {
            pair.projectile.statusEffectsToApply.Clear();
            GameActorHealthEffect effect = HealthTemplate(fire, (ushort)(fire ? 336 : 207), 0);
            if (fire)
            {
                effect.resistanceType = EffectResistanceType.Fire;
                pair.projectile.AppliesFire = true; pair.projectile.FireApplyChance = 1; pair.projectile.fireEffect = effect;
            }
            else
            {
                pair.projectile.AppliesPoison = true; pair.projectile.PoisonApplyChance = 0.5f; pair.projectile.healthEffect = effect;
            }
        }
        private static BasicBeamController HealthBeam(Pair pair, bool host = false)
        {
            BasicBeamController beam = new BasicBeamController { projectile = pair.projectile,
                statusEffectChance = 0.6f, TimeToStatus = 0, statusEffectAccumulateMultiplier = 0.25f };
            beam.targets.Add(host ? pair.authority.specRigidbody : pair.replica.specRigidbody);
            return beam;
        }
        private static string HealthKinds(byte[] packet)
        {
            FreezeHitAction[] actions = ReadFreezeHitActions(packet);
            List<string> kinds = new List<string>();
            if (actions != null) foreach (FreezeHitAction action in actions) kinds.Add(action.kind.ToString());
            return string.Join(",", kinds.ToArray());
        }
        private static byte[] HealthShoot(Pair pair)
        {
            Instance = pair.client;
            int count = pair.client.sent.Count;
            pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody);
            Check(pair.client.sent.Count == count + 1, "Health native shot produces one completed request");
            return pair.client.sent[pair.client.sent.Count - 1];
        }
        private static void HealthReceive(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host;
            Check(IsCompletePacket(packet), "Health real Mod validates received ordered actions");
            pair.host.hostHitBudget = deferred ? 0 : 8;
            int before = healthCalls.Count, damageCalls = pair.authority.healthHaver.calls.Count;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            if (deferred)
            {
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                Check(pair.host.deferredHostHitCount == 1 && healthCalls.Count == before && pair.authority.healthHaver.calls.Count == damageCalls,
                    "Health queued retry keeps actions deferred exactly once");
                pair.host.DrainDeferredHostHits(1);
            }
        }
        private static void HealthMinimum(bool fire, bool hostLocal, float direct)
        {
            Pair pair = HealthPair(fire, direct);
            GameActorHealthEffect template = (GameActorHealthEffect)pair.projectile.statusEffectsToApply[0];
            int slot = hostLocal ? 0 : 1;
            byte[] packet = null;
            if (hostLocal)
            {
                Instance = pair.host;
                pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody);
            }
            else
            {
                Instance = pair.client;
                pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody);
                Check(pair.client.sent.Count == 1, "Health native collision emits one complete request");
                if (pair.client.sent.Count == 0) return;
                packet = pair.client.sent[0];
                Check(IsCompletePacket(packet) && packet.Length == 52 && packet[32] == (fire ? 5 : 4),
                    "Health actual Mod admits captured normal action");
                Check(pair.replica.ActiveEffects == 0 && pair.replica.healthHaver.calls.Count == 0,
                    "Health client never applies status or damage");
                Instance = pair.host; pair.host.hostHitBudget = 8;
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            }
            Check(pair.authority.ActiveEffects == 1 && ReferenceEquals(pair.authority.ActiveEffect, template),
                "Health receiver installs original shared effect reference");
            Check(pair.authority.healthHaver.currentHealth == 100 - direct && pair.authority.healthHaver.calls.Count == (direct > 0 || hostLocal ? 1 : 0),
                "Health direct hit count preserves zero damage effect request");
            Check(pair.authority.ActiveEffects == 1 && pair.host.healthEffectOwners.ContainsKey(pair.authority.ActiveData) &&
                pair.host.healthEffectOwners[pair.authority.ActiveData] == slot, "Health real ApplyEffect call edge records initial owner");
            int beforeTick = pair.authority.healthHaver.calls.Count;
            pair.authority.TickNativeEffects();
            float tickDamage = template.DamagePerSecondToEnemies * BraveTime.DeltaTime;
            Check(pair.authority.healthHaver.calls.Count == beforeTick + 1 && pair.authority.healthHaver.currentHealth == 100 - direct - tickDamage,
                "Health real native tick applies configured DPS once");
            Check(Math.Abs(pair.host.GetRunStats(slot).damageDealt - direct - tickDamage) < 0.001 &&
                Math.Abs(pair.host.RoomLedgerFor("fixture-room").damage - direct - tickDamage) < 0.001 && pair.host.worldUnknownDamage == 0,
                "Health direct and native tick credit owner and room");
            Check(pair.host.healthEffectDamageSlot == null && pair.host.applyingHealthHitSlot == -1,
                "Health tick and receive scopes restore");
            if (!hostLocal)
            {
                byte[] ack = pair.host.acks[pair.host.acks.Count - 1];
                Check(BitConverter.ToSingle(ack, 12) == direct && BitConverter.ToSingle(ack, 16) == 100 - direct,
                    "Health ACK retains direct result before DOT");
            }
        }
        private static void HealthLifecycle(bool fire)
        {
            Pair pair = HealthPair(fire, 0);
            byte[] packet = HealthShoot(pair); HealthReceive(pair, packet, true);
            Check(pair.authority.ActiveEffects == 1, "Health deferred action survives queue " + fire);
            if (pair.authority.ActiveEffects == 0) return;
            RuntimeGameActorEffectData runtime = pair.authority.ActiveData;
            GameActorHealthEffect original = (GameActorHealthEffect)pair.authority.ActiveEffect;
            pair.authority.TickNativeEffects();
            Check(runtime.elapsed == 0.5f, "Health native update advances runtime elapsed");
            GameActorHealthEffect incoming = HealthTemplate(fire, 569);
            incoming.DamagePerSecondToEnemies = fire ? 4 : 5; incoming.duration = fire ? 4 : 10;
            pair.projectile.statusEffectsToApply[0] = incoming;
            pair.client.mySlot = 2; pair.peer = new Peer { assignedSlot = 2 };
            byte[] refresh = HealthShoot(pair); HealthReceive(pair, refresh, false);
            Check(pair.authority.ActiveEffects == 1 && ReferenceEquals(runtime, pair.authority.ActiveData) &&
                ReferenceEquals(original, pair.authority.ActiveEffect) && runtime.elapsed == 0 && pair.host.healthEffectOwners.ContainsKey(runtime) && pair.host.healthEffectOwners[runtime] == 1,
                "Health same-ID Refresh keeps first runtime effect and owner");
            int calls = healthCalls.Count, damage = pair.authority.healthHaver.calls.Count;
            runtime.elapsed = 0.25f;
            pair.host.HandleEnemyHit(refresh, new PeerHandle(), pair.peer);
            Check(runtime.elapsed == 0.25f && healthCalls.Count == calls && pair.authority.healthHaver.calls.Count == damage,
                "Health completed retry does not refresh timer or reapply");
            int ticks = fire ? 8 : 5;
            for (int index = 0; index < ticks; index++) pair.authority.TickNativeEffects();
            float total = original.DamagePerSecondToEnemies * 0.5f * (ticks + 1);
            Check(pair.authority.ActiveEffects == 0 && pair.host.healthEffectOwners.Count == 0,
                "Health natural expiry reaches real RemoveEffect cleanup");
            Check(Math.Abs(pair.host.GetRunStats(1).damageDealt - total) < 0.001 && pair.host.GetRunStats(2).damageDealt == 0 &&
                Math.Abs(pair.host.RoomLedgerFor("fixture-room").damage - total) < 0.001,
                "Health refreshed DOT uses original DPS duration and owner");
            Check(DeadlyDeadlyGoopManager.ignitions == (fire ? ticks + 1 : 0), "Fire native base tick ignites once per tick");
        }
        private static void HealthUnknown()
        {
            foreach (string fallback in new[] { "all", "active", "cause", "environment" })
            {
                Pair pair = HealthPair(false, 0); Instance = pair.host;
                GameActorHealthEffect template = (GameActorHealthEffect)pair.projectile.statusEffectsToApply[0];
                pair.authority.ApplyEffect(template);
                RuntimeGameActorEffectData runtime = pair.authority.ActiveData;
                Check(!pair.host.healthEffectOwners.ContainsKey(runtime), "environment first install has no player owner " + fallback);
                HealthReceive(pair, HealthShoot(pair), false);
                Check(!pair.host.healthEffectOwners.ContainsKey(runtime) && ReferenceEquals(runtime, pair.authority.ActiveData),
                    "player Refresh never claims environment runtime " + fallback);
                if (fallback == "all") { pair.host.applyingHitSlot = 3; pair.host.applyingEffectAttributionSlot = 3; }
                if (fallback == "all" || fallback == "active") pair.host.applyingEffectSlot = 3;
                if (fallback == "all" || fallback == "cause") { pair.host.effectCauseSlot = 3; pair.host.effectCauseUntil = 20; }
                pair.host.environmentActorSlot = 3; pair.host.environmentActorExpiresAt = 20;
                pair.host.healthEffectDamageSlot = 2;
                pair.authority.TickNativeEffects();
                Check(pair.host.worldUnknownDamage == 1.5 && pair.host.GetRunStats(1).damageDealt == 0 &&
                    pair.host.GetRunStats(2).damageDealt == 0 && pair.host.GetRunStats(3).damageDealt == 0 &&
                    pair.host.RoomLedgerFor("fixture-room").damage == 1.5,
                    "Health explicit unknown bypasses active cause and environment fallbacks " + fallback);
                Check(pair.host.healthEffectDamageSlot == 2, "Health tick restores previous nullable slot " + fallback);
            }
        }
        private static void HealthRemovalAndException()
        {
            Pair pair = HealthPair(true, 0); HealthReceive(pair, HealthShoot(pair), false);
            pair.host.healthEffectDamageSlot = 2;
            DeadlyDeadlyGoopManager.onIgnite = delegate { throw new InvalidOperationException("goop boundary failure"); };
            bool threw = false;
            try { pair.authority.TickNativeEffects(); } catch (InvalidOperationException) { threw = true; }
            DeadlyDeadlyGoopManager.onIgnite = null;
            Check(threw && pair.host.healthEffectDamageSlot == 2 && pair.host.GetRunStats(1).damageDealt == 2,
                "Health real tick exception restores scope after one Fire damage");
            pair.authority.RemoveEffect("fire");
            Check(pair.authority.ActiveEffects == 0 && pair.host.healthEffectOwners.Count == 0,
                "Health explicit removal clears original runtime owner");
            Pair dead = HealthPair(false, 0); HealthReceive(dead, HealthShoot(dead), false);
            dead.authority.healthHaver.currentHealth = 0;
            dead.authority.RemoveEffect("poison");
            Check(dead.authority.ActiveEffects == 1 && dead.host.healthEffectOwners.Count == 1,
                "native dead actor skips ordinary RemoveEffect cleanup");
            dead.authority.CurrentGun = new Gun(); StaticReferenceManager.AllEnemies.Clear(); StaticReferenceManager.AllEnemies.Add(dead.authority);
            AccessTools.DeclaredMethod(typeof(AIActor), "OnDestroy").Invoke(dead.authority, null);
            Check(dead.host.healthEffectOwners.Count == 0 && dead.authority.callbackDeregistrations == 1 && dead.authority.destroyCallbacks == 0,
                "native derived destruction clears health owner without base callback");
        }
        private static void HealthMixed(bool beam, bool local)
        {
            Pair pair = HealthPair(false, beam ? 12 : 6);
            HealthDirect(pair, false); HealthDirect(pair, true);
            pair.projectile.AppliesFreeze = true; pair.projectile.FreezeApplyChance = 1;
            pair.projectile.freezeEffect = Configured(30);
            pair.projectile.AppliesStun = true; pair.projectile.StunApplyChance = 1; pair.projectile.AppliedStunDuration = 3;
            pair.replica.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.replica);
            pair.authority.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.authority);
            GameActorFireEffect green = (GameActorFireEffect)HealthTemplate(true, 722, 0);
            green.effectIdentifier = "green_fire"; green.duration = 120; green.IsGreenFire = true;
            pair.projectile.statusEffectsToApply.Add(green);
            AddModifier(pair.projectile, Low, Middle, High);
            bool callback = false, tail = false, late = true;
            pair.projectile.OnHitEnemy += delegate { callback = true; };
            pair.projectile.collisionTail = delegate { tail = true; };
            pair.client.onSend = delegate { late &= callback && tail; };
            Instance = local ? pair.host : pair.client;
            if (beam)
            {
                BasicBeamController controller = HealthBeam(pair, local); controller.tail = delegate { tail = true; };
                controller.FrameUpdate();
            }
            else pair.projectile.OnRigidbodyCollision(local ? pair.authority.specRigidbody : pair.replica.specRigidbody);
            byte[] packet = null;
            if (!local)
            {
                packet = pair.client.sent[0];
                Check(late && BitConverter.ToUInt16(packet, 8) == 0, "Health mixed first send waits for callback and tail " + beam);
                Check(HealthKinds(packet) == (beam ? "0,6,7,3,2" : "4,1,5,3,5,0"), "Health mixed wire preserves native order " + beam);
                int draws = UnityEngine.Random.draws;
                Time.unscaledTime = 1; pair.client.TickCombat(0.2f);
                Check(pair.client.sent.Count == 2 && HealthKinds(pair.client.sent[1]) == HealthKinds(packet) &&
                    UnityEngine.Random.draws == draws, "Health reliable retry keeps selected actions without reroll " + beam);
                HealthReceive(pair, packet, true);
            }
            string expected = beam ? "devolve,apply:poison,apply:fire,stun,apply:freeze" :
                "apply:poison,apply:freeze,apply:fire,stun,apply:green_fire,devolve";
            Check(string.Join(",", pair.authority.nativeEvents.ToArray()) == expected, "Health mixed host native action order " + beam + "/" + local);
            Check(pair.authority.rewards == 1 && AIActor.spawned.Count == 1 && pair.replica.ActiveEffects == 0 &&
                pair.replica.forcedDeaths == 0 && pair.replica.behaviorSpeculator.nativeStunCalls == 0,
                "Health mixed native reward and spawn sinks once with no replica effects " + beam + "/" + local);
            Check(pair.host.GetRunStats(local ? 0 : 1).damageDealt == 6 && pair.host.RoomLedgerFor("fixture-room").damage == 6 &&
                pair.host.worldUnknownDamage == 0, "Health mixed direct statistics exclude erasure " + beam + "/" + local);
            if (local) Check(pair.host.sent.Count == 0 && pair.host.devolverScope == null, "Health mixed host stays native without request " + beam);
            else
            {
                int calls = healthCalls.Count; Instance = pair.host; pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                Check(healthCalls.Count == calls && pair.authority.rewards == 1 && AIActor.spawned.Count == 1,
                    "Health mixed duplicate ACK does not repeat effects " + beam);
                Ack(pair, 6, 94);
            }
        }
        private static void HealthProbability()
        {
            foreach (bool fire in new[] { false, true }) foreach (bool beam in new[] { false, true }) foreach (bool hit in new[] { false, true })
            {
                Pair pair = HealthPair(fire, beam ? 12 : 6); HealthDirect(pair, fire);
                UnityEngine.Random.samples.Enqueue(hit ? 0.05f : 1f);
                byte[] packet;
                if (beam) { HealthBeam(pair).FrameUpdate(); packet = pair.client.sent[0]; }
                else packet = HealthShoot(pair);
                Check(packet.Length == (hit ? 52 : 32) && UnityEngine.Random.draws == 1,
                    "Health native probability selects once " + fire + "/" + beam + "/" + hit);
                HealthReceive(pair, packet, false);
                Check(healthCalls.Count == (hit ? 1 : 0) && pair.authority.ActiveEffects == (hit ? 1 : 0) && UnityEngine.Random.draws == 1,
                    "Health receiver never rerolls selected probability " + fire + "/" + beam + "/" + hit);
            }
            Pair listed = HealthPair(false, 0); UnityEngine.Random.sample = 1;
            byte[] selected = HealthShoot(listed); HealthReceive(listed, selected, false);
            Check(listed.authority.ActiveEffects == 1 && UnityEngine.Random.draws == 0,
                "Health already selected status list has no second probability gate");
        }
        private static void HealthBeamGateAndPassive()
        {
            Pair pair = HealthPair(false, 0); HealthDirect(pair, false);
            pair.projectile.PoisonApplyChance = 0;
            BraveTime.DeltaTime = 0.1f;
            BasicBeamController clientBeam = HealthBeam(pair), hostBeam = HealthBeam(pair, true);
            clientBeam.TimeToStatus = hostBeam.TimeToStatus = 0.5f;
            for (int frame = 0; frame < 5; frame++)
            {
                Instance = pair.client; pair.client.TickBeamClientBoundary(); clientBeam.FrameUpdate();
                Instance = pair.host; pair.authority.TickNativeBeamStatus(); hostBeam.FrameUpdate();
                Check(Math.Abs(pair.replica.BeamStatusAmount - pair.authority.BeamStatusAmount) < 0.00001f &&
                    pair.client.sent.Count == (frame == 4 ? 1 : 0) && pair.authority.ActiveEffects == (frame == 4 ? 1 : 0),
                    "Health beam native and replica gate agree frame " + frame);
            }
            Check(pair.client.sent[0][32] == 6 && BitConverter.ToSingle(pair.client.sent[0], 44) == 1,
                "Health beam uses controller probability and native default partial");
            for (int frame = 0; frame < 20; frame++)
            { Instance = pair.client; pair.client.TickBeamClientBoundary(); pair.authority.TickNativeBeamStatus(); }
            Check(pair.replica.BeamStatusAmount == 0 && pair.authority.BeamStatusAmount == 0, "Health stopped beam loses accumulated status");
            Instance = pair.client; clientBeam.FrameUpdate();
            Check(pair.client.sent.Count == 1, "Health recontact must accumulate again before status");
            foreach (bool fire in new[] { false, true }) foreach (bool chaos in new[] { false, true }) foreach (float damage in new[] { 0f, 12f })
            {
                Pair passive = HealthPair(fire, damage);
                GameActorEffect effect = passive.projectile.statusEffectsToApply[0]; passive.projectile.statusEffectsToApply.Clear();
                if (chaos) new ChaosBulletsItem { PoisonModifierWeight = fire ? 0 : 2, BurnModifierWeight = fire ? 2 : 0,
                    HealthModifierEffect = effect, FireModifierEffect = effect, ChanceOfStatusEffectFromBeamPerSecond = 0.25f }.Attach(GameManager.Instance.PrimaryPlayer);
                else new BulletStatusEffectItem { AppliesDamageOverTime = !fire, AppliesFire = fire,
                    HealthModifierEffect = effect, FireModifierEffect = effect, chanceFromBeamPerSecond = 0.25f }.Attach(GameManager.Instance.PrimaryPlayer);
                HealthBeam(passive).FrameUpdate();
                Check(passive.client.sent.Count == (damage == 0 ? 0 : 1), "Health passive beam retains native zero-damage callback gate " + fire + "/" + chaos + "/" + damage);
                if (damage == 0) continue;
                byte[] packet = passive.client.sent[0]; HealthReceive(passive, packet, true);
                Check(packet[32] == (fire ? 7 : 6) && passive.authority.ActiveEffects == 1 && passive.replica.ActiveEffects == 0,
                    "Health native passive beam selection captured " + fire + "/" + chaos);
            }
        }
        private static void HealthLethalAndDelayed()
        {
            foreach (bool fire in new[] { false, true }) foreach (bool beam in new[] { false, true }) foreach (bool local in new[] { false, true })
            {
                Pair pair = HealthPair(fire, beam ? 300 : 150); HealthDirect(pair, fire);
                Instance = local ? pair.host : pair.client;
                if (beam) HealthBeam(pair, local).FrameUpdate();
                else pair.projectile.OnRigidbodyCollision(local ? pair.authority.specRigidbody : pair.replica.specRigidbody);
                if (!local) HealthReceive(pair, pair.client.sent[0], true);
                Check(pair.authority.healthHaver.IsDead && healthCalls.Count == (beam ? 1 : 0) && pair.authority.ActiveEffects == (beam ? 1 : 0),
                    "Health direct lethal ordinary skips but beam calls native effect " + fire + "/" + beam + "/" + local);
                Check(pair.replica.ActiveEffects == 0 && pair.replica.healthHaver.calls.Count == 0,
                    "Health lethal replica never applies effects or death " + fire + "/" + beam + "/" + local);
            }
            Pair delayed = HealthPair(false, 150); delayed.projectile.DelayedDamageToExploders = true;
            delayed.replica.gameObject.AddComponent<ExplodeOnDeath>();
            byte[] first = HealthShoot(delayed); HealthReceive(delayed, first, true);
            Check(first.Length == 52 && BitConverter.ToSingle(first, 16) == 0 && delayed.authority.ActiveEffects == 1 &&
                delayed.authority.healthHaver.calls.Count == 0 && delayed.replica.specRigidbody.delayed.Count == 1,
                "Health native delayed hit applies effect before any direct damage");
            delayed.authority.TickNativeEffects();
            Check(delayed.host.GetRunStats(1).damageDealt == 1.5, "Health delayed interval native DOT retains owner");
            Instance = delayed.client; delayed.replica.specRigidbody.ResumeDelayed();
            byte[] damage = delayed.client.sent[1]; HealthReceive(delayed, damage, false);
            Check(damage.Length == 32 && healthCalls.Count == 1 && delayed.authority.healthHaver.IsDead &&
                delayed.host.GetRunStats(1).damageDealt == 100 && delayed.host.GetRunStats(1).kills == 1,
                "Health native delayed damage has separate request without duplicate effect");
            byte[] ack = delayed.host.acks[delayed.host.acks.Count - 1];
            Check(BitConverter.ToSingle(ack, 12) == 98.5f && BitConverter.ToSingle(ack, 16) == 0,
                "Health delayed ACK excludes prior DOT damage");
        }
        private static void HealthWire()
        {
            Check(new Version(PluginVersion).Minor == WireProtocol.CompatibilityRevision && WireProtocol.Revision == 255,
                "Health protocol compatibility matches plugin and wire255");
            Pair pair = HealthPair(false, 0); byte[] valid = HealthShoot(pair);
            foreach (byte kind in new byte[] { 4, 5, 6, 7 })
            {
                byte[] packet = (byte[])valid.Clone(); packet[32] = kind;
                FreezeEffectSource source = new FreezeEffectSource { pickup = 722, kind = 5, projectileKind = 1, module = 2, variant = 3, component = 4 };
                ProjectileWire.WriteUInt16(packet, 33, source.pickup); packet[35] = source.kind; packet[36] = source.projectileKind;
                packet[37] = source.module; packet[38] = source.variant; packet[39] = source.component;
                ProjectileWire.WriteSingle(packet, 44, 0.125f);
                FreezeHitAction decoded = ReadFreezeHitActions(packet)[0];
                Check(IsCompletePacket(packet) && decoded.kind == kind && decoded.amount == 0 && decoded.partial == 0.125f &&
                    SourceKey(decoded.source) == SourceKey(source), "Health actual wire decodes full source partial and zero amount kind " + kind);
                foreach (int offset in new[] { 40, 44 }) foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] bad = (byte[])packet.Clone(); ProjectileWire.WriteSingle(bad, offset, value);
                    Check(!IsCompletePacket(bad), "Health wire rejects nonfinite " + kind + "/" + offset + "/" + value);
                }
                byte[] amount = (byte[])packet.Clone(); ProjectileWire.WriteSingle(amount, 40, 1);
                Check(!IsCompletePacket(amount), "Health wire forbids nonzero amount kind " + kind);
                byte[] explosion = (byte[])packet.Clone(); explosion[6] = 4;
                Check(!IsCompletePacket(explosion), "Health actions do not broaden explosion kind1 contract " + kind);
            }
            foreach (int length in new[] { 32, 51, 53, 71, 1172 }) Check(!IsCompletePacket(Shape(length, 0x2C)), "Health action shape rejects length " + length);
            foreach (int offset in new[] { 32, 35, 48, 49, 50, 51 })
            {
                byte[] bad = (byte[])valid.Clone(); bad[offset] = 8;
                Check(!IsCompletePacket(bad), "Health wire rejects kind source or reserved byte " + offset);
            }
            ProjectileWire.WriteSingle(valid, 44, 0.125f); HealthReceive(pair, valid, true);
            Check(healthCalls.Count == 1 && healthCalls[0].partial == 0.125f && pair.authority.ActiveEffects == 1,
                "Health receiver passes decoded actual partial to native ApplyEffect");
        }
        private static void HealthAfterInterruption()
        {
            foreach (bool local in new[] { false, true }) foreach (bool deferred in new[] { false, true })
            {
                if (local && deferred) continue;
                Pair pair = HealthPair(false, 12);
                pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 15;
                pair.replica.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.replica);
                pair.authority.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.authority);
                pair.authority.behaviorSpeculator.Running(new ExplodeInRadius(pair.authority));
                pair.projectile.AppliesStun = true; pair.projectile.StunApplyChance = 1; pair.projectile.AppliedStunDuration = 3;
                pair.projectile.statusEffectsToApply.Add(HealthTemplate(true));
                if (local) { Instance = pair.host; pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody); }
                else
                {
                    byte[] packet = HealthShoot(pair);
                    Check(HealthKinds(packet) == "3,4,5", "Health status list follows real Stun call in packet");
                    HealthReceive(pair, packet, deferred);
                }
                Check(string.Join(",", pair.authority.nativeEvents.ToArray()) == "stun,apply:poison,apply:fire" &&
                    pair.authority.healthHaver.IsDead && pair.authority.ActiveEffects == 2,
                    "Health cached direct-hit survival keeps status calls after native self-immolation " + local + "/" + deferred);
                Check(pair.host.GetRunStats(local ? 0 : 1).damageDealt == 15 && pair.host.GetRunStats(local ? 0 : 1).kills == 1 &&
                    pair.host.RoomLedgerFor("fixture-room").damage == 15 && pair.host.worldUnknownDamage == 0,
                    "Health mixed self-immolation credits actual damage15 kill1 " + local + "/" + deferred);
                if (!local) Ack(pair, 12, 3);
            }
        }
        private static void HealthSharedFireAndEligibility()
        {
            Pair pair = HealthPair(true, 0); HealthDirect(pair, true);
            GameActorFireEffect template = (GameActorFireEffect)pair.projectile.fireEffect;
            AIActor replicaSecond = AIActor.Create(High, 100, false), authoritySecond = AIActor.Create(High, 100, true);
            pair.client.enemyStates.Add(1, new EnemyState { actor = replicaSecond });
            pair.host.enemyStates.Add(1, new EnemyState { actor = authoritySecond });
            BasicBeamController beam = HealthBeam(pair); beam.targets.Add(replicaSecond.specRigidbody); beam.FrameUpdate();
            Check(pair.client.sent.Count == 2 && BitConverter.ToUInt16(pair.client.sent[0], 8) == 0 &&
                BitConverter.ToUInt16(pair.client.sent[1], 8) == 1 && pair.replica.ActiveEffects == 0 && replicaSecond.ActiveEffects == 0,
                "Health multi-target beam retains traversal order without local effects");
            foreach (byte[] packet in pair.client.sent) HealthReceive(pair, packet, true);
            Check(ReferenceEquals(pair.authority.ActiveEffect, template) && ReferenceEquals(authoritySecond.ActiveEffect, template) &&
                !ReferenceEquals(pair.authority.ActiveData, authoritySecond.ActiveData), "Fire targets share effect reference with distinct native runtimes");
            BraveTime.DeltaTime = 0.1f; pair.authority.TickNativeEffects(); authoritySecond.TickNativeEffects();
            float timer = (float)AccessTools.Field(typeof(GameActorFireEffect), "m_particleTimer").GetValue(template);
            Check(Math.Abs(timer - 1f) < 0.00001f && Math.Abs(pair.host.GetRunStats(1).damageDealt - 0.8f) < 0.00001f,
                "Fire native private timer and base damage advance on shared reference");
            foreach (bool fire in new[] { false, true }) foreach (string gate in new[] { "immune", "resist", "enemy-filter" })
            {
                Pair blocked = HealthPair(fire, 0);
                GameActorHealthEffect effect = (GameActorHealthEffect)blocked.projectile.statusEffectsToApply[0];
                if (gate == "immune") blocked.authority.ImmuneToAllEffects = true;
                if (gate == "resist") blocked.authority.EffectResistances = new[] { new ActorEffectResistance {
                    resistType = fire ? EffectResistanceType.Fire : EffectResistanceType.Poison, resistAmount = 1 } };
                if (gate == "enemy-filter") effect.AffectsEnemies = false;
                HealthReceive(blocked, HealthShoot(blocked), false);
                blocked.authority.TickNativeEffects();
                Check(healthCalls.Count == 1 && blocked.authority.ActiveEffects == 0 && blocked.host.healthEffectOwners.Count == 0 &&
                    blocked.authority.healthHaver.calls.Count == 0, "Health native eligibility rejects installation and owner " + fire + "/" + gate);
            }
        }
        public static int RunHealthFireTests(string control)
        {
            Harmony harmony = new Harmony("etgm.health.native.offline");
            EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
            installer.InstallCombatHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveHealthEffect"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "Transmogrify"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeTransform"));
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveStun"));
            if (control == "missing-capture" || control == "early-send")
            {
                Case("Health capture poison", delegate { HealthMinimum(false, false, 6); });
                Case("Health capture fire", delegate { HealthMinimum(true, false, 6); });
                Console.WriteLine("HEALTHFIRE checks=" + checks + " failures=" + failures);
                return failures == 0 ? 0 : 1;
            }
            if (control == "missing-deferred")
            {
                Case("Health deferred poison", delegate { HealthLifecycle(false); });
                Case("Health deferred fire", delegate { HealthLifecycle(true); });
                Console.WriteLine("HEALTHFIRE checks=" + checks + " failures=" + failures);
                return failures == 0 ? 0 : 1;
            }
            foreach (bool fire in new[] { false, true }) foreach (bool host in new[] { false, true }) foreach (float damage in new[] { 6f, 0f })
            {
                bool currentHost = host, currentFire = fire; float currentDamage = damage;
                Case("native tick " + fire + "/" + host + "/" + damage, delegate { HealthMinimum(currentFire, currentHost, currentDamage); });
            }
            Case("Health Refresh and expiry", delegate { HealthLifecycle(false); });
            Case("Fire Refresh and expiry", delegate { HealthLifecycle(true); });
            Case("environment DOT isolation", HealthUnknown);
            Case("native removal exception and destroy", HealthRemovalAndException);
            foreach (bool beam in new[] { false, true }) foreach (bool local in new[] { false, true })
            {
                bool currentBeam = beam, currentLocal = local;
                Case("Health mixed " + beam + "/" + local, delegate { HealthMixed(currentBeam, currentLocal); });
            }
            Case("Health native probabilities", HealthProbability);
            Case("Health beam gate and passives", HealthBeamGateAndPassive);
            Case("Health lethal and delayed", HealthLethalAndDelayed);
            Case("Health wire", HealthWire);
            Case("Health interrupted status list", HealthAfterInterruption);
            Case("Health shared Fire and eligibility", HealthSharedFireAndEligibility);
            Console.WriteLine("HEALTHFIRE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class HealthFireEntry
{
    public static int Main(string[] arguments)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunHealthFireTests(arguments.Length > 1 ? arguments[1] : "none"); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
