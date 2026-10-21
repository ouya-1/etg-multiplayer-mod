#!/usr/bin/env python3
"""Analyzer for the goop baseline cut ("X ms to snapshot") samples (issue #252 R3).

Reads a player log and reports the cut-time distribution by snapshot size.  The
acceptance target of the ticket is a >=7000-cell single goop snapshot; when no
sample in that bucket exists the result is SAMPLE_MISSING / UNCOVERED instead of
a pass (the largest observed runs so far are 3496/3481 cells).

Usage:
  python tests/analyze_goop_baseline_frames.py --player-log <player.log> [--json out.json]
  python tests/analyze_goop_baseline_frames.py --frame-times <frame-times.tsv>
  python tests/analyze_goop_baseline_frames.py --self-test

The log line is the product's existing open line, whose text must not change:
  Goop baseline 123 open for 2 peer(s): 3496 cells in 220 chunks, 3300 encoded
  bytes, aggregate=1A2B3C4D, 12.3ms to snapshot
"""

import argparse
import json
import math
import re
import sys

LINE = re.compile(
    r"Goop baseline ([0-9]+) open for ([0-9]+) peer\(s\): ([0-9]+) cells in ([0-9]+) chunks, "
    r"([0-9]+) encoded bytes, aggregate=([0-9A-Fa-f]+), ([0-9.]+)ms to snapshot")

# V1 install frames (R1 lines, unchanged text).  The summary line is emitted once per claim.
FRAMES = re.compile(
    r"Goop baseline ([0-9]+) install frames: n=([0-9]+) p50=([0-9.]+) p95=([0-9.]+) "
    r"p99=([0-9.]+) max=([0-9.]+) >5=([0-9]+) >8=([0-9]+) >16=([0-9]+) >50=([0-9]+) "
    r">100=([0-9]+) gcf=([0-9]+) overshoots=([0-9]+)")
SAMPLE = re.compile(
    r"Goop baseline ([0-9]+) install frame ([0-9]+):([0-9.]+)ms batches=([0-9]+) "
    r"cells=([0-9]+) extras=([0-9]+) gc=([0-9]+)")

BINS = (("zero", 0, 0), ("le1000", 1, 1000), ("le5000", 1001, 5000), ("gt5000", 5001, None))
TARGET_CELLS = 7000
SLOW_MS = 10.0


def percentile(sorted_values, q):
    """Nearest-rank percentile, matching the product's R1-fix logging convention."""
    if not sorted_values:
        return None
    index = int(math.ceil(q * len(sorted_values))) - 1
    return sorted_values[max(0, min(index, len(sorted_values) - 1))]


def parse_player_log(text):
    samples = []
    for line in text.splitlines():
        match = LINE.search(line)
        if not match:
            continue
        samples.append({
            "id": int(match.group(1)),
            "peers": int(match.group(2)),
            "cells": int(match.group(3)),
            "chunks": int(match.group(4)),
            "encoded_bytes": int(match.group(5)),
            "aggregate": match.group(6).upper(),
            "ms": float(match.group(7)),
        })
    return samples


def summarize(samples):
    times = sorted(sample["ms"] for sample in samples)
    sizes = [sample["cells"] for sample in samples]
    target = [sample for sample in samples if sample["cells"] >= TARGET_CELLS]
    summary = {
        "n": len(samples),
        "bins": {},
        "max_cells": max(sizes) if sizes else None,
        "min_cells": min(sizes) if sizes else None,
        "p99_ms": percentile(times, 0.99),
        "max_ms": times[-1] if times else None,
        "over_10ms": sum(1 for ms in times if ms > SLOW_MS),
        "target_samples": len(target),
        "target_p99_ms": percentile(sorted(sample["ms"] for sample in target), 0.99),
        "target_max_ms": max((sample["ms"] for sample in target), default=None),
        "status": "OK",
    }
    for name, low, high in BINS:
        bucket = [sample for sample in samples
                  if sample["cells"] >= low and (high is None or sample["cells"] <= high)]
        summary["bins"][name] = len(bucket)
    if not samples:
        summary["status"] = "SAMPLE_MISSING"
    elif not target:
        # No >=7000-cell cut was observed: the acceptance bucket is UNCOVERED and the
        # largest observed size is reported so the residual upper bound is explicit.
        summary["status"] = "UNCOVERED"
        summary["residual_upper_bound_ms"] = summary["max_ms"]
        summary["residual_uncovered_cells"] = TARGET_CELLS - summary["max_cells"]
    return summary


