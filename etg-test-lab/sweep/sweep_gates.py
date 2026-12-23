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


class RoleErrors(list):
    """Legacy string list with a lossless, optional one-for-one source index."""
    def __init__(self):
        super().__init__()
        self.records = []


def read_role(root, role, *, grade_events=True, structured=False):
    """Check both archived text logs as well as every NDJSON line, even outside a case."""
    rows, errors = [], RoleErrors() if structured else []
    originals = {}

    def add(detail, kind, line=None, raw=None, row=None, level=None):
        errors.append(detail)
        if structured:
            row = row or {}
            errors.records.append(dict(detail=detail, kind=kind, file=src.name, line=line,
                                       raw=raw, role=role, seq=row.get("seq"), frame=row.get("frame"),
                                       severity=level or row.get("payload", {}).get("level") or
                                       ("Error/Fatal" if row.get("type") == "bepinex_error" else "error"),
                                       event=row.get("type"), mirrorSeq=None))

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
                            if not match and structured and not noise.enabled:
                                match = re.search(r"XInputInterface32\.dll'.*expected x64 architecture|\[Steamworks\.NET\] SteamAPI_Init\(\) failed\.", line)
                            if match:
                                add(f"{at}: {match.group()}", "text", n, line.rstrip("\r\n"),
                                    level=match.group())
                            continue
                        row = strict_json(line)
                        if not (isinstance(row, dict) and row.get("role") == role and
                                type(row.get("seq")) is int and isinstance(row.get("payload"), dict)
                                and isinstance(row.get("type"), str) and row["type"].strip()):
                            raise ValueError("invalid event envelope")
                        if row["seq"] != n:
                            add(f"{at}: unexpected seq={row['seq']}", "invalid", n, line.rstrip("\r\n"), row)
                        if structured and grade_events and row_error(row):
                            originals[len(rows)] = (n, line.rstrip("\r\n"))
                        rows.append(row)
                    except (ValueError, RecursionError) as exc:
                        add(f"{at}: invalid input: {exc}", "invalid", n,
                            raw.decode("utf-8", errors="backslashreplace").rstrip("\r\n"))
                if suffix == "events.ndjson":
                    ignored = noise.events(rows)
                    if grade_events:
                        for i, row in enumerate(rows):
                            if i not in ignored and row_error(row):
                                ln, original = originals.get(i, (row["seq"], None))
                                add(f"{src.name}:{row['seq']}: {row['type']} seq={row['seq']}", "event", ln, original, row)
                if not present:
                    add(f"{src.name}: empty evidence", "invalid")
        except (OSError, ValueError) as exc:
            add(f"{src.name}: {exc}", "invalid")
    if structured:
        events = {e["line"]: e for e in errors.records if e["kind"] == "event" and e["line"] == e["seq"]}
        for n, e in events.items():
            peer = events.get(n + 1)
            if e["event"] != "bepinex_error" or not peer or peer["event"] != "unity_error":
                continue
            a, b = strict_json(e["raw"]), strict_json(peer["raw"])
            msg = a["payload"].get("message")
            if (isinstance(msg, str) and set(a) == set(b) == PROBE_FIELDS and
                    a["payload"] == {"message": msg} and
                    b["payload"] == {"level": "Error", "message": msg, "stack": ""} and
                    all(type(x["frame"]) is int and x["frame"] >= 0 and type(x["floor"]) is int and
                        (x["room"] is None or isinstance(x["room"], str)) and
                        type(x["tMonoMs"]) in (int, float) and x["tMonoMs"] >= 0 for x in (a, b)) and
                    all(a[k] == b[k] for k in ("role", "frame", "floor", "room")) and
                    0 <= b["tMonoMs"] - a["tMonoMs"] <= 1):
                e["mirrorSeq"], peer["mirrorSeq"] = n + 1, n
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


def _derived_births(owner, peer, tag, slot, gun, direct_count, armed, quiet, warn):
    """Only a native root or a proven child can own an edge. Captures are joins, never births."""
    from collections import Counter, defaultdict, deque

    roots, parents, children = Counter(), {}, defaultdict(list)
    edges = [r for r in owner if r["type"] == "shot_derived"]
    candidates = [r for r in peer if r["type"] == "shot77_candidate"]
    if not edges:
        if candidates:
            warn("DERIVED_RELAY_UNPROVEN", red=True)
        return set(), {}, {}, []
    scoped = lambda p: (p.get("caseId") == tag and
                        ("actorSlot" not in p or type(p["actorSlot"]) is int and p["actorSlot"] == slot))
    boundaries = [r for r in owner if r["type"] in ("case_begin", "gun_begin")]
    # A missing retirement witness cannot erase already observed, bounded births.
    end = quiet or next((r for r in owner if r['type'] in ('owner_unproven', 'case_end', 'gun_end')
                         and scoped(r['payload']) and _same_birth_scope(r, armed, slot)), None)
    by_child_gen = defaultdict(set)
    for r in owner:
        p = r["payload"]
        if (r["type"] == "shot_native" and scoped(p) and p.get("gun") == gun
                and _body_id(p.get("instance")) and integral(p.get("borrowGen"), 1)
                and armed and end and armed["seq"] < r["seq"] < end["seq"]):
            if (len(boundaries) != 1 or not _same_birth_scope(r, boundaries[0], slot)
                    or not -(2**31) <= p["instance"] < 2**31 or p["borrowGen"] >= 2**31):
                warn("INVALID_NATIVE_ROOT", row=r, red=True)
                continue
            key = p["instance"], p["borrowGen"]
            roots[key] += 1
            by_child_gen[key[1]].add(key)
    if (direct_count is not None and len(roots) != direct_count) or any(n != 1 for n in roots.values()):
        warn("DIRECT_BIRTHS_UNPROVEN", red=True)
    for r in edges:
        p = r["payload"]
        parent = p["parentInstance"], p["parentBorrowGen"]
        child = p["childInstance"], p["childBorrowGen"]
        if (not scoped(p) or p["gun"] != gun or not armed or not end
                or not armed["seq"] < r["seq"] < end["seq"]
                or len(boundaries) != 1 or not _same_birth_scope(r, boundaries[0], slot)
                or parent[0] == child[0] or parent[1] == child[1]):
            warn("INVALID_DERIVED_EDGE", row=r, red=True)
            continue
        by_child_gen[parent[1]].add(parent)
        by_child_gen[child[1]].add(child)
        if child in parents:
            warn("DUPLICATE_DERIVED_CHILD", row=r, red=True)
            parents[child] = None
            continue
        parents[child] = parent
        children[parent].append(child)
    for identities in by_child_gen.values():
        if len(identities) > 1:
            warn("CONFLICTING_CHILD_GENERATION", red=True)
            for child in identities:
                if child in parents:
                    parents[child] = None
                roots.pop(child, None)
    # A direct callback overlapping an edge does not legitimize a cycle.
    ready = deque(k for k, n in roots.items() if n == 1 and k not in parents)
    derived = set()
    while ready:
        parent = ready.popleft()
        for child in children[parent]:
            if parents[child] == parent:
                derived.add(child)
                ready.append(child)
    if len(derived) != len(parents):
        warn("INVALID_DERIVED_EDGE", red=True)
        warn("DERIVED_PARENT_UNPROVEN", red=True)
    extra = derived - roots.keys()
    binds, inverse, templates = defaultdict(set), defaultdict(set), defaultdict(set)
    sent = {r["payload"].get("wire") for r in owner if r["type"] == "shot_sent" and scoped(r["payload"])
            and _same_birth_scope(r, armed, slot) and end and armed["seq"] < r["seq"] < end["seq"]}
    for r in owner:
        p = r["payload"]
        if r["type"] not in ("shot_capture", "shot_source_wire"):
            continue
        k, w = (p.get("instance"), p.get("borrowGen")), p.get("wire")
        if (scoped(p) and _same_birth_scope(r, armed, slot) and integral(w, 1)
                and end and armed["seq"] < r["seq"] < end["seq"]):
            if r["type"] == "shot_capture":
                # PublishFrozen may follow the child callback; its envelope and payload
                # still name the SAME original owner frame, never the receiver clock.
                native = p.get("nativeFrame")
                if (not integral(native) or native != r["frame"]
                        or not armed["frame"] <= native <= end["frame"]):
                    warn("INVALID_DERIVED_CAPTURE", row=r, red=True)
                    continue
                templates[w].add(p.get("template"))
            binds[w].add(k)
            inverse[k].add(w)
    extra_wires = {w for w, keys in binds.items() if len(keys) == 1
                   for k in keys if k in extra and len(inverse[k]) == 1}
    begin = next((r for r in peer if r["type"] == "gun_armed"), None)
    tail = next((r for r in peer if r["type"] == "tail_begin"), None)
    if not (begin and armed and armed.get("room") and begin.get("room") == armed["room"]):
        warn("DERIVED_ROOM_UNPROVEN", red=True)
        return derived, extra, {}, []

    def active(r):
        return (tail and begin["seq"] < r["seq"] < tail["seq"]
                and _same_birth_scope(r, begin, slot) and scoped(r["payload"]))
    retire = {}
    for r in peer:
        if r["type"] == "shot_visual_retired" and _same_birth_scope(r, begin, slot):
            retire.setdefault(r["payload"].get("wire"), r["seq"])
    # The leg admits formal shot77 frames before either entity or derived-peak accounting.
    formal = {p["entityId"]: p["visualId"] for r in peer if r["type"] == "client_sync_witness" and active(r)
              and (p := r["payload"]).get("route") == "shot77" and p.get("remoteSlot") == slot
              and p.get("pickupObjectId") == gun and p.get("entityId") in extra_wires
              and r["seq"] < retire.get(p["entityId"], float("inf"))}
    if any(templates[w] != {gun} for w in formal):
        warn("CONFLICTING_DERIVED_TEMPLATE", red=True)
    hits = dict(formal)
    candidate_frames = {}
    accepted = []
    for row in candidates:
        p = row["payload"]
        w, tpl, vis = p["wire"], p["template"], p["visual"]
        if (not active(row) or p["remoteSlot"] != slot or tpl == gun or w not in extra_wires
                or w not in sent or templates[w] != {tpl} or w in hits
                or not begin["frame"] <= row["frame"] <= tail["frame"]
                or row["seq"] >= retire.get(w, float("inf"))):
            warn("INVALID_DERIVED_CANDIDATE", row=row, red=True)
            continue
        hits[w] = vis
        candidate_frames[w] = row["frame"]
        accepted.append(row)
    if len(hits) != len(extra):
        warn("DERIVED_RELAY_UNPROVEN", red=True)
    # A new child is not a blanket credit for an unrelated census peak.
    # Bind observations to this receiver frame and to the actual certified wire.
    per_frame = defaultdict(set)
    census_phases = defaultdict(set)
    for r in peer:
        if r["type"] == "shot_census" and active(r):
            census_phases[r["frame"]].add(r["payload"].get("phase"))
    for r in peer:
        p = r["payload"]
        if r["type"] != "shot_visual" or p.get("drawing") is not True or p.get("wire") not in hits:
            continue
        phases = census_phases[r["frame"]]
        w = p["wire"]
        if (not active(r) or r["seq"] >= retire.get(w, float("inf")) or p.get("visual") != hits[w]
                or not integral(p.get("template")) or templates[w] != {p["template"]}
                or not begin["frame"] <= r["frame"] <= tail["frame"]
                or (w not in formal and (r["frame"] < candidate_frames[w]
                    or p.get("phase") not in ("fire", "drain") or p.get("phase") not in phases))):
            warn("INVALID_DERIVED_DRAW", row=r, red=True)
            continue
        if "phase" in p:
            per_frame[r["frame"], p["phase"]].add(p["wire"])
        elif len(phases) == 1:
            per_frame[r["frame"], next(iter(phases))].add(p["wire"])
    return derived, extra, per_frame, accepted


def _same_birth_scope(row, boundary, slot):
    return (boundary is not None and all(row.get(k) == boundary.get(k) for k in ("floor", "room"))
            and all(k not in row["payload"] or type(row["payload"][k]) is int and row["payload"][k] == slot
                    for k in ("ownerSlot", "actorSlot", "remoteSlot", "slot")))


def _registered_trail_hit(owner, peer, hit, slot, armed, observer):
    q=hit["payload"]
    if not armed or not observer or not _same_birth_scope(hit,observer,slot):
        return False
    source,gen,shot,mesh,part,visual=(q.get(k) for k in
        ("sourceShot","borrowGen","entityId","meshWire","part","visualId"))
    if not (_body_id(source) and integral(gen,1) and integral(shot,1) and integral(mesh,1)
            and integral(part) and part!=33 and _body_id(visual)):
        return False
    offer_epoch = q.get("offerEpoch")
    if not integral(offer_epoch, 1) or offer_epoch > 2:
        return False
    own = [r for r in owner if r["seq"] > armed["seq"] and _same_birth_scope(r, armed, slot)
           and r["payload"].get("caseId") == q.get("caseId")]
    offers = [r for r in own if r["type"] == "owner_quiet"
              and integral(r["payload"].get("epoch"), 1) and r["payload"]["epoch"] == offer_epoch]
    if len(offers) != 1 or offers[0]["payload"].get("valid") is not True:
        return False
    # Driver publishes once at this quiet, before sampling owner_wait.
    own = [r["payload"] | {"kind": r["type"], "seq": r["seq"]} for r in own if r["seq"] < offers[0]["seq"]]
    def sources(kind):
        return [p for p in own if p["kind"]==kind and p.get("instance")==source and p.get("borrowGen")==gen]
    reg=[p for p in own if p["kind"]=="trail_component_register" and p.get("boundWire")==mesh]
    if (len(sources("shot_native"))!=1 or len(reg)!=1 or reg[0].get("ownerSlot")!=slot
            or (reg[0].get("sourceShot"),reg[0].get("borrowGen"),reg[0].get("boundPart"))!=(source,gen,part)
            or any([p.get("wire") for p in sources(kind)]!=[shot] for kind in ("shot_capture","shot_source_wire"))
            or not integral(reg[0].get("trailEpoch"),1)
            or not any(p["kind"]=="owned_trail_terminal" and p["seq"]>reg[0]["seq"]
                and integral(p.get("trailEpoch"),1) and all(p.get(k)==reg[0].get(k)
                for k in ("sourceShot","borrowGen","trail","trailEpoch","boundWire","boundPart","boundFilter")) for p in own)):
        return False
    seen=[r for r in peer if r["seq"]>observer["seq"] and _same_birth_scope(r,observer,slot)
          and r["payload"].get("caseId")==q.get("caseId")]
    tail = min((r for r in seen if r["type"] == "tail_begin" and r["seq"] > hit["seq"]),
               key=lambda r: r["seq"], default=None)
    if not tail or not integral(tail["payload"].get("epoch"), 1) or tail["payload"]["epoch"] != offer_epoch:
        return False
    views=[r for r in seen if r["type"]=="mesh_view" and r["payload"].get("ownerSlot")==slot
           and r["payload"].get("key")==mesh]
    ends=[r for r in seen if r["type"]=="mesh_end" and r["payload"].get("ownerSlot")==slot
          and r["payload"].get("wire")==mesh]
    return (len(ends)==1 and ends[0]["payload"].get("part")==part and ends[0]["seq"]<hit["seq"]
        and all(r["seq"]<ends[0]["seq"] and r["payload"].get("renderer")==visual
                and r["payload"].get("part")==part and r["payload"].get("primary") is False for r in views)
        and any(r["payload"].get("phase")=="fire" and r["payload"].get("drawing") is True
                and integral(r["payload"].get("vertices"),1) and integral(r["payload"].get("effectiveIndices"),1) for r in views)
        and any(r["type"]=="shot_visual" and r["seq"]<hit["seq"] and r["payload"].get("phase")=="fire"
                and r["payload"].get("wire")==shot and r["payload"].get("template")==q.get("pickupObjectId") for r in seen))


