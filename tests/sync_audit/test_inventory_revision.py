import copy
import importlib.util
import json
import os
from pathlib import Path
import tempfile
import unittest


SOURCE = Path(__file__).resolve().parents[2] / "tools/sync_inventory.py"
spec = importlib.util.spec_from_file_location(
    "inventory_under_test", os.environ.get("ETGM_INVENTORY_SOURCE", str(SOURCE)))
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class InventoryRevisionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.project = Path(self.temp.name).resolve()
        self.run = self.project / "local/sync-implementation-fixture"
        self.audit = self.project / "local/audit-fixture"
        self.out = self.run / "full-inventory-fixture"
        self.catalog = self.project / "catalog.jsonl"
        self.run.mkdir(parents=True)
        self.audit.mkdir(parents=True)
        (self.project / "tools").mkdir()
        self.write(self.run / "before.json", {})
        self.write(self.project / "tools/sync_scope_extension.json",
                   dict(objective="All visible mechanisms", faults=["loss", "recovery"]))
        self.groups = [
            dict(id="group-%d" % i, remaining=["first", "second"],
                 status="partial-regression", evidence=[]) for i in range(8)]
        self.progress = dict(groups=self.groups, protocol=122, remainingCommon=[])
        self.prior_rows = [
            dict(id=g["id"] + ":remaining:" + str(i), group=g["id"], requirement=name,
                 state="open", verifiedEvidence=[], closureRequires="actual-product evidence")
            for g in self.groups for i, name in enumerate(g["remaining"], 1)]
        self.prior_rows[0].update(state="verified-offline", scope="common path only",
                                  verifiedEvidence=[dict(path="retained-evidence", sha256="ABCD")])
        self.closeout = self.run / "eight-group-closeout-v8.json"
        self.prior = dict(schema=4, groups=copy.deepcopy(self.groups),
                          completion=dict(terminal=0, total=6, denominatorFinal=False))
        self.write(self.audit / "inputs.json", dict(files=[], exclusions=[]))
        for name in ("inventory", "coverage", "findings", "relations", "unresolved",
                     "resource-details", "enemy-boss-index"):
            (self.audit / (name + ".jsonl")).write_text("", encoding="utf-8")
        self.catalog.write_text("", encoding="utf-8")

    def write(self, path, value):
        path.write_text(json.dumps(value), encoding="utf-8")

    def prepare(self):
        self.write(self.closeout, self.prior_rows)
        self.prior["eightGroupCloseout"] = module.identity(self.closeout)
        self.write(self.run / "matrix-v8.json", self.prior)
        self.write(self.project / "tools/sync_implementation_progress.json", self.progress)

    def build(self, version=9):
        module.build(self.project, self.run, self.audit, self.catalog, self.out, version)
        return (json.loads((self.out / "eight-group-closeout.json").read_text()),
                json.loads((self.run / ("matrix-v%d.json" % version)).read_text()))

    def test_reordered_and_removed_remaining_preserve_original_ids_and_evidence(self):
        self.groups[0]["remaining"] = ["second"]
        self.groups[1]["remaining"].reverse()
        self.prepare()
        rows, _ = self.build()
        self.assertEqual(rows, self.prior_rows)

    def test_new_requirement_appends_without_reusing_removed_id(self):
        self.groups[0]["remaining"] = ["second", "new work"]
        self.prepare()
        rows, _ = self.build()
        self.assertEqual(rows[:len(self.prior_rows)], self.prior_rows)
        self.assertEqual(len(rows), len(self.prior_rows) + 1)
        self.assertEqual(rows[-1]["id"], "group-0:remaining:3")
        self.assertEqual(rows[-1]["requirement"], "new work")
        self.assertEqual(rows[-1]["state"], "open")

    def test_matrix_schema_and_previous_identity_survive(self):
        self.prepare()
        before = module.identity(self.run / "matrix-v8.json")
        _, matrix = self.build()
        self.assertEqual(matrix["schema"], 4)
        self.assertEqual(matrix["previousMatrix"], before)
        self.assertEqual(module.identity(self.run / "matrix-v8.json"), before)

    def test_duplicate_prior_id_is_not_silently_repaired(self):
        self.prior_rows.append(copy.deepcopy(self.prior_rows[0]))
        self.prepare()
        with self.assertRaises(ValueError):
            self.build()
        self.assertFalse((self.run / "matrix-v9.json").exists())

    def test_prior_closeout_hash_drift_refuses_new_matrix(self):
        self.prepare()
        self.write(self.closeout, [])
        with self.assertRaises(ValueError):
            self.build()
        self.assertFalse((self.run / "matrix-v9.json").exists())

    def test_unknown_prior_group_cannot_disappear(self):
        self.prior_rows[0]["group"] = "lost-group"
        self.prepare()
        with self.assertRaises(ValueError):
            self.build()

    def test_revision_must_advance_past_latest_matrix(self):
        self.prepare()
        with self.assertRaises(ValueError):
            self.build(version=7)
        self.assertFalse((self.run / "matrix-v7.json").exists())

    def test_first_inventory_exception_creates_initial_closeout(self):
        self.prepare()
        del self.prior["eightGroupCloseout"]
        self.write(self.run / "matrix-v8.json", self.prior)
        rows, _ = self.build()
        self.assertEqual(len(rows), 16)
        self.assertEqual(len({row["id"] for row in rows}), 16)
        self.assertTrue(all(row["state"] == "open" for row in rows))

    def test_existing_matrix_never_overwritten(self):
        self.prepare()
        before = module.identity(self.run / "matrix-v8.json")
        with self.assertRaises(FileExistsError):
            self.build(version=8)
        self.assertEqual(module.identity(self.run / "matrix-v8.json"), before)


if __name__ == "__main__":
    unittest.main()
