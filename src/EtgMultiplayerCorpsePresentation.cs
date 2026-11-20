using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NativeCorpsePolicy : MonoBehaviour
    {
        public bool allowCorpse;
        public Vector2 direction;
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte DeathFlagBlackPhantom = 8;
        private const byte DeathFlagEffectTint = 16;
        private const byte DeathFlagZeroCorpseDirection = 32;
        private static readonly FieldInfo CorpseActiveEffects = AccessTools.Field(typeof(GameActor), "m_activeEffects");

        private void InstallCorpsePresentationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath", new[] { typeof(Vector2), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeCorpsePolicyPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeCorpsePolicyPostfix"));
        }

        public static void NativeCorpsePolicyPrefix(AIActor __instance, Vector2 finalDamageDirection, bool allowCorpse)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            NativeCorpsePolicy policy = __instance.GetComponent<NativeCorpsePolicy>();
            if (policy == null) policy = __instance.gameObject.AddComponent<NativeCorpsePolicy>();
            policy.allowCorpse = allowCorpse;
            policy.direction = finalDamageDirection;
        }

        public static void NativeCorpsePolicyPostfix(AIActor __instance, bool allowCorpse)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (allowCorpse || plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            plugin.CaptureFinalizedDeath(__instance.healthHaver);
        }

        private static void CaptureCorpsePresentation(AIActor actor, ref EnemyDeathDescriptor death)
        {
            NativeCorpsePolicy policy = actor.GetComponent<NativeCorpsePolicy>();
            if (actor.IsBlackPhantom && actor.CorpseObject != null && !actor.IsFalling && !actor.StealthDeath
                && (policy == null || policy.allowCorpse) && death.variant != EnemyDeathProfiles.VariantDissolve)
                death.flags |= DeathFlagBlackPhantom;
            Vector2 direction = policy != null ? policy.direction : actor.healthHaver.lastIncurredDamageDirection;
            if (direction == Vector2.zero) death.flags |= DeathFlagZeroCorpseDirection;
            if ((death.tintFlags & EnemyDeathProfiles.TintDeathTint) == 0) return;
            List<GameActorEffect> effects = (List<GameActorEffect>)CorpseActiveEffects.GetValue(actor);
            foreach (GameActorEffect effect in effects)
                if (effect.AppliesDeathTint)
                {
                    death.flags |= DeathFlagEffectTint;
                    break;
                }
        }

        private void PresentBlackPhantomDeath(AIActor actor, EnemyDeathDescriptor? descriptor)
        {
            if (!descriptor.HasValue || (descriptor.Value.flags & DeathFlagBlackPhantom) == 0) return;
            if (GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.LOW
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.VERY_LOW && actor.sprite != null)
            {
                Vector3 minimum = actor.sprite.WorldBottomLeft.ToVector3ZisY();
                Vector3 maximum = actor.sprite.WorldTopRight.ToVector3ZisY();
                Vector3 inset = (maximum - minimum) * .15f;
                minimum += inset;
                maximum -= inset;
                int particles = Mathf.CeilToInt(40f * (maximum.x - minimum.x) * (maximum.y - minimum.y));
                GlobalSparksDoer.DoRandomParticleBurst(particles, minimum, maximum, Vector3.up / 2f,
                    120f, .2f, null, UnityEngine.Random.Range(1f, 1.65f), null,
                    GlobalSparksDoer.SparksType.BLACK_PHANTOM_SMOKE);
            }
            actor.PlayEffectOnActor(ResourceCache.Acquire("Global VFX/VFX_BlackPhantomDeath") as GameObject,
                Vector3.zero, false);
        }
    }
}
