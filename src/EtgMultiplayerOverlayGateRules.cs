namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for suppressing world and team HUD overlays during modal game screens.
    /// </summary>
    internal static class OverlayGateRules
    {
        /// <summary>
        /// Returns true when world tips and team HUD should stay hidden behind pause, fullscreen map, or Ammonomicon.
        /// </summary>
        internal static bool ShouldSuppressWorldHudOverlay(
            bool gamePaused,
            bool personalPause,
            bool minimapFullscreen,
            bool ammonomiconOpen)
        {
            return gamePaused || personalPause || minimapFullscreen || ammonomiconOpen;
        }
    }
}
