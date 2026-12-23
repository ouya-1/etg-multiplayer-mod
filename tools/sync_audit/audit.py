"""Read-only game/source audit. Writes only under a fresh local/sync-audit-* run."""
from __future__ import annotations

import argparse
import hashlib
import importlib.metadata
import json
import os
from pathlib import Path
import platform
import subprocess
import sys
from datetime import datetime

SCHEMA = 1
CORE = ("Assembly-CSharp", "Assembly-CSharp-firstpass", "Assembly-UnityScript")
REFERENCES = (
    "mscorlib", "System", "System.Core", "Assembly-CSharp", "Assembly-CSharp-firstpass",
    "PlayMaker", "UnityEngine", "UnityEngine.CoreModule", "UnityEngine.ImageConversionModule",
    "UnityEngine.PhysicsModule", "UnityEngine.Physics2DModule", "UnityEngine.IMGUIModule",
    "UnityEngine.ParticleSystemModule", "UnityEngine.TextRenderingModule", "UnityEngine.JSONSerializeModule",
)


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()


def canonical(value):
    return json.dumps(value, ensure_ascii=True, sort_keys=True, separators=(",", ":"), allow_nan=False)


def stable_id(*values):
    return hashlib.sha256(canonical(values).encode()).hexdigest()


def write_json(path, value):
    Path(path).write_text(json.dumps(value, ensure_ascii=True, sort_keys=True, indent=2) + "\n", encoding="utf-8")


def write_rows(path, rows):
    with Path(path).open("w", encoding="utf-8", newline="\n") as stream:
        for row in rows:
            stream.write(canonical(row) + "\n")


def file_record(path, role):
    path = Path(path).resolve()
    return {"path": str(path), "size": path.stat().st_size, "sha256": digest(path), "role": role}


def selected_resources(game):
    data = game / "EtG_Data"
    selected, excluded = [], []
    for path in sorted(data.rglob("*")):
        if not path.is_file():
            continue
        rel = path.relative_to(data)
        if ("StreamingAssets/Assets" in rel.as_posix() or rel.parts[0] == "Resources" or
                len(rel.parts) == 1 and (path.suffix == ".assets" or path.name.startswith("level") or
                                        path.name == "globalgamemanagers")):
            selected.append(path)
        elif path.suffix == ".resS":
            excluded.append({"path": str(path.resolve()), "reason": "external_binary_payload_not_object_container",
                             "role": "resource_payload", "sha256": digest(path), "size": path.stat().st_size})
        elif rel.parts[0] not in ("Managed",):
            excluded.append({"path": str(path.resolve()), "size": path.stat().st_size,
                             "reason": "native_audio_or_engine_support_not_Unity_serialized_object_container"})
    return selected, excluded


def protected_files(project):
    game = project.parent
    roots = [game / "EtG_Data", game / "BepInEx", project / "src", project / "etg-test-lab",
             project / "tools", project / "dist", project / "assets", project / "native"]
    # Keep the retiring tree protected until the separate verified deletion.
    if (project / "tests").is_dir():
        roots.append(project / "tests")
    paths = set()
    for root in roots:
        for path in root.rglob("*"):
            if not path.is_file() or path.suffix.lower() == ".md":
                continue
            if any(x in path.parts for x in ("sync_audit", "__pycache__", ".git", "node_modules")):
                continue
            paths.add(path.resolve())
    for path in project.glob("build/*"):
        if path.is_file() and path.suffix.lower() in (".dll", ".rsp", ".txt", ".json"):
            paths.add(path.resolve())
    paths.add((project / "build_and_run.ps1").resolve())
    return sorted(paths)


