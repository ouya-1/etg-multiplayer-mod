"""Executable audit-tool checks. Does not compile or execute the product."""
import argparse
from datetime import datetime
import json
from pathlib import Path
import subprocess
import sys

from audit import digest, file_record, write_json
from graph import rows


def run_logged(out, project, name, command, expected=0):
    result = subprocess.run(command, cwd=project, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log = out / (name + ".log")
    log.write_bytes(result.stdout)
    record = {"command": command, "cwd": str(project), "exitCode": result.returncode,
              "expectedExitCode": expected, "log": file_record(log, "audit_test_log")}
    if result.returncode != expected:
        raise RuntimeError("Command failed: " + name + "; see " + str(log))
    return record


def validate(out, project):
    report = {"scope": "audit_tool_tests_only_not_product_acceptance", "commands": [], "assertions": [],
              "started": datetime.now().astimezone().isoformat(), "status": "RUNNING"}
    target = out / "tool-validation.json"
    write_json(target, report)
    checks = report["assertions"]

    def check(name, condition, evidence=None):
        checks.append({"name": name, "passed": bool(condition), "evidence": evidence})
        if not condition:
            raise AssertionError(name)

    try:
        report["commands"].append(run_logged(out, project, "unit-tests",
            [sys.executable, "-m", "unittest", "discover", "-s", "etg-test-lab/support/sync_audit", "-p", "test_*.py", "-v"]))
        fixture = project / "etg-test-lab/support/sync_audit/fixtures"
        report["commands"].append(run_logged(out, project, "fixture-build",
            ["dotnet", "build", str(fixture / "Fixture.csproj"), "--nologo"]))
        work = out / ("tool-tests-" + datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
        work.mkdir()
        mutation_root = work / "fixture"
        (mutation_root / "src").mkdir(parents=True)
        original = fixture / "src/Fixture.cs"
        copy = mutation_root / "src/Fixture.cs"
        copy.write_bytes(original.read_bytes())
        managed = project.parent / "EtG_Data/Managed"
        config = {"project": str(mutation_root),
                  "assemblies": [{"path": str(fixture / "bin/Debug/net8.0/Fixture.dll"), "bodies": True}],
                  "sourceReferences": [str(managed / (name + ".dll")) for name in ("mscorlib", "System", "System.Core")]}
        config_path = work / "config.json"
        write_json(config_path, config)
        analyzer = project / "tools/sync_audit/bin/Debug/net8.0/AuditScan.dll"
        for variant in ("first", "repeat"):
            report["commands"].append(run_logged(out, project, "scanner-" + variant,
                ["dotnet", str(analyzer), str(config_path), str(work / variant)]))
        first = list(rows(work / "first/code-inventory.jsonl"))
        edges = list(rows(work / "first/code-relations.jsonl"))
        problems = list(rows(work / "first/code-unresolved.jsonl"))
        ids = {x["id"] for x in first}
        check("all_relation_origins_exist", all(x["from"] in ids for x in edges))
        lambdas = [x for x in first if x.get("anonymous")]
        check("distinct_lambda_identities", len(lambdas) == 2 and len({x["id"] for x in lambdas}) == 2)
        check("anonymous_dispatch_uncertainty_preserved",
              {x["id"] for x in lambdas} == {x["subject"] for x in problems if x["kind"] == "anonymous_delegate_dispatch"})
        check("accessor_and_delegate_nodes_exist", any(x.get("name", "").endswith("Count.get") for x in first) and
              any(x.get("name") == "AuditFixture.Child.LocalHandler" and x["kind"] == "source_namedtype" for x in first))
        check("no_scanner_or_source_binding_failures", not any(x["kind"] in ("assembly_parse_failure", "source_binding_error") for x in problems))
        for kind in ("inherits", "implements", "event_subscribe", "event_unsubscribe", "delegate_target",
                     "state_write", "subscription_handler"):
            check("structured_" + kind, any(x["kind"] == kind for x in edges))
        check("channel_route_bound", any(x["kind"] == "source_constant_use" and x.get("context") == "CaseSwitchLabel" for x in first))
        check("nonfinite_constants_preserved", any(isinstance(x.get("constant"), dict) and "nonfinite" in x["constant"] for x in first))
        for name in ("code-inventory.jsonl", "code-relations.jsonl", "code-unresolved.jsonl"):
            check("deterministic_" + name, digest(work / "first" / name) == digest(work / "repeat" / name))
        before = digest(copy)
        text = copy.read_text()
        check("mutation_precondition", "Value = 7;" in text)
        copy.write_text(text.replace("Value = 7;", "Value = 9;"), encoding="utf-8")
        report["commands"].append(run_logged(out, project, "scanner-mutated",
            ["dotnet", str(analyzer), str(config_path), str(work / "mutated")]))
        mutated = list(rows(work / "mutated/code-inventory.jsonl"))
        old_versions = {x["version"] for x in first if x["kind"] == "source_method"}
        new_versions = {x["version"] for x in mutated if x["kind"] == "source_method"}
        check("source_mutation_invalidates_version", old_versions != new_versions,
              {"beforeHash": before, "afterHash": digest(copy), "beforeVersion": sorted(old_versions), "afterVersion": sorted(new_versions)})
        mutation_edges = list(rows(work / "mutated/code-relations.jsonl"))
        check("mutation_changes_corresponding_state_write", any(x["kind"] == "state_write" and x["evidence"].get("text") == "Value = 9" for x in mutation_edges))
        bad = {**config, "assemblies": [{"path": str(work / "missing.dll"), "bodies": True}]}
        bad_path = work / "missing-config.json"
        write_json(bad_path, bad)
        report["commands"].append(run_logged(out, project, "scanner-negative",
            ["dotnet", str(analyzer), str(bad_path), str(work / "negative")], expected=1))
        check("failed_input_not_silently_dropped", any(x["kind"] == "assembly_parse_failure" for x in rows(work / "negative/code-unresolved.jsonl")))
        check("original_fixture_unchanged", digest(original) == before and "Value = 7;" in original.read_text())
        report["status"] = "PASS"
    except Exception as error:
        report["status"] = "FAIL"
        report["error"] = repr(error)
        raise
    finally:
        report["finished"] = datetime.now().astimezone().isoformat()
        write_json(target, report)
    print(json.dumps({"status": report["status"], "assertions": len(checks)}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--project", type=Path, default=Path(__file__).resolve().parents[2])
    args = parser.parse_args()
    validate(args.out.resolve(), args.project.resolve())
