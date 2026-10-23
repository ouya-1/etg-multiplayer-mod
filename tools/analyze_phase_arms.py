#!/usr/bin/env python3
"""#308 v2 相位-臂分析器（只读，productAcceptance=false）。

读 47 列 phase-trace.tsv，按桶/臂/段计算 modHookMs 中位数、Δ% 与 bootstrap 95% CI，
并按 docs/current/issue308-bench-prereg-v2-20261023.md 的状态机 fail-closed 输出。

v2 与 v1 的差别（见预注册 §1）：
  * 低桶是 0-10（票面 modHook 0-10 弹桶），exact-0 只作 exploratory；
  * 场景 14s on/14s off、72 发/1s、0.4s 到达；
  * 本工具是 v2 的唯一分析器（v1 的 PowerShell 分析器已损坏，其历史结果保留在 build/ 内）。

v5（只加指标开关，不改判据）：
  * --metric 取 modHookMs（默认，历史行为）/ totalMs / preRenderMs / longFrameRate；
  * longFrameRate 是段内 totalMs>50ms 的帧占比（百分数 0..100）；
  * preRenderMs 的 -1 哨兵逐帧剔除，并在 coverage.excludedMetricSentinel 计数；
  * 状态机仍只用 --mde / --min-* / --max-ci-halfwidth。
"""
import argparse
import json
import math
import os
import random
import statistics
import sys

HEADER = [
    "frame", "realSeconds", "totalMs", "updateMs", "modHookMs", "modOverlapMs",
    "otherUpdateMs", "probeLateMs", "preRenderMs", "renderCpuMs", "frameGapWaitMs",
    "postRenderGapMs", "unaccountedMs", "phasesSumMs", "gc0Delta", "gcInPhase",
    "gc1Delta", "heapBytes", "deltaTimeMs", "loading", "longFrame", "maxPhase",
    "classify", "renderPresentMs", "frameEndGapMs", "cpuUserMs", "cpuKernelMs",
    "wallMinusCpuMs", "pageFaults", "mainCpuUserMs", "mainCpuKernelMs",
    "enemyProjectiles", "playerProjectiles", "otherProjectiles", "modAllocKb",
    "ioReadKb", "ioWriteKb", "workingSetMb", "nearestEnemyProjDistPx",
    "enemyProjWithin64px", "scenarioActive", "scenarioTick", "armId",
    "hitDamageCalls", "hitEnemyDieInAir", "hitEnemyDieInAirNear64", "hitPostEvents",
]
REQUIRED = ["realSeconds", "totalMs", "loading", "enemyProjectiles", "modHookMs",
            "armId", "scenarioActive", "hitDamageCalls", "hitEnemyDieInAir",
            "hitEnemyDieInAirNear64", "hitPostEvents"]


def parse_args(argv=None):
    p = argparse.ArgumentParser()
    p.add_argument("--run", required=True)
    p.add_argument("--out", default="")
    p.add_argument("--buckets", default="0-10,61+")
    p.add_argument("--metric", default="modHookMs",
                   choices=["modHookMs", "totalMs", "preRenderMs", "longFrameRate"])
    p.add_argument("--mde", type=float, default=5.0)
    p.add_argument("--min-segments", type=int, default=5)
    p.add_argument("--min-frames", type=int, default=300)
    p.add_argument("--max-ci-halfwidth", type=float, default=0.0)
    p.add_argument("--min-segment-seconds", type=float, default=12.0)
    p.add_argument("--prereg", default="docs/current/issue308-bench-prereg-v2-20261023.md")
    p.add_argument("--bootstrap", type=int, default=10000)
    p.add_argument("--seed", type=int, default=20261023)
    return p.parse_args(argv)


