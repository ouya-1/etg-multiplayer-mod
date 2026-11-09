"""Offline reachability through copied ordinary statics and strong handles, not GC liveness."""

import argparse
import bisect
from collections import Counter, deque
import json
import mmap
from pathlib import Path
import struct


class Snapshot:
    def __init__(self, data):
        self.data = data
        self.cursor = 0
        if self.take(8) != b"ETGMHS01":
            raise ValueError("INVALID(snapshot-format)")
        self.runtime = self.unpack("6I")
        if self.runtime != (8, 16, 32, 16, 24, 16):
            raise ValueError("INVALID(snapshot-runtime-layout)")
        type_count, section_count, handle_count, self.stack_count = self.unpack("4I")
        self.used_before, self.used_after, self.capacity_before, self.capacity_after, self.begin, self.end = self.unpack("6q")
        self.array_sentinel, self.array_size, self.string_sentinel, self.string_size = self.unpack("4Q")
        self.types = []
        for index in range(type_count):
            flags, size, base, field_count, statics_size, element_size = self.unpack("6I")
            class_address, = self.unpack("Q")
            name, assembly = self.text(), self.text()
            fields = [self.unpack("3I") for field in range(field_count)]
            statics = self.take(statics_size)
            self.types.append({"flags": flags, "size": size, "base": base, "fields": fields,
                "statics": statics, "elementSize": element_size, "classAddress": class_address,
                "name": name, "assembly": assembly})
        self.class_indices = {value["classAddress"]: index for index, value in enumerate(self.types)}
        self.handles = [self.unpack("Q")[0] for index in range(handle_count)]
        self.sections = []
        for index in range(section_count):
            address, size = self.unpack("QI")
            offset = self.cursor
            self.skip(size)
            self.sections.append((address, size, offset))
        if self.cursor != len(data) or self.end < self.begin:
            raise ValueError("INVALID(snapshot-size-or-clock)")
        self.sections.sort()
        self.starts = [section[0] for section in self.sections]
        self.reference_layouts = {}
        self.missing = Counter()

    def skip(self, length):
        if self.cursor + length > len(self.data):
            raise ValueError("INVALID(snapshot-truncated)")
        self.cursor += length

    def take(self, length):
        start = self.cursor
        self.skip(length)
        return self.data[start:self.cursor]

    def unpack(self, format_string):
        return struct.unpack("<" + format_string, self.take(struct.calcsize("<" + format_string)))

    def text(self):
        length, = self.unpack("I")
        return self.take(length).decode("utf-8", "replace")

    def read(self, address, format_string):
        index = bisect.bisect_right(self.starts, address) - 1
        if index < 0:
            return None
        start, size, offset = self.sections[index]
        length = struct.calcsize("<" + format_string)
        if address + length > start + size:
            return None
        return struct.unpack_from("<" + format_string, self.data, offset + address - start)[0]

    def reference_offsets(self, index):
        if index in self.reference_layouts:
            return self.reference_layouts[index]
        value = self.types[index]
        offsets = []
        if value["name"] in ("System.Boolean", "System.Byte", "System.SByte", "System.Char", "System.Int16",
                "System.UInt16", "System.Int32", "System.UInt32", "System.Int64", "System.UInt64",
                "System.Single", "System.Double", "System.IntPtr", "System.UIntPtr") or value["name"].endswith("*"):
            self.reference_layouts[index] = offsets
            return offsets
        for offset, field_index, is_static in value["fields"]:
            if is_static:
                continue
            if field_index >= len(self.types):
                self.missing["field-type-index"] += 1
                continue
            field_type = self.types[field_index]
            if field_type["flags"] & 1:
                offsets.extend(offset + nested - 16 for nested in self.reference_offsets(field_index))
            else:
                offsets.append(offset)
        base = value["base"]
        if not value["flags"] & 2 and base < len(self.types):
            offsets.extend(self.reference_offsets(base))
        self.reference_layouts[index] = offsets
        return offsets

    def static_roots(self, with_metadata=False):
        roots = []
        for type_index, value in enumerate(self.types):
            for field_ordinal, (offset, field_index, is_static) in enumerate(value["fields"]):
                if not is_static:
                    continue
                if field_index >= len(self.types):
                    self.missing["static-field-type-index"] += 1
                    continue
                field_type = self.types[field_index]
                offsets = [offset + nested - 16 for nested in self.reference_offsets(field_index)] \
                    if field_type["flags"] & 1 else [offset]
                for location in offsets:
                    if location < 0 or location + 8 > len(value["statics"]):
                        self.missing["static-field-storage"] += 1
                        continue
                    address, = struct.unpack_from("<Q", value["statics"], location)
                    if address:
                        roots.append({"address": address, "typeIndex": type_index,
                            "fieldOrdinal": field_ordinal, "storageOffset": location} if with_metadata else address)
        return roots

    def object_info(self, address):
        vtable = self.read(address, "Q")
        if not vtable:
            self.missing["object-header"] += 1
            return None
        klass = self.read(vtable, "Q")
        index = self.class_indices.get(klass)
        if index is None:
            self.missing["copied-vtable-or-type"] += 1
            return None
        value = self.types[index]
        size = value["size"] + (16 if value["flags"] & 1 else 0)
        references = []
        if value["flags"] & 2:
            length = self.read(address + 24, "I")
            bounds = self.read(address + 16, "Q")
            element_index = value["base"]
            if length is None or bounds is None or element_index >= len(self.types) or not value["elementSize"]:
                self.missing["array-layout"] += 1
                return None
            size = 40 + length * value["elementSize"]
            if bounds:
                size = (size + 3) // 4 * 4 + 8 * (value["flags"] >> 16)
            if self.read(address + size - 1, "B") is None:
                self.missing["object-range"] += 1
                return None
            element = self.types[element_index]
            layout = [offset - 16 for offset in self.reference_offsets(element_index)] if element["flags"] & 1 else [0]
            if layout:
                for element_position in range(length):
                    for offset in layout:
                        reference = self.read(address + 32 + element_position * value["elementSize"] + offset, "Q")
                        if reference:
                            references.append(reference)
        elif value["name"] == "System.String":
            length = self.read(address + 16, "i")
            if length is None or length < 0:
                self.missing["string-layout"] += 1
                return None
            size = 24 + 2 * length + 2
        else:
            for offset in self.reference_offsets(index):
                reference = self.read(address + offset, "Q")
                if reference is None:
                    self.missing["reference-storage"] += 1
                elif reference:
                    references.append(reference)
        if size < 16 or self.read(address + size - 1, "B") is None:
            self.missing["object-range"] += 1
            return None
        return index, size, references

    def analyze(self):
        roots = self.static_roots()
        seen = set()
        classes = Counter()
        counts = Counter()
        groups = {}
        sentinel_sizes = {}
        for group, initial in (("ordinaryStatics", roots), ("additionalStrongHandles", self.handles)):
            queue = deque(address for address in initial if address)
            group_objects = group_bytes = 0
            group_classes = Counter()
            while queue:
                address = queue.popleft()
                if address in seen:
                    continue
                seen.add(address)
                info = self.object_info(address)
                if info is None:
                    continue
                index, size, references = info
                group_objects += 1
                group_bytes += size
                group_classes[index] += size
                classes[index] += size
                counts[index] += 1
                if address in (self.array_sentinel, self.string_sentinel):
                    sentinel_sizes[address] = size
                queue.extend(references)
            groups[group] = {"objects": group_objects, "shallowBytes": group_bytes,
                "topClasses": [{"name": self.types[index]["name"], "assembly": self.types[index]["assembly"],
                    "shallowBytes": size} for index, size in group_classes.most_common(15)]}
        if sentinel_sizes.get(self.array_sentinel) != self.array_size or sentinel_sizes.get(self.string_sentinel) != self.string_size:
            self.missing["sentinel-object-or-size"] += 1
        total = sum(classes.values())
        assemblies = {}
        for index, size in classes.items():
            assembly = self.types[index]["assembly"]
            aggregate = assemblies.setdefault(assembly, {"assembly": assembly, "objects": 0, "shallowBytes": 0})
            aggregate["objects"] += counts[index]
            aggregate["shallowBytes"] += size
        return {"status": "UNCOVERED(" + ",".join(sorted(self.missing)) + ")" if self.missing else "OBSERVED(copied-root-graph)",
            "productAcceptance": False, "wholeHeapComposition": "UNCOVERED(all-roots-and-allocator)",
            "runtime": self.runtime, "typeCount": len(self.types), "sectionCount": len(self.sections),
            "sectionBytes": sum(section[1] for section in self.sections), "stackSections": self.stack_count,
            "staticRootEntries": len(roots), "strongHandleEntries": len(self.handles), "rootGroups": groups,
            "reachableObjects": sum(counts.values()), "reachableShallowBytes": total,
            "usedBeforeBytes": self.used_before, "usedAfterBytes": self.used_after,
            "capacityBeforeBytes": self.capacity_before, "capacityAfterBytes": self.capacity_after,
            "unattributedUsedDifferenceBytes": self.used_before - total, "captureTicks": self.end - self.begin,
            "missing": dict(self.missing), "sentinelSizesMatch": "sentinel-object-or-size" not in self.missing,
            "assemblyTotals": sorted(assemblies.values(), key=lambda row: row["shallowBytes"], reverse=True),
            "productClasses": [{"name": self.types[index]["name"], "objects": counts[index], "shallowBytes": size}
                for index, size in classes.most_common() if self.types[index]["assembly"] == "EtgMultiplayerMod"],
            "topClasses": [{"name": self.types[index]["name"], "assembly": self.types[index]["assembly"],
                "objects": counts[index], "shallowBytes": size} for index, size in classes.most_common(30)],
            "limits": ["Ordinary static roots and strong handles are copied; stacks, registers, special statics, weak handles and other native roots are not a complete GC root set.",
                "The snapshot is not a GC marked-live epoch or allocator free-list; reachable shallow bytes and the used difference do not measure fragmentation.",
                "Assembly/class labels identify declared object types, not allocation sites, retained subgraphs, ownership of arrays or client-specific causality.",
                "Copied sections include runtime memory pools as well as GC heap; their byte sum is not managed-object or heap-capacity bytes.",
                "The current snapshot copy path fills GC and current-domain pools but not allocated image-pool sections; class addresses are mapped to separate metadata, not read as copied MonoClass contents.",
                "Type and vtable references must be present in copied sections; missing references remain uncovered rather than read from live addresses.",
                "Capture deliberately stops the world after the timing window; its cost is not gameplay collector or frame timing.",
                "Only aggregate results are emitted; raw snapshot contents and object addresses remain local."]}


def analyze_role(source):
    receipt = json.loads((source / "native-heap-snapshot.json").read_text(encoding="utf-8-sig"))
    if receipt["status"] != "RECORDED":
        return {"status": receipt["status"]}
    with (source / "native-heap-snapshot.bin").open("rb") as stream:
        with mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
            result = Snapshot(data).analyze()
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
    parser.add_argument("--output", type=Path, required=True)
    arguments = parser.parse_args()
    result = {"productAcceptance": False, "roles": {role: analyze_role(arguments.directory / role) for role in ("A", "B")}}
    arguments.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print({role: value["status"] for role, value in result["roles"].items()}, arguments.output)


if __name__ == "__main__":
    main()
