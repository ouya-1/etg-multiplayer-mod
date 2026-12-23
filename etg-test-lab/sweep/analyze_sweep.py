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
from functools import partial
from sweep_gates import (beam_witness, read_role as _read_role, strict_json, validate_duo,
                         grade_projectile_tail, BOOT_MESSAGES, XINPUT)

read_role = partial(_read_role, structured=True)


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
    if play == 0 or not stop.startswith("stop_") or stop == _GENERIC_STOP:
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


_GENERIC_STOP = "stop_wpn_gun_loop_01"
_PAIR_MISSING = "AUDIO_LOOP_PAIR_UNPROVEN"


def _channel(p, tag, role):
    # A component witness belongs to this *successful call*, not to an object ID forever.
    pid, emitter, names = p.get("playingId"), p.get("emitterId"), p.get("emitterComponents")
    if (p.get("caseId") != tag or p.get("executedOriginal") is not True or
            type(pid) is not int or not 0 < pid <= 0xffffffff or
            type(emitter) is not int or not -2**31 <= emitter < 2**31 or not emitter or
            not isinstance(names, list) or not all(isinstance(v, str) for v in names)):
        return None
    components = set(names)
    if "Projectile" in components or any(n.endswith("Projectile") for n in components):
        return None
    markers = components & {"PlayerController", "Gun", "OwnedAudioEmitter"}
    if markers == {"PlayerController"}:
        return "env"
    actor = tag.rpartition("_")[2]
    if markers == {"Gun"} and (role is None or actor == role in ROLES):
        return "Gun"
    if markers == {"OwnedAudioEmitter"} and (role is None or (actor in ROLES and role in ROLES and actor != role)):
        return "OwnedAudioEmitter"
    return None


def _weapon_cue(name):
    if not name.startswith("play_wpn_"):
        return False
    # A Gun component identifies an emitter, not the purpose of every cue on it.
    words = {part.rstrip("0123456789") for part in name[9:].split("_")}
    return (bool(words & {"shot", "fire", "shoot", "firing", "lastshot", "loop"})
            and not words & {"impact", "collision", "collide", "hit", "volume"})


def _filtered_ok(p, tag):
    # Old filtered rows omit both fields; explicit contrary evidence takes precedence.
    return ("caseId" not in p or p["caseId"] == tag) and p.get("executedOriginal", True) is True


def _copy_change_ok(kind, p, tag):
    """Only an actual, in-window operation can invalidate a pending raw/copy pair."""
    if not _filtered_ok(p, tag) or (kind == "audio_post_attempt" and p.get("executedOriginal") is not True):
        return False
    op = p.get("op")
    if op in ("post", "stop_id"):
        pid = p.get("playingId")
        if type(pid) is not int or not 0 < pid <= 0xffffffff:
            return False
        if op == "post":
            return isinstance(p.get("eventName"), str) and bool(p["eventName"])
        if kind != "audio_post_attempt" and "emitterId" in p:
            em = p["emitterId"]
            return type(em) is int and -2**31 <= em < 2**31
    return True


def _raw_loop(p):
    pid, name = p.get("playingId"), p.get("eventName")
    return (p.get("op") == "post" and p.get("executedOriginal") is True
            and type(pid) is int and 0 < pid <= 0xffffffff
            and isinstance(name, str) and "loop" in name.casefold())


def _voice_key(e):
    p = e["payload"]
    name = p.get("eventName")
    # Both probe rows serialize the very same argument, not just an equivalent cue.
    return p.get("playingId"), p.get("emitterId"), name if isinstance(name, str) else None, e.get("frame")


def _raw_terminal(p):
    """Convert a successful raw Stop into the same operation consumed by audio_step."""
    op, pid, emitter = p.get("op"), p.get("playingId"), p.get("emitterId")
    if op == "stop_all":
        if emitter is not None:
            return None
    elif op == "stop_all_go":
        return p if type(emitter) is int and emitter != 0 else None
    elif op not in ("stop_id", "stop_name") or type(pid) is not int or not 0 < pid <= 0xffffffff:
        return None
    elif op == "stop_name":
        return p if type(emitter) is int and emitter != 0 else None
    # Raw global and by-ID operations serialize an unused null emitter.
    return {k: v for k, v in p.items() if k != "emitterId"}


