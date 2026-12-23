namespace EtgMultiplayer
{
    internal sealed class MidRunJoinWarpIntentCore
    {
        private bool clientHotJoinWarpPending;
        private int clientHotJoinWarpFloor;

        internal bool Pending { get { return clientHotJoinWarpPending; } }
        internal int Floor { get { return clientHotJoinWarpFloor; } }

        internal void ObserveDescriptor(bool newSession, EtgMultiplayerPlugin.FloorDescriptor floor, bool recoveryRequired,
            bool hostResumeRequired, byte slot)
        {
            clientHotJoinWarpPending = newSession && !floor.restart && !floor.resume
                && !recoveryRequired && !hostResumeRequired
                && (floor.generation > 1 || floor.lobbyMembers == 0
                    || slot == 0 || (floor.lobbyMembers & (1 << slot)) == 0);
            clientHotJoinWarpFloor = clientHotJoinWarpPending ? floor.generation : 0;
        }

        internal void Reset()
        {
            clientHotJoinWarpPending = false;
            clientHotJoinWarpFloor = 0;
        }

        // A ghost handoff, initial-member tick or successful warp retains the last floor.
        internal void RetirePending()
        {
            clientHotJoinWarpPending = false;
        }
    }
}
