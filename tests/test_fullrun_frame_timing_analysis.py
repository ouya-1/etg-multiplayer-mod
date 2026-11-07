"""FullRun失败和帧分母的合成验证，不启动游戏。"""

import csv
import importlib.util
import json
from pathlib import Path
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


if __name__ == "__main__":
    unittest.main()
