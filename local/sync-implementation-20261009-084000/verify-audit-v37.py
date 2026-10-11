"""Bind the fourth authored audio boundary to the frozen v37 audit."""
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
from test_authored_audio_listener_review import read_run


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-073024-414"
    out = LEDGER / ("audit-integration-v37-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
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
        matrix = LEDGER / "matrix-v36.json"
        check("prior matrix identity", digest(matrix) ==
              "C9238BE339E4881FE51AB40AC59D2BC38F683A96CB71B210787AF1521966FCBE")
        old_matrix = load(matrix)
        drift, count = [], 0
        for record in descriptors(old_matrix):
            count += 1
            path = Path(record["path"])
            if not path.is_file() or digest(path) != record["sha256"].upper():
                drift.append({"before": record, "after": identity(path) if path.is_file() else None})
        check("only intended capture drift since v36", {r["before"]["path"] for r in drift} ==
              {str(PROJECT / "src/EtgMultiplayerAuthoredAudioCapture.cs")})
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": count, "drift": drift}
        protection_path = LEDGER / "protection-audio-listener-v37-final.json"
        prior_path = LEDGER / "protection-checkpoint-v36-final.json"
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
        check("same source set and one product change", current.keys() == old_sources.keys()
              and {path for path in current if current[path] != old_sources[path]} ==
              {str(PROJECT / "src/EtgMultiplayerAuthoredAudioCapture.cs")})
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        build_path = LEDGER / "build-audio-listener-v37/result.json"
        build = load(build_path)
        check("genuine API compile", build["compileExit"] == 0 and not build["nativeRuntime"])
        for record in descriptors(build):
            verify(record)
        check("277 current audited and compiled sources match", len(current) == 277 and current == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]})
        report["sourceCount"] = len(current)
        report["identities"].append(identity(build_path))
        proof_path = LEDGER / "audio-listener-review-v37-final/result.json"
        proof = load(proof_path)
        check("matched listener execution and mutants", proof["passed"] and proof["checks"] == 163
              and proof["beforeFailures"] == 28 and proof["afterFailures"] == 0
              and len(proof["compiledMutations"]) == 12 and proof["protocol"] == 125
              and proof["protocolUnchanged"] and proof["productSourceCount"] == 277
              and proof["nativeIlSites"] == 4 and proof["nativeControls"] == 5
              and proof["nativeListenerStartBinding"] and not proof["nativeUnityExecution"]
              and not proof["deployed"] and proof["audioItemsClosed"] == 0)
        for record in descriptors(proof):
            verify(record)
        before = LEDGER / "audio-listener-before-src-20261010-075052-482"
        runs = []
        for row, source, failures in zip(proof["runs"], (before, PROJECT / "src"), (28, 0)):
            current_run = read_run(Path(row["manifest"]["path"]).parent, source, failures)
            check("raw run matches verified proof " + str(source),
                  current_run["raw"] == row["raw"] and
                  [list(case) for case in current_run["cases"]] == row["cases"])
            runs.append(current_run)
        check("same 163 cases before and after", len(runs) == len(proof["runs"]) == 2 and
              [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]])
        check("unchanged protocol bytes", (before / "EtgMultiplayerProtocol.cs").read_bytes() ==
              (PROJECT / "src/EtgMultiplayerProtocol.cs").read_bytes())
        for row in proof["compiledMutations"]:
            text = Path(row["testLog"]["path"]).read_text(encoding="utf-8-sig")
            cases = re.findall(r"^(PASS|FAIL) (\S+)", text, re.MULTILINE)
            check("actual compiled mutant " + row["label"],
                  row["compileExit"] == 0 and row["testExit"] == 1 and
                  len(cases) == len({name for _, name in cases}) == 163 and
                  ("FAIL", row["expectedFailure"]) in cases and
                  sum(state == "FAIL" for state, _ in cases) == row["failures"] and
                  f"SUMMARY checks=163 failures={row['failures']} nativeUnityExecution=false" in text)
        report["identities"].append(identity(proof_path))
        tool_path = LEDGER / "audit-tests-audio-listener-v37/result.json"
        tool = load(tool_path)
        check("audit tool exit", tool["exit"] == 0 and not tool["nativeRuntime"])
        for record in descriptors(tool):
            verify(record)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("217 raw audit tool tests", len(names) == 217 and "Ran 217 tests" in text
              and text.rstrip().endswith("OK"))
        report["identities"].append(identity(tool_path))
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings preserved", old.keys() <= new.keys()
              and all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        check("listener new scoped finding", new["F39-authored-audio-listener"]["seedStatus"] ==
              "listener_callback_audio_boundary_only_transport_open")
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
            identity(PROJECT / "tests/test_authored_audio_listener_review.py"),
            identity(PROJECT / "tests/test_authored_audio_review.py")]
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
