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

        public static bool ShouldWakeSleepingTargetOnHost(
            bool isHost,
            bool sessionActive,
            bool targetAlreadyResolved)
        {
            return isHost && sessionActive && !targetAlreadyResolved;
        }

        public static bool ShouldWakeSecretWallsForHostBlank(
            bool isHost,
            bool sessionActive,
            bool breaksWalls)
        {
            return isHost && sessionActive && breaksWalls;
        }

        public static bool ShouldAwardClientStartingGunFlag(
            bool isClient,
            bool sessionActive,
            bool isDragunKillFlag,
            bool hasFiredNonStartingGun,
            bool alreadyCreditedOnFloor)
        {
            return isClient && sessionActive && isDragunKillFlag && !hasFiredNonStartingGun && !alreadyCreditedOnFloor;
        }

        public static bool ShouldAwardClientEnchantedGunAchievement(
            bool isClient,
            bool sessionActive,
            bool isDragunKillFlag,
            bool characterUsesRandomGuns,
            bool alreadyCreditedOnFloor)
        {
            return isClient && sessionActive && isDragunKillFlag && characterUsesRandomGuns && !alreadyCreditedOnFloor;
        }

        public static bool ShouldAwardClientChallengeModeAchievement(
            bool isClient,
            bool sessionActive,
            bool isDragunKillFlag,
            bool challengeModeActive,
            bool alreadyCreditedOnFloor)
        {
            return isClient && sessionActive && isDragunKillFlag && challengeModeActive && !alreadyCreditedOnFloor;
        }

        public static bool ShouldUseSharedRatSolutionHash(
            bool sessionActive,
            bool hasWireSessionId)
        {
            return sessionActive && hasWireSessionId;
        }

        public static int ComputeSharedRatSolutionHash(byte[] wireSessionBytes)
        {
            if (wireSessionBytes == null || wireSessionBytes.Length == 0) return 0;
            uint hash = 2166136261u;
            for (int i = 0; i < wireSessionBytes.Length; i++)
            {
                hash ^= wireSessionBytes[i];
                hash *= 16777619u;
            }
            return unchecked((int)hash);
        }

        public static bool ShouldActivateTeleporterForTeammate(
            bool sessionActive,
            bool alreadyActivated,
            bool hasLivingTeammateInRoom,
            bool roomSealed,
            bool roomHasActiveEnemies,
            bool roomVisible)
        {
            return sessionActive
                && !alreadyActivated
                && hasLivingTeammateInRoom
                && !roomSealed
                && !roomHasActiveEnemies
                && roomVisible;
        }

        public static bool ShouldInterceptClientDemonFaceWaterBeam(
            bool isClient,
            bool sessionActive,
            bool hasWaterDamageType)
        {
            return isClient && sessionActive && hasWaterDamageType;
        }

        public static bool ShouldAwardClientCompanionSunlightSpearFlag(
            bool isClient,
            bool sessionActive,
            bool isDragunKillFlag,
            bool hasActiveCompanion,
            bool alreadyCreditedOnFloor)
        {
            return isClient && sessionActive && isDragunKillFlag && hasActiveCompanion && !alreadyCreditedOnFloor;
        }

        public static bool ShouldAwardClientDragunWithTurtleFlag(
            bool isClient,
            bool sessionActive,
            bool isDragunKillFlag,
            bool hasSuperSpaceTurtle,
            bool alreadyCreditedOnFloor)
        {
            return isClient && sessionActive && isDragunKillFlag && hasSuperSpaceTurtle && !alreadyCreditedOnFloor;
        }

        public static bool IsSecretBulletManFlag(int flagValue)
        {
            return flagValue >= 5001 && flagValue <= 5005;
        }

        public static int SelectNewlyUnlockedSecretBulletManFlagIndex(int countBefore, int countAfter)
        {
            if (countAfter > countBefore && countAfter >= 1 && countAfter <= 5) return countAfter;
            return 0;
        }

        public static bool ShouldPublishSparedSecretBulletMan(
            bool isHost,
            bool sessionActive,
            int newlyUnlockedIndex)
        {
            return isHost && sessionActive && newlyUnlockedIndex >= 1 && newlyUnlockedIndex <= 5;
        }

        public static bool ShouldRedirectTorchBeamCollision(bool sessionActive, bool hasProjectile)
        {
            return sessionActive && hasProjectile;
        }

        public static bool ShouldSuppressRemoteMirrorCollision(bool sessionActive, bool isRemoteProjectile)
        {
            return sessionActive && isRemoteProjectile;
        }

        public static bool ShouldSkipMirrorStart(bool hasChestSprite)
        {
            return hasChestSprite;
        }

        public static bool IsNearExpectedMirrorChestPosition(float mirrorX, float mirrorY, float requestX, float requestY)
        {
            float dx = requestX - mirrorX;
            float dy = requestY - (mirrorY - 2f);
            return dx * dx + dy * dy <= 16f;
        }

        public static bool ShouldRetrySleepingGunslingTarget(
            bool sessionActive,
            bool hasTargetKey,
            bool challengeModeIsNone)
        {
            return sessionActive && hasTargetKey && challengeModeIsNone;
        }

        public static bool ShouldPublishBarrelFireplaceFlag(
            bool isHost,
            bool sessionActive,
            bool hadFlagBefore,
            bool hasFlagAfter)
        {
            return isHost && sessionActive && !hadFlagBefore && hasFlagAfter;
        }

        public static bool ShouldSendClientFireplaceExtinguishRequest(
            bool isClient,
            bool sessionActive,
            bool replayingFireplace,
            bool fireStillLit)
        {
            return isClient && sessionActive && !replayingFireplace && fireStillLit;
        }

        internal static bool MatchesHostTrapAction(bool isHost, bool sessionActive, byte action, byte expectedAction)
        {
            return isHost && sessionActive && action == expectedAction;
        }

        public static bool IsFireplaceExtinguishTrapRequest(
            bool isHost,
            bool sessionActive,
            byte direction,
            byte expectedDirection)
        {
            return MatchesHostTrapAction(isHost, sessionActive, direction, expectedDirection);
        }

        public static bool ShouldWakeBelloForRemoteFiring(
            bool isHost,
            bool sessionActive,
            bool isFiring,
            int shopId,
            bool shopAlreadyLoaded)
        {
            return isHost && sessionActive && isFiring && shopId > 0 && !shopAlreadyLoaded;
        }

        public static bool ShouldSendClientChestFuseExtinguishRequest(
            bool isClient,
            bool sessionActive,
            bool chestBroken,
            bool chestOpen,
            bool preventFuse,
            bool hasExtantFuse,
            bool timedOutLocally)
        {
            return isClient
                && sessionActive
                && !chestBroken
                && !chestOpen
                && !preventFuse
                && hasExtantFuse
                && !timedOutLocally;
        }

        public static bool IsChestFuseExtinguishTrapRequest(
            bool isHost,
            bool sessionActive,
            byte direction,
            byte expectedDirection)
        {
            return MatchesHostTrapAction(isHost, sessionActive, direction, expectedDirection);
        }

        public static bool ShouldCreditClientMineCartKill(
            bool isClient,
            bool sessionActive,
            bool isEnemyKillStat,
            bool newlyApplied,
            bool playerAlive,
            bool inNativeCart,
            int localCartKey)
        {
            return isClient
                && sessionActive
                && isEnemyKillStat
                && newlyApplied
                && playerAlive
                && (inNativeCart || localCartKey > 0);
        }

        public static bool ShouldCreditHostPassengerMineCartKill(
            bool isHost,
            bool sessionActive,
            bool isEnemyKillStat,
            bool playerAlive,
            bool inNativeCart,
            int localCartKey)
        {
            return isHost
                && sessionActive
                && isEnemyKillStat
                && playerAlive
                && !inNativeCart
                && localCartKey > 0;
        }

        public static bool ShouldForwardTablePitFallPose(
            bool sessionActive,
            bool fellInPit,
            bool tableFlipped,
            bool replayingTableFlip)
        {
            return sessionActive && fellInPit && tableFlipped && !replayingTableFlip;
        }

        public static bool ShouldSendClientGungeonEggHatchRequest(
            bool isClient,
            bool sessionActive,
            bool replayingTrap,
            bool isBroken,
            bool isPickedUp)
        {
            return isClient && sessionActive && !replayingTrap && !isBroken && !isPickedUp;
        }

        public static byte ClassifyClientGungeonEggTrigger(
            bool isClient,
            bool sessionActive,
            bool replayingTrap,
            bool enabled,
            bool isBroken,
            bool isPickedUp,
            bool pointOnFire,
            bool isLocalPlayerProjectile,
            byte hatchAction,
            byte shootAction)
        {
            if (!isClient || !sessionActive || replayingTrap || !enabled || isBroken || isPickedUp)
            {
                return 0;
            }
            if (pointOnFire)
            {
                return hatchAction;
            }
            if (isLocalPlayerProjectile)
            {
                return shootAction;
            }
            return 0;
        }

        public static int ClassifyHostGungeonEggTrapAction(
            bool isHost,
            bool sessionActive,
            byte direction,
            byte hatchAction,
            byte shootAction)
        {
            if (!isHost || !sessionActive)
            {
                return 0;
            }
            if (direction == hatchAction)
            {
                return 1;
            }
            if (direction == shootAction)
            {
                return 2;
            }
            return 0;
        }

        public static bool IsAdditionalSharedBossAchievement(int rawAchievementId, int prefireOnMimicId)
        {
            return rawAchievementId == prefireOnMimicId;
        }

        public static bool ShouldPublishMimicPrefireAchievement(
            bool isHost,
            bool sessionActive,
            bool eligibleBefore,
            bool transformedAfter)
        {
            return isHost && sessionActive && eligibleBefore && transformedAfter;
        }

        public static bool ShouldPublishPedestalMimicUnlockFlag(
            bool isHost,
            bool sessionActive,
            bool hasFlagAfter)
        {
            return isHost && sessionActive && hasFlagAfter;
        }

        public static bool ShouldSyncChestStateTrap(
            bool sessionActive,
            bool replayingTrap,
            bool replayingEnvironment,
            bool eligibleBefore,
            bool changedAfter)
        {
            return sessionActive && !replayingTrap && !replayingEnvironment && eligibleBefore && changedAfter;
        }

        public static int ClassifyChestStateTrapAction(
            bool activeRole,
            bool sessionActive,
            byte direction,
            byte unlockAction,
            byte breakLockAction,
            byte revealRainbowAction)
        {
            if (!activeRole || !sessionActive)
            {
                return 0;
            }
            if (direction == unlockAction)
            {
                return 1;
            }
            if (direction == breakLockAction)
            {
                return 2;
            }
            if (direction == revealRainbowAction)
            {
                return 3;
            }
            return 0;
        }

        public static bool ShouldRejectRemoteLockBrokenChestOpen(
            bool isHost,
            bool sessionActive,
            bool chestLockBroken)
        {
            return isHost && sessionActive && chestLockBroken;
        }

        public static bool ShouldSyncKeyBulletDoorUnlock(
            bool sessionActive,
            bool applyingDoorState,
            bool wasLockedBefore,
            bool unlockedAfter,
            bool hasKeyBullet,
            bool hasKeyProjModifier)
        {
            return sessionActive
                && !applyingDoorState
                && wasLockedBefore
                && unlockedAfter
                && hasKeyBullet
                && !hasKeyProjModifier;
        }

        public static bool TryGetWallMimicWakeBounds(
            float originX,
            float originY,
            int cardinalDirection,
            out float minX,
            out float minY,
            out float maxX,
            out float maxY)
        {
            minX = originX;
            minY = originY;
            maxX = originX;
            maxY = originY;
            if (cardinalDirection == 0)
            {
                minY += 1f;
                maxX += 2f;
                maxY += 3f;
                return true;
            }
            if (cardinalDirection == 1)
            {
                minX += 1f;
                maxX += 2.5f;
                maxY += 2f;
                return true;
            }
            if (cardinalDirection == 2)
            {
                minY += -1.5f;
                maxX += 2f;
                return true;
            }
            if (cardinalDirection == 3)
            {
                minX += -1.5f;
                maxY += 2f;
                return true;
            }
            return false;
        }

        public static bool IsPointInsideWallMimicWakeBox(
            float x,
            float y,
            float minX,
            float minY,
            float maxX,
            float maxY)
        {
            return x >= minX && x <= maxX && y >= minY && y <= maxY;
        }

        public static bool ShouldWakeWallMimicForRemotePeer(
            bool isHost,
            bool sessionActive,
            bool isHidden,
            bool mimicRingActive,
            bool peerAliveOnFloor,
            float peerX,
            float peerY,
            float minX,
            float minY,
            float maxX,
            float maxY)
        {
            return isHost
                && sessionActive
                && isHidden
                && !mimicRingActive
                && peerAliveOnFloor
                && IsPointInsideWallMimicWakeBox(peerX, peerY, minX, minY, maxX, maxY);
        }

        public static bool IsSharedTeamPassiveFlagTypeName(string typeName)
        {
            return typeName == "MimicRingItem"
                || typeName == "MimicToothNecklaceItem"
                || typeName == "ChestBrokenImprovementItem"
                || typeName == "BattleStandardItem"
                || typeName == "CorpseExplodeActiveItem"
                || typeName == "RingOfResourcefulRatItem";
        }

        public static bool EquipTextContainsPickupId(string equipText, int pickupId)
        {
            if (string.IsNullOrEmpty(equipText) || pickupId <= 0)
            {
                return false;
            }
            int length = equipText.Length;
            int i = 0;
            while (i < length)
            {
                while (i < length && (equipText[i] == ',' || char.IsWhiteSpace(equipText[i])))
                {
                    i++;
                }
                if (i >= length)
                {
                    break;
                }
                int value = 0;
                bool validDigits = false;
                bool overflow = false;
                while (i < length && equipText[i] != ',' && !char.IsWhiteSpace(equipText[i]))
                {
                    char ch = equipText[i++];
                    if (ch >= '0' && ch <= '9')
                    {
                        validDigits = true;
                        if (!overflow)
                        {
                            int digit = ch - '0';
                            if (value > (int.MaxValue - digit) / 10)
                            {
                                overflow = true;
                            }
                            else
                            {
                                value = value * 10 + digit;
                            }
                        }
                    }
                    else
                    {
                        validDigits = false;
                        overflow = true;
                        while (i < length && equipText[i] != ',')
                        {
                            i++;
                        }
                        break;
                    }
                }
                while (i < length && equipText[i] != ',')
                {
                    if (!char.IsWhiteSpace(equipText[i]))
                    {
                        validDigits = false;
                    }
                    i++;
                }
                if (validDigits && !overflow && value == pickupId)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool ShouldOverrideTeamPassiveFlag(
            bool sessionActive,
            bool isGenerating,
            bool localResult,
            bool isSupportedSharedPassive,
            bool anyConnectedRemoteHolds)
        {
            return sessionActive
                && !isGenerating
                && !localResult
                && isSupportedSharedPassive
                && anyConnectedRemoteHolds;
        }

        public static bool ShouldReevaluateChestsForRemoteMimicPassive(
            bool isHost,
            bool sessionActive,
            bool isGenerating,
            bool heldBefore,
            bool heldNow)
        {
            return isHost && sessionActive && !isGenerating && !heldBefore && heldNow;
        }

        public static bool ShouldBlockRatTheftForRemotePeer(
            bool sessionActive,
            bool vanillaWouldSteal,
            bool peerAliveOnFloor,
            float sqrDistanceToPeer,
            bool peerInSameRoom,
            bool peerInConnectedRoom,
            int priorTheftAttempts,
            bool isTelevision)
        {
            return sessionActive
                && vanillaWouldSteal
                && peerAliveOnFloor
                && (sqrDistanceToPeer < 100f
                    || peerInSameRoom
                    || (!isTelevision && priorTheftAttempts > 0 && peerInConnectedRoom));
        }

        public static bool ShouldKeepHostileOrRefusingBelloInRoom(
            bool isHost,
            bool sessionActive,
            int belloStateValue,
            bool hostAliveInRoom,
            bool anyRemoteAliveInRoom)
        {
            return isHost
                && sessionActive
                && (belloStateValue == 2 || belloStateValue == 6)
                && !hostAliveInRoom
                && anyRemoteAliveInRoom;
        }

        public static bool ShouldPreventPotFairyLonelySuicide(
            bool isHost,
            bool sessionActive,
            bool hasDonePotCheck,
            bool bodyEnabled,
            bool anyRemoteAliveInFairyRoom)
        {
            return isHost
                && sessionActive
                && hasDonePotCheck
                && bodyEnabled
                && anyRemoteAliveInFairyRoom;
        }

        public static bool ShouldAllowCoopDemonFaceEntry(
            bool sessionActive,
            bool localAlreadyQualified,
            float teamTotalCurse,
            float requiredCurse,
            bool teammateInBlackMarket)
        {
            return sessionActive
                && !localAlreadyQualified
                && (teamTotalCurse >= requiredCurse || teammateInBlackMarket);
        }

        public static bool ShouldTriggerClientMimicOnChestBroken(
            bool isClient,
            bool sessionActive,
            bool isMimicEnemy,
            bool hasPrimaryPlayer,
            bool hasOnChestBrokenListener,
            bool alreadyTriggered)
        {
            return isClient
                && sessionActive
                && isMimicEnemy
                && hasPrimaryPlayer
                && hasOnChestBrokenListener
                && !alreadyTriggered;
        }

        public static bool ShouldIncludeSleepingDoorInSnapshot(
            bool isHost,
            bool sessionActive,
            bool isSceneObject,
            bool isLocked,
            bool lockIsBusted,
            bool alreadyIncluded)
        {
            return isHost
                && sessionActive
                && isSceneObject
                && (isLocked || lockIsBusted)
                && !alreadyIncluded;
        }

        public static bool ShouldDispatchClientConfirmedHitCallbacks(
            bool isClient,
            bool sessionActive,
            bool hasPendingRequest,
            float appliedDamage,
            bool appliedFinite,
            bool remainingFinite,
            bool alreadyDispatched)
        {
            return isClient
                && sessionActive
                && hasPendingRequest
                && appliedDamage > 0f
                && appliedFinite
                && remainingFinite
                && !alreadyDispatched;
        }

        public static bool ShouldInvokeClientAnyEnemyDamagedCallback(
            bool hasTargetHealthHaver,
            bool hasListener)
        {
            return hasTargetHealthHaver && hasListener;
        }

        public static int CountClientBlessedRunGunSwaps(
            bool characterUsesRandomGuns,
            bool fatal,
            int enemiesKilledAfter,
            float thresholdBefore,
            float appliedDamage,
            out float thresholdAfter)
        {
            thresholdAfter = fatal ? 200f : thresholdBefore;
            if (!characterUsesRandomGuns) return 0;
            int swaps = fatal && enemiesKilledAfter % 5 == 0 ? 1 : 0;
            // OnDidDamage subtracts this hit even after the fifth-kill swap resets the threshold.
            thresholdAfter -= System.Math.Max(appliedDamage, 3f);
            if (thresholdAfter < 0f)
            {
                thresholdAfter = 200f;
                swaps++;
            }
            return swaps;
        }

        public static bool ShouldSuppressUnsyncedItemTimeSlow(bool sessionActive)
        {
            return sessionActive;
        }

        public static bool ShouldSyncMagazineRackUse(
            bool sessionActive,
            bool replayingTrap,
            bool hasRackObject)
        {
            return sessionActive && !replayingTrap && hasRackObject;
        }

        public static bool IsMagazineRackTrapAction(
            bool activeRole,
            bool sessionActive,
            byte direction,
            byte expectedAction)
        {
            return MatchesHostTrapAction(activeRole, sessionActive, direction, expectedAction);
        }

        public static bool ShouldReplayMagazineRackTrap(
            bool isClient,
            bool sessionActive,
            byte direction,
            byte expectedAction,
            bool isLocalEcho,
            bool alreadyReplayed)
        {
            return isClient
                && sessionActive
                && direction == expectedAction
                && !isLocalEcho
                && !alreadyReplayed;
        }

        public static bool ShouldSendClientBombCompanionAppRequest(
            bool isClient,
            bool sessionActive,
            bool hasUser)
        {
            return isClient && sessionActive && hasUser;
        }

        public static bool IsBombCompanionAppTrapRequest(
            bool isHost,
            bool sessionActive,
            byte direction,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isHost, sessionActive, direction, expectedAction);
        }

        public static bool ShouldSendClientIronCoinRequest(
            bool isClient,
            bool sessionActive,
            bool hasUser)
        {
            return isClient && sessionActive && hasUser;
        }

        public static bool IsIronCoinTrapRequest(
            bool isHost,
            bool sessionActive,
            byte direction,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isHost, sessionActive, direction, expectedAction);
        }

        public static bool ShouldSendClientYellowChamberRequest(
            bool isClient,
            bool sessionActive,
            bool hasValidRoom,
            float rollValue,
            float chanceToHappen)
        {
            return isClient && sessionActive && hasValidRoom && chanceToHappen > 0f && rollValue < chanceToHappen;
        }

        public static bool IsYellowChamberTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldEatRemoteYellowChamberEnemy(
            bool enemyAlive,
            bool hasParentRoom,
            int remainingRoomClearEnemies)
        {
            return enemyAlive && (!hasParentRoom || remainingRoomClearEnemies <= 0);
        }

        public static bool ShouldSendClientOnDamagedRoomDamage(
            bool isClient,
            bool sessionActive,
            bool doesDamageToEnemiesInRoom,
            float damageToEnemiesInRoom,
            float resultValue,
            float maxValue,
            bool doesEffectOnArmorLoss,
            bool hasLocalRoom)
        {
            return isClient
                && sessionActive
                && doesDamageToEnemiesInRoom
                && damageToEnemiesInRoom > 0f
                && hasLocalRoom
                && (resultValue < maxValue || doesEffectOnArmorLoss);
        }

        public static bool ShouldRunClientAuraProxy(
            bool isClient,
            bool sessionActive,
            bool hasLocalRoom,
            float auraRadius,
            float damagePerSecond,
            float deltaTime)
        {
            return isClient
                && sessionActive
                && hasLocalRoom
                && auraRadius > 0f
                && damagePerSecond > 0f
                && deltaTime > 0f;
        }

        public static float ComputeAuraFrameDamage(
            float damagePerSecond,
            float deltaTime,
            float distance,
            float radius,
            bool fallsOffInRadius)
        {
            if (damagePerSecond <= 0f || deltaTime <= 0f || radius <= 0f || distance < 0f || distance >= radius)
            {
                return 0f;
            }
            float baseDamage = damagePerSecond * deltaTime;
            if (!fallsOffInRadius)
            {
                return baseDamage;
            }
            return baseDamage * (1f - (distance / radius));
        }

        public static bool ShouldFlushAuraAccumulatedDamage(
            float accumulatedDamage,
            float elapsedSinceFlush,
            float instantThreshold,
            float intervalSeconds,
            float minIntervalDamage)
        {
            return accumulatedDamage >= instantThreshold
                || (elapsedSinceFlush >= intervalSeconds && accumulatedDamage >= minIntervalDamage);
        }

        public static bool ShouldSendClientTableTechStunRequest(
            bool isClient,
            bool sessionActive,
            bool tableStunsEnemies,
            bool hasLocalRoom)
        {
            return isClient && sessionActive && tableStunsEnemies && hasLocalRoom;
        }

        public static bool IsTableTechStunTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldSendClientTableTechHeatRequest(
            bool isClient,
            bool sessionActive,
            bool tableHeat,
            bool hasTable,
            bool isLocalOwner)
        {
            return isClient && sessionActive && tableHeat && hasTable && isLocalOwner;
        }

        public static bool IsTableTechHeatTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte baseAction,
            byte synergyAction,
            out bool hasSynergy)
        {
            hasSynergy = (action == synergyAction);
            return isAuthoritativeHost
                && sessionActive
                && (action == baseAction || action == synergyAction);
        }

        public static bool ShouldSendClientChaffGrenadeRequest(
            bool isClient,
            bool sessionActive,
            bool hasTransform)
        {
            return isClient && sessionActive && hasTransform;
        }

        public static bool IsChaffGrenadeTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldAllowClientEmptyBottleSoulUse(
            bool isClient,
            bool sessionActive,
            bool isEnemySoulContent,
            bool hasReplicaEnemyInRoom)
        {
            return isClient && sessionActive && isEnemySoulContent && hasReplicaEnemyInRoom;
        }

        public static bool ShouldSendClientEmptyBottleSoulDamage(
            bool isClient,
            bool sessionActive,
            bool isEnemySoulContent,
            float soulDamage,
            bool hasLocalRoom)
        {
            return isClient && sessionActive && isEnemySoulContent && soulDamage > 0f && hasLocalRoom;
        }

        public static bool ShouldUseSenseOfDirectionBossFallback(
            bool isClient,
            bool sessionActive,
            bool hasExitRoom,
            bool hasLichEnemy,
            bool hasBossRoom)
        {
            return isClient && sessionActive && !hasExitRoom && !hasLichEnemy && hasBossRoom;
        }

        public const int BracketKeyPickupId = 439;

        public static bool IsBracketKeyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldClearReinforcementsForBracketKey(
            bool preventsReinforcements,
            bool isBossRoom)
        {
            return preventsReinforcements && !isBossRoom;
        }

        public static bool ShouldSendClientRadialCharmRequest(
            bool isClient,
            bool sessionActive,
            bool doCharm,
            bool hasLocalRoom)
        {
            return isClient && sessionActive && doCharm && hasLocalRoom;
        }

        public static bool IsRadialCharmTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldSendClientShrinkEnemiesRequest(
            bool isClient,
            bool sessionActive,
            bool hasLocalRoom)
        {
            return isClient && sessionActive && hasLocalRoom;
        }

        public static bool IsShrinkEnemiesTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldAllowClientSpawnObjectWithEnemiesUse(
            bool isClient,
            bool sessionActive,
            bool requireEnemiesInRoom,
            bool blockedByInvulnerableCigarettes,
            bool hasReplicaEnemyInRoom)
        {
            return isClient
                && sessionActive
                && requireEnemiesInRoom
                && !blockedByInvulnerableCigarettes
                && hasReplicaEnemyInRoom;
        }

        public static bool ShouldAllowClientActiveSummonUse(
            bool isClient,
            bool sessionActive,
            bool hasRoomClearReplicaInRoom)
        {
            return isClient && sessionActive && hasRoomClearReplicaInRoom;
        }

        public static bool ShouldContinueClientActiveSummonLifespan(
            bool hasOwnerRoom,
            bool hasRoomClearReplicaInRoom,
            float elapsed,
            float lifespan)
        {
            return hasOwnerRoom && hasRoomClearReplicaInRoom && elapsed < lifespan;
        }

        public static bool ShouldOverrideClientCardboardBossSight(
            bool isClient,
            bool sessionActive,
            bool alreadySeenByBoss,
            bool hasBossLineOfSight)
        {
            return isClient && sessionActive && !alreadySeenByBoss && hasBossLineOfSight;
        }

        public static float ComputeRemoteMultiplierDelta(
            float desiredRemoteFactor,
            float appliedRemoteFactor,
            out float nextAppliedFactor)
        {
            float desired = (desiredRemoteFactor > 0.05f && desiredRemoteFactor <= 1f) ? desiredRemoteFactor : 1f;
            float applied = (appliedRemoteFactor > 0.05f && appliedRemoteFactor <= 1f) ? appliedRemoteFactor : 1f;
            if (System.Math.Abs(desired - applied) < 0.0001f)
            {
                nextAppliedFactor = applied;
                return 1f;
            }
            nextAppliedFactor = desired;
            return desired / applied;
        }

        public static float ComputeStackedReductionFactor(
            int remoteCount,
            float percentageReduction)
        {
            if (remoteCount <= 0 || percentageReduction <= 0f)
            {
                return 1f;
            }
            float single = 1f - percentageReduction;
            if (single < 0.1f) single = 0.1f;
            if (single > 1f) single = 1f;
            int count = remoteCount > 4 ? 4 : remoteCount;
            float product = 1f;
            for (int i = 0; i < count; i++)
            {
                product *= single;
            }
            return product;
        }

        public static bool ShouldSendClientCatThroneCharmRequest(
            bool isClient,
            bool sessionActive,
            bool isCatThrone,
            bool hasTrueCatKingSynergy,
            bool hasMatchingUncharmedReplica,
            float elapsedSinceLastSend,
            float minIntervalSeconds)
        {
            return isClient
                && sessionActive
                && isCatThrone
                && hasTrueCatKingSynergy
                && hasMatchingUncharmedReplica
                && elapsedSinceLastSend >= minIntervalSeconds;
        }

        public static bool IsCatThroneCharmTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldSendClientAuraSynergyRequest(
            bool isClient,
            bool sessionActive,
            bool triggeredOnReload,
            bool hasRequiredSynergy,
            bool isLocalOwner,
            int gunPickupId)
        {
            return isClient
                && sessionActive
                && triggeredOnReload
                && hasRequiredSynergy
                && isLocalOwner
                && gunPickupId > 0;
        }

        public static bool IsAuraSynergyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int gunPickupId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && gunPickupId > 0;
        }

        public static bool ShouldSendClientBarrageSynergyRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasReplicaEnemyInRoom,
            int gunPickupId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && hasReplicaEnemyInRoom
                && gunPickupId > 0;
        }

        public static bool IsBarrageSynergyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int gunPickupId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && gunPickupId > 0;
        }

        public static bool ShouldSendClientBlastBootsRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasBlastBootsSynergy,
            float cooldown,
            bool hasDownerwellSynergy,
            int itemPickupId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && hasBlastBootsSynergy
                && (cooldown <= 0f || hasDownerwellSynergy)
                && itemPickupId > 0;
        }

        public static bool IsBlastBootsTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction)
        {
            return MatchesHostTrapAction(isAuthoritativeHost, sessionActive, action, expectedAction);
        }

        public static bool ShouldSendClientSingleEnemyStatusRequest(
            bool isClient,
            bool sessionActive,
            bool synergyActive,
            bool isLocalOwner,
            int enemyId)
        {
            return isClient
                && sessionActive
                && synergyActive
                && isLocalOwner
                && enemyId > 0;
        }

        public static bool IsSingleEnemyStatusTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && enemyId > 0;
        }

        public static bool ShouldSendClientThrownGoopRequest(
            bool isClient,
            bool sessionActive,
            bool hasGoop,
            int spawnPickupId)
        {
            return isClient && sessionActive && hasGoop && spawnPickupId > 0;
        }

        public static bool IsThrownGoopTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int spawnPickupId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && spawnPickupId > 0;
        }

        public static bool ShouldSendClientPassiveGooperRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            int itemPickupId,
            bool isOnDamagedCondition,
            float elapsedSinceLastSend,
            float minIntervalSeconds)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && itemPickupId > 0
                && (isOnDamagedCondition || elapsedSinceLastSend >= minIntervalSeconds);
        }

        public static bool IsPassiveGooperTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte baseAction,
            byte synergyAction,
            int itemPickupId,
            out bool useSynergyGoop)
        {
            useSynergyGoop = (action == synergyAction);
            return isAuthoritativeHost
                && sessionActive
                && itemPickupId > 0
                && (action == baseAction || action == synergyAction);
        }

        public static bool ShouldSendClientWingsRollGoopRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasRollGoop,
            int itemPickupId,
            float elapsedSinceLastSend,
            float minIntervalSeconds)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && hasRollGoop
                && itemPickupId > 0
                && elapsedSinceLastSend >= minIntervalSeconds;
        }

        public static bool IsWingsRollGoopTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && itemPickupId > 0;
        }

        public static bool ShouldSendClientGoopIgniteRequest(
            bool isClient,
            bool sessionActive,
            bool hasPosition,
            bool throttledCheckPassed)
        {
            return isClient && sessionActive && hasPosition && throttledCheckPassed;
        }

        public static bool IsGoopIgniteTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int encodedRadiusCm)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && encodedRadiusCm > 0;
        }

        public static float DecodeClampedGoopIgniteRadius(int encodedRadiusCm)
        {
            float r = encodedRadiusCm / 100f;
            if (r < 0.25f) return 0.25f;
            if (r > 3.0f) return 3.0f;
            return r;
        }

        public static bool ShouldSendClientProximityMineSpawnRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasProximityMine,
            int itemPickupId)
        {
            return isClient && sessionActive && isLocalOwner && hasProximityMine && itemPickupId > 0;
        }

        public static bool IsProximityMineSpawnTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientRemoteMineDetonateRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasExtantMine,
            int itemPickupId)
        {
            return isClient && sessionActive && isLocalOwner && hasExtantMine && itemPickupId > 0;
        }

        public static bool IsRemoteMineDetonateTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientDecoySpawnRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasDecoy,
            int itemPickupId)
        {
            return isClient && sessionActive && isLocalOwner && hasDecoy && itemPickupId > 0;
        }

        public static bool IsDecoySpawnTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientGrappleHitEnemyRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalUser,
            int enemyId)
        {
            return isClient && sessionActive && isLocalUser && enemyId > 0;
        }

        public static bool IsGrappleHitEnemyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && enemyId > 0;
        }

        public static bool ShouldSendClientTargetedTransmogrifyRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalUser,
            bool transmogrifySurvivors,
            bool hasTargetGuid,
            bool hasReticle,
            int itemPickupId)
        {
            return isClient
                && sessionActive
                && isLocalUser
                && transmogrifySurvivors
                && hasTargetGuid
                && hasReticle
                && itemPickupId > 0;
        }

        public static bool IsTargetedTransmogrifyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientPuzzleBoxRitualRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalUser,
            bool hasLocalRoom,
            bool shouldOpen,
            bool shouldUseEveryUse,
            float rollValue,
            float ritualChance,
            int itemPickupId)
        {
            return isClient
                && sessionActive
                && isLocalUser
                && hasLocalRoom
                && (shouldOpen || shouldUseEveryUse)
                && ritualChance > 0f
                && rollValue < ritualChance
                && itemPickupId > 0;
        }

        public static bool IsPuzzleBoxRitualTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        private static int ClampRoundToRange(float value, int min, int max)
        {
            if (float.IsNaN(value) || value <= (float)min) return min;
            if (value >= (float)max) return max;
            int rounded = (int)System.Math.Round(value);
            if (rounded < min) return min;
            if (rounded > max) return max;
            return rounded;
        }

        public static int PackRadialSlowParams(
            float inTime,
            float holdTime,
            float outTime,
            float timeModifier,
            float effectRadius,
            bool updatesForNewEnemies)
        {
            return PackRadialSlowParams(inTime, holdTime, outTime, timeModifier, effectRadius, updatesForNewEnemies, false, false);
        }

        public static int PackRadialSlowParams(
            float inTime,
            float holdTime,
            float outTime,
            float timeModifier,
            float effectRadius,
            bool updatesForNewEnemies,
            bool doesCirclePass,
            bool doesSepia)
        {
            int inIdx = ClampRoundToRange(inTime * 10f, 0, 31);
            int holdIdx = ClampRoundToRange(holdTime * 4f, 0, 63);
            int outIdx = ClampRoundToRange(outTime * 10f, 0, 31);
            int modIdx = ClampRoundToRange(timeModifier * 63f, 0, 63);
            int radIdx = ClampRoundToRange(effectRadius * 0.5f, 1, 63);
            int updBit = updatesForNewEnemies ? 1 : 0;
            int circleBit = doesCirclePass ? 1 : 0;
            int sepiaBit = doesSepia ? 1 : 0;
            return inIdx | (holdIdx << 5) | (outIdx << 11) | (modIdx << 16) | (radIdx << 22)
                | (updBit << 28) | (circleBit << 29) | (sepiaBit << 30);
        }

        public static bool TryUnpackRadialSlowParams(
            int packed,
            out float inTime,
            out float holdTime,
            out float outTime,
            out float timeModifier,
            out float effectRadius,
            out bool updatesForNewEnemies)
        {
            bool doesCirclePass;
            bool doesSepia;
            return TryUnpackRadialSlowParams(packed, out inTime, out holdTime, out outTime,
                out timeModifier, out effectRadius, out updatesForNewEnemies, out doesCirclePass, out doesSepia);
        }

        public static bool TryUnpackRadialSlowParams(
            int packed,
            out float inTime,
            out float holdTime,
            out float outTime,
            out float timeModifier,
            out float effectRadius,
            out bool updatesForNewEnemies,
            out bool doesCirclePass,
            out bool doesSepia)
        {
            inTime = 0f;
            holdTime = 0f;
            outTime = 0f;
            timeModifier = 0f;
            effectRadius = 0f;
            updatesForNewEnemies = false;
            doesCirclePass = false;
            doesSepia = false;
            if (packed <= 0) return false;
            int radIdx = (packed >> 22) & 63;
            if (radIdx <= 0) return false;
            inTime = (packed & 31) * 0.1f;
            holdTime = ((packed >> 5) & 63) * 0.25f;
            outTime = ((packed >> 11) & 31) * 0.1f;
            timeModifier = ((packed >> 16) & 63) / 63f;
            effectRadius = radIdx * 2f;
            updatesForNewEnemies = ((packed >> 28) & 1) != 0;
            doesCirclePass = ((packed >> 29) & 1) != 0;
            doesSepia = ((packed >> 30) & 1) != 0;
            return true;
        }

        public static bool ShouldSendClientRadialSlowRequest(
            bool isClient,
            bool sessionActive,
            bool replayingTrap,
            bool hasTargetRoom,
            bool withinOwnerRange)
        {
            return isClient && sessionActive && !replayingTrap && hasTargetRoom && withinOwnerRange;
        }

        public static bool IsRadialSlowInterfaceTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packedId)
        {
            float inTime;
            float holdTime;
            float outTime;
            float timeModifier;
            float effectRadius;
            bool updatesForNewEnemies;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackRadialSlowParams(
                    packedId,
                    out inTime,
                    out holdTime,
                    out outTime,
                    out timeModifier,
                    out effectRadius,
                    out updatesForNewEnemies);
        }

        public static bool ShouldSendClientRelodestoneStartRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalPlayer,
            bool isEndTimes,
            int itemPickupId)
        {
            return isClient && sessionActive && isLocalPlayer && !isEndTimes && itemPickupId > 0;
        }

        public static bool ShouldSendClientRelodestoneStopRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalPlayer,
            bool isCurrentlyActive,
            int itemPickupId)
        {
            return isClient && sessionActive && isLocalPlayer && isCurrentlyActive && itemPickupId > 0;
        }

        public static bool IsRelodestoneStartTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool IsRelodestoneStopTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientFortuneFavorRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalPlayer,
            int itemPickupId)
        {
            return isClient && sessionActive && isLocalPlayer && itemPickupId > 0;
        }

        public static bool IsFortuneFavorTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientRatPackEatBulletRequest(
            bool isClient,
            bool sessionActive,
            bool isEnemyProjectile,
            uint remoteProjectileId)
        {
            return isClient
                && sessionActive
                && isEnemyProjectile
                && remoteProjectileId > 0U
                && remoteProjectileId <= (uint)int.MaxValue;
        }

        public static bool IsRatPackEatBulletTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int projectileId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && projectileId > 0;
        }

        public static bool ShouldHandleClientGunDepletionChest(
            bool isClient,
            bool sessionActive,
            bool componentEnabled,
            bool usesSpecificItem,
            bool gunDepleted,
            bool isLocalPlayer,
            bool synergySatisfied,
            bool hasRoom)
        {
            return isClient
                && sessionActive
                && componentEnabled
                && !usesSpecificItem
                && gunDepleted
                && isLocalPlayer
                && synergySatisfied
                && hasRoom;
        }

        public static bool ShouldBypassHostChestOpenForClientLocalChest(
            bool isClient,
            bool sessionActive,
            bool alreadyReplayingEnvironment,
            bool isTrackedLocalChest)
        {
            return isClient && sessionActive && !alreadyReplayingEnvironment && isTrackedLocalChest;
        }

        public static bool ShouldEmitOrbitalFollowerMicroBlank(
            bool sessionActive,
            bool replayingBlank,
            bool isLocalPrimaryOwner,
            bool hasSpecRigidbody,
            float blankRadius)
        {
            return sessionActive
                && !replayingBlank
                && isLocalPrimaryOwner
                && hasSpecRigidbody
                && blankRadius > 0f;
        }

        public static int PackDirectionalBarrageParams(
            int itemPickupId,
            float angleDegrees,
            int barrageColumns)
        {
            if (itemPickupId <= 0 || itemPickupId >= ushort.MaxValue) return 0;
            int deg = 0;
            if (!float.IsNaN(angleDegrees) && !float.IsInfinity(angleDegrees))
            {
                deg = ((int)System.Math.Round(angleDegrees) % 360 + 360) % 360;
            }
            int cols = barrageColumns;
            if (cols < 1) cols = 1;
            if (cols > 7) cols = 7;
            return itemPickupId | (deg << 16) | (cols << 25);
        }

        public static bool TryUnpackDirectionalBarrageParams(
            int packed,
            out int itemPickupId,
            out float angleDegrees,
            out int barrageColumns)
        {
            itemPickupId = 0;
            angleDegrees = 0f;
            barrageColumns = 0;
            if (packed <= 0 || (packed >> 28) != 0) return false;
            int id = packed & 0xFFFF;
            int deg = (packed >> 16) & 511;
            int cols = (packed >> 25) & 7;
            if (id == 0 || id == ushort.MaxValue || deg >= 360 || cols < 1) return false;
            itemPickupId = id;
            angleDegrees = (float)deg;
            barrageColumns = cols;
            return true;
        }

        public static bool ShouldSendClientDirectionalBarrageRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalUser,
            bool doesBarrage,
            bool isAlreadyDoingBarrage,
            int itemPickupId)
        {
            return isClient
                && sessionActive
                && isLocalUser
                && doesBarrage
                && !isAlreadyDoingBarrage
                && itemPickupId > 0;
        }

        public static bool IsDirectionalBarrageTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packedId)
        {
            int pickupId;
            float angleDegrees;
            int cols;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackDirectionalBarrageParams(packedId, out pickupId, out angleDegrees, out cols);
        }

        public static bool ShouldSendClientSynergyRollGoopRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasGoop,
            int itemPickupId,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && hasGoop
                && itemPickupId > 0
                && elapsedSinceLastSend >= throttleInterval;
        }

        public static bool IsSynergyRollGoopTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientPlayerOrbitalExplosionRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool explodesOnTrigger,
            bool hitEnemyActor,
            float elapsedSinceLastExplosion,
            int sourceItemId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && explodesOnTrigger
                && hitEnemyActor
                && elapsedSinceLastExplosion > 5f
                && sourceItemId > 0;
        }

        public static bool IsPlayerOrbitalExplosionTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int itemPickupId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && itemPickupId > 0;
        }

        public static bool ShouldSendClientNonBlueOrbitalBulletDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool damagesEnemiesOnShot,
            bool hitProjectile,
            float cooldownRemaining,
            float damage,
            int sourceItemId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && damagesEnemiesOnShot
                && hitProjectile
                && cooldownRemaining <= 0f
                && damage > 0f
                && sourceItemId != 270;
        }

        public static bool ShouldSendClientTempOrbitalEnemyDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hitEnemyActor,
            float collisionDamage)
        {
            return isClient && sessionActive && isLocalOwner && hitEnemyActor && collisionDamage > 0f;
        }

        public static bool ShouldSendClientTempOrbitalDestroyBulletRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool isEnemyProjectile,
            uint remoteProjectileId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && isEnemyProjectile
                && remoteProjectileId > 0U
                && remoteProjectileId <= (uint)int.MaxValue;
        }

        public static bool IsOrbitalDestroyBulletTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int projectileId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && projectileId > 0;
        }

        public static int EncodeCompanionIgniteRadius(float radius)
        {
            return ClampRoundToRange(radius * 10f, 10, 500);
        }

        public static float DecodeClampedCompanionIgniteRadius(int encoded)
        {
            if (encoded <= 10) return 1f;
            if (encoded >= 500) return 50f;
            return encoded * 0.1f;
        }

        public static bool ShouldSendClientCompanionRadialIgniteRequest(
            bool isClient,
            bool sessionActive,
            bool replayingTrap,
            bool hasFireEffect,
            bool withinOwnerRange,
            float radius)
        {
            return isClient
                && sessionActive
                && !replayingTrap
                && hasFireEffect
                && withinOwnerRange
                && radius > 0f;
        }

        public static bool IsCompanionRadialIgniteTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int encodedRadius)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && encodedRadius >= 10
                && encodedRadius <= 500;
        }

        public static bool ShouldEmitLocalMicroBlank(
            bool sessionActive,
            bool replayingBlank,
            bool isLocalPrimaryOwner,
            bool hasPosition,
            float blankRadius)
        {
            return sessionActive
                && !replayingBlank
                && isLocalPrimaryOwner
                && hasPosition
                && blankRadius > 0f;
        }

        public static bool ShouldSendClientHungryEatBulletRequest(
            bool isClient,
            bool sessionActive,
            bool notSated,
            bool isLocalPlayerProjectile,
            bool isEnemyProjectile,
            uint remoteProjectileId)
        {
            return isClient
                && sessionActive
                && notSated
                && isLocalPlayerProjectile
                && isEnemyProjectile
                && remoteProjectileId > 0U
                && remoteProjectileId <= (uint)int.MaxValue;
        }

        public static bool IsHungryEatBulletTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int projectileId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && projectileId > 0;
        }

        public static bool ShouldSendClientAuraOnReloadIgniteRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool ignitesEnemies,
            bool hasHitEnemy,
            int gunPickupId,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && ignitesEnemies
                && hasHitEnemy
                && gunPickupId > 0
                && elapsedSinceLastSend >= throttleInterval;
        }

        public static bool IsAuraOnReloadIgniteTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte normalAction,
            byte synergyAction,
            int gunPickupId,
            out bool useSynergyRadius)
        {
            useSynergyRadius = action == synergyAction;
            return isAuthoritativeHost
                && sessionActive
                && (action == normalAction || action == synergyAction)
                && gunPickupId > 0;
        }

        public static bool ShouldForwardClientSackKnightAttack(
            bool isClient,
            bool sessionActive,
            bool isLocalCompanionOwner,
            bool hasValidTarget,
            float damage)
        {
            return isClient && sessionActive && isLocalCompanionOwner && hasValidTarget && damage > 0f;
        }

        public static bool IsSackKnightPoisonTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && enemyId > 0;
        }

        public static bool ShouldForwardClientHammerOfDawnDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool disposed,
            float damage,
            float radius)
        {
            return isClient && sessionActive && isLocalOwner && !disposed && damage > 0f && radius > 0f;
        }

        public static bool ShouldSendClientHammerOfDawnGoopRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool disposed,
            bool hasFireGoop,
            float radius,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && !disposed
                && hasFireGoop
                && radius > 0f
                && elapsedSinceLastSend >= throttleInterval;
        }

        public static bool IsHammerOfDawnGoopTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int encodedRadius)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && encodedRadius >= 10
                && encodedRadius <= 500;
        }

        public static bool ShouldForwardClientComplexTrailDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            float spawnDistance,
            float movedDistance)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && spawnDistance > 0f
                && movedDistance >= spawnDistance * 0.5f;
        }

        public const int GoopLineModeIgnite = 0;
        public const int GoopLineModeFreeze = 1;
        public const int GoopLineModeElectrify = 2;

        public static bool ShouldForwardClientBloodthirstAura(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool isGhost,
            bool isStealthed,
            bool dungeonGenerating,
            float deltaTime,
            float radius,
            float dps)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && !isGhost
                && !isStealthed
                && !dungeonGenerating
                && deltaTime > 0f
                && radius > 0f
                && dps > 0f;
        }

        public static bool ShouldCreditClientBloodthirstKill(
            bool hasBloodthirst,
            bool fatal,
            float elapsedSinceBloodthirstHit,
            float maxWindowSeconds)
        {
            return hasBloodthirst
                && fatal
                && elapsedSinceBloodthirstHit >= 0f
                && elapsedSinceBloodthirstHit <= maxWindowSeconds;
        }

        public static bool ShouldSyncClientTrailZone(
            bool isClient,
            bool sessionActive,
            float damageToDeal,
            bool appliesFire)
        {
            return isClient
                && sessionActive
                && (damageToDeal > 0f || appliesFire);
        }

        public static bool IsTrailZoneFireTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && enemyId > 0;
        }

        public static int PackEnemyIdAndDurationTenths(int enemyId, float durationSeconds)
        {
            if (enemyId <= 0 || enemyId > 0xFFFFF || durationSeconds <= 0f) return 0;
            int tenths = (int)System.Math.Round(durationSeconds * 10.0);
            if (tenths < 1) tenths = 1;
            if (tenths > 150) tenths = 150;
            return (tenths << 20) | (enemyId & 0xFFFFF);
        }

        public static bool TryUnpackEnemyIdAndDurationTenths(
            int packed,
            out int enemyId,
            out float durationSeconds)
        {
            enemyId = 0;
            durationSeconds = 0f;
            if (packed <= 0 || (packed & ~0xFFFFFFF) != 0) return false;
            int id = packed & 0xFFFFF;
            int tenths = (packed >> 20) & 0xFF;
            if (id <= 0 || tenths < 1 || tenths > 150) return false;
            enemyId = id;
            durationSeconds = tenths / 10f;
            return true;
        }

        public static bool ShouldSendClientBoomerangStunRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            int enemyId,
            float stunDuration)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && enemyId > 0
                && stunDuration > 0f;
        }

        public static bool IsBoomerangStunTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packed)
        {
            int enemyId;
            float durationSeconds;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackEnemyIdAndDurationTenths(packed, out enemyId, out durationSeconds);
        }

        public static int PackRadiusAndDurationTenths(float radius, float durationSeconds)
        {
            if (radius <= 0f || durationSeconds <= 0f) return 0;
            int rTenths = (int)System.Math.Round(radius * 10.0);
            if (rTenths < 5) rTenths = 5;
            if (rTenths > 250) rTenths = 250;
            int dTenths = (int)System.Math.Round(durationSeconds * 10.0);
            if (dTenths < 1) dTenths = 1;
            if (dTenths > 300) dTenths = 300;
            return (dTenths << 12) | (rTenths & 0xFFF);
        }

        public static bool TryUnpackRadiusAndDurationTenths(
            int packed,
            out float radius,
            out float durationSeconds)
        {
            radius = 0f;
            durationSeconds = 0f;
            if (packed <= 0 || (packed & ~0x1FFFFF) != 0) return false;
            int rTenths = packed & 0xFFF;
            int dTenths = (packed >> 12) & 0x1FF;
            if (rTenths < 5 || rTenths > 250 || dTenths < 1 || dTenths > 300) return false;
            radius = rTenths / 10f;
            durationSeconds = dTenths / 10f;
            return true;
        }

        public static bool ShouldSendClientHeatRingRequest(
            bool isClient,
            bool sessionActive,
            bool hasEffect,
            float radius,
            float durationSeconds)
        {
            return isClient
                && sessionActive
                && hasEffect
                && radius > 0f
                && durationSeconds > 0f;
        }

        public static bool IsHeatRingIgniteTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packed)
        {
            float radius;
            float durationSeconds;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackRadiusAndDurationTenths(packed, out radius, out durationSeconds);
        }

        public static int PackGoopLineParams(int mode, float angleDeg, float length, float radius)
        {
            if (mode < GoopLineModeIgnite || mode > GoopLineModeElectrify || length <= 0f || radius <= 0f) return 0;
            int deg = (int)System.Math.Round(angleDeg) % 360;
            if (deg < 0) deg += 360;
            int lenTenths = (int)System.Math.Round(length * 10.0);
            if (lenTenths < 1) lenTenths = 1;
            if (lenTenths > 600) lenTenths = 600;
            int radTenths = (int)System.Math.Round(radius * 10.0);
            if (radTenths < 1) radTenths = 1;
            if (radTenths > 60) radTenths = 60;
            return (radTenths << 21) | (lenTenths << 11) | (deg << 2) | (mode & 3);
        }

        public static bool TryUnpackGoopLineParams(
            int packed,
            out int mode,
            out float angleDeg,
            out float length,
            out float radius)
        {
            mode = 0;
            angleDeg = 0f;
            length = 0f;
            radius = 0f;
            if (packed <= 0 || (packed & ~0x7FFFFFF) != 0) return false;
            int m = packed & 3;
            int deg = (packed >> 2) & 0x1FF;
            int lenTenths = (packed >> 11) & 0x3FF;
            int radTenths = (packed >> 21) & 0x3F;
            if (m > GoopLineModeElectrify || deg > 359 || lenTenths < 1 || lenTenths > 600 || radTenths < 1 || radTenths > 60)
                return false;
            mode = m;
            angleDeg = deg;
            length = lenTenths / 10f;
            radius = radTenths / 10f;
            return true;
        }

        public static bool ShouldSendClientGoopLineRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            float length,
            float radius,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && length > 0f
                && radius > 0f
                && elapsedSinceLastSend >= throttleInterval;
        }

        public static bool IsGoopLineInteractTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packed)
        {
            int mode;
            float angleDeg;
            float length;
            float radius;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackGoopLineParams(packed, out mode, out angleDeg, out length, out radius);
        }

        public static bool ShouldSendClientGoopReloadClearRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool goopReloadsFree,
            bool hasCurrentGoop,
            bool isReloading,
            float reloadTime,
            bool isHeroSwordBlank)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && goopReloadsFree
                && hasCurrentGoop
                && !isReloading
                && reloadTime >= 0f
                && !isHeroSwordBlank;
        }

        public static bool IsClearGoopCircleTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int encodedRadiusTenths)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && encodedRadiusTenths >= 5
                && encodedRadiusTenths <= 80;
        }

        public static bool ShouldForwardClientCheeseWheelCollision(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            int enemyId)
        {
            return isClient && sessionActive && isLocalOwner && enemyId >= 0 && enemyId <= ushort.MaxValue;
        }

        public static bool CanCheeseWheelEatEnemy(
            bool isNormalEnemy,
            bool hasHealthHaver,
            bool isDead,
            bool isGone,
            bool isVulnerable,
            bool isHarmlessEnemy,
            bool isBoss,
            bool isSubboss,
            bool isDemonWall,
            bool hasCompanionOwner,
            bool hasCompanionController,
            bool canTargetPlayers,
            bool isPredictedEaten)
        {
            return isNormalEnemy
                && hasHealthHaver
                && !isDead
                && !isGone
                && isVulnerable
                && !isHarmlessEnemy
                && !isBoss
                && !isSubboss
                && !isDemonWall
                && !hasCompanionOwner
                && !hasCompanionController
                && canTargetPlayers
                && !isPredictedEaten;
        }

        public static bool IsCheeseWheelEatEnemyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && enemyId >= 0 && enemyId <= ushort.MaxValue;
        }

        public static bool ShouldForwardClientKthuliberSoulDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalCollector,
            bool hasSoulEnemy)
        {
            return isClient && sessionActive && isLocalCollector && hasSoulEnemy;
        }

        public static bool ShouldForwardClientMicroCuccoDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            int enemyId,
            float distance,
            float damage)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && enemyId > 0
                && distance < 0.5f
                && damage > 0f;
        }

        public static bool ShouldForwardClientBonusSpecificDamage(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool killedEnemy,
            bool guidMatched,
            int enemyId,
            float bonusDamage)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && !killedEnemy
                && guidMatched
                && enemyId > 0
                && bonusDamage > 0f;
        }

        public static bool ShouldSendClientAppliesGoopDoerRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasGoop,
            bool synergySatisfied,
            int enemyId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && hasGoop
                && synergySatisfied
                && enemyId > 0 && enemyId <= 0x1FFFF;
        }

        public static bool IsAppliesGoopDoerTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction
                && enemyId > 0 && enemyId <= 0x1FFFF;
        }

        public static bool ShouldSendClientBlackRevolverRedirectRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool isEnemyBullet,
            uint projectileId,
            float dirSqrMagnitude)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && isEnemyBullet
                && projectileId > 0U
                && projectileId <= (uint)int.MaxValue
                && dirSqrMagnitude > 0.0001f;
        }

        public static bool IsBlackRevolverRedirectTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int projectileId,
            float dirSqrMagnitude)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && projectileId > 0
                && dirSqrMagnitude > 0.0001f;
        }

        public static bool ShouldCheckClientOwnerlessKiPulse(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool isOnCooldown,
            int activatedCount,
            bool isInAirRoll,
            float detectionRadius)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && !isOnCooldown
                && activatedCount <= 0
                && isInAirRoll
                && detectionRadius > 0f;
        }

        public static bool ShouldSendClientCharmStatusRequest(
            bool isClient,
            bool sessionActive,
            bool isCharmedBowDirect,
            int enemyId,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && !isCharmedBowDirect
                && enemyId > 0
                && elapsedSinceLastSend >= throttleInterval;
        }

        public static bool IsClientCharmStatusTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && enemyId > 0;
        }

        public static int PackEnemySlowParams(int enemyId, float speedMultiplier, float durationSeconds)
        {
            if (enemyId <= 0 || enemyId > 0x1FFFF || speedMultiplier <= 0f || speedMultiplier >= 1f || durationSeconds <= 0f)
                return 0;
            int speedPct = (int)System.Math.Round(speedMultiplier * 100.0);
            if (speedPct < 10) speedPct = 10;
            if (speedPct > 95) speedPct = 95;
            int durSec = (int)System.Math.Round(durationSeconds);
            if (durSec < 1) durSec = 1;
            if (durSec > 20) durSec = 20;
            return (durSec << 24) | (speedPct << 17) | (enemyId & 0x1FFFF);
        }

        public static bool TryUnpackEnemySlowParams(
            int packed,
            out int enemyId,
            out float speedMultiplier,
            out float durationSeconds)
        {
            enemyId = 0;
            speedMultiplier = 0f;
            durationSeconds = 0f;
            if (packed <= 0 || (packed & ~0x1FFFFFFF) != 0) return false;
            int id = packed & 0x1FFFF;
            int speedPct = (packed >> 17) & 0x7F;
            int durSec = (packed >> 24) & 0x1F;
            if (id <= 0 || speedPct < 10 || speedPct > 95 || durSec < 1 || durSec > 20) return false;
            enemyId = id;
            speedMultiplier = speedPct / 100f;
            durationSeconds = durSec;
            return true;
        }

        public static bool ShouldSendClientSlowStatusRequest(
            bool isClient,
            bool sessionActive,
            int enemyId,
            float speedMultiplier,
            float durationSeconds,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && enemyId > 0
                && speedMultiplier > 0f
                && speedMultiplier < 1f
                && durationSeconds > 0f
                && elapsedSinceLastSend >= throttleInterval;
        }

        public static bool IsClientSlowStatusTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packed)
        {
            int enemyId;
            float speedMult;
            float durSec;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackEnemySlowParams(packed, out enemyId, out speedMult, out durSec);
        }

        public static bool ShouldSendClientBeamTransmogRequest(
            bool isClient,
            bool sessionActive,
            int itemPickupId,
            int enemyId,
            bool isBoss)
        {
            return isClient
                && sessionActive
                && itemPickupId > 0
                && enemyId >= 0 && enemyId <= ushort.MaxValue
                && !isBoss;
        }

        public static bool IsClientBeamTransmogTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction
                && enemyId > 0 && enemyId <= 0x1FFFF;
        }

        public static bool ShouldSendClientDejamEnemyRequest(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool dejams,
            bool isBlackPhantom,
            int enemyId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && dejams
                && isBlackPhantom
                && enemyId > 0;
        }

        public static bool IsDejamEnemyTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost && sessionActive && action == expectedAction && enemyId > 0;
        }

        public static int PackPickupIdAndAngleDeg(int pickupId, float angleDeg)
        {
            if (pickupId <= 0 || pickupId >= ushort.MaxValue) return 0;
            int deg = (int)System.Math.Round(angleDeg) % 360;
            if (deg < 0) deg += 360;
            return (deg << 16) | pickupId;
        }

        public static bool TryUnpackPickupIdAndAngleDeg(
            int packed,
            out int pickupId,
            out float angleDeg)
        {
            pickupId = 0;
            angleDeg = 0f;
            int id = packed & 0xFFFF;
            int deg = packed >> 16;
            if (id == 0 || id == ushort.MaxValue || deg < 0 || deg > 359) return false;
            pickupId = id;
            angleDeg = deg;
            return true;
        }

        public static bool ShouldSendClientKatanaChainRequest(
            bool isClient,
            bool sessionActive,
            bool fatal,
            int pickupId)
        {
            return isClient && sessionActive && fatal && pickupId > 0;
        }

        public static bool IsKatanaChainExplosionTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int packed)
        {
            int pickupId;
            float angleDeg;
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && TryUnpackPickupIdAndAngleDeg(packed, out pickupId, out angleDeg);
        }

        public static bool ShouldRecordClientOnKilledSynergyHit(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool killed,
            bool triggersOnDamagedOnly,
            bool hasSynergy,
            int enemyId,
            int gunPickupId)
        {
            return isClient
                && sessionActive
                && isLocalOwner
                && !killed
                && !triggersOnDamagedOnly
                && hasSynergy
                && (uint)enemyId <= ushort.MaxValue
                && gunPickupId > 0;
        }

        public static bool ShouldTriggerClientOnKilledSynergy(
            bool fatal,
            float elapsedSinceHit,
            float maxWindowSeconds,
            bool usesCooldown,
            float elapsedSinceLastActive,
            float cooldown)
        {
            return fatal
                && elapsedSinceHit >= 0f
                && elapsedSinceHit <= maxWindowSeconds
                && (!usesCooldown || elapsedSinceLastActive > cooldown);
        }

        public static bool ShouldScopeClientReloadBlankUpdate(
            bool isClient,
            bool sessionActive,
            bool isReloading,
            bool blankDuringReload,
            bool reflectDuringReload,
            bool isLocalOwner)
        {
            return isClient
                && sessionActive
                && isReloading
                && blankDuringReload
                && !reflectDuringReload
                && isLocalOwner;
        }

        public static bool ShouldScopeClientBlinkBulletClear(
            bool isClient,
            bool sessionActive,
            bool isLocalPlayer)
        {
            return isClient && sessionActive && isLocalPlayer;
        }

        public static bool ShouldScopeClientExplosionBulletDeletion(
            bool isClient,
            bool sessionActive)
        {
            return isClient && sessionActive;
        }

        public static bool ShouldScopeClientBeamBulletClear(
            bool isClient,
            bool sessionActive,
            bool isRemoteProjectile,
            bool isLocalBeamOwner)
        {
            return isClient && sessionActive && isRemoteProjectile && isLocalBeamOwner;
        }

        public static bool ShouldScopeClientInstantAllBulletClear(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner)
        {
            return isClient && sessionActive && isLocalOwner;
        }

        public static bool ShouldForwardClientBlockerBulletContact(
            bool isClient,
            bool sessionActive,
            bool hasRemoteProjectileId,
            bool isLocalPlayerOrbital,
            bool isLocalBreakableShield)
        {
            return isClient
                && sessionActive
                && hasRemoteProjectileId
                && (isLocalPlayerOrbital || isLocalBreakableShield);
        }

        public static bool ShouldRestoreClientShootableEnemyProjectileCollision(
            bool isClient,
            bool sessionActive,
            bool prefabCollidesWithProjectiles,
            bool prefabCollidesOnlyWithPlayerProjectiles,
            bool isRobotechProjectile,
            int prefabProjectileHitHealth)
        {
            return isClient
                && sessionActive
                && prefabCollidesWithProjectiles
                && (prefabCollidesOnlyWithPlayerProjectiles || isRobotechProjectile || prefabProjectileHitHealth > 0);
        }

        public static bool ShouldForwardClientShootableProjectileHit(
            bool isClient,
            bool sessionActive,
            bool hasRemoteProjectileId,
            bool targetCollidesWithProjectiles,
            bool isLocalPlayerBullet)
        {
            return isClient
                && sessionActive
                && hasRemoteProjectileId
                && targetCollidesWithProjectiles
                && isLocalPlayerBullet;
        }

        public static bool IsClientShootableProjectileHitTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int rawProjectileId,
            int damageSteps)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && rawProjectileId != 0
                && damageSteps >= 1
                && damageSteps <= 4;
        }

        public static bool ShouldScopeClientProjectileRoomTargets(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner)
        {
            return isClient && sessionActive && isLocalOwner;
        }

        public static bool ShouldScopeClientBeamRoomTargets(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hitsEnemies)
        {
            return isClient && sessionActive && isLocalOwner && hitsEnemies;
        }

        public static bool ShouldCaptureClientSharkExplosion(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasExplosiveSharksSynergy)
        {
            return isClient && sessionActive && isLocalOwner && hasExplosiveSharksSynergy;
        }

        public static bool ShouldOverrideClientProjectileImpactSeek(
            bool isClient,
            bool sessionActive,
            bool applyRandomBounce,
            bool isLocalOwner,
            bool hasNullParentRoom)
        {
            return isClient
                && sessionActive
                && applyRandomBounce
                && isLocalOwner
                && hasNullParentRoom;
        }

        public static bool ShouldOverrideClientOrbitalAcquireTarget(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner,
            bool hasRoom)
        {
            return isClient && sessionActive && isLocalOwner && hasRoom;
        }

        public static bool ShouldScopeClientNearestEnemyLookup(
            bool isClient,
            bool sessionActive,
            bool isOwnerEligible)
        {
            return isClient && sessionActive && isOwnerEligible;
        }

        public static bool ShouldScopeClientAmbientSynergyTargets(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner)
        {
            return isClient && sessionActive && isLocalOwner;
        }

        public static bool ShouldAttributeCompanionProjectileToPrimaryPlayer(
            bool sessionActive,
            bool ownedByPrimaryPlayer,
            bool hasProjectile)
        {
            return sessionActive && ownedByPrimaryPlayer && hasProjectile;
        }

        public static bool ShouldScopeClientCompanionRoomTargets(
            bool isClient,
            bool sessionActive,
            bool ownedByPrimaryPlayer)
        {
            return isClient && sessionActive && ownedByPrimaryPlayer;
        }

        public static bool ShouldInterceptClientMonsterBallCapture(
            bool isClient,
            bool sessionActive,
            bool ownedByPrimaryPlayer,
            bool hasDebris)
        {
            return isClient && sessionActive && ownedByPrimaryPlayer && hasDebris;
        }

        public static bool IsMonsterBallCaptureTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyId)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && enemyId > 0;
        }

        public static bool ShouldInterceptClientMonsterBallRelease(
            bool isClient,
            bool sessionActive,
            bool ownedByPrimaryPlayer,
            bool hasDebris,
            bool hasStoredGuid)
        {
            return isClient && sessionActive && ownedByPrimaryPlayer && hasDebris && hasStoredGuid;
        }

        public static bool IsMonsterBallReleaseTrapRequest(
            bool isAuthoritativeHost,
            bool sessionActive,
            byte action,
            byte expectedAction,
            int enemyEntryIndex,
            float posX,
            float posY)
        {
            return isAuthoritativeHost
                && sessionActive
                && action == expectedAction
                && enemyEntryIndex >= 0
                && !float.IsNaN(posX) && !float.IsInfinity(posX)
                && !float.IsNaN(posY) && !float.IsInfinity(posY);
        }

        public static bool ShouldInvokeClientDealtDamageContextCallback(
            bool hasTarget,
            bool hasDelegate)
        {
            return hasTarget && hasDelegate;
        }

        public static bool ShouldScopeClientReplicaEnemyCheck(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner)
        {
            return isClient && sessionActive && isLocalOwner;
        }

        public static bool ShouldScopeClientSpawnObjectEnemyCheck(
            bool isClient,
            bool sessionActive,
            bool requireEnemiesInRoom,
            bool isLocalOwner)
        {
            return isClient && sessionActive && requireEnemiesInRoom && isLocalOwner;
        }

        public static bool ShouldScopeClientDirectStunForward(
            bool isClient,
            bool sessionActive,
            bool isLocalOwner)
        {
            return isClient && sessionActive && isLocalOwner;
        }

        public static bool ShouldSendClientScopedStunRequest(
            bool isClient,
            bool sessionActive,
            bool scopeActive,
            int enemyId,
            bool isBoss,
            float durationSeconds,
            float elapsedSinceLastSend,
            float throttleInterval)
        {
            return isClient
                && sessionActive
                && scopeActive
                && enemyId > 0
                && !isBoss
                && durationSeconds > 0f
                && elapsedSinceLastSend >= throttleInterval;
        }
    }
}
