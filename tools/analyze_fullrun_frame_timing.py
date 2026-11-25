"""只复算明确指定的一次FullRun；路线失败、加载、固定窗与已刷盘尾端分别记录。"""

import argparse
import csv
import json
from math import ceil
from pathlib import Path
import re

FRAME_COLUMNS = "seconds deltaMs frame loading wallClock clockText gc0 gc1 gc2 heapBytes heapSizeBytes".split()
LOG_MARGIN_SECONDS = .011


def summarize(samples):
    if not samples:
        return {"status": "UNCOVERED(no-observed-frames)", "frames": 0}
    intervals = sorted(float(row["deltaMs"]) for previous, row in samples)
    long_frames = []
    gc_events = []
    gc_intervals = []
    last_event = None
    last_frame = None
    for previous, row in samples:
        frame = int(row["frame"])
        nonloading = previous is not None and previous["loading"] == row["loading"] == "False"
        if not nonloading or (last_frame is not None and frame != last_frame + 1):
            last_event = None
        last_frame = frame
        gc_delta = [int(row[key]) - int(previous[key]) for key in ("gc0", "gc1", "gc2")] if previous else None
        if float(row["deltaMs"]) > 100 or (gc_delta and gc_delta[0] > 0):
            observation = {"frame": frame, "seconds": float(row["seconds"]), "wallMs": float(row["deltaMs"]),
                "loading": row["loading"], "previousLoading": previous["loading"] if previous else None,
                "gcDelta": gc_delta,
                "netUsedBytes": int(row["heapBytes"]) - int(previous["heapBytes"]) if previous else None,
                "usedStartBytes": int(previous["heapBytes"]) if previous else None, "usedEndBytes": int(row["heapBytes"]),
                "capacityBytes": int(row["heapSizeBytes"])}
            if float(row["deltaMs"]) > 100:
                long_frames.append(observation)
            if gc_delta and gc_delta[0] > 0:
                if last_event is not None:
                    growth_frames = frame - last_event["frame"] - 1
                    net_growth = observation["usedStartBytes"] - last_event["usedEndBytes"]
                    gc_intervals.append({"startFrame": last_event["frame"], "endFrame": frame,
                        "startSeconds": last_event["seconds"], "endSeconds": observation["seconds"],
                        "seconds": observation["seconds"] - last_event["seconds"], "frames": frame - last_event["frame"],
                        "startGc0Delta": last_event["gcDelta"][0], "endGc0Delta": gc_delta[0],
                        "growthFramesBeforeEvent": growth_frames, "netUsedGrowthBeforeEventBytes": net_growth,
                        "netUsedGrowthBytesPerFrame": net_growth / growth_frames if growth_frames else None})
                gc_events.append(observation)
                last_event = observation if nonloading else None
    observed_seconds = sum(intervals) / 1000
    gc0_increments = sum(event["gcDelta"][0] for event in gc_events)
    gc_distributions = {}
    for name, values in (("eventWallMs", [event["wallMs"] for event in gc_events]),
            ("intervalSeconds", [interval["seconds"] for interval in gc_intervals]),
            ("intervalFrames", [interval["frames"] for interval in gc_intervals]),
            ("netUsedGrowthBytesPerFrame", [interval["netUsedGrowthBytesPerFrame"] for interval in gc_intervals
                if interval["netUsedGrowthBytesPerFrame"] is not None])):
        ordered = sorted(values)
        gc_distributions[name] = {"count": len(ordered), "min": ordered[0], "max": ordered[-1],
            "mean": sum(ordered) / len(ordered), "p50": ordered[ceil(len(ordered) * .5) - 1]} if ordered else {"count": 0}
    return {"status": "OBSERVED", "frames": len(samples), "firstFrame": int(samples[0][1]["frame"]),
        "lastFrame": int(samples[-1][1]["frame"]),
        "observedSeconds": observed_seconds, "observedFramesPerSecond": len(samples) / observed_seconds,
        "frameMs": {"mean": sum(intervals) / len(intervals),
            **{name: intervals[ceil(len(intervals) * fraction) - 1] for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))},
            "max": intervals[-1]},
        "over50": sum(value > 50 for value in intervals), "over100": sum(value > 100 for value in intervals),
        "gcDeltasWithObservedPrevious": [sum(int(row[key]) - int(previous[key]) for previous, row in samples if previous)
            for key in ("gc0", "gc1", "gc2")],
        "usedMinBytes": min(int(row["heapBytes"]) for previous, row in samples),
        "usedMaxBytes": max(int(row["heapBytes"]) for previous, row in samples),
        "capacityMinBytes": min(int(row["heapSizeBytes"]) for previous, row in samples),
        "capacityMaxBytes": max(int(row["heapSizeBytes"]) for previous, row in samples), "over100Samples": long_frames,
        "gc0Events": {"eventRows": len(gc_events), "counterIncrements": gc0_increments,
            "eventsPerMinute": gc0_increments * 60 / observed_seconds, **gc_distributions,
            "completedAdjacentEventIntervals": gc_intervals, "events": gc_events}}


