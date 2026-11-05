using System;
using System.Collections.Generic;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte RoomChallengeProjectileKind = 4;

        private void ObserveRoomChallengeBank(ChallengeBinding binding)
        {
            if (IsClient || !(binding.Modifier is BreakableProjectileChallengeModifier)) return;
            AIBulletBank bank = binding.Modifier.GetComponent<AIBulletBank>();
            if (bank == null) return;
            binding.Bank = bank;
            binding.BankObserver = delegate(Projectile projectile)
            {
                for (int index = 0; index < bank.Bullets.Count; index++)
                {
                    GameObject prefab = bank.Bullets[index].BulletObject;
                    if (prefab != null && ProjectileMatches(prefab.GetComponent<Projectile>(), projectile, false))
                    {
                        RegisterHostProjectile(projectile, TrapOwnerFamily, RoomChallengeProjectileKind,
                            binding.CatalogId, (byte)index, (byte)binding.Group.Manager.ChallengeMode);
                        return;
                    }
                }
            };
            bank.OnProjectileCreated += binding.BankObserver;
        }

        private Projectile ResolveRoomChallengeProjectile(NetworkProjectile state)
        {
            string resource = state.variant == (byte)ChallengeModeType.ChallengeMegaMode
                ? "Global Prefabs/_ChallengeMegaManager" : "Global Prefabs/_ChallengeManager";
            ChallengeManager manager = ((GameObject)BraveResources.Load(resource)).GetComponent<ChallengeManager>();
            List<ChallengeModifier> catalog = RoomChallengeCatalog(manager);
            if (state.template >= catalog.Count) return null;
            AIBulletBank bank = catalog[state.template].GetComponent<AIBulletBank>();
            return bank != null && state.module < bank.Bullets.Count && bank.Bullets[state.module].BulletObject != null
                ? bank.Bullets[state.module].BulletObject.GetComponent<Projectile>() : null;
        }

        public static bool RoomChallengeHighPriestDestroyPrefix(HighPriestChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            Action<bool> callback = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), __instance,
                AccessTools.Method(typeof(HighPriestChallengeModifier), "HandleDarkStateChange"));
            group.Room.OnChangedTerrifyingDarkState -= callback;
            foreach (IntVector2 cell in group.Room.Cells) DeadlyDeadlyGoopManager.ForceClearGoopsInCell(cell);
            return false;
        }

        public static void CaptureRoomChallengeKingCrown(GameObject crown, KingEnemyChallengeModifier modifier)
        {
            ChallengeBinding binding;
            if (Instance != null && Instance.challengeModifierBindings.TryGetValue(modifier, out binding))
                binding.KingCrown = crown;
        }

        private void StopRoomChallengeBossEffects(ChallengeBinding binding)
        {
            if (binding.Modifier is KingEnemyChallengeModifier)
            {
                HealthHaver king = (HealthHaver)AccessTools.Field(typeof(KingEnemyChallengeModifier), "m_king")
                    .GetValue(binding.Modifier);
                if (king != null)
                    king.OnDeath -= (Action<Vector2>)Delegate.CreateDelegate(typeof(Action<Vector2>), binding.Modifier,
                        AccessTools.Method(typeof(KingEnemyChallengeModifier), "OnKingDeath"));
                if (binding.KingCrown != null) UnityEngine.Object.Destroy(binding.KingCrown);
                binding.KingCrown = null;
            }
            if (binding.Modifier is BestForLastChallengeModifier)
            {
                GameObject icon = (GameObject)AccessTools.Field(typeof(BestForLastChallengeModifier), "m_instanceVFX")
                    .GetValue(binding.Modifier);
                if (icon != null) UnityEngine.Object.Destroy(icon);
            }
            if (binding.Modifier is DragunRageChallengeModifier)
            {
                AIActor boss = binding.Boss;
                if (boss != null)
                {
                    boss.bulletBank.OnBulletSpawned -= (Action<Bullet, Projectile>)Delegate.CreateDelegate(
                        typeof(Action<Bullet, Projectile>), binding.Modifier,
                        AccessTools.Method(typeof(DragunRageChallengeModifier), "HandleProjectiles"));
                    boss.LocalTimeScale = binding.BossTimeScale;
                }
            }
            if (binding.Modifier is DemonWallChallengeModifier)
                foreach (string field in new[] { "m_sniper1", "m_sniper2" })
                {
                    AIActor sniper = (AIActor)AccessTools.Field(typeof(DemonWallChallengeModifier), field)
                        .GetValue(binding.Modifier);
                    if (sniper == null) continue;
                    foreach (KeyValuePair<int, EnemyState> enemy in enemyStates)
                        if (enemy.Value.actor == sniper) silentRetiredEnemyIds.Add(enemy.Key);
                    UnityEngine.Object.Destroy(sniper.gameObject);
                }
            foreach (KeyValuePair<AttackBehaviorGroup.AttackGroupItem, float> original in binding.AttackWeights)
                original.Key.Probability = original.Value;
            foreach (KeyValuePair<HighPriestMergoBehavior, float> original in binding.AttackCooldowns)
                original.Key.Cooldown = original.Value;
            binding.AttackWeights.Clear();
            binding.AttackCooldowns.Clear();
        }
    }
}