def parse_bucket(spec):
    """'0' / '0-10' / '61+' -> dict(min,max,exact,id)."""
    text = spec.strip()
    if not text:
        return None
    if text.endswith("+"):
        try:
            lo = int(text[:-1])
        except ValueError:
            return None
        return {"spec": text, "id": "B%d" % lo, "min": float(lo), "max": None, "exact": False}
    if "-" in text:
        parts = text.split("-")
        if len(parts) != 2:
            return None
        try:
            lo, hi = int(parts[0]), int(parts[1])
        except ValueError:
            return None
        if hi < lo:
            return None
        return {"spec": text, "id": "B%d-%d" % (lo, hi), "min": float(lo),
                "max": float(hi), "exact": False}
    try:
        exact = int(text)
    except ValueError:
        return None
    return {"spec": text, "id": "B%d" % exact, "min": float(exact),
            "max": float(exact), "exact": True}


def in_bucket(value, spec):
    if value is None or value < 0:
        return False
    if value < spec["min"]:
        return False
    if spec["max"] is not None and value > spec["max"]:
        return False
    return True


def num(row, key):
    raw = row.get(key)
    if raw is None or raw == "":
        return None
    try:
        return float(raw)
    except ValueError:
        return None


def median(values):
    return statistics.median(values) if values else None


LONG_FRAME_MS = 50.0


def unit_for(metric):
    return "%" if metric == "longFrameRate" else "ms"


def format_value(value, metric):
    if value is None:
        return "n/a"
    return "%.2f" % value if metric == "longFrameRate" else "%.3f" % value


def metric_frame_value(row, metric):
    """逐帧指标值 -> (value, sentinel)。sentinel=True 表示 -1 哨兵，整帧剔除。"""
    if metric == "longFrameRate":
        total = num(row, "totalMs")
        if total is None or total < 0:
            return None, False
        return (1.0 if total > LONG_FRAME_MS else 0.0), False
    value = num(row, metric)
    if value is None:
        return None, False
    if metric == "preRenderMs" and value < 0:
        return None, True
    return value, False


def metric_segment_value(values, metric):
    """段内取值：ms 指标取中位数；longFrameRate 取 totalMs>50ms 帧占比（百分数）。"""
    if not values:
        return None
    if metric == "longFrameRate":
        return sum(values) / len(values) * 100.0
    return statistics.median(values)


def bootstrap_ci(arm0, arm1, iterations, seed):
    if not arm0 or not arm1:
        return None
    rng = random.Random(seed)
    deltas = []
    for _ in range(iterations):
        s0 = [arm0[rng.randrange(len(arm0))] for _ in range(len(arm0))]
        s1 = [arm1[rng.randrange(len(arm1))] for _ in range(len(arm1))]
        m0, m1 = statistics.median(s0), statistics.median(s1)
        if m0:
            deltas.append((m1 - m0) / m0 * 100.0)
    if not deltas:
        return None
    deltas.sort()
    lo = deltas[int(0.025 * len(deltas))]
    hi = deltas[int(0.975 * len(deltas)) - 1]
    return [lo, hi]


def find_tsv(run_path):
    if os.path.isfile(run_path):
        return run_path
    candidates = [
        os.path.join(run_path, "phase-trace.tsv"),
        os.path.join(run_path, "B", "phase-trace.tsv"),
        os.path.join(run_path, "native", "B", "phase-trace.tsv"),
        os.path.join(run_path, "native", "A", "phase-trace.tsv"),
    ]
    for path in candidates:
        if os.path.isfile(path):
            return path
    return None


