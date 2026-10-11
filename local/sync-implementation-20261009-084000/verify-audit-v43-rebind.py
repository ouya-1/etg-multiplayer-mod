"""Independently bind audio playback and reentrant scope fixes to the v43 audit."""
import argparse
from datetime import datetime
import hashlib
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
from test_authored_audio_playback_review import read_run, read_route, cases_from, DELIVERY, TRANSPORT, PLAYBACK
from test_recovery_durability_review import read_run as read_control
import pipeline
from audit import protected_files


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--audit", type=Path, required=True)
    parser.add_argument("--build", type=Path, required=True)
    parser.add_argument("--route", type=Path, required=True)
    args = parser.parse_args()
    audit = args.audit.resolve()
    previous = PROJECT / "local/sync-audit-20261010-133107-829"
    out = LEDGER / ("audit-integration-v43-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
    out.mkdir()
    report = {"status": "RUNNING", "command": [sys.executable, *sys.argv],
              "checks": [], "identities": [], "itemsClosed": 0, "nativeExecuted": False}

    def check(name, condition):
        report["checks"].append({"name": name, "passed": bool(condition)})
        assert condition, name

    def verify(record):
        path = Path(record["path"])
        if path == PROJECT / "tools/sync_implementation.ps1" and record["sha256"].upper() == old_runner_hash:
            check("exact historical runner bytes " + str(path), record["size"] == 36638 and
                  digest(historical_runner) == old_runner_hash and historical_runner.stat().st_size == 36638)
            return
        check("identity " + str(path), path.is_file() and digest(path) == record["sha256"].upper()
              and ("size" not in record or path.stat().st_size == record["size"]))

    def bind(path):
        report["identities"].append(identity(path))
        return load(path)

    try:
        # Reconstruct only the known cleanup-only delta, never the live tool or a historical manifest.
        old_runner_hash = "0702E711EE0276155B3181E01EAEEC6DB9196E4DDFE931A43723EB6EDA55F194"
        runner = PROJECT / "tools/sync_implementation.ps1"
        current_runner = runner.read_bytes()
        check("current runner matches audited cleanup version", digest(runner) ==
              "0CA4DE5B4E340CCAC570BD01DF0CA55D718C7B2AEEAD02726A7978A3C5C32E8D")
        old_runner = current_runner.replace(b", 'cleanup'", b"")
        start = old_runner.index(b"function FinishAuditStorage {")
        end = old_runner.index(b"if ($Action -eq 'checkpoint') {", start)
        old_runner = (old_runner[:start] + old_runner[end:]).replace(b"    FinishAuditStorage\r\n", b"").replace(
            b"    FinishAuditStorage\n", b"")
        check("reconstructed historical runner exact SHA256 and size", len(old_runner) == 36638 and
              hashlib.sha256(old_runner).hexdigest().upper() == old_runner_hash)
        historical_runner = out / "historical-sync_implementation.ps1"
        with historical_runner.open("xb") as stream:
            stream.write(old_runner)
        report["identities"].extend([identity(historical_runner), identity(runner)])
        report["historicalRunnerResolution"] = {
            "originalPath": str(runner), "originalSha256": old_runner_hash,
            "exactBytes": identity(historical_runner), "executed": False,
            "scope": "Historical build runner only; current audit/tool identity remains strict."}
        failed = LEDGER / "audit-integration-v43-20261010-160551-859773/result.json"
        check("original integration failure retained", bind(failed)["status"] == "FAIL")
        matrix = LEDGER / "matrix-v42.json"
        check("prior matrix identity", digest(matrix) ==
              "36472AFB554FD051DFFC429138D597DD3CD175FF745AAE8C3CD796C34DBB582C")
        old_matrix = load(matrix)
        changed_sources = {str(PROJECT / "src" / name) for name in (DELIVERY, TRANSPORT)}
        added_sources = {str(PROJECT / "src" / PLAYBACK)}
        drift = []
        records = list(descriptors(old_matrix))
        for record in records:
            path = Path(record["path"])
            if not path.is_file() or digest(path) != record["sha256"].upper():
                drift.append({"before": record, "after": identity(path) if path.is_file() else None})
        check("only two intended sources drifted since v42",
              {row["before"]["path"] for row in drift} == changed_sources)
        report["priorMatrix"] = {"identity": identity(matrix), "descriptorsChecked": len(records), "drift": drift}
        freeze = LEDGER / "progress-before-v43-20261010-154341-851.json"
        check("progress remained frozen through audit verification", digest(freeze) ==
              old_matrix["checkpoint"]["progress"]["sha256"].upper() ==
              digest(PROJECT / "tools/sync_implementation_progress.json"))
        protection_path = LEDGER / "protection-authored-audio-playback-v43-final.json"
        prior_path = LEDGER / "protection-checkpoint-v42-final.json"
        protection, prior = bind(protection_path), load(prior_path)
        check("original protection counts", protection["checked"] == prior["checked"] == 27275
              and len(protection["editableChanges"]) == 50)
        prior_editable = {row["path"] for row in prior["editableChanges"]}
        current_editable = {row["path"] for row in protection["editableChanges"]}
        check("baseline editable difference paths unchanged", prior_editable == current_editable)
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
        check("one added playback file and two changed sources", current.keys() - old_sources.keys() == added_sources and
              old_sources.keys() <= current.keys() and
              {path for path in old_sources if current[path] != old_sources[path]} == changed_sources)
        build_path = LEDGER / "build-authored-audio-playback-scope-v43/result.json"
        build = bind(build_path)
        for record in descriptors(build):
            verify(record)
        check("281 current audited genuine API sources", build["compileExit"] == 0 and
              not build["nativeRuntime"] and len(current) == 281 and current ==
              {row["path"]: row["sha256"].upper() for row in inputs["files"]
               if row["role"] == "current_product_source"} ==
              {row["path"]: row["sha256"].upper() for row in build["sources"]})
        report["sourceCount"] = len(current)
        fresh = bind(args.build.resolve())
        for record in descriptors(fresh):
            verify(record)
        check("fresh current-tool genuine API build", fresh["compileExit"] == 0 and
              not fresh["nativeRuntime"] and fresh["runner"] == identity(runner) and
              all(fresh[key] == build[key] for key in ("sources", "references", "compiler")))
        old_response = Path(build["response"]["path"]).read_text(encoding="utf-8-sig").splitlines()
        new_response = Path(fresh["response"]["path"]).read_text(encoding="utf-8-sig").splitlines()
        check("same compile options except fresh output path",
              [line for line in old_response if not line.startswith('"-out:')] ==
              [line for line in new_response if not line.startswith('"-out:')])
        fresh_route = read_route(args.route.resolve(), args.build.resolve(), 0)
        bind(args.route.resolve() / "result.json")
        check("fresh full-DLL route passes all 42 cases", len(fresh_route["cases"]) == 42)
        report["currentBuild"] = identity(args.build.resolve())
        report["currentRoute"] = identity(args.route.resolve() / "result.json")
        proof = bind(LEDGER / "authored-audio-playback-review-v43-final/result.json")
        check("matched proof boundaries", proof["passed"] and proof["checks"] == 303 and
              proof["beforeFailures"] == 34 and proof["scopeBeforeFailures"] == 4 and
              proof["afterFailures"] == 0 and len(proof["compiledMutations"]) == 23 and
              proof["protocol"] == 126 and proof["protocolUnchanged"] and proof["productSourceCount"] == 281 and
              proof["routeChecks"] == 42 and
              proof["nativeIlSites"] == 4 and proof["nativeListenerStartBinding"] and
              not proof["nativeUnityExecution"] and not proof["deployed"] and proof["audioItemsClosed"] == 0)
        check("source-only playback finding with intermediate scope counterexample",
              [proof[key]["state"] for key in ("before", "scopeBefore", "current")] == [
                  "original_peer_storage_without_playback", "playback_without_reentrant_scope_fences",
                  "bounded_playback_native_acceptance_open"] and
              all(proof[key]["verificationCeiling"] == "source_evidence" for key in ("before", "scopeBefore", "current")))
        for record in descriptors(proof):
            verify(record)
        before = LEDGER / "authored-audio-playback-before-src-20261010-135922-854"
        middle = LEDGER / "authored-audio-playback-scope-before-src-20261010-142750-953"
        raw_runs = []
        check("three matched runs retained", len(proof["runs"]) == 3)
        for row, source, failures in zip(proof["runs"], (before, middle, PROJECT / "src"), (34, 4, 0)):
            actual = read_run(Path(row["manifest"]["path"]).parent, source, failures,
                              PROJECT / "src" if source == middle else None)
            check("raw run and exact extraction " + str(source), actual["raw"] == row["raw"] and
                  [list(case) for case in actual["cases"]] == row["cases"])
            raw_runs.append(actual)
        check("same 303 cases", all([name for _, name in row["cases"]] ==
              [name for _, name in raw_runs[0]["cases"]] for row in raw_runs))
        before_inputs, middle_inputs, after_inputs = [
            {path.name: digest(path) for path in (Path(run["manifest"]["path"]).parent / "inputs").glob("*")
             if path.suffix in (".cs", ".ps1") and path.name != "ProductHook.cs"} for run in raw_runs]
        check("matched fixture with one addition and delivery/transport changes",
              after_inputs.keys() - before_inputs.keys() == {Path(path).name for path in added_sources} and
              before_inputs.keys() <= after_inputs.keys() and
              {name for name in before_inputs if before_inputs[name] != after_inputs[name]} ==
              {DELIVERY, TRANSPORT})
        check("intermediate matched fixture differs only at transport",
              middle_inputs.keys() == after_inputs.keys() and
              {name for name in middle_inputs if middle_inputs[name] != after_inputs[name]} == {TRANSPORT})
        frozen = {path.name: digest(path) for path in before.glob("*.cs")}
        check("full 280 source freeze and one addition", len(frozen) == 280 and
              frozen.keys() == {Path(path).name for path in old_sources} and
              all(frozen[Path(path).name] == old_sources[path] for path in old_sources))
        middle_sources = {path.name: digest(path) for path in middle.glob("*.cs")}
        check("full 281 intermediate sources differ only at transport", len(middle_sources) == 281 and
              middle_sources.keys() == {Path(path).name for path in current} and
              {Path(path).name for path in current if middle_sources[Path(path).name] != current[path]} == {TRANSPORT})
        protocol = "EtgMultiplayerProtocol.cs"
        check("protocol byte-identical 126", frozen[protocol] == middle_sources[protocol] ==
              digest(PROJECT / "src" / protocol) and
              re.search(r"Revision\s*=\s*126\s*;", (PROJECT / "src" / protocol).read_text(encoding="utf-8-sig")) is not None)
        row = proof["route"]
        actual = read_route(Path(row["manifest"]["path"]).parent, build_path, 0)
        check("raw full DLL static route with 42 cases", len(actual["cases"]) == 42 and
              actual["raw"] == row["raw"] and [list(case) for case in actual["cases"]] == row["cases"])
        for row in proof["compiledMutations"]:
            text = Path(row["testLog"]["path"]).read_text(encoding="utf-8-sig")
            cases = cases_from(text, row["failures"], 303)
            check("compiled mutant " + row["label"], row["compileExit"] == 0 and row["testExit"] == 1 and
                  len(cases) == len({name for _, name in cases}) == 303 and
                  ("FAIL", row["expectedFailure"]) in cases and
                  sum(state == "FAIL" for state, _ in cases) == row["failures"] and
                  f"SUMMARY checks=303 failures={row['failures']} nativeUnityExecution=false" in text)
        tool = bind(LEDGER / "audit-tests-authored-audio-playback-v43/result.json")
        for record in descriptors(tool):
            verify(record)
        text = Path(tool["log"]["path"]).read_text(encoding="utf-8-sig")
        names = re.findall(r"^(test_\w+) \(([^)]+)\) \.\.\.", text, re.MULTILINE)
        check("262 raw tool tests", tool["exit"] == 0 and not tool["nativeRuntime"] and len(names) == 262 and
              "Ran 262 tests" in text and text.rstrip().endswith("OK"))
        for directory, count in (("recovery-authored-audio-playback-v43-controls", 30),
                                 ("recovery-plugin-authored-audio-playback-v43-controls", 114),
                                 ("recovery-coin-grant-authored-audio-playback-v43-controls", 51),
                                 ("recovery-coin-snapshot-authored-audio-playback-v43-controls", 80)):
            result, cases = read_control(LEDGER / directory, count, 0)
            bind(LEDGER / directory / "result.json")
            check("raw controls " + directory, len(cases) == count and result["testExit"] == 0)
        old, new = (findings(root / "findings.jsonl") for root in (previous, audit))
        check("all prior findings retained", old.keys() <= new.keys() and
              all(old[key]["seedStatus"] == new[key]["seedStatus"] for key in old))
        added = {key: row["seedStatus"] for key, row in new.items() if key not in old}
        check("only bounded playback finding added", len(added) == 1 and
              set(added.values()) == {"bounded_playback_native_acceptance_open"})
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
        report["helpers"] = [identity(path) for path in (LEDGER / "verify-audit-v29.py", LEDGER / "verify-audit-v43.py",
            PROJECT / "tests/test_authored_audio_playback_review.py",
            PROJECT / "tests/test_authored_audio_transport_review.py", PROJECT / "tests/test_authored_audio_review.py",
            PROJECT / "tests/test_recovery_durability_review.py", PROJECT / "tools/sync_audit/pipeline.py")]
        with (out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
            stream.write("\n")
        print(json.dumps({"status": report["status"], "out": str(out)}), flush=True)


if __name__ == "__main__":
    main()