def _shot_mesh_parts(owner, peer, gun, slot, derived, armed, quiet, peer_armed, flight, warn):
    """Credit particular receiver parts, not an extra projectile or an arbitrary mesh budget."""
    from collections import Counter, defaultdict
    if not armed or not quiet or not peer_armed:
        return {}
    born, source_wires, wire_sources = Counter(), defaultdict(set), defaultdict(set)
    links, trails = defaultdict(set), defaultdict(set)
    for r in owner:
        p, kind = r["payload"], r["type"]
        if kind == "owned_trail_sample" and p.get("ownerVerified") is True:
            trails[p.get("wire"), p.get("part")].add((p.get("sourceShot"), p.get("borrowGen")))
        if not armed["seq"] < r["seq"] < quiet["seq"] or not _same_birth_scope(r, armed, slot):
            if kind == "mesh_source_wire":
                warn("INVALID_MESH_SOURCE_SCOPE", row=r, red=True)
            continue
        key = p.get("instance"), p.get("borrowGen")
        if kind == "shot_native" and p.get("gun") == gun and _body_id(key[0]) and integral(key[1], 1):
            born[key] += 1
        if kind in ("shot_capture", "shot_source_wire"):
            source_wires[key].add(p.get("wire"))
            wire_sources[p.get("wire")].add(key)
        if kind == "mesh_source_wire":
            links[p["meshWire"], p["part"]].add((p["sourceShot"], p["borrowGen"], p["filter"]))
    chain_bind, source_ops, op_sources = defaultdict(list), defaultdict(set), defaultdict(set)
    shadow_ops, shadow_hits = defaultdict(list), defaultdict(set)
    for r in owner:
        q=r["payload"]
        if not armed["seq"] < r["seq"] < quiet["seq"] or not _same_birth_scope(r,armed,slot) or q.get("caseId")!=armed["payload"].get("caseId"): continue
        if r["type"]=="chain_mesh_conflict": warn("CHAIN_MESH_REUSED", row=r, red=True)
        if r["type"] in {"chain_mesh_birth","chain_source_operation"} and (not _body_id(q.get("sourceShot"))
                or not integral(q.get("borrowGen"),1) or (r["type"]=="chain_mesh_birth" and
                (not integral(q.get("meshWire"),1) or not _body_id(q.get("filter"))))):
            warn("CHAIN_MESH_ADMISSION_UNPROVEN",row=r,red=True)
            continue
        if r["type"]=="chain_mesh_birth":
            chain_bind[q.get("meshWire")].append((q.get("sourceShot"),q.get("borrowGen"),q.get("filter"),q.get("leaseEpoch"),q.get("part")))
        if r["type"]=="chain_source_operation" and integral(q.get("operationId"),1) and q["operationId"]<=65535:
            sk=q.get("sourceShot"),q.get("borrowGen")
            source_ops[sk].add(q["operationId"]); op_sources[q["operationId"]].add(sk)
    for r in peer:
        q=r["payload"]
        if r["seq"]<=peer_armed["seq"] or not _same_birth_scope(r,peer_armed,slot) or q.get("caseId")!=peer_armed["payload"].get("caseId"): continue
        if r["type"]=="chain_shadow_birth" and (not integral(q.get("operationId"),1) or q["operationId"]>65535
                or not _body_id(q.get("instance")) or not integral(q.get("borrowGen"),1)):
            warn("CHAIN_SHADOW_BIRTH_UNPROVEN",row=r,red=True)
            continue
        if r["type"]=="chain_shadow_birth":
            shadow_ops[q.get("operationId")].append((q.get("instance"),q.get("borrowGen")))
        if r["type"]=="client_sync_witness" and q.get("route")=="shadow_projectile" and q.get("pickupObjectId")==gun:
            shadow_hits[q.get("entityId")].add(q.get("visualId"))
    for r in peer:
        q=r["payload"]
        if r["type"]=="mesh_view" and q.get("part")==33 and q.get("ownerSlot")==slot and (q.get("key"),33) not in links:
            warn("CHAIN_MESH_ADMISSION_UNPROVEN",row=r,red=True)
    if not links:
        return {}
    filter_parts = defaultdict(set)
    for part_key, sources in links.items():
        for source in sources:
            filter_parts[source].add(part_key)
    for key in derived:
        born.setdefault(key, 1)
    generations = defaultdict(set)
    for instance, gen in born:
        generations[gen].add(instance)
    evidence, draws, meshes, ends = defaultdict(set), defaultdict(set), defaultdict(list), defaultdict(list)
    phases = defaultdict(set)
    for r in flight:
        phases[r["frame"]].add(r["payload"]["phase"])
    decision = next((r for r in peer if r["type"] == "gun_decision"), None)
    clears = []
    mesh_only_frames = {(r["frame"], r["payload"]["phase"]) for r in flight
                        if r["payload"].get("shot77") == 0}
    renderer_keys = defaultdict(set)
    shot_parents, shadow_parents = defaultdict(list), defaultdict(list)
    for r in peer:
        p, kind = r["payload"], r["type"]
        if not _same_birth_scope(r, peer_armed, slot):
            continue
        if (kind == "client_sync_witness" and p.get("route") == "shot77"
                and p.get("remoteSlot") == slot and p.get("pickupObjectId") == gun):
            evidence[p["entityId"]].add(p["visualId"])
        if p.get("caseId") == peer_armed["payload"].get("caseId"):
            at = r["frame"], p.get("phase")
            if kind == "shot_visual":
                shot_parents[at + (p.get("wire"),)].append(p)
            if kind == "shot_view":
                shadow_parents[at + (p.get("instance"),)].append(p)
        if kind == "shot_visual" and p.get("drawing") is True:
            phase = p.get("phase")
            if phase is None and len(phases[r["frame"]]) == 1:
                phase, = phases[r["frame"]]
            draws[r["frame"], phase, p.get("wire")].add(p.get("visual"))
        if kind == "mesh_view" and p.get("ownerSlot") == slot:
            meshes[p.get("key")].append(r)
            if _body_id(p.get("renderer")):
                renderer_keys[r["frame"], p["renderer"]].add((p.get("key"), p.get("part")))
        if kind == "mesh_end" and p.get("ownerSlot") == slot:
            ends[p.get("wire")].append(r)
        if (kind == "shot_census" and p.get("phase") in ("tail", "final", "late") and decision
                and r["seq"] < decision["seq"] and p.get("epoch") == decision["payload"].get("epoch")
                and p.get("mesh79") == 0):
            clears.append(r)
    credits = defaultdict(set)
    for (w, part), sources in links.items():
        if len(sources) != 1 or any(len(filter_parts[src]) != 1 for src in sources):
            warn("CONFLICTING_SHOT_MESH_BINDING", red=True)
            continue
        instance, gen, _ = next(iter(sources))
        key = instance, gen
        if (born[key] != 1 or generations[gen] != {instance} or len(source_wires[key]) > 1
                or trails[w, part] - {key}):
            warn("MESH_SOURCE_BORROW_UNPROVEN", red=True)
            continue
        shot = next(iter(source_wires[key]), None)
        shadow_anchor = None
        if part == 33:
            binds=chain_bind[w]
            if (len(binds)!=1 or binds[0][:3]!=(instance,gen,next(iter(sources))[2])
                    or not integral(binds[0][3],1) or binds[0][4]!=33):
                warn("CHAIN_MESH_ADMISSION_UNPROVEN",red=True)
                continue
            if shot is None:
                ops=source_ops[key]
                op=next(iter(ops),None)
                roots=shadow_ops[op]
                if (len(ops)!=1 or op_sources[op]!={key} or len(roots)!=1 or not _body_id(roots[0][0])
                        or not integral(roots[0][1],1) or shadow_hits[roots[0][0]]!={roots[0][0]}
                        or sum(1 for ls in shadow_ops.values() for x in ls if x[0]==roots[0][0])!=1):
                    warn("CHAIN_SHADOW_BIRTH_UNPROVEN",red=True)
                    continue
                shadow_anchor=roots[0]
        # A mesh-only route has no primary relay to align. Never fall back to it
        # when a shot77 is advertised, drawn, or counted in the candidate census.
        alternate = any(r["type"]=="client_sync_witness" and r["payload"].get("route")=="registered_trail"
                        and (r["payload"].get("entityId"),r["payload"].get("meshWire"),r["payload"].get("part"))==(shot,w,part)
                        and _registered_trail_hit(owner,peer,r,slot,armed,peer_armed) for r in peer)
        if ((shot is not None and (wire_sources[shot] != {key} or (len(evidence[shot]) != 1 and not alternate)))
                or (shot is None and (evidence or draws))):
            warn("MESH_SOURCE_RELAY_UNPROVEN", red=True)
            continue
        views = [r for r in meshes[w] if r["payload"].get("part") == part]
        if part==33:
            seqs=[(r["frame"],r["payload"].get("phase")) for r in views]
            gens=[r["payload"].get("generation") for r in views]
            if (len(set(seqs))!=len(seqs) or any(not integral(g,1) for g in gens) or gens!=sorted(gens)
                    or len(ends[w])!=1 or ends[w][0]["payload"].get("part")!=part
                    or {r["payload"].get("part") for r in meshes[w]}!={part}):
                warn("CHAIN_MESH_LIFETIME_CONFLICT",red=True)
                continue
        if (not views or any(r["payload"].get("primary") is not False for r in views)
                or len({r["payload"].get("renderer") for r in views}) != 1
                or not _body_id(views[0]["payload"].get("renderer"))
                or any(len(renderer_keys[r["frame"], r["payload"].get("renderer")]) > 1 for r in views)):
            warn("CONFLICTING_SHOT_MESH_BINDING", red=True)
            continue
        parts = {r["payload"].get("part") for r in meshes[w]}
        if any(not integral(r["payload"]["part"]) or r["payload"]["part"] not in parts
               for r in ends[w] if "part" in r["payload"]):
            warn("SHOT_MESH_WRONG_END", red=True)
            continue
        end = next((r for r in ends[w] if r["payload"].get("part", part if len(parts) == 1 else None) == part), None)
        if not end or any(r["seq"] >= end["seq"] or r["frame"] > end["frame"] for r in views):
            warn("SHOT_MESH_END_UNPROVEN_OR_REVIVED", red=True)
            continue
        if not any(r["seq"] > end["seq"] and r["frame"] > end["frame"] for r in clears):
            warn("SHOT_MESH_POST_END_CLEAR_UNPROVEN", red=True)
            continue
        for r in views:
            p = r["payload"]
            at = r["frame"], p.get("phase")
            if part == 33:
                if shadow_anchor is not None:
                    parents = shadow_parents[at + (shadow_anchor[0],)]
                    if any(q.get("kind") != "Projectile" or not integral(q.get("chainBorrowGen"), 1)
                           or q["chainBorrowGen"] != shadow_anchor[1] for q in parents):
                        warn("CHAIN_SHADOW_BORROW_CONFLICT", row=r, red=True)
                        continue
                else:
                    parents = shot_parents[at + (shot,)]
                if not any(q.get("drawing") is True for q in parents):
                    continue
                if any(not _body_id(q.get("renderer")) or q["renderer"] == p["renderer"] for q in parents):
                    warn("CHAIN_PARENT_RENDERER_UNPROVEN", row=r, red=True)
                    continue
                if p.get("drawing") is True and (not integral(p.get("vertices"), 1)
                                                  or not integral(p.get("effectiveIndices"), 1)):
                    warn("CHAIN_DRAW_GEOMETRY_UNPROVEN", row=r, red=True)
                    continue
            if (p.get("drawing") is True and
                    (at in mesh_only_frames if shot is None else draws[at + (shot,)] == evidence[shot])):
                credits[at].add((w, part))
    return credits


def visual_occupation(owner, peer, hits, gun, derived=(), *, template=None):
    """Use one role's frames; bridge roles only by wire, never by Unity id or clock."""
    if template is None:
        template = gun
    from collections import defaultdict
    intervals, expected = {}, defaultdict(set)
    source, borrow, bindings = {}, defaultdict(set), defaultdict(set)
    births = defaultdict(int)
    for row in owner:
        p = row["payload"]
        if row["type"] == "shot_native" and p.get("gun") == gun and integral(p.get("borrowGen"), 1):
            births[p.get("instance"), p["borrowGen"]] += 1
    for key in derived:
        births.setdefault(key, 1)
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
        if row["type"] != "shot_visual" or (p.get("template") != template and p.get("wire") not in source) or p.get("drawing") is not True:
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


def beam_view(q):
    # P3C emits GetType().Name. These legacy CLR relations are independently
    # established by FourPlayerMeshesScenario. Future subclasses require the
    # probe's actual (source is BeamController) result, never a suffix match.
    kind = q.get("kind")
    if not isinstance(kind, str) or not kind or kind == "Projectile":
        return False
    if "isBeamController" in q:
        return q["isBeamController"] is True
    return kind in ("BeamController", "BasicBeamController", "RaidenBeamController", "ReverseBeamController")


def beam_witness(q):
    return (beam_id(q.get("entityId")) and beam_id(q.get("visualId")) and isinstance(q.get("route"), str)
            and (q["route"] in BEAM_ROUTES or (q["route"] == "mesh79_generic" and q.get("primary") is True)))


def beam_id(value):
    return type(value) is int and value != 0


COUNT_IDS = {"beam_enter": ("instance",), "beam_leave": ("instance",),
             "shot_native": ("instance",), "client_sync_witness": ("entityId", "visualId"),
             "shot_visual_retired": ("wire", "visual"), "shot_visual": ("wire", "visual"),
             "mesh_view": ("key",), "mesh_end": ("wire",),
             "shot_capture": ("instance", "wire"), "shot_source_wire": ("instance", "wire")}


def invalid_count_identity(row):
    # Older mesh_view records lack renderer. They remain usable for the mesh
    # census, never as proof that two routes draw the same renderer.
    q, kind = row["payload"], row["type"]
    if any(not beam_id(q.get(k)) for k in COUNT_IDS.get(kind, ())):
        return True
    if kind == "shot_view" and any(k in q and not beam_id(q[k]) for k in ("instance", "object")):
        return True
    if kind in ("shot_view", "mesh_view"):
        # TraceNativeView omits drawing when renderer is null. An explicit
        # JSON null (or other non-boolean) for drawing is not that sentinel.
        drawing = q.get("drawing", False)
        if type(drawing) is not bool:
            return True
        if "renderer" in q and not beam_id(q["renderer"]):
            return q["renderer"] is not None or drawing
    return False


