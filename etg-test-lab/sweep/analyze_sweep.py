"""ETG gun sweep coordinator and offline analyzer (Python 3 stdlib)."""
import argparse
import collections
import hashlib
import json
import math
import os
import re
import statistics
import subprocess
import sys
import tempfile
import time
import uuid
from pathlib import Path

LAB = Path(__file__).resolve().parent.parent
RUNS = LAB / "runs"
ROLES = ("host", "client")
sys.path.insert(0, str(LAB / "sweep"))
from sweep_gates import beam_witness, read_role, strict_json, validate_duo, grade_projectile_tail


def integer(x):
    return type(x) is int and 0 <= x <= 2147483647


parse = strict_json


def plain(p):
    p = Path(p)
    for q in (p, *p.parents):
        if q.is_symlink() or (q.exists() and getattr(q.lstat(), "st_file_attributes", 0) & 0x400):
            raise ValueError("linked or reparse path: " + str(q))
    return p


def read(p):
    return parse(plain(p).read_text(encoding="utf-8-sig"))


def write(p, value):
    plain(p)
    text = value if isinstance(value, str) else json.dumps(
        value, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
    temp = None
    try:
        with tempfile.NamedTemporaryFile(dir=p.parent, mode="w", encoding="utf-8",
                                         prefix=".sweep-", delete=False) as f:
            temp = Path(f.name)
            f.write(text)
            f.flush()
            os.fsync(f.fileno())
        os.replace(temp, p)
        temp = None
    finally:
        if temp is not None:
            temp.unlink(missing_ok=True)


def digest(p):
    h = hashlib.sha256()
    with plain(p).open("rb") as f:
        for b in iter(lambda: f.read(1048576), b""):
            h.update(b)
    return h.hexdigest()


def residual():
    out = subprocess.check_output(
        ["pwsh", "-NoProfile", "-NonInteractive", "-Command",
         "[Diagnostics.Process]::GetProcessesByName('EtG').Length"],
        timeout=15, text=True)
    return int(out.strip())


def locate(root, a):
    name = a["dir"]
    if not re.fullmatch(r"shard_[0-9a-f]{32}", name):
        raise ValueError("invalid shard directory")
    target, stage = plain(root / name), plain(RUNS / name)
    if target.exists() and stage.exists():
        raise ValueError("ambiguous shard directory")
    return target if target.exists() else stage


def checkpoint(d, ids):
    c = read(d / "checkpoint.json")
    done = c["completedIds"]
    if not isinstance(done, list) or not all(map(integer, done)) or done != ids[:len(done)]:
        raise ValueError("invalid completedIds prefix")
    current = None
    if c["lastStage"] == "in_progress":
        i = len(done)
        if i >= len(ids) or c.get("currentIndex") != i or c.get("currentId") != ids[i]:
            raise ValueError("invalid in-progress checkpoint")
        current = ids[i]
    elif c["lastStage"] not in ("completed", "done"):
        raise ValueError("unknown checkpoint stage")
    if c["lastStage"] == "done" and done != ids:
        raise ValueError("premature done")
    return done, current


def valid_run(r, cfg):
    return (r.get("scenario") == "gun_sweep" and r.get("mode") == cfg.get("mode", "headless")
            and r.get("seed") == cfg["seed"]
            and str(r.get("modSha256", "")).lower() == cfg["sha256"])


def settle(root, state, a):
    d = locate(root, a)
    notes, done, current, r = [], [], None, {}
    try:
        done, current = checkpoint(d, a["ids"])
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as ex:
        notes.append("checkpoint: " + str(ex))
    try:
        r = read(d / "run.json")
        if not isinstance(r, dict) or not valid_run(r, state["config"]):
            notes.append("run identity mismatch")
            done, current, r = [], None, {}
    except (OSError, ValueError) as ex:
        notes.append("run.json: " + str(ex))
    bad_exit = any(type(r.get("roles", {}).get(role, {}).get("exitCode")) is int
                   and r["roles"][role]["exitCode"] != 0 for role in ROLES)
    timed = a.get("timedOut") or "timeout" in str(r.get("runnerError")).lower()
    crash = current if (timed or bad_exit) and current is not None else None
    good = (a.get("exitCode") == 0 and valid_run(r, state["config"])
            and not r.get("runnerError") and r.get("residualEtgCount") == 0
            and done == a["ids"] and not bad_exit)
    if not good:
        notes.append("CRASH_OR_TIMEOUT" if crash is not None else "INFRA")
    if d.exists() and d.parent == RUNS:
        d.rename(root / d.name)
    a.update(completedIds=done, crashId=crash, notes=notes, settled=True, clean=bool(good))
    write(root / "sweep_state.json", state)


def drive(root, args):
    import msvcrt
    ids = [int(x) for x in args.ids.split(",")]
    if not ids or not all(map(integer, ids)) or len(set(ids)) != len(ids):
        raise ValueError("invalid sweep IDs")
    if not 1 <= args.size <= 500 or not 1 <= args.timeout <= 3600:
        raise ValueError("invalid shard size or timeout")
    candidate = plain(Path(args.candidate).absolute())
    if LAB.parent not in candidate.parents:
        raise ValueError("candidate outside mod repository")
    cfg = dict(ids=ids, seed=args.seed, sha256=digest(candidate),
               size=args.size, timeout=args.timeout, directions=args.directions, gateVersion=2,
               mode=args.mode, gunslinger=args.gunslinger, trace=args.shot_trace)
    root.mkdir(parents=True, exist_ok=True)
    sp = root / "sweep_state.json"
    # .sweep.lock may survive an interrupted initial acquisition; it is never evidence.
    if not sp.exists() and any(p.name != ".sweep.lock" for p in root.iterdir()):
        raise ValueError("nonempty directory without matching sweep state")
    with plain(root / ".sweep.lock").open("a+b") as lock:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        state = read(sp) if sp.exists() else {"version": 1, "config": cfg, "attempts": []}
        if state.get("version") != 1 or state.get("config") != cfg:
            raise ValueError("resume refused: DLL, seed, IDs or limits changed")
        write(sp, state)
        history = state["attempts"]
        while True:
            if residual() != 0:
                raise RuntimeError("RESIDUAL_ETG nonzero; stopped without killing")
            if history and not history[-1].get("settled"):
                a = history[-1]
                if time.time() < a["started"] + args.timeout + 210:
                    raise RuntimeError("previous launcher may still be active; retry later")
                a.update(interrupted=True, residual=0)
                settle(root, state, a)
            if history and not history[-1].get("clean"):
                state["blocked"] = "Stopped after incomplete or contaminated shard. Preserve evidence; retry in a fresh directory."
                write(sp, state)
                break
            finished = {x for a in history for x in a.get("completedIds", [])}
            finished.update(a["crashId"] for a in history if a.get("crashId") is not None)
            todo = [x for x in ids if x not in finished]
            if not todo:
                break
            failures = sum(a["ids"][0] == todo[0] and not a.get("completedIds")
                           and a.get("crashId") is None for a in history)
            if failures >= 2:
                state["blocked"] = "INFRA: two attempts without confirmed progress"
                write(sp, state)
                break
            if digest(candidate) != cfg["sha256"]:
                raise RuntimeError("candidate changed during sweep")

            a = dict(dir="shard_" + uuid.uuid4().hex, ids=todo[:args.size],
                     started=time.time(), settled=False, timedOut=False)
            history.append(a)
            write(sp, state)
            stage = RUNS / a["dir"]
            plain(stage).mkdir()
            env = os.environ.copy()
            env["ETG_LAB_SWEEP_IDS"] = ",".join(map(str, a["ids"]))
            env["ETG_LAB_SWEEP_DIRECTIONS"] = args.directions
            cmd = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(LAB / "run_e2e_duo.ps1"),
                   "-Scenario", "gun_sweep", "-Mode", args.mode, "-SkipCompare",
                   "-CandidateDll", str(candidate), "-Seed", str(args.seed),
                   "-OutDir", str(stage), "-TimeoutSec", str(args.timeout)]
            if args.gunslinger:
                cmd.append("-Gunslinger")
            if args.shot_trace:
                cmd.append("-ShotTrace")
            start = time.monotonic()
            with (root / (a["dir"] + ".launcher.log")).open("xb") as log:
                proc = subprocess.Popen(cmd, env=env, stdout=log, stderr=log)
                try:
                    a["exitCode"] = proc.wait(timeout=args.timeout + 180)
                except subprocess.TimeoutExpired:
                    a["timedOut"] = True
                    # 只终止本轮启动器；现有 Kill-on-close Job 回收该轮游戏。
                    proc.kill()
                    a["exitCode"] = proc.wait(timeout=15)
                except BaseException:
                    if proc.poll() is None:
                        proc.kill()
                        proc.wait(timeout=15)
                    raise
                finally:
                    a["elapsedSec"] = round(time.monotonic() - start, 3)
                    write(sp, state)
            for _ in range(6):
                a["residual"] = residual()
                if a["residual"] == 0:
                    break
                time.sleep(1)
            write(sp, state)
            if a["residual"] != 0:
                raise RuntimeError("RESIDUAL_ETG nonzero after shard")
            settle(root, state, a)


