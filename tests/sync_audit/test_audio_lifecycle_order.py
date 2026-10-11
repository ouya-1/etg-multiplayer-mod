import unittest

from test_audio_lifecycle import LEDGER, PROJECT, sources
from review import AUDIO_LIFECYCLE_ORDER_BARRIER, audio_lifecycle_order_state


class AudioLifecycleOrderReviewTests(unittest.TestCase):
    def setUp(self):
        self.data = sources(PROJECT / "src")

    def state(self, text):
        data = dict(self.data)
        data["transport"] = text
        return audio_lifecycle_order_state(data)["state"]

    def test_current_and_crlf(self):
        for newline in ("\n", "\r\n"):
            result = audio_lifecycle_order_state({
                key: value.replace("\n", newline) for key, value in self.data.items()})
            self.assertEqual(result["state"], "pending_event_position_barrier_native_acceptance_open")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
            self.assertIn("remain open", result["scope"])

    def test_frozen_v44(self):
        result = audio_lifecycle_order_state(sources(
            LEDGER / "audio-order-barrier-before-src-20261010-193124-025"))
        self.assertEqual(result["state"], "original_lifecycle_can_overtake_pending_events")

    def test_both_independent_barriers_required(self):
        for old, new in (
                ("authoredAudioPostsInFlight != 0 || ", ""),
                (" || authoredAudioJournal.Count != 0", ""),
                ("authoredAudioJournal.Count != 0", "authoredAudioJournal.Count > 32"),
                ("authoredAudioPostsInFlight != 0 ||", "authoredAudioPostsInFlight != 0 &&")):
            with self.subTest(old=old, new=new):
                self.assertEqual(self.state(self.data["transport"].replace(old, new)), "unrecognized")

    def test_deferred_emitter_requeued(self):
        bad = AUDIO_LIFECYCLE_ORDER_BARRIER.replace("peer.lifecycle.Enqueue(id);", "")
        self.assertEqual(self.state(self.data["transport"].replace(
            AUDIO_LIFECYCLE_ORDER_BARRIER, bad)), "unrecognized")

    def test_terminal_must_bypass_barrier(self):
        text = self.data["transport"].replace(AUDIO_LIFECYCLE_ORDER_BARRIER, "")
        text = text.replace("if (!ended)\n                {",
                            AUDIO_LIFECYCLE_ORDER_BARRIER + "\nif (!ended)\n                {")
        self.assertEqual(self.state(text), "unrecognized")

    def test_marker_moved_outside_method_not_evidence(self):
        text = self.data["transport"].replace(AUDIO_LIFECYCLE_ORDER_BARRIER, "")
        self.assertEqual(self.state(text + "\n" + AUDIO_LIFECYCLE_ORDER_BARRIER),
                         "original_lifecycle_can_overtake_pending_events")

    def test_missing_and_future_protocol_rejected(self):
        self.assertEqual(audio_lifecycle_order_state({})["state"], "unrecognized")
        for revision in (126, 132, 255):
            data = dict(self.data)
            self.assertEqual(data["protocol"].count("Revision = 131;"), 1)
            data["protocol"] = data["protocol"].replace("Revision = 131;", "Revision = %d;" % revision)
            self.assertEqual(audio_lifecycle_order_state(data)["state"], "unrecognized")

    def test_unchanged_barrier_protocol_versions(self):
        for revision in (127, 128, 129, 130, 131):
            data = dict(self.data)
            self.assertEqual(data["protocol"].count("Revision = 131;"), 1)
            data["protocol"] = data["protocol"].replace("Revision = 131;", "Revision = %d;" % revision)
            self.assertEqual(audio_lifecycle_order_state(data)["state"],
                             "pending_event_position_barrier_native_acceptance_open")


if __name__ == "__main__":
    unittest.main()
