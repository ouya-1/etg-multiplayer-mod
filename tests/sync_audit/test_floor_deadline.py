import sys
import unittest
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import FLOOR_DEADLINE_SHAPES, floor_deadline_state


class FloorDeadlineReviewTests(unittest.TestCase):
    def setUp(self):
        self.source = (PROJECT / "src/EtgMultiplayerFloors.cs").read_text(encoding="utf-8-sig")

    def test_current_and_crlf(self):
        for text in (self.source, self.source.replace("\n", "\r\n")):
            result = floor_deadline_state(text)
            self.assertEqual(result["state"], "bounded_floor_attempt_native_acceptance_open")
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_frozen_before(self):
        path = PROJECT / "local/sync-implementation-20261009-084000"
        source = (path / "floor-deadline-before-src-20261010-234859-845/EtgMultiplayerFloors.cs")
        self.assertEqual(floor_deadline_state(source.read_text(encoding="utf-8-sig"))["state"],
                         "native_floor_wait_unbounded")

    def test_every_marker_is_owned(self):
        for key, (start, end, markers) in FLOOR_DEADLINE_SHAPES.items():
            prefix, _, rest = self.source.partition(start)
            body, _, tail = rest.partition(end)
            for marker in markers:
                with self.subTest(key=key, marker=marker):
                    self.assertIn(marker, body)
                    moved = prefix + start + body.replace(marker, "") + end + tail + "\n" + marker
                    self.assertEqual(floor_deadline_state(moved)["state"], "unrecognized")

    def test_marker_bag(self):
        bag = "\n".join(marker for _, _, markers in FLOOR_DEADLINE_SHAPES.values() for marker in markers)
        self.assertEqual(floor_deadline_state(bag)["state"], "unrecognized")
        self.assertEqual(floor_deadline_state("")["state"], "unrecognized")

    def test_failure_must_latch_before_teardown(self):
        source = self.source.replace("clientFloorWaitFailed = true;", "")
        source = source.replace("LeaveMultiplayerToMainMenu();",
                                "LeaveMultiplayerToMainMenu();\nclientFloorWaitFailed = true;")
        self.assertEqual(floor_deadline_state(source)["state"], "unrecognized")

    def test_identity_must_precede_timeout(self):
        line = "if (!ClientFloorWaitMatches()) return;"
        source = self.source.replace(line, "")
        expiry = "if (ClientFloorWaitExpired()) { FailClientFloorWait(); return; }"
        source = source.replace(expiry, expiry + "\n" + line)
        self.assertEqual(floor_deadline_state(source)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
