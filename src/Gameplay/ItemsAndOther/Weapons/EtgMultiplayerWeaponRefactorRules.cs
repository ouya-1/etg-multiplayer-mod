namespace EtgMultiplayer
{
    // Pure wire admission and last-applied sample rules; no view or Harmony state.
    internal static class WeaponRefactorRules
    {
        internal static bool FooterMatches(byte[] data, int footerOffset, int footerSize, byte revision)
        {
            return data.Length >= footerOffset + footerSize && data[footerOffset] == revision;
        }

        internal static bool TryRecordReloadSceneSequence(ref uint? lastPoseSequence, uint poseSequence)
        {
            if (lastPoseSequence == poseSequence) return false;
            lastPoseSequence = poseSequence;
            return true;
        }
    }
}
