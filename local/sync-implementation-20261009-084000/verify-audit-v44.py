"""Independently bind protocol-127 audio lifecycle evidence to its frozen audit."""
import argparse
from datetime import datetime
import importlib.metadata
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
sys.path[:0] = [str(PROJECT / "tests"), str(PROJECT / "tools/sync_audit")]
from test_authored_audio_lifecycle_review import read_run, exact, cases_from, CHANGED
from test_recovery_durability_review import read_run as read_control
import pipeline
from audit import protected_files
from review import audio_lifecycle_state, AUDIO_PLAYBACK_FILES


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-154341-851"
    out = LEDGER / ("audit-integration-v44-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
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

    def bind(path):
        report["identities"].append(identity(path))
        return load(path)

    try:
        matrix = LEDGER / "matrix-v43.json"
        check("prior matrix exact identity", digest(matrix) ==
              "C3D12F9E9933667B372E4D8A0343C6EA99B82C43C026C404E5813BB1CAA1EB2A")
        old_matrix = load(matrix)
        changed = {str(PROJECT / "src" / name) for name in CHANGED}
        records = list(descriptors(old_matrix))
        drift = [{"before": row, "after": identity(Path(row["path"])) if Path(row["path"]).is_file() else None}
                 for row in records if not Path(row["path"]).is_file() or
                 digest(Path(row["path"])) != row["sha256"].upper()]
        check("only four intended source descriptors drifted since v43",
              {row["before"]["path"] for row in drift} == changed)
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": len(records), "drift": drift}
        freeze = LEDGER / ("progress-before-v44-" + audit.name.removeprefix("sync-audit-") + ".json")
        check("progress remains frozen until independent verification",
              digest(freeze) == old_matrix["checkpoint"]["progress"]["sha256"].upper() ==
              digest(PROJECT / "tools/sync_implementation_progress.json"))
        report["progressFreeze"] = identity(freeze)
        protection_path = LEDGER / "protection-authored-audio-lifecycle-v44-final.json"
        prior_path = LEDGER / "protection-checkpoint-v43-final.json"
        protection, prior = bind(protection_path), load(prior_path)
        check("original protection denominator retained", protection["checked"] == prior["checked"] == 27275)
        check("exact historical deleted paths only", len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior["violations"], key=lambda row: row["path"]) and
              all(row["after"] is None and not Path(row["path"]).exists() for row in protection["violations"]))
        for row in protection["editableChanges"]:
            verify({"path": row["path"], "sha256": row["after"]})
        report["protectionComparison"] = {"current": identity(protection_path), "previous": identity(prior_path),
            "rawExit": 1, "historicalDeletedPaths": 92, "newViolations": 0,
            "editablePaths": len(protection["editableChanges"])}
        inputs = bind(audit / "inputs.json")
        check("all frozen inputs match", not pipeline.changed_inputs(inputs))
        known = {row["path"] for row in inputs["files"]}
        check("no new protected input", all(str(path) in known for path in protected_files(PROJECT)))
        for root in (audit, previous):
            for record in bind(root / "index.json")["artifacts"]:
                verify(record)
        validation = bind(audit / "audit-validation.json")
        check("audit validation", validation["status"] == "PASS" and all(validation["checks"].values()))
        check("nine repeatable stages", len(validation["repeatability"]) == 9 and
              all(value and all(value.values()) for value in validation["repeatability"].values()))
        for name, count in (("final-repeatability.json", 10), ("artifact-repeatability.json", 3)):
            repeat = bind(audit / name)
            check(name, repeat["status"] == "PASS" and len(repeat["comparison"]) == count and
                  all(repeat["comparison"].values()) and repeat["before"] == repeat["after"])
            for filename, sha in repeat["after"].items():
                verify({"path": str(audit / filename), "sha256": sha})
        manifest = bind(audit / "pipeline-manifest.json")
        tools = PROJECT / "tools/sync_audit"
        hashes = {path.name: digest(path) for path in tools.iterdir() if path.suffix in (".py", ".cs", ".csproj")}
        check("pipeline tool identities", hashes == manifest["tools"])
        execution = bind(audit / "pipeline-execution.json")
        runs = execution["history"] + [execution]
        check("two completed pipeline invocations", len(runs) == 2 and all(run.get("finished") for run in runs))
        for run in runs:
            check("build plus seven executed stages", len(run["commands"]) == 8 and
                  all(row["exitCode"] == 0 for row in run["commands"]))
            for row in run["commands"]:
                verify({"path": row["log"], "sha256": row["logSha256"]})
        cecil = Path(next(arg.split("=", 1)[1] for arg in runs[-1]["commands"][0]["command"]
                          if arg.startswith("-p:CecilPath=")))
        deps = audit / "python-deps"
        versions = {"python": sys.version, "UnityPy": importlib.metadata.version("UnityPy"),
                    "typeTreeHelper": {str(path.relative_to(deps)): digest(path)
                        for path in sorted(deps.rglob("*")) if path.is_file() and path.suffix != ".pyc"},
                    "cecil": digest(cecil), "scanner": digest(tools / "bin/Debug/net8.0/AuditScan.dll")}
        check("pipeline runtime identities", versions == manifest["versions"])
        old_stages = load(previous / "pipeline-manifest.json")["stages"]
        for stage in pipeline.STAGES:
            key = pipeline.stage_key(stage, inputs, hashes, manifest["stages"], versions)
            check("stage key and raw outputs " + stage,
                  pipeline.cached_stage_valid(audit, stage, manifest["stages"][stage], key))
            if stage in ("resources", "derive"):
                check("exact reused stage " + stage, manifest["stages"][stage] == old_stages[stage] and
                      pipeline.cached_stage_valid(previous, stage, old_stages[stage], key))
        current = {str(path.resolve()): digest(path) for path in (PROJECT / "src").glob("*.cs")}
        old_sources = {row["path"]: row["sha256"].upper() for row in old_matrix["checkpoint"]["currentSources"]}
        check("four changes and no added or removed product sources", len(current) == 281 and
              current.keys() == old_sources.keys() and
              {path for path in current if current[path] != old_sources[path]} == changed)
        proof_path = LEDGER / "authored-audio-lifecycle-review-final-20261010-1825/result.json"
        proof = bind(proof_path)
        check("proof scope and terminal count", proof["passed"] and not proof["nativeUnityExecution"] and
              not proof["deployed"] and proof["semanticDenominator"] is None and proof["terminalItems"] == 0)
        for row in descriptors(proof):
            verify(row)
        before = LEDGER / "audio-lifecycle-before-src-20261010-175411-408"
        frozen = {str(PROJECT / "src" / path.name): digest(path) for path in before.glob("*.cs")}
        check("complete V43 source freeze", frozen == old_sources)
        raw_runs = []
        for label, source, failures in (("before", before, 27), ("after", PROJECT / "src", 0)):
            row = proof[label]
            actual = read_run(Path(row["manifest"]["path"]).parent, source, failures)
            check("raw matched run " + label, actual["raw"] == row["raw"] and
                  [list(case) for case in actual["cases"]] == row["cases"])
            raw_runs.append(actual)
        check("same 332 cases", [name for _, name in raw_runs[0]["cases"]] ==
              [name for _, name in raw_runs[1]["cases"]])
        check("explicit incompatible protocol transition",
              re.search(r"Revision\s*=\s*126\s*;", exact(before / "EtgMultiplayerProtocol.cs")) is not None and
              re.search(r"Revision\s*=\s*127\s*;", exact(PROJECT / "src/EtgMultiplayerProtocol.cs")) is not None)
        build_path = Path(proof["build"]["path"])
        build = bind(build_path)
        for row in descriptors(build):
            verify(row)
        check("281 current audited real API source identities", build["compileExit"] == 0 and
              not build["nativeRuntime"] and current ==
              {row["path"]: row["sha256"].upper() for row in inputs["files"]
               if row["role"] == "current_product_source"} ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]})
        route_path = Path(proof["route"]["path"])
        route = bind(route_path)
        for row in descriptors(route):
            verify(row)
        check("69 raw full DLL framing routes", route["compileExit"] == route["testExit"] == 0 and
              not route["nativeUnityExecution"] and not route["deployed"] and
              Path(route["build"]["path"]).resolve() == build_path.resolve() and
              route["build"]["sha256"].upper() == digest(build_path) and
              digest(route_path.parent / "EtgMultiplayerMod.dll") == build["artifact"]["sha256"].upper() and
              [list(case) for case in cases_from(exact(route_path.parent / "run.log"), 0, 69)] == proof["routeCases"])
        mutants = proof["mutations"]["rows"]
        check("18 distinct compiled mutants", len(mutants) == len({row["label"] for row in mutants}) == 18)
        for row in mutants:
            cases = cases_from(exact(Path(row["stdout"]["path"])), row["failures"], 332)
            command = [row["source"]["path"] if arg == row["original"]["path"] else
                       "-out:" + row["artifact"]["path"] if arg.startswith("-out:") else arg
                       for arg in raw_runs[1]["raw"]["command"]]
            check("compiled mutant " + row["label"], row["compileExit"] == 0 and row["testExit"] == 1 and
                  row["command"] == command and row["source"]["sha256"] != row["original"]["sha256"] and
                  ("FAIL", row["expectedFailure"]) in cases)
        tool = bind(LEDGER / "audit-tests-authored-audio-lifecycle-v44/result.json")
        for row in descriptors(tool):
            verify(row)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("269 raw tool tests", tool["exit"] == 0 and not tool["nativeRuntime"] and
              len(names) == 269 and "Ran 269 tests" in text and text.rstrip().endswith("OK"))
        for prefix, count in (("recovery", 30), ("recovery-plugin", 114),
                              ("recovery-coin-grant", 51), ("recovery-coin-snapshot", 80)):
            directory = LEDGER / (prefix + "-authored-audio-lifecycle-v44-controls")
            result, cases = read_control(directory, count, 0)
            bind(directory / "result.json")
            check("raw controls " + prefix, len(cases) == count and result["testExit"] == 0)
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings retained", old.keys() <= new.keys() and
              all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        added = {key: row["seedStatus"] for key, row in new.items() if key not in old}
        check("only lifecycle finding added", len(added) == 1 and
              set(added.values()) == {"bounded_emitter_lifecycle_native_acceptance_open"})
        check("source-only audit ceiling", all(row["verificationLevel"] == "source_evidence" for row in new.values()))
        state = audio_lifecycle_state({key: exact(PROJECT / "src" / value) for key, value in AUDIO_PLAYBACK_FILES.items()})
        check("bounded lifecycle source state", state["state"] == "bounded_emitter_lifecycle_native_acceptance_open"
              and state["verificationCeiling"] == "source_evidence")
        report.update(currentBuild=identity(build_path), currentRoute=identity(route_path), sourceCount=281,
                      lifecycleProof=identity(proof_path), lifecycleState=state,
                      counts={"previous": load(previous / "audit-validation.json")["counts"],
                              "current": validation["counts"]},
                      findings=[{"id": key, "before": old.get(key, {}).get("seedStatus"),
                                 "after": new[key]["seedStatus"]} for key in sorted(new)])
        report["status"] = "PASS"
    except Exception as error:
        report["status"], report["error"] = "FAIL", repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        report["helpers"] = [identity(path) for path in (LEDGER / "verify-audit-v29.py",
            PROJECT / "tests/test_authored_audio_lifecycle_review.py",
            PROJECT / "tests/test_authored_audio_transport_review.py", PROJECT / "tests/test_authored_audio_review.py",
            PROJECT / "tests/test_recovery_durability_review.py", PROJECT / "tools/sync_audit/pipeline.py")]
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
