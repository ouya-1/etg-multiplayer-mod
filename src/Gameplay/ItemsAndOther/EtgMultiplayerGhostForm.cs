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
        private static readonly Color GhostFormColor = new Color(0.65f, 0.65f, 0.65f, 1f);
        private const float GhostMovementMultiplier = 1.5f;
        private static readonly FieldInfo GhostChargedColorField = AccessTools.Field(typeof(PlayerController), "m_ghostChargedColor");
        private static readonly FieldInfo GhostUnchargedColorField = AccessTools.Field(typeof(PlayerController), "m_ghostUnchargedColor");
        private static readonly FieldInfo GhostCommandedDirectionField = AccessTools.Field(typeof(PlayerController), "m_playerCommandedDirection");
        private static readonly FieldInfo GhostMovementModifiersField = AccessTools.Field(typeof(GameActor), "MovementModifiers");
        private static readonly FieldInfo GhostQueuedAnimationField = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
        private PlayerController ghostFormPlayer;
        private Color ghostSavedChargedColor, ghostSavedUnchargedColor, ghostSavedFlatColor;
        private float ghostSavedShaderFlag;
        private float localGhostSpeed;

        private static float ComputeLocalGhostSpeed(PlayerController player)
        {
            if (player == null || player.stats == null) return 7f * GhostMovementMultiplier;
            float speed = player.stats.MovementSpeed;
            if (!player.IsInCombat && GameManager.Options.IncreaseSpeedOutOfCombat)
            {
                bool nearMimic = false;
                if (StaticReferenceManager.AllEnemies != null)
                    foreach (AIActor enemy in StaticReferenceManager.AllEnemies)
                        if (enemy != null && enemy.IsMimicEnemy && !enemy.IsGone
                            && (enemy.healthHaver == null || !enemy.healthHaver.IsDead)
                            && Vector2.Distance(enemy.CenterPosition, player.CenterPosition) < 40f)
                        { nearMimic = true; break; }
                if (!nearMimic) speed *= 1.5f;
            }
            Vector2 voluntary = Vector2.right * speed;
            Vector2 involuntary = Vector2.zero;
            GameActor.MovementModifier modifiers = GhostMovementModifiersField != null
                ? (GameActor.MovementModifier)GhostMovementModifiersField.GetValue(player) : null;
            if (modifiers != null) modifiers(ref voluntary, ref involuntary);
            float magnitude = voluntary.magnitude;
            if (magnitude <= 0.01f) magnitude = Mathf.Max(speed, 7f);
            return magnitude * GhostMovementMultiplier;
        }

        private static float ResolveValidGhostSpeed(float candidate, PlayerController player)
        {
            if (IsFinite(candidate) && candidate > 0.01f) return candidate;
            float computed = ComputeLocalGhostSpeed(player);
            return (IsFinite(computed) && computed > 0.01f) ? computed : (7f * GhostMovementMultiplier);
        }

        public static void GhostDownSpeedPrefix(HealthHaver __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || !plugin.OwnsCoopPlayerDeath(player) || plugin.localDowned
                || player.healthHaver != __instance) return;
            plugin.localGhostSpeed = ComputeLocalGhostSpeed(player);
        }

        public static bool GhostMovementPrefix(GameActor __instance, ref Vector2 __result)
        {
            PlayerController player = __instance as PlayerController;
            if (player == null || !IsNetworkGhost(player)) return true;
            float speed = Instance.localGhostSpeed;
            if (!IsFinite(speed) || speed <= 0.01f)
            {
                speed = ResolveValidGhostSpeed(speed, player);
                Instance.localGhostSpeed = speed;
            }
            __result = (Vector2)GhostCommandedDirectionField.GetValue(player) * speed;
            return false;
        }

        public static void GhostFlatColorPrefix(PlayerController __instance, ref Color targetColor)
        {
            if (!IsNetworkGhost(__instance)) return;
            targetColor = GhostFormColor;
            __instance.ToggleShadowVisiblity(false);
            foreach (tk2dBaseSprite sprite in __instance.healthHaver.bodySprites)
            {
                sprite.usesOverrideMaterial = true;
                Material material = sprite.renderer.material;
                material.SetColor("_OverrideColor", Color.clear);
                sprite.color = Color.white;
            }
        }

        public static void GhostSpecialFlagPrefix(PlayerController __instance, int flagIndex, ref float val)
        {
            if (flagIndex == 0 && IsNetworkGhost(__instance)) val = 1f;
        }

        public static void GhostShadowPrefix(GameActor __instance, ref bool value)
        {
            PlayerController player = __instance as PlayerController;
            if (player != null && IsNetworkGhost(player)) value = false;
        }

        public static bool GhostOverrideColorPrefix(GameActor __instance)
        {
            PlayerController player = __instance as PlayerController;
            return player == null || !IsNetworkGhost(player);
        }

        public static bool GhostShipFirePrefix(PlayerSpaceshipController __instance)
        {
            return !IsNetworkGhost(__instance);
        }

        public static bool GhostAnimationIsGhost(PlayerController player)
        {
            return player.IsGhost && !IsNetworkGhost(player);
        }

        public static bool GhostAnimationIsFlying(GameActor actor)
        {
            PlayerController player = actor as PlayerController;
            return actor.IsFlying && (player == null || !IsNetworkGhost(player));
        }

        public static IEnumerable<CodeInstruction> GhostAnimationTranspiler(IEnumerable<CodeInstruction> original)
        {
            FieldInfo ghost = AccessTools.Field(typeof(PlayerController), "IsGhost");
            MethodInfo flying = AccessTools.PropertyGetter(typeof(GameActor), "IsFlying");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.opcode == OpCodes.Ldfld && Equals(copy.operand, ghost))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostAnimationIsGhost");
                }
                else if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, flying))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostAnimationIsFlying");
                }
                yield return copy;
            }
        }

        public static bool GhostCameraManualControl(CameraController camera)
        {
            return camera.ManualControl || IsNetworkGhost(GameManager.Instance.PrimaryPlayer);
        }

        public static IEnumerable<CodeInstruction> GhostCameraTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo manual = AccessTools.PropertyGetter(typeof(CameraController), "ManualControl");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, manual))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostCameraManualControl");
                }
                yield return copy;
            }
        }

        public static IEnumerable<CodeInstruction> GhostPitRespawnTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod, ILGenerator generator)
        {
            FieldInfo player = AccessTools.Field(__originalMethod.DeclaringType, "$this");
            foreach (CodeInstruction instruction in original)
            {
                yield return new CodeInstruction(instruction);
                MethodInfo called = instruction.operand as MethodInfo;
                if (called == null || called.DeclaringType != typeof(HealthHaver) || called.Name != "ApplyDamage") continue;
                Label continuation = generator.DefineLabel();
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, player);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "IsNetworkGhost"));
                yield return new CodeInstruction(OpCodes.Brfalse, continuation);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldc_I4_M1);
                yield return new CodeInstruction(OpCodes.Stfld, AccessTools.Field(__originalMethod.DeclaringType, "$PC"));
                yield return new CodeInstruction(OpCodes.Ldc_I4_0);
                yield return new CodeInstruction(OpCodes.Ret);
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(continuation);
                yield return resume;
            }
        }
    }
}
