import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
import xml.etree.ElementTree as ET

from prepare_windows_sandbox_candidate import BUILD, checked_path, prepare


class SandboxCandidateTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="wsb-candidate-test-", dir=BUILD)
        self.assertTrue(Path(self.temp.name).resolve().is_relative_to(BUILD.resolve()))
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.runtime = self.root / "runtime & inputs"
        self.evidence = self.root / "evidence"
        self.runtime.mkdir()
        self.evidence.mkdir()
        self.output = self.root / "candidate.wsb"

    def prepare(self):
        return prepare(self.runtime, self.evidence, self.output)

    def test_mapping_policy_and_xml_escaping(self):
        receipt = self.prepare()
        root = ET.parse(self.output).getroot()
        self.assertEqual(root.findtext("Networking"), "Disable")
        self.assertEqual(root.findtext("ClipboardRedirection"), "Disable")
        self.assertEqual(root.findtext("vGPU"), "Enable")
        self.assertIsNone(root.find("VGpu"))
        self.assertIsNone(root.find("LogonCommand"))
        mappings = root.findall("./MappedFolders/MappedFolder")
        self.assertEqual(len(mappings), 2)
        self.assertEqual(mappings[0].findtext("HostFolder"), str(self.runtime))
        self.assertEqual(mappings[0].findtext("ReadOnly"), "true")
        self.assertEqual(mappings[1].findtext("ReadOnly"), "false")
        self.assertFalse(receipt["nativeStorageIsolationVerified"])
        self.assertFalse(receipt["sandboxLaunched"])

    def test_existing_configuration_is_preserved(self):
        self.prepare()
        before = self.output.read_bytes()
        with self.assertRaisesRegex(ValueError, "already exists"):
            self.prepare()
        self.assertEqual(self.output.read_bytes(), before)

    def test_evidence_must_be_empty(self):
        (self.evidence / "existing").touch()
        with self.assertRaisesRegex(ValueError, "empty"):
            self.prepare()
        self.assertFalse(self.output.exists())

    def test_formal_or_build_root_rejected(self):
        for path in (BUILD, BUILD.parent, BUILD.parent.parent / "EtG_Data"):
            with self.assertRaisesRegex(ValueError, "strictly inside"):
                checked_path(path)

    def test_nested_mappings_rejected(self):
        self.evidence = self.runtime / "nested"
        self.evidence.mkdir()
        with self.assertRaisesRegex(ValueError, "overlap"):
            self.prepare()

    def test_configuration_cannot_be_guest_writable(self):
        self.output = self.evidence / "candidate.wsb"
        with self.assertRaisesRegex(ValueError, "overlap"):
            self.prepare()

    def test_parent_traversal_rejected(self):
        with self.assertRaisesRegex(ValueError, "strictly inside"):
            checked_path(self.root / ".." / self.root.name / "runtime")

    def test_reparse_directory_rejected_before_enumeration(self):
        original = Path.lstat

        def fake_lstat(path, *args, **kwargs):
            value = original(path, *args, **kwargs)
            if path == self.runtime:
                class Reparse:
                    st_file_attributes = 0x400
                    st_mode = value.st_mode
                return Reparse()
            return value

        with patch.object(Path, "lstat", fake_lstat):
            with self.assertRaisesRegex(ValueError, "Reparse"):
                self.prepare()
        self.assertFalse(self.output.exists())

    def test_dangling_reparse_is_not_skipped(self):
        original = Path.lstat
        dangling = self.root / "dangling"

        def fake_lstat(path, *args, **kwargs):
            if path == dangling:
                class Reparse:
                    st_file_attributes = 0x400
                    st_mode = 0
                return Reparse()
            return original(path, *args, **kwargs)

        with patch.object(Path, "lstat", fake_lstat):
            with self.assertRaisesRegex(ValueError, "Reparse"):
                checked_path(dangling)


if __name__ == "__main__":
    unittest.main()
