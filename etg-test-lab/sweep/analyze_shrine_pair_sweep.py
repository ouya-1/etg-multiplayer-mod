"""Shrine pair probe contract (fields are actual observations, never inferred writes).
Both roles: shrine_pair_sweep_probe_ready {ok:true}, contiguous event envelopes role/seq/type/payload,
case_begin/end {caseId,floor}, status ok/incomplete/error on end; scenario_done detail shrine_pair_sweep.
Order yv_case, glass_case. Case events carry caseId/floor; shrine_* events carry shrineId
except the pre-spawn Blank footprint verdict. Check both roles' 4x4 reports for the same final proposal.
shrine_fixture both: shrineId,cellX/Y,clientSlot,binding,authority,reusable; YV costType=MONEY,
firstPrice=10,priceStep=10,benefit=STATS; Glass glass,hasBreakAnimator,rewardItemId=565,rewardCount=3.
shrine_stage both: phase,wallet,modifiers,spent; host ledger (successful grants, cumulative);
YV initial/poor/client_paid/host_paid add price, client poor adds requests (case raw sends).
Glass initial/client_used/host_retry/cleanup add used,broken,item565 (native inventory count).
shrine_attempt: step,near,native,pendingTxn, wallet; client YV poor=9, client_pay=10, client_repeat
with same pendingTxn, host host_pay; Glass client client_use, host host_retry. pendingTxn=0 except repeat.
shrine_packet, client txn only: slot,binding,txn,direction,code,bytes,mode for 0x96/32B (1/2),
verdict and flags for 0x97/31B (3 Reserved, 0 Granted; Spent=128). Allow same-key retries.
shrine_ledger host only: slot,binding,txn,requestKind(0 request/1 outcome),verdict,flags,
duplicate,uses(case shrine),grants(global),reserved,spent. Host Glass retry is fresh verdict=1/Spent.
shrine_effect native successful application: slot,binding,txn,step,effect(cost/benefit),
walletDelta for YV cost, modifierDelta for YV benefit or item565Delta for Glass benefit.
shrine_remove client once: itemId=565,count=3; shrine_orbital host: ownerSlot,binding,key,phase
(definition code=158 kind=2 itemId=565; created instanceId; ends code=159 and optional
endsAccepted bool meaning this key actually triggered retirement, not merely received;
destroyed same instanceId and reason="owner said gone" or "empty owner state").
The two roles must align named stage barriers; cleanup after host retry and native removal.
--extra appends client then host for Ammo, Dice and Blank, each with a new fixture.
The Driver's extra_terminal adds shrine, actorRole, nativeUses, effects, spent, wallet,
ammoDelta, curseDelta and diceUsesDelta. Ammo has costCount=0 and benefitCount=2,
no native cost, and two native benefit calls. Only the user gains total ammo and 3.5
curse. The Driver checks the native all-gun prefab and both wallets; ammoDelta
is aggregate and does not attest each weapon's final ammo. A host use has
shrine_host_packet and no uplink; a guest's
Blank press requests a host roll (0x96 flag 0x10) with no guest outcome request.
A claimed roll or a shrine wire ID is not a correlated chest identity.
"""
SCENARIO = "shrine_pair_sweep"
CASES = ("yv_case", "glass_case")
EXTRA_CASES = tuple(f"extra_{kind}_{actor}" for kind in ("ammo", "dice", "blank") for actor in ("client", "host"))
BLANK_CASES = ("extra_blank_client", "extra_blank_host")
BLANK_PREFLIGHT_EVENT = "shrine_fixture_preflight"
EXTRA_EVENTS = ("shrine_host_packet", "shrine_repeat_packet", "shrine_blank_outcome", BLANK_PREFLIGHT_EVENT)
EVENTS = ("shrine_fixture", "shrine_stage", "shrine_attempt", "shrine_packet", "shrine_effect",
          "shrine_remove", "shrine_orbital", "shrine_ledger")
HOOKS = ("shrine", "companion")


