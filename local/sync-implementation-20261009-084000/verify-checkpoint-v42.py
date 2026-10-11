"""Verify v42 publication without rewriting its frozen audit."""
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
    out = LEDGER / ("checkpoint-validation-v42-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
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
        matrix, old = (load(LEDGER / ("matrix-v" + version + ".json")) for version in ("42", "41"))
        records = list(descriptors(matrix))
        for record in records:
            verify(record)
        report["matrix"] = identity(LEDGER / "matrix-v42.json")
        report["descriptorsVerified"] = len(records)
        check("eight groups retained", len(matrix["groups"]) == 8 and
              {group["id"] for group in matrix["groups"]} == {group["id"] for group in old["groups"]})
        check("full goal remains open", matrix["checkpoint"]["status"] == "in-progress" and
              matrix["checkpoint"]["protocol"] == 126 and matrix["phaseZero"]["counts"]["terminal"] == 0 and
              matrix["phaseZero"]["counts"]["confirmedIndependentVisibleMechanisms"] is None)
        check("full inventory retained", matrix["fullInventory"] == old["fullInventory"])
        closeout = load(Path(matrix["eightGroupCloseout"]["path"]))
        check("historical closeouts not promoted", len(closeout) == 19 and
              sum(row["state"] == "verified-offline" for row in closeout) == 4)
        sources = {row["path"]: row["sha256"].upper() for row in matrix["checkpoint"]["currentSources"]}
        old_sources = {row["path"]: row["sha256"].upper() for row in old["checkpoint"]["currentSources"]}
        check("only intended five changes and two delivery additions", sources.keys() - old_sources.keys() ==
              {str(PROJECT / "src" / name) for name in (
                  "EtgMultiplayerAuthoredAudioDelivery.cs", "EtgMultiplayerAuthoredAudioTransport.cs")} and
              old_sources.keys() <= sources.keys() and
              {path for path in old_sources if sources[path] != old_sources[path]} ==
              {str(PROJECT / "src" / name) for name in (
                  "EtgMultiplayerAuthoredAudioCapture.cs", "EtgMultiplayerMod.cs", "EtgMultiplayerWorld.cs",
                  "EtgMultiplayerProtocol.cs", "EtgMultiplayerTransportPolicy.cs")})
        build = load(LEDGER / "build-authored-audio-transport-route-v42/result.json")
        audit = PROJECT / matrix["phaseZero"]["currentFullAudit"]["path"]
        audited = {row["path"]: row["sha256"].upper() for row in load(audit / "inputs.json")["files"]
                   if row["role"] == "current_product_source"}
        check("all 280 current audited API sources", len(sources) == 280 and sources == audited ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]} and build["compileExit"] == 0)
        freeze = LEDGER / "progress-before-v42-20261010-133107-829.json"
        check("original progress preserved", digest(freeze) == old["checkpoint"]["progress"]["sha256"].upper())
        integration = load(args.integration)
        check("integration passed", integration["status"] == "PASS" and all(row["passed"] for row in integration["checks"]))
        for record in integration["identities"] + integration["helpers"] + [integration["script"]]:
            verify(record)
        report["integration"] = identity(args.integration)
        protection_path = LEDGER / "protection-checkpoint-v42-final.json"
        protection = load(protection_path)
        prior = load(LEDGER / "protection-checkpoint-v41-final.json")
        check("final protection exact historical exceptions", protection["checked"] == 27275 and
              len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior["violations"], key=lambda row: row["path"]) and
              all(row["after"] is None and not Path(row["path"]).exists() for row in protection["violations"]))
        for row in protection["editableChanges"]:
            verify({"path": row["path"], "sha256": row["after"]})
        report["protection"] = {"identity": identity(protection_path), "rawExit": 1,
                               "checked": 27275, "historicalDeletedPaths": 92, "newViolations": 0}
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
