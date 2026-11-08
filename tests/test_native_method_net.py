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

    def write_spans(self, rows, packet_types=False):
        with (self.source / "native-method-net.tsv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream, delimiter="\t")
            writer.writerow(("sampleStartTicks startTicks endTicks sampleEndTicks usedStart usedEnd scope frame thread fault"
                             + (" messageType packetBytes" if packet_types else "")).split())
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

    def test_packet_mode_exposes_four_nested_methods_without_summing_parent_child(self):
        self.status["packetNetRequested"] = True
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[2200, 2210, 4210, 4220, 10000, 14096, 0, 221, 1, 0],
                          [2300, 2310, 4110, 4120, 10000, 14096, 6, 221, 1, 0],
                          [2400, 2410, 4010, 4020, 10000, 14096, 7, 221, 1, 0]])
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(len(result["methods"]), 10)
        self.assertTrue(result["packetNetRequested"])
        for slot in (0, 6, 7):
            self.assertEqual(result["methods"][slot]["positiveNetUsedBytes"], 4096)
            self.assertEqual(result["methods"][slot]["calls"], 1)
            self.assertEqual(result["methods"][slot]["collectorOverlapCalls"], 1)
        self.assertNotIn("totalPositiveNetUsedBytes", result)
        self.assertEqual([row["name"] for row in result["methods"][6:]], ANALYSIS.PACKET_METHODS)

    def test_packet_scope_requires_recorded_packet_mode(self):
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 6, 221, 1, 0]] * 3)
        with self.assertRaisesRegex(ValueError, "span-clock-or-scope"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_packet_snapshot_calls_are_independent_from_frames_and_other_handlers(self):
        self.status["packetNetRequested"] = True
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 8, 221, 1, 0],
                          [1100, 1110, 2110, 2120, 14096, 18192, 9, 221, 1, 0],
                          [2200, 2210, 4210, 4220, 18192, 8192, 9, 222, 1, 0]])
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["methods"][8]["calls"], 1)
        self.assertEqual(result["methods"][9]["calls"], 2)
        self.assertEqual(result["methods"][9]["negativeCalls"], 1)
        self.assertEqual(result["methods"][9]["positiveNetKiBPerCall"], 2)
        self.assertAlmostEqual(result["methods"][9]["positiveNetKiBPerFrame"], 4 / 3000)

    def test_projectile_mode_has_three_disjoint_calls_and_marks_reflection_outermost(self):
        self.status.update(packetNetRequested=True, projectileNetRequested=True)
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 10, 221, 1, 0],
                          [1100, 1110, 2110, 2120, 14096, 18192, 11, 221, 1, 0],
                          [2200, 2210, 4210, 4220, 18192, 8192, 12, 221, 1, 0]])
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(len(result["methods"]), 13)
        self.assertEqual([row["name"] for row in result["methods"][10:]], ANALYSIS.PROJECTILE_METHODS)
        self.assertTrue(result["methods"][11]["outermostOnly"])
        self.assertFalse(result["methods"][10]["outermostOnly"])
        self.assertEqual(result["methods"][12]["negativeCalls"], 1)
        self.assertEqual([row["calls"] for row in result["methods"][10:]], [1, 1, 1])

    def test_projectile_scope_requires_recorded_projectile_mode(self):
        self.status["packetNetRequested"] = True
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 10, 221, 1, 0]] * 3)
        with self.assertRaisesRegex(ValueError, "span-clock-or-scope"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_packet_type_groups_close_signed_positive_calls_and_time_per_slot(self):
        self.status.update(packetNetRequested=True, packetTypesRequested=True)
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 6, 221, 1, 0, 16, 100],
                          [1100, 1110, 2110, 2120, 14096, 18192, 6, 221, 1, 0, 49, 200],
                          [2200, 2210, 4210, 4220, 18192, 8192, 6, 222, 1, 1, 49, 300]], packet_types=True)
        result = ANALYSIS.analyze_role(self.source, "B")
        method = result["methods"][6]
        self.assertTrue(result["packetTypesRequested"])
        self.assertEqual([group["messageType"] for group in method["packetTypes"]], [16, 49])
        for key in ("calls", "signedNetUsedBytes", "positiveNetUsedBytes", "negativeCalls", "faultCalls",
                    "collectorOverlapCalls", "totalMs"):
            self.assertEqual(sum(group[key] for group in method["packetTypes"]), method[key])
        self.assertEqual(method["packetTypes"][1]["inputPacketBytes"], 500)
        self.assertEqual(method["packetTypes"][1]["positiveNetKiBPerCall"], 2)
        self.assertAlmostEqual(method["packetTypes"][1]["positiveNetKiBPerFrame"], 4 / 3000)

    def test_legacy_spans_do_not_invent_packet_types(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertFalse(result["packetTypesRequested"])
        self.assertTrue(all("packetTypes" not in method for method in result["methods"]))

    def test_requested_packet_types_require_recorded_columns(self):
        self.status.update(packetNetRequested=True, packetTypesRequested=True)
        self.write_json("native-gc-status.json", self.status)
        with self.assertRaisesRegex(ValueError, "native-packet-type-columns"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_missing_header_partition_is_uncovered_not_a_valid_type(self):
        self.status.update(packetNetRequested=True, packetTypesRequested=True)
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 7, 221, 1, 0, -1, 0]] * 3, packet_types=True)
        method = ANALYSIS.analyze_role(self.source, "B")["methods"][7]
        self.assertEqual(method["packetTypes"][0]["status"], "UNCOVERED(packet-header)")
        self.assertEqual(method["packetTypes"][0]["calls"], 3)

    def test_invalid_packet_labels_are_rejected(self):
        self.status.update(packetNetRequested=True, packetTypesRequested=True)
        self.write_json("native-gc-status.json", self.status)
        for message_type, packet_bytes in ((256, 50), (-2, 50), (16, -1)):
            self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 7, 221, 1, 0,
                               message_type, packet_bytes]] * 3, packet_types=True)
            with self.assertRaisesRegex(ValueError, "native-packet-type-label"):
                ANALYSIS.analyze_role(self.source, "B")

    def test_audio_validate_has_its_own_calls_and_type_partition_without_parent_sum(self):
        self.status.update(packetNetRequested=True, packetTypesRequested=True, projectileNetRequested=True,
                           audioValidateRequested=True)
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 13, 221, 1, 0, 191, 150],
                          [1100, 1110, 2110, 2120, 14096, 18192, 13, 221, 1, 0, 192, 32],
                          [2200, 2210, 4210, 4220, 18192, 8192, 13, 222, 1, 0, 191, 150]], packet_types=True)
        result = ANALYSIS.analyze_role(self.source, "B")
        method = result["methods"][13]
        self.assertEqual(method["name"], "AuthoredAudioDeliveryWire.Validate")
        self.assertEqual([group["messageType"] for group in method["packetTypes"]], [191, 192])
        self.assertEqual(method["calls"], 3)
        self.assertEqual(method["negativeCalls"], 1)
        self.assertEqual(sum(group["positiveNetUsedBytes"] for group in method["packetTypes"]), method["positiveNetUsedBytes"])

    def test_audio_inbox_reuses_only_the_optional_slot_without_relabeling_old_validate(self):
        self.status.update(packetNetRequested=True, packetTypesRequested=True, projectileNetRequested=True,
                           audioValidateRequested=True, audioInboxRequested=True)
        self.write_json("native-gc-status.json", self.status)
        self.write_spans([[10, 20, 1020, 1030, 10000, 14096, 13, 221, 1, 0, 191, 150]] * 3, packet_types=True)
        method = ANALYSIS.analyze_role(self.source, "B")["methods"][13]
        self.assertEqual(method["name"], "AuthoredAudioDeliveryInbox.Receive")
        self.status["audioInboxRequested"] = False
        self.write_json("native-gc-status.json", self.status)
        self.assertEqual(ANALYSIS.analyze_role(self.source, "B")["methods"][13]["name"], "AuthoredAudioDeliveryWire.Validate")


if __name__ == "__main__":
    unittest.main()
