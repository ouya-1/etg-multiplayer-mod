"""Offline synthetic native-event regressions only. No dependency on EtG or deployment."""
from copy import deepcopy
import json
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import analyze_regression_5bugs as reg
import analyze_sweep as guns
import test_regression_4bugs as legacy
import sweep_gates as gates

SLOT = 3  # Deliberately not host slot zero or a hard-coded client slot one.
IDENTITY = dict(run="dual", roomKey="F1:castle", seed=123)
READY = dict(version=1, shadow=True, shot77=True, mesh79=True)
CHECKS = 0


def check(ok, detail):
    global CHECKS
    if not ok:
        raise AssertionError(str(detail)[:2000])
    CHECKS += 1


def manifest():
    return dict(legacy.manifest(), pickupIds=reg.IDS)


def gun_leg(role, gun, actor):
    slot = 0 if actor == "host" else SLOT
    case = f"gun_{gun}_{actor}"
    p = dict(IDENTITY, caseId=case, pickupObjectId=gun, actor=actor, actorSlot=slot, clientSlot=SLOT,
             index=(177, 345, 21).index(gun), total=3)
    yield "gun_begin", p
    # Exercise non-drawing native shots separately from the receiver's drawable VFX.
    leased = gun in (177, 345) and role != actor
    bsg = gun == 21

    def snapshot(phase, epoch=1, alive=0, reloading=False):
        flash = int(phase == "fire" and not bsg)
        return "shot_census", dict(caseId=case, epoch=epoch, phase=phase, alive=alive,
                                   drawable=0 if leased else int(alive > 0), muzzle=flash, hidden=0,
                                   shadow=alive if leased else 0, shot77=int(bsg and role != actor and alive > 0),
                                   mesh79=0, gunBound=True, reloading=reloading,
                                   viewBound=leased, sourceShot=-44 if leased and phase != "base" else 0,
                                   continuous=not bsg, muzzleSeen=phase != "base" and not bsg)
    for _ in range(3):
        yield snapshot("base", 0)
    yield "gun_armed", dict(p, baseline=True, continuous=not bsg)
    # Match the BSG failure shape: empty hold, single release, overlapping
    # automatic reload and flight, then three fresh owner zeros.
    for _ in range(17 if bsg else 1):
        yield snapshot("fire", 0, 0 if bsg else 1)
    if actor == role:
        if bsg:
            yield "shot_native", dict(caseId=case, gun=gun, instance=101, borrowGen=1)
            yield "shot_source_wire", dict(caseId=case, instance=101, wire=1, borrowGen=1)
            yield "gun_stop", dict(p, fired=True, births=1, chargeReady=True, released=True,
                                   heldMs=1800, beforeRelease=0, clipCapacity=1)
            for i in range(35):
                yield snapshot("settle", alive=2, reloading=1 <= i <= 13)
        else:
            yield "gun_stop", dict(p, fired=True, births=1)
            yield snapshot("settle", 1, 1)
        for _ in range(3):
            yield snapshot("settle")
        yield "owner_quiet", dict(p, epoch=1, zeros=3, births=1,
                                  valid=True, reloadSeen=bsg, reloading=False)
        yield snapshot("owner_wait")
    else:
        if leased:
            yield "client_sync_witness", dict(caseId=case, version=2, pickupObjectId=gun, remoteSlot=slot,
                                              route="muzzle_lease", entityId=-52, visualId=-53, handId=-51, operationId=5)
        else:
            yield "client_sync_witness", dict(caseId=case, version=2, pickupObjectId=gun, remoteSlot=slot,
                                              route="shot77", entityId=1, visualId=-91)
            for _ in range(36):
                yield snapshot("drain", alive=1)
            yield snapshot("drain")
        yield "tail_begin", dict(p, epoch=1)
        for i in range(20):
            yield snapshot("tail", alive=int(not bsg and i < 5))
        yield snapshot("final")
        yield "tail_end", dict(p, epoch=1, realMs=2100, simMs=950, valid=True, presented=True,
                               alive=0, muzzle=0, zeros=20 if bsg else 15)
        yield snapshot("late")
    yield "gun_decision", dict(p, epoch=1, outcome="clear")
    yield "gun_end", dict(p, status="ok", cleaned=True, fired=role == actor, elapsedMs=5000, effectivePickupObjectId=gun)


