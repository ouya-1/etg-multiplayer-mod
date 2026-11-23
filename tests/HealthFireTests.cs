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
            UnityEngine.Random.samples.Clear(); healthCalls.Clear(); DeadlyDeadlyGoopManager.onIgnite = null;
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 100;
            pair.projectile.baseData.damage = damage;
            pair.projectile.statusEffectsToApply.Add(HealthTemplate(fire));
            BraveTime.DeltaTime = 0.5f; DeadlyDeadlyGoopManager.ignitions = 0;
            return pair;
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
                ReferenceEquals(original, pair.authority.ActiveEffect) && runtime.elapsed == 0 && pair.host.healthEffectOwners[runtime] == 1,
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
        public static int RunHealthFireTests()
        {
            Harmony harmony = new Harmony("etgm.health.native.offline");
            EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
            installer.InstallCombatHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveHealthEffect"));
            foreach (bool fire in new[] { false, true }) foreach (bool host in new[] { false, true }) foreach (float damage in new[] { 6f, 0f })
            {
                bool currentHost = host, currentFire = fire; float currentDamage = damage;
                Case("native tick " + fire + "/" + host + "/" + damage, delegate { HealthMinimum(currentFire, currentHost, currentDamage); });
            }
            Case("Health Refresh and expiry", delegate { HealthLifecycle(false); });
            Case("Fire Refresh and expiry", delegate { HealthLifecycle(true); });
            Case("environment DOT isolation", HealthUnknown);
            Case("native removal exception and destroy", HealthRemovalAndException);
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
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunHealthFireTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
