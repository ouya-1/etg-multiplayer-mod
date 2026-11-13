using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class EnemyKillProgressNativeIlTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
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
            TypeDefinition actor = native.MainModule.GetType("AIActor");
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            TypeDefinition stats = native.MainModule.GetType("GameStats");
            MethodDefinition register = Method(manager, "RegisterStatChange");
            Check(register.ReturnType.FullName == "System.Void" && register.Parameters.Count == 2
                && register.Parameters[0].ParameterType.FullName == "TrackedStats"
                && register.Parameters[1].ParameterType.FullName == "System.Single", "native-live-stat-writer-signature");
            Instruction[] writer = register.Body.Instructions.ToArray();
            int increment = Array.FindIndex(writer, instruction => Calls(instruction, "GameStats", "IncrementStat"));
            Check(increment >= 0 && writer.Count(instruction => Calls(instruction, "GameStats", "IncrementStat")) == 1,
                "native-register-has-one-real-counter-increment-call");
            Check(writer.Take(increment).Any(instruction => Calls(instruction, "System.Single", "IsNaN"))
                && writer.Take(increment).Any(instruction => Calls(instruction, "System.Single", "IsInfinity"))
                && writer.Take(increment).Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "m_sessionStats";
                }), "native-session-and-value-gates-precede-counter-write");
            Check(writer.Skip(increment + 1).Any(instruction => Calls(instruction, "GameStatsManager", "HandleStatAchievements"))
                && writer.Skip(increment + 1).Any(instruction => Calls(instruction, "GameStatsManager", "HandleIncrementPlatformStat")),
                "native-counter-write-precedes-achievements-and-platform-side-effects");
            Check(Method(stats, "AddStats").Body.Instructions.Any(instruction => Calls(instruction, "GameStats", "IncrementStat"))
                && !Method(stats, "AddStats").Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "native-historical-addstats-does-not-enter-live-register");
            Instruction[] rewards = Method(actor, "HandleRewards").Body.Instructions.ToArray();
            int killWrite = Array.FindIndex(rewards, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            Check(killWrite >= 2 && rewards[killWrite - 1].OpCode == OpCodes.Ldc_R4
                && Convert.ToSingle(rewards[killWrite - 1].Operand) == 1f
                && Convert.ToInt32(rewards[killWrite - 2].Operand) == 22,
                "native-ai-reward-writes-enemies-killed-original-one");
            Check(rewards.Take(killWrite).Any(instruction => Calls(instruction, "MonsterHuntProgress", "ProcessKill"))
                && rewards.Take(killWrite).Any(instruction => Calls(instruction, "AIActor", "get_IsTransmogrified")),
                "native-hunt-and-qualification-precede-enemy-stat-writer");
            Check(rewards.Skip(killWrite + 1).Any(instruction => Calls(instruction, "AIActor", "HandleLootPinata")),
                "native-stat-writer-precedes-loot-not-whole-reward-success");
            Check(Method(actor, "ForceDeath").Body.Instructions.Any(instruction => Calls(instruction, "AIActor", "HandleRewards"))
                && Method(actor, "EraseFromExistenceWithRewards").Body.Instructions.Any(instruction => Calls(instruction, "AIActor", "HandleRewards"))
                && Method(actor, "Transmogrify").Body.Instructions.Any(instruction => Calls(instruction, "AIActor", "HandleRewards")),
                "native-force-erase-and-original-transformation-sources-remain");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition recorded = Method(plugin, "EnemyKillStatRecorded");
            Check(recorded.IsStatic && recorded.Parameters.Count == 1 && recorded.Parameters[0].ParameterType.FullName == "TrackedStats",
                "candidate-observer-binds-original-stat-type");
            Check(!recorded.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && (method.DeclaringType.FullName == "GameStatsManager"
                    || method.DeclaringType.FullName == "MonsterHuntProgress" || method.DeclaringType.FullName == "AIActor");
            }), "candidate-source-does-not-rewrite-host-or-replay-hunt-and-rewards");
            Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "RegisterStatChange")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "EnemyKillStatTranspiler")), "candidate-harmony-installs-live-register-transpiler");
            Check(plugin.NestedTypes.Any(type => type.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "IncrementStat")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "EnemyKillStatRecorded"))), "candidate-transpiler-targets-real-counter-call-and-observer");
            Instruction[] receive = Method(plugin, "HandleEnemyKillProgress").Body.Instructions.ToArray();
            int clientWrite = Array.FindIndex(receive, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            Check(clientWrite >= 2 && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1
                && receive[clientWrite - 1].OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(receive[clientWrite - 1].Operand) == 1f
                && receive.Any(instruction => Calls(instruction, "System.BitConverter", "ToInt32")),
                "candidate-client-consumes-original-packet-stat-one-once");
            Check(!receive.Any(instruction => Calls(instruction, "MonsterHuntProgress", "ForceIncrementKillCount")
                || Calls(instruction, "AIActor", "HandleRewards") || Calls(instruction, "GameStatsManager", "SetStat")
                || Calls(instruction, "GameStatsManager", "SetFlag")), "candidate-client-does-not-replay-hunt-total-flags-or-loot");
            Check(Method(plugin, "HandleWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "HandleEnemyKillProgress"))
                && Method(plugin, "HandleClientWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "HandleEnemyKillProgressAck")), "candidate-event-and-ack-dispatch-connected");
            Check(Method(plugin, "Update").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "TickEnemyKillProgress"))
                && Method(plugin, "ResetLocalSessionState").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "RefreshEnemyKillProgressRun")), "candidate-tick-and-explicit-session-reset-connected");
            TypeDefinition protocol = candidate.MainModule.GetType("EtgMultiplayer.WireProtocol");
            Check(Convert.ToByte(protocol.Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(protocol.Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 275
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.275.0",
                "candidate-revision-and-version-match");
            MethodDefinition floorClear = Method(native.MainModule.GetType("Dungeonator.Dungeon"), "FloorCleared");
            Instruction[] floor = floorClear.Body.Instructions.ToArray();
            Instruction[] writes = floor.Where(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")).ToArray();
            Check(writes.Length == 14 && writes.All(instruction => instruction.Previous.OpCode == OpCodes.Ldc_R4
                && Convert.ToSingle(instruction.Previous.Operand) == 1f), "native-floor-cleared-has-fourteen-original-one-writers");
            Check(floor.Any(instruction => Calls(instruction, "GameManager", "get_CurrentLevelOverrideState")),
                "native-floor-cleared-keeps-level-override-gate");
            Instruction[] forceDeath = Method(actor, "ForceDeath").Body.Instructions.ToArray();
            Check(forceDeath.Any(instruction => Calls(instruction, "HealthHaver", "get_IsBoss"))
                && forceDeath.Any(instruction => Calls(instruction, "HealthHaver", "get_IsSubboss"))
                && forceDeath.Any(instruction => Calls(instruction, "Dungeonator.Dungeon", "FloorCleared")),
                "native-last-boss-reward-source-reaches-original-floor-clear");
            Check(!receive.Any(instruction => Calls(instruction, "Dungeonator.Dungeon", "FloorCleared")),
                "candidate-client-does-not-replay-floor-challenge-beetle-side-effects");
            TypeDefinition key = native.MainModule.GetType("KeyBulletManController");
            Instruction[] keyWriter = Method(key, "OnHandleRewards").Body.Instructions.ToArray();
            int keyWrite = Array.FindIndex(keyWriter, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            Check(keyWrite >= 2 && keyWriter[keyWrite - 1].OpCode == OpCodes.Ldc_R4
                && Convert.ToSingle(keyWriter[keyWrite - 1].Operand) == 1f
                && Convert.ToInt32(keyWriter[keyWrite - 2].Operand) == 80,
                "native-key-writer-preserves-original-stat-eighty-one-increment");
            Check(keyWriter.Take(keyWrite).Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "lookPickupId";
            }) && keyWriter.Take(keyWrite).Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.DeclaringType.FullName == "GlobalItemIds" && field.Name == "Key";
            }) && Method(native.MainModule.GetType("GlobalItemIds"), ".cctor").Body.Instructions.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stsfld && field != null && field.Name == "Key"
                    && instruction.Previous.OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(instruction.Previous.Operand) == 67;
            }), "native-key-writer-keeps-original-key-field-sixty-seven-condition");
            Check(Method(key, "ForceHandleRewards").Body.Instructions.Any(instruction => Calls(instruction, "KeyBulletManController", "OnHandleRewards"))
                && !Method(key, "ForceHandleRewards").Body.Instructions.Any(instruction => Calls(instruction, "AIActor", "HandleRewards")),
                "native-key-force-directly-calls-own-writer-not-actor-reward-gate");
            Instruction[] cheese = Method(native.MainModule.GetType("CheeseWheelItem"), "HandleRigidbodyCollision").Body.Instructions.ToArray();
            int keyForce = Array.FindIndex(cheese, instruction => Calls(instruction, "KeyBulletManController", "ForceHandleRewards"));
            int erase = Array.FindIndex(cheese, instruction => Calls(instruction, "AIActor", "EraseFromExistenceWithRewards"));
            Check(keyForce >= 0 && erase > keyForce, "native-cheese-keeps-force-before-ordinary-erase-reward-source");
            Check(Method(key, "Start").Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldftn
                && Calls(instruction, "KeyBulletManController", "OnHandleRewards"))
                && Method(key, "Start").Body.Instructions.Any(instruction => Calls(instruction, "System.Delegate", "Combine"))
                && Method(key, "Start").Body.Instructions.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return instruction.OpCode == OpCodes.Stfld && field != null && field.DeclaringType.FullName == "AIActor"
                        && field.Name == "OnHandleRewards";
                }), "native-start-binds-original-key-reward-callback");
            TypeDefinition tracked = native.MainModule.GetType("TrackedStats");
            Check(Convert.ToInt32(tracked.Fields.Single(field => field.Name == "MASTERY_TOKENS_RECEIVED").Constant) == 94,
                "native-master-permanent-stat-is-ninety-four");
            Instruction[] masterReward = Method(native.MainModule.GetType("Dungeonator.RoomHandler"), "HandleBossClearReward").Body.Instructions.ToArray();
            int masterWrite = Array.FindIndex(masterReward, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            Check(masterReward.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1
                && masterWrite >= 2 && masterReward[masterWrite - 1].OpCode == OpCodes.Ldc_R4
                && Convert.ToSingle(masterReward[masterWrite - 1].Operand) == 1f
                && Convert.ToInt32(masterReward[masterWrite - 2].Operand) == 94,
                "native-master-generation-writes-original-stat-and-one");
            Check(masterReward.Take(masterWrite).Any(instruction => Calls(instruction, "GameManager", "get_CurrentLevelOverrideState"))
                && new string[] { "Chest", "RewardPedestal" }.All(name => masterReward.Take(masterWrite).Any(instruction => {
                    GenericInstanceMethod method = instruction.Operand as GenericInstanceMethod;
                    return method != null && method.DeclaringType.FullName == "UnityEngine.GameObject"
                        && method.Name == "GetComponent" && method.GenericArguments.Any(argument => argument.FullName == name);
                })),
                "native-master-generation-keeps-route-and-reward-component-paths");
            Check(new string[] { "PlayerHasTakenDamageInThisRoom", "BossMasteryTokenItemId", "HasGivenMasteryToken" }.All(name =>
                masterReward.Take(masterWrite).Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == name;
                })), "native-master-original-three-field-qualification-precedes-writer");
            int masterRun = Array.FindIndex(masterReward, instruction => Calls(instruction, "PlayerController", "set_MasteryTokensCollectedThisRun"));
            int masterSpawn = Array.FindIndex(masterReward, masterWrite + 1, instruction => Calls(instruction, "RewardPedestal", "Spawn"));
            int masterGiven = Array.FindIndex(masterReward, instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "HasGivenMasteryToken";
            });
            Check(masterRun > masterWrite && masterSpawn > masterRun && masterGiven > masterSpawn,
                "native-master-stat-precedes-run-pedestal-and-given-marker");
            Check(!receive.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "HandleBossClearReward")
                || Calls(instruction, "RewardPedestal", "DoPickup")
                || Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "CountMasteryTokenPickup")),
                "candidate-master-client-does-not-replay-room-run-or-pickup");
            int receiveRun = Array.FindIndex(receive, instruction => Calls(instruction, "PlayerController", "set_MasteryTokensCollectedThisRun"));
            int receiveApplied = Array.FindIndex(receive, instruction => Calls(instruction, "System.Collections.Generic.HashSet`1<System.UInt32>", "Add"));
            Check(receiveRun > clientWrite && receiveApplied > receiveRun
                && receive.Count(instruction => Calls(instruction, "PlayerController", "set_MasteryTokensCollectedThisRun")) == 1,
                "candidate-master-run-is-inside-same-stat-consumption-before-applied-marker");
            Check(receive.Take(receiveRun).Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_S
                && Convert.ToInt32(instruction.Operand) == 94)
                && receive.Take(receiveRun).Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer")),
                "candidate-master-run-uses-original-stat-and-local-primary");
            Instruction[] pickupCount = Method(plugin, "CountMasteryTokenPickup").Body.Instructions.ToArray();
            Check(!pickupCount.Any(instruction => Calls(instruction, "PlayerController", "set_MasteryTokensCollectedThisRun"))
                && pickupCount.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "masteryTokensCounted";
                }), "candidate-pickup-keeps-diagnostic-without-run-write");
            Instruction[] acquisition = Method(plugin, "TryAcquireSharedEquipment").Body.Instructions.ToArray();
            Check(acquisition.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "CountMasteryTokenPickup"))
                && acquisition.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "masteryAttempted";
                }), "candidate-keeps-existing-acquisition-mastery-receipt-guard");
            Instruction[] nativePickup = Method(native.MainModule.GetType("RewardPedestal"), "DoPickup").Body.Instructions.ToArray();
            Check(!nativePickup.Any(instruction => Calls(instruction, "PlayerController", "set_MasteryTokensCollectedThisRun"))
                && nativePickup.Any(instruction => Calls(instruction, "LootEngine", "GivePrefabToPlayer")),
                "native-master-pickup-gives-item-without-writing-run");
            Instruction[] runSetter = Method(native.MainModule.GetType("PlayerController"), "set_MasteryTokensCollectedThisRun").Body.Instructions.ToArray();
            Check(runSetter.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_5)
                && runSetter.Any(instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock")),
                "native-master-run-keeps-original-five-achievement-threshold");
            int blessed = Array.FindIndex(floor, instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "CharacterUsesRandomGuns");
            int enchantedCode = Convert.ToInt32(native.MainModule.GetType("Achievement").Fields.Single(field => field.Name == "COMPLETE_GAME_WITH_ENCHANTED_GUN").Constant);
            Check(floor[blessed + 1].OpCode == OpCodes.Brfalse
                && floor[blessed + 4].OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(floor[blessed + 4].Operand) == enchantedCode
                && Calls(floor[blessed + 6], "PlatformInterface", "AchievementUnlock")
                && ((Instruction)floor[blessed + 1].Operand).Offset > floor[blessed + 6].Offset,
                "native-forge-personal-blessing-gates-original-enchanted-achievement");
            int forgeWrite = Array.FindIndex(floor, instruction => instruction.OpCode == OpCodes.Ldc_I4_S
                && Convert.ToInt32(instruction.Operand) == 69);
            Check(forgeWrite < blessed && Calls(floor[forgeWrite + 2], "GameStatsManager", "RegisterStatChange")
                && floor.Take(blessed).Any(instruction => Calls(instruction, "GameManager", "get_AllPlayers")),
                "native-forge-stat-fact-precedes-local-player-achievement-loop");
            TypeDefinition platform = native.MainModule.GetType("PlatformInterface");
            Instruction[] unlock = Method(platform, "AchievementUnlock").Body.Instructions.ToArray();
            int mapping = Array.FindIndex(unlock, instruction => Calls(instruction, "PlatformInterface", "SetGungeonFlagForAchievement"));
            int platformCall = Array.FindIndex(unlock, instruction => Calls(instruction, "PlatformInterface", "OnAchievementUnlock"));
            Check(mapping >= 0 && platformCall > mapping, "native-achievement-api-retains-save-flag-before-platform-side-effect");
            Instruction[] flagMapping = Method(platform, "SetGungeonFlagForAchievement").Body.Instructions.ToArray();
            int gunGameFlag = Array.FindIndex(flagMapping, instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 300006);
            Check(flagMapping[gunGameFlag + 1].OpCode == OpCodes.Ldc_I4_1
                && Calls(flagMapping[gunGameFlag + 2], "GameStatsManager", "SetFlag"),
                "native-enchanted-achievement-maps-original-gungame-save-flag");
            int clientBlessing = Array.FindIndex(receive, instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "CharacterUsesRandomGuns");
            int clientAchievement = Array.FindIndex(receive, instruction => Calls(instruction, "PlatformInterface", "AchievementUnlock"));
            Check(clientWrite < clientBlessing && clientBlessing < clientAchievement
                && receive.Take(clientBlessing).Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_S
                    && Convert.ToInt32(instruction.Operand) == 69)
                && receive.Take(clientBlessing).Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && !receive.Any(instruction => Calls(instruction, "GameManager", "get_BestActivePlayer")
                    || Calls(instruction, "GameManager", "get_AllPlayers")),
                "candidate-personal-forge-consumer-uses-own-primary-after-original-stat");
            Check(clientAchievement >= 2 && receive[clientAchievement - 2].OpCode == OpCodes.Ldc_I4_S
                && Convert.ToInt32(receive[clientAchievement - 2].Operand) == enchantedCode
                && !receive.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "candidate-keeps-original-achievement-api-instead-of-direct-flag-grant");
        }
        Console.WriteLine("ENEMY_KILL_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
