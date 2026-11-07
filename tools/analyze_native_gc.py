"""Direct Mono collector-event analysis; net-used anchors are not allocated bytes."""

import argparse
from bisect import bisect_left, bisect_right
import csv
import json
from pathlib import Path


SCOPES = {0: "productUpdateBegin", 1: "productUpdateEnd", 2: "productLateBegin", 3: "productLateEnd",
          4: "probeLateBegin", 5: "probeLateEnd", 6: "beforeRender", 7: "cameraPreRender", 8: "cameraPostRender"}
ACTIVE_SCOPES = {1: "PumpReceive", 2: "UdpTransport.Receive", 4: "TickSession", 8: "NativeEnemyQuarantine.Suppress",
                 16: "ReleaseNativeQuarantineObstacles", 32: "TickEnemyGhosts", 64: "HandlePacket",
                 128: "HandleWorldEnvelope", 256: "HandleEnemySnap", 512: "HandleProjectileSnapshot"}


def scope_names(event):
    mask = event.get("activeScopes")
    return None if mask is None else [name for flag, name in ACTIVE_SCOPES.items() if mask & flag]


def read_table(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]


def analyze_role(source, role):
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
    if frequency <= 0 or any(mark["sampleEndTicks"] < mark["ticks"] for mark in marks):
        raise ValueError("INVALID(native-clock-or-anchor)")
    receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["frames"] != 3120:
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
    cycles = []
    current = None
    missing = []
    for event in sorted(events, key=lambda event: event["ticks"]):
        if event["kind"] == 0:
            if current is not None:
                missing.append("overlapping-collector-start")
            current = {"startTicks": event["ticks"], "generation": event["generation"],
                       "startThread": event["thread"], "activeAtStart": scope_names(event), "events": [event]}
        elif current is not None:
            current["events"].append(event)
            if event["kind"] == 5:
                current["endTicks"] = event["ticks"]
                current["endThread"] = event["thread"]
                current["activeAtEnd"] = scope_names(event)
                current["collectorMs"] = milliseconds(event["ticks"] - current["startTicks"])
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
            if earlier["frame"] == later["frame"] and earlier["thread"] == later["thread"]:
                category = {(0, 1): "productUpdate", (2, 3): "productLate", (4, 5): "probeLate"}.get(
                    (earlier["scope"], later["scope"]), category)
                if earlier["scope"] == 7 and later["scope"] == 8 and earlier["camera"] == later["camera"]:
                    category = "cameraCallbacks"
            segments.append({"from": SCOPES[earlier["scope"]], "to": SCOPES[later["scope"]],
                "fromTicks": earlier["ticks"], "toTicks": later["ticks"],
                "category": category, "fromThread": earlier["thread"], "toThread": later["thread"],
                "wallMs": milliseconds(later["ticks"] - earlier["ticks"]),
                "netUsedBytes": later["usedBytes"] - earlier["usedBytes"],
                "fromCamera": earlier["camera"], "toCamera": later["camera"]})
            aggregate = phase_totals[category]
            aggregate["segments"] += 1
            aggregate["wallMs"] += segments[-1]["wallMs"]
            aggregate["netUsedBytes"] += segments[-1]["netUsedBytes"]
            aggregate["positiveNetUsedBytes"] += max(segments[-1]["netUsedBytes"], 0)
            aggregate["negativeSegments"] += segments[-1]["netUsedBytes"] < 0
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
                    "stageOverlaps": [{"from": segment["from"], "to": segment["to"],
                        "category": segment["category"],
                        "overlapMs": milliseconds(min(segment["toTicks"], cycle["endTicks"])
                            - max(segment["fromTicks"], cycle["startTicks"]))}
                        for segment in segments if min(segment["toTicks"], cycle["endTicks"])
                            > max(segment["fromTicks"], cycle["startTicks"])]}
                overlapping.append(contribution)
                for stage in contribution["stageOverlaps"]:
                    phase_totals[stage["category"]]["collectorOverlapMs"] += stage["overlapMs"]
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
    marked_cycles = [cycle for cycle in cycles if cycle["endTicks"] > by_frame[begin_frame - 1]["sourceTicks"]
                     and cycle["startTicks"] < retained[-1]["sourceTicks"]]
    return {"status": "UNCOVERED(" + ",".join(sorted(set(missing))) + ")" if missing else "OBSERVED", "role": role,
        "firstFrame": begin_frame, "lastFrame": final_frame, "analyzedFrames": len(frames),
        "gcCycles": marked_cycles, "over50": sum(frame["wallMs"] > 50 for frame in frames),
        "over100": sum(frame["wallMs"] > 100 for frame in frames),
        "longFrames": [frame for frame in frames if frame["wallMs"] > 50],
        "gcFrames": [frame for frame in frames if frame["gc"]],
        "nativeNetLedgerClosedFrames": len(frames),
        "nativeTimeLedgerClosedFrames": len(frames), "phaseTotals": phase_totals,
        "activeScopeCalls": status.get("activeScopeCalls"),
        "maxAnchorSampleMs": max(frame["anchorSampleMs"] for frame in frames),
        "maxAllMarkSampleMs": max(milliseconds(mark["sampleEndTicks"] - mark["ticks"]) for mark in marks),
        "totalMarkSampleMs": sum(milliseconds(mark["sampleEndTicks"] - mark["ticks"]) for mark in marks),
        "maxAbsNativeMinusSourceMs": max(abs(frame["nativeMinusSourceMs"]) for frame in frames),
        "anchorCapacityMin": min(frame["capacityBytes"] for frame in frames),
        "anchorCapacityMax": max(frame["capacityBytes"] for frame in frames),
        "limits": ["Collector START-to-END is a collector envelope, not necessarily an independent main-thread stop-world pause.",
            "Stop-world envelope exists only when actual PRE_STOP_WORLD and POST_START_WORLD events are present.",
            "Heap anchors are native net-used endpoints, not allocated bytes or reachable live set.",
            "Active scopes identify the instrumented method executing at the GC callback, not cumulative allocation origins.",
            "Scope calls cover the full recording period, including warmup/boundary-edge calls and empty Receive returns, not physical datagrams.",
            "Adjacent native marks close arithmetically; source-Late timestamps and heap sample instants have measured offsets.",
            "Product Update/Late are plugin methods, not all engine Update/Late work; all unmarked gaps remain explicit residual.",
            "Camera intervals retain instance IDs and do not imply only the main camera or pure GPU rendering.",
            "No same-tick host/client pairing or product improvement is asserted."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    arguments = parser.parse_args()
    result = {"status": "OBSERVED", "productAcceptance": False,
              "roles": {role: analyze_role(arguments.directory / role, role) for role in ("A", "B")}}
    if any(role["status"] != "OBSERVED" for role in result["roles"].values()):
        result["status"] = "UNCOVERED(native-gc-role)"
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], arguments.output)


if __name__ == "__main__":
    main()
