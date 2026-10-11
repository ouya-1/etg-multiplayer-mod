from copy import deepcopy
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from compare_combat_response_runs import collect, compare


class CombatResponseComparisonTests(unittest.TestCase):
    def runs(self):
        return [dict(game=f'game-{i}', combatResponse=True, remotePoseClock=mode,
                     generationScheduler='bounded', seed=892748981, productHash='same',
                     fixtureHashes={'RealPlayCombatResponse.cs': 'same'}, saveBefore=[], window={'width': 960},
                     graphicsThreading='default', graphicsBackend='native', graphicsIdentity={'device': 'same'},
                     cameraView='room', perfCounters=True, screenshotCapture='window')
                for i, mode in enumerate(('source', 'arrival', 'arrival', 'source'))]

    def test_repeated_controlled_combat_input(self):
        result = compare(self.runs())
        self.assertEqual(len(result['runs']), 4)
        self.assertIn('Live combat load is observed', result['scope'])
        self.assertIn('fixtureHashes', result['controlledKeys'])

    def test_uncontrolled_comparison_is_rejected(self):
        for key, value in (('combatResponse', False), ('productHash', 'other'), ('seed', 123),
                           ('fixtureHashes', {}), ('saveBefore', ['changed']),
                           ('window', {'width': 1920}), ('generationScheduler', 'legacy')):
            runs = self.runs()
            runs[1][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                compare(runs)

    def test_abba_distinct_complete_runs(self):
        runs = self.runs()
        for changed in (runs[:3], runs + runs, [runs[i] for i in (0, 1, 3, 2)]):
            with self.subTest(count=len(changed)), self.assertRaises(ValueError):
                compare(changed)
        runs[3]['game'] = runs[0]['game']
        with self.assertRaisesRegex(ValueError, 'duplicate'):
            compare(runs)

    def test_collect_recomputes_and_does_not_trust_saved_pass(self):
        saved = dict(self.runs()[0], relay='relay')
        with patch('compare_combat_response_runs.read_json', return_value=saved), \
                patch('compare_combat_response_runs.analyze', side_effect=ValueError('raw capture invalid')):
            with self.assertRaisesRegex(ValueError, 'raw capture invalid'):
                collect(Path('audit.json'))
        changed = dict(deepcopy(saved), seed=12)
        with patch('compare_combat_response_runs.read_json', return_value=saved), \
                patch('compare_combat_response_runs.analyze', return_value=changed):
            with self.assertRaisesRegex(ValueError, 'changed after analysis'):
                collect(Path('audit.json'))
