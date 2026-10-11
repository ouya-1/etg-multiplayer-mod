"""Prepare a PS7-only guest observation package, without starting a sandbox."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import uuid
import xml.etree.ElementTree as ET

from prepare_windows_sandbox_candidate import checked_path, checked_tree, prepare


PWSH = Path(r"C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def stage(output):
    output = checked_path(output)
    if output.exists():
        raise ValueError("Output exists; preserved")
    source = checked_tree(PWSH.parent, PWSH.parent.parent)
    version = subprocess.run(
        [str(PWSH), "-NoProfile", "-NonInteractive", "-Command",
         "$PSVersionTable.PSVersion.Major"],
        check=True, capture_output=True, text=True, timeout=30).stdout.strip()
    if int(version) < 7:
        raise ValueError("PowerShell 7 required")
    sources = {path.relative_to(source): digest(path)
               for path in source.rglob("*") if path.is_file()}
    inputs = output / "inputs"
    inputs.mkdir(parents=True)
    shutil.copytree(source, inputs / "pwsh")
    for relative, expected in sources.items():
        if digest(source / relative) != expected or digest(inputs / "pwsh" / relative) != expected:
            raise ValueError("PS7 source or copy changed")
    script = Path(__file__).with_name("ProbeSandboxPreflight.ps1")
    script_hash = digest(script)
    shutil.copyfile(script, inputs / script.name)
    if digest(script) != script_hash or digest(inputs / script.name) != script_hash:
        raise ValueError("Preflight script changed")
    observer = Path(__file__).with_name("ProbeSandboxPathObservation.cs")
    observer_hash = digest(observer)
    shutil.copyfile(observer, inputs / observer.name)
    if digest(observer) != observer_hash or digest(inputs / observer.name) != observer_hash:
        raise ValueError("Path observer changed")
    evidence = output / "evidence"
    evidence.mkdir()
    prepare(inputs, evidence, output / "mapping-only.wsb")
    run_id = uuid.uuid4().hex
    tree = ET.parse(output / "mapping-only.wsb")
    guest_root = "C:\\EtgmPreflight\\" + run_id
    mappings = tree.getroot().findall("./MappedFolders/MappedFolder")
    mappings[0].find("SandboxFolder").text = guest_root + r"\inputs"
    mappings[1].find("SandboxFolder").text = guest_root + r"\evidence"
    command = ET.SubElement(ET.SubElement(tree.getroot(), "LogonCommand"), "Command")
    command.text = (guest_root + r'\inputs\pwsh\pwsh.exe -NoProfile -NonInteractive -WindowStyle Hidden '
                    r'-File ' + guest_root + r'\inputs\ProbeSandboxPreflight.ps1 -RunId ' + run_id)
    with (output / "preflight.wsb").open("xb") as stream:
        tree.write(stream, encoding="utf-8", xml_declaration=True)
    report = {
        "runId": run_id, "powershellMajor": int(version),
        "powershellFiles": {str(k): v for k, v in sources.items()},
        "scriptSha256": script_hash, "toolSha256": digest(Path(__file__)),
        "pathObserverSha256": observer_hash,
        "configurationSha256": digest(output / "preflight.wsb"),
        "sandboxLaunched": False, "nativeUnityExecution": False,
        "nativeStorageIsolationVerified": False,
    }
    with (output / "preflight-package.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    return {"output": str(output), "runId": run_id, "powershellFiles": len(sources),
            "sandboxLaunched": False, "nativeUnityExecution": False}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    print(json.dumps(stage(args.output)))
