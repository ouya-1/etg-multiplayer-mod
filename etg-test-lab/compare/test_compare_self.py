"""End-to-end synthetic cases; artifacts stay in the compare directory."""
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent


def stage(name, detail=""):
    return ("driver_milestone", {"stage": name, "detail": detail})


def kickable(oid=-42, end="settled", n=5, wire=17):
    info = f"id={wire} objectId={oid}"
    deregister = ("deregister_call", {"isKickable": True, "wasRegistered": True, "objectId": oid})
    moving = [("kickable_snapshot", {"rollingCount": 1, "rollingObjectIds": [oid]}) for _ in range(n)]
    rest = [("kickable_snapshot", {"rollingCount": 0, "rollingObjectIds": []})] if end == "settled" else []
    return [stage("floor1_loaded"), stage("kickable_spawned", info), deregister, stage("kickable_kicked", info),
            *moving, *rest, stage("kickable_" + end, info), stage("kickable_observation_complete", info)]


def quarantine(client, **changes):
    oid = -12 if client else 17
    identity = f"wireId=0 objectId={oid} guid=fixture"
    payload = dict(quarantined=True, executed=False, blocked=True, teleported=False, objectId=oid)
    payload.update(changes)
    return [stage("quarantine_target", identity),
            *([("quarantine_event", payload)] if client else []),
            stage("quarantine_attempted" if client else "quarantine_triggered", identity),
            stage("quarantine_observation_complete", identity)]


def drill(pid=13, emitter=-54, named=False):
    detail = "chestId=67"
    post = ("audio_event", dict(op="post", eventName="Play_OBJ_paydaydrill_loop_01", playingId=pid, emitterId=emitter))
    stop = ("audio_event", dict(op="stop_name", eventName="Stop_OBJ_paydaydrill_loop_01", emitterId=emitter)
            if named else dict(op="stop_id", playingId=pid))
    return [post, stage("drill_participant_entered", detail), stop,
            stage("drill_cancelled", detail), stage("drill_observation_complete", detail)]


def memory_case(scenario, rows, mode="candidate", logs=None, **run_fields):
    """Exercise the real reader and CLI with in-memory files for read-only worktrees."""
    import contextlib
    import io
    import stat
    from types import SimpleNamespace
    from unittest.mock import patch
    import compare_run

    files, roles = {}, {}
    for role in ("host", "client"):
        records = []
        for seq, (tag, data, *extra) in enumerate([("probe_awake", {})] + rows.get(role, []), 1):
            row = dict(role=role, seq=seq, tMonoMs=seq, frame=seq, floor=1, room="fixture-room", type=tag, payload=data)
            if extra:
                row.update(extra[0])
            records.append(json.dumps(row))
        files[role + ".jsonl"] = "\n".join(records)
        files[role + ".log"] = (logs or {}).get(role, "")
        roles[role] = dict(exitCode=0, eventsFile=role + ".jsonl", logFile=role + ".log")
    files["run.json"] = json.dumps(dict(scenario=scenario, mode=mode, candidateDll="fixture.dll",
                                       seed=123, roles=roles, residualEtgCount=0, **run_fields))
    output = io.StringIO()
    args = ["compare_run.py", "--run-dir", str(HERE), "--out", "-"]
    original = Path.lstat

    def metadata(path):
        if path.name not in files:
            return original(path)
        return SimpleNamespace(st_mode=stat.S_IFREG, st_nlink=1)

    with patch.object(Path, "open", lambda path, *a, **k: io.StringIO(files[path.name])), \
            patch.object(Path, "lstat", metadata), patch.object(sys, "argv", args), contextlib.redirect_stdout(output):
        code = compare_run.main()
    return code, json.loads(output.getvalue())


MEMORY = __name__ == "__main__" and "--memory" in sys.argv
if MEMORY:
    sys.argv.remove("--memory")


