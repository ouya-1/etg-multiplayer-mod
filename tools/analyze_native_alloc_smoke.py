"""Finite Mono allocation callback smoke; not a whole-runtime allocation ledger."""

import argparse
import csv
import json
from pathlib import Path


def analyze_role(directory):
    receipt = json.loads((directory / "native-alloc-smoke.json").read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED":
        return {"status": receipt["status"]}
    with (directory / "native-alloc-smoke.tsv").open(encoding="utf-8-sig", newline="") as stream:
        samples = [{key: int(value) for key, value in row.items()} for row in csv.DictReader(stream, delimiter="\t")]
    if not receipt["afterFixedWindow"] or receipt["sampleCapacity"] != 64 \
            or receipt["sampleRows"] != receipt["mainCount"] \
            or len(samples) != min(receipt["sampleRows"], 64):
        raise ValueError("UNCOVERED(allocation-smoke-recording)")
    if any(row["phase"] not in (0, 1, 2, 3, 4) or row["logicalSize"] <= 0 for row in samples):
        raise ValueError("UNCOVERED(allocation-smoke-size-or-phase)")
    native_sizes = receipt["nativeLogicalSizes"]
    if len(native_sizes) != 2 or native_sizes[1] - native_sizes[0] != 4096 - 16:
        raise ValueError("UNCOVERED(allocation-smoke-native-array-size)")
    reasons = []
    flags = {key: receipt.get(key) for key in ("flagsBefore", "flagsDuring", "flagsAfter")}
    if any(not isinstance(value, int) or isinstance(value, bool) or value < 0 for value in flags.values()):
        reasons.append("UNCOVERED(allocation-event-flag)")
    else:
        if not flags["flagsDuring"] & 128:
            reasons.append("UNCOVERED(allocation-event-flag-not-enabled)")
        if flags["flagsBefore"] & 128:
            reasons.append("UNCOVERED(allocation-event-preexisting)")
        if flags["flagsAfter"] != flags["flagsBefore"]:
            reasons.append("UNCOVERED(allocation-event-mask-not-restored)")
    if receipt["sampleRows"] > 64:
        reasons.append("UNCOVERED(allocation-smoke-truncated)")
    phases = {str(phase): [row["logicalSize"] for row in samples if row["phase"] == phase] for phase in (1, 2, 3, 4)}
    managed = all(native_sizes[index] in phases[str(index + 1)] for index in range(2))
    native = all(native_sizes[index] in phases[str(index + 3)] for index in range(2))
    if not managed:
        reasons.append("UNCOVERED(managed-known-array-callback)")
    if not native:
        reasons.append("UNCOVERED(native-known-array-callback)")
    return {"status": "UNCOVERED" if reasons else "OBSERVED(known-array-callback-mechanism)",
        "reasons": reasons, "phaseLogicalSizes": phases, "nativeLogicalSizes": native_sizes,
        "callbackCount": receipt["sampleRows"], "writtenRows": len(samples), "droppedRows": receipt["sampleRows"] - len(samples),
        "profilerEventFlags": flags,
        "managedKnownArraysObserved": managed, "nativeKnownArraysObserved": native,
        "mainCount": receipt["mainCount"], "mainLogicalBytes": receipt["mainLogicalBytes"],
        "otherCount": receipt["otherCount"], "otherLogicalBytes": receipt["otherLogicalBytes"],
        "limits": ["Only two managed and two native byte arrays are known controls; callback coverage of all runtime allocations is not established.",
                   "Profiler flags are the runtime global OR mask, not an independently readable per-profiler token mask.",
                   "Phase buckets can contain runtime activity as well as the known arrays; bytes are logical shallow sizes, not allocator bytes.",
                   "No known other-thread allocation was requested, so thread coverage remains uncovered even when its counter is zero.",
                   "Smoke runs after the timing window and is not gameplay performance, live-set or fragmentation evidence."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    arguments = parser.parse_args()
    result = {"productAcceptance": False, "roles": {role: analyze_role(arguments.directory / role) for role in ("A", "B")}}
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: value["status"] for role, value in result["roles"].items()}, arguments.output)


if __name__ == "__main__":
    main()
