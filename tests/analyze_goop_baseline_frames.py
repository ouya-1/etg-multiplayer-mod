#!/usr/bin/env python3
"""Analyzer for the #252 goop baseline cut / install evidence.

Three independent evidence classes are parsed, each from product log text that must
not change (tests-only; the analyzer is not loaded by the game):

V2  cut cost:       "Goop baseline <id> open for N peer(s): ... <ms> to snapshot"
V1  install frames: "Goop baseline <id> install frames: n=.. p50=.. ..." plus the first
                    bounded per-frame samples "install frame <n>:<ms>ms batches=.."
V3  install verdict:"... not installed: expected=.. seen=.. written=.. dropped=..
                    wanted=.. covered=.. accepted-expired=.. accepted-removed=.. cap=..
                    [reason=..] unexplained=.. missing-manager=.." and the applied line.

Frame attribution (R4): a sampled install frame is attributed with the frame-times row
of the SAME frame number, never by row order.  A frame marked loading=True is reported
as its own class; install_ms >= 8 is install; 1..8 with a GC delta on that frame is gc;
1..8 otherwise is install+other; below 1 ms is other.

V1 is reported twice: as a union of all sampled rows (the bounded samples the product
logs) and per claim from the summary line (the full population).  They are different
populations by design (GoopBaselineInstallSampleLogs bounds the per-frame lines).

Usage:
  python tests/analyze_goop_baseline_frames.py --player-log <player.log> [--json out.json]
  python tests/analyze_goop_baseline_frames.py --frame-times <frame-times.tsv>
  python tests/analyze_goop_baseline_frames.py --player-log <log> --frame-times <tsv> --json out.json
  python tests/analyze_goop_baseline_frames.py --self-test
"""

import argparse
import json
import math
import re
import sys

LINE = re.compile(
    r"Goop baseline ([0-9]+) open for ([0-9]+) peer\(s\): ([0-9]+) cells in ([0-9]+) chunks, "
    r"([0-9]+) encoded bytes, aggregate=([0-9A-Fa-f]+), ([0-9.]+)ms to snapshot")

FRAMES = re.compile(
    r"Goop baseline ([0-9]+) install frames: n=([0-9]+) p50=([0-9.]+) p95=([0-9.]+) "
    r"p99=([0-9.]+) max=([0-9.]+) >5=([0-9]+) >8=([0-9]+) >16=([0-9]+) >50=([0-9]+) "
    r">100=([0-9]+) gcf=([0-9]+) overshoots=([0-9]+)")
SAMPLE = re.compile(
    r"Goop baseline ([0-9]+) install frame ([0-9]+):([0-9.]+)ms batches=([0-9]+) "
    r"cells=([0-9]+) extras=([0-9]+) gc=([0-9]+)")

# R4 not-installed line: accepted-removed/cap/reason are new; N1 and older logs lack
# them, so the two fields are optional and default to 0/0 for the historical format.
NOT_INSTALLED = re.compile(
    r"Goop baseline ([0-9]+) not installed: expected=([0-9]+) seen=([0-9]+) written=([0-9]+) "
    r"dropped=([0-9]+) wanted=([0-9]+) covered=([0-9]+) accepted-expired=([0-9]+)"
    r"(?: accepted-removed=([0-9]+) cap=([0-9]+))?(?: reason=([A-Za-z0-9_-]+))?"
    r" unexplained=([0-9]+) missing-manager=(True|False|true|false)"
    r"(?: hole=(.*?))?(?: \(not reporting it\))?$")
APPLIED = re.compile(
    r"Goop baseline ([0-9]+) applied: cells=([0-9]+) accepted-expired=([0-9]+)"
    r"(?: accepted-removed=([0-9]+) cap=([0-9]+))? ticks=([0-9]+) peak=([0-9.]+)ms "
    r"window=([0-9.]+)s cum=([0-9]+)$")

BINS = (("zero", 0, 0), ("le1000", 1, 1000), ("le5000", 1001, 5000), ("gt5000", 5001, None))
TARGET_CELLS = 7000
SLOW_MS = 10.0
INSTALL_DIRECT_MS = 8.0
INSTALL_MIN_MS = 1.0


def percentile(sorted_values, q):
    """Nearest-rank percentile, matching the product's R1-fix logging convention."""
    if not sorted_values:
        return None
    index = int(math.ceil(q * len(sorted_values))) - 1
    return sorted_values[max(0, min(index, len(sorted_values) - 1))]


