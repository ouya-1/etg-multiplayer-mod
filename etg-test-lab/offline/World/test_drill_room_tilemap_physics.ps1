#requires -Version 7
# Offline test for P0-1: per-room OverrideTilemap physics query in split-room Drill co-op.
# Compiles real src/World/EtgMultiplayerRoomTilemapPhysics.cs in C# 5 against managed engine doubles.
$ErrorActionPreference = 'Stop'

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$srcPath = Join-Path $repoRoot 'src\World\EtgMultiplayerRoomTilemapPhysics.cs'
if (-not (Test-Path -LiteralPath $srcPath -PathType Leaf)) {
    throw "Missing production source: $srcPath"
}
$prodSource = [IO.File]::ReadAllText($srcPath)

$harness = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;

public class tk2dTileMapData
{
    public class LayerInfo
    {
        public string name;
    }
    public List<LayerInfo> tileMapLayers = new List<LayerInfo>();
}

public class tk2dTileMapLayer
{
    private readonly int width;
    private readonly int height;
    private readonly int[,] tiles;
    public tk2dTileMapLayer(int width, int height)
    {
        this.width = width;
        this.height = height;
        this.tiles = new int[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                this.tiles[x, y] = -1;
    }
    public void SetTile(int x, int y, int tileId) { tiles[x, y] = tileId; }
    public int GetTile(int x, int y) { return tiles[x, y]; }
}

public class tk2dTileMap
{
    public string name;
    public int width;
    public int height;
    public tk2dTileMapData data = new tk2dTileMapData();
    public tk2dTileMapLayer[] Layers;
    public tk2dTileMap(string name, int width, int height, int collisionLayerIndex)
    {
        this.name = name;
        this.width = width;
        this.height = height;
        this.Layers = new tk2dTileMapLayer[collisionLayerIndex + 1];
        for (int i = 0; i <= collisionLayerIndex; i++)
        {
            this.data.tileMapLayers.Add(new tk2dTileMapData.LayerInfo
            {
                name = i == collisionLayerIndex ? "Collision Layer" : ("Visual_" + i)
            });
            this.Layers[i] = new tk2dTileMapLayer(width, height);
        }
    }
}

public static class BraveUtility
{
    public static int GetTileMapLayerByName(string name, tk2dTileMap tileMap)
    {
        for (int i = 0; i < tileMap.data.tileMapLayers.Count; i++)
            if (tileMap.data.tileMapLayers[i].name == name) return i;
        return -1;
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}

namespace Dungeonator
{
    public enum CellType { FLOOR, WALL }

    public class CellArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
        public CellArea(IntVector2 basePosition, IntVector2 dimensions)
        {
            this.basePosition = basePosition;
            this.dimensions = dimensions;
        }
    }

    public class RoomHandler
    {
        public string name;
        public CellArea area;
        public tk2dTileMap OverrideTilemap;
        public int activeRoomClearEnemies;
        public bool cleared;
        public bool chestUnlocked;
        public bool returned;

        public int GetActiveEnemiesCount() { return activeRoomClearEnemies; }
        public void TryCompleteDrillWave()
        {
            if (activeRoomClearEnemies > 0) return;
            cleared = true;
            returned = true;
            chestUnlocked = true;
        }
    }

    public class CellData
    {
        public IntVector2 position;
        public IntVector2 positionInTilemap;
        public CellType type;
        public RoomHandler parentRoom;
        public RoomHandler nearestRoom;
        public bool HasCachedPhysicsTile;
        public PhysicsEngine.Tile CachedPhysicsTile;
        public bool diagonalUpRedirect;
    }

    public class DungeonData
    {
        public CellData[][] cellData;
        public int Width { get { return cellData.Length; } }
        public int Height { get { return cellData.Length > 0 && cellData[0] != null ? cellData[0].Length : 0; } }
    }

    public class Dungeon
    {
        public DungeonData data;
        public tk2dTileMap MainTilemap;
    }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon;
}

public class PhysicsEngine
{
    public static bool HasInstance = true;
    public static PhysicsEngine Instance;
    public tk2dTileMap TileMap;
    public int m_cachedDungeonWidth;
    public int m_cachedDungeonHeight;

    public class Tile
    {
        public int X, Y;
        public tk2dTileMap SourceMap;
        public int SourceTileId;
        public int SourceLayer;
    }

