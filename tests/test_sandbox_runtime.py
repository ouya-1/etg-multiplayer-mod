import tempfile
import unittest
import shutil
from pathlib import Path
from unittest.mock import patch

from prepare_sandbox_runtime import BUILD, digest, prepare


class RuntimeTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="runtime-test-", dir=BUILD)
        self.root = Path(self.temp.name)
        self.assertTrue(self.root.resolve().is_relative_to(BUILD.resolve()))
        self.addCleanup(self.temp.cleanup)
        self.game = self.root / "game"
        self.probe = self.root / "probe"
        self.output = self.root / "output"
        for name in ("EtG.exe", "UnityPlayer.dll", "winhttp.dll", "steam_api.dll",
                     "steam_api64.dll", "steam_appid.txt", "doorstop_config.ini",
                     "EtG_Data/globalgamemanagers", "EtG_Data/app.info",
                     "EtG_Data/Managed/test.dll", "BepInEx/plugins/unrelated.dll"):
            self.put(self.game / name, name.encode())
        for role in ("A", "B"):
            for name in ("BepInEx/core/core.dll", "BepInEx/plugins/EtgMultiplayerMod.dll",
                         "BepInEx/plugins/RealPlayProbe.dll", "BepInEx/patchers/ProbeEarlyIsolation.dll",
                         "BepInEx/config/com.local.etg.multiplayer.cfg", "save/SlotA.save"):
                self.put(self.probe / role / name, name.encode())
        self.put(self.probe / "inputs/EtgMultiplayerMod.dll", b"BepInEx/plugins/EtgMultiplayerMod.dll")
        for name in ("ProbeDesktopCapture.exe", "ProbeFailureDump.exe"):
            self.put(self.probe / name, name.encode())
        settings = patch("prepare_sandbox_runtime.rewrite_settings",
                         side_effect=lambda data, company: (company.encode(), {"fixtureOnly": True}))
        info = patch("prepare_sandbox_runtime.rewrite_app_info",
                     side_effect=lambda data, company: company.encode())
        settings.start()
        info.start()
        self.addCleanup(settings.stop)
        self.addCleanup(info.stop)

    @staticmethod
    def put(path, data):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)

    def prepare(self):
        return prepare(self.probe, self.output, self.game)

    def test_materializes_independent_files_and_preserves_sources(self):
        before = {p: digest(p) for p in self.game.rglob("*") if p.is_file()}
        report = self.prepare()
        self.assertFalse(report["nativeStorageIsolationVerified"])
        self.assertNotEqual((self.output / "A/EtG_Data/app.info").read_bytes(),
                            (self.output / "B/EtG_Data/app.info").read_bytes())
        self.assertFalse((self.output / "A/BepInEx/plugins/unrelated.dll").exists())
        self.assertEqual((self.output / "A/steam_appid.txt").read_bytes(),
                         (self.game / "steam_appid.txt").read_bytes())
        for entry in report["files"]:
            self.assertEqual(digest(self.output / entry["path"]), entry["sha256"])
        for source, expected in before.items():
            self.assertEqual(digest(source), expected)
        (self.output / "A/EtG.exe").write_bytes(b"changed copied fixture")
        self.assertEqual(digest(self.game / "EtG.exe"), before[self.game / "EtG.exe"])
        self.assertNotEqual(digest(self.output / "A/EtG.exe"), digest(self.output / "B/EtG.exe"))

    def test_changed_product_rejected_before_output(self):
        (self.probe / "B/BepInEx/plugins/EtgMultiplayerMod.dll").write_bytes(b"other")
        with self.assertRaisesRegex(ValueError, "frozen"):
            self.prepare()
        self.assertFalse(self.output.exists())

    def test_copy_corruption_cannot_get_manifest(self):
        with patch("prepare_sandbox_runtime.shutil.copyfileobj",
                   side_effect=lambda source, target: target.write(b"corrupt")):
            with self.assertRaisesRegex(ValueError, "Copy verification failed"):
                self.prepare()
        self.assertFalse((self.output / "runtime-candidate.json").exists())

    def test_existing_output_preserved(self):
        self.output.mkdir()
        with self.assertRaisesRegex(ValueError, "new and separate"):
            self.prepare()

    def test_nested_output_rejected(self):
        self.output = self.probe / "nested"
        with self.assertRaisesRegex(ValueError, "new and separate"):
            self.prepare()

    def test_source_change_cannot_get_manifest(self):
        copy = shutil.copyfileobj
        changed = [False]

        def changing_copy(source, target):
            copy(source, target)
            if not changed[0] and Path(source.name) == self.game / "EtG.exe":
                changed[0] = True
                (self.game / "EtG.exe").write_bytes(b"changed fixture source")

        with patch("prepare_sandbox_runtime.shutil.copyfileobj", side_effect=changing_copy):
            with self.assertRaisesRegex(ValueError, "Copy verification failed|Source changed"):
                self.prepare()
        self.assertTrue(changed[0])
        self.assertFalse((self.output / "runtime-candidate.json").exists())


if __name__ == "__main__":
    unittest.main()
