#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#276 offline single-frame correction-burst adjudication (report only; never decides PASS/FAIL).

Input: an existing native run directory with per-role sub-directories (default A=host, B=client)
that contain stall-probe.csv (per-frame per-projectile x/y/sourceMillis) and, for the client,
projectile-case-frames.tsv (per-frame frameMs + gc0 baseline). Optional: birth-group.csv and
projectile-case-events.tsv (commit / vanish frames) and stall-probe.csv on the host side.

The analyzer reproduces the #248b G2-b "cadence-jump" classification (client step normalized
speed > TeleportFactor x the same id's host max normalized speed, not commit-adjacent) and then
classifies each flagged frame with the pre-registered gates D1-D6 of #276:

  D1 burst size      : flagged ids >= MinBurstIds and chord > MinChord
  D2 chord envelope  : chord / (local quiet-frame speed x previous frame frameMs) <= 2
  D3 direction       : median cos(step, local velocity) >= 0.95 (no lateral component)
  D4 time domain     : implied duration chord/localSpeed within [0.8, 1.25] of the previous
                       frame's frameMs, and cumulative displacement over the window conserved
                       within 5 % of speed x wall time
  D5 snapshot path   : sourceMillis delta at the burst frame (0 => no new snapshot that frame)
  D6 geometry        : with --center, ring radius deviation <= 0.01 across the burst window

Verdict vocabulary is limited to "interpolation-catchup", "snapshot-correction" or
"undetermined". The tool never reports a product fix.

