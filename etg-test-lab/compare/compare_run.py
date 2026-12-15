"""Offline verdict over one ETG test-lab run. No packages or game required."""
import argparse
import json
import math
import os
import re
import stat
import sys
import tempfile
from pathlib import Path

SCENARIOS = ("foyer", "kickable", "quarantine", "drill", "bullat")
RESERVED = re.compile(r"(?:con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\.|$)", re.I)
BEP_ERROR = re.compile(r"^\s*\[(?:error|fatal)\s*:", re.I)
HEADLESS_VANILLA_NOISE = (
    "async loading bank id:",
    "[Steamworks.NET] SteamAPI_Init() failed",
    "XInputInterface32.dll",
    "GameManager.LoadResolutionFromOptions",
    "BraveOptionsMenuItem",
    "No mid game save found",
    "Doing startup foyer checks!",
    "Something is attempting to get a NONE save flag!",
    "INSTANTIATING AMMONOMICON ???",
    "Unable to find clip 'select_idle'",
    "Material doesn't have a float or range property '_StencilVal'",
    "SETTING GLOBAL RUN SEED TO:",
    "DOING STARTUP SEED DATA",
    "DELETING CURRENT MID GAME SAVE",
)


BRENT = "Deregistering an unregistered interactable. Talk to Brent."
STARTUP_END = re.compile(r"\b(?:lobby_synced|floor\d+_loaded)\b", re.I)


class Noise:
    """Keep a shared per-role budget across all error sinks; never infer event scope from text."""
    def __init__(self):
        self.brent = {}
        self.count = 0
        self.samples = []

    def filtered(self, mode, ref, message, early, stack=""):
        if mode != "headless":
            return False
        text = message + "\n" + stack
        role = ref["role"]
        if BRENT in text:
            if not early or message.strip() != BRENT or self.brent.get(role, 0) >= 4:
                return False
            self.brent[role] = self.brent.get(role, 0) + 1
        elif not any(token in text for token in HEADLESS_VANILLA_NOISE):
            return False
        self.count += 1
        if len(self.samples) < 10:
            self.samples.append(dict(ref, text=text.strip()[:180]))
        elif BRENT in text:
            # Prioritize scoped exceptions over common startup noise.
            for i, sample in enumerate(self.samples):
                if BRENT not in sample["text"]:
                    self.samples[i] = dict(ref, text=message.strip())
                    break
        return True


class Invalid(ValueError):
    pass


def unique_fields(items):
    result = {}
    for key, value in items:
        if key in result:
            raise Invalid("duplicate JSON key: " + key)
        result[key] = value
    return result


def strict_json(value):
    def invalid_constant(name):
        raise Invalid("non-finite JSON value: " + name)
    return json.loads(value, object_pairs_hook=unique_fields, parse_constant=invalid_constant)


def plain(path):
    info = path.lstat()
    if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
        raise Invalid("linked path: " + path.name)
    if stat.S_ISREG(info.st_mode) and info.st_nlink != 1:
        raise Invalid("multiply linked file: " + path.name)
    return info


def run_root(value):
    path = Path(os.path.abspath(value))
    for item in (*reversed(path.parents), path):
        if not stat.S_ISDIR(plain(item).st_mode):
            raise Invalid("run directory is not a plain directory")
    return path


def run_path(root, raw, output=False):
    if not isinstance(raw, str) or not raw:
        raise Invalid("missing run file path")
    if Path(raw).is_absolute():
        try:
            raw = str(Path(raw).relative_to(root))
        except ValueError:
            raise Invalid("file reference is not under run directory") from None
    parts = raw.replace("\\", "/").split("/")
    current = root
    for index, part in enumerate(parts):
        if (part in ("", ".", "..") or part[-1:] in (" ", ".")
                or any(ord(c) < 32 or c in ':*?"<>|' for c in part)
                or RESERVED.match(part)):
            raise Invalid("unsafe run file reference")
        current = current / part
        last = index == len(parts) - 1
        try:
            info = plain(current)
        except FileNotFoundError:
            if output and last:
                return current
            raise
        if last and not stat.S_ISREG(info.st_mode):
            raise Invalid("not a plain run file: " + part)
        if not last and not stat.S_ISDIR(info.st_mode):
            raise Invalid("not a plain run subdirectory: " + part)
    return current


