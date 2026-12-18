using System;
using System.Collections.Generic;
using System.IO;

// Shared by the Unity factory and the offline runner. No resource fallback.
public static partial class TestDungeonAssets
{
    [Serializable] public sealed class Manifest { public int schemaVersion; public Asset[] rooms; }
    [Serializable] public sealed class Asset { public string id; public string file; public string sha256; }
    [Serializable] public sealed class Exit { public string direction; public int x; public int y; }
    [Serializable] public sealed class Rect { public int x; public int y; public int w; public int h; }
    [Serializable] public sealed class Anchor { public string name; public int x; public int y; }
    [Serializable] public sealed class Enemy { public string guid; public int x; public int y; }
    // P5-21②a-0：`item` 供 `pickup` 指定拾取物 id；`locked` 供 `door` 指定是否锁门
    // （锁门的**语义断言**取决于 P5-21① 的裁定，见台账 F.42）。
    // P5-23①d：放置对象的原生 `fieldData`（例如滚木要的 `NumTiles`）。
    [Serializable] public sealed class PlacedField { public string name; public float value; }
    [Serializable] public sealed class Placeable { public string id; public string kind; public string anchor; public int item; public bool locked; public PlacedField[] fields; }
    [Serializable] public sealed class Wave { public string trigger; public float delay; public Enemy[] enemies; }
    [Serializable] public sealed class Room
    {
        public int schemaVersion;
        public string id;
        public int width;
        public int height;
        public string category;
        public bool combat;
        public int[] camera;
        public Exit[] exits;
        public Rect[] walls;
        // P5-23①a：房间可**声明坑洞**（活板门/坑陷阱会真的把格子改成 `CellType.PIT`）。
        public Rect[] pits;
        public Anchor[] anchors;
        public Enemy[] enemies;
        public Placeable[] placeables;
        public Wave[] reinforcements;
    }