def _forget_audio_copy(copies, p, kind):
    """Only invalidate candidates that the actual Stop would retire."""
    if not copies:
        return
    op, pid = p.get("op"), p.get("playingId")
    if op in ("post", "stop_id"):
        copies.pop(pid, None)  # _copy_change_ok checked PID, scope and execution
    elif op in ("stop_name", "stop_all_go", "stop_all"):
        if kind == "audio_post_attempt":
            p = _raw_terminal(p)
            if p is None:
                return
        # Candidates carry the same (name, emitter) as voices. Apply the real ledger
        # contract, including named Stop's return ID, generic Stop and global scope.
        survivors = {k: (None, None, key[2], key[1]) for k, (key, _) in copies.items()}
        audio_step(survivors, p, None, None)
        for k in copies.keys() - survivors.keys():
            del copies[k]


def _unmirrored_loops(rows):
    """Both witnesses share a voice; only count the raw start if its copy is absent.
    The probe emits raw before filtered. A boundary, termination, or new start
    for that voice invalidates its candidate, including same-frame ID reuse.
    Attribution is checked separately and never inferred from the PID alone.
    """
    unmatched, copies, tag = set(), {}, None
    for e in rows:
        k, p = e["type"], e["payload"]
        if k in ("case_begin", "case_end"):
            copies.clear()
            tag = p.get("caseId") if k == "case_begin" else None
        elif k in ("audio_post_attempt", "audio_event", "audio_stop"):
            if not _copy_change_ok(k, p, tag):
                continue
            pid = p.get("playingId")
            if (k == "audio_event" and p.get("op") == "post" and type(pid) is int
                    and type(p.get("emitterId")) is int and -2**31 <= p["emitterId"] < 2**31):
                candidate = copies.get(pid)
                if candidate is not None:
                    raw_key, raw_seq = candidate
                    key = _voice_key(e)
                    # The probe serializes null GO as raw null, filtered integer 0.
                    # Translate only for this mirror comparison, never for ownership or Stop scope.
                    if (raw_key[1] is None and key[1] == 0 and integer(key[3])
                            and isinstance(tag, str) and tag.strip()):
                        key = (key[0], None, key[2], key[3])
                    if raw_key == key:
                        unmatched.discard(raw_seq)
            _forget_audio_copy(copies, p, k)
            if k == "audio_post_attempt" and _raw_loop(p):
                # A missing field, bool or float is not a probe object ID (False == 0 in Python).
                emitter = p.get("emitterId")
                if (type(emitter) is int and -2**31 <= emitter < 2**31 or
                        "emitterId" in p and emitter is None and integer(e.get("frame"))):
                    copies[pid] = _voice_key(e), e["seq"]
                unmatched.add(e["seq"])
    return unmatched