def distribution(values):
    ordered = sorted(values)
    return {
        "n": len(ordered),
        "p50_ms": percentile(ordered, 0.50),
        "p95_ms": percentile(ordered, 0.95),
        "p99_ms": percentile(ordered, 0.99),
        "max_ms": ordered[-1] if ordered else None,
        "over_5": sum(1 for ms in ordered if ms > 5.0),
        "over_8": sum(1 for ms in ordered if ms > 8.0),
        "over_16": sum(1 for ms in ordered if ms > 16.0),
        "over_50": sum(1 for ms in ordered if ms > 50.0),
        "over_100": sum(1 for ms in ordered if ms > 100.0),
    }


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


def attribute_install_frames(claims, frame_info):
    """R4 attribution, joined to the frame-times row by the row's own frame number.

    frame_info maps frame -> {"delta_ms", "loading", "gc_delta"}.  A frame that is not in
    the TSV is 'unattributed', not silently treated as an environment stall.
    """
    rows = []
    totals = {"claims": 0, "samples": 0, "install": 0, "gc": 0, "install+other": 0,
              "other": 0, "loading": 0, "unattributed": 0}
    for claim_id in sorted(claims):
        claim = claims[claim_id]
        summary = claim.get("summary")
        samples = claim.get("samples", [])
        totals["claims"] += 1
        totals["samples"] += len(samples)
        for sample in samples:
            info = frame_info.get(sample["frame"])
            delta = None if info is None else info.get("delta_ms")
            loading = bool(info and info.get("loading"))
            gc_delta = 0 if info is None else int(info.get("gc_delta") or 0)
            leftover = None if delta is None else delta - sample["ms"]
            if info is None:
                kind = "unattributed"
            elif loading:
                kind = "loading"
            elif sample["ms"] >= INSTALL_DIRECT_MS:
                kind = "install"
            elif sample["ms"] >= INSTALL_MIN_MS:
                kind = "gc" if gc_delta > 0 else "install+other"
            else:
                kind = "other"
            totals[kind] += 1
            rows.append({
                "claim": claim_id,
                "frame": sample["frame"],
                "install_ms": sample["ms"],
                "batches": sample["batches"],
                "cells": sample["cells"],
                "extras": sample["extras"],
                "gc": sample["gc"],
                "frame_delta_ms": delta,
                "frame_loading": loading,
                "frame_gc_delta": gc_delta,
                "leftover_ms": leftover,
                "attribution": kind,
            })
    return {"totals": totals, "rows": rows}


def summarize_install(claims, table=None):
    """V1 union (bounded samples) and per-claim (full summary population)."""
    sampled = []
    claim_rows = []
    for claim_id in sorted(claims):
        claim = claims[claim_id]
        summary = claim.get("summary")
        samples = claim.get("samples", [])
        sampled.extend(sample["ms"] for sample in samples)
        claim_rows.append({
            "claim": claim_id,
            "sampled": len(samples),
            "summary": summary,
            "sample_frames": [sample["frame"] for sample in samples],
        })
    union = distribution(sampled)
    union["claims"] = len(claims)
    union["gcf"] = sum((claim.get("summary") or {}).get("gcf", 0) for claim in claims.values())
    union["overshoots"] = sum((claim.get("summary") or {}).get("overshoots", 0)
                              for claim in claims.values())
    union["summary_rows"] = sum(1 for claim in claims.values() if claim.get("summary"))
    union["summary_n"] = sum((claim.get("summary") or {}).get("n", 0) for claim in claims.values())
    if table is not None:
        union["attribution"] = table["totals"]
    return {"union": union, "claims": claim_rows}


