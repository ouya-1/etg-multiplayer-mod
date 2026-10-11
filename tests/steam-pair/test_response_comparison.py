import copy
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from compare_response_runs import collect, validate_runs


class ResponseComparisonTests(unittest.TestCase):
    def runs(self):
        return [dict(game=str(i), generationScheduler=mode, seed=1, productHash='same',
                     fixtureHashes={'probe': 'same'}, saveBefore={'save': 'same'}, window=[960, 540],
                     graphicsThreading='default', graphicsBackend='native', graphicsIdentity={'device': 'same'},
                     cameraView='room', perfCounters=True, screenshotCapture='window')
                for i, mode in enumerate(('legacy', 'bounded', 'bounded', 'legacy'))]

    def test_abba_accepted(self):
        self.assertEqual(len(validate_runs(self.runs())['runs']), 4)

    def test_duplicate_rejected(self):
        runs = self.runs()
        runs[3]['game'] = runs[0]['game']
        with self.assertRaisesRegex(ValueError, 'duplicate'):
            validate_runs(runs)

    def test_missing_repeat_rejected(self):
        with self.assertRaisesRegex(ValueError, 'repeated'):
            validate_runs(self.runs()[:3])

    def test_pose_clock_comparison(self):
        runs = self.runs()
        for run, mode in zip(runs, ('source', 'arrival', 'arrival', 'source')):
            run.update(generationScheduler='bounded', remotePoseClock=mode)
        self.assertEqual(len(validate_runs(runs, 'remotePoseClock')['runs']), 4)
        runs[1]['generationScheduler'] = 'legacy'
        with self.assertRaisesRegex(ValueError, 'generationScheduler'):
            validate_runs(runs, 'remotePoseClock')

    def test_scheduler_comparison_rejects_mixed_pose_clock(self):
        runs = self.runs()
        for run in runs:
            run['remotePoseClock'] = 'source'
        runs[1]['remotePoseClock'] = 'arrival'
        with self.assertRaisesRegex(ValueError, 'remotePoseClock'):
            validate_runs(runs)

    def test_pose_clock_comparison_requires_metadata(self):
        with self.assertRaisesRegex(ValueError, 'comparison mode'):
            validate_runs(self.runs(), 'remotePoseClock')

    def test_uncontrolled_keys_rejected(self):
        for key in ('seed', 'productHash', 'fixtureHashes', 'saveBefore', 'window'):
            with self.subTest(key=key):
                runs = self.runs()
                runs[1][key] = 'different'
                with self.assertRaisesRegex(ValueError, key):
                    validate_runs(runs)

    def test_rendering_controls_cannot_be_mixed(self):
        for key, other in (('cameraView', 'native'), ('perfCounters', False),
                           ('graphicsBackend', 'glcore'), ('graphicsThreading', 'single'),
                           ('screenshotCapture', 'unity'), ('graphicsIdentity', {'device': 'other'})):
            runs = self.runs()
            runs[1][key] = other
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, key):
                validate_runs(runs)

    def test_controls_missing_from_one_or_every_run_are_rejected(self):
        keys = ('cameraView', 'perfCounters', 'graphicsBackend', 'graphicsThreading',
                'screenshotCapture', 'graphicsIdentity')
        for key in keys:
            for remove_all in (False, True):
                runs = self.runs()
                for run in runs if remove_all else runs[:1]:
                    del run[key]
                with self.subTest(key=key, all=remove_all), self.assertRaisesRegex(ValueError, key):
                    validate_runs(runs)

    def test_identically_invalid_controls_do_not_form_a_valid_comparison(self):
        for key, bad in (('cameraView', 'unknown'), ('cameraView', None),
                         ('perfCounters', 0), ('perfCounters', 1), ('perfCounters', 'true'),
                         ('graphicsBackend', 'vulkan'), ('graphicsThreading', ''),
                         ('screenshotCapture', 'other'), ('graphicsIdentity', {})):
            runs = self.runs()
            for run in runs:
                run[key] = bad
            with self.subTest(key=key, bad=bad), self.assertRaisesRegex(ValueError, key):
                validate_runs(runs)

    def test_tampered_report_rejected(self):
        saved = dict(relay='test', input={'fire': 0})
        changed = copy.deepcopy(saved)
        changed['input']['fire'] = 1
        with patch('compare_response_runs.read_json', return_value=saved), \
                patch('compare_response_runs.analyze', return_value=changed):
            with self.assertRaisesRegex(ValueError, 'changed'):
                collect(Path('unused'))


if __name__ == '__main__':
    unittest.main()
