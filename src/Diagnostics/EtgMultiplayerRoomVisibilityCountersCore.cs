namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerRoomVisibilityCountersCore
    {
        private long roomVisSuppressedOnPlayerExit;
        private long roomVisSuppressedOnInvisible;
        private long roomVisSuppressedUnknownTarget;
        private long roomVisOccupancyForced;

        internal long SuppressedOnPlayerExit { get { return roomVisSuppressedOnPlayerExit; } }
        internal long SuppressedOnInvisible { get { return roomVisSuppressedOnInvisible; } }
        internal long SuppressedUnknownTarget { get { return roomVisSuppressedUnknownTarget; } }
        internal long OccupancyForced { get { return roomVisOccupancyForced; } }

        internal void NoteSuppression(string target)
        {
            if (target == "PlayerExit") roomVisSuppressedOnPlayerExit++;
            else if (target == "OnBecameInvisible") roomVisSuppressedOnInvisible++;
            else roomVisSuppressedUnknownTarget++;
        }

        internal void NoteForcedOccupancy()
        {
            roomVisOccupancyForced++;
        }

        internal void ResetWindow()
        {
            roomVisSuppressedOnPlayerExit = 0;
            roomVisSuppressedOnInvisible = 0;
            roomVisSuppressedUnknownTarget = 0;
            roomVisOccupancyForced = 0;
        }
    }
}
