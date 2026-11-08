import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("component_net", ROOT / "tools/analyze_component_net.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class ComponentNetTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-component-")
        self.addCleanup(self.temporary.cleanup)
        self.source = Path(self.temporary.name)
        self.status = {"status": "RECORDED", "firstFrame": 101, "frames": 3120,
            "clockFrequency": 1000000, "groups": ANALYSIS.GROUPS,
            "classifiedOther": 20, "classifiedQuarantine": 4, "classifiedReplica": 3}
        self.write_json("component-net-status.json", self.status)
        self.write_json("frame-timing-pair.json", {"status": "RECORDED", "role": "B", "firstFrame": 101,
            "lastFrame": 3220, "frames": 3120})
        self.rows = [{"frame": frame, "group": group, "calls": 0, "signedBytes": 0, "positiveBytes": 0,
            "negativeCalls": 0, "ticks": 0, "maxTicks": 0, "gcCalls": 0, "faults": 0}
            for frame in range(101, 3221) for group in range(6)]
        self.rows[120 * 6 + 1].update(calls=2, signedBytes=4096, positiveBytes=8192,
            negativeCalls=1, ticks=2000, maxTicks=1500, gcCalls=1)
        self.write_rows()

    def write_json(self, name, value):
        (self.source / name).write_text(json.dumps(value), encoding="utf-8")

    def write_rows(self):
        with (self.source / "component-net.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=list(self.rows[0]), delimiter="\t")
            writer.writeheader()
            writer.writerows(self.rows)

    def test_positive_signed_calls_and_windows_have_separate_denominators(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        group = result["groups"][1]
        self.assertEqual(result["retainedFrames"], 3000)
        self.assertEqual(group["positiveNetUsedBytes"], 8192)
        self.assertEqual(group["signedNetUsedBytes"], 4096)
        self.assertEqual(group["positiveNetUsedKiBPerCall"], 4)
        self.assertAlmostEqual(group["positiveNetUsedKiBPerFrame"], 8 / 3000)
        self.assertEqual(group["negativeCalls"], 1)
        self.assertEqual(group["gcCounterChangedCalls"], 1)
        self.assertEqual(len(group["windows600Frames"]), 5)
        self.assertEqual(group["windows600Frames"][0]["positiveNetUsedBytes"], 8192)
        self.assertEqual(sum(row["positiveNetUsedBytes"] for row in group["windows600Frames"]), 8192)

    def test_warmup_is_not_included(self):
        self.rows[1].update(calls=1, signedBytes=4096, positiveBytes=4096)
        self.write_rows()
        self.assertEqual(ANALYSIS.analyze_role(self.source, "B")["groups"][1]["calls"], 2)

    def test_signed_calls_and_wall_close_over_all_windows(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        for group in result["groups"]:
            self.assertEqual(sum(row["signedNetUsedBytes"] for row in group["windows600Frames"]), group["signedNetUsedBytes"])
            self.assertEqual(sum(row["calls"] for row in group["windows600Frames"]), group["calls"])
            self.assertAlmostEqual(sum(row["totalWallMs"] for row in group["windows600Frames"]), group["totalWallMs"])

    def test_receipt_end_frame_must_match_the_recorded_contract(self):
        self.write_json("frame-timing-pair.json", {"status": "RECORDED", "role": "B", "firstFrame": 101,
            "lastFrame": 3221, "frames": 3120})
        with self.assertRaisesRegex(ValueError, "component-window-contract"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_unclassified_calls_remain_missing_classification(self):
        self.rows[120 * 6 + 3]["calls"] = 1
        self.write_rows()
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertTrue(result["classificationCoverage"].startswith("UNCOVERED"))

    def test_meduzi_mode_has_separate_method_labels_not_animator_classification(self):
        self.status.update(mode="meduzi", groups=ANALYSIS.MEDUZI_GROUPS)
        self.write_json("component-net-status.json", self.status)
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual([group["name"] for group in result["groups"]], ANALYSIS.MEDUZI_GROUPS)
        self.assertEqual(result["mode"], "meduzi")
        self.assertEqual(result["classificationCoverage"], "NOT_APPLICABLE(meduzi-method-groups)")
        self.assertEqual(result["groups"][1]["positiveNetUsedBytes"], 8192)
        self.assertNotIn("totalPositiveNetUsedBytes", result)

    def test_meduzi_arm_is_default_off_and_selects_the_four_argument_body_log(self):
        text = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        arm = text.split("public static class RealPlayComponentNet", 1)[1]
        self.assertLess(arm.index('"ETGM_NATIVE_MEDUZI_NET"'), arm.index("new FrameBucket["))
        self.assertIn('GetNestedType("MeduziAnimationSample", BindingFlags.NonPublic), typeof(bool)', arm)
        self.assertIn('msg.StartsWith("meduzi", StringComparison.Ordinal)', arm)
        self.assertIn('"TryApplyMeduziAnimation", "TraceMeduziUnityPose", "LogMeduziBodyFrame", "TickMeduziAnimations", "LogBoth"', arm)

    def test_missing_frame_bucket_is_not_zero(self):
        self.rows.pop()
        self.write_rows()
        with self.assertRaisesRegex(ValueError, "component-frame-buckets"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_fault_and_invalid_counter_are_distinguished(self):
        self.rows[120 * 6 + 1]["faults"] = 1
        self.write_rows()
        self.assertEqual(ANALYSIS.analyze_role(self.source, "B")["status"], "UNCOVERED(component-faults)")
        self.rows[120 * 6 + 1]["faults"] = 3
        self.write_rows()
        with self.assertRaisesRegex(ValueError, "component-bucket-counters"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_zero_calls_are_not_zero_allocation_evidence(self):
        group = ANALYSIS.analyze_role(self.source, "B")["groups"][2]
        self.assertEqual(group["calls"], 0)
        self.assertIsNone(group["positiveNetUsedKiBPerCall"])
        self.assertIsNone(group["meanWallMsPerCall"])

    def test_arm_is_default_off_and_records_no_per_call_io_or_new_arrays(self):
        native = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        arm = native.split("public static class RealPlayComponentNet", 1)[1]
        self.assertLess(arm.index('"ETGM_NATIVE_COMPONENT_NET"'), arm.index("new FrameBucket["))
        hot = arm.split("private static void SpanBegin", 1)[1].split("public static void Close()", 1)[0]
        for forbidden in ("WriteLine", "FindObjectsOfType", "GetComponentsInChildren", "new byte[", "new long[", "GC.Collect("):
            self.assertNotIn(forbidden, hot)
        self.assertIn("return __exception;", hot)
        self.assertIn('typeof(tk2dSpriteAnimator), "LateUpdate"', arm)
        pair = (ROOT / "tests/RealPlayFrameTimingPair.cs").read_text(encoding="utf-8-sig")
        self.assertLess(pair.index("RealPlayNativeGc.Close();"), pair.index("RealPlayComponentNet.Close();"))


if __name__ == "__main__":
    unittest.main()
