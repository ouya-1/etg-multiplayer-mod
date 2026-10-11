"""Deployer contract, offline: the manifest travels with the package and the guest re-hashes it.

Regression for pair-live-20260929-0850, where only the five hashed files were uploaded and the
guest host EXE died in 0.6 s on FileNotFoundException(package.json).
"""
import re
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "native" / "steamnet_bridge" / "tools"))
from deploy_guest_package import DEPLOY_FILES, deploy
from verify_pair_results import PACKAGE_FILES, file_hash


class FakeLab:
    """Stands in for the QGA transport: records uploads, answers Get-FileHash from local files."""

    def __init__(self, package, corrupt=None):
        self.package = Path(package)
        self.corrupt = corrupt
        self.uploads = []
        self.scripts = []

    def ps(self, script, timeout=90, executable=None):
        self.scripts.append(script)
        if "CreateDirectory" in script:
            return {"exitCode": 0, "stdout": "ready", "pending": False}
        match = re.search(r"-LiteralPath '([^']+)'", script)
        name = match.group(1).replace("\\", "/").rsplit("/", 1)[-1]
        if name == self.corrupt:
            return {"exitCode": 0, "stdout": "0" * 64, "pending": False}
        return {"exitCode": 0, "stdout": file_hash(self.package / name), "pending": False}

    def put(self, source, destination):
        self.uploads.append((Path(source).name, destination))

    def close(self):
        pass


class DeployTests(unittest.TestCase):
    def package(self, directory):
        root = Path(directory)
        for name in DEPLOY_FILES:
            (root / name).write_bytes(("payload " + name).encode("ascii"))
        return root

    def test_manifest_travels_with_the_package(self):
        with tempfile.TemporaryDirectory() as tmp:
            package = self.package(tmp)
            lab = FakeLab(package)
            report = deploy(lab, package, r"C:\EtgmAgent\tools\pair-1")
            self.assertEqual([name for name, _ in lab.uploads], list(DEPLOY_FILES))
            self.assertEqual(set(report["files"]), set(DEPLOY_FILES))
            self.assertIn("package.json", DEPLOY_FILES)
            self.assertTrue(set(PACKAGE_FILES) <= set(DEPLOY_FILES))
            self.assertEqual(report["guestDirectory"], r"C:\EtgmAgent\tools\pair-1")

    def test_every_uploaded_file_is_hashed_on_the_guest(self):
        with tempfile.TemporaryDirectory() as tmp:
            package = self.package(tmp)
            lab = FakeLab(package)
            deploy(lab, package, r"C:\EtgmAgent\tools\pair-2")
            hashes = [script for script in lab.scripts if "Get-FileHash" in script]
            self.assertEqual(len(hashes), len(DEPLOY_FILES))

    def test_guest_hash_mismatch_is_rejected(self):
        with tempfile.TemporaryDirectory() as tmp:
            package = self.package(tmp)
            lab = FakeLab(package, corrupt="steam_appid.txt")
            with self.assertRaises(ValueError):
                deploy(lab, package, r"C:\EtgmAgent\tools\pair-3")


if __name__ == "__main__":
    unittest.main()
