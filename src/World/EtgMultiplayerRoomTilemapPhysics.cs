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

        internal static void RefreshRuntimeRoomPhysics(
            PhysicsEngine engine, DungeonData dungeonData, RoomHandler room)
        {
            if (room.OverrideTilemap == null || dungeonData.cellData == null) return;
            if (engine != null)
            {
                engine.m_cachedDungeonWidth = dungeonData.Width;
                engine.m_cachedDungeonHeight = dungeonData.Height;
            }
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
        public struct RoomTilemapQueryState
        {
            internal bool Swapped;
            internal tk2dTileMap SavedEngineTileMap;
        }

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
            out RoomTilemapQueryState __state)
        {
            __state = default(RoomTilemapQueryState);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            CellData cell;
            if (!RoomTilemapPhysicsCore.TryGetUncachedCell(__instance, __0, __1, __5, out cell))
                return;
            Dungeon dungeon = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.Dungeon : null;
            tk2dTileMap effective = RoomTilemapPhysicsCore.ResolveCellTileMap(
                cell, dungeon != null ? dungeon.MainTilemap : null, __2);
            if (effective == null || (effective == __2 && effective == __instance.TileMap)) return;
            int layer = RoomTilemapPhysicsCore.ResolveLayerIndex(effective, __4);
            if (layer < 0) return;

            __2 = effective;
            __3 = layer;
            // The native three-argument tile reader always uses the engine field.
            if (__instance.TileMap == effective) return;
            __state.SavedEngineTileMap = __instance.TileMap;
            __state.Swapped = true;
            __instance.TileMap = effective;
        }

        public static Exception RoomTilemapPhysicsGetTileFinalizer(
            PhysicsEngine __instance, Exception __exception, RoomTilemapQueryState __state)
        {
            if (__state.Swapped) __instance.TileMap = __state.SavedEngineTileMap;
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
