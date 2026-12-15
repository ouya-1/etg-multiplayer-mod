#!/usr/bin/env python3
"""Grade native paired ground pickups; do not infer a pass from process exits."""
import argparse
from collections import Counter, defaultdict
import json
import math
from pathlib import Path
import re
import stat

DEFAULT_IDS = [67, 68, 73, 120, 78]
DEFAULT_KIND = {67: ("key", 1), 68: ("coin", 1), 73: ("heart", 0.5), 120: ("armor", 1), 78: ("ammo", 0)}
ROLES = ("host", "client")
CASE_EVENTS = ("case_begin", "pickup_bound", "pickup_attempt", "pickup_observed", "pickup_cleanup", "case_end")
ERRORS = {"unity_error", "bepinex_error"}
LEVEL = {"GREEN": 0, "YELLOW": 1, "RED": 2}
EXIT = {"GREEN": 0, "YELLOW": 2, "RED": 1}


def roster(text):
    fields = text.split(",")
    if not 1 <= len(fields) <= 64 or any(not re.fullmatch(r"0|[1-9][0-9]{0,9}", x) for x in fields):
        raise argparse.ArgumentTypeError("Expected 1–64 comma-separated PickupObjectIds.")
    values = list(map(int, fields))
    if max(values) > 2147483647 or len(set(values)) != len(values):
        raise argparse.ArgumentTypeError("IDs must be distinct nonnegative Int32 values.")
    return values


def phases(ids):
    for index, pickup in enumerate(ids):
        for phase in ("host", "client", "full-host", "full-client") if pickup in (73, 78) else ROLES:
            yield index, pickup, phase, f"pickup_{pickup}_{phase}"


def level(issues):
    return max((issue["status"] for issue in issues), key=LEVEL.get, default="GREEN")


def finding(issues, status, text):
    issues.append({"status": status, "detail": text})


def number(value):
    return type(value) in (int, float) and abs(value) <= 1e12 and math.isfinite(value)


def same(a, b):
    return number(a) and number(b) and abs(a - b) < 0.001


def integer(value, minimum, maximum=2**32 - 1):
    return type(value) is int and minimum <= value <= maximum


def diag(row):
    payload = row["payload"]
    return str(payload.get("message", payload.get("detail", row["type"])))[:240]


def row_error(row):
    return row["type"] in ERRORS or (row["type"] == "driver_milestone"
        and row["payload"].get("stage") in ("scenario_failed", "driver_error"))


def isolated_headless_noise(row, early, after):
    if row["type"] not in ERRORS:
        return False
    p = row["payload"]
    msg, stack = p.get("message"), p.get("stack", "")
    if not isinstance(msg, str) or not isinstance(stack, str) or p.get("level", "Error") != "Error":
        return False
    if re.search(r"(EtgLabDriver\.Pickup|RuntimeDiffProbe\.(Pickup|Coin)|EtgMultiplayer\.\S*(Pickup|Coin|Heart|Ammo))", stack):
        return False
    msg = msg.strip()
    if after:
        return msg == "DELETING CURRENT MID GAME SAVE"
    if not early:
        return False
    if msg in {"DOING STARTUP SEED DATA", "Not able to determine the direction of a wall mimic!"} \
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
        r"but was x86 architecture\. You must recompile your plugin for x64 architecture\.", msg
    ))


