namespace EtgMultiplayer
{
    /// <summary>
    /// Pure multiplayer decision rules for per-player Master Round eligibility,
    /// Client Master Round stat suppression/credit, 2F Crest Altar wake &amp; range checks,
    /// and remote-initiated hidden floor transitions across all secret floors.
    /// </summary>
    public static class MasteryHiddenFloorRules
    {
        public static bool HasSlotTakenBossDamage(
            double currentDamageTaken,
            double baselineDamageTaken,
            double currentArmorLost,
            double baselineArmorLost,
            int currentDeaths,
            int baselineDeaths,
            bool isDownNow,
            bool isHostSlot,
            bool roomHostDamaged)
        {
            if (currentDamageTaken > baselineDamageTaken) return true;
            if (currentArmorLost > baselineArmorLost) return true;
            if (currentDeaths > baselineDeaths) return true;
            if (isDownNow) return true;
            if (isHostSlot && roomHostDamaged) return true;
            return false;
        }

        public static bool IsSlotFlawlessForMastery(
            bool participated,
            bool tookDamage,
            bool lostArmor,
            int deathDelta,
            bool isDownNow,
            bool roomHostDamaged,
            bool isHostSlot)
        {
            if (!participated) return false;
            if (tookDamage || lostArmor || deathDelta > 0 || isDownNow) return false;
            if (isHostSlot && roomHostDamaged) return false;
            return true;
        }

        public static bool ShouldSuppressBroadcastMasteryStat(bool sessionActive)
        {
            return sessionActive;
        }

        public static bool ShouldGrantPersonalMasteryCopy(
            bool isMasteryTemplate,
            bool sessionActive,
            bool participated,
            bool slotFlawless)
        {
            if (!isMasteryTemplate || !sessionActive) return true;
            return participated && slotFlawless;
        }

        public static bool ShouldSpawnRemoteOnlyMasteryTemplate(
            bool sessionActive,
            bool hostFlawless,
            bool hasAnyFlawlessRemoteClient,
            bool hostAlreadyHasMasteryFlag)
        {
            return sessionActive
                && !hostFlawless
                && hasAnyFlawlessRemoteClient
                && !hostAlreadyHasMasteryFlag;
        }

        public static bool ShouldAcceptCrestOfferingRange(
            float doorSqrDistance,
            float altarSqrDistance,
            float nativeInteractDistance)
        {
            if (doorSqrDistance >= 0f && doorSqrDistance <= 16f) return true;
            if (altarSqrDistance >= 0f && altarSqrDistance <= 25f) return true;
            if (nativeInteractDistance >= 0f && nativeInteractDistance <= 4f) return true;
            return false;
        }

        public static bool CanHostTriggerHiddenFloorTransition(
            bool isHost,
            bool hasActiveSession,
            bool cryoLocked,
            bool alreadyLoading,
            bool transitionPending)
        {
            return isHost
                && hasActiveSession
                && !cryoLocked
                && !alreadyLoading
                && !transitionPending;
        }

        public static bool ShouldTriggerRemoteStairsEntry(
            bool canTrigger,
            bool targetValidForUse,
            bool hasOpened,
            bool targetLoading,
            float sqrDistance,
            float maxSqrDistance)
        {
            return canTrigger
                && targetValidForUse
                && hasOpened
                && !targetLoading
                && sqrDistance >= 0f
                && sqrDistance <= maxSqrDistance;
        }

        public static bool ShouldTriggerRemotePitEntry(
            bool canTrigger,
            bool pitExploded,
            bool sameFloor,
            bool remoteAlive,
            bool remoteFalling,
            float playerX,
            float playerY,
            float pitMinX,
            float pitMaxX,
            float pitMinY,
            float pitMaxY)
        {
            return canTrigger
                && pitExploded
                && sameFloor
                && remoteAlive
                && !remoteFalling
                && playerX >= pitMinX && playerX <= pitMaxX
                && playerY >= pitMinY && playerY <= pitMaxY;
        }

        public static bool ShouldTriggerRemoteHellEntry(
            bool canTrigger,
            bool holeActive,
            bool hasVisitedHellBefore,
            float sqrDistance,
            float maxSqrDistance)
        {
            return canTrigger
                && (holeActive || !hasVisitedHellBefore)
                && sqrDistance >= 0f
                && sqrDistance <= maxSqrDistance;
        }
    }
}
