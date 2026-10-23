#!/usr/bin/env python3
# tools/analyze_hit_trace.py
# #307 <32px 命中机制分析器（离线只读）：读 47 列 phase-trace.tsv，
# 按 within64/<32px 与「本帧是否有命中事件」分组，比较 totalMs/modHookMs/长帧率。
# 只报观测，不写因果；productAcceptance=false。缺列/无命中样本一律 fail-closed。
import argparse
import csv
import json
import math
import os
import statistics
import sys

REQUIRED = ["realSeconds", "totalMs", "modHookMs", "loading", "longFrame", "gc0Delta",
            "enemyProjectiles", "nearestEnemyProjDistPx", "enemyProjWithin64px", "scenarioActive",
            "scenarioTick", "armId", "hitDamageCalls", "hitEnemyDieInAir",
            "hitEnemyDieInAirNear64", "hitPostEvents"]
HIT_COLUMNS = ["hitDamageCalls", "hitEnemyDieInAir", "hitEnemyDieInAirNear64", "hitPostEvents"]


def num(row, key):
    try:
        return float(row[key])
    except (KeyError, TypeError, ValueError):
        return None


def med(values):
    return statistics.median(values) if values else None


def quantile(values, q):
    if not values:
        return None
    ordered = sorted(values)
    index = int(math.ceil(q * len(ordered))) - 1
    return ordered[max(0, min(index, len(ordered) - 1))]


def stats(values):
    if not values:
        return {"n": 0}
    return {"n": len(values), "p50": round(med(values), 3), "p95": round(quantile(values, 0.95), 3),
            "mean": round(statistics.mean(values), 3)}


def read_rows(path):
    with open(path, encoding="utf-8", newline="") as handle:
        reader = csv.DictReader(handle, delimiter="\t")
        header = reader.fieldnames or []
        rows = list(reader)
    return header, rows


def find_tsv(run_dir):
    direct = os.path.join(run_dir, "phase-trace.tsv")
    if os.path.isfile(direct):
        return direct
    for prefix in ("", "native"):
        for role in ("B", "A"):
            candidate = os.path.join(run_dir, prefix, role, "phase-trace.tsv")
            if os.path.isfile(candidate):
                return candidate
    return direct


def group(rows, predicate):
    return [row for row in rows if predicate(row)]


def describe(group_rows, label):
    total = [num(row, "totalMs") for row in group_rows]
    total = [value for value in total if value is not None and value >= 0]
    mod = [num(row, "modHookMs") for row in group_rows]
    mod = [value for value in mod if value is not None and value >= 0]
    long_flags = [num(row, "longFrame") for row in group_rows]
    long_count = sum(1 for flag in long_flags if flag == 1)
    gc_count = sum(1 for row in group_rows if (num(row, "gc0Delta") or 0) > 0)
    enemy = [num(row, "enemyProjectiles") for row in group_rows]
    enemy = [value for value in enemy if value is not None and value >= 0]
    within = [num(row, "enemyProjWithin64px") for row in group_rows]
    within = [value for value in within if value is not None and value >= 0]
    nearest = [num(row, "nearestEnemyProjDistPx") for row in group_rows]
    nearest = [value for value in nearest if value is not None and value >= 0]
    result = {
        "label": label,
        "frames": len(group_rows),
        "totalMs": stats(total),
        "modHookMs": stats(mod),
        "longFrameRate": round(long_count / len(group_rows), 6) if group_rows else None,
        "gcFrameRate": round(gc_count / len(group_rows), 6) if group_rows else None,
        "enemyProjectiles": stats(enemy),
        "within64": stats(within),
        "nearestPx": stats(nearest),
    }
    return result


