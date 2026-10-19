#!/usr/bin/env python3
"""#238 GunNut_Chain chain-spin two-peer frame analysis.

Frozen measurement rule (v1, set before the first native run and never changed after seeing a result):

  PRIMARY source  = frame-times.tsv as written by the probe in instance mode (RealPlayProbe.cs:258
                    only suppresses it for a projectile CASE launch, not for a projectile INSTANCE
                    launch).  Both peers write one full lightweight table with
                    seconds/deltaMs/frame/loading/wallClock/clockText/gc0/gc1/gc2/heapBytes.
  PHASES          = four windows, each frame interval assigned by its TERMINATING sample time
                    (frame-times.tsv "seconds" is the realtimeSinceStartup of the sample that closes
                    the interval):
                      1. prep_load        run start .. before the first attack start
                      2. first_attack     first attack's own [startSeconds, endSeconds]
                      3. repeat_attacks   attacks 2..N windows (pooled; per-attack rows are auxiliary)
                      4. tail             after the last attack end .. end of the table
                    Rows that close between two attacks (gaps) are reported separately as
                    "between_attacks" (auxiliary, never merged into a frozen window), so no row is
                    silently lost and no percentile is stitched across a phase.
  GC-RELATED      = in the primary table, a frame whose adjacent (previous sample -> this sample)
                    gc0 OR gc1 OR gc2 collection count increased.  The three columns are reported
                    separately and also as a union; a heapBytes increase is published as a cross fact.
  CROSS source    = the driver-written chaingunner-frames.tsv (seconds relative to phase2 start,
                    phase/frameMs/worldProjectiles/gc0/frame/startTick/endTick/...), used only for
                    attack-window in/out, worldProjectiles/phase comparison and a frame-boundary
                    consistency spot check against the primary table.  It is NEVER mixed into the
                    primary percentile series.
  THIRD source    = the recorder FRAME-SPIKE lines in realplay.log; never used for a percentile or
                    a frame boundary here.
"""

from __future__ import annotations

import argparse
import json
import math
import os
import hashlib
import sys

PHASE_RULE_VERSION = "238-chain-gunner-v1"
PRIMARY_SOURCE = "frame-times.tsv"
CROSS_TABLE_DEFAULT = "chaingunner-frames.tsv"
EVIDENCE_NAME = "projectile-instance.json"

FROZEN_RULE_TEXT = (
    "primary=frame-times.tsv (instance mode writes it; two peers, full table, gc0/gc1/gc2); "
    "phase by terminating sample time into prep_load/first_attack/repeat_attacks/tail, "
    "between-attack rows auxiliary; gc-related = adjacent gc0 or gc1 or gc2 increase, three columns "
    "reported separately; cross=driver chaingunner-frames.tsv only, never mixed into percentiles; "
    "recorder FRAME-SPIKE third cross source only."
)


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def percentile_nearest_rank(sorted_values, p):
    n = len(sorted_values)
    if n == 0:
        return 0.0
    idx = min(n - 1, int(math.ceil(n * p)) - 1)
    return sorted_values[idx]


def as_float(value):
    if value is None or value == "":
        return None
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def as_int(value):
    if value is None or value == "":
        return None
    try:
        return int(float(value))
    except (TypeError, ValueError):
        return None


def read_tsv(path):
    with open(path, "r", encoding="utf-8", newline="") as f:
        lines = [line.rstrip("\r\n") for line in f]
    if not lines:
        return [], []
    header = lines[0].split("\t")
    rows = []
    for line in lines[1:]:
        if line == "":
            continue
        parts = line.split("\t")
        if len(parts) < len(header):
            parts = parts + [""] * (len(header) - len(parts))
        rows.append(dict(zip(header, parts)))
    return header, rows


