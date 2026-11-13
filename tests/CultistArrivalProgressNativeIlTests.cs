using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class CultistArrivalProgressNativeIlTests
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
            TypeDefinition controller = native.MainModule.GetType("CoopPastController");
            Instruction[] nativeStart = controller.Methods.Single(method => method.Name == "Start").Body.Instructions.ToArray();
            Check(nativeStart.Count(instruction => Calls(instruction, "CoopPastController", "HandleIntro")) == 1
                && nativeStart.Count(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "StartCoroutine") == 1,
                "native-start-launches-one-intro-coroutine");
            TypeDefinition intro = controller.NestedTypes.Single(type => type.Name.Contains("<HandleIntro>"));
            Instruction[] original = intro.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction[] originalFlags = original.Where(instruction => Calls(instruction, "GameStatsManager", "SetFlag")).ToArray();
            Check(originalFlags.Length == 2 && originalFlags.Select(instruction => Convert.ToInt32(instruction.Previous.Previous.Operand))
                .SequenceEqual(new[] { 100000, 177000 }) && originalFlags.All(instruction => instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "native-intro-writes-exact-two-arrival-values-in-order");
            Check(original.Where(instruction => instruction.Offset < originalFlags[0].Offset).Count(instruction =>
                instruction.OpCode == OpCodes.Stfld && instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name.IndexOf("current", StringComparison.OrdinalIgnoreCase) >= 0
                && instruction.Previous.OpCode == OpCodes.Ldnull) == 1,
                "native-first-arrival-follows-one-null-yield");
            Check(original.Any(instruction => Calls(instruction, "Pixelator", "TriggerPastFadeIn")
                && instruction.Offset < originalFlags[0].Offset)
                && original.Where(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer")
                    || Calls(instruction, "GameManager", "get_SecondaryPlayer")).All(instruction => instruction.Offset > originalFlags[1].Offset),
                "native-arrival-precedes-player-dialogue-and-retains-earlier-visual-boundary");
            Check(!original.Any(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "native-arrival-is-not-cultist-completion-or-past-count");
            TypeDefinition flags = native.MainModule.GetType("GungeonFlags");
            Check(Convert.ToInt32(flags.Fields.Single(field => field.Name == "COOP_PAST_REACHED").Constant) == 100000
                && Convert.ToInt32(flags.Fields.Single(field => field.Name == "ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK").Constant) == 177000,
                "native-arrival-enum-values-match-original-writer");
            Instruction[] originalWriter = native.MainModule.GetType("GameStatsManager").Methods
                .Single(method => method.Name == "SetFlag").Body.Instructions.ToArray();
            Check(originalWriter.Any(instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "m_flags")
                && originalWriter.Any(instruction => Calls(instruction, "GameStatsManager", "HandleFlagAchievements")),
                "native-world-consumer-retains-account-flags-and-achievement-evaluation");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Instruction[] sites = awake.Where(instruction => instruction.OpCode == OpCodes.Ldstr
                && (string)instruction.Operand == "HandleIntro" && instruction.Previous.Previous.Operand is TypeReference
                && ((TypeReference)instruction.Previous.Previous.Operand).FullName == "CoopPastController").ToArray();
            Check(sites.Length == 1, "candidate-has-one-exact-native-intro-source-hook");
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
            }), "candidate-patches-native-movenext-not-only-the-factory");
            Instruction[] install = plugin.Methods.Single(method => method.Name == "InstallCoopPastDuelHooks").Body.Instructions.ToArray();
            Check(awake.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "InstallCoopPastDuelHooks"))
                && install.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "CoopPastDuelStartPrefix"),
                "candidate-keeps-real-start-prefix-installation");
            MethodDefinition prefix = plugin.Methods.Single(method => method.Name == "CoopPastDuelStartPrefix");
            Instruction[] prefixBody = prefix.Body.Instructions.ToArray();
            Check(prefix.Parameters.Count == 1 && prefix.Parameters[0].ParameterType.FullName == "CoopPastController"
                && prefixBody.Count(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "CoopPastDuelSuppressNative")) == 1
                && prefixBody.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "hosting")
                && prefixBody.Count(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "ShareCoopPastArrival")) == 1,
                "candidate-start-uses-existing-suppression-and-host-only-arrival-source");
            Check(!prefixBody.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                || Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                || Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SetSharedBossFlag")),
                "candidate-start-does-not-write-before-the-arrival-yield");
            TypeDefinition arrival = plugin.NestedTypes.Single(type => type.Name.Contains("<ShareCoopPastArrival>"));
            Instruction[] arrivalBody = arrival.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction[] arrivalFlags = arrivalBody.Where(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SetSharedBossFlag")).ToArray();
            Check(arrivalFlags.Length == 2 && arrivalFlags.Select(instruction => Convert.ToInt32(instruction.Previous.Previous.Operand))
                .SequenceEqual(new[] { 100000, 177000 }) && arrivalFlags.All(instruction => instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "candidate-arrival-writes-only-two-world-values-in-original-order");
            Check(arrivalBody.Count(instruction => instruction.OpCode == OpCodes.Stfld && instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name.IndexOf("current", StringComparison.OrdinalIgnoreCase) >= 0
                && instruction.Previous.OpCode == OpCodes.Ldnull && instruction.Offset < arrivalFlags[0].Offset) == 1,
                "candidate-arrival-retains-one-initial-null-yield");
            Check(!arrivalBody.Any(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                || Calls(instruction, "GameStatsManager", "RegisterStatChange")
                || Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "CoopPastDuelChoosePair")
                || Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "CoopPastDuelConnectedMask")),
                "candidate-arrival-adds-no-pair-count-winner-role-or-stat-condition");
            Check(plugin.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Count(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "ShareCoopPastArrival")) == 1
                && new[] { "CoopPastDuelBegin", "CoopPastDuelBeginNextMatch", "CoopPastDuelPresentIntro", "CoopPastDuelCompleteFinal" }
                    .All(name => !plugin.Methods.Single(method => method.Name == name).Body.Instructions.Any(instruction =>
                        Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "ShareCoopPastArrival")
                        || Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SetSharedBossFlag"))),
                "candidate-arrival-source-is-not-per-match-or-champion");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 7
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "candidate-keeps-existing-world-personal-fixed-and-stat-consumers");
            Check(!receive.Any(instruction => Calls(instruction, "CoopPastController", "HandleIntro")
                || Calls(instruction, "CoopPastController", "HandleOutro") || Calls(instruction, "SaveManager", "Save")),
                "candidate-consumer-does-not-replay-directors-or-force-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 278
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.278.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("CULTIST_ARRIVAL_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
