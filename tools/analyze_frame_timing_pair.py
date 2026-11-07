"""复算双端首层固定帧窗；诊断量具对照不是产品优化验收。"""

import argparse
import csv
import json
from math import ceil
from pathlib import Path


FRAME_COLUMNS = "seconds deltaMs frame loading wallClock clockText gc0 gc1 gc2 heapBytes heapSizeBytes".split()
STATE_FIELDS = "floor scene room character playerX playerY playerZ cameraX cameraY cameraZ cameraSize health targetFrameRate vSyncCount".split()


def analyze(directory):
    runtime = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    finalization = json.loads((directory / "process-finalization.json").read_text(encoding="utf-8-sig"))
    if runtime["status"] != "RECORDED" or runtime["frameTimingPair"] is not True or runtime["productAcceptance"] is not False:
        raise ValueError("INVALID(pair-recording-status)")
    if runtime["roles"] != ["A", "B"] or runtime["pairFrames"] != 3120:
        raise ValueError("INVALID(pair-window-contract): requires A/B and 120+3000 frames")
    if finalization["failures"]:
        raise ValueError("UNCOVERED(owned-process-finalization)")
    roles = {}
    for role in runtime["roles"]:
        source = directory / role
        receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
        start = json.loads((source / "frame-timing-pair-start.json").read_text(encoding="utf-8-sig"))
        end = json.loads((source / "frame-timing-pair-end.json").read_text(encoding="utf-8-sig"))
        if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["productAcceptance"] is not False:
            raise ValueError(f"INVALID(role-recording-status): {role}")
        if receipt["frames"] != 3120 or receipt["firstFrame"] != start["frame"] + 1 or receipt["lastFrame"] != end["frame"] - 1:
            raise ValueError(f"INVALID(recording-boundaries): {role}")
        for state in (start, end):
            if state["isClient"] != (role == "B") or not state["sessionStarted"] or state["floor"] != 1:
                raise ValueError(f"INVALID(product-role-or-floor): {role}")
            if state["loading"] or state["foyer"] or state["inputOverridden"]:
                raise ValueError(f"INVALID(scene-not-ready): {role}")
            if state["targetFrameRate"] != runtime["pairFrameRate"] or state["vSyncCount"] != 0:
                raise ValueError(f"INVALID(frame-rate-contract): {role}")
        if any(start[field] != end[field] for field in STATE_FIELDS):
            raise ValueError(f"INVALID(changed-scenario): {role}")
        with (source / "frame-times.tsv").open(encoding="utf-8-sig", newline="") as stream:
            table = csv.DictReader(stream, delimiter="\t")
            if table.fieldnames != FRAME_COLUMNS:
                raise ValueError(f"INVALID(frame-schema): {role}")
            window = [row for row in table if receipt["firstFrame"] <= int(row["frame"]) <= receipt["lastFrame"]]
        if [int(row["frame"]) for row in window] != list(range(receipt["firstFrame"], receipt["lastFrame"] + 1)) or len(window) != 3120:
            raise ValueError(f"UNCOVERED(nonconsecutive-or-short-window): {role}")
        if any(row["loading"] != "False" for row in window):
            raise ValueError(f"INVALID(loading-inside-fixed-window): {role}")
        selected = window[120:]
        intervals = sorted(float(row["deltaMs"]) for row in selected)
        before = window[119]
        long_frames = []
        for row in selected:
            if float(row["deltaMs"]) > 50:
                long_frames.append({"frame": int(row["frame"]), "wallMs": float(row["deltaMs"]),
                    "gcDelta": [int(row[key]) - int(before[key]) for key in ("gc0", "gc1", "gc2")],
                    "netHeapBytes": int(row["heapBytes"]) - int(before["heapBytes"])})
            before = row
        roles[role] = {
            "firstFrame": receipt["firstFrame"], "lastFrame": receipt["lastFrame"], "windowFrames": len(window),
            "warmupFrames": 120, "analyzedFrames": len(selected), "loadingFrames": 0,
            "scenario": {field: start[field] for field in STATE_FIELDS},
            "startUtc": start["observedUtc"], "endUtc": end["observedUtc"],
            "frameMs": {"mean": sum(intervals) / len(intervals),
                **{name: intervals[ceil(len(intervals) * fraction) - 1] for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))},
                "max": intervals[-1]},
            "over50": sum(value > 50 for value in intervals), "over100": sum(value > 100 for value in intervals),
            "gcDeltas": [int(selected[-1][key]) - int(window[119][key]) for key in ("gc0", "gc1", "gc2")],
            "netHeapBytes": int(selected[-1]["heapBytes"]) - int(window[119]["heapBytes"]),
            "heapCapacityStart": int(window[119]["heapSizeBytes"]), "heapCapacityEnd": int(selected[-1]["heapSizeBytes"]),
            "longFrames": long_frames}
    if roles["A"]["scenario"] != roles["B"]["scenario"]:
        raise ValueError("INVALID(different-peer-scenarios)")
    return {"status": "OBSERVED", "directory": str(directory), "productAcceptance": False,
        "scope": "Current product first-floor idle host/client frame baseline; not combat, Steam or an optimization result",
        "observer": {"recoveryTrace": runtime["recoveryTraceRequested"],
            "phaseTrace": runtime["captureEnv"]["ETGM_PHASE_TRACE"] == "1"},
        "roles": roles,
        "limits": ["Each peer uses its own exact consecutive frame window; no same-tick or WINDOW pairing is claimed.",
            "State receipts are boundary snapshots, not proof that every scene property stayed constant inside the window.",
            "frame-times uses adjacent probe Late entry timestamps; recovery and phase clocks must not be substituted by frame labels.",
            "Heap is signed net-used change, not allocated bytes; gc0/1/2 are reported separately and not summed.",
            "UNCOVERED(full-frame-heap-ledger): Update/Late/render heap and GC anchors are not all present.",
            "Observer on/off measurements are not product fixes; missing trace files in an off arm are expected."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    arguments = parser.parse_args()
    result = analyze(arguments.directory)
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(result["status"], arguments.output)


if __name__ == "__main__":
    main()
