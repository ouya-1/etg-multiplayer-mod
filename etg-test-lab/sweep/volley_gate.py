"""STRICT one-trigger volley comparison; no aggregate LastProjectile/packet-count fallback.

Each operation is bracketed on BOTH endpoints. Match by actual 0x77 identity;
for a stock shadow (no wire identity) use a bijection of measured unit vectors.
The observer samples renderer state, not desktop pixels. A blocked launch or
unusable hook is INVALID, missing evidence YELLOW, proven divergence RED.
"""
import argparse
import itertools
import json
import math
import stat
from pathlib import Path

ROLES = ("host", "client")
PLAN = [(f"{actor}_{item}_{phase}", actor, item, phase) for actor in ROLES
        for item in (287, 241) for phase in ("without", "with", "removed")]
EXIT = {"GREEN": 0, "RED": 1, "YELLOW": 2, "INVALID": 3}
ORDER = ("GREEN", "YELLOW", "RED", "INVALID")
IDENTITY = ("run", "epoch", "floor", "roomKey", "clientSlot", "clientBinding",
            "caseId", "operation", "actor", "slot", "gunId", "passiveId", "phase")
TAGS = ("volley_begin", "volley_armed", "volley_fire", "volley_trigger",
        "volley_shot", "volley_census", "volley_end")


def integer(v, minimum=None):
    return type(v) is int and (minimum is None or v >= minimum)


def finite(v):
    return type(v) in (float, int) and abs(v) <= 1e12 and math.isfinite(v)


def status(issues):
    return max(["GREEN"] + [level for level, why in issues.items() if why], key=ORDER.index)


def delta(a, b):
    return abs((a - b + 180) % 360 - 180)


def shot_errors(p, local, frame0, frame1, slot, error):
    """Return a drawable shot, excluding only confirmed never-visible shadow suppressions."""
    source = p.get("source")
    if source not in ("native", "shadow", "shot77"):
        error("YELLOW", "missing projectile source")
    elif (source == "native") != local:
        error("RED", "source on wrong endpoint")
    for key in ("objectId", "wireId", "ownerSlot", "sourceGun", "born", "firstVisible",
                "rendererId", "visibleSamples", "retired"):
        if not integer(p.get(key)):
            error("YELLOW", "missing " + key)
    for key in ("suppressed", "activeAtEnd", "visibleAtEnd", "substitute"):
        if type(p.get(key)) is not bool:
            error("YELLOW", "missing " + key)
    if p.get("activeAtEnd") is True or p.get("visibleAtEnd") is True:
        error("RED", "projectile or renderer survived tail")
    born, first, retired = (p.get(k) for k in ("born", "firstVisible", "retired"))
    if not (integer(born, 0) and integer(retired, 0) and integer(frame0, 0) and integer(frame1, 0)
            and frame0 <= born <= retired <= frame1):
        error("YELLOW", "unproven birth/retirement order")
    if p.get("suppressed") is True:
        if (source != "shadow" or p.get("visibleSamples") != 0 or first != -1
                or p.get("rendererId") != 0 or not p.get("objectId") or p.get("wireId") != 0):
            error("RED", "invalid suppression or duplicate visible shadow")
        return None
    if p.get("substitute") is True:
        error("RED", "fallback shell instead of real projectile")
    if p.get("visibleSamples") == 0:
        error("RED", "generated projectile never visible")
    elif not (integer(p.get("visibleSamples"), 2) and integer(first, 0) and integer(born, 0)
              and integer(retired, 0) and born <= first < retired and p.get("rendererId") and p.get("objectId")):
        error("YELLOW", "missing actual renderer lifecycle")
    if not (integer(p.get("wireId"), 0) and p["wireId"] <= 0xffffffff):
        error("YELLOW", "missing or invalid wire ID")
    elif (source == "shot77" and p["wireId"] == 0) or (source == "shadow" and p["wireId"] != 0):
        error("RED", "wrong source/wire pairing")
    for k, value in (("ownerSlot", slot), ("sourceGun", 38)):
        if not integer(p.get(k), 0) or not integer(value, 0):
            error("YELLOW", "unresolved " + k)
        elif p[k] != value:
            error("RED", "wrong " + k)
    if not all(finite(p.get(k)) for k in ("x", "y")):
        error("YELLOW", "missing spawn position")
    x, y = p.get("dx"), p.get("dy")
    angle = None
    if not (finite(x) and finite(y) and .98 <= math.hypot(x, y) <= 1.02):
        error("YELLOW", "missing measured direction")
    else:
        angle = math.degrees(math.atan2(y, x))
    mx, my = p.get("moveX"), p.get("moveY")
    if not (finite(mx) and finite(my) and .98 <= math.hypot(mx, my) <= 1.02):
        error("YELLOW", "no measured renderer displacement")
    elif angle is not None and delta(angle, math.degrees(math.atan2(my, mx))) > 15:
        error("RED", "renderer traveled in a different direction than the projectile")
    return dict(source=source, wire=p.get("wireId"), angle=angle,
                obj=p.get("objectId"), renderer=p.get("rendererId"))


