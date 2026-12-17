"""Offline only. Run: python -I -S -B test_regression_4bugs.py"""
from copy import deepcopy
import json
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import analyze_regression_4bugs as reg
import sweep_gates as gates

checks = 0


def expect(ok, why):
    global checks
    if not ok:
        raise AssertionError(str(why)[:1800])
    checks += 1


def manifest(scenario="pickup_sweep"):
    return dict(scenario=scenario, seed=123, mode="headless", roles={r: {"exitCode": 0} for r in reg.ROLES},
                residualEtgCount=0, pickupIds=reg.KEYS)


def stream(role, events):
    return [dict(type=t, payload=p, seq=n, role=role, floor=1, room="castle", frame=n)
            for n, (t, p) in enumerate(events, 1)]


def key_cases(role):
    for n, (index, pid, actor, case) in enumerate(reg.pickup.phases(reg.KEYS), 1):
        acting, slot = role == actor, int(actor == "client")
        oid = -100 - n
        common = dict(caseId=case, index=index, phase=actor, actor=actor, pickupObjectId=pid,
                      kind="key", ownership="shared", domain="pickup", hostNetId=n, clientNetId=n,
                      netId=n, targetNetId=n, actorSlot=slot, objectId=oid)
        yield "case_begin", common
        yield "pickup_snapshot", dict(common, stage="bound", ratKeys=0, keyBullets=n, hasGottenKeyThisRun=True)
        yield "pickup_bound", dict(common, amount=1, numberKeyBullets=1, before=n, visible=True)
        if acting:
            yield "pickup_attempt", common
            yield "pickup_contact", dict(objectId=oid, pickupObjectId=pid, path="collision")
            yield "pickup_audio", dict(eventName=reg.pickup.KEY_SOUND, role=role, playingId=0, executedOriginal=True)
        yield "pickup_commit" if role == "host" else "pickup_remove", dict(netId=n, slot=slot, domain="pickup")
        yield "pickup_snapshot", dict(common, stage="observed", ratKeys=0, keyBullets=n+1, hasGottenKeyThisRun=True)
        yield "pickup_observed", dict(common, value=n+1, visible=False, alive=False, retired=True,
                                      presentBefore=True, contact=acting, changed=True, lostView=True)
        yield "pickup_key_native", dict(common, proved=True, ordinaryBefore=n, ordinaryAfter=n+1, ratBefore=0, ratAfter=0,
                                        poolBefore=n, poolAfter=n+1, versionBefore=n, versionAfter=n+1,
                                        gotKeyBefore=True, gotKeyAfter=True, worldGone=True, numberKeyBullets=1)
        yield "pickup_cleanup", dict(common, value=n+1, clean=True, removalSeen=True)
        yield "case_end", dict(common, status="ok")


def bodies(tag, clip, **extra):
    for frame in range(4):
        yield "reg4_body", dict(tag=tag, body=12, animator=13, currentFrame=frame, frames=4, playing=True,
                                paused=False, fps=9, clip=clip, sameCollection=True, spriteId=10+frame,
                                expectedId=10+frame, **extra)


def suite(role):
    yield "probe_awake", {}
    yield "pickup_probe_ready", {}
    yield "reg4_begin", dict(run="pair", roomKey="2|3", seed=123)
    yield from key_cases(role)
    for n, tag in enumerate(reg.PLAN, 1):
        kind, name = tag.split("-", 1)
        yield "reg4_case_begin", dict(tag=tag)
        wire, oid = n*2, n*10 + int(role == "host")
        if kind != "mask":
            yield "reg4_target", dict(tag=tag, guid=name if kind == "bat" else reg.NORMAL, wire=wire, object=oid,
                                      active=True, gone=False, registered=True, preloaded=False, collidable=True)
        if kind == "bat":
            yield from bodies(tag, "fly", library=2, wire=wire, object=oid)
        if kind == "glaive":
            yield "reg4_target", dict(tag=tag+"-hidden", guid=reg.HIDDEN, wire=wire+1, object=oid+2,
                                      active=False, gone=True, registered=False, preloaded=True, collidable=False)
            if role == name:
                yield "reg4_glaive", dict(tag=tag, gunId=656, shotId=20, first=oid, count=1, gathers=1,
                                          moves=10, normalHit=True, hiddenQueued=0, unexpected=0, owned=True,
                                          fixture=True, hiddenNearer=True, retired=True, flightMs=700)
            if role == "host":
                yield "reg4_health", dict(tag=tag, wire=wire, before=10, after=1, damageEvents=1, hiddenDormant=True)
        if kind == "mask":
            slot = int(name == "client")
            if role == name:
                yield "reg4_mask", dict(tag=tag, slot=slot, pickupId=607, picked=True, distance=3, rolled=True, dropped=True)
            else:
                for stage in reg.STAGES:
                    masked = stage not in ("base", "restore")
                    yield from bodies(tag, stage, library=8 if masked else 3, masked=masked, ghost=9, stage=stage, slot=slot)
        yield "reg4_case_end", dict(tag=tag, clean=True)
    yield "reg4_end", dict(clientSlot=1)
    yield "driver_milestone", dict(stage="scenario_done", detail="pickup_sweep")


