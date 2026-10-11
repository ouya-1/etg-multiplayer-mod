"""Verify the published v30 checkpoint without rewriting frozen audit evidence."""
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
    out = LEDGER / ("checkpoint-validation-v30-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "checks": [], "command": [sys.executable, *sys.argv],
              "nativeExecuted": False, "itemsClosed": 0}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        assert condition, name

    def verify(record):
        path = Path(record["path"])
        check("identity " + str(path), path.is_file() and digest(path) == record["sha256"].upper()
              and ("size" not in record or path.stat().st_size == record["size"]))

    try:
        matrix, old = (load(LEDGER / ("matrix-v" + version + ".json")) for version in ("30", "29"))
        records = list(descriptors(matrix))
        for record in records:
            verify(record)
        report["matrix"] = identity(LEDGER / "matrix-v30.json")
        report["descriptorsVerified"] = len(records)
        check("eight groups retained", len(matrix["groups"]) == 8 and
              {group["id"] for group in matrix["groups"]} == {group["id"] for group in old["groups"]})
        check("full goal remains open", matrix["checkpoint"]["status"] == "in-progress"
              and matrix["checkpoint"]["protocol"] == 124 and matrix["phaseZero"]["counts"]["terminal"] == 0
              and matrix["phaseZero"]["counts"]["confirmedIndependentVisibleMechanisms"] is None)
        check("full inventory retained", matrix["fullInventory"] == old["fullInventory"])
        closeout = load(Path(matrix["eightGroupCloseout"]["path"]))
        check("historical closeouts not promoted", len(closeout) == 19 and
              sum(row["state"] == "verified-offline" for row in closeout) == 4)
        sources = {row["path"]: row["sha256"].upper() for row in matrix["checkpoint"]["currentSources"]}
        old_sources = {row["path"]: row["sha256"].upper() for row in old["checkpoint"]["currentSources"]}
        check("only two intended product changes", sources.keys() == old_sources.keys() and
              {path for path in sources if sources[path] != old_sources[path]} == {
                  str(PROJECT / "src/EtgMultiplayerCurrency.cs"),
                  str(PROJECT / "src/EtgMultiplayerCoinBaselineTransfer.cs")})
        build = load(LEDGER / "build-host-cut-v30-final/result.json")
        audit = PROJECT / matrix["phaseZero"]["currentFullAudit"]["path"]
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        check("all 275 current audited and API sources", len(sources) == 275 and sources == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]} and build["compileExit"] == 0)
        freeze = LEDGER / "progress-before-v30-20261010-033856-130.json"
        check("original progress preserved", digest(freeze) == old["checkpoint"]["progress"]["sha256"].upper())
        integration = load(args.integration)
        check("integration passed", integration["status"] == "PASS"
              and all(row["passed"] for row in integration["checks"]))
        for record in integration["identities"] + integration["helpers"] + [integration["script"]]:
            verify(record)
        report["integration"] = identity(args.integration)
        protection_path = LEDGER / "protection-checkpoint-v30-final.json"
        protection = load(protection_path)
        prior_protection = load(LEDGER / "protection-checkpoint-v29-final.json")
        check("final protection exact historical exceptions", protection["checked"] == 27275
              and len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior_protection["violations"], key=lambda row: row["path"]))
        for record in protection["editableChanges"]:
            path = Path(record["path"])
            check("editable identity " + str(path), path.is_file() and digest(path) == record["after"].upper())
        report["protection"] = {"identity": identity(protection_path), "rawExit": 1,
                               "checked": 27275, "historicalDeletedPaths": 92, "newViolations": 0}
        report["status"] = "PASS"
    except Exception as error:
        report["status"] = "FAIL"
        report["error"] = repr(error)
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
