#!/usr/bin/env python3
"""Grade boss_arena_sweep without treating a clean process exit as a boss test.

The driver witnesses the native route; the probe witnesses enemyStates and the
actual actor. Join by logical generation, epoch, resource and wire (including
zero), never by nearby timestamps. Instance IDs are local to each process.
Driver's outer floor is logical, probe's floor is physical. Only local sample
cadence is timed; headless renderer evidence is not a pixel test.
"""
import argparse
import json
import math
from pathlib import Path
import re
import stat
import sys

SCENARIO = "boss_arena_sweep"
ROLES = ("host", "client")
EXIT = {"GREEN": 0, "RED": 1, "YELLOW": 2}
SCENES = {"large_arena": "tt_castle", "catacombs": "tt_catacombs", "forge": "tt_forge",
          "bullethell": "tt_bullethell", "past_pilot": "fs_pilot"}
# catalog.json / bosses.myGuid, not the encounter GUID or the prefab asset GUID.
PLAN = {
    "large_arena": {"41ee1c8538e8474a82a74c4aff99c712": "Helicopter",
                    "4d164ba3f62648809a4a82c90fc22cae": "MetalGearRat"},
    "catacombs": {"f3b04a067a65492f8b279130323b41f0": "DemonWall",
                  "3f11bbbc439c4086a180eb0fb9990cb4": "BossStatuesDummy"},
    "forge": {"465da2bb086a4a88a803f79fe3a27677": "DraGun",
              "05b8afe0b6cc4fffa9dc6036fa24c8ec": "AdvancedDraGun"},
    "bullethell": {"cd88c3ce60c442e9aa5b3904d31652bc": "Lich",
                   "68a238ed6a82467ea85474c595c49c6e": "Megalich",
                   "7c5d5f09911e49b78ae644d2b50ff3bf": "Infinilich"},
    "past_pilot": {"b98b10fca77d469e80fb45f3c5badec5": "BossFinalRogue"},
}
STATUES = tuple("etgm-statue:" + k for k in ("AK47", "Shotgun", "Uzi", "DesertEagle"))
GOLD = "etgm-dragun-advanced"
SYNC = ("scene", "generation", "epoch", "seed", "layoutHash", "binding")


def resources(guid, name):
    if name == "BossStatuesDummy":
        return STATUES
    return (GOLD,) if name == "AdvancedDraGun" else (guid,)


def selection(mode, text, aggregate=False):
    all_ids = list(PLAN[mode])
    if not text:
        # The launcher aggregates both independent Catacombs runs; one
        # unfiltered Driver run pins DemonWall, not two different rooms.
        return all_ids[:1] if mode == "catacombs" and not aggregate else all_ids
    ids = [g.strip().lower() for g in text.split(",")]
    if len(set(ids)) != len(ids) or not set(ids) <= set(all_ids):
        raise ValueError("invalid or duplicate GUIDs for " + mode)
    if mode in ("forge", "bullethell"):
        return all_ids[:1 + max(all_ids.index(g) for g in ids)]
    if mode == "catacombs" and len(ids) != 1 and not aggregate:
        raise ValueError("Catacombs requires one native boss room per run")
    return [g for g in all_ids if g in ids] if aggregate else ids


def number(n):
    return type(n) in (int, float) and 0 <= n <= 2**63 - 1 and math.isfinite(n)


def integer(n, low=0, high=2**32 - 1):
    return type(n) is int and low <= n <= high


class Checks:
    def __init__(self):
        self.red, self.yellow = [], []

    def need(self, condition, reason, mismatch=False):
        if not condition:
            problems = self.red if mismatch else self.yellow
            if reason not in problems:
                problems.append(reason)

    def equal(self, a, b, reason):
        if a is None or b is None or a == "" or b == "":
            self.need(False, reason + " (missing)")
        else:
            self.need(type(a) is type(b) and a == b, reason, True)

    def one(self, rows, label):
        self.need(len(rows) == 1, f"{label}: expected 1, got {len(rows)}", len(rows) > 1)
        return rows[0] if rows else {}

    def verdict(self):
        return "RED" if self.red else "YELLOW" if self.yellow else "GREEN"