def authority(c, yv, slot, binding, txn, stages):
    """Establish reservation and successful commit at the authoritative ledger, then join effects."""
    raw = c.rows("host", "shrine_ledger")
    c.need(not c.rows("client", "shrine_ledger"), "Client emitted authoritative shrine ledger evidence", True)
    if not txn:
        return
    fresh = [(n, p) for n, p in raw if p.get("duplicate") is False]
    local = next((p for _, p in fresh if equal(p, slot=0)), {})
    lb, lt = local.get("binding"), local.get("txn")
    c.need(bounded(lb) and bounded(lt, 1, 0xfffffffe), "Missing host-local transaction identity")
    ns, initial = c.one("host", "shrine_stage", phase="initial")
    base = initial.get("ledger")
    if not bounded(base, 0, 0x7ffffffd):
        return

    # requester slot, binding, txn, requestKind, verdict, uses, grants, reserved, spent.
    model = [(slot, binding, txn, 0, 3, 0, base, True, False),
             (slot, binding, txn, 1, 0, 1, base+1, False, not yv)]
    model += ([(0, lb, lt, 0, 3, 1, base+1, True, False),
               (0, lb, lt, 1, 0, 2, base+2, False, False)] if yv else
              [(0, lb, lt, 0, 1, 1, base+1, False, True)])
    c.need(len(fresh) == len(model), "Missing or repeated fresh ledger decision", len(fresh) > len(model))
    fields = ("slot","binding","txn","requestKind","verdict","uses","grants","reserved","spent")
    seen = set()
    last = initial_state = dict(uses=0, grants=base, reserved=False, spent=False)
    for n, p in raw:
        c.need(ns < n < stages["host"][3 if yv else 2], "Ledger decision outside authoritative window")
        good_id = (bounded(p.get("slot"), 0, 3) and bounded(p.get("binding"))
                   and bounded(p.get("txn"), 1, 0xfffffffe))
        c.need(good_id and type(p.get("duplicate")) is bool and bounded(p.get("requestKind"), 0, 1)
               and bounded(p.get("verdict"), 0, 5) and bounded(p.get("flags"), 0, 255),
               "Malformed shrine ledger evidence")
        if not good_id:
            continue
        ident = tuple(p[k] for k in fields[:3])
        c.need(ident in ((slot, binding, txn), (0, lb, lt)), "Wrong ledger transaction identity", True)
        if p.get("duplicate") is True:
            c.need(ident in seen, "Ledger replay lacks an original decision")
            for k in initial_state:
                if k in last:
                    c.bind("Ledger replay must not mutate state", p, **{k: last[k]})
        elif p.get("duplicate") is False:
            seen.add(ident)
            if all(type(p.get(k)) is type(v) for k, v in initial_state.items()):
                last = {k:p[k] for k in initial_state}
    for (_, actual), spec in zip(fresh, model):
        expected = {k:v for k,v in zip(fields,spec) if v is not None}
        c.bind("Authoritative shrine ledger decision", actual, **expected)
        flags = actual.get("flags")
        if bounded(flags, 0, 255):
            c.need(bool(flags & 128) == spec[-1], "Ledger Spent flag contradicts terminal decision", True)
    if len(fresh) < len(model):
        return

    def first(rows):
        return rows[0][0] if rows else 0

    def wire(role, code, direction, **payload):
        return first(c.rows(role, "shrine_packet", code=code, direction=direction, slot=slot,
                            binding=binding, txn=txn, **payload))

    hn, hgrant, local_start = (fresh[i][0] for i in (0,1,2))
    hf, gf = fresh[0][1].get("flags"), fresh[1][1].get("flags")
    if bounded(hf, 0, 255) and bounded(gf, 0, 255):
        hreq = wire("host", 150, "recv", bytes=32, mode=1)
        hauth = wire("host", 151, "send", bytes=31, verdict=3, flags=hf)
        hout = wire("host", 150, "recv", bytes=32, mode=2)
        hgrant_packet = wire("host", 151, "send", bytes=31, verdict=0, flags=gf)
        c.need(0 < hreq < hn < hauth < hout < hgrant < hgrant_packet < stages["host"][2 if yv else 1],
               "Missing host ledger → 0x97 authorization/settlement ordering")
        creq = wire("client", 150, "send", bytes=32, mode=1)
        cauth = wire("client", 151, "recv", bytes=31, verdict=3, flags=hf)
        cout = wire("client", 150, "send", bytes=32, mode=2)
        cgrant = wire("client", 151, "recv", bytes=31, verdict=0, flags=gf)
        c.need(0 < creq < cauth < cout < cgrant, "Missing client application authorization from host 0x97")
        for n, p in c.rows("client", "shrine_effect"):
            c.bind("Client effect transaction", p, slot=slot, binding=binding, txn=txn)
            c.need(0 < cauth < n < cout, "Client effect outside host authorization → outcome window",
                   bool(cauth and cout))
    else:
        c.need(False, "Missing authority-packet flag witness")
    ha = first(c.rows("host", "shrine_attempt", step="host_pay" if yv else "host_retry"))
    c.need(0 < ha < local_start < stages["host"][3 if yv else 2], "Host retry/payment lacks its own ordered adjudication")
    if yv:
        local_grant = fresh[3][0]
        for n, p in c.rows("host", "shrine_effect"):
            if lb is not None and lt is not None:
                c.bind("Host effect transaction", p, slot=0, binding=lb, txn=lt)
            ordered = local_start < n < local_grant if p.get("effect") == "cost" else local_grant < n < stages["host"][3]
            c.need(ordered, "Host effect outside local reservation/commit window", True)