def posed(tag, clip, **extra):
    for n, (_, p) in enumerate(bodies(tag, clip, **extra)):
        yield dict(p, simMs=n * 100, visible=True, valid=True, inLibrary=True, texture=True, wrap="Loop")


def mask_events(role, actor, slot):
    tag = "mask-" + actor
    for stage in (*reg.STAGES, "rewalk"):
        worn = stage in ("wear", "walk", "roll")
        if role == actor:
            yield "reg4_actor_pose", dict(stage=stage, requestedMask=worn, slot=slot, tag=tag)
        else:
            for p in posed(tag, stage, library=8 if worn else 3, masked=worn, ghost=9, stage=stage, slot=slot):
                yield "reg4_body", p
    if role == actor:
        yield "reg4_mask", dict(tag=tag, slot=slot, pickupId=607, picked=True, distance=3, rolled=True, dropped=True)


def other_suite(kind, role):
    if kind == "item":
        yield "case_begin", dict(caseId="passive_607")
        yield from mask_events(role, "host", 0)
        yield "item_sync_end", dict(caseId="passive_607", companionSpawned=1, companionDestroyed=1)
        yield "case_end", dict(caseId="passive_607", acquired=True, cleaned=True, actorSlot=0)
    if kind == "enemy":
        base = dict(guid=reg.NORMAL, wireId=7, residualIds=[], childrenLeft=0, sealedBefore=False, sealedAfter=False,
                    sameDungeon=True, objectDestroyed=True, unregistered=True, wireRetired=True, removed=True)
        for p in posed("enemy", "run", library=2, guid=reg.NORMAL, wireId=7, object=25):
            yield "body_pose", p
        if role == "client":
            for i in (0, 1):
                yield "enemy_replica_sample", dict(base, ordinal=i, valid=True,
                                                   nodes=[dict(nodeId=2, spriteId=2, child=True)])
            yield "enemy_sync_end", dict(base, seen=True, guidMatched=True, samples=2, bindSample=True,
                                         childVisible=True, frameChanged=False)
        yield "case_end", dict(base, spawned=True)
    if kind == "synergy":
        recipe = dict(synergyIndex=9, primaryGunId=2, partnerId=3)
        yield "case_begin", recipe
        if role == "client":
            yield "client_synergy_obs", dict(recipe, observedPrimaryGuns=[2], observedSecondaryGuns=[],
                                             shadowProjGuns={"2": 1}, shadowBeamGuns={}, shot77Guns={},
                                             mesh79Count=0, clientHoverCount=0)
        yield "case_end", dict(recipe, baselineActive=False, synergyActive=True, deactivated=True, cleaned=True,
                               status="ok", baseEffId=2, synEffId=2, hostSecondaryId=-1, hostHoverCount=0,
                               hostBeamCount=0, baseProjCount=1, synProjCount=2)
    yield "driver_milestone", dict(stage="scenario_done")


NATIVE_MESSAGES = (
    "async loading bank id: 393239870",
    "[Steamworks.NET] SteamAPI_Init() failed. Refer to Valve's documentation or the comment above this line for more information.",
    "Failed to load 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/EtG_Data/Plugins/XInputInterface32.dll', "
    "expected x64 architecture, but was x86 architecture. You must recompile your plugin for x64 architecture.",
    "No mid game save found", "Doing startup foyer checks!", "Something is attempting to get a NONE save flag!",
    "INSTANTIATING AMMONOMICON ???", "Deregistering an unregistered interactable. Talk to Brent.",
    "Material doesn't have a float or range property '_StencilVal'", "SETTING GLOBAL RUN SEED TO: 892748981",
    "DOING STARTUP SEED DATA", "DELETING CURRENT MID GAME SAVE",
)


def native_rows(role, messages):
    rows = []
    for frame, msg in enumerate(messages, 1):
        for kind, p in (("bepinex_error", dict(message=msg)), ("unity_error", dict(message=msg, level="Error", stack=""))):
            rows.append(dict(type=kind, payload=p, role=role, seq=len(rows)+1, frame=frame, floor=0, room=None))
    return rows


