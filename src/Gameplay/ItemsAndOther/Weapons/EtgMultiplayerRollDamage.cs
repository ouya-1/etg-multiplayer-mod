using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitNativePlayerRoll = 0x0C;
        private const byte EnemyHitNativePlayerFrozenRoll = 0x24;
        private bool replicaRollCollisionActive;
        private static readonly Func<AIActor, SpeculativeRigidbody, SpeculativeRigidbody, bool> RollCheckTableRaycast =
            (Func<AIActor, SpeculativeRigidbody, SpeculativeRigidbody, bool>)Delegate.CreateDelegate(
                typeof(Func<AIActor, SpeculativeRigidbody, SpeculativeRigidbody, bool>),
                AccessTools.Method(typeof(AIActor), "CheckTableRaycast"));

        private void InstallRollDamageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RollDamagePlayerUpdatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "OnPreRigidbodyCollision"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RollDamageCollisionPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RollDamageCollisionPostfix"));
        }

        private bool LocalRollDamageActive(PlayerController player)
        {
            return IsClient && sessionStarted && !settlementPending && !settlementFinalized
                && !CheckpointLocalBlocked && !localDowned && player != null
                && player.IsDodgeRolling && !player.DodgeRollIsBlink && !player.IsGhost && !player.IsFalling
                && player.healthHaver != null && !player.healthHaver.IsDead;
        }

        private bool LocalCheeseWheelCollisionActive(PlayerController player)
        {
            if (!IsClient || !sessionStarted || settlementPending || settlementFinalized
                || CheckpointLocalBlocked || localDowned || player == null
                || player.IsGhost || player.IsFalling
                || player.healthHaver == null || player.healthHaver.IsDead)
                return false;
            if (cheeseSource != null && cheeseOwner == player) return true;
            if (activeEffectsState.activeItemLocalCheeses.Count > 0 && player.activeItems != null)
            {
                for (int i = 0; i < player.activeItems.Count; i++)
                {
                    CheeseWheelItem cw = player.activeItems[i] as CheeseWheelItem;
                    if (cw != null && cw.IsCurrentlyActive) return true;
                }
            }
            return false;
        }

        private bool ReplicaContactGateActive(PlayerController player)
        {
            return LocalRollDamageActive(player) || LocalCheeseWheelCollisionActive(player);
        }

        private void SyncReplicaContactGateForBody(SpeculativeRigidbody body)
        {
            if (body == null) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (ReplicaContactGateActive(player)) body.RemoveCollisionLayerIgnoreOverride(ReplicaPlayerBodyIgnoreMask);
            else body.AddCollisionLayerIgnoreOverride(ReplicaPlayerBodyIgnoreMask);
        }

        private void RefreshReplicaContactGateNow(bool forceRefresh = false)
        {
            PlayerController player = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            bool active = ReplicaContactGateActive(player);
            if (!forceRefresh && active == replicaRollCollisionActive) return;
            replicaRollCollisionActive = active;
            foreach (EnemyState enemy in enemyStates.Values)
                if (enemy.floor == myFloor && enemy.actor != null && enemy.actor.specRigidbody != null)
                    SyncReplicaContactGateForBody(enemy.actor.specRigidbody);
            RefreshReplicaPartContactGates();
        }

        public static void RollDamagePlayerUpdatePostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || __instance != GameManager.Instance.PrimaryPlayer) return;
            plugin.RefreshReplicaContactGateNow();
        }

        public static bool RollDamageCollisionPrefix(PlayerController __instance, SpeculativeRigidbody __2)
        {
            return true;
        }

        public static void RollDamageCollisionPostfix(PlayerController __instance,
            SpeculativeRigidbody __0, SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.LocalRollDamageActive(__instance)
                || __instance != GameManager.Instance.PrimaryPlayer || __2 == null) return;
            AIActor actor = __2.aiActor;
            int id;
            EnemyState enemy;
            if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead
                || actor.IsFrozen
                || actor.ManualKnockbackHandling || !actor.CanTargetPlayers
                || !plugin.TryFindEnemy(actor.healthHaver, out id, out enemy)) return;
            FreezeOnDeath frozenDeath = actor.GetComponent<FreezeOnDeath>();
            if (frozenDeath != null && frozenDeath.IsDeathFrozen) return;
            if (RollCheckTableRaycast(actor, __2, __0)) __instance.ApplyRollDamage(actor);
        }

        private static void ApplyRemoteEnemyDamage(HealthHaver health, float damage, Vector2 direction,
            string source, CoreDamageTypes damageTypes, DamageCategory category,
            bool ignoreFrames, PixelCollider collider, bool ignoreCaps, byte flags)
        {
            int kind = flags & 0xFC;
            AIActor actor = health.aiActor;
            bool overrideDeath = kind == EnemyHitNativePlayerRoll && actor.HasOverrideDodgeRollDeath
                && string.IsNullOrEmpty(health.overrideDeathAnimation);
            if (overrideDeath) health.overrideDeathAnimation = actor.OverrideDodgeRollDeath;
            try
            {
                health.ApplyDamage(damage, direction, kind == EnemyHitNativePlayerRoll ? "DODGEROLL"
                    : kind == EnemyHitNativePlayerFrozenRoll ? "DODGEROLL OF AWESOME"
                    : kind == EnemyHitWolf ? "Wolf" : source,
                    damageTypes, category, ignoreFrames, collider, ignoreCaps);
            }
            finally
            {
                if (overrideDeath) health.overrideDeathAnimation = string.Empty;
            }
        }
    }
}
