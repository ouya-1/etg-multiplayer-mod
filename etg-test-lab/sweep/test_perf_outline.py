"""Offline Wave 2 controls, including the real parsers. No disk fixtures or game required."""
import copy
import io
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parents[1] / "tools")]

import analyze_frame_timing_pair as pair
import analyze_highlight as highlight
import analyze_old_king_perf as king
import analyze_play_stutter as stutter
import gun_coverage
import sweep_gates as gates
import test_regression_5bugs as reg5


def archive(files):
    def open_file(path, mode="r", *args, **kwargs):
        assert mode in ("rb", "r"), "fixtures are read-only"
        if str(path) not in files:
            raise FileNotFoundError(f"No such file: {path}")
        text = files[str(path)]
        return io.BytesIO(text.encode()) if mode == "rb" else io.StringIO(text)
    return patch.object(Path, "open", open_file)


def payload(role):
    frames = []
    for frame in range(1, 3121):
        live = (60, 61, 140, 141)[frame % 4]
        born = 64 if frame == 200 else 0
        retired = 64 if frame == 300 else 0
        frames.append([frame, 16, frame // 1000, 0, 0, 1000 + frame, live, 2, 1, live, live, live,
                       born, retired, 1, 68, int(retired > 0), 264 if retired else 0, 1, int(retired > 0), 0,
                       7, 1, 1, 0])
    marks = []

    def add(stage, frame, stamp):
        for i in range(1, 65):
            marks.append([stage, frame, i, 99 if stage <= 4 else 0, 64 if stage == 1 else 0, stamp,
                          0, 0 if stage in (1, 4, 8) else -1, stage in (1, 4),
                          "BulletKingSuck1" if stage == 8 else None, 15 if stage == 8 else 0])

    if role == "host":
        add(0, 200, 101)
        add(8, 200, 102)
        add(1, 200, 103)
        add(5, 300, 1500)
    else:
        add(2, 198, 100)
        add(3, 199, 102)
        add(4, 200, 112)
        marks.append([7, 200, 0, 99, 64, 116, 6, -1, False, None, 0])
        add(6, 300, 1501)
    return dict(columns=king.COLUMNS, frequency=1000, frames=frames, marks=marks, lost=None, shots=0, movingFrames=400)


def outline_sample(stage, role):
    host = role == "host"
    self_on, team_on = highlight.expected(stage, host)
    native = [0., 0., 0., 1.]

    def binding(slot, local, enabled):
        return dict(slot=slot, body=10 + slot, atlas=1, sprite=3, children=1, linked=True,
                    edge=20 + slot, material=30 + slot, bodyVisible=stage != "hidden",
                    edgeVisible=stage != "hidden" and (local or enabled),
                    shader="Brave/Internal/SinglePassOutline", rgba=highlight.color(slot) if enabled else native)
    r = {"stage": stage, "self": self_on, "team": team_on, "native": native,
         "flash": stage == "flash_off", "stealth": stage in ("stealth", "hidden"),
         "remoteStealth": stage in ("stealth", "hidden"), "remoteHidden": stage == "hidden",
         "alternate": stage == "costume", "hostDown": stage == "down", "localDown": host and stage == "down",
         "deaths": int(stage in ("down", "revived", "saved")), "revived": int(stage in ("revived", "saved")),
         "local": binding(int(not host), True, self_on), "remote": binding(int(host), False, team_on)}
    if stage in ("warm", "both_on"):
        r.update(warmMs=[.2] * 100, outlineFrames=200 if stage == "warm" else 100, coldFrames=1)
    if stage in ("saved", "reload"):
        r["saved"] = "10" if host else "00"
    return r


