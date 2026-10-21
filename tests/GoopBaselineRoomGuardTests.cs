using System;
using System.Collections.Generic;

// #267 offline witness doubles.  The runner extracts GoopBaselineRoomId from the product
// source verbatim and compiles it against these doubles; only the game boundaries are
// faked.  DungeonData.GetRoomFromPosition below mirrors the decompiled body
// (Dungeonator/DungeonData.cs:806: "CellData cellData = this[pos]; return cellData.parentRoom;")
// so the pre-fix method reproduces the shipped NullReferenceException, while
// CheckInBounds/CheckInBoundsAndValid mirror the decompiled bounds+null checks
// (Dungeonator/DungeonData.cs:1963-1997).  LoopDungeonGenerator.CreateCellDataIntelligently
// leaves an in-bounds element null outside the seven-tile band around room cells
// (decompiled/Dungeonator/LoopDungeonGenerator.cs:203-266); DungeonData.PostGenerationCleanup
// nulls further cells permanently (decompiled/Dungeonator/DungeonData.cs:737-772).  The
// void-band cell shape used here is that generated grid.

namespace UnityEngine
{
    public enum VectorConversions { Floor }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator *(Vector2 value, float scale)
        {
            return new Vector2(value.x * scale, value.y * scale);
        }
        public IntVector2 ToIntVector2(VectorConversions ignored)
        {
            return new IntVector2((int)Math.Floor((double)x), (int)Math.Floor((double)y));
        }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public UnityEngine.Vector2 ToVector2() { return new UnityEngine.Vector2(x, y); }
}

namespace Dungeonator
{
    public sealed class CellData
    {
        public RoomHandler parentRoom;
    }

    public sealed class CellArea
    {
        public IntVector2 basePosition;
    }

    public sealed class RoomHandler
    {
        public CellArea area;
    }

    public sealed class DungeonData
    {
        public CellData[][] cellData;

        public int Width { get { return cellData.Length; } }
        public int Height { get { return cellData[0].Length; } }

        public CellData this[IntVector2 key] { get { return cellData[key.x][key.y]; } }

        public bool CheckInBounds(IntVector2 vec)
        {
            return vec.x >= 0 && vec.x < Width && vec.y >= 0 && vec.y < Height;
        }

        public bool CheckInBoundsAndValid(IntVector2 vec)
        {
            if (vec.x >= 0 && vec.x < Width && vec.y >= 0 && vec.y < Height) return this[vec] != null;
            return false;
        }

        // Decompiled body, kept exactly: no bounds check, no null check.
        public RoomHandler GetRoomFromPosition(IntVector2 pos)
        {
            CellData cellData = this[pos];
            return cellData.parentRoom;
        }
    }
}

public sealed class Dungeon
{
    public Dungeonator.DungeonData data;
}

public sealed class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon;
}

public sealed class DeadlyDeadlyGoopManager
{
    public static float GOOP_GRID_SIZE = 0.25f;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static EtgMultiplayerPlugin TestInstance = new EtgMultiplayerPlugin();

#if H2_WARNING
        // H1/H2 doubles: the extracted method counts unresolvable cells and logs at most once
        // per cut (hostGoopBaselineId).  These declarations exist only when the runner detects
        // the H1/H2 fields in the extracted product source.
        private int myFloor;
        private uint hostGoopBaselineId;
        private long goopBaselineRoomFallbacks;
        private uint goopBaselineRoomFallbackLoggedCut = uint.MaxValue;
        internal static readonly List<string> TestLogs = new List<string>();
        private void LogBoth(string text) { TestLogs.Add(text); }
        internal static void SetFloorForTest(int floor) { TestInstance.myFloor = floor; }
        internal static void SetCutForTest(uint cut) { TestInstance.hostGoopBaselineId = cut; }
        internal static long FallbackCountForTest { get { return TestInstance.goopBaselineRoomFallbacks; } }
        internal static int LogCountForTest { get { return TestLogs.Count; } }
        internal static void ResetH2ForTest()
        {
            TestInstance.goopBaselineRoomFallbacks = 0;
            TestInstance.goopBaselineRoomFallbackLoggedCut = uint.MaxValue;
            TestInstance.myFloor = 0;
            TestInstance.hostGoopBaselineId = 0;
            TestLogs.Clear();
        }
#else
        internal static void SetFloorForTest(int floor) { }
        internal static void SetCutForTest(uint cut) { }
        internal static long FallbackCountForTest { get { return 0; } }
        internal static int LogCountForTest { get { return 0; } }
        internal static void ResetH2ForTest() { }
#endif

