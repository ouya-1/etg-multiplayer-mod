using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public static partial class DungeonLayoutCodec
    {
        private const int MaxAllocatedCells = 262144;

        private static bool Boolean(BinaryReader r)
        {
            byte value = r.ReadByte();
            Require(value <= 1, "boolean");
            return value != 0;
        }

        private static void Remaining(BinaryReader r, long count, int size)
        {
            Require(count >= 0 && count * size <= r.BaseStream.Length - r.BaseStream.Position, "truncated collection");
        }

        private static int Index(BinaryReader r, int count, bool nullable = true)
        {
            int index = r.ReadInt32();
            Require(index >= (nullable ? -1 : 0) && index < count, "reference out of bounds");
            return index;
        }

        private static object ReadScalar(BinaryReader r, Type t)
        {
            if (t == typeof(bool)) return Boolean(r);
            if (t.IsEnum)
            {
                int value = r.ReadInt32();
                Require(t.IsDefined(typeof(FlagsAttribute), false) || Enum.IsDefined(t, value), "unknown enum");
                return Enum.ToObject(t, value);
            }
            if (t == typeof(int)) return r.ReadInt32();
            if (t == typeof(float)) return Number(r);
            if (t == typeof(string)) return Text(r);
            if (t == typeof(Guid)) { Remaining(r, 16, 1); return new Guid(r.ReadBytes(16)); }
            if (t == typeof(IntVector2)) return new IntVector2(r.ReadInt32(), r.ReadInt32());
            if (t == typeof(Vector2)) return new Vector2(Number(r), Number(r));
            throw new InvalidDataException("Unsupported layout scalar: " + t);
        }

        // This pass uses only wire values. No Unity assets, RoomHandlers, CellData,
        // random state or prototype mutations are touched until the entire payload passes.
        public static bool ValidatePayload(byte[] bytes, uint epoch, int floor, int seed, string scene, out string failure)
        {
            failure = null;
            try
            {
                Require(HasHeader(bytes, epoch, floor, seed, scene), "wrong version, session, floor, seed or scene");
                using (BinaryReader r = new BinaryReader(new MemoryStream(bytes, false)))
                {
                    r.ReadInt32(); r.ReadUInt32(); r.ReadInt32(); r.ReadInt32(); Text(r); Text(r);
                    int width = Count(r, MaxCells), height = Count(r, MaxCells);
                    Require(width > 0 && height > 0 && (long)width * height <= MaxCells, "grid size");
                    Remaining(r, (long)width * ((height + 7) / 8), 1);
                    int allocated = 0;
                    for (int x = 0; x < width; x++)
                        for (int y = 0; y < height; y += 8)
                        {
                            int bits = r.ReadByte(), valid = Math.Min(8, height - y);
                            Require((bits >> valid) == 0, "nonzero bitmap padding");
                            for (int bit = 0; bit < valid; bit++) allocated += (bits >> bit) & 1;
                        }
                    Require(allocated > 0 && allocated <= MaxAllocatedCells, "allocated cell budget");
                    int prototypeCount = Count(r, MaxRooms);
                    Remaining(r, prototypeCount, 8);
                    int[] prototypeExits = new int[prototypeCount];
                    int totalExits = 0;
                    HashSet<string> prototypeKeys = new HashSet<string>(StringComparer.Ordinal);
                    for (int p = 0; p < prototypeCount; p++)
                    {
                        string key = Text(r);
                        Require(!string.IsNullOrEmpty(key) && prototypeKeys.Add(key), "ambiguous prototype identity");
                        int exits = prototypeExits[p] = Count(r, MaxExits);
                        totalExits += exits;
                        Require(totalExits <= MaxExits, "prototype exit budget");
                        Remaining(r, exits, 25);
                        for (int e = 0; e < exits; e++)
                        {
                            r.ReadInt32(); r.ReadInt32(); r.ReadInt32(); Boolean(r);
                            int length = r.ReadInt32();
                            Require(length >= 0 && length <= 8192, "exit length");
                            Text(r);
                            int cells = Count(r, 4096);
                            Remaining(r, cells, 8);
                            for (int c = 0; c < cells; c++) { Number(r); Number(r); }
                        }
                    }
                    int roomCount = Count(r, MaxRooms);
                    Require(roomCount > 0, "empty room list");
                    Remaining(r, roomCount, 32);
                    for (int i = 0; i < roomCount; i++)
                    {
                        Index(r, prototypeCount);
                        IntVector2 position = IntVector2.Zero, dimensions = IntVector2.Zero;
                        foreach (FieldInfo field in AreaFields)
                        {
                            object value = ReadScalar(r, field.FieldType);
                            if (field.Name == "basePosition") position = (IntVector2)value;
                            if (field.Name == "dimensions") dimensions = (IntVector2)value;
                        }
                        Require(position.x >= 0 && position.y >= 0 && dimensions.x > 0 && dimensions.y > 0
                            && (long)position.x + dimensions.x < width && (long)position.y + dimensions.y < height,
                            "room outside grid");
                        foreach (FieldInfo field in RoomFields) ReadScalar(r, field.FieldType);
                        int cells = r.ReadInt32();
                        Require(cells >= -1 && cells <= MaxAllocatedCells, "procedural cell budget");
                        Remaining(r, Math.Max(0, cells), 8);
                        for (int c = 0; c < cells; c++)
                        {
                            int x = r.ReadInt32(), y = r.ReadInt32();
                            Require(x >= 0 && y >= 0 && x <= dimensions.x && y <= dimensions.y,
                                "procedural cell outside room");
                        }
                        if (Boolean(r)) { Number(r); Number(r); Number(r); Number(r); }
                        Boolean(r);
                    }
                    int exitCount = Count(r, MaxExits);
                    Remaining(r, exitCount, 12);
                    for (int i = 0; i < exitCount; i++)
                    {
                        int prototype = Index(r, prototypeCount, false);
                        Index(r, prototypeExits[prototype], false);
                        foreach (FieldInfo field in ExitFields) ReadScalar(r, field.FieldType);
                        Index(r, exitCount);
                    }
                    for (int i = 0; i < roomCount; i++)
                    {
                        Index(r, roomCount); Index(r, roomCount); Index(r, roomCount);
                        for (int list = 0; list < 4; list++)
                        {
                            int count = r.ReadInt32();
                            Require(count >= (list < 2 ? 0 : -1) && count <= MaxRooms, "room reference count");
                            Remaining(r, Math.Max(0, count), 4);
                            for (int j = 0; j < count; j++) Index(r, roomCount);
                        }
                        int used = Count(r, MaxExits);
                        Remaining(r, used, 8);
                        HashSet<int> unique = new HashSet<int>();
                        for (int j = 0; j < used; j++)
                        {
                            Require(unique.Add(Index(r, exitCount, false)), "duplicate room exit");
                            Index(r, roomCount, false);
                        }
                    }
                    Index(r, roomCount, false); Index(r, roomCount, false);
                    Require(r.BaseStream.Position == r.BaseStream.Length, "trailing data");
                }
                return true;
            }
            catch (Exception e) { failure = e.Message; return false; }
        }
    }
}
