import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import (AUDIO_TRANSPORT_FILES, AUDIO_TRANSPORT_SHAPES, audio_transport_shapes,
                    audio_transport_state, audio_journal_state)

LEDGER = PROJECT / "local/sync-implementation-20261009-084000"


def sources(directory):
    return {key: (directory / name).read_text(encoding="utf-8-sig") if (directory / name).exists() else ""
            for key, name in AUDIO_TRANSPORT_FILES.items()}


class AudioTransportReviewTests(unittest.TestCase):
    def setUp(self):
        self.data = sources(PROJECT / "src")

    def test_before_and_missing_world_entry(self):
        before = sources(LEDGER / "authored-audio-transport-before-src-20261010-125414-324")
        self.assertEqual(audio_transport_state(before)["state"], "original_journal_without_peer_delivery")
        route_before = sources(LEDGER / "authored-audio-route-before-src-20261010-131346-006")
        self.assertEqual(audio_transport_state(route_before)["state"], "unrecognized")

    def test_current_and_crlf(self):
        for newline in ("\n", "\r\n"):
            result = audio_transport_state({key: value.replace("\n", newline) for key, value in self.data.items()})
            self.assertEqual(result["state"], "bounded_peer_storage_only_playback_open")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
            self.assertIn("remain open", result["scope"])

    def test_every_marker_owned_and_required(self):
        for file, start, end, marker in audio_transport_shapes(self.data):
            for move in (False, True):
                with self.subTest(file=file, marker=marker, move=move):
                    data = dict(self.data)
                    prefix, found, rest = data[file].partition(start)
                    body, ended, tail = rest.partition(end)
                    self.assertTrue(found and ended and marker in body)
                    data[file] = prefix + found + body.replace(marker, "") + ended + tail
                    if move:
                        data[file] += "\n" + marker
                    self.assertEqual(audio_transport_state(data)["state"], "unrecognized")

    def test_marker_bags_rejected(self):
        data = {key: "\n".join(marker for file, _, _, marker in AUDIO_TRANSPORT_SHAPES if file == key)
                for key in AUDIO_TRANSPORT_FILES}
        self.assertEqual(audio_transport_state(data)["state"], "unrecognized")
        self.assertEqual(audio_transport_state({})["state"], "unrecognized")

    def test_capacity_before_commit(self):
        data = dict(self.data)
        marker = "if (!room) break;"
        data["transport"] = data["transport"].replace(marker, "").replace(
            "authoredAudioJournal.Acknowledge(sequence);\n                }",
            "authoredAudioJournal.Acknowledge(sequence);\n" + marker + "\n                }")
        self.assertEqual(audio_transport_state(data)["state"], "unrecognized")

    def test_ack_before_authentication_rejected(self):
        data = dict(self.data)
        marker = "HandleAuthoredAudioDeliveryAck(packet, connection);"
        data["world"] = data["world"].replace(marker, "").replace(
            "Peer connection;\n", "Peer connection;\n" + marker + "\n")
        self.assertEqual(audio_transport_state(data)["state"], "unrecognized")

    def test_protocol_and_policy_required(self):
        for file, old, new in (
                ("protocol", "Revision = 131;", "Revision = 125;"),
                ("policy", "Row(0xBF, ChannelId.Event, DeliveryKind.ReliableNoNagle,", "Row(0xBF, ChannelId.Event, DeliveryKind.UnreliableNoDelay,"),
                ("policy", "Row(0xC0, ChannelId.Control, DeliveryKind.Reliable", "Row(0xC0, ChannelId.State, DeliveryKind.Reliable")):
            data = dict(self.data)
            self.assertIn(old, data[file])
            data[file] = data[file].replace(old, new)
            self.assertEqual(audio_transport_state(data)["state"], "unrecognized")

    def test_reviewed_protocol_versions_only(self):
        for version in (125, 126, 127, 128, 129, 130, 131, 132, 255):
            with self.subTest(version=version):
                data = dict(self.data)
                self.assertEqual(data["protocol"].count("Revision = 131;"), 1)
                data["protocol"] = data["protocol"].replace(
                    "Revision = 131;", "Revision = %d;" % version)
                self.assertEqual(audio_transport_state(data)["state"],
                                 "bounded_peer_storage_only_playback_open"
                                 if version in (127, 128, 129, 130, 131) else "unrecognized")

    def test_prior_journal_boundary_preserved(self):
        self.assertEqual(audio_journal_state(self.data["capture"], self.data["journal"])["state"],
                         "bounded_capture_handoff_only_transport_open")


if __name__ == "__main__":
    unittest.main()
