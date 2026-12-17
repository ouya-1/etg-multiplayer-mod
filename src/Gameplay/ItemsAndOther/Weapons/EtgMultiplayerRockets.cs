using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallRocketHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            foreach (string name in new string[] { "Update", "DieInAir" })
                harmony.Patch(typeof(SkyRocket).GetMethod(name),
                    transpiler: new HarmonyMethod(hooks.GetMethod("RocketMarkerTranspiler")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("RocketFailureFinalizer")));
            InstallRocketSyncHooks(harmony);
            LogBoth("SkyRocket marker cleanup and terminal failure guards applied.");
        }

        public static IEnumerable<CodeInstruction> RocketMarkerTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo despawn = typeof(SpawnManager).GetMethod("Despawn", new Type[] { typeof(GameObject) });
            MethodInfo safe = typeof(EtgMultiplayerPlugin).GetMethod("DespawnRocketMarker");
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            int replaced = 0;
            foreach (CodeInstruction instruction in instructions)
                if (Equals(instruction.operand, despawn))
                {
                    instruction.operand = safe;
                    replaced++;
                }
            if (replaced != 1) throw new InvalidOperationException("Unexpected SkyRocket marker cleanup IL.");
            return instructions;
        }

        public static bool DespawnRocketMarker(GameObject marker)
        {
            // Unity's destroyed-object null must be tested before the native pool
            // dereferences transform. Leave valid pooled/unpooled cleanup native.
            return marker != null && SpawnManager.Despawn(marker);
        }

        public static Exception RocketFailureFinalizer(SkyRocket __instance, Exception __exception)
        {
            if (__exception != null && __instance != null)
            {
                if (Instance != null)
                    Instance.LogBoth("ROCKET-FAULT state=" + (RocketNativeState != null ? RocketNativeState(__instance).ToString() : "null")
                        + " timer=" + (RocketNativeTimer != null ? RocketNativeTimer(__instance).ToString() : "null")
                        + " target=" + (__instance.Target == null ? "none" : __instance.Target.name)
                        + " fixedTarget=" + __instance.TargetVector2
                        + " markerPrefab=" + (__instance.LandingTargetSprite != null)
                        + " hostDown=" + Instance.localDowned + " client=" + Instance.IsClient);
                __instance.enabled = false;
                UnityEngine.Object.Destroy(__instance.gameObject);
            }
            // Unexpected faults still surface once, never once per frame forever.
            return __exception;
        }
    }
}
