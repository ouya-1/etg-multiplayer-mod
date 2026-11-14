using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class SuperRushMetaNativeIlTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    private static bool Calls(Instruction instruction, string owner, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.FullName == owner && method.Name == name;
    }

    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            TypeDefinition stats = native.MainModule.GetType("GameStats");
            TypeDefinition director = native.MainModule.GetType("InfinilichDeathController");
            TypeDefinition iterator = director.NestedTypes.Single(type => type.Name == "<OnDeathExplosionsCR>c__Iterator1");
            Instruction[] death = iterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Check(Convert.ToInt32(native.MainModule.GetType("TrackedStats").Fields.Single(field => field.Name == "META_CURRENCY").Constant) == 25,
                "native-meta-stat-is-original25");
            Instruction[] metaCalls = death.Where(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")).ToArray();
            Check(metaCalls.Length == 1 && metaCalls[0].Offset == 0x03b4 && metaCalls[0].OpCode == OpCodes.Callvirt,
                "native-infinilich-iterator-has-one-original-stat-call");
            int sourceIndex = Array.IndexOf(death, metaCalls.Single());
            MethodReference sourceMethod = (MethodReference)metaCalls[0].Operand;
            Check(sourceMethod.Parameters.Count == 2 && sourceMethod.Parameters[0].ParameterType.FullName == "TrackedStats"
                && sourceMethod.Parameters[1].ParameterType.FullName == "System.Single" && sourceMethod.ReturnType.FullName == "System.Void",
                "native-meta-call-is-exact-trackedstat-float-instance-signature");
            Check(Calls(death[sourceIndex - 3], "GameStatsManager", "get_Instance")
                && Convert.ToInt32(death[sourceIndex - 2].Operand) == 25
                && death[sourceIndex - 1].OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(death[sourceIndex - 1].Operand) == 10f,
                "native-meta-source-stack-is-manager-stat25-float10");
            Instruction gate = death.Single(instruction => instruction.Offset == 0x0347);
            Check(Calls(death.Single(instruction => instruction.Offset == 0x0341), "GameManager", "get_CurrentGameMode")
                && death.Single(instruction => instruction.Offset == 0x0346).OpCode == OpCodes.Ldc_I4_3
                && gate.OpCode == OpCodes.Bne_Un && ((Instruction)gate.Operand).Offset == 0x0437,
                "native-mode3-gate-remains-before-the-complete-super-tail");
            int clockhair = Array.FindIndex(death, instruction => Calls(instruction, "InfinilichDeathController", "HandleClockhair"));
            int restart = Array.FindIndex(death, instruction => Calls(instruction, "GameManager", "QuickRestart"));
            int victory = Array.FindIndex(death, instruction => Calls(instruction, "AmmonomiconController", "OpenAmmonomicon"));
            Check(clockhair >= 0 && restart > clockhair && death[restart].Offset < gate.Offset && victory > sourceIndex,
                "native-clockhair-restart-and-victory-surround-original-meta-source");
            Check(death.Any(instruction => instruction.Offset == 0x0393 && Calls(instruction, "GameStatsManager", "SetFlag"))
                && death.Any(instruction => instruction.Offset == 0x03a3 && Calls(instruction, "GameStatsManager", "SetFlag"))
                && death.Any(instruction => instruction.Offset == 0x012e && Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")),
                "native-world-and-personal-calls-remain-independent-of-meta");

            Instruction[] active = manager.Methods.Single(method => method.Name == "get_IsInSession").Body.Instructions.ToArray();
            Check(active.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Ldfld && field != null && field.Name == "m_sessionStats";
            }) && !active.Any(instruction => instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt),
                "native-isinsession-reads-session-field-without-callback");
            Instruction[] register = manager.Methods.Single(method => method.Name == "RegisterStatChange").Body.Instructions.ToArray();
            int increment = Array.FindIndex(register, instruction => Calls(instruction, "GameStats", "IncrementStat"));
            int previous = Array.FindIndex(register, instruction => Calls(instruction, "GameStatsManager", "GetPlayerStatValue"));
            Check(increment > previous && previous >= 0
                && register.Count(instruction => Calls(instruction, "GameStats", "IncrementStat")) == 1,
                "native-register-has-one-increment-after-original-old-value-read");
            Instruction sessionRead = register.First(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Ldfld && field != null && field.Name == "m_sessionStats";
            });
            Instruction noSessionLog = register.Single(instruction => Calls(instruction, "UnityEngine.Debug", "LogError"));
            Check((sessionRead.Next.OpCode == OpCodes.Brtrue || sessionRead.Next.OpCode == OpCodes.Brtrue_S)
                && sessionRead.Next.Next.OpCode == OpCodes.Ldstr && sessionRead.Next.Next.Next == noSessionLog
                && noSessionLog.Next.OpCode == OpCodes.Ret && noSessionLog.Next.Offset < register[increment].Offset
                && sessionRead.Next.Operand == noSessionLog.Next.Next,
                "native-no-session-logs-and-returns-before-increment");
            Check(register.Take(increment).Any(instruction => Calls(instruction, "System.Single", "IsNaN"))
                && register.Take(increment).Any(instruction => Calls(instruction, "System.Single", "IsInfinity"))
                && register.Take(increment).Any(instruction => instruction.OpCode == OpCodes.Ldc_R4
                    && Convert.ToSingle(instruction.Operand) == 10000f), "native-value-filter-is-original-finite-10000-limit");
            Check(Array.FindIndex(register, instruction => Calls(instruction, "GameStatsManager", "HandleStatAchievements")) > increment
                && Array.FindIndex(register, instruction => Calls(instruction, "GameStatsManager", "HandleIncrementPlatformStat")) > increment,
                "native-stat-and-platform-side-effects-follow-increment");
            Instruction[] getter = manager.Methods.Single(method => method.Name == "GetPlayerStatValue").Body.Instructions.ToArray();
            Check(!getter.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "m_sessionStats";
            }) && getter.Any(instruction => Calls(instruction, "GameStats", "GetStatValue")),
                "native-prior-total-read-does-not-replace-session-stats");
            Instruction[] incrementBody = stats.Methods.Single(method => method.Name == "IncrementStat").Body.Instructions.ToArray();
            Check(incrementBody.Any(instruction => instruction.OpCode == OpCodes.Add)
                && incrementBody.Any(instruction => {
                    MethodReference method = instruction.Operand as MethodReference;
                    return method != null && method.Name == "set_Item";
                }) && incrementBody.Any(instruction => {
                    MethodReference method = instruction.Operand as MethodReference;
                    return method != null && method.Name == "Add";
                }), "native-increment-updates-existing-or-new-dictionary-value");
            Check(stats.Methods.Single(method => method.Name == "AddStats").Body.Instructions.Any(instruction =>
                Calls(instruction, "GameStats", "IncrementStat")) && !stats.Methods.Single(method => method.Name == "AddStats")
                .Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "native-history-merge-is-not-super-source-wrapper");
            Check(native.MainModule.GetType("CurrencyPickup").Methods.Single(method => method.Name == "Pickup")
                .Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "native-physical-meta-pickup-remains-separate-caller");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] wrapper = plugin.Methods.Single(method => method.Name == "RegisterSuperRushMeta").Body.Instructions.ToArray();
            int activeRead = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "get_IsInSession"));
            int originalCall = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(activeRead >= 0 && originalCall > activeRead && publish > originalCall
                && wrapper.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1,
                "candidate-samples-session-before-one-original-writer-and-publishes-after");
            Check(wrapper[publish - 1].OpCode == OpCodes.Ldc_I4_3
                && wrapper[originalCall - 3].OpCode == OpCodes.Ldarg_0
                && wrapper[originalCall - 2].OpCode == OpCodes.Ldarg_1
                && wrapper[originalCall - 1].OpCode == OpCodes.Ldarg_2,
                "candidate-wrapper-forwards-original-stack-and-emits-meta-kind3");
            Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Count(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "OnDeathExplosionsCR") == 4
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "SuperRushMetaProgressTranspiler")),
                "candidate-installs-third-source-transpiler-on-original-generated-iterator");
            Check(plugin.NestedTypes.Where(type => type.Name.Contains("SuperRushMetaProgressTranspiler")).Any(type =>
                type.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "RegisterStatChange")
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldtoken
                        && instruction.Operand is TypeReference && ((TypeReference)instruction.Operand).FullName == "System.Single"))),
                "candidate-meta-matcher-binds-exact-float-overload");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            int clientActive = Array.FindIndex(receive, instruction => Calls(instruction, "GameStatsManager", "get_IsInSession"));
            int clientWrite = Array.FindIndex(receive, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            int acknowledgment = Array.FindIndex(receive, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SendWorldPacket"));
            Check(clientActive >= 0 && clientWrite > clientActive && acknowledgment > clientWrite
                && receive.Skip(clientActive).Take(clientWrite - clientActive).Any(instruction => instruction.OpCode == OpCodes.Ret),
                "candidate-no-session-client-returns-before-meta-write-and-ack");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2
                && receive[clientWrite - 1].OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(receive[clientWrite - 1].Operand) == 10f
                && Convert.ToInt32(receive[clientWrite - 2].Operand) == 25,
                "candidate-client-adds-original-stat25-and-ten-once");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 7,
                "candidate-retains-independent-world-and-personal-consumers");
            Check(!plugin.Methods.Where(method => method.Name == "RegisterSuperRushMeta" || method.Name == "HandleBossFlagProgress")
                .Any(method => method.Body.Instructions.Any(instruction => Calls(instruction, "SaveManager", "Save")
                    || Calls(instruction, "GameStatsManager", "Save") || Calls(instruction, "GameStats", "AddStats"))),
                "candidate-adds-no-save-migration-or-history-copy");
            Check(plugin.Methods.Single(method => method.Name == "PastSceneDeathPrefix").Body.Instructions.Any(instruction =>
                Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && plugin.Methods.Single(method => method.Name == ".cctor").Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "InfinilichDeathController"),
                "candidate-keeps-required-host-only-infinilich-parent");
            Check(plugin.Methods.Single(method => method.Name == "HandleWorldPacket").Body.Instructions.Any(instruction =>
                Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgress"))
                && plugin.Methods.Single(method => method.Name == "HandleClientWorldPacket").Body.Instructions.Any(instruction =>
                    Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgressAck")),
                "candidate-existing-event-and-ack-dispatch-remain-connected");
            Check(plugin.Methods.Single(method => method.Name == "Update").Body.Instructions.Any(instruction =>
                Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "TickBossFlagProgress")),
                "candidate-existing-unscaled-retry-is-still-ticked");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-protocol-and-plugin-use278");
        }
        Console.WriteLine("SUPER_RUSH_META_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
