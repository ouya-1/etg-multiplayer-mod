using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public string name;
        public GameObject(string value) { name = value; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha)
        { r = red; g = green; b = blue; a = alpha; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
}

public enum EffectResistanceType { None, Fire, Poison, Freeze }
public class PickupObject { public int PickupObjectId; }
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance;
    public List<PickupObject> items = new List<PickupObject>();
    public int reads;
    public List<PickupObject> Objects { get { reads++; return items; } }
}
public class Gun : PickupObject
{
    public ProjectileVolleyData RawSourceVolley, alternateVolley;
    public ProjectileModule singleModule;
}
public class ProjectileVolleyData
{
    public List<ProjectileModule> projectiles = new List<ProjectileModule>();
}
public class ProjectileModule
{
    public class ChargeProjectile { public Projectile Projectile; }
    public List<Projectile> projectiles = new List<Projectile>();
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public Projectile finalProjectile;
    public ProjectileVolleyData finalVolley;
}
public class GameActorCharmEffect : GameActorEffect { }
public class GameActorCheeseEffect : GameActorEffect
{
    public float CheeseAmount, CheeseGoopRadius, debrisAngleVariance;
    public int crystalNum = 4, crystalRot = 8, debrisMinForce = 5, debrisMaxForce = 5;
    public Vector2 crystalVariation = new Vector2(0.05f, 0.05f);
    public object CheeseGoop;
    public List<GameObject> CheeseCrystals;
    public GameObject vfxExplosion;
}
public class FixtureSprite { public object Collection; public int spriteId; }
public class Projectile
{
    public FixtureSprite sprite;
    public string name;
    public Gun PossibleSourceGun;
    public bool AppliesCharm, AppliesCheese;
    public GameActorCharmEffect charmEffect;
    public GameActorCheeseEffect cheeseEffect;
    public bool AppliesFreeze, AppliesPoison, AppliesFire;
    public GameActorFreezeEffect freezeEffect;
    public GameActorHealthEffect healthEffect;
    public GameActorFireEffect fireEffect;
    public List<object> components = new List<object>();
    public T[] GetComponents<T>()
    {
        List<T> result = new List<T>();
        foreach (object component in components)
            if (component is T) result.Add((T)component);
        return result.ToArray();
    }
}
public class ModifyProjectileSynergyProcessor
{
    public bool AddsFreeze, AddsPoison, AddsFire;
    public GameActorFreezeEffect FreezeEffect;
    public GameActorHealthEffect PoisonEffect;
    public GameActorFireEffect FireEffect;
}
public class ModifyBeamSynergyProcessor
{
    public bool AddsFreezeEffect;
    public GameActorFreezeEffect FreezeEffect;
}
public class ExplosiveModifier
{
    public bool doExplosion = true;
    public ExplosionData explosionData;
}
public class ExplosionData
{
    public bool doDamage, isFreezeExplosion;
    public GameActorFreezeEffect freezeEffect;
}
public class BulletStatusEffectItem : PickupObject
{
    public bool AppliesFreeze, AppliesDamageOverTime, AppliesFire;
    public GameActorFreezeEffect FreezeModifierEffect;
    public GameActorHealthEffect HealthModifierEffect;
    public GameActorFireEffect FireModifierEffect;
}
public class ChaosBulletsItem : PickupObject
{
    public GameActorFreezeEffect FreezeModifierEffect;
    public float PoisonModifierWeight, BurnModifierWeight;
    public GameActorHealthEffect HealthModifierEffect;
    public GameActorFireEffect FireModifierEffect;
}
public class IounStoneOrbitalItem : PickupObject
{
    public enum IounStoneIdentifier { GENERIC, CLEAR }
    public IounStoneIdentifier Identifier;
    public GameActorFreezeEffect DefaultFreezeEffect;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int resourceChecks, resourceFailures;

        private static void CheckResource(bool condition, string label)
        {
            resourceChecks++;
            if (!condition) { resourceFailures++; Console.WriteLine("FAIL " + label); }
        }

        private static GameActorFreezeEffect AuthoredFreeze(string identifier, float amount)
        {
            return new GameActorFreezeEffect
            {
                effectIdentifier = identifier, FreezeAmount = amount,
                AffectsPlayers = false, AffectsEnemies = true,
                resistanceType = EffectResistanceType.Freeze,
                stackMode = GameActorEffect.EffectStackingMode.DarkSoulsAccumulate,
                duration = 7f, maxStackedDuration = 13f,
                AppliesTint = true, TintColor = new Color(0.1f, 0.2f, 0.3f, 0.4f),
                AppliesDeathTint = true, DeathTintColor = new Color(0.5f, 0.6f, 0.7f, 0.8f),
                AppliesOutlineTint = true, OutlineTintColor = new Color(0.9f, 0.8f, 0.7f, 0.6f),
                OverheadVFX = new GameObject("Overhead"), PlaysVFXOnActor = true,
                UnfreezeDamagePercent = 0.3333f,
                FreezeCrystals = new List<GameObject> { new GameObject("Tilt"), new GameObject("Small"), new GameObject("Circle") },
                crystalNum = 6, crystalRot = 9, crystalVariation = new Vector2(0.11f, 0.12f),
                debrisMinForce = 3, debrisMaxForce = 7, debrisAngleVariance = 17f,
                vfxExplosion = new GameObject("FrozenBurst")
            };
        }

        private static GameActorFreezeEffect RuntimeClone(GameActorFreezeEffect original)
        {
            return new GameActorFreezeEffect
            {
                effectIdentifier = original.effectIdentifier, FreezeAmount = original.FreezeAmount,
                AffectsPlayers = original.AffectsPlayers, AffectsEnemies = original.AffectsEnemies,
                resistanceType = original.resistanceType, stackMode = original.stackMode,
                duration = original.duration, maxStackedDuration = original.maxStackedDuration,
                AppliesTint = original.AppliesTint, TintColor = original.TintColor,
                AppliesDeathTint = original.AppliesDeathTint, DeathTintColor = original.DeathTintColor,
                AppliesOutlineTint = original.AppliesOutlineTint, OutlineTintColor = original.OutlineTintColor,
                OverheadVFX = original.OverheadVFX, PlaysVFXOnActor = original.PlaysVFXOnActor,
                UnfreezeDamagePercent = original.UnfreezeDamagePercent, FreezeCrystals = original.FreezeCrystals,
                crystalNum = original.crystalNum, crystalRot = original.crystalRot,
                crystalVariation = original.crystalVariation,
                debrisMinForce = original.debrisMinForce, debrisMaxForce = original.debrisMaxForce,
                debrisAngleVariance = original.debrisAngleVariance, vfxExplosion = original.vfxExplosion
            };
        }

