import contextlib
import copy
import importlib.util
import io
import json
import os
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

PROJECT = next(p for p in Path(__file__).resolve().parents if (p / "src/EtgMultiplayerMod.cs").is_file())
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
source = Path(os.environ.get("ETGM_RESOURCE_SOURCE", str(PROJECT / "tools/sync_audit/resources.py")))
spec = importlib.util.spec_from_file_location("animation_scanner_under_test", source)
scanner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(scanner)


class AnimationInventoryTests(unittest.TestCase):
    def scan(self, frames):
        def reader(kind, tree):
            return SimpleNamespace(type=SimpleNamespace(name=kind), byte_start=10, byte_size=20,
                                   read_typetree=lambda: copy.deepcopy(tree))
        asset = SimpleNamespace(name="fixture", externals=[], unity_version="5.3.6f1", objects={
            1: reader("MonoBehaviour", {"m_Script": {"m_FileID": 0, "m_PathID": 2},
                      "clips": [{"name": "same-name", "frames": frames},
                                {"name": "same-name", "frames": frames}]}),
            2: reader("MonoScript", {"m_ClassName": "tk2dSpriteAnimation",
                                    "m_Namespace": "", "m_AssemblyName": "Assembly-CSharp"})
        })
        inputs = {"project": str(PROJECT), "resourceFiles": ["fixture"],
                  "files": [{"path": "fixture", "sha256": "A" * 64}]}
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory)
            with patch.object(scanner.UnityPy, "load", return_value=SimpleNamespace(assets=[asset])):
                with contextlib.redirect_stdout(io.StringIO()):
                    scanner.scan(inputs, out)
            def rows(name):
                return [json.loads(line) for line in (out / ("resource-" + name + ".jsonl")).read_text().splitlines()]
            self.assertEqual(rows("unresolved"), [], "Native-boundary stand-in must not hide parse failures")
            events = [r for r in rows("inventory") if r["kind"] == "animation_event"]
            edges = [r for r in rows("relations") if r["kind"] == "authored_animation_event"]
            self.assertEqual(len(edges), len(events))
            self.assertEqual({r["to"] for r in edges}, {r["id"] for r in events})
            self.assertEqual(len({r["id"] for r in events}), len(events), "Clip names are not identities")
            for event in events:
                self.assertEqual(event["stateNature"], "authored_event_not_runtime_execution")
                self.assertEqual(event["event"], {k: v for k, v in frames[event["frame"]].items()
                                                  if k.startswith("event") or k == "triggerEvent"})
                self.assertEqual(event["evidence"]["pathId"], 1)
            return events

    def test_existing_callback_and_audio_identity(self):
        events = self.scan([{"triggerEvent": True, "eventAudio": "Play_Test", "eventInfo": "fire"}])
        self.assertEqual(len(events), 2)
        self.assertTrue(events[0]["id"].endswith(":clip:0:event:0"))
        self.assertTrue(events[1]["id"].endswith(":clip:1:event:0"))

    def test_trigger_only_callback(self):
        self.assertEqual(len(self.scan([{"triggerEvent": True}])), 2)

    def test_vfx_does_not_require_trigger(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventVfx": "charge"}])), 2)

    def test_stop_vfx_does_not_require_trigger(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventStopVfx": "charge"}])), 2)

    def test_emissive_does_not_require_trigger(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventLerpEmissive": True,
                                        "eventLerpEmissiveTime": 0, "eventLerpEmissivePower": 0}])), 2)

    def test_dormant_audio_and_callback_metadata_remain_auditable(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventAudio": "Play_Dormant"},
                                        {"triggerEvent": False, "eventInfo": "not_invoked"}])), 4)

    def test_combined_effects_are_one_frame_record(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventVfx": "start",
                                        "eventStopVfx": "stop", "eventLerpEmissive": True}])), 2)

    def test_parameters_alone_are_not_emissive_events(self):
        self.assertEqual(self.scan([{"triggerEvent": False, "eventLerpEmissive": False,
                                    "eventLerpEmissiveTime": 0.5, "eventLerpEmissivePower": 30,
                                    "eventAudio": "", "eventFloat": 0, "eventInt": 0}]), [])

    def test_unknown_authored_field_is_not_silently_excluded(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventFutureEffect": "unreviewed"}])), 2)

    def test_outline_and_nonzero_payload_are_retained_without_activation_claim(self):
        self.assertEqual(len(self.scan([{"triggerEvent": False, "eventOutline": 1},
                                        {"triggerEvent": False, "eventInt": 2}])), 4)

    def test_missing_empty_and_whitespace_values(self):
        self.assertEqual(len(self.scan([{}, {"eventVfx": None}, {"eventVfx": ""},
                                        {"eventVfx": " "} ])), 2)


if __name__ == "__main__":
    unittest.main()
