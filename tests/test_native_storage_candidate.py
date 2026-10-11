import unittest
from pathlib import Path

from prepare_native_storage_candidate import objects, output_path, rewrite_app_info, rewrite_settings


PROJECT = Path(__file__).resolve().parent.parent


class MetadataCandidateTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = (PROJECT.parent / "EtG_Data" / "globalgamemanagers").read_bytes()

    def test_real_metadata_roundtrip(self):
        candidate, report = rewrite_settings(self.source, "EtGProbe01")
        self.assertEqual(len(candidate), len(self.source))
        self.assertEqual(len(report["changedByteOffsets"]), 10)
        self.assertEqual(report["objectCount"], 21)
        settings = objects(candidate)[report["playerSettingsPathId"]].read_typetree()
        self.assertEqual(settings["companyName"], "EtGProbe01")
        self.assertEqual(settings["productName"], report["productName"])
        self.assertEqual(settings["productGUID"], report["productGUID"])
        original = objects(self.source)[report["playerSettingsPathId"]].read_typetree()
        self.assertEqual(original["companyName"], "Dodge Roll")

    def test_role_namespaces_differ(self):
        a, _ = rewrite_settings(self.source, "EtGProbe01")
        b, _ = rewrite_settings(self.source, "EtGProbe02")
        self.assertNotEqual(a, b)

    def test_unexpected_company_rejected(self):
        candidate, _ = rewrite_settings(self.source, "EtGProbe01")
        with self.assertRaisesRegex(ValueError, "unexpected source company"):
            rewrite_settings(candidate, "EtGProbe02")

    def test_invalid_company_rejected(self):
        for value in ("", "Dodge Roll", "../Formal", "EtGProbe1", "EtGProbe001", "EtGProbe/1"):
            with self.subTest(value=value), self.assertRaisesRegex(ValueError, "invalid probe company"):
                rewrite_settings(self.source, value)

    def test_app_info_preserves_line_endings(self):
        for separator in (b"\n", b"\r\n"):
            for final in (b"", separator):
                before = b"Dodge Roll" + separator + b"Enter the Gungeon" + final
                after = rewrite_app_info(before, "EtGProbe01")
                self.assertEqual(after, b"EtGProbe01" + separator + b"Enter the Gungeon" + final)
                self.assertEqual(len(before), len(after))

    def test_wrong_app_info_rejected(self):
        for value in (b"", b"Dodge Roll\nAnother Product", b"Dodge Roll\nEnter the Gungeon\nextra",
                      b"Another Company\nEnter the Gungeon"):
            with self.subTest(value=value), self.assertRaisesRegex(ValueError, "unexpected app.info"):
                rewrite_app_info(value, "EtGProbe01")

    def test_output_roots_rejected(self):
        for value in (PROJECT, PROJECT / "build", PROJECT.parent / "EtG_Data",
                      PROJECT / "build" / ".." / "tests"):
            with self.subTest(value=value), self.assertRaisesRegex(ValueError, "below project build"):
                output_path(PROJECT, value)

    def test_existing_output_rejected(self):
        with self.assertRaisesRegex(ValueError, "output exists"):
            output_path(PROJECT, PROJECT / "build" / "native-inspection-tools")

    def test_source_unchanged(self):
        self.assertEqual(self.source, (PROJECT.parent / "EtG_Data" / "globalgamemanagers").read_bytes())


if __name__ == "__main__":
    unittest.main()
