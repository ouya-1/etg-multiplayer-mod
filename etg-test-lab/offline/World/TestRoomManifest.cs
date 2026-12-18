using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dungeonator;
using UnityEngine;

// R1 room manifest (plan 4.2/4.3): validates that the generated TestFloor
// actually contains every designed room with the designed geometry, exits,
// walkable cells and anchors, and produces a cross-process comparable hash.
// The manifest is the facility oracle - a missing room, a wrong size or an
// anchor that lands on a wall is an INVALID facility result (R1-M02), never a
// silent substitution with an ordinary room.
public static class TestRoomManifest
{
    public sealed class RoomFacts
    {
        public string Id;
        public int BaseX;
        public int BaseY;
        public int Width;
        public int Height;
        public string Category = "";
        public int Walkable;
        public int Exits;
        public int DoorsNorth;
        public int DoorsSouth;
        public int DoorsEast;
        public int DoorsWest;
        public int LiveEnemies;
        public string ContentHash = "";
        public string CellHash = "";
        public string ConnectionHash = "";
        public readonly List<string> Connections = new List<string>();
        public readonly List<string> Problems = new List<string>();
    }

    public static string Fnv(string text)
    {
        uint hash = 2166136261;
        foreach (byte value in Encoding.UTF8.GetBytes(text))
            hash = unchecked((hash ^ value) * 16777619);
        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    public static RoomFacts Describe(RoomHandler room, TestDungeonFactory.TestRoomSpec spec)
    {
        RoomFacts facts = new RoomFacts();
        facts.Id = spec != null ? spec.Id : room.area.PrototypeRoomName;
        facts.BaseX = room.area.basePosition.x;
        facts.BaseY = room.area.basePosition.y;
        facts.Width = room.area.dimensions.x;
        facts.Height = room.area.dimensions.y;
        facts.Category = room.area.PrototypeRoomCategory.ToString();
        facts.ContentHash = spec != null ? spec.ContentHash : "";
        DungeonData data = GameManager.Instance.Dungeon.data;
        StringBuilder cellText = new StringBuilder();
        for (int x = facts.BaseX; x < facts.BaseX + facts.Width; x++)
        {
            for (int y = facts.BaseY; y < facts.BaseY + facts.Height; y++)
            {
                cellText.Append(x - facts.BaseX).Append(',').Append(y - facts.BaseY).Append(':');
                if (!data.CheckInBoundsAndValid(x, y))
                {
                    cellText.Append("MISSING;");
                    facts.Problems.Add(facts.Id + ": missing cell " + x + "," + y);
                    continue;
                }
                if (data[x, y].type == CellType.FLOOR) facts.Walkable++;
                cellText.Append(data[x, y].type).Append(':').Append(data[x, y].isExitCell)
                    .Append(':').Append(data[x, y].exitDirection).Append(';');
                if (spec != null && spec.Document != null)
                {
                    CellType expected = TestDungeonAssets.Pit(spec.Document, x - facts.BaseX, y - facts.BaseY)
                        ? CellType.PIT
                        : TestDungeonAssets.Walkable(spec.Document, x - facts.BaseX, y - facts.BaseY)
                            ? CellType.FLOOR : CellType.WALL;
                    if (data[x, y].type != expected && facts.Problems.Count < 16)
                        facts.Problems.Add(facts.Id + ": geometry cell " + (x - facts.BaseX) + "," + (y - facts.BaseY)
                            + " expected=" + expected + " actual=" + data[x, y].type);
                }
            }
        }
        facts.CellHash = TestDungeonAssets.Sha256(Encoding.UTF8.GetBytes(cellText.ToString()));
        if (room.connectedRooms == null) facts.Problems.Add(facts.Id + ": missing connectedRooms");
        else
        {
            foreach (RoomHandler other in room.connectedRooms)
            {
                if (other == null) { facts.Problems.Add(facts.Id + ": null connected room"); continue; }
                RuntimeExitDefinition exit = room.GetExitDefinitionForConnectedRoom(other);
                if (exit == null || exit.linkedDoor == null)
                { facts.Problems.Add(facts.Id + " -> " + other.GetRoomName() + ": missing linked native door"); continue; }
                facts.Exits++;
                DungeonData.Direction direction = exit.GetDirectionFromRoom(room);
                if (direction == DungeonData.Direction.NORTH) facts.DoorsNorth++;
                if (direction == DungeonData.Direction.SOUTH) facts.DoorsSouth++;
                if (direction == DungeonData.Direction.EAST) facts.DoorsEast++;
                if (direction == DungeonData.Direction.WEST) facts.DoorsWest++;
                List<string> cells = new List<string>();
                foreach (IntVector2 cell in exit.GetCellsForRoom(room)) cells.Add(cell.x + "," + cell.y);
                cells.Sort(StringComparer.Ordinal);
                facts.Connections.Add(other.GetRoomName() + "@" + other.area.basePosition.x + "," + other.area.basePosition.y
                    + "|" + direction + "|" + exit.GetDirectionFromRoom(other) + "|" + exit.linkedDoor.Mode
                    + "|" + string.Join(";", cells.ToArray()));
            }
        }
        facts.Connections.Sort(StringComparer.Ordinal);
        facts.ConnectionHash = TestDungeonAssets.Sha256(Encoding.UTF8.GetBytes(string.Join("\n", facts.Connections.ToArray())));
        facts.LiveEnemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All) != null
            ? room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All).Count : 0;
        return facts;
    }

    // Anchors are resolved against the live room rectangle: the design gives a
    // fraction, the room gives the world cell.  A rotated or moved room cannot
    // invalidate the anchor, and a fraction that lands on a wall is reported as
    // a facility error instead of moving the fixture silently.
    public static bool TryResolveAnchor(RoomHandler room, TestDungeonFactory.Anchor anchor, out Vector2 world,
        out string problem)
    {
        world = Vector2.zero;
        problem = null;
        DungeonData data = GameManager.Instance.Dungeon.data;
        if (anchor.CellCoordinates)
        {
            int ax = room.area.basePosition.x + (int)anchor.X;
            int ay = room.area.basePosition.y + (int)anchor.Y;
            if (!IsClear2x2(data, ax, ay, room))
            {
                problem = room.GetRoomName() + ": non-walkable exact anchor " + anchor.Name + "@" + ax + "," + ay;
                return false;
            }
            world = new Vector2(ax + 0.5f, ay + 0.5f);
            return true;
        }
        int x0 = room.area.basePosition.x + 1;
        int y0 = room.area.basePosition.y + 1;
        int usableW = Mathf.Max(1, room.area.dimensions.x - 2);
        int usableH = Mathf.Max(1, room.area.dimensions.y - 2);
        int targetX = x0 + Mathf.Clamp(Mathf.RoundToInt((usableW - 1) * anchor.X), 0, usableW - 1);
        int targetY = y0 + Mathf.Clamp(Mathf.RoundToInt((usableH - 1) * anchor.Y), 0, usableH - 1);
        int bestX = int.MinValue;
        int bestY = int.MinValue;
        int bestCost = int.MaxValue;
        for (int x = x0; x < x0 + usableW; x++)
        {
            for (int y = y0; y < y0 + usableH; y++)
            {
                if (!IsClear2x2(data, x, y, room)) continue;
                int cost = Mathf.Abs(x - targetX) + Mathf.Abs(y - targetY);
                if (cost < bestCost || (cost == bestCost && (x < bestX || (x == bestX && y < bestY))))
                {
                    bestCost = cost;
                    bestX = x;
                    bestY = y;
                }
            }
        }
        if (bestCost == int.MaxValue)
        {
            problem = "anchor '" + anchor.Name + "' has no 2x2 walkable spot in room " + room.area.PrototypeRoomName
                + " at " + room.area.basePosition + " " + room.area.dimensions;
            return false;
        }
        world = new Vector2(bestX + 0.5f, bestY + 0.5f);
        return true;
    }

    private static bool IsClear2x2(DungeonData data, int x, int y, RoomHandler room)
    {
        for (int dx = 0; dx < 2; dx++)
        {
            for (int dy = 0; dy < 2; dy++)
            {
                if (!data.CheckInBoundsAndValid(x + dx, y + dy)) return false;
                // 声明过的坑洞允许放锚点（活板门/坑陷阱就在那儿），几何校验另行核对坑洞的位置。
                if (data[x + dx, y + dy].type != CellType.FLOOR
                    && data[x + dx, y + dy].type != CellType.PIT) return false;
                if (data.GetAbsoluteRoomFromPosition(new IntVector2(x + dx, y + dy)) != room) return false;
            }
        }
        return true;
    }

    public static string AnchorNameFor(TestDungeonFactory.TestRoomSpec spec, string name, out bool found)
    {
        found = false;
        foreach (TestDungeonFactory.Anchor anchor in spec.Anchors)
            if (string.Equals(anchor.Name, name, StringComparison.Ordinal)) { found = true; break; }
        return name;
    }

    public static List<string> Validate(Dictionary<string, RoomHandler> rooms,
        List<TestDungeonFactory.TestRoomSpec> specs, out string layoutHash)
    {
        List<string> problems = new List<string>();
        StringBuilder hashText = new StringBuilder();
        List<RoomFacts> facts = new List<RoomFacts>();
        foreach (TestDungeonFactory.TestRoomSpec spec in specs)
        {
            RoomHandler room;
            if (!rooms.TryGetValue(spec.Id, out room) || room == null)
            {
                problems.Add("room '" + spec.Id + "' from the test flow is missing in the generated dungeon");
                continue;
            }
            RoomFacts fact = Describe(room, spec);
            facts.Add(fact);
            problems.AddRange(fact.Problems);
            if (fact.Width != spec.Width || fact.Height != spec.Height)
            {
                problems.Add("room '" + spec.Id + "' loaded as " + fact.Width + "x" + fact.Height
                    + " but the manifest declares " + spec.Width + "x" + spec.Height);
            }
            if (spec.Combat && fact.DoorsNorth + fact.DoorsSouth + fact.DoorsEast + fact.DoorsWest == 0)
                problems.Add("combat room '" + spec.Id + "' has no door to seal");
            foreach (TestDungeonFactory.Anchor anchor in spec.Anchors)
            {
                Vector2 world;
                string problem;
                if (!TryResolveAnchor(room, anchor, out world, out problem))
                {
                    problems.Add(problem);
                    continue;
                }
                if (!room.area.Contains(new IntVector2(Mathf.FloorToInt(world.x), Mathf.FloorToInt(world.y))))
                    problems.Add("anchor '" + anchor.Name + "' of room '" + spec.Id + "' resolved outside the room");
            }
        }
        foreach (string alias in new[] { "ENTRANCE", "EXIT" })
        {
            RoomHandler native;
            if (!rooms.TryGetValue(alias, out native)) problems.Add("Missing native room alias " + alias);
            else
            {
                RoomFacts fact = Describe(native, null);
                fact.Id = alias;
                facts.Add(fact);
                problems.AddRange(fact.Problems);
            }
        }
        if (TestDungeonFactory.Layout != "probe")
        {
            TestFlowTopology.Document topology = TestFlowTopology.Load();
            foreach (TestFlowTopology.Edge edge in topology.edges)
            {
                RoomHandler parent, child;
                if (!rooms.TryGetValue(edge.parent, out parent) || !rooms.TryGetValue(edge.child, out child)) continue;
                RuntimeExitDefinition exit = parent.GetExitDefinitionForConnectedRoom(child);
                // Native RoomHandler releases its prototype reference after
                // generation. The exact flow still owns the source assets.
                PrototypeRoomExit plannedParent = TestFlowTopology.Exit(TestDungeonFactory.FlowPrototype(edge.parent), edge.parentExit, edge.parentExitIndex);
                PrototypeRoomExit plannedChild = TestFlowTopology.Exit(TestDungeonFactory.FlowPrototype(edge.child), edge.childExit, edge.childExitIndex);
                RuntimeRoomExitData actualParent = exit == null ? null : exit.upstreamRoom == parent ? exit.upstreamExit : exit.downstreamExit;
                RuntimeRoomExitData actualChild = exit == null ? null : exit.upstreamRoom == child ? exit.upstreamExit : exit.downstreamExit;
                if (!parent.connectedRooms.Contains(child) || !child.connectedRooms.Contains(parent)
                    || exit == null || exit.linkedDoor == null
                    || exit.GetDirectionFromRoom(parent).ToString() != edge.parentExit
                    || exit.GetDirectionFromRoom(child).ToString() != edge.childExit
                    || actualParent == null || actualChild == null
                    || actualParent.referencedExit.GetExitAttachPoint() != plannedParent.GetExitAttachPoint()
                    || actualChild.referencedExit.GetExitAttachPoint() != plannedChild.GetExitAttachPoint())
                    problems.Add("Native connection differs from flow: " + edge.parent + " -> " + edge.child);
            }
        }
        facts.Sort(delegate(RoomFacts a, RoomFacts b) { return string.CompareOrdinal(a.Id, b.Id); });
        foreach (RoomFacts fact in facts)
        {
            hashText.Append(fact.Id).Append(':').Append(fact.BaseX).Append(',').Append(fact.BaseY)
                .Append(',').Append(fact.Width).Append('x').Append(fact.Height)
                .Append(',').Append(fact.Category).Append(",walk=").Append(fact.Walkable)
                .Append(",content=").Append(fact.ContentHash).Append(",cells=").Append(fact.CellHash)
                .Append(",connections=").Append(fact.ConnectionHash).Append(';');
        }
        layoutHash = TestDungeonAssets.Sha256(Encoding.UTF8.GetBytes(hashText.ToString()));
        return problems;
    }

    public static void WriteManifest(string path, Dictionary<string, RoomHandler> rooms,
        List<TestDungeonFactory.TestRoomSpec> specs, string layoutHash, int floor, string tileset)
    {
        List<string> lines = new List<string>();
        lines.Add("floor\ttileset\tlayoutHash\troom\tbaseX\tbaseY\twidth\theight\tcategory\twalkable\t"
            + "enemies\tcontentHash\tanchor\tax\tay");
        foreach (TestDungeonFactory.TestRoomSpec spec in specs)
        {
            RoomHandler room;
            if (!rooms.TryGetValue(spec.Id, out room) || room == null) continue;
            RoomFacts fact = Describe(room, spec);
            string prefix = floor + "\t" + tileset + "\t" + layoutHash + "\t" + fact.Id + "\t"
                + fact.BaseX + "\t" + fact.BaseY + "\t" + fact.Width + "\t" + fact.Height + "\t"
                + fact.Category + "\t" + fact.Walkable + "\t" + fact.LiveEnemies + "\t" + fact.ContentHash;
            foreach (TestDungeonFactory.Anchor anchor in spec.Anchors)
            {
                Vector2 world;
                string problem;
                if (!TryResolveAnchor(room, anchor, out world, out problem))
                {
                    lines.Add(prefix + "\t" + anchor.Name + "\tINVALID\t0");
                    continue;
                }
                lines.Add(prefix + "\t" + anchor.Name + "\t"
                    + world.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + world.y.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        foreach (KeyValuePair<string, RoomHandler> pair in rooms)
        {
            if (pair.Key != "ENTRANCE" && pair.Key != "EXIT" && !pair.Key.StartsWith("T0", StringComparison.Ordinal)) continue;
            RoomFacts fact = Describe(pair.Value, null);
            lines.Add("#geometry\t" + pair.Key + "\t" + fact.CellHash + "\t" + fact.ConnectionHash);
            foreach (string connection in fact.Connections) lines.Add("#connection\t" + pair.Key + "\t" + connection);
        }
        R1Evidence.WriteOnce(path, string.Join("\n", lines.ToArray()) + "\n");
    }
}
