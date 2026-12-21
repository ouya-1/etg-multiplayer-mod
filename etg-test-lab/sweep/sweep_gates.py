"""Whole-run vetoes shared by duo sweeps, with strict native headless diagnostics."""
import json
import math
from pathlib import Path
import re
import stat

ERROR_TYPES = {"exception", "driver_error", "error", "runtime_exception", "log_error",
               "unity_error", "bepinex_error", "probe_drop", "probe_overflow", "scenario_failed"}
FAULT = re.compile(r"unity_error|bepinex_error|exception\b|\bassert(?:ion)?(?:failed)?\b|\bfatal\b"
                   r"|\[\s*error\s*[:\]]|^\s*error\s*:", re.I)


# Match the message itself, never a token found in a stack trace or an arbitrary log.
BRENT = "Deregistering an unregistered interactable. Talk to Brent."
BOOT_MESSAGES = {
    "No mid game save found",
    "Doing startup foyer checks!",
    "Something is attempting to get a NONE save flag!",
    "INSTANTIATING AMMONOMICON ???",
    "Material doesn't have a float or range property '_StencilVal'",
    "[Steamworks.NET] SteamAPI_Init() failed.",
    "[Steamworks.NET] SteamAPI_Init() failed. Refer to Valve's documentation or the comment above this line for more information.",
}
XINPUT = re.compile(
    r"Failed to load '[A-Za-z]:[/\\](?:[\w .()-]+[/\\])*EtG_Data[/\\]Plugins[/\\]XInputInterface32\.dll'"
    r"(?:, expected x64 architecture, but was x86 architecture\. You must recompile your plugin for x64 architecture\.)?")
PROTECTED = re.compile(r"exception|assert|fatal|etg\s*multiplayer|etg\s*(?:test\s*)?lab\s*driver", re.I)
UNITY_LOG = re.compile(r"\[Error[ \t]*:[ \t]*Unity Log[ \t]*\] ([^\r\n]*)")
PROBE_FIELDS = {"role", "seq", "tMonoMs", "frame", "floor", "room", "type", "payload"}


class HeadlessNoise:
    """One role, one launch. Share compare_run's four early Brent messages across sinks."""
    def __init__(self, mode):
        self.enabled = mode == "headless"
        self.brent = 0
        self.log_boot = self.log_seed = True

    def allow(self, message, boot, seed):
        if not self.enabled or not isinstance(message, str) or PROTECTED.search(message):
            return False
        if message == "DELETING CURRENT MID GAME SAVE":
            return True
        if seed and (message == "DOING STARTUP SEED DATA" or
                     re.fullmatch(r"SETTING GLOBAL RUN SEED TO: -?[0-9]+", message)):
            return True
        if not boot:
            return False
        if message == BRENT and self.brent < 4:
            self.brent += 1
            return True
        return bool(message in BOOT_MESSAGES or re.fullmatch(r"async loading bank id: [0-9]+", message)
                    or XINPUT.fullmatch(message))

    def events(self, rows):
        """Indices into a validated role stream. No mutation or renumbering of evidence."""
        ignored = set()
        if not self.enabled:
            return ignored
        boot = seed = True
        for i, row in enumerate(rows):
            tag, p = row["type"], row["payload"]
            stage = p.get("stage") if tag == "driver_milestone" else None
            if stage == "lobby_synced":
                boot = False
            if stage in ("floor1_loaded", "scenario_done", "scenario_failed") or tag in ("case_begin", "reg4_begin", "reg5_begin", "gun_begin"):
                boot = seed = False
            if tag not in ("unity_error", "bepinex_error"):
                continue
            frame, msg = row.get("frame"), p.get("message")
            if (type(frame) is not int or frame < 0 or not row.keys() <= PROBE_FIELDS
                    or PROTECTED.search(str(row))):
                continue
            unity = {"level": "Error", "message": msg, "stack": ""}
            if tag == "bepinex_error":
                # Older probes merge Error and Fatal: require the immediately paired native callback.
                if p != {"message": msg} or i + 1 >= len(rows):
                    continue
                peer = rows[i + 1]
                if (peer["type"] != "unity_error" or peer["payload"] != unity or peer["seq"] != row["seq"] + 1
                        or any(row.get(k) != peer.get(k) for k in ("role", "frame", "floor", "room"))):
                    continue
            elif p != unity:
                continue
            early = boot and row.get("floor") in (-1, 0, None) and (frame <= 60 or row["seq"] <= 35)
            if self.allow(msg, early, seed):
                ignored.add(i)
        return ignored

    def log(self, line, n):
        if not self.enabled:
            return False
        if re.search(r"\blobby_synced\b", line, re.I):
            self.log_boot = False
        if re.search(r"\b(?:floor\d+_loaded|scenario_done|scenario_failed)\b", line, re.I):
            self.log_boot = self.log_seed = False
        native = UNITY_LOG.fullmatch(line.rstrip("\r\n"))
        return bool(native and self.allow(native[1], self.log_boot and n <= 120, self.log_seed))


