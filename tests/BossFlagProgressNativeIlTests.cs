using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BossFlagProgressNativeIlTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++; if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        return type.Methods.Single(method => method.Name == name);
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
            MethodDefinition setFlag = Method(manager, "SetFlag");
            Check(setFlag.ReturnType.FullName == "System.Void" && setFlag.Parameters.Count == 2
                && setFlag.Parameters[0].ParameterType.FullName == "GungeonFlags" && setFlag.Parameters[1].ParameterType.FullName == "System.Boolean",
                "native-setflag-original-signature");
            Check(setFlag.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "Add" && method.DeclaringType.FullName.Contains("HashSet");
            }) && setFlag.Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "HandleFlagAchievements")),
                "native-setflag-retains-own-flags-and-achievements");
            Check(setFlag.Body.Instructions.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "m_beastmode";
            }), "native-setflag-has-own-beastmode-options-consumer");
            TypeDefinition actor = native.MainModule.GetType("AIActor");
            Instruction[] rewards = Method(actor, "HandleRewards").Body.Instructions.ToArray();
            Check(rewards.Any(instruction => Calls(instruction, "AIActor", "get_IsTransmogrified"))
                && rewards.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "FlagToSetOnDeath";
                }) && rewards.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "native-actor-reward-qualification-and-dynamic-bound-flag-source");
            Instruction[] bro = Method(native.MainModule.GetType("BulletBroDeathController"), "OnDeath").Body.Instructions.ToArray();
            Check(bro.Any(instruction => Calls(instruction, "BroController", "GetOtherBro"))
                && bro.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag"))
                && bro.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(instruction.Operand) == 10010),
                "native-last-bro-direct-writer-is-original-10010");
            Instruction[] statues = Method(native.MainModule.GetType("BossStatuesController"), "OnStatueDeath").Body.Instructions.ToArray();
            Check(statues.Any(instruction => Calls(instruction, "BossStatuesController", "get_NumLivingStatues"))
                && statues.Any(instruction => Calls(instruction, "BossStatuesController", "set_NumLivingStatues"))
                && statues.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag"))
                && statues.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(instruction.Operand) == 10160),
                "native-final-statue-direct-writer-is-original-10160");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] wrapper = Method(plugin, "SetSharedBossFlag").Body.Instructions.ToArray();
            int originalWrite = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetFlag"));
            int send = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SendWorldPacket"));
            Check(originalWrite >= 0 && send > originalWrite
                && wrapper.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1,
                "candidate-wrapper-keeps-one-original-flag-write-before-publishing");
            Check(!wrapper.Any(instruction => Calls(instruction, "GameStatsManager", "GetFlag")
                || Calls(instruction, "MonsterHuntProgress", "ProcessKill") || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "candidate-source-does-not-use-old-flag-hunt-or-stat-as-qualification");
            int[] expected = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
                10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001 };
            int[] constants = Method(plugin, ".cctor").Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ldc_I4)
                .Select(instruction => Convert.ToInt32(instruction.Operand)).ToArray();
            Check(expected.All(value => constants.Contains(value)), "candidate-static-collection-includes-all-twenty-two-bound-flags");
            foreach (string source in new[] { "HandleRewards", "OnDeath", "OnStatueDeath" })
                Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == source)
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                        && (string)instruction.Operand == "BossFlagProgressTranspiler")), "candidate-installs-source-" + source);
            Check(plugin.NestedTypes.Any(type => type.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetFlag")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetSharedBossFlag"))),
                "candidate-transpiler-selects-original-setflag-call-and-wrapper");
            Instruction[] receive = Method(plugin, "HandleBossFlagProgress").Body.Instructions.ToArray();
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && !receive.Any(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")
                    || Calls(instruction, "AIActor", "HandleRewards")), "candidate-client-only-consumes-world-own-character-and-blessing-flags");
            Check(Method(plugin, "HandleWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgress"))
                && Method(plugin, "HandleClientWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgressAck")), "candidate-event-and-ack-dispatch-connected");
            Check(Method(plugin, "Update").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "TickBossFlagProgress"))
                && Method(plugin, "ResetLocalSessionState").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "RefreshBossFlagProgressRun")), "candidate-tick-and-explicit-session-reset-connected");
            TypeDefinition protocol = candidate.MainModule.GetType("EtgMultiplayer.WireProtocol");
            Check(Convert.ToByte(protocol.Fields.Single(field => field.Name == "Revision").Constant) == 217
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.217.0",
                "candidate-revision-and-version-match");
            Check(receive.Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && receive.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.DeclaringType.FullName == "PlayerController" && field.Name == "characterIdentity";
                }), "candidate-character-condition-reads-own-native-primary-player");
            int[] receiveConstants = receive.Where(instruction => instruction.OpCode == OpCodes.Ldc_I4)
                .Select(instruction => Convert.ToInt32(instruction.Operand)).ToArray();
            Check(new[] { 10500, 19001, 10501, 10502, 10504 }.All(value => receiveConstants.Contains(value)),
                "candidate-keeps-two-dragun-sources-and-three-original-character-flags");
            Check(!receive.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && (method.Name == "get_IsAlive" || method.Name == "get_IsDead" || method.Name == "GetOtherPlayer");
            }), "candidate-does-not-add-alive-or-other-player-condition");
            Check(Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field =>
                field.Name == "SORCERESS_BLESSED_MODE_COMPLETE").Constant) == 55515,
                "native-blessing-completion-is-original-55515");
            int nativeBlessing = Array.FindIndex(rewards, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 55515);
            Check(nativeBlessing >= 6 && rewards.Skip(nativeBlessing - 6).Take(6).Any(instruction =>
                Calls(instruction, "GameManager", "get_BestActivePlayer"))
                && rewards.Skip(nativeBlessing - 6).Take(6).Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.DeclaringType.FullName == "PlayerController"
                        && field.Name == "CharacterUsesRandomGuns";
                }) && rewards.Skip(nativeBlessing - 6).Take(6).Any(instruction =>
                    instruction.OpCode == OpCodes.Brfalse || instruction.OpCode == OpCodes.Brfalse_S)
                && Calls(rewards[nativeBlessing + 2], "GameStatsManager", "SetFlag"),
                "native-local-blessing-predicate-precedes-55515-writer-local-il");
            int candidateBlessing = Array.FindIndex(receive, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 55515);
            Check(candidateBlessing >= 6 && receive.Skip(candidateBlessing - 6).Take(6).Any(instruction =>
                Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && receive.Skip(candidateBlessing - 6).Take(6).Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.DeclaringType.FullName == "PlayerController"
                        && field.Name == "CharacterUsesRandomGuns";
                }) && receive.Skip(candidateBlessing - 6).Take(6).Any(instruction =>
                    instruction.OpCode == OpCodes.Brfalse || instruction.OpCode == OpCodes.Brfalse_S)
                && Calls(receive[candidateBlessing + 2], "GameStatsManager", "SetFlag"),
                "candidate-own-primary-blessing-predicate-precedes-55515-writer-local-il");
            Check(!constants.Contains(55515) && !wrapper.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "CharacterUsesRandomGuns";
            }), "personal-blessing-is-not-a-shared-world-flag-or-host-qualification");
        }
        Console.WriteLine("BOSS_FLAG_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
