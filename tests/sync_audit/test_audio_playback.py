import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import (AUDIO_PLAYBACK_FILES, AUDIO_PLAYBACK_SHAPES, AUDIO_PLAYBACK_SCOPE_SHAPES,
                    audio_playback_state, audio_transport_state)

LEDGER = PROJECT / "local/sync-implementation-20261009-084000"


def sources(directory):
    return {key: (directory / name).read_text(encoding="utf-8-sig") if (directory / name).exists() else ""
            for key, name in AUDIO_PLAYBACK_FILES.items()}


class AudioPlaybackReviewTests(unittest.TestCase):
    def setUp(self):
        self.data = sources(PROJECT / "src")

    def test_before_and_intermediate(self):
        before = sources(LEDGER / "authored-audio-playback-before-src-20261010-135922-854")
        middle = sources(LEDGER / "authored-audio-playback-scope-before-src-20261010-142750-953")
        self.assertEqual(audio_playback_state(before)["state"], "original_peer_storage_without_playback")
        self.assertEqual(audio_playback_state(middle)["state"], "playback_without_reentrant_scope_fences")

    def test_current_and_crlf(self):
        for newline in ("\n", "\r\n"):
            result = audio_playback_state({key: value.replace("\n", newline) for key, value in self.data.items()})
            self.assertEqual(result["state"], "bounded_playback_native_acceptance_open")
            self.assertEqual(result["verificationCeiling"], "source_evidence")
            self.assertIn("remain open", result["scope"])

    def test_every_marker_owned_and_required(self):
        for file, start, end, marker in AUDIO_PLAYBACK_SHAPES + AUDIO_PLAYBACK_SCOPE_SHAPES:
            for move in (False, True):
                with self.subTest(file=file, marker=marker, move=move):
                    data = dict(self.data)
                    prefix, found, rest = data[file].partition(start)
                    body, ended, tail = rest.partition(end)
                    self.assertTrue(found and ended and marker in body)
                    data[file] = prefix + found + body.replace(marker, "") + ended + tail
                    if move:
                        data[file] += "\n" + marker
                    self.assertEqual(audio_playback_state(data)["state"], "unrecognized")

    def test_marker_bags_rejected(self):
        data = {key: "\n".join(marker for file, _, _, marker in
                              AUDIO_PLAYBACK_SHAPES + AUDIO_PLAYBACK_SCOPE_SHAPES if file == key)
                for key in AUDIO_PLAYBACK_FILES}
        self.assertEqual(audio_playback_state(data)["state"], "unrecognized")
        self.assertEqual(audio_playback_state({})["state"], "unrecognized")

    def test_retire_before_post(self):
        data = dict(self.data)
        marker = "if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;"
        post = "AkSoundEngine.PostEvent(frame.Name, emitter.gameObject);"
        data["playback"] = data["playback"].replace(marker, "").replace(post, post + "\n" + marker)
        self.assertEqual(audio_playback_state(data)["state"], "unrecognized")

    def test_cleanup_order(self):
        for marker in ("AkSoundEngine.StopAll(emitter.gameObject);",
                       "if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)"):
            data = dict(self.data)
            destroy = "UnityEngine.Object.Destroy(emitter.gameObject);"
            data["playback"] = data["playback"].replace(marker, "").replace(destroy, destroy + "\n" + marker)
            self.assertEqual(audio_playback_state(data)["state"], "unrecognized")

    def test_ack_scope_order(self):
        data = dict(self.data)
        marker = "TrySendWorldPacketToPeer(ack, manualPeer);"
        clear = "if (oldStream != authoredAudioInbox.Stream) ClearAuthoredAudioPlayback();"
        data["transport"] = data["transport"].replace(marker, "").replace(clear, marker + "\n" + clear)
        self.assertEqual(audio_playback_state(data)["state"], "unrecognized")

    def test_prior_transport_boundary_preserved(self):
        self.assertEqual(audio_transport_state(self.data)["state"], "bounded_peer_storage_only_playback_open")


if __name__ == "__main__":
    unittest.main()
