using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class ArkNoticeNativeIlTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    public static int Main(string[] args)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(args[1]))
        {
            MethodDefinition range = native.MainModule.GetType("ArkController").Methods.Single(method => method.Name == "OnEnteredRange");
            Check(range.IsPublic && !range.IsStatic && range.Parameters.Count == 1
                && range.Parameters[0].ParameterType.FullName == "PlayerController", "native-Ark-range-is-player-callback");
            MethodDefinition info = native.MainModule.GetType("TextBoxManager").Methods.Single(method => method.Name == "ShowInfoBox");
            Check(info.IsPublic && info.IsStatic && info.Parameters.Count == 6
                && info.Parameters[0].ParameterType.FullName == "UnityEngine.Vector3"
                && info.Parameters[1].ParameterType.FullName == "UnityEngine.Transform"
                && info.Parameters[2].ParameterType.FullName == "System.Single"
                && info.Parameters[3].ParameterType.FullName == "System.String"
                && Convert.ToBoolean(info.Parameters[4].Constant)
                && !Convert.ToBoolean(info.Parameters[5].Constant), "native-information-API-has-timed-instant-defaults");
            Check(info.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.DeclaringType.FullName == "TextBoxManager" && method.Name == "ShowBoxInternal";
            }), "native-information-API-delegates-to-text-box-not-story-entry");
            MethodDefinition box = native.MainModule.GetType("TextBoxManager").Methods.Single(method => method.Name == "ShowBoxInternal");
            Check(box.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "HandleLifespan";
            }), "native-information-box-has-lifespan-path-local-IL");
            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition hook = plugin.Methods.Single(method => method.Name == "InstallFloorHooks");
            string[] hookStrings = hook.Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ldstr)
                .Select(instruction => (string)instruction.Operand).ToArray();
            Check(hookStrings.Contains("OnEnteredRange") && hookStrings.Contains("ArkEnteredRangePostfix"),
                "candidate-floor-hook-selects-native-range-and-postfix-local-IL");
            MethodDefinition notice = plugin.Methods.Single(method => method.Name == "ArkEnteredRangePostfix");
            Check(notice.IsPublic && notice.IsStatic && notice.Parameters.Count == 1
                && notice.Parameters[0].ParameterType.FullName == "ArkController", "candidate-postfix-has-actual-Ark-instance-contract");
            MethodReference[] calls = notice.Body.Instructions.Select(instruction => instruction.Operand as MethodReference)
                .Where(method => method != null).ToArray();
            Check(calls.Count(method => method.DeclaringType.FullName == "TextBoxManager" && method.Name == "ShowInfoBox") == 2,
                "candidate-has-only-two-information-presentations");
            string[] text = notice.Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ldstr)
                .Select(instruction => (string)instruction.Operand).ToArray();
            Check(text.Length == 2 && text.Contains("由主机瞄准选择全队目的地，资格按主机原版进度判定；到达真正终点后结算。")
                && text.Contains("该入口只能由主机发起，客机不能自行进入。"), "candidate-text-explains-native-host-route-and-client-authority");
            Check(notice.Body.Instructions.Count(instruction => instruction.OpCode == OpCodes.Ldc_R4
                && Convert.ToSingle(instruction.Operand) == 5f) == 2, "candidate-both-notices-use-five-second-duration");
            Check(calls.Count(method => method.Name == "get_transform") == 4
                && calls.Count(method => method.Name == "get_position") == 2,
                "candidate-positions-and-parents-both-notices-at-Ark");
            Check(!calls.Any(method => method.Name == "Save" || method.Name == "SetFlag"
                || method.Name == "SetCharacterSpecificFlag" || method.Name == "RegisterStatChange"
                || method.Name == "RequestVictorySettlement" || method.Name == "Interact"
                || method.Name == "Open" || method.Name == "LoadCustomLevel" || method.Name == "SetInputOverride"
                || method.Name.StartsWith("Send") || method.Name.StartsWith("Broadcast")),
                "candidate-notice-does-not-write-progress-enter-story-freeze-or-send");
            MethodDefinition interact = plugin.Methods.Single(method => method.Name == "ArkInteractPrefix");
            Check(interact.Body.Instructions.Count(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "BeginArkScene";
            }) == 1 && !interact.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && (method.Name == "RequestVictorySettlement"
                    || method.DeclaringType.FullName == "TextBoxManager");
            }), "candidate-interact-starts-shared-Ark-scene-without-premature-victory-local-IL");
        }
        Console.WriteLine("ARK_NOTICE_NATIVE_IL checks=" + checks + " failures=" + failures + " boundary=READ_ONLY_NOT_NATIVE");
        return failures == 0 ? 0 : 1;
    }
}