def beam_aliases(rows, hits=(), slot=None, gun=None, flight=(), factory_ops=None, unsequenced=()):
    """Prove aliases within one role. A wire is never a Unity instance ID."""
    from collections import Counter, defaultdict
    owner = slot is None
    shots, beams, mesh_draw, native_draw = Counter(), Counter(), {}, {}
    mesh_routes = {}
    for r in rows if owner else hits:
        if invalid_count_identity(r):
            continue
        q = r["payload"]
        if owner:
            if r["type"] == "shot_native" and q.get("gun") == gun:
                shots[q.get("instance")] += 1
            elif r["type"] == "beam_enter":
                beams[q.get("instance")] += 1
        elif q.get("route") == "shadow_beam":
            beams[q.get("entityId")] += 1
            native_draw[q.get("entityId")] = q.get("visualId")
        elif q.get("route") == "shadow_projectile":
            shots[q.get("entityId")] += 1
        elif beam_witness(q):
            mesh_draw[q["entityId"]] = q["visualId"]
            mesh_routes[q["entityId"]] = q["route"]
    native = defaultdict(lambda: (set(), set(), set()))
    objects, draws = defaultdict(set), defaultdict(lambda: defaultdict(set))
    components = defaultdict(lambda: defaultdict(set))
    generations, kinds = defaultdict(set), defaultdict(set)
    alias_rows=defaultdict(lambda:defaultdict(list))
    sample_seq, census_rows, tail_markers = defaultdict(list), defaultdict(list), defaultdict(list)
    uncertain = set()
    meshes = defaultdict(set)
    # Witnesses are emitted once; retain every draw, including subsequent
    # counterevidence. Equality requires identical observed sample windows.
    mesh_path, native_path = defaultdict(set), defaultdict(set)
    contradicted = set()
    def draw_scope(r):
        room, floor = r.get("room"), r.get("floor")
        if isinstance(room, str) and room and integral(floor):
            return (r["frame"], r["payload"]["phase"], room, floor)
    lit = {draw_scope(r) for r in flight if integral(r["payload"].get("drawable"), 1)}
    lit.discard(None)
    renderer_roles = defaultdict(set)
    renderer_states, conflicting_states = {}, set()
    binding_fields = ("instance", "renderParentBeam", "beamInstance", "object", "borrowGen",
                      "operationId", "renderRole", "isChildRenderer", "drawing")
    lit_views = defaultdict(list)
    observed_ops = defaultdict(lambda: defaultdict(set))
    for position, r in enumerate(rows):
        q = r["payload"]
        at = r.get("frame"), q.get("phase")
        timed = integral(at[0]) and isinstance(at[1], str) and bool(at[1])
        if timed and r["type"] in ("shot_view", "shot_census"):
            sample_seq[at].append((position, r.get("seq")))
            if r["type"] == "shot_census":
                census_rows[at].append((position, q.get("epoch")))
        if r["type"] == "tail_begin":
            tail_markers[q.get("epoch")].append((position, r.get("seq")))
        renderer = q.get("renderer")
        if timed and r["type"] == "shot_view" and beam_id(renderer) and beam_view(q):
            role = q.get("renderRole")
            renderer_roles[at, renderer].add(role if isinstance(role, str) else None)
            scope = draw_scope(r)
            if scope is not None:
                key = scope, renderer
                state = tuple((type(q.get(k)), q.get(k)) for k in binding_fields)
                if renderer_states.setdefault(key, state) != state:
                    conflicting_states.add(key)
        # Every child renderer is reported. Only a draw can contradict or
        # establish a renderer binding; a hidden sibling is not a second beam.
        drawing = q.get("drawing") is True
        hit_component = r["type"] == "client_sync_witness" and q.get("route") in ("shadow_beam", "shadow_projectile")
        if (hit_component or r["type"] in ("shot_native", "beam_enter", "shot_view")) and "borrowGen" in q:
            inst = q.get("entityId" if hit_component else "instance")
            if integral(q["borrowGen"], 1):
                generations[inst].add(q["borrowGen"])
            else:
                uncertain.add(inst)
        if r["type"] == "shot_view" and beam_id(q.get("instance")):
            inst = q["instance"]
            kinds[inst].add(q.get("kind") if isinstance(q.get("kind"), str) else None)
            if q.get("kind") == "Projectile" and q.get("isBeamController", False) is not False:
                uncertain.add(inst)
            if timed and beam_id(q.get("object")):
                # Physical renderer membership exists even when nothing draws.
                components[inst][at].add((renderer, q.get("drawing")))
                alias_rows[inst][at].append((q,r.get("floor"),r.get("room")))
                if beam_id(renderer) and type(q.get("drawing")) is bool:
                    bs, ps, _ = native[at, q["object"]]
                    if beams[inst] == 1 and beam_view(q):
                        bs.add(("native", inst))
                    elif q.get("kind") == "Projectile" and (not owner or shots[inst] == 1):
                        ps.add(inst)
            elif beam_id(renderer):
                uncertain.add(inst)
            if inst in beams and not beam_view(q):
                uncertain.add(inst)
            if not owner and inst in beams and beam_view(q):
                op = q.get("operationId", (factory_ops or {}).get(r["seq"]))
                if integral(op, 1):
                    observed_ops[inst][q.get("borrowGen")].add(op)
            if beam_id(q.get("object")):
                objects[inst].add(q["object"])
            else:
                uncertain.add(inst)
            if drawing and (not timed or not beam_id(renderer)):
                uncertain.add(inst)
        if not drawing:
            continue
        if r["type"] == "mesh_view" and q.get("ownerSlot") == slot and integral(q.get("key"), 1):
            wire = q["key"]
            if wire in mesh_draw and (not timed or not beam_id(renderer) or renderer != mesh_draw[wire]):
                contradicted.add(("mesh", wire))
        if r["type"] == "shot_view" and beam_id(q.get("instance")) and q["instance"] in native_draw:
            inst = q["instance"]
            if not timed or not beam_id(renderer) or renderer != native_draw[inst] or not beam_id(q.get("object")):
                contradicted.add(("native", inst))
        if not timed:
            continue
        if r["type"] == "mesh_view" and not owner and q.get("ownerSlot") == slot:
            wire = q.get("key")
            if integral(wire, 1) and wire in mesh_draw and q.get("drawing") is True:
                # Missing renderer or changed role invalidates lifetime credit.
                observed = renderer if beam_id(renderer) and q.get("primary") is True else None
                mesh_path[wire].add((at, observed))
                if observed is not None and observed == mesh_draw[wire]:
                    meshes[at, observed].add(("mesh", wire))
        if r["type"] != "shot_view":
            continue
        inst, obj = q.get("instance"), q.get("object")
        if not all(beam_id(i) for i in (inst, obj, renderer)):
            continue
        draws[inst][at].add(renderer)
        bs, ps, drawn_components = native[at, obj]
        # GetComponentsInChildren returns descendant renderers: a mesh renderer
        # seen below a Projectile alone does not identify its native beam.
        if not owner and beam_view(q):
            native_path[inst].add((at, renderer if beam_id(renderer) else None, obj))
            if beam_id(renderer):
                drawn_components.add(inst)
                if draw_scope(r) in lit:
                    lit_views[inst, renderer].append(r)
    # Both a native witness and an unwitnessed component observed in shot_view
    # require the same unique, full-window path before joining to a mesh.
    cross = {(("native", inst), m) for inst, observations in native_path.items()
             for at, renderer, _ in observations if beam_id(renderer)
             for m in meshes.get((at, renderer), ())}
    nb, nm = Counter(b for b, m in cross), Counter(m for b, m in cross)
    def consistent(b, m):
        observations = native_path[b[1]]
        renderer = mesh_draw[m[1]]
        return (native_draw.get(b[1], renderer) == renderer
                and b[1] not in uncertain and len(objects[b[1]]) == 1
                and all(r == renderer for _, r, _ in observations)
                and {(at, r) for at, r, _ in observations} == mesh_path[m[1]])

    canon = {b: m for b, m in cross if b not in contradicted and m not in contradicted
             and nb[b] == nm[m] == 1 and consistent(b, m)}
    pairs, sources = defaultdict(set), defaultdict(set)
    for (at, obj), (bs, ps, drawn_components) in native.items():
        bs.update(("native", i) for i in drawn_components if ("native", i) in canon)
        for raw in bs:
            b = canon.get(raw, raw)
            for p in ps:
                pairs[b, p].add(at)
                sources[b, p].add(raw[1])
    bc, pc = Counter(b for b, p in pairs), Counter(p for b, p in pairs)
    aliases, samples = set(), defaultdict(set)
    # Each witnessed beam must itself draw its identified renderer in a
    # drawable flight census. A sibling, witness, or Projectile is not proof.
    def matches_draw(h, r):
        q = r["payload"]
        inst = h["entityId"]
        if "borrowGen" not in h and len(generations[inst]) > 1:
            return False  # An unqualified legacy hit cannot choose a later pool borrow.
        if "borrowGen" in h:
            gen = q.get("borrowGen")
            if not integral(h["borrowGen"], 1) or not integral(gen, 1) or gen != h["borrowGen"]:
                return False
        # A frozen operation cannot fork within one component borrow,
        # even if one row happens to match the witness's own operation.
        ops = {op for g, values in observed_ops[inst].items()
               if g is None or "borrowGen" not in h or g == h["borrowGen"] for op in values}
        if len(ops) > 1:
            return False
        if "operationId" in h:
            # A view without an operation may only cite its independently validated
            # factory lifetime, never a later same-instance operation or the hit itself.
            op = q.get("operationId", (factory_ops or {}).get(r["seq"]))
            if not integral(h["operationId"], 1) or not integral(op, 1) or op > 65535 or op != h["operationId"]:
                return False
        return True
    def presented(hit):
        h = hit["payload"]
        inst = h["entityId"]
        # Historical direct-renderer witnesses do not describe a semantic
        # binding. Do not use a contradictory bound root as a direct shortcut.
        def witnessed_identity(q):
            # Legacy rows may omit semantic fields. A witnessed identity, when
            # known, must be corroborated by the very view that claims the draw.
            for p in (h, q):
                for key in ("beamInstance", "renderParentBeam"):
                    if p.get(key) is not None and not (beam_id(p[key]) and p[key] == inst):
                        return False
                if p.get("isChildRenderer") is not None and type(p["isChildRenderer"]) is not bool:
                    return False
                if p.get("renderRole") is not None and p["renderRole"] not in ("body", "impact", "muzzle"):
                    return False
            # For a typed beam view its actual component instance is already
            # independent beam identity, even in archives without beamInstance.
            if h.get("beamInstance") is not None:
                actual = q.get("beamInstance", q.get("instance"))
                if not beam_id(actual) or actual != h["beamInstance"]:
                    return False
            return all(h.get(k) is None or type(q.get(k)) is type(h[k]) and q[k] == h[k]
                       for k in ("renderRole", "renderParentBeam", "isChildRenderer"))

        if any(matches_draw(h, r) and witnessed_identity(r["payload"]) and
               (("renderRole" not in h and "renderRole" not in r["payload"])
                or (draw_scope(r), h["visualId"]) not in conflicting_states)
               for r in lit_views[inst,h["visualId"]]): return True
        # Different physical renderer: the sampled root and child must independently
        # agree on the same native semantic role, parent, generation and operation.
        if not (h.get("isChildRenderer") is False and h.get("renderParentBeam")==inst
                and h.get("renderRole") in ("body","impact","muzzle")
                and integral(h.get("borrowGen"),1) and integral(h.get("operationId"),1)): return False
        for (parent, renderer), views in lit_views.items():
            if parent!=inst or renderer==h["visualId"]: continue
            for r in views:
                q=r["payload"]; at=(r["frame"],q["phase"])
                def bound(v):
                    return (v.get("renderParentBeam")==inst and v.get("renderRole")==h["renderRole"]
                            and v.get("beamInstance")==inst and v.get("borrowGen")==h["borrowGen"]
                            and v.get("operationId")==h["operationId"])
                if ((draw_scope(r), renderer) not in conflicting_states
                        and (draw_scope(r), h["visualId"]) not in conflicting_states
                        and renderer_roles[at, h["visualId"]] == renderer_roles[at, renderer] == {h["renderRole"]}
                        and q.get("isChildRenderer") is True and bound(q) and matches_draw(h,r)
                        and any(witnessed_identity(root) and bound(root) and root.get("renderer")==h["visualId"]
                                and root.get("object")==q.get("object") and root.get("isChildRenderer") is False
                                for root, floor, room in alias_rows[inst][at]
                                if floor==r.get("floor") and room==r.get("room"))): return True
        return False
    unseen = {h["seq"] for h in hits if h["payload"].get("route")=="shadow_beam" and not presented(h)}
    for (b, p), times in pairs.items():
        if bc[b] != 1 or pc[p] != 1 or len(sources[b, p]) != 1:
            continue
        inst, = sources[b, p]
        if (p in uncertain or inst in uncertain or inst == p or len(objects[inst]) != 1
                or objects[inst] != objects[p] or len(generations[inst] | generations[p]) > 1
                or any(len(kinds[i]) != 1 for i in (inst, p))):
            continue
        lifetime=[row for i in (inst,p) for obs in alias_rows[i].values() for row in obs]
        # Explicit contradictions invalidate legacy as well as stamped aliases.
        ops = [q["operationId"] for q, _, _ in lifetime if "operationId" in q]
        if any(not integral(op, 1) or op > 65535 for op in ops) or len(set(ops)) > 1:
            continue
        def roles_agree(at):
            claims, by_role = defaultdict(set), defaultdict(set)
            for q, _, _ in alias_rows[inst][at] + alias_rows[p][at]:
                rid, role = q.get("renderer"), q.get("aliasRole")
                if role not in (None, "", "root", "impact"):
                    return False
                if role:
                    claims[rid].add(role)
                    by_role[role].add(rid)
                for name, present in (("impact", q.get("isImpactRenderer")),
                                      ("root", None if "isChildRenderer" not in q else q["isChildRenderer"] is False)):
                    if present is True:
                        claims[rid].add(name)
                        by_role[name].add(rid)
                    elif present is False and role == name:
                        return False
            return all(len(v) == 1 for v in claims.values()) and all(len(v) == 1 for v in by_role.values())
        if not all(roles_agree(t) for t in alias_rows[inst].keys() | alias_rows[p].keys()):
            continue
        stamps=[(q.get("aliasBeam"),q.get("aliasShot"),q.get("aliasGen"),q.get("aliasOp")) for q,_,_ in lifetime
                if any(k in q for k in ("aliasBeam","aliasShot","aliasGen","aliasOp"))]
        if (len({(q.get("caseId"),floor,room) for q,floor,room in lifetime})!=1
                or stamps and (any(x[:2]!=(inst,p) or not integral(x[2],1) or not integral(x[3],1)
                    or x[3]>65535 for x in stamps) or len(set(stamps))!=1
                    or any(q.get("operationId",stamps[0][3])!=stamps[0][3]
                           or q.get("borrowGen",stamps[0][2])!=stamps[0][2] for q,_,_ in lifetime))):
            continue
        if b[0] == "mesh":
            # A separately bound wire is a shared-draw proof, not the native
            # component-membership route: a hidden sibling isn't another draw.
            if not draws[inst] or draws[inst] != draws[p]:
                continue
            times = times.intersection(draws[inst])
            if times:
                aliases.add(p)
                for at in times:
                    samples[at].add((b, p))
            continue
        beam, projectile = components[inst], components[p]
        if any(r["type"] == "tail_begin" or
               (r["type"] == "shot_view" and r["payload"].get("instance") in (inst, p)) or
               (r.get("frame"), r["payload"].get("phase")) in projectile for r in unsequenced):
            continue  # Never reconstruct a missing sample or boundary sequence.
        if (not times or set(beam) != times or
                any(beam[t] != projectile[t] for t in times) or
                (not owner and native_draw[inst] not in
                 {r for t in times for r, _ in beam[t]})):
            continue

        def physical_sample(t):
            rows_at = alias_rows[inst].get(t, []) + alias_rows[p][t]
            geometry = projectile[t]
            ids = {r for r, _ in geometry}
            if (not ids or len(ids) != len(geometry) or
                    any(not beam_id(r) or type(d) is not bool for r, d in geometry)):
                return None
            # Carry known roles through unstamped but unchanged legacy samples;
            # lack of evidence must never erase a previous role contradiction.
            roles = {rid: {"root", "impact", "child"} for rid in ids}
            retired = None
            stamped = True
            impact = set(ids)
            for q, _, _ in rows_at:
                rid = q["renderer"]
                if rid not in ids:
                    return None
                full = all(k in q for k in ("aliasBeam", "aliasShot", "aliasGen", "aliasOp"))
                stamped &= full
                role = q.get("aliasRole")
                if role is not None:
                    roles[rid] &= {role or "child"}
                if q.get("isChildRenderer") is False:
                    roles[rid] &= {"root"}
                elif q.get("isChildRenderer") is True:
                    roles[rid].discard("root")
                if q.get("isImpactRenderer") is True:
                    roles[rid] &= {"impact"}
                elif q.get("isImpactRenderer") is False:
                    roles[rid].discard("impact")
                if not full or role != "impact":
                    impact.discard(rid)
                ended = q.get("retiredRenderers", [])
                if (not isinstance(ended, list) or any(not beam_id(i) for i in ended)
                        or ids.intersection(ended)):
                    return None
                retired = set(ended) if retired is None else retired.intersection(ended)
            return roles, stamped, impact, retired

        # One physical history per borrow. A paired fire opens it; every later
        # observation (including another fire or an unfamiliar phase) must
        # advance from the immediately preceding accepted state. A single
        # Projectile walk may continue, but cannot create, a proven alias.
        def simultaneous_state(t):
            # This exception is for two complete, independently paired walks,
            # not complementary rows from two phases of the same Unity frame.
            if t not in times:
                return None
            records, retirement = {}, None
            for component in (inst, p):
                roots = set()
                for q, _, _ in alias_rows[component][t]:
                    rid = q["renderer"]
                    key = component, rid
                    role, ended = q.get("aliasRole"), q.get("retiredRenderers")
                    if (key in records or role not in ("", "root", "impact")
                            or not all(beam_id(q.get(k)) for k in ("aliasBeam", "aliasShot"))
                            or not all(integral(q.get(k), 1) for k in ("aliasGen", "aliasOp"))
                            or not isinstance(ended, list) or any(not beam_id(i) for i in ended)):
                        return None
                    if role == "root":
                        roots.add(rid)
                    ended = frozenset(ended)
                    if retirement is not None and ended != retirement:
                        return None  # Do not hide dissent through set intersection.
                    retirement = ended
                    records[key] = {k: v for k, v in q.items() if k not in ("phase", "retiredRenderers")}
                if len(roots) != 1:
                    return None
            return records, retirement

        def ordered_sample_intervals(left, right):
            # First sightings cannot prove that the entire synchronous walk finished.
            def before(x, y):
                return x[0] < y[0] and x[1] < y[1]  # Stream order cannot overrule numeric seq.
            a, b = sample_seq[left], sample_seq[right]
            phases = left[1], right[1]
            paired_tail = phases == ("drain", "tail")
            if phases == ("tail", "drain"):
                return False
            for k, seqs in ((left, a), (right, b)):
                # Census emits every shot_view before its single closing shot_census.
                # Preserve multiplicity even when two census records have the same epoch.
                closing = census_rows[k]
                if (len(closing) != 1 or not seqs or closing[0][0] != seqs[-1][0]
                        or not all(integral(s, 1) for _, s in seqs)
                        or not all(before(x, y) for x, y in zip(seqs, seqs[1:]))):
                    return False
                if k[1] in ("drain", "tail") and (paired_tail or tail_markers):
                    epoch = closing[0][1]
                    marks = tail_markers.get(epoch, ())
                    if (not integral(epoch, 1) or len(marks) != 1 or not integral(marks[0][1], 1) or
                            not (before(seqs[-1], marks[0]) if k[1] == "drain" else before(marks[0], seqs[0]))):
                        return False
            if paired_tail:
                # Earlier revoked epochs may have their own marker, but exactly one
                # boundary may split these two walks and their epochs must agree.
                if census_rows[left][0][1] != census_rows[right][0][1] or sum(
                        a[-1][0] < pos < b[0][0] for marks in tail_markers.values() for pos, _ in marks) != 1:
                    return False
            return before(a[-1], b[0])

        # Stable frame order keeps the first actual Projectile walk (not
        # lexicographic phase order) when establishing the initial paired fire.
        observed = sorted(projectile, key=lambda t: t[0])
        beam_order = {t: n for n, t in enumerate(beam)}
        if not observed or observed[0] not in times or observed[0][1] != "fire":
            continue
        previous, anchored, last = None, False, None
        for t in observed:
            snapshot = physical_sample(t)
            if snapshot is None:
                break
            if last is not None and t[0] == last[0]:
                state = simultaneous_state(t)
                if (state is None or state != simultaneous_state(last)
                        or beam_order[last] >= beam_order[t] or not ordered_sample_intervals(last, t)):
                    break  # No frame tolerance or ordering guess for physical changes.
            current, stamped, impacts, retired = snapshot
            if previous is not None:
                common = previous.keys() & current.keys()
                for rid in common:
                    current[rid] &= previous[rid]
                if current.keys() != previous.keys():
                    if (not anchored or not stamped or
                            not any(previous[i] == current[i] == {"root"} for i in common)
                            or not (previous.keys() - current.keys()) <= retired
                            or not (current.keys() - previous.keys()) <= impacts):
                        break
            if (not all(current.values()) or
                    any(sum(v == {role} for v in current.values()) > 1 for role in ("root", "impact"))):
                break
            anchored |= stamped
            previous, last = current, t
        else:
            times = set(observed)
            aliases.add(p)
            for at in times:
                samples[at].add((b, p))
    return aliases, samples, {b[1]: (mesh_routes[m[1]], m[1]) for b, m in canon.items()
                              if b[1] in native_draw}, unseen


def beam_matches_case(payload, identity):
    return all(payload.get(k) == v for k, v in identity.items())


def _beam_lineage(rows, armed, quiet, slot, warn):
    """Generation-qualified births; a bare renderer, mesh or enter without a generation is not a root."""
    relevant = [r for r in rows if r["type"] == "beam_derived"]
    binds = [r for r in rows if r["type"] == "beam_mesh_bind"]
    if not relevant and not binds:
        return set(), set(), {}
    from collections import defaultdict
    roots, children, live, retired, gens, links = {}, {}, {}, {}, {}, {}
    ends, bind_frames = set(), set()
    # The Driver's enter/leave identifies a lifetime, not its generation.
    # Probe samples may be emitted after a bind in the same lifetime.
    views = defaultdict(list)
    leaves = {r["payload"].get("instance"): (r["frame"], r["seq"])
              for r in rows if r["type"] == "beam_leave"}
    for r in rows:
        p = r["payload"]
        if (r["type"] == "shot_view"
                and armed and _same_birth_scope(r, armed, slot) and r["seq"] > armed["seq"]
                and (quiet is None or r["seq"] < quiet["seq"])):
            views[p.get("instance")].append((r, p.get("borrowGen") if beam_view(p) else None))
    def invalid():
        warn("INVALID_DERIVED_BEAM", red=True)
        return set(), set(), {}
    for r in rows:
        p, t = r["payload"], r["type"]
        if t not in ("beam_enter", "beam_leave", "beam_derived", "beam_mesh_bind"):
            continue
        in_scope = (armed and _same_birth_scope(r, armed, slot) and r["seq"] > armed["seq"]
                    and (quiet is None or r["seq"] < quiet["seq"]))
        if not in_scope:
            return invalid()
        if t == "beam_enter":
            i = p["instance"]
            if i in roots or i in live: return invalid()
            roots[i] = r["frame"], r["seq"]
            live[i] = None  # Driver samples instance only, never a generation.
        elif t == "beam_leave":
            i = p["instance"]
            if i not in live or i not in roots: return invalid()
            del live[i]
        else:
            i = p["parentInstance"] if t == "beam_derived" else p["beamInstance"]
            g = p["parentBorrowGen"] if t == "beam_derived" else p["beamBorrowGen"]
            if t == "beam_derived" and p["reason"] == "destroying":
                c = p["childInstance"], p["childBorrowGen"]
                if children.get(c) != (i,g) or live.get(c[0]) != c[1]: return invalid()
                del live[c[0]]
                retired[c] = r["seq"]
                continue
            if i in roots:
                enter_frame, enter_seq = roots[i]
                leave_frame, leave_seq = leaves.get(i, (float("inf"), float("inf")))
                # All seq values are from the owner log. A bind is not a lifetime boundary.
                actual = [(v,gen) for v,gen in views[i] if enter_frame <= v["frame"] <= leave_frame
                          and enter_seq < v["seq"] < leave_seq]
                stamps = {(v["frame"],v["payload"].get("phase"),v["payload"].get("renderer")) for v,_ in actual}
                if ({gen for _,gen in actual} != {g} or len(stamps) != len(actual)
                        or len({v["payload"]["kind"] for v,_ in actual}) != 1): return invalid()
            if i not in live or live[i] not in (None, g) or gens.get(g, i) != i: return invalid()
            live[i], gens[g] = g, i
            if t == "beam_derived":
                c = p["childInstance"], p["childBorrowGen"]
                if c[0] in live or c[0] in roots or c in children or c[1] in gens: return invalid()
                children[c], live[c[0]], gens[c[1]] = (i,g), c[1], c[0]
                continue
            part, role = (p["meshWire"], p["part"]), p["partRole"]
            key = (i,g), role, p["renderer"]
            if ((role == "main" and i not in roots) or (role == "child" and (i,g) not in children)
                    or (part in links and links[part] != key)
                    or any(k != part and (k[0] == part[0] or v[2] == key[2]
                               or (v[:2] == key[:2] and role != "extra")) for k,v in links.items())):
                warn("CONFLICTING_BEAM_PART", row=r, red=True)
                return set(), set(), {}
            stamp = r["frame"], part
            if stamp in bind_frames:
                warn("CONFLICTING_BEAM_PART", row=r, red=True)
                return set(), set(), {}
            bind_frames.add(stamp)
            links[part] = key
    if set(children) != set(retired) or (quiet and live):
        return invalid()
    return set(children), ends, links


