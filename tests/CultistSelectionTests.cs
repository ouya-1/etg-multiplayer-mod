using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class CultistSelectionTests
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        // 1. Online selection enablement & local co-op preservation
        Require(CultistSelectionRules.ShouldEnableOnlineCultistSelection(true, false, false, false),
            "Host in foyer must enable online Cultist selection");
        Require(CultistSelectionRules.ShouldEnableOnlineCultistSelection(false, true, false, false),
            "Client in foyer must enable online Cultist selection");
        Require(CultistSelectionRules.ShouldEnableOnlineCultistSelection(false, false, true, false),
            "Started online session must enable online Cultist selection");
        Require(!CultistSelectionRules.ShouldEnableOnlineCultistSelection(false, false, false, false),
            "Offline solo foyer must NOT unlock Cultist as a standalone menu/foyer character");
        Require(!CultistSelectionRules.ShouldEnableOnlineCultistSelection(true, false, true, true),
            "Native local COOP_2_PLAYER mode must stay untouched");
        Console.WriteLine("PASS online-selection-gating");

        // 2. Recovery preparation works even when sessionStarted=false (e.g., Restart foyer return)
        Require(CultistSelectionRules.ShouldPrepareCultistForRecovery(7, false),
            "Recovery for CoopCultist (7) must prepare Cultist flag even before sessionStarted");
        Require(!CultistSelectionRules.ShouldPrepareCultistForRecovery(0, false),
            "Recovery for Pilot (0) does not force Cultist preparation");
        Require(!CultistSelectionRules.ShouldPrepareCultistForRecovery(7, true),
            "Native COOP_2_PLAYER recovery is left untouched");
        Console.WriteLine("PASS recovery-preparation-gating");

        // 3. Mid-foyer join sortedByXAxis insertion preserves currentSelected target
        float[] xs = new float[] { 10f, 20f, 30f, 40f };
        int sel = 2; // pointing at 30f
        int idx = CultistSelectionRules.ComputeSortedInsertIndex(xs, 15f, ref sel);
        Require(idx == 1 && sel == 3, "Inserting left of currentSelected must shift currentSelected right");

        int sel2 = 1; // pointing at 20f
        int idx2 = CultistSelectionRules.ComputeSortedInsertIndex(xs, 35f, ref sel2);
        Require(idx2 == 3 && sel2 == 1, "Inserting right of currentSelected must keep currentSelected unchanged");

        int sel3 = 0; // pointing at 10f
        int idx3 = CultistSelectionRules.ComputeSortedInsertIndex(xs, 5f, ref sel3);
        Require(idx3 == 0 && sel3 == 1, "Inserting at index 0 must shift currentSelected from 0 to 1");
        Console.WriteLine("PASS mid-foyer-sorted-insert");

        // 4. Paradox -> Cultist random starting equipment isolation
        Require(CultistSelectionRules.ShouldSuppressRandomStartingEquipment(true, false),
            "Standalone Cultist in SINGLE_PLAYER must suppress Paradox-inherited random starting equipment");
        Require(!CultistSelectionRules.ShouldSuppressRandomStartingEquipment(false, false),
            "Paradox itself (not Cultist) must keep random starting equipment");
        Require(!CultistSelectionRules.ShouldSuppressRandomStartingEquipment(true, true),
            "Native COOP_2_PLAYER Cultist must keep native co-op Paradox inheritance");
        Console.WriteLine("PASS paradox-random-loadout-isolation");

        // 5. Menu Options.LastPlayedCharacter preservation
        Require(CultistSelectionRules.ShouldPreserveLastPlayedCharacter(7),
            "Selecting Cultist must preserve Options.LastPlayedCharacter");
        Require(!CultistSelectionRules.ShouldPreserveLastPlayedCharacter(0),
            "Selecting Pilot updates Options.LastPlayedCharacter normally");
        Console.WriteLine("PASS menu-last-played-preservation");

        // 6. Apple costume swapper reset in SINGLE_PLAYER, untouched in COOP_2_PLAYER
        Require(CultistSelectionRules.ShouldResetCultistCostumeSwapper(7, true, false, false, false, false, true),
            "Active Cultist costume swapper in SINGLE_PLAYER foyer must sync/reset");
        Require(!CultistSelectionRules.ShouldResetCultistCostumeSwapper(7, true, true, false, false, false, true),
            "Native COOP_2_PLAYER keeps native swapper behavior");
        Require(!CultistSelectionRules.ShouldResetCultistCostumeSwapper(0, true, false, false, false, false, true),
            "Non-Cultist swapper already handled natively");
        Require(!CultistSelectionRules.ShouldResetCultistCostumeSwapper(7, false, false, false, false, false, true),
            "Locked/inactive swapper must not be activated");
        Console.WriteLine("PASS costume-swapper-reset");

        // 7. Standalone solo Cultist Ark termination (must ship in Phase A, independent of sessionStarted)
        Require(CultistSelectionRules.ShouldBlockSoloStandaloneCultistCoopPast(7, false, false, false),
            "Offline standalone Cultist (no session, not local coop, no secondary) must be blocked from fs_coop");
        Require(!CultistSelectionRules.ShouldBlockSoloStandaloneCultistCoopPast(7, true, false, false),
            "Online session Cultist is NOT blocked by solo guard (handled by multiplayer past routing)");
        Require(!CultistSelectionRules.ShouldBlockSoloStandaloneCultistCoopPast(7, false, true, true),
            "Native local COOP_2_PLAYER Cultist with SecondaryPlayer must keep native fs_coop");
        Require(!CultistSelectionRules.ShouldBlockSoloStandaloneCultistCoopPast(0, false, false, false),
            "Offline Pilot must keep native Ark routing");
        Console.WriteLine("PASS solo-cultist-ark-termination");

        Console.WriteLine("SUMMARY PASS");
        return 0;
    }
}
