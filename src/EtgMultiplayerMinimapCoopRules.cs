namespace EtgMultiplayer
{
    /// <summary>
    /// Pure multiplayer minimap rules shared by runtime hooks and offline verification.
    /// </summary>
    public static class MinimapCoopRules
    {
        /// <summary>
        /// Returns true when Minimap.GetCameraBasePosition needs a safe fallback because the
        /// single local player marker was skipped while downed (0/0 = NaN) or produced NaN.
        /// </summary>
        public static bool ShouldFallbackMinimapCameraBasePosition(
            bool sessionStarted,
            bool localDowned,
            bool resultIsNaN)
        {
            return resultIsNaN || (sessionStarted && localDowned);
        }

        /// <summary>
        /// Keeps the local player's current-room highlight active when a remote reveal runs for
        /// the room the local player is currently occupying.
        /// </summary>
        public static bool ResolveRevealIsCurrentRoom(
            bool sessionStarted,
            bool requestedIsCurrentRoom,
            bool isLocalCurrentRoom)
        {
            return requestedIsCurrentRoom || (sessionStarted && isLocalCurrentRoom);
        }

        /// <summary>
        /// Returns true when a party-explored room that is still locally obscured should be
        /// painted as visited on the minimap tilemap with standard room borders instead of blank
        /// cells plus a current-room border.
        /// </summary>
        public static bool ShouldPaintPartyExploredObscuredRoom(
            bool sessionStarted,
            bool isPartyExplored,
            bool isLocalCurrentRoom,
            bool isObscured,
            bool isSecretRoom)
        {
            return sessionStarted
                && isPartyExplored
                && !isLocalCurrentRoom
                && isObscured
                && !isSecretRoom;
        }

        /// <summary>
        /// Returns true when a room is known/explored enough for a living teammate inside it
        /// to light up and activate the room's teleporter.
        /// </summary>
        public static bool IsRoomEligibleForTeammateTeleporter(
            bool roomLocallyVisible,
            bool roomRevealedOnMap,
            bool roomExploredByParty)
        {
            return roomLocallyVisible || roomRevealedOnMap || roomExploredByParty;
        }

        /// <summary>
        /// Returns true on a client when authoritative room state reports the room is still
        /// sealed or has active enemies, preventing premature teleporter activation.
        /// </summary>
        public static bool ShouldBlockClientRemoteTeleporterByNetworkState(
            bool isClient,
            bool hasNetworkState,
            bool networkRoomSealed,
            int networkRoomEnemies)
        {
            return isClient && hasNetworkState && (networkRoomSealed || networkRoomEnemies > 0);
        }

        /// <summary>
        /// Hides remote teammate minimap markers whenever the peer's presentation is hidden or
        /// the room explicitly disables minimap updates.
        /// </summary>
        public static bool ShouldShowRemoteMinimapMarker(
            bool presentationVisible,
            bool roomPreventsMinimapUpdates)
        {
            return presentationVisible && !roomPreventsMinimapUpdates;
        }

        /// <summary>
        /// Aligns remote minimap marker floor tracking with ghost presentation floor hysteresis.
        /// </summary>
        public static bool ShouldTrackRemoteMinimapOnFloor(
            bool sameFloorNow,
            float floorMismatchSeconds,
            float floorMismatchGraceSeconds)
        {
            return sameFloorNow || floorMismatchSeconds < floorMismatchGraceSeconds;
        }

        /// <summary>
        /// Returns true when an abandoned client boss-intro minimap lock should be released so the
        /// minimap is not left stuck hidden after disconnect, foyer return, or level transitions.
        /// </summary>
        public static bool ShouldReleaseAbandonedBossIntroMinimap(
            bool hasBossIntroMinimap,
            bool clientBossIntroActive,
            bool sessionStarted,
            bool isLoadingLevel,
            bool isFoyer)
        {
            return hasBossIntroMinimap
                && (!clientBossIntroActive || !sessionStarted || isLoadingLevel || isFoyer);
        }
    }
}
