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


def check_s6(root):
    import analyze_sweep as az
    from gun_coverage import check_veto_index, observations
    ids = list(range(720, 730))
    shard = "shard_" + "a" * 32
    folder = root / shard
    folder.mkdir()
    roles = ("host", "client")
    native = NATIVE_MESSAGES[2]
    clip = "Unable to find clip '' in library"
    cfg = dict(ids=ids, mode="desktop", seed=123, sha256="abc", directions="both", trace=False, gunslinger=False)
    attempt = dict(dir=shard, ids=ids, completedIds=ids, settled=True, residual=0, exitCode=0)
    def put(name, obj):
        (folder / name).write_text(json.dumps(obj), encoding="utf-8")
    put("checkpoint.json", dict(completedIds=ids, directions="both", leg="client", lastStage="done"))
    def fixture(role, change):
        rr = []
        def add(kind, **p):
            rr.append(dict(type=kind, role=role, seq=len(rr)+1, payload=p, floor=1,
                           room="castle", frame=len(rr)+100*(role=="client"), tMonoMs=len(rr)+1))
        def pair(msg, early=False, mutate=None):
            add("bepinex_error", message=msg)
            add("unity_error", message=msg, stack="", level="Error")
            for row in rr[-2:]:
                row.update(floor=-1 if early else 1, room=None if early else "castle",
                           frame=rr[-2]["frame"], tMonoMs=rr[-2]["tMonoMs"])
            if mutate == "one_ms":
                rr[-1]["tMonoMs"] += 1
            if mutate == "other_room":
                rr[-1]["room"] = "adjacent"
            if mutate == "same_source":
                rr[-1]["type"], rr[-1]["payload"] = "bepinex_error", {"message": msg}
            if mutate == "time_reversed":
                rr[-1]["tMonoMs"] -= 1
            if mutate == "two_ms":
                rr[-1]["tMonoMs"] += 2
            if mutate in ("late_frame", "late_clock"):
                for row in rr[-2:]:
                    row["frame" if mutate == "late_frame" else "tMonoMs"] += 10000
            if mutate == "forge":
                rr[-1]["frame"] += 1
            if mutate in ("Fatal", "Assert"):
                rr[-1]["payload"]["level"] = mutate
            if mutate == "stack":
                rr[-1]["payload"]["stack"] = "at Runtime.Call()"
        add("driver_milestone", stage="driver_started", detail="gun_sweep")
        add("probe_awake")
        if role == "host" and change not in ("729", "historical_non_veto"):
            pair(NATIVE_MESSAGES[1] if change == "steam" else native, True, change)
        if not (role == "client" and change == "no_lobby"):
            add("driver_milestone", stage="lobby_synced", detail="memberMask=3 foyerMask=3")
        add("driver_milestone", stage="floor1_loaded", detail="CASTLEGEON seed=123")
        for i, gun in enumerate(ids):
            for actor in roles:
                p = dict(run="r", actor=actor, pickupObjectId=gun, index=i, total=len(ids), caseId=f"gun_{gun}_{actor}")
                add("case_begin", **p)
                if gun == 729 and role == actor:
                    if change == "729":
                        for _ in range(11):
                            pair(clip)
                        add("neutral")  # can exchange with begin without moving or renumbering errors
                    elif change == "late":
                        pair(native)
                if not (change == "missing_end" and role == "client" and i == 0):
                    add("case_end", status="ok", **dict(p, run="other" if change=="wrong_run" and role=="client" else "r"))
        if change == "dependency" and role == "client":
            add("driver_error", message="controller input dependency failed")
        add("driver_milestone", stage="scenario_done", detail="gun_sweep")
        if change == "seq_gap" and role == "host":
            rr[-1]["seq"] += 1
        return rr
    for change in ("729", "startup", "steam", "late", "forge", "stack", "Fatal", "Assert",
                   "missing_end", "wrong_run", "seq_gap", "no_lobby", "peer_exit", "free_text",
                   "dependency", "wrong_receipt", "one_ms", "other_room", "same_source",
                   "time_reversed", "two_ms", "late_frame", "late_clock", "historical_non_veto"):
        cfg["mode"] = "headless" if change == "729" else "desktop"
        run = manifest("gun_sweep")
        run.update(mode=cfg["mode"], modSha256="abc")
        if change == "peer_exit":
            run["roles"]["client"]["exitCode"] = 1
        if change == "wrong_receipt":
            run["roles"]["host"]["eventsFile"] = "client.events.ndjson"
        put("run.json", run)
        for role in roles:
            rows = fixture(role, change)
            (folder / (role+".events.ndjson")).write_text("".join(json.dumps(r)+"\n" for r in rows), encoding="utf-8")
            (folder / (role+".unity.log")).write_text(native if change=="free_text" and role=="host" else "normal", encoding="utf-8")
            (folder / (role+".BepInEx.log")).write_text("normal", encoding="utf-8")
        state = dict(config=cfg, attempts=[attempt])
        az.write(root / "sweep_state.json", state)
        az.analyze(root, state)
        report = az.read(root / "sweep_report.json")
        orig = report["rawVetoIndex"]
        expect(len(orig) == report["summary"]["rawVetoCount"], change)
        for role in roles:
            _, errs = az.read_role(folder, role)
            check_veto_index(report, shard, role, errs)
        if change == "729":
            expect(len(orig) == len(report["caseIssues"]) == 44 and all(
                e["bucket"]=="caseIssues" and e["gun"]==729 and e["caseId"]=="gun_729_"+e["role"]
                and e["mirrorSeq"] and e["seq"]==e["line"] and clip in e["raw"] for e in orig), change)
            expect(all(sum(i["code"]=="DUO_VETO" for i in c["issues"]) ==
                       (44 if c["id"]==729 else 0) for c in report["cases"]), change)
            def reject_export(why):
                try:
                    list(observations([root]))
                except ValueError as error:
                    expect("attribution disagrees" in str(error), (why, str(error)))
                else:
                    raise AssertionError(why)
            good = list(observations([root]))
            expect(len(good)==20 and all(("DUO_VETO" in g["issues"]) == (g["id"]==729)
                                         for g in good), "source replay agrees with correct export")
            for change_field in ("color", "caseId"):
                forged = deepcopy(report)
                c = next(c for c in forged["cases"] if c["id"] == 729)
                if change_field == "color":
                    c["color"] = "GREEN"
                else:
                    for leg in c["legs"]:
                        leg["caseId"] = "gun_728_" + leg["actor"]
                az.write(root / "sweep_report.json", forged)
                reject_export("changed #729 " + change_field + " with intact evidence index")
            az.write(root / "sweep_report.json", report)
            src = folder / "host.events.ndjson"
            original = src.read_bytes()
            rows = [json.loads(line) for line in original.splitlines()]
            start = next(i for i,r in enumerate(rows) if r["type"]=="case_begin" and
                         r["payload"]["caseId"]=="gun_729_host")
            later = next(r for r in rows[start:] if r["type"]=="neutral")
            for key in ("type","payload"):
                rows[start][key], later[key] = later[key], rows[start][key]
            src.write_text("".join(json.dumps(r)+"\n" for r in rows), encoding="utf-8")
            reject_export("moved source window with unchanged error rows")
            _, moved = az.build_report(root, state)
            expect(sum(e["bucket"]=="shardIssues" for e in moved["rawVetoIndex"])==22 and
                   len(moved["caseIssues"])==22, "replay moves only 22 host records")
            src.write_bytes(original)
            forged = deepcopy(report)
            forged["startupDiagnostics"] = [dict(rawIndex=n, shard=shard, role=e["role"], seq=e["seq"],
                                                code="STARTUP_ENVIRONMENT_WARNING", color="YELLOW", detail=e["detail"])
                                            for n,e in enumerate(forged["rawVetoIndex"])]
            for e in forged["rawVetoIndex"]:
                e.update(bucket="startupDiagnostics", caseId=None, gun=None)
            forged["summary"]["startupWarnings"] = 44
            forged["caseIssues"] = []
            for c in forged["cases"]:
                c["issues"] = [i for i in c["issues"] if "rawIndex" not in i]
            az.write(root / "sweep_report.json", forged)
            reject_export("44 case vetoes forged as startup warnings with consistent references")
            for field, value in (("code","HIDDEN"), ("color","YELLOW")):
                forged = deepcopy(report)
                for ref in forged["caseIssues"] + [i for c in forged["cases"] for i in c["issues"]]:
                    if ref.get("rawIndex")==0:
                        ref[field] = value
                az.write(root / "sweep_report.json", forged)
                reject_export("forged " + field)
            az.write(root / "sweep_report.json", report)
            report["rawVetoIndex"][0]["raw"] += "tampered"
            try:
                check_veto_index(report, shard, "host", az.read_role(folder, "host")[1])
            except ValueError:
                expect(True, "coverage rejects changed evidence even with identical counts")
            else:
                raise AssertionError("coverage accepted a changed raw record")
        elif change == "historical_non_veto":
            # Same raw windows, no veto. A later version changed non-veto
            # gates; it is not evidence that the historical GREEN was altered.
            assert not orig and report["cases"][0]["color"] != "GREEN"
            legacy = deepcopy(report)
            for key in ("rawVetoIndex", "startupDiagnostics", "caseIssues"):
                del legacy[key]
            for key in ("rawVetoCount", "startupWarnings"):
                del legacy["summary"][key]
            c = legacy["cases"][0]
            c.update(color="GREEN", issues=[])
            for leg in c["legs"]:
                leg.update(status="GREEN", issues=[])
            az.write(root / "sweep_report.json", legacy)
            rows = [r for r in observations([root]) if r["id"] == c["id"]]
            expect(len(rows) == 2 and all(r["caseColor"] == r["tail"] == "GREEN" for r in rows),
                   "historical non-veto GREEN survives a newer non-veto grading rule")
        elif change in ("startup", "steam", "one_ms"):
            expect(all(e["mirrorSeq"] is not None for e in orig), change)
            expect(len(orig)==len(report["startupDiagnostics"])==2 and
                   report["summary"]["verdict"]!="GREEN", change)
        elif change == "free_text":
            expect(not report["startupDiagnostics"] and len(report["shardIssues"]) >= 3 and
                   all(e["bucket"]=="shardIssues" for e in orig), "unplaced same signature blocks early pair")
            expect(any(e["kind"]=="text" and e["bucket"]=="shardIssues" and
                       e["line"]==1 and e["raw"]==native for e in orig), change)
            def save_and_export(forged, reject):
                az.write(root / "sweep_report.json", forged)
                try:
                    rows = list(observations([root]))
                except ValueError as ex:
                    expect(reject and reject in str(ex), (reject, str(ex)))
                else:
                    expect(not reject and len(rows) == 20 and
                           {(r["id"], r["actor"]) for r in rows} == {(g, a) for g in ids for a in roles} and
                           all("DUO_VETO" in r["shardIssues"] and r["caseColor"] == "RED" for r in rows), reject)
            # An otherwise internally consistent new report must not omit a text veto.
            missing = deepcopy(report)
            n = next(n for n,e in enumerate(orig) if e["kind"] == "text")
            missing["rawVetoIndex"].pop(n)
            missing["summary"]["rawVetoCount"] -= 1
            for issues in [missing["shardIssues"]] + [c["issues"] for c in missing["cases"]]:
                issues[:] = [i for i in issues if i.get("rawIndex") != n]
            save_and_export(missing, "attribution disagrees")
            no_index = deepcopy(report)
            del no_index["rawVetoIndex"]
            save_and_export(no_index, "missing rawVetoIndex")
            # Historical format: two mirrored event errors; the unlocated Unity
            # text signature was not matched by the historical FAULT predicate.
            legacy = deepcopy(report)
            for field in ("rawVetoIndex", "startupDiagnostics", "caseIssues"):
                del legacy[field]
            for field in ("rawVetoCount", "startupWarnings"):
                del legacy["summary"][field]
            for issues in [legacy["shardIssues"]] + [c["issues"] for c in legacy["cases"]]:
                issues[:] = [i for i in issues if i.get("rawIndex") != n]
                for i in issues:
                    if "rawIndex" in i:
                        del i["rawIndex"], i["caseId"]
                        i["seq"] = None
            legacy["summary"]["shardIssues"] = len(legacy["shardIssues"])
            save_and_export(legacy, None)
            forged_tail = deepcopy(legacy)
            for leg in forged_tail["cases"][0]["legs"]:
                assert leg["issues"] and leg["status"] != "GREEN"
                leg["status"] = "GREEN"
            save_and_export(forged_tail, "inconsistent legacy leg status")
            stripped = deepcopy(legacy)
            stripped["cases"][0].update(attempts=[], issues=[], color="GREEN")
            save_and_export(stripped, "case attempts disagree")
            # Restoring membership cannot excuse even ONE missing inherited row.
            stripped = deepcopy(legacy)
            victim = stripped["cases"][0]["issues"]
            victim.remove(next(i for i in victim if i["code"] == "DUO_VETO"))
            save_and_export(stripped, "unreported legacy veto")
            corrupt = deepcopy(legacy)
            for issues in [corrupt["shardIssues"]] + [c["issues"] for c in corrupt["cases"]]:
                next(i for i in issues if i["code"] == "DUO_VETO")["detail"] += " altered"
            save_and_export(corrupt, "unreported legacy veto")
            az.write(root / "sweep_report.json", report)
        else:
            expect(not report["startupDiagnostics"] and len(orig)>=2 and
                   all(e["bucket"] in ("caseIssues", "shardIssues") for e in orig), change)
            if change in ("forge","other_room","same_source","time_reversed","two_ms"):
                expect(all(e["mirrorSeq"] is None for e in orig), change)
            if change in ("late_frame","late_clock"):
                expect(len(orig)==2 and all(e["mirrorSeq"] and e["bucket"]=="shardIssues" for e in orig), change)
            if change=="late":
                expect(sum(e["bucket"]=="caseIssues" and e["gun"]==729 for e in orig)==4, change)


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
        check_s6(root)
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