def analyze(directory, reference=None):
    runtime = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    if runtime["fullRun"] is not True or runtime["floorCount"] != 5:
        raise ValueError("INVALID(not-five-floor-fullrun)")
    finalization = json.loads((directory / "process-finalization.json").read_text(encoding="utf-8-sig"))
    roles = {}
    for role in runtime["roles"]:
        source = directory / role
        with (source / "frame-times.tsv").open(encoding="utf-8-sig", newline="") as stream:
            table = csv.DictReader(stream, delimiter="\t")
            if table.fieldnames != FRAME_COLUMNS:
                raise ValueError(f"INVALID(frame-schema): {role}")
            rows = list(table)
        if not rows or [int(row["frame"]) for row in rows] != list(range(int(rows[0]["frame"]), int(rows[-1]["frame"]) + 1)):
            raise ValueError(f"UNCOVERED(nonconsecutive-or-empty-table): {role}")
        samples = [(None, rows[0])] + list(zip(rows[:-1], rows[1:]))
        status = json.loads((source / "frame-times-status.json").read_text(encoding="utf-8-sig"))
        lines = (source / "realplay.log").read_text(encoding="utf-8-sig").splitlines()
        floors = {}
        waits = {}
        for line_number, line in enumerate(lines, 1):
            floor = re.match(r"^(\d+\.\d+) FLOOR (\d+) \S+\t\d+\t([^\t]+)\t", line)
            wait = re.match(r"^(\d+\.\d+) WAIT native floor (\d+)$", line)
            if floor:
                floors[int(floor[2])] = {"seconds": float(floor[1]), "scene": floor[3], "line": line_number}
            if wait:
                waits[int(wait[2])] = float(wait[1])
        floor_results = {}
        for floor_number in range(1, 6):
            if floor_number not in floors:
                floor_results[str(floor_number)] = {"status": "UNCOVERED(no-native-floor-ready)"}
                continue
            anchor = floors[floor_number]
            end_seconds = waits.get(floor_number + 1, float(rows[-1]["seconds"]))
            interior = [(previous, row) for previous, row in samples if previous
                and float(previous["seconds"]) > anchor["seconds"] + LOG_MARGIN_SECONDS
                and float(row["seconds"]) < end_seconds - LOG_MARGIN_SECONDS
                and previous["loading"] == "False" and row["loading"] == "False"]
            floor_results[str(floor_number)] = {"readyAnchor": anchor, "endSeconds": end_seconds,
                "endSource": "next-floor-wait" if floor_number + 1 in waits else "last-flushed-table-row",
                "readySpanNonloading": summarize(interior)}
            first_window = []
            for sample in interior:
                if first_window and int(sample[1]["frame"]) != int(first_window[-1][1]["frame"]) + 1:
                    first_window = []
                first_window.append(sample)
                if len(first_window) == 3120:
                    break
            floor_results[str(floor_number)]["firstFixedWindow"] = {"status": "UNCOVERED(short-consecutive-window)",
                "requiredFrames": 3120, "observedLastSegmentFrames": len(first_window)} if len(first_window) < 3120 else {
                    "windowFirstFrame": int(first_window[0][1]["frame"]), "windowLastFrame": int(first_window[-1][1]["frame"]),
                    "windowFrames": 3120, "warmupFrames": 120, "analysis": summarize(first_window[120:])}
        with (source / "route-stages.tsv").open(encoding="utf-8-sig", newline="") as stream:
            stages = list(csv.DictReader(stream, delimiter="\t"))
        roles[role] = {"tableStatus": status, "closure": "OBSERVED(closed)" if status["closeReason"] == "probe-close"
                else "UNCOVERED(unclosed-tail-only-flushed-prefix)",
            "observedRows": len(rows), "rowCountMatchesStatus": status["rows"] == len(rows), "routeStages": stages,
            "rawRuntimeIncludingStartup": summarize(samples),
            "loadingAtRowEndpoint": summarize([sample for sample in samples if sample[1]["loading"] == "True"]),
            "nonloadingAtRowEndpointIncludingStartup": summarize([sample for sample in samples if sample[1]["loading"] == "False"]),
            "floors": floor_results,
            "fixtureEvents": {"foyerWarp": sum("COMBAT-FOYER-WALK-RECOVERY step=warp" in line for line in lines),
                "roomWarp": sum("COMBAT-WALK-WARP " in line for line in lines),
                "downingPreparation": sum("FULLRUN-COOP preparation" in line for line in lines),
                "rescueShieldEnabled": sum("FULLRUN-COOP rescue-shield enabled" in line for line in lines),
                "rescueHealthRestored": sum("FULLRUN-COOP restored-health" in line for line in lines)}}
    result = {"status": "OBSERVED(partial-fullrun)", "runtimeStatus": runtime["status"], "runtimeFailure": runtime["failure"],
        "productAcceptance": False, "ownedFinalizationFailures": finalization["failures"], "roles": roles,
        "method": ["One explicit run; raw startup/loading flags and floor-ready interior statistics are separate denominators.",
            "FLOOR lines are native-ready anchors in this peer's own realtime clock; margin0.011s covers F2 log/F3 table rounding, not cross-peer WINDOW pairing.",
            "Floor interior requires both adjacent endpoints nonloading and inside anchors; setup, walking, fights, boss intro, scripted rescue and screenshots remain included.",
            "The first consecutive3120 rows in each floor interior are chosen before inspecting thresholds; discard120, analyze3000; short windows are not extended across floors.",
            "Strict >50/>100 and ceil quantiles; gc0/1/2 are separate counters, not summed; used endpoints/capacity are not allocated bytes, reachable live set or independent GC timers.",
            "All gc0-positive rows enter GC-event statistics, even below50/100ms; rates use counter increments over observed wall seconds, while event rows and intervals retain only observed timestamps.",
            "Adjacent GC-event intervals require consecutive sampled frames in the same floor/nonloading segment; loading gaps and missing rows reset linkage. First/last censored partial intervals are not completed intervals.",
            "Event wall includes frame pacing and other work, not isolated GC pause; signed net used growth before the next event is not allocation bytes or proof of per-frame product allocation.",
            "B's unclosed flushed prefix is usable locally but does not prove final capture completeness or full-run completion.",
            "Native follow camera and actual varying frame cadence are not pair's fixed60fps idle/combat contract; FullRun100health/MaskGun/warp/scripted1health-downing/rescuer-shield/rescue-refill effects are fixture conditions, not normal difficulty or product improvements.",
            "No same-tick or WINDOW pairing, five-floor PASS, stable151 reproduction, full heap ledger or product root cause is claimed."]}
    if reference is not None:
        baseline = analyze(reference)
        comparison = {}
        for role, current in roles.items():
            current_floor = current["floors"]["1"]
            reference_floor = baseline["roles"][role]["floors"]["1"]
            if "readyAnchor" not in current_floor or "readyAnchor" not in reference_floor:
                comparison[role] = {"status": "UNCOVERED(no-first-floor-prefix)"}
                continue
            duration = min(floor["endSeconds"] - floor["readyAnchor"]["seconds"] for floor in (current_floor, reference_floor))
            prefixes = {}
            for name, source, floor in (("current", directory, current_floor), ("reference", reference, reference_floor)):
                with (source / role / "frame-times.tsv").open(encoding="utf-8-sig", newline="") as stream:
                    rows = list(csv.DictReader(stream, delimiter="\t"))
                start = floor["readyAnchor"]["seconds"]
                time_prefix = [(previous, row) for previous, row in zip(rows[:-1], rows[1:])
                    if float(previous["seconds"]) > start + LOG_MARGIN_SECONDS
                    and float(row["seconds"]) < start + duration - LOG_MARGIN_SECONDS]
                selected = [(previous, row) for previous, row in time_prefix if previous["loading"] == row["loading"] == "False"]
                prefixes[name] = {**summarize(selected), "timePrefixFrames": len(time_prefix),
                    "excludedRowsWithLoadingEndpoint": len(time_prefix) - len(selected),
                    "selectedNonloadingSegments": int(bool(selected)) + sum(int(current[1]["frame"]) != int(before[1]["frame"]) + 1
                        for before, current in zip(selected[:-1], selected[1:]))}
            comparison[role] = {"commonElapsedSeconds": duration, **prefixes}
        result["referenceComparison"] = {"directory": str(reference), "firstFloorCommonPrefixes": comparison,
            "limits": "Per-peer equal elapsed prefix ends chosen by shortest observed first-floor boundary, not by thresholds; report actual observed seconds/rates. Same route/seed is not identical combat load, same-tick pairing or causal allocation proof."}
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--reference", type=Path)
    arguments = parser.parse_args()
    result = analyze(arguments.directory, arguments.reference)
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], arguments.output)


if __name__ == "__main__":
    main()
