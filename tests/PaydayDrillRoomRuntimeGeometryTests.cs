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

public static class PaydayDrillRoomRuntimeGeometryTests
{
    private static int checks;
    private static int failures;
    private static string sourceDirectory;

    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Expected product source directory");
        sourceDirectory = Path.GetFullPath(args[0]);
        Console.WriteLine("SCOPE direct-clr=EtgMultiplayerDrillRooms.cs,EtgMultiplayerDrillRoomWire.cs"
            + " integration=exact-source-text fakes=Unity,Drill,Dungeon,Harmony"
            + " fake-dungeon=inline DrillInitializeDestination Harmony=not-applied"
            + " fake-side-effects=stand-in-not-RuntimeTileMap"
            + " fake-wire-magic=literal-not-real-WireProtocol"
            + " integration-checks=source-text-not-full-compile");

        try
        {
            Wire();
            Transpiler();
            DestinationAndResize();
            InstalledHooks();
            HostScope();
            HostShapeFilter();
            ClientOrdering();
            ClientDropOrigin();
            ClientGeometryAndShapes();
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
        DrillRoomEvent value = new DrillRoomEvent {
            Operation = DrillRoomOperation.Duplicate, Sequence = 7,
            SourceX = 100, SourceY = 80, TargetX = 130, TargetY = 90,
            Width = 11, Height = 9
        };
        byte[] packet = DrillRoomWire.Build(value, 200);
        Check(packet.Length == 36, "wire is exactly 36 bytes");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "wire magic");
        Check(packet[4] == 0xF8 && packet[5] == 1 && packet[6] == 0 && packet[7] == 200,
            "wire opcode/operation/reserved/revision layout");
        Check(DrillRoomWire.Valid(packet, 200), "built packet crosses the single wire validator");
        DrillRoomEvent read = DrillRoomWire.Read(packet);
        Check(read.Operation == DrillRoomOperation.Duplicate && read.Sequence == 7
            && read.SourceX == 100 && read.SourceY == 80 && read.TargetX == 130 && read.TargetY == 90
            && read.Width == 11 && read.Height == 9, "wire typed read preserves all fields");
        Check((byte)DrillRoomOperation.Duplicate == 1 && (byte)DrillRoomOperation.Fallback == 2
            && (byte)DrillRoomOperation.Expand == 3 && (byte)DrillRoomOperation.Shrink == 4,
            "operation enum values are 1..4");

