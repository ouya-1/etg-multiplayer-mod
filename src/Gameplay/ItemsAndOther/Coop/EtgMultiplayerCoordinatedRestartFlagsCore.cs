namespace EtgMultiplayer
{
    internal sealed class CoordinatedRestartFlagsCore
    {
        private bool coordinatedRestart;
        private bool nextFloorRestartsRun;
        private bool pendingFoyerRestart;

        internal bool IsCoordinatingRestart { get { return coordinatedRestart; } }
        internal bool NextFloorRestartsRun { get { return nextFloorRestartsRun; } }
        internal bool FoyerRestartPending { get { return pendingFoyerRestart; } }

        internal void BeginNativeRestart() { coordinatedRestart = true; }
        internal void EndNativeRestart() { coordinatedRestart = false; }
        internal void MarkRelayNextFloor() { nextFloorRestartsRun = true; }
        internal void BeginHostFloor() { nextFloorRestartsRun = false; }
        internal void RequestFoyerRestart() { pendingFoyerRestart = true; }
        internal void ClearFoyerRequest() { pendingFoyerRestart = false; }
    }
}
