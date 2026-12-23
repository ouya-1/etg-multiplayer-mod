import argparse
import json
import math
import os
import sys
from pathlib import Path

# The lab launchers also use python -I -S.
sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import read_role, strict_json, grade_replica_progress, validate_duo



DOOR_MIMIC = "9189f46c47564ed588b9108965f975c9"
BUNKER = "8817ab9de885424d9ba83455ead5ffef"
BULLET_BROS_SHADES = "c00390483f394a849c36143eb878998f"
CRITTER01 = "95ea1a31fc9e4415a5f271b9aedf9b15"
ERROR_TYPES = {"exception", "driver_error", "error", "runtime_exception", "log_error",
               "unity_error", "bepinex_error", "probe_drop", "probe_overflow"}


def error_windows(events):
    windows = {}
    current = None
    for ev in events:
        kind, p = ev.get("type"), ev.get("payload") or {}
        if kind == "case_begin":
            current = p.get("guid", "").lower()
        elif kind == "case_end":
            current = None
        elif current and (kind in ERROR_TYPES or (kind == "driver_milestone"
                            and p.get("stage") in ("driver_error", "scenario_failed"))):
            text = str(p.get("message", p.get("detail", "")))
            relay = (text == "Peer failed." or text.startswith("System.InvalidOperationException: Peer failed.")
                     or text.startswith(("Contaminated enemy observer; residuals left untouched:",
                                         "System.InvalidOperationException: Contaminated enemy observer; residuals left untouched:")))
            if not relay:
                windows.setdefault(current, []).append(kind)
            if kind == "driver_milestone":
                current = None
    return windows


GRENADE = "4d37ce3d666b4ddda8039929225b7ede"
SHORT_LIVED = {"3f2026dc3712490289c4658a2ba4a24b", GRENADE}


def background_probe(guid, wire, event):
    # BindEnemyState also sees late replicas of other targets in this shard.
    # Only discard a known foreign GUID on a distinct wire. A collision on
    # either identity, or a malformed wire, still goes through strict checks.
    if event.get("type") != "enemy_probe_bind_sample" or event.get("role") != "client":
        return False
    p = event.get("payload") or {}
    other, number = str(p.get("guid", "")).lower(), p.get("wireId")
    return ("caseId" not in p and other in SHORT_LIVED and other != guid
            and type(wire) is int and 0 <= wire < 2**16
            and type(number) is int and 0 <= number < 2**16 and number != wire)


def grenade_decoration(result, rec):
    # Accept only the Driver's new, anchored cosmetic observations. Never
    # retroactively forgive unknowns/residualIds in an old, stopped shard.
    if (rec.get("root") != "_SpawnManager" or rec.get("actorGuid", "") is not None
            or type(rec.get("ownerWire")) is not int or rec["ownerWire"] != -1 or not rec.get("room")
            or type(rec.get("objectId")) is not int or not rec["objectId"]):
        return False
    name, kind, parent = (rec.get(k) for k in ("name", "type", "parent"))
    if name == "VFX_Explosion_Flare_Shard_Small(Clone)" and parent == "Debris":
        if kind not in ("DebrisObject", "UnityEngine.MeshRenderer"):
            return False
        radius = 10
    elif parent == "VFX" and name in ("scorch", "VFX_Big_Dust_Ring") and kind == "UnityEngine.MeshRenderer":
        radius = 2
    elif parent == "VFX" and name == "vfx_explosion_subsidiary_001" and kind == "UnityEngine.ParticleSystemRenderer":
        radius = 10
    else:
        return False
    label = "debris:" if kind == "DebrisObject" else "renderer:"
    if not str(rec.get("id", "")).startswith(label):
        return False
    x, y, cx, cy = rec.get("x"), rec.get("y"), result.get("grenadeX"), result.get("grenadeY")
    return (all(type(v) in (int, float) and math.isfinite(v) for v in (x, y, cx, cy))
            and math.hypot(x - cx, y - cy) <= radius)


