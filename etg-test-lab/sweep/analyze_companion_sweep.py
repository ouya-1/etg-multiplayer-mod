#!/usr/bin/env python3
"""Grade paired DriverPlugin companion evidence, not pixels or combat behavior."""
import argparse
import json
import math
from pathlib import Path
import re
import stat

SCENARIO = "companion_sweep"
GUIDS = {
    "simple_turtle": ["cc9c41aa8c194e17b44ac45f993dd212"],
    "portable_turret": ["998807b57e454f00a63d67883fcf90d6"],
    "gatling_gull": ["538669d3b2cd4edca2e3699812bcf2b6"],
    "payday": ["2976522ec560460c889d11bb54fbe758", "41ab10778daf4d3692e2bc4b370ab037",
               "45f5291a60724067bd3ccde50f65ac22"],
}
CASES = tuple(GUIDS)
ROLES = ("host", "client")
BEGIN, END = "companion_case_begin", "companion_case_end"
EXIT = {"GREEN": 0, "RED": 1, "YELLOW": 2}
RUNS = Path(__file__).absolute().parents[1] / "runs"


def valid(names):
    return (isinstance(names, (tuple, list)) and bool(names)
            and all(n in CASES for n in names) and len(set(names)) == len(names))


def roster(text):
    names = tuple(s.strip() for s in text.split(","))
    if not valid(names):
        raise argparse.ArgumentTypeError("Use distinct companion IDs: " + ",".join(CASES))
    return names


def integer(value, lo=0, hi=2**31 - 1):
    return type(value) is int and lo <= value <= hi


class Checks:
    def __init__(self):
        self.issues = {"RED": [], "YELLOW": []}

    def need(self, ok, reason, red=False):
        if not ok:
            self.issues["RED" if red else "YELLOW"].append(reason)

    @property
    def status(self):
        return "RED" if self.issues["RED"] else "YELLOW" if self.issues["YELLOW"] else "GREEN"


def startup_noise(row, early, done):
    p = row["payload"]
    msg, stack = p.get("message"), p.get("stack", "")
    if not isinstance(msg, str) or not isinstance(stack, str) or p.get("level", "Error") != "Error":
        return False
    if re.search(r"Companion|PortableTurret|Payday", stack):
        return False
    msg = msg.strip()
    if done:
        return msg == "DELETING CURRENT MID GAME SAVE"
    if not early:
        return False
    if msg in ("DOING STARTUP SEED DATA", "Not able to determine the direction of a wall mimic!") \
            or re.fullmatch(r"SETTING GLOBAL RUN SEED TO: [0-9]+", msg):
        return True
    if row["seq"] > 60 or row.get("floor") not in (-1, 0, None):
        return False
    return msg in {
        "No mid game save found", "Doing startup foyer checks!",
        "Something is attempting to get a NONE save flag!", "INSTANTIATING AMMONOMICON ???",
        "Deregistering an unregistered interactable. Talk to Brent.",
        "Material doesn't have a float or range property '_StencilVal'",
        "[Steamworks.NET] SteamAPI_Init() failed. Refer to Valve's documentation or the comment above this line for more information.",
    } or bool(re.fullmatch(r"async loading bank id: [0-9]+", msg)) or bool(re.fullmatch(
        r"Failed to load '[^\r\n']*[/\\]XInputInterface32\.dll', expected x64 architecture, "
        r"but was x86 architecture\. You must recompile your plugin for x64 architecture\.", msg))


def payday_noise(rows, seq, tag):
    # BepInEx merges Error and Fatal. Only accept its mirror of a stackless Unity Error.
    i = seq - (1 if tag == "bepinex_error" else 2)
    if i < 0 or i + 1 >= len(rows):
        return False
    bep, unity = rows[i], rows[i + 1]
    msg = "FAILED TO FIND ATTACHPOINT center ON PLAYER"
    return (isinstance(bep, dict) and isinstance(unity, dict)
            and bep.get("role") == unity.get("role") == "host"
            and integer(bep.get("frame")) and bep["frame"] == unity.get("frame")
            and bep.get("type") == "bepinex_error" and bep.get("payload") == {"message": msg}
            and unity.get("type") == "unity_error"
            and unity.get("payload") == {"level": "Error", "message": msg, "stack": ""})