def pickups(role):
    bound = None
    for kind, fields in legacy.key_cases(role):
        p = dict(fields)
        if "actorSlot" in p:
            p.update(playerEmitter=51, actorSlot=SLOT if p["actor"] == "client" else 0)
        if p.get("slot") == 1:
            p["slot"] = SLOT
        if kind == "pickup_bound":
            bound = p
        if kind == "pickup_audio":
            p = dict(bound, **p, emitterId=51, callChain=bound["netId"])
        yield kind, p
    for net, actor in enumerate(reg.ROLES, 5):
        local = actor == role
        slot = 0 if actor == "host" else SLOT
        p = dict(caseId="pickup_74_" + actor, index=2, phase=actor, actor=actor, actorSlot=slot, pickupObjectId=74,
                 hostNetId=net, clientNetId=net, netId=net, targetNetId=net, objectId=-net, ownership="shared",
                 kind="coin", domain="coin", playerEmitter=55)
        yield "case_begin", p
        yield "pickup_bound", dict(p, before=20, amount=50, visible=True)
        if local:
            yield "pickup_attempt", p
            yield "pickup_contact", dict(p, path="collision")
            yield "pickup_audio", dict(p, role=role, emitterId=55, callChain=net, executedOriginal=True,
                                       playingId=0, eventName="Play_OBJ_coin_large_01")
        if role == "host":
            yield "pickup_commit", dict(p, slot=slot, commitSeq=net)
        yield "pickup_observed", dict(p, contact=local, presentBefore=True, value=70, visible=False,
                                      alive=False, retired=True, changed=True, lostView=True)
        yield "pickup_cleanup", dict(p, value=70, clean=True, removalSeen=True)
        yield "case_end", dict(p, status="ok")


def events(role):
    yield "probe_awake", {}
    yield "pickup_probe_ready", {}
    yield "pickup_audio_ready", dict(version=2, overloads=6)
    yield "client_sync_capability", READY
    yield "reg5_begin", dict(IDENTITY, clientSlot=SLOT)
    for gun, actor in reg.GUNS:
        yield from gun_leg(role, gun, actor)
    yield from pickups(role)
    for i, tag in enumerate(reg.TRIALS, 1):
        kind, name = tag.split("-", 1)
        yield "reg4_case_begin", dict(tag=tag)
        wire, obj = (i-1) * 2, i * 100 + int(role == "host")
        if kind == "mask":
            yield from legacy.mask_events(role, name, 0 if name == "host" else SLOT)
        else:
            yield "reg4_target", dict(tag=tag, guid=name if kind == "bat" else reg.four.NORMAL, wire=wire,
                                      object=obj, active=True, gone=False, collidable=True, registered=True, preloaded=False)
            if kind == "bat":
                for n in range(10):
                    yield "reg4_body", dict(tag=tag, wire=wire, object=obj, body=11, library=12, animator=13,
                                            valid=True, visible=True, sameCollection=True, currentFrame=n%2, frames=2,
                                            spriteId=20+n%2, expectedId=20+n%2, playing=True, paused=False,
                                            simMs=n * 100, clip="fly", wrap="PingPong", fps=10)
            else:
                yield "reg4_target", dict(tag=tag+"-hidden", guid=reg.four.HIDDEN, wire=wire+1, object=obj+1,
                                          active=False, gone=True, collidable=False, registered=False, preloaded=True)
                if role == name:
                    s = dict(tag=tag, shotId=5, owned=True, first=obj, hiddenQueued=0, unexpected=0, hiddenNearer=True,
                             normalHit=True, retired=True, moves=5, gathers=1, fixture=True)
                    if kind == "glaive":
                        yield "reg4_glaive", dict(s, count=1, gunId=656, flightMs=900)
                    else:
                        if kind == "homing":
                            # Earlier plain shots are not evidence for the proc that did hit.
                            ids = dict(tag=tag, shotId=-71, modifierId=-72)
                            s.update(ids, hooked=True, births=3, itemCalls=3, changes=1, gathers=7)
                            yield "reg4_homing", dict(ids, stage="proc", pickupId=284, gunId=12, beforeRadius=0, radius=5)
                            yield "reg4_homing", dict(ids, stage="choice", target=obj, query=2, normalPresent=True,
                                                      hiddenDist2=1.25, normalDist2=9)
                            yield "reg4_homing", dict(ids, stage="hit", target=obj)
                            yield "reg4_homing", dict(ids, stage="destroy")
                        yield "reg4_selector", dict(s, pickupId=reg.SELECTORS[tag], acquired=True, used=True)
                if role == "host":
                    yield "reg4_health", dict(tag=tag, wire=wire, before=10, after=2, hiddenDamaged=False,
                                              damageEvents=1, hiddenDormant=True)
        yield "reg4_case_end", dict(tag=tag, clean=True)
    yield "reg5_end", dict(clientSlot=SLOT)
    yield "driver_milestone", dict(stage="scenario_done", detail="pickup_sweep")


