"""Bind the fresh audit to the tested candidate; never promote semantic coverage."""
import argparse
from collections import Counter
from datetime import datetime
import hashlib
import json
from pathlib import Path
import sys


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def rows(path):
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            if line.strip():
                yield json.loads(line)


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def identity(path):
    return {"path": str(path), "sha256": digest(path), "size": path.stat().st_size}


def save(path, data):
    with path.open("x", encoding="utf-8") as stream:
        json.dump(data, stream, indent=2, ensure_ascii=True)
        stream.write("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--audit", required=True, type=Path)
    parser.add_argument("--previous", required=True, type=Path)
    parser.add_argument("--native", required=True, type=Path)
    args = parser.parse_args()
    project = args.project.resolve()
    audit, previous, native = (p.resolve() for p in (args.audit, args.previous, args.native))
    ledger = Path(__file__).resolve().parent
    assert ledger == project / "local/sync-implementation-20261009-084000"
    output = ledger / ("audit-integration-v22-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    output.mkdir()
    report = {"status": "RUNNING", "command": [sys.executable, *sys.argv],
              "checks": [], "identities": [], "itemsClosed": 0, "nativeExecuted": False,
              "scope": "Current audit identity and repeatability, source/API candidate binding and audit delta only."}

    def check(name, value):
        report["checks"].append({"name": name, "passed": bool(value)})
        if not value:
            raise AssertionError(name)

    try:
        for root in (audit, previous):
            index = load(root / "index.json")
            report["identities"].append(identity(root / "index.json"))
            for record in index["artifacts"]:
                path = Path(record["path"])
                check("published artifact " + str(path), digest(path) == record["sha256"].upper())

        validation = load(audit / "audit-validation.json")
        check("audit PASS with every check", validation["status"] == "PASS"
              and all(validation["checks"].values()))
        check("all nine stages repeated", len(validation["repeatability"]) == 9
              and all(all(v.values()) for v in validation["repeatability"].values()))
        repeated = load(audit / "final-repeatability.json")
        check("ten final outputs repeat", repeated["status"] == "PASS"
              and len(repeated["comparison"]) == 10 and all(repeated["comparison"].values()))
        check("artifact repeatability", load(audit / "artifact-repeatability.json")["status"] == "PASS")
        old = load(previous / "audit-validation.json")
        report["counts"] = {"previous": old["counts"], "current": validation["counts"]}

        source_rows = [r for r in load(audit / "inputs.json")["files"]
                       if r["role"] == "current_product_source"]
        source_hashes = {str(Path(r["path"]).resolve()): r["sha256"].upper() for r in source_rows}
        compiled = load(native / "sources.json")
        compile_hashes = {str(Path(r["source"]).resolve()): r["sha256"].upper() for r in compiled}
        current = {str(p.resolve()): digest(p) for p in (project / "src").glob("*.cs")}
        check("complete current/audited/API source sets identical", current == source_hashes == compile_hashes)
        for row in compiled:
            check("API source snapshot " + row["source"], digest(Path(row["snapshot"])) == row["sha256"].upper())
        report["sourceCount"] = len(current)
        report["identities"].extend(identity(native / name) for name in ("result.json", "sources.json", "references.json"))
        report["apiResult"] = load(native / "result.json")
        # The API runner owns compile/IL verdicts; retain all raw fields, not a hand-written PASS.
        check("API runner passed", report["apiResult"]["passed"] is True)
        check("API raw exits", all(report["apiResult"][key] == 0
                                  for key in ("compileExit", "ilCompileExit", "ilExit")))
        check("API source drift absent", not report["apiResult"]["sourceDriftDuringRun"])
        product = native / "EtgMultiplayerMod.FloorReadiness.dll"
        check("API product artifact matches", digest(product) == report["apiResult"]["productSha256"].upper())
        report["identities"].append(identity(product))
        for log, field in (("real-api-compile.log", "compileOutput"), ("il-test.log", "ilOutput")):
            check("API raw log " + log, (native / log).read_text(encoding="utf-8-sig").splitlines()
                  == report["apiResult"][field])
        for record in report["apiResult"]["protection"]:
            check("API protected input " + record["path"],
                  digest(Path(record["path"])) == record["before"] == record["after"])

        before_findings = {r["id"]: r for r in rows(previous / "findings.jsonl")}
        after_findings = {r["id"]: r for r in rows(audit / "findings.jsonl")}
        report["findings"] = [{"id": key,
            "previous": before_findings.get(key, {}).get("seedStatus"),
            "current": after_findings.get(key, {}).get("seedStatus"),
            "verificationLevel": after_findings.get(key, {}).get("verificationLevel")}
            for key in sorted(before_findings.keys() | after_findings.keys())]
        check("floor shared gate classified", after_findings["F24-floor-client-readiness"]["seedStatus"]
              == "shared_client_readiness_gate_only")
        check("all finding verdicts remain source-only",
              all(r["verificationLevel"] == "source_evidence" for r in after_findings.values()))
        report["protection"] = validation["protection"]

        before_artifacts = {r["path"]: r["sha256"] for r in rows(previous / "artifact-inventory.jsonl")}
        after_artifacts = {r["path"]: r["sha256"] for r in rows(audit / "artifact-inventory.jsonl")}
        changes = Counter()
        removed_groups = Counter()
        with (output / "raw-artifact-delta.jsonl").open("x", encoding="utf-8") as stream:
            for path in sorted(before_artifacts.keys() | after_artifacts.keys()):
                before, after = before_artifacts.get(path), after_artifacts.get(path)
                kind = "unchanged" if before == after else "added" if before is None else "removed" if after is None else "changed"
                changes[kind] += 1
                if kind == "unchanged":
                    continue
                if kind == "removed":
                    location = Path(path)
                    if location.is_relative_to(project / "build"):
                        relative = location.relative_to(project / "build")
                        group = "build/" + str(Path(*relative.parts[:2]))
                    elif location.is_relative_to(project):
                        group = "project/" + str(location.relative_to(project).parts[0])
                    else:
                        group = "outside-project"
                    removed_groups[group] += 1
                current_hash = digest(Path(path)) if kind == "removed" and Path(path).is_file() else None
                stream.write(json.dumps({"path": path, "before": before, "after": after, "kind": kind,
                    "currentHashForUnlisted": current_hash}) + "\n")
        report["rawArtifactDelta"] = {"counts": changes, "removedGroups": removed_groups,
            "evidence": identity(output / "raw-artifact-delta.jsonl"),
            "meaning": "Historical evidence inventory changes, not new cleanup authorization or product coverage."}
        report["status"] = "PASS"
    except Exception as error:
        report["status"] = "FAIL"
        report["error"] = repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        save(output / "result.json", report)
        print(json.dumps({"status": report["status"], "output": str(output)}), flush=True)


if __name__ == "__main__":
    main()
