import ast
import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[2] / "tools/sync_audit"
sys.path.insert(0, str(TOOLS))
from finalize import merge_sorted

SOURCE = Path(os.environ.get("ETGM_AUDIT_REVIEW_SOURCE", str(TOOLS / "review.py")))
spec = importlib.util.spec_from_file_location("review_sites_under_test", SOURCE)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


def emitted_sites(anchors):
    """Execute the actual build site's creation and write statements, without the graph scan."""
    tree = ast.parse(SOURCE.read_text(encoding="utf-8"))
    build = next(node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name == "build")
    selected = []
    for node in build.body:
        if isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == "sites" for t in node.targets):
            selected.append(node)
        if isinstance(node, ast.Expr) and isinstance(node.value, ast.Call):
            call = node.value
            if isinstance(call.func, ast.Name) and call.func.id == "write_rows" and any(
                    isinstance(n, ast.Constant) and n.value == "review-inventory.jsonl" for n in ast.walk(call)):
                selected.append(node)
    if len(selected) != 2:
        raise AssertionError("Expected the actual site assignment and inventory write")
    result = []
    scope = dict(vars(module), anchors=anchors, out=Path("unused"),
                 write_rows=lambda path, values: result.extend(values))
    exec(compile(ast.Module(body=selected, type_ignores=[]), str(SOURCE), "exec"), scope)
    return result, scope["sites"]


class ReviewSiteTests(unittest.TestCase):
    def evidence(self):
        return {"basis": "human_source_review_checked_against_frozen_bytes",
                "path": "src/EtgMultiplayerCurrency.cs", "sha256": "A" * 64,
                "lines": [1548], "text": "incomeInstalledNamespace = recoveryReadiness.Current;"}

    def test_shared_income_coin_anchor_merges_without_conflict(self):
        rows, aliases = emitted_sites({"recovery_income_14": self.evidence(), "recovery_coin_4": self.evidence()})
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "inventory.jsonl"
            self.assertEqual(merge_sorted(path, [iter(rows)]), 1)
            self.assertEqual(len([json.loads(line) for line in path.read_text().splitlines()]), 1)
        self.assertEqual(aliases["recovery_income_14"]["id"], aliases["recovery_coin_4"]["id"])
        self.assertEqual(rows[0]["names"], ["recovery_coin_4", "recovery_income_14"])

    def test_single_site_keeps_physical_identity(self):
        evidence = self.evidence()
        rows, aliases = emitted_sites({"only": evidence})
        self.assertEqual(len(rows), 1)
        self.assertEqual(rows[0]["id"], "review-site:" + module.stable_id(evidence))
        self.assertEqual(rows[0]["name"], "only")
        self.assertEqual(rows[0]["evidence"], evidence)
        self.assertEqual(rows[0]["processed"], "version_checked_source_anchor")
        self.assertEqual(aliases["only"]["id"], rows[0]["id"])

    def test_alias_iteration_order_does_not_change_output(self):
        pairs = [("z", self.evidence()), ("a", self.evidence()), ("m", self.evidence())]
        first, _ = emitted_sites(dict(pairs))
        second, _ = emitted_sites(dict(reversed(pairs)))
        self.assertEqual(first, second)
        self.assertEqual(len(first), 1)
        self.assertEqual(first[0]["names"], ["a", "m", "z"])

    def test_name_similarity_never_merges_distinct_evidence(self):
        for field, value in (("path", "src/Other.cs"), ("sha256", "B" * 64),
                             ("lines", [1549]), ("text", "different();"),
                             ("basis", "different_evidence_basis")):
            with self.subTest(field=field):
                different = dict(self.evidence(), **{field: value})
                rows, aliases = emitted_sites({"same_1": self.evidence(), "same_2": different})
                self.assertEqual(len(rows), 2)
                self.assertNotEqual(aliases["same_1"]["id"], aliases["same_2"]["id"])
                self.assertEqual(len({row["id"] for row in rows}), 2)

    def test_many_shared_sites_keep_every_alias_and_reference(self):
        anchors = {"shared_" + str(i): self.evidence() for i in range(256)}
        rows, aliases = emitted_sites(anchors)
        self.assertEqual(len(rows), 1)
        self.assertEqual(set(rows[0]["names"]), set(anchors))
        self.assertEqual(set(aliases), set(anchors))
        self.assertEqual({row["id"] for row in aliases.values()}, {rows[0]["id"]})

    def test_empty_anchors(self):
        self.assertEqual(emitted_sites({}), ([], {}))


if __name__ == "__main__":
    unittest.main()
