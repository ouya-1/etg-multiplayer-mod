import importlib.util
from pathlib import Path
import struct
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("root_paths", ROOT / "tools/analyze_heap_root_paths.py")
PATHS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(PATHS)
FIXTURE_SPEC = importlib.util.spec_from_file_location("snapshot_fixture", ROOT / "tests/test_heap_snapshot_analysis.py")
FIXTURE = importlib.util.module_from_spec(FIXTURE_SPEC)
FIXTURE_SPEC.loader.exec_module(FIXTURE)


class HeapRootPathTests(unittest.TestCase):
    def test_static_metadata_does_not_change_default_root_list(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture())
        self.assertEqual(snapshot.static_roots(), [0x1000])
        self.assertEqual(snapshot.static_roots(with_metadata=True),
            [{"address": 0x1000, "typeIndex": 4, "fieldOrdinal": 1, "storageOffset": 0}])

    def test_paths_and_totals_reuse_the_copied_graph(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture())
        result = PATHS.analyze(snapshot, ["System.Byte[]", "System.String"])
        self.assertEqual(result["status"], "OBSERVED(copied-first-root-paths)")
        self.assertEqual(result["decodedObjects"], 4)
        self.assertEqual(result["decodedShallowBytes"], 142)
        array = result["targets"]["System.Byte[]"]["roots"][0]
        self.assertEqual(array["root"]["declaringType"], "Fixture.Holder")
        self.assertEqual(array["root"]["fieldOrdinal"], 1)
        self.assertEqual([node["type"] for node in array["samplePaths"][0]], ["Fixture.Holder", "System.Byte[]"])
        self.assertEqual(array["samplePaths"][0][-1]["arrayLength"], 4)
        self.assertEqual(result["targets"]["System.String"]["roots"][0]["root"]["handleIndex"], 0)

    def test_repeated_and_null_handles_do_not_duplicate_targets(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture())
        snapshot.handles.extend([0, 0x1080, 0x1040])
        result = PATHS.analyze(snapshot, ["System.Byte[]", "System.String"])
        self.assertEqual(result["decodedObjects"], 4)
        self.assertEqual(result["targets"]["System.String"]["objects"], 1)
        self.assertEqual(result["targets"]["System.Byte[]"]["roots"][0]["root"]["kind"], "ordinaryStatics")

    def test_all_static_roots_are_seeded_and_first_duplicate_slot_wins(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture())
        snapshot.types[4]["statics"] += struct.pack("<2Q", 0x1040, 0x1040)
        snapshot.types[4]["fields"].extend([(8, 2, 1), (16, 2, 1)])
        result = PATHS.analyze(snapshot, ["System.Byte[]"])
        root = result["targets"]["System.Byte[]"]["roots"][0]
        self.assertEqual(root["root"]["fieldOrdinal"], 2)
        self.assertEqual(len(root["samplePaths"][0]), 1)
        self.assertEqual(root["objects"], 1)

    def test_cycle_terminates_and_keeps_one_path(self):
        data = bytearray(FIXTURE.snapshot_fixture())
        snapshot = PATHS.SNAPSHOT.Snapshot(data)
        snapshot.types[4]["fields"][0] = (16, 4, 0)
        struct.pack_into("<Q", data, snapshot.sections[0][2] + 16, 0x1000)
        result = PATHS.analyze(snapshot, ["Fixture.Holder"])
        self.assertEqual(result["decodedObjects"], 3)
        self.assertEqual(result["targets"]["Fixture.Holder"]["objects"], 1)
        self.assertEqual(len(result["targets"]["Fixture.Holder"]["roots"][0]["samplePaths"][0]), 1)

    def test_missing_storage_and_unknown_object_are_not_silently_complete(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture(missing_vtable=True))
        snapshot.types[4]["fields"].append((0xFFFFFFFF, 0, 1))
        result = PATHS.analyze(snapshot, ["Fixture.Holder"])
        self.assertIn("static-field-storage", result["missing"])
        self.assertIn("copied-vtable-or-type", result["missing"])
        self.assertTrue(result["status"].startswith("UNCOVERED"))
        self.assertEqual(result["targets"]["Fixture.Holder"]["objects"], 0)

    def test_sentinel_size_mismatch_keeps_the_graph_uncovered(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture(expected_array_size=45))
        result = PATHS.analyze(snapshot, ["System.Byte[]"])
        self.assertFalse(result["sentinelSizesMatch"])
        self.assertIn("sentinel-object-or-size", result["missing"])
        self.assertTrue(result["status"].startswith("UNCOVERED"))

    def test_zero_sample_limit_keeps_counts_and_no_addresses_are_emitted(self):
        snapshot = PATHS.SNAPSHOT.Snapshot(FIXTURE.snapshot_fixture())
        result = PATHS.analyze(snapshot, ["System.Byte[]", "NoSuchType"], 0)
        self.assertEqual(result["targets"]["System.Byte[]"]["objects"], 1)
        self.assertEqual(result["targets"]["System.Byte[]"]["roots"][0]["samplePaths"], [])
        self.assertEqual(result["targets"]["NoSuchType"], {"objects": 0, "shallowBytes": 0, "roots": []})
        self.assertNotIn("'address'", repr(result))


if __name__ == "__main__":
    unittest.main()
