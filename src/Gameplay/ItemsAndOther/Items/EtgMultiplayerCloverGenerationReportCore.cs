namespace EtgMultiplayer
{
    internal sealed class CloverGenerationReportCore
    {
        private uint cloverReportSequence;
        private float cloverReportTimer;
        private bool generationRemoteClover;

        internal bool RemoteForGeneration { get { return generationRemoteClover; } }

        internal uint BeginReport()
        {
            unchecked
            {
                if (++cloverReportSequence == 0) cloverReportSequence++;
            }
            return cloverReportSequence;
        }

        internal void ReportSent()
        {
            cloverReportTimer = 0.5f;
        }

        internal bool AdvanceReportTimer(float dt)
        {
            cloverReportTimer -= dt;
            return cloverReportTimer <= 0f;
        }

        internal void OpenGenerationSnapshot(bool remoteTeamHasClover)
        {
            generationRemoteClover = remoteTeamHasClover;
        }

        internal void IncludeCheckpointClover()
        {
            generationRemoteClover = true;
        }

        internal void ResetSession()
        {
            cloverReportSequence = 0;
            cloverReportTimer = 0f;
            generationRemoteClover = false;
        }
    }
}