        internal static int RoomIdForTest(IntVector2 cell)
        {
            return TestInstance.GoopBaselineRoomId(cell);
        }
    }
}

public static class GoopBaselineRoomGuardProgram
{
    private static int checks;
    private static int failures;
    private static readonly List<string> failed = new List<string>();

    private static Dungeonator.DungeonData NewDungeon(int width, int height)
    {
        Dungeonator.DungeonData data = new Dungeonator.DungeonData();
        data.cellData = new Dungeonator.CellData[width][];
        for (int x = 0; x < width; x++) data.cellData[x] = new Dungeonator.CellData[height];
        return data;
    }

    private static void AddRoom(Dungeonator.DungeonData data, int tileX, int tileY, int baseX, int baseY)
    {
        Dungeonator.CellData cell = new Dungeonator.CellData();
        Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
        room.area = new Dungeonator.CellArea();
        room.area.basePosition = new IntVector2(baseX, baseY);
        cell.parentRoom = room;
        data.cellData[tileX][tileY] = cell;
    }

    private static void Install(Dungeonator.DungeonData data)
    {
        GameManager gm = new GameManager();
        gm.Dungeon = new Dungeon();
        gm.Dungeon.data = data;
        GameManager.Instance = gm;
    }

    private static void StandardWorld()
    {
        Dungeonator.DungeonData data = NewDungeon(40, 40);
        // Rooms with distinct base positions: the id formula must stay
        // (base.x << 16) ^ (base.y & 0xFFFF); expected values are computed in the checks literally.
        AddRoom(data, 12, 14, 10, 12);   // (10 << 16) ^ 12 = 655372
        AddRoom(data, 3, 4, 3, 4);       // (3 << 16) ^ 4   = 196612
        AddRoom(data, 7, 9, 7, 9);       // (7 << 16) ^ 9   = 458761
        AddRoom(data, 11, 13, 11, 13);   // (11 << 16) ^ 13 = 720909
        AddRoom(data, 39, 39, 39, 39);   // (39 << 16) ^ 39 = 2555943
        // A valid cell whose parentRoom is null: the pre-existing room==null -> 0 silent path.
        data.cellData[5][5] = new Dungeonator.CellData();
        Install(data);
    }

    private static void Expect(string name, int nativeX, int nativeY, int expected)
    {
        checks++;
        try
        {
            int actual = EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(nativeX, nativeY));
            if (actual == expected)
            {
                Console.WriteLine("PASS " + name + " = " + actual);
                return;
            }
            failures++;
            failed.Add(name);
            Console.WriteLine("FAIL " + name + ": expected " + expected + " actual " + actual);
        }
        catch (Exception exception)
        {
            failures++;
            failed.Add(name);
            Console.WriteLine("EXCEPTION " + name + " type=" + exception.GetType().Name
                + " msg=" + exception.Message);
        }
    }

    private static void Check(bool ok, string name)
    {
        checks++;
        if (ok)
        {
            Console.WriteLine("PASS " + name);
            return;
        }
        failures++;
        failed.Add(name);
        Console.WriteLine("FAIL " + name);
    }

#if H2_WARNING
    private static int CountLogs(string needle)
    {
        int count = 0;
        for (int i = 0; i < EtgMultiplayer.EtgMultiplayerPlugin.TestLogs.Count; i++)
            if (EtgMultiplayer.EtgMultiplayerPlugin.TestLogs[i].IndexOf(needle, StringComparison.Ordinal) >= 0) count++;
        return count;
    }

    private static string LastLog()
    {
        int count = EtgMultiplayer.EtgMultiplayerPlugin.TestLogs.Count;
        return count == 0 ? string.Empty : EtgMultiplayer.EtgMultiplayerPlugin.TestLogs[count - 1];
    }
