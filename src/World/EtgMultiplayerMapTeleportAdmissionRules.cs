namespace EtgMultiplayer
{
    internal static class MapTeleportAdmissionRules
    {
        internal static bool IsTutorialTarget(string roomName)
        {
            return string.Equals(roomName, "Tutorial_Room_0065_teleporter",
                System.StringComparison.OrdinalIgnoreCase);
        }

        internal static bool MayUseTutorialBypass(bool tutorialTarget, bool inTarget)
        {
            return tutorialTarget && inTarget;
        }

        internal static bool CanDispatchTraveller(bool nativeDoorsOpen, bool tutorialTarget, bool sameRoom)
        {
            return nativeDoorsOpen || MayUseTutorialBypass(tutorialTarget, sameRoom);
        }

        internal static bool CanGrantHostRoom(bool roomOpen, bool nativeExitOpen)
        {
            return roomOpen && nativeExitOpen;
        }

        internal static bool ValidHostCoordinates(float x, float y)
        {
            return x == System.Math.Floor(x) && y == System.Math.Floor(y)
                && x >= -100000f && x <= 100000f && y >= -100000f && y <= 100000f;
        }

        // Call only after ValidHostCoordinates has checked integral, bounded coordinates.
        internal static bool IsExactBaseCell(int baseX, int baseY, float x, float y)
        {
            return baseX == (int)x && baseY == (int)y;
        }
    }
}
