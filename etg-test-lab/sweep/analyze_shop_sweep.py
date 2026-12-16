#!/usr/bin/env python3
"""Grade the two independent shop shelves, not just the driver's exit status.

Driver contract: shop_case_start, shop_snapshot (before/after; Flynt adds
rejected/funded), shop_case_end. The harness buys as client. Both roles use
real registered shelves, but only the buyer can receive or sell out its item.
The probe independently samples the wallet/armor and mirror next to every
snapshot, records the native calls and ties client orders to host ledger effects.
Flynt's explicit 0 -> 1 fixture grant is not a purchase. An unfunded rejection
does not prove rollback of an already-issued reservation.
"""
import argparse
import json
import math
from pathlib import Path
import re
import stat
import uuid

SCENARIO = "shop_sweep"
CASES = ("shop_insuff_shells", "shop_buy_dedup", "shop_key_buy", "shop_flynt_keypay")
ROLES = ("host", "client")
EXIT = {"GREEN": 0, "RED": 1, "YELLOW": 2}
NATIVE = ("shop_interact", "shop_purchase_observed", "shop_key_pool", "shop_wallet",
          "shop_order", "shop_ledger")
MAX = 2**63 - 1


def roster(text):
    names = tuple(s.strip() for s in text.split(","))
    if not names or len(set(names)) != len(names) or any(s not in CASES for s in names):
        raise argparse.ArgumentTypeError("Use distinct shop case IDs: " + ",".join(CASES))
    return tuple(s for s in CASES if s in names)


def safe(path):
    if path.is_symlink() or (path.exists() and getattr(path.lstat(), "st_file_attributes", 0)
                             & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0)):
        raise ValueError("Link or reparse point: " + str(path))
    return path


def decode(line):
    def unique(pairs):
        value = dict(pairs)
        if len(value) != len(pairs):
            raise ValueError("duplicate JSON key")
        return value

    def finite(value):
        if not math.isfinite(float(value)):
            raise ValueError("non-finite JSON number")
        return float(value)

    return json.loads(line, object_pairs_hook=unique, parse_float=finite, parse_constant=finite)


def integer(n, low=0, high=MAX):
    return type(n) is int and low <= n <= high


def guid(value, compact=False):
    if not isinstance(value, str):
        return False
    try:
        parsed = uuid.UUID(value)
        return parsed.int != 0 and value == (parsed.hex if compact else str(parsed))
    except ValueError:
        return False


def startup_noise(row, early, done):
    p = row["payload"]
    msg, stack = p.get("message"), p.get("stack", "")
    if not isinstance(msg, str) or not isinstance(stack, str) or p.get("level", "Error") != "Error":
        return False
    if re.search(r"EtgLabDriver\.Shop|RuntimeDiffProbe\.Shop|ShopItemController|BaseShopController|SharedKey", stack):
        return False
    msg = msg.strip()
    if done:
        return msg == "DELETING CURRENT MID GAME SAVE"
    if not early:
        return False
    if msg in ("DOING STARTUP SEED DATA", "Not able to determine the direction of a wall mimic!") \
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
        r"but was x86 architecture\. You must recompile your plugin for x64 architecture\.", msg))


class Checks:
    def __init__(self):
        self.issues = {"RED": [], "YELLOW": []}

    @property
    def status(self):
        return "RED" if self.issues["RED"] else "YELLOW" if self.issues["YELLOW"] else "GREEN"

    def need(self, ok, reason, red=False):
        if not ok:
            messages = self.issues["RED" if red else "YELLOW"]
            if reason not in messages:
                messages.append(reason)

    def fields(self, label, p, **expected):
        for key, value in expected.items():
            if type(p.get(key)) is not type(value):
                self.need(False, f"{label}: missing or malformed {key}")
            elif p[key] != value:
                self.need(False, f"{label}: {key}={p[key]!r}, expected {value!r}", True)