def audio_step(pending, p, case, seq):
    op, play = p.get("op"), p.get("playingId")
    if op not in ("post", "stop_id", "stop_name", "stop_all_go", "stop_all"):
        return
    if op == "stop_all":
        if "emitterId" in p:
            return "BAD_AUDIO_SCOPE"
        pending.clear()
        return
    emitter = p.get("emitterId")
    if "emitterId" in p and (type(emitter) is not int or not -2**31 <= emitter < 2**31):
        return "BAD_AUDIO_EMITTER"
    if op == "stop_all_go":
        if emitter is None:
            return "BAD_AUDIO_EMITTER"
        if emitter:
            for k, row in list(pending.items()):
                if row[3] == emitter:
                    del pending[k]
        return
    if type(play) is not int or not 0 <= play <= 0xffffffff or (play == 0 and op != "stop_name"):
        return "BAD_AUDIO_ID"
    if op == "stop_id":
        pending.pop(play, None)
        return
    name = p.get("eventName")
    if not isinstance(name, str) or not name:
        return "BAD_AUDIO_NAME"
    if op == "post":
        if play in pending:
            return "DUPLICATE_AUDIO_ID"
        pending[play] = (case, seq, name, emitter)
        return
    stop = name.casefold()
    if play == 0 or not stop.startswith("stop_"):
        return
    cue = "play_" + stop[5:]
    hits = [k for k, row in pending.items() if row[2].casefold() == cue]
    if emitter is None:
        hits = hits if len(hits) == 1 and pending[hits[0]][3] is None else []
    else:
        hits = [k for k in hits if emitter != 0 and pending[k][3] == emitter]
    for k in hits:
        del pending[k]