def numbered(role, stream):
    return [dict(role=role, payload=dict(p), type=t, seq=i, frame=i, tMonoMs=i*100, room="castle", floor=1)
            for i, (t, p) in enumerate(stream, 1)]


def save(root, run, data):
    (root/"run.json").write_text(json.dumps(run), encoding="utf8")
    for role in reg.ROLES:
        (root/f"{role}.events.ndjson").write_text("".join(json.dumps(x)+"\n" for x in data[role]), encoding="utf8")
        for name in ("BepInEx", "unity"):
            (root/f"{role}.{name}.log").write_text("normal\n", encoding="utf8")


def gun_cli(root, data):
    for direction in ("host", "client", "both"):
        dest = root / direction
        shard = "shard_" + "a"*32
        d = dest/shard
        d.mkdir(parents=True)
        reduced = {}
        for role, rows in data.items():
            selected = []
            active = False
            for row in rows:
                t, p = row["type"], row["payload"]
                if t == "gun_begin":
                    active = direction in ("both", p["actor"])
                if active or t in ("probe_awake", "client_sync_capability", "driver_milestone"):
                    selected.append((t.replace("gun_begin", "case_begin").replace("gun_end", "case_end"), p))
                if t == "gun_end":
                    active = False
            reduced[role] = numbered(role, selected)
        save(d, dict(manifest(), scenario="gun_sweep", modSha256="abc"), reduced)
        ids = [177, 345, 21]
        (d/"checkpoint.json").write_text(json.dumps(dict(completedIds=ids, lastStage="done", directions=direction,
                                                       leg="host" if direction == "host" else "client")), encoding="utf8")
        state = dict(config=dict(ids=ids, directions=direction, seed=123, sha256="abc"),
                     attempts=[dict(dir=shard, ids=ids, completedIds=ids, exitCode=0, settled=True, residual=0)])
        code, result = guns.analyze(dest, state)
        check(code == 2 and result["YELLOW"] >= 2 and not result["RED"], (result, (dest/"sweep_report.md").read_text(encoding="utf8")))
        (d/"client.unity.log").write_text("System.DivideByZeroException", encoding="utf8")
        check(guns.analyze(dest, state)[0] == 1, "gun global log veto " + direction)

