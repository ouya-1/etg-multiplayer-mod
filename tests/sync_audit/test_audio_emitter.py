import sys
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
from review import AUDIO_CAPTURE_SHAPES, AUDIO_OWNER_SHAPES, AUDIO_EMITTER_SHAPES, audio_emitter_state


class AudioEmitterReviewTests(unittest.TestCase):
    def setUp(self):
        self.names = set(AUDIO_CAPTURE_SHAPES) | set(AUDIO_OWNER_SHAPES) | set(AUDIO_EMITTER_SHAPES)
        self.sources = {name: (PROJECT / "src" / name).read_text(encoding="utf-8-sig")
                        for name in self.names}

    def test_current_and_frozen_before(self):
        before = PROJECT / "local/sync-implementation-20261009-084000/audio-emitter-before-src-20261010-065240-238"
        original = {name: (before / name).read_text(encoding="utf-8-sig")
                    for name in self.names if (before / name).exists()}
        for newline in ("\n", "\r\n"):
            state = audio_emitter_state({name: text.replace("\n", newline) for name, text in self.sources.items()})
            self.assertEqual(state["state"], "emitter_lifetime_lease_only_transport_open")
            self.assertEqual(state["verificationCeiling"], "source_evidence")
            self.assertEqual(audio_emitter_state({name: text.replace("\n", newline)
                             for name, text in original.items()})["state"], "original_roster_without_emitter_lease")

    def test_each_marker_has_its_owner(self):
        for name, shapes in AUDIO_EMITTER_SHAPES.items():
            for start, end, marker in shapes:
                with self.subTest(name=name, marker=marker):
                    changed = dict(self.sources)
                    prefix, _, rest = changed[name].partition(start)
                    body, _, suffix = rest.partition(end)
                    self.assertIn(marker, body)
                    changed[name] = prefix + start + body.replace(marker, "") + end + suffix + "\n" + marker
                    self.assertEqual(audio_emitter_state(changed)["state"], "unrecognized")

    def test_marker_bag_is_not_implementation(self):
        self.assertEqual(audio_emitter_state({name: "\n".join(row[2] for row in shapes)
                         for name, shapes in AUDIO_EMITTER_SHAPES.items()})["state"], "unrecognized")

    def test_capture_after_native_is_rejected(self):
        changed = dict(self.sources)
        name = "EtgMultiplayerAuthoredAudioCapture.cs"
        native = "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);"
        changed[name] = changed[name].replace(native, "").replace(
            "AuthoredAudioEmitterOwner emitterOwner = owner.state", native + "\n            AuthoredAudioEmitterOwner emitterOwner = owner.state")
        self.assertEqual(audio_emitter_state(changed)["state"], "unrecognized")


if __name__ == "__main__":
    unittest.main()
