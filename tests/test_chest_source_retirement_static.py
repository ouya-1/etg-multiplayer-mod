"""Known-baseline omission probes for #474, not product acceptance tests.

Only the named, audited source sites are inspected. A delegated or differently
named implementation can false-fail, and matching text cannot prove a fix.
No product method, game assembly, Unity, Wwise or network operation is executed.
The controls distinguish existing carry/placement code from source retirement.
A future green result does not satisfy S1/S2 without behavioral verification.
"""

import argparse
import json
import re
import subprocess
import sys
import unittest
from pathlib import Path


class ChestSourceRetirementStaticTests(unittest.TestCase):
    source_directory = Path(__file__).resolve().parent.parent / "src"

    @classmethod
    def setUpClass(cls):
        cls.sources = {}
        for name in ("ChestCarry", "ChestCarryWire", "Environment"):
            text = (cls.source_directory / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
            cls.sources[name] = re.sub(r"/\*.*?\*/|//[^\r\n]*", "", text, flags=re.S)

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

    def test_control_native_effect_hook_and_both_carry_lanes_exist(self):
        hooks = self.member("ChestCarry", "InstallChestCarryHooks")
        self.assertIn('typeof(ChestTeleporterItem), "DoEffect"', hooks)
        self.assertIn('GetMethod("ChestCarryEffectPrefix")', hooks)
        self.assertIn('GetMethod("ChestCarryEffectPostfix")', hooks)
        effect = self.member("ChestCarry", "ChestCarryEffectPostfix")
        self.assertIn("plugin.AnnounceChestCarry(", effect)
        self.assertIn("plugin.RegisterHostLocalCarry(", effect)

    def test_control_remove_message_places_next_floor_chest(self):
        receive = self.member("ChestCarry", "HandleChestCarryRemove")
        self.assertIn("data.SpawnChest(cell)", receive)
        self.assertIn("RemoveCachedChest(pending.item, cached)", receive)
        place = self.member("ChestCarry", "ProcessHostCarry")
        self.assertIn("placedEntry.x = cell.x", place)
        self.assertIn("placedEntry.y = cell.y", place)
        self.assertIn("ChestCarryWire.BuildRemove(", place)

    def test_control_environment_broken_replay_invokes_native_break(self):
        replay = self.member("Environment", "TryReplayEnvironmentState")
        self.assertIn("major.Break(", replay)
        opened = self.member("Environment", "TryReplayChestOpen")
        self.assertIn("IsOpen", opened)

    def test_gap_effect_hooks_capture_selected_source_chest(self):
        effect = self.member("ChestCarry", "ChestCarryEffectPrefix")
        effect += self.member("ChestCarry", "ChestCarryEffectPostfix")
        self.assertRegex(
            effect,
            r"\bChest\b",
            "Audited effect hooks receive/cache no source Chest; CachedChestData is not that identity",
        )

    def test_gap_announcement_carries_source_identity(self):
        announce = self.member("ChestCarry", "AnnounceChestCarry")
        self.assertRegex(
            announce,
            r"\b(?:EnvironmentId|Chest|sourceChestId|sourceId)\b",
            "Audited announcement derives only cached quality/flags; source identity never enters it",
        )

    def test_gap_host_local_absorption_publishes_source_terminal(self):
        register = self.member("ChestCarry", "RegisterHostLocalCarry")
        self.assertRegex(
            register,
            r"\b(?:BroadcastWorldPacket|PublishEnvironmentState|[A-Za-z0-9_]*Source[A-Za-z0-9_]*)\s*\(",
            "Audited host-local absorption only registers a future placement; no source terminal is published",
        )

    def test_gap_carry_receiver_retires_source_interaction_and_map_icon(self):
        receive = self.member("ChestCarry", "HandleChestCarryRemove")
        self.assertRegex(
            receive,
            r"\b(?:DeregisterInteractable|DeregisterChestOnMinimap|[A-Za-z0-9_]*Source[A-Za-z0-9_]*)\s*\(",
            "Existing Remove receiver only places a new chest/removes cached data, not the source world chest",
        )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-directory", type=Path, default=ChestSourceRetirementStaticTests.source_directory)
    parser.add_argument("--result", type=Path)
    arguments = parser.parse_args()
    ChestSourceRetirementStaticTests.source_directory = arguments.source_directory.resolve(strict=True)
    if arguments.result and arguments.result.exists():
        raise FileExistsError(arguments.result)
    program = unittest.main(argv=[sys.argv[0]], exit=False, verbosity=2)
    result = program.result
    head = subprocess.run(
        ["git", "-C", str(ChestSourceRetirementStaticTests.source_directory), "rev-parse", "HEAD"],
        capture_output=True, text=True, check=True,
    ).stdout.strip()
    report = {
        "issue": 474,
        "scope": "KNOWN_BASELINE_TEXT_PROBES_NOT_PRODUCT_ACCEPTANCE",
        "sourceHead": head,
        "sourceDirectory": str(ChestSourceRetirementStaticTests.source_directory),
        "checks": result.testsRun,
        "failures": len(result.failures),
        "errors": len(result.errors),
        "failedTests": sorted(test.id().rsplit(".", 1)[1] for test, _ in result.failures),
        "errorTests": sorted(test.id().rsplit(".", 1)[1] for test, _ in result.errors),
        "nativeExecuted": False,
        "productMethodsExecuted": False,
        "productAcceptance": False,
        "window": "NOT_USED",
        "limits": "Fixed audited members and text patterns only; alternate implementations can false-fail, matching text can false-pass.",
    }
    if arguments.result:
        with arguments.result.open("x", encoding="utf-8", newline="\n") as handle:
            json.dump(report, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(f"CHEST_SOURCE_STATIC checks={result.testsRun} failures={len(result.failures)} errors={len(result.errors)} native=false")
    sys.exit(0 if result.wasSuccessful() else 1)
