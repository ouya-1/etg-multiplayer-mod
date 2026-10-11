from copy import deepcopy
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from audit_native_graphics import validate
from compare_response_runs import validate_runs


class NativeGraphicsTests(unittest.TestCase):
    def data(self, mode='single'):
        return (dict(requested=mode, multithreaded=mode != 'single', deviceType='Direct3D11',
                     deviceName='test device', deviceVersion='D3D11', unityVersion='2017.4.27f1'),
                dict(arguments=['-etgm-graphics-threading', mode] + (['-force-gfx-st'] if mode == 'single' else [])),
                'GfxDevice: creating device client; threaded=' + ('0' if mode == 'single' else '1'))

    def test_default_and_single_agree_with_native_receipt(self):
        for mode in ('default', 'single'):
            self.assertEqual(validate(*self.data(mode), mode)['requested'], mode)

    def test_unapplied_or_wrong_backend_is_rejected(self):
        for key, value in (('requested', 'default'), ('multithreaded', True), ('multithreaded', 0),
                           ('deviceType', 'OpenGL'), ('deviceName', ''), ('unityVersion', None)):
            evidence, launch, log = self.data()
            evidence[key] = value
            with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                validate(evidence, launch, log, 'single')

    def test_launch_override_missing_duplicate_or_changed(self):
        for args in ([], ['-etgm-graphics-threading'], ['-etgm-graphics-threading', 'default'],
                     ['-etgm-graphics-threading', 'single', '-force-gfx-st', '-force-gfx-st'],
                     ['-etgm-graphics-threading', 'single', '-force-d3d12'],
                     ['-etgm-graphics-threading', 'single', '-force-gfx-st', '-force-glcore'],
                     ['-etgm-graphics-threading', 'single', '-force-gfx-st', '-etgm-graphics-threading', 'single']):
            evidence, _, log = self.data()
            with self.subTest(args=args), self.assertRaises(ValueError):
                validate(evidence, dict(arguments=args), log, 'single')

    def test_native_log_is_required_and_unique(self):
        evidence, launch, log = self.data()
        for text in ('', log.replace('=0', '=1'), log + '\n' + log):
            with self.subTest(text=text), self.assertRaises(ValueError):
                validate(evidence, launch, text, 'single')

    def test_cross_graphics_comparison_is_rejected(self):
        runs = [dict(game=str(i), remotePoseClock=mode, generationScheduler='bounded', seed=1,
                     productHash='same', fixtureHashes={}, saveBefore=[], window={},
                     graphicsThreading='single', graphicsIdentity={'device': 'same'},
                     graphicsBackend='native', cameraView='room', perfCounters=True, screenshotCapture='window')
                for i, mode in enumerate(('source', 'arrival', 'arrival', 'source'))]
        self.assertIn('graphicsThreading', validate_runs(runs, 'remotePoseClock')['controlledKeys'])
        for key in ('graphicsThreading', 'graphicsIdentity'):
            changed = deepcopy(runs)
            changed[1][key] = 'changed'
            with self.assertRaises(ValueError):
                validate_runs(changed, 'remotePoseClock')
            del changed[1][key]
            with self.assertRaises(ValueError):
                validate_runs(changed, 'remotePoseClock')
