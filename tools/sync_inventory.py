"""Expand the existing implementation matrix; never claim enumeration is acceptance."""
from __future__ import annotations

import argparse
from collections import Counter
from datetime import datetime
import hashlib
import json
from pathlib import Path
import sqlite3
import sys


def canonical(value):
    return json.dumps(value, ensure_ascii=True, sort_keys=True, separators=(",", ":"))


def identity(path):
    path = Path(path).resolve()
    with path.open("rb") as stream:
        sha = hashlib.file_digest(stream, "sha256").hexdigest().upper()
    return {"path": str(path), "size": path.stat().st_size, "sha256": sha}


def rows(path):
    with Path(path).open(encoding="utf-8-sig") as stream:
        for line, text in enumerate(stream, 1):
            if text.strip():
                yield line, json.loads(text)


def write_json(path, value):
    with Path(path).open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(value, stream, indent=2, ensure_ascii=True, sort_keys=True)
        stream.write("\n")


def bucket(key):
    return hashlib.sha256(key.encode()).hexdigest()[:2]


def validate_index(index_path, out):
    """Verify frozen inventory artifacts, not mutable source coverage or semantics."""
    index_path, out = Path(index_path).resolve(), Path(out).resolve()
    out.mkdir(exist_ok=False)
    before = identity(index_path)
    index = json.loads(index_path.read_text(encoding="utf-8-sig"))
    if index.get("schema") != 1:
        raise ValueError("Unsupported inventory schema.")
    numbers = [index[key] for key in ("records", "terminal", "dependencyCount")]
    numbers += [index["denominators"]["inventoryRecords"]]
    numbers += list(index["states"].values()) + list(index["byKind"].values())
    if any(type(value) is not int or value < 0 for value in numbers):
        raise ValueError("Inventory counts must be nonnegative integers.")
    db = sqlite3.connect(out / "validation-index.sqlite")
    states, kinds = Counter(), Counter()
    item_count = terminal_count = edge_count = 0
    verified = []

    def checked(descriptor):
        actual = identity(descriptor["path"])
        if actual != {key: descriptor[key] for key in ("path", "size", "sha256")}:
            raise ValueError("Inventory artifact identity drift: " + descriptor["path"])
        verified.append(actual)
        return Path(actual["path"])

    try:
        db.execute("CREATE TABLE items(id TEXT PRIMARY KEY)")
        db.execute("CREATE TABLE edges(id TEXT PRIMARY KEY)")
        for descriptor in index["chunks"]:
            path = checked(descriptor)
            count, first_id, last_id = 0, None, None
            for line, item in rows(path):
                key = item["id"]
                if not isinstance(key, str) or not key:
                    raise ValueError("Invalid inventory item ID at %s:%d" % (path, line))
                if type(item["terminal"]) is not bool:
                    raise ValueError("Inventory terminal marker must be boolean: " + key)
                try:
                    db.execute("INSERT INTO items VALUES(?)", (key,))
                except sqlite3.IntegrityError as error:
                    raise ValueError("Duplicate inventory item ID: " + key) from error
                first_id = key if count == 0 else first_id
                last_id = key
                count += 1
                item_count += 1
                terminal_count += int(item["terminal"])
                states[item["currentState"]] += 1
                kinds[item["kind"]] += 1
            if (count, first_id, last_id) != (
                    descriptor["count"], descriptor["firstId"], descriptor["lastId"]):
                raise ValueError("Inventory chunk bounds/count mismatch: " + str(path))
            checked(descriptor)
            db.commit()
        for descriptor in index["dependencyShards"]:
            path = checked(descriptor)
            count = 0
            for line, value in rows(path):
                edge = value["edge"]
                if not isinstance(edge["id"], str) or not edge["id"]:
                    raise ValueError("Invalid dependency ID at %s:%d" % (path, line))
                if not isinstance(edge["from"], str) or not edge["from"]:
                    raise ValueError("Invalid dependency source at %s:%d" % (path, line))
                try:
                    db.execute("INSERT INTO edges VALUES(?)", (edge["id"],))
                except sqlite3.IntegrityError as error:
                    raise ValueError("Duplicate dependency ID: " + edge["id"]) from error
                count += 1
            if count != descriptor["count"]:
                raise ValueError("Dependency shard count mismatch: " + str(path))
            checked(descriptor)
            edge_count += count
            db.commit()
        expected = (index["records"], index["terminal"], index["states"],
                    index["byKind"], index["dependencyCount"],
                    index["denominators"]["inventoryRecords"])
        actual = (item_count, terminal_count, dict(states), dict(kinds), edge_count, item_count)
        if actual != expected:
            raise ValueError("Inventory aggregate counts disagree with frozen rows.")
        if identity(index_path) != before:
            raise ValueError("Inventory index changed during validation.")
        result = {
            "schema": 1, "command": sys.argv, "exit": 0, "index": before,
            "validator": identity(__file__), "records": item_count, "terminal": terminal_count,
            "states": dict(states), "byKind": dict(kinds), "dependencies": edge_count,
            "verifiedArtifacts": list({entry["path"]: entry for entry in verified}.values()),
            "duplicateItemIds": 0, "duplicateDependencyIds": 0,
            "scope": "frozen-artifact-integrity-only",
            "currentProductCoverageVerified": False, "semanticExhaustionVerified": False,
            "nativeExecution": False, "deploy": False
        }
        write_json(out / "result.json", result)
        print(canonical({key: result[key] for key in (
            "exit", "records", "terminal", "dependencies", "scope")}), flush=True)
        return result
    finally:
        db.close()


