using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // The boundary is LoopDungeonGenerator output, BEFORE DungeonData.Apply mutates
    // rooms and unloads their prototypes. Clients never run a competing builder.
    public partial class EtgMultiplayerPlugin
    {
        private const string DungeonLayoutKey = "DL:1";
        private readonly HostDungeonLayoutSnapshotCore hostLayoutSnapshot = new HostDungeonLayoutSnapshotCore();
        private readonly EtgMultiplayerHostDungeonLayoutStampCore hostLayoutStamp =
            new EtgMultiplayerHostDungeonLayoutStampCore();
        private long dungeonLayoutsCaptured, dungeonLayoutsReplayed;

        private sealed class HostDungeonLayoutSnapshotCore
        {
            private byte[] hostDungeonLayout;

            internal bool HasSnapshot { get { return hostDungeonLayout != null; } }

            internal void VerifyAndCapture(byte[] snapshot, DungeonData decoded, FloorDescriptor floor, string flow)
            {
                byte[] roundtrip = DungeonLayoutCodec.Encode(decoded, floor.epoch, floor.generation,
                    floor.seed, floor.scene, flow);
                if (!DungeonLayoutCodec.EqualBytes(snapshot, roundtrip))
                    throw new InvalidDataException("Dungeon layout roundtrip differs.");
                // Encode returns a fresh buffer: retain the verified bytes without sharing the caller's array.
                hostDungeonLayout = roundtrip;
            }

            internal string EncodeForPublication() { return Convert.ToBase64String(hostDungeonLayout); }
            internal void Clear() { hostDungeonLayout = null; }
        }

        private void InstallDungeonLayoutHooks(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(typeof(LoopDungeonGenerator), "GenerateDungeonLayoutDeferred");
            if (target == null) throw new MissingMethodException("LoopDungeonGenerator.GenerateDungeonLayoutDeferred");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "UseHostDungeonLayout"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CaptureDungeonLayout"));
        }

        private bool OwnsDungeonLayout(LoopDungeonGenerator generator)
        {
            if (!sessionStarted || currentFloorDescriptor == null) return false;
            Dungeon prefab = GameManager.Instance.BestGenerationDungeonPrefab;
            if (prefab == null || prefab.LevelOverrideType == GameManager.LevelOverrideState.FOYER) return false;
            int seed = (int)AccessTools.Field(typeof(LoopDungeonGenerator), "m_lastAssignedSeed").GetValue(generator);
            return seed == currentFloorDescriptor.seed;
        }

        public static bool UseHostDungeonLayout(LoopDungeonGenerator __instance, ref IEnumerable __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.IsClient || !p.OwnsDungeonLayout(__instance)) return true;
            __result = p.ReplayDungeonLayout(__instance);
            return false;
        }

        public static void CaptureDungeonLayout(LoopDungeonGenerator __instance, ref IEnumerable __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || p.IsClient || !p.OwnsDungeonLayout(__instance)) return;
            __result = p.RecordDungeonLayout(__instance, __result);
        }

        private IEnumerable RecordDungeonLayout(LoopDungeonGenerator generator, IEnumerable original)
        {
            FloorDescriptor floor = currentFloorDescriptor;
            IEnumerator tracker = original.GetEnumerator();
            try { while (tracker.MoveNext()) yield return tracker.Current; }
            finally
            {
                IDisposable disposable = tracker as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
            if (floor != currentFloorDescriptor || !OwnsDungeonLayout(generator)) yield break;
            string flow = ((DungeonFlow)AccessTools.Field(typeof(LoopDungeonGenerator), "m_assignedFlow")
                .GetValue(generator)).name;
            byte[] snapshot = DungeonLayoutCodec.Encode(generator.DeferredGeneratedData,
                floor.epoch, floor.generation, floor.seed, floor.scene, flow);
            // Exercise reconstruction on the authority too, without replacing its native
            // layout. Missing references must fail before any client receives a snapshot.
            DungeonData check = DungeonLayoutCodec.Decode(snapshot, floor.epoch, floor.generation,
                floor.seed, floor.scene, false);
            hostLayoutSnapshot.VerifyAndCapture(snapshot, check, floor, flow);
            hostLayoutStamp.Capture(floor.generation, floor.epoch, floor.seed);
            dungeonLayoutsCaptured++;
            LogBoth("DUNGEON-LAYOUT CAPTURE floor=" + floor.generation + " seed=" + floor.seed
                + " rooms=" + check.rooms.Count + " bytes=" + snapshot.Length
                + " sha=" + BitConverter.ToString(ComputeGenAuthSha256(snapshot)).Replace("-", ""));
        }

        private IEnumerable ReplayDungeonLayout(LoopDungeonGenerator generator)
        {
            FloorDescriptor floor = currentFloorDescriptor;
            string encoded;
            if (!ClientGenAuthorityReadyForFloor(floor.generation)
                || !clientGenAuthority.TryGetValue(DungeonLayoutKey, out encoded))
                throw new InvalidDataException("Host dungeon layout is required; local generation refused.");
            byte[] snapshot = Convert.FromBase64String(encoded);
            generator.DeferredGeneratedData = DungeonLayoutCodec.Decode(snapshot, floor.epoch,
                floor.generation, floor.seed, floor.scene, true);
            dungeonLayoutsReplayed++;
            LogBoth("DUNGEON-LAYOUT REPLAY floor=" + floor.generation + " seed=" + floor.seed
                + " rooms=" + generator.DeferredGeneratedData.rooms.Count
                + " sha=" + BitConverter.ToString(ComputeGenAuthSha256(snapshot)).Replace("-", "")
                + " localBuilder=skipped");
            yield break;
        }
    }

    // A bounded, versioned schema, not CLR object deserialization. Only these native
    // fields/types can be written. Cyclic room and exit references use table indices.
    public static partial class DungeonLayoutCodec
    {
        private const int Version = 1, MaxRooms = 4096, MaxExits = 32768, MaxCells = 4194304;
        public const int MaxBytes = 700000;
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo[] AreaFields = SelectFields(typeof(CellArea),
            "basePosition dimensions weightedOverlapMovementVector variableBorderSizeX variableBorderSizeY "
            + "IsProceduralRoom PrototypeRoomName PrototypeRoomCategory PrototypeRoomNormalSubcategory "
            + "PrototypeRoomSpecialSubcategory PrototypeRoomBossSubcategory PrototypeLostWoodsRoom borderDistance");
        private static readonly FieldInfo[] RoomFields = SelectFields(typeof(RoomHandler),
            "distanceFromEntrance IsLoopMember LoopIsUnidirectional LoopGuid opulence roomType CanReceiveCaps "
            + "ProceduralLockingType ShouldAttemptProceduralLock AttemptProceduralLockChance IsOnCriticalPath "
            + "DungeonWingID PrecludeTilemapDrawing DrawPrecludedCeilingTiles ForcePreventChannels "
            + "PreventMinimapUpdates OverrideVisibility PreventRevealEver forceTeleportersActive "
            + "CompletelyPreventLeaving PreventStandardRoomReward m_roomVisualType ForcePitfallForFliers "
            + "AdditionalRoomState");
        private static readonly FieldInfo[] ExitFields = SelectFields(typeof(RuntimeRoomExitData),
            "additionalExitLength jointedExit oneWayDoor isLockedDoor isCriticalPath isWarpWingStart forcedDoorType");

        private static FieldInfo[] SelectFields(Type type, string names)
        {
            string[] tokens = names.Split(' ');
            FieldInfo[] fields = new FieldInfo[tokens.Length];
            for (int i = 0; i < tokens.Length; i++)
            {
                fields[i] = type.GetField(tokens[i], Fields);
                if (fields[i] == null) throw new MissingFieldException(type.FullName, tokens[i]);
            }
            return fields;
        }

        public static bool EqualBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void Require(bool condition, string reason)
        { if (!condition) throw new InvalidDataException("Dungeon layout: " + reason); }

        private static int Count(BinaryReader r, int max)
        {
            int n = r.ReadInt32();
            Require(n >= 0 && n <= max, "invalid count " + n);
            return n;
        }

        private static string Text(BinaryReader r)
        {
            int n = Count(r, 4096);
            byte[] bytes = r.ReadBytes(n);
            Require(bytes.Length == n, "truncated string");
            return new UTF8Encoding(false, true).GetString(bytes);
        }

        private static void Text(BinaryWriter w, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            Require(bytes.Length <= 4096, "long string");
            w.Write(bytes.Length);
            w.Write(bytes);
        }

        private static float Number(BinaryReader r)
        {
            float value = r.ReadSingle();
            Require(!float.IsNaN(value) && !float.IsInfinity(value), "nonfinite number");
            return value;
        }

        private static void Scalars(BinaryWriter w, object value, FieldInfo[] fields)
        {
            foreach (FieldInfo field in fields)
            {
                object item = field.GetValue(value);
                Type t = field.FieldType;
                if (t == typeof(bool)) w.Write((bool)item);
                else if (t.IsEnum || t == typeof(int)) w.Write(Convert.ToInt32(item));
                else if (t == typeof(float)) w.Write((float)item);
                else if (t == typeof(string)) Text(w, (string)item);
                else if (t == typeof(Guid)) w.Write(((Guid)item).ToByteArray());
                else if (t == typeof(IntVector2)) { IntVector2 v = (IntVector2)item; w.Write(v.x); w.Write(v.y); }
                else if (t == typeof(Vector2)) { Vector2 v = (Vector2)item; w.Write(v.x); w.Write(v.y); }
                else throw new InvalidDataException("Unsupported layout scalar: " + field);
            }
        }

        private static void Scalars(BinaryReader r, object value, FieldInfo[] fields)
        {
            foreach (FieldInfo field in fields)
                field.SetValue(value, ReadScalar(r, field.FieldType));
        }

        private static int Ref<T>(List<T> list, T value) where T : class
        {
            if (value == null) return -1;
            int index = list.IndexOf(value);
            Require(index >= 0, "reference outside snapshot: " + typeof(T).Name);
            return index;
        }

        private static T Ref<T>(BinaryReader r, List<T> list) where T : class
        {
            int index = r.ReadInt32();
            Require(index >= -1 && index < list.Count, "reference out of bounds");
            return index < 0 ? null : list[index];
        }

        private static void Refs(BinaryWriter w, List<RoomHandler> all, List<RoomHandler> values)
        {
            w.Write(values == null ? -1 : values.Count);
            if (values != null) foreach (RoomHandler room in values) w.Write(Ref(all, room));
        }

        private static List<RoomHandler> Refs(BinaryReader r, List<RoomHandler> all)
        {
            int n = r.ReadInt32();
            Require(n >= -1 && n <= MaxRooms, "room reference count");
            if (n < 0) return null;
            List<RoomHandler> result = new List<RoomHandler>(n);
            for (int i = 0; i < n; i++) result.Add(Ref(r, all));
            return result;
        }

        private static string PrototypeKey(PrototypeDungeonRoom room)
        { return room == null ? "" : room.GUID + "\n" + room.name + "\n" + room.Width + "x" + room.Height; }

        private static List<PrototypeDungeonRoom> Prototypes(DungeonData data)
        {
            List<PrototypeDungeonRoom> result = new List<PrototypeDungeonRoom>();
            foreach (RoomHandler room in data.rooms)
                if (room.area.prototypeRoom != null && !result.Contains(room.area.prototypeRoom))
                    result.Add(room.area.prototypeRoom);
            return result;
        }

        public static byte[] Encode(DungeonData data, uint epoch, int floor, int seed, string scene, string flow)
        {
            Require(data != null && data.rooms != null, "no generated data");
            Require(data.rooms.Count > 0 && data.rooms.Count <= MaxRooms, "room count");
            Require(data.Width > 0 && data.Height > 0 && (long)data.Width * data.Height <= MaxCells, "grid size");
            List<PrototypeDungeonRoom> prototypes = Prototypes(data);
            List<RuntimeRoomExitData> exits = new List<RuntimeRoomExitData>();
            foreach (RoomHandler room in data.rooms)
                foreach (PrototypeRoomExit exit in room.area.instanceUsedExits)
                {
                    RuntimeRoomExitData runtime = room.area.exitToLocalDataMap[exit];
                    if (!exits.Contains(runtime)) exits.Add(runtime);
                }
            Require(exits.Count <= MaxExits, "too many exits");
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(stream))
            {
                w.Write(Version); w.Write(epoch); w.Write(floor); w.Write(seed); Text(w, scene); Text(w, flow);
                w.Write(data.Width); w.Write(data.Height);
                // CellData is freshly constructed here. Preserve the exact sparse allocation,
                // including nulls; allocating every cell changes native exterior processing.
                for (int x = 0; x < data.Width; x++)
                    for (int y = 0; y < data.Height; y += 8)
                    {
                        byte bits = 0;
                        for (int bit = 0; bit < 8 && y + bit < data.Height; bit++)
                            if (data.cellData[x][y + bit] != null) bits |= (byte)(1 << bit);
                        w.Write(bits);
                    }
                w.Write(prototypes.Count);
                foreach (PrototypeDungeonRoom proto in prototypes)
                {
                    Require(proto.MirrorSource == null, "mirrored prototype requires explicit support");
                    Text(w, PrototypeKey(proto));
                    w.Write(proto.exitData.exits.Count);
                    foreach (PrototypeRoomExit exit in proto.exitData.exits)
                    {
                        w.Write((int)exit.exitDirection); w.Write((int)exit.exitType); w.Write((int)exit.exitGroup);
                        w.Write(exit.containsDoor); w.Write(exit.exitLength);
                        Text(w, exit.specifiedDoor == null ? "" : exit.specifiedDoor.name);
                        w.Write(exit.containedCells.Count);
                        foreach (Vector2 cell in exit.containedCells) { w.Write(cell.x); w.Write(cell.y); }
                    }
                }
                w.Write(data.rooms.Count);
                foreach (RoomHandler room in data.rooms)
                {
                    Require(room.area.runtimePrototypeData == null && room.exitDefinitionsByExit == null
                        && room.hierarchyParent == null, "capture is after scene assembly");
                    w.Write(Ref(prototypes, room.area.prototypeRoom));
                    Scalars(w, room.area, AreaFields);
                    Scalars(w, room, RoomFields);
                    w.Write(room.area.proceduralCells == null ? -1 : room.area.proceduralCells.Count);
                    if (room.area.proceduralCells != null)
                        foreach (IntVector2 cell in room.area.proceduralCells) { w.Write(cell.x); w.Write(cell.y); }
                    w.Write(room.flowActionLine != null);
                    if (room.flowActionLine != null)
                    {
                        w.Write(room.flowActionLine.point1.x); w.Write(room.flowActionLine.point1.y);
                        w.Write(room.flowActionLine.point2.x); w.Write(room.flowActionLine.point2.y);
                    }
                    Require(room.OptionalDoorTopDecorable == null
                        || (room.area.prototypeRoom != null && room.OptionalDoorTopDecorable == room.area.prototypeRoom.doorTopDecorable),
                        "unknown door decoration");
                    w.Write(room.OptionalDoorTopDecorable != null);
                }
                w.Write(exits.Count);
                foreach (RuntimeRoomExitData exit in exits)
                {
                    int protoIndex = -1, exitIndex = -1;
                    for (int i = 0; i < prototypes.Count; i++)
                    {
                        int index = prototypes[i].exitData.exits.IndexOf(exit.referencedExit);
                        if (index < 0) continue;
                        protoIndex = i; exitIndex = index; break;
                    }
                    Require(protoIndex >= 0 && exit.warpWingPortal == null, "unknown or instantiated exit");
                    w.Write(protoIndex); w.Write(exitIndex);
                    Scalars(w, exit, ExitFields);
                    w.Write(Ref(exits, exit.linkedExit));
                }
                foreach (RoomHandler room in data.rooms)
                {
                    w.Write(Ref(data.rooms, room.parentRoom));
                    w.Write(Ref(data.rooms, room.injectionTarget));
                    w.Write(Ref(data.rooms, room.TargetPitfallRoom));
                    Refs(w, data.rooms, room.childRooms);
                    Refs(w, data.rooms, room.connectedRooms);
                    Refs(w, data.rooms, room.injectionFrameData);
                    Refs(w, data.rooms, room.DarkSoulsRoomResetDependencies);
                    w.Write(room.area.instanceUsedExits.Count);
                    foreach (PrototypeRoomExit exit in room.area.instanceUsedExits)
                    {
                        w.Write(Ref(exits, room.area.exitToLocalDataMap[exit]));
                        w.Write(Ref(data.rooms, room.connectedRoomsByExit[exit]));
                    }
                }
                w.Write(Ref(data.rooms, data.Entrance)); w.Write(Ref(data.rooms, data.Exit));
                w.Flush();
                Require(stream.Length <= MaxBytes, "snapshot too large");
                return stream.ToArray();
            }
        }

        public static bool HasHeader(byte[] bytes, uint epoch, int floor, int seed, string scene)
        {
            try
            {
                Require(bytes != null && bytes.Length <= MaxBytes, "payload size");
                using (BinaryReader r = new BinaryReader(new MemoryStream(bytes, false)))
                    return r.ReadInt32() == Version && r.ReadUInt32() == epoch && r.ReadInt32() == floor
                        && r.ReadInt32() == seed && Text(r) == scene;
            }
            catch (Exception) { return false; }
        }

        public static DungeonData Decode(byte[] bytes, uint epoch, int floor, int seed, string scene, bool loadFlow)
        {
            string failure;
            Require(ValidatePayload(bytes, epoch, floor, seed, scene, out failure), failure);
            UnityEngine.Random.State random = UnityEngine.Random.state;
            try { return DecodeCore(bytes, loadFlow); }
            finally { UnityEngine.Random.state = random; }
        }

        private static DungeonData DecodeCore(byte[] bytes, bool loadFlow)
        {
            using (BinaryReader r = new BinaryReader(new MemoryStream(bytes, false)))
            {
                r.ReadInt32(); r.ReadUInt32(); r.ReadInt32(); r.ReadInt32(); Text(r);
                string flow = Text(r);
                // Load the authority's flow to bring its referenced room assets into memory,
                // independently of the flow this client's local save would have selected.
                if (loadFlow && !string.IsNullOrEmpty(flow)) FlowDatabase.GetOrLoadByName(flow);
                // SelectBossRoom normally touches this lazy-loaded resource. Importing a
                // finished layout must load its tables without making a local boss choice.
                BossManager bossAssets = GameManager.Instance.BossManager;
                int width = Count(r, MaxCells), height = Count(r, MaxCells);
                Require(width > 0 && height > 0 && (long)width * height <= MaxCells, "grid size");
                CellData[][] cells = new CellData[width][];
                for (int x = 0; x < width; x++)
                {
                    cells[x] = new CellData[height];
                    for (int y = 0; y < height; y += 8)
                    {
                        byte bits = r.ReadByte();
                        for (int bit = 0; bit < 8 && y + bit < height; bit++)
                            if ((bits & (1 << bit)) != 0) cells[x][y + bit] = new CellData(x, y + bit);
                    }
                }
                Dictionary<string, PrototypeDungeonRoom> assets = new Dictionary<string, PrototypeDungeonRoom>();
                foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(typeof(PrototypeDungeonRoom)))
                {
                    PrototypeDungeonRoom proto = (PrototypeDungeonRoom)item;
                    if (proto.MirrorSource == null && !assets.ContainsKey(PrototypeKey(proto)))
                        assets.Add(PrototypeKey(proto), proto);
                }
                int prototypeCount = Count(r, MaxRooms);
                List<PrototypeDungeonRoom> prototypes = new List<PrototypeDungeonRoom>();
                for (int i = 0; i < prototypeCount; i++)
                {
                    string key = Text(r);
                    PrototypeDungeonRoom proto;
                    if (!assets.TryGetValue(key, out proto))
                    {
                        // Some rooms are standalone bundle assets rather than flow references.
                        string[] parts = key.Split('\n');
                        if (parts.Length == 3)
                        {
                            Dictionary<string, AssetBundle> bundles = (Dictionary<string, AssetBundle>)
                                typeof(ResourceManager).GetField("LoadedBundles", BindingFlags.Static | BindingFlags.NonPublic)
                                .GetValue(null);
                            foreach (AssetBundle bundle in bundles.Values)
                            {
                                if (bundle == null || bundle.isStreamedSceneAssetBundle) continue;
                                PrototypeDungeonRoom candidate = bundle.LoadAsset<PrototypeDungeonRoom>(parts[1]);
                                if (candidate != null && PrototypeKey(candidate) == key) { proto = candidate; break; }
                            }
                        }
                    }
                    Require(proto != null, "missing prototype " + key);
                    int exitCount = Count(r, MaxExits);
                    Require(proto.exitData != null && proto.exitData.exits.Count == exitCount, "prototype exits differ");
                    for (int e = 0; e < exitCount; e++)
                    {
                        PrototypeRoomExit exit = proto.exitData.exits[e];
                        Require(r.ReadInt32() == (int)exit.exitDirection && r.ReadInt32() == (int)exit.exitType
                            && r.ReadInt32() == (int)exit.exitGroup && r.ReadBoolean() == exit.containsDoor,
                            "prototype exit definition differs");
                        int length = r.ReadInt32();
                        Require(length >= 0 && length <= 8192, "exit length");
                        Require(Text(r) == (exit.specifiedDoor == null ? "" : exit.specifiedDoor.name), "exit door differs");
                        int n = Count(r, 4096);
                        Require(n == exit.containedCells.Count, "exit cells differ");
                        foreach (Vector2 cell in exit.containedCells)
                            Require(Number(r) == cell.x && Number(r) == cell.y, "exit position differs");
                        // Native GetExitOrigin/GetHalfExitAttachPoint mutates this asset field.
                        // The client skipped that builder and must receive its resolved value.
                        exit.exitLength = length;
                    }
                    prototypes.Add(proto);
                }
                int roomCount = Count(r, MaxRooms);
                Require(roomCount > 0, "empty room list");
                List<RoomHandler> rooms = new List<RoomHandler>(roomCount);
                for (int i = 0; i < roomCount; i++)
                {
                    PrototypeDungeonRoom proto = Ref(r, prototypes);
                    CellArea area = new CellArea(IntVector2.Zero, IntVector2.One);
                    area.prototypeRoom = proto;
                    Scalars(r, area, AreaFields);
                    Require(area.basePosition.x >= 0 && area.basePosition.y >= 0
                        && area.dimensions.x > 0 && area.dimensions.y > 0
                        && (long)area.basePosition.x + area.dimensions.x < width
                        && (long)area.basePosition.y + area.dimensions.y < height, "room outside grid");
                    RoomHandler room = new RoomHandler(area);
                    Scalars(r, room, RoomFields);
                    int cellCount = r.ReadInt32();
                    Require(cellCount >= -1 && cellCount <= MaxCells, "procedural cells");
                    if (cellCount >= 0)
                    {
                        area.proceduralCells = new List<IntVector2>(cellCount);
                        for (int c = 0; c < cellCount; c++)
                        {
                            IntVector2 cell = new IntVector2(r.ReadInt32(), r.ReadInt32());
                            Require(cell.x >= 0 && cell.y >= 0 && cell.x <= area.dimensions.x
                                && cell.y <= area.dimensions.y, "procedural cell outside room");
                            area.proceduralCells.Add(cell);
                        }
                    }
                    if (r.ReadBoolean()) room.flowActionLine = new FlowActionLine(
                        new Vector2(Number(r), Number(r)), new Vector2(Number(r), Number(r)));
                    if (r.ReadBoolean())
                    {
                        Require(proto != null && proto.doorTopDecorable != null, "missing door decoration");
                        room.OptionalDoorTopDecorable = proto.doorTopDecorable;
                    }
                    rooms.Add(room);
                }
                int count = Count(r, MaxExits);
                List<RuntimeRoomExitData> exits = new List<RuntimeRoomExitData>(count);
                int[] links = new int[count];
                for (int i = 0; i < count; i++)
                {
                    PrototypeDungeonRoom proto = Ref(r, prototypes);
                    Require(proto != null, "missing exit prototype");
                    PrototypeRoomExit exit = Ref(r, proto.exitData.exits);
                    Require(exit != null, "missing exit");
                    RuntimeRoomExitData runtime = new RuntimeRoomExitData(exit);
                    Scalars(r, runtime, ExitFields);
                    links[i] = r.ReadInt32();
                    Require(links[i] >= -1 && links[i] < count, "exit link");
                    exits.Add(runtime);
                }
                for (int i = 0; i < count; i++)
                    exits[i].linkedExit = links[i] < 0 ? null : exits[links[i]];
                foreach (RoomHandler room in rooms)
                {
                    room.parentRoom = Ref(r, rooms); room.injectionTarget = Ref(r, rooms);
                    room.TargetPitfallRoom = Ref(r, rooms);
                    room.childRooms = Refs(r, rooms); room.connectedRooms = Refs(r, rooms);
                    room.injectionFrameData = Refs(r, rooms); room.DarkSoulsRoomResetDependencies = Refs(r, rooms);
                    Require(room.childRooms != null && room.connectedRooms != null, "null connectivity");
                    int n = Count(r, MaxExits);
                    for (int i = 0; i < n; i++)
                    {
                        RuntimeRoomExitData exit = Ref(r, exits);
                        RoomHandler other = Ref(r, rooms);
                        Require(exit != null && other != null && room.area.prototypeRoom != null
                            && room.area.prototypeRoom.exitData.exits.Contains(exit.referencedExit)
                            && room.connectedRooms.Contains(other), "invalid connection");
                        room.area.instanceUsedExits.Add(exit.referencedExit);
                        room.area.exitToLocalDataMap.Add(exit.referencedExit, exit);
                        room.connectedRoomsByExit.Add(exit.referencedExit, other);
                    }
                }
                DungeonData data = new DungeonData(cells);
                data.InitializeCoreData(rooms);
                data.Entrance = Ref(r, rooms); data.Exit = Ref(r, rooms);
                Require(data.Entrance != null && data.Exit != null, "missing entrance/exit");
                Require(r.BaseStream.Position == r.BaseStream.Length, "trailing data");
                GC.KeepAlive(bossAssets);
                return data;
            }
        }
    }
}