def duo(root, mode, mutate=None, *, headless=False):
    scenario = "highlight" if mode in ("exercise", "reload") else "old_king_perf"
    old = scenario == "old_king_perf"
    run = dict(scenario=scenario, mode="desktop", seed=10, runnerError=None, residualEtgCount=0,
               roles={r: dict(exitCode=0) for r in gates.ROLES}, candidateDll="candidate.dll",
               startedAtUtc="2026-01-01T01:00:00Z", finishedAtUtc="2026-01-01T01:01:00Z")
    files = {}
    for role in gates.ROLES:
        stream = []

        def add(kind, p):
            n = len(stream) + 1
            stream.append(dict(type=kind, payload=p, role=role, seq=n, frame=100 + n, tMonoMs=1000 + n,
                               room=king.ROOM if old else "entrance", floor=4 if old else 1))

        add("po_ready", {"scenario": scenario})
        receipt = "tt_castle|1|1|10|11|1"
        if old:
            for i, scene in enumerate(king.SCENES, 1):
                add("boss_arena_floor_sync", dict(scene=scene, role=role, generation=i, epoch=1, seed=10,
                                                  layoutHash=11, binding=1))
            receipt = "tt_cathedral|4|1|10|11|1"
        add("po_start", dict(run=("2" if mode == "reload" else "1") * 32, receipt=receipt,
                             previousRun="1" * 32 if mode == "reload" else None,
                             seed=10, mode=mode, character="Pilot" if role == "host" else "Soldier",
                             gun=1, difficulty="normal", preset=0, players=2, width=1280, height=720,
                             fps=60, vSync=0, graphics=True, cpu="cpu", gpu="gpu", wire=0 if old else -1))
        if old:
            add("po_boss", dict(room=king.ROOM, guid=king.KING, tileset=8, wire=0, ai=role == "host", firing=True,
                                damageEnabled=True, input="strafe70-no-fire" if mode == "pressure" else "strafe70-attack",
                                healthBonus=97 if mode == "pressure" else 0, maxHealth=100 if mode == "pressure" else 3))
            if mode == "pressure":
                add("po_perf", payload(role))
                add("po_end", dict(receipt=receipt, bound=True, connected=True, sameRoom=True))
            else:
                add("po_battle", dict(attacks=3, initialHp=100, bossGone=True, cleared=True, alive=True))
        else:
            for stage in ("reload",) if mode == "reload" else highlight.STAGES:
                add("po_highlight", outline_sample(stage, role))
                if stage == "flash_off":
                    add("po_flash", {"whenDisabled": True})
        add("driver_milestone", dict(stage="scenario_done", detail=scenario))
        if headless:
            run["mode"] = "headless"
            event(stream, "po_start").update(graphics=False, gpu="", width=0, height=0)
            for row in stream:
                if row["type"] == "po_highlight":
                    row["payload"].update(local=None, remote=None, warmMs=[])
        if mutate:
            mutate(role, stream, run)
        files[str(root / f"{role}.events.ndjson")] = "\n".join(map(json.dumps, stream)) + "\n"
        files[str(root / f"{role}.BepInEx.log")] = "startup\n"
        files[str(root / f"{role}.unity.log")] = "startup\n"
    files[str(root / "run.json")] = json.dumps(run)
    return files


def event(stream, kind, stage=None):
    return next(r["payload"] for r in stream if r["type"] == kind
                and (stage is None or r["payload"].get("stage") == stage))


def perf_run(change=None, mode="pressure"):
    with archive(duo(Path("king"), mode, change)):
        return king.analyze(Path("king"), mode)


