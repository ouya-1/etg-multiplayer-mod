import contextlib
import io
import importlib.util
import json
import os
from pathlib import Path
import shutil
import sqlite3
import sys
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools"))
sys.path.insert(0, str(PROJECT / "tools/sync_audit"))
SOURCE = Path(os.environ.get("ETGM_ANIMATION_SOURCE", PROJECT / "tools/sync_animation_inventory.py"))
SPEC = importlib.util.spec_from_file_location("animation_slice_subject", SOURCE)
subject = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(subject)


class AnimationSliceTests(unittest.TestCase):
    def test_effects_are_independent_and_callbacks_are_not_replay_commands(self):
        rows = list(subject.effects({"triggerEvent": True, "eventAudio": "Play_Test",
                                     "eventVfx": "start", "eventStopVfx": "stop",
                                     "eventLerpEmissive": True}))
        self.assertEqual([r[0] for r in rows], ["callback", "audio", "vfx-start", "vfx-stop", "emissive"])
        self.assertEqual(rows[0][2], "authority-idempotent-execution")
        self.assertTrue(all(r[2] == "event-channel" for r in rows[1:]))

    def test_nontrigger_audio_retains_activation_condition(self):
        rows = list(subject.effects({"triggerEvent": False, "eventAudio": "Play_Dormant",
                                     "eventVfx": "active", "eventInfo": "dormant"}))
        self.assertEqual([r[0] for r in rows], ["audio", "vfx-start", "dormant-callback-payload"])
        self.assertIn("triggerEvent", rows[0][1])
        self.assertNotIn("triggerEvent", rows[1][1])

    def test_unknown_and_empty_exceptions(self):
        self.assertEqual(list(subject.effects({"eventLerpEmissivePower": 30, "eventLerpEmissiveTime": 0.5})), [])
        self.assertEqual(list(subject.effects({"eventFuture": 1}))[0][0], "unclassified-eventFuture")

    def test_native_paths_keep_warp_gate_distinct_from_crossed_frames(self):
        self.assertTrue(hasattr(subject, "native_paths"), "Missing multi-entrypoint evidence")
        for kind in ("callback", "audio", "vfx-start", "vfx-stop", "emissive"):
            paths = subject.native_paths(PROJECT, kind)
            self.assertEqual([p["symbol"] for p in paths], ["ProcessEvents", "WarpClipToLocalTime"])
            self.assertIn("start != last", paths[0]["entryGate"])
            self.assertIn("!skipEvents", paths[1]["predicate"])
            self.assertIn("triggerEvent", paths[1]["predicate"])
            if kind in ("vfx-start", "vfx-stop", "emissive"):
                self.assertNotIn("triggerEvent", paths[0]["predicate"])
            if kind == "audio":
                self.assertTrue(all("!MuteAudio" in p["predicate"] for p in paths))
                self.assertTrue(all("AudioBaseObject" in p["target"] for p in paths))

    def test_outline_consumers_are_not_process_events_direct_actions(self):
        self.assertTrue(hasattr(subject, "native_paths"), "Missing outline consumer evidence")
        paths = subject.native_paths(PROJECT, "unclassified-eventOutline")
        self.assertEqual([Path(p["path"]).name for p in paths],
                         ["tk2dSpriteAnimator.cs", "AIActor.cs", "TalkDoerLite.cs"])
        self.assertEqual(paths[0]["symbol"], "WarpClipToLocalTime")
        self.assertIn("!aiActor", paths[0]["predicate"])
        self.assertIn("procedurallyOutlined", paths[1]["predicate"])
        for path in paths[1:]:
            self.assertIn("AnimationEventTriggered", path["entryGate"])
            self.assertEqual(len(path["registration"]), 1)
            self.assertTrue(path["ownerMappingRequired"])
        self.assertEqual(subject.native_paths(PROJECT, "unclassified-eventFuture"), [])
        self.assertEqual(subject.native_paths(PROJECT, "dormant-callback-payload"), [])

    def test_actual_builder_records_both_paths_without_changing_ids_or_terminal_state(self):
        with tempfile.TemporaryDirectory() as directory:
            args = self.fixture(directory)
            with contextlib.redirect_stdout(io.StringIO()):
                result = subject.build(*args)
            self.assertEqual(result["schema"], 2)
            self.assertEqual(result["records"], 6)
            self.assertEqual(result["terminal"], 0)
            for chunk in result["chunks"]:
                for _, item in subject.rows(chunk["path"]):
                    self.assertEqual(item["id"], item["baseFrameId"] + ":effect:" + item["kind"])
                    self.assertEqual(len(item["nativeExecutionPaths"]), 2)
                    self.assertEqual(item["nativeCallPath"], item["nativeExecutionPaths"][0])
                    self.assertEqual(item["nativePredicate"], item["nativeCallPath"]["predicate"])
                    self.assertFalse(item["terminal"])
                    self.assertFalse(item["localIndependent"]["proposed"])

    def fixture(self, directory):
        project = Path(directory)
        run = project / "local/same-run"
        audit = project / "local/audit"
        base = run / "full-inventory-fixture/index.json"
        out = run / "animation-items-fixture"
        for folder in (run, audit, base.parent, project / "decompiled", project / "tools/sync_audit"):
            folder.mkdir(parents=True, exist_ok=True)
        (run / "before.json").write_text("{}")
        base.write_text('{"records":1}')
        (audit / "inputs.json").write_text('{"files":[]}')
        (project / "decompiled/tk2dSpriteAnimator.cs").write_text("// Explicit fixture source boundary")
        (project / "decompiled/AIActor.cs").write_text("// Explicit fixture source boundary")
        (project / "decompiled/TalkDoerLite.cs").write_text("// Explicit fixture source boundary")
        shutil.copyfile(PROJECT / "tools/sync_audit/resources.py", project / "tools/sync_audit/resources.py")
        library = "resource:fixture:object:1"
        (audit / "resource-inventory.jsonl").write_text(json.dumps({
            "id": library, "kind": "resource_object", "script": {"class": "tk2dSpriteAnimation"}}) + "\n")
        clip = {"name": "same", "frames": [{"triggerEvent": True, "eventAudio": "Play_Test", "eventVfx": "charge"}]}
        (audit / "resource-details.jsonl").write_text(json.dumps({
            "id": library, "evidence": {"pathId": 1}, "tree": {"clips": [clip, clip]}}) + "\n")
        with contextlib.closing(sqlite3.connect(base.parent / "inventory-index.sqlite")) as db:
            db.execute("CREATE TABLE items(id TEXT PRIMARY KEY)")
            db.execute("INSERT INTO items VALUES(?)", (library + ":clip:0:event:0",))
            db.commit()
        return project, run, audit, base, out

    def test_actual_builder_identity_chunk_index_and_unresolved_base_preserved(self):
        with tempfile.TemporaryDirectory() as directory:
            args = self.fixture(directory)
            with contextlib.redirect_stdout(io.StringIO()):
                result = subject.build(*args)
            self.assertEqual(result["records"], 6)
            self.assertEqual(result["missingBaseFrames"], 1)
            self.assertEqual(result["terminal"], 0)
            self.assertFalse(result["scopeComplete"])
            records = []
            for chunk in result["chunks"]:
                self.assertEqual(subject.identity(chunk["path"])["sha256"], chunk["sha256"])
                records.extend(r for _, r in subject.rows(chunk["path"]))
            self.assertEqual(len({r["id"] for r in records}), 6)
            for item in records:
                self.assertFalse(item["terminal"])
                self.assertFalse(item["localIndependent"]["userConfirmed"])
                self.assertEqual(len(item["faultApplicability"]), 10)
                self.assertEqual(item["regressions"], [])
                self.assertTrue(item["sync"]["required"])
            self.assertEqual(sum(not r["baseFramePresent"] for r in records), 3)
            with self.assertRaises(FileExistsError), contextlib.redirect_stdout(io.StringIO()):
                subject.build(*args)

    def test_missing_details_refused(self):
        with tempfile.TemporaryDirectory() as directory:
            args = self.fixture(directory)
            (args[2] / "resource-details.jsonl").write_text("")
            with self.assertRaisesRegex(ValueError, "missing parsed details"):
                subject.build(*args)

    def test_native_drift_refused_before_output_creation(self):
        with tempfile.TemporaryDirectory() as directory:
            args = self.fixture(directory)
            native = args[0] / "decompiled/tk2dSpriteAnimator.cs"
            (args[2] / "inputs.json").write_text(json.dumps({"files": [
                {"path": str(native), "role": "reused_decompilation", "sha256": "0" * 64}]}))
            with self.assertRaisesRegex(ValueError, "Native input drift"):
                subject.build(*args)
            self.assertFalse(args[4].exists())


if __name__ == "__main__":
    unittest.main()
