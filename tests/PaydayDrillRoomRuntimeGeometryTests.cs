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

    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Expected product source directory");
        sourceDirectory = Path.GetFullPath(args[0]);
        Console.WriteLine("SCOPE direct-clr=EtgMultiplayerDrillRooms.cs,EtgMultiplayerDrillRoomWire.cs"
            + " integration=exact-source-text fakes=Unity,Chest,Drill,Dungeon,Harmony"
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
            HostTransition();
            HostShapeFilter();
            ClientOrdering();
            ClientDropOrigin();
            ClientChestBinding();
            ClientChestState();
            ClientParents();
            ClientDaisRoundTrip();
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
        DrillChestFlags flags = DrillChestFlags.SourceParent | DrillChestFlags.SourceRegistered
            | DrillChestFlags.Locked | DrillChestFlags.PreventFuse | DrillChestFlags.Invulnerable;
        DrillRoomEvent value = new DrillRoomEvent {
            Operation = DrillRoomOperation.Duplicate, Sequence = 7,
            SourceX = 100, SourceY = 80, TargetX = 130, TargetY = 90,
            Width = 11, Height = 9, ChestId = 41,
            ChestX = 12.5f, ChestY = -3.25f, ChestZ = 1.75f, ChestFlags = flags
        };
        byte[] packet = DrillRoomWire.Build(value, EtgMultiplayerPlugin.ProtocolRevision);
        Check(DrillRoomWire.Size == 52 && packet.Length == 52, "wire is exactly 52 bytes");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "wire magic");
        Check(packet[4] == 0xF8 && packet[5] == 1 && packet[6] == (byte)flags && packet[7] == 204,
            "wire opcode/operation/flags/revision layout");
        Check(BitConverter.ToInt32(packet, 36) == 41
            && BitConverter.ToSingle(packet, 40) == 12.5f
            && BitConverter.ToSingle(packet, 44) == -3.25f
            && BitConverter.ToSingle(packet, 48) == 1.75f,
            "chest id and xyz occupy bytes 36/40/44/48");
        Check(DrillRoomWire.Valid(packet, 204), "built packet crosses the single wire validator");
        DrillRoomEvent read = DrillRoomWire.Read(packet);
        Check(read.Operation == DrillRoomOperation.Duplicate && read.Sequence == 7
            && read.SourceX == 100 && read.SourceY == 80 && read.TargetX == 130 && read.TargetY == 90
            && read.Width == 11 && read.Height == 9 && read.ChestId == 41
            && read.ChestX == 12.5f && read.ChestY == -3.25f && read.ChestZ == 1.75f
            && read.ChestFlags == flags,
            "wire typed read preserves every room and chest field");
        Check((byte)DrillRoomOperation.Duplicate == 1 && (byte)DrillRoomOperation.Fallback == 2
            && (byte)DrillRoomOperation.Expand == 3 && (byte)DrillRoomOperation.Shrink == 4
            && (byte)DrillRoomOperation.ChestState == 5,
            "operation enum values are 1..5");

        Check(!DrillRoomWire.Valid(null, 204), "null rejected");
        Check(!DrillRoomWire.Valid(packet.Take(51).ToArray(), 204), "short packet rejected");
        Check(!DrillRoomWire.Valid(packet.Concat(new byte[] { 0 }).ToArray(), 204), "long packet rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[4] = 0xF7), 204), "wrong opcode rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[5] = 0), 204), "operation 0 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[5] = 6), 204), "operation 6 rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[6] |= 3), 204),
            "conflicting parent bits rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => p[7] = 203), 204), "revision mismatch rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 8, 0u)), 204), "zero sequence rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 12, -1)), 204), "negative source X rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 28, 0)), 204), "zero width rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 32, 1025)), 204), "oversize height rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => Put(p, 36, 0)), 204), "zero chest id rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 40, float.NaN)), 204),
            "NaN chest X rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 44, float.PositiveInfinity)), 204),
            "infinite chest Y rejected");
        Check(!DrillRoomWire.Valid(Mutate(packet, p => PutFloat(p, 48, float.NegativeInfinity)), 204),
            "infinite chest Z rejected");
        Check(DrillRoomWire.Valid(Mutate(packet, p => Put(p, 12, 0)), 204),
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
                Check(EtgMultiplayerPlugin.Broadcasts.Count == 0,
                    "no host packet exists before native creation");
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
        Check(!ReferenceEquals(wrapped, original), "host transition factory result is wrapped");
        Check(wrapped.MoveNext(), "first wrapped MoveNext steps the original enumerator");
        Check(Read(plugin, "activeDrillTransition") == null, "host scope is restored after MoveNext");
        Check(((IDictionary)Read(plugin, "drillHostRooms")).Count == 1,
            "creation postfix records the host room immediately");
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 1,
            "first creation sends one packet and an unchanged first MoveNext adds none");

        DrillRoomEvent? created = Broadcast(0);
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
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 2, "moved true step adds one chest-state packet");
        DrillRoomEvent? moved = Broadcast(1);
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
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 3, "changed false step still publishes one packet");
        DrillRoomEvent? unlocked = Broadcast(2);
        Check(unlocked.HasValue && unlocked.Value.Operation == DrillRoomOperation.ChestState
            && unlocked.Value.Sequence == 3 && (unlocked.Value.ChestFlags & DrillChestFlags.Locked) == 0
            && (unlocked.Value.ChestFlags & DrillChestFlags.InTarget) != 0,
            "false completion publishes the unlocked target state");
        Check(chest.ForceUnlockCalls == 1 && !chest.IsLocked
            && chest.OpenCalls == 0 && chest.DoEffectCalls == 0,
            "host completion unlocks without Open or DoEffect");
        Check(!wrapped.MoveNext() && EtgMultiplayerPlugin.Broadcasts.Count == 3,
            "an unchanged false epilogue does not send a duplicate packet");
        IDictionary hostRooms = (IDictionary)Read(plugin, "drillHostRooms");
        object hostContext = hostRooms.Contains(target) ? hostRooms[target] : null;
        object latest = hostContext == null ? null : Read(hostContext, "LastChestState");
        Check(latest is DrillRoomEvent && ((DrillRoomEvent)latest).Sequence == 3,
            "host context retains the last observed chest packet");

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
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 2,
            "nested scope publishes one creation packet per room");
        Check(Broadcast(0).HasValue && Broadcast(0).Value.ChestId == 43
            && Broadcast(1).HasValue && Broadcast(1).Value.ChestId == 42,
            "nested packets retain each scope's authored chest id");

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
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 1, "shape ignores another drill item");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, Room(0, 0, 1, 1), expand);
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 1, "shape ignores an unscoped room");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, target, expand);
        DrillRoomEvent? expanded = Broadcast(1);
        Check(EtgMultiplayerPlugin.Broadcasts.Count == 2 && expanded.HasValue
            && expanded.Value.Operation == DrillRoomOperation.Expand
            && expanded.Value.ChestId == 51 && expanded.Value.Width == 12 && expanded.Value.Height == 9,
            "host expand publishes its chest state and distinct target dimensions");
        EtgMultiplayerPlugin.DrillRoomShapePostfix(item, target, shrink);
        DrillRoomEvent? shrunk = Broadcast(2);
        Check(shrunk.HasValue && shrunk.Value.Operation == DrillRoomOperation.Shrink
            && shrunk.Value.Sequence == 3 && shrunk.Value.ChestId == 51,
            "host shrink publishes the next chest sequence");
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

        Check(Count(protocol, "public const byte Revision = 204;") == 1,
            "wire revision is exactly 204");
        Check(Count(mod, "private const uint Magic = 0x4D475445;") == 1,
            "fake wire magic matches the product's exact constant");
        Check(Count(mod, "public const string PluginVersion = \"0.204.0\";") == 1,
            "plugin version is exactly 0.204.0");
        Check(Count(mod, "else if (type == DrillRoomWire.Message) { if (IsClient) HandleDrillRoomEvent(data); }") == 1,
            "packet dispatch routes only clients to typed handling");
        Check(Count(mod, "case DrillRoomWire.Message:\n                    return DrillRoomWire.Valid(data, ProtocolRevision);") == 1,
            "[source-text] IsCompletePacket delegates drill packets to DrillRoomWire.Valid");
        Check(Count(drill, "DrillInitializeDestination(") >= 1
            && Count(drill, "DrillDestinationOrigin(") == 0,
            "the ref-vector destination injector replaced the obsolete value-return helper");
        Check(Count(wire, "public const int Size = 52;") == 1
            && Count(wire, "ChestState = 5") == 1,
            "product wire size source is 52 bytes");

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
        Check(tick != null && Count(tick, "StaticReferenceManager.AllChests") == 1
            && Count(tick, "EnvironmentId(EnvironmentChest, candidate) == value.ChestId") == 1,
            "client resolves exactly one authored chest from the original environment id");
    }

    private static EtgMultiplayerPlugin NewPlugin(bool client)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        EtgMultiplayerPlugin.Broadcasts.Clear();
        StaticReferenceManager.AllChests.Clear();
        PathBlocker.Reset();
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
        chest.transform.position = position;
        chest.transform.parent = parent;
        StaticReferenceManager.AllChests.Add(chest);
        return chest;
    }

    private static void Send(EtgMultiplayerPlugin plugin, DrillRoomEvent value)
    {
        byte[] packet = DrillRoomWire.Build(value, 204);
        if (!DrillRoomWire.Valid(packet, 204)) throw new InvalidOperationException("invalid fixture packet");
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

    private static DrillRoomEvent? Broadcast(int index)
    {
        if (index < 0 || index >= EtgMultiplayerPlugin.Broadcasts.Count) return null;
        return DrillRoomWire.Read(EtgMultiplayerPlugin.Broadcasts[index]);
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

    private static void PutFloat(byte[] packet, int offset, float value)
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

    private sealed class StepEnumerator : IEnumerator
    {
        private readonly Action[] actions;
        private readonly bool[] results;
        private int next;

        public StepEnumerator(Action[] actions, bool[] results)
        {
            this.actions = actions;
            this.results = results;
        }

        public object Current { get { return null; } }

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