def parse_goop_baseline_verdicts(text):
    """V3: per-claim install verdict lines (applied / not installed)."""
    records = {}
    for line in text.splitlines():
        not_installed = NOT_INSTALLED.search(line)
        if not_installed:
            record = records.setdefault(int(not_installed.group(1)), {"id": int(not_installed.group(1))})
            record["not_installed"] = True
            record["applied"] = False
            record["expected"] = int(not_installed.group(2))
            record["seen"] = int(not_installed.group(3))
            record["written"] = int(not_installed.group(4))
            record["dropped"] = int(not_installed.group(5))
            record["wanted"] = int(not_installed.group(6))
            record["covered"] = int(not_installed.group(7))
            record["accepted_expired"] = int(not_installed.group(8))
            record["accepted_removed"] = int(not_installed.group(9) or 0)
            record["cap"] = int(not_installed.group(10) or 0)
            record["reason"] = not_installed.group(11) or ""
            record["unexplained"] = int(not_installed.group(12))
            record["missing_manager"] = not_installed.group(13).lower() == "true"
            record["hole"] = (not_installed.group(14) or "").strip()
            continue
        applied = APPLIED.search(line)
        if applied:
            record = records.setdefault(int(applied.group(1)), {"id": int(applied.group(1))})
            record["applied"] = True
            record["not_installed"] = False
            record["cells"] = int(applied.group(2))
            record["accepted_expired"] = int(applied.group(3))
            record["accepted_removed"] = int(applied.group(4) or 0)
            record["cap"] = int(applied.group(5) or 0)
            record["ticks"] = int(applied.group(6))
            record["peak_ms"] = float(applied.group(7))
            record["window_s"] = float(applied.group(8))
            record["cum"] = int(applied.group(9))
    rows = [records[key] for key in sorted(records)]
    counts = {
        "claims": len(rows),
        "applied": sum(1 for row in rows if row.get("applied")),
        "not_installed": sum(1 for row in rows if row.get("not_installed")),
        "accepted_removed": sum(row.get("accepted_removed", 0) for row in rows if row.get("applied")),
        "removal_cap_exceeded": sum(1 for row in rows if row.get("reason") == "removal-cap-exceeded"),
    }
    return {"counts": counts, "claims": rows}


