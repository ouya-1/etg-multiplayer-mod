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

    def test_dense_intervening_packet_does_not_prove_member_continuity(self):
        rows = ANALYSIS.table(self.directory / "A/source-gap-packets.tsv")
        middle = dict(rows[0], ticks="210", frame="231", sourceMillis="1110", sequence="99", records="9", id0="43")
        for index in range(1, 8):
            middle["id" + str(index)] = str(43 + index)
        rows.insert(1, middle)
        self.write_table("A/source-gap-packets.tsv", list(rows[0]), [list(row.values()) for row in rows])
        status = json.loads((self.directory / "A/source-gap-status.json").read_text())
        status["packetRows"] = 3
        self.write_json("A/source-gap-status.json", status)
        result = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(result["memberGapsOverThreshold"], 1)
        self.assertEqual(result["memberGapsWithUnrecordedInterveningMembers"], 1)
        self.assertEqual(result["gaps"][0]["hostMemberContinuity"], "UNCOVERED(intervening-unrecorded-packet-members)")
        self.assertEqual(result["gaps"][0]["hostInterveningPartialPackets"], [{"sequence": 99, "frame": 231, "records": 9}])
        middle["records"] = "8"
        self.write_table("A/source-gap-packets.tsv", list(rows[0]), [list(row.values()) for row in rows])
        result = ANALYSIS.analyze(self.directory)["dispatchGaps"]
        self.assertEqual(result["memberGapsWithUnrecordedInterveningMembers"], 0)
        self.assertEqual(result["gaps"][0]["hostMemberContinuity"], "OBSERVED(recorded-member-continuity)")

    def test_all_member_recording_recovers_ninth_member_continuity(self):
        for role in ("A", "B"):
            rows = ANALYSIS.table(self.directory / role / "source-gap-packets.tsv")
            for row in rows:
                row["records"] = "9"
                for index in range(8, 23):
                    row["id" + str(index)] = "99" if index == 8 else "0"
            columns = list(rows[0])
            self.write_table(f"{role}/source-gap-packets.tsv", columns, [list(row.values()) for row in rows])
            status = json.loads((self.directory / role / "source-gap-status.json").read_text())
            status["packetMemberCapacity"] = 23
            self.write_json(f"{role}/source-gap-status.json", status)
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["packetMemberCapacity"], {"A": 23, "B": 23})
        ninth = next(row for row in result["dispatchGaps"]["gaps"] if row["id"] == 99)
        self.assertTrue(ninth["exactArrivalSequences"])
        self.assertEqual(ninth["hostMemberContinuity"], "OBSERVED(recorded-member-continuity)")
        self.assertEqual(result["dispatchGaps"]["memberGapsWithUnrecordedInterveningMembers"], 0)
        self.assertEqual(ninth["hostDispatchGapMs"], 230)

    def test_all_member_status_with_old_columns_stays_uncovered(self):
        status = json.loads((self.directory / "A/source-gap-status.json").read_text())
        status["packetMemberCapacity"] = 23
        self.write_json("A/source-gap-status.json", status)
        with self.assertRaisesRegex(ValueError, "source-gap-member-columns"):
            ANALYSIS.analyze(self.directory)

    def test_all_member_probe_is_default_off_and_preallocated(self):
        text = (ROOT / "tests/RealPlaySourceGap.cs").read_text(encoding="utf-8-sig")
        self.assertIn('Environment.GetEnvironmentVariable("ETGM_SOURCE_GAP_ALL_MEMBERS") == "1"', text)
        self.assertIn("new uint[frames * 4 * 15]", text)
        record = text.split("private void RecordSourceGapPacket", 1)[1].split("public static void SourceGapPlayback", 1)[0]
        self.assertNotIn("new ", record.replace("new SourceGapPacket", ""))
        self.assertIn("member < packet[6]", record)
        self.assertIn("16 + member * 48", record)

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

    def test_position_trace_reports_movement_without_claiming_pixels(self):
        rows = [{"frame": str(frame), "ticks": str(ticks), "objectId": "7", "active": "1",
                 "spriteEnabled": "1", "inView": "1", "gameDelta": ".016", "worldX": str(index), "worldY": "0",
                 "screenX": str(index * 10), "screenY": "0"} for index, (frame, ticks) in enumerate([(230, 200), (231, 216), (232, 232)])]
        gap = {"id": 42, "exactArrivalSequences": True, "clientBeforeTicks": 110, "clientAfterTicks": 340,
               "clientArrivalGapMs": 230, "clockFrequency": 1000}
        result = ANALYSIS.position_gap(gap, {42: rows}, {frame: {"deltaMs": "16"} for frame in range(230, 233)})
        self.assertEqual(result["status"], "OBSERVED(position-trajectory)")
        self.assertEqual(result["worldStationarySteps"], 0)
        self.assertEqual(result["screenStepMaxPixels"], 10)
        self.assertEqual(result["longestWorldStationarySpanMs"], 0)
        self.assertEqual(result["longestScreenStationarySpanMs"], 0)
        rows[1]["worldX"] = rows[0]["worldX"]
        stationary = ANALYSIS.position_gap(gap, {42: rows}, {frame: {"deltaMs": "16"} for frame in range(230, 233)})
        self.assertEqual(stationary["worldStationarySteps"], 1)
        self.assertEqual(stationary["longestWorldStationarySpanMs"], 16)
        self.assertEqual(stationary["longestScreenStationarySpanMs"], 0)
        rows[1]["worldX"] = "1"
        rows[1]["gameDelta"] = "0"
        paused = ANALYSIS.position_gap(gap, {42: rows}, {frame: {"deltaMs": "16"} for frame in range(230, 233)})
        self.assertFalse(paused["conditions"]["gameClockAdvancing"])
        self.assertTrue(paused["conditions"]["localFramesUnderOrEqual50Ms"])
        rows[1]["gameDelta"] = ".016"
        rows[1]["objectId"] = "8"
        self.assertEqual(ANALYSIS.position_gap(gap, {42: rows}, {})["status"], "UNCOVERED(position-frame-gap-or-object-change)")

    def test_position_trace_is_opt_in_at_late_not_target_callback(self):
        source = (ROOT / "tests/RealPlaySourceGap.cs").read_text(encoding="utf-8-sig")
        self.assertIn('Environment.GetEnvironmentVariable("ETGM_SOURCE_GAP_POSITION") == "1"', source)
        self.assertIn('sprite.transform.position', source)
        self.assertIn('camera.WorldToScreenPoint(world)', source)
        passive = (ROOT / "tests/RealPlayPassiveClient.cs").read_text(encoding="utf-8-sig")
        self.assertIn('RecordSourceGapPositions();', passive)
        entry = (ROOT / "tests/RealPlayProbe.cs").read_text(encoding="utf-8-sig")
        late = entry.split('private void LateUpdate()', 1)[1].split('if (fullRunFrameRate', 1)[0]
        self.assertIn('if (lightRecording)', late)
        self.assertIn('LatePassiveClient();', late)

    def test_position_gap_does_not_include_samples_outside_arrival_ticks(self):
        gap = {"id": 42, "exactArrivalSequences": True, "clientBeforeTicks": 110, "clientAfterTicks": 340,
               "clientArrivalGapMs": 230, "clockFrequency": 1000}
        rows = [{"frame": str(frame), "ticks": str(ticks), "objectId": "7", "active": "1",
            "spriteEnabled": "1", "inView": "1", "gameDelta": ".016", "worldX": str(frame), "worldY": "0",
            "screenX": str(frame), "screenY": "0"} for frame, ticks in [(229, 100), (230, 200), (231, 216), (232, 350)]]
        result = ANALYSIS.position_gap(gap, {42: rows}, {frame: {"deltaMs": "16"} for frame in range(230, 232)})
        self.assertEqual(result["rows"], 2)
        self.assertEqual(result["firstFrame"], 230)
        self.assertEqual(result["lastFrame"], 231)

    def test_position_file_row_loss_remains_uncovered(self):
        receipt = json.loads((self.directory / "B/source-gap-status.json").read_text())
        receipt.update(positionRequested=True, positionRows=1, positionDropped=0)
        self.write_json("B/source-gap-status.json", receipt)
        self.write_table("B/source-gap-positions.tsv", ["ticks", "frame"], [])
        with self.assertRaisesRegex(ValueError, "position-recording-or-truncation"):
            ANALYSIS.analyze(self.directory)

    def test_nonfinite_position_cannot_be_reported_as_moving(self):
        gap = {"id": 42, "exactArrivalSequences": True, "clientBeforeTicks": 110, "clientAfterTicks": 340}
        rows = [{"frame": str(frame), "ticks": str(ticks), "worldX": "NaN", "worldY": "0",
            "screenX": "0", "screenY": "0", "gameDelta": ".016"} for frame, ticks in [(230, 200), (231, 216)]]
        result = ANALYSIS.position_gap(gap, {42: rows}, {})
        self.assertEqual(result["status"], "UNCOVERED(position-nonfinite)")

    def test_existing_recordings_do_not_receive_invented_positions(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertFalse(result["positionRequested"])
        self.assertNotIn("positionTrajectory", result["dispatchGaps"]["gaps"][0])

    def test_recorded_position_table_reaches_exact_gap_analysis(self):
        receipt = json.loads((self.directory / "B/source-gap-status.json").read_text())
        receipt.update(positionRequested=True, positionRows=3, positionDropped=0)
        self.write_json("B/source-gap-status.json", receipt)
        columns = "ticks frame id objectId active spriteEnabled inView gameDelta worldX worldY screenX screenY".split()
        self.write_table("B/source-gap-positions.tsv", columns,
            [[ticks, frame, 42, 7, 1, 1, 1, .016, index, 0, index * 10, 0]
             for index, (frame, ticks) in enumerate([(230, 200), (231, 216), (232, 232)])])
        result = ANALYSIS.analyze(self.directory)
        trajectory = result["dispatchGaps"]["gaps"][0]["positionTrajectory"]
        self.assertEqual(trajectory["status"], "OBSERVED(position-trajectory)")
        self.assertEqual(trajectory["spanMs"], 32)
        self.assertEqual(trajectory["arrivalGapMs"], 230)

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
        self.assertIn('sourceGapExtraPacketIds == null ? "first8" : "all23"', text)
        for method in ("RecordSourceGapPacket", "SourceGapPlayback"):
            body = text.split(" " + method + "(", 1)[1].split("\n    private void CloseSourceGap", 1)[0]
            self.assertNotIn("writer.WriteLine", body)
        for forbidden in ("GC.Collect", "ForceKill", "WarpToPoint", "forceFire", "SourceClock.Legacy ="):
            self.assertNotIn(forbidden, text)


if __name__ == "__main__":
    unittest.main()
