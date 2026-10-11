"""Bounded inventory query and independent full JSONL integrity verification."""
import argparse
from collections import Counter
from datetime import datetime
import hashlib
import json
from pathlib import Path
import sqlite3
import sys


def identity(path):
    path = Path(path).resolve()
    with path.open("rb") as stream:
        sha = hashlib.file_digest(stream, "sha256").hexdigest().upper()
    return {"path": str(path), "size": path.stat().st_size, "sha256": sha}


def verify(index_path):
    index = json.loads(index_path.read_text(encoding="utf-8-sig"))
    out = index_path.parent
    states, kinds, seen = Counter(), Counter(), set()
    errors = []
    for chunk in index["chunks"]:
        if identity(chunk["path"])["sha256"] != chunk["sha256"]:
            errors.append("Chunk hash mismatch: " + chunk["path"])
        count, first, last = 0, None, None
        with Path(chunk["path"]).open(encoding="utf-8") as stream:
            for text in stream:
                value = json.loads(text)
                key = value["id"]
                if key in seen:
                    errors.append("Duplicate item: " + key)
                seen.add(key)
                count += 1
                first = first or key
                last = key
                states[value["currentState"]] += 1
                kinds[value["kind"]] += 1
                if value["terminal"] or value["regressions"] or value["localIndependent"]["userConfirmed"]:
                    errors.append("Initial inventory promoted without item evidence: " + key)
                if not value["sync"]["required"] or not value["source"] or not value["dependencies"]:
                    errors.append("Missing required initial classification/evidence: " + key)
                if value["historicalCoverage"].get("currentProductPathVerified"):
                    errors.append("Historical coverage promoted: " + key)
        if (count, first, last) != (chunk["count"], chunk["firstId"], chunk["lastId"]):
            errors.append("Chunk index mismatch: " + chunk["path"])
    edge_count, unresolved_endpoints = 0, 0
    for shard in index["dependencyShards"]:
        if identity(shard["path"])["sha256"] != shard["sha256"]:
            errors.append("Dependency hash mismatch: " + shard["path"])
        count = 0
        with Path(shard["path"]).open(encoding="utf-8") as stream:
            for text in stream:
                value = json.loads(text)
                edge = value["edge"]
                if hashlib.sha256(edge["from"].encode()).hexdigest()[:2] != Path(shard["path"]).stem:
                    errors.append("Wrong dependency shard: " + edge["id"])
                if edge["from"] not in seen or edge.get("to") not in seen:
                    unresolved_endpoints += 1
                count += 1
        edge_count += count
        if count != shard["count"]:
            errors.append("Dependency count mismatch: " + shard["path"])
    for source in index["inputIdentities"]:
        if identity(source["path"])["sha256"] != source["sha256"]:
            errors.append("Frozen inventory input drift: " + source["path"])
    if sum(states.values()) != index["records"] or states != index["states"] or kinds != index["byKind"]:
        errors.append("Inventory count mismatch")
    if edge_count != index["dependencyCount"]:
        errors.append("Total dependency count mismatch")
    result = {
        "command": sys.argv, "exit": 1 if errors else 0, "index": identity(index_path),
        "verifier": identity(__file__), "verifiedItems": len(seen), "verifiedEdges": edge_count,
        "unresolvedDependencyEndpoints": unresolved_endpoints, "errors": errors,
        "scope": "Inventory integrity only, not semantic completeness, item regression or native acceptance.",
        "terminal": index["terminal"], "denominatorFinal": index["scopeComplete"]
    }
    target = out / ("integrity-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f") + ".json")
    with target.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2)
    print(json.dumps({"result": str(target), **result}, ensure_ascii=True))
    return result["exit"]


def query(index_path, kind, name, limit):
    if not 1 <= limit <= 100:
        raise ValueError("Query limit must be between 1 and 100.")
    db = sqlite3.connect((index_path.parent / "inventory-index.sqlite").as_uri() + "?mode=ro", uri=True)
    records = db.execute(
        "SELECT items.data,coverage.data FROM items LEFT JOIN coverage ON items.id=coverage.id "
        "WHERE (?='' OR items.kind=?) AND (?='' OR items.name LIKE ?) ORDER BY items.id LIMIT ?",
        (kind, kind, name, "%" + name + "%", limit))
    for data, coverage in records:
        value = json.loads(data)
        if coverage:
            value["historicalCoverage"] = json.loads(coverage)
        print(json.dumps(value, ensure_ascii=True))
    db.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--index", type=Path, required=True)
    parser.add_argument("--verify", action="store_true")
    parser.add_argument("--kind", default="")
    parser.add_argument("--name", default="")
    parser.add_argument("--limit", type=int, default=5)
    args = parser.parse_args()
    if args.verify:
        raise SystemExit(verify(args.index.resolve()))
    query(args.index.resolve(), args.kind, args.name, args.limit)
