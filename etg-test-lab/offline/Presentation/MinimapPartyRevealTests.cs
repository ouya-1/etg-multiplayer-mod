using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    // Each room has one floor cell. The production paint pass writes into this tilemap.
    struct IntVector2
    {
        public int x, y;
        public static readonly IntVector2[] CardinalsAndOrdinals = new IntVector2[0];
        public static IntVector2 operator +(IntVector2 a, IntVector2 b)
        {
            return new IntVector2 { x = a.x + b.x, y = a.y + b.y };
        }
    }

    enum CellType { FLOOR, WALL }
    class CellData
    {
        public bool isSecretRoomCell, isWallMimicHideout, isExitCell;
        public CellType type;
        public RoomHandler parentRoom;
    }

    class DungeonData
    {
        public int Width = 8, Height = 1;
        public CellData this[IntVector2 cell] { get { return new CellData(); } }
        public List<CellData> GetCellNeighbors(CellData cell, bool diagonals) { return null; }
    }

    class RoomHandler
    {
        public enum VisibilityStatus { OBSCURED, CURRENT }
        public VisibilityStatus visibility;
        public bool IsSecretRoom, explored = true;
        public object OverrideTilemap;
        public int x;
        public RoomHandler(int x) { this.x = x; }
        public HashSet<IntVector2> GetCellsAndAllConnectedExitsSlow()
        {
            return new HashSet<IntVector2> { new IntVector2 { x = x } };
        }
    }

    static class Time { public static int frameCount; }
    class PlayerController { public RoomHandler CurrentRoom; }
    class Dungeon { public DungeonData data = new DungeonData(); }
    class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
        public Dungeon Dungeon = new Dungeon();
    }

    class TileMap
    {
        public int[] floor = new int[8];
        public void SetTile(int x, int y, int layer, int tile) { floor[x] = tile; }
        public int GetIndexGivenSides(params bool[] sides) { return 0; }
    }

    class Minimap
    {
        public bool shouldBuild;
        public bool[,] processed;
        public TileMap tilemap = new TileMap(), indexGrid = new TileMap();
    }

    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
        bool sessionStarted = true;
        bool IsRoomExploredByParty(RoomHandler room) { return room.explored; }
        static FieldInfo minimapShouldBuildTilemapField = typeof(Minimap).GetField("shouldBuild");
        static FieldInfo minimapRevealProcessedMapField = typeof(Minimap).GetField("processed");

        // Model the two yields in Minimap.RevealMinimapRoomInternal. LateUpdate builds
        // once for the whole map, even when another room only just started revealing.
        static IEnumerator Reveal(Minimap map, RoomHandler room)
        {
            bool current = false;
            MinimapRevealCoopPrefix(map, room, ref current);
            yield return null;
            int tile = current ? 50 : 49;
            if (room.visibility == RoomHandler.VisibilityStatus.OBSCURED) tile = -1;
            map.tilemap.SetTile(room.x, 0, 0, tile);
            yield return null;
            map.shouldBuild = true;
        }

        static void Frame(Minimap map, params IEnumerator[] active)
        {
            Time.frameCount++;
            foreach (IEnumerator reveal in active) reveal.MoveNext();
            MinimapLateUpdatePartyFillPrefix(map);
            map.shouldBuild = false;
        }

        static void Expect(Minimap map, int x, int expected, string scenario)
        {
            int actual = map.tilemap.floor[x];
            if (actual != expected)
                throw new Exception(scenario + ": expected tile " + expected + ", got " + actual);
        }

        public static void RunMinimapPartyRevealTests()
        {
            Minimap map = new Minimap();
            IEnumerator first = Reveal(map, new RoomHandler(0));
            IEnumerator second = Reveal(map, new RoomHandler(1));
            Frame(map, first);
            Frame(map, first);
            Frame(map, first, second);
            Expect(map, 0, 49, "first build");
            Frame(map, second);
            Frame(map, second);
            Expect(map, 1, 49, "second build after overlapping reveal");

            IEnumerator single = Reveal(map, new RoomHandler(2));
            Frame(map, single);
            Frame(map, single);
            Frame(map, single);
            Expect(map, 2, 49, "single reveal");

            RoomHandler local = new RoomHandler(3) { visibility = RoomHandler.VisibilityStatus.CURRENT };
            GameManager.Instance.PrimaryPlayer.CurrentRoom = local;
            RoomHandler entered = new RoomHandler(6);
            IEnumerator[] batch = {
                Reveal(map, local), Reveal(map, new RoomHandler(4) { IsSecretRoom = true }),
                Reveal(map, new RoomHandler(5) { explored = false }), Reveal(map, entered)
            };
            Frame(map, batch);
            Frame(map, batch);
            entered.visibility = RoomHandler.VisibilityStatus.CURRENT;
            GameManager.Instance.PrimaryPlayer.CurrentRoom = entered;
            map.tilemap.SetTile(6, 0, 0, 50);
            Frame(map, batch);
            Expect(map, 3, 50, "local highlight");
            Expect(map, 4, -1, "secret");
            Expect(map, 5, -1, "map knowledge without exploration");
            Expect(map, 6, 50, "entered before build");
        }
    }
}
