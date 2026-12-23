namespace EtgMultiplayer
{
    internal sealed class HiddenFloorTransitionWitnessCore
    {
        private bool hiddenFloorHadLivingRemote;
        private bool masteryHiddenFloorTransitionTriggered;

        internal bool TransitionTriggered
        {
            get { return masteryHiddenFloorTransitionTriggered; }
        }

        internal void ObserveLivingRemote()
        {
            hiddenFloorHadLivingRemote = true;
        }

        // Only the first empty scan ends a populated period and needs to clear dwell.
        internal bool EndLivingRemotePeriod()
        {
            if (!hiddenFloorHadLivingRemote) return false;
            hiddenFloorHadLivingRemote = false;
            return true;
        }

        internal void MarkTransitionTriggered()
        {
            masteryHiddenFloorTransitionTriggered = true;
        }

        internal void ClearTemplateTransition()
        {
            masteryHiddenFloorTransitionTriggered = false;
        }
    }
}
