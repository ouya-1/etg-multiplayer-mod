"""Prepare (never launch) an isolated AppID 480 Windows Sandbox configuration."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import xml.etree.ElementTree as ET

FILES = ("SteamPairHost.exe", "steam_api64.dll", "steam_appid.txt",
         "etgm_steamnet_bridge.dll", "etgm_steamnet_bridge.dll.build.txt", "package.json")
RUNTIME_SHA256 = "e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d"


def prepare(package, output):
    tools = Path(__file__).resolve().parent
    allowed = tools.parents[2] / "build" / "next-round"
    package, output = Path(package).resolve(), Path(output).resolve()
    try:
        relative = output.relative_to(allowed.resolve())
    except ValueError:
        raise ValueError("Sandbox output must be a new child under build/next-round")
    if not relative.parts:
        raise ValueError("Sandbox output must be a new child under build/next-round")
    if output.exists():
        raise ValueError("Preserving existing sandbox evidence")
    if package.joinpath("steam_appid.txt").read_text(encoding="utf-8-sig").strip() != "480":
        raise ValueError("Only independent AppID 480 packages are allowed")
    hashes = {name: hashlib.sha256(package.joinpath(name).read_bytes()).hexdigest() for name in FILES}
    if hashes["steam_api64.dll"] != RUNTIME_SHA256:
        raise ValueError("Steam runtime is not the pinned SDK 1.65 runtime")
    input_dir, output_dir = output / "input", output / "output"
    package_copy = input_dir / "package"
    package_copy.mkdir(parents=True, exist_ok=False)
    output_dir.mkdir(exist_ok=False)
    for name in FILES:
        shutil.copyfile(package / name, package_copy / name)
        if hashlib.sha256(package_copy.joinpath(name).read_bytes()).hexdigest() != hashes[name]:
            raise ValueError("Package changed during copy")
    for name in ("Sandbox480Bootstrap.ps1", "Sandbox480Status.ps1"):
        shutil.copyfile(tools / name, input_dir / name)
    input_dir.joinpath("sandbox-marker.txt").write_text(output.name + "\n", encoding="utf-8")
    input_dir.joinpath("sandbox-package-hashes.json").write_text(json.dumps(hashes, indent=2) + "\n", encoding="utf-8")
    config = ET.Element("Configuration")
    for key, value in (("MemoryInMB", "6144"), ("Networking", "Enable"), ("vGPU", "Enable"),
                       ("ClipboardRedirection", "Disable"), ("AudioInput", "Disable"),
                       ("VideoInput", "Disable"), ("PrinterRedirection", "Disable")):
        ET.SubElement(config, key).text = value
    mapped = ET.SubElement(config, "MappedFolders")
    for source, target, readonly in ((input_dir, r"C:\EtgmInput", "true"),
                                     (output_dir, r"C:\EtgmOutput", "false")):
        folder = ET.SubElement(mapped, "MappedFolder")
        ET.SubElement(folder, "HostFolder").text = str(source)
        ET.SubElement(folder, "SandboxFolder").text = target
        ET.SubElement(folder, "ReadOnly").text = readonly
    logon = ET.SubElement(config, "LogonCommand")
    ET.SubElement(logon, "Command").text = (
        r"powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\EtgmInput\Sandbox480Bootstrap.ps1")
    if hasattr(ET, "indent"):
        ET.indent(config)
    ET.ElementTree(config).write(output / "sandbox480.wsb", encoding="utf-8", xml_declaration=True)
    plan = {"status": "PREPARED_NOT_LAUNCHED", "appId": 480, "productVerified": False,
            "config": str(output / "sandbox480.wsb"), "packageHashes": hashes,
            "readOnlyInput": str(input_dir), "writableOutput": str(output_dir),
            "steamLogin": "manual inside guest; credentials are not copied or collected",
            "hostChanges": "none; this script does not enable features or launch processes"}
    output.joinpath("preparation.json").write_text(json.dumps(plan, indent=2) + "\n", encoding="utf-8")
    print("SANDBOX_PREPARED", plan["config"])
    return plan


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True)
    parser.add_argument("--out-dir", required=True)
    args = parser.parse_args()
    prepare(args.package, args.out_dir)