def local(path):
    # Inspect parents before touching a descendant; never resolve through a link.
    absolute = path.absolute()
    for node in reversed([absolute, *absolute.parents]):
        try:
            info = node.lstat()
        except FileNotFoundError:
            break
        if stat.S_ISLNK(info.st_mode) or (getattr(info, "st_file_attributes", 0)
                                         & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0)):
            raise ValueError("refusing linked evidence: " + str(node))
    return path


def archive(path):
    runs = Path(__file__).absolute().parents[1] / "runs"
    root = path.absolute()
    if (".." in path.parts or root.parent != runs
            or not re.fullmatch(r"[a-zA-Z0-9_-](?:[a-zA-Z0-9_.-]*[a-zA-Z0-9_-])?", root.name)
            or not local(root).is_dir()):
        raise ValueError("expected a direct directory under etg-test-lab/runs: " + str(path))
    return root


def decode(line):
    def unique(items):
        obj = dict(items)
        if len(obj) != len(items):
            raise ValueError("duplicate JSON key")
        return obj
    def finite(text):
        value = float(text)
        if not math.isfinite(value):
            raise ValueError("non-finite JSON value")
        return value
    row = json.loads(line, object_pairs_hook=unique, parse_constant=finite, parse_float=finite)
    if not isinstance(row, dict):
        raise ValueError("expected a JSON object")
    return row


def manifest(path, checks):
    try:
        return decode(local(path / "run.json").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError):
        checks.need(False, "missing or unreadable run.json")
        return {}


def events(path, checks):
    streams = {role: [] for role in ROLES}
    # The duo runner combines probe and driver rows. Also accept split role
    # directories, flat role-prefixed files and shared files with explicit role.
    for suffix in ("events.ndjson", "driver_events.ndjson"):
        files = [(None, path / suffix)]
        for role in ROLES:
            files.extend([(role, path / (role + "." + suffix)), (role, local(path / role) / suffix)])
        for owner, source in files:
            if not local(source).is_file():
                continue
            try:
                with source.open(encoding="utf-8-sig") as lines:
                    for line_no, line in enumerate(lines, 1):
                        if not line.strip():
                            continue
                        try:
                            row = decode(line)
                            payload = row.get("payload", {})
                            if not isinstance(payload, dict):
                                raise ValueError("bad payload")
                        except ValueError:
                            checks.need(False, f"{source.name}:{line_no}: unreadable event")
                            continue
                        who = row.get("role", payload.get("role", owner))
                        kind = row.get("type", row.get("event"))
                        if who not in ROLES or not isinstance(kind, str):
                            checks.need(False, f"{source.name}:{line_no}: missing role/type")
                            continue
                        if owner:
                            checks.equal(who, owner, "role/file mismatch")
                        if "role" in payload:
                            checks.equal(payload["role"], who, "payload role mismatch")
                        if kind.startswith("boss_arena_probe_"):
                            for key in ("room", "floor"):
                                if key in payload and key in row and payload[key] != row[key]:
                                    checks.need(False, "conflicting probe " + key, True)
                        event = {**row, **payload, "type": kind.removeprefix("boss_arena_")}
                        streams[who].append(event)
            except (OSError, UnicodeError):
                checks.need(False, "cannot read " + source.name)
    for role, stream in streams.items():
        checks.need(stream, role + ": no events")
        if all(number(e.get("tMonoMs")) for e in stream):
            stream.sort(key=lambda e: e["tMonoMs"])
        for index, event in enumerate(stream):
            event["_order"] = index
    return streams


def rows(stream, kind):
    return [e for e in stream if e["type"] == kind]


def health(run, checks):
    roles = run.get("roles") if isinstance(run.get("roles"), dict) else {}
    result = {}
    for key, inner in (("hostExit", "host"), ("clientExit", "client"), ("residual", None)):
        nested = roles.get(inner)
        actual = run.get("residualEtgCount") if not inner else (
            nested.get("exitCode") if isinstance(nested, dict) else None)
        values = ([actual] if actual is not None else []) + ([run[key]] if key in run else [])
        result[key] = values[0] if values else None
        checks.need(values, "missing " + key)
        for value in values:
            checks.need(type(value) is int and value == 0, key + "=" + str(value), type(value) is int)
    checks.need(not run.get("runnerError"), "runnerError", True)
    return result


