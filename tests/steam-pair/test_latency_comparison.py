from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native/steamnet_bridge/tools'))
from compare_latency_runs import compare


class ComparisonTests(unittest.TestCase):
    def rows(self):
        return [dict(game=str(i), mode=mode, seed=1, productHash='hash',
                     sourceHashes={}, saveBefore=[], window={})
                for i, mode in enumerate(('legacy', 'bounded', 'bounded', 'legacy'))]

    def run_rows(self, rows):
        with patch('compare_latency_runs.collect', side_effect=rows):
            return compare(list(range(len(rows))))

    def test_abba_accepted(self):
        self.assertEqual(len(self.run_rows(self.rows())['runs']), 4)

    def test_every_controlled_difference_rejected(self):
        for key in ('seed', 'productHash', 'sourceHashes', 'saveBefore', 'window'):
            rows = self.rows()
            rows[1][key] = 'changed'
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, 'uncontrolled difference'):
                self.run_rows(rows)

    def test_duplicate_is_not_repeat(self):
        rows = self.rows()
        rows[3]['game'] = rows[0]['game']
        with self.assertRaisesRegex(ValueError, 'duplicate run'):
            self.run_rows(rows)

    def test_single_candidate_rejected(self):
        rows = self.rows()
        rows[2]['mode'] = 'legacy'
        with self.assertRaisesRegex(ValueError, 'need repeated'):
            self.run_rows(rows)