def integer(x, minimum=None):
    return type(x) is int and (minimum is None or x >= minimum)


def text_value(value):
    return isinstance(value, str) and bool(value.strip())


def records(path, role):
    last = 0
    result = []
    with path.open(encoding="utf-8") as source:
        for n, line in enumerate(source, 1):
            try:
                j = strict_json(line)
                if not isinstance(j, dict):
                    raise Invalid("not a record")
                seq = j.get("seq")
                t = j.get("tMonoMs")
                if (j.get("role") != role or not integer(seq, last + 1)
                        or type(t) not in (int, float) or not math.isfinite(t) or t < 0
                        or not integer(j.get("frame"), -1)
                        or "floor" not in j or type(j["floor"]) not in (type(None), int, str)
                        or "room" not in j or type(j["room"]) not in (type(None), int, str)
                        or not text_value(j.get("type")) or not isinstance(j.get("payload"), dict)):
                    raise Invalid("missing or invalid record fields, role or seq")
                if j["type"] == "driver_milestone" and not text_value(j["payload"].get("stage")):
                    raise Invalid("missing milestone stage")
                last = seq
                result.append(j)
            except (ValueError, OverflowError) as error:
                raise Invalid(f"{path.name}:{n}: {error}") from None
    if not result:
        raise Invalid("empty event file for " + role)
    return result


def event_ref(event):
    return {"role": event["role"], "seq": event["seq"], "type": event["type"]}