def collect(role, stream, run, lab_run, windows, checks, ignored):
    if not isinstance(stream, (list, tuple)):
        checks.need(False, role + ": missing stream")
        return
    active, seq, opened, ready, milestones = None, 0, [], [], []
    setup, arena = {}, None
    order = ["driver_started", "lobby_synced", "floor1_loaded", "scenario_done"]
    for row in stream:
        if not isinstance(row, dict) or row.get("role") != role or not integer(row.get("seq"), 1) or not (
                isinstance(row.get("type"), str) and isinstance(row.get("payload"), dict)):
            checks.need(False, role + ": malformed event envelope")
            continue
        n, tag, p = row["seq"], row["type"], row["payload"]
        label = f"{role} seq={n} {tag}"
        checks.need(n == seq + 1, label + ": non-contiguous sequence")
        seq = n
        done = "scenario_done" in milestones
        if tag in ("unity_error", "bepinex_error"):
            if run.get("mode") == "headless" and startup_noise(row, not opened, done):
                ignored.append({"seq": n, "message": p["message"]})
            else:
                checks.need(False, label + ": " + str(p.get("message", ""))[:240], True)
        if tag in ("product_error", "driver_error", "scenario_failed"):
            checks.need(False, label + ": runtime failure", True)
        if tag in ("probe_drop", "probe_overflow", "probe_warn", "probe_hook_warn", "npc_incomplete"):
            checks.need(False, label + ": unreliable evidence: " + str(p.get("hook", "")))
        if tag in ("probe_awake", "shop_sweep_probe_ready"):
            checks.need(not opened and not done, label + ": late probe")
            ready.append(tag)
            if tag != "probe_awake":
                checks.need(p.get("ok") is True and guid(p.get("labRun"), True) and p["labRun"] == lab_run,
                            label + ": probe unarmed or unrelated lab run")
            continue
        if tag == "driver_milestone":
            stage = p.get("stage")
            if stage in ("driver_error", "scenario_failed", "timeout"):
                checks.need(False, label + ": " + str(p.get("detail", stage))[:240], True)
            if stage in order:
                milestones.append(stage)
                if stage == "lobby_synced":
                    checks.need(p.get("detail") == "memberMask=3 foyerMask=3", label + ": not a duo")
                elif stage == "floor1_loaded":
                    checks.need(p.get("detail") == "CASTLEGEON seed=" + str(run.get("seed")), label + ": seed mismatch")
                else:
                    checks.need(p.get("detail") == SCENARIO, label + ": wrong scenario")
                if stage == "scenario_done":
                    checks.need(active is None and opened == list(windows), label + ": premature completion")
            continue
        if not tag.startswith("shop_"):
            if tag in ("case_begin", "case_end"):
                checks.need(False, label + ": unexpected case boundary")
            continue
        checks.need(not done and row.get("floor") == 1 and integer(row.get("floor")), label + ": late or wrong floor")
        if tag == "shop_fixture_key":
            stage = p.get("stage")
            allowed = role == "host" and (
                (stage == "flynt-zero" and active is None and CASES[3] in windows and CASES[3] not in opened)
                or (stage in ("restore", "restore-finally") and active is None and opened == list(windows))
                or (stage == "flynt-grant" and active == CASES[3]))
            checks.need(allowed and integer(p.get("before"), 0, 3) and integer(p.get("after"), 0, 3)
                        and integer(p.get("sharedKeyVersion"), 1), label + ": misplaced or invalid fixture grant")
            if active is None:
                if isinstance(stage, str):
                    checks.need(stage not in setup, label + ": repeated fixture transaction")
                    setup[stage] = p
                continue
        elif tag == "shop_case_start":
            name = p.get("caseId")
            if active is not None or not isinstance(name, str) or name not in windows or name in opened:
                checks.need(False, label + ": overlapping, duplicate or unexpected case")
                continue
            checks.need(milestones == order[:3] and ready == ["probe_awake", "shop_sweep_probe_ready"],
                        label + ": no handshake or probe")
            if arena is None:
                arena = row.get("room")
            checks.need(isinstance(arena, str) and bool(arena.strip()) and row.get("room") == arena,
                        label + ": missing/changed native room")
            active = name
            opened.append(name)
        elif tag not in NATIVE + ("shop_snapshot", "shop_case_end"):
            checks.need(False, label + ": unknown shop event")
        if tag in ("shop_snapshot", "shop_case_end"):
            checks.need(row.get("room") == arena, label + ": driver left the fixture room")
        if tag == "shop_case_end" and p.get("status") in ("failed", "error"):
            checks.need(False, label + ": " + str(p.get("detail", "failed"))[:240], True)
        if active is None or (tag != "shop_fixture_key" and p.get("caseId") != active):
            checks.need(False, label + ": event outside its case")
            continue
        windows[active][role].append((n, tag, p))
        if tag == "shop_case_end":
            active = None
    if not opened and milestones[:3] == order[:3] and ready == ["probe_awake", "shop_sweep_probe_ready"]:
        checks.need(False, role + ": F1 and probe ready, but no shop_case_start; fixture outcome was not emitted")
    checks.need(milestones == order and active is None and opened == list(windows),
                role + ": missing/reordered milestones, unclosed case or incomplete coverage")
    # Only two fixture adjustments are possible outside a case. Do not count
    # either as a shop effect, or accept a discontinuous wallet between cases.
    if role == "host":
        initial = previous = None
        for name, pair in windows.items():
            for _, tag, p in pair[role]:
                if tag != "shop_key_pool" or p.get("stage") not in ("before", "after"):
                    continue
                state = p.get("balance"), p.get("keyVersion")
                if not all(integer(x) for x in state):
                    continue
                if initial is None:
                    initial = state[0]
                if p["stage"] == "before" and previous:
                    if name == CASES[3] and previous[0] != 0:
                        checks.fields("Flynt setup", setup.get("flynt-zero", {}), before=previous[0],
                                      after=0, sharedKeyVersion=previous[1] + 1)
                        previous = (0, previous[1] + 1)
                    checks.need(state == previous, name + ": unexplained key balance/version change", True)
                previous = state
        if "flynt-zero" in setup:
            seed = setup["flynt-zero"]
            checks.need(integer(seed.get("before"), 1, 3) and seed.get("after") == 0, "Invalid Flynt reset")
            if list(windows) == [CASES[3]]:
                initial = seed.get("before")
        if previous and initial != previous[0]:
            checks.fields("Key restoration", setup.get("restore", {}), before=previous[0],
                          after=initial, sharedKeyVersion=previous[1] + 1)
        else:
            checks.need("restore" not in setup, "Unexplained key restoration")
        checks.need("restore-finally" not in setup, "Recovery in finally, not normal paired cleanup")
    return arena


