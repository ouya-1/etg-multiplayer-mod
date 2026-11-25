import contextlib
import importlib.util
import io
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location(
    "managed_dto_generator", ROOT / "native/steamnet_bridge/tools/gen_managed_dto.py")
GENERATOR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(GENERATOR)


class ManagedDtoGeneratorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="etgm-dto-generator-")
        self.addCleanup(self.temporary.cleanup)
        self.header = Path(self.temporary.name) / "bridge.h"
        self.managed = Path(self.temporary.name) / "binding.cs"
        self.header.write_text(Path(GENERATOR.HEADER).read_text(encoding="utf-8-sig"), encoding="utf-8")
        self.managed.write_text(Path(GENERATOR.MANAGED).read_text(encoding="utf-8-sig"), encoding="utf-8")

    def run_generator(self, check=False):
        output = io.StringIO()
        with patch.object(GENERATOR, "HEADER", str(self.header)), \
                patch.object(GENERATOR, "MANAGED", str(self.managed)), \
                patch("sys.argv", ["gen_managed_dto.py"] + (["--check"] if check else [])), \
                contextlib.redirect_stdout(output):
            result = GENERATOR.main()
        return result, output.getvalue()

    def test_comment_only_change_keeps_declarations_current(self):
        self.assertEqual(self.run_generator()[0], 0)
        generated = self.managed.read_text(encoding="utf-8")
        with self.header.open("a", encoding="utf-8") as stream:
            stream.write("\n/* Documentation update with no ABI changes. */\n")
        result, output = self.run_generator(check=True)
        self.assertEqual(result, 0, output)
        self.assertEqual(self.managed.read_text(encoding="utf-8"), generated)

    def test_real_constant_change_remains_stale_until_generated(self):
        self.assertEqual(self.run_generator()[0], 0)
        with self.header.open("a", encoding="utf-8") as stream:
            stream.write("\n#define EGMT_GENERATOR_TEST_VALUE 123u\n")
        generated = self.managed.read_text(encoding="utf-8")
        result, output = self.run_generator(check=True)
        self.assertEqual(result, 1, output)
        self.assertEqual(self.managed.read_text(encoding="utf-8"), generated)
        self.assertEqual(self.run_generator()[0], 0)
        self.assertIn("internal const uint EGMT_GENERATOR_TEST_VALUE = 123u;",
            self.managed.read_text(encoding="utf-8"))
        self.assertEqual(self.run_generator(check=True)[0], 0)

    def test_commented_declarations_do_not_enter_generated_binding(self):
        self.assertEqual(self.run_generator()[0], 0)
        with self.header.open("a", encoding="utf-8") as stream:
            stream.write("\n/* Retired declarations:\n#define EGMT_RETIRED_EXAMPLE 9u\n"
                "typedef enum EgmRetiredEnum { EGMT_RETIRED_ZERO = 0 } EgmRetiredEnum;\n"
                "typedef struct EgmRetiredStruct { uint32_t field; } EgmRetiredStruct;\n*/\n")
        result, output = self.run_generator(check=True)
        self.assertEqual(result, 0, output)

    def test_generator_omits_source_digest_and_preserves_loader(self):
        before = self.managed.read_text(encoding="utf-8").split(GENERATOR.REGION_END, 1)[1]
        result, output = self.run_generator()
        self.assertEqual(result, 0, output)
        generated = self.managed.read_text(encoding="utf-8")
        region = generated.split(GENERATOR.REGION_BEGIN, 1)[1].split(GENERATOR.REGION_END, 1)[0]
        self.assertNotIn("sha256", region.lower())
        self.assertNotIn("header sha", output.lower())
        self.assertEqual(generated.split(GENERATOR.REGION_END, 1)[1], before)
        self.assertIn("internal static class EgmNetDtoCatalog", region)
        self.assertIn("internal sealed class EgmNetExports", region)


if __name__ == "__main__":
    unittest.main()
