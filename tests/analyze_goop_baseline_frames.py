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
# #269b: the cold-start rule is fixed by tick ordinal (the first install claim's first two
# ticks), never by duration, so a slow steady-state tick can never be relabelled as cold.
COLD_TICKS = 2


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

    #269b (additive): every row also carries the two independent markers and one effective
    class.  tick_gc = the product's own sample gc counter is > 0 (a collection overlapped the
    install tick itself).  cold = the first install claim's first COLD_TICKS ticks, fixed by
    tick ordinal.  attribution_effective puts gc-in-tick first, then cold, then the untouched
    legacy kind, so a GC-crossing tick can never be reported as install budget while the
    legacy "attribution" vocabulary (and every old consumer) stays as it was.
    """
    rows = []
    totals = {"claims": 0, "samples": 0, "install": 0, "gc": 0, "install+other": 0,
              "other": 0, "loading": 0, "unattributed": 0}
    totals_effective = {"claims": 0, "samples": 0, "gc-in-tick": 0, "cold": 0, "install": 0,
                        "gc": 0, "install+other": 0, "other": 0, "loading": 0,
                        "unattributed": 0}
    first_claim = min(claims) if claims else None
    for claim_id in sorted(claims):
        claim = claims[claim_id]
        summary = claim.get("summary")
        samples = claim.get("samples", [])
        totals["claims"] += 1
        totals["samples"] += len(samples)
        totals_effective["claims"] += 1
        totals_effective["samples"] += len(samples)
        for tick_index, sample in enumerate(samples):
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
            tick_gc = int(sample.get("gc") or 0) > 0
            cold = (claim_id == first_claim and tick_index < COLD_TICKS)
            if tick_gc:
                effective = "gc-in-tick"
            elif cold:
                effective = "cold"
            else:
                effective = kind
            totals_effective[effective] += 1
            rows.append({
                "claim": claim_id,
                "tick_index": tick_index,
                "frame": sample["frame"],
                "install_ms": sample["ms"],
                "batches": sample["batches"],
                "cells": sample["cells"],
                "extras": sample["extras"],
                "gc": sample["gc"],
                "tick_gc": tick_gc,
                "cold": cold,
                "frame_delta_ms": delta,
                "frame_loading": loading,
                "frame_gc_delta": gc_delta,
                "leftover_ms": leftover,
                "attribution": kind,
                "attribution_effective": effective,
            })
    return {"totals": totals, "totals_effective": totals_effective, "rows": rows}


def summarize_install(claims, table=None):
    """V1 union (bounded samples) and per-claim (full summary population).

    #269b adds, without changing any existing key's meaning:
      - gcf_effective: the run-level in-tick GC count recomputed from the sampled ticks (the
        legacy union["gcf"] is the SUM of the per-claim product counter, which is cumulative
        in the product, so the sum double counts - see gcf_note in the JSON);
      - samples_truncated(_claims): the product logs at most GoopBaselineInstallSampleLogs=32
        ticks per claim, so a claim whose summary n exceeds the recorded rows only contributes
        a sample subset to every distribution below;
      - splits: the mutually exclusive C1/C2 buckets (gc_in_tick > cold > budget), with the
        identity assertion n_budget + n_gc_in_tick + n_cold_only == n_all.
    """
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
        universe = len(table["rows"])
        union["attribution"] = table["totals"]
        union["attribution_effective"] = table["totals_effective"]
        union["gcf_effective"] = sum(1 for row in table["rows"] if row["tick_gc"])
        union["gcf_note"] = ("gcf = sum of the per-claim summary gcf; the product counter is "
                             "cumulative across claims, so this sum double counts. "
                             "gcf_effective = recomputed from the sampled ticks")
        truncated = [claim_id for claim_id in sorted(claims)
                     if int((claims[claim_id].get("summary") or {}).get("n", 0))
                     > len(claims[claim_id].get("samples", []))]
        union["samples_truncated_claims"] = truncated
        union["samples_truncated"] = bool(truncated)
        gc_rows = [row for row in table["rows"] if row["tick_gc"]]
        cold_only_rows = [row for row in table["rows"] if row["cold"] and not row["tick_gc"]]
        budget_rows = [row for row in table["rows"] if not row["cold"] and not row["tick_gc"]]
        union["splits"] = {
            "universe": {"n": universe,
                         "population": "sampled install ticks (product log cap 32/claim)"},
            "cold": _split_rows(row for row in table["rows"] if row["cold"]),
            "cold_only": _split_rows(cold_only_rows),
            "gc_in_tick": _split_rows(gc_rows),
            "budget": _split_rows(budget_rows, with_distribution=True),
        }
        union["splits"]["identity"] = {
            "n_budget": len(budget_rows),
            "n_gc_in_tick": len(gc_rows),
            "n_cold_only": len(cold_only_rows),
            "n_all": universe,
            "holds": (len(budget_rows) + len(gc_rows) + len(cold_only_rows)) == universe,
        }
    return {"union": union, "claims": claim_rows}


def _split_rows(rows, with_distribution=False):
    """#269b: one C1/C2 bucket over the sampled install ticks.

    "cold" is a marker bucket (it also contains a tick that is cold AND in-tick GC); the
    mutually exclusive accounting uses cold_only + gc_in_tick + budget, which is what the
    identity assertion checks.
    """
    selected = list(rows)
    bucket = {
        "n": len(selected),
        "frames": [row["frame"] for row in selected],
        "rows": selected,
    }
    if with_distribution:
        bucket.update(distribution([row["install_ms"] for row in selected]))
    else:
        bucket["max_ms"] = max((row["install_ms"] for row in selected), default=None)
    return bucket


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

# #269b: a cumulative per-claim gcf sequence (claim21=0, claim22=1, claim23=1, claim24=2 is
# ONE real in-tick collection plus one summary-only increment, not four), one cold first claim,
# one in-tick GC sample, one frame-level GC outside the tick, and one truncated claim (24).
SELF_TEST_GC_CUMULATIVE = """
Goop baseline 21 install frames: n=2 p50=4.00 p95=5.00 p99=5.00 max=5.00 >5=0 >8=0 >16=0 >50=0 >100=0 gcf=0 overshoots=1
Goop baseline 21 install frame 501:3.00ms batches=0 cells=0 extras=0 gc=0
Goop baseline 21 install frame 502:5.00ms batches=1 cells=16 extras=0 gc=1
Goop baseline 22 install frames: n=2 p50=3.00 p95=140.66 p99=140.66 max=140.66 >5=1 >8=1 >16=1 >50=1 >100=1 gcf=1 overshoots=1
Goop baseline 22 install frame 601:140.66ms batches=0 cells=0 extras=0 gc=1
Goop baseline 22 install frame 602:3.39ms batches=57 cells=806 extras=0 gc=0
Goop baseline 23 install frames: n=1 p50=3.05 p95=3.05 p99=3.05 max=3.05 >5=0 >8=0 >16=0 >50=0 >100=0 gcf=1 overshoots=1
Goop baseline 23 install frame 701:3.05ms batches=56 cells=880 extras=0 gc=0
Goop baseline 24 install frames: n=5 p50=1.50 p95=1.50 p99=1.50 max=1.50 >5=0 >8=0 >16=0 >50=0 >100=0 gcf=2 overshoots=1
Goop baseline 24 install frame 801:1.50ms batches=1 cells=16 extras=0 gc=0
Goop baseline 24 install frame 802:0.40ms batches=0 cells=0 extras=0 gc=0
"""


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

    # #269b: cold bucket + in-tick GC bucket + mutually exclusive budget bucket, and the
    # cumulative per-claim gcf trap that the #252b receipt read as "gcf=13".
    gc_claims = parse_install_frames(SELF_TEST_GC_CUMULATIVE)
    gc_frame_info = {
        501: {"delta_ms": 30.0, "loading": False, "gc_delta": 0},
        502: {"delta_ms": 28.0, "loading": False, "gc_delta": 4},
        601: {"delta_ms": 153.3, "loading": False, "gc_delta": 3},
        602: {"delta_ms": 40.0, "loading": False, "gc_delta": 0},
        701: {"delta_ms": 180.0, "loading": False, "gc_delta": 1},
        801: {"delta_ms": 33.0, "loading": False, "gc_delta": 0},
        802: {"delta_ms": 22.0, "loading": False, "gc_delta": 0},
    }
    gc_table = attribute_install_frames(gc_claims, gc_frame_info)
    gc_install = summarize_install(gc_claims, gc_table)
    first_claim = min(gc_claims)
    assert first_claim == 21, gc_claims
    cold_rows = [row for row in gc_table["rows"] if row["claim"] == first_claim]
    assert [row["tick_index"] for row in cold_rows] == [0, 1], cold_rows
    assert all(row["cold"] for row in cold_rows), cold_rows
    assert not any(row["cold"] for row in gc_table["rows"] if row["claim"] != first_claim), gc_table
    # a tick can be cold AND in-tick GC: gc-in-tick wins the effective class, cold stays a marker
    overlap = [row for row in gc_table["rows"] if row["frame"] == 502][0]
    assert overlap["cold"] is True and overlap["tick_gc"] is True, overlap
    assert overlap["attribution_effective"] == "gc-in-tick", overlap
    gc_row = [row for row in gc_table["rows"] if row["frame"] == 601][0]
    assert gc_row["tick_gc"] is True and gc_row["attribution_effective"] == "gc-in-tick", gc_row
    # legacy vocabulary is untouched: the 140.66 ms sample is still an "install" by duration
    assert gc_row["attribution"] == "install", gc_row
    frame_gc_row = [row for row in gc_table["rows"] if row["frame"] == 701][0]
    assert frame_gc_row["tick_gc"] is False and frame_gc_row["attribution"] == "gc", frame_gc_row
    # additive gcf: legacy key keeps the summary sum; gcf_effective is the honest tick count
    assert gc_install["union"]["gcf"] == 4, gc_install["union"]
    assert gc_install["union"]["gcf_effective"] == 2, gc_install["union"]
    assert "cumulative" in gc_install["union"]["gcf_note"], gc_install["union"]["gcf_note"]
    # the 32-per-claim log cap must be visible when the summary counts more ticks than were logged
    assert gc_install["union"]["samples_truncated"] is True, gc_install["union"]
    assert gc_install["union"]["samples_truncated_claims"] == [24], gc_install["union"]
    splits = gc_install["union"]["splits"]
    assert splits["cold"]["n"] == 2 and splits["cold"]["frames"] == [501, 502], splits
    assert splits["cold_only"]["n"] == 1 and splits["cold_only"]["frames"] == [501], splits
    assert splits["gc_in_tick"]["n"] == 2 and splits["gc_in_tick"]["frames"] == [502, 601], splits
    # budget = every sample minus cold-only minus in-tick GC; the 140.66 ms tick must not be in it
    assert splits["budget"]["n"] == 4, splits
    assert splits["budget"]["frames"] == [602, 701, 801, 802], splits
    assert splits["budget"]["max_ms"] == 3.39 and splits["budget"]["over_5"] == 0, splits
    # a frame-level GC outside the tick stays in the budget population (C2), only labelled
    assert [row["attribution"] for row in splits["budget"]["rows"]] == [
        "install+other", "gc", "install+other", "other"], splits
    identity = splits["identity"]
    assert identity["holds"] is True, identity
    assert (identity["n_budget"], identity["n_gc_in_tick"], identity["n_cold_only"],
            identity["n_all"]) == (4, 2, 1, 7), identity
    # legacy totals are untouched as well
    assert gc_table["totals"]["install"] == 1 and gc_table["totals"]["gc"] == 2, gc_table
    assert gc_table["totals"]["install+other"] == 3 and gc_table["totals"]["other"] == 1, gc_table
    assert gc_table["totals_effective"]["cold"] == 1, gc_table
    assert gc_table["totals_effective"]["gc-in-tick"] == 2, gc_table
    print("ANALYZER_SELF_TEST PASS v2 n=5 bins=1/1/1/2 target=2 p99=11.5 uncovered=3504 "
          "v1 union=3 loading=1 gc=1 install=1 v3 claims=4 applied=1 removed9=cap8 "
          "v269 cold=2 coldOnly=1 gcInTick=2 budget=4 gcfEff=2(gcf=4) truncated=[24]")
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
