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

        public const float TeammateMinimapHoverMinRadius = 0.75f;
        public const float TeammateMinimapHoverExtentScale = 1.15f;

        /// <summary>
        /// Computes the minimap-world hit radius around a remote teammate icon from its sprite
        /// half-extent, enforcing a comfortable minimum click/hover target.
        /// </summary>
        public static float ResolveTeammateHoverRadius(float maxSpriteHalfExtent)
        {
            if (float.IsNaN(maxSpriteHalfExtent) || float.IsInfinity(maxSpriteHalfExtent)
                || maxSpriteHalfExtent <= 0f)
            {
                return TeammateMinimapHoverMinRadius;
            }
            float scaled = maxSpriteHalfExtent * TeammateMinimapHoverExtentScale;
            return scaled > TeammateMinimapHoverMinRadius ? scaled : TeammateMinimapHoverMinRadius;
        }

        /// <summary>
        /// Returns true when the local player is allowed to initiate a minimap teammate teleport.
        /// Default policy: alive, out of combat, not in a minecart, and able to leave the current room.
        /// </summary>
        public static bool CanLocalPlayerInitiateTeammateTeleport(
            bool sessionStarted,
            bool isLoadingLevel,
            bool isFoyer,
            bool preventAllTeleports,
            bool displayingConversationBar,
            bool localDowned,
            bool localInCombat,
            bool localInMinecart,
            bool localRoomValid,
            bool localRoomPreventsLeaving,
            bool localRoomCanTeleportFrom,
            bool localCartActive)
        {
            return sessionStarted
                && !isLoadingLevel
                && !isFoyer
                && !preventAllTeleports
                && !displayingConversationBar
                && !localDowned
                && !localInCombat
                && !localInMinecart
                && localRoomValid
                && !localRoomPreventsLeaving
                && localRoomCanTeleportFrom
                && !localCartActive;
        }

        /// <summary>
        /// Returns true when a remote teammate on the minimap is a valid teleport destination.
        /// Default policy: another slot on the same floor, visible marker, alive (not downed),
        /// in a valid open/non-combat room that allows minimap display and normal teleport access.
        /// </summary>
        public static bool CanTargetTeammateForMinimapTeleport(
            int targetSlot,
            int localSlot,
            bool sameFloor,
            bool markerVisible,
            bool targetDowned,
            bool targetRoomValid,
            bool targetRoomOpen,
            bool targetRoomPreventsMinimap,
            bool targetRoomCanTeleportFrom)
        {
            return targetSlot >= 0
                && targetSlot != localSlot
                && sameFloor
                && markerVisible
                && !targetDowned
                && targetRoomValid
                && targetRoomOpen
                && !targetRoomPreventsMinimap
                && targetRoomCanTeleportFrom;
        }

        /// <summary>
        /// Picks the closest eligible teammate marker within maxDistSq (breaking exact ties by lower slot).
        /// </summary>
        public static bool IsBetterTeammateHoverCandidate(
            int currentBestSlot,
            float currentBestDistSq,
            int candidateSlot,
            float candidateDistSq,
            float maxDistSq)
        {
            if (candidateSlot < 0 || float.IsNaN(candidateDistSq) || float.IsInfinity(candidateDistSq)
                || float.IsNaN(maxDistSq) || maxDistSq <= 0f || candidateDistSq > maxDistSq)
            {
                return false;
            }
            if (currentBestSlot < 0) return true;
            if (candidateDistSq < currentBestDistSq) return true;
            return candidateDistSq == currentBestDistSq && candidateSlot < currentBestSlot;
        }
    }
}
