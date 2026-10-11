import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import AUDIO_LISTENER_SHAPES, audio_listener_state


class AudioListenerReviewTests(unittest.TestCase):
    def setUp(self):
        self.current = (PROJECT / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig")

    def test_current_and_frozen_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/audio-listener-before-src-20261010-075052-482"
        original = (before / "EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig")
        for newline in ("\n", "\r\n"):
            state = audio_listener_state(self.current.replace("\n", newline))
            self.assertEqual(state["state"], "listener_callback_audio_boundary_only_transport_open")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
            self.assertEqual(audio_listener_state(original.replace("\n", newline))["state"],
                             "original_listener_bypasses_authored_audio_boundary")

    def test_each_marker_has_its_owner(self):
        for start, end, marker in AUDIO_LISTENER_SHAPES:
            with self.subTest(marker=marker):
                prefix, _, rest = self.current.partition(start)
                body, _, suffix = rest.partition(end)
                self.assertIn(marker, body)
                changed = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                self.assertEqual(audio_listener_state(changed)["state"], "unrecognized")

    def test_marker_bag_is_not_implementation(self):
        self.assertEqual(audio_listener_state("\n".join(row[2] for row in AUDIO_LISTENER_SHAPES))["state"],
                         "unrecognized")

    def test_fourth_site_must_be_installed_and_quarantined(self):
        changed = self.current.replace("site <= 4; site++)\n                harmony.Patch",
                                       "site <= 3; site++)\n                harmony.Patch")
        self.assertNotEqual(changed, self.current)
        self.assertEqual(audio_listener_state(changed)["state"], "unrecognized")
        changed = self.current.replace("plugin.IsClient && IsQuarantinedAuthoredAudioSource(source)",
                                       "false")
        self.assertEqual(audio_listener_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
