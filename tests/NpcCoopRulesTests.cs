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

        // 5. Winchester camera manipulator leak cleanup on destroy
        Require(NpcCoopRules.ShouldReleaseWinchesterCameraOnDestroy(true, true),
            "Active session with triggered Winchester camera zone must release overrides on destroy");
        Require(!NpcCoopRules.ShouldReleaseWinchesterCameraOnDestroy(true, false),
            "Untriggered camera zone must not overwrite minimap or camera overrides");
        Require(!NpcCoopRules.ShouldReleaseWinchesterCameraOnDestroy(false, true),
            "Offline solo leaves native OnDestroy unchanged");
        Console.WriteLine("PASS winchester-camera-destroy-rules");

        // 6. Client Sherpa Boss Rush MetaCurrency payment & activation block
        Require(NpcCoopRules.ShouldBlockClientBossRushPayment(true, true, true, true),
            "Client paying MetaCurrency to Sherpa Boss Rush state must be blocked");
        Require(!NpcCoopRules.ShouldBlockClientBossRushPayment(false, true, true, true),
            "Host paying MetaCurrency for Boss Rush must remain allowed");
        Require(!NpcCoopRules.ShouldBlockClientBossRushPayment(true, true, true, false),
            "Client paying MetaCurrency for Chamber 2-5 shortcut unlock (not ActivateBossRushElevator) stays allowed");
        Require(!NpcCoopRules.ShouldBlockClientBossRushPayment(true, false, true, true),
            "Dungeon MetaCurrency actions outside Foyer stay unaffected");
        Require(!NpcCoopRules.ShouldBlockClientBossRushPayment(true, true, false, true),
            "Non-MetaCurrency TakeConsumable actions stay unaffected");
        Require(NpcCoopRules.ShouldBlockClientActivateBossRush(true, true),
            "Client ActivateBossRushElevator in Foyer must be blocked");
        Require(!NpcCoopRules.ShouldBlockClientActivateBossRush(false, true),
            "Host ActivateBossRushElevator stays allowed");
        Require(!NpcCoopRules.ShouldBlockClientActivateBossRush(true, false),
            "ActivateBossRushElevator outside Foyer stays unaffected");
        Console.WriteLine("PASS sherpa-bossrush-client-rules");

        // 7. Doctor SmashTentController abort & cleanup rules
        Require(NpcCoopRules.ShouldAbortDoctorSmash(true, false, false, true, false),
            "Doctor smash must abort and unlock input if player can no longer use local NPC before bottle smash");
        Require(NpcCoopRules.ShouldAbortDoctorSmash(true, true, true, true, false),
            "Doctor smash must abort before BossAssembly warp takes player away");
        Require(NpcCoopRules.ShouldAbortDoctorSmash(true, true, false, false, false),
            "Doctor smash must abort if SmashTentController becomes inactive or destroyed even after smash");
        Require(!NpcCoopRules.ShouldAbortDoctorSmash(true, true, false, true, false),
            "Healthy local player with active tent continues normally");
        Require(!NpcCoopRules.ShouldAbortDoctorSmash(true, false, true, true, true),
            "Once HasSmashed fired and tent stays alive, let finishing clap clear naturally while alive");
        Require(!NpcCoopRules.ShouldAbortDoctorSmash(false, false, true, false, false),
            "Offline solo preserves native HandleSmash");
        Console.WriteLine("PASS doctor-smash-safety-rules");

        // 8. Local Interact gate & Shrine conversation abort rules
        Require(NpcCoopRules.ShouldAllowLocalNpcInteract(true, true),
            "Healthy local player may interact with Shrine/HeartDispenser/LedgeHelmet");
        Require(!NpcCoopRules.ShouldAllowLocalNpcInteract(true, false),
            "Downed/dead/ghost/settled/recovery-blocked player cannot interact with Shrine/HeartDispenser/LedgeHelmet");
        Require(NpcCoopRules.ShouldAllowLocalNpcInteract(false, false),
            "Offline solo keeps native Interact");

        Require(NpcCoopRules.ShouldAbortShrineConversation(true, false, false, true),
            "Shrine conversation must abort if player dies/downs/settles/disconnects mid-dialog");
        Require(NpcCoopRules.ShouldAbortShrineConversation(true, true, true, true),
            "Shrine conversation must abort on BossAssembly warp");
        Require(NpcCoopRules.ShouldAbortShrineConversation(true, true, false, false),
            "Shrine conversation must abort if shrine object is deactivated/destroyed");
        Require(!NpcCoopRules.ShouldAbortShrineConversation(true, true, false, true),
            "Healthy local player conversing with live shrine continues");
        Require(!NpcCoopRules.ShouldAbortShrineConversation(false, false, true, false),
            "Offline solo preserves native shrine conversation");

        Require(NpcCoopRules.ShouldCleanupBeforeLocalWarp(true, true, true, false),
            "WarpToPoint during BossAssembly must pre-clean local NPC/shrine/doctor locks");
        Require(NpcCoopRules.ShouldCleanupBeforeLocalWarp(true, true, false, true),
            "Cross-room WarpToPoint must pre-clean local NPC/shrine/doctor locks before room deactivation");
        Require(!NpcCoopRules.ShouldCleanupBeforeLocalWarp(true, true, false, false),
            "Same-room non-boarding WarpToPoint leaves active locks untouched");
        Require(!NpcCoopRules.ShouldCleanupBeforeLocalWarp(true, false, true, true),
            "Non-primary WarpToPoint does not clean primary locks");
        Require(!NpcCoopRules.ShouldCleanupBeforeLocalWarp(false, true, true, true),
            "Offline solo leaves native WarpToPoint unchanged");
        Console.WriteLine("PASS shrine-heart-ledge-safety-rules");

        Console.WriteLine("SUMMARY PASS");
        return 0;
    }
}
