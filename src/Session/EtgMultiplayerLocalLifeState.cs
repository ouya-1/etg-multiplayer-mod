namespace EtgMultiplayer
{
    // Owner-local state only. Native restore can clear Downed before Phase changes;
    // completing recovery leaves its start intact until a floor or session reset.
    internal sealed class EtgMultiplayerLocalLifeState
    {
        internal bool Downed { get; private set; }
        internal byte Phase { get; private set; }
        internal float RecoveryStart { get; private set; }

        internal EtgMultiplayerLocalLifeState(byte alivePhase)
        {
            Phase = alivePhase;
        }

        internal void SetDowned(bool downed)
        {
            Downed = downed;
        }

        internal void SetPhase(byte phase)
        {
            Phase = phase;
        }

        internal void SetRecoveryStart(float startTime)
        {
            RecoveryStart = startTime;
        }
    }
}