class KingTests(unittest.TestCase):
    def test_frame_load_and_lifetimes(self):
        result = perf_run()
        self.assertEqual(result["status"], "GREEN", result["issues"])
        m = result["roles"]["host"]
        self.assertEqual(m["gcDeltas"], [3, 0, 0])
        self.assertEqual(m["netHeapBytes"], 3000)
        self.assertEqual([v["frames"] for v in m["tiers"].values()], [750, 1500, 750])
        self.assertEqual(m["frameMs"]["p99"], 16)
        self.assertEqual(result["groups"]["retiredIds"], 64)
        self.assertEqual(result["groups"]["commitMs"]["max"], 6)
        self.assertEqual(result["groups"]["firstShowFrames"]["max"], 2)

    def test_risk_and_slow_streak(self):
        f = payload("client")
        for r in f["frames"][120:160]:
            r[1] = 101
        result = king.frame_metrics(f, "client", [])
        self.assertTrue(result["absoluteRisk"])
        self.assertEqual(result["frameMs"]["longestOver50"], 40)

    def test_lost_frame_or_missing_gc(self):
        for remove in (True, False):
            def mutate(role, rows, run):
                frames = event(rows, "po_perf")["frames"]
                if remove:
                    frames.pop(121)
                else:
                    frames[121][2] = None
            self.assertEqual(perf_run(mutate)["status"], "YELLOW")

    def test_zero_load_and_unreached_tier(self):
        for n in (0, 140):
            f = payload("host")
            for r in f["frames"][120:]:
                r[6] = n
            issues = []
            king.frame_metrics(f, "host", issues)
            self.assertEqual(gates.po_status(issues), "YELLOW")

    def test_input_and_backlog_controls(self):
        for change in ({"movingFrames": 0}, {"shots": 1}):
            self.assertEqual(perf_run(lambda r, s, m: event(s, "po_perf").update(change))["status"], "INVALID")

        def recover(role, stream, run):
            event(stream, "po_perf")["frames"][160][-1] = 1
        self.assertEqual(perf_run(recover)["status"], "YELLOW")

    def test_missing_tracking_or_group_time(self):
        for stage in (7, 8):
            def mutate(role, stream, run):
                data = event(stream, "po_perf")
                data["marks"] = [m for m in data["marks"] if m[0] != stage]
            self.assertEqual(perf_run(mutate)["status"], "YELLOW")

    def test_split_draw_tombstone_and_wrong_identity(self):
        for stage, field, value in ((4, 1, 201), (4, 8, False), (6, 8, True), (7, 4, 63), (2, 3, 13)):
            def mutate(role, stream, run):
                if role == "client":
                    next(m for m in event(stream, "po_perf")["marks"] if m[0] == stage)[field] = value
            with self.subTest(stage=stage, field=field):
                self.assertEqual(perf_run(mutate)["status"], "RED")

    def test_prerequisites(self):
        for key, value in (("mode", "headless"), ("residualEtgCount", None), ("runnerError", "timeout")):
            self.assertEqual(perf_run(lambda role, stream, run: run.update({key: value}))["status"], "INVALID")
        self.assertEqual(perf_run(lambda role, stream, run: event(stream, "po_boss").update(ai=True))["status"], "INVALID")

    def test_regression_thresholds_and_coverage(self):
        source, battle = perf_run(), perf_run(mode="battle")
        for p99, slow, under, expected in ((16, 0, 0, "GREEN"), (19, 4, 0, "GREEN"),
                                           (19.2, 0, 1, "RED"), (16, 5, 1, "RED"),
                                           (21, 5, 2, "GREEN")):
            runs = [copy.deepcopy(source) for _ in range(6)] + [battle]
            for i, run in enumerate(runs):
                run.update(run=str(i), candidate="new" if i % 2 or i == 6 else "base",
                           start=f"2026-01-01T0{i}:00:00Z", finish=f"2026-01-01T0{i}:01:00Z")
                if i % 2 and i // 2 >= under:
                    run["roles"]["client"]["frameMs"].update(p99=p99, over50=slow)
            pairs = list(zip(runs[:6:2], runs[1:6:2]))
            self.assertEqual(king.compare(pairs, battle)["status"], expected)
        self.assertEqual(king.compare(pairs[:2], battle)["status"], "YELLOW")
        self.assertEqual(king.compare(pairs)["status"], "YELLOW")
        pairs[0][1]["groups"]["scripts"]["BulletKingSuck1"] -= 1
        self.assertEqual(king.compare(pairs, battle)["status"], "YELLOW")