def probe_identity(e):
    return (f"resource={e.get('resource')!r} wire={e.get('wireId')!r} "
            f"object={e.get('objectId')!r} gen={e.get('generation')!r} "
            f"epoch={e.get('epoch')!r} seq={e.get('seq')!r} room={e.get('room')!r}")


def driver_abort(case):
    # Driver.ArenaResult(..., null, "incomplete", ...) writes placeholders
    # even when the probe saw a short-lived binding. Negative wire is not 0.
    return (case.get("status") == "incomplete" and case.get("wireId") == -1
            and integer(case.get("samples"), 0, 0)
            and all(case.get(k) is False for k in ("spawned", "bound", "spriteVisible", "retired")))


def inspect_stream(role, stream, mode, checks):
    start = checks.one(rows(stream, "start"), role + ": boss_arena_start")
    checks.one(rows(stream, "probe_ready"), role + ": boss_arena_probe_ready")
    end = checks.one(rows(stream, "end"), role + ": boss_arena_end")
    if start and end:
        checks.need(start["_order"] < end["_order"], role + ": end before arena start", True)
    for e in stream:
        k, status = e["type"], str(e.get("status", "")).lower()
        if k == "driver_milestone":
            k = e.get("stage")
        if k in ("driver_error", "scenario_failed", "crash", "fatal", "failed"):
            checks.need(False, f"{role}: {k}", True)
        if k in ("bepinex_error", "unity_error"):
            crash = e.get("level") in ("Exception", "Assert", "Fatal") or re.search(
                r"exception|crash|fatal|driver_error", str(e.get("message", "")), re.I)
            if crash:
                checks.need(False, f"{role}: {k} exception/crash", True)
        if k == "probe_hook_warn":
            checks.need(False, role + ": probe warning " + str(e.get("hook")))
        if k == "probe_invalidated":
            checks.need(False, role + ": observation ended without retirement", e.get("reason") == "rebound")
        if k in ("start", "floor_sync", "case", "end", "probe_ready"):
            checks.equal(e.get("mode"), mode, f"{role}: {k} mode")
        if k in ("case", "end"):
            detail = e.get("detail")
            label = f"{role}: {k} status={status or 'missing'}"
            if isinstance(detail, str) and detail:
                label += ": " + detail[:240]
            checks.need(status in ("ok", "pass", "passed", "green", "success"), label,
                        status in ("failed", "fail", "error", "red", "crash", "mismatch"))
        if k in ("case", "end", "probe_retire", "residual"):
            for key in ("residual", "residualCount", "residualEtgCount"):
                if key in e:
                    label = f"{role}: {key}={e[key]!r}"
                    if k == "probe_retire":
                        label += " at arena end: " + probe_identity(e)
                    checks.need(e[key] in (0, False, []), label, e[key] is not None)
        if start and k in ("case", "floor_sync"):
            checks.need(start["_order"] < e["_order"], role + ": evidence before arena start", True)
        if end and (k in ("case", "floor_sync") or str(k).startswith("probe_") and k != "probe_hook_warn"):
            checks.need(e["_order"] < end["_order"], role + ": evidence after arena end", True)


