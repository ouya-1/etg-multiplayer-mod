"""Ordinary shared-key C_Chest acceptance. All JSON event names and fields below
are probe contracts, not instructions to inject packets or set terminal state.

Both logs: contiguous role/seq/type/payload; readiness chest_key_sweep_probe_ready
{ok:true}, case_begin/end {caseId:"chest_key_case",floor}, end status ok/incomplete/error,
driver_milestone {stage:"scenario_done",detail:"chest_key_sweep"}.
Every case event carries caseId/floor. Integers are exact JSON ints, not bools.
chest_fixture (one/role): envId,clientSlot,binding,runId (UUID of shared-key run),
cellX,cellY,quality="C",ordinary=true,locked=true,visibleLock=true,infiniteKeys=false,
isOpen=false,pickedUp=false,registered=true,balance=1,keyVersion (pre-state).
chest_interact (client, exactly 1 then 2): envId,txn,attempt,near,native,alreadyPending.
txn is the operation observed after the native entry, not a fabricated second txn.
chest_packet (both, normalized decoded fields): envId,code,direction ("send"/"recv").
  125/request: kind=5,status=4,slot,binding,txn,paidKey=true; 125/opened:
  kind=5,status=3,revision. 133: status=1,txn,resolvedId. 161: phase=8
  (Snapshot),runId,keyVersion,balance. Snapshot envId is harness correlation,
  not on wire; tag only the same run/floor. Preserve retries as repeated rows.
chest_effect (host): envId,txn,effect="native_open" or "key_commit".
  key_commit also has balanceBefore,balanceAfter,versionBefore,versionAfter.
  Record actual effects, not repeated sends or the client presentation handler.
chest_terminal (one/role): envId,txn,runId,revision,balance,keyVersion,isOpen,
pickedUp,registered,pendingEscrow,lootRolls (native DetermineContents calls, not a count of item draws).
product_error inside the case is reserved for proven product exceptions.
"""
import uuid

SCENARIO = "chest_key_sweep"
CASES = ("chest_key_case",)
EVENTS = ("chest_fixture", "chest_interact", "chest_packet", "chest_effect", "chest_terminal")
HOOKS = ("chest", "shared_key")


def run_id(value):
    try:
        parsed = uuid.UUID(value)
        return parsed.int != 0 and str(parsed) == value
    except (ValueError, TypeError, AttributeError):
        return False


