"""First discovered paths in the copied graph; not retained ownership or GC liveness."""

import argparse
from collections import deque
import importlib.util
import json
import mmap
from pathlib import Path


SPEC = importlib.util.spec_from_file_location("heap_snapshot", Path(__file__).with_name("analyze_heap_snapshot.py"))
SNAPSHOT = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(SNAPSHOT)


def analyze(snapshot, target_names, samples_per_root=2):
    targets = {name: {"objects": 0, "shallowBytes": 0, "roots": {}} for name in target_names}
    parents = {}
    root_labels = {}
    object_types = {}
    static_entries = snapshot.static_roots(with_metadata=True)
    handles = [{"address": address, "handleIndex": index} for index, address in enumerate(snapshot.handles)]
    decoded_objects = decoded_bytes = 0
    sentinel_sizes = {}
    for group, entries in (("ordinaryStatics", static_entries), ("additionalStrongHandles", handles)):
        queue = deque()
        for entry in entries:
            address = entry["address"]
            if not address or address in parents:
                continue
            parents[address] = None
            root_labels[address] = {"kind": group, **{key: value for key, value in entry.items() if key != "address"}}
            if "typeIndex" in entry:
                owner = snapshot.types[entry["typeIndex"]]
                root_labels[address].update(declaringType=owner["name"], assembly=owner["assembly"])
            queue.append(address)
        while queue:
            address = queue.popleft()
            info = snapshot.object_info(address)
            if info is None:
                continue
            type_index, size, references = info
            object_types[address] = type_index
            decoded_objects += 1
            decoded_bytes += size
            if address in (snapshot.array_sentinel, snapshot.string_sentinel):
                sentinel_sizes[address] = size
            name = snapshot.types[type_index]["name"]
            if name in targets:
                path_addresses = [address]
                while parents[path_addresses[-1]] is not None:
                    path_addresses.append(parents[path_addresses[-1]])
                root_address = path_addresses[-1]
                target = targets[name]
                target["objects"] += 1
                target["shallowBytes"] += size
                observed = target["roots"].setdefault(root_address,
                    {"root": root_labels[root_address], "objects": 0, "shallowBytes": 0, "samplePaths": []})
                observed["objects"] += 1
                observed["shallowBytes"] += size
                if len(observed["samplePaths"]) < samples_per_root:
                    path = []
                    for current in reversed(path_addresses):
                        metadata = snapshot.types[object_types[current]]
                        node = {"type": metadata["name"], "assembly": metadata["assembly"]}
                        if metadata["flags"] & 2:
                            node["arrayLength"] = snapshot.read(current + 24, "I")
                        path.append(node)
                    observed["samplePaths"].append(path)
            for reference in references:
                if reference not in parents:
                    parents[reference] = address
                    queue.append(reference)
    if sentinel_sizes.get(snapshot.array_sentinel) != snapshot.array_size or sentinel_sizes.get(snapshot.string_sentinel) != snapshot.string_size:
        snapshot.missing["sentinel-object-or-size"] += 1
    for value in targets.values():
        value["roots"] = sorted(value["roots"].values(), key=lambda row: row["shallowBytes"], reverse=True)
    return {"status": "UNCOVERED(" + ",".join(sorted(snapshot.missing)) + ")" if snapshot.missing else "OBSERVED(copied-first-root-paths)",
        "productAcceptance": False, "decodedObjects": decoded_objects, "decodedShallowBytes": decoded_bytes,
        "missing": dict(snapshot.missing), "sentinelSizesMatch": "sentinel-object-or-size" not in snapshot.missing,
        "targets": targets,
        "limits": ["Ordinary statics are exhausted before additional strong handles, with one shared visited set.",
            "All roots in a group are seeded before traversal; duplicate object roots use the first listed slot.",
            "Each reported path is the first discovered path, not all paths, root overlap, a dominator or retained ownership.",
            "Field ordinals and offsets come from copied metadata; field names are not present in the snapshot format.",
            "Copied metadata may omit fields present in the managed assembly; copied field ordinals cannot be assumed to match declaration ordinals.",
            "A parent chain does not prove allocation origin, object age, intended lifetime or a client-only cause.",
            "Unknown root storage and object layouts stay uncovered; no live addresses are read or emitted.",
            "These are copied-root reachable shallow bytes, not all live objects, free-list state or fragmentation."]}


def analyze_role(source, targets, samples_per_root):
    receipt = json.loads((source / "native-heap-snapshot.json").read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED":
        return {"status": receipt["status"]}
    with (source / "native-heap-snapshot.bin").open("rb") as stream:
        with mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
            result = analyze(SNAPSHOT.Snapshot(data), targets, samples_per_root)
    counters = [receipt[key] for key in ("gc0AtPreparation", "gc0BeforeSnapshot", "gc0AfterSnapshot")]
    if counters != sorted(counters):
        raise ValueError("INVALID(snapshot-gc-counter-order)")
    result["preparationGc0Delta"] = counters[1] - counters[0]
    result["snapshotCallGc0Delta"] = counters[2] - counters[1]
    if counters[2] != counters[1]:
        result["status"] = "UNCOVERED(snapshot-call-collected)"
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--target", action="append", required=True)
    parser.add_argument("--samples-per-root", type=int, default=2)
    parser.add_argument("--output", type=Path, required=True)
    arguments = parser.parse_args()
    if arguments.samples_per_root < 0:
        parser.error("--samples-per-root must be nonnegative")
    result = {"productAcceptance": False, "roles": {role: analyze_role(arguments.directory / role,
        arguments.target, arguments.samples_per_root) for role in ("A", "B")}}
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: value["status"] for role, value in result["roles"].items()}, arguments.output)


if __name__ == "__main__":
    main()
