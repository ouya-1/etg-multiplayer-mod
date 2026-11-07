"""首层双端固定窗口的合成输入测试，不是原生验收。"""

import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("pair_analysis", ROOT / "tools/analyze_frame_timing_pair.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class FrameTimingPairAnalysisTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-pair-analysis-")
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        self.write_json("result.json", {"status": "RECORDED", "frameTimingPair": True, "productAcceptance": False,
            "roles": ["A", "B"], "pairFrames": 3120, "pairFrameRate": 60,
            "recoveryTraceRequested": False, "captureEnv": {"ETGM_PHASE_TRACE": "1"}})
        self.write_json("process-finalization.json", {"failures": []})
        for role in ("A", "B"):
            (self.directory / role).mkdir()
            state = {field: 0 for field in ANALYSIS.STATE_FIELDS}
            state.update(isClient=role == "B", sessionStarted=True, loading=False, foyer=False,
                inputOverridden=False, frame=100, floor=1, scene="tt_castle", room="Gungeon Entrance",
                character="Pilot", targetFrameRate=60, vSyncCount=0, observedUtc="2026-11-07T12:00:00Z", health=3)
            self.write_json(f"{role}/frame-timing-pair-start.json", state)
            self.write_json(f"{role}/frame-timing-pair-end.json", dict(state, frame=3221))
            self.write_json(f"{role}/frame-timing-pair.json", {"status": "RECORDED", "role": role,
                "productAcceptance": False, "frames": 3120, "firstFrame": 101, "lastFrame": 3220})
            with (self.directory / role / "frame-times.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.FRAME_COLUMNS)
                for frame in range(100, 3222):
                    milliseconds = 999 if frame < 221 or frame == 3221 else 100.001 if frame == 222 else 100 if frame == 223 else 50 if frame == 224 else 16
                    collected = int(frame >= 222)
                    writer.writerow([frame / 60, milliseconds, frame, False, "utc", "clock",
                        collected, collected, collected, 2000 if frame < 222 else 1000, 8192])

    def write_json(self, name, value):
        (self.directory / name).write_text(json.dumps(value), encoding="utf-8")

    def change_json(self, name, **changes):
        value = json.loads((self.directory / name).read_text())
        value.update(changes)
        self.write_json(name, value)

    def test_exact_window_warmup_thresholds_and_signed_heap(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertFalse(result["productAcceptance"])
        self.assertFalse(result["observer"]["recoveryTrace"])
        self.assertTrue(result["observer"]["phaseTrace"])
        for role in result["roles"].values():
            self.assertEqual(role["analyzedFrames"], 3000)
            self.assertEqual(role["frameMs"]["max"], 100.001)
            self.assertEqual((role["over50"], role["over100"]), (2, 1))
            self.assertEqual(role["gcDeltas"], [1, 1, 1])
            self.assertEqual(role["netHeapBytes"], -1000)
            self.assertEqual(role["longFrames"][0]["gcDelta"], [1, 1, 1])
            self.assertEqual(role["longFrames"][0]["usedHeapStartBytes"], 2000)
            self.assertEqual(role["longFrames"][0]["usedHeapEndBytes"], 1000)
            self.assertEqual(role["absoluteHeapBytes"]["capacityMin"], 8192)

    def test_missing_boundary_is_not_reconstructed(self):
        (self.directory / "B/frame-timing-pair-start.json").unlink()
        with self.assertRaises(FileNotFoundError):
            ANALYSIS.analyze(self.directory)

    def test_wrong_client_state(self):
        self.change_json("B/frame-timing-pair-start.json", isClient=False)
        with self.assertRaisesRegex(ValueError, "product-role-or-floor"):
            ANALYSIS.analyze(self.directory)

    def test_changed_camera(self):
        self.change_json("B/frame-timing-pair-end.json", cameraX=1)
        with self.assertRaisesRegex(ValueError, "changed-scenario"):
            ANALYSIS.analyze(self.directory)

    def test_different_peer_scenes(self):
        for boundary in ("start", "end"):
            self.change_json(f"B/frame-timing-pair-{boundary}.json", room="Other room")
        with self.assertRaisesRegex(ValueError, "different-peer-scenarios"):
            ANALYSIS.analyze(self.directory)

    def test_short_table(self):
        source = self.directory / "B/frame-times.tsv"
        rows = source.read_text().splitlines()
        source.write_text("\n".join(rows[:-2]) + "\n")
        with self.assertRaisesRegex(ValueError, "nonconsecutive-or-short-window"):
            ANALYSIS.analyze(self.directory)

    def test_overwritten_vsync(self):
        self.change_json("A/frame-timing-pair-start.json", vSyncCount=1)
        with self.assertRaisesRegex(ValueError, "frame-rate-contract"):
            ANALYSIS.analyze(self.directory)

    def test_failed_recording(self):
        self.change_json("result.json", status="FAIL")
        with self.assertRaisesRegex(ValueError, "pair-recording-status"):
            ANALYSIS.analyze(self.directory)

    def add_combat_load(self, dead_from=None, no_actors=False):
        self.change_json("result.json", pairScenario="Combat")
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", scenario="Combat")
            self.change_json(f"{role}/frame-timing-pair-end.json", playerX=5, cameraX=5, health=2)
            with (self.directory / role / "pair-combat-load.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.COMBAT_COLUMNS)
                for frame in range(101, 3221):
                    dead = dead_from is not None and frame >= dead_from
                    writer.writerow([frame, role == "B", True, False, True, False, dead, dead, 0 if dead else 2,
                        0 if no_actors else 2, 2 if role == "A" else 0, frame % 10])

    def test_natural_combat_camera_moves_and_absolute_heap_is_not_live_set(self):
        self.add_combat_load()
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["pairScenario"], "Combat")
        self.assertEqual(result["roles"]["B"]["combatLoad"]["nativeAiEnabledMax"], 0)
        self.assertEqual(result["roles"]["A"]["combatLoad"]["initialActorsAliveMin"], 2)
        self.assertEqual(result["roles"]["B"]["over100"], 1)

    def test_combat_death_keeps_fixed_denominator_but_not_valid_nonreproduction(self):
        self.add_combat_load(dead_from=222)
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "UNCOVERED(combat-load-or-life)")
        self.assertEqual(result["roles"]["B"]["analyzedFrames"], 3000)
        self.assertEqual(result["roles"]["B"]["combatLoad"]["firstDeathOrGhostFrame"], 222)

    def test_empty_combat_cannot_be_idle_baseline(self):
        self.add_combat_load(no_actors=True)
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "UNCOVERED(combat-load-or-life)")
        self.assertEqual(result["roles"]["A"]["combatLoad"]["invalidFrames"], 3000)

    def test_missing_combat_load_is_not_synthesized(self):
        self.add_combat_load()
        (self.directory / "B/pair-combat-load.tsv").unlink()
        with self.assertRaises(FileNotFoundError):
            ANALYSIS.analyze(self.directory)


if __name__ == "__main__":
    unittest.main()
