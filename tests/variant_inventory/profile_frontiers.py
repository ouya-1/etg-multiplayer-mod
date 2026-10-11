"""Profile exact failed detail-frontier rows; output counts/coordinates, never payloads."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import sys

p = argparse.ArgumentParser(description=__doc__)
p.add_argument("--inventory", type=Path, required=True)
p.add_argument("--audit", type=Path, required=True)
p.add_argument("--out", type=Path, required=True)
a = p.parse_args()
a.out.mkdir(parents=True, exist_ok=False)
rows = []
for part in sorted((a.inventory / "gaps").glob("part-*.jsonl")):
    with part.open(encoding="utf-8") as stream:
        for line in stream:
            gap = json.loads(line)
            if gap["code"] != "detail_traversal_limit":
                continue
            source = gap["source"]
            if source["byteLength"] > 64 * 1024 * 1024:
                raise RuntimeError("refusing_oversized_frontier_row")
            with (a.audit / source["input"]).open("rb") as data_stream:
                data_stream.seek(source["byteOffset"])
                data = data_stream.read(source["byteLength"])
            if hashlib.sha256(data).hexdigest() != source["rowSha256"]:
                raise RuntimeError("source_hash_drift")
            detail = json.loads(data)
            del data
            # Plain JSON-shape upper bound, not a copy of the inventory classifier.
            count, deepest = 0, 0
            stack = [(iter([detail["tree"]]), 0)]
            while stack:
                iterator, depth = stack[-1]
                try:
                    value = next(iterator)
                except StopIteration:
                    stack.pop()
                    continue
                count += 1
                deepest = max(deepest, depth)
                if isinstance(value, dict):
                    stack.append((iter(value.values()), depth + 1))
                elif isinstance(value, list):
                    stack.append((iter(value), depth + 1))
            rows.append({"source": source, "subjectId": gap["subjectId"], "boundaryFieldPath": gap["fieldPath"],
                         "jsonNodeUpperBound": count, "maximumDepth": deepest, "priorMaxNodes": gap["maxNodes"],
                         "configurationPayloadIncluded": False})
            del detail
report = {"argv": [sys.executable, *sys.argv], "exitCode": 0, "finishedUtc": datetime.now(timezone.utc).isoformat(),
          "toolSha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(), "frontierRows": rows,
          "maximumJsonNodeUpperBound": max((r["jsonNodeUpperBound"] for r in rows), default=0),
          "globalDenominatorFinal": False}
with (a.out / "frontier-profile.json").open("x", encoding="utf-8") as stream:
    json.dump(report, stream, indent=2, sort_keys=True)
    stream.write("\n")
print(json.dumps(report, sort_keys=True))
