import datetime
import hashlib
import io
import json
from pathlib import Path
import random
import unittest

import audit_content_store as store


ROOT = Path(__file__).resolve().parent / (
    "audit-store-tests-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S-%f"))
ROOT.mkdir()


class ContentStoreTests(unittest.TestCase):
    def setUp(self):
        self.home = ROOT / hashlib.sha256(self._testMethodName.encode()).hexdigest()[:4]
        self.home.mkdir()
        self.storage = self.home / "store"

    def keep(self, name, data):
        source = self.home / name
        source.write_bytes(data)
        recipe, added = store.retain(source, hashlib.sha256(data).hexdigest(), self.storage)
        output = io.BytesIO()
        store.reconstruct(recipe, self.storage, output)
        self.assertEqual(output.getvalue(), data)
        self.assertEqual(source.read_bytes(), data)
        return source, recipe, added

    def test_exact_binary_crlf_unicode_and_no_final_newline(self):
        self.keep("mixed.jsonl", b'{"a":"\xe4\xb8\xad"}\r\n{}\n\x00\xffno-newline')

    def test_empty_and_single_line_larger_than_chunk_limit(self):
        self.keep("empty.json", b"")
        _, recipe, _ = self.keep("huge.json", b"x" * (store.MAX_CHUNK * 2 + 17))
        self.assertEqual(len(recipe["chunks"]), 3)

    def test_insert_delete_reorder_and_duplicate_reuses_content(self):
        rng = random.Random(42)
        lines = [json.dumps({"id": i, "v": rng.randbytes(350).hex()}).encode() + b"\n"
                 for i in range(12000)]
        data = b"".join(lines)
        _, _, first_added = self.keep("first.jsonl", data)
        _, _, identical_added = self.keep("copy.jsonl", data)
        self.assertEqual(identical_added, 0)
        changed = b"".join(lines[:2000] + [b'{"new":1}\n'] + lines[2001:9000] +
                           lines[10000:] + lines[9000:10000])
        _, _, added = self.keep("changed.jsonl", changed)
        self.assertLess(added, first_added // 2)

    def test_input_hash_drift_refused_without_touching_source(self):
        source = self.home / "drift.json"
        source.write_bytes(b"preserve")
        with self.assertRaisesRegex(ValueError, "Input identity drift"):
            store.retain(source, "0" * 64, self.storage)
        self.assertEqual(source.read_bytes(), b"preserve")

    def test_corrupt_chunk_and_recipe_are_refused(self):
        _, recipe, _ = self.keep("original.json", b"must remain exact")
        bad_recipe = dict(recipe, sha256="0" * 64)
        with self.assertRaisesRegex(ValueError, "does not match original"):
            store.reconstruct(bad_recipe, self.storage)
        chunk = store.chunk_path(self.storage, recipe["chunks"][0][0])
        chunk.write_bytes(b"corrupt")
        with self.assertRaisesRegex(ValueError, "Corrupt chunk"):
            store.reconstruct(recipe, self.storage)
        with self.assertRaisesRegex(ValueError, "Existing chunk is corrupt"):
            store.retain(self.home / "original.json", recipe["sha256"], self.storage)

    def test_path_traversal_and_invalid_sizes_refused(self):
        with self.assertRaisesRegex(ValueError, "Invalid chunk identity"):
            store.chunk_path(self.storage, "../../escape")
        _, recipe, _ = self.keep("a.json", b"abc")
        recipe["chunks"][0][1] = store.MAX_CHUNK + 1
        with self.assertRaisesRegex(ValueError, "Invalid chunk size"):
            store.reconstruct(recipe, self.storage)


if __name__ == "__main__":
    suite = unittest.defaultTestLoader.loadTestsFromTestCase(ContentStoreTests)
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    store.fresh_json(ROOT / "result.json", dict(
        status="PASS" if result.wasSuccessful() else "FAIL", checks=result.testsRun,
        failures=len(result.failures), errors=len(result.errors),
        scriptSha256=store.digest(__file__), helperSha256=store.digest(store.__file__)))
    print("RESULT=" + str(ROOT / "result.json"), flush=True)
    raise SystemExit(0 if result.wasSuccessful() else 1)
