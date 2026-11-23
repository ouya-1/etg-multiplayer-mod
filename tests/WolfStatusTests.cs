using System;
using System.Collections.Generic;
using UnityEngine;

public partial class GameActor
{
    public bool ImmuneToAllEffects;
    public float GetResistanceForEffectType(EffectResistanceType type) { return 0f; }
    public RuntimeGameActorEffectData RuntimeAt(int index) { return m_activeEffectData[index]; }
    public int ActiveCount { get { return m_activeEffects.Count; } }
    public void TruncateEffectData() { m_activeEffectData.Clear(); }
}
public sealed partial class AIActor { public void ClearOverrideOutlineColor() { } }
public sealed partial class HealthHaver
{
    public bool IsAlive { get { return !IsDead; } }
    public static implicit operator bool(HealthHaver value) { return value != null; }
}
public sealed partial class SpeculativeRigidbody
{
    public static implicit operator bool(SpeculativeRigidbody value) { return value != null; }
}
public sealed class PlayerController : GameActor { }
public enum EffectResistanceType { None, Poison, Fire, Freeze, Charm }
public partial class GameActorEffect
{
    public enum EffectStackingMode { Stack, Refresh, Ignore, DarkSoulsAccumulate }
    public EffectStackingMode stackMode = EffectStackingMode.Refresh;
    public bool AffectsPlayers, AffectsEnemies = true, AppliesTint, AppliesOutlineTint;
    public float duration = 5f, maxStackedDuration;
    public EffectResistanceType resistanceType;
    public int applied, removed;
    public void ApplyTint(GameActor actor) { }
    public void OnEffectApplied(GameActor actor, RuntimeGameActorEffectData data, float partial) { applied++; }
    public void OnEffectRemoved(GameActor actor, RuntimeGameActorEffectData data) { removed++; }
    public void OnDarkSoulsAccumulate(GameActor actor, RuntimeGameActorEffectData data, float partial, Projectile source) { }
}
public sealed partial class RuntimeGameActorEffectData
{
    public GameActor actor;
    public float elapsed;
}
public sealed class GameActorCharmEffect : GameActorEffect { }
public class AttackBehaviorBase { }
public sealed class WolfCompanionAttackBehavior : AttackBehaviorBase { public AIActorDebuffEffect EnemyDebuff; }
public sealed partial class BehaviorSpeculator
{
    public readonly List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>();
}
public static partial class PickupObjectDatabase
{
    public static readonly Dictionary<int, object> Entries = new Dictionary<int, object>();
    public static object GetById(int id)
    {
        object value;
        return Entries.TryGetValue(id, out value) ? value : null;
    }
}
public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> Entries = new Dictionary<string, AIActor>();
    public static AIActor GetOrLoadByGuid(string guid)
    {
        AIActor value;
        return Entries.TryGetValue(guid, out value) ? value : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static AIActorDebuffEffect wolfEffect;
        private static byte Sample(AIActor actor)
        {
            byte flags;
            Color tint;
            ReadEnemyStatus(actor, out flags, out tint);
            return flags;
        }
        private static byte[] SendWolf(EtgMultiplayerPlugin host)
        {
            host.sent.Clear();
            host.TickEnemyStatus(1f);
            Check(host.sent.Count == 1, "host-sends-one-status-batch");
            return host.sent.Count == 0 ? Record(0, 0, 0) : host.sent[0];
        }
        private static tk2dBaseSprite Icon(EtgMultiplayerPlugin client, int id)
        {
            EnemyStatusVfx entry;
            return client.enemyStatusVfxByEntity.TryGetValue(id, out entry) ? entry.debuffVfx : null;
        }
        private static bool SamePosition(tk2dBaseSprite first, tk2dBaseSprite second)
        {
            return first != null && second != null && Close(first.transform.position.x, second.transform.position.x)
                && Close(first.transform.position.y, second.transform.position.y);
        }
        private static void SamplingCases()
        {
            AIActor actor = new AIActor();
            Check((Sample(actor) & 128) == 0, "empty-native-list-no-icon");
            GameActorEffect other = new GameActorEffect { effectIdentifier = "effect", OverheadVFX = wolfEffect.OverheadVFX };
            actor.ApplyEffect(other);
            actor.RuntimeAt(0).elapsed = 2f;
            actor.ApplyEffect(wolfEffect);
            Check(actor.ActiveCount == 1 && ReferenceEquals(actor.GetEffect("effect"), other)
                && actor.RuntimeAt(0).elapsed == 0f, "native-same-id-refresh-keeps-first-other-type");
            Check((Sample(actor) & 128) == 0, "same-id-other-type-with-same-resource-does-not-sample-wolf");
            actor.RemoveEffect("effect");
            Check(actor.ActiveCount == 0 && other.removed == 1, "native-removal-clears-effect-runtime");
            AIActorDebuffEffect clone = new AIActorDebuffEffect { effectIdentifier = "effect", OverheadVFX = wolfEffect.OverheadVFX };
            actor.ApplyEffect(clone);
            tk2dBaseSprite nativeIcon = actor.RuntimeAt(0).instanceOverheadVFX;
            Check((Sample(actor) & 128) != 0, "distinct-debuff-object-same-resource-is-accepted");
            actor.IsGone = true;
            actor.NativeOverheadTick();
            Check(!nativeIcon.renderer.enabled && (Sample(actor) & 128) != 0, "native-gone-hides-without-clearing-existence");
            actor.RemoveEffect("effect");
            Check(nativeIcon == null && (Sample(actor) & 128) == 0, "native-removal-clears-runtime-object-and-sample");
            actor = new AIActor();
            actor.ApplyEffect(new AIActorDebuffEffect { effectIdentifier = "effect", OverheadVFX = new GameObject("VFX_Debuff_Status") });
            Check((Sample(actor) & 128) == 0, "same-named-different-resource-rejected");
            actor = new AIActor();
            actor.ApplyEffect(new GameActorEffect { effectIdentifier = "first", OverheadVFX = new GameObject("unrelated") });
            actor.ApplyEffect(wolfEffect);
            UnityEngine.Object.Destroy(actor.RuntimeAt(1).instanceOverheadVFX.gameObject);
            Check(actor.RuntimeAt(0).instanceOverheadVFX != null && (Sample(actor) & 128) == 0,
                "runtime-must-match-debuff-list-index");
            Check(!ReferenceEquals(actor.RuntimeAt(1).instanceOverheadVFX, null), "destroyed-runtime-retains-clr-reference");
            actor = new AIActor();
            actor.ApplyEffect(wolfEffect);
            actor.RuntimeAt(0).instanceOverheadVFX = null;
            Check((Sample(actor) & 128) == 0, "effect-without-runtime-icon-is-not-visible");
            actor = new AIActor();
            actor.ApplyEffect(wolfEffect);
            actor.TruncateEffectData();
            Check((Sample(actor) & 128) == 0, "shorter-effect-data-skips-without-throwing");
            actor = new AIActor();
            actor.ApplyEffect(wolfEffect);
            WolfStatusDataField.SetValue(actor, null);
            Check((Sample(actor) & 128) == 0, "null-effect-data-skips-without-throwing");
        }
        private static void MissingWolfAssetCases()
        {
            object savedItem = PickupObjectDatabase.Entries[492];
            AIActorDebuffEffect savedCache = wolfDebuffVisualEffect;
            try
            {
                wolfDebuffVisualEffect = null;
                PickupObjectDatabase.Entries.Remove(492);
                Check(WolfDebuffVisualEffect() == null, "missing-492-returns-null-without-nre");
                AIActor source = new AIActor();
                source.ApplyEffect(wolfEffect);
                Check((Sample(source) & 128) == 0, "missing-492-read-status-skips-without-nre");
                AIActor replica = new AIActor();
                EtgMultiplayerPlugin client = Client(0, replica);
                client.SyncEnemyStatusVfx(0, replica, StatusWolfDebuffBit);
                Check(Icon(client, 0) == null, "missing-492-sync-vfx-skips-without-nre");
                PickupObjectDatabase.Entries[492] = savedItem;
                Check(ReferenceEquals(WolfDebuffVisualEffect(), wolfEffect), "null-cache-retries-once-492-available");
                client.SyncEnemyStatusVfx(0, replica, StatusWolfDebuffBit);
                Check(Icon(client, 0) != null, "retry-sync-vfx-creates-icon-once-available");
                client.ResetEnemyStatusState();
            }
            finally
            {
                PickupObjectDatabase.Entries[492] = savedItem;
                wolfDebuffVisualEffect = savedCache;
            }
        }
        private static void PlacementCases()
        {
            foreach (bool boss in new[] { false, true })
            {
                AIActor source = new AIActor(), replica = new AIActor();
                source.healthHaver.IsBoss = replica.healthHaver.IsBoss = boss;
                source.transform.position = replica.transform.position = new Vector3(5.017f, 7.031f, 4f);
                source.specRigidbody.HitboxPixelCollider.UnitTopRight = replica.specRigidbody.HitboxPixelCollider.UnitTopRight = new Vector2(11.07f, 13.095f);
                source.IsGone = replica.IsGone = true;
                source.ApplyEffect(wolfEffect);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
                host.enemyStates[0] = new EnemyState { actor = source };
                EtgMultiplayerPlugin client = Client(0, replica);
                int appliedBefore = wolfEffect.applied;
                Deliver(client, SendWolf(host));
                tk2dBaseSprite icon = Icon(client, 0), native = source.RuntimeAt(0).instanceOverheadVFX;
                Check(SamePosition(icon, native), "native-initial-position-boss=" + boss);
                Check(icon != null && !icon.renderer.enabled && icon.HeightOffGround == 0.5f
                    && icon.transform.parent == replica.transform && replica.sprite.attachedRenderers == 1, "native-attachment-and-gone-boss=" + boss);
                Check(wolfEffect.applied == appliedBefore && replica.ActiveCount == 0, "client-does-not-apply-gameplay-boss=" + boss);
                source.specRigidbody.HitboxPixelCollider.UnitTopRight = replica.specRigidbody.HitboxPixelCollider.UnitTopRight = new Vector2(-4.09f, 3.041f);
                source.IsGone = replica.IsGone = false;
                source.NativeOverheadTick(); client.TickEnemyStatus(0f);
                Check(SamePosition(icon, native) && icon != null && icon.renderer.enabled, "native-follow-and-unhide-boss=" + boss);
                source.specRigidbody.HitboxPixelCollider = replica.specRigidbody.HitboxPixelCollider = null;
                source.NativeOverheadTick(); client.TickEnemyStatus(0f);
                Check(SamePosition(icon, native), "native-missing-hitbox-transform-fallback-boss=" + boss);
                source.specRigidbody = replica.specRigidbody = null;
                source.transform.position = replica.transform.position = new Vector3(-3.019f, -8.013f, 0f);
                source.NativeOverheadTick(); client.TickEnemyStatus(0f);
                Check(SamePosition(icon, native), "native-missing-body-transform-fallback-boss=" + boss);
                client.ResetEnemyStatusState();
            }
        }
        private static void PacketCases()
        {
            AIActor source = new AIActor(), replica = new AIActor();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            host.enemyStates[0] = new EnemyState { actor = source };
            EtgMultiplayerPlugin client = Client(0, replica);
            source.ApplyEffect(wolfEffect);
            byte[] first = SendWolf(host);
            Check(first.Length == 24 && first[10] == 128 && ValidEnemyStatusPacket(first), "actual-status-shape-and-wolf-bit");
            Deliver(client, first);
            tk2dBaseSprite icon = Icon(client, 0);
            Check(icon != null, "actual-receiver-creates-wolf-icon");
            int spawned = UnityEngine.Object.spawnedObjects.Count;
            Deliver(client, first);
            Deliver(client, SendWolf(host));
            Check(ReferenceEquals(icon, Icon(client, 0)) && UnityEngine.Object.spawnedObjects.Count == spawned,
                "duplicate-and-periodic-refresh-reuse-icon");
            source.RemoveEffect("effect");
            byte[] clear = SendWolf(host); Deliver(client, clear);
            Check(clear[10] == 0 && icon == null && Icon(client, 0) == null, "live-native-remove-sends-clear");
            Deliver(client, first);
            Check(Icon(client, 0) == null, "stale-active-after-clear-does-not-resurrect");
            source.ApplyEffect(wolfEffect);
            byte[] active = SendWolf(host); Deliver(client, active);
            icon = Icon(client, 0); Deliver(client, clear);
            Check(icon != null && ReferenceEquals(icon, Icon(client, 0)), "stale-clear-does-not-remove-new-icon");

            EtgMultiplayerPlugin late = Client(0, null);
            Deliver(late, active);
            Check(late.enemyStatusPending.ContainsKey(0) && Icon(late, 0) == null, "undefined-entity-defers-real-packet");
            AIActor lateActor = new AIActor(); late.enemyStates[0] = new EnemyState { actor = lateActor };
            late.ApplyPendingEnemyStatus(0, lateActor);
            Check(Icon(late, 0) != null && late.enemyStatusPending.Count == 0, "spawn-consumes-pending-icon");
            EtgMultiplayerPlugin clearedLate = Client(0, null);
            Deliver(clearedLate, active);
            source.RemoveEffect("effect"); clear = SendWolf(host); Deliver(clearedLate, clear); Deliver(clearedLate, active);
            lateActor = new AIActor(); clearedLate.enemyStates[0] = new EnemyState { actor = lateActor };
            clearedLate.ApplyPendingEnemyStatus(0, lateActor);
            Check(Icon(clearedLate, 0) == null, "pending-newer-clear-wins-over-stale-active");
            EtgMultiplayerPlugin expired = Client(0, null);
            Deliver(expired, active); Time.unscaledTime += 7f;
            lateActor = new AIActor(); expired.enemyStates[0] = new EnemyState { actor = lateActor };
            expired.ApplyPendingEnemyStatus(0, lateActor);
            Check(Icon(expired, 0) == null && expired.enemyStatusPending.Count == 0, "expired-pending-does-not-create-icon");
            client.ResetEnemyStatusState(); late.ResetEnemyStatusState();
        }
        private static void CoexistenceAndTerminalCases()
        {
            AIActor source = new AIActor(), replica = new AIActor();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            host.enemyStates[0] = new EnemyState { actor = source };
            EtgMultiplayerPlugin client = Client(0, replica);
            GameActorEffect poison = new GameActorEffect { effectIdentifier = "poison", OverheadVFX = new GameObject("VFX_Poison_Status") };
            GameActorFireEffect red = new GameActorFireEffect { effectIdentifier = "fire" };
            GameActorFireEffect green = new GameActorFireEffect { effectIdentifier = "green_fire", IsGreenFire = true };
            Gun greenGun = new Gun(); greenGun.DefaultModule.projectiles.Add(new Projectile { fireEffect = green });
            PickupObjectDatabase.Entries[722] = greenGun;
            client.goopDefinitions.Add(new GoopDefinition { HealthModifierEffect = poison, fireEffect = red });
            source.ApplyEffect(wolfEffect); source.ApplyEffect(green);
            source.RegisterOverrideColor(new Color(0f, 1f, 0f, 1f), "poison");
            source.RegisterOverrideColor(new Color(1f, 0f, 0f, 1f), "fire");
            source.behaviorSpeculator.SetObservedVfx(new tk2dSpriteAnimator(new GameObject("VFX_Stun")));
            byte[] packet = SendWolf(host); Deliver(client, packet);
            Check(packet[10] == (128 | 64 | 32 | 4 | 2), "wolf-poison-red-green-stun-independent-bits");
            EnemyStatusVfx entry;
            client.enemyStatusVfxByEntity.TryGetValue(0, out entry);
            tk2dBaseSprite icon = Icon(client, 0);
            Check(icon != null && entry != null && entry.stunVfx != null && entry.redFire && entry.greenFire
                && entry.identifiers.Contains("poison") && entry.identifiers.Contains("fire"), "coexisting-icons-and-fire-registration");
            source.RemoveEffect("effect"); Deliver(client, SendWolf(host));
            Check(icon == null && entry != null && entry.stunVfx != null && entry.redFire && entry.greenFire
                && entry.objects.Exists(value => value != null && value.name == "VFX_Poison_Status"), "wolf-clear-preserves-other-statuses");
            source.ApplyEffect(wolfEffect); Deliver(client, SendWolf(host)); icon = Icon(client, 0);
            source.healthHaver.IsDead = true;
            source.RemoveEffect("effect");
            Check(source.GetEffect("effect") != null, "native-default-remove-skips-dead-actor");
            source.NativeOverheadTick();
            Check(source.RuntimeAt(source.ActiveCount - 1).instanceOverheadVFX == null
                && !ReferenceEquals(source.RuntimeAt(source.ActiveCount - 1).instanceOverheadVFX, null), "native-dead-overhead-destroy-retains-runtime-reference");
            host.sent.Clear(); host.TickEnemyStatus(1f);
            Check(host.sent.Count == 0, "dead-host-tick-does-not-send-fabricated-zero");
            client.HandleEnemyRemove(Removal(0, 0));
            Check(icon == null && !client.enemyStatusVfxByEntity.ContainsKey(0) && !client.enemyStates.ContainsKey(0)
                && client.modeledGraces.ContainsKey(0), "actual-terminal-drop-before-corpse-grace");
            Check(entry != null && entry.stunVfx == null && entry.objects.TrueForAll(value => value == null), "actual-terminal-drops-coexisting-objects");
            source.healthHaver.IsDead = false; source.RemoveEffect("effect"); source.ApplyEffect(wolfEffect);
            EtgMultiplayerPlugin reset = Client(0, new AIActor()); Deliver(reset, SendWolf(host)); icon = Icon(reset, 0);
            reset.ResetEnemyStatusState();
            Check(icon == null && reset.enemyStatusVfxByEntity.Count == 0 && reset.enemyStatusSequenceSeen.Count == 0,
                "actual-floor-reset-drops-icon-and-state");
        }
        public static int RunWolfStatusTests()
        {
            string guid = "ededff1deaf3430eaf8321d0c6b2bd80";
            wolfEffect = new AIActorDebuffEffect {
                effectIdentifier = "effect", OverheadVFX = new GameObject("VFX_Debuff_Status")
            };
            AIActor wolf = new AIActor();
            wolf.behaviorSpeculator.AttackBehaviors.Add(new WolfCompanionAttackBehavior { EnemyDebuff = wolfEffect });
            EnemyDatabase.Entries[guid] = wolf;
            PickupObjectDatabase.Entries[492] = new CompanionItem { CompanionGuid = guid };
            Time.unscaledTime = 10f;
            Check(ReferenceEquals(WolfDebuffVisualEffect(), wolfEffect), "actual-492-guid-enemydb-attack-list-resolver");
            SamplingCases(); MissingWolfAssetCases(); PlacementCases(); PacketCases(); CoexistenceAndTerminalCases();
            Console.WriteLine("WOLF_STATUS checks=" + checks + " failures=" + failures + " nativeEngine=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class WolfStatusRunner
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunWolfStatusTests(); }
}
