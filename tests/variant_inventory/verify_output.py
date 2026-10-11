"""Independent streaming verification of emitted metadata, never an inventory classifier.

Does not import the implementation. All indexed source bodies are immediately discarded;
only exact byte coordinates, row hashes, and original IDs remain in a disposable database.
"""
from __future__ import annotations
import argparse
from collections import Counter, OrderedDict
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import sqlite3
import sys
import time

INPUTS = ("inventory.jsonl", "relations.jsonl", "resource-details.jsonl", "enemy-boss-index.jsonl")
STATES = {"syncRequired": True, "terminal": False, "currentProductRegression": "pending", "localIndependent": "unconfirmed"}


def sha(path):
    digest, size = hashlib.sha256(), 0
    with path.open("rb") as stream:
        for data in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(data)
            size += len(data)
    return {"sha256": digest.hexdigest(), "bytes": size}


def physical_rows(path):
    with path.open("rb") as stream:
        line = 0
        while True:
            offset = stream.tell()
            data = stream.readline(64 * 1024 * 1024 + 1)
            if not data:
                break
            line += 1
            digest, length = hashlib.sha256(data), len(data)
            too_large = length > 64 * 1024 * 1024
            if too_large and not data.endswith(b"\n"):
                while True:
                    more = stream.readline(1024 * 1024)
                    digest.update(more)
                    length += len(more)
                    if not more or more.endswith(b"\n"):
                        break
            try:
                row = json.loads(data.decode("utf-8-sig" if line == 1 else "utf-8")) if not too_large else None
                row = row if isinstance(row, dict) else None
            except (UnicodeError, ValueError, RecursionError):
                row = None
            yield line, offset, length, digest.hexdigest(), row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--inventory", type=Path, required=True)
    parser.add_argument("--audit", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.inventory, args.audit, args.out = args.inventory.resolve(), args.audit.resolve(), args.out.resolve()
    if any(args.out == p or args.out.is_relative_to(p) or p.is_relative_to(args.out) for p in (args.inventory, args.audit)):
        parser.error("verification output must be disjoint from inputs")
    try:
        args.out.mkdir(parents=True, exist_ok=False)
    except FileExistsError:
        print(json.dumps({"exitCode": 3, "error": "output_already_exists"}))
        return 3
    started, timer = datetime.now(timezone.utc).isoformat(), time.monotonic()
    errors, checks, samples = Counter(), Counter(), []

    def require(condition, code, **metadata):
        checks[code] += 1
        if not condition:
            errors[code] += 1
            if len(samples) < 30:
                samples.append({"code": code, **metadata})

    db_path = args.out / ".disposable-verification.sqlite"
    db_name = str(db_path)
    if os.name == "nt":
        db_name = "\\\\?\\UNC\\" + db_name[2:] if db_name.startswith("\\\\") else "\\\\?\\" + db_name
    db = sqlite3.connect(db_name)
    db.execute("PRAGMA cache_size=-32768")
    db.execute("PRAGMA temp_store=FILE")
    db.execute("PRAGMA journal_mode=OFF")
    db.executescript("""
      CREATE TABLE source(input TEXT,line INTEGER,offset INTEGER,bytes INTEGER,sha TEXT,original TEXT,PRIMARY KEY(input,line));
      CREATE TABLE item_ids(id TEXT PRIMARY KEY);
      CREATE TABLE dependency_ids(id TEXT PRIMARY KEY);
      CREATE TABLE raw_accounting(line INTEGER PRIMARY KEY);
      CREATE TABLE pointer_gaps(id TEXT PRIMARY KEY);
      CREATE TABLE unresolved_pointers(id TEXT PRIMARY KEY);
      CREATE TABLE expected_resource_relations(line INTEGER PRIMARY KEY,original TEXT);
      CREATE TABLE observed_resource_relations(line INTEGER,original TEXT,PRIMARY KEY(line,original));
    """)
    source_counts, input_hashes = {}, {}
    for name in INPUTS:
        print(json.dumps({"phase": "index_source_coordinates", "input": name}), flush=True)
        path = args.audit / name
        count = 0
        for line, offset, length, digest, row in physical_rows(path):
            original = row.get("id") if row else None
            if not isinstance(original, str):
                original = None
            db.execute("INSERT INTO source VALUES(?,?,?,?,?,?)", (name, line, offset, length, digest, original))
            # The documented input namespace, not a copied mechanism/type classifier.
            if name == "relations.jsonl" and row and any(isinstance(row.get(k), str) and row[k].startswith("resource:") for k in ("from", "to")):
                db.execute("INSERT INTO expected_resource_relations VALUES(?,?)", (line, original))
            count += 1
        db.commit()
        source_counts[name] = count
        input_hashes[name] = sha(path)
    input_hashes["inputs.json"] = sha(args.audit / "inputs.json")
    summary = json.loads((args.inventory / "summary.json").read_text(encoding="utf-8-sig"))
    index = json.loads((args.inventory / "index.json").read_text(encoding="utf-8-sig"))
    for name in ("summary", "command"):
        actual = sha(args.inventory / index[name]["path"])
        require(all(actual[k] == index[name][k] for k in ("sha256", "bytes")), "metadata_hash", metadataFile=name)
    manifest_path = args.inventory / summary["outputs"]["manifest"]
    actual_manifest = sha(manifest_path)
    require(all(actual_manifest[k] == summary["outputs"][k] for k in ("sha256", "bytes")), "manifest_hash")
    counts, bytes_by_collection, parts, natures, kinds, domains, resolutions, gap_codes, fatal_codes = (Counter() for _ in range(9))
    witness_roles = Counter()
    source_cache = OrderedDict()
    source_refs = 0
    accepted_pointer_states = {"resolved", "null_reference"}
    for _, _, _, _, chunk in physical_rows(manifest_path):
        require(chunk is not None, "chunk_index_json")
        if chunk is None:
            continue
        collection = chunk["collection"]
        path = (args.inventory / chunk["path"]).resolve()
        require(path.is_relative_to(args.inventory), "chunk_path_inside_inventory")
        if not path.is_relative_to(args.inventory):
            continue
        print(json.dumps({"phase": "verify_chunk", "collection": collection, "part": parts[collection] + 1}), flush=True)
        rows, size, digest = 0, 0, hashlib.sha256()
        with path.open("rb") as stream:
            for data in stream:
                rows += 1
                size += len(data)
                digest.update(data)
                row = json.loads(data)
                require(row.get("schema") == "etg.resource-variant-inventory/1", "row_schema")
                require(all(row.get(k) == v for k, v in STATES.items()), "initial_states")
                require(row.get("runtimeReachabilityProven") is not True, "no_runtime_proof_promoted")
                source = row.get("source")
                for source_field in ("source", "bindingSource", "relationSource"):
                    source_ref = row.get(source_field)
                    if source_ref and "line" in source_ref:
                        key = (source_ref.get("input"), source_ref.get("line"))
                        found = source_cache.get(key)
                        if found is None:
                            found = db.execute("SELECT offset,bytes,sha,original FROM source WHERE input=? AND line=?", key).fetchone()
                            if len(source_cache) >= 4096:
                                source_cache.popitem(last=False)
                            if found:
                                source_cache[key] = found
                        require(found is not None, "source_row_exists", collection=collection, sourceField=source_field)
                        if found:
                            require((source_ref.get("byteOffset"), source_ref.get("byteLength"), source_ref.get("rowSha256")) == found[:3],
                                    "source_byte_coordinates_and_hash", collection=collection, sourceField=source_field)
                        source_refs += 1
                if collection == "input_identities" and row.get("role") == "audit_input":
                    expected = input_hashes.get(Path(row["path"]).name)
                    require(expected is not None and all(row.get(k) == expected[k] for k in ("sha256", "bytes")),
                            "audit_snapshot_matches_independent_read")
                if collection == "items":
                    try:
                        db.execute("INSERT INTO item_ids VALUES(?)", (row["id"],))
                    except sqlite3.IntegrityError:
                        require(False, "item_identity_unique")
                    require(bool(source and "line" in source), "item_has_exact_source")
                    source_meta = source_cache.get((source.get("input"), source.get("line"))) if source else None
                    require(source_meta is not None and source_meta[3] == row.get("originalInputId"), "item_original_source_id")
                    witness = row.get("reachability", {})
                    role = witness.get("witnessRole")
                    witness_roles[role or "unproven"] += 1
                    require(witness.get("configurationOccurrenceReachabilityProven") is False, "witness_not_variant_proof")
                    if role:
                        require(role in ("subject", "owner") and witness.get("witnessVertexId") == row.get("subjectId" if role == "subject" else "ownerId"),
                                "witness_explicit_role_and_identity")
                    require(row.get("visibleMechanismConfirmed") is False, "no_item_acceptance")
                    require(row.get("classificationIsCoverageProof") is False, "no_class_coverage")
                    require(isinstance(row.get("fieldPath"), str), "item_field_path")
                    natures[row["nature"]] += 1
                    kinds[row["kind"]] += 1
                    domains[row["domainHint"]] += 1
                if collection == "dependencies":
                    try:
                        db.execute("INSERT INTO dependency_ids VALUES(?)", (row["id"],))
                    except sqlite3.IntegrityError:
                        require(False, "dependency_identity_unique")
                    resolutions[row["resolution"]] += 1
                    if source and source.get("input") == "relations.jsonl":
                        db.execute("INSERT OR IGNORE INTO observed_resource_relations VALUES(?,?)", (source["line"], row.get("originalInputId")))
                    if row.get("pointer") is not None and row["resolution"] not in accepted_pointer_states:
                        db.execute("INSERT OR IGNORE INTO unresolved_pointers VALUES(?)", (row["id"],))
                    if row["resolution"] == "unverified_external_binding":
                        require(row.get("nativeExternalBindingVerified") is False, "external_candidate_not_promoted")
                if collection == "reconciliation":
                    require(source and source.get("input") == "inventory.jsonl", "raw_accounting_source")
                    try:
                        db.execute("INSERT INTO raw_accounting VALUES(?)", (source["line"],))
                    except sqlite3.IntegrityError:
                        require(False, "raw_accounting_occurrence_unique")
                    expected = db.execute("SELECT original FROM source WHERE input=? AND line=?", ("inventory.jsonl", source["line"])).fetchone()
                    require(expected is not None and expected[0] == row.get("originalInputId"), "original_inventory_id_preserved")
                if collection == "gaps":
                    gap_codes[row["code"]] += 1
                    if row.get("invalidatesEnumeration"):
                        fatal_codes[row["code"]] += 1
                    if row.get("dependencyId"):
                        db.execute("INSERT OR IGNORE INTO pointer_gaps VALUES(?)", (row["dependencyId"],))
        require(rows == chunk["rows"], "chunk_row_count", collection=collection)
        require(size == chunk["bytes"], "chunk_byte_count", collection=collection)
        require(digest.hexdigest() == chunk["sha256"], "chunk_sha256", collection=collection)
        counts[collection] += rows
        bytes_by_collection[collection] += size
        parts[collection] += 1
        db.commit()
    for name, values in summary["outputs"]["collections"].items():
        require({"rows": counts[name], "chunks": parts[name], "bytes": bytes_by_collection[name]} == values, "collection_totals", collection=name)
    require(set(counts) == set(summary["outputs"]["collections"]), "collection_set")
    require(sum(parts.values()) == summary["outputs"]["chunks"], "chunk_total")
    for name, actual in (("itemNatures", natures), ("itemKinds", kinds), ("domainHints", domains),
                         ("referenceResolutionCounts", resolutions), ("gapCounts", gap_codes), ("fatalCounts", fatal_codes)):
        require(dict(actual) == summary[name], "summary_" + name)
    require(dict(witness_roles) == summary["itemWitnessRoleCounts"], "summary_item_witness_role_counts")
    for name, actual in source_counts.items():
        require(actual == summary["rawInputRows"].get(name), "source_row_totals", input=name)
    accounted = db.execute("SELECT COUNT(*) FROM raw_accounting").fetchone()[0]
    require(accounted == source_counts["inventory.jsonl"], "all_original_inventory_occurrences_accounted")
    expected_relations = db.execute("SELECT COUNT(*) FROM expected_resource_relations").fetchone()[0]
    accounted_relations = db.execute("SELECT COUNT(*) FROM expected_resource_relations e WHERE EXISTS(SELECT 1 FROM observed_resource_relations o WHERE e.line=o.line AND e.original IS o.original)").fetchone()[0]
    require(expected_relations == summary["counts"]["auditResourceRelationOccurrences"], "independent_resource_relationship_count")
    require(accounted_relations == expected_relations, "all_original_resource_relationship_occurrences_accounted")
    missing_gaps = db.execute("SELECT COUNT(*) FROM unresolved_pointers p LEFT JOIN pointer_gaps g ON p.id=g.id WHERE g.id IS NULL").fetchone()[0]
    require(missing_gaps == 0, "every_unresolved_pointer_has_explicit_gap")
    unresolved_count = db.execute("SELECT COUNT(*) FROM unresolved_pointers").fetchone()[0]
    require(summary["globalDenominatorFinal"] is False and summary["acceptedMechanisms"] == 0 and summary["terminalItems"] == 0,
            "summary_not_acceptance")
    result = {"schema": "etg.resource-variant-output-verification/1", "startedUtc": started,
              "finishedUtc": datetime.now(timezone.utc).isoformat(), "elapsedSeconds": round(time.monotonic() - timer, 3),
              "argv": [sys.executable, *sys.argv], "verifierSha256": sha(Path(__file__)),
              "inventory": str(args.inventory), "audit": str(args.audit), "sourceInputHashes": input_hashes,
              "exitCode": 1 if errors else 0, "evidenceChecksPassed": not bool(errors),
              "enumeratorExitCode": summary["exitCode"], "inputEnumerationValid": summary["inputEnumerationValid"],
              "globalDenominatorFinal": False, "acceptedMechanisms": 0,
              "exactCollectionCounts": dict(counts), "sourceRows": source_counts,
              "rawInventoryRowsAccounted": accounted, "sourceCoordinateReferencesChecked": source_refs,
              "expectedResourceRelationshipOccurrences": expected_relations,
              "resourceRelationshipOccurrencesAccounted": accounted_relations,
              "resourceRelationshipOccurrencesMissing": expected_relations - accounted_relations,
              "unresolvedPointerOccurrences": unresolved_count, "unresolvedPointersWithoutGap": missing_gaps,
              "checks": dict(checks), "errorCounts": dict(errors), "boundedErrorSamples": samples}
    db.close()
    Path(db_name).unlink()
    with (args.out / "verification.json").open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2, sort_keys=True)
        stream.write("\n")
    print(json.dumps({k: result[k] for k in ("exitCode", "evidenceChecksPassed", "enumeratorExitCode", "exactCollectionCounts", "errorCounts")}), flush=True)
    return result["exitCode"]


if __name__ == "__main__":
    raise SystemExit(main())
