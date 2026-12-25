import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "tools"))
import gitea_sync as sync


class TestLabScope(unittest.TestCase):
    def test_lab_sources_and_coverage_are_reviewable(self):
        for path in ("COVERAGE_LEDGER.md", "runner/DriverPlugin.cs", "catalog/catalog.json",
                     "sweep/run_item_sweep.ps1", "compare/compare_run.py"):
            with self.subTest(path=path):
                self.assertIsNone(sync.path_problem("etg-test-lab/" + path))

    def test_only_the_exact_lab_root_is_added(self):
        for path in ("tests/test_gitea_sync.py", "etg-test-lab-copy/README.md",
                     "unreviewed/etg-test-lab/script.py"):
            with self.subTest(path=path):
                self.assertIsNotNone(sync.path_problem(path))

    def test_lab_keeps_repository_exclusions(self):
        for path in ("runner/plugin.DLL", "probes/bin/output.cs", "build/results.json",
                     "sweep/__pycache__/item.pyc", "runner/credentials.json", ".env",
                     "decompiled/Item.cs", "save_backup/config.json", "run/player.log"):
            with self.subTest(path=path):
                self.assertIsNotNone(sync.path_problem("etg-test-lab/" + path))


class DocumentBudgetTests(unittest.TestCase):
    def test_staged_utf8_bytes_before_content_deduplication(self):
        for name, limit in (("NEXT_GOAL.md", 4096), ("PROJECT_STATUS.md", 8192)):
            with self.subTest(name=name), tempfile.TemporaryDirectory() as folder:
                root = Path(folder)
                sync.git(root, "init", "-q")
                document = root / "docs" / "current" / name
                document.parent.mkdir(parents=True)
                (root / ".gitattributes").write_bytes(b"*.md -text\n")
                exact = "中文\r\n".encode("utf-8").ljust(limit, b".")
                document.write_bytes(exact)
                other = root / "docs" / "notes.md"
                other.write_bytes(exact + b"\n")
                sync.git(root, "add", ".gitattributes", "docs")
                document.write_bytes(other.read_bytes())
                checked = set()
                sync.check_tree(root, checked=checked)
                sync.git(root, "add", document.relative_to(root).as_posix())
                document.write_bytes(exact)
                with self.assertRaisesRegex(sync.SyncError, f"{name}: {limit + 1} bytes"):
                    sync.check_tree(root, checked=checked)


if __name__ == "__main__":
    unittest.main()
