from pathlib import Path
import sys
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'
sys.path.insert(0, str(TOOLS))
import audit_game_isolation as isolation


class IsolationEvidenceTests(unittest.TestCase):
    def receipt(self):
        return [f'System.Boolean {kind}::{name}(TestParameter{index})'
                for kind, names in isolation.METHODS.items() for index, name in enumerate(names)]

    def counters(self):
        return {'selfChecks': 39, isolation.STATS: 205, isolation.STORAGE: 28}

    def test_coverage_and_counters(self):
        isolation.validate_receipt(self.receipt(), self.counters())
        for lines in (self.receipt()[:-1], self.receipt()[:-1] + [self.receipt()[0]],
                      ['System.Boolean Steamworks.SteamUserStats::GetStat()'] + self.receipt()[1:]):
            with self.assertRaises(ValueError):
                isolation.validate_receipt(lines, self.counters())
        for key, value in [('selfChecks', 38), (isolation.STATS, 10), (isolation.STORAGE, 27),
                           (isolation.STATS, -1), (isolation.STATS, True), (isolation.STATS, 2**63)]:
            with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                isolation.validate_receipt(self.receipt(), dict(self.counters(), **{key: value}))

    def fixture(self, root):
        for role in ('A', 'B'):
            folder = root / role
            folder.mkdir()
            (folder / 'platform-preloader.txt').write_text('\n'.join(self.receipt()), encoding='utf-8')
            (folder / 'platform-isolation.tsv').write_text('type\tblockedCalls\n' + '\n'.join(
                f'{key}\t{value}' for key, value in self.counters().items()), encoding='utf-8')
            (folder / 'save-preloader.txt').write_text(str(folder / 'save'), encoding='utf-8')
            (folder / 'isolation.tsv').write_text(
                f'save\t{folder / "save"}\nlegacy\t{folder / "save-legacy"}\n'
                'preloaderSaveRedirect\tTrue\nruntimeSaveRedirect\tTrue', encoding='utf-8')

    def test_recorded_evidence_hashed_and_isolated(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            self.fixture(root)
            record = {'platformIsolationVersion': 1, 'isolationOnly': False}
            result = isolation.audit(root, record)
            self.assertEqual(len(result['roles']['A']['hashes']), 4)
            self.assertEqual(result['roles']['B']['blockedCallsIncludingSelfChecks'][isolation.STATS], 205)
            for bad in ({}, dict(record, isolationOnly=True), dict(record, platformIsolationVersion=True)):
                with self.assertRaises(ValueError):
                    isolation.audit(root, bad)
            (root / 'B' / 'save-preloader.txt').write_text('C:\\formal-save', encoding='utf-8')
            with self.assertRaisesRegex(ValueError, 'early save receipt mismatch'):
                isolation.audit(root, record)

    def test_duplicate_counter_is_not_silently_overwritten(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / 'evidence.tsv'
            path.write_text('type\tblockedCalls\nselfChecks\t39\nselfChecks\t40', encoding='utf-8')
            with self.assertRaisesRegex(ValueError, 'duplicate'):
                isolation.pairs(path, True)

    def test_runtime_fallback_and_foreign_paths_are_rejected(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            self.fixture(root)
            record = {'platformIsolationVersion': 1, 'isolationOnly': False}
            path = root / 'A' / 'isolation.tsv'
            original = path.read_text(encoding='utf-8')
            for invalid in (original.replace('preloaderSaveRedirect\tTrue', 'preloaderSaveRedirect\tFalse'),
                            original.replace(str(root / 'A' / 'save-legacy'), 'C:\\formal-legacy')):
                path.write_text(invalid, encoding='utf-8')
                with self.assertRaises(ValueError):
                    isolation.audit(root, record)


if __name__ == '__main__':
    unittest.main()
