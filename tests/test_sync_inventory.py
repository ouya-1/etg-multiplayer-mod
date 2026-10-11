import contextlib
import importlib.util
import io
import json
from pathlib import Path
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[1] / "tools/sync_inventory.py"
spec = importlib.util.spec_from_file_location("sync_inventory", TOOL)
inventory = importlib.util.module_from_spec(spec)
spec.loader.exec_module(inventory)


class InventoryTests(unittest.TestCase):
    def test_all_records_retained_no_automatic_promotion(self):
        with tempfile.TemporaryDirectory() as directory:
            project = Path(directory)
            run, audit = project / "local/sync-implementation-test", project / "audit"
            run.mkdir(parents=True)
            audit.mkdir()
            (project / "tools").mkdir()
            def document(path, value):
                path.write_text(json.dumps(value), encoding="utf-8")
            def rows(path, values):
                path.write_text("".join(json.dumps(v) + "\n" for v in values), encoding="utf-8")
            document(run / "before.json", {})
            groups = [{"id": "group-" + str(i), "remaining": [], "evidence": [], "status": "in-progress"}
                      for i in range(8)]
            document(run / "matrix-v4.json", {"groups": groups, "checkpoint": {"original": True}})
            document(project / "tools/sync_implementation_progress.json", {
                "groups": groups, "protocol": 121, "remainingCommon": ["all"], "status": "in-progress"})
            document(project / "tools/sync_scope_extension.json", {"faults": ["loss", "wrap"], "objective": "all"})
            document(audit / "inputs.json", {"files": [], "exclusions": [
                {"path": str(project / "audio.bank"), "reason": "old-scan-omission"}]})
            rows(audit / "inventory.jsonl", [{"id": "a", "kind": "animation_event", "name": "fire"},
                  {"id": "b", "kind": "method", "name": "callback"},
                  {"id": "a", "kind": "animation_event", "name": "fire"}])
            rows(audit / "coverage.jsonl", [{"subject": "a", "id": "coverage:a",
                  "verificationLevel": "old-pass", "categories": ["presentation"], "tests": ["old"]}])
            rows(audit / "relations.jsonl", [{"id": "edge", "from": "a", "to": "b", "kind": "callback"}])
            rows(audit / "unresolved.jsonl", [{"kind": "virtual_dispatch", "subject": "b"}])
            for name in ("findings.jsonl", "resource-details.jsonl", "enemy-boss-index.jsonl"):
                rows(audit / name, [])
            catalog = project / "catalog.jsonl"
            rows(catalog, [{"id": "file", "kind": "current_src_file", "name": "new.cs"},
                           {"id": "member", "kind": "current_src_declaration", "owner": "file"}])
            out = run / "full-inventory-test"
            with contextlib.redirect_stdout(io.StringIO()):
                inventory.build(project, run, audit, catalog, out, 5)
            index = json.loads((out / "index.json").read_text())
            matrix = json.loads((run / "matrix-v5.json").read_text())
            items = {row["id"]: row for chunk in index["chunks"] for _, row in inventory.rows(chunk["path"])}
            self.assertEqual(index["records"], len(items))
            self.assertEqual(index["records"], 12)
            self.assertEqual(index["dependencyCount"], 2)
            self.assertEqual(index["duplicateIdenticalRows"], 1)
            self.assertFalse(index["scopeComplete"])
            self.assertEqual(matrix["completion"]["terminal"], 0)
            self.assertEqual([group["id"] for group in matrix["groups"]],
                             [group["id"] for group in groups])
            self.assertEqual(matrix["checkpoint"]["previousCheckpoint"], {"original": True})
            self.assertFalse(items["a"]["terminal"])
            self.assertFalse(items["a"]["historicalCoverage"]["currentProductPathVerified"])
            self.assertEqual(items["a"]["sync"]["proposal"], "event-channel")
            self.assertTrue(items["b"]["sync"]["required"])
            self.assertIn("prior-scanner-omission:" + str(project / "audio.bank"), items)
            self.assertTrue(all(not row["localIndependent"]["proposed"] for row in items.values()))
            self.assertTrue(all(row["faultApplicability"]["wrap"] == "pending-item-decision" for row in items.values()))
            self.assertEqual(sum(x["count"] for x in index["chunks"]), len(items))
            with self.assertRaises(FileExistsError):
                inventory.build(project, run, audit, catalog, out, 5)


if __name__ == "__main__":
    unittest.main()
