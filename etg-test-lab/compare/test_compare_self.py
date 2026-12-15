"""End-to-end synthetic cases; artifacts stay in the compare directory."""
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent


class CompareSelf(unittest.TestCase):
    def case(self, result, scenario="foyer", custom=None):
        with tempfile.TemporaryDirectory(dir=HERE, prefix=".compare-self-") as scratch:
            run = Path(scratch)
            roles = {}
            for role in ("host", "client"):
                rows = [("probe_awake", {})]
                if custom is not None:
                    rows.extend(custom.get(role, []))
                elif result != 2 or role != "client":
                    rows.append(("driver_milestone", {"stage": "lobby_synced"}))
                if custom is None and result == 1 and role == "host":
                    rows.append(("unity_error", {"message": "synthetic assertion"}))
                with (run / (role + ".jsonl")).open("w", encoding="utf-8") as stream:
                    for seq, (tag, payload) in enumerate(rows, 1):
                        stream.write(json.dumps(dict(role=role, seq=seq, tMonoMs=seq, frame=seq,
                                                     floor=1, room="fixture-room", type=tag, payload=payload)) + "\n")
                (run / (role + ".log")).write_text("[Info   : test] Synthetic run\n", encoding="utf-8")
                roles[role] = dict(exitCode=0, eventsFile=str(run / (role + ".jsonl")), logFile=role + ".log")
            (run / "run.json").write_text(json.dumps(dict(scenario=scenario, mode="candidate",
                    candidateDll="fixture.dll", seed=123, roles=roles, residualEtgCount=0)), encoding="utf-8")
            cmd = [sys.executable, "-I", "-S", "-B", str(HERE / "compare_run.py"),
                   "--run-dir", str(run), "--scenario", "auto", "--out", "result.json"]
            proc = subprocess.run(cmd, capture_output=True, text=True, cwd=HERE, check=False)
            self.assertEqual(proc.returncode, result, proc.stderr + proc.stdout)
            self.assertEqual(json.loads((run / "result.json").read_text(encoding="utf-8"))["verdict"],
                             ("PASS", "FAIL", "INVALID")[result])

    def test_pass(self):
        self.case(0)

    def test_fail(self):
        self.case(1)

    def test_invalid(self):
        self.case(2)


    def test_kickable(self):
        def stage(name):
            return ("driver_milestone", {"stage": name})
        def call(registered):
            return ("deregister_call", {"isKickable": True, "wasRegistered": registered, "objectId": 42})
        rolling = ("kickable_snapshot", {"rollingCount": 1})
        floor = stage("floor1_loaded")
        host = [floor, stage("kickable_spawned"), stage("kickable_kicked")]
        for expected, body in ((0, [call(True), rolling]), (1, [call(True), rolling, call(False)]),
                               (2, [rolling]), (2, [rolling, call(True)])):
            with self.subTest(expected=expected):
                self.case(expected, "kickable", {"host": host, "client": [floor] + body})

    def test_quarantine(self):
        blocked = ("quarantine_event", {"quarantined": True, "executed": False, "blocked": True})
        moved = ("quarantine_event", {"quarantined": True, "executed": True, "teleported": True})
        asserted = ("driver_milestone", {"stage": "quarantine_checked",
                    "detail": {"attempted": True, "blocked": True}})
        for expected, body in ((0, [blocked]), (1, [moved]), (2, [asserted])):
            with self.subTest(expected=expected):
                self.case(expected, "quarantine", {"client": body})

    def test_drill(self):
        post = ("audio_event", {"op": "post", "eventName": "Play_OBJ_paydaydrill_loop_01", "playingId": 13})
        stop = ("audio_event", {"op": "stop_id", "playingId": 13})
        unrelated = ("audio_event", {"op": "stop_id", "playingId": 14})
        done = ("driver_milestone", {"stage": "drill_observation_complete"})
        for expected, body in ((0, [post, stop, done]), (1, [post, unrelated, done]),
                               (1, [post, done, stop]), (2, [post, stop])):
            with self.subTest(expected=expected):
                self.case(expected, "drill", {"client": body})

    def test_bullat(self):
        def sample(expected, actual):
            return ("animator_sample", {"actor": "Bullat", "objectId": 42, "clip": "fly",
                    "expectedClip": "fly", "displayFrame": actual, "expectedDisplayFrame": expected})
        moving = [sample(1, 1), sample(2, 2)]
        frozen = [sample(1, 1), sample(2, 1)]
        clip_only = [("animator_sample", {"actor": "Bullat", "clip": "fly", "objectId": 42})]
        for expected, body in ((0, moving), (1, frozen), (2, clip_only), (2, [sample(1, 1)])):
            with self.subTest(expected=expected):
                self.case(expected, "bullat", {"host": moving, "client": body})


if __name__ == "__main__":
    unittest.main(verbosity=2)
