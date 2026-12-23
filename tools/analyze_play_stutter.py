"""只读分析明确指定的双端日志；滚动窗口、累计计数和尖峰样本分别报告。"""

import argparse
from bisect import bisect_left
from collections import Counter
import json
from math import ceil
from pathlib import Path
import re
from statistics import median


STAMP = re.compile(r"^(\d{2}:\d{2}:\d{2}\.\d{3}) (.*)")
COMBAT_HEADER = "PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):"
COMBAT_PARTS = ("core", "consumablesHud", "deathSummary", "projectiles", "playerShots",
                "playerMeshes", "rockets", "bossPresentation", "telegraphs")
NUMBER = re.compile(r"(?:^|[ ,])([A-Za-z][\w/]*)=(-?\d+(?:\.\d+)?)")
ALLOC_FIELDS = ("modKB/f", "otherKB/f", "preKB/f", "midKB/f", "tailKB/f",
                "postUpdKB/f", "renderKB/f", "preRenderKB/f", "inRenderKB/f", "postRenderKB/f")
ALLOC_TOTAL_FIELDS = ("modKB/f", "otherKB/f")


def numbers(text):
    return {key: float(value) for key, value in NUMBER.findall(text)}


def tick_fields(text):
    fields = {}
    for key, value in re.findall(r"(\w+)=([^\s]+)", text):
        if key not in fields:
            fields[key] = value
    return fields


def summarize_tick_windows(rows):
    result = {}
    for role in ("host", "client"):
        selected = [row for row in rows if row["report_role"] == role]
        frames = sum(int(row["tick_fields"]["frames"]) for row in selected)
        session_ms = sum(row["sessTick"] for row in selected)
        tail_ms = sum(row["tailTick"] for row in selected)
        worst = Counter(row["worst_tick"] for row in selected)
        result[role] = {
            "windows": len(selected), "frames": frames,
            "session_ms": round(session_ms, 1), "tail_ms": round(tail_ms, 1),
            "session_ms_per_frame": round(session_ms / frames, 4) if frames else None,
            "tail_ms_per_frame": round(tail_ms / frames, 4) if frames else None,
            "detail_windows": sum(row["detail"] == "on" for row in selected),
            "worst_counts": worst,
        }
    reconstructed = []
    for row in rows:
        if row["report_role"] != "client" or row["detail"] != "off":
            continue
        share = row.get("worst_share")
        frames = int(row["tick_fields"]["frames"])
        if share is None or frames <= 0:
            continue
        total = (row["sessTick"] + row["tailTick"]) * share / 100.0
        reconstructed.append({
            "line": row["line"], "stamp": row["stamp"], "worst": row["worst_tick"],
            "frames": frames, "worst_avg_ms": row["worst_avg"],
            "worst_total_ms": round(total, 3), "worst_ms_per_frame": round(total / frames, 4),
        })
    by_worst = {}
    for row in reconstructed:
        bucket = by_worst.setdefault(row["worst"], [])
        bucket.append(row)
    reconstructed_summary = {}
    for name, samples in by_worst.items():
        reconstructed_summary[name] = {
            "windows": len(samples),
            "total_ms": round(sum(row["worst_total_ms"] for row in samples), 3),
            "total_ms_min": min(row["worst_total_ms"] for row in samples),
            "total_ms_max": max(row["worst_total_ms"] for row in samples),
            "ms_per_frame_min": min(row["worst_ms_per_frame"] for row in samples),
            "ms_per_frame_max": max(row["worst_ms_per_frame"] for row in samples),
        }
    result["client_detail_off_worst_reconstruction"] = {
        "windows": len(reconstructed), "by_worst": reconstructed_summary,
        "scope": "Only the reported worst slot is reconstructable; all other slots remain UNCOVERED while detail=off.",
    }
    return result


def seconds(stamp):
    hours, minutes, remaining = stamp.split(":")
    return int(hours) * 3600 + int(minutes) * 60 + float(remaining)


def spread(values):
    return {"count": len(values), "min": min(values), "median": median(values), "max": max(values)} if values else None


