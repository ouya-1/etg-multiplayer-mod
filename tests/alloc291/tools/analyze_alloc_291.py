#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""analyze_alloc_291.py — #291 / lane 291-b1 分配事件离线分析器

输入：driver 落盘的 events.jsonl（schema etgm-alloc291/1，逐行 JSON）
输出：analysis.json + by-class.csv + top-stacks.csv + 控制台摘要

口径（与票面 §3/§4 对齐）：
- 事件体积来自 agent 的 mono_object_get_size(obj)（含对象头；头大小由 posctl 正控标定）。
- profiler 轨与 entries 轨**互斥不可相加**：本分析器按 track 分组，只对当前 track 汇总总量。
- 栈只来自采样（t='site'）；未解析帧计 unresolved，不当作“无分配”。
- productPass 恒 false；本文件只给诊断读数。

用法：
  py -3.13 analyze_alloc_291.py --events <events.jsonl> --out <dir>
  py -3.13 analyze_alloc_291.py --selftest
"""
import argparse
import csv
import hashlib
import json
import os
import sys
from collections import defaultdict, OrderedDict

SCHEMA = "etgm-alloc291-analysis/1"
EV_SCHEMA = "etgm-alloc291/1"


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def parse_lines(path):
    """返回 (records, malformed) —— malformed 逐行计数，不静默丢弃。"""
    records, malformed = [], []
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        for i, line in enumerate(f, 1):
            line = line.strip()
            if not line:
                continue
            try:
                obj = json.loads(line)
                if not isinstance(obj, dict):
                    raise ValueError("not an object")
                records.append(obj)
            except Exception as e:
                malformed.append({"line": i, "error": str(e)[:120]})
    return records, malformed


def analyze(records):
    identity = {"module": None, "track": None, "frida": None, "entryHooks": [], "missing": [], "ringCapacity": None}
    events, sites = [], []
    agg_latest = None
    statuses = []
    for r in records:
        t = r.get("t")
        if t == "status":
            statuses.append(r.get("code"))
            if r.get("module"):
                identity["module"] = r["module"]
            if r.get("frida"):
                identity["frida"] = r["frida"]
            for m in (r.get("missing") or []):
                if m not in identity["missing"]:
                    identity["missing"].append(m)
        elif t == "ready":
            identity["track"] = r.get("track")
            identity["entryHooks"] = r.get("entryHooks") or []
            identity["ringCapacity"] = r.get("ringCapacity")
            if r.get("module"):
                identity["module"] = r["module"]
        elif t == "events":
            for e in (r.get("ev") or []):
                if e.get("schema") and e["schema"] != EV_SCHEMA:
                    continue
                events.append(e)
        elif t == "site":
            sites.append(r)
        elif t == "agg":
            agg_latest = r
        elif t == "stopped":
            st = r.get("status") or {}
            if st.get("track"):
                identity["track"] = st["track"]

    track = identity["track"]
    cur = [e for e in events if (e.get("track") or track) == track]
    ts = [e.get("ts", 0) for e in cur]
    ts_min, ts_max = (min(ts), max(ts)) if ts else (0, 0)
    duration_s = (ts_max - ts_min) / 1000.0

    tot_events = len(cur)
    tot_bytes = sum(max(0, e.get("size") or 0) for e in cur)
    by_class = defaultdict(lambda: {"events": 0, "bytes": 0})
    by_entry = defaultdict(lambda: {"events": 0, "bytes": 0})
    for e in cur:
        cls = e.get("clsName") or e.get("cls") or "unknown"
        sz = max(0, e.get("size") or 0)
        by_class[cls]["events"] += 1
        by_class[cls]["bytes"] += sz
        ent = e.get("entry") or "unknown"
        by_entry[ent]["events"] += 1
        by_entry[ent]["bytes"] += sz

    def rows(d):
        out = []
        for k, v in d.items():
            out.append({
                "key": k, "events": v["events"], "bytes": v["bytes"],
                "bytesPerS": round(v["bytes"] / duration_s, 3) if duration_s > 0 else None,
                "objectsPerS": round(v["events"] / duration_s, 3) if duration_s > 0 else None,
                "pctBytes": round(100.0 * v["bytes"] / tot_bytes, 2) if tot_bytes > 0 else 0.0,
            })
        out.sort(key=lambda r: (-r["bytes"], r["key"]))
        return out

    by_class_rows = rows(by_class)
    by_entry_rows = rows(by_entry)

    # 栈：只统计 site 采样
    frame_count = defaultdict(int)
    stack_key_count = defaultdict(int)
    site_managed = 0
    site_unresolved_only = 0
    frame_class = {"managed": 0, "native": 0, "unmapped": 0, "error": 0}
    for s in sites:
        stack = s.get("stack") or []
        managed = sum(1 for f in stack if isinstance(f, str) and f.startswith("M:"))
        if managed > 0:
            site_managed += 1
        if stack and all((not isinstance(f, str)) or f.startswith("U:") for f in stack):
            site_unresolved_only += 1
        for f in stack:
            if not isinstance(f, str):
                continue
            if f.startswith("M:"):
                frame_class["managed"] += 1
            elif f.startswith("N:"):
                frame_class["native"] += 1
            elif f.startswith("E:"):
                frame_class["error"] += 1
            else:
                frame_class["unmapped"] += 1
            frame_count[f] += 1
        key = " <- ".join([f for f in stack if isinstance(f, str)][:6])
        if key:
            stack_key_count[key] += 1

    top_frames = [{"frame": k, "count": v} for k, v in sorted(frame_count.items(), key=lambda kv: (-kv[1], kv[0]))[:15]]
    top_stacks = [{"stack": k, "count": v, "pct": round(100.0 * v / len(sites), 2) if sites else 0.0}
                  for k, v in sorted(stack_key_count.items(), key=lambda kv: (-kv[1], kv[0]))[:10]]

    dropped = (agg_latest or {}).get("dropped", 0)
    entry_outermost = (agg_latest or {}).get("entryOutermost")
    per_entry_outer = (agg_latest or {}).get("perEntryOuter") or {}
    coverage_ratio = None
    if entry_outermost and track == "profiler":
        coverage_ratio = round(tot_events / entry_outermost, 4) if entry_outermost else None

    uncovered = []
    if track == "entries":
        uncovered.append("UNCOVERED(type-from-profiler): entries 轨按入口名归并，无真实托管类型名")
    if sites == 0:
        uncovered.append("UNCOVERED(no-stack-samples): window 内无 site 采样记录")
    elif site_managed == 0:
        uncovered.append("UNCOVERED(managed-stack-not-resolved): site 采样无任何 M: 帧")
    if sites and site_unresolved_only > 0:
        uncovered.append("UNCOVERED(unresolved-only-sites): %d 条 site 采样全部帧未解析" % site_unresolved_only)
    if dropped:
        uncovered.append("UNCOVERED(ring-dropped): 事件丢弃 %d 条，总量为下界" % dropped)
    if identity["missing"]:
        uncovered.append("UNCOVERED(missing-exports): " + ", ".join(identity["missing"]))
    if not cur:
        uncovered.append("UNCOVERED(no-events): 窗口内无事件")

    result = OrderedDict()
    result["schema"] = SCHEMA
    result["identity"] = identity
    result["statuses"] = statuses
    result["window"] = {"tsMinMs": ts_min, "tsMaxMs": ts_max, "durationS": round(duration_s, 3)}
    result["totals"] = {
        "events": tot_events, "bytes": tot_bytes,
        "bytesPerS": round(tot_bytes / duration_s, 3) if duration_s > 0 else None,
        "objectsPerS": round(tot_events / duration_s, 3) if duration_s > 0 else None,
        "dropped": dropped,
        "dropRate": round(dropped / (tot_events + dropped), 4) if (tot_events + dropped) > 0 else 0.0,
        "track": track,
    }
    result["byClass"] = by_class_rows
    result["byEntry"] = by_entry_rows
    result["stacks"] = {
        "siteRecords": len(sites), "siteWithManagedFrame": site_managed,
        "managedFrameShare": round(site_managed / len(sites), 4) if sites else None,
        "frameClass": frame_class, "topFrames": top_frames, "topStacks": top_stacks,
    }
    result["coverage"] = {
        "entryOutermost": entry_outermost, "perEntryOuter": per_entry_outer,
        "profilerEvents": tot_events if track == "profiler" else None,
        "profilerToEntryRatio": coverage_ratio,
        "note": "profiler 事件与 entries 最外层计数是两条不同口径，比值只作覆盖参考，不可相加",
    }
    result["uncovered"] = uncovered
    result["productPass"] = False
    result["classification"] = "diagnostic/instrumented"
    return result


def write_outputs(result, outdir, events_path):
    os.makedirs(outdir, exist_ok=True)
    with open(os.path.join(outdir, "analysis.json"), "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, indent=2)
    with open(os.path.join(outdir, "by-class.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["class", "events", "bytes", "bytesPerS", "objectsPerS", "pctBytes"])
        for r in result["byClass"]:
            w.writerow([r["key"], r["events"], r["bytes"], r["bytesPerS"], r["objectsPerS"], r["pctBytes"]])
    with open(os.path.join(outdir, "by-entry.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["entry", "events", "bytes", "bytesPerS", "objectsPerS", "pctBytes"])
        for r in result["byEntry"]:
            w.writerow([r["key"], r["events"], r["bytes"], r["bytesPerS"], r["objectsPerS"], r["pctBytes"]])
    with open(os.path.join(outdir, "top-stacks.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["stack", "count", "pct"])
        for r in result["stacks"]["topStacks"]:
            w.writerow([r["stack"], r["count"], r["pct"]])
    with open(os.path.join(outdir, "analysis-input.json"), "w", encoding="utf-8") as f:
        json.dump({"events": os.path.abspath(events_path), "sha256": sha256_file(events_path)}, f, ensure_ascii=False, indent=2)


def selftest():
    """离线自检：合成事件流 + 手算期望值比对；同时覆盖 malformed 行不静默丢弃。"""
    here = os.path.dirname(os.path.abspath(__file__))
    fixture = os.path.join(here, "..", "fixtures", "synthetic-events.jsonl")
    expected_path = os.path.join(here, "..", "fixtures", "expected-analysis.json")
    recs, malformed = parse_lines(fixture)
    res = analyze(recs)
    with open(expected_path, "r", encoding="utf-8") as f:
        exp = json.load(f)
    checks = []

    def eq(name, got, want):
        ok = got == want
        checks.append({"check": name, "ok": ok, "got": got, "want": want})

    eq("totals.events", res["totals"]["events"], exp["totals"]["events"])
    eq("totals.bytes", res["totals"]["bytes"], exp["totals"]["bytes"])
    eq("totals.bytesPerS", res["totals"]["bytesPerS"], exp["totals"]["bytesPerS"])
    eq("window.durationS", res["window"]["durationS"], exp["window"]["durationS"])
    eq("byClass.first", [res["byClass"][0]["key"], res["byClass"][0]["bytes"]], exp["byClassFirst"])
    eq("byClass.count", len(res["byClass"]), exp["byClassCount"])
    eq("stacks.siteRecords", res["stacks"]["siteRecords"], exp["siteRecords"])
    eq("stacks.managedShare", res["stacks"]["managedFrameShare"], exp["managedFrameShare"])
    eq("coverage.entryOutermost", res["coverage"]["entryOutermost"], exp["entryOutermost"])
    eq("malformed", len(malformed), exp["malformed"])
    eq("productPass", res["productPass"], False)
    failed = [c for c in checks if not c["ok"]]
    out = {"schema": "etgm-alloc291-analyzer-selftest/1", "verdict": "PASS" if not failed else "FAIL",
           "checksTotal": len(checks), "checksFailed": len(failed), "failed": failed, "checks": checks}
    print(json.dumps(out, ensure_ascii=False, indent=2))
    return 0 if not failed else 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--events")
    ap.add_argument("--out")
    ap.add_argument("--selftest", action="store_true")
    args = ap.parse_args()
    if args.selftest:
        return selftest()
    if not args.events or not args.out:
        ap.error("--events and --out are required (or use --selftest)")
    recs, malformed = parse_lines(args.events)
    res = analyze(recs)
    res["input"] = {"events": os.path.abspath(args.events), "sha256": sha256_file(args.events),
                    "records": len(recs), "malformed": len(malformed)}
    write_outputs(res, args.out, args.events)
    print(json.dumps({k: res[k] for k in ("schema", "totals", "window", "uncovered")}, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
