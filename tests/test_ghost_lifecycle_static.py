from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
FILES = {
    name: (ROOT / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
    for name in ("Lifecycle", "Session", "Minimap", "GhostCorpses", "GhostShots", "GhostForm",
                 "RoomAdmission", "Targets", "Vitals", "Mod", "Floors", "Protocol", "HostContinuation", "PastScene")
}


def method(source, name):
    found = re.search(r"(?ms)^        (?:public|private) [^\n]*\b" + name + r"\([^{}]*?\)[^{}]*\{.*?^        \}", source)
    assert found, f"method missing: {name}"
    return found.group()


def floor_contract(files):
    floor = method(files["Lifecycle"], "PrepareCoopFloorLoad")
    for needle in ("ClearGhostShots();", "ClearGhostCorpses();", "ReleaseMinimapMarkers();",
                   "ClearGhostExploration();", "ghostExploredRooms.Clear();", "ClearRevivalTraversalTrace();",
                   "if (!IsClient)", "foreach (CoopLife life in coopLives.Values)", "life.phase != LifePhaseAlive",
                   "life.revivedDeaths = life.deaths;", "life.reviveFloor = floor;", "life.anchor = Vector2.zero;",
                   "life.anchorFloor = floor;", "life.ghostSpeed = 0f;", "life.progress = 0f;", "life.rescuer = -1;",
                   "life.episodeTicks = 0f;", "life.recoveryStart = 0f;", "life.committedPublished = false;",
                   "SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);", "if (localDowned) RestoreCoopPlayer(true);",
                   "localDownAnchor = Vector2.zero;", "localGhostSpeed = 0f;", "wipeHoldSeconds = 0f;",
                   "rescueChannels.Clear();", "localRescueTarget = -1;"):
        assert needle in floor, needle
    assert "CommitCoopRevival(" not in floor
    assert floor.index("ClearGhostShots();") < floor.index("SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad)")
    host = method(files["Floors"], "BeginHostFloor")
    assert host.index("PrepareCoopFloorLoad(floor.generation);") < host.index("hostFloorCounter = floor.generation;")
    continuation = method(files["HostContinuation"], "BeginHostContinuation")
    assert "phase = life.downed ? LifePhaseDowned : LifePhaseAlive" in continuation
    revived = method(files["Lifecycle"], "ApplyLocalCoopRevival")
    assert "if (life.reason != LifeReasonFloorLoad)" in revived
    assert revived.index("life.reason != LifeReasonFloorLoad") < revived.index("life.anchor - player.specRigidbody")
    assert "localLifePhase = life.reason == LifeReasonFloorLoad ? LifePhaseAlive : LifePhaseRecovering;" in revived
    assert "localRecoveryStart = life.reason == LifeReasonFloorLoad ? 0f : Time.unscaledTime;" in revived
    received = method(files["Lifecycle"], "HandleCoopLife")
    assert "packet[7] > 2 || packet[5] > 1 || chestFloor < myFloor || chestFloor > ushort.MaxValue" in received
    revision = re.search(r"public const byte Revision = (\d+);", files["Protocol"])
    compatibility = re.search(r"public const int CompatibilityRevision = (\d+);", files["Protocol"])
    assert revision, "wire revision missing"
    assert compatibility, "compatibility revision missing"
    assert int(compatibility.group(1)) >= int(revision.group(1)), "compatibility revision behind wire revision"


def disconnect_contract(files):
    removed = method(files["Session"], "RemoveRemotePlayer")
    for needle in ("remotePlayers.Remove(slot);", "ClearGhostShots(slot);", "ReleaseGhostCorpse(slot);",
                   "ReleaseMinimapMarker(slot);", "channel.Key == slot || channel.Value.target == slot",
                   "CancelRescueChannel(channel.Key, LifeReasonRescuerLost);",
                   "if (localRescueTarget == slot) localRescueTarget = -1;"):
        assert needle in removed, needle
    for forbidden in ("RestoreCoopPlayer", "coopLives.Remove", "participants.Remove", "playerVitals.Remove"):
        assert forbidden not in removed, forbidden
    dropped = method(files["Session"], "DropConnection")
    assert "RemoveRemotePlayer(old.assignedSlot);" in dropped
    assert dropped.index("ClearGhosts();") < dropped.index("mySlot = 0;")
    assert "ReleaseDepartedSeat(" not in dropped
    left = method(files["Session"], "HandlePeerLeaveRequest")
    assert 'ReleaseDepartedSeat(connection, "explicit-leave");' in left
    corpse = method(files["GhostCorpses"], "TickGhostCorpses")
    assert "localDowned && gm.PrimaryPlayer != null && (!IsClient || mySlot > 0)" in corpse
    markers = method(files["Minimap"], "TickMinimapMarkers")
    assert "if (localDowned && (!IsClient || mySlot > 0))" in markers
    shots = method(files["GhostShots"], "TickGhostShots")
    assert "player.AcceptingNonMotionInput && LocalVitalsReady()" in shots


def exit_contract(files):
    restored = method(files["Lifecycle"], "RestoreCoopPlayerNative")
    for needle in ("player.IsGhost = false;", "ghostFormPlayer = null;", "localDownAnchor = Vector2.zero;",
                   "localGhostSpeed = 0f;", "ClearGhostShots(IsClient ? mySlot : 0);", "ClearGhostExploration(player);",
                   "GhostChargedColorField.SetValue(player, ghostSavedChargedColor);",
                   "player.OnOverrideColorsChanged();"):
        assert needle in restored, needle
    reset = method(files["Lifecycle"], "ResetCoopSession")
    assert "GameManager.Instance.PrimaryPlayer.IsGhost" in reset
    assert "RestoreCoopPlayerNative(player, false, false, false, true, Color.white, null);" in reset
    assert "coopLives.Clear();" in reset and "localGhostSpeed = 0f;" in reset
    assert "receivedGhostShotSequence = 0;" in reset
    assert "FullHeal" not in restored + reset


def wipe_contract(files):
    down = method(files["Lifecycle"], "IsCoopDown")
    assert "GameManager.Instance.PrimaryPlayer.IsGhost" in down
    assert "&& cookieRevivingPlayer == null && heroSacrificePlayer == null) return true;" in down
    assert "life.deaths > 0) return life.downed;" in down
    wiped = method(files["Lifecycle"], "CoopTeamWiped")
    for needle in ("CoopSlotConnected(slot)", "slot == fallingSlot", "if (!IsCoopDown(slot)) return false;",
                   "return connected > 0;"):
        assert needle in wiped, needle
    state = method(files["Lifecycle"], "TickTeamWipeRelease")
    assert "IsClient && (mySlot == 0 || ClientRecoveryBlocked)" in state
    requested = method(files["Lifecycle"], "RequestNativeGameOver")
    assert "if (!StartNativeGameOverSettlement(player, false)) return;" in requested
    assert requested.index("StartNativeGameOverSettlement(player, false)") < requested.index("OpenRegisteredNativeGameOver(gm);")
    assert "ClearGhosts();" not in requested and "SuppressTeamWipePresentation();" not in requested
    started = method(files["Lifecycle"], "StartNativeGameOverSettlement")
    assert "if (gameOverRequested) return false;" in started
    assert "nativeDeathPageOwnsSettlement = true;" in started
    assert "settlementVisible = false;" in started
    assert "FreezeLocalRunControls" not in started and "PauseRaw" not in started
    prefix = method(files["Lifecycle"], "CoopGameOverPrefix")
    assert "if (plugin.gameOverRequested && plugin.nativeGameOverEntryPending) return true;" in prefix
    assert "StartNativeGameOverSettlement(" not in prefix
    assert "return false;" in prefix
    opener = method(files["Lifecycle"], "OpenRegisteredNativeGameOver")
    assert opener.index("nativeGameOverEntryPending = true;") < opener.index("gm.DoGameOver();") \
        < opener.index("nativeGameOverEntryPending = false;")
    reset = method(files["Lifecycle"], "ResetCoopSession")
    assert "gameOverRequested = false;" in reset and "nativeGameOverEntryPending = false;" in reset
    outcome = method(files["PastScene"], "PastSceneOutcomePrefix")
    assert "if (plugin.IsClient) return plugin.pastSceneApplyingControl;" in outcome
    open_client = method(files["Lifecycle"], "OpenClientPastVictoryPage")
    assert "pastSceneApplyingControl = true;" in open_client
    assert "pastSceneApplyingControl = false;" in open_client
    assert open_client.index("pastSceneApplyingControl = true;") < open_client.index("OpenAmmonomicon(true, true)") \
        < open_client.index("pastSceneApplyingControl = false;")
    assert "RequestVictorySettlement(nativeVictoryPage: true);" in open_client
    consumer = method(files["PastScene"], "ApplyPastSceneFrame")
    loading = consumer.index("if (GameManager.Instance.IsLoadingLevel)")
    assert loading < consumer.index("pastSceneApplyingControl = false;", loading) \
        < consumer.index("return;", loading)
    death = method(files["Lifecycle"], "CoopPlayerDeathPrefix")
    assert "if (plugin.StartNativeGameOverSettlement(__instance, true))" in death
    assert death.index("StartNativeGameOverSettlement(__instance, true)") < death.index("OpenRegisteredNativeGameOver(deathManager);")
    assert '.GetMethod("CoopVictoryPagePrefix")) { priority = Priority.First }' in files["Lifecycle"]
    assert "if (frame.Values[0] == 0f) OpenClientPastVictoryPage();" in consumer
    ghost_tick = method(files["Mod"], "TickGhosts")
    assert "if (!localInGame || gameOverRequested || settlementPending || settlementFinalized)" in ghost_tick


def eligibility_contract(files):
    assert "health.IsDead || player.IsGhost || localDowned ? 1 : 0" in files["Vitals"]
    assert "!player.IsGhost" in method(files["RoomAdmission"], "IsLivingLocalRoomOccupant")
    remote = method(files["Targets"], "IsRemoteTargetEligible")
    assert "(vitals.flags & 1) == 0" in remote
    assert "vitals.health > 0f || vitals.armor > 0f" in remote
    entry = method(files["Lifecycle"], "ApplyCoopDowningNative")
    assert "player.healthHaver.PreventAllDamage = true;" in entry
    assert "CollisionLayer.EnemyHitBox, CollisionLayer.EnemyCollider" in entry
    assert "player.IsGhost = true;" in entry


CHECKS = (floor_contract, disconnect_contract, exit_contract, wipe_contract, eligibility_contract)
MUTATIONS = (
    (floor_contract, "Lifecycle", "SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);", "SetLifePhase(life, LifePhaseAlive, LifeReasonRecovered);"),
    (floor_contract, "Lifecycle", "life.revivedDeaths = life.deaths;", "life.revivedDeaths = 0;"),
    (floor_contract, "Lifecycle", "life.anchor = Vector2.zero;\n                        life.anchorFloor = floor;", "life.anchor = Vector2.zero;\n                        life.anchorFloor = hostFloorCounter;"),
    (floor_contract, "Lifecycle", "life.ghostSpeed = 0f;", ""),
    (floor_contract, "Lifecycle", "if (life.reason != LifeReasonFloorLoad)", "if (true)"),
    (floor_contract, "Lifecycle", "chestFloor < myFloor || chestFloor > ushort.MaxValue", "chestFloor < 0 || chestFloor > ushort.MaxValue"),
    (floor_contract, "HostContinuation", "phase = life.downed ? LifePhaseDowned : LifePhaseAlive", "phase = LifePhaseAlive"),
    (disconnect_contract, "Session", "ClearGhostShots(slot);", ""),
    (disconnect_contract, "Session", "ReleaseGhostCorpse(slot);", ""),
    (disconnect_contract, "Session", "channel.Key == slot || channel.Value.target == slot", "channel.Key == slot"),
    (disconnect_contract, "Minimap", "localDowned && (!IsClient || mySlot > 0)", "localDowned"),
    (disconnect_contract, "GhostShots", "player.AcceptingNonMotionInput && LocalVitalsReady()", "player.AcceptingNonMotionInput"),
    (exit_contract, "Lifecycle", "localGhostSpeed = 0f;", ""),
    (wipe_contract, "Lifecycle", "GameManager.Instance.PrimaryPlayer.IsGhost)", "false)"),
    (wipe_contract, "Mod", "!localInGame || gameOverRequested || settlementPending || settlementFinalized", "!localInGame"),
    (wipe_contract, "Lifecycle", "            return false;\n        }\n\n        public static bool CoopQuickRestartPrefix()",
        "            return true;\n        }\n\n        public static bool CoopQuickRestartPrefix()"),
    (wipe_contract, "Lifecycle", "if (plugin.gameOverRequested && plugin.nativeGameOverEntryPending) return true;", ""),
    (wipe_contract, "Lifecycle", "if (plugin.StartNativeGameOverSettlement(__instance, true))",
        "plugin.StartNativeGameOverSettlement(__instance, true);\n                if (true)"),
    (wipe_contract, "Lifecycle", '.GetMethod("CoopVictoryPagePrefix")) { priority = Priority.First }',
        '.GetMethod("CoopVictoryPagePrefix"))'),
    (wipe_contract, "PastScene", "if (plugin.IsClient) return plugin.pastSceneApplyingControl;\n            plugin.PublishPastScene",
        "if (false) return plugin.pastSceneApplyingControl;\n            plugin.PublishPastScene"),
    (wipe_contract, "PastScene", "if (frame.Values[0] == 0f) OpenClientPastVictoryPage();",
        "if (frame.Values[0] == 0f) RequestVictorySettlement(nativeVictoryPage: true);"),
    (wipe_contract, "PastScene", "pastSceneApplyingControl = false;\n                    return;", "return;"),
    (eligibility_contract, "RoomAdmission", "!player.IsGhost", "true"),
    (eligibility_contract, "Targets", "(vitals.flags & 1) == 0", "true"),
)


if __name__ == "__main__":
    for check in CHECKS:
        check(FILES)
    for check, name, before, after in MUTATIONS:
        assert before in FILES[name], f"mutation target absent: {before}"
        changed = dict(FILES)
        changed[name] = changed[name].replace(before, after, 1)
        try:
            check(changed)
        except AssertionError:
            continue
        if name == "PastScene":
            mutated_outcome = method(changed[name], "PastSceneOutcomePrefix")
            if after not in mutated_outcome:
                raise AssertionError(f"negative control landed outside the checked method: {before}")
        raise AssertionError(f"negative control not rejected: {before}")
    print(f"PASS ghost-lifecycle source contracts={len(CHECKS)}; actual-source negative controls={len(MUTATIONS)}; runtime unverified")
