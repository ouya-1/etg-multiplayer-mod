"""Materialize two audit-only runtime candidates. Does not launch any process."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

from prepare_native_storage_candidate import rewrite_app_info, rewrite_settings
from prepare_windows_sandbox_candidate import BUILD, checked_path, overlaps, reject_reparse


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def files(root):
    reject_reparse(root)
    if not root.is_dir():
        raise ValueError("Missing source directory: " + str(root))
    for child in sorted(root.iterdir()):
        reject_reparse(child)
        if child.is_dir():
            yield from files(child)
        elif child.is_file():
            yield child
        else:
            raise ValueError("Unsupported source: " + str(child))


def prepare(probe, output, game=BUILD.parent.parent):
    probe = checked_path(probe)
    output = checked_path(output)
    if output.exists() or overlaps(probe, output):
        raise ValueError("Output must be new and separate from the probe")
    plan = []
    metadata = {}
    metadata_sources = {}
    for index, role in enumerate(("A", "B"), 1):
        base = probe / role
        for name in ("EtG.exe", "UnityPlayer.dll", "winhttp.dll",
                     "steam_api.dll", "steam_api64.dll", "steam_appid.txt", "doorstop_config.ini"):
            plan.append((game / name, Path(role) / name, None))
        data = game / "EtG_Data"
        company = "EtGProbe%02d" % index
        reject_reparse(data / "globalgamemanagers")
        reject_reparse(data / "app.info")
        originals = {name: (data / name).read_bytes() for name in ("globalgamemanagers", "app.info")}
        for name, content in originals.items():
            key = str(data / name)
            expected = hashlib.sha256(content).hexdigest()
            if key in metadata_sources and metadata_sources[key] != expected:
                raise ValueError("Metadata source changed between roles")
            metadata_sources[key] = expected
        settings, checks = rewrite_settings(originals["globalgamemanagers"], company)
        info = rewrite_app_info(originals["app.info"], company)
        metadata[role] = {"company": company, "checks": checks}
        for source in files(data):
            replacement = {"globalgamemanagers": settings, "app.info": info}.get(
                source.relative_to(data).as_posix())
            plan.append((source, Path(role) / "EtG_Data" / source.relative_to(data), replacement))
        core = base / "BepInEx" / "core"
        for source in files(core):
            plan.append((source, Path(role) / "BepInEx" / "core" / source.relative_to(core), None))
        for name in ("BepInEx/plugins/EtgMultiplayerMod.dll", "BepInEx/plugins/RealPlayProbe.dll",
                     "BepInEx/patchers/ProbeEarlyIsolation.dll",
                     "BepInEx/config/com.local.etg.multiplayer.cfg"):
            plan.append((base / name, Path(role) / name, None))
        for source in files(base / "save"):
            if source.parent != base / "save" or not source.name.startswith("Slot"):
                raise ValueError("Unexpected save input")
            plan.append((source, Path(role) / "save" / source.name, None))
    for name in ("ProbeDesktopCapture.exe", "ProbeFailureDump.exe"):
        plan.append((probe / name, Path("tools") / name, None))

    sources = {}
    for source, _, _ in plan:
        reject_reparse(source)
        sources[str(source)] = digest(source)
    if any(sources[key] != value for key, value in metadata_sources.items()):
        raise ValueError("Metadata source changed after parsing")
    for role in ("A", "B"):
        product = probe / role / "BepInEx/plugins/EtgMultiplayerMod.dll"
        if digest(product) != digest(probe / "inputs/EtgMultiplayerMod.dll"):
            raise ValueError("Role product differs from frozen probe input")
    output.mkdir(parents=True, exist_ok=False)
    records = []
    for source, relative, replacement in plan:
        target = output / relative
        checked_path(target)
        target.parent.mkdir(parents=True, exist_ok=True)
        with target.open("xb") as stream:
            if replacement is None:
                with source.open("rb") as original:
                    shutil.copyfileobj(original, stream)
            else:
                stream.write(replacement)
        expected = sources[str(source)] if replacement is None else hashlib.sha256(replacement).hexdigest()
        if digest(target) != expected:
            raise ValueError("Copy verification failed: " + str(relative))
        records.append({"path": relative.as_posix(), "sha256": expected,
                        "source": str(source), "sourceSha256": sources[str(source)],
                        "companyMetadataReplacement": replacement is not None})
    for source, expected in sources.items():
        reject_reparse(Path(source))
        if digest(Path(source)) != expected:
            raise ValueError("Source changed during staging: " + source)
    report = {"nativeUnityExecution": False, "nativeStorageIsolationVerified": False,
              "launchGateChanged": False, "probe": str(probe), "roles": metadata,
              "toolSha256": digest(Path(__file__)), "files": records}
    with (output / "runtime-candidate.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--probe", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    result = prepare(args.probe, args.output)
    print(json.dumps({"output": str(args.output), "files": len(result["files"]),
                      "nativeUnityExecution": False, "nativeStorageIsolationVerified": False}))