        Check(!DrillRoomWire.Valid(null, 200), "null rejected");
        Check(!DrillRoomWire.Valid(packet.Take(35).ToArray(), 200), "short packet rejected");
        Check(!DrillRoomWire.Valid(packet.Concat(new byte[] { 0 }).ToArray(), 200), "long packet rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[4] = 0xF7), 200), "wrong opcode rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[5] = 0), 200), "operation 0 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[5] = 5), 200), "operation 5 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[6] = 1), 200), "reserved byte rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[7] = 201), 200), "revision mismatch rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 8, 0u)), 200), "zero sequence rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 12, -1)), 200), "negative source X rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 28, 0)), 200), "zero width rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 32, 1025)), 200), "oversize height rejected");
        Check(DrillRoomWire.Valid(Mutate(packet, p => Put(p, 12, 0)), 200),
            "zero origin is a valid coordinate");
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

    private static void DestinationAndResize()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        IntVector2 original = new IntVector2(0, 0);
        EtgMultiplayerPlugin.DrillInitializeDestination(ref original, 11, 12);
        Check(original.x == 11 && original.y == 12, "no replay scope preserves native destination");

        SetReplay(plugin, Event(DrillRoomOperation.Duplicate, 1, 1, 2, 40, 50, 5, 6));
        IntVector2 replaced = new IntVector2(0, 0);
        EtgMultiplayerPlugin.DrillInitializeDestination(ref replaced, 11, 12);
        Check(replaced.x == 40 && replaced.y == 50, "replay scope replaces destination with target origin");
        ClearReplay(plugin);

        CellData[][] originalGrid = Grid(10, 8);
        CellData kept = originalGrid[3][7];
        SetReplay(plugin, Event(DrillRoomOperation.Duplicate, 1, 0, 0, 8, 7, 5, 4));
        CellData[][] duplicate = EtgMultiplayerPlugin.DrillResizeCells(originalGrid, 10, 8, 1, 1);
        Check(duplicate.Length == 29 && duplicate[0].Length == 27,
            "duplicate resize adds 16-cell padding around the target window");
        Check(ReferenceEquals(duplicate[3][7], kept), "duplicate resize preserves existing cell references");
        Check(duplicate[28][26] == null, "duplicate resize leaves new tail slots null");

        SetReplay(plugin, Event(DrillRoomOperation.Fallback, 2, 0, 0, 8, 7, 5, 4));
        CellData[][] fallback = EtgMultiplayerPlugin.DrillResizeCells(originalGrid, 10, 8, 1, 1);
        Check(fallback.Length == 19 && fallback[0].Length == 17,
            "fallback resize adds 6-cell padding around the target window");

        CellData[][] large = Grid(40, 40);
        CellData tail = large[39][39];
        SetReplay(plugin, Event(DrillRoomOperation.Duplicate, 3, 0, 0, 0, 0, 1, 1));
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
        Check(harmony.PatchCalls == 6, "six native drill methods are patched");
        Check(harmony.Patched.Count(name => name == "PaydayDrillItem.HandleSeamlessTransitionToCombatRoom") == 1
            && harmony.Patched.Count(name => name == "PaydayDrillItem.HandleTransitionToFallbackCombatRoom") == 1,
            "both real transition factories receive postfixes");
        Check(harmony.Patched.Count(name => name == "Dungeon.RuntimeDuplicateChunk") == 1
            && harmony.Patched.Count(name => name == "Dungeon.AddRuntimeRoom") == 1,
            "both real runtime-room creation methods receive postfix/transpiler hooks");
        Check(harmony.Patched.Count(name => name == "PaydayDrillItem.ExpandRoom") == 1
            && harmony.Patched.Count(name => name == "PaydayDrillItem.ShrinkRoom") == 1,
            "both real shape methods receive publish postfixes");
    }

    private static void HostScope()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        PaydayDrillItem item = new PaydayDrillItem();
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 10, 8);
        MethodInfo fallback = DrillMethod("HandleTransitionToFallbackCombatRoom");
        IEnumerator original = new CallbackEnumerator(delegate {
            object context = Read(plugin, "activeDrillTransition");
            Check(context != null && ReferenceEquals(Read(context, "Item"), item)
                && ReferenceEquals(Read(context, "Source"), source),
                "host scope carries source fields before creation");
            EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(target);
            Check(((IDictionary)Read(plugin, "drillHostRooms")).Count == 1,
                "creation postfix records host room immediately");
        });
        IEnumerator wrapped = original;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, fallback, ref wrapped);
        Check(!ReferenceEquals(wrapped, original), "host transition factory result is wrapped");
        Check(wrapped.MoveNext(), "wrapped transition steps the original enumerator");
        Check(Read(plugin, "activeDrillTransition") == null, "host scope is restored after MoveNext");
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 1,
            "creation publishes one host event");
        DrillRoomEvent created = DrillRoomWire.Read(EtgMultiplayerPlugin.Broadcasts[0]);
        Check(created.Operation == DrillRoomOperation.Fallback && created.Sequence == 1
            && created.SourceX == 100 && created.SourceY == 80
            && created.TargetX == 130 && created.TargetY == 90,
            "host creation event carries source and target origins");

        plugin = NewPlugin(false);
        item = new PaydayDrillItem();
        RoomHandler outerSource = Room(1, 2, 3, 4);
        RoomHandler outerTarget = Room(10, 20, 3, 4);
        RoomHandler innerSource = Room(5, 6, 7, 8);
        RoomHandler innerTarget = Room(30, 40, 7, 8);
        PaydayDrillItem innerItem = new PaydayDrillItem();
        MethodInfo seamless = DrillMethod("HandleSeamlessTransitionToCombatRoom");
        IEnumerator outer = new CallbackEnumerator(delegate {
            IEnumerator nested = new CallbackEnumerator(delegate {
                object context = Read(plugin, "activeDrillTransition");
                Check(context != null && ReferenceEquals(Read(context, "Source"), innerSource),
                    "nested scope selects the inner source");
                EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(innerTarget);
            });
            EtgMultiplayerPlugin.DrillTransitionPostfix(innerItem, innerSource, seamless, ref nested);
            nested.MoveNext();
            object restored = Read(plugin, "activeDrillTransition");
            Check(restored != null && ReferenceEquals(Read(restored, "Source"), outerSource),
                "nested finally restores the previous outer scope");
            EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(outerTarget);
        });
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, outerSource, fallback, ref outer);
        outer.MoveNext();
        Check(Read(plugin, "activeDrillTransition") == null, "outer scope is cleared after nested completion");
        Check(((IDictionary)Read(plugin, "drillHostRooms")).Count == 2,
            "nested creation records both host rooms");
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 2,
            "nested scope publishes one event per creation");

        plugin = NewPlugin(false);
        plugin.sessionStarted = false;
        IEnumerator offline = new CallbackEnumerator(delegate { Check(false, "offline must not step native"); });
        IEnumerator offlineResult = offline;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, fallback, ref offlineResult);
        Check(ReferenceEquals(offlineResult, offline), "offline transition is not wrapped");

        plugin = NewPlugin(true);
        IEnumerator client = new CallbackEnumerator(delegate { Check(false, "client must not step native"); });
        IEnumerator clientResult = client;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, fallback, ref clientResult);
        Check(ReferenceEquals(clientResult, client), "client transition is not wrapped");
    }

    private static void HostShapeFilter()
    {
        EtgMultiplayerPlugin plugin = NewPlugin(false);
        PaydayDrillItem item = new PaydayDrillItem();
        RoomHandler source = Room(100, 80, 10, 8);
        RoomHandler target = Room(130, 90, 10, 8);
        MethodInfo fallback = DrillMethod("HandleTransitionToFallbackCombatRoom");
        MethodInfo expand = typeof(PaydayDrillItem).GetMethod("ExpandRoom",
            BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo shrink = typeof(PaydayDrillItem).GetMethod("ShrinkRoom",
            BindingFlags.Instance | BindingFlags.NonPublic);
        IEnumerator original = new CallbackEnumerator(delegate {
            EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(target);
        });
        IEnumerator wrapped = original;
        EtgMultiplayerPlugin.DrillTransitionPostfix(item, source, fallback, ref wrapped);
        wrapped.MoveNext();

        EtgMultiplayerPlugin.DrillRoomShapePostfix(new PaydayDrillItem(), target, expand);
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 1, "shape ignores another drill item");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, Room(0, 0, 1, 1), expand);
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 1, "shape ignores an unscoped room");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, target, expand);
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 2
            && DrillRoomWire.Read(EtgMultiplayerPlugin.Broadcasts[1]).Operation == DrillRoomOperation.Expand,
            "host expand publishes its event");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, target, shrink);
        DrillRoomEvent shrunk = DrillRoomWire.Read(EtgMultiplayerPlugin.Broadcasts[2]);
        Check(shrunk.Operation == DrillRoomOperation.Shrink && shrunk.Sequence == 3,
            "host shrink publishes the next sequence");
    }

    private static void ClientOrdering()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        AddRoom(dungeon.data, 100, 80, 10, 8);
        DrillRoomEvent first = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8);
        DrillRoomEvent second = Event(DrillRoomOperation.Fallback, 2, 100, 80, 160, 110, 24, 18);

        Send(plugin, second);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 0 && dungeon.AddRuntimeRoomCalls == 0,
            "CONTROL ordering: seq 2 cannot create before seq 1");
        Check(Applied(plugin) == 0 && Pending(plugin).Count == 1,
            "out-of-order event remains queued without advancing");

        Send(plugin, first);
        Send(plugin, first);
        Check(Pending(plugin).Count == 2, "exact duplicate collapses to one queued sequence");
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 1 && dungeon.AddRuntimeRoomCalls == 0
            && Applied(plugin) == 1, "one tick applies exactly one next sequence");
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 1 && dungeon.AddRuntimeRoomCalls == 1
            && Applied(plugin) == 2 && Pending(plugin).Count == 0,
            "following tick advances the queued fallback");
    }

    private static void ClientDropOrigin()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        AddRoom(dungeon.data, 100, 80, 10, 8);
        AddRoom(dungeon.data, 130, 90, 10, 8);
        DrillRoomEvent dropped = Event(DrillRoomOperation.Duplicate, 1, 999, 999, 130, 90, 10, 8);
        Send(plugin, dropped);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 0,
            "CONTROL origin: target-room decoy cannot replace the missing host source");
        Check(Applied(plugin) == 0 && PendingContains(plugin, 1),
            "missing source does not advance the client stream");

        AddRoom(dungeon.data, 999, 999, 2, 2);
        Tick(plugin);
        Check(dungeon.RuntimeDuplicateCalls == 1 && Applied(plugin) == 1,
            "source arrival resumes the same queued event");
    }

    private static void ClientGeometryAndShapes()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        AddRoom(dungeon.data, 100, 80, 10, 8);
        RoomHandler source = dungeon.data.rooms[dungeon.data.rooms.Count - 1];
        PaydayDrillItem drill = PickupObjectDatabase.Drill;
        Pathfinder pathfinder = Pathfinder.Instance;

        DrillRoomEvent duplicate = Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 12, 9);
        Send(plugin, duplicate);
        Tick(plugin);
        RoomHandler duplicateRoom = dungeon.LastRoom;
        Check(dungeon.RuntimeDuplicateCalls == 1
            && dungeon.LastDuplicateSourceOrigin.x == 100 && dungeon.LastDuplicateSourceOrigin.y == 80,
            "duplicate native call receives host origin, not target origin");
        Check(duplicateRoom != null && duplicateRoom.area.basePosition.x == 130 && duplicateRoom.area.basePosition.y == 90,
            "duplicate fake native room is built at the target origin");
        Check(dungeon.LastDuplicateDimensions.x == 12 && dungeon.LastDuplicateDimensions.y == 9,
            "duplicate passes host event dimensions to native creation");
        Check(duplicateRoom != null && duplicateRoom.area.dimensions.x == 12 && duplicateRoom.area.dimensions.y == 9,
            "duplicate created room uses host event dimensions");
        Check(source.area.dimensions.x == 10 && source.area.dimensions.y == 8
            && source.area.basePosition.x == 100 && source.area.basePosition.y == 80,
            "duplicate preserves source dimensions and origin");
        Check(duplicateRoom != null && duplicateRoom.CompletelyPreventLeaving && pathfinder.InitializeCalls == 1
            && ReferenceEquals(pathfinder.LastData, dungeon.data),
            "duplicate creation closes the room and rebuilds Pathfinder");
        Check(duplicateRoom != null && dungeon.data.rooms.Contains(duplicateRoom) && dungeon.TilemapChanges >= 1
            && dungeon.data.cellData.Length > 130 && dungeon.data.cellData[130].Length > 90
            && dungeon.data.cellData[130][90] != null,
            "duplicate updates native room table, cells and tilemap stand-in");

        DrillRoomEvent fallback = Event(DrillRoomOperation.Fallback, 2, 100, 80, 160, 110, 24, 18);
        Send(plugin, fallback);
        Tick(plugin);
        RoomHandler fallbackRoom = dungeon.LastRoom;
        Check(dungeon.AddRuntimeRoomCalls == 1 && fallbackRoom != null
            && fallbackRoom.area.basePosition.x == 160 && fallbackRoom.area.basePosition.y == 110,
            "fallback fake native room is built at the target origin");
        Check(fallbackRoom != null && fallbackRoom.area.dimensions.x == 24 && fallbackRoom.area.dimensions.y == 18
            && fallbackRoom.CompletelyPreventLeaving && pathfinder.InitializeCalls == 2,
            "fallback retains native dimensions and initializes Pathfinder");

        Send(plugin, Event(DrillRoomOperation.Expand, 3, 100, 80, 160, 110, 24, 18));
        Tick(plugin);
        Send(plugin, Event(DrillRoomOperation.Shrink, 4, 100, 80, 160, 110, 24, 18));
        Tick(plugin);
        Check(drill.ExpandCalls == 1 && drill.ShrinkCalls == 1,
            "client invokes both real private drill shape methods");
        Check(drill.PresentationRandomCalls > 0 && drill.EnemyWaveCalls == 0,
            "client keeps local presentation RNG and runs no enemy wave RNG");
        Check(Applied(plugin) == 4 && Pending(plugin).Count == 0,
            "shape events advance only through their scoped client room");
    }

    private static void ClientCleanup()
    {
        EtgMultiplayerPlugin plugin = NewClient();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        AddRoom(dungeon.data, 100, 80, 10, 8);
        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 130, 90, 10, 8));
        Tick(plugin);
        SetReplay(plugin, Event(DrillRoomOperation.Fallback, 9, 1, 1, 2, 2, 3, 3));
        Clear(plugin);
        Check(Pending(plugin).Count == 0 && ((IDictionary)Read(plugin, "drillClientRooms")).Count == 0
            && ((IDictionary)Read(plugin, "drillHostRooms")).Count == 0,
            "floor clear removes queued and replay-side rooms");
        Check(Applied(plugin) == 0 && Sent(plugin) == 0 && Read(plugin, "drillReplayCreation") == null,
            "floor clear resets stream sequence and replay scope");

        Send(plugin, Event(DrillRoomOperation.Duplicate, 1, 100, 80, 150, 100, 10, 8));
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

        Check(Count(protocol, "public const byte Revision = 200;") == 1,
            "wire revision is exactly 200");
        Check(Count(mod, "private const uint Magic = 0x4D475445;") == 1,
            "fake wire magic matches the product's exact constant");
        Check(Count(mod, "public const string PluginVersion = \"0.200.0\";") == 1,
            "plugin version is exactly 0.200.0");
        Check(Count(mod, "else if (type == DrillRoomWire.Message) { if (IsClient) HandleDrillRoomEvent(data); }") == 1,
            "packet dispatch routes only clients to typed handling");
        Check(Count(mod, "case DrillRoomWire.Message:\n                    return DrillRoomWire.Valid(data, ProtocolRevision);") == 1,
            "[source-text] IsCompletePacket delegates drill packets to DrillRoomWire.Valid");
        Check(Count(drill, "DrillInitializeDestination(") >= 1
            && Count(drill, "DrillDestinationOrigin(") == 0,
            "the ref-vector destination injector replaced the obsolete value-return helper");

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
        Check(StartsWith(clearRooms, "ClearDrillRooms();"),
            "floor clear resets drill replay first");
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
            && Count(tick, "HandleTransitionToFallbackCombatRoom(") == 0,
            "client replay does not invoke the original drill transition or waves");
    }

    private static EtgMultiplayerPlugin NewPlugin(bool client)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        EtgMultiplayerPlugin.Broadcasts.Clear();
        plugin.sessionStarted = true;
        plugin.IsClient = client;
        plugin.CheckpointLocalBlocked = false;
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
        int sourceX, int sourceY, int targetX, int targetY, int width, int height)
    {
        return new DrillRoomEvent {
            Operation = operation, Sequence = sequence,
            SourceX = sourceX, SourceY = sourceY, TargetX = targetX, TargetY = targetY,
            Width = width, Height = height
        };
    }

    private static RoomHandler Room(int x, int y, int width, int height)
    {
        RoomHandler room = new RoomHandler();
        room.area.basePosition = new IntVector2(x, y);
        room.area.dimensions = new IntVector2(width, height);
        return room;
    }

    private static void AddRoom(DungeonData data, int x, int y, int width, int height)
    {
        data.rooms.Add(Room(x, y, width, height));
    }

    private static void Send(EtgMultiplayerPlugin plugin, DrillRoomEvent value)
    {
        byte[] packet = DrillRoomWire.Build(value, 200);
        if (!DrillRoomWire.Valid(packet, 200)) throw new InvalidOperationException("invalid fixture packet");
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
            | BindingFlags.Public);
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

    private sealed class CallbackEnumerator : IEnumerator
    {
        private readonly Action callback;
        private bool moved;

        public CallbackEnumerator(Action callback) { this.callback = callback; }
        public object Current { get { return null; } }

        public bool MoveNext()
        {
            if (moved) return false;
            moved = true;
            callback();
            return true;
        }

        public void Reset() { moved = false; }
    }
}
