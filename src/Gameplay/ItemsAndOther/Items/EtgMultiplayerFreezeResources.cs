using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class FreezeResources
    {
        internal const byte FreezeSourceGunBase = 0;
        internal const byte FreezeSourceProjectileSynergy = 1;
        internal const byte FreezeSourceBeamSynergy = 2;
        internal const byte FreezeSourceBulletStatusItem = 3;
        internal const byte FreezeSourceChaosBullets = 4;
        internal const byte FreezeSourceIounStone = 5;
        internal const byte FreezeSourceExplosiveModifier = 6;

        internal struct FreezeEffectSource
        {
            public int pickup; // Local resource slot; -1 denotes an unresolved wire reference.
            public byte kind, projectileKind, module, variant, component;
        }

        private sealed class FreezeEffectSourceEntry
        {
            public FreezeEffectSource source;
            public GameActorEffect effect;
            public Projectile directProjectile;
        }

        private static List<FreezeEffectSourceEntry> freezeEffectSources;

        internal static bool TryDescribeFreezeEffect(GameActorFreezeEffect effect, out FreezeEffectSource source)
        {
            return TryDescribeEffectSource(effect, out source);
        }

        internal static bool TryDescribeHealthEffect(GameActorHealthEffect effect, out FreezeEffectSource source)
        {
            return TryDescribeEffectSource(effect, out source);
        }

        private static bool TryDescribeEffectSource(GameActorEffect effect, out FreezeEffectSource source)
        {
            source = default(FreezeEffectSource);
            if (effect == null) return false;
            List<FreezeEffectSourceEntry> entries = FreezeEffectSources();
            for (int index = 0; index < entries.Count; index++)
            {
                FreezeEffectSourceEntry entry = entries[index];
                if (!ReferenceEquals(effect, entry.effect)) continue;
                source = entry.source;
                return true;
            }
            for (int index = 0; index < entries.Count; index++)
            {
                FreezeEffectSourceEntry entry = entries[index];
                if (effect.GetType() != entry.effect.GetType()) continue;
                GameActorFreezeEffect freeze = effect as GameActorFreezeEffect;
                bool matches = freeze != null
                    ? SameFreezeEffectConfiguration(freeze, (GameActorFreezeEffect)entry.effect)
                    : SameHealthEffectConfiguration((GameActorHealthEffect)effect, (GameActorHealthEffect)entry.effect);
                if (!matches) continue;
                source = entry.source;
                return true;
            }
            return false;
        }

        internal static bool TryDescribeDirectGunStatus(Projectile shot, GameActorEffect effect, out FreezeEffectSource source)
        {
            source = default(FreezeEffectSource);
            Gun gun = shot.PossibleSourceGun;
            if (gun == null || effect == null) return false;
            foreach (FreezeEffectSourceEntry entry in FreezeEffectSources())
                if (entry.directProjectile != null && entry.source.pickup == gun.PickupObjectId
                    && effect.GetType() == entry.effect.GetType() && EtgMultiplayerPlugin.FreezeResourceShots.Matches(entry.directProjectile, shot)
                    && SameEffectConfiguration(effect, entry.effect))
                {
                    GameActorCheeseEffect cheese = effect as GameActorCheeseEffect;
                    if (cheese != null)
                    {
                        GameActorCheeseEffect template = (GameActorCheeseEffect)entry.effect;
                        if (cheese.CheeseAmount != template.CheeseAmount || cheese.CheeseGoop != template.CheeseGoop
                            || cheese.CheeseGoopRadius != template.CheeseGoopRadius
                            || !SameFreezeCrystals(cheese.CheeseCrystals, template.CheeseCrystals)
                            || cheese.crystalNum != template.crystalNum || cheese.crystalRot != template.crystalRot
                            || cheese.crystalVariation.x != template.crystalVariation.x || cheese.crystalVariation.y != template.crystalVariation.y
                            || cheese.debrisMinForce != template.debrisMinForce || cheese.debrisMaxForce != template.debrisMaxForce
                            || cheese.debrisAngleVariance != template.debrisAngleVariance || cheese.vfxExplosion != template.vfxExplosion) continue;
                    }
                    source = entry.source;
                    return true;
                }
            return false;
        }

        internal static GameActorEffect ResolveDirectGunStatus(FreezeEffectSource source)
        {
            foreach (FreezeEffectSourceEntry entry in FreezeEffectSources())
                if (entry.directProjectile != null && SameFreezeEffectSource(source, entry.source)) return entry.effect;
            return null;
        }

        internal static GameActorFreezeEffect ResolveFreezeEffect(FreezeEffectSource source, float freezeAmount)
        {
            List<FreezeEffectSourceEntry> entries = FreezeEffectSources();
            for (int index = 0; index < entries.Count; index++)
            {
                FreezeEffectSourceEntry entry = entries[index];
                if (!SameFreezeEffectSource(source, entry.source)) continue;
                if (entry.effect.GetType() != typeof(GameActorFreezeEffect)) continue;
                return CopyFreezeEffect((GameActorFreezeEffect)entry.effect, freezeAmount);
            }
            return null;
        }

        internal static GameActorHealthEffect ResolveHealthEffect(FreezeEffectSource source, bool fire)
        {
            Type effectType = fire ? typeof(GameActorFireEffect) : typeof(GameActorHealthEffect);
            List<FreezeEffectSourceEntry> entries = FreezeEffectSources();
            for (int index = 0; index < entries.Count; index++)
            {
                FreezeEffectSourceEntry entry = entries[index];
                if (!SameFreezeEffectSource(source, entry.source) || entry.effect.GetType() != effectType) continue;
                return (GameActorHealthEffect)entry.effect;
            }
            return null;
        }

        private static List<FreezeEffectSourceEntry> FreezeEffectSources()
        {
            if (freezeEffectSources != null) return freezeEffectSources;
            PickupObjectDatabase database = PickupObjectDatabase.Instance;
            if (database == null) return new List<FreezeEffectSourceEntry>();
            freezeEffectSources = new List<FreezeEffectSourceEntry>();
            foreach (PickupObject pickup in database.Objects)
            {
                if (pickup == null || pickup.PickupObjectId < 0 || pickup.PickupObjectId > ushort.MaxValue) continue;
                Gun gun = pickup as Gun;
                if (gun != null)
                {
                    for (int moduleIndex = 0; moduleIndex <= byte.MaxValue; moduleIndex++)
                    {
                        ProjectileModule module;
                        if (!EtgMultiplayerPlugin.FreezeResourceShots.TryModule(gun, moduleIndex, out module)) break;
                        if (module == null) continue;
                        int normalCount = module.projectiles.Count + (module.finalProjectile != null ? 1 : 0);
                        for (int variant = 0; variant < normalCount && variant <= byte.MaxValue; variant++)
                            AddProjectileEffectSources(gun, moduleIndex, 1, variant,
                                EtgMultiplayerPlugin.FreezeResourceShots.ProjectileAt(module, 1, variant));
                        int chargeCount = module.chargeProjectiles != null ? module.chargeProjectiles.Count : 0;
                        for (int variant = 0; variant < chargeCount && variant <= byte.MaxValue; variant++)
                            AddProjectileEffectSources(gun, moduleIndex, 2, variant,
                                EtgMultiplayerPlugin.FreezeResourceShots.ProjectileAt(module, 2, variant));
                    }
                }
                BulletStatusEffectItem bulletStatus = pickup as BulletStatusEffectItem;
                if (bulletStatus != null)
                {
                    if (bulletStatus.AppliesFreeze)
                        AddEffectSource(pickup, FreezeSourceBulletStatusItem, 0, 0, 0, 0,
                            bulletStatus.FreezeModifierEffect);
                    if (bulletStatus.AppliesDamageOverTime)
                        AddEffectSource(pickup, FreezeSourceBulletStatusItem, 0, 0, 0, 0,
                            bulletStatus.HealthModifierEffect);
                    if (bulletStatus.AppliesFire)
                        AddEffectSource(pickup, FreezeSourceBulletStatusItem, 0, 0, 0, 0,
                            bulletStatus.FireModifierEffect);
                }
                ChaosBulletsItem chaosBullets = pickup as ChaosBulletsItem;
                if (chaosBullets != null)
                {
                    AddEffectSource(pickup, FreezeSourceChaosBullets, 0, 0, 0, 0,
                        chaosBullets.FreezeModifierEffect);
                    if (chaosBullets.PoisonModifierWeight > 0f)
                        AddEffectSource(pickup, FreezeSourceChaosBullets, 0, 0, 0, 0,
                            chaosBullets.HealthModifierEffect);
                    if (chaosBullets.BurnModifierWeight > 0f)
                        AddEffectSource(pickup, FreezeSourceChaosBullets, 0, 0, 0, 0,
                            chaosBullets.FireModifierEffect);
                }
                IounStoneOrbitalItem iounStone = pickup as IounStoneOrbitalItem;
                if (iounStone != null && iounStone.Identifier == IounStoneOrbitalItem.IounStoneIdentifier.CLEAR)
                    AddEffectSource(pickup, FreezeSourceIounStone, 0, 0, 0, 0,
                        iounStone.DefaultFreezeEffect);
            }
            return freezeEffectSources;
        }

        private static void AddProjectileEffectSources(Gun gun, int module, int projectileKind, int variant,
            Projectile projectile)
        {
            if (projectile == null) return;
            if (gun.PickupObjectId == 200 && projectileKind == 2 && projectile.AppliesCharm)
                AddEffectSource(gun, FreezeSourceGunBase, projectileKind, module, variant, 0, projectile.charmEffect, projectile);
            if (gun.PickupObjectId == 626 && projectileKind == 1 && projectile.AppliesCheese)
                AddEffectSource(gun, FreezeSourceGunBase, projectileKind, module, variant, 0, projectile.cheeseEffect, projectile);
            if (projectile.AppliesFreeze)
                AddEffectSource(gun, FreezeSourceGunBase, projectileKind, module, variant, 0,
                    projectile.freezeEffect);
            if (projectile.AppliesPoison)
                AddEffectSource(gun, FreezeSourceGunBase, projectileKind, module, variant, 0,
                    projectile.healthEffect);
            if (projectile.AppliesFire)
                AddEffectSource(gun, FreezeSourceGunBase, projectileKind, module, variant, 0,
                    projectile.fireEffect);
            ModifyProjectileSynergyProcessor[] projectileSynergies =
                projectile.GetComponents<ModifyProjectileSynergyProcessor>();
            for (int index = 0; index < projectileSynergies.Length && index <= byte.MaxValue; index++)
            {
                ModifyProjectileSynergyProcessor synergy = projectileSynergies[index];
                if (synergy.AddsFreeze)
                    AddEffectSource(gun, FreezeSourceProjectileSynergy, projectileKind, module, variant,
                        index, synergy.FreezeEffect);
                if (synergy.AddsPoison)
                    AddEffectSource(gun, FreezeSourceProjectileSynergy, projectileKind, module, variant,
                        index, synergy.PoisonEffect);
                if (synergy.AddsFire)
                    AddEffectSource(gun, FreezeSourceProjectileSynergy, projectileKind, module, variant,
                        index, synergy.FireEffect);
            }
            ModifyBeamSynergyProcessor[] beamSynergies = projectile.GetComponents<ModifyBeamSynergyProcessor>();
            for (int index = 0; index < beamSynergies.Length && index <= byte.MaxValue; index++)
            {
                ModifyBeamSynergyProcessor synergy = beamSynergies[index];
                if (synergy.AddsFreezeEffect)
                    AddEffectSource(gun, FreezeSourceBeamSynergy, projectileKind, module, variant,
                        index, synergy.FreezeEffect);
            }
            ExplosiveModifier[] explosives = projectile.GetComponents<ExplosiveModifier>();
            for (int index = 0; index < explosives.Length && index <= byte.MaxValue; index++)
            {
                ExplosiveModifier explosive = explosives[index];
                if (explosive.doExplosion && explosive.explosionData != null && explosive.explosionData.isFreezeExplosion)
                    AddEffectSource(gun, FreezeSourceExplosiveModifier, projectileKind, module, variant,
                        index, explosive.explosionData.freezeEffect);
            }
        }

        private static void AddEffectSource(PickupObject pickup, byte kind, int projectileKind,
            int module, int variant, int component, GameActorEffect effect, Projectile directProjectile = null)
        {
            if (effect == null) return;
            FreezeEffectSource source = new FreezeEffectSource
            {
                pickup = pickup.PickupObjectId,
                kind = kind,
                projectileKind = (byte)projectileKind,
                module = (byte)module,
                variant = (byte)variant,
                component = (byte)component
            };
            freezeEffectSources.Add(new FreezeEffectSourceEntry { source = source, effect = effect, directProjectile = directProjectile });
        }

        private static bool SameFreezeEffectSource(FreezeEffectSource left, FreezeEffectSource right)
        {
            return left.pickup == right.pickup && left.kind == right.kind
                && left.projectileKind == right.projectileKind && left.module == right.module
                && left.variant == right.variant && left.component == right.component;
        }

        private static bool SameEffectConfiguration(GameActorEffect left, GameActorEffect right)
        {
            return left.AffectsPlayers == right.AffectsPlayers
                && left.AffectsEnemies == right.AffectsEnemies
                && string.Equals(left.effectIdentifier, right.effectIdentifier, StringComparison.Ordinal)
                && left.resistanceType == right.resistanceType
                && left.stackMode == right.stackMode
                && left.duration == right.duration
                && left.maxStackedDuration == right.maxStackedDuration
                && left.AppliesTint == right.AppliesTint
                && SameFreezeColor(left.TintColor, right.TintColor)
                && left.AppliesDeathTint == right.AppliesDeathTint
                && SameFreezeColor(left.DeathTintColor, right.DeathTintColor)
                && left.AppliesOutlineTint == right.AppliesOutlineTint
                && SameFreezeColor(left.OutlineTintColor, right.OutlineTintColor)
                && left.OverheadVFX == right.OverheadVFX
                && left.PlaysVFXOnActor == right.PlaysVFXOnActor;
        }

        private static bool SameHealthEffectConfiguration(GameActorHealthEffect left, GameActorHealthEffect right)
        {
            if (!SameEffectConfiguration(left, right)
                || left.DamagePerSecondToEnemies != right.DamagePerSecondToEnemies
                || left.ignitesGoops != right.ignitesGoops) return false;
            GameActorFireEffect leftFire = left as GameActorFireEffect;
            if (leftFire == null) return true;
            GameActorFireEffect rightFire = (GameActorFireEffect)right;
            return SameFreezeCrystals(leftFire.FlameVfx, rightFire.FlameVfx)
                && leftFire.flameNumPerSquareUnit == rightFire.flameNumPerSquareUnit
                && leftFire.flameBuffer.x == rightFire.flameBuffer.x
                && leftFire.flameBuffer.y == rightFire.flameBuffer.y
                && leftFire.flameFpsVariation == rightFire.flameFpsVariation
                && leftFire.flameMoveChance == rightFire.flameMoveChance
                && leftFire.IsGreenFire == rightFire.IsGreenFire;
        }

        private static bool SameFreezeEffectConfiguration(GameActorFreezeEffect left, GameActorFreezeEffect right)
        {
            return SameEffectConfiguration(left, right)
                && left.UnfreezeDamagePercent == right.UnfreezeDamagePercent
                && SameFreezeCrystals(left.FreezeCrystals, right.FreezeCrystals)
                && left.crystalNum == right.crystalNum
                && left.crystalRot == right.crystalRot
                && left.crystalVariation.x == right.crystalVariation.x
                && left.crystalVariation.y == right.crystalVariation.y
                && left.debrisMinForce == right.debrisMinForce
                && left.debrisMaxForce == right.debrisMaxForce
                && left.debrisAngleVariance == right.debrisAngleVariance
                && left.vfxExplosion == right.vfxExplosion;
        }

        private static bool SameFreezeCrystals(List<GameObject> left, List<GameObject> right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Count != right.Count) return false;
            for (int index = 0; index < left.Count; index++)
                if (left[index] != right[index]) return false;
            return true;
        }

        private static bool SameFreezeColor(Color left, Color right)
        {
            return left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a;
        }

        private static GameActorFreezeEffect CopyFreezeEffect(GameActorFreezeEffect source, float freezeAmount)
        {
            return new GameActorFreezeEffect
            {
                AffectsPlayers = source.AffectsPlayers,
                AffectsEnemies = source.AffectsEnemies,
                effectIdentifier = source.effectIdentifier,
                resistanceType = source.resistanceType,
                stackMode = source.stackMode,
                duration = source.duration,
                maxStackedDuration = source.maxStackedDuration,
                AppliesTint = source.AppliesTint,
                TintColor = source.TintColor,
                AppliesDeathTint = source.AppliesDeathTint,
                DeathTintColor = source.DeathTintColor,
                AppliesOutlineTint = source.AppliesOutlineTint,
                OutlineTintColor = source.OutlineTintColor,
                OverheadVFX = source.OverheadVFX,
                PlaysVFXOnActor = source.PlaysVFXOnActor,
                FreezeAmount = freezeAmount,
                UnfreezeDamagePercent = source.UnfreezeDamagePercent,
                FreezeCrystals = source.FreezeCrystals,
                crystalNum = source.crystalNum,
                crystalRot = source.crystalRot,
                crystalVariation = source.crystalVariation,
                debrisMinForce = source.debrisMinForce,
                debrisMaxForce = source.debrisMaxForce,
                debrisAngleVariance = source.debrisAngleVariance,
                vfxExplosion = source.vfxExplosion
            };
        }
    }
}