def pearson(rows, x_key, y_key):
    pairs = [(row[x_key], row[y_key]) for row in rows if x_key in row and y_key in row]
    if len(pairs) < 3:
        return None
    xs = [pair[0] for pair in pairs]
    ys = [pair[1] for pair in pairs]
    mean_x = sum(xs) / len(xs)
    mean_y = sum(ys) / len(ys)
    covariance = sum((x - mean_x) * (y - mean_y) for x, y in pairs)
    variance_x = sum((x - mean_x) ** 2 for x in xs)
    variance_y = sum((y - mean_y) ** 2 for y in ys)
    if variance_x == 0 or variance_y == 0:
        return None
    return round(covariance / (variance_x * variance_y) ** 0.5, 4)


def heap_wall_relationship(samples):
    samples_with_heap = [row for row in samples if "usedMB" in row and "wallMs" in row]
    positive = [row for row in samples_with_heap if row.get("gc0", 0) > 0]
    zero = [row for row in samples_with_heap if row.get("gc0", 0) == 0]
    return {
        "selected_samples": len(samples_with_heap),
        "used_mb": spread([row["usedMB"] for row in samples_with_heap]),
        "wall_ms": spread([row["wallMs"] for row in samples_with_heap]),
        "heap_size_mb_distinct": sorted({row["heapSizeMB"] for row in samples_with_heap if "heapSizeMB" in row}),
        "gc0_positive": {
            "samples": len(positive),
            "used_mb": spread([row["usedMB"] for row in positive]),
            "wall_ms": spread([row["wallMs"] for row in positive]),
            "used_vs_wall_pearson": pearson(positive, "usedMB", "wallMs"),
            "heap_delta_vs_wall_pearson": pearson(positive, "heapDelta", "wallMs"),
        },
        "gc0_zero": {
            "samples": len(zero),
            "used_mb": spread([row["usedMB"] for row in zero]),
            "wall_ms": spread([row["wallMs"] for row in zero]),
        },
        "limit": "Top wall samples are selected by the recorder, not a random or complete pause population; correlation is only within gc0-positive selected samples.",
    }


def alloc_window_summary(rows):
    """Positive net-used windows only; never treat this as actual allocated bytes."""
    valid = [row for row in rows if 9.5 <= row["win"] <= 10.5 and row["frames"] >= 30]
    gc_positive = [row for row in valid if row["gc"] > 0]
    gc_zero = [row for row in valid if row["gc"] == 0]
    frames = sum(row["frames"] for row in valid)
    gc_total = sum(row["gc"] for row in valid)
    rates = [row["frames"] / row["win"] for row in valid]
    total_rows = [row for row in valid if all(key in row for key in ALLOC_TOTAL_FIELDS)]
    positive_net = [sum(max(0.0, row[key]) for key in ALLOC_TOTAL_FIELDS) for row in total_rows]
    positive_gc = [value for row, value in zip(total_rows, positive_net) if row["gc"] > 0]
    positive_zero = [value for row, value in zip(total_rows, positive_net) if row["gc"] == 0]
    correlation = None
    if len(total_rows) >= 3:
        xs = positive_net
        ys = [row["gc"] for row in total_rows]
        mean_x = sum(xs) / len(xs)
        mean_y = sum(ys) / len(ys)
        covariance = sum((x - mean_x) * (y - mean_y) for x, y in zip(xs, ys))
        variance_x = sum((x - mean_x) ** 2 for x in xs)
        variance_y = sum((y - mean_y) ** 2 for y in ys)
        if variance_x and variance_y:
            correlation = round(covariance / (variance_x * variance_y) ** 0.5, 4)
    return {
        "windows": len(rows),
        "validWindows": len(valid),
        "excludedWindows": len(rows) - len(valid),
        "validWindowSeconds": round(sum(row["win"] for row in valid), 3),
        "frames": frames,
        "gc0DeltaSum": gc_total,
        "gcPositiveWindows": len(gc_positive),
        "gcZeroWindows": len(gc_zero),
        "framesPerSecond": spread(rates),
        "gcPerMinute": round(gc_total * 60.0 / sum(row["win"] for row in valid), 4) if valid else None,
        "positiveNetTotalFields": list(ALLOC_TOTAL_FIELDS),
        "positiveNetCompleteWindows": len(total_rows),
        "positiveNetMissingWindows": len(valid) - len(total_rows),
        "positiveNetKBPerFrame": spread(positive_net),
        "positiveNetByFieldKBPerFrame": {key: spread([row[key] for row in valid if key in row]) for key in ALLOC_FIELDS},
        "gcPositivePositiveNetKBPerFrame": spread(positive_gc),
        "gcZeroPositiveNetKBPerFrame": spread(positive_zero),
        "positiveNetVsGcPearson": correlation,
        "gcCountsByWindow": dict(sorted(Counter(row["gc"] for row in valid).items())),
        "scope": "Positive net used-heap change at 4KB page granularity; truncated negative frames are separate. Total uses only mod + other; child intervals are reported separately and never added to their parents. Missing total fields exclude that window only from total and correlation statistics. It is not actual allocated bytes, live-set size, allocator free space or causal GC attribution. GC is a 10s CollectionCount delta, not a pause measurement.",
    }