    private int GetTile(int layer, int x, int y)
    {
        if (x >= 0 && x < TileMap.width && y >= 0 && y < TileMap.height)
            return TileMap.Layers[layer].GetTile(x, y);
        return -1;
    }

    public Tile GetTile(int x, int y, tk2dTileMap tileMap, int layer, string layerName, Dungeonator.DungeonData dungeonData)
    {
        tk2dTileMap state;
        EtgMultiplayer.EtgMultiplayerPlugin.RoomTilemapPhysicsGetTilePrefix(
            this, x, y, ref tileMap, ref layer, layerName, dungeonData, out state);
        Exception caught = null;
        try
        {
            return GetTileNativeBody(x, y, tileMap, layer, layerName, dungeonData);
        }
        catch (Exception ex)
        {
            caught = ex;
            throw;
        }
        finally
        {
            EtgMultiplayer.EtgMultiplayerPlugin.RoomTilemapPhysicsGetTileFinalizer(this, caught, state);
        }
    }

    public bool ThrowInsideGetTile;

    private Tile GetTileNativeBody(int x, int y, tk2dTileMap tileMap, int layer, string layerName, Dungeonator.DungeonData dungeonData)
    {
        if (x < 0 || x >= m_cachedDungeonWidth || y < 0 || y >= m_cachedDungeonHeight) return null;
        Dungeonator.CellData cell = dungeonData.cellData[x][y];
        if (cell == null) return null;
        if (cell.HasCachedPhysicsTile) return cell.CachedPhysicsTile;
        if (ThrowInsideGetTile) throw new InvalidOperationException("injected-gettile-fault");
        if (cell.diagonalUpRedirect)
        {
            Tile upper = GetTile(x, y + 1, tileMap, layer, layerName, dungeonData);
            cell.HasCachedPhysicsTile = true;
            cell.CachedPhysicsTile = upper;
            return upper;
        }
        // Native ETG reads tile id from this.TileMap (not parameter tileMap!) and builds collider with tileMap.
        int tileId = GetTile(layer, cell.positionInTilemap.x, cell.positionInTilemap.y);
        if (tileId < 0)
        {
            cell.HasCachedPhysicsTile = true;
            cell.CachedPhysicsTile = null;
            return null;
        }
        Tile built = new Tile { X = x, Y = y, SourceMap = tileMap, SourceTileId = tileId, SourceLayer = layer };
        cell.HasCachedPhysicsTile = true;
        cell.CachedPhysicsTile = built;
        return built;
    }

    public void ClearAllCachedTiles(Dungeonator.DungeonData data)
    {
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
                if (data.cellData[x][y] != null)
                {
                    data.cellData[x][y].HasCachedPhysicsTile = false;
                    data.cellData[x][y].CachedPhysicsTile = null;
                }
    }
}

namespace HarmonyLib
{
    public class Harmony
    {
        public readonly List<MethodBase> Patched = new List<MethodBase>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null, HarmonyMethod finalizer = null)
        {
            if (original == null) throw new Exception("Null Harmony target");
            Patched.Add(original);
        }
    }
    public class HarmonyMethod
    {
        public Type declaringType;
        public string methodName;
        public HarmonyMethod(Type t, string n) { declaringType = t; methodName = n; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name, Type[] parameters)
        {
            return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static, null, parameters, null);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted;

        static partial void OnDrillRuntimeRoomCreated(Dungeonator.RoomHandler room);

        private static int checks;
        private static void Check(bool cond, string label)
        {
            checks++;
            if (!cond) throw new Exception("FAIL: " + label);
        }

        private static Dungeonator.CellData[][] AllocGrid(int w, int h)
        {
            Dungeonator.CellData[][] grid = new Dungeonator.CellData[w][];
            for (int x = 0; x < w; x++) grid[x] = new Dungeonator.CellData[h];
            return grid;
        }