def compare(root, requested, protected, noise=None):
    if noise is None:
        noise = Noise()
    path = run_path(root, "run.json")
    protected.add(os.path.normcase(str(path)))
    run = strict_json(path.read_text(encoding="utf-8-sig"))
    if not isinstance(run, dict):
        raise Invalid("run.json is not an object")
    if run.get("runnerError") not in (None, ""):
        raise Invalid("runner error: " + str(run["runnerError"]))
    scenario = run.get("scenario")
    if scenario not in SCENARIOS or (requested != "auto" and requested != scenario):
        raise Invalid("scenario missing, unsupported or different from requested")
    if not text_value(run.get("mode")) or not text_value(run.get("candidateDll")):
        raise Invalid("run missing mode or candidateDll")
    seed = run.get("seed")
    if not (integer(seed) or text_value(seed) or ("seed" in run and seed is None and scenario == "foyer")):
        raise Invalid("missing or invalid seed")
    if not integer(run.get("residualEtgCount"), 0) or run["residualEtgCount"] != 0:
        raise Invalid("missing or nonzero residualEtgCount")
    roles = run.get("roles")
    if isinstance(roles, list):
        mapped = {}
        for entry in roles:
            if not isinstance(entry, dict) or not text_value(entry.get("role")) or entry["role"] in mapped:
                raise Invalid("missing or duplicate role")
            mapped[entry["role"]] = entry
        roles = mapped
    if (not isinstance(roles, dict) or "host" not in roles or len(roles) < 2
            or any(not re.fullmatch(r"[A-Za-z0-9_-]+", role) for role in roles)):
        raise Invalid("host and at least one peer role required")
    events = []
    startup_end = {}
    reds = []
    seen_files = set(protected)
    failed_exit = []
    for role, entry in roles.items():
        if not isinstance(entry, dict) or not integer(entry.get("exitCode")):
            raise Invalid("missing exitCode for " + role)
        bad_exit = entry["exitCode"] != 0
        event_file = run_path(root, entry.get("eventsFile"))
        log_file = run_path(root, entry.get("logFile"))
        for p in (event_file, log_file):
            key = os.path.normcase(str(p))
            if key in seen_files:
                raise Invalid("role inputs must be separate run files")
            seen_files.add(key)
            protected.add(key)
        collection = records(event_file, role)
        if not any(e["type"] == "probe_awake" for e in collection):
            raise Invalid("missing probe_awake for " + role)
        if bad_exit and not (entry.get("forcedExit") is True and run.get("status") == "scenario_done"
                             and any(e["type"] == "driver_milestone" and e["payload"].get("stage") == "scenario_done"
                                     for e in collection)):
            failed_exit.append(role)
        events.extend(collection)
        # records() enforces increasing seq within a role. Text line numbers are unrelated.
        startup_end[role] = next((e["seq"] for e in collection if e["type"] == "driver_milestone"
                                  and e["payload"]["stage"] in ("lobby_synced", "floor1_loaded")), math.inf)
        with log_file.open(encoding="utf-8-sig") as source:
            startup = True
            for n, line in enumerate(source, 1):
                if STARTUP_END.search(line):
                    startup = False
                if BEP_ERROR.match(line) or BRENT in line:
                    ref = {"role": role, "type": "bepinex_log_error", "line": n}
                    message = re.sub(r"^\s*\[[^\]]+\]\s*", "", line, count=1)
                    if not noise.filtered(run["mode"], ref, message, startup and n <= 120):
                        reds.append(dict(ref, text=line.strip()[:180]))
    if run.get("status") == "scenario_failed":
        reds.append({"type": "scenario_failed", "source": "run.json"})
    evidence = []

    def select(kind, predicate=lambda p: True, role=None):
        return [e for e in events if e["type"] == kind and (role is None or e["role"] == role)
                and predicate(e["payload"])]

    def stage(names, role=None):
        return select("driver_milestone", lambda p: p.get("stage") in names, role)

    def require(group, message):
        if not group:
            raise Invalid(message)
        evidence.extend(event_ref(e) for e in group[:8])

    for e in events:
        p = e["payload"]
        tag = e["type"]
        if tag == "probe_hook_warn" and p.get("hook") == "flush_error":
            raise Invalid("probe event flush failed")
        if tag == "probe_hook_warn" and p.get("hook") == "event_queue" and integer(p.get("dropped"), 1):
            raise Invalid("probe event queue dropped evidence")
        msg, stack = p.get("message", ""), p.get("stack", "")
        if tag in ("unity_error", "bepinex_error") and (not isinstance(msg, str) or not isinstance(stack, str)):
            raise Invalid("malformed error event")
        red = tag in ("driver_error", "scenario_failed") or (
            tag == "driver_milestone" and p.get("stage") == "scenario_failed")
        if tag in ("unity_error", "bepinex_error"):
            early = (e["seq"] <= startup_end[e["role"]] and e["floor"] in (None, -1, 0)
                     and (0 <= e["frame"] <= 60 or e["seq"] <= 35))
            ref = dict(event_ref(e), floor=e["floor"], frame=e["frame"])
            red = not noise.filtered(run["mode"], ref, msg, early, stack)
        if scenario == "kickable" and tag == "deregister_call":
            red |= p.get("isKickable") is True and p.get("wasRegistered") is False
        if scenario == "quarantine" and tag == "quarantine_event":
            red |= (p.get("executed") is True or p.get("teleported") is True
                    or p.get("action") in ("callback_executed", "teleport", "teleported"))
        if red:
            reds.append(event_ref(e))
    if reds:
        return "FAIL", scenario, "recorded error or state divergence", reds[:100]
    if failed_exit:
        raise Invalid("nonzero process exit without usable failure evidence: " + ", ".join(failed_exit))
    if scenario == "foyer":
        for role in roles:
            require(stage(("lobby_synced",), role), "missing lobby_synced for " + role)
            evidence.extend(event_ref(e) for e in stage(("scenario_done",), role)[:1])
    elif scenario == "kickable":
        for role in roles:
            require(stage(("floor1_loaded",), role), "missing floor1_loaded for " + role)
        spawned = stage(("kickable_spawned", "barrel_spawned", "spawned"), "host")
        require(spawned, "host spawn was not observed")
        kicked = stage(("kickable_kicked", "barrel_kicked", "kicked"), "host")
        require([e for e in kicked if e["seq"] > spawned[0]["seq"]], "host kick was not observed after spawn")
        # Only old runs without any ID-bearing snapshots may use counts alone.
        with_ids = any("rollingObjectIds" in e["payload"] for e in select("kickable_snapshot"))
        for role in roles.keys() - {"host"}:
            floor = stage(("floor1_loaded",), role)[0]
            registered = select("deregister_call", lambda p: p.get("isKickable") is True
                                and p.get("wasRegistered") is True and integer(p.get("objectId")), role)
            registered = [e for e in registered if e["seq"] > floor["seq"]]
            require(registered, "no legitimate replica deregistration for " + role)
            snapshots = select("kickable_snapshot", role=role)
            matches = []
            for snap in snapshots:
                payload = snap["payload"]
                if not integer(payload.get("rollingCount"), 1):
                    continue
                ids = {s["payload"]["objectId"] for s in registered if s["seq"] < snap["seq"]
                       and s["floor"] is not None and s["floor"] == snap["floor"]
                       and s["room"] is not None and s["room"] == snap["room"]}
                if not ids:
                    continue
                if with_ids:
                    rolling_ids = payload.get("rollingObjectIds")
                    if not isinstance(rolling_ids, list) or not all(integer(x) for x in rolling_ids):
                        raise Invalid("missing or malformed rollingObjectIds for " + role)
                    if ids.isdisjoint(rolling_ids):
                        return "FAIL", scenario, "rolling object differs from deregistered kickable", [event_ref(snap)]
                matches.append(snap)
            require(matches, "no subsequent rolling observation for " + role)
    elif scenario == "quarantine":
        trigger = stage(("quarantine_triggered",), "host") or select("quarantine_event", role="host")
        require(trigger or stage(("floor1_loaded",), "host"), "missing host quarantine trigger or floor1")
        for role in roles.keys() - {"host"}:
            checked = select("quarantine_event", lambda p: p.get("quarantined") is True
                             and p.get("blocked") is True and p.get("executed") is False
                             and p.get("teleported", False) is False, role)
            require(checked, "no positively observed native callback rejection for " + role)
    elif scenario == "drill":
        def op(p):
            return p.get("op", p.get("action"))
        def playing(p):
            return p.get("playingId", p.get("id"))
        drill_posts = select("audio_event", lambda p: op(p) == "post" and integer(playing(p), 1)
                             and isinstance(p.get("eventName"), str)
                             and "drill" in p["eventName"].lower() and "loop" in p["eventName"].lower()
                             and not p["eventName"].lower().startswith("stop"))
        require(drill_posts, "no named drill loop was observed")
        def loop_key(name):
            return re.sub(r"^(play|stop)[_ -]*", "", name.strip().casefold())

        # Keep the other role's closures visible even when one loop failed to stop.
        unmatched, closed, incomplete = [], [], []
        for role in roles:
            posted = [e for e in drill_posts if e["role"] == role]
            if not posted:
                continue
            complete = stage(("drill_observation_complete",), role)
            if not complete:
                incomplete.append("no completed drill recovery observation for " + role)
                continue
            evidence.append(event_ref(complete[0]))
            end = complete[0]["seq"]
            pending = {}
            starts = {e["seq"] for e in posted}
            for event in select("audio_event", role=role):
                if event["seq"] >= end:
                    break
                payload = event["payload"]
                audio_id = playing(payload)
                if event["seq"] in starts:
                    if audio_id in pending:
                        incomplete.append("duplicate outstanding drill playing ID for " + role)
                        pending.clear()
                        break
                    pending[audio_id] = event
                    continue
                if op(payload) == "stop_id" and integer(audio_id, 1) and audio_id in pending:
                    matched = [audio_id]
                elif op(payload) == "stop_name" and text_value(payload.get("eventName")):
                    target = loop_key(payload["eventName"])
                    matched = [key for key, start in pending.items()
                               if loop_key(start["payload"]["eventName"]) == target]
                else:
                    continue
                for key in matched:
                    start = pending.pop(key)
                    closed.append(dict(event_ref(event), op=op(payload), closedPlayingId=key, postSeq=start["seq"]))
            unmatched.extend(dict(event_ref(start), playingId=key, observationEndSeq=end)
                             for key, start in pending.items())
            if posted[-1]["seq"] >= end:
                incomplete.append("drill start outside completed observation for " + role)
        if unmatched:
            return "FAIL", scenario, "unmatched drill loop at completed recovery observation", (unmatched + closed)[:100]
        if incomplete:
            raise Invalid("; ".join(incomplete))
        evidence.extend(closed)
    else:
        groups = {}
        mismatch = []
        incomplete = False
        for role in roles:
            check = select("animator_sample", lambda p: text_value(p.get("actor"))
                           and "bullat" in p["actor"].casefold(), role)
            if not check:
                incomplete = True
            for event in check:
                p = event["payload"]
                if not (text_value(p.get("clip")) and text_value(p.get("expectedClip"))
                        and integer(p.get("objectId")) and integer(p.get("expectedDisplayFrame"), 0)):
                    incomplete = True
                    continue
                if p["clip"] != p["expectedClip"]:
                    mismatch.append(event_ref(event))
                elif not integer(p.get("displayFrame"), 0):
                    incomplete = True
                    continue
                elif p["displayFrame"] != p["expectedDisplayFrame"]:
                    mismatch.append(event_ref(event))
                key = (role, event["floor"], event["room"], p["objectId"], p["expectedClip"])
                groups.setdefault(key, set()).add(p["expectedDisplayFrame"])
            evidence.extend(event_ref(e) for e in check[:8])
        if mismatch:
            return "FAIL", scenario, "observed Bullat clip/displayed-frame mismatch", mismatch[:100]
        if incomplete:
            raise Invalid("missing Bullat actual or expected displayed-frame evidence")
        if any(len(frames) < 2 for frames in groups.values()):
            raise Invalid("no expected frame progress in a Bullat phase")
    return "PASS", scenario, "scenario evidence verified", evidence[:100]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--run-dir", required=True)
    parser.add_argument("--scenario", choices=("auto",) + SCENARIOS, default="auto")
    parser.add_argument("--out", default="result.json", help="output path under run directory, or '-' for stdout only")
    args = parser.parse_args()
    root = None
    protected = set()
    noise = Noise()
    try:
        root = run_root(args.run_dir)
        status, scenario, reason, evidence = compare(root, args.scenario, protected, noise)
    except (OSError, UnicodeError, ValueError, OverflowError) as error:
        status, scenario, reason, evidence = "INVALID", args.scenario, str(error), []
    result = {"verdict": status, "scenario": scenario, "reason": reason, "evidence": evidence,
              "filteredNoiseCount": noise.count, "filteredNoiseSamples": noise.samples}
    if root is not None and args.out != "-":
        name = None
        try:
            output = run_path(root, args.out, output=True)
            # Never overwrite evidence (including when invalid input stopped validation early).
            if os.path.normcase(str(output)) in protected or output.name.lower() == "run.json":
                raise Invalid("output refers to input evidence")
            if output.exists():
                previous = strict_json(output.read_text(encoding="utf-8-sig"))
                if not isinstance(previous, dict) or previous.get("verdict") not in ("PASS", "FAIL", "INVALID"):
                    raise Invalid("existing output is not a test-lab result")
            with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", newline="\n",
                                             dir=output.parent, prefix=".compare-", delete=False) as stream:
                name = stream.name
                stream.write(json.dumps(result, ensure_ascii=False, indent=2) + "\n")
            os.replace(name, output)
            name = None
        except (OSError, UnicodeError, ValueError, OverflowError) as error:
            result.update(verdict="INVALID", reason=str(error), evidence=[])
        finally:
            if name is not None:
                try:
                    os.unlink(name)
                except OSError:
                    pass
    print(json.dumps(result, ensure_ascii=True))
    return {"PASS": 0, "FAIL": 1, "INVALID": 2}[result["verdict"]]


if __name__ == "__main__":
    sys.exit(main())
