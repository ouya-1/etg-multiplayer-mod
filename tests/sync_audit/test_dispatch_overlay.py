import contextlib
import copy
import hashlib
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools"))
import sync_dispatch_overlay as module


class DispatchOverlayTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.raw = self.root / "unresolved.jsonl"
        self.annotations = self.root / "resolutions.jsonl"
        self.base = self.root / "base.json"
        self.result = self.root / "result.json"
        self.chunk = self.root / "items.jsonl"
        self.out = self.root / "overlay"
        # These bytes test provenance only. Cecil execution belongs to the resolver suite.
        self.native = self.root / "metadata.fixture"
        self.native.write_bytes(b"metadata-boundary-fixture")
        self.manifest = self.root / "inputs.json"
        self.manifest.write_text("{}", encoding="utf-8")
        self.tool = self.root / "resolver.fixture"
        self.tool.write_bytes(b"resolver-identity-boundary")
        self.site = dict(path=str(self.native), hash=module.identity(self.native)["sha256"],
                         token=0x06000001, ilOffset=12, opcode="callvirt")
        self.issues = [
            dict(id="other", kind="dynamic_entry", evidence={}),
            dict(id="v1", kind="virtual_dispatch", subject="caller",
                 evidence=dict(site=self.site, target="declared")),
            dict(id="v2", kind="virtual_dispatch", subject="second",
                 evidence=dict(site=self.site, target="virtual"))]
        self.target = dict(path=str(self.native), sha256=self.site["hash"], token=0x06000002,
                           signature="target", isVirtual=False, isFinal=False, declaringTypeSealed=False)
        self.resolved = [
            dict(rawId="v1", sourceLine=2, rawLineSha256="", site=self.site, declaredTarget="declared",
                 status="fixed-declared-target", reason="nonvirtual-declared-method", target=self.target),
            dict(rawId="v2", sourceLine=3, rawLineSha256="", site=self.site, declaredTarget="virtual",
                 status="runtime-dispatch", reason="overridable-virtual-target",
                 target=dict(self.target, isVirtual=True))]
        self.prepare()

    def dump(self, path, value):
        path.write_text(json.dumps(value), encoding="utf-8")

    def prepare(self):
        lines = [module.canonical(issue) for issue in self.issues]
        self.raw.write_bytes(b"\xef\xbb\xbf" + ("\r\n".join(lines) + "\r\n").encode())
        for row in self.resolved:
            row["rawLineSha256"] = hashlib.sha256(lines[row["sourceLine"] - 1].encode()).hexdigest().upper()
        self.write_annotations()
        items = [dict(id="enumeration-gap:" + hashlib.sha256(line.encode()).hexdigest(),
                      kind="enumeration_gap", terminal=False) for line in lines[1:]]
        items = {item["id"]: item for item in items}
        self.chunk.write_text("".join(module.canonical(item) + "\n" for item in items.values()), encoding="utf-8")
        self.inventory = dict(schema=1, records=3, terminal=0,
                              denominators=dict(inventoryRecords=3, confirmedIndependentVisibleMechanisms=None),
                              chunks=[module.identity(self.chunk)],
                              inputIdentities=[module.identity(self.raw), module.identity(self.manifest)])
        self.receipt = dict(
            schema=1, toolName="dispatch-resolution", readComplete=True, problemCount=0, exit=0,
            outputComplete=True, rowConservation=True, outcome="completed",
            productVerification=False, gameLaunched=False, deployed=False,
            counts={"fixed-declared-target": 1, "runtime-dispatch": 1, "unresolved": 0,
                    "virtualIssues": 2, "inputRows": 3, "otherRows": 1, "invalidRows": 0, "duplicateRawIds": 0},
            otherKinds={"dynamic_entry": 1},
            identities=dict(inputs=self.resolver_identity(self.manifest), unresolved=self.resolver_identity(self.raw),
                            tool=self.resolver_identity(self.tool), references=[]),
            nativeInputs=[dict(self.resolver_identity(self.native), hashMatched=True,
                               expectedSha256=self.site["hash"])])
        self.save()

    def resolver_identity(self, path):
        value = module.identity(path)
        value["bytes"] = value.pop("size")
        value["error"] = None
        return value

    def write_annotations(self):
        self.annotations.write_text("".join(module.canonical(row) + "\n" for row in self.resolved), encoding="utf-8")

    def save(self):
        self.write_annotations()
        self.receipt["resolutions"] = self.resolver_identity(self.annotations)
        self.dump(self.base, self.inventory)
        self.dump(self.result, self.receipt)

    def build(self):
        with contextlib.redirect_stdout(io.StringIO()):
            return module.build(self.base, self.result, self.out)

    def reject(self, text):
        self.save()
        with self.assertRaisesRegex(ValueError, text):
            self.build()
        self.assertFalse((self.out / "index.json").exists())

    def test_actual_join_retains_raw_gaps_and_denominator(self):
        before = [module.identity(p) for p in (self.base, self.raw, self.chunk, self.result)]
        result = self.build()
        self.assertEqual(result["records"], 2)
        self.assertEqual(result["itemsClosed"], 0)
        self.assertEqual(result["baseDenominators"], self.inventory["denominators"])
        self.assertFalse(result["coveragePromotion"])
        self.assertEqual(before, [module.identity(p) for p in (self.base, self.raw, self.chunk, self.result)])
        records = [row for chunk in result["chunks"] for _, row in module.rows(chunk["path"])]
        self.assertEqual([row["sourceLine"] for row in records], [2, 3])
        self.assertTrue(all(not row["terminal"] for row in records))

    def test_complete_partial_resolution_retains_unresolved(self):
        self.resolved[1].update(status="unresolved", reason="assembly-not-input-listed", target=None)
        self.receipt["counts"].update({"runtime-dispatch": 0, "unresolved": 1})
        self.receipt["exit"] = 1
        self.receipt["outcome"] = "partial-resolution"
        self.save()
        self.assertEqual(self.build()["byStatus"]["unresolved"], 1)

    def test_empty_virtual_set_is_valid_not_exhaustion(self):
        self.issues = self.issues[:1]
        self.resolved = []
        self.prepare()
        self.receipt["counts"].update({"fixed-declared-target": 0, "runtime-dispatch": 0,
                                      "virtualIssues": 0, "inputRows": 1})
        self.save()
        result = self.build()
        self.assertEqual(result["records"], 0)
        self.assertFalse(result["semanticExhaustionVerified"])

    def test_identical_raw_duplicates_remain_distinct_occurrences(self):
        self.issues.append(copy.deepcopy(self.issues[1]))
        self.resolved.append(dict(copy.deepcopy(self.resolved[0]), sourceLine=4))
        self.prepare()
        self.receipt["counts"].update({"fixed-declared-target": 2, "virtualIssues": 3,
                                      "inputRows": 4, "duplicateRawIds": 1})
        self.save()
        result = self.build()
        records = [row for chunk in result["chunks"] for _, row in module.rows(chunk["path"])]
        self.assertEqual([row["sourceLine"] for row in records], [2, 3, 4])
        self.assertEqual(records[0]["id"], records[2]["id"])

    def test_final_method_is_fixed(self):
        self.resolved[0]["target"] = dict(self.target, isVirtual=True, isFinal=True)
        self.resolved[0]["reason"] = "final-virtual-declared-method"
        self.save()
        self.assertEqual(self.build()["byStatus"]["fixed-declared-target"], 1)

    def test_sealed_declaring_type_is_fixed(self):
        self.resolved[0]["target"] = dict(self.target, isVirtual=True, declaringTypeSealed=True)
        self.resolved[0]["reason"] = "sealed-declaring-type"
        self.save()
        self.assertEqual(self.build()["byStatus"]["fixed-declared-target"], 1)

    def test_stale_raw_hash_rejected(self):
        self.resolved[0]["rawLineSha256"] = "0" * 64
        self.reject("occurrence identity")

    def test_missing_occurrence_rejected(self):
        self.resolved.pop()
        self.reject("Missing dispatch")

    def test_extra_occurrence_rejected(self):
        self.resolved.append(copy.deepcopy(self.resolved[-1]))
        self.reject("extra dispatch")

    def test_reordered_occurrences_rejected(self):
        self.resolved.reverse()
        self.reject("occurrence identity")

    def test_wrong_il_site_rejected(self):
        self.resolved[0]["site"] = dict(self.site, ilOffset=11)
        self.reject("occurrence identity")

    def test_wrong_declared_operand_rejected(self):
        self.resolved[0]["declaredTarget"] = "similar-name"
        self.reject("occurrence identity")

    def test_unbound_target_rejected(self):
        self.resolved[0]["target"] = dict(self.target, sha256="0" * 64)
        self.reject("Target is not hash-bound")

    def test_virtual_nonfinal_cannot_be_fixed(self):
        self.resolved[0]["target"] = dict(self.target, isVirtual=True)
        self.reject("not supported by metadata")

    def test_boolean_token_rejected(self):
        self.resolved[0]["target"] = dict(self.target, token=True)
        self.reject("Invalid target metadata")

    def test_unresolved_cannot_smuggle_positive_target(self):
        self.resolved[0]["status"] = "unresolved"
        self.reject("positive target")

    def test_wrong_original_gap_rejected(self):
        self.chunk.write_text('{"id":"wrong","kind":"enumeration_gap"}\n', encoding="utf-8")
        self.inventory["chunks"] = [module.identity(self.chunk)]
        self.reject("absent from the existing inventory")

    def test_same_records_from_different_source_not_original_input(self):
        self.inventory["inputIdentities"] = [module.identity(self.manifest)]
        self.reject("not the original inventory input")

    def test_counts_mismatch_rejected(self):
        self.receipt["counts"]["virtualIssues"] += 1
        self.reject("counts do not match")

    def test_bad_exit_rejected(self):
        self.receipt["exit"] = 1
        self.reject("exit does not match")

    def test_no_product_acceptance_in_resolver_receipt(self):
        self.receipt["productVerification"] = True
        self.reject("claims product acceptance")

    def test_incomplete_input_rejected(self):
        self.receipt["readComplete"] = False
        self.reject("incomplete")

    def test_input_problem_rejected(self):
        self.receipt["problemCount"] = 1
        self.reject("incomplete")

    def test_boolean_count_rejected(self):
        self.receipt["counts"]["runtime-dispatch"] = True
        self.reject("invalid")

    def test_invalid_outcome_rejected_even_when_rows_complete(self):
        self.receipt["outcome"] = "invalid-input"
        self.reject("invalid")

    def test_outcome_drift_rejected(self):
        self.receipt["outcome"] = "partial-resolution"
        self.reject("outcome does not match")

    def test_false_completeness_rejected(self):
        self.receipt["outputComplete"] = False
        self.reject("incomplete")

    def test_native_drift_rejected(self):
        self.native.write_bytes(b"drift")
        self.reject("identity drift")

    def test_no_overwrite(self):
        self.out.mkdir()
        with self.assertRaises(FileExistsError):
            self.build()


if __name__ == "__main__":
    unittest.main()
