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

        // Read the live session bit at each native entry. Keep Unity's null check
        // here; the policy needs neither a plugin nor an allocated role view.
        private static bool? ReadPersonalChallengeRevealSessionStarted()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null ? (bool?)null : plugin.sessionStarted;
        }

        private static void RegisterPersonalChallengeRevealTimeScale(float multiplier, GameObject source)
        {
            if (PersonalChallengeRevealPolicy.UseNativeTimeScale(ReadPersonalChallengeRevealSessionStarted()))
                BraveTime.RegisterTimeScaleMultiplier(multiplier, source);
        }

        private static void ClearPersonalChallengeRevealTimeScale(GameObject source)
        {
            if (PersonalChallengeRevealPolicy.UseNativeTimeScale(ReadPersonalChallengeRevealSessionStarted()))
                BraveTime.ClearMultiplier(source);
        }
    }

    internal static class PersonalChallengeRevealPolicy
    {
        internal static bool UseNativeTimeScale(bool? sessionStarted)
        {
            return sessionStarted != true;
        }
    }
}
