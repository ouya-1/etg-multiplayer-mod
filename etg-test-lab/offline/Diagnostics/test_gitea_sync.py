import sys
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


if __name__ == "__main__":
    unittest.main()