def case_audio(rows, tag, role=None, evidence=None):
    """One process, one firing window. Metadata keys are exact filtered start seqs."""
    active = raw = closed = ended = bad = False
    pending, original, labels = {}, {}, {}
    for e in rows:
        kind, p, seq = e["type"], e["payload"], e["seq"]
        if kind == "driver_milestone" and p.get("stage") == "scenario_done":
            break
        if kind == "case_begin":
            if active:
                return _PAIR_MISSING, labels
            active = p.get("caseId") == tag
            continue
        if not active:
            continue
        if kind == "case_end":
            ended = p.get("caseId") == tag
            break
        op, pid, em = p.get("op"), p.get("playingId"), p.get("emitterId")
        name = p.get("eventName")
        name = name.casefold() if isinstance(name, str) else ""
        applied = kind in ("audio_post_attempt", "audio_event", "audio_stop") and _copy_change_ok(kind, p, tag)
        if kind == "audio_event" and op == "post":
            if not applied:
                continue
            # The outer raw attempt precedes its filtered event in the probe. Don't
            # transfer provenance across playback IDs, objects, frames or windows.
            candidate = original.pop(pid, None) if type(pid) is int else None
            if (candidate is not None and integer(e.get("frame"))
                    and type(em) is int and candidate[0] == _voice_key(e)):
                labels[seq] = candidate[1]
            continue
        if applied:
            _forget_audio_copy(original, p, kind)
        if kind in ("audio_event", "audio_stop") and op == "stop_id":
            if applied and pending.pop(pid, None) is not None:
                closed = True
            continue
        if kind != "audio_post_attempt":
            continue
        raw = True
        if p.get("caseId") != tag or p.get("executedOriginal") is not True:
            continue
        if type(pid) is not int or not 0 < pid <= 0xffffffff:
            continue
        channel = _channel(p, tag, role)
        if op == "post":
            if pid in pending:
                bad = True
            if channel == "env" and name.startswith("play_env_"):
                row = {"channel": channel}
            elif channel in ("Gun", "OwnedAudioEmitter") and _weapon_cue(name):
                row = dict(channel=channel, emitter=em, name=name, start=seq, pid=pid)
                pending[pid] = row
            else:
                continue
            if "loop" in name and integer(e.get("frame")):
                original[pid] = _voice_key(e), row
        elif op == "stop_id":
            if pending.pop(pid, None) is not None:
                closed = True
        elif op == "stop_name" and channel in ("Gun", "OwnedAudioEmitter"):
            for key, row in list(pending.items()):
                if row["emitter"] != em or row["channel"] != channel:
                    continue
                if name == _GENERIC_STOP:
                    # Stop's own return ID is not the stopped voice. Keep every row.
                    row["genericStopSeq"] = seq
                elif (name.startswith("stop_") and "loop" in row["name"] and
                      row["name"] == "play_" + name[5:]):
                    del pending[key]
                    closed = True
    if not raw:
        return (None if _legacy_loop_closed(rows, tag) else _PAIR_MISSING), labels
    if not ended:
        return _PAIR_MISSING, labels
    if not bad and closed and not pending:
        return None, labels
    if not bad and pending:
        matched = [r for r in pending.values() if "genericStopSeq" in r]
        if evidence is not None:
            evidence.extend(dict(playingId=r["pid"], emitterId=r["emitter"], startSeq=r["start"],
                                 genericStopSeq=r["genericStopSeq"]) for r in matched)
        if len(matched) == len(pending):
            return "AUDIO_GENERIC_STOP_UNPROVEN", labels
    return _PAIR_MISSING, labels


def loop_closed(rows, tag):
    return case_audio(rows, tag)[0] is None


def _legacy_loop_closed(rows,tag):
    active=False
    pending={}
    closed=False
    for e in rows:
        p=e["payload"]
        if e["type"]=="case_begin": active=p.get("caseId")==tag
        elif e["type"]=="case_end" and active: break
        elif active and e["type"] in ("audio_event","audio_stop"):
            if p.get("op") not in ("post","stop_id","stop_name") or not _filtered_ok(p, tag): continue
            if p.get("op") == "post":
                name = str(p.get("eventName")).casefold()
                if (not p.get("emitterId") or "loop" not in name or name.startswith("play_env_")
                        or (name.startswith("play_wpn_") and not _weapon_cue(name))):
                    continue
            before=len(pending)
            if audio_step(pending,p,tag,e["seq"]): return False
            closed |= len(pending)<before
    return closed and not pending


def veto_layout(rows, batch, actors, role):
    """Trust complete, role-local, strictly sequenced and run-bound windows only."""
    markers = [r for r in rows if r["type"] in ("case_begin", "case_end")]
    roster = [(i, gun, actor, kind) for i, gun in enumerate(batch) for actor in actors
              for kind in ("case_begin", "case_end")]
    if len(markers) != len(roster) or not markers:
        return None
    run = markers[0]["payload"].get("run")
    if not isinstance(run, str) or not run.strip() or any(
            r.get("role") != role or type(r["seq"]) is not int or r["seq"] != n
            for n, r in enumerate(rows, 1)):
        return None
    windows = []
    for row, (i, gun, actor, kind) in zip(markers, roster):
        p = row["payload"]
        if not (row["type"] == kind and p.get("run") == run and p.get("caseId") == f"gun_{gun}_{actor}"
                and p.get("actor") == actor and type(p.get("pickupObjectId")) is int
                and p["pickupObjectId"] == gun and type(p.get("index")) is int and p["index"] == i
                and type(p.get("total")) is int and p["total"] == len(batch)):
            return None
        if kind == "case_begin":
            begin = row["seq"]
        else:
            windows.append((begin, row["seq"], gun, p["caseId"]))
    def milestone(stage, detail=None):
        found = [r for r in rows if r["type"] == "driver_milestone" and r["payload"].get("stage") == stage]
        return found[0]["seq"] if len(found) == 1 and (
            detail is None or found[0]["payload"].get("detail") == detail) else 0
    start = milestone("driver_started", "gun_sweep")
    lobby = milestone("lobby_synced", "memberMask=3 foyerMask=3")
    floor = milestone("floor1_loaded")
    ready = (start == 1 and start < lobby < floor < windows[0][0]
             and windows[-1][1] < milestone("scenario_done", "gun_sweep")
             and all(r["payload"].get("status") == "ok" for r in markers if r["type"] == "case_end"))
    if any(r["type"] in ("driver_error", "scenario_failed", "probe_drop", "probe_overflow")
           or r["payload"].get("stage") in ("driver_error", "scenario_failed") for r in rows):
        ready = False
    return run, windows, lobby if ready else 0