def grade_case(index, windows):
    tag, actor, item, phase = PLAN[index]
    held = phase == "with"
    expected = (2 if item == 287 else 3) if held else 1
    peer = "client" if actor == "host" else "host"
    issues, by_role, complete = {}, {}, {}
    identity, aim = {}, None
    pairs = []

    def report(level, why):
        if why not in issues.setdefault(level, []):
            issues[level].append(why)

    for role in ROLES:
        local = role == actor
        rows = windows.get(role, [])
        by_role[role], complete[role] = [], False

        def error(level, why):
            report(level, role + ": " + why)

        def one(kind):
            found = [e for e in rows if e["type"] == kind]
            if len(found) != 1:
                error("RED" if len(found) > 1 else "YELLOW", f"{kind} count {len(found)}")
            return found[0] if found else {"payload": {}}

        if not rows:
            error("YELLOW", "missing operation")
            continue
        begin, armed, census, end = map(one, ("volley_begin", "volley_armed", "volley_census", "volley_end"))
        bp = begin["payload"]
        required = dict(caseId=tag, operation=index + 1, phase=phase, passiveId=item,
                        gunId=38, actor=actor, floor=1, slot=0 if actor == "host" else bp.get("clientSlot"))
        for k in ("epoch", "clientSlot", "clientBinding"):
            if not integer(bp.get(k), 1) or bp[k] > (3 if k == "clientSlot" else 0xffffffff):
                error("YELLOW", "missing " + k)
        if not all(isinstance(bp.get(k), str) and bp[k] for k in ("roomKey", "run")):
            error("YELLOW", "missing run or room")
        for row in rows:
            payload = row["payload"]
            for k in IDENTITY:
                value = payload.get(k)
                if value is None:
                    error("YELLOW", "missing " + k)
                    continue
                want = required[k] if k in required else identity.setdefault(k, value)
                if type(value) is not type(want) or value != want:
                    error("RED", "wrong operation identity " + k)
        if armed["payload"].get("local") is not local or not integer(armed["payload"].get("gunObject")) \
                or not armed["payload"].get("gunObject"):
            error("YELLOW", "unproven gun instance/role")
        if end["payload"].get("ok") is not True:
            error("YELLOW", "incomplete operation")
        shots = [e for e in rows if e["type"] == "volley_shot"]
        order = ["volley_begin", "volley_armed"] + (["volley_fire", "volley_trigger"] if local else [])
        order += ["volley_shot"] * len(shots) + ["volley_census", "volley_end"]
        if [e["type"] for e in rows] != order:
            error("YELLOW", "missing or misordered volley events")
        if not local and any(e["type"] in ("volley_fire", "volley_trigger") for e in rows):
            error("RED", "observer attempted a second shot")
        cp = census["payload"]
        complete[role] = (integer(cp.get("count"), 0) and cp["count"] == len(shots)
                          and integer(cp.get("samples"), 5) and end["payload"].get("ok") is True)
        if not complete[role]:
            error("YELLOW", "incomplete per-entity census")
        frame0 = begin.get("frame")
        if local:
            fire, trigger = one("volley_fire"), one("volley_trigger")
            f, t = fire["payload"], trigger["payload"]
            frame0, aim = fire.get("frame"), f.get("aim")
            if f.get("held") is not held or t.get("success") is not True:
                explicit = f.get("held") is not None and f["held"] is not held or t.get("success") is False
                error("INVALID" if explicit else "YELLOW", "equipment/press not verified")
            if not finite(aim):
                error("YELLOW", "missing aim")
            if (not integer(f.get("modules")) or f["modules"] != expected
                    or not integer(t.get("births")) or t["births"] != expected):
                error("YELLOW", f"expected {expected} modules and native births; trigger not proven")
        for row in shots:
            born = row["payload"].get("born")
            if local and integer(born, 0) and integer(trigger.get("frame"), 0) and born > trigger["frame"]:
                error("RED", "native projectile spawned outside the one-press trigger")
            shot = shot_errors(row["payload"], local, frame0, cp.get("frameEnd"), bp.get("slot"), error)
            if shot:
                by_role[role].append(shot)
        for field in ("obj", "renderer", "wire"):
            ids = [s[field] for s in by_role[role] if integer(s[field]) and s[field]]
            if len(ids) != len(set(ids)):
                error("RED", "duplicate " + field)

    owner, remote = by_role[actor], by_role[peer]
    if len(owner) != expected:
        report("RED" if len(owner) > expected else "YELLOW", f"native births {len(owner)}/{expected}")
    if len(remote) > expected or (len(owner) == expected and complete[peer] and len(remote) < expected):
        report("RED", f"visible-path count {len(owner)} -> {len(remote)}; expected {expected}")
    if finite(aim) and len(owner) == expected and all(s["angle"] is not None for s in owner):
        forward = [math.cos(math.radians(s["angle"] - aim)) for s in owner]
        if held and item == 287 and not (min(forward) < 0 < max(forward)):
            report("YELLOW", "rear-facing trigger not demonstrated")
        if held and item == 241 and all(delta(s["angle"], owner[0]["angle"]) < .5 for s in owner):
            report("YELLOW", "spread trigger not demonstrated")
    if len(owner) == len(remote) == expected:
        def matches(a, b):
            if not integer(a["wire"], 0) or not integer(b["wire"], 0) or not b["source"]:
                return None
            if a["wire"] != b["wire"] or b["source"] != ("shot77" if a["wire"] else "shadow"):
                return False
            if a["angle"] is None or b["angle"] is None:
                return None
            # Wire velocity is authoritative. Stock shadow reconstruction can roll its own spread.
            return delta(a["angle"], b["angle"]) <= (3 if a["wire"] else 10)

        possible = False
        for order in itertools.permutations(remote):
            result = [matches(a, b) for a, b in zip(owner, order)]
            if False in result:
                continue
            possible = True
            if None not in result:
                pairs = [dict(owner=a["obj"], observer=b["obj"], wire=a["wire"], source=b["source"],
                              deltaDegrees=round(delta(a["angle"], b["angle"]), 3)) for a, b in zip(owner, order)]
                break
        if not possible:
            report("RED", "no one-to-one direction and source pairing")
        elif not pairs:
            report("YELLOW", "incomplete shot pair")
        if held and any(s["source"] == "shadow" for s in remote):
            report("RED", "modified volley unexpectedly drawn by stock shadow")
    return dict(caseId=tag, status=status(issues), expected=expected, owner=len(owner), observer=len(remote),
                pairs=pairs, issues=issues)


