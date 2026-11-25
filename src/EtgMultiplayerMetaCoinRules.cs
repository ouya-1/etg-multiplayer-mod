namespace EtgMultiplayer
{
    internal static class MetaCoinRules
    {
        /// <summary>
        /// Blocks native OnPreCollision latch/pickup for meta currency (Hegemony Credits) when
        /// touched by a remote ghost or while loading/in foyer, keeping the local PrimaryPlayer's
        /// own copy collectable.
        /// </summary>
        public static bool ShouldBlockMetaCollision(bool hasPlayer, bool isPrimaryPlayer, bool isFoyer,
            bool isLoadingLevel, bool isClientLoading)
        {
            return hasPlayer && (!isPrimaryPlayer || isFoyer || isLoadingLevel || isClientLoading);
        }

        /// <summary>
        /// Host copies of meta currency are personal to the host player; once the host has picked
        /// up its own copy, TickCurrency must not treat pickup == null as a native expiry event.
        /// </summary>
        public static bool ShouldSkipHostExpiryScan(bool isMeta, bool localCollectedMeta)
        {
            return isMeta && localCollectedMeta;
        }

        /// <summary>
        /// Host spawn resend continues within the resend window for meta currency even after the
        /// host has picked up its own local copy (using the recorded position).
        /// </summary>
        public static bool ShouldAllowHostSpawnResend(bool isMeta, bool hasLivePickup)
        {
            return isMeta || hasLivePickup;
        }

        /// <summary>
        /// Suppresses re-materializing a client meta-currency replica from late spawns or baselines
        /// once this client has already collected that coin on the current floor.
        /// </summary>
        public static bool ShouldSuppressClientMetaReplica(bool alreadyCollectedLocally)
        {
            return alreadyCollectedLocally;
        }

        /// <summary>
        /// Meta currency is collected per player locally and must never be redirected toward or
        /// frozen by remote players' PickupMover state.
        /// </summary>
        public static bool ShouldAttractMetaToRemote(bool isMeta)
        {
            return !isMeta;
        }
    }
}