# The gate has already resolved source/beam aliases, hidden bodies and lease-only
# evidence. Never re-count raw witnesses here, or infer quantity from leg color.
_COUNT_ISSUES = frozenset(("OWNER_QUIET_UNPROVEN", "SHOT_COUNT_UNPROVEN", "SHOT_COUNT_MISMATCH", "BEAM_COUNT_MISMATCH",
                           "BEAM_EVENT_MISMATCH", "BEAM_LIFETIME_UNPROVEN", "OWNER_BIRTH_COUNT_RESET",
                           "OWNER_BIRTHS_UNVERIFIED", "REMOTE_PEAK_EXCEEDS_BIRTHS",
                           "REMOTE_DRAWABLE_PEAK_EXCEEDS_VISIBLE", "DUPLICATE_REMOTE_WITNESS",
                           "INVALID_COUNT_IDENTITY", "INVALID_BEAM_SCOPE", "INVALID_DERIVED_BEAM", "INVALID_BEAM_PART",
                           "BEAM_PART_RECEIVER_UNPROVEN", "CONFLICTING_BEAM_PART", "CONFLICTING_BEAM_PART_DRAW"))


def hidden_wires(leg):
    """Only a complete body proof from this leg can exempt an exact camera path."""
    body = leg["witness"].get("wireBody")
    if not isinstance(body, dict) or body.get("status") != "GREEN":
        return frozenset()
    wires = body.get("hiddenWires")
    if (not isinstance(wires, list) or any(type(w) is not int or w <= 0 for w in wires)
            or len(set(wires)) != len(wires) or not integer(body.get("expectedVisible"))):
        return frozenset()
    c = leg["witness"].get("conservation", {})
    if (not isinstance(c, dict) or not integer(c.get("ownerBirths"))
            or c["ownerBirths"] != body["expectedVisible"] + len(wires)
            or not integer(c.get("expectedVisible")) or c["expectedVisible"] != body["expectedVisible"]):
        return frozenset()
    return frozenset(wires)


