"""Direct Mono collector-event analysis; net-used anchors are not allocated bytes."""

import argparse
from bisect import bisect_left, bisect_right
import csv
import json
from math import ceil
from pathlib import Path


SCOPES = {0: "productUpdateBegin", 1: "productUpdateEnd", 2: "productLateBegin", 3: "productLateEnd",
          4: "probeLateBegin", 5: "probeLateEnd", 6: "beforeRender", 7: "cameraPreRender", 8: "cameraPostRender"}
UPDATE_SCOPE_ORDER = [0, *range(9, 36), 1]
UPDATE_PHASES = ["startup", "allocFrameBegin", "profileSetup", "window", "profileMarkWindow", "net",
                 "profileMarkNet", "session", "profileMarkSession", "ghosts", "profileMarkGhosts", "combat",
                 "profileMarkCombat", "vitals", "profileMarkVitals", "rooms", "profileMarkRooms", "world",
                 "profileMarkWorld", "ui", "profileMarkUi", "tail", "profileMarkTail", "postTail",
                 "profileFrame", "tickLog", "allocFrameEnd", "afterFrameEnd"]
UPDATE_SEGMENTS = dict(zip(zip(UPDATE_SCOPE_ORDER, UPDATE_SCOPE_ORDER[1:]), UPDATE_PHASES))
SCOPES.update({9: "allocFrameBeginBegin", 10: "allocFrameBeginEnd", 11: "profileBeginEnd",
               32: "profileFrameBegin", 33: "profileFrameEnd", 34: "allocFrameEndBegin", 35: "allocFrameEndEnd"})
for index, phase in enumerate(("Window", "Net", "Session", "Ghosts", "Combat", "Vitals", "Rooms", "World", "Ui", "Tail")):
    SCOPES[12 + index * 2] = "profileMark" + phase + "Begin"
    SCOPES[13 + index * 2] = "profileMark" + phase + "End"
ACTIVE_SCOPES = {1: "PumpReceive", 2: "UdpTransport.Receive", 4: "TickSession", 8: "NativeEnemyQuarantine.Suppress",
                 16: "ReleaseNativeQuarantineObstacles", 32: "TickEnemyGhosts", 64: "HandlePacket",
                 128: "HandleWorldEnvelope", 256: "HandleEnemySnap", 512: "HandleProjectileSnapshot",
                 1024: "TickProjectileSync", 2048: "TickProjectileReflectionTransport", 4096: "RefreshResourceTelemetry",
                 8192: "AuthoredAudioDeliveryWire.Validate"}


def scope_names(event):
    mask = event.get("activeScopes")
    return None if mask is None else [name for flag, name in ACTIVE_SCOPES.items() if mask & flag]


def read_table(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]


def distribution(values):
    if not values:
        return None
    ordered = sorted(values)
    return {"count": len(ordered), "mean": sum(ordered) / len(ordered),
        **{name: ordered[ceil(len(ordered) * fraction) - 1]
           for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))}, "max": ordered[-1]}


