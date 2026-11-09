"""Absolute tick-wrapper wall spans and quantized global net-used endpoints, not CPU or allocated bytes."""

import argparse
import csv
import json
from pathlib import Path

from analyze_component_net import summarize
from analyze_native_gc import UPDATE_SEGMENTS


COLUMNS = "frame group startTicks endTicks usedStart usedEnd gc0Start gc0End".split()


def analyze_role(source, role, native):
    status = json.loads((source / "tick-spans-status.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((source / "frame-timing-pair.json").read_text(encoding="utf-8-sig"))
    if status["status"] != "RECORDED" or receipt["status"] != "RECORDED" or receipt["role"] != role:
        raise ValueError("UNCOVERED(tick-span-recording)")
    if status["firstFrame"] != receipt["firstFrame"] or status["frames"] != receipt["frames"] \
            or receipt["lastFrame"] != receipt["firstFrame"] + receipt["frames"] - 1:
        raise ValueError("UNCOVERED(tick-span-window)")
    frequency = status["clockFrequency"]
    names = status["groups"]
    if frequency <= 0 or len(names) != 39 or len(set(names)) != 39:
        raise ValueError("INVALID(tick-span-clock-or-groups)")
    if native["status"] != "OBSERVED" or native["firstFrame"] != receipt["firstFrame"] + 120 \
            or native["lastFrame"] != receipt["lastFrame"] or not native["updatePhasesRequested"]:
        raise ValueError("UNCOVERED(tick-span-native-window)")
    with (source / "tick-spans.tsv").open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream, delimiter="\t")
        if reader.fieldnames != COLUMNS:
            raise ValueError("INVALID(tick-span-schema)")
        rows = [{key: int(value) for key, value in row.items()} for row in reader]
    if len(rows) != status["spans"]:
        raise ValueError("UNCOVERED(tick-span-row-count)")
    if any(not 0 <= row["group"] < 39 or row["startTicks"] > row["endTicks"]
           or row["gc0End"] < row["gc0Start"] or not receipt["firstFrame"] <= row["frame"] <= receipt["lastFrame"] for row in rows):
        raise ValueError("INVALID(tick-span-values)")
    first = receipt["firstFrame"] + 120
    frames = receipt["frames"] - 120
    selected = [row for row in rows if row["frame"] >= first]
    by_frame = {}
    for row in selected:
        by_frame.setdefault(row["frame"], []).append(row)
    missing = []
    duplicates = []
    for frame in range(first, receipt["lastFrame"] + 1):
        groups = [row["group"] for row in by_frame.get(frame, [])]
        absent = sorted(set(range(39)) - set(groups))
        repeated = sorted(group for group in set(groups) if groups.count(group) != 1)
        if absent:
            missing.append({"frame": frame, "groups": absent})
        if repeated:
            duplicates.append({"frame": frame, "groups": repeated})
    totals = []
    for group, name in enumerate(names):
        buckets = []
        for frame in range(first, receipt["lastFrame"] + 1):
            samples = [row for row in by_frame.get(frame, []) if row["group"] == group]
            deltas = [row["usedEnd"] - row["usedStart"] for row in samples]
            ticks = [row["endTicks"] - row["startTicks"] for row in samples]
            buckets.append({"calls": len(samples), "signedBytes": sum(deltas), "positiveBytes": sum(max(0, delta) for delta in deltas),
                "negativeCalls": sum(delta < 0 for delta in deltas), "ticks": sum(ticks), "maxTicks": max(ticks, default=0),
                "gcCalls": sum(row["gc0End"] != row["gc0Start"] for row in samples), "faults": 0})
        windows = []
        for offset in range(0, frames, 600):
            count = min(600, frames - offset)
            windows.append({"firstFrame": first + offset, "frames": count, **summarize(buckets[offset:offset + count], count, frequency)})
        totals.append({"name": name, **summarize(buckets, frames, frequency), "windows600Frames": windows})
    tails = []
    native_rows = native["nonGcTiming"]["tailFrames"]
    for tail in native_rows:
        frame = tail["frame"]
        samples = by_frame.get(frame - 1, []) + by_frame.get(frame, [])
        contained = []
        for sample in samples:
            expected_phase = "world" if sample["group"] < 18 else "ui" if sample["group"] < 23 else "tail"
            phases = [segment for segment in native_phase_segments(native, frame) if segment["updatePhase"] == expected_phase]
            if any(segment["fromTicks"] <= sample["startTicks"] <= sample["endTicks"] <= segment["toTicks"] for segment in phases):
                contained.append({"name": names[sample["group"]], "frame": sample["frame"], "startTicks": sample["startTicks"],
                    "endTicks": sample["endTicks"], "wallMs": (sample["endTicks"] - sample["startTicks"]) * 1000 / frequency})
        tails.append({"frame": frame, "wallMs": tail["wallMs"], "worldMs": tail["updatePhaseMs"]["world"],
            "tailMs": tail["updatePhaseMs"]["tail"], "containedTickSpans": contained})
    uncovered = missing or duplicates or status["dropped"] or status["offThread"]
    return {"status": "UNCOVERED(tick-span-coverage)" if uncovered else "OBSERVED(tick-wrapper-spans)", "role": role,
        "productAcceptance": False, "firstFrame": first, "lastFrame": receipt["lastFrame"], "retainedFrames": frames,
        "missing": missing, "duplicates": duplicates, "dropped": status["dropped"], "offThread": status["offThread"],
        "groups": totals, "nonGcTails": tails,
        "limits": ["Wrapper wall spans include helpers/observer overhead, not CPU, independent STW or exclusive actual allocations.",
            "Used endpoints are quantized global net signals; per-call positive clipping and negative calls are reported separately.",
            "QPC containment is same-end phase evidence, not cross-end tick pairing or a causal optimization A/B.",
            "Missing/duplicate slot calls remain uncovered; zero measured calls do not prove zero work or allocation."]}


def native_phase_segments(native, frame):
    return native.get("tickSpanPhaseSegments", {}).get(str(frame), [])


def phase_segments(marks):
    return [{"fromTicks": earlier["ticks"], "toTicks": later["ticks"],
        "updatePhase": UPDATE_SEGMENTS[(earlier["scope"], later["scope"])]}
        for earlier, later in zip(marks, marks[1:]) if (earlier["scope"], later["scope"]) in UPDATE_SEGMENTS]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    from analyze_native_gc import analyze_role as analyze_native_role

    results = {}
    for role in ("A", "B"):
        native = analyze_native_role(args.directory / role, role, 1)
        with (args.directory / role / "native-gc-marks.tsv").open(encoding="utf-8-sig", newline="") as stream:
            marks = [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]
        tail_frames = {tail["frame"] for tail in native["nonGcTiming"]["tailFrames"]}
        late = [index for index, mark in enumerate(marks) if mark["scope"] == 4]
        segments = {}
        for left, right in zip(late, late[1:]):
            frame = marks[right]["frame"]
            if frame not in tail_frames:
                continue
            segments[str(frame)] = phase_segments(marks[left:right + 1])
        native["tickSpanPhaseSegments"] = segments
        results[role] = analyze_role(args.directory / role, role, native)
    args.output.write_text(json.dumps({"productAcceptance": False, "roles": results}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: result["status"] for role, result in results.items()}, args.output)


if __name__ == "__main__":
    main()
