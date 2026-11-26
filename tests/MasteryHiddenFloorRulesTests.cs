using System;
using EtgMultiplayer;

public static class MasteryHiddenFloorRulesTests
{
    private static int failures;

    private static void Check(string name, bool condition)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
        }
        else
        {
            failures++;
            Console.WriteLine("FAIL " + name);
        }
    }

    public static int Main()
    {
        // 1. Per-slot boss damage detection
        Check("boss_damage_clean_host",
            !MasteryHiddenFloorRules.HasSlotTakenBossDamage(2d, 2d, 1d, 1d, 0, 0, false, true, false));
        Check("boss_damage_hp_delta",
            MasteryHiddenFloorRules.HasSlotTakenBossDamage(2.5d, 2d, 1d, 1d, 0, 0, false, false, false));
        Check("boss_damage_armor_delta",
            MasteryHiddenFloorRules.HasSlotTakenBossDamage(2d, 2d, 2d, 1d, 0, 0, false, false, false));
        Check("boss_damage_death_delta",
            MasteryHiddenFloorRules.HasSlotTakenBossDamage(2d, 2d, 1d, 1d, 1, 0, false, false, false));
        Check("boss_damage_down_now",
            MasteryHiddenFloorRules.HasSlotTakenBossDamage(2d, 2d, 1d, 1d, 0, 0, true, false, false));
        Check("boss_damage_host_room_flag",
            MasteryHiddenFloorRules.HasSlotTakenBossDamage(2d, 2d, 1d, 1d, 0, 0, false, true, true));
        Check("boss_damage_host_flag_does_not_stain_client",
            !MasteryHiddenFloorRules.HasSlotTakenBossDamage(2d, 2d, 1d, 1d, 0, 0, false, false, true));

        // 2. Flawless eligibility per slot
        Check("flawless_client_when_host_damaged",
            MasteryHiddenFloorRules.IsSlotFlawlessForMastery(true, false, false, 0, false, true, false));
        Check("flawless_false_for_damaged_host",
            !MasteryHiddenFloorRules.IsSlotFlawlessForMastery(true, false, false, 0, false, true, true));
        Check("flawless_false_when_non_participant",
            !MasteryHiddenFloorRules.IsSlotFlawlessForMastery(false, false, false, 0, false, false, false));
        Check("flawless_false_when_armor_lost",
            !MasteryHiddenFloorRules.IsSlotFlawlessForMastery(true, false, true, 0, false, false, false));
        Check("flawless_false_when_dead_delta",
            !MasteryHiddenFloorRules.IsSlotFlawlessForMastery(true, false, false, 1, false, false, false));
        Check("flawless_false_when_down_now",
            !MasteryHiddenFloorRules.IsSlotFlawlessForMastery(true, false, false, 0, true, false, false));

        // 3. Mastery stat broadcast suppression
        Check("suppress_broadcast_mastery_online",
            MasteryHiddenFloorRules.ShouldSuppressBroadcastMasteryStat(true));
        Check("allow_broadcast_mastery_offline",
            !MasteryHiddenFloorRules.ShouldSuppressBroadcastMasteryStat(false));

        // 4. Personal Master Round copy filtering
        Check("grant_non_mastery_even_when_damaged",
            MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(false, true, true, false));
        Check("grant_mastery_offline",
            MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(true, false, true, false));
        Check("grant_mastery_flawless_participant",
            MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(true, true, true, true));
        Check("deny_mastery_damaged_teammate",
            !MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(true, true, true, false));
        Check("deny_mastery_non_participant",
            !MasteryHiddenFloorRules.ShouldGrantPersonalMasteryCopy(true, true, false, true));

        // 5. Remote-only Master Round spawn when host took damage
        Check("spawn_remote_mastery_when_host_hurt_client_flawless",
            MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(true, false, true, false));
        Check("no_remote_mastery_when_host_flawless",
            !MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(true, true, true, false));
        Check("no_remote_mastery_when_all_hurt",
            !MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(true, false, false, false));
        Check("no_remote_mastery_if_already_given",
            !MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(true, false, true, true));
        Check("no_remote_mastery_offline",
            !MasteryHiddenFloorRules.ShouldSpawnRemoteOnlyMasteryTemplate(false, false, true, false));

        // 6. 2F Old Crest offering range check (door vs altar vs native interact)
        Check("crest_range_near_door",
            MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(15.5f, -1f, -1f));
        Check("crest_range_far_from_door_near_altar",
            MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(30f, 12f, -1f));
        Check("crest_range_native_interact_distance",
            MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(25f, 36f, 2.5f));
        Check("crest_range_all_too_far",
            !MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(20f, 30f, 4.5f));
        Check("crest_range_unavailable_negative",
            !MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(-1f, -1f, -1f));
        Check("crest_range_nan_rejected",
            !MasteryHiddenFloorRules.ShouldAcceptCrestOfferingRange(float.NaN, float.NaN, float.NaN));

        // 7. Host hidden-floor transition gate
        Check("hidden_gate_open",
            MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(true, true, false, false, false));
        Check("hidden_gate_blocks_client",
            !MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(false, true, false, false, false));
        Check("hidden_gate_blocks_cryo",
            !MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(true, true, true, false, false));
        Check("hidden_gate_blocks_loading",
            !MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(true, true, false, true, false));
        Check("hidden_gate_blocks_pending",
            !MasteryHiddenFloorRules.CanHostTriggerHiddenFloorTransition(true, true, false, false, true));

        // 8. Remote stairs / Oubliette / Rat / Abbey entry
        Check("stairs_entry_valid_open_in_range",
            MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(true, true, true, false, 1.5f, 2.56f));
        Check("stairs_entry_rejects_unopened",
            !MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(true, true, false, false, 1.5f, 2.56f));
        Check("stairs_entry_rejects_locked",
            !MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(true, false, true, false, 1.5f, 2.56f));
        Check("stairs_entry_rejects_out_of_range",
            !MasteryHiddenFloorRules.ShouldTriggerRemoteStairsEntry(true, true, true, false, 3.0f, 2.56f));

        // 9. Remote R&G Dept pit entry
        Check("pit_entry_valid",
            MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(true, true, true, true, false, 12.5f, 20.5f, 11f, 13f, 20f, 23f));
        Check("pit_entry_rejects_unexploded",
            !MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(true, false, true, true, false, 12.5f, 20.5f, 11f, 13f, 20f, 23f));
        Check("pit_entry_rejects_wrong_floor",
            !MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(true, true, false, true, false, 12.5f, 20.5f, 11f, 13f, 20f, 23f));
        Check("pit_entry_rejects_dead_player",
            !MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(true, true, true, false, false, 12.5f, 20.5f, 11f, 13f, 20f, 23f));
        Check("pit_entry_rejects_outside_x",
            !MasteryHiddenFloorRules.ShouldTriggerRemotePitEntry(true, true, true, true, false, 10.9f, 20.5f, 11f, 13f, 20f, 23f));

        // 10. Remote Bullet Hell entry
        Check("hell_entry_active_hole",
            MasteryHiddenFloorRules.ShouldTriggerRemoteHellEntry(true, true, true, 4.0f, 6.25f));
        Check("hell_entry_first_time_eligible",
            MasteryHiddenFloorRules.ShouldTriggerRemoteHellEntry(true, false, false, 4.0f, 6.25f));
        Check("hell_entry_rejects_inactive_after_first",
            !MasteryHiddenFloorRules.ShouldTriggerRemoteHellEntry(true, false, true, 4.0f, 6.25f));
        Check("hell_entry_rejects_out_of_range",
            !MasteryHiddenFloorRules.ShouldTriggerRemoteHellEntry(true, true, true, 7.0f, 6.25f));

        // 11. Host sleeping target wake & secret-wall blank wake
        Check("wake_sleeping_target_when_missing_on_host",
            MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(true, true, false));
        Check("wake_sleeping_target_skips_when_already_resolved",
            !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(true, true, true));
        Check("wake_sleeping_target_skips_client",
            !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(false, true, false));
        Check("wake_secret_walls_when_host_blank_breaks_walls",
            MasteryHiddenFloorRules.ShouldWakeSecretWallsForHostBlank(true, true, true));
        Check("wake_secret_walls_skips_when_not_breaking_walls",
            !MasteryHiddenFloorRules.ShouldWakeSecretWallsForHostBlank(true, true, false));

        // 12. Client Forge-clear achievements (starting gun / blessed / challenge)
        Check("client_starting_gun_awarded_when_clean",
            MasteryHiddenFloorRules.ShouldAwardClientStartingGunFlag(true, true, true, false, false));
        Check("client_starting_gun_denied_if_fired_other_gun",
            !MasteryHiddenFloorRules.ShouldAwardClientStartingGunFlag(true, true, true, true, false));
        Check("client_starting_gun_denied_if_already_credited",
            !MasteryHiddenFloorRules.ShouldAwardClientStartingGunFlag(true, true, true, false, true));
        Check("client_enchanted_gun_awarded",
            MasteryHiddenFloorRules.ShouldAwardClientEnchantedGunAchievement(true, true, true, true, false));
        Check("client_enchanted_gun_denied_for_host",
            !MasteryHiddenFloorRules.ShouldAwardClientEnchantedGunAchievement(false, true, true, true, false));
        Check("client_challenge_mode_awarded",
            MasteryHiddenFloorRules.ShouldAwardClientChallengeModeAchievement(true, true, true, true, false));
        Check("client_challenge_mode_denied_when_inactive",
            !MasteryHiddenFloorRules.ShouldAwardClientChallengeModeAchievement(true, true, true, false, false));

        // 13. Shared Rat Maze solution hash & cross-machine consistency
        Check("shared_rat_hash_enabled_when_online_with_session_id",
            MasteryHiddenFloorRules.ShouldUseSharedRatSolutionHash(true, true));
        Check("shared_rat_hash_disabled_when_offline",
            !MasteryHiddenFloorRules.ShouldUseSharedRatSolutionHash(false, true));
        Check("shared_rat_hash_disabled_when_empty_session_id",
            !MasteryHiddenFloorRules.ShouldUseSharedRatSolutionHash(true, false));
        byte[] sampleGuidA = new Guid("11223344-5566-7788-99aa-bbccddeeff00").ToByteArray();
        byte[] sampleGuidA2 = new Guid("11223344-5566-7788-99aa-bbccddeeff00").ToByteArray();
        byte[] sampleGuidB = new Guid("00ffeedd-ccbb-aa99-8877-665544332211").ToByteArray();
        int hashA1 = MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(sampleGuidA);
        int hashA2 = MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(sampleGuidA2);
        int hashB = MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(sampleGuidB);
        Check("shared_rat_hash_deterministic",
            hashA1 != 0 && hashA1 == hashA2);
        Check("shared_rat_hash_distinguishes_sessions",
            hashA1 != hashB);
        Check("shared_rat_hash_null_or_empty_is_zero",
            MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(null) == 0
            && MasteryHiddenFloorRules.ComputeSharedRatSolutionHash(new byte[0]) == 0);

        // 14. Teammate teleporter activation
        Check("teleporter_activates_for_living_teammate_in_clear_visible_room",
            MasteryHiddenFloorRules.ShouldActivateTeleporterForTeammate(true, false, true, false, false, true));
        Check("teleporter_skips_when_already_activated",
            !MasteryHiddenFloorRules.ShouldActivateTeleporterForTeammate(true, true, true, false, false, true));
        Check("teleporter_skips_when_no_teammate_in_room",
            !MasteryHiddenFloorRules.ShouldActivateTeleporterForTeammate(true, false, false, false, false, true));
        Check("teleporter_skips_when_room_sealed_or_enemies",
            !MasteryHiddenFloorRules.ShouldActivateTeleporterForTeammate(true, false, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldActivateTeleporterForTeammate(true, false, true, false, true, true));
        Check("teleporter_skips_when_room_obscured",
            !MasteryHiddenFloorRules.ShouldActivateTeleporterForTeammate(true, false, true, false, false, false));

        // 15. Demon Face water beam interception
        Check("demon_face_beam_intercepts_client_water_beam",
            MasteryHiddenFloorRules.ShouldInterceptClientDemonFaceWaterBeam(true, true, true));
        Check("demon_face_beam_allows_host_or_offline_or_non_water",
            !MasteryHiddenFloorRules.ShouldInterceptClientDemonFaceWaterBeam(false, true, true)
            && !MasteryHiddenFloorRules.ShouldInterceptClientDemonFaceWaterBeam(true, false, true)
            && !MasteryHiddenFloorRules.ShouldInterceptClientDemonFaceWaterBeam(true, true, false));

        // 16. Client Dragun companion / Super Space Turtle unlocks
        Check("client_companion_sunlight_spear_awarded",
            MasteryHiddenFloorRules.ShouldAwardClientCompanionSunlightSpearFlag(true, true, true, true, false));
        Check("client_companion_sunlight_spear_denied_without_companion_or_credited",
            !MasteryHiddenFloorRules.ShouldAwardClientCompanionSunlightSpearFlag(true, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldAwardClientCompanionSunlightSpearFlag(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldAwardClientCompanionSunlightSpearFlag(false, true, true, true, false));
        Check("client_dragun_turtle_awarded",
            MasteryHiddenFloorRules.ShouldAwardClientDragunWithTurtleFlag(true, true, true, true, false));
        Check("client_dragun_turtle_denied_when_missing_or_credited",
            !MasteryHiddenFloorRules.ShouldAwardClientDragunWithTurtleFlag(true, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldAwardClientDragunWithTurtleFlag(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldAwardClientDragunWithTurtleFlag(true, true, false, true, false));

        // 17. Spared Red-Caped Bullet Kin unlock progression
        Check("secret_bulletman_flag_range",
            MasteryHiddenFloorRules.IsSecretBulletManFlag(5001)
            && MasteryHiddenFloorRules.IsSecretBulletManFlag(5005)
            && !MasteryHiddenFloorRules.IsSecretBulletManFlag(5000)
            && !MasteryHiddenFloorRules.IsSecretBulletManFlag(5006));
        Check("secret_bulletman_selects_newly_unlocked_index",
            MasteryHiddenFloorRules.SelectNewlyUnlockedSecretBulletManFlagIndex(0, 1) == 1
            && MasteryHiddenFloorRules.SelectNewlyUnlockedSecretBulletManFlagIndex(4, 5) == 5
            && MasteryHiddenFloorRules.SelectNewlyUnlockedSecretBulletManFlagIndex(5, 5) == 0
            && MasteryHiddenFloorRules.SelectNewlyUnlockedSecretBulletManFlagIndex(2, 2) == 0);
        Check("secret_bulletman_host_publish_gate",
            MasteryHiddenFloorRules.ShouldPublishSparedSecretBulletMan(true, true, 3)
            && !MasteryHiddenFloorRules.ShouldPublishSparedSecretBulletMan(false, true, 3)
            && !MasteryHiddenFloorRules.ShouldPublishSparedSecretBulletMan(true, false, 3)
            && !MasteryHiddenFloorRules.ShouldPublishSparedSecretBulletMan(true, true, 0));

        // 18. Torch beam collision redirect & Haunted Mirror / Sleeping GunslingKing helpers
        Check("torch_beam_redirects_when_session_and_projectile_present",
            MasteryHiddenFloorRules.ShouldRedirectTorchBeamCollision(true, true)
            && !MasteryHiddenFloorRules.ShouldRedirectTorchBeamCollision(false, true)
            && !MasteryHiddenFloorRules.ShouldRedirectTorchBeamCollision(true, false));
        Check("mirror_remote_collision_suppressed_only_in_session",
            MasteryHiddenFloorRules.ShouldSuppressRemoteMirrorCollision(true, true)
            && !MasteryHiddenFloorRules.ShouldSuppressRemoteMirrorCollision(false, true)
            && !MasteryHiddenFloorRules.ShouldSuppressRemoteMirrorCollision(true, false));
        Check("mirror_start_skipped_when_chest_sprite_exists",
            MasteryHiddenFloorRules.ShouldSkipMirrorStart(true)
            && !MasteryHiddenFloorRules.ShouldSkipMirrorStart(false));
        Check("mirror_expected_chest_position_match",
            MasteryHiddenFloorRules.IsNearExpectedMirrorChestPosition(10f, 20f, 10f, 18f)
            && MasteryHiddenFloorRules.IsNearExpectedMirrorChestPosition(10f, 20f, 12f, 16.5f)
            && !MasteryHiddenFloorRules.IsNearExpectedMirrorChestPosition(10f, 20f, 15f, 18f));
        Check("sleeping_gunsling_retry_gate",
            MasteryHiddenFloorRules.ShouldRetrySleepingGunslingTarget(true, true, true)
            && !MasteryHiddenFloorRules.ShouldRetrySleepingGunslingTarget(false, true, true)
            && !MasteryHiddenFloorRules.ShouldRetrySleepingGunslingTarget(true, false, true)
            && !MasteryHiddenFloorRules.ShouldRetrySleepingGunslingTarget(true, true, false));

        // 19. Barrel-fireplace flag, Client 1F fireplace extinguish request, and sleeping Bello wake rules
        Check("barrel_fireplace_flag_publish_gate",
            MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(false, true, false, true)
            && !MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(true, true, false, false));
        Check("client_fireplace_extinguish_request_gate",
            MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(false, true, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(true, true, false, false));
        Check("fireplace_extinguish_trap_request_gate",
            MasteryHiddenFloorRules.IsFireplaceExtinguishTrapRequest(true, true, 0xFE, 0xFE)
            && !MasteryHiddenFloorRules.IsFireplaceExtinguishTrapRequest(false, true, 0xFE, 0xFE)
            && !MasteryHiddenFloorRules.IsFireplaceExtinguishTrapRequest(true, false, 0xFE, 0xFE)
            && !MasteryHiddenFloorRules.IsFireplaceExtinguishTrapRequest(true, true, 1, 0xFE));
        Check("bello_remote_firing_wake_gate",
            MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(true, true, true, 42, false)
            && !MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(false, true, true, 42, false)
            && !MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(true, false, true, 42, false)
            && !MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(true, true, false, 42, false)
            && !MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(true, true, true, 0, false)
            && !MasteryHiddenFloorRules.ShouldWakeBelloForRemoteFiring(true, true, true, 42, true));

        // 20. Chest fuse extinguish uplink, Mine-Cart kill credit, and Flipped Table pit-fall forwarding
        Check("client_chest_fuse_extinguish_gate",
            MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, true, false, false, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(false, true, false, false, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, false, false, false, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, true, true, false, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, true, false, true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, true, false, false, true, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, true, false, false, false, false, false)
            && !MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(true, true, false, false, false, true, true));
        Check("chest_fuse_extinguish_trap_request_gate",
            MasteryHiddenFloorRules.IsChestFuseExtinguishTrapRequest(true, true, 0xFD, 0xFD)
            && !MasteryHiddenFloorRules.IsChestFuseExtinguishTrapRequest(false, true, 0xFD, 0xFD)
            && !MasteryHiddenFloorRules.IsChestFuseExtinguishTrapRequest(true, false, 0xFD, 0xFD)
            && !MasteryHiddenFloorRules.IsChestFuseExtinguishTrapRequest(true, true, 0xFE, 0xFD));
        Check("client_mine_cart_kill_credit_gate",
            MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(true, true, true, true, true, true, 0)
            && MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(true, true, true, true, true, false, 99)
            && !MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(false, true, true, true, true, true, 99)
            && !MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(true, true, false, true, true, true, 99)
            && !MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(true, true, true, false, true, true, 99)
            && !MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(true, true, true, true, false, true, 99)
            && !MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(true, true, true, true, true, false, 0));
        Check("host_passenger_mine_cart_kill_credit_gate",
            MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(true, true, true, true, false, 99)
            && !MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(true, true, true, true, true, 99)
            && !MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(true, true, true, true, false, 0)
            && !MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(false, true, true, true, false, 99)
            && !MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(true, true, true, false, false, 99));
        Check("table_pit_fall_forward_gate",
            MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(false, true, true, false)
            && !MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(true, true, true, true));
        Check("client_gungeon_egg_hatch_request_gate",
            MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(true, true, false, false, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(false, true, false, false, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(true, false, false, false, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(true, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(true, true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(true, true, false, false, true));
        Check("client_gungeon_egg_trigger_classify",
            MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, true, false, false, true, false, 0xFC, 0xFB) == 0xFC
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, true, false, false, true, true, 0xFC, 0xFB) == 0xFC
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, true, false, false, false, true, 0xFC, 0xFB) == 0xFB
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, true, false, false, false, false, 0xFC, 0xFB) == 0
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, false, false, false, true, true, 0xFC, 0xFB) == 0
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, true, true, false, true, true, 0xFC, 0xFB) == 0
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(true, true, false, true, false, true, true, true, 0xFC, 0xFB) == 0
            && MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(false, true, false, true, false, false, true, true, 0xFC, 0xFB) == 0);
        Check("host_gungeon_egg_trap_classify",
            MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(true, true, 0xFC, 0xFC, 0xFB) == 1
            && MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(true, true, 0xFB, 0xFC, 0xFB) == 2
            && MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(true, true, 0xFD, 0xFC, 0xFB) == 0
            && MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(false, true, 0xFC, 0xFC, 0xFB) == 0
            && MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(true, false, 0xFB, 0xFC, 0xFB) == 0);
        Check("additional_shared_boss_achievement",
            MasteryHiddenFloorRules.IsAdditionalSharedBossAchievement(17, 17)
            && !MasteryHiddenFloorRules.IsAdditionalSharedBossAchievement(18, 17));
        Check("mimic_prefire_achievement_publish_gate",
            MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(false, true, true, true)
            && !MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(true, true, true, false));
        Check("pedestal_mimic_unlock_flag_publish_gate",
            MasteryHiddenFloorRules.ShouldPublishPedestalMimicUnlockFlag(true, true, true)
            && !MasteryHiddenFloorRules.ShouldPublishPedestalMimicUnlockFlag(false, true, true)
            && !MasteryHiddenFloorRules.ShouldPublishPedestalMimicUnlockFlag(true, false, true)
            && !MasteryHiddenFloorRules.ShouldPublishPedestalMimicUnlockFlag(true, true, false));
        Check("chest_state_trap_sync_gate",
            MasteryHiddenFloorRules.ShouldSyncChestStateTrap(true, false, false, true, true)
            && !MasteryHiddenFloorRules.ShouldSyncChestStateTrap(false, false, false, true, true)
            && !MasteryHiddenFloorRules.ShouldSyncChestStateTrap(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldSyncChestStateTrap(true, false, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSyncChestStateTrap(true, false, false, false, true)
            && !MasteryHiddenFloorRules.ShouldSyncChestStateTrap(true, false, false, true, false));
        Check("chest_state_trap_action_classify",
            MasteryHiddenFloorRules.ClassifyChestStateTrapAction(true, true, 0xFA, 0xFA, 0xF9, 0xF8) == 1
            && MasteryHiddenFloorRules.ClassifyChestStateTrapAction(true, true, 0xF9, 0xFA, 0xF9, 0xF8) == 2
            && MasteryHiddenFloorRules.ClassifyChestStateTrapAction(true, true, 0xF8, 0xFA, 0xF9, 0xF8) == 3
            && MasteryHiddenFloorRules.ClassifyChestStateTrapAction(true, true, 0xFB, 0xFA, 0xF9, 0xF8) == 0
            && MasteryHiddenFloorRules.ClassifyChestStateTrapAction(false, true, 0xFA, 0xFA, 0xF9, 0xF8) == 0
            && MasteryHiddenFloorRules.ClassifyChestStateTrapAction(true, false, 0xFA, 0xFA, 0xF9, 0xF8) == 0);
        Check("reject_remote_lock_broken_chest_open",
            MasteryHiddenFloorRules.ShouldRejectRemoteLockBrokenChestOpen(true, true, true)
            && !MasteryHiddenFloorRules.ShouldRejectRemoteLockBrokenChestOpen(false, true, true)
            && !MasteryHiddenFloorRules.ShouldRejectRemoteLockBrokenChestOpen(true, false, true)
            && !MasteryHiddenFloorRules.ShouldRejectRemoteLockBrokenChestOpen(true, true, false));
        Check("key_bullet_door_unlock_sync_gate",
            MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(true, false, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(false, false, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(true, true, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(true, false, false, true, true, false)
            && !MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(true, false, true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(true, false, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldSyncKeyBulletDoorUnlock(true, false, true, true, true, true));

        float wmMinX, wmMinY, wmMaxX, wmMaxY;
        Check("wall_mimic_wake_bounds_cardinals",
            MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(10f, 20f, 0, out wmMinX, out wmMinY, out wmMaxX, out wmMaxY)
            && wmMinX == 10f && wmMinY == 21f && wmMaxX == 12f && wmMaxY == 23f
            && MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(10f, 20f, 1, out wmMinX, out wmMinY, out wmMaxX, out wmMaxY)
            && wmMinX == 11f && wmMinY == 20f && wmMaxX == 12.5f && wmMaxY == 22f
            && MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(10f, 20f, 2, out wmMinX, out wmMinY, out wmMaxX, out wmMaxY)
            && wmMinX == 10f && wmMinY == 18.5f && wmMaxX == 12f && wmMaxY == 20f
            && MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(10f, 20f, 3, out wmMinX, out wmMinY, out wmMaxX, out wmMaxY)
            && wmMinX == 8.5f && wmMinY == 20f && wmMaxX == 10f && wmMaxY == 22f
            && !MasteryHiddenFloorRules.TryGetWallMimicWakeBounds(10f, 20f, 4, out wmMinX, out wmMinY, out wmMaxX, out wmMaxY));

        Check("wall_mimic_remote_wake_gate",
            MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, true, true, false, true, 9.5f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(false, true, true, false, true, 9.5f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, false, true, false, true, 9.5f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, true, false, false, true, 9.5f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, true, true, true, true, 9.5f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, true, true, false, false, 9.5f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, true, true, false, true, 8.4f, 21f, 8.5f, 20f, 10f, 22f)
            && !MasteryHiddenFloorRules.ShouldWakeWallMimicForRemotePeer(true, true, true, false, true, 9.5f, 22.1f, 8.5f, 20f, 10f, 22f));

        Check("shared_team_passive_allowlist",
            MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("MimicRingItem")
            && MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("MimicToothNecklaceItem")
            && MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("ChestBrokenImprovementItem")
            && MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("BattleStandardItem")
            && MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("CorpseExplodeActiveItem")
            && MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("RingOfResourcefulRatItem")
            && !MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("SevenLeafCloverItem")
            && !MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("AmazingChestAheadItem")
            && !MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("BankBagItem")
            && !MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("HeavyBootsItem")
            && !MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName("")
            && !MasteryHiddenFloorRules.IsSharedTeamPassiveFlagTypeName(null));

        Check("equip_text_contains_pickup_id",
            MasteryHiddenFloorRules.EquipTextContainsPickupId("16", 16)
            && MasteryHiddenFloorRules.EquipTextContainsPickupId("16,204,312", 16)
            && MasteryHiddenFloorRules.EquipTextContainsPickupId("12, 16 , 312", 16)
            && MasteryHiddenFloorRules.EquipTextContainsPickupId("12,204,16", 16)
            && !MasteryHiddenFloorRules.EquipTextContainsPickupId("167,216,160", 16)
            && !MasteryHiddenFloorRules.EquipTextContainsPickupId("16a,17", 16)
            && !MasteryHiddenFloorRules.EquipTextContainsPickupId("", 16)
            && !MasteryHiddenFloorRules.EquipTextContainsPickupId("16,17", 0));

        Check("override_team_passive_flag_gate",
            MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(true, false, false, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(false, false, false, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(true, false, true, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(true, false, false, false, true)
            && !MasteryHiddenFloorRules.ShouldOverrideTeamPassiveFlag(true, false, false, true, false));

        Check("reevaluate_chests_for_remote_mimic_passive_gate",
            MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(true, true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(false, true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(true, false, false, false, true)
            && !MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldReevaluateChestsForRemoteMimicPassive(true, true, false, false, false));

        Check("block_rat_theft_for_remote_peer_gate",
            MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 99.9f, false, false, 0, false)
            && !MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 100.0f, false, false, 0, false)
            && MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, true, false, 0, false)
            && !MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 0, false)
            && MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 1, false)
            && !MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 1, true)
            && !MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(false, true, true, 10f, true, true, 1, false)
            && !MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, false, true, 10f, true, true, 1, false)
            && !MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, false, 10f, true, true, 1, false));

        Check("keep_hostile_or_refusing_bello_in_room_gate",
            MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, true, 2, false, true)
            && MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, true, 6, false, true)
            && !MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(false, true, 2, false, true)
            && !MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, false, 2, false, true)
            && !MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, true, 0, false, true)
            && !MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, true, 4, false, true)
            && !MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, true, 2, true, true)
            && !MasteryHiddenFloorRules.ShouldKeepHostileOrRefusingBelloInRoom(true, true, 6, false, false));

        Check("prevent_pot_fairy_lonely_suicide_gate",
            MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(false, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(true, false, true, true, true)
            && !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldPreventPotFairyLonelySuicide(true, true, true, true, false));

        Check("allow_coop_demon_face_entry_gate",
            MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(true, false, 1f, 0.01f, false)
            && MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(true, false, 0f, 1f, true)
            && !MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(false, false, 2f, 0.01f, true)
            && !MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(true, true, 2f, 0.01f, true)
            && !MasteryHiddenFloorRules.ShouldAllowCoopDemonFaceEntry(true, false, 0f, 0.01f, false));

        Check("trigger_client_mimic_on_chest_broken_gate",
            MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(true, true, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(false, true, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(true, false, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(true, true, false, true, true, false)
            && !MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(true, true, true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(true, true, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldTriggerClientMimicOnChestBroken(true, true, true, true, true, true));

        Check("include_sleeping_door_in_snapshot_gate",
            MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(true, true, true, true, false, false)
            && MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(true, true, true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(false, true, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(true, false, true, true, false, false)
            && !MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(true, true, false, true, false, false)
            && !MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(true, true, true, false, false, false)
            && !MasteryHiddenFloorRules.ShouldIncludeSleepingDoorInSnapshot(true, true, true, true, true, true));

        Check("client_confirmed_hit_callbacks_gate",
            MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, true, true, 12f, true, true, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(false, true, true, 12f, true, true, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, false, true, 12f, true, true, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, true, false, 12f, true, true, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, true, true, 0f, true, true, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, true, true, 12f, false, true, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, true, true, 12f, true, false, false)
            && !MasteryHiddenFloorRules.ShouldDispatchClientConfirmedHitCallbacks(true, true, true, 12f, true, true, true));

        Check("client_any_enemy_damaged_guard",
            MasteryHiddenFloorRules.ShouldInvokeClientAnyEnemyDamagedCallback(true, true)
            && !MasteryHiddenFloorRules.ShouldInvokeClientAnyEnemyDamagedCallback(false, true)
            && !MasteryHiddenFloorRules.ShouldInvokeClientAnyEnemyDamagedCallback(true, false));

        float blessedThreshold;
        Check("client_blessed_run_disabled",
            MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(false, true, 5, 50f, 300f, out blessedThreshold) == 0
            && blessedThreshold == 200f);
        Check("client_blessed_fifth_kill_carries_damage",
            MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, true, 5, 100f, 10f, out blessedThreshold) == 1
            && blessedThreshold == 190f
            && MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, false, 5, blessedThreshold, 191f, out blessedThreshold) == 1
            && blessedThreshold == 200f);
        Check("client_blessed_fifth_kill_exact_threshold",
            MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, true, 5, 100f, 200f, out blessedThreshold) == 1
            && blessedThreshold == 0f);
        Check("client_blessed_fifth_kill_can_swap_twice",
            MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, true, 10, 100f, 201f, out blessedThreshold) == 2
            && blessedThreshold == 200f);
        Check("client_blessed_other_kill_resets_then_subtracts",
            MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, true, 4, 2f, 10f, out blessedThreshold) == 0
            && blessedThreshold == 190f);
        Check("client_blessed_nonfatal_threshold_and_minimum",
            MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, false, 1, 2f, 5f, out blessedThreshold) == 1
            && blessedThreshold == 200f
            && MasteryHiddenFloorRules.CountClientBlessedRunGunSwaps(true, false, 1, blessedThreshold, 1f, out blessedThreshold) == 0
            && blessedThreshold == 197f);

        Check("suppress_unsynced_item_time_slow_gate",
            MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(true)
            && !MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(false));

        Check("magazine_rack_sync_and_replay_gates",
            MasteryHiddenFloorRules.ShouldSyncMagazineRackUse(true, false, true)
            && !MasteryHiddenFloorRules.ShouldSyncMagazineRackUse(false, false, true)
            && !MasteryHiddenFloorRules.ShouldSyncMagazineRackUse(true, true, true)
            && !MasteryHiddenFloorRules.ShouldSyncMagazineRackUse(true, false, false)
            && MasteryHiddenFloorRules.IsMagazineRackTrapAction(true, true, 0xF7, 0xF7)
            && !MasteryHiddenFloorRules.IsMagazineRackTrapAction(false, true, 0xF7, 0xF7)
            && !MasteryHiddenFloorRules.IsMagazineRackTrapAction(true, true, 0xF6, 0xF7)
            && MasteryHiddenFloorRules.ShouldReplayMagazineRackTrap(true, true, 0xF7, 0xF7, false, false)
            && !MasteryHiddenFloorRules.ShouldReplayMagazineRackTrap(false, true, 0xF7, 0xF7, false, false)
            && !MasteryHiddenFloorRules.ShouldReplayMagazineRackTrap(true, true, 0xF7, 0xF7, true, false)
            && !MasteryHiddenFloorRules.ShouldReplayMagazineRackTrap(true, true, 0xF7, 0xF7, false, true));

        Check("client_bomb_app_and_iron_coin_gates",
            MasteryHiddenFloorRules.ShouldSendClientBombCompanionAppRequest(true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientBombCompanionAppRequest(false, true, true)
            && MasteryHiddenFloorRules.IsBombCompanionAppTrapRequest(true, true, 0xF6, 0xF6)
            && !MasteryHiddenFloorRules.IsBombCompanionAppTrapRequest(true, true, 0xF5, 0xF6)
            && MasteryHiddenFloorRules.ShouldSendClientIronCoinRequest(true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientIronCoinRequest(true, true, false)
            && MasteryHiddenFloorRules.IsIronCoinTrapRequest(true, true, 0xF5, 0xF5)
            && !MasteryHiddenFloorRules.IsIronCoinTrapRequest(false, true, 0xF5, 0xF5));

        Check("yellow_chamber_coop_gates",
            MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(true, true, true, 0.1f, 0.25f)
            && !MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(false, true, true, 0.1f, 0.25f)
            && !MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(true, false, true, 0.1f, 0.25f)
            && !MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(true, true, false, 0.1f, 0.25f)
            && !MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(true, true, true, 0.25f, 0.25f)
            && !MasteryHiddenFloorRules.ShouldSendClientYellowChamberRequest(true, true, true, 0f, 0f)
            && MasteryHiddenFloorRules.IsYellowChamberTrapRequest(true, true, 0xF4, 0xF4)
            && !MasteryHiddenFloorRules.IsYellowChamberTrapRequest(false, true, 0xF4, 0xF4)
            && !MasteryHiddenFloorRules.IsYellowChamberTrapRequest(true, true, 0xF3, 0xF4)
            && MasteryHiddenFloorRules.ShouldEatRemoteYellowChamberEnemy(true, true, 0)
            && MasteryHiddenFloorRules.ShouldEatRemoteYellowChamberEnemy(true, false, 3)
            && !MasteryHiddenFloorRules.ShouldEatRemoteYellowChamberEnemy(false, true, 0)
            && !MasteryHiddenFloorRules.ShouldEatRemoteYellowChamberEnemy(true, true, 1));

        Check("on_damaged_passive_and_aura_coop_gates",
            MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(true, true, true, 25f, 2f, 3f, false, true)
            && MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(true, true, true, 25f, 3f, 3f, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(true, true, true, 25f, 3f, 3f, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(false, true, true, 25f, 2f, 3f, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(true, true, false, 25f, 2f, 3f, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(true, true, true, 0f, 2f, 3f, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientOnDamagedRoomDamage(true, true, true, 25f, 2f, 3f, false, false)
            && MasteryHiddenFloorRules.ShouldRunClientAuraProxy(true, true, true, 5f, 5f, 0.016f)
            && !MasteryHiddenFloorRules.ShouldRunClientAuraProxy(false, true, true, 5f, 5f, 0.016f)
            && !MasteryHiddenFloorRules.ShouldRunClientAuraProxy(true, true, true, 0f, 5f, 0.016f)
            && MasteryHiddenFloorRules.ComputeAuraFrameDamage(10f, 0.5f, 2f, 4f, false) == 5f
            && System.Math.Abs(MasteryHiddenFloorRules.ComputeAuraFrameDamage(10f, 0.5f, 2f, 4f, true) - 2.5f) < 0.001f
            && MasteryHiddenFloorRules.ComputeAuraFrameDamage(10f, 0.5f, 4f, 4f, false) == 0f
            && MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(1.0f, 0.01f, 1.0f, 0.2f, 0.05f)
            && MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(0.1f, 0.2f, 1.0f, 0.2f, 0.05f)
            && !MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(0.1f, 0.1f, 1.0f, 0.2f, 0.05f)
            && !MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(0.01f, 0.5f, 1.0f, 0.2f, 0.05f));

        bool heatSynergy;
        Check("table_stun_heat_chaff_bottle_sense_gates",
            MasteryHiddenFloorRules.ShouldSendClientTableTechStunRequest(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientTableTechStunRequest(true, true, false, true)
            && MasteryHiddenFloorRules.IsTableTechStunTrapRequest(true, true, 0xF3, 0xF3)
            && !MasteryHiddenFloorRules.IsTableTechStunTrapRequest(true, true, 0xF2, 0xF3)
            && MasteryHiddenFloorRules.ShouldSendClientTableTechHeatRequest(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientTableTechHeatRequest(true, true, true, false, true)
            && MasteryHiddenFloorRules.IsTableTechHeatTrapRequest(true, true, 0xF2, 0xF2, 0xF1, out heatSynergy)
            && !heatSynergy
            && MasteryHiddenFloorRules.IsTableTechHeatTrapRequest(true, true, 0xF1, 0xF2, 0xF1, out heatSynergy)
            && heatSynergy
            && !MasteryHiddenFloorRules.IsTableTechHeatTrapRequest(true, true, 0xF0, 0xF2, 0xF1, out heatSynergy)
            && MasteryHiddenFloorRules.ShouldSendClientChaffGrenadeRequest(true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientChaffGrenadeRequest(false, true, true)
            && MasteryHiddenFloorRules.IsChaffGrenadeTrapRequest(true, true, 0xF0, 0xF0)
            && !MasteryHiddenFloorRules.IsChaffGrenadeTrapRequest(false, true, 0xF0, 0xF0)
            && MasteryHiddenFloorRules.ShouldAllowClientEmptyBottleSoulUse(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldAllowClientEmptyBottleSoulUse(true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldAllowClientEmptyBottleSoulUse(true, true, false, true)
            && MasteryHiddenFloorRules.ShouldSendClientEmptyBottleSoulDamage(true, true, true, 30f, true)
            && !MasteryHiddenFloorRules.ShouldSendClientEmptyBottleSoulDamage(true, true, true, 0f, true)
            && MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(true, true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(false, true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldUseSenseOfDirectionBossFallback(true, true, false, false, false));

        float nextFactor;
        float delta1 = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(0.9f, 1.0f, out nextFactor);
        float delta2 = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(0.9f, nextFactor, out nextFactor);
        float delta3 = MasteryHiddenFloorRules.ComputeRemoteMultiplierDelta(1.0f, nextFactor, out nextFactor);

        Check("r14_item_effect_coop_gates",
            MasteryHiddenFloorRules.ShouldSendClientBracketKeyRequest(true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientBracketKeyRequest(false, true, true)
            && MasteryHiddenFloorRules.IsBracketKeyTrapRequest(true, true, 0xEF, 0xEF)
            && MasteryHiddenFloorRules.ShouldClearReinforcementsForBracketKey(true, false)
            && !MasteryHiddenFloorRules.ShouldClearReinforcementsForBracketKey(true, true)
            && MasteryHiddenFloorRules.ShouldSendClientRadialCharmRequest(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientRadialCharmRequest(true, true, false, true)
            && MasteryHiddenFloorRules.IsRadialCharmTrapRequest(true, true, 0xEE, 0xEE)
            && MasteryHiddenFloorRules.ShouldSendClientShrinkEnemiesRequest(true, true, true)
            && MasteryHiddenFloorRules.IsShrinkEnemiesTrapRequest(true, true, 0xED, 0xED)
            && MasteryHiddenFloorRules.ShouldAllowClientSpawnObjectWithEnemiesUse(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldAllowClientSpawnObjectWithEnemiesUse(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldAllowClientSpawnObjectWithEnemiesUse(true, true, true, false, false)
            && MasteryHiddenFloorRules.ShouldAllowClientActiveSummonUse(true, true, true)
            && !MasteryHiddenFloorRules.ShouldAllowClientActiveSummonUse(true, true, false)
            && MasteryHiddenFloorRules.ShouldContinueClientActiveSummonLifespan(true, true, 5f, 60f)
            && !MasteryHiddenFloorRules.ShouldContinueClientActiveSummonLifespan(true, false, 5f, 60f)
            && !MasteryHiddenFloorRules.ShouldContinueClientActiveSummonLifespan(true, true, 60f, 60f)
            && MasteryHiddenFloorRules.ShouldOverrideClientCardboardBossSight(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldOverrideClientCardboardBossSight(true, true, true, true)
            && System.Math.Abs(delta1 - 0.9f) < 0.0001f
            && System.Math.Abs(delta2 - 1.0f) < 0.0001f
            && System.Math.Abs(delta3 - (1.0f / 0.9f)) < 0.0001f
            && System.Math.Abs(nextFactor - 1.0f) < 0.0001f
            && System.Math.Abs(MasteryHiddenFloorRules.ComputeStackedReductionFactor(0, 0.25f) - 1.0f) < 0.0001f
            && System.Math.Abs(MasteryHiddenFloorRules.ComputeStackedReductionFactor(2, 0.25f) - 0.5625f) < 0.0001f
            && MasteryHiddenFloorRules.ShouldSendClientCatThroneCharmRequest(true, true, true, true, true, 0.5f, 0.5f)
            && !MasteryHiddenFloorRules.ShouldSendClientCatThroneCharmRequest(true, true, true, false, true, 0.5f, 0.5f)
            && !MasteryHiddenFloorRules.ShouldSendClientCatThroneCharmRequest(true, true, true, true, true, 0.2f, 0.5f)
            && MasteryHiddenFloorRules.IsCatThroneCharmTrapRequest(true, true, 0xEC, 0xEC));

        bool passiveSynergyGoop;
        Check("r15_synergy_and_goop_item_coop_gates",
            MasteryHiddenFloorRules.ShouldSendClientAuraSynergyRequest(true, true, true, true, true, 12)
            && !MasteryHiddenFloorRules.ShouldSendClientAuraSynergyRequest(true, true, false, true, true, 12)
            && MasteryHiddenFloorRules.IsAuraSynergyTrapRequest(true, true, 0xEB, 0xEB, 12)
            && MasteryHiddenFloorRules.ShouldSendClientBarrageSynergyRequest(true, true, true, true, 15)
            && !MasteryHiddenFloorRules.ShouldSendClientBarrageSynergyRequest(true, true, true, false, 15)
            && MasteryHiddenFloorRules.IsBarrageSynergyTrapRequest(true, true, 0xEA, 0xEA, 15)
            && MasteryHiddenFloorRules.ShouldSendClientBlastBootsRequest(true, true, true, true, 0f, false, 200)
            && MasteryHiddenFloorRules.ShouldSendClientBlastBootsRequest(true, true, true, true, 1.5f, true, 200)
            && !MasteryHiddenFloorRules.ShouldSendClientBlastBootsRequest(true, true, true, true, 1.5f, false, 200)
            && MasteryHiddenFloorRules.IsBlastBootsTrapRequest(true, true, 0xE9, 0xE9)
            && MasteryHiddenFloorRules.ShouldSendClientSingleEnemyStatusRequest(true, true, true, true, 77)
            && !MasteryHiddenFloorRules.ShouldSendClientSingleEnemyStatusRequest(true, true, false, true, 77)
            && MasteryHiddenFloorRules.IsSingleEnemyStatusTrapRequest(true, true, 0xE8, 0xE8, 77)
            && MasteryHiddenFloorRules.ShouldSendClientThrownGoopRequest(true, true, true, 366)
            && !MasteryHiddenFloorRules.ShouldSendClientThrownGoopRequest(true, true, true, 0)
            && MasteryHiddenFloorRules.IsThrownGoopTrapRequest(true, true, 0xE6, 0xE6, 366)
            && MasteryHiddenFloorRules.ShouldSendClientPassiveGooperRequest(true, true, true, 310, true, 0f, 0.15f)
            && MasteryHiddenFloorRules.ShouldSendClientPassiveGooperRequest(true, true, true, 310, false, 0.15f, 0.15f)
            && !MasteryHiddenFloorRules.ShouldSendClientPassiveGooperRequest(true, true, true, 310, false, 0.05f, 0.15f)
            && MasteryHiddenFloorRules.IsPassiveGooperTrapRequest(true, true, 0xE5, 0xE5, 0xE4, 310, out passiveSynergyGoop)
            && !passiveSynergyGoop
            && MasteryHiddenFloorRules.IsPassiveGooperTrapRequest(true, true, 0xE4, 0xE5, 0xE4, 310, out passiveSynergyGoop)
            && passiveSynergyGoop
            && MasteryHiddenFloorRules.ShouldSendClientWingsRollGoopRequest(true, true, true, true, 400, 0.12f, 0.12f)
            && !MasteryHiddenFloorRules.ShouldSendClientWingsRollGoopRequest(true, true, true, true, 400, 0.05f, 0.12f)
            && MasteryHiddenFloorRules.IsWingsRollGoopTrapRequest(true, true, 0xE3, 0xE3, 400)
            && MasteryHiddenFloorRules.ShouldSendClientGoopIgniteRequest(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientGoopIgniteRequest(true, true, true, false)
            && MasteryHiddenFloorRules.IsGoopIgniteTrapRequest(true, true, 0xE2, 0xE2, 50)
            && System.Math.Abs(MasteryHiddenFloorRules.DecodeClampedGoopIgniteRadius(50) - 0.5f) < 0.001f
            && System.Math.Abs(MasteryHiddenFloorRules.DecodeClampedGoopIgniteRadius(10) - 0.25f) < 0.001f
            && System.Math.Abs(MasteryHiddenFloorRules.DecodeClampedGoopIgniteRadius(900) - 3.0f) < 0.001f);

        Check("r16_iconic_active_items_coop_gates",
            MasteryHiddenFloorRules.ShouldSendClientProximityMineSpawnRequest(true, true, true, true, 66)
            && !MasteryHiddenFloorRules.ShouldSendClientProximityMineSpawnRequest(true, true, false, true, 66)
            && MasteryHiddenFloorRules.IsProximityMineSpawnTrapRequest(true, true, 0xE1, 0xE1, 66)
            && MasteryHiddenFloorRules.ShouldSendClientRemoteMineDetonateRequest(true, true, true, true, 136)
            && !MasteryHiddenFloorRules.ShouldSendClientRemoteMineDetonateRequest(true, true, true, false, 136)
            && MasteryHiddenFloorRules.IsRemoteMineDetonateTrapRequest(true, true, 0xE0, 0xE0, 136)
            && MasteryHiddenFloorRules.ShouldSendClientDecoySpawnRequest(true, true, true, true, 71)
            && !MasteryHiddenFloorRules.ShouldSendClientDecoySpawnRequest(false, true, true, true, 71)
            && MasteryHiddenFloorRules.IsDecoySpawnTrapRequest(true, true, 0xDF, 0xDF, 71)
            && MasteryHiddenFloorRules.ShouldSendClientGrappleHitEnemyRequest(true, true, true, 42)
            && !MasteryHiddenFloorRules.ShouldSendClientGrappleHitEnemyRequest(true, true, true, 0)
            && MasteryHiddenFloorRules.IsGrappleHitEnemyTrapRequest(true, true, 0xDE, 0xDE, 42)
            && MasteryHiddenFloorRules.ShouldSendClientTargetedTransmogrifyRequest(true, true, true, true, true, true, 443)
            && !MasteryHiddenFloorRules.ShouldSendClientTargetedTransmogrifyRequest(true, true, true, false, true, true, 443)
            && MasteryHiddenFloorRules.IsTargetedTransmogrifyTrapRequest(true, true, 0xDD, 0xDD, 443)
            && MasteryHiddenFloorRules.ShouldSendClientPuzzleBoxRitualRequest(true, true, true, true, true, false, 0.01f, 0.05f, 448)
            && MasteryHiddenFloorRules.ShouldSendClientPuzzleBoxRitualRequest(true, true, true, true, false, true, 0.01f, 0.05f, 448)
            && !MasteryHiddenFloorRules.ShouldSendClientPuzzleBoxRitualRequest(true, true, true, true, false, false, 0.01f, 0.05f, 448)
            && !MasteryHiddenFloorRules.ShouldSendClientPuzzleBoxRitualRequest(true, true, true, true, true, false, 0.1f, 0.05f, 448)
            && MasteryHiddenFloorRules.IsPuzzleBoxRitualTrapRequest(true, true, 0xDC, 0xDC, 448));

        int packedSlow = MasteryHiddenFloorRules.PackRadialSlowParams(0.5f, 5.0f, 1.0f, 0.25f, 100f, true);
        int packedSlowEdge = MasteryHiddenFloorRules.PackRadialSlowParams(0f, 20f, 0f, 0f, 0f, false);
        float slowIn;
        float slowHold;
        float slowOut;
        float slowMod;
        float slowRadius;
        bool slowUpdates;
        bool unpackedOk = MasteryHiddenFloorRules.TryUnpackRadialSlowParams(
            packedSlow, out slowIn, out slowHold, out slowOut, out slowMod, out slowRadius, out slowUpdates);
        float badIn;
        float badHold;
        float badOut;
        float badMod;
        float badRadius;
        bool badUpdates;
        bool unpackedZeroBad = MasteryHiddenFloorRules.TryUnpackRadialSlowParams(
            0, out badIn, out badHold, out badOut, out badMod, out badRadius, out badUpdates);
        bool unpackedUpperBad = MasteryHiddenFloorRules.TryUnpackRadialSlowParams(
            1 << 29, out badIn, out badHold, out badOut, out badMod, out badRadius, out badUpdates);
        bool unpackedNoRadiusBad = MasteryHiddenFloorRules.TryUnpackRadialSlowParams(
            1, out badIn, out badHold, out badOut, out badMod, out badRadius, out badUpdates);

        Check("r17_slow_relodestone_fortune_ratpack_gundepletion_gates",
            packedSlow > 0
            && packedSlowEdge > 0
            && unpackedOk
            && System.Math.Abs(slowIn - 0.5f) < 0.05f
            && System.Math.Abs(slowHold - 5.0f) < 0.05f
            && System.Math.Abs(slowOut - 1.0f) < 0.05f
            && System.Math.Abs(slowMod - 0.25f) < 0.02f
            && System.Math.Abs(slowRadius - 100f) < 1f
            && slowUpdates
            && !unpackedZeroBad
            && !unpackedUpperBad
            && !unpackedNoRadiusBad
            && MasteryHiddenFloorRules.ShouldSendClientRadialSlowRequest(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientRadialSlowRequest(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldSendClientRadialSlowRequest(true, true, false, false, true)
            && !MasteryHiddenFloorRules.ShouldSendClientRadialSlowRequest(true, true, false, true, false)
            && MasteryHiddenFloorRules.IsRadialSlowInterfaceTrapRequest(true, true, 0xDB, 0xDB, packedSlow)
            && !MasteryHiddenFloorRules.IsRadialSlowInterfaceTrapRequest(true, true, 0xDB, 0xDB, 0)
            && MasteryHiddenFloorRules.ShouldSendClientRelodestoneStartRequest(true, true, true, false, 308)
            && !MasteryHiddenFloorRules.ShouldSendClientRelodestoneStartRequest(true, true, true, true, 308)
            && !MasteryHiddenFloorRules.ShouldSendClientRelodestoneStartRequest(true, true, false, false, 308)
            && MasteryHiddenFloorRules.ShouldSendClientRelodestoneStopRequest(true, true, true, true, 308)
            && !MasteryHiddenFloorRules.ShouldSendClientRelodestoneStopRequest(true, true, true, false, 308)
            && MasteryHiddenFloorRules.IsRelodestoneStartTrapRequest(true, true, 0xDA, 0xDA, 308)
            && MasteryHiddenFloorRules.IsRelodestoneStopTrapRequest(true, true, 0xD9, 0xD9, 308)
            && MasteryHiddenFloorRules.ShouldSendClientFortuneFavorRequest(true, true, true, 105)
            && !MasteryHiddenFloorRules.ShouldSendClientFortuneFavorRequest(false, true, true, 105)
            && MasteryHiddenFloorRules.IsFortuneFavorTrapRequest(true, true, 0xD8, 0xD8, 105)
            && MasteryHiddenFloorRules.ShouldSendClientRatPackEatBulletRequest(true, true, true, 777U)
            && !MasteryHiddenFloorRules.ShouldSendClientRatPackEatBulletRequest(true, true, false, 777U)
            && !MasteryHiddenFloorRules.ShouldSendClientRatPackEatBulletRequest(true, true, true, 0U)
            && !MasteryHiddenFloorRules.ShouldSendClientRatPackEatBulletRequest(true, true, true, 0x80000001U)
            && MasteryHiddenFloorRules.IsRatPackEatBulletTrapRequest(true, true, 0xD7, 0xD7, 777)
            && !MasteryHiddenFloorRules.IsRatPackEatBulletTrapRequest(true, true, 0xD7, 0xD7, 0)
            && MasteryHiddenFloorRules.ShouldHandleClientGunDepletionChest(true, true, true, false, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldHandleClientGunDepletionChest(false, true, true, false, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldHandleClientGunDepletionChest(true, true, true, true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldHandleClientGunDepletionChest(true, true, true, false, true, true, false, true)
            && MasteryHiddenFloorRules.ShouldBypassHostChestOpenForClientLocalChest(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldBypassHostChestOpenForClientLocalChest(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldBypassHostChestOpenForClientLocalChest(true, true, false, false));

        int packedBarrage = MasteryHiddenFloorRules.PackDirectionalBarrageParams(252, -45f, 3);
        int unpackedBarrageId;
        float unpackedBarrageDeg;
        int unpackedBarrageCols;
        bool barrageOk = MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(
            packedBarrage, out unpackedBarrageId, out unpackedBarrageDeg, out unpackedBarrageCols);
        int badBId;
        float badBDeg;
        int badBCols;
        bool barrageZeroBad = MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(
            0, out badBId, out badBDeg, out badBCols);
        bool barrageUpperBad = MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(
            1 << 24, out badBId, out badBDeg, out badBCols);

        Check("r18_owl_barrage_synergy_goop_orbital_ignite_gates",
            MasteryHiddenFloorRules.ShouldEmitOrbitalFollowerMicroBlank(true, false, true, true, 4f)
            && !MasteryHiddenFloorRules.ShouldEmitOrbitalFollowerMicroBlank(true, true, true, true, 4f)
            && !MasteryHiddenFloorRules.ShouldEmitOrbitalFollowerMicroBlank(true, false, false, true, 4f)
            && !MasteryHiddenFloorRules.ShouldEmitOrbitalFollowerMicroBlank(true, false, true, true, 0f)
            && packedBarrage > 0
            && MasteryHiddenFloorRules.PackDirectionalBarrageParams(0, 90f, 1) == 0
            && MasteryHiddenFloorRules.PackDirectionalBarrageParams(4096, 90f, 1) == 0
            && barrageOk
            && unpackedBarrageId == 252
            && System.Math.Abs(unpackedBarrageDeg - 315f) < 0.01f
            && unpackedBarrageCols == 3
            && !barrageZeroBad
            && !barrageUpperBad
            && MasteryHiddenFloorRules.ShouldSendClientDirectionalBarrageRequest(true, true, true, true, false, 252)
            && !MasteryHiddenFloorRules.ShouldSendClientDirectionalBarrageRequest(true, true, true, false, false, 252)
            && !MasteryHiddenFloorRules.ShouldSendClientDirectionalBarrageRequest(true, true, true, true, true, 252)
            && MasteryHiddenFloorRules.IsDirectionalBarrageTrapRequest(true, true, 0xD6, 0xD6, packedBarrage)
            && !MasteryHiddenFloorRules.IsDirectionalBarrageTrapRequest(true, true, 0xD6, 0xD6, 0)
            && MasteryHiddenFloorRules.ShouldSendClientSynergyRollGoopRequest(true, true, true, true, 120, 0.12f, 0.12f)
            && !MasteryHiddenFloorRules.ShouldSendClientSynergyRollGoopRequest(true, true, true, true, 120, 0.05f, 0.12f)
            && MasteryHiddenFloorRules.IsSynergyRollGoopTrapRequest(true, true, 0xD5, 0xD5, 120)
            && MasteryHiddenFloorRules.IsSynergyRollGoopTrapRequest(true, true, 0xD4, 0xD4, 120)
            && MasteryHiddenFloorRules.ShouldSendClientPlayerOrbitalExplosionRequest(true, true, true, true, true, 6f, 269)
            && !MasteryHiddenFloorRules.ShouldSendClientPlayerOrbitalExplosionRequest(true, true, true, true, true, 4f, 269)
            && !MasteryHiddenFloorRules.ShouldSendClientPlayerOrbitalExplosionRequest(true, true, true, false, true, 6f, 269)
            && MasteryHiddenFloorRules.IsPlayerOrbitalExplosionTrapRequest(true, true, 0xD3, 0xD3, 269)
            && MasteryHiddenFloorRules.ShouldSendClientNonBlueOrbitalBulletDamage(true, true, true, true, true, 0f, 10f, 300)
            && !MasteryHiddenFloorRules.ShouldSendClientNonBlueOrbitalBulletDamage(true, true, true, true, true, 0f, 10f, 270)
            && !MasteryHiddenFloorRules.ShouldSendClientNonBlueOrbitalBulletDamage(true, true, true, true, true, 0.5f, 10f, 300)
            && MasteryHiddenFloorRules.ShouldSendClientTempOrbitalEnemyDamage(true, true, true, true, 3f)
            && !MasteryHiddenFloorRules.ShouldSendClientTempOrbitalEnemyDamage(true, true, true, false, 3f)
            && MasteryHiddenFloorRules.ShouldSendClientTempOrbitalDestroyBulletRequest(true, true, true, true, 888U)
            && !MasteryHiddenFloorRules.ShouldSendClientTempOrbitalDestroyBulletRequest(true, true, true, true, 0x80000001U)
            && MasteryHiddenFloorRules.IsOrbitalDestroyBulletTrapRequest(true, true, 0xD2, 0xD2, 888)
            && MasteryHiddenFloorRules.EncodeCompanionIgniteRadius(15f) == 150
            && System.Math.Abs(MasteryHiddenFloorRules.DecodeClampedCompanionIgniteRadius(150) - 15f) < 0.01f
            && System.Math.Abs(MasteryHiddenFloorRules.DecodeClampedCompanionIgniteRadius(1) - 1f) < 0.01f
            && MasteryHiddenFloorRules.ShouldSendClientCompanionRadialIgniteRequest(true, true, false, true, true, 15f)
            && !MasteryHiddenFloorRules.ShouldSendClientCompanionRadialIgniteRequest(true, true, true, true, true, 15f)
            && MasteryHiddenFloorRules.IsCompanionRadialIgniteTrapRequest(true, true, 0xD1, 0xD1, 150)
            && !MasteryHiddenFloorRules.IsCompanionRadialIgniteTrapRequest(true, true, 0xD1, 0xD1, 5));

        bool reloadAuraSyn;
        Check("r19_microblanks_hungry_reloadaura_junkan_hammer_trail_gates",
            MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(true, false, true, true, 5f)
            && !MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(true, true, true, true, 5f)
            && !MasteryHiddenFloorRules.ShouldEmitLocalMicroBlank(true, false, false, true, 5f)
            && MasteryHiddenFloorRules.ShouldSendClientHungryEatBulletRequest(true, true, true, true, true, 901U)
            && !MasteryHiddenFloorRules.ShouldSendClientHungryEatBulletRequest(true, true, false, true, true, 901U)
            && !MasteryHiddenFloorRules.ShouldSendClientHungryEatBulletRequest(true, true, true, false, true, 901U)
            && !MasteryHiddenFloorRules.ShouldSendClientHungryEatBulletRequest(true, true, true, true, true, 0x80000001U)
            && MasteryHiddenFloorRules.IsHungryEatBulletTrapRequest(true, true, 0xD0, 0xD0, 901)
            && MasteryHiddenFloorRules.ShouldSendClientAuraOnReloadIgniteRequest(true, true, true, true, true, 333, 0.4f, 0.4f)
            && !MasteryHiddenFloorRules.ShouldSendClientAuraOnReloadIgniteRequest(true, true, true, true, true, 333, 0.1f, 0.4f)
            && MasteryHiddenFloorRules.IsAuraOnReloadIgniteTrapRequest(true, true, 0xCF, 0xCF, 0xCE, 333, out reloadAuraSyn)
            && !reloadAuraSyn
            && MasteryHiddenFloorRules.IsAuraOnReloadIgniteTrapRequest(true, true, 0xCE, 0xCF, 0xCE, 333, out reloadAuraSyn)
            && reloadAuraSyn
            && !MasteryHiddenFloorRules.IsAuraOnReloadIgniteTrapRequest(true, true, 0xCD, 0xCF, 0xCE, 333, out reloadAuraSyn)
            && MasteryHiddenFloorRules.ShouldForwardClientSackKnightAttack(true, true, true, true, 12f)
            && !MasteryHiddenFloorRules.ShouldForwardClientSackKnightAttack(true, true, true, false, 12f)
            && MasteryHiddenFloorRules.IsSackKnightPoisonTrapRequest(true, true, 0xCD, 0xCD, 77)
            && MasteryHiddenFloorRules.ShouldForwardClientHammerOfDawnDamage(true, true, true, false, 20f, 2.5f)
            && !MasteryHiddenFloorRules.ShouldForwardClientHammerOfDawnDamage(true, true, true, true, 20f, 2.5f)
            && MasteryHiddenFloorRules.ShouldSendClientHammerOfDawnGoopRequest(true, true, true, false, true, 1.5f, 0.15f, 0.15f)
            && !MasteryHiddenFloorRules.ShouldSendClientHammerOfDawnGoopRequest(true, true, true, false, true, 1.5f, 0.05f, 0.15f)
            && MasteryHiddenFloorRules.IsHammerOfDawnGoopTrapRequest(true, true, 0xCC, 0xCC, 15)
            && !MasteryHiddenFloorRules.IsHammerOfDawnGoopTrapRequest(true, true, 0xCC, 0xCC, 9)
            && MasteryHiddenFloorRules.ShouldForwardClientComplexTrailDamage(true, true, true, 1.0f, 1.0f)
            && !MasteryHiddenFloorRules.ShouldForwardClientComplexTrailDamage(true, true, true, 1.0f, 0.2f));

        int r20EnemyId;
        float r20Duration;
        int packedBoomerang = MasteryHiddenFloorRules.PackEnemyIdAndDurationTenths(1234, 5.0f);
        bool boomUnpacked = MasteryHiddenFloorRules.TryUnpackEnemyIdAndDurationTenths(
            packedBoomerang, out r20EnemyId, out r20Duration);
        float r20Radius;
        float r20HeatDur;
        int packedHeat = MasteryHiddenFloorRules.PackRadiusAndDurationTenths(4.5f, 3.2f);
        bool heatUnpacked = MasteryHiddenFloorRules.TryUnpackRadiusAndDurationTenths(
            packedHeat, out r20Radius, out r20HeatDur);
        int goopMode;
        float goopDeg;
        float goopLen;
        float goopRad;
        int packedGoop = MasteryHiddenFloorRules.PackGoopLineParams(
            MasteryHiddenFloorRules.GoopLineModeFreeze, -45f, 12.5f, 1.0f);
        bool goopUnpacked = MasteryHiddenFloorRules.TryUnpackGoopLineParams(
            packedGoop, out goopMode, out goopDeg, out goopLen, out goopRad);

        Check("r20_bloodthirst_trailzone_boomerang_heatring_goopline_gungine_gates",
            MasteryHiddenFloorRules.ShouldForwardClientBloodthirstAura(
                true, true, true, false, false, false, 0.016f, 6f, 10f)
            && !MasteryHiddenFloorRules.ShouldForwardClientBloodthirstAura(
                true, true, true, true, false, false, 0.016f, 6f, 10f)
            && !MasteryHiddenFloorRules.ShouldForwardClientBloodthirstAura(
                true, true, false, false, false, false, 0.016f, 6f, 10f)
            && MasteryHiddenFloorRules.ShouldCreditClientBloodthirstKill(true, true, 0.4f, 2.0f)
            && !MasteryHiddenFloorRules.ShouldCreditClientBloodthirstKill(true, false, 0.4f, 2.0f)
            && !MasteryHiddenFloorRules.ShouldCreditClientBloodthirstKill(true, true, 3.5f, 2.0f)
            && MasteryHiddenFloorRules.ShouldSyncClientTrailZone(true, true, 5f, false)
            && MasteryHiddenFloorRules.ShouldSyncClientTrailZone(true, true, 0f, true)
            && !MasteryHiddenFloorRules.ShouldSyncClientTrailZone(true, true, 0f, false)
            && MasteryHiddenFloorRules.IsTrailZoneFireTrapRequest(true, true, 0xCB, 0xCB, 42)
            && !MasteryHiddenFloorRules.IsTrailZoneFireTrapRequest(true, true, 0xCB, 0xCB, 0)
            && packedBoomerang > 0
            && boomUnpacked
            && r20EnemyId == 1234
            && System.Math.Abs(r20Duration - 5.0f) < 0.01f
            && MasteryHiddenFloorRules.PackEnemyIdAndDurationTenths(0, 5.0f) == 0
            && MasteryHiddenFloorRules.ShouldSendClientBoomerangStunRequest(true, true, true, 1234, 5.0f)
            && !MasteryHiddenFloorRules.ShouldSendClientBoomerangStunRequest(true, true, false, 1234, 5.0f)
            && MasteryHiddenFloorRules.IsBoomerangStunTrapRequest(true, true, 0xCA, 0xCA, packedBoomerang)
            && !MasteryHiddenFloorRules.IsBoomerangStunTrapRequest(true, true, 0xCA, 0xCA, 0)
            && packedHeat > 0
            && heatUnpacked
            && System.Math.Abs(r20Radius - 4.5f) < 0.01f
            && System.Math.Abs(r20HeatDur - 3.2f) < 0.01f
            && MasteryHiddenFloorRules.ShouldSendClientHeatRingRequest(true, true, true, 4.5f, 3.2f)
            && !MasteryHiddenFloorRules.ShouldSendClientHeatRingRequest(true, true, false, 4.5f, 3.2f)
            && MasteryHiddenFloorRules.IsHeatRingIgniteTrapRequest(true, true, 0xC9, 0xC9, packedHeat)
            && !MasteryHiddenFloorRules.IsHeatRingIgniteTrapRequest(true, true, 0xC9, 0xC9, 0)
            && packedGoop > 0
            && goopUnpacked
            && goopMode == MasteryHiddenFloorRules.GoopLineModeFreeze
            && System.Math.Abs(goopDeg - 315f) < 0.01f
            && System.Math.Abs(goopLen - 12.5f) < 0.01f
            && System.Math.Abs(goopRad - 1.0f) < 0.01f
            && MasteryHiddenFloorRules.ShouldSendClientGoopLineRequest(true, true, true, 2.5f, 2f, 0.15f, 0.15f)
            && !MasteryHiddenFloorRules.ShouldSendClientGoopLineRequest(true, true, true, 2.5f, 2f, 0.05f, 0.15f)
            && MasteryHiddenFloorRules.IsGoopLineInteractTrapRequest(true, true, 0xC8, 0xC8, packedGoop)
            && !MasteryHiddenFloorRules.IsGoopLineInteractTrapRequest(true, true, 0xC8, 0xC8, 0)
            && MasteryHiddenFloorRules.ShouldSendClientGoopReloadClearRequest(true, true, true, true, true, false, 1.2f, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGoopReloadClearRequest(true, true, true, false, true, false, 1.2f, false)
            && !MasteryHiddenFloorRules.ShouldSendClientGoopReloadClearRequest(true, true, true, true, false, false, 1.2f, false)
            && MasteryHiddenFloorRules.IsClearGoopCircleTrapRequest(true, true, 0xC7, 0xC7, 20)
            && !MasteryHiddenFloorRules.IsClearGoopCircleTrapRequest(true, true, 0xC7, 0xC7, 2));

        int r21EnemyId;
        int r21GunId;
        int packedGoopDoer = MasteryHiddenFloorRules.PackEnemyIdAndGunId(4567, 512);
        bool goopDoerUnpacked = MasteryHiddenFloorRules.TryUnpackEnemyIdAndGunId(
            packedGoopDoer, out r21EnemyId, out r21GunId);

        Check("r21_cheese_kthuliber_cucco_bonus_goopdoer_revolver_daruma_gates",
            MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(true, true, true, 10)
            && !MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(true, true, false, 10)
            && !MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(true, true, true, 0)
            && MasteryHiddenFloorRules.IsCheeseWheelEatEnemyTrapRequest(true, true, 0xC6, 0xC6, 10)
            && !MasteryHiddenFloorRules.IsCheeseWheelEatEnemyTrapRequest(true, true, 0xC6, 0xC6, 0)
            && MasteryHiddenFloorRules.ShouldForwardClientKthuliberSoulDamage(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldForwardClientKthuliberSoulDamage(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldForwardClientKthuliberSoulDamage(true, true, true, false)
            && MasteryHiddenFloorRules.ShouldForwardClientMicroCuccoDamage(true, true, true, 22, 0.4f, 4f)
            && !MasteryHiddenFloorRules.ShouldForwardClientMicroCuccoDamage(true, true, true, 22, 0.6f, 4f)
            && MasteryHiddenFloorRules.ShouldForwardClientBonusSpecificDamage(true, true, true, false, true, 22, 3f)
            && !MasteryHiddenFloorRules.ShouldForwardClientBonusSpecificDamage(true, true, true, true, true, 22, 3f)
            && !MasteryHiddenFloorRules.ShouldForwardClientBonusSpecificDamage(true, true, true, false, false, 22, 3f)
            && packedGoopDoer > 0
            && goopDoerUnpacked
            && r21EnemyId == 4567
            && r21GunId == 512
            && MasteryHiddenFloorRules.PackEnemyIdAndGunId(0, 512) == 0
            && MasteryHiddenFloorRules.ShouldSendClientAppliesGoopDoerRequest(true, true, true, true, true, 4567)
            && !MasteryHiddenFloorRules.ShouldSendClientAppliesGoopDoerRequest(true, true, true, true, false, 4567)
            && MasteryHiddenFloorRules.IsAppliesGoopDoerTrapRequest(true, true, 0xC5, 0xC5, packedGoopDoer)
            && !MasteryHiddenFloorRules.IsAppliesGoopDoerTrapRequest(true, true, 0xC5, 0xC5, 0)
            && MasteryHiddenFloorRules.ShouldSendClientBlackRevolverRedirectRequest(true, true, true, true, 777U, 1.0f)
            && !MasteryHiddenFloorRules.ShouldSendClientBlackRevolverRedirectRequest(true, true, true, false, 777U, 1.0f)
            && !MasteryHiddenFloorRules.ShouldSendClientBlackRevolverRedirectRequest(true, true, true, true, 0x80000001U, 1.0f)
            && MasteryHiddenFloorRules.IsBlackRevolverRedirectTrapRequest(true, true, 0xC4, 0xC4, 777, 1.0f)
            && !MasteryHiddenFloorRules.IsBlackRevolverRedirectTrapRequest(true, true, 0xC4, 0xC4, 777, 0f)
            && MasteryHiddenFloorRules.ShouldCheckClientOwnerlessKiPulse(true, true, true, false, 0, true, 0.75f)
            && !MasteryHiddenFloorRules.ShouldCheckClientOwnerlessKiPulse(true, true, true, true, 0, true, 0.75f)
            && !MasteryHiddenFloorRules.ShouldCheckClientOwnerlessKiPulse(true, true, true, false, 1, true, 0.75f));

        int r22SlowEnemyId;
        float r22SlowMult;
        float r22SlowDur;
        int r22PackedSlow = MasteryHiddenFloorRules.PackEnemySlowParams(789, 0.65f, 6.0f);
        bool r22SlowUnpacked = MasteryHiddenFloorRules.TryUnpackEnemySlowParams(
            r22PackedSlow, out r22SlowEnemyId, out r22SlowMult, out r22SlowDur);
        int katanaId;
        float katanaDeg;
        int packedKatana = MasteryHiddenFloorRules.PackPickupIdAndAngleDeg(571, -30f);
        bool katanaUnpacked = MasteryHiddenFloorRules.TryUnpackPickupIdAndAngleDeg(
            packedKatana, out katanaId, out katanaDeg);

        Check("r22_charm_slow_beamtransmog_dejam_katana_killsynergy_gates",
            MasteryHiddenFloorRules.ShouldSendClientCharmStatusRequest(true, true, false, 789, 0.5f, 0.5f)
            && !MasteryHiddenFloorRules.ShouldSendClientCharmStatusRequest(true, true, true, 789, 0.5f, 0.5f)
            && !MasteryHiddenFloorRules.ShouldSendClientCharmStatusRequest(true, true, false, 789, 0.1f, 0.5f)
            && MasteryHiddenFloorRules.IsClientCharmStatusTrapRequest(true, true, 0xC3, 0xC3, 789)
            && !MasteryHiddenFloorRules.IsClientCharmStatusTrapRequest(true, true, 0xC3, 0xC3, 0)
            && r22PackedSlow > 0
            && r22SlowUnpacked
            && r22SlowEnemyId == 789
            && System.Math.Abs(r22SlowMult - 0.65f) < 0.01f
            && System.Math.Abs(r22SlowDur - 6.0f) < 0.01f
            && MasteryHiddenFloorRules.PackEnemySlowParams(789, 1.0f, 6.0f) == 0
            && MasteryHiddenFloorRules.ShouldSendClientSlowStatusRequest(true, true, 789, 0.65f, 6.0f, 0.5f, 0.5f)
            && !MasteryHiddenFloorRules.ShouldSendClientSlowStatusRequest(true, true, 789, 1.2f, 6.0f, 0.5f, 0.5f)
            && MasteryHiddenFloorRules.IsClientSlowStatusTrapRequest(true, true, 0xC2, 0xC2, r22PackedSlow)
            && !MasteryHiddenFloorRules.IsClientSlowStatusTrapRequest(true, true, 0xC2, 0xC2, 0)
            && MasteryHiddenFloorRules.ShouldSendClientBeamTransmogRequest(true, true, 524, 789, false, false)
            && !MasteryHiddenFloorRules.ShouldSendClientBeamTransmogRequest(true, true, 524, 789, true, false)
            && !MasteryHiddenFloorRules.ShouldSendClientBeamTransmogRequest(true, true, 524, 789, false, true)
            && MasteryHiddenFloorRules.IsClientBeamTransmogTrapRequest(
                true, true, 0xC1, 0xC1, MasteryHiddenFloorRules.PackEnemyIdAndGunId(789, 524))
            && !MasteryHiddenFloorRules.IsClientBeamTransmogTrapRequest(
                true, true, 0xC1, 0xC1, MasteryHiddenFloorRules.PackEnemyIdAndGunId(789, 0))
            && MasteryHiddenFloorRules.ShouldSendClientDejamEnemyRequest(true, true, true, true, true, 789)
            && !MasteryHiddenFloorRules.ShouldSendClientDejamEnemyRequest(true, true, true, true, false, 789)
            && MasteryHiddenFloorRules.IsDejamEnemyTrapRequest(true, true, 0xC0, 0xC0, 789)
            && packedKatana > 0
            && katanaUnpacked
            && katanaId == 571
            && System.Math.Abs(katanaDeg - 330f) < 0.01f
            && MasteryHiddenFloorRules.ShouldSendClientKatanaChainRequest(true, true, true, 571)
            && !MasteryHiddenFloorRules.ShouldSendClientKatanaChainRequest(true, true, false, 571)
            && MasteryHiddenFloorRules.IsKatanaChainExplosionTrapRequest(true, true, 0xBF, 0xBF, packedKatana)
            && !MasteryHiddenFloorRules.IsKatanaChainExplosionTrapRequest(true, true, 0xBF, 0xBF, 0)
            && MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(true, true, true, false, false, true, 789, 38)
            && !MasteryHiddenFloorRules.ShouldRecordClientOnKilledSynergyHit(true, true, true, false, true, true, 789, 38)
            && MasteryHiddenFloorRules.ShouldTriggerClientOnKilledSynergy(true, 0.5f, 2.0f, true, 1.5f, 1.0f)
            && !MasteryHiddenFloorRules.ShouldTriggerClientOnKilledSynergy(true, 0.5f, 2.0f, true, 0.4f, 1.0f));

        Check("r23_projectile_sync_gates",
            MasteryHiddenFloorRules.ShouldScopeClientReloadBlankUpdate(true, true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientReloadBlankUpdate(true, true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientReloadBlankUpdate(true, true, false, true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientReloadBlankUpdate(true, true, true, true, false, false)
            && MasteryHiddenFloorRules.ShouldScopeClientBlinkBulletClear(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientBlinkBulletClear(true, true, false)
            && MasteryHiddenFloorRules.ShouldScopeClientExplosionBulletDeletion(true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientExplosionBulletDeletion(false, true)
            && MasteryHiddenFloorRules.ShouldScopeClientBeamBulletClear(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientBeamBulletClear(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientBeamBulletClear(true, true, true, false)
            && MasteryHiddenFloorRules.ShouldScopeClientInstantAllBulletClear(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientInstantAllBulletClear(true, true, false)
            && MasteryHiddenFloorRules.ShouldForwardClientBlockerBulletContact(true, true, true, true, false)
            && MasteryHiddenFloorRules.ShouldForwardClientBlockerBulletContact(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldForwardClientBlockerBulletContact(true, true, false, true, false)
            && !MasteryHiddenFloorRules.ShouldForwardClientBlockerBulletContact(true, true, true, false, false)
            && MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(true, true, true, true, false, 0)
            && MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(true, true, true, false, true, 0)
            && MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(true, true, true, false, false, 3)
            && !MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(true, true, false, true, true, 3)
            && !MasteryHiddenFloorRules.ShouldRestoreClientShootableEnemyProjectileCollision(true, true, true, false, false, 0)
            && MasteryHiddenFloorRules.ShouldForwardClientShootableProjectileHit(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldForwardClientShootableProjectileHit(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldForwardClientShootableProjectileHit(true, true, true, true, false)
            && MasteryHiddenFloorRules.IsClientShootableProjectileHitTrapRequest(true, true, 0xBE, 0xBE, 42, 1)
            && MasteryHiddenFloorRules.IsClientShootableProjectileHitTrapRequest(true, true, 0xBE, 0xBE, 42, 4)
            && !MasteryHiddenFloorRules.IsClientShootableProjectileHitTrapRequest(true, true, 0xBE, 0xBE, 0, 1)
            && !MasteryHiddenFloorRules.IsClientShootableProjectileHitTrapRequest(true, true, 0xBE, 0xBE, 42, 5));

        Check("r24_client_projectile_targeting_gates",
            MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(true, true, false)
            && !MasteryHiddenFloorRules.ShouldScopeClientProjectileRoomTargets(false, true, true)
            && MasteryHiddenFloorRules.ShouldScopeClientBeamRoomTargets(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientBeamRoomTargets(true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldScopeClientBeamRoomTargets(true, true, false, true)
            && MasteryHiddenFloorRules.ShouldCaptureClientSharkExplosion(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldCaptureClientSharkExplosion(true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldCaptureClientSharkExplosion(true, true, false, true)
            && MasteryHiddenFloorRules.ShouldOverrideClientProjectileImpactSeek(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideClientProjectileImpactSeek(true, true, false, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideClientProjectileImpactSeek(true, true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldOverrideClientProjectileImpactSeek(true, true, true, true, false));

        Check("r25_orbital_hover_ambient_targeting_gates",
            MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldOverrideClientOrbitalAcquireTarget(false, true, true, true)
            && MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(true, true, false)
            && !MasteryHiddenFloorRules.ShouldScopeClientNearestEnemyLookup(false, true, true)
            && MasteryHiddenFloorRules.ShouldScopeClientAmbientSynergyTargets(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientAmbientSynergyTargets(true, true, false)
            && !MasteryHiddenFloorRules.ShouldScopeClientAmbientSynergyTargets(false, true, true));

        bool r26AttrOk = MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(true, true, true)
            && !MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(false, true, true)
            && !MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(true, false, true)
            && !MasteryHiddenFloorRules.ShouldAttributeCompanionProjectileToPrimaryPlayer(true, true, false);
        bool r26RoomOk = MasteryHiddenFloorRules.ShouldScopeClientCompanionRoomTargets(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientCompanionRoomTargets(false, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientCompanionRoomTargets(true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientCompanionRoomTargets(true, true, false);
        bool r26BallCapOk = MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallCapture(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallCapture(false, true, true, true)
            && !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallCapture(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallCapture(true, true, true, false)
            && MasteryHiddenFloorRules.IsMonsterBallCaptureTrapRequest(true, true, 0xBD, 0xBD, 123)
            && !MasteryHiddenFloorRules.IsMonsterBallCaptureTrapRequest(false, true, 0xBD, 0xBD, 123)
            && !MasteryHiddenFloorRules.IsMonsterBallCaptureTrapRequest(true, true, 0xBC, 0xBD, 123)
            && !MasteryHiddenFloorRules.IsMonsterBallCaptureTrapRequest(true, true, 0xBD, 0xBD, 0);
        bool r26BallRelOk = MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallRelease(true, true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallRelease(true, true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallRelease(true, true, false, true, true)
            && MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(true, true, 0xBC, 0xBC, 0, 12.5f, -4.0f)
            && MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(true, true, 0xBC, 0xBC, 55, 0f, 0f)
            && !MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(true, true, 0xBC, 0xBC, -1, 1f, 2f)
            && !MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(true, true, 0xBC, 0xBC, 5, float.NaN, 2f)
            && !MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(true, true, 0xBD, 0xBC, 5, 1f, 2f);
        Check("r26_companion_attribution_scoping_and_monsterball_gates",
            r26AttrOk && r26RoomOk && r26BallCapOk && r26BallRelOk);

        bool r27CtxOk = MasteryHiddenFloorRules.ShouldInvokeClientDealtDamageContextCallback(true, true)
            && !MasteryHiddenFloorRules.ShouldInvokeClientDealtDamageContextCallback(false, true)
            && !MasteryHiddenFloorRules.ShouldInvokeClientDealtDamageContextCallback(true, false);
        bool r27ReplicaCheckOk = MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(false, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(true, true, false);
        bool r27SpawnCheckOk = MasteryHiddenFloorRules.ShouldScopeClientSpawnObjectEnemyCheck(true, true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientSpawnObjectEnemyCheck(true, true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientSpawnObjectEnemyCheck(true, true, true, false)
            && !MasteryHiddenFloorRules.ShouldScopeClientSpawnObjectEnemyCheck(false, true, true, true);
        Check("r27_dealt_damage_context_and_replica_enemy_check_gates",
            r27CtxOk && r27ReplicaCheckOk && r27SpawnCheckOk);

        bool r28ScopeOk = MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(true, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(false, true, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(true, false, true)
            && !MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(true, true, false);
        bool r28SendOk = MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                true, true, true, 456, false, 1.0f, 0.35f, 0.35f)
            && !MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                true, true, false, 456, false, 1.0f, 0.35f, 0.35f)
            && !MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                true, true, true, 0, false, 1.0f, 0.35f, 0.35f)
            && !MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                true, true, true, 456, true, 1.0f, 0.35f, 0.35f)
            && !MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                true, true, true, 456, false, 0f, 0.35f, 0.35f)
            && !MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                true, true, true, 456, false, 1.0f, 0.2f, 0.35f);
        Check("r28_direct_stun_forward_gates", r28ScopeOk && r28SendOk);

        Console.WriteLine(failures == 0 ? "SUMMARY PASS" : "SUMMARY FAIL failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