def grade_case(c, name):
    yv = name == "yv_case"
    phases = ("initial", "poor", "client_paid", "host_paid") if yv else (
        "initial", "client_used", "host_retry", "cleanup")
    clientsteps = ("poor", "client_pay", "client_repeat") if yv else ("client_use",)
    hoststep = "host_pay" if yv else "host_retry"
    f = c.one("host", "shrine_fixture")[1]
    sid, slot, binding = (f.get(k) for k in ("shrineId", "clientSlot", "binding"))
    c.need(all(bounded(x) for x in (sid, binding)) and bounded(slot, 1, 3), "Invalid shrine identity")
    c.need(all(type(f.get(k)) is int for k in ("cellX", "cellY")), "Missing same-cell fixture")
    if not (bounded(sid) and bounded(slot, 1, 3) and bounded(binding)):
        return
    packets = {r: c.rows(r, "shrine_packet") for r in ROLES}
    txns = {p["txn"] for rr in packets.values() for _, p in rr if bounded(p.get("txn"), 1, 0xfffffffe)}
    c.need(len(txns) == 1, f"Expected one client transaction, got {len(txns)}", len(txns) > 1)
    txn = next(iter(txns)) if len(txns) == 1 else 0
    stages = {}
    for r in ROLES:
        nf, fixture = c.one(r, "shrine_fixture")
        c.bind(r + " fixture", fixture, shrineId=sid, clientSlot=slot, binding=binding, cellX=f.get("cellX"), cellY=f.get("cellY"))
        c.values("Fixture", fixture, red=False, authority=True, reusable=yv, **(
            dict(costType="MONEY", firstPrice=10, priceStep=10, benefit="STATS") if yv else
            dict(glass=True, hasBreakAnimator=True, rewardItemId=565, rewardCount=3)))
        ordered = [c.one(r, "shrine_stage", phase=p) for p in phases]
        stages[r] = times = [n for n, _ in ordered]
        c.need(len(c.rows(r, "shrine_stage")) == 4 and all(0 < a < b for a, b in zip([nf] + times, times)),
               r + ": missing or disordered phase evidence")
        for n, t, p in c.windows[r]:
            if t in EVENTS:
                c.bind(r + " " + t, p, shrineId=sid)
                c.need(n >= nf > 0, r + ": evidence precedes fixture")
        initial = ordered[0][1]
        needed = ("wallet", "modifiers", "ledger") if r == "host" else ("wallet", "modifiers")
        c.need(all(bounded(initial.get(k), 0, 0x7ffffffd) for k in needed), r + ": missing baseline counters")
        if yv and r == "host":
            c.need(bounded(initial.get("wallet"), 20, 0x7ffffffd), "Host cannot pay 20")
        for i, (_, p) in enumerate(ordered):
            label = r + " " + phases[i]
            c.values(label, p, spent=(not yv and i > 0))
            if yv:
                c.values(label, p, price=(10,10,20,30)[i])
                if r == "client":
                    c.values(label, p, wallet=(9,9,0,0)[i])
                    if i == 1:
                        c.values(label, p, requests=0)
            else:
                c.values(label, p, used=i > 0, broken=i > 0, item565=3 if r == "client" and i in (1,2) else 0)
            if bounded(initial.get("wallet"), 0) and (not yv or r == "host"):
                c.values(label, p, wallet=initial["wallet"] - (20 if yv and i == 3 else 0))
            if bounded(initial.get("modifiers"), 0):
                c.values(label, p, modifiers=initial["modifiers"] + int(yv and (i >= 2 if r == "client" else i == 3)))
            if r == "host" and bounded(initial.get("ledger"), 0):
                c.values(label, p, ledger=initial["ledger"] + ((0,0,1,2) if yv else (0,1,1,1))[i])
        up, down = ("recv","send") if r == "host" else ("send","recv")
        wire = {}
        for n, p in packets[r]:
            c.bind(r + " packet", p, slot=slot, binding=binding)
            c.need(bool(txn) and equal(p, txn=txn), r + ": malformed/ambiguous transaction")
            if equal(p, code=150, bytes=32, direction=up, mode=1):
                stage = "req"
            elif equal(p, code=150, bytes=32, direction=up, mode=2):
                stage = "outcome"
            elif equal(p, code=151, bytes=31, direction=down, verdict=3) or equal(
                    p, code=151, bytes=31, direction=down, verdict=0):
                stage = "reserved" if p["verdict"] == 3 else "grant"
                flags = p.get("flags")
                c.need(bounded(flags, 0, 255), r + ": missing Spent flags")
                if bounded(flags, 0, 255):
                    c.need(bool(flags & 128) == (not yv and stage == "grant"), r + ": wrong Spent bit", True)
            else:
                c.need(False, r + ": unexpected shrine packet")
                continue
            wire.setdefault(stage, []).append(n)
        cursor = times[1] if yv else times[0]
        for k in ("req", "reserved", "outcome", "grant"):
            cursor = next((n for n in wire.get(k, []) if n > cursor), 0) if cursor else 0
        c.need(0 < cursor < times[2 if yv else 1], r + ": missing ordered request/reservation/outcome/grant")
        expected_steps = clientsteps if r == "client" else (hoststep,)
        attempts = c.rows(r, "shrine_attempt")
        c.need(tuple(p.get("step") for _, p in attempts) == expected_steps, r + ": wrong native attempt stream")
        for n, p in attempts:
            step = p.get("step")
            c.values("Attempt", p, red=False, near=True, native=True)
            c.values("Attempt", p, pendingTxn=txn if step == "client_repeat" and txn else 0)
            if step in ("poor","client_pay"):
                c.values("Price attempt", p, wallet=9 if step == "poor" else 10)
            if step == "poor":
                c.need(times[0] < n < times[1], "Poor attempt not inside poor checkpoint")
            elif r == "host":
                i = 2 if yv else 1
                c.need(times[i] < n < times[i+1], "Host attempted before client terminal")
            else:
                c.need(times[1 if yv else 0] < n < times[2 if yv else 1], "Client attempt outside transaction")
                if step == "client_repeat":
                    c.need(bool(cursor) and n < cursor, "Repeat not pending")
        effects = c.rows(r, "shrine_effect")
        expected = ("cost","benefit") if yv else ("benefit",) if r == "client" else ()
        got = tuple(p.get("effect") for _, p in effects)
        c.need(got == expected, r + ": missing or repeated native application", len(got) > len(expected))
        step = (clientsteps[1] if yv else clientsteps[0]) if r == "client" else hoststep
        attempt = next((n for n, p in attempts if p.get("step") == step), 0)
        for n, p in effects:
            c.bind("Native application", p, step=step)
            c.need(0 < attempt < n < times[(2 if r == "client" else 3) if yv else 1],
                   "Native effect outside its payment window")
            if p.get("effect") == "cost":
                c.values("Native debit", p, walletDelta=-10 if r == "client" else -20)
            elif p.get("effect") == "benefit":
                c.values("Native benefit", p, **(dict(modifierDelta=1) if yv else dict(item565Delta=3)))
    authority(c, yv, slot, binding, txn, stages)
    if yv:
        return
    nr, drop = c.one("client", "shrine_remove")
    c.values("Glass cleanup", drop, itemId=565, count=3)
    c.need(stages["client"][2] < nr < stages["client"][3], "Glass cleanup outside host-retry/cleanup barrier")
    c.need(not c.rows("client","shrine_orbital") and not c.rows("host","shrine_remove"), "Wrong Glass witness roles")
    proxies, instances = {}, set()
    schema = dict(definition=dict(code=158,kind=2,itemId=565),created={},ends=dict(code=159),destroyed={})
    for n, p in c.rows("host", "shrine_orbital"):
        c.bind("Orbital owner", p, ownerSlot=slot, binding=binding)
        k, phase = p.get("key"), p.get("phase")
        if not bounded(k) or not isinstance(phase, str) or phase not in schema:
            c.need(False, "Invalid orbital identity")
            continue
        c.values("Orbital " + phase, p, **schema[phase])
        if phase == "ends" and "endsAccepted" in p:
            c.need(type(p["endsAccepted"]) is bool, f"Glass key {k}: malformed per-key Ends acceptance")
        proxies.setdefault(k, {}).setdefault(phase, []).append((n,p))
    c.need(len(proxies) == 3, f"Expected three distinct #565 keys, got {len(proxies)}", len(proxies) > 3)
    for k, by in proxies.items():
        c.need(len(by.get("created",[])) == 1 and len(by.get("destroyed",[])) == 1,
               f"Key {k} missing or duplicate native lifetime",
               max(len(by.get("created",[])),len(by.get("destroyed",[]))) > 1)
        if not all(t in by for t in ("definition", "created", "destroyed")):
            c.need(False, f"Key {k} missing definition/create/destroyed")
            continue
        df, cr, dead = (by[t][0] for t in ("definition", "created", "destroyed"))
        c.need(df[0] < cr[0] < stages["host"][2] < dead[0] < stages["host"][3],
               f"Key {k} lacks ordered native retirement")
        iid = cr[1].get("instanceId")
        if type(iid) is not int or iid == 0:
            c.need(False, "Missing orbital Unity instance ID")
            continue
        c.bind("Same native instance retired", dead[1], instanceId=iid)
        c.need(iid not in instances, "Orbital proxy shares another key's Unity instance", True)
        instances.add(iid)
        # Legacy "ends" without endsAccepted is merely packet reception. Empty
        # State independently proves a legal retirement when the destroy hook attests its reason.
        accepted = [(n, p) for n, p in by.get("ends", []) if p.get("endsAccepted") is True]
        reason = dead[1].get("reason")
        if reason == "owner said gone":
            c.need(len(accepted) == 1, f"Key {k}: Ends retirement lacks one per-key acceptance", len(accepted) > 1)
            for n, p in accepted:
                c.bind("Accepted Ends retired the same Unity instance", p, instanceId=iid)
                c.need(stages["host"][2] < n <= dead[0], f"Key {k}: Ends acceptance outside retirement window")
        elif reason == "empty owner state":
            c.need(not accepted, f"Key {k}: Ends acceptance contradicts empty-State destruction", True)
        else:
            c.need(False, f"Key {k}: missing or unsupported native destruction reason")

