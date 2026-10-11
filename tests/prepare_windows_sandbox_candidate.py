"""Prepare a mapping-only WSB candidate; never launch or certify isolation."""
import argparse
import json
from pathlib import Path
import stat
import xml.etree.ElementTree as ET


BUILD = Path(__file__).resolve().parents[1] / "build"


def checked_path(path, build=BUILD):
    path = Path(path).absolute()
    build = Path(build).absolute()
    if ".." in path.parts or not path.is_relative_to(build) or path == build:
        raise ValueError("Path must be strictly inside project build")
    reject_reparse(path)
    return path


def reject_reparse(path):
    for node in (path, *path.parents):
        try:
            attrs = node.lstat()
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(attrs.st_mode) or (
            getattr(attrs, "st_file_attributes", 0)
            & stat.FILE_ATTRIBUTE_REPARSE_POINT
        ):
            raise ValueError("Reparse points are not allowed")


def checked_tree(path, build):
    path = checked_path(path, build)
    if not path.is_dir():
        raise ValueError("Mapping must be an existing directory")
    pending = [path]
    while pending:
        directory = pending.pop()
        for child in directory.iterdir():
            checked_path(child, build)
            if child.is_dir():
                pending.append(child)
    return path


def overlaps(left, right):
    return left.is_relative_to(right) or right.is_relative_to(left)


def prepare(runtime, evidence, output, build=BUILD):
    runtime = checked_tree(runtime, build)
    evidence = checked_tree(evidence, build)
    output = checked_path(output, build)
    if output.suffix.lower() != ".wsb" or not output.parent.is_dir():
        raise ValueError("Output must be a .wsb in an existing directory")
    if output.exists():
        raise ValueError("Output already exists")
    if overlaps(runtime, evidence) or overlaps(output, runtime) or overlaps(output, evidence):
        raise ValueError("Mappings and configuration must not overlap")
    if any(evidence.iterdir()):
        raise ValueError("Evidence mapping must be empty")

    root = ET.Element("Configuration")
    for name, value in (
        ("Networking", "Disable"),
        ("ClipboardRedirection", "Disable"),
        ("AudioInput", "Disable"),
        ("VideoInput", "Disable"),
        ("PrinterRedirection", "Disable"),
        ("vGPU", "Enable"),
        ("MemoryInMB", "8192"),
    ):
        ET.SubElement(root, name).text = value
    mappings = ET.SubElement(root, "MappedFolders")
    for host, guest, read_only in (
        (runtime, r"C:\ProbeInputs", "true"),
        (evidence, r"C:\ProbeEvidence", "false"),
    ):
        mapping = ET.SubElement(mappings, "MappedFolder")
        ET.SubElement(mapping, "HostFolder").text = str(host)
        ET.SubElement(mapping, "SandboxFolder").text = guest
        ET.SubElement(mapping, "ReadOnly").text = read_only
    ET.indent(root)
    # Exclusive creation avoids replacing an existing launch configuration.
    with output.open("xb") as stream:
        ET.ElementTree(root).write(stream, encoding="utf-8", xml_declaration=True)
    return {
        "configuration": str(output),
        "nativeUnityExecution": False,
        "sandboxLaunched": False,
        "nativeStorageIsolationVerified": False,
        "launchGateChanged": False,
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runtime", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    print(json.dumps(prepare(args.runtime, args.evidence, args.output), indent=2))
