using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallResultRestartHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "DoQuickRestart"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultQuickRestartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "InitializeLeftPage"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultRestartLabelPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PauseMenuController), "OnVisibilityChanged"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PauseRestartLabelPostfix"));
            foreach (Type controller in new[] { typeof(PauseMenuController), typeof(AmmonomiconDeathPageController) })
                harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(controller, "HandleQuickRestart")),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MenuRestartOptionsTranspiler"));
        }

        private static bool PrepareMenuQuickRestart(dfButton button)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.coordinatedRestart) return true;
            button.Text = SettlementFlowRules.ResultQuickRestartLabel(plugin.IsClient);
            return !plugin.IsClient;
        }

        public static bool ResultQuickRestartPrefix(dfButton ___quickRestartButton)
        {
            return PrepareMenuQuickRestart(___quickRestartButton);
        }

        public static void ResultRestartLabelPostfix(dfButton ___quickRestartButton)
        {
            PrepareMenuQuickRestart(___quickRestartButton);
        }

        public static void PauseRestartLabelPostfix(PauseMenuController __instance, bool value)
        {
            if (value) PrepareMenuQuickRestart(__instance.QuickRestartButton);
        }

        public static QuickRestartOptions MenuQuickRestartOptions()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.coordinatedRestart)
                return default(QuickRestartOptions);
            return AmmonomiconDeathPageController.GetNumMetasToQuickRestart();
        }

        public static IEnumerable<CodeInstruction> MenuRestartOptionsTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo original = AccessTools.Method(typeof(AmmonomiconDeathPageController), "GetNumMetasToQuickRestart");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MenuQuickRestartOptions");
            foreach (CodeInstruction instruction in instructions)
            {
                CodeInstruction rewritten = new CodeInstruction(instruction);
                if (rewritten.Calls(original)) rewritten.operand = replacement;
                yield return rewritten;
            }
        }
    }
}