def validate_log(raw, role, issues, headless, filtered):
    rows = []
    last = 0
    starting, ending = True, False
    for line, row in enumerate(raw, 1):
        if not isinstance(row, dict) or row.get("role") != role or not isinstance(row.get("type"), str) or not (
            isinstance(row.get("payload"), dict) and integer(row.get("seq"), 1, 2**63-1)
        ):
            finding(issues, "YELLOW", f"{role}: invalid event row {line}.")
            continue
        if row["seq"] != last + 1:
            finding(issues, "YELLOW", f"{role}: non-contiguous sequence at event row {line}.")
        last = row["seq"]
        rows.append(row)
        if row["type"] == "case_begin":
            starting = False
        if row["type"] == "driver_milestone" and row["payload"].get("stage") == "scenario_done":
            ending = True
        if row_error(row):
            if headless and isolated_headless_noise(row, starting, ending):
                report = filtered[role]
                report["count"] += 1
                if len(report["samples"]) < 6:
                    report["samples"].append({"seq": last, "message": diag(row)})
            else:
                finding(issues, "RED", f"{role} seq={last}: {diag(row)}")
        if row["type"] in ("probe_overflow", "probe_drop", "probe_warn", "pickup_incomplete"):
            finding(issues, "YELLOW", f"{role} seq={last}: {diag(row)}")
        hook = str(row["payload"].get("hook", ""))
        if row["type"] == "probe_hook_warn" and (hook.startswith("pickup") or hook in ("event_queue", "flush_error")):
            finding(issues, "YELLOW", f"{role} seq={last}: incomplete probe evidence ({hook}): {diag(row)}")
    for expected in ("probe_awake", "pickup_probe_ready"):
        if sum(r["type"] == expected for r in rows) != 1:
            finding(issues, "YELLOW", f"{role}: missing or duplicate {expected}.")
    if sum(r["type"] == "driver_milestone" and r["payload"].get("stage") == "scenario_done"
           and r["payload"].get("detail") == "pickup_sweep" for r in rows) != 1:
        finding(issues, "YELLOW", f"{role}: missing unique finished pickup-sweep milestone.")
    return rows


