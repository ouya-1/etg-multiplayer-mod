"""Score highlight logic in both modes, plus bound bodies/materials on desktop.
This is NOT a pixel test or a Unity Profiler allocation measurement.
"""
import argparse
import json
from math import ceil, isfinite
from pathlib import Path

from sweep_gates import ROLES, integral, note, po_load, po_one, po_status

STAGES = ("defaults", "reverse", "swap", "both_off", "both_on", "warm", "costume", "original",
          "flash_off", "restored", "stealth", "hidden", "revealed", "down", "revived", "saved")
COLORS = ((.50, .95, .45), (.40, .90, 1.), (1., .85, .30), (1., .45, .70))
BOOL_FIELDS = ("self", "team", "alternate", "flash", "stealth", "remoteStealth", "remoteHidden", "hostDown", "localDown")


def expected(stage, host):
    if stage in ("defaults", "flash_off", "restored"):
        return False, True
    if stage == "reverse":
        return host, not host
    if stage == "swap":
        return not host, host
    if stage == "both_off":
        return False, False
    if stage in ("saved", "reload"):
        return host, False
    return True, True


def color(slot):
    return [component * .55 for component in COLORS[slot]] + [1.]


def rgba(value):
    return (isinstance(value, list) and len(value) == 4
            and all(type(n) in (float, int) and isfinite(n) and 0 <= n <= 1 for n in value))


def check_tint(body, slot, active, native, stage, local, label, issues):
    # native is PlayerController.outlineColor, not the outline material.
    if (local and stage == "flash_off") or not (local or active):
        return
    if not isinstance(body, dict) or not rgba(body.get("rgba")) or not body.get("material"):
        note(issues, "YELLOW", f"{label}: no material color readback")
        return
    wanted = color(slot) if active else native
    if body.get("slot") != slot or any(abs(a - b) > .005 for a, b in zip(body["rgba"], wanted)):
        note(issues, "RED", f"{label}: slot tint or native color not restored")


def check_body(body, slot, active, native, stage, local, label, issues):
    if not isinstance(body, dict):
        note(issues, "YELLOW", f"{label}: missing body")
        return None
    ints = ("slot", "body", "atlas", "sprite", "children", "edge", "material")
    if (any(type(body.get(k)) is not int for k in ints)
            or any(type(body.get(k)) is not bool for k in ("bodyVisible", "edgeVisible", "linked"))):
        note(issues, "YELLOW", f"{label}: incomplete renderer identity")
        return None
    if (body["slot"] != slot or not body["body"] or not body["atlas"] or body["sprite"] < 0
            or body["children"] != 1 or not body["edge"] or not body["material"]
            or body["edge"] == body["body"] or not body["linked"]):
        note(issues, "RED", f"{label}: wrong binding, missing/duplicate edge or stale atlas")
    if not body.get("shader") or not rgba(body.get("rgba")):
        note(issues, "YELLOW", f"{label}: shader/color unavailable")
        return None
    if body["shader"] != "Brave/Internal/SinglePassOutline":
        note(issues, "RED", f"{label}: shader replaced")
    # Hit blink can hide a renderer. It never permits a floating edge.
    if stage != "flash_off" and body["bodyVisible"] != (stage != "hidden"):
        note(issues, "RED", f"{label}: body visibility")
    if body["edgeVisible"] != (body["bodyVisible"] and (local or active)):
        note(issues, "RED", f"{label}: edge visibility")
    check_tint(body, slot, active, native, stage, local, label, issues)
    return body["body"], body["edge"], body["material"]