def main():
    parser = argparse.ArgumentParser(description="Analyze #307 hit trace (read-only).")
    parser.add_argument("--run", required=True, help="probe output dir or native root (auto B/phase-trace.tsv)")
    parser.add_argument("--out", default="", help="output dir (default: <run>/hit-trace-analysis)")
    parser.add_argument("--near-px", type=float, default=32.0)
    parser.add_argument("--min-group", type=int, default=100)
    args = parser.parse_args()

    run = os.path.abspath(args.run)
    out = os.path.abspath(args.out) if args.out else os.path.join(run, "hit-trace-analysis")
    os.makedirs(out, exist_ok=True)
    tsv = find_tsv(run)
    summary = {
        "schema": 1, "ticket": "#307", "mode": "hit-trace-grouping", "productAcceptance": False,
        "nativeExecution": False, "sourceRun": run, "tsv": tsv,
        "generatedAt": __import__("datetime").datetime.now().astimezone().isoformat(),
        "state": "UNCOVERED(no-input)", "window": {}, "counters": {}, "groups": {},
        "nearHitComparison": {}, "burst": {}, "exploratory": {}, "boundaries": [],
    }

    if not os.path.isfile(tsv):
        summary["state"] = "UNCOVERED(tsv-missing)"
        write_outputs(out, summary)
        return 0
    header, rows = read_rows(tsv)
    summary["columns"] = len(header)
    missing = [name for name in REQUIRED if name not in header]
    if len(header) != 47 or missing:
        summary["state"] = "UNCOVERED(header)"
        summary["missingColumns"] = missing
        summary["header"] = header
        write_outputs(out, summary)
        return 0

    first_active = None
    for index, row in enumerate(rows):
        if num(row, "scenarioActive") == 1:
            first_active = index
            break
    if first_active is None:
        summary["state"] = "UNCOVERED(scenario-never-active)"
        write_outputs(out, summary)
        return 0

    window = []
    for row in rows[first_active:]:
        loading = num(row, "loading")
        total = num(row, "totalMs")
        arm = num(row, "armId")
        if loading is None or loading != 0:
            continue
        if total is None or total < 0:
            continue
        if arm is None or arm < 0:
            continue
        window.append(row)
    summary["window"] = {
        "rows": len(window),
        "firstRealSeconds": num(window[0], "realSeconds") if window else None,
        "lastRealSeconds": num(window[-1], "realSeconds") if window else None,
        "scenarioOnFrames": sum(1 for row in window if num(row, "scenarioActive") == 1),
        "scenarioOffFrames": sum(1 for row in window if num(row, "scenarioActive") == 0),
    }

    counters = {}
    for column in HIT_COLUMNS:
        values = [num(row, column) for row in window]
        values = [value for value in values if value is not None and value >= 0]
        counters[column] = {"sum": int(sum(values)), "framesWithValue": len(values),
                            "framesPositive": sum(1 for value in values if value > 0),
                            "maxPerFrame": int(max(values)) if values else None}
    summary["counters"] = counters
    if counters["hitDamageCalls"]["sum"] == 0 and counters["hitEnemyDieInAir"]["sum"] == 0 and counters["hitPostEvents"]["sum"] == 0:
        summary["state"] = "UNCOVERED(hit-trace-no-events)"
        write_outputs(out, summary)
        return 0

    def hit_any(row):
        total = 0
        for column in HIT_COLUMNS:
            value = num(row, column) or 0
            if value > 0:
                total += value
        return total

    def is_near(row):
        within = num(row, "enemyProjWithin64px")
        nearest = num(row, "nearestEnemyProjDistPx")
        return within is not None and within > 0 and nearest is not None and 0 <= nearest < args.near_px

    near_hit = group(window, lambda row: is_near(row) and hit_any(row) > 0)
    near_nohit = group(window, lambda row: is_near(row) and hit_any(row) == 0)
    far_hit = group(window, lambda row: (not is_near(row)) and hit_any(row) > 0)
    far_nohit = group(window, lambda row: (not is_near(row)) and hit_any(row) == 0)
    groups = {
        "near_hit": describe(near_hit, "near(<%gpx) & hit-event" % args.near_px),
        "near_nohit": describe(near_nohit, "near(<%gpx) & no-hit-event" % args.near_px),
        "far_hit": describe(far_hit, "far & hit-event"),
        "far_nohit": describe(far_nohit, "far & no-hit-event"),
        "all_hit": describe(group(window, lambda row: hit_any(row) > 0), "all & hit-event"),
        "all_nohit": describe(group(window, lambda row: hit_any(row) == 0), "all & no-hit-event"),
        "all": describe(window, "all window frames"),
    }
    summary["groups"] = groups

    near_comparison = {
        "nearPx": args.near_px,
        "nearHitFrames": len(near_hit),
        "nearNoHitFrames": len(near_nohit),
        "minGroupRequired": args.min_group,
    }
    if len(near_hit) >= args.min_group and len(near_nohit) >= args.min_group:
        total_hit = med([num(row, "totalMs") for row in near_hit if num(row, "totalMs") is not None])
        total_nohit = med([num(row, "totalMs") for row in near_nohit if num(row, "totalMs") is not None])
        mod_hit = med([num(row, "modHookMs") for row in near_hit if num(row, "modHookMs") is not None])
        mod_nohit = med([num(row, "modHookMs") for row in near_nohit if num(row, "modHookMs") is not None])
        near_comparison["totalMsDelta"] = round(total_hit - total_nohit, 3)
        near_comparison["modHookMsDelta"] = round(mod_hit - mod_nohit, 3)
        near_comparison["engineShareMs"] = round((total_hit - total_nohit) - (mod_hit - mod_nohit), 3)
        if total_hit > total_nohit:
            near_comparison["verdict"] = "OBSERVED(near-hit-slower: total %.3f vs %.3f ms; modHook %.3f vs %.3f)" % (
                total_hit, total_nohit, mod_hit, mod_nohit)
        else:
            near_comparison["verdict"] = "OBSERVED(near-hit-not-slower: total %.3f vs %.3f ms)" % (total_hit, total_nohit)
    else:
        near_comparison["verdict"] = "UNCOVERED(insufficient-near-hit-or-nohit-frames)"
    summary["nearHitComparison"] = near_comparison

    # #307 分计数器：near 组内按单一计数器 >0 / ==0 比较，区分「命中结算 / 近距消失 / 音频事件」。
    per_counter = {}
    for column in HIT_COLUMNS:
        with_event = group(near_hit + near_nohit, lambda row, c=column: (num(row, c) or 0) > 0)
        without = group(near_hit + near_nohit, lambda row, c=column: (num(row, c) or 0) == 0)
        entry = {"withEvent": len(with_event), "withoutEvent": len(without)}
        if len(with_event) >= args.min_group and len(without) >= args.min_group:
            t_with = med([num(row, "totalMs") for row in with_event if num(row, "totalMs") is not None])
            t_without = med([num(row, "totalMs") for row in without if num(row, "totalMs") is not None])
            m_with = med([num(row, "modHookMs") for row in with_event if num(row, "modHookMs") is not None])
            m_without = med([num(row, "modHookMs") for row in without if num(row, "modHookMs") is not None])
            entry.update({
                "totalMsWith": round(t_with, 3), "totalMsWithout": round(t_without, 3),
                "totalMsDelta": round(t_with - t_without, 3),
                "modHookMsWith": round(m_with, 3), "modHookMsWithout": round(m_without, 3),
                "modHookMsDelta": round(m_with - m_without, 3),
                "longFrameRateWith": round(sum(1 for row in with_event if num(row, "longFrame") == 1) / len(with_event), 4),
                "longFrameRateWithout": round(sum(1 for row in without if num(row, "longFrame") == 1) / len(without), 4),
            })
        else:
            entry["verdict"] = "UNCOVERED(insufficient-near-frames-for-counter)"
        per_counter[column] = entry
    summary["perCounter"] = per_counter

    burst_rows = [row for row in window if (num(row, "hitDamageCalls") or 0) >= 8]
    summary["burst"] = describe(burst_rows, "hitDamageCalls>=8 burst frames")

    # exploratory: GC-free subset (drop frames where gc0Delta>0) for the same near comparison.
    clean = [row for row in window if (num(row, "gc0Delta") or 0) <= 0]
    clean_near_hit = group(clean, lambda row: is_near(row) and hit_any(row) > 0)
    clean_near_nohit = group(clean, lambda row: is_near(row) and hit_any(row) == 0)
    summary["exploratory"]["gcFreeNearHit"] = describe(clean_near_hit, "gc-free near & hit")
    summary["exploratory"]["gcFreeNearNoHit"] = describe(clean_near_nohit, "gc-free near & no-hit")

    summary["state"] = "ANALYZED" if summary["nearHitComparison"].get("totalMsDelta") is not None else near_comparison["verdict"]
    summary["boundaries"] = [
        "counters are per-frame deltas sampled at LateUpdate entry; row N covers [lateStart(N-1), lateStart(N))",
        "hitPostEvents patches only the 2-arg (string,GameObject) and (uint,GameObject) overloads (~99% of decompiled call sites); other overloads are UNCOVERED(counter-partial)",
        "no causal claim; GC adjacency is only gc0Delta>0",
    ]
    write_outputs(out, summary)
    return 0


