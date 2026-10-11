"""Independently bind audio storage transport and full DLL entry to the v42 audit."""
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
from test_authored_audio_transport_review import read_run, read_route, cases_from, CHANGED, DELIVERY, TRANSPORT
from test_recovery_durability_review import read_run as read_control
import pipeline
from audit import protected_files


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-122702-655"
    out = LEDGER / ("audit-integration-v42-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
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
        matrix = LEDGER / "matrix-v41.json"
        check("prior matrix identity", digest(matrix) ==
              "1C608BBCDA68C21482D837D9B4969FBABCE799527F16C3F296723F2EDCF972BE")
        old_matrix = load(matrix)
        changed_sources = {str(PROJECT / "src" / name) for name in CHANGED}
        added_sources = {str(PROJECT / "src" / name) for name in (DELIVERY, TRANSPORT)}
        drift = []
        records = list(descriptors(old_matrix))
        for record in records:
            path = Path(record["path"])
            if not path.is_file() or digest(path) != record["sha256"].upper():
                drift.append({"before": record, "after": identity(path) if path.is_file() else None})
        check("only five intended sources drifted since v41",
              {row["before"]["path"] for row in drift} == changed_sources)
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": len(records), "drift": drift}
        freeze = LEDGER / "progress-before-v42-20261010-133107-829.json"
        check("progress remained frozen through audit verification", digest(freeze) ==
              old_matrix["checkpoint"]["progress"]["sha256"].upper() ==
              digest(PROJECT / "tools/sync_implementation_progress.json"))
        protection_path = LEDGER / "protection-authored-audio-transport-v42-final.json"
        prior_path = LEDGER / "protection-checkpoint-v41-final.json"
        protection, prior = bind(protection_path), load(prior_path)
        check("original protection counts", protection["checked"] == prior["checked"] == 27275
              and len(protection["editableChanges"]) == 50)
        prior_editable = {row["path"] for row in prior["editableChanges"]}
        current_editable = {row["path"] for row in protection["editableChanges"]}
        check("only world source added to baseline editable differences", prior_editable <= current_editable and
              current_editable - prior_editable == {str(PROJECT / "src/EtgMultiplayerWorld.cs")})
        check("exact historical deleted paths", len(protection["violations"]) == 92 and
              sorted(protection["violations"], key=lambda row: row["path"]) ==
              sorted(prior["violations"], key=lambda row: row["path"]) and
              all(row["after"] is None and not Path(row["path"]).exists() for row in protection["violations"]))
        for row in protection["editableChanges"]:
            verify({"path": row["path"], "sha256": row["after"]})
        report["protectionComparison"] = {"current": identity(protection_path), "previous": identity(prior_path),
            "rawExit": 1, "historicalDeletedPaths": 92, "newDifferences": 0,
            "scope": "Exact historical deletions only; no expanded exception."}
        inputs = bind(audit / "inputs.json")
        check("all frozen inputs still match", not pipeline.changed_inputs(inputs))
        known = {row["path"] for row in inputs["files"]}
        check("no new protected inputs", all(str(path) in known for path in protected_files(PROJECT)))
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
        check("pipeline tools identities", hashes == manifest["tools"])
        execution = bind(audit / "pipeline-execution.json")
        runs = execution["history"] + [execution]
        check("two completed pipeline invocations", len(runs) == 2 and all(run.get("finished") for run in runs))
        for run in runs:
            check("build plus seven stages", len(run["commands"]) == 8 and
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
                check("exact reusable stage " + stage, manifest["stages"][stage] == old_stages[stage] and
                      pipeline.cached_stage_valid(previous, stage, old_stages[stage], key))
        current = {str(path.resolve()): digest(path) for path in (PROJECT / "src").glob("*.cs")}
        old_sources = {row["path"]: row["sha256"].upper() for row in old_matrix["checkpoint"]["currentSources"]}
        check("two added delivery files and five changed sources", current.keys() - old_sources.keys() == added_sources and
              old_sources.keys() <= current.keys() and
              {path for path in old_sources if current[path] != old_sources[path]} == changed_sources)
        build = bind(LEDGER / "build-authored-audio-transport-route-v42/result.json")
        for record in descriptors(build):
            verify(record)
        check("280 current audited genuine API sources", build["compileExit"] == 0 and
              not build["nativeRuntime"] and len(current) == 280 and current ==
              {row["path"]: row["sha256"].upper() for row in inputs["files"]
               if row["role"] == "current_product_source"} ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]})
        report["sourceCount"] = len(current)
        proof = bind(LEDGER / "authored-audio-transport-review-v42-final/result.json")
        check("matched proof boundaries", proof["passed"] and proof["checks"] == 269 and
              proof["beforeFailures"] == 53 and
              proof["afterFailures"] == 0 and len(proof["compiledMutations"]) == 27 and
              proof["protocol"] == 126 and proof["previousProtocol"] == 125 and proof["productSourceCount"] == 280 and
              proof["routeChecks"] == 42 and proof["routeBeforeFailures"] == 12 and proof["routeAfterFailures"] == 0 and
              proof["nativeIlSites"] == 4 and proof["nativeListenerStartBinding"] and
              not proof["nativeUnityExecution"] and not proof["deployed"] and proof["audioItemsClosed"] == 0)
        check("source-only storage finding with route counterexample",
              [row["state"] for row in proof["sourceStates"]] == [
                  "original_journal_without_peer_delivery", "unrecognized", "bounded_peer_storage_only_playback_open"] and
              all(row["verificationCeiling"] == "source_evidence" for row in proof["sourceStates"]))
        for record in descriptors(proof):
            verify(record)
        before = LEDGER / "authored-audio-transport-before-src-20261010-125414-324"
        raw_runs = []
        check("two matched runs retained", len(proof["runs"]) == 2)
        for row, source, failures in zip(proof["runs"], (before, PROJECT / "src"), (53, 0)):
            actual = read_run(Path(row["manifest"]["path"]).parent, source, failures)
            check("raw run and exact extraction " + str(source), actual["raw"] == row["raw"] and
                  [list(case) for case in actual["cases"]] == row["cases"])
            raw_runs.append(actual)
        check("same 269 cases", all([name for _, name in row["cases"]] ==
              [name for _, name in raw_runs[0]["cases"]] for row in raw_runs))
        before_inputs, after_inputs = [
            {path.name: digest(path) for path in (Path(run["manifest"]["path"]).parent / "inputs").glob("*")
             if path.suffix in (".cs", ".ps1") and path.name != "ProductHook.cs"} for run in raw_runs]
        check("matched fixture with two additions and capture/integration/protocol changes",
              after_inputs.keys() - before_inputs.keys() == {Path(path).name for path in added_sources} and
              before_inputs.keys() <= after_inputs.keys() and
              {name for name in before_inputs if before_inputs[name] != after_inputs[name]} ==
              {"EtgMultiplayerAuthoredAudioCapture.cs", "EtgMultiplayerMod.cs", "EtgMultiplayerProtocol.cs"})
        frozen = {path.name: digest(path) for path in before.glob("*.cs")}
        check("full 278 source freeze and two additions", len(frozen) == 278 and
              frozen.keys() == {Path(path).name for path in old_sources} and
              {path for path in old_sources if frozen[Path(path).name] != current[path]} == changed_sources)
        for directory, revision in ((before, 125), (PROJECT / "src", 126)):
            check("explicit protocol " + str(revision), re.search(rf"Revision\s*=\s*{revision}\s*;",
                  (directory / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")) is not None)
        route_before = LEDGER / "authored-audio-route-before-src-20261010-131346-006"
        route_sources = {path.name: digest(path) for path in route_before.glob("*.cs")}
        check("full route freeze differs only at world allowlist", len(route_sources) == 280 and
              route_sources.keys() == {Path(path).name for path in current} and
              {Path(path).name for path in current if route_sources[Path(path).name] != current[path]} ==
              {"EtgMultiplayerWorld.cs"})
        old_world = (route_before / "EtgMultiplayerWorld.cs").read_text(encoding="utf-8-sig")
        new_world = (PROJECT / "src/EtgMultiplayerWorld.cs").read_text(encoding="utf-8-sig")
        route_line = "                || type == AuthoredAudioDeliveryWire.Message || type == AuthoredAudioDeliveryWire.AckMessage\n"
        check("one exact world route repair", new_world.count(route_line) == 1 and new_world.replace(route_line, "") == old_world)
        old_build_path = LEDGER / "build-authored-audio-transport-v42/result.json"
        old_build = bind(old_build_path)
        check("before route DLL compiled full frozen source set", old_build["compileExit"] == 0 and
              not old_build["nativeRuntime"] and
              {Path(row["path"]).name: row["sha256"].upper() for row in old_build["sources"]} == route_sources)
        for record in old_build["references"] + [old_build[key] for key in ("compiler", "artifact", "log", "response")]:
            verify(record)
        check("two route runs retained", len(proof["routes"]) == 2)
        route_runs = []
        for row, build_path, failures in zip(proof["routes"], (old_build_path, LEDGER /
                "build-authored-audio-transport-route-v42/result.json"), (12, 0)):
            actual = read_route(Path(row["manifest"]["path"]).parent, build_path, failures)
            check("raw full DLL route " + str(build_path), actual["raw"] == row["raw"] and
                  [list(case) for case in actual["cases"]] == row["cases"])
            route_runs.append(actual)
        check("same 42 static entry cases", [name for _, name in route_runs[0]["cases"]] ==
              [name for _, name in route_runs[1]["cases"]])
        for row in proof["compiledMutations"]:
            text = Path(row["testLog"]["path"]).read_text(encoding="utf-8-sig")
            cases = cases_from(text, row["failures"])
            check("compiled mutant " + row["label"], row["compileExit"] == 0 and row["testExit"] == 1 and
                  len(cases) == len({name for _, name in cases}) == 269 and
                  ("FAIL", row["expectedFailure"]) in cases and
                  sum(state == "FAIL" for state, _ in cases) == row["failures"] and
                  f"SUMMARY checks=269 failures={row['failures']} nativeUnityExecution=false" in text)
        tool = bind(LEDGER / "audit-tests-authored-audio-transport-v42-exact/result.json")
        for record in descriptors(tool):
            verify(record)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("254 raw tool tests", tool["exit"] == 0 and not tool["nativeRuntime"] and len(names) == 254 and
              "Ran 254 tests" in text and text.rstrip().endswith("OK"))
        for directory, count in (("recovery-authored-audio-transport-v42-controls", 30),
                                 ("recovery-plugin-authored-audio-transport-v42-controls", 114),
                                 ("recovery-coin-grant-authored-audio-transport-v42-controls", 51),
                                 ("recovery-coin-snapshot-authored-audio-transport-v42-controls", 80)):
            result, cases = read_control(LEDGER / directory, count, 0)
            bind(LEDGER / directory / "result.json")
            check("raw controls " + directory, len(cases) == count and result["testExit"] == 0)
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings retained", old.keys() <= new.keys() and
              all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        added = {key: row["seedStatus"] for key, row in new.items() if key not in old}
        check("only storage transport finding added", len(added) == 1 and
              set(added.values()) == {"bounded_peer_storage_only_playback_open"})
        check("source-only ceiling", all(row["verificationLevel"] == "source_evidence" for row in new.values()))
        report["findings"] = [{"id": key, "before": old.get(key, {}).get("seedStatus"), "after": new[key]["seedStatus"]}
                              for key in sorted(new)]
        report["counts"] = {"previous": load(previous / "audit-validation.json")["counts"], "current": validation["counts"]}
        report["status"] = "PASS"
    except Exception as error:
        report["status"], report["error"] = "FAIL", repr(error)
        raise
    finally:
        report["script"] = identity(Path(__file__).resolve())
        report["helpers"] = [identity(path) for path in (LEDGER / "verify-audit-v29.py",
            PROJECT / "tests/test_authored_audio_transport_review.py", PROJECT / "tests/test_authored_audio_review.py",
            PROJECT / "tests/test_recovery_durability_review.py", PROJECT / "tools/sync_audit/pipeline.py")]
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
