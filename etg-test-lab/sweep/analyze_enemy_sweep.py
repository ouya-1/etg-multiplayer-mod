import argparse
import json
import os
import sys


def load_ndjson(path):
    rows = []
    if not os.path.exists(path):
        return rows
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            try:
                rows.append(json.loads(line))
            except Exception:
                pass
    return rows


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


def grade_enemy(guid, host, client, rows, errors, healthy):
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
    if guid == CRITTER01 and count == 1:
        return "YELLOW", "CRITTER_SHORT_LIVED_BIND_ONLY"
    if count < 2 or not (child or changed):
        return "YELLOW", f"weak replica evidence(samples={count},child={child},frameChanged={changed})"
    return "GREEN", f"enemy_synced(wireId={wire},samples={count},child={child},frameChanged={changed})"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--run-dir", required=True)
    ap.add_argument("--catalog", required=True)
    ap.add_argument("--guids", required=True)
    ap.add_argument("--suite", default="Pilot")
    ap.add_argument("--shard-index", type=int, default=0)
    ap.add_argument("--shard-count", type=int, default=1)
    args = ap.parse_args()

    manifest_path = os.path.join(args.run_dir, "run.json")
    manifest = json.load(open(manifest_path, "r", encoding="utf-8")) if os.path.exists(manifest_path) else {}
    cat = json.load(open(args.catalog, "r", encoding="utf-8"))
    enemy_meta = {}
    for key in ("enemies", "bosses"):
        for x in cat.get(key, []):
            enemy_meta[str(x.get("myGuid"))] = x

    host_events = load_ndjson(os.path.join(args.run_dir, "host.events.ndjson"))
    client_events = load_ndjson(os.path.join(args.run_dir, "client.events.ndjson"))

    host_end = {}
    client_sync = {}
    host_errors = []
    client_errors = []
    samples = {}
    host_case_errors = error_windows(host_events)
    client_case_errors = error_windows(client_events)

    for ev in host_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "case_end" and p.get("guid"):
            host_end[p["guid"].lower()] = p
        elif t in ERROR_TYPES:
            host_errors.append(ev)

    for ev in client_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "enemy_sync_end" and p.get("guid"):
            client_sync[p["guid"].lower()] = p
        elif t == "enemy_replica_sample" and p.get("guid"):
            samples.setdefault(p["guid"].lower(), []).append(p)
        elif t in ERROR_TYPES:
            client_errors.append(ev)

    roles = manifest.get("roles") or {}
    host_exit = (roles.get("host") or {}).get("exitCode")
    client_exit = (roles.get("client") or {}).get("exitCode")
    residual = manifest.get("residualEtgCount")
    run_healthy = (host_exit == 0 and client_exit == 0 and residual == 0 and not manifest.get("runnerError"))

    guids = [g.strip().lower() for g in args.guids.split(",") if g.strip()]
    results = []
    counts = {"GREEN": 0, "YELLOW": 0, "RED": 0}

    for g in guids:
        meta = enemy_meta.get(g, {})
        name = meta.get("name") or g
        h = host_end.get(g)
        c = client_sync.get(g)

        verdict, reason = grade_enemy(g, h, c, samples.get(g, []),
                                      host_case_errors.get(g, []) + client_case_errors.get(g, []), run_healthy)

        counts[verdict] += 1
        results.append({
            "guid": g,
            "name": name,
            "verdict": verdict,
            "reason": reason,
            "host": h,
            "client": c,
        })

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
