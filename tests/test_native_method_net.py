"""Synthetic method-span arithmetic and inclusive-denominator tests."""

import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("method_net", ROOT / "tools/analyze_native_method_net.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class NativeMethodNetTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-method-net-")
        self.addCleanup(self.temporary.cleanup)
        self.source = Path(self.temporary.name)
        self.status = {"status": "RECORDED", "methodNetRequested": True, "methodSpans": 3,
                       "methodSpansWritten": 3, "clockFrequency": 1000000, "gcEvents": 2, "gcWritten": 2}
        self.write_json("native-gc-status.json", self.status)
        self.write_json("frame-timing-pair.json", {"status": "RECORDED", "role": "B",
            "frames": 3120, "firstFrame": 101, "lastFrame": 3220})
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 3, 220, 1, 0],
                          [1100, 1110, 2110, 2120, 14096, 18192, 3, 221, 1, 0],
                          [2200, 2210, 4210, 4220, 18192, 8192, 3, 222, 1, 1]])
        with (self.source / "native-gc-events.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream, delimiter="\t")
            writer.writerow("index ticks kind generation thread activeScopes".split())
            writer.writerows([[0, 2300, 0, 0, 1, 8], [1, 4100, 5, 0, 1, 8]])

    def write_json(self, name, data):
        (self.source / name).write_text(json.dumps(data), encoding="utf-8")

    def write_spans(self, rows):
        with (self.source / "native-method-net.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream, delimiter="\t")
            writer.writerow("sampleStartTicks startTicks endTicks sampleEndTicks usedStart usedEnd scope frame thread fault".split())
            writer.writerows(rows)

    def test_retained_signed_positive_and_calls_have_distinct_denominators(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        row = result["methods"][3]
        self.assertEqual(result["retainedFrames"], 3000)
        self.assertEqual((row["calls"], row["recordingCalls"]), (2, 3))
        self.assertEqual(row["signedNetUsedBytes"], -5904)
        self.assertEqual(row["positiveNetUsedBytes"], 4096)
        self.assertEqual(row["positiveNetKiBPerCall"], 2)
        self.assertAlmostEqual(row["positiveNetKiBPerFrame"], 4 / 3000)
        self.assertEqual((row["negativeCalls"], row["faultCalls"], row["collectorOverlapCalls"]), (1, 1, 1))
        self.assertAlmostEqual(row["heapReadBracketMs"], .04)

    def test_host_empty_client_method_is_zero_calls_not_an_invented_sample(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["methods"][5]["calls"], 0)
        self.assertEqual(result["methods"][5]["maxMs"], 0)

    def test_span_truncation_is_uncovered(self):
        self.status["methodSpans"] = 4
        self.write_json("native-gc-status.json", self.status)
        with self.assertRaisesRegex(ValueError, "span-truncation"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_bad_clock_is_rejected(self):
        self.write_spans([[10, 20, 15, 30, 100, 200, 3, 221, 1, 0]] * 3)
        with self.assertRaisesRegex(ValueError, "span-clock"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_disabled_trace_is_missing_not_zero_allocations(self):
        self.status["methodNetRequested"] = False
        self.write_json("native-gc-status.json", self.status)
        self.assertEqual(ANALYSIS.analyze_role(self.source, "B")["status"], "UNCOVERED(native-method-net-not-recorded)")

    def test_wrong_role_window_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "native-method-window"):
            ANALYSIS.analyze_role(self.source, "A")

    def test_incomplete_gc_events_do_not_imply_zero_overlap(self):
        self.status["gcEvents"] = 3
        self.write_json("native-gc-status.json", self.status)
        with self.assertRaisesRegex(ValueError, "native-method-gc-events"):
            ANALYSIS.analyze_role(self.source, "B")


if __name__ == "__main__":
    unittest.main()