def load_frame_times(peer_dir):
    path = os.path.join(peer_dir, PRIMARY_SOURCE)
    if not os.path.isfile(path):
        return None, "missing primary frame table: " + path
    header, raw_rows = read_tsv(path)
    needed = ["seconds", "deltaMs", "frame", "gc0"]
    missing = [name for name in needed if name not in header]
    if missing:
        return None, "primary frame table misses column(s) " + ",".join(missing) + ": " + path
    rows = []
    previous = None
    for index, raw in enumerate(raw_rows):
        row = {
            "index": index,
            "seconds": as_float(raw.get("seconds")),
            "deltaMs": as_float(raw.get("deltaMs")),
            "frame": as_int(raw.get("frame")),
            "loading": raw.get("loading"),
            "gc0": as_int(raw.get("gc0")),
            "gc1": as_int(raw.get("gc1")),
            "gc2": as_int(raw.get("gc2")),
            "heapBytes": as_int(raw.get("heapBytes")),
            "heapSizeBytes": as_int(raw.get("heapSizeBytes")),
        }
        if row["seconds"] is None or row["deltaMs"] is None:
            raise SystemExit("frame-times.tsv row %d has no seconds/deltaMs: %s" % (index + 1, path))
        row["gc0Delta"] = None if previous is None or row["gc0"] is None or previous["gc0"] is None else row["gc0"] - previous["gc0"]
        row["gc1Delta"] = None if previous is None or row["gc1"] is None or previous["gc1"] is None else row["gc1"] - previous["gc1"]
        row["gc2Delta"] = None if previous is None or row["gc2"] is None or previous["gc2"] is None else row["gc2"] - previous["gc2"]
        row["heapDelta"] = None if previous is None or row["heapBytes"] is None or previous["heapBytes"] is None else row["heapBytes"] - previous["heapBytes"]
        rows.append(row)
        previous = row
    return {"path": path, "header": header, "rows": rows,
            "hasGc1": "gc1" in header, "hasGc2": "gc2" in header,
            "hasHeapBytes": "heapBytes" in header}, None


def attack_windows(evidence, role):
    attacks = evidence.get("attacks")
    if not isinstance(attacks, list) or not attacks:
        raise SystemExit("peer %s evidence has no 'attacks' array (expected attacks[].startSeconds/endSeconds)" % role)
    windows = []
    for index, attack in enumerate(attacks):
        if not isinstance(attack, dict):
            raise SystemExit("peer %s attacks[%d] is not an object" % (role, index))
        start = attack.get("startSeconds")
        end = attack.get("endSeconds")
        if start is None or end is None:
            raise SystemExit("peer %s attacks[%d] misses startSeconds/endSeconds: %r" % (role, index, attack))
        start = float(start)
        end = float(end)
        if end < start:
            raise SystemExit("peer %s attacks[%d] ends before it starts (%.6f < %.6f)" % (role, index, end, start))
        if windows and start < windows[-1]["endSeconds"] - 0.001:
            raise SystemExit("peer %s attacks[%d] starts before attack %d ended; the frozen windows must not overlap"
                             % (role, index, index - 1))
        windows.append({"ordinal": attack.get("ordinal"), "startSeconds": start, "endSeconds": end,
                        "startTick": attack.get("startTick"), "endTick": attack.get("endTick"),
                        "worldIds": attack.get("worldIds")})
    return windows


def classify(seconds, windows):
    first = windows[0]
    if seconds < first["startSeconds"]:
        return "prep_load", None
    if first["startSeconds"] <= seconds <= first["endSeconds"]:
        return "first_attack", 1
    for window in windows[1:]:
        if window["startSeconds"] <= seconds <= window["endSeconds"]:
            return "repeat_attacks", window["ordinal"] if window["ordinal"] is not None else None
    if seconds > windows[-1]["endSeconds"]:
        return "tail", None
    return "between_attacks", None


def window_stats(rows):
    values = sorted(row["deltaMs"] for row in rows)
    gc0 = sum(1 for row in rows if (row.get("gc0Delta") or 0) > 0)
    gc1 = sum(1 for row in rows if (row.get("gc1Delta") or 0) > 0)
    gc2 = sum(1 for row in rows if (row.get("gc2Delta") or 0) > 0)
    gc_any = sum(1 for row in rows if (row.get("gc0Delta") or 0) > 0 or (row.get("gc1Delta") or 0) > 0 or (row.get("gc2Delta") or 0) > 0)
    heap_deltas = [row.get("heapDelta") for row in rows if row.get("heapDelta") is not None]
    return {
        "frames": len(rows),
        "secondsSpan": round((rows[-1]["seconds"] - rows[0]["seconds"]), 4) if rows else 0.0,
        "p50Ms": round(percentile_nearest_rank(values, 0.50), 3),
        "p95Ms": round(percentile_nearest_rank(values, 0.95), 3),
        "p99Ms": round(percentile_nearest_rank(values, 0.99), 3),
        "maximumMs": round(values[-1], 3) if values else 0.0,
        "framesOver50": sum(1 for v in values if v > 50.0),
        "framesOver100": sum(1 for v in values if v > 100.0),
        "framesOver250": sum(1 for v in values if v > 250.0),
        "gc0Frames": gc0, "gc1Frames": gc1, "gc2Frames": gc2, "gcAnyFrames": gc_any,
        "maxHeapDeltaBytes": max(heap_deltas) if heap_deltas else 0,
        "garbageCollectionRelatedFrames": gc_any,
    }


