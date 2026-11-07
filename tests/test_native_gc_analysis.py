"""Synthetic direct-event/native-anchor checks, not game performance acceptance."""

import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("native_gc", ROOT / "tools/analyze_native_gc.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class NativeGcAnalysisTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-nativegc-analysis-")
        self.addCleanup(self.temporary.cleanup)
        self.source = Path(self.temporary.name)
        self.write_json("frame-timing-pair.json", {"status": "RECORDED", "role": "B", "frames": 3120,
            "firstFrame": 101, "lastFrame": 3220})
        marks = [[index, frame * 16000 + 10, frame * 16000 + 20, frame * 16000, frame * 4096, 20000000,
                  4, frame, 1, 0] for index, frame in enumerate(range(101, 3221))]
        self.write_table("native-gc-marks.tsv", "index ticks sampleEndTicks sourceTicks usedBytes capacityBytes scope frame thread camera".split(), marks)
        events = [[0, 222 * 16000 - 15000, 0, 0, 1], [1, 222 * 16000 - 14900, 6, 0, 1],
                  [2, 222 * 16000 - 100, 9, 0, 1], [3, 222 * 16000 - 50, 5, 0, 1]]
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(), events)
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 4, "gcWritten": 4, "marks": len(marks), "marksWritten": len(marks)})
        self.write_table("frame-times.tsv", "frame loading deltaMs heapBytes".split(),
                         [[frame, "False", 16, frame * 4096] for frame in range(101, 3221)])

    def write_json(self, name, value):
        (self.source / name).write_text(json.dumps(value), encoding="utf-8")

    def write_table(self, name, columns, rows):
        with (self.source / name).open("w", newline="", encoding="utf-8") as stream:
            writer = csv.writer(stream, delimiter="\t")
            writer.writerow(columns)
            writer.writerows(rows)

    def test_exact_retained_marks_gc_overlap_and_net_closure(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["analyzedFrames"], 3000)
        self.assertEqual(result["nativeNetLedgerClosedFrames"], 3000)
        self.assertEqual(result["nativeTimeLedgerClosedFrames"], 3000)
        self.assertEqual(len(result["gcCycles"]), 1)
        self.assertEqual(result["gcCycles"][0]["collectorMs"], 14.95)
        self.assertEqual(result["gcCycles"][0]["stopWorldEnvelopeMs"], 14.8)
        self.assertEqual(result["gcFrames"][0]["frame"], 222)
        self.assertEqual(result["gcFrames"][0]["netUsedBytes"], 4096)
        self.assertIsNone(result["gcCycles"][0]["activeAtStart"])
        self.assertIsNone(result["activeScopeCalls"])
        self.assertEqual(result["phaseTotals"]["betweenBoundaryResidual"]["segments"], 3000)
        self.assertEqual(result["phaseTotals"]["productUpdate"]["segments"], 0)
        self.assertEqual(result["gcCycles"][0]["heapAnchors"]["before"]["frame"], 221)
        self.assertEqual(result["gcCycles"][0]["heapAnchors"]["after"]["frame"], 222)

    def test_failed_install_is_not_zero_gc(self):
        self.write_json("native-gc-status.json", {"status": "UNCOVERED(native-install)"})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "UNCOVERED(native-install)")

    def test_truncated_buffer_is_missing_evidence(self):
        self.write_json("native-gc-status.json", {"status": "RECORDED", "gcEvents": 9, "gcWritten": 4,
            "marks": 3120, "marksWritten": 3120})
        with self.assertRaisesRegex(ValueError, "buffer-truncation"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_source_clock_mismatch_is_not_adjusted(self):
        self.write_table("frame-times.tsv", "frame loading deltaMs heapBytes".split(),
                         [[frame, "False", 100, frame * 4096] for frame in range(101, 3221)])
        with self.assertRaisesRegex(ValueError, "late-versus-frame"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_absent_stop_world_is_not_assumed_from_collection(self):
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(),
                         [[0, 222 * 16000 - 15000, 0, 0, 1], [1, 222 * 16000 - 50, 5, 0, 1]])
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 2, "gcWritten": 2, "marks": 3120, "marksWritten": 3120})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertIsNone(result["gcCycles"][0]["stopWorldEnvelopeMs"])

    def test_active_nested_scopes_and_thread_are_not_allocation_attribution(self):
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread activeScopes".split(),
                         [[0, 222 * 16000 - 15000, 0, 0, 1, 3], [1, 222 * 16000 - 50, 5, 0, 1, 3]])
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 2, "gcWritten": 2, "marks": 3120, "marksWritten": 3120,
            "activeScopeCalls": [3120, 4000, 3120, 102]})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["gcCycles"][0]["activeAtStart"], ["PumpReceive", "UdpTransport.Receive"])
        self.assertEqual(result["gcFrames"][0]["gc"][0]["activeAtEnd"], ["PumpReceive", "UdpTransport.Receive"])
        self.assertTrue(result["gcFrames"][0]["gc"][0]["sameThreadAsLateAnchor"])
        self.assertEqual(result["activeScopeCalls"][1], 4000)

    def test_extended_method_bits_are_kept_separate_from_old_scope_count(self):
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 24}),
                         ["NativeEnemyQuarantine.Suppress", "ReleaseNativeQuarantineObstacles"])
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 32}), ["TickEnemyGhosts"])

    def test_packet_method_bits_identify_nested_receive_chain_without_losing_parent(self):
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 449}),
                         ["PumpReceive", "HandlePacket", "HandleWorldEnvelope", "HandleEnemySnap"])
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 512}), ["HandleProjectileSnapshot"])

    def test_camera_identity_is_required_for_render_category(self):
        rows = [[index, frame * 16000 + 10, frame * 16000 + 20, frame * 16000, frame * 4096, 20000000,
                  4, frame, 1, 0] for index, frame in enumerate(range(101, 3221))]
        rows += [[4000, 221 * 16000 + 100, 221 * 16000 + 110, 0, 221 * 4096 + 100, 20000000, 7, 221, 1, 25],
                 [4001, 221 * 16000 + 200, 221 * 16000 + 210, 0, 221 * 4096 + 200, 20000000, 8, 221, 1, 25],
                 [4002, 221 * 16000 + 300, 221 * 16000 + 310, 0, 221 * 4096 + 300, 20000000, 7, 221, 1, 25],
                 [4003, 221 * 16000 + 400, 221 * 16000 + 410, 0, 221 * 4096 + 400, 20000000, 8, 221, 1, 26]]
        self.write_table("native-gc-marks.tsv", "index ticks sampleEndTicks sourceTicks usedBytes capacityBytes scope frame thread camera".split(),
                         sorted(rows, key=lambda row: row[1]))
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 4, "gcWritten": 4, "marks": len(rows), "marksWritten": len(rows)})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["phaseTotals"]["cameraCallbacks"]["segments"], 1)
        self.assertAlmostEqual(result["phaseTotals"]["cameraCallbacks"]["wallMs"], .1)
        self.assertEqual(result["nativeNetLedgerClosedFrames"], 3000)

    def test_cycle_start_outside_window_is_uncovered_not_zero_gc(self):
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(),
                         [[0, 222 * 16000 - 100, 4, 0, 1], [1, 222 * 16000 - 50, 5, 0, 1]])
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 2, "gcWritten": 2, "marks": 3120, "marksWritten": 3120})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "UNCOVERED(collector-start-outside-recording)")
        self.assertEqual(result["gcCycles"], [])

    def test_cycle_end_outside_window_preserves_missing_evidence(self):
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(),
                         [[0, 222 * 16000 - 15000, 0, 0, 1], [1, 222 * 16000 - 100, 4, 0, 1]])
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 2, "gcWritten": 2, "marks": 3120, "marksWritten": 3120})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "UNCOVERED(collector-end-outside-recording)")


if __name__ == "__main__":
    unittest.main()
