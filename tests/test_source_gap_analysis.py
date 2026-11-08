"""Synthetic source-gap association checks, not native or pixel acceptance."""

import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("source_gap", ROOT / "tools/analyze_source_gap.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class SourceGapAnalysisTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-sourcegap-analysis-")
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        for role in ("A", "B"):
            (self.directory / role).mkdir()
            self.write_json(f"{role}/frame-timing-pair.json", {"firstFrame": 101, "lastFrame": 3220})
            self.write_json(f"{role}/source-gap-status.json", {"status": "RECORDED", "clockFrequency": 1000,
                "firstFrame": 101, "lastFrame": 3220, "packetRows": 2,
                "sampleRows": 4 if role == "B" else 0, "packetDropped": 0, "sampleDropped": 0})
            self.write_table(f"{role}/source-gap-packets.tsv",
                "ticks frame stage sourceMillis sequence records id0 id1 id2 id3 id4 id5 id6 id7".split(),
                [[100 if role == "A" else 110, 221, 0 if role == "A" else 1, 1000, 7, 1, 42, 0, 0, 0, 0, 0, 0, 0],
                 [330 if role == "A" else 340, 233, 0 if role == "A" else 1, 1230, 8, 1, 42, 0, 0, 0, 0, 0, 0, 0]])
            self.write_table(f"{role}/source-gap-playback.tsv",
                "ticks frame slot id sourceMillis receivedAt displayTime mode gameDelta".split(),
                [[200, 230, 0, 42, 1000, .11, .2, 1, .016], [216, 231, 0, 42, 1000, .11, .216, 2, .016],
                 [232, 232, 0, 42, 1000, .11, .232, 2, .016], [350, 233, 0, 42, 1230, .34, .35, 0, .016]] if role == "B" else [])
        self.write_table("B/frame-times.tsv", ["frame", "deltaMs"], [[frame, 16] for frame in range(101, 3221)])
        self.write_table("B/pair-combat-load.tsv", "frame dead ghost loading inputOverridden sameRoom health".split(),
            [[frame, False, False, False, False, True, 3] for frame in range(101, 3221)])
        self.write_table("A/pair-combat-load.tsv", "frame dead ghost loading inputOverridden sameRoom health initialActorsAlive".split(),
            [[frame, False, False, False, False, True, 3, 3] for frame in range(101, 3221)])
        self.write_json("result.json", {"status": "RECORDED", "sourceGapTraceRequested": True})
        self.write_json("frame-analysis.json", {"roles": {"A": {"firstFrame": 101, "lastFrame": 3220},
            "B": {"firstFrame": 101, "lastFrame": 3220}}})
        self.write_json("native-analysis.json", {"status": "OBSERVED", "roles": {
            "A": {"gcCycles": [{"startTicks": 150, "endTicks": 280}]}, "B": {"gcCycles": []}}})

    def write_json(self, name, value):
        (self.directory / name).write_text(json.dumps(value), encoding="utf-8")

    def write_table(self, name, columns, rows):
        with (self.directory / name).open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream, delimiter="\t")
            writer.writerow(columns)
            writer.writerows(rows)

    def test_exact_member_sequence_gc_association_is_not_causal_pass(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "OBSERVED(sampled-source-gap-state)")
        self.assertFalse(result["productAcceptance"])
        self.assertEqual(result["exactMemberNormalClientNoGcHostGcAssociatedEpisodes"], 1)
        self.assertEqual(result["livingAdvancingExactMemberNormalClientNoGcHostGcAssociatedEpisodes"], 1)
        episode = result["episodes"][0]
        self.assertEqual(episode["sampleFrames"], 2)
        self.assertEqual(episode["hostDispatchGapMs"], 230)
        self.assertEqual(episode["clientArrivalGapMs"], 230)

    def test_dispatch_gap_is_reported_even_without_hold(self):
        rows = ANALYSIS.table(self.directory / "B/source-gap-playback.tsv")
        for row in rows:
            row["mode"] = "0"
        self.write_table("B/source-gap-playback.tsv", list(rows[0]), [list(row.values()) for row in rows])
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["holdEpisodes"], 0)
        gap = result["dispatchGaps"]
        self.assertEqual(gap["memberGapsOverThreshold"], 1)
        self.assertEqual(gap["livingNormalClientNoGcExactArrivalHostGcMemberGaps"], 1)
        self.assertEqual(gap["gaps"][0]["hostGcOverlapMs"], 130)
        self.assertEqual(gap["gaps"][0]["sampledPlaybackModeRowsDuringArrivalGap"], {0: 3})

    def test_gap_without_matching_sequence_is_not_exact_arrival(self):
        rows = ANALYSIS.table(self.directory / "B/source-gap-packets.tsv")
        rows[-1]["sequence"] = "9"
        self.write_table("B/source-gap-packets.tsv", list(rows[0]), [list(row.values()) for row in rows])
        gap = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(gap["memberGapsOverThreshold"], 1)
        self.assertFalse(gap["gaps"][0]["exactArrivalSequences"])
        self.assertIsNone(gap["gaps"][0]["clientArrivalGapMs"])
        self.assertIsNone(gap["gaps"][0]["sampledPlaybackModeRowsDuringArrivalGap"])

    def test_shared_packet_pair_is_not_counted_as_two_independent_gaps(self):
        for role in ("A", "B"):
            rows = ANALYSIS.table(self.directory / role / "source-gap-packets.tsv")
            for row in rows:
                row["records"] = "2"
                row["id1"] = "43"
            self.write_table(f"{role}/source-gap-packets.tsv", list(rows[0]), [list(row.values()) for row in rows])
        gap = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(gap["memberGapsOverThreshold"], 2)
        self.assertEqual(gap["uniquePacketPairsOverThreshold"], 1)
        self.assertEqual(gap["livingNormalClientNoGcExactArrivalHostGcUniquePacketPairs"], 1)

    def test_arrival_warmup_is_not_living_retained_window_evidence(self):
        self.write_json("frame-analysis.json", {"roles": {"A": {"firstFrame": 101, "lastFrame": 3220},
            "B": {"firstFrame": 201, "lastFrame": 3320}}})
        gap = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(gap["livingNormalClientNoGcExactArrivalHostGcMemberGaps"], 0)
        self.assertIsNone(gap["gaps"][0]["clientLifeAndRoomValid"])

    def test_gap_threshold_does_not_include_exactly_100_ms(self):
        rows = ANALYSIS.table(self.directory / "A/source-gap-packets.tsv")
        rows[-1]["ticks"] = "200"
        self.write_table("A/source-gap-packets.tsv", list(rows[0]), [list(row.values()) for row in rows])
        self.assertEqual(ANALYSIS.analyze(self.directory)["dispatchGaps"]["memberGapsOverThreshold"], 0)

    def test_client_gc_disqualifies_joint_gap_without_erasing_host_association(self):
        self.write_json("native-analysis.json", {"status": "OBSERVED", "roles": {
            "A": {"gcCycles": [{"startTicks": 150, "endTicks": 280}]},
            "B": {"gcCycles": [{"startTicks": 205, "endTicks": 215}]}}})
        gaps = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(gaps["hostGcAssociatedMemberGaps"], 1)
        self.assertEqual(gaps["livingNormalClientNoGcExactArrivalHostGcMemberGaps"], 0)
        self.assertEqual(gaps["gaps"][0]["clientGcOverlapCount"], 1)

    def test_missing_actor_field_is_not_filled_as_valid_combat(self):
        gaps = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(gaps["threeInitialActorsEachEndJointMemberGaps"], 0)
        self.assertIsNone(gaps["gaps"][0]["clientInitialActorsAliveMin"])
        self.assertEqual(gaps["gaps"][0]["hostInitialActorsAliveMin"], 3)

    def test_client_gc_does_not_count_as_normal_client_no_gc(self):
        self.write_json("native-analysis.json", {"status": "OBSERVED", "roles": {
            "A": {"gcCycles": [{"startTicks": 150, "endTicks": 280}]},
            "B": {"gcCycles": [{"startTicks": 205, "endTicks": 215}]}}})
        self.assertEqual(ANALYSIS.analyze(self.directory)["normalClientNoGcHostGcAssociatedEpisodes"], 0)

    def test_preceding_long_client_frame_is_not_omitted(self):
        self.write_table("B/frame-times.tsv", ["frame", "deltaMs"],
                         [[frame, 100 if frame == 230 else 16] for frame in range(101, 3221)])
        self.assertEqual(ANALYSIS.analyze(self.directory)["normalClientNoGcHostGcAssociatedEpisodes"], 0)

    def test_header_group_without_record_identity_is_not_exact(self):
        rows = ANALYSIS.table(self.directory / "A/source-gap-packets.tsv")
        rows[1]["id0"] = "99"
        self.write_table("A/source-gap-packets.tsv", list(rows[0]), [list(row.values()) for row in rows])
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["exactMemberNormalClientNoGcHostGcAssociatedEpisodes"], 0)
        self.assertIsNone(result["episodes"][0]["hostDispatchGapMs"])

    def test_truncated_output_is_not_partial_causal_evidence(self):
        status = json.loads((self.directory / "B/source-gap-status.json").read_text())
        status["sampleDropped"] = 1
        self.write_json("B/source-gap-status.json", status)
        with self.assertRaisesRegex(ValueError, "truncation"):
            ANALYSIS.analyze(self.directory)

    def test_missing_adjacent_sample_does_not_close_hold_episode(self):
        rows = ANALYSIS.table(self.directory / "B/source-gap-playback.tsv")
        rows[-1]["frame"] = "235"
        self.write_table("B/source-gap-playback.tsv", list(rows[0]), [list(row.values()) for row in rows])
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["exactMemberNormalClientNoGcHostGcAssociatedEpisodes"], 0)
        self.assertFalse(result["episodes"][0]["observedEpisodeBoundaries"])

    def test_paused_game_clock_does_not_count_as_living_advancing_evidence(self):
        rows = ANALYSIS.table(self.directory / "B/source-gap-playback.tsv")
        rows[1]["gameDelta"] = "0"
        self.write_table("B/source-gap-playback.tsv", list(rows[0]), [list(row.values()) for row in rows])
        self.assertEqual(ANALYSIS.analyze(self.directory)["livingAdvancingExactMemberNormalClientNoGcHostGcAssociatedEpisodes"], 0)

    def test_dead_client_does_not_count_as_living_evidence(self):
        self.write_table("B/pair-combat-load.tsv", "frame dead ghost loading inputOverridden sameRoom health".split(),
            [[frame, frame >= 231, False, False, False, True, 0 if frame >= 231 else 3] for frame in range(101, 3221)])
        self.assertEqual(ANALYSIS.analyze(self.directory)["livingAdvancingExactMemberNormalClientNoGcHostGcAssociatedEpisodes"], 0)

    def test_probe_hooks_remain_opt_in_buffered_and_nonproduct(self):
        text = (ROOT / "tests/RealPlaySourceGap.cs").read_text(encoding="utf-8-sig")
        self.assertLess(text.index('"ETGM_SOURCE_GAP_TRACE"'), text.index("new SourceGapPacket"))
        self.assertIn("sourceGapIds = new uint[8]", text)
        self.assertIn("first8-packet-members", text)
        for method in ("RecordSourceGapPacket", "SourceGapPlayback"):
            body = text.split(" " + method + "(", 1)[1].split("\n    private void CloseSourceGap", 1)[0]
            self.assertNotIn("writer.WriteLine", body)
        for forbidden in ("GC.Collect", "ForceKill", "WarpToPoint", "forceFire", "SourceClock.Legacy ="):
            self.assertNotIn(forbidden, text)


if __name__ == "__main__":
    unittest.main()
