"""Synthetic inventory arithmetic and missing-root checks; not live memory acceptance."""

import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("native_heap", ROOT / "tools/analyze_native_heap.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class NativeHeapAnalysisTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-nativeheap-analysis-")
        self.addCleanup(self.temporary.cleanup)
        self.source = Path(self.temporary.name)
        (self.source / "native-heap-status.json").write_text(json.dumps({"status": "RECORDED",
            "scope": "static-root-reachable-subset-not-whole-heap", "afterFixedWindow": True}), encoding="utf-8")
        (self.source / "native-gc-status.json").write_text(json.dumps({"clockFrequency": 1000000}), encoding="utf-8")
        self.receipt = dict(beginTicks=100, endTicks=1100, usedBefore=20000, usedAfter=20000,
            capacityBefore=30000, capacityAfter=30000, objects=3, objectBytes=10000,
            droppedObjects=0, droppedClasses=0, worldRestarts=0, sentinelObjects=1)
        self.write_receipt()
        self.write_classes([["System", "Byte[]", "123", 2, 9000], ["", "HeapSentinel", "124", 1, 1000]])

    def write_receipt(self):
        with (self.source / "native-heap-types.tsv.status.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=self.receipt, delimiter="\t")
            writer.writeheader()
            writer.writerow(self.receipt)

    def write_classes(self, rows):
        with (self.source / "native-heap-types.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream, delimiter="\t")
            writer.writerow("namespace class classAddress objects objectBytes".split())
            writer.writerows(rows)

    def test_subset_summary_does_not_call_difference_fragmentation(self):
        result = ANALYSIS.analyze_role(self.source)
        self.assertEqual(result["status"], "OBSERVED(static-root-subset)")
        self.assertEqual(result["captureMs"], 1)
        self.assertEqual(result["unattributedDifferenceBytes"], 10000)
        self.assertEqual(result["topClasses"][0]["class"], "Byte[]")
        self.assertNotIn("classAddress", result["topClasses"][0])
        self.assertNotIn("fragmentationBytes", result)

    def test_missing_sentinel_is_uncovered(self):
        self.receipt["sentinelObjects"] = 0
        self.write_receipt()
        self.assertIn("sentinel-not-exactly-one", ANALYSIS.analyze_role(self.source)["status"])

    def test_name_totals_merge_generic_labels_without_duplicate_bytes(self):
        self.write_classes([["System", "Byte[]", "123", 1, 4000], ["System", "Byte[]", "125", 1, 5000],
                            ["", "HeapSentinel", "124", 1, 1000]])
        result = ANALYSIS.analyze_role(self.source)
        self.assertEqual(result["typeCount"], 3)
        self.assertEqual(result["topClassNames"][0]["objectBytes"], 9000)
        self.assertEqual(result["topClassNames"][0]["classVariants"], 2)

    def test_world_restart_and_truncation_are_not_complete_snapshots(self):
        self.receipt["worldRestarts"] = 1
        self.receipt["droppedObjects"] = 5
        self.write_receipt()
        result = ANALYSIS.analyze_role(self.source)
        self.assertIn("inventory-truncated", result["status"])
        self.assertIn("world-restarted", result["status"])

    def test_byte_sum_mismatch_is_rejected(self):
        self.write_classes([["System", "Byte[]", "123", 3, 11000]])
        with self.assertRaisesRegex(ValueError, "byte-sum"):
            ANALYSIS.analyze_role(self.source)

    def test_unavailable_api_is_not_zero_memory(self):
        (self.source / "native-heap-status.json").write_text(json.dumps({"status": "UNCOVERED(liveness-api)"}), encoding="utf-8")
        self.assertEqual(ANALYSIS.analyze_role(self.source), {"status": "UNCOVERED(liveness-api)"})

    def test_old_inventory_does_not_invent_gc_epoch(self):
        result = ANALYSIS.analyze_role(self.source)
        self.assertEqual(result["gcEpoch"]["status"], "UNCOVERED(inventory-gc-counters-not-recorded)")
        self.assertIsNone(result["gcEpoch"]["inventoryCallGc0Delta"])

    def write_gc_counters(self, counters):
        status = json.loads((self.source / "native-heap-status.json").read_text())
        status.update(zip(("gc0AtWindowClose", "gc0BeforeInventory", "gc0AfterInventory"), counters))
        (self.source / "native-heap-status.json").write_text(json.dumps(status), encoding="utf-8")

    def test_preparation_gc_is_separate_from_inventory_call(self):
        self.write_gc_counters([5, 6, 6])
        result = ANALYSIS.analyze_role(self.source)
        self.assertEqual(result["status"], "OBSERVED(static-root-subset)")
        self.assertEqual(result["gcEpoch"]["preparationGc0Delta"], 1)
        self.assertEqual(result["gcEpoch"]["inventoryCallGc0Delta"], 0)

    def test_gc_during_inventory_call_remains_uncovered(self):
        self.write_gc_counters([5, 5, 6])
        result = ANALYSIS.analyze_role(self.source)
        self.assertIn("inventory-gc-during-call", result["status"])
        self.assertEqual(result["gcEpoch"]["inventoryCallGc0Delta"], 1)

    def test_reversed_inventory_counters_are_invalid(self):
        self.write_gc_counters([6, 5, 6])
        with self.assertRaisesRegex(ValueError, "inventory-gc-counter-order"):
            ANALYSIS.analyze_role(self.source)

    def test_managed_counter_boundaries_surround_preparation_and_call(self):
        text = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        close = text.split("public static void Close()", 1)[1]
        self.assertLess(close.index("gcAtWindowClose ="), close.index("hooks.UnpatchSelf();"))
        self.assertLess(close.index("gcBeforeInventory ="), close.index("try { result = inventory("))
        self.assertLess(close.index("finally { sentinelHandle.Free();"), close.index("gcAfterInventory ="))


if __name__ == "__main__":
    unittest.main()