class HighlightTests(unittest.TestCase):
    def score(self, change=None, reload_change=None, *, headless=False):
        files = duo(Path("one"), "exercise", change, headless=headless)
        files.update(duo(Path("two"), "reload", reload_change, headless=headless))
        with archive(files):
            return highlight.analyze(Path("one"), Path("two"))

    def test_two_process(self):
        result = self.score()
        self.assertEqual(result["status"], "GREEN", result["issues"])
        self.assertEqual(result["exercise"]["roles"]["host"]["warmP95Ms"], .2)
        self.assertEqual(highlight.color(3), [.55, .45 * .55, .7 * .55, 1.])

    def test_headless_logic_only(self):
        result = self.score(headless=True)
        self.assertEqual(result["status"], "GREEN", result["issues"])
        self.assertEqual(result["mode"], "headless")
        self.assertIn("Not a pixel test", result["scope"])
        self.assertNotIn("warmP95Ms", result["exercise"]["roles"]["host"])

        def mixed(role, stream, run):
            run["mode"] = "headless"
            event(stream, "po_start")["graphics"] = False
        self.assertEqual(self.score(reload_change=mixed)["status"], "INVALID")
        self.assertEqual(self.score(lambda r, s, m: event(s, "po_start").update(graphics=False))["status"], "INVALID")

    def test_headless_material_tint_not_native_base(self):
        def materials(role, stream, run):
            for row in stream:
                if row["type"] == "po_highlight":
                    p = row["payload"]
                    sample = outline_sample(p["stage"], role)
                    p.update(local=sample["local"], remote=sample["remote"], overrideColor=role == "client")
        result = self.score(materials, headless=True)
        self.assertEqual(result["status"], "GREEN", result["issues"])
        self.assertTrue(result["exercise"]["roles"]["client"]["materialReadback"])
        for stage, side in (("swap", "local"), ("both_on", "local"), ("warm", "local"),
                            ("costume", "local"), ("original", "local"), ("defaults", "remote")):
            def black(role, stream, run):
                materials(role, stream, run)
                if role == "client":
                    p = event(stream, "po_highlight", stage)
                    p[side]["rgba"] = p["native"]
            with self.subTest(stage=stage, side=side):
                self.assertEqual(self.score(black, headless=True)["status"], "RED")

    def test_headless_requires_logic_and_reload(self):
        for stage, change in (("both_off", dict(team=True)), ("swap", dict(self=True)),
                              ("flash_off", dict(self=True)), ("saved", dict(saved="11"))):
            with self.subTest(stage=stage):
                result = self.score(lambda r, s, m: event(s, "po_highlight", stage).update(change), headless=True)
                self.assertEqual(result["status"], "RED")
        result = self.score(lambda r, s, m: event(s, "po_flash").update(whenDisabled=False), headless=True)
        self.assertEqual(result["status"], "INVALID")
        result = self.score(reload_change=lambda r, s, m: event(s, "po_highlight").update(saved="11"), headless=True)
        self.assertEqual(result["status"], "RED")

    def test_headless_flash_is_not_a_persistent_client_color_override(self):
        def color_override(role, stream, run):
            for row in stream:
                if row["type"] == "po_highlight":
                    p = row["payload"]
                    p["overrideColor"] = role == "client" or p["stage"] == "flash_off"

        result = self.score(color_override, color_override, headless=True)
        self.assertEqual(result["status"], "GREEN", result["issues"])
        self.assertEqual(result["issues"], [])
        for stage in (*highlight.STAGES, "reload"):
            def wrong_flash(role, stream, run):
                if role == "client":
                    event(stream, "po_highlight", stage)["flash"] = stage != "flash_off"
            with self.subTest(stage=stage):
                change = {"reload_change" if stage == "reload" else "change": wrong_flash}
                result = self.score(headless=True, **change)
                self.assertIn(dict(status="RED", detail=f"client:{stage}: flash timing"), result["issues"])

    def test_headless_stuck_client_and_absent_flash_receipt(self):
        def stuck(role, stream, run):
            if role == "client":
                for stage in highlight.STAGES[:8]:
                    event(stream, "po_highlight", stage)["flash"] = True
                stream[:] = [row for row in stream if row["type"] != "po_flash"]
                for seq, row in enumerate(stream, 1):
                    row["seq"] = seq

        issues = self.score(stuck, headless=True)["issues"]
        self.assertIn(dict(status="YELLOW", detail="client: po_flash x0"), issues)
        self.assertEqual(sum(i["status"] == "RED" and "flash timing" in i["detail"] for i in issues), 8)

    def test_headless_costume_restore_visibility_and_rescue_are_mandatory(self):
        for stage, field, value, expected in (
                ("costume", "alternate", False, "INVALID"), ("original", "alternate", True, "RED"),
                ("restored", "self", True, "RED"), ("stealth", "stealth", False, "INVALID"),
                ("hidden", "remoteHidden", False, "RED"), ("revealed", "remoteStealth", True, "RED"),
                ("down", "hostDown", False, "RED"), ("revived", "revived", 0, "RED")):
            for side in gates.ROLES:
                def change(role, stream, run):
                    if role == side:
                        event(stream, "po_highlight", stage)[field] = value
                with self.subTest(stage=stage, role=side):
                    self.assertEqual(self.score(change, headless=True)["status"], expected)

    def test_toggle_flash_stealth_down_recovery(self):
        for stage, field, value in (("reverse", "team", True), ("swap", "self", True),
                                    ("flash_off", "self", True), ("stealth", "remoteStealth", False),
                                    ("revived", "hostDown", True), ("saved", "saved", "11")):
            def mutate(role, stream, run):
                if role == "host":
                    event(stream, "po_highlight", stage)[field] = value
            with self.subTest(stage=stage):
                self.assertEqual(self.score(mutate)["status"], "RED")

    def test_missing_or_bad_evidence(self):
        def change(role, stream, run):
            event(stream, "po_highlight", "down")["remote"].pop("rgba")
        self.assertEqual(self.score(change)["status"], "YELLOW")
        self.assertEqual(self.score(lambda r, s, m: event(s, "po_flash").update(whenDisabled=False))["status"], "INVALID")
        self.assertEqual(self.score(reload_change=lambda r, s, m: event(s, "po_highlight").update(saved="11"))["status"], "RED")

    def test_reload_cannot_substitute_unrelated_run(self):
        result = self.score(reload_change=lambda r, s, m: event(s, "po_start").update(previousRun="3" * 32))
        self.assertEqual(result["status"], "INVALID")

    def test_nonzero_warm_budget(self):
        for n, status in ((0, "YELLOW"), (100, "RED")):
            self.assertEqual(self.score(lambda r, s, m: event(s, "po_highlight", "warm")
                                        .update(warmMs=[.201] * n))["status"], status)

    def test_native_restoration_and_hidden_edge(self):
        for stage, side, change in (("restored", "local", dict(rgba=highlight.color(0))),
                                    ("hidden", "remote", dict(edgeVisible=True)),
                                    ("revealed", "remote", dict(linked=False)),
                                    ("both_off", "remote", dict(edgeVisible=True))):
            self.assertEqual(self.score(lambda r, s, m: event(s, "po_highlight", stage)[side]
                                        .update(change))["status"], "RED")