def grade_blank_preflight(c, name):
    """The Driver records a full 4x4 verdict per role and proposal, before spawning."""
    trail, fixtures = {}, {}
    for role in ROLES:
        begin_at, begin = c.one(role, "case_begin")
        fixture_at, fixture = c.one(role, "shrine_fixture")
        fixtures[role] = fixture
        rows = c.rows(role, BLANK_PREFLIGHT_EVENT)
        c.need(bool(rows), f"{role}: missing Blank footprint preflight")
        trail[role] = []
        for ordinal, (at, p) in enumerate(rows):
            c.need(0 < begin_at < at and (not fixture_at or at < fixture_at),
                   f"{role}: Blank preflight outside the pre-fixture window", bool(fixture_at))
            c.need(bounded(begin.get("floor")) and equal(p, caseId=name, floor=begin["floor"], proposal=ordinal),
                   f"{role}: Blank preflight case, floor or proposal order mismatch")
            x, y, bx, by = (p.get(k) for k in ("cellX", "cellY", "failedX", "failedY"))
            ok, reason = p.get("ok"), p.get("reason")
            shaped = all(type(v) is int for v in (x, y, bx, by)) and type(ok) is bool and "reason" in p
            c.need(shaped, f"{role}: malformed Blank preflight verdict")
            if shaped:
                detail = ((reason is None and (bx, by) == (x, y)) if ok else
                          (reason in ("invalid_cell", "not_floor", "wrong_room", "occupied")
                           and x - 1 <= bx <= x + 2 and y - 1 <= by <= y + 2))
                c.need(detail, f"{role}: inconsistent Blank 4x4 verdict")
            trail[role].append(((x, y), ok) if shaped else (None, None))

    host, client = (trail[r] for r in ROLES)
    c.need(len(host) == len(client), "Blank proposal missing its peer preflight")
    seen = set()
    approved = []
    for i, ((hsite, hok), (csite, cok)) in enumerate(zip(host, client)):
        if hsite is None or csite is None:
            continue
        c.need(hsite == csite, f"Blank proposal {i}: peer coordinates differ", True)
        c.need(hsite not in seen, f"Blank proposal {i}: duplicate site", True)
        seen.add(hsite)
        if hsite == csite and hok and cok:
            approved.append((i, hsite))
    c.need(len(approved) == 1, "Blank requires one bilaterally approved site", len(approved) > 1)
    if len(approved) == 1:
        chosen, (x, y) = approved[0]
        c.need(chosen == len(host) - 1 == len(client) - 1,
               "Blank advanced after bilateral approval", True)
        for role in ROLES:
            c.values(f"{role} Blank selected fixture", fixtures[role], cellX=x, cellY=y)


