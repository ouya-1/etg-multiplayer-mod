namespace EtgMultiplayer
{
    internal static class MapTeleportArrivalRules
    {
        private const float ArrivalWindow = 4f;

        internal static float Deadline(float now)
        {
            return now + ArrivalWindow;
        }

        internal static bool HasExpired(float now, float until)
        {
            return now >= until;
        }

        // Only sample the native return flag when a transition can establish dispatch evidence.
        internal static bool NeedsReturnEvidence(bool inTargetRoom, bool sawInputLock, bool couldReturn)
        {
            return inTargetRoom && !sawInputLock && !couldReturn;
        }

        internal static bool HasArrivalEvidence(bool inTargetRoom, bool sawInputLock, bool couldReturn,
            bool canReturnTeleport)
        {
            return inTargetRoom && (sawInputLock || (!couldReturn && canReturnTeleport));
        }

        internal static bool SameRoomComplete(bool canReturnTeleport, bool inputRecovered)
        {
            return canReturnTeleport && inputRecovered;
        }
    }
}
