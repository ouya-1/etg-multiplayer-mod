using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<GameObject> personalGunSelectSources = new HashSet<GameObject>();

        private void InstallPersonalGunSelectHooks(Harmony harmony)
        {
            MethodInfo routine = AccessTools.Method(typeof(GameUIRoot), "HandleMetalGearGunSelect",
                new Type[] { typeof(PlayerController), typeof(int) });
            MethodInfo moveNext = AccessTools.EnumeratorMoveNext(routine);
            harmony.Patch(moveNext,
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalGunSelectTranspiler"));
            harmony.Patch(moveNext,
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseInputTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PersonalGunSelectTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo register = AccessTools.Method(typeof(BraveTime), "RegisterTimeScaleMultiplier",
                new Type[] { typeof(float), typeof(GameObject) });
            MethodInfo clear = AccessTools.Method(typeof(BraveTime), "ClearMultiplier",
                new Type[] { typeof(GameObject) });
            MethodInfo personalRegister = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterPersonalGunSelectTimeScale");
            MethodInfo personalClear = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ClearPersonalGunSelectTimeScale");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(register))
                    instruction.operand = personalRegister;
                else if (instruction.Calls(clear))
                    instruction.operand = personalClear;
                yield return instruction;
            }
        }

        private static void RegisterPersonalGunSelectTimeScale(float multiplier, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted)
            {
                plugin.personalGunSelectSources.Add(source);
                plugin.SetSteamNotice(MenuText("Multiplayer gun selection adds no slow motion; damage is still possible.",
                    "联机选枪不提供慢动作，开菜单仍可能受伤。"), 5f);
                return;
            }
            BraveTime.RegisterTimeScaleMultiplier(multiplier, source);
        }

        private static void ClearPersonalGunSelectTimeScale(GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.personalGunSelectSources.Remove(source))
                return;
            BraveTime.ClearMultiplier(source);
        }
    }
}
