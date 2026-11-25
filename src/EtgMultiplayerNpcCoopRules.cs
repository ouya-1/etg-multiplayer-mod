namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for online NPC interactions: local co-op Cultist lockout, Lost Adventurer map-reveal events,
    /// Gunsling King teammate-cleared target detection, synthetic room event suppression, and shop ForceSteal gating.
    /// </summary>
    internal static class NpcCoopRules
    {
        /// <summary>
        /// Returns true when the foyer Co-op Cultist flag must be hidden/disabled while in an online lobby or session.
        /// </summary>
        internal static bool ShouldDisableLocalCoopCultist(
            bool hosting, bool isClient, bool sessionStarted, bool isCoopCharacter, bool currentlyLocalCoop)
        {
            return (hosting || isClient || sessionStarted) && isCoopCharacter && !currentlyLocalCoop;
        }

        /// <summary>
        /// Returns true when ChangeCoopMode must be blocked to prevent online sessions from switching to local co-op.
        /// </summary>
        internal static bool ShouldBlockChangeCoopMode(
            bool hosting, bool isClient, bool sessionStarted, bool isTestCoopValid, bool targetCoopMode)
        {
            return (hosting || isClient || sessionStarted) && (isTestCoopValid || targetCoopMode);
        }

        /// <summary>
        /// Returns true when Minimap.RevealMinimapRoom newly revealed a locally OBSCURED room and should notify Dungeon.OnAnyRoomVisited.
        /// </summary>
        internal static bool ShouldFireLostAdventurerRoomVisited(
            bool sessionStarted, bool newlyRevealedOnMap, bool isLocallyObscured)
        {
            return sessionStarted && newlyRevealedOnMap && isLocallyObscured;
        }

        /// <summary>
        /// Returns true when a Gunsling King target room is already explored by the party and has no remaining active enemies.
        /// </summary>
        internal static bool IsGunslingTargetAlreadyCleared(
            bool isLocallyVisible, bool exploredByParty, bool hasActiveRoomClearEnemies)
        {
            return (isLocallyVisible || exploredByParty) && !hasActiveRoomClearEnemies;
        }

        /// <summary>
        /// Returns true when a synthetic remote room entry/exit must suppress TalkDoerLite.PlayerEnteredRoom/PlayerExitedRoom.
        /// </summary>
        internal static bool ShouldSuppressSyntheticNpcRoomEvent(bool sessionStarted, bool isSyntheticRemoteRoomEvent)
        {
            return sessionStarted && isSyntheticRemoteRoomEvent;
        }

        /// <summary>
        /// Returns true when ShopItemController.ForceSteal is allowed to execute for the local interacting player.
        /// </summary>
        internal static bool ShouldAllowLocalShopForceSteal(bool sessionStarted, bool canUseLocalNpc)
        {
            return !sessionStarted || canUseLocalNpc;
        }
    }
}
