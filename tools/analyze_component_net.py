"""Frame-bucketed component wall time and net-used deltas, not allocated bytes or CPU."""

import argparse
import csv
import json
from pathlib import Path


GROUPS = ["Animator.Other", "Animator.Quarantine", "Animator.Replica", "Animator.Unclassified",
          "NativeEnemyQuarantine.Suppress", "TickEnemyGhosts"]
MEDUZI_GROUPS = ["Meduzi.Apply", "Meduzi.TracePose", "Meduzi.LogBodyFrame", "Meduzi.Tick", "LogBoth.Meduzi", "LogBoth.Other"]


def summarize(rows, frames, frequency):
    calls = sum(row["calls"] for row in rows)
    signed = sum(row["signedBytes"] for row in rows)
    positive = sum(row["positiveBytes"] for row in rows)
    ticks = sum(row["ticks"] for row in rows)
    return {"calls": calls, "signedNetUsedBytes": signed, "positiveNetUsedBytes": positive,
        "positiveNetUsedKiBPerFrame": positive / frames / 1024,
        "positiveNetUsedKiBPerCall": positive / calls / 1024 if calls else None,
        "negativeCalls": sum(row["negativeCalls"] for row in rows),
        "gcCounterChangedCalls": sum(row["gcCalls"] for row in rows),
        "faultCalls": sum(row["faults"] for row in rows), "totalWallMs": ticks * 1000 / frequency,
        "wallMsPerFrame": ticks * 1000 / frequency / frames,
        "meanWallMsPerCall": ticks * 1000 / frequency / calls if calls else None,
        "maxCallWallMs": max((row["maxTicks"] for row in rows), default=0) * 1000 / frequency}


def analyze_role(source, role):
    status = json.loads((source / "component-net-status.json").read_text(encoding="utf-8-sig"))
    if status["status"] != "RECORDED":
        return {"status": status["status"]}
    mode = status.get("mode", "components")
    names = MEDUZI_GROUPS if mode == "meduzi" else GROUPS
    if mode not in ("components", "meduzi"):
        raise ValueError("INVALID(component-mode)")
    receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED" or receipt["role"] != role or receipt["frames"] != status["frames"] \
            or receipt["firstFrame"] != status["firstFrame"] \
            or receipt["lastFrame"] != status["firstFrame"] + status["frames"] - 1 or status["groups"] != names:
        raise ValueError("UNCOVERED(component-window-contract)")
    frames = status["frames"] - 120
    frequency = status["clockFrequency"]
    if frames <= 0 or frequency <= 0:
        raise ValueError("INVALID(component-frame-or-clock)")
    with (source / "component-net.tsv").open(encoding="utf-8-sig", newline="") as stream:
        rows = [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]
    expected = [(frame, group) for frame in range(status["firstFrame"], status["firstFrame"] + status["frames"])
                for group in range(len(names))]
    if [(row["frame"], row["group"]) for row in rows] != expected:
        raise ValueError("UNCOVERED(component-frame-buckets)")
    if any(row["calls"] < 0 or row["positiveBytes"] < 0 or row["positiveBytes"] < row["signedBytes"]
           or not 0 <= row["negativeCalls"] <= row["calls"] or not 0 <= row["gcCalls"] <= row["calls"]
           or not 0 <= row["faults"] <= row["calls"] or not 0 <= row["maxTicks"] <= row["ticks"] for row in rows):
        raise ValueError("INVALID(component-bucket-counters)")
    first = status["firstFrame"] + 120
    selected = [row for row in rows if row["frame"] >= first]
    groups = []
    for index, name in enumerate(names):
        group_rows = [row for row in selected if row["group"] == index]
        windows = []
        for offset in range(0, frames, 600):
            window_frames = min(600, frames - offset)
            window = group_rows[offset:offset + window_frames]
            windows.append({"firstFrame": first + offset, "lastFrame": first + offset + window_frames - 1,
                "frames": window_frames, **summarize(window, window_frames, frequency)})
        groups.append({"name": name, **summarize(group_rows, frames, frequency), "windows600Frames": windows})
    faults = sum(row["faults"] for row in selected)
    return {"status": "UNCOVERED(component-faults)" if faults else "OBSERVED(component-net-used-and-wall)",
        "productAcceptance": False, "role": role, "mode": mode, "firstFrame": first, "lastFrame": receipt["lastFrame"],
        "retainedFrames": frames, "classifiedAtBegin": {"other": status["classifiedOther"],
            "quarantine": status["classifiedQuarantine"], "replica": status["classifiedReplica"]},
        "groups": groups,
        "classificationCoverage": "NOT_APPLICABLE(meduzi-method-groups)" if mode == "meduzi"
            else "UNCOVERED(new-or-initially-unobserved-animators)" if groups[3]["calls"]
            else "OBSERVED(initial-animator-classification-for-recorded-calls)",
        "limits": ["Used deltas are quantized global net endpoints, not actual allocated bytes or exact ownership; other threads and collection can contribute.",
            "Positive call deltas are clipped individually; signed totals and negative calls remain separate, and 600-frame windows aggregate the page-granular signal.",
            "QPC span is inclusive wall time, not CPU or independent STW; Harmony/interop, nested work and observation costs are not removed.",
            "Animator groups use initial ancestor markers; newly observed IDs remain unclassified rather than being assigned retrospectively.",
            "Calls include disabled-state early returns and throttled entries; use calls for per-call costs, not frames.",
            "Groups can overlap through nested work; their positive or wall totals are not an exclusive full-engine ledger.",
            "Meduzi.Apply includes real animation replay plus diagnostics; TracePose and LogBodyFrame are diagnostic work, while LogBoth excludes caller string construction.",
            "No component is disabled and no visible content, sync frequency, GC strategy or product fix is asserted."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    arguments = parser.parse_args()
    result = {"productAcceptance": False,
        "roles": {role: analyze_role(arguments.directory / role, role) for role in ("A", "B")}}
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: value["status"] for role, value in result["roles"].items()}, arguments.output)


if __name__ == "__main__":
    main()