def grade_case(c, name):
    fixtures = {}
    ends = {}
    for r in ROLES:
        ns, p = c.one(r, "chest_fixture")
        ne, q = c.one(r, "chest_terminal")
        fixtures[r], ends[r] = (ns, p), (ne, q)
        c.need(0 < ns < ne, f"{r}: fixture/terminal order unproven")
        c.values(r + " chest fixture", p, red=False, quality="C", ordinary=True, locked=True,
                 visibleLock=True, infiniteKeys=False, isOpen=False, pickedUp=False, registered=True, balance=1)
        c.values(r + " chest terminal", q, isOpen=True, pickedUp=True, registered=False,
                 balance=0, pendingEscrow=0)
        for n, t, payload in c.windows[r]:
            if t in EVENTS[1:4]:
                c.need(ns < n < ne, f"{r}: {t} not inside fixture/terminal window")
    h = fixtures["host"][1]
    env, slot, bind, run = (h.get(k) for k in ("envId", "clientSlot", "binding", "runId"))
    v = h.get("keyVersion")
    c.need(bounded(env, 1, 0x7fffffff) and bounded(slot, 1, 3) and bounded(bind) and run_id(run)
           and bounded(v, 0, 0xfffffffe) and all(type(h.get(k)) is int for k in ("cellX", "cellY")),
           "Invalid same-cell identity or initial key version")
    if not (bounded(env, 1, 0x7fffffff) and bounded(slot, 1, 3) and bounded(bind) and run_id(run)
            and bounded(v, 0, 0xfffffffe)):
        return
    c.bind("paired fixture", fixtures["client"][1], envId=env, clientSlot=slot, binding=bind,
           runId=run, keyVersion=v, cellX=h.get("cellX"), cellY=h.get("cellY"))
    attempts = c.rows("client", "chest_interact")
    c.need(len(attempts) == 2, "client must record two consecutive native Chest.Interact calls")
    first, second = (attempts + [(0, {})] * 2)[:2]
    txn = first[1].get("txn")
    c.need(bounded(txn), "Missing positive native operation txn")
    if not bounded(txn):
        return
    for ordinal, (_, p) in enumerate((first, second), 1):
        c.values("client attempt", p, envId=env, txn=txn, attempt=ordinal, alreadyPending=(ordinal == 2))
        c.values("client attempt", p, red=False, near=True, native=True)
    c.need(not c.rows("host", "chest_interact"), "Host unexpectedly called Chest.Interact", True)
    frontiers = {}
    for r in ROLES:
        request_dir, terminal_dir = ("recv", "send") if r == "host" else ("send", "recv")
        packets = c.rows(r, "chest_packet")
        for _, p in packets:
            c.bind(r + " packet", p, envId=env)
            if equal(p, code=0x7d, status=4):
                c.bind(r + " request", p, direction=request_dir, kind=5, slot=slot, binding=bind, txn=txn, paidKey=True)
            elif equal(p, code=0x85):
                c.bind(r + " result ACK", p, direction=terminal_dir, status=1, txn=txn, resolvedId=env)
            elif equal(p, code=0x7d, status=3):
                c.bind(r + " opened", p, direction=terminal_dir, kind=5)
                c.need(bounded(p.get("revision")), r + ": invalid opened revision")
            elif equal(p, code=0xa1):
                c.bind(r + " snapshot", p, direction=terminal_dir, phase=8, runId=run)
                if bounded(p.get("keyVersion"), 0) and p["keyVersion"] >= v:
                    c.values(r + " key snapshot", p, keyVersion=v if p["keyVersion"] == v else v + 1,
                             balance=1 if p["keyVersion"] == v else 0)
            else:
                c.need(False, r + ": invalid keyed chest packet observation")
        request = c.rows(r, "chest_packet", code=0x7d, status=4, direction=request_dir,
                         txn=txn, envId=env, kind=5, paidKey=True, slot=slot, binding=bind)
        opened = c.rows(r, "chest_packet", code=0x7d, status=3, direction=terminal_dir, envId=env, kind=5)
        ack = c.rows(r, "chest_packet", code=0x85, direction=terminal_dir, status=1, txn=txn, resolvedId=env)
        snap = c.rows(r, "chest_packet", code=0xa1, direction=terminal_dir, phase=8,
                      runId=run, keyVersion=v + 1, balance=0)
        frontiers[r] = (request[0][0], min(opened[0][0], ack[0][0], snap[0][0])) if all(
            (request, opened, ack, snap)) else (0, 0)
        c.need(0 < frontiers[r][0] < frontiers[r][1], r + ": missing request → Opened/Applied/Snapshot")
        if r == "client":
            c.need(bool(frontiers[r][1]) and 0 < first[0] < second[0] < frontiers[r][1],
                   "Client did not retry while first request was pending")
        revisions = {p["revision"] for _, p in opened if bounded(p.get("revision"))}
        c.need(len(revisions) == 1, r + ": missing or conflicting Opened revisions", len(revisions) > 1)
        _, final = ends[r]
        c.bind(r + " terminal", final, envId=env, txn=txn, runId=run, keyVersion=v + 1)
        if len(revisions) == 1:
            c.bind(r + " terminal", final, revision=next(iter(revisions)))
        rolls = final.get("lootRolls")
        c.need(bounded(rolls, 0), r + ": missing native DetermineContents counter")
        if r == "client":
            c.values("Client only replays", final, lootRolls=0)
        else:
            c.need(bounded(rolls), "Host positive control absent: expected at least one DetermineContents call")
    if bounded(ends["host"][1].get("revision")):
        c.bind("paired terminal revision", ends["client"][1], revision=ends["host"][1]["revision"])
    c.need(not c.rows("client", "chest_effect"), "Client ran an authoritative chest effect", True)
    for event in ("native_open", "key_commit"):
        rows = c.rows("host", "chest_effect", effect=event)
        c.need(len(rows) == 1, f"Host must perform one {event}, saw {len(rows)}", len(rows) > 1)
        for n, p in rows:
            c.bind(event, p, envId=env, txn=txn)
            c.need(frontiers["host"][0] > 0 and n > frontiers["host"][0], f"{event} lacks prior request")
            if event == "key_commit":
                c.values(event, p, balanceBefore=1, balanceAfter=0, versionBefore=v, versionAfter=v + 1)
    c.need(all(p.get("effect") in ("native_open", "key_commit") for _, p in c.rows("host", "chest_effect")),
           "Unknown authoritative chest effect")

import argparse
import json
from pathlib import Path
import stat

ROLES = ("host", "client")
EXIT = {"GREEN": 0, "RED": 1, "YELLOW": 2}
LEVELS = ("GREEN", "YELLOW", "RED")


def safe(path):
    if path.is_symlink() or (path.exists() and getattr(path.lstat(), "st_file_attributes", 0)
                             & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0)):
        raise ValueError("Unsafe link or reparse point: " + str(path))
    return path


