import sys
from pathlib import Path
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools/sync_audit"))
from audit import digest
from pipeline import STAGES, cached_stage_valid, changed_inputs, checked_output, stage_key


class PipelineTests(unittest.TestCase):
    def test_source_mutation_invalidates_code_not_resources(self):
        inputs = {"files": [{"path": "src/C.cs", "sha256": "OLD", "role": "current_product_source"},
                            {"path": "EtG_Data/a", "sha256": "A", "role": "resource_container"}]}
        tools = {n: n for _, names, _ in STAGES.values() for n in names}
        before = {s: stage_key(s, inputs, tools, {}, {}) for s in ("code", "resources")}
        inputs["files"][0]["sha256"] = "NEW"
        self.assertNotEqual(before["code"], stage_key("code", inputs, tools, {}, {}))
        self.assertEqual(before["resources"], stage_key("resources", inputs, tools, {}, {}))

    def test_missing_and_changed_inputs_are_explicit(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "input"
            path.write_bytes(b"old")
            inputs = {"files": [{"path": str(path), "sha256": digest(path), "role": "fixture"}]}
            self.assertEqual(changed_inputs(inputs), [])
            path.write_bytes(b"new")
            self.assertEqual(len(changed_inputs(inputs)), 1)
            path.unlink()
            self.assertIsNone(changed_inputs(inputs)[0]["after"])

    def test_output_cannot_escape_audit_directory(self):
        with tempfile.TemporaryDirectory() as directory:
            project = Path(directory).resolve()
            self.assertEqual(checked_output(project, project / "local/sync-audit-test"), project / "local/sync-audit-test")
            with self.assertRaises(ValueError):
                checked_output(project, project / "src")

    def test_cache_requires_current_key_outputs_and_graph_database(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory)
            outputs = {}
            for name in STAGES["graph"][2]:
                (out / name).write_bytes(b"output")
                outputs[name] = digest(out / name)
            record = {"key": "current", "outputs": outputs}
            self.assertFalse(cached_stage_valid(out, "graph", record, "current"))
            (out / "audit.sqlite").write_bytes(b"database")
            record["cacheOnly"] = {"audit.sqlite": digest(out / "audit.sqlite")}
            self.assertTrue(cached_stage_valid(out, "graph", record, "current"))
            self.assertFalse(cached_stage_valid(out, "graph", record, "new-key"))
            (out / "audit.sqlite").write_bytes(b"corrupt")
            self.assertFalse(cached_stage_valid(out, "graph", record, "current"))