def safe(path):
    if path.is_symlink() or (path.exists() and
            getattr(path.lstat(), "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT):
        raise ValueError(f"Reparse/symlink path is not allowed: {path}")
    return path


def strict_json(text):
    def finite(value):
        n = float(value)
        if not math.isfinite(n):
            raise ValueError(f"Non-finite JSON number: {value}")
        return n

    def unique_pairs(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError(f"Duplicate JSON field: {key}")
            result[key] = value
        return result

    return json.loads(text, parse_constant=finite, parse_float=finite, object_pairs_hook=unique_pairs)


def row_error(row):
    p = row["payload"]
    return (row["type"].lower() in ERROR_TYPES or
            str(p.get("stage", "")).lower() in ("driver_error", "scenario_failed") or
            str(p.get("level", "")).lower() == "error" or
            bool(FAULT.search(str(row))))


def read_role(root, role, *, grade_events=True):
    """Check both archived text logs as well as every NDJSON line, even outside a case."""
    rows, errors = [], []
    try:
        run = strict_json(safe(Path(root) / "run.json").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError, RecursionError):
        run = None  # No verified headless mode: keep all errors.
    noise = HeadlessNoise(run.get("mode") if isinstance(run, dict) else None)
    for suffix in ("events.ndjson", "unity.log", "BepInEx.log"):
        src = Path(root) / f"{role}.{suffix}"
        try:
            with safe(src).open("rb") as stream:
                present = False
                for n, raw in enumerate(stream, 1):
                    at = f"{src.name}:{n}"
                    try:
                        line = raw.decode("utf-8-sig" if n == 1 else "utf-8")
                        present |= bool(line.strip())
                        if suffix != "events.ndjson":
                            if suffix == "BepInEx.log" and noise.log(line, n):
                                continue
                            match = FAULT.search(line)
                            if match:
                                errors.append(f"{at}: {match.group()}")
                            continue
                        row = strict_json(line)
                        if not (isinstance(row, dict) and row.get("role") == role and
                                type(row.get("seq")) is int and isinstance(row.get("payload"), dict)
                                and isinstance(row.get("type"), str) and row["type"].strip()):
                            raise ValueError("invalid event envelope")
                        if row["seq"] != n:
                            errors.append(f"{at}: unexpected seq={row['seq']}")
                        rows.append(row)
                    except (ValueError, RecursionError) as exc:
                        errors.append(f"{at}: invalid input: {exc}")
                if suffix == "events.ndjson":
                    ignored = noise.events(rows)
                    if grade_events:
                        for i, row in enumerate(rows):
                            if i not in ignored and row_error(row):
                                errors.append(f"{src.name}:{row['seq']}: {row['type']} seq={row['seq']}")
                if not present:
                    errors.append(f"{src.name}: empty evidence")
        except (OSError, ValueError) as exc:
            errors.append(f"{src.name}: {exc}")
    return rows, errors


# V2 evidence is always joined by immutable case + direction + attempt; never
# subtract process clocks, and never compare two Unity instance IDs across peers.
ROLES = ("host", "client")
RANK = {"GREEN": 0, "YELLOW": 1, "RED": 2}


def worst(issues):
    return max((i["status"] for i in issues), key=RANK.get, default="GREEN")


def note(issues, status, detail):
    issues.append({"status": status, "detail": detail})


def integral(n, minimum=0):
    return type(n) is int and n >= minimum


def validate_duo(run, rows, launcher_exit, scenario, *, require_launcher=True):
    """Content/JSON/noise checks are performed once by read_role (or pickup.validate_log)."""
    issues = []
    if not isinstance(run, dict):
        run = {}
    if run.get("scenario") != scenario or run.get("mode") not in ("headless", "desktop"):
        note(issues, "YELLOW", "RUN_IDENTITY")
    roles = run.get("roles")
    codes = {"residual": run.get("residualEtgCount")}
    # Historical offline item/enemy replays have no launcher process. Their
    # live wrappers always supply the code. Gun/regression require it even offline.
    if launcher_exit is not None or require_launcher:
        codes["launcher"] = launcher_exit
    if run.get("runnerError"):
        note(issues, "RED", "RUNNER_ERROR: " + str(run["runnerError"])[:180])
    for role in ROLES:
        record = roles.get(role) if isinstance(roles, dict) else None
        codes[role] = record.get("exitCode") if isinstance(record, dict) else None
        events = rows.get(role, [])
        done = [r["seq"] for r in events if r["type"] == "driver_milestone"
                and r["payload"].get("stage") == "scenario_done"]
        if len(done) != 1 or any(r["seq"] > done[0] for r in events
                                  if r["type"] in ("case_end", "gun_end", "reg5_end")):
            note(issues, "YELLOW", role + ": SCENARIO_DONE")
        for r in events:
            if r["type"] == "probe_hook_warn" and r["payload"].get("hook") in (
                    "event_queue", "flush_error", "client_sync", "host_item_sync", "audio_event"):
                note(issues, "YELLOW", f"{role}: incomplete hook {r['payload'].get('hook')} seq={r['seq']}")
    for label, code in codes.items():
        if type(code) is not int or code != 0:
            note(issues, "RED" if type(code) is int else "YELLOW", f"{label} exit/count={code!r}")
    return issues


# Wave-2 scenarios share the same runner/sequence contract. INVALID is
# reserved for a failed setup (not a verdict on product behaviour).
def po_status(issues):
    rank = {**RANK, "INVALID": 3}
    return max((issue["status"] for issue in issues), key=rank.get, default="GREEN")


def po_one(rows, name, issues, role):
    found = [row for row in rows if row["type"] == name]
    if len(found) != 1:
        note(issues, "YELLOW" if not found else "INVALID", f"{role}: {name} x{len(found)}")
        return {}
    return found[0]["payload"]


def po_load(directory, scenario):
    issues, rows, starts = [], {}, {}
    try:
        root = safe(Path(directory))
        run = strict_json(safe(root / "run.json").read_text(encoding="utf-8-sig"))
        if not isinstance(run, dict):
            raise ValueError("not an object")
    except (ValueError, OSError, RecursionError) as exc:
        note(issues, "YELLOW" if isinstance(exc, FileNotFoundError) else "INVALID", f"run.json: {exc}")
        return {}, {r: [] for r in ROLES}, {r: {} for r in ROLES}, issues
    headless = scenario == "highlight" and run.get("mode") == "headless"
    if (run.get("scenario") != scenario or (not headless and run.get("mode") != "desktop")
            or not integral(run.get("seed"), 1) or run.get("runnerError") not in ("", None)
            or not integral(run.get("residualEtgCount")) or run["residualEtgCount"]):
        note(issues, "INVALID", "runner, seed, mode or process cleanup")
    if not all(k in run for k in ("runnerError", "startedAtUtc", "finishedAtUtc", "candidateDll")):
        note(issues, "YELLOW", "incomplete runner receipt")
    for role in ROLES:
        roles = run.get("roles")
        record = roles.get(role) if isinstance(roles, dict) else None
        code = record.get("exitCode") if isinstance(record, dict) else None
        if type(code) is not int or code != 0:
            note(issues, "INVALID", f"{role}: exit={code}")
        stream, errors = read_role(root, role)
        rows[role] = stream
        for err in errors[:10]:
            uncertain = any(s in err for s in ("No such file", "empty evidence", "unexpected seq", "cannot find"))
            note(issues, "YELLOW" if uncertain else "INVALID", err)
        if any(r["type"] == "po_invalid" or r["payload"].get("stage") == "scenario_failed" for r in stream):
            note(issues, "INVALID", f"{role}: failed preconditions")
        if any(r["type"] == "probe_hook_warn" for r in stream):
            note(issues, "YELLOW", f"{role}: probe warnings")
        ready = po_one(stream, "po_ready", issues, role)
        start = starts[role] = po_one(stream, "po_start", issues, role)
        done = [r["seq"] for r in stream if r["type"] == "driver_milestone"
                and r["payload"].get("stage") == "scenario_done" and r["payload"].get("detail") == scenario]
        sequence = [r["type"] for r in stream if r["type"].startswith("po_")]
        if len(done) != 1:
            note(issues, "YELLOW", f"{role}: missing unique scenario_done")
        elif (ready and start and sequence[:2] != ["po_ready", "po_start"]) or any(
                r["seq"] >= done[0] for r in stream if r["type"].startswith("po_")):
            note(issues, "INVALID", f"{role}: probe/driver order")
        if ready and ready.get("scenario") != scenario:
            note(issues, "INVALID", f"{role}: wrong probe")
        if not start:
            continue
        required = ("run", "receipt", "seed", "graphics", "fps", "vSync", "players", "preset",
                    "character", "difficulty", "mode", "gun", "cpu", "wire")
        if not headless:
            required += ("width", "height", "gpu")
        if not all(k in start for k in required):
            note(issues, "YELLOW", f"{role}: incomplete setup")
            continue
        display_ok = (start["graphics"] is False if headless else
                      start["graphics"] is True and start["gpu"] and (start["width"], start["height"]) == (1280, 720))
        bits = str(start["receipt"]).split("|")
        scene = ["tt_cathedral", "4"] if scenario == "old_king_perf" else ["tt_castle", "1"]
        if (not re.fullmatch("[0-9a-f]{32}", str(start["run"])) or len(bits) != 6 or bits[:2] != scene
                or not all(re.fullmatch(r"[1-9]\d*", bits[k]) for k in (2, 4, 5))
                or not re.fullmatch(r"-?\d+", bits[3]) or not display_ok
                or start["seed"] != run["seed"] or start["players"] != 2 or start["preset"] != 0
                or not start["cpu"] or not start["difficulty"]
                or start["character"] != ("Pilot" if role == "host" else "Soldier")
                or not integral(start["gun"]) or (start["fps"], start["vSync"]) != (60, 0)):
            note(issues, "INVALID", f"{role}: identity/display/difficulty fixture")
    for k in ("run", "mode", "previousRun", "receipt", "seed", "wire", "cpu", "gpu", "difficulty"):
        if k in starts["host"] and k in starts["client"] and starts["host"][k] != starts["client"][k]:
            note(issues, "INVALID", f"peer mismatch: {k}")
    return run, rows, starts, issues


def visual_occupation(owner, peer, hits, gun):
    """Use one role's frames; bridge roles only by wire, never by Unity id or clock."""
    from collections import defaultdict
    intervals, expected = {}, defaultdict(set)
    source, borrow, bindings = {}, defaultdict(set), defaultdict(set)
    births = defaultdict(int)
    for row in owner:
        p = row["payload"]
        if row["type"] == "shot_native" and p.get("gun") == gun and integral(p.get("borrowGen"), 1):
            births[p.get("instance"), p["borrowGen"]] += 1
    faults = set()
    for row in owner:
        p = row["payload"]
        if row["type"] not in ("shot_source_wire", "shot_capture"):
            continue
        inst, wire, gen = p.get("instance"), p.get("wire"), p.get("borrowGen")
        if type(inst) is not int or not inst or not integral(wire, 1) or not integral(gen, 1) or births[inst, gen] != 1:
            faults.add("SOURCE_GEN_UNPROVEN")
            continue
        bindings[wire].add((inst, gen))
    for wire, candidates in bindings.items():
        if len(candidates) != 1:
            faults.add("SOURCE_GEN_UNPROVEN")
            continue
        source[wire] = next(iter(candidates))
        borrow[source[wire]].add(wire)
    if any(len(wires) > 1 for wires in borrow.values()):
        faults.add("CONCURRENT_SOURCE_WIRES")
    retires = {(row["payload"].get("wire"), row["payload"].get("visual")): row["seq"]
               for row in peer if row["type"] == "shot_visual_retired" and "seq" in row}
    for row in hits:
        p = row["payload"]
        if p.get("route") == "shot77" and type(p.get("visualId")) is int and type(p.get("entityId")) is int:
            expected[p["visualId"]].add(p["entityId"])
            if p["entityId"] not in source:
                faults.update(("SHOT_CAPTURE_UNPROVEN", "SOURCE_GEN_UNPROVEN"))
    for row in peer:
        p = row["payload"]
        if row["type"] != "shot_visual" or (p.get("template") != gun and p.get("wire") not in source) or p.get("drawing") is not True:
            continue
        wire, visual, frame = p.get("wire"), p.get("visual"), row.get("frame")
        if not integral(wire, 1) or type(visual) is not int or not visual or not integral(frame):
            continue
        order = row.get("seq", frame)
        bounds = intervals.setdefault((wire, visual), [order, order, frame, frame])
        bounds[1], bounds[3] = order, frame
        expected[visual].add(wire)
    for visual, wires in expected.items():
        if len(wires) < 2:
            continue
        if any((w, visual) not in intervals for w in wires):
            faults.add("VISUAL_REUSE_INTERVAL_UNPROVEN")
        ordered = sorted((intervals[w,visual],w) for w in wires if (w,visual) in intervals)
        for i, (old, w) in enumerate(ordered):
            for new, _ in ordered[i + 1:]:
                if old[1] < retires.get((w,visual), -1) < new[0]:
                    continue
                if old[3] >= new[2]:
                    faults.add("CONCURRENT_VISUAL_WIRES")
                else:
                    faults.add("VISUAL_REUSE_INTERVAL_UNPROVEN")
    # A collection of equal IDs across kinds cannot be exonerated by shot77-only observations.
    shared = defaultdict(set)
    for row in hits:
        p = row["payload"]
        if p.get("route") not in ("muzzle_lease", "muzzle_beam"):
            shared[p.get("visualId")].add((p.get("route"), p.get("entityId")))
    if any(len(keys) > 1 and any(route != "shot77" for route, _ in keys) for keys in shared.values()):
        faults.add("VISUAL_REUSE_INTERVAL_UNPROVEN")
    return sorted(faults)


BEAM_ROUTES = {"shadow_beam", "mesh79_primary"}


def beam_witness(q):
    return q.get("route") in BEAM_ROUTES or (q.get("route") == "mesh79_generic" and q.get("primary") is True)


def beam_history(rows, stop, quiet):
    live, births, peak = set(), 0, 0
    for r in rows:
        if r is quiet or r is stop:
            p = r["payload"]
            if (not integral(p.get("beamBirths", 0)) or not integral(p.get("beamCount", 0))
                    or (p.get("beamBirths", 0), p.get("beamCount", 0)) != (births, peak)
                    or (r is quiet and live)):
                return False
            if r is quiet:
                return True
        if r["type"] in ("beam_enter", "beam_leave"):
            inst = r["payload"].get("instance")
            if (type(inst) is not int or not inst or not stop or not all(
                    r["payload"].get(k) == stop["payload"].get(k) for k in
                    ("caseId", "actor", "pickupObjectId", "actorSlot", "run", "roomKey"))):
                return False
            if r["type"] == "beam_enter":
                if inst in live:
                    return False
                live.add(inst)
                births += 1
                peak = max(peak, len(live))
            elif inst in live:
                live.remove(inst)
            else:
                return False
    return False


def final_fire(rows, stop, quiet, ending, owner_ok):
    if not stop or ending.get("fired") is not True:
        return False
    if stop["payload"].get("fired") is True:
        return True
    if not owner_ok or not quiet:
        return False
    enter = [r for r in rows if r["type"] == "beam_enter" and stop["seq"] < r["seq"] < quiet["seq"]]
    leave = [r for r in rows if r["type"] == "beam_leave" and stop["seq"] < r["seq"] < quiet["seq"]]
    settle = [r for r in rows if r["type"] == "shot_census" and r["payload"].get("phase") == "settle"
              and r["payload"].get("epoch") == quiet["payload"].get("epoch") and r["seq"] < quiet["seq"]]
    # A leave can follow the census in the same update (the driver samples the beams second).
    zero_window = (len(settle) >= 3 and leave and (leave[-1]["seq"] < settle[-3]["seq"] or
                   integral(leave[-1].get("frame")) and leave[-1]["frame"] == settle[-3].get("frame")))
    return bool(stop["payload"].get("fired") is False and enter and zero_window
                and quiet["payload"].get("valid") is True
                and integral(quiet["payload"].get("beamBirths"), 1)
                and stop["payload"].get("beamBirths") == 0
                and stop["seq"] < quiet["seq"] and beam_history(rows, stop, quiet))


def trail_ownership(owner, peer, gun, slot):
    """Bridge local birth to receiver by (slot, wire, part), never by a shared Unity id."""
    born, links, ended, at = set(), set(), {}, {}
    for r in owner:
        q = r["payload"]
        if r["type"] == "shot_native" and q.get("gun") == gun:
            born.add(q.get("instance"))
        if (r["type"] == "owned_trail_sample" and type(q.get("sourceShot")) is int
                and q["sourceShot"] in born and q.get("ownerSlot") == slot and q.get("ownerVerified") is True
                and integral(q.get("wire"), 1) and integral(q.get("part"))):
            links.add((q["wire"], q["part"]))
    for r in peer:
        q = r["payload"]
        if r["type"] == "mesh_end" and q.get("ownerSlot") == slot:
            ended.setdefault(q.get("wire"), r["seq"])
    for r in peer:
        q = r["payload"]
        key = q.get("key"), q.get("part")
        if (r["type"] == "mesh_view" and q.get("ownerSlot") == slot and q.get("drawing") is True
                and q.get("primary") is False and key in links and ended.get(key[0], -1) > r["seq"]):
            at.setdefault((r.get("frame"), q.get("phase")), set()).add(key)
    return at


def grade_projectile_tail(rows, gun, actor, *, regression=False):
    tag = f"gun_{gun}_{actor}"
    peer = "client" if actor == "host" else "host"
    begin, end = ("gun_begin", "gun_end") if regression else ("case_begin", "case_end")
    issues, proof, by_role = [], {}, {}

    def warn(code, role="", row=None, red=False):
        at = f" seq={row['seq']} frame={row.get('frame')}" if row else ""
        note(issues, "RED" if red else "YELLOW", f"{code} {role}{at}".strip())

    def only(role, kind, epoch=None):
        found = [r for r in by_role[role] if r["type"] == kind
                 and (epoch is None or r["payload"].get("epoch") == epoch)]
        if len(found) != 1:
            warn("DUPLICATE_" + kind if found else "MISSING_" + kind, role, red=bool(found))
            return None
        return found[0]

    def samples(role, phase, epoch):
        return [r for r in by_role[role] if r["type"] == "shot_census"
                and r["payload"].get("phase") == phase and r["payload"].get("epoch") == epoch]

    counters = ("alive", "drawable", "muzzle", "hidden", "shadow", "shot77", "mesh79")

    def clear(r, observer):
        fields = counters if observer else ("alive", "drawable")
        return all(type(r["payload"].get(k)) is int and r["payload"][k] == 0 for k in fields)

    def span(first, last):
        a, b = first.get("tMonoMs"), last.get("tMonoMs")
        return b - a if type(a) in (int, float) and type(b) in (int, float) and b >= a >= 0 else -1

    identity, ending, armed, decision = {}, {}, {}, {}
    for role in ROLES:
        stream = rows.get(role, [])
        by_role[role] = events = [r for r in stream if r["payload"].get("caseId") == tag]
        left, right = only(role, begin), only(role, end)
        armed[role] = only(role, "gun_armed")
        decision[role] = only(role, "gun_decision")
        caps = [r for r in stream if r["type"] == "client_sync_capability"]
        if (len(caps) != 1 or not all(caps[0]["payload"].get(k) is True for k in ("shot77", "mesh79", "shadow"))
                or (left and caps[0]["seq"] >= left["seq"])):
            warn("G1_CAPABILITY", role)
        if left:
            p = left["payload"]
            identity[role] = tuple(p.get(k) for k in ("run", "roomKey", "clientSlot", "index", "total"))
            if not p.get("run") or not p.get("roomKey") or not integral(p.get("clientSlot"), 1) or p["clientSlot"] >= 255:
                warn("MISSING_GUN_IDENTITY", role, left)
            for event in events:
                q = event["payload"]
                if event["type"] in (begin, end, "gun_armed", "owner_quiet", "gun_stop", "gun_decision", "tail_begin", "tail_end"):
                    if (q.get("actor") != actor or q.get("pickupObjectId") != gun
                            or q.get("actorSlot") != (0 if actor == "host" else p.get("clientSlot"))
                            or tuple(q.get(k) for k in ("run", "roomKey", "clientSlot", "index", "total")) != identity[role]
                            or event.get("floor") != 1 or event.get("room") != left.get("room")):
                        warn("GUN_IDENTITY", role, event, True)
            if right:
                proof[role] = [left["seq"], right["seq"]]
                if (events[0] is not left or events[-1] is not right or
                        (decision[role] and decision[role]["seq"] >= right["seq"])):
                    warn("GUN_ORDER", role, left, True)
        ending[role] = right["payload"] if right else {}
        if right and (ending[role].get("cleaned") is not True or ending[role].get("status") != "ok"):
            warn("GUN_CLEANUP", role, right, ending[role].get("cleaned") is False or ending[role].get("status") == "error")
        for row in events:
            if row["type"] == "shot_census" and any(not integral(row["payload"].get(k)) for k in counters):
                warn("INCOMPLETE_SHOT_CENSUS", role, row)
        base = samples(role, "base", 0)
        if (not armed[role] or armed[role]["payload"].get("baseline") is not True or len(base) < 3
                or span(base[0], base[-1]) < 198
                or not all(clear(x, True) and x["seq"] < armed[role]["seq"] for x in base)):
            warn("UNCLEAN_OR_MISSING_BASELINE", role)
    if len(identity) == 2 and identity["host"] != identity["client"]:
        warn("GUN_PAIR_MISMATCH", red=True)
    if by_role[actor] and any(e["type"] in ("client_sync_witness", "tail_end") for e in by_role[actor]):
        warn("OBSERVER_ON_OWNER", actor, red=True)
    if any(e["type"] in ("gun_stop", "owner_quiet") for e in by_role[peer]) or ending[peer].get("fired") is True:
        warn("OWNER_ON_OBSERVER", peer, red=True)
    stop = only(actor, "gun_stop")
    resolved = ending[actor].get("effectivePickupObjectId")
    if resolved != gun and (gun, resolved) not in ((545, 544), (59, 699)):
        warn("EFFECTIVE_ID", actor)
    hits = [r for r in by_role[peer] if r["type"] == "client_sync_witness"]
    muzzle_routes = ("muzzle_lease", "muzzle_beam")
    muzzle_hits = [r for r in hits if r["payload"].get("route") in muzzle_routes]
    leased = any(r["payload"]["route"] == "muzzle_lease" for r in muzzle_hits)
    fire = samples(peer, "fire", 0)
    # BSG fires on release. Keep the hold and first post-stop flight separate;
    # neither a retry nor the peer tail can supply the missing presentation.
    drain = samples(peer, "drain", 1) if gun == 21 else []
    for key, group in (("remoteFire", fire), ("remoteDrain", drain)):
        if group:
            proof[key] = dict(samples=len(group), first=group[0]["seq"], last=group[-1]["seq"],
                **{k: max((x["payload"][k] for x in group if integral(x["payload"].get(k))), default=None)
                   for k in ("shadow", "drawable", "muzzle", "shot77", "mesh79")})
    expected_slot = 0 if actor == "host" else identity.get(actor, (None, None, None))[2]
    declaration = armed[actor]["payload"].get("continuous") if armed[actor] else None
    owner_bound = [x["payload"] for x in by_role[actor] if x["type"] == "shot_census" and x["payload"].get("phase") in ("fire", "settle")]
    continuous = declaration is True
    if continuous and (not all(any(x.get("phase") == phase for x in owner_bound) for phase in ("fire", "settle"))
                       or not all(x.get("gunBound") is True and x.get("continuous") is True for x in owner_bound)):
        warn("CONTINUOUS_OWNER_BINDING_UNPROVEN", actor)
    if muzzle_hits and not continuous:
        warn("CONTINUOUS_CAPABILITY_UNPROVEN", actor)
    for hit in hits:
        q = hit["payload"]
        if (q.get("version") != 2 or q.get("remoteSlot") != expected_slot or q.get("pickupObjectId") != resolved
                or q.get("route") not in ("shadow_projectile", "shadow_beam", "shot77", "mesh79_generic", "mesh79_primary") + muzzle_routes
                or (q.get("route") in muzzle_routes and
                    (not continuous or type(q.get("handId")) is not int or not q["handId"]
                     or not integral(q.get("operationId"), 1) or q["operationId"] > 65535))
                or (resolved != gun and q.get("route") != ("shot77" if gun == 59 else "shadow_projectile"))
                or not all(type(q.get(k)) is int and q[k] != 0 for k in ("entityId", "visualId"))
                or (armed[peer] and hit["seq"] <= armed[peer]["seq"])):
            warn("WRONG_REMOTE_WITNESS", peer, hit, True)
    if not hits:
        warn("NO_REMOTE_PRESENTATION", peer)
    else:
        proof["hit"] = dict(hits[0]["payload"], seq=hits[0]["seq"])
    decisions = [d["payload"] for d in decision.values() if d]
    if len(decisions) == 2 and decisions[0] != decisions[1]:
        warn("TAIL_DECISION_MISMATCH", red=True)
    epoch = decisions[0].get("epoch") if decisions else 1
    if not integral(epoch, 1) or epoch > 2:
        warn("BAD_QUIET_EPOCH", red=True)
        epoch = 1
    flight = fire + samples(peer, "drain", epoch)
    revoked = [r["payload"].get("epoch") for r in by_role[actor] if r["type"] == "quiet_revoked"]
    quiet = only(actor, "owner_quiet", epoch)
    settle = samples(actor, "settle", epoch)
    tail_start, tail_end = only(peer, "tail_begin", epoch), only(peer, "tail_end", epoch)
    tail, final = samples(peer, "tail", epoch), samples(peer, "final", epoch)
    owner_ok = (quiet and stop and armed[actor] and len(settle) >= 3 and revoked == list(range(1, epoch))
                and integral(quiet["payload"].get("zeros"), 3) and integral(quiet["payload"].get("births"))
                and armed[actor]["seq"] < stop["seq"] < settle[-3]["seq"] < settle[-1]["seq"] < quiet["seq"]
                and span(settle[-3], settle[-1]) >= 198 and all(clear(x, False) for x in settle[-3:])
                and all(clear(x, False) for x in samples(actor, "owner_wait", epoch)))
    if quiet and quiet["payload"].get("reloadSeen") is True:
        owner_ok = (owner_ok and quiet["payload"].get("reloading") is False
                    and all(row["payload"].get("reloading") is False
                            for row in settle[-3:] + samples(actor, "owner_wait", epoch)))
    if gun == 21:
        release = stop["payload"] if stop else {}
        if stop:
            proof["charge"] = {k: release.get(k) for k in
                               ("chargeReady", "released", "heldMs", "clipCapacity", "beforeRelease", "births")}
        # Legacy aborted runs logged a real birth but no ready/release flags.
        # Don't diagnose a charge failure from absent fields; do require proof for GREEN.
        if (quiet or "chargeReady" in release) and not (
                release.get("chargeReady") is True and release.get("released") is True
                and integral(release.get("beforeRelease")) and release["beforeRelease"] == 0
                and integral(release.get("births"), 1)):
            warn("CHARGED_RELEASE_UNPROVEN", actor)
        outcome = quiet or next((x for x in by_role[actor] if x["type"] == "owner_unproven"
                                 and x["payload"].get("epoch") == epoch), None)
        if outcome:
            proof["reloadSeen"] = outcome["payload"].get("reloadSeen")
        if quiet:
            owner_ok = (owner_ok and quiet["payload"].get("valid") is True
                        and quiet["payload"].get("reloading") is False
                        and integral(quiet["payload"].get("births"), 1)
                        and all(x["payload"].get("reloading") is False
                                for x in settle[-3:] + samples(actor, "owner_wait", epoch)))
        first_tail = next((x for x in by_role[peer] if x["type"] == "tail_begin"), None)
        if not hits or not any(hits[0]["seq"] < x["seq"] and (not first_tail or x["seq"] < first_tail["seq"])
                               and integral(x["payload"].get("alive"), 1) and integral(x["payload"].get("drawable"), 1)
                               for x in drain):
            warn("POST_RELEASE_PRESENTATION_UNPROVEN", peer)
        if tail_end and tail_end["payload"].get("presented") is not True:
            warn("UNPROVEN_REMOTE_GATE", peer)
    proof["finalFire"] = final_fire(by_role[actor], stop, quiet, ending[actor], owner_ok)
    if not proof["finalFire"]:
        warn("NO_LOCAL_FIRE", actor)
    if not owner_ok:
        warn("OWNER_QUIET_UNPROVEN", actor)
    if decision[actor] and quiet and decision[actor]["seq"] <= quiet["seq"]:
        warn("OWNER_DECISION_ORDER", actor, quiet, True)
    if continuous:
        if not (any(x.get("muzzleSeen") is True and integral(x.get("muzzle"), 1) for x in owner_bound if x.get("phase") == "fire")
                and any(x["payload"].get("continuous") is True and x["payload"].get("muzzleSeen") is True for x in settle)):
            warn("CONTINUOUS_MUZZLE_NOT_EXERCISED", actor)
        end_sample = final[-1]["payload"] if final else {}
        if not all(end_sample.get(k) is True for k in ("gunBound", "continuous")):
            warn("CONTINUOUS_MUZZLE_UNBOUND", peer)
        # A non-drawing native shot is lifecycle evidence, NOT visual evidence.
        # Require the remote hand's actual drawable effect in addition to the shot.
        if (not muzzle_hits or end_sample.get("muzzleSeen") is not True
                or (leased and not any(x["payload"].get("continuous") is True
                                       and integral(x["payload"].get("muzzle"), 1) for x in fire))):
            warn("CONTINUOUS_MUZZLE_UNSEEN", peer)
        elif tail_start and muzzle_hits[0]["seq"] >= tail_start["seq"]:
            warn("LATE_MUZZLE_ONLY", peer)
        else:
            proof["muzzle"] = dict(muzzle_hits[0]["payload"], seq=muzzle_hits[0]["seq"])
        source = end_sample.get("sourceShot")
        native = [x for x in flight
                  if type(source) is int and source != 0 and type(x["payload"].get("sourceShot")) is int
                  and x["payload"]["sourceShot"] == source
                  and x["payload"].get("gunBound") is True and integral(x["payload"].get("shadow"), 1)
                  and integral(x["payload"].get("alive"), 1) and armed[peer] and x["seq"] > armed[peer]["seq"]
                  and tail_start and x["seq"] < tail_start["seq"]]
        if native:
            proof["sourceShot"] = dict(entityId=source, seq=native[0]["seq"])
        elif not any(x["payload"].get("route") not in muzzle_routes and tail_start
                     and x["seq"] < tail_start["seq"] for x in hits):
            warn("REMOTE_PROJECTILE_UNPROVEN", peer)
        if muzzle_hits and (end_sample.get("viewBound") is not True or
                            any(x["payload"].get("viewBound") is not True for x in samples(peer, "late", epoch))):
            warn("REMOTE_HAND_BINDING_LOST", peer)
        if tail_end and tail_end["payload"].get("presented") is False:
            warn("UNPROVEN_REMOTE_GATE", peer)
    # Compare the FINAL native birth count (including callbacks after Stop)
    # to actual, distinct non-muzzle presentations. A peak is a lower bound,
    # never an alternative to the per-entity evidence. Unity ids are role-local.
    births = quiet["payload"].get("births") if quiet else None
    at_stop = stop["payload"].get("births") if stop else None
    seen = set()
    visuals = set()
    first_tail = next((r for r in by_role[peer] if r["type"] == "tail_begin"), None)
    for hit in hits:
        q = hit["payload"]
        if first_tail and hit["seq"] >= first_tail["seq"]:
            warn("LATE_REMOTE_WITNESS", peer, hit, True)
        if q.get("route") in muzzle_routes:
            continue
        if not isinstance(q.get("route"), str) or not all(type(q.get(k)) is int for k in ("entityId", "visualId")):
            continue  # WRONG_REMOTE_WITNESS above
        key = q["route"], q["entityId"]
        if key in seen:
            warn("DUPLICATE_REMOTE_WITNESS", peer, hit, True)
        seen.add(key)
        visuals.add(q["visualId"])
    # The probe retains one sourceShot for a non-drawing stream, not one per
    # birth. A lease alongside discrete shots (e.g. #345) never excuses a gap.
    non_drawing = continuous and bool(flight) and not seen and all(
        x["payload"].get(k) == 0 for x in flight for k in ("drawable", "shot77", "mesh79"))
    if non_drawing and "sourceShot" in proof:
        seen.add(("shadow_projectile", proof["sourceShot"]["entityId"]))
    lease_only = (non_drawing and leased and "sourceShot" in proof and "muzzle" in proof
                  and all(x["payload"].get("gunBound") is True and x["payload"].get("continuous") is True for x in flight))
    proof["conservation"] = {"mode": "muzzle_lease" if lease_only else "per_entity",
                             "ownerBirths": births, "stopBirths": at_stop,
                             "remoteEntities": len(seen), "remoteVisuals": len(visuals)}
    if quiet and quiet["payload"].get("valid") is not True:
        warn("OWNER_BIRTHS_UNVERIFIED", actor, quiet)
    if tail_end and tail_end["payload"].get("presented") is False:
        warn("PRESENTATION_REJECTED", peer)
    beam_births = quiet["payload"].get("beamBirths", 0) if quiet else 0
    beam_peak = quiet["payload"].get("beamCount", 0) if quiet else 0
    beams = len({(q.get("route"), q.get("entityId")) for q in (r["payload"] for r in hits) if beam_witness(q)})
    if quiet and not beam_history(by_role[actor], stop, quiet):
        warn("BEAM_EVENT_MISMATCH", actor, red=True)
    proof["conservation"].update(beamBirths=beam_births, beamCount=beam_peak, remoteBeams=beams)
    if not integral(beam_births) or not integral(beam_peak) or beam_peak > beam_births:
        warn("BEAM_LIFETIME_UNPROVEN", actor)
    elif beam_births or beams:
        if not stop or not 0 < beam_peak <= beam_births:
            warn("BEAM_LIFETIME_UNPROVEN", actor)
        if beams != beam_births:
            warn("BEAM_COUNT_MISMATCH", peer, red=True)
    if not integral(births) or not (births or beam_births) or not integral(at_stop) or not fire:
        warn("SHOT_COUNT_UNPROVEN", actor)
    elif at_stop > births:
        warn("OWNER_BIRTH_COUNT_RESET", actor, quiet, True)
    elif not lease_only and len(seen) - beams != births:
        warn("SHOT_COUNT_MISMATCH", peer, red=(bool(seen) or "sourceShot" in proof) and not (non_drawing and leased))
    occupation = visual_occupation(by_role[actor], by_role[peer], hits, resolved)
    for issue in occupation:
        warn(issue, peer, red=issue.startswith("CONCURRENT_"))
    if integral(births) and integral(beam_births):
        subordinate = trail_ownership(by_role[actor], by_role[peer], resolved, expected_slot)
        primary = {q.get("entityId") for q in (r["payload"] for r in hits)
                   if q.get("route") in ("mesh79_generic", "mesh79_primary") and beam_witness(q)}
        samples_primary = {}
        for r in by_role[peer]:
            q = r["payload"]
            if (r["type"] == "mesh_view" and q.get("ownerSlot") == expected_slot and q.get("primary") is True
                    and q.get("drawing") is True and q.get("key") in primary):
                samples_primary.setdefault((r.get("frame"),q.get("phase")),set()).add(q["key"])
        for row in flight:
            p = row["payload"]
            counts = [p.get(k) for k in ("shadow", "shot77", "mesh79")]
            if not all(integral(n) for n in counts):
                continue
            certified = len(subordinate.get((row.get("frame"), p.get("phase")), ()))
            # Only a causally verified primary beam can use the beam budget.
            if not births and not beam_births and not counts[2]:
                continue  # no emission proof: preserve SHOT_COUNT_UNPROVEN rather than invent a birth
            beam_budget = min(beam_births, len(samples_primary.get((row.get("frame"), p.get("phase")), ())))
            if sum(counts) - min(counts[2], certified + beam_budget) > births:
                warn("REMOTE_PEAK_EXCEEDS_BIRTHS", peer, row, True)
                break
    valid_tail = (tail_start and tail_end and len(final) == 1 and armed[peer]
                  and armed[peer]["seq"] < tail_start["seq"] < final[0]["seq"] < tail_end["seq"]
                  and span(tail_start, tail_end) >= 1999 and tail_end["payload"].get("valid") is True
                  and integral(tail_end["payload"].get("realMs"), 2000)
                  and integral(tail_end["payload"].get("simMs"), 800))
    if not valid_tail:
        warn("TAIL_WINDOW_UNPROVEN", peer)
    else:
        p = final[0]["payload"]
        proof.update(tail=p, tailSeq=final[0]["seq"], realMs=tail_end["payload"]["realMs"],
                     simMs=tail_end["payload"]["simMs"])
        if owner_ok:
            proof["quietSeq"] = quiet["seq"]
            late = samples(peer, "late", epoch)
            if not late:
                warn("MISSING_LATE_CENSUS", peer)
            for later in late:
                q = later["payload"]
                if (later["seq"] <= tail_end["seq"] or
                        decision[peer] and later["seq"] >= decision[peer]["seq"]):
                    warn("TAIL_ORDER", peer, later, True)
                if any(integral(q.get(k), 1) for k in ("alive", "drawable", "shadow", "shot77", "mesh79")):
                    warn("RESIDUAL_PROJECTILE", peer, later, True)
                if integral(q.get("muzzle"), 1):
                    warn("RESIDUAL_MUZZLE_VFX", peer, later, True)
                if not clear(later, True):
                    warn("TAIL_REAPPEARED", peer, later)
            if any(integral(p.get(k), 1) for k in ("alive", "drawable", "shadow", "shot77", "mesh79")):
                warn("RESIDUAL_PROJECTILE", peer, final[0], True)
            if integral(p.get("muzzle"), 1):
                warn("RESIDUAL_MUZZLE_VFX", peer, final[0], True)
        if any(p.get(k) != tail_end["payload"].get(k) for k in ("alive", "muzzle")):
            warn("TAIL_COUNT_MISMATCH", peer, final[0], True)
        if (len(tail) < 3 or not all(tail_start["seq"] < x["seq"] < final[0]["seq"] for x in tail)
                or span(tail[-3], tail[-1]) < 198 or not all(clear(x, True) for x in tail[-3:] + final)
                or not integral(tail_end["payload"].get("zeros"), 3)):
            warn("TAIL_NOT_STABLY_CLEAR", peer)
        if decision[peer] and tail_end["seq"] >= decision[peer]["seq"]:
            warn("PREMATURE_TAIL_DECISION", peer, tail_end, True)
    if not decisions or decisions[0].get("outcome") != "clear":
        warn("TAIL_NOT_RELEASED", str(decisions[0].get("outcome")) if decisions else "missing")
    return dict(caseId=tag, actor=actor, status=worst(issues), issues=issues, witness=proof)


def root_motion(rows, stage="body"):
    """Return clips with consecutive root motion, and positive stall/mismatch evidence."""
    clips, faults = set(), []
    last = None
    changes = 0
    for row in rows:
        p = row["payload"]
        if p.get("invalidClip") is True or (p.get("valid") is True and p.get("visible") is True
                and (p.get("sameCollection") is False or p.get("spriteId") != p.get("expectedId"))):
            faults.append(f"INVALID_ROOT_POSE seq={row['seq']}")
        clip, n, frame, fps = p.get("clip"), p.get("frames"), p.get("currentFrame"), p.get("fps")
        ids = tuple(p.get(k) for k in ("body", "animator", "library"))
        if not (all(type(i) is int and i != 0 for i in ids)
                and isinstance(clip, str) and clip and integral(row.get("frame")) and integral(p.get("simMs"))
                and integral(n, 2) and integral(frame) and frame < n
                and integral(p.get("spriteId")) and p["spriteId"] == p.get("expectedId")
                and p.get("sameCollection") is True and p.get("visible") is True and p.get("valid") is True
                and type(fps) in (int, float) and .0001 < fps <= 1000
                and (stage not in ("walk", "rewalk") or any(k in clip.lower() for k in ("walk", "run", "move")))
                and (stage != "roll" or any(k in clip.lower() for k in ("roll", "dodge")))):
            last = None
            continue
        key = ids + (clip, n)
        playing = p.get("playing") is True and p.get("paused") is False
        if last != (key, row["frame"] - 1):
            since, changes, start, stalled = p["simMs"], 0, p["spriteId"], False
        elif playing and prev_playing and last_pose[0] != frame and last_pose[1] != p["spriteId"]:
            since, changes = p["simMs"], changes + 1
            if changes >= 2 and (n != 2 or p.get("wrap") != "PingPong" or p["spriteId"] == start):
                clips.add(clip)
        elif p["simMs"] - since > max(500, 3000 / fps) and not stalled:
            faults.append(f"ROOT_FROZEN {clip} seq={row['seq']} frame={row['frame']}")
            stalled = True
        last, last_pose, prev_playing = (key, row["frame"]), (frame, p["spriteId"]), playing
    return clips, faults


def grade_replica_progress(pair, wire, field="wireId"):
    moving, faults = {}, {}
    for role in ROLES:
        samples = pair[role]
        ids = {r["payload"].get("object") for r in samples if type(r["payload"].get("object")) is int}
        if (any(r["payload"].get(field) != wire for r in samples) or len(ids) > 1):
            return "RED", role + ": WRONG_ROOT_BINDING"
        if not ids or 0 in ids:
            return "YELLOW", role + ": NO_ROOT_BINDING"
        moving[role], faults[role] = root_motion(samples)
    for role in ROLES:
        for issue in faults[role]:
            if issue.startswith("INVALID") or (role == "client" and any(
                    issue.startswith(f"ROOT_FROZEN {clip} ") for clip in moving["host"])):
                return "RED", role + ": " + issue
    if not moving["host"].intersection(moving["client"]):
        return "YELLOW", "ROOT_PROGRESS_UNPROVEN"
    return "GREEN", "paired root frame + sprite advance"


def grade_ghost_library(streams, actor, slot):
    """#607 is a costume test, not a projectile or companion-count test."""
    tag = "mask-" + actor
    peer = "client" if actor == "host" else "host"
    stages = ("base", "wear", "walk", "roll", "restore", "rewalk")
    def events(role, name):
        return [row for row in streams[role] if row["type"] == "reg4_" + name and row["payload"].get("tag") == tag]
    actions = events(actor, "mask")
    if events(peer, "mask") or events(actor, "body"):
        return "RED", "WRONG_GHOST_OWNER"
    if len(actions) != 1 or not integral(slot) or (slot == 0) != (actor == "host"):
        return "YELLOW", "MISSING_MASK_ACTION_OR_SLOT"
    a = actions[0]["payload"]
    if (a.get("slot") != slot or a.get("pickupId") != 607 or
            any(a.get(k) is not True for k in ("picked", "rolled", "dropped"))
            or type(a.get("distance")) not in (int, float) or a["distance"] < 1.5):
        return "RED", "MASK_ACTION_FAILED"
    requested, bodies = events(actor, "actor_pose"), events(peer, "body")
    order = []
    for row in bodies:
        p = row["payload"]
        if p.get("slot") != slot:
            return "RED", "GHOST_SLOT_MISMATCH"
        if p.get("invalidClip") is True or (p.get("visible") is True and
                (p.get("valid") is False or p.get("inLibrary") is False or p.get("sameCollection") is False
                 or p.get("spriteId") != p.get("expectedId"))):
            return "RED", f"INVALID_GHOST_POSE seq={row['seq']}"
        if not order or p.get("stage") != order[-1]:
            order.append(p.get("stage"))
    if order != list(stages) or [r["payload"].get("stage") for r in requested] != list(stages):
        return "YELLOW", "MISSING_GHOST_STAGE"
    libraries = {}
    for stage, request in zip(stages, requested):
        worn = stage in ("wear", "walk", "roll")
        if request["payload"].get("requestedMask") is not worn or request["payload"].get("slot") != slot:
            return "RED", "WRONG_REQUESTED_MASK: " + stage
        rows = [r for r in bodies if r["payload"]["stage"] == stage]
        p = rows[-1]["payload"]  # never substitute the last good pose
        if p.get("visible") is False or p.get("masked") is not worn:
            return "RED", "GHOST_BLANK_OR_WRONG_LIBRARY: " + stage
        if (not all(p.get(k) is True for k in ("texture", "inLibrary", "sameCollection", "valid", "visible"))
                or not all(type(p.get(k)) is int and p[k] != 0 for k in ("library", "body", "animator", "ghost"))
                or not integral(p.get("spriteId")) or not integral(p.get("expectedId"))
                or not integral(p.get("frames"), 1) or not integral(p.get("currentFrame")) or p["currentFrame"] >= p["frames"]):
            return "YELLOW", "UNPROVEN_GHOST_POSE: " + stage
        library = libraries.setdefault(worn, p["library"])
        if library != p["library"] or (worn and libraries[False] == library):
            return "RED", "GHOST_LIBRARY_NOT_SWITCHED_OR_RESTORED: " + stage
        if stage in ("walk", "roll", "rewalk"):
            clips, failures = root_motion([r for r in rows if r["payload"].get("library") == library
                                           and r["payload"].get("masked") is worn], stage)
            if failures:
                return "RED", failures[0]
            if not clips:
                return "YELLOW", "GHOST_MOTION_UNPROVEN: " + stage
    return "GREEN", "mask swap / walk / roll / restore / rewalk"


PICKUP_AUDIO = {67: "Play_OBJ_key_pickup_01", 147: "Play_OBJ_key_pickup_01",
                68: "Play_OBJ_coin_small_01", 70: "Play_OBJ_coin_medium_01", 74: "Play_OBJ_coin_large_01"}


def grade_pickup_audio(pid, actor, logs, records, issues, witness):
    sound = PICKUP_AUDIO[pid]
    for role in ROLES:
        r = records[role]
        if not all(k in r for k in ("case_begin", "pickup_bound", "pickup_observed", "case_end")):
            note(issues, "YELLOW", role + ": AUDIO_BOUNDARY")
            continue
        bound = r["pickup_bound"]["payload"]
        calls = [x for x in logs[role] if x["type"] == "pickup_audio" and
                 (r["case_begin"]["seq"] < x["seq"] < r["case_end"]["seq"]
                  or x["payload"].get("caseId") == bound.get("caseId"))]
        cap = [x for x in logs[role] if x["type"] == "pickup_audio_ready"
               and x["payload"].get("version") == 2 and x["payload"].get("overloads") == 6
               and x["seq"] < r["case_begin"]["seq"]]
        complete = len(cap) == 1 and not any(x["type"] == "probe_hook_warn" and
                    x["payload"].get("hook") in ("audio_event", "event_queue", "flush_error") for x in logs[role])
        if not complete:
            note(issues, "YELLOW", role + ": PICKUP_AUDIO_HOOK")
        witness[role]["pickup_audio"] = [x["seq"] for x in calls]
        if len(calls) != int(role == actor):
            note(issues, "RED" if calls or (complete and r["pickup_observed"]["payload"].get("contact") is True) else "YELLOW",
                 f"{role}: PICKUP_AUDIO_COUNT expected {int(role == actor)} {sound}, got {len(calls)}")
            continue
        if not calls:
            continue
        row, attempt = calls[0], r.get("pickup_attempt")
        q = row["payload"]
        if (q.get("eventName") != sound or q.get("role") != actor or q.get("executedOriginal") is not True
                or not integral(q.get("playingId")) or not attempt
                or not attempt["seq"] < row["seq"] < r["pickup_observed"]["seq"]):
            note(issues, "RED", f"{role}: WRONG_PICKUP_AUDIO seq={row['seq']} expected {sound}")
        fields = ("caseId", "actorSlot", "objectId", "netId", "pickupObjectId", "targetNetId")
        if (not integral(q.get("callChain"), 1) or type(bound.get("playerEmitter")) is not int
                or not bound.get("playerEmitter") or any(k not in q for k in fields)):
            note(issues, "YELLOW", role + ": UNBOUND_PICKUP_AUDIO")
        elif q.get("emitterId") != bound["playerEmitter"] or any(q[k] != bound.get(k) for k in fields):
            note(issues, "RED", f"{role}: WRONG_PICKUP_EMITTER_OR_TRANSACTION seq={row['seq']}")
        witness[role]["playingId"] = q.get("playingId")
