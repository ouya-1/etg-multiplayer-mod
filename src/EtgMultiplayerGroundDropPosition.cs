using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class GroundDropPosition
    {
        internal static bool TryResolve(RoomHandler room, Vector2 requested, bool recorded, out Vector2 position)
        {
            position = requested;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null || dungeon.data == null) return false;
            DungeonData data = dungeon.data;
            int horizontal = Mathf.FloorToInt(requested.x), vertical = Mathf.FloorToInt(requested.y);
            if (data.CheckInBoundsAndValid(horizontal, vertical))
            {
                CellData cell = data[horizontal, vertical];
                if (recorded && cell.type == CellType.FLOOR) return true;
                if (!recorded && cell.type == CellType.FLOOR && !cell.isOccupied && !cell.containsTrap
                    && !cell.isExitCell && cell.parentRoom == room) return true;
            }
            if (room == null) return false;
            float nearest = float.MaxValue;
            bool found = false;
            for (int column = room.area.basePosition.x; column < room.area.basePosition.x + room.area.dimensions.x; column++)
                for (int row = room.area.basePosition.y; row < room.area.basePosition.y + room.area.dimensions.y; row++)
                {
                    if (!data.CheckInBoundsAndValid(column, row)) continue;
                    CellData cell = data[column, row];
                    if (cell.type != CellType.FLOOR || cell.isOccupied || cell.containsTrap
                        || cell.isExitCell || cell.parentRoom != room) continue;
                    Vector2 candidate = new Vector2(column + 0.5f, row + 0.5f);
                    float distance = (candidate - requested).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    position = candidate;
                    found = true;
                }
            return found;
        }
    }
}