def analyse_peer(peer, peer_dir, threshold_ms):
    frame_data, error = load_frame_times(peer_dir)
    if frame_data is None:
        raise SystemExit(error)
    evidence_path = os.path.join(peer_dir, EVIDENCE_NAME)
    if not os.path.isfile(evidence_path):
        raise SystemExit("missing evidence: " + evidence_path)
    with open(evidence_path, "r", encoding="utf-8") as f:
        evidence = json.load(f)
    role = evidence.get("role") or peer
    instance_id = evidence.get("instanceId")
    issue = evidence.get("issue")
    measurement = evidence.get("measurement")
    windows = attack_windows(evidence, role)
    rows = frame_data["rows"]
    labelled = []
    for row in rows:
        phase, ordinal = classify(row["seconds"], windows)
        row["phase"] = phase
        row["attackOrdinal"] = ordinal
        labelled.append(row)
    groups = {"prep_load": [], "first_attack": [], "repeat_attacks": [], "tail": [], "between_attacks": []}
    for row in labelled:
        groups[row["phase"]].append(row)
    per_attack = []
    for window in windows:
        members = [row for row in labelled if row["attackOrdinal"] == window["ordinal"]
                   and window["startSeconds"] <= row["seconds"] <= window["endSeconds"]]
        row = {"ordinal": window["ordinal"], "startSeconds": round(window["startSeconds"], 4),
               "endSeconds": round(window["endSeconds"], 4)}
        row.update(window_stats(members))
        per_attack.append(row)
    long_frames = []
    for row in labelled:
        if row["deltaMs"] > threshold_ms:
            long_frames.append({
                "seconds": round(row["seconds"], 4), "frame": row["frame"], "deltaMs": round(row["deltaMs"], 3),
                "phase": row["phase"], "attackOrdinal": row["attackOrdinal"],
                "gc0Delta": row["gc0Delta"], "gc1Delta": row["gc1Delta"], "gc2Delta": row["gc2Delta"],
                "heapDelta": row["heapDelta"], "loading": row["loading"],
            })
    cross = cross_table(peer_dir, evidence, windows, labelled)
    observer = create_observer(peer_dir, labelled, long_frames, evidence)
    return {
        "peer": peer, "role": role, "instanceId": instance_id, "issue": issue,
        "measurement": measurement,
        "attacksCompleted": evidence.get("attacksCompleted"),
        "attacksSeen": len(windows),
        "attackWindows": [{"ordinal": w["ordinal"], "startSeconds": round(w["startSeconds"], 4),
                          "endSeconds": round(w["endSeconds"], 4)} for w in windows],
        "phase2StartSeconds": evidence.get("phase2StartSeconds"),
        "frameTable": evidence.get("frameTable"),
        "frameRowsEvidence": evidence.get("frameRows"),
        "frameDropsEvidence": evidence.get("frameDrops"),
        "fixtureHealthMaximum": evidence.get("fixtureHealthMaximum"),
        "fixtureHealthAdjusted": evidence.get("fixtureHealthAdjusted"),
        "fixtureHealthRestored": evidence.get("fixtureHealthRestored"),
        "primary": {
            "path": frame_data["path"],
            "sha256": sha256_file(frame_data["path"]),
            "rows": len(rows),
            "hasGc1": frame_data["hasGc1"], "hasGc2": frame_data["hasGc2"],
            "wholeRun": window_stats(rows),
            "windows": {name: window_stats(members) for name, members in groups.items()},
            "perAttack": per_attack,
        },
        "evidencePath": evidence_path,
        "evidenceSha256": sha256_file(evidence_path),
        "longFrames": long_frames,
        "cross": cross,
        "createObserver": observer,
    }