def assess_case(index, pickup, phase, case_id, logs, by_case, evidence, used):
    issues = []
    red = lambda m: finding(issues, "RED", m)
    missing = lambda m: finding(issues, "YELLOW", m)
    full = phase.startswith("full-")
    actor = phase.removeprefix("full-")
    out = {"caseId": case_id, "pickupObjectId": pickup, "phase": phase, "status": "YELLOW",
           "issues": issues, "witness": {}}

    def finish():
        out["status"] = level(issues)
        return out

    records = {}
    for role in ROLES:
        chosen = {}
        for event in CASE_EVENTS:
            seen = by_case[role].get((case_id, event), [])
            if event == "pickup_attempt" and role != actor:
                if seen:
                    red(f"{role} attempted pickup while not designated actor.")
                continue
            if not seen:
                missing(f"{role}: no {event}.")
                continue
            if len(seen) != 1:
                red(f"{role}: duplicate {event}.")
            row = seen[0]
            pl = row["payload"]
            if (pl.get("caseId"), pl.get("index"), pl.get("pickupObjectId"), pl.get("phase"), pl.get("actor")) != (
                case_id, index, pickup, phase, actor
            ) or type(pl.get("index")) is not int or type(pl.get("pickupObjectId")) is not int:
                red(f"{role}: wrong case identity at {event}.")
            if row.get("floor") != 1 or not isinstance(row.get("room"), str) or not row["room"]:
                missing(f"{role}: no floor-1 room witness at {event}.")
            chosen[event] = row
        if any(a["seq"] >= b["seq"] for a, b in zip(list(chosen.values()), list(chosen.values())[1:])):
            red(f"{role}: case event order inverted.")
        if len({r.get("room") for r in chosen.values() if isinstance(r.get("room"), str)}) > 1:
            red(f"{role}: case changed room.")
        if "case_end" in chosen:
            case_status = chosen["case_end"]["payload"].get("status")
            if case_status is None:
                missing(f"{role}: case_end without status.")
            elif case_status != "ok":
                red(f"{role}: Driver reported failed case.")
        if chosen.get("pickup_cleanup", {}).get("payload", {}).get("clean") is False:
            red(f"{role}: remaining case-owned pickup/debris.")
        records[role] = chosen
        out["witness"][role] = {k: v["seq"] for k, v in chosen.items()}

    if any("pickup_bound" not in records[r] for r in ROLES):
        return finish()

    binds = {r: records[r]["pickup_bound"]["payload"] for r in ROLES}
    h, c = binds["host"], binds["client"]
    kind, ownership, domain = (h.get(k) for k in ("kind", "ownership", "domain"))
    hid, cid, target, slot = (h.get(k) for k in ("hostNetId", "clientNetId", "targetNetId", "actorSlot"))
    common = ("kind", "ownership", "domain", "hostNetId", "clientNetId", "targetNetId", "actorSlot")
    if any(c.get(k) != h.get(k) for k in common):
        red("Host/client binding mismatch.")
    personal = kind in ("heart", "armor", "ammo")
    if kind not in ("key", "coin", "heart", "armor", "ammo") or ownership != ("personal" if personal else "shared") \
            or domain != ("coin" if kind == "coin" else "pickup"):
        red("Unexpected pickup class or ownership policy.")
        return finish()
    if not all(integer(k, 1, 2**31 - 1 if domain == "pickup" else 2**32 - 1) for k in (hid, cid, target)):
        missing("Positive network identities not supplied on both roles.")
        return finish()
    if (hid != cid) != personal or target != (hid if actor == "host" else cid) or not (
        integer(slot, 0, 0) if actor == "host" else integer(slot, 1, 254)
    ):
        red("Wrong acting network ID or assigned slot.")
        return finish()
    if records["host"]["pickup_bound"].get("room") != records["client"]["pickup_bound"].get("room"):
        red("Paired pickup bindings are not in the same room.")
    if not same(h.get("amount"), c.get("amount")) or (pickup in DEFAULT_KIND and (
        kind != DEFAULT_KIND[pickup][0] or not same(h.get("amount"), DEFAULT_KIND[pickup][1])
    )):
        red("Pickup definition differs between roles or from the default catalog.")
    out["witness"].update({"domain": domain, "ownership": ownership, "hostNetId": hid,
                           "clientNetId": cid, "targetNetId": target, "actorSlot": slot})
    for net_id in {hid, cid}:
        ident = (domain, net_id)
        if ident in used:
            red(f"Network ID {ident} reused across cases.")
        used.add(ident)

    observed_contact = False
    for role in ROLES:
        b, r = binds[role], records[role]
        net_id = hid if role == "host" else cid
        object_id = b.get("objectId")
        valid_object = integer(object_id, -2147483648, 2147483647) and object_id != 0
        if b.get("netId") != net_id or not valid_object:
            red(f"{role}: wrong local object identity.")
        if b.get("visible") is not True:
            missing(f"{role}: no visible grounded replica.")
        for event in ("pickup_attempt", "pickup_observed", "pickup_cleanup"):
            if event not in r:
                continue
            pl = r[event]["payload"]
            if any(pl.get(k) != b.get(k) for k in common + ("netId", "objectId")):
                red(f"{role}: {event} references a different pickup.")
        attempt, observed = r.get("pickup_attempt"), r.get("pickup_observed")
        if role == actor and attempt and observed and valid_object:
            contacts = [e for e in evidence[role].get(("pickup_contact", object_id), [])
                        if e["payload"].get("pickupObjectId") == pickup]
            path = "interact" if kind == "ammo" else "collision"
            found = [e for e in contacts if attempt["seq"] < e["seq"] < observed["seq"]
                     and e["payload"].get("path") == path]
            if "case_begin" in r and any(r["case_begin"]["seq"] < e["seq"] <= attempt["seq"] for e in contacts):
                red(f"{role}: native contact occurred before its authorized case attempt.")
            observed_contact = bool(found)
            out["witness"][role]["pickup_contact"] = [e["seq"] for e in found]
            if not found:
                missing(f"{role}: no in-case native {path} for this actual local object.")
            elif observed["payload"].get("contact") is not True:
                red(f"{role}: Driver and native probe disagree on contact.")
        elif role != actor and "case_begin" in r and "pickup_observed" in r and valid_object:
            if observed["payload"].get("contact") is True or any(
                   r["case_begin"]["seq"] < e["seq"] < r["pickup_observed"]["seq"]
                   for e in evidence[role].get(("pickup_contact", object_id), [])):
                red(f"{role}: non-actor contacted its case pickup.")

    for role in ROLES:
        b, r = binds[role], records[role]
        local_id = hid if role == "host" else cid
        before, cap, amount = (b.get(k) for k in ("before", "capacity", "amount"))
        obs = r.get("pickup_observed", {}).get("payload", {})
        cleanup = r.get("pickup_cleanup", {}).get("payload", {})
        value, last = obs.get("value"), cleanup.get("value")
        if not all(number(v) for v in (before, amount, value, last)):
            missing(f"{role}: incomplete finite resource counters before/after/cleanup.")
        else:
            delta = 0 if full or (role != actor and personal) else cap - before if kind == "ammo" and number(cap) else amount
            if kind in ("heart", "ammo") and role == actor:
                if not number(cap) or cap <= 0 or (full and not same(before, cap)) or (
                    not full and not (0 < before < cap and (kind == "ammo" or same(cap - before, amount)))
                ):
                    red(f"{role}: invalid full-capacity/deficit fixture.")
            if not same(last, value):
                red(f"{role}: resource changed again during cleanup ({value} → {last}).")
            if not same(value - before, delta):
                if full or observed_contact or not same(value, before) or obs.get("retired") is True:
                    red(f"{role}: resource delta {value - before:g}; expected {delta:g}.")
                else:
                    missing(f"{role}: no credited resource; native contact was not witnessed.")
        if obs:
            for name in ("contact", "presentBefore", "visible", "alive", "retired", "changed", "lostView"):
                if type(obs.get(name)) is not bool:
                    missing(f"{role}: missing {name} observation.")
            if obs.get("presentBefore") is not True:
                red(f"{role}: pickup lost before interaction.")
            if full:
                if obs.get("retired") is True or obs.get("visible") is False or obs.get("alive") is False \
                        or obs.get("changed") is True or obs.get("lostView") is True:
                    red(f"{role}: full-capacity attempt consumed, hid or mutated the pickup/resource.")
            else:
                expect_live = personal and local_id != target
                if obs.get("retired") is False and observed_contact:
                    red(f"{role}: acting pickup ID not retired after native interaction.")
                elif obs.get("retired") is not True:
                    missing(f"{role}: no verified retirement before cleanup.")
                if any(obs.get(k) is not expect_live for k in ("visible", "alive")):
                    if observed_contact or expect_live or obs.get("retired") is True:
                        red(f"{role}: wrong local visibility/lifetime before cleanup.")
                    else:
                        missing(f"{role}: local disappearance not verified.")
        if personal and role != actor and (obs.get("lostView") is True or obs.get("changed") is True):
            red(f"{role}: personal sibling disappeared or credited the non-actor during the case.")
        if full and kind == "heart":
            stocks = [p.get("heartStock") for p in (b, obs, cleanup)]
            if not all(integer(x, 0) for x in stocks):
                missing(f"{role}: no complete heart dispenser stock witness.")
            elif len(set(stocks)) != 1:
                red(f"{role}: full-heart interaction changed dispenser stock.")
        if cleanup.get("clean") is not True or cleanup.get("removalSeen") is not True:
            missing(f"{role}: no affirmative cleanup/removal acknowledgement.")

    expected_tokens = Counter()
    if not full:
        expected_tokens[(target, slot)] += 1
    if personal:
        for net_id in {hid, cid} - ({target} if not full else set()):
            expected_tokens[(net_id, 255)] += 1
    witness_type = {"host": "pickup_commit", "client": "pickup_remove"}
    for role in ROLES:
        if role == "client" and domain == "coin":
            continue
        evidence_rows = [r for net_id in {hid, cid} for r in evidence[role].get(
            (witness_type[role], domain if role == "host" else "pickup", net_id), [])]
        actual = Counter()
        for row in evidence_rows:
            p = row["payload"]
            s = p.get("slot")
            if not integer(s, 0, 255):
                missing(f"{role}: unresolved slot at seq={row['seq']}.")
                continue
            actual[(p["netId"], s)] += 1
            start = records[role].get("pickup_bound")
            end = records[role].get("pickup_observed") if s != 255 else records[role].get("pickup_cleanup")
            if start and end and not start["seq"] < row["seq"] < end["seq"]:
                red(f"{role}: authority transition outside its case window at seq={row['seq']}.")
            if s == 255 and records[role].get("pickup_observed") and row["seq"] <= records[role]["pickup_observed"]["seq"]:
                red(f"{role}: cleanup masked an unobserved result at seq={row['seq']}.")
            contacts = out["witness"][role].get("pickup_contact", [])
            if s != 255 and role == actor and contacts and row["seq"] <= min(contacts):
                red(f"{role}: actual award happened before the recorded native contact.")
            if domain == "coin" and not integer(p.get("commitSeq"), 1, 2**64 - 1):
                missing("Coin terminal lacks a positive income commit sequence.")
        out["witness"][role][witness_type[role]] = sorted(r["seq"] for r in evidence_rows)
        for k, n in (actual - expected_tokens).items():
            red(f"{role}: duplicate/unexpected {witness_type[role]} {k}, count={n}.")
        for k in (expected_tokens - actual):
            missing(f"{role}: no accepted {witness_type[role]} {k}.")
    return finish()


