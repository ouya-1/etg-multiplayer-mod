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
            int send = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(originalWrite >= 0 && send > originalWrite
                && wrapper.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1,
                "candidate-wrapper-keeps-one-original-flag-write-before-publishing");
            Check(!wrapper.Any(instruction => Calls(instruction, "GameStatsManager", "GetFlag")
                || Calls(instruction, "MonsterHuntProgress", "ProcessKill") || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "candidate-source-does-not-use-old-flag-hunt-or-stat-as-qualification");
            int[] expected = { 10000, 10010, 10100, 10110, 10120, 10130, 10140, 10150, 10160, 10170, 10180,
                10190, 10200, 10220, 10300, 10400, 10500, 10505, 10600, 10601, 10602, 19001, 57503, 30022, 19700,
                56515, 56530, 56525, 10503, 57003 };
            int[] constants = Method(plugin, ".cctor").Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ldc_I4)
                .Select(instruction => Convert.ToInt32(instruction.Operand)).ToArray();
            Check(expected.All(value => constants.Contains(value)), "candidate-static-collection-keeps-boss-flags-and-original-rainbow-completion");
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
            Instruction[] statWrites = receive.Where(instruction => Calls(instruction,
                "GameStatsManager", "RegisterStatChange")).ToArray();
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                    && ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                    && ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5
                && statWrites.Length == 2 && statWrites.Select(instruction => {
                    Instruction amount = instruction.Previous;
                    Instruction stat = amount.Previous;
                    return amount.OpCode == OpCodes.Ldc_R4
                        && (stat.OpCode == OpCodes.Ldc_I4 || stat.OpCode == OpCodes.Ldc_I4_S)
                        ? Convert.ToInt32(stat.Operand) + ":" + Convert.ToSingle(amount.Operand).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                        : "unexpected-stat-stack";
                }).SequenceEqual(new[] { "25:10", "50:1" })
                && !receive.Any(instruction => Calls(instruction, "AIActor", "HandleRewards")),
                "candidate-client-keeps-original-world-character-and-finite-stat-consumers");
            Check(Method(plugin, "HandleWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgress"))
                && Method(plugin, "HandleClientWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgressAck")), "candidate-event-and-ack-dispatch-connected");
            Check(Method(plugin, "Update").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "TickBossFlagProgress"))
                && Method(plugin, "ResetLocalSessionState").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "RefreshBossFlagProgressRun")), "candidate-tick-and-explicit-session-reset-connected");
            TypeDefinition protocol = candidate.MainModule.GetType("EtgMultiplayer.WireProtocol");
            Check(Convert.ToByte(protocol.Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(protocol.Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 280
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.280.0",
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
            foreach (string controllerName in new[] { "DraGunDeathController", "AdvancedDraGunDeathController" })
            {
                MethodDefinition factory = Method(native.MainModule.GetType(controllerName), "OnDeathExplosionsCR");
                MethodReference constructor = (MethodReference)factory.Body.Instructions.Single(instruction => instruction.OpCode == OpCodes.Newobj).Operand;
                TypeDefinition iterator = constructor.DeclaringType.Resolve();
                Instruction[] ending = Method(iterator, "MoveNext").Body.Instructions.ToArray();
                int predicate = Array.FindIndex(ending, instruction => Calls(instruction, "GameStatsManager", "get_IsRainbowRun"));
                int rainbowFlag = Array.FindIndex(ending, instruction => instruction.OpCode == OpCodes.Ldc_I4
                    && Convert.ToInt32(instruction.Operand) == 57503);
                Check(!factory.Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag"))
                    && predicate >= 0 && rainbowFlag > predicate && Calls(ending[rainbowFlag + 2], "GameStatsManager", "SetFlag"),
                    "original-rainbow-terminal-writer-is-in-real-iterator-" + controllerName);
                Instruction branch = ending[predicate + 1];
                Instruction destination = branch.Operand as Instruction;
                Check(branch.OpCode.FlowControl == FlowControl.Cond_Branch && destination != null
                    && destination.Offset > ending[rainbowFlag + 2].Offset,
                    "original-rainbow-predicate-can-skip-terminal-award-" + controllerName);
                Check(plugin.Methods.Any(method => method.HasBody
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldtoken
                        && instruction.Operand is TypeReference && ((TypeReference)instruction.Operand).FullName == controllerName)
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                        && (string)instruction.Operand == "OnDeathExplosionsCR")
                    && method.Body.Instructions.Any(instruction => Calls(instruction, "HarmonyLib.AccessTools", "EnumeratorMoveNext"))
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                        && (string)instruction.Operand == "BossFlagProgressTranspiler")),
                    "candidate-installs-real-terminal-movenext-" + controllerName);
                int firstFlag = Array.FindIndex(ending, instruction => instruction.OpCode == OpCodes.Ldc_I4
                    && Convert.ToInt32(instruction.Operand) == 30022);
                int secondFlag = Array.FindIndex(ending, instruction => instruction.OpCode == OpCodes.Ldc_I4
                    && Convert.ToInt32(instruction.Operand) == 19700);
                int modeCheck = Array.FindLastIndex(ending, firstFlag, instruction => Calls(instruction, "GameManager", "get_CurrentGameMode"));
                Instruction modeBranch = ending[modeCheck + 2];
                Instruction skip = modeBranch.Operand as Instruction;
                Check(modeCheck >= 0 && ending[modeCheck + 1].OpCode == OpCodes.Ldc_I4_2
                    && modeBranch.OpCode == OpCodes.Bne_Un && skip != null && skip.Offset > ending[secondFlag + 2].Offset,
                    "original-bossrush-award-gate-is-mode-two-not-early-ui-" + controllerName);
                int victory = Array.FindIndex(ending, secondFlag, instruction => Calls(instruction, "AmmonomiconController", "OpenAmmonomicon"));
                Check(firstFlag >= 0 && secondFlag > firstFlag && victory > secondFlag
                    && Calls(ending[firstFlag + 2], "GameStatsManager", "SetFlag")
                    && Calls(ending[secondFlag + 2], "GameStatsManager", "SetFlag")
                    && ending[firstFlag + 1].OpCode == OpCodes.Ldc_I4_1 && ending[secondFlag + 1].OpCode == OpCodes.Ldc_I4_1,
                    "original-bossrush-two-flags-keep-true-order-before-victory-" + controllerName);
            }
            Check(!receive.Any(instruction => Calls(instruction, "GameStatsManager", "get_IsRainbowRun")),
                "client-consumes-original-event-without-recomputing-rainbow-mode");
            Check(!receive.Any(instruction => Calls(instruction, "GameManager", "get_CurrentGameMode")),
                "client-consumes-original-bossrush-events-without-local-mode-check");
            Instruction[] cleared = Method(native.MainModule.GetType("Dungeonator.Dungeon"), "FloorCleared").Body.Instructions.ToArray();
            int overrideState = Array.FindIndex(cleared, instruction => Calls(instruction, "GameManager", "get_CurrentLevelOverrideState"));
            Check(cleared[overrideState + 1].OpCode == OpCodes.Brfalse && cleared[overrideState + 2].OpCode == OpCodes.Ret,
                "original-floor-cleared-keeps-nonordinary-override-return");
            int active = Array.FindIndex(cleared, instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).FullName == "System.Boolean ChallengeManager::CHALLENGE_MODE_ACTIVE");
            int complete = Array.FindIndex(cleared, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 56515);
            int item = Array.FindIndex(cleared, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 56530);
            int mega = Array.FindIndex(cleared, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 56525);
            Check(cleared[active + 1].OpCode == OpCodes.Brfalse
                && ((Instruction)cleared[active + 1].Operand).Offset > cleared[mega + 2].Offset
                && cleared[active + 5].OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(cleared[active + 5].Operand) == 64
                && cleared[active + 6].OpCode == OpCodes.Bne_Un
                && ((Instruction)cleared[active + 6].Operand).Offset > cleared[mega + 2].Offset,
                "original-challenge-completion-keeps-active-and-forge-gates");
            Check(complete > active && item > complete && mega > item
                && new[] { complete, item, mega }.All(index => cleared[index + 1].OpCode == OpCodes.Ldc_I4_1
                    && Calls(cleared[index + 2], "GameStatsManager", "SetFlag")),
                "original-floor-challenge-three-flags-keep-true-and-write-order");
            Check(cleared[item + 4].Operand is FieldReference
                && ((FieldReference)cleared[item + 4].Operand).Name == "ChallengeMode"
                && cleared[item + 5].OpCode == OpCodes.Ldc_I4_2 && cleared[item + 6].OpCode == OpCodes.Bne_Un
                && ((Instruction)cleared[item + 6].Operand).Offset > cleared[mega + 2].Offset,
                "original-mega-flag-keeps-only-mega-two-condition");
            Check(plugin.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldtoken
                    && instruction.Operand is TypeReference && ((TypeReference)instruction.Operand).FullName == "Dungeonator.Dungeon")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "FloorCleared")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "BossFlagProgressTranspiler")),
                "candidate-installs-original-floor-cleared-transpiler-source");
            Check(!receive.Any(instruction => Calls(instruction, "Dungeonator.Dungeon", "FloorCleared")
                || Calls(instruction, "ChallengeManager", "get_Instance") || (instruction.Operand is FieldReference
                    && ((FieldReference)instruction.Operand).DeclaringType.FullName == "ChallengeManager")),
                "client-challenge-consumption-does-not-replay-floor-or-rejudge-local-challenge");
            MethodDefinition attemptFactory = Method(native.MainModule.GetType("ChallengeManager"), "Start");
            MethodReference attemptConstructor = (MethodReference)attemptFactory.Body.Instructions.Single(instruction => instruction.OpCode == OpCodes.Newobj).Operand;
            Instruction[] attempt = Method(attemptConstructor.DeclaringType.Resolve(), "MoveNext").Body.Instructions.ToArray();
            Check(attempt.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(instruction.Operand) == 56530)
                && attempt.Any(instruction => Calls(instruction, "GameStatsManager", "GetPlayerStatValue"))
                && attempt.Any(instruction => instruction.OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(instruction.Operand) == 30f),
                "native-thirty-attempt-chaos-unlock-remains-a-distinct-source");
            int turbo = Array.FindIndex(rewards, instruction => Calls(instruction, "GameManager", "get_IsTurboMode"));
            int turboDragun = Array.FindIndex(rewards, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 10503);
            int tonic = Array.FindIndex(rewards, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 57003);
            Check(rewards[turbo + 1].OpCode == OpCodes.Brfalse
                && ((Instruction)rewards[turbo + 1].Operand).Offset > rewards[tonic + 2].Offset,
                "original-turbo-predicate-can-skip-both-completion-flags");
            Check(turboDragun > turbo && tonic > turboDragun
                && new[] { turboDragun, tonic }.All(index => rewards[index + 1].OpCode == OpCodes.Ldc_I4_1
                    && Calls(rewards[index + 2], "GameStatsManager", "SetFlag")),
                "original-turbo-two-flags-keep-true-and-write-order");
            Instruction[] turboMode = Method(native.MainModule.GetType("GameManager"), "get_IsTurboMode").Body.Instructions.ToArray();
            Check(turboMode.Any(instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).DeclaringType.FullName == "GameStatsManager"
                && ((FieldReference)instruction.Operand).Name == "isTurboMode"),
                "original-turbo-mode-reads-native-local-toggle");
            Check(!receive.Any(instruction => Calls(instruction, "GameManager", "get_IsTurboMode")
                || (instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "isTurboMode")),
                "client-consumes-original-turbo-events-without-recomputing-local-toggle");
            Instruction[] achievements = Method(manager, "HandleFlagAchievements").Body.Instructions.ToArray();
            int turboAchievement = Array.FindIndex(achievements, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 10503);
            int achievementCode = Convert.ToInt32(native.MainModule.GetType("Achievement").Fields.Single(field => field.Name == "COMPLETE_GAME_WITH_TURBO_MODE").Constant);
            Check(achievements[turboAchievement + 4].OpCode == OpCodes.Ldc_I4_S
                && Convert.ToInt32(achievements[turboAchievement + 4].Operand) == achievementCode
                && Calls(achievements[turboAchievement + 6], "PlatformInterface", "AchievementUnlock"),
                "native-turbo-flag-retains-original-achievement-consumer");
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
