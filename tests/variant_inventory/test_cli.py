"""Executable subprocess tests against the real CLI; no tool/classifier is imported."""
from __future__ import annotations
import argparse
import hashlib
import io
import json
import shutil
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest

sys.dont_write_bytecode = True
from fixtures import Fixture

TOOL = Path(__file__).resolve().parents[2] / "tools" / "variant_inventory" / "cli.py"
EVIDENCE = None


def sha(data):
    return hashlib.sha256(data).hexdigest()


def collection(output, name):
    result = []
    for path in sorted((output / name).glob("part-*.jsonl")):
        result.extend(json.loads(line) for line in path.read_text(encoding="utf-8").splitlines())
    return result


class ExecutableInventoryTests(unittest.TestCase):
    def setUp(self):
        if EVIDENCE:
            self.base = EVIDENCE / self._testMethodName
            self.base.mkdir()
        else:
            self.temp = tempfile.TemporaryDirectory(prefix="fixture-", dir=Path(__file__).parent)
            self.addCleanup(self.temp.cleanup)
            self.base = Path(self.temp.name)
        self.fixture = Fixture(self.base)
        self.calls = 0

    def run_tool(self, *extra, output=None):
        self.calls += 1
        output = output or self.base / ("output-" + str(self.calls))
        argv = [sys.executable, "-B", str(TOOL), "--audit", str(self.fixture.audit), "--out", str(output),
                "--chunk-rows", "7", "--chunk-bytes", "16384", *extra]
        proc = subprocess.run(argv, text=True, capture_output=True, timeout=120,
                              env={**os.environ, "PYTHONDONTWRITEBYTECODE": "1"})
        (self.base / ("command-%d.json" % self.calls)).write_text(json.dumps({
            "argv": argv, "exitCode": proc.returncode, "stdout": proc.stdout, "stderr": proc.stderr}, indent=2), encoding="utf-8")
        summary = json.loads((output / "summary.json").read_text()) if (output / "summary.json").exists() else None
        return proc, output, summary

    def success(self, result):
        proc, output, summary = result
        self.assertEqual(proc.returncode, 0, (proc.stdout, proc.stderr, summary))
        self.assertTrue(summary["inputEnumerationValid"])
        self.assertFalse(summary["globalDenominatorFinal"])
        self.assertEqual(summary["acceptedMechanisms"], 0)
        return output, summary

    def test_full_identity_variants_provenance_and_all_unresolved(self):
        out, summary = self.success(self.run_tool())
        items, deps = collection(out, "items"), collection(out, "dependencies")
        originals = {row["originalInputId"] for row in items}
        self.assertTrue(set(self.fixture.variant_ids).issubset(originals))
        variant_rows = [row for row in items if row["originalInputId"] in self.fixture.variant_ids]
        self.assertEqual(len(variant_rows), 3)
        self.assertEqual(len({row["id"] for row in variant_rows}), 3)
        self.assertEqual(len({row["configurationSha256"] for row in variant_rows}), 3)
        behaviors = [row for row in items if row["kind"] == "typed_behavior"]
        self.assertEqual(len(behaviors), 3)
        self.assertEqual(len({row["id"] for row in behaviors}), 3)
        self.assertEqual(len({row["configurationSha256"] for row in behaviors}), 3)
        direct = {row["fieldPath"]: row for row in deps if row["kind"] == "typed_resource_field" and row["fromId"] == self.fixture.a1}
        self.assertEqual(direct["$.local"]["toId"], self.fixture.a7)
        self.assertEqual(direct["$.cross"]["toId"], self.fixture.b7)
        self.assertNotEqual(direct["$.local"]["toId"], direct["$.cross"]["toId"])
        self.assertEqual(direct["$.cross"]["resolution"], "unverified_external_binding")
        self.assertFalse(direct["$.cross"]["nativeExternalBindingVerified"])
        self.assertEqual(direct["$.local"]["provenanceAliases"], 2)
        for field, expected in (("$.missing", "missing_object"), ("$.unbound", "missing_external_binding"),
                                ("$.ambiguous", "ambiguous_external_binding"), ("$.optional", "null_reference")):
            self.assertEqual(direct[field]["resolution"], expected)
        candidates = [row for row in deps if row["kind"] == "unresolved_candidate"]
        self.assertEqual({row["toId"] for row in candidates}, {self.fixture.b7, self.fixture.c7})
        for candidate in candidates:
            src = candidate["bindingSource"]
            self.assertEqual(src["input"], "relations.jsonl")
            with (self.fixture.audit / src["input"]).open("rb") as stream:
                stream.seek(src["byteOffset"])
                original = stream.read(src["byteLength"])
            self.assertEqual(sha(original), src["rowSha256"])
            self.assertEqual(json.loads(original)["id"], candidate["originalInputId"])
        gaps = collection(out, "gaps")
        self.assertTrue({"missing_object", "missing_external_binding", "ambiguous_external_binding"}.issubset({row["code"] for row in gaps}))
        raw_duplicates = [row for row in deps if row["kind"] == "audit_typed_reference" and row["originalInputId"] == "repeat-local"]
        self.assertEqual(len(raw_duplicates), 2)
        self.assertEqual(len({row["id"] for row in raw_duplicates}), 2)
        self.assertTrue(summary["traversal"]["completeForAdmittedEdges"])
        self.assertGreater(summary["traversal"]["duplicateCycleOrAliasRevisits"], 0)
        reachable = {row["vertexId"] for row in collection(out, "reachability")}
        self.assertTrue({self.fixture.a1, self.fixture.a7}.issubset(reachable))
        self.assertNotIn(self.fixture.b1, reachable)
        roots = collection(out, "roots")
        self.assertEqual(len(roots), 2)
        self.assertEqual(len({row["id"] for row in roots}), 2)
        self.assertTrue(roots[1]["duplicateOrAliasRoot"])
        self.assertEqual(summary["rawInputRows"]["inventory.jsonl"], len(self.fixture.inventory))
        self.assertEqual(len(collection(out, "reconciliation")), len(self.fixture.inventory))
        self.assertEqual(len({row["id"] for row in items}), len(items))
        for row in items + deps + gaps + roots:
            self.assertTrue(row["syncRequired"])
            self.assertFalse(row["terminal"])
            self.assertEqual(row["currentProductRegression"], "pending")
            self.assertEqual(row["localIndependent"], "unconfirmed")
        for row in items:
            self.assertFalse(row["visibleMechanismConfirmed"])
            self.assertFalse(row["runtimeReachabilityProven"])
            self.assertFalse(row["reachability"]["configurationOccurrenceReachabilityProven"])
            witness = row["reachability"]
            if witness["witnessRole"]:
                self.assertEqual(witness["witnessVertexId"], row["subjectId"] if witness["witnessRole"] == "subject" else row["ownerId"])
            src = row["source"]
            with (self.fixture.audit / src["input"]).open("rb") as stream:
                stream.seek(src["byteOffset"])
                original = stream.read(src["byteLength"])
            self.assertEqual(sha(original), src["rowSha256"])
            self.assertEqual(json.loads(original)["id"], row["originalInputId"])
        self.assertFalse(any(row["originalInputId"] == "native:synthetic:type:Neighbor" for row in items))

    def test_manifest_counts_hashes_and_determinism(self):
        one, summary = self.success(self.run_tool())
        two, _ = self.success(self.run_tool())
        for name in ("items", "dependencies", "roots", "reachability", "reconciliation"):
            self.assertEqual(collection(one, name), collection(two, name))
        counted = {}
        for entry in (one / "chunks.jsonl").read_text().splitlines():
            record = json.loads(entry)
            data = (one / record["path"]).read_bytes()
            self.assertEqual(sha(data), record["sha256"])
            self.assertEqual(len(data), record["bytes"])
            self.assertEqual(len(data.splitlines()), record["rows"])
            self.assertLessEqual(record["rows"], 7)
            counted[record["collection"]] = counted.get(record["collection"], 0) + record["rows"]
        self.assertEqual(counted, {name: info["rows"] for name, info in summary["outputs"]["collections"].items()})
        self.assertLess((one / "summary.json").stat().st_size, 32768)
        self.assertLess((one / "index.json").stat().st_size, 16384)
        identities = collection(one, "input_identities")
        for name in ("inputs.json", "inventory.jsonl", "relations.jsonl", "resource-details.jsonl", "enemy-boss-index.jsonl"):
            rows = [row for row in identities if row.get("role") == "audit_input" and Path(row["path"]).name == name]
            self.assertEqual({row["stage"] for row in rows}, {"before", "after"})
            self.assertEqual(len({row["sha256"] for row in rows}), 1)
        self.assertFalse((one / ".disposable-index.sqlite").exists())

    def test_deleted_input_and_hash_drift(self):
        original = self.fixture.native[1].read_bytes()
        self.fixture.native[1].write_bytes(original + b"changed")
        proc, out, summary = self.run_tool()
        self.assertEqual(proc.returncode, 2)
        self.assertFalse(summary["enumerationAttempted"])
        self.assertIn("input_hash_or_size_drift", summary["fatalCounts"])
        self.fixture.native[1].write_bytes(original)
        (self.fixture.audit / "inventory.jsonl").unlink()
        proc, out, summary = self.run_tool()
        self.assertEqual(proc.returncode, 2)
        self.assertIn("input_missing_or_unreadable", summary["fatalCounts"])
        self.assertFalse(summary["inputEnumerationValid"])
        self.fixture.write()
        self.fixture.native[1].unlink()
        proc, out, summary = self.run_tool()
        self.assertEqual(proc.returncode, 2)
        self.assertIn("input_missing_or_unreadable", summary["fatalCounts"])
        self.assertFalse(summary["enumerationAttempted"])

    def test_fresh_output_preserves_every_existing_byte(self):
        out, _ = self.success(self.run_tool())
        before = {str(path.relative_to(out)): sha(path.read_bytes()) for path in out.rglob("*") if path.is_file()}
        proc, _, _ = self.run_tool(output=out)
        self.assertEqual(proc.returncode, 3)
        after = {str(path.relative_to(out)): sha(path.read_bytes()) for path in out.rglob("*") if path.is_file()}
        self.assertEqual(before, after)
        self.assertEqual(json.loads(proc.stdout)["error"], "output_already_exists")

    def test_malformed_detail_and_typed_reference_remain_explicit(self):
        self.fixture.details.append(self.fixture.detail(self.fixture.a1, []))
        self.fixture.details[0]["tree"]["badPointer"] = {"m_FileID": "1", "m_PathID": 7}
        self.fixture.write()
        with (self.fixture.audit / "resource-details.jsonl").open("ab") as stream:
            stream.write(b'{"incomplete":\n')
        proc, out, summary = self.run_tool()
        self.assertEqual(proc.returncode, 2)
        for error in ("malformed_resource_detail", "malformed_typed_reference", "malformed_jsonl_row"):
            self.assertIn(error, summary["fatalCounts"])
        self.assertEqual(summary["rawInputRows"]["resource-details.jsonl"], len(self.fixture.details) + 1)
        self.assertTrue(any(row["resolution"] == "malformed_typed_reference" for row in collection(out, "dependencies")))
        self.assertTrue(any(row["kind"] == "unresolved_input_row" for row in collection(out, "items")))
        self.assertTrue(any(row["kind"] == "unresolved_detail" for row in collection(out, "items")))

    def test_conflicting_same_full_identity_is_ambiguous_not_name_fallback(self):
        duplicate = self.fixture.object(self.fixture.b7, "Material", "")
        duplicate["name"] = "ConflictingConfiguration"
        self.fixture.inventory.append(duplicate)
        self.fixture.write()
        proc, out, summary = self.run_tool()
        self.assertEqual(proc.returncode, 2)
        self.assertIn("duplicate_inventory_identity", summary["fatalCounts"])
        cross = [row for row in collection(out, "dependencies") if row["kind"] == "typed_resource_field" and row["fieldPath"] == "$.cross"]
        self.assertEqual(len(cross), 1)
        self.assertEqual(cross[0]["resolution"], "ambiguous_object")
        self.assertEqual(cross[0]["toId"], self.fixture.b7)
        self.assertEqual(cross[0]["candidateCount"], 2)

    def test_deleted_target_and_audit_pointer_conflict(self):
        self.fixture.inventory = [row for row in self.fixture.inventory if row["id"] != self.fixture.b7]
        self.fixture.details = [row for row in self.fixture.details if row["id"] != self.fixture.b7]
        self.fixture.relations.append(self.fixture.relation(self.fixture.a1, self.fixture.c7,
            "$.wrongAssertion", self.fixture.ptr(0, 7), "wrong-target"))
        self.fixture.write()
        proc, out, summary = self.run_tool()
        self.assertEqual(proc.returncode, 2)
        rows = collection(out, "dependencies")
        cross = next(row for row in rows if row["kind"] == "typed_resource_field" and row["fieldPath"] == "$.cross")
        self.assertEqual(cross["resolution"], "missing_object")
        conflict = next(row for row in rows if row["kind"] == "audit_typed_reference" and row["originalInputId"] == "wrong-target")
        self.assertEqual(conflict["resolution"], "audit_pointer_target_conflict")
        self.assertEqual(conflict["toId"], self.fixture.a7)
        self.assertEqual(conflict["reportedTargetId"], self.fixture.c7)

    def test_cycle_bound_is_explicit_and_never_complete(self):
        proc, out, summary = self.run_tool("--max-traversal-edges", "1")
        self.assertEqual(proc.returncode, 2)
        self.assertFalse(summary["traversal"]["completeForAdmittedEdges"])
        self.assertFalse(summary["globalDenominatorFinal"])
        self.assertIn("reference_closure_traversal_bounded", summary["fatalCounts"])
        self.assertTrue(collection(out, "frontier"))
        self.assertTrue(collection(out, "items"))

    def test_detail_bound_remains_explicit(self):
        proc, out, summary = self.run_tool("--max-tree-nodes", "4")
        self.assertEqual(proc.returncode, 2)
        self.assertIn("detail_traversal_limit", summary["fatalCounts"])
        self.assertFalse(summary["inputEnumerationValid"])
        self.assertFalse(summary["globalDenominatorFinal"])
        boundaries = [row for row in collection(out, "gaps") if row["code"] == "detail_traversal_limit"]
        self.assertTrue(boundaries)
        self.assertTrue(all(row["source"]["rowSha256"] and row["jsonPointer"] for row in boundaries))

    def test_audit_only_pointer_keeps_original_relation_identity(self):
        self.fixture.details = [row for row in self.fixture.details if row["id"] != self.fixture.a1]
        self.fixture.write()
        out, summary = self.success(self.run_tool())
        self.assertIn("resource_detail_missing", summary["gapCounts"])
        bindings = [row for row in collection(out, "items") if row.get("observationOrigin") == "audit_only_no_detail"]
        self.assertGreaterEqual(len(bindings), 2)
        for binding in bindings:
            src = binding["source"]
            self.assertEqual(src["input"], "relations.jsonl")
            with (self.fixture.audit / src["input"]).open("rb") as stream:
                stream.seek(src["byteOffset"])
                original = stream.read(src["byteLength"])
            self.assertEqual(sha(original), src["rowSha256"])
            self.assertEqual(json.loads(original)["id"], binding["originalInputId"])

    def test_independent_verifier_checks_every_row_and_detects_source_drift(self):
        out, summary = self.success(self.run_tool())
        verifier = Path(__file__).with_name("verify_output.py")
        def verify(name):
            argv = [sys.executable, "-B", str(verifier), "--inventory", str(out), "--audit", str(self.fixture.audit),
                    "--out", str(self.base / name)]
            proc = subprocess.run(argv, text=True, capture_output=True, timeout=120)
            (self.base / (name + "-command.json")).write_text(json.dumps({"argv": argv, "exitCode": proc.returncode,
                "stdout": proc.stdout, "stderr": proc.stderr}, indent=2), encoding="utf-8")
            self.assertTrue((self.base / name / "verification.json").exists(), (proc.stdout, proc.stderr))
            report = json.loads((self.base / name / "verification.json").read_text())
            return proc, report
        proc, report = verify("verified-original")
        self.assertEqual(proc.returncode, 0, (proc.stdout, proc.stderr))
        self.assertTrue(report["evidenceChecksPassed"])
        self.assertEqual(report["exactCollectionCounts"]["items"], summary["outputs"]["collections"]["items"]["rows"])
        self.assertEqual(report["unresolvedPointersWithoutGap"], 0)
        self.assertEqual(report["resourceRelationshipOccurrencesMissing"], 0)
        self.assertEqual(report["resourceRelationshipOccurrencesAccounted"], len(self.fixture.relations))
        self.assertGreater(report["sourceCoordinateReferencesChecked"], 0)
        self.fixture.inventory[0]["syntheticDrift"] = True
        self.fixture.write()
        proc, report = verify("verified-drift")
        self.assertEqual(proc.returncode, 1, (proc.stdout, proc.stderr))
        self.assertFalse(report["evidenceChecksPassed"])
        self.assertGreater(report["errorCounts"]["source_byte_coordinates_and_hash"], 0)

    def test_independent_verifier_rejects_dropped_original_relation(self):
        out, _ = self.success(self.run_tool())
        original_hashes = {str(path.relative_to(out)): sha(path.read_bytes()) for path in out.rglob("*") if path.is_file()}
        damaged = self.base / "damaged-output"
        shutil.copytree(out, damaged)
        target = next(row for row in collection(out, "dependencies") if row["kind"] == "audit_typed_reference")
        source_line = target["source"]["line"]
        removed = 0
        for part in (damaged / "dependencies").glob("part-*.jsonl"):
            keep = []
            for line in part.read_bytes().splitlines(keepends=True):
                row = json.loads(line)
                src = row.get("source") or {}
                if src.get("input") == "relations.jsonl" and src.get("line") == source_line:
                    removed += 1
                else:
                    keep.append(line)
            part.write_bytes(b"".join(keep))
        self.assertGreater(removed, 0)
        (self.base / "deliberate-corruption.json").write_text(json.dumps({"sourceLine": source_line,
            "originalInputId": target["originalInputId"], "removedDependencyRows": removed,
            "preservedOriginalOutput": str(out), "corruptedCopy": str(damaged)}, indent=2), encoding="utf-8")
        check_out = self.base / "verified-missing-relation"
        argv = [sys.executable, "-B", str(Path(__file__).with_name("verify_output.py")), "--inventory", str(damaged),
                "--audit", str(self.fixture.audit), "--out", str(check_out)]
        proc = subprocess.run(argv, text=True, capture_output=True, timeout=120)
        (self.base / "verifier-command.json").write_text(json.dumps({"argv": argv, "exitCode": proc.returncode,
            "stdout": proc.stdout, "stderr": proc.stderr}, indent=2), encoding="utf-8")
        self.assertEqual(proc.returncode, 1, (proc.stdout, proc.stderr))
        report = json.loads((check_out / "verification.json").read_text())
        self.assertGreater(report["resourceRelationshipOccurrencesMissing"], 0)
        self.assertIn("all_original_resource_relationship_occurrences_accounted", report["errorCounts"])
        self.assertEqual(original_hashes, {str(path.relative_to(out)): sha(path.read_bytes()) for path in out.rglob("*") if path.is_file()})

    def test_embedded_configurations_keep_indices_unproven(self):
        tree = self.fixture.details[0]["tree"]
        tree["_serializedStateKeys"] = ["AttackBehaviors"]
        tree["_serializedStateValues"] = [json.dumps([{"$type": "SameAttack", "ShootPoint": 0,
                                                  "Selector": {"scriptTypeName": "SameBulletScript"}}])]
        tree["_objectReferences"] = [self.fixture.ptr(0, 7)]
        self.fixture.write()
        out, summary = self.success(self.run_tool())
        self.assertIn("fullinspector_integer_object_binding_unproven", summary["gapCounts"])
        selectors = [row for row in collection(out, "items") if row["kind"] == "bullet_script_selector"]
        self.assertEqual(len(selectors), 1)
        self.assertIn("_serializedStateValues[0]:AttackBehaviors", selectors[0]["fieldPath"])
        self.assertFalse(selectors[0]["runtimeReachabilityProven"])
        self.assertFalse(any(row["fieldPath"].endswith(".ShootPoint") for row in collection(out, "dependencies")))


