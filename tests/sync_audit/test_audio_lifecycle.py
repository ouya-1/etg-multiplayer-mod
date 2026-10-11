import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import AUDIO_PLAYBACK_FILES, AUDIO_LIFECYCLE_SHAPES, audio_lifecycle_state

LEDGER = PROJECT / "local/sync-implementation-20261009-084000"


def sources(directory):
    return {key: (directory / name).read_text(encoding="utf-8-sig") if (directory / name).exists() else ""
            for key, name in AUDIO_PLAYBACK_FILES.items()}


class AudioLifecycleReviewTests(unittest.TestCase):
    def setUp(self):
        self.data = sources(PROJECT / "src")

    def test_frozen_before(self):
        before = sources(LEDGER / "audio-lifecycle-before-src-20261010-175411-408")
        self.assertEqual(audio_lifecycle_state(before)["state"], "original_event_position_without_lifecycle")

    def test_current_and_crlf(self):
        for newline in ("\n", "\r\n"):
            result = audio_lifecycle_state({key: value.replace("\n", newline) for key, value in self.data.items()})
            self.assertEqual(result["state"], "bounded_emitter_lifecycle_native_acceptance_open")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
            self.assertIn("remain open", result["scope"])

    def test_every_marker_owned_and_required(self):
        for file, start, end, marker in AUDIO_LIFECYCLE_SHAPES:
            for move in (False, True):
                with self.subTest(file=file, marker=marker, move=move):
                    data = dict(self.data)
                    prefix, found, rest = data[file].partition(start)
                    body, ended, tail = rest.partition(end)
                    self.assertTrue(found and ended and marker in body)
                    data[file] = prefix + found + body.replace(marker, "") + ended + tail
                    if move:
                        data[file] += "\n" + marker
                    self.assertEqual(audio_lifecycle_state(data)["state"], "unrecognized")

    def test_marker_bags_rejected(self):
        data = {key: "\n".join(marker for file, _, _, marker in AUDIO_LIFECYCLE_SHAPES if file == key)
                for key in AUDIO_PLAYBACK_FILES}
        self.assertEqual(audio_lifecycle_state(data)["state"], "unrecognized")
        self.assertEqual(audio_lifecycle_state({})["state"], "unrecognized")

    def test_protocol_required(self):
        for revision in (126, 132, 255):
            data = dict(self.data)
            self.assertEqual(data["protocol"].count("Revision = 131;"), 1)
            data["protocol"] = data["protocol"].replace("Revision = 131;", "Revision = %d;" % revision)
            self.assertEqual(audio_lifecycle_state(data)["state"], "unrecognized")

    def test_unchanged_lifecycle_protocol_versions(self):
        for revision in (127, 128, 129, 130, 131):
            data = dict(self.data)
            self.assertEqual(data["protocol"].count("Revision = 131;"), 1)
            data["protocol"] = data["protocol"].replace("Revision = 131;", "Revision = %d;" % revision)
            self.assertEqual(audio_lifecycle_state(data)["state"],
                             "bounded_emitter_lifecycle_native_acceptance_open")

    def test_terminal_scan_before_journal(self):
        data = dict(self.data)
        marker = "foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)\n                TickAuthoredAudioEmitterLifecycle(peer);"
        target = "float now = Time.realtimeSinceStartup;"
        self.assertIn(marker, data["transport"])
        data["transport"] = data["transport"].replace(marker, "").replace(target, marker + "\n" + target)
        self.assertEqual(audio_lifecycle_state(data)["state"], "unrecognized")

    def test_position_must_not_post(self):
        data = dict(self.data)
        marker = "if (frame.Kind == AuthoredAudioDeliveryWire.Position) continue;"
        post = "AkSoundEngine.PostEvent(frame.Name, emitter.gameObject);"
        data["playback"] = data["playback"].replace(marker, "").replace(post, post + "\n" + marker)
        self.assertEqual(audio_lifecycle_state(data)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