def main():
    data = {r: numbered(r, events(r)) for r in reg.ROLES}

    def expect(raw, status, code="", run=None, launch=0):
        summary = reg.analyze(run or manifest(), raw, launch, seed=123)
        bad = [c for c in summary["cases"] if c["issues"]]
        check(summary["status"] == status and summary["exitCode"] == reg.pickup.EXIT[status]
              and (not code or code in json.dumps(summary)), (status, code, summary["issues"], bad[:2]))
        return summary

    result = expect(data, "GREEN")
    check(result["counts"] == {"GREEN": 22} and [x["caseId"] for x in result["cases"]] == reg.PLAN, result)

    def change(role, event, tag, update, status="RED", reason="", match=lambda p: True, duplicate=False):
        raw = deepcopy(data)
        rows, n = [], 0
        for row in raw[role]:
            p = row["payload"]
            if (row["type"] == event and (tag is None or p.get("caseId", p.get("tag")) == tag) and match(p)):
                n += 1
                if update is None:
                    continue
                p.update(update)
                if duplicate:
                    rows.append(deepcopy(row))
            rows.append(row)
        check(n > 0, (role, event, tag))
        for i, row in enumerate(rows, 1):
            row["seq"] = i
        raw[role] = rows
        return expect(raw, status, reason)

    for actor, peer in (("host", "client"), ("client", "host")):
        tag = "gun_21_" + actor
        proof = next(c["witness"] for c in result["cases"] if c["caseId"] == tag)
        check(proof["remoteFire"]["samples"] == 17 and proof["remoteFire"]["drawable"] == 0
              and proof["remoteDrain"]["samples"] == 37 and proof["remoteDrain"]["shot77"] == 1
              and proof["remoteDrain"]["drawable"] == 1 and proof["reloadSeen"]
              and proof["hit"]["seq"] < proof["remoteDrain"]["first"], proof)
        for bad_release in (dict(chargeReady=False), dict(released=False), dict(beforeRelease=1), dict(births=0)):
            change(actor, "gun_stop", tag, bad_release, "YELLOW", "CHARGED_RELEASE_UNPROVEN")
        for field in (dict(reloading=True), dict(valid=False)):
            change(actor, "owner_quiet", tag, field, "YELLOW", "OWNER_QUIET_UNPROVEN")
        for phase in ("settle", "owner_wait"):
            change(actor, "shot_census", tag, dict(reloading=True), "YELLOW", "OWNER_QUIET_UNPROVEN",
                   match=lambda p: p["phase"] == phase and not p["alive"])
        change(peer, "shot_census", tag, dict(drawable=0), "YELLOW", "POST_RELEASE_PRESENTATION_UNPROVEN",
               match=lambda p: p["phase"] == "drain")
        change(peer, "tail_end", tag, dict(presented=False), "YELLOW", "UNPROVEN_REMOTE_GATE")
        change(peer, "client_sync_witness", tag, None, "YELLOW", "NO_REMOTE_PRESENTATION")
        late_hit = deepcopy(data)
        rows = late_hit[peer]
        hit = next(x for x in rows if x["type"] == "client_sync_witness" and x["payload"]["caseId"] == tag)
        tail = next(x for x in rows if x["type"] == "tail_begin" and x["payload"]["caseId"] == tag)
        rows.remove(hit)
        rows.insert(rows.index(tail) + 1, hit)
        late_hit[peer] = numbered(peer, ((x["type"], x["payload"]) for x in rows))
        expect(late_hit, "RED", "LATE_REMOTE_WITNESS")

    # Three owner zeros and a real post-release shot are not a released tail.
    fifth = {}
    for role in reg.ROLES:
        prefix = []
        for event, p in events(role):
            if p.get("caseId") == "gun_21_host":
                if event == "owner_quiet":
                    event, p = "owner_unproven", dict(p, valid=False)
                if event in ("tail_begin", "tail_end") or p.get("phase") in ("owner_wait", "tail", "final", "late"):
                    continue
                if event == "gun_decision":
                    p = dict(p, outcome="unproven")
            prefix.append((event, p))
            if event == "gun_end" and p["caseId"] == "gun_21_host":
                break
        prefix.append(("reg5_abort", dict(after="gun_21_host", clientSlot=SLOT)))
        prefix.append(("driver_milestone", dict(stage="scenario_done", detail="pickup_sweep")))
        fifth[role] = numbered(role, prefix)
    aborted = expect(fifth, "YELLOW", "OWNER_QUIET_UNPROVEN")
    bsg = aborted["cases"][4]
    check(aborted["notRun"] == reg.PLAN[5:] and bsg["witness"]["reloadSeen"] is True
          and bsg["witness"]["remoteDrain"]["shot77"] == 1 and "tail" not in bsg["witness"]
          and "TAIL_NOT_RELEASED" in json.dumps(bsg), bsg)

    # Archived first-leg shape: the peer received native shots but the old probe
    # never witnessed VFX. No reg5_end and no pickups are not slot conflicts.
    truncated = {}
    for role in reg.ROLES:
        prefix = []
        for event, p in events(role):
            p = dict(p)
            if event == "reg5_begin":
                p.pop("clientSlot")
            if event == "client_sync_witness":
                continue
            if event == "shot_census" and role == "client":
                p.update(muzzleSeen=False, muzzle=0, shadow=1 if p["phase"] == "fire" else 0)
                p.pop("sourceShot")
                p.pop("viewBound")
            if event == "gun_decision":
                p.update(outcome="unproven")
            prefix.append((event, p))
            if event == "gun_end":
                break
        prefix.append(("driver_milestone", dict(stage="scenario_done", detail="pickup_sweep")))
        truncated[role] = numbered(role, prefix)
    stopped = expect(truncated, "YELLOW", "NO_REMOTE_PRESENTATION")
    check(stopped["notRun"] == reg.PLAN[1:] and "TAIL_NOT_RELEASED" in json.dumps(stopped["cases"][0])
          and stopped["cases"][0]["witness"]["remoteFire"]["shadow"] == 1, stopped)
    check(all(k not in json.dumps(stopped["issues"]) for k in
              ("gun identity differs", "Inconsistent pickup actor slot")), stopped["issues"])
    check("incomplete or unordered" in json.dumps(stopped["issues"]), stopped["issues"])
    for role in reg.ROLES:
        next(x["payload"] for x in truncated[role] if x["type"] == "reg5_begin")["clientSlot"] = SLOT
        truncated[role].insert(-1, dict(truncated[role][-1], type="reg5_abort",
                                       payload=dict(after="gun_177_host", clientSlot=SLOT)))
        truncated[role][-1]["seq"] += 1
    expect(truncated, "YELLOW", "suite stopped after gun_177_host")
    wrong_slot = deepcopy(data)
    for role in reg.ROLES:
        for row in wrong_slot[role]:
            if row["type"] in ("reg5_begin", "reg5_end"):
                row["payload"]["clientSlot"] = SLOT + 1
    mismatch = expect(wrong_slot, "RED", "gun identity differs from suite")
    check("Inconsistent pickup actor slot" in json.dumps(mismatch["issues"]), mismatch["issues"])
    change("client", "reg5_end", None, None, "YELLOW", "client end: expected 1")
    change("client", "client_sync_witness", "gun_177_host", dict(route="muzzle_beam"), "GREEN")
    for wrong in (dict(handId=0), dict(operationId=0), dict(operationId=65536), dict(pickupObjectId=345)):
        change("client", "client_sync_witness", "gun_177_host", wrong, reason="WRONG_REMOTE_WITNESS")
    for wrong in (dict(visualId=0), dict(entityId=0)):
        change("client", "client_sync_witness", "gun_177_host", wrong, reason="INVALID_COUNT_IDENTITY")
    change("host", "client_sync_witness", "gun_21_client", dict(route="muzzle_lease", handId=10, operationId=1),
           reason="WRONG_REMOTE_WITNESS")
    change("client", "client_sync_witness", "gun_177_host", dict(route="shadow_projectile"),
           "YELLOW", "CONTINUOUS_MUZZLE_UNSEEN")
    change("host", "shot_census", "gun_345_client", dict(sourceShot=0), "YELLOW", "REMOTE_PROJECTILE_UNPROVEN")
    change("host", "shot_census", "gun_177_client", dict(shadow=0), "YELLOW", "REMOTE_PROJECTILE_UNPROVEN")
    for phase in ("final", "late"):
        change("client", "shot_census", "gun_177_host", dict(viewBound=False), "YELLOW",
               "REMOTE_HAND_BINDING_LOST", match=lambda p: p["phase"] == phase)
    change("client", "shot_census", "gun_177_host", dict(muzzleSeen=False), "YELLOW", "CONTINUOUS_MUZZLE_UNSEEN")
    change("client", "tail_end", "gun_177_host", dict(presented=False), "YELLOW", "UNPROVEN_REMOTE_GATE")

    def leak(role, tag, field):
        raw = deepcopy(data)
        for x in raw[role]:
            p = x["payload"]
            if p.get("caseId") == tag and (p.get("phase") == "final" or x["type"] == "tail_end"):
                p[field] = 1
        expect(raw, "RED", "RESIDUAL_PROJECTILE" if field == "alive" else "RESIDUAL_MUZZLE_VFX")
        return raw

    bad = leak("host", "gun_177_client", "alive")
    leak("host", "gun_177_client", "muzzle")
    leak("client", "gun_345_host", "muzzle")
    leak("host", "gun_21_client", "alive")
    change("host", "shot_census", "gun_177_client", dict(alive=1), reason="RESIDUAL_PROJECTILE",
           match=lambda p: p.get("phase") == "late")
    change("client", "shot_census", "gun_345_host", dict(muzzle=1), reason="RESIDUAL_MUZZLE_VFX",
           match=lambda p: p.get("phase") == "late")
    no_leg = {r: numbered(r, [(t,p) for t,p in events(r) if p.get("caseId") != "gun_177_client"])
              for r in reg.ROLES}
    expect(no_leg, "YELLOW", "MISSING_gun_begin")
    change("host", "shot_census", "gun_177_client", dict(drawable=1), reason="RESIDUAL_PROJECTILE",
           match=lambda p: p.get("phase") == "final")
    change("host", "client_sync_witness", "gun_177_client", dict(remoteSlot=0), reason="WRONG_REMOTE_WITNESS")
    missing = change("client", "owner_quiet", "gun_177_client", None, "YELLOW", "OWNER_QUIET_UNPROVEN")
    change("host", "tail_end", "gun_177_client", dict(realMs=1999), "YELLOW", "TAIL_WINDOW_UNPROVEN")
    change("host", "client_sync_witness", "gun_177_client", None, "YELLOW", "NO_REMOTE_PRESENTATION")
    change("host", "shot_census", "gun_177_client", dict(hidden=1), "YELLOW", "TAIL_NOT_STABLY_CLEAR",
           match=lambda p: p.get("phase") == "final")
    change("host", "client_sync_capability", None, None, "YELLOW", "G1_CAPABILITY")
    change("client", "gun_end", "gun_177_client", dict(cleaned=False))
    for guid in reg.four.BATS:
        tag = "bat-" + guid
        change("client", "reg4_body", tag, dict(spriteId=20, expectedId=20, currentFrame=0, childVisible=True,
                                               childAnimated=True), reason="ROOT_FROZEN")
        change("client", "reg4_body", tag, None, "YELLOW")
        change("client", "reg4_body", tag, dict(expectedId=1), reason="INVALID_ROOT_POSE")
    # The first two changes must not hide a later sustained stall.
    late = deepcopy(data)
    first_tag = "bat-" + next(iter(reg.four.BATS))
    for x in late["client"]:
        p = x["payload"]
        if x["type"] == "reg4_body" and p["tag"] == first_tag and p["simMs"] >= 200:
            p.update(currentFrame=0, spriteId=20, expectedId=20)
    expect(late, "RED", "ROOT_FROZEN")
    for pid in (67, 147, 74):
        for role in reg.ROLES:
            case = f"pickup_{pid}_{role}"
            change(role, "pickup_audio", case, dict(eventName="Play_OBJ_coin_small_01"), reason="WRONG_PICKUP_AUDIO")
            change(role, "pickup_audio", case, dict(role="observer"))
            change(role, "pickup_audio", case, dict(emitterId=999), reason="WRONG_PICKUP_EMITTER")
            change(role, "pickup_audio", case, dict(netId=999))
            change(role, "pickup_audio", case, None, reason="PICKUP_AUDIO_COUNT")
            change(role, "pickup_audio", case, {}, duplicate=True)
            change(role, "pickup_audio", case, dict(executedOriginal=False))
    change("client", "pickup_audio_ready", None, None, "YELLOW", "PICKUP_AUDIO_HOOK")
    raw = deepcopy(data)
    i = next(i for i,x in enumerate(raw["host"]) if x["type"] == "pickup_bound"
             and x["payload"]["caseId"] == "pickup_74_client")
    raw["host"].insert(i+1, dict(raw["host"][i], type="pickup_audio"))
    for i, row in enumerate(raw["host"], 1):
        row["seq"] = i
    expect(raw, "RED", "PICKUP_AUDIO_COUNT")
    for tag in reg.SELECTORS:
        change("client", "reg4_selector", tag, dict(hiddenQueued=1), reason="DORMANT_LOCK")
        change("client", "reg4_selector", tag, dict(moves=0), "YELLOW")
        change("client", "reg4_selector", tag, None, "YELLOW")
        change("host", "reg4_health", tag, dict(hiddenDamaged=True), reason="DORMANT_DAMAGE")
    tag = "homing-client"
    # The distinct #448 contract allows a stun without damage.
    stun = deepcopy(data)
    for role in reg.ROLES:
        for row in stun[role]:
            if row["payload"].get("tag") == "boomerang-client":
                if row["type"] == "reg4_selector":
                    row["payload"]["normalHit"] = False
                if row["type"] == "reg4_health":
                    row["payload"].update(after=10, damageEvents=0)
    expect(stun, "GREEN")
    # Replay the shape of the archived miss: a kill does not identify a homing shot.
    missed = deepcopy(data)
    missed["client"] = [x for x in missed["client"] if x["type"] != "reg4_homing"]
    for i, row in enumerate(missed["client"], 1):
        row["seq"] = i
        if row["type"] == "reg4_selector" and row["payload"]["tag"] == tag:
            row["payload"] = dict(tag=tag, pickupId=284, acquired=True, used=True, shotId=0, owned=False, gathers=0,
                                  moves=0, first=0, hiddenNearer=False, hiddenQueued=0, unexpected=0, normalHit=False,
                                  fixture=True, retired=False)
    for row in missed["host"]:
        if row["type"] == "reg4_health" and row["payload"]["tag"] == tag:
            row["payload"].update(before=17.25, after=0, damageEvents=4)
    check(expect(missed, "YELLOW", "HOMING_TRACE_INCOMPLETE")["counts"] == {"GREEN": 21, "YELLOW": 1}, "unproven kill")
    for key in ("shotId", "modifierId", "gathers", "births", "itemCalls", "changes", "first"):
        change("client", "reg4_selector", tag, {key: 0}, "YELLOW")
    for key in ("owned", "fixture", "hiddenNearer", "hooked", "normalHit", "retired", "acquired", "used"):
        change("client", "reg4_selector", tag, {key: False}, "YELLOW")
    for stage in ("proc", "choice", "hit", "destroy"):
        change("client", "reg4_homing", tag, None, "YELLOW", "HOMING_TRACE_INCOMPLETE",
               match=lambda p: p["stage"] == stage)
        change("client", "reg4_homing", tag, dict(shotId=19), "YELLOW", "HOMING_SHOT_OR_MODIFIER_MISMATCH",
               match=lambda p: p["stage"] == stage)
    for stage in ("choice", "hit"):
        change("client", "reg4_homing", tag, dict(target=-999), reason="DORMANT_LOCK",
               match=lambda p: p["stage"] == stage)
    for fields in (dict(query=0), dict(query=8), dict(normalPresent=False), dict(hiddenDist2=9), dict(hiddenDist2=10),
                   dict(modifierId=-81)):
        change("client", "reg4_homing", tag, fields, "YELLOW", match=lambda p: p["stage"] == "choice")
    change("client", "reg4_homing", tag, dict(beforeRadius=5), "YELLOW", match=lambda p: p["stage"] == "proc")
    change("client", "reg4_homing", tag, dict(pickupId=240), "YELLOW", match=lambda p: p["stage"] == "proc")
    change("client", "reg4_homing", tag, {}, "YELLOW", match=lambda p: p["stage"] == "hit", duplicate=True)
    out_of_order = deepcopy(data)
    stages = [x for x in out_of_order["client"] if x["type"] == "reg4_homing"]
    stages[1]["payload"], stages[2]["payload"] = stages[2]["payload"], stages[1]["payload"]
    expect(out_of_order, "YELLOW", "HOMING_TRACE_INCOMPLETE_OR_OUT_OF_ORDER")
    # Incomplete traces cannot mask an actual bad choice.
    stages[2]["payload"]["target"] = -999
    expect(out_of_order, "RED", "DORMANT_LOCK")
    change("client", "reg4_homing", tag, None, "YELLOW", "HOMING_TRACE_INCOMPLETE")
    change("client", "reg4_selector", tag, dict(gathers=2, moves=3), "YELLOW")
    change("client", "reg4_selector", tag, dict(unexpected=1), reason="DORMANT_LOCK")
    for fields in (dict(damageEvents=0), dict(after=10)):
        change("host", "reg4_health", tag, fields, "YELLOW", "Normal hit lacks host damage")
    change("host", "reg4_health", tag, dict(hiddenDormant=False), reason="DORMANT_DAMAGE")
    change("host", "reg4_health", tag, dict(wire=99), reason="Authority observed wrong target")
    for role, peer in (("host", "client"), ("client", "host")):
        change(role, "reg4_glaive", "glaive-" + role, dict(hiddenQueued=1))
        change(role, "reg4_glaive", "glaive-" + role, dict(flightMs=6001))
        mask = "mask-" + role
        change(peer, "reg4_body", mask, dict(invalidClip=True), reason="INVALID_GHOST_POSE")
        change(peer, "reg4_body", mask, dict(library=8), match=lambda p: p["stage"] == "restore")
        change(peer, "reg4_body", mask, None, "YELLOW", match=lambda p: p["stage"] == "roll")
        change(role, "reg4_actor_pose", mask, None, "YELLOW")
        change(role, "driver_milestone", None, None, "YELLOW")
        raw = deepcopy(data)
        raw[role].append(dict(type="unity_error", payload={"message":"System.DivideByZeroException"},
                              seq=len(raw[role])+1, role=role))
        check(expect(raw, "RED")["counts"] == {"RED":22}, "Global exception veto")
        raw = deepcopy(data)
        raw[role].append(dict(type="probe_hook_warn", payload={"hook":"event_queue"}, seq=len(raw[role])+1, role=role))
        expect(raw, "YELLOW")
        run = manifest()
        run["roles"][role]["exitCode"] = 7
        expect(data, "RED", run=run)
    expect(data, "RED", launch=9)
    expect(data, "RED", run=dict(manifest(), residualEtgCount=1))
    expect(data, "RED", run=dict(manifest(), runnerError="launcher failed"))
    expect(data, "YELLOW", run=dict(manifest(), seed=2))
    check(missing["counts"].get("YELLOW",0) > 0, "missing proof")
    with tempfile.TemporaryDirectory(prefix="reg5-") as temp:
        root = Path(temp)
        gun_cli(root, data)
        catalog = root/"catalog.json"
        catalog.write_text("{}", encoding="utf-8")
        for route, launch, code in (("host", 0, 2), ("client", 0, 2), ("host", 9, 1)):
            # A bare shadow count without a window is never sufficient on either end.
            streams = {r: numbered(r, [
                ("item_sync_end", dict(caseId="passive_284", shadowProj=int(r == route))),
                ("case_end", dict(caseId="passive_284", acquired=True, cleaned=True)),
                ("driver_milestone", dict(stage="scenario_done"))]) for r in reg.ROLES}
            save(root, dict(manifest(), scenario="item_sweep"), streams)
            result = subprocess.run([sys.executable, "-I", "-S", "-B", str(HERE/"analyze_item_sweep.py"),
                "--run-dir", str(root), "--catalog", str(catalog), "--specs", "passive:284", "--actor-role", "client",
                "--launcher-exit", str(launch), "--seed", "123"], capture_output=True)
            check(result.returncode == code, ("item", route, launch, result.returncode, result.stderr))
        for raw, launch, code in ((data, 0, 0), (bad, 0, 1), (data, None, 2), (truncated, 0, 2)):
            save(root, manifest(), raw)
            args = [sys.executable, "-I", "-S", "-B", str(HERE/"analyze_regression_5bugs.py"), "--run-dir", str(root)]
            if launch is not None:
                args.extend(["--launcher-exit", str(launch)])
            result = subprocess.run(args, capture_output=True)
            check(result.returncode == code and (root/"regression_5bugs_report.md").exists()
                  and json.loads((root/"regression_5bugs_summary.json").read_text(encoding="utf8"))["exitCode"] == code,
                  (result.returncode, code, result.stderr[:1500]))
            if raw is data and launch == 0:
                report = (root/"regression_5bugs_report.md").read_text(encoding="utf8")
                check("#284: hooked=True, births=3, itemCalls=3, changes=1, shotId=-71" in report, report)
                check(report.count("Remote charge (fire): 17 samples") == 2
                      and report.count("Remote post-release (drain): 37 samples") == 2
                      and report.count("shot77=1") == 2, report)
            if raw is truncated:
                report = (root/"regression_5bugs_report.md").read_text(encoding="utf8")
                check("No case events (21)" in report and "shadow=1" in report
                      and "identity differs" not in report and "Inconsistent pickup actor" not in report, report)
    print(f"PASS {CHECKS} offline checks; 22 paired cases; no game or deployment")


if __name__ == "__main__":
    main()
