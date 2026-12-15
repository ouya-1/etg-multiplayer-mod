"""End-to-end synthetic cases; artifacts stay in the compare directory."""
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent


class CompareSelf(unittest.TestCase):
    def case(self, result, scenario="foyer", custom=None, mode="candidate", logs=None, **run_fields):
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
                    for seq, (tag, payload, *extra) in enumerate(rows, 1):
                        row = dict(role=role, seq=seq, tMonoMs=seq, frame=seq,
                                   floor=1, room="fixture-room", type=tag, payload=payload)
                        if extra:
                            row.update(extra[0])
                        stream.write(json.dumps(row) + "\n")
                log = (logs or {}).get(role, "[Info   : test] Synthetic run\n")
                (run / (role + ".log")).write_text(log, encoding="utf-8")
                roles[role] = dict(exitCode=0, eventsFile=str(run / (role + ".jsonl")), logFile=role + ".log")
            (run / "run.json").write_text(json.dumps(dict(scenario=scenario, mode=mode,
                    candidateDll="fixture.dll", seed=123, roles=roles, residualEtgCount=0,
                    **run_fields)), encoding="utf-8")
            cmd = [sys.executable, "-I", "-S", "-B", str(HERE / "compare_run.py"),
                   "--run-dir", str(run), "--scenario", "auto", "--out", "result.json"]
            proc = subprocess.run(cmd, capture_output=True, text=True, cwd=HERE, check=False)
            self.assertEqual(proc.returncode, result, proc.stderr + proc.stdout)
            report = json.loads((run / "result.json").read_text(encoding="utf-8"))
            self.assertEqual(report["verdict"], ("PASS", "FAIL", "INVALID")[result])
            self.assertEqual(report, json.loads(proc.stdout))
            self.assertLessEqual(len(report["filteredNoiseSamples"]), 10)
            return report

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
                self.case(expected, "quarantine", {"host": [("driver_milestone", {"stage": "quarantine_triggered"})],
                                                   "client": body})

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


    def test_startup_only_and_role_budget(self):
        text = "Deregistering an unregistered interactable. Talk to Brent."
        line = "[Error  : Unity Log] " + text + "\n"
        lobby = ("driver_milestone", {"stage": "lobby_synced"})
        early = ("unity_error", {"message": text}, {"floor": 0, "frame": 18})
        late = ("bepinex_error", {"message": text}, {"floor": 1})
        for status, rows, log, count in (
                (0, [early] * 3, line, 4), (1, [early] * 4, line, 4),
                (1, [early] * 5, "", 4), (1, [late], line, 1),
                (1, [], "lobby_synced\n" + line, 0), (1, [], "\n" * 120 + line, 0),
                (0, [], "\n" * 119 + line, 1),
                (1, [("probe_tick", {})] * 34 + [(early[0], early[1], {"floor": 0, "frame": 61})], "", 0)):
            with self.subTest(status=status, count=count, lines=len(log)):
                case = {"host": rows + [lobby], "client": [lobby]}
                report = self.case(status, custom=case, mode="headless", logs={"host": log})
                self.assertEqual(report["filteredNoiseCount"], count)
        self.case(1, custom={"host": [early, lobby], "client": [lobby]})
        generic = ("unity_error", {"message": "Doing startup foyer checks!"})
        report = self.case(0, custom={"host": [early] * 4 + [lobby],
                                      "client": [generic] * 8 + [early] * 4 + [lobby]}, mode="headless")
        self.assertEqual((report["filteredNoiseCount"], len(report["filteredNoiseSamples"])), (16, 10))

    def test_runner_error_invalidates_complete_run(self):
        lobby = ("driver_milestone", {"stage": "lobby_synced"})
        roles = {"host": [lobby], "client": [lobby]}
        report = self.case(2, custom=roles, runnerError="client cleanup failed")
        self.assertEqual(report["reason"], "runner error: client cleanup failed")
        for empty in (None, ""):
            self.case(0, custom=roles, runnerError=empty)

    def test_brent_cutoff_is_first_milestone_per_role(self):
        text = "Deregistering an unregistered interactable. Talk to Brent."
        lobby = ("driver_milestone", {"stage": "lobby_synced"})
        floor = ("driver_milestone", {"stage": "floor1_loaded"})
        for first, second, kind in ((lobby, floor, "unity_error"), (floor, lobby, "bepinex_error")):
            warning = (kind, {"message": text}, {"floor": 0, "frame": 18})
            roles = {"host": [lobby], "client": [first, warning, second]}
            report = self.case(1, custom=roles, mode="headless",
                               logs={"client": "[Error : Unity Log] " + text + "\n"})
            self.assertIn({"role": "client", "seq": 3, "type": kind}, report["evidence"])
            self.assertEqual(report["filteredNoiseCount"], 1)  # Only the early text copy.
        # Host seq=2 is not a cutoff for a client that has not reached its own milestone.
        roles = {"host": [lobby], "client": [("probe_tick", {}), warning, lobby]}
        self.assertEqual(self.case(0, custom=roles, mode="headless")["filteredNoiseCount"], 1)

    def test_probe_flush_error_invalidates_complete_run(self):
        lobby = ("driver_milestone", {"stage": "lobby_synced"})
        warning = ("probe_hook_warn", {"hook": "flush_error", "message": "IOException: synthetic"})
        report = self.case(2, custom={"host": [lobby, warning], "client": [lobby]})
        self.assertEqual(report["reason"], "probe event flush failed")

    def test_foyer_completion_and_failure(self):
        lobby = ("driver_milestone", {"stage": "lobby_synced"})
        done = ("driver_milestone", {"stage": "scenario_done"})
        report = self.case(0, custom={"host": [lobby, done], "client": [lobby]})
        self.assertIn({"role": "host", "seq": 3, "type": "driver_milestone"}, report["evidence"])
        self.case(1, custom={"host": [lobby], "client": [lobby, ("driver_milestone", {"stage": "scenario_failed"})]})

    def test_kickable_identity(self):
        host = [("driver_milestone", {"stage": s}) for s in ("floor1_loaded", "kickable_spawned", "kickable_kicked")]
        call = ("deregister_call", {"isKickable": True, "wasRegistered": True, "objectId": -42})
        for expected, ids, extra in ((0, [-42], {}), (1, [42], {}), (2, [-42], {"room": "elsewhere"}),
                                     (2, [-42], {"floor": 2})):
            snap = ("kickable_snapshot", {"rollingCount": 1, "rollingObjectIds": ids}, extra)
            self.case(expected, "kickable", {"host": host, "client": [host[0], call, snap]})

    def test_kickable_requires_ids_in_new_runs(self):
        host = [("driver_milestone", {"stage": s}) for s in ("floor1_loaded", "kickable_spawned", "kickable_kicked")]
        host.append(("kickable_snapshot", {"rollingCount": 1, "rollingObjectIds": [-92628]}))
        call = ("deregister_call", {"isKickable": True, "wasRegistered": True, "objectId": -92270})
        for status, payload in ((0, {"rollingCount": 1, "rollingObjectIds": [-92270]}),
                                (1, {"rollingCount": 1, "rollingObjectIds": []}),
                                (2, {"rollingCount": 1}), (2, {"rollingCount": 0, "rollingObjectIds": []})):
            snap = ("kickable_snapshot", payload)
            self.case(status, "kickable", {"host": host, "client": [host[0], call, snap]})

    def test_named_drill_stop(self):
        post = ("audio_event", {"op": "post", "eventName": "Play_OBJ_paydaydrill_loop_01", "playingId": 13})
        stop = ("audio_event", {"op": "stop_name", "eventName": "Stop_OBJ_paydaydrill_loop_01"})
        other = ("audio_event", {"op": "stop_name", "eventName": "Stop_OBJ_otherdrill_loop_01"})
        done = ("driver_milestone", {"stage": "drill_observation_complete"})
        for status, rows in ((0, [post, stop, done]), (1, [post, done]), (1, [post, other, done]),
                             (1, [post, done, stop]), (2, [stop, done])):
            self.case(status, "drill", {"host": [stop], "client": rows})

    def test_drill_reports_closed_peer_and_unmatched_host(self):
        def post(seq, playing_id):
            return ("audio_event", {"op": "post", "eventName": "Play_OBJ_paydaydrill_loop_01",
                                    "playingId": playing_id}, {"seq": seq})
        def done(seq):
            return ("driver_milestone", {"stage": "drill_observation_complete"}, {"seq": seq})
        stop = ("audio_event", {"op": "stop_name", "eventName": "Stop_OBJ_paydaydrill_loop_01",
                                "playingId": 80}, {"seq": 118, "room": "Dungeonator.RoomHandler"})
        client = [post(106, 78), stop, done(124)]
        report = self.case(1, "drill", {"host": [post(230, 69), done(248)], "client": client})
        self.assertEqual(report["evidence"], [
            dict(role="host", type="audio_event", seq=230, playingId=69, observationEndSeq=248),
            dict(role="client", type="audio_event", seq=118, op="stop_name", closedPlayingId=78, postSeq=106)])
        self.case(0, "drill", {"client": client})

    def test_quarantine_requires_trigger_and_no_leaks(self):
        floor = ("driver_milestone", {"stage": "floor1_loaded"})
        blocked = ("quarantine_event", {"quarantined": True, "executed": False, "blocked": True, "teleported": False})
        self.case(2, "quarantine", {"client": [blocked]})
        self.case(0, "quarantine", {"host": [floor], "client": [blocked]})
        for leak in ({"executed": True}, {"teleported": True}, {"action": "callback_executed"}):
            self.case(1, "quarantine", {"host": [floor], "client": [blocked, ("quarantine_event", leak)]})

    def test_bullat_per_group(self):
        def sample(frame, **changes):
            payload = dict(actor="Bullat", clip="fly", expectedClip="fly", objectId=42,
                           displayFrame=frame, expectedDisplayFrame=frame)
            return ("animator_sample", dict(payload, **changes))
        moving = [sample(1), sample(2)]
        for status, rows in ((0, moving), (2, moving + [sample(1, objectId=7)]),
                             (2, [sample(1), sample(1)]), (2, moving + [sample(3, displayFrame=-1)]),
                             (2, [sample(1), sample(2, expectedDisplayFrame=None)]),
                             (2, [sample(1), sample(2, displayFrame=None)]),
                             (1, [sample(1), sample(2, expectedClip="other")]),
                             (1, [sample(1, clip="sprite_mismatch", displayFrame=-1)]),
                             (1, [sample(1), sample(2, displayFrame=1)])):
            self.case(status, "bullat", {"host": moving, "client": rows})


if __name__ == "__main__":
    unittest.main(verbosity=2)