def collect(role, rows, run, cases, c, ignored):
    records = {name: {} for name in cases}
    if not isinstance(rows, (list, tuple)):
        c.need(False, role + ": no event stream")
        return records
    stages = {"driver_started": SCENARIO, "lobby_synced": "memberMask=3 foyerMask=3",
              "floor1_loaded": "CASTLEGEON seed=" + str(run.get("seed")), "scenario_done": SCENARIO}
    expected = [(tag, name) for name in cases for tag in (BEGIN, END)]
    milestones, boundaries = [], []
    for seq, row in enumerate(rows, 1):
        label = f"{role} line {seq}: "
        if (not isinstance(row, dict) or row.get("role") != role or not integer(row.get("seq"), 1)
                or not isinstance(row.get("type"), str) or not isinstance(row.get("payload"), dict)):
            c.need(False, label + "malformed event or wrong role")
            continue
        c.need(row["seq"] == seq, label + "non-contiguous sequence")
        tag, p = row["type"], row["payload"]
        done = "scenario_done" in milestones
        if tag in ("unity_error", "bepinex_error"):
            in_payday = not done and boundaries[-1:] == [(BEGIN, "payday")]
            if run.get("mode") == "headless" and (startup_noise(row, not boundaries, done)
                                                  or (in_payday and payday_noise(rows, seq, tag))):
                ignored.append(seq)
            else:
                c.need(False, label + tag, True)
        elif tag in ("product_error", "driver_error", "scenario_failed", "timeout"):
            c.need(False, label + tag, True)
        elif tag in ("probe_warn", "probe_hook_warn", "probe_drop", "probe_overflow"):
            c.need(False, label + tag)
        elif tag == "driver_milestone":
            stage = p.get("stage")
            if stage in ("driver_error", "scenario_failed", "timeout"):
                c.need(False, label + stage, True)
            elif isinstance(stage, str) and stage in stages:
                milestones.append(stage)
                c.need(p.get("detail") == stages[stage], label + "wrong " + stage)
        elif tag in (BEGIN, END):
            name = p.get("caseId")
            c.need(milestones == list(stages)[:3], label + "outside floor1 session")
            if not isinstance(name, str) or name not in records or tag in records[name]:
                c.need(False, label + "unexpected or duplicate case boundary", True)
                continue
            boundaries.append((tag, name))
            records[name][tag] = row
        elif tag.startswith("companion_") or tag in ("case_begin", "case_end"):
            c.need(False, label + "unexpected companion event")
    c.need(milestones == list(stages), role + ": missing or reordered milestones")
    c.need(boundaries == expected, role + ": missing or reordered case pairs", len(boundaries) == len(expected))
    return records


def grade(name, records, c, session):
    turret = name == "portable_turret"
    summary = {}
    for role in ROLES:
        pair = records[role][name]
        for tag in (BEGIN, END):
            label = f"{role} {tag}: "
            if tag not in pair:
                c.need(False, label + "missing")
                continue
            row = pair[tag]
            p = row["payload"]
            room, epoch = row.get("room"), p.get("epoch")
            c.need(integer(row.get("floor"), 1, 1) and integer(p.get("floor"), 1, 1)
                   and integer(p.get("ownerSlot"), 0, 0) and integer(epoch, 1, 2**32 - 1)
                   and isinstance(room, str) and room.strip(), label + "invalid floor/owner/epoch/room")
            c.need(session.setdefault("room", room) == room and session.setdefault("epoch", epoch) == epoch,
                   label + "room or session mismatch", True)
            c.need(p.get("route") == ("enemy" if turret else "companion"), label + "wrong route", "route" in p)
            c.need(p.get("actorGuids") == GUIDS[name], label + "wrong actorGuids", "actorGuids" in p)
            samples, wires = p.get("visibleSamples"), p.get("wireIds")
            if tag == BEGIN:
                # The driver has not bound the wire IDs or collected samples yet.
                c.need(p.get("status") == "started" and p.get("retired") is False
                       and wires == [] and integer(samples, 0, 0), label + "invalid initial state")
                continue
            summary[role] = {k: p.get(k) for k in ("actorGuids", "wireIds", "visibleSamples",
                                                    "retired", "status", "detail")}
            status = p.get("status")
            ok = status == "ok"
            c.need(ok, label + "status != ok", status in ("error", "failed"))
            c.need(p.get("retired") is True, label + "not retired", ok and p.get("retired") is False)
            c.need(integer(samples, 5), label + "need >=5 visible samples", ok and type(samples) is int)
            # Native enemy wire IDs are ushort and may start at zero.
            c.need(isinstance(wires, list) and len(wires) == len(GUIDS[name])
                   and all(integer(w, 0 if turret else 1, 65535 if turret else 2**31 - 1) for w in wires)
                   and len(set(wires)) == len(wires), label + "invalid wireIds", ok and isinstance(wires, list))
    if len(summary) == 2:
        c.need(summary["host"]["wireIds"] == summary["client"]["wireIds"], "Host/client wireIds differ", True)
    return summary


