import importlib.util
import json
from pathlib import Path
import tempfile
import unittest


SOURCE = Path(__file__).resolve().parents[2] / "tools/sync_inventory.py"
spec = importlib.util.spec_from_file_location("inventory_integrity_under_test", SOURCE)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class InventoryIntegrityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.out = self.root / "validation"
        self.path = self.root / "index.json"
        self.item = self.root / "items.jsonl"
        self.edge = self.root / "edges.jsonl"
        self.items = [
            dict(id="a", kind="method", currentState="pending-item-review", terminal=False),
            dict(id="b", kind="resource", currentState="verified", terminal=True)]
        self.edges = [dict(edge=dict(id="a-to-b", **{"from": "a", "to": "b"}))]
        self.index = dict(schema=1, records=2, terminal=1, dependencyCount=1,
                          states={"pending-item-review": 1, "verified": 1},
                          byKind={"method": 1, "resource": 1},
                          denominators={"inventoryRecords": 2})
        self.prepare()

    def prepare(self):
        for path, records in ((self.item, self.items), (self.edge, self.edges)):
            path.write_text("".join(json.dumps(row) + "\n" for row in records), encoding="utf-8")
        self.index["chunks"] = [dict(module.identity(self.item), count=len(self.items),
                                     firstId=self.items[0]["id"], lastId=self.items[-1]["id"])]
        self.index["dependencyShards"] = [dict(module.identity(self.edge), count=len(self.edges))]
        self.save()

    def save(self):
        self.path.write_text(json.dumps(self.index), encoding="utf-8")

    def validate(self):
        return module.validate_index(self.path, self.out)

    def reject(self, message):
        with self.assertRaisesRegex(ValueError, message):
            self.validate()
        self.assertFalse((self.out / "result.json").exists())

    def test_actual_validator_preserves_counts_and_does_not_claim_acceptance(self):
        before = [module.identity(path) for path in (self.path, self.item, self.edge)]
        result = self.validate()
        self.assertEqual((result["records"], result["terminal"], result["dependencies"]), (2, 1, 1))
        self.assertFalse(result["currentProductCoverageVerified"])
        self.assertFalse(result["semanticExhaustionVerified"])
        self.assertEqual(before, [module.identity(path) for path in (self.path, self.item, self.edge)])

    def test_chunk_byte_drift_rejected(self):
        self.item.write_text(self.item.read_text() + "\n", encoding="utf-8")
        self.reject("identity drift")

    def test_dependency_byte_drift_rejected(self):
        self.edge.write_text(self.edge.read_text() + "\n", encoding="utf-8")
        self.reject("identity drift")

    def test_aggregate_record_drift_rejected(self):
        self.index["records"] = 1
        self.save()
        self.reject("aggregate counts")

    def test_terminal_count_drift_rejected(self):
        self.index["terminal"] = 2
        self.save()
        self.reject("aggregate counts")

    def test_kind_count_drift_rejected(self):
        self.index["byKind"]["resource"] = 2
        self.save()
        self.reject("aggregate counts")

    def test_state_count_drift_rejected(self):
        self.index["states"] = {"verified": 2}
        self.save()
        self.reject("aggregate counts")

    def test_denominator_drift_rejected(self):
        self.index["denominators"]["inventoryRecords"] = 100
        self.save()
        self.reject("aggregate counts")

    def test_dependency_total_drift_rejected(self):
        self.index["dependencyCount"] = 2
        self.save()
        self.reject("aggregate counts")

    def test_chunk_bounds_drift_rejected(self):
        self.index["chunks"][0]["lastId"] = "a"
        self.save()
        self.reject("bounds/count")

    def test_duplicate_item_across_chunks_rejected(self):
        self.index["chunks"].append(self.index["chunks"][0].copy())
        self.save()
        self.reject("Duplicate inventory item ID")

    def test_duplicate_dependency_across_shards_rejected(self):
        self.index["dependencyShards"].append(self.index["dependencyShards"][0].copy())
        self.save()
        self.reject("Duplicate dependency ID")

    def test_boolean_marker_is_not_integer(self):
        self.items[0]["terminal"] = 1
        self.prepare()
        self.reject("must be boolean")

    def test_boolean_aggregate_is_not_integer(self):
        self.index["terminal"] = True
        self.save()
        self.reject("nonnegative integers")

    def test_empty_inventory_is_valid_without_claiming_exhaustion(self):
        self.index.update(chunks=[], dependencyShards=[], records=0, terminal=0,
                          dependencyCount=0, states={}, byKind={},
                          denominators={"inventoryRecords": 0})
        self.save()
        result = self.validate()
        self.assertEqual(result["records"], 0)
        self.assertFalse(result["semanticExhaustionVerified"])

    def test_unknown_schema_rejected(self):
        self.index["schema"] = 99
        self.save()
        self.reject("Unsupported")

    def test_existing_evidence_directory_not_overwritten(self):
        self.validate()
        before = module.identity(self.out / "result.json")
        with self.assertRaises(FileExistsError):
            self.validate()
        self.assertEqual(module.identity(self.out / "result.json"), before)

    def test_missing_dependency_target_is_not_false_semantic_resolution(self):
        self.edges[0]["edge"]["to"] = "external-unresolved"
        self.prepare()
        self.assertFalse(self.validate()["semanticExhaustionVerified"])


if __name__ == "__main__":
    unittest.main()