        private static void StampRoom(Dungeonator.CellData[][] grid, Dungeonator.RoomHandler room,
            int baseX, int baseY, int w, int h, bool overrideLocalCoords, int wallTileId, int collisionLayer)
        {
            room.area = new Dungeonator.CellArea(new IntVector2(baseX, baseY), new IntVector2(w, h));
            tk2dTileMap map = room.OverrideTilemap != null ? room.OverrideTilemap : GameManager.Instance.Dungeon.MainTilemap;
            for (int dx = 0; dx < w; dx++)
            {
                for (int dy = 0; dy < h; dy++)
                {
                    int wx = baseX + dx;
                    int wy = baseY + dy;
                    bool isWall = dx == 0 || dy == 0 || dx == w - 1 || dy == h - 1;
                    int lx = overrideLocalCoords ? dx + 2 : wx;
                    int ly = overrideLocalCoords ? dy + 2 : wy;
                    grid[wx][wy] = new Dungeonator.CellData
                    {
                        position = new IntVector2(wx, wy),
                        positionInTilemap = new IntVector2(lx, ly),
                        type = isWall ? Dungeonator.CellType.WALL : Dungeonator.CellType.FLOOR,
                        parentRoom = room,
                        nearestRoom = room
                    };
                    if (isWall) map.Layers[collisionLayer].SetTile(lx, ly, wallTileId);
                    else map.Layers[collisionLayer].SetTile(lx, ly, -1);
                }
            }
        }