def grade(name, pair, c):
    index = CASES.index(name)
    poor, dedup, key, flynt = (index == i for i in range(4))
    item, price, cash = 67 if key else 120, 1 if flynt else 25, (10, 25, 25, 0)[index]
    stages = ["before", "rejected", "funded", "after"] if flynt else ["before", "after"]
    counts = (1, 2, 1, 3)
    identity = {}

    def rows(role, tag, count=None):
        found = [(n, p) for n, t, p in pair[role] if tag == t]
        if count is not None:
            c.need(len(found) == count, f"{role}: {tag} expected {count}, got {len(found)}", len(found) > count)
        return found

    snapshots, pools, positions, participants = {}, {}, {}, {}
    for role in ROLES:
        starts, ends = rows(role, "shop_case_start", 1), rows(role, "shop_case_end", 1)
        if starts:
            p = starts[0][1]
            c.fields(role + " fixture", p, buyer="client", floor=1, pickupObjectId=item, price=price)
            c.need(integer(p.get("shopId"), 1, 2**31-1), role + ": unbound shop")
            if role == "host":
                identity["shopId"] = p.get("shopId")
            else:
                c.fields(role + " fixture", p, **identity)
        if ends:
            p = ends[0][1]
            c.need(p.get("status") == "ok", f"{role}: {p.get('status')}: {str(p.get('detail', ''))[:180]}",
                   p.get("status") in ("failed", "error"))
        snapshots[role] = rows(role, "shop_snapshot", len(stages))
        pools[role] = rows(role, "shop_key_pool", len(stages) + (2 if flynt else int(key)))
        positions[role] = {p["stage"]: n for n, p in snapshots[role] if isinstance(p.get("stage"), str)}
        expected = (["before", "rejected", "changed", "funded", "changed", "after"] if flynt else
                    ["before", "changed", "after"] if key else stages)
        c.need([p.get("stage") for _, p in snapshots[role]] == stages, role + ": missing/reordered snapshots")
        c.need([p.get("stage") for _, p in pools[role]] == expected, role + ": missing/reordered pool evidence")
        for n, t, p in pair[role]:
            if t in NATIVE and not (t == "shop_key_pool" and p.get("stage") in ("before", "after")):
                c.need(positions[role].get("before", MAX) < n < positions[role].get("after", 0),
                       role + ": native effect outside snapshot boundaries")
        before_pool = next((p for _, p in pools[role] if p.get("stage") == "before"), {})
        participants[role] = before_pool.get("participantId")
        c.need(guid(participants.get(role)), role + ": missing participant identity")
    # Independent violations remain visible even if another stream lost its
    # baseline or a boundary. Neither host nor nonpurchasing case may transact.
    for tag in ("shop_order", "shop_interact", "shop_purchase_observed"):
        rows("host", tag, 0)
    rows("client", "shop_ledger", 0)
    attempts = rows("client", "shop_interact", counts[index])
    receipts = rows("client", "shop_purchase_observed", int(not poor))
    orders = rows("client", "shop_order", 2 if flynt else int(key))
    ledger = rows("host", "shop_ledger", 3 if flynt else int(key))
    if not all(snapshots[r] and pools[r] for r in ROLES):
        return identity
    first = next((p for _, p in pools["host"] if p.get("stage") == "before"), {})
    balance, version, run = first.get("balance"), first.get("keyVersion"), first.get("runId")
    if not (integer(balance, 0, 3) and integer(version, 0, MAX - 2) and guid(run)
            and integer(identity.get("shopId"), 1) and all(guid(participants.get(r)) for r in ROLES)):
        c.need(False, "Invalid initial key state or identity")
        return identity
    buyer = participants["client"]
    c.need(buyer != participants["host"], "Buyer and observer have the same identity")
    identity.update(runId=run, buyerId=buyer, hostId=participants["host"])
    if flynt:
        c.fields("Flynt precondition", first, balance=0)
    wallets = {}
    for role in ROLES:
        client = role == "client"
        for _, tag, p in pair[role]:
            if tag in NATIVE:
                c.fields(role + " " + tag, p, floor=1, runId=run)
        boundaries = {p["stage"]: (n, p) for n, p in pools[role] if p.get("stage") in stages}
        driver_stages = {p["stage"]: (n, p) for n, p in snapshots[role] if p.get("stage") in stages}
        armor = boundaries["before"][1].get("armor") if "before" in boundaries else None
        if type(armor) not in (float, int) or not 0 <= armor <= 100:
            c.need(False, role + ": invalid starting armor")
            armor = 0
        prev = 0
        for stage in stages:
            # ShopBoundary writes the probe pool immediately before EmitEvent
            # appends the Driver snapshot. Join by the real phase, not by list
            # offsets that mislabel every later row after one dropped event.
            n, p = driver_stages.get(stage, (None, {}))
            m, pool = boundaries.get(stage, (None, {}))
            c.need(n is not None and m is not None and prev < m < n,
                   role + ": pool snapshot not paired to driver stage " + stage)
            if n is not None:
                prev = n
            sold = client and not poor and stage == "after"
            shells = 0 if sold and not flynt else cash
            delta = int(key and stage == "after") + int(flynt and stage == "funded")
            v = version + delta + 2 * int(flynt and stage == "after")
            if p:
                c.fields(role + " " + stage, p, stage=stage, currency=shells, keyBullets=balance + delta,
                         sharedKeyVersion=v, itemAvailable=not sold, itemActive=not sold, purchased=sold)
            if pool:
                c.fields(role + " pool " + stage, pool, stage=stage, currency=shells, pending=0)
                value = pool.get("armor")
                ok = type(value) in (int, float)
                c.need(ok and value == armor + int(sold and not key), role + ": incorrect armor at " + stage, ok)
        phase = ({"before": 0, "rejected": 0, "funded": 1, "after": 2} if flynt
                 else {"before": 0, "after": int(key)})
        for n, p in pools[role]:
            stage = p.get("stage")
            if stage == "changed":
                windows = (("rejected", "funded", 1), ("funded", "after", 2)) if flynt else (
                    (("before", "after", 1),) if key else ())
                matched = [i for lo, hi, i in windows
                           if positions[role].get(lo, MAX) < n < positions[role].get(hi, 0)]
                c.need(len(matched) == 1, role + ": mirror change outside its case phase")
                if not matched:
                    continue
                change = matched[0]
                c.fields(role + " mirror", p, currency=0 if client else cash)
                c.need(integer(p.get("pending"), 0, int(client)), role + ": invalid pending order/lease count")
                value = p.get("armor")
                c.need(type(value) in (float, int) and value == armor + int(client and flynt and change == 2),
                       role + ": missing or wrong armor at mirror change")
            elif isinstance(stage, str) and stage in phase:
                change = phase[stage]
            else:
                continue
            delta = change if key else int(change == 1)
            amount = balance + delta
            c.fields(role + " mirror", p, participantId=participants[role], keyFloor=1, shared=True,
                     balance=amount, keyBullets=amount, keyVersion=version + change)
            if not client:
                c.fields("Host ledger mirror", p, ledgerBalance=amount, ledgerVersion=version + change,
                         ledgerRun=run, ledgerFloor=1, reserved=0)
        expected = []
        if client and (key or dedup):
            expected.append(("currency", 25, 0))
        if key:
            expected.append(("keyBullets", balance, balance + 1))
        if flynt:
            expected.extend([("keyBullets", 0, 1), ("keyBullets", 1, 0)])
        wallets[role] = rows(role, "shop_wallet", len(expected))
        for (_, p), (field, before, after) in zip(wallets[role], expected):
            c.fields(role + " wallet", p, field=field, before=before, after=after)
        changes = [n for n, p in pools[role] if p.get("stage") == "changed"]
        key_writes = [n for n, p in wallets[role] if p.get("field") == "keyBullets"]
        for write, mirror in zip(key_writes, changes):
            c.need(write < mirror, role + ": key write after mirror publication")
        if flynt:
            at = positions[role]
            for write, mirror, lo, hi in zip(key_writes, changes, ("rejected", "funded"), ("funded", "after")):
                c.need(at.get(lo, MAX) < write < mirror < at.get(hi, 0), role + ": Flynt grant/debit stage mismatch")
    if not attempts:
        return identity
    ref = attempts[0][1]
    view, gen = ref.get("viewId"), ref.get("stockGeneration")
    c.need(integer(view, -2**31, 2**31-1) and view != 0 and integer(gen, 0, 2**31-1),
           "Missing native view or stock generation")
    shelf = dict(shopId=identity["shopId"], slotIndex=0 if flynt else index, stockGeneration=gen, buyerId=buyer)
    sale = 3 if flynt else 1
    at = positions["client"]
    for i, (n, p) in enumerate(attempts, 1):
        success = not poor and i == sale
        retry = dedup and i == 2
        keys = int(i > 1) if flynt else balance
        c.fields("Interaction " + str(i), p, **shelf, attempt=i, itemId=item, price=price, viewId=view,
                 currencyType="KEYS" if flynt else "COINS", shopType="KEY" if flynt else "NONE",
                 isKeyCurrency=flynt, locked=False, replay=flynt and success, native=not flynt or success,
                 accepted=success, purchased=success, acquiredBefore=retry, acquiredAfter=retry or success,
                 grants=int(success), keyGrants=int(key and success), refusals=int(poor or retry),
                 currencyBefore=0 if retry else cash, currencyAfter=cash if poor else 0,
                 keyBulletsBefore=keys, keyBulletsAfter=keys)
        c.need(integer(p.get("nativeFrame"), 1), "Missing native frame")
        if retry:
            c.fields("Same-frame retry", p, nativeFrame=ref.get("nativeFrame"))
        if flynt:
            c.need(n < at.get("rejected", 0) if i == 1 else n > at.get("funded", MAX),
                   "Flynt attempt outside its phase")
    if receipts and len(attempts) >= sale:
        n, paid = receipts[0]
        end, expected = attempts[sale - 1]
        c.need(n < end and (not flynt or n > attempts[1][0]), "PurchaseItem not inside accepted visit")
        c.fields("Native PurchaseItem", paid, **expected)
        if not flynt and wallets["client"]:
            c.need(wallets["client"][0][0] < n, "Missing debit before purchase")
    txns = []
    for i, (n, p) in enumerate(orders):
        c.fields("Client order", p, **shelf, phase="Reserve" if flynt else "Credit",
                 amount=int(key), cost=int(flynt))
        tx = p.get("txn")
        c.need(integer(tx, 1) and tx not in txns, "Invalid/reused order transaction")
        txns.append(tx)
        if flynt and i < len(attempts):
            c.need(at.get("funded" if i else "before", MAX) < n < attempts[i][0],
                   "Order outside client interaction")
        elif key and receipts:
            c.need(n > receipts[0][0], "Credit ordered without prior native purchase")
    if key and ledger:
        n, p = ledger[0]
        c.fields("Host key credit", p, **shelf, op="credit", amount=1, balanceBefore=balance,
                 balanceAfter=balance + 1, versionBefore=version, versionAfter=version + 1,
                 reservedBefore=0, reservedAfter=0)
        if wallets["host"]:
            c.need(n < wallets["host"][0][0], "Mirror preceded host credit")
    fixtures = rows("host", "shop_fixture_key", int(flynt))
    if flynt:
        target = (1 << 62) | (identity["shopId"] << 24) | shelf["slotIndex"]
        at = positions["host"]
        if fixtures:
            n, p = fixtures[0]
            c.fields("Host fixture grant", p, stage="flynt-grant", before=0, after=1, sharedKeyVersion=version + 1)
            c.need(at.get("rejected", MAX) < n < at.get("funded", 0), "Fixture grant outside funding window")
        for i, ((n, p), op) in enumerate(zip(ledger, ("no_reserve", "reserve", "commit"))):
            c.fields("Host " + op, p, op=op, buyerId=buyer, balanceBefore=int(i > 0), balanceAfter=int(i == 1),
                     reservedBefore=int(i == 2), reservedAfter=int(i == 1), versionBefore=version + int(i > 0),
                     versionAfter=version + i)
            if len(txns) == 2:
                c.fields("Matched order", p, txn=txns[int(i > 0)])
            if i < 2:
                c.fields("Reserved shelf", p, targetId=target, cost=1)
            else:
                c.need(integer(p.get("token"), 1), "Missing reservation token")
                if wallets["host"]:
                    c.need(n < wallets["host"][-1][0], "Mirror preceded host commit")
            c.need(n < at.get("rejected", 0) if i == 0 else n > at.get("funded", MAX), "Wrong ledger phase")
    return identity

