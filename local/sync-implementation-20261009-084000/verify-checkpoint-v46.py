"""Verify V46 publication without refinalizing its immutable audit."""
import argparse
from datetime import datetime
import importlib.util
import json
from pathlib import Path
import sys

LEDGER = Path(__file__).resolve().parent
PROJECT = LEDGER.parents[1]
spec = importlib.util.spec_from_file_location("checkpoint_helpers", LEDGER / "verify-checkpoint-v29.py")
helpers = importlib.util.module_from_spec(spec)
spec.loader.exec_module(helpers)
load, digest, identity, descriptors = helpers.load, helpers.digest, helpers.identity, helpers.descriptors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--integration", type=Path, required=True)
    args = parser.parse_args()
    out = LEDGER / ("checkpoint-validation-v46-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "checks": [], "command": [sys.executable, *sys.argv],
              "nativeExecuted": False, "itemsClosed": 0}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        assert condition, name

    def verify(record):
        path = Path(record["path"])
        check("identity " + str(path), path.is_file() and digest(path) == record["sha256"].upper() and
              ("size" not in record or path.stat().st_size == record["size"]))

    try:
        matrix, old = (load(LEDGER / ("matrix-v" + version + ".json")) for version in ("46", "45"))
        records = list(descriptors(matrix))
        for record in records:
            verify(record)
        report["matrix"] = identity(LEDGER / "matrix-v46.json")
        report["descriptorsVerified"] = len(records)
        check("eight groups retained without promotion", len(matrix["groups"]) == 8 and
              {group["id"]: group["status"] for group in matrix["groups"]} ==
              {group["id"]: group["status"] for group in old["groups"]})
        check("full goal remains open", matrix["checkpoint"]["status"] == "in-progress" and
              matrix["checkpoint"]["protocol"] == 127 and matrix["phaseZero"]["counts"]["terminal"] == 0 and
              matrix["phaseZero"]["counts"]["confirmedIndependentVisibleMechanisms"] is None and
              matrix["phaseZero"]["counts"] == old["phaseZero"]["counts"])
        check("full inventory retained", matrix["fullInventory"] == old["fullInventory"])
        closeout = load(Path(matrix["eightGroupCloseout"]["path"]))
        prior_closeout = load(Path(old["eightGroupCloseout"]["path"]))
        check("historical closeouts not promoted", len(closeout) == 19 and
              {row["id"]: row["state"] for row in closeout} ==
              {row["id"]: row["state"] for row in prior_closeout})
        sources = {row["path"]: row["sha256"].upper() for row in matrix["checkpoint"]["currentSources"]}
        old_sources = {row["path"]: row["sha256"].upper() for row in old["checkpoint"]["currentSources"]}
        changed = {str(PROJECT / "src" / name) for name in
                   ("EtgMultiplayerRecoveryJournal.cs", "EtgMultiplayerRecoveryState.cs")}
        check("only intended recovery product changes", sources.keys() == old_sources.keys() and
              {path for path in sources if sources[path] != old_sources[path]} == changed)
        integration = load(args.integration)
        verify(integration["currentBuild"])
        build = load(Path(integration["currentBuild"]["path"]))
        for record in descriptors(build):
            verify(record)
        audit = PROJECT / matrix["phaseZero"]["currentFullAudit"]["path"]
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        check("281 current audited API sources", len(sources) == 281 and sources == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]} and build["compileExit"] == 0)
        check("original progress preserved", integration["progressFreeze"]["sha256"].upper() ==
              old["checkpoint"]["progress"]["sha256"].upper())
        verify(integration["progressFreeze"])
        check("integration passed", integration["status"] == "PASS" and
              all(row["passed"] for row in integration["checks"]))
        for record in integration["identities"] + integration["helpers"] + [integration["script"]]:
            verify(record)
        report["integration"] = identity(args.integration.resolve())
        protection_path = LEDGER / "protection-checkpoint-v46-final.json"
        protection = load(protection_path)
        prior = load(LEDGER / "protection-checkpoint-v45-final.json")
        check("final protection exact historical exceptions", protection["checked"] == 27275 and
              len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior["violations"], key=lambda row: row["path"]) and
              all(row["after"] is None and not Path(row["path"]).exists() for row in protection["violations"]))
        for row in protection["editableChanges"]:
            verify({"path": row["path"], "sha256": row["after"]})
        report["protection"] = {"identity": identity(protection_path), "rawExit": 1,
                               "checked": 27275, "historicalDeletedPaths": 92, "newViolations": 0}
        lifecycle = matrix["phaseZero"]["recoveryJournalIncomeV46"]
        check("income snapshot is bounded offline evidence", lifecycle["itemsClosed"] == 0 and
              not lifecycle["nativeExecution"] and not lifecycle["deploy"] and
              lifecycle["regression"]["checks"] == 65 and lifecycle["regression"]["beforeFailures"] == 59 and
              lifecycle["regression"]["afterFailures"] == 0 and lifecycle["regression"]["compiledMutants"] == 18 and
              lifecycle["regression"]["equipmentCases"] == 0 and
              lifecycle["clientJournalFormat"] == 11 and lifecycle["hostAndIncomeFormat"] == 10)
        check("prior local audio progress retained", matrix["phaseZero"]["authoredAudioOrderV45"] ==
              old["phaseZero"]["authoredAudioOrderV45"])
        gate = matrix["phaseZero"]["readonlyNativeLaunchV45"]
        check("native acceptance still blocked by known first-write boundary",
              gate["launched"] == 0 and not gate["nativeIsolationProven"] and
              gate["checks"] == 8 and gate["beforeFailures"] == 2 and gate["afterFailures"] == 0)
        report["status"] = "PASS"
    except Exception as error:
        report["status"], report["error"] = "FAIL", repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        report["helper"] = identity(LEDGER / "verify-checkpoint-v29.py")
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
