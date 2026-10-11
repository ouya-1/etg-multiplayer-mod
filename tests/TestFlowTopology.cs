using System;
using System.Collections.Generic;
using System.IO;
using Dungeonator;
using UnityEngine;

public static partial class TestFlowTopology
{
    public static Document Load()
    {
        Document doc = TestDungeonAssets.ReadJson<Document>(File.ReadAllText(
            Path.Combine(TestDungeonAssets.DirectoryPath, "flow.json")));
        ValidateShape(doc);
        return doc;
    }
    public static PrototypeRoomExit Exit(PrototypeDungeonRoom room, string direction, int index)
    {
        if (room == null || room.exitData == null)
            throw new InvalidDataException("Missing source prototype for " + direction + "/" + index);
        List<PrototypeRoomExit> matches = new List<PrototypeRoomExit>();
        foreach (PrototypeRoomExit exit in room.exitData.exits)
            if (exit.exitDirection.ToString() == direction) matches.Add(exit);
        matches.Sort(delegate(PrototypeRoomExit a, PrototypeRoomExit b) {
            IntVector2 x = a.GetExitAttachPoint(), y = b.GetExitAttachPoint();
            int order = x.x.CompareTo(y.x);
            return order != 0 ? order : x.y.CompareTo(y.y);
        });
        if (matches.Count == 0) throw new InvalidDataException(room.name + ": missing native " + direction + " exit");
        if (matches.Count > 1 && index < 0)
            throw new InvalidDataException(room.name + ": ambiguous " + direction + " exit; explicit index required");
        if (index < 0) index = 0;
        if (index >= matches.Count) throw new InvalidDataException(room.name + ": exit index out of range " + direction + "/" + index);
        return matches[index];
    }
    public static Dictionary<string, IntVector2> Validate(Document doc, Dictionary<string, PrototypeDungeonRoom> rooms)
    {
        Dictionary<string, IntVector2> placed = new Dictionary<string, IntVector2>(StringComparer.Ordinal);
        HashSet<string> occupiedPorts = new HashSet<string>(StringComparer.Ordinal);
        placed.Add("ENTRANCE", IntVector2.Zero);
        foreach (Edge edge in doc.edges)
        {
            if (!rooms.ContainsKey(edge.parent) || !rooms.ContainsKey(edge.child)
                || !placed.ContainsKey(edge.parent) || placed.ContainsKey(edge.child))
                throw new InvalidDataException("R1 flow tree: " + edge.parent + " -> " + edge.child);
            PrototypeRoomExit parent = Exit(rooms[edge.parent], edge.parentExit, edge.parentExitIndex);
            PrototypeRoomExit child = Exit(rooms[edge.child], edge.childExit, edge.childExitIndex);
            if (parent.exitType == PrototypeRoomExit.ExitType.ENTRANCE_ONLY
                || child.exitType == PrototypeRoomExit.ExitType.EXIT_ONLY)
                throw new InvalidDataException("R1 flow violates native exit type: " + edge.parent + " -> " + edge.child);
            if (DungeonData.GetIntVector2FromDirection(parent.exitDirection)
                + DungeonData.GetIntVector2FromDirection(child.exitDirection) != IntVector2.Zero)
                throw new InvalidDataException("R1 flow exits are not opposed: " + edge.child);
            if (!occupiedPorts.Add(edge.parent + "/" + edge.parentExit + "/" + parent.GetExitAttachPoint())
                || !occupiedPorts.Add(edge.child + "/" + edge.childExit + "/" + child.GetExitAttachPoint()))
                throw new InvalidDataException("R1 flow reuses exit: " + edge.child);
            IntVector2 position = placed[edge.parent] + parent.GetExitOrigin(3) - child.GetExitOrigin(3);
            PrototypeDungeonRoom room = rooms[edge.child];
            foreach (KeyValuePair<string, IntVector2> other in placed)
            {
                PrototypeDungeonRoom otherRoom = rooms[other.Key];
                if (position.x < other.Value.x + otherRoom.Width + 2
                    && position.x + room.Width + 2 > other.Value.x
                    && position.y < other.Value.y + otherRoom.Height + 2
                    && position.y + room.Height + 2 > other.Value.y)
                    throw new InvalidDataException("R1 planned rectangles overlap: " + edge.child + " / " + other.Key);
            }
            placed.Add(edge.child, position);
        }
        if (placed.Count != rooms.Count) throw new InvalidDataException("R1 flow has unreachable rooms");
        return placed;
    }
}
