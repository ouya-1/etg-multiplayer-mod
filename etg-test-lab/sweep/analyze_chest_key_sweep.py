"""Shared-key C_Chest or native D_Chest Wood Mimic acceptance. The fields below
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

--mimic-wood replaces the C case with chest_mimic_wood_case. The locked D fixture
has ordinary=false, mimic=true, mimicGuid and a role-local sourceObjectId.
chest_mimic_terminal.status=12 is observed independently on Host and Client;
both status-12 packet directions and post-retirement source observations are required.
Ordinary C requires actual closed and terminal frames plus >=3 seconds of continuous
post-open observations. A native reconnect is checked whenever seen; use
--require-reconnect to make its absence block the run. No silent packet replay.
chest_mimic_retired must follow conversion on the same local actor and paired wire.
Other catalog Mimics do not have a Driver contract here. A normal locked-chest
key debit or direct enemy spawn is not evidence of their native conversion.
"""
import uuid

SCENARIO = "chest_key_sweep"
CASES = ("chest_key_case",)
WOOD_CASE = "chest_mimic_wood_case"
WOOD_GUID = "2ebf8ef6728648089babb507dec4edb7"
MIMIC_VARIANTS = ("wood", "black", "green", "rat", "silver", "red", "pedestal")
ACTIONS = ("chest_interact", "chest_packet", "chest_effect")
EVENTS = ("chest_fixture", *ACTIONS, "chest_terminal", "chest_mimic_terminal", "chest_mimic_retired",
          "chest_visual", "chest_source_retired")
HOOKS = ("chest", "shared_key")


def run_id(value):
    try:
        parsed = uuid.UUID(value)
        return parsed.int != 0 and str(parsed) == value
    except (ValueError, TypeError, AttributeError):
        return False


def grade_wood(c, role, fixture, terminal_seq, final):
    c.values(role + " D fixture", fixture, red=False, mimic=True, mimicGuid=WOOD_GUID)
    # Unity instance IDs are signed and local to each process, unlike the paired wire.
    source, actor = fixture.get("sourceObjectId"), final.get("objectId")
    for label, value in (("sourceObjectId", source), ("objectId", actor)):
        c.need(bounded(value, -0x80000000, 0x7fffffff) and value != 0, f"{role}: invalid {label}")
    if bounded(source, -0x80000000, 0x7fffffff) and source != 0:
        c.bind(role + " converted source", final, sourceObjectId=source)
        c.need(actor != source, role + ": actor is the source chest", True)
    c.need(bounded(final.get("epoch")) and bounded(final.get("revision"))
           and bounded(final.get("wireId"), 0, 0xffff), role + ": invalid Mimic epoch/revision/wire")
    expected = 1 if role == "host" else 0
    c.values(role + " Mimic conversion", final, status=12, guid=WOOD_GUID, linked=True, roomActors=1,
             sourceDestroyed=True, cellsReleased=True, nativeSpawns=expected, lootRolls=expected)

    nr, retired = c.one(role, "chest_mimic_retired")
    c.need(0 < terminal_seq < nr, role + ": Mimic retirement after conversion unproven")
    fields = ("envId", "txn", "runId", "epoch", "revision", "wireId", "guid", "objectId")
    c.need(all(k in final and final[k] is not None for k in fields),
           role + ": cannot correlate retirement without complete terminal identity")
    c.bind(role + " retired Mimic", retired, **{k: final[k] for k in fields if final.get(k) is not None})
    c.values(role + " Mimic retirement", retired, objectDestroyed=True, unregistered=True, wireRetired=True)


def local_id(value):
    return bounded(value, -0x80000000, 0x7fffffff) and value != 0


def visual_interval(c, role, samples):
    """Dwell is local elapsed time, not a cross-endpoint timestamp heuristic."""
    c.need(len(samples) >= 12, role + ": inadequate coverage of 3 s breathing cycle")
    if not samples:
        return
    for key in ("gameMs", "wallMs", "frame"):
        values = [p.get(key) for _, p in samples]
        if not all(bounded(v, 0, 0x7fffffffffffffff) for v in values):
            c.need(False, f"{role}: missing {key} timeline")
            continue
        steps = [b - a for a, b in zip(values, values[1:])]
        c.need(all(d > 0 for d in steps), f"{role}: duplicate or regressing {key}")
        if key != "frame":
            c.need(values[-1] - values[0] >= 3000 and all(d <= 350 for d in steps),
                   f"{role}: {key} missing continuous >=3 s visual observation")


