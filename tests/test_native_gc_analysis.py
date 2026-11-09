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

    def test_fullrun_heap_window_is_explicit_and_keeps_fixed_frame_contract(self):
        pair = self.source / "frame-timing-pair.json"
        window = json.loads(pair.read_text(encoding="utf-8"))
        window["scenario"] = "FullRunPostBossIdle"
        self.write_json("fullrun-heap-window.json", window)
        pair.unlink()
        with self.assertRaises(FileNotFoundError):
            ANALYSIS.analyze_role(self.source, "B")
        result = ANALYSIS.analyze_role(self.source, "B", window_file="fullrun-heap-window.json")
        self.assertEqual(result["analyzedFrames"], 3000)
        self.assertEqual(result["nativeTimeLedgerClosedFrames"], 3000)
        self.assertEqual(result["gcCycles"][0]["collectorMs"], 14.95)
        window["frames"] = 3119
        self.write_json("fullrun-heap-window.json", window)
        with self.assertRaisesRegex(ValueError, "native-pair-contract"):
            ANALYSIS.analyze_role(self.source, "B", window_file="fullrun-heap-window.json")

    def add_counter_tail(self, counter_frame=222):
        marks = ANALYSIS.read_table(self.source / "native-gc-marks.tsv")
        for mark in marks:
            if mark["frame"] >= 224:
                mark["ticks"] += 10000
                mark["sampleEndTicks"] += 10000
                if mark["sourceTicks"]:
                    mark["sourceTicks"] += 10000
        columns = "index ticks sampleEndTicks sourceTicks usedBytes capacityBytes scope frame thread camera".split()
        self.write_table("native-gc-marks.tsv", columns, [[mark[key] for key in columns] for mark in marks])
        self.write_table("frame-times.tsv", "frame loading deltaMs heapBytes gc0 gc1 gc2".split(),
            [[frame, "False", 26 if frame == 224 else 16, frame * 4096,
              int(frame >= counter_frame), int(frame >= counter_frame), int(frame >= counter_frame)]
             for frame in range(101, 3221)])

    def test_non_gc_timing_requires_counter_columns(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["nonGcTiming"]["status"], "UNCOVERED(frame-counter-columns)")
        self.assertIsNone(result["nonGcTiming"]["tailFrames"])

    def test_non_gc_tail_uses_previous_late_and_exact_update_scopes(self):
        self.add_update_phases()
        self.add_counter_tail()
        result = ANALYSIS.analyze_role(self.source, "B")["nonGcTiming"]
        self.assertEqual(result["status"], "OBSERVED(native-and-counter-filter)")
        self.assertEqual(result["frameMs"]["count"], 2999)
        self.assertEqual(result["nativeCollectorFrames"], [222])
        self.assertEqual(result["counterChangedFrames"], [222])
        self.assertEqual(result["tailCount"], 1)
        tail = result["tailFrames"][0]
        self.assertEqual((tail["frame"], tail["wallMs"]), (224, 26))
        self.assertAlmostEqual(tail["categoryMs"]["productUpdate"], .56)
        self.assertAlmostEqual(tail["categoryMs"]["betweenBoundaryResidual"], 25.44)
        self.assertAlmostEqual(sum(tail["categoryMs"].values()), tail["nativeAnchorMs"])
        self.assertAlmostEqual(sum(tail["updatePhaseMs"].values()), tail["categoryMs"]["productUpdate"])
        self.assertAlmostEqual(result["tailCategoryMs"]["productUpdate"]["mean"], .56)

    def test_non_gc_filter_excludes_counter_change_even_without_native_overlap(self):
        self.add_counter_tail(counter_frame=224)
        result = ANALYSIS.analyze_role(self.source, "B")["nonGcTiming"]
        self.assertEqual(result["nativeCollectorFrames"], [222])
        self.assertEqual(result["counterChangedFrames"], [224])
        self.assertEqual(result["frameMs"]["count"], 2998)
        self.assertEqual(result["tailCount"], 0)

    def test_failed_install_is_not_zero_gc(self):
        self.write_json("native-gc-status.json", {"status": "UNCOVERED(native-install)"})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "UNCOVERED(native-install)")

    def test_registered_long_late_only_window_keeps_all_work_residual(self):
        self.write_json("frame-timing-pair.json", {"status": "RECORDED", "role": "B", "frames": 30120,
            "firstFrame": 101, "lastFrame": 30220})
        marks = [[index, frame * 16000 + 10, frame * 16000 + 20, frame * 16000, frame * 4096, 200000000,
                  4, frame, 1, 0] for index, frame in enumerate(range(101, 30221))]
        self.write_table("native-gc-marks.tsv", "index ticks sampleEndTicks sourceTicks usedBytes capacityBytes scope frame thread camera".split(), marks)
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 4, "gcWritten": 4, "marks": len(marks), "marksWritten": len(marks), "lateOnly": True})
        self.write_table("frame-times.tsv", "frame loading deltaMs heapBytes".split(),
                         [[frame, "False", 16, frame * 4096] for frame in range(101, 30221)])
        with self.assertRaisesRegex(ValueError, "native-pair-contract"):
            ANALYSIS.analyze_role(self.source, "B")
        result = ANALYSIS.analyze_role(self.source, "B", frequency_windows=10)
        self.assertEqual(result["analyzedFrames"], 30000)
        self.assertEqual(result["nativeNetLedgerClosedFrames"], 30000)
        self.assertEqual(result["nativeTimeLedgerClosedFrames"], 30000)
        self.assertEqual(result["phaseTotals"]["betweenBoundaryResidual"]["segments"], 30000)
        self.assertEqual(result["phaseTotals"]["productUpdate"]["segments"], 0)

    def test_fullrun_four_blocks_remain_one_continuous_native_window(self):
        self.write_json("fullrun-heap-window.json", {"status": "RECORDED", "role": "B", "frames": 12120,
            "firstFrame": 101, "lastFrame": 12220, "scenario": "FullRunPostBossIdle"})
        marks = [[index, frame * 16000 + 10, frame * 16000 + 20, frame * 16000, frame * 4096, 200000000,
                  4, frame, 1, 0] for index, frame in enumerate(range(101, 12221))]
        self.write_table("native-gc-marks.tsv", "index ticks sampleEndTicks sourceTicks usedBytes capacityBytes scope frame thread camera".split(), marks)
        events = [[index * 6 + kind, frame * 16000 - 1000 + kind * 100, kind, 0, 1]
                  for index, frame in enumerate((3000, 6000, 9000, 12000)) for kind in range(6)]
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(), events)
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": len(events), "gcWritten": len(events), "marks": len(marks), "marksWritten": len(marks), "lateOnly": True})
        self.write_table("frame-times.tsv", "frame loading deltaMs heapBytes gc0 gc1 gc2".split(),
            [[frame, "False", 16, frame * 4096, frame // 3000, frame // 3000, frame // 3000]
             for frame in range(101, 12221)])
        with self.assertRaisesRegex(ValueError, "native-pair-contract"):
            ANALYSIS.analyze_role(self.source, "B", window_file="fullrun-heap-window.json")
        result = ANALYSIS.analyze_role(self.source, "B", frequency_windows=4, window_file="fullrun-heap-window.json")
        self.assertEqual(result["analyzedFrames"], 12000)
        self.assertEqual(result["nativeTimeLedgerClosedFrames"], 12000)
        self.assertEqual(result["nativeNetLedgerClosedFrames"], 12000)
        self.assertEqual([cycle["frameOwnership"]["frame"] for cycle in result["gcCycles"]], [3000, 6000, 9000, 12000])
        self.assertTrue(all(cycle["collectorPhaseTiming"]["status"] == "OBSERVED" for cycle in result["gcCycles"]))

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

    def test_collector_start_belongs_to_frame_that_contains_start_and_may_not_cross(self):
        self.add_update_phases()
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(),
                         [[0, 221 * 16000 + 1000, 0, 0, 1], [1, 222 * 16000 + 1000, 5, 0, 1]])
        result = ANALYSIS.analyze_role(self.source, "B")
        ownership = result["gcCycles"][0]["frameOwnership"]
        self.assertEqual(ownership["status"], "OBSERVED")
        self.assertEqual(ownership["frame"], 222)
        self.assertEqual(ownership["endAnchor"], "after-frame-window")
        self.assertTrue(ownership["crossesFrame"])
        self.assertGreater(ownership["startToFrameEndMs"], 0)
        overlaps = [(frame["frame"], item["crossesFrameStart"], item["crossesFrameEnd"],
                     item["fullyInsideFrameWindow"]) for frame in result["gcFrames"] for item in frame["gc"]]
        self.assertTrue(overlaps)
        self.assertEqual(overlaps[0][0], 222)
        self.assertTrue(overlaps[0][2])

    def write_collector_phase_events(self, events=None):
        if events is None:
            start = 222 * 16000 - 15000
            events = [[index, start + offset, index, 0, 1]
                      for index, offset in enumerate((0, 100, 14000, 14050, 14900, 14950))]
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(), events)
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": len(events), "gcWritten": len(events), "marks": 3120, "marksWritten": 3120})

    def test_collector_phase_ticks_close_without_inventing_stop_world(self):
        self.write_collector_phase_events()
        cycle = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]
        timing = cycle["collectorPhaseTiming"]
        self.assertEqual(timing["status"], "OBSERVED")
        self.assertEqual(timing["phaseMs"], {"preMark": .1, "mark": 13.9, "markToReclaim": .05,
                                            "reclaim": .85, "postReclaim": .05})
        self.assertEqual(timing["segmentTickSum"], timing["collectorTickDelta"])
        self.assertAlmostEqual(sum(timing["phaseMs"].values()), cycle["collectorMs"])
        self.assertAlmostEqual(timing["markFraction"], 13900 / 14950)
        self.assertIsNone(cycle["stopWorldEnvelopeMs"])

    def test_old_events_do_not_invent_cpu_measurements(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["gcCycles"][0]["threadCpuTiming"],
                         {"status": "UNCOVERED(thread-cpu-not-recorded)", "cpuMs": None})

    def test_cpu_counter_delta_and_phase_sum_use_100ns_units(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        samples = {event["index"]: {"sampleStartTicks": event["ticks"] + 1, "sampleEndTicks": event["ticks"] + 2,
            "kernel100ns": 1000 + event["index"] * 100, "user100ns": 2000 + event["index"] * 1000, "valid": 1} for event in events}
        result = ANALYSIS.collector_thread_cpu(events, samples, 1000000, True)
        self.assertEqual(result["status"], "OBSERVED(callback-thread-cpu)")
        self.assertEqual(result["cpuMs"], .55)
        self.assertAlmostEqual(sum(result["phaseCpuMs"].values()), result["cpuMs"])
        self.assertAlmostEqual(result["signedWallMinusCpuMs"], 14.95 - .55)
        self.assertEqual(result["maxSampleWallMs"], .001)
        self.assertEqual(result["maxEventToSampleEndMs"], .002)

    def test_invalid_missing_or_cross_thread_cpu_is_uncovered(self):
        events = [{"index": 0, "ticks": 1, "thread": 1, "kind": 0}, {"index": 1, "ticks": 11, "thread": 1, "kind": 5}]
        samples = {index: {"sampleStartTicks": event["ticks"] + 1, "sampleEndTicks": event["ticks"] + 2,
            "kernel100ns": index * 100, "user100ns": index * 100, "valid": 1} for index, event in enumerate(events)}
        self.assertEqual(ANALYSIS.collector_thread_cpu(events, {}, 1000, True)["status"], "UNCOVERED(thread-cpu-samples)")
        samples[1]["valid"] = 0
        self.assertEqual(ANALYSIS.collector_thread_cpu(events, samples, 1000, True)["status"], "UNCOVERED(thread-cpu-api)")
        samples[1]["valid"] = 1
        events[1]["thread"] = 2
        self.assertEqual(ANALYSIS.collector_thread_cpu(events, samples, 1000, True)["status"], "UNCOVERED(thread-cpu-mixed-thread)")

    def test_signed_wall_minus_cpu_is_not_clamped_to_off_cpu(self):
        events = [{"index": 0, "ticks": 1, "thread": 1, "kind": 0}, {"index": 1, "ticks": 11, "thread": 1, "kind": 5}]
        samples = {index: {"sampleStartTicks": event["ticks"] + 1, "sampleEndTicks": event["ticks"] + 2,
            "kernel100ns": 0, "user100ns": index * 200000, "valid": 1} for index, event in enumerate(events)}
        result = ANALYSIS.collector_thread_cpu(events, samples, 1000, True)
        self.assertEqual(result["cpuMs"], 20)
        self.assertEqual(result["signedWallMinusCpuMs"], -10)
        samples[1]["user100ns"] = -1
        self.assertEqual(ANALYSIS.collector_thread_cpu(events, samples, 1000, True)["status"], "UNCOVERED(thread-cpu-clock-or-counter)")

    def test_cpu_table_is_matched_by_actual_event_index(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        columns = "index sampleStartTicks sampleEndTicks kernel100ns user100ns valid".split()
        cpu_rows = [[event["index"], event["ticks"] + 1, event["ticks"] + 2, 1000, 2000 + event["index"] * 1000, 1] for event in events]
        self.write_table("native-gc-thread-cpu.tsv", columns, cpu_rows)
        status = json.loads((self.source / "native-gc-status.json").read_text())
        status.update(threadCpuRequested=True, threadCpuWritten=len(cpu_rows))
        self.write_json("native-gc-status.json", status)
        cycle = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]
        self.assertEqual(cycle["threadCpuTiming"]["status"], "OBSERVED(callback-thread-cpu)")
        cpu_rows[1][0] = 0
        self.write_table("native-gc-thread-cpu.tsv", columns, cpu_rows)
        with self.assertRaisesRegex(ValueError, "thread-cpu-event-indices"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_cpu_counter_reversal_and_overlapping_sample_brackets_are_uncovered(self):
        events = [{"index": 0, "ticks": 1, "thread": 1, "kind": 0}, {"index": 1, "ticks": 11, "thread": 1, "kind": 5}]
        samples = {index: {"sampleStartTicks": event["ticks"] + 1, "sampleEndTicks": event["ticks"] + 2,
            "kernel100ns": 1000, "user100ns": 2000 + index * 100, "valid": 1} for index, event in enumerate(events)}
        samples[1]["kernel100ns"] = 999
        self.assertEqual(ANALYSIS.collector_thread_cpu(events, samples, 1000, True)["status"], "UNCOVERED(thread-cpu-order)")
        samples[1]["kernel100ns"] = 1000
        samples[0]["sampleEndTicks"] = 13
        self.assertEqual(ANALYSIS.collector_thread_cpu(events, samples, 1000, True)["status"], "UNCOVERED(thread-cpu-order)")

    def test_cpu_output_truncation_does_not_invent_missing_points(self):
        status = json.loads((self.source / "native-gc-status.json").read_text())
        status.update(threadCpuRequested=True, threadCpuWritten=4)
        self.write_json("native-gc-status.json", status)
        self.write_table("native-gc-thread-cpu.tsv", "index sampleStartTicks sampleEndTicks kernel100ns user100ns valid".split(), [])
        with self.assertRaisesRegex(ValueError, "thread-cpu-table-count"):
            ANALYSIS.analyze_role(self.source, "B")

    def test_legacy_collector_envelope_does_not_invent_phase_timings(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "OBSERVED")
        timing = result["gcCycles"][0]["collectorPhaseTiming"]
        self.assertEqual(timing["status"], "UNCOVERED(collector-phase-boundaries)")
        self.assertIsNone(timing["phaseMs"])
        self.assertIsNone(timing["markFraction"])

    def test_missing_or_duplicate_collector_phase_is_not_reported_as_zero(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        for changed in ([item for item in events if item["kind"] != 2], events[:2] + [events[1]] + events[2:]):
            self.write_collector_phase_events([list(item.values()) for item in changed])
            timing = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]["collectorPhaseTiming"]
            self.assertEqual(timing["status"], "UNCOVERED(collector-phase-boundaries)")
            self.assertIsNone(timing["phaseMs"])

    def test_reordered_collector_phase_remains_uncovered(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        events[1]["kind"], events[2]["kind"] = events[2]["kind"], events[1]["kind"]
        self.write_collector_phase_events([list(item.values()) for item in events])
        timing = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]["collectorPhaseTiming"]
        self.assertEqual(timing["status"], "UNCOVERED(collector-phase-boundaries)")
        self.assertIsNone(timing["phaseMs"])

    def test_cross_thread_or_generation_phase_has_no_attributed_duration(self):
        for key, status in (("thread", "collector-phase-thread"), ("generation", "collector-phase-generation")):
            self.write_collector_phase_events()
            events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
            events[2][key] = 2
            self.write_collector_phase_events([list(item.values()) for item in events])
            timing = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]["collectorPhaseTiming"]
            self.assertEqual(timing["status"], "UNCOVERED(" + status + ")")
            self.assertIsNone(timing["phaseMs"])

    def test_zero_width_collector_phase_preserves_integer_closure(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        events[3]["ticks"] = events[2]["ticks"]
        self.write_collector_phase_events([list(item.values()) for item in events])
        timing = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]["collectorPhaseTiming"]
        self.assertEqual(timing["status"], "OBSERVED")
        self.assertEqual(timing["phaseMs"]["markToReclaim"], 0)
        self.assertEqual(timing["segmentTickSum"], timing["collectorTickDelta"])

    def test_all_zero_collector_phases_have_no_invented_fraction(self):
        start = 222 * 16000 - 15000
        self.write_collector_phase_events([[index, start, index, 0, 1] for index in range(6)])
        timing = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]["collectorPhaseTiming"]
        self.assertEqual(timing["status"], "OBSERVED")
        self.assertEqual(list(timing["phaseMs"].values()), [0] * 5)
        self.assertIsNone(timing["markFraction"])
        self.assertEqual(timing["segmentTickSum"], timing["collectorTickDelta"])

    def test_stop_world_and_collector_phases_keep_independent_intervals(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        events += [dict(events[0], index=6, kind=6, ticks=events[0]["ticks"] + 10),
                   dict(events[-1], index=7, kind=9, ticks=events[-1]["ticks"] - 10)]
        events.sort(key=lambda item: item["ticks"])
        self.write_collector_phase_events([list(item.values()) for item in events])
        cycle = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]
        self.assertEqual(cycle["collectorPhaseTiming"]["status"], "OBSERVED")
        self.assertEqual(cycle["stopWorldEnvelopeMs"], 14.93)
        self.assertEqual(cycle["collectorMs"], 14.95)

    def test_duplicate_end_does_not_make_the_whole_event_stream_observed(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        events.append(dict(events[-1], index=6, ticks=events[-1]["ticks"] + 1))
        self.write_collector_phase_events([list(item.values()) for item in events])
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertIn("collector-start-outside-recording", result["status"])
        self.assertEqual(result["gcCycles"][0]["collectorPhaseTiming"]["status"], "OBSERVED")

    def test_overlapping_start_preserves_the_whole_stream_failure(self):
        self.write_collector_phase_events()
        events = ANALYSIS.read_table(self.source / "native-gc-events.tsv")
        events.insert(0, dict(events[0], index=6, ticks=events[0]["ticks"] - 1))
        self.write_collector_phase_events([list(item.values()) for item in events])
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertIn("overlapping-collector-start", result["status"])
        self.assertEqual(result["gcCycles"][0]["collectorPhaseTiming"]["status"], "OBSERVED")

    def test_equal_tick_reordered_phases_keep_input_order_and_stay_uncovered(self):
        start = 222 * 16000 - 15000
        self.write_collector_phase_events([[index, start, kind, 0, 1]
                                          for index, kind in enumerate((0, 2, 1, 3, 4, 5))])
        timing = ANALYSIS.analyze_role(self.source, "B")["gcCycles"][0]["collectorPhaseTiming"]
        self.assertEqual(timing["status"], "UNCOVERED(collector-phase-boundaries)")
        self.assertIsNone(timing["phaseMs"])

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

    def test_projectile_tick_method_bits_keep_specific_execution_scope(self):
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 1024}), ["TickProjectileSync"])
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 2048}), ["TickProjectileReflectionTransport"])
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 4096}), ["RefreshResourceTelemetry"])

    def test_audio_slot_name_follows_the_recorded_inbox_mode_not_current_default(self):
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread activeScopes".split(),
                         [[0, 222 * 16000 - 15000, 0, 0, 1, 8192], [1, 222 * 16000 - 50, 5, 0, 1, 8192]])
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 2, "gcWritten": 2, "marks": 3120, "marksWritten": 3120, "audioInboxRequested": True})
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["gcCycles"][0]["activeAtStart"], ["AuthoredAudioDeliveryInbox.Receive"])
        self.assertEqual(result["gcCycles"][0]["activeAtEnd"], ["AuthoredAudioDeliveryInbox.Receive"])
        self.assertEqual(ANALYSIS.scope_names({"activeScopes": 8192}), ["AuthoredAudioDeliveryWire.Validate"])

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

    def add_update_phases(self, omit_scope=None):
        marks = ANALYSIS.read_table(self.source / "native-gc-marks.tsv")
        rows = [[mark[key] for key in ("index", "ticks", "sampleEndTicks", "sourceTicks", "usedBytes", "capacityBytes",
                                      "scope", "frame", "thread", "camera")] for mark in marks]
        for frame in range(221, 3221):
            for offset, scope in enumerate(ANALYSIS.UPDATE_SCOPE_ORDER):
                if scope == omit_scope:
                    continue
                rows.append([len(rows), frame * 16000 - 1000 + offset * 20, frame * 16000 - 999 + offset * 20,
                             0, frame * 4096 - 1000 + offset * 32, 20000000, scope, frame, 1, 0])
        rows.sort(key=lambda row: row[1])
        self.write_table("native-gc-marks.tsv", "index ticks sampleEndTicks sourceTicks usedBytes capacityBytes scope frame thread camera".split(), rows)
        self.write_json("native-gc-status.json", {"status": "RECORDED", "clockFrequency": 1000000,
            "gcEvents": 2, "gcWritten": 2, "marks": len(rows), "marksWritten": len(rows), "updatePhasesRequested": True})
        self.write_table("native-gc-events.tsv", "index ticks kind generation thread".split(),
                         [[0, 222 * 16000 - 730, 0, 0, 1], [1, 222 * 16000 - 710, 5, 0, 1]])

    def test_update_phases_close_without_losing_parent_update_or_gc_overlap(self):
        self.add_update_phases()
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["updatePhaseClosedFrames"], 3000)
        self.assertEqual(result["nativeTimeLedgerClosedFrames"], 3000)
        self.assertEqual(result["nativeNetLedgerClosedFrames"], 3000)
        self.assertAlmostEqual(result["phaseTotals"]["productUpdate"]["wallMs"], 1680)
        self.assertEqual(result["phaseTotals"]["productUpdate"]["segments"], 3000)
        self.assertEqual(result["phaseTotals"]["productUpdate"]["netUsedBytes"], 2688000)
        self.assertTrue(all(value["segments"] == 3000 for value in result["updatePhaseTotals"].values()))
        self.assertAlmostEqual(result["updatePhaseTotals"]["vitals"]["collectorOverlapMs"], .01)
        self.assertAlmostEqual(result["updatePhaseTotals"]["profileMarkVitals"]["collectorOverlapMs"], .01)

    def test_missing_update_boundary_stays_uncovered_and_does_not_close(self):
        self.add_update_phases(omit_scope=22)
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertIn("update-phase-boundaries", result["status"])
        self.assertIn("update-phase-ledger-not-closed", result["status"])
        self.assertEqual(result["updatePhaseClosedFrames"], 0)

    def test_legacy_table_has_no_invented_update_subdivisions(self):
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertFalse(result["updatePhasesRequested"])
        self.assertIsNone(result["updatePhaseTotals"])
        self.assertEqual(result["updatePhaseClosedFrames"], 0)

    def test_zero_width_phase_and_negative_used_delta_preserve_signed_closure(self):
        self.add_update_phases()
        path = self.source / "native-gc-marks.tsv"
        rows = ANALYSIS.read_table(path)
        previous = next(row for row in rows if row["frame"] == 222 and row["scope"] == 21)
        target = next(row for row in rows if row["frame"] == 222 and row["scope"] == 22)
        target["ticks"] = previous["ticks"]
        target["sampleEndTicks"] = previous["sampleEndTicks"]
        target["usedBytes"] = previous["usedBytes"] - 4096
        self.write_table("native-gc-marks.tsv", list(rows[0]), [list(row.values()) for row in rows])
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["updatePhaseClosedFrames"], 3000)
        phase = result["updatePhaseTotals"]["vitals"]
        self.assertEqual(phase["negativeSegments"], 1)
        self.assertEqual(phase["positiveNetUsedBytes"], 2999 * 32)
        self.assertEqual(phase["netUsedBytes"], 2999 * 32 - 4096)
        self.assertAlmostEqual(phase["wallMs"], 2999 * .02)
        parent = result["phaseTotals"]["productUpdate"]
        self.assertEqual(parent["positiveNetUsedBytes"], 2688000)
        self.assertEqual(parent["negativeSegments"], 0)
        self.assertEqual(parent["segments"], 3000)

    def test_duplicate_phase_boundary_is_uncovered_even_when_totals_telescope(self):
        self.add_update_phases()
        rows = ANALYSIS.read_table(self.source / "native-gc-marks.tsv")
        target = next(row for row in rows if row["frame"] == 222 and row["scope"] == 22)
        duplicate = dict(target, index=len(rows), ticks=target["ticks"] + 2, sampleEndTicks=target["ticks"] + 3)
        rows.append(duplicate)
        rows.sort(key=lambda row: row["ticks"])
        self.write_table("native-gc-marks.tsv", list(rows[0]), [list(row.values()) for row in rows])
        status = json.loads((self.source / "native-gc-status.json").read_text())
        status.update(marks=len(rows), marksWritten=len(rows))
        self.write_json("native-gc-status.json", status)
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertIn("update-phase-boundaries", result["status"])
        self.assertLess(result["updatePhaseClosedFrames"], 3000)

    def test_interleaved_non_phase_mark_cannot_fake_full_phase_closure(self):
        self.add_update_phases()
        rows = ANALYSIS.read_table(self.source / "native-gc-marks.tsv")
        target = next(row for row in rows if row["frame"] == 222 and row["scope"] == 22)
        extra = dict(target, index=len(rows), scope=6, ticks=target["ticks"] + 2, sampleEndTicks=target["ticks"] + 3)
        rows.append(extra)
        rows.sort(key=lambda row: row["ticks"])
        self.write_table("native-gc-marks.tsv", list(rows[0]), [list(row.values()) for row in rows])
        status = json.loads((self.source / "native-gc-status.json").read_text())
        status.update(marks=len(rows), marksWritten=len(rows))
        self.write_json("native-gc-status.json", status)
        result = ANALYSIS.analyze_role(self.source, "B")
        self.assertIn("update-phase-ledger-not-closed", result["status"])
        self.assertEqual(result["updatePhaseClosedFrames"], 2999)


if __name__ == "__main__":
    unittest.main()