def grade_extra(c, name, reused):
    """Use only the Driver's measured stage and the Probe's real wire/ledger events."""
    _, kind, actor = name.split("_")
    blank, ammo = kind == "blank", kind == "ammo"
    shrine = "Shrine_" + kind.capitalize()
    guest = actor == "client"
    if blank:
        grade_blank_preflight(c, name)
    else:
        c.need(not any(c.rows(r, BLANK_PREFLIGHT_EVENT) for r in ROLES),
               "Blank preflight emitted during a non-Blank Extra case", True)
    fixture_at, fixture = c.one("host", "shrine_fixture")
    sid, slot, binding = (fixture.get(k) for k in ("shrineId", "clientSlot", "binding"))
    check_identity = bounded(sid) and bounded(slot, 1, 3) and bounded(binding)
    c.need(check_identity and all(type(fixture.get(k)) is int for k in ("cellX", "cellY")),
           "Missing paired Extra shrine identity/site")
    terminal = {}
    ammo_wallets = {}
    reusable = fixture.get("reusable")
    c.need(type(reusable) is bool, "Missing native reuse setting")
    if not blank and type(reusable) is bool:
        c.need(not reusable, "Ammo/Dice must use a nonreusable native fixture", True)
    for r in ROLES:
        nf, f = c.one(r, "shrine_fixture")
        c.values(r + " Extra fixture", f, authority=True, shrine=shrine, actorRole=actor)
        if ammo:
            c.values(r + " free Ammo fixture", f, costCount=0, benefitCount=2)
        if blank:
            c.values(r + " Blank fixture", f, reusable=True)
        if check_identity:
            c.bind(r + " Extra fixture", f, shrineId=sid, clientSlot=slot, binding=binding)
        for k in ("cellX", "cellY", "reusable"):
            if type(fixture.get(k)) in (int, bool):
                c.bind(r + " Extra fixture", f, **{k: fixture[k]})
        for n, t, p in c.windows[r]:
            if t != BLANK_PREFLIGHT_EVENT and t in EVENTS + EXTRA_EVENTS and check_identity:
                c.bind(r + " " + t, p, shrineId=sid)
                c.need(0 < nf <= n, r + ": Extra evidence precedes fixture", nf > 0)
        ns, stage = c.one(r, "shrine_stage", phase="extra_terminal")
        ne, _ = c.one(r, "case_end")
        terminal[r] = ns
        c.need(0 < nf < ns < ne, r + ": missing ordered Extra terminal")
        c.need(len(c.rows(r, "shrine_stage")) <= 1, r + ": duplicate Extra stage", True)
        c.values(r + " Extra terminal", stage, shrine=shrine, actorRole=actor)
        if not blank:
            c.values(r + " Extra terminal", stage, red=not reused, spent=True)
        else:
            c.need(type(stage.get("spent")) is bool, r + ": missing Blank spent observation")
        c.need(bounded(stage.get("nativeUses"), 0, 0x7fffffff), r + ": missing valid native-use count")
        c.need(bounded(stage.get("wallet"), 0, 0x7fffffff), r + ": missing terminal wallet")
        dice = stage.get("diceUsesDelta")
        if type(dice) not in (int, float):
            c.need(False, r + ": missing Dice native-use delta")
        else:
            c.need(dice == int(kind == "dice" and r == actor), r + ": wrong native Dice activation count", True)
        if ammo:
            ammo_wallets[r] = stage.get("wallet")
            amount = stage.get("ammoDelta")
            if type(amount) is not int:
                c.need(False, r + ": missing Ammo delta")
            else:
                c.need(amount > 0 if r == actor else amount == 0, r + ": wrong Ammo recipient or amount", True)
            curse = stage.get("curseDelta")
            expected_curse = 3.5 if r == actor else 0
            if type(curse) not in (int, float) or not -float("inf") < curse < float("inf"):
                c.need(False, r + ": missing or malformed Ammo curse delta")
            else:
                c.need(expected_curse - 0.001 < curse < expected_curse + 0.001,
                       f"{r}: Ammo curse delta expected {expected_curse}, got {curse}", True)
            # Probe emits a cost row only when native ApplyCost changed the wallet.
            # Preserve this RED even if a ledger record or the peer log is missing.
            c.need(not c.rows(r, "shrine_effect", effect="cost"),
                   r + ": free Ammo shrine produced a native wallet change", True)
        # A host executes both Blank paths. Non-Blank is executed on the user,
        # not on the observer. This counter is separate from displayed use/spent.
        c.values(r + " Extra terminal", stage, effects=int(r == ("host" if blank else actor)))

    attempts = c.rows(actor, "shrine_attempt")
    c.need(len(attempts) == 1, "Missing or duplicate native Extra attempt", len(attempts) > 1)
    c.need(not c.rows("host" if guest else "client", "shrine_attempt"), "Wrong Extra actor attempted", True)
    na, attempt = attempts[0] if attempts else (0, {})
    c.values("Native Extra attempt", attempt, step="extra_use", native=True)
    c.need(0 < na < terminal[actor], "Native Extra attempt falls outside its terminal window",
           bool(na and terminal[actor]))
    if blank:
        c.values("Native Blank attempt", attempt, nativeMethod="OnBlank", pendingTxn=0)
    else:
        c.values("Native Extra attempt", attempt, near=True, pendingTxn=0)
    if ammo:
        before, after = attempt.get("wallet"), ammo_wallets[actor]
        if bounded(before, 0, 0x7fffffff) and bounded(after, 0, 0x7fffffff):
            c.need(after == before, f"{actor}: free Ammo changed wallet from {before} to {after}", True)
        else:
            c.need(False, actor + ": missing before/after Ammo wallet")

    raw = c.rows("host", "shrine_ledger")
    fresh = [(n, p) for n, p in raw if p.get("duplicate") is False]
    c.need(not c.rows("client", "shrine_ledger"), "Client emitted authoritative Extra ledger", True)
    # A position-based ID reused later on the same floor is a fixture failure;
    # an old ledger record is not adequate to grade the new fixture as a product defect.
    if not check_identity or reused:
        return
    c.need(len(fresh) == 2, "Expected one fresh reservation and one fresh commit", len(fresh) > 2)
    if len(fresh) < 2:
        return
    (nr, reservation), (ng, grant) = fresh[:2]
    txn, owner_binding = reservation.get("txn"), reservation.get("binding")
    if not (bounded(txn, 1, 0xfffffffe) and bounded(owner_binding)):
        c.need(False, "Missing Extra authoritative transaction identity")
        return
    identity = dict(slot=slot if guest else 0, binding=binding if guest else owner_binding, txn=txn)
    c.bind("Extra reservation identity", reservation, **identity)
    c.bind("Extra commit identity", grant, **identity)
    c.values("Extra reservation", reservation, requestKind=0, verdict=3, uses=0, reserved=True, spent=False, flags=0)
    c.values("Extra commit", grant, requestKind=1, verdict=0, uses=1, reserved=False)
    if not blank:
        c.values("Extra commit", grant, spent=True)
    c.need(0 < fixture_at < nr < ng < terminal["host"], "Wrong Extra ledger order",
           bool(fixture_at and terminal["host"]))
    base, after = reservation.get("grants"), grant.get("grants")
    if bounded(base, 0, 0x7ffffffd) and bounded(after, 0, 0x7fffffff):
        c.need(after == base + 1, "Extra commit did not add exactly one grant", True)
    else:
        c.need(False, "Missing Extra authoritative grant totals")
    for n, p in raw:
        c.bind("Extra ledger event", p, **identity)
        c.need(type(p.get("duplicate")) is bool, "Malformed Extra duplicate flag")
        if p.get("duplicate") is True:
            c.need(n > nr, "Extra retry has no original reservation", True)
            previous = grant if n > ng else reservation
            for k in ("uses", "grants", "reserved", "spent", "verdict", "flags"):
                if k in previous:
                    c.values("Extra retry did not change the decision", p, **{k: previous[k]})

    flags = grant.get("flags")
    if not bounded(flags, 0, 255):
        c.need(False, "Missing Extra terminal flags")
        return
    if not blank:
        c.need(bool(flags & 128), "Missing Spent bit on Extra commit", True)
    if ammo:
        c.need(flags == 128, "Ammo advertised an unrelated world outcome", True)
    if kind == "dice" and flags & 7:
        c.need(False, "Dice activated, but this roll advertised a world outcome without chest identity proof")
    packet_type = "shrine_packet" if guest else "shrine_host_packet"
    expected_request = 16 if blank else 0
    windows, blank_commits = {}, {}
    for r in ROLES:
        packets = c.rows(r, packet_type)
        wrong_type = "shrine_host_packet" if guest else "shrine_packet"
        c.need(not c.rows(r, wrong_type), r + ": Extra case had another actor's transaction", True)
        for _, p in packets:
            c.bind(r + " Extra wire transaction", p, **identity)
        def first(**fields):
            return next((n for n, p in packets if equal(p, **identity, **fields)), 0)
        up, down = ("recv", "send") if r == "host" else ("send", "recv")
        commit = first(code=151, bytes=31, direction=down, verdict=0, flags=flags, spent=bool(flags & 128))
        # A Blank relay can finish after the Driver's roll-only witnessed stage.
        end = c.one(r, "case_end")[0] if blank else terminal[r]
        c.need(0 < commit < end, r + ": no matching 0x97 Extra grant")
        if blank:
            blank_commits[r] = commit
        windows[r] = (0, 0)
        if guest:
            request = first(code=150, bytes=32, direction=up, mode=1, flags=expected_request)
            if blank:
                c.need(0 < request < commit, r + ": missing ordered host-roll request/grant")
                c.need(all(equal(p, bytes=32, direction=up, mode=1, flags=16)
                           for _, p in packets if p.get("code") == 150),
                       r + ": unexpected Blank uplink or client-authored outcome", True)
                if r == "host":
                    c.need(0 < request < nr < ng < commit, "Host roll was not ordered after its request")
                else:
                    c.need(0 < na < request, "Client Blank native attempt did not precede its request")
            else:
                auth = first(code=151, bytes=31, direction=down, verdict=3, flags=0, spent=False)
                outcome = first(code=150, bytes=32, direction=up, mode=2, flags=flags & 7)
                c.need(0 < request < auth < outcome < commit, r + ": incomplete 0x96/0x97 application handshake")
                if r == "host":
                    c.need(0 < request < nr < auth < outcome < ng < commit, "Guest use not ordered around host ledger")
                elif request:
                    c.need(0 < na < request, "Guest Extra request preceded the native attempt", na > 0)
                windows[r] = (auth, outcome)
        elif r == "host":
            c.need(0 < na < nr < ng < commit, "Host Extra attempt/reservation/grant order unverified")
            windows[r] = (nr, ng)

    if blank:
        outcome = flags & 7
        c.need(bool(flags & 8) == (outcome != 0), "Blank outcome and relay-pending flag disagree", True)
        observed = {}
        no_win = outcome == 0 and not flags & 8
        for r in ROLES:
            at, row = c.one(r, "shrine_blank_outcome")
            c.bind(r + " Blank result identity", row, **identity)
            c.values(r + " Blank result", row, flags=flags, outcome=outcome)
            ordered = 0 < blank_commits[r] < at < c.one(r, "case_end")[0]
            c.need(ordered, r + ": missing ordered Blank result")
            if outcome == 0:
                c.values(r + " Blank no-win", row, replayDone=False)
                c.need("receipt" not in row, r + ": Blank no-win carried a chest descriptor", True)
                no_win = no_win and ordered and len(c.rows(r, "shrine_blank_outcome")) == 1 and equal(
                    row, **identity, shrineId=sid, flags=flags, outcome=0, replayDone=False)
            else:
                c.values(r + " Blank replay", row, red=False, replayDone=True)
                receipt = row.get("receipt")
                c.need(isinstance(receipt, str) and bool(receipt), r + ": missing replay result descriptor")
                observed[r] = receipt
        if outcome == 0:
            # A zero outcome does not establish a legitimate miss without the fixture,
            # native attempt, upstream/ledger, 0x97 and both scoped receipts.
            no_win = no_win and not any(c.issues.values())
            c.need(False, "Blank resolved with no reward outcome; no chest coverage" if no_win else
                   "Blank no-win not confirmed by the full transaction chain")
        else:
            host_result, client_result = (observed.get(r) for r in ROLES)
            c.need(bool(host_result and client_result) and host_result == client_result,
                   "Blank peer result descriptors missing or different", bool(host_result and client_result))
            c.need(False, "Blank still lacks exact native chest instance and retirement proof")
        return
    for r in ROLES:
        effects = c.rows(r, "shrine_effect")
        if r != actor:
            c.need(not effects, r + ": observer executed a native cost/benefit", True)
            continue
        costs = [p for _, p in effects if p.get("effect") == "cost"]
        benefits = [p for _, p in effects if p.get("effect") == "benefit"]
        c.need(len(costs) <= 1 and len(benefits) <= 1, "Extra native application duplicated", True)
        lo, hi = windows[r]
        for n, p in effects:
            c.bind("Extra native effect", p, step="extra_use", **identity)
            upper = terminal[r] if r == "host" and p.get("effect") == "benefit" else hi
            c.need(0 < lo < n < upper, "Extra native effect outside authorization/commit",
                   bool(lo and upper))
        if ammo:
            c.need(len(benefits) == 1, "Missing native Ammo refill/curse benefit witness")
            if benefits:
                c.values("Native Ammo benefits", benefits[0], calls=2, modifierDelta=1, item565Delta=0)


