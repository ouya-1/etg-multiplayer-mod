using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly List<HealthHaver> NoPastDirectorTargets = new List<HealthHaver>();

        private static void InstallPastCombatDirectorHooks(Harmony harmony)
        {
            HarmonyMethod transpiler = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastCombatDirectorTranspiler");
            foreach (MethodInfo routine in new[] {
                AccessTools.Method(typeof(ConvictPastController), "Start"),
                AccessTools.Method(typeof(ConvictPastController), "HandleBossStart"),
                AccessTools.Method(typeof(GuidePastController), "Start") })
                harmony.Patch(AccessTools.EnumeratorMoveNext(routine), transpiler: transpiler);
            harmony.Patch(AccessTools.Method(typeof(GuidePastController), "TriggerBoss"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastDirectorOwnsCombat"));
        }

        private static bool PastDirectorOwnsCombat()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        private static List<HealthHaver> PastDirectorTargets()
        {
            return PastDirectorOwnsCombat() ? StaticReferenceManager.AllHealthHavers : NoPastDirectorTargets;
        }

        private static IEnumerable<CodeInstruction> PastCombatDirectorTranspiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod, ILGenerator generator)
        {
            FieldInfo allHealth = AccessTools.Field(typeof(StaticReferenceManager), "AllHealthHavers");
            MethodInfo guideFade = __originalMethod.DeclaringType.DeclaringType == typeof(GuidePastController)
                ? AccessTools.Method(typeof(Pixelator), "TriggerPastFadeIn") : null;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, allHealth))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PastDirectorTargets");
                }
                yield return instruction;
                if (guideFade == null || !instruction.Calls(guideFade)) continue;

                Label nativeTail = generator.DefineLabel();
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "PastDirectorOwnsCombat"));
                yield return new CodeInstruction(OpCodes.Brtrue, nativeTail);
                yield return new CodeInstruction(OpCodes.Ldc_I4_0);
                yield return new CodeInstruction(OpCodes.Ret);
                CodeInstruction resume = new CodeInstruction(OpCodes.Nop);
                resume.labels.Add(nativeTail);
                yield return resume;
            }
        }
    }
}