def strict(pairs):
    row = dict(pairs)
    if len(row) != len(pairs):
        raise ValueError("Duplicate JSON keys")
    return row


def decode(line):
    def nonfinite(value):
        raise ValueError("Non-finite JSON value: " + value)
    return json.loads(line, object_pairs_hook=strict, parse_constant=nonfinite)


def issues():
    return {"RED": [], "YELLOW": []}


def check(out, truth, why, red=False):
    if not truth:
        entries = out["RED" if red else "YELLOW"]
        if why not in entries:
            entries.append(why)


def verdict(out):
    return "RED" if out["RED"] else "YELLOW" if out["YELLOW"] else "GREEN"


def bounded(n, low=1, high=0xffffffff):
    return type(n) is int and low <= n <= high


def equal(p, **fields):
    return all(type(p.get(k)) is type(v) and p[k] == v for k, v in fields.items())


class Case:
    def __init__(self, windows):
        self.windows = windows
        self.issues = issues()

    def need(self, valid, why, red=False):
        check(self.issues, valid, why, red)

    def rows(self, role, event, **fields):
        return [(n, p) for n, t, p in self.windows[role] if t == event and equal(p, **fields)]

    def one(self, role, event, **fields):
        rows = self.rows(role, event, **fields)
        self.need(len(rows) == 1, f"{role}: expected one {event} {fields}, got {len(rows)}")
        return rows[0] if rows else (0, {})

    def values(self, label, p, red=True, **expected):
        for k, v in expected.items():
            if type(p.get(k)) is not type(v):
                self.need(False, f"{label}: missing or malformed {k}")
            else:
                self.need(p[k] == v, f"{label}: {k} expected {v!r}, got {p[k]!r}", red)

    def bind(self, label, p, **identity):
        self.values(label, p, **identity)


def analyze(run, logs, launcher_exit=None, input_errors=()):
    overall = issues()
    for message in input_errors:
        check(overall, False, message)
    if not isinstance(run, dict):
        check(overall, False, "Invalid run manifest")
        run = {}
    if not isinstance(logs, dict):
        check(overall, False, "Invalid event log collection")
        logs = {}
    check(overall, run.get("scenario") == SCENARIO and launcher_exit in (None, 0)
          and not run.get("runnerError"), "Unverified launcher or wrong scenario")
    residual = run.get("residualEtgCount")
    check(overall, type(residual) is int and residual == 0, "Residual EtG count not zero or unverified",
          type(residual) is int and residual > 0)
    processes = run.get("roles")
    if not isinstance(processes, dict):
        check(overall, False, "Missing process states")
        processes = {}
    windows = {case: {role: [] for role in ROLES} for case in CASES}
    for role in ROLES:
        proc = processes.get(role)
        code = proc.get("exitCode") if isinstance(proc, dict) else None
        # The launcher uses -1 when no process exit was observed (e.g. a timeout).
        check(overall, type(code) is int and code == 0, f"{role}: exit code {code!r}",
              type(code) is int and code not in (-1, 0))
        active, opened, seq = None, [], 0
        ready = done = False
        stream = logs.get(role)
        if not isinstance(stream, (list, tuple)):
            check(overall, False, f"{role}: missing event log")
            stream = ()
        for row in stream:
            if not isinstance(row, dict):
                check(overall, False, f"{role}: invalid event object")
                continue
            n, t, p = row.get("seq"), row.get("type"), row.get("payload")
            if not bounded(n) or n <= seq or row.get("role") != role or not isinstance(t, str) or not isinstance(p, dict):
                check(overall, False, f"{role}: invalid event envelope")
                continue
            check(overall, n == seq + 1, f"{role}: sequence gap")
            seq = n
            if t == SCENARIO + "_probe_ready":
                check(overall, not ready and not opened and equal(p, ok=True), f"{role}: invalid probe readiness")
                ready = equal(p, ok=True)
            if t == "case_begin":
                case = p.get("caseId")
                if active is not None or not isinstance(case, str) or case not in windows or case in opened:
                    check(overall, False, f"{role}: overlapping or unexpected case at sequence {n}")
                    continue
                check(overall, not done and ready and len(opened) < len(CASES) and case == CASES[len(opened)],
                      f"{role}: wrong case order or unarmed probe")
                active = case
                opened.append(case)
            if t in EVENTS or t in ("case_begin", "case_end", "product_error"):
                if active is None or p.get("caseId") != active:
                    case = p.get("caseId")
                    explicit_failure = t == "product_error" or (t == "case_end" and p.get("status") == "error")
                    if isinstance(case, str) and case in windows and bounded(p.get("floor")) and explicit_failure:
                        check(overall, False, f"{role}: observed failure in {case} at sequence {n}", True)
                    check(overall, False, f"{role}: {t} outside its case at sequence {n}")
                    continue
                windows[active][role].append((n, t, p))
                if t == "case_end":
                    active = None
            if t in ("probe_overflow", "probe_drop", "probe_warn") or (t == "probe_hook_warn" and
                    str(p.get("hook", "")).startswith(HOOKS + ("event_queue", "flush_error"))):
                check(overall, False, f"{role}: dropped or untrusted probe evidence")
            if active and t in ("unity_error", "bepinex_error"):
                check(overall, False, f"{role}: unclassified runtime error in {active}")
            if t == "driver_milestone":
                if p.get("stage") in ("scenario_failed", "driver_error"):
                    check(overall, False, f"{role}: driver stopped or timed out")
                if p.get("stage") == "scenario_done":
                    check(overall, not done and active is None and p.get("detail") == SCENARIO,
                          f"{role}: invalid completion marker")
                    done = True
        check(overall, ready and done and active is None and tuple(opened) == CASES, f"{role}: incomplete case coverage")

    results = []
    for name, pair in windows.items():
        c = Case(pair)
        for role in ROLES:
            _, begin = c.one(role, "case_begin")
            _, end = c.one(role, "case_end")
            c.need(end.get("status") == "ok", f"{role}: {name} not completed", end.get("status") == "error")
            if bounded(begin.get("floor")):
                for _, t, p in pair[role]:
                    c.bind(f"{role} {t}", p, floor=begin["floor"])
            else:
                c.need(False, f"{role}: missing floor")
            c.need(not c.rows(role, "product_error"), f"{role}: observed product exception", True)
        _, h = c.one("host", "case_begin")
        _, g = c.one("client", "case_begin")
        if bounded(h.get("floor")) and bounded(g.get("floor")):
            c.bind("paired arena", g, floor=h["floor"])
        try:
            grade_case(c, name)
        except (ValueError, TypeError, KeyError, AttributeError, IndexError, OverflowError) as exc:
            # Keep violations found before incomplete or malformed case evidence.
            c.need(False, f"{name}: malformed case evidence ({type(exc).__name__})")
        results.append(dict(caseId=name, status=verdict(c.issues), issues=c.issues))
    status = max([verdict(overall)] + [r["status"] for r in results], key=LEVELS.index)
    return dict(scenario=SCENARIO, status=status, issues=overall, cases=results)