class StutterTests(unittest.TestCase):
    def test_both_formats_and_peak_frame(self):
        lines = ["PROFILE window=1 frames=30 plugin=3", "PROFILE window=1 frames=30 plugin=3"]
        lines.extend(f"PROFILE   combat-part={k} n=2 total=7.000ms max=6.000ms peakFrame=19"
                     for k in stutter.COMBAT_PARTS)
        lines += ["PROFILE window=1 frames=30 plugin=3",
                  stutter.COMBAT_HEADER + "".join(f" {k},4,8.000,5.000,22" for k in stutter.COMBAT_PARTS)]
        data = stutter.parse_log(["12:34:56.000 " + line for line in lines])
        data["floors"] = [dict(ready_line=-2, end_line=100)]
        data["frames"] = [dict(line=i, t=i, frames=n, window=9999, over100Total=0, source_bytes=n)
                          for i, n in ((-1, 1), (0, 121), (80, 500))]
        parts = stutter.summarize(data)["profile_coverage"]["nested_combat_parts"]
        self.assertEqual(len(parts), 9)
        for part in parts.values():
            self.assertEqual((part["calls"], part["max"], part["peakFrame"], part["total_ms"]), (6, 6, 19, 15))

    def test_missing_or_invalid_part(self):
        d = stutter.parse_log(["12:01:00.010 " + s for s in ("PROFILE window=1 frames=5",
                              "PROFILE   combat-part=projectiles n=2 total=1.0ms",
                              stutter.COMBAT_HEADER + " core,0,0,0,0 unknown,2,2,2,1", "TICKS window=1 frames=4")])
        self.assertNotIn("combat_parts", d["profiles"][0])
        self.assertEqual(d["ticks"][0]["worst_tick"], "UNCOVERED")
        self.assertIsNone(stutter.summarize(d)["profile_coverage"]["nested_combat_parts"]["core"]["max"])


