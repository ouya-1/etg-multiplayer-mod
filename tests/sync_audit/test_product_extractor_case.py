import json
from pathlib import Path
import subprocess
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[2]
SHELL = r"C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"


class ProductExtractorCaseTests(unittest.TestCase):
    def run_extractor(self, members):
        with tempfile.TemporaryDirectory(prefix="etgm-extractor-case-") as temporary:
            root = Path(temporary)
            (root / "Coin.cs").write_text(
                "class EtgMultiplayerPlugin {\n"
                "private uint nextCoinClaimId = 1;\n"
                "private uint NextCoinClaimId() { return nextCoinClaimId++; }\n}\n", encoding="utf-8")
            tool = PROJECT / "tools/extract_product_members.ps1"
            output = root / "Product.cs"
            quote = lambda value: "'" + str(value).replace("'", "''") + "'"
            command = ("& " + quote(tool) + " -Source " + quote(root) + " -Out " + quote(output)
                       + " -Members @{'Coin.cs'=@(" + ",".join(map(quote, members)) + ")}")
            run = subprocess.run([SHELL, "-NoProfile", "-Command", command],
                                 capture_output=True, text=True, encoding="utf-8", check=False)
            manifest = json.loads(Path(str(output) + ".identity.json").read_text(encoding="utf-8-sig")) if output.exists() else None
            return run, manifest

    def test_csharp_case_distinct_method_and_field(self):
        run, manifest = self.run_extractor(["NextCoinClaimId", "nextCoinClaimId"])
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertEqual([row["member"] for row in manifest["members"]],
                         ["NextCoinClaimId", "nextCoinClaimId"])
        self.assertNotEqual(manifest["members"][0]["start"], manifest["members"][1]["start"])

    def test_inexact_case_cannot_select_a_member(self):
        run, manifest = self.run_extractor(["NEXTCOINCLAIMID"])
        self.assertNotEqual(run.returncode, 0)
        self.assertIn("found 0", run.stdout + run.stderr)
        self.assertIsNone(manifest)
