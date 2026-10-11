import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import AUDIO_ORDER_SHAPES, audio_order_state


class AudioOrderReviewTests(unittest.TestCase):
    def setUp(self):
        self.source = (PROJECT / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig")

    def test_current_and_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/audio-order-before-src-20261010-082338-922/EtgMultiplayerAuthoredAudioCapture.cs"
        for newline in ("\n", "\r\n"):
            self.assertEqual(audio_order_state(before.read_text(encoding="utf-8-sig").replace("\n", newline))["state"],
                             "original_native_return_order")
            state = audio_order_state(self.source.replace("\n", newline))
            self.assertEqual(state["state"], "invocation_ordered_observations_only_transport_open")
            self.assertEqual(state["verificationCeiling"], "source_evidence")

    def test_owned_markers(self):
        for start, end, marker in AUDIO_ORDER_SHAPES:
            with self.subTest(marker=marker):
                prefix, _, rest = self.source.partition(start)
                body, _, suffix = rest.partition(end)
                self.assertIn(marker, body)
                changed = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                self.assertEqual(audio_order_state(changed)["state"], "unrecognized")

    def test_marker_bag(self):
        self.assertEqual(audio_order_state("\n".join(row[2] for row in AUDIO_ORDER_SHAPES))["state"], "unrecognized")

    def test_clear_cannot_reset_active_stack_or_sequence(self):
        for field in ("authoredAudioPostsInFlight", "authoredAudioSequence"):
            changed = self.source.replace("private void ClearAuthoredAudioCapture()\n        {",
                                          "private void ClearAuthoredAudioCapture()\n        {\n            " + field + " = 0;")
            self.assertNotEqual(changed, self.source)
            self.assertEqual(audio_order_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