def cross_table(peer_dir, evidence, windows, labelled):
    name = evidence.get("frameTable") or CROSS_TABLE_DEFAULT
    path = os.path.join(peer_dir, name)
    result = {"path": path, "available": False}
    if not os.path.isfile(path):
        result["reason"] = "driver cross table missing"
        return result
    header, raw_rows = read_tsv(path)
    result["sha256"] = sha256_file(path)
    result["rows"] = len(raw_rows)
    result["header"] = header
    result["frameRowsEvidence"] = evidence.get("frameRows")
    result["frameDropsEvidence"] = evidence.get("frameDrops")
    phase_counts = {}
    for raw in raw_rows:
        phase_counts[raw.get("phase", "?")] = phase_counts.get(raw.get("phase", "?"), 0) + 1
    result["phaseCounts"] = phase_counts
    base = evidence.get("phase2StartSeconds")
    if base is None:
        result["reason"] = "evidence has no phase2StartSeconds; cross table cannot be joined by time"
        return result
    base = float(base)
    primary_by_frame = {}
    for row in labelled:
        primary_by_frame[row["frame"]] = row
    matched = 0
    max_ms_diff = 0.0
    over_tolerance = 0
    frame_mismatch = 0
    for raw in raw_rows:
        relative = as_float(raw.get("seconds"))
        frame = as_int(raw.get("frame"))
        delta = as_float(raw.get("frameMs"))
        if relative is None or frame is None or delta is None:
            continue
        absolute = base + relative
        row = primary_by_frame.get(frame)
        if row is None:
            continue
        if abs(row["seconds"] - absolute) > 0.05:
            continue
        matched += 1
        diff = abs(row["deltaMs"] - delta)
        max_ms_diff = max(max_ms_diff, diff)
        if diff > 0.25:
            over_tolerance += 1
    result.update({"available": True, "phase2StartSeconds": round(base, 4),
                   "matchedFrames": matched, "maxAbsMsDiff": round(max_ms_diff, 4),
                   "framesOverTolerance": over_tolerance,
                   "frameNumberMismatch": frame_mismatch})
    cross_values = [as_float(raw.get("frameMs")) for raw in raw_rows]
    cross_values = sorted(v for v in cross_values if v is not None)
    result["crossTableStats"] = {
        "frames": len(cross_values),
        "p50Ms": round(percentile_nearest_rank(cross_values, 0.50), 3),
        "p95Ms": round(percentile_nearest_rank(cross_values, 0.95), 3),
        "p99Ms": round(percentile_nearest_rank(cross_values, 0.99), 3),
        "maximumMs": round(cross_values[-1], 3) if cross_values else 0.0,
        "framesOver100": sum(1 for v in cross_values if v > 100.0),
        "note": "cross source only; never merged into the primary percentile series",
    }
    return result


