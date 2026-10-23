#!/usr/bin/env python3
"""#308 v2 分析器自测：合成 47 列 fixture，断言状态机与样本门槛。"""
import json
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
FIX = os.path.join(ROOT, "build", "lane-308", "analyzer-v2-fixtures")
ANALYZER = os.path.join(HERE, "analyze_phase_arms.py")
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


def row(i, arm, enemy, mod, scenario=1, loading=0, total=10.0, pre=None):
    values = {name: "0" for name in HEADER}
    values.update({
        "frame": str(i), "realSeconds": "%.3f" % (i / 60.0), "totalMs": "%.4f" % total,
        "modHookMs": "%.4f" % mod, "enemyProjectiles": str(enemy),
        "scenarioActive": str(scenario), "armId": str(arm), "loading": str(loading),
    })
    if pre is not None:
        values["preRenderMs"] = "%.4f" % pre
    return "\t".join(values[name] for name in HEADER)


def write_case(name, lines, header=None):
    out = os.path.join(FIX, name)
    if os.path.isdir(out):
        shutil.rmtree(out)
    os.makedirs(os.path.join(out, "B"))
    with open(os.path.join(out, "B", "phase-trace.tsv"), "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\t".join(header or HEADER) + "\n")
        fh.write("\n".join(lines) + "\n")
    return out


def build_uniform(arm1_scale=1.0, segments_per_arm=13, frames_per_segment=840, bucket_mix="both"):
    """14s 段交替；段内前半 61+、后半 0-10；两臂同构。"""
    lines = []
    i = 0
    for seg in range(segments_per_arm * 2):
        arm = seg % 2
        for f in range(frames_per_segment):
            phase = f < frames_per_segment // 2
            enemy = 72 if (phase or bucket_mix == "high") else 3
            base = 0.80
            if arm == 1:
                base *= arm1_scale
            lines.append(row(i, arm, enemy, base))
            i += 1
    return lines


def build_ms_metric(metric, arm1_scale=1.0, segments_per_arm=13, frames_per_segment=840,
                    sentinel_per_segment=0, base=10.0):
    """v5 ms 指标：段内前半 61+、后半 0-10；只把目标指标按 arm1_scale 缩放。"""
    lines = []
    i = 0
    half = frames_per_segment // 2
    for seg in range(segments_per_arm * 2):
        arm = seg % 2
        for f in range(frames_per_segment):
            value = base * (arm1_scale if arm == 1 else 1.0)
            total = value if metric == "totalMs" else 10.0
            pre = value if metric == "preRenderMs" else None
            if metric == "preRenderMs" and arm == 0 and f < sentinel_per_segment:
                pre = -1.0
            lines.append(row(i, arm, 72 if f < half else 3, 0.80, total=total, pre=pre))
            i += 1
    return lines


def build_longframe(per_segment=8, arm1_extra=8, segments_per_arm=13, frames_per_segment=800):
    """v5 longFrameRate：arm0 每段 per_segment 帧 totalMs>50，arm1 再加 arm1_extra；长帧均分到两个桶。"""
    lines = []
    i = 0
    half = frames_per_segment // 2
    for seg in range(segments_per_arm * 2):
        arm = seg % 2
        n_long = per_segment + (arm1_extra if arm == 1 else 0)
        long_idx = set()
        for k in range(n_long):
            base = (k * half) // n_long
            long_idx.add(base if k % 2 == 0 else half + base)
        for f in range(frames_per_segment):
            lines.append(row(i, arm, 72 if f < half else 3, 0.80,
                             total=60.0 if f in long_idx else 10.0))
            i += 1
    return lines


def run_case(name, path, expect, extra_args=None):
    out = os.path.join(path, "out")
    cmd = [sys.executable, ANALYZER, "--run", path, "--out", out]
    if extra_args:
        cmd.extend(extra_args)
    proc = subprocess.run(cmd, capture_output=True, text=True)
    summary_path = os.path.join(out, "summary.json")
    summary = json.load(open(summary_path, encoding="utf-8")) if os.path.isfile(summary_path) else {}
    ok = proc.returncode == 0 and summary.get("state") == expect
    print("CASE %-22s expect=%-38s actual=%-38s %s" % (name, expect, summary.get("state"), "PASS" if ok else "FAIL"))
    if not ok:
        print(proc.stdout[-2000:])
        print(proc.stderr[-2000:])
    return ok, summary