        private static Projectile FreezingProjectile(GameActorFreezeEffect effect)
        {
            return new Projectile { AppliesFreeze = true, freezeEffect = effect };
        }

        private static FreezeEffectSource AssertSource(GameActorFreezeEffect effect, ushort pickup,
            byte kind, byte projectileKind, byte module, byte variant, byte component, string label)
        {
            FreezeEffectSource source;
            CheckResource(TryDescribeFreezeEffect(effect, out source), label + " described");
            CheckResource(source.pickup == pickup && source.kind == kind && source.projectileKind == projectileKind
                && source.module == module && source.variant == variant && source.component == component,
                label + " address");
            GameActorFreezeEffect resolved = ResolveFreezeEffect(source, 81f);
            CheckResource(resolved != null && resolved.effectIdentifier == effect.effectIdentifier,
                label + " resolved");
            return source;
        }

        private static GameActorHealthEffect RuntimeHealthClone(GameActorHealthEffect original)
        {
            GameActorFireEffect originalFire = original as GameActorFireEffect;
            GameActorHealthEffect copy;
            if (originalFire != null)
                copy = new GameActorFireEffect
                {
                    FlameVfx = originalFire.FlameVfx,
                    flameNumPerSquareUnit = originalFire.flameNumPerSquareUnit,
                    flameBuffer = originalFire.flameBuffer,
                    flameFpsVariation = originalFire.flameFpsVariation,
                    flameMoveChance = originalFire.flameMoveChance,
                    IsGreenFire = originalFire.IsGreenFire
                };
            else copy = new GameActorHealthEffect();
            copy.AffectsPlayers = original.AffectsPlayers;
            copy.AffectsEnemies = original.AffectsEnemies;
            copy.effectIdentifier = original.effectIdentifier;
            copy.resistanceType = original.resistanceType;
            copy.stackMode = original.stackMode;
            copy.duration = original.duration;
            copy.maxStackedDuration = original.maxStackedDuration;
            copy.AppliesTint = original.AppliesTint;
            copy.TintColor = original.TintColor;
            copy.AppliesDeathTint = original.AppliesDeathTint;
            copy.DeathTintColor = original.DeathTintColor;
            copy.AppliesOutlineTint = original.AppliesOutlineTint;
            copy.OutlineTintColor = original.OutlineTintColor;
            copy.OverheadVFX = original.OverheadVFX;
            copy.PlaysVFXOnActor = original.PlaysVFXOnActor;
            copy.DamagePerSecondToEnemies = original.DamagePerSecondToEnemies;
            copy.ignitesGoops = original.ignitesGoops;
            return copy;
        }

        private static FreezeEffectSource AssertHealthSource(GameActorHealthEffect effect, ushort pickup,
            byte kind, byte projectileKind, byte module, byte variant, byte component, string label)
        {
            FreezeEffectSource source;
            CheckResource(TryDescribeHealthEffect(effect, out source), label + " described");
            CheckResource(source.pickup == pickup && source.kind == kind && source.projectileKind == projectileKind
                && source.module == module && source.variant == variant && source.component == component,
                label + " address");
            CheckResource(ReferenceEquals(ResolveHealthEffect(source, effect is GameActorFireEffect), effect),
                label + " reference resolved");
            return source;
        }

        private static Gun ResourceGun(int pickup, Projectile projectile)
        {
            ProjectileModule module = new ProjectileModule();
            module.projectiles.Add(projectile);
            return new Gun { PickupObjectId = pickup, singleModule = module };
        }