def needs_body_proof(streams, tag, actor):
    # Schema applicability only; the analyzer must not decide which wire is hidden.
    peer = "client" if actor == "host" else "host"
    return any(row["payload"].get("caseId") == tag and row["type"] == kind
               and (row["payload"].get("template") == -1 or (role == peer and row["payload"].get("shell") is True))
               for role, kind in ((actor, "shot_capture"), (peer, "shot_visual")) for row in streams[role])


def quantity_result(leg, streams, actor):
    """Project the gate's final issues; incomplete conservation is never a pass."""
    flags = {v["status"] for v in leg["issues"] if v["detail"].split()[0] in _COUNT_ISSUES}
    if flags:
        return ("RED" if "RED" in flags else "YELLOW"), "REMOTE_QUANTITY"
    c = leg["witness"].get("conservation")
    missing = ("YELLOW", "SHOT_COUNT_UNPROVEN")
    if (not isinstance(c, dict) or c.get("mode") not in ("per_entity", "muzzle_lease")
            or not all(integer(c.get(k)) for k in ("ownerBirths", "stopBirths", "remoteEntities",
                                                    "remoteVisuals", "beamBirths", "beamCount", "remoteBeams"))
            or not (c["ownerBirths"] or c["beamBirths"])):
        return missing
    alias = ("ownerBeamAliases", "remoteBeamAliases")
    # Raw routes only establish whether the gate relied on deduplication, never
    # the quantity verdict. A legacy single beam needs no alias subtraction.
    peer = "client" if actor == "host" else "host"
    tag = leg["caseId"]
    raw_beams = {(p["route"], p["entityId"]) for row in streams[peer] if row["type"] == "client_sync_witness"
                 for p in (row["payload"],) if p.get("caseId") == tag and beam_witness(p)
                 and type(p.get("entityId")) is int}
    if (any(k in c for k in alias) or (c["ownerBirths"] and c["beamBirths"]) or len(raw_beams) > c["remoteBeams"]):
        if not all(integer(c.get(k)) for k in alias):
            return missing
    body = leg["witness"].get("wireBody")
    if needs_body_proof(streams, tag, actor) and (not isinstance(body, dict) or body.get("status") not in ("GREEN", "YELLOW", "RED")
                          or (body["status"] == "GREEN" and (not isinstance(body.get("hiddenWires"), list)
                                                             or not integer(body.get("expectedVisible"))))):
        return missing
    if c.get("mode") == "per_entity":
        expected = c["ownerBirths"]
        if "ownerBeamAliases" in c:
            expected -= c["ownerBeamAliases"]
        if "expectedVisible" in c or (isinstance(body, dict) and body.get("hiddenWires")):
            if not hidden_wires(leg):
                return missing
            expected = c["expectedVisible"]
        if c["remoteBeams"] != c["beamBirths"] or c["remoteEntities"] != expected + c["remoteBeams"]:
            return missing  # contradictory proof with no gate decision, never invent RED
    elif not (leg["witness"].get("sourceShot") and leg["witness"].get("muzzle")):
        return missing
    return "GREEN", None


def witness_count(streams, tag, actor):
    # Compatibility for direct callers; analyze() passes its already graded leg.
    match = re.fullmatch(r"gun_([0-9]+)_(host|client)", tag)
    if not match or match[2] != actor:
        return "YELLOW"
    return quantity_result(grade_projectile_tail(streams, int(match[1]), actor), streams, actor)[0]