def _shadow_reflections(owner, peer, children, armed, slot, warn):
    """Pair local factory lifetimes first. Unity identities never cross processes."""
    from collections import defaultdict
    if not any(r["type"] == "shadow_beam_derived" for r in peer):
        return set(), {}
    decision = next((r for r in peer if r["type"] == "gun_decision"), None)
    def bad():
        warn("BEAM_PART_RECEIVER_UNPROVEN", red=True)
        return set(), {}
    books = []
    factory_ops = {}
    for side, rows in enumerate((owner, peer)):
        book = {}
        for r in rows:
            if r["type"] != ("shadow_beam_derived" if side else "beam_derived"): continue
            p = r["payload"]
            if side and (not armed or not decision or not armed["seq"] < r["seq"] < decision["seq"]
                         or p.get("actorSlot") != slot or not _same_birth_scope(r,armed,slot)): return bad()
            edge = tuple(p[k] for k in ("parentInstance","parentBorrowGen","childInstance","childBorrowGen"))
            scope = (p["case"],p["slot"],p["floor"],p["room"])
            op = p.get("operationId")
            if ("operationId" in p and not (integral(op,1) and op <= 65535)
                    or edge[0] == edge[2] or edge[1] == edge[3]): return bad()
            key = scope, edge
            if p["reason"] != "destroying":
                if key in book or (side and p["reason"] != "reflected_birth"): return bad()
                book[key] = [p["reason"],op,r,None]
            elif (key in book and book[key][3] is None and op == book[key][1]
                  and r["seq"] > book[key][2]["seq"] and r["frame"] >= book[key][2]["frame"]):
                book[key][3] = r
            else: return bad()
        if any(end is None for _,_,_,end in book.values()): return bad()
        books.append(book)
    source, shadow = books
    covered, used, mappings, generations = set(), set(), {}, {}
    for (scope,edge),(reason,op,birth,end) in shadow.items():
        candidates = [own for (sc,own),(why,src_op,_,_) in source.items()
                      if sc == scope and why == reason and (src_op is None or op is None or src_op == op)]
        if len(candidates) != 1: return bad()
        own, = candidates
        child = own[2:]
        if child not in children or child in covered or edge[2:] in used: return bad()
        for a,b in ((own[:2],edge[:2]),(child,edge[2:])):
            if mappings.setdefault(a,b) != b or list(mappings.values()).count(b) != 1: return bad()
            if generations.setdefault(b[1],b[0]) != b[0]: return bad()
        # Endpoints and component aliases are local to the receiver. Every
        # supplied claim must agree; an absent legacy field is not evidence.
        endpoints = dict(zip(("parentInstance","parentBorrowGen","childInstance","childBorrowGen"), edge))
        ops = {x for x in (op, source[scope,own][1]) if x is not None}
        def consistent(p, inst, gen):
            expected = dict(endpoints, instance=inst, beamInstance=inst, entityId=inst,
                            borrowGen=gen, beamBorrowGen=gen)
            if any(k in p and (type(p[k]) is not int or p[k] != v) for k,v in expected.items()):
                return False
            if "operationId" in p:
                n = p["operationId"]
                if not integral(n,1) or n > 65535: return False
                ops.add(n)
            return len(ops) <= 1
        witnesses = defaultdict(list)
        views = defaultdict(set)
        for r in peer:
            p = r["payload"]
            hit = r["type"] == "client_sync_witness" and p.get("route") == "shadow_beam"
            if not hit and r["type"] != "shot_view": continue
            inst = p.get("entityId" if hit else "instance")
            inside = birth["seq"] < r["seq"] < end["seq"] and birth["frame"] <= r["frame"] <= end["frame"]
            if inst not in edge[::2]:
                # Do not let a contradictory primary key hide a row that
                # explicitly claims this component or this exact local edge.
                if ((p.get("childInstance"), p.get("childBorrowGen")) == edge[2:]
                        or (inside or (hit and armed["seq"] < r["seq"] < end["seq"])) and (
                            any(p.get(k) in edge[::2] for k in ("instance","entityId","beamInstance"))
                            or (p.get("parentInstance"),p.get("childInstance")) == edge[::2])):
                    return bad()
                continue
            if hit:
                witnesses[inst].append(r)
                continue
            if not inside:
                if p.get("drawing") is True:
                    if inst == edge[2]: return bad()
                    # The child is not live, but a same-frame draw of the same
                    # parent borrow still cannot contradict the frozen operation.
                    if (r["frame"] in (birth["frame"], end["frame"])
                            and edge[1] in (p.get("borrowGen"), p.get("beamBorrowGen"))
                            and "operationId" in p and not consistent(p, inst, edge[1])): return bad()
                continue
            gen = edge[1] if inst == edge[0] else edge[3]
            if not consistent(p, inst, gen): return bad()
            if p.get("drawing") is not True: continue
            if (not _same_birth_scope(r,armed,slot) or not beam_view(p) or p.get("borrowGen") != gen
                    or not beam_id(p.get("renderer")) or not beam_id(p.get("object")) or not isinstance(p.get("phase"),str)): return bad()
            stamp = r["frame"],p["phase"],p["renderer"]
            if stamp in views[inst]: return bad()
            views[inst].add(stamp)
            factory_op = op or source[scope,own][1]
            if factory_op is not None and factory_ops.setdefault(r["seq"], factory_op) != factory_op: return bad()
        samples, renderers = [], set()
        for inst,gen in (edge[:2],edge[2:]):
            hits = witnesses[inst]
            if len(hits) != 1: return bad()
            hit = hits[0]
            h = hit["payload"]
            if (not _same_birth_scope(hit,armed,slot) or h.get("remoteSlot") != slot
                    or not armed["seq"] < hit["seq"] < end["seq"] or hit["frame"] > end["frame"]
                    or (inst == edge[2] and (hit["seq"] <= birth["seq"] or hit["frame"] < birth["frame"]))
                    or not consistent(h, inst, gen) or h["visualId"] in renderers): return bad()
            renderers.add(h["visualId"])
            samples.append({(f,p) for f,p,renderer in views[inst] if renderer == h["visualId"]})
        if not samples[0].intersection(samples[1]): return bad()
        covered.add(child)
        used.add(edge[2:])
    return covered, factory_ops


def _beam_takeovers(links, source, peer, hits, armed, flight, slot, warn):
    """A different renderer is a replacement only with a complete, unique local lifecycle.
    The source lifetime has already passed _beam_lineage. Only wire/part crosses hosts.
    Do not infer an association from the ordering of two roots of the same kind.
    """
    from collections import defaultdict
    paired, early, occupied = {}, set(), defaultdict(set)
    mains = {root: key for key, (root, role, _) in links.items() if role == "main"}
    shadows = [r for r in hits if r["payload"].get("route") == "shadow_beam"]
    if not mains or not shadows or not armed:
        return paired, early, occupied
    window = {(r["frame"], r["payload"]["phase"]): r for r in flight}
    phases = {k: r["payload"] for k, r in window.items()}
    binds = defaultdict(list)
    for r in source:
        if r["type"] == "beam_mesh_bind":
            p = r["payload"]
            binds[p["meshWire"], p["part"]].append(p)
    # A sampled controller without a witness is still a possible root. Never
    # choose the one witnessed instance when two indistinguishable roots exist.
    peer_kinds = defaultdict(set)
    for r in peer:
        p = r["payload"]
        if r["type"] == "shot_view" and beam_view(p):
            peer_kinds[p["kind"]].add(p.get("instance"))
    counts_at = defaultdict(int)
    for r in flight: counts_at[r["frame"], r["payload"]["phase"]] += 1
    def here(r):
        return r["seq"] > armed["seq"] and _same_birth_scope(r, armed, slot)
    def at(r):
        return r["frame"], r["payload"].get("phase")
    # The renderer ID is local to this endpoint. Keep hidden observations too:
    # a second role cannot turn the very same physical renderer on in this sample.
    physical = defaultdict(list)
    for r in peer:
        p = r["payload"]
        if not beam_id(p.get("renderer")) or not here(r):
            continue
        if r["type"] == "shot_view" and beam_view(p):
            role = "extra" if p.get("isImpactRenderer") is True else (
                "attachment" if p.get("isChildRenderer") is True else "main")
            claim = ("native", p.get("instance"), role, p.get("drawing"))
        elif r["type"] == "mesh_view" and p.get("ownerSlot") == slot:
            root_id, role, _ = links.get((p.get("key"), p.get("part")), (None, None, None))
            claim = ("mesh", root_id, role, p.get("drawing"))
        else:
            continue
        physical[at(r), p["renderer"]].append(claim)

    kinds = defaultdict(set)
    for r in source:
        p = r["payload"]
        if r["type"] == "shot_view" and beam_view(p):
            kinds[p["kind"]].add((p.get("instance"), p.get("borrowGen")))
    for hit in shadows:
        h = hit["payload"]
        inst, renderer = h["entityId"], h["visualId"]
        gen, op = h.get("borrowGen"), h.get("operationId")
        if (not here(hit) or not integral(gen, 1) or not integral(op, 1) or op > 65535
                or h.get("beamInstance") != inst or h.get("isChildRenderer") is not False
                or h.get("isImpactRenderer") is not False or "parentInstance" in h):
            continue
        views = [r for r in peer if r["type"] == "shot_view" and r["payload"].get("instance") == inst]
        types = {r["payload"].get("kind") for r in views}
        if (len(types) != 1 or not views or
                any(not here(r) or not beam_view(r["payload"]) or
                    r["payload"].get("borrowGen") != gen or r["payload"].get("operationId") != op or
                    r["payload"].get("beamInstance") != inst or "parentInstance" in r["payload"] for r in views)):
            continue
        kind, = types
        objects = {r["payload"].get("object") for r in views}
        if (len(kinds[kind]) != 1 or peer_kinds[kind] != {inst} or len(objects) != 1
                or not beam_id(next(iter(objects))) or h.get("kind", kind) != kind):
            continue
        root, = kinds[kind]
        main = mains.get(root)
        lifetime = [r for r in source if r["type"] in ("beam_enter","beam_leave")
                    and r["payload"].get("instance") == root[0]]
        if (main is None or [r["type"] for r in lifetime] != ["beam_enter","beam_leave"]
                or not all(lifetime[0]["frame"] <= p["frame"] <= lifetime[1]["frame"] for p in binds[main])
                or sum(s["payload"]["entityId"] == inst for s in shadows) != 1):
            continue
        parts = {key: role for key, (b, role, _) in links.items() if b == root}
        if any(p.get("isImpactRenderer") is not (role == "extra") or
               ("operationId" in p and p["operationId"] != op)
               for k, role in parts.items() for p in binds[k]):
            continue  # unknown attachments are not interchangeable with a proven ImpactRenderer
        wires = {key[0] for key in parts}
        network = [r for r in peer if r["type"] == "mesh_view" and r["payload"].get("key") in wires]
        ends = [r for r in peer if r["type"] == "mesh_end" and r["payload"].get("wire") in wires]
        end = {r["payload"]["wire"]: r for r in ends}
        if (set(end) != wires or len(ends) != len(wires) or not all(here(r) for r in ends + network)
                or any(r["payload"].get("ownerSlot") != slot for r in ends + network)):
            continue
        body_hits = [r for r in hits if r["payload"].get("entityId") == main[0] and beam_witness(r["payload"])
                     and r["payload"]["route"] != "shadow_beam"]
        if len(body_hits) != 1 or not here(body_hits[0]) or body_hits[0]["payload"].get("primary") is not True:
            continue
        net_renderer = body_hits[0]["payload"]["visualId"]
        if (body_hits[0]["seq"] >= end[main[0]]["seq"]
                or not armed["frame"] <= body_hits[0]["frame"] <= end[main[0]]["frame"]
                or not armed["frame"] <= hit["frame"] <= end[main[0]]["frame"]):
            continue
        if net_renderer == renderer:
            continue  # old, same-renderer alias proof remains separate
        # Compare claims in their own identity domain: local instance for the
        # native side, already wire-bound source root for the mesh side.
        collision = False
        for r in views + network:
            claims = physical[at(r), r["payload"].get("renderer")]
            if claims:
                _, _, role, drawing = claims[0]
                if any(owner != (inst if origin == "native" else root) or
                       other != role or shown is not drawing for origin, owner, other, shown in claims):
                    warn("CONFLICTING_BEAM_RENDERER", row=r, red=True)
                    collision = True
                    break
        if collision:
            continue
        native, net = defaultdict(list), defaultdict(list)
        for r in views: native[at(r)].append(r)
        invalid = False
        for r in network:
            p = r["payload"]; key = p["key"], p.get("part")
            if (key not in parts or p.get("primary") is not (key == main) or
                    ("operationId" in p and p["operationId"] != op) or
                    ("beamInstance" in p and p["beamInstance"] != inst) or
                    ("borrowGen" in p and p["borrowGen"] != gen) or
                    type(p.get("drawing")) is not bool or not beam_id(p.get("renderer")) or
                    not integral(p.get("vertices"), 1) or r["seq"] >= end[key[0]]["seq"] or
                    r["frame"] > end[key[0]]["frame"] or (key == main and p["renderer"] != net_renderer)):
                invalid = True
                break
            if p["drawing"]: net[at(r)].append(key)
        dates = native.keys() | net.keys()
        if invalid or not dates or dates - window.keys():
            continue
        first = min(f for f, _ in dates)
        last = max(max(f for f, _ in dates), max(e["frame"] for e in ends) - 1)
        # Every sampled point of this borrow is checked, not just frames with a convenient pair.
        anchor = taken = False
        native_only, replaced = set(), set()
        for t in sorted((k for k in window if first <= k[0] <= last), key=lambda k: (k[0], window[k]["seq"])):
            body = [r for r in native[t] if r["payload"].get("isChildRenderer") is False
                    and r["payload"].get("isImpactRenderer") is False]
            samples = [r["payload"] for r in native[t]]
            if (len(body) != 1 or body[0]["payload"].get("renderer") != renderer
                    or type(body[0]["payload"].get("drawing")) is not bool
                    or counts_at[t] != 1
                    or any(p.get("isImpactRenderer") not in (True, False) or type(p.get("isChildRenderer")) is not bool
                           or type(p.get("drawing")) is not bool for p in samples)):
                invalid = True; break
            n = int(body[0]["payload"]["drawing"]); m = net[t].count(main)
            impact = sum(p["drawing"] for p in samples if p["isImpactRenderer"]) + len(net[t]) - m
            if (n + m != 1 or impact > 1 or phases[t].get("drawable", 0) < n+m+impact
                    or phases[t].get("mesh79", 0) < len(net[t]) or
                    any(p["drawing"] and p["isChildRenderer"] and not p["isImpactRenderer"] for p in samples)):
                invalid = True; break
            if m:
                if not anchor or body_hits[0]["frame"] > t[0]: invalid = True; break
                taken = True; replaced.add(t)
            else:
                terminal = end[main[0]]
                if taken and (t[0] < terminal["frame"] or body[0]["seq"] <= terminal["seq"]):
                    warn("BEAM_RESTORE_BEFORE_END", row=body[0], red=True)
                    invalid = True; break
                if taken and net[t]: invalid = True; break
                if t[0] == hit["frame"]: anchor = True
                native_only.update((t, key) for key in net[t] if key != main)
        # Explicit Ends and a subsequent, actually empty census prove retirement, not missing views.
        if (invalid or not taken or not any(r["type"] == "shot_census" and here(r)
                and r["seq"] > max(e["seq"] for e in ends) and r["frame"] > max(e["frame"] for e in ends)
                and r["payload"].get("phase") in ("drain", "tail", "final")
                and all(r["payload"].get(k) == 0 for k in ("alive","shadow","mesh79","drawable"))
                for r in peer)):
            continue
        paired[inst] = main[0]
        early.update(native_only)
        for t in replaced: occupied[t].add(inst)
    return paired, early, occupied


def _peer_beam_parts(links, rows, hits, armed, slot, warn, early=()):
    """Only the emitted wire/part crosses processes. Each peer draw is verified locally."""
    from collections import defaultdict
    if not armed:
        return set(), {}, set()
    bywire = {k[0]: k for k in links}
    child_bodies = set()
    witnesses, samples, path, renderers = (defaultdict(set) for _ in range(4))
    for h in hits:
        p = h["payload"]
        if (p.get("route") in ("mesh79_primary", "mesh79_generic") and p.get("entityId") in bywire
                and p.get("remoteSlot") == slot and _same_birth_scope(h, armed, slot)):
            witnesses[p["entityId"]].add((p["route"], p["visualId"], p.get("primary")))
    bad = False
    draws = set()
    beam_wires = set(bywire) | {h["payload"]["entityId"] for h in hits
                               if beam_witness(h["payload"]) and h["payload"]["route"] != "shadow_beam"}
    for r in rows:
        p = r["payload"]
        if r["type"] != "mesh_view" or p.get("drawing") is not True or p.get("ownerSlot") != slot:
            continue
        wire, renderer = p.get("key"), p.get("renderer")
        at = r["frame"], p.get("phase")
        if (wire in beam_wires and beam_id(renderer) and integral(p.get("part"))
                and _same_birth_scope(r, armed, slot) and r["seq"] > armed["seq"]):
            draw = (r["frame"], wire, p["part"], renderer)
            if draw in draws:
                warn("CONFLICTING_BEAM_PART_DRAW", row=r, red=True)
                bad = True
            draws.add(draw)
        if beam_id(renderer):
            renderers[at,renderer].add((wire,p.get("part")))
        if wire not in bywire:
            continue
        part = wire, p.get("part")
        if (not _same_birth_scope(r, armed, slot) or r["seq"] <= armed["seq"] or part != bywire[wire]
                or type(p.get("primary")) is not bool or not beam_id(renderer)
                or not integral(p.get("vertices"), 1) or not isinstance(at[1], str)):
            warn("BEAM_PART_RECEIVER_UNPROVEN", row=r, red=True)
            bad = True
            continue
        path[part].add(renderer)
        samples[at,part].add(renderer)
        # SyncMesh does not publish a witness for every nonprimary extra,
        # but a witnessed mesh must bind the exact renderer and role at every draw.
        role = links[part][1]
        obs = witnesses[wire]
        if ((role == "main" and not obs) or len(obs) > 1 or (role != "main" and p["primary"])
                or any(v != renderer or primary is not p["primary"] for _,v,primary in obs)):
            warn("BEAM_PART_RECEIVER_UNPROVEN", row=r, red=True)
            bad = True
    if any(len(v) != 1 for v in path.values()) or any(
            len(renderers[at,r]) != 1 for (at,part),rs in samples.items() for r in rs):
        warn("CONFLICTING_BEAM_PART_DRAW", red=True)
        bad = True
    if bad:
        return set(), {}, set()
    body = {b: key for key,(b,role,_) in links.items() if role != "extra"}
    extra_entities, credit = set(), defaultdict(set)
    for at,key in samples:
        if links[key][1] == "child":
            child_bodies.add(key[0])
            credit[at].add(key)  # distinct verified derived entity; not an extra birth per draw.

    for key,(beam,role,_) in links.items():
        if role != "extra": continue
        times = {at for at,k in samples if k == key}
        if not times or beam not in body or any((at,body[beam]) not in samples and (at,key) not in early for at in times):
            warn("BEAM_PART_RECEIVER_UNPROVEN", red=True)
            continue
        for at in times: credit[at].add(key)
        extra_entities.update((route,key[0]) for route,_,_ in witnesses[key[0]])
    return extra_entities, credit, child_bodies


def beam_history(rows, stop, quiet):
    identity = {k: stop["payload"].get(k) for k in
                ("caseId", "actor", "pickupObjectId", "actorSlot", "run", "roomKey")} if stop else {}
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
            if not beam_id(inst) or not stop or not beam_matches_case(r["payload"], identity):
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