def analyze(run, logs, launcher_exit=None, input_errors=()):
    issues = {}
    windows = [{role: [] for role in ROLES} for _ in PLAN]

    def issue(level, message):
        if message not in issues.setdefault(level, []):
            issues[level].append(message)

    for reason in input_errors:
        issue("YELLOW", reason)
    if not isinstance(run, dict):
        run = {}
    if (run.get("scenario") != "volley" or launcher_exit not in (None, 0) or run.get("runnerError")
            or not integer(run.get("residualEtgCount")) or run["residualEtgCount"] != 0):
        issue("INVALID", "launcher, scenario or process cleanup failed")
    roles = run.get("roles")
    session = None
    consumed = set()
    for role in ROLES:
        process = roles.get(role) if isinstance(roles, dict) else None
        if not isinstance(process, dict) or not integer(process.get("exitCode")) or process["exitCode"] != 0:
            issue("INVALID", role + ": unsuccessful or unverified exit")
        rows = logs.get(role) if isinstance(logs, dict) else None
        if not isinstance(rows, (list, tuple)):
            rows = []
        ready, done, current = False, False, None
        seen = []
        for seq, row in enumerate(rows, 1):
            if (not isinstance(row, dict) or row.get("role") != role or not isinstance(row.get("type"), str)
                    or not isinstance(row.get("payload"), dict) or not integer(row.get("seq"), 1) or row["seq"] != seq):
                issue("YELLOW", role + ": bad event envelope or sequence gap")
                continue
            kind, p = row["type"], row["payload"]
            if kind == "volley_probe_ready":
                if ready or seen or any(p.get(k) is not True for k in ("ok", "setter", "shadow", "shot77")):
                    issue("INVALID", role + ": bad probe capabilities")
                ready = True
            if kind == "driver_milestone":
                if p.get("stage") in ("scenario_failed", "driver_error"):
                    issue("INVALID", role + ": driver failed")
                if p.get("stage") == "scenario_done":
                    if done or current is not None or p.get("detail") != "volley":
                        issue("YELLOW", role + ": invalid completion")
                    done = True
            if kind == "probe_hook_warn" and str(p.get("hook", "")).startswith(("volley", "flush_error", "event_queue")):
                issue("INVALID", role + ": probe fault")
            if kind in ("probe_drop", "probe_overflow", "probe_warn"):
                issue("YELLOW", role + ": untrusted observations")
            if kind in ("product_error", "driver_error", "scenario_failed") or (
                    current is not None and kind in ("unity_error", "bepinex_error")):
                issue("RED", role + ": " + kind)
            if kind not in TAGS:
                continue
            if kind == "volley_begin":
                token = tuple(p.get(k) for k in IDENTITY[:6])
                if session is None:
                    session = token
                if session != token:
                    issue("INVALID", role + ": changed session or binding")
                index = next((i for i, spec in enumerate(PLAN) if p.get("caseId") == spec[0]), None)
                if current is not None or done or not ready or index is None or index in seen:
                    issue("YELLOW", role + ": overlapping/duplicate operation or unarmed probe")
                current = index
                seen.append(index)
            if current is None:
                issue("YELLOW", role + ": unbound " + kind)
                continue
            if kind == "volley_shot" and integer(p.get("wireId"), 1):
                wire = (role, PLAN[current][1], p["wireId"])
                if wire in consumed:
                    issue("RED", role + ": reused wire across discharges")
                consumed.add(wire)
            windows[current][role].append(row)
            if kind == "volley_end":
                current = None
        if not ready or not done or current is not None or seen != list(range(len(PLAN))):
            issue("YELLOW", role + ": incomplete ordered coverage")
    cases = [grade_case(i, pair) for i, pair in enumerate(windows)]
    overall = max([status(issues)] + [case["status"] for case in cases], key=ORDER.index)
    return dict(scenario="volley", status=overall, issues=issues, cases=cases)