def shot_path(streams, tag, actor, leg=None):
    peer = "client" if actor == "host" else "host"
    def events(role, kind):
        return [row["payload"] for row in streams[role] if row["type"] == kind and row["payload"].get("caseId") == tag]
    if leg is None:
        match = re.fullmatch(r"gun_([0-9]+)_(host|client)", tag)
        leg = grade_projectile_tail(streams, int(match[1]), actor) if match and match[2] == actor else {}
    native = {(p["instance"], p.get("borrowGen")) for p in events(actor, "shot_native")}
    derived = set(map(tuple, leg.get("witness", {}).get("verifiedDerivedBirths", ())))
    sent = {row["wire"] for row in events(actor, "shot_sent")}
    visuals = collections.defaultdict(list)
    for row in events(peer, "shot_visual"):
        visuals[row["wire"]].append(row)
    captures = {shot["wire"]: shot for shot in events(actor, "shot_capture")}
    # A missing trace must not remove its own identity from the checklist.
    # Source wires are owner-local bindings; only peer shot77 uses the same key.
    expected = {p["wire"] for p in events(actor, "shot_source_wire")
                if type(p.get("wire")) is int and p["wire"] > 0}
    slot = next((p.get("actorSlot") for p in events(actor, "case_begin")), None)
    gun = next((p.get("effectivePickupObjectId") for p in events(actor, "case_end")), None)
    expected.update(p["entityId"] for p in events(peer, "client_sync_witness")
                    if p.get("route") == "shot77" and p.get("version") == 2
                    and slot is not None and p.get("remoteSlot") == slot
                    and gun is not None and p.get("pickupObjectId") == gun
                    and type(p.get("entityId")) is int and p["entityId"] > 0)
    paths = []
    for wire in sorted(expected | captures.keys() | sent | visuals.keys()):
        shot = captures.get(wire, {})
        rows = visuals[wire]
        key = shot.get("instance"), shot.get("borrowGen")
        paths.append(dict(wire=wire, native=key in native or key in derived, template=shot.get("template"), sent=wire in sent,
                          observations=len(rows), layers=sorted({row["layer"] for row in rows}),
                          drawn=any(row["drawing"] and row["alpha"] > 0 and row["seenByCamera"] for row in rows)))
    return paths


def loop_closed(rows,tag):
    active=False
    pending={}
    closed=False
    for e in rows:
        p=e["payload"]
        if e["type"]=="case_begin": active=p.get("caseId")==tag
        elif e["type"]=="case_end" and active: break
        elif active and e["type"] in ("audio_event","audio_stop"):
            if p.get("op") not in ("post","stop_id","stop_name"): continue
            if p.get("op")=="post" and (not p.get("emitterId") or "loop" not in str(p.get("eventName")).lower()):
                continue
            before=len(pending)
            if audio_step(pending,p,tag,e["seq"]): return False
            closed |= len(pending)<before
    return closed and not pending