def profile_phase_buckets(rows):
    eligible = [row for row in rows if row.get("phase_ms") and row.get("frames", 0) > 0]
    buckets = (
        ("worst>=150", lambda worst: worst >= 150),
        ("worst100-149", lambda worst: 100 <= worst < 150),
        ("worst80-99", lambda worst: 80 <= worst < 100),
        ("worst<80", lambda worst: worst < 80),
    )
    phase_names = ("session", "world", "ghosts", "combat", "net", "tail", "vitals", "ui", "rooms",
                   "late", "prelude", "window", "input", "reset", "epilogue")
    result = {}
    for name, predicate in buckets:
        selected = [row for row in eligible if predicate(int(row["worst"]))]
        frames = sum(int(row["frames"]) for row in selected)
        phases = {}
        for phase in phase_names:
            reported = [row for row in selected if phase in row["phase_ms"]]
            reported_frames = sum(int(row["frames"]) for row in reported)
            total = sum(row["phase_ms"][phase] for row in reported)
            phases[phase] = {
                "reported_windows": len(reported), "reported_frames": reported_frames,
                "total_ms": round(total, 3) if reported else None,
                "ms_per_frame": round(total / reported_frames, 4) if reported_frames else None,
            }
        result[name] = {
            "windows": len(selected), "frames": frames,
            "plugin_ms_per_window": round(sum(row["plugin"] for row in selected) / len(selected), 3) if selected else None,
            "phases": phases,
        }
    comparison = {}
    slow = result["worst>=150"]["phases"]
    fast = result["worst<80"]["phases"]
    for phase in phase_names:
        slow_value = slow[phase]["ms_per_frame"]
        fast_value = fast[phase]["ms_per_frame"]
        comparison[phase] = {
            "slow_ms_per_frame": slow_value,
            "fast_ms_per_frame": fast_value,
            "ratio": round(slow_value / fast_value, 4) if slow_value is not None and fast_value else None,
        }
    result["slow_vs_fast"] = comparison
    result["scope"] = "PROFILE phase totals are top-8 reported aggregates; they are not per-frame engine coverage or independent STW/GC."
    return result


def cross_file_profile_pairs(host_rows, client_rows, tolerance=3.0):
    host_times = [seconds(row["stamp"]) for row in host_rows]
    pairs = []
    for client in client_rows:
        client_time = seconds(client["stamp"])
        insert = bisect_left(host_times, client_time)
        candidates = host_times[max(0, insert - 1):min(len(host_times), insert + 2)]
        if not candidates:
            continue
        nearest = min(candidates, key=lambda value: abs(value - client_time))
        if abs(nearest - client_time) <= tolerance:
            pairs.append((client, host_rows[host_times.index(nearest)], abs(nearest - client_time)))
    directions = {
        "client_ge150_host_lt100": sum(client["worst"] >= 150 and host["worst"] < 100 for client, host, _ in pairs),
        "client_ge100_host_lt80": sum(client["worst"] >= 100 and host["worst"] < 80 for client, host, _ in pairs),
        "client_lt80_host_ge150": sum(client["worst"] < 80 and host["worst"] >= 150 for client, host, _ in pairs),
        "both_ge150": sum(client["worst"] >= 150 and host["worst"] >= 150 for client, host, _ in pairs),
    }
    return {
        "tolerance_seconds": tolerance, "pairs": len(pairs), "directions": directions,
        "scope": "Weak same-wall-clock association only; different machines, roles, frame rates and workloads are not a causal pair.",
    }


