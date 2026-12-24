using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo OrbitalSynergyUpgradeActiveField =
            AccessTools.Field(typeof(PlayerOrbitalItem), "m_synergyUpgradeActive");

        private static readonly FieldInfo OrbitalFollowerOwnerField =
            AccessTools.Field(typeof(PlayerOrbitalFollower), "m_owner");

        private static readonly FieldInfo OrbitalLastExplosionTimeField =
            AccessTools.Field(typeof(PlayerOrbital), "m_lastExplosionTime");

        private static readonly FieldInfo OrbitalDamageOnShotCooldownField =
            AccessTools.Field(typeof(PlayerOrbital), "m_damageOnShotCooldown");

        private static readonly FieldInfo TempOrbitalPlayerField =
            AccessTools.Field(typeof(MultiTemporaryOrbitalLayer), "m_player");

        private static readonly FieldInfo ComplexProjPlayerField =
            AccessTools.Field(typeof(ComplexProjectileModifier), "m_player");

        private static readonly FieldInfo BehaviorBaseAiActorField =
            AccessTools.Field(typeof(BehaviorBase), "m_aiActor");

        private static readonly FieldInfo HungryProjectileField =
            AccessTools.Field(typeof(HungryProjectileModifier), "m_projectile");

        private static readonly FieldInfo HungrySatedField =
            AccessTools.Field(typeof(HungryProjectileModifier), "m_sated");

        private static readonly FieldInfo AuraOnReloadGunField =
            AccessTools.Field(typeof(AuraOnReloadModifier), "m_gun");

        private static readonly FieldInfo AuraOnReloadIndicatorField =
            AccessTools.Field(typeof(AuraOnReloadModifier), "m_radialIndicator");

        private static readonly FieldInfo SackKnightControllerField =
            AccessTools.Field(typeof(SackKnightAttackBehavior), "m_knight");

        private static readonly FieldInfo HammerOwnerField =
            AccessTools.Field(typeof(HammerOfDawnController), "m_owner");

        private static readonly FieldInfo HammerProjectileField =
            AccessTools.Field(typeof(HammerOfDawnController), "m_projectile");

        private static readonly FieldInfo HammerInputScaleField =
            AccessTools.Field(typeof(HammerOfDawnController), "InputScale");

        private static readonly FieldInfo HammerHasDisposedField =
            AccessTools.Field(typeof(HammerOfDawnController), "m_hasDisposed");

        private static GameActorFireEffect cachedCompanionIgniteFireEffect;

        private static GameActorHealthEffect cachedSackKnightPoisonEffect;

        private static GoopDefinition cachedHammerFireGoop;

        private const byte RatPackEatBulletTrapAction = 0xD7;

        private const byte PlayerOrbitalExplosionTrapAction = 0xD3;

        private const byte OrbitalDestroyBulletTrapAction = 0xD2;

        private const byte CompanionRadialIgniteTrapAction = 0xD1;

        private const byte HungryEatBulletTrapAction = 0xD0;

        private const byte AuraOnReloadIgniteTrapAction = 0xCF;

        private const byte AuraOnReloadIgniteSynergyTrapAction = 0xCE;

        private const byte SackKnightPoisonTrapAction = 0xCD;

        private const byte HammerOfDawnFireGoopTrapAction = 0xCC;

        private sealed class OrbitalsCompanionsDotState
        {
            public int clientReloadAuraFloor = int.MinValue;
            public readonly Dictionary<int, float> clientReloadAuraPendingDamage = new Dictionary<int, float>();
            public readonly Dictionary<int, float> clientReloadAuraLastFlushAt = new Dictionary<int, float>();
            public float clientReloadAuraIgniteLastSentAt = -999f;
            public int clientHammerAuraFloor = int.MinValue;
            public readonly Dictionary<int, float> clientHammerPendingDamage = new Dictionary<int, float>();
            public readonly Dictionary<int, float> clientHammerLastFlushAt = new Dictionary<int, float>();
            public float clientHammerGoopLastSentAt = -999f;
        }

        private readonly OrbitalsCompanionsDotState orbitalsCompanionsDotState = new OrbitalsCompanionsDotState();

        private static void ClientRatPackEatBulletPrefix(RatPackItem __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            uint projId = 0U;
            plugin.projectilesState.remoteProjectileIds.TryGetValue(__0, out projId);
            if (!MasteryHiddenFloorRules.ShouldSendClientRatPackEatBulletRequest(
                plugin.IsClient, plugin.sessionStarted, __0.Owner is AIActor, projId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                (int)projId, __0.transform.position.XY(), RatPackEatBulletTrapAction);
        }

        private static bool ApplyRatPackEatBulletTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRatPackEatBulletTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RatPackEatBulletTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.projectilesState.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && ((Vector2)remote.netPos - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 64f)
            {
                state.projectile.DieInAir();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void OrbitalFollowerMicroBlankPostfix(PlayerOrbitalFollower __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = OrbitalFollowerOwnerField != null
                ? OrbitalFollowerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && !plugin.localDowned && !owner.IsGhost
                && (owner.healthHaver == null || !owner.healthHaver.IsDead);
            if (!MasteryHiddenFloorRules.ShouldEmitOrbitalFollowerMicroBlank(
                plugin.sessionStarted,
                plugin.replayingBlank,
                isLocal,
                __instance.specRigidbody != null,
                __instance.BlankRadius))
            {
                return;
            }
            plugin.EmitLocalBlank(
                __instance.specRigidbody.UnitCenter,
                __instance.BlankRadius,
                0.25f,
                false,
                false,
                false,
                "OwlMicroBlank");
        }

        private static int ResolveOrbitalTriggerExplosionItemId(PlayerOrbital orbital, PlayerController owner)
        {
            if (orbital == null) return 0;
            if (orbital.SourceItem != null) return orbital.SourceItem.PickupObjectId;
            int candidate = 0;
            if (owner != null && owner.passiveItems != null)
            {
                for (int i = 0; i < owner.passiveItems.Count; i++)
                {
                    PlayerOrbitalItem item = owner.passiveItems[i] as PlayerOrbitalItem;
                    if (item == null || item.OrbitalPrefab == null || !item.OrbitalPrefab.ExplodesOnTriggerCollision) continue;
                    if (item.PickupObjectId <= 0 || (candidate != 0 && candidate != item.PickupObjectId)) return 0;
                    candidate = item.PickupObjectId;
                }
            }
            return candidate;
        }

        private static void ClientPlayerOrbitalTriggerExplosionPrefix(PlayerOrbital __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null || __instance.specRigidbody == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __instance.Owner != null && __instance.Owner == primary;
            float lastTime = OrbitalLastExplosionTimeField != null
                ? (float)OrbitalLastExplosionTimeField.GetValue(__instance) : -999f;
            int sourceItemId = ResolveOrbitalTriggerExplosionItemId(__instance, __instance.Owner);
            if (!MasteryHiddenFloorRules.ShouldSendClientPlayerOrbitalExplosionRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.ExplodesOnTriggerCollision,
                __0.aiActor != null,
                Time.time - lastTime,
                sourceItemId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                sourceItemId, __instance.specRigidbody.UnitCenter, PlayerOrbitalExplosionTrapAction);
        }

        private static bool ApplyPlayerOrbitalExplosionTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsPlayerOrbitalExplosionTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, PlayerOrbitalExplosionTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PlayerOrbitalItem item = __instance.EnvironmentPickupPrefab(id) as PlayerOrbitalItem;
            ExplosionData rawData = item != null && item.OrbitalPrefab != null ? item.OrbitalPrefab.TriggerExplosionData : null;
            if (rawData != null)
            {
                ExplosionData data = new ExplosionData();
                data.CopyFrom(rawData);
                data.damageToPlayer = 0f;
                Exploder.Explode(position, data, Vector2.zero);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientNonBlueOrbitalBulletDamagePrefix(PlayerOrbital __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0.OtherRigidbody == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __instance.Owner != null && __instance.Owner == primary;
            float cooldown = OrbitalDamageOnShotCooldownField != null
                ? (float)OrbitalDamageOnShotCooldownField.GetValue(__instance) : 1f;
            int sourceItemId = __instance.SourceItem != null ? __instance.SourceItem.PickupObjectId : 0;
            if (!MasteryHiddenFloorRules.ShouldSendClientNonBlueOrbitalBulletDamage(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                __instance.DamagesEnemiesOnShot,
                __0.OtherRigidbody.projectile != null,
                cooldown,
                __instance.DamageToEnemiesOnShot,
                sourceItemId))
            {
                return;
            }
            if (__instance.Owner.CurrentRoom != null)
            {
                plugin.QueueClientRoomReplicaDamage(
                    __instance.Owner.CurrentRoom,
                    __instance.Owner.CenterPosition,
                    100f,
                    __instance.DamageToEnemiesOnShot,
                    CoreDamageTypes.None,
                    false,
                    null);
            }
        }

        private static void ClientMultiTemporaryOrbitalCollisionPrefix(MultiTemporaryOrbitalLayer __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            PlayerController owner = TempOrbitalPlayerField != null
                ? TempOrbitalPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            AIActor actor = __0.GetComponent<AIActor>();
            if (actor != null)
            {
                if (!MasteryHiddenFloorRules.ShouldSendClientTempOrbitalEnemyDamage(
                    plugin.IsClient, plugin.sessionStarted, isLocal, true, __instance.collisionDamage))
                {
                    return;
                }
                int enemyId;
                EnemyState enemyState;
                if (actor.healthHaver != null
                    && plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemyState)
                    && enemyState.floor == plugin.myFloor)
                {
                    plugin.QueueEnemyHit(
                        enemyId,
                        enemyState,
                        __instance.collisionDamage,
                        Vector2.zero,
                        CoreDamageTypes.None,
                        DamageCategory.Normal,
                        false,
                        null,
                        false,
                        EnemyHitNativePlayerInstantEffect);
                }
                return;
            }
            Projectile proj = __0.GetComponent<Projectile>();
            if (proj != null)
            {
                uint projId = 0U;
                plugin.projectilesState.remoteProjectileIds.TryGetValue(proj, out projId);
                if (!MasteryHiddenFloorRules.ShouldSendClientTempOrbitalDestroyBulletRequest(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    isLocal,
                    !(proj.Owner is PlayerController),
                    projId))
                {
                    return;
                }
                plugin.SendCustomEnvironmentTrapRequest(
                    (int)projId, proj.transform.position.XY(), OrbitalDestroyBulletTrapAction);
            }
        }

        private static bool ApplyOrbitalDestroyBulletTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsOrbitalDestroyBulletTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, OrbitalDestroyBulletTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.projectilesState.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && ((Vector2)remote.netPos - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 64f)
            {
                state.projectile.DieInAir();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static GameActorFireEffect ResolveCompanionIgniteFireEffect()
        {
            if (cachedCompanionIgniteFireEffect != null) return cachedCompanionIgniteFireEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem item = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (item != null && item.AppliesFire && item.FireModifierEffect != null)
                    {
                        cachedCompanionIgniteFireEffect = item.FireModifierEffect;
                        return cachedCompanionIgniteFireEffect;
                    }
                }
            }
            BulletStatusEffectItem[] bullets = Resources.FindObjectsOfTypeAll<BulletStatusEffectItem>();
            for (int j = 0; j < bullets.Length; j++)
            {
                if (bullets[j] != null && bullets[j].AppliesFire && bullets[j].FireModifierEffect != null)
                {
                    cachedCompanionIgniteFireEffect = bullets[j].FireModifierEffect;
                    return cachedCompanionIgniteFireEffect;
                }
            }
            return null;
        }

        private static void ClientDoRadialIgnitePostfix(GameActorFireEffect __0, Vector3 __1, float __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !IsFinite(__1.x) || !IsFinite(__1.y)) return;
            if (__0 != null && cachedCompanionIgniteFireEffect == null) cachedCompanionIgniteFireEffect = __0;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool withinRange = primary != null
                && ((Vector2)primary.CenterPosition - __1.XY()).sqrMagnitude <= 4096f;
            if (!MasteryHiddenFloorRules.ShouldSendClientCompanionRadialIgniteRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                plugin.environmentState.replayingTrap,
                __0 != null,
                withinRange,
                __2))
            {
                return;
            }
            int encodedRadius = MasteryHiddenFloorRules.EncodeCompanionIgniteRadius(__2);
            plugin.SendCustomEnvironmentTrapRequest(
                encodedRadius, __1.XY(), CompanionRadialIgniteTrapAction);
        }

        private static bool ApplyCompanionRadialIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsCompanionRadialIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, CompanionRadialIgniteTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorFireEffect fire = ResolveCompanionIgniteFireEffect();
            if (fire != null)
            {
                float radius = MasteryHiddenFloorRules.DecodeClampedCompanionIgniteRadius(id);
                Exploder.DoRadialIgnite(fire, position.ToVector3ZUp(), radius);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ComplexProjMicroBlankPostfix(ComplexProjectileModifier __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !IsFinite(__0.x) || !IsFinite(__0.y)) return;
            PlayerController owner = ComplexProjPlayerField != null
                ? ComplexProjPlayerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary && !plugin.localDowned && !owner.IsGhost
                && (owner.healthHaver == null || !owner.healthHaver.IsDead);
            if (!MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(
                plugin.sessionStarted, plugin.replayingBlank, isLocal, true, __instance.BlankRadius))
            {
                return;
            }
            plugin.EmitLocalBlank(__0, __instance.BlankRadius, 0.25f, false, true, true, "BlankBulletsMicroBlank");
        }

        private static void EmitCompanionBehaviorMicroBlank(BehaviorBase behavior, float blankRadius, string label)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || behavior == null) return;
            AIActor aiActor = BehaviorBaseAiActorField != null
                ? BehaviorBaseAiActorField.GetValue(behavior) as AIActor : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            PlayerController owner = aiActor != null ? aiActor.CompanionOwner : null;
            bool isLocal = owner != null && owner == primary && !plugin.localDowned && !owner.IsGhost
                && (owner.healthHaver == null || !owner.healthHaver.IsDead);
            bool hasBody = aiActor != null && aiActor.specRigidbody != null;
            if (!MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(
                plugin.sessionStarted, plugin.replayingBlank, isLocal, hasBody, blankRadius))
            {
                return;
            }
            plugin.EmitLocalBlank(
                aiActor.specRigidbody.UnitCenter, blankRadius, 0.25f, false, false, false, label);
        }

        private static void SackKnightMicroBlankPostfix(SackKnightShieldBehavior __instance)
        {
            if (__instance != null) EmitCompanionBehaviorMicroBlank(__instance, __instance.BlankRadius, "JunkanMicroBlank");
        }

        private static void ShieldPlayerMicroBlankPostfix(ShieldPlayerBehavior __instance)
        {
            if (__instance != null) EmitCompanionBehaviorMicroBlank(__instance, __instance.BlankRadius, "ShieldCompanionMicroBlank");
        }

        private static void PlayerGhostBlankPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            // GhostBlankPrefix suppresses DoGhostBlank for downed network ghosts (so the 5s cooldown
            // is never armed); Harmony postfixes still execute when a prefix returns false, so we
            // must explicitly bail here to prevent infinite ghost blanks on teammates' screens.
            if (IsNetworkGhost(__instance) || __instance.IsGhost || plugin.localDowned) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = primary != null && __instance == primary;
            if (!MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(
                plugin.sessionStarted, plugin.replayingBlank, isLocal, true, 3f))
            {
                return;
            }
            plugin.EmitLocalBlank(__instance.CenterPosition, 3f, 0.25f, false, false, false, "GhostBlank");
        }

        private static void ClientHungryEatBulletPrefix(HungryProjectileModifier __instance, Projectile __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            bool sated = HungrySatedField != null && (bool)HungrySatedField.GetValue(__instance);
            Projectile ownerProj = HungryProjectileField != null
                ? HungryProjectileField.GetValue(__instance) as Projectile : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocalProj = ownerProj != null && primary != null && ownerProj.Owner == primary;
            uint projId = 0U;
            plugin.projectilesState.remoteProjectileIds.TryGetValue(__0, out projId);
            if (!MasteryHiddenFloorRules.ShouldSendClientHungryEatBulletRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                !sated,
                isLocalProj,
                __0.Owner is AIActor,
                projId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                (int)projId, __0.transform.position.XY(), HungryEatBulletTrapAction);
        }

        private static bool ApplyHungryEatBulletTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsHungryEatBulletTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, HungryEatBulletTrapAction, id))
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            NetworkProjectile state;
            if (__instance.projectilesState.hostProjectiles.TryGetValue((uint)id, out state)
                && state != null
                && state.projectile != null
                && !(state.projectile.Owner is PlayerController)
                && (position - (Vector2)state.projectile.transform.position.XY()).sqrMagnitude <= 64f)
            {
                state.projectile.DieInAir();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private bool AccumulateAndFlushReplicaAuraDamage(
            RoomHandler room,
            Vector2 center,
            float radius,
            float frameDamage,
            CoreDamageTypes damageTypes,
            ref int trackedFloor,
            Dictionary<int, float> pendingDamage,
            Dictionary<int, float> lastFlushAt)
        {
            if (room == null || radius <= 0f) return false;
            if (trackedFloor != myFloor)
            {
                trackedFloor = myFloor;
                pendingDamage.Clear();
                lastFlushAt.Clear();
            }
            List<AIActor> targets = PlayerReplicaRoomTargets(room, clientItemReplicaTargets);
            float sqrRadius = radius * radius;
            float now = Time.unscaledTime;
            bool touchedAny = false;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if ((actor.CenterPosition - center).sqrMagnitude >= sqrRadius) continue;
                touchedAny = true;
                if (frameDamage <= 0f) continue;
                int id;
                EnemyState enemy;
                if (!TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != myFloor) continue;
                float acc;
                if (!pendingDamage.TryGetValue(id, out acc)) acc = 0f;
                acc += frameDamage;
                float lastFlush;
                if (!lastFlushAt.TryGetValue(id, out lastFlush)) lastFlush = -999f;
                if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
                {
                    pendingDamage[id] = 0f;
                    lastFlushAt[id] = now;
                    QueueEnemyHit(id, enemy, acc, Vector2.zero, damageTypes, DamageCategory.Normal,
                        false, null, false, EnemyHitNativePlayerInstantEffect);
                }
                else
                {
                    pendingDamage[id] = acc;
                }
            }
            return touchedAny;
        }

        private static bool ClientAuraOnReloadPrefix(AuraOnReloadModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return true;
            Gun gun = AuraOnReloadGunField != null ? AuraOnReloadGunField.GetValue(__instance) as Gun : null;
            if (gun == null) return true;
            PlayerController owner = gun.CurrentOwner as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (owner == null || owner != primary || owner.CurrentRoom == null) return false;
            bool synergyActive = __instance.HasRadiusSynergy
                && owner.HasActiveBonusSynergy(__instance.RadiusSynergy);
            float radius = synergyActive ? __instance.RadiusSynergyRadius : __instance.AuraRadius;
            HeatIndicatorController indicator = AuraOnReloadIndicatorField != null
                ? AuraOnReloadIndicatorField.GetValue(__instance) as HeatIndicatorController : null;
            if (indicator != null) indicator.CurrentRadius = radius;
            float frameDamage = __instance.DamagePerSecond * BraveTime.DeltaTime;
            bool hitAny = plugin.AccumulateAndFlushReplicaAuraDamage(
                owner.CurrentRoom,
                owner.CenterPosition,
                radius,
                frameDamage,
                __instance.damageTypes,
                ref plugin.orbitalsCompanionsDotState.clientReloadAuraFloor,
                plugin.orbitalsCompanionsDotState.clientReloadAuraPendingDamage,
                plugin.orbitalsCompanionsDotState.clientReloadAuraLastFlushAt);
            if (hitAny && (__instance.IgnitesEnemies || frameDamage > 0f))
            {
                owner.DidUnstealthyAction();
            }
            float now = Time.unscaledTime;
            float elapsed = now - plugin.orbitalsCompanionsDotState.clientReloadAuraIgniteLastSentAt;
            if (MasteryHiddenFloorRules.ShouldSendClientAuraOnReloadIgniteRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                true,
                __instance.IgnitesEnemies && __instance.IgniteEffect != null,
                hitAny,
                gun.PickupObjectId,
                elapsed,
                0.4f))
            {
                plugin.orbitalsCompanionsDotState.clientReloadAuraIgniteLastSentAt = now;
                byte action = synergyActive ? AuraOnReloadIgniteSynergyTrapAction : AuraOnReloadIgniteTrapAction;
                plugin.SendCustomEnvironmentTrapRequest(gun.PickupObjectId, owner.CenterPosition, action);
            }
            return false;
        }

        private static bool ApplyAuraOnReloadIgniteTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool useSynergyRadius;
            if (__instance == null || !MasteryHiddenFloorRules.IsAuraOnReloadIgniteTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                AuraOnReloadIgniteTrapAction,
                AuraOnReloadIgniteSynergyTrapAction,
                id,
                out useSynergyRadius))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || !PickupObjectDatabase.HasInstance)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            PickupObject gunObj = __instance.EnvironmentPickupPrefab(id);
            AuraOnReloadModifier mod = gunObj != null ? gunObj.GetComponent<AuraOnReloadModifier>() : null;
            RoomHandler room = gm.Dungeon.data != null
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor))
                    ?? RemoteRoomAt(remote, gm.Dungeon)
                : null;
            if (mod != null && mod.IgnitesEnemies && mod.IgniteEffect != null && room != null)
            {
                float radius = useSynergyRadius && mod.HasRadiusSynergy ? mod.RadiusSynergyRadius : mod.AuraRadius;
                float sqrRadius = radius * radius;
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null
                            || actor.healthHaver.IsDead || actor.IsGone)
                        {
                            continue;
                        }
                        if ((actor.CenterPosition - position).sqrMagnitude < sqrRadius)
                        {
                            actor.ApplyEffect(mod.IgniteEffect);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static float ComputeSackKnightAttackDamage(
            SackKnightAttackBehavior behavior,
            SackKnightController knight,
            PlayerController companionOwner)
        {
            float damage;
            switch (knight.CurrentForm)
            {
                case SackKnightController.SackKnightPhase.PEASANT:
                case SackKnightController.SackKnightPhase.SQUIRE:
                    damage = behavior.SquireAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.HEDGE_KNIGHT:
                    damage = behavior.HedgeKnightAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.KNIGHT:
                    damage = behavior.KnightAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.KNIGHT_LIEUTENANT:
                    damage = behavior.KnightLieutenantAttackDamage;
                    break;
                case SackKnightController.SackKnightPhase.KNIGHT_COMMANDER:
                    damage = behavior.KnightCommanderAttackDamage / 3f;
                    break;
                case SackKnightController.SackKnightPhase.HOLY_KNIGHT:
                    damage = behavior.HolyKnightAttackDamage / 3f;
                    break;
                case SackKnightController.SackKnightPhase.MECHAJUNKAN:
                    damage = behavior.MechAttackDamage;
                    break;
                default:
                    damage = behavior.SquireAttackDamage;
                    break;
            }
            if (companionOwner != null && PassiveItem.IsFlagSetForCharacter(companionOwner, typeof(BattleStandardItem)))
            {
                damage *= BattleStandardItem.BattleStandardCompanionDamageMultiplier;
            }
            return damage;
        }

        private static void ClientSackKnightDoAttackPostfix(SackKnightAttackBehavior __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            AIActor aiActor = BehaviorBaseAiActorField != null
                ? BehaviorBaseAiActorField.GetValue(__instance) as AIActor : null;
            SackKnightController knight = SackKnightControllerField != null
                ? SackKnightControllerField.GetValue(__instance) as SackKnightController : null;
            if (aiActor == null || knight == null || aiActor.specRigidbody == null) return;
            PlayerController owner = aiActor.CompanionOwner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = owner != null && owner == primary;
            SpeculativeRigidbody target = aiActor.TargetRigidbody;
            bool validTarget = target != null
                && target.enabled
                && target.CollideWithOthers
                && target.healthHaver != null
                && (target.aiActor == null || !target.aiActor.IsGone);
            float damage = ComputeSackKnightAttackDamage(__instance, knight, owner);
            if (!MasteryHiddenFloorRules.ShouldForwardClientSackKnightAttack(
                plugin.IsClient, plugin.sessionStarted, isLocal, validTarget, damage))
            {
                return;
            }
            if (__instance.PoisonEffectForTrashSynergy != null && cachedSackKnightPoisonEffect == null)
            {
                cachedSackKnightPoisonEffect = __instance.PoisonEffectForTrashSynergy;
            }
            if (knight.CurrentForm == SackKnightController.SackKnightPhase.KNIGHT_COMMANDER
                || knight.CurrentForm == SackKnightController.SackKnightPhase.HOLY_KNIGHT
                || knight.CurrentForm == SackKnightController.SackKnightPhase.ANGELIC_KNIGHT)
            {
                if (owner.CurrentRoom != null)
                {
                    plugin.QueueClientRoomReplicaDamage(
                        owner.CurrentRoom, aiActor.specRigidbody.UnitCenter, 2.5f, damage, CoreDamageTypes.None, false, null);
                }
                return;
            }
            int enemyId;
            EnemyState enemy;
            if (plugin.TryFindEnemy(target.healthHaver, out enemyId, out enemy) && enemy.floor == plugin.myFloor)
            {
                plugin.QueueEnemyHit(
                    enemyId,
                    enemy,
                    damage,
                    aiActor.specRigidbody.Velocity,
                    CoreDamageTypes.None,
                    DamageCategory.Normal,
                    false,
                    null,
                    false,
                    EnemyHitNativePlayerInstantEffect);
                if (owner.HasActiveBonusSynergy(CustomSynergyType.TRASHJUNKAN) && enemyId > 0)
                {
                    plugin.SendCustomEnvironmentTrapRequest(enemyId, target.UnitCenter, SackKnightPoisonTrapAction);
                }
            }
        }

        private static GameActorHealthEffect ResolveSackKnightPoisonEffect()
        {
            if (cachedSackKnightPoisonEffect != null) return cachedSackKnightPoisonEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    BulletStatusEffectItem item = PickupObjectDatabase.Instance.Objects[i] as BulletStatusEffectItem;
                    if (item != null && item.AppliesDamageOverTime && item.HealthModifierEffect != null)
                    {
                        cachedSackKnightPoisonEffect = item.HealthModifierEffect;
                        return cachedSackKnightPoisonEffect;
                    }
                }
            }
            return null;
        }

        private static bool ApplySackKnightPoisonTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsSackKnightPoisonTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, SackKnightPoisonTrapAction, id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameActorHealthEffect poison = ResolveSackKnightPoisonEffect();
            if (poison != null)
            {
                int prevSlot = __instance.statusDamageScope.HealthHitSlot;
                __instance.statusDamageScope.EnterHealthHit(slot);
                try
                {
                    state.actor.ApplyEffect(poison);
                }
                finally
                {
                    __instance.statusDamageScope.RestoreHealthHit(prevSlot);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool IsLocalDawnSource(HammerOfDawnController column, PlayerController owner)
        {
            if (owner == null || !GameManager.HasInstance || owner != GameManager.Instance.PrimaryPlayer) return false;
            Projectile source = HammerProjectileField != null ? HammerProjectileField.GetValue(column) as Projectile : null;
            return source != null && !IsShadowProjectile(source);
        }

        private static void ClientHammerOfDawnStartPostfix(HammerOfDawnController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.FireGoop != null && cachedHammerFireGoop == null) cachedHammerFireGoop = __instance.FireGoop;
            PlayerController owner = HammerOwnerField != null
                ? HammerOwnerField.GetValue(__instance) as PlayerController : null;
            bool isLocal = IsLocalDawnSource(__instance, owner);
            bool disposed = HammerHasDisposedField != null && (bool)HammerHasDisposedField.GetValue(__instance);
            float scale = HammerInputScaleField != null ? (float)HammerInputScaleField.GetValue(__instance) : 1f;
            float radius = __instance.DamageRadius * scale;
            if (!MasteryHiddenFloorRules.ShouldForwardClientHammerOfDawnDamage(
                plugin.IsClient, plugin.sessionStarted, isLocal, disposed, __instance.InitialDamage, radius))
            {
                return;
            }
            Vector2 pos = __instance.transform.position.XY();
            RoomHandler room = pos.GetAbsoluteRoom() ?? owner.CurrentRoom;
            if (room != null)
            {
                plugin.QueueClientRoomReplicaDamage(
                    room, pos, radius, __instance.InitialDamage, CoreDamageTypes.Fire, false, null);
            }
        }

        private static void ClientHammerOfDawnUpdatePostfix(HammerOfDawnController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.FireGoop != null && cachedHammerFireGoop == null) cachedHammerFireGoop = __instance.FireGoop;
            PlayerController owner = HammerOwnerField != null
                ? HammerOwnerField.GetValue(__instance) as PlayerController : null;
            bool isLocal = IsLocalDawnSource(__instance, owner);
            bool disposed = HammerHasDisposedField != null && (bool)HammerHasDisposedField.GetValue(__instance);
            float scale = HammerInputScaleField != null ? (float)HammerInputScaleField.GetValue(__instance) : 1f;
            float radius = __instance.DamageRadius * scale;
            Vector2 pos = __instance.transform.position.XY();
            if (MasteryHiddenFloorRules.ShouldForwardClientHammerOfDawnDamage(
                plugin.IsClient, plugin.sessionStarted, isLocal, disposed, __instance.DamagePerSecond, radius))
            {
                RoomHandler room = pos.GetAbsoluteRoom() ?? owner.CurrentRoom;
                plugin.AccumulateAndFlushReplicaAuraDamage(
                    room,
                    pos,
                    radius,
                    __instance.DamagePerSecond * BraveTime.DeltaTime,
                    CoreDamageTypes.Fire,
                    ref plugin.orbitalsCompanionsDotState.clientHammerAuraFloor,
                    plugin.orbitalsCompanionsDotState.clientHammerPendingDamage,
                    plugin.orbitalsCompanionsDotState.clientHammerLastFlushAt);
            }
            float goopRadius = __instance.FireGoopRadius * scale;
            float now = Time.unscaledTime;
            float elapsed = now - plugin.orbitalsCompanionsDotState.clientHammerGoopLastSentAt;
            if (MasteryHiddenFloorRules.ShouldSendClientHammerOfDawnGoopRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                isLocal,
                disposed,
                __instance.FireGoop != null,
                goopRadius,
                elapsed,
                0.15f))
            {
                plugin.orbitalsCompanionsDotState.clientHammerGoopLastSentAt = now;
                int encodedRadius = MasteryHiddenFloorRules.EncodeCompanionIgniteRadius(goopRadius);
                plugin.SendCustomEnvironmentTrapRequest(encodedRadius, pos, HammerOfDawnFireGoopTrapAction);
            }
        }

        private static GoopDefinition ResolveHammerFireGoopDefinition()
        {
            if (cachedHammerFireGoop != null) return cachedHammerFireGoop;
            HammerOfDawnController[] hammers = Resources.FindObjectsOfTypeAll<HammerOfDawnController>();
            for (int i = 0; i < hammers.Length; i++)
            {
                if (hammers[i] != null && hammers[i].FireGoop != null)
                {
                    cachedHammerFireGoop = hammers[i].FireGoop;
                    return cachedHammerFireGoop;
                }
            }
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int j = 0; j < PickupObjectDatabase.Instance.Objects.Count; j++)
                {
                    DirectionalAttackActiveItem d = PickupObjectDatabase.Instance.Objects[j] as DirectionalAttackActiveItem;
                    if (d != null && d.doesGoop && d.goopDefinition != null && d.goopDefinition.CanBeIgnited)
                    {
                        cachedHammerFireGoop = d.goopDefinition;
                        return cachedHammerFireGoop;
                    }
                }
            }
            return null;
        }

        private static bool ApplyHammerOfDawnGoopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsHammerOfDawnGoopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, HammerOfDawnFireGoopTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GoopDefinition fireGoop = ResolveHammerFireGoopDefinition();
            if (fireGoop != null)
            {
                float radius = MasteryHiddenFloorRules.DecodeClampedCompanionIgniteRadius(id);
                __instance.RunWithFriendlyGoopAuthor(() =>
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(fireGoop).AddGoopCircle(position, radius, -1, true));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private void ClearMasteryOrbitalDotState()
        {
            orbitalsCompanionsDotState.clientReloadAuraFloor = int.MinValue;
            orbitalsCompanionsDotState.clientReloadAuraPendingDamage.Clear();
            orbitalsCompanionsDotState.clientReloadAuraLastFlushAt.Clear();
            orbitalsCompanionsDotState.clientHammerAuraFloor = int.MinValue;
            orbitalsCompanionsDotState.clientHammerPendingDamage.Clear();
            orbitalsCompanionsDotState.clientHammerLastFlushAt.Clear();
        }
    }
}