def parse_frame_times(text):
    """Parse frame-times.tsv by column name, not by row order.

    Required columns: frame, deltaMs; "loading" and gc0/gc1/gc2 are used when present.
    The GC delta is the increase of the summed generation counts on this row over the
    previous row (the columns are cumulative GC.CollectionCount values).
    """
    lines = [line for line in text.splitlines() if line.strip()]
    if not lines:
        return {"n": 0, "p99_ms": None, "max_ms": None, "over_10ms": 0,
                "loading_frames": 0, "gameplay_frames": 0, "by_frame": {}}
    header = [field.strip() for field in lines[0].split("\t")]
    index = {name: position for position, name in enumerate(header)}
    if "frame" not in index or "deltaMs" not in index:
        # Not a frame-times TSV: report an empty mapping instead of guessing row order.
        return {"n": 0, "p99_ms": None, "max_ms": None, "over_10ms": 0,
                "loading_frames": 0, "gameplay_frames": 0, "by_frame": {},
                "error": "frame-times header lacks frame/deltaMs"}
    has_gc = all(name in index for name in ("gc0", "gc1", "gc2"))
    by_frame = {}
    ordered = []
    previous_gc = None
    for line in lines[1:]:
        fields = line.split("\t")
        if len(fields) <= max(index["frame"], index["deltaMs"]):
            continue
        try:
            frame = int(fields[index["frame"]].strip())
            delta = float(fields[index["deltaMs"]].strip())
        except ValueError:
            continue
        loading = False
        if "loading" in index:
            loading = fields[index["loading"]].strip().lower() in ("true", "1", "yes")
        gc_total = None
        gc_delta = 0
        if has_gc:
            try:
                gc_total = sum(int(fields[index[name]].strip()) for name in ("gc0", "gc1", "gc2"))
            except ValueError:
                gc_total = None
        if gc_total is not None and previous_gc is not None:
            gc_delta = max(0, gc_total - previous_gc)
        if gc_total is not None:
            previous_gc = gc_total
        by_frame[frame] = {"delta_ms": delta, "loading": loading, "gc_delta": gc_delta}
        ordered.append(delta)
    ordered.sort()
    return {
        "n": len(by_frame),
        "p99_ms": percentile(ordered, 0.99),
        "max_ms": ordered[-1] if ordered else None,
        "over_10ms": sum(1 for ms in ordered if ms > SLOW_MS),
        "loading_frames": sum(1 for row in by_frame.values() if row["loading"]),
        "gameplay_frames": sum(1 for row in by_frame.values() if not row["loading"]),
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
Goop baseline 11 install frames: n=3 p50=4.00 p95=9.00 p99=9.00 max=9.00 >5=1 >8=1 >16=0 >50=0 >100=0 gcf=1 overshoots=0
Goop baseline 11 install frame 1:3.00ms batches=1 cells=32 extras=0 gc=0
Goop baseline 11 install frame 2:4.00ms batches=1 cells=32 extras=0 gc=1
Goop baseline 11 install frame 3:9.00ms batches=1 cells=32 extras=0 gc=0
"""

SELF_TEST_FRAMES = (
    "seconds\tdeltaMs\tframe\tloading\twallClock\tclockText\tgc0\tgc1\tgc2\theapBytes\theapSizeBytes\n"
    "0.016\t16.6\t1\tTrue\t00:00\t0.016\t0\t0\t0\t100\t200\n"
    "0.050\t33.2\t2\tFalse\t00:00\t0.050\t0\t1\t0\t100\t200\n"
    "0.060\t10.0\t3\tFalse\t00:00\t0.060\t0\t1\t0\t100\t200\n")

SELF_TEST_VERDICTS = """
Goop baseline 7 not installed: expected=4 seen=4 written=3 dropped=0 wanted=4 covered=2 accepted-expired=0 accepted-removed=2 cap=8 unexplained=0 missing-manager=False hole=pos=1,2 expireAt=9.000 now=1.000 writeWindow=0.000..0.010 (not reporting it)
Goop baseline 8 applied: cells=2 accepted-expired=0 accepted-removed=0 cap=8 ticks=1 peak=1.0ms window=0.001s cum=6
Goop baseline 9 not installed: expected=16 seen=16 written=16 dropped=0 wanted=16 covered=7 accepted-expired=0 accepted-removed=9 cap=8 reason=removal-cap-exceeded unexplained=0 missing-manager=False
Goop baseline 10 not installed: expected=1 seen=1 written=1 dropped=1 wanted=1 covered=0 accepted-expired=0 unexplained=1 missing-manager=False (not reporting it)
"""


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
    assert claims[11]["summary"]["p95_ms"] == 9.00, claims
    assert claims[11]["summary"]["gcf"] == 1, claims
    frames = parse_frame_times(SELF_TEST_FRAMES)
    assert frames["n"] == 3 and frames["loading_frames"] == 1, frames
    assert frames["over_10ms"] == 2, frames
    table = attribute_install_frames(claims, frames["by_frame"])
    assert table["totals"]["claims"] == 1 and table["totals"]["samples"] == 3, table
    kinds = sorted(row["attribution"] for row in table["rows"])
    # frame 1 is loading (its 3 ms install is reported separately); frame 2 has a GC
    # delta on a 4 ms install; frame 3 is a >=8 ms install.
    assert kinds == ["gc", "install", "loading"], table
    assert table["rows"][1]["frame_loading"] is False, table
    assert table["rows"][1]["frame_gc_delta"] == 1, table
    install = summarize_install(claims, table)
    assert install["union"]["n"] == 3, install
    assert install["union"]["max_ms"] == 9.00, install
    assert install["union"]["over_8"] == 1, install
    assert install["union"]["gcf"] == 1, install
    assert install["union"]["attribution"]["loading"] == 1, install
    assert install["union"]["attribution"]["gc"] == 1, install
    assert install["claims"][0]["summary"]["n"] == 3, install

    verdicts = parse_goop_baseline_verdicts(SELF_TEST_VERDICTS)
    assert verdicts["counts"]["claims"] == 4, verdicts
    assert verdicts["counts"]["applied"] == 1, verdicts
    assert verdicts["counts"]["not_installed"] == 3, verdicts
    assert verdicts["counts"]["removal_cap_exceeded"] == 1, verdicts
    nine = [row for row in verdicts["claims"] if row["id"] == 9][0]
    assert nine["accepted_removed"] == 9 and nine["cap"] == 8, nine
    assert nine["reason"] == "removal-cap-exceeded", nine
    historical = [row for row in verdicts["claims"] if row["id"] == 10][0]
    assert historical["accepted_removed"] == 0 and historical["reason"] == "", historical
    print("ANALYZER_SELF_TEST PASS v2 n=5 bins=1/1/1/2 target=2 p99=11.5 uncovered=3504 "
          "v1 union=3 loading=1 gc=1 install=1 v3 claims=4 applied=1 removed9=cap8")
    return 0


def main(argv):
    parser = argparse.ArgumentParser(description="Analyze goop baseline cut (V2), install (V1) and verdicts (V3)")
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
        result["frame_times"] = {key: value for key, value in frames.items() if key != "by_frame"}
    if args.player_log:
        with open(args.player_log, "r", encoding="utf-8", errors="replace") as handle:
            text = handle.read()
        result["cuts"] = summarize(parse_player_log(text))
        claims = parse_install_frames(text)
        table = attribute_install_frames(claims, frames["by_frame"] if frames else {})
        result["install"] = summarize_install(claims, table)
        result["install"]["attribution_rows"] = table["rows"]
        result["verdicts"] = parse_goop_baseline_verdicts(text)
    text = json.dumps(result, indent=2, ensure_ascii=False)
    print(text)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text + "\n")
    cuts = result.get("cuts")
    install = result.get("install")
    verdicts = result.get("verdicts")
    if cuts is not None and cuts["status"] != "OK":
        return 3
    if cuts is None and install is not None and install["union"]["n"] == 0 and not verdicts:
        return 3
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
