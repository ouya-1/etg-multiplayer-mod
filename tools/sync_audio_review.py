"""Independent artifact/provenance checks, not audio semantics or runtime acceptance."""
from __future__ import annotations

import argparse
from collections import Counter
from contextlib import closing
import hashlib
import json
from pathlib import Path
import sqlite3
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent / "audio_inventory"))
from common import filesystem_path

POLICY = {"synchronization_required": True, "terminal": False,
          "product_verification": False, "network_independent_exclusion": False,
          "runtime_ownership": "unresolved"}
LIMIT = 16 * 1024 * 1024
STREAMS = ("inputs", "items", "occurrences", "gaps", "facts")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def number(value):
    require(type(value) is int and value >= 0, "Invalid nonnegative count")
    return value


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, "Duplicate JSON key")
        result[key] = value
    return result


def decode(raw):
    return json.loads(raw, object_pairs_hook=unique_object,
                      parse_constant=lambda value: require(False, "Nonfinite JSON number"))


def identity(path):
    path = filesystem_path(path)
    with path.open("rb") as stream:
        sha = hashlib.file_digest(stream, "sha256").hexdigest()
    return {"path": str(path), "sha256": sha, "size": path.stat().st_size}


def check_file(path, expected):
    actual = identity(path)
    require(actual["sha256"] == expected["sha256"].lower(), "File hash mismatch: " + str(path))
    if "size" in expected:
        require(actual["size"] == number(expected["size"]), "File size mismatch")
    return actual


def local(root, name):
    path = (root / name).resolve()
    require(path.is_relative_to(root), "Artifact path outside inventory")
    return path


def stable_id(*values):
    return hashlib.sha256(json.dumps(values, ensure_ascii=True, sort_keys=True,
                                    separators=(",", ":"), allow_nan=False).encode()).hexdigest()


