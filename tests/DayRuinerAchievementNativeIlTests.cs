using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class DayRuinerAchievementNativeIlTests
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
    private static bool CallsAny(Instruction instruction, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.Name == name;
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
        if (instruction.OpCode == OpCodes.Ldc_I4_2) return 2;
        if (instruction.OpCode == OpCodes.Ldc_I4_3) return 3;
        if (instruction.OpCode == OpCodes.Ldc_I4_4) return 4;
        if (instruction.OpCode == OpCodes.Ldc_I4_5) return 5;
        if (instruction.OpCode == OpCodes.Ldc_I4_6) return 6;
        if (instruction.OpCode == OpCodes.Ldc_I4_7) return 7;
        if (instruction.OpCode == OpCodes.Ldc_I4_8) return 8;
        return null;
    }
    private static int IndexOf(Instruction[] body, Func<Instruction, bool> predicate, int start)
    {
        for (int index = start; index < body.Length; index++)
            if (predicate(body[index])) return index;
        return -1;
    }
    private static bool IsSetFlag(Instruction instruction)
    {
        return Calls(instruction, "GameStatsManager", "SetFlag");
    }
    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition actor = native.MainModule.GetType("AIActor");
            TypeDefinition platform = native.MainModule.GetType("PlatformInterface");
            TypeDefinition flags = native.MainModule.GetType("GungeonFlags");
            TypeDefinition achievements = native.MainModule.GetType("Achievement");
            int glitter = Convert.ToInt32(achievements.Fields.Single(field => field.Name == "KILL_BOSS_WITH_GLITTER").Constant);
            int jammed = Convert.ToInt32(achievements.Fields.Single(field => field.Name == "BEAT_A_JAMMED_BOSS").Constant);
            int jammedFlag = Convert.ToInt32(flags.Fields.Single(field => field.Name == "ACHIEVEMENT_KILL_JAMMED_BOSS").Constant);
            Check(glitter == 47 && jammed == 53 && jammedFlag == 300024,
                "native-achievement-values-glitter47-jammed53-and-original-300024");

            MethodDefinition unlock = Method(platform, "AchievementUnlock");
            Check(unlock.ReturnType.FullName == "System.Void" && unlock.Parameters.Count == 2
                && unlock.Parameters[0].ParameterType.FullName == "Achievement"
                && unlock.Parameters[1].ParameterType.FullName == "System.Int32",
                "native-platform-unlock-signature");
            Instruction[] unlockBody = unlock.Body.Instructions.ToArray();
            int mappingCall = IndexOf(unlockBody,
                instruction => Calls(instruction, "PlatformInterface", "SetGungeonFlagForAchievement"), 0);
            int platformCall = IndexOf(unlockBody,
                instruction => Calls(instruction, "PlatformInterface", "OnAchievementUnlock"), 0);
            Check(mappingCall >= 0 && platformCall > mappingCall,
                "native-unlock-maps-before-platform-consumer");
            Check(Method(actor, "InitializeCallbacks").Body.Instructions.Any(
                    instruction => Calls(instruction, "AIActor", "PreDeath")),
                "native-actor-registers-original-predeath");
            Instruction[] predeath = Method(actor, "PreDeath").Body.Instructions.ToArray();
            int bossGuard = IndexOf(predeath, instruction => Calls(instruction, "HealthHaver", "get_IsBoss"), 0);
            int glitterGuard = IndexOf(predeath, instruction => Calls(instruction, "AIActor", "get_HasBeenGlittered"), 0);
            int glitterUnlock = IndexOf(predeath,
                instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"), 0);
            int glitterConstant = IndexOf(predeath, instruction => Constant(instruction) == glitter, 0);
            int phantomGuard = IndexOf(predeath, instruction => Calls(instruction, "AIActor", "get_IsBlackPhantom"), 0);
            int jammedUnlock = IndexOf(predeath,
                instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"), glitterUnlock + 1);
            int jammedConstant = IndexOf(predeath, instruction => Constant(instruction) == jammed, glitterConstant + 1);
            Check(bossGuard >= 0 && bossGuard < glitterGuard && glitterGuard < glitterConstant
                && glitterConstant < glitterUnlock && glitterUnlock < phantomGuard && phantomGuard < jammedConstant
                && jammedConstant < jammedUnlock,
                "native-predeath-glitter-before-jammed-with-original-guard-sites");
            Check(predeath.Count(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")) == 2,
                "native-predeath-retains-two-distinct-original-api-sites");
            TypeDefinition health = native.MainModule.GetType("HealthHaver");
            Check(Method(health, "get_IsBoss").Body.Instructions.Any(instruction => Loads(instruction, "HealthHaver", "bossHealthBar"))
                && Method(health, "get_IsBoss").Body.Instructions.Any(instruction => Constant(instruction) == 0),
                "native-isboss-retains-nonzero-healthbar-including-subboss");
            Check(Method(native.MainModule.GetType("ShaderProjModifier"), "projectile_OnHitEnemy").Body.Instructions.Any(
                    instruction => Calls(instruction, "AIActor", "set_HasBeenGlittered")),
                "native-glitter-hit-source-sets-real-actor-property");
            Instruction[] mapping = Method(platform, "SetGungeonFlagForAchievement").Body.Instructions.ToArray();
            Check(mapping.Any(instruction => Constant(instruction) == jammedFlag) && mapping.Any(IsSetFlag),
                "native-mapping-body-retains-original-300024-write-site");
            Instruction[] catchup = Method(platform, "CatchupAchievements").Body.Instructions.ToArray();
            Check(catchup.Any(instruction => Constant(instruction) == jammedFlag)
                && catchup.Any(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")),
                "native-catchup-retains-original-jammed-flag-and-api-sites");
            Console.WriteLine("UNVERIFIABLE native-glitter-no-flag-and-catchup-absence-require-original-source-review-not-missing-il-constant");
            Check(Method(native.MainModule.GetType("PlatformInterfaceSteam"), "OnAchievementUnlock").Body.Instructions.Any(
                    instruction => Calls(instruction, "Steamworks.SteamUserStats", "SetAchievement")),
                "native-steam-consumer-exists");
            Check(Method(native.MainModule.GetType("PlatformInterfaceGalaxy"), "OnAchievementUnlock").Body.Instructions.Any(
                    instruction => CallsAny(instruction, "SetAchievement")),
                "native-galaxy-consumer-exists");
            Instruction[] genericUnlock = Method(native.MainModule.GetType("PlatformInterfaceGenericPC"), "OnAchievementUnlock")
                .Body.Instructions.ToArray();
            Check(genericUnlock.Length == 1 && genericUnlock[0].OpCode == OpCodes.Ret,
                "native-generic-consumer-is-empty");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition wrapper = Method(plugin, "UnlockSharedJammedBossAchievement");
            Check(wrapper.Parameters.Select(parameter => parameter.ParameterType.FullName)
                    .SequenceEqual(new[] { "PlatformInterface", "Achievement", "System.Int32" }),
                "candidate-wrapper-keeps-original-three-parameter-stack");
            Instruction[] wrapperBody = wrapper.Body.Instructions.ToArray();
            int originalCall = IndexOf(wrapperBody,
                instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"), 0);
            int publishCall = IndexOf(wrapperBody,
                instruction => Calls(instruction, plugin.FullName, "PublishSharedBossProgress"), 0);
            Check(originalCall >= 0 && publishCall > originalCall
                && wrapperBody.Count(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")) == 1,
                "candidate-wrapper-calls-original-api-before-publish");
            Check(!wrapperBody.Any(IsSetFlag), "candidate-wrapper-does-not-write-host-flag-itself");
            Check(wrapperBody.Any(instruction => Constant(instruction) == glitter)
                && wrapperBody.Any(instruction => Constant(instruction) == jammed),
                "candidate-wrapper-branches-use-real-glitter47-and-jammed53");
            MethodDefinition publisher = Method(plugin, "PublishSharedBossProgress");
            Instruction[] publisherBody = publisher.Body.Instructions.ToArray();
            Instruction[] deliveryBody = Method(plugin, "PublishBossFlagProgress").Body.Instructions.ToArray();
            Check(!publisherBody.Any(IsSetFlag)
                && !publisherBody.Any(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"))
                && !publisherBody.Any(instruction => Calls(instruction, "AIActor", "PreDeath")),
                "candidate-publisher-is-delivery-only");
            Check(publisher.Parameters.Any(parameter => parameter.ParameterType.FullName == "System.Nullable`1<Achievement>"),
                "candidate-publisher-carries-optional-typed-achievement");
            int kindOffset = IndexOf(deliveryBody, instruction => Constant(instruction) == 5, 0);
            int valueOffset = IndexOf(deliveryBody, instruction => Constant(instruction) == 16, 0);
            Check(kindOffset >= 0 && valueOffset > kindOffset,
                "candidate-publisher-retains-kind5-and-value16-offset-sites");
            Check(publisherBody.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "get_Value"
                    && method.DeclaringType.FullName == "System.Nullable`1<Achievement>";
            }), "candidate-publisher-reads-typed-achievement-value");
            string[] deliveryCallers = plugin.Methods.Where(method => method.HasBody && method.Body.Instructions.Any(
                instruction => Calls(instruction, plugin.FullName, "PublishBossFlagProgress")))
                .Select(method => method.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            Check(deliveryCallers.SequenceEqual(new[] {
                "PublishSharedBossProgress", "RegisterStoryPastStat", "RegisterSuperRushMeta",
                "SetPersonalCharacterProgressFlag", "SetSharedBossFlag", "SetStoryPastFlag"
            }), "candidate-shared-delivery-keeps-exact-world-platform-personal-and-story-source-callers");
            Instruction[] ordinary = Method(plugin, "SetSharedBossFlag").Body.Instructions.ToArray();
            Check(ordinary.Count(IsSetFlag) == 1 && ordinary.Any(
                    instruction => Calls(instruction, plugin.FullName, "PublishBossFlagProgress")),
                "candidate-ordinary-source-retains-one-original-flag-write");

            Instruction[] receive = Method(plugin, "HandleBossFlagProgress").Body.Instructions.ToArray();
            int typedUnlock = IndexOf(receive, instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"), 0);
            int applied = IndexOf(receive, instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "Add" && method.DeclaringType.FullName.Contains("HashSet");
            }, 0);
            int acknowledge = IndexOf(receive, instruction => Calls(instruction, plugin.FullName, "SendWorldPacket"), 0);
            Check(typedUnlock >= 0 && applied > typedUnlock && acknowledge > applied,
                "candidate-client-typed-api-before-applied-and-ack");
            Check(typedUnlock >= 3 && Constant(receive[typedUnlock - 3]) == 16
                && Calls(receive[typedUnlock - 2], "System.BitConverter", "ToInt32")
                && Constant(receive[typedUnlock - 1]) == 0,
                "candidate-client-typed-path-reads-value16-and-original-default-playerindex");
            Check(!receive.Any(instruction => Calls(instruction, "AIActor", "PreDeath")
                    || Calls(instruction, "AIActor", "HandleRewards")
                    || Calls(instruction, "ShaderProjModifier", "projectile_OnHitEnemy"))
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "candidate-client-does-not-replay-native-ai-actor-shader-and-keeps-two-past-stat-consumers");
            Check(receive.Count(IsSetFlag) == 5, "candidate-client-retains-ordinary-flag-consumer");
            Check(receive.Any(instruction => Constant(instruction) == jammedFlag)
                && receive.Any(instruction => Constant(instruction) == jammed)
                && receive.Count(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")) == 2,
                "candidate-client-retains-original-jammed-api-alongside-typed-api");
            Instruction[] validator = Method(plugin, "BossFlagProgressPacketValid").Body.Instructions.ToArray();
            Check(validator.Any(instruction => Constant(instruction) == 1)
                && validator.Any(instruction => Constant(instruction) == 0),
                "candidate-validator-retains-kind0-and-kind1-sites");
            Check(validator.Any(instruction => CallsAny(instruction, "Contains")),
                "candidate-validator-kind0-uses-original-flag-set");
            Check(validator.Any(instruction => Constant(instruction) == glitter),
                "candidate-validator-kind1-compares-real-glitter47");
            Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(
                    instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PreDeath")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "JammedBossAchievementTranspiler")),
                "candidate-installs-predeath-specific-transpiler");
            Check(plugin.NestedTypes.Any(type => type.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "AchievementUnlock")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "UnlockSharedJammedBossAchievement"))),
                "candidate-transpiler-selects-original-platform-call-and-wrapper");
            int[] expected = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
                10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001, 300024 };
            int[] constants = Method(plugin, ".cctor").Body.Instructions.Select(Constant)
                .Where(value => value.HasValue).Select(value => value.Value).ToArray();
            Check(expected.All(value => constants.Contains(value)),
                "candidate-cctor-contains-original-twenty-two-flags-and-300024-not-exact-set-proof");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields
                    .Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields
                    .Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-280-protocol-and-version-match");
            Check(Convert.ToByte(plugin.Fields.Single(field => field.Name == "MsgBossFlagProgress").Constant) == 0xE9
                && Convert.ToByte(plugin.Fields.Single(field => field.Name == "MsgBossFlagProgressAck").Constant) == 0xEA,
                "candidate-boss-progress-opcodes-unchanged");
            Check(Convert.ToSingle(plugin.Fields.Single(field => field.Name == "BossFlagProgressRetryInterval").Constant) == 0.35f,
                "candidate-original-retry-cadence-retained");
            Check(Method(plugin, "RefreshBossFlagProgressRun").Body.Instructions.Any(instruction => CallsAny(instruction, "Clear"))
                && Method(plugin, "RefreshBossFlagProgressRun").Body.Instructions.Any(
                    instruction => Loads(instruction, plugin.FullName, "bossFlagProgressRun")),
                "candidate-run-scope-still-resets-by-wire-session");
            Check(Method(plugin, "HandleWorldPacket").Body.Instructions.Any(
                    instruction => Calls(instruction, plugin.FullName, "HandleBossFlagProgress"))
                && Method(plugin, "HandleClientWorldPacket").Body.Instructions.Any(
                    instruction => Calls(instruction, plugin.FullName, "HandleBossFlagProgressAck")),
                "candidate-event-and-ack-dispatch-connected");
            Check(Method(plugin, "Update").Body.Instructions.Any(
                    instruction => Calls(instruction, plugin.FullName, "TickBossFlagProgress")),
                "candidate-retry-tick-connected");
        }
        Console.WriteLine("DAY_RUINER_ACHIEVEMENT_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
