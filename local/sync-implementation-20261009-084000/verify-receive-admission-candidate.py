"""Validate receive admission evidence without accepting formal-directory drift."""
import datetime
import json
from pathlib import Path
import re
import shutil
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parent.parent
sys.path.insert(0, str(PROJECT / "tests"))
from test_receive_admission_review import read_adapter
from test_receive_fairness_review import cases, identity, load, read_run, verify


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
    out = LEDGER / ("receive-admission-validation-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    shutil.copy2(__file__, out / Path(__file__).name)
    result = {"status": "FAIL", "checkpointAccepted": False, "publishedVersion": 45,
              "nativeUnityExecution": False, "nativeTransport": False, "newProtectionExceptions": False,
              "semanticDenominator": None, "terminalItems": 0, "identities": [], "checks": []}

    def check(condition, label):
        if not condition:
            raise AssertionError(label)
        result["checks"].append(label)

    def record(path):
        result["identities"].append(identity(path))
        return load(path)

    try:
        proof = record(LEDGER / "receive-admission-review-final-20261010-2331/result.json")
        check(proof["passed"] is True and len(proof["mutations"]) == 7
              and proof["nativeUnityExecution"] is False and proof["nativeTransport"] is False
              and proof["deployed"] is False, "offline proof with seven pump mutants")
        for row in descriptors(proof):
            verify(row)
        baseline = LEDGER / "receive-admission-before-src-20261010-231207-450"
        before, _ = read_run(LEDGER / "receive-fairness-admission-proof-before-20261010-232956-571",
                             baseline, 11, 51)
        after, _ = read_run(LEDGER / "receive-fairness-admission-proof-after-20261010-232956-603",
                            PROJECT / "src", 0, 51)
        adapter_before = read_adapter(LEDGER / "receive-fairness-adapter-proof-before-20261010-232956-633",
                                      baseline, 5)
        adapter_after = read_adapter(LEDGER / "receive-fairness-adapter-proof-after-20261010-232956-865",
                                     PROJECT / "src", 0)
        for key, run in (("before", before), ("after", after),
                         ("adapterBefore", adapter_before), ("adapterAfter", adapter_after)):
            check(run["descriptor"] == proof[key]["descriptor"]
                  and run["cases"] == [tuple(row) for row in proof[key]["cases"]],
                  "exact frozen evidence " + key)
        check([name for _, name in before["cases"]] == [name for _, name in after["cases"]],
              "51 matched pump checks: 11 before failures and zero after")
        check([name for _, name in adapter_before["cases"]] == [name for _, name in adapter_after["cases"]],
              "eight matched actual managed-adapter checks: five before failures and zero after")
        adapter_mutants = 0
        for row in proof["mutations"]:
            check(row["compileExit"] == 0 and row["testExit"] == 1
                  and ("FAIL", row["expectedFailure"]) in cases(Path(row["testLog"]["path"]), row["failures"], 51),
                  "compiled pump mutant " + row["label"])
            if "adapter" in row:
                adapter_mutants += 1
                nested = row["adapter"]
                check(row["label"] == "no-count-reservation" and nested["compileExit"] == 0
                      and nested["testExit"] == 1 and ("FAIL", "actual-adapter-full-count-0E") in
                      cases(Path(nested["testLog"]["path"]), nested["failures"], 8),
                      "compiled actual managed-adapter mutant")
        check(adapter_mutants == 1, "exactly one adapter mutant in addition to seven pump mutants")
        maps = [{p.name: identity(p)["sha256"] for p in root.glob("*.cs")}
                for root in (baseline, PROJECT / "src")]
        check(len(maps[0]) == len(maps[1]) == 281 and maps[0].keys() == maps[1].keys()
              and {name for name in maps[0] if maps[0][name] != maps[1][name]} == {"EtgMultiplayerMod.cs"},
              "281-source matched baseline: only receive pump source changed")
        for key, directory, source_map in (
            ("previousBuild", "build-receive-fairness-final-20261010-2252", maps[0]),
            ("build", "build-receive-admission-20261010-2314", maps[1]),
        ):
            path = LEDGER / directory / "result.json"
            build = record(path)
            check(identity(path) == proof[key] and build["compileExit"] == 0
                  and len(build["sources"]) == 281
                  and {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == source_map,
                  "281-source real API compile " + key)
            # The earlier build records then-current source paths; use the frozen baseline above.
            for descriptor in [*build["references"],
                               *(build[name] for name in ("compiler", "response", "artifact", "log", "runner"))]:
                verify(descriptor)
        for name, count in (("recovery", 30), ("recovery-plugin", 114),
                            ("recovery-coin-grant", 51), ("recovery-coin-snapshot", 80)):
            control = record(LEDGER / (name + "-receive-admission-controls/result.json"))
            for row in descriptors(control):
                verify(row)
            raw = Path(control["testLog"]["path"]).read_text(encoding="utf-8-sig")
            check(control["compileExit"] == control["testExit"] == 0
                  and f"SUMMARY checks={count} failures=0" in raw
                  and len(re.findall(r"^PASS ", raw, re.M)) == count, name + " shared control checks")
        tests = record(LEDGER / "audit-tests-receive-admission-initial/result.json")
        for row in descriptors(tests):
            verify(row)
        raw = Path(tests["log"]["path"]).read_text(encoding="utf-8-sig")
        check(tests["exit"] == 0 and re.search(r"Ran 304 tests in .*?\n\nOK", raw),
              "304 audit-tool regressions; not a completed incremental audit")
        matrix = record(LEDGER / "matrix-v45.json")
        check(identity(LEDGER / "matrix-v45.json")["sha256"] ==
              "0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6", "published V45 identity")
        verify(matrix["checkpoint"]["progress"])
        drift = {Path(row["path"]).name for row in matrix["checkpoint"]["currentSources"]
                 if identity(row["path"])["sha256"] != row["sha256"]}
        check(drift == {"EtgMultiplayerMod.cs", "EtgMultiplayerGoop.cs", "EtgMultiplayerRecoveryJournal.cs",
                        "EtgMultiplayerRecoveryState.cs", "EtgMultiplayerReconnect.cs", "EtgMultiplayerRestart.cs"},
              "exact six-source cumulative candidate change set relative to V45")
        previous = record(LEDGER / "protection-recovery-journal-v46-runtime-drift.json")
        current = record(LEDGER / "protection-receive-admission-final.json")
        key = lambda row: (row["path"], row["before"], row["after"])
        check(current["checked"] == 27275 and len(current["violations"]) == 104
              and sorted(map(key, current["violations"])) == sorted(map(key, previous["violations"])),
              "27275 protected paths: exact unchanged 104 violations, not accepted")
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
