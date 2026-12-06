using System.Collections.Generic;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for settlement teammate selection, slot attribution, and
    /// result-page exit / SUPERBOSSRUSH return-to-foyer decisions.
    /// </summary>
    internal static class SettlementFlowRules
    {
        /// <summary>
        /// Resolves the local player's authoritative slot (0 for host, mySlot for connected clients).
        /// </summary>
        internal static int ResolveLocalSlot(bool isClient, int mySlot)
        {
            return isClient && mySlot > 0 ? mySlot : 0;
        }

        /// <summary>
        /// Picks the active summary slot, keeping a valid current choice or defaulting to the local player's slot.
        /// </summary>
        internal static int ResolveDefaultSummarySlot(IList<int> slots, int currentSlot, int localSlot)
        {
            if (slots == null || slots.Count == 0) return -1;
            if (currentSlot >= 0 && slots.Contains(currentSlot)) return currentSlot;
            if (localSlot >= 0 && slots.Contains(localSlot)) return localSlot;
            return slots[0];
        }

        /// <summary>
        /// Computes the next participant slot when cycling teammates left (-1) or right (+1).
        /// </summary>
        internal static int ComputeNextSummarySlot(IList<int> slots, int currentSlot, int direction)
        {
            if (slots == null || slots.Count == 0) return -1;
            if (slots.Count == 1) return slots[0];
            int at = slots.IndexOf(currentSlot);
            if (at < 0) at = 0;
            int step = direction < 0 ? -1 : 1;
            int next = ((at + step) % slots.Count + slots.Count) % slots.Count;
            return slots[next];
        }

        /// <summary>
        /// Returns true when the native victory/death page Main Menu / ESC exit must tear down a multiplayer room.
        /// </summary>
        internal static bool ShouldInterceptResultMainMenu(bool sessionStarted, bool hasManualPeer, bool hosting)
        {
            return sessionStarted || hasManualPeer || hosting;
        }

        /// <summary>
        /// Returns true when host pressing quick-restart on a SUPERBOSSRUSH result page should return to the foyer.
        /// </summary>
        internal static bool ShouldOverrideSuperBossRushQuickRestart(
            bool sessionStarted, bool coordinatedRestart, bool isClient, bool isSuperBossRush)
        {
            return sessionStarted && !coordinatedRestart && !isClient && isSuperBossRush;
        }

        /// <summary>
        /// Returns true when the result page quick-restart button should stay visible in SUPERBOSSRUSH multiplayer.
        /// </summary>
        internal static bool ShouldShowSuperBossRushQuickRestartButton(
            bool sessionStarted, bool coordinatedRestart, bool isSuperBossRush)
        {
            return sessionStarted && !coordinatedRestart && isSuperBossRush;
        }

        /// <summary>
        /// Only the coordinated reload of floor 0 owns foyer book cleanup, not other native restart relays.
        /// </summary>
        internal static bool IsCoordinatedFoyerRestart(bool coordinatedRestart, int targetQuickRestartLevel)
        {
            return coordinatedRestart && targetQuickRestartLevel == 0;
        }

        /// <summary>
        /// Returns the localized multiplayer exit label for the result page Main Menu button.
        /// </summary>
        internal static string ResultMainMenuLabel(bool hosting, bool isClient)
        {
            bool en = System.AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null;
            return hosting && !isClient
                ? (en ? "Disband Room" : "解散房间")
                : (en ? "Leave Room" : "退出房间");
        }

        /// <summary>
        /// Returns the localized multiplayer return-to-foyer label for the result page quick-restart button.
        /// </summary>
        internal static string ResultQuickRestartLabel(bool isClient)
        {
            bool en = System.AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null;
            return isClient
                ? (en ? "Waiting for Host" : "等待主机返回集结前厅")
                : (en ? "Return to Foyer" : "返回集结前厅");
        }

        /// <summary>
        /// Returns true when a client receiving settlement should apply the custom co-op past duel freeze and capture.
        /// </summary>
        internal static bool ShouldApplyClientCoopPastDuelSettlement(bool isClient, byte reason)
        {
            return isClient && reason == 3;
        }

        /// <summary>
        /// Returns true when client victory completion must still wait for an active, un-aborted ending replay.
        /// </summary>
        internal static bool ShouldWaitForClientEndingReplay(
            bool isClient, bool hasReplayLease, bool sceneRequiresReplay, bool replayAborted)
        {
            return isClient && !replayAborted && (hasReplayLease || sceneRequiresReplay);
        }

        /// <summary>
        /// Returns true when a player slot should appear in the native death/victory summary switcher.
        /// </summary>
        internal static bool ShouldIncludeSummarySlot(
            bool connected, bool hasRunStats, bool settlementFinalized, bool hasSettlementStats)
        {
            return (connected && hasRunStats) || (settlementFinalized && hasSettlementStats);
        }

        /// <summary>
        /// Returns true when the native equipment page should append missing teammate icons after late settlement arrival.
        /// </summary>
        internal static bool ShouldRefreshMissingEquipment(
            bool hasRenderer, bool pageMatches, bool hasStats, bool hasItems, bool hasExistingCells)
        {
            return hasRenderer && pageMatches && hasStats && hasItems && !hasExistingCells;
        }

        /// <summary>
        /// Returns true when the custom IMGUI team settlement screen owns the display and
        /// should keep the OS cursor visible/unlocked instead of letting GameCursorController hide it.
        /// </summary>
        internal static bool ShouldForceCustomSettlementSystemCursor(
            bool settlementVisible, bool settlementPending, bool settlementFinalized, bool hasNativeDeathPage)
        {
            return settlementVisible && (settlementPending || settlementFinalized) && !hasNativeDeathPage;
        }
    }
}
