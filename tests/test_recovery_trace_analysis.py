"""恢复诊断的合成算术与接线检查；不编译C#，不当原生证据。"""

import ast
import importlib.util
from pathlib import Path
import re
import unittest
from unittest.mock import mock_open, patch


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("analyze_recovery_trace", ROOT / "tools/analyze_recovery_trace.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


def frame(frame_id, start, end, heap_start=1000, heap_end=1100, gc_start=0, gc_end=0, loading_start=0, loading_end=0):
    return dict(zip(ANALYSIS.FRAME_COLUMNS, [frame_id, frame_id - 1, start, end, loading_start, loading_end,
        heap_start, heap_end, gc_start, gc_end, gc_start, gc_end, gc_start, gc_end, 2, 10, 0, 0, 0, 0, 1, 1]))


def span(span_id, parent, method, entry_frame, start, end, heap_start=1000, heap_end=1020, gc_start=0, gc_end=0, fault=0, is_client=1, result=-1):
    return dict(zip(ANALYSIS.SPAN_COLUMNS, [span_id, parent, method, entry_frame, start, end,
        heap_start, heap_end, gc_start, gc_end, gc_start, gc_end, gc_start, gc_end, fault, is_client, result]))


def status(frames, spans):
    return {"state": "closed", "role": "B", "stopwatchFrequency": 1000, "methods": 6,
            "frameRows": len(frames), "spanRows": len(spans), "droppedFrames": 0, "droppedSpans": 0,
            "offThreadCalls": 0, "activeSpan": 0}


def analyze(frames, spans, **kwargs):
    return ANALYSIS.analyze(frames, spans, status(frames, spans), 0, 10000, warmup=0, take=len(frames), **kwargs)


class RecoveryTraceAnalysisTests(unittest.TestCase):
    def test_nested_inclusive_not_double_counted(self):
        frames = [frame(11, 100, 200)]
        spans = [span(1, 0, 0, 11, 110, 180), span(2, 1, 1, 11, 120, 170), span(3, 2, 4, 11, 130, 160)]
        result = analyze(frames, spans)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["longFrames"][0]["instrumentedRootMs"], 70)
        self.assertEqual(result["methods"]["TickClientRecovery"]["selfMs"]["mean"], 20)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["selfMs"]["mean"], 20)
        self.assertEqual(result["longFrames"][0]["uncoveredMs"], 28)

    def test_entry_unity_frame_is_not_the_interval_identifier(self):
        frames = [frame(11, 100, 200), frame(12, 200, 300)]
        spans = [span(1, 0, 1, 11, 210, 230)]
        result = analyze(frames, spans)
        self.assertEqual(result["longFrames"][0]["spanIds"], [])
        self.assertEqual(result["longFrames"][1]["spanIds"], [1])

    def test_signed_heap_and_gc_not_summed_over_nested_spans(self):
        frames = [frame(11, 100, 250, heap_start=1000, heap_end=900, gc_end=1)]
        spans = [span(1, 0, 0, 11, 110, 230, heap_end=900, gc_end=1), span(2, 1, 1, 11, 120, 220, heap_end=900, gc_end=1)]
        result = analyze(frames, spans)
        self.assertEqual(result["gcDeltas"], [1, 1, 1])
        self.assertEqual(result["longFrames"][0]["instrumentedRootNetHeapBytes"], -100)
        self.assertEqual(result["longFrames"][0]["uncoveredNetHeapBytes"], -10)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["netHeapBytes"]["mean"], -100)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["signedNetHeapBytes"], -100)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["positiveNetHeapBytes"], 0)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["negativeHeapCalls"], 1)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["positiveNetKiBPerCall"], 0)

    def test_loading_on_either_boundary_and_exact_warmup(self):
        frames = [frame(index, index * 100, (index + 1) * 100) for index in range(1, 7)]
        frames[1]["loadingEnd"] = 1
        frames[2]["loadingStart"] = 1
        result = ANALYSIS.analyze(frames, [], status(frames, []), 1, 6, warmup=2, take=2)
        self.assertEqual(result["selection"]["loadingExcluded"], 2)
        self.assertEqual([row["frame"] for row in result["longFrames"]], [5, 6])

    def test_quantiles_use_nearest_rank_and_strict_threshold(self):
        self.assertEqual(ANALYSIS.distribution([100, 1, 10, 50])["p50"], 10)
        result = analyze([frame(1, 0, 50), frame(2, 50, 150), frame(3, 150, 251)], [])
        self.assertEqual(result["over50"], 2)
        self.assertEqual(result["over100"], 1)

    def test_span_crossing_frame_boundary_is_uncovered(self):
        result = analyze([frame(1, 0, 100), frame(2, 100, 200)], [span(1, 0, 1, 1, 90, 110)])
        self.assertEqual(result["status"], "UNCOVERED")
        self.assertEqual(result["unmatchedSpanIds"], [1])
        self.assertTrue(all(row["instrumentedRootMs"] == 0 for row in result["longFrames"]))

    def test_missing_parent_is_not_treated_as_root(self):
        result = analyze([frame(1, 0, 100)], [span(2, 1, 4, 1, 20, 40)])
        self.assertIn("UNCOVERED(missing-parent-span)", result["reasons"])
        self.assertEqual(result["longFrames"][0]["instrumentedRootMs"], 0)

    def test_incomplete_and_dropped_records_not_passed(self):
        frames = [frame(1, 0, 100)]
        receipt = status(frames, [])
        receipt.update(state="installed", droppedSpans=1, offThreadCalls=1, frameRows=0)
        result = ANALYSIS.analyze(frames, [], receipt, 1, 1, 0, 2)
        self.assertEqual(result["status"], "UNCOVERED")
        self.assertIsNone(result["methods"]["WriteRecoveryFile"]["inclusiveMs"])
        self.assertIn("UNCOVERED(insufficient-frames=1/2)", result["reasons"])

    def test_invalid_interval_and_negative_gc_rejected(self):
        with self.assertRaisesRegex(ValueError, "frame-order"):
            analyze([frame(1, 100, 90)], [])
        with self.assertRaisesRegex(ValueError, "gc-counter-decrease"):
            analyze([frame(1, 0, 100, gc_start=2, gc_end=1)], [])

    def test_exception_span_remains_visible(self):
        result = analyze([frame(1, 0, 150)], [span(1, 0, 4, 1, 10, 120, fault=1)])
        self.assertEqual(result["methods"]["WriteRecoveryFile"]["faultedCalls"], 1)
        self.assertEqual(result["longFrames"][0]["faultedSpans"], 1)

    def test_shared_write_and_caught_failure_have_distinct_provenance(self):
        frames = [frame(1, 0, 150)]
        spans = [span(1, 0, 0, 1, 10, 100), span(2, 1, 1, 1, 20, 90, result=0),
                 span(3, 2, 4, 1, 30, 80, fault=1), span(4, 0, 4, 1, 110, 130, is_client=0)]
        result = analyze(frames, spans)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["returnFalse"], 1)
        self.assertEqual(result["methods"]["PersistClientRecovery"]["faultedCalls"], 0)
        self.assertEqual(result["writeCallers"]["client-persist"]["calls"], 1)
        self.assertEqual(result["writeCallers"]["other-or-unobserved-caller"]["calls"], 1)

    def test_role_transition_and_nonclient_are_excluded_from_client_selection(self):
        frames = [frame(1, 0, 100), frame(2, 100, 200), frame(3, 200, 300)]
        frames[0].update(clientStart=0, clientEnd=0)
        frames[1].update(clientStart=0, clientEnd=1)
        result = ANALYSIS.analyze(frames, [], status(frames, []), 1, 3, 0, 1)
        self.assertEqual(result["selection"]["roleExcluded"], 2)
        self.assertEqual(result["longFrames"][0]["frame"], 3)
        self.assertIn("UNCOVERED(role-transition-in-range)", result["reasons"])

    def test_write_role_mismatch_and_noop_return_are_not_written_success(self):
        frames = [frame(1, 0, 150)]
        spans = [span(1, 0, 1, 1, 10, 100, result=1), span(2, 1, 4, 1, 20, 80, is_client=0)]
        result = analyze(frames, spans)
        self.assertNotIn("client-persist", result["writeCallers"])
        self.assertEqual(result["methods"]["WriteRecoveryFile"]["calls"], 0)
        self.assertIn("UNCOVERED(span-role-differs-from-frame)", result["reasons"])
        result = analyze(frames, spans[:1])
        self.assertEqual(result["methods"]["PersistClientRecovery"]["returnTrue"], 1)
        self.assertEqual(result["writeCallers"], {})

    def test_span_gc_outside_containing_frame_is_uncovered(self):
        result = analyze([frame(1, 0, 150)], [span(1, 0, 1, 1, 10, 100, gc_end=1)])
        self.assertIn("UNCOVERED(span-frame-gc-boundary-mismatch)", result["reasons"])

    def test_unselected_startup_and_tail_spans_do_not_reject_complete_middle(self):
        frames = [frame(1, 100, 200), frame(2, 200, 300)]
        spans = [span(1, 0, 0, 1, 90, 99), span(2, 0, 0, 3, 310, 350)]
        result = analyze(frames, spans)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["unmatchedSpanIds"], [1, 2])
        self.assertEqual(result["unmatchedSelectedSpanIds"], [])

    def test_schema_and_numeric_table_validation(self):
        content = "\t".join(ANALYSIS.SPAN_COLUMNS) + "\n" + "\t".join(str(value) for value in span(1, 0, 1, 2, 10, 20).values()) + "\n"
        with patch.object(Path, "open", mock_open(read_data=content)):
            self.assertEqual(ANALYSIS.read_table(Path("spans.tsv"), ANALYSIS.SPAN_COLUMNS)[0]["span"], 1)
        with patch.object(Path, "open", mock_open(read_data="wrong\n")):
            with self.assertRaisesRegex(ValueError, "schema"):
                ANALYSIS.read_table(Path("spans.tsv"), ANALYSIS.SPAN_COLUMNS)

    def test_csharp_headers_match_and_fixture_registration_exists(self):
        tracer = (ROOT / "tests/RealPlayRecoveryTrace.cs").read_text(encoding="utf8")
        for name, expected in (("FrameHeader", ANALYSIS.FRAME_COLUMNS), ("SpanHeader", ANALYSIS.SPAN_COLUMNS)):
            literal = re.search(rf'const string {name} = ("[^\n]+?");', tracer)[1]
            self.assertEqual(ast.literal_eval(literal).split("\t"), expected)
        runner = (ROOT / "tests/run_real_play_probe.ps1").read_text(encoding="utf-8-sig")
        self.assertEqual(runner.count("'RealPlayRecoveryTrace.cs'"), 2)
        probe = (ROOT / "tests/RealPlayProbe.cs").read_text(encoding="utf-8-sig")
        self.assertEqual(probe.count("RealPlayRecoveryTrace.Install("), 1)
        self.assertEqual(probe.count("RealPlayRecoveryTrace.MarkLate("), 1)
        self.assertEqual(probe.count("RealPlayRecoveryTrace.Close();"), 1)
        self.assertLess(probe.index("ObserveHeapSpike(heapBytes, frameMs);"), probe.index("RealPlayRecoveryTrace.MarkLate("))
        self.assertLess(tracer.index('GetEnvironmentVariable("ETGM_RECOVERY_TRACE")'), tracer.index("new FileStream"))
        self.assertIn("return __exception;", tracer)

    def test_capture_detail_reuses_slots_without_inventing_write_calls(self):
        frames = [frame(11, 100, 250)]
        spans = [span(1, 0, 0, 11, 110, 240), span(2, 1, 1, 11, 120, 230),
                 span(3, 2, 2, 11, 125, 215), span(4, 3, 4, 11, 130, 210),
                 span(5, 4, 5, 11, 140, 160), span(6, 4, 5, 11, 170, 200)]
        receipt = status(frames, spans)
        receipt["captureDetailRequested"] = True
        result = ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertTrue(result["captureDetailRequested"])
        self.assertNotIn("WriteRecoveryFile", result["methods"])
        self.assertNotIn("PackRecoveryFile", result["methods"])
        self.assertEqual(result["writeCallers"], {})
        self.assertEqual(result["methods"]["CaptureRecoveryEquipment"]["calls"], 2)
        self.assertEqual(result["methods"]["CaptureRecoveryEquipment"]["positiveNetHeapBytes"], 40)
        self.assertEqual(result["methods"]["CaptureRecoveryEquipment"]["positiveNetKiBPerFrame"], 40 / 1024)
        self.assertEqual(result["methods"]["CaptureRecoveryEquipment"]["positiveNetKiBPerCall"], 20 / 1024)
        self.assertEqual(result["methods"]["CaptureRecoveryInventory"]["selfMs"]["mean"], 30)
        self.assertEqual(result["methods"]["CaptureClientJournal"]["selfMs"]["mean"], 10)

    def test_old_recording_does_not_relabel_write_or_pack_slots(self):
        result = analyze([frame(1, 0, 150)], [span(1, 0, 4, 1, 10, 80)])
        self.assertFalse(result["captureDetailRequested"])
        self.assertIn("WriteRecoveryFile", result["methods"])
        self.assertNotIn("CaptureRecoveryInventory", result["methods"])

    def test_capture_detail_hooks_are_default_off_and_validate_actual_signatures(self):
        tracer = (ROOT / "tests/RealPlayRecoveryTrace.cs").read_text(encoding="utf-8")
        self.assertIn('GetEnvironmentVariable("ETGM_RECOVERY_CAPTURE_DETAIL") == "1"', tracer)
        self.assertIn('captureDetail ? "CaptureRecoveryInventory" : "WriteRecoveryFile"', tracer)
        self.assertIn('challengeDetail ? "get_ChallengeModeType" : captureDetail ? "CaptureRecoveryEquipment" : "PackRecoveryFile"', tracer)
        self.assertIn('new Type[] { typeof(PlayerController) }', tracer)
        self.assertIn('new Type[] { typeof(PickupObject) }', tracer)
        self.assertIn('GetNestedType("RecoveryInventory", BindingFlags.NonPublic)', tracer)
        self.assertIn('GetNestedType("RecoveryEquipment", BindingFlags.NonPublic)', tracer)
        self.assertIn('methods[index].ReturnType != returns[index]', tracer)

    def test_challenge_detail_reuses_slot_and_does_not_relabel_equipment(self):
        frames = [frame(11, 100, 250)]
        spans = [span(1, 0, 4, 11, 110, 240), span(2, 1, 5, 11, 130, 210)]
        receipt = status(frames, spans)
        receipt.update(captureDetailRequested=True, challengeDetailRequested=True)
        result = ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertNotIn("CaptureRecoveryEquipment", result["methods"])
        self.assertEqual(result["methods"]["ChallengeManager.get_ChallengeModeType"]["calls"], 1)
        self.assertEqual(result["methods"]["CaptureRecoveryInventory"]["selfMs"]["mean"], 50)
        receipt["challengeDetailRequested"] = False
        old = ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        self.assertIn("CaptureRecoveryEquipment", old["methods"])
        self.assertNotIn("ChallengeManager.get_ChallengeModeType", old["methods"])

    def test_challenge_detail_requires_capture_mode_and_real_getter_owner(self):
        receipt = status([], [])
        receipt["challengeDetailRequested"] = True
        with self.assertRaisesRegex(ValueError, "challenge-detail-without-capture"):
            ANALYSIS.analyze([], [], receipt, 0, 10000, warmup=0, take=1)
        tracer = (ROOT / "tests/RealPlayRecoveryTrace.cs").read_text(encoding="utf-8")
        self.assertIn('challengeDetail = captureDetail && Environment.GetEnvironmentVariable("ETGM_RECOVERY_CHALLENGE_DETAIL") == "1"', tracer)
        self.assertIn('challengeDetail && index == 5 ? typeof(ChallengeManager) : productType', tracer)
        self.assertIn('challengeDetail ? typeof(ChallengeModeType)', tracer)

    def test_challenge_modes_preserve_unknown_and_all_native_enum_values(self):
        frames = [frame(11, 100, 250)]
        spans = [span(index + 1, 0, 5, 11, 110 + index * 20, 120 + index * 20, result=value)
                 for index, value in enumerate((-1, 0, 1, 2, 3))]
        receipt = status(frames, spans)
        receipt.update(captureDetailRequested=True, challengeDetailRequested=True)
        result = ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        self.assertEqual(result["methods"]["ChallengeManager.get_ChallengeModeType"]["returnModes"],
                         {"-1": 1, "0": 1, "1": 1, "2": 1, "3": 1})
        spans[0]["result"] = 4
        with self.assertRaisesRegex(ValueError, "span-result-or-role"):
            ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)

    def test_challenge_result_hook_keeps_exception_and_typed_enum(self):
        tracer = (ROOT / "tests/RealPlayRecoveryTrace.cs").read_text(encoding="utf-8")
        self.assertIn('LeaveChallenge(Exception __exception, SpanState __state, ChallengeModeType __result)', tracer)
        self.assertIn('__exception == null ? (int)__result : -1', tracer)

    def test_instance_anchor_reports_absent_getter_without_inventing_old_anchors(self):
        frames = [frame(11, 100, 250)]
        spans = [span(1, 0, 5, 11, 110, 210, result=0)]
        receipt = status(frames, spans)
        receipt.update(captureDetailRequested=True, challengeDetailRequested=True, instanceAnchorRequested=True)
        with self.assertRaisesRegex(ValueError, "challenge-instance-anchor"):
            ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        spans[0].update(challengeInstanceBefore=0, challengeInstanceAfter=0)
        result = ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        self.assertEqual(result["methods"]["ChallengeManager.get_ChallengeModeType"]["instanceTransitions"], {"0->0": 1})
        receipt["instanceAnchorRequested"] = False
        old = ANALYSIS.analyze(frames, spans, receipt, 0, 10000, warmup=0, take=1)
        self.assertIsNone(old["methods"]["ChallengeManager.get_ChallengeModeType"]["instanceTransitions"])

    def test_instance_anchor_is_opt_in_and_outside_getter_time_bracket(self):
        tracer = (ROOT / "tests/RealPlayRecoveryTrace.cs").read_text(encoding="utf-8")
        self.assertIn('instanceAnchor = challengeDetail && Environment.GetEnvironmentVariable("ETGM_RECOVERY_INSTANCE_ANCHOR") == "1"', tracer)
        enter = tracer.split("private static void Enter", 1)[1].split("private static Exception Leave", 1)[0]
        self.assertLess(enter.index("challengeInstanceField.GetValue(null)"), enter.index("__state.Start = Capture();"))
        complete = tracer.split("private static void Complete", 1)[1].split("public static void MarkLate", 1)[0]
        self.assertLess(complete.index("Point end = Capture();"), complete.index("challengeInstanceField.GetValue(null)"))


if __name__ == "__main__":
    unittest.main()
