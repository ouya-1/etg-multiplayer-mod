"""Bind exact dispatch annotations to existing inventory IDs without promoting coverage."""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import sqlite3
import sys

from sync_inventory import canonical, identity, rows, write_json


STATUSES = {"fixed-declared-target", "runtime-dispatch", "unresolved"}


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def checked(descriptor):
    actual = identity(descriptor["path"])
    if (actual["size"] != descriptor.get("size", descriptor.get("bytes"))
            or actual["sha256"] != descriptor["sha256"].upper()
            or descriptor.get("error") is not None):
        raise ValueError("Artifact identity drift: " + descriptor["path"])
    return actual


def build(base_index, resolver_result, out):
    base_index, resolver_result, out = map(lambda p: Path(p).resolve(),
                                          (base_index, resolver_result, out))
    out.mkdir(exist_ok=False)
    frozen = [identity(base_index), identity(resolver_result)]
    base, result = load(base_index), load(resolver_result)
    if base.get("schema") != 1 or result.get("schema") != 1:
        raise ValueError("Unsupported inventory or resolver schema.")
    if (result.get("toolName") != "dispatch-resolution" or result.get("readComplete") is not True
            or result.get("outputComplete") is not True or result.get("rowConservation") is not True
            or result.get("outcome") not in ("completed", "partial-resolution")
            or result.get("problemCount") != 0 or result["counts"].get("invalidRows") != 0
            or type(result.get("exit")) is not int or result["exit"] not in (0, 1)
            or any(type(value) is not int or value < 0 for value in result["counts"].values())
            or any(result.get(key) is not False for key in ("productVerification", "gameLaunched", "deployed"))):
        raise ValueError("Resolver receipt is incomplete, invalid, or claims product acceptance.")
    for key in ("inputs", "unresolved", "tool"):
        frozen.append(checked(result["identities"][key]))
    for artifact in frozen[2:4]:
        if artifact not in base["inputIdentities"]:
            raise ValueError("Resolver source is not the original inventory input.")
    for reference in result["identities"]["references"]:
        frozen.append(checked(reference))
    frozen.append(checked(result["resolutions"]))
    native = {}
    for entry in result["nativeInputs"]:
        if entry.get("hashMatched") is not True or entry.get("error") is not None:
            raise ValueError("Native input is not hash matched.")
        artifact = checked(entry)
        if artifact["sha256"] != entry["expectedSha256"].upper():
            raise ValueError("Native expected hash mismatch.")
        key = str(Path(artifact["path"]).resolve()).casefold()
        if key in native:
            raise ValueError("Duplicate native input.")
        native[key] = artifact["sha256"]
        frozen.append(artifact)
    db = sqlite3.connect(out / "inventory-ids.sqlite")
    counts, reasons, other_kinds = Counter(), Counter(), Counter()
    chunks, batch = [], []
    physical_rows = other_rows = duplicate_ids = total = 0
    seen_raw = set()

    def flush():
        if not batch:
            return
        path = out / ("items-%04d.jsonl" % len(chunks))
        with path.open("x", encoding="utf-8", newline="\n") as stream:
            for value in batch:
                stream.write(canonical(value) + "\n")
        chunks.append(dict(identity(path), count=len(batch),
                           firstSourceLine=batch[0]["sourceLine"], lastSourceLine=batch[-1]["sourceLine"]))
        batch.clear()

    try:
        db.execute("CREATE TABLE gaps(id TEXT PRIMARY KEY)")
        for descriptor in base["chunks"]:
            frozen.append(checked(descriptor))
            for _, item in rows(descriptor["path"]):
                if item["kind"] == "enumeration_gap":
                    db.execute("INSERT INTO gaps VALUES(?)", (item["id"],))
        db.commit()
        annotations = iter(rows(result["resolutions"]["path"]))
        with Path(result["identities"]["unresolved"]["path"]).open("rb") as raw:
            for number, line in enumerate(raw, 1):
                physical_rows += 1
                payload = line.removeprefix(b"\xef\xbb\xbf") if number == 1 else line
                payload = payload.rstrip(b"\r\n")
                issue = json.loads(payload)
                if issue["kind"] != "virtual_dispatch":
                    other_rows += 1
                    other_kinds[issue["kind"]] += 1
                    continue
                next_row = next(annotations, None)
                if next_row is None:
                    raise ValueError("Missing dispatch occurrence.")
                annotation = next_row[1]
                if (type(annotation["sourceLine"]) is not int or annotation["sourceLine"] != number
                        or annotation["rawId"] != issue["id"]
                        or annotation["rawLineSha256"].upper() != hashlib.sha256(payload).hexdigest().upper()
                        or annotation["site"] != issue["evidence"]["site"]
                        or annotation["declaredTarget"] != issue["evidence"]["target"]):
                    raise ValueError("Dispatch occurrence identity mismatch at line " + str(number))
                status, target = annotation["status"], annotation["target"]
                if status not in STATUSES or not isinstance(annotation["reason"], str) or not annotation["reason"]:
                    raise ValueError("Invalid dispatch classification.")
                if status == "unresolved":
                    if target is not None:
                        raise ValueError("Unresolved occurrence has a positive target.")
                else:
                    site = annotation["site"]
                    site_path = str(Path(site["path"]).resolve()).casefold()
                    if native.get(site_path) != site["hash"].upper():
                        raise ValueError("Source site is not hash-bound to an input.")
                    if not isinstance(target, dict):
                        raise ValueError("Resolved occurrence has no target.")
                    target_path = str(Path(target["path"]).resolve()).casefold()
                    if native.get(target_path) != target["sha256"].upper():
                        raise ValueError("Target is not hash-bound to an input.")
                    if (type(target["token"]) is not int or target["token"] & 0xff000000 != 0x06000000
                            or target["token"] & 0xffffff == 0 or not target["signature"]
                            or any(type(target[key]) is not bool for key in
                                   ("isVirtual", "isFinal", "declaringTypeSealed"))):
                        raise ValueError("Invalid target metadata.")
                    if status == "fixed-declared-target":
                        expected = ("nonvirtual-declared-method" if not target["isVirtual"] else
                                    "final-virtual-declared-method" if target["isFinal"] else
                                    "sealed-declaring-type" if target["declaringTypeSealed"] else None)
                        if annotation["reason"] != expected or expected is None:
                            raise ValueError("Fixed target is not supported by metadata.")
                gap = "enumeration-gap:" + hashlib.sha256(canonical(issue).encode()).hexdigest()
                if db.execute("SELECT 1 FROM gaps WHERE id=?", (gap,)).fetchone() is None:
                    raise ValueError("Original occurrence is absent from the existing inventory.")
                duplicate_ids += int(issue["id"] in seen_raw)
                seen_raw.add(issue["id"])
                counts[status] += 1
                reasons[annotation["reason"]] += 1
                total += 1
                batch.append({"id": gap, "sourceLine": number, "resolution": annotation,
                              "terminal": False, "coveragePromotion": False,
                              "scope": "declared-method-dispatch-only"})
                if len(batch) == 4096:
                    flush()
        if next(annotations, None) is not None:
            raise ValueError("Unexpected extra dispatch occurrence.")
        expected_counts = dict(counts)
        for status in STATUSES:
            expected_counts.setdefault(status, 0)
        expected_counts.update(virtualIssues=total, inputRows=physical_rows, otherRows=other_rows,
                               invalidRows=0, duplicateRawIds=duplicate_ids)
        if expected_counts != result["counts"] or dict(other_kinds) != result["otherKinds"]:
            raise ValueError("Resolver occurrence counts do not match source rows.")
        if (result["exit"] == 1) != (counts["unresolved"] != 0):
            raise ValueError("Resolver exit does not match complete partial resolution.")
        if result["outcome"] != ("partial-resolution" if result["exit"] == 1 else "completed"):
            raise ValueError("Resolver outcome does not match verified rows.")
        flush()
        for artifact in frozen:
            checked(artifact)
        index = {
            "schema": 1, "kind": "dispatch-resolution-overlay", "baseInventory": frozen[0],
            "resolverResult": frozen[1], "command": sys.argv, "exit": 0,
            "tool": identity(__file__), "sharedTool": identity(Path(__file__).with_name("sync_inventory.py")),
            "records": total, "byStatus": dict(counts), "byReason": dict(reasons), "chunks": chunks,
            "verifiedInputs": frozen[2:], "baseRecords": base["records"], "baseTerminal": base["terminal"],
            "baseDenominators": base["denominators"], "itemsClosed": 0, "coveragePromotion": False,
            "semanticExhaustionVerified": False, "nativeExecution": False, "deploy": False,
            "scope": "Existing gaps retained. Fixed declared targets do not prove receivers, return values, "
                     "resource reachability, sync behavior, or mechanism acceptance."
        }
        write_json(out / "index.json", index)
        print(canonical({"records": total, "byStatus": dict(counts), "itemsClosed": 0, "out": str(out)}))
        return index
    finally:
        db.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base-index", required=True)
    parser.add_argument("--resolver-result", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()
    build(args.base_index, args.resolver_result, args.out)
