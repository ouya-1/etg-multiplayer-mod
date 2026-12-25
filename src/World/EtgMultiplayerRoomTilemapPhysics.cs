using System;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    internal static class RoomTilemapPhysicsCore
    {
        internal static bool TryGetUncachedCell(
            PhysicsEngine engine, int x, int y, DungeonData dungeonData, out CellData cell)
        {
            cell = null;
            if (engine == null || dungeonData == null || dungeonData.cellData == null)
                return false;
            if (x < 0 || x >= engine.m_cachedDungeonWidth || y < 0 || y >= engine.m_cachedDungeonHeight)
                return false;
            CellData[][] cells = dungeonData.cellData;
            if (x >= cells.Length) return false;
            CellData[] column = cells[x];
            if (column == null || y >= column.Length) return false;
            CellData candidate = column[y];
            if (candidate == null || candidate.HasCachedPhysicsTile) return false;
            cell = candidate;
            return true;
        }

        internal static tk2dTileMap ResolveCellTileMap(
            CellData cell, tk2dTileMap mainTileMap, tk2dTileMap fallbackTileMap)
        {
            if (cell == null) return fallbackTileMap;
            RoomHandler owner = cell.parentRoom != null ? cell.parentRoom : cell.nearestRoom;
            if (owner != null && owner.OverrideTilemap != null)
                return owner.OverrideTilemap;
            return mainTileMap != null ? mainTileMap : fallbackTileMap;
        }

        internal static int ResolveLayerIndex(tk2dTileMap tileMap, string layerName)
        {
            if (tileMap == null || tileMap.data == null || tileMap.data.tileMapLayers == null
                || tileMap.Layers == null)
                return -1;
            string name = string.IsNullOrEmpty(layerName) ? "Collision Layer" : layerName;
            int index = BraveUtility.GetTileMapLayerByName(name, tileMap);
            return index >= 0 && index < tileMap.Layers.Length ? index : -1;
        }

        internal static bool TryPrepareGetTile(
            bool sessionActive,
            PhysicsEngine engine,
            int x, int y,
            ref tk2dTileMap tileMap,
            ref int layer,
            string layerName,
            DungeonData dungeonData,
            tk2dTileMap mainTileMap,
            out tk2dTileMap savedEngineTileMap)
        {
            savedEngineTileMap = null;
            if (!sessionActive) return false;
            CellData cell;
            if (!TryGetUncachedCell(engine, x, y, dungeonData, out cell))
                return false;

            tk2dTileMap effective = ResolveCellTileMap(cell, mainTileMap, tileMap);
            if (effective == null) return false;
            if (effective == tileMap && effective == engine.TileMap) return false;

            int resolvedLayer = ResolveLayerIndex(effective, layerName);
            if (resolvedLayer < 0) return false;

            tileMap = effective;
            layer = resolvedLayer;
            if (engine.TileMap != effective)
            {
                savedEngineTileMap = engine.TileMap;
                engine.TileMap = effective;
            }
            return true;
        }

        internal static void RestoreEngineTileMap(PhysicsEngine engine, tk2dTileMap savedEngineTileMap)
        {
            if (savedEngineTileMap != null && engine != null)
                engine.TileMap = savedEngineTileMap;
        }

        internal static void RefreshRuntimeRoomPhysics(
            PhysicsEngine engine, DungeonData dungeonData, RoomHandler room)
        {
            if (dungeonData == null) return;
            if (engine != null)
            {
                engine.m_cachedDungeonWidth = dungeonData.Width;
                engine.m_cachedDungeonHeight = dungeonData.Height;
            }
            if (room == null || room.OverrideTilemap == null || room.area == null || dungeonData.cellData == null)
                return;
            CellData[][] cells = dungeonData.cellData;
            int minX = Math.Max(0, room.area.basePosition.x - 20);
            int maxX = Math.Min(cells.Length - 1, room.area.basePosition.x + room.area.dimensions.x + 20);
            int minY = Math.Max(0, room.area.basePosition.y - 20);
            int maxY = room.area.basePosition.y + room.area.dimensions.y + 20;
            for (int x = minX; x <= maxX; x++)
            {
                CellData[] column = cells[x];
                if (column == null) continue;
                int yLimit = Math.Min(column.Length - 1, maxY);
                for (int y = minY; y <= yLimit; y++)
                {
                    CellData cell = column[y];
                    if (cell != null && cell.parentRoom == room)
                    {
                        cell.HasCachedPhysicsTile = false;
                        cell.CachedPhysicsTile = null;
                    }
                }
            }
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private void InstallRoomTilemapPhysicsHooks(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(PhysicsEngine), "GetTile", new Type[] {
                    typeof(int), typeof(int), typeof(tk2dTileMap), typeof(int), typeof(string), typeof(DungeonData) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RoomTilemapPhysicsGetTilePrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RoomTilemapPhysicsGetTileFinalizer"));
        }

        public static void RoomTilemapPhysicsGetTilePrefix(
            PhysicsEngine __instance,
            int __0, int __1,
            ref tk2dTileMap __2, ref int __3,
            string __4, DungeonData __5,
            out tk2dTileMap __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            CellData cell;
            if (!RoomTilemapPhysicsCore.TryGetUncachedCell(__instance, __0, __1, __5, out cell))
                return;
            Dungeon dungeon = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.Dungeon : null;
            RoomTilemapPhysicsCore.TryPrepareGetTile(
                true,
                __instance,
                __0, __1,
                ref __2, ref __3,
                __4, __5,
                dungeon != null ? dungeon.MainTilemap : null,
                out __state);
        }

        public static Exception RoomTilemapPhysicsGetTileFinalizer(
            PhysicsEngine __instance, Exception __exception, tk2dTileMap __state)
        {
            RoomTilemapPhysicsCore.RestoreEngineTileMap(__instance, __state);
            return __exception;
        }

        static partial void OnDrillRuntimeRoomCreated(RoomHandler room)
        {
            Dungeon dungeon = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.Dungeon : null;
            if (dungeon == null || dungeon.data == null) return;
            PhysicsEngine engine = PhysicsEngine.HasInstance ? PhysicsEngine.Instance : null;
            RoomTilemapPhysicsCore.RefreshRuntimeRoomPhysics(engine, dungeon.data, room);
        }
    }
}
