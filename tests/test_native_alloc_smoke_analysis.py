import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("alloc_smoke", ROOT / "tools/analyze_native_alloc_smoke.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class AllocationSmokeAnalysisTests(unittest.TestCase):
    def analyze(self, phases, **updates):
        with tempfile.TemporaryDirectory(prefix="etgm695-alloc-smoke-test-") as temporary:
            directory = Path(temporary)
            receipt = {"status": "RECORDED", "afterFixedWindow": True, "sampleCapacity": 64,
                "sampleRows": len(phases), "mainCount": len(phases), "mainLogicalBytes": sum(size for phase, size in phases),
                "otherCount": 0, "otherLogicalBytes": 0, "nativeLogicalSizes": [48, 4128]}
            receipt.update(flagsBefore=0, flagsDuring=128, flagsAfter=0)
            receipt.update(updates)
            (directory / "native-alloc-smoke.json").write_text(json.dumps(receipt), encoding="utf-8")
            (directory / "native-alloc-smoke.tsv").write_text("phase\tlogicalSize\n"
                + "".join(f"{phase}\t{size}\n" for phase, size in phases), encoding="utf-8")
            return ANALYSIS.analyze_role(directory)

    def test_all_four_known_arrays_observed(self):
        result = self.analyze([(1, 48), (2, 4128), (3, 48), (4, 4128)])
        self.assertEqual(result["status"], "OBSERVED(known-array-callback-mechanism)")
        self.assertTrue(result["managedKnownArraysObserved"])
        self.assertTrue(result["nativeKnownArraysObserved"])

    def test_native_only_does_not_claim_managed_allocation_coverage(self):
        result = self.analyze([(3, 48), (4, 4128)])
        self.assertEqual(result["status"], "UNCOVERED")
        self.assertFalse(result["managedKnownArraysObserved"])
        self.assertTrue(result["nativeKnownArraysObserved"])

    def test_silent_callback_does_not_mean_zero_allocations(self):
        result = self.analyze([])
        self.assertEqual(result["status"], "UNCOVERED")
        self.assertFalse(result["managedKnownArraysObserved"])
        self.assertFalse(result["nativeKnownArraysObserved"])

    def test_mismatched_rows_are_uncovered(self):
        with self.assertRaisesRegex(ValueError, "allocation-smoke-recording"):
            self.analyze([(3, 48)], sampleRows=2)

    def test_array_size_difference_must_match_known_lengths(self):
        with self.assertRaisesRegex(ValueError, "allocation-smoke-native-array-size"):
            self.analyze([], nativeLogicalSizes=[48, 4000])

    def test_truncated_callback_rows_cannot_pass_mechanism(self):
        result = self.analyze([(1, 48), (2, 4128), (3, 48), (4, 4128)] + [(4, 16)] * 60,
            sampleRows=65, mainCount=65)
        self.assertEqual(result["status"], "UNCOVERED")
        self.assertEqual(result["writtenRows"], 64)
        self.assertEqual(result["droppedRows"], 1)

    def test_missing_flag_is_not_fabricated_for_old_smoke(self):
        result = self.analyze([(1, 48), (2, 4128), (3, 48), (4, 4128)], flagsDuring=None)
        self.assertIn("UNCOVERED(allocation-event-flag)", result["reasons"])

    def test_disabled_flag_is_distinct_from_callback_silence(self):
        result = self.analyze([], flagsDuring=0)
        self.assertIn("UNCOVERED(allocation-event-flag-not-enabled)", result["reasons"])

    def test_global_preexisting_allocation_flag_is_uncovered(self):
        result = self.analyze([(1, 48), (2, 4128), (3, 48), (4, 4128)], flagsBefore=128, flagsAfter=128)
        self.assertIn("UNCOVERED(allocation-event-preexisting)", result["reasons"])

    def test_global_event_mask_must_return_to_observed_before_value(self):
        result = self.analyze([], flagsBefore=256, flagsDuring=384, flagsAfter=0)
        self.assertIn("UNCOVERED(allocation-event-mask-not-restored)", result["reasons"])


if __name__ == "__main__":
    unittest.main()
