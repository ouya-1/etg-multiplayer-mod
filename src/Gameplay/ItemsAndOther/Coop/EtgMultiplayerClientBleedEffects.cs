using UnityEngine;

namespace EtgMultiplayer
{
    internal static class EtgMultiplayerClientBleedEffects
    {
        private const string ClientBleedRuntimeIdentifier = "etgmp_client_bleed";

        private static bool IsValidStandardBleedTemplate(GameActorBleedEffect template)
        {
            return template != null && template.vfxChargingReticle != null && template.vfxExplosion != null
                && template.vfxExplosion.GetComponent<HammerOfDawnController>() == null;
        }

        internal static GameActorBleedEffect GetClientBleedRuntimeEffect(GameActor actor, GameActorBleedEffect template)
        {
            if (template == null || template.vfxChargingReticle == null || template.vfxExplosion == null) return null;
            // Native accumulation calls the incoming effect, while ticks/removal use the stored effect.
            // Keep both on this actor's instance, separate from any native host-local bleed effect.
            GameActorBleedEffect active = actor.GetEffect(ClientBleedRuntimeIdentifier) as GameActorBleedEffect;
            if (active != null)
                return active.vfxChargingReticle != null && active.vfxExplosion != null ? active : null;
            return CreateRuntimeBleedEffect(template, ClientBleedRuntimeIdentifier);
        }

        internal static GameActorBleedEffect CreateRuntimeBleedEffect(GameActorBleedEffect template, string identifier)
        {
            return new GameActorBleedEffect
            {
                effectIdentifier = identifier,
                AffectsPlayers = template.AffectsPlayers,
                AffectsEnemies = template.AffectsEnemies,
                resistanceType = template.resistanceType,
                stackMode = template.stackMode,
                duration = template.duration,
                maxStackedDuration = template.maxStackedDuration,
                AppliesTint = template.AppliesTint,
                TintColor = template.TintColor,
                AppliesDeathTint = template.AppliesDeathTint,
                DeathTintColor = template.DeathTintColor,
                AppliesOutlineTint = template.AppliesOutlineTint,
                OutlineTintColor = template.OutlineTintColor,
                OverheadVFX = template.OverheadVFX,
                PlaysVFXOnActor = template.PlaysVFXOnActor,
                ChargeAmount = template.ChargeAmount,
                ChargeDispelFactor = template.ChargeDispelFactor,
                vfxChargingReticle = template.vfxChargingReticle,
                vfxExplosion = template.vfxExplosion
            };
        }

        internal static GameActorBleedEffect ResolveStandardBleedTemplate(ref GameActorBleedEffect cachedStandardBleedTemplate)
        {
            if (cachedStandardBleedTemplate != null && cachedStandardBleedTemplate.vfxChargingReticle != null
                && cachedStandardBleedTemplate.vfxExplosion != null) return cachedStandardBleedTemplate;
            cachedStandardBleedTemplate = null;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            var objects = db == null ? null : db.Objects;
            if (objects == null) return null;
            for (int i = 0; i < objects.Count; i++)
            {
                Gun gun = objects[i] as Gun;
                if (gun == null) continue;
                // Volley already prefers the modified volley over RawSourceVolley.
                // Match DefaultModule's tier and single-module rules without indexing an empty list.
                ProjectileVolleyData volley = gun.Volley;
                ProjectileModule module = gun.singleModule;
                if (volley != null)
                {
                    var modules = volley.projectiles;
                    if (modules == null || modules.Count == 0) continue;
                    module = modules[0];
                    if (volley.ModulesAreTiers)
                    {
                        int tier = gun.CurrentStrengthTier;
                        for (int m = 0; m < modules.Count; m++)
                        {
                            ProjectileModule candidate = modules[m];
                            if (candidate != null && (candidate.CloneSourceIndex < 0 ? m : candidate.CloneSourceIndex) == tier)
                            {
                                module = candidate;
                                break;
                            }
                        }
                    }
                }
                var projectiles = module == null ? null : module.projectiles;
                if (projectiles == null) continue;
                for (int p = 0; p < projectiles.Count; p++)
                {
                    Projectile proj = projectiles[p];
                    GameActorBleedEffect bleed = proj != null && proj.AppliesBleed ? proj.bleedEffect : null;
                    // The unverified source may not start a gun-specific native controller.
                    if (IsValidStandardBleedTemplate(bleed))
                        return cachedStandardBleedTemplate = bleed;
                }
            }
            return null;
        }
    }
}
