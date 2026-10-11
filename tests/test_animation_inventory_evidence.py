"""Matched scanner regression, slice integrity and frozen product/audit identities."""
import argparse
from collections import Counter
import json
import os
from pathlib import Path
import subprocess
import sys

PROJECT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(PROJECT / "tools"))
from sync_inventory import identity, rows, write_json


def verify(before, index_path, audit, build, out, path_before=None, previous_index=None):
    before, index_path, audit, build, out = [Path(p).resolve() for p in (before, index_path, audit, build, out)]
    out.mkdir(exist_ok=False)
    fixture = PROJECT / "tests/sync_audit/test_animation_inventory.py"
    commands = []
    if path_before is not None or previous_index is not None:
        assert path_before is not None and previous_index is not None
        path_fixture = PROJECT / "tests/sync_audit/test_animation_slice.py"
        for label, source, expected in (("paths-before", path_before, 1),
                                       ("paths-after", PROJECT / "tools/sync_animation_inventory.py", 0)):
            env = {**os.environ, "ETGM_ANIMATION_SOURCE": str(Path(source).resolve())}
            command = [sys.executable, "-W", "error::ResourceWarning", str(path_fixture), "-v"]
            result = subprocess.run(command, cwd=PROJECT, env=env, capture_output=True)
            log = out / (label + ".log")
            with log.open("xb") as stream:
                stream.write(result.stdout + result.stderr)
            text = (result.stdout + result.stderr).decode("utf-8", errors="replace")
            assert result.returncode == expected and "Ran 9 tests" in text
            assert "ERROR" not in text
            assert ("FAILED (failures=3)" if expected else "\nOK") in text
            commands.append({"command": command, "environment": {"ETGM_ANIMATION_SOURCE": env["ETGM_ANIMATION_SOURCE"]},
                             "exit": result.returncode, "source": identity(source),
                             "fixture": identity(path_fixture), "log": identity(log)})
    for label, source, expected in (("before", before, 1),
                                    ("after", PROJECT / "tools/sync_audit/resources.py", 0)):
        env = {**os.environ, "ETGM_RESOURCE_SOURCE": str(source)}
        command = [sys.executable, str(fixture), "-v"]
        result = subprocess.run(command, cwd=PROJECT, env=env, capture_output=True)
        log = out / (label + ".log")
        with log.open("xb") as stream:
            stream.write(result.stdout + result.stderr)
        text = (result.stdout + result.stderr).decode("utf-8", errors="replace")
        assert result.returncode == expected, label + " unexpected exit"
        assert "Ran 11 tests" in text and "ERROR" not in text, label + " fixture did not finish"
        assert ("FAILED (failures=8)" if label == "before" else "\nOK") in text
        commands.append({"command": command, "environment": {"ETGM_RESOURCE_SOURCE": str(source)},
                         "exit": result.returncode, "source": identity(source), "log": identity(log)})
    command = [sys.executable, "-W", "error::ResourceWarning", "-m", "unittest", "discover",
               "-s", "tests/sync_audit", "-p", "test_*.py", "-v"]
    result = subprocess.run(command, cwd=PROJECT, capture_output=True)
    with (out / "tools.log").open("xb") as stream:
        stream.write(result.stdout + result.stderr)
    assert result.returncode == 0, "Full current tool suite failed"
    commands.append({"command": command, "exit": result.returncode, "log": identity(out / "tools.log")})
    index = json.loads(index_path.read_text(encoding="utf-8-sig"))
    for source in index["inputs"]:
        assert identity(source["path"]) == source, "Slice input drift: " + source["path"]
    kinds, states, seen, frames = Counter(), Counter(), set(), set()
    preserved = {}
    for chunk in index["chunks"]:
        assert identity(chunk["path"])["sha256"] == chunk["sha256"], "Chunk hash drift"
        entries = [r for _, r in rows(chunk["path"])]
        assert len(entries) == chunk["count"] and entries[0]["id"] == chunk["firstId"]
        assert entries[-1]["id"] == chunk["lastId"]
        for item in entries:
            assert item["id"] not in seen, "Duplicate item"
            seen.add(item["id"])
            frames.add(item["baseFrameId"])
            kinds[item["kind"]] += 1
            states[item["currentState"]] += 1
            assert not item["terminal"] and not item["regressions"], "Enumeration promoted"
            assert item["sync"]["required"] and not item["localIndependent"]["userConfirmed"]
            assert len(item["faultApplicability"]) == 10
            preserved[item["id"]] = {k: item[k] for k in
                                     ("baseFrameId", "dependencies", "currentState", "terminal", "regressions",
                                      "localIndependent", "authoredFrame", "source", "kind")}
            if index["schema"] >= 2:
                paths = item["nativeExecutionPaths"]
                expected = (3 if item["kind"] == "unclassified-eventOutline" else
                            2 if item["kind"] in ("callback", "audio", "vfx-start", "vfx-stop", "emissive") else 0)
                assert len(paths) == expected
                assert item["consumerReview"] == ("known entrypoints; owner mapping pending" if paths else "pending")
                assert item["nativeCallPath"] == (paths[0] if paths else None)
                if paths:
                    assert item["nativePredicate"] == paths[0]["predicate"]
                for path in paths:
                    assert path["ownerMappingRequired"]
                    assert any(r["path"] == path["path"] for r in index["inputs"])
    assert len(seen) == index["records"] and len(frames) == index["authoredFrames"]
    assert dict(kinds) == index["byKind"] and dict(states) == index["states"]
    assert index["terminal"] == 0 and not index["scopeComplete"] and not index["nativeExecution"]
    prior_revision = None
    if previous_index is not None:
        previous_index = Path(previous_index).resolve()
        previous = json.loads(previous_index.read_text(encoding="utf-8-sig"))
        old_items = {}
        for chunk in previous["chunks"]:
            assert identity(chunk["path"])["sha256"] == chunk["sha256"]
            for _, item in rows(chunk["path"]):
                assert item["id"] not in old_items
                old_items[item["id"]] = {k: item[k] for k in preserved[next(iter(preserved))]}
        assert old_items == preserved, "Item identities, state or native resource evidence changed"
        assert previous["records"] == index["records"] and previous["schema"] < index["schema"]
        prior_revision = {"index": identity(previous_index), "itemsPreserved": len(preserved),
                          "beforeSchema": previous["schema"], "afterSchema": index["schema"],
                          "matchedPathChecks": 9, "beforeFailures": 3, "afterFailures": 0}
    candidate = json.loads(build.read_text(encoding="utf-8-sig"))
    assert candidate["compileExit"] == 0
    for record in candidate["sources"]:
        assert identity(record["path"]) == record, "Product drift since genuine API build"
    for record in candidate["references"] + [candidate[k] for k in ("compiler", "response", "log", "artifact")]:
        assert identity(record["path"]) == record, "Genuine API build identity drift"
    assert {Path(r["path"]).resolve() for r in candidate["sources"]} == set((PROJECT / "src").glob("*.cs"))
    validation = json.loads((audit / "audit-validation.json").read_text(encoding="utf-8-sig"))
    repeat = json.loads((audit / "final-repeatability.json").read_text(encoding="utf-8-sig"))
    assert validation["status"] == repeat["status"] == "PASS"
    assert all(repeat["comparison"].values())
    prior = PROJECT / "local/sync-audit-20261009-000500/findings.jsonl"
    old = {r["id"]: r for _, r in rows(prior)}
    differences = []
    for _, record in rows(audit / "findings.jsonl"):
        previous = old.get(record["id"], {})
        if previous.get("seedStatus") != record.get("seedStatus"):
            differences.append({"id": record["id"], "before": previous.get("seedStatus"),
                                "after": record.get("seedStatus"),
                                "verificationLevel": record["verificationLevel"]})
    report = {
        "command": sys.argv, "exit": 0, "commands": commands, "fixture": identity(fixture),
        "runner": identity(__file__), "index": identity(index_path), "verifiedItems": len(seen),
        "byKind": dict(kinds), "terminal": 0, "beforeFailures": 8, "afterFailures": 0,
        "frozenProductBuild": identity(build), "productSourcesVerified": len(candidate["sources"]),
        "frozenAudit": identity(audit / "audit-validation.json"), "repeat": identity(audit / "final-repeatability.json"),
        "auditDifferences": differences,
        "scope": "Scanner/tool regression and index integrity only. Not per-item product implementation or native acceptance.",
        "auditVersionBoundary": "The frozen full audit precedes the scanner fix; current scanner changes have separate matched regression evidence.",
        "previousSlice": prior_revision,
        "remaining": ["Implement authenticated authored-audio transport without callbacks",
                      "Resolve item-specific owner authority for known and unresolved consumers",
                      "Per-item product regressions, fault decisions and native validation",
                      "Full semantic denominator beyond this animation refinement"],
    }
    write_json(out / "result.json", report)
    print(json.dumps({"result": str(out / "result.json"), "items": len(seen),
                      "beforeFailures": 8, "afterFailures": 0, "exit": 0}))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ("before", "index", "audit", "build", "out"):
        parser.add_argument("--" + flag, type=Path, required=True)
    parser.add_argument("--path-before", type=Path)
    parser.add_argument("--previous-index", type=Path)
    args = parser.parse_args()
    verify(args.before, args.index, args.audit, args.build, args.out, args.path_before, args.previous_index)