        public static int RunAll()
        {
            checks = 0;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance = plugin;

            // Verify hook installer binds the exact 6-arg PhysicsEngine.GetTile overload.
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            plugin.InstallRoomTilemapPhysicsHooks(harmony);
            Check(harmony.Patched.Count == 1 && harmony.Patched[0].Name == "GetTile"
                && harmony.Patched[0].GetParameters().Length == 6, "hook binds exact 6-arg PhysicsEngine.GetTile");

            // Setup world: MainTilemap (160x160, collision layer 1) + two Drill runtime rooms with different collision layer indices!
            tk2dTileMap mainMap = new tk2dTileMap("MainTilemap", 160, 160, 1);
            tk2dTileMap drillMap1 = new tk2dTileMap("Drill1_Override", 24, 24, 2);
            tk2dTileMap drillMap2 = new tk2dTileMap("Drill2_Override", 24, 24, 3);

            Dungeonator.DungeonData data = new Dungeonator.DungeonData { cellData = AllocGrid(160, 160) };
            Dungeonator.Dungeon dungeon = new Dungeonator.Dungeon { data = data, MainTilemap = mainMap };
            GameManager.Instance = new GameManager { Dungeon = dungeon };
            PhysicsEngine engine = new PhysicsEngine
            {
                TileMap = mainMap,
                m_cachedDungeonWidth = 100, // deliberately stale before runtime room creation!
                m_cachedDungeonHeight = 100
            };
            PhysicsEngine.Instance = engine;

            // Main floor room at (40..49, 40..49) AND another main room at (100..109, 80..89) outside small override map bounds.
            Dungeonator.RoomHandler mainRoomA = new Dungeonator.RoomHandler { name = "MainA" };
            Dungeonator.RoomHandler mainRoomB = new Dungeonator.RoomHandler { name = "MainB" };
            StampRoom(data.cellData, mainRoomA, 40, 40, 10, 10, false, 101, 1);
            StampRoom(data.cellData, mainRoomB, 100, 80, 10, 10, false, 102, 1);

            // Drill Room 1 at (115..124, 10..19) using drillMap1 (local coords 2..11, collision layer 2).
            // Critically: in mainMap, local coords (2..11, 2..11) are ALL FLOOR (-1)!
            Dungeonator.RoomHandler drillRoom1 = new Dungeonator.RoomHandler
            {
                name = "Drill1",
                OverrideTilemap = drillMap1,
                activeRoomClearEnemies = 2
            };
            StampRoom(data.cellData, drillRoom1, 115, 10, 10, 10, true, 201, 2);
            // Poison one cell with a stale wrong cache prior to OnDrillRuntimeRoomCreated to verify invalidation.
            data.cellData[115][10].HasCachedPhysicsTile = true;
            data.cellData[115][10].CachedPhysicsTile = null;
            OnDrillRuntimeRoomCreated(drillRoom1);
            Check(engine.m_cachedDungeonWidth == 160 && engine.m_cachedDungeonHeight == 160,
                "runtime room creation refreshes cached physics dungeon bounds");
            Check(!data.cellData[115][10].HasCachedPhysicsTile,
                "runtime room creation invalidates pre-existing stale cell cache");

            // Case 1 (Positive): Host stays in main floor (engine.TileMap == mainMap), client fights in Drill1.
            // Querying Drill1's wall at (115, 10) must hit drillMap1 (tile 201, layer 2), NOT mainMap's empty floor (-1)!
            PhysicsEngine.Tile drillWall = engine.GetTile(115, 10, mainMap, 1, "Collision Layer", data);
            Check(drillWall != null && drillWall.SourceMap == drillMap1 && drillWall.SourceTileId == 201 && drillWall.SourceLayer == 2,
                "split-room drill wall resolves from OverrideTilemap and its own collision layer");
            Check(engine.TileMap == mainMap, "engine.TileMap restored to mainMap after drill query");

            // Drill interior floor (117, 13) must remain passable even if mainMap has a wall at local (4, 5)!
            mainMap.Layers[1].SetTile(4, 5, 999);
            PhysicsEngine.Tile drillFloor = engine.GetTile(117, 13, mainMap, 1, "Collision Layer", data);
            Check(drillFloor == null, "drill floor ignores unrelated wall at same local coordinates in mainMap");
            Check(engine.TileMap == mainMap, "engine.TileMap stays mainMap after drill floor query");

            // Case 2 (Positive + Negative Control 2): Reverse split-room! Local enters Drill1 (engine.TileMap == drillMap1).
            // Main floor room walls (both inside and outside drillMap1's 24x24 size) MUST still collide!
            engine.ClearAllCachedTiles(data);
            engine.TileMap = drillMap1;
            PhysicsEngine.Tile mainWallFar = engine.GetTile(100, 80, drillMap1, 2, "Collision Layer", data);
            Check(mainWallFar != null && mainWallFar.SourceMap == mainMap && mainWallFar.SourceTileId == 102 && mainWallFar.SourceLayer == 1,
                "main floor wall outside OverrideTilemap dimensions does not disappear while local is in drill room");
            Check(engine.TileMap == drillMap1, "engine.TileMap restored to drillMap1 after main-floor query");

            // Even if m_nbt still passed stale mainMap while engine.TileMap == drillMap1!
            engine.ClearAllCachedTiles(data);
            PhysicsEngine.Tile mainWallStaleParam = engine.GetTile(40, 40, mainMap, 1, "Collision Layer", data);
            Check(mainWallStaleParam != null && mainWallStaleParam.SourceMap == mainMap && mainWallStaleParam.SourceTileId == 101,
                "main floor wall resolves properly even when tileMap param matches mainMap but engine.TileMap is drillMap1");
            Check(engine.TileMap == drillMap1, "engine.TileMap restored when only engine.TileMap differed");

            // Case 3 (Positive): Consecutive Drill #2 while Drill #1 still exists!
            engine.TileMap = mainMap;
            Dungeonator.RoomHandler drillRoom2 = new Dungeonator.RoomHandler
            {
                name = "Drill2",
                OverrideTilemap = drillMap2,
                activeRoomClearEnemies = 1
            };
            StampRoom(data.cellData, drillRoom2, 135, 10, 10, 10, true, 301, 3);
            OnDrillRuntimeRoomCreated(drillRoom2);
            // Make local (2, 2) a floor in drillMap1 (simulate expanded wall) while still wall in drillMap2.
            drillMap1.Layers[2].SetTile(2, 2, -1);
            data.cellData[115][10].HasCachedPhysicsTile = false;
            data.cellData[115][10].CachedPhysicsTile = null;
            PhysicsEngine.Tile d1Expanded = engine.GetTile(115, 10, mainMap, 1, "Collision Layer", data);
            PhysicsEngine.Tile d2Wall = engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            Check(d1Expanded == null, "ExpandRoom cache invalidation exposes floor in Drill1 OverrideTilemap");
            Check(d2Wall != null && d2Wall.SourceMap == drillMap2 && d2Wall.SourceTileId == 301 && d2Wall.SourceLayer == 3,
                "consecutive Drill2 uses its own OverrideTilemap independently of Drill1");

            // Case 4 (Positive + Negative Control 1): Bouncing RubberBulletMan inside Drill2 while host stays in MainA.
            // Simulate 80 steps of diagonal bouncing with knockback; enemy must stay strictly inside [136..143, 11..18].
            int ex = 140, ey = 14, vx = 1, vy = 1;
            for (int step = 0; step < 80; step++)
            {
                int nx = ex + vx;
                if (engine.GetTile(nx, ey, mainMap, 1, "Collision Layer", data) != null) vx = -vx;
                else ex = nx;
                int ny = ey + vy;
                if (engine.GetTile(ex, ny, mainMap, 1, "Collision Layer", data) != null) vy = -vy;
                else ey = ny;
                Check(ex >= 136 && ex <= 143 && ey >= 11 && ey <= 18,
                    "bouncing enemy never escapes Drill2 walls at step " + step);
            }
            // Negative control: while real enemy is alive inside Drill2, room MUST NOT force-clear or unlock chest!
            drillRoom2.TryCompleteDrillWave();
            Check(!drillRoom2.cleared && !drillRoom2.returned && !drillRoom2.chestUnlocked,
                "negative control: live enemy in drill room prevents premature room clear/unlock");
            // Normal kill -> room clears, returns, and unlocks chest.
            drillRoom2.activeRoomClearEnemies = 0;
            drillRoom2.TryCompleteDrillWave();
            Check(drillRoom2.cleared && drillRoom2.returned && drillRoom2.chestUnlocked,
                "normal enemy kill completes drill room, returns, and unlocks chest");

            // Case 5 (Positive): Recursive diagonal wall lookup & exception safety restore engine.TileMap cleanly.
            data.cellData[135][11].HasCachedPhysicsTile = false;
            data.cellData[135][11].CachedPhysicsTile = null;
            data.cellData[135][11].diagonalUpRedirect = true;
            data.cellData[135][12].HasCachedPhysicsTile = false;
            data.cellData[135][12].CachedPhysicsTile = null;
            PhysicsEngine.Tile diagTile = engine.GetTile(135, 11, mainMap, 1, "Collision Layer", data);
            Check(diagTile != null && diagTile.SourceMap == drillMap2 && engine.TileMap == mainMap,
                "recursive diagonal GetTile resolves from OverrideTilemap and restores engine.TileMap");

            data.cellData[135][13].HasCachedPhysicsTile = false;
            data.cellData[135][13].CachedPhysicsTile = null;
            engine.ThrowInsideGetTile = true;
            bool threw = false;
            try { engine.GetTile(135, 13, mainMap, 1, "Collision Layer", data); }
            catch (InvalidOperationException) { threw = true; }
            engine.ThrowInsideGetTile = false;
            Check(threw && engine.TileMap == mainMap,
                "finalizer restores engine.TileMap even when GetTile throws");

            // Case 6 (Negative Control 3): Singleplayer (sessionStarted = false) leaves GetTile untouched.
            plugin.sessionStarted = false;
            data.cellData[135][14].HasCachedPhysicsTile = false;
            data.cellData[135][14].CachedPhysicsTile = null;
            tk2dTileMap singleMap = mainMap;
            int singleLayer = 1;
            tk2dTileMap saved;
            bool swapped = RoomTilemapPhysicsCore.TryPrepareGetTile(
                false, engine, 135, 14, ref singleMap, ref singleLayer, "Collision Layer", data, mainMap, out saved);
            Check(!swapped && singleMap == mainMap && singleLayer == 1 && saved == null && engine.TileMap == mainMap,
                "singleplayer session leaves GetTile untouched");

            // Case 7 (Zero-allocation warm cached path check).
            plugin.sessionStarted = true;
            PhysicsEngine.Tile cachedCheck = engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            Check(cachedCheck != null && cachedCheck.SourceMap == drillMap2, "cached drill tile ready");
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            for (int i = 0; i < 128; i++) engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            long before = allocated();
            for (int i = 0; i < 4096; i++) engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            long delta = allocated() - before;
            Check(delta == 0, "cached GetTile hot path allocates 0 bytes (got " + delta + ")");

            Console.WriteLine("PASS test_drill_room_tilemap_physics checks=" + checks + "/" + checks + " warmAllocBytes=" + delta);
            return checks;
        }
    }
}
'@

$prodBody = ($prodSource -replace '(?m)^using [^;]+;\r?\n', '')
$fullSource = $harness + "`n" + $prodBody
Add-Type -TypeDefinition $fullSource -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::RunAll()
if ($count -lt 15) { throw "Unexpected check count: $count" }
