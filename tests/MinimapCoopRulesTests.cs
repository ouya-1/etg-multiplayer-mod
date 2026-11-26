using System;
using EtgMultiplayer;

public static class MinimapCoopRulesTests
{
    private static int checks;

    private static void Check(string name, bool condition)
    {
        checks++;
        if (!condition)
        {
            Console.WriteLine("FAIL " + name);
            Environment.Exit(1);
        }
        Console.WriteLine("PASS " + name);
    }

    public static void Main()
    {
        // 1. Camera base position NaN / downed ghost fallback
        Check("camera_fallback_triggers_on_downed_in_session",
            MinimapCoopRules.ShouldFallbackMinimapCameraBasePosition(true, true, false));
        Check("camera_fallback_triggers_on_nan_even_when_alive",
            MinimapCoopRules.ShouldFallbackMinimapCameraBasePosition(false, false, true));
        Check("camera_fallback_skips_alive_valid_center",
            !MinimapCoopRules.ShouldFallbackMinimapCameraBasePosition(true, false, false));

        // 2. Preserve local current-room highlight & paint party-explored obscured rooms
        Check("reveal_keeps_current_room_highlight_when_local_inside",
            MinimapCoopRules.ResolveRevealIsCurrentRoom(true, false, true));
        Check("reveal_allows_dim_when_remote_only",
            !MinimapCoopRules.ResolveRevealIsCurrentRoom(true, false, false));
        Check("reveal_respects_requested_current_flag_offline",
            MinimapCoopRules.ResolveRevealIsCurrentRoom(false, true, false));
        Check("paint_party_explored_obscured_non_secret_room",
            MinimapCoopRules.ShouldPaintPartyExploredObscuredRoom(true, true, false, true, false));
        Check("paint_skips_local_current_or_already_visible_or_secret",
            !MinimapCoopRules.ShouldPaintPartyExploredObscuredRoom(true, true, true, true, false)
            && !MinimapCoopRules.ShouldPaintPartyExploredObscuredRoom(true, true, false, false, false)
            && !MinimapCoopRules.ShouldPaintPartyExploredObscuredRoom(true, true, false, true, true)
            && !MinimapCoopRules.ShouldPaintPartyExploredObscuredRoom(true, false, false, true, false));

        // 3. Teammate teleporter eligibility & client remote room seal/enemy blocking
        Check("teammate_teleporter_eligible_for_party_explored_or_revealed_room",
            MinimapCoopRules.IsRoomEligibleForTeammateTeleporter(true, false, false)
            && MinimapCoopRules.IsRoomEligibleForTeammateTeleporter(false, true, false)
            && MinimapCoopRules.IsRoomEligibleForTeammateTeleporter(false, false, true));
        Check("teammate_teleporter_skips_completely_unexplored_obscured_room",
            !MinimapCoopRules.IsRoomEligibleForTeammateTeleporter(false, false, false));
        Check("client_blocks_remote_teleporter_while_sealed_or_enemies_remain",
            MinimapCoopRules.ShouldBlockClientRemoteTeleporterByNetworkState(true, true, true, 0)
            && MinimapCoopRules.ShouldBlockClientRemoteTeleporterByNetworkState(true, true, false, 2));
        Check("client_allows_remote_teleporter_once_clear_and_unsealed",
            !MinimapCoopRules.ShouldBlockClientRemoteTeleporterByNetworkState(true, true, false, 0)
            && !MinimapCoopRules.ShouldBlockClientRemoteTeleporterByNetworkState(false, true, true, 2));

        // 4. Remote marker PreventMinimapUpdates hiding & floor mismatch grace
        Check("remote_marker_hidden_when_room_prevents_minimap_updates",
            !MinimapCoopRules.ShouldShowRemoteMinimapMarker(true, true)
            && !MinimapCoopRules.ShouldShowRemoteMinimapMarker(false, false)
            && MinimapCoopRules.ShouldShowRemoteMinimapMarker(true, false));
        Check("remote_marker_floor_grace_prevents_transient_flicker",
            MinimapCoopRules.ShouldTrackRemoteMinimapOnFloor(true, 10f, 0.4f)
            && MinimapCoopRules.ShouldTrackRemoteMinimapOnFloor(false, 0.2f, 0.4f)
            && !MinimapCoopRules.ShouldTrackRemoteMinimapOnFloor(false, 0.5f, 0.4f));

        // 5. Abandoned boss-intro minimap lock cleanup
        Check("abandoned_boss_intro_minimap_restores_on_teardown_or_loading",
            MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(true, false, true, false, false)
            && MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(true, true, false, false, false)
            && MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(true, true, true, true, false)
            && MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(true, true, true, false, true));
        Check("active_in_progress_boss_intro_minimap_stays_locked",
            !MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(true, true, true, false, false)
            && !MinimapCoopRules.ShouldReleaseAbandonedBossIntroMinimap(false, false, false, true, true));

        Console.WriteLine("MINIMAP-COOP-RULES checks=" + checks + " failures=0");
    }
}
