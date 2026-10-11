import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import BLANK_PAYLOAD_SHAPES, blank_payload_state


class BlankPayloadReviewTests(unittest.TestCase):
    def setUp(self):
        self.source = (PROJECT / "src/EtgMultiplayerBlanks.cs").read_text(encoding="utf-8-sig")

    def test_current_and_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/blank-payload-before-src-20261010-090509-078/EtgMultiplayerBlanks.cs"
        for newline in ("\n", "\r\n"):
            self.assertEqual(blank_payload_state(before.read_text(encoding="utf-8-sig").replace("\n", newline))["state"],
                             "original_blank_capability_hash_omission")
            state = blank_payload_state(self.source.replace("\n", newline))
            self.assertEqual(state["state"], "blank_semantic_payload_hash_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def test_owned_markers(self):
        start = "private static uint BlankPayloadHash(byte[] packet)"
        end = "private sealed class BlankRelay"
        prefix, _, rest = self.source.partition(start)
        body, _, suffix = rest.partition(end)
        for marker in BLANK_PAYLOAD_SHAPES:
            with self.subTest(marker=marker):
                self.assertIn(marker, body)
                changed = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                self.assertEqual(blank_payload_state(changed)["state"], "unrecognized")

    def test_marker_bag(self):
        self.assertEqual(blank_payload_state("\n".join(BLANK_PAYLOAD_SHAPES))["state"], "unrecognized")

    def test_declared_slots_and_relay_origin(self):
        for old, new in (("count * 4", "4 * 4"), ("i <= BlankCapabilityCountOffset", "i < BlankCapabilityCountOffset"),
                         ("if ((packet[6] & BlankFlagRelay) != 0)", "if (true)")):
            self.assertEqual(blank_payload_state(self.source.replace(old, new))["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
