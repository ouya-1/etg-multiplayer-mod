using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

public static class PaydayDrillRoomRuntimeGeometryTests
{
    private static int checks;
    private static int failures;
    private static string sourceDirectory;
    private static byte protocolRevision;
    private const int ActiveItemUsedSize = 28;
    private const byte ActiveItemUsedOpcode = 0x5E;
    private const byte ActiveItemRequestOpcode = 0x5B;
    private const byte ActiveItemResultRejected = 0;
    private const byte ActiveItemResultExecuted = 1;
    private const byte ActiveItemReasonNone = 0;
    private const byte ActiveItemReasonProfile = 5;
    private const byte ActiveItemReasonDeferred = 6;
    private const byte ActiveProfileGoopCircle = 2;
    private const byte ActiveProfileHeal = 6;
    private const byte ActiveProfileDrill = 13;

    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Expected product source directory");
        sourceDirectory = Path.GetFullPath(args[0]);
        string protocolSource = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerProtocol.cs"));
        const string revisionMarker = "public const byte Revision = ";
        int revisionStart = protocolSource.IndexOf(revisionMarker, StringComparison.Ordinal)
            + revisionMarker.Length;
        int revisionEnd = protocolSource.IndexOf(';', revisionStart);
        protocolRevision = byte.Parse(protocolSource.Substring(
            revisionStart, revisionEnd - revisionStart).Trim());
        EtgMultiplayerPlugin.ProtocolRevision = protocolRevision;
        Console.WriteLine("SCOPE direct-clr=EtgMultiplayerDrillRooms.cs,EtgMultiplayerDrillRoomWire.cs,"
            + "EtgMultiplayerDrillParticipants.cs"
            + " integration=exact-source-text fakes=Unity,Chest,Drill,Dungeon,Player,Camera,Audio,Harmony"
            + " fake-dungeon=inline DrillInitializeDestination Harmony=not-applied"
            + " fake-side-effects=stand-in-not-RuntimeTileMap"
            + " fake-wire-magic=literal-not-real-WireProtocol"
            + " participant-body=local-fake-warp-not-packet-arrival"
            + " profile13=SubmitActiveProfile-fake-real-pending"
            + " active-result=real-HandleActiveItemUsed-extracted fake-pending=real-class-extracted"
            + " active-effects-full-assembly=not-compiled"
            + " owned-clone=lifecycle-fake unity-completion=not-claimed"
            + " personal-restore=fake-CLR-not-native"
            + " camera-restoration=fake-CLR-not-native"
            + " identity-session-reset=exact-source-text RestoreJournal=not-emulated"
            + " history=per-peer-cut-and-fake-send-log"
            + " peer-position=fake-Vector3 AbsoluteRoom-not-full-engine");

