using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using RoomCategory = PrototypeDungeonRoom.RoomCategory;

public class PrototypeDungeonRoom
{
    public enum RoomCategory { CONNECTOR, HUB, NORMAL, BOSS, REWARD, SPECIAL, SECRET, ENTRANCE, EXIT }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    }

    public sealed class CellArea
    {
        public IntVector2 basePosition, dimensions;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    }

    public sealed class RoomHandler
    {
        public readonly CellArea area = new CellArea();
        public string name;
        public string GetRoomName() { return name; }
    }

    public sealed class DungeonData
    {
        public List<RoomHandler> rooms = new List<RoomHandler>();
    }
}

namespace EtgMultiplayer
{
    public sealed class LayoutHashDungeon
    {
        public Dungeonator.DungeonData data = new Dungeonator.DungeonData();
        public int id = 1;
        public int GetInstanceID() { return id; }
    }

    public sealed class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public readonly LayoutHashDungeon Dungeon = new LayoutHashDungeon();
        public bool IsLoadingLevel, IsFoyer;
    }

    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private static uint benchmarkResult;

        private static void Check(bool pass, string name)
        {
            checks++;
            if (!pass) { failures++; Console.WriteLine("FAIL " + name); }
        }

        private static Dungeonator.RoomHandler Room(int horizontal, int vertical, int width, int height,
            RoomCategory category, string name)
        {
            Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
            room.area.basePosition = new Dungeonator.IntVector2(horizontal, vertical);
            room.area.dimensions = new Dungeonator.IntVector2(width, height);
            room.area.PrototypeRoomCategory = category;
            room.name = name;
            return room;
        }

        private static uint LegacyHash()
        {
            Dungeonator.DungeonData data = GameManager.Instance.Dungeon.data;
            List<string> rooms = new List<string>();
            foreach (Dungeonator.RoomHandler room in data.rooms)
                rooms.Add(room.area.basePosition.x + "," + room.area.basePosition.y + ","
                    + room.area.dimensions.x + "," + room.area.dimensions.y + ","
                    + room.area.PrototypeRoomCategory + "," + room.GetRoomName());
            rooms.Sort(StringComparer.Ordinal);
            uint hash = 2166136261;
            foreach (byte value in Encoding.UTF8.GetBytes(string.Join("|", rooms.ToArray())))
                hash = unchecked((hash ^ value) * 16777619);
            return hash == 0 ? 1u : hash;
        }

        private static void Equivalent(string name)
        {
            Check(CheckpointLayoutHash() == LegacyHash(), name);
        }

        public static int Main()
        {
            List<Dungeonator.RoomHandler> rooms = GameManager.Instance.Dungeon.data.rooms;
            Equivalent("empty layout preserves FNV seed");
            Check(CheckpointLayoutHash() == 2166136261u, "empty seed is unchanged");
            rooms.Add(Room(9, -2, 12, 15, RoomCategory.ENTRANCE, "Gungeon Entrance"));
            Equivalent("single room has no leading or trailing separator");
            rooms.Add(Room(10, -10, 8, 4, RoomCategory.NORMAL, "房間|，\u00e9\u03a9\ud83d\ude80"));
            rooms.Add(Room(-1, int.MinValue, int.MaxValue, 1, (RoomCategory)99, null));
            rooms.Add(Room(0, 0, 0, 0, RoomCategory.SECRET, ""));
            rooms.Add(Room(11, 1, 1, 1, RoomCategory.BOSS, "lone\ud800 high\udfff low\0end"));
            rooms.Add(Room(10, -10, 8, 4, RoomCategory.NORMAL, "房間|，\u00e9\u03a9\ud83d\ude80"));
            Equivalent("UTF8 fallback null empty duplicate and embedded delimiters");
            uint ordered = CheckpointLayoutHash();
            rooms.Reverse();
            Check(CheckpointLayoutHash() == ordered, "input order does not change ordinal canonical hash");
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                foreach (string name in new string[] { "en-US", "de-DE", "ar-EG", "zh-CN" })
                {
                    System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(name);
                    Equivalent("current culture " + name);
                }
                CultureInfo custom = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                custom.NumberFormat.NegativeSign = "negative:";
                System.Threading.Thread.CurrentThread.CurrentCulture = custom;
                Equivalent("multi-character current-culture negative sign");
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = original; }
            rooms[0].name = new string('界', 10000) + "\ud800";
            Equivalent("longest room buffer covers multibyte and fallback bytes");
            rooms[0].area.basePosition = new Dungeonator.IntVector2(127, 2048);
            rooms[0].area.dimensions = new Dungeonator.IntVector2(43, 31);
            rooms[0].area.PrototypeRoomCategory = RoomCategory.EXIT;
            Equivalent("same-count room mutation is observed without caching");
            rooms.RemoveAt(0);
            Equivalent("room removal recomputes layout");
            Random random = new Random(695);
            for (int sample = 0; sample < 150; sample++)
            {
                rooms.Clear();
                int count = random.Next(0, 40);
                for (int roomIndex = 0; roomIndex < count; roomIndex++)
                    rooms.Add(Room(random.Next(-100, 1000), random.Next(-100, 1000), random.Next(1, 100),
                        random.Next(1, 100), (RoomCategory)random.Next(0, 9),
                        "Room_" + random.Next(0, 30) + (roomIndex % 3 == 0 ? "|\ud83d\ude80" : "")));
                Equivalent("randomized canonical sample " + sample);
            }
            rooms.Clear();
            for (int roomIndex = 0; roomIndex < 23; roomIndex++)
                rooms.Add(Room(20 * roomIndex, 50 + roomIndex, 20, 15, RoomCategory.NORMAL,
                    "Castle_Normal_Room_" + roomIndex));
            MethodInfo counter = typeof(System.GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static);
            if (counter != null)
            {
                Func<long> read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
                for (int iteration = 0; iteration < 100; iteration++)
                {
                    benchmarkResult = LegacyHash();
                    benchmarkResult = CheckpointLayoutHash();
                }
                long before = read();
                for (int iteration = 0; iteration < 1000; iteration++) benchmarkResult = LegacyHash();
                long legacyBytes = read() - before;
                before = read();
                for (int iteration = 0; iteration < 1000; iteration++) benchmarkResult = CheckpointLayoutHash();
                long candidateBytes = read() - before;
                Check(candidateBytes == 0, "warm layout hash allocates zero bytes");
                Console.WriteLine("LAYOUT-HASH offlineRuntime=" + Environment.Version
                    + " calls=1000 legacyBytes=" + legacyBytes + " candidateBytes=" + candidateBytes
                    + " hash=" + benchmarkResult.ToString("X8"));
            }
            else Console.WriteLine("LAYOUT-HASH offline allocated-byte counter unavailable");
            Console.WriteLine("LAYOUT-HASH checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