def review(index_path, out):
    index_path, out = Path(index_path).resolve(), Path(out).resolve()
    out.mkdir(parents=True, exist_ok=False)
    root = index_path.parent
    frozen = [identity(index_path)]
    index = decode(index_path.read_bytes())
    require(index["schema"] == "etg.offline-audio-inventory.v1", "Unsupported inventory schema")
    require(index.get("scope") == "offline_audio_metadata_only", "Unexpected inventory scope")
    result_path = local(root, index["result"]["path"])
    frozen.append(check_file(result_path, index["result"]))
    result = decode(result_path.read_bytes())
    require(result["schema"] == index["schema"] and result["outputs"] == index["chunks"],
            "Index/result disagreement")
    require(set(index["chunks"]) == set(STREAMS), "Unexpected stream set")
    require(result["input_integrity_valid"] is True, "Upstream input integrity not valid")
    require(result["inventory_only"] is True and result["usable_as_sync_coverage"] is False,
            "Inventory promoted to coverage")
    require(set(result["policy"]) == set(POLICY)
            and all(type(result["policy"][key]) is type(value) and result["policy"][key] == value
                    for key, value in POLICY.items()), "Unexpected inventory policy")
    require(type(index["exit_code"]) is int and index["exit_code"] in (0, 2)
            and type(result["exit_code"]) is int and index["exit_code"] == result["exit_code"],
            "Invalid inventory exit")
    for category in ("tool_hashes", "dependency_hashes"):
        require(bool(result[category]), "Missing tool/dependency identities")
        for entry in result[category]:
            frozen.append(check_file(entry["path"], entry))

    counts, counters = {}, {}
    provenance_count = 0
    chunks_seen = set()
    with closing(sqlite3.connect(out / "review.sqlite")) as db:
        db.executescript("""
            CREATE TABLE inputs(id TEXT PRIMARY KEY, path TEXT, status TEXT);
            CREATE TABLE items(id TEXT PRIMARY KEY, kind TEXT, expected INTEGER, observed INTEGER DEFAULT 0);
            CREATE TABLE row_ids(stream TEXT, id TEXT, PRIMARY KEY(stream,id));
        """)
        for stream_name in STREAMS:
            total = 0
            for chunk in index["chunks"][stream_name]["chunks"]:
                path = local(root, chunk["path"])
                require(path not in chunks_seen, "Duplicate chunk")
                chunks_seen.add(path)
                frozen.append(check_file(path, chunk))
                count = 0
                with path.open("rb") as stream:
                    while raw := stream.readline(LIMIT + 1):
                        require(len(raw) <= LIMIT, "Oversize output row")
                        row = decode(raw)
                        require(isinstance(row, dict), "Output row is not object")
                        rid = row["id"]
                        require(type(rid) in (str, int) and bool(rid), "Invalid row identity")
                        db.execute("INSERT INTO row_ids VALUES(?,?)", (stream_name, str(rid)))
                        if stream_name != "inputs":
                            require(all(type(row.get(key)) is type(value) and row[key] == value
                                        for key, value in POLICY.items()), "Row policy promoted")
                        if stream_name == "inputs":
                            require(row["status"] in ("parsed", "linked_verified", "metadata_only", "unsupported"),
                                    "Unverified input status")
                            frozen.append(check_file(row["path"], row))
                            require(rid == stable_id("input", row["path"], row["sha256"]),
                                    "Input identity mismatch")
                            db.execute("INSERT INTO inputs VALUES(?,?,?)", (rid, row["path"], row["status"]))
                            for key in ("role", "status"):
                                counters.setdefault("input_counts_by_" + key, Counter())[row[key]] += 1
                        elif stream_name == "items":
                            require(rid == stable_id("item", row["kind"], row["identity"]), "Item identity mismatch")
                            db.execute("INSERT INTO items(id,kind,expected) VALUES(?,?,?)",
                                       (rid, row["kind"], number(row["occurrence_count"])))
                            counters.setdefault("item_counts_by_type", Counter())[row["kind"]] += 1
                        else:
                            inp = row.get("input_id")
                            source = db.execute("SELECT path,status FROM inputs WHERE id=?", (inp,)).fetchone()
                            require(source is not None or (inp is None and stream_name != "occurrences"),
                                    "Dangling input reference")
                            if stream_name == "occurrences":
                                item = db.execute("SELECT kind FROM items WHERE id=?", (row["item_id"],)).fetchone()
                                require(item is not None, "Dangling item reference")
                                require(row["input_status"] == source[1] and row["parse_valid"] is True,
                                        "Invalid occurrence parse status")
                                require(rid == stable_id("occurrence", row["item_id"], inp,
                                                         row["provenance"], row["detail"]),
                                        "Occurrence identity mismatch")
                                db.execute("UPDATE items SET observed=observed+1 WHERE id=?", (row["item_id"],))
                                counters.setdefault("occurrence_counts_by_type", Counter())[item[0]] += 1
                                provenance = row["provenance"]
                                if "record_sha256" in provenance:
                                    offset, length = number(provenance["byte_offset"]), number(provenance["byte_length"])
                                    require(length <= LIMIT, "Oversize source coordinate")
                                    with filesystem_path(source[0]).open("rb") as original:
                                        original.seek(offset)
                                        data = original.read(length)
                                    require(len(data) == length and hashlib.sha256(data).hexdigest()
                                            == provenance["record_sha256"], "Source coordinate mismatch")
                                    provenance_count += 1
                                if "linked_input_id" in provenance and provenance["linked_input_id"] is not None:
                                    linked = db.execute("SELECT status FROM inputs WHERE id=?",
                                                        (provenance["linked_input_id"],)).fetchone()
                                    require(linked is not None and linked[0] == provenance["linked_input_status"],
                                            "Dangling linked provenance")
                            elif stream_name == "gaps":
                                n = number(row["affected_count"])
                                require(n > 0 and row["severity"] != "integrity", "Invalid or integrity gap")
                                counters.setdefault("gap_counts_by_type", Counter())[row["kind"]] += n
                                counters.setdefault("gap_counts_by_severity", Counter())[row["severity"]] += n
                            else:
                                counters.setdefault("fact_counts_by_type", Counter())[row["kind"]] += 1
                        count += 1
                require(count == number(chunk["rows"]), "Chunk row count mismatch")
                total += count
                check_file(path, chunk)
            require(total == number(index["chunks"][stream_name]["rows"]), "Stream count mismatch")
            counts[stream_name] = total
            db.commit()
        require(db.execute("SELECT count(*) FROM items WHERE expected != observed").fetchone()[0] == 0,
                "Item occurrence count mismatch")
        require(number(result["runtime_ownership_unresolved_items"]) == counts["items"], "Ownership count mismatch")
        for key in ("input_counts_by_role", "input_counts_by_status", "item_counts_by_type",
                    "occurrence_counts_by_type", "gap_counts_by_type", "gap_counts_by_severity", "fact_counts_by_type"):
            require(all(type(value) is int for value in result[key].values()), "Invalid aggregate count type")
            require(dict(counters.get(key, {})) == result[key], "Aggregate mismatch: " + key)
        require(result["status"] == ("completed_with_explicit_gaps" if counts["gaps"]
                                    else "completed_supported_scope_only")
                and result["exit_code"] == (2 if counts["gaps"] else 0), "Gap/exit status mismatch")
    for entry in frozen:
        check_file(entry["path"], entry)
    report = {"schema": "etg.audio-artifact-review/1", "exitCode": 0,
              "command": [sys.executable, *sys.argv], "verifier": identity(__file__),
              "index": frozen[0], "result": frozen[1], "counts": counts,
              "sourceByteCoordinatesChecked": provenance_count,
              "fileIdentityChecks": len(frozen), "itemsClosed": 0, "terminalItems": 0,
              "globalDenominatorFinal": False, "nativeRuntime": False,
              "scope": "All published rows, identities, counts, references and declared byte hashes; "
                       "does not establish parser completeness, missing resource reachability, "
                       "bank/XML co-generation, ownership, playback or network correctness."}
    with (out / "result.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--index", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    report = review(args.index, args.out)
    print(json.dumps({key: report[key] for key in ("counts", "sourceByteCoordinatesChecked", "itemsClosed")}))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