def check_diagnostics(root):
    def noise():
        return gates.HeadlessNoise("headless")

    rows = native_rows("host", NATIVE_MESSAGES)
    expect(noise().events(rows) == set(range(24)), "all observed native mirrors")
    for mode in (None, "desktop"):
        expect(not gates.HeadlessNoise(mode).events(rows), mode)
    pair = rows[:2]
    expect(not noise().events(pair[:1]), "unattributed BepInEx event")
    for level in ("Exception", "Assert", "Fatal"):
        bad = deepcopy(pair)
        bad[1]["payload"]["level"] = level
        expect(not noise().events(bad), level)
    for source in ("EtgMultiplayer", "EtgLabDriver", "other"):
        bad = deepcopy(pair)
        bad[0]["payload"]["source"] = source
        expect(0 not in noise().events(bad), source)
    bad = deepcopy(pair)
    bad[1]["payload"]["stack"] = "System.NullReferenceException"
    expect(not noise().events(bad), "nonempty Unity stack")
    late = [dict(type="driver_milestone", payload=dict(stage="lobby_synced"))] + pair
    expect(not noise().events(late), "startup already over")
    for msg in ("unknown error", "System.DivideByZeroException", "InvalidOperationException",
                "async loading bank id: unknown", "SETTING GLOBAL RUN SEED TO: unknown", "No mid game save found!"):
        expect(not noise().events(native_rows("host", [msg])), msg)
    # Exercise raw log grading independently of the event stream.
    (root / "run.json").write_text(json.dumps(manifest()), encoding="utf-8")
    (root / "host.events.ndjson").write_text(json.dumps(dict(rows[0], type="probe_awake", payload={})), encoding="utf-8")
    (root / "host.unity.log").write_text("normal", encoding="utf-8")
    for prefix in ("[Error  :EtG Multiplayer]", "[Error  :ETG Test Lab Driver]", "[Error  :Other]",
                   "[Fatal  : Unity Log]", "[Assert : Unity Log]"):
        (root / "host.BepInEx.log").write_text(prefix+" "+NATIVE_MESSAGES[0], encoding="utf-8")
        expect(len(gates.read_role(root, "host")[1]) == 1, prefix)
    gate = noise()
    expect(len(gate.events(native_rows("host", [gates.BRENT]*2))) == 4
           and not gate.log("[Error  : Unity Log] " + gates.BRENT, 5), "Brent budget shared across sinks")


def cli(root, kind, raw, mode, code):
    def put(name, obj):
        (root / name).write_text(json.dumps(obj), encoding="utf-8")
    put("run.json", manifest() if kind in ("pickup", "regression") else manifest(kind+"_sweep"))
    put("catalog.json", {"synergies": [dict(index=9, nameKey="fixture", linkedProcessorTypes=[])]})
    put("synergy_specs.json", {"launcherExit": 0, "specs": "9:2:3"})
    for role, rows in raw.items():
        if mode == "native":
            prefix = native_rows(role, NATIVE_MESSAGES)
            rows = prefix + [dict(row, seq=row["seq"]+len(prefix)) for row in rows]
        data = "".join(json.dumps(row) + "\n" for row in rows)
        if mode == "badline" and role == "client":
            data += "{bad-json\n"
        if mode == "event" and role == "host":
            data += json.dumps(dict(type="unity_error", payload={"message": "DOING STARTUP SEED DATA"},
                                    seq=len(rows)+1, role=role)) + "\n"
        (root / (role+".events.ndjson")).write_text(data, encoding="utf-8")
        for log in ("unity", "BepInEx"):
            value = "System.DivideByZeroException: test" if role == "client" and mode == log else "normal"
            if mode == "native" and log == "BepInEx":
                value = "\n".join("[Error  : Unity Log] " + msg for msg in NATIVE_MESSAGES)
            (root / (role+"."+log+".log")).write_text(value, encoding="utf-8")
    script = "regression_4bugs" if kind == "regression" else kind + "_sweep"
    args = [sys.executable, "-I", "-S", "-B", str(HERE / ("analyze_"+script+".py")), "--run-dir", str(root)]
    if kind in ("item", "enemy", "synergy"):
        args += ["--catalog", str(root / "catalog.json")]
    args += {"item": ["--specs", "passive:607"], "enemy": ["--guids", reg.NORMAL]}.get(kind, [])
    result = subprocess.run(args, capture_output=True)
    file = "synergy_report.json" if kind == "synergy" else script+"_summary.json"
    expect(result.returncode == code and (root / file).exists(),
           (kind, mode, result.stdout, result.stderr))
    rows = json.loads((root / file).read_text(encoding="utf-8"))["cases"]
    expect(rows and all(x.get("verdict", x.get("status")) == ("GREEN" if code == 0 else "RED")
                        for x in rows), (kind, mode, rows[:1]))


