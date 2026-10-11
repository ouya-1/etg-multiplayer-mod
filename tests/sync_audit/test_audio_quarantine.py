import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import AUDIO_QUARANTINE_SHAPES, audio_quarantine_state


class AudioQuarantineReviewTests(unittest.TestCase):
    def setUp(self):
        self.current = (PROJECT / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig")

    def test_current_and_frozen_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/audio-quarantine-before-src-20261010-072411-563"
        original = (before / "EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig")
        for newline in ("\n", "\r\n"):
            state = audio_quarantine_state(self.current.replace("\n", newline))
            self.assertEqual(state["state"], "client_quarantine_source_suppression_only")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
            self.assertEqual(audio_quarantine_state(original.replace("\n", newline))["state"],
                             "original_quarantined_source_posts_native_audio")

    def test_each_marker_has_its_owner(self):
        for start, end, marker in AUDIO_QUARANTINE_SHAPES:
            with self.subTest(marker=marker):
                prefix, _, rest = self.current.partition(start)
                body, _, suffix = rest.partition(end)
                self.assertIn(marker, body)
                changed = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                self.assertEqual(audio_quarantine_state(changed)["state"], "unrecognized")

    def test_marker_bag_is_not_implementation(self):
        self.assertEqual(audio_quarantine_state("\n".join(row[2] for row in AUDIO_QUARANTINE_SHAPES))["state"],
                         "unrecognized")

    def test_guard_after_native_is_rejected(self):
        native = "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);"
        guard = AUDIO_QUARANTINE_SHAPES[0][2]
        changed = self.current.replace(guard, "").replace(native, native + "\n            " + guard)
        self.assertEqual(audio_quarantine_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