def parse_log(lines):
    result = {key: [] for key in ("frames", "profiles", "ticks", "alloc", "spikes", "bursts", "loads", "floors", "focus", "versions", "links", "slow_packets", "error_lines", "goop_faults")}
    result["role_observations"] = Counter()
    current_floor = None
    profile = None
    previous_tick = None
    previous_alloc = None
    previous_profile = None
    source_bytes = 0
    for line_number, line in enumerate(lines, 1):
        if isinstance(line, bytes):
            source_bytes += len(line)
            line = line.decode("utf-8")
        else:
            source_bytes += len(line.encode("utf-8"))
        match = STAMP.match(line.lstrip("\ufeff"))
        if not match:
            continue
        stamp, text = match.groups()
        result.setdefault("first_stamp", stamp)
        result["last_stamp"] = stamp
        row = {"line": line_number, "stamp": stamp, **numbers(text)}
        if text.startswith("EtG Multiplayer "):
            version = re.search(r"v([\d.]+) protocol (\d+)", text)
            if version:
                result["versions"].append({"line": line_number, "version": version[1], "protocol": int(version[2])})
        elif text.startswith("FRAME-STATS "):
            row["source_bytes"] = source_bytes
            result["frames"].append(row)
        elif text.startswith("PROFILE window="):
            profile = row
            result["profiles"].append(profile)
            profile["previous_line"] = previous_profile
            previous_profile = line_number
        elif text.startswith("PROFILE   phases:") and profile is not None:
            profile["phase_ms"] = numbers(text)
        elif text.startswith("PROFILE   combat-part=") and profile is not None:
            part = text[len("PROFILE   combat-part="):].split(" ", 1)[0]
            if part in COMBAT_PARTS:
                sample = numbers(text)
                if (sample.get("n", 0) > 0 and sample["n"].is_integer()
                        and all(sample.get(k, -1) >= 0 for k in ("total", "max", "peakFrame"))
                        and sample["peakFrame"].is_integer()):
                    sample.update(n=int(sample["n"]), peakFrame=int(sample["peakFrame"]))
                    profile.setdefault("combat_parts", {})[part] = sample
        elif text.startswith(COMBAT_HEADER) and profile is not None:
            for part, count, total, maximum, peak in re.findall(
                    r" (\w+),(\d+),(\d+(?:\.\d+)?),(\d+(?:\.\d+)?),(\d+)(?=\s|$)", text):
                if part in COMBAT_PARTS and int(count) > 0:
                    profile.setdefault("combat_parts", {})[part] = {
                        "n": int(count), "total": float(total), "max": float(maximum), "peakFrame": int(peak)}
        elif text.startswith("TICKS window="):
            row["previous_line"] = previous_tick
            row["profile"] = profile
            worst_match = re.search(r" worst=(\S+)", text)
            row["worst_tick"] = worst_match[1] if worst_match else "UNCOVERED"
            role_match = re.search(r" role=(\w+)", text)
            row["report_role"] = role_match[1] if role_match else None
            row["tick_fields"] = tick_fields(text)
            row["detail"] = row["tick_fields"].get("detail")
            row["sessTick"] = float(row["tick_fields"].get("sessTick", "0").rstrip("ms"))
            row["tailTick"] = float(row["tick_fields"].get("tailTick", "0").rstrip("ms"))
            average = re.search(r" worst=\S+ avg=([\d.]+)ms", text)
            share = re.search(r" worst=\S+ avg=[\d.]+ms share=([\d.]+)%", text)
            row["worst_avg"] = float(average[1]) if average else None
            row["worst_share"] = float(share[1]) if share else None
            result["ticks"].append(row)
            previous_tick = line_number
            profile = None
        elif text.startswith("ALLOC-ATTR role="):
            row["previous_line"] = previous_alloc
            result["alloc"].append(row)
            previous_alloc = line_number
        elif text.startswith("[ALLOC-SPIKE"):
            row["kind"] = text.split("]", 1)[0][1:]
            result["spikes"].append(row)
        elif text.startswith("ALLOC-SPIKE-SUMMARY "):
            result["recorder_summary"] = row
        elif text.startswith(("BURST-PLUGIN ", "STALL-OURS ")):
            row["kind"] = text.split(maxsplit=1)[0]
            row["phase_ms"] = numbers(text.split("phases:", 1)[1].split("combatParts:", 1)[0])
            if "combatParts:" in text:
                parts = numbers(text.split("combatParts:", 1)[1])
                row["combat_parts_ms"] = {name: parts[name] for name in COMBAT_PARTS if name in parts}
            result["bursts"].append(row)
        elif text.startswith("PROFILE load end "):
            result["loads"].append(row)
            if current_floor is not None and current_floor.get("ready_line") is None:
                current_floor.update(ready_line=line_number, ready_stamp=stamp)
        elif text.startswith("FLOOR-TRANSITION ") and "stage=descriptor-accepted " in text:
            if current_floor is not None:
                current_floor.update(end_line=line_number, end_stamp=stamp)
            current_floor = {"floor": int(row["floor"]), "begin_line": line_number, "begin_stamp": stamp}
            result["floors"].append(current_floor)
        elif text.startswith("FLOOR-NATIVE-STAGE ") and "stage=GameManager.LoadNextLevelAsync_CR status=created " in text:
            if current_floor is None or current_floor["floor"] != int(row["floor"]):
                if current_floor is not None:
                    current_floor.update(end_line=line_number, end_stamp=stamp)
                current_floor = {"floor": int(row["floor"]), "begin_line": line_number, "begin_stamp": stamp}
                result["floors"].append(current_floor)
        elif text.startswith("FLOOR-TRANSITION ") and "stage=native-ready " in text and current_floor is not None:
            current_floor.update(ready_line=line_number, ready_stamp=stamp)
        elif text.startswith("FLOOR-FINGERPRINT ") and current_floor is not None:
            current_floor.update(scene=re.search(r" scene=(\S+)", text)[1], seed=int(row["seed"]), rooms=int(row["rooms"]))
        elif text.startswith("Returned to the foyer after the run"):
            if current_floor is not None:
                current_floor.update(end_line=line_number, end_stamp=stamp)
                current_floor = None
        elif text.startswith(("BACKGROUND-INPUT-GUARD active ", "BACKGROUND-INPUT-GUARD inactive ")):
            result["focus"].append({"line": line_number, "stamp": stamp, "focused": int(row["focused"])})
        elif text.startswith("LINK "):
            result["links"].append({"line": line_number, "stamp": stamp, **{
                key: row[key] for key in ("rtt", "rxMs", "txMs") if key in row}})
        elif text.startswith("SLOW PACKET "):
            packet = re.search(r"outer=(\S+) inner=(\S+) len=(\d+) ms=([\d.]+)", text)
            result["slow_packets"].append({"line": line_number, "stamp": stamp, "outer": packet[1],
                                          "inner": packet[2], "length": int(packet[3]), "ms": float(packet[4])})
        elif "Exception" in text:
            category = "other"
            if text.startswith("Goop op apply fault:"):
                category = "goop-op-apply"
            elif text.startswith("Statue trail observation/render failed:"):
                category = "statue-trail"
            elif text.startswith("Local network address enumeration failed:"):
                category = "network-address-enumeration"
            elif text.startswith("Bashellisk death observation failed:"):
                category = "bashellisk-death"
            result["error_lines"].append({"line": line_number, "stamp": stamp, "category": category})
        elif text.startswith("[diag]"):
            state = re.search(r"link=(\w+), listen=\d+, hosting=(\w+), mySlot=(\d+), peers=(\d+)", text)
            if state:
                result["role_observations"]["/".join(state.groups())] += 1
            faults = re.search(r":gx(\d+):gl", text)
            if faults:
                result["goop_faults"].append({"line": line_number, "stamp": stamp, "count": int(faults[1])})
    result["line_count"] = line_number if result.get("first_stamp") else 0
    return result


