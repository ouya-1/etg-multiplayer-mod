"""Known-baseline omission probes for #452, not product acceptance tests.

The red probes search audited hook and result sites, not an entire call graph.
An alternate implementation can false-fail; matching names cannot prove a fix.
No game assemblies, asset files or decompiled method bodies are executed.
The client seal control checks sealing/unsealing only, not room-reset authority.
"""

import argparse
import json
import re
import subprocess
import sys
import unittest
from pathlib import Path


class GripMasterGrabStaticTests(unittest.TestCase):
    source_directory = Path(__file__).resolve().parent.parent / "src"

    @classmethod
    def setUpClass(cls):
        cls.sources = {}
        for name in ("Targets", "Mod", "Vitals", "Rooms", "World"):
            text = (cls.source_directory / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
            cls.sources[name] = re.sub(r"/\*.*?\*/|//[^\r\n]*", "", text, flags=re.S)

    @classmethod
    def member(cls, file, name):
        matches = re.findall(
            r"(?ms)^        (?:private|public|internal) [^\r\n]*\b"
            + re.escape(name) + r"\([^)]*\).*?^        \}",
            cls.sources[file],
        )
        if len(matches) != 1:
            raise ValueError(f"Expected one product member: {file}/{name}, found {len(matches)}")
        return matches[0]

    def test_control_remote_target_is_a_body_without_player_logic(self):
        target = self.member("Targets", "TickRemoteTargets")
        self.assertIn("go.AddComponent<SpeculativeRigidbody>()", target)
        self.assertIn("CollisionLayer.PlayerHitBox", target)
        self.assertNotRegex(target, r"AddComponent<(?:PlayerController|GameActor)>")
        self.assertIn("actor.OverrideTarget = next;", self.member("Targets", "UpdateNetworkEnemyTarget"))

    def test_control_enemy_replica_does_not_run_native_grab_events(self):
        spawn = self.member("Mod", "HandleEnemySpawn")
        self.assertIn("go.GetComponentsInChildren<MonoBehaviour>(true)", spawn)
        self.assertIn("mb.enabled = false;", spawn)
        self.assertNotRegex(spawn, r"if \(mb is GripMasterController\) continue;")
        self.assertNotRegex(spawn, r"if \(mb is BehaviorSpeculator\) continue;")

    def test_control_existing_eligibility_is_not_native_grabbability(self):
        eligibility = self.member("Targets", "IsRemoteTargetEligible")
        self.assertIn("(vitals.health > 0f || vitals.armor > 0f)", eligibility)
        self.assertIn("(vitals.flags & 1) == 0", eligibility)
        self.assertNotIn("CanBeGrabbed", eligibility)

    def test_control_client_seal_changes_still_need_authority(self):
        admission = self.member("Rooms", "ClientRoomMutationGuard")
        self.assertIn("!plugin.IsClient || plugin.applyingNetworkRoom", admission)

    def test_gap_audited_target_hooks_have_no_grip_hit_capture(self):
        hooks = self.member("Targets", "InstallTargetHooks")
        self.assertIsNotNone(
            re.search(r"GripMaster|Install[A-Za-z0-9_]*Grip[A-Za-z0-9_]*Hooks", hooks),
            "Audited target hook installation has no GripMaster hit-event network capture",
        )

    def test_gap_audited_owner_messages_have_no_grip_result_dispatch(self):
        dispatch = self.sources["Mod"] + self.sources["World"]
        self.assertIsNotNone(
            re.search(r"Handle[A-Za-z0-9_]*(?:Grip|Banish)[A-Za-z0-9_]*\(", dispatch),
            "Audited Mod/World dispatch has no owner-directed grip/banishment result consumer",
        )

    def test_gap_audited_native_player_lanes_have_no_grip_respawn(self):
        lanes = self.sources["Targets"] + self.sources["Rooms"] + self.sources["Vitals"]
        self.assertIsNotNone(
            re.search(r"RespawnInPreviousRoom\(|EscapeSealedRoomStyle\.GRIP_MASTER", lanes),
            "Audited target/room/vitals lanes do not invoke the native GRIP_MASTER player result",
        )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-directory", type=Path, default=GripMasterGrabStaticTests.source_directory)
    parser.add_argument("--result", type=Path)
    args = parser.parse_args()
    GripMasterGrabStaticTests.source_directory = args.source_directory.resolve(strict=True)
    if args.result and args.result.exists():
        raise FileExistsError(args.result)
    program = unittest.main(argv=[sys.argv[0]], exit=False, verbosity=2)
    result = program.result
    failed_names = {test.id().rsplit(".", 1)[1] for test, _ in result.failures + result.errors}
    head = subprocess.run(
        ["git", "-C", str(GripMasterGrabStaticTests.source_directory), "rev-parse", "HEAD"],
        capture_output=True, text=True, check=True,
    ).stdout.strip()
    report = {
        "task": "issue452-gripmaster-known-baseline-probes",
        "sourceHead": head,
        "sourceDirectory": str(GripMasterGrabStaticTests.source_directory),
        "testsRun": result.testsRun,
        "failures": len(result.failures),
        "errors": len(result.errors),
        "nativeExecuted": False,
        "productAcceptance": False,
        "failedTests": sorted(failed_names),
        "limits": "Static omission/name probes only; not a behavioral implementation contract or native acceptance.",
    }
    if args.result:
        with args.result.open("x", encoding="utf-8", newline="\n") as handle:
            json.dump(report, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(f"GRIPMASTER_GRAB_STATIC checks={result.testsRun} failures={len(result.failures)} errors={len(result.errors)} native=false")
    sys.exit(0 if result.wasSuccessful() else 1)
