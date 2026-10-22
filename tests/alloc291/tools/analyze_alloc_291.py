#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""analyze_alloc_291.py — #291 分配事件离线分析器（R1）

输入 events.jsonl（schema etgm-alloc291/1）；输出 analysis.json + by-class.csv + by-entry.csv + top-stacks.csv。
R1 口径：全量计数（agg 快照）与抽样明细（t='ev'）分开；窗切分取 window-start/window-end 的 agg 增量；
样本 track 必须与 ready.track 一致（混轨 ⇒ INVALID，不静默过滤）；栈只来自 t='site'；productPass=false。
"""
import argparse, csv, hashlib, json, os, sys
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
    recs, bad = [], []
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        for i, line in enumerate(f, 1):
            line = line.strip()
            if not line:
                continue
            try:
                o = json.loads(line)
                if not isinstance(o, dict):
                    raise ValueError("not an object")
                recs.append(o)
            except Exception as e:
                bad.append({"line": i, "error": str(e)[:120]})
    return recs, bad


def collect(records):
    c = {"identity": {"module": None, "track": None, "frida": None, "entryHooks": [], "missing": [],
                      "sampleEvery": None, "ringCapacity": None},
         "statuses": [], "events": [], "sites": [], "markers": [], "aggs": [], "invalid": []}
    for r in records:
        t = r.get("t")
        if t == "status":
            c["statuses"].append(r.get("code"))
            if r.get("module"):
                c["identity"]["module"] = r["module"]
            if r.get("frida"):
                c["identity"]["frida"] = r["frida"]
            for m in (r.get("missing") or []):
                if m not in c["identity"]["missing"]:
                    c["identity"]["missing"].append(m)
        elif t == "ready":
            c["identity"]["track"] = r.get("track")
            c["identity"]["entryHooks"] = r.get("entryHooks") or []
            c["identity"]["ringCapacity"] = r.get("ringCapacity")
            c["identity"]["sampleEvery"] = r.get("sampleEvery")
            if r.get("module"):
                c["identity"]["module"] = r["module"]
        elif t == "events":
            for e in (r.get("ev") or []):
                if e.get("schema") and e["schema"] != EV_SCHEMA:
                    continue
                c["events"].append(e)
        elif t == "site":
            c["sites"].append(r)
        elif t == "marker":
            c["markers"].append(r)
        elif t == "agg":
            c["aggs"].append(r)
        elif t == "stopped":
            st = r.get("status") or {}
            if st.get("track"):
                c["identity"]["track"] = st["track"]
    return c


def agg_at(c, label):
    hits = [a for a in c["aggs"] if a.get("marker") == label]
    return hits[-1] if hits else None


def num(a, k):
    return (a or {}).get(k) or 0


def delta(a0, a1, k):
    return num(a1, k) - num(a0, k)


def analyze(records):
    c = collect(records)
    identity = c["identity"]
    tracks = sorted({e.get("track") for e in c["events"] if e.get("track")})
    # ready 缺失时用样本轨兜底（attach-smoke/截断文件），避免静默 0 样本
    track = identity["track"] or (tracks[0] if tracks else None)
    identity["track"] = track
    if track and tracks and tracks != [track]:
        c["invalid"].append("INVALID(mixed-track): samples=%s ready=%s" % (tracks, track))

    a0, a1 = agg_at(c, "window-start"), agg_at(c, "window-end")
    has_window = bool(a0 and a1)
    ts0, ts1 = (a0 or {}).get("ts"), (a1 or {}).get("ts")
    dur = round((ts1 - ts0) / 1000.0, 3) if has_window else None

    keys = ("eventsTotal", "profilerBytes", "entryBytes", "bytesTotal", "sampleEvents", "sampleDropped", "sites", "sitesSkipped")
    win_full = {k: delta(a0, a1, k) for k in keys} if has_window else None
    if win_full:
        win_full["events"] = win_full.pop("eventsTotal")
        win_full["bytes"] = win_full.pop("bytesTotal")
    per_entry = {}
    if has_window:
        p0 = (a0 or {}).get("perEntryOuter", {})
        p1 = (a1 or {}).get("perEntryOuter", {})
        per_entry = {k: p1.get(k, 0) - p0.get(k, 0) for k in set(list(p0.keys()) + list(p1.keys()))}

    overall = c["aggs"][-1] if c["aggs"] else None
    full_overall = None
    if overall:
        full_overall = {"events": num(overall, "eventsTotal"), "profilerBytes": num(overall, "profilerBytes"),
                        "entryBytes": num(overall, "entryBytes"), "bytes": num(overall, "bytesTotal"),
                        "sampleEvents": num(overall, "sampleEvents"), "sampleDropped": num(overall, "sampleDropped"),
                        "residualDropped": num(overall, "residualDropped"), "sites": num(overall, "sites")}

    def in_win(e):
        return True if not has_window else (ts0 <= e.get("ts", 0) <= ts1)

    ev_win = [e for e in c["events"] if (e.get("track") or track) == track and in_win(e)]
    sites_win = [s for s in c["sites"] if in_win(s)]

    by_class, by_entry = defaultdict(lambda: {"events": 0, "bytes": 0}), defaultdict(lambda: {"events": 0, "bytes": 0})
    for e in ev_win:
        cls = e.get("clsName") or e.get("cls") or "unknown"
        sz = max(0, e.get("size") or 0)
        by_class[cls]["events"] += 1
        by_class[cls]["bytes"] += sz
        ent = e.get("entry") or "unknown"
        by_entry[ent]["events"] += 1
        by_entry[ent]["bytes"] += sz

    def rows(d, denom):
        out = []
        for k, v in d.items():
            out.append({"key": k, "events": v["events"], "bytes": v["bytes"],
                        "bytesPerS": round(v["bytes"] / dur, 3) if dur else None,
                        "objectsPerS": round(v["events"] / dur, 3) if dur else None,
                        "pctSampleBytes": round(100.0 * v["bytes"] / denom, 2) if denom else 0.0})
        out.sort(key=lambda r: (-r["bytes"], r["key"]))
        return out

    sample_bytes = sum(max(0, e.get("size") or 0) for e in ev_win)
    by_class_rows, by_entry_rows = rows(by_class, sample_bytes), rows(by_entry, sample_bytes)

    frame_count, stack_key_count = defaultdict(int), defaultdict(int)
    site_managed = site_unres = 0
    frame_class = {"managed": 0, "native": 0, "unmapped": 0, "error": 0}
    for s in sites_win:
        stack = s.get("stack") or []
        m = sum(1 for f in stack if isinstance(f, str) and f.startswith("M:"))
        site_managed += 1 if m > 0 else 0
        if stack and all((not isinstance(f, str)) or f.startswith("U:") for f in stack):
            site_unres += 1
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
    top_stacks = [{"stack": k, "count": v, "pct": round(100.0 * v / len(sites_win), 2) if sites_win else 0.0}
                  for k, v in sorted(stack_key_count.items(), key=lambda kv: (-kv[1], kv[0]))[:10]]

    entry_outer = sum(per_entry.values()) if has_window else None
    ratio = round(win_full["events"] / entry_outer, 4) if (win_full and entry_outer) else None
    denom = (win_full["sampleEvents"] + win_full["sampleDropped"]) if win_full else 0
    drop_rate = round(win_full["sampleDropped"] / denom, 4) if denom else 0.0

    uncovered = []
    if not has_window:
        uncovered.append("UNCOVERED(no-window-markers): 无 window-start/window-end 标记，样本按全段统计")
    uncovered.extend(c["invalid"])
    if not c["sites"]:
        uncovered.append("UNCOVERED(no-stack-samples): 无 site 采样记录")
    elif sites_win and site_managed == 0:
        uncovered.append("UNCOVERED(managed-stack-not-resolved): 窗内 site 采样无任何 M: 帧")
    if site_unres:
        uncovered.append("UNCOVERED(unresolved-only-sites): %d 条 site 采样全部帧未解析" % site_unres)
    if win_full and win_full["sampleDropped"]:
        uncovered.append("UNCOVERED(sample-dropped): 窗内抽样事件丢弃 %d 条（全量计数不受影响）" % win_full["sampleDropped"])
    if full_overall and full_overall.get("residualDropped"):
        uncovered.append("UNCOVERED(stop-residual-dropped): %d 条样本 stop 排空残留" % full_overall["residualDropped"])
    if identity["missing"]:
        uncovered.append("UNCOVERED(missing-exports): " + ", ".join(identity["missing"]))
    if not ev_win:
        uncovered.append("UNCOVERED(no-samples-in-window)")

    res = OrderedDict()
    res["schema"] = SCHEMA
    res["identity"] = identity
    res["statuses"] = c["statuses"]
    res["invalid"] = c["invalid"]
    res["window"] = {"hasMarkers": has_window, "startTsMs": ts0, "endTsMs": ts1, "durationS": dur,
                     "markers": [m.get("label") for m in c["markers"]]}
    res["fullCounters"] = {"overall": full_overall, "window": win_full}
    res["samples"] = {
        "window": {"count": len(ev_win), "bytes": sample_bytes,
                   "bytesPerS": round(sample_bytes / dur, 3) if dur else None,
                   "shareOfFullBytes": round(100.0 * sample_bytes / win_full["bytes"], 2) if (win_full and win_full["bytes"]) else None},
        "dropRateWindow": drop_rate,
    }
    res["byClass"] = by_class_rows
    res["byEntry"] = by_entry_rows
    res["stacks"] = {"siteRecords": len(sites_win), "siteWithManagedFrame": site_managed,
                     "managedFrameShare": round(site_managed / len(sites_win), 4) if sites_win else None,
                     "frameClass": frame_class, "topFrames": top_frames, "topStacks": top_stacks}
    res["coverage"] = {"entryOutermostDelta": entry_outer, "perEntryOuterDelta": per_entry,
                       "profilerEventsDelta": (win_full or {}).get("events"), "profilerToEntryRatio": ratio,
                       "note": "profiler 全量事件与 entries 最外层计数是两条口径，比值仅作覆盖参考，不可相加"}
    res["uncovered"] = uncovered
    res["productPass"] = False
    res["classification"] = "diagnostic/instrumented"
    return res


def write_outputs(res, outdir, events_path):
    os.makedirs(outdir, exist_ok=True)
    with open(os.path.join(outdir, "analysis.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, ensure_ascii=False, indent=2)
    for name, key, col in (("by-class.csv", "byClass", "class"), ("by-entry.csv", "byEntry", "entry")):
        with open(os.path.join(outdir, name), "w", encoding="utf-8", newline="") as f:
            w = csv.writer(f)
            w.writerow([col, "events", "bytes", "bytesPerS", "objectsPerS", "pctSampleBytes"])
            for r in res[key]:
                w.writerow([r["key"], r["events"], r["bytes"], r["bytesPerS"], r["objectsPerS"], r["pctSampleBytes"]])
    with open(os.path.join(outdir, "top-stacks.csv"), "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow(["stack", "count", "pct"])
        for r in res["stacks"]["topStacks"]:
            w.writerow([r["stack"], r["count"], r["pct"]])
    with open(os.path.join(outdir, "analysis-input.json"), "w", encoding="utf-8") as f:
        json.dump({"events": os.path.abspath(events_path), "sha256": sha256_file(events_path)}, f, ensure_ascii=False, indent=2)


def selftest():
    here = os.path.dirname(os.path.abspath(__file__))
    recs, bad = parse_lines(os.path.join(here, "..", "fixtures", "synthetic-events.jsonl"))
    res = analyze(recs)
    with open(os.path.join(here, "..", "fixtures", "expected-analysis.json"), "r", encoding="utf-8") as f:
        exp = json.load(f)
    checks = []

    def eq(n, got, want):
        checks.append({"check": n, "ok": got == want, "got": got, "want": want})

    eq("window.durationS", res["window"]["durationS"], exp["windowDurationS"])
    eq("full.window.events", res["fullCounters"]["window"]["events"], exp["windowFullEvents"])
    eq("full.window.bytes", res["fullCounters"]["window"]["bytes"], exp["windowFullBytes"])
    eq("samples.window.count", res["samples"]["window"]["count"], exp["windowSamples"])
    eq("samples.dropRate", res["samples"]["dropRateWindow"], exp["sampleDropRate"])
    eq("stacks.siteRecords", res["stacks"]["siteRecords"], exp["windowSites"])
    eq("stacks.managedShare", res["stacks"]["managedFrameShare"], exp["managedShare"])
    eq("coverage.ratio", res["coverage"]["profilerToEntryRatio"], exp["coverageRatio"])
    eq("invalid.empty", res["invalid"], [])
    eq("malformed", len(bad), exp["malformed"])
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
    recs, bad = parse_lines(args.events)
    res = analyze(recs)
    res["input"] = {"events": os.path.abspath(args.events), "sha256": sha256_file(args.events),
                    "records": len(recs), "malformed": len(bad)}
    write_outputs(res, args.out, args.events)
    print(json.dumps({k: res[k] for k in ("schema", "window", "fullCounters", "samples", "uncovered")}, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
