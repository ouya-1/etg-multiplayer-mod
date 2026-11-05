using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallPersonalChallengeRevealHooks(Harmony harmony)
        {
            MethodInfo routine = AccessTools.Method(typeof(ChallengeManager), "HandleNewChallengeAnnouncements");
            MethodInfo moveNext = AccessTools.EnumeratorMoveNext(routine);
            harmony.Patch(moveNext,
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalChallengeRevealTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PersonalChallengeRevealTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo register = AccessTools.Method(typeof(BraveTime), "RegisterTimeScaleMultiplier",
                new Type[] { typeof(float), typeof(GameObject) });
            MethodInfo clear = AccessTools.Method(typeof(BraveTime), "ClearMultiplier",
                new Type[] { typeof(GameObject) });
            MethodInfo personalRegister = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterPersonalChallengeRevealTimeScale");
            MethodInfo personalClear = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ClearPersonalChallengeRevealTimeScale");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(register))
                    instruction.operand = personalRegister;
                else if (instruction.Calls(clear))
                    instruction.operand = personalClear;
                yield return instruction;
            }
        }

        private static void RegisterPersonalChallengeRevealTimeScale(float multiplier, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted)
                BraveTime.RegisterTimeScaleMultiplier(multiplier, source);
        }

        private static void ClearPersonalChallengeRevealTimeScale(GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted)
                BraveTime.ClearMultiplier(source);
        }
    }
}
