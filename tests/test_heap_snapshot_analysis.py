import ctypes
import importlib.util
from pathlib import Path
import struct
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("snapshot_analysis", ROOT / "tools/analyze_heap_snapshot.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


def snapshot_fixture(missing_vtable=False, expected_array_size=44):
    types = [
        {"name": "System.Object", "size": 16},
        {"name": "System.Byte", "flags": 1, "size": 1, "fields": [(16, 1, 0)]},
        {"name": "System.Byte[]", "flags": 2 | (1 << 16), "size": 32, "base": 1, "elementSize": 1},
        {"name": "System.String", "size": 24},
        {"name": "Fixture.Holder", "size": 24, "fields": [(16, 2, 0), (0, 0, 1)], "statics": struct.pack("<Q", 0x1000)},
        {"name": "Fixture.Value", "flags": 1, "size": 8, "fields": [(16, 0, 0)]},
        {"name": "Fixture.Value[]", "flags": 2 | (1 << 16), "size": 32, "base": 5, "elementSize": 8}
    ]
    data = bytearray(b"ETGMHS01")
    data.extend(struct.pack("<6I4I6q4Q", 8, 16, 32, 16, 24, 16, len(types), 1, 2, 0,
        1000, 1000, 2000, 2000, 100, 200, 0x1040, expected_array_size, 0x1080, 26))
    for index, value in enumerate(types):
        fields = value.get("fields", [])
        statics = value.get("statics", b"")
        data.extend(struct.pack("<6IQ", value.get("flags", 0), value["size"], value.get("base", 0xFFFFFFFF),
            len(fields), len(statics), value.get("elementSize", 0), 0x5000 + index * 0x100))
        for text in (value["name"], "Fixture"):
            encoded = text.encode()
            data.extend(struct.pack("<I", len(encoded)) + encoded)
        for field in fields:
            data.extend(struct.pack("<3I", *field))
        data.extend(statics)
    data.extend(struct.pack("<2Q", 0x1080, 0x10C0))
    heap = bytearray(0x1200)
    for index in range(len(types)):
        struct.pack_into("<Q", heap, 0x1000 + index * 0x20, 0x5000 + index * 0x100)
    struct.pack_into("<Q", heap, 0, 0x9000 if missing_vtable else 0x2000 + 4 * 0x20)
    struct.pack_into("<Q", heap, 16, 0x1040)
    struct.pack_into("<Q", heap, 0x40, 0x2000 + 2 * 0x20)
    struct.pack_into("<I", heap, 0x40 + 24, 4)
    struct.pack_into("<Q", heap, 0x80, 0x2000 + 3 * 0x20)
    struct.pack_into("<i", heap, 0x80 + 16, 0)
    struct.pack_into("<Q", heap, 0xC0, 0x2000 + 6 * 0x20)
    struct.pack_into("<I", heap, 0xC0 + 24, 1)
    struct.pack_into("<Q", heap, 0xC0 + 32, 0x1080)
    data.extend(struct.pack("<QI", 0x1000, len(heap)) + heap)
    return bytes(data)


class HeapSnapshotAnalysisTests(unittest.TestCase):
    def test_static_graph_and_handle_increment_are_deduplicated(self):
        result = ANALYSIS.Snapshot(snapshot_fixture()).analyze()
        self.assertEqual(result["status"], "OBSERVED(copied-root-graph)")
        self.assertEqual(result["rootGroups"]["ordinaryStatics"]["objects"], 2)
        self.assertEqual(result["rootGroups"]["ordinaryStatics"]["shallowBytes"], 68)
        self.assertEqual(result["rootGroups"]["additionalStrongHandles"]["objects"], 2)
        self.assertEqual(result["rootGroups"]["additionalStrongHandles"]["shallowBytes"], 74)
        self.assertEqual(result["rootGroups"]["additionalStrongHandles"]["topClasses"][0]["name"], "Fixture.Value[]")
        self.assertEqual(result["reachableObjects"], 4)
        self.assertEqual(result["reachableShallowBytes"], 142)
        self.assertEqual(result["unattributedUsedDifferenceBytes"], 858)
        self.assertEqual(result["wholeHeapComposition"], "UNCOVERED(all-roots-and-allocator)")
        self.assertTrue(result["sentinelSizesMatch"])

    def test_nested_value_array_reference_is_traversed(self):
        snapshot = ANALYSIS.Snapshot(snapshot_fixture())
        info = snapshot.object_info(0x10C0)
        self.assertEqual(info[1:], (48, [0x1080]))
        self.assertEqual(snapshot.reference_offsets(1), [])

    def test_bounds_pointer_does_not_read_the_adjacent_array_length(self):
        snapshot = ANALYSIS.Snapshot(snapshot_fixture())
        self.assertEqual(snapshot.read(0x1040 + 16, "Q"), 0)
        self.assertEqual(snapshot.read(0x1040 + 24, "I"), 4)
        self.assertEqual(snapshot.object_info(0x1040)[1], 44)

    def test_multidimensional_bounds_add_logical_bounds_storage(self):
        data = bytearray(snapshot_fixture())
        snapshot = ANALYSIS.Snapshot(data)
        section_offset = snapshot.sections[0][2]
        struct.pack_into("<Q", data, section_offset + 0x40 + 16, 0x1180)
        snapshot.types[2]["flags"] = 2 | (2 << 16)
        self.assertEqual(snapshot.object_info(0x1040)[1], 60)

    def test_nested_value_fields_use_unboxed_offsets(self):
        snapshot = ANALYSIS.Snapshot(snapshot_fixture())
        snapshot.types.append({"name": "Fixture.Nested", "flags": 1, "size": 8,
            "fields": [(16, 5, 0)], "base": 0xFFFFFFFF})
        self.assertEqual(snapshot.reference_offsets(7), [16])

    def test_missing_copied_vtable_stays_uncovered(self):
        result = ANALYSIS.Snapshot(snapshot_fixture(missing_vtable=True)).analyze()
        self.assertIn("copied-vtable-or-type", result["missing"])
        self.assertIn("sentinel-object-or-size", result["missing"])
        self.assertTrue(result["status"].startswith("UNCOVERED"))

    def test_sentinel_size_is_not_a_silent_formula_assumption(self):
        result = ANALYSIS.Snapshot(snapshot_fixture(expected_array_size=45)).analyze()
        self.assertFalse(result["sentinelSizesMatch"])
        self.assertIn("sentinel-object-or-size", result["missing"])

    def test_special_static_offset_stays_uncovered(self):
        snapshot = ANALYSIS.Snapshot(snapshot_fixture())
        snapshot.types[4]["fields"].append((0xFFFFFFFF, 0, 1))
        result = snapshot.analyze()
        self.assertEqual(result["missing"]["static-field-storage"], 1)
        self.assertTrue(result["status"].startswith("UNCOVERED"))

    def test_null_and_duplicate_handles_do_not_invent_objects(self):
        snapshot = ANALYSIS.Snapshot(snapshot_fixture())
        snapshot.handles.extend([0, 0x1080, 0x1080])
        result = snapshot.analyze()
        self.assertEqual(result["reachableObjects"], 4)
        self.assertEqual(result["missing"], {})

    def test_assembly_shallow_totals_close_without_claiming_ownership(self):
        snapshot = ANALYSIS.Snapshot(snapshot_fixture())
        snapshot.types[4]["assembly"] = "EtgMultiplayerMod"
        result = snapshot.analyze()
        self.assertEqual(sum(row["shallowBytes"] for row in result["assemblyTotals"]), result["reachableShallowBytes"])
        self.assertEqual(sum(row["objects"] for row in result["assemblyTotals"]), result["reachableObjects"])
        self.assertEqual(result["productClasses"], [{"name": "Fixture.Holder", "objects": 1, "shallowBytes": 24}])
        self.assertEqual(next(row for row in result["assemblyTotals"] if row["assembly"] == "EtgMultiplayerMod")["shallowBytes"], 24)

    def test_truncated_and_wrong_layout_inputs_are_invalid(self):
        with self.assertRaisesRegex(ValueError, "snapshot-truncated"):
            ANALYSIS.Snapshot(snapshot_fixture()[:-1])
        data = bytearray(snapshot_fixture())
        struct.pack_into("<I", data, 8, 4)
        with self.assertRaisesRegex(ValueError, "snapshot-runtime-layout"):
            ANALYSIS.Snapshot(data)

    def test_snapshot_arm_is_default_off_after_capture_and_releases_handles(self):
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        close = managed.split("public static void Close()", 1)[1]
        self.assertLess(close.index("etgm_gc_end();"), close.index('"ETGM_NATIVE_HEAP_SNAPSHOT"'))
        self.assertIn('Environment.GetEnvironmentVariable("ETGM_NATIVE_HEAP_SNAPSHOT") == "1"', close)
        self.assertIn("finally { arrayHandle.Free(); stringHandle.Free(); }", close)
        self.assertNotIn("GC.Collect(", close)

    def test_snapshot_native_uses_only_exported_capture_and_copied_serialization(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        body = native.split("int __cdecl etgm_gc_heap_snapshot", 1)[1]
        self.assertIn('"mono_unity_capture_memory_snapshot"', body)
        self.assertIn('"mono_unity_free_captured_memory_snapshot"', body)
        self.assertIn('fwrite("ETGMHS01"', body)
        self.assertNotIn("mono_class_vtable", body)
        self.assertNotIn("GC_collect", body)
        self.assertLess(body.index("snapshot = capture();"), body.index("_wfopen_s"))

    def test_public_snapshot_x64_struct_offsets(self):
        class Sections(ctypes.Structure):
            _fields_ = [("count", ctypes.c_uint32), ("sections", ctypes.c_void_p)]

        class Runtime(ctypes.Structure):
            _fields_ = [("value" + str(index), ctypes.c_uint32) for index in range(6)]

        class Snapshot(ctypes.Structure):
            _fields_ = [("heap", Sections), ("stacks", Sections), ("metadata", Sections), ("handles", Sections),
                ("runtime", Runtime), ("additional", ctypes.c_void_p)]

        class MetadataType(ctypes.Structure):
            _fields_ = [("flags", ctypes.c_int), ("fields", ctypes.c_void_p), ("field_count", ctypes.c_uint32),
                ("statics_size", ctypes.c_uint32), ("statics", ctypes.c_void_p), ("base", ctypes.c_uint32),
                ("name", ctypes.c_void_p), ("assembly", ctypes.c_void_p), ("klass", ctypes.c_uint64), ("size", ctypes.c_uint32)]

        self.assertEqual(ctypes.sizeof(Sections), 16)
        self.assertEqual(Snapshot.runtime.offset, 64)
        self.assertEqual(ctypes.sizeof(Snapshot), 96)
        self.assertEqual(ctypes.sizeof(MetadataType), 72)
        self.assertEqual(MetadataType.statics.offset, 24)
        self.assertEqual(MetadataType.klass.offset, 56)


if __name__ == "__main__":
    unittest.main()
