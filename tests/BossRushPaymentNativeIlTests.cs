using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BossRushPaymentNativeIlTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static MethodDefinition Method(TypeDefinition owner, string name)
    {
        return owner.Methods.Single(method => method.Name == name);
    }
    private static bool References(Instruction instruction, string owner, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.FullName == owner && method.Name == name;
    }
    private static bool Field(Instruction instruction, string owner, string name)
    {
        FieldReference field = instruction.Operand as FieldReference;
        return field != null && field.DeclaringType.FullName == owner && field.Name == name;
    }
    private static bool Literal(Instruction instruction, string value)
    {
        return instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == value;
    }
    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition elevator = native.MainModule.GetType("ShortcutElevatorController");
            TypeDefinition shortcut = native.MainModule.GetType("ShortcutDefinition");
            Check(shortcut.IsValueType && shortcut.Fields.Any(field => field.Name == "IsBossRush")
                && shortcut.Fields.Any(field => field.Name == "IsSuperBossRush"), "native-typed-shortcut-has-normal-and-super-selection");
            Instruction[] start = Method(elevator, "Start").Body.Instructions.ToArray();
            Check(start.Any(instruction => instruction.OpCode == OpCodes.Ldftn
                    && References(instruction, elevator.FullName, "HandleRushTriggerEntered"))
                && start.Any(instruction => Field(instruction, "SpeculativeRigidbody", "OnEnterTrigger")),
                "native-start-registers-distinct-payment-trigger-delegate");
            MethodDefinition trigger = Method(elevator, "HandleRushTriggerEntered");
            Check(trigger.ReturnType.FullName == "System.Void"
                && trigger.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(
                    new[] { "SpeculativeRigidbody", "SpeculativeRigidbody", "CollisionData" }),
                "native-payment-trigger-has-original-three-parameter-signature");
            Instruction[] triggerBody = trigger.Body.Instructions.ToArray();
            Check(triggerBody.Any(instruction => Field(instruction, elevator.FullName, "availableShortcuts"))
                && triggerBody.Any(instruction => Field(instruction, elevator.FullName, "m_selectedShortcutIndex"))
                && triggerBody.Any(instruction => Field(instruction, shortcut.FullName, "IsBossRush"))
                && triggerBody.Any(instruction => Field(instruction, elevator.FullName, "m_bossRushValid")),
                "native-payment-trigger-retains-normal-selection-and-local-paid-gate");
            Check(triggerBody.Any(instruction => Literal(instruction, "announceBossRush"))
                && triggerBody.Any(instruction => References(instruction, "BraveBehaviour", "SendPlaymakerEvent")),
                "native-payment-trigger-has-real-announce-event-call-site");
            Instruction[] paid = Method(elevator, "SetBossRushPaymentValid").Body.Instructions.ToArray();
            Check(paid.Length == 4 && paid[0].OpCode == OpCodes.Ldarg_0 && paid[1].OpCode == OpCodes.Ldc_I4_1
                && paid[2].OpCode == OpCodes.Stfld && Field(paid[2], elevator.FullName, "m_bossRushValid")
                && paid[3].OpCode == OpCodes.Ret, "native-paid-activation-is-only-local-boolean-write");
            Instruction[] activate = Method(native.MainModule.GetType("HutongGames.PlayMaker.Actions.ActivateBossRushElevator"), "OnEnter")
                .Body.Instructions.ToArray();
            Check(activate.Any(instruction => References(instruction, "UnityEngine.Object", "FindObjectOfType"))
                && activate.Any(instruction => References(instruction, elevator.FullName, "SetBossRushPaymentValid")),
                "native-activate-action-finds-local-elevator-and-sets-local-paid-gate");
            TypeDefinition utility = native.MainModule.GetType("HutongGames.PlayMaker.Actions.BravePlayMakerUtility");
            Instruction[] take = Method(native.MainModule.GetType("HutongGames.PlayMaker.Actions.TakeConsumable"), "OnEnter")
                .Body.Instructions.ToArray();
            Check(take.Any(instruction => References(instruction, utility.FullName, "GetConsumableValue"))
                && take.Any(instruction => References(instruction, utility.FullName, "SetConsumableValue")),
                "native-payment-debit-retains-original-consumable-utility");
            Check(Method(utility, "GetConsumableValue").Body.Instructions.Any(
                    instruction => References(instruction, "GameStatsManager", "GetPlayerStatValue"))
                && Method(utility, "SetConsumableValue").Body.Instructions.Any(
                    instruction => References(instruction, "GameStatsManager", "ClearStatValueGlobal"))
                && Method(utility, "SetConsumableValue").Body.Instructions.Any(
                    instruction => References(instruction, "GameStatsManager", "SetStat")),
                "native-meta-utility-retains-local-game-stats-account-sites");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] install = Method(plugin, "InstallFoyerBossRushHooks").Body.Instructions.ToArray();
            Check(install.Any(instruction => Literal(instruction, "HandleRushTriggerEntered"))
                && install.Any(instruction => Literal(instruction, "FoyerBossRushPaymentPrefix")),
                "candidate-installs-prefix-at-real-payment-trigger");
            Check(install.Any(instruction => Literal(instruction, "OnElevatorTriggerEnter"))
                && install.Any(instruction => Literal(instruction, "FoyerBossRushPrefix"))
                && install.Count(instruction => References(instruction, "HarmonyLib.Harmony", "Patch")) == 2,
                "candidate-retains-original-departure-hook-alongside-payment-hook");
            MethodDefinition prefix = Method(plugin, "FoyerBossRushPaymentPrefix");
            Check(prefix.IsStatic && prefix.ReturnType.FullName == "System.Boolean" && prefix.Parameters.Count == 1
                && prefix.Parameters[0].ParameterType.FullName == elevator.FullName,
                "candidate-prefix-has-native-elevator-and-boolean-return");
            Instruction[] body = prefix.Body.Instructions.ToArray();
            Check(body.Any(instruction => References(instruction, plugin.FullName, "get_IsClient"))
                && body.Any(instruction => References(instruction, "GameManager", "get_IsFoyer")),
                "candidate-prefix-checks-client-and-native-foyer-sites");
            Check(body.Any(instruction => References(instruction, plugin.FullName, "ReadFoyerRushSelection"))
                && body.Any(instruction => Field(instruction, shortcut.FullName, "IsBossRush"))
                && body.Any(instruction => Field(instruction, plugin.FullName, "RushPaid"))
                && body.Any(instruction => References(instruction, "System.Reflection.FieldInfo", "GetValue")),
                "candidate-prefix-reads-original-selection-and-paid-field");
            int collapse = Array.FindIndex(body, instruction => References(instruction, plugin.FullName, "SetFoyerLobbyCollapsed"));
            int note = Array.FindIndex(body, instruction => References(instruction, plugin.FullName, "NoteLobbyEvent"));
            Check(collapse >= 1 && body[collapse - 1].OpCode == OpCodes.Ldc_I4_0 && note > collapse,
                "candidate-opens-existing-lobby-before-human-notice");
            Check(body.Any(instruction => Literal(instruction, "Boss Rush由主机发起并支付，客机无需付款"))
                && body.Any(instruction => References(instruction, plugin.FullName, "MenuText")),
                "candidate-refusal-uses-real-human-language-notice");
            Check(body[body.Length - 2].OpCode == OpCodes.Ldc_I4_0 && body[body.Length - 1].OpCode == OpCodes.Ret
                && body.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_1),
                "candidate-prefix-keeps-passthrough-and-final-blocking-return");
            Check(!body.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && (method.DeclaringType.FullName == "GameStatsManager"
                    || method.DeclaringType.FullName == "SaveManager"
                    || method.Name == "SetBossRushPaymentValid" || method.Name == "SendWorldPacket"
                    || method.Name == "BroadcastPacket" || method.Name == "TriggerShortcut");
            }), "candidate-prefix-adds-no-account-writer-payment-activation-network-or-departure");
            Check(Method(plugin, "SetFoyerLobbyCollapsed").Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Stfld && Field(instruction, plugin.FullName, "foyerLobbyCollapsed"))
                && Method(plugin, "MenuText").Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldarg_1),
                "candidate-notice-uses-existing-collapse-state-and-chinese-selector");
            Check(Method(plugin, "UpdateFoyerLobby").Body.Instructions.Any(
                    instruction => Field(instruction, plugin.FullName, "foyerLobbyEventLines"))
                && Method(plugin, "UpdateFoyerLobby").Body.Instructions.Any(
                    instruction => Field(instruction, plugin.FullName, "foyerLobbyEvents")),
                "candidate-existing-ui-still-consumes-lobby-event-lines");
            Check(Method(plugin, "FoyerRushAvailable").Body.Instructions.Any(
                    instruction => Field(instruction, plugin.FullName, "RushPaid"))
                && Method(plugin, "FoyerBossRushPrefix").Body.Instructions.Any(
                    instruction => References(instruction, plugin.FullName, "get_IsClient")),
                "candidate-existing-host-paid-gate-and-client-departure-rule-retained");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields
                    .Single(field => field.Name == "Revision").Constant) == 151
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.151.0",
                "candidate-does-not-change-main-protocol-or-plugin-version");
            Console.WriteLine("UNVERIFIABLE native-fsm-resource-eligibility-and-complete-cfg-require-separate-source-and-resource-review");
            Console.WriteLine("UNVERIFIABLE native-payment-absence-and-visible-ui-pixels-not-executed-by-metadata-checker");
        }
        Console.WriteLine("BOSS_RUSH_PAYMENT_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
