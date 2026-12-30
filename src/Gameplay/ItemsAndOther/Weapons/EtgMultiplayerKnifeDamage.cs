using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitNativePlayerKnife = 0x40;

        private void InstallKnifeDamageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "HandleCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeDamageTranspiler"));
            MethodInfo preCollision = AccessTools.Method(typeof(KnifeShieldEffect), "OnPreCollision");
            if (preCollision != null)
            {
                harmony.Patch(preCollision, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeShieldOnPreCollisionPrefix"));
            }
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "Initialize"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeShieldInitialized"));
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "Initialize"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeShieldClientBladeCollisionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "OnDestroy"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeShieldDestroyed"));
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), "DestroyKnife"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "KnifeBladeDestroyed"));
        }

        // The item releases a thrown shield, but the original array continues to be
        // updated in place by tile hits, collisions, DestroyKnife and range expiry.
        private sealed class OwnedKnifeShield
        {
            public KnifeShieldEffect effect;
            public PlayerController owner;
            public SpeculativeRigidbody[] blades;
            public bool light;
            public tk2dSpriteCollectionData collection;
            public tk2dSpriteAnimationClip clip;
        }

        private readonly List<OwnedKnifeShield> knifeShields = new List<OwnedKnifeShield>();

        private static void KnifeShieldInitialized(KnifeShieldEffect __instance, PlayerController __0,
            GameObject __1, SpeculativeRigidbody[] ___m_knives, bool ___m_lightknife)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null
                || !GameManager.HasInstance || GameManager.Instance.PrimaryPlayer != __0
                || __1 == null || ___m_knives == null) return;
            plugin.PruneKnifeShields(__instance);
            tk2dBaseSprite sprite = __1.GetComponent<tk2dBaseSprite>();
            tk2dSpriteAnimator animator = __1.GetComponent<tk2dSpriteAnimator>();
            plugin.knifeShields.Add(new OwnedKnifeShield {
                effect = __instance, owner = __0, blades = ___m_knives, light = ___m_lightknife,
                collection = sprite != null ? sprite.Collection : null,
                clip = animator != null ? animator.DefaultClip : null
            });
        }


        private static void KnifeShieldDestroyed(KnifeShieldEffect __instance)
        {
            if (Instance != null) Instance.PruneKnifeShields(__instance);
        }

        private static void KnifeBladeDestroyed()
        {
            if (Instance != null) Instance.PruneKnifeShields(null);
        }

        private void PruneKnifeShields(KnifeShieldEffect removed)
        {
            for (int i = knifeShields.Count - 1; i >= 0; --i)
            {
                OwnedKnifeShield shield = knifeShields[i];
                if (shield.effect != null && shield.effect != removed && shield.owner != null)
                {
                    int slot = 0;
                    while (slot < shield.blades.Length && shield.blades[slot] == null) ++slot;
                    if (slot < shield.blades.Length) continue;
                }
                knifeShields.RemoveAt(i);
            }
        }

        public static IEnumerable<CodeInstruction> KnifeDamageTranspiler(IEnumerable<CodeInstruction> original)
        {
            FieldInfo player = AccessTools.Field(typeof(KnifeShieldEffect), "m_player");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyKnifeDamage");
            foreach (CodeInstruction instruction in original)
            {
                if (!instruction.Calls(damage))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Ldfld, player);
                yield return new CodeInstruction(OpCodes.Call, applyDamage);
            }
        }

        public static void ApplyKnifeDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && player != null
                && GameManager.HasInstance && player == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerKnife, ref observation)) return;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && player != null
                && GameManager.HasInstance && player == GameManager.Instance.PrimaryPlayer)
            {
                int previousSlot = plugin.BeginEffectAttributionScope(0);
                try
                {
                    health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                        ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
                }
                finally { plugin.EndEffectAttributionScope(previousSlot); }
            }
            else health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }

        private static void KnifeShieldClientBladeCollisionPostfix(PlayerController __0, SpeculativeRigidbody[] ___m_knives)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __0 == null
                || !GameManager.HasInstance || GameManager.Instance.PrimaryPlayer != __0
                || ___m_knives == null) return;
            int projectileMask = CollisionMask.LayerToMask(CollisionLayer.Projectile);
            for (int i = 0; i < ___m_knives.Length; i++)
            {
                SpeculativeRigidbody blade = ___m_knives[i];
                if (blade == null || blade.PixelColliders == null) continue;
                for (int c = 0; c < blade.PixelColliders.Count; c++)
                {
                    PixelCollider pc = blade.PixelColliders[c];
                    if (pc != null) pc.CollisionLayerCollidableOverride |= projectileMask;
                }
            }
        }

        private static bool KnifeShieldOnPreCollisionPrefix(SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __2 == null) return true;
            Projectile proj = __2.projectile;
            if (proj != null && !proj.collidesWithPlayer)
            {
                PhysicsEngine.SkipCollision = true;
                return false;
            }
            return true;
        }
    }
}