def write_outputs(summary, out_dir, run_id):
    os.makedirs(out_dir, exist_ok=True)
    json_path = os.path.join(out_dir, "summary.json")
    with open(json_path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(summary, fh, ensure_ascii=False, indent=1, sort_keys=False)
        fh.write("\n")
    metric = summary.get("metric", "modHookMs")
    unit = unit_for(metric)
    label = "%s (%s)" % (metric, unit)
    version = "v2" if metric == "modHookMs" else "v5"
    md = []
    md.append("# #308 %s 相位-臂摘要" % version + (" — " + run_id if run_id else ""))
    md.append("")
    md.append("- state: **%s**" % summary["state"])
    md.append("- metric: **%s**（单位 %s）" % (metric, unit))
    if metric == "longFrameRate":
        md.append("- 长帧阈值: totalMs > %.0f ms（段内占比，百分数）" % LONG_FRAME_MS)
    md.append("- productAcceptance: false")
    md.append("- prereg: %s" % summary["prereg"])
    md.append("- tsv: %s" % summary.get("tsv"))
    coverage = summary.get("coverage", {})
    md.append("- rows(total/valid): %s / %s" % (coverage.get("totalRows", "n/a"), coverage.get("validRows", "n/a")))
    md.append("- window: %s" % summary.get("checks", {}).get("windowRule"))
    md.append("- reasons: %s" % ("; ".join(summary.get("reasons") or []) or "none"))
    md.append("")
    md.append("| 桶 | arm0 段/帧 | arm0 中位 %s | arm1 段/帧 | arm1 中位 %s | Δ%% | 95%% CI | 达标 |" % (
        label, label))
    md.append("|---|---|---|---|---|---|---|---|")
    for bid, b in summary.get("buckets", {}).items():
        ci = b.get("ci95")
        ci_text = "n/a" if ci is None else "[%.2f, %.2f]" % (ci[0], ci[1])
        md.append("| %s | %d/%d | %s | %d/%d | %s | %s | %s | %s |" % (
            bid, b["arm0"]["segments"], b["arm0"]["frames"],
            format_value(b["arm0"]["medianMs"], metric),
            b["arm1"]["segments"], b["arm1"]["frames"],
            format_value(b["arm1"]["medianMs"], metric),
            "n/a" if b["deltaPct"] is None else "%.2f" % b["deltaPct"],
            ci_text, "yes" if b["eligible"] else "no:" + ",".join(b["reasons"])))
    md.append("")
    if summary.get("exploratory"):
        ex = summary["exploratory"]
        md.append("## exploratory（不参与判定）")
        md.append("")
        if "exactZero" in ex:
            e = ex["exactZero"]
            md.append("- exact-0: arm0 %d 帧 / arm1 %d 帧；%s" % (
                e["arm0"]["frames"], e["arm1"]["frames"], e.get("note", "")))
        if "bucket1to60" in ex:
            b = ex["bucket1to60"]
            md.append("- 1–60 桶（modHookMs，exploratory）: arm0 %d 帧 (med %s ms), arm1 %d 帧 (med %s ms), Δ %s%%" % (
                b["arm0"]["frames"], b["arm0"]["medianMs"], b["arm1"]["frames"],
                b["arm1"]["medianMs"], "n/a" if b["deltaPct"] is None else "%.2f" % b["deltaPct"]))
        if "hitTrace" in ex:
            h = ex["hitTrace"]
            md.append("- hit trace: sampled %d 帧，任一命中事件 %d 帧；合计 %s" % (
                h["sampledFrames"], h["framesWithAnyHitEvent"], h["sums"]))
    with open(os.path.join(out_dir, "summary.md"), "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(md) + "\n")
    return json_path


def main(argv=None):
    args = parse_args(argv)
    run_path = os.path.abspath(args.run)
    run_id = os.path.basename(run_path.rstrip("\\/")) or "run"
    if os.path.isfile(run_path):
        run_id = os.path.basename(os.path.dirname(run_path))
    out_dir = os.path.abspath(args.out) if args.out else os.path.join(
        os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "build", "lane-308", "phase-arms-v2", run_id)
    buckets = [b for b in (parse_bucket(s) for s in args.buckets.split(",")) if b]
    summary = {
        "schema": 2, "ticket": "#308",
        "mode": "phase-arms-v2" if args.metric == "modHookMs" else "phase-arms-v5",
        "metric": args.metric, "metricUnit": unit_for(args.metric),
        "productAcceptance": False, "nativeExecution": False,
        "prereg": args.prereg, "sourceRun": run_path, "tsv": None,
        "generatedAt": __import__("datetime").datetime.now().astimezone().isoformat(),
        "state": "NOT_EVALUATED(incomplete)", "reasons": [], "uncovered": [],
        "params": {"mdeModHookPct": args.mde, "minSegmentsPerArm": args.min_segments,
                   "minFramesPerBucket": args.min_frames,
                   "minSegmentSeconds": args.min_segment_seconds,
                   "buckets": [b["spec"] for b in buckets],
                   "bootstrapIterations": args.bootstrap, "bootstrapSeed": args.seed},
    }
    tsv = find_tsv(run_path)
    if not buckets:
        summary["state"] = "UNCOVERED(bucket-spec)"
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0
    has_prereg = any(b["spec"] in ("0", "0-10") for b in buckets) and any(b["spec"] == "61+" for b in buckets)
    if not has_prereg:
        summary["state"] = "UNCOVERED(bucket-set-not-prereg)"
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0
    if not tsv:
        summary["state"] = "UNCOVERED(no-tsv)"
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0
    summary["tsv"] = tsv

    with open(tsv, encoding="utf-8-sig") as fh:
        lines = fh.read().splitlines()
    if not lines:
        summary["state"] = "UNCOVERED(header)"
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0
    header = lines[0].split("\t")
    missing = [c for c in REQUIRED if c not in header]
    if len(header) != len(HEADER) or missing:
        summary["state"] = "UNCOVERED(header)"
        summary["reasons"] = ["header columns=%d/%d" % (len(header), len(HEADER)),
                              "missing=" + ",".join(missing)]
        summary["checks"] = {"headerColumns": len(header), "expectedColumns": len(HEADER), "missing": missing}
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0

    rows = []
    malformed = 0
    for line in lines[1:]:
        parts = line.split("\t")
        if len(parts) != len(HEADER):
            malformed += 1
            continue
        rows.append(dict(zip(header, parts)))
    summary["checks"] = {"headerColumns": len(header), "expectedColumns": len(HEADER),
                         "malformedRows": malformed,
                         "windowRule": "first frame with scenarioActive=1 and enemyProjectiles>0"}

    start = None
    for i, row in enumerate(rows):
        active = num(row, "scenarioActive")
        enemy = num(row, "enemyProjectiles")
        if active is not None and int(active) == 1 and enemy is not None and enemy > 0:
            start = i
            break
    if start is None:
        summary["state"] = "UNCOVERED(no-scenario-active-frame)"
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0
    summary["coverage"] = {
        "totalRows": len(lines) - 1, "malformedRows": malformed,
        "rowsBeforeWindow": start, "windowRows": len(rows) - start,
        "validRows": 0, "excludedLoading": 0, "excludedTotalMsNegative": 0,
        "excludedArmIdNegative": 0, "excludedMetricSentinel": 0,
        "armValuesSeen": [], "framesPerArm": {"arm0": 0, "arm1": 0},
        "bucketFramesPerArm": {}, "segments": 0,
        "windowStartFrame": num(rows[start], "frame"), "windowStartSeconds": num(rows[start], "realSeconds"),
        "windowStartEnemy": num(rows[start], "enemyProjectiles"),
    }
    valid = []
    for row in rows[start:]:
        if num(row, "loading") is not None and int(num(row, "loading")) == 1:
            summary["coverage"]["excludedLoading"] += 1
            continue
        total = num(row, "totalMs")
        if total is None or total < 0:
            summary["coverage"]["excludedTotalMsNegative"] += 1
            continue
        arm = num(row, "armId")
        if arm is None or arm < 0:
            summary["coverage"]["excludedArmIdNegative"] += 1
            continue
        if arm not in (0.0, 1.0):
            summary["coverage"]["excludedArmIdNegative"] += 1
            continue
        valid.append(row)
        summary["coverage"]["framesPerArm"]["arm1" if arm == 1.0 else "arm0"] += 1
    summary["coverage"]["validRows"] = len(valid)
    if args.metric == "preRenderMs":
        summary["coverage"]["excludedMetricSentinel"] = sum(
            1 for r in valid if metric_frame_value(r, args.metric)[1])
    summary["coverage"]["armValuesSeen"] = sorted({num(r, "armId") for r in valid})
    if not valid:
        summary["state"] = "NOT_EVALUATED(no-window-frames)"
        write_outputs(summary, out_dir, run_id)
        print("PHASE-ARMS-SUMMARY state=%s out=%s" % (summary["state"], out_dir))
        return 0

    # 段：armId 连续极大区间
    segments = []
    current = []
    for row in valid:
        arm = num(row, "armId")
        if current and arm != num(current[-1], "armId"):
            segments.append(current)
            current = []
        current.append(row)
    if current:
        segments.append(current)
    qualified = []
    for seg in segments:
        duration = num(seg[-1], "realSeconds") - num(seg[0], "realSeconds")
        if duration >= args.min_segment_seconds:
            qualified.append({"arm": num(seg[0], "armId"), "duration": duration, "rows": seg})
    summary["coverage"]["segments"] = len(segments)
    summary["coverage"]["qualifiedSegments"] = len(qualified)

    bucket_reports = {}
    for bucket in buckets:
        arm0_medians, arm1_medians = [], []
        frames0 = frames1 = 0
        for seg in qualified:
            picked = []
            for row in seg["rows"]:
                if not in_bucket(num(row, "enemyProjectiles"), bucket):
                    continue
                value, sentinel = metric_frame_value(row, args.metric)
                if sentinel or value is None:
                    continue
                picked.append(value)
            if not picked:
                continue
            med = metric_segment_value(picked, args.metric)
            if seg["arm"] == 0.0:
                arm0_medians.append(med)
                frames0 += len(picked)
            else:
                arm1_medians.append(med)
                frames1 += len(picked)
        report = {
            "id": bucket["id"], "spec": bucket["spec"], "metric": args.metric,
            "unit": unit_for(args.metric),
            "arm0": {"segments": len(arm0_medians), "frames": frames0,
                     "medianMs": median(arm0_medians)},
            "arm1": {"segments": len(arm1_medians), "frames": frames1,
                     "medianMs": median(arm1_medians)},
        }
        delta = None
        if report["arm0"]["medianMs"] and report["arm1"]["medianMs"] is not None:
            delta = (report["arm1"]["medianMs"] - report["arm0"]["medianMs"]) / report["arm0"]["medianMs"] * 100.0
        report["deltaPct"] = delta
        report["ci95"] = bootstrap_ci(arm0_medians, arm1_medians, args.bootstrap, args.seed)
        reasons = []
        if report["arm0"]["medianMs"] is None:
            reasons.append("arm0-no-segment")
        elif report["arm0"]["medianMs"] == 0.0:
            reasons.append("arm0-median-zero")
        if report["arm1"]["medianMs"] is None:
            reasons.append("arm1-no-segment")
        if report["arm0"]["segments"] < args.min_segments:
            reasons.append("arm0-segments=%d/%d" % (report["arm0"]["segments"], args.min_segments))
        if report["arm1"]["segments"] < args.min_segments:
            reasons.append("arm1-segments=%d/%d" % (report["arm1"]["segments"], args.min_segments))
        if frames0 < args.min_frames:
            reasons.append("arm0-frames=%d/%d" % (frames0, args.min_frames))
        if frames1 < args.min_frames:
            reasons.append("arm1-frames=%d/%d" % (frames1, args.min_frames))
        report["eligible"] = not reasons
        report["reasons"] = reasons
        bucket_reports[bucket["id"]] = report
        summary["coverage"]["bucketFramesPerArm"][bucket["id"]] = {"arm0": frames0, "arm1": frames1}
    summary["buckets"] = bucket_reports

    # exploratory: exact-0、1-60、hit trace
    exact = {"id": "B0", "spec": "0"}
    ex0 = {"arm0": {"frames": 0}, "arm1": {"frames": 0}}
    for seg in qualified:
        for row in seg["rows"]:
            if num(row, "enemyProjectiles") == 0:
                key = "arm1" if num(row, "armId") == 1.0 else "arm0"
                ex0[key]["frames"] += 1
    ex0["note"] = ("exact-0 只作 exploratory；真实战斗房间的自然敌人开火把 0 桶抬到 ~5 发，"
                   "样本不足时记 UNCOVERED(exact-zero-ambient-floor)，不作为整台失败。")
    ex0["state"] = "UNCOVERED(exact-zero-ambient-floor)" if (ex0["arm0"]["frames"] < args.min_frames or ex0["arm1"]["frames"] < args.min_frames) else "COLLECTED"
    summary["exploratory"] = {"exactZero": ex0}
    e0, e1 = [], []
    for seg in qualified:
        for row in seg["rows"]:
            enemy = num(row, "enemyProjectiles")
            if enemy is None or enemy < 1 or enemy > 60:
                continue
            value = num(row, "modHookMs")
            if value is None:
                continue
            (e0 if num(row, "armId") == 0.0 else e1).append(value)
    em0, em1 = median(e0), median(e1)
    summary["exploratory"]["bucket1to60"] = {
        "exploratory": True,
        "arm0": {"frames": len(e0), "medianMs": em0},
        "arm1": {"frames": len(e1), "medianMs": em1},
        "deltaPct": (em1 - em0) / em0 * 100.0 if em0 and em1 is not None else None,
    }
    hit_sampled = hit_any = 0
    sums = {"hitDamageCalls": 0.0, "hitEnemyDieInAir": 0.0, "hitEnemyDieInAirNear64": 0.0, "hitPostEvents": 0.0}
    for row in valid:
        vals = [num(row, k) for k in sums]
        if any(v is None or v < 0 for v in vals):
            continue
        hit_sampled += 1
        for k, v in zip(sums, vals):
            sums[k] += v
        if vals[0] + vals[1] + vals[3] > 0:
            hit_any += 1
    summary["exploratory"]["hitTrace"] = {"exploratory": True, "sampledFrames": hit_sampled,
                                          "framesWithAnyHitEvent": hit_any,
                                          "unsampledFrames": len(valid) - hit_sampled, "sums": sums}

    # 状态机
    reasons = []
    no_data, insufficient, effect_eligible, effect_ineligible, zero_eligible, effect_unsigned = [], [], [], [], [], []
    for bid, b in bucket_reports.items():
        has_data = b["arm0"]["medianMs"] is not None and b["arm1"]["medianMs"] is not None and b["deltaPct"] is not None
        if not has_data:
            no_data.append(bid)
            continue
        if abs(b["deltaPct"]) < args.mde:
            (zero_eligible if b["eligible"] else insufficient).append(bid)
        else:
            if not b["eligible"]:
                effect_ineligible.append(bid)
                insufficient.append(bid)
                continue
            ci = b["ci95"]
            if ci is not None and (ci[0] > 0 or ci[1] < 0):
                effect_eligible.append(bid)
            else:
                effect_unsigned.append(bid)
    wide = []
    if args.max_ci_halfwidth > 0:
        for bid, b in bucket_reports.items():
            ci = b.get("ci95")
            if ci is not None and (ci[1] - ci[0]) / 2.0 > args.max_ci_halfwidth:
                wide.append(bid)
    if effect_eligible:
        state = "OBSERVED_EFFECT"
        reasons.append("effect-buckets:" + "|".join(effect_eligible))
    elif effect_unsigned:
        state = "INCONCLUSIVE"
        reasons.append("ci-contains-zero:" + "|".join(effect_unsigned))
    elif effect_ineligible:
        state = "NOT_EVALUATED(sample-insufficient)"
    elif no_data:
        state = "NOT_EVALUATED(no-bucket-data)"
        reasons.append("no-bucket-data:" + "|".join(no_data))
    elif insufficient:
        state = "NOT_EVALUATED(sample-insufficient)"
        reasons.append("sample-insufficient:" + "|".join(insufficient))
    elif wide:
        state = "NOT_EVALUATED(ci-too-wide)"
        reasons.append("ci-too-wide:" + "|".join(wide))
    elif len(zero_eligible) == len(bucket_reports):
        state = "ZERO_WITHIN_BAND"
    else:
        state = "NOT_EVALUATED(incomplete)"
    summary["state"] = state
    summary["reasons"] = reasons + [r for b in bucket_reports.values() for r in b["reasons"]]
    if state.startswith(("NOT_EVALUATED", "UNCOVERED")):
        summary["uncovered"] = [state]
    write_outputs(summary, out_dir, run_id)
    print("PHASE-ARMS-SUMMARY state=%s rows=%d valid=%d out=%s" % (state, len(lines) - 1, len(valid), out_dir))
    print("SUMMARY-JSON %s" % os.path.join(out_dir, "summary.json"))
    print("SUMMARY-MD %s" % os.path.join(out_dir, "summary.md"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
