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
public class Projectile
{
    public bool AppliesFreeze;
    public GameActorFreezeEffect freezeEffect;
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
    public bool AddsFreeze;
    public GameActorFreezeEffect FreezeEffect;
}
public class ModifyBeamSynergyProcessor
{
    public bool AddsFreezeEffect;
    public GameActorFreezeEffect FreezeEffect;
}
public class BulletStatusEffectItem : PickupObject
{
    public bool AppliesFreeze;
    public GameActorFreezeEffect FreezeModifierEffect;
}
public class ChaosBulletsItem : PickupObject { public GameActorFreezeEffect FreezeModifierEffect; }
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
            database.items.Add(null);
            database.items.Add(gun);
            database.items.Add(singleGun);
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 278, AppliesFreeze = true, FreezeModifierEffect = bulletEffect });
            database.items.Add(new ChaosBulletsItem { PickupObjectId = 569, FreezeModifierEffect = chaosEffect });
            database.items.Add(new IounStoneOrbitalItem { PickupObjectId = 264, Identifier = IounStoneOrbitalItem.IounStoneIdentifier.CLEAR, DefaultFreezeEffect = iounEffect });
            database.items.Add(new BulletStatusEffectItem { PickupObjectId = 10, FreezeModifierEffect = inactiveEffect });
            database.items.Add(new IounStoneOrbitalItem { PickupObjectId = 11, DefaultFreezeEffect = inactiveEffect });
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
            CheckResource(!TryDescribeFreezeEffect(inactiveEffect, out source), "inactive fields are not producers");
            CheckResource(!TryDescribeFreezeEffect(null, out source), "null effect is unknown");
            CheckResource(!TryDescribeFreezeEffect(AuthoredFreeze("unknown", 30f), out source), "unknown does not fall back to cold45");
            int candidateCount = freezeEffectSources.Count;
            CheckResource(candidateCount == 10, "only reachable source entries collected");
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
                    case 1: invalid.kind = 6; break;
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
            Console.WriteLine("FREEZE-RESOURCES checks=" + resourceChecks + " failures=" + resourceFailures);
            return resourceFailures == 0 ? 0 : 1;
        }
    }
}