def analyze(root, state):
    cfg, ids = state["config"], state["config"]["ids"]
    if not ids or not all(map(integer, ids)) or len(set(ids)) != len(ids):
        raise ValueError("bad state IDs")
    cat = LAB / "catalog" / "catalog.json"
    guns = {g["pickupObjectId"]: g for g in read(cat).get("guns", [])
            if integer(g.get("pickupObjectId"))} if cat.is_file() else {}
    records = {}
    for i in ids:
        g = guns.get(i, {})
        records[i] = dict(id=i, caseId="gun_" + str(i),
                          name=g.get("displayName") or g.get("name"), gunClass=g.get("gunClass"),
                          shootStyle=g.get("shootStyle"), isAudioLoop=g.get("isAudioLoop"),
                          clientSynced=None, clientSyncEvidence=None,
                          attempts=[], issues=[])
    global_issues, filtered, signatures, windows = [], collections.Counter(), collections.Counter(), collections.Counter()

    def issue(i, color, code, shard, role="", seq=None, detail=""):
        norm = re.sub(r"0x[0-9a-f]+|\b\d+\b", "#", str(detail), flags=re.I)
        sig = "|".join((code, role, norm[:140]))
        signatures[sig] += 1
        row = dict(color=color, code=code, shard=shard, role=role, seq=seq,
                   detail=str(detail)[:500], signature=sig)
        (global_issues if i is None else records[i]["issues"]).append(row)

    for a in state["attempts"]:
        d, shard, batch = locate(root, a), a["dir"], a["ids"]
        if not batch or len(batch) != len(set(batch)) or any(not integer(i) or i not in records for i in batch):
            raise ValueError("bad shard ID list")
        for i in batch:
            records[i]["attempts"].append(shard)
        done, crash = a.get("completedIds", []), a.get("crashId")
        if done != batch[:len(done)]:
            raise ValueError("invalid checkpoint prefix in state")
        if crash is not None:
            if not integer(crash) or len(done) >= len(batch) or batch[len(done)] != crash:
                raise ValueError("invalid crash attribution")
            try:
                actual, current = checkpoint(d, batch)
                if actual != done or current != crash:
                    raise ValueError("checkpoint disagrees with attribution")
                issue(crash, "RED", "CRASH_OR_TIMEOUT", shard)
            except (OSError, ValueError, KeyError, TypeError, AttributeError) as ex:
                issue(crash, "YELLOW", "UNVERIFIED_CRASH", shard, detail=ex)
        if not a.get("settled") or a.get("residual") != 0:
            issue(None, "YELLOW", "UNSETTLED_OR_RESIDUAL", shard)
        if "INFRA" in a.get("notes", []):
            issue(None, "YELLOW", "INFRA", shard, detail=a["notes"])

        try:
            r = read(d / "run.json")
            if not isinstance(r, dict) or not valid_run(r, cfg):
                raise ValueError("Unexpected scenario, build or seed")
        except (OSError, ValueError, TypeError) as ex:
            r = {}
            issue(None, "YELLOW", "RUN_METADATA", shard, detail=ex)
        actors = ROLES if cfg.get("directions") == "both" else (cfg.get("directions", "host"),)
        if any(actor not in ROLES for actor in actors):
            raise ValueError("unknown direction")
        try:
            current_checkpoint = read(d / "checkpoint.json")
            if (checkpoint(d, batch)[0] != done or current_checkpoint.get("directions") != cfg.get("directions")
                    or current_checkpoint.get("leg") not in actors
                    or (done == batch and current_checkpoint.get("leg") != actors[-1])):
                raise ValueError("Direction/checkpoint mismatch")
        except (OSError, TypeError, ValueError, KeyError, AttributeError) as ex:
            issue(None, "YELLOW", "UNVERIFIED_CHECKPOINT", shard, detail=ex)

        streams = {}
        expected = [f"gun_{i}_{actor}" for i in batch for actor in actors]
        for role in ROLES:
            rows, errors = read_role(d, role)
            streams[role] = rows
            for err in errors:
                issue(None, "RED", "DUO_VETO", shard, role, detail=err)
            pending, current, pos = {}, None, 0
            audio = True
            if sum(x["type"] == "probe_awake" for x in rows) != 1:
                issue(None, "YELLOW", "PROBE_AWAKE", shard, role)
            for e in rows:
                kind, p, seq = e["type"], e["payload"], e["seq"]
                if kind in ("case_begin", "case_end"):
                    if (pos >= len(expected) or p.get("caseId") != expected[pos]
                            or p.get("pickupObjectId") != batch[pos // len(actors)]
                            or p.get("index") != pos // len(actors) or p.get("total") != len(batch)
                            or (kind == "case_begin") != (current is None)):
                        issue(None, "YELLOW" if "directions" not in cfg else "RED", "DIRECTION_ORDER",
                              shard, role, seq, p.get("caseId"))
                        continue
                    if kind == "case_begin":
                        current = p["pickupObjectId"]
                    else:
                        current = None
                        pos += 1
                if kind == "audio_event" and audio:
                    problem = audio_step(pending, p, current, seq)
                    if problem:
                        issue(None, "YELLOW", problem, shard, role, seq)
                        audio = False
                if kind == "driver_milestone" and p.get("stage") == "scenario_done":
                    audio = False
            if pos != len(expected) or current is not None:
                issue(None, "YELLOW", "INCOMPLETE_DIRECTION_ROSTER", shard, role)
            for play, (origin, start, name, emitter) in pending.items():
                if origin is not None:
                    issue(origin, "RED", "U6_UNCLOSED_LOOP", shard, role, start,
                          f"eventName={name} playingId={play} emitterId={emitter}")

        for veto in validate_duo(r, streams, a.get("exitCode"), "gun_sweep"):
            issue(None, veto["status"], "DUO_GATE", shard, detail=veto["detail"])
        if type(a.get("residual")) is int and a["residual"] > 0:
            issue(None, "RED", "RESIDUAL_ETG", shard)
        for i in batch:  # In-progress legs can contain a confirmed leak. Don't discard the evidence.
            item = records[i]
            if i in done:
                windows[i] += 1
                if windows[i] > 1:
                    issue(i, "YELLOW", "DUPLICATE_COMPLETION", shard)
            for actor in actors:
                leg = grade_projectile_tail(streams, i, actor)
                if cfg.get("trace"):
                    # Exempt only the visibility expectation, never an incomplete
                    # capture/send/receive path or any independent gate issue.
                    hidden = hidden_wires(leg)
                    try:
                        paths = shot_path(streams, leg["caseId"], actor, leg)
                    except (KeyError, TypeError, ValueError) as ex:
                        paths = []
                        issue(i, "YELLOW", "SHOT_TRACE_INCOMPLETE", shard, actor, detail=ex)
                    leg["shot77Path"] = paths
                    if not paths and leg["witness"].get("hit", {}).get("route") == "shot77":
                        issue(i, "YELLOW", "SHOT_TRACE_MISSING", shard, actor)
                    for path in paths:
                        if not path["native"] or not path["sent"] or not path["observations"]:
                            issue(i, "YELLOW", "SHOT_TRACE_INCOMPLETE", shard, actor, detail=str(path["wire"]))
                        elif (cfg["mode"] == "desktop" and not path["drawn"]
                              and not (path["template"] == -1 and type(path["wire"]) is int and path["wire"] in hidden)):
                            issue(i, "RED" if path["observations"] > 1 else "YELLOW", "SHOT_NOT_SEEN_BY_CAMERA",
                                  shard, actor, detail=str(path["wire"]))
                item.setdefault("legs", []).append(dict(leg, shard=shard))
                for problem in leg["issues"]:
                    code = problem["detail"].split()[0]
                    issue(i, problem["status"], code, shard, actor, detail=problem["detail"])
                amount, reason = quantity_result(leg, streams, actor)
                if reason:
                    issue(i, amount, reason, shard, actor)
                if item["isAudioLoop"] is True:
                    for listener in ROLES:
                        if not loop_closed(streams[listener],leg["caseId"]):
                            issue(i,"YELLOW","AUDIO_LOOP_PAIR_UNPROVEN",shard,listener)
                if i in (196,333,384,608):
                    from analyze_gun_goop import grade
                    level,detail=grade(streams,i,actor)
                    if level!="GREEN":
                        issue(i,"RED" if level=="RED" else "YELLOW","GOOP_UNPROVEN",shard,actor,detail=detail)
                hit = leg["witness"].get("hit")
                if actor == "host":
                    item["clientSynced"] = hit is not None
                    item["clientSyncEvidence"] = dict(hit, shard=shard) if hit else None
                else:
                    item["hostSynced"] = hit is not None
                    item["hostSyncEvidence"] = dict(hit, shard=shard) if hit else None
                for ev in streams[actor]:
                    if ev["type"] == "case_end" and ev["payload"].get("caseId") == leg["caseId"]:
                        ms = ev["payload"].get("elapsedMs")
                        if integer(ms):
                            item["elapsedMs"] = item.get("elapsedMs", 0) + ms

    for i, row in records.items():
        for entry in global_issues:
            if entry["shard"] in row["attempts"]:
                row["issues"].append(entry)
        if not windows[i] and not any(x["color"] == "RED" for x in row["issues"]):
            issue(i, "YELLOW", "NO_CONFIRMED_COMPLETION", "")
        if cfg.get("directions")!="both":
            issue(i,"YELLOW","BOTH_DIRECTIONS_REQUIRED","")
        colors = {x["color"] for x in row["issues"]}
        row["color"] = "RED" if "RED" in colors else "YELLOW" if colors else "GREEN"
    totals = collections.Counter(x["color"] for x in records.values())
    timings = [x["elapsedMs"] for x in records.values() if "elapsedMs" in x]
    timing = dict(shardSeconds=round(sum(a.get("elapsedSec", 0) for a in state["attempts"]), 3),
                  measuredCases=len(timings), medianCaseMs=statistics.median(timings) if timings else None,
                  maxCaseMs=max(timings, default=None))
    red = totals["RED"] or any(x["color"] == "RED" for x in global_issues)
    yellow = totals["YELLOW"] or global_issues or state.get("blocked")
    code = 1 if red else 2 if yellow else 0
    summary = dict(verdict=("GREEN", "RED", "YELLOW")[code], total=len(ids),
                   **{k: totals[k] for k in ("GREEN", "RED", "YELLOW")},
                   shardIssues=len(global_issues), timing=timing)
    report = dict(summary=summary, config=cfg, cases=list(records.values()),
                  signatures=signatures.most_common(), filteredNoise=dict(filtered),
                  shardIssues=global_issues, attempts=state["attempts"], blocked=state.get("blocked"))
    write(root / "sweep_report.json", report)

    def esc(x):
        return str(x or "").replace("|", r"\|").replace("\n", " ").replace("\r", " ")
    md = ["# 枪械巡检", "", f"SHA256: {cfg['sha256']} · Seed: {cfg['seed']}", "",
          f"总数 {len(ids)}：GREEN {totals['GREEN']} / RED {totals['RED']} / YELLOW {totals['YELLOW']}。",
          f"分片总耗时 {timing['shardSeconds']} 秒；用例耗时中位数 {timing['medianCaseMs']} ms。", "",
          "| ID | 名称 | 状态 | 各方向尾窗 | 分片数 | 耗时 ms | 问题 |", "|---:|---|---|---|---:|---:|---|"]
    for row in records.values():
        problems = ", ".join(sorted({x["code"] for x in row["issues"]}))
        sync = ", ".join(f"{leg['actor']}→peer: {leg['status']}" for leg in row.get("legs", [])) or "无证据"
        md.append(f"| {row['id']} | {esc(row['name'])} | {row['color']} | {esc(sync)} | "
                  f"{len(row['attempts'])} | {row.get('elapsedMs', '-')} | {problems} |")
    md += ["", "## 聚合签名", ""]
    md.extend(f"- {n} × {esc(sig)}" for sig, n in signatures.most_common())
    md += ["", "## 分片级问题", ""]
    md.extend(f"- {x['shard']} {x['role']} {x['code']}: {esc(x['detail'])}" for x in global_issues)
    write(root / "sweep_report.md", "\n".join(md) + "\n")
    return code, summary


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--sweep-dir", required=True, type=Path)
    p.add_argument("--drive", action="store_true")
    p.add_argument("--mode", choices=("headless", "desktop"), default="headless")
    p.add_argument("--gunslinger", action="store_true")
    p.add_argument("--shot-trace", action="store_true")
    p.add_argument("--candidate")
    p.add_argument("--ids")
    p.add_argument("--seed", type=int, default=892748981)
    p.add_argument("--size", type=int, default=10)
    p.add_argument("--timeout", type=int, default=360)
    p.add_argument("--directions", type=str.lower, choices=("host", "client", "both"), default="both")
    args = p.parse_args()
    root = plain(Path(os.path.abspath(args.sweep_dir)))
    if root.parent != RUNS or not re.fullmatch(r"[A-Za-z0-9_-]+_gun_sweep", root.name):
        raise ValueError("invalid sweep directory")
    if args.drive:
        if not args.ids or not args.candidate:
            raise ValueError("--drive requires --ids and --candidate")
        drive(root, args)
    return analyze(root, read(root / "sweep_state.json"))


if __name__ == "__main__":
    try:
        exit_code, result = main()
    except Exception as exc:
        exit_code, result = 2, {"verdict": "YELLOW", "infrastructureError": str(exc)}
    print(json.dumps(result, ensure_ascii=True))
    sys.exit(exit_code)