def create_observer(peer_dir, labelled, long_frames, evidence):
    """Auxiliary #238 receive/create/defer observer tables (fixture overhead, read-only Harmony).

    The per-frame table is joined to the primary table by Time.frameCount only; its aggregate is a
    cross source and is never merged into a primary percentile series.
    """
    frame_table = "chaingunner-create-frames.tsv"
    event_table = "chaingunner-create-events.tsv"
    frames_path = os.path.join(peer_dir, frame_table)
    events_path = os.path.join(peer_dir, event_table)
    result = {"available": False, "frameTable": frame_table, "eventTable": event_table,
              "note": "fixture-side observer aggregates; auxiliary cross source, never a primary percentile",
              "boundary": "frame column deferred = FrameWorkGovernor.NoteCreateDeferred(projectile) budget denials only; "
                          "event stage replica_deferred = CreateRemoteProjectile false return for any reason "
                          "(template/registry/half-created) and is not comparable with the frame column; "
                          "created + deferred + createReturnedFalse <= createCallCount; received counts ids carried by "
                          "received snapshot packets before product-side tombstone/validation, so received-uncreated is "
                          "not by itself a drop; events[].attack is -1 on rows the driver could not attribute (client "
                          "peer sets no attack ordinal), use the frozen frame windows instead; exact closure is "
                          "created + createReturnedFalse == createCallCount and deferred <= createReturnedFalse, hence "
                          "created + deferred <= createCallCount; never add created+deferred+createReturnedFalse (one "
                          "budget-denied call increments both deferred and createReturnedFalse)"}
    reported = {}
    for key in ("createObserverInstalled", "createObserverDeferCountAvailable", "createObserverFrameRows",
                "createObserverEventRows", "createObserverFrameDrops", "createObserverEventDrops",
                "createObserverFailure", "createObserverStatus", "createObserverOverhead"):
        if isinstance(evidence, dict) and key in evidence:
            reported[key] = evidence[key]
    result["evidence"] = reported
    if reported.get("createObserverInstalled") is not True:
        result["reason"] = ("observer not installed per evidence (installed=%r failure=%r)"
                            % (reported.get("createObserverInstalled"), reported.get("createObserverFailure")))
        return result
    if not os.path.isfile(frames_path):
        result["reason"] = "observer frame table missing: " + frames_path
        return result
    header, raw_rows = read_tsv(frames_path)
    needed = ["frame", "deltaMs", "received", "created", "deferred", "pending", "liveRemote",
              "createCallCount", "createElapsedMsSum", "createElapsedMsMax"]
    missing = [name for name in needed if name not in header]
    if missing:
        result["reason"] = "observer frame table misses column(s) " + ",".join(missing)
        return result
    has_returned_false = "createReturnedFalse" in header
    frame_phase = {row["frame"]: (row["phase"], row["attackOrdinal"]) for row in labelled}
    window_names = ["prep_load", "first_attack", "repeat_attacks", "tail", "between_attacks"]
    windows = {name: {"frames": 0, "received": 0, "created": 0, "deferred": 0,
                      "createReturnedFalse": 0, "createCallCount": 0, "createElapsedMsSum": 0.0,
                      "createElapsedMsMax": 0.0, "framesWithCreate": 0, "maxPending": 0, "maxLiveRemote": 0}
               for name in window_names}
    frame_index = {}
    unjoined = 0
    for raw in raw_rows:
        frame = as_int(raw.get("frame"))
        if frame is None:
            continue
        delta = as_float(raw.get("deltaMs")) or 0.0
        received = as_int(raw.get("received")) or 0
        created = as_int(raw.get("created")) or 0
        deferred = as_int(raw.get("deferred")) or 0
        returned_false = as_int(raw.get("createReturnedFalse")) or 0
        pending = as_int(raw.get("pending"))
        live_remote = as_int(raw.get("liveRemote"))
        calls = as_int(raw.get("createCallCount")) or 0
        elapsed_sum = as_float(raw.get("createElapsedMsSum")) or 0.0
        elapsed_max = as_float(raw.get("createElapsedMsMax")) or 0.0
        frame_index[frame] = {"deltaMs": round(delta, 3), "received": received, "created": created,
                              "deferred": deferred, "createReturnedFalse": returned_false,
                              "pending": pending, "liveRemote": live_remote,
                              "createCallCount": calls, "createElapsedMsSum": round(elapsed_sum, 5),
                              "createElapsedMsMax": round(elapsed_max, 5)}
        phase = frame_phase.get(frame)
        if phase is None:
            unjoined += 1
            continue
        bucket = windows[phase[0]]
        bucket["frames"] += 1
        bucket["received"] += received
        bucket["created"] += created
        bucket["deferred"] += deferred
        bucket["createReturnedFalse"] += returned_false
        bucket["createCallCount"] += calls
        bucket["createElapsedMsSum"] += elapsed_sum
        bucket["createElapsedMsMax"] = max(bucket["createElapsedMsMax"], elapsed_max)
        if calls > 0:
            bucket["framesWithCreate"] += 1
        if pending is not None:
            bucket["maxPending"] = max(bucket["maxPending"], pending)
        if live_remote is not None:
            bucket["maxLiveRemote"] = max(bucket["maxLiveRemote"], live_remote)
    for name in windows:
        windows[name]["createElapsedMsSum"] = round(windows[name]["createElapsedMsSum"], 5)
        windows[name]["createElapsedMsMax"] = round(windows[name]["createElapsedMsMax"], 5)
    result.update({"available": True, "path": frames_path, "sha256": sha256_file(frames_path),
                   "rows": len(raw_rows), "unjoinedFrames": unjoined, "windows": windows,
                   "hasCreateReturnedFalseColumn": has_returned_false})
    reported_rows = reported.get("createObserverFrameRows")
    reported_drops = reported.get("createObserverFrameDrops")
    result["crossCheck"] = {
        "frameRowsReported": reported_rows, "frameRowsRead": len(raw_rows),
        "frameRowsMatch": (reported_rows == len(raw_rows)) if isinstance(reported_rows, int) else None,
        "frameDropsReported": reported_drops,
        "frameDropsZero": (reported_drops == 0) if isinstance(reported_drops, int) else None,
    }
    for row in long_frames:
        data = frame_index.get(row["frame"])
        if data is not None:
            row["create"] = data
    result["events"] = {"available": False, "path": events_path}
    if os.path.isfile(events_path):
        event_header, event_rows = read_tsv(events_path)
        by_stage = {}
        by_stage_window = {}
        by_stage_attributed = {}
        attacks = set()
        attributed = 0
        unattributed = 0
        for raw in event_rows:
            stage = raw.get("stage", "?")
            by_stage[stage] = by_stage.get(stage, 0) + 1
            frame = as_int(raw.get("frame"))
            phase = frame_phase.get(frame)
            window = phase[0] if phase is not None else "unjoined"
            key = stage + "@" + window
            by_stage_window[key] = by_stage_window.get(key, 0) + 1
            attack = as_int(raw.get("attack"))
            if attack is not None and attack >= 1:
                attacks.add(attack)
                attributed += 1
                by_stage_attributed[stage] = by_stage_attributed.get(stage, 0) + 1
            else:
                unattributed += 1
        reported_event_rows = reported.get("createObserverEventRows")
        reported_event_drops = reported.get("createObserverEventDrops")
        result["events"] = {"available": True, "path": events_path, "sha256": sha256_file(events_path),
                            "rows": len(event_rows), "byStage": by_stage,
                            "byStageAndWindow": by_stage_window, "attacks": sorted(attacks),
                            "attributedRows": attributed, "unattributedRows": unattributed,
                            "byStageAttributed": by_stage_attributed,
                            "crossCheck": {
                                "eventRowsReported": reported_event_rows,
                                "eventRowsMatch": (reported_event_rows == len(event_rows)) if isinstance(reported_event_rows, int) else None,
                                "eventDropsReported": reported_event_drops,
                                "eventDropsZero": (reported_event_drops == 0) if isinstance(reported_event_drops, int) else None}}
    else:
        result["events"] = {"available": False, "path": events_path,
                            "crossCheck": {"eventRowsReported": reported.get("createObserverEventRows"),
                                           "eventDropsReported": reported.get("createObserverEventDrops")}}
    return result