def sync_floors(streams, mode, checks):
    stages = [("f1", "tt_castle")]
    if mode != "large_arena":
        stages.append(("destination", SCENES[mode]))
    floors = {}
    for role, stream in streams.items():
        sync = rows(stream, "floor_sync")
        probes = [e for e in rows(stream, "probe_floor") if e.get("ready") is True]
        levels = []
        checks.need(len(sync) <= len(stages), role + ": unexpected floor transition", True)
        for stage, target in stages:
            tag = f"{role}/{stage}: "
            d = checks.one([e for e in sync if e.get("stage") == stage], tag + "floor_sync")
            if not d:
                levels.append({})
                continue
            checks.equal(d.get("scene"), target, tag + "scene")
            for key in SYNC[1:]:
                checks.need(integer(d.get(key), 0 if key == "seed" else 1), tag + "invalid " + key)
            gen = d.get("generation")
            if stage == "f1":
                checks.equal(gen, 1, tag + "generation")
            elif levels[0]:
                checks.need(d["_order"] > levels[0]["_order"] and integer(gen, 2), tag + "no floor advance", integer(gen))
                for key in ("epoch", "binding"):
                    checks.equal(d.get(key), levels[0].get(key), tag + "changed " + key)
            # Probe rows describe each room change; match the actual synchronized
            # room, not a later boss room reached by the native gather.
            candidates = [p for p in probes if p.get("generation") == gen]
            for observed in candidates:
                for key in SYNC:
                    checks.equal(observed.get(key), d.get(key), tag + "probe " + key)
            matched = [p for p in candidates if p.get("room") == d.get("room")]
            p = (matched or candidates or [{}])[-1]
            if p:
                checks.equal(p.get("room"), d.get("room"), tag + "probe room")
                checks.equal(p.get("nativeScene"), target, tag + "loaded scene")
                checks.equal(p.get("descriptorEpoch"), d.get("epoch"), tag + "descriptor epoch")
                checks.equal(p.get("descriptorGeneration"), gen, tag + "descriptor generation")
                checks.equal(p.get("loadedFloor" if role == "host" else "lastFollowedFloor"), gen, tag + "follow")
                if role == "host" and stage == "f1":
                    members, acks = p.get("lobbyLoadMembers"), p.get("lobbyLoadAcks")
                    checks.need(integer(members, 1) and integer(acks) and acks & members == members, tag + "lobby begin ACKs")
                d["physicalFloor"] = p.get("floor")
            else:
                checks.need(False, tag + "no ready probe floor")
            levels.append(d)
        floors[role] = levels
    for index, (stage, _) in enumerate(stages):
        left, right = (floors[r][index] for r in ROLES)
        for key in SYNC + ("room", "physicalFloor"):
            checks.equal(left.get(key), right.get(key), stage + ": paired " + key)
    return {r: floors[r][-1] for r in ROLES}


