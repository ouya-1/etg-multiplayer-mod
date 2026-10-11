"""Offline stage DAG with content-based invalidation and a frozen-input guard."""
from __future__ import annotations

import argparse
from datetime import datetime
import importlib.metadata
import json
from pathlib import Path
import shutil
import subprocess
import sys

from audit import canonical, digest, protected_files, stable_id, write_json


STAGES = {
    "code": ([], ["AuditScan.cs", "AuditScan.csproj"], ["code-inventory.jsonl", "code-relations.jsonl", "code-unresolved.jsonl"]),
    "resources": ([], ["audit.py", "resources.py"], ["resource-inventory.jsonl", "resource-relations.jsonl",
                    "resource-unresolved.jsonl", "resource-details.jsonl", "resource-scan.json"]),
    "derive": (["resources"], ["derive.py"], ["derived-inventory.jsonl", "derived-relations.jsonl",
               "derived-unresolved.jsonl", "derived-statistics.json"]),
    "graph": (["code", "resources", "derive"], ["graph.py"], ["base-inventory.jsonl", "base-relations.jsonl",
              "base-unresolved.jsonl", "graph-statistics.json"]),
    "coverage": (["graph"], ["coverage.py"], ["automatic-coverage.jsonl", "automatic-dispositions.jsonl", "coverage-statistics.json"]),
    "crosscheck": (["graph"], ["crosscheck.py"], ["channels.json", "enemy-boss-index.jsonl", "crosscheck-statistics.json"]),
    "samples": (["graph"], ["inspect_samples.py"], ["sample-selection.json"]),
    "review": (["samples", "coverage"], ["review.py"], ["longitudinal.json", "reviewed-coverage.jsonl", "findings.jsonl",
                 "review-evidence.json", "review-inventory.jsonl", "review-relations.jsonl"]),
    "plans": (["review", "crosscheck"], ["plans.py"], ["mechanisms.json", "test-plan.json", "timing-budget.json"]),
}


def input_rows(inputs, stage):
    if stage == "resources":
        return [r for r in inputs["files"] if r["role"] in ("managed_assembly", "resource_container") or
                r["path"].endswith(".resS")]
    if stage == "code":
        return [r for r in inputs["files"] if r["role"] in ("managed_assembly", "current_product_source") or
                Path(r["path"]).name in ("EtgMultiplayerMod.dll", "BepInEx.dll", "0Harmony.dll")]
    if stage == "review":
        return [r for r in inputs["files"] if r["role"] in ("current_product_source", "reused_decompilation")]
    return []


def stage_key(stage, inputs, tool_hashes, manifests, versions):
    deps, tools, _ = STAGES[stage]
    return stable_id(stage, [(r["path"], r["sha256"]) for r in input_rows(inputs, stage)],
                     [(t, tool_hashes[t]) for t in sorted(set(tools + ["audit.py"]))],
                     {d: manifests[d]["outputs"] for d in deps}, versions)


def cached_stage_valid(out, stage, record, key):
    if not record or record.get("key") != key or set(record.get("outputs", {})) != set(STAGES[stage][2]):
        return False
    files = {**record["outputs"], **record.get("cacheOnly", {})}
    if stage == "graph" and "audit.sqlite" not in record.get("cacheOnly", {}):
        return False
    return all((out / name).is_file() and digest(out / name) == sha for name, sha in files.items())


def changed_inputs(inputs):
    changes = []
    for row in inputs["files"]:
        path = Path(row["path"])
        current = digest(path) if path.is_file() else None
        if current != row["sha256"]:
            changes.append({"path": str(path), "before": row["sha256"], "after": current, "role": row["role"]})
    return changes


def checked_output(project, out):
    out = out.resolve()
    if out.parent != project.resolve() / "local" or not out.name.startswith("sync-audit-"):
        raise ValueError("Output must be a direct project/local/sync-audit-* directory")
    return out