def main():
    os.makedirs(FIX, exist_ok=True)
    results = []

    # 1) 零差：两臂同构 → ZERO_WITHIN_BAND
    p = write_case("case-1-zero", build_uniform())
    results.append(run_case("case-1-zero", p, "ZERO_WITHIN_BAND")[0])

    # 2) +10% 效应，段间零方差 → OBSERVED_EFFECT
    p = write_case("case-2-effect10", build_uniform(arm1_scale=1.10))
    results.append(run_case("case-2-effect10", p, "OBSERVED_EFFECT")[0])

    # 3) 样本不足：3 段/臂 → NOT_EVALUATED(sample-insufficient)
    p = write_case("case-3-insufficient", build_uniform(segments_per_arm=3))
    results.append(run_case("case-3-insufficient", p, "NOT_EVALUATED(sample-insufficient)")[0])

    # 4) 42 列 → UNCOVERED(header)
    p = write_case("case-4-columns42", build_uniform(), header=HEADER[:-5])
    results.append(run_case("case-4-columns42", p, "UNCOVERED(header)")[0])

    # 5) 47 列但缺 armId → UNCOVERED(header)
    header_no_arm = [h for h in HEADER if h != "armId"]
    p = write_case("case-5-missing-armid", [row(i, 0, 3, 0.8) for i in range(300)], header=header_no_arm)
    results.append(run_case("case-5-missing-armid", p, "UNCOVERED(header)")[0])

    # 6) exact-0 不足但 0-10/61+ 充足 → ZERO_WITHIN_BAND + exact-0 UNCOVERED
    p = write_case("case-6-exact-zero", build_uniform())
    ok, summary = run_case("case-6-exact-zero", p, "ZERO_WITHIN_BAND")
    ex = summary.get("exploratory", {}).get("exactZero", {})
    print("  exact-0 state=%s frames=%s/%s" % (ex.get("state"), ex.get("arm0", {}).get("frames"), ex.get("arm1", {}).get("frames")))
    results.append(ok and ex.get("state") == "UNCOVERED(exact-zero-ambient-floor)")

    # 7) +10% 但段间方差大（CI 含 0）→ INCONCLUSIVE
    lines = []
    i = 0
    for seg in range(26):
        arm = seg % 2
        for f in range(840):
            enemy = 72 if f < 420 else 3
            base = 0.80 * (1.0 + 0.35 * ((seg // 2) % 3 - 1))
            if arm == 1:
                base *= 1.10
            lines.append(row(i, arm, enemy, base))
            i += 1
    p = write_case("case-7-inconclusive", lines)
    results.append(run_case("case-7-inconclusive", p, "INCONCLUSIVE")[0])

    # 8) 桶集不含 0-10 与 61+ → UNCOVERED(bucket-set-not-prereg)
    p = write_case("case-8-bucket-set", build_uniform())
    results.append(run_case("case-8-bucket-set", p, "UNCOVERED(bucket-set-not-prereg)", ["--buckets", "1-60"])[0])

    # --- v5 主指标（--metric），判据/门槛不变 ---

    # 9) totalMs 两臂 +10% → OBSERVED_EFFECT，mode=phase-arms-v5
    p = write_case("case-9-totalms-effect10", build_ms_metric("totalMs", arm1_scale=1.10))
    ok, summary = run_case("case-9-totalms-effect10", p, "OBSERVED_EFFECT", ["--metric", "totalMs"])
    print("  metric=%s unit=%s mode=%s" % (summary.get("metric"), summary.get("metricUnit"), summary.get("mode")))
    results.append(ok and summary.get("metric") == "totalMs" and summary.get("mode") == "phase-arms-v5")

    # 10) totalMs 零差 → ZERO_WITHIN_BAND
    p = write_case("case-10-totalms-zero", build_ms_metric("totalMs"))
    results.append(run_case("case-10-totalms-zero", p, "ZERO_WITHIN_BAND", ["--metric", "totalMs"])[0])

    # 11) preRenderMs：arm0 每段 1 帧 -1 哨兵被剔除，+10% 仍判 OBSERVED_EFFECT
    p = write_case("case-11-prerender-sentinel",
                   build_ms_metric("preRenderMs", arm1_scale=1.10, base=4.0, sentinel_per_segment=1))
    ok, summary = run_case("case-11-prerender-sentinel", p, "OBSERVED_EFFECT", ["--metric", "preRenderMs"])
    cov = summary.get("coverage", {})
    b61 = summary.get("buckets", {}).get("B61", {}).get("arm0", {})
    exp_frames = 13 * (840 // 2 - 1)
    print("  sentinel=%s B61 arm0 frames=%s/%s median=%s" % (
        cov.get("excludedMetricSentinel"), b61.get("frames"), exp_frames, b61.get("medianMs")))
    results.append(ok and cov.get("excludedMetricSentinel") == 13
                   and b61.get("frames") == exp_frames and b61.get("medianMs") == 4.0)

    # 12) longFrameRate：段内长帧占比 1% → 2% → OBSERVED_EFFECT
    p = write_case("case-12-longframe-effect", build_longframe())
    ok, summary = run_case("case-12-longframe-effect", p, "OBSERVED_EFFECT", ["--metric", "longFrameRate"])
    rates = [(bid, b["arm0"]["medianMs"], b["arm1"]["medianMs"], b["deltaPct"])
             for bid, b in sorted(summary.get("buckets", {}).items())]
    print("  longframe rate pct arm0/arm1: %s" % rates)
    results.append(ok and summary.get("metric") == "longFrameRate" and summary.get("mode") == "phase-arms-v5")

    # 13) longFrameRate 零差 → ZERO_WITHIN_BAND
    p = write_case("case-13-longframe-zero", build_longframe(arm1_extra=0))
    results.append(run_case("case-13-longframe-zero", p, "ZERO_WITHIN_BAND", ["--metric", "longFrameRate"])[0])

    # 14) 默认（不传 --metric）行为不变：mode=phase-arms-v2、metric=modHookMs
    p = write_case("case-14-default-mode", build_ms_metric("totalMs"))
    ok, summary = run_case("case-14-default-mode", p, "ZERO_WITHIN_BAND")
    print("  default metric=%s mode=%s" % (summary.get("metric"), summary.get("mode")))
    results.append(ok and summary.get("metric") == "modHookMs" and summary.get("mode") == "phase-arms-v2")

    total = len(results)
    passed = sum(1 for r in results if r)
    print("PHASE-ARMS-V2-SELFTEST %s cases=%d passed=%d" % ("PASS" if passed == total else "FAIL", total, passed))
    return 0 if passed == total else 1


if __name__ == "__main__":
    sys.exit(main())
