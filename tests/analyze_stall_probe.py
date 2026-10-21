#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#266 task-55 stall probe analyzer (report-only; never decides product PASS/FAIL).

Input: run directory containing per-role dirs with stall-probe.csv (+ stall-probe-run.json).
Pairs host (role A) and client (role B) rows by projectile id and reports episodes where the
client's position stays within MaxClientDriftPx while the host displacement reaches
MinHostDisplacementPx over a window of at least WindowSeconds.

Windows beyond a role file's coverage (stall-probe-run.json capReason/coverageSeconds or the
CSV first/last second) are reported as UNCOVERED, never as stall/no-stall.
"""
import argparse
import csv
import json
import math
import os
import shutil
import sys
import tempfile
from array import array
from bisect import bisect_left
from datetime import datetime

COLUMNS = [
    "role", "seconds", "frame", "gameSeconds", "timeScale", "loading", "id", "owner", "kind", "sourceMillis",
    "x", "y", "vx", "vy", "enabled", "rendererCount", "posSource",
    "inHost", "inRemote", "inPending", "inPrepared", "preparedHidden",
]


def _float(text, default=0.0):
    try:
        return float(text)
    except (TypeError, ValueError):
        return default


def _int(text, default=-1):
    try:
        return int(text)
    except (TypeError, ValueError):
        return default


class Series(object):
    __slots__ = ("t", "x", "y", "pos", "en", "rc", "ih", "ir", "ip", "ipp", "ph", "load", "ts", "sm")

    def __init__(self):
        self.t = array("d")
        self.x = array("d")
        self.y = array("d")
        self.pos = array("b")
        self.en = array("b")
        self.rc = array("i")
        self.ih = array("b")
        self.ir = array("b")
        self.ip = array("b")
        self.ipp = array("b")
        self.ph = array("b")
        self.load = array("b")
        self.ts = array("d")
        self.sm = array("q")

    def add(self, row, index):
        self.t.append(_float(row[index["seconds"]]))
        self.x.append(_float(row[index["x"]]))
        self.y.append(_float(row[index["y"]]))
        self.pos.append(_int(row[index["posSource"]], 1))
        self.en.append(_int(row[index["enabled"]], -1))
        self.rc.append(_int(row[index["rendererCount"]], -1))
        self.ih.append(_int(row[index["inHost"]], 0))
        self.ir.append(_int(row[index["inRemote"]], 0))
        self.ip.append(_int(row[index["inPrepared"]], 0))
        self.ipp.append(_int(row[index["inPending"]], 0))
        self.ph.append(_int(row[index["preparedHidden"]], -1))
        self.load.append(_int(row[index["loading"]], 0))
        self.ts.append(_float(row[index["timeScale"]], 1.0))
        self.sm.append(_int(row[index["sourceMillis"]], 0))


def read_csv(path):
    """Return (role, {id: Series}, meta). Rows with loading==1 or timeScale==0 are skipped."""
    series = {}
    role = None
    rows = 0
    skipped = 0
    with open(path, "r", encoding="utf-8", newline="") as handle:
        reader = csv.reader(handle)
        try:
            header = next(reader)
        except StopIteration:
            return None, series, {"rows": 0, "skipped": 0}
        index = {name: pos for pos, name in enumerate(header)}
        for row in reader:
            if not row:
                continue
            if role is None:
                role = row[index["role"]]
            if _int(row[index["loading"]], 0) == 1 or _float(row[index["timeScale"]], 1.0) == 0.0:
                skipped += 1
                continue
            ident = _int(row[index["id"]], -1)
            if ident < 0:
                skipped += 1
                continue
            item = series.get(ident)
            if item is None:
                item = Series()
                series[ident] = item
            item.add(row, index)
            rows += 1
    return role, series, {"rows": rows, "skipped": skipped}


def read_run_json(csv_path):
    meta_path = os.path.join(os.path.dirname(csv_path), "stall-probe-run.json")
    if not os.path.exists(meta_path):
        return {}
    try:
        with open(meta_path, "r", encoding="utf-8") as handle:
            return json.load(handle)
    except (ValueError, OSError):
        return {}


def discover_segments(run_dir):
    segments = []
    for root, dirs, files in os.walk(run_dir):
        dirs[:] = [name for name in dirs if name not in ("inputs", "save", "BepInEx", "save-inputs")]
        if "stall-probe.csv" in files:
            path = os.path.join(root, "stall-probe.csv")
            role, series, meta = read_csv(path)
            if role is None or not series:
                continue
            meta.update(read_run_json(path))
            meta["dir"] = os.path.relpath(os.path.dirname(path), run_dir)
            meta["role"] = role
            meta["path"] = path
            meta["series"] = series
            first = min(item.t[0] for item in series.values() if len(item.t))
            last = max(item.t[-1] for item in series.values() if len(item.t))
            meta["first"] = first
            meta["last"] = last
            declared = _float(str(meta.get("coverageSeconds", "0")), 0.0)
            meta["coverage"] = declared if declared > 0 else (last - first)
            segments.append(meta)
    segments.sort(key=lambda item: (item["role"], item["first"]))
    return segments


def _interp(host, seconds):
    times = host.t
    if not times:
        return None
    if seconds <= times[0]:
        return (host.x[0], host.y[0])
    if seconds >= times[-1]:
        return (host.x[-1], host.y[-1])
    pos = bisect_left(times, seconds)
    t0, t1 = times[pos - 1], times[pos]
    if t1 <= t0:
        return (host.x[pos], host.y[pos])
    ratio = (seconds - t0) / (t1 - t0)
    return (host.x[pos - 1] + (host.x[pos] - host.x[pos - 1]) * ratio,
            host.y[pos - 1] + (host.y[pos] - host.y[pos - 1]) * ratio)


def _max_pair_distance(series, start, end):
    best = 0.0
    for i in range(start, end + 1):
        for j in range(i + 1, end + 1):
            dx = series.x[i] - series.x[j]
            dy = series.y[i] - series.y[j]
            dist = math.hypot(dx, dy)
            if dist > best:
                best = dist
    return best


def analyze_pair(ident, host, client, window, min_samples, max_drift, min_host_disp, render_gate):
    """Return (episodes, uncovered_windows) for one paired id within one role segment pair."""
    episodes = []
    uncovered = 0
    n = len(client.t)
    i = 0
    current = None

    def close_current():
        if current is None:
            return
        kind = "C1" if (current["native"] and current["enabled"]) else ("C2" if current["hidden"] else "C3")
        episodes.append({
            "id": int(ident), "start": current["start"], "end": current["end"],
            "duration": current["end"] - current["start"], "kind": kind,
            "clientDrift": current["drift"], "hostDisplacement": current["disp"],
            "samples": current["samples"], "clientSourceMillisDistinct": len(current["sms"]),
        })

    while i < n:
        j = i
        while j + 1 < n and client.t[j + 1] - client.t[i] < window:
            j += 1
        if j - i + 1 < min_samples:
            i += 1
            continue
        t0, t1 = client.t[i], client.t[j]
        host0 = _interp(host, t0)
        host1 = _interp(host, t1)
        if host0 is None or host1 is None:
            i += 1
            continue
        drift = _max_pair_distance(client, i, j)
        host_disp = math.hypot(host1[0] - host0[0], host1[1] - host0[1])
        if drift < max_drift and host_disp >= min_host_disp:
            native = False
            enabled = False
            hidden = False
            for k in range(i, j + 1):
                if client.pos[k] == 0:
                    native = True
                    if client.en[k] == 1 and (not render_gate or client.rc[k] > 0):
                        enabled = True
                if client.ip[k] == 1 or client.ipp[k] == 1:
                    hidden = True
            sms = set(client.sm[k] for k in range(i, j + 1))
            if current is None:
                current = {"start": t0, "end": t1, "drift": drift, "disp": host_disp,
                           "samples": j - i + 1, "native": native, "enabled": enabled, "hidden": hidden,
                           "sms": set(sms)}
            else:
                current["end"] = t1
                current["drift"] = max(current["drift"], drift)
                current["disp"] = max(current["disp"], host_disp)
                current["samples"] += j - i + 1
                current["native"] = current["native"] or native
                current["enabled"] = current["enabled"] or enabled
                current["hidden"] = current["hidden"] or hidden
                current["sms"].update(sms)
            i = j
        else:
            close_current()
            current = None
            i += 1
    close_current()
    return episodes, uncovered


def pair_and_analyze(segments, window, min_samples, max_drift, min_host_disp):
    hosts = [item for item in segments if item["role"] == "A"]
    clients = [item for item in segments if item["role"] == "B"]
    all_episodes = []
    uncovered = 0
    pairs = 0
    render_gate = any(item.get("renderGate", 0) == 1 for item in clients)
    for host in hosts:
        for client in clients:
            overlap_start = max(host["first"], client["first"])
            overlap_end = min(host["last"], client["last"])
            if overlap_end - overlap_start < max(window, 0.6):
                continue
            pairs += 1
            for ident, cseries in client["series"].items():
                hseries = host["series"].get(ident)
                if hseries is None or len(hseries.t) < 2 or len(cseries.t) < 2:
                    continue
                if cseries.t[-1] < overlap_start or cseries.t[0] > overlap_end:
                    continue
                if cseries.t[-1] < overlap_end - window:
                    uncovered += 1
                found, unc = analyze_pair(ident, hseries, cseries, window, min_samples, max_drift, min_host_disp, render_gate)
                uncovered += unc
                for episode in found:
                    episode["hostDir"] = host["dir"]
                    episode["clientDir"] = client["dir"]
                    episode["clientCoverage"] = client["coverage"]
                    all_episodes.append(episode)
    return all_episodes, uncovered, pairs


def summarize(segments, episodes, uncovered, pairs, args):
    counts = {"C1": 0, "C2": 0, "C3": 0}
    for episode in episodes:
        counts[episode["kind"]] += 1
    episodes.sort(key=lambda item: item["duration"], reverse=True)
    report = {
        "generatedAt": datetime.utcnow().strftime("%Y-%m-%dT%H:%M:%SZ"),
        "windowSeconds": args.window,
        "minSamples": args.min_samples,
        "maxClientDriftPx": args.max_client_drift_px,
        "minHostDisplacementPx": args.min_host_displacement_px,
        "segments": [
            {key: item[key] for key in ("role", "dir", "rows", "skipped", "first", "last", "coverage", "capReason", "stride", "renderGate", "csvBytes") if key in item}
            for item in segments
        ],
        "pairs": pairs,
        "episodeCount": len(episodes),
        "counts": counts,
        "uncoveredIdPairs": uncovered,
        "episodes": episodes[:200],
    }
    return report


def run_analysis(run_dir, args, quiet=False):
    segments = discover_segments(run_dir)
    if not segments:
        raise SystemExit("STALL-PROBE no stall-probe.csv under " + run_dir)
    episodes, uncovered, pairs = pair_and_analyze(
        segments, args.window, args.min_samples, args.max_client_drift_px, args.min_host_displacement_px)
    report = summarize(segments, episodes, uncovered, pairs, args)
    out_path = os.path.join(run_dir, "stall-probe-report.json")
    with open(out_path, "w", encoding="utf-8") as handle:
        json.dump(report, handle, ensure_ascii=False, indent=1)
    if not quiet:
        coverage = ", ".join("%s:%s" % (item["dir"], round(item["coverage"], 2)) for item in segments)
        print("STALL-PROBE report files=%d pairs=%d episodes=%d c1=%d c2=%d c3=%d uncoveredIdPairs=%d coverage=[%s] out=%s"
              % (len(segments), pairs, report["episodeCount"], report["counts"]["C1"],
                 report["counts"]["C2"], report["counts"]["C3"], uncovered, coverage, out_path))
    return report


def _write_synthetic(directory, role, rows):
    os.makedirs(directory, exist_ok=True)
    path = os.path.join(directory, "stall-probe.csv")
    with open(path, "w", encoding="utf-8", newline="") as handle:
        writer = csv.writer(handle)
        writer.writerow(COLUMNS)
        for row in rows:
            writer.writerow(row)
    meta = {"role": role, "rows": len(rows), "coverageSeconds": 0, "capReason": "test", "stride": 1, "renderGate": 0}
    with open(os.path.join(directory, "stall-probe-run.json"), "w", encoding="utf-8") as handle:
        json.dump(meta, handle)
    return path


def self_test():
    def row(role, seconds, ident, x, y, pos, en, rc, ih, ir, ipp, ip, ph):
        return [role, "%.3f" % seconds, int(seconds * 60), "%.3f" % seconds, "1.000", 0, ident,
                1, 3, int(seconds * 1000), "%.3f" % x, "%.3f" % y, "0.000", "0.000", en, rc, pos, ih, ir, ipp, ip, ph]

    root = tempfile.mkdtemp(prefix="etgm-stall-selftest-")
    try:
        # case 1: host moving, client frozen in native enabled row -> C1 (1 episode)
        host = [row("A", i / 60.0, 7, i * 100.0, 0, 0, -1, -1, 1, 0, 0, 0, -1) for i in range(60)]
        client = [row("B", i / 60.0, 7, 10.0, 0, 0, 1, -1, 0, 1, 0, 0, 0) for i in range(60)]
        _write_synthetic(os.path.join(root, "run1", "A"), "A", host)
        _write_synthetic(os.path.join(root, "run1", "B"), "B", client)
        args = argparse.Namespace(window=0.5, min_samples=5, max_client_drift_px=1.0,
                                  min_host_displacement_px=3.0, quiet=True)
        report = run_analysis(os.path.join(root, "run1"), args, quiet=True)
        assert report["episodeCount"] >= 1, report
        assert report["counts"]["C1"] >= 1, report

        # case 2: host frozen, client frozen -> no episode
        host2 = [row("A", i / 60.0, 8, 0.0, 0, 0, -1, -1, 1, 0, 0, 0, -1) for i in range(60)]
        client2 = [row("B", i / 60.0, 8, 0.0, 0, 0, 1, -1, 0, 1, 0, 0, 0) for i in range(60)]
        _write_synthetic(os.path.join(root, "run2", "A"), "A", host2)
        _write_synthetic(os.path.join(root, "run2", "B"), "B", client2)
        report2 = run_analysis(os.path.join(root, "run2"), args, quiet=True)
        assert report2["episodeCount"] == 0, report2

        # case 3: client state-only and pending while host moves -> C2
        client3 = [row("B", i / 60.0, 9, 5.0, 0, 1, -1, -1, 0, 0, 1, 0, 0) for i in range(60)]
        host3 = [row("A", i / 60.0, 9, i * 100.0, 0, 0, -1, -1, 1, 0, 0, 0, -1) for i in range(60)]
        _write_synthetic(os.path.join(root, "run3", "A"), "A", host3)
        _write_synthetic(os.path.join(root, "run3", "B"), "B", client3)
        report3 = run_analysis(os.path.join(root, "run3"), args, quiet=True)
        assert report3["counts"]["C2"] >= 1, report3
        print("STALL-PROBE-SELFTEST PASS case1=%d case2=%d case3_c2=%d"
              % (report["episodeCount"], report2["episodeCount"], report3["counts"]["C2"]))
        return 0
    except AssertionError as error:
        print("STALL-PROBE-SELFTEST FAIL " + str(error))
        return 1
    finally:
        shutil.rmtree(root, ignore_errors=True)


def main(argv):
    parser = argparse.ArgumentParser(description="Analyze #266 task-55 stall-probe CSVs (report only).")
    parser.add_argument("--run", help="native run directory containing per-role stall-probe.csv")
    parser.add_argument("--window", type=float, default=0.5)
    parser.add_argument("--min-samples", type=int, default=5)
    parser.add_argument("--max-client-drift-px", type=float, default=1.0)
    parser.add_argument("--min-host-displacement-px", type=float, default=3.0)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.run:
        parser.error("--run is required unless --self-test")
    run_analysis(os.path.abspath(args.run), args)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