def bind_sample_count(guid, wire, host_end, events, rows):
    """Join the client binding to the Driver stream, never by wire alone."""
    events = [e for e in events if not background_probe(guid, wire, e)]
    probes = [e["payload"] for e in events if e["type"] == "enemy_probe_bind_sample"]
    if (not probes or events[0]["type"] != "case_begin" or events[1]["type"] != "enemy_probe_bind_sample"
            or events[-1]["type"] != "enemy_sync_end"
            or any(e["type"] in ("case_begin", "enemy_sync_end") for e in events[1:-1])):
        return 0, "missing or ambiguous in-case probe binding"
    first = probes[0]
    epoch, generation, actor = (first.get(k) for k in ("epoch", "generation", "objectId"))
    if (type(epoch) is not int or not 0 < epoch < 2**32 or type(generation) is not int or generation < 1
            or type(actor) is not int or not actor or not 0 <= wire < 2**16):
        return 0, "invalid probe binding identity"

    frames, node_ids, driver = set(), set(), []
    last_seq = last_frame = last_native = -1
    for e in [host_end] + events:
        p = e["payload"]
        if (e.get("role") != ("host" if e is host_end else "client")
                or str(p.get("guid", "")).lower() != guid
                or type(e.get("floor")) is not int or e["floor"] != generation
                or any(k in p and (type(p[k]) is not int or p[k] != v)
                       for k, v in (("epoch", epoch), ("generation", generation), ("wireId", wire)))):
            return 0, "probe case, floor, epoch or wire mismatch"
        if e is host_end:
            continue  # Host and replica Unity instance IDs are process-local.
        if (type(e.get("seq")) is not int or e["seq"] <= last_seq
                or ("objectId" in p and (type(p["objectId"]) is not int or p["objectId"] != actor))):
            return 0, "probe order or replica instance mismatch"
        last_seq = e["seq"]
        # Driver emits Time.frameCount directly. Probe queues the event and
        # caches the envelope frame, so only its nativeFrame can be compared.
        native = p.get("nativeFrame") if e["type"] == "enemy_probe_bind_sample" else e.get("frame")
        if type(native) is not int or native < 0 or native < last_native:
            return 0, "invalid or out-of-order native frame"
        last_native = native
        if e["type"] == "enemy_replica_sample":
            driver.append(p)
            if p["valid"]:
                frame = e.get("frame")
                if type(frame) is not int or frame <= last_frame:
                    return 0, "duplicate or out-of-order Driver frame"
                frames.add(frame)
                last_frame = frame
                node_ids.update(node["nodeId"] for node in p["nodes"])
    if driver != rows:
        return 0, "replica sample outside case"

    # Only an actually visible bind skips first_visible.
    if len(probes) != (1 if first.get("spriteVisible") is True else 2):
        return 0, "missing first_visible or duplicate probe binding"
    for n, p in enumerate(probes):
        frame = p.get("nativeFrame")
        if (p.get("phase") != ("on_bind", "first_visible")[n] or type(p.get("ordinal")) is not int
                or p["ordinal"] != n or p.get("wireId") != wire or p.get("objectId") != actor
                or p.get("epoch") != epoch or p.get("generation") != generation):
            return 0, "invalid probe phase or identity"
        flags = ("active", "alive", "finitePos", "authorityVisible", "rendererVisible", "spriteVisible")
        if not all(type(p.get(k)) is bool for k in flags):
            return 0, "invalid probe flags"
        visible = p["authorityVisible"] and p["rendererVisible"]
        if p["spriteVisible"] != visible or (n and not visible):
            return 0, "conflicting probe visibility"
        if not visible:
            continue  # Binding while hidden is not an additional effective sample.
        sprite = p.get("spriteObjectId")
        if (not all(p[k] for k in ("active", "alive", "finitePos"))
                or type(p.get("spriteId")) is not int or p["spriteId"] < 0
                or type(sprite) is not int or not sprite):
            return 0, "invalid probe visual"
        # SampleEnemy emits tk2d instance IDs, not actor IDs. Without an
        # explicit actor anchor, require that exact sprite in the Driver tree.
        if sprite not in node_ids and not any(row.get("objectId") == actor for row in driver):
            return 0, "probe sprite not linked to replica"
        frames.add(frame)
    return len(frames), None