def main():
    sample = {r: stream(r, suite(r)) for r in reg.ROLES}

    def mutation(role, event, fields, match=lambda p: True):
        raw = deepcopy(sample)
        selected = [r for r in raw[role] if r["type"] == event and match(r["payload"])]
        if not selected:
            raise AssertionError(("No selected row", role, event))
        for row in selected:
            row["payload"].update(fields)
        result = reg.analyze(manifest(), raw)
        expect(result["status"] != "GREEN", (role, event, fields))

    for role in reg.ROLES:
        for event in ("unity_error", "bepinex_error", "Exception", "Assert", "Fatal", "DivideByZeroException",
                      "probe_overflow", "probe_drop", "driver_error", "log_error", "runtime_exception"):
            raw = deepcopy(sample)
            raw[role].append(dict(type=event, payload={}, role=role, seq=len(raw[role])+1))
            expect(reg.analyze(manifest(), raw)["counts"] == {"RED": 12}, (role, event))
        for attr in (dict(eventName="other"), dict(executedOriginal=False), dict(playingId=-1),
                     dict(role="wrong"), dict(playingId=False)):
            mutation(role, "pickup_audio", attr)
        for pid in reg.KEYS:
            for count in (0, 2):
                rows = list(suite(role))
                index = [i for i, (t, _) in enumerate(rows) if t == "pickup_audio"][reg.KEYS.index(pid)]
                rows[index:index+1] = [rows[index]] * count
                result = reg.analyze(manifest(), dict(sample, **{role: stream(role, rows)}))
                expect(result["status"] == ("RED" if count else "YELLOW"), (role, pid, count))
        mutation(role, "pickup_key_native", dict(poolAfter=500))
        mutation(role, "pickup_key_native", dict(versionAfter=0))
        for attr in (dict(hiddenQueued=1), dict(unexpected=1), dict(normalHit=False), dict(flightMs=6001),
                     dict(retired=False), dict(first=0), dict(gathers=0), dict(moves=0), dict(owned=False),
                     dict(hiddenNearer=False)):
            mutation(role, "reg4_glaive", attr)
        mutation(role, "reg4_target", dict(gone=False), lambda p: p["guid"] == reg.HIDDEN)
        mutation(role, "reg4_target", dict(collidable=True), lambda p: p["guid"] == reg.HIDDEN)
        for attr in (dict(rolled=False), dict(picked=False), dict(distance=0), dict(dropped=False)):
            mutation(role, "reg4_mask", attr)
        mutation(role, "reg4_body", dict(library=8), lambda p: p.get("stage") == "restore")
        mutation(role, "reg4_body", dict(masked=False), lambda p: p.get("stage") == "wear")
        for stage in ("walk", "roll"):
            mutation(role, "reg4_body", dict(currentFrame=0), lambda p: p.get("stage") == stage)
        mutation(role, "reg4_begin", dict(run="other"))
    for attr in (dict(damageEvents=0), dict(after=10), dict(hiddenDormant=False)):
        mutation("host", "reg4_health", attr)
    for guid in reg.BATS:
        for attr in (dict(spriteId=10, expectedId=10), dict(currentFrame=0), dict(fps=.00001),
                     dict(frames=1), dict(paused=True), dict(playing=False), dict(wire=0)):
            mutation("client", "reg4_body", attr, lambda p: p["tag"] == "bat-" + guid)
    for msg in ("System.DivideByZeroException", "[Fatal : Plugin]", "Assert", "Unity_Error", "BEPINEX_ERROR"):
        expect(gates.row_error({"type": "other", "payload": {"nested": {"message": msg}}}), msg)
    with tempfile.TemporaryDirectory(prefix="etg-reg4-offline-") as tmp:
        root = Path(tmp)
        check_diagnostics(root)
        for kind in ("item", "enemy", "synergy", "pickup", "regression"):
            raw = sample if kind in ("pickup", "regression") else {r: stream(r, other_suite(kind, r)) for r in reg.ROLES}
            for mode in ("ok", "native", "badline", "event", "unity", "BepInEx"):
                cli(root, kind, raw, mode, int(mode not in ("ok", "native")))
        for bad in (b"{}", b"null", b"\xff", b" ", b'{"a":1,"a":2}', b'{"v":1e999}', b'{"v":NaN}'):
            (root / "host.events.ndjson").write_bytes(bad + b"\n")
            _, issues = gates.read_role(root, "host")
            expect(any("ndjson:1" in i for i in issues), bad)
        (root / "host.unity.log").unlink()
        expect(any("host.unity.log" in e for e in gates.read_role(root, "host")[1]), "missing raw log")
    print(f"PASS {checks} offline checks (30 analyzer CLI runs); no game or deployment")


if __name__ == "__main__":
    main()
