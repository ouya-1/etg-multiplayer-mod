using System;
using EtgMultiplayer;

public static class NpcCoopRulesTests
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static int Main()
    {
        // 1. Foyer Co-op Cultist & ChangeCoopMode lockout while online
        Require(NpcCoopRules.ShouldDisableLocalCoopCultist(true, false, false, true, false),
            "Host foyer must hide/disable Co-op Cultist");
        Require(NpcCoopRules.ShouldDisableLocalCoopCultist(false, true, false, true, false),
            "Client foyer must hide/disable Co-op Cultist");
        Require(NpcCoopRules.ShouldDisableLocalCoopCultist(false, false, true, true, false),
            "Started online session must hide/disable Co-op Cultist");
        Require(!NpcCoopRules.ShouldDisableLocalCoopCultist(false, false, false, true, false),
            "Solo offline foyer must keep Co-op Cultist available");
        Require(!NpcCoopRules.ShouldDisableLocalCoopCultist(true, false, false, false, false),
            "Non-coop character flags stay unaffected");
        Require(!NpcCoopRules.ShouldDisableLocalCoopCultist(true, false, false, true, true),
            "Already local COOP_2_PLAYER mode is left untouched");

        Require(NpcCoopRules.ShouldBlockChangeCoopMode(true, false, false, true, false),
            "IsTestCoopValid must be rejected while hosting");
        Require(NpcCoopRules.ShouldBlockChangeCoopMode(false, true, false, false, true),
            "TargetCoopMode=true must be blocked on Client");
        Require(!NpcCoopRules.ShouldBlockChangeCoopMode(false, true, false, false, false),
            "Exiting accidental local coop (TargetCoopMode=false) remains allowed");
        Require(!NpcCoopRules.ShouldBlockChangeCoopMode(false, false, false, true, true),
            "Solo offline ChangeCoopMode remains allowed");
        Console.WriteLine("PASS foyer-coop-cultist-rules");

        // 2. Lost Adventurer OnAnyRoomVisited trigger on teammate minimap reveal
        Require(NpcCoopRules.ShouldFireLostAdventurerRoomVisited(true, true, true),
            "Newly revealed locally obscured room during session must notify OnAnyRoomVisited");
        Require(!NpcCoopRules.ShouldFireLostAdventurerRoomVisited(true, false, true),
            "Already revealed room must not fire duplicate OnAnyRoomVisited");
        Require(!NpcCoopRules.ShouldFireLostAdventurerRoomVisited(true, true, false),
            "Locally visited/current room already fired native OnAnyRoomVisited");
        Require(!NpcCoopRules.ShouldFireLostAdventurerRoomVisited(false, true, true),
            "Offline session keeps native path only");
        Console.WriteLine("PASS lost-adventurer-reveal-rules");

        // 3. Gunsling King teammate-cleared target room detection
        Require(NpcCoopRules.IsGunslingTargetAlreadyCleared(false, true, false),
            "Teammate-explored empty room must be treated as already cleared even if locally OBSCURED");
        Require(!NpcCoopRules.IsGunslingTargetAlreadyCleared(false, true, true),
            "Teammate-explored room that still has active enemies remains valid challenge target");
        Require(NpcCoopRules.IsGunslingTargetAlreadyCleared(true, false, false),
            "Locally visible empty room is already cleared");
        Require(!NpcCoopRules.IsGunslingTargetAlreadyCleared(false, false, false),
            "Unexplored room without active enemy flags yet stays eligible until visited");
        Console.WriteLine("PASS gunsling-teammate-room-rules");

        // 4. Synthetic remote room events & Shop ForceSteal local guard
        Require(NpcCoopRules.ShouldSuppressSyntheticNpcRoomEvent(true, true),
            "Synthetic remote room enter/exit must suppress off-screen NPC events");
        Require(!NpcCoopRules.ShouldSuppressSyntheticNpcRoomEvent(true, false),
            "Genuine local room enter/exit keeps native NPC events");
        Require(!NpcCoopRules.ShouldSuppressSyntheticNpcRoomEvent(false, true),
            "Offline session does not suppress room events");

        Require(NpcCoopRules.ShouldAllowLocalShopForceSteal(true, true),
            "Healthy local player in active session may trigger ForceSteal");
        Require(!NpcCoopRules.ShouldAllowLocalShopForceSteal(true, false),
            "Ghost/dead/downed/settled local player must be blocked from ForceSteal");
        Require(NpcCoopRules.ShouldAllowLocalShopForceSteal(false, false),
            "Offline solo preserves native ForceSteal");
        Console.WriteLine("PASS synthetic-room-and-shop-forcesteal-rules");

        Console.WriteLine("SUMMARY PASS");
        return 0;
    }
}
