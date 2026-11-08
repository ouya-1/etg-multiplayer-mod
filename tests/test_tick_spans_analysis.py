import csv
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
SPEC = importlib.util.spec_from_file_location("tick_spans", ROOT / "tools/analyze_tick_spans.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class TickSpanTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-tickspans-")
        self.addCleanup(self.temporary.cleanup)
        self.source = Path(self.temporary.name)
        self.names = [f"world:{group}" for group in range(18)] + [f"tail:{group}" for group in range(21)]
        self.status = {"status": "RECORDED", "firstFrame": 1, "frames": 720, "clockFrequency": 1000000,
            "spans": 720 * 39, "groups": self.names, "dropped": 0, "offThread": 0}
        self.receipt = {"status": "RECORDED", "role": "B", "firstFrame": 1, "lastFrame": 720, "frames": 720}
        self.native = {"status": "OBSERVED", "firstFrame": 121, "lastFrame": 720, "updatePhasesRequested": True,
            "nonGcTiming": {"tailFrames": []}}
        self.rows = [{"frame": frame, "group": group, "startTicks": frame * 100000 + group * 100,
            "endTicks": frame * 100000 + group * 100 + 50, "usedStart": 10000, "usedEnd": 10000,
            "gc0Start": 1, "gc0End": 1} for frame in range(1, 721) for group in range(39)]
        self.write()

    def write(self):
        for filename, payload in (("tick-spans-status.json", self.status), ("frame-timing-pair.json", self.receipt)):
            (self.source / filename).write_text(json.dumps(payload), encoding="utf-8")
        with (self.source / "tick-spans.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=ANALYSIS.COLUMNS, delimiter="\t")
            writer.writeheader()
            writer.writerows(self.rows)

    def test_full_coverage_warmup_and_separate_positive_negative(self):
        self.rows[0]["usedEnd"] = 900000
        self.rows[120 * 39]["usedEnd"] = 18192
        self.rows[121 * 39]["usedEnd"] = 5904
        self.write()
        result = ANALYSIS.analyze_role(self.source, "B", self.native)
        self.assertEqual(result["status"], "OBSERVED(tick-wrapper-spans)")
        group = result["groups"][0]
        self.assertEqual(group["calls"], 600)
        self.assertEqual(group["positiveNetUsedBytes"], 8192)
        self.assertEqual(group["signedNetUsedBytes"], 4096)
        self.assertEqual(group["negativeCalls"], 1)
        self.assertAlmostEqual(group["meanWallMsPerCall"], .05)

    def test_missing_and_duplicate_stay_uncovered(self):
        self.rows.pop()
        self.rows.append(dict(self.rows[-1]))
        self.write()
        result = ANALYSIS.analyze_role(self.source, "B", self.native)
        self.assertEqual(result["status"], "UNCOVERED(tick-span-coverage)")
        self.assertEqual(result["missing"][-1], {"frame": 720, "groups": [38]})
        self.assertEqual(result["duplicates"][-1], {"frame": 720, "groups": [37]})

    def test_native_phase_window_is_required(self):
        self.native["updatePhasesRequested"] = False
        with self.assertRaisesRegex(ValueError, "tick-span-native-window"):
            ANALYSIS.analyze_role(self.source, "B", self.native)

    def test_dropped_and_off_thread_are_uncovered(self):
        self.status.update(dropped=1, offThread=1)
        self.write()
        result = ANALYSIS.analyze_role(self.source, "B", self.native)
        self.assertEqual(result["status"], "UNCOVERED(tick-span-coverage)")
        self.assertEqual(result["dropped"], 1)
        self.assertEqual(result["offThread"], 1)

    def test_wrong_row_count_or_reversed_ticks_are_not_zero_work(self):
        self.status["spans"] -= 1
        self.write()
        with self.assertRaisesRegex(ValueError, "tick-span-row-count"):
            ANALYSIS.analyze_role(self.source, "B", self.native)
        self.status["spans"] += 1
        self.rows[-1]["endTicks"] = self.rows[-1]["startTicks"] - 1
        self.write()
        with self.assertRaisesRegex(ValueError, "tick-span-values"):
            ANALYSIS.analyze_role(self.source, "B", self.native)

    def test_absolute_containment_keeps_ui_before_tail_boundary(self):
        self.native["nonGcTiming"]["tailFrames"] = [{"frame": 121, "wallMs": 30,
            "updatePhaseMs": {"world": 3, "tail": 4}}]
        base = 121 * 100000
        self.native["tickSpanPhaseSegments"] = {"121": [
            {"fromTicks": base, "toTicks": base + 1800, "updatePhase": "world"},
            {"fromTicks": base + 1800, "toTicks": base + 2300, "updatePhase": "ui"},
            {"fromTicks": base + 2300, "toTicks": base + 3900, "updatePhase": "tail"}]}
        result = ANALYSIS.analyze_role(self.source, "B", self.native)
        spans = result["nonGcTails"][0]["containedTickSpans"]
        self.assertEqual(len(spans), 39)
        self.assertEqual(spans[18]["name"], "tail:0")
        self.assertEqual(spans[-1]["name"], "tail:20")
        self.native["tickSpanPhaseSegments"]["121"][2]["toTicks"] = base + 3800
        self.assertEqual(len(ANALYSIS.analyze_role(self.source, "B", self.native)["nonGcTails"][0]["containedTickSpans"]), 38)

    def test_phase_mapping_uses_actual_adjacent_boundary_scopes(self):
        segments = ANALYSIS.phase_segments([{"scope": 25, "ticks": 100}, {"scope": 26, "ticks": 200},
            {"scope": 27, "ticks": 210}, {"scope": 28, "ticks": 300}, {"scope": 29, "ticks": 310}, {"scope": 30, "ticks": 400}])
        self.assertEqual([segment["updatePhase"] for segment in segments], ["world", "profileMarkWorld", "ui", "profileMarkUi", "tail"])

    def test_default_off_wrapper_hooks_and_no_hot_io(self):
        text = (ROOT / "tests/RealPlayTickSpans.cs").read_text(encoding="utf-8-sig")
        self.assertLess(text.index('"ETGM_NATIVE_TICK_SPANS"'), text.index("new TickSpan["))
        self.assertIn('typeof(long).MakeByRefType()', text)
        self.assertIn('if (slot >= 14 && slot < 35)', text)
        self.assertIn('Array.Copy(worldNames, 0, names, 0, 18)', text)
        runner = (ROOT / "tests/run_real_play_probe.ps1").read_text(encoding="utf-8-sig")
        self.assertIn("'RealPlayTickSpans.cs',", runner)
        self.assertIn("(Join-Path $inputs 'RealPlayTickSpans.cs')", runner)
        hot = text.split("private static TickSpan Start()", 1)[1].split("public static void Close()", 1)[0]
        for forbidden in ("WriteLine", "GC.Collect(", "new byte[", "FindObjectsOfType", "__result ="):
            self.assertNotIn(forbidden, hot)


if __name__ == "__main__":
    unittest.main()