def identity(stream, target, role, resource, guid, name, checks):
    tag = f"{role}/{resource}: "
    def witness(kind):
        return [e for e in rows(stream, "probe_" + kind) if e.get("resource") == resource]

    binds = witness("bind")
    wire = binds[0].get("wireId") if binds else None
    obj = binds[0].get("objectId") if binds else None
    group = [e for e in rows(stream, "case") if e.get("guid") == guid]
    cases = [e for e in group if name != "BossStatuesDummy" or e.get("wireId") == wire]
    if name == "BossStatuesDummy" and not cases and len(group) == 1 and driver_abort(group[0]):
        cases = group  # Driver emits one group-level abort, not four child rows.
    case = checks.one(cases, tag + "driver case")
    abort = driver_abort(case)
    if abort:
        detail = str(case.get("detail") or "reason not reported")[:240]
        where = "after a probe bind; Driver lifecycle unverified" if binds else "without a verified spawn/bind"
        checks.need(False, tag + f"fixture aborted {where}: {detail}")
    bind = checks.one(binds, tag + "binding") if binds or not abort else {}
    if case:
        if not bind and case.get("bound") is True:
            wire = case.get("wireId")
        if case.get("bound") is True:
            checks.equal(case.get("wireId"), wire, tag + "driver/probe wire")
        if not abort:
            for key in ("spawned", "bound", "spriteVisible"):
                checks.need(case.get(key) is True, tag + "driver " + key)
            checks.need(integer(case.get("samples"), 5), tag + "driver samples < 5")
            checks.need(case.get("retired") is True, tag + "driver did not witness terminal")
        if "resource" in case:
            checks.equal(case["resource"], resource, tag + "driver resource")
        if target:
            checks.need(case["_order"] > target["_order"], tag + "case before floor sync", True)
    result = {"resource": resource, "wireId": wire, "objectId": obj, "samples": 0,
              "driverSamples": case.get("samples"), "spriteVisible": case.get("spriteVisible"),
              "caseId": case.get("caseId"), "room": case.get("room"), "retired": False,
              "driverSpawned": case.get("spawned"), "driverBound": case.get("bound"),
              "driverWireId": case.get("wireId"), "driverDetail": case.get("detail"),
              "terminal": None}
    if not bind:
        return result
    checks.need(integer(wire, 0, 65535), tag + "invalid wire", type(wire) is int)
    checks.need(type(obj) is int and obj != 0, tag + "missing instance")
    for key, value in (("bound", True), ("replica", role == "client"), ("quarantined", False),
                       ("guidMatched", True), ("isAdvanced", resource == GOLD)):
        checks.equal(bind.get(key), value, tag + key)
    if resource == guid:
        checks.equal(bind.get("actorGuid"), guid, tag + "actor GUID")
    for key in ("generation", "epoch"):
        checks.equal(bind.get(key), target.get(key), tag + key)
    terminal = checks.one(witness("retire"), tag + "retirement")
    samples = witness("sample")
    for e in samples + witness("phase") + ([terminal] if terminal else []):
        for key in ("wireId", "objectId", "generation", "epoch"):
            checks.equal(e.get(key), bind.get(key), tag + "changed " + key)
        checks.need(e["_order"] > bind["_order"], tag + "observation before bind", True)
        if terminal and e is not terminal:
            checks.need(e["_order"] < terminal["_order"], tag + "post-retirement observation", True)
    # Intro/pose admission may initially hide the actor. Require five actual
    # active, finite, visible readings, not five copied flags or driver counts.
    previous, ordinal = bind.get("tMonoMs"), 0
    rooms = set()
    for sample in samples:
        if sample.get("finitePos") is False:
            checks.need(False, tag + "nonfinite position", True)
        t, n = sample.get("tMonoMs"), sample.get("ordinal")
        if not (integer(n, ordinal + 1) and number(t) and number(previous) and t - previous >= 100):
            checks.need(False, tag + "missing/duplicate or underspaced 100 ms sample")
            continue
        ordinal, previous = n, t
        if not all(sample.get(k) is True for k in ("active", "finitePos", "spriteVisible")):
            continue
        if "floor" in sample and "physicalFloor" in target:
            checks.equal(sample["floor"], target["physicalFloor"], tag + "sample physical floor")
        room = sample.get("room")
        if not isinstance(room, str) or not room:
            checks.need(False, tag + "no sample room")
            continue
        rooms.add(room)
        result["samples"] += 1
    checks.need(result["samples"] >= 5, tag + "fewer than 5 visible probe samples")
    checks.need(len(rooms) <= 1, tag + "sample room changed", True)
    result["sampleRoom"] = next(iter(rooms), None)
    # Driver reports earlier Lich bodies only after entering the next room.
    if name not in ("Lich", "Megalich") and case.get("bound") is True and rooms:
        checks.equal(result["sampleRoom"], case.get("room"), tag + "driver/probe room")
    if name in ("Megalich", "Infinilich"):
        checks.equal(result["sampleRoom"], "LichRoom02" if name == "Megalich" else "LichRoom03", tag + "phase room")
    if terminal:
        # A native final fight may only have been observed, not finished.
        # A positive Probe residual is charged in inspect_stream; placeholders
        # in the Driver cannot erase it or imply a silent-retire attempt.
        result["terminal"] = {k: terminal.get(k) for k in (
            "seq", "room", "generation", "epoch", "wireRetired", "objectDestroyed",
            "objectInactive", "unregistered", "residual", "silent", "retired")}
        # Historical probes called an inactive root retired. No explicit
        # phase-end receipt exists in this schema; a later bind is not one.
        strict = name in ("Helicopter", "MetalGearRat")
        confirmed = terminal.get("retired") is True or case.get("retired") is True
        removed = terminal.get("wireRetired") is True
        gone = terminal.get("objectDestroyed") is True and terminal.get("objectInactive") is not True
        result["retired"] = (terminal.get("retired") is True and removed and gone
                             and terminal.get("unregistered") is True)
        checks.need(result["retired"], tag + "no verified retirement", confirmed)
        for key in ("wireRetired", "unregistered"):
            checks.need(terminal.get(key) is True, tag + key, confirmed and terminal.get(key) is False)
        if not gone:
            live = terminal.get("objectDestroyed") is False or terminal.get("objectInactive") is True
            checks.need(False, tag + "object destruction not verified at retirement: " + probe_identity(terminal),
                        live and (confirmed or removed or strict))
        requires_silent = strict or name == "DraGun" and any(
            e.get("resource") == GOLD for e in rows(stream, "probe_bind"))
        if requires_silent:
            if confirmed or removed:
                checks.equal(terminal.get("silent"), True, tag + "silent retirement")
            else:
                checks.need(False, tag + "silent retirement not reached")
    return result