def plain(path):
    info = path.lstat()
    if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
        raise ValueError("linked lab path")
    return path


def strict(pairs):
    d = dict(pairs)
    if len(d) != len(pairs):
        raise ValueError("duplicate JSON keys")
    return d


def read_archive(root, launcher_exit=None):
    logs, errors, run = {}, [], None
    try:
        for path in (*reversed(root.parents), root):
            plain(path)
        run = json.loads(plain(root / "run.json").read_text(encoding="utf-8-sig"), object_pairs_hook=strict)
    except (ValueError, OSError) as exc:
        return analyze(None, {}, launcher_exit, [str(exc)])
    for role in ROLES:
        logs[role] = []
        try:
            with plain(root / (role + ".events.ndjson")).open(encoding="utf-8-sig") as stream:
                for line in stream:
                    logs[role].append(json.loads(line, object_pairs_hook=strict))
        except (ValueError, OSError) as exc:
            errors.append(f"{role}: incomplete evidence: {exc}")
    return analyze(run, logs, launcher_exit, errors)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", required=True, type=Path)
    parser.add_argument("--launcher-exit", type=int)
    args = parser.parse_args()
    root = args.run_dir.absolute()
    if ".." in root.parts:
        parser.error("no parent traversal")
    result = read_archive(root, args.launcher_exit)
    heading = "# volley: " + result["status"]
    report = [heading, "", "STRICT / per-trigger renderer evidence, not desktop pixels."]
    for part in [result] + result["cases"]:
        if "caseId" in part:
            report.append(f"## {part['caseId']}: {part['status']} ({part['owner']} -> {part['observer']})")
        for level, notes in part["issues"].items():
            report.extend(f"- {level}: {msg}" for msg in notes)
    try:
        for path in (*reversed(root.parents), root):
            plain(path)
        for suffix, data in (("summary.json", json.dumps(result, indent=2)), ("report.md", "\n".join(report))):
            with (root / ("volley_" + suffix)).open("x", encoding="utf-8") as stream:
                stream.write(data + "\n")
    except (ValueError, OSError) as exc:
        print("Report write failed:", exc)
        return 3
    print(heading)
    return EXIT[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
