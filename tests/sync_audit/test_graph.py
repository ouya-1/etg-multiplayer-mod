import importlib.util
from contextlib import redirect_stdout
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[2] / "tools/sync_audit"
sys.path.insert(0, str(TOOLS))

from audit import canonical, stable_id
from graph import build, merge_node, reachable, rows, unique_target
from resources import ReferenceGraph, clean, pointers, repair_generated_containers


class References(unittest.TestCase):
    def graph(self):
        graph = ReferenceGraph()
        graph.add("v1:A", "a.assets", "bundleA", [{"path": "archive:/b.assets", "guid": "g"}], [1, 2])
        graph.add("v1:B", "b.assets", "bundleB", [{"path": "a.assets", "guid": "h"}], [1, 3])
        return graph

    def test_cross_file_reference(self):
        result = self.graph().resolve("v1:A", {"m_FileID": 1, "m_PathID": 3})
        self.assertEqual(result["target"], "v1:B:object:3")

    def test_cycle_is_finite(self):
        graph = self.graph()
        self.assertEqual(graph.resolve("v1:B", {"m_FileID": 1, "m_PathID": 1})["target"], "v1:A:object:1")
        self.assertEqual(reachable({"a": ["b"], "b": ["a"]}, "a"), {"a", "b"})

    def test_same_name_different_objects_not_merged(self):
        graph = self.graph()
        self.assertNotEqual(graph.resolve("v1:A", {"m_FileID": 0, "m_PathID": 1})["target"],
                            graph.resolve("v1:B", {"m_FileID": 0, "m_PathID": 1})["target"])
        graph.add("v1:C", "b.assets", "bundleC", [], [3])
        self.assertEqual(graph.resolve("v1:A", {"m_FileID": 1, "m_PathID": 3})["status"], "ambiguous_file")

    def test_null_missing_invalid_distinct(self):
        graph = self.graph()
        for pointer, status in [({"m_FileID": 99, "m_PathID": 0}, "null"),
                                ({"m_FileID": 99, "m_PathID": 1}, "invalid_file_id"),
                                ({"m_FileID": 1, "m_PathID": 99}, "missing_object")]:
            self.assertEqual(graph.resolve("v1:A", pointer)["status"], status)

    def test_missing_external_file_is_retained(self):
        graph = ReferenceGraph()
        graph.add("a", "a", "a", [{"path": "unknown.assets"}], [1])
        self.assertEqual(graph.resolve("a", {"m_FileID": 1, "m_PathID": 2})["status"], "missing_file")

    def test_version_namespace_and_mutation_change_association(self):
        first = self.graph().resolve("v1:A", {"m_FileID": 1, "m_PathID": 3})
        second = self.graph().resolve("v1:A", {"m_FileID": 1, "m_PathID": 2})
        self.assertEqual(first["status"], "resolved")
        self.assertEqual(second["status"], "missing_object")
        self.assertNotEqual(stable_id("hash1", 3), stable_id("hash2", 3))

    def test_property_provenance_and_missing_script(self):
        data = {"m_Component": [{"component": {"m_FileID": 0, "m_PathID": 7}}],
                "m_Script": {"m_FileID": 0, "m_PathID": 0}, "opaque": b"\x00"}
        result = dict(pointers(data))
        self.assertEqual(result["$.m_Component[0].component"]["m_PathID"], 7)
        self.assertEqual(self.graph().resolve("v1:A", result["$.m_Script"])["status"], "null")


class Determinism(unittest.TestCase):
    def test_unknown_component_is_preserved_by_real_graph_builder(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory)
            native = {"id": "assembly:v:type:Known", "kind": "type", "name": "Known",
                      "assembly": "Assembly-CSharp", "symbol": "Assembly-CSharp::Known"}
            resources = [
                {"id": "resource:v:object:" + str(i), "kind": "resource_object", "name": name,
                 "script": {"status": "resolved", "assembly": "Assembly-CSharp.dll", "namespace": "", "class": name},
                 "evidence": {"path": "fixture.assets", "hash": "v", "pathId": i}}
                for i, name in enumerate(("Known", "KnownButMissing"), 1)]
            for filename in ("code-inventory", "code-relations", "code-unresolved", "resource-inventory",
                             "resource-relations", "resource-unresolved", "resource-details",
                             "derived-inventory", "derived-relations", "derived-unresolved"):
                data = [native] if filename == "code-inventory" else resources if filename == "resource-inventory" else []
                (out / (filename + ".jsonl")).write_text("".join(canonical(row) + "\n" for row in data), encoding="utf-8")
            with redirect_stdout(io.StringIO()):
                build(out)
            issues = list(rows(out / "base-unresolved.jsonl"))
            self.assertEqual([(r["kind"], r["subject"]) for r in issues],
                             [("unknown_component_class", "resource:v:object:2")])
            bindings = [r for r in rows(out / "base-relations.jsonl") if r["kind"] == "component_type"]
            self.assertEqual([(r["from"], r["to"]) for r in bindings],
                             [("resource:v:object:1", native["id"])])

    def test_sort_and_duplicate_elimination(self):
        self.assertEqual(canonical({"b": 2, "a": 1}), canonical({"a": 1, "b": 2}))
        self.assertEqual(unique_target({"x": ["b", "b"]}, "x"), "b")
        self.assertIsNone(unique_target({"x": ["b", "a"]}, "x"))
        self.assertIsNone(unique_target({}, "unknown-component"))

    def test_origins_survive_dedup(self):
        a = {"id": "same", "kind": "type", "name": "T", "evidence": {"path": "build.dll", "hash": "h"}}
        b = {"id": "same", "kind": "type", "name": "T", "evidence": {"path": "installed.dll", "hash": "h"}}
        merged = merge_node(a, b)
        self.assertEqual(len(merged["origins"]), 2)
        self.assertEqual(merged, merge_node(merged, b))
        with self.assertRaisesRegex(ValueError, "Conflicting stable identity"):
            merge_node(merged, {**b, "name": "Wrong"})

    def test_nonfinite_and_opaque_values_are_explicit(self):
        data = clean({"a": float("nan"), "b": b"\x01\x02"})
        self.assertEqual(data["a"]["nonfinite"], "nan")
        self.assertEqual(data["b"]["binaryLength"], 2)
        json.loads(canonical(data))

    def test_inheritance_event_resolution_never_guesses(self):
        symbols = {"base::Event": ["v1:Base.Event"], "handler": ["v1:Child.Handler"]}
        adjacency = {"v1:Child": ["v1:Base"], "v1:Base": ["v1:Base.Event"],
                     "v1:Base.Event": ["v1:Child.Handler"]}
        self.assertIn(unique_target(symbols, "handler"), reachable(adjacency, "v1:Child"))
        self.assertIsNone(unique_target(symbols, "unresolved-reflection"))

    def test_generated_list_string_not_scalar_string(self):
        class Node:
            def __init__(self, kind, children=()):
                self.m_Type = kind
                self.m_Children = list(children)
        scalar = Node("string", [Node("Array", [Node("int"), Node("char")])])
        vector = Node("string", [Node("Array", [Node("int"), scalar])])
        self.assertEqual(repair_generated_containers(vector), 1)
        self.assertEqual(vector.m_Type, "vector")
        self.assertEqual(scalar.m_Type, "string")
        self.assertEqual(repair_generated_containers(vector), 0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