def validate_roster(stream, role, plan, mode, checks):
    wanted = [res for guid, name in plan.items() for res in resources(guid, name)]
    cases, binds = rows(stream, "case"), rows(stream, "probe_bind")
    for c in cases:
        if c.get("guid"):
            checks.need(isinstance(c["guid"], str) and c["guid"] in plan, role + ": unexpected driver case", True)
    for e in binds + rows(stream, "probe_sample") + rows(stream, "probe_retire"):
        res = e.get("resource")
        checks.need(res in wanted, role + ": unexpected or missing resource " + str(res), bool(res))
    for field in ("wireId", "objectId"):
        values = [e[field] for e in binds if type(e.get(field)) is int]
        checks.need(len(set(values)) == len(values), role + ": reused " + field, True)
    for guid, name in plan.items():
        actual = [c for c in cases if c.get("guid") == guid]
        count = len(resources(guid, name))
        is_group_abort = count > 1 and len(actual) == 1 and driver_abort(actual[0])
        checks.need(len(actual) == count or is_group_abort,
                    f"{role}: {name} expected {count} case(s)", len(actual) > count)
        wires = [c["wireId"] for c in actual if c.get("bound") is True and integer(c.get("wireId"))]
        checks.need(len(wires) == len(set(wires)), role + ": repeated driver wire", True)
    if mode in ("forge", "bullethell"):
        phases = rows(stream, "probe_phase")
        checks.need(len(phases) == len(wanted), role + ": missing or repeated phase", len(phases) > len(wanted))
        expected = [res for res in wanted if any(p.get("resource") == res for p in phases)]
        observed = [p.get("resource") for p in phases]
        checks.need(observed == expected, role + ": phase order/resource mismatch", True)
        for p in phases:
            if p.get("resource") in wanted:
                i = wanted.index(p["resource"])
                if i:
                    checks.equal(p.get("fromResource"), wanted[i - 1], role + ": phase predecessor")


def grade(path, mode=None, guids=None, launch_exit=0):
    checks = Checks()
    run = manifest(path, checks)
    streams = events(path, checks)
    process = health(run, checks)
    checks.need(launch_exit == 0, f"launcher exit={launch_exit}", True)
    if "scenario" in run:
        checks.equal(run["scenario"], SCENARIO, "wrong scenario")
    mode = mode or run.get("bossArenaMode") or next(
        (e["mode"] for stream in streams.values() for e in stream if isinstance(e.get("mode"), str) and e["mode"] in SCENES), None)
    if run.get("bossArenaMode"):
        checks.equal(run.get("bossArenaMode"), mode, "mode differs from manifest")
    for role, stream in streams.items():
        inspect_stream(role, stream, mode, checks)
    result = {"runDir": str(path), "mode": mode, **process, "cases": [],
              "red": checks.red, "yellow": checks.yellow}
    if not isinstance(mode, str) or mode not in PLAN:
        checks.need(False, "missing or unknown mode")
        result["verdict"] = checks.verdict()
        return result
    raw = run.get("bossArenaGuid") or next((e.get("guidFilter") for stream in streams.values()
            for e in stream if e.get("guidFilter")), None)
    try:
        selected = selection(mode, guids or raw)
        if raw:
            checks.need(selection(mode, raw) == selected, "selection differs from manifest", True)
        for stream in streams.values():
            for event in rows(stream, "start") + rows(stream, "probe_ready"):
                if event.get("guidFilter"):
                    checks.need(selection(mode, event["guidFilter"]) == selected, "GUID filter mismatch", True)
    except (AttributeError, ValueError):
        checks.need(False, "invalid GUID selection", True)
        selected = list(PLAN[mode])
    plan = {g: PLAN[mode][g] for g in selected}
    target = sync_floors(streams, mode, checks)
    result["sync"] = {r: {k: target[r].get(k) for k in SYNC + ("room", "physicalFloor")} for r in ROLES}
    for role, stream in streams.items():
        validate_roster(stream, role, plan, mode, checks)
    for guid, name in plan.items():
        case = Checks()
        bodies = []
        for resource in resources(guid, name):
            pair = {r: identity(streams[r], target[r], r, resource, guid, name, case) for r in ROLES}
            a, b = pair["host"], pair["client"]
            for key in ("caseId", "room", "sampleRoom", "wireId"):
                # A synchronized empty abort has no instance or sample room to
                # pair; a one-sided observation still needs its counterpart.
                if key in ("sampleRoom", "wireId") and a.get(key) is None and b.get(key) is None:
                    continue
                case.equal(a.get(key), b.get(key), resource + ": paired " + key)
            if integer(a["driverSamples"], 5) and integer(b["driverSamples"], 5):
                case.equal(a["spriteVisible"], b["spriteVisible"], resource + ": visibility differs")
            bodies.append(pair)
        if len(bodies) > 1:
            for role in ROLES:
                rooms = {b[role].get("sampleRoom") for b in bodies if b[role].get("sampleRoom")}
                case.need(len(rooms) <= 1, role + ": statues in different rooms", True)
        verdict = worst([checks.verdict(), case.verdict()])
        result["cases"].append({"guid": guid, "name": name, "verdict": verdict, "bodies": bodies,
                                "red": case.red, "yellow": case.yellow})
    result["verdict"] = worst([checks.verdict()] + [c["verdict"] for c in result["cases"]])
    return result