def combat_archive(count, mode):
    files = {}
    root = Path("pair")

    def put(path, obj):
        files[str(root / path)] = json.dumps(obj)

    put("result.json", dict(status="RECORDED", frameTimingPair=True, productAcceptance=False, roles=["A", "B"],
                            pairFrames=3120, pairScenario=mode, pairFrameRate=60, recoveryTraceRequested=False,
                            captureEnv={"ETGM_PHASE_TRACE": "0"}))
    put("process-finalization.json", {"failures": []})
    for role in ("A", "B"):
        state = dict.fromkeys(pair.COMBAT_STATE_FIELDS, 1)
        state.update(isClient=role == "B", sessionStarted=True, loading=False, foyer=False,
                     vSyncCount=0, targetFrameRate=60, observedUtc="now")
        put(f"{role}/frame-timing-pair.json", dict(status="RECORDED", role=role, scenario=mode, frames=3120,
                                                  productAcceptance=False, firstFrame=1, lastFrame=3120))
        for boundary, frame in (("start", 0), ("end", 3121)):
            put(f"{role}/frame-timing-pair-{boundary}.json", dict(state, frame=frame))
        files[str(root / role / "frame-times.tsv")] = "\t".join(pair.FRAME_COLUMNS) + "\n" + "".join(
            f"{i}\t16\t{i}\tFalse\t0\tx\t0\t0\t0\t100\t200\n" for i in range(1, 3121))
        ai = int(role == "A")
        columns = pair.BOSS_COLUMNS if mode == "Boss" else pair.COMBAT_COLUMNS
        extra = f"\t1\t{ai}" if mode == "Boss" else ""
        files[str(root / role / "pair-combat-load.tsv")] = "\t".join(columns) + "\n" + "".join(
            f"{i}\t{role == 'B'}\tTrue\tFalse\tTrue\tFalse\tFalse\tFalse\t3\t1\t{ai}\t"
            f"{count if role == 'B' and i > 120 else 1}{extra}\n" for i in range(1, 3121))
    return files


class PairTests(unittest.TestCase):
    def test_zero_after_warmup(self):
        for mode in ("Combat", "Boss"):
            for count in (0, 1):
                with archive(combat_archive(count, mode)), patch.object(Path, "glob", return_value=[]):
                    r = pair.analyze(Path("pair"))
                    self.assertEqual(r["status"] == "OBSERVED", bool(count))
                    self.assertEqual(r["roles"]["B"]["combatLoad"]["projectileStateNonzeroFrames"], 3000 * count)

    def test_slots_and_endpoint(self):
        def heap(names, frames=2):
            text = f"x TICKS window=10s role=host firstFrame=9 frame=11 frames=2 heap=net-used nestedCalls=1 heapFrames={frames} heapProbeMs=1 heapReads=2 negCalls=0 netWorst=pre:PumpReceive\n"
            for name in names + ["nested:CheckpointLayoutHash scope=nested parent=sess:TickSession"]:
                text += f"x TICKS   {name} n=1 netPosKB/f=0 netPosKB/call=0 netKB/f=0 negCalls=0\n"
            with patch.object(Path, "glob", return_value=[Path("log")]), archive({"log": text}):
                return pair.tick_heap_windows(Path("pair"), [{"frame": 9}, {"frame": 10}], "A")
        names = sorted(pair.TOP_SLOTS)
        self.assertEqual(len(names), 43)
        self.assertEqual(heap(names)["windows"][0]["lastFrame"], 10)
        for fake, count in ((names[:-1], 2), (names[1:] + ["wrong"], 2), (names, 3)):
            with self.assertRaisesRegex(ValueError, "UNCOVERED"):
                heap(fake, count)