    public static void Validate(Room room)
    {
        if (room == null || room.schemaVersion != 1 || string.IsNullOrEmpty(room.id))
            throw new InvalidDataException("R1 room schema/id");
        if (room.width < 12 || room.height < 12 || room.width > 64 || room.height > 64)
            throw new InvalidDataException(room.id + ": size out of range");
        if (room.category != "NORMAL" && room.category != "CONNECTOR")
            throw new InvalidDataException(room.id + ": unsupported category " + room.category);
        if (room.category == "CONNECTOR" && room.combat)
            throw new InvalidDataException(room.id + ": a connector cannot be a combat fixture");
        if (room.exits == null || room.exits.Length == 0) throw new InvalidDataException(room.id + ": exits missing");
        HashSet<string> exits = new HashSet<string>(StringComparer.Ordinal);
        foreach (Exit exit in room.exits)
        {
            if (exit == null) throw new InvalidDataException(room.id + ": null exit");
            bool horizontal = exit.direction == "NORTH" || exit.direction == "SOUTH";
            bool valid = horizontal ? exit.x >= 2 && exit.x + 1 < room.width - 1
                && exit.y == (exit.direction == "NORTH" ? room.height : 0)
                : (exit.direction == "EAST" || exit.direction == "WEST") && exit.y >= 2 && exit.y + 1 < room.height - 1
                && exit.x == (exit.direction == "EAST" ? room.width : 0);
            int x = exit.direction == "EAST" ? room.width - 1 : exit.x;
            int y = exit.direction == "NORTH" ? room.height - 1 : exit.y;
            valid &= Walkable(room, x, y) && Walkable(room, x + (horizontal ? 1 : 0), y + (horizontal ? 0 : 1));
            if (!valid || !exits.Add(exit.direction + ":" + exit.x + "," + exit.y))
                throw new InvalidDataException(room.id + ": exit " + exit.direction + "@" + exit.x + "," + exit.y);
        }
        foreach (Rect wall in room.walls ?? new Rect[0])
            if (wall == null || wall.w < 1 || wall.h < 2 || wall.x < 0 || wall.y < 0
                || wall.x + wall.w > room.width || wall.y + wall.h > room.height)
                throw new InvalidDataException(room.id + ": wall rectangle out of bounds or native wall height below two cells");
        foreach (Rect pit in room.pits ?? new Rect[0])
            if (pit == null || pit.w < 1 || pit.h < 1 || pit.x < 0 || pit.y < 0
                || pit.x + pit.w > room.width || pit.y + pit.h > room.height)
                throw new InvalidDataException(room.id + ": pit rectangle out of bounds");
        foreach (Rect pit in room.pits ?? new Rect[0])
            foreach (Rect wall in room.walls ?? new Rect[0])
                if (wall != null && pit != null && pit.x < wall.x + wall.w && wall.x < pit.x + pit.w
                    && pit.y < wall.y + wall.h && wall.y < pit.y + pit.h)
                    throw new InvalidDataException(room.id + ": pit overlaps a wall rectangle");
        if (room.anchors == null || room.anchors.Length == 0) throw new InvalidDataException(room.id + ": anchors missing");
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        foreach (Anchor anchor in room.anchors)
        {
            if (anchor == null || string.IsNullOrEmpty(anchor.name) || !names.Add(anchor.name)
                || !Walkable(room, anchor.x, anchor.y) || !Walkable(room, anchor.x + 1, anchor.y)
                || !Walkable(room, anchor.x, anchor.y + 1) || !Walkable(room, anchor.x + 1, anchor.y + 1))
                throw new InvalidDataException(room.id + ": invalid or obstructed anchor " + (anchor == null ? "<null>" : anchor.name));
        }
        // GROUP is an intermediate junction, never a case's party spawn.
        // The main hub and all nine mechanism rooms still need four pads.
        if (room.id == "GROUP")
        {
            if (room.category != "CONNECTOR" || !names.Contains("center"))
                throw new InvalidDataException(room.id + ": connector center missing");
        }
        else
            for (int i = 0; i < 4; i++)
                if (!names.Contains("spawn" + i)) throw new InvalidDataException(room.id + ": missing spawn" + i);
        if (room.camera == null || room.camera.Length != 4 || room.camera[0] < 0 || room.camera[1] < 0
            || room.camera[2] <= room.camera[0] || room.camera[3] <= room.camera[1]
            || room.camera[2] > room.width || room.camera[3] > room.height)
            throw new InvalidDataException(room.id + ": camera bounds");
        HashSet<string> placeableIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (Placeable item in room.placeables ?? new Placeable[0])
            if (item == null || string.IsNullOrEmpty(item.id) || !placeableIds.Add(item.id)
                || !names.Contains(item.anchor) || (item.kind != "table" && item.kind != "minor" && item.kind != "chest" && item.kind != "spike" && item.kind != "pit" && item.kind != "flame" && item.kind != "shrine" && item.kind != "chandelier" && item.kind != "sawblade" && item.kind != "log" && item.kind != "cavein" && item.kind != "pickup" && item.kind != "door" && item.kind != "cursepot" && item.kind != "fireplace" && item.kind != "turret" && item.kind != "muncher" && item.kind != "flamepipe" && item.kind != "spinfire" && item.kind != "turretcart" && item.kind != "conveyor" && item.kind != "cartturret" && item.kind != "simpleturret"))
                throw new InvalidDataException(room.id + ": placeable id/kind/anchor");
        foreach (Enemy enemy in room.enemies ?? new Enemy[0]) ValidateEnemy(room, enemy);
        foreach (Wave wave in room.reinforcements ?? new Wave[0])
        {
            if (wave == null || wave.trigger != "ON_ENEMIES_CLEARED" || float.IsNaN(wave.delay)
                || float.IsInfinity(wave.delay) || wave.delay < 0 || wave.delay > 30
                || wave.enemies == null || wave.enemies.Length == 0 || !room.combat)
                throw new InvalidDataException(room.id + ": wave trigger/delay/enemies");
            foreach (Enemy enemy in wave.enemies) ValidateEnemy(room, enemy);
        }
    }

    private static void ValidateEnemy(Room room, Enemy enemy)
    {
        bool guidValid = false;
        try { guidValid = enemy != null && enemy.guid != null && enemy.guid.Length == 32
            && new Guid(enemy.guid).ToString("N") == enemy.guid; }
        catch (FormatException) { }
        if (!guidValid || !Walkable(room, enemy.x, enemy.y))
            throw new InvalidDataException(room.id + ": invalid enemy GUID/position");
    }