def parse_install_frames(text):
    """Collect the V1 per-claim summary plus the first sampled install frames."""
    claims = {}
    for line in text.splitlines():
        summary = FRAMES.search(line)
        if summary:
            claims.setdefault(int(summary.group(1)), {"samples": []})["summary"] = {
                "n": int(summary.group(2)),
                "p50_ms": float(summary.group(3)),
                "p95_ms": float(summary.group(4)),
                "p99_ms": float(summary.group(5)),
                "max_ms": float(summary.group(6)),
                "over_5": int(summary.group(7)),
                "over_8": int(summary.group(8)),
                "over_16": int(summary.group(9)),
                "over_50": int(summary.group(10)),
                "over_100": int(summary.group(11)),
                "gcf": int(summary.group(12)),
                "overshoots": int(summary.group(13)),
            }
            continue
        sample = SAMPLE.search(line)
        if sample:
            claims.setdefault(int(sample.group(1)), {"samples": []})["samples"].append({
                "frame": int(sample.group(2)),
                "ms": float(sample.group(3)),
                "batches": int(sample.group(4)),
                "cells": int(sample.group(5)),
                "extras": int(sample.group(6)),
                "gc": int(sample.group(7)),
            })
    return claims


def attribute_install_frames(claims, frame_ms):
    """V1 attribution table: install work vs GC vs stall/environment per sampled frame.

    frame_ms maps a frame number to that frame's total delta; a sampled install frame whose
    total delta is much larger than its own install cost is attributed to the rest of the
    frame (stall/environment), not to the goop install.
    """
    rows = []
    totals = {"claims": 0, "samples": 0, "install": 0, "gc": 0, "extras": 0,
              "stall": 0, "environment": 0, "unexplained": 0}
    for claim_id in sorted(claims):
        claim = claims[claim_id]
        summary = claim.get("summary")
        samples = claim.get("samples", [])
        totals["claims"] += 1
        totals["samples"] += len(samples)
        for sample in samples:
            delta = frame_ms.get(sample["frame"])
            leftover = None if delta is None else delta - sample["ms"]
            if sample["gc"] > 0:
                kind = "gc"
            elif sample["extras"] > 0:
                kind = "install+extra"
            elif leftover is not None and leftover > 8.0:
                kind = "stall/environment"
            else:
                kind = "install"
            if kind == "install+extra":
                totals["extras"] += 1
            elif kind == "gc":
                totals["gc"] += 1
            elif kind == "stall/environment":
                totals["stall"] += 1
            elif delta is not None:
                totals["install"] += 1
            else:
                totals["environment"] += 1
            rows.append({
                "claim": claim_id,
                "frame": sample["frame"],
                "install_ms": sample["ms"],
                "batches": sample["batches"],
                "cells": sample["cells"],
                "extras": sample["extras"],
                "gc": sample["gc"],
                "frame_delta_ms": delta,
                "leftover_ms": leftover,
                "attribution": kind,
            })
        if summary and summary["n"] != len(samples):
            # Only the first samples are logged (GoopBaselineInstallSampleLogs), so the
            # summary stats and the sampled rows are different populations by design.
            totals["unexplained"] += 1
    return {"totals": totals, "rows": rows}


def parse_frame_times(text):
    """Parse frame-times.tsv: first numeric column is the frame delta in ms.

    Rows are frame 1..N in file order; a header or a non-numeric first column is skipped.
    """
    frames = []
    by_frame = {}
    for line in text.splitlines():
        fields = line.strip().split("\t")
        if not fields or not fields[0]:
            continue
        try:
            delta = float(fields[0])
        except ValueError:
            continue
        frames.append(delta)
        by_frame[len(frames)] = delta
    ordered = sorted(frames)
    return {
        "n": len(frames),
        "p99_ms": percentile(ordered, 0.99),
        "max_ms": ordered[-1] if ordered else None,
        "over_10ms": sum(1 for ms in ordered if ms > SLOW_MS),
        "by_frame": by_frame,
    }


SELF_TEST_LOG = """
Goop baseline 1 open for 2 peer(s): 0 cells in 0 chunks, 2 encoded bytes, aggregate=AAAA0001, 6.29ms to snapshot
Goop baseline 2 open for 2 peer(s): 343 cells in 22 chunks, 300 encoded bytes, aggregate=AAAA0002, 7.10ms to snapshot
Goop baseline 3 open for 2 peer(s): 3496 cells in 220 chunks, 3300 encoded bytes, aggregate=AAAA0003, 28.26ms to snapshot
Goop baseline 4 open for 2 peer(s): 7000 cells in 300 chunks, 6600 encoded bytes, aggregate=AAAA0004, 9.5ms to snapshot
Goop baseline 5 open for 2 peer(s): 7100 cells in 305 chunks, 6700 encoded bytes, aggregate=AAAA0005, 11.5ms to snapshot
"""