def gun_rows(actor="host", births=2, hits=2, provenance=True):
    rows = {}
    for role in gates.ROLES:
        local = role == actor
        base = dict(caseId="gun_10_" + actor, pickupObjectId=10, actor=actor,
                    actorSlot=int(actor == "client"), clientSlot=1, index=0, total=1, run="test", roomKey="key")
        rows[role] = stream = []

        def add(kind, **p):
            seq = len(stream) + 1
            body = dict(base, **p) if kind != "client_sync_capability" else p
            stream.append(dict(type=kind, seq=seq, frame=seq, tMonoMs=seq * 100, floor=1, room="room", payload=body))

        def sample(phase, epoch=1, alive=0):
            add("shot_census", epoch=epoch, phase=phase, alive=alive, drawable=alive,
                shadow=0, shot77=alive, mesh79=0, muzzle=0, hidden=0)

        add("client_sync_capability", shadow=True, mesh79=True, shot77=True)
        add("case_begin")
        for _ in range(3):
            sample("base", 0)
        add("gun_armed", baseline=True)
        sample("fire", 0, hits)
        if local:
            if provenance:
                for i in range(min(births, hits)):
                    add("shot_native", instance=101+i, borrowGen=1, gun=10, sprite=True)
                    add("shot_source_wire", instance=101+i, borrowGen=1, wire=1+i)
            add("gun_stop", fired=True, births=births)
            for _ in range(3):
                sample("settle")
            add("owner_quiet", zeros=3, epoch=1, births=births, valid=True)
            sample("owner_wait")
        else:
            for i in range(hits):
                add("client_sync_witness", route="shot77", version=2, remoteSlot=base["actorSlot"],
                    entityId=i + 1, visualId=-i - 1)
            add("tail_begin", epoch=1)
            for _ in range(20):
                sample("tail")
            sample("final")
            add("tail_end", epoch=1, alive=0, muzzle=0, zeros=20, valid=True, realMs=2100, simMs=900)
            sample("late")
        add("gun_decision", epoch=1, outcome="clear")
        add("case_end", status="ok", cleaned=True, fired=local, effectivePickupObjectId=10)
    return rows