def collector_thread_cpu(events, samples, frequency, requested):
    if not requested:
        return {"status": "UNCOVERED(thread-cpu-not-recorded)", "cpuMs": None}
    if any(event["index"] not in samples for event in events):
        return {"status": "UNCOVERED(thread-cpu-samples)", "cpuMs": None}
    points = [samples[event["index"]] for event in events]
    if len({event["thread"] for event in events}) != 1:
        return {"status": "UNCOVERED(thread-cpu-mixed-thread)", "cpuMs": None}
    if any(point["valid"] != 1 for point in points):
        return {"status": "UNCOVERED(thread-cpu-api)", "cpuMs": None}
    if any(point["sampleEndTicks"] < point["sampleStartTicks"] or point["sampleStartTicks"] < event["ticks"]
           or point["kernel100ns"] < 0 or point["user100ns"] < 0 for event, point in zip(events, points)):
        return {"status": "UNCOVERED(thread-cpu-clock-or-counter)", "cpuMs": None}
    if any(later["sampleStartTicks"] < earlier["sampleEndTicks"]
           or later["kernel100ns"] < earlier["kernel100ns"] or later["user100ns"] < earlier["user100ns"]
           for earlier, later in zip(points, points[1:])):
        return {"status": "UNCOVERED(thread-cpu-order)", "cpuMs": None}
    kernel = (points[-1]["kernel100ns"] - points[0]["kernel100ns"]) / 10000
    user = (points[-1]["user100ns"] - points[0]["user100ns"]) / 10000
    wall = (events[-1]["ticks"] - events[0]["ticks"]) * 1000 / frequency
    phase_cpu = None
    if [event["kind"] for event in events] == list(range(6)):
        phase_cpu = dict(zip(("preMark", "mark", "markToReclaim", "reclaim", "postReclaim"),
            [(later["kernel100ns"] + later["user100ns"] - earlier["kernel100ns"] - earlier["user100ns"]) / 10000
             for earlier, later in zip(points, points[1:])]))
    return {"status": "OBSERVED(callback-thread-cpu)", "cpuMs": kernel + user,
        "kernelMs": kernel, "userMs": user, "collectorWallMs": wall, "signedWallMinusCpuMs": wall - kernel - user,
        "phaseCpuMs": phase_cpu,
        "maxSampleWallMs": max(point["sampleEndTicks"] - point["sampleStartTicks"] for point in points) * 1000 / frequency,
        "maxEventToSampleEndMs": max(point["sampleEndTicks"] - event["ticks"] for event, point in zip(events, points)) * 1000 / frequency,
        "limits": "GetThreadTimes accounts only the callback thread in 100ns units, not 100ns accuracy or all collector workers. Sampling boundaries differ from event QPC; costs and scheduler accounting resolution remain. Signed wall-minus-CPU is not exact off-CPU, independent STW or a heap-cause measurement."}


