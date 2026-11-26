import json
from pathlib import Path
import subprocess
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[2]


class ProductExtractorCaseTests(unittest.TestCase):
    def run_extractor(self, members):
        with tempfile.TemporaryDirectory(prefix="etgm-extractor-case-") as temporary:
            root = Path(temporary)
            for stem in members:
                (root / (stem + ".cs")).write_text(
                    "partial class EtgMultiplayerPlugin {\n"
                    f"private uint next{stem}ClaimId = 1, {stem.lower()}Limit = 5;\n"
                    f"private uint Next{stem}ClaimId() {{ return next{stem}ClaimId++; }}\n}}\n", encoding="utf-8")
            tool = PROJECT / "tools/extract_product_members.ps1"
            output = root / "Product.cs"
            quote = lambda value: "'" + str(value).replace("'", "''") + "'"
            specs = ";".join(quote(stem + ".cs") + "=@(" + ",".join(map(quote, names)) + ")"
                             for stem, names in members.items())
            command = ("& " + quote(tool) + " -Source " + quote(root) + " -Out " + quote(output)
                       + " -Members @{" + specs + "}")
            run = subprocess.run(["pwsh", "-NoProfile", "-Command", command],
                                 capture_output=True, text=True, encoding="utf-8", check=False)
            if not output.exists():
                return run, None, None
            return (run, output.read_text(encoding="utf-8-sig"),
                    json.loads(Path(str(output) + ".identity.json").read_text(encoding="utf-8-sig")))

    def test_csharp_case_distinct_method_and_field(self):
        run, _, manifest = self.run_extractor({"Coin": ["NextCoinClaimId", "nextCoinClaimId"]})
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertEqual([row["member"] for row in manifest["members"]],
                         ["NextCoinClaimId", "nextCoinClaimId"])
        self.assertNotEqual(manifest["members"][0]["start"], manifest["members"][1]["start"])

    def test_inexact_case_cannot_select_a_member(self):
        run, _, manifest = self.run_extractor({"Coin": ["NEXTCOINCLAIMID"]})
        self.assertNotEqual(run.returncode, 0)
        self.assertIn("found 0", run.stdout + run.stderr)
        self.assertIsNone(manifest)

    def test_equal_spans_across_files_and_shared_field_within_a_file(self):
        run, source, _ = self.run_extractor({"Coin": ["nextCoinClaimId", "coinLimit"],
                                            "Mint": ["nextMintClaimId", "mintLimit"]})
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        for stem in ("Coin", "Mint"):
            self.assertEqual(source.count(f"private uint next{stem}ClaimId = 1, {stem.lower()}Limit = 5;"), 1, source)
