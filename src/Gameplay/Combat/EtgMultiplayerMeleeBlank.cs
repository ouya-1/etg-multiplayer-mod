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

        // Native callbacks run synchronously and may recursively reload another gun.
        // Lend a distinct capture (including its bound observer) to each active call.
        private sealed class MeleeReloadCapture
        {
            internal readonly List<KeyValuePair<Projectile, uint>> targets = new List<KeyValuePair<Projectile, uint>>();
            internal readonly Action<Projectile> observer;
            internal EtgMultiplayerPlugin plugin;
            internal Action<Projectile> callback;
            internal MeleeReloadCapture next;

            internal MeleeReloadCapture() { observer = Observe; }

            private void Observe(Projectile projectile)
            {
                uint id;
                if (plugin.projectilesState.remoteProjectileIds.TryGetValue(projectile, out id))
                    targets.Add(new KeyValuePair<Projectile, uint>(projectile, id));
                if (callback != null) callback(projectile);
            }
        }

        [ThreadStatic] private static MeleeReloadCapture freeMeleeReloadCapture;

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
            MeleeReloadCapture capture = freeMeleeReloadCapture ?? new MeleeReloadCapture();
            freeMeleeReloadCapture = capture.next;
            capture.next = null;
            capture.plugin = plugin;
            capture.callback = useCallback ? callback : null;
            try
            {
                SilencerInstance.DestroyBulletsInRange(centerPoint, radius, destroysEnemyBullets,
                    destroysPlayerBullets, user, reflectsBullets, previousRadius, true, capture.observer);
                for (int i = 0; i < capture.targets.Count; i++)
                {
                    KeyValuePair<Projectile, uint> target = capture.targets[i];
                    if (!plugin.projectilesState.remoteProjectileIds.ContainsKey(target.Key)) plugin.QueueProjectileContact(target.Value, true);
                }
            }
            finally
            {
                capture.targets.Clear();
                capture.callback = null;
                capture.plugin = null;
                capture.next = freeMeleeReloadCapture;
                freeMeleeReloadCapture = capture;
            }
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
                && plugin.projectilesState.remoteProjectileIds.TryGetValue(projectile, out id);
            // Match HandleProjectileContact before mutating the replica: a reflection
            // can remain ownerless even after it stops colliding with players.
            if (remote && !projectile.collidesWithPlayer && projectile.collidesWithEnemies) return;
            projectile.DieInAir(suppressInAirEffects, allowActorSpawns, allowProjectileSpawns, killedEarly);
            if (remote && !plugin.projectilesState.remoteProjectileIds.ContainsKey(projectile)) plugin.QueueProjectileContact(id, killedEarly);
        }
    }
}
