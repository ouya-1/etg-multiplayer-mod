"""Artifact checker tests; synthetic bytes are not native audio parsing evidence."""
import copy
import hashlib
import json
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PROJECT / "tools"))
import sync_audio_review as checker


class AudioReviewTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="ear-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.inventory = self.root / "inventory"
        self.inventory.mkdir()
        source = self.root / "source.jsonl"
        source.write_bytes(b'{"a":1}\n')
        sha = hashlib.sha256(source.read_bytes()).hexdigest()
        inp = {"id": checker.stable_id("input", str(source), sha),
               "path": str(source), "sha256": sha, "size": source.stat().st_size,
               "role": "audit_evidence", "status": "parsed"}
        item = {"id": checker.stable_id("item", "named_event", {"name": "Play_Test"}),
                "kind": "named_event", "identity": {"name": "Play_Test"},
                "occurrence_count": 1, **checker.POLICY}
        provenance = {"record_sha256": sha, "byte_offset": 0, "byte_length": 8, "line": 1}
        occ = {"id": checker.stable_id("occurrence", item["id"], inp["id"], provenance, {}),
               "item_id": item["id"], "input_id": inp["id"], "provenance": provenance,
               "detail": {}, "input_status": "parsed", "parse_valid": True, **checker.POLICY}
        gap = {"id": 1, "kind": "unmapped", "input_id": inp["id"],
               "affected_count": 2, "severity": "gap", **checker.POLICY}
        fact = {"id": 1, "kind": "observed", "input_id": inp["id"], "data": {}, **checker.POLICY}
        self.rows = {"inputs": [inp], "items": [item], "occurrences": [occ],
                     "gaps": [gap], "facts": [fact]}
        dep = checker.identity(source)
        self.result = {
            "schema": "etg.offline-audio-inventory.v1", "policy": copy.deepcopy(checker.POLICY),
            "input_integrity_valid": True, "inventory_only": True, "usable_as_sync_coverage": False,
            "exit_code": 2, "status": "completed_with_explicit_gaps",
            "runtime_ownership_unresolved_items": 1, "tool_hashes": [dep], "dependency_hashes": [dep],
            "input_counts_by_role": {"audit_evidence": 1}, "input_counts_by_status": {"parsed": 1},
            "item_counts_by_type": {"named_event": 1}, "occurrence_counts_by_type": {"named_event": 1},
            "gap_counts_by_type": {"unmapped": 2}, "gap_counts_by_severity": {"gap": 2},
            "fact_counts_by_type": {"observed": 1}}
        self.index = {"schema": self.result["schema"], "scope": "offline_audio_metadata_only", "exit_code": 2}

    def publish(self):
        chunks = {}
        for name, rows in self.rows.items():
            path = self.inventory / (name + ".jsonl")
            path.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
            entry = checker.identity(path)
            entry.update(path=path.name, rows=len(rows))
            chunks[name] = {"rows": len(rows), "chunks": [entry]}
        self.result["outputs"] = self.index["chunks"] = chunks
        self.metadata()

    def metadata(self):
        path = self.inventory / "result.json"
        path.write_text(json.dumps(self.result), encoding="utf-8")
        self.index["result"] = {"path": path.name, "sha256": checker.identity(path)["sha256"]}
        (self.inventory / "index.json").write_text(json.dumps(self.index), encoding="utf-8")

    def run_check(self):
        return checker.review(self.inventory / "index.json", self.root / "review")

    def reject(self, pattern):
        self.publish()
        with self.assertRaisesRegex((ValueError, sqlite3.IntegrityError), pattern):
            self.run_check()

    def test_valid_all_rows_and_explicit_gap_not_acceptance(self):
        self.publish()
        report = self.run_check()
        self.assertEqual(report["counts"], dict.fromkeys(checker.STREAMS, 1))
        self.assertEqual(report["sourceByteCoordinatesChecked"], 1)
        self.assertEqual(report["itemsClosed"], 0)
        self.assertFalse(report["globalDenominatorFinal"])

    def test_promoted_policy_rejected(self):
        self.rows["items"][0]["terminal"] = True
        self.reject("Row policy")

    def test_no_known_gap_is_supported_scope_only(self):
        self.rows["gaps"] = []
        self.result.update(exit_code=0, status="completed_supported_scope_only",
                           gap_counts_by_type={}, gap_counts_by_severity={})
        self.index["exit_code"] = 0
        self.publish()
        report = self.run_check()
        self.assertEqual(report["counts"]["gaps"], 0)
        self.assertFalse(report["globalDenominatorFinal"])

    def test_result_policy_integer_rejected(self):
        self.result["policy"]["terminal"] = 0
        self.reject("Unexpected inventory policy")

    def test_boolean_policy_is_not_integer(self):
        self.rows["items"][0]["terminal"] = 0
        self.reject("Row policy")

    def test_dangling_item_rejected(self):
        self.rows["occurrences"][0]["item_id"] = "missing"
        self.reject("Dangling item")

    def test_dangling_input_rejected(self):
        self.rows["facts"][0]["input_id"] = "missing"
        self.reject("Dangling input")

    def test_item_identity_rejected(self):
        self.rows["items"][0]["identity"]["name"] = "Changed"
        self.reject("Item identity")

    def test_duplicate_id_rejected(self):
        self.rows["gaps"].append(copy.deepcopy(self.rows["gaps"][0]))
        self.reject("UNIQUE constraint")

    def test_occurrence_count_rejected(self):
        self.rows["items"][0]["occurrence_count"] = 2
        self.reject("Item occurrence count")

    def test_source_coordinate_checked_even_with_recomputed_occurrence_id(self):
        row = self.rows["occurrences"][0]
        row["provenance"]["byte_offset"] = 1
        row["id"] = checker.stable_id("occurrence", row["item_id"], row["input_id"], row["provenance"], row["detail"])
        self.reject("Source coordinate")

    def test_aggregate_rejected(self):
        self.result["gap_counts_by_type"]["unmapped"] = 1
        self.reject("Aggregate mismatch")

    def test_boolean_count_rejected(self):
        self.rows["items"][0]["occurrence_count"] = True
        self.reject("Invalid nonnegative")

    def test_integrity_gap_rejected(self):
        self.rows["gaps"][0]["severity"] = "integrity"
        self.reject("integrity gap")

    def test_native_input_drift_rejected(self):
        self.publish()
        (self.root / "source.jsonl").write_bytes(b"changed\n")
        with self.assertRaisesRegex(ValueError, "File hash mismatch"):
            self.run_check()

    def test_duplicate_chunk_rejected(self):
        self.publish()
        self.index["chunks"]["facts"]["chunks"] *= 2
        self.metadata()
        with self.assertRaisesRegex(ValueError, "Duplicate chunk"):
            self.run_check()

    def test_outside_chunk_rejected(self):
        self.publish()
        self.index["chunks"]["facts"]["chunks"][0]["path"] = "../source.jsonl"
        self.metadata()
        with self.assertRaisesRegex(ValueError, "Artifact path outside"):
            self.run_check()

    def test_chunk_count_rejected(self):
        self.publish()
        self.index["chunks"]["facts"]["chunks"][0]["rows"] = 2
        self.metadata()
        with self.assertRaisesRegex(ValueError, "Chunk row count"):
            self.run_check()

    def test_duplicate_json_keys_rejected(self):
        self.publish()
        path = self.inventory / "index.json"
        path.write_text('{"schema":1,"schema":2}', encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Duplicate JSON key"):
            self.run_check()

    def test_no_overwrite(self):
        self.publish()
        self.run_check()
        with self.assertRaises(FileExistsError):
            self.run_check()


if __name__ == "__main__":
    unittest.main()
