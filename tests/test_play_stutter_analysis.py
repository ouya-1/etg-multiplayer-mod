"""只用合成日志，验证计数口径，不启动游戏或读玩家存档。"""

import importlib.util
from pathlib import Path
import unittest


SPEC = importlib.util.spec_from_file_location("analyze_play_stutter", Path(__file__).resolve().parents[1] / "tools" / "analyze_play_stutter.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


def frame(stamp, elapsed, count, over100, average=10, p99=20):
    return f"12:00:{stamp} FRAME-STATS t={elapsed} frames={count} window=4096 over100Total={over100} avgMs={average} p95Ms=15 p99Ms={p99} over50=100 over100=10 maxMs=150"


def fixture():
    return [
        "12:00:00.000 EtG Multiplayer v0.151.0 protocol 151 initialized (host)",
        "12:00:01.000 FLOOR-TRANSITION floor=1 stage=descriptor-accepted ",
        "12:00:02.000 PROFILE load end frame=10 phases=1 spanMs=1000",
        "12:00:03.000 FLOOR-TRANSITION floor=1 stage=native-ready ",
        frame("04.000", 4, 10000, 50),
        frame("05.000", 5, 10100, 51),
        frame("06.000", 6, 10200, 52),
        "12:00:07.000 PROFILE window=10s frames=100 plugin=100ms worst=100ms",
        "12:00:07.000 PROFILE   phases: session=80ms combat=20ms",
        "12:00:07.001 TICKS window=10s frames=100 worst=sess:TickSession avg=0.8ms",
        "12:00:08.000 ALLOC-ATTR role=client t=8 win=10s frames=100 modKB/f=10 otherKB/f=2 preKB/f=8 midKB/f=1 tailKB/f=1 postUpdKB/f=1 renderKB/f=1 gc=2",
        "12:00:09.000 TICKS window=10s frames=200 worst=sess:TickClientRecovery avg=0.4ms",
        "12:00:10.000 ALLOC-ATTR role=client t=10 win=10s frames=200 modKB/f=20 otherKB/f=4 preKB/f=16 midKB/f=2 tailKB/f=2 postUpdKB/f=2 renderKB/f=2 gc=3",
        frame("11.000", 11, 15000, 56, p99=30),
        frame("12.000", 12, 15500, 57, p99=40),
        "12:00:13.000 Returned to the foyer after the run; the session stays connected.",
        frame("14.000", 14, 16000, 58),
        "12:00:15.000 [ALLOC-SPIKE] role=host t=9 wallMs=150 engineMs=5 gc0=1 heapDelta=-100",
        "12:00:15.000 [ALLOC-SPIKE] role=host t=13 wallMs=900 engineMs=5 gc0=1 heapDelta=-200",
        "12:00:15.000 [ALLOC-SPIKE-HEAPMAX] role=host t=9 wallMs=150 gc0=1 heapDelta=-100",
    ]


class PlayStutterTests(unittest.TestCase):
    def test_log_volume_counts_only_floor_interior_including_multiline_utf8_and_crlf(self):
        lines = [line.encode("utf-8") + b"\r\n" for line in fixture()]
        lines.insert(12, "续行\r\n".encode("utf-8"))
        lines[0] = b"\xef\xbb\xbf" + lines[0]
        section = lines[7:16]
        counts = ANALYSIS.summarize(ANALYSIS.parse_log(lines))["interior_counts"]
        self.assertEqual(counts["log_bytes"], sum(map(len, section)))
        self.assertEqual(counts["log_lines"], len(section))
        self.assertEqual(counts["log_lines_per_second"], len(section) / 6)
        self.assertEqual(counts["log_bytes_per_second"], round(sum(map(len, section)) / 6, 3))
        empty = ANALYSIS.summarize(ANALYSIS.parse_log([]))["interior_counts"]
        self.assertIsNone(empty["log_bytes_per_second"])

    def test_nested_combat_window_coverage_and_weighting(self):
        lines = fixture()
        before = next(index for index, line in enumerate(lines) if "12:00:07.000 PROFILE window=" in line)
        lines[before:before] = ["12:00:06.500 PROFILE window=10s frames=100 plugin=30ms worst=60ms"]
        extra = ["12:00:07.000 PROFILE   combat-part=telegraphs n=4 total=12.000ms max=4.000ms peakFrame=42",
                 "12:00:07.500 PROFILE window=10s frames=20 plugin=20ms worst=31ms",
                 "12:00:07.500 PROFILE   combat-part=telegraphs n=8 total=6.000ms max=2.000ms peakFrame=44"]
        where = next(index for index, line in enumerate(lines) if "PROFILE   phases:" in line) + 1
        lines[where:where] = extra
        report = ANALYSIS.summarize(ANALYSIS.parse_log(lines))["profile_coverage"]
        self.assertEqual(report["nested_combat_parts"]["telegraphs"],
                         {"reported_windows": 2, "calls": 12, "total_ms": 18.0, "ms_per_call": 1.5})
        self.assertIsNone(report["nested_combat_parts"]["bossPresentation"]["total_ms"])
        self.assertNotIn("telegraphs", report["phase_ms_reported_top8_only"])

    def test_compact_and_detailed_combat_profiles_keep_identical_samples(self):
        heading = ["12:00:00.000 PROFILE window=10s frames=101 plugin=20ms worst=23ms"]
        old = ["12:00:00.000 PROFILE   combat-part=telegraphs n=3 total=0.001ms max=0.001ms peakFrame=98",
               "12:00:00.001 PROFILE   combat-part=bossPresentation n=101 total=2.390ms max=0.157ms peakFrame=23"]
        packed = ["12:00:00.001 PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"
                  " core,101,8.300,2.155,16 telegraphs,3,0.001,0.001,98 bossPresentation,101,2.390,0.157,23"]
        legacy = ANALYSIS.parse_log(heading + old)["profiles"][0]["combat_parts"]
        self.assertEqual(ANALYSIS.parse_log(heading + packed)["profiles"][0]["combat_parts"], legacy)

    def test_floor_elapsed_uses_source_time_across_midnight_and_wall_clock_changes(self):
        for begin_stamp, end_stamp, duration in (
            ("23:59:59.000", "00:00:05.000", 6.0),
            ("12:00:06.000", "11:59:12.000", 6.0),
            ("12:00:06.000", "12:00:12.000", 172806.0),
        ):
            with self.subTest(begin=begin_stamp, end=end_stamp, duration=duration):
                lines = fixture()
                lines[6] = lines[6].replace("12:00:06.000", begin_stamp)
                lines[14] = lines[14].replace("12:00:12.000", end_stamp).replace("t=12 ", f"t={6 + duration} ")
                result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
                self.assertEqual(result["floor_interiors"][0]["elapsed_seconds"], duration)
                self.assertEqual(result["interior_counts"]["elapsed_seconds"], duration)
                self.assertEqual(result["interior_counts"]["frames"], 5300)

    def test_orphan_ready_in_excerpt_does_not_create_floor_or_lose_following_run(self):
        excerpt = fixture()[3:]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(excerpt))
        self.assertEqual(result["floor_interiors"], [])
        self.assertEqual(result["interior_counts"]["frames"], 0)
        result = ANALYSIS.summarize(ANALYSIS.parse_log(excerpt + fixture()))
        self.assertEqual(len(result["floor_interiors"]), 1)
        self.assertEqual(result["interior_counts"]["frames"], 5300)

    def test_cumulative_differences_not_overlapping_ring_counts(self):
        result = ANALYSIS.summarize(ANALYSIS.parse_log(fixture()))
        self.assertEqual(result["interior_counts"]["frames"], 5300)
        self.assertEqual(result["interior_counts"]["over100"], 5)
        self.assertIsNone(result["interior_counts"]["over50"])
        self.assertIsNone(result["interior_counts"]["p99_ms"])
        self.assertEqual(result["rolling_report_values_not_global_frame_percentiles"]["p99Ms"]["count"], 2)
        self.assertEqual(result["worst_p99_ring"]["p99Ms"], 40)

    def test_missing_profile_not_zero_and_previous_window_required(self):
        result = ANALYSIS.summarize(ANALYSIS.parse_log(fixture()))
        self.assertEqual(result["profile_coverage"]["reported_windows"], 0)
        self.assertEqual(result["profile_coverage"]["tick_windows"], 1)
        self.assertEqual(result["profile_coverage"]["tick_frames"], 200)
        self.assertIsNone(result["profile_coverage"]["plugin_ms_per_reported_frame"])
        self.assertEqual(result["positive_net_heap_windows_not_allocation_bytes"]["gc0_delta_sum"], 3)

    def test_exit_role_and_flush_stamp_do_not_reassign_event(self):
        result = ANALYSIS.summarize(ANALYSIS.parse_log(fixture()))
        self.assertEqual(result["spikes"][0]["floor_by_bracketing_anchors"], 1)
        self.assertIsNone(result["spikes"][1]["floor_by_bracketing_anchors"])
        self.assertEqual(result["bracketed_floor_top_samples"]["count"], 1)
        self.assertEqual(result["bracketed_floor_top_samples"]["gc0_positive"], 1)

    def test_native_load_within_descriptor_does_not_add_floor(self):
        lines = fixture()
        lines.insert(2, "12:00:01.500 FLOOR-NATIVE-STAGE floor=1 stage=GameManager.LoadNextLevelAsync_CR status=created ")
        result = ANALYSIS.parse_log(lines)
        self.assertEqual(len(result["floors"]), 1)
        self.assertEqual(result["floors"][0]["ready_stamp"], "12:00:03.000")

    def test_old_ring_and_insufficient_warmup_remain_uncovered(self):
        result = ANALYSIS.summarize(ANALYSIS.parse_log(fixture()[:6]))
        self.assertEqual(result["interior_counts"]["frames"], 0)
        self.assertIsNone(result["worst_p99_ring"])
        self.assertIsNone(ANALYSIS.spread([]))

    def test_sensitive_unselected_text_is_not_preserved(self):
        lines = fixture()
        lines.insert(0, "11:59:00.000 Player display name: private_name")
        lines.insert(1, "11:59:01.000 LINK peer=192.0.2.1:7777 id=12345678901234567")
        result = str(ANALYSIS.summarize(ANALYSIS.parse_log(lines)))
        self.assertNotIn("private_name", result)
        self.assertNotIn("192.0.2.1", result)
        self.assertNotIn("12345678901234567", result)

    def test_focus_installation_is_not_focus_observation(self):
        result = ANALYSIS.parse_log([
            "12:00:00.000 BACKGROUND-INPUT-GUARD installed enabled=1",
            "12:00:01.000 BACKGROUND-INPUT-GUARD active focused=0",
            "12:00:02.000 BACKGROUND-INPUT-GUARD inactive focused=1",
        ])
        self.assertEqual([row["focused"] for row in result["focus"]], [0, 1])

    def test_rate_limited_errors_and_network_fields_keep_their_scope(self):
        lines = fixture() + [
            "12:00:16.000 Goop op apply fault: kind=13 (TargetInvocationException)",
            "12:00:17.000 [diag] link=Connected, listen=7777, hosting=False, mySlot=1, peers=1, g=gp=0:gx613:gl0",
            "12:00:18.000 SLOW PACKET outer=0x0F inner=0xAD len=100 ms=150.25",
            "12:00:19.000 LINK peer=192.0.2.1:7777 slot=0 rxMs=2 rtt=150 txMs=0",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        self.assertEqual(result["goop_fault_counter_maximum"]["count"], 613)
        self.assertEqual(result["exception_log_lines_not_event_totals"]["categories"]["goop-op-apply"], 1)
        self.assertEqual(result["slow_packet_logged_samples_all_file"]["maximum"]["ms"], 150.25)
        self.assertIsNone(result["link_poll_values_not_packet_latencies"]["rtt"])
        self.assertNotIn("192.0.2.1", str(result))

    def test_spike_anchors_cover_start_not_only_settlement(self):
        lines = fixture()
        lines.insert(2, frame("01.500", 1.5, 8000, 40))
        lines.append("12:00:20.000 [ALLOC-SPIKE] role=host t=6.5 wallMs=5000 engineMs=4 gc0=1 heapDelta=-100")
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        self.assertIsNone(result["spikes"][-1]["floor_by_bracketing_anchors"])

    def test_all_file_tick_denominator_does_not_replace_complete_interior(self):
        result = ANALYSIS.summarize(ANALYSIS.parse_log(fixture()))
        self.assertEqual(result["all_file_ticks_not_interior"]["windows"], 2)
        self.assertEqual(result["profile_coverage"]["tick_windows"], 1)
        self.assertEqual(result["all_file_ticks_not_interior"]["session_tail_winner_windows"]["sess:TickSession"], 1)

    def test_absolute_heap_samples_keep_variants_and_post_collection_estimates(self):
        lines = fixture() + [
            "12:00:16.000 [ALLOC-SPIKE] role=host t=9 wallMs=179.2 gc0=1 heapDelta=-106450944 usedMB=441.3 heapSizeMB=557.2",
            "12:00:17.000 [ALLOC-SPIKE-LOADING] role=host t=9 wallMs=3000 gc0=0 heapDelta=500 usedMB=100 heapSizeMB=200",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        ordinary = result["absolute_heap_top_samples_not_live_set"]["ALLOC-SPIKE"]
        self.assertEqual(ordinary["count"], 3)
        self.assertEqual(ordinary["usedMB"]["count"], 1)
        self.assertEqual(ordinary["usedMB"]["max"], 441.3)
        self.assertEqual(result["absolute_heap_top_samples_not_live_set"]["ALLOC-SPIKE-LOADING"]["count"], 1)

    def test_tick_report_role_is_separate_from_spike_dump_role(self):
        lines = fixture() + [
            "12:00:16.000 TICKS window=10s role=client frames=200 worst=sess:TickClientRecovery avg=0.3ms",
            "12:00:17.000 TICKS window=10s role=host frames=200 worst=sess:TickSteamBridge avg=0.1ms",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        roles = result["all_file_ticks_not_interior"]["by_report_role"]
        self.assertEqual(roles["client"]["windows"], 1)
        self.assertEqual(roles["host"]["windows"], 1)
        self.assertEqual(result["all_file_ticks_not_interior"]["windows"], 4)

    def test_client_detail_off_reconstructs_only_reported_worst(self):
        lines = fixture() + [
            "12:00:16.000 TICKS window=10.0s role=client frames=1000 detail=off "
            "sessTick=500.0ms tailTick=100.0ms sessPhase=501.0ms tailPhase=90.0ms residual=-9.0ms "
            "active=35/35 worst=sess:TickClientRecovery avg=0.180ms share=40.0%",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        client = result["all_file_ticks_not_interior"]["by_report_role"]["client"]
        self.assertEqual(client["detail_windows"], 0)
        reconstructed = result["client_detail_off_worst_reconstruction"]
        self.assertEqual(reconstructed["windows"], 1)
        recovery = reconstructed["by_worst"]["sess:TickClientRecovery"]
        self.assertEqual(recovery["total_ms"], 240.0)
        self.assertEqual(recovery["total_ms_min"], 240.0)

    def test_role_changes_and_detail_off_do_not_mean_zero_cost(self):
        lines = [
            "12:00:01.000 TICKS window=10.0s role=host frames=100 detail=on sessTick=10.0ms tailTick=1.0ms "
            "sessPhase=10.0ms tailPhase=1.0ms residual=0.0ms active=35/35 worst=sess:TickSteamBridge avg=0.010ms share=50.0%",
            "12:00:11.000 TICKS window=10.0s role=client frames=200 detail=off sessTick=20.0ms tailTick=2.0ms worst=sess:TickClientRecovery avg=0.100ms share=50.0%",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        roles = result["all_file_ticks_not_interior"]["by_report_role"]
        self.assertEqual(roles["host"]["detail_windows"], 1)
        self.assertEqual(roles["client"]["detail_windows"], 0)
        changes = result["all_file_ticks_not_interior"]["role_changes_in_file_order"]
        self.assertEqual([row["role"] for row in changes], ["host", "client"])

    def test_cumulative_over100_uses_deltas_not_repeated_ring_values(self):
        lines = [
            frame("01.000", 1, 4096, 6),
            frame("02.000", 2, 5000, 6),
            frame("03.000", 3, 8192, 11),
            frame("04.000", 4, 8300, 11),
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        self.assertEqual(result["interior_counts"]["over100"], 0)
        frames = ANALYSIS.parse_log(lines)["frames"]
        self.assertEqual([row["over100Total"] for row in frames], [6, 6, 11, 11])

    def test_selected_heap_wall_relationship_keeps_zero_gc_separate(self):
        lines = [
            "12:00:01.000 [ALLOC-SPIKE] role=host t=10 wallMs=100 gc0=1 heapDelta=-100 usedMB=400 heapSizeMB=500",
            "12:00:01.000 [ALLOC-SPIKE] role=host t=20 wallMs=200 gc0=1 heapDelta=-200 usedMB=450 heapSizeMB=500",
            "12:00:01.000 [ALLOC-SPIKE] role=host t=30 wallMs=300 gc0=1 heapDelta=-300 usedMB=500 heapSizeMB=500",
            "12:00:01.000 [ALLOC-SPIKE] role=host t=40 wallMs=50 gc0=0 heapDelta=0 usedMB=450 heapSizeMB=500",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        relation = result["selected_top_wall_heap_relationship"]["ALLOC-SPIKE"]
        self.assertEqual(relation["selected_samples"], 4)
        self.assertEqual(relation["gc0_positive"]["samples"], 3)
        self.assertEqual(relation["gc0_zero"]["samples"], 1)
        self.assertEqual(relation["heap_size_mb_distinct"], [500.0])
        self.assertAlmostEqual(relation["gc0_positive"]["used_vs_wall_pearson"], 1.0, places=4)

    def test_tick_role_summary_keeps_frames_and_reconstructed_worst(self):
        lines = fixture()
        lines[9] = lines[9].replace("TICKS window=10s", "TICKS window=10s role=client sessTick=80.0ms tailTick=2.0ms")
        lines[11] = lines[11].replace("TICKS window=10s", "TICKS window=10s role=client sessTick=120.0ms tailTick=10.0ms")
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        roles = result["all_file_ticks_not_interior"]["by_report_role"]
        self.assertEqual(roles["client"]["windows"], 2)
        self.assertEqual(roles["client"]["frames"], 300)
        self.assertAlmostEqual(roles["client"]["session_ms_per_frame"], 0.6667, places=4)
        self.assertAlmostEqual(roles["client"]["tail_ms_per_frame"], 0.04, places=4)

    def test_profile_phase_buckets_keep_slow_and_fast_separate(self):
        lines = [
            "12:00:01.000 PROFILE window=10s frames=1000 worst=160ms plugin=2000ms",
            "12:00:01.000 PROFILE   phases: session=500ms world=400ms ghosts=300ms combat=200ms net=100ms",
            "12:00:02.000 PROFILE window=10s frames=1000 worst=40ms plugin=1000ms",
            "12:00:02.000 PROFILE   phases: session=500ms world=200ms ghosts=150ms combat=100ms net=50ms",
        ]
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))
        buckets = result["profile_coverage"]["all_file_phase_buckets"]
        self.assertEqual(buckets["worst>=150"]["windows"], 1)
        self.assertEqual(buckets["worst<80"]["windows"], 1)
        self.assertEqual(buckets["worst>=150"]["phases"]["session"]["ms_per_frame"], 0.5)
        self.assertEqual(buckets["worst<80"]["phases"]["session"]["ms_per_frame"], 0.5)
        self.assertEqual(buckets["slow_vs_fast"]["world"]["ratio"], 2.0)
        self.assertIn("not per-frame engine coverage", buckets["scope"])

    def test_cross_file_pairs_keep_both_directions(self):
        host = [
            {"stamp": "12:00:01.000", "worst": 20.0},
            {"stamp": "12:00:02.000", "worst": 180.0},
        ]
        client = [
            {"stamp": "12:00:01.500", "worst": 160.0},
            {"stamp": "12:00:02.400", "worst": 40.0},
        ]
        result = ANALYSIS.cross_file_profile_pairs(host, client)
        self.assertEqual(result["pairs"], 2)
        self.assertEqual(result["directions"]["client_ge150_host_lt100"], 1)
        self.assertEqual(result["directions"]["client_lt80_host_ge150"], 1)
        self.assertIn("not a causal pair", result["scope"])

    def test_alloc_window_rate_keeps_gc_and_positive_net_separate(self):
        rows = [
            {"win": 10.0, "frames": 100, "gc": 2, "modKB/f": 10, "otherKB/f": 5,
             "preKB/f": 2, "midKB/f": 1, "tailKB/f": 1, "postUpdKB/f": 1,
             "renderKB/f": 1, "preRenderKB/f": 1, "inRenderKB/f": 0, "postRenderKB/f": 1},
            {"win": 10.0, "frames": 200, "gc": 4, "modKB/f": 20, "otherKB/f": 8,
             "preKB/f": 4, "midKB/f": 2, "tailKB/f": 2, "postUpdKB/f": 2,
             "renderKB/f": 2, "preRenderKB/f": 1, "inRenderKB/f": 0, "postRenderKB/f": 1},
            {"win": 10.0, "frames": 300, "gc": 0, "modKB/f": 1, "otherKB/f": 1,
             "preKB/f": 1, "midKB/f": 1, "tailKB/f": 1, "postUpdKB/f": 1,
             "renderKB/f": 1, "preRenderKB/f": 1, "inRenderKB/f": 0, "postRenderKB/f": 1},
            {"win": 112.6, "frames": 1, "gc": 0, "modKB/f": 999},
            {"win": 10.0, "frames": 5, "gc": 0, "modKB/f": 999},
        ]
        summary = ANALYSIS.alloc_window_summary(rows)
        self.assertEqual(summary["windows"], 5)
        self.assertEqual(summary["validWindows"], 3)
        self.assertEqual(summary["excludedWindows"], 2)
        self.assertEqual(summary["frames"], 600)
        self.assertEqual(summary["gc0DeltaSum"], 6)
        self.assertEqual(summary["gcPositiveWindows"], 2)
        self.assertEqual(summary["gcZeroWindows"], 1)
        self.assertEqual(summary["gcPerMinute"], 12.0)
        self.assertIn("not actual allocated bytes", summary["scope"])
        self.assertIn("causal GC attribution", summary["scope"])

    def test_alloc_total_does_not_add_child_intervals_again(self):
        line = ("12:00:01.000 ALLOC-ATTR role=host t=10 win=10.0s frames=100 "
                "modKB/f=6 otherKB/f=9 preKB/f=1 midKB/f=2 tailKB/f=3 "
                "postUpdKB/f=4 renderKB/f=5 preRenderKB/f=1 inRenderKB/f=2 postRenderKB/f=2 gc=1")
        result = ANALYSIS.alloc_window_summary(ANALYSIS.parse_log([line])["alloc"])
        self.assertEqual(result["positiveNetKBPerFrame"], {"count": 1, "min": 15, "median": 15, "max": 15})
        self.assertEqual(result["gcPositivePositiveNetKBPerFrame"]["max"], 15)
        self.assertEqual(result["positiveNetByFieldKBPerFrame"]["renderKB/f"]["max"], 5)

    def test_alloc_correlation_uses_parent_total_independent_of_child_clipping(self):
        rows = [{"win": 10, "frames": 100, "gc": count, "modKB/f": count + 1,
                 "otherKB/f": 1, "preKB/f": 100 if count == 0 else 0} for count in range(3)]
        result = ANALYSIS.alloc_window_summary(rows)
        self.assertEqual(result["positiveNetKBPerFrame"]["median"], 3)
        self.assertEqual(result["positiveNetVsGcPearson"], 1)
        self.assertEqual(result["gcZeroPositiveNetKBPerFrame"]["max"], 2)
        without_children = ANALYSIS.alloc_window_summary([{key: value for key, value in row.items()
            if key != "preKB/f"} for row in rows])
        self.assertEqual(result["positiveNetKBPerFrame"], without_children["positiveNetKBPerFrame"])
        self.assertEqual(result["positiveNetVsGcPearson"], without_children["positiveNetVsGcPearson"])

    def test_alloc_missing_parent_is_not_zero_or_reconstructed_from_children(self):
        rows = [{"win": 10, "frames": 100, "gc": 1, "modKB/f": 3, "preKB/f": 1},
                {"win": 10, "frames": 100, "gc": 0, "otherKB/f": 7},
                {"win": 10, "frames": 100, "gc": 2, "modKB/f": 5, "otherKB/f": 4}]
        result = ANALYSIS.alloc_window_summary(rows)
        self.assertEqual(result["validWindows"], 3)
        self.assertEqual(result["gc0DeltaSum"], 3)
        self.assertEqual(result["positiveNetCompleteWindows"], 1)
        self.assertEqual(result["positiveNetMissingWindows"], 2)
        self.assertEqual(result["positiveNetKBPerFrame"], {"count": 1, "min": 9, "median": 9, "max": 9})
        self.assertIsNone(result["gcZeroPositiveNetKBPerFrame"])
        self.assertIsNone(result["positiveNetVsGcPearson"])
        self.assertEqual(result["positiveNetByFieldKBPerFrame"]["otherKB/f"]["count"], 2)
        missing = ANALYSIS.alloc_window_summary(rows[:2])
        self.assertIsNone(missing["positiveNetKBPerFrame"])

    def test_alloc_missing_field_survives_full_log_summary_without_zero_fill(self):
        lines = fixture()
        lines[12] = lines[12].replace(" otherKB/f=4", "")
        result = ANALYSIS.summarize(ANALYSIS.parse_log(lines))["positive_net_heap_windows_not_allocation_bytes"]
        self.assertEqual(result["frames"], 200)
        self.assertEqual(result["weighted_kib_per_frame"]["modKB/f"], 20)
        self.assertIsNone(result["weighted_kib_per_frame"]["otherKB/f"])
        self.assertIsNone(result["allocWindowRateGc"]["positiveNetKBPerFrame"])
        self.assertEqual(result["allocWindowRateGc"]["positiveNetMissingWindows"], 1)


if __name__ == "__main__":
    unittest.main()