def startup_clock_order(rows, event, lobby, first_case):
    # Seq fixes log order. Within THIS process neither native clock may contradict it;
    # duplicate values are legitimate for callbacks sampled during the same frame/ms.
    chain = (rows[0], event, rows[lobby - 1], rows[first_case - 1])
    return all(all(type(row.get(key)) in types and row[key] >= 0 for row in chain)
               and all(a[key] <= b[key] for a, b in zip(chain, chain[1:]))
               for key, types in (("frame", (int,)), ("tMonoMs", (int, float))))


def veto_buckets(streams, raw, batch, actors, metadata_ok, desktop_ready):
    """Assign, never remove, a raw veto. Process clocks are never compared."""
    layouts = {role: veto_layout(streams[role], batch, actors, role) for role in ROLES}
    trusted = (metadata_ok and all(layouts.values()) and layouts["host"][0] == layouts["client"][0]
               and not any(e.get("kind") == "invalid" for e in raw))
    startup = trusted and desktop_ready and all(layouts[r][2] for r in ROLES)
    provisional, forbidden = [], set()
    for e in raw:
        owner, tag, bucket = None, None, "shardIssues"
        role, seq = e["role"], e.get("seq")
        signature = None
        if trusted and e.get("kind") == "event" and seq == e["line"]:
            row = streams[role][seq - 1]
            p, (run, windows, lobby) = row["payload"], layouts[role]
            msg = p.get("message")
            if isinstance(msg, str):
                if XINPUT.fullmatch(msg) and msg.endswith("You must recompile your plugin for x64 architecture."):
                    signature = "XInputInterface32"
                elif msg in BOOT_MESSAGES and msg.startswith("[Steamworks.NET] SteamAPI_Init() failed."):
                    signature = "SteamAPI_Init"
            for a, b, gun, case in windows:
                if a < seq < b and p.get("caseId", case) == case and p.get("run", run) == run:
                    owner, tag, bucket = gun, case, "caseIssues"
                    break
            if (signature and startup and 1 < seq < lobby and row.get("floor") == -1 and
                    startup_clock_order(streams[role], row, lobby, windows[0][0]) and
                    row.get("room") is None and e.get("mirrorSeq") is not None):
                bucket = "startupDiagnostics"
            else:
                # A repeated/failed dependency in a later phase cannot establish harmless startup.
                forbidden.update(k for k in ("XInputInterface32", "SteamAPI_Init") if k in str(p))
        elif e.get("kind") == "text":
            # Free text has no verified phase. It cannot certify a startup-only signature.
            forbidden.update(k for k in ("XInputInterface32", "SteamAPI_Init") if k in (e.get("raw") or ""))
        provisional.append((e, bucket, owner, tag, signature))
    for e, bucket, owner, tag, signature in provisional:
        if bucket == "startupDiagnostics" and signature in forbidden:
            bucket = "shardIssues"
        yield dict(e, run=layouts[e["role"]][0] if trusted else None), bucket, owner, tag


