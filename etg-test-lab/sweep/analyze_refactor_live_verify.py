"""Grade a single fresh refactor duo: PASS=0, observed FAIL=1, missing proof INVALID=2."""
import argparse
import importlib.util
import json
import math
from pathlib import Path
import re
import stat

# The launcher uses -I -S. Load only the checkout's comparator, never code from a run.
_spec = importlib.util.spec_from_file_location("compare_run", Path(__file__).resolve().parents[1] / "compare/compare_run.py")
compare = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(compare)

SCENARIO = "refactor_live_verify"
ROLES = ("host", "client")
EVENTS = {
    "deploy_hooks": ["deploy_hooks"],
    "lifecycle_revive": ["life_down", "life_rescuing", "life_alive"],
    "map_teleport_dwell": ["map_pad", "map_request", "map_arrived"],
    "exit_foyer_cleanup": ["foyer_before", "foyer_clean"],
}
TYPES = ["EnvTransactionCursor", "HiddenFloorEntryDwell", "MapTeleportAdmissionRules",
         "MapTeleportArrivalRules", "MapTeleportRequest", "ClientHitCallbackAckHistory"]
ERROR = re.compile(r"\bhook\s+failed\b|\bprobe_hook_warn\b|\b[\w.]*Exception\b|"
                   r"foyer restart teardown failed|map teleport (?:cancelled|check failed):", re.I)
MOD_ERROR = re.compile(r"Etg\s*Multiplayer|Etgm|Harmony|BepInEx|MOD_ERROR|\b\w*mods?\b|\b(?!XInputInterface32\b)\w+\.dll\b", re.I)
BRENT_CALLER = "FoyerAlternateGunShrineController+<Start>"
UNITY_LOG = re.compile(r"^\s*\[error\s*:\s*Unity Log\s*\]\s*", re.I)
EXIT = {"PASS": 0, "FAIL": 1, "INVALID": 2}


def safe(path):
    if path.is_symlink() or (path.exists() and getattr(path.lstat(), "st_file_attributes", 0)
                             & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0)):
        raise ValueError("redirected archive path: " + path.name)
    return path


