"""Fingerprint artifacts independently; never import an old completion claim."""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import zipfile

from audit import canonical, digest, file_record, write_json, write_rows
from graph import rows


def evidence(project, out):
    baseline = json.loads((out / "inputs.json").read_text(encoding="utf-8"))
    by_path = {x["path"]: x for x in baseline["files"]}
    records, errors, zips = [], [], []
    assemblies = {r["sha256"]: r for r in rows(out / "code-inventory.jsonl") if r["kind"] == "assembly"}
    for archive in sorted((project / "dist").glob("*.zip")):
        record = file_record(archive, "delivered_zip")
        record["members"] = []
        try:
            with zipfile.ZipFile(archive) as bundle:
                for member in sorted(bundle.infolist(), key=lambda x: x.filename):
                    if Path(member.filename).name != "EtgMultiplayerMod.dll":
                        continue
                    hashed = hashlib.sha256()
                    with bundle.open(member) as stream:
                        for block in iter(lambda: stream.read(1024 * 1024), b""):
                            hashed.update(block)
                    sha = hashed.hexdigest().upper()
                    metadata = assemblies.get(sha)
                    record["members"].append({"path": member.filename, "size": member.file_size, "sha256": sha,
                        "assembly": metadata, "versionStatus": "exact_hash_matches_current_metadata" if metadata else
                        "different_build_version_not_inferred_from_archive_name"})
                record["status"] = "hashed" if record["members"] else "no_product_dll"
        except (zipfile.BadZipFile, OSError, RuntimeError) as error:
            record["status"] = "failed"
            errors.append({"kind": "archive_parse_failure", "subject": str(archive), "error": str(error)})
        zips.append(record)
    # Enumerate raw evidence, but do not follow paths inside it (especially Markdown).
    for path in sorted((project / "build").rglob("*")):
        if not path.is_file() or path.suffix.lower() not in (".json", ".log", ".rsp"):
            continue
        records.append(file_record(path, "raw_build_test_artifact"))
    selected = []
    selected_paths = [
        project / "build/real-play-20261008-191941-864/result.json",
        project / "build/demon-wall-death-20261008-223757-627/api-inputs.json",
        project / "build/demon-wall-death-20261008-223757-627/baseline.log",
        project / "build/demon-wall-death-20261008-223757-627/shadow-part-resolution.log",
    ]
    for path in selected_paths:
        if not path.exists():
            errors.append({"kind": "raw_evidence_missing", "subject": str(path)})
            continue
        text = path.read_text(encoding="utf-8-sig", errors="replace")
        row = file_record(path, "reviewed_raw_artifact")
        row["content"] = json.loads(text) if path.suffix == ".json" else text
        row["coverageEffect"] = "No acceptance promotion; old result is not a current-source execution."
        if path.name == "result.json":
            result = row["content"]
            row["declaredProductHash"] = result.get("productHash")
            row["declaredInstalledHash"] = result.get("installedHash")
            row["productHashMatchesCurrentBuild"] = result.get("productHash") == digest(project / "build/EtgMultiplayerMod.dll")
            row["installedHashMatchesCurrentInstalled"] = result.get("installedHash") == digest(project.parent / "BepInEx/plugins/EtgMultiplayerMod.dll")
        if path.name == "api-inputs.json":
            row["apiComparisons"] = [{"source": x["source"], "matches": by_path.get(x["source"], {}).get("sha256") == x["sha256"]}
                                      for x in row["content"]]
            row["limitation"] = "API hash agreement alone does not establish fixture/product source agreement or full mutation completion."
        selected.append(row)
    source_nodes = [r for r in rows(out / "code-inventory.jsonl") if r["kind"] == "source_field"]
    identities = {
        "currentSource": {"versionNamespaces": sorted({x["version"] for x in source_nodes}),
            "files": [x for x in baseline["files"] if x["role"] == "current_product_source"],
            "constants": [x for x in source_nodes if x["name"].endswith((".PluginVersion", ".ProtocolVersion", ".Version")) and x.get("constant") is not None],
            "compileList": file_record(project / "build/product-compile.rsp", "existing_compile_response") if (project / "build/product-compile.rsp").exists() else None,
            "buildStatus": "Not built by audit; no equivalence with previous DLL asserted."},
        "build": file_record(project / "build/EtgMultiplayerMod.dll", "current_build"),
        "installed": file_record(project.parent / "BepInEx/plugins/EtgMultiplayerMod.dll", "installed_plugin"),
        "delivered": zips,
        "reviewedRawArtifacts": selected,
        "rawArtifactCount": len(records),
        "limitations": ["No project Markdown opened or followed.", "Only selected raw contents interpreted; others fingerprinted for later matching.",
                       "Resource/API match does not establish native two-endpoint acceptance.",
                       "No native runs, existing tests, product builds or deployments performed."]}
    for key in ("build", "installed"):
        identities[key]["assembly"] = assemblies.get(identities[key]["sha256"])
    write_rows(out / "artifact-inventory.jsonl", records)
    write_rows(out / "artifact-unresolved.jsonl", errors)
    write_json(out / "artifact-identities.json", identities)
    print(canonical({"zips": len(zips), "rawArtifacts": len(records), "errors": len(errors),
                     "sourceVersion": identities["currentSource"]["versionNamespaces"]}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--verify-repeat", action="store_true")
    args = parser.parse_args()
    output_files = ("artifact-inventory.jsonl", "artifact-unresolved.jsonl", "artifact-identities.json")
    before = {n: digest(args.out / n) for n in output_files} if args.verify_repeat else {}
    evidence(args.project.resolve(), args.out.resolve())
    if args.verify_repeat:
        after = {n: digest(args.out / n) for n in output_files}
        comparison = {n: before[n] == after[n] for n in output_files}
        write_json(args.out / "artifact-repeatability.json", {"before": before, "after": after, "comparison": comparison,
            "command": ["py", "-3.13", "tools/sync_audit/evidence.py", "--project", str(args.project), "--out", str(args.out), "--verify-repeat"],
            "status": "PASS" if all(comparison.values()) else "FAIL"})
        if not all(comparison.values()):
            raise SystemExit("Artifact identity input/output drift; inspect artifact-repeatability.json.")