def run(args):
    out = args.out.resolve()
    inputs = json.loads((out / "inputs.json").read_text())
    project = Path(inputs["project"]).resolve()
    checked_output(project, out)
    if not all(r["matches"] for r in inputs["reuseAssemblyHashes"]):
        raise ValueError("Reused native exports do not match core assemblies; review is invalid until a matching new export is supplied.")
    if importlib.metadata.version("UnityPy") != inputs["tools"]["UnityPy"]:
        raise ValueError("UnityPy version changed; initialize a fresh input baseline.")
    changes = changed_inputs(inputs)
    old_paths = {r["path"] for r in inputs["files"]}
    added = [str(p) for p in protected_files(project) if str(p) not in old_paths]
    write_json(out / "input-drift.json", {"changed": changes, "newProtectedFiles": added,
        "invalidatedStages": [s for s in STAGES if any(c["path"] in {r["path"] for r in input_rows(inputs, s)} for c in changes)],
        "action": "Create a fresh audit.py init output and --reuse this run; never overwrite a frozen input identity."})
    if changes or added:
        raise ValueError("Frozen inputs drifted; stage execution refused. See input-drift.json")
    tools = project / "tools/sync_audit"
    hashes = {p.name: digest(p) for p in tools.iterdir() if p.suffix in (".py", ".cs", ".csproj")}
    deps_dir = out / "python-deps"
    if not deps_dir.exists() and args.reuse:
        source = checked_output(project, args.reuse) / "python-deps"
        if source.is_dir():
            shutil.copytree(source, deps_dir)
    if not deps_dir.exists():
        raise ValueError("Install pinned TypeTreeGeneratorAPI==0.0.10 into this output's python-deps first; no global installs.")
    helper = {str(p.relative_to(deps_dir)): digest(p) for p in sorted(deps_dir.rglob("*"))
              if p.is_file() and p.suffix != ".pyc"}
    versions = {"python": sys.version, "UnityPy": inputs["tools"]["UnityPy"], "typeTreeHelper": helper}
    manifest_path = out / "pipeline-manifest.json"
    manifests = json.loads(manifest_path.read_text())["stages"] if manifest_path.exists() else {}
    old = {}
    if args.reuse and (args.reuse / "pipeline-manifest.json").exists():
        old = json.loads((args.reuse / "pipeline-manifest.json").read_text())["stages"]
    execution_path = out / "pipeline-execution.json"
    prior_execution = json.loads(execution_path.read_text()) if execution_path.exists() else {}
    history = list(prior_execution.get("history", []))
    if prior_execution.get("commands"):
        history.append({"commands": prior_execution["commands"], "finished": prior_execution.get("finished")})
    commands = []
    invocation = datetime.now().strftime("%Y%m%d-%H%M%S-%f")

    def execute(command, label):
        log = out / ("pipeline-" + label + "-" + invocation + ".log")
        with log.open("w", encoding="utf-8") as stream:
            result = subprocess.run(command, cwd=project, stdout=stream, stderr=subprocess.STDOUT,
                                    text=True, check=False)
        record = {"command": command, "cwd": str(project), "exitCode": result.returncode,
                  "log": str(log), "logSha256": digest(log)}
        commands.append(record)
        write_json(execution_path, {"history": history, "commands": commands, "runtimeExecuted": False})
        if result.returncode:
            raise RuntimeError("Offline stage failed: " + label + "; see " + str(log))

    execute(["dotnet", "build", str(tools / "AuditScan.csproj"), "-p:CecilPath=" + str(args.cecil.resolve()), "--nologo"], "build-audit-tool")
    versions["cecil"] = digest(args.cecil)
    versions["scanner"] = digest(tools / "bin/Debug/net8.0/AuditScan.dll")
    selected = set(args.stages.split(",")) if args.stages else set(STAGES)
    if not selected <= set(STAGES):
        raise ValueError("Unknown stage selection: " + ",".join(sorted(selected - set(STAGES))))
    for stage, (parents, _, outputs) in STAGES.items():
        key = stage_key(stage, inputs, hashes, manifests, versions)
        previous = manifests.get(stage)
        if stage not in selected:
            if not cached_stage_valid(out, stage, previous, key):
                raise ValueError("Skipped stage is stale or unverified: " + stage + "; run the full DAG.")
            continue
        if not args.force and cached_stage_valid(out, stage, previous, key):
            print(canonical({"stage": stage, "action": "verified_cache_hit"}), flush=True)
            continue
        reused = old.get(stage)
        if not args.force and args.reuse and cached_stage_valid(args.reuse, stage, reused, key):
            for filename in outputs + (["audit.sqlite"] if stage == "graph" else []):
                shutil.copy2(args.reuse / filename, out / filename)
            manifests[stage] = reused
            print(canonical({"stage": stage, "action": "reused_matching_stage"}), flush=True)
        else:
            print(canonical({"stage": stage, "action": "execute"}), flush=True)
            if any(digest(tools / t) != hashes[t] for t in set(STAGES[stage][1] + ["audit.py"])):
                raise ValueError("Audit tools changed during execution; restart this pipeline to recompute its stage key.")
            if stage == "code":
                command = ["dotnet", str(tools / "bin/Debug/net8.0/AuditScan.dll"), str(out / "code-config.json"), str(out)]
            elif stage == "resources":
                command = [sys.executable, str(tools / "audit.py"), "resources", "--out", str(out)]
            else:
                script = "inspect_samples" if stage == "samples" else stage
                command = [sys.executable, str(tools / (script + ".py"))]
                if stage == "graph":
                    command.append("build")
                command += ["--out", str(out)]
            execute(command, stage)
            result = {f: digest(out / f) for f in outputs}
            same = previous is not None and previous["key"] == key
            comparison = {f: result[f] == previous["outputs"].get(f) for f in outputs} if same else None
            manifests[stage] = {"key": key, "outputs": result, "repeatComparison": comparison,
                                "cacheOnly": {"audit.sqlite": digest(out / "audit.sqlite")} if stage == "graph" else {}}
            if comparison is not None and not all(comparison.values()):
                write_json(out / "repeatability-failure.json", {"stage": stage, "comparison": comparison})
                raise ValueError("Identical-input stage is nondeterministic: " + stage)
        write_json(manifest_path, {"schema": 1, "stages": manifests, "tools": hashes, "versions": versions})
    write_json(execution_path, {"history": history, "commands": commands, "finished": datetime.now().astimezone().isoformat(),
                                                "runtimeExecuted": False})
    print(canonical({"stages": len(manifests), "commands": len(commands), "status": "PASS"}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--cecil", required=True, type=Path)
    parser.add_argument("--reuse", type=Path)
    parser.add_argument("--force", action="store_true", help="Recompute and compare identical-input output hashes.")
    parser.add_argument("--stages", help="Comma-separated subset, only with verified parent manifests.")
    run(parser.parse_args())
