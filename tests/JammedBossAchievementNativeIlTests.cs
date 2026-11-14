using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class JammedBossAchievementNativeIlTests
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
    private static bool Calls(Instruction instruction, string owner, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.FullName == owner && method.Name == name;
    }
    private static bool Loads(Instruction instruction, string owner, string name)
    {
        FieldReference field = instruction.Operand as FieldReference;
        return field != null && field.DeclaringType.FullName == owner && field.Name == name;
    }
    private static int? Constant(Instruction instruction)
    {
        if (instruction.OpCode == OpCodes.Ldc_I4) return (int)instruction.Operand;
        if (instruction.OpCode == OpCodes.Ldc_I4_S) return Convert.ToInt32(instruction.Operand);
        if (instruction.OpCode == OpCodes.Ldc_I4_0) return 0;
        if (instruction.OpCode == OpCodes.Ldc_I4_1) return 1;
        return null;
    }
    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition platform = native.MainModule.GetType("PlatformInterface");
            TypeDefinition actor = native.MainModule.GetType("AIActor");
            TypeDefinition health = native.MainModule.GetType("HealthHaver");
            TypeDefinition flags = native.MainModule.GetType("GungeonFlags");
            TypeDefinition achievements = native.MainModule.GetType("Achievement");
            int jammed = Convert.ToInt32(achievements.Fields.Single(field => field.Name == "BEAT_A_JAMMED_BOSS").Constant);
            int glitter = Convert.ToInt32(achievements.Fields.Single(field => field.Name == "KILL_BOSS_WITH_GLITTER").Constant);
            MethodDefinition unlock = Method(platform, "AchievementUnlock");
            Check(unlock.ReturnType.FullName == "System.Void" && unlock.Parameters.Count == 2
                && unlock.Parameters[0].ParameterType.FullName == "Achievement"
                && unlock.Parameters[1].ParameterType.FullName == "System.Int32",
                "native-platform-unlock-instance-signature");
            Instruction[] platformBody = unlock.Body.Instructions.ToArray();
            int mapCall = Array.FindIndex(platformBody, instruction => Calls(instruction, "PlatformInterface", "SetGungeonFlagForAchievement"));
            int platformCall = Array.FindIndex(platformBody, instruction => Calls(instruction, "PlatformInterface", "OnAchievementUnlock"));
            Check(mapCall >= 0 && platformCall > mapCall, "native-mapping-precedes-platform-consumer");
            Check(Convert.ToInt32(flags.Fields.Single(field => field.Name == "ACHIEVEMENT_KILL_JAMMED_BOSS").Constant) == 300024,
                "native-jammed-achievement-flag-is-original-300024");
            Instruction[] mapping = Method(platform, "SetGungeonFlagForAchievement").Body.Instructions.ToArray();
            Check(mapping.Any(instruction => Constant(instruction) == 300024)
                && mapping.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "native-achievement-map-writes-original-flag");
            Instruction[] catchup = Method(platform, "CatchupAchievements").Body.Instructions.ToArray();
            Check(catchup.Any(instruction => Constant(instruction) == 300024)
                && catchup.Any(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")),
                "native-catchup-is-separate-original-old-flag-path");
            Check(Method(actor, "InitializeCallbacks").Body.Instructions.Any(instruction => Calls(instruction, "AIActor", "PreDeath")),
                "native-actor-predeath-callback-is-registered");
            Instruction[] predeath = Method(actor, "PreDeath").Body.Instructions.ToArray();
            Check(predeath.Any(instruction => Calls(instruction, "HealthHaver", "get_IsBoss"))
                && predeath.Any(instruction => Calls(instruction, "AIActor", "get_IsBlackPhantom")),
                "native-predeath-uses-original-boss-and-jammed-qualification");
            Check(predeath.Count(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")) == 2
                && predeath.Any(instruction => Constant(instruction) == jammed)
                && predeath.Any(instruction => Constant(instruction) == glitter),
                "native-predeath-retains-distinct-glitter-and-jammed-calls");
            Check(Method(health, "get_IsBoss").Body.Instructions.Any(instruction => Loads(instruction, "HealthHaver", "bossHealthBar"))
                && Method(health, "get_IsBoss").Body.Instructions.Any(instruction => Constant(instruction) == 0),
                "native-isboss-includes-any-nonzero-healthbar");
            Instruction[] steam = Method(native.MainModule.GetType("PlatformInterfaceSteam"), "OnAchievementUnlock").Body.Instructions.ToArray();
            Check(steam.Any(instruction => Calls(instruction, "Steamworks.SteamUserStats", "SetAchievement")),
                "native-steam-original-api-consumer-exists");
            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] wrapper = Method(plugin, "UnlockSharedJammedBossAchievement").Body.Instructions.ToArray();
            int original = Array.FindIndex(wrapper, instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, plugin.FullName, "PublishSharedBossProgress"));
            Check(original >= 0 && publish > original
                && wrapper.Count(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")) == 1,
                "candidate-wrapper-original-platform-return-before-event");
            Check(Method(plugin, "UnlockSharedJammedBossAchievement").Parameters.Select(parameter => parameter.ParameterType.FullName)
                .SequenceEqual(new[] { "PlatformInterface", "Achievement", "System.Int32" }),
                "candidate-static-wrapper-has-same-original-stack");
            Check(wrapper.Any(instruction => Constant(instruction) == jammed) && wrapper.Any(instruction => Constant(instruction) == 300024)
                && !wrapper.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                    || Calls(instruction, "GameStatsManager", "GetFlag")),
                "candidate-publishes-only-original-jammed-kind-without-host-rewrite-or-old-flag-gate");
            Instruction[] publishBody = Method(plugin, "PublishBossFlagProgress").Body.Instructions.ToArray();
            Check(publishBody.Any(instruction => Calls(instruction, plugin.FullName, "SendWorldPacket"))
                && !publishBody.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                    || Calls(instruction, "PlatformInterface", "AchievementUnlock")),
                "candidate-common-publish-is-pure-delivery");
            string[] deliveryCallers = plugin.Methods.Where(method => method.HasBody
                && method.Body.Instructions.Any(instruction => Calls(instruction, plugin.FullName, "PublishBossFlagProgress")))
                .Select(method => method.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            Check(deliveryCallers.SequenceEqual(new[] {
                "PublishSharedBossProgress", "RegisterStoryPastStat", "RegisterSuperRushMeta",
                "SetPersonalCharacterProgressFlag", "SetSharedBossFlag", "SetStoryPastFlag"
            }), "candidate-shared-delivery-keeps-exact-world-platform-personal-and-story-source-callers");
            Instruction[] ordinary = Method(plugin, "SetSharedBossFlag").Body.Instructions.ToArray();
            Check(ordinary.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1
                && ordinary.Any(instruction => Calls(instruction, plugin.FullName, "PublishBossFlagProgress")),
                "candidate-ordinary-original-flag-source-retained");
            Instruction[] receive = Method(plugin, "HandleBossFlagProgress").Body.Instructions.ToArray();
            Check(receive.Any(instruction => Constant(instruction) == 300024)
                && receive.Count(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5,
                "candidate-client-has-typed-original-platform-and-ordinary-flag-consumers");
            int clientUnlock = Array.FindIndex(receive, instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"));
            int applied = Array.FindIndex(receive, instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "Add" && method.DeclaringType.FullName.Contains("HashSet");
            });
            int ack = Array.FindIndex(receive, instruction => Calls(instruction, plugin.FullName, "SendWorldPacket"));
            Check(clientUnlock >= 0 && applied > clientUnlock && ack > applied,
                "candidate-client-api-before-applied-and-ack");
            Check(!receive.Any(instruction => Calls(instruction, "AIActor", "PreDeath")
                || Calls(instruction, "AIActor", "HandleRewards"))
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "candidate-client-does-not-replay-native-boss-death-and-keeps-two-past-stat-consumers");
            Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PreDeath")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "JammedBossAchievementTranspiler")),
                "candidate-installs-one-predeath-specific-transpiler");
            Check(plugin.NestedTypes.Any(type => type.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "AchievementUnlock")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "UnlockSharedJammedBossAchievement"))),
                "candidate-transpiler-selects-platform-call-and-jammed-wrapper");
            Check(Method(plugin, ".cctor").Body.Instructions.Any(instruction => Constant(instruction) == 300024),
                "candidate-limited-kind-collection-adds-300024");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields
                .Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields
                    .Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-281-protocol-and-plugin-version-match");
        }
        Console.WriteLine("JAMMED_BOSS_ACHIEVEMENT_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