def analyze(run, logs, launcher_exit=None, input_errors=(), cases=CASES, lab_run=None):
    overall = Checks()
    for error in input_errors:
        overall.need(False, str(error))
    if not isinstance(run, dict):
        run = {}
    if not isinstance(logs, dict):
        logs = {}
    overall.need(launcher_exit is None or integer(launcher_exit, 0, 0), "Launcher did not succeed")
    overall.need(run.get("scenario") == SCENARIO and run.get("mode") in ("headless", "desktop")
                 and integer(run.get("seed"), 1, 2**31 - 1) and run.get("runnerError", True) in (None, ""),
                 "Missing/invalid manifest or runner error")
    residual = run.get("residualEtgCount")
    overall.need(integer(residual, 0, 0), "Missing or nonzero residual EtG count", integer(residual, 1))
    processes = run.get("roles")
    if not isinstance(processes, dict):
        processes = {}
    if not cases or tuple(cases) != tuple(name for name in CASES if name in cases):
        overall.need(False, "Invalid case selection")
        cases = CASES
    overall.need(run.get("shopCases") == list(cases), "Missing shopCases or requested cases do not match manifest")
    overall.need(guid(lab_run, True), "No valid lab ownership claim")
    windows = {case: {role: [] for role in ROLES} for case in cases}
    ignored = {r: [] for r in ROLES}
    rooms = {}
    for role in ROLES:
        proc = processes.get(role)
        code = proc.get("exitCode") if isinstance(proc, dict) else None
        overall.need(integer(code, 0, 0), f"{role}: exit={code!r}", type(code) is int and code not in (-1, 0))
        overall.need(isinstance(proc, dict) and proc.get("eventsFile") == role + ".events.ndjson",
                     role + ": unexpected events file")
        rooms[role] = collect(role, logs.get(role), run, lab_run, windows, overall, ignored[role])
    overall.need(rooms["host"] == rooms["client"], "Different shop rooms on host and client")
    results, session, ordinary = [], {}, None
    for name, pair in windows.items():
        c = Checks()
        try:
            identity = grade(name, pair, c)
            if not session:
                session = {k: identity[k] for k in ("runId", "buyerId", "hostId") if k in identity}
            c.fields(name + " session", identity, **session)
            if name == CASES[3]:
                c.need(ordinary is None or identity.get("shopId") != ordinary, "Flynt reused the ordinary shop")
            elif ordinary is None:
                ordinary = identity.get("shopId")
            else:
                c.fields(name + " ordinary shop", identity, shopId=ordinary)
        except (ValueError, TypeError, KeyError, IndexError, AttributeError, OverflowError) as exc:
            c.need(False, "Malformed or missing evidence: " + type(exc).__name__)
        if overall.status != "GREEN":
            c.need(False, "Run-level evidence is not trustworthy; see run issues")
        results.append(dict(caseId=name, status=c.status, issues=c.issues,
                            events={role: len(pair[role]) for role in ROLES}))
    status = max([overall.status] + [r["status"] for r in results], key=("GREEN", "YELLOW", "RED").index)
    return dict(scenario=SCENARIO, status=status, fullSuite=tuple(cases) == CASES,
                cases=results, issues=overall.issues, ignoredHeadless=ignored)