def reconcile_closeout(matrix, progress):
    groups = {group["id"]: group for group in progress["groups"]}
    if len(groups) != 8 or set(groups) != {group["id"] for group in matrix["groups"]}:
        raise ValueError("Preserve the existing eight implementation groups.")
    previous = matrix.get("eightGroupCloseout")
    closeout = []
    if previous:
        if identity(previous["path"]) != previous:
            raise ValueError("Prior closeout identity drift; refusing to replace its evidence.")
        closeout = json.loads(Path(previous["path"]).read_text(encoding="utf-8-sig"))
    seen, requirements = set(), set()
    positions = {key: 0 for key in groups}
    for row in closeout:
        group, key = row["group"], row["id"]
        prefix = group + ":remaining:"
        suffix = key[len(prefix):]
        if group not in groups or key in seen or not key.startswith(prefix) or not suffix.isdigit():
            raise ValueError("Invalid or duplicate prior closeout identity: " + key)
        number = int(suffix)
        if number < 1:
            raise ValueError("Invalid prior closeout position: " + key)
        seen.add(key)
        positions[group] = max(positions[group], number)
        requirements.add((group, row["requirement"]))
    # Remaining-list order is presentation, never the identity of an existing task.
    for group, entry in groups.items():
        for requirement in entry["remaining"]:
            if (group, requirement) in requirements:
                continue
            positions[group] += 1
            closeout.append({"id": group + ":remaining:" + str(positions[group]),
                "group": group, "requirement": requirement, "state": "open",
                "verifiedEvidence": [], "closureRequires": "actual-product evidence and current-source audit"})
            requirements.add((group, requirement))
    return closeout