def unique(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("duplicate JSON field")
    return result


def finite_number(raw):
    value = float(raw)
    if not math.isfinite(value):
        raise ValueError("non-finite JSON number: " + raw)
    return value


def decode(raw):
    value = json.loads(raw, object_pairs_hook=unique, parse_constant=finite_number, parse_float=finite_number)
    if not isinstance(value, dict):
        raise ValueError("expected JSON object")
    return value


def exact(data, **fields):
    return isinstance(data, dict) and all(k in data and type(data[k]) is type(v) and data[k] == v for k, v in fields.items())


def unity_noise(noise, mode, events, n, startup_end, brent_pairs):
    event = events[n]
    proven = n in brent_pairs
    p = brent_pairs.get(n, event["payload"])
    # ProbeListener omits the logger name. A BepInEx error is not Unity noise
    # unless the native Unity callback corroborates it in the same frame.
    if event["type"] == "bepinex_error" and not proven:
        twin = events.get(n + 1)
        if (set(p) != {"message"} or not exact(twin, type="unity_error", frame=event.get("frame"), floor=event.get("floor"))
                or twin["payload"].get("message") != p["message"]):
            return False
        p = twin["payload"]
    msg, stack = p.get("message"), p.get("stack", "")
    frame, floor = event.get("frame"), event.get("floor")
    if (p.get("level") != "Error" or set(p) - {"message", "stack", "level"}
            or not isinstance(msg, str) or not isinstance(stack, str) or type(frame) is not int
            or "floor" not in event or type(floor) not in (type(None), int, str)
            or (proven and stack and BRENT_CALLER not in stack)
            or ERROR.search(msg + "\n" + stack) or MOD_ERROR.search(msg + "\n" + stack)):
        return False
    early = (n <= startup_end and floor in (None, -1, 0) and (0 <= frame <= 60 or n <= 35))
    return noise.filtered(mode, dict(compare.event_ref(event), floor=floor, frame=frame), msg, early or proven, stack)


def analyze(root, expected=None, launcher_exit=None):
    invalid, failed, proof = [], [], {}
    noise = compare.Noise()
    result = {"scenario": SCENARIO, "caseId": expected, "issues": {"FAIL": failed, "INVALID": invalid}, "roles": proof}

    def read(name):
        try:
            return decode(safe(root / name).read_text(encoding="utf-8-sig"))
        except (OSError, ValueError, RecursionError) as exc:
            invalid.append(f"{name}: {exc}")
            return {}

    run = read("run.json")
    if invalid:  # Without a mode, ordinary startup noise would be misreported as FAIL.
        return dict(result, verdict="INVALID", filteredNoiseCount=0)
    case = run.get("refactorCase")
    if not isinstance(case, str) or case not in EVENTS or (expected and case != expected):
        invalid.append("missing or unexpected refactorCase")
        case = expected
    result.update(caseId=case, mode=run.get("mode"), seed=run.get("seed"), elapsedSec=run.get("elapsedSec"))
    if (launcher_exit not in (None, 0) or run.get("scenario") != SCENARIO or run.get("runnerError", True)
            or run.get("mode") not in ("desktop", "headless") or type(run.get("seed")) is not int
            or run["seed"] <= 0 or not exact(run, residualEtgCount=0)):
        invalid.append("unclean or incomplete run manifest/launcher")
    elapsed = run.get("elapsedSec")
    # Retain the historical fallback only for standalone re-analysis of old archives.
    timeout = run.get("timeoutSec", 180 if launcher_exit is None else None)
    result["timeoutSec"] = run.get("timeoutSec")
    if type(elapsed) not in (int, float) or not math.isfinite(elapsed) or elapsed <= 0:
        invalid.append("missing or invalid duration")
    elif type(timeout) not in (int, float) or not math.isfinite(timeout) or timeout <= 0:
        invalid.append("invalid timeoutSec")
    elif elapsed > timeout:
        failed.append(f"duo elapsed {elapsed}s (budget {timeout}s)")
    processes = run.get("roles")
    for role in ROLES:
        proc = processes.get(role) if isinstance(processes, dict) else None
        if not exact(proc, exitCode=0, eventsFile=role + ".events.ndjson", logFile=role + ".BepInEx.log"):
            invalid.append(f"{role}: invalid process receipt")
        if not exact(read(role + ".driver.json"), role=role, stage="scenario_done", detail=SCENARIO, ready=role == "host"):
            invalid.append(f"{role}: missing completed driver state")
        for suffix in ("BepInEx.log", "unity.log"):
            name = role + "." + suffix
            try:
                with safe(root / name).open(encoding="utf-8-sig") as stream:
                    content, startup = False, True
                    for n, line in enumerate(stream, 1):
                        content |= bool(line.strip())
                        if compare.STARTUP_END.search(line):
                            startup = False
                        match = ERROR.search(line)
                        if suffix == "BepInEx.log" and not match and UNITY_LOG.match(line) and not MOD_ERROR.search(line):
                            ref = {"role": role, "type": "bepinex_log_error", "line": n}
                            if noise.filtered(run.get("mode"), ref, UNITY_LOG.sub("", line), startup and n <= 120):
                                continue
                        if match or (suffix == "BepInEx.log" and compare.BEP_ERROR.match(line)):
                            failed.append(f"{name}:{n}: {match.group() if match else line.strip()[:160]}")
                            break
                    if not content:
                        invalid.append(name + ": empty")
            except (ValueError, OSError) as exc:
                invalid.append(f"{name}: {exc}")

        data = proof[role] = {}
        steps = []
        errors, startup_end = {}, math.inf
        brent_callers = {}
        order = ["case_begin", *EVENTS.get(case, []), "case_end"]
        if case == "map_teleport_dwell" and role == "host":
            order.remove("map_request")
        name = role + ".events.ndjson"
        try:
            with safe(root / name).open(encoding="utf-8-sig") as stream:
                for n, line in enumerate(stream, 1):
                    try:
                        row = decode(line)
                    except (ValueError, RecursionError):
                        invalid.append(f"{name}:{n}: invalid JSON")
                        return dict(result, verdict="INVALID", filteredNoiseCount=noise.count)
                    t, p = row.get("type"), row.get("payload")
                    if not exact(row, role=role, seq=n) or not isinstance(t, str) or not isinstance(p, dict):
                        invalid.append(f"{name}:{n}: role, sequence or payload")
                        continue
                    if t in ("unity_error", "bepinex_error"):
                        errors[n] = row
                    elif (t == "foyer_brent" and case == "exit_foyer_cleanup"
                          and "foyer_before" in data and "foyer_clean" not in data):
                        caller = p.get("caller")
                        if (exact(row, floor=0) and exact(p, caseId=case, floor=0)
                                and type(row.get("frame")) is int and isinstance(caller, str)
                                and BRENT_CALLER in caller and not MOD_ERROR.search(caller)):
                            brent_callers[n] = row["frame"]
                    if t in ("probe_hook_warn", "product_error", "harmony_error", "mod_error"):
                        failed.append(f"{name}:{n}: {t}: {str(p)[:160]}")
                    if t in ("probe_drop", "probe_overflow", "probe_warn"):
                        invalid.append(f"{name}:{n}: {t}")
                    if t == "probe_awake":
                        steps.append(t)
                    elif t == "driver_milestone":
                        stage = p.get("stage")
                        if stage in ("lobby_synced", "floor1_loaded"):
                            startup_end = min(startup_end, n)
                        if stage in ("driver_error", "scenario_failed", "refactor_incomplete"):
                            invalid.append(f"{role}: {stage}: {p.get('detail')}")
                        if stage in ("driver_started", "scenario_done") and p.get("detail") != SCENARIO:
                            invalid.append(f"{role}: wrong scenario at {stage}")
                        if stage == "refactor_ready" and p.get("detail") != case:
                            invalid.append(f"{role}: case selection mismatch")
                        if stage in ("driver_started", "lobby_synced", "floor1_loaded", "refactor_ready", "scenario_done",
                                     "refactor_damage", "refactor_restart"):
                            steps.append(stage)
                    elif t in ("case_begin", "case_end") or any(t in events for events in EVENTS.values()):
                        steps.append(t)
                        floor = 0 if case == "exit_foyer_cleanup" and t in ("foyer_clean", "case_end") else 1
                        if not exact(row, floor=floor) or not exact(p, caseId=case, floor=floor):
                            invalid.append(f"{role}: {t} floor or case mismatch")
                        data[t] = p
                        if t == "case_end" and p.get("status") != "ok":
                            (failed if p.get("status") == "error" else invalid).append(
                                f"{role}: {p.get('status')}: {p.get('detail')}")
        except (ValueError, OSError) as exc:
            invalid.append(f"{name}: {exc}")

        # One probe certifies only its immediate BepInEx/Unity neighbors. Both
        # callbacks must pass the same Unity payload checks, including the stack.
        brent_pairs = {}
        for n, frame in brent_callers.items():
            bep, unity = errors.get(n - 1), errors.get(n + 1)
            if (exact(bep, type="bepinex_error", floor=0) and bep["payload"] == {"message": compare.BRENT}
                    and type(bep.get("frame")) is int and abs(bep["frame"] - frame) <= 2
                    and exact(unity, type="unity_error", floor=0, frame=bep["frame"])
                    and unity["payload"].get("message") == compare.BRENT):
                brent_pairs[n - 1] = brent_pairs[n + 1] = unity["payload"]

        for n, event in errors.items():
            if not unity_noise(noise, run.get("mode"), errors, n, startup_end, brent_pairs):
                failed.append(f"{name}:{n}: {event['type']}: {str(event['payload'])[:160]}")

        if role == "host" and case == "lifecycle_revive":
            order.insert(1, "refactor_damage")
        if role == "host" and case == "exit_foyer_cleanup":
            order.insert(2, "refactor_restart")
        if (set(steps[:2]) != {"driver_started", "probe_awake"} or
                steps[2:] != ["lobby_synced", "floor1_loaded", "refactor_ready", *order, "scenario_done"]):
            invalid.append(f"{role}: incomplete, duplicate or unordered milestones: {steps[:20]}")

        def check(kind, **values):
            p = data.get(kind, {})
            for key, value in values.items():
                actual = p.get(key)
                if actual is None or type(actual) is not type(value):
                    invalid.append(f"{role}: {kind}.{key} missing or malformed")
                elif actual != value:
                    failed.append(f"{role}: {kind}.{key} expected {value!r}, got {actual!r}")

        def minimum(kind, key, limit=1):
            value = data.get(kind, {}).get(key)
            if type(value) is not int:
                invalid.append(f"{role}: {kind}.{key} missing or malformed")
            elif value < limit:
                failed.append(f"{role}: {kind}.{key}={value} < {limit}")

        begin = data.get("case_begin", {})
        receipt = begin.get("receipt")
        if not isinstance(receipt, str) or not re.fullmatch(r"tt_castle\|1\|[1-9]\d*\|-?\d+\|[1-9]\d*\|[1-9]\d*", receipt):
            invalid.append(f"{role}: missing F1 epoch/layout/binding")
        if not re.fullmatch(r"-?\d+\|-?\d+", str(begin.get("origin"))):
            invalid.append(f"{role}: missing entrance cell")
        if case == "deploy_hooks":
            check("deploy_hooks", plugin="EtgMultiplayer.EtgMultiplayerPlugin", guid="com.local.etg.multiplayer",
                  version="0.411.0", wire=255, compat=411, types=TYPES)
            minimum("deploy_hooks", "ownedMethods")
        elif case == "lifecycle_revive":
            check("life_down", death=1, phase=1, localDowned=role == "host")
            check("life_rescuing", death=1, rescuer=1)
            check("life_alive", death=1, revivedDeaths=1, reviveFloor=1, phase=0, peerPhase=0, localPhase=0)
            hp = data.get("life_alive", {}).get("health")
            if type(hp) not in (float, int) or not math.isfinite(hp):
                invalid.append(f"{role}: invalid health")
            elif hp <= 0:
                failed.append(f"{role}: no health after rescue")
        elif case == "map_teleport_dwell":
            target = data.get("map_pad", {}).get("target")
            if not isinstance(target, str) or not re.fullmatch(r"-?\d+\|-?\d+", target):
                invalid.append(f"{role}: missing pad cell")
            elif target == begin.get("origin"):
                failed.append(f"{role}: map pad must be outside the entrance")
            check("map_pad", revealed=True, activated=True, icon=True, teleportersActive=True, clear=True,
                  sealed=False, enemies=0, combat=False, mapBlocked=False,
                  canLeave=True, canEnter=True, admitted=True, dwellIdle=True)
            controller = data.get("map_pad", {}).get("controller")
            if type(controller) is not int or not controller:
                invalid.append(f"{role}: missing native teleporter instance")
            check("map_arrived", target=target, local=target, peer=target, dwellIdle=True)
            minimum("map_arrived", "stableMs", 1000)
            if role == "host":
                minimum("map_arrived", "grants")
            else:
                check("map_request", target=target)
                minimum("map_request", "txn")
                minimum("map_arrived", "requests")
                check("map_arrived", grants=1, executed=1)
        elif case == "exit_foyer_cleanup":
            check("foyer_before", sequence=0)
            minimum("foyer_before", "epoch")
            if isinstance(receipt, str) and len(receipt.split("|")) == 6:
                if str(data.get("foyer_before", {}).get("epoch")) != receipt.split("|")[2]:
                    invalid.append(f"{role}: restart epoch differs from floor receipt")
            minimum("foyer_clean", "sequence")
            minimum("foyer_clean", "stableMs", 1000)
            check("foyer_clean", epoch=0, hostFloor=0, myFloor=0, members=3, foyerMask=3,
                  locked=False, session=False, descriptor=False, foyer=True, loading=False, paused=False)
            state = data.get("foyer_clean", {}).get("input")
            if not isinstance(state, str):
                invalid.append(f"{role}: foyer_clean.input missing or malformed")
            elif state not in ("AllInput", "FoyerInputOnly"):
                failed.append(f"{role}: foyer_clean.input not released: {state!r}")

    for kind, key in (("case_begin", "receipt"), ("case_begin", "origin"), ("map_pad", "target"),
                      ("foyer_before", "epoch"), ("foyer_clean", "sequence")):
        h, c = (proof[r].get(kind, {}).get(key) for r in ROLES)
        if h is not None and c is not None and h != c:
            failed.append(f"peer mismatch: {kind}.{key}")
    result["filteredNoiseCount"] = noise.count
    result["verdict"] = "FAIL" if failed else "INVALID" if invalid else "PASS"
    return result


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--run-dir", type=Path, required=True)
    ap.add_argument("--case", choices=EVENTS)
    ap.add_argument("--launcher-exit", type=int)
    ap.add_argument("--no-write", action="store_true", help="print verdict without modifying the run archive")
    args = ap.parse_args()
    root = args.run_dir.absolute()
    try:
        if ".." in root.parts:
            raise ValueError("parent traversal")
        for p in reversed([root, *root.parents]):
            safe(p)
        result = analyze(root, args.case, args.launcher_exit)
        if not args.no_write and root.is_dir():
            safe(root / (SCENARIO + "_summary.json")).write_text(
                json.dumps(result, ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    except (OSError, ValueError, RecursionError, OverflowError) as exc:
        result = dict(scenario=SCENARIO, caseId=args.case, verdict="INVALID", filteredNoiseCount=0, error=str(exc))
    print(json.dumps(result, ensure_ascii=True, allow_nan=False))
    return EXIT[result["verdict"]]


if __name__ == "__main__":
    raise SystemExit(main())
