"""Known-baseline text probes for #476, not product acceptance tests.

The audited members distinguish existing door/layout/room-summary support from
the drill's runtime combat room. Three gap checks are intentionally red on the
audited baseline. They do not execute product code or require a future fix to
use these exact members: an alternate implementation can false-fail, and text
matches can false-pass. Neither outcome satisfies the issue's S1/S2 contract.
No game assembly, decompiled body, Unity, Wwise or network operation is run.
"""

import argparse
import json
import re
import subprocess
import sys
import unittest
from pathlib import Path


class PaydayDrillRoomStaticTests(unittest.TestCase):
    source_directory = Path(__file__).resolve().parent.parent / "src"

    @classmethod
    def setUpClass(cls):
        cls.sources = {}
        for name in ("ActiveEffects", "DungeonLayout", "DoorLock", "Rooms", "RoomAdmission"):
            source = (cls.source_directory / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
            cls.sources[name] = re.sub(r"/\*.*?\*/|//[^\r\n]*", "", source, flags=re.S)

    @classmethod
    def member(cls, file, name):
        matches = re.findall(
            r"(?ms)^        (?:private|public|internal) [^\r\n]*\b"
            + re.escape(name) + r"\([^;{}]*\)\s*\{.*?^        \}",
            cls.sources[file],
        )
        if len(matches) != 1:
            raise ValueError(f"Expected one audited member: {file}/{name}, found {len(matches)}")
        return matches[0]

    def test_control_drill_door_unlock_paths_already_have_hooks(self):
        hooks = self.member("DoorLock", "InstallDoorLockHooks")
        self.assertIn('typeof(DungeonDoorController), "Unlock"', hooks)
        self.assertIn('typeof(InteractableLock), "ForceUnlock"', hooks)
        publish = self.member("DoorLock", "PublishLocalDoorChange")
        self.assertIn("SendDoorLockRequest(", publish)
        self.assertIn("PublishDoorState(", publish)

    def test_control_initial_layout_is_not_only_a_seed(self):
        hooks = self.member("DungeonLayout", "InstallDungeonLayoutHooks")
        self.assertIn('typeof(LoopDungeonGenerator), "GenerateDungeonLayoutDeferred"', hooks)
        replay = self.member("DungeonLayout", "ReplayDungeonLayout")
        self.assertIn("generator.DeferredGeneratedData = DungeonLayoutCodec.Decode(", replay)

    def test_control_room_summary_and_existing_room_replay_exist(self):
        packet = self.member("Rooms", "BuildRoomStatePacket")
        self.assertIn("room.area.basePosition.x", packet)
        self.assertIn("room.area.basePosition.y", packet)
        self.assertIn("LiveRoomClearEnemies(room)", packet)
        receive = self.member("Rooms", "HandleRoomState")
        self.assertIn("networkRooms[pair.Key] = pair.Value", receive)
        tick = self.member("Rooms", "TickNetworkRooms")
        self.assertIn("foreach (RoomHandler room in gm.Dungeon.data.rooms)", tick)

    def test_control_room_footprint_requires_existing_cells(self):
        resolve = self.member("RoomAdmission", "ResolveFootprintRoom")
        self.assertEqual(4, len(re.findall(r"\bFootprintCell\(data,", resolve)))
        self.assertIn("if (a == null || b == null || c == null || d == null) return null;", resolve)

    def test_gap_audited_active_hooks_route_drill_combat(self):
        hooks = self.member("ActiveEffects", "InstallActiveItemHooks")
        self.assertRegex(
            hooks,
            r"\b(?:PaydayDrillItem|Install[A-Za-z0-9_]*Drill[A-Za-z0-9_]*)\b",
            "Audited active-family hook installation has no drill combat-room producer",
        )

    def test_gap_audited_layout_hooks_capture_runtime_rooms(self):
        hooks = self.member("DungeonLayout", "InstallDungeonLayoutHooks")
        self.assertRegex(
            hooks,
            r"\b(?:AddRuntimeRoom|RuntimeDuplicateChunk|Install[A-Za-z0-9_]*Runtime[A-Za-z0-9_]*)\b",
            "Audited layout installation only intercepts initial generation, not runtime room creation",
        )

    def test_gap_audited_room_receiver_reconstructs_runtime_geometry(self):
        receive = self.member("Rooms", "HandleRoomState")
        self.assertRegex(
            receive,
            r"\b(?:RoomHandler|CellData|AddRuntimeRoom|RuntimeDuplicateChunk|[A-Za-z0-9_]*Drill[A-Za-z0-9_]*)\b",
            "Audited room receiver only stores NetworkRoom summaries; it does not create playable room geometry",
        )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-directory", type=Path, default=PaydayDrillRoomStaticTests.source_directory)
    parser.add_argument("--result", type=Path)
    arguments = parser.parse_args()
    PaydayDrillRoomStaticTests.source_directory = arguments.source_directory.resolve(strict=True)
    if arguments.result and arguments.result.exists():
        raise FileExistsError(arguments.result)
    program = unittest.main(argv=[sys.argv[0]], exit=False, verbosity=2)
    result = program.result
    head = subprocess.run(
        ["git", "-C", str(PaydayDrillRoomStaticTests.source_directory), "rev-parse", "HEAD"],
        capture_output=True, text=True, check=True,
    ).stdout.strip()
    report = {
        "issue": 476,
        "scope": "KNOWN_BASELINE_TEXT_PROBES_NOT_PRODUCT_ACCEPTANCE",
        "sourceHead": head,
        "sourceDirectory": str(PaydayDrillRoomStaticTests.source_directory),
        "checks": result.testsRun,
        "failures": len(result.failures),
        "errors": len(result.errors),
        "failedTests": sorted(test.id().rsplit(".", 1)[1] for test, _ in result.failures),
        "errorTests": sorted(test.id().rsplit(".", 1)[1] for test, _ in result.errors),
        "nativeExecuted": False,
        "productMethodsExecuted": False,
        "productAcceptance": False,
        "window": "NOT_USED",
        "limits": "Fixed audited members and text patterns; alternate implementations can false-fail, matching text can false-pass.",
    }
    if arguments.result:
        with arguments.result.open("x", encoding="utf-8", newline="\n") as handle:
            json.dump(report, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(f"DRILL_ROOM_STATIC checks={result.testsRun} failures={len(result.failures)} errors={len(result.errors)} native=false")
    sys.exit(0 if result.wasSuccessful() else 1)
