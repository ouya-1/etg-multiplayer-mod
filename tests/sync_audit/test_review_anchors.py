import ast
import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[2]
TOOLS = PROJECT / "tools/sync_audit"
sys.path.insert(0, str(TOOLS))
SOURCE = Path(os.environ.get("ETGM_AUDIT_REVIEW_SOURCE", str(TOOLS / "review.py")))
spec = importlib.util.spec_from_file_location("review_anchors_under_test", SOURCE)
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)


class ReviewAnchorTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.project = Path(self.temp.name)
        self.path = self.project / "Example.cs"
        self.text = "header\nbefore();\n    exact();\nafter();\nbefore();\n    exact();\nafter();\n"
        self.write(self.text)

    def write(self, text):
        self.path.write_bytes(text.encode("utf-8"))
        self.baseline = {str(self.path): review.digest(self.path)}

    def anchor(self, text):
        return review.anchor(self.project, self.baseline, "Example.cs", text)

    def test_single_line_identity_unchanged(self):
        self.assertEqual(self.anchor("exact();"), {
            "path": str(self.path), "sha256": review.digest(self.path),
            "lines": [3, 6], "text": "exact();",
            "basis": "human_source_review_checked_against_frozen_bytes"})

    def test_multiline_exact_starts_and_full_evidence(self):
        text = "before();\n    exact();\nafter();"
        value = self.anchor(text)
        self.assertEqual(value["lines"], [2, 5])
        self.assertEqual(value["text"], text)
        self.assertEqual(value["sha256"], review.digest(self.path))

    def test_crlf_and_lf_sources(self):
        for newline in ("\n", "\r\n"):
            with self.subTest(newline=newline):
                self.write(self.text.replace("\n", newline))
                self.assertEqual(self.anchor("before();\n    exact();")["lines"], [2, 5])

    def test_multiline_requires_every_contiguous_line(self):
        for missing in ("before();\n    changed();\nafter();",
                        "before();\nafter();", "before();\nexact();"):
            with self.subTest(missing=missing), self.assertRaisesRegex(ValueError, "Review anchor absent"):
                self.anchor(missing)

    def test_hash_drift_still_refused(self):
        self.path.write_bytes((self.text + "// changed\n").encode("utf-8"))
        with self.assertRaisesRegex(ValueError, "Review input changed"):
            self.anchor("before();\n    exact();")

    def test_missing_baseline_still_refused(self):
        self.baseline.clear()
        with self.assertRaisesRegex(ValueError, "Review input changed or absent"):
            self.anchor("exact();")

    def test_actual_build_anchor_collection(self):
        # Execute build's own anchor statements, stopping before graph traversal.
        tree = ast.parse(SOURCE.read_text(encoding="utf-8-sig"))
        build = next(n for n in tree.body if isinstance(n, ast.FunctionDef) and n.name == "build")
        selected = []
        for node in build.body:
            names = {t.id for t in node.targets if isinstance(t, ast.Name)} if isinstance(node, ast.Assign) else set()
            if "resource_nodes" in names:
                break
            if "anchors" in names or selected:
                selected.append(node)
        self.assertTrue(selected)
        # The retained baseline binds unchanged native inputs; current source is rebound below.
        inputs = json.loads((PROJECT / "local/sync-audit-20261009-000500/inputs.json").read_text())
        baseline = {r["path"]: r["sha256"] for r in inputs["files"]}
        baseline.update({str(p): review.digest(p) for p in (PROJECT / "src").glob("*.cs")})
        scope = dict(vars(review), project=PROJECT, baseline=baseline)
        exec(compile(ast.Module(body=selected, type_ignores=[]), str(SOURCE), "exec"), scope)
        anchors = scope["anchors"]
        for prefix in ("coin_terminal_", "coin_admission_", "coin_order_", "coin_snapshot_",
                       "coin_adopt_", "coin_grant_", "coin_capacity_"):
            self.assertTrue(any(key.startswith(prefix) for key in anchors), prefix)
        value = anchors["coin_order_remove_cut"]
        self.assertIn("\n", value["text"])
        self.assertTrue(value["lines"])


if __name__ == "__main__":
    unittest.main()