import argparse
import json
from pathlib import Path
import re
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


def analyze(run, logs, launcher_exit=None, input_errors=(), *, extra=False):
    cases = CASES + EXTRA_CASES if extra else CASES
    case_events = EVENTS + EXTRA_EVENTS if extra else EVENTS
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
                check(overall, not done and ready and len(opened) < len(cases) and case == cases[len(opened)],
                      f"{role}: wrong case order or unarmed probe")
                active = case
                opened.append(case)
            if t in case_events or t in ("case_begin", "case_end", "product_error"):
                if active is None or p.get("caseId") != active:
                    case = p.get("caseId")
                    explicit_failure = t == "product_error" or (t == "case_end" and p.get("status") == "error")
                    if isinstance(case, str) and case in CASES + EXTRA_CASES and bounded(p.get("floor")) and explicit_failure:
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
                # Vanilla PlayerOrbital.Initialize logs each Glass reward via Debug.LogError.
                msg = p.get("message")
                orbital = (active == "glass_case" and role == "client" and isinstance(msg, str)
                           and re.fullmatch(r"^new orbital tier: \d+ and index: \d+$", msg, re.ASCII)
                           and (p == {"message": msg} if t == "bepinex_error"
                                else p == {"level": "Error", "message": msg, "stack": ""}))
                check(overall, orbital, f"{role}: unclassified runtime error in {active}")
            if t == "driver_milestone":
                if p.get("stage") in ("scenario_failed", "driver_error"):
                    check(overall, False, f"{role}: driver stopped or timed out")
                    if extra and equal(p, stage="scenario_failed",
                            detail="Ammo shrine changed the wrong player or did not grant ammunition."):
                        check(overall, False, f"{role}: Driver observed invalid Ammo wallet/refill/curse", True)
                if p.get("stage") == "scenario_done":
                    check(overall, not done and active is None and p.get("detail") == SCENARIO,
                          f"{role}: invalid completion marker")
                    done = True
        check(overall, ready and done and active is None and tuple(opened) == cases, f"{role}: incomplete case coverage")

    results = []
    prior = None
    used_ids = set()
    for name, pair in windows.items():
        c = Case(pair)
        blank_incomplete = []
        for role in ROLES:
            _, begin = c.one(role, "case_begin")
            _, end = c.one(role, "case_end")
            if name in BLANK_CASES and end.get("status") == "incomplete":
                # Intentional even when a complete roll is shown: there is no chest retirement proof.
                blank_incomplete.append(role)
            else:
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
        _, fixture = c.one("host", "shrine_fixture")
        if prior:
            for keys in (("shrineId",), ("cellX", "cellY")):
                a, b = (tuple(p.get(k) for k in keys) for p in (prior, fixture))
                if all(type(x) is int for x in a + b):
                    c.need(a != b, "Shrine cases must use distinct shrine IDs/cells", name in CASES)
        prior = fixture
        key = (h.get("floor"), fixture.get("shrineId"))
        known = all(bounded(i) for i in key)
        reused = known and key in used_ids
        if known:
            used_ids.add(key)
        try:
            if name in EXTRA_CASES:
                c.need(not reused, "Extra reused a previous position-based shrine ID on this floor; not a fresh fixture")
                grade_extra(c, name, reused)
            else:
                grade_case(c, name)
        except (ValueError, TypeError, KeyError, AttributeError, IndexError, OverflowError) as exc:
            # Keep violations found before incomplete or malformed case evidence.
            c.need(False, f"{name}: malformed case evidence ({type(exc).__name__})")
        for role in blank_incomplete:
            c.need(False, f"{role}: {name} not completed")
        results.append(dict(caseId=name, status=verdict(c.issues), issues=c.issues))
    status = max([verdict(overall)] + [r["status"] for r in results], key=LEVELS.index)
    result = dict(scenario=SCENARIO, status=status, issues=overall, cases=results)
    if extra:
        result["extra"] = True
    return result


