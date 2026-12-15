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

    for ev in host_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "case_end" and p.get("guid"):
            host_end[p["guid"]] = p
        elif t in ("exception", "driver_error", "error"):
            host_errors.append(ev)

    for ev in client_events:
        t = ev.get("type")
        p = ev.get("payload") or {}
        if t == "enemy_sync_end" and p.get("guid"):
            client_sync[p["guid"]] = p
        elif t in ("exception", "driver_error", "error"):
            client_errors.append(ev)

    roles = manifest.get("roles") or {}
    host_exit = (roles.get("host") or {}).get("exitCode")
    client_exit = (roles.get("client") or {}).get("exitCode")
    residual = manifest.get("residualEtgCount")
    run_healthy = (host_exit == 0 and client_exit == 0 and residual == 0 and not manifest.get("runnerError"))

    guids = [g.strip() for g in args.guids.split(",") if g.strip()]
    results = []
    counts = {"GREEN": 0, "YELLOW": 0, "RED": 0}

    for g in guids:
        meta = enemy_meta.get(g, {})
        name = meta.get("name") or g
        h = host_end.get(g)
        c = client_sync.get(g)

        verdict = "YELLOW"
        reason = ""
        if not h or not c:
            verdict = "YELLOW" if not run_healthy else "RED"
            reason = f"missing_events(host={bool(h)},client={bool(c)})"
        elif h.get("noSafeCell"):
            verdict = "YELLOW"
            reason = "NO_SAFE_CELL"
        elif not h.get("spawned") or int(h.get("wireId", -1)) < 0:
            verdict = "YELLOW"
            reason = f"host_spawn_or_bind_failed(spawned={h.get('spawned')},wireId={h.get('wireId')},detail={h.get('detail','')})"
        else:
            seen = bool(c.get("seen"))
            guid_ok = bool(c.get("guidMatched"))
            active = bool(c.get("active"))
            finite = bool(c.get("finitePos"))
            samples = int(c.get("samples", 0))
            moved = bool(c.get("moved"))
            sprite_vis = bool(c.get("spriteVisible"))
            c_removed = bool(c.get("removed"))
            h_removed = bool(h.get("removed"))
            children_left = int(h.get("childrenLeft", 0))

            if not seen or not guid_ok or not c_removed or not h_removed or children_left > 0:
                verdict = "RED"
                reason = (f"sync_or_cleanup_failed(seen={seen},guidOk={guid_ok},"
                          f"cRemoved={c_removed},hRemoved={h_removed},childrenLeft={children_left})")
            elif active and finite and samples >= 2 and (moved or sprite_vis):
                verdict = "GREEN"
                reason = (f"enemy_synced(wireId={h.get('wireId')},bindMs={c.get('bindMs')},"
                          f"retireMs={c.get('retireMs')},samples={samples},moved={moved},sprite={sprite_vis})")
            else:
                verdict = "YELLOW"
                reason = f"weak_replica_evidence(active={active},finite={finite},samples={samples},moved={moved},sprite={sprite_vis})"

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