def check_role(rows, role, reload, issues, *, headless=False):
    samples = [r for r in rows if r["type"] == "po_highlight"]
    required = ("reload",) if reload else STAGES
    readback = any(r["payload"].get(side) is not None for r in samples for side in ("local", "remote"))
    names = [r["payload"].get("stage") for r in samples]
    if any(k not in required for k in names) or names != [k for k in required if k in names]:
        note(issues, "RED", f"{role}: duplicate, unexpected or reordered stages")
    if any(k not in names for k in required):
        note(issues, "YELLOW", f"{role}: missing stages {[k for k in required if k not in names]}")
    result, previous, series = {}, {}, {}
    host = role == "host"
    native = None
    prior_frame = -1
    if not reload:
        trigger = po_one(rows, "po_flash", issues, role)
        if trigger.get("whenDisabled") is False:
            note(issues, "INVALID", f"{role}: no actual hit flash")
        elif trigger.get("whenDisabled") is not True:
            note(issues, "YELLOW", f"{role}: no flash trigger proof")
    for row in samples:
        p = row["payload"]
        stage = p.get("stage")
        at = f"{role}:{stage}"
        if stage not in required:
            continue
        if not integral(row.get("frame")) or not row.get("room") or not integral(row.get("floor")):
            note(issues, "YELLOW", f"{at}: missing time/place")
        elif row["frame"] <= prior_frame or row["floor"] != 1:
            note(issues, "INVALID", f"{at}: wrong floor or noncausal sample")
        else:
            prior_frame = row["frame"]
        if (any(type(p.get(k)) is not bool for k in BOOL_FIELDS) or not rgba(p.get("native"))
                or not integral(p.get("deaths")) or not integral(p.get("revived"))):
            note(issues, "YELLOW", f"{at}: incomplete preferences or native state")
            continue
        series[stage] = p
        self_on, team_on = expected(stage, host)
        if (p["self"], p["team"]) != (self_on, team_on):
            note(issues, "RED", f"{at}: local preferences changed")
        if native is None:
            native = p["native"]
        if p["native"] != native:
            note(issues, "RED", f"{at}: native color mutated")
        if p["flash"] != (stage == "flash_off"):
            note(issues, "RED", f"{at}: flash timing")
        if p["alternate"] != (stage == "costume"):
            note(issues, "INVALID" if stage == "costume" else "RED", f"{at}: costume")
        if p["stealth"] != (stage in ("stealth", "hidden")):
            note(issues, "INVALID" if stage == "stealth" else "RED", f"{at}: stealth state")
        if stage != "flash_off" and (p["remoteStealth"] != p["stealth"] or p["remoteHidden"] != (stage == "hidden")):
            note(issues, "RED", f"{at}: incorrect replicated visibility")
        if p["hostDown"] != (stage == "down") or p["localDown"] != (stage == "down" and host):
            note(issues, "RED", f"{at}: down/revive state")
        if (p["deaths"], p["revived"]) != ((1, 0) if stage == "down" else
                                           (1, 1) if stage in ("revived", "saved") else (0, 0)):
            note(issues, "RED", f"{at}: stale or repeated down/revive receipt")
        if stage in ("saved", "reload"):
            saved = result["saved"] = p.get("saved")
            if not saved:
                note(issues, "YELLOW", f"{at}: no serialized preference receipt")
            elif saved != f"{int(self_on)}{int(team_on)}":
                note(issues, "RED", f"{at}: persistence mismatch")
        if headless and not readback:
            continue
        ids = {}
        for side, local, enabled in (("local", True, self_on), ("remote", False, team_on)):
            slot = 0 if host == local else 1
            if headless:
                check_tint(p.get(side), slot, enabled, native, stage, local, at + ":" + side, issues)
                continue
            identity = check_body(p.get(side), slot, enabled, native, stage, local, at + ":" + side, issues)
            if identity is None:
                continue
            ids[side] = identity
            if (side in previous and stage not in ("costume", "original", "down", "revived")
                    and identity != previous[side]):
                note(issues, "RED", f"{at}: {side} replaced instead of reused")
            previous[side] = identity
        if len(ids) == 2 and any(a == b for a, b in zip(ids["local"], ids["remote"])):
            note(issues, "RED", f"{at}: aliased local and remote binding")
    if not headless and not reload and "both_on" in series and "warm" in series:
        a, b = series["both_on"], series["warm"]
        values = b.get("warmMs")
        if not isinstance(values, list) or any(not integral(p.get(k)) for p in (a, b)
                                               for k in ("coldFrames", "outlineFrames")):
            note(issues, "YELLOW", f"{role}: missing warm/cold counters")
        else:
            cold = b["coldFrames"] - a["coldFrames"]
            count = b["outlineFrames"] - a["outlineFrames"] - cold
            if cold < 0 or not 60 <= count <= len(values) <= 512 or any(
                    type(ms) not in (float, int) or not isfinite(ms) or ms < 0 for ms in values):
                note(issues, "YELLOW", f"{role}: warm path not measured")
            else:
                p95 = sorted(values[-count:])[ceil(count * .95) - 1]
                result.update(warmSamples=count, coldFrames=cold, warmP95Ms=p95)
                if p95 > .2:
                    note(issues, "RED", f"{role}: warm p95 {p95} ms > 0.2 ms")
    result["materialReadback"] = readback
    result["stages"] = names
    return result