class CompareSelf(unittest.TestCase):
    def case(self, result, scenario="foyer", custom=None, mode="candidate", logs=None, **run_fields):
        if MEMORY:
            if custom is None:
                lobby = stage("lobby_synced")
                custom = {"host": [lobby], "client": [lobby] if result != 2 else []}
                if result == 1:
                    custom["host"].append(("unity_error", {"message": "synthetic assertion"}))
            code, report = memory_case(scenario, custom, mode, logs, **run_fields)
            self.assertEqual(code, result, report)
            self.assertEqual(report["verdict"], ("PASS", "FAIL", "INVALID")[result])
            self.assertLessEqual(len(report["filteredNoiseSamples"]), 10)
            return report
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
        for end in ("settled", "broken"):
            host, peer = kickable(101, end), kickable(-42, end)
            self.case(0, "kickable", {"host": host, "client": peer})
            self.case(2, "kickable", {"host": host, "client": peer[:-2]})
            self.case(2, "kickable", {"host": host, "client": kickable(-42, end, 1)})
            self.case(1, "kickable", {"host": host, "client": kickable(-42, end, wire=20)})
        self.case(1, "kickable", {"host": kickable(), "client": kickable(end="broken")})
        self.case(2, "kickable", {"host": kickable(), "client": kickable()[:-3] + kickable()[-2:]})
        self.case(1, "kickable", {"host": kickable(), "client": kickable() + [kickable()[4]]})

    def test_quarantine(self):
        host = quarantine(False)
        self.case(0, "quarantine", {"host": host, "client": quarantine(True)})
        for key in ("quarantined", "blocked", "executed", "teleported", "objectId"):
            peer = quarantine(True)
            del peer[1][1][key]
            self.case(2, "quarantine", {"host": host, "client": peer})
        self.case(2, "quarantine", {"host": host, "client": quarantine(True, objectId=4)})

    def test_drill(self):
        host, peer = drill(), drill(29)
        self.case(0, "drill", {"host": host, "client": peer})
        self.case(2, "drill", {"host": host[1:], "client": peer})
        self.case(2, "drill", {"host": host, "client": peer[1:]})
        self.case(2, "drill", {"host": host, "client": peer[:-1]})
        self.case(1, "drill", {"host": host, "client": peer[:2] + peer[3:] + [peer[2]]})
        self.case(1, "drill", {"host": host, "client": peer + [peer[0]]})
        self.case(1, "drill", {"host": host, "client": peer[:2] + [host[2]] + peer[3:]})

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

    def test_bound_break_trace(self):
        for status, position, destroyed in ((0, 1, -42), (1, 1.1, -42), (2, 1, 42)):
            peer = kickable(end="broken")
            peer[-2:-2] = [
                ("barrel_motion", {"phase": "break", "objectId": -42, "x": 1, "y": 4, "vy": 3}),
                ("barrel_motion", {"phase": "update", "objectId": -42, "x": position, "y": 4}),
                ("barrel_destroyed", {"objectId": destroyed}),
            ]
            self.case(status, "kickable", {"host": kickable(101, "broken"), "client": peer})

    def test_kickable_identity(self):
        for status, extra in ((2, {"room": "elsewhere"}), (2, {"floor": 2}), (0, {})):
            peer = kickable()
            peer[2] += (extra,)
            self.case(status, "kickable", {"host": kickable(99), "client": peer})
        peer = kickable()
        peer[2][1]["wasRegistered"] = False
        self.case(1, "kickable", {"host": kickable(99), "client": peer})

    def test_kickable_requires_ids_in_new_runs(self):
        for status, ids in ((0, [-42]), (1, [42]), (1, []), (2, None)):
            peer = kickable()
            peer[4][1]["rollingObjectIds"] = ids
            self.case(status, "kickable", {"host": kickable(10), "client": peer})

    def test_named_drill_stop(self):
        for status, emitter in ((0, -77), (1, -88), (2, None)):
            peer = drill(78, -77, named=True)
            peer[2][1]["emitterId"] = emitter
            self.case(status, "drill", {"host": drill(), "client": peer})
        peer = drill(named=True)
        peer[2][1]["eventName"] = "Stop_OBJ_otherdrill_loop_01"
        self.case(1, "drill", {"host": drill(), "client": peer})

    def test_drill_reports_closed_peer_and_unmatched_host(self):
        host, peer = drill(69), drill(78, named=True)
        report = self.case(1, "drill", {"host": host[:2] + host[3:], "client": peer})
        self.assertEqual(report["evidence"], [
            dict(role="host", type="audio_event", seq=2, playingId=69, observationEndSeq=5),
            dict(role="client", type="audio_event", seq=4, op="stop_name", closedPlayingId=78, postSeq=2)])
        self.case(2, "drill", {"client": peer})

    def test_quarantine_requires_trigger_and_no_leaks(self):
        host, peer = quarantine(False), quarantine(True)
        self.case(2, "quarantine", {"client": peer})
        self.case(2, "quarantine", {"host": [stage("floor1_loaded")], "client": peer})
        for leak in ({"executed": True}, {"teleported": True}, {"action": "callback_executed"}):
            self.case(1, "quarantine", {"host": host, "client": peer + [("quarantine_event", leak)]})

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