def read_archive(root, launcher_exit=None, *, extra=False):
    input_errors, logs, run = [], {}, {}
    try:
        for p in reversed([root, *root.parents]):
            safe(p)
    except (OSError, ValueError) as exc:
        return analyze(run, logs, launcher_exit, [str(exc)], extra=extra)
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
    return analyze(run, logs, launcher_exit, input_errors, extra=extra)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--run-dir", required=True, type=Path)
    ap.add_argument("--launcher-exit", type=int)
    ap.add_argument("--extra", action="store_true", help="Require the six opt-in Ammo/Dice/Blank cases")
    args = ap.parse_args()
    root = args.run_dir.absolute()
    if ".." in root.parts:
        ap.error("--run-dir cannot contain parent traversal")
    result = read_archive(root, args.launcher_exit, extra=args.extra)
    heading = f"# {SCENARIO}: {result['status']}"
    lines = [heading, "", "GREEN=0 full proof; RED=1 observed violation; YELLOW=2 incomplete evidence."]
    if args.extra:
        lines += ["", "Extra: free all-gun Ammo fixture (aggregate refill and +3.5 curse, not per-gun ammo);",
                  "Dice activation/spent, not every Dice RNG reward.",
                  "Blank chest identity/retirement is not covered by the current Driver."]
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
