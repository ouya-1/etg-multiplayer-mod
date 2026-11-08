"""Class inventory of the liveness static-root reachable subset, not whole heap fragmentation."""

import argparse
import csv
import json
from pathlib import Path


def analyze_role(source):
    status = json.loads((source / "native-heap-status.json").read_text(encoding="utf-8-sig"))
    if status["status"] != "RECORDED":
        return {"status": status["status"]}
    with (source / "native-heap-types.tsv.status.tsv").open(encoding="utf-8-sig", newline="") as stream:
        records = list(csv.DictReader(stream, delimiter="\t"))
    if len(records) != 1:
        raise ValueError("INVALID(heap-status-rows)")
    receipt = {key: int(value) for key, value in records[0].items()}
    with (source / "native-heap-types.tsv").open(encoding="utf-8-sig", newline="") as stream:
        classes = [{**row, "objects": int(row["objects"]), "objectBytes": int(row["objectBytes"])}
                   for row in csv.DictReader(stream, delimiter="\t")]
    if sum(row["objectBytes"] for row in classes) != receipt["objectBytes"]:
        raise ValueError("INVALID(heap-type-byte-sum)")
    if not receipt["droppedClasses"] and sum(row["objects"] for row in classes) != receipt["objects"]:
        raise ValueError("INVALID(heap-type-object-sum)")
    missing = []
    if receipt["droppedObjects"] or receipt["droppedClasses"]:
        missing.append("inventory-truncated")
    if receipt["worldRestarts"]:
        missing.append("inventory-world-restarted-during-walk")
    if receipt["sentinelObjects"] != 1:
        missing.append("inventory-sentinel-not-exactly-one")
    gc_fields = ("gc0AtWindowClose", "gc0BeforeInventory", "gc0AfterInventory")
    gc_epoch = {"status": "UNCOVERED(inventory-gc-counters-not-recorded)",
                "preparationGc0Delta": None, "inventoryCallGc0Delta": None}
    if all(key in status for key in gc_fields):
        counters = [status[key] for key in gc_fields]
        if counters != sorted(counters) or counters[0] < 0:
            raise ValueError("INVALID(inventory-gc-counter-order)")
        delta = counters[2] - counters[1]
        gc_epoch = {"status": "OBSERVED(inventory-call-counter-boundaries)",
                    "preparationGc0Delta": counters[1] - counters[0], "inventoryCallGc0Delta": delta}
        if delta:
            missing.append("inventory-gc-during-call")
    if receipt["endTicks"] < receipt["beginTicks"]:
        raise ValueError("INVALID(heap-clock)")
    frequency = json.loads((source / "native-gc-status.json").read_text(encoding="utf-8-sig"))["clockFrequency"]
    class_names = {}
    for row in classes:
        row.pop("classAddress")
        key = (row["namespace"], row["class"])
        aggregate = class_names.setdefault(key, {"namespace": key[0], "class": key[1],
            "objects": 0, "objectBytes": 0, "classVariants": 0})
        aggregate["objects"] += row["objects"]
        aggregate["objectBytes"] += row["objectBytes"]
        aggregate["classVariants"] += 1
    return {"status": "UNCOVERED(" + ",".join(missing) + ")" if missing else "OBSERVED(static-root-subset)",
        "scope": status["scope"], "afterFixedWindow": status["afterFixedWindow"], "receipt": receipt,
        "gcEpoch": gc_epoch,
        "captureMs": (receipt["endTicks"] - receipt["beginTicks"]) * 1000 / frequency,
        "typeCount": len(classes), "topClasses": sorted(classes, key=lambda row: row["objectBytes"], reverse=True)[:30],
        "topClassNames": sorted(class_names.values(), key=lambda row: row["objectBytes"], reverse=True)[:30],
        "collectorFreeBeforeBytes": receipt["capacityBefore"] - receipt["usedBefore"],
        "collectorFreeAfterBytes": receipt["capacityAfter"] - receipt["usedAfter"],
        "unattributedDifferenceBytes": receipt["usedBefore"] - receipt["objectBytes"],
        "limits": ["Inventory contains only objects reachable from the runtime liveness static-root traversal, not all GC roots.",
            "The native traversal excludes corlib and special static roots; stack, native-root and handle-only objects can be absent.",
            "Object sizes are logical shallow Mono object sizes, not allocator slot/block bytes or retained bytes.",
            "Class-name totals merge identical namespace/name labels, including generic instantiations; classVariants retains their count.",
            "Used minus inventoried bytes is unattributed, not fragmentation, garbage or a leak measurement.",
            "Collector free bytes are the runtime heap-minus-used lower-bound counter, not every hole inside size-class blocks.",
            "Snapshot happens after the fixed timing window and intentionally stops the world; it is not a performance sample.",
            "Managed GC counters bracket preparation and the entire native inventory call, not a precise collection timestamp or a marked-live epoch.",
            "No object contents, player data, object addresses or product/GC-policy change is asserted."]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    arguments = parser.parse_args()
    result = {"productAcceptance": False, "wholeHeapComposition": "UNCOVERED(root-and-allocator-coverage)",
              "roles": {role: analyze_role(arguments.directory / role) for role in ("A", "B")}}
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: value["status"] for role, value in result["roles"].items()}, arguments.output)


if __name__ == "__main__":
    main()
