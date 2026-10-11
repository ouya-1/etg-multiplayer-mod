"""Verify V47 publication without mutating or refinalizing its frozen audit."""
import argparse
from datetime import datetime
import importlib.util
import json
from pathlib import Path
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]
spec = importlib.util.spec_from_file_location("v47_integration", LEDGER / "verify-audit-v47.py")
helpers = importlib.util.module_from_spec(spec)
spec.loader.exec_module(helpers)
load, digest, identity, descriptors = helpers.load, helpers.digest, helpers.identity, helpers.descriptors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--integration", type=Path, required=True)
    args = parser.parse_args()
    out = LEDGER / ("checkpoint-validation-v47-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "command": [sys.executable, *sys.argv],
              "checks": [], "itemsClosed": 0, "nativeExecuted": False}
    measured = {}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        assert condition, name

    def verify(record):
        path = Path(record["path"]).resolve()
        check("file exists " + str(path), path.is_file())
        stat = path.stat()
        key = (str(path), stat.st_size, stat.st_mtime_ns)
        if key not in measured:
            measured[key] = digest(path)
        check("identity " + str(path), measured[key] == record["sha256"].upper()
              and ("size" not in record or stat.st_size == record["size"]))

    try:
        matrix_path = LEDGER / "matrix-v47.json"
        matrix, previous = load(matrix_path), load(LEDGER / "matrix-v45.json")
        integration = load(args.integration)
        check("accepted independent integration", integration["status"] == "PASS"
              and integration["checks"] and all(row["passed"] is True for row in integration["checks"]))
        verify(integration["script"])
        check("V47 follows accepted V45 without invented V46", not (LEDGER / "matrix-v46.json").exists()
              and Path(matrix["previousMatrix"]["path"]) == LEDGER / "matrix-v45.json"
              and matrix["previousMatrix"]["sha256"].upper() ==
              "0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6")
        for row in descriptors(matrix):
            verify(row)
        progress_path = (PROJECT / "tools/sync_implementation_progress.json").resolve()
        progress = load(progress_path)
        check("published progress identity", digest(progress_path) ==
              matrix["checkpoint"]["progress"]["sha256"].upper())
        verify(integration["progressFreeze"])
        check("original progress remains separately frozen",
              integration["progressFreeze"]["sha256"].upper() ==
              previous["checkpoint"]["progress"]["sha256"].upper())
        progress_records = [row for row in integration["identities"]
                            if Path(row["path"]).resolve() == progress_path]
        check("only one prepublication progress descriptor is superseded",
              len(progress_records) == 1 and progress_records[0]["sha256"].upper() ==
              integration["progressFreeze"]["sha256"].upper())
        for row in integration["identities"]:
            if Path(row["path"]).resolve() != progress_path:
                verify(row)
        check("all eight group states remain open and unchanged", len(matrix["groups"]) == 8
              and {row["id"]: row["status"] for row in matrix["groups"]} ==
              {row["id"]: row["status"] for row in previous["groups"]})
        check("whole goal remains in progress", matrix["checkpoint"]["status"] == "in-progress"
              and matrix["checkpoint"]["protocol"] == progress["protocol"] == 131
              and matrix["phaseZero"]["counts"] == previous["phaseZero"]["counts"]
              and matrix["phaseZero"]["counts"]["terminal"] == 0
              and matrix["phaseZero"]["counts"]["confirmedIndependentVisibleMechanisms"] is None)
        check("full inventory and historical closeouts retained",
              matrix["fullInventory"] == previous["fullInventory"])
        closeouts = load(matrix["eightGroupCloseout"]["path"])
        prior_closeouts = load(previous["eightGroupCloseout"]["path"])
        check("nineteen historical closeout states not promoted", len(closeouts) == 19 and
              {row["id"]: row["state"] for row in closeouts} ==
              {row["id"]: row["state"] for row in prior_closeouts})
        audit = Path(integration["audit"])
        check("published audit is the accepted audit", PROJECT /
              matrix["phaseZero"]["currentFullAudit"]["path"] == audit)
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        current = {row["path"]: row["sha256"].upper()
                   for row in matrix["checkpoint"]["currentSources"]}
        build = load(integration["currentBuild"]["path"])
        check("all 287 published sources match audit and real API build", len(current) == 287
              and current == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]}
              and build["compileExit"] == 0 and len(build["references"]) == 17)
        policy = matrix["phaseZero"]["authorizedBaselineV47"]
        check("exact scoped baseline policy", policy["authorizationMessageRef"] == "m00781"
              and policy["changedPaths"] == 12 and policy["newLogs"] == 2
              and policy["futureOrUnrelatedChangesAllowed"] is False
              and policy["originalFailuresRemainFailed"] is True
              and not any(policy[key] for key in
                          ("formalDeployment", "restoration", "deleteLogs", "resetSaves")))
        native = matrix["phaseZero"]["recoveryAndOwnershipV47"]["nativeScope"]
        check("bounded native evidence is not full acceptance",
              native["saveChangesAllowed"] is True and native["nativeIsolationVerified"] is False
              and native["fullGoalAcceptance"] is False
              and native["earlierRecoveryUsesDifferentDll"] is True
              and matrix["phaseZero"]["recoveryAndOwnershipV47"]["itemsClosed"] == 0)
        for frozen in load(audit / "frozen-failures-before.json"):
            root = Path(frozen["path"])
            check("no frozen failure files added or removed " + str(root),
                  {str(path.resolve()) for path in root.rglob("*") if path.is_file()} ==
                  {str(Path(row["path"]).resolve()) for row in frozen["files"]})
        report.update(status="PASS", matrix=identity(matrix_path),
                      integration=identity(args.integration), progress=identity(progress_path),
                      audit=str(audit), descriptorsVerified=len(measured))
    except Exception as error:
        report["status"], report["error"] = "FAIL", repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        report["helper"] = identity(LEDGER / "verify-audit-v47.py")
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out),
                          "checks": len(report["checks"])}), flush=True)


if __name__ == "__main__":
    main()
