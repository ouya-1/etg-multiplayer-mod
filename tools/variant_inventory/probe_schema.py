"""Bounded schema inspection; never emits source bodies or resource tree values."""
import argparse
from collections import Counter
import json
from pathlib import Path


def inspect(audit, limit):
    manifest = json.loads((audit / "inputs.json").read_text(encoding="utf-8-sig"))
    result = {"inputs": {"keys": sorted(manifest),
              "roles": dict(Counter(x.get("role") for x in manifest.get("files", []))),
              "resourceFiles": len(manifest.get("resourceFiles", [])),
              "fileRecordKeys": sorted(manifest.get("files", [{}])[0]),
              "resourceBytes": sum(x.get("size", 0) for x in manifest.get("files", [])
                                   if x.get("role") == "resource_container"),
              "identityMetadata": {k: manifest.get(k) for k in ("rawArtifactIndex", "auditToolIdentities", "pipelineVersions")}}}
    for name in ("inventory.jsonl", "relations.jsonl", "enemy-boss-index.jsonl", "resource-details.jsonl"):
        rows, keys, kinds, fields, samples = 0, Counter(), Counter(), Counter(), []
        with (audit / name).open(encoding="utf-8-sig") as stream:
            for line_number, line in enumerate(stream, 1):
                row = json.loads(line)
                if name == "inventory.jsonl" and not row.get("id", "").startswith("resource:"):
                    continue
                if name == "relations.jsonl" and not row.get("from", "").startswith("resource:"):
                    continue
                rows += 1
                keys.update(row.keys())
                kinds[row.get("kind", "detail")] += 1
                tree = row.get("tree", {})
                if isinstance(tree, dict):
                    fields.update(tree.keys())
                if len(samples) < 3:
                    samples.append({"line": line_number, "keys": sorted(row),
                                    "id": row.get("id"), "kind": row.get("kind"),
                                    "evidenceKeys": sorted(row["evidence"]) if isinstance(row.get("evidence"), dict)
                                    else type(row.get("evidence")).__name__,
                                    "treeFieldTypes": {k: type(v).__name__ for k, v in tree.items()}
                                    if isinstance(tree, dict) and len(tree) < 60 else None,
                                    "nestedKeys": {k: sorted(v) for k, v in row.items()
                                                   if isinstance(v, dict) and k not in ("tree", "evidence")}})
                if rows >= limit:
                    break
        result[name] = {"sampledRows": rows, "keys": dict(keys), "kinds": dict(kinds),
                        "commonTreeFields": fields.most_common(50), "samples": samples}
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    parser.add_argument("--limit", type=int, default=100)
    args = parser.parse_args()
    print(json.dumps(inspect(args.audit, args.limit), ensure_ascii=True, indent=2))