def write_outputs(out, summary):
    with open(os.path.join(out, "hit-trace-summary.json"), "w", encoding="utf-8", newline="\n") as handle:
        json.dump(summary, handle, ensure_ascii=False, indent=2)
        handle.write("\n")
    lines = ["# #307 hit-trace analysis", "",
             "state: " + str(summary.get("state")),
             "source: " + str(summary.get("tsv")),
             "productAcceptance: false", ""]
    window = summary.get("window") or {}
    if window:
        lines.append("window rows: %s, realSeconds %s -> %s, on/off frames %s/%s" % (
            window.get("rows"), window.get("firstRealSeconds"), window.get("lastRealSeconds"),
            window.get("scenarioOnFrames"), window.get("scenarioOffFrames")))
        lines.append("")
    counters = summary.get("counters") or {}
    if counters:
        lines.append("| counter | sum | frames>0 | max/frame |")
        lines.append("|---|---:|---:|---:|")
        for name, value in counters.items():
            lines.append("| %s | %s | %s | %s |" % (name, value.get("sum"), value.get("framesPositive"), value.get("maxPerFrame")))
        lines.append("")
    groups = summary.get("groups") or {}
    if groups:
        lines.append("| group | frames | total p50/p95 | modHook p50 | long% | gc% | enemy p50 | within64 p50 |")
        lines.append("|---|---:|---|---:|---:|---:|---:|---:|")
        for name, value in groups.items():
            lines.append("| %s | %s | %s / %s | %s | %s | %s | %s | %s |" % (
                name, value.get("frames"), (value.get("totalMs") or {}).get("p50"), (value.get("totalMs") or {}).get("p95"),
                (value.get("modHookMs") or {}).get("p50"), value.get("longFrameRate"), value.get("gcFrameRate"),
                (value.get("enemyProjectiles") or {}).get("p50"), (value.get("within64") or {}).get("p50")))
        lines.append("")
    comparison = summary.get("nearHitComparison") or {}
    lines.append("near-hit verdict: " + str(comparison.get("verdict")))
    if comparison.get("totalMsDelta") is not None:
        lines.append("near-hit deltas: total %s ms, modHook %s ms, engine share %s ms" % (
            comparison.get("totalMsDelta"), comparison.get("modHookMsDelta"), comparison.get("engineShareMs")))
    burst = summary.get("burst") or {}
    if burst:
        lines.append("")
        lines.append("burst (hitDamageCalls>=8): frames %s, total p50 %s, modHook p50 %s" % (
            burst.get("frames"), (burst.get("totalMs") or {}).get("p50"), (burst.get("modHookMs") or {}).get("p50")))
    lines.append("")
    lines.append("boundaries: " + "; ".join(summary.get("boundaries") or []))
    with open(os.path.join(out, "hit-trace-summary.md"), "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines) + "\n")


if __name__ == "__main__":
    sys.exit(main())
