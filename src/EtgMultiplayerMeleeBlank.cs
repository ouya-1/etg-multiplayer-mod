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
        private void InstallMeleeBlankHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Gun), "HandleHeroSwordSlash"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeleeBlankTranspiler"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(KnifeShieldEffect), "HandleCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeleeBlankTranspiler"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Gun), "Reload"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeleeReloadBlankTranspiler"));
        }

        private static IEnumerable<CodeInstruction> MeleeReloadBlankTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo destroy = AccessTools.Method(typeof(SilencerInstance), "DestroyBulletsInRange");
            MethodInfo blank = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MeleeReloadBlank");
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(destroy))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Call, blank);
            }
        }

        private static void MeleeReloadBlank(Vector2 centerPoint, float radius, bool destroysEnemyBullets,
            bool destroysPlayerBullets, PlayerController user, bool reflectsBullets, float? previousRadius,
            bool useCallback, Action<Projectile> callback, Gun gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController player = gun.CurrentOwner as PlayerController;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || player == null || player != GameManager.Instance.PrimaryPlayer)
            {
                SilencerInstance.DestroyBulletsInRange(centerPoint, radius, destroysEnemyBullets,
                    destroysPlayerBullets, user, reflectsBullets, previousRadius, useCallback, callback);
                return;
            }
            List<KeyValuePair<Projectile, uint>> targets = new List<KeyValuePair<Projectile, uint>>();
            Action<Projectile> observe = delegate(Projectile projectile) {
                uint id;
                if (plugin.remoteProjectileIds.TryGetValue(projectile, out id))
                    targets.Add(new KeyValuePair<Projectile, uint>(projectile, id));
                if (useCallback && callback != null) callback(projectile);
            };
            SilencerInstance.DestroyBulletsInRange(centerPoint, radius, destroysEnemyBullets,
                destroysPlayerBullets, user, reflectsBullets, previousRadius, true, observe);
            foreach (KeyValuePair<Projectile, uint> target in targets)
                if (!plugin.remoteProjectileIds.ContainsKey(target.Key)) plugin.QueueProjectileContact(target.Value, true);
        }

        private static IEnumerable<CodeInstruction> MeleeBlankTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo death = AccessTools.Method(typeof(Projectile), "DieInAir");
            MethodInfo blank = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MeleeBlankProjectile");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(death))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = blank;
                }
                yield return instruction;
            }
        }

        private static void MeleeBlankProjectile(Projectile projectile, bool suppressInAirEffects,
            bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            uint id = 0;
            bool remote = plugin != null && plugin.IsClient && plugin.sessionStarted
                && plugin.remoteProjectileIds.TryGetValue(projectile, out id);
            projectile.DieInAir(suppressInAirEffects, allowActorSpawns, allowProjectileSpawns, killedEarly);
            if (remote && !plugin.remoteProjectileIds.ContainsKey(projectile)) plugin.QueueProjectileContact(id, killedEarly);
        }
    }
}