def analyze(run, logs, launcher_exit=None, input_errors=(), cases=None, lab_run=None):
    overall = Checks()
    for message in input_errors:
        overall.need(False, message)
    run = run if isinstance(run, dict) else {}
    logs = logs if isinstance(logs, dict) else {}
    requested = run.get("companionCases") if cases is None else cases
    overall.need(valid(requested), "Invalid case selection")
    cases = tuple(requested) if valid(requested) else CASES
    overall.need(run.get("companionCases") == list(cases), "Manifest selection mismatch")
    overall.need(run.get("scenario") == SCENARIO and run.get("mode") in ("headless", "desktop")
                 and integer(run.get("seed"), 1) and run.get("runnerError", True) in ("", None),
                 "Invalid manifest or runner error")
    overall.need(launcher_exit is None or integer(launcher_exit, 0, 0), "Launcher failed")
    overall.need(isinstance(lab_run, str) and re.fullmatch("[0-9a-f]{32}", lab_run)
                 and lab_run != "0" * 32, "Missing or invalid lab claim")
    residual = run.get("residualEtgCount")
    overall.need(integer(residual, 0, 0), "Missing or nonzero residualEtgCount", integer(residual, 1))
    procs = run.get("roles")
    records, ignored, exits = {}, {}, {}
    for role in ROLES:
        proc = procs.get(role) if isinstance(procs, dict) else None
        proc = proc if isinstance(proc, dict) else {}
        code = exits[role] = proc.get("exitCode")
        overall.need(integer(code, 0, 0), role + ": missing or nonzero exitCode", type(code) is int and code != 0)
        overall.need(proc.get("eventsFile") == role + ".events.ndjson", role + ": wrong eventsFile")
        ignored[role] = []
        records[role] = collect(role, logs.get(role), run, cases, overall, ignored[role])
    results, session = [], {}
    for name in cases:
        checks = Checks()
        observations = grade(name, records, checks, session)
        checks.need(overall.status == "GREEN", "Run-level evidence invalid; see run issues")
        results.append(dict(caseId=name, status=checks.status, issues=checks.issues, roles=observations))
    status = max([overall.status] + [r["status"] for r in results], key=("GREEN", "YELLOW", "RED").index)
    return dict(scenario=SCENARIO, status=status, fullSuite=set(cases) == set(CASES), cases=results,
                issues=overall.issues, exits=exits, residualEtgCount=residual, ignoredHeadless=ignored)


def decode(text):
    def unique(pairs):
        obj = dict(pairs)
        if len(obj) != len(pairs):
            raise ValueError("Duplicate JSON field")
        return obj

    def finite(value):
        n = float(value)
        if not math.isfinite(n):
            raise ValueError("Non-finite number")
        return n

    return json.loads(text, object_pairs_hook=unique, parse_float=finite, parse_constant=finite)


def checked(path, directory=False):
    info = path.lstat()
    if (stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
            or not (stat.S_ISDIR if directory else stat.S_ISREG)(info.st_mode)):
        raise ValueError("Unsafe path: " + str(path))
    return path


def check_root(root):
    if (root.parent != RUNS or not re.fullmatch("[A-Za-z0-9_-]{2,100}", root.name)
            or any(p.lower() in (".codex", "userdata", "remote", "steamcloud", "..") for p in root.parts)):
        raise ValueError("Use a direct child of etg-test-lab/runs")
    for path in [*reversed(root.parents), root]:
        checked(path, directory=True)


def read_archive(root, launcher_exit=None, cases=None):
    check_root(root)
    errors, logs, run, claim = [], {}, {}, None
    try:
        claim = checked(root / ".lab-claim").read_text(encoding="ascii").strip()
        run = decode(checked(root / "run.json").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError, RecursionError):
        errors.append("Unreadable or malformed ownership claim / run.json")
    for role in ROLES:
        logs[role] = []
        try:
            with checked(root / (role + ".events.ndjson")).open("rb") as stream:
                for n, line in enumerate(stream, 1):
                    try:
                        logs[role].append(decode(line.decode("utf-8-sig" if n == 1 else "utf-8")))
                    except (ValueError, RecursionError):
                        errors.append(f"{role}: malformed NDJSON at line {n}")
        except (OSError, ValueError):
            errors.append(role + ": missing or unsafe events file")
    return analyze(run, logs, launcher_exit, errors, cases, claim)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", required=True, type=Path)
    parser.add_argument("--launcher-exit", type=int)
    parser.add_argument("--cases", type=roster)
    args = parser.parse_args()
    root = args.run_dir.absolute()
    try:
        result = read_archive(root, args.launcher_exit, args.cases)
        title = f"# {SCENARIO}: {result['status']} ({len(result['cases'])}/{len(CASES)} cases)"
        lines = [title, "", "GREEN=0 complete; RED=1 violation; YELLOW=2 incomplete evidence.",
                 "Driver observations only: drawable objects and retirement, not pixel or combat verification."]
        for section in [result, *result["cases"]]:
            if "caseId" in section:
                lines += ["", f"## {section['caseId']}: {section['status']}"]
                for role, obs in section["roles"].items():
                    n = obs.get("visibleSamples")
                    lines.append(f"- {role}: visibleSamples={n if integer(n) else 'unknown'}, "
                                 f"retired={obs.get('retired') is True}")
            for level, messages in section["issues"].items():
                lines.extend(f"- {level}: {msg}" for msg in messages)
        check_root(root)
        outputs = {root / (SCENARIO + "_summary.json"): json.dumps(result, indent=2),
                   root / (SCENARIO + "_report.md"): "\n".join(lines)}
        for path in outputs:
            try:
                path.lstat()
            except FileNotFoundError:
                continue
            raise ValueError("Refusing to replace existing output: " + str(path))
        for path, content in outputs.items():
            with path.open("x", encoding="utf-8") as stream:
                stream.write(content + "\n")
    except (OSError, ValueError, RecursionError) as exc:
        print("Cannot read/publish companion evidence:", exc)
        return 2
    print(title)
    return EXIT[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