def read_archive(root, launcher_exit=None):
    input_errors, logs, run = [], {}, {}
    try:
        for p in reversed([root, *root.parents]):
            safe(p)
    except (OSError, ValueError) as exc:
        return analyze(run, logs, launcher_exit, [str(exc)])
    try:
        run = decode(safe(root / "run.json").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as exc:
        input_errors.append(f"Manifest not readable: {exc}")
    # Read independently: a bad row/file cannot erase another stream or run.json.
    for role in ROLES:
        logs[role] = []
        try:
            with safe(root / (role + ".events.ndjson")).open("rb") as f:
                for n, raw in enumerate(f, 1):
                    try:
                        logs[role].append(decode(raw.decode("utf-8-sig" if n == 1 else "utf-8")))
                    except (ValueError, TypeError, RecursionError):
                        input_errors.append(f"{role}: invalid NDJSON at line {n}")
        except (OSError, ValueError) as exc:
            input_errors.append(f"{role}: event log not readable: {exc}")
    return analyze(run, logs, launcher_exit, input_errors)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--run-dir", required=True, type=Path)
    ap.add_argument("--launcher-exit", type=int)
    args = ap.parse_args()
    root = args.run_dir.absolute()
    if ".." in root.parts:
        ap.error("--run-dir cannot contain parent traversal")
    result = read_archive(root, args.launcher_exit)
    heading = f"# {SCENARIO}: {result['status']}"
    lines = [heading, "", "GREEN=0 full proof; RED=1 observed violation; YELLOW=2 incomplete evidence."]
    for section in [result, *result["cases"]]:
        if "caseId" in section:
            lines += ["", f"## {section['caseId']}: {section['status']}"]
        for severity, entries in section["issues"].items():
            lines += [f"- {severity}: {msg}" for msg in entries]
    try:
        for p in reversed([root, *root.parents]):
            safe(p)
        summary = safe(root / (SCENARIO + "_summary.json"))
        report = safe(root / (SCENARIO + "_report.md"))
        summary.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        report.write_text("\n".join(lines) + "\n", encoding="utf-8")
    except (OSError, ValueError) as exc:
        print("Cannot publish report:", exc)
        return 1 if result["status"] == "RED" else 2
    print(heading)
    return EXIT[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
