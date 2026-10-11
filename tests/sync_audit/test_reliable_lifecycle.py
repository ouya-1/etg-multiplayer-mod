import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import (RELIABLE_LIFECYCLE_SHAPES, BLANK_ADMISSION_SHAPES,
                    reliable_lifecycle_state, blank_admission_state)

BEFORE = PROJECT / "local/sync-implementation-20261009-084000/reliable-lifecycle-before-src-20261010-111236-137"


class ReliableLifecycleReviewTests(unittest.TestCase):
    def setUp(self):
        self.receiver = (PROJECT / "src/EtgMultiplayerReliableStream.cs").read_text(encoding="utf-8-sig")
        self.blank = (PROJECT / "src/EtgMultiplayerBlanks.cs").read_text(encoding="utf-8-sig")

    def test_receiver_current_and_before(self):
        for newline in ("\n", "\r\n"):
            before = (BEFORE / "EtgMultiplayerReliableStream.cs").read_text(encoding="utf-8-sig")
            self.assertEqual(reliable_lifecycle_state(before.replace("\n", newline))["state"],
                             "original_unbounded_terminal_rewrite")
            state = reliable_lifecycle_state(self.receiver.replace("\n", newline))
            self.assertEqual(state["state"], "bounded_immutable_lifecycle_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def test_blank_current_and_before(self):
        for newline in ("\n", "\r\n"):
            before = (BEFORE / "EtgMultiplayerBlanks.cs").read_text(encoding="utf-8-sig")
            self.assertEqual(blank_admission_state(before.replace("\n", newline))["state"],
                             "original_admit_before_queue_refusal")
            state = blank_admission_state(self.blank.replace("\n", newline))
            self.assertEqual(state["state"], "retry_safe_blank_admission_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def check_markers(self, source, shapes, rule):
        for start, end, marker in shapes:
            with self.subTest(marker=marker):
                prefix, _, rest = source.partition(start)
                body, _, suffix = rest.partition(end)
                self.assertIn(marker, body)
                changed = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                self.assertEqual(rule(changed)["state"], "unrecognized")

    def test_receiver_owned_markers(self):
        self.check_markers(self.receiver, RELIABLE_LIFECYCLE_SHAPES, reliable_lifecycle_state)

    def test_blank_owned_markers(self):
        self.check_markers(self.blank, BLANK_ADMISSION_SHAPES, blank_admission_state)

    def test_marker_bags(self):
        for shapes, rule in ((RELIABLE_LIFECYCLE_SHAPES, reliable_lifecycle_state),
                             (BLANK_ADMISSION_SHAPES, blank_admission_state)):
            self.assertEqual(rule("\n".join(row[2] for row in shapes))["state"], "unrecognized")

    def test_terminal_guard_before_mutation(self):
        guard = RELIABLE_LIFECYCLE_SHAPES[-1][2]
        changed = self.receiver.replace(guard, "").replace("slot.State = state;", "slot.State = state;\n" + guard)
        self.assertEqual(reliable_lifecycle_state(changed)["state"], "unrecognized")

    def test_capacity_before_slot_admission(self):
        guard = RELIABLE_LIFECYCLE_SHAPES[2][2]
        changed = self.receiver.replace(guard, "").replace("slots[seq] = slot;", "slots[seq] = slot;\n" + guard, 1)
        self.assertEqual(reliable_lifecycle_state(changed)["state"], "unrecognized")

    def test_relay_queue_abort_is_not_recovery(self):
        changed = self.blank.replace("blanksBroadcastReceived++;",
                                    "relayLedger.Abort((ulong)sequence, 1);\nblanksBroadcastReceived++;")
        self.assertEqual(blank_admission_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
