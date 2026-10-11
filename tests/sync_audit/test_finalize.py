import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools/sync_audit"))
from finalize import annotated_issues, entry_commands, merge_sorted, powershell_literal


class FinalAssemblyTests(unittest.TestCase):
    def test_powershell_entry_quotes_paths_and_has_no_placeholder(self):
        directory = r"G:\Game Folder\O'Brien\local\sync-audit-001"
        cecil = r"C:\Tool Folder\Mono.Cecil.dll"
        entry = entry_commands(directory, cecil)
        self.assertEqual(powershell_literal(directory), "'" + directory.replace("'", "''") + "'")
        self.assertIn("--out " + powershell_literal(directory), entry["query"])
        self.assertIn("$cecil = " + powershell_literal(cecil), entry["reproduce"])
        self.assertIn("$reuse = " + powershell_literal(directory), entry["reproduce"])
        self.assertNotIn("<", "\n".join(entry["reproduce"]))
        self.assertIn("TypeTreeGeneratorAPI==0.0.10", entry["dependencyPreparation"]["withoutReuse"])

    def test_review_edges_and_base_edges_merge_without_losing_provenance(self):
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "relations.jsonl"
            a = {"id": "a", "evidence": {"path": "original.cs", "line": 10}}
            z = {"id": "z", "evidence": {"review": "wall", "condition": "ordering only"}}
            self.assertEqual(merge_sorted(output, [iter([a]), iter([a, z])]), 2)
            rows = [json.loads(line) for line in output.read_text().splitlines()]
            self.assertEqual(rows, [a, z])

    def test_identity_conflict_fails_instead_of_overwriting(self):
        with tempfile.TemporaryDirectory() as directory:
            with self.assertRaisesRegex(ValueError, "Conflicting final identity"):
                merge_sorted(Path(directory) / "output", [iter([{"id": "a", "value": 1}]),
                                                        iter([{"id": "a", "value": 2}])])

    def test_unknown_has_site_scoped_non_authoritative_probe(self):
        with tempfile.TemporaryDirectory() as directory:
            source = Path(directory) / "issues.jsonl"
            source.write_text(json.dumps({"id": "x", "kind": "virtual_dispatch", "subject": "assembly:V:method:M@IL12",
                                          "evidence": {"offset": 12}}) + "\n", encoding="utf-8")
            row = next(annotated_issues(source))
            self.assertEqual(row["id"], "x")
            self.assertEqual(row["minimumValidation"]["scope"], row["subject"])
            self.assertIn("concrete receiver type", row["minimumValidation"]["probe"])
            self.assertEqual(row["minimumValidation"]["authorization"], "plan_only_no_game_launch")
