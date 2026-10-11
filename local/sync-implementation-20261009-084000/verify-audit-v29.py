"""Bind the current audit, capacity repair and controls to one product freeze."""
import argparse
from datetime import datetime
import hashlib
import json
from pathlib import Path
import re
import sys


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def identity(path):
    return {"path": str(path.resolve()), "sha256": digest(path), "size": path.stat().st_size}


def descriptors(value):
    if isinstance(value, dict):
        if "path" in value and "sha256" in value:
            yield value
        for child in value.values():
            yield from descriptors(child)
    elif isinstance(value, list):
        for child in value:
            yield from descriptors(child)


def findings(path):
    with path.open(encoding="utf-8-sig") as stream:
        return {row["id"]: row for line in stream if line.strip() for row in [json.loads(line)]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("project", "audit", "previous", "build"):
        parser.add_argument("--" + name, required=True, type=Path)
    args = parser.parse_args()
    project, audit, previous, build = (p.resolve() for p in (
        args.project, args.audit, args.previous, args.build))
    ledger = Path(__file__).resolve().parent
    assert ledger == project / "local/sync-implementation-20261009-084000"
    out = ledger / ("audit-integration-v29-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "command": [sys.executable, *sys.argv], "checks": [],
              "itemsClosed": 0, "nativeExecuted": False, "identities": [],
              "scope": "Audited/tested/API source identity, raw results, repeatability and source-only audit delta."}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        if not condition:
            raise AssertionError(name)

    def verify(record):
        path = Path(record["path"])
        check("identity " + str(path), path.is_file() and digest(path) == record["sha256"].upper()
              and ("size" not in record or path.stat().st_size == record["size"]))

    try:
        prior_matrix = load(ledger / "matrix-v28.json")
        check("prior matrix identity", digest(ledger / "matrix-v28.json")
              == "E0643676FF7354DFBBF0978614DDDB98C38CE694BEA25B1A1511076BEB0877D1")
        drift, checked = [], 0
        for record in descriptors(prior_matrix):
            checked += 1
            path = Path(record["path"])
            if not path.is_file() or digest(path) != record["sha256"].upper():
                drift.append({"before": record, "after": identity(path) if path.is_file() else None})
        check("prior matrix only two intended product changes",
              {r["before"]["path"] for r in drift} == {
                  str(project / "src/EtgMultiplayerCurrency.cs"), str(project / "src/EtgMultiplayerIncome.cs")})
        report["priorMatrix"] = {"identity": identity(ledger / "matrix-v28.json"),
                                 "descriptorsChecked": checked, "drift": drift}
        protection_path = ledger / "protection-capacity-v29-final.json"
        protection = load(protection_path)
        previous_protection = load(ledger / "protection-coin-grant-v28.json")
        check("protection enumerated baseline", protection["checked"] == previous_protection["checked"] == 27275)
        check("protection exact historical deleted paths only",
              len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda r: r["path"]) ==
              sorted(previous_protection["violations"], key=lambda r: r["path"]) and
              all(r["after"] is None for r in protection["violations"]))
        report["protectionComparison"] = {
            "current": identity(protection_path),
            "previous": identity(ledger / "protection-coin-grant-v28.json"),
            "rawExit": 1, "historicalDeletedPaths": 92, "newDifferences": 0,
            "scope": "Exact previously user-confirmed deletions only; no general exception."}
        for root in (audit, previous):
            index = load(root / "index.json")
            report["identities"].append(identity(root / "index.json"))
            for record in index["artifacts"]:
                verify(record)
        validation = load(audit / "audit-validation.json")
        check("audit all checks pass", validation["status"] == "PASS" and all(validation["checks"].values()))
        check("nine stages repeat", len(validation["repeatability"]) == 9
              and all(v and all(v.values()) for v in validation["repeatability"].values()))
        repeat = load(audit / "final-repeatability.json")
        check("ten final outputs repeat", repeat["status"] == "PASS" and len(repeat["comparison"]) == 10
              and all(repeat["comparison"].values()))
        check("artifact repeat", load(audit / "artifact-repeatability.json")["status"] == "PASS")
        current = {str(p.resolve()): digest(p) for p in (project / "src").glob("*.cs")}
        audited = {r["path"]: r["sha256"].upper() for r in load(audit / "inputs.json")["files"]
                   if r["role"] == "current_product_source"}
        compiled = load(build)
        check("real API compile", compiled["compileExit"] == 0 and not compiled["nativeRuntime"])
        for record in descriptors(compiled):
            verify(record)
        check("all current audited and API sources match", len(current) == 275 and current == audited == {
            r["path"]: r["sha256"].upper() for r in compiled["sources"]})
        report["sourceCount"] = len(current)
        report["identities"].append(identity(build))
        capacity = ledger / "coin-capacity-review-v29-anchor-final/result.json"
        proof = load(capacity)
        check("capacity matched before after and mutants", proof["passed"] and proof["checks"] == 34
              and proof["beforeFailures"] == 24 and proof["afterFailures"] == 0
              and len(proof["productMutations"]) == 12)
        for record in descriptors(proof):
            verify(record)
        report["identities"].append(identity(capacity))
        tool_cases = []
        for label, expected_exit in (("before", 1), ("after", 0)):
            result_path = ledger / ("audit-tests-anchor-" + label + "-v29/result.json")
            result = load(result_path)
            check("anchor " + label + " exit", result["exit"] == expected_exit and not result["nativeRuntime"])
            for record in descriptors(result):
                if label == "before" and record["path"] == str(project / "tools/sync_audit/review.py"):
                    frozen = ledger / "audit-anchor-before-v29.py"
                    check("frozen original anchor rule", digest(frozen) == record["sha256"].upper())
                    continue
                verify(record)
            text = Path(result["log"]["path"]).read_text(encoding="utf-8-sig")
            names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
            tool_cases.append(names)
            check("anchor " + label + " raw count", len(names) == 183 and "Ran 183 tests" in text
                  and ("FAILED (errors=4)" in text if expected_exit else text.rstrip().endswith("OK")))
            report["identities"].append(identity(result_path))
        check("anchor matched cases", tool_cases[0] == tool_cases[1])
        report["anchorRegression"] = {"tests": 183, "beforeErrors": 4, "afterErrors": 0,
                                     "originalRule": identity(ledger / "audit-anchor-before-v29.py")}
        sys.path.insert(0, str(project / "tests"))
        from test_recovery_durability_review import read_run
        controls = {"recovery-coin-snapshot": 80, "recovery-coin-terminal": 52,
                    "recovery-coin-admission": 55, "recovery-coin-grant": 51, "recovery-coin-adopt": 55,
                    "recovery-coin-order": 51, "recovery-plugin": 114, "recovery-income": 38,
                    "recovery-coins": 38, "recovery-coin-identity": 68, "recovery": 30}
        for action, count in controls.items():
            directory = ledger / (action + "-capacity-v29-final")
            result, cases = read_run(directory, count, 0)
            check("control " + action, len(cases) == count)
            report["identities"].append(identity(directory / "result.json"))
        report["controls"] = controls
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        expected = {
            "F24-floor-client-readiness": "shared_client_readiness_gate_only",
            "F25-recovery-coin-terminal": "authoritative_terminal_import_only",
            "F26-recovery-coin-admission": "live_ledger_admission_gate_only",
            "F27-recovery-coin-order": "incremental_spawn_remove_order_gate_only",
            "F28-recovery-coin-snapshot": "bounded_complete_coin_snapshot_path_only",
            "F29-recovery-coin-adopt": "immutable_floor_receipt_and_confirmed_handoff_only",
            "F30-recovery-coin-grant": "authoritative_grant_revision_admission_only",
            "F31-recovery-coin-capacity": "validated_coin_baseline_reclamation_only"}
        for key, state in expected.items():
            check("current rule " + key, new[key]["seedStatus"] == state)
        check("every finding remains source evidence", all(r["verificationLevel"] == "source_evidence"
                                                         for r in new.values()))
        report["findings"] = [{"id": key, "before": old.get(key, {}).get("seedStatus"),
                               "after": new.get(key, {}).get("seedStatus")}
                              for key in sorted(old.keys() | new.keys())]
        report["counts"] = {"previous": load(previous / "audit-validation.json")["counts"],
                            "current": validation["counts"]}
        report["protection"] = validation["protection"]
        report["status"] = "PASS"
    except Exception as error:
        report["status"] = "FAIL"
        report["error"] = repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "output": str(out)}), flush=True)


if __name__ == "__main__":
    main()
