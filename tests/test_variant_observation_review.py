"""Coordinator regressions against the actual variant CLI, with synthetic inputs."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import unittest

sys.dont_write_bytecode = True
PROJECT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(PROJECT / "tests" / "variant_inventory"))
from fixtures import Fixture


def digest(value):
    return hashlib.sha256(json.dumps(value, ensure_ascii=True, sort_keys=True,
                                     separators=(",", ":")).encode()).hexdigest()


class ObservationTests(unittest.TestCase):
    root = None
    tool = None

    def setUp(self):
        self.directory = self.root / hashlib.sha256(self._testMethodName.encode()).hexdigest()[:8]
        self.directory.mkdir()
        self.fixture = Fixture(self.directory)

    def run_cli(self):
        self.fixture.write()
        output = self.directory / "output"
        command = [sys.executable, "-B", str(self.tool), "--audit",
                   str(self.fixture.audit), "--out", str(output)]
        result = subprocess.run(command, capture_output=True, text=True, timeout=120)
        (self.directory / "command.json").write_text(json.dumps({
            "command": command, "exitCode": result.returncode,
            "stdout": result.stdout, "stderr": result.stderr}, indent=2), encoding="utf-8")
        self.assertEqual(result.returncode, 0, result.stderr)
        summary = json.loads((output / "summary.json").read_text(encoding="utf-8"))
        self.assertTrue(summary["inputEnumerationValid"])
        self.assertFalse(summary["globalDenominatorFinal"])
        self.assertEqual(summary["acceptedMechanisms"], 0)
        collections = {}
        for name in ("items", "dependencies"):
            collections[name] = [json.loads(line)
                                 for path in sorted((output / name).glob("part-*.jsonl"))
                                 for line in path.read_text(encoding="utf-8").splitlines()]
        return collections

    def add_original(self, field, value):
        row = {"id": self.fixture.a1 + ":observation:legacy",
               "kind": "behavior_variant", "owner": self.fixture.a1,
               "value": value, "evidence": {**self.fixture.evidence(self.fixture.a1),
                                           "property": field}}
        self.fixture.inventory.append(row)
        return row["id"]

    def contexts(self, data, pointers):
        return {row["jsonPointer"]: row["configurationContextItemId"]
                for row in data["dependencies"] if row["kind"] == "typed_resource_field"
                and row["fromId"] == self.fixture.a1 and row.get("jsonPointer") in pointers}

    def test_legacy_dot_path_does_not_merge_two_precise_contexts(self):
        first = {"$type": "First", "Target": self.fixture.ptr(0, 7)}
        second = {"$type": "Second", "Target": self.fixture.ptr(0, 999)}
        self.fixture.details[0]["tree"].update({"a.b": first, "a": {"b": second}})
        self.add_original("$.a.b", first)
        data = self.run_cli()
        contexts = self.contexts(data, {"/a.b/Target", "/a/b/Target"})
        self.assertEqual(set(contexts), {"/a.b/Target", "/a/b/Target"})
        self.assertEqual(len(set(contexts.values())), 2,
                         "Distinct JSON Pointer configurations share a legacy alias context.")
        items = {row["id"]: row for row in data["items"]}
        self.assertEqual(items[contexts["/a.b/Target"]]["configurationSha256"], digest(first))
        self.assertEqual(items[contexts["/a/b/Target"]]["configurationSha256"], digest(second))

    def test_different_payload_at_same_legacy_location_is_not_original_context(self):
        old = {"$type": "Original", "Target": self.fixture.ptr(0, 7)}
        current = {"$type": "Changed", "Target": self.fixture.ptr(0, 999)}
        original = self.add_original("$.Changed", old)
        self.fixture.details[0]["tree"]["Changed"] = current
        data = self.run_cli()
        context = self.contexts(data, {"/Changed/Target"})["/Changed/Target"]
        items = {row["id"]: row for row in data["items"]}
        self.assertNotEqual(items[context]["originalInputId"], original,
                            "Legacy location silently selected a conflicting original payload.")
        self.assertEqual(items[context]["configurationSha256"], digest(current))
        self.assertTrue(any(row["originalInputId"] == original for row in data["items"]))

    def test_matching_legacy_observation_preserves_both_sources_and_pending_status(self):
        value = {"$type": "Matching", "Target": self.fixture.ptr(0, 7)}
        original = self.add_original("$.Matching", value)
        self.fixture.details[0]["tree"]["Matching"] = value
        data = self.run_cli()
        context = self.contexts(data, {"/Matching/Target"})["/Matching/Target"]
        items = {row["id"]: row for row in data["items"]}
        self.assertEqual(items[context]["configurationSha256"], digest(value))
        self.assertTrue(any(row["originalInputId"] == original for row in data["items"]))
        self.assertTrue(any(row["kind"] == "configuration_evidence_alias"
                            and row.get("originalInputId") == original
                            and row["source"]["input"] == "resource-details.jsonl"
                            for row in data["dependencies"]))
        for row in data["items"]:
            self.assertFalse(row["terminal"])
            self.assertFalse(row["visibleMechanismConfirmed"])

    def test_equal_named_configurations_without_legacy_alias_remain_distinct(self):
        value = {"$type": "Same", "Target": self.fixture.ptr(0, 7)}
        self.fixture.details[0]["tree"]["Separate"] = [value, value]
        data = self.run_cli()
        contexts = self.contexts(data, {"/Separate/0/Target", "/Separate/1/Target"})
        self.assertEqual(len(set(contexts.values())), 2)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--tool", type=Path, default=PROJECT / "tools/variant_inventory/cli.py")
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    ObservationTests.root, ObservationTests.tool = args.out, args.tool.resolve()
    paths = [Path(__file__), PROJECT / "tests/variant_inventory/fixtures.py",
             *sorted(args.tool.parent.glob("*.py"))]
    identities_before = [{"path": str(path.resolve()), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
                         for path in paths]
    result = unittest.TextTestRunner(verbosity=2).run(
        unittest.defaultTestLoader.loadTestsFromTestCase(ObservationTests))
    identities = [{"path": str(path.resolve()), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
                  for path in paths]
    if identities != identities_before:
        raise ValueError("Test or tool inputs changed during the regression.")
    (args.out / "result.json").write_text(json.dumps({
        "command": [sys.executable, *sys.argv], "tests": result.testsRun,
        "failures": len(result.failures), "errors": len(result.errors),
        "failureDetails": [{"test": test.id(), "traceback": trace} for test, trace in result.failures],
        "errorDetails": [{"test": test.id(), "traceback": trace} for test, trace in result.errors],
        "exitCode": 0 if result.wasSuccessful() else 1,
        "identities": identities, "nativeRuntime": False,
        "globalDenominatorFinal": False}, indent=2), encoding="utf-8")
    return 0 if result.wasSuccessful() else 1


if __name__ == "__main__":
    raise SystemExit(main())
