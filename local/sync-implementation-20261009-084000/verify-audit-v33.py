"""Bind terminal-causality product proof and real API sources to the v33 audit."""
import argparse
from datetime import datetime
import importlib.util
import json
from pathlib import Path
import re
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]
spec = importlib.util.spec_from_file_location("audit_helpers", LEDGER / "verify-audit-v29.py")
helpers = importlib.util.module_from_spec(spec)
spec.loader.exec_module(helpers)
load, digest, identity = helpers.load, helpers.digest, helpers.identity
descriptors, findings = helpers.descriptors, helpers.findings
sys.path.insert(0, str(PROJECT / "tests"))
from test_recovery_durability_review import read_run


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-045500-032"
    out = LEDGER / ("audit-integration-v33-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "command": [sys.executable, *sys.argv],
              "checks": [], "identities": [], "itemsClosed": 0, "nativeExecuted": False}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        assert condition, name

    def verify(record):
        path = Path(record["path"])
        check("identity " + str(path), path.is_file() and digest(path) == record["sha256"].upper()
              and ("size" not in record or path.stat().st_size == record["size"]))

    try:
        matrix = LEDGER / "matrix-v32.json"
        check("prior matrix identity", digest(matrix) ==
              "6600486BF26C6DE52D3AFA64E90D711B69FDDB6728665E9B31F836662D3EEFD2")
        drift, count = [], 0
        for record in descriptors(load(matrix)):
            count += 1
            path = Path(record["path"])
            if not path.is_file() or digest(path) != record["sha256"].upper():
                drift.append({"before": record, "after": identity(path) if path.is_file() else None})
        check("only intended product drift since v32", {r["before"]["path"] for r in drift} ==
              {str(PROJECT / "src/EtgMultiplayerIncome.cs")})
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": count, "drift": drift}
        protection_path = LEDGER / "protection-causality-v33-final.json"
        prior_path = LEDGER / "protection-checkpoint-v32-final.json"
        protection, prior = load(protection_path), load(prior_path)
        check("protection baseline count", protection["checked"] == prior["checked"] == 27275)
        check("exact historical deletion set only", len(protection["violations"]) == 92
              and sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior["violations"], key=lambda row: row["path"])
              and all(row["after"] is None for row in protection["violations"]))
        report["protectionComparison"] = {"current": identity(protection_path), "previous": identity(prior_path),
            "rawExit": 1, "historicalDeletedPaths": 92, "newDifferences": 0,
            "scope": "Exact user-confirmed historical deletions, not a directory-wide exception."}
        for root in (audit, previous):
            index = load(root / "index.json")
            report["identities"].append(identity(root / "index.json"))
            for record in index["artifacts"]:
                verify(record)
        validation = load(audit / "audit-validation.json")
        check("audit validation", validation["status"] == "PASS" and all(validation["checks"].values()))
        check("nine repeatable stages", len(validation["repeatability"]) == 9
              and all(value and all(value.values()) for value in validation["repeatability"].values()))
        for filename, expected in (("final-repeatability.json", 10), ("artifact-repeatability.json", 3)):
            repeat = load(audit / filename)
            check(filename, repeat["status"] == "PASS" and len(repeat["comparison"]) == expected
                  and all(repeat["comparison"].values()))
        current = {str(path.resolve()): digest(path) for path in (PROJECT / "src").glob("*.cs")}
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        build_path = LEDGER / "build-causality-v33-controls-20261010-0532/result.json"
        build = load(build_path)
        check("genuine API compile", build["compileExit"] == 0 and not build["nativeRuntime"])
        for record in descriptors(build):
            verify(record)
        check("275 current audited and compiled sources match", len(current) == 275 and current == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]})
        report["sourceCount"] = len(current)
        report["identities"].append(identity(build_path))
        proof_path = LEDGER / "coin-causality-review-v33-20261010-0536/result.json"
        proof = load(proof_path)
        check("matched causality execution and mutants", proof["passed"] and proof["checks"] == 60
              and proof["beforeFailures"] == 41 and proof["afterFailures"] == 0
              and len(proof["productMutations"]) == 12 and proof["protocol"] == 124
              and proof["protocolUnchanged"])
        for record in descriptors(proof):
            verify(record)
        report["identities"].append(identity(proof_path))
        tool_path = LEDGER / "audit-tests-causality-v33-20261010-0536/result.json"
        tool = load(tool_path)
        check("audit tool exit", tool["exit"] == 0 and not tool["nativeRuntime"])
        for record in descriptors(tool):
            verify(record)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("201 raw audit tool tests", len(names) == 201 and "Ran 201 tests" in text
              and text.rstrip().endswith("OK"))
        report["identities"].append(identity(tool_path))
        controls = {"recovery-coin-snapshot": 80, "recovery-coin-adopt": 55,
                    "recovery-coin-grant": 51, "recovery-coin-order": 51,
                    "recovery-coin-terminal": 52, "recovery-coin-admission": 55,
                    "recovery-coin-identity": 68, "recovery-plugin": 114,
                    "recovery-income": 38, "recovery-coins": 38, "recovery": 30}
        for action, expected in controls.items():
            directory = LEDGER / (action + "-causality-v33-controls-20261010-0532")
            _, cases = read_run(directory, expected, 0)
            check("control " + action, len(cases) == expected)
            report["identities"].append(identity(directory / "result.json"))
        extras = {"CoinCapacity": 34, "CoinHostCut": 35, "CoinPickup": 37, "CoinExpiry": 36}
        for label, expected in extras.items():
            directory = LEDGER / ("recovery-coin-snapshot-causality-" + label + "-v33-controls-20261010-0532")
            read_run(directory, expected, 0)
            report["identities"].append(identity(directory / "result.json"))
        report["controls"] = {**controls, **extras}
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings preserved", old.keys() <= new.keys()
              and all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        check("causality new scoped finding", new["F35-recovery-coin-causality"]["seedStatus"] ==
              "grounded_to_terminal_causality_only")
        check("source-only ceiling", all(row["verificationLevel"] == "source_evidence" for row in new.values()))
        report["findings"] = [{"id": key, "before": old.get(key, {}).get("seedStatus"),
                               "after": new[key]["seedStatus"]} for key in sorted(new)]
        report["counts"] = {"previous": load(previous / "audit-validation.json")["counts"],
                            "current": validation["counts"]}
        report["status"] = "PASS"
    except Exception as error:
        report["status"] = "FAIL"
        report["error"] = repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        report["helpers"] = [identity(LEDGER / "verify-audit-v29.py"),
            identity(PROJECT / "tests/test_recovery_durability_review.py"),
            identity(PROJECT / "tests/test_authored_audio_review.py")]
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