def grade_enemy(guid, host, client, rows, errors, healthy, binding=None, roots=None):
    if errors:
        return "RED", "runtime_error:" + ",".join(errors)
    if not host or not client:
        if client and (client.get("residualIds") or client.get("childrenLeft")):
            return "YELLOW", ("missing peer terminal; observer residue attribution incomplete: "
                             f"wire={client.get('wireId')}, objects={client.get('residualIds', [])}, "
                             f"actors={client.get('childrenLeft')}")
        return "YELLOW", f"missing_events(host={bool(host)},client={bool(client)})"
    for role, result in (("host", host), ("client", client)):
        remains, before, after = (result.get(k) for k in ("residualIds", "sealedBefore", "sealedAfter"))
        count = result.get("childrenLeft")
        if not isinstance(remains, list) or not all(isinstance(x, str) and ":" in x for x in remains) \
                or type(before) is not bool or type(after) is not bool or type(count) is not int or count < 0 \
                or type(result.get("sameDungeon")) is not bool:
            return "YELLOW", role + ": missing strict room/cleanup baseline"
        if before != after or not result["sameDungeon"]:
            return "RED", f"{role}: arena changed sealed={before}/{after} sameDungeon={result['sameDungeon']}"
        for rec in result.get("residueObserved", []):
            origin = rec.get("origin")
            if origin == "fixture":
                return "RED", role + ": confirmed fixture residue"
            if origin == "cosmetic_debris":
                names = {"candle_knocked_over_01(Clone)"}
                if guid == BUNKER:
                    names.add("VFX_Bunker_Shard_Small(Clone)")
                if guid == BULLET_BROS_SHADES:
                    names.add("VFX_BulletBros_ShadesShades(Clone)")
                if (rec.get("name") not in names or rec.get("type") not in ("DebrisObject", "UnityEngine.MeshRenderer")
                        or rec.get("root") != "_SpawnManager" or rec.get("parent") != "Debris"
                        or rec.get("actorGuid") is not None or rec.get("ownerWire") != -1):
                    return "YELLOW", role + ": ambiguous decoration"
            elif origin == "cosmetic_grenade":
                if guid != GRENADE or not grenade_decoration(result, rec):
                    return "YELLOW", role + ": ambiguous explosion decoration"
            elif origin == "preexisting_remote_native":
                if rec.get("type") != "AIActor" or rec.get("ownerWire") != -1 or not rec.get("parent"):
                    return "YELLOW", role + ": ambiguous remote actor"
            elif origin not in ("preexisting_host_wire", "no_fixture_spawned") and not remains:
                return "YELLOW", role + ": unexplained residue"
        if remains or count:
            grade = "RED" if result.get("attributedResidue") is True else "YELLOW"
            note = "confirmed fixture residue" if grade == "RED" else "unattributed residue; preserved, shard held"
            return grade, f"{role}: {note}: objects={remains} actors={count}"
    if host.get("noSafeCell") is True:
        return "YELLOW", f"NO_SAFE_CELL footprint={host.get('clearanceX')}x{host.get('clearanceY')}"
    if host.get("detail") in ("REQUIRES_ISOLATED_PROCESS", "ARENA_NOT_READY", "PREFAB_UNAVAILABLE"):
        return "YELLOW", host["detail"]
    wire = host.get("wireId")
    if host.get("spawned") is not True or type(wire) is not int or wire < 0:
        return "YELLOW", "missing host spawn/binding"
    if type(client.get("wireId")) is not int:
        return "YELLOW", "missing client wire"
    if client["wireId"] != wire:
        return "RED", "wire ID mismatch"
    if not healthy:
        return "YELLOW", "invalid dual run"
    if guid == DOOR_MIMIC:
        if not all(type(host.get(k)) is int and 0 < host[k] <= 32 for k in ("clearanceX", "clearanceY")):
            return "YELLOW", "missing DoorMimic ground footprint"
        if host.get("total") != 1 or host.get("protectedMimic") is not True or host.get("directDeregister") is not True:
            return "YELLOW", "missing isolated BossDoorMimic guard/direct retirement"
    if guid == BUNKER:
        a, b = host.get("clearanceX"), host.get("clearanceY")
        if type(a) is not int or type(b) is not int or a < 7 or b < 9:
            return "YELLOW", "missing verified 7x9 BunkerBoss footprint"
    if client.get("seen") is not True:
        return "YELLOW", "no replica bind witness"
    if client.get("guidMatched") is not True:
        return "RED", "wrong replica GUID"
    for role, result in (("host", host), ("client", client)):
        fields = ("objectDestroyed", "unregistered", "wireRetired", "removed")
        if not all(type(result.get(k)) is bool for k in fields):
            return "YELLOW", role + ": missing independent retire witnesses"
        if not all(result[k] for k in fields):
            return "RED", role + ": object, room registration or wire survived"
    count = 0
    child = changed = bind = False
    last = -1
    prev = {}
    for row in rows:
        o = row.get("ordinal")
        if row.get("wireId") != wire or type(o) is not int or not last < o <= 5 \
                or type(row.get("valid")) is not bool or not isinstance(row.get("nodes"), list):
            return "YELLOW", "invalid replica sample stream"
        last = o
        if not row["valid"]:
            continue
        bind |= o == 0
        count += 1
        sample = {}
        for node in row["nodes"]:
            if not isinstance(node, dict) or type(node.get("nodeId")) is not int or not node["nodeId"] \
                    or type(node.get("spriteId")) is not int or node["spriteId"] < 0 \
                    or type(node.get("child")) is not bool:
                return "YELLOW", "invalid renderer witness"
            child |= node["child"]
            anim, clip, frame = (node.get(k) for k in ("animatorId", "clip", "frame"))
            if type(anim) is int and anim and isinstance(clip, str) and clip and type(frame) is int and frame >= 0:
                if anim in sample and sample[anim] != (clip, frame):
                    return "YELLOW", "ambiguous animator sample"
                sample[anim] = (clip, frame)
        changed |= any(anim in prev and value != prev[anim] for anim, value in sample.items())
        prev.update(sample)
    if not bind or client.get("bindSample") is not True or count != client.get("samples") \
            or child is not client.get("childVisible") or changed is not client.get("frameChanged"):
        return "YELLOW", "missing or conflicting bind/animation evidence"
    if binding is not None:
        if type(client.get("samples")) is not int or client.get("active") is not True \
                or client.get("finitePos") is not True or client.get("spriteVisible") is not True:
            return "YELLOW", "missing or conflicting Driver visual summary"
        # The terminal counters describe only Driver samples. Validate them
        # first; a probe cannot supply a child renderer or animation delta.
        count, problem = bind_sample_count(guid, wire, *binding, rows)
        if problem:
            return "YELLOW", problem
    if guid == CRITTER01 and count == 1:
        return "YELLOW", "CRITTER_SHORT_LIVED_BIND_ONLY"
    if count < 2 or not (child or changed):
        return "YELLOW", f"weak replica evidence(samples={count},child={child},frameChanged={changed})"
    if not roots:
        return "YELLOW", "ROOT_PROGRESS_UNPROVEN"
    status, why = grade_replica_progress(roots, wire)
    if status != "GREEN":
        return status, why
    return "GREEN", f"enemy_synced(wireId={wire},samples={count},child={child},frameChanged={changed})"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--run-dir", required=True)
    ap.add_argument("--catalog", required=True)
    ap.add_argument("--guids", required=True)
    ap.add_argument("--suite", default="Pilot")
    ap.add_argument("--shard-index", type=int, default=0)
    ap.add_argument("--shard-count", type=int, default=1)
    ap.add_argument("--launcher-exit", type=int)
    ap.add_argument("--seed", type=int)
    args = ap.parse_args()

    manifest_path = os.path.join(args.run_dir, "run.json")
    manifest = strict_json(Path(manifest_path).read_text(encoding="utf-8-sig")) if os.path.exists(manifest_path) else {}
    cat = json.load(open(args.catalog, "r", encoding="utf-8"))
    enemy_meta = {}
    for key in ("enemies", "bosses"):
        for x in cat.get(key, []):
            enemy_meta[str(x.get("myGuid"))] = x

    host_events, host_errors = read_role(args.run_dir, "host")
    client_events, client_errors = read_role(args.run_dir, "client")
    gate_errors = host_errors + client_errors
    checks = validate_duo(manifest, {"host": host_events, "client": client_events},
                          args.launcher_exit, "enemy_sweep", require_launcher=False)
    gate_errors.extend(x["detail"] for x in checks if x["status"] == "RED")
    gate_missing = [x["detail"] for x in checks if x["status"] == "YELLOW"]
    if args.seed is not None and manifest.get("seed") != args.seed:
        gate_missing.append("seed mismatch")

    host_end = {}
    host_terminals, bind_windows, probe_targets = {}, {}, set()
    current = None
    client_sync = {}
    samples = {}
    host_case_errors = error_windows(host_events)
    client_case_errors = error_windows(client_events)

    for ev in host_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "case_end" and p.get("guid"):
            host_end[p["guid"].lower()] = p
            host_terminals[p["guid"].lower()] = ev

    for ev in client_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "case_begin":
            current = str(p.get("guid", "")).lower()
        elif t == "case_end":
            current = None
        if t == "enemy_probe_bind_ready" or (t == "probe_hook_warn" and p.get("hook") == "enemy_bind_sample"):
            probe_targets.update(SHORT_LIVED)
        if t == "enemy_probe_bind_sample":
            probe_targets.update((current, str(p.get("guid", "")).lower()))
        if current in SHORT_LIVED and t in ("case_begin", "enemy_probe_bind_sample", "enemy_replica_sample", "enemy_sync_end"):
            bind_windows.setdefault(current, []).append(ev)
        if t == "enemy_sync_end" and p.get("guid"):
            client_sync[p["guid"].lower()] = p
        elif t == "enemy_replica_sample" and p.get("guid"):
            samples.setdefault(p["guid"].lower(), []).append(p)

    roles = manifest.get("roles") or {}
    host_exit = (roles.get("host") or {}).get("exitCode")
    client_exit = (roles.get("client") or {}).get("exitCode")
    residual = manifest.get("residualEtgCount")
    run_healthy = (host_exit == 0 and client_exit == 0 and residual == 0
                   and not manifest.get("runnerError") and not gate_errors and not gate_missing)

    guids = [g.strip().lower() for g in args.guids.split(",") if g.strip()]
    results = []
    counts = {"GREEN": 0, "YELLOW": 0, "RED": 0}

    for g in guids:
        meta = enemy_meta.get(g, {})
        name = meta.get("name") or g
        h = host_end.get(g)
        c = client_sync.get(g)

        binding = None
        if g in SHORT_LIVED and g in probe_targets:
            binding = host_terminals.get(g), bind_windows.get(g, [])
        roots = {role: [x for x in stream if x["type"] == "body_pose"
                        and x["payload"].get("guid") == g] for role, stream in
                 (("host", host_events), ("client", client_events))}
        verdict, reason = grade_enemy(g, h, c, samples.get(g, []),
                                      host_case_errors.get(g, []) + client_case_errors.get(g, []), run_healthy, binding, roots)

        if gate_errors:
            verdict, reason = "RED", f"duo veto: {gate_errors[0]}; case: {reason}"
        elif not run_healthy and verdict == "GREEN":
            verdict, reason = "YELLOW", "incomplete duo; " + reason
        counts[verdict] += 1
        results.append({
            "guid": g,
            "name": name,
            "verdict": verdict,
            "reason": reason,
            "host": h,
            "client": c,
        })
        if binding is not None:
            results[-1]["bindProbe"] = [e["payload"] for e in binding[1] if e["type"] == "enemy_probe_bind_sample"
                                        and not background_probe(g, (h or {}).get("wireId"), e)]

    summary = {
        "suite": args.suite,
        "shardIndex": args.shard_index,
        "shardCount": args.shard_count,
        "runDir": args.run_dir,
        "runHealthy": run_healthy,
        "hostExit": host_exit,
        "clientExit": client_exit,
        "residualEtgCount": residual,
        "hostErrorCount": len(host_errors),
        "clientErrorCount": len(client_errors),
        "gateErrors": gate_errors,
        "gateMissing": gate_missing,
        "launcherExit": args.launcher_exit,
        "counts": counts,
        "cases": results,
    }
    json_out = os.path.join(args.run_dir, "enemy_sweep_summary.json")
    with open(json_out, "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)

    md_lines = [
        f"# Enemy Sweep 报告 ({args.suite} shard {args.shard_index}/{args.shard_count})",
        "",
        f"- 运行状态：`hostExit={host_exit}`, `clientExit={client_exit}`, `residualEtgCount={residual}`, `runHealthy={run_healthy}`",
        f"- 结果统计：**GREEN={counts['GREEN']}**, **YELLOW={counts['YELLOW']}**, **RED={counts['RED']}** (总计 {len(results)})",
        "",
        "| GUID | 名称 | 判定 | 说明 |",
        "|---|---|---|---|",
    ]
    for r in results:
        md_lines.append(f"| `{r['guid']}` | {r['name']} | **{r['verdict']}** | {r['reason']} |")
    md_out = os.path.join(args.run_dir, "enemy_sweep_report.md")
    with open(md_out, "w", encoding="utf-8") as f:
        f.write("\n".join(md_lines) + "\n")

    print(f"ENEMY_SWEEP_SUMMARY suite={args.suite} shard={args.shard_index}/{args.shard_count} "
          f"GREEN={counts['GREEN']} YELLOW={counts['YELLOW']} RED={counts['RED']} "
          f"hostExit={host_exit} clientExit={client_exit} residual={residual}")
    if not run_healthy or counts["RED"] > 0:
        sys.exit(1)
    if counts["YELLOW"] > 0:
        sys.exit(2)
    sys.exit(0)


if __name__ == "__main__":
    main()