def grade_visual(c, role, fixture_seq, fixture, terminal_seq, terminal, require_reconnect):
    frames = c.rows(role, "chest_visual")
    start, closed = c.one(role, "chest_visual", phase="fixture")
    end, final = c.one(role, "chest_visual", phase="final")
    samples = c.rows(role, "chest_visual", phase="sample")
    visual_interval(c, role, samples)
    c.need(fixture_seq < start < terminal_seq < end, role + ": misordered chest visual boundaries")
    c.need(all(start < n < terminal_seq for n, _ in samples), role + ": visual samples outside transaction")
    oid, major, epoch = (closed.get(k) for k in ("objectId", "majorId", "epoch"))
    c.need(local_id(oid) and bounded(major) and bounded(epoch), role + ": missing local chest/major/epoch identity")
    c.values(role + " closed fixture", closed, red=False, isOpen=False, pickedUp=False, isBroken=False,
             majorDestroyed=False, registered=True, locked=True, lockVisible=True, reconnects=0)
    c.need(type(closed.get("fuse")) is bool, role + ": no initial fuse observation")
    c.need(bounded(closed.get("spriteId"), 0) and local_id(closed.get("collectionId")),
           role + ": missing closed frame")
    restores, broken, last_time = 0, False, -1
    for n, p in frames:
        phase = p.get("phase")
        title = f"{role} chest {phase}"
        c.need(phase in ("fixture", "sample", "final", "reconnect") and start <= n <= end,
               role + ": invalid visual event")
        for k, value in (("envId", fixture.get("envId")), ("runId", fixture.get("runId")),
                         ("objectId", oid), ("majorId", major), ("epoch", epoch)):
            if value is not None:
                c.bind(title, p, **{k: value})
        c.values(title, p, missing=False, hasMajor=True, visible=True, sameRoom=True)
        c.need("majorRevision" in p and (p["majorRevision"] is None or bounded(p["majorRevision"], 0)),
               title + ": missing major ledger observation")
        for k in ("collection", "expectedClip", "expectedCollection"):
            c.need(isinstance(p.get(k), str) and bool(p[k].strip()), title + ": missing " + k)
        for k in ("spriteId", "expectedSpriteId", "expectedFrame"):
            c.need(bounded(p.get(k), 0), title + ": invalid " + k)
        for k in ("collectionId", "expectedCollectionId"):
            c.need(local_id(p.get(k)), title + ": invalid " + k)
        if phase == "fixture":
            continue
        if phase == "reconnect":
            restores += 1
            c.need(role == "client", title + ": recovery on authority", True)
            c.values(title, p, applied=True, restoreOpen=True)
        c.values(title, p, reconnects=restores, pickedUp=True, locked=False, lockVisible=False,
                 registered=False, fuse=False, mimic=False)
        for k in ("isOpen", "isBroken", "majorDestroyed", "playing"):
            c.need(type(p.get(k)) is bool, title + ": missing " + k)
        if p.get("majorDestroyed") is True or p.get("isBroken") is True:
            broken = True  # a later Opened must never resurrect the sprite
        c.values(title, p, isBroken=broken, collision=not broken)
        if broken:
            c.need(p.get("expectedClip") != closed.get("expectedClip"), title + ": break reused open clip", True)
            if p.get("majorDestroyed") is True:
                c.need(bounded(p.get("majorRevision")), title + ": unversioned destruction")
        else:
            c.values(title, p, isOpen=True, majorDestroyed=False, status=3)
            if bounded(terminal.get("revision")):
                c.bind(title, p, revision=terminal["revision"])
            for k in ("expectedClip", "expectedCollection", "expectedCollectionId", "expectedSpriteId", "expectedFrame"):
                if closed.get(k) is not None:
                    c.bind(title, p, **{k: closed[k]})
        if p.get("isOpen") is True and bounded(closed.get("spriteId"), 0):
            # Never accept logic flags, an animator cursor or a self-consistent but
            # stale "expected" clip in place of a changed actual sprite.
            c.need(not (p.get("spriteId") == closed["spriteId"] and
                        (p.get("collectionId") == closed.get("collectionId")
                         or p.get("collection") == closed.get("collection"))),
                   title + ": logically open but still displaying the closed frame", True)
        for actual, wanted in (("spriteId", "expectedSpriteId"), ("collection", "expectedCollection"),
                               ("collectionId", "expectedCollectionId"), ("displayedFrame", "expectedFrame")):
            expected = p.get(wanted)
            if ((isinstance(expected, str) and expected) or bounded(expected, 0)
                    or (wanted == "expectedCollectionId" and local_id(expected))):
                c.values(title, p, **{actual: expected})
        # A stopped static replay can legitimately have no current animation.
        # Its displayedFrame was derived from the real atlas and authored target.
        c.need("clip" in p and (p["clip"] is None or isinstance(p["clip"], str))
               and bounded(p.get("animatorFrame"), -1), title + ": animator not observed")
        if p.get("playing") is True and isinstance(p.get("expectedClip"), str):
            c.values(title, p, clip=p["expectedClip"])
            if bounded(p.get("expectedFrame"), 0):
                c.values(title, p, animatorFrame=p["expectedFrame"])
        if bounded(p.get("gameMs"), 0):
            c.need(p["gameMs"] >= last_time, title + ": stale final sample")
            last_time = p["gameMs"]
    if role == "client" and require_reconnect:
        c.need(restores > 0, "client: no native reconnect callback for this chest")
    for n, _ in c.rows(role, "chest_visual", phase="reconnect"):
        visual_interval(c, role + " after reconnect", [(i, p) for i, p in samples if i > n])
    return final


