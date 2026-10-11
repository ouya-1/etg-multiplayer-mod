"""Validate the offline goop step candidate without accepting formal runtime drift."""
import datetime
import json
from pathlib import Path
import re
import shutil
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parent.parent
sys.path.insert(0, str(PROJECT / "tests"))
from test_goop_step_review import identity, verify, load, read_run, cases


def descriptors(value):
    if isinstance(value, dict):
        if isinstance(value.get("path"), str) and isinstance(value.get("sha256"), str):
            yield value
        for child in value.values():
            yield from descriptors(child)
    elif isinstance(value, list):
        for child in value:
            yield from descriptors(child)


def main():
    out = LEDGER / ("goop-step-validation-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    shutil.copy2(__file__, out / Path(__file__).name)
    result = {"status": "FAIL", "checkpointAccepted": False, "publishedVersion": 45,
              "nativeUnityExecution": False, "newProtectionExceptions": False,
              "semanticDenominator": None, "terminalItems": 0, "identities": [], "checks": []}

    def check(condition, label):
        if not condition:
            raise AssertionError(label)
        result["checks"].append(label)

    def record(path):
        result["identities"].append(identity(path))
        return load(path)

    try:
        proof = record(LEDGER / "goop-step-review-final-20261010-2225/result.json")
        check(proof["passed"] and len(proof["mutations"]) == 12, "matched proof and twelve compiled mutants")
        for row in descriptors(proof):
            verify(row)
        before, _ = read_run(LEDGER / "goop-step-final-before-20261010-221619-195",
                             LEDGER / "goop-step-before-src-20261010-220941-413", 17)
        after, _ = read_run(LEDGER / "goop-step-final-after-20261010-221619-299", PROJECT / "src", 0)
        check(before["cases"] == [tuple(row) for row in proof["before"]["cases"]]
              and after["cases"] == [tuple(row) for row in proof["after"]["cases"]],
              "33 exact matched checks, 17 before failures and zero after")
        for row in proof["mutations"]:
            check(row["compileExit"] == 0 and row["testExit"] == 1
                  and ("FAIL", row["expectedFailure"]) in cases(Path(row["testLog"]["path"]), 33, row["failures"]),
                  "compiled mutant " + row["label"])
        build = record(LEDGER / "build-goop-step-20261010-2215/result.json")
        check(build["compileExit"] == 0 and len(build["sources"]) == 281, "281-source real API compile")
        for row in descriptors(build):
            verify(row)
        native_root = LEDGER / "goop-step-native-il-20261010-221901-950"
        native = record(native_root / "result.json")
        for row in descriptors(native):
            verify(row)
        check(native["status"] == "PASS" and len(cases(native_root / "run.log", 12, 0)) == 12,
              "twelve full-product native IL transformation checks, no Unity execution")
        control = record(LEDGER / "goop-effects-goop-step-controls/result.json")
        for row in descriptors(control):
            verify(row)
        raw = Path(control["testLog"]["path"]).read_text(encoding="utf-8-sig")
        check(control["compileExit"] == control["testExit"] == 0
              and "SUMMARY checks=39 failures=0" in raw and len(re.findall(r"^PASS ", raw, re.M)) == 39,
              "39 existing victim-effect authority controls with explicit Harmony stand-in")
        tests = record(LEDGER / "audit-tests-goop-step-final/result.json")
        for row in descriptors(tests):
            verify(row)
        raw = Path(tests["log"]["path"]).read_text(encoding="utf-8-sig")
        check(tests["exit"] == 0 and re.search(r"Ran 297 tests in .*?\n\nOK", raw),
              "297 audit-tool regressions; not a completed incremental audit")
        matrix = record(LEDGER / "matrix-v45.json")
        check(identity(LEDGER / "matrix-v45.json")["sha256"] ==
              "0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6", "published V45 identity")
        verify(matrix["checkpoint"]["progress"])
        drift = {Path(row["path"]).name for row in matrix["checkpoint"]["currentSources"]
                 if identity(row["path"])["sha256"] != row["sha256"]}
        check(drift == {"EtgMultiplayerGoop.cs", "EtgMultiplayerRecoveryJournal.cs",
                        "EtgMultiplayerRecoveryState.cs", "EtgMultiplayerReconnect.cs", "EtgMultiplayerRestart.cs"},
              "exact five-source candidate change set relative to V45")
        previous = record(LEDGER / "protection-recovery-journal-v46-runtime-drift.json")
        current = record(LEDGER / "protection-goop-step-final.json")
        key = lambda row: (row["path"], row["before"], row["after"])
        check(len(current["violations"]) == 104 and sorted(map(key, current["violations"])) ==
              sorted(map(key, previous["violations"])), "exact unchanged 104 protection violations; not accepted")
        failure = record(LEDGER / "v46-protection-drift-20261010-210442-460/result.json")
        check(failure["status"] == "EVIDENCE_CAPTURED_NOT_ACCEPTED", "prior protection failure retained")
        for row in failure["snapshots"]:
            check(identity(row["frozen"])["sha256"] == row["sha256"]
                  and identity(row["path"])["sha256"] == row["sha256"], "formal drift unchanged " + row["path"])
        for row in failure["evidence"]:
            check(identity(row["frozen"])["sha256"] == row["sha256"]
                  and identity(row["path"])["sha256"] == row["sha256"], "failed audit frozen " + row["path"])
        check(not (LEDGER / "matrix-v46.json").exists(), "no unaccepted V46 matrix published")
        result["status"] = "PASS_OFFLINE_CANDIDATE_NOT_ACCEPTED"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        print(json.dumps({"status": result["status"], "checks": len(result["checks"]), "out": str(out)}))


if __name__ == "__main__":
    main()
