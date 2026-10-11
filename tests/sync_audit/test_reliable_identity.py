import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import RELIABLE_IDENTITY_SHAPES, reliable_identity_state


class ReliableIdentityReviewTests(unittest.TestCase):
    def setUp(self):
        self.source = (PROJECT / "src/EtgMultiplayerReliableStream.cs").read_text(encoding="utf-8-sig")

    def test_current_and_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/reliable-identity-before-src-20261010-085214-555/EtgMultiplayerReliableStream.cs"
        for newline in ("\n", "\r\n"):
            self.assertEqual(reliable_identity_state(before.read_text(encoding="utf-8-sig").replace("\n", newline))["state"],
                             "original_sequence_only_terminal_identity")
            state = reliable_identity_state(self.source.replace("\n", newline))
            self.assertEqual(state["state"], "retained_request_identity_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def test_owned_markers(self):
        for start, end, marker in RELIABLE_IDENTITY_SHAPES:
            with self.subTest(marker=marker):
                prefix, _, rest = self.source.partition(start)
                body, _, suffix = rest.partition(end)
                self.assertIn(marker, body)
                changed = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                self.assertEqual(reliable_identity_state(changed)["state"], "unrecognized")

    def test_marker_bag(self):
        self.assertEqual(reliable_identity_state("\n".join(row[2] for row in RELIABLE_IDENTITY_SHAPES))["state"],
                         "unrecognized")

    def test_occupied_sequence_precedes_business_index(self):
        start = self.source.index("            // An occupied sequence")
        middle = self.source.index("            // Business de-duplication", start)
        end = self.source.index("            // 4) Window", middle)
        changed = self.source[:start] + self.source[middle:end] + self.source[start:middle] + self.source[end:]
        self.assertEqual(reliable_identity_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
