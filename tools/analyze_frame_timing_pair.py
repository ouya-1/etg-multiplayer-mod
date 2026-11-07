"""复算双端首层固定帧窗；诊断量具对照不是产品优化验收。"""

import argparse
import csv
import json
from math import ceil
from pathlib import Path


FRAME_COLUMNS = "seconds deltaMs frame loading wallClock clockText gc0 gc1 gc2 heapBytes heapSizeBytes".split()
STATE_FIELDS = "floor scene room character playerX playerY playerZ cameraX cameraY cameraZ cameraSize health targetFrameRate vSyncCount".split()
COMBAT_STATE_FIELDS = "floor scene room character cameraSize targetFrameRate vSyncCount".split()
COMBAT_COLUMNS = "frame isClient sessionStarted loading sameRoom inputOverridden dead ghost health initialActorsAlive nativeAiEnabled projectileStates".split()


def analyze(directory):
    runtime = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    finalization = json.loads((directory / "process-finalization.json").read_text(encoding="utf-8-sig"))
    if runtime["status"] != "RECORDED" or runtime["frameTimingPair"] is not True or runtime["productAcceptance"] is not False:
        raise ValueError("INVALID(pair-recording-status)")
    if runtime["roles"] != ["A", "B"] or runtime["pairFrames"] != 3120:
        raise ValueError("INVALID(pair-window-contract): requires A/B and 120+3000 frames")
    if finalization["failures"]:
        raise ValueError("UNCOVERED(owned-process-finalization)")
    scenario = runtime.get("pairScenario", "Idle")
    if scenario not in ("Idle", "Combat"):
        raise ValueError("INVALID(unknown-pair-scenario)")
    state_fields = COMBAT_STATE_FIELDS if scenario == "Combat" else STATE_FIELDS
    roles = {}
    for role in runtime["roles"]:
        source = directory / role
        receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
        start = json.loads((source / "frame-timing-pair-start.json").read_text(encoding="utf-8-sig"))
        end = json.loads((source / "frame-timing-pair-end.json").read_text(encoding="utf-8-sig"))
        if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["productAcceptance"] is not False:
            raise ValueError(f"INVALID(role-recording-status): {role}")
        if receipt.get("scenario", "Idle") != scenario:
            raise ValueError(f"INVALID(different-recording-scenario): {role}")
        if receipt["frames"] != 3120 or receipt["firstFrame"] != start["frame"] + 1 or receipt["lastFrame"] != end["frame"] - 1:
            raise ValueError(f"INVALID(recording-boundaries): {role}")
        for state in (start, end):
            if state["isClient"] != (role == "B") or not state["sessionStarted"] or state["floor"] != 1:
                raise ValueError(f"INVALID(product-role-or-floor): {role}")
            if state["loading"] or state["foyer"] or (scenario == "Idle" and state["inputOverridden"]):
                raise ValueError(f"INVALID(scene-not-ready): {role}")
            if state["targetFrameRate"] != runtime["pairFrameRate"] or state["vSyncCount"] != 0:
                raise ValueError(f"INVALID(frame-rate-contract): {role}")
        if any(start[field] != end[field] for field in state_fields):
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
                    "netHeapBytes": int(row["heapBytes"]) - int(before["heapBytes"]),
                    "usedHeapStartBytes": int(before["heapBytes"]), "usedHeapEndBytes": int(row["heapBytes"]),
                    "heapCapacityStartBytes": int(before["heapSizeBytes"]), "heapCapacityEndBytes": int(row["heapSizeBytes"])})
            before = row
        roles[role] = {
            "firstFrame": receipt["firstFrame"], "lastFrame": receipt["lastFrame"], "windowFrames": len(window),
            "warmupFrames": 120, "analyzedFrames": len(selected), "loadingFrames": 0,
            "scenario": {field: start[field] for field in state_fields},
            "boundaryStates": {"start": start, "end": end},
            "startUtc": start["observedUtc"], "endUtc": end["observedUtc"],
            "frameMs": {"mean": sum(intervals) / len(intervals),
                **{name: intervals[ceil(len(intervals) * fraction) - 1] for name, fraction in (("p50", .5), ("p95", .95), ("p99", .99))},
                "max": intervals[-1]},
            "over50": sum(value > 50 for value in intervals), "over100": sum(value > 100 for value in intervals),
            "gcDeltas": [int(selected[-1][key]) - int(window[119][key]) for key in ("gc0", "gc1", "gc2")],
            "netHeapBytes": int(selected[-1]["heapBytes"]) - int(window[119]["heapBytes"]),
            "heapCapacityStart": int(window[119]["heapSizeBytes"]), "heapCapacityEnd": int(selected[-1]["heapSizeBytes"]),
            "absoluteHeapBytes": {"usedMin": min(int(row["heapBytes"]) for row in selected),
                "usedMax": max(int(row["heapBytes"]) for row in selected),
                "usedStart": int(window[119]["heapBytes"]), "usedEnd": int(selected[-1]["heapBytes"]),
                "capacityMin": min(int(row["heapSizeBytes"]) for row in selected),
                "capacityMax": max(int(row["heapSizeBytes"]) for row in selected)},
            "longFrames": long_frames}
        if scenario == "Combat":
            with (source / "pair-combat-load.tsv").open(encoding="utf-8-sig", newline="") as stream:
                table = csv.DictReader(stream, delimiter="\t")
                if table.fieldnames != COMBAT_COLUMNS:
                    raise ValueError(f"INVALID(combat-load-schema): {role}")
                load = list(table)
            if [int(row["frame"]) for row in load] != list(range(receipt["firstFrame"], receipt["lastFrame"] + 1)):
                raise ValueError(f"UNCOVERED(nonconsecutive-combat-load): {role}")
            measured_load = load[120:]
            invalid_load = [int(row["frame"]) for row in measured_load if
                row["isClient"] != str(role == "B") or row["sessionStarted"] != "True" or row["loading"] != "False"
                or row["sameRoom"] != "True" or row["dead"] != "False" or row["ghost"] != "False"
                or row["inputOverridden"] != "False" or float(row["health"]) <= 0 or int(row["initialActorsAlive"]) <= 0
                or (role == "A" and int(row["nativeAiEnabled"]) <= 0) or (role == "B" and int(row["nativeAiEnabled"]) != 0)]
            roles[role]["combatLoad"] = {"status": "UNCOVERED(combat-load-or-life)" if invalid_load else "OBSERVED",
                "invalidFrames": len(invalid_load), "firstInvalidFrame": invalid_load[0] if invalid_load else None,
                "firstDeathOrGhostFrame": next((int(row["frame"]) for row in load if row["dead"] == "True" or row["ghost"] == "True"), None),
                "initialActorsAliveMin": min(int(row["initialActorsAlive"]) for row in measured_load),
                "initialActorsAliveMax": max(int(row["initialActorsAlive"]) for row in measured_load),
                "nativeAiEnabledMin": min(int(row["nativeAiEnabled"]) for row in measured_load),
                "nativeAiEnabledMax": max(int(row["nativeAiEnabled"]) for row in measured_load),
                "projectileStatesMin": min(int(row["projectileStates"]) for row in measured_load),
                "projectileStatesMax": max(int(row["projectileStates"]) for row in measured_load),
                "projectileStateNonzeroFrames": sum(int(row["projectileStates"]) > 0 for row in measured_load)}
            by_frame = {int(row["frame"]): row for row in measured_load}
            for sample in long_frames:
                sample["combatLoad"] = by_frame[sample["frame"]]
    if roles["A"]["scenario"] != roles["B"]["scenario"]:
        raise ValueError("INVALID(different-peer-scenarios)")
    valid_load = scenario == "Idle" or all(role["combatLoad"]["status"] == "OBSERVED" for role in roles.values())
    return {"status": "OBSERVED" if valid_load else "UNCOVERED(combat-load-or-life)", "directory": str(directory), "productAcceptance": False,
        "pairScenario": scenario,
        "scope": "Current product first-floor natural enemy/replica load reproduction; not Steam or an optimization result" if scenario == "Combat"
            else "Current product first-floor idle host/client frame baseline; not combat, Steam or an optimization result",
        "observer": {"recoveryTrace": runtime["recoveryTraceRequested"],
            "phaseTrace": runtime["captureEnv"]["ETGM_PHASE_TRACE"] == "1"},
        "roles": roles,
        "limits": ["Each peer uses its own exact consecutive frame window; no same-tick or WINDOW pairing is claimed.",
            "State receipts are boundary snapshots, not proof that every scene property stayed constant inside the window.",
            "frame-times uses adjacent probe Late entry timestamps; recovery and phase clocks must not be substituted by frame labels.",
            "Heap is signed net-used change, not allocated bytes; gc0/1/2 are reported separately and not summed.",
            "Absolute used heap is an allocator endpoint, not a measured reachable live set or an independent GC pause timer.",
            "Combat projectileStates are product dictionary counts, not proof that every state is a visible live projectile; initial actors are sampled separately.",
            "Combat uses prescribed movement without firing, natural damage and a native follow camera; death or absent load is not a valid non-reproduction result.",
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
