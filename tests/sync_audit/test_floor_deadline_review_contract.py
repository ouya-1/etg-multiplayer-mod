import copy
import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tests"))
import test_floor_deadline_review as verifier


class FloorDeadlineCompilationContractTests(unittest.TestCase):
    def setUp(self):
        self.directory = PROJECT / "local/floor-deadline-contract-fixture"
        environment = patch.dict(os.environ, {"WINDIR": r"C:\WINDOWS"})
        environment.start()
        self.addCleanup(environment.stop)
        hashes = patch.object(verifier, "digest", side_effect=lambda path: "SHA256:" + path.name)
        hashes.start()
        self.addCleanup(hashes.stop)

    def result(self):
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        names = ["FloorProductPaths.cs", "NativeRouteBoundary.cs", "EtgMultiplayerBossRushFloors.cs",
                 "BossRushRoutes.cs", "EtgMultiplayerFloorTransitionTrace.cs", "EtgMultiplayerLobbyRules.cs",
                 "FloorReadinessProductRegression.cs", "FloorDeadlineTests.cs"]
        exe = self.directory / "FloorReadinessProductRegression.exe"
        return {
            "compileCommand": [str(compiler), "/nologo", "/utf8output", "/langversion:5", f"/out:{exe}",
                               *(str(self.directory / name) for name in names),
                               "/define:RECOVERY_FLOOR_INTEGRATION;FLOOR_DEADLINE_PROBE"],
            "compiler": {"path": str(compiler), "sha256": "SHA256:csc.exe"},
            "compiledInputs": [{"path": str(self.directory / name), "sha256": "SHA256:" + name}
                               for name in names],
            "executableSha256": "SHA256:FloorReadinessProductRegression.exe",
        }

    def verify(self, result):
        return verifier.verify_compilation(self.directory, result, "contract")

    def test_windir_case_is_preserved_exactly(self):
        for windir in (r"C:\WINDOWS", r"C:\Windows"):
            with self.subTest(windir=windir), patch.dict(os.environ, {"WINDIR": windir}):
                self.assertEqual(self.verify(self.result())["sha256"], "SHA256:csc.exe")

    def test_independent_path_spelling_change_is_not_hidden(self):
        result = self.result()
        result["compileCommand"][0] = result["compileCommand"][0].replace("WINDOWS", "Windows")
        with self.assertRaisesRegex(ValueError, "exact compiler command"):
            self.verify(result)

    def test_every_command_argument_is_bound(self):
        original = self.result()
        for index in range(len(original["compileCommand"])):
            with self.subTest(index=index):
                result = copy.deepcopy(original)
                result["compileCommand"][index] += "-changed"
                with self.assertRaisesRegex(ValueError, "exact compiler command"):
                    self.verify(result)

    def test_add_remove_or_reorder_arguments_is_rejected(self):
        original = self.result()
        commands = [original["compileCommand"] + ["/optimize+"], original["compileCommand"][:-1]]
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

    def test_each_compiled_input_path_and_hash_is_bound(self):
        for index in range(8):
            for key in ("path", "sha256"):
                with self.subTest(index=index, key=key):
                    result = self.result()
                    result["compiledInputs"][index][key] += "-changed"
                    with self.assertRaisesRegex(ValueError, "compiled input identities"):
                        self.verify(result)

    def test_compiled_input_set_and_order_are_bound(self):
        original = self.result()
        inputs = original["compiledInputs"]
        for changed in (inputs[:-1], inputs + [inputs[0]], list(reversed(inputs))):
            with self.subTest(changed=changed):
                result = copy.deepcopy(original)
                result["compiledInputs"] = changed
                with self.assertRaisesRegex(ValueError, "compiled input identities"):
                    self.verify(result)

    def test_executable_hash_is_bound(self):
        result = self.result()
        result["executableSha256"] += "-changed"
        with self.assertRaisesRegex(ValueError, "executable identity"):
            self.verify(result)


if __name__ == "__main__":
    unittest.main()
