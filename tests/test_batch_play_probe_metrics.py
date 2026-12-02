"""固定帧探针的合成回归；不启动游戏。"""

import csv
from datetime import datetime, timedelta
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("batch_metrics", ROOT / "tools/analyze_batch_play_probe.py")
METRICS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(METRICS)
FRAMES = 3120
FIRST = 1200
LAST = FIRST + FRAMES - 1
WALL = datetime.fromisoformat("2026-12-02T23:59:40+08:00")


def write_json(path, **values):
    path.write_text(json.dumps(values), encoding="utf-8")


class BatchPlayProbeMetricsTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(dir=ROOT)
        self.directory = Path(temporary.name).resolve()
        self.assertEqual(self.directory.parent, ROOT)
        self.addCleanup(temporary.cleanup)

    def fixture(self, name, *, packed=True, extra=0, missing_vitals=False, seed=3095, short=False,
                invalid_load=False, failure="", only_edges=False):
        run = self.directory / name
        run.mkdir()
        write_json(run / "result.json", status="FAIL" if failure else "RECORDED", failure=failure,
                   frameTimingPair=True, pairFrames=FRAMES, pairScenario="Combat", pairFloor=1, pairFrameRate=60,
                   seed=seed, networkProfile="Direct", captureProfile="Performance", perfCounters=False)
        for role, pid in (("A", 1420), ("B", 1920)):
            source = run / role
            source.mkdir()
            write_json(source / "launch.json", pid=pid)
            write_json(source / "frame-timing-pair.json", status="RECORDED", role=role, scenario="Combat",
                       firstFrame=FIRST, lastFrame=LAST, frames=FRAMES, productAcceptance=False)
            state = dict(floor=1, scene="tt_castle", room="Castle Combat", character="Rogue", cameraSize=7,
                         targetFrameRate=60, vSyncCount=0, isClient=role == "B", sessionStarted=True,
                         loading=False, foyer=False)
            write_json(source / "frame-timing-pair-start.json", frame=FIRST - 1, **state)
            write_json(source / "frame-timing-pair-end.json", frame=LAST + 1, **state)
            with (source / "frame-times.tsv").open("w", encoding="utf-8", newline="") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow(("frame", "loading", "seconds", "wallClock"))
                for frame in range(FIRST - 1, LAST + 2):
                    if short and role == "B" and frame == FIRST + 20:
                        continue
                    elapsed = (frame - FIRST) / 60
                    writer.writerow((frame, False, f"{100 + elapsed:.3f}", (WALL + timedelta(seconds=elapsed)).isoformat()))
            with (source / "pair-combat-load.tsv").open("w", encoding="utf-8", newline="") as stream:
                writer = csv.writer(stream, delimiter="\t")
                writer.writerow("frame isClient sessionStarted sameRoom loading inputOverridden dead ghost health initialActorsAlive nativeAiEnabled projectileStates".split())
                for frame in range(FIRST, LAST + 1):
                    writer.writerow((frame, role == "B", True, True, False, False,
                                     invalid_load and frame == FIRST + 40, False, 4, 2, int(role == "A"), frame % 3))
            log = source / "BepInEx/plugins/etgm_logs" / f"etgm_pid{pid}.log"
            log.parent.mkdir(parents=True)
            lines = []
            for offset, frames, total, rate, flags in (
                    (5, 11, 500, 500, ""), (12, 100, 60 + extra, 2, ""), (22, 300, 60 + extra, 4, ""),
                    (32, 50, 500, 500, " loadFrames=2"), (52, 11, 500, 500, "")):
                if only_edges and offset in (12, 22, 32):
                    continue
                stamp = (WALL + timedelta(seconds=offset)).isoformat(timespec="milliseconds")[11:23]
                vitals = "" if missing_vitals and role == "B" and offset == 22 else " vitals=5ms"
                lines.extend((f"{stamp} PROFILE window=10.0s frames={frames}{flags}",
                              f"{stamp} PROFILE   phases: tail={total}ms session=20ms net=10ms{vitals}"))
                if packed:
                    lines.append(f"{stamp} PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"
                                 f" telegraphs,{frames},11.125,1.100,50 bossPresentation,{frames},9.000,0.100,70")
                else:
                    lines.extend((f"{stamp} PROFILE   combat-part=telegraphs n={frames} total=11.125ms max=1.100ms peakFrame=50",
                                  f"{stamp} PROFILE   combat-part=bossPresentation n={frames} total=9.000ms max=0.100ms peakFrame=70"))
                elapsed = 105 if offset == 32 else 100 + offset
                lines.append(f"{stamp} ALLOC-ATTR role={'host' if role == 'A' else 'client'} t={elapsed:.1f}"
                             f" win=10.0s frames={frames} modKB/f={rate:.1f} preKB/f=0.0 midKB/f=1.0")
            log.write_text("\n".join(lines) + "\n", encoding="utf-8")
        return run

    def test_weighting_complete_windows_and_packed_legacy_equivalence_across_midnight(self):
        candidate = METRICS.analyze_run(self.fixture("candidate", extra=20, failure="late capture failure"))
        baseline = METRICS.analyze_run(self.fixture("baseline", packed=False))
        self.assertEqual(candidate["runnerFailure"], "late capture failure")
        for role, comparison in METRICS.compare(candidate, baseline).items():
            with self.subTest(role=role):
                sample = candidate["roles"][role]
                self.assertEqual(sample["window"]["frames"], FRAMES)
                self.assertIn("2026-12-03", sample["window"]["lastWall"])
                profile = sample["profileMsPerFrame"]
                alloc = sample["allocKBPerFrame"]
                self.assertEqual((profile["lines"], alloc["lines"]), ([5, 9], [8, 12]))
                self.assertEqual((profile["windows"], profile["frames"], alloc["frames"]), (2, 400, 400))
                self.assertAlmostEqual(profile["metrics"]["telegraphs"]["value"], 22.25 / 400)
                self.assertAlmostEqual(alloc["metrics"]["modKB/f"]["value"], 3.5)
                self.assertEqual(comparison["status"], "OBSERVED")
                self.assertAlmostEqual(comparison["candidateMinusBaseline"]["profileMsPerFrame"]["tail"], 0.1)
                self.assertEqual(comparison["candidateMinusBaseline"]["profileMsPerFrame"]["telegraphs"], 0.0)
                self.assertEqual(comparison["candidateMinusBaseline"]["allocKBPerFrame"]["preKB/f"], 0.0)

    def test_top_eight_omission_is_partial_not_zero_or_a_delta(self):
        candidate = METRICS.analyze_run(self.fixture("candidate", missing_vitals=True))
        baseline = METRICS.analyze_run(self.fixture("baseline"))
        result = METRICS.compare(candidate, baseline)
        self.assertEqual(result["A"]["status"], "OBSERVED")
        self.assertEqual(result["B"]["status"], "PARTIAL")
        vitals = candidate["roles"]["B"]["profileMsPerFrame"]["metrics"]["vitals"]
        self.assertEqual(vitals, {"value": 0.05, "windows": 1, "frames": 100, "status": "partial"})
        self.assertIsNone(result["B"]["candidateMinusBaseline"]["profileMsPerFrame"]["vitals"])

    def test_missing_or_short_samples_do_not_generate_deltas(self):
        candidate = METRICS.analyze_run(self.fixture("candidate", short=True, only_edges=True))
        baseline = METRICS.analyze_run(self.fixture("baseline"))
        result = METRICS.compare(candidate, baseline)
        self.assertIn("consecutive frame rows", candidate["roles"]["B"]["windowMissing"])
        self.assertEqual(result["B"]["status"], "UNCOVERED")
        self.assertEqual(candidate["roles"]["A"]["profileMsPerFrame"]["windows"], 0)
        self.assertEqual(candidate["roles"]["A"]["allocKBPerFrame"]["windows"], 0)
        self.assertEqual(result["A"]["status"], "UNCOVERED")

    def test_rejects_different_workload_settings_and_invalid_load(self):
        baseline = METRICS.analyze_run(self.fixture("baseline"))
        different = METRICS.analyze_run(self.fixture("different", seed=3096))
        invalid = METRICS.analyze_run(self.fixture("invalid", invalid_load=True))
        for role in ("A", "B"):
            with self.subTest(role=role):
                self.assertEqual(METRICS.compare(different, baseline)[role]["reason"], ["seed"])
                self.assertEqual(METRICS.compare(invalid, baseline)[role]["status"], "UNCOVERED")
                self.assertEqual(invalid["roles"][role]["combatLoad"]["firstInvalidFrame"], FIRST + 40)

    def test_fixed_frame_log_coverage(self):
        path = self.fixture("exceptions", short=True)
        for role in ("A", "B"):
            (path / role / "realplay.log").write_text("capture started\n", encoding="utf-8")
        (path / "B" / "player.log").write_text("UnityException: fixture record\n", encoding="utf-8")
        roles = METRICS.analyze_run(path)["roles"]
        self.assertIsNone(roles["A"]["diagnostics"]["totalExceptionRecords"])
        self.assertEqual(roles["B"]["diagnostics"]["totalExceptionRecords"], 1)
        self.assertIn("windowMissing", roles["B"])

    def combat_fixture(self, name, *, fallback=False, terminal=True, missing_alloc=False):
        run = self.fixture(name, failure="PROBE_FAILED A: elevator boarding on foot")
        if not terminal:
            (run / "result.json").unlink()
        for role, pid in (("A", 1420), ("B", 1920)):
            source = run / role
            write_json(source / "launch.json", pid=pid, start=WALL.isoformat())
            (source / "combat.tsv").write_text(
                "seconds\tfloor\tphase\thp\tshots\thits\tenemyShots\tdeaths\n"
                "102\t1\twalk\t100\t2\t1\t0\t0\n"
                "103\t1\tfight\t100\t3\t2\t0\t0\n"
                "129\t1\twalk\t97\t23\t13\t14\t1\n"
                "145\t1\tfight\t98\t25\t16\t16\t1\n"
                "146\t1\tboard-elevator\t98\t26\t17\t16\t1\n", encoding="utf-8")
            anchors = "\n".join(f"{100 + elapsed:.2f} MUSIC-TRACE utc={(WALL + timedelta(seconds=elapsed)).isoformat()}"
                                for elapsed in (1, 40))
            (source / "realplay.log").write_text(anchors + "\n143.00 CHECK True COMBAT live native boss observed before first clear"
                "\n150.0 FAIL System.TimeoutException: Combat elevator boarding on foot\n", encoding="utf-8")
            (source / "player.log").write_text("[Info : EtG Multiplayer] System.InvalidOperationException: mirror\n"
                "[Error : Unity Log] UnityException: native event\n", encoding="utf-8")
            if fallback:
                (source / "frame-times.tsv").unlink()
            lines = ["23:59:45.000 System.InvalidOperationException: caught in product"]
            for elapsed, count in ((2, 5), (12, 100), (22, 100), (32, 300), (42, 300)):
                if elapsed == 32 and missing_alloc:
                    continue
                stamp = (WALL + timedelta(seconds=elapsed)).isoformat(timespec="milliseconds")[11:23]
                lines.extend((f"{stamp} PROFILE window=10.0s frames={count}",
                              f"{stamp} PROFILE   phases: tail=10ms session=20ms net=5ms",
                              f"{stamp} ALLOC-ATTR role={'host' if role == 'A' else 'client'} t={100 + elapsed}.0"
                              f" win=10.0s frames={count} modKB/f={elapsed / 10:.1f} midKB/f=0.1"))
            (source / "BepInEx/plugins/etgm_logs" / f"etgm_pid{pid}.log").write_text("\n".join(lines), encoding="utf-8")
        return run

    def test_combat_cutoff_counters_and_adjacent_alloc_with_no_mirror_duplication(self):
        path = self.combat_fixture("bounded", missing_alloc=True)
        run = METRICS.analyze_run(path, mode="combat")
        role = run["roles"]["A"]
        self.assertEqual(role["window"]["cutoff"]["afterCutoff"], {"phase": "board-elevator", "seconds": 146.0})
        self.assertEqual(role["window"]["observations"]["shots"], {"inInterval": 22, "atCutoff": 25})
        self.assertEqual(role["window"]["observations"]["hits"]["atCutoff"], 16)
        self.assertEqual(role["window"]["observations"]["sampledHpLoss"], 3.0)
        self.assertEqual(role["diagnostics"]["totalExceptionRecords"], 3)
        self.assertEqual(role["diagnostics"]["probe"]["inFightExceptionRecords"], 0)
        self.assertEqual(role["diagnostics"]["probe"]["bossClearEvidence"][0]["seconds"], 143.0)
        alloc = role["allocKBPerFrame"]
        self.assertEqual(alloc["windows"], 1)
        self.assertEqual(alloc["ranges"][0]["startUnitySeconds"], 112.0)
        self.assertEqual(alloc["ranges"][0]["endUnitySeconds"], 122.0)
        self.assertEqual(alloc["metrics"]["preKB/f"]["status"], "unavailable")
        self.assertEqual(role["profileMsPerFrame"]["windows"], 2)
        self.assertEqual(run["runnerStatus"], "FAIL")

    def test_combat_can_use_log_clock_but_live_cutoff_has_no_comparison(self):
        candidate = METRICS.analyze_run(self.combat_fixture("candidate", fallback=True), mode="combat")
        baseline = METRICS.analyze_run(self.combat_fixture("baseline"), mode="combat")
        pending = METRICS.analyze_run(self.combat_fixture("pending", terminal=False), mode="combat")
        for role in ("A", "B"):
            with self.subTest(role=role):
                sample = candidate["roles"][role]
                self.assertIn("MUSIC-TRACE", sample["window"]["clockSource"])
                self.assertEqual(sample["allocKBPerFrame"]["windows"], 3)
                matched = METRICS.compare(candidate, baseline)[role]
                self.assertEqual(matched["status"], "PARTIAL")
                self.assertEqual(matched["candidateMinusBaseline"]["profileMsPerFrame"]["tail"], 0.0)
                self.assertEqual(METRICS.compare(candidate, pending)[role]["reason"], "natural combat cutoff not finalized")


if __name__ == "__main__":
    unittest.main()