def main():
    global EVIDENCE
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence-out", type=Path, required=True)
    args = parser.parse_args()
    EVIDENCE = args.evidence_out.resolve()
    EVIDENCE.mkdir(parents=True, exist_ok=False)
    stream, started = io.StringIO(), time.time()
    suite = unittest.defaultTestLoader.loadTestsFromTestCase(ExecutableInventoryTests)
    result = unittest.TextTestRunner(stream=stream, verbosity=2).run(suite)
    text = stream.getvalue()
    (EVIDENCE / "test-results.txt").write_text(text, encoding="utf-8")
    report = {"argv": [sys.executable, *sys.argv], "testsRun": result.testsRun,
              "failures": len(result.failures), "errors": len(result.errors),
              "elapsedSeconds": round(time.time() - started, 3), "exitCode": 0 if result.wasSuccessful() else 1,
              "toolSha256": sha(TOOL.read_bytes()), "testSha256": sha(Path(__file__).read_bytes()),
              "toolSources": {path.name: sha(path.read_bytes()) for path in sorted(TOOL.parent.glob("*.py"))},
              "fixtureSha256": sha(Path(__file__).with_name("fixtures.py").read_bytes()),
              "verifierSha256": sha(Path(__file__).with_name("verify_output.py").read_bytes())}
    (EVIDENCE / "test-summary.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(text)
    print(json.dumps(report, sort_keys=True))
    return report["exitCode"]


if __name__ == "__main__":
    raise SystemExit(main())