def read_archive(root, launcher_exit=None, cases=CASES):
    errors, logs, run, claim = [], {}, {}, None
    for p in reversed([root, *root.parents]):
        safe(p)
    try:
        run = decode(safe(root / "run.json").read_text(encoding="utf-8-sig"))
        claim = safe(root / ".lab-claim").read_text(encoding="ascii").strip()
    except (OSError, ValueError, RecursionError) as exc:
        errors.append(f"Manifest or ownership claim: {exc}")
    for role in ROLES:
        logs[role] = []
        try:
            with safe(root / (role + ".events.ndjson")).open("rb") as fp:
                for n, line in enumerate(fp, 1):
                    try:
                        logs[role].append(decode(line.decode("utf-8-sig" if n == 1 else "utf-8")))
                    except (ValueError, TypeError, RecursionError):
                        errors.append(f"{role}: invalid NDJSON at line {n}")
        except (OSError, ValueError) as exc:
            errors.append(f"{role}: event log: {exc}")
    return analyze(run, logs, launcher_exit, errors, cases, claim)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run-dir", type=Path, required=True)
    parser.add_argument("--launcher-exit", type=int)
    parser.add_argument("--cases", type=roster, default=CASES)
    args = parser.parse_args()
    root = args.run_dir.absolute()
    if ".." in root.parts:
        parser.error("Parent traversal not allowed")
    try:
        result = read_archive(root, args.launcher_exit, args.cases)
        title = f"# {SCENARIO}: {result['status']} ({len(args.cases)}/4 cases)"
        lines = [title, "", "GREEN=0 complete; RED=1 observed violation; YELLOW=2 incomplete evidence.",
                 "Shelves and shells are personal; only the key ledger is shared.",
                 "Flynt: rejection at zero, fixture grant, then paid purchase. No post-reservation rollback claim.",
                 "Filtered headless messages: " + ", ".join(
                     f"{role}={len(data)}" for role, data in result["ignoredHeadless"].items())]
        for section in [result, *result["cases"]]:
            if "caseId" in section:
                lines += ["", f"## {section['caseId']}: {section['status']}"]
            for severity, messages in section["issues"].items():
                lines.extend(f"- {severity}: {msg}" for msg in messages)
        summary = safe(root / (SCENARIO + "_summary.json"))
        report = safe(root / (SCENARIO + "_report.md"))
        summary.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        report.write_text("\n".join(lines) + "\n", encoding="utf-8", errors="backslashreplace")
    except (OSError, ValueError) as exc:
        print("Cannot read/publish shop evidence:", exc)
        return 2
    print(title)
    return EXIT[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