def analyze_role(source, role, frequency_windows=1, window_file="frame-timing-pair.json"):
    if frequency_windows not in (1, 4, 10):
        raise ValueError("INVALID(native-frequency-window-count)")
    status = json.loads((source / "native-gc-status.json").read_text(encoding="utf-8-sig"))
    if status["status"] != "RECORDED":
        return {"status": status["status"], "gcCycles": [], "frames": []}
    if status["gcEvents"] != status["gcWritten"] or status["marks"] != status["marksWritten"]:
        raise ValueError("UNCOVERED(native-buffer-truncation)")
    events = read_table(source / "native-gc-events.tsv")
    marks = read_table(source / "native-gc-marks.tsv")
    if len(events) != status["gcWritten"] or len(marks) != status["marksWritten"]:
        raise ValueError("UNCOVERED(native-table-count)")
    frequency = status["clockFrequency"]
    cpu_requested = status.get("threadCpuRequested", False)
    cpu_samples = {}
    if cpu_requested:
        recorded_cpu = read_table(source / "native-gc-thread-cpu.tsv")
        if len(recorded_cpu) != status["threadCpuWritten"] or status["threadCpuWritten"] != status["gcWritten"]:
            raise ValueError("UNCOVERED(thread-cpu-table-count)")
        if [point["index"] for point in recorded_cpu] != [event["index"] for event in events]:
            raise ValueError("UNCOVERED(thread-cpu-event-indices)")
        cpu_samples = {point["index"]: point for point in recorded_cpu}
    audio_inbox = status.get("audioInboxRequested", False)
    if frequency <= 0 or any(mark["sampleEndTicks"] < mark["ticks"] for mark in marks):
        raise ValueError("INVALID(native-clock-or-anchor)")
    receipt = json.loads((source / window_file).read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["frames"] != 120 + 3000 * frequency_windows:
        raise ValueError("UNCOVERED(native-pair-contract)")
    if [mark["ticks"] for mark in marks] != sorted(mark["ticks"] for mark in marks):
        raise ValueError("INVALID(native-mark-order)")
    late = [mark for mark in marks if mark["scope"] == 4]
    mark_ticks = [mark["ticks"] for mark in marks]
    begin_frame = receipt["firstFrame"] + 120
    final_frame = receipt["lastFrame"]
    retained = [mark for mark in late if begin_frame <= mark["frame"] <= final_frame]
    if [mark["frame"] for mark in retained] != list(range(begin_frame, final_frame + 1)):
        raise ValueError("UNCOVERED(native-late-mark-frames)")
    if not any(mark["frame"] == begin_frame - 1 for mark in late):
        raise ValueError("UNCOVERED(native-first-late-anchor)")
    with (source / "frame-times.tsv").open(encoding="utf-8-sig", newline="") as stream:
        rows = {int(row["frame"]): row for row in csv.DictReader(stream, delimiter="\t")}
    milliseconds = lambda ticks: ticks * 1000 / frequency
    event_scope_names = lambda event: ["AuthoredAudioDeliveryInbox.Receive" if audio_inbox
        and name == "AuthoredAudioDeliveryWire.Validate" else name for name in scope_names(event)] \
        if scope_names(event) is not None else None
    cycles = []
    current = None
    missing = []
    for event in sorted(events, key=lambda event: event["ticks"]):
        if event["kind"] == 0:
            if current is not None:
                missing.append("overlapping-collector-start")
            current = {"startTicks": event["ticks"], "generation": event["generation"],
                       "startThread": event["thread"], "activeAtStart": event_scope_names(event), "events": [event]}
        elif current is not None:
            current["events"].append(event)
            if event["kind"] == 5:
                current["endTicks"] = event["ticks"]
                current["endThread"] = event["thread"]
                current["activeAtEnd"] = event_scope_names(event)
                current["collectorMs"] = milliseconds(event["ticks"] - current["startTicks"])
                current["threadCpuTiming"] = collector_thread_cpu(current["events"], cpu_samples, frequency, cpu_requested)
                phase_events = [item for item in current["events"] if item["kind"] <= 5]
                phase_missing = []
                if [item["kind"] for item in phase_events] != list(range(6)):
                    phase_missing.append("collector-phase-boundaries")
                if len({item["thread"] for item in phase_events}) != 1:
                    phase_missing.append("collector-phase-thread")
                if len({item["generation"] for item in phase_events}) != 1:
                    phase_missing.append("collector-phase-generation")
                current["collectorPhaseTiming"] = {"status": "UNCOVERED(" + ",".join(phase_missing) + ")"
                    if phase_missing else "OBSERVED", "phaseMs": None, "markFraction": None,
                    "segmentTickSum": None, "collectorTickDelta": event["ticks"] - current["startTicks"]}
                if not phase_missing:
                    phase_ticks = [later["ticks"] - earlier["ticks"]
                                   for earlier, later in zip(phase_events, phase_events[1:])]
                    timing = current["collectorPhaseTiming"]
                    timing["phaseMs"] = dict(zip(("preMark", "mark", "markToReclaim", "reclaim", "postReclaim"),
                                                map(milliseconds, phase_ticks)))
                    timing["segmentTickSum"] = sum(phase_ticks)
                    timing["markFraction"] = phase_ticks[1] / timing["collectorTickDelta"] \
                        if timing["collectorTickDelta"] else None
                stop = next((item["ticks"] for item in current["events"] if item["kind"] == 6), None)
                restart = next((item["ticks"] for item in current["events"] if item["kind"] == 9), None)
                current["stopWorldEnvelopeMs"] = milliseconds(restart - stop) if stop is not None and restart is not None else None
                preceding = bisect_left(mark_ticks, current["startTicks"]) - 1
                following = bisect_left(mark_ticks, current["endTicks"])
                current["heapAnchors"] = {}
                if preceding >= 0:
                    anchor = marks[preceding]
                    current["heapAnchors"]["before"] = {"ticks": anchor["ticks"], "sampleEndTicks": anchor["sampleEndTicks"],
                        "usedBytes": anchor["usedBytes"], "capacityBytes": anchor["capacityBytes"],
                        "scope": SCOPES[anchor["scope"]], "frame": anchor["frame"],
                        "gapToGcStartMs": milliseconds(current["startTicks"] - anchor["sampleEndTicks"])}
                if following < len(marks):
                    anchor = marks[following]
                    current["heapAnchors"]["after"] = {"ticks": anchor["ticks"], "sampleEndTicks": anchor["sampleEndTicks"],
                        "usedBytes": anchor["usedBytes"], "capacityBytes": anchor["capacityBytes"],
                        "scope": SCOPES[anchor["scope"]], "frame": anchor["frame"],
                        "gapAfterGcEndMs": milliseconds(anchor["ticks"] - current["endTicks"])}
                cycles.append(current)
                current = None
        else:
            missing.append("collector-start-outside-recording")
    if current is not None:
        missing.append("collector-end-outside-recording")
    frames = []
    phase_totals = {name: {"segments": 0, "wallMs": 0, "netUsedBytes": 0, "positiveNetUsedBytes": 0,
                          "negativeSegments": 0, "collectorOverlapMs": 0}
                    for name in ("productUpdate", "productLate", "probeLate", "cameraCallbacks", "betweenBoundaryResidual")}
    by_frame = {mark["frame"]: mark for mark in late}
    update_marks = {}
    for mark in marks:
        if mark["scope"] in UPDATE_SCOPE_ORDER:
            update_marks.setdefault(mark["frame"], []).append(mark)
    update_phases = status.get("updatePhasesRequested", False)
    phase_frames = range(begin_frame, final_frame + 1)
    if update_phases and any([mark["scope"] for mark in update_marks.get(frame, [])] != UPDATE_SCOPE_ORDER
                             or len({mark["thread"] for mark in update_marks.get(frame, [])}) != 1 for frame in phase_frames):
        missing.append("update-phase-boundaries")
    update_phase_totals = {name: {"segments": 0, "wallMs": 0, "netUsedBytes": 0, "positiveNetUsedBytes": 0,
                                 "negativeSegments": 0, "collectorOverlapMs": 0} for name in UPDATE_PHASES}
    for endpoint in retained:
        previous = by_frame[endpoint["frame"] - 1]
        if endpoint["sourceTicks"] <= previous["sourceTicks"]:
            raise ValueError("INVALID(source-late-clock)")
        probes = marks[bisect_left(mark_ticks, previous["ticks"]):bisect_right(mark_ticks, endpoint["ticks"])]
        if probes[0] != previous or probes[-1] != endpoint:
            raise ValueError("UNCOVERED(non-closing-native-anchor)")
        segments = []
        for earlier, later in zip(probes, probes[1:]):
            category = "betweenBoundaryResidual"
            update_phase = None
            if earlier["frame"] == later["frame"] and earlier["thread"] == later["thread"]:
                category = {(0, 1): "productUpdate", (2, 3): "productLate", (4, 5): "probeLate"}.get(
                    (earlier["scope"], later["scope"]), category)
                if earlier["scope"] == 7 and later["scope"] == 8 and earlier["camera"] == later["camera"]:
                    category = "cameraCallbacks"
                if update_phases:
                    boundaries = update_marks.get(earlier["frame"], [])
                    if boundaries and boundaries[0]["scope"] == 0 and boundaries[-1]["scope"] == 1 \
                            and boundaries[0]["ticks"] <= earlier["ticks"] <= later["ticks"] <= boundaries[-1]["ticks"]:
                        category = "productUpdate"
                        update_phase = UPDATE_SEGMENTS.get((earlier["scope"], later["scope"]))
            segments.append({"from": SCOPES[earlier["scope"]], "to": SCOPES[later["scope"]],
                "fromTicks": earlier["ticks"], "toTicks": later["ticks"],
                "category": category, "fromThread": earlier["thread"], "toThread": later["thread"],
                "wallMs": milliseconds(later["ticks"] - earlier["ticks"]),
                "netUsedBytes": later["usedBytes"] - earlier["usedBytes"],
                "updatePhase": update_phase,
                "fromCamera": earlier["camera"], "toCamera": later["camera"]})
            if not update_phases or category != "productUpdate":
                aggregate = phase_totals[category]
                aggregate["segments"] += 1
                aggregate["wallMs"] += segments[-1]["wallMs"]
                aggregate["netUsedBytes"] += segments[-1]["netUsedBytes"]
                aggregate["positiveNetUsedBytes"] += max(segments[-1]["netUsedBytes"], 0)
                aggregate["negativeSegments"] += segments[-1]["netUsedBytes"] < 0
            if update_phase is not None:
                aggregate = update_phase_totals[update_phase]
                aggregate["segments"] += 1
                aggregate["wallMs"] += segments[-1]["wallMs"]
                aggregate["netUsedBytes"] += segments[-1]["netUsedBytes"]
                aggregate["positiveNetUsedBytes"] += max(segments[-1]["netUsedBytes"], 0)
                aggregate["negativeSegments"] += segments[-1]["netUsedBytes"] < 0
        if update_phases:
            boundaries = update_marks.get(endpoint["frame"], [])
            if boundaries and boundaries[0]["scope"] == 0 and boundaries[-1]["scope"] == 1:
                aggregate = phase_totals["productUpdate"]
                net_used = boundaries[-1]["usedBytes"] - boundaries[0]["usedBytes"]
                aggregate["segments"] += 1
                aggregate["wallMs"] += milliseconds(boundaries[-1]["ticks"] - boundaries[0]["ticks"])
                aggregate["netUsedBytes"] += net_used
                aggregate["positiveNetUsedBytes"] += max(net_used, 0)
                aggregate["negativeSegments"] += net_used < 0
        native_delta = endpoint["ticks"] - previous["ticks"]
        frame_ms = milliseconds(endpoint["sourceTicks"] - previous["sourceTicks"])
        reference = rows[endpoint["frame"]]
        if reference["loading"] != "False" or abs(frame_ms - float(reference["deltaMs"])) > .002:
            raise ValueError("INVALID(native-late-versus-frame-table)")
        overlapping = []
        for cycle in cycles:
            overlap = min(cycle["endTicks"], endpoint["sourceTicks"]) - max(cycle["startTicks"], previous["sourceTicks"])
            if overlap > 0:
                contribution = {"startTicks": cycle["startTicks"], "collectorMs": cycle["collectorMs"],
                    "overlapMs": milliseconds(overlap), "startThread": cycle["startThread"],
                    "sameThreadAsLateAnchor": cycle["startThread"] == previous["thread"] == endpoint["thread"],
                    "activeAtStart": cycle["activeAtStart"], "activeAtEnd": cycle["activeAtEnd"],
                    "stopWorldEnvelopeMs": cycle["stopWorldEnvelopeMs"],
                    "fullyInsideFrameWindow": cycle["startTicks"] >= previous["sourceTicks"]
                        and cycle["endTicks"] <= endpoint["sourceTicks"],
                    "crossesFrameStart": cycle["startTicks"] < previous["sourceTicks"],
                    "crossesFrameEnd": cycle["endTicks"] > endpoint["sourceTicks"],
                    "stageOverlaps": [{"from": segment["from"], "to": segment["to"],
                        "category": segment["category"],
                         "updatePhase": segment["updatePhase"],
                        "overlapMs": milliseconds(min(segment["toTicks"], cycle["endTicks"])
                            - max(segment["fromTicks"], cycle["startTicks"]))}
                        for segment in segments if min(segment["toTicks"], cycle["endTicks"])
                            > max(segment["fromTicks"], cycle["startTicks"])]}
                overlapping.append(contribution)
                for stage in contribution["stageOverlaps"]:
                    phase_totals[stage["category"]]["collectorOverlapMs"] += stage["overlapMs"]
                    if stage["updatePhase"] is not None:
                        update_phase_totals[stage["updatePhase"]]["collectorOverlapMs"] += stage["overlapMs"]
        frames.append({"frame": endpoint["frame"], "wallMs": frame_ms,
            "nativeAnchorMs": milliseconds(native_delta), "nativeMinusSourceMs": milliseconds(native_delta) - frame_ms,
            "tableHeapBytes": int(reference["heapBytes"]), "anchorUsedBytes": endpoint["usedBytes"],
            "capacityBytes": endpoint["capacityBytes"], "netUsedBytes": endpoint["usedBytes"] - previous["usedBytes"],
            "anchorSampleMs": milliseconds(endpoint["sampleEndTicks"] - endpoint["ticks"]),
            "segments": segments, "segmentNetSumBytes": sum(segment["netUsedBytes"] for segment in segments),
            "segmentTickSum": sum(segment["toTicks"] - segment["fromTicks"] for segment in segments),
            "nativeTickDelta": native_delta,
            "gc": overlapping})
    if any(frame["segmentNetSumBytes"] != frame["netUsedBytes"] for frame in frames):
        raise ValueError("INVALID(native-net-ledger-not-closed)")
    if any(frame["segmentTickSum"] != frame["nativeTickDelta"] for frame in frames):
        raise ValueError("INVALID(native-time-ledger-not-closed)")
    for cycle in cycles:
        owner = next((frame for frame in frames if frame["frame"] < final_frame
                      and frame["segments"][0]["fromTicks"] <= cycle["startTicks"]
                      < frame["segments"][-1]["toTicks"]), None)
        if owner is None:
            cycle["frameOwnership"] = {"status": "UNCOVERED(collector-start-not-in-frame-window)"}
            continue
        cycle["frameOwnership"] = {"status": "OBSERVED", "frame": owner["frame"],
            "startAnchor": next(segment["from"] for segment in owner["segments"]
                if segment["fromTicks"] <= cycle["startTicks"] < segment["toTicks"]),
            "endAnchor": ("inside-frame" if cycle["endTicks"] <= owner["segments"][-1]["toTicks"] else
                "after-frame-window"),
            "crossesFrame": cycle["endTicks"] > owner["segments"][-1]["toTicks"],
            "startToFrameEndMs": milliseconds(max(0, owner["segments"][-1]["toTicks"] - cycle["startTicks"]))
                if cycle["endTicks"] > owner["segments"][-1]["toTicks"] else 0.0}
    marked_cycles = [cycle for cycle in cycles if cycle["endTicks"] > by_frame[begin_frame - 1]["sourceTicks"]
                     and cycle["startTicks"] < retained[-1]["sourceTicks"]]
    update_closed_frames = 0
    if update_phases:
        for frame in frames:
            boundaries = update_marks.get(frame["frame"], [])
            parts = [segment for segment in frame["segments"] if segment["updatePhase"] is not None]
            if [mark["scope"] for mark in boundaries] == UPDATE_SCOPE_ORDER and len(parts) == len(UPDATE_PHASES) \
                    and sum(part["toTicks"] - part["fromTicks"] for part in parts) == boundaries[-1]["ticks"] - boundaries[0]["ticks"] \
                    and sum(part["netUsedBytes"] for part in parts) == boundaries[-1]["usedBytes"] - boundaries[0]["usedBytes"]:
                update_closed_frames += 1
        if update_closed_frames != len(frames):
            missing.append("update-phase-ledger-not-closed")
    counter_columns = all(key in rows[frame] for frame in range(begin_frame - 1, final_frame + 1)
                          for key in ("gc0", "gc1", "gc2"))
    non_gc_timing = {"status": "UNCOVERED(frame-counter-columns)", "thresholdMs": 25,
                     "frameMs": None, "tailFrames": None}
    if counter_columns:
        counter_frames = {frame for frame in range(begin_frame, final_frame + 1)
            if any(int(rows[frame][key]) != int(rows[frame - 1][key]) for key in ("gc0", "gc1", "gc2"))}
        non_gc = [frame for frame in frames if not frame["gc"] and frame["frame"] not in counter_frames]
        tail_frames = []
        for frame in non_gc:
            if frame["wallMs"] <= 25:
                continue
            categories = {name: sum(segment["wallMs"] for segment in frame["segments"]
                                   if segment["category"] == name) for name in phase_totals}
            phases = {name: sum(segment["wallMs"] for segment in frame["segments"]
                               if segment["updatePhase"] == name) for name in UPDATE_PHASES} if update_phases else None
            tail_frames.append({"frame": frame["frame"], "wallMs": frame["wallMs"],
                "nativeAnchorMs": frame["nativeAnchorMs"], "nativeMinusSourceMs": frame["nativeMinusSourceMs"],
                "categoryMs": categories, "updatePhaseMs": phases})
        non_gc_timing = {"status": "UNCOVERED(native-recording-coverage)" if missing else "OBSERVED(native-and-counter-filter)",
            "thresholdMs": 25, "frameMs": distribution([frame["wallMs"] for frame in non_gc]),
            "counterChangedFrames": sorted(counter_frames),
            "nativeCollectorFrames": [frame["frame"] for frame in frames if frame["gc"]],
            "tailCount": len(tail_frames), "tailFrames": tail_frames,
            "tailCategoryMs": {name: distribution([frame["categoryMs"][name] for frame in tail_frames])
                               for name in phase_totals},
            "tailUpdatePhaseMs": {name: distribution([frame["updatePhaseMs"][name] for frame in tail_frames])
                                  for name in UPDATE_PHASES} if update_phases else None}
    return {"status": "UNCOVERED(" + ",".join(sorted(set(missing))) + ")" if missing else "OBSERVED", "role": role,
        "firstFrame": begin_frame, "lastFrame": final_frame, "analyzedFrames": len(frames),
        "gcCycles": marked_cycles, "over50": sum(frame["wallMs"] > 50 for frame in frames),
        "over100": sum(frame["wallMs"] > 100 for frame in frames),
        "longFrames": [frame for frame in frames if frame["wallMs"] > 50],
        "gcFrames": [frame for frame in frames if frame["gc"]],
        "nativeNetLedgerClosedFrames": len(frames),
        "nativeTimeLedgerClosedFrames": len(frames), "phaseTotals": phase_totals,
        "updatePhasesRequested": update_phases, "updatePhaseClosedFrames": update_closed_frames,
        "updatePhaseTotals": update_phase_totals if update_phases else None,
        "activeScopeCalls": status.get("activeScopeCalls"),
        "maxAnchorSampleMs": max(frame["anchorSampleMs"] for frame in frames),
        "maxAllMarkSampleMs": max(milliseconds(mark["sampleEndTicks"] - mark["ticks"]) for mark in marks),
        "totalMarkSampleMs": sum(milliseconds(mark["sampleEndTicks"] - mark["ticks"]) for mark in marks),
        "maxAbsNativeMinusSourceMs": max(abs(frame["nativeMinusSourceMs"]) for frame in frames),
        "anchorCapacityMin": min(frame["capacityBytes"] for frame in frames),
        "anchorCapacityMax": max(frame["capacityBytes"] for frame in frames),
        "nonGcTiming": non_gc_timing,
        "limits": ["Collector START-to-END is a collector envelope, not necessarily an independent main-thread stop-world pause.",
            "Mark/reclaim timings require complete same-thread/generation event boundaries; missing phases remain uncovered independently of the collector envelope.",
            "A dominant mark interval does not measure live bytes, allocation origins or fragmentation, and a short reclaim interval does not exclude fragmentation effects on marking.",
            "Stop-world envelope exists only when actual PRE_STOP_WORLD and POST_START_WORLD events are present.",
            "Heap anchors are native net-used endpoints, not allocated bytes or reachable live set.",
            "Active scopes identify the instrumented method executing at the GC callback, not cumulative allocation origins.",
            "Scope calls cover the full recording period, including warmup/boundary-edge calls and empty Receive returns, not physical datagrams.",
            "Adjacent native marks close arithmetically; source-Late timestamps and heap sample instants have measured offsets.",
            "Product Update/Late are plugin methods, not all engine Update/Late work; all unmarked gaps remain explicit residual.",
            "Update subdivisions are adjacent boundary intervals, including interop and product diagnostic costs, not exclusive allocated bytes.",
            "Camera intervals retain instance IDs and do not imply only the main camera or pure GPU rendering.",
            "Non-GC timing excludes both native collector-overlap frames and adjacent counter changes; its categories are wall intervals, not CPU-time or causal attribution.",
            "No same-tick host/client pairing or product improvement is asserted."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--frequency-windows", type=int, choices=(1, 4, 10), default=1)
    parser.add_argument("--window-file", choices=("frame-timing-pair.json", "fullrun-heap-window.json"),
                        default="frame-timing-pair.json")
    arguments = parser.parse_args()
    result = {"status": "OBSERVED", "productAcceptance": False,
              "roles": {role: analyze_role(arguments.directory / role, role, arguments.frequency_windows,
                                           arguments.window_file) for role in ("A", "B")}}
    if any(role["status"] != "OBSERVED" for role in result["roles"].values()):
        result["status"] = "UNCOVERED(native-gc-role)"
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], arguments.output)


if __name__ == "__main__":
    main()