def grade_retired_source(c, role, fixture, terminal):
    rows = c.rows(role, "chest_source_retired")
    visual_interval(c, role, rows)
    retired, _ = c.one(role, "chest_mimic_retired")
    for seq, p in rows:
        c.need(seq > retired, role + ": source not observed after Mimic retirement")
        c.values(role + " Mimic source", p, sourceDestroyed=True, registered=False,
                 lootRolls=1 if role == "host" else 0)
        for k, value in (("envId", fixture.get("envId")), ("objectId", fixture.get("sourceObjectId")),
                         ("epoch", terminal.get("epoch")), ("runId", fixture.get("runId"))):
            if value is not None:
                c.bind(role + " Mimic source", p, **{k: value})


def grade_case(c, name, require_reconnect=False):
    wood = name == WOOD_CASE
    fixtures = {}
    ends, views = {}, {}
    for r in ROLES:
        ns, p = c.one(r, "chest_fixture")
        ne, q = c.one(r, "chest_mimic_terminal" if wood else "chest_terminal")
        fixtures[r], ends[r] = (ns, p), (ne, q)
        c.need(0 < ns < ne, f"{r}: fixture/terminal order unproven")
        c.values(r + " chest fixture", p, red=False, quality="D" if wood else "C", ordinary=not wood,
                 locked=True, visibleLock=True, infiniteKeys=False, isOpen=False, pickedUp=False, registered=True, balance=1)
        c.values(r + " chest terminal", q, registered=False, balance=0, pendingEscrow=0)
        if wood:
            c.need(not c.rows(r, "chest_terminal"), r + ": ordinary open in Mimic case", True)
            grade_wood(c, r, p, ne, q)
            grade_retired_source(c, r, p, q)
            c.need(not c.rows(r, "chest_visual"), r + ": a transformed source must not be treated as debris")
        else:
            c.need(not c.rows(r, "chest_mimic_terminal") and not c.rows(r, "chest_mimic_retired"),
                   r + ": Mimic events in ordinary case")
            c.values(r + " chest terminal", q, isOpen=True, pickedUp=True)
            c.need(not c.rows(r, "chest_source_retired"), r + ": unexpected source disappearance", True)
            views[r] = grade_visual(c, r, ns, p, ne, q, require_reconnect)
        for n, t, payload in c.windows[r]:
            if t in ACTIONS:
                c.need(ns < n < ne, f"{r}: {t} not inside fixture/terminal window")
    if not wood:
        for k in ("epoch", "majorId", "isBroken", "majorDestroyed", "expectedClip", "collection", "spriteId"):
            if views["host"].get(k) is not None:
                c.bind("paired final frame", views["client"], **{k: views["host"][k]})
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
    state_status, state_name = (12, "Mimic") if wood else (3, "Opened")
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
            elif equal(p, code=0x7d, status=state_status):
                c.bind(r + " " + state_name, p, direction=terminal_dir, kind=5)
                c.need(bounded(p.get("revision")), f"{r}: invalid {state_name} revision")
            elif wood and equal(p, code=0x7d, status=3):
                c.need(False, r + ": Mimic published as Opened", True)
            elif equal(p, code=0xa1):
                c.bind(r + " snapshot", p, direction=terminal_dir, phase=8, runId=run)
                if bounded(p.get("keyVersion"), 0) and p["keyVersion"] >= v:
                    c.values(r + " key snapshot", p, keyVersion=v if p["keyVersion"] == v else v + 1,
                             balance=1 if p["keyVersion"] == v else 0)
            else:
                c.need(False, r + ": invalid keyed chest packet observation")
        request = c.rows(r, "chest_packet", code=0x7d, status=4, direction=request_dir,
                         txn=txn, envId=env, kind=5, paidKey=True, slot=slot, binding=bind)
        state = c.rows(r, "chest_packet", code=0x7d, status=state_status, direction=terminal_dir, envId=env, kind=5)
        ack = c.rows(r, "chest_packet", code=0x85, direction=terminal_dir, status=1, txn=txn, resolvedId=env)
        snap = c.rows(r, "chest_packet", code=0xa1, direction=terminal_dir, phase=8,
                      runId=run, keyVersion=v + 1, balance=0)
        if not wood and state:
            c.need(all(n > state[0][0] for n, _ in c.rows(r, "chest_visual", phase="sample")),
                   r + ": terminal art observations must follow the Opened packet")
        replies = (state, ack, snap)
        frontiers[r] = (request[0][0], min(rows[0][0] for rows in replies)) if request and all(replies) else (0, 0)
        c.need(0 < frontiers[r][0] < frontiers[r][1], f"{r}: missing request → {state_name}/Applied/Snapshot")
        if r == "client":
            c.need(bool(frontiers[r][1]) and 0 < first[0] < second[0] < frontiers[r][1],
                   "Client did not retry while first request was pending")
        revisions = {p["revision"] for _, p in state if bounded(p.get("revision"))}
        c.need(len(revisions) == 1, f"{r}: missing or conflicting {state_name} revisions", len(revisions) > 1)
        _, final = ends[r]
        c.bind(r + " terminal", final, envId=env, txn=txn, runId=run, keyVersion=v + 1)
        if len(revisions) == 1:
            c.bind(r + " terminal", final, revision=next(iter(revisions)))
        if wood:
            continue  # grade_wood requires exactly one host roll, zero client rolls.
        rolls = final.get("lootRolls")
        c.need(bounded(rolls, 0), r + ": missing native DetermineContents counter")
        if r == "client":
            c.values("Client only replays", final, lootRolls=0)
        else:
            c.values("Host must roll DetermineContents exactly once", final, lootRolls=1)
    host_final, client_final = ends["host"][1], ends["client"][1]
    for field in (("revision", "epoch", "wireId") if wood else ("revision",)):
        if type(host_final.get(field)) is int:
            c.bind("paired terminal " + field, client_final, **{field: host_final[field]})
    c.need(not c.rows("client", "chest_effect"), "Client ran an authoritative chest effect", True)
    for event in ("native_open", "key_commit"):
        rows = c.rows("host", "chest_effect", effect=event)
        # The Open postfix only reports IsOpen/pickedUp. A conversion instead
        # proves its native effect through the source-linked spawn.
        if wood and event == "native_open" and not rows:
            continue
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


