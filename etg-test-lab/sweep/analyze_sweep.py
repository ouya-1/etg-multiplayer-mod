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
BRENT = "Deregistering an unregistered interactable. Talk to Brent."
BEP = re.compile(r"^\s*\[(?:error|fatal)\s*:", re.I)
MILESTONE = re.compile(r"\b(?:lobby_synced|floor\d+_loaded|case_begin)\b", re.I)
sys.path.insert(0, str(LAB / "compare"))
try:
    from compare_run import HEADLESS_VANILLA_NOISE as TOKENS
except ImportError:
    TOKENS = ()
finally:
    sys.path.pop(0)


def integer(x):
    return type(x) is int and 0 <= x <= 2147483647


def parse(s):
    def unique(pairs):
        d = {}
        for k, v in pairs:
            if k in d:
                raise ValueError("duplicate JSON key: " + k)
            d[k] = v
        return d
    def bad(x):
        raise ValueError("non-finite JSON value: " + x)
    return json.loads(s, object_pairs_hook=unique, parse_constant=bad)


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
    return (r.get("scenario") == "gun_sweep" and r.get("mode") == "headless"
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
               size=args.size, timeout=args.timeout)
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
                if time.time() < a["started"] + args.timeout + 30:
                    raise RuntimeError("previous launcher may still be active; retry later")
                a.update(interrupted=True, residual=0)
                settle(root, state, a)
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
            env["ETG_LAB_SWEEP_CHECKPOINT"] = str(stage / "checkpoint.json")
            cmd = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(LAB / "run_e2e_duo.ps1"),
                   "-Scenario", "gun_sweep", "-Mode", "headless", "-SkipCompare",
                   "-CandidateDll", str(candidate), "-Seed", str(args.seed),
                   "-OutDir", str(stage), "-TimeoutSec", str(args.timeout)]
            start = time.monotonic()
            with (root / (a["dir"] + ".launcher.log")).open("xb") as log:
                proc = subprocess.Popen(cmd, env=env, stdout=log, stderr=log)
                try:
                    a["exitCode"] = proc.wait(timeout=args.timeout)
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
            if not isinstance(r, dict) or not valid_run(r, cfg) or r.get("residualEtgCount") != 0:
                raise ValueError("unexpected SHA, seed, scenario or residual not verified")
            if r.get("runnerError") or any(r.get("roles", {}).get(role, {}).get("exitCode") != 0 for role in ROLES):
                issue(None, "YELLOW", "RUNNER_ERROR", shard, detail=r.get("runnerError") or "nonzero exit")
        except (OSError, ValueError, TypeError) as ex:
            issue(None, "YELLOW", "RUN_METADATA", shard, detail=ex)
            for i in done:
                issue(i, "YELLOW", "UNVERIFIED_BUILD", shard)

        sync_caps, sync_hits, sync_faults = [], [], []
        begin_ms, end_ms = {}, {}
        routes = {"shadow_projectile", "shadow_beam", "shot77", "mesh79_generic", "mesh79_primary"}
        paired = {}
        for role in ROLES:
            current, last, pos, started = None, 0, 0, {}
            ends, pending = {}, {}
            audio_valid, audio_done = True, False
            early, budget, awake = True, 0, False

            def noise(message, allowed):
                nonlocal budget
                msg = message.strip()
                if not allowed:
                    return False
                if BRENT in msg:
                    if msg != BRENT or budget >= 4:
                        return False
                    budget += 1
                elif not any(t in msg for t in TOKENS):
                    return False
                filtered[role] += 1
                return True

            try:
                with plain(d / (role + ".events.ndjson")).open(encoding="utf-8-sig") as f:
                    for line in f:
                        e = parse(line)
                        p, seq, tag = e["payload"], e["seq"], e["type"]
                        if (e["role"] != role or not integer(seq) or seq <= last
                                or not isinstance(p, dict) or not isinstance(tag, str)
                                or type(e.get("frame")) is not int or "floor" not in e):
                            raise ValueError("bad role/sequence/event")
                        last = seq
                        if role == "client":
                            if tag == "client_sync_capability":
                                sync_caps.append((seq, p))
                            elif tag == "probe_hook_warn" and p.get("hook") == "client_sync":
                                sync_faults.append(seq)
                            elif tag == "client_sync_witness":
                                gun, stamp = p.get("pickupObjectId"), e.get("tMonoMs")
                                if (p.get("version") == 1 and integer(gun)
                                        and (gun in batch or (current == 545 and gun == 544 and p.get("route") == "shadow_projectile"))
                                        and p.get("caseId") == "gun_" + str(gun)
                                        and type(p.get("remoteSlot")) is int and p["remoteSlot"] == 0
                                        and p.get("route") in routes
                                        and all(type(p.get(k)) is int and p[k] != 0
                                                for k in ("entityId", "visualId"))
                                        and type(stamp) in (int, float) and math.isfinite(stamp)
                                        and 0 <= stamp and len(sync_hits) < 16 * len(batch)):
                                    sync_hits.append((seq, stamp, p))
                                else:
                                    sync_faults.append(seq)
                        if tag == "probe_awake":
                            awake = True
                        if tag == "driver_milestone" and p.get("stage") in ("lobby_synced", "floor1_loaded"):
                            early = False
                        if tag == "probe_hook_warn" and p.get("hook") in ("flush_error", "event_queue"):
                            raise ValueError("probe lost evidence")
                        if tag in ("case_begin", "case_end"):
                            early = False
                            i = p.get("pickupObjectId", p.get("id"))
                            if (not integer(i) or i not in batch or p.get("caseId") != "gun_" + str(i)
                                    or ("id" in p and p["id"] != i)
                                    or ("index" in p and p["index"] != pos)
                                    or ("total" in p and p["total"] != len(batch))):
                                raise ValueError("invalid case identity/index")
                            if role == "client":
                                stamp = e.get("tMonoMs")
                                if type(stamp) not in (int, float) or not math.isfinite(stamp) or stamp < 0:
                                    sync_faults.append(seq)
                                elif tag == "case_begin":
                                    begin_ms[i] = (seq, stamp)
                                else:
                                    end_ms[i] = (seq, stamp)
                            if tag == "case_begin":
                                if current is not None or pos >= len(batch) or batch[pos] != i or i in started:
                                    raise ValueError("duplicate or unordered case_begin")
                                current = i
                                started[i] = seq
                            else:
                                if current != i or i in ends:
                                    raise ValueError("unpaired case_end")
                                ends[i] = (started[i], seq, p)
                                if p.get("status") != "ok":
                                    issue(i, "RED" if p.get("status") else "YELLOW", "CASE_STATUS",
                                          shard, role, seq, p.get("detail", p.get("status")))
                                if role == "host":
                                    for key in ("fired", "cleaned"):
                                        if p.get(key) is not True:
                                            issue(i, "RED" if p.get(key) is False else "YELLOW",
                                                  "HOST_" + key.upper(), shard, role, seq)
                                current = None
                                pos += 1
                            continue
                        if tag in ("unity_error", "bepinex_error"):
                            msg = p.get("message")
                            if not isinstance(msg, str):
                                raise ValueError("malformed error")
                            lifecycle_noise = (current is None and any(t in msg for t in (
                                "SETTING GLOBAL RUN SEED TO:",
                                "DOING STARTUP SEED DATA",
                                "DELETING CURRENT MID GAME SAVE",
                            )))
                            allowed = lifecycle_noise or (early and e["floor"] in (None, -1, 0) and (0 <= e["frame"] <= 60 or seq <= 35))
                            if not noise(msg, allowed):
                                issue(current, "RED", "U1_ERROR", shard, role, seq, msg)
                        if tag == "driver_error" or (tag == "driver_milestone" and p.get("stage") == "scenario_failed"):
                            issue(current, "RED", "DRIVER_ERROR", shard, role, seq, p)
                        if (tag == "driver_milestone" and p.get("stage") == "scenario_done"
                                and current is None and pos == len(batch)):
                            audio_done = True
                        if tag == "probe_hook_warn" and p.get("hook") == "audio_event":
                            audio_valid = False
                            issue(current, "YELLOW", "AUDIO_PROBE", shard, role, seq, p)
                        if tag == "audio_event" and audio_valid and not audio_done:
                            problem = audio_step(pending, p, current, seq)
                            if problem:
                                issue(current, "YELLOW", problem, shard, role, seq, p)
                                audio_valid = False
                if not awake:
                    raise ValueError("probe_awake missing")
                if current is not None and current != crash:
                    issue(current, "YELLOW", "U2_OPEN_CASE", shard, role, last)
                if audio_valid:
                    for play, (origin, start, name, emitter) in pending.items():
                        if origin in ends:
                            issue(origin, "RED", "U6_UNCLOSED_LOOP", shard, role, start,
                                  f"eventName={name} playingId={play} emitterId={emitter}")
                else:
                    for i in ends:
                        issue(i, "YELLOW", "AUDIO_EVIDENCE_UNAVAILABLE", shard, role)
                paired[role] = ends
            except (OSError, ValueError, KeyError, TypeError, AttributeError) as ex:
                issue(None, "YELLOW", "EVENT_STREAM", shard, role, last, ex)
                paired[role] = {}

            try:
                startup = True
                with plain(d / (role + ".BepInEx.log")).open(encoding="utf-8-sig") as f:
                    for n, line in enumerate(f, 1):
                        if MILESTONE.search(line):
                            startup = False
                        if BEP.match(line) or BRENT in line:
                            msg = re.sub(r"^\s*\[[^]]+\]\s*", "", line, count=1)
                            if not noise(msg, startup and n <= 120):
                                issue(None, "RED", "U1_LOG", shard, role, n, msg.strip())
            except (OSError, UnicodeError) as ex:
                issue(None, "YELLOW", "MISSING_LOG", shard, role, detail=ex)
                for i in done:
                    issue(i, "YELLOW", "MISSING_LOG", shard, role)

        for i in done:
            if not all(i in paired.get(role, {}) for role in ROLES):
                issue(i, "YELLOW", "U2_MISSING_ROLE_WINDOW", shard)
                continue
            windows[i] += 1
            if windows[i] > 1:
                issue(i, "YELLOW", "U2_DUPLICATE_COMPLETION", shard)
            item = records[i]
            if paired["host"][i][2].get("fired") is True:
                item["clientSynced"] = None
                item["clientSyncEvidence"] = None
                reason = "missing or unreliable presentation capability or case boundary"
                j = batch.index(i)
                prev = end_ms.get(batch[j - 1]) if j else (0, 0.0)
                if (windows[i] == 1 and not sync_faults and len(sync_caps) == 1
                        and i in begin_ms and i in end_ms and prev is not None):
                    cap_seq, cap = sync_caps[0]
                    lo, start = begin_ms[i]
                    hi, finish = end_ms[i]
                    if (cap.get("version") == 1 and cap_seq < lo < hi and start <= finish
                            and all(cap.get(k) is True for k in ("shadow", "shot77", "mesh79"))):
                        h = paired["host"][i][2]
                        eff = h.get("effectivePickupObjectId", i)
                        alias = (i == 545 and integer(eff) and eff == 544)
                        valid = (integer(eff) and (eff == i or alias)
                                 and h.get("status") == "ok"
                                 and h.get("fired") is True and h.get("cleaned") is True)
                        hit = next(((s, tm, w) for s, tm, w in sync_hits
                                    if valid and w["pickupObjectId"] == eff
                                    and max(prev[0], cap_seq) < s < hi
                                    and max(prev[1], start - 150.0) <= tm <= finish
                                    and ((s < lo and tm <= start) or (s > lo and tm >= start))
                                    and (not alias or (
                                        w["route"] == "shadow_projectile"
                                        and s > lo and tm >= start
                                        and 544 not in batch[:j]))), None)
                        item["clientSynced"] = hit is not None
                        if hit:
                            s, tm, w = hit
                            item["clientSyncEvidence"] = dict(
                                w, shard=shard, seq=s, tMonoMs=tm,
                                requestedId=i, effectiveId=eff)
                            reason = None
                        else:
                            reason = "no attributable client presentation witness in case window"
                if reason:
                    issue(i, "YELLOW", "CLIENT_SYNC_MISSING", shard, "client",
                          paired["client"][i][1], reason)
            item["evidence"] = {role: {"shard": shard, "beginSeq": paired[role][i][0],
                                       "endSeq": paired[role][i][1]} for role in ROLES}
            ms = paired["host"][i][2].get("elapsedMs")
            if type(ms) in (int, float) and math.isfinite(ms) and ms >= 0:
                item["elapsedMs"] = ms

    for i, row in records.items():
        if not windows[i] and not any(x["color"] == "RED" for x in row["issues"]):
            issue(i, "YELLOW", "NO_CONFIRMED_COMPLETION", "")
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
          "| ID | 名称 | 状态 | 客端同步 | 分片数 | 耗时 ms | 问题 |", "|---:|---|---|---|---:|---:|---|"]
    for row in records.values():
        problems = ", ".join(sorted({x["code"] for x in row["issues"]}))
        sync = {True: "已观察", False: "未观察", None: "未知"}[row["clientSynced"]]
        witness = row.get("clientSyncEvidence")
        if witness:
            sync += " " + witness["route"] + " #" + str(witness["seq"])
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
    p.add_argument("--candidate")
    p.add_argument("--ids")
    p.add_argument("--seed", type=int, default=892748981)
    p.add_argument("--size", type=int, default=10)
    p.add_argument("--timeout", type=int, default=180)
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
