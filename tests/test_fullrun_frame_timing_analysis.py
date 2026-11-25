"""FullRun失败和帧分母的合成验证，不启动游戏。"""

import csv
import importlib.util
import json
from pathlib import Path
import shutil
import tempfile
import unittest


TOOLS = Path(__file__).resolve().parents[1] / "tools"
SPEC = importlib.util.spec_from_file_location("fullrun_analysis", TOOLS / "analyze_fullrun_frame_timing.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class FullrunTimingTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-fullrun-analysis-")
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        self.write_json("result.json", {"fullRun": True, "floorCount": 5, "status": "FAIL", "failure": "test route missing", "roles": ["A", "B"]})
        self.write_json("process-finalization.json", {"failures": []})
        for role in ("A", "B"):
            source = self.directory / role
            source.mkdir()
            self.write_json(f"{role}/frame-times-status.json", {"rows": 3400, "closeReason": "probe-close" if role == "A" else "heartbeat"})
            (source / "realplay.log").write_text("0.00 FLOOR 1 ABCD\t23\ttt_castle\tshape\n33.00 WAIT native floor 2\n33.50 FLOOR 2 DCBA\t23\ttt5\tshape\n", encoding="utf-8")
            (source / "route-stages.tsv").write_text("role\tworld\tscene\tstatus\n" + role + "\t1\ttt_castle\tPASS\n" + role + "\t2\ttt5\tFAIL\n", encoding="utf-8")
            with (source / "frame-times.tsv").open("w", encoding="utf-8", newline="") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.FRAME_COLUMNS)
                for frame in range(1, 3401):
                    milliseconds = 101 if frame == 140 else 100 if frame == 141 else 50 if frame == 142 else 16
                    writer.writerow([frame / 100, milliseconds, frame, frame == 3350, "utc", "clock", int(frame >= 140),
                        int(frame >= 140), int(frame >= 140), 2000 if frame < 140 else 1000, 8192])

    def write_json(self, name, value):
        (self.directory / name).write_text(json.dumps(value), encoding="utf-8")

    def test_failed_run_retains_fixed_window_and_strict_thresholds(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["runtimeStatus"], "FAIL")
        self.assertFalse(result["productAcceptance"])
        for role in result["roles"].values():
            window = role["floors"]["1"]["firstFixedWindow"]
            self.assertEqual(window["windowFrames"], 3120)
            self.assertEqual(window["analysis"]["frames"], 3000)
            self.assertEqual((window["analysis"]["over50"], window["analysis"]["over100"]), (2, 1))
            self.assertEqual(window["analysis"]["over100Samples"][0]["netUsedBytes"], -1000)
            self.assertEqual(window["analysis"]["over100Samples"][0]["gcDelta"], [1, 1, 1])

    def test_short_second_floor_is_not_padded_and_third_not_reached(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["roles"]["A"]["floors"]["2"]["firstFixedWindow"]["status"], "UNCOVERED(short-consecutive-window)")
        self.assertEqual(result["roles"]["A"]["floors"]["3"]["status"], "UNCOVERED(no-native-floor-ready)")

    def test_unclosed_client_prefix_remains_missing_tail(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["roles"]["A"]["closure"], "OBSERVED(closed)")
        self.assertEqual(result["roles"]["B"]["closure"], "UNCOVERED(unclosed-tail-only-flushed-prefix)")

    def test_loading_and_startup_denominators_are_not_floor_game(self):
        role = ANALYSIS.analyze(self.directory)["roles"]["A"]
        self.assertEqual(role["rawRuntimeIncludingStartup"]["frames"], 3400)
        self.assertEqual(role["loadingAtRowEndpoint"]["frames"], 1)
        self.assertEqual(role["nonloadingAtRowEndpointIncludingStartup"]["frames"], 3399)
        self.assertLess(role["floors"]["1"]["readySpanNonloading"]["frames"], 3400)

    def test_gc_below_threshold_is_counted_and_rate_uses_observed_seconds(self):
        samples = []
        for frame in range(1, 8):
            counter = int(frame >= 3) + int(frame >= 6)
            row = {"frame": str(frame), "seconds": str(frame * .02), "deltaMs": "20", "loading": "False",
                "gc0": str(counter), "gc1": str(counter), "gc2": str(counter),
                "heapBytes": str(1000 + frame * 10), "heapSizeBytes": "8192"}
            samples.append((samples[-1][1] if samples else None, row))
        result = ANALYSIS.summarize(samples)
        self.assertEqual(result["over100"], 0)
        events = result["gc0Events"]
        self.assertEqual(events["eventRows"], 2)
        self.assertAlmostEqual(events["eventsPerMinute"], 2 * 60 / .14)
        self.assertEqual(events["intervalFrames"]["p50"], 3)
        self.assertAlmostEqual(events["intervalSeconds"]["p50"], .06)
        self.assertEqual(events["netUsedGrowthBytesPerFrame"]["p50"], 10)

    def test_gc_intervals_do_not_bridge_missing_or_loading_frames(self):
        rows = []
        for frame in range(1, 8):
            row = {"frame": str(frame), "seconds": str(frame * .02), "deltaMs": "20", "loading": str(frame == 4),
                "gc0": str(int(frame >= 3) + int(frame >= 6)), "gc1": "0", "gc2": "0", "heapBytes": "1000", "heapSizeBytes": "8192"}
            rows.append(row)
        samples = list(zip(rows[:-1], rows[1:]))
        for selected in (samples, [sample for sample in samples if int(sample[1]["frame"]) != 4],
                [sample for sample in samples if sample[0]["loading"] == sample[1]["loading"] == "False"]):
            events = ANALYSIS.summarize(selected)["gc0Events"]
            self.assertEqual(events["eventRows"], 2)
            self.assertEqual(events["intervalFrames"]["count"], 0)

    def test_multiple_collections_in_one_row_are_not_fabricated_as_events(self):
        previous = {"frame": "1", "seconds": "0", "deltaMs": "20", "loading": "False",
            "gc0": "0", "gc1": "0", "gc2": "0", "heapBytes": "2000", "heapSizeBytes": "8192"}
        current = {**previous, "frame": "2", "seconds": ".02", "gc0": "2", "heapBytes": "1000"}
        events = ANALYSIS.summarize([(previous, current)])["gc0Events"]
        self.assertEqual((events["eventRows"], events["counterIncrements"]), (1, 2))
        self.assertAlmostEqual(events["eventsPerMinute"], 2 * 60 / .02)
        self.assertEqual(events["intervalSeconds"]["count"], 0)

    def test_multiple_collections_reach_fullrun_and_reference_statistics(self):
        for role in ("A", "B"):
            path = self.directory / role / "frame-times.tsv"
            with path.open(encoding="utf-8", newline="") as stream:
                rows = list(csv.DictReader(stream, delimiter="\t"))
            for row in rows:
                row["gc0"] = str(int(row["gc0"]) * 3)
            with path.open("w", encoding="utf-8", newline="") as stream:
                writer = csv.DictWriter(stream, fieldnames=ANALYSIS.FRAME_COLUMNS, delimiter="\t")
                writer.writeheader()
                writer.writerows(rows)
        result = ANALYSIS.analyze(self.directory, self.directory)
        for role in result["roles"].values():
            summaries = [role["rawRuntimeIncludingStartup"], role["nonloadingAtRowEndpointIncludingStartup"],
                role["floors"]["1"]["readySpanNonloading"], role["floors"]["1"]["firstFixedWindow"]["analysis"]]
            for summary in summaries:
                with self.subTest(frames=summary["frames"]):
                    events = summary["gc0Events"]
                    self.assertEqual((events["eventRows"], events["counterIncrements"]), (1, 3))
                    self.assertAlmostEqual(events["eventsPerMinute"], 3 * 60 / summary["observedSeconds"])
                    self.assertEqual(events["intervalSeconds"]["count"], 0)
            loading = role["loadingAtRowEndpoint"]["gc0Events"]
            self.assertEqual((loading["eventRows"], loading["counterIncrements"], loading["eventsPerMinute"]), (0, 0, 0))
        for comparison in result["referenceComparison"]["firstFloorCommonPrefixes"].values():
            for name in ("current", "reference"):
                summary = comparison[name]
                self.assertEqual(summary["gc0Events"]["counterIncrements"], 3)
                self.assertAlmostEqual(summary["gc0Events"]["eventsPerMinute"], 3 * 60 / summary["observedSeconds"])

    def test_reference_common_prefix_uses_shortest_floor_boundary(self):
        with tempfile.TemporaryDirectory(prefix="etgm695-fullrun-reference-") as temporary:
            reference = Path(temporary)
            shutil.copytree(self.directory, reference, dirs_exist_ok=True)
            for role in ("A", "B"):
                path = reference / role / "realplay.log"
                path.write_text(path.read_text(encoding="utf-8").replace("33.00 WAIT", "32.00 WAIT"), encoding="utf-8")
            result = ANALYSIS.analyze(self.directory, reference)
            for role in result["referenceComparison"]["firstFloorCommonPrefixes"].values():
                self.assertEqual(role["commonElapsedSeconds"], 32)
                self.assertEqual(role["current"]["frames"], role["reference"]["frames"])
                self.assertEqual(role["current"]["gc0Events"]["eventRows"], 1)
                self.assertEqual(role["current"]["excludedRowsWithLoadingEndpoint"], 0)
                self.assertEqual(role["current"]["selectedNonloadingSegments"], 1)
                self.assertLess(role["current"]["lastFrame"], 3200)


if __name__ == "__main__":
    unittest.main()
