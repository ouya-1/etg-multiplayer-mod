using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class SettlementFlowRulesTests
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        // 1. Local slot attribution (Client must own mySlot, never Host 0)
        Require(SettlementFlowRules.ResolveLocalSlot(false, 0) == 0, "Host local slot must be 0");
        Require(SettlementFlowRules.ResolveLocalSlot(false, 2) == 0, "Host local slot remains 0");
        Require(SettlementFlowRules.ResolveLocalSlot(true, 1) == 1, "Client P2 must map to slot 1");
        Require(SettlementFlowRules.ResolveLocalSlot(true, 3) == 3, "Client P4 must map to slot 3");
        Require(SettlementFlowRules.ResolveLocalSlot(true, 0) == 0, "Fallback if mySlot uninitialized");
        Console.WriteLine("PASS local-slot-resolution");

        // 2. Default summary slot picks valid existing selection, else localSlot, else slots[0]
        List<int> slots = new List<int> { 0, 1, 2 };
        Require(SettlementFlowRules.ResolveDefaultSummarySlot(slots, -1, 1) == 1,
            "Client summary page should default to its own slot (1)");
        Require(SettlementFlowRules.ResolveDefaultSummarySlot(slots, -1, 0) == 0,
            "Host summary page should default to its own slot (0)");
        Require(SettlementFlowRules.ResolveDefaultSummarySlot(slots, 2, 1) == 2,
            "Explicitly switched slot must be preserved while valid");
        Require(SettlementFlowRules.ResolveDefaultSummarySlot(slots, 3, 2) == 2,
            "Invalid stale slot must fall back to localSlot");
        Require(SettlementFlowRules.ResolveDefaultSummarySlot(new List<int> { 0, 2 }, -1, 1) == 0,
            "Missing localSlot must fall back to first available slot");
        Require(SettlementFlowRules.ResolveDefaultSummarySlot(new List<int>(), -1, 0) == -1,
            "Empty slots returns -1");
        Console.WriteLine("PASS default-summary-slot");

        // 3. Teammate switch cycling (wraps forward and backward cleanly)
        Require(SettlementFlowRules.ComputeNextSummarySlot(slots, 0, 1) == 1, "0 -> +1 => 1");
        Require(SettlementFlowRules.ComputeNextSummarySlot(slots, 2, 1) == 0, "2 -> +1 wraps => 0");
        Require(SettlementFlowRules.ComputeNextSummarySlot(slots, 0, -1) == 2, "0 -> -1 wraps => 2");
        Require(SettlementFlowRules.ComputeNextSummarySlot(slots, 1, -1) == 0, "1 -> -1 => 0");
        Require(SettlementFlowRules.ComputeNextSummarySlot(new List<int> { 2 }, 2, 1) == 2, "Single slot stays put");
        Require(SettlementFlowRules.ComputeNextSummarySlot(new List<int> { 0, 3 }, 99, -1) == 3,
            "Unknown current slot anchors at 0 then wraps backward to 3");
        Console.WriteLine("PASS teammate-switch-cycling");

        // 4. Result page Main Menu exit, SUPERBOSSRUSH override, and Foyer restart mode cleanup
        Require(SettlementFlowRules.ShouldInterceptResultMainMenu(true, false, false), "Active session intercepts ESC/MainMenu");
        Require(SettlementFlowRules.ShouldInterceptResultMainMenu(false, true, false), "Client with peer intercepts ESC/MainMenu");
        Require(SettlementFlowRules.ShouldInterceptResultMainMenu(false, false, true), "Hosting intercepts ESC/MainMenu");
        Require(!SettlementFlowRules.ShouldInterceptResultMainMenu(false, false, false), "Solo offline keeps native MainMenu");

        Require(SettlementFlowRules.ShouldShowSuperBossRushQuickRestartButton(true, false, true),
            "Multiplayer SUPERBOSSRUSH must show return-to-foyer button");
        Require(!SettlementFlowRules.ShouldShowSuperBossRushQuickRestartButton(true, false, false),
            "Normal mode uses ResultRestartHooks label/visibility path");
        Require(SettlementFlowRules.ShouldOverrideSuperBossRushQuickRestart(true, false, false, true),
            "Host clicking quick restart in SUPERBOSSRUSH routes to RestartToFoyer");
        Require(!SettlementFlowRules.ShouldOverrideSuperBossRushQuickRestart(true, false, true, true),
            "Client in SUPERBOSSRUSH defers to ResultQuickRestartPrefix");
        Require(!SettlementFlowRules.ShouldOverrideSuperBossRushQuickRestart(true, true, false, true),
            "Already in coordinatedRestart must pass through");

        Require(SettlementFlowRules.IsCoordinatedFoyerRestart(true, 0), "Coordinated foyer reload owns cleanup");
        Require(!SettlementFlowRules.IsCoordinatedFoyerRestart(true, 3), "Non-foyer restart keeps its own presentation");
        Require(!SettlementFlowRules.IsCoordinatedFoyerRestart(false, 0), "Uncoordinated call keeps native behavior");
        Require(SettlementFlowRules.ResultMainMenuLabel(true, false) == "解散房间", "Host exit label");
        Require(SettlementFlowRules.ResultMainMenuLabel(false, true) == "退出房间", "Client exit label");
        Require(SettlementFlowRules.ResultQuickRestartLabel(false) == "返回集结前厅", "Host return label");
        Require(SettlementFlowRules.ResultQuickRestartLabel(true) == "等待主机返回集结前厅", "Client return label");
        Console.WriteLine("PASS result-exit-and-superbossrush-rules");

        // 5. Client co-op past duel settlement application, replay abort unblock, summary slot & late equipment refresh
        Require(SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement(true, 3),
            "Client receiving reason=3 must trigger co-op past duel capture/freeze");
        Require(!SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement(false, 3),
            "Host handles reason=3 in RequestVictorySettlement");
        Require(!SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement(true, 1),
            "Client game-over reason=1 uses RequestCoopGameOver path");
        Require(!SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement(true, 2),
            "Client normal victory reason=2 uses native victory page path");

        Require(SettlementFlowRules.ShouldWaitForClientEndingReplay(true, true, false, false),
            "Active guide/convict ending replay holds client victory");
        Require(SettlementFlowRules.ShouldWaitForClientEndingReplay(true, false, true, false),
            "fs_guide/fs_convict scene awaits replay before completion");
        Require(!SettlementFlowRules.ShouldWaitForClientEndingReplay(true, true, true, true),
            "Aborted ending replay must unblock client victory completion");
        Require(!SettlementFlowRules.ShouldWaitForClientEndingReplay(false, true, true, false),
            "Host never blocks on client ending replay");

        Require(SettlementFlowRules.ShouldIncludeSummarySlot(true, true, false, false),
            "Connected slot with runStats is included live");
        Require(SettlementFlowRules.ShouldIncludeSummarySlot(false, false, true, true),
            "Disconnected teammate with finalized settlementStats must remain selectable");
        Require(!SettlementFlowRules.ShouldIncludeSummarySlot(false, true, false, false),
            "Disconnected slot before finalization is omitted from live summary");

        Require(SettlementFlowRules.ShouldRefreshMissingEquipment(true, true, true, true, false),
            "Late frozen teammate equipment triggers right-page refresh");
        Require(!SettlementFlowRules.ShouldRefreshMissingEquipment(true, true, true, true, true),
            "Slot with existing equipment cells does not re-append");
        Require(!SettlementFlowRules.ShouldRefreshMissingEquipment(true, false, true, true, false),
            "Stale renderer from another page must never refresh");
        Require(!SettlementFlowRules.ShouldRefreshMissingEquipment(true, true, true, false, false),
            "Missing cardItems must not refresh");
        Console.WriteLine("PASS batch2-duel-replay-summary-rules");

        // 6. Custom team settlement system-cursor visibility guard
        Require(SettlementFlowRules.ShouldForceCustomSettlementSystemCursor(true, true, false, false),
            "Pending custom team settlement must keep OS cursor visible");
        Require(SettlementFlowRules.ShouldForceCustomSettlementSystemCursor(true, false, true, false),
            "Finalized custom team settlement must keep OS cursor visible");
        Require(!SettlementFlowRules.ShouldForceCustomSettlementSystemCursor(true, true, true, true),
            "Native death summary page must defer cursor back to GameCursorController");
        Require(!SettlementFlowRules.ShouldForceCustomSettlementSystemCursor(false, true, true, false),
            "Hidden settlement must not force OS cursor");
        Require(!SettlementFlowRules.ShouldForceCustomSettlementSystemCursor(true, false, false, false),
            "Inactive settlement state must not force OS cursor");
        Console.WriteLine("PASS custom-settlement-system-cursor-rules");

        Console.WriteLine("SUMMARY PASS");
        return 0;
    }
}
