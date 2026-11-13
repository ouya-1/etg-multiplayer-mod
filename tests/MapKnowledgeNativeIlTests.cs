using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class MapKnowledgeNativeIlTests
{
    private static int checks, failures;
    private static MethodDefinition Method(TypeDefinition type, string name) { return type.Methods.Single(method => method.Name == name); }
    private static bool Calls(Instruction instruction, string owner, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.FullName == owner && method.Name == name;
    }
    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }
    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition minimap = native.MainModule.GetType("Minimap");
            Instruction[] reveal = Method(minimap, "RevealAllRooms").Body.Instructions.ToArray();
            Check(reveal.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "set_RevealedOnMap"))
                && reveal.Any(instruction => Calls(instruction, "Minimap", "RevealMinimapRoom")), "native-reveal-all-writes-map-knowledge-and-original-map-api");
            Check(!reveal.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "set_visibility")
                || Calls(instruction, "SecretRoomManager", "OpenDoor") || Calls(instruction, "GameStatsManager", "RegisterStatChange")), "native-reveal-all-does-not-visit-open-secret-or-record-meta");
            Instruction[] mapPickup = Method(native.MainModule.GetType("GungeonMapItem"), "Pickup").Body.Instructions.ToArray();
            int everMap = Array.FindIndex(mapPickup, instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "EverHadMap");
            int fullReveal = Array.FindIndex(mapPickup, instruction => Calls(instruction, "Minimap", "RevealAllRooms"));
            Check(everMap >= 0 && everMap < fullReveal && mapPickup[fullReveal - 1].OpCode == OpCodes.Ldc_I4_1,
                "native-map-keeps-owner-everhadmap-before-secret-inclusive-reveal");
            Instruction[] ringReveal = Method(native.MainModule.GetType("CartographersRingItem"), "PossiblyRevealMap").Body.Instructions.ToArray();
            Check(ringReveal.Any(instruction => Calls(instruction, "UnityEngine.Random", "get_value"))
                && ringReveal.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "revealChanceOnLoad")
                && ringReveal.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "revealSecretRooms")
                && ringReveal.Any(instruction => Calls(instruction, "Minimap", "RevealAllRooms")), "native-ring-keeps-original-roll-and-secret-parameter");
            TypeDefinition nativeRoom = native.MainModule.GetType("Dungeonator.RoomHandler");
            Check(Method(nativeRoom, "get_TeleportersActive").Body.Instructions.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "get_IsVisible"))
                && !Method(nativeRoom, "get_TeleportersActive").Body.Instructions.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "get_RevealedOnMap"))
                && Method(nativeRoom, "CanTeleportToRoom").Body.Instructions.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "get_TeleportersActive")), "native-map-knowledge-is-not-teleporter-activation");
            Check(Method(native.MainModule.GetType("PlayerController"), "AttemptTeleportToRoom").Body.Instructions.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "CanTeleportToRoom")), "native-player-keeps-original-target-teleport-rule");
            Check(Method(native.MainModule.GetType("HutongGames.PlayMaker.Actions.CheckEntireFloorVisited"), "TestCompletion").Body.Instructions.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "get_RevealedOnMap")), "native-dave-completion-accepts-original-map-knowledge");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] build = Method(plugin, "BuildRoomStatePacket").Body.Instructions.ToArray();
            Check(build.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "get_RevealedOnMap"))
                && build.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(instruction.Operand) == 32), "candidate-builder-carries-separate-map-knowledge-bit");
            Instruction[] receive = Method(plugin, "HandleRoomState").Body.Instructions.ToArray();
            Check(receive.Any(instruction => Calls(instruction, "Minimap", "RevealMinimapRoom"))
                && !receive.Any(instruction => Calls(instruction, "Dungeonator.RoomHandler", "set_visibility")
                    || Calls(instruction, "SecretRoomManager", "OpenDoor") || Calls(instruction, "GameStatsManager", "SetFlag")), "candidate-host-consumes-map-only-without-world-or-personal-grant");
            Check(Method(plugin, "HandleClientWorldPacket").Body.Instructions.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "HandleRoomState")), "candidate-world-host-dispatch-reaches-map-consumer");
            Instruction[] tick = Method(plugin, "TickNetworkRooms").Body.Instructions.ToArray();
            Check(tick.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SendWorldPacket"))
                && tick.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "BuildRoomStatePacket")), "candidate-client-periodic-room-report-is-actually-connected");
            Check(tick.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(instruction.Operand) == 34), "candidate-client-applies-visibility-or-map-knowledge");
            Check(Method(plugin, "ClearNetworkRooms").Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "revealedMapRooms"), "candidate-retains-current-floor-map-cleanup");
            Check((string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.269.0"
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 269
                && Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255,
                "candidate-version-and-protocol-match-new-map-business");
        }
        Console.WriteLine("MAP_KNOWLEDGE_NATIVE_IL checks=" + checks + " failures=" + failures + " nativeExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