def baseline(project, out):
    resources, excluded = selected_resources(project.parent)
    inputs = [file_record(p, "protected") for p in protected_files(project)]
    by_path = {x["path"]: x for x in inputs}
    for p in resources:
        by_path[str(p.resolve())]["role"] = "resource_container"
    for p in (project.parent / "EtG_Data/Managed").glob("*.dll"):
        by_path[str(p.resolve())]["role"] = "managed_assembly"
    src = project / "src"
    for p in sorted(src.rglob("*.cs"), key=lambda path: path.relative_to(src).as_posix()):
        # Keep the exclusions enforced by protected_files.
        if p.is_file() and (path := str(p.resolve())) in by_path:
            by_path[path]["role"] = "current_product_source"
    for p in sorted((project / "local/decomp-feasibility-20261008-222848").rglob("*.cs")):
        inputs.append(file_record(p, "reused_decompilation"))
    old = project / "local/decomp-feasibility-20261008-222848/feasibility-summary.json"
    inputs.append(file_record(old, "prior_input_identity_only"))
    comparison = []
    prior = json.loads(old.read_text(encoding="utf-8-sig"))
    for assembly in prior["decompilation"]["assemblies"]:
        current = digest(project.parent / "EtG_Data/Managed" / (assembly["name"] + ".dll"))
        comparison.append({"assembly": assembly["name"], "recorded": assembly["sha256"],
                           "current": current, "matches": current == assembly["sha256"]})
    byte_comparison = {"compared": 0, "different": [], "missing": []}
    for p in (project / "local/decomp-feasibility-20261008-222848/Assembly-CSharp").rglob("*.cs"):
        q = project / "decompiled" / p.relative_to(project / "local/decomp-feasibility-20261008-222848/Assembly-CSharp")
        if not q.exists():
            byte_comparison["missing"].append(str(q))
        elif digest(p) != digest(q):
            byte_comparison["different"].append(str(q))
        byte_comparison["compared"] += 1
    metadata = {
        "schema": SCHEMA, "project": str(project), "created": datetime.now().astimezone().isoformat(),
        "tools": {"python": sys.version, "pythonExecutable": sys.executable,
                  "UnityPy": importlib.metadata.version("UnityPy"), "platform": platform.platform()},
        "files": sorted(inputs, key=lambda x: x["path"]), "exclusions": excluded,
        "resourceFiles": [str(p.resolve()) for p in resources],
        "reuseAssemblyHashes": comparison, "decompilationByteComparison": byte_comparison,
        "policy": {"markdownRead": False, "gameLaunch": False, "productCompile": False,
                   "deploy": False, "existingTestsRun": False,
                   "saveProof": "No save/config API invoked; protected hashes are not full save isolation proof."},
        "scope": {"source": "Recursive src/**/*.cs, matching current build script discovery.",
                  "IL": "Three core assemblies plus PlayMaker and script interpreters; dependencies metadata only.",
                  "resource": "Recursive StreamingAssets/Assets, root object containers, scene level*, built-in Resources.",
                  "notSemanticExhaustion": True}
    }
    write_json(out / "inputs.json", metadata)
    print(canonical({"inputs": len(inputs), "resources": len(resources), "reuse": comparison,
                     "decompilation": byte_comparison}), flush=True)
    return metadata


def code_config(project, out):
    managed = project.parent / "EtG_Data/Managed"
    assemblies = [{"path": str(p.resolve()), "bodies": p.stem in CORE + ("PlayMaker", "dfScriptLite", "ConditionalExpression")}
                  for p in sorted(managed.glob("*.dll"))]
    for p in (project / "build/EtgMultiplayerMod.dll", project.parent / "BepInEx/plugins/EtgMultiplayerMod.dll"):
        if p.exists():
            assemblies.append({"path": str(p.resolve()), "bodies": False})
    references = [str((managed / (name + ".dll")).resolve()) for name in REFERENCES]
    references += [str((project.parent / "BepInEx/core" / name).resolve()) for name in ("BepInEx.dll", "0Harmony.dll")]
    write_json(out / "code-config.json", {"project": str(project), "assemblies": assemblies,
                                         "sourceReferences": references})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("init", "resources", "protect"))
    parser.add_argument("--project", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--limit", type=int, default=0, help="Resource longitudinal pilot object limit; zero is full scan.")
    args = parser.parse_args()
    project, out = args.project.resolve(), args.out.resolve()
    if out.parent != project / "local" or not out.name.startswith("sync-audit-"):
        parser.error("Output must be a direct local/sync-audit-* directory.")
    if args.command == "init":
        out.mkdir(exist_ok=False)
        baseline(project, out)
        code_config(project, out)
    elif args.command == "resources":
        sys.path.insert(0, str(out / "python-deps"))
        from resources import scan
        scan(json.loads((out / "inputs.json").read_text()), out, args.limit)
    else:
        inputs = json.loads((out / "inputs.json").read_text())
        drift = []
        for item in inputs["files"]:
            path = Path(item["path"])
            if not path.exists():
                drift.append({"path": str(path), "status": "missing"})
            elif digest(path) != item["sha256"]:
                drift.append({"path": str(path), "status": "changed", "before": item["sha256"], "after": digest(path)})
        prior = {x["path"] for x in inputs["files"]}
        added = [str(p) for p in protected_files(project) if str(p) not in prior]
        write_json(out / "protection-check.json", {"drift": drift, "newProtectedFiles": added,
                    "completeSaveIsolationProven": False, "checked": len(inputs["files"])})
        print(canonical({"drift": len(drift), "newProtectedFiles": len(added)}))
        return 1 if drift else 0
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
