#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#279 PREREG v6 unified-metric adjudicator (report-only).

判据唯一来源：build/lane-279b-a1/minilead/PREREG-279B-A1-V6.md（FROZEN 5b4e3dfc…）。
全部定义在 probe interval 空间：interval f = client B stall-probe 相邻行 gameSeconds 差 dg[f]；
step[row r] 的因果 dt = dg[r-1]；movement row = interval + 1；frame table(frameMs) 仅诊断/交叉检查。

Exit: 0 report written, 1 self-test failure, 2 input unusable.
Never claims a product PASS; native judgement is the PREREG run itself.
"""
import argparse
import csv
import json
import math
import os
import statistics
import subprocess
import sys
import tempfile

PREREG_SHA = "5b4e3dfc7cb504a0d19e5f5c23ae0a3d125ccaf5a8753fc38acf00c40aebd047"
NORMAL_LO = 0.003
NORMAL_HI = 0.031
GRAY_HI = 0.041
PREV_HI = 0.039
JUDGE_SPAN = 90
RING_SAMPLES = 12
RING_WARMUP_MIN = 4
CROSS_WINDOW_GAP = RING_SAMPLES + JUDGE_SPAN - 1
EXPECTED_STATUS = "NATIVE_OBSERVED_REVIEW_REQUIRED"


def die(msg):
    print("ANALYZE_279_INVALID: " + str(msg))
    sys.exit(2)


def find_dir(root, sub):
    root = os.path.abspath(root)
    cands = [os.path.join(root, sub), root, os.path.join(root, "native", sub), os.path.join(root, "native")]
    for cand in cands:
        if os.path.isfile(os.path.join(cand, "stall-probe.csv")):
            return cand
    return None


def find_up(start, name, limit=4):
    cur = os.path.abspath(start)
    for _ in range(limit + 1):
        path = os.path.join(cur, name)
        if os.path.isfile(path):
            return path
        parent = os.path.dirname(cur)
        if parent == cur:
            break
        cur = parent
    return None


def read_probe(path):
    rows = []
    with open(path, newline="", encoding="utf-8-sig") as fh:
        for row in csv.DictReader(fh):
            if row.get("inRemote") != "1":
                continue
            try:
                rows.append(dict(id=int(row["id"]), frame=int(row["frame"]), g=float(row["gameSeconds"]),
                                 x=float(row["x"]), y=float(row["y"]),
                                 vx=float(row.get("vx") or 0.0), vy=float(row.get("vy") or 0.0)))
            except (KeyError, ValueError):
                continue
    return rows


def read_frames(path):
    out = {}
    if not path or not os.path.isfile(path):
        return out
    with open(path, newline="", encoding="utf-8-sig") as fh:
        for row in csv.DictReader(fh, delimiter="\t"):
            try:
                out[int(row["frame"])] = float(row["frameMs"])
            except (KeyError, ValueError):
                continue
    return out


def read_case_ids(path):
    ids = set()
    if not path or not os.path.isfile(path):
        return ids
    with open(path, newline="", encoding="utf-8-sig") as fh:
        for row in csv.DictReader(fh, delimiter="\t"):
            try:
                ids.add(int(row["id"]))
            except (KeyError, ValueError):
                continue
    return ids


def build(rows):
    fg = {}
    for row in rows:
        fg.setdefault(row["frame"], row["g"])
    frames = sorted(fg)
    dg = {}
    for a, b in zip(frames, frames[1:]):
        if b == a + 1:
            dg[b] = fg[b] - fg[a]
    by_id = {}
    for row in rows:
        by_id.setdefault(row["id"], []).append(row)
    seq = {}
    for ident, series in by_id.items():
        series.sort(key=lambda item: item["frame"])
        pos = dict((item["frame"], (item["x"], item["y"])) for item in series)
        step, sdir, vprev = {}, {}, {}
        for a, b in zip(series, series[1:]):
            if b["frame"] != a["frame"] + 1:
                continue
            dx = b["x"] - a["x"]
            dy = b["y"] - a["y"]
            step[b["frame"]] = math.hypot(dx, dy)
            sdir[b["frame"]] = (dx, dy)
            vprev[b["frame"]] = (a["vx"], a["vy"])
        seq[ident] = dict(pos=pos, step=step, dir=sdir, vprev=vprev,
                          frames=[item["frame"] for item in series])
    return fg, frames, dg, seq


def in_band(value):
    return value is not None and NORMAL_LO <= value <= NORMAL_HI


def longs_of(dg):
    """L intervals: dg[f] > 0.041 and dg[f-1] <= 0.039 (PREREG v6 2.1).

    previous None(probe 断帧) => UNCOVERED(probe-gap), 不判；
    previous > 0.041 => 非边缘连续长帧(frame-rate-step)，产品在该帧按 lastDt 清 split 交 legacy；
    previous in (0.039, 0.041] => UNCOVERED(boundary-trigger)（与产品 0.04 触发边界不可分）。
    """
    longs, boundary, skipped = [], [], []
    for f in sorted(dg):
        current = dg[f]
        previous = dg.get(f - 1)
        if current > GRAY_HI:
            if previous is None:
                skipped.append(dict(f=f, dg=round(current, 6), dgPrev=None,
                                    reason="UNCOVERED(probe-gap): previous interval missing, L not judged"))
            elif previous <= PREV_HI:
                longs.append(f)
            elif previous <= GRAY_HI:
                skipped.append(dict(f=f, dg=round(current, 6), dgPrev=round(previous, 6),
                                    reason="UNCOVERED(boundary-trigger)"))
            else:
                skipped.append(dict(f=f, dg=round(current, 6), dgPrev=round(previous, 6),
                                    reason="frame-rate-step: previous interval also long, product hands to legacy"))
        if previous is not None and 0.040 < current <= GRAY_HI and previous <= PREV_HI:
            boundary.append(dict(f=f, dg=round(current, 6),
                                 reason="UNCOVERED(boundary-trigger): product would trigger (>0.04), metric band skips"))
    return longs, boundary, skipped


def judge_rows_of(f, dg, frames):
    """判据行：f+1 必判（若该行缺失记 UNCOVERED(row-missing)）；f+2 仅当 dg[f+1] <= 0.039。"""
    rows = []
    uncovered = []
    if (f + 1) in frames:
        rows.append(f + 1)
    else:
        uncovered.append(dict(f=f, reason="UNCOVERED(row-missing): f+1 row absent"))
    nxt = dg.get(f + 1)
    if nxt is None:
        uncovered.append(dict(f=f, reason="UNCOVERED(probe-gap-f2)"))
    elif nxt <= PREV_HI:
        if (f + 2) in frames:
            rows.append(f + 2)
        else:
            uncovered.append(dict(f=f, reason="UNCOVERED(row-missing): f+2 row absent"))
    elif nxt <= GRAY_HI:
        uncovered.append(dict(f=f, reason="UNCOVERED(boundary-f2)", dgNext=round(nxt, 6)))
    else:
        uncovered.append(dict(f=f, reason="UNCOVERED(frame-rate-step)", dgNext=round(nxt, 6)))
    return rows, uncovered


def n_peak_of(seq_i, dg, win):
    values = [step for row, step in seq_i["step"].items()
              if row not in win and in_band(dg.get(row - 1))]
    return max(values) if values else None


def window_of(longs):
    win = set()
    for f in longs:
        win.update(range(f + 1, f + 1 + JUDGE_SPAN))
    return win


def pctl(values, frac):
    if not values:
        return None
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(frac * (len(ordered) - 1)))]


def cos_of(direction, velocity):
    import math as _m
    norm = _m.hypot(velocity[0], velocity[1])
    dist = _m.hypot(direction[0], direction[1])
    if norm <= 1e-9 or dist <= 1e-9:
        return None
    return (direction[0] * velocity[0] + direction[1] * velocity[1]) / (norm * dist)


def evaluate(raw_root, baseline_root=None, burst_analyzer=None, burst_out=None):
    client = find_dir(raw_root, "B")
    if client is None:
        die("no stall-probe.csv under raw root")
    rows = read_probe(os.path.join(client, "stall-probe.csv"))
    if not rows:
        die("no inRemote=1 rows")
    fms = read_frames(os.path.join(client, "projectile-case-frames.tsv"))
    case_ids = read_case_ids(os.path.join(client, "projectile-case-events.tsv"))
    fg, frames, dg, seq = build(rows)
    longs, boundary, long_skipped = longs_of(dg)
    win = window_of(longs)
    out = dict(schema="etg-279-split-v6/1", kind="native-readout-v6", prereg_sha256=PREREG_SHA,
               model=dict(budget="max(1.45*N_med,1.05*N_max,0.02)", K=1.45, peakFactor=1.05,
                          sampling="0.004<=dt<=0.030", trigger="dt>0.04 && lastDt<=0.04"),
               inputs=dict(raw_root=os.path.abspath(raw_root), client=client,
                           caseEvents=len(case_ids), intervals=len(dg)),
               intervals=dict(first=frames[0] if frames else None, last=frames[-1] if frames else None),
               long_frames=[], P1={}, P2a={}, P2b={}, P3={}, P4={}, P5={},
               gray_zone=[], boundary_candidates=boundary + long_skipped, uncovered_f2=[],
               diagnostics={}, UNCOVERED=[], FAIL=[], VALID=False, PASS=False)
    if not longs:
        out["UNCOVERED"].append("UNCOVERED(no-long-frame)")
        out["FAIL"] = []
    judged = []
    for f in longs:
        judge_rows, unc = judge_rows_of(f, dg, frames)
        out["uncovered_f2"].extend(unc)
        out["long_frames"].append(dict(f=f, dg=round(dg[f], 6),
                                      dgPrev=round(dg[f - 1], 6) if (f - 1) in dg else None,
                                      frameMs=fms.get(f), judgeRows=judge_rows,
                                      window=[f + 1, f + JUDGE_SPAN]))
    # 可判 L：>=10 个 case id 在 f+1 有 step 且 N_peak 存在
    for entry in out["long_frames"]:
        f = entry["f"]
        ids = []
        for ident in sorted(seq):
            if case_ids and ident not in case_ids:
                continue
            if (f + 1) not in seq[ident]["step"]:
                continue
            if n_peak_of(seq[ident], dg, win) is None:
                continue
            ids.append(ident)
        entry["idcount"] = len(ids)
        if len(ids) < 10:
            out["UNCOVERED"].append("UNCOVERED(L-idcount):f=%d:ids=%d" % (f, len(ids)))
            continue
        judged.append(dict(f=f, rows=entry["judgeRows"], ids=ids))
    # ring 预热 / 窗口重叠 诊断
    for item in judged:
        f = item["f"]
        warm = []
        for ident in item["ids"]:
            normal_rows = [row for row in seq[ident]["step"]
                           if row <= f and in_band(dg.get(row - 1))]
            if len(normal_rows) < RING_WARMUP_MIN:
                warm.append(ident)
        if warm:
            item["ringWarmup"] = warm
            out["UNCOVERED"].append("UNCOVERED(ring-warmup):f=%d:ids=%d" % (f, len(warm)))
    crossing = []
    for a, b in zip(judged, judged[1:]):
        if b["f"] - a["f"] <= CROSS_WINDOW_GAP:
            crossing.append((a["f"], b["f"]))
            b["ringCrossWindow"] = a["f"]
            out["UNCOVERED"].append("UNCOVERED(ring-cross-window):f=%d:prev=%d" % (b["f"], a["f"]))
    out["diagnostics"]["ring_cross_window"] = crossing
    # N_peak / gate
    peaks = {}
    for ident in sorted(seq):
        if case_ids and ident not in case_ids:
            continue
        peaks[ident] = n_peak_of(seq[ident], dg, win)
        if peaks[ident] is None:
            out["UNCOVERED"].append("UNCOVERED(insufficient-normal-id):id=%d" % ident)
    judged_rows = sorted({row for item in judged for row in item["rows"]})
    # P1
    violations = []
    p1_rows = {}
    for item in judged:
        if item.get("ringCrossWindow") is not None:
            continue
        f = item["f"]
        for row in item["rows"]:
            vals = []
            for ident in item["ids"]:
                if item.get("ringWarmup") and ident in item["ringWarmup"]:
                    continue
                if row not in seq[ident]["step"]:
                    continue
                step = seq[ident]["step"][row]
                gate = max(1.5 * peaks[ident], 0.0201)
                vel = seq[ident]["vprev"].get(row, (0.0, 0.0))
                speed = math.hypot(vel[0], vel[1])
                vals.append(dict(id=ident, step=step, gate=gate, v=speed))
                if step > gate:
                    violations.append(dict(L=f, frame=row, id=ident, step=round(step, 6),
                                           gate=round(gate, 6), v=round(speed, 4)))
            key = "L%d/f%d" % (f, row)
            p1_rows[key] = dict(n=len(vals),
                                step_p50=statistics.median([v["step"] for v in vals]) if vals else None,
                                step_p95=pctl([v["step"] for v in vals], 0.95),
                                step_max=max([v["step"] for v in vals], default=None),
                                max_over_v=max((v["step"] / v["v"] for v in vals if v["v"] > 0), default=None))
    out["P1"] = dict(threshold="max(1.5*N_peak,0.0201)", judged_L=[item["f"] for item in judged],
                     judged_rows=judged_rows, violations=len(violations), detail=violations, rows=p1_rows)
    out["P1"]["pass_"] = len(violations) == 0
    # P2b (gating B version + strict A diagnostic)
    p2b = []
    strict = []
    for item in judged:
        if item.get("ringCrossWindow") is not None:
            continue
        for row in item["rows"]:
            for ident in item["ids"]:
                if item.get("ringWarmup") and ident in item["ringWarmup"]:
                    continue
                if row not in seq[ident]["step"]:
                    continue
                step = seq[ident]["step"][row]
                gate = max(2.0 * peaks[ident], 0.0201)
                if step > gate:
                    p2b.append(dict(L=item["f"], frame=row, id=ident, step=round(step, 6),
                                    gate=round(gate, 6), N_peak=round(peaks[ident], 6)))
                if step > 2.0 * peaks[ident]:
                    strict.append(dict(L=item["f"], frame=row, id=ident, step=round(step, 6)))
    out["P2b"] = dict(threshold="max(2*N_peak,0.0201)", violations=len(p2b), detail=p2b,
                      strictA_threshold="2*N_peak", strictA_count=len(strict), strictA_detail=strict)
    out["P2b"]["pass_"] = len(p2b) == 0
    # P2a via existing burst analyzer
    p2a = dict(status="UNCOVERED(no-g2b)", hit_frames=[], hit_ids=0, all_burst_frames=[],
               all_burst_ids=0, verdict=None, rc=None, pass_=True)
    if burst_analyzer and judged_rows:
        run_dir = os.path.dirname(client) if os.path.basename(client) == "B" else client
        if burst_out is None:
            burst_out = os.path.join(tempfile.mkdtemp(prefix="etg-279-burst-"), "burst-g2b.json")
        proc = subprocess.run([sys.executable, "-X", "utf8", "-B", burst_analyzer,
                               "--run", run_dir, "--out", burst_out],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        report = None
        if os.path.isfile(burst_out):
            with open(burst_out, encoding="utf-8") as fh:
                report = json.load(fh)
        groups = (report or {}).get("bursts") or []
        row_set = set(judged_rows)
        hit = [g for g in groups if g.get("frame") in row_set]
        if report is None or not groups:
            status = "UNCOVERED(no-g2b)"
        else:
            status = "PASS" if sum(int(g.get("ids", 0)) for g in hit) == 0 else "FAIL"
        p2a = dict(status=status,
                   hit_frames=[g.get("frame") for g in hit],
                   hit_ids=sum(int(g.get("ids", 0)) for g in hit),
                   all_burst_frames=[g.get("frame") for g in groups],
                   all_burst_ids=sum(int(g.get("ids", 0)) for g in groups),
                   verdict=(report or {}).get("verdict"), rc=proc.returncode)
        p2a["pass_"] = p2a["hit_ids"] == 0
    out["P2a"] = p2a
    # P3
    nan_count = sum(1 for row in rows
                    for value in (row["x"], row["y"], row["vx"], row["vy"], row["g"])
                    if not math.isfinite(value))
    pairs = []
    for item in judged:
        if item.get("ringCrossWindow") is not None:
            continue
        lo, hi = item["f"] + 1, item["f"] + JUDGE_SPAN
        for ident in item["ids"]:
            for row, step in seq[ident]["step"].items():
                if not lo <= row <= hi or step <= 0:
                    continue
                cos = cos_of(seq[ident]["dir"][row], seq[ident]["vprev"].get(row, (0.0, 0.0)))
                if cos is not None:
                    pairs.append((step, cos))
    pairs.sort(key=lambda pair: pair[0], reverse=True)
    top = [cos for _, cos in pairs[:10]]
    trace_path = find_up(client, "hybrid-source-clock-status.json") or find_up(raw_root, "hybrid-source-clock-status.json")
    out["P3"] = dict(nan=nan_count, top10_cos_median=statistics.median(top) if top else None,
                     cos_n=len(top), trace="present" if trace_path else "absent",
                     tracePath=trace_path)
    out["P3"]["pass_"] = nan_count == 0 and out["P3"]["top10_cos_median"] is not None and \
        out["P3"]["top10_cos_median"] >= 0.95 and trace_path is not None
    # P4
    p4_windows = []
    p4_violations = []
    for item in judged:
        if item.get("ringCrossWindow") is not None:
            continue
        f = item["f"]
        ratios, counts = [], 0
        for ident in item["ids"]:
            if item.get("ringWarmup") and ident in item["ringWarmup"]:
                continue
            steps, denom = [], 0.0
            for row in range(f + 1, f + 1 + JUDGE_SPAN):
                dt = dg.get(row - 1)
                if dt is None or row not in seq[ident]["step"]:
                    continue
                steps.append(seq[ident]["step"][row])
                vel = seq[ident]["vprev"].get(row, (0.0, 0.0))
                denom += math.hypot(vel[0], vel[1]) * dt
            if len(steps) >= 89 and denom > 0:
                ratio = sum(steps) / denom
                ratios.append(ratio)
                counts += 1
        entry = dict(L=f, ids=counts, ratio_p50=statistics.median(ratios) if ratios else None,
                     ratio_min=min(ratios) if ratios else None,
                     ratio_max=max(ratios) if ratios else None)
        if counts < 10:
            entry["status"] = "UNCOVERED(P4-idcount)"
            out["UNCOVERED"].append("UNCOVERED(P4-idcount):f=%d:ids=%d" % (f, counts))
        else:
            bad = [r for r in ratios if abs(r - 1.0) > 0.05]
            entry["status"] = "FAIL" if bad else "PASS"
            for ratio in bad:
                p4_violations.append(dict(L=f, ratio=round(ratio, 6)))
        p4_windows.append(entry)
    out["P4"] = dict(definition="ratio=sum(step)/sum(|v|*dg); 0.95<=ratio<=1.05",
                     windows=p4_windows, violations=p4_violations,
                     pass_=not p4_violations,
                     note="P4 不具旧缺陷判别力（旧行为 r2 L2525 ratio=0.99811 也过 5%），仅同 run 守恒卫生检查")
    # P5 diagnostics
    cand_steps, cand_speed, cand_dg = [], [], []
    for ident in sorted(seq):
        if case_ids and ident not in case_ids:
            continue
        for row, step in seq[ident]["step"].items():
            dt = dg.get(row - 1)
            if row in win or not in_band(dt):
                continue
            cand_steps.append(step)
            if dt and dt > 0:
                cand_speed.append(step / dt)
                cand_dg.append(dt)
    out["P5"] = dict(status="UNCOVERED(diagnostic)",
                     raw=dict(n=len(cand_steps), p50=statistics.median(cand_steps) if cand_steps else None,
                              p95=pctl(cand_steps, 0.95)),
                     speed=dict(n=len(cand_speed), p50=statistics.median(cand_speed) if cand_speed else None,
                                p95=pctl(cand_speed, 0.95)),
                     normalDgP50=statistics.median(cand_dg) if cand_dg else None)
    if baseline_root:
        bclient = find_dir(baseline_root, "B")
        if bclient:
            brows = read_probe(os.path.join(bclient, "stall-probe.csv"))
            bfms = read_frames(os.path.join(bclient, "projectile-case-frames.tsv"))
            bfg, bframes, bdg, bseq = build(brows)
            blongs, _, _ = longs_of(bdg)
            bwin = window_of(blongs)
            bsteps, bspeed = [], []
            for ident in sorted(bseq):
                for row, step in bseq[ident]["step"].items():
                    dt = bdg.get(row - 1)
                    if row in bwin or not in_band(dt):
                        continue
                    bsteps.append(step)
                    if dt and dt > 0:
                        bspeed.append(step / dt)
            base_p50 = statistics.median(bsteps) if bsteps else None
            if cand_steps and base_p50:
                out["P5"]["p50_delta_pct"] = round(abs(statistics.median(cand_steps) - base_p50) / base_p50 * 100.0, 3)
            out["P5"]["baseline"] = dict(n=len(bsteps), p50=base_p50, p95=pctl(bsteps, 0.95),
                                          speed_p50=statistics.median(bspeed) if bspeed else None,
                                          longFrames=blongs)
    # gray zone diagnostics
    for f in sorted(dg):
        current = dg[f]
        if not (NORMAL_HI < current <= GRAY_HI):
            continue
        movement = f + 1
        vals = []
        for ident in sorted(seq):
            if case_ids and ident not in case_ids:
                continue
            if movement in seq[ident]["step"]:
                vals.append(seq[ident]["step"][movement])
        out["gray_zone"].append(dict(f=f, dg=round(current, 6), movementRow=movement,
                                     n=len(vals), step_p50=statistics.median(vals) if vals else None,
                                     step_max=max(vals) if vals else None,
                                     step_over_dg=round(max(vals) / current, 4) if vals else None,
                                     judged=False))
    # frame table cross-check + BraveTime 0.1 clamp diagnostics
    frame_table_long = [f for f in fms if fms[f] > 40.0]
    clamp = [dict(f=f, dg=round(dg[f], 6), productDt=round(min(0.1, dg[f]), 6),
                  judgedAsL=f in longs) for f in sorted(dg) if dg[f] > 0.1]
    out["diagnostics"].update(dict(frameTableLong=frame_table_long,
                                   frameTableLongCount=len(frame_table_long),
                                   braveTimeClamp=clamp,
                                   W7_ring_debt="UNCOVERED(diagnostic): ring 样本为钳前距离，probe 仅见显示 step，"
                                                "离线不可直接观测比值；native readout 记工具边界"))
    # case result + VALID
    case_path = find_up(raw_root, "case-result.json") or find_up(client, "case-result.json")
    case = None
    if case_path:
        try:
            with open(case_path, encoding="utf-8-sig") as fh:
                case = json.load(fh)
        except Exception:
            case = None
    status = (case or {}).get("status")
    errors = (case or {}).get("errors")
    out["inputs"]["caseResult"] = case_path
    invalid = []
    if not judged:
        invalid.append("no-judged-L")
    if status != EXPECTED_STATUS:
        invalid.append("case-result-status")
    if errors:
        invalid.append("case-result-errors")
    if nan_count:
        invalid.append("nan")
    if not frame_table_long:
        invalid.append("frame-table-no-long")
    out["VALID"] = not invalid
    out["INVALID"] = invalid
    fails = []
    if out["VALID"]:
        if not out["P1"]["pass_"]:
            fails.append("P1")
        if not out["P2a"]["pass_"]:
            fails.append("P2a")
        if not out["P2b"]["pass_"]:
            fails.append("P2b")
        if not out["P3"]["pass_"]:
            fails.append("P3")
        if not out["P4"]["pass_"]:
            fails.append("P4")
    out["FAIL"] = fails
    out["PASS"] = bool(out["VALID"]) and not fails
    if not longs:
        out["verdict"] = "UNCOVERED(no-long-frame)"
    elif not out["VALID"]:
        out["verdict"] = "UNCOVERED(invalid)"
    elif out["PASS"]:
        out["verdict"] = "PASS"
    else:
        out["verdict"] = "FAIL"
    return out


def _write_csv(path, header, rows, delimiter=","):
    with open(path, "w", newline="", encoding="utf-8") as fh:
        writer = csv.writer(fh, delimiter=delimiter)
        writer.writerow(header)
        for row in rows:
            writer.writerow(row)


def synth(root, n_ids=12, n_frames=90, dts=None, long_frame_at=None, long_frame_ms=100.0,
          case_status=EXPECTED_STATUS, write_case_result=True):
    """Deterministic synthetic run: dts[k] = interval duration for interval frame 100+k-1.

    gameSeconds[frame_k] = 10 + sum(dts[:k]); movement row r step = speed*dg[r-1].
    """
    os.makedirs(os.path.join(root, "B"))
    speed = 1.4
    n_intervals = n_frames - 1
    if dts is None:
        dts = [1.0 / 60.0] * n_intervals
    assert len(dts) == n_intervals
    g = [10.0]
    x = [0.0]
    for k in range(1, n_frames):
        g.append(g[-1] + dts[k - 1])
        # PREREG v6：step[row r] 的因果 dt = dg[r-1]，movement row = interval+1。
        # dg[frame 100+k] = dts[k-1]；位移出现在下一行，故 x[k] = x[k-1] + speed*dts[k-2]（k>=2）。
        x.append(x[-1] + (speed * dts[k - 2] if k >= 2 else 0.0))
    probe = []
    for ident in range(1, n_ids + 1):
        for k in range(n_frames):
            probe.append(["B", 100 + k, "%.3f" % g[k], ident, "%.6f" % x[k], 0.0, speed, 0.0, 1])
    _write_csv(os.path.join(root, "B", "stall-probe.csv"),
               ["role", "frame", "gameSeconds", "id", "x", "y", "vx", "vy", "inRemote"], probe)
    frames = [[16.7, 100 + k] for k in range(n_frames)]
    if long_frame_at is not None:
        frames[long_frame_at][0] = long_frame_ms
    _write_csv(os.path.join(root, "B", "projectile-case-frames.tsv"), ["frameMs", "frame"],
               frames, delimiter="\t")
    _write_csv(os.path.join(root, "B", "projectile-case-events.tsv"), ["id", "stage"],
               [[ident, "snapshot_received"] for ident in range(1, n_ids + 1)], delimiter="\t")
    if write_case_result:
        with open(os.path.join(root, "case-result.json"), "w", encoding="utf-8") as fh:
            json.dump(dict(status=case_status, errors=[]), fh)


def self_test():
    ops = []
    tmp = tempfile.mkdtemp(prefix="etg-279-v6-selftest-")
    normal = 1.0 / 60.0
    try:
        # ① 旧行为红判力：一个 dg=0.1 长帧（movement row step=0.14）⇒ P1 violations>0
        d1 = os.path.join(tmp, "red")
        dts = [normal] * 89
        dts[29] = 0.1
        synth(d1, dts=dts, long_frame_at=30)
        r1 = evaluate(d1)
        ok1 = r1["VALID"] and any(item["f"] == 130 for item in r1["long_frames"]) and \
            r1["P1"]["violations"] > 0
        ops.append(("red-legacy-burst", ok1))
        # ② 灰区不判：唯一非常态 interval dg=0.032(灰区) ⇒ L 集空，P1 不判
        d2 = os.path.join(tmp, "gray")
        dts = [normal] * 89
        dts[29] = 0.032
        synth(d2, dts=dts)
        r2 = evaluate(d2)
        ok2 = (not r2["long_frames"]) and "UNCOVERED(no-long-frame)" in r2["UNCOVERED"] and \
            r2["verdict"] == "UNCOVERED(no-long-frame)"
        ops.append(("gray-not-long", ok2))
        # ③ wall/game 错位：frameMs 长但 dg 全常态 ⇒ 不按 frameMs 定 L
        d3 = os.path.join(tmp, "wall-only")
        synth(d3, dts=[normal] * 89, long_frame_at=30, long_frame_ms=45.0)
        r3 = evaluate(d3)
        ok3 = (not r3["long_frames"]) and r3["diagnostics"]["frameTableLongCount"] == 1 and \
            r3["verdict"] == "UNCOVERED(no-long-frame)"
        ops.append(("frameMs-not-L", ok3))
        # ④ 量化保护带：dg=0.0305 与 0.0035 都进 N_peak 采样带([0.003,0.031]) ⇒ 不记 insufficient-normal-id
        d4 = os.path.join(tmp, "quant")
        dts = [normal] * 89
        dts[10] = 0.0305
        dts[20] = 0.0035
        synth(d4, dts=dts)
        r4 = evaluate(d4)
        insuff = [u for u in r4["UNCOVERED"] if "insufficient-normal-id" in u]
        ok4 = (not r4["long_frames"]) and (not insuff) and r4["P5"]["normalDgP50"] is not None
        ops.append(("quantization-band", ok4))
    finally:
        import shutil
        shutil.rmtree(tmp, ignore_errors=True)
    ok = all(flag for _, flag in ops)
    for name, flag in ops:
        print("SELFTEST %-18s %s" % (name, "PASS" if flag else "FAIL"))
    print("SELFTEST " + ("PASS" if ok else "FAIL"))
    return 0 if ok else 1


def main(argv):
    ap = argparse.ArgumentParser(description="#279 v6 unified-metric report-only readout")
    for name in ("--raw-root", "--baseline-root", "--json-out", "--text-out", "--burst-analyzer", "--burst-out"):
        ap.add_argument(name)
    ap.add_argument("--self-test", action="store_true")
    args = ap.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.raw_root:
        die("--raw-root is required")
    default_burst = os.path.join(os.path.dirname(os.path.abspath(__file__)), "analyze_correction_burst.py")
    burst = args.burst_analyzer or (default_burst if os.path.isfile(default_burst) else None)
    try:
        result = evaluate(args.raw_root, args.baseline_root, burst, args.burst_out)
    except SystemExit:
        raise
    except Exception as exc:  # noqa: BLE001
        die("input unusable: %s" % exc)
    text = json.dumps(result, indent=1, sort_keys=True)
    print(text)
    for path in (args.json_out, args.text_out):
        if path:
            os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
            with open(path, "w", encoding="utf-8") as fh:
                fh.write(text + "\n")
    judged_l = result["P1"]["judged_L"]
    print("ADJ-279B verdict=%s valid=%s fails=%s judged_L=%s judgeRows=%s P1=%d P2b=%d P4=%d top10cos=%s" % (
        result["verdict"], result["VALID"], ",".join(result["FAIL"]) or "-", judged_l,
        result["P1"]["judged_rows"], result["P1"]["violations"], result["P2b"]["violations"],
        len(result["P4"]["violations"]), result["P3"]["top10_cos_median"]))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
