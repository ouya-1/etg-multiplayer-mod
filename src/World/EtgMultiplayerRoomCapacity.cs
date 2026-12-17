namespace EtgMultiplayer
{
    internal static class RoomCapacity
    {
        private const int MediumRoomMinWidth = 15;
        private const int MediumRoomMinHeight = 11;
        private const int SmallRoomMaxWidth = 11;

        internal static string DescribeRoomCapacity(Dungeonator.DungeonData data)
        {
            if (data == null || data.rooms == null) return "no data";
            int medium = 0, small = 0, other = 0;
            foreach (Dungeonator.RoomHandler room in data.rooms)
            {
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL)
                {
                    if (room.area.dimensions.x >= MediumRoomMinWidth && room.area.dimensions.y >= MediumRoomMinHeight) medium++;
                    else if (room.area.dimensions.x <= SmallRoomMaxWidth) small++;
                    else other++;
                }
            }
            return "medium+=" + medium + " mid=" + other + " small=" + small;
        }
    }
}