#endif

    public static int Main()
    {
        // --- (iv) valid cells: byte-identical room ids (GOOP_GRID_SIZE = 0.25 maps /4) ---
        StandardWorld();
        Expect("room-a-id", 48, 56, 655372);
        Expect("room-b-id", 12, 16, 196612);
        Expect("room-c-id", 28, 36, 458761);
        Expect("room-boundary-id", 156, 156, 2555943);
        Expect("goop-grid-quarter-floor", 44, 52, 720909);
        Expect("goop-grid-quarter-inner", 47, 55, 720909);
        Expect("null-parent-room", 20, 20, 0);

        // --- (i) the #267 crash shape: in-bounds tile, null CellData (generator void band) ---
        StandardWorld();
        Expect("void-band-null-cell", 80, 80, 0);
        Expect("void-band-null-cell-repeat", 80, 80, 0);

        // --- (ii) out of the stamped grid: negative and past Width/Height ---
        StandardWorld();
        Expect("oob-negative", -1, -1, 0);
        Expect("oob-negative-x", -4, 16, 0);
        Expect("oob-past-width", 164, 80, 0);
        Expect("oob-past-height", 80, 164, 0);

        // --- (v) a fallback on one cell does not disturb the ids of any resolvable cell ---
        StandardWorld();
        int[] before = new int[3];
        before[0] = EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(48, 56));
        before[1] = EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(12, 16));
        before[2] = EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(28, 36));
        Expect("independence-fallback", 80, 80, 0);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(48, 56)) == before[0]
            && EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(12, 16)) == before[1]
            && EtgMultiplayer.EtgMultiplayerPlugin.RoomIdForTest(new IntVector2(28, 36)) == before[2], "ids-stable-across-fallback");

        // --- existing global guards keep returning 0 ---
        StandardWorld();
        GameManager.Instance = null;
        Expect("gm-null", 48, 56, 0);
        StandardWorld();
        GameManager.Instance.Dungeon = null;
        Expect("dungeon-null", 48, 56, 0);
        StandardWorld();
        GameManager.Instance.Dungeon.data = null;
        Expect("data-null", 48, 56, 0);

#if H2_WARNING
        // --- (vi) warning throttle is per cut and the counter counts fallbacks ---
        StandardWorld();
        EtgMultiplayer.EtgMultiplayerPlugin.ResetH2ForTest();
        EtgMultiplayer.EtgMultiplayerPlugin.SetFloorForTest(5);
        EtgMultiplayer.EtgMultiplayerPlugin.SetCutForTest(100);
        long count0 = EtgMultiplayer.EtgMultiplayerPlugin.FallbackCountForTest;
        int logs0 = EtgMultiplayer.EtgMultiplayerPlugin.LogCountForTest;
        Expect("cut100-fallback-1", 80, 80, 0);
        Expect("cut100-fallback-2", 84, 80, 0);
        Expect("cut100-fallback-3", 88, 80, 0);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.FallbackCountForTest == count0 + 3, "counter-counts-fallbacks");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.LogCountForTest == logs0 + 1, "one-log-per-cut");
        Check(CountLogs("cut=100") == 1, "log-names-cut-100");
        Check(CountLogs("inBounds=1") == 1, "log-inbounds-1");
        Check(LastLog().IndexOf("roomId 0", StringComparison.Ordinal) >= 0, "log-names-roomId-0");
        Check(LastLog().IndexOf("floor=5", StringComparison.Ordinal) >= 0, "log-names-floor");

        // next cut logs its first fallback again; out-of-bounds logs inBounds=0
        EtgMultiplayer.EtgMultiplayerPlugin.SetCutForTest(101);
        Expect("cut101-oob-fallback", -1, -1, 0);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.LogCountForTest == logs0 + 2, "new-cut-logs-again");
        Check(CountLogs("cut=101") == 1, "log-names-cut-101");
        Check(CountLogs("inBounds=0") == 1, "log-inbounds-0");

        // --- (vii) a valid cell whose parentRoom is null stays silent and uncounted ---
        long countBefore = EtgMultiplayer.EtgMultiplayerPlugin.FallbackCountForTest;
        int logsBefore = EtgMultiplayer.EtgMultiplayerPlugin.LogCountForTest;
        EtgMultiplayer.EtgMultiplayerPlugin.SetCutForTest(102);
        Expect("parentroom-null-silent", 20, 20, 0);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.FallbackCountForTest == countBefore, "parentroom-not-counted");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.LogCountForTest == logsBefore, "parentroom-no-log");
#endif

        Console.WriteLine("ROOMGUARD checks=" + checks + " failures=" + failures);
        if (failed.Count > 0) Console.WriteLine("ROOMGUARD_FAILED " + string.Join(",", failed.ToArray()));
        return failures == 0 ? 0 : 1;
    }
}