def analyze(ids, run, raw, launcher_exit=None, input_issues=()):
    issues = list(input_issues)
    if not isinstance(run, dict):
        run = {}
    manifest = run.get("pickupIds")
    if run.get("scenario") != "pickup_sweep" or not isinstance(manifest, list) or manifest != ids or any(
        type(x) is not int for x in manifest
    ):
        finding(issues, "YELLOW", "Missing or mismatched run.json scenario/ordered roster.")
    if launcher_exit not in (None, 0) or run.get("runnerError"):
        finding(issues, "YELLOW", f"Launcher did not prove a clean dual run: {run.get('runnerError') or launcher_exit}.")
    if not integer(run.get("residualEtgCount"), 0, 0):
        finding(issues, "RED" if integer(run.get("residualEtgCount"), 1) else "YELLOW",
                "Residual EtG count was nonzero or unavailable.")
    for role in ROLES:
        roles = run.get("roles")
        record = roles.get(role) if isinstance(roles, dict) else None
        if not isinstance(record, dict) or not integer(record.get("exitCode"), 0, 0):
            finding(issues, "YELLOW", f"{role}: no successful process exit.")
    logs, by_case, evidence = {}, {}, {}
    filtered = {role: {"count": 0, "samples": []} for role in ROLES}
    plan = list(phases(ids))
    valid_cases = {case_id: i for i, (_, _, _, case_id) in enumerate(plan)}
    for role in ROLES:
        logs[role] = validate_log(raw.get(role, []), role, issues, run.get("mode") == "headless", filtered)
        by_case[role] = defaultdict(list)
        evidence[role] = defaultdict(list)
        last_case = -1
        open_case = None
        for r in logs[role]:
            p = r["payload"]
            event = r["type"]
            case_id = p.get("caseId")
            if event in CASE_EVENTS:
                if not isinstance(case_id, str) or case_id not in valid_cases:
                    finding(issues, "RED", f"{role}: unexplained case event at seq={r['seq']}.")
                    continue
                by_case[role][(case_id, event)].append(r)
                if event == "case_begin":
                    i = valid_cases[case_id]
                    if i <= last_case or open_case is not None:
                        finding(issues, "RED", f"{role}: reordered or overlapping case {case_id}.")
                    last_case, open_case = i, case_id
                elif event == "case_end" and open_case == case_id:
                    open_case = None
                elif open_case != case_id:
                    finding(issues, "RED", f"{role}: event outside active case at seq={r['seq']}.")
            elif event == "driver_milestone" and p.get("stage") == "scenario_done":
                if open_case is not None:
                    finding(issues, "YELLOW", f"{role}: scenario ended with case {open_case} open.")
                elif last_case + 1 != len(plan):
                    finding(issues, "YELLOW", f"{role}: scenario ended before the full ordered roster.")
            elif event == "pickup_contact" and type(p.get("objectId")) is int:
                evidence[role][(event, p["objectId"])].append(r)
            elif event in ("pickup_commit", "pickup_remove") and integer(p.get("netId"), 1):
                d = p.get("domain") if event == "pickup_commit" else "pickup"
                if d in ("pickup", "coin"):
                    evidence[role][(event, d, p["netId"])].append(r)
    used = set()
    cases = [assess_case(*case, logs, by_case, evidence, used) for case in plan]
    status = max([level(issues)] + [x["status"] for x in cases], key=LEVEL.get)
    return {"scenario": "pickup_sweep", "status": status, "pickupIds": ids,
            "phaseCounts": {k: sum(r["status"] == k for r in cases) for k in LEVEL},
            "issues": issues, "cases": cases, "filteredHeadlessDiagnostics": filtered}


