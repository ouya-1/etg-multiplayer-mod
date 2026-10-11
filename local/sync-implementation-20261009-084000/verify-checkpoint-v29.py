"""Verify the published v29 checkpoint without rewriting frozen audit evidence."""
from datetime import datetime
import hashlib
import json
from pathlib import Path
import sys


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def identity(path):
    return {"path": str(path.resolve()), "size": path.stat().st_size, "sha256": digest(path)}


def descriptors(value):
    if isinstance(value, dict):
        if "path" in value and "sha256" in value:
            yield value
        for child in value.values():
            yield from descriptors(child)
    elif isinstance(value, list):
        for child in value:
            yield from descriptors(child)


def main():
    ledger = Path(__file__).resolve().parent
    project = ledger.parent.parent
    out = ledger / ("checkpoint-validation-v29-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "checks": [], "command": [sys.executable, *sys.argv],
              "nativeExecuted": False, "itemsClosed": 0}

    def check(name, passed):
        report["checks"].append({"name": name, "passed": bool(passed)})
        if not passed:
            raise AssertionError(name)

    def verify(record):
        path = Path(record["path"])
        check("identity " + str(path), path.is_file() and digest(path) == record["sha256"].upper()
              and ("size" not in record or path.stat().st_size == record["size"]))

    try:
        matrix = load(ledger / "matrix-v29.json")
        old = load(ledger / "matrix-v28.json")
        records = list(descriptors(matrix))
        for record in records:
            verify(record)
        report["descriptorsVerified"] = len(records)
        report["matrix"] = identity(ledger / "matrix-v29.json")
        check("all eight groups retained", len(matrix["groups"]) == 8 and
              {g["id"] for g in matrix["groups"]} == {g["id"] for g in old["groups"]})
        check("full goal remains open", matrix["checkpoint"]["status"] == "in-progress" and
              matrix["checkpoint"]["protocol"] == 124 and matrix["phaseZero"]["counts"]["terminal"] == 0 and
              matrix["phaseZero"]["counts"]["confirmedIndependentVisibleMechanisms"] is None)
        check("full inventory retained", matrix["fullInventory"] == old["fullInventory"])
        closeout = load(Path(matrix["eightGroupCloseout"]["path"]))
        check("historical scoped closeouts not promoted", len(closeout) == 19 and
              sum(r["state"] == "verified-offline" for r in closeout) == 4)
        sources = {r["path"]: r["sha256"].upper() for r in matrix["checkpoint"]["currentSources"]}
        old_sources = {r["path"]: r["sha256"].upper() for r in old["checkpoint"]["currentSources"]}
        check("only intended product changes", sources.keys() == old_sources.keys() and
              {p for p in sources if sources[p] != old_sources[p]} ==
              {str(project / "src/EtgMultiplayerCurrency.cs"), str(project / "src/EtgMultiplayerIncome.cs")})
        build = load(ledger / "build-capacity-v29-final/result.json")
        audit = project / matrix["phaseZero"]["currentFullAudit"]["path"]
        audited = {r["path"]: r["sha256"].upper() for r in load(audit / "inputs.json")["files"]
                   if r["role"] == "current_product_source"}
        check("all current audited and API sources", len(sources) == 275 and sources == audited ==
              {r["path"]: r["sha256"].upper() for r in build["sources"]} and build["compileExit"] == 0)
        frozen_progress = ledger / "progress-before-v29-20261010-025651-428749.json"
        check("original progress preserved", digest(frozen_progress) ==
              old["checkpoint"]["progress"]["sha256"].upper())
        integration = load(ledger / "audit-integration-v29-20261010-025651-428749/result.json")
        check("independent integration passed", integration["status"] == "PASS" and
              all(r["passed"] for r in integration["checks"]))
        verify(integration["script"])
        for record in integration["identities"]:
            verify(record)
        protection_path = ledger / "protection-checkpoint-v29-final.json"
        protection = load(protection_path)
        prior_protection = load(ledger / "protection-coin-grant-v28.json")
        check("final protection exact historical exceptions", protection["checked"] == 27275 and
              len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda r: r["path"]) ==
              sorted(prior_protection["violations"], key=lambda r: r["path"]))
        for record in protection["editableChanges"]:
            path = Path(record["path"])
            check("final editable identity " + str(path), path.is_file() and digest(path) == record["after"].upper())
        report["protection"] = {"identity": identity(protection_path), "rawExit": 1,
                                "checked": 27275, "historicalDeletedPaths": 92, "newViolations": 0}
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
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
