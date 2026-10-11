import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import AUDIO_JOURNAL_SHAPES, audio_journal_state, audio_order_state


class AudioJournalReviewTests(unittest.TestCase):
    def setUp(self):
        self.sources = {
            "capture": (PROJECT / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig"),
            "journal": (PROJECT / "src/EtgMultiplayerAuthoredAudioJournal.cs").read_text(encoding="utf-8-sig"),
        }
        self.before = (PROJECT / "local/sync-implementation-20261009-084000/"
                       "authored-audio-journal-before-src-20261010-121038-231/"
                       "EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig")

    def state(self, sources):
        return audio_journal_state(sources["capture"], sources["journal"])

    def test_original_lossy_ring(self):
        self.assertEqual(audio_journal_state(self.before, "")["state"], "original_lossy_observation_ring_only")

    def test_current_and_crlf(self):
        for newline in ("\n", "\r\n"):
            data = {key: value.replace("\n", newline) for key, value in self.sources.items()}
            result = self.state(data)
            self.assertEqual(result["state"], "bounded_capture_handoff_only_transport_open")
            self.assertEqual(result["verificationCeiling"], "source_evidence")

    def test_every_owned_marker_required(self):
        for file, start, end, marker in AUDIO_JOURNAL_SHAPES:
            with self.subTest(file=file, marker=marker):
                data = dict(self.sources)
                prefix, found, rest = data[file].partition(start)
                body, ended, tail = rest.partition(end)
                self.assertTrue(found and ended and marker in body)
                data[file] = prefix + found + body.replace(marker, "/* removed */", 1) + ended + tail
                self.assertEqual(self.state(data)["state"], "unrecognized")

    def test_marker_moved_outside_owner_rejected(self):
        for file, start, end, marker in AUDIO_JOURNAL_SHAPES:
            with self.subTest(file=file, marker=marker):
                data = dict(self.sources)
                prefix, found, rest = data[file].partition(start)
                body, ended, tail = rest.partition(end)
                data[file] = prefix + found + body.replace(marker, "", 1) + ended + tail + "\n" + marker
                self.assertEqual(self.state(data)["state"], "unrecognized")

    def test_marker_bags_rejected(self):
        data = {key: "\n".join(marker for file, _, _, marker in AUDIO_JOURNAL_SHAPES if file == key)
                for key in self.sources}
        self.assertEqual(self.state(data)["state"], "unrecognized")
        self.assertEqual(audio_journal_state("", "")["state"], "unrecognized")

    def test_reserve_after_native_rejected(self):
        data = dict(self.sources)
        marker = AUDIO_JOURNAL_SHAPES[0][3]
        data["capture"] = data["capture"].replace(marker, "").replace(
            "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);",
            "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);\n" + marker)
        self.assertEqual(self.state(data)["state"], "unrecognized")

    def test_complete_after_lossy_ring_rejected(self):
        data = dict(self.sources)
        marker = AUDIO_JOURNAL_SHAPES[2][3]
        data["capture"] = data["capture"].replace(marker, "").replace(
            "authoredAudioObservationCount++;", "authoredAudioObservationCount++;\n" + marker)
        self.assertEqual(self.state(data)["state"], "unrecognized")

    def test_existing_order_rule_preserved(self):
        self.assertEqual(audio_order_state(self.sources["capture"])["state"],
                         "invocation_ordered_observations_only_transport_open")


if __name__ == "__main__":
    unittest.main()