def safe(path):
    if path.exists() or path.is_symlink():
        if getattr(path.lstat(), "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT or path.is_symlink():
            raise ValueError(f"Reparse/symlink path is not allowed: {path}")
    return path


def strict_json(text):
    def bad_constant(value):
        raise ValueError(f"Non-finite JSON number: {value}")
    def unique_pairs(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError(f"Duplicate JSON field: {key}")
            result[key] = value
        return result
    return json.loads(text, parse_constant=bad_constant, object_pairs_hook=unique_pairs)


def read_inputs(run_dir):
    issues, raw = [], {}
    try:
        run = strict_json(safe(run_dir / "run.json").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError, UnicodeError) as exc:
        run = {}
        finding(issues, "YELLOW", f"run.json unavailable or invalid: {exc}")
    for role in ROLES:
        source = run_dir / f"{role}.events.ndjson"
        raw[role] = []
        try:
            with safe(source).open(encoding="utf-8-sig") as stream:
                for line_no, line in enumerate(stream, 1):
                    try:
                        raw[role].append(strict_json(line))
                    except (ValueError, UnicodeError):
                        finding(issues, "YELLOW", f"{source.name}: invalid JSON at line {line_no}.")
        except (OSError, UnicodeError, ValueError) as exc:
            finding(issues, "YELLOW", f"{source.name} unavailable: {exc}")
    return run, raw, issues


def report(summary):
    counts = ", ".join(f"{key}={value}" for key, value in summary["phaseCounts"].items())
    out = [f"# Pickup sweep: {summary['status']}", "", f"Phases: {counts}.",
           "", "Shared keys/casings: both role views retire. Personal consumables: only the acting network ID "
           "is awarded; the other role's own visible sibling is retained until explicit lab cleanup.",
           "", "Visibility is active-object/renderer evidence, not a visual or audio acceptance test.", "",
           "Known headless startup/shutdown diagnostics (retained in JSON): " + ", ".join(
               f"{r}={summary['filteredHeadlessDiagnostics'][r]['count']}" for r in ROLES) + ".", ""]
    for issue in summary["issues"]:
        out.append(f"- {issue['status']}: {issue['detail'].replace(chr(10), ' ')}")
    out.append("")
    for case in summary["cases"]:
        out.append(f"- **{case['caseId']}**: {case['status']}")
        for issue in case["issues"]:
            out.append(f"  - {issue['status']}: {issue['detail'].replace(chr(10), ' ')}")
    return "\n".join(out) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", type=Path, required=True)
    parser.add_argument("--ids", type=roster)
    parser.add_argument("--launcher-exit", type=int)
    args = parser.parse_args()
    try:
        run_dir = args.run_dir.absolute()
        for path in reversed([run_dir, *run_dir.parents]):
            safe(path)
        if not run_dir.is_dir():
            raise ValueError("Expected an existing run directory.")
        run, raw, issues = read_inputs(run_dir)
        ids = args.ids
        if ids is None:
            try:
                manifest_ids = run.get("pickupIds") if isinstance(run, dict) else None
                ids = roster(",".join(str(x) for x in manifest_ids)) if isinstance(manifest_ids, list) else DEFAULT_IDS
            except argparse.ArgumentTypeError:
                ids = DEFAULT_IDS
        summary = analyze(ids, run, raw, args.launcher_exit, issues)
        safe(run_dir / "pickup_sweep_summary.json").write_text(
            json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        safe(run_dir / "pickup_sweep_report.md").write_text(report(summary), encoding="utf-8")
    except (OSError, ValueError, UnicodeError) as exc:
        print(f"YELLOW: {exc}")
        return 2
    print(f"{summary['status']}: {summary['phaseCounts']}")
    return EXIT[summary["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