def render_text(report):
    lines = []
    lines.append("#238 GunNut_Chain chain-spin frame analysis (phase rule %s)" % PHASE_RULE_VERSION)
    lines.append("primary=%s  cross=%s" % (PRIMARY_SOURCE, CROSS_TABLE_DEFAULT))
    for peer in report["peers"]:
        primary = peer["primary"]
        lines.append("")
        lines.append("## peer %s role=%s instance=%s attacksCompleted=%s attacksSeen=%s evidenceRows=%s frameRows=%s frameDrops=%s"
                     % (peer["peer"], peer["role"], peer["instanceId"], peer["attacksCompleted"],
                        peer["attacksSeen"], primary["rows"], peer["frameRowsEvidence"], peer["frameDropsEvidence"]))
        head = "%-15s %6s %8s %8s %8s %8s %6s %6s %6s %6s %6s %6s" % (
            "phase", "frames", "p50", "p95", "p99", "max", ">50", ">100", ">250", "gc0", "gc1", "gc2")
        lines.append(head)
        for name in ["prep_load", "first_attack", "repeat_attacks", "tail", "between_attacks", "whole_run"]:
            stats = primary["wholeRun"] if name == "whole_run" else primary["windows"][name]
            lines.append("%-15s %6d %8.3f %8.3f %8.3f %8.3f %6d %6d %6d %6d %6d %6d" % (
                name, stats["frames"], stats["p50Ms"], stats["p95Ms"], stats["p99Ms"], stats["maximumMs"],
                stats["framesOver50"], stats["framesOver100"], stats["framesOver250"],
                stats["gc0Frames"], stats["gc1Frames"], stats["gc2Frames"]))
        cross = peer["cross"]
        if cross.get("available"):
            lines.append("cross table: rows=%s phaseCounts=%s matched=%d maxAbsMsDiff=%.4f overTolerance=%d"
                         % (cross["rows"], cross["phaseCounts"], cross["matchedFrames"],
                            cross["maxAbsMsDiff"], cross["framesOverTolerance"]))
        else:
            lines.append("cross table: unavailable (%s)" % cross.get("reason"))
        observer = peer.get("createObserver") or {}
        if observer.get("available"):
            check = observer.get("crossCheck") or {}
            lines.append("create observer frames=%d unjoined=%d columns=%s rowsMatch=%s dropsZero=%s"
                         % (observer["rows"], observer["unjoinedFrames"],
                            "12" if observer.get("hasCreateReturnedFalseColumn") else "11",
                            check.get("frameRowsMatch"), check.get("frameDropsZero")))
            lines.append("%-15s %6s %6s %6s %6s %8s %6s %8s" % (
                "observer", "frames", "recv", "created", "defer", "calls", "withC", "maxCreateMs"))
            for name in ["prep_load", "first_attack", "repeat_attacks", "tail", "between_attacks"]:
                window = observer["windows"][name]
                lines.append("%-15s %6d %6d %6d %6d %8d %6d %8.3f" % (
                    name, window["frames"], window["received"], window["created"], window["deferred"],
                    window["createCallCount"], window["framesWithCreate"], window["createElapsedMsMax"]))
            events = observer.get("events") or {}
            if events.get("available"):
                lines.append("observer events: rows=%d byStage=%s" % (events["rows"], events["byStage"]))
        else:
            lines.append("create observer: unavailable (%s)" % observer.get("reason"))
        long_frames = peer["longFrames"]
        lines.append("long frames >%sms: %d" % (report["thresholdMs"], len(long_frames)))
        for row in long_frames:
            lines.append("  t=%.4f frame=%s ms=%.3f phase=%s attack=%s gc0=%s gc1=%s gc2=%s"
                         % (row["seconds"], row["frame"], row["deltaMs"], row["phase"], row["attackOrdinal"],
                            row["gc0Delta"], row["gc1Delta"], row["gc2Delta"]))
    return "\n".join(lines) + "\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description="Analyse the #238 chain-gunner two-peer frame tables.")
    parser.add_argument("--run", required=True, help="native run directory containing A/ and B/")
    parser.add_argument("--peers", default="A,B", help="comma separated peer directories (default A,B)")
    parser.add_argument("--out", default=None, help="output directory (default: the run directory)")
    parser.add_argument("--threshold-ms", type=float, default=100.0, help="long-frame threshold (default 100 ms)")
    args = parser.parse_args(argv)
    run_dir = os.path.abspath(args.run)
    if not os.path.isdir(run_dir):
        raise SystemExit("run directory not found: " + run_dir)
    peers = [peer.strip() for peer in args.peers.split(",") if peer.strip()]
    out_dir = os.path.abspath(args.out) if args.out else run_dir
    report = {
        "schema": 1,
        "issue": 238,
        "phaseRuleVersion": PHASE_RULE_VERSION,
        "frozenPhaseRule": FROZEN_RULE_TEXT,
        "primarySource": PRIMARY_SOURCE,
        "crossSource": CROSS_TABLE_DEFAULT,
        "thresholdMs": args.threshold_ms,
        "run": run_dir,
        "peers": [],
        "uncovered": [
            "recorder FRAME-SPIKE lines are a third cross source and are not parsed here",
            "rows closing between two attacks are auxiliary and never merged into a frozen window",
        ],
    }
    for peer in peers:
        peer_dir = os.path.join(run_dir, peer)
        if not os.path.isdir(peer_dir):
            raise SystemExit("peer directory not found: " + peer_dir)
        report["peers"].append(analyse_peer(peer, peer_dir, args.threshold_ms))
    text = render_text(report)
    os.makedirs(out_dir, exist_ok=True)
    json_path = os.path.join(out_dir, "chaingunner-analysis.json")
    text_path = os.path.join(out_dir, "chaingunner-analysis.txt")
    with open(json_path, "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=2)
        f.write("\n")
    with open(text_path, "w", encoding="utf-8") as f:
        f.write(text)
    sys.stdout.write(text)
    sys.stdout.write("\nwrote %s\nwrote %s\n" % (json_path, text_path))
    return 0


if __name__ == "__main__":
    sys.exit(main())
