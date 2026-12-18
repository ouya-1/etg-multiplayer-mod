namespace EtgMultiplayer
{
    internal sealed class GunSoulWorldReplayProgressCore
    {
        private uint gunSoulWorldHistoryApplied, gunSoulPersonalSequence;
        private bool gunSoulWorldRecovering, gunSoulWorldRecoveryReady;

        internal uint HistoryApplied { get { return gunSoulWorldHistoryApplied; } }
        internal uint PersonalSequence { get { return gunSoulPersonalSequence; } }
        internal bool Recovering { get { return gunSoulWorldRecovering; } }
        internal bool Ready { get { return gunSoulWorldRecoveryReady; } }

        internal void RestorePersonalSequence(uint sequence) { gunSoulPersonalSequence = sequence; }
        internal void CommitPersonalRevival(uint sequence) { gunSoulPersonalSequence = sequence; }
        internal void RecordAppliedHistory(uint history) { gunSoulWorldHistoryApplied = history; }

        internal bool BeginClientRecovery(bool isClient)
        {
            if (!isClient || gunSoulWorldRecovering) return false;
            gunSoulWorldRecovering = true;
            gunSoulWorldRecoveryReady = false;
            return true;
        }

        internal static bool AcceptsHistoryEnd(GunSoulResetWire.Frame current, GunSoulResetWire.Frame frame)
        {
            return current == null || frame.history > current.history
                || (frame.history == current.history && (frame.sequence > current.sequence
                    || (frame.sequence == current.sequence && (frame.phase > current.phase
                        || (frame.phase == current.phase && frame.topologyCut >= current.topologyCut)))));
        }

        internal void ObserveHistoryEnd(GunSoulResetWire.Frame frame, uint appliedTopology)
        {
            if (frame.history > gunSoulWorldHistoryApplied || frame.phase < 3
                || frame.topologyCut > appliedTopology) gunSoulWorldRecoveryReady = false;
        }

        internal void SetReady(bool ready) { gunSoulWorldRecoveryReady = ready; }

        internal void CompleteRecovery()
        {
            gunSoulWorldRecovering = false;
            gunSoulWorldRecoveryReady = false;
        }

        internal void ClearSequences() { gunSoulWorldHistoryApplied = gunSoulPersonalSequence = 0; }
    }
}
