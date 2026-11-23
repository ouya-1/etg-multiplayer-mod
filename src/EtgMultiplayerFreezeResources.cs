using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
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
            public ushort pickup;
            public byte kind, projectileKind, module, variant, component;
        }

        private sealed class FreezeEffectSourceEntry
        {
            public FreezeEffectSource source;
            public GameActorFreezeEffect effect;
        }

        private static List<FreezeEffectSourceEntry> freezeEffectSources;

        internal static bool TryDescribeFreezeEffect(GameActorFreezeEffect effect, out FreezeEffectSource source)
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
                if (!SameFreezeEffectConfiguration(effect, entry.effect)) continue;
                source = entry.source;
                return true;
            }
            return false;
        }

        internal static GameActorFreezeEffect ResolveFreezeEffect(FreezeEffectSource source, float freezeAmount)
        {
            List<FreezeEffectSourceEntry> entries = FreezeEffectSources();
            for (int index = 0; index < entries.Count; index++)
            {
                FreezeEffectSourceEntry entry = entries[index];
                if (!SameFreezeEffectSource(source, entry.source)) continue;
                return CopyFreezeEffect(entry.effect, freezeAmount);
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
                        if (!TryGunShotModule(gun, moduleIndex, out module)) break;
                        if (module == null) continue;
                        int normalCount = module.projectiles.Count + (module.finalProjectile != null ? 1 : 0);
                        for (int variant = 0; variant < normalCount && variant <= byte.MaxValue; variant++)
                            AddProjectileFreezeSources(gun, moduleIndex, 1, variant,
                                GunShotProjectileAt(module, 1, variant));
                        int chargeCount = module.chargeProjectiles != null ? module.chargeProjectiles.Count : 0;
                        for (int variant = 0; variant < chargeCount && variant <= byte.MaxValue; variant++)
                            AddProjectileFreezeSources(gun, moduleIndex, 2, variant,
                                GunShotProjectileAt(module, 2, variant));
                    }
                }
                BulletStatusEffectItem bulletStatus = pickup as BulletStatusEffectItem;
                if (bulletStatus != null && bulletStatus.AppliesFreeze)
                    AddFreezeEffectSource(pickup, FreezeSourceBulletStatusItem, 0, 0, 0, 0,
                        bulletStatus.FreezeModifierEffect);
                ChaosBulletsItem chaosBullets = pickup as ChaosBulletsItem;
                if (chaosBullets != null)
                    AddFreezeEffectSource(pickup, FreezeSourceChaosBullets, 0, 0, 0, 0,
                        chaosBullets.FreezeModifierEffect);
                IounStoneOrbitalItem iounStone = pickup as IounStoneOrbitalItem;
                if (iounStone != null && iounStone.Identifier == IounStoneOrbitalItem.IounStoneIdentifier.CLEAR)
                    AddFreezeEffectSource(pickup, FreezeSourceIounStone, 0, 0, 0, 0,
                        iounStone.DefaultFreezeEffect);
            }
            return freezeEffectSources;
        }

        private static void AddProjectileFreezeSources(Gun gun, int module, int projectileKind, int variant,
            Projectile projectile)
        {
            if (projectile == null) return;
            if (projectile.AppliesFreeze)
                AddFreezeEffectSource(gun, FreezeSourceGunBase, projectileKind, module, variant, 0,
                    projectile.freezeEffect);
            ModifyProjectileSynergyProcessor[] projectileSynergies =
                projectile.GetComponents<ModifyProjectileSynergyProcessor>();
            for (int index = 0; index < projectileSynergies.Length && index <= byte.MaxValue; index++)
            {
                ModifyProjectileSynergyProcessor synergy = projectileSynergies[index];
                if (synergy.AddsFreeze)
                    AddFreezeEffectSource(gun, FreezeSourceProjectileSynergy, projectileKind, module, variant,
                        index, synergy.FreezeEffect);
            }
            ModifyBeamSynergyProcessor[] beamSynergies = projectile.GetComponents<ModifyBeamSynergyProcessor>();
            for (int index = 0; index < beamSynergies.Length && index <= byte.MaxValue; index++)
            {
                ModifyBeamSynergyProcessor synergy = beamSynergies[index];
                if (synergy.AddsFreezeEffect)
                    AddFreezeEffectSource(gun, FreezeSourceBeamSynergy, projectileKind, module, variant,
                        index, synergy.FreezeEffect);
            }
            ExplosiveModifier[] explosives = projectile.GetComponents<ExplosiveModifier>();
            for (int index = 0; index < explosives.Length && index <= byte.MaxValue; index++)
            {
                ExplosiveModifier explosive = explosives[index];
                if (explosive.doExplosion && explosive.explosionData != null && explosive.explosionData.isFreezeExplosion)
                    AddFreezeEffectSource(gun, FreezeSourceExplosiveModifier, projectileKind, module, variant,
                        index, explosive.explosionData.freezeEffect);
            }
        }

        private static void AddFreezeEffectSource(PickupObject pickup, byte kind, int projectileKind,
            int module, int variant, int component, GameActorFreezeEffect effect)
        {
            if (effect == null) return;
            FreezeEffectSource source = new FreezeEffectSource
            {
                pickup = (ushort)pickup.PickupObjectId,
                kind = kind,
                projectileKind = (byte)projectileKind,
                module = (byte)module,
                variant = (byte)variant,
                component = (byte)component
            };
            freezeEffectSources.Add(new FreezeEffectSourceEntry { source = source, effect = effect });
        }

        private static bool SameFreezeEffectSource(FreezeEffectSource left, FreezeEffectSource right)
        {
            return left.pickup == right.pickup && left.kind == right.kind
                && left.projectileKind == right.projectileKind && left.module == right.module
                && left.variant == right.variant && left.component == right.component;
        }

        private static bool SameFreezeEffectConfiguration(GameActorFreezeEffect left, GameActorFreezeEffect right)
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
                && left.PlaysVFXOnActor == right.PlaysVFXOnActor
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