Exit: 0 report written / 1 self-test failure / 2 unusable input (no verdict invented).
"""
import argparse
import csv
import json
import math
import os
import shutil
import statistics
import sys
import tempfile
from collections import Counter, defaultdict

STALL_COLUMNS = [
    "role", "seconds", "frame", "gameSeconds", "timeScale", "loading", "id", "owner", "kind",
    "sourceMillis", "x", "y", "vx", "vy", "enabled", "rendererCount", "posSource",
    "inHost", "inRemote", "inPending", "inPrepared", "preparedHidden",
]


def _float(text, default=None):
    try:
        return float(text)
    except (TypeError, ValueError):
        return default


def _int(text, default=None):
    try:
        return int(text)
    except (TypeError, ValueError):
        return default


def _median(values):
    return statistics.median(values) if values else None


def _pct(values, fraction):
    if not values:
        return None
    ordered = sorted(values)
    if len(ordered) == 1:
        return ordered[0]
    position = (len(ordered) - 1) * fraction
    low = int(math.floor(position))
    high = int(math.ceil(position))
    if low == high:
        return ordered[low]
    return ordered[low] + (ordered[high] - ordered[low]) * (position - low)


def load_stall(role_dir):
    """id -> ascending list of per-frame rows (read-only)."""
    path = os.path.join(role_dir, "stall-probe.csv")
    if not os.path.isfile(path):
        return None
    by_id = defaultdict(list)
    with open(path, newline="", encoding="utf-8-sig") as handle:
        reader = csv.DictReader(handle)
        index = reader.fieldnames or []
        missing = [name for name in ("id", "frame", "seconds", "x", "y") if name not in index]
        if missing:
            raise SystemExit("stall-probe.csv missing columns: " + ",".join(missing))
        for row in reader:
            ident = _int(row.get("id"))
            frame = _int(row.get("frame"))
            if ident is None or frame is None:
                continue
            by_id[ident].append({
                "frame": frame,
                "seconds": _float(row.get("seconds")),
                "src": _int(row.get("sourceMillis")),
                "x": _float(row.get("x")),
                "y": _float(row.get("y")),
                "vx": _float(row.get("vx")),
                "vy": _float(row.get("vy")),
                "inHost": _int(row.get("inHost"), 0),
                "inRemote": _int(row.get("inRemote"), 0),
                "posSource": _int(row.get("posSource")),
                "timeScale": _float(row.get("timeScale")),
            })
    for ident in by_id:
        by_id[ident].sort(key=lambda item: item["frame"])
    return by_id


def load_frames(role_dir):
    path = os.path.join(role_dir, "projectile-case-frames.tsv")
    if not os.path.isfile(path):
        return {}
    frames = {}
    with open(path, newline="", encoding="utf-8-sig") as handle:
        for row in csv.DictReader(handle, delimiter="\t"):
            frame = _int(row.get("frame"))
            if frame is None:
                continue
            frames[frame] = {
                "frameMs": _float(row.get("frameMs")),
                "gc0": _int(row.get("gc0")),
                "world": _int(row.get("worldProjectiles")),
                "phase": row.get("endPhase"),
            }
    return frames


def load_events(role_dir):
    path = os.path.join(role_dir, "projectile-case-events.tsv")
    if not os.path.isfile(path):
        return {}
    events = defaultdict(list)
    with open(path, newline="", encoding="utf-8-sig") as handle:
        for row in csv.DictReader(handle, delimiter="\t"):
            ident = _int(row.get("id"))
            frame = _int(row.get("frame"))
            if ident is None or frame is None:
                continue
            events[ident].append({"stage": row.get("stage"), "frame": frame})
    return events


def load_commit(role_dir):
    path = os.path.join(role_dir, "birth-group.csv")
    if not os.path.isfile(path):
        return None
    commit = {}
    with open(path, newline="", encoding="utf-8-sig") as handle:
        for row in csv.DictReader(handle):
            if row.get("stage") != "commit":
                continue
            ident = _int(row.get("id"))
            if ident is None or ident in commit:
                continue
            commit[ident] = _int(row.get("frame"))
    return commit


def host_max_norm(stall):
    """Per-id max normalized host step (the #248b G2-b baseline)."""
    baseline = {}
    for ident, rows in stall.items():
        visible = [row for row in rows if row["inHost"] == 1]
        norms = []
        for first, second in zip(visible, visible[1:]):
            if first["seconds"] is None or second["seconds"] is None:
                continue
            delta = second["seconds"] - first["seconds"]
            if delta <= 0:
                continue
            chord = math.hypot(second["x"] - first["x"], second["y"] - first["y"])
            norms.append(chord / delta)
        baseline[ident] = max(norms) if norms else 0.0
    return baseline


def client_steps(stall, commit, events, min_coverage=0.90):
    """Reproduce the analyzer's judged client steps per id."""
    steps = defaultdict(list)
    for ident, rows in stall.items():
        visible = [row for row in rows if row["inRemote"] == 1]
        commit_frame = None if commit is None else commit.get(ident)
        if commit_frame is not None:
            visible = [row for row in visible if row["frame"] >= commit_frame]
        if not visible:
            continue
        vanish = None
        for event in events.get(ident, []):
            if event["stage"] in ("remove_received", "replica_expired") and (
                    commit_frame is None or event["frame"] >= commit_frame):
                vanish = event["frame"] if vanish is None else min(vanish, event["frame"])
        if vanish is None:
            vanish = max(row["frame"] for row in visible)
        visible = [row for row in visible if row["frame"] <= vanish]
        if commit_frame is not None:
            denominator = vanish - commit_frame + 1
            if denominator <= 0 or len(visible) / float(denominator) < min_coverage:
                continue
        for first, second in zip(visible, visible[1:]):
            if first["seconds"] is None or second["seconds"] is None:
                continue
            delta = second["seconds"] - first["seconds"]
            if delta <= 0:
                continue
            chord = math.hypot(second["x"] - first["x"], second["y"] - first["y"])
            steps[ident].append({
                "frame": second["frame"], "prev": first["frame"], "dt": delta, "chord": chord,
                "norm": chord / delta, "commit": commit_frame,
                "src": second["src"], "prev_src": first["src"], "vx": first["vx"], "vy": first["vy"],
                "x": second["x"], "y": second["y"], "prev_x": first["x"], "prev_y": first["y"],
            })
    return steps


def cadence_flags(steps, baseline, teleport_factor=2.0):
    """#248b G2-b: over-speed steps that are not commit-adjacent."""
    flagged = []
    for ident, items in steps.items():
        cap = baseline.get(ident, 0.0)
        for step in items:
            if cap <= 0:
                continue
            if step["chord"] / step["dt"] <= teleport_factor * cap + 0.0001:
                continue
            if step["commit"] is not None and (
                    step["frame"] == step["commit"] or step["prev"] == step["commit"]):
                continue
            flagged.append(dict(step, id=ident, host_max=cap))
    return flagged


def local_speed(items, frame, window=4):
    speeds = []
    for step in items:
        if frame - window <= step["frame"] < frame and 0 < step["dt"] < 0.020:
            speeds.append(step["chord"] / step["dt"])
    return _median(speeds)


def step_cosine(dx, dy, vx, vy):
    left = math.hypot(dx, dy)
    right = math.hypot(vx, vy)
    if left <= 0 or right <= 0:
        return None
    return (dx * vx + dy * vy) / (left * right)


def burst_profile(flagged, steps, frames, radius_center):
    """Per flagged frame, the pre-registered D1-D6 measurements."""
    by_frame = defaultdict(list)
    for step in flagged:
        by_frame[step["frame"]].append(step)
    profiles = []
    for frame in sorted(by_frame):
        group = by_frame[frame]
        previous_ms = frames.get(frame - 1, {}).get("frameMs")
        current_ms = frames.get(frame, {}).get("frameMs")
        gc_prev = frames.get(frame - 1, {}).get("gc0")
        gc_cur = frames.get(frame, {}).get("gc0")
        speeds = []
        cosines = []
        implied = []
        src_deltas = Counter()
        predicted = []
        for step in group:
            items = steps[step["id"]]
            # commanded source velocity of the frame before the burst is the exact speed for
            # the implied-duration test; fall back to the quiet-frame median for script bullets.
            velocity_speed = math.hypot(step["vx"] or 0.0, step["vy"] or 0.0)
            speed = velocity_speed if velocity_speed > 1e-6 else local_speed(items, step["frame"])
            if speed:
                speeds.append(speed)
                implied.append(step["chord"] / speed)
                if previous_ms:
                    predicted.append(speed * previous_ms / 1000.0)
            delta = None
            if step["src"] is not None and step["prev_src"] is not None:
                delta = step["src"] - step["prev_src"]
            src_deltas[delta] += 1
            cosine = step_cosine(step["x"] - step["prev_x"], step["y"] - step["prev_y"],
                                 step["vx"], step["vy"])
            if cosine is not None:
                cosines.append(cosine)
        ratios = [step["chord"] / cap for step, cap in zip(group, predicted)] if predicted else []
        radius = None
        if radius_center:
            values = []
            for step in group:
                values.append(math.hypot(step["x"] - radius_center[0], step["y"] - radius_center[1]))
            if values:
                radius = {"p50": _median(values), "spread": max(values) - min(values)}
        # how many visible ids jumped relative to their own median step (burst scope)
        scope = 0
        considered = 0
        for ident, items in steps.items():
            chords = [item["chord"] for item in items]
            target = [item for item in items if item["frame"] == frame]
            if not target or len(chords) < 5:
                continue
            median = _median(chords)
            if not median:
                continue
            considered += 1
            if target[0]["chord"] > 3.0 * median:
                scope += 1
        profiles.append({
            "frame": frame,
            "ids": len({step["id"] for step in group}),
            "samples": len(group),
            "chord": {"min": min(step["chord"] for step in group),
                      "p50": _median([step["chord"] for step in group]),
                      "max": max(step["chord"] for step in group)},
            "prevFrameMs": previous_ms,
            "frameMs": current_ms,
            "gc0": {"prev": gc_prev, "cur": gc_cur, "incremented": gc_prev is not None and gc_cur is not None and gc_cur > gc_prev},
            "localSpeed": _median(speeds),
            "impliedSeconds": {"p50": _median(implied), "min": min(implied) if implied else None,
                               "max": max(implied) if implied else None},
            "impliedOverPrevFrameMs": (_median(implied) / (previous_ms / 1000.0)) if implied and previous_ms else None,
            "impliedOverCappedDelta": (_median(implied) / min(0.1, previous_ms / 1000.0)) if implied and previous_ms else None,
            "chordOverPredicted": {"p50": _median(ratios), "max": max(ratios) if ratios else None},
            "cosine": {"p50": _median(cosines), "min": min(cosines) if cosines else None},
            "sourceMillisDelta": {str(key): value for key, value in sorted(src_deltas.items())},
            "burstScope": {"idsOver3xOwnMedian": scope, "idsConsidered": considered},
            "radius": radius,
        })
    return profiles


def cumulative_conservation(stall, burst_frame, span=60):
    """Total displayed displacement over the window vs speed x wall seconds (no frame/60 mix)."""
    ratios = []
    for ident, rows in stall.items():
        visible = [row for row in rows if row["inRemote"] == 1]
        window = [row for row in visible if burst_frame - span <= row["frame"] <= burst_frame + span]
        if len(window) < 10:
            continue
        total = 0.0
        quiet = []
        for first, second in zip(window, window[1:]):
            if first["seconds"] is None or second["seconds"] is None:
                continue
            delta = second["seconds"] - first["seconds"]
            if delta <= 0:
                continue
            chord = math.hypot(second["x"] - first["x"], second["y"] - first["y"])
            total += chord
            if 0 < delta < 0.020:
                quiet.append(chord / delta)
        speed = _median(quiet)
        span_seconds = window[-1]["seconds"] - window[0]["seconds"]
        if speed and span_seconds > 0:
            ratios.append(total / (speed * span_seconds))
    return {"p50": _median(ratios), "min": min(ratios) if ratios else None,
            "max": max(ratios) if ratios else None, "ids": len(ratios)}


def verdict(profiles, conservation, args):
    """Pre-registered decision rule (#276).

    verdict vocabulary is limited to the ticket's three labels:
      snapshot-correction     : lateral step component, ring geometry break, or relocate evidence
      interpolation-threshold : a documented interpolation-side threshold branch fired
      undetermined            : neither candidate's signature is present
    mechanism names what the measurements show; it never claims a fix.
    """
    reasons = []
    if not profiles:
        return "undetermined", "unknown", ["no cadence-jump frame reproduced"]
    primary = max(profiles, key=lambda item: item["samples"])
    enough = primary["ids"] >= args.min_burst_ids and primary["chord"]["max"] > args.min_chord
    reasons.append("D1 burst ids=%d maxChord=%.4f -> %s" % (
        primary["ids"], primary["chord"]["max"], "pass" if enough else "fail"))
    envelope = primary["chordOverPredicted"]["p50"]
    envelope_ok = envelope is not None and envelope <= 2.0
    reasons.append("D2 chord/predicted p50=%s (<=2) -> %s" % (
        "n/a" if envelope is None else "%.3f" % envelope, "pass" if envelope_ok else "fail"))
    cosine = primary["cosine"]["p50"]
    direction_ok = cosine is not None and cosine >= 0.95
    reasons.append("D3 direction cos p50=%s (>=0.95) -> %s" % (
        "n/a" if cosine is None else "%.4f" % cosine, "pass" if direction_ok else "fail"))
    implied_ratio = primary["impliedOverPrevFrameMs"]
    capped_ratio = primary.get("impliedOverCappedDelta")
    time_ok = implied_ratio is not None and 0.8 <= implied_ratio <= 1.25
    capped_ok = capped_ratio is not None and 0.9 <= capped_ratio <= 1.1
    cons = None if conservation is None else conservation["p50"]
    conservation_ok = cons is not None and abs(cons - 1.0) <= 0.05
    reasons.append("D4 implied/prevFrameMs=%s in [0.8,1.25], implied/min(0.1,prevFrameMs)=%s in [0.9,1.1], conservation p50=%s (±0.05) -> %s" % (
        "n/a" if implied_ratio is None else "%.3f" % implied_ratio,
        "n/a" if capped_ratio is None else "%.3f" % capped_ratio,
        "n/a" if cons is None else "%.3f" % cons,
        "pass" if (time_ok and capped_ok and conservation_ok) else "fail"))
    no_new_sample = primary["sourceMillisDelta"].get("0", 0) == primary["samples"]
    reasons.append("D5 sourceMillis delta at burst frame=%s (0 means no new snapshot) -> %s" % (
        primary["sourceMillisDelta"], "no-new-sample" if no_new_sample else "new-sample"))
    radius = primary.get("radius")
    geometry_ok = None
    if radius is not None:
        geometry_ok = radius["spread"] <= 0.01
        reasons.append("D6 ring radius p50=%.4f spread=%.4f (<=0.01) -> %s" % (
            radius["p50"], radius["spread"], "pass" if geometry_ok else "fail"))
    else:
        reasons.append("D6 geometry n/a (no --center)")
    lateral = cosine is not None and cosine < 0.5
    geometry_break = radius is not None and radius["spread"] > 0.01
    if lateral or geometry_break:
        return "snapshot-correction", "snapshot-rebaseline", reasons
    engine_signature = (enough and envelope_ok and direction_ok and time_ok and capped_ok
                        and conservation_ok)
    if engine_signature:
        reasons.append("mechanism: step = commanded velocity x min(0.1 s, previous frame delta); "
                       "no lateral component, geometry and cumulative displacement conserved")
        return "undetermined", "engine-delta-single-step", reasons
    return "undetermined", "unknown", reasons


def run_analysis(run_dir, args, quiet=False):
    host_dir = os.path.join(run_dir, args.host)
    client_dir = os.path.join(run_dir, args.client)
    client_stall = load_stall(client_dir)
    if client_stall is None:
        raise SystemExit("client stall-probe.csv not found under " + client_dir)
    host_stall = load_stall(host_dir) or {}
    frames = load_frames(client_dir) or load_frames(host_dir)
    events = load_events(client_dir)
    commit = load_commit(client_dir)
    baseline = host_max_norm(host_stall)
    steps = client_steps(client_stall, commit, events)
    flagged = cadence_flags(steps, baseline, args.teleport_factor)
    center = None
    if args.center:
        parts = [part for part in args.center.replace(";", ",").split(",") if part.strip()]
        if len(parts) == 2:
            center = (float(parts[0]), float(parts[1]))
    profiles = burst_profile(flagged, steps, frames, center)
    conservation = cumulative_conservation(client_stall, profiles[0]["frame"], args.window) if profiles else None
    gc_events = []
    previous = None
    for frame in sorted(frames):
        entry = frames[frame]
        if previous is not None and entry["gc0"] is not None and previous["gc0"] is not None and entry["gc0"] > previous["gc0"]:
            gc_events.append({"frame": frame, "frameMs": entry["frameMs"], "gc0": [previous["gc0"], entry["gc0"]]})
        previous = entry
    long_frames = [{"frame": frame, "frameMs": frames[frame]["frameMs"], "gc0": frames[frame]["gc0"]}
                   for frame in sorted(frames) if (frames[frame]["frameMs"] or 0) > args.max_frame_ms]
    value, mechanism, reasons = verdict(profiles, conservation, args)
    report = {
        "schema": 1,
        "tool": "analyze_correction_burst.py",
        "issue": 276,
        "mode": "report-only",
        "run": run_dir,
        "roles": {"host": args.host, "client": args.client},
        "inputs": {
            "clientStall": os.path.join(client_dir, "stall-probe.csv"),
            "hostStall": os.path.join(host_dir, "stall-probe.csv") if host_stall else None,
            "clientFrames": os.path.join(client_dir, "projectile-case-frames.tsv") if frames else None,
            "commitTable": commit is not None,
            "eventTable": bool(events),
        },
        "thresholds": {
            "teleportFactor": args.teleport_factor,
            "maxFrameMs": args.max_frame_ms,
            "minBurstIds": args.min_burst_ids,
            "minChord": args.min_chord,
            "window": args.window,
            "center": center,
        },
        "cadenceJump": {
            "ids": len({step["id"] for step in flagged}),
            "samples": len(flagged),
            "frames": sorted({step["frame"] for step in flagged}),
            "maxChord": max((step["chord"] for step in flagged), default=None),
        },
        "longFrames": long_frames,
        "gcEvents": gc_events,
        "bursts": profiles,
        "conservation": conservation,
        "verdict": value,
        "mechanism": mechanism,
        "reasons": reasons,
        "boundaries": [
            "post-hoc offline read of an existing run; not a pre-registered native run",
            "report only; never a product PASS/FAIL and never a fix claim",
            "cadence classification inherits #248b G2-b thresholds (2x host max normalized speed)",
            "verdict vocabulary is the #276 ticket set; mechanism is measured, never a fix claim",
        ],
    }
    out_path = args.out or os.path.join(run_dir, "correction-burst-report.json")
    with open(out_path, "w", encoding="utf-8") as handle:
        json.dump(report, handle, ensure_ascii=False, indent=1)
    if not quiet:
        print("CORRECTION-BURST verdict=%s mechanism=%s frames=%s ids=%d maxChord=%s longFrames=%d gcEvents=%d out=%s" % (
            value, mechanism, report["cadenceJump"]["frames"], report["cadenceJump"]["ids"],
            "n/a" if report["cadenceJump"]["maxChord"] is None else "%.4f" % report["cadenceJump"]["maxChord"],
            len(long_frames), len(gc_events), out_path))
    return report


def _write_synthetic(directory, rows):
    os.makedirs(directory, exist_ok=True)
    path = os.path.join(directory, "stall-probe.csv")
    with open(path, "w", newline="", encoding="utf-8") as handle:
        writer = csv.writer(handle)
        writer.writerow(STALL_COLUMNS)
        writer.writerows(rows)
    frames = os.path.join(directory, "projectile-case-frames.tsv")
    with open(frames, "w", newline="", encoding="utf-8") as handle:
        handle.write("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick\tstartPhase\tendPhase\tstartGc0\n")
        frame = 0
        second = 0.0
        for index in range(240):
            delta_ms = 100.0 if index == 120 else 16.0
            if index == 121:
                delta_ms = 16.0
            second += delta_ms / 1000.0
            handle.write("%.4f\t2\t%.4f\t48\t%d\t%d\t0\t0\t2\t2\t%d\n" % (
                second, delta_ms, 1 if index >= 120 else 0, index + 1000, index + 1000))
            frame = index + 1000


def _synthetic_rows(mode):
    rows = []
    speed = 1.4
    for ident in range(1, 49):
        x = 100.0 + ident * 0.1
        for index in range(240):
            frame = 1000 + index
            delta = 0.1 if index == 120 else 0.016
            if mode == "catchup":
                if index == 121:
                    step = speed * 0.100
                else:
                    step = speed * 0.016
                y = 20.0 + index * 0.0
                x += step
                source = int((index // 4) * 64)
            elif mode == "snapshot":
                step = speed * 0.016
                x += step
                if index == 121:
                    y = 20.0 + 0.5
                else:
                    y = 20.0
                source = int((index // 4) * 64) if index != 121 else int((index // 4) * 64) + 64
            else:
                x += speed * 0.016
                y = 20.0
                source = int((index // 4) * 64)
            rows.append(["B", "%.3f" % (index * 0.016), frame, "%.3f" % (index * 0.016), "1.0", 0,
                         ident, 1, 3, source, "%.4f" % x, "%.4f" % y, "%.4f" % speed, "0.0000",
                         1, 1, 1, 0, 1, 0, 0, 0])
    return rows


def _synthetic_host():
    rows = []
    speed = 1.4
    for ident in range(1, 49):
        x = 100.0 + ident * 0.1
        for index in range(240):
            frame = 2000 + index
            x += speed * 0.016
            rows.append(["A", "%.3f" % (index * 0.016), frame, "%.3f" % (index * 0.016), "1.0", 0,
                         ident, 1, 3, int((index // 4) * 64), "%.4f" % x, "20.0000", "%.4f" % speed,
                         "0.0000", 1, 1, 1, 1, 0, 0, 0, 0])
    return rows


def self_test():
    root = tempfile.mkdtemp(prefix="etgm-correction-selftest-")
    try:
        for mode in ("catchup", "snapshot"):
            run_dir = os.path.join(root, mode)
            _write_synthetic(os.path.join(run_dir, "B"), _synthetic_rows(mode))
            _write_synthetic(os.path.join(run_dir, "A"), _synthetic_host())
            args = argparse.Namespace(host="A", client="B", teleport_factor=2.0, max_frame_ms=40.0,
                                      min_burst_ids=10, min_chord=0.05, window=60, center=None,
                                      out=None)
            report = run_analysis(run_dir, args, quiet=True)
            if mode == "catchup":
                assert report["verdict"] == "undetermined", report["verdict"]
                assert report["mechanism"] == "engine-delta-single-step", report["mechanism"]
            else:
                assert report["verdict"] == "snapshot-correction", report["verdict"]
                assert report["mechanism"] == "snapshot-rebaseline", report["mechanism"]
        print("CORRECTION-BURST-SELFTEST PASS catchup+snapshot")
        return 0
    except AssertionError as error:
        print("CORRECTION-BURST-SELFTEST FAIL " + str(error))
        return 1
    finally:
        shutil.rmtree(root, ignore_errors=True)


def main(argv):
    parser = argparse.ArgumentParser(description="Analyze a client correction burst in existing stall-probe CSVs (report only).")
    parser.add_argument("--run", help="native run directory containing per-role sub-directories")
    parser.add_argument("--host", default="A")
    parser.add_argument("--client", default="B")
    parser.add_argument("--out", help="report path (default: <run>/correction-burst-report.json)")
    parser.add_argument("--teleport-factor", type=float, default=2.0)
    parser.add_argument("--max-frame-ms", type=float, default=40.0)
    parser.add_argument("--min-burst-ids", type=int, default=10)
    parser.add_argument("--min-chord", type=float, default=0.05)
    parser.add_argument("--window", type=int, default=60)
    parser.add_argument("--center", help="ring center 'x,y' for the D6 geometry check")
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--quiet", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.run:
        parser.error("--run is required unless --self-test")
    run_analysis(os.path.abspath(args.run), args, args.quiet)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))