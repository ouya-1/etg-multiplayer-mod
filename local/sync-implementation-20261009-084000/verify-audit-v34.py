"""Bind namespace rollover regressions, wire extraction and API sources to v34."""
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

CHANGED = {"EtgMultiplayerCurrency.cs", "EtgMultiplayerIncome.cs", "EtgMultiplayerMod.cs",
           "EtgMultiplayerProtocol.cs", "EtgMultiplayerCoinBaselineTransfer.cs",
           "EtgMultiplayerCoinBaselineWire.cs"}
ADDED = "EtgMultiplayerCoinNamespace.cs"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-053101-722"
    out = LEDGER / ("audit-integration-v34-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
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
        matrix = LEDGER / "matrix-v33.json"
        check("prior matrix identity", digest(matrix) ==
              "114AF098E6AD8DC6E1B500A1469953A9D51D1C6AA83A54C5843D72BF8310B45D")
        drift, count = [], 0
        old_matrix = load(matrix)
        for record in descriptors(old_matrix):
            count += 1
            path = Path(record["path"])
            if not path.is_file() or digest(path) != record["sha256"].upper():
                drift.append({"before": record, "after": identity(path) if path.is_file() else None})
        check("only intended product drift since v33", {r["before"]["path"] for r in drift} ==
              {str(PROJECT / "src" / name) for name in CHANGED})
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": count, "drift": drift}
        protection_path = LEDGER / "protection-namespace-v34-final.json"
        prior_path = LEDGER / "protection-checkpoint-v33-final.json"
        protection, prior = load(protection_path), load(prior_path)
        check("protection baseline count", protection["checked"] == prior["checked"] == 27275)
        check("exact historical deletion set only", len(protection["violations"]) == 92
              and sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior["violations"], key=lambda row: row["path"])
              and all(row["after"] is None for row in protection["violations"]))
        report["protectionComparison"] = {"current": identity(protection_path), "previous": identity(prior_path),
            "rawExit": 1, "historicalDeletedPaths": 92, "newDifferences": 0,
            "scope": "Exact historical deletions only; not a directory-wide exception."}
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
        old_sources = {row["path"]: row["sha256"].upper() for row in old_matrix["checkpoint"]["currentSources"]}
        check("one namespace module added and no source removed",
              current.keys() - old_sources.keys() == {str(PROJECT / "src" / ADDED)}
              and not old_sources.keys() - current.keys())
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        build_path = LEDGER / "build-namespace-v34-entry-final-20261010-0712/result.json"
        build = load(build_path)
        check("genuine API compile", build["compileExit"] == 0 and not build["nativeRuntime"])
        for record in descriptors(build):
            verify(record)
        check("276 current audited and compiled sources match", len(current) == 276 and current == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]})
        report["sourceCount"] = len(current)
        report["identities"].append(identity(build_path))
        proof_path = LEDGER / "coin-namespace-review-v34-ledger-final-20261010-0744/result.json"
        proof = load(proof_path)
        check("matched namespace execution and mutants", proof["passed"] and proof["checks"] == 59
              and proof["beforeFailures"] == 37 and proof["afterFailures"] == 0
              and len(proof["productMutations"]) == 22 and proof["protocolBefore"] == 124
              and proof["protocol"] == 125 and not proof["nativeUnityExecution"])
        for record in descriptors(proof):
            verify(record)
        report["identities"].append(identity(proof_path))
        report["wire"] = []
        for label, namespace in (("previous", False), ("current", True)):
            directory = LEDGER / ("coin-grant-wire-namespace-" + label + "-v34-20261010-0629")
            wire_path = directory / "result.json"
            wire = load(wire_path)
            check(label + " wire executed", wire["passed"] and wire["compileExit"] == wire["testExit"] == 0
                  and wire["allCoinPackets"] and wire["namespaceSupported"] == namespace
                  and not wire["nativeUnityExecution"])
            for record in descriptors(wire):
                verify(record)
            generated = Path(wire["generated"]["path"]).read_bytes().decode("utf-8-sig")
            check(label + " exact wire span count", len(wire["spans"]) == (30 if namespace else 29))
            originals = {Path(row["path"]).name: row for row in wire["sources"]}
            for span in wire["spans"]:
                path = Path(span["source"]["path"])
                raw = path.read_bytes().decode("utf-8-sig")
                encoded = raw.encode("utf-16-le")
                recovered = encoded[span["start"] * 2:(span["start"] + span["length"]) * 2].decode("utf-16-le")
                check(label + " Roslyn span " + str(span["start"]),
                      recovered.strip() == span["text"].strip() and span["text"] in generated
                      and span["source"]["sha256"] == originals[path.name]["sha256"])
            text = Path(wire["testLog"]["path"]).read_text(encoding="utf-8-sig")
            cases = re.findall(r"^PASS (\S+)$", text, re.MULTILINE)
            expected_cases = {str(opcode) + "-" + case for opcode in (*range(64, 72), 74)
                              for case in ("current", "older-version", "newer-version", "short", "long",
                                           "other-format", "other-peer", "zero-namespace")}
            check(label + " all 72 wire cases", len(cases) == 72 and set(cases) == expected_cases
                  and "SUMMARY checks=72 failures=0" in text and "FAIL " not in text)
            check(label + " explicit wire version",
                  "public const byte Revision = " + ("125;" if namespace else "124;") in generated)
            report["wire"].append({"identity": identity(wire_path), "checks": 72,
                                   "protocol": 125 if namespace else 124, "roslynSpans": len(wire["spans"])})
            report["identities"].append(identity(wire_path))
        tool_path = LEDGER / "audit-tests-namespace-v34-rule-final-20261010-0725/result.json"
        tool = load(tool_path)
        check("audit tool exit", tool["exit"] == 0 and not tool["nativeRuntime"])
        for record in descriptors(tool):
            verify(record)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("205 raw audit tool tests", len(names) == 205 and "Ran 205 tests" in text
              and text.rstrip().endswith("OK"))
        report["identities"].append(identity(tool_path))
        controls = {"recovery-coin-snapshot": 80, "recovery-coin-adopt": 55,
                    "recovery-coin-grant": 51, "recovery-coin-order": 51,
                    "recovery-coin-terminal": 52, "recovery-coin-admission": 55,
                    "recovery-coin-identity": 68, "recovery-plugin": 114,
                    "recovery-income": 38, "recovery-coins": 38, "recovery": 30}
        for action, expected in controls.items():
            directory = LEDGER / (action + "-namespace-v34-final-controls")
            _, cases = read_run(directory, expected, 0)
            check("control " + action, len(cases) == expected)
            report["identities"].append(identity(directory / "result.json"))
        extras = {"CoinCapacity": 34, "CoinHostCut": 35, "CoinPickup": 37, "CoinExpiry": 36, "CoinCausality": 60}
        for label, expected in extras.items():
            directory = LEDGER / ("recovery-coin-snapshot-namespace-" + label + "-v34-final-controls")
            read_run(directory, expected, 0)
            report["identities"].append(identity(directory / "result.json"))
        report["controls"] = {**controls, **extras}
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings preserved", old.keys() <= new.keys()
              and all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        check("namespace new scoped finding", new["F36-recovery-coin-namespace"]["seedStatus"] ==
              "versioned_coin_namespace_replacement_only")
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