def evaluate(path, reload=False):
    run, rows, starts, issues = po_load(path, "highlight")
    roles = {}
    mode = run.get("mode")
    expected_mode = "reload" if reload else "exercise"
    for role in ROLES:
        if reload and not starts[role].get("previousRun"):
            note(issues, "YELLOW", f"{role}: missing source run")
        if "mode" in starts[role] and starts[role]["mode"] != expected_mode:
            note(issues, "INVALID", f"{role}: expected {expected_mode}")
        roles[role] = check_role(rows[role], role, reload, issues, headless=mode == "headless")
    rooms = {r["room"] for stream in rows.values() for r in stream
             if r["type"] == "po_highlight" and isinstance(r.get("room"), str)}
    if len(rooms) > 1:
        note(issues, "INVALID", "unpaired room")
    return {"status": po_status(issues), "issues": issues, "roles": roles, "run": starts["host"].get("run"),
            "mode": mode, "previousRun": starts["host"].get("previousRun"),
            "candidate": run.get("candidateDll"), "seed": run.get("seed")}


def analyze(directory, reload_dir=None):
    first = evaluate(directory)
    issues = first["issues"][:]
    second = evaluate(reload_dir, True) if reload_dir else None
    if second is None:
        note(issues, "YELLOW", "no second-process reload proof")
    else:
        issues.extend(second["issues"])
        if second["previousRun"] and second["previousRun"] != first["run"]:
            note(issues, "INVALID", "reload did not use the measured first run")
        if first["run"] and first["run"] == second["run"]:
            note(issues, "INVALID", "same process run receipt")
        if first["mode"] != second["mode"]:
            note(issues, "INVALID", "reload used different runner mode")
        if (first["candidate"], first["seed"]) != (second["candidate"], second["seed"]):
            note(issues, "INVALID", "reload used different candidate or seed")
        for role in ROLES:
            old, new = first["roles"][role].get("saved"), second["roles"][role].get("saved")
            if old and new and old != new:
                note(issues, "RED", f"{role}: serialized values changed on reload")
    scope = ("headless logic and material colors where recorded; "
             "no renderer visibility or timing checks" if first["mode"] == "headless" else
             "desktop two-player body, material and warm timing checks")
    return {"status": po_status(issues), "mode": first["mode"], "issues": issues, "exercise": first, "reload": second,
            "scope": f"STRICT per-stage, {scope}. Not a pixel test. Fresh isolated process imports two "
                     "saved UI keys then Config.Reload; not pre-Awake startup, F9 input, disconnect/reconnect, "
                     "four-player or Unity Profiler allocation proof."}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", type=Path, required=True)
    parser.add_argument("--reload-dir", type=Path)
    args = parser.parse_args()
    result = analyze(args.run_dir, args.reload_dir)
    print(json.dumps(result, ensure_ascii=False, allow_nan=False, indent=2))
    return {"GREEN": 0, "RED": 1, "YELLOW": 2, "INVALID": 3}[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