        private static void DirectGunResources()
        {
            freezeEffectSources = null;
            PickupObjectDatabase database = PickupObjectDatabase.Instance = new PickupObjectDatabase();
            Gun bow = ResourceGun(200, null);
            Projectile arrow = new Projectile { name = "Arrow_Charmed", AppliesCharm = true,
                charmEffect = new GameActorCharmEffect { effectIdentifier = "charm", duration = 6f,
                    AffectsPlayers = false, OverheadVFX = new GameObject("charm overhead") } };
            bow.singleModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = new Projectile { name = "Arrow" } });
            bow.singleModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = arrow });
            database.items.Add(bow);
            string[] names = { "Cheese_Projectile_Crumb", "Cheese_Projectile_Wedge", "Cheese_Projectile_Wheel" };
            Gun gun = ResourceGun(626, null);
            gun.singleModule.projectiles.Clear();
            int[] copies = { 3, 2, 1 };
            foreach (int i in new[] { 0, 1, 2 })
            {
                Projectile prefab = new Projectile { name = names[i], AppliesCheese = true, cheeseEffect = new GameActorCheeseEffect
                    { CheeseAmount = 50f, CheeseGoopRadius = 6f, CheeseGoop = new object(),
                    CheeseCrystals = new List<GameObject> { new GameObject("cheese crystal") }, vfxExplosion = new GameObject("cheese burst"),
                    stackMode = GameActorEffect.EffectStackingMode.DarkSoulsAccumulate } };
                for (int j = 0; j < copies[i]; ++j) gun.singleModule.projectiles.Add(prefab);
            }
            database.items.Add(gun);
            FreezeEffectSource source;
            Projectile live = new Projectile { name = "Arrow_Charmed(Clone)004", PossibleSourceGun = bow, AppliesCharm = true,
                charmEffect = new GameActorCharmEffect { effectIdentifier = "charm", duration = 6f,
                    AffectsPlayers = false, OverheadVFX = arrow.charmEffect.OverheadVFX } };
            CheckResource(TryDescribeDirectGunStatus(live, live.charmEffect, out source) && source.pickup == 200
                && source.projectileKind == 2 && source.variant == 1 && ReferenceEquals(ResolveDirectGunStatus(source), arrow.charmEffect),
                "gun 200 cloned full-charge charm resolves authored charge variant 1");
            live.name = "Arrow(Clone)004";
            CheckResource(!TryDescribeDirectGunStatus(live, live.charmEffect, out source), "low bow charge cannot claim full-charge charm");
            live.name = "Arrow_Charmed(Clone)004"; live.charmEffect.duration = 3;
            CheckResource(!TryDescribeDirectGunStatus(live, live.charmEffect, out source), "unmatched charm definition not replaced");
            foreach (int index in new[] { 0, 3, 5 })
            {
                Projectile prefab = gun.singleModule.projectiles[index];
                live = new Projectile { name = prefab.name + "(Clone)", PossibleSourceGun = gun, AppliesCheese = true,
                    cheeseEffect = new GameActorCheeseEffect { CheeseAmount = 50f, CheeseGoopRadius = 6f, CheeseGoop = prefab.cheeseEffect.CheeseGoop,
                        CheeseCrystals = new List<GameObject>(prefab.cheeseEffect.CheeseCrystals), vfxExplosion = prefab.cheeseEffect.vfxExplosion,
                        stackMode = GameActorEffect.EffectStackingMode.DarkSoulsAccumulate } };
                CheckResource(TryDescribeDirectGunStatus(live, live.cheeseEffect, out source) && source.pickup == 626
                    && source.projectileKind == 1 && source.variant == index && ReferenceEquals(ResolveDirectGunStatus(source), prefab.cheeseEffect),
                    "gun 626 clone resolves its own cheese variant " + index);
                live.cheeseEffect.CheeseAmount = 75f;
                CheckResource(!TryDescribeDirectGunStatus(live, live.cheeseEffect, out source), "unmapped cheese potency not replaced " + index);
                live.cheeseEffect.CheeseAmount = 50f; live.cheeseEffect.CheeseCrystals.Clear();
                CheckResource(!TryDescribeDirectGunStatus(live, live.cheeseEffect, out source), "different cheese resource not replaced " + index);
                live.cheeseEffect.CheeseCrystals = prefab.cheeseEffect.CheeseCrystals;
                live.cheeseEffect.crystalRot++;
                CheckResource(!TryDescribeDirectGunStatus(live, live.cheeseEffect, out source), "shared cheese crystals with a different rotation stay native " + index);
            }
        }

        private static void HealthResourceCases()
        {
            freezeEffectSources = null;
            PickupObjectDatabase database = new PickupObjectDatabase();
            PickupObjectDatabase.Instance = database;
            GameActorHealthEffect poison = new GameActorHealthEffect
                { effectIdentifier = "poison", DamagePerSecondToEnemies = 3f, duration = 2.5f };
            GameActorFireEffect fire = new GameActorFireEffect
                { effectIdentifier = "fire", DamagePerSecondToEnemies = 4f, duration = 4f,
                    OverheadVFX = new GameObject("fire overhead"),
                    FlameVfx = new List<GameObject> { new GameObject("flame one"), new GameObject("flame two") } };
            GameActorHealthEffect chaosPoison = RuntimeHealthClone(poison);
            chaosPoison.DamagePerSecondToEnemies = 5f;
            chaosPoison.duration = 10f;
            GameActorFireEffect chaosFire = (GameActorFireEffect)RuntimeHealthClone(fire);
            GameActorHealthEffect gunPoison = RuntimeHealthClone(poison);
            GameActorFireEffect gunFire = (GameActorFireEffect)RuntimeHealthClone(fire);
            gunFire.AffectsPlayers = false;
            gunFire.resistanceType = EffectResistanceType.Fire;
            GameActorHealthEffect synergyPoison = RuntimeHealthClone(poison);
            synergyPoison.DamagePerSecondToEnemies = 10f;
            synergyPoison.duration = 5f;
            synergyPoison.resistanceType = EffectResistanceType.None;
            GameActorFireEffect synergyFire = (GameActorFireEffect)RuntimeHealthClone(fire);
            synergyFire.AffectsPlayers = true;
            synergyFire.resistanceType = EffectResistanceType.None;
            GameActorFireEffect greenFire = (GameActorFireEffect)RuntimeHealthClone(gunFire);
            greenFire.effectIdentifier = "green_fire";
            greenFire.duration = 120f;
            greenFire.IsGreenFire = true;
            greenFire.AppliesTint = true;
            greenFire.TintColor = new Color(0f, 1f, 0f, 1f);
            greenFire.FlameVfx = new List<GameObject> { new GameObject("green flame one"), new GameObject("green flame two") };
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 204,
                AppliesDamageOverTime = true, HealthModifierEffect = poison });
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 295,
                AppliesFire = true, FireModifierEffect = fire });
            database.items.Add(new ChaosBulletsItem { PickupObjectId = 569,
                PoisonModifierWeight = 1f, HealthModifierEffect = chaosPoison,
                BurnModifierWeight = 1f, FireModifierEffect = chaosFire });
            database.items.Add(new ChaosBulletsItem { PickupObjectId = 60004,
                HealthModifierEffect = new GameActorHealthEffect { effectIdentifier = "inactive chaos poison" },
                FireModifierEffect = new GameActorFireEffect { effectIdentifier = "inactive chaos fire" } });
            database.items.Add(ResourceGun(207, new Projectile { AppliesPoison = true, healthEffect = gunPoison }));
            database.items.Add(ResourceGun(336, new Projectile { AppliesFire = true, fireEffect = gunFire }));
            database.items.Add(ResourceGun(722, new Projectile { AppliesFire = true, fireEffect = greenFire }));
            Projectile poisonSynergyProjectile = new Projectile();
            poisonSynergyProjectile.components.Add(new ModifyProjectileSynergyProcessor());
            poisonSynergyProjectile.components.Add(new ModifyProjectileSynergyProcessor
                { AddsPoison = true, PoisonEffect = synergyPoison });
            database.items.Add(ResourceGun(333, poisonSynergyProjectile));
            Projectile fireSynergyProjectile = new Projectile();
            fireSynergyProjectile.components.Add(new ModifyProjectileSynergyProcessor());
            fireSynergyProjectile.components.Add(new ModifyBeamSynergyProcessor());
            fireSynergyProjectile.components.Add(new ModifyProjectileSynergyProcessor());
            fireSynergyProjectile.components.Add(new ModifyProjectileSynergyProcessor
                { AddsFire = true, FireEffect = synergyFire });
            database.items.Add(ResourceGun(598, fireSynergyProjectile));
            GameActorFreezeEffect sameAddressFreeze = AuthoredFreeze("same-address", 50f);
            GameActorHealthEffect sameAddressPoison = new GameActorHealthEffect
                { effectIdentifier = "same-address", DamagePerSecondToEnemies = 7f };
            GameActorFireEffect sameAddressFire = new GameActorFireEffect
                { effectIdentifier = "same-address", DamagePerSecondToEnemies = 7f };
            Gun mixedGun = ResourceGun(60000, new Projectile
            {
                AppliesFreeze = true, freezeEffect = sameAddressFreeze,
                AppliesPoison = true, healthEffect = sameAddressPoison,
                AppliesFire = true, fireEffect = sameAddressFire
            });
            database.items.Add(mixedGun);
            GameActorHealthEffect chargedPoison = new GameActorHealthEffect { effectIdentifier = "charged poison" };
            GameActorFireEffect chargedFire = new GameActorFireEffect { effectIdentifier = "charged fire" };
            mixedGun.singleModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile());
            mixedGun.singleModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile
            {
                Projectile = new Projectile { AppliesPoison = true, healthEffect = chargedPoison,
                    AppliesFire = true, fireEffect = chargedFire }
            });
            GameActorHealthEffect inactivePoison = new GameActorHealthEffect { effectIdentifier = "inactive poison" };
            GameActorFireEffect inactiveFire = new GameActorFireEffect { effectIdentifier = "inactive fire" };
            Projectile inactiveProjectile = new Projectile { healthEffect = inactivePoison, fireEffect = inactiveFire };
            inactiveProjectile.components.Add(new ModifyProjectileSynergyProcessor
                { PoisonEffect = inactivePoison, FireEffect = inactiveFire });
            database.items.Add(ResourceGun(60001, inactiveProjectile));
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 60002,
                HealthModifierEffect = inactivePoison, FireModifierEffect = inactiveFire });
            database.items.Add(new ChaosBulletsItem { PickupObjectId = 60003,
                HealthModifierEffect = inactivePoison, FireModifierEffect = inactiveFire });
            FreezeEffectSource source;
            CheckResource(TryDescribeHealthEffect(poison, out source) && source.pickup == 204 && source.kind == 3,
                "health bullet source described");
            CheckResource(ReferenceEquals(ResolveHealthEffect(source, false), poison), "health returns original reference");
            CheckResource(ResolveHealthEffect(source, true) == null, "health address cannot resolve fire");
            CheckResource(TryDescribeHealthEffect(fire, out source) && source.pickup == 295 && source.kind == 3,
                "fire bullet source described");
            CheckResource(ReferenceEquals(ResolveHealthEffect(source, true), fire), "fire returns original reference");
            CheckResource(ReferenceEquals(ResolveHealthEffect(source, true), fire), "fire repeated resolve shares reference");
            CheckResource(ResolveHealthEffect(source, false) == null, "fire inheritance cannot resolve health");
            FreezeEffectSource fireSource = source;
            AssertHealthSource(poison, 204, 3, 0, 0, 0, 0, "bullet poison");
            AssertHealthSource(fire, 295, 3, 0, 0, 0, 0, "bullet fire");
            FreezeEffectSource chaosPoisonSource = AssertHealthSource(chaosPoison, 569, 4, 0, 0, 0, 0, "chaos poison");
            AssertHealthSource(chaosFire, 569, 4, 0, 0, 0, 0, "chaos fire");
            AssertHealthSource(gunPoison, 207, 0, 1, 0, 0, 0, "gun poison");
            AssertHealthSource(gunFire, 336, 0, 1, 0, 0, 0, "gun fire");
            AssertHealthSource(greenFire, 722, 0, 1, 0, 0, 0, "green gun fire");
            AssertHealthSource(synergyPoison, 333, 1, 1, 0, 0, 1, "indexed poison synergy");
            AssertHealthSource(synergyFire, 598, 1, 1, 0, 0, 2, "indexed fire synergy");
            FreezeEffectSource mixedSource = AssertSource(sameAddressFreeze, 60000, 0, 1, 0, 0, 0, "mixed address freeze");
            AssertHealthSource(sameAddressPoison, 60000, 0, 1, 0, 0, 0, "mixed address poison");
            AssertHealthSource(sameAddressFire, 60000, 0, 1, 0, 0, 0, "mixed address fire");
            AssertHealthSource(chargedPoison, 60000, 0, 2, 0, 1, 0, "charged poison");
            AssertHealthSource(chargedFire, 60000, 0, 2, 0, 1, 0, "charged fire");
            CheckResource(ResolveFreezeEffect(fireSource, 10f) == null, "fire does not resolve as freeze");
            CheckResource(!TryDescribeHealthEffect(null, out source), "null health effect unknown");
            CheckResource(!TryDescribeHealthEffect(inactivePoison, out source), "inactive poison fields excluded");
            CheckResource(!TryDescribeHealthEffect(inactiveFire, out source), "inactive fire fields excluded");
            CheckResource(!TryDescribeHealthEffect(((ChaosBulletsItem)database.items[3]).HealthModifierEffect, out source),
                "zero-weight chaos poison excluded");
            CheckResource(!TryDescribeHealthEffect(((ChaosBulletsItem)database.items[3]).FireModifierEffect, out source),
                "zero-weight chaos fire excluded");
            CheckResource(freezeEffectSources.Count == 14, "health reachable candidates only");
            CheckResource(TryDescribeHealthEffect(RuntimeHealthClone(gunFire), out source)
                && source.pickup == 336, "fire clone preserves player and resistance differences");
            CheckResource(TryDescribeHealthEffect(RuntimeHealthClone(chaosPoison), out source)
                && SameFreezeEffectSource(source, chaosPoisonSource), "same id poison preserves dps and duration");
            CheckResource(TryDescribeHealthEffect(RuntimeHealthClone(synergyPoison), out source)
                && source.pickup == 333 && source.kind == 1, "same id synergy poison keeps 10 dps 5 seconds");
            CheckResource(TryDescribeHealthEffect(RuntimeHealthClone(sameAddressFire), out source)
                && SameFreezeEffectSource(source, mixedSource), "same id same base configuration keeps fire type");
            CheckResource(ReferenceEquals(ResolveHealthEffect(source, true), sameAddressFire), "same address fire skips health entry");
            GameActorFireEffect greenClone = (GameActorFireEffect)RuntimeHealthClone(greenFire);
            greenClone.FlameVfx = new List<GameObject>(greenFire.FlameVfx);
            CheckResource(TryDescribeHealthEffect(greenClone, out source) && source.pickup == 722,
                "green fire clone keeps ordered native references");
            GameActorFireEffect restoredGreen = ResolveHealthEffect(source, true) as GameActorFireEffect;
            CheckResource(restoredGreen != null && ReferenceEquals(restoredGreen.FlameVfx, greenFire.FlameVfx)
                && restoredGreen.IsGreenFire && restoredGreen.duration == 120f
                && restoredGreen.DamagePerSecondToEnemies == 4f && restoredGreen.TintColor.g == 1f,
                "green fire resources tint and gameplay preserved");
            Action<GameActorHealthEffect>[] healthChanges = {
                effect => effect.AffectsPlayers = !effect.AffectsPlayers,
                effect => effect.AffectsEnemies = !effect.AffectsEnemies,
                effect => effect.effectIdentifier = "unregistered health",
                effect => effect.resistanceType = EffectResistanceType.Freeze,
                effect => effect.stackMode = GameActorEffect.EffectStackingMode.Stack,
                effect => effect.duration += 0.25f, effect => effect.maxStackedDuration += 0.25f,
                effect => effect.AppliesTint = !effect.AppliesTint,
                effect => effect.TintColor.r += 0.01f,
                effect => effect.AppliesDeathTint = !effect.AppliesDeathTint,
                effect => effect.DeathTintColor.g += 0.01f,
                effect => effect.AppliesOutlineTint = !effect.AppliesOutlineTint,
                effect => effect.OutlineTintColor.a += 0.01f,
                effect => effect.OverheadVFX = new GameObject("unregistered overhead"),
                effect => effect.PlaysVFXOnActor = !effect.PlaysVFXOnActor,
                effect => effect.DamagePerSecondToEnemies += 1f,
                effect => effect.ignitesGoops = !effect.ignitesGoops
            };
            for (int index = 0; index < healthChanges.Length; index++)
            {
                GameActorHealthEffect different = RuntimeHealthClone(poison);
                healthChanges[index](different);
                CheckResource(!TryDescribeHealthEffect(different, out source), "health static mismatch " + index + " rejected");
                different = RuntimeHealthClone(fire);
                healthChanges[index](different);
                CheckResource(!TryDescribeHealthEffect(different, out source), "fire base mismatch " + index + " rejected");
            }
            Action<GameActorFireEffect>[] fireChanges = {
                effect => effect.FlameVfx = null,
                effect => effect.FlameVfx = new List<GameObject> { fire.FlameVfx[0] },
                effect => effect.FlameVfx = new List<GameObject> { fire.FlameVfx[1], fire.FlameVfx[0] },
                effect => effect.FlameVfx = new List<GameObject> { new GameObject("flame one"), fire.FlameVfx[1] },
                effect => effect.flameNumPerSquareUnit++,
                effect => effect.flameBuffer.x += 0.01f,
                effect => effect.flameBuffer.y += 0.01f,
                effect => effect.flameFpsVariation += 0.01f,
                effect => effect.flameMoveChance += 0.01f,
                effect => effect.IsGreenFire = !effect.IsGreenFire
            };
            for (int index = 0; index < fireChanges.Length; index++)
            {
                GameActorFireEffect different = (GameActorFireEffect)RuntimeHealthClone(fire);
                fireChanges[index](different);
                CheckResource(!TryDescribeHealthEffect(different, out source), "fire static mismatch " + index + " rejected");
            }
            System.Reflection.BindingFlags privateFields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo particleTimer = typeof(GameActorFireEffect).GetField("m_particleTimer", privateFields);
            System.Reflection.FieldInfo emberCounter = typeof(GameActorFireEffect).GetField("m_emberCounter", privateFields);
            particleTimer.SetValue(fire, 0.375f);
            emberCounter.SetValue(fire, 0.625f);
            GameActorFireEffect runtimeFireClone = (GameActorFireEffect)RuntimeHealthClone(fire);
            runtimeFireClone.FlameVfx = new List<GameObject>(fire.FlameVfx);
            CheckResource(TryDescribeHealthEffect(runtimeFireClone, out source) && SameFreezeEffectSource(source, fireSource),
                "fire private runtime state ignored for source matching");
            GameActorHealthEffect resolvedFire = ResolveHealthEffect(source, true);
            CheckResource(ReferenceEquals(resolvedFire, fire) && (float)particleTimer.GetValue(resolvedFire) == 0.375f
                && (float)emberCounter.GetValue(resolvedFire) == 0.625f, "fire resolve preserves shared runtime timers");
            int candidateCount = freezeEffectSources.Count;
            bool clonesMatched = true;
            for (int index = 0; index < 1000; index++)
                clonesMatched &= TryDescribeHealthEffect(RuntimeHealthClone(chaosPoison), out source);
            CheckResource(clonesMatched && freezeEffectSources.Count == candidateCount, "health clones do not grow candidates");
            CheckResource(poison.DamagePerSecondToEnemies == 3f && poison.duration == 2.5f
                && chaosPoison.DamagePerSecondToEnemies == 5f && chaosPoison.duration == 10f
                && fire.DamagePerSecondToEnemies == 4f && fire.duration == 4f, "health and fire templates remain unchanged");
            CheckResource(database.reads == 1, "health database enumerated once");
        }

        public static int Main()
        {
            GameActorFreezeEffect cold = AuthoredFreeze("cold45", 30f);
            FreezeEffectSource source;
            CheckResource(!TryDescribeFreezeEffect(cold, out source), "missing DB returns unknown");
            CheckResource(freezeEffectSources == null, "missing DB does not freeze empty table");
            PickupObjectDatabase database = new PickupObjectDatabase();
            PickupObjectDatabase.Instance = database;
            Gun gun = new Gun { PickupObjectId = 223, RawSourceVolley = new ProjectileVolleyData(), alternateVolley = new ProjectileVolleyData() };
            ProjectileModule normal = new ProjectileModule();
            normal.projectiles.Add(null);
            normal.projectiles.Add(FreezingProjectile(cold));
            gun.RawSourceVolley.projectiles.Add(normal);
            gun.RawSourceVolley.projectiles.Add(null);
            GameActorFreezeEffect finalEffect = AuthoredFreeze("final", 41f);
            normal.finalProjectile = FreezingProjectile(finalEffect);
            GameActorFreezeEffect chargeEffect = AuthoredFreeze("charge", 200f);
            Projectile charge = new Projectile();
            charge.components.Add(new ModifyProjectileSynergyProcessor());
            charge.components.Add(new ModifyProjectileSynergyProcessor { AddsFreeze = true, FreezeEffect = chargeEffect });
            normal.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = null });
            normal.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = charge });
            GameActorFreezeEffect beamEffect = AuthoredFreeze("beam", 25f);
            Projectile beam = new Projectile();
            beam.components.Add(new ModifyBeamSynergyProcessor());
            beam.components.Add(new ModifyBeamSynergyProcessor { AddsFreezeEffect = true, FreezeEffect = beamEffect });
            ProjectileModule alternate = new ProjectileModule();
            alternate.projectiles.Add(beam);
            gun.alternateVolley.projectiles.Add(alternate);
            GameActorFreezeEffect finalVolleyEffect = AuthoredFreeze("final-volley", 66f);
            ProjectileModule finalModule = new ProjectileModule();
            finalModule.projectiles.Add(FreezingProjectile(finalVolleyEffect));
            normal.finalVolley = new ProjectileVolleyData();
            normal.finalVolley.projectiles.Add(finalModule);
            GameActorFreezeEffect alternateFinalEffect = AuthoredFreeze("alternate-final-volley", 72f);
            ProjectileModule alternateFinal = new ProjectileModule();
            alternateFinal.projectiles.Add(FreezingProjectile(alternateFinalEffect));
            alternate.finalVolley = new ProjectileVolleyData();
            alternate.finalVolley.projectiles.Add(alternateFinal);
            GameActorFreezeEffect singleEffect = AuthoredFreeze("single", 38f);
            ProjectileModule singleModule = new ProjectileModule();
            singleModule.projectiles.Add(FreezingProjectile(singleEffect));
            Gun singleGun = new Gun { PickupObjectId = 7, singleModule = singleModule };
            GameActorFreezeEffect inactiveEffect = AuthoredFreeze("inactive", 9f);
            singleModule.projectiles.Add(new Projectile { freezeEffect = inactiveEffect });
            GameActorFreezeEffect bulletEffect = RuntimeClone(cold);
            bulletEffect.FreezeAmount = 33f;
            GameActorFreezeEffect chaosEffect = RuntimeClone(cold);
            chaosEffect.FreezeAmount = 150f;
            GameActorFreezeEffect iounEffect = RuntimeClone(cold);
            iounEffect.FreezeAmount = 30f;
            GameActorFreezeEffect glacierEffect = RuntimeClone(cold);
            glacierEffect.FreezeAmount = 55f;
            glacierEffect.duration = 10f;
            Projectile glacier = new Projectile();
            glacier.components.Add(new ExplosiveModifier { explosionData = new ExplosionData
                { doDamage = true, isFreezeExplosion = true, freezeEffect = glacierEffect } });
            ProjectileModule glacierModule = new ProjectileModule();
            glacierModule.projectiles.Add(glacier);
            Gun glacierGun = new Gun { PickupObjectId = 130, singleModule = glacierModule };
            GameActorFreezeEffect lawgiverEffect = RuntimeClone(cold);
            lawgiverEffect.FreezeAmount = 101f;
            lawgiverEffect.duration = 12f;
            Projectile lawgiver = new Projectile();
            lawgiver.components.Add(new ExplosiveModifier { explosionData = new ExplosionData
                { doDamage = false, isFreezeExplosion = true, freezeEffect = lawgiverEffect } });
            ProjectileModule lawgiverModule = new ProjectileModule();
            lawgiverModule.projectiles.Add(new Projectile());
            lawgiverModule.finalVolley = new ProjectileVolleyData();
            ProjectileModule lawgiverFinal = new ProjectileModule();
            lawgiverFinal.projectiles.Add(new Projectile());
            lawgiverFinal.projectiles.Add(new Projectile());
            lawgiverFinal.projectiles.Add(lawgiver);
            lawgiverModule.finalVolley.projectiles.Add(lawgiverFinal);
            Gun lawgiverGun = new Gun { PickupObjectId = 184, singleModule = lawgiverModule };
            GameActorFreezeEffect chamberEffect = RuntimeClone(glacierEffect);
            chamberEffect.FreezeAmount = 70f;
            Projectile chamber = new Projectile();
            chamber.components.Add(new ExplosiveModifier { explosionData = new ExplosionData
                { doDamage = true, isFreezeExplosion = true, freezeEffect = chamberEffect } });
            ProjectileModule chamberModule = new ProjectileModule();
            chamberModule.projectiles.Add(chamber);
            Gun chamberGun = new Gun { PickupObjectId = 659, singleModule = chamberModule };
            GameActorFreezeEffect disabledExplosionEffect = AuthoredFreeze("disabled-explosion", 35f);
            GameActorFreezeEffect unmarkedExplosionEffect = AuthoredFreeze("unmarked-explosion", 45f);
            GameActorFreezeEffect indexedExplosionEffect = AuthoredFreeze("indexed-explosion", 65f);
            Projectile indexedExplosion = new Projectile();
            indexedExplosion.components.Add(new ExplosiveModifier { doExplosion = false,
                explosionData = new ExplosionData { isFreezeExplosion = true, freezeEffect = disabledExplosionEffect } });
            indexedExplosion.components.Add(new ModifyProjectileSynergyProcessor());
            indexedExplosion.components.Add(new ExplosiveModifier { explosionData = new ExplosionData
                { doDamage = true, isFreezeExplosion = false, freezeEffect = unmarkedExplosionEffect } });
            indexedExplosion.components.Add(new ExplosiveModifier());
            indexedExplosion.components.Add(new ExplosiveModifier { explosionData = new ExplosionData
                { isFreezeExplosion = true } });
            indexedExplosion.components.Add(new ExplosiveModifier { explosionData = new ExplosionData
                { doDamage = true, isFreezeExplosion = true, freezeEffect = indexedExplosionEffect } });
            singleModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = indexedExplosion });
            database.items.Add(null);
            database.items.Add(gun);
            database.items.Add(singleGun);
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 278, AppliesFreeze = true, FreezeModifierEffect = bulletEffect });
            database.items.Add(new ChaosBulletsItem { PickupObjectId = 569, FreezeModifierEffect = chaosEffect });
            database.items.Add(new IounStoneOrbitalItem { PickupObjectId = 264, Identifier = IounStoneOrbitalItem.IounStoneIdentifier.CLEAR, DefaultFreezeEffect = iounEffect });
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 10, FreezeModifierEffect = inactiveEffect });
            database.items.Add(new IounStoneOrbitalItem { PickupObjectId = 11, DefaultFreezeEffect = inactiveEffect });
            database.items.Add(glacierGun);
            database.items.Add(lawgiverGun);
            database.items.Add(chamberGun);
            FreezeEffectSource coldSource = AssertSource(cold, 223, 0, 1, 0, 1, 0, "gun normal");
            AssertSource(finalEffect, 223, 0, 1, 0, 2, 0, "gun final projectile");
            AssertSource(chargeEffect, 223, 1, 2, 0, 1, 1, "charged synergy component");
            AssertSource(beamEffect, 223, 2, 1, 2, 0, 1, "alternate beam component");
            AssertSource(finalVolleyEffect, 223, 0, 1, 3, 0, 0, "raw final volley");
            AssertSource(alternateFinalEffect, 223, 0, 1, 4, 0, 0, "alternate final volley");
            AssertSource(singleEffect, 7, 0, 1, 0, 0, 0, "single module");
            FreezeEffectSource bulletSource = AssertSource(bulletEffect, 278, 3, 0, 0, 0, 0, "bullet item");
            AssertSource(chaosEffect, 569, 4, 0, 0, 0, 0, "chaos item");
            AssertSource(iounEffect, 264, 5, 0, 0, 0, 0, "clear ioun");
            FreezeEffectSource glacierSource = AssertSource(glacierEffect, 130, 6, 1, 0, 0, 0, "glacier explosion");
            FreezeEffectSource lawgiverSource = AssertSource(lawgiverEffect, 184, 6, 1, 1, 2, 0, "lawgiver pure freeze final volley");
            FreezeEffectSource chamberSource = AssertSource(chamberEffect, 659, 6, 1, 0, 0, 0, "chamber explosion fixture");
            FreezeEffectSource indexedSource = AssertSource(indexedExplosionEffect, 7, 6, 2, 0, 0, 4, "charged explosive component");
            CheckResource(!TryDescribeFreezeEffect(disabledExplosionEffect, out source), "disabled explosion is not a producer");
            CheckResource(!TryDescribeFreezeEffect(unmarkedExplosionEffect, out source), "unmarked explosion field is not a producer");
            CheckResource(!TryDescribeFreezeEffect(inactiveEffect, out source), "inactive fields are not producers");
            CheckResource(!TryDescribeFreezeEffect(null, out source), "null effect is unknown");
            CheckResource(!TryDescribeFreezeEffect(AuthoredFreeze("unknown", 30f), out source), "unknown does not fall back to cold45");
            int candidateCount = freezeEffectSources.Count;
            CheckResource(candidateCount == 14, "only reachable source entries collected");
            FreezeEffectSource[] explosionSources = { glacierSource, lawgiverSource, chamberSource, indexedSource };
            GameActorFreezeEffect[] explosionEffects = { glacierEffect, lawgiverEffect, chamberEffect, indexedExplosionEffect };
            float[] explosionAmounts = { 55f, 101f, 70f, 65f };
            for (int index = 0; index < explosionSources.Length; index++)
            {
                GameActorFreezeEffect template = explosionEffects[index];
                GameActorFreezeEffect restored = ResolveFreezeEffect(explosionSources[index], 90f + index);
                CheckResource(restored != null && !ReferenceEquals(restored, template)
                    && restored.FreezeAmount == 90f + index, "explosive resolve returns new actual amount " + index);
                CheckResource(template.FreezeAmount == explosionAmounts[index], "explosive source amount preserved " + index);
                CheckResource(restored != null && SameFreezeEffectConfiguration(restored, template),
                    "explosive static configuration retained " + index);
                CheckResource(restored != null && ReferenceEquals(restored.FreezeCrystals, template.FreezeCrystals)
                    && ReferenceEquals(restored.vfxExplosion, template.vfxExplosion)
                    && ReferenceEquals(restored.OverheadVFX, template.OverheadVFX), "explosive resource references retained " + index);
                GameActorFreezeEffect explosionClone = RuntimeClone(template);
                explosionClone.FreezeAmount = 222f;
                explosionClone.FreezeCrystals = new List<GameObject>(template.FreezeCrystals);
                bool described = TryDescribeFreezeEffect(explosionClone, out source);
                GameActorFreezeEffect cloneRestored = described ? ResolveFreezeEffect(source, explosionClone.FreezeAmount) : null;
                CheckResource(cloneRestored != null && source.kind == 6 && cloneRestored.FreezeAmount == 222f
                    && SameFreezeEffectConfiguration(cloneRestored, template), "explosive runtime clone matches static resources " + index);
            }
            GameActorFreezeEffect lawgiverClone = RuntimeClone(lawgiverEffect);
            lawgiverClone.FreezeAmount = 180f;
            CheckResource(TryDescribeFreezeEffect(lawgiverClone, out source) && source.kind == 6
                && source.pickup == 184 && source.projectileKind == 1 && source.module == 1 && source.variant == 2
                && source.component == 0, "lawgiver clone keeps duration 12 source");
            GameActorFreezeEffect lawgiverRestored = ResolveFreezeEffect(source, lawgiverClone.FreezeAmount);
            CheckResource(lawgiverRestored != null && lawgiverRestored.duration == 12f && lawgiverRestored.FreezeAmount == 180f
                && ReferenceEquals(lawgiverRestored.FreezeCrystals, lawgiverEffect.FreezeCrystals)
                && ReferenceEquals(lawgiverRestored.vfxExplosion, lawgiverEffect.vfxExplosion)
                && ReferenceEquals(lawgiverRestored.OverheadVFX, lawgiverEffect.OverheadVFX), "lawgiver clone restores duration 12 and source resources");
            CheckResource(lawgiverEffect.duration == 12f && lawgiverEffect.FreezeAmount == 101f
                && glacierEffect.duration == 10f && glacierEffect.FreezeAmount == 55f,
                "duration 12 and 10 source templates unchanged");
            GameActorFreezeEffect defaultExplosion = RuntimeClone(cold);
            defaultExplosion.FreezeAmount = 120f;
            CheckResource(TryDescribeFreezeEffect(defaultExplosion, out source) && source.kind == 0
                && source.pickup == coldSource.pickup, "default ice explosion uses existing equivalent source");
            GameActorFreezeEffect defaultRestored = ResolveFreezeEffect(source, 120f);
            CheckResource(defaultRestored != null && defaultRestored.FreezeAmount == 120f
                && ReferenceEquals(defaultRestored.FreezeCrystals, cold.FreezeCrystals)
                && ReferenceEquals(defaultRestored.vfxExplosion, cold.vfxExplosion)
                && ReferenceEquals(defaultRestored.OverheadVFX, cold.OverheadVFX), "default ice explosion restores shared resources");
            GameActorFreezeEffect unknownExplosion = RuntimeClone(glacierEffect);
            unknownExplosion.vfxExplosion = new GameObject("UnregisteredExplosion");
            CheckResource(!TryDescribeFreezeEffect(unknownExplosion, out source), "unknown explosive resource is not substituted");
            GameActorFreezeEffect copy = ResolveFreezeEffect(coldSource, 91f);
            CheckResource(copy != null && !ReferenceEquals(copy, cold) && copy.FreezeAmount == 91f,
                "resolve returns distinct copy with actual amount");
            CheckResource(cold.FreezeAmount == 30f, "shared source amount preserved");
            CheckResource(ReferenceEquals(copy.FreezeCrystals, cold.FreezeCrystals), "ordered crystals list retained");
            CheckResource(ReferenceEquals(copy.vfxExplosion, cold.vfxExplosion), "explosion resource retained");
            CheckResource(ReferenceEquals(copy.OverheadVFX, cold.OverheadVFX), "overhead resource retained");
            CheckResource(copy.AffectsPlayers == false && copy.AffectsEnemies && copy.resistanceType == EffectResistanceType.Freeze
                && copy.stackMode == GameActorEffect.EffectStackingMode.DarkSoulsAccumulate && copy.duration == 7f
                && copy.maxStackedDuration == 13f && copy.UnfreezeDamagePercent == 0.3333f, "gameplay scalar configuration retained");
            CheckResource(copy.AppliesTint && copy.AppliesDeathTint && copy.AppliesOutlineTint && copy.PlaysVFXOnActor
                && copy.TintColor.r == 0.1f && copy.TintColor.g == 0.2f && copy.TintColor.b == 0.3f && copy.TintColor.a == 0.4f
                && copy.DeathTintColor.r == 0.5f && copy.DeathTintColor.g == 0.6f && copy.DeathTintColor.b == 0.7f && copy.DeathTintColor.a == 0.8f
                && copy.OutlineTintColor.r == 0.9f && copy.OutlineTintColor.g == 0.8f && copy.OutlineTintColor.b == 0.7f && copy.OutlineTintColor.a == 0.6f,
                "tint configuration retained");
            CheckResource(copy.crystalNum == 6 && copy.crystalRot == 9 && copy.crystalVariation.x == 0.11f
                && copy.crystalVariation.y == 0.12f && copy.debrisMinForce == 3 && copy.debrisMaxForce == 7
                && copy.debrisAngleVariance == 17f, "crystal and debris configuration retained");
            GameActorFreezeEffect second = ResolveFreezeEffect(coldSource, 92f);
            CheckResource(!ReferenceEquals(second, copy) && copy.FreezeAmount == 91f, "successive resolves remain independent");
            GameActorFreezeEffect dynamicClone = RuntimeClone(cold);
            dynamicClone.FreezeAmount = 123f;
            dynamicClone.FreezeCrystals = new List<GameObject>(cold.FreezeCrystals);
            CheckResource(TryDescribeFreezeEffect(dynamicClone, out source) && source.pickup == 223,
                "clone amount ignored with ordered shared resources");
            bulletEffect.FreezeAmount = 48f;
            CheckResource(TryDescribeFreezeEffect(bulletEffect, out source) && source.pickup == 278,
                "native shared amount mutation still describes item");
            GameActorFreezeEffect bulletCopy = ResolveFreezeEffect(bulletSource, 19f);
            CheckResource(bulletCopy.FreezeAmount == 19f && bulletEffect.FreezeAmount == 48f,
                "host amount overrides current shared amount without mutation");
            Action<GameActorFreezeEffect>[] changes = {
                effect => effect.AffectsPlayers = true, effect => effect.AffectsEnemies = false,
                effect => effect.effectIdentifier = "other", effect => effect.resistanceType = EffectResistanceType.Fire,
                effect => effect.stackMode = GameActorEffect.EffectStackingMode.Stack,
                effect => effect.duration += 1f, effect => effect.maxStackedDuration += 1f,
                effect => effect.AppliesTint = false, effect => effect.TintColor.r += 0.001f,
                effect => effect.AppliesDeathTint = false, effect => effect.DeathTintColor.g += 0.001f,
                effect => effect.AppliesOutlineTint = false, effect => effect.OutlineTintColor.a += 0.001f,
                effect => effect.OverheadVFX = new GameObject("Overhead"), effect => effect.PlaysVFXOnActor = false,
                effect => effect.UnfreezeDamagePercent += 0.1f,
                effect => effect.FreezeCrystals = null,
                effect => effect.FreezeCrystals = new List<GameObject> { cold.FreezeCrystals[0] },
                effect => effect.FreezeCrystals = new List<GameObject> { cold.FreezeCrystals[1], cold.FreezeCrystals[0], cold.FreezeCrystals[2] },
                effect => effect.FreezeCrystals = new List<GameObject> { new GameObject("Tilt"), cold.FreezeCrystals[1], cold.FreezeCrystals[2] },
                effect => effect.crystalNum++, effect => effect.crystalRot++,
                effect => effect.crystalVariation.x += 0.01f, effect => effect.crystalVariation.y += 0.01f,
                effect => effect.debrisMinForce++, effect => effect.debrisMaxForce++,
                effect => effect.debrisAngleVariance += 1f, effect => effect.vfxExplosion = new GameObject("FrozenBurst")
            };
            for (int index = 0; index < changes.Length; index++)
            {
                GameActorFreezeEffect different = RuntimeClone(cold);
                changes[index](different);
                CheckResource(!TryDescribeFreezeEffect(different, out source), "static mismatch " + index + " rejected");
            }
            for (int index = 0; index < 6; index++)
            {
                FreezeEffectSource invalid = coldSource;
                switch (index)
                {
                    case 0: invalid.pickup = 65535; break;
                    case 1: invalid.kind = 7; break;
                    case 2: invalid.projectileKind = 0; break;
                    case 3: invalid.module = 255; break;
                    case 4: invalid.variant = 255; break;
                    case 5: invalid.component = 255; break;
                }
                CheckResource(ResolveFreezeEffect(invalid, 30f) == null, "unknown address field " + index + " rejected");
            }
            bool allClonesMatched = true;
            for (int index = 0; index < 1000; index++)
            {
                GameActorFreezeEffect ephemeral = RuntimeClone(cold);
                ephemeral.FreezeAmount = index;
                allClonesMatched &= TryDescribeFreezeEffect(ephemeral, out source);
            }
            CheckResource(allClonesMatched, "ephemeral clones all describe");
            CheckResource(freezeEffectSources.Count == candidateCount, "ephemeral clones do not grow source table");
            CheckResource(database.reads == 1, "loaded database enumerated only once");
            HealthResourceCases();
            DirectGunResources();
            Console.WriteLine("FREEZE-RESOURCES checks=" + resourceChecks + " failures=" + resourceFailures);
            return resourceFailures == 0 ? 0 : 1;
        }
    }
}
