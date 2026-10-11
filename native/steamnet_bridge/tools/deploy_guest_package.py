r"""Copy a verified pair package into the guest C:\EtgmAgent\tools tree.

The guest host EXE self-checks its own working directory, so the manifest travels with
the five hashed PACKAGE_FILES: six files in total. Each upload is published with a
no-replace move (Lab.put), so re-running needs a fresh guest directory, and every file
is re-hashed on the guest before DEPLOY_OK - the runner's own check must not be the
first one to fail. Found the hard way: pair-live-20260929-0850 died in 0.6 s with
FileNotFoundException(package.json) because only the five hashed files were uploaded.
"""
import argparse
import json
from pathlib import Path

from guest_lab import Lab, require_success
from verify_pair_results import PACKAGE_FILES, file_hash

DEPLOY_FILES = tuple(PACKAGE_FILES) + ("package.json",)


def deploy(lab, package, guest_directory):
    """Upload the whole package (manifest included) and re-hash every file on the guest."""
    package = Path(package).resolve()
    report = {"package": str(package), "guestDirectory": guest_directory, "files": {}}
    require_success(lab.ps(
        "$ErrorActionPreference='Stop';"
        "[void][IO.Directory]::CreateDirectory('" + guest_directory.replace("'", "''") + "');"
        "Write-Output 'ready'"))
    for name in DEPLOY_FILES:
        source = package / name
        expected = file_hash(source)
        lab.put(source, guest_directory + "\\" + name)
        actual = require_success(lab.ps(
            "(Get-FileHash -LiteralPath '" + guest_directory.replace("'", "''") + "\\" + name
            + "' -Algorithm SHA256).Hash.ToLowerInvariant()"))["stdout"].strip()
        if actual != expected:
            raise ValueError("guest hash differs after upload: " + name)
        report["files"][name] = expected
        print("DEPLOYED", name, expected[:16], flush=True)
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lab-directory", required=True)
    parser.add_argument("--package", required=True)
    parser.add_argument("--guest-directory", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()
    report = None
    lab = Lab(args.lab_directory)
    try:
        report = deploy(lab, args.package, args.guest_directory)
    finally:
        lab.close()
    Path(args.out).write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("DEPLOY_OK", args.guest_directory, flush=True)


if __name__ == "__main__":
    raise SystemExit(main())