    // 声明的坑洞格：几何期望是 `CellType.PIT`（而非 FLOOR）。
    public static bool Pit(Room room, int x, int y)
    {
        if (x < 0 || y < 0 || x >= room.width || y >= room.height) return false;
        foreach (Rect pit in room.pits ?? new Rect[0])
            if (pit != null && x >= pit.x && y >= pit.y && x < pit.x + pit.w && y < pit.y + pit.h) return true;
        return false;
    }

    public static bool Walkable(Room room, int x, int y)
    {
        if (x < 0 || y < 0 || x >= room.width || y >= room.height) return false;
        foreach (Rect wall in room.walls ?? new Rect[0])
            if (wall != null && x >= wall.x && y >= wall.y && x < wall.x + wall.w && y < wall.y + wall.h) return false;
        return true;
    }
}

public static partial class TestFlowTopology
{
    [Serializable] public sealed class Document
    {
        public int schemaVersion;
        public Edge[] edges;
    }
    [Serializable] public sealed class Edge
    {
        public string parent;
        public string child;
        public string parentExit;
        public string childExit;
        public int parentExitIndex = -1;
        public int childExitIndex = -1;
    }
    public static void ValidateShape(Document doc)
    {
        if (doc == null || doc.schemaVersion != 1 || doc.edges == null || doc.edges.Length != 15)
            throw new InvalidDataException("flow.json: expected schema 1 and 15 tree edges");
        HashSet<string> expected = new HashSet<string>(new[] { "ENTRANCE", "EXIT", "T00HUB", "T00G1", "T00G2", "T00G3",
            "T01", "T02", "T03", "T04", "T05", "T06", "T07", "T08", "T09", "T10" }, StringComparer.Ordinal);
        HashSet<string> reached = new HashSet<string>(StringComparer.Ordinal);
        reached.Add("ENTRANCE");
        HashSet<string> ports = new HashSet<string>(StringComparer.Ordinal);
        foreach (Edge edge in doc.edges)
        {
            if (edge == null || !expected.Contains(edge.parent) || !expected.Contains(edge.child)
                || !reached.Contains(edge.parent) || !reached.Add(edge.child))
                throw new InvalidDataException("flow.json: disconnected/cyclic/unknown tree edge");
            string opposite = edge.parentExit == "NORTH" ? "SOUTH" : edge.parentExit == "SOUTH" ? "NORTH"
                : edge.parentExit == "EAST" ? "WEST" : edge.parentExit == "WEST" ? "EAST" : "";
            if (opposite.Length == 0 || edge.childExit != opposite || edge.parentExitIndex < -1 || edge.childExitIndex < -1)
                throw new InvalidDataException("flow.json: non-opposed exits or invalid exit index at " + edge.child);
            if (!ports.Add(edge.parent + "/" + edge.parentExit + "/" + Math.Max(0, edge.parentExitIndex))
                || !ports.Add(edge.child + "/" + edge.childExit + "/" + Math.Max(0, edge.childExitIndex)))
                throw new InvalidDataException("flow.json: reused exit at " + edge.child);
        }
        if (reached.Count != expected.Count) throw new InvalidDataException("flow.json: missing fixture rooms");
    }
}

[Serializable]
public sealed class R1WorkloadPlan
{
    public int schemaVersion;
    public string id;
    public int durationSeconds;
    public int effectiveCombatSeconds;
    public int residentEnemies;
    public int churnEnemies;
    public float churnIntervalSeconds;
    public int bankBurst;
    public int playerGunId;

    public void Validate()
    {
        if (schemaVersion != 1 || string.IsNullOrEmpty(id) || durationSeconds < 5 || durationSeconds > 240
            || residentEnemies < 1 || residentEnemies > 8 || churnEnemies < 1 || churnEnemies > 2
            || float.IsNaN(churnIntervalSeconds) || float.IsInfinity(churnIntervalSeconds)
            || churnIntervalSeconds < 1 || churnIntervalSeconds > durationSeconds
            || bankBurst < 1 || bankBurst > 12 || playerGunId < 0
            || effectiveCombatSeconds < 1 || effectiveCombatSeconds > durationSeconds)
            throw new InvalidDataException("Invalid R1 workload manifest");
    }
}
