from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
FILES = {
    name: (ROOT / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
    for name in ("GhostExploration", "GhostCorpses", "Minimap", "Rooms", "Lifecycle", "Vitals", "World", "Mod", "Protocol", "RecoveryCompletion", "Names")
}


def method(source, name):
    found = re.search(r"(?ms)^        (?:public|private) [^\n]*\b" + name + r"\([^{}]*?\)[^{}]*\{.*?^        \}", source)
    assert found, f"method missing: {name}"
    return found.group()


def union_contract(files):
    rooms = files["Rooms"]
    observed = method(rooms, "ObserveNetworkRooms")
    assert "IsLivingLocalRoomOccupant(gm.PrimaryPlayer)" in observed
    assert "ResolveFootprintRoom(SampleRoomFootprint(gm.PrimaryPlayer), visibleLocal)" in observed
    assert "if (!IsPermanentSecretRoom(room) && ghostExploredRooms.Add(room)) PublishNetworkRoom(room);" in observed
    assert "gunSoulVisitedRooms.Add(local)" in observed and "gunSoulVisitedRooms.Add(room)" in observed
    packet = method(rooms, "BuildRoomStatePacket")
    assert "ghostExploredRooms.Contains(room) ? 16 : 0" in packet
    assert "BossWallRoomFlag(room)" in packet
    accepted_flags = re.search(r"room\.flags & ~(\d+)", method(rooms, "HandleRoomState"))
    assert accepted_flags and int(accepted_flags[1]) & 16
    assert "(state.flags & 16) != 0 && !IsPermanentSecretRoom(room)" in method(rooms, "TickNetworkRooms")
    assert "ghostExploredRooms.Clear();" in method(rooms, "ClearNetworkRooms")
    assert "ghostExploredRooms.Clear();" in method(files["Lifecycle"], "PrepareCoopFloorLoad")
    assert "hasEverBeenVisited" not in files["GhostExploration"]


def movement_contract(files):
    ghost = files["GhostExploration"]
    secret = method(ghost, "IsPermanentSecretRoom")
    assert "WasEverSecretRoom" in secret and "RoomCategory.SECRET" in secret
    movement = method(ghost, "RestrictGhostMovement")
    for needle in ("PrimaryPixelCollider", "pixelOffset.x", "pixelOffset.y", "cellX <= maxX", "cellY <= maxY",
                   "connectedRoom1", "connectedRoom2", "occlusionParentDefintion", "exit.upstreamRoom", "exit.downstreamRoom"):
        assert needle in movement, needle
    assert "ref bool validLocation" in movement and "validLocation = false;" in movement
    assert "ghostMovementBlocked++" in movement and "ghostDepartureRoom = null" in movement
    assert "transform.position =" not in movement and "Warp" not in movement
    assert "MovementRestrictor += RestrictGhostMovement" in method(files["Lifecycle"], "ApplyCoopDowningNative")
    assert "MovementRestrictor -= RestrictGhostMovement" in method(ghost, "ClearGhostExploration")


def room_calls_contract(files):
    ghost = files["GhostExploration"]
    assert 'typeof(PlayerController), "HandleRoomProcessing"' in method(files["Lifecycle"], "InstallLifecycleHooks")
    assert '"GhostRoomProcessingTranspiler"' in method(files["Lifecycle"], "InstallLifecycleHooks")
    for name, native in (("GhostRoomEnter", "PlayerEnter"), ("GhostRoomExit", "PlayerExit"),
                         ("GhostRoomVisible", "OnBecameVisible"), ("GhostRoomInvisible", "OnBecameInvisible"),
                         ("GhostRoomCell", "PlayerInCell")):
        body = method(ghost, name)
        assert "if (!IsNetworkGhost(player))" in body and f"room.{native}(" in body
        assert "return; }" in body
    assert "RevealMinimapRoom" not in ghost and "DeflagPreviousRoom" not in ghost
    assert "ProcessRoomEvents" not in ghost and "NativeRoomEntered.Invoke" not in ghost
    transpiler = method(ghost, "GhostRoomProcessingTranspiler")
    assert "new CodeInstruction(instruction)" in transpiler and "copy.opcode = OpCodes.Call;" in transpiler
    assert "replacements.TryGetValue" in transpiler
    assert "visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT, false)" in ghost
    assert "Pixelator.Instance.ProcessOcclusionChange" in ghost
    assert "PhysicsEngine.Instance.ClearAllCachedTiles" in ghost


def anchor_contract(files):
    life = files["Lifecycle"]
    down = method(life, "ApplyLocalDowning")
    assert down.index("localDownAnchor = player.specRigidbody.GetUnitCenter") < down.index("ApplyCoopDowningNative")
    observed = method(life, "ObserveCoopVitals")
    assert "TryCoopPosition" not in observed
    assert observed.count("life.anchor = downAnchor.Value;") == 2
    assert "if (deaths > life.deaths)" in observed
    assert "down && deaths > life.revivedDeaths && !life.downed" in observed
    assert "down && !downAnchor.HasValue" in observed
    assert "anchorFloor != (IsClient ? myFloor : hostFloorCounter)" in method(life, "TryCoopAnchor")
    for name in ("FindLocalRescueTarget", "AcceptRescuePulse", "TickHostRescues", "DrawCoopLife"):
        assert "TryCoopAnchor" in method(life, name), name
    assert "TryCoopAnchor" in method(files["Names"], "DrawRescueHints")
    assert "TryCoopPosition(rescuer, out here)" in method(life, "AcceptRescuePulse")
    assert "TryCoopPosition(pair.Key, out here)" in method(life, "TickHostRescues")
    revival = method(life, "ApplyLocalCoopRevival")
    assert "life.anchor - player.specRigidbody.GetUnitCenter" in revival
    anchor_at = revival.index("life.anchor - player.specRigidbody.GetUnitCenter")
    for branch in ("gunSoulReset != null", "CoopRevivalKind.HeroSacrifice", "CoopRevivalKind.FriendshipCookie",
                   "CoopRevivalKind.Chest", "CoopRevivalKind.Boss"):
        assert revival.index(branch) < anchor_at
    accepted = method(files["Vitals"], "AcceptPlayerVitals")
    assert "TryCoopPosition(slot, out position)" in accepted
    assert "(incoming.flags & 16) != 0" in accepted
    assert "localDownAnchor = completion.lifeBefore.anchor" in files["RecoveryCompletion"]


def wire_contract(files):
    vitals = files["Vitals"]
    report = method(vitals, "BuildVitalsReportPacket")
    assert "new byte[20 + VitalsRecordSize]" in report
    assert "localDownAnchor.x" in report and "localDownAnchor.y" in report
    assert "private const int VitalsRecordSize = 56 + VitalsEquipBytes;" in vitals
    assert "private const int VitalsCoreSize = 56;" in vitals
    received = method(vitals, "AcceptVitalsReport")
    assert "!IsFinite(anchor.x) || !IsFinite(anchor.y)" in received
    assert "AcceptPlayerVitals(slot, ReadVitalsRecord(packet, 8), anchor, ghostSpeed)" in received
    assert "AcceptVitalsReport(connection.assignedSlot, packet)" in files["World"]
    assert "case MsgVitalsReport:\n                    return data.Length == 20 + VitalsRecordSize;" in files["Mod"]
    assert "BitConverter.GetBytes(hostFloorCounter), 0, packet, 12, 4" in method(files["Lifecycle"], "BuildCoopLifePacket")
    parser = method(files["Lifecycle"], "HandleCoopLife")
    assert "int chestFloor = BitConverter.ToInt32(packet, 12);" in parser
    assert "life.anchorFloor = chestFloor;" in parser
    assert "SetCoopChestMode(packet[5] == 1 && chestFloor == myFloor)" in parser
    assert "packet[offset + 51] > 5" in parser and "ApplyHeroSacrificePause();" in parser
    assert "public const byte Revision = 255;" in files["Protocol"]
    compatibility = re.search(r"public const int CompatibilityRevision = (\d+);", files["Protocol"])
    version = re.search(r'public const string PluginVersion = "0\.(\d+)\.\d+";', files["Mod"])
    assert compatibility and version and int(compatibility[1]) >= 265
    assert version[1] == compatibility[1]


def teardown_contract(files):
    life = files["Lifecycle"]
    for name in ("PrepareCoopFloorLoad", "ResetCoopSession"):
        body = method(life, name)
        assert "ClearGhostCorpses();" in body and "ReleaseMinimapMarkers();" in body
    for source, name, cleanup in (("GhostCorpses", "TickGhostCorpses", "ClearGhostCorpses();"),
                                  ("Minimap", "TickMinimapMarkers", "ReleaseMinimapMarkers();")):
        shutdown = re.search(r"if \([^{}]+gameOverRequested[^{}]+\)\s*\{([^{}]+)\}", method(files[source], name))
        assert shutdown and cleanup in shutdown[1] and "return;" in shutdown[1]
    assert "ReleaseGhostCorpse(IsClient ? mySlot : 0);" in method(life, "RestoreCoopPlayer")
    assert "ClearGhostCorpses();" in method(files["Mod"], "ClearGhosts")
    assert "TickGhostCorpses();" in method(files["Mod"], "TickGhosts")


CHECKS = (union_contract, movement_contract, room_calls_contract, anchor_contract, wire_contract, teardown_contract)
MUTATIONS = (
    (union_contract, "Rooms", "!IsPermanentSecretRoom(room) && ghostExploredRooms.Add(room)", "ghostExploredRooms.Add(room)"),
    (movement_contract, "GhostExploration", "validLocation = false;", "validLocation = true;"),
    (room_calls_contract, "GhostExploration", "if (!IsNetworkGhost(player))", "if (false)"),
    (anchor_contract, "Lifecycle", "TryCoopAnchor(target, out there)", "TryCoopPosition(target, out there)"),
    (wire_contract, "Mod", "return data.Length == 20 + VitalsRecordSize;", "return data.Length == 8 + VitalsRecordSize;"),
    (teardown_contract, "Mod", "            TickGhostCorpses();", ""),
)


def main():
    for check in CHECKS:
        check(FILES)
    for check, name, before, after in MUTATIONS:
        assert before in FILES[name], f"mutation target absent: {name}"
        changed = dict(FILES)
        changed[name] = changed[name].replace(before, after)
        try:
            check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"negative control not rejected: {check.__name__}")
    print(f"PASS source wiring checks={len(CHECKS)}; in-memory source negative controls={len(MUTATIONS)}; no native execution")


if __name__ == "__main__":
    main()
