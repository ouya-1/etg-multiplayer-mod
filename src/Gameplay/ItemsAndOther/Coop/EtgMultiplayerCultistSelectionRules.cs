using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pure rules for online Cultist (CoopCultist = 7) foyer selection, recovery preparation,
    /// Paradox random-loadout isolation, costume swapper reset, menu preference protection,
    /// and standalone solo Cultist Ark termination.
    /// </summary>
    internal static class CultistSelectionRules
    {
        internal const int CoopCultistCharacterId = 7;
        internal const string CultistPrefabPath = "PlayerCoopCultist";
        internal const string CultistIdleAnimation = "idle_twohands";
        internal const string CultistFsmSittingState = "Sitting Around";
        internal const string CultistFsmTestState = "Test PS4 Controller";
        internal const string CultistFsmSwitchboardState = "Mode Switchboard";
        internal const string CultistFsmFirstSpeechState = "First Speech";
        internal const string CultistFsmChangeState = "Do Character Change";
        internal const string CultistOldDialogueKey = "#CHARACTER_SELECT_COOP_START";
        internal const string CultistNewDialogueKey = "#CHARACTER_SELECT_CHANGE_QUESTION";
        internal const float CultistOverheadOffsetY = 2.25f;

        internal static bool IsCultistPrefabPath(string prefabPath)
        {
            return string.Equals(prefabPath, CultistPrefabPath, StringComparison.Ordinal);
        }

        internal static bool ShouldEnableOnlineCultistSelection(
            bool hosting, bool isClient, bool sessionStarted, bool isLocalCoop)
        {
            return (hosting || isClient || sessionStarted) && !isLocalCoop;
        }

        internal static bool ShouldPrepareCultistForRecovery(byte characterIdentity, bool isLocalCoop)
        {
            return characterIdentity == CoopCultistCharacterId && !isLocalCoop;
        }

        internal static bool ShouldSuppressRandomStartingEquipment(bool isCultist, bool isLocalCoop)
        {
            return isCultist && !isLocalCoop;
        }

        internal static bool ShouldPreserveLastPlayedCharacter(int characterIdentity)
        {
            return characterIdentity == CoopCultistCharacterId;
        }

        internal static bool ShouldResetCultistCostumeSwapper(
            int targetCharacterId, bool isActive, bool isLocalCoop,
            bool isReturningToBreach, bool isSelectingCharacter, bool isLoadingLevel, bool hasPrimaryPlayer)
        {
            return isActive && targetCharacterId == CoopCultistCharacterId && !isLocalCoop
                && !isReturningToBreach && !isSelectingCharacter && !isLoadingLevel && hasPrimaryPlayer;
        }

        internal static bool ShouldBlockSoloStandaloneCultistCoopPast(
            int shotCharacterId, bool sessionStarted, bool isLocalCoop, bool hasSecondaryPlayer)
        {
            return shotCharacterId == CoopCultistCharacterId
                && !sessionStarted && !isLocalCoop && !hasSecondaryPlayer;
        }

        internal static int ComputeSortedInsertIndex(IList<float> existingXPositions, float newX, ref int currentSelected)
        {
            int insertIndex = existingXPositions.Count;
            for (int i = 0; i < existingXPositions.Count; i++)
            {
                if (newX < existingXPositions[i])
                {
                    insertIndex = i;
                    break;
                }
            }
            if (currentSelected >= insertIndex)
                currentSelected++;
            return insertIndex;
        }
    }
}
