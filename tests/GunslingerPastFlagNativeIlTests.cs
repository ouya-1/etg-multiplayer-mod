using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class GunslingerPastFlagNativeIlTests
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
            TypeDefinition lich = native.MainModule.GetType("LichDeathController");
            Instruction[] entry = lich.Methods.Single(method => method.Name == "OnBossDeath").Body.Instructions.ToArray();
            Check(entry.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "DoubleLich")
                && entry.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "GetActiveEnemies"))
                && entry.Any(instruction => Calls(instruction, "HealthHaver", "get_IsBoss"))
                && entry.Any(instruction => Calls(instruction, "HealthHaver", "get_IsSubboss"))
                && entry.Any(instruction => Calls(instruction, "HealthHaver", "get_IsAlive")),
                "native-final-selector-uses-double-mode-and-other-live-boss-roster");
            Check(entry.Any(instruction => Calls(instruction, "LichDeathController", "get_IsDoubleFinalDeath")
                && instruction.Next.OpCode.FlowControl == FlowControl.Cond_Branch)
                && entry.Count(instruction => Calls(instruction, "LichDeathController", "HandleDoubleLichPostDeathCR")) == 1
                && entry.Count(instruction => Calls(instruction, "LichDeathController", "HandlePostDeathCR")) == 1,
                "native-final-and-ordinary-death-coroutines-are-distinct");
            TypeDefinition final = lich.NestedTypes.Single(type => type.Name.Contains("<HandleDoubleLichPostDeathCR>"));
            Instruction[] finalBody = final.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction[] flags = finalBody.Where(instruction => Calls(instruction, "GameStatsManager", "SetFlag")).ToArray();
            Check(flags.Length == 2 && flags.Select(instruction => Convert.ToInt32(instruction.Previous.Previous.Operand))
                .SequenceEqual(new[] { 52001, 52000 }) && flags.All(instruction => instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "native-final-writes-two-world-flags-in-exact-order");
            Check(finalBody.Where(instruction => instruction.OpCode == OpCodes.Stfld && instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name.IndexOf("current", StringComparison.OrdinalIgnoreCase) >= 0)
                .All(instruction => instruction.Offset > flags[1].Offset),
                "native-both-flags-precede-first-coroutine-yield");
            Check(!finalBody.Any(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                || Calls(instruction, "GameStatsManager", "RegisterStatChange"))
                && !finalBody.TakeWhile(instruction => instruction.Offset < flags[1].Offset).Any(instruction =>
                    instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "characterIdentity"),
                "native-two-flags-have-no-role-or-stat-writer-and-no-current-character-condition");
            TypeDefinition ordinary = lich.NestedTypes.Single(type => type.Name.Contains("<HandlePostDeathCR>"));
            TypeDefinition extra = lich.NestedTypes.Single(type => type.Name.Contains("<HandleDoubleLichExtraExplosionsCR>"));
            Check(new[] { ordinary, extra }.All(type => !type.Methods.Single(method => method.Name == "MoveNext")
                .Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag"))),
                "ordinary-and-extra-explosion-coroutines-do-not-produce-the-two-flags");
            TypeDefinition enumFlags = native.MainModule.GetType("GungeonFlags");
            Check(Convert.ToInt32(enumFlags.Fields.Single(field => field.Name == "GUNSLINGER_PAST_KILLED").Constant) == 52001
                && Convert.ToInt32(enumFlags.Fields.Single(field => field.Name == "GUNSLINGER_UNLOCKED").Constant) == 52000,
                "native-enum-values-match-both-original-writers");
            Instruction[] setFlag = native.MainModule.GetType("GameStatsManager").Methods.Single(method => method.Name == "SetFlag")
                .Body.Instructions.ToArray();
            Check(setFlag.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "m_flags")
                && setFlag.Any(instruction => Calls(instruction, "GameStatsManager", "HandleFlagAchievements"))
                && !setFlag.Any(instruction => Calls(instruction, "SaveManager", "Save")),
                "original-world-write-keeps-account-evaluation-without-direct-save");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Instruction[] sites = awake.Where(instruction => instruction.OpCode == OpCodes.Ldstr
                && (string)instruction.Operand == "HandleDoubleLichPostDeathCR").ToArray();
            Check(sites.Length == 1 && sites[0].Previous.Previous.Operand is TypeReference
                && ((TypeReference)sites[0].Previous.Previous.Operand).FullName == "LichDeathController",
                "candidate-has-exactly-one-correct-double-final-source-hook");
            Check(sites.All(instruction => {
                Instruction cursor = instruction.Next;
                bool moveNext = false, world = false;
                while (cursor != null && !Calls(cursor, "HarmonyLib.Harmony", "Patch"))
                {
                    if (Calls(cursor, "HarmonyLib.AccessTools", "EnumeratorMoveNext")) moveNext = true;
                    if (cursor.OpCode == OpCodes.Ldstr && (string)cursor.Operand == "BossFlagProgressTranspiler") world = true;
                    cursor = cursor.Next;
                }
                return cursor != null && moveNext && world;
            }), "candidate-patches-actual-movenext-with-existing-world-matcher");
            Check(awake.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "InstallPastSceneHooks"))
                && plugin.Methods.Single(method => method.Name == "InstallPastSceneHooks").Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PastSceneDeathPrefix"),
                "candidate-retains-existing-client-death-gate-installation");
            Instruction[] prefix = plugin.Methods.Single(method => method.Name == "PastSceneDeathPrefix").Body.Instructions.ToArray();
            Check(prefix.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && !prefix.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "candidate-existing-prefix-selects-client-without-another-flag-source");
            Instruction[] wrapper = plugin.Methods.Single(method => method.Name == "SetSharedBossFlag").Body.Instructions.ToArray();
            int original = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetFlag"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(original >= 0 && publish > original && wrapper.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1,
                "candidate-wrapper-retains-original-world-call-before-publication");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "characterIdentity") == 1
                && new[] { 52001, 52000 }.All(value => receive.All(instruction => instruction.OpCode != OpCodes.Ldc_I4 || Convert.ToInt32(instruction.Operand) != value)),
                "candidate-client-consumes-original-world-call-without-extra-character-gate");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 7
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "candidate-retains-existing-role-and-stat-consumer-counts");
            Check(!receive.Any(instruction => Calls(instruction, "LichDeathController", "OnBossDeath")
                || Calls(instruction, "LichDeathController", "HandleDoubleLichPostDeathCR") || Calls(instruction, "SaveManager", "Save")),
                "candidate-consumer-does-not-replay-director-or-force-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("GUNSLINGER_PAST_FLAGS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