def worst(statuses):
    return "RED" if "RED" in statuses else "YELLOW" if "YELLOW" in statuses or not statuses else "GREEN"


def report(path, result):
    result["counts"] = {s: sum(c["verdict"] == s for c in result["cases"]) for s in EXIT}
    runs = result.get("runs", [result])
    lines = ["# Boss arena sweep: " + result["verdict"], "",
             "Headless evidence: actor + renderer, not pixels. Exact identity pairing, no time window.", ""]
    for run in runs:
        lines += [f"## {run['mode']} / {Path(run['runDir']).name} / {run['verdict']}", "",
                  f"hostExit={run['hostExit']}, clientExit={run['clientExit']}, residual={run['residual']}", ""]
        for role, floor in run.get("sync", {}).items():
            lines.append(f"- {role}: {floor['scene']} / {floor['room']}, physical floor {floor['physicalFloor']}, "
                         f"generation {floor['generation']}, seed {floor['seed']}, layout {floor['layoutHash']}")
        lines.append("")
        for item in [run] + run["cases"]:
            if "name" in item:
                lines.append(f"### {item['name']} / {item['verdict']}")
                for body in item["bodies"]:
                    a, b = body["host"], body["client"]
                    lines.append(f"- {a['resource']}: wire {a['wireId']}/{b['wireId']}, "
                                 f"visible samples {a['samples']}/{b['samples']}, retired {a['retired']}/{b['retired']}")
            for status in ("red", "yellow"):
                lines.extend(f"- {status.upper()}: {reason}" for reason in item[status])
            lines.append("")
    summary = local(path / "boss_arena_summary.json")
    markdown = local(path / "boss_arena_report.md")
    summary.write_text(json.dumps(result, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    markdown.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"BOSS_ARENA {result['verdict']} " + " ".join(f"{s}={n}" for s, n in result["counts"].items()))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", required=True, type=Path, help="duo evidence directory, or aggregate output")
    parser.add_argument("--mode", choices=SCENES, help="default: infer from run.json or driver")
    parser.add_argument("--guids", help="comma-separated catalog myGuid values")
    parser.add_argument("--part", action="append", type=Path, help="one independent duo per GUID, in catalog order")
    parser.add_argument("--launcher-exit", type=int, default=0)
    args = parser.parse_args()
    root = archive(args.run_dir)
    if args.part:
        parts = [archive(part) for part in args.part]
        if args.mode not in ("large_arena", "catacombs"):
            parser.error("--part only applies to independent large_arena / catacombs duos")
        ids = selection(args.mode, args.guids, aggregate=True)
        if root in parts or len(parts) != len(ids) or len(set(parts)) != len(ids):
            parser.error("expected one distinct --part for each selected GUID")
        runs = [grade(part, args.mode, guid) for part, guid in zip(parts, ids)]
        if args.launcher_exit:
            failed = next((r for r in runs if r["verdict"] == "RED"), runs[-1])
            failed["red"].append(f"launcher exit={args.launcher_exit}")
            failed["verdict"] = "RED"
            for case in failed["cases"]:
                case["verdict"] = "RED"
        result = {"mode": args.mode, "runs": runs, "cases": [c for r in runs for c in r["cases"]],
                  "verdict": worst([r["verdict"] for r in runs])}
    else:
        result = grade(root, args.mode, args.guids, args.launcher_exit)
    report(root, result)
    return EXIT[result["verdict"]]


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError) as exc:
        sys.exit("boss arena analysis: " + str(exc))