SELF_TEST_INSTALL = """
Goop baseline 11 install frames: n=3 p50=3.00 p95=8.10 p99=8.10 max=8.10 >5=1 >8=1 >16=0 >50=0 >100=0 gcf=1 overshoots=0
Goop baseline 11 install frame 1:3.00ms batches=1 cells=32 extras=0 gc=0
Goop baseline 11 install frame 2:8.10ms batches=1 cells=32 extras=0 gc=1
Goop baseline 11 install frame 3:2.00ms batches=1 cells=32 extras=4 gc=0
"""

SELF_TEST_FRAMES = "16.6\t1\n33.2\t2\n10.0\t3\n"


def self_test():
    samples = parse_player_log(SELF_TEST_LOG)
    assert len(samples) == 5, samples
    summary = summarize(samples)
    assert summary["n"] == 5, summary
    assert summary["bins"] == {"zero": 1, "le1000": 1, "le5000": 1, "gt5000": 2}, summary
    assert summary["target_samples"] == 2, summary
    assert summary["max_cells"] == 7100, summary
    assert summary["over_10ms"] == 2, summary
    assert summary["status"] == "OK", summary
    assert summary["target_p99_ms"] == 11.5, summary
    missing = summarize(parse_player_log(
        "Goop baseline 7 open for 1 peer(s): 3496 cells in 220 chunks, 1 encoded bytes, "
        "aggregate=AAAA0007, 28.26ms to snapshot"))
    assert missing["status"] == "UNCOVERED", missing
    assert missing["residual_uncovered_cells"] == 3504, missing
    assert summarize([])["status"] == "SAMPLE_MISSING"

    claims = parse_install_frames(SELF_TEST_INSTALL)
    assert sorted(claims) == [11], claims
    assert claims[11]["summary"]["n"] == 3, claims
    assert claims[11]["summary"]["p95_ms"] == 8.10, claims
    assert claims[11]["summary"]["gcf"] == 1, claims
    frames = parse_frame_times(SELF_TEST_FRAMES)
    assert frames["n"] == 3 and frames["over_10ms"] == 2, frames
    table = attribute_install_frames(claims, frames["by_frame"])
    assert table["totals"]["claims"] == 1 and table["totals"]["samples"] == 3, table
    kinds = sorted(row["attribution"] for row in table["rows"])
    assert kinds == ["gc", "install+extra", "stall/environment"], table
    assert table["rows"][0]["leftover_ms"] > 8.0, table
    print("ANALYZER_SELF_TEST PASS v2 n=5 bins=1/1/1/2 target=2 p99=11.5 uncovered=3504 "
          "v1 claims=1 samples=3 gc=1 extras=1 stall=1")
    return 0


def main(argv):
    parser = argparse.ArgumentParser(description="Analyze goop baseline cut (V2) and install (V1) samples")
    parser.add_argument("--player-log", default="")
    parser.add_argument("--frame-times", default="")
    parser.add_argument("--json", default="")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.player_log and not args.frame_times:
        parser.error("one of --player-log/--frame-times/--self-test is required")
    result = {}
    frames = None
    if args.frame_times:
        with open(args.frame_times, "r", encoding="utf-8", errors="replace") as handle:
            frames = parse_frame_times(handle.read())
        result["frames"] = {key: value for key, value in frames.items() if key != "by_frame"}
    if args.player_log:
        with open(args.player_log, "r", encoding="utf-8", errors="replace") as handle:
            text = handle.read()
        result["cuts"] = summarize(parse_player_log(text))
        claims = parse_install_frames(text)
        result["install"] = attribute_install_frames(
            claims, frames["by_frame"] if frames else {})
    text = json.dumps(result, indent=2, ensure_ascii=False)
    print(text)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text + "\n")
    cuts = result.get("cuts")
    install = result.get("install")
    if cuts is not None and cuts["status"] != "OK":
        return 3
    if cuts is None and (install is None or not install["rows"]):
        return 3
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
def main(argv):
    parser = argparse.ArgumentParser(description="Analyze goop baseline cut samples")
    parser.add_argument("--player-log", default="")
    parser.add_argument("--frame-times", default="")
    parser.add_argument("--json", default="")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.player_log and not args.frame_times:
        parser.error("one of --player-log/--frame-times/--self-test is required")
    result = {}
    if args.player_log:
        with open(args.player_log, "r", encoding="utf-8", errors="replace") as handle:
            result["cuts"] = summarize(parse_player_log(handle.read()))
    if args.frame_times:
        with open(args.frame_times, "r", encoding="utf-8", errors="replace") as handle:
            result["frames"] = parse_frame_times(handle.read())
    text = json.dumps(result, indent=2, ensure_ascii=False)
    print(text)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text + "\n")
    cuts = result.get("cuts")
    return 0 if cuts is None or cuts["status"] == "OK" else 3


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
