"""Independently bind the event-order barrier and readonly gate to the V45 audit."""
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
from test_authored_audio_lifecycle_review import read_run, exact, cases_from
from test_authored_audio_order_barrier_review import BEFORE_FAILURES, TRANSPORT
from test_recovery_durability_review import read_run as read_control
import pipeline
from audit import protected_files
from review import audio_lifecycle_order_state, AUDIO_PLAYBACK_FILES


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-182559-409"
    out = LEDGER / ("audit-integration-v45-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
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
        matrix = LEDGER / "matrix-v44.json"
        check("prior matrix exact identity", digest(matrix) ==
              "99DD04FAC8B9C2A054A4FE8815C3D4F3F246076555AFE3BFB28EE621B311C05E")
        old_matrix = load(matrix)
        changed = {str(PROJECT / "src" / TRANSPORT)}
        records = list(descriptors(old_matrix))
        drift = [{"before": row, "after": identity(Path(row["path"])) if Path(row["path"]).is_file() else None}
                 for row in records if not Path(row["path"]).is_file() or
                 digest(Path(row["path"])) != row["sha256"].upper()]
        check("only transport source descriptor drifted since v44",
              {row["before"]["path"] for row in drift} == changed)
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": len(records), "drift": drift}
        freeze = LEDGER / ("progress-before-v45-" + audit.name.removeprefix("sync-audit-") + ".json")
        check("progress remains frozen until independent verification",
              digest(freeze) == old_matrix["checkpoint"]["progress"]["sha256"].upper() ==
              digest(PROJECT / "tools/sync_implementation_progress.json"))
        report["progressFreeze"] = identity(freeze)
        protection_path = LEDGER / "protection-authored-audio-order-v45-final.json"
        prior_path = LEDGER / "protection-checkpoint-v44-final.json"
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
        check("one change and no added or removed product sources", len(current) == 281 and
              current.keys() == old_sources.keys() and
              {path for path in current if current[path] != old_sources[path]} == changed)
        proof_path = LEDGER / "authored-audio-order-barrier-review-20261010-1936/result.json"
        proof = bind(proof_path)
        check("proof scope and terminal count", proof["passed"] and not proof["nativeUnityExecution"] and
              not proof["deployed"] and proof["semanticDenominator"] is None and proof["terminalItems"] == 0)
        for row in descriptors(proof):
            verify(row)
        before = LEDGER / "audio-order-barrier-before-src-20261010-193124-025"
        frozen = {str(PROJECT / "src" / path.name): digest(path) for path in before.glob("*.cs")}
        check("complete V44 source freeze", frozen == old_sources)
        raw_runs = []
        for label, source, failures in (("before", before, 5), ("after", PROJECT / "src", 0)):
            row = proof[label]
            actual = read_run(Path(row["manifest"]["path"]).parent, source, failures, 338)
            check("raw matched run " + label, actual["raw"] == row["raw"] and
                  [list(case) for case in actual["cases"]] == row["cases"])
            raw_runs.append(actual)
        check("same 338 cases", [name for _, name in raw_runs[0]["cases"]] ==
              [name for _, name in raw_runs[1]["cases"]])
        check("five exact source-derived counterexamples",
              {name for status, name in raw_runs[0]["cases"] if status == "FAIL"} == BEFORE_FAILURES)
        check("unchanged protocol and wire format",
              digest(before / "EtgMultiplayerProtocol.cs") == digest(PROJECT / "src/EtgMultiplayerProtocol.cs") and
              digest(before / "EtgMultiplayerAuthoredAudioDelivery.cs") ==
              digest(PROJECT / "src/EtgMultiplayerAuthoredAudioDelivery.cs") and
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
        check("seven distinct compiled mutants", len(mutants) == len({row["label"] for row in mutants}) == 7)
        for row in mutants:
            cases = cases_from(exact(Path(row["stdout"]["path"])), row["failures"], 338)
            command = [row["source"]["path"] if arg == row["original"]["path"] else
                       "-out:" + row["artifact"]["path"] if arg.startswith("-out:") else arg
                       for arg in raw_runs[1]["raw"]["command"]]
            check("compiled mutant " + row["label"], row["compileExit"] == 0 and row["testExit"] == 1 and
                  row["command"] == command and row["source"]["sha256"] != row["original"]["sha256"] and
                  ("FAIL", row["expectedFailure"]) in cases)
        tool = bind(LEDGER / "audit-tests-authored-audio-order-v45-final/result.json")
        for row in descriptors(tool):
            verify(row)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("276 raw tool tests", tool["exit"] == 0 and not tool["nativeRuntime"] and
              len(names) == 276 and "Ran 276 tests" in text and text.rstrip().endswith("OK"))
        for prefix, count in (("recovery", 30), ("recovery-plugin", 114),
                              ("recovery-coin-grant", 51), ("recovery-coin-snapshot", 80)):
            directory = LEDGER / (prefix + "-authored-audio-order-v45-controls")
            result, cases = read_control(directory, count, 0)
            bind(directory / "result.json")
            check("raw controls " + prefix, len(cases) == count and result["testExit"] == 0)
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings retained", old.keys() <= new.keys() and
              all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        added = {key: row["seedStatus"] for key, row in new.items() if key not in old}
        check("only event-order finding added", len(added) == 1 and
              set(added.values()) == {"pending_event_position_barrier_native_acceptance_open"})
        check("source-only audit ceiling", all(row["verificationLevel"] == "source_evidence" for row in new.values()))
        state = audio_lifecycle_order_state({key: exact(PROJECT / "src" / value) for key, value in AUDIO_PLAYBACK_FILES.items()})
        check("bounded event-order source state", state["state"] == "pending_event_position_barrier_native_acceptance_open"
              and state["verificationCeiling"] == "source_evidence")
        safety_path = LEDGER / "readonly-launch-verification-20261010-191705-987/result.json"
        safety = bind(safety_path)
        check("readonly gate historical verification is bounded", safety["status"] == "PASS" and
              len(safety["checks"]) == 311 and all(isinstance(row, str) for row in safety["checks"]) and
              safety["launched"] == 0 and not safety["nativeIsolationProven"])
        for record in safety["identities"]:
            verify(record)
        for directory, failures in (("readonly-launch-before-matched-20261010-190426-442", 2),
                                    ("readonly-launch-after-20261010-190506-790", 0)):
            gate = bind(LEDGER / directory / "result.json")
            for record in descriptors(gate):
                verify(record)
            for record in gate["inputs"]:
                verify({"path": record["frozen"], "sha256": record["sha256"]})
            check("matched readonly gate " + directory, gate["failures"] == failures and
                  gate["checks"] == len(gate["cases"]) == 8 and
                  sum(not row["pass"] for row in gate["cases"]) == failures and
                  gate["launched"] == 0 and not gate["formalSaveAccess"])
            if failures == 0:
                check("all current launch flags stop before resource allocation",
                      all(row["resourceReached"] == 0 for row in gate["cases"]))
        compile_only = load(PROJECT / "build/real-play-20261010-190954-998/result.json")
        check("actual compile-only stays non-native",
              compile_only["status"] == "COMPILE_ONLY" and compile_only["launched"] == 0 and
              not compile_only["saveChangesAllowed"])
        contract_path = LEDGER / "audio-pose-native-contract-20261010-192636-574/result.json"
        contract = bind(contract_path)
        for record in descriptors(contract):
            verify(record)
        check("ten genuine managed IL contracts, not native execution",
              contract["compileExit"] == contract["testExit"] == 0 and
              not contract["nativeUnityExecution"] and
              len(cases_from(exact(contract_path.parent / "run.log"), 0, 10)) == 10)
        for name in ("AuthoredAudioPoseNativeContractTests.cs", "test_authored_audio_pose_native_contract.ps1"):
            check("current native-contract input " + name,
                  digest(PROJECT / "tests" / name) == digest(contract_path.parent / name))
        report.update(currentBuild=identity(build_path), currentRoute=identity(route_path), sourceCount=281,
                      orderProof=identity(proof_path), orderState=state,
                      readonlyGate=identity(safety_path), poseContract=identity(contract_path),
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
            PROJECT / "tests/test_authored_audio_order_barrier_review.py",
            PROJECT / "tests/test_authored_audio_lifecycle_review.py",
            PROJECT / "tests/test_authored_audio_transport_review.py", PROJECT / "tests/test_authored_audio_review.py",
            PROJECT / "tests/test_recovery_durability_review.py", PROJECT / "tools/sync_audit/pipeline.py")]
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