def interior_rows(rows, intervals, whole_window=False):
    return [row for row in rows if any(begin < row["line"] <= end
            and (not whole_window or row.get("previous_line") is not None
                 and row["previous_line"] >= begin)
            for begin, end in intervals)]


def summarize(data):
    intervals = []
    floors = []
    retained_rings = []
    for floor in data["floors"]:
        if "ready_line" not in floor or "end_line" not in floor:
            continue
        frames = [row for row in data["frames"] if floor["ready_line"] < row["line"] < floor["end_line"]]
        if not frames:
            continue
        bases = [row for row in frames if row["frames"] - frames[0]["frames"] >= 120]
        if len(bases) < 2:
            continue
        begin, end = bases[0], bases[-1]
        intervals.append((begin["line"], end["line"]))
        rings = [row for row in bases if row["frames"] - row["window"] >= begin["frames"]]
        retained_rings.extend(rings)
        floors.append({**floor, "count_begin": begin, "count_end": end,
                       "counted_frames": int(end["frames"] - begin["frames"]),
                       "log_lines": end["line"] - begin["line"],
                       "log_bytes": end["source_bytes"] - begin["source_bytes"],
                       "counted_over100": int(end["over100Total"] - begin["over100Total"]),
                       "elapsed_seconds": round(end["t"] - begin["t"], 3),
                       "retained_ring_reports": len(rings)})
    ticks = interior_rows(data["ticks"], intervals, whole_window=True)
    profiles = interior_rows(data["profiles"], intervals, whole_window=True)
    all_profiles = data["profiles"]
    allocations = interior_rows(data["alloc"], intervals, whole_window=True)
    bursts = interior_rows(data["bursts"], intervals)
    frames_profile = sum(row["frames"] for row in profiles)
    frames_tick = sum(row["frames"] for row in ticks)
    frames_alloc = sum(row["frames"] for row in allocations)
    phase_buckets = profile_phase_buckets(profiles)
    all_file_phase_buckets = profile_phase_buckets(all_profiles)
    phase_totals = Counter()
    for profile in profiles:
        phase_totals.update(profile.get("phase_ms", {}))
    combat_parts = {}
    for part in COMBAT_PARTS:
        samples = [row["combat_parts"][part] for row in profiles if part in row.get("combat_parts", {})]
        calls = sum(int(sample["n"]) for sample in samples)
        total_ms = sum(sample["total"] for sample in samples)
        peak = max(samples, key=lambda sample: sample["max"], default=None)
        combat_parts[part] = {"reported_windows": len(samples), "calls": calls,
                              "max": peak["max"] if peak else None,
                              "peakFrame": peak["peakFrame"] if peak else None,
                              "total_ms": round(total_ms, 3) if samples else None,
                              "ms_per_call": round(total_ms / calls, 6) if calls else None}
    anchors = sorted(data["frames"] + data["alloc"], key=lambda row: (row["t"], row["line"]))
    anchor_times = [row["t"] for row in anchors]
    spikes = []
    for sample in data["spikes"]:
        start_position = bisect_left(anchor_times, sample["t"] - sample["wallMs"] / 1000 - 0.101)
        end_position = bisect_left(anchor_times, sample["t"] + 0.101)
        previous = anchors[start_position - 1] if start_position > 0 else None
        following = anchors[end_position] if end_position < len(anchors) else None
        sample_floor = None
        if previous is not None and following is not None:
            for floor in data["floors"]:
                if floor.get("ready_line", float("inf")) < previous["line"] < following["line"] < floor.get("end_line", -1):
                    sample_floor = floor["floor"]
                    break
        spikes.append({**sample, "floor_by_bracketing_anchors": sample_floor,
                       "previous_anchor": {key: previous[key] for key in ("line", "stamp", "t")} if previous else None,
                       "following_anchor": {key: following[key] for key in ("line", "stamp", "t")} if following else None})
    gameplay_spikes = [row for row in spikes if row["kind"] == "ALLOC-SPIKE" and row["floor_by_bracketing_anchors"] is not None]
    worst_ticks = Counter(row["worst_tick"] for row in ticks)
    all_ticks = Counter(row["worst_tick"] for row in data["ticks"])
    ticks_by_role = summarize_tick_windows(data["ticks"])
    role_changes = []
    previous_role = None
    for row in data["ticks"]:
        if row["report_role"] != previous_role:
            role_changes.append({"line": row["line"], "stamp": row["stamp"], "role": row["report_role"]})
            previous_role = row["report_role"]
    spike_heaps = {}
    spike_wall_heap = {}
    for kind in sorted({row["kind"] for row in spikes}):
        samples = [row for row in spikes if row["kind"] == kind]
        spike_heaps[kind] = {"count": len(samples), "gc0_positive": sum(row["gc0"] > 0 for row in samples),
            **{key: spread([row[key] for row in samples if key in row]) for key in ("wallMs", "usedMB", "heapSizeMB", "heapDelta")}}
        spike_wall_heap[kind] = heap_wall_relationship(samples)
    heap_keys = ("modKB/f", "otherKB/f", "preKB/f", "midKB/f", "tailKB/f", "postUpdKB/f", "renderKB/f")
    links = interior_rows(data["links"], intervals)
    link_samples = {}
    for key in ("rtt", "rxMs", "txMs"):
        values = sorted(row[key] for row in links if key in row)
        link_samples[key] = {**spread(values), "sample_p95": values[ceil(len(values) * 0.95) - 1]} if values else None
    slow_packet_types = {}
    for message in sorted({row["inner"] for row in data["slow_packets"]}):
        packets = [row for row in data["slow_packets"] if row["inner"] == message]
        slow_packet_types[message] = {"ms": spread([row["ms"] for row in packets]), "lines": [row["line"] for row in packets]}
    log_bytes = sum(floor["log_bytes"] for floor in floors)
    log_lines = sum(floor["log_lines"] for floor in floors)
    elapsed = sum(floor["elapsed_seconds"] for floor in floors)
    return {"versions": data["versions"], "first_stamp": data.get("first_stamp"), "last_stamp": data.get("last_stamp"),
            "line_count": data["line_count"], "role_observations": data["role_observations"],
            "floor_interiors": floors,
            "interior_counts": {"frames": sum(row["counted_frames"] for row in floors),
                                "over100": sum(row["counted_over100"] for row in floors),
                                "elapsed_seconds": round(elapsed, 3), "log_bytes": log_bytes, "log_lines": log_lines,
                                "log_bytes_per_second": round(log_bytes / elapsed, 3) if elapsed > 0 else None,
                                "log_lines_per_second": round(log_lines / elapsed, 3) if elapsed > 0 else None,
                                "mean_ms": None, "p50_ms": None, "p95_ms": None, "p99_ms": None, "over50": None},
            "rolling_report_values_not_global_frame_percentiles": {
                key: spread([row[key] for row in retained_rings]) for key in ("avgMs", "p95Ms", "p99Ms", "maxMs")},
            "worst_p99_ring": max(retained_rings, key=lambda row: row["p99Ms"], default=None),
            "last_interior_ring": retained_rings[-1] if retained_rings else None,
            "profile_coverage": {"reported_windows": len(profiles), "tick_windows": len(ticks),
                                 "nested_combat_parts": combat_parts,
                                 "reported_frames": int(frames_profile), "tick_frames": int(frames_tick),
                                 "phase_buckets": phase_buckets,
                                 "all_file_phase_buckets": all_file_phase_buckets,
                                 "plugin_ms_per_reported_frame": round(sum(row["plugin"] for row in profiles) / frames_profile, 4) if frames_profile else None,
                                 "phase_ms_reported_top8_only": phase_totals, "session_tail_winner_windows": worst_ticks},
            "all_file_ticks_not_interior": {"windows": len(data["ticks"]), "session_tail_winner_windows": all_ticks,
                "by_report_role": ticks_by_role, "role_changes_in_file_order": role_changes},
            "client_detail_off_worst_reconstruction": ticks_by_role["client_detail_off_worst_reconstruction"],
            "absolute_heap_top_samples_not_live_set": spike_heaps,
            "selected_top_wall_heap_relationship": spike_wall_heap,
            "positive_net_heap_windows_not_allocation_bytes": {"windows": len(allocations), "frames": int(frames_alloc),
                "gc0_delta_sum": int(sum(row["gc"] for row in allocations)),
                "weighted_kib_per_frame": {key: round(sum(row[key] * row["frames"] for row in allocations) / frames_alloc, 4)
                    if frames_alloc and all(key in row for row in allocations) else None for key in heap_keys},
                "gc1": None, "gc2": None, "closed_frame_ledger": False,
                "allocWindowRateGc": alloc_window_summary(allocations)},
            "sampled_plugin_events": {"count": len(bursts), "plugin_ms": spread([row["plugin"] for row in bursts]),
                "dominant_phase_counts": Counter(max(row["phase_ms"], key=row["phase_ms"].get) for row in bursts if row["phase_ms"]),
                "largest": sorted(bursts, key=lambda row: row["plugin"], reverse=True)[:8]},
            "recorder_summary_unfiltered": data.get("recorder_summary"), "spikes": spikes,
            "bracketed_floor_top_samples": {"count": len(gameplay_spikes),
                "gc0_positive": sum(row["gc0"] > 0 for row in gameplay_spikes),
                "wall_ms": spread([row["wallMs"] for row in gameplay_spikes])},
            "link_poll_values_not_packet_latencies": link_samples,
            "slow_packet_logged_samples_all_file": {"types": slow_packet_types,
                "maximum": max(data["slow_packets"], key=lambda row: row["ms"], default=None)},
            "exception_log_lines_not_event_totals": {"categories": Counter(row["category"] for row in data["error_lines"]),
                "lines": data["error_lines"]},
            "goop_fault_counter_maximum": max(data["goop_faults"], key=lambda row: row["count"], default=None),
            "focus_changes_in_interiors": interior_rows(data["focus"], intervals)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--host", required=True, type=Path)
    parser.add_argument("--client", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    result = {"method": [
        "仅两个明确指定的日志，不递归发现旧日志，不复制原文/用户身份/地址，不计算哈希。",
        "每层以ready后的第一条FRAME-STATS为锚，至少再过120个累计有效帧后取下一条为计数起点；终点是换层/返前厅前最后一条。",
        "累计frames/over100Total做差，不累加重叠ring的over50/over100，不平均p95/p99；全帧分位数缺证保留null。",
        "楼层内段耗时使用FRAME-STATS已有的单端Time.unscaledTime字段t之差，日志墙钟只作定位；缺少楼层起始上下文的ready不补造完整楼层。",
        "ring仅保留整个4096帧区间落在计数内段者；这是回顾性同局描述，不是固定3000帧/同帧率/同相机A/B。",
        "PROFILE/ALLOC只保留前一报告边界和当前边界都在内段的完整窗口；PROFILE仍可能缺少max<=22ms的窗口。",
        "ALLOC-ATTR是各段正净堆差而非实际申请字节，各段截零和时间错位不构成闭合账；allocWindowRateGc只保留9.5-10.5s且frames>=30的完整窗。",
        "SPIKE用正常报告锚点包围[t-wallMs/1000,t]完整区间；两端各留0.101秒容纳t及锚点最粗0.1秒打印舍入，不是跨端WINDOW配对。跨楼层/前厅边界者不进楼层样本数。",
        "ALLOC-SPIKE的wall/gc0/heapDelta同为Update起点到下个起点；engineMs来自前一引擎帧，不相减。",
        "TICKS全文件分布与完整楼层内段分开；worst名称只标聚合最槽，不给长帧因果。",
        "SPIKE的usedMB是帧末GC.GetTotalMemory(false)估计，heapSizeMB是mono_gc_get_heap_size容量；MB字段实际除1048576。不是可达live set、独立GC计时或完整暂停分布；role是退出dump时状态。",
        "同机单端源时间用于样本分段；不做跨机器same-tick/WINDOW配对，不推导单向网络时延。",
        "LINK是周期轮询：rtt是0.3指数平滑的心跳回显，含两端调度；rxMs/txMs是距最近收发的年龄，不是包延迟。",
        "SLOW PACKET是>20ms且约1秒限频的handler样本；Exception打印行数不是总异常数，Goop看gx累计计数。",
        "仅日志内段计数；缺逐帧表、逐帧gc1/2、分配栈、相机和帧率配置，不能据此证明修复成功。",
    ]}
    profiles = {}
    for role in ("host", "client"):
        path = getattr(args, role)
        with path.open("rb") as stream:
            data = parse_log(stream)
        result[role] = {"source": path.name, **summarize(data)}
        profiles[role] = data["profiles"]
    result["cross_file_profile_pairs"] = cross_file_profile_pairs(profiles["host"], profiles["client"])
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(args.output)


if __name__ == "__main__":
    main()
