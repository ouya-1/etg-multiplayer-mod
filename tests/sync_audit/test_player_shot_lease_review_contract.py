import copy
import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tests"))
import test_player_shot_lease_review as verifier


class PlayerShotLeaseCompilationContractTests(unittest.TestCase):
    layouts = ((False, False, False), (True, False, False), (True, True, False), (True, True, True))

    def setUp(self):
        self.directory = PROJECT / "local/player-shot-contract-fixture"
        environment = patch.dict(os.environ, {"WINDIR": r"C:\WINDOWS"})
        environment.start()
        self.addCleanup(environment.stop)
        hashes = patch.object(verifier, "digest", side_effect=lambda path: "SHA256:" + path.name)
        hashes.start()
        self.addCleanup(hashes.stop)

    def result(self, lease=True, identity=False, wire=False):
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        names = ["PlayerShotProductPaths.cs", "EtgMultiplayerProtocol.cs",
                 "EtgMultiplayerReliableStream.cs", "PlayerShotLeaseTests.cs"]
        if lease:
            names.append(verifier.LEASE)
        if identity:
            names.append("IdentityAnnouncementTests.cs")
            if wire:
                names.append("EtgMultiplayerIdentityAnnouncements.cs")
        defines = ["PLAYER_SHOT_LEASE"] if lease else []
        if identity:
            defines.append("IDENTITY_ANNOUNCEMENT_PROBE")
            if wire:
                defines.append("IDENTITY_ANNOUNCEMENT_WIRE")
        exe = self.directory / "PlayerShotLeaseTests.exe"
        return {
            "compileCommand": [str(compiler), "/nologo", "/utf8output", "/langversion:5", f"/out:{exe}",
                               *(str(self.directory / name) for name in names)]
                              + (["/define:" + ";".join(defines)] if defines else []),
            "compiler": {"path": str(compiler), "sha256": "SHA256:csc.exe"},
            "compiledInputs": [{"path": str(self.directory / name), "sha256": "SHA256:" + name}
                               for name in names],
            "executable": {"path": str(exe), "sha256": "SHA256:PlayerShotLeaseTests.exe"},
        }

    def verify(self, result, lease=True, identity=False, wire=False):
        return verifier.verify_compilation(self.directory, result, "contract", lease, identity, wire)

    def test_windir_case_and_both_source_layouts_are_preserved(self):
        for windir in (r"C:\WINDOWS", r"C:\Windows"):
            for layout in self.layouts:
                with self.subTest(windir=windir, layout=layout), patch.dict(os.environ, {"WINDIR": windir}):
                    self.assertEqual(self.verify(self.result(*layout), *layout)["sha256"], "SHA256:csc.exe")

    def test_independent_compiler_spelling_is_not_normalized(self):
        result = self.result()
        result["compileCommand"][0] = result["compileCommand"][0].replace("WINDOWS", "Windows")
        with self.assertRaisesRegex(ValueError, "exact compiler command"):
            self.verify(result)

    def test_every_command_argument_is_bound(self):
        for layout in self.layouts:
            original = self.result(*layout)
            for index in range(len(original["compileCommand"])):
                with self.subTest(layout=layout, index=index):
                    result = copy.deepcopy(original)
                    result["compileCommand"][index] += "-changed"
                    with self.assertRaisesRegex(ValueError, "exact compiler command"):
                        self.verify(result, *layout)

    def test_add_remove_reorder_and_wrong_layout_are_rejected(self):
        original = self.result()
        commands = [original["compileCommand"] + ["/optimize+"], original["compileCommand"][:-1],
                    self.result(False)["compileCommand"]]
        reordered = original["compileCommand"][:]
        reordered[5], reordered[6] = reordered[6], reordered[5]
        commands.append(reordered)
        for command in commands:
            with self.subTest(command=command):
                result = copy.deepcopy(original)
                result["compileCommand"] = command
                with self.assertRaisesRegex(ValueError, "exact compiler command"):
                    self.verify(result)

    def test_compiler_path_and_hash_are_bound(self):
        for key in ("path", "sha256"):
            with self.subTest(key=key):
                result = self.result()
                result["compiler"][key] += "-changed"
                with self.assertRaisesRegex(ValueError, "compiler identity"):
                    self.verify(result)

    def test_every_input_path_and_hash_is_bound(self):
        for layout in self.layouts:
            for index in range(len(self.result(*layout)["compiledInputs"])):
                for key in ("path", "sha256"):
                    with self.subTest(layout=layout, index=index, key=key):
                        result = self.result(*layout)
                        result["compiledInputs"][index][key] += "-changed"
                        with self.assertRaisesRegex(ValueError, "compiled input identities"):
                            self.verify(result, *layout)

    def test_input_set_and_order_are_bound(self):
        for layout in self.layouts:
            original = self.result(*layout)
            inputs = original["compiledInputs"]
            for changed in (inputs[:-1], inputs + [inputs[0]], list(reversed(inputs))):
                with self.subTest(layout=layout, changed=changed):
                    result = copy.deepcopy(original)
                    result["compiledInputs"] = changed
                    with self.assertRaisesRegex(ValueError, "compiled input identities"):
                        self.verify(result, *layout)

    def test_source_and_define_profiles_cannot_be_interchanged(self):
        for source in self.layouts:
            for expected in self.layouts:
                if source == expected:
                    continue
                with self.subTest(source=source, expected=expected):
                    with self.assertRaisesRegex(ValueError, "exact compiler command"):
                        self.verify(self.result(*source), *expected)

    def test_executable_path_and_hash_are_bound(self):
        for key in ("path", "sha256"):
            with self.subTest(key=key):
                result = self.result()
                result["executable"][key] += "-changed"
                with self.assertRaisesRegex(ValueError, "executable identity"):
                    self.verify(result)


if __name__ == "__main__":
    unittest.main()
