"""首层双端固定窗口的合成输入测试，不是原生验收。"""

import csv
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("pair_analysis", ROOT / "tools/analyze_frame_timing_pair.py")
ANALYSIS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ANALYSIS)


class FrameTimingPairAnalysisTests(unittest.TestCase):
    def test_single_window_gc_frequency_counts_all_collections_without_fabricating_events(self):
        for collections in (0, 1, 2):
            for role in ("A", "B"):
                path = self.directory / role / "frame-times.tsv"
                with path.open(encoding="utf-8", newline="") as stream:
                    rows = list(csv.DictReader(stream, delimiter="\t"))
                for row in rows:
                    row["gc0"] = str(collections if int(row["frame"]) >= 222 else 0)
                with path.open("w", encoding="utf-8", newline="") as stream:
                    writer = csv.DictWriter(stream, fieldnames=ANALYSIS.FRAME_COLUMNS, delimiter="\t")
                    writer.writeheader()
                    writer.writerows(rows)
            result = ANALYSIS.analyze(self.directory)
            for role in result["roles"].values():
                with self.subTest(collections=collections):
                    self.assertEqual(role["gcDeltas"][0], collections)
                    self.assertAlmostEqual(role["gc0EventsPerMinute"], collections * 60 / role["observedSeconds"])
                    self.assertEqual(len(role["gcEvents"]), int(collections > 0))
                    self.assertEqual(role["gc0IntervalsSeconds"], [])

    def test_challenge_restart_is_opt_in_after_recording_and_uses_native_host_entry(self):
        source = (ROOT / "tests/RealPlayFrameTimingPair.cs").read_text(encoding="utf-8")
        recording = source.split("private IEnumerator RunFrameTimingPair()", 1)[1].split("private int recoveryChallengeSceneCallbacks", 1)[0]
        self.assertLess(recording.index("RealPlayNativeGc.Close();"), recording.index('ETGM_RECOVERY_CHALLENGE_RESTART'))
        self.assertLess(recording.index("FlushFrameTimingBuffer();"), recording.index('ETGM_RECOVERY_CHALLENGE_RESTART'))
        restart = source.split("private IEnumerator RunRecoveryChallengeRestart()", 1)[1].split("private IEnumerator RunRecoveryChallengeLifecycle()", 1)[0]
        self.assertIn('if (role == "A") GameManager.Instance.QuickRestart();', restart)
        self.assertIn('"RecoveryChallengeSceneLoaded"', restart)
        self.assertIn('oldManager == null && recoveryChallengeSceneCallbacks > 0', restart)
        self.assertIn('finally { observation.UnpatchSelf(); }', restart)
        self.assertNotIn('SceneManager.LoadScene', restart)

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm695-pair-analysis-")
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        self.write_json("result.json", {"status": "RECORDED", "frameTimingPair": True, "productAcceptance": False,
            "roles": ["A", "B"], "pairFrames": 3120, "pairFrameRate": 60,
            "recoveryTraceRequested": False, "captureEnv": {"ETGM_PHASE_TRACE": "1"}})
        self.write_json("process-finalization.json", {"failures": []})
        for role in ("A", "B"):
            (self.directory / role).mkdir()
            state = {field: 0 for field in ANALYSIS.STATE_FIELDS}
            state.update(isClient=role == "B", sessionStarted=True, loading=False, foyer=False,
                inputOverridden=False, frame=100, floor=1, scene="tt_castle", room="Gungeon Entrance",
                character="Pilot", targetFrameRate=60, vSyncCount=0, observedUtc="2026-11-07T12:00:00Z", health=3)
            self.write_json(f"{role}/frame-timing-pair-start.json", state)
            self.write_json(f"{role}/frame-timing-pair-end.json", dict(state, frame=3221))
            self.write_json(f"{role}/frame-timing-pair.json", {"status": "RECORDED", "role": role,
                "productAcceptance": False, "frames": 3120, "firstFrame": 101, "lastFrame": 3220})
            with (self.directory / role / "frame-times.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.FRAME_COLUMNS)
                for frame in range(100, 3222):
                    milliseconds = 999 if frame < 221 or frame == 3221 else 100.001 if frame == 222 else 100 if frame == 223 else 50 if frame == 224 else 16
                    collected = int(frame >= 222)
                    writer.writerow([frame / 60, milliseconds, frame, False, "utc", "clock",
                        collected, collected, collected, 2000 if frame < 222 else 1000, 8192])

    def write_json(self, name, value):
        (self.directory / name).write_text(json.dumps(value), encoding="utf-8")

    def change_json(self, name, **changes):
        value = json.loads((self.directory / name).read_text())
        value.update(changes)
        self.write_json(name, value)

    def test_exact_window_warmup_thresholds_and_signed_heap(self):
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertFalse(result["productAcceptance"])
        self.assertFalse(result["observer"]["recoveryTrace"])
        self.assertTrue(result["observer"]["phaseTrace"])
        for role in result["roles"].values():
            self.assertEqual(role["analyzedFrames"], 3000)
            self.assertEqual(role["frameMs"]["max"], 100.001)
            self.assertEqual((role["over50"], role["over100"]), (2, 1))
            self.assertEqual(role["gcDeltas"], [1, 1, 1])
            self.assertEqual(role["netHeapBytes"], -1000)
            self.assertEqual(role["longFrames"][0]["gcDelta"], [1, 1, 1])
            self.assertEqual(role["longFrames"][0]["usedHeapStartBytes"], 2000)
            self.assertEqual(role["longFrames"][0]["usedHeapEndBytes"], 1000)
            self.assertEqual(role["absoluteHeapBytes"]["capacityMin"], 8192)

    def test_missing_boundary_is_not_reconstructed(self):
        (self.directory / "B/frame-timing-pair-start.json").unlink()
        with self.assertRaises(FileNotFoundError):
            ANALYSIS.analyze(self.directory)

    def test_registered_later_boss_floor_requires_matching_boundaries(self):
        self.add_combat_load()
        self.change_json("result.json", pairScenario="Boss", pairFloor=2)
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", scenario="Boss")
            for boundary in ("start", "end"):
                self.change_json(f"{role}/frame-timing-pair-{boundary}.json", floor=2, scene="tt5")
            path = self.directory / role / "pair-combat-load.tsv"
            rows = path.read_text().splitlines()
            rows = [rows[0] + "\tbossActorsAlive\tnativeBossAiEnabled"] + [
                row + ("\t1\t1" if role == "A" else "\t1\t0") for row in rows[1:]]
            path.write_text("\n".join(rows) + "\n")
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["roles"]["B"]["scenario"]["floor"], 2)
        self.assertIn("floor-2 natural boss", result["scope"])
        self.change_json("B/frame-timing-pair-end.json", floor=1)
        with self.assertRaisesRegex(ValueError, "product-role-or-floor"):
            ANALYSIS.analyze(self.directory)

    def test_later_floor_does_not_relabel_idle_or_legacy_first_floor(self):
        self.change_json("result.json", pairFloor=2)
        with self.assertRaisesRegex(ValueError, "pair-target-floor"):
            ANALYSIS.analyze(self.directory)
        self.change_json("result.json", pairFloor=1)
        self.assertEqual(ANALYSIS.analyze(self.directory)["roles"]["A"]["scenario"]["floor"], 1)

    def add_buffer_receipts(self, buffered):
        self.change_json("result.json", pairFrameBufferedRequested=buffered)
        for role in ("A", "B"):
            self.write_json(f"{role}/frame-times-status.json", {"closeReason": "probe-close", "rows": 3122,
                "writtenRows": 3122, "pairFrameBuffered": buffered, "pairSampleRows": 3120,
                "pairFlushedRows": 3120 if buffered else 0})

    def test_buffered_frame_output_is_complete_without_changing_statistics(self):
        self.add_buffer_receipts(True)
        result = ANALYSIS.analyze(self.directory)
        self.assertTrue(result["observer"]["pairFrameBuffered"])
        self.assertEqual(result["roles"]["B"]["frameTableOutput"]["pairFlushedRows"], 3120)
        self.assertEqual(result["roles"]["B"]["gcDeltas"], [1, 1, 1])

    def test_immediate_output_uses_same_sample_count_without_buffer_flush(self):
        self.add_buffer_receipts(False)
        result = ANALYSIS.analyze(self.directory)
        self.assertFalse(result["observer"]["pairFrameBuffered"])
        self.assertEqual(result["roles"]["A"]["frameTableOutput"]["pairSampleRows"], 3120)

    def test_buffered_partial_flush_is_uncovered(self):
        self.add_buffer_receipts(True)
        self.change_json("B/frame-times-status.json", pairFlushedRows=3119)
        with self.assertRaisesRegex(ValueError, "pair-buffer-flush-count"):
            ANALYSIS.analyze(self.directory)

    def test_buffered_rows_are_not_reconstructed_from_status(self):
        self.add_buffer_receipts(True)
        self.change_json("B/frame-times-status.json", rows=9999)
        with self.assertRaisesRegex(ValueError, "pair-frame-table-close"):
            ANALYSIS.analyze(self.directory)

    def test_four_continuous_frequency_windows_preserve_exact_frame_contract(self):
        self.change_json("result.json", pairFrames=12120)
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", frames=12120, lastFrame=12220)
            self.change_json(f"{role}/frame-timing-pair-end.json", frame=12221)
            with (self.directory / role / "frame-times.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.FRAME_COLUMNS)
                for frame in range(100, 12222):
                    collected = max(0, (frame - 220) // 1000)
                    writer.writerow([frame / 60, 100 if frame == 5221 else 16, frame, False, "utc", "clock",
                        collected, collected, collected, 10000, 20000])
        with self.assertRaisesRegex(ValueError, "pair-window-contract"):
            ANALYSIS.analyze(self.directory)
        result = ANALYSIS.analyze(self.directory, frequency_windows=4)
        role = result["roles"]["B"]
        self.assertEqual(role["analyzedFrames"], 12000)
        self.assertEqual(len(role["frequencyWindows"]), 4)
        self.assertEqual(role["frequencyWindows"][0]["firstFrame"], 221)
        self.assertEqual(role["frequencyWindows"][-1]["lastFrame"], 12220)
        self.assertEqual([block["gcDeltas"] for block in role["frequencyWindows"]], [[3, 3, 3]] * 4)
        self.assertEqual(role["frequencyWindows"][1]["over50"], 1)
        self.assertEqual(role["gcDeltas"], [12, 12, 12])
        self.assertGreater(role["gc0EventsPerMinute"], 3)

    def test_ten_blocks_keep_all_intervals_and_negative_used_frames(self):
        self.change_json("result.json", pairFrames=30120)
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", frames=30120, lastFrame=30220)
            self.change_json(f"{role}/frame-timing-pair-end.json", frame=30221)
            with (self.directory / role / "frame-times.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.FRAME_COLUMNS)
                for frame in range(100, 30222):
                    collection = max(0, (frame - 220) // 3000)
                    used = 10000 + max(0, frame - 220) * 4 - collection * 8000
                    writer.writerow([frame / 60, 16, frame, False, "utc", "clock", collection, collection, collection, used, 500000])
        with self.assertRaisesRegex(ValueError, "pair-window-contract"):
            ANALYSIS.analyze(self.directory, frequency_windows=4)
        result = ANALYSIS.analyze(self.directory, frequency_windows=10)
        for role in result["roles"].values():
            self.assertEqual(role["analyzedFrames"], 30000)
            self.assertEqual(len(role["frequencyWindows"]), 10)
            self.assertEqual(role["frequencyWindows"][0]["firstFrame"], 221)
            self.assertEqual(role["frequencyWindows"][-1]["lastFrame"], 30220)
            self.assertEqual(role["gcDeltas"], [10, 10, 10])
            self.assertEqual(role["negativeUsedFrames"], 10)
            self.assertEqual(role["positiveNetUsedBytes"], 29990 * 4)
            self.assertEqual(role["netHeapBytes"], 40000)
            self.assertEqual(len(role["gc0IntervalsSeconds"]), 9)
            self.assertEqual([block["gcDeltas"] for block in role["frequencyWindows"]], [[1, 1, 1]] * 10)
            self.assertEqual(sum(block["netUsedBytes"] for block in role["frequencyWindows"]), role["netHeapBytes"])
            self.assertEqual(sum(block["positiveNetUsedBytes"] for block in role["frequencyWindows"]), role["positiveNetUsedBytes"])
            self.assertEqual(sum(block["negativeUsedFrames"] for block in role["frequencyWindows"]), role["negativeUsedFrames"])
            for previous, current in zip(role["frequencyWindows"], role["frequencyWindows"][1:]):
                self.assertEqual(previous["usedEndBytes"], current["usedStartBytes"])
            self.assertTrue(all(block["observedSeconds"] == 48 for block in role["frequencyWindows"]))

    def test_unregistered_frequency_window_count_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "pair-frequency-window-count"):
            ANALYSIS.analyze(self.directory, frequency_windows=2)

    def test_long_window_rate_uses_collection_counter_not_positive_sample_count(self):
        self.change_json("result.json", pairFrames=30120)
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", frames=30120, lastFrame=30220)
            self.change_json(f"{role}/frame-timing-pair-end.json", frame=30221)
            with (self.directory / role / "frame-times.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.FRAME_COLUMNS)
                for frame in range(100, 30222):
                    collection = 2 * max(0, (frame - 220) // 3000)
                    writer.writerow([frame / 60, 16, frame, False, "utc", "clock", collection, collection, collection, 10000, 500000])
        result = ANALYSIS.analyze(self.directory, frequency_windows=10)
        for role in result["roles"].values():
            self.assertEqual(role["gcDeltas"], [20, 20, 20])
            self.assertEqual(len(role["gcEvents"]), 10)
            self.assertEqual(role["gc0EventsPerMinute"], 20 * 60 / 480)
            self.assertEqual(len(role["gc0IntervalsSeconds"]), 9)

    def test_wrong_client_state(self):
        self.change_json("B/frame-timing-pair-start.json", isClient=False)
        with self.assertRaisesRegex(ValueError, "product-role-or-floor"):
            ANALYSIS.analyze(self.directory)

    def test_changed_camera(self):
        self.change_json("B/frame-timing-pair-end.json", cameraX=1)
        with self.assertRaisesRegex(ValueError, "changed-scenario"):
            ANALYSIS.analyze(self.directory)

    def test_different_peer_scenes(self):
        for boundary in ("start", "end"):
            self.change_json(f"B/frame-timing-pair-{boundary}.json", room="Other room")
        with self.assertRaisesRegex(ValueError, "different-peer-scenarios"):
            ANALYSIS.analyze(self.directory)

    def test_short_table(self):
        source = self.directory / "B/frame-times.tsv"
        rows = source.read_text().splitlines()
        source.write_text("\n".join(rows[:-2]) + "\n")
        with self.assertRaisesRegex(ValueError, "nonconsecutive-or-short-window"):
            ANALYSIS.analyze(self.directory)

    def test_overwritten_vsync(self):
        self.change_json("A/frame-timing-pair-start.json", vSyncCount=1)
        with self.assertRaisesRegex(ValueError, "frame-rate-contract"):
            ANALYSIS.analyze(self.directory)

    def test_failed_recording(self):
        self.change_json("result.json", status="FAIL")
        with self.assertRaisesRegex(ValueError, "pair-recording-status"):
            ANALYSIS.analyze(self.directory)

    def add_combat_load(self, dead_from=None, no_actors=False):
        self.change_json("result.json", pairScenario="Combat")
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", scenario="Combat")
            self.change_json(f"{role}/frame-timing-pair-end.json", playerX=5, cameraX=5, health=2)
            with (self.directory / role / "pair-combat-load.tsv").open("w", newline="", encoding="utf-8") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(ANALYSIS.COMBAT_COLUMNS)
                for frame in range(101, 3221):
                    dead = dead_from is not None and frame >= dead_from
                    writer.writerow([frame, role == "B", True, False, True, False, dead, dead, 0 if dead else 2,
                        0 if no_actors else 2, 2 if role == "A" else 0, frame % 10])

    def test_natural_combat_camera_moves_and_absolute_heap_is_not_live_set(self):
        self.add_combat_load()
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["pairScenario"], "Combat")
        self.assertEqual(result["roles"]["B"]["combatLoad"]["nativeAiEnabledMax"], 0)
        self.assertEqual(result["roles"]["A"]["combatLoad"]["initialActorsAliveMin"], 2)
        self.assertEqual(result["roles"]["B"]["over100"], 1)

    def test_combat_death_keeps_fixed_denominator_but_not_valid_nonreproduction(self):
        self.add_combat_load(dead_from=222)
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "UNCOVERED(combat-load-or-life)")
        self.assertEqual(result["roles"]["B"]["analyzedFrames"], 3000)
        self.assertEqual(result["roles"]["B"]["combatLoad"]["firstDeathOrGhostFrame"], 222)

    def test_empty_combat_cannot_be_idle_baseline(self):
        self.add_combat_load(no_actors=True)
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "UNCOVERED(combat-load-or-life)")
        self.assertEqual(result["roles"]["A"]["combatLoad"]["invalidFrames"], 3000)

    def test_missing_combat_load_is_not_synthesized(self):
        self.add_combat_load()
        (self.directory / "B/pair-combat-load.tsv").unlink()
        with self.assertRaises(FileNotFoundError):
            ANALYSIS.analyze(self.directory)

    def test_boss_requires_actual_boss_load_not_plain_combat(self):
        self.add_combat_load()
        self.change_json("result.json", pairScenario="Boss")
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", scenario="Boss")
        with self.assertRaisesRegex(ValueError, "combat-load-schema"):
            ANALYSIS.analyze(self.directory)
        for role in ("A", "B"):
            path = self.directory / role / "pair-combat-load.tsv"
            rows = path.read_text().splitlines()
            rows = [rows[0] + "\tbossActorsAlive\tnativeBossAiEnabled"] + [
                row + ("\t1\t1" if role == "A" else "\t1\t0") for row in rows[1:]]
            path.write_text("\n".join(rows) + "\n")
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "OBSERVED")
        self.assertEqual(result["roles"]["B"]["combatLoad"]["bossActorsAliveMin"], 1)
        self.assertEqual(len(result["roles"]["B"]["gcEvents"]), 1)
        self.assertEqual(result["roles"]["B"]["gc0IntervalsSeconds"], [])
        path = self.directory / "B/pair-combat-load.tsv"
        path.write_text(path.read_text().replace("\t1\t0\n", "\t0\t0\n"))
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "UNCOVERED(combat-load-or-life)")

    def test_raw_boss_presence_keeps_old_attackable_failure(self):
        self.add_combat_load()
        self.change_json("result.json", pairScenario="Boss")
        for role in ("A", "B"):
            self.change_json(f"{role}/frame-timing-pair.json", scenario="Boss")
            path = self.directory / role / "pair-combat-load.tsv"
            rows = path.read_text().splitlines()
            rows[0] += "\tbossActorsAlive\tnativeBossAiEnabled\tbossPresent\tbossGone\tbossActive\tbossLiving\tbossInRoom\tbossInstance"
            for index in range(1, len(rows)):
                gone = role == "A" and index > 120
                rows[index] += f"\t{0 if gone else 1}\t{1 if role == 'A' and not gone else 0}\t1\t{int(gone)}\t1\t1\t1\t123"
            path.write_text("\n".join(rows) + "\n")
        result = ANALYSIS.analyze(self.directory)
        self.assertEqual(result["status"], "UNCOVERED(combat-load-or-life)")
        self.assertEqual(result["roles"]["A"]["bossPresence"]["status"], "OBSERVED")
        self.assertEqual(result["roles"]["A"]["bossPresence"]["goneFrames"], 3000)
        self.assertEqual(result["roles"]["A"]["bossPresence"]["zeroAttackableWithoutGoneFrames"], 0)
        self.assertEqual(result["roles"]["B"]["bossPresence"]["instanceIds"], [123])

    def test_tick_heap_complete_windows_use_frames_and_calls_separately(self):
        for role in ("A", "B"):
            folder = self.directory / role / "BepInEx/plugins/etgm_logs"
            folder.mkdir(parents=True)
            lines = [f"12:00:00.000 TICKS window=10.0s role={'client' if role == 'B' else 'host'} frames=600 detail=on heap=net-used firstFrame=221 frame=820 heapFrames=600 heapProbeMs=1.200 heapReads=50400 negCalls=1 netWorst=pre:PumpReceive"]
            for index in range(42):
                name = "pre:PumpReceive" if index == 40 else f"sess:Slot{index}"
                value = "4.000" if index == 40 else "0.000"
                signed = "-2.000" if index == 40 else "0.000"
                lines.append(f"12:00:00.000 TICKS   {name} n=10 netPosKB/call=240.000 netPosKB/f={value} netKB/f={signed} negCalls={int(index == 40)}")
            (folder / "etgm_pid1.log").write_text("\n".join(lines), encoding="utf-8")
        result = ANALYSIS.analyze(self.directory)
        heap = result["roles"]["B"]["tickHeap"]
        self.assertEqual(heap["status"], "OBSERVED")
        self.assertEqual(heap["frames"], 600)
        self.assertEqual(heap["heapProbeMsPerFrame"], .002)
        self.assertEqual(heap["slots"][0]["positiveNetKiBPerCall"], 240)
        self.assertEqual(heap["slots"][0]["positiveNetKiBPerFrame"], 4)
        self.assertEqual(heap["slots"][0]["signedNetKiBPerFrame"], -2)
        self.assertEqual(heap["negativeCalls"], 1)

    def test_nested_hash_is_separate_and_must_match_its_header(self):
        self.test_tick_heap_complete_windows_use_frames_and_calls_separately()
        for role in ("A", "B"):
            path = self.directory / role / "BepInEx/plugins/etgm_logs/etgm_pid1.log"
            text = path.read_text().replace("netWorst=pre:PumpReceive", "nestedCalls=600 netWorst=pre:PumpReceive")
            text += "\n12:00:00.000 TICKS   nested:CheckpointLayoutHash n=600 scope=nested parent=sess:TickSession netPosKB/call=2.000 netPosKB/f=2.000 netKB/f=-3.000 negCalls=1\n"
            path.write_text(text, encoding="utf-8")
        result = ANALYSIS.analyze(self.directory)
        heap = result["roles"]["B"]["tickHeap"]
        self.assertEqual(len(heap["slots"]), 42)
        self.assertEqual(len(heap["nestedSlots"]), 1)
        self.assertEqual(heap["positiveNetPre21SlotsKiBPerFrame"], 4)
        self.assertEqual(heap["negativeCalls"], 1)
        self.assertEqual(heap["nestedSlots"][0]["signedNetKiBPerFrame"], -3)
        self.assertIsNone(heap["nestedSlots"][0]["timeMaxMs"])
        path = self.directory / "B/BepInEx/plugins/etgm_logs/etgm_pid1.log"
        path.write_text(path.read_text().replace("nestedCalls=600", "nestedCalls=601"))
        with self.assertRaisesRegex(ValueError, "nested-detail"):
            ANALYSIS.analyze(self.directory)

    def test_nested_hash_time_fields_are_optional_and_reported(self):
        self.test_nested_hash_is_separate_and_must_match_its_header()
        for role in ("A", "B"):
            path = self.directory / role / "BepInEx/plugins/etgm_logs/etgm_pid1.log"
            path.write_text(path.read_text().replace("nestedCalls=601", "nestedCalls=600").replace(
                "nested:CheckpointLayoutHash n=600 scope=nested",
                "nested:CheckpointLayoutHash n=600 p50=0.00ms p95=0.25ms max=76.96ms avg=0.163ms scope=nested"),
                encoding="utf-8")
        result = ANALYSIS.analyze(self.directory)
        nested = result["roles"]["B"]["tickHeap"]["nestedSlots"][0]
        self.assertEqual(nested["timedCalls"], 600)
        self.assertEqual(nested["timeP95MsMax"], .25)
        self.assertEqual(nested["timeMaxMs"], 76.96)
        self.assertEqual(nested["timeAvgMsWeighted"], .163)


if __name__ == "__main__":
    unittest.main()