def analyze(run, logs, launcher_exit=None, input_errors=(), *, mimic_wood=False, require_reconnect=False):
    cases = (WOOD_CASE,) if mimic_wood else CASES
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
    windows = {case: {role: [] for role in ROLES} for case in cases}
    for role in ROLES:
        proc = processes.get(role)
        code = proc.get("exitCode") if isinstance(proc, dict) else None
        # The launcher uses -1 when no process exit was observed (e.g. a timeout).
        check(overall, type(code) is int and code == 0, f"{role}: exit code {code!r}",
              type(code) is int and code not in (-1, 0))
        active, opened, seq = None, [], 0
        ready = visual_ready = done = False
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
            if t == "chest_visual_ready":
                check(overall, not visual_ready and not opened and equal(p, ok=True, reconnectHook=True),
                      f"{role}: invalid visual capability")
                visual_ready = equal(p, ok=True, reconnectHook=True)
            if t == SCENARIO + "_probe_ready":
                check(overall, not ready and not opened and equal(p, ok=True), f"{role}: invalid probe readiness")
                ready = equal(p, ok=True)
            if t == "case_begin":
                case = p.get("caseId")
                if active is not None or not isinstance(case, str) or case not in windows or case in opened:
                    check(overall, False, f"{role}: overlapping or unexpected case at sequence {n}")
                    continue
                check(overall, not done and ready and visual_ready and len(opened) < len(cases) and case == cases[len(opened)],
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
        check(overall, ready and done and active is None and tuple(opened) == cases, f"{role}: incomplete case coverage")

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
            grade_case(c, name, require_reconnect)
        except (ValueError, TypeError, KeyError, AttributeError, IndexError, OverflowError) as exc:
            # Keep violations found before incomplete or malformed case evidence.
            c.need(False, f"{name}: malformed case evidence ({type(exc).__name__})")
        coverage = {"nativeReconnect": bool(c.rows("client", "chest_visual", phase="reconnect")),
                    "brokenObserved": any(p.get("isBroken") is True for r in ROLES for _, p in c.rows(r, "chest_visual")),
                    "litFuseObserved": any(p.get("fuse") is True for r in ROLES for _, p in c.rows(r, "chest_visual"))}
        results.append(dict(caseId=name, status=verdict(c.issues), issues=c.issues, observed=coverage))
    status = max([verdict(overall)] + [r["status"] for r in results], key=LEVELS.index)
    return dict(scenario=SCENARIO, status=status, issues=overall, cases=results)


def read_archive(root, launcher_exit=None, *, mimic_wood=False, require_reconnect=False):
    input_errors, logs, run = [], {}, {}
    try:
        for p in reversed([root, *root.parents]):
            safe(p)
    except (OSError, ValueError) as exc:
        return analyze(run, logs, launcher_exit, [str(exc)], mimic_wood=mimic_wood, require_reconnect=require_reconnect)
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
    return analyze(run, logs, launcher_exit, input_errors, mimic_wood=mimic_wood, require_reconnect=require_reconnect)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--run-dir", required=True, type=Path)
    ap.add_argument("--launcher-exit", type=int)
    ap.add_argument("--require-reconnect", action="store_true", help="Require a native same-instance client restore.")
    mimic = ap.add_mutually_exclusive_group()
    mimic.add_argument("--mimic-wood", action="store_true", help="Require the D-chest Wood Mimic case instead of C.")
    mimic.add_argument("--mimic-variant", choices=MIMIC_VARIANTS,
                       help="Only wood can be graded; other variants return YELLOW without reading or writing the archive.")
    args = ap.parse_args()
    if args.mimic_variant not in (None, "wood"):
        print(f"YELLOW: no native Driver/analyzer fixture for {args.mimic_variant} Mimic.")
        return 2
    wood = args.mimic_wood or args.mimic_variant == "wood"
    root = args.run_dir.absolute()
    if ".." in root.parts:
        ap.error("--run-dir cannot contain parent traversal")
    if wood and args.require_reconnect:
        ap.error("Wood Mimic must retire, not restore, its source")
    result = read_archive(root, args.launcher_exit, mimic_wood=wood, require_reconnect=args.require_reconnect)
    heading = f"# {SCENARIO}: {result['status']}"
    lines = [heading, "", "GREEN=0 full proof; RED=1 observed violation; YELLOW=2 incomplete evidence."]
    if wood:
        lines += ["", "Status 12: require both packets and continuous source retirement, not debris."]
    else:
        lines += ["", "Renderer observations, not pixels. Unobserved branches are not accepted.",
                  json.dumps(result["cases"][0]["observed"], sort_keys=True)]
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