def build_report(root, state):
    """Replay archived evidence without creating or changing the archived reports."""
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

    raw_index, startup_diags, case_issues = [], [], []

    def issue(i, color, code, shard, role="", seq=None, detail=""):
        norm = re.sub(r"0x[0-9a-f]+|\b\d+\b", "#", str(detail), flags=re.I)
        sig = "|".join((code, role, norm[:140]))
        signatures[sig] += 1
        row = dict(color=color, code=code, shard=shard, role=role, seq=seq,
                   detail=str(detail)[:500], signature=sig)
        (global_issues if i is None else records[i]["issues"]).append(row)
        return row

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

        streams, raw = {}, []
        expected = [f"gun_{i}_{actor}" for i in batch for actor in actors]
        audio_pairs = {}
        for role in ROLES:
            rows, errors = read_role(d, role)
            streams[role] = rows
            if hasattr(errors, "records"):
                raw.extend(errors.records)
            else:  # A legacy reader has no line provenance: never infer ownership from an error string.
                raw.extend(dict(role=role, detail=err, kind="invalid") for err in errors)
            audio_labels = {}
            for tag in expected:
                evidence = []
                pair, labels = case_audio(rows, tag, role, evidence)
                audio_pairs[role, tag] = pair, evidence
                audio_labels.update(labels)
            raw_only = _unmirrored_loops(rows)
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
                if audio and kind in ("audio_event", "audio_stop", "audio_post_attempt"):
                    tag = expected[pos] if current is not None else None
                    op = p.get("op")
                    if op == "post" and tag is not None and "caseId" in p and p["caseId"] != tag:
                        # Sticky, regardless of which witness contradicts its window or whether it later stops.
                        issue(current, "RED", "AUDIO_POST_CASE_CONFLICT", shard, role, seq, tag)
                        continue
                    if kind == "audio_post_attempt":
                        pid = p.get("playingId")
                        if op == "post" and _copy_change_ok(kind, p, tag) and pid in pending:
                            # Even a one-shot raw post reusing this PID contradicts the old voice's attribution.
                            # Do not add the one-shot to U6 or close the old voice.
                            audio_labels.pop(pending[pid][1], None)
                        if seq in raw_only:
                            # Unknown emitter cannot justify an ENV/Gun attribution,
                            # but it cannot erase a successful, nonzero playing ID.
                            if type(p.get("emitterId")) is not int or not -2**31 <= p["emitterId"] < 2**31:
                                p = {k: v for k, v in p.items() if k != "emitterId"}
                        elif not _filtered_ok(p, tag) or p.get("executedOriginal") is not True:
                            continue
                        else:
                            p = _raw_terminal(p)
                            if p is None:
                                continue
                    elif not _filtered_ok(p, tag):
                        continue
                    problem = audio_step(pending, p, current, seq)
                    if problem == "DUPLICATE_AUDIO_ID":
                        # A different start reused an open ID; its previous channel
                        # must not soften a possible projectile leak.
                        audio_labels.pop(pending[p["playingId"]][1], None)
                    if problem:
                        issue(None, "YELLOW", problem, shard, role, seq)
                        # A malformed operation cannot erase the rest of this process's evidence.
                if kind == "driver_milestone" and p.get("stage") == "scenario_done":
                    audio = False
            if pos != len(expected) or current is not None:
                issue(None, "YELLOW", "INCOMPLETE_DIRECTION_ROSTER", shard, role)
            for play, (origin, start, name, emitter) in pending.items():
                if origin is not None:
                    label = audio_labels.get(start, {})
                    level, code = "RED", "U6_UNCLOSED_LOOP"
                    detail = f"eventName={name} playingId={play} emitterId={emitter}"
                    if label.get("channel") == "env":
                        level, code = "YELLOW", "ENV_LOOP_TAIL_UNPROVEN"
                    elif records[origin]["isAudioLoop"] is True and "genericStopSeq" in label:
                        level, code = "YELLOW", "U6_GENERIC_STOP_UNPROVEN"
                        detail += " genericStopSeq=" + str(label["genericStopSeq"])
                    issue(origin, level, code, shard, role, start, detail)

        duo = validate_duo(r, streams, a.get("exitCode"), "gun_sweep")
        if raw:
            verified = bool(r) and not any(x["shard"] == shard and x["code"] in (
                "UNVERIFIED_CHECKPOINT", "UNVERIFIED_CRASH", "DIRECTION_ORDER", "INCOMPLETE_DIRECTION_ROSTER",
                "PROBE_AWAKE", "INFRA", "UNSETTLED_OR_RESIDUAL") for x in global_issues)
            receipts = r.get("roles")
            verified = verified and isinstance(receipts, dict) and all(
                isinstance(receipts.get(role), dict) and
                receipts[role].get("eventsFile", role + ".events.ndjson") == role + ".events.ndjson"
                for role in ROLES)
            desktop_ready = r.get("mode") == "desktop" and not duo and done == batch
            for e, bucket, owner, tag in veto_buckets(streams, raw, batch, actors, verified, desktop_ready):
                idx = len(raw_index)
                raw_index.append(dict(e, shard=shard, bucket=bucket, caseId=tag, gun=owner))
                if bucket == "startupDiagnostics":
                    startup_diags.append(dict(rawIndex=idx, shard=shard, role=e["role"], seq=e["seq"],
                                              code="STARTUP_ENVIRONMENT_WARNING", color="YELLOW", detail=e["detail"]))
                else:
                    line = issue(owner, "RED", "DUO_VETO", shard, e["role"], e.get("seq"), e["detail"])
                    line.update(rawIndex=idx, caseId=tag)
                    if owner is not None:
                        case_issues.append(line)
        for veto in duo:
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
                        pair, evidence = audio_pairs.get((listener, leg["caseId"]), (_PAIR_MISSING, []))
                        if evidence:
                            item["legs"][-1].setdefault("audioGenericStop", {})[listener] = evidence
                            issue(i, "YELLOW", "AUDIO_GENERIC_STOP_UNPROVEN", shard, listener,
                                  evidence[0]["genericStopSeq"], leg["caseId"] + f" playingId={evidence[0]['playingId']}")
                        if pair == _PAIR_MISSING:
                            issue(i, "YELLOW", pair, shard, listener, detail=leg["caseId"])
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
    yellow = totals["YELLOW"] or global_issues or startup_diags or state.get("blocked")
    code = 1 if red else 2 if yellow else 0
    summary = dict(verdict=("GREEN", "RED", "YELLOW")[code], total=len(ids),
                   **{k: totals[k] for k in ("GREEN", "RED", "YELLOW")},
                   shardIssues=len(global_issues), rawVetoCount=len(raw_index),
                   startupWarnings=len(startup_diags), timing=timing)
    report = dict(summary=summary, config=cfg, cases=list(records.values()),
                  signatures=signatures.most_common(), filteredNoise=dict(filtered),
                  startupDiagnostics=startup_diags, caseIssues=case_issues, rawVetoIndex=raw_index,
                  shardIssues=global_issues, attempts=state["attempts"], blocked=state.get("blocked"))
    return code, report