def trail_ownership(owner, peer, gun, slot, derived=()):
    """Bridge a proven producer generation to a receiver mesh, never by shared Unity id."""
    from collections import Counter
    armed = next((r for r in owner if r["type"] == "gun_armed"), None)
    quiet = next((r for r in reversed(owner) if r["type"] == "owner_quiet"), None)
    observer = next((r for r in peer if r["type"] == "gun_armed"), None)
    born = Counter((p["instance"], p["borrowGen"]) for r in owner if r["type"] == "shot_native"
                   and _same_birth_scope(r, armed, slot) and quiet and armed["seq"] < r["seq"] < quiet["seq"]
                   and (p := r["payload"]).get("gun") == gun and integral(p.get("borrowGen"), 1))
    for k in derived:
        born.setdefault(k, 1)
    links, ended, at = set(), {}, {}
    for r in owner:
        q = r["payload"]
        if (r["type"] == "owned_trail_sample" and _same_birth_scope(r, armed, slot)
                and born[q.get("sourceShot"), q.get("borrowGen")] == 1
                and q.get("ownerSlot") == slot and q.get("ownerVerified") is True
                and integral(q.get("wire"), 1) and integral(q.get("part"))):
            links.add((q["wire"], q["part"]))
    for r in peer:
        q = r["payload"]
        if r["type"] == "mesh_end" and q.get("ownerSlot") == slot and _same_birth_scope(r, observer, slot):
            ended.setdefault(q.get("wire"), r["seq"])
    for r in peer:
        q = r["payload"]
        key = q.get("key"), q.get("part")
        if (r["type"] == "mesh_view" and q.get("ownerSlot") == slot and q.get("drawing") is True
                and _same_birth_scope(r, observer, slot) and q.get("primary") is False and key in links and ended.get(key[0], -1) > r["seq"]):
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

    identity, ending, armed, decision, unsequenced = {}, {}, {}, {}, {}
    for role in ROLES:
        stream = rows.get(role, [])
        events = [r for r in stream if r["payload"].get("caseId") == tag]
        unsequenced[role] = [r for r in events if r["type"] in ("shot_view", "shot_census", "tail_begin")
                             and not integral(r.get("seq"), 1)]
        if unsequenced[role]:
            # Other evidence consumers require numeric seq. Exclude invalid rows
            # there, but retain them as counterevidence against an alias.
            warn("MISSING_OR_INVALID_SAMPLE_SEQ", role, red=True)
            events = [r for r in events if r["type"] not in ("shot_view", "shot_census", "tail_begin")
                      or integral(r.get("seq"), 1)]
        by_role[role] = events
        left, right = only(role, begin), only(role, end)
        if role == actor:
            actor_end = right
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
    if len(identity) == 2 and (identity["host"] != identity["client"] or
            (all(armed.values()) and armed["host"].get("room") != armed["client"].get("room"))):
        warn("GUN_PAIR_MISMATCH", red=True)
    if by_role[actor] and any(e["type"] in ("client_sync_witness", "tail_end") for e in by_role[actor]):
        warn("OBSERVER_ON_OWNER", actor, red=True)
    if any(e["type"] in ("gun_stop", "owner_quiet") for e in by_role[peer]) or ending[peer].get("fired") is True:
        warn("OWNER_ON_OBSERVER", peer, red=True)
    stop = only(actor, "gun_stop")
    resolved = ending[actor].get("effectivePickupObjectId")
    natives = [r["payload"] for r in by_role[actor] if r["type"] == "shot_native"]
    def shot_key(q): return (q.get("instance"), q.get("borrowGen"))
    forms = [r["payload"] for r in by_role[actor] if r["type"] == "gun_form_birth"]
    armed_instance = armed[actor]["payload"].get("muzzleGunInstance") if armed[actor] else None
    birth_keys = [shot_key(q) for q in natives]
    form_keys = [shot_key(q) for q in forms]
    form = (resolved != gun and integral(resolved) and forms and len(natives) == len(set(birth_keys)) == len(forms)
            and set(birth_keys) == set(form_keys) and len(set(form_keys)) == len(forms)
            and all(beam_id(i) and integral(n,1) for i,n in birth_keys)
            and all(q.get("gun")==gun for q in natives) and len({q.get("gunInstance") for q in forms})==1
            and all(beam_id(q.get("gunInstance")) and q.get("sourceGun")==gun and q.get("effectiveGun")==resolved
                    and (armed_instance is None or beam_id(armed_instance) and q["gunInstance"] == armed_instance)
                    and q.get("relation")=="armored" for q in forms))
    # A declared pair is not proof outside the actual native birth frame/window.
    if form:
        born_at, closed_at, current = {}, {}, {}
        # A new generation can first appear in a confirmed link before its gun
        # birth. Its cached outer frame is not a native cutoff; its local seq is.
        last_seen, superseded = {}, {}
        for row in by_role[actor]:
            p = row["payload"]
            if (row["type"] in ("shot_source_wire", "shot_capture", "shot_native")
                    and beam_id(p.get("instance")) and integral(p.get("borrowGen"), 1)):
                key = shot_key(p)
                prev = last_seen.get(key[0])
                if prev is not None and prev != key:
                    superseded.setdefault(prev, row["seq"])
                last_seen[key[0]] = key
            if row["type"] == "shot_native":
                key = shot_key(p)
                prev = current.get(key[0])
                if prev is not None:
                    closed_at.setdefault(prev, row)
                current[key[0]] = key
                born_at[key] = row
            elif (row["type"] == "shot_native_motion_boundary" and p.get("terminal") is True
                  and p.get("reason") in ("component_destroyed", "pool_return", "reborrow")
                  and beam_id(p.get("instance")) and integral(p.get("borrowGen"), 1)):
                closed_at.setdefault(shot_key(p), row)
        form = all(armed[actor] and (n := born_at[shot_key(r["payload"])])
                   and armed[actor]["seq"] < n["seq"] < r["seq"]
                   and (shot_key(r["payload"]) not in closed_at
                        or r["seq"] < closed_at[shot_key(r["payload"])]["seq"])
                   and integral(n.get("frame")) and r.get("frame")==n["frame"]
                   and n.get("room")==r.get("room")==armed[actor].get("room")
                   and n.get("floor")==r.get("floor")==armed[actor].get("floor")
                   for r in by_role[actor] if r["type"]=="gun_form_birth")
    def form_wire(wire):
        if not form or not integral(wire,1): return False
        linked = [r for r in by_role[actor] if r["type"]=="shot_source_wire" and r["payload"].get("wire")==wire]
        captured = [r for r in by_role[actor] if r["type"]=="shot_capture" and r["payload"].get("wire")==wire]
        if len(linked) != 1 or len(captured) != 1: return False
        link, cap = linked[0], captured[0]
        key = shot_key(link["payload"])
        birth = born_at.get(key)
        # A frozen capture may use an earlier native frame, but its publication
        # follows the confirmed source link and must still belong to that borrow.
        # Use local seq to distinguish a return/reborrow within a single frame.
        until = closed_at.get(key, actor_end)
        native_frame = cap["payload"].get("nativeFrame")
        if birth is None or not armed[actor] or not until or not actor_end:
            return False
        if not (integral(native_frame) and integral(cap.get("frame")) and cap["frame"] == native_frame
                and all(integral(r.get("frame")) for r in (armed[actor], birth, link, until, actor_end))):
            return False
        # The player postprocess may publish link + capture before the gun-side
        # birth observer, but only a capture frozen on that same native frame
        # proves this order. Do not reinterpret the source link's cached frame.
        normal = birth["seq"] < link["seq"] and link["frame"] <= native_frame
        early = cap["seq"] < birth["seq"] and native_frame == birth["frame"] and link["frame"] <= native_frame
        limit = min(until["seq"], superseded.get(key, until["seq"]))
        return ((normal or early) and armed[actor]["seq"] < link["seq"] < cap["seq"] < limit
                and armed[actor]["seq"] < birth["seq"] < limit <= until["seq"] <= actor_end["seq"]
                and armed[actor]["frame"] <= birth["frame"] <= native_frame <= until["frame"] <= actor_end["frame"]
                and armed[actor]["frame"] <= link["frame"] <= until["frame"]
                and key == shot_key(cap["payload"]) and cap["payload"].get("template")==resolved
                and all(r.get("room") == birth.get("room") and integral(r.get("floor"))
                        and r["floor"] == birth.get("floor") for r in (link, cap)))
    if resolved != gun and not form and (gun, resolved) != (59, 699):
        warn("EFFECTIVE_ID", actor)
    if any(r["type"] == "shot_derived" for r in by_role[actor]):
        # Gate once, before hits, conservation and the derived-wire draw ledger diverge.
        tail_boundary = next((r for r in by_role[peer] if r["type"] == "tail_begin"), None)
        admitted = []
        for r in by_role[peer]:
            if (r["type"] == "client_sync_witness" and r["payload"].get("route") == "shot77"
                    and (not armed[peer] or not tail_boundary
                         or not armed[peer]["frame"] <= r["frame"] <= tail_boundary["frame"])):
                warn("INVALID_DERIVED_WITNESS_FRAME", peer, r, True)
                continue
            admitted.append(r)
        by_role[peer] = admitted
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
    # A positive owner binding is a reason to check, not a flash or a lease.
    bound_continuous = any(q.get("gunBound") is True and q.get("continuous") is True for q in owner_bound)
    # Peer declarations and baseline samples are type-checked, not activity.
    # Missing/null capability is unknown; numbers never count as booleans.
    valid_muzzle_fields = True
    observed_muzzle = bool(muzzle_hits)
    for role in ROLES:
        for row in by_role[role]:
            q = row["payload"]
            if row["type"] == "gun_armed" and q.get("continuous") is not None and type(q["continuous"]) is not bool:
                warn("INVALID_CONTINUOUS_CAPABILITY", role, row, True)
                valid_muzzle_fields = False
            if row["type"] != "shot_census":
                continue
            if (("gunBound" in q and type(q["gunBound"]) is not bool)
                    or any(q.get(k) is not None and type(q[k]) is not bool for k in ("continuous", "muzzleSeen"))):
                warn("INVALID_MUZZLE_CENSUS", role, row)
                valid_muzzle_fields = False
            if q.get("phase") != "base" and (q.get("muzzleSeen") is True or integral(q.get("muzzle"), 1)):
                observed_muzzle = True
    # Malformed evidence vetoes conservation exceptions, never the checks.
    continuous = declaration is True and valid_muzzle_fields
    cap = armed[actor]["payload"] if armed[actor] else {}
    cap_keys = ("muzzleSpawnable", "muzzlePoolType", "muzzleEffectCount")
    pools = ("None", "Single", "All", "RandomGroups", "SequentialGroups")
    states, stop_states, pool_phases = [], [], []
    stop_cap = stop["payload"] if stop else {}
    check_binding = declaration is True or bound_continuous or observed_muzzle
    for q in [cap, *owner_bound, stop_cap]:
        driver = q is cap or q is stop_cap
        if not any(k in q for k in cap_keys) and "muzzleSpawnableReason" not in q:
            continue  # legacy trace; omission isn't proof of an empty pool
        spawn, pool, effects = (q.get(k) for k in cap_keys)
        known = (all(k in q for k in cap_keys) and type(spawn) is bool and pool in pools
                 and integral(effects) and effects < 2**31 and spawn == (effects > 0)
                 and not (spawn and pool == "None"))
        # A noncontinuous owner also emits an explicit unknown at stop (Driver MuzzleFields).
        if (q is stop_cap and not check_binding and spawn is None and "muzzlePoolType" not in q
                and "muzzleEffectCount" not in q and q.get("muzzleSpawnableReason") == "no_complete_current_pool_proof"):
            continue
        # A compact Driver declaration needs corroboration from both Probe phases.
        reason = ("authored_drawable_prefab" if spawn is True else "current_pools_explicitly_empty"
                  if spawn is False else "no_complete_current_pool_proof")
        if "muzzleSpawnableReason" in q and q["muzzleSpawnableReason"] != reason:
            warn("MUZZLE_CAPABILITY_CONFLICT", actor, red=True)
            known = False
        elif (driver and type(spawn) is bool and "muzzlePoolType" not in q
              and "muzzleEffectCount" not in q and q.get("muzzleSpawnableReason") == reason):
            known = True
        if not known:
            malformed = ((spawn is not None and type(spawn) is not bool)
                         or (pool is not None and pool not in pools)
                         or (effects is not None and not (integral(effects) and effects < 2**31))
                         or (type(spawn) is bool and effects is not None and spawn != (effects > 0))
                         or (pool == "None" and (spawn is True or integral(effects,1))))
            legacy_null = all(k in q and q[k] is None for k in cap_keys)
            if malformed or spawn is not None:
                warn("INVALID_MUZZLE_CAPABILITY", actor, red=True)
            elif not legacy_null or declaration is not False or observed_muzzle or bound_continuous:
                warn("MUZZLE_CAPABILITY_UNPROVEN", actor)
        if known and not driver:
            pool_phases.append(q["phase"])
        (stop_states if q is stop_cap else states).append(spawn if known else None)
    if not states and check_binding:
        warn("MUZZLE_CAPABILITY_UNPROVEN", actor)
    # Stop can contradict earlier declarations, but cannot prove coverage or presentation.
    states.extend(stop_states)
    if False in states and (True in states or observed_muzzle):
        warn("MUZZLE_CAPABILITY_CONFLICT", actor, red=True)
    verified_pool = len(pool_phases) == len(owner_bound) and set(pool_phases) == {"fire", "settle"}
    if continuous and cap.get("muzzleSpawnable") is False and not verified_pool:
        warn("MUZZLE_CAPABILITY_UNPROVEN", actor)
    no_root = (continuous and verified_pool and cap.get("muzzleSpawnable") is False
               and all(x is False for x in states) and not observed_muzzle)
    check_muzzle = check_binding and not no_root
    if check_binding and declaration is not True:
        warn("CONTINUOUS_CAPABILITY_CONFLICT" if declaration is False else "CONTINUOUS_CAPABILITY_UNPROVEN",
             actor, red=declaration is False)
    if check_binding and (not all(any(x.get("phase") == phase for x in owner_bound) for phase in ("fire", "settle"))
                         or not all(x.get("gunBound") is True and x.get("continuous") is True
                                    and x.get("pickupObjectId", gun) == gun
                                    and x.get("gun", resolved) == resolved for x in owner_bound)):
        warn("CONTINUOUS_OWNER_BINDING_UNPROVEN", actor)
    # shot_native.gun is emitted from the actual source gun, rather than
    # the requested case ID. A positive wrong-gun observation vetoes binding.
    if check_binding:
        for row in by_role[actor]:
            if row["type"] == "shot_native" and row["payload"].get("gun") != resolved and not form:
                warn("CONTINUOUS_OWNER_BINDING_UNPROVEN", actor, row, red=True)
                break
    for hit in hits:
        q = hit["payload"]
        if (q.get("version") != 2 or q.get("remoteSlot") != expected_slot or q.get("pickupObjectId") != resolved
                or q.get("route") not in ("shadow_projectile", "shadow_beam", "shot77", "mesh79_generic", "mesh79_primary", "registered_trail") + muzzle_routes
                or q.get("route")=="registered_trail" and not _registered_trail_hit(by_role[actor],by_role[peer],hit,expected_slot,armed[actor],armed[peer])
                or (q.get("route") in muzzle_routes and
                    (declaration is not True or type(q.get("handId")) is not int or not q["handId"]
                     or not integral(q.get("operationId"), 1) or q["operationId"] > 65535))
                or (resolved != gun and not ((gun,resolved)==(59,699) and q.get("route")=="shot77")
                    and not (form and ((q.get("route")=="shot77" and form_wire(q.get("entityId")))
                                       or (q.get("route") in muzzle_routes and all(form_wire(h["payload"].get("entityId"))
                                           for h in hits if h["payload"].get("route")=="shot77")
                                           and any(h["payload"].get("route")=="shot77" for h in hits)))))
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
    end_sample = final[-1]["payload"] if final else {}
    if check_binding and not all(end_sample.get(k) is True for k in ("gunBound", "continuous")):
        warn("CONTINUOUS_MUZZLE_UNBOUND", peer)
    if check_muzzle:
        if not (any(x.get("muzzleSeen") is True and integral(x.get("muzzle"), 1) for x in owner_bound if x.get("phase") == "fire")
                and any(x["payload"].get("continuous") is True and x["payload"].get("muzzleSeen") is True for x in settle)):
            warn("CONTINUOUS_MUZZLE_NOT_EXERCISED", actor)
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
    direct_births = births
    derived, extra, derived_frames, candidate_hits = _derived_births(by_role[actor], by_role[peer], tag, expected_slot,
                                                      resolved, direct_births, armed[actor], quiet, warn)
    proof["verifiedDerivedBirths"] = sorted(derived)
    if candidate_hits:
        proof["verifiedDerivedCandidates"] = [{k: r["payload"][k] for k in ("wire", "visual", "template")}
                                              for r in candidate_hits]
    if integral(births):
        births += len(extra)
    at_stop = stop["payload"].get("births") if stop else None
    seen = set()
    visuals = set()
    # Only promote verified child mappings to count evidence, never to gateSeen or muzzle/beam credit.
    derived_hits = [dict(r, payload=dict(route="shot77", entityId=r["payload"]["wire"],
                                         visualId=r["payload"]["visual"])) for r in candidate_hits]
    first_tail = next((r for r in by_role[peer] if r["type"] == "tail_begin"), None)
    for hit in hits + derived_hits:
        q = hit["payload"]
        if first_tail and hit["seq"] >= first_tail["seq"]:
            warn("LATE_REMOTE_WITNESS", peer, hit, True)
        if q.get("route") in muzzle_routes:
            continue
        if not isinstance(q.get("route"), str) or not all(type(q.get(k)) is int for k in ("entityId", "visualId")):
            continue  # WRONG_REMOTE_WITNESS above
        key = ("shot77" if q["route"]=="registered_trail" else q["route"]), q["entityId"]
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
    if derived:
        proof["conservation"].update(directBirths=direct_births, derivedBirths=len(derived),
                                     additionalDerivedBirths=len(extra))
    if quiet and quiet["payload"].get("valid") is not True:
        warn("OWNER_BIRTHS_UNVERIFIED", actor, quiet)
    if tail_end and tail_end["payload"].get("presented") is False:
        warn("PRESENTATION_REJECTED", peer)
    beam_births = quiet["payload"].get("beamBirths", 0) if quiet else 0
    beam_peak = quiet["payload"].get("beamCount", 0) if quiet else 0
    beams = len({(q.get("route"), q.get("entityId")) for q in (r["payload"] for r in hits) if beam_witness(q)})
    # Do not let malformed IDs reach any identity-indexed counter or legacy
    # occupation/trail helper. Preserve the RED rather than discard bad data.
    count_rows = {}
    for role in (actor, peer):
        count_rows[role] = []
        for r in by_role[role]:
            if invalid_count_identity(r):
                warn("INVALID_COUNT_IDENTITY", role, r, True)
            else:
                count_rows[role].append(r)
    hits = [r for r in count_rows[peer] if r["type"] == "client_sync_witness"]
    shadow_ids = {r["payload"]["entityId"] for r in hits if r["payload"].get("route") == "shadow_beam"}
    for r in count_rows[peer]:
        p = r["payload"]
        if r["type"] == "shot_view" and p.get("instance") in shadow_ids and not beam_view(p):
            warn("INVALID_BEAM_TYPE", peer, r, True)
    beam_children, child_leaves, beam_parts = _beam_lineage(count_rows[actor], armed[actor], quiet, expected_slot, warn)
    takeover, early, replaced = _beam_takeovers(beam_parts, count_rows[actor], count_rows[peer],
                                                hits, armed[peer], flight, expected_slot, warn)
    part_entities, part_samples, child_wires = _peer_beam_parts(beam_parts, count_rows[peer], hits, armed[peer], expected_slot, warn, early)
    # Cardinality alone is not correspondence. Match each individual child
    # generation to its producer wire/part and its verified receiver draw.
    covered_children = {beam for (wire, _), (beam, role, _) in beam_parts.items()
                        if role == "child" and wire in child_wires}
    reflected, factory_ops = _shadow_reflections(count_rows[actor], count_rows[peer], beam_children,
                                                armed[peer], expected_slot, warn)
    covered_children |= reflected
    if covered_children != beam_children:
        warn("BEAM_PART_RECEIVER_UNPROVEN", peer, red=True)
    history = [r for r in by_role[actor] if r["seq"] not in child_leaves]
    if quiet and not beam_history(history, stop, quiet):
        warn("BEAM_EVENT_MISMATCH", actor, red=True)
    owner_alias, _, _, _ = beam_aliases(count_rows[actor], gun=resolved, unsequenced=unsequenced[actor]) if beam_births else (set(), {}, {}, set())
    peer_alias, alias_samples, beam_alias, unseen_beams = (beam_aliases(count_rows[peer], hits, expected_slot,
                                                                        flight=flight, factory_ops=factory_ops, unsequenced=unsequenced[peer])
                                                           if beams else (set(), {}, {}, set()))
    for hit in hits:
        q = hit["payload"]
        if q.get("route") == "shadow_beam" and hit["seq"] in unseen_beams:
            warn("BEAM_PRESENTATION_UNPROVEN", peer, hit)
    if beam_children and quiet and integral(beam_births):
        beam_births += len(beam_children)
        proof["verifiedDerivedBeams"] = sorted(beam_children)
    replacements = takeover.keys() - beam_alias.keys()
    proof["beamTakeovers"] = {i: takeover[i] for i in replacements}
    beams += len(child_wires) - len(beam_alias) - len(replacements)
    witnessed_alias = {p for p in peer_alias if ("shadow_projectile", p) in seen}
    ordinary = births - len(owner_alias) if integral(births) else None
    child_hits = {key for key in seen if key[0] == "mesh79_generic" and key[1] in child_wires}
    entities = len(seen - part_entities - child_hits) + len(child_wires) - len(witnessed_alias) - len(beam_alias) - len(replacements)
    proof["conservation"].update(beamBirths=beam_births, beamCount=beam_peak, remoteBeams=beams,
                                 ownerBeamAliases=len(owner_alias), remoteBeamAliases=len(witnessed_alias),
                                 remoteEntities=entities)
    if not integral(beam_births) or not integral(beam_peak) or beam_peak > beam_births:
        warn("BEAM_LIFETIME_UNPROVEN", actor)
    elif beam_births or beams:
        if not stop or not 0 < beam_peak <= beam_births:
            warn("BEAM_LIFETIME_UNPROVEN", actor)
        if beams != beam_births:
            warn("BEAM_COUNT_MISMATCH", peer, red=True)
    if not integral(births) or not (births or beam_births) or not integral(at_stop) or not fire:
        warn("SHOT_COUNT_UNPROVEN", actor)
    elif at_stop > direct_births:
        warn("OWNER_BIRTH_COUNT_RESET", actor, quiet, True)
    elif not lease_only and entities - beams != ordinary:
        warn("SHOT_COUNT_MISMATCH", peer, red=(bool(seen) or "sourceShot" in proof) and not (non_drawing and leased))
    # Keep every observation. Canonicalize only a proven full-window alias;
    # renderer divergence leaves both witnesses unchanged for occupation.
    occupation_hits = []
    for hit in hits:
        q = hit["payload"]
        if q.get("route") == "shadow_beam" and q["entityId"] in beam_alias:
            route, wire = beam_alias[q["entityId"]]
            hit = dict(hit, payload=dict(q, route=route, entityId=wire))
        occupation_hits.append(hit)
    occupation = visual_occupation(count_rows[actor], count_rows[peer], occupation_hits + derived_hits,
                                   gun if form else resolved, derived, template=resolved)
    for issue in occupation:
        warn(issue, peer, red=issue.startswith("CONCURRENT_"))
    if integral(births) and integral(beam_births):
        subordinate = trail_ownership(count_rows[actor], count_rows[peer], resolved, expected_slot, derived)
        bound_parts = _shot_mesh_parts(count_rows[actor], count_rows[peer], resolved, expected_slot,
                                     derived, armed[actor], quiet, armed[peer], flight, warn)
        primary = {q.get("entityId") for q in (r["payload"] for r in hits)
                   if q.get("route") in ("mesh79_generic", "mesh79_primary") and beam_witness(q)}
        samples_primary = {}
        for r in count_rows[peer]:
            q = r["payload"]
            if (r["type"] == "mesh_view" and q.get("ownerSlot") == expected_slot and q.get("primary") is True
                    and q.get("drawing") is True and q.get("key") in primary):
                samples_primary.setdefault((r.get("frame"),q.get("phase")),set()).add(q["key"])
        for row in flight:
            p = row["payload"]
            counts = [p.get(k) for k in ("shadow", "shot77", "mesh79")]
            if not all(integral(n) for n in counts):
                continue
            at = row["frame"], p.get("phase")
            certified = len(set(subordinate.get(at, ())) | bound_parts.get(at, set()) | part_samples.get(at, set()))
            # Only a causally verified primary beam can use the beam budget.
            if not births and not beam_births and not counts[2]:
                continue  # no emission proof: preserve SHOT_COUNT_UNPROVEN rather than invent a birth
            beam_budget = min(beam_births, len(samples_primary.get((row.get("frame"), p.get("phase")), ())))
            # shadow counts Projectile components; credit only the specific
            # ones proven to belong to a beam in this census.
            linked = alias_samples.get((row.get("frame"), p.get("phase")), ())
            mesh_links = sum(b[0] == "mesh" for b, _ in linked)
            # Credit a simultaneous raw shadow slot only for that exact hidden body / mesh takeover.
            hidden_links = sum(b == ("native", i) for b, _ in linked for i in replaced.get(at, set()) & replacements)
            credit = min(mesh_links + hidden_links, beam_budget) + min(len(linked) - mesh_links - hidden_links, beam_births - beam_budget)
            peak_budget = ordinary - len(extra) + min(counts[1], len(derived_frames.get((row["frame"], p.get("phase")), ())))
            if sum(counts) - min(counts[0], credit) - min(counts[2], certified + beam_budget) > peak_budget:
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
        # Non-periodic checkpoints are never zero credits. After a proved clear window,
        # a positive deadline/handshake observation cannot be erased by a later clear.
        # A foreign epoch cannot supply a zero. Its positive checkpoint still
        # interrupts the streak when physically inside this peer's tail window.
        checkpoints = [r for r in by_role[peer] if r["type"] == "shot_census"
                       and r["payload"].get("phase") in ("tail_deadline", "tail_checkpoint")
                       and (r["payload"].get("epoch") == epoch or
                            tail_start["seq"] < r["seq"] < tail_end["seq"] and not clear(r, True))]
        zeros_seen = []
        proved_clear = False
        for reading in sorted(tail + checkpoints, key=lambda r: r["seq"]):
            if not tail_start["seq"] < reading["seq"] < final[0]["seq"]:
                warn("TAIL_ORDER", peer, reading, True)
            if not clear(reading, True):
                if proved_clear:
                    warn("TAIL_REAPPEARED", peer, reading, True)
                zeros_seen.clear()
                proved_clear = False
            elif reading["payload"]["phase"] == "tail":
                zeros_seen.append(reading)
                if len(zeros_seen) >= 3 and span(zeros_seen[-3], zeros_seen[-1]) >= 198:
                    proved_clear = True
        if (len(zeros_seen) < 3 or span(zeros_seen[-3], zeros_seen[-1]) < 198
                or not clear(final[0], True)
                or not integral(tail_end["payload"].get("zeros"), 3)):
            warn("TAIL_NOT_STABLY_CLEAR", peer)
        if decision[peer] and tail_end["seq"] >= decision[peer]["seq"]:
            warn("PREMATURE_TAIL_DECISION", peer, tail_end, True)
    if not decisions or decisions[0].get("outcome") != "clear":
        warn("TAIL_NOT_RELEASED", str(decisions[0].get("outcome")) if decisions else "missing")
    # The ownership contradiction stands even without a usable peak census.
    conflicts = (subordinate.conflicts if integral(births) and integral(beam_births)
                 else _conflicting_trails(by_role[actor], resolved, expected_slot))
    if conflicts:
        warn("CONFLICTING_TRAIL_SOURCE", actor, next(iter(conflicts.values())), True)
    body = wire_body_contract(by_role[actor], by_role[peer], resolved, births)
    if body is not None:
        proof["wireBody"] = body
        if body["status"] != "GREEN":
            warn(body["reason"], peer, red=body["status"] == "RED")
        elif (body["hiddenWires"] and not continuous and not lease_only and beam_births == beams == 0
              and all(r["payload"].get("route") == "shot77" for r in hits)
              and len(seen) == body["expectedVisible"]):
            # Only reconcile the original discrete count. Never clear tail/identity/peak faults.
            visible = body["expectedVisible"]
            proof["conservation"]["expectedVisible"] = visible
            issues[:] = [v for v in issues if v["detail"] != "SHOT_COUNT_MISMATCH " + peer]
            # Drawable is an observation of visible bodies. A proven hidden birth
            # may count toward lifecycle totals, but cannot buy a drawable slot.
            for row in flight:
                if integral(row["payload"].get("drawable")) and row["payload"]["drawable"] > visible:
                    warn("REMOTE_DRAWABLE_PEAK_EXCEEDS_VISIBLE", peer, row, True)
                    break
    _trail_terminal_gate(by_role[actor], by_role[peer], expected_slot, issues, derived, resolved, direct_births)
    return dict(caseId=tag, actor=actor, status=worst(issues), issues=issues, witness=proof)


def _body_id(x):
    return type(x) is int and x != 0


def _conflicting_trails(owner, gun, slot):
    born, observations = set(), {}
    for r in owner:
        q = r["payload"]
        if r["type"] == "shot_native" and q.get("gun") == gun and _body_id(q.get("instance")):
            born.add(q["instance"])
        if (r["type"] != "owned_trail_sample" or q.get("ownerVerified") is not True
                or q.get("ownerSlot") != slot or q.get("sourceShot") not in born
                or not integral(q.get("wire"), 1) or not integral(q.get("part"))
                or not _body_id(q.get("trail"))):
            continue
        # This stream is already scoped to one owner. A receiver mesh key is
        # a claimed binding, not part of the local trail observation's identity.
        observation = (r["frame"], r["tMonoMs"], q["trail"])
        sources, meshes = observations.setdefault(observation, (set(), {}))
        sources.add(q["sourceShot"])
        meshes.setdefault((slot, q["wire"], q["part"]), r)
    return {mesh: row for sources, meshes in observations.values() if len(sources) > 1
            for mesh, row in meshes.items()}


class _TrailCredits(dict):
    """Receiver credits by (frame, phase), with the rejected owner identities."""


_base_trail_ownership = trail_ownership


def trail_ownership(owner, peer, gun, slot, derived=()):
    conflicts = _conflicting_trails(owner, gun, slot)
    if conflicts:
        # The receiver identifies a mesh only by slot/wire/part. Do not let
        # another sample of that same disputed mesh restore its peak credit.
        owner = [r for r in owner if r["type"] != "owned_trail_sample" or
                 tuple(r["payload"].get(k) for k in ("ownerSlot", "wire", "part")) not in conflicts]
    credits = _TrailCredits(_base_trail_ownership(owner, peer, gun, slot, derived))
    credits.conflicts = conflicts
    return credits


def wire_body_contract(owner, peer, gun, births):
    """Only independent native observations can authorize an anonymous shell."""
    from collections import defaultdict
    from itertools import chain

    captures = [r for r in owner if r["type"] == "shot_capture"]
    if not (any(r["payload"].get("template") == -1 for r in captures)
            or any(r["type"] == "shot_visual" and
                   (r["payload"].get("template") == -1 or r["payload"].get("shell") is True) for r in peer)):
        return None
    native, views, samples, hits = (defaultdict(list) for _ in range(4))
    sent, wires, identities, hidden = set(), set(), set(), []
    incomplete = not integral(births, 1) or len(captures) != births
    # Views from older probes lack a generation. Resolve them only against
    # this owner's generation anchors; never share views across pooled lives.
    frame_gens, openings, active = defaultdict(set), {}, {}
    for r in owner:
        p = r["payload"]
        i, gen = p.get("instance"), p.get("borrowGen")
        if not (_body_id(i) and integral(gen, 1) and integral(r.get("frame"))):
            continue
        # Only the first confirmed anchor starts a borrow. A later sample of
        # an already known borrow is evidence for that life, not a new start.
        if ((i, gen) not in openings and
                ((r["type"] == "shot_native" and type(p.get("gun")) is int and p["gun"] == gun
                  and type(p.get("sprite")) is bool and type(p.get("drawing")) is bool)
                 or (r["type"] == "shot_capture" and integral(p.get("wire"), 1)
                     and type(p.get("template")) is int and p["template"] in (-1, gun)
                     and integral(p.get("flags")) and p["flags"] < 256))):
            openings[i, gen] = r
            frame_gens[i, r["frame"]].add(gen)
    stream = chain((r for r in owner if r["type"] in ("shot_native", "shot_capture", "shot_view", "shot_sent")),
                   (r for r in peer if r["type"] in ("shot_visual", "client_sync_witness")))
    for r in stream:
        p = r["payload"]
        if r["type"] in ("shot_native", "shot_capture", "shot_view"):
            i, gen = p.get("instance"), p.get("borrowGen")
            if not _body_id(i):
                incomplete = True
                continue
            if r["type"] == "shot_view" and "borrowGen" not in p:
                gens = frame_gens.get((i, r.get("frame")), ())
                gen = active.get(i)
                if gen is None and len(gens) == 1:
                    gen = next(iter(gens))
                elif gens and gen not in gens:
                    gen = None  # before a different borrow's anchor: ambiguous
            if not integral(gen, 1):
                incomplete = True
                continue
            if r["type"] == "shot_view":
                views[i, gen].append(r)
            else:
                if openings.get((i, gen)) is r:
                    active[i] = gen
                    del openings[i, gen]
                if r["type"] == "shot_native":
                    native[i, gen].append(p)
        elif r["type"] in ("shot_sent", "shot_visual"):
            if not integral(p.get("wire"), 1):
                incomplete = True
                continue
            if r["type"] == "shot_sent":
                sent.add(p["wire"])
            else:
                samples[p["wire"]].append(p)
        elif r["type"] == "client_sync_witness" and p.get("route") == "shot77":
            if not integral(p.get("entityId"), 1) or not _body_id(p.get("visualId")):
                incomplete = True
                continue
            hits[p["entityId"]].append(p["visualId"])

    def fail(reason, w):
        return {"status": "RED", "reason": reason, "wire": w}

    for r in captures:
        p = r["payload"]
        i, w, g, tm = (p.get(k) for k in ("instance", "wire", "borrowGen", "template"))
        if not (_body_id(i) and integral(w, 1) and integral(g, 1) and type(tm) is int
                and tm in (-1, gun) and integral(r.get("frame"))):
            incomplete = True
            continue
        key = (i, g)
        incomplete |= (w in wires or key in identities)
        wires.add(w)
        identities.add(key)
        # Unknown or duplicate native rows veto clearance, not a separately
        # proven contradiction. Only affirmative geometry can contradict empty.
        states = {(n["sprite"], n["drawing"]) for n in native[key]
                  if type(n.get("gun")) is int and n["gun"] == gun
                  and type(n.get("sprite")) is bool and type(n.get("drawing")) is bool}
        if len(native[key]) != 1 or len(states) != 1:
            incomplete = True
        same = [v["payload"] for v in views[key] if integral(v.get("frame")) and v["frame"] == r["frame"]]
        empty = (tm == -1 and states == {(False, False)}
                 and any("renderer" in v and v["renderer"] is None and v.get("drawing") is not True for v in same)
                 and not any(_body_id(v["payload"].get("renderer")) for v in views[key]))
        # Native main sprite is independent of production flags. Merely enabled
        # child renderer (or flag + peer white shell) does not prove geometry.
        visible = (True, True) in states
        flags_ok = integral(p.get("flags")) and p["flags"] < 256
        if not flags_ok:
            incomplete = True
        valid = [s for s in samples[w] if type(s.get("template")) is int and s["template"] == tm
                 and type(s.get("drawing")) is bool and _body_id(s.get("visual"))
                 and (tm != -1 or s.get("shell") is True)]
        draws = {s["visual"] for s in valid if s["drawing"]}
        if empty and (draws or hits[w]):
            return fail("UNEXPECTED_VISIBLE_BODY", w)
        if empty and flags_ok and p["flags"] & 1:
            return fail("UNEXPECTED_BODY_VISIBLE_FLAG", w)
        if len(valid) != len(samples[w]) or not valid:
            incomplete = True
        if empty:
            if any("renderer" not in v["payload"] or v["payload"]["renderer"] is not None
                   or v["payload"].get("drawing") is True or not integral(v.get("frame")) for v in views[key]):
                incomplete = True
            hidden.append(w)
        elif visible:
            if not draws.intersection(hits[w]) or (flags_ok and not p["flags"] & 1):
                return fail("MISSING_VISIBLE_BODY", w)
            if not any(_body_id(v.get("renderer")) and v.get("drawing") is True for v in same):
                incomplete = True
            if len(draws) != 1 or len(hits[w]) != 1:
                return fail("AMBIGUOUS_VISIBLE_BODY", w)
        else:
            # A requested visible body AND an independently active child with
            # an explicitly hidden peer still fail the original negative gate.
            # Neither the flag nor that renderer can authorize a white shell.
            if (flags_ok and p["flags"] & 1 and valid and not draws and not hits[w]
                    and any(_body_id(v.get("renderer")) and v.get("drawing") is True for v in same)):
                return fail("MISSING_VISIBLE_BODY", w)
            incomplete = True
    if (incomplete or set(samples) != wires or set(native) != identities or sent != wires
            or set(hits) - wires or set(views) - identities):
        return {"status": "YELLOW", "reason": "BODY_GEOMETRY_UNPROVEN"}
    return {"status": "GREEN", "hiddenWires": sorted(hidden), "expectedVisible": births - len(hidden)}


def _trail_payload_issue(kind, p):
    """Validate flat native-trail telemetry before older code can hash or credit it."""
    end = kind == "owned_trail_terminal"
    ints = ("ownerSlot", "sourceShot", "trail", "borrowGen", "sourceBorrowGen",
            "wire", "part", "boundWire", "boundPart", "currentWire", "currentPart",
            "boundFilter", "currentFilter", "effectiveIndices", "vertices", "observedFrame", "trailEpoch",
            "birthFrame", "birthFilter", "birthRenderer", "bodyRenderer")
    bools = ("ownerVerified", "drawing", "terminal", "bindingConflict",
             "sameGen", "sourceMatch", "ownerMatch", "filterMatch")
    strings = ("caseId", "phase", "bindingState", "reason")
    if (any(isinstance(v, (list, dict)) for v in p.values())
            or any(k in p and type(p[k]) is not int for k in ints)
            or any(k in p and type(p[k]) is not bool for k in bools)
            or any(k in p and type(p[k]) is not str for k in strings)
            or any(k in p and p[k] < 0 for k in ("observedFrame", "currentWire", "boundWire"))
            or any(k in p and p[k] < -1 for k in ("currentPart", "boundPart", "vertices", "effectiveIndices"))):
        return "INVALID_TRAIL_IDENTITY"
    if ("boundWire" in p) != ("boundPart" in p) or ("wire" in p) != ("part" in p):
        return "INVALID_TRAIL_IDENTITY"
    if ((end or p.get("ownerVerified") is True) and "boundWire" in p and "wire" in p
            and (p["wire"], p["part"]) != (p["boundWire"], p["boundPart"])):
        return "INVALID_TRAIL_IDENTITY"
    # Native probe ObserveTrails: diagnostic current* may change without
    # changing the lifetime's frozen binding. No case-specific identifiers.
    if any(k in p for k in ("bindingState", "boundFilter", "currentFilter", "effectiveIndices", "reason")):
        common = ("caseId", "phase", "ownerSlot", "observedFrame", "sourceShot", "trail", "borrowGen",
                  "boundFilter", "boundWire", "boundPart", "currentFilter", "currentWire", "currentPart",
                  "bindingState", "effectiveIndices")
        specific = ("reason",) if end else ("ownerVerified", "wire", "part", "drawing", "vertices")
        if not all(k in p for k in common + specific):
            return "INVALID_TRAIL_IDENTITY"
        state = p["bindingState"]
        if state not in ("missing", "verified", "conflict", "retained"):
            return "INVALID_TRAIL_IDENTITY"
        # A retained sample has no ownership credit. Only an exhausted terminal
        # may carry the original frozen binding into the retirement checks.
        if state == "retained" and (
                (end and (p["reason"] != "indices_exhausted" or p["effectiveIndices"] != 0))
                or (not end and (p["ownerVerified"] is not False or (p["wire"], p["part"]) != (0, -1)))
                or not p["boundFilter"]
                or not p["boundWire"] or p["boundPart"] < 0
                or (p["currentFilter"], p["currentWire"], p["currentPart"])
                    != (p["boundFilter"], p["boundWire"], p["boundPart"])):
            return "CONFLICTING_TRAIL_BINDING"
        if not end and state == "conflict":
            return "CONFLICTING_TRAIL_BINDING"
        if end and p["reason"] not in ("destroyed", "indices_exhausted"):
            return "INVALID_TRAIL_IDENTITY"
        frozen = (p["boundWire"], p["boundPart"], p["boundFilter"])
        if p["boundWire"] and (p["boundPart"] < 0 or not p["boundFilter"]):
            return "INVALID_TRAIL_IDENTITY"
        if not p["boundWire"] and (p["boundFilter"] or p["boundPart"] != -1):
            return "INVALID_TRAIL_IDENTITY"
        if state == "verified" and (not p["boundWire"] or
                frozen != (p["currentWire"], p["currentPart"], p["currentFilter"])):
            return "CONFLICTING_TRAIL_BINDING"
        if state == "missing" and (p["currentWire"], p["currentPart"]) != (0, -1):
            return "CONFLICTING_TRAIL_BINDING"
        if not end and ((state == "verified") != p["ownerVerified"] or
                        not p["ownerVerified"] and (p["wire"], p["part"]) != (0, -1)):
            return "CONFLICTING_TRAIL_BINDING"
    if p.get("bindingConflict") is True:
        return "CONFLICTING_TRAIL_SOURCE"
    return None


def _trail_direct_gate(owner, peer, slot, gun, direct_count, derived, lives, direct, registrations,
                       armed, observer, decision, scoped, fail):
    from collections import Counter, defaultdict
    source, stages, source_seq = Counter(), defaultdict(list), {}
    for row in peer:
        k, p = row["type"], row["payload"]
        if k == "shadow_trail_source":
            if (not scoped(row, observer, decision) or type(p.get("ownerSlot")) is not int
                    or p["ownerSlot"] != slot or type(p.get("gun")) is not int or p["gun"] != gun
                    or not _body_id(p.get("sourceShot")) or not integral(p.get("borrowGen"), 1)
                    or not integral(p.get("trailEpoch"), 1)):
                fail("INVALID_SHADOW_TRAIL_SOURCE")
                continue
            key = (p["sourceShot"], p["borrowGen"], p["trailEpoch"])
            source[key] += 1
            source_seq[key] = row["seq"]
        elif k in ("shadow_trail_birth", "shadow_trail_draw", "shadow_trail_end", "shadow_trail_conflict"):
            if (not scoped(row, observer, decision) or p.get("ownerSlot") != slot
                    or any(type(p.get(f)) is not int for f in ("ownerSlot", "sourceShot", "borrowGen",
                            "trailEpoch", "trail", "birthFrame", "observedFrame", "birthFilter"))
                    or not all(_body_id(p[f]) for f in ("sourceShot", "trail", "birthFilter"))
                    or not integral(p["borrowGen"], 1) or not integral(p["trailEpoch"], 1)
                    or not integral(p["birthFrame"]) or p["observedFrame"] < p["birthFrame"]):
                fail("INVALID_SHADOW_TRAIL_COMPONENT")
                continue
            identity = (p["sourceShot"], p["borrowGen"], p["trailEpoch"], p["trail"])
            stages[identity].append(row)
    if not direct and not stages:
        return
    # No cross-process object IDs, frame proximity, or equal counts match multiple candidates.
    # Match the uniquely evidenced native root and its sole eligible pre-detach component.
    roots = Counter((q["instance"], q["borrowGen"]) for row in owner if row["type"] == "shot_native"
                    and _same_birth_scope(row, armed, slot) and armed["seq"] < row["seq"]
                    and (q := row["payload"]).get("gun") == gun and _body_id(q.get("instance"))
                    and integral(q.get("borrowGen"), 1) and (q["instance"], q["borrowGen"]) not in derived)
    if (len(direct) != 1 or len(stages) != 1 or len(source) != 1 or sum(source.values()) != 1
            or len(roots) != 1 or sum(roots.values()) != 1 or type(direct_count) is not int or direct_count != 1):
        fail("TRAIL_DIRECT_SOURCE_AMBIGUOUS")
        return
    origin, identity = next(iter(direct)), next(iter(stages))
    if (origin[:2] not in roots or identity[:3] not in source
            or sum(other[:2] == origin[:2] for other in lives) != 1):
        fail("TRAIL_DIRECT_SOURCE_AMBIGUOUS")
        return
    rows = stages[identity]
    hits = [r for r in peer if r["type"] == "client_sync_witness"
            and r["payload"].get("route") == "shadow_projectile" and r["payload"].get("entityId") == identity[0]
            and r["payload"].get("pickupObjectId") == gun and r["payload"].get("remoteSlot") == slot
            and scoped(r, observer, decision)]
    if len(hits) != 1 or not source_seq[identity[:3]] < rows[0]["seq"]:
        fail("TRAIL_DIRECT_SOURCE_AMBIGUOUS")
        return
    first, last = rows[0]["payload"], rows[-1]["payload"]
    renderer, body = first.get("birthRenderer"), first.get("bodyRenderer")
    if (not _body_id(renderer) or type(body) is not int or renderer == body
            or any(row["type"] == "shot_view" and row["payload"].get("instance") == identity[0]
                   and row["payload"].get("renderer") == renderer and scoped(row, observer, decision)
                   for row in peer)):
        fail("TRAIL_DIRECT_RENDERER_ALIASES_BODY")
        return
    if (len(rows) < 3 or rows[0]["type"] != "shadow_trail_birth" or rows[-1]["type"] != "shadow_trail_end"
            or first["observedFrame"] != first["birthFrame"] or last.get("reason") != "destroyed"
            or any(row["type"] != "shadow_trail_draw" or not integral(row["payload"].get("effectiveIndices"), 1)
                   or row["payload"].get("drawing") is not True or type(row["payload"].get("renderer")) is not int
                   or row["payload"]["renderer"] != renderer or row["payload"].get("sameFilter") is not True
                   or type(row["payload"].get("currentFilter")) is not int
                   or row["payload"]["currentFilter"] != first["birthFilter"] for row in rows[1:-1])
            or any(type(row["payload"].get("birthRenderer")) is not int or row["payload"]["birthRenderer"] != renderer
                   or type(row["payload"].get("bodyRenderer")) is not int or row["payload"]["bodyRenderer"] != body
                   for row in rows)
            or any((q["birthFilter"], q["birthFrame"]) != (first["birthFilter"], first["birthFrame"])
                   or q["observedFrame"] < previous["payload"]["observedFrame"]
                   for previous, row in zip(rows, rows[1:]) if (q := row["payload"]))):
        fail("TRAIL_DIRECT_LIFETIME_UNPROVEN")
        return
    # An additional drawn mesh is independent only when its admitted wire/part maps to a different birth.
    mappings = defaultdict(set)
    for row in owner:
        q = row["payload"]
        if row["type"] == "mesh_source_wire" and _same_birth_scope(row, armed, slot):
            mappings[q["meshWire"], q["part"]].add((q["sourceShot"], q["borrowGen"]))
    for ident, reg in registrations.items():
        mappings[reg[:2]].add(ident[:2])
    for row in peer:
        q = row["payload"]
        if row["type"] == "mesh_view" and q.get("ownerSlot") == slot and q.get("drawing") is True:
            sources = mappings.get((q.get("key"), q.get("part")), set())
            if len(sources) != 1 or origin[:2] in sources:
                fail("TRAIL_DIRECT_NETWORK_OVERLAP")
                break


def _trail_terminal_gate(owner, peer, slot, issues, derived=(), gun=None, direct_count=None):
    """Per-case streams. Only the recipient orders its own views, End and census.
    Producer borrowGen is not the receiver mesh's generation or a remote Unity ID.
    Old owned_trail_sample rows may give diagnostics or corroborate older
    peak accounting, but do not establish L4 admission without registration.
    """
    from collections import defaultdict
    births, owners, observed, terminal = defaultdict(set), defaultdict(set), set(), set()
    parts, strict = defaultdict(set), set()
    pending, bindings = [], defaultdict(set)
    verified = set()
    frozen_bindings = {}
    # Unbound geometry is an independent component lifetime, never a body/view proxy.
    lives, closed, registrations, direct = {}, set(), {}, set()
    live_frames, unbound_samples = defaultdict(lambda: defaultdict(set)), defaultdict(list)
    armed = next((r for r in owner if r["type"] == "gun_armed"), None)
    observer = next((r for r in peer if r["type"] == "gun_armed"), None)
    decision = next((r for r in peer if r["type"] == "gun_decision"), None)
    owner_decision = next((r for r in owner if r["type"] == "gun_decision"), None)
    def scoped(row, boundary, limit):
        return (_same_birth_scope(row, boundary, slot) and limit is not None
                and boundary["seq"] < row["seq"] < limit["seq"])
    def scope_failure(code):
        note(issues, "RED", code)
    for instance, gen in derived:
        births[instance].add(gen)
    for r in owner:
        p, kind = r["payload"], r["type"]
        if kind == "shot_native" and _body_id(p.get("instance")):
            births[p["instance"]].add(p.get("borrowGen"))
        if kind == "trail_component_conflict":
            scope_failure("CONFLICTING_TRAIL_BINDING")
        if kind == "trail_component_revived":
            scope_failure("TRAIL_SOURCE_REVIVED")
        if kind in ("trail_component_birth", "trail_component_frame", "trail_component_register"):
            if not scoped(r, armed, owner_decision):
                scope_failure("INVALID_TRAIL_COMPONENT_SCOPE")
                continue
            fields = ("sourceShot", "borrowGen", "trail", "birthFilter", "birthFrame", "observedFrame")
            if (any(type(p.get(k)) is not int for k in fields) or p.get("ownerSlot") != slot
                    or type(p.get("ownerSlot")) is not int or not _body_id(p["sourceShot"])
                    or not _body_id(p["trail"]) or not _body_id(p["birthFilter"])
                    or not integral(p["borrowGen"], 1) or not integral(p["birthFrame"])):
                note(issues, "RED", "INVALID_TRAIL_COMPONENT")
                continue
            ident = (p["sourceShot"], p["borrowGen"], p["trail"])
            epoch = p.get("trailEpoch")
            if "trailEpoch" in p and not integral(epoch, 1):
                scope_failure("INVALID_TRAIL_COMPONENT_SCOPE")
                continue
            f, base = p["observedFrame"], (p["birthFilter"], p["birthFrame"], epoch)
            if kind == "trail_component_birth":
                if ident in lives or f != base[1]:
                    note(issues, "RED", "CONFLICTING_TRAIL_COMPONENT")
                    continue
                lives[ident] = [base, None, True, None, False, p.get("birthRenderer"), p.get("bodyRenderer"), r["seq"]]
                continue
            data = lives.get(ident)
            if not data or data[0] != base or data[3] is not None:
                note(issues, "RED", "CONFLICTING_TRAIL_COMPONENT")
                continue
            if kind == "trail_component_register":
                w, k, v = (p.get(n) for n in ("boundWire", "boundPart", "boundFilter"))
                if (epoch is None or not integral(w, 1) or w >= 2**32 or not integral(k) or k > 255
                        or type(v) is not int or v != base[0] or f < base[1]
                        or ident in registrations or any(other[0] == w for other in registrations.values())):
                    scope_failure("CONFLICTING_TRAIL_BINDING")
                else:
                    registrations[ident] = (w, k, v, epoch, f)
                continue
            if ident in registrations or p.get("competing") is not False or p.get("captured") is not False:
                note(issues, "RED", "CONFLICTING_TRAIL_BINDING")
                continue
            if p.get("destroyed") is True:
                data[3] = f
                data[2] &= (data[1] is not None and f in (data[1], data[1]+1)
                            and type(p.get("effectiveIndices")) is int and p["effectiveIndices"] == -1
                            and p.get("sameFilter") is False and type(p.get("currentFilter")) is int
                            and p["currentFilter"] == 0)
            else:
                indices, drawing = p.get("effectiveIndices"), p.get("drawing", False)
                if (p.get("destroyed") is not False or type(indices) is not int or indices < -1
                        or type(drawing) is not bool or drawing and indices <= 0
                        or p.get("sameFilter") is not True or type(p.get("currentFilter")) is not int
                        or p["currentFilter"] != base[0]):
                    scope_failure("CONFLICTING_TRAIL_COMPONENT")
                    continue
                data[2] &= indices == 0 and (f == base[1] if data[1] is None else f in (data[1], data[1]+1))
                data[1] = f
                live_frames[ident][f].add((indices, drawing))
                if drawing:
                    render, body = data[5:7]
                    if (not _body_id(render) or type(body) is not int or render == body
                            or type(p.get("currentRenderer")) is not int or p["currentRenderer"] != render
                            or p.get("birthRenderer") != render or p.get("bodyRenderer") != body):
                        scope_failure("TRAIL_DIRECT_RENDERER_ALIASES_BODY")
                    else:
                        data[4] = True
            continue
        if kind not in ("owned_trail_sample", "owned_trail_terminal"):
            continue
        end = kind == "owned_trail_terminal"
        if not end and p.get("ownerVerified") is False and p.get("wire") == 0 and not p.get("boundWire"):
            unbound_samples[(p.get("sourceShot"), p.get("borrowGen"), p.get("trail"))].append(r)
        if "boundFilter" in p:
            ident = (p["sourceShot"], p["borrowGen"], p["trail"])
            frozen = (p["ownerSlot"], p["boundWire"], p["boundPart"], p["boundFilter"])
            reg = registrations.get(ident)
            expected_filter = reg[2] if reg else p["boundFilter"]
            # A missing capture isn't a changed filter. A live explicit mismatch
            # is conclusive even when the probe's separate conflict row is absent.
            if not end and (p.get("sameFilter", True) is not True
                            or expected_filter and (p.get("filterMatch") is False
                                or p["currentFilter"] not in (0, expected_filter))):
                scope_failure("CONFLICTING_TRAIL_COMPONENT")
            if p["boundWire"]:
                if (not reg or frozen != (slot,) + reg[:3] or type(p.get("trailEpoch")) is not int
                        or p["trailEpoch"] != reg[3] or p["observedFrame"] < reg[4]
                        or not scoped(r, armed, owner_decision)
                        or (ident not in frozen_bindings and (p.get("phase") != "register" or p["observedFrame"] != reg[4]))):
                    scope_failure("TRAIL_REGISTRATION_UNPROVEN")
                    # Keep legacy diagnostic checks; a RED case cannot take L4 credit.
            if not end and p.get("ownerVerified") is True:
                frozen_bindings.setdefault(ident, (frozen, p["observedFrame"]))
            prior = frozen_bindings.get(ident)
            if (prior or p["boundWire"]) and (not prior or prior[0] != frozen):
                note(issues, "RED", "CONFLICTING_TRAIL_BINDING")
            if p["bindingState"] == "retained":
                # A retained row can only continue a previously verified lifetime.
                pair = (frozen[:3], ident)
                if pair not in verified or not prior or prior[0] != frozen or p["observedFrame"] < prior[1]:
                    note(issues, "RED", "RETAINED_TRAIL_UNPROVEN")
                    continue
                if pair in terminal:
                    note(issues, "RED", "TRAIL_SOURCE_REVIVED")
                    continue
                if not end:
                    continue  # live retention grants neither terminal nor peak credit
                # Fall through: retire this verified key using the ordinary peer checks.
        if not end and p.get("ownerVerified") is not True:
            continue   # exact unbound sentinel has no identity and grants nothing
        wire, part, source, trail = (p.get(f) for f in ("wire", "part", "sourceShot", "trail"))
        if end and "boundWire" in p:
            wire, part = p["boundWire"], p["boundPart"]
        ident0 = (source, p.get("borrowGen"), trail)
        if end and wire == 0 and part == -1 and ident0 in lives:
            data = lives[ident0]
            if (ident0 in closed or data[3] != p.get("observedFrame") or data[0][2] != p.get("trailEpoch")
                    or not scoped(r, armed, owner_decision)
                    or p.get("reason") != "destroyed" or p.get("bindingState") != "missing"
                    or type(p.get("effectiveIndices")) is not int or p["effectiveIndices"] != -1
                    or type(p.get("currentFilter")) is not int or p["currentFilter"] != 0
                    or p.get("ownerSlot") != slot or p.get("borrowGen") not in births[source]):
                scope_failure("TRAIL_ZERO_LIFETIME_UNPROVEN")
            elif data[4] and data[0][2] is not None:
                direct.add(ident0)
            elif not data[2]:
                scope_failure("TRAIL_ZERO_LIFETIME_UNPROVEN")
            closed.add(ident0)
            continue
        # currentWire/currentPart are diagnostic only, never a terminal binding.
        if (type(p.get("ownerSlot")) is not int or p["ownerSlot"] != slot or
                not integral(wire, 1) or not integral(part) or not _body_id(source)):
            note(issues, "RED", "INVALID_TRAIL_IDENTITY")
            continue
        key = (slot, wire, part)
        if "boundFilter" not in p:
            scope_failure("TRAIL_REGISTRATION_UNPROVEN")
        parts[wire].add(part)
        observed.add(key)
        qualified = end or any(k in p for k in ("borrowGen", "sourceBorrowGen", "bindingState"))
        if qualified:
            gen = p.get("borrowGen", p.get("sourceBorrowGen"))
            if (not integral(gen, 1) or not _body_id(trail) or
                    "sourceBorrowGen" in p and (not integral(p["sourceBorrowGen"], 1) or p["sourceBorrowGen"] != gen)):
                note(issues, "RED", "INVALID_TRAIL_IDENTITY")
                continue
            strict.add(key)
            ident = (source, gen, trail)
            if gen not in births[source]:
                note(issues, "RED", "TRAIL_BORROW_UNPROVEN")
            if end:
                if (key, ident) not in verified:
                    note(issues, "RED", "TRAIL_TERMINAL_BINDING_UNPROVEN")
                terminal.add((key, ident))
            else:
                verified.add((key, ident))
                if (key, ident) in terminal:
                    note(issues, "RED", "TRAIL_SOURCE_REVIVED")
            owners[key].add(ident)
            bindings[ident].add(key)
        else:
            if not births[source]:
                note(issues, "YELLOW", "TRAIL_SOURCE_BIRTH_UNPROVEN")
            pending.append((key, source, trail))
    for (s, w, part), (source, gen, tid) in sorted(verified - terminal):
        note(issues, "RED", f"MISSING_TRAIL_LOCAL_TERMINAL slot={s} wire={w} part={part}"
             f" source={source} borrowGen={gen} trail={tid}")
    # A single physical filter or trail identity must not attest two source lifetimes.
    for ident in closed:
        if any(other != ident and (other[2] == ident[2] or data[0][0] == lives[ident][0][0])
               for other, data in lives.items()):
            note(issues, "RED", "CONFLICTING_TRAIL_SOURCE")
    for ident in lives:
        if ident not in closed and ident not in bindings:
            note(issues, "RED", "MISSING_TRAIL_LOCAL_TERMINAL")
    for ident, samples in unbound_samples.items():
        if ident not in lives:
            scope_failure("TRAIL_COMPONENT_BIRTH_UNPROVEN")
            continue
        base = lives[ident][0]
        for sample in samples:
            q = sample["payload"]
            observed_states = live_frames[ident].get(q.get("observedFrame"), set())
            if (sample["seq"] < lives[ident][7] or not scoped(sample, armed, owner_decision)
                    or q.get("trailEpoch") != base[2]
                    or q.get("currentFilter") != base[0] or q.get("bindingState") != "missing"
                    or (q.get("effectiveIndices"), q.get("drawing")) not in observed_states
                    or ident in closed and ident not in direct
                       and (q.get("effectiveIndices") != 0 or q.get("drawing") is not False)):
                scope_failure("CONFLICTING_TRAIL_GEOMETRY")
    if closed.intersection(bindings):
        note(issues, "RED", "CONFLICTING_TRAIL_BINDING")
    if any((reg[:2] not in {key[1:] for key in bindings[ident]}) for ident, reg in registrations.items()):
        scope_failure("TRAIL_REGISTRATION_UNPROVEN")
    _trail_direct_gate(owner, peer, slot, gun, direct_count, derived, lives, direct, registrations,
                       armed, observer, decision, scoped, scope_failure)
    if not observed:
        return
    # Legacy traces do not label source generation. Do not join an ambiguous
    # reborrow or let an unqualified observation launder an explicit generation.
    for key, source, trail in pending:
        if (len(births[source]) > 1 or
                key in strict and not any(s == source and t == trail for s, _, t in owners[key])):
            note(issues, "RED", "TRAIL_BORROW_UNPROVEN")
    for key in strict:
        if len(owners[key]) > 1:
            note(issues, "RED", "CONFLICTING_TRAIL_SOURCE")
    if any(len(keys) > 1 for keys in bindings.values()):
        note(issues, "RED", "CONFLICTING_TRAIL_BINDING")
    by_wire, ends, clear = defaultdict(list), defaultdict(list), []
    decisions = [r for r in peer if r["type"] == "gun_decision"]
    decision = decisions[0] if len(decisions) == 1 else None
    for r in peer:
        p, kind = r["payload"], r["type"]
        if (kind == "shot_census" and p.get("phase") in ("tail", "final", "late")
                and (not registrations or scoped(r, observer, decision))
                and decision and r["seq"] < decision["seq"]
                and p.get("epoch") == decision["payload"].get("epoch")
                and integral(p.get("mesh79")) and p["mesh79"] == 0):
            clear.append(r)
        if p.get("ownerSlot") != slot:
            continue
        if kind in ("mesh_view", "mesh_end") and any(reg[0] == p.get("key" if kind == "mesh_view" else "wire")
                                                        for reg in registrations.values()):
            final_epoch = decision["payload"].get("epoch") if decision else None
            fire_end = False
            if kind == "mesh_end" and p.get("epoch") == 0:
                # A census publishes mesh_end before its own summary. Never skip a
                # prior summary (including one on the same frame) to find a match.
                census = min((c for c in peer if c["type"] == "shot_census" and r["seq"] < c["seq"]
                              and scoped(c, observer, decision)), key=lambda c: c["seq"], default=None)
                fire_end = (census is not None and census["frame"] == r["frame"]
                            and census["payload"].get("phase") == "fire"
                            and integral(census["payload"].get("epoch")) and census["payload"]["epoch"] == 0
                            and not any(c["seq"] < census["seq"] and scoped(c, observer, decision)
                                        and (c["type"] == "tail_begin" or c["type"] == "shot_census"
                                             and c["payload"].get("phase") in ("drain", "tail", "tail_deadline", "final", "late"))
                                        for c in peer))
            if (not scoped(r, observer, decision)
                    or not integral(final_epoch, 1) or not integral(p.get("epoch")) or p["epoch"] > final_epoch
                    or kind == "mesh_end" and (not observer["frame"] <= r["frame"] <= decision["frame"]
                        or (p["epoch"] != final_epoch and not fire_end) or not integral(p.get("part")))):
                scope_failure("INVALID_TRAIL_RECEIVER_SCOPE")
                continue
        if kind == "mesh_view" and p.get("key") in parts:
            w = p["key"]
            if (not integral(p.get("part")) or type(p.get("drawing")) is not bool
                    or type(p.get("primary")) is not bool or "vertices" in p and not integral(p["vertices"])
                    or "effectiveIndices" in p and not integral(p["effectiveIndices"], -1)):
                note(issues, "RED", "INVALID_TRAIL_MESH_VIEW")
                continue
            parts[w].add(p["part"])
            by_wire[w].append(r)
        if kind == "mesh_end" and p.get("wire") in parts:
            if "part" in p and not integral(p["part"]):
                note(issues, "RED", "INVALID_TRAIL_MESH_END")
                continue
            ends[p["wire"]].append(r)
    for _, w, part in sorted(observed):
        label = f" slot={slot} wire={w} part={part}"
        if len(parts[w]) != 1:
            note(issues, "RED", "AMBIGUOUS_TRAIL_PART" + label)
            continue
        views = by_wire[w]
        end = next((r for r in ends[w] if r["payload"].get("part", part) == part), None)
        if any(r["payload"].get("part", part) != part for r in ends[w]):
            note(issues, "RED", "TRAIL_END_WRONG_PART" + label)
        if end is None:
            note(issues, "RED", "MISSING_TRAIL_MESH_END" + label)
            continue
        if any(r["payload"].get("primary") is True for r in views):
            note(issues, "RED", "TRAIL_REMOTE_BINDING_CONFLICT" + label)
        before = [r["payload"] for r in views if observer and r["seq"] < end["seq"]
                  and observer["frame"] <= r["frame"] <= end["frame"] and r["payload"].get("primary") is False]
        if not before:
            note(issues, "YELLOW", "TRAIL_REMOTE_BINDING_UNPROVEN" + label)
        else:
            enabled = [v for v in before if v["drawing"] is True and integral(v.get("vertices"), 1)
                       and _body_id(v.get("renderer"))]
            if not any(integral(v.get("effectiveIndices"), 1) for v in enabled):
                if enabled and all(v.get("effectiveIndices", -1) == -1 for v in enabled):
                    note(issues, "YELLOW", "TRAIL_REMOTE_GEOMETRY_UNPROVEN" + label)
                else:
                    note(issues, "RED", "TRAIL_REMOTE_NOT_DRAWN" + label)
        # mesh_view enumerates a still-registered receiver object, even when
        # it is invisible. A later positive view must never be cancelled by
        # a second End or a later zero in the global tail window.
        if any(r["seq"] > end["seq"] for r in views):
            note(issues, "RED", "TRAIL_MESH_REVIVED" + label)
        if not any(r["seq"] > end["seq"] and r["frame"] > end["frame"] for r in clear):
            note(issues, "YELLOW", "TRAIL_POST_END_CLEAR_UNPROVEN" + label)


# Legacy occupation/trail code hashes identifiers before reaching the body gate.
# Guard its public entry without changing those shared regions or mutating evidence.
_grade_projectile_tail_core = grade_projectile_tail


def grade_projectile_tail(rows, gun, actor, *, regression=False):
    tag = f"gun_{gun}_{actor}"
    fields = {"shot_native": ("instance", "borrowGen", "gun"), "shot_view": ("instance", "borrowGen"),
              "shot_source_wire": ("instance", "wire", "borrowGen"), "shot_sent": ("wire",),
              "shot_capture": ("instance", "wire", "borrowGen", "template", "flags"),
              "shot_visual": ("wire", "visual", "template"), "shot_visual_retired": ("wire", "visual"),
              "client_sync_witness": ("entityId", "visualId", "version", "remoteSlot", "handId", "operationId"),
              "beam_enter": ("instance",), "beam_leave": ("instance",), "shot_census": ("sourceShot",),
              "owned_trail_sample": ("sourceShot", "wire", "part", "ownerSlot"),
              "mesh_view": ("key", "part", "ownerSlot"), "mesh_end": ("wire", "ownerSlot")}
    # Probe P3C emits case/slot inside the payload; the rest of the gate uses
    # caseId/actorSlot. Validate the redundant event and envelope before joining.
    if isinstance(rows, dict):
        rows = rows.copy()
        for role in ROLES:
            if not isinstance(rows.get(role), (list, tuple)): continue
            rows[role] = [dict(r, payload=dict(r["payload"], caseId=r["payload"].get("case"),
                                  actorSlot=r["payload"].get("slot")))
                          if isinstance(r, dict) and isinstance(r.get("payload"), dict)
                          and r.get("type") in ("beam_derived", "shadow_beam_derived", "beam_mesh_bind") else r for r in rows[role]]
    common = ("pickupObjectId", "effectivePickupObjectId", "actorSlot", "clientSlot", "index", "total", "epoch")
    reasons = {}  # first evidence per code, in observation order
    unsafe = False

    def flag(code, detail, *, hard=True):
        nonlocal unsafe
        unsafe |= hard
        reasons.setdefault(code, detail)

    if not isinstance(rows, dict) or actor not in ("host", "client") or not integral(gun):
        flag("BODY_TRACE_INVALID", "case")
        rows = {}  # no valid streams to inspect
    for role in ROLES:
        stream = rows.get(role, ())
        if not isinstance(stream, (list, tuple)):
            flag("BODY_TRACE_INVALID", role + " stream")
            continue
        if role == actor:
            # The endpoint fixes the case, gun and direction. Use only scalar
            # metadata from a unique case boundary for the remaining identity.
            beam_case = {"caseId": tag, "actor": actor, "pickupObjectId": gun}
            if actor == "host":
                beam_case["actorSlot"] = 0
            begin = "gun_begin" if regression else "case_begin"
            starts = [p for r in stream if isinstance(r, dict) and r.get("type") == begin
                      and isinstance(p := r.get("payload"), dict) and p.get("caseId") == tag]
            if len(starts) == 1:
                start = starts[0]
                beam_case.update((k, start[k]) for k in ("run", "roomKey")
                                 if type(start.get(k)) is str and start[k])
                if actor == "client" and integral(start.get("clientSlot"), 1) and start["clientSlot"] < 255:
                    beam_case["actorSlot"] = start["clientSlot"]
        last, active_case = 0, None
        for r in stream:
            if (not isinstance(r, dict) or not isinstance(r.get("payload"), dict)
                    or type(r.get("type")) is not str):
                flag("BODY_TRACE_INVALID", role + " event")
                continue
            p, kind = r["payload"], r["type"]
            if kind in ("case_begin", "gun_begin"):
                active_case = p.get("caseId")
            elif kind in ("case_end", "gun_end"):
                active_case = None
            if kind in ("beam_derived", "shadow_beam_derived", "beam_mesh_bind") and active_case == tag and p.get("caseId") != tag:
                flag("BEAM_PART_RECEIVER_UNPROVEN" if kind == "shadow_beam_derived" else "INVALID_BEAM_SCOPE", role + " " + kind)
            if kind == "mesh_source_wire" and active_case == tag and p.get("caseId") != tag:
                flag("INVALID_MESH_SOURCE_SCOPE", role + " mesh_source_wire")
            if kind == "shot77_candidate" and (active_case == tag or p.get("caseId") == tag):
                if (role == actor or active_case != tag or p.get("caseId") != tag
                        or not integral(r.get("frame")) or not integral(p.get("remoteSlot"))
                        or not integral(p.get("wire"), 1) or p["wire"] >= 2**32
                        or not integral(p.get("template")) or p["template"] >= 65535
                        or not _body_id(p.get("visual")) or not -(2**31) <= p["visual"] < 2**31):
                    flag("INVALID_DERIVED_CANDIDATE", role)
            if p.get("caseId") != tag and kind != "client_sync_capability":
                continue
            # Compare only genuine sequence numbers, including those of case
            # boundaries and untagged capability rows used by the legacy gate.
            detail = f"{role} {kind}"
            if integral(r.get("seq"), 1):
                detail += f" seq={r['seq']}"
                if r["seq"] <= last:
                    flag("BODY_TRACE_INVALID", f"{role} {kind} unordered seq={r['seq']}", hard=False)
                last = r["seq"]
            else:
                detail += " invalid seq"
                # Keep the RED; these three kinds are stripped from ordinary
                # evidence and explicitly veto alias credit in the core.
                flag("BODY_TRACE_INVALID", detail, hard=kind not in ("shot_view", "shot_census", "tail_begin"))
            if kind == "gun_form_birth" and (
                    role != actor or not all(beam_id(p.get(k)) and -(2**31) <= p[k] < 2**31
                                             for k in ("instance", "gunInstance"))
                    or not integral(p.get("borrowGen"), 1) or p["borrowGen"] >= 2**31
                    or not all(integral(p.get(k)) for k in ("sourceGun", "effectiveGun"))):
                flag("INVALID_GUN_FORM_BIRTH", detail)
            if kind == "mesh_source_wire" and (
                    role != actor or set(p) != {"caseId", "actorSlot", "sourceShot", "borrowGen", "meshWire", "part", "filter"}
                    or any(type(p.get(k)) is not int or not lo <= p[k] < hi for k, lo, hi in (
                        ("actorSlot", 0, 2**31), ("sourceShot", -2**31, 2**31), ("borrowGen", 1, 2**31),
                        ("meshWire", 1, 2**32), ("part", 0, 256), ("filter", -2**31, 2**31)))
                    or not p["filter"] or not p["sourceShot"]):
                flag("INVALID_MESH_SOURCE_WIRE", detail)
            if (kind == "shadow_beam_derived" and role == actor) or (kind == "beam_derived" and role != actor):
                flag("BEAM_PART_RECEIVER_UNPROVEN", detail)
            if kind == "shot_census" and "nativeFrame" in p and not integral(p["nativeFrame"]):
                flag("INVALID_CENSUS_NATIVE_FRAME", detail)
            if kind == "shot_view" and "isBeamController" in p and type(p["isBeamController"]) is not bool:
                flag("INVALID_BEAM_TYPE", detail)
            if p.get("isImpactRenderer") is not None and type(p["isImpactRenderer"]) is not bool:
                flag("INVALID_BEAM_PART", detail)
            if kind == "shadow_beam" or (kind == "client_sync_witness" and p.get("route") == "shadow_beam"):
                if (("kind" in p and not beam_view(p))
                        or ("isBeamController" in p and p["isBeamController"] is not True)):
                    flag("INVALID_BEAM_TYPE", detail)
            if kind == "mesh_view" and "renderer" in p and (p["renderer"] is not None and
                    type(p["renderer"]) is not int):
                flag("INVALID_MESH_RENDERER", detail)
            if kind in ("beam_derived", "shadow_beam_derived", "beam_mesh_bind"):
                edge = kind != "beam_mesh_bind"
                shadow_edge = kind == "shadow_beam_derived"
                ids = ("parentInstance", "childInstance") if edge else ("beamInstance", "renderer")
                gens = ("parentBorrowGen", "childBorrowGen") if edge else ("beamBorrowGen",)
                if ((role == actor) == shadow_edge or p.get("event") != kind
                        or not integral(p.get("frame")) or p["frame"] != r.get("frame")
                        or (shadow_edge and p["frame"] >= 2**31)
                        or (edge and (type(p.get("floor")) is not int or p["floor"] != r.get("floor")
                            or p.get("room") != r.get("room") or p.get("reason") not in ("subbeam_birth", "reflected_birth", "destroying")))
                        or not integral(p.get("actorSlot")) or not isinstance(r.get("room"), str)
                        or not integral(r.get("floor")) or not integral(r.get("frame"))
                        or any(not beam_id(p.get(k)) or not -(2**31) <= p[k] < 2**31 for k in ids)
                        or any(not integral(p.get(k), 1) or p[k] >= 2**31 for k in gens)
                        or (kind == "beam_derived" and (type(p.get("reason")) is not str or not p["reason"].strip()))
                        or (kind == "beam_mesh_bind" and (p.get("partRole") not in ("main", "extra", "child")
                            or not integral(p.get("meshWire"), 1) or p["meshWire"] >= 2**32
                            or not integral(p.get("part")) or p["part"] > 255))):
                    flag("BEAM_PART_RECEIVER_UNPROVEN" if shadow_edge else
                         "INVALID_DERIVED_BEAM" if edge else "INVALID_BEAM_PART", detail)
            if kind == "shot_derived" and (role != actor or any(
                    type(p.get(k)) is not int or not lo <= p[k] <= 2147483647
                    for k, lo in (("actorSlot", 0), ("gun", 0), ("parentInstance", -2147483648),
                                  ("childInstance", -2147483648), ("parentBorrowGen", 1), ("childBorrowGen", 1)))
                    or not p["parentInstance"] or not p["childInstance"]):
                flag("INVALID_DERIVED_EDGE", detail)
            # A real unbound trail uses a diagnostic sentinel rather than a
            # wire identity. The ownership join still requires verified, bound IDs.
            if kind in ("owned_trail_sample", "owned_trail_terminal"):
                issue = _trail_payload_issue(kind, p)
                if issue:
                    flag(issue, detail)
            if (kind == "tail_end" and "tailExtendedForSourceTrail" in p
                    and type(p["tailExtendedForSourceTrail"]) is not bool):
                flag("INVALID_TAIL_EXTENSION", detail)
            if kind == "owned_trail_sample" and p.get("bindingState") == "retained" and role != actor:
                flag("RETAINED_TRAIL_UNPROVEN", detail)
            if kind == "owned_trail_sample":
                wire, part, verified = p.get("wire"), p.get("part"), p.get("ownerVerified")
                unbound = type(wire) is int and wire == 0 and type(part) is int and part == -1 and verified is False
                if not unbound and not (integral(wire, 1) and integral(part) and type(verified) is bool):
                    flag("BODY_TRACE_INVALID", detail)
                if verified is True and "trail" in p and (
                        not _body_id(p["trail"]) or type(r.get("tMonoMs")) not in (int, float)
                        or not 0 <= r["tMonoMs"] < float("inf")):
                    flag("BODY_TRACE_INVALID", detail)
            # Missing optional legacy fields remain missing evidence. Explicit
            # renderer=null is the probe's affirmative empty enumeration.
            if (not integral(r.get("frame"))
                    or any(k in p and type(p[k]) is not int for k in fields.get(kind, ()) + common)
                    or any(k in p and type(p[k]) is not str for k in ("actor", "run", "roomKey", "phase"))
                    or ("floor" in r and type(r["floor"]) is not int)
                    or ("room" in r and r["room"] is not None and type(r["room"]) is not str)
                    or any(k in p and not _body_id(p[k]) for k in fields.get(kind, ())
                           if k in ("instance", "visual"))  # legacy WRONG_REMOTE_WITNESS owns hit ID domains
                    or any(k in p and not integral(p[k], 1) for k in fields.get(kind, ())
                           if k in ("wire", "borrowGen") and not (kind == "owned_trail_sample" and k == "wire"))
                    or (kind == "client_sync_witness" and type(p.get("route")) is not str)
                    or (kind == "shot_view" and p.get("renderer") is not None and not _body_id(p["renderer"]))
                    or (kind in ("shot_native", "shot_view", "shot_visual") and
                        any(k in p and type(p[k]) is not bool for k in ("drawing", "shell")
                            + (("sprite",) if kind == "shot_native" else ())))):
                flag("BODY_TRACE_INVALID", detail)
            # Count identity is independent of the body contract, including on
            # another row or role. Neither validator hashes the observed IDs.
            bad_id = invalid_count_identity(r)
            if bad_id:
                flag("INVALID_COUNT_IDENTITY", detail)
            if role == actor and kind in ("beam_enter", "beam_leave") and (
                    bad_id or not beam_matches_case(p, beam_case)):
                flag("BEAM_EVENT_MISMATCH", role)
    if unsafe:
        return dict(caseId=tag, actor=actor, status="RED", witness={},
                    issues=[{"status": "RED", "detail": code + " " + detail}
                            for code, detail in reasons.items()])
    # Count and draw all used Time.frameCount. Older probes omit nativeFrame;
    # only those rows use the envelope. Never search surrounding frames.
    rows = {role: [dict(r, frame=r["payload"]["nativeFrame"])
                   if r["type"] == "shot_census" and "nativeFrame" in r["payload"] else r
                   for r in rows.get(role, ())] for role in ROLES}
    result = _grade_projectile_tail_core(rows, gun, actor, regression=regression)
    # The core evaluated terminal provenance with the same accepted birth graph.
    if reasons:
        # Numeric disorder alone must not hide an independent adverse body or tail observation.
        note(result["issues"], "RED", "BODY_TRACE_INVALID " + reasons["BODY_TRACE_INVALID"])
        result["status"] = "RED"
    return result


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