def build(project, run, audit, catalog, out, matrix_version):
    project, run, audit, catalog, out = map(lambda p: Path(p).resolve(), (project, run, audit, catalog, out))
    if run.parent != project / "local" or not (run / "before.json").is_file():
        raise ValueError("Use the existing initialized implementation run.")
    if out.parent != run or not out.name.startswith("full-inventory-"):
        raise ValueError("Inventory must be a fresh timestamped child of the existing implementation run.")
    matrix_path = run / ("matrix-v" + str(matrix_version) + ".json")
    if matrix_path.exists():
        raise FileExistsError(matrix_path)
    prior = max(run.glob("matrix-v[0-9]*.json"), key=lambda p: int(p.stem.split("-v")[1]))
    if matrix_version <= int(prior.stem.split("-v")[1]):
        raise ValueError("Inventory matrix version must advance past the latest checkpoint.")
    matrix = json.loads(prior.read_text(encoding="utf-8-sig"))
    scope_path = project / "tools/sync_scope_extension.json"
    progress_path = project / "tools/sync_implementation_progress.json"
    scope = json.loads(scope_path.read_text())
    progress = json.loads(progress_path.read_text())
    closeout = reconcile_closeout(matrix, progress)
    out.mkdir(exist_ok=False)
    (out / "items").mkdir()
    (out / "dependencies").mkdir()
    started = datetime.now().astimezone().isoformat()
    inputs = json.loads((audit / "inputs.json").read_text(encoding="utf-8-sig"))
    identities = [identity(catalog), identity(scope_path), identity(progress_path), identity(__file__)]
    names = ["inventory.jsonl", "coverage.jsonl", "findings.jsonl", "relations.jsonl",
             "unresolved.jsonl", "inputs.json", "resource-details.jsonl", "enemy-boss-index.jsonl"]
    identities += [identity(audit / name) for name in names]
    native = []
    for entry in inputs["files"]:
        if entry["role"] not in ("managed_assembly", "resource_container", "reused_decompilation"):
            continue
        current = identity(entry["path"])
        current["matchesPrior"] = current["sha256"] == entry["sha256"]
        current["role"] = entry["role"]
        native.append(current)
    if any(not entry["matchesPrior"] for entry in native):
        write_json(out / "native-drift.json", native)
        raise ValueError("Native identity drift: rescan before importing prior inventory.")
    write_json(out / "native-identities.json", native)
    # This is a new, disposable inventory index, not the CodeGraph database.
    db = sqlite3.connect(out / "inventory-index.sqlite")
    db.execute("CREATE TABLE items(id TEXT PRIMARY KEY, kind TEXT, name TEXT, family TEXT, data TEXT)")
    db.execute("CREATE TABLE coverage(id TEXT PRIMARY KEY, data TEXT)")
    db.execute("CREATE TABLE edges(id TEXT PRIMARY KEY, source TEXT, target TEXT, shard TEXT)")
    duplicates = 0

    def add(record, evidence, initial="pending-item-review"):
        nonlocal duplicates
        key = record["id"]
        value = {
            "id": key, "name": record.get("name", record.get("signature", key)),
            "kind": record["kind"], "initialState": initial, "currentState": initial,
            "terminal": False, "family": record["kind"], "familyBasis": "structural routing only",
            "source": evidence, "nativeOrSourceEvidence": record,
            "sync": {"required": True, "method": "pending", "proposal": "state-channel",
                     "decision": "default-sync; exact channel and authority require item review"},
            "authority": "host-gameplay; client-controlled-presentation; separately prove authorized participant execution",
            "dependencies": {"shard": "dependencies/" + bucket(key) + ".jsonl", "filter": {"from": key},
                             "owner": record.get("owner"), "review": "pending"},
            "regressions": [], "highRiskVariant": None, "explicitException": None,
            "faultApplicability": {fault: "pending-item-decision" for fault in scope["faults"]},
            "localIndependent": {"proposed": False, "reason": None, "userConfirmed": False}
        }
        if record["kind"] in ("animation_event", "fsm_action"):
            value["sync"]["proposal"] = "event-channel"
        prior = db.execute("SELECT data FROM items WHERE id=?", (key,)).fetchone()
        if prior:
            duplicates += 1
            old = json.loads(prior[0])
            if old["nativeOrSourceEvidence"] != record:
                raise ValueError("Conflicting inventory identity: " + key)
            return
        db.execute("INSERT INTO items VALUES(?,?,?,?,?)",
                   (key, record["kind"], str(value["name"]), value["family"], canonical(value)))

    source_stats = Counter()
    for path in (audit / "inventory.jsonl", catalog):
        for line, record in rows(path):
            add(record, {"path": str(path), "line": line})
            source_stats[path.name] += 1
        db.commit()
        print("IMPORTED", path.name, source_stats[path.name], flush=True)
    for line, record in rows(audit / "coverage.jsonl"):
        summary = {k: record.get(k) for k in ("id", "subject", "categories", "categoryBasis",
                   "associationStatus", "verificationLevel", "evidenceStrength", "inputVersion", "tests", "risk")}
        summary["source"] = {"path": str(audit / "coverage.jsonl"), "line": line}
        summary["historicalOnly"] = True
        summary["currentProductPathVerified"] = False
        db.execute("INSERT OR REPLACE INTO coverage VALUES(?,?)", (record["subject"], canonical(summary)))
    db.commit()
    gaps = Counter()
    for line, record in rows(audit / "unresolved.jsonl"):
        record_id = "enumeration-gap:" + hashlib.sha256(canonical(record).encode()).hexdigest()
        add({"id": record_id, "kind": "enumeration_gap", "name": record.get("kind", "unresolved"),
             "gap": record}, {"path": str(audit / "unresolved.jsonl"), "line": line},
            "pending-enumeration-resolution")
        gaps[record.get("kind", "unknown")] += 1
    for line, record in rows(audit / "findings.jsonl"):
        add({"id": "finding:" + record["id"], "kind": "audit_finding", "name": record["title"],
             "finding": record}, {"path": str(audit / "findings.jsonl"), "line": line})
    for number, record in enumerate(inputs.get("exclusions", [])):
        path = record["path"]
        add({"id": "prior-scanner-omission:" + path, "kind": "prior_scanner_omission",
             "name": Path(path).name, "priorReason": record.get("reason"), "path": path,
             "previousMetadata": record}, {"path": str(audit / "inputs.json"), "exclusionIndex": number},
            "pending-enumeration-resolution")
    for name, detail in {
        "audio-bank-events": "Prior Unity object scan did not enumerate native audio-bank event identities.",
        "dynamic-dispatch": "Resolve virtual, FSM, reflection and runtime-only paths individually; retain all raw gaps.",
        "asset-variant-reachability": "Reconcile every configured variant against actual owners and reachable visible effects.",
        "gameplay-composition": "Reconcile item/synergy/passive/companion/projectile combinations without family inference.",
        "current-product-coverage": "Current syntax catalog is fresh; historical coverage is not current semantic binding.",
        "local-independent-list": "Produce one complete justified network-independent proposal list for user confirmation."
    }.items():
        add({"id": "enumeration-obligation:" + name, "kind": "enumeration_obligation",
             "name": name, "requirement": detail}, {"path": str(scope_path)},
            "pending-enumeration-resolution")
    db.commit()
    writers = {}
    edges = Counter()
    def edge(record, source):
        key = record["from"]
        shard = bucket(key)
        if shard not in writers:
            writers[shard] = (out / "dependencies" / (shard + ".jsonl")).open("x", encoding="utf-8")
        writers[shard].write(canonical({"edge": record, "source": source}) + "\n")
        cursor = db.execute("INSERT OR IGNORE INTO edges VALUES(?,?,?,?)",
                            (record["id"], key, record.get("to"), shard))
        if not cursor.rowcount:
            raise ValueError("Duplicate dependency identity: " + record["id"])
        edges[shard] += 1
    for line, record in rows(audit / "relations.jsonl"):
        edge(record, {"path": str(audit / "relations.jsonl"), "line": line})
    for line, record in rows(catalog):
        if record.get("owner"):
            edge({"id": "source-owner:" + record["id"], "from": record["id"], "to": record["owner"],
                  "kind": "declared_source_owner"}, {"path": str(catalog), "line": line})
    for stream in writers.values():
        stream.close()
    db.commit()
    db.execute("CREATE INDEX edge_source ON edges(source)")
    db.execute("CREATE INDEX edge_target ON edges(target)")
    chunks, counts, kinds = [], Counter(), Counter()
    stream, chunk, chunk_count = None, None, 0
    current = db.execute("SELECT items.id,items.data,coverage.data FROM items LEFT JOIN coverage ON items.id=coverage.id ORDER BY items.kind,items.id")
    for number, (key, data, coverage) in enumerate(current):
        if number % 1000 == 0:
            if stream:
                stream.close()
                chunks.append({**identity(chunk), "count": chunk_count, "firstId": first_id, "lastId": last_id})
            chunk = out / "items" / ("%05d.jsonl" % (number // 1000 + 1))
            stream, chunk_count, first_id = chunk.open("x", encoding="utf-8"), 0, key
        value = json.loads(data)
        if coverage:
            value["historicalCoverage"] = json.loads(coverage)
            value["familySuggestions"] = value["historicalCoverage"]["categories"]
        else:
            value["historicalCoverage"] = {"state": "no-prior-coverage-row", "currentProductPathVerified": False}
        stream.write(canonical(value) + "\n")
        chunk_count += 1
        last_id = key
        counts[value["currentState"]] += 1
        kinds[value["kind"]] += 1
    if stream:
        stream.close()
        chunks.append({**identity(chunk), "count": chunk_count, "firstId": first_id, "lastId": last_id})
    count = sum(counts.values())
    write_json(out / "eight-group-closeout.json", closeout)
    write_json(out / "local-independent-proposals.json", {
        "complete": False, "userConfirmationRequested": False, "items": [],
        "reason": "No automatic exclusion. Complete list requires item-level independence review."})
    db.close()
    index = {
        "schema": 1, "created": started, "status": "initial-universe-not-semantic-exhaustion",
        "ledger": str(matrix_path), "records": count, "terminal": 0, "states": dict(counts),
        "byKind": dict(kinds), "duplicateIdenticalRows": duplicates,
        "denominators": {"inventoryRecords": count, "priorCoverageSubjects": sum(1 for _ in rows(audit / "coverage.jsonl")),
                         "confirmedIndependentVisibleMechanisms": None,
                         "warning": "Native code, source declarations, resources and gaps are distinct records, not summed semantic effects."},
        "scopeComplete": False, "enumerationGapsByKind": dict(gaps),
        "chunks": chunks,
        "dependencyShards": [{**identity(out / "dependencies" / (name + ".jsonl")), "count": n}
                             for name, n in sorted(edges.items())],
        "dependencyCount": sum(edges.values()), "inputIdentities": identities,
        "nativeIdentityCheck": identity(out / "native-identities.json"),
        "catalogCoverage": "Current decompiled/src/tests parsed; native audit imports require matching binary/resource identities.",
        "phasePlan": ["Reconcile imported candidates and dependency records", "Resolve all scanner gaps and variant identities",
                      "Bind each visible item to product-path tests", "Implement eight-group remainder then visible families",
                      "Complete item-by-item ten-fault and authorized isolated native validation"],
        "gameLaunch": False, "deploy": False
    }
    write_json(out / "index.json", index)
    matrix["schema"] = max(3, matrix.get("schema", 0))
    matrix["scopeAmendment"] = scope
    matrix["scope"] = scope["objective"]
    matrix["completion"] = {"milestone": "eight-groups", "goal": "all-player-visible-items",
                            "terminal": 0, "total": count, "denominatorFinal": False}
    matrix["fullInventory"] = identity(out / "index.json")
    matrix["previousMatrix"] = identity(prior)
    matrix["eightGroupCloseout"] = identity(out / "eight-group-closeout.json")
    for group in matrix["groups"]:
        update = next(g for g in progress["groups"] if g["id"] == group["id"])
        group["progress"] = update
        group["status"] = update["status"]
        group["evidenceIdentities"] = [identity(project / p) for p in update["evidence"]]
    matrix["checkpoint"] = {"created": started, "protocol": progress["protocol"], "status": "in-progress",
                            "progress": identity(progress_path), "command": sys.argv,
                            "remainingCommon": progress["remainingCommon"], "nativeExecution": "not-started",
                            "previousCheckpoint": matrix.get("checkpoint")}
    write_json(matrix_path, matrix)
    write_json(out / "result.json", {"command": sys.argv, "exit": 0, "index": identity(out / "index.json"),
                                   "matrix": identity(matrix_path), "records": count, "terminal": 0})
    print(canonical({"matrix": str(matrix_path), "records": count, "terminal": 0,
                     "chunks": len(chunks), "dependencies": sum(edges.values()), "denominatorFinal": False}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--validate-index", type=Path)
    for name in ("project", "run", "audit", "catalog"):
        parser.add_argument("--" + name, type=Path)
    parser.add_argument("--matrix-version", type=int)
    args = parser.parse_args()
    if args.validate_index:
        if any(getattr(args, key) is not None for key in ("project", "run", "audit", "catalog", "matrix_version")):
            parser.error("--validate-index cannot be combined with inventory generation.")
        validate_index(args.validate_index, args.out)
    else:
        if any(getattr(args, key) is None for key in ("project", "run", "audit", "catalog", "matrix_version")):
            parser.error("Inventory generation requires --project, --run, --audit, --catalog and --matrix-version.")
        build(args.project, args.run, args.audit, args.catalog, args.out, args.matrix_version)