def analyze(root, state):
    code, report = build_report(root, state)
    cfg, summary = report["config"], report["summary"]
    timing = summary["timing"]
    write(root / "sweep_report.json", report)

    def esc(x):
        return str(x or "").replace("|", r"\|").replace("\n", " ").replace("\r", " ")
    md = ["# 枪械巡检", "", f"SHA256: {cfg['sha256']} · Seed: {cfg['seed']}", "",
          f"总数 {summary['total']}：GREEN {summary['GREEN']} / RED {summary['RED']} / YELLOW {summary['YELLOW']}。",
          f"分片总耗时 {timing['shardSeconds']} 秒；用例耗时中位数 {timing['medianCaseMs']} ms。", "",
          "| ID | 名称 | 状态 | 各方向尾窗 | 分片数 | 耗时 ms | 问题 |", "|---:|---|---|---|---:|---:|---|"]
    for row in report["cases"]:
        problems = ", ".join(sorted({x["code"] for x in row["issues"]}))
        sync = ", ".join(f"{leg['actor']}→peer: {leg['status']}" for leg in row.get("legs", [])) or "无证据"
        md.append(f"| {row['id']} | {esc(row['name'])} | {row['color']} | {esc(sync)} | "
                  f"{len(row['attempts'])} | {row.get('elapsedMs', '-')} | {problems} |")
    md += ["", f"运行诊断：{summary['rawVetoCount']} 条原始否决记录；{summary['startupWarnings']} 条启动环境告警。", "", "## 聚合签名", ""]
    md.extend(f"- {n} × {esc(sig)}" for sig, n in report["signatures"])
    md += ["", "## 分片级问题", ""]
    md.extend(f"- {x['shard']} {x['role']} {x['code']}: {esc(x['detail'])}" for x in report["shardIssues"])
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