class ConservationTests(unittest.TestCase):
    def test_coverage_does_not_fill_missing_legs(self):
        rows = gun_rows()
        self.assertIsNone(gun_coverage.direction(rows, 10, "client"))
        self.assertIsNone(gun_coverage.direction(rows, 11, "host"))
        self.assertEqual(gun_coverage.direction(rows, 10, "host")["ended"], 1)
        rows["client"].pop()
        self.assertEqual(gun_coverage.direction(rows, 10, "host")["ended"], 0)
        rows["host"].pop()
        partial = gun_coverage.direction(rows, 10, "host")
        self.assertTrue(partial["fireAtStop"])
        self.assertEqual(partial["fired"], 0)

    def test_coverage_separates_wire_visual_and_witness(self):
        rows = gun_rows("client", births=2, hits=1, provenance=False)
        for wire in (1, 2):
            tag = "gun_10_client"
            rows["client"].extend([
                dict(type="shot_native", payload=dict(caseId=tag, instance=-wire, sprite=wire == 1)),
                dict(type="shot_capture", payload=dict(caseId=tag, wire=wire, instance=-wire, template=10 if wire == 1 else -1)),
                dict(type="shot_sent", payload=dict(caseId=tag, wire=wire))])
            rows["host"].append(dict(type="shot_visual", frame=wire, payload=dict(caseId=tag, wire=wire,
                visual=100, shell=wire == 2, drawing=True, alpha=255, seenByCamera=False, layer=22, shader="test")))
        evidence = gun_coverage.direction(rows, 10, "client")
        self.assertEqual((evidence["witnesses"], evidence["linked77"], evidence["camera77"]), (1, 2, 0))
        self.assertEqual((evidence["noSprite"], evidence["shell77"], evidence["templates"]), (1, 1, "-1|10"))
        self.assertEqual((evidence["reusedVisuals"], evidence["overlappingSpans"]), (1, 0))
        rows["host"][-1]["frame"] = 1
        rows["client"][-1]["payload"]["wire"] = 3
        evidence = gun_coverage.direction(rows, 10, "client")
        self.assertEqual((evidence["linked77"], evidence["overlappingSpans"]), (1, 1))
        self.assertEqual((evidence["unobserved77"], evidence["unpaired77"]), ("3", "2"))

    def leased(self, actor="host", births=21, gun=177):
        rows = {r: reg5.numbered(r, [("client_sync_capability", reg5.READY), *reg5.gun_leg(r, gun, actor)])
                for r in gates.ROLES}
        # A positive lease fixture includes actual pool evidence from the emitting gun.
        event(rows[actor], "gun_armed").update(muzzleSpawnable=True,muzzlePoolType="Single",muzzleEffectCount=1)
        for kind in ("gun_stop", "owner_quiet"):
            event(rows[actor], kind)["births"] = births
        return rows

    def test_lease_not_one_witness_per_birth(self):
        for actor, births in (("host", 21), ("client", 24)):
            result = gates.grade_projectile_tail(self.leased(actor, births), 177, actor, regression=True)
            self.assertEqual(result["status"], "GREEN", result["issues"])
            count = result["witness"]["conservation"]
            self.assertEqual((count["mode"], count["ownerBirths"], count["remoteEntities"]),
                             ("muzzle_lease", births, 1))

    def test_lease_requires_positive_continuous_fire(self):
        for field, value in (("muzzle", 0), ("continuous", False)):
            rows = self.leased()
            next(r["payload"] for r in rows["client"] if r["payload"].get("phase") == "fire")[field] = value
            result = gates.grade_projectile_tail(rows, 177, "host", regression=True)
            self.assertEqual(result["status"], "YELLOW")
            self.assertIn("CONTINUOUS_MUZZLE_UNSEEN", str(result["issues"]))

    def test_lease_cannot_be_inferred_from_census(self):
        rows = self.leased()
        rows["client"] = [r for r in rows["client"] if r["type"] != "client_sync_witness"]
        result = gates.grade_projectile_tail(rows, 177, "host", regression=True)
        self.assertNotEqual(result["status"], "GREEN")
        self.assertIn("CONTINUOUS_MUZZLE_UNSEEN", str(result["issues"]))

    def test_lease_does_not_mask_discrete_loss(self):
        for route in ("shot77", "shadow_projectile", None):
            rows = self.leased(gun=345, births=7)
            stream = [(r["type"], r["payload"]) for r in rows["client"]]
            i = next(i for i, (kind, _) in enumerate(stream) if kind == "client_sync_witness")
            if route:
                stream.insert(i, ("client_sync_witness", dict(stream[i][1], route=route, entityId=1, visualId=-9)))
            else:
                next(p for _, p in stream if p.get("phase") == "fire")["drawable"] = 1
            rows["client"] = reg5.numbered("client", stream)
            result = gates.grade_projectile_tail(rows, 345, "host", regression=True)
            self.assertEqual(result["status"], "RED")
            self.assertIn("SHOT_COUNT_MISMATCH", str(result["issues"]))

    def test_both_directions(self):
        for role in gates.ROLES:
            result = gates.grade_projectile_tail(gun_rows(role), 10, role)
            self.assertEqual(result["status"], "GREEN", result["issues"])

    def test_one_is_not_three(self):
        for births, hits, status in ((3, 1, "RED"), (1, 2, "RED"), (0, 1, "YELLOW"), (2, 0, "YELLOW")):
            result = gates.grade_projectile_tail(gun_rows("host", births, hits), 10, "host")
            self.assertEqual(result["status"], status)

    def test_missing_is_not_zero(self):
        for field in ("shot77", "shadow", "mesh79", "hidden"):
            rows = gun_rows()
            next(r["payload"] for r in rows["client"] if r["payload"].get("phase") == "final").pop(field)
            self.assertEqual(gates.grade_projectile_tail(rows, 10, "host")["status"], "YELLOW")
        rows = gun_rows()
        rows["client"] = [r for r in rows["client"] if r["payload"].get("phase") != "late"]
        self.assertEqual(gates.grade_projectile_tail(rows, 10, "host")["status"], "YELLOW")

    def test_inconsistent_census_or_unverified_owner(self):
        rows = gun_rows()
        event(rows["host"], "owner_quiet")["valid"] = False
        self.assertEqual(gates.grade_projectile_tail(rows, 10, "host")["status"], "YELLOW")
        rows = gun_rows()
        next(r["payload"] for r in rows["client"] if r["payload"].get("phase") == "fire")["shadow"] = 1
        self.assertEqual(gates.grade_projectile_tail(rows, 10, "host")["status"], "RED")

    def test_duplicate_or_late(self):
        for duplicate in (True, False):
            rows = gun_rows()
            hits = [r["payload"] for r in rows["client"] if r["type"] == "client_sync_witness"]
            if duplicate:
                hits[1]["entityId"] = hits[0]["entityId"]
            else:
                next(r["payload"] for r in rows["client"] if r["payload"].get("phase") == "late")["shadow"] = 1
            self.assertEqual(gates.grade_projectile_tail(rows, 10, "host")["status"], "RED")


if __name__ == "__main__":
    unittest.main()