        try
        {
            Wire();
            Transpiler();
            ParticipantTranspiler();
            DestinationAndResize();
            InstalledHooks();
            HostTransition();
            HostShapeFilter();
            ClientOrdering();
            ClientDropOrigin();
            ClientChestBinding();
            ClientChestState();
            ClientParents();
            ClientDaisRoundTrip();
            ClientGeometryAndShapes();
            ClientDrillVfx();
            Profile13();
            DrillChestInteractionPrefix();
            ActiveItemDrillResultGate();
            HostParticipants();
            HostHistoryReplay();
            DrillDeliveryLoss();
            HostPersonalRestore();
            ClientPersonalRestore();
            ParticipantDistance();
            ClientParticipantTargeting();
            ClientCanBeUsedCompletion();
            ParticipantWrappers();
            OwnedRequestedDrill();
            ParticipantCoroutineScope();
            ClientCleanup();
            SourceIntegration();
        }
        catch (Exception error)
        {
            Check(false, "unexpected exception: " + error);
        }

        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false gameAssemblyLoad=false");
        return failures == 0 ? 0 : 1;
    }

    private static void Wire()
    {
        DrillChestFlags flags = DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered
            | DrillChestFlags.Locked | DrillChestFlags.PreventFuse | DrillChestFlags.Invulnerable;
        DrillRoomEvent value = new DrillRoomEvent {
            Operation = DrillRoomOperation.Duplicate, Sequence = 7,
            SourceX = 100, SourceY = 80, TargetX = 130, TargetY = 90,
            Width = 11, Height = 9, ChestId = 41,
            ChestX = 12.5f, ChestY = -3.25f, ChestZ = 1.75f, ChestFlags = flags,
            Slot = 2, Participant = new Guid("00112233-4455-6677-8899-aabbccddeeff"),
            PlayerX = 51.25f, PlayerY = 52.5f
        };
        byte[] packet = DrillRoomWire.Build(value, protocolRevision);
        Check(DrillRoomWire.Size == 80 && packet.Length == 80, "wire is exactly 80 bytes");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "wire magic");
        Check(packet[4] == 0xF8 && packet[5] == 1 && packet[6] == (byte)flags
            && packet[7] == protocolRevision,
            "wire opcode/operation/flags/revision layout");
        Check(BitConverter.ToInt32(packet, 36) == 41
            && BitConverter.ToSingle(packet, 40) == 12.5f
            && BitConverter.ToSingle(packet, 44) == -3.25f
            && BitConverter.ToSingle(packet, 48) == 1.75f,
            "chest id and xyz occupy bytes 36/40/44/48");
        Check(packet[52] == 2 && new Guid(packet.Skip(56).Take(16).ToArray()) == value.Participant
            && BitConverter.ToSingle(packet, 72) == 51.25f
            && BitConverter.ToSingle(packet, 76) == 52.5f && packet[53] == 0,
            "slot/zero-state/guid/player xy occupy bytes 52/53/56/72/76");
        Check(DrillRoomWire.Valid(packet, protocolRevision),
            "built packet crosses the single wire validator");
        DrillRoomEvent read = DrillRoomWire.Read(packet);
        Check(read.Operation == DrillRoomOperation.Duplicate && read.Sequence == 7
            && read.SourceX == 100 && read.SourceY == 80 && read.TargetX == 130 && read.TargetY == 90
            && read.Width == 11 && read.Height == 9 && read.ChestId == 41
            && read.ChestX == 12.5f && read.ChestY == -3.25f && read.ChestZ == 1.75f
            && read.ChestFlags == flags && read.Slot == 2 && read.Participant == value.Participant
            && read.PlayerX == 51.25f && read.PlayerY == 52.5f,
            "wire typed read preserves room, chest, slot, participant and player fields");
        DrillRoomEvent restoreValue = value;
        restoreValue.Operation = DrillRoomOperation.ParticipantRestore;
        restoreValue.ParticipantState = DrillParticipantState.InTarget
            | DrillParticipantState.Shrink | DrillParticipantState.CameraHeld
            | DrillParticipantState.Entered;
        byte[] restorePacket = DrillRoomWire.Build(restoreValue, protocolRevision);
        DrillRoomEvent restoreRead = DrillRoomWire.Read(restorePacket);
        Check(restorePacket.Length == 80 && restorePacket[5] == 14 && restorePacket[53] == 15
            && restoreRead.ParticipantState == restoreValue.ParticipantState
            && DrillRoomWire.Valid(restorePacket, protocolRevision),
            "restore uses opcode 14 and byte 53 for the complete participant state");
        Check((byte)DrillRoomOperation.Duplicate == 1 && (byte)DrillRoomOperation.Fallback == 2
            && (byte)DrillRoomOperation.Expand == 3 && (byte)DrillRoomOperation.Shrink == 4
            && (byte)DrillRoomOperation.ChestState == 5
            && (byte)DrillRoomOperation.ParticipantEnter == 6
            && (byte)DrillRoomOperation.ParticipantReturn == 7
            && (byte)DrillRoomOperation.ParticipantFollowers == 8
            && (byte)DrillRoomOperation.ParticipantShrink == 9
            && (byte)DrillRoomOperation.ParticipantRelease == 10
            && (byte)DrillRoomOperation.ParticipantCameraRelease == 11
            && (byte)DrillRoomOperation.ParticipantCameraHold == 12
            && (byte)DrillRoomOperation.ParticipantFade == 13
            && (byte)DrillRoomOperation.ParticipantRestore == 14,
            "operation enum values are 1..14");
        Check((byte)DrillParticipantState.None == 0
            && (byte)DrillParticipantState.InTarget == 1
            && (byte)DrillParticipantState.Shrink == 2
            && (byte)DrillParticipantState.CameraHeld == 4
            && (byte)DrillParticipantState.Entered == 8,
            "participant state bits are stable");

        Check(!DrillRoomWire.Valid(null, protocolRevision), "null rejected");
        Check(!DrillRoomWire.Valid(packet.Take(79).ToArray(), protocolRevision), "short packet rejected");
        Check(!DrillRoomWire.Valid(packet.Concat(new byte[] { 0 }).ToArray(), protocolRevision),
            "long packet rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[4] = 0xF7), protocolRevision),
            "wrong opcode rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[5] = 0), protocolRevision), "operation 0 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[5] = 15), protocolRevision),
            "operation 15 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[6] |= 3), protocolRevision),
            "conflicting parent bits rejected");
        byte wrongRevision = (byte)(protocolRevision - 1);
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[7] = wrongRevision), protocolRevision),
            "revision mismatch rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[52] = 4), protocolRevision),
            "slot above three rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[53] = 1), protocolRevision),
            "non-restore state byte must stay zero");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[53] = 16), protocolRevision),
            "undefined participant state bits rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[54] = 1), protocolRevision),
            "reserved byte 54 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[55] = 1), protocolRevision),
            "reserved byte 55 rejected");
        Check(!DrillRoomWire.Valid(Mutate(restorePacket, p => p[53] = 0), protocolRevision),
            "restore state requires the entered bit");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => {
                p[5] = 6;
                Array.Clear(p, 56, 16);
            }), protocolRevision),
            "participant operation requires a participant guid");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 8, 0u)), protocolRevision),
            "zero sequence rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 12, -1)), protocolRevision),
            "negative source X rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 28, 0)), protocolRevision),
            "zero width rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 32, 1025)), protocolRevision),
            "oversize height rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 36, 0)), protocolRevision),
            "zero chest id rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 40, float.NaN)), protocolRevision),
            "NaN chest X rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 44, float.PositiveInfinity)),
                protocolRevision),
            "infinite chest Y rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 48, float.NegativeInfinity)),
                protocolRevision),
            "infinite chest Z rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 72, float.NaN)), protocolRevision),
            "NaN participant X rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 76, float.PositiveInfinity)),
                protocolRevision),
            "infinite participant Y rejected");
        Check(DrillRoomWire.Valid(Mutate(packet, p => Put(p, 12, 0)), protocolRevision),
            "zero origin is a valid coordinate");
        byte[] ack = DrillRoomWire.BuildAcknowledgement(7, protocolRevision);
        Check(ack.Length == 12 && DrillRoomWire.Valid(ack, protocolRevision)
            && ack[5] == 15 && BitConverter.ToUInt32(ack, 8) == 7,
            "application ACK has its own 12-byte shape and cumulative sequence");
        Check(!DrillRoomWire.Valid(Mutate(ack, p => p[5] = 5), protocolRevision)
            && !DrillRoomWire.Valid(Mutate(ack, p => p[6] = 1), protocolRevision)
            && !DrillRoomWire.Valid(Mutate(ack, p => p[7] = (byte)(protocolRevision - 1)), protocolRevision),
            "ACK shape rejects event operation, nonzero flags and wrong revision");
    }

    private static void Transpiler()
    {
        MethodInfo duplicate = typeof(Dungeon).GetMethod("RuntimeDuplicateChunk");
        MethodInfo fallback = typeof(Dungeon).GetMethod("AddRuntimeRoom");
        MethodInfo destination = typeof(EtgMultiplayerPlugin).GetMethod("DrillInitializeDestination");
        MethodInfo resize = typeof(EtgMultiplayerPlugin).GetMethod("DrillResizeCells");
        ConstructorInfo vector = typeof(IntVector2).GetConstructor(new Type[] { typeof(int), typeof(int) });
        MethodInfo resizeCell = CloseResize(typeof(CellData));
        MethodInfo resizeString = CloseResize(typeof(string));
        ParameterInfo[] destinationParameters = destination.GetParameters();
        Check(destination.ReturnType == typeof(void) && destinationParameters.Length == 3
            && destinationParameters[0].ParameterType == typeof(IntVector2).MakeByRefType()
            && destinationParameters[1].ParameterType == typeof(int)
            && destinationParameters[2].ParameterType == typeof(int),
            "destination replacement has the native ref IntVector2 + two-int stack shape");

        List<CodeInstruction> duplicateInput = Instructions(
            new OpCode[] { OpCodes.Call, OpCodes.Newobj, OpCodes.Newobj },
            vector, resizeCell, resizeString);
        List<CodeInstruction> duplicateOutput =
            EtgMultiplayerPlugin.DrillRuntimeRoomTranspiler(duplicateInput, duplicate).ToList();
        Check(duplicateOutput[0].opcode == OpCodes.Call && Equals(duplicateOutput[0].operand, destination),
            "duplicate replaces the real value-type call origin constructor");
        Check(duplicateOutput[1].opcode == OpCodes.Newobj && Equals(duplicateOutput[1].operand, vector),
            "duplicate leaves remaining IntVector2 constructors intact");
        Check(duplicateOutput[2].opcode == OpCodes.Newobj && Equals(duplicateOutput[2].operand, vector),
            "duplicate leaves the per-cell IntVector2 constructor intact");
        Check(duplicateInput[0].opcode == OpCodes.Call,
            "transpiler does not mutate its input instruction list");

        List<CodeInstruction> fallbackInput = Instructions(
            new OpCode[] { OpCodes.Call, OpCodes.Call, OpCodes.Newobj, OpCodes.Newobj },
            vector, resizeCell, resizeString);
        List<CodeInstruction> fallbackOutput =
            EtgMultiplayerPlugin.DrillRuntimeRoomTranspiler(fallbackInput, fallback).ToList();
        Check(fallbackOutput[0].opcode == OpCodes.Call && Equals(fallbackOutput[0].operand, vector),
            "fallback keeps the dimensions constructor");
        Check(fallbackOutput[1].opcode == OpCodes.Call && Equals(fallbackOutput[1].operand, destination),
            "fallback replaces the real second value-type origin constructor");
        Check(fallbackOutput[2].opcode == OpCodes.Newobj && Equals(fallbackOutput[2].operand, vector),
            "fallback leaves the first per-cell IntVector2 constructor intact");
        Check(fallbackOutput[3].opcode == OpCodes.Newobj && Equals(fallbackOutput[3].operand, vector),
            "fallback leaves the second per-cell IntVector2 constructor intact");

        CodeInstruction cellResize = duplicateOutput.Single(i => i.opcode == OpCodes.Call
            && Equals(i.operand, resize));
        Check(Equals(cellResize.operand, resize), "CellData resize moves to the only-grow wrapper");
        Check(duplicateOutput.Any(i => i.opcode == OpCodes.Call && Equals(i.operand, resizeString)),
            "unrelated generic resize remains native");
    }

    private static void ParticipantTranspiler()
    {
        MethodInfo allPlayers = typeof(GameManager).GetProperty("AllPlayers").GetGetMethod();
        MethodInfo bestPlayer = typeof(GameManager).GetProperty("BestActivePlayer").GetGetMethod();
        MethodInfo gameType = typeof(GameManager).GetProperty("CurrentGameType").GetGetMethod();
        MethodInfo warp = typeof(PlayerController).GetMethod("WarpToPoint");
        MethodInfo followers = typeof(PlayerController).GetMethod("WarpFollowersToPlayer");
        MethodInfo companions = typeof(PlayerController).GetMethod("WarpCompanionsToPlayer");
        MethodInfo setInput = typeof(PlayerController).GetMethod("SetInputOverride");
        MethodInfo clearInput = typeof(PlayerController).GetMethod("ClearInputOverride");
        MethodInfo distance = typeof(Vector2).GetMethod("Distance");
        MethodInfo fade = typeof(Pixelator).GetMethod("FadeToColor");
        MethodInfo manual = typeof(CameraController).GetMethod("SetManualControl");
        MethodInfo audio = typeof(AkSoundEngine).GetMethod("PostEvent",
            new Type[] { typeof(string), typeof(GameObject) });
        MethodInfo startCoroutine = typeof(MonoBehaviour).GetMethod("StartCoroutine",
            new Type[] { typeof(IEnumerator) });
        FieldInfo cameraPosition = typeof(CameraController).GetField("OverridePosition");

        List<CodeInstruction> input = new List<CodeInstruction> {
            new CodeInstruction(OpCodes.Call, allPlayers),
            new CodeInstruction(OpCodes.Callvirt, bestPlayer),
            new CodeInstruction(OpCodes.Callvirt, gameType),
            new CodeInstruction(OpCodes.Callvirt, warp),
            new CodeInstruction(OpCodes.Callvirt, followers),
            new CodeInstruction(OpCodes.Callvirt, companions),
            new CodeInstruction(OpCodes.Callvirt, setInput),
            new CodeInstruction(OpCodes.Callvirt, clearInput),
            new CodeInstruction(OpCodes.Call, distance),
            new CodeInstruction(OpCodes.Callvirt, fade),
            new CodeInstruction(OpCodes.Callvirt, manual),
            new CodeInstruction(OpCodes.Call, audio),
            new CodeInstruction(OpCodes.Callvirt, startCoroutine),
            new CodeInstruction(OpCodes.Stfld, cameraPosition),
            new CodeInstruction(OpCodes.Ret)
        };
        List<CodeInstruction> output =
            EtgMultiplayerPlugin.DrillParticipantTranspiler(input).ToList();
        MethodInfo[] replacements = new MethodInfo[] {
            typeof(EtgMultiplayerPlugin).GetMethod("DrillRepresentativePlayers"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillRepresentativePlayer"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillTransitionGameType"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillWarpParticipants"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillWarpFollowers"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillWarpCompanions"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillSetInputOverride"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillClearInputOverride"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillParticipantsDistance"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillFadeToColor"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillSetManualControl"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillPostAudio"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillStartCoroutine"),
            typeof(EtgMultiplayerPlugin).GetMethod("DrillSetCameraPosition"),
            null
        };
        MethodInfo[] originals = new MethodInfo[] {
            allPlayers, bestPlayer, gameType, warp, followers, companions, setInput, clearInput,
            distance, fade, manual, audio, startCoroutine, null, null
        };
        for (int i = 0; i < output.Count; i++)
        {
            if (replacements[i] != null)
                Check(output[i].opcode == OpCodes.Call && Equals(output[i].operand, replacements[i]),
                    "participant transpiler replaces anchor " + i);
        }
        Check(Equals(output[13].operand,
                typeof(EtgMultiplayerPlugin).GetMethod("DrillSetCameraPosition"))
            && output[14].opcode == OpCodes.Ret,
            "participant transpiler turns the camera field store into a call and keeps the tail");
        for (int i = 0; i < originals.Length; i++)
        {
            if (originals[i] == null) continue;
            Check(SameCallStack(originals[i], replacements[i]),
                "participant wrapper " + replacements[i].Name + " preserves the real call stack");
        }
        Check(SameFieldStack(cameraPosition,
                typeof(EtgMultiplayerPlugin).GetMethod("DrillSetCameraPosition")),
            "camera field wrapper preserves CameraController + Vector3 store stack");
        Check(input[0].opcode == OpCodes.Call && Equals(input[0].operand, allPlayers),
            "participant transpiler does not mutate its input instructions");
    }

    private static void DestinationAndResize()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        IntVector2 original = new IntVector2(0, 0);
        EtgMultiplayerPlugin.DrillInitializeDestination(ref original, 11, 12);
        Check(original.x == 11 && original.y == 12, "no replay scope preserves native destination");

        SetReplay(plugin, Event(DrillRoomOperation.Duplicate, 1, 1, 2, 40, 50, 5, 6,
            1, 0, 0, 0, 0));
        IntVector2 replaced = new IntVector2(0, 0);
        EtgMultiplayerPlugin.DrillInitializeDestination(ref replaced, 11, 12);
        Check(replaced.x == 40 && replaced.y == 50, "replay scope replaces destination with target origin");
        ClearReplay(plugin);

        CellData[][] originalGrid = Grid(10, 8);
        CellData kept = originalGrid[3][7];
        SetReplay(plugin, Event(DrillRoomOperation.Duplicate, 1, 0, 0, 8, 7, 5, 4,
            1, 0, 0, 0, 0));
        CellData[][] duplicate = EtgMultiplayerPlugin.DrillResizeCells(originalGrid, 10, 8, 1, 1);
        Check(duplicate.Length == 29 && duplicate[0].Length == 27,
            "duplicate resize adds 16-cell padding around the target window");
        Check(ReferenceEquals(duplicate[3][7], kept), "duplicate resize preserves existing cell references");
        Check(duplicate[28][26] == null, "duplicate resize leaves new tail slots null");

        SetReplay(plugin, Event(DrillRoomOperation.Fallback, 2, 0, 0, 8, 7, 5, 4,
            1, 0, 0, 0, 0));
        CellData[][] fallback = EtgMultiplayerPlugin.DrillResizeCells(originalGrid, 10, 8, 1, 1);
        Check(fallback.Length == 19 && fallback[0].Length == 17,
            "fallback resize adds 6-cell padding around the target window");

        CellData[][] large = Grid(40, 40);
        CellData tail = large[39][39];
        SetReplay(plugin, Event(DrillRoomOperation.Duplicate, 3, 0, 0, 0, 0, 1, 1,
            1, 0, 0, 0, 0));
        CellData[][] grown = EtgMultiplayerPlugin.DrillResizeCells(large, 40, 40, 1, 1);
        Check(grown.Length == 40 && grown[0].Length == 40 && ReferenceEquals(grown[39][39], tail),
            "resize is only-grow and never truncates the existing tail");
        ClearReplay(plugin);
    }

    private static void InstalledHooks()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        Harmony harmony = new Harmony();
        Invoke(plugin, "InstallDrillRoomHooks", harmony);
        Check(harmony.PatchCalls == 11,
            "eleven drill patches cover chest interaction, use/effect, both iterators and room/shape hooks");
        Check(harmony.Patched.Count(name => name == "Chest.Interact") == 1
            && harmony.PatchedPrefixes.Count(name =>
                name == "Chest.Interact<-EtgMultiplayerPlugin.DrillChestInteractPrefix") == 1,
            "Chest.Interact(PlayerController) receives the explicit drill interaction prefix");
        Check(harmony.Patched.Count(name => name == "PaydayDrillItem.DoEffect") == 1
            && harmony.Patched.Count(name => name == "PaydayDrillItem.CanBeUsed") == 1,
            "the real DoEffect/CanBeUsed pair receives the client request and same-source guards");
        Check(harmony.Patched.Count(name => name == "PaydayDrillItem.HandleSeamlessTransitionToCombatRoom") == 1
            && harmony.Patched.Count(name => name == "PaydayDrillItem.HandleTransitionToFallbackCombatRoom") == 1
            && harmony.Patched.Count(name => name.EndsWith(".MoveNext", StringComparison.Ordinal)) == 2,
            "both real transition factories receive postfixes and both iterator MoveNexts receive transpilers");
        Check(harmony.Patched.Count(name => name == "Dungeon.RuntimeDuplicateChunk") == 1
            && harmony.Patched.Count(name => name == "Dungeon.AddRuntimeRoom") == 1,
            "both real runtime-room creation methods receive postfix/transpiler hooks");
        Check(harmony.Patched.Count(name => name == "PaydayDrillItem.ExpandRoom") == 1
            && harmony.Patched.Count(name => name == "PaydayDrillItem.ShrinkRoom") == 1,
            "both real shape methods receive publish postfixes");
    }

    private static void HostTransition()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        PaydayDrillItem item = new PaydayDrillItem();
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 12, 9);
        MethodInfo seamless = DrillMethod("HandleSeamlessTransitionToCombatRoom");
        Transform customParent = new Transform();
        customParent.name = "custom-parent";
        Chest chest = NewChest(41, new Vector3(104.5f, 84.25f, 0.5f, source), customParent);
        source.RegisterInteractable(chest);
        chest.IsLocked = true;
        chest.PreventFuse = true;
        chest.majorBreakable.TemporarilyInvulnerable = true;

        IEnumerator original = new StepEnumerator(new Action[] {
            delegate {
                object context = Read(plugin, "activeDrillTransition");
                Check(context != null && ReferenceEquals(Read(context, "Item"), item)
                    && ReferenceEquals(Read(context, "Source"), source)
                    && ReferenceEquals(Read(context, "Chest"), chest)
                    && Convert.ToInt32(Read(context, "ChestId")) == 41
                    && ReferenceEquals(Read(context, "OriginalChestParent"), customParent)
                    && Read(context, "LastChestState") == null,
                    "host context carries real chest, author id, custom parent and no prior state");
                Check(chest.transform.position == new Vector3(104.5f, 84.25f, 0.5f)
                    && ReferenceEquals(chest.transform.parent, customParent) && chest.IsLocked,
                    "chest is untouched before the first host creation");
                Check(History(plugin).Count == 0 && plugin.PeerSends.Count == 0,
                    "no host history entry or send exists before native creation");
                EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(target);
                Check(context != null && ReferenceEquals(Read(context, "Target"), target),
                    "host creation postfix records the returned target");
                Check(context != null && Read(context, "LastChestState") != null,
                    "host context records the creation chest baseline");
            },
            delegate {
                Check(chest.IsLocked, "host chest remains locked through the first live MoveNext");
                chest.transform.parent = target.hierarchyParent;
                chest.transform.position = new Vector3(132.5f, 94.25f, 1.5f, target);
                source.DeregisterInteractable(chest);
                target.RegisterInteractable(chest);
            },
            delegate {
                Check(chest.IsLocked, "host chest is still locked before completion");
                chest.ForceUnlock();
            }
        }, new bool[] { true, true, false });
        IEnumerator wrapped = original;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, chest, seamless, ref wrapped);
        object transitionContext = Read(wrapped, "context");
        Check(!ReferenceEquals(wrapped, original), "host transition factory result is wrapped");
        Check(wrapped.MoveNext(), "first wrapped MoveNext steps the original enumerator");
        Check(Read(plugin, "activeDrillTransition") == null, "host scope is restored after MoveNext");
        Check(((IDictionary)Read(plugin, "drillHostRooms")).Count == 1,
            "creation postfix records the host room immediately");
        Check(History(plugin).Count == 1 && plugin.PeerSends.Count == 0,
            "first creation records one history entry; unchanged step adds none and does not auto-send");

        DrillRoomEvent? created = HistoryAt(plugin, 0);
        Check(created.HasValue && created.Value.Operation == DrillRoomOperation.Duplicate
            && created.Value.Sequence == 1 && created.Value.SourceX == 100 && created.Value.SourceY == 80
            && created.Value.TargetX == 130 && created.Value.TargetY == 90
            && created.Value.Width == 12 && created.Value.Height == 9 && created.Value.ChestId == 41
            && created.Value.ChestX == 104.5f && created.Value.ChestY == 84.25f
            && created.Value.ChestZ == 0.5f,
            "first creation packet carries host geometry and the chest base position");
        Check(created.HasValue && created.Value.ChestFlags
            == (DrillChestFlags.SourceRegistered | DrillChestFlags.Locked
                | DrillChestFlags.PreventFuse | DrillChestFlags.Invulnerable),
            "creation flags bind source registration, lock, fuse and invulnerability");

        Check(wrapped.MoveNext(), "second wrapped MoveNext publishes the moved chest as true");
        Check(History(plugin).Count == 2, "moved true step adds one chest-state history entry");
        DrillRoomEvent? moved = HistoryAt(plugin, 1);
        Check(moved.HasValue && moved.Value.Operation == DrillRoomOperation.ChestState
            && moved.Value.Sequence == 2 && moved.Value.ChestId == 41
            && moved.Value.ChestX == 132.5f && moved.Value.ChestY == 94.25f && moved.Value.ChestZ == 1.5f
            && moved.Value.ChestFlags == (DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.Locked
                | DrillChestFlags.PreventFuse | DrillChestFlags.Invulnerable | DrillChestFlags.InTarget),
            "moved true packet reflects target parent, registration, lock and location");
        Check(chest.ForceUnlockCalls == 0 && !source.IsRegistered(chest) && target.IsRegistered(chest)
            && source.OnExitRangeCalls == 1 && chest.OnExitRangeCalls == 1,
            "host observes source exit and target registration without consuming the lock");

        Check(!wrapped.MoveNext(), "third wrapped MoveNext publishes the changed state as false");
        Check(History(plugin).Count == 3, "changed false step still records one history entry");
        DrillRoomEvent? unlocked = HistoryAt(plugin, 2);
        Check(unlocked.HasValue && unlocked.Value.Operation == DrillRoomOperation.ChestState
            && unlocked.Value.Sequence == 3 && (unlocked.Value.ChestFlags & DrillChestFlags.Locked) == 0
            && (unlocked.Value.ChestFlags & DrillChestFlags.InTarget) != 0,
            "false completion publishes the unlocked target state");
        Check(chest.ForceUnlockCalls == 1 && !chest.IsLocked
            && chest.OpenCalls == 0 && chest.DoEffectCalls == 0,
            "host completion unlocks without Open or DoEffect");
        Check(!wrapped.MoveNext() && History(plugin).Count == 3 && plugin.PeerSends.Count == 0,
            "an unchanged false epilogue adds no duplicate history and no automatic send");
        IDictionary hostRooms = (IDictionary)Read(plugin, "drillHostRooms");
        Check(hostRooms.Count == 0 && !hostRooms.Contains(target),
            "host completion removes the room mapping without leaking it");
        object latest = Read(transitionContext, "LastChestState");
        Check(latest is DrillRoomEvent && ((DrillRoomEvent)latest).Sequence == 3,
            "saved host context retains the last observed chest packet");

        plugin = NewPlugin(false);
        PaydayDrillItem outerItem = new PaydayDrillItem();
        PaydayDrillItem innerItem = new PaydayDrillItem();
        RoomHandler outerSource = Room(1, 2, 3, 4);
        RoomHandler outerTarget = Room(10, 20, 3, 4);
        RoomHandler innerSource = Room(5, 6, 7, 8);
        RoomHandler innerTarget = Room(30, 40, 7, 8);
        Chest outerChest = NewChest(42, new Vector3(1, 2, 0, outerSource), null);
        Chest innerChest = NewChest(43, new Vector3(5, 6, 0, innerSource), null);
        IEnumerator nested = new StepEnumerator(new Action[] {
            delegate {
                object context = Read(plugin, "activeDrillTransition");
                Check(context != null && ReferenceEquals(Read(context, "Source"), innerSource)
                    && ReferenceEquals(Read(context, "Chest"), innerChest),
                    "nested scope selects the inner source and chest");
                EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(innerTarget);
            }
        }, new bool[] { true });
        IEnumerator outer = new StepEnumerator(new Action[] {
            delegate {
                EtgMultiplayerPlugin.DrillTransitionPostfix(innerItem, innerSource, innerChest,
                    DrillMethod("HandleSeamlessTransitionToCombatRoom"), ref nested);
                nested.MoveNext();
                object restored = Read(plugin, "activeDrillTransition");
                Check(restored != null && ReferenceEquals(Read(restored, "Source"), outerSource),
                    "nested finally restores the previous outer scope");
                EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(outerTarget);
            }
        }, new bool[] { true });
        EtgMultiplayerPlugin.DrillTransitionPostfix(outerItem, outerSource, outerChest,
            DrillMethod("HandleTransitionToFallbackCombatRoom"), ref outer);
        outer.MoveNext();
        Check(Read(plugin, "activeDrillTransition") == null, "outer scope is cleared after nested completion");
        Check(((IDictionary)Read(plugin, "drillHostRooms")).Count == 2,
            "nested creation records both host rooms");
        Check(History(plugin).Count == 2 && plugin.PeerSends.Count == 0,
            "nested scope records one creation history entry per room without automatic sends");
        Check(HistoryAt(plugin, 0).HasValue && HistoryAt(plugin, 0).Value.ChestId == 43
            && HistoryAt(plugin, 1).HasValue && HistoryAt(plugin, 1).Value.ChestId == 42,
            "nested history entries retain each scope's authored chest id");

        plugin = NewPlugin(false);
        plugin.sessionStarted = false;
        IEnumerator offline = new StepEnumerator(new Action[] {
            delegate { Check(false, "offline must not step native"); }
        }, new bool[] { true });
        IEnumerator offlineResult = offline;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, chest, seamless, ref offlineResult);
        Check(ReferenceEquals(offlineResult, offline), "offline transition is not wrapped");

        plugin = NewPlugin(true);
        IEnumerator client = new StepEnumerator(new Action[] {
            delegate { Check(false, "client must not step native"); }
        }, new bool[] { true });
        IEnumerator clientResult = client;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, chest, seamless, ref clientResult);
        Check(ReferenceEquals(clientResult, client), "client transition is not wrapped");
    }

    private static void HostShapeFilter()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        PaydayDrillItem item = new PaydayDrillItem();
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 12, 9);
        Chest chest = NewChest(51, new Vector3(103, 83, 0.25f, source), null);
        MethodInfo expand = typeof(PaydayDrillItem).GetMethod("ExpandRoom",
            BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo shrink = typeof(PaydayDrillItem).GetMethod("ShrinkRoom",
            BindingFlags.Instance | BindingFlags.NonPublic);
        IEnumerator original = new StepEnumerator(new Action[] {
            delegate { EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(target); }
        }, new bool[] { true });
        IEnumerator wrapped = original;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, chest,
            DrillMethod("HandleTransitionToFallbackCombatRoom"), ref wrapped);
        wrapped.MoveNext();

        EtgMultiplayerPlugin.DrillRoomShapePostfix(new PaydayDrillItem(), target, expand);
        Check(History(plugin).Count == 1, "shape ignores another drill item");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, Room(0, 0, 1, 1), expand);
        Check(History(plugin).Count == 1, "shape ignores an unscoped room");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, target, expand);
        DrillRoomEvent? expanded = HistoryAt(plugin, 1);
        Check(History(plugin).Count == 2 && expanded.HasValue
            && expanded.Value.Operation == DrillRoomOperation.Expand
            && expanded.Value.ChestId == 51 && expanded.Value.Width == 12 && expanded.Value.Height == 9,
            "host expand records its chest state and distinct target dimensions");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, target, shrink);
        DrillRoomEvent? shrunk = HistoryAt(plugin, 2);
        Check(shrunk.HasValue && shrunk.Value.Operation == DrillRoomOperation.Shrink
            && shrunk.Value.Sequence == 3 && shrunk.Value.ChestId == 51,
            "host shrink records the next chest sequence in history");
    }

    private static void ClientOrdering()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest chest = NewChest(61, new Vector3(101, 81, 0, source), source.hierarchyParent);
        DrillRoomEvent first = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 11, 9,
            61, 101, 81, 0, DrillChestFlags.SourceParent
                | DrillChestFlags.SourceRegistered | DrillChestFlags.Locked);
        DrillRoomEvent second = Event(DrillRoomOperation.Fallback, 2, 100, 80, 160, 110, 24, 18,
            61, 101, 81, 0, DrillChestFlags.SourceParent
                | DrillChestFlags.SourceRegistered | DrillChestFlags.Locked);

        Send(plugin, second);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 0 && dungeon.AddRuntimeRoomCalls == 0,
            "CONTROL ordering: seq 2 cannot create before seq 1");
        Check(Applied(plugin) == 0 && Pending(plugin).Count == 1,
            "out-of-order event remains queued without advancing");

        Send(plugin, first);
        Send(plugin, first);
        Check(Pending(plugin).Count == 2 && PendingContains(plugin, 1) && PendingContains(plugin, 2),
            "exact duplicate keeps one seq1 while the previously queued seq2 remains");
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 1 && dungeon.AddRuntimeRoomCalls == 0
            && Applied(plugin) == 1, "one tick applies exactly one next sequence");
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 1 && dungeon.AddRuntimeRoomCalls == 1
            && Applied(plugin) == 2 && Pending(plugin).Count == 0,
            "following tick advances the queued fallback");
        Check(dungeon.LastDuplicateDimensions.x == 11 && dungeon.LastDuplicateDimensions.y == 9
            && dungeon.LastRoom.area.dimensions.x == 24 && dungeon.LastRoom.area.dimensions.y == 18,
            "duplicate and fallback keep their distinct host dimensions");
    }

    private static void ClientDropOrigin()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        AddRoom(dungeon.data, 130, 90, 10, 8);
        Chest chest = NewChest(71, new Vector3(999, 999, 0, null), null);
        DrillRoomEvent dropped = Event(DrillRoomOperation.Duplicate, 1, 999, 999, 130, 90, 10, 8,
            71, 999, 999, 0, DrillChestFlags.SourceParent
                | DrillChestFlags.SourceRegistered | DrillChestFlags.Locked);
        Send(plugin, dropped);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 0,
            "CONTROL origin: target-room decoy cannot replace the missing host source");
        Check(Applied(plugin) == 0 && PendingContains(plugin, 1),
            "missing source does not advance the client stream");

        RoomHandler source = AddRoom(dungeon.data, 999, 999, 2, 2);
        chest.transform.position = new Vector3(999, 999, 0, source);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 1 && Applied(plugin) == 1,
            "source arrival resumes the same queued event");
    }

    private static void ClientChestBinding()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest wrong = NewChest(82, new Vector3(101, 81, 0, source), source.hierarchyParent);
        Vector3 expectedPosition = new Vector3(101, 81, 0, source);
        DrillRoomEvent creation = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            81, 101, 81, 0, DrillChestFlags.SourceParent
                | DrillChestFlags.SourceRegistered | DrillChestFlags.Locked);
        Send(plugin, creation);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 0 && PendingContains(plugin, 1),
            "CONTROL chest binding: a near neighbour with another id cannot satisfy the packet");
        Check(!wrong.IsLocked && !source.IsRegistered(wrong) && wrong.transform.position == expectedPosition,
            "wrong near chest stays untouched before the authored chest exists");

        Chest correct = NewChest(81, expectedPosition, source.hierarchyParent);
        Tick(plugin);
        object context = ClientContext(plugin, 130, 90);
        Check(dungeon.RuntimeDuplicateCalls == 1 && Applied(plugin) == 1 && context != null,
            "authored chest arrival resumes the queued creation");
        Check(context != null && ReferenceEquals(Read(context, "Chest"), correct)
            && Convert.ToInt32(Read(context, "ChestId")) == 81,
            "client binds the one chest by its original environment id");
        Check(context != null && ReferenceEquals(correct.transform.parent, source.hierarchyParent)
            && correct.IsLocked && source.IsRegistered(correct) && !wrong.IsLocked,
            "bound chest receives the packet state while the near neighbour stays cold");
        Check(!source.IsRegistered(wrong) && wrong.transform.position == expectedPosition,
            "wrong near chest is neither registered nor moved");

        DrillRoomEvent move = Event(DrillRoomOperation.ChestState, 2, 100, 80, 130, 90, 10, 8,
            81, 104.5f, 84.5f, 1, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.Locked | DrillChestFlags.InTarget);
        Send(plugin, move);
        Tick(plugin);
        object afterMove = ClientContext(plugin, 130, 90);
        Check(afterMove != null && ReferenceEquals(Read(afterMove, "Chest"), correct)
            && correct.transform.position == new Vector3(104.5f, 84.5f, 1)
            && !source.IsRegistered(correct) && wrong.transform.position == expectedPosition,
            "later chest event keeps the same bound reference and leaves the neighbour alone");

        correct.transform.position = new Vector3(99, 79, 0, null);
        Chest sameIdClone = NewChest(81, new Vector3(140, 95, 0, null), null);
        DrillRoomEvent later = Event(DrillRoomOperation.ChestState, 3, 100, 80, 130, 90, 10, 8,
            81, 105.5f, 85.5f, 2, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.Locked | DrillChestFlags.InTarget);
        Send(plugin, later);
        Tick(plugin);
        object afterIdentity = ClientContext(plugin, 130, 90);
        Check(afterIdentity != null && ReferenceEquals(Read(afterIdentity, "Chest"), correct)
            && correct.transform.position == new Vector3(105.5f, 85.5f, 2)
            && sameIdClone.transform.position == new Vector3(140, 95, 0),
            "moving the bound chest does not rebind it to a same-id neighbour");
    }

    private static void ClientChestState()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Transform originalParent = new Transform();
        originalParent.name = "original-parent";
        Chest chest = NewChest(91, new Vector3(103, 83, 0.5f, source), originalParent);

        DrillRoomEvent creation = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            91, 103, 83, 0.5f, DrillChestFlags.SourceRegistered
                | DrillChestFlags.Locked | DrillChestFlags.PreventFuse | DrillChestFlags.Invulnerable);
        Send(plugin, creation);
        Tick(plugin);
        Check(chest.IsLocked && chest.PreventFuse
            && chest.majorBreakable.TemporarilyInvulnerable
            && chest.ForceKillFuseCalls == 1 && chest.ForceUnlockCalls == 0
            && chest.specRigidbody.ReinitializeCalls == 0 && chest.sprite.UpdateZDepthCalls == 0,
            "initial chest packet applies lock/fuse/invulnerable without movement side effects");
        Check(source.IsRegistered(chest) && chest.LockVisualChanges == 1
            && chest.OnExitRangeCalls == 0 && source.OnExitRangeCalls == 0,
            "initial registration and locked animation happen exactly once");

        DrillRoomEvent enter = Event(DrillRoomOperation.ChestState, 2, 100, 80, 130, 90, 10, 8,
            91, 134.5f, 94.5f, 1.5f, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.PreventFuse
                | DrillChestFlags.Invulnerable | DrillChestFlags.InTarget);
        Send(plugin, enter);
        Tick(plugin);
        RoomHandler target = ContextTarget(plugin, 130, 90);
        Check(target != null && ReferenceEquals(chest.transform.parent, target.hierarchyParent)
            && target.IsRegistered(chest) && !source.IsRegistered(chest),
            "enter state applies target parent and swaps source/target registration");
        Check(!chest.IsLocked && chest.ForceUnlockCalls == 1 && chest.OpenCalls == 0
            && chest.DoEffectCalls == 0,
            "client unlocked animation uses only ForceUnlock and never Open/DoEffect");
        Check(chest.LockVisualChanges == 2 && source.OnExitRangeCalls == 1
            && chest.OnExitRangeCalls == 1,
            "client lock/unlock animation and source exit happen exactly once");
        Check(chest.specRigidbody.ReinitializeCalls == 1 && PathBlocker.Calls == 1
            && !PathBlocker.LastBlockGoopsToo && chest.sprite.UpdateZDepthCalls == 1,
            "enter movement runs rigidbody reinitialize, PathBlocker and Z update once");

        DrillRoomEvent repeat = Event(DrillRoomOperation.ChestState, 3, 100, 80, 130, 90, 10, 8,
            91, 134.5f, 94.5f, 1.5f, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.PreventFuse
                | DrillChestFlags.Invulnerable | DrillChestFlags.InTarget);
        Send(plugin, repeat);
        Tick(plugin);
        Check(chest.ForceUnlockCalls == 1 && chest.LockVisualChanges == 2
            && chest.ForceKillFuseCalls == 1 && chest.specRigidbody.ReinitializeCalls == 1
            && PathBlocker.Calls == 1 && chest.sprite.UpdateZDepthCalls == 1,
            "identical chest state produces no repeated unlock, fuse, rigidbody or Z side effect");

        DrillRoomEvent clearFlags = Event(DrillRoomOperation.ChestState, 4, 100, 80, 130, 90, 10, 8,
            91, 134.5f, 94.5f, 1.5f, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.InTarget);
        Send(plugin, clearFlags);
        Tick(plugin);
        Check(!chest.PreventFuse && !chest.majorBreakable.TemporarilyInvulnerable
            && chest.ForceKillFuseCalls == 1,
            "clearing PreventFuse/Invulnerable does not invoke a second fuse kill");

        DrillRoomEvent leave = Event(DrillRoomOperation.ChestState, 5, 100, 80, 130, 90, 10, 8,
            91, 103, 83, 0.5f, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered);
        Send(plugin, leave);
        Tick(plugin);
        Check(ReferenceEquals(chest.transform.parent, source.hierarchyParent)
            && source.IsRegistered(chest) && target != null && !target.IsRegistered(chest)
            && chest.specRigidbody.ReinitializeCalls == 2 && chest.sprite.UpdateZDepthCalls == 2
            && PathBlocker.Calls == 1,
            "return movement restores source state without a second PathBlocker entry");
        Check(target != null && target.OnExitRangeCalls == 1 && chest.OnExitRangeCalls == 2
            && chest.ForceUnlockCalls == 1 && chest.OpenCalls == 0 && chest.DoEffectCalls == 0,
            "return observes target exit/range exactly once and does not reopen or unlock again");
    }

    private static void ClientParents()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Transform custom = new Transform();
        custom.name = "custom";
        Chest chest = NewChest(92, new Vector3(102, 82, 0, source), custom);
        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            92, 102, 82, 0, DrillChestFlags.SourceRegistered));
        Tick(plugin);
        object context = ClientContext(plugin, 130, 90);
        Check(context != null && ReferenceEquals(chest.transform.parent, custom)
            && ReferenceEquals(Read(context, "OriginalChestParent"), custom),
            "custom original parent is preserved and carried by the client context");

        plugin = NewClient();
        dungeon = GameManager.Instance.Dungeon;
        source = AddRoom(dungeon.data, 100, 80, 10, 8);
        chest = NewChest(93, new Vector3(102, 82, 0, source), null);
        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            93, 102, 82, 0, DrillChestFlags.SourceRegistered));
        Tick(plugin);
        context = ClientContext(plugin, 130, 90);
        Check(context != null && chest.transform.parent == null
            && Read(context, "OriginalChestParent") == null,
            "null original parent stays null through client creation");

        plugin = NewClient();
        dungeon = GameManager.Instance.Dungeon;
        source = AddRoom(dungeon.data, 100, 80, 10, 8);
        custom = new Transform();
        custom.name = "source-overrides-custom";
        chest = NewChest(94, new Vector3(102, 82, 0, source), custom);
        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            94, 102, 82, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        context = ClientContext(plugin, 130, 90);
        Check(context != null && ReferenceEquals(chest.transform.parent, source.hierarchyParent)
            && ReferenceEquals(Read(context, "OriginalChestParent"), custom),
            "explicit source-parent flag overrides a custom original parent");

        plugin = NewClient();
        dungeon = GameManager.Instance.Dungeon;
        source = AddRoom(dungeon.data, 100, 80, 10, 8);
        chest = NewChest(95, new Vector3(102, 82, 0, source), null);
        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            95, 102, 82, 0, DrillChestFlags.TargetParent | DrillChestFlags.TargetRegistered));
        Tick(plugin);
        context = ClientContext(plugin, 130, 90);
        RoomHandler target = ContextTarget(plugin, 130, 90);
        Check(context != null && target != null
            && ReferenceEquals(chest.transform.parent, target.hierarchyParent),
            "explicit target-parent flag uses the rebuilt target room");
    }

    private static void ClientDaisRoundTrip()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Transform dais = new Transform();
        dais.name = "Gungeon_Treasure_Dais(Clone)";
        Transform godRay = new Transform();
        godRay.name = "GodRay_Placeable(Clone)";
        Transform unrelated = new Transform();
        unrelated.name = "Unrelated";
        source.hierarchyParent.AddChild(dais);
        source.hierarchyParent.AddChild(godRay);
        source.hierarchyParent.AddChild(unrelated);
        Chest chest = NewChest(96, new Vector3(103, 83, 0, source), source.hierarchyParent);
        source.RegisterInteractable(chest);
        PaydayDrillItem drill = PickupObjectDatabase.Drill;

        DrillRoomEvent creation = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            96, 103, 83, 0, DrillChestFlags.SourceParent
                | DrillChestFlags.SourceRegistered | DrillChestFlags.Locked);
        Send(plugin, creation);
        Tick(plugin);
        object context = ClientContext(plugin, 130, 90);
        IList movedObjects = context == null ? null : (IList)Read(context, "MovedObjects");
        Check(movedObjects != null && movedObjects.Count == 2
            && ReferenceEquals(movedObjects[0], dais) && ReferenceEquals(movedObjects[1], godRay)
            && !movedObjects.Contains(unrelated),
            "duplicate context binds only the original Dais and GodRay field names");
        Check(drill.MoveObjectCalls.Count == 0,
            "initial source-side chest packet does not move the reward-room objects");

        DrillRoomEvent enter = Event(DrillRoomOperation.ChestState, 2, 100, 80, 130, 90, 10, 8,
            96, 133, 93, 0, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.Locked | DrillChestFlags.InTarget);
        Send(plugin, enter);
        Tick(plugin);
        Check(drill.MoveObjectCalls.Count == 2
            && ReferenceEquals(drill.MoveObjectCalls[0].Object, dais)
            && ReferenceEquals(drill.MoveObjectCalls[0].From, source)
            && ReferenceEquals(drill.MoveObjectCalls[0].To, ContextTarget(plugin, 130, 90))
            && ReferenceEquals(drill.MoveObjectCalls[1].Object, godRay)
            && ReferenceEquals(drill.MoveObjectCalls[1].To, ContextTarget(plugin, 130, 90)),
            "entering target calls the real private MoveObjectBetweenRooms for Dais then GodRay");

        DrillRoomEvent enterAgain = Event(DrillRoomOperation.ChestState, 3, 100, 80, 130, 90, 10, 8,
            96, 134, 94, 0.5f, DrillChestFlags.TargetParent
                | DrillChestFlags.TargetRegistered | DrillChestFlags.Locked | DrillChestFlags.InTarget);
        Send(plugin, enterAgain);
        Tick(plugin);
        Check(drill.MoveObjectCalls.Count == 2,
            "another in-target chest update does not repeat MoveObjectBetweenRooms");

        DrillRoomEvent leave = Event(DrillRoomOperation.ChestState, 4, 100, 80, 130, 90, 10, 8,
            96, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered
                | DrillChestFlags.Locked);
        Send(plugin, leave);
        Tick(plugin);
        Check(drill.MoveObjectCalls.Count == 4
            && ReferenceEquals(drill.MoveObjectCalls[2].Object, dais)
            && ReferenceEquals(drill.MoveObjectCalls[2].From, ContextTarget(plugin, 130, 90))
            && ReferenceEquals(drill.MoveObjectCalls[2].To, source)
            && ReferenceEquals(drill.MoveObjectCalls[3].Object, godRay)
            && ReferenceEquals(drill.MoveObjectCalls[3].To, source),
            "returning calls MoveObjectBetweenRooms for Dais then GodRay from target to source");

        DrillRoomEvent leaveAgain = Event(DrillRoomOperation.ChestState, 5, 100, 80, 130, 90, 10, 8,
            96, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered
                | DrillChestFlags.Locked);
        Send(plugin, leaveAgain);
        Tick(plugin);
        Check(drill.MoveObjectCalls.Count == 4 && Applied(plugin) == 5,
            "repeated source-side state does not repeat the return move");

        int moveCalls = drill.MoveObjectCalls.Count;
        int duplicateCalls = dungeon.RuntimeDuplicateCalls;
        Send(plugin, creation);
        Tick(plugin);
        Check(drill.MoveObjectCalls.Count == moveCalls
            && dungeon.RuntimeDuplicateCalls == duplicateCalls && Applied(plugin) == 5,
            "replaying an already-applied duplicate packet has no repeat side effect");
    }

    private static void ClientGeometryAndShapes()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest chest = NewChest(97, new Vector3(103, 83, 0, source), source.hierarchyParent);
        PaydayDrillItem drill = PickupObjectDatabase.Drill;
        Pathfinder pathfinder = Pathfinder.Instance;

        DrillRoomEvent duplicate = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 12, 9,
            97, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered);
        Send(plugin, duplicate);
        Tick(plugin);
        RoomHandler duplicateRoom = dungeon.LastRoom;
        Check(dungeon.RuntimeDuplicateCalls == 1
            && dungeon.LastDuplicateSourceOrigin.x == 100 && dungeon.LastDuplicateSourceOrigin.y == 80,
            "duplicate native call receives host origin, not target origin");
        Check(duplicateRoom != null && duplicateRoom.area.basePosition.x == 130
            && duplicateRoom.area.basePosition.y == 90,
            "duplicate fake native room is built at the real target origin");
        Check(dungeon.LastDuplicateDimensions.x == 12 && dungeon.LastDuplicateDimensions.y == 9
            && duplicateRoom != null && duplicateRoom.area.dimensions.x == 12
            && duplicateRoom.area.dimensions.y == 9,
            "duplicate passes and returns the host event dimensions");
        Check(source.area.dimensions.x == 10 && source.area.dimensions.y == 8
            && source.area.basePosition.x == 100 && source.area.basePosition.y == 80,
            "duplicate preserves source dimensions and origin");
        Check(duplicateRoom != null && duplicateRoom.CompletelyPreventLeaving
            && pathfinder.InitializeCalls == 1 && ReferenceEquals(pathfinder.LastData, dungeon.data),
            "duplicate creation closes the room and rebuilds Pathfinder");
        Check(duplicateRoom != null && dungeon.data.rooms.Contains(duplicateRoom)
            && dungeon.TilemapChanges >= 1 && dungeon.data.cellData.Length > 130
            && dungeon.data.cellData[130].Length > 90 && dungeon.data.cellData[130][90] != null,
            "duplicate updates native room table, cells and tilemap stand-in");

        DrillRoomEvent fallback = Event(DrillRoomOperation.Fallback, 2, 100, 80, 160, 110, 24, 18,
            97, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered);
        Send(plugin, fallback);
        Tick(plugin);
        RoomHandler fallbackRoom = dungeon.LastRoom;
        Check(dungeon.AddRuntimeRoomCalls == 1 && fallbackRoom != null
            && fallbackRoom.area.basePosition.x == 160 && fallbackRoom.area.basePosition.y == 110,
            "fallback fake native room is built at the real target origin");
        Check(fallbackRoom != null && fallbackRoom.area.dimensions.x == 24
            && fallbackRoom.area.dimensions.y == 18 && fallbackRoom.CompletelyPreventLeaving
            && pathfinder.InitializeCalls == 2,
            "fallback retains native dimensions and initializes Pathfinder");
        Check(pathfinder.LastOrigin.x == 160 && pathfinder.LastOrigin.y == 110
            && pathfinder.LastDimensions.x == 24 && pathfinder.LastDimensions.y == 18,
            "fallback path region uses its distinct target coordinates and dimensions");

        Send(plugin, Event(DrillRoomOperation.Expand, 3, 100, 80, 160, 110, 24, 18,
            97, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        Send(plugin, Event(DrillRoomOperation.Shrink, 4, 100, 80, 160, 110, 24, 18,
            97, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        Check(drill.ExpandCalls == 1 && drill.ShrinkCalls == 1,
            "client invokes both real private drill shape methods");
        Check(drill.PresentationRandomCalls > 0 && drill.EnemyWaveCalls == 0,
            "client keeps local presentation RNG and runs no enemy wave RNG");
        Check(Applied(plugin) == 4 && Pending(plugin).Count == 0,
            "shape events advance only through their scoped client room");
    }

    private static void ClientDrillVfx()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest chest = NewChest(99, new Vector3(103, 83, 0.5f, source), source.hierarchyParent);
        chest.name = "Gungeon_Treasure_Chest_Red";
        chest.specRigidbody.UnitCenter = new Vector2(103, 83);
        PaydayDrillItem drill = PickupObjectDatabase.Drill;
        drill.DrillVFXPrefab = new GameObject();
        drill.DrillVFXPrefab.name = "drill-vfx";
        Field(drill.GetType(), "m_baseChestOffset").SetValue(drill, new Vector3(0.25f, -0.5f, 0f));
        Field(drill.GetType(), "m_largeChestOffset").SetValue(drill, new Vector3(1f, 2f, 0f));

        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            99, 103, 83, 0.5f, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        Send(plugin, Event(DrillRoomOperation.ChestState, 2, 100, 80, 130, 90, 10, 8,
            99, 103, 83, 0.5f, DrillChestFlags.TargetParent | DrillChestFlags.TargetRegistered
                | DrillChestFlags.Locked | DrillChestFlags.InTarget));
        Tick(plugin);
        Vector3 expected = new Vector3(104.25f, 84.5f, 0.5f);
        Check(SpawnManager.SpawnVfxCalls == 1 && ReferenceEquals(SpawnManager.LastPrefab, drill.DrillVFXPrefab)
            && SpawnManager.LastPosition == expected,
            "client DrillVfx uses the authored prefab plus base and large-chest offsets from the source name");
        Check(SpawnManager.LastSprite != null && SpawnManager.LastSprite.HeightOffGround == 1f
            && SpawnManager.LastSprite.UpdateZDepthCalls == 1,
            "spawned DrillVfx receives HeightOffGround and one native-shaped Z update");
        object context = ClientContext(plugin, 130, 90);
        Check(context != null && ReferenceEquals(Read(context, "DrillVfx"), SpawnManager.LastSprite.gameObject),
            "client context retains the one spawned DrillVfx");

        Send(plugin, Event(DrillRoomOperation.ChestState, 3, 100, 80, 130, 90, 10, 8,
            99, 103, 83, 0.5f, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        Check(drill.DisappearDrillPoof.SpawnCalls == 1
            && drill.DisappearDrillPoof.LastPosition
                == SpawnManager.LastSprite.WorldBottomLeft + new Vector2(-0.0625f, 0.25f)
            && drill.DisappearDrillPoof.LastScale == 3f,
            "unlock spawns the authored disappear poof at the spawned sprite bottom-left");
        Check(UnityEngine.Object.DestroyCalls == 1 && Read(context, "DrillVfx") == null
            && drill.EnemyWaveCalls == 0 && drill.DoEffectCalls == 0,
            "unlock destroys only the tracked DrillVfx and runs no wave or DoEffect");
    }

    private static void Profile13()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        PlayerController user = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = Room(20, 30, 10, 8);
        Chest chest = NewChest(120, new Vector3(24.5f, 35.25f, 0f, room), null);
        user.CurrentRoom = room;
        user.CenterPosition = new Vector2(24f, 34f);
        room.NearestInteractable = chest;
        PaydayDrillItem drill = new PaydayDrillItem();

        Check(!EtgMultiplayerPlugin.DrillDoEffectPrefix(drill, user)
            && plugin.ActiveProfileSubmissions.Count == 1,
            "client DoEffect prefix submits one active-profile request and stops native effect");
        Check(plugin.ActiveProfileSubmissions.Count == 1
            && ReferenceEquals(plugin.ActiveProfileSubmissions[0].Item, drill)
            && plugin.ActiveProfileSubmissions[0].Profile == ActiveProfileDrill
            && plugin.ActiveProfileSubmissions[0].Point == new Vector2(24.5f, 35.25f),
            "drill prefix carries active profile 13, the real item and original chest point");
        Check(Convert.ToByte(Read(plugin, "ActiveProfileDrill")) == ActiveProfileDrill,
            "fake profile constant mirrors ActiveEffects profile 13");

        chest.IsMimic = true;
        Check(EtgMultiplayerPlugin.DrillDoEffectPrefix(drill, user)
            && plugin.ActiveProfileSubmissions.Count == 1,
            "mimic chest keeps native DoEffect and submits nothing");
        chest.IsMimic = false;
        room.NearestInteractable = null;
        Check(EtgMultiplayerPlugin.DrillDoEffectPrefix(drill, user)
            && plugin.ActiveProfileSubmissions.Count == 1,
            "missing drill chest keeps native DoEffect and submits nothing");

        plugin = NewPlugin(false);
        Check(EtgMultiplayerPlugin.DrillDoEffectPrefix(drill, user)
            && plugin.ActiveProfileSubmissions.Count == 0,
            "host/offline DoEffect is untouched by the client request prefix");
    }

    private static void DrillChestInteractionPrefix()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        plugin.mySlot = 2;
        RoomHandler room = Room(20, 30, 10, 8);
        Chest chest = NewChest(301, new Vector3(24.5f, 35.25f, 0f, room), null);
        Chest other = NewChest(302, new Vector3(28.5f, 35.25f, 0f, room), null);
        PlayerController user = GameManager.Instance.PrimaryPlayer;
        user.CurrentRoom = room;
        user.CenterPosition = new Vector2(24f, 34f);
        room.NearestInteractable = chest;
        PaydayDrillItem drill = new PaydayDrillItem();
        drill.Identity = 625;

        Check(!EtgMultiplayerPlugin.DrillDoEffectPrefix(drill, user)
            && plugin.TestActiveItemPendingCount == 1
            && plugin.TestActiveItemPendingItemId(0) == 625,
            "profile-13 submission records a real pending request for the chest point");
        Check(!EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "same-chest drill pending blocks the original Chest.Interact body");
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(other),
            "a pending drill on another chest leaves this chest interaction alone");

        plugin.TestClearActiveItemResultState();
        plugin.TestQueueActiveItemPending(626, 71, ActiveProfileHeal, chest.transform.position);
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "a different active profile on the same point does not block the chest");

        plugin.TestClearActiveItemResultState();
        plugin.TestAddActiveItemDrillContext(chest, chest.transform.position, false, false);
        Check(!EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "the real unresolved client drill context blocks its original chest");
        plugin.TestSetActiveItemDrillContextState(true, true);
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "a completed client drill context permits the next original chest interaction");

        plugin.TestClearActiveItemResultState();
        plugin.TestClearActiveItemDrillContexts();
        chest.IsMimic = true;
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "a mimic without a drill pending remains outside the interaction prefix");
        chest.IsMimic = false;

        EtgMultiplayerPlugin saved = EtgMultiplayerPlugin.Instance;
        EtgMultiplayerPlugin.Instance = null;
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "no plugin instance leaves Chest.Interact native");
        EtgMultiplayerPlugin.Instance = saved;

        plugin = NewClient();
        plugin.sessionStarted = false;
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "an offline plugin leaves Chest.Interact native");
        plugin = NewPlugin(false);
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "the host leaves Chest.Interact native");
    }

    private static void ActiveItemDrillResultGate()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        plugin.mySlot = 2;
        RoomHandler room = Room(20, 30, 10, 8);
        Chest chest = NewChest(303, new Vector3(24.5f, 35.25f, 0f, room), null);
        PlayerController user = GameManager.Instance.PrimaryPlayer;
        user.CurrentRoom = room;
        user.CenterPosition = new Vector2(24f, 34f);
        room.NearestInteractable = chest;
        PaydayDrillItem drill = new PaydayDrillItem();
        drill.Identity = 625;

        Check(!EtgMultiplayerPlugin.DrillDoEffectPrefix(drill, user)
            && plugin.TestActiveItemPendingCount == 1,
            "the active-result fixture starts from the real pending shape");
        int itemId = plugin.TestActiveItemPendingItemId(0);
        uint ordinal = plugin.TestActiveItemPendingOrdinal(0);
        Vector2 point = chest.transform.position;
        byte[] executed = ActiveItemUsedPacket(ActiveItemResultExecuted, ActiveItemReasonNone,
            itemId, ordinal, ActiveProfileDrill, point, 2);
        Check(executed.Length == ActiveItemUsedSize && executed[4] == ActiveItemUsedOpcode
            && executed[5] == ActiveItemResultExecuted && executed[6] == ActiveItemReasonNone
            && executed[7] == protocolRevision && BitConverter.ToInt32(executed, 8) == itemId
            && BitConverter.ToUInt32(executed, 12) == ordinal
            && executed[24] == ActiveProfileDrill && executed[25] == 2
            && executed[26] == 0 && executed[27] == 0,
            "the fixture result is a typed 0x5E datagram with the product revision");

        plugin.TestHandleActiveItemUsed(executed);
        Check(plugin.TestActiveItemPendingCount == 1
            && plugin.TestActiveItemReceiptCount == 0,
            "early drill Executed without a created context keeps pending and sends no ACK");

        plugin.TestAddActiveItemDrillContext(chest, point, false, false);
        plugin.TestHandleActiveItemUsed(executed);
        Check(plugin.TestActiveItemPendingCount == 1
            && plugin.TestActiveItemReceiptCount == 0,
            "a created but not entered drill context still keeps pending and sends no ACK");

        plugin.TestSetActiveItemDrillContextState(true, false);
        plugin.TestHandleActiveItemUsed(executed);
        byte[] receipt = plugin.TestActiveItemReceiptPacket(0);
        Check(plugin.TestActiveItemPendingCount == 0
            && plugin.TestActiveItemReceiptCount == 1
            && plugin.TestActiveItemReceiptKind(0) == 1,
            "LocalEntered lets the real handler retire pending and send the owner ACK");
        Check(receipt != null && receipt.Length == ActiveItemUsedSize
            && receipt[4] == ActiveItemRequestOpcode && receipt[6] == 1 && receipt[25] == 2
            && (receipt[26] & 0x80) != 0,
            "the owner ACK is a typed 28-byte receipt for the local slot");

        plugin.TestSetActiveItemDrillContextState(true, true);
        Check(EtgMultiplayerPlugin.DrillChestInteractPrefix(chest),
            "pending to entered to completed closes the same-chest interaction chain");

        plugin.TestClearActiveItemResultState();
        plugin.TestClearActiveItemDrillContexts();
        plugin.TestQueueActiveItemPending(626, 91, ActiveProfileDrill, point);
        plugin.TestHandleActiveItemUsed(ActiveItemUsedPacket(ActiveItemResultRejected,
            ActiveItemReasonProfile, 626, 91, ActiveProfileDrill, point, 2));
        Check(plugin.TestActiveItemPendingCount == 0
            && plugin.TestActiveItemReceiptCount == 1
            && plugin.TestActiveItemReceiptKind(0) == 3,
            "a terminal drill rejection retires pending and confirms rejection without an executed ACK");

        plugin.TestClearActiveItemResultState();
        plugin.TestQueueActiveItemPending(627, 92, ActiveProfileDrill, point);
        plugin.TestHandleActiveItemUsed(ActiveItemUsedPacket(ActiveItemResultRejected,
            ActiveItemReasonDeferred, 627, 92, ActiveProfileDrill, point, 2));
        Check(plugin.TestActiveItemPendingCount == 1
            && plugin.TestActiveItemPendingDeferred(0)
            && plugin.TestActiveItemReceiptCount == 0
            && plugin.TestActiveItemDeferredAnswers == 1,
            "a Deferred answer keeps the typed pending request and sends no ACK");

        plugin.TestClearActiveItemResultState();
        plugin.TestQueueActiveItemPending(628, 93, ActiveProfileDrill, point);
        plugin.TestHandleActiveItemUsed(ActiveItemUsedPacket(ActiveItemResultExecuted,
            ActiveItemReasonNone, 628, 93, ActiveProfileGoopCircle, point, 3));
        Check(plugin.TestActiveItemPendingCount == 1
            && plugin.TestActiveItemReceiptCount == 0,
            "a different owner slot cannot retire this process's drill pending");

        plugin.TestClearActiveItemResultState();
        plugin.TestHandleActiveItemUsed(ActiveItemUsedPacket(ActiveItemResultExecuted,
            ActiveItemReasonNone, 630, 95, ActiveProfileHeal, point, 3));
        Check(plugin.TestUnrelatedProfileApplications == 1,
            "unrelated profiles stay behind an explicit fake application boundary");
    }

    private static void HostParticipants()
    {
        Guid hostId = Guid.NewGuid();
        Guid peerId = Guid.NewGuid();
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        plugin.participantId = hostId;
        RoomHandler source = Room(100, 80, 10, 8);
        source.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.REWARD;
        RoomHandler other = Room(200, 200, 10, 8);
        RoomHandler target = Room(130, 90, 12, 9);
        target.Epicenter = new IntVector2(137, 96);
        PlayerController primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = source;
        primary.CenterPosition = new Vector2(101, 81);
        primary.transform.position = new Vector3(101, 81, 0, source);
        Chest chest = NewChest(130, new Vector3(104, 84, 0, source), source.hierarchyParent);
        Peer peer = new Peer {
            assignedSlot = 1, participantId = peerId, netPos = new Vector2(102, 82), Room = source
        };
        Peer otherRoom = new Peer {
            assignedSlot = 2, participantId = Guid.NewGuid(), netPos = new Vector2(7, 8), Room = other
        };
        Peer disconnected = new Peer {
            assignedSlot = 3, participantId = Guid.NewGuid(), netPos = new Vector2(9, 10), Room = source
        };
        plugin.remotePlayers[1] = peer;
        plugin.remotePlayers[2] = otherRoom;
        plugin.remotePlayers[3] = disconnected;
        plugin.DisconnectedSlots.Add(3);
        PaydayDrillItem item = new PaydayDrillItem();
        object context = CreateHostContext(plugin, item, source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(plugin, context);
        IDictionary participants = (IDictionary)Read(context, "Participants");
        Check(participants.Count == 2 && participants.Contains(0) && participants.Contains(1),
            "host factory captures host plus the one connected, living peer in the source room");
        Check((Guid)Read(participants[0], "Identity") == hostId
            && (Guid)Read(participants[1], "Identity") == peerId
            && (Vector2)Read(participants[0], "OriginalPosition") == new Vector2(101, 81)
            && (Vector2)Read(participants[1], "OriginalPosition") == new Vector2(102, 82)
            && (Vector2)Read(context, "OriginalChestPosition") == new Vector2(104, 84),
            "captured participants keep their real slot identities and pre-transition source positions");
        bool canUse = true;
        primary.CurrentRoom = source;
        source.NearestInteractable = chest;
        EtgMultiplayerPlugin.DrillCanBeUsedPostfix(primary, ref canUse);
        Check(!canUse, "a normal drill chest cannot open a second transition from the same source");
        chest.IsMimic = true;
        canUse = true;
        EtgMultiplayerPlugin.DrillCanBeUsedPostfix(primary, ref canUse);
        Check(canUse, "a mimic chest is not treated as the normal drill target");
        chest.IsMimic = false;
        Field(context.GetType(), "Completed").SetValue(context, true);
        canUse = true;
        EtgMultiplayerPlugin.DrillCanBeUsedPostfix(primary, ref canUse);
        Check(canUse, "a completed same-source transition no longer refuses the next chest");
        Field(context.GetType(), "Completed").SetValue(context, false);

        int start = History(plugin).Count;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        Check(History(plugin).Count == start + 2 && plugin.PeerSends.Count == 0,
            "host enter records one F8 participant history entry per captured slot without auto-send");
        DrillRoomEvent? hostEnter = FindHistory(plugin, start, DrillRoomOperation.ParticipantEnter, 0);
        DrillRoomEvent? peerEnter = FindHistory(plugin, start, DrillRoomOperation.ParticipantEnter, 1);
        Check(hostEnter.HasValue && hostEnter.Value.Participant == hostId
            && hostEnter.Value.PlayerX == 131f && hostEnter.Value.PlayerY == 91f
            && peerEnter.HasValue && peerEnter.Value.Participant == peerId
            && peerEnter.Value.PlayerX == 132f && peerEnter.Value.PlayerY == 92f,
            "REWARD duplicate enter applies each original source offset to the target origin");
        Check(primary.WarpCalls == 1 && primary.WarpPositions[0] == new Vector2(131, 91)
            && GameManager.Instance.AllPlayers.Length == 1,
            "host applies the enter body only to its slot-0 PrimaryPlayer, not a remote ghost");

        start = History(plugin).Count;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        Check(History(plugin).Count == start + 2
            && FindHistory(plugin, start, DrillRoomOperation.ParticipantReturn, 0).HasValue
            && FindHistory(plugin, start, DrillRoomOperation.ParticipantReturn, 1).HasValue,
            "host second participant warp records return for both captured slots");
        Check(primary.WarpCalls == 2 && primary.WarpPositions[1] == new Vector2(101, 81)
            && Convert.ToBoolean(Read(context, "ParticipantsInTarget")) == false,
            "host return warps the local body to its captured original position");

        plugin = NewPlugin(false);
        plugin.participantId = hostId;
        source = Room(300, 80, 10, 8);
        target = Room(330, 90, 24, 18);
        target.Epicenter = new IntVector2(342, 99);
        primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = source;
        primary.CenterPosition = new Vector2(301, 81);
        chest = NewChest(131, new Vector3(304, 84, 0, source), source.hierarchyParent);
        peer = new Peer {
            assignedSlot = 1, participantId = peerId, netPos = new Vector2(302, 82), Room = source
        };
        plugin.remotePlayers[1] = peer;
        context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleTransitionToFallbackCombatRoom");
        ActivateContext(plugin, context);
        start = History(plugin).Count;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        hostEnter = FindHistory(plugin, start, DrillRoomOperation.ParticipantEnter, 0);
        peerEnter = FindHistory(plugin, start, DrillRoomOperation.ParticipantEnter, 1);
        Check(hostEnter.HasValue && hostEnter.Value.PlayerX == 342f && hostEnter.Value.PlayerY == 96f
            && peerEnter.HasValue && peerEnter.Value.PlayerX == 342f && peerEnter.Value.PlayerY == 96f,
            "fallback enter ignores per-peer offsets and uses target epicenter minus three");

        plugin = NewPlugin(false);
        source = Room(10, 10, 5, 5);
        target = Room(30, 30, 5, 5);
        primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = source;
        primary.CenterPosition = new Vector2(11, 11);
        chest = NewChest(132, new Vector3(12, 12, 0, source), null);
        peer = new Peer {
            assignedSlot = 1, participantId = peerId, netPos = new Vector2(12, 12), Room = source
        };
        plugin.remotePlayers[1] = peer;
        plugin.DownedSlots.Add(1);
        context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(plugin, context);
        start = History(plugin).Count;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        Check(((IDictionary)Read(context, "Participants")).Count == 2
            && History(plugin).Count == start + 1
            && FindHistory(plugin, start, DrillRoomOperation.ParticipantEnter, 0).HasValue
            && !FindHistory(plugin, start, DrillRoomOperation.ParticipantEnter, 1).HasValue,
            "host captures the connected peer but excludes a downed peer from the enter body event");

        plugin = NewPlugin(false);
        source = Room(10, 10, 5, 5);
        primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = source;
        primary.CenterPosition = new Vector2(11, 11);
        chest = NewChest(133, new Vector3(12, 12, 0, source), null);
        peer = new Peer {
            assignedSlot = 1, participantId = peerId, netPos = new Vector2(12, 12), Room = source
        };
        plugin.remotePlayers[1] = peer;
        plugin.DisconnectedSlots.Add(1);
        context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        Check(((IDictionary)Read(context, "Participants")).Count == 1,
            "host factory excludes a disconnected same-room peer");

        plugin = NewPlugin(false);
        source = Room(10, 10, 5, 5);
        target = Room(30, 30, 5, 5);
        primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = source;
        primary.CenterPosition = new Vector2(11, 11);
        chest = NewChest(134, new Vector3(12, 12, 0, source), null);
        peer = new Peer {
            assignedSlot = 1, participantId = peerId, netPos = new Vector2(12, 12), Room = Room(90, 90, 3, 3)
        };
        plugin.remotePlayers[1] = peer;
        context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        Check(((IDictionary)Read(context, "Participants")).Count == 1,
            "host factory excludes a connected living peer in another room");
    }

    private static void DrillDeliveryLoss()
    {
        EtgMultiplayerPlugin host = NewPlugin(false);
        host.hostFloorCounter = 1;
        RoomHandler source = Room(10, 10, 10, 8);
        RoomHandler target = Room(30, 10, 10, 8);
        Chest hostChest = NewChest(901, new Vector3(12, 12, 0, source), source.hierarchyParent);
        hostChest.IsLocked = true;
        source.RegisterInteractable(hostChest);
        object context = CreateHostContext(host, new PaydayDrillItem(), source, hostChest, target,
            "HandleSeamlessTransitionToCombatRoom");
        PeerHandle handle = new PeerHandle(901);
        Guid member = Guid.NewGuid();
        Peer peer = NewReplayPeer(1, member, handle, 1, source);
        host.peers[handle] = peer;
        host.remotePlayers[1] = peer;
        BeginReplay(host, peer);
        PublishHistory(host, context, DrillRoomOperation.ParticipantEnter, 1, member, 32, 12);
        PublishHistory(host, context, DrillRoomOperation.Expand, 0, Guid.Empty, 0, 0);
        hostChest.IsLocked = false;
        PublishHistory(host, context, DrillRoomOperation.ChestState, 0, Guid.Empty, 0, 0);
        Tick(host);
        Check(host.PeerSends.Count == 4 && peer.drillRoomAcknowledgedCursor == 0,
            "transport Sent sends four events but does not acknowledge any application");

        EtgMultiplayerPlugin client = NewClient();
        client.mySlot = 1;
        client.participantId = member;
        RoomHandler clientSource = AddRoom(GameManager.Instance.Dungeon.data, 10, 10, 10, 8);
        Chest clientChest = NewChest(901, new Vector3(12, 12, 0, clientSource), clientSource.hierarchyParent);
        clientChest.IsLocked = true;
        clientSource.RegisterInteractable(clientChest);
        GameManager clientManager = GameManager.Instance;
        EtgMultiplayerPlugin.Instance = client;
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[1].Packet);
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[2].Packet);
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[3].Packet);
        Tick(client);
        Check(Applied(client) == 0 && clientManager.Dungeon.RuntimeDuplicateCalls == 0,
            "lost creation holds all later member/geometry/unlock events without skipping a sequence");

        EtgMultiplayerPlugin.Instance = host;
        UnityEngine.Time.unscaledTime = 0.36f;
        Tick(host);
        Check(host.PeerSends.Count == 8 && host.PeerSends.Count > 4
            && DrillRoomWire.Read(host.PeerSends[4].Packet).Sequence == 1,
            "unacknowledged first event is resent after the fixed retry interval");
        if (host.PeerSends.Count <= 4) return; // Missing retransmission is a normal negative-control failure.
        EtgMultiplayerPlugin.Instance = client;
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[4].Packet);
        Tick(client);
        Tick(client);
        Tick(client);
        Tick(client);
        Check(Applied(client) == 4 && clientManager.Dungeon.RuntimeDuplicateCalls == 1
            && clientManager.PrimaryPlayer.WarpCalls == 1 && PickupObjectDatabase.Drill.ExpandCalls == 1
            && clientChest.ForceUnlockCalls == 1,
            "late missing creation drains the ordered queue and applies geometry/member/unlock once");
        Check(client.DrillAcknowledgements.Count == 4
            && BitConverter.ToUInt32(client.DrillAcknowledgements[3], 8) == 4,
            "acknowledgements carry the actual cumulative applied sequence");

        // Drop every first ACK: repeated delivery must reproduce the cumulative receipt, not side effects.
        EtgMultiplayerPlugin.Instance = host;
        UnityEngine.Time.unscaledTime = 0.72f;
        Tick(host);
        EtgMultiplayerPlugin.Instance = client;
        for (int i = 8; i < 12 && i < host.PeerSends.Count; i++)
            Invoke(client, "HandleDrillRoomEvent", host.PeerSends[i].Packet);
        Tick(client);
        Check(clientManager.Dungeon.RuntimeDuplicateCalls == 1 && clientManager.PrimaryPlayer.WarpCalls == 1
            && PickupObjectDatabase.Drill.ExpandCalls == 1 && clientChest.ForceUnlockCalls == 1,
            "lost ACK triggers delivery again but not duplicate geometry, member warp or unlock");
        byte[] acknowledged = client.DrillAcknowledgements[client.DrillAcknowledgements.Count - 1];
        Invoke(host, "HandleDrillRoomAcknowledgement", acknowledged, peer);
        int beforeAckedTick = host.PeerSends.Count;
        EtgMultiplayerPlugin.Instance = host;
        UnityEngine.Time.unscaledTime = 1.1f;
        Tick(host);
        Check(peer.drillRoomAcknowledgedCursor == 4 && host.PeerSends.Count == beforeAckedTick,
            "cumulative application ACK retires the delivery window");

        // A missing middle event must hold a later release; real sender retries from the last applied ACK.
        hostChest.IsLocked = false;
        PublishHistory(host, context, DrillRoomOperation.ParticipantShrink, 1, member, 0, 0);
        PublishHistory(host, context, DrillRoomOperation.Shrink, 0, Guid.Empty, 0, 0);
        PublishHistory(host, context, DrillRoomOperation.ParticipantRelease, 1, member, 0, 0);
        int middleStart = host.PeerSends.Count;
        Tick(host);
        EtgMultiplayerPlugin.Instance = client;
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[middleStart].Packet);
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[middleStart + 2].Packet);
        Tick(client);
        Tick(client);
        Check(Applied(client) == 5 && clientManager.PrimaryPlayer.InputOverrides.Contains("shrinkage")
            && !clientManager.PrimaryPlayer.ClearedInputOverrides.Contains("shrinkage"),
            "lost middle geometry blocks the later participant release");
        Invoke(host, "HandleDrillRoomAcknowledgement", client.DrillAcknowledgements[client.DrillAcknowledgements.Count - 1], peer);
        EtgMultiplayerPlugin.Instance = host;
        UnityEngine.Time.unscaledTime = 1.46f;
        int retryStart = host.PeerSends.Count;
        Tick(host);
        Check(DrillRoomWire.Read(host.PeerSends[retryStart].Packet).Sequence == 6,
            "retry starts at cumulative applied ACK plus one, not at the old send cursor");
        EtgMultiplayerPlugin.Instance = client;
        for (int i = retryStart; i < host.PeerSends.Count; i++)
            Invoke(client, "HandleDrillRoomEvent", host.PeerSends[i].Packet);
        Tick(client);
        Tick(client);
        Check(Applied(client) == 7 && PickupObjectDatabase.Drill.ShrinkCalls == 1
            && clientManager.PrimaryPlayer.ClearedInputOverrides.Contains("shrinkage"),
            "missing middle event recovers and releases the member without skipping geometry");

        EtgMultiplayerPlugin.Instance = host;
        for (int slot = 2; slot <= 3; slot++)
        {
            Peer extra = NewReplayPeer(slot, Guid.NewGuid(), new PeerHandle(901 + slot), 1, source);
            host.peers[extra.handle] = extra;
            host.remotePlayers[slot] = extra;
            BeginReplay(host, extra);
        }
        Peer second = host.peers[new PeerHandle(903)];
        Invoke(host, "HandleDrillRoomAcknowledgement", DrillRoomWire.BuildAcknowledgement(7, protocolRevision), peer);
        Invoke(host, "HandleDrillRoomAcknowledgement", DrillRoomWire.BuildAcknowledgement(2, protocolRevision), second);
        Check(peer.drillRoomAcknowledgedCursor == 7 && second.drillRoomAcknowledgedCursor == 2
            && host.peers[new PeerHandle(904)].drillRoomAcknowledgedCursor == 0,
            "host and three remote members keep independent per-peer application watermarks");
        Invoke(host, "HandleDrillRoomAcknowledgement", DrillRoomWire.BuildAcknowledgement(1, protocolRevision), peer);
        Check(peer.drillRoomAcknowledgedCursor == 7, "old ACK does not roll back the application watermark");
        Peer reconnect = NewReplayPeer(1, member, new PeerHandle(990), 1, source);
        host.peers.Remove(handle);
        host.peers[reconnect.handle] = reconnect;
        host.remotePlayers[1] = reconnect;
        BeginReplay(host, reconnect);
        int reconnectStart = host.PeerSends.Count;
        Tick(host);
        EtgMultiplayerPlugin.Instance = client;
        Invoke(client, "HandleDrillRoomEvent", host.PeerSends[reconnectStart].Packet);
        Invoke(host, "HandleDrillRoomAcknowledgement",
            client.DrillAcknowledgements[client.DrillAcknowledgements.Count - 1], reconnect);
        Check(reconnect.drillRoomAcknowledgedCursor == 7 && reconnect.drillRoomReplayCursor == 7
            && clientManager.Dungeon.RuntimeDuplicateCalls == 1 && clientManager.PrimaryPlayer.WarpCalls == 1,
            "reconnected peer acknowledges the client's preserved real application state without redoing old events");
        EtgMultiplayerPlugin.Instance = host;
        Clear(host);
        Check(reconnect.drillRoomAcknowledgedCursor == 0 && second.drillRoomAcknowledgedCursor == 0
            && reconnect.drillRoomRetryAt == 0f && second.drillRoomRetryAt == 0f,
            "floor reset removes old application ACKs and retransmission deadlines");
    }

    private static void HostHistoryReplay()
    {
        Guid hostId = Guid.NewGuid();
        Guid peerId = Guid.NewGuid();
        Guid otherId = Guid.NewGuid();
        EtgMultiplayerPlugin host = NewPlugin(false);
        host.participantId = hostId;
        host.hostFloorCounter = 4;
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 12, 9);
        Chest chest = NewChest(201, new Vector3(104, 84, 0, source), source.hierarchyParent);
        source.RegisterInteractable(chest);
        object context = CreateHostContext(host, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        PublishHistory(host, context, DrillRoomOperation.ParticipantEnter, 1, peerId, 110, 90);
        PublishHistory(host, context, DrillRoomOperation.ParticipantFade, 1, peerId, 0, 0);
        PublishHistory(host, context, DrillRoomOperation.ParticipantShrink, 1, peerId, 0, 0);
        PublishHistory(host, context, DrillRoomOperation.ParticipantCameraHold, 1, peerId, 0, 0);
        PublishHistory(host, context, DrillRoomOperation.ParticipantRelease, 1, peerId, 0, 0);
        Check(History(host).Count == 6 && Sent(host) == 6 && host.PeerSends.Count == 0,
            "host setup records six history entries and sends none before Tick");

        PeerHandle firstHandle = new PeerHandle(101);
        Peer first = NewReplayPeer(1, peerId, firstHandle, 3, source);
        host.peers[firstHandle] = first;
        host.remotePlayers[1] = first;
        Tick(host);
        Check(host.PeerSends.Count == 0 && first.drillRoomReplayCursor == 0
            && first.drillRoomReplayCut == 0 && !first.drillRoomReplayStarted,
            "Tick does not infer a cut for a peer whose loaded floor is not ready");

        first.loadedFloor = host.hostFloorCounter;
        Tick(host);
        Check(host.PeerSends.Count == 0 && !first.drillRoomReplayStarted,
            "loaded floor alone does not begin replay; the ready path must call BeginDrillRoomReplay");
        BeginReplay(host, first);
        Check(first.drillRoomReplayStarted && first.drillRoomReplayCut == 6
            && first.drillRoomReplayCut == Sent(host),
            "BeginDrillRoomReplay fixes the cut at the current host sequence");

        first.recoveryRequired = true;
        Tick(host);
        Check(host.PeerSends.Count == 0, "recovery gate blocks an already-started history cursor");
        first.recoveryRequired = false;
        first.lastRx = EtgMultiplayerPlugin.PeerTimeout;
        Tick(host);
        Check(host.PeerSends.Count == 0, "timeout gate blocks an already-started history cursor");
        first.lastRx = 0f;
        Tick(host);
        Check(host.PeerSends.Count == 4 && first.drillRoomReplayCursor == 4,
            "one Tick sends at most four history packets for one ready peer");

        DrillRoomEvent? firstCreation = SentEventForPeer(host, firstHandle, 0);
        DrillRoomEvent? firstMember = SentEventForPeer(host, firstHandle, 1);
        DrillRoomEvent? firstFade = SentEventForPeer(host, firstHandle, 2);
        DrillRoomEvent? firstShrink = SentEventForPeer(host, firstHandle, 3);
        Check(firstCreation.HasValue && firstCreation.Value.Sequence == 1
            && firstCreation.Value.Operation == DrillRoomOperation.Duplicate
            && firstMember.HasValue && firstMember.Value.Sequence == 2
            && firstMember.Value.Operation == DrillRoomOperation.ChestState
            && firstFade.HasValue && firstFade.Value.Sequence == 3
            && firstFade.Value.Operation == DrillRoomOperation.ChestState
            && firstShrink.HasValue && firstShrink.Value.Sequence == 4
            && firstShrink.Value.Operation == DrillRoomOperation.ChestState,
            "late-join head sends creation then converts pre-cut member ops to chest state");
        DrillRoomEvent? firstMemberOriginal = HistoryAt(host, 1);
        Check(firstMember.HasValue && firstMemberOriginal.HasValue
            && firstMember.Value.ChestId == firstMemberOriginal.Value.ChestId
            && firstMember.Value.ChestX == firstMemberOriginal.Value.ChestX
            && firstMember.Value.ChestY == firstMemberOriginal.Value.ChestY
            && firstMember.Value.ChestZ == firstMemberOriginal.Value.ChestZ
            && firstMember.Value.ChestFlags == firstMemberOriginal.Value.ChestFlags
            && firstMemberOriginal.Value.Operation == DrillRoomOperation.ParticipantEnter,
            "history keeps its original member op and chest fields; only the replay copy becomes chest state");

        Tick(host);
        Check(host.PeerSends.Count == 6 && first.drillRoomReplayCursor == 6,
            "next Tick finishes the historical tail for that peer");
        DrillRoomEvent? firstCamera = SentEventForPeer(host, firstHandle, 4);
        DrillRoomEvent? firstRelease = SentEventForPeer(host, firstHandle, 5);
        Check(firstCamera.HasValue && firstCamera.Value.Operation == DrillRoomOperation.ChestState
            && firstRelease.HasValue && firstRelease.Value.Operation == DrillRoomOperation.ChestState,
            "remaining pre-cut member history is also flattened to chest state");

        List<byte[]> historicalPackets = new List<byte[]>();
        for (int i = 0; i < 6; i++)
        {
            FakePeerSend historical = PeerSendFor(host, firstHandle, i);
            if (historical != null) historicalPackets.Add(historical.Packet);
        }
        PublishHistory(host, context, DrillRoomOperation.ParticipantReturn, 1, peerId, 101, 81);
        Tick(host);
        DrillRoomEvent? liveReturn = SentEventForPeer(host, firstHandle, 6);
        Check(liveReturn.HasValue && liveReturn.Value.Sequence == 7
            && liveReturn.Value.Operation == DrillRoomOperation.ParticipantReturn
            && first.drillRoomReplayCursor == 7,
            "member operation published after the cut keeps its real opcode and sequence");

        BeginReplay(host, first);
        Check(first.drillRoomReplayCut == 6,
            "repeated BeginDrillRoomReplay does not refresh the fixed cut");
        PublishHistory(host, context, DrillRoomOperation.ParticipantFade, 1, peerId, 0, 0);
        Tick(host);
        DrillRoomEvent? liveFade = SentEventForPeer(host, firstHandle, 7);
        Check(liveFade.HasValue && liveFade.Value.Sequence == 8
            && liveFade.Value.Operation == DrillRoomOperation.ParticipantFade
            && first.drillRoomReplayCursor == 8 && first.drillRoomReplayCut == 6,
            "new live member traffic after repeated Begin is not reclassified as history");

        PeerHandle secondHandle = new PeerHandle(202);
        Peer second = NewReplayPeer(2, otherId, secondHandle, host.hostFloorCounter, source);
        host.peers[secondHandle] = second;
        host.remotePlayers[2] = second;
        BeginReplay(host, second);
        Check(second.drillRoomReplayStarted && second.drillRoomReplayCut == 8,
            "a second late join fixes its independent cut at the current history tail");
        PublishHistory(host, context, DrillRoomOperation.ParticipantEnter, 2, otherId, 120, 100);
        QueueSendResults(host, secondHandle, SendResult.WouldBlock);
        Tick(host);
        List<FakePeerSend> secondSends = host.PeerSends
            .Where(send => send.Peer.Equals(secondHandle)).ToList();
        DrillRoomEvent? liveAfterCut = SentEventForPeer(host, firstHandle, 8);
        Check(first.drillRoomReplayCursor == 9
            && liveAfterCut.HasValue && liveAfterCut.Value.Sequence == 9
            && liveAfterCut.Value.Operation == DrillRoomOperation.ParticipantEnter
            && second.drillRoomReplayCursor == 0 && secondSends.Count == 1
            && secondSends[0].Result == SendResult.WouldBlock
            && DrillRoomWire.Read(secondSends[0].Packet).Sequence == 1,
            "WouldBlock keeps that peer's cursor fixed while the other peer sends the live sequence");

        QueueSendResults(host, secondHandle, SendResult.BufferConsumed, SendResult.WouldBlock);
        Tick(host);
        secondSends = host.PeerSends.Where(send => send.Peer.Equals(secondHandle)).ToList();
        Check(second.drillRoomReplayCursor == 1 && secondSends.Count == 3
            && secondSends[1].Result == SendResult.BufferConsumed
            && DrillRoomWire.Read(secondSends[1].Packet).Sequence == 1
            && secondSends[2].Result == SendResult.WouldBlock
            && DrillRoomWire.Read(secondSends[2].Packet).Sequence == 2,
            "BufferConsumed advances exactly once before the next WouldBlock holds the cursor");

        Clear(host);
        Check(History(host).Count == 0 && Sent(host) == 0
            && first.drillRoomReplayCursor == 0 && first.drillRoomReplayCut == 0
            && !first.drillRoomReplayStarted && second.drillRoomReplayCursor == 0
            && second.drillRoomReplayCut == 0 && !second.drillRoomReplayStarted,
            "floor clear resets history, sequence and every peer replay cursor/cut/started flag");

        EtgMultiplayerPlugin fallbackHost = NewPlugin(false);
        fallbackHost.participantId = hostId;
        fallbackHost.hostFloorCounter = 2;
        source = Room(300, 80, 10, 8);
        target = Room(330, 90, 24, 18);
        chest = NewChest(202, new Vector3(304, 84, 0, source), source.hierarchyParent);
        source.RegisterInteractable(chest);
        PaydayDrillItem fallbackItem = new PaydayDrillItem();
        IEnumerator fallbackInner = new StepEnumerator(new Action[] {
            delegate { EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(target); },
            delegate {
                chest.transform.parent = target.hierarchyParent;
                chest.transform.position = new Vector3(334, 94, 0, target);
                source.DeregisterInteractable(chest);
                target.RegisterInteractable(chest);
            },
            delegate {
                chest.transform.parent = source.hierarchyParent;
                chest.transform.position = new Vector3(304, 84, 0, source);
                target.DeregisterInteractable(chest);
                source.RegisterInteractable(chest);
            }
        }, new bool[] { true, true, false });
        IEnumerator fallbackWrapped = fallbackInner;
        EtgMultiplayerPlugin.DrillTransitionPostfix(fallbackItem, source, chest,
            DrillMethod("HandleTransitionToFallbackCombatRoom"), ref fallbackWrapped);
        fallbackWrapped.MoveNext();
        Invoke(fallbackItem, "ExpandRoom", target);
        EtgMultiplayerPlugin.DrillRoomShapePostfix(fallbackItem, target,
            typeof(PaydayDrillItem).GetMethod("ExpandRoom", BindingFlags.Instance | BindingFlags.NonPublic));
        Invoke(fallbackItem, "ShrinkRoom", target);
        EtgMultiplayerPlugin.DrillRoomShapePostfix(fallbackItem, target,
            typeof(PaydayDrillItem).GetMethod("ShrinkRoom", BindingFlags.Instance | BindingFlags.NonPublic));
        fallbackWrapped.MoveNext();
        fallbackWrapped.MoveNext();
        DrillRoomEvent? fallbackCreation = HistoryAt(fallbackHost, 0);
        DrillRoomEvent? fallbackExpand = HistoryAt(fallbackHost, 1);
        DrillRoomEvent? fallbackShrink = HistoryAt(fallbackHost, 2);
        DrillRoomEvent? fallbackReturn = HistoryAt(fallbackHost, 4);
        Check(fallbackCreation.HasValue
            && fallbackCreation.Value.Operation == DrillRoomOperation.Fallback
            && fallbackExpand.HasValue && fallbackExpand.Value.Operation == DrillRoomOperation.Expand
            && fallbackShrink.HasValue && fallbackShrink.Value.Operation == DrillRoomOperation.Shrink
            && fallbackReturn.HasValue && fallbackReturn.Value.Operation == DrillRoomOperation.ChestState
            && (fallbackReturn.Value.ChestFlags & DrillChestFlags.SourceParent) != 0
            && (fallbackReturn.Value.ChestFlags & DrillChestFlags.SourceRegistered) != 0
            && (fallbackReturn.Value.ChestFlags
                & (DrillChestFlags.TargetParent | DrillChestFlags.TargetRegistered
                    | DrillChestFlags.InTarget)) == 0,
            "fallback history keeps real shape ops and the authored chest return to source");

        PeerHandle fallbackHandle = new PeerHandle(303);
        Peer fallbackPeer = NewReplayPeer(1, peerId, fallbackHandle,
            fallbackHost.hostFloorCounter, source);
        fallbackHost.peers[fallbackHandle] = fallbackPeer;
        fallbackHost.remotePlayers[1] = fallbackPeer;
        BeginReplay(fallbackHost, fallbackPeer);
        Tick(fallbackHost);
        Tick(fallbackHost);
        bool fallbackOrder = fallbackHost.PeerSends.Count == 5;
        for (int i = 0; i < 5 && fallbackOrder; i++)
        {
            DrillRoomEvent? sent = SentEvent(fallbackHost, i);
            fallbackOrder = sent.HasValue && sent.Value.Sequence == (uint)(i + 1);
        }
        DrillRoomEvent? sentFallback = SentEvent(fallbackHost, 0);
        DrillRoomEvent? sentExpand = SentEvent(fallbackHost, 1);
        DrillRoomEvent? sentShrink = SentEvent(fallbackHost, 2);
        DrillRoomEvent? sentReturn = SentEvent(fallbackHost, 4);
        fallbackOrder = fallbackOrder
            && sentFallback.HasValue && sentFallback.Value.Operation == DrillRoomOperation.Fallback
            && sentExpand.HasValue && sentExpand.Value.Operation == DrillRoomOperation.Expand
            && sentShrink.HasValue && sentShrink.Value.Operation == DrillRoomOperation.Shrink
            && sentReturn.HasValue && sentReturn.Value.Operation == DrillRoomOperation.ChestState
            && (sentReturn.Value.ChestFlags
                & DrillChestFlags.SourceParent) != 0;
        Check(fallbackOrder,
            "late-join Tick replays fallback, real shapes and chest return in original sequence");
        List<byte[]> fallbackPackets = new List<byte[]>();
        for (int i = 0; i < 5; i++)
        {
            FakePeerSend send = PeerSendAt(fallbackHost, i);
            if (send != null) fallbackPackets.Add(send.Packet);
        }

        EtgMultiplayerPlugin client = NewClient();
        client.mySlot = 1;
        client.participantId = peerId;
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler clientSource = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest clientChest = NewChest(201, new Vector3(104, 84, 0, clientSource),
            clientSource.hierarchyParent);
        for (int i = 0; i < historicalPackets.Count; i++)
            Invoke(client, "HandleDrillRoomEvent", historicalPackets[i]);
        for (int i = 0; i < historicalPackets.Count; i++)
        {
            Tick(client);
            Check(Applied(client) == (uint)(i + 1),
                "client applies captured host history at the next sequence " + (i + 1));
        }
        object clientContext = ClientContext(client, 130, 90);
        Check(dungeon.RuntimeDuplicateCalls == 1 && dungeon.AddRuntimeRoomCalls == 0
            && clientContext != null && ReferenceEquals(Read(clientContext, "Chest"), clientChest),
            "captured history rebuilds the duplicate room and binds the authored chest");
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        Check(clientContext != null
            && local.WarpCalls == 0 && local.WarpFollowersCalls == 0 && local.WarpCompanionsCalls == 0
            && local.InputOverrides.Count == 0 && local.ClearedInputOverrides.Count == 0
            && Pixelator.Instance.FadeCalls == 0
            && !GameManager.Instance.MainCameraController.ManualControl
            && GameManager.Instance.MainCameraController.SetManualControlCalls == 0
            && AkSoundEngine.Events.Count == 0
            && !Convert.ToBoolean(Read(clientContext, "LocalEntered"))
            && !Convert.ToBoolean(Read(clientContext, "LocalShrink"))
            && !Convert.ToBoolean(Read(clientContext, "LocalCameraHeld")),
            "historical member ops rebuild room/chest only: no body, follower, input, fade, camera or audio replay");

        EtgMultiplayerPlugin fallbackClient = NewClient();
        fallbackClient.mySlot = 1;
        fallbackClient.participantId = peerId;
        Dungeon fallbackDungeon = GameManager.Instance.Dungeon;
        RoomHandler fallbackClientSource = AddRoom(fallbackDungeon.data, 300, 80, 10, 8);
        Chest fallbackClientChest = NewChest(202, new Vector3(304, 84, 0, fallbackClientSource),
            fallbackClientSource.hierarchyParent);
        for (int i = 0; i < fallbackPackets.Count; i++)
            Invoke(fallbackClient, "HandleDrillRoomEvent", fallbackPackets[i]);
        for (int i = 0; i < fallbackPackets.Count; i++) Tick(fallbackClient);
        object fallbackClientContext = ClientContext(fallbackClient, 330, 90);
        RoomHandler fallbackClientTarget = ContextTarget(fallbackClient, 330, 90);
        Check(fallbackPackets.Count == 5 && fallbackDungeon.RuntimeDuplicateCalls == 0
            && fallbackDungeon.AddRuntimeRoomCalls == 1 && fallbackClientContext != null
            && ReferenceEquals(Read(fallbackClientContext, "Chest"), fallbackClientChest)
            && PickupObjectDatabase.Drill.ExpandCalls == 1
            && PickupObjectDatabase.Drill.ShrinkCalls == 1
            && Convert.ToBoolean(Read(fallbackClientContext, "Completed")),
            "client replays generated fallback history through AddRuntimeRoom and both shape operations");
        Check(fallbackClientChest.transform.parent == fallbackClientSource.hierarchyParent
            && fallbackClientSource.IsRegistered(fallbackClientChest)
            && fallbackClientTarget != null && !fallbackClientTarget.IsRegistered(fallbackClientChest),
            "client fallback history returns the authored chest to its source registration");
    }

    private static void HostPersonalRestore()
    {
        Guid hostId = Guid.NewGuid();
        Guid peerId = Guid.NewGuid();
        EtgMultiplayerPlugin host = NewPlugin(false);
        host.participantId = hostId;
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 12, 9);
        PlayerController primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = null;
        Chest chest = NewChest(250, new Vector3(104, 84, 0, source), source.hierarchyParent);
        source.RegisterInteractable(chest);
        Peer peer = new Peer {
            assignedSlot = 1, participantId = peerId, hasPos = true,
            netPos = new Vector3(102, 82, 0, source), Room = source
        };
        host.remotePlayers[1] = peer;
        object context = CreateHostContext(host, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(host, context);
        IDictionary participants = (IDictionary)Read(context, "Participants");
        object member = participants.Contains(1) ? participants[1] : null;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        Check(member != null && participants.Count == 1
            && ((DrillParticipantState)Read(member, "State")
                & (DrillParticipantState.InTarget | DrillParticipantState.Entered))
                == (DrillParticipantState.InTarget | DrillParticipantState.Entered)
            && (Vector2)Read(member, "Position") == new Vector2(132, 92),
            "host enter records the target position and entered state for the real member");

        peer.netPos = new Vector3(135.25f, 95.5f, 0, target);
        Invoke(host, "CaptureDrillParticipantPosition", peer);
        Check(member != null && (Vector2)Read(member, "Position") == new Vector2(135.25f, 95.5f),
            "discard Capture takes the peer's current target pose instead of its source spawn");
        peer.netPos = new Vector3(101.5f, 81.5f, 0, source);
        int historyBeforeBegin = History(host).Count;
        uint cutBeforeBegin = Sent(host);
        BeginReplay(host, peer);
        DrillRoomEvent? restore = FindHistory(host, historyBeforeBegin,
            DrillRoomOperation.ParticipantRestore, 1);
        Check(peer.drillRoomReplayStarted && peer.drillRoomReplayCut == cutBeforeBegin
            && History(host).Count == historyBeforeBegin + 1
            && restore.HasValue && restore.Value.Sequence > cutBeforeBegin
            && restore.Value.Participant == peerId
            && (restore.Value.ParticipantState & DrillParticipantState.Entered) != 0
            && (restore.Value.ParticipantState & DrillParticipantState.InTarget) != 0
            && restore.Value.PlayerX == 135.25f && restore.Value.PlayerY == 95.5f,
            "Begin restores the captured target pose with entered/in-target state after a fresh source pose");
        int historyAfterBegin = History(host).Count;
        uint sentAfterBegin = Sent(host);
        BeginReplay(host, peer);
        Check(History(host).Count == historyAfterBegin && Sent(host) == sentAfterBegin,
            "repeated Begin does not append a second restore record");

        uint restoreSequence = restore.HasValue ? restore.Value.Sequence : 0u;
        PeerHandle lateHandle = new PeerHandle(701);
        Peer late = NewReplayPeer(2, Guid.NewGuid(), lateHandle, host.hostFloorCounter, source);
        host.peers[lateHandle] = late;
        BeginReplay(host, late);
        Tick(host);
        DrillRoomEvent? lateRestore = null;
        for (int i = 0; i < host.PeerSends.Count; i++)
        {
            FakePeerSend send = PeerSendFor(host, lateHandle, i);
            if (send == null) break;
            DrillRoomEvent sent = DrillRoomWire.Read(send.Packet);
            if (sent.Sequence != restoreSequence) continue;
            lateRestore = sent;
            break;
        }
        Check(restoreSequence != 0 && lateRestore.HasValue
            && lateRestore.Value.Operation == DrillRoomOperation.ChestState
            && lateRestore.Value.ParticipantState == DrillParticipantState.None,
            "a restore before a later peer cut is sanitized to chest state with no participant state");

        EtgMultiplayerPlugin returning = NewPlugin(false);
        returning.participantId = hostId;
        source = Room(200, 80, 10, 8);
        target = Room(230, 90, 12, 9);
        primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = null;
        chest = NewChest(251, new Vector3(204, 84, 0, source), source.hierarchyParent);
        source.RegisterInteractable(chest);
        peer = new Peer {
            assignedSlot = 1, participantId = peerId, hasPos = true,
            netPos = new Vector3(202, 82, 0, source), Room = source
        };
        returning.remotePlayers[1] = peer;
        context = CreateHostContext(returning, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(returning, context);
        participants = (IDictionary)Read(context, "Participants");
        member = participants.Contains(1) ? participants[1] : null;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        peer.netPos = new Vector3(235, 95, 0, target);
        Invoke(returning, "CaptureDrillParticipantPosition", peer);
        returning.DisconnectedSlots.Add(1);
        int historyBeforeReturn = History(returning).Count;
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        Check(member != null
            && (DrillParticipantState)Read(member, "State") == DrillParticipantState.Entered
            && Convert.ToBoolean(Read(member, "ReturnPending"))
            && (Vector2)Read(member, "Position") == new Vector2(202, 82)
            && !FindHistory(returning, historyBeforeReturn,
                DrillRoomOperation.ParticipantReturn, 1).HasValue,
            "offline return updates OriginalPosition/pending without a live return event");
        peer.netPos = new Vector3(201.25f, 80.25f, 0, source);
        historyBeforeBegin = History(returning).Count;
        BeginReplay(returning, peer);
        restore = FindHistory(returning, historyBeforeBegin,
            DrillRoomOperation.ParticipantRestore, 1);
        Check(member != null && restore.HasValue
            && (restore.Value.ParticipantState & DrillParticipantState.Entered) != 0
            && (restore.Value.ParticipantState & DrillParticipantState.InTarget) == 0
            && restore.Value.PlayerX == 202 && restore.Value.PlayerY == 82
            && Convert.ToBoolean(Read(member, "ReturnPending")),
            "Begin keeps the pending offline return and its original position, not the fresh source pose");

        EtgMultiplayerPlugin departed = NewPlugin(false);
        departed.participantId = hostId;
        source = Room(300, 80, 10, 8);
        target = Room(330, 90, 12, 9);
        primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = null;
        chest = NewChest(252, new Vector3(304, 84, 0, source), source.hierarchyParent);
        source.RegisterInteractable(chest);
        peer = new Peer {
            assignedSlot = 1, participantId = peerId, hasPos = true,
            netPos = new Vector3(302, 82, 0, source), Room = source
        };
        departed.remotePlayers[1] = peer;
        context = CreateHostContext(departed, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(departed, context);
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, Vector2.zero, false, true);
        int historyBeforeNoRestore = History(departed).Count;
        BeginReplay(departed, peer);
        Peer stranger = new Peer {
            assignedSlot = 2, participantId = Guid.NewGuid(), hasPos = true,
            netPos = new Vector3(305, 85, 0, source), Room = source
        };
        BeginReplay(departed, stranger);
        Check(History(departed).Count == historyBeforeNoRestore
            && !FindHistory(departed, 0, DrillRoomOperation.ParticipantRestore, 1).HasValue
            && !FindHistory(departed, 0, DrillRoomOperation.ParticipantRestore, 2).HasValue,
            "a normally departed member and a nonparticipant slot produce no restore");
    }

    private static void ClientPersonalRestore()
    {
        Guid localId = Guid.NewGuid();
        Guid otherId = Guid.NewGuid();
        EtgMultiplayerPlugin client = NewClient();
        client.mySlot = 2;
        client.participantId = localId;
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        NewChest(260, new Vector3(103, 83, 0, source), source.hierarchyParent);
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        local.Health = 5;
        local.MaxHealth = 6;
        Send(client, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            260, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(client);

        DrillRoomEvent restore = ParticipantEvent(DrillRoomOperation.ParticipantRestore, 2,
            100, 80, 130, 90, 260, 2, localId, 166, 167);
        restore.ParticipantState = DrillParticipantState.InTarget | DrillParticipantState.Shrink
            | DrillParticipantState.CameraHeld | DrillParticipantState.Entered;
        restore.ChestFlags = DrillChestFlags.TargetParent | DrillChestFlags.TargetRegistered
            | DrillChestFlags.Locked | DrillChestFlags.InTarget;
        Send(client, restore);
        Tick(client);
        object context = ClientContext(client, 130, 90);
        Check(context != null && local.WarpCalls == 1
            && local.WarpPositions[0] == new Vector2(166, 167)
            && local.WarpFollowersCalls == 1 && local.WarpCompanionsCalls == 1
            && Convert.ToBoolean(Read(context, "LocalParticipating"))
            && Convert.ToBoolean(Read(context, "LocalEntered"))
            && Convert.ToBoolean(Read(context, "LocalShrink"))
            && Convert.ToBoolean(Read(context, "LocalCameraHeld"))
            && local.InputOverrides.Count == 1 && local.InputOverrides[0] == "shrinkage"
            && GameManager.Instance.MainCameraController.ManualControl
            && GameManager.Instance.MainCameraController.OverridePosition == (Vector3)local.CenterPosition
            && Pixelator.Instance.FadeCalls == 0
            && !AkSoundEngine.Events.Contains("Play_OBJ_paydaydrill_start_01")
            && !AkSoundEngine.Events.Contains("Play_OBJ_paydaydrill_end_01"),
            "client restore applies body/followers/input/camera without replaying start, end or fade");
        Check(context != null && local.Health == 5 && local.MaxHealth == 6,
            "client restore does not touch health");

        restore.Sequence = 3;
        restore.ParticipantState = DrillParticipantState.InTarget | DrillParticipantState.Entered;
        restore.PlayerX = 167;
        restore.PlayerY = 168;
        Send(client, restore);
        Tick(client);
        Check(context != null && local.WarpCalls == 2
            && local.WarpPositions[1] == new Vector2(167, 168)
            && !Convert.ToBoolean(Read(context, "LocalShrink"))
            && !Convert.ToBoolean(Read(context, "LocalCameraHeld"))
            && local.ClearedInputOverrides.Count == 1
            && local.ClearedInputOverrides[0] == "shrinkage"
            && !GameManager.Instance.MainCameraController.ManualControl
            && GameManager.Instance.MainCameraController.SetManualControlCalls == 2
            && !GameManager.Instance.MainCameraController.LastLerp,
            "restore clears stale shrink input and camera hold from the same client context");

        int warps = local.WarpCalls;
        restore.Sequence = 4;
        restore.Slot = 1;
        restore.ParticipantState = DrillParticipantState.InTarget | DrillParticipantState.Shrink
            | DrillParticipantState.CameraHeld | DrillParticipantState.Entered;
        restore.PlayerX = 170;
        restore.PlayerY = 170;
        Send(client, restore);
        Tick(client);
        restore.Sequence = 5;
        restore.Slot = 2;
        restore.Participant = otherId;
        restore.PlayerX = 171;
        restore.PlayerY = 171;
        Send(client, restore);
        Tick(client);
        Check(local.WarpCalls == warps && local.InputOverrides.Count == 1
            && local.ClearedInputOverrides.Count == 1
            && GameManager.Instance.MainCameraController.SetManualControlCalls == 2
            && context != null && !Convert.ToBoolean(Read(context, "LocalShrink"))
            && !Convert.ToBoolean(Read(context, "LocalCameraHeld")),
            "restore on the wrong slot or participant identity changes nothing");

        client.localDowned = true;
        local.Health = 1;
        restore.Sequence = 6;
        restore.Participant = localId;
        restore.ParticipantState = DrillParticipantState.InTarget | DrillParticipantState.Entered;
        restore.PlayerX = 172;
        restore.PlayerY = 173;
        Send(client, restore);
        Tick(client);
        Check(local.WarpCalls == warps + 1
            && local.WarpPositions[local.WarpPositions.Count - 1] == new Vector2(172, 173)
            && client.localDowned && local.Health == 1 && local.MaxHealth == 6,
            "a downed local body can be restored without reviving it or adding health");
    }

    private static void ParticipantDistance()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        plugin.participantId = Guid.NewGuid();
        Guid peerId = Guid.NewGuid();
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 12, 9);
        PlayerController primary = GameManager.Instance.PrimaryPlayer;
        primary.CurrentRoom = source;
        primary.CenterPosition = new Vector2(101, 81);
        Chest chest = NewChest(140, new Vector3(103, 83, 0, source), source.hierarchyParent);
        chest.specRigidbody.UnitCenter = new Vector2(100, 80);
        Peer peer = new Peer {
            assignedSlot = 1, participantId = peerId, hasPos = true,
            netPos = new Vector2(103, 84), Room = source
        };
        plugin.remotePlayers[1] = peer;
        object context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(plugin, context);

        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero) - 5f) < 0.001f,
            "participant distance takes the maximum live slot distance from the chest");
        peer.netPos = new Vector2(106, 88);
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero) - 10f) < 0.001f
            && plugin.TryCoopPositionCalls.Contains(1),
            "distance reads the peer's live TryCoopPosition, not the original captured position");

        plugin.DownedSlots.Add(1);
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero)
                - (float)Math.Sqrt(2f)) < 0.001f,
            "distance drops a downed captured peer");
        plugin.DownedSlots.Clear();
        plugin.DisconnectedSlots.Add(1);
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero)
                - (float)Math.Sqrt(2f)) < 0.001f,
            "distance drops a disconnected captured peer");
        plugin.DisconnectedSlots.Clear();
        plugin.SlotIdentities[1] = Guid.NewGuid();
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero)
                - (float)Math.Sqrt(2f)) < 0.001f,
            "distance drops a slot whose current identity no longer matches the captured participant");
        plugin.SlotIdentities.Remove(1);
        plugin.PositionUnavailableSlots.Add(1);
        Check(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero) == float.MaxValue,
            "missing live peer position fails the original three-unit gate with float.MaxValue");
        plugin.PositionUnavailableSlots.Clear();

        Field(context.GetType(), "ParticipantsInTarget").SetValue(context, true);
        peer.Room = source;
        peer.netPos = new Vector2(200, 200);
        IDictionary participants = (IDictionary)Read(context, "Participants");
        object participant1 = participants[1];
        FieldInfo stateField = Field(participant1.GetType(), "State");
        stateField.SetValue(participant1, DrillParticipantState.Entered);
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero)
                - (float)Math.Sqrt(2f)) < 0.001f,
            "in-target gate skips a captured peer that never entered the target room");

        stateField.SetValue(participant1, DrillParticipantState.Entered | DrillParticipantState.InTarget);
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero)
                - (float)Math.Sqrt(2f)) < 0.001f,
            "in-target gate skips a remote peer whose live room is not the target room");

        peer.Room = target;
        peer.netPos = new Vector2(106, 88);
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(Vector2.zero, Vector2.zero) - 10f) < 0.001f,
            "in-target gate still requires a remote peer inside the target room to gather");
    }

    private static void ClientParticipantTargeting()
    {
        Guid localId = Guid.NewGuid();
        Guid otherId = Guid.NewGuid();
        EtgMultiplayerPlugin plugin = NewClient();
        plugin.mySlot = 2;
        plugin.participantId = localId;
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest chest = NewChest(150, new Vector3(103, 83, 0, source), source.hierarchyParent);
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        local.CenterPosition = new Vector2(101, 81);

        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            150, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantEnter, 2,
            100, 80, 130, 90, 150, 2, localId, 166, 167));
        Tick(plugin);
        object context = ClientContext(plugin, 130, 90);
        Check(local.WarpCalls == 1 && local.WarpPositions[0] == new Vector2(166, 167)
            && context != null && Convert.ToBoolean(Read(context, "LocalEntered"))
            && Pixelator.Instance.FadeCalls == 0,
            "client applies F8 enter only to its matching slot/identity and warps the real PrimaryPlayer");
        Check(AkSoundEngine.Events.Count == 2 && AkSoundEngine.Events[0] == "Play_OBJ_paydaydrill_start_01"
            && AkSoundEngine.Events[1] == "Play_OBJ_paydaydrill_loop_01",
            "matching client participant starts the authored drill start and loop events once");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantEnter, 3,
            100, 80, 130, 90, 150, 1, localId, 170, 171));
        Tick(plugin);
        Check(local.WarpCalls == 1 && Pixelator.Instance.FadeCalls == 0,
            "same identity on another slot does not steer this client's body or screen");
        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantEnter, 4,
            100, 80, 130, 90, 150, 2, otherId, 172, 173));
        Tick(plugin);
        Check(local.WarpCalls == 1 && Pixelator.Instance.FadeCalls == 0,
            "same slot with another participant identity does not steer this client's body or screen");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantFollowers, 5,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(local.WarpFollowersCalls == 1 && local.WarpCompanionsCalls == 1,
            "matching client followers event invokes both real follower wrapper fallbacks");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantShrink, 6,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(context != null && Convert.ToBoolean(Read(context, "LocalShrink"))
            && local.InputOverrides.Count == 1 && local.InputOverrides[0] == "shrinkage",
            "matching shrink keeps only the authored input half");
        Check(!GameManager.Instance.MainCameraController.ManualControl,
            "ParticipantShrink does not borrow camera state from the separate hold operation");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantRelease, 7,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(context != null && !Convert.ToBoolean(Read(context, "LocalShrink"))
            && local.ClearedInputOverrides.Count == 1
            && local.ClearedInputOverrides[0] == "shrinkage",
            "matching release clears only the authored shrink input");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantCameraHold, 8,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(context != null && Convert.ToBoolean(Read(context, "LocalCameraHeld"))
            && GameManager.Instance.MainCameraController.ManualControl
            && GameManager.Instance.MainCameraController.OverridePosition == (Vector3)local.CenterPosition,
            "matching camera-hold enables manual camera at this local player's current center");
        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantCameraRelease, 9,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(context != null && !Convert.ToBoolean(Read(context, "LocalCameraHeld"))
            && !GameManager.Instance.MainCameraController.ManualControl,
            "matching camera-release clears only the held camera state");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantFade, 10,
            100, 80, 130, 90, 150, 1, localId, 0, 0));
        Tick(plugin);
        Check(Pixelator.Instance.FadeCalls == 0,
            "camera/fade/screen operations still require the exact local slot identity");
        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantFade, 11,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(Pixelator.Instance.FadeCalls == 1,
            "matching fade operation applies the authored screen fade without a packet-arrival claim");

        plugin.localDowned = true;
        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantReturn, 12,
            100, 80, 130, 90, 150, 2, localId, 101, 81));
        Tick(plugin);
        Check(local.WarpCalls == 2 && local.WarpPositions[1] == new Vector2(101, 81)
            && plugin.localDowned
            && AkSoundEngine.Events.Contains("Play_OBJ_paydaydrill_end_01"),
            "return warps an already-entered body to its original F8 position without reviving it");
        plugin.localDowned = false;

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantShrink, 13,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantCameraHold, 14,
            100, 80, 130, 90, 150, 2, localId, 0, 0));
        Tick(plugin);
        Check(GameManager.Instance.MainCameraController.ManualControl
            && local.InputOverrides.Count == 2 && local.ClearedInputOverrides.Count == 1,
            "second shrink is active before a floor clear");
        Clear(plugin);
        Check(!GameManager.Instance.MainCameraController.ManualControl
            && local.ClearedInputOverrides.Count == 2
            && local.ClearedInputOverrides[1] == "shrinkage",
            "floor clear releases LocalShrink and LocalCameraHeld through separate paths");
        Check(PickupObjectDatabase.Drill.DoEffectCalls == 0
            && PickupObjectDatabase.Drill.EnemyWaveCalls == 0,
            "client participant/floor-clear paths never run native DoEffect or combat waves");
    }

    private static void ClientCanBeUsedCompletion()
    {
        Guid localId = Guid.NewGuid();
        EtgMultiplayerPlugin plugin = NewClient();
        plugin.mySlot = 2;
        plugin.participantId = localId;
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        Chest chest = NewChest(181, new Vector3(103, 83, 0, source), source.hierarchyParent);
        PlayerController local = GameManager.Instance.PrimaryPlayer;
        local.CurrentRoom = source;
        source.NearestInteractable = chest;

        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            181, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        bool canUse = true;
        EtgMultiplayerPlugin.DrillCanBeUsedPostfix(local, ref canUse);
        Check(!canUse, "client initial creation without a return keeps the same source busy");

        Send(plugin, ParticipantEvent(DrillRoomOperation.ParticipantEnter, 2,
            100, 80, 130, 90, 181, 2, localId, 133, 93));
        Tick(plugin);
        Send(plugin, Event(DrillRoomOperation.ChestState, 3, 100, 80, 130, 90, 10, 8,
            181, 133, 93, 0, DrillChestFlags.TargetParent | DrillChestFlags.TargetRegistered
                | DrillChestFlags.InTarget));
        Tick(plugin);
        canUse = true;
        EtgMultiplayerPlugin.DrillCanBeUsedPostfix(local, ref canUse);
        Check(!canUse, "client real enter without a return still refuses the same source");

        Send(plugin, Event(DrillRoomOperation.ChestState, 4, 100, 80, 130, 90, 10, 8,
            181, 103, 83, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        canUse = true;
        EtgMultiplayerPlugin.DrillCanBeUsedPostfix(local, ref canUse);
        object completedContext = ClientContext(plugin, 130, 90);
        Check(canUse && completedContext != null
            && Convert.ToBoolean(Read(completedContext, "Completed")),
            "client returned source chest marks the drill completed and releases the normal chest");
    }

    private static void ParticipantWrappers()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        GameManager manager = GameManager.Instance;
        PlayerController primary = manager.PrimaryPlayer;
        PlayerController second = new PlayerController();
        manager.AllPlayers = new PlayerController[] { second, primary };
        manager.BestActivePlayer = second;
        manager.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
        Check(ReferenceEquals(EtgMultiplayerPlugin.DrillRepresentativePlayer(manager), second)
            && ReferenceEquals(EtgMultiplayerPlugin.DrillRepresentativePlayers(manager), manager.AllPlayers)
            && EtgMultiplayerPlugin.DrillTransitionGameType(manager) == GameManager.GameType.COOP_2_PLAYER,
            "representative wrappers keep native player/game-type fallback with no active transition");

        EtgMultiplayerPlugin.DrillWarpParticipants(primary, new Vector2(7, 8), true, false);
        EtgMultiplayerPlugin.DrillWarpFollowers(primary, true);
        EtgMultiplayerPlugin.DrillWarpCompanions(primary, true);
        EtgMultiplayerPlugin.DrillSetInputOverride(primary, "shrinkage");
        EtgMultiplayerPlugin.DrillClearInputOverride(primary, "shrinkage");
        EtgMultiplayerPlugin.DrillFadeToColor(Pixelator.Instance, 0.25f, Color.white, true, 0.125f);
        EtgMultiplayerPlugin.DrillSetManualControl(manager.MainCameraController, true, false);
        EtgMultiplayerPlugin.DrillSetCameraPosition(manager.MainCameraController, new Vector3(4, 5, 6));
        uint audio = EtgMultiplayerPlugin.DrillPostAudio("fallback_audio", manager.gameObject);
        Check(primary.WarpCalls == 1 && primary.LastWarpPoof && !primary.LastWarpFollowers
            && primary.WarpFollowersCalls == 1 && primary.WarpCompanionsCalls == 1,
            "warp/follower/companion wrappers fall back to the real player calls with no context");
        Check(primary.InputOverrides.Count == 1 && primary.ClearedInputOverrides.Count == 1
            && Pixelator.Instance.FadeCalls == 1 && manager.MainCameraController.ManualControl
            && manager.MainCameraController.OverridePosition == new Vector3(4, 5, 6)
            && audio == 1u && AkSoundEngine.Events.Contains("fallback_audio"),
            "input/screen/camera/audio wrappers all preserve native fallback calls");
        Check(Math.Abs(EtgMultiplayerPlugin.DrillParticipantsDistance(
                new Vector2(1, 2), new Vector2(4, 6)) - 5f) < 0.001f,
            "distance wrapper falls back to the original Vector2.Distance with no context");

        plugin = NewPlugin(false);
        manager = GameManager.Instance;
        primary = manager.PrimaryPlayer;
        manager.AllPlayers = new PlayerController[] { primary, new PlayerController() };
        manager.BestActivePlayer = manager.AllPlayers[1];
        RoomHandler source = Room(10, 10, 5, 5);
        RoomHandler target = Room(30, 30, 5, 5);
        primary.CurrentRoom = null;
        Chest chest = NewChest(160, new Vector3(12, 12, 0, source), null);
        object context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(plugin, context);
        int historyBeforeWrappers = History(plugin).Count;
        primary.WarpCalls = 0;
        primary.WarpFollowersCalls = 0;
        primary.WarpCompanionsCalls = 0;
        primary.InputOverrides.Clear();
        primary.ClearedInputOverrides.Clear();
        Pixelator.Instance = new Pixelator();
        Check(ReferenceEquals(EtgMultiplayerPlugin.DrillRepresentativePlayer(manager), primary)
            && EtgMultiplayerPlugin.DrillRepresentativePlayers(manager).Length == 1
            && ReferenceEquals(EtgMultiplayerPlugin.DrillRepresentativePlayers(manager)[0], primary)
            && EtgMultiplayerPlugin.DrillTransitionGameType(manager) == GameManager.GameType.SINGLE_PLAYER,
            "active participant transition narrows the native single-player representative calls");
        EtgMultiplayerPlugin.DrillWarpParticipants(primary, new Vector2(7, 8), true, false);
        EtgMultiplayerPlugin.DrillWarpFollowers(primary, true);
        EtgMultiplayerPlugin.DrillWarpCompanions(primary, true);
        EtgMultiplayerPlugin.DrillSetInputOverride(primary, "shrinkage");
        EtgMultiplayerPlugin.DrillClearInputOverride(primary, "shrinkage");
        EtgMultiplayerPlugin.DrillFadeToColor(Pixelator.Instance, 0.25f, Color.white, true, 0.125f);
        EtgMultiplayerPlugin.DrillSetManualControl(manager.MainCameraController, true, false);
        EtgMultiplayerPlugin.DrillSetCameraPosition(manager.MainCameraController, new Vector3(9, 9, 9));
        uint suppressedAudio = EtgMultiplayerPlugin.DrillPostAudio("suppressed_audio", manager.gameObject);
        Check(primary.WarpCalls == 0 && primary.WarpFollowersCalls == 0 && primary.WarpCompanionsCalls == 0
            && primary.InputOverrides.Count == 0 && primary.ClearedInputOverrides.Count == 0
            && Pixelator.Instance.FadeCalls == 0 && !manager.MainCameraController.ManualControl
            && manager.MainCameraController.OverridePosition == default(Vector3)
            && suppressedAudio == 0u && History(plugin).Count == historyBeforeWrappers,
            "nonparticipant active scope suppresses body/follower/input/screen/camera/audio wrappers");
    }

    private static void OwnedRequestedDrill()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        RoomHandler source = Room(100, 80, 10, 8);
        source.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.REWARD;
        Chest chest = NewChest(170, new Vector3(104, 84, 0, source), source.hierarchyParent);
        RoomHandler differentParent = Room(200, 200, 3, 3);
        differentParent.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.NORMAL;
        chest.AbsoluteParentRoom = differentParent;
        PaydayDrillItem template = new PaydayDrillItem();
        template.name = "requested-drill";
        template.renderers.Add(new Renderer());
        template.specRigidbody.enabled = true;
        Invoke(plugin, "StartRequestedDrill", template, chest);
        PaydayDrillItem clone = UnityEngine.Object.LastInstantiated as PaydayDrillItem;
        Check(clone != null && !ReferenceEquals(clone, template) && UnityEngine.Object.InstantiateCalls == 1,
            "requested drill clones the real template exactly once");
        Check(!clone.enabled && !clone.specRigidbody.enabled && clone.renderers.Count == 1
            && !clone.renderers[0].enabled && clone.gameObject.SetActiveCalls == 1 && clone.gameObject.active,
            "owned clone starts update/spec/renderer disabled, then activates its scene object");
        Check(chest.ForceKillFuseCalls == 1 && chest.PreventFuse
            && Convert.ToBoolean(Read(clone, "m_inEffect"))
            && GameManager.Instance.Dungeon.StartCoroutineCalls == 1,
            "requested clone kills the source fuse, enters effect state and starts the nested coroutine");
        Check(ReferenceEquals(Read(plugin, "pendingRemoteDrillItem"), null)
            && ReferenceEquals(Read(plugin, "pendingDrillRequestChest"), null)
            && GameManager.Instance.Dungeon.Coroutines.Count == 1
            && GameManager.Instance.Dungeon.Coroutines[0].GetType().Name.Contains("HandleSeamlessTransitionToCombatRoom"),
            "transform position absolute room selects seamless even when the parent helper returns NORMAL");

        RoomHandler fallbackPosition = Room(300, 300, 4, 4);
        fallbackPosition.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.NORMAL;
        RoomHandler rewardParent = Room(320, 320, 4, 4);
        rewardParent.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.REWARD;
        Chest fallbackChest = NewChest(173, new Vector3(302, 302, 0, fallbackPosition), null);
        fallbackChest.AbsoluteParentRoom = rewardParent;
        Invoke(plugin, "StartRequestedDrill", template, fallbackChest);
        Check(GameManager.Instance.Dungeon.Coroutines.Count == 2
            && GameManager.Instance.Dungeon.Coroutines[1].GetType().Name.Contains("HandleTransitionToFallbackCombatRoom"),
            "transform position absolute room selects fallback even when the parent helper returns REWARD");

        plugin = NewPlugin(false);
        source = Room(20, 20, 5, 5);
        chest = NewChest(171, new Vector3(22, 22, 0, source), null);
        PaydayDrillItem first = new PaydayDrillItem();
        Field(plugin.GetType(), "pendingRemoteDrillItem").SetValue(plugin, first);
        IEnumerator inner = new StepEnumerator(new Action[] { null, null, null }, new bool[] { true, true, false });
        IEnumerator wrapped = inner;
        EtgMultiplayerPlugin.DrillTransitionPostfix(first, source, chest,
            DrillMethod("HandleSeamlessTransitionToCombatRoom"), ref wrapped);
        Field(plugin.GetType(), "pendingRemoteDrillItem").SetValue(plugin, null);
        wrapped.MoveNext();
        wrapped.MoveNext();
        Check(UnityEngine.Object.DestroyCalls == 0,
            "owned clone is not destroyed before the native iterator ends");
        wrapped.MoveNext();
        Check(UnityEngine.Object.DestroyCalls == 1 && first.gameObject.Destroyed,
            "owned clone final false disposes once through the real transition iterator");
        ((IDisposable)wrapped).Dispose();
        Check(UnityEngine.Object.DestroyCalls == 1,
            "owned clone Dispose is idempotent after final false");

        PaydayDrillItem second = new PaydayDrillItem();
        Field(plugin.GetType(), "pendingRemoteDrillItem").SetValue(plugin, second);
        wrapped = new StepEnumerator(new Action[] { null }, new bool[] { true });
        EtgMultiplayerPlugin.DrillTransitionPostfix(second, source, chest,
            DrillMethod("HandleSeamlessTransitionToCombatRoom"), ref wrapped);
        Field(plugin.GetType(), "pendingRemoteDrillItem").SetValue(plugin, null);
        ((IDisposable)wrapped).Dispose();
        Check(UnityEngine.Object.DestroyCalls == 2 && second.gameObject.Destroyed,
            "explicit owned clone Dispose releases the item before final false");

        PaydayDrillItem third = new PaydayDrillItem();
        Field(plugin.GetType(), "pendingRemoteDrillItem").SetValue(plugin, third);
        wrapped = new StepEnumerator(new Action[] { null }, new bool[] { true });
        EtgMultiplayerPlugin.DrillTransitionPostfix(third, source, chest,
            DrillMethod("HandleTransitionToFallbackCombatRoom"), ref wrapped);
        Field(plugin.GetType(), "pendingRemoteDrillItem").SetValue(plugin, null);
        int stops = GameManager.Instance.Dungeon.StopCoroutineCalls;
        Clear(plugin);
        Check(UnityEngine.Object.DestroyCalls == 3 && third.gameObject.Destroyed
            && GameManager.Instance.Dungeon.StopCoroutineCalls == stops + 1
            && ((IDictionary)Read(plugin, "drillHostRooms")).Count == 0,
            "floor clear stops and disposes owned clones using the captured dungeon");

        plugin = NewPlugin(false);
        source = Room(40, 40, 5, 5);
        chest = NewChest(172, new Vector3(42, 42, 0, source), null);
        bool normalRan = false;
        IEnumerator normal = new StepEnumerator(new Action[] {
            delegate {
                normalRan = true;
                Check(Read(plugin, "activeDrillTransition") == null,
                    "detached normal host iterator no longer enters the drill scope");
            }
        }, new bool[] { false });
        IEnumerator normalWrapped = normal;
        EtgMultiplayerPlugin.DrillTransitionPostfix(new PaydayDrillItem(), source, chest,
            DrillMethod("HandleSeamlessTransitionToCombatRoom"), ref normalWrapped);
        int normalStops = GameManager.Instance.Dungeon.StopCoroutineCalls;
        Clear(plugin);
        Check(!normalRan && UnityEngine.Object.DestroyCalls == 0
            && GameManager.Instance.Dungeon.StopCoroutineCalls == normalStops,
            "floor clear detaches a normal host iterator without stopping or destroying its item");
        normalWrapped.MoveNext();
        Check(normalRan, "a detached normal host iterator returns to its original native continuation");
    }

    private static void ParticipantCoroutineScope()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        RoomHandler source = Room(20, 20, 5, 5);
        RoomHandler target = Room(30, 30, 5, 5);
        Chest chest = NewChest(180, new Vector3(22, 22, 0, source), null);
        object context = CreateHostContext(plugin, new PaydayDrillItem(), source, chest, target,
            "HandleSeamlessTransitionToCombatRoom");
        ActivateContext(plugin, context);
        IEnumerator child = new StepEnumerator(new Action[] { null }, new bool[] { false });
        Coroutine coroutine = EtgMultiplayerPlugin.DrillStartCoroutine(
            GameManager.Instance.Dungeon, child);
        Check(coroutine != null && coroutine.Routine != null
            && !Convert.ToBoolean(Field(coroutine.Routine.GetType(), "root").GetValue(coroutine.Routine))
            && ((IList)Read(context, "ChildCoroutines")).Count == 1,
            "scoped StartCoroutine starts a non-root iterator and records its child owner");

        bool scopeSeen = false;
        IEnumerator yielded = new StepEnumerator(new Action[] {
            delegate { scopeSeen = Read(plugin, "activeDrillTransition") != null; }
        }, new bool[] { false });
        IEnumerator inner = new StepEnumerator(new Action[] { null }, new bool[] { true }, yielded);
        IEnumerator wrapped = inner;
        EtgMultiplayerPlugin.DrillTransitionPostfix(new PaydayDrillItem(), source, chest,
            DrillMethod("HandleSeamlessTransitionToCombatRoom"), ref wrapped);
        wrapped.MoveNext();
        IEnumerator current = wrapped.Current as IEnumerator;
        Check(current != null && !ReferenceEquals(current, yielded),
            "yielded IEnumerator Current is wrapped instead of escaping the drill scope");
        current.MoveNext();
        Check(scopeSeen, "the wrapped yielded enumerator observes the active drill transition scope");
    }

    private static void ClientCleanup()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        RoomHandler source = AddRoom(dungeon.data, 100, 80, 10, 8);
        NewChest(98, new Vector3(101, 81, 0, source), source.hierarchyParent);
        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8,
            98, 101, 81, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        SetReplay(plugin, Event(DrillRoomOperation.Fallback, 9, 1, 1, 2, 2, 3, 3,
            98, 1, 1, 0, 0));
        Clear(plugin);
        Check(Pending(plugin).Count == 0 && ((IDictionary)Read(plugin, "drillClientRooms")).Count == 0
            && ((IDictionary)Read(plugin, "drillHostRooms")).Count == 0,
            "floor clear removes queued and replay-side rooms");
        Check(Applied(plugin) == 0 && Sent(plugin) == 0 && Read(plugin, "drillReplayCreation") == null,
            "floor clear resets stream sequence and replay scope");

        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 150, 100, 10, 8,
            98, 101, 81, 0, DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered));
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 2 && Applied(plugin) == 1,
            "the cleared floor restarts replay at sequence one");
    }

    private static void SourceIntegration()
    {
        string protocol = ReadSource("EtgMultiplayerProtocol.cs");
        string mod = ReadSource("EtgMultiplayerMod.cs");
        string rooms = ReadSource("EtgMultiplayerRooms.cs");
        string active = ReadSource("EtgMultiplayerActiveEffects.cs");
        string world = ReadSource("EtgMultiplayerWorld.cs");
        string transport = ReadSource("EtgMultiplayerTransportPolicy.cs");
        string drill = ReadSource("EtgMultiplayerDrillRooms.cs");
        string wire = ReadSource("EtgMultiplayerDrillRoomWire.cs");
        string participants = ReadSource("EtgMultiplayerDrillParticipants.cs");
        string floors = ReadSource("EtgMultiplayerFloors.cs");
        string reconnect = ReadSource("EtgMultiplayerReconnect.cs");
        string session = ReadSource("EtgMultiplayerSession.cs");
        string identity = ReadSource("EtgMultiplayerIdentity.cs");

        Check(protocolRevision != 0
            && Count(protocol, "public const byte Revision = " + protocolRevision + ";") == 1,
            "runtime revision is read from the product protocol source");
        Check(Count(mod, "private const uint Magic = 0x4D475445;") == 1,
            "fake wire magic matches the product's exact constant");
        const string compatibilityMarker = "public const int CompatibilityRevision = ";
        int compatibilityStart = protocol.IndexOf(compatibilityMarker, StringComparison.Ordinal) + compatibilityMarker.Length;
        int compatibilityEnd = protocol.IndexOf(';', compatibilityStart);
        int compatibility = int.Parse(protocol.Substring(compatibilityStart, compatibilityEnd - compatibilityStart).Trim());
        Check(Count(mod, "public const string PluginVersion = \"0."
                + compatibility + ".0\";") == 1,
            "plugin version follows the compatibility revision while gameplay wire remains byte255");
        Check(Count(mod, "else if (type == DrillRoomWire.Message) { if (IsClient) HandleDrillRoomEvent(data); }") == 1,
            "packet dispatch routes only clients to typed handling");
        Check(Count(mod, "case DrillRoomWire.Message:\n                    return DrillRoomWire.Valid(data, ProtocolRevision);") == 1,
            "[source-text] IsCompletePacket delegates drill packets to DrillRoomWire.Valid");
        Check(Count(drill, "DrillInitializeDestination(") >= 1
            && Count(drill, "DrillDestinationOrigin(") == 0,
            "the ref-vector destination injector replaced the obsolete value-return helper");
        Check(Count(wire, "public const int Size = 80;") == 1
            && Count(wire, "ChestState = 5") == 1,
            "product wire size source is 80 bytes and keeps chest state operation 5");
        Check(Count(wire, "ParticipantEnter = 6") == 1
            && Count(wire, "ParticipantRelease = 10") == 1
            && Count(wire, "ParticipantCameraRelease = 11") == 1
            && Count(wire, "ParticipantCameraHold = 12") == 1
            && Count(wire, "ParticipantFade = 13") == 1
            && Count(wire, "ParticipantRestore = 14") == 1
            && Count(wire, "packet[52] = value.Slot;") == 1
            && Count(wire, "packet[53] = (byte)value.ParticipantState;") == 1
            && Count(wire, "Array.Copy(value.Participant.ToByteArray(), 0, packet, 56, 16);") == 1,
            "wire source binds participant/camera/fade/restore operations and slot/state/guid offsets");
        Check(Count(wire, "value.Operation <= DrillRoomOperation.ParticipantRestore") == 1
            && Count(wire, "(value.ParticipantState & DrillParticipantState.Entered) != 0") == 1
            && Count(wire, "value.ParticipantState == DrillParticipantState.None") == 1
            && Count(wire, "packet[54] != 0 || packet[55] != 0") == 1,
            "[source-text] restore requires Entered while every non-restore state and reserved bytes stay zero");
        Check(Count(participants, "public static IEnumerable<CodeInstruction> DrillParticipantTranspiler(") == 1
            && Count(participants, "private sealed class DrillParticipant") == 1
            && Count(participants, "private struct DrillParticipant") == 0
            && Count(drill, "context.Participants[peer.assignedSlot] = new DrillParticipant") == 1,
            "participant source uses reference members and the host factory captures each real slot");
        Check(Count(participants, "if (!remotePlayers.TryGetValue(peer.assignedSlot, out remote) || !remote.hasPos) return;") == 1
            && Count(participants, "Vector3 position = remote.netPos;") == 1
            && Count(participants, "RoomHandler room = position.GetAbsoluteRoom();") == 1
            && Count(participants, "if (room == context.Target) member.Position = remote.netPos;") == 1
            && Count(participants, "member.ReturnPending = !connected;") == 1
            && Count(participants, "member.Position = position;") == 1
            && Count(participants, "if (!connected) continue;") == 1,
            "[source-text] Capture binds absolute pose and offline return keeps local state without live publication");
        Check(Count(participants, "public static void DrillWarpFollowers(PlayerController player, bool excludeCompanions)") == 1
            && Count(participants, "public static void DrillWarpCompanions(PlayerController player, bool roomSealWarp)") == 1
            && Count(participants, "public static Coroutine DrillStartCoroutine(MonoBehaviour owner, IEnumerator routine)") == 1,
            "[source-text] true bool wrapper stacks and the scoped StartCoroutine wrapper are present");
        Check(Count(participants, "RoomHandler room = chest.transform.position.GetAbsoluteRoom();") == 1
            && Count(participants, "chest.GetAbsoluteParentRoom()") == 0,
            "[source-text] requested-drill factory uses Vector3 absolute room, not the parent helper");
        Check(Count(participants, "DrillCanBeUsedPostfix") == 1
            && Count(participants, "if (value.Operation == DrillRoomOperation.ParticipantEnter && localDowned) return;") == 1
            && Count(drill, "OriginalChestPosition = __1.transform.position,") == 1
            && Count(drill, "context.Completed = true;") == 2,
            "[source-text] same-source/enter-downed/original-chest completion guards bind the real context");
        Check(Count(drill, "transition.context.Detached = true;") == 1
            && Count(drill, "if (!transition.OwnsItem) continue;") == 1,
            "[source-text] clear detaches normal host iterators and stops/disposes only owned roots");

        int validCalls = new string[] { protocol, mod, rooms, active, world, transport, drill }
            .Sum(text => Count(text, "DrillRoomWire.Valid("));
        Check(validCalls == 1, "wire validation has one product boundary");
        string handle = MethodBody(drill, "private void HandleDrillRoomEvent(byte[] packet)");
        Check(handle != null && Count(handle, "DrillRoomWire.Read(") == 1
            && Count(handle, ".Valid(") == 0 && Count(handle, "IsCompletePacket(") == 0,
            "Handle reads typed fields without a second validation gate");

        string tickRooms = MethodBody(rooms, "private void TickNetworkRooms(float dt)");
        string clearRooms = MethodBody(rooms, "private void ClearNetworkRooms()");
        Check(StartsWith(tickRooms, "TickDrillRooms();"),
            "drill replay runs before existing network-room creation");
        Check(clearRooms != null && Count(clearRooms, "ClearDrillRooms();") == 1
            && clearRooms.IndexOf("ClearDrillRooms();", StringComparison.Ordinal)
                < clearRooms.IndexOf("networkRooms.Clear();", StringComparison.Ordinal),
            "floor clear resets drill replay before clearing the network room bindings");
        string install = MethodBody(active, "private void InstallActiveItemHooks(Harmony harmony)");
        Check(install != null && Count(install, "InstallDrillRoomHooks(harmony);") == 1,
            "active-item installation installs the drill hooks");
        string payload = MethodBody(world, "static bool IsWorldPayload(byte type)");
        Check(payload != null && Count(payload, "DrillRoomWire.Message") == 1,
            "[source-text] world payload accepts the drill event opcode");
        Check(Count(transport,
                "Row(0xF8, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, \"DrillRoomWire\")") == 1,
            "[source-text] transport policy routes 0xF8 as a reliable event");
        string tick = MethodBody(drill, "private void TickDrillRooms()");
        Check(tick != null && Count(tick, "HandleCombatWaves(") == 0
            && Count(tick, "HandleSeamlessTransitionToCombatRoom(") == 0
            && Count(tick, "HandleTransitionToFallbackCombatRoom(") == 0
            && Count(tick, "DoEffect(") == 0,
            "client replay does not invoke the original drill transition, DoEffect or waves");
        Check(tick != null && Count(tick, "StaticReferenceManager.AllChests") == 1
            && Count(tick, "EnvironmentId(EnvironmentChest, candidate) == value.ChestId") == 1,
            "client resolves exactly one authored chest from the original environment id");
        string publish = MethodBody(drill, "private void PublishDrillRoomEvent(");
        Check(publish != null && Count(publish, "drillRoomHistory.Add(value);") == 1
            && Count(publish, "BroadcastWorldPacket(") == 0,
            "[source-text] host publication records history only and does not broadcast");
        string begin = MethodBody(drill, "private void BeginDrillRoomReplay(Peer peer)");
        Check(begin != null && Count(begin, "if (peer.drillRoomReplayStarted) return;") == 1
            && Count(begin, "peer.drillRoomReplayCut = drillRoomSentSequence;") == 1
            && Count(begin, "peer.drillRoomReplayStarted = true;") == 1
            && Count(begin, "CaptureDrillParticipantPosition(") == 0
            && Count(begin, "restore.ParticipantState = member.State;") == 1
            && Count(begin, "restore.PlayerX = member.Position.x;") == 1,
            "[source-text] Begin fixes one cut from member state without capturing a fresh source pose");
        Check(Count(floors, "BeginDrillRoomReplay(peer);") == 1
            && Count(reconnect, "BeginDrillRoomReplay(peer);") == 1,
            "[source-text] FloorReady and recovery handshake are the two real replay-start consumers");
        Check(tick != null && Count(tick, "!peer.drillRoomReplayStarted") == 1
            && Count(tick, "drillRoomReplayCut = drillRoomSentSequence") == 0
            && Count(tick, "sent < 4") == 1
            && Count(tick, "result != SendResult.Sent && result != SendResult.BufferConsumed") == 1,
            "[source-text] Tick waits for an explicit start, caps four sends and advances only on SDK acceptance");
        Check(tick != null && Count(tick, "peer.drillRoomReplayCursor = peer.drillRoomAcknowledgedCursor;") == 1
            && Count(tick, "Time.unscaledTime >= peer.drillRoomRetryAt") == 1
            && Count(world, "currentEnvelopeBinding == connection.originBinding) HandleDrillRoomAcknowledgement(packet, connection);") == 1,
            "[source-text] authenticated cumulative ACK and timed history retry are wired separately from send acceptance");
        string clear = MethodBody(drill, "private void ClearDrillRooms()");
        Check(clear != null && Count(clear, "peer.drillRoomReplayCursor = 0;") == 1
            && Count(clear, "peer.drillRoomReplayCut = 0;") == 1
            && Count(clear, "peer.drillRoomReplayStarted = false;") == 1
            && Count(clear, "drillRoomHistory.Clear();") == 1,
            "[source-text] floor clear resets every peer cursor/cut/start and the history");
        string discard = MethodBody(session, "private void DiscardConnectionWork(Peer connection)");
        Check(discard != null && Count(discard, "connection.drillRoomReplayCursor = 0;") == 1
            && Count(discard, "connection.drillRoomReplayCut = 0;") == 1
            && Count(discard, "connection.drillRoomReplayStarted = false;") == 1
            && discard.IndexOf("connection.drillRoomReplayStarted = false;", StringComparison.Ordinal)
                < discard.IndexOf("if (!IsClient) CaptureDrillParticipantPosition(connection);",
                    StringComparison.Ordinal)
            && discard.IndexOf("if (!IsClient) CaptureDrillParticipantPosition(connection);",
                    StringComparison.Ordinal)
                < discard.IndexOf("connection.layoutFloor = 0;", StringComparison.Ordinal),
            "[source-text] DiscardConnectionWork resets replay fields then captures the real old pose");
        string reset = MethodBody(reconnect, "private void ResetCurrentClientForReconnect()");
        Check(reset != null
            && Count(reset, "admissionAttemptId = Guid.NewGuid();") == 1
            && Count(reset, "pendingDrillRoomEvents.Clear();") == 1
            && Count(reset, "ClearDrillRooms(") == 0
            && Count(reset, "drillRoomAppliedSequence =") == 0
            && Count(reset, "drillRoomSentSequence =") == 0
            && Count(reset, "drillClientRooms.Clear()") == 0,
            "[source-text-only] client reconnect clears pending and advances admission without clearing built drill state");
        string drop = MethodBody(session, "private void DropConnection(PeerHandle handle, Peer old, string reason)");
        Check(drop != null && Count(drop, "pendingDrillRoomEvents.Clear();") == 1
            && Count(drop, "ClearDrillRooms(") == 0
            && Count(drop, "drillRoomAppliedSequence =") == 0
            && Count(drop, "drillRoomSentSequence =") == 0
            && Count(drop, "drillClientRooms.Clear()") == 0,
            "[source-text-only] client disconnect clears the old pending queue and preserves built drill state");
        string hello = MethodBody(identity, "private void HandleParticipantHello(byte[] packet, PeerHandle endpoint)");
        int attemptStart = hello == null ? -1
            : hello.IndexOf("if (peer.admissionAttempt != attempt)", StringComparison.Ordinal);
        int attemptEnd = attemptStart < 0 ? -1
            : hello.IndexOf("peer.assignedSlot = assignedSlot;", attemptStart, StringComparison.Ordinal);
        string attemptReset = attemptStart >= 0 && attemptEnd > attemptStart
            ? hello.Substring(attemptStart, attemptEnd - attemptStart) : null;
        Check(attemptReset != null
            && Count(attemptReset, "CaptureDrillParticipantPosition(peer);") == 1
            && Count(attemptReset, "peer.drillRoomReplayCursor = 0;") == 1
            && Count(attemptReset, "peer.drillRoomReplayCut = 0;") == 1
            && Count(attemptReset, "peer.drillRoomReplayStarted = false;") == 1
            && Count(attemptReset, "peer.loadedFloor = 0;") == 1
            && Count(hello, "peer.admissionAttempt = attempt;") == 1,
            "[source-text-only] a new Hello attempt captures the old pose and resets replay once; repeated attempt does not");
        Check(Count(active, "private const byte ActiveProfileDrill = 13;") == 1
            && Count(active, "if (profile == ActiveProfileDrill) return item is PaydayDrillItem;") == 1,
            "[source-text] ActiveEffects owns the profile-13 constant and drill item management");
        string drillInteraction = MethodBody(participants,
            "public static bool DrillChestInteractPrefix(Chest __instance)");
        Check(drillInteraction != null
            && Count(drillInteraction,
                "foreach (PendingActiveItemRequest pending in plugin.activeItemPending)") == 1
            && Count(drillInteraction,
                "pending.profile == ActiveProfileDrill && pending.point == (Vector2)__instance.transform.position") == 1
            && Count(drillInteraction,
                "if (context.Chest == __instance && !context.Completed) return false;") == 1,
            "[source-text] Chest.Interact prefix checks the pending chest point and unresolved context");
        string activeResult = MethodBody(active,
            "private void HandleActiveItemUsed(byte[] packet)");
        int enteredGate = activeResult == null ? -1 : activeResult.IndexOf(
            "if (profile == ActiveProfileDrill && packet[5] == ActiveItemResultExecuted)",
            StringComparison.Ordinal);
        int pendingRetire = activeResult == null ? -1 : activeResult.IndexOf(
            "for (int i = activeItemPending.Count - 1;", StringComparison.Ordinal);
        Check(activeResult != null && enteredGate >= 0 && pendingRetire > enteredGate
            && Count(activeResult, "if (!entered) return;") == 1,
            "[source-text] executed drill waits for LocalEntered before retiring pending");
        string preflight = MethodBody(active,
            "private void HandleActiveItemUse(byte[] packet, PeerHandle source)");
        Check(preflight != null && Count(preflight, "if (profile == ActiveProfileDrill)") == 1
            && Count(preflight, "pendingDrillRequestChest = chest;") == 1
            && Count(preflight, "\"the original drill chest/range/room rule refused the request\"") == 1,
            "[source-text] profile-13 preflight shares the original drill chest/range/room refusal");
        string execute = MethodBody(active,
            "private Vector2 ExecuteAuthoritativeActiveProfile(");
        Check(execute != null
            && Count(execute, "StartRequestedDrill((PaydayDrillItem)item, pendingDrillRequestChest);") == 1,
            "[source-text] profile-13 execute delegates to the actual requested-drill factory");
    }

    private static EtgMultiplayerPlugin NewPlugin(bool client)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        AkSoundEngine.Events.Clear();
        AkSoundEngine.Targets.Clear();
        UnityEngine.Object.InstantiateCalls = 0;
        UnityEngine.Object.DestroyCalls = 0;
        UnityEngine.Object.LastInstantiated = null;
        UnityEngine.Object.DestroyRecords.Clear();
        SpawnManager.SpawnVfxCalls = 0;
        SpawnManager.LastPrefab = null;
        SpawnManager.LastSprite = null;
        Pixelator.Instance = new Pixelator();
        StaticReferenceManager.AllChests.Clear();
        PathBlocker.Reset();
        plugin.sessionStarted = true;
        plugin.IsClient = client;
        plugin.localDowned = false;
        plugin.CheckpointLocalBlocked = false;
        UnityEngine.Time.unscaledTime = 0f;
        GameManager.Instance = new GameManager();
        PickupObjectDatabase.Drill = new PaydayDrillItem();
        Pathfinder.Instance = new Pathfinder();
        return plugin;
    }

    private static EtgMultiplayerPlugin NewClient()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(true);
        GameManager.Instance.IsLoadingLevel = false;
        return plugin;
    }

    private static DrillRoomEvent Event(DrillRoomOperation operation, uint sequence,
        int sourceX, int sourceY, int targetX, int targetY, int width, int height,
        int chestId, float chestX, float chestY, float chestZ, DrillChestFlags flags)
    {
        return new DrillRoomEvent {
            Operation = operation, Sequence = sequence,
            SourceX = sourceX, SourceY = sourceY, TargetX = targetX, TargetY = targetY,
            Width = width, Height = height, ChestId = chestId,
            ChestX = chestX, ChestY = chestY, ChestZ = chestZ, ChestFlags = flags
        };
    }

    private static DrillRoomEvent ParticipantEvent(DrillRoomOperation operation, uint sequence,
        int sourceX, int sourceY, int targetX, int targetY, int chestId,
        byte slot, Guid participant, float playerX, float playerY)
    {
        return new DrillRoomEvent {
            Operation = operation, Sequence = sequence,
            SourceX = sourceX, SourceY = sourceY, TargetX = targetX, TargetY = targetY,
            Width = 10, Height = 8, ChestId = chestId,
            ChestFlags = DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered,
            Slot = slot, Participant = participant, PlayerX = playerX, PlayerY = playerY
        };
    }

    private static object CreateHostContext(EtgMultiplayerPlugin plugin, PaydayDrillItem item,
        RoomHandler source, Chest chest, RoomHandler target, string factory)
    {
        object captured = null;
        IEnumerator inner = new StepEnumerator(new Action[] {
            delegate {
                EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(target);
                captured = Read(plugin, "activeDrillTransition");
            }
        }, new bool[] { true });
        IEnumerator wrapped = inner;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, chest, DrillMethod(factory), ref wrapped);
        wrapped.MoveNext();
        if (captured == null) throw new InvalidOperationException("host transition context was not captured");
        return captured;
    }

    private static void ActivateContext(EtgMultiplayerPlugin plugin, object context)
    {
        Field(plugin.GetType(), "activeDrillTransition").SetValue(plugin, context);
    }

    private static IList History(EtgMultiplayerPlugin plugin)
    {
        return (IList)Read(plugin, "drillRoomHistory");
    }

    private static DrillRoomEvent? HistoryAt(EtgMultiplayerPlugin plugin, int index)
    {
        IList history = History(plugin);
        if (index < 0 || index >= history.Count) return null;
        return (DrillRoomEvent)history[index];
    }

    private static FakePeerSend PeerSendAt(EtgMultiplayerPlugin plugin, int index)
    {
        if (index < 0 || index >= plugin.PeerSends.Count) return null;
        return plugin.PeerSends[index];
    }

    private static FakePeerSend PeerSendFor(EtgMultiplayerPlugin plugin, PeerHandle peer, int index)
    {
        if (index < 0) return null;
        for (int i = 0; i < plugin.PeerSends.Count; i++)
        {
            FakePeerSend send = plugin.PeerSends[i];
            if (!send.Peer.Equals(peer)) continue;
            if (index-- == 0) return send;
        }
        return null;
    }

    private static DrillRoomEvent? SentEvent(EtgMultiplayerPlugin plugin, int index)
    {
        FakePeerSend send = PeerSendAt(plugin, index);
        return send == null ? (DrillRoomEvent?)null : DrillRoomWire.Read(send.Packet);
    }

    private static DrillRoomEvent? SentEventForPeer(EtgMultiplayerPlugin plugin, PeerHandle peer, int index)
    {
        FakePeerSend send = PeerSendFor(plugin, peer, index);
        return send == null ? (DrillRoomEvent?)null : DrillRoomWire.Read(send.Packet);
    }

    private static DrillRoomEvent? FindHistory(EtgMultiplayerPlugin plugin, int start,
        DrillRoomOperation operation, byte slot)
    {
        IList history = History(plugin);
        for (int i = Math.Max(0, start); i < history.Count; i++)
        {
            DrillRoomEvent value = (DrillRoomEvent)history[i];
            if (value.Operation == operation && value.Slot == slot) return value;
        }
        return null;
    }

    private static void PublishHistory(EtgMultiplayerPlugin plugin, object context,
        DrillRoomOperation operation, byte slot, Guid participant, float x, float y)
    {
        Invoke(plugin, "PublishDrillRoomEvent", operation, context, slot, participant,
            new Vector2(x, y));
    }

    private static Peer NewReplayPeer(int slot, Guid participant, PeerHandle handle, int loadedFloor,
        RoomHandler room)
    {
        return new Peer {
            assignedSlot = slot, participantId = participant, handle = handle,
            loadedFloor = loadedFloor, lastRx = 0f, netPos = new Vector2(1, 1), Room = room
        };
    }

    private static void BeginReplay(EtgMultiplayerPlugin plugin, Peer peer)
    {
        Invoke(plugin, "BeginDrillRoomReplay", peer);
    }

    private static void QueueSendResults(EtgMultiplayerPlugin plugin, PeerHandle handle,
        params SendResult[] results)
    {
        Queue<SendResult> queued;
        if (!plugin.PeerSendResults.TryGetValue(handle, out queued))
        {
            queued = new Queue<SendResult>();
            plugin.PeerSendResults[handle] = queued;
        }
        foreach (SendResult result in results) queued.Enqueue(result);
    }

    private static RoomHandler Room(int x, int y, int width, int height)
    {
        RoomHandler room = new RoomHandler();
        room.area.basePosition = new IntVector2(x, y);
        room.area.dimensions = new IntVector2(width, height);
        return room;
    }

    private static RoomHandler AddRoom(DungeonData data, int x, int y, int width, int height)
    {
        RoomHandler room = Room(x, y, width, height);
        data.rooms.Add(room);
        return room;
    }

    private static Chest NewChest(int id, Vector3 position, Transform parent)
    {
        Chest chest = new Chest();
        chest.Identity = id;
        chest.name = "chest-" + id;
        chest.transform.position = position;
        chest.transform.parent = parent;
        StaticReferenceManager.AllChests.Add(chest);
        return chest;
    }

    private static void Send(EtgMultiplayerPlugin plugin, DrillRoomEvent value)
    {
        byte[] packet = DrillRoomWire.Build(value, EtgMultiplayerPlugin.ProtocolRevision);
        if (!DrillRoomWire.Valid(packet, EtgMultiplayerPlugin.ProtocolRevision))
            throw new InvalidOperationException("invalid fixture packet");
        Invoke(plugin, "HandleDrillRoomEvent", packet);
    }

    private static void Tick(EtgMultiplayerPlugin plugin) { Invoke(plugin, "TickDrillRooms"); }
    private static void Clear(EtgMultiplayerPlugin plugin) { Invoke(plugin, "ClearDrillRooms"); }

    private static IDictionary Pending(EtgMultiplayerPlugin plugin)
    {
        return (IDictionary)Read(plugin, "pendingDrillRoomEvents");
    }

    private static bool PendingContains(EtgMultiplayerPlugin plugin, uint sequence)
    {
        return Pending(plugin).Contains(sequence);
    }

    private static uint Applied(EtgMultiplayerPlugin plugin)
    {
        return (uint)Read(plugin, "drillRoomAppliedSequence");
    }

    private static uint Sent(EtgMultiplayerPlugin plugin)
    {
        return (uint)Read(plugin, "drillRoomSentSequence");
    }

    private static object ClientContext(EtgMultiplayerPlugin plugin, int targetX, int targetY)
    {
        IDictionary rooms = (IDictionary)Read(plugin, "drillClientRooms");
        int key = (targetX << 16) ^ (targetY & 0xffff);
        return rooms.Contains(key) ? rooms[key] : null;
    }

    private static RoomHandler ContextTarget(EtgMultiplayerPlugin plugin, int targetX, int targetY)
    {
        object context = ClientContext(plugin, targetX, targetY);
        return context == null ? null : Read(context, "Target") as RoomHandler;
    }

    private static void SetReplay(EtgMultiplayerPlugin plugin, DrillRoomEvent value)
    {
        Field(plugin.GetType(), "drillReplayCreation").SetValue(plugin, value);
    }

    private static void ClearReplay(EtgMultiplayerPlugin plugin)
    {
        Field(plugin.GetType(), "drillReplayCreation").SetValue(plugin, null);
    }

    private static object Read(object target, string name)
    {
        return Field(target.GetType(), name).GetValue(target);
    }

    private static FieldInfo Field(Type type, string name)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic
            | BindingFlags.Public | BindingFlags.Static);
        if (field == null) throw new MissingFieldException(type.FullName, name);
        return field;
    }

    private static void Invoke(object target, string name, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(name,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (method == null) throw new MissingMethodException(target.GetType().FullName, name);
        method.Invoke(target, args);
    }

    private static MethodInfo DrillMethod(string name)
    {
        return typeof(PaydayDrillItem).GetMethod(name,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    }

    private static CellData[][] Grid(int width, int height)
    {
        CellData[][] grid = new CellData[width][];
        for (int x = 0; x < width; x++)
        {
            grid[x] = new CellData[height];
            for (int y = 0; y < height; y++) grid[x][y] = new CellData { Tag = x + ":" + y };
        }
        return grid;
    }

    private static List<CodeInstruction> Instructions(OpCode[] vectors, ConstructorInfo vector,
        MethodInfo cellResize, MethodInfo otherResize)
    {
        List<CodeInstruction> code = new List<CodeInstruction>();
        for (int i = 0; i < vectors.Length; i++) code.Add(new CodeInstruction(vectors[i], vector));
        code.Add(new CodeInstruction(OpCodes.Call, otherResize));
        code.Add(new CodeInstruction(OpCodes.Call, cellResize));
        code.Add(new CodeInstruction(OpCodes.Ret));
        return code;
    }

    private static MethodInfo CloseResize(Type type)
    {
        MethodInfo open = typeof(BraveUtility).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "MultidimensionalArrayResize" && m.IsGenericMethodDefinition);
        return open.MakeGenericMethod(type);
    }

    private static byte[] Mutate(byte[] packet, Action<byte[]> action)
    {
        byte[] copy = (byte[])packet.Clone();
        action(copy);
        return copy;
    }

    private static void Put(byte[] packet, int offset, uint value)
    {
        Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4);
    }

    private static void Put(byte[] packet, int offset, int value)
    {
        Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4);
    }

    private static void PutFloat(byte[] packet, int offset, float value)
    {
        Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4);
    }

    private static byte[] ActiveItemUsedPacket(byte result, byte reason, int itemId, uint ordinal,
        byte profile, Vector2 point, byte ownerSlot)
    {
        byte[] packet = new byte[ActiveItemUsedSize];
        packet[0] = 0x45;
        packet[1] = 0x54;
        packet[2] = 0x47;
        packet[3] = 0x4D;
        packet[4] = ActiveItemUsedOpcode;
        packet[5] = result;
        packet[6] = reason;
        packet[7] = protocolRevision;
        Put(packet, 8, itemId);
        Put(packet, 12, ordinal);
        PutFloat(packet, 16, point.x);
        PutFloat(packet, 20, point.y);
        packet[24] = profile;
        packet[25] = ownerSlot;
        return packet;
    }

    private static string ReadSource(string name)
    {
        string path = Path.Combine(sourceDirectory, name);
        if (!File.Exists(path)) throw new FileNotFoundException("missing integration source", path);
        return File.ReadAllText(path).Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static int Count(string text, string value)
    {
        int count = 0;
        int at = 0;
        while ((at = text.IndexOf(value, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += value.Length;
        }
        return count;
    }

    private static bool StartsWith(string body, string statement)
    {
        if (body == null) return false;
        return body.TrimStart().StartsWith(statement, StringComparison.Ordinal);
    }

    private static bool SameCallStack(MethodInfo original, MethodInfo replacement)
    {
        if (original == null || replacement == null || original.ReturnType != replacement.ReturnType)
            return false;
        ParameterInfo[] expected = replacement.GetParameters();
        ParameterInfo[] actual = original.GetParameters();
        int offset = original.IsStatic ? 0 : 1;
        if (expected.Length != actual.Length + offset) return false;
        if (offset == 1 && expected[0].ParameterType != original.DeclaringType) return false;
        for (int i = 0; i < actual.Length; i++)
            if (expected[i + offset].ParameterType != actual[i].ParameterType) return false;
        return true;
    }

    private static bool SameFieldStack(FieldInfo original, MethodInfo replacement)
    {
        if (original == null || replacement == null || replacement.ReturnType != typeof(void))
            return false;
        ParameterInfo[] parameters = replacement.GetParameters();
        return parameters.Length == 2
            && parameters[0].ParameterType == original.DeclaringType
            && parameters[1].ParameterType == original.FieldType;
    }

    private static string MethodBody(string source, string signature)
    {
        int signatureAt = source.IndexOf(signature, StringComparison.Ordinal);
        if (signatureAt < 0) return null;
        int open = source.IndexOf('{', signatureAt + signature.Length);
        if (open < 0) return null;
        int depth = 0;
        for (int i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0) return source.Substring(open + 1, i - open - 1);
        }
        return null;
    }

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }

    private sealed class StepEnumerator : IEnumerator
    {
        private readonly Action[] actions;
        private readonly bool[] results;
        private readonly object current;
        private int next;

        public StepEnumerator(Action[] actions, bool[] results)
            : this(actions, results, null)
        {
        }

        public StepEnumerator(Action[] actions, bool[] results, object current)
        {
            this.actions = actions;
            this.results = results;
            this.current = current;
        }

        public object Current { get { return current; } }

        public bool MoveNext()
        {
            if (next >= actions.Length) return false;
            int index = next++;
            if (actions[index] != null) actions[index]();
            return results[index];
        }

        public void Reset() { next = 0; }
    }
}
