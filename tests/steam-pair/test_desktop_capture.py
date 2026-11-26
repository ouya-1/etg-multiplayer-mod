from copy import deepcopy
import json
from pathlib import Path
import sys
import tempfile
import unittest
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native/steamnet_bridge/tools'))
from audit_desktop_capture import audit
from compare_response_runs import validate_runs


class DesktopCaptureTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        (self.root / 'capture-requests').mkdir()
        (self.root / 'captures').mkdir()
        self.put('launch.json', dict(pid=123, arguments=['-etgm-screenshot-capture', 'desktop']))
        self.put('capture-summary.json', dict(schema=1, mode='desktop', requested=1))
        self.request = dict(schema=1, sequence=1, frame=20, name='floor1.png', requestedUtc='2026-10-01T00:00:00Z')
        self.put('capture-requests/000001.json', self.request)
        self.image = self.root / 'captures/000001-floor1.png'
        with Image.new('RGB', (960, 540), 'black') as image:
            image.paste('white', (100, 100, 200, 200))
            image.save(self.image)
        self.receipt = dict(schema=1, method='desktop-gdi-client', sequence=1, pid=123,
                            width=960, height=540, left=12, top=42, unobscured=True,
                            image=self.image.name,
                            capturedUtc='2026-10-01T00:00:00.200Z', requestAgeMs=150, durationMs=50)
        self.put('captures/000001.json', self.receipt)
        (self.root / 'realplay.log').write_text('1.00 CAPTURE REQUEST sequence=1 name=floor1.png frame=20\n')

    def put(self, name, data):
        (self.root / name).write_text(json.dumps(data), encoding='utf-8')

    def test_valid_visible_client_evidence(self):
        result = audit(self.root, 'desktop')
        self.assertEqual(result['requested'], 1)
        self.assertEqual(result['captures'][0]['image'], self.image.name)
        self.assertNotIn('summaryHash', result)
        self.assertNotIn('imageHash', result['captures'][0])

    def test_window_capture_does_not_claim_desktop_occlusion_check(self):
        self.put('launch.json', dict(pid=123, arguments=['-etgm-screenshot-capture', 'window']))
        self.put('capture-summary.json', dict(schema=1, mode='window', requested=1))
        self.put('captures/000001.json', dict(self.receipt, method='window-wgc-client', unobscured=False))
        self.assertEqual(audit(self.root, 'window')['requested'], 1)
        with self.assertRaises(ValueError):
            audit(self.root, 'desktop')

    def test_client_origin_accepts_signed_integers_only(self):
        for mode, method in (('desktop', 'desktop-gdi-client'), ('window', 'window-wgc-client')):
            self.put('launch.json', dict(pid=123, arguments=['-etgm-screenshot-capture', mode]))
            self.put('capture-summary.json', dict(schema=1, mode=mode, requested=1))
            receipt = dict(self.receipt, method=method, unobscured=(mode == 'desktop'))
            for left, top in ((0, 0), (-1920, 0), (0, -1080), (-1920, -1080)):
                self.put('captures/000001.json', dict(receipt, left=left, top=top))
                with self.subTest(mode=mode, left=left, top=top):
                    self.assertEqual(audit(self.root, mode)['captures'][0]['image'], self.image.name)
            for key in ('left', 'top'):
                without_axis = receipt.copy()
                del without_axis[key]
                for field in ({}, {key: True}, {key: -0.5}, {key: '-1'}):
                    self.put('captures/000001.json', {**without_axis, **field})
                    with self.subTest(mode=mode, key=key, field=field), self.assertRaisesRegex(
                            ValueError, 'invalid desktop capture origin'):
                        audit(self.root, mode)

    def test_missing_extra_or_unlogged_requests(self):
        for name in ('capture-summary.json', 'capture-requests/000001.json', 'captures/000001.json'):
            path = self.root / name
            original = path.read_bytes()
            path.unlink()
            with self.subTest(name=name), self.assertRaises((ValueError, FileNotFoundError)):
                audit(self.root, 'desktop')
            path.write_bytes(original)
        self.put('capture-requests/000002.json', self.request)
        with self.assertRaises(ValueError):
            audit(self.root, 'desktop')

    def test_receipt_mode_identity_and_timing(self):
        for key, value in [('pid', 124), ('method', 'PrintWindow'), ('unobscured', False),
                           ('width', 959), ('image', '../floor1.png'), ('requestAgeMs', 2001), ('durationMs', float('nan')),
                           ('durationMs', 1001), ('capturedUtc', '2026-10-01T00:00:04Z')]:
            receipt = dict(self.receipt, **{key: value})
            self.put('captures/000001.json', receipt)
            with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                audit(self.root, 'desktop')
        self.put('captures/000001.json', self.receipt)
        self.put('launch.json', dict(pid=123, arguments=['-etgm-screenshot-capture', 'unity']))
        with self.assertRaises(ValueError):
            audit(self.root, 'desktop')

    def test_png_pixels_and_dimensions_are_read_not_just_receipted(self):
        for size, color in [((960, 540), 'black'), ((960, 540), 'white'), ((10, 10), 'red')]:
            with Image.new('RGB', size, color) as image:
                image.save(self.image)
            self.put('captures/000001.json', self.receipt)
            with self.subTest(size=size, color=color), self.assertRaises(ValueError):
                audit(self.root, 'desktop')

    def test_obsolete_hash_fields_do_not_control_acceptance(self):
        self.put('captures/000001.json', dict(self.receipt, sha256='ignored', requestSha256='ignored'))
        result = audit(self.root, 'desktop')
        self.assertEqual(result['requested'], 1)
        self.assertEqual(set(result['captures'][0]), {'sequence', 'image', 'requestAgeMs', 'durationMs'})

    def test_cross_capture_comparison_is_rejected(self):
        runs = [dict(game=str(i), remotePoseClock=mode, generationScheduler='bounded', seed=1,
                     productHash='same', fixtureHashes={}, saveBefore=[], window={}, screenshotCapture='desktop',
                     graphicsThreading='default', graphicsBackend='native', graphicsIdentity={'device': 'same'},
                     cameraView='room', perfCounters=True)
                for i, mode in enumerate(('source', 'arrival', 'arrival', 'source'))]
        self.assertIn('screenshotCapture', validate_runs(runs, 'remotePoseClock')['controlledKeys'])
        changed = deepcopy(runs)
        changed[0]['screenshotCapture'] = 'unity'
        with self.assertRaises(ValueError):
            validate_runs(changed, 'remotePoseClock')
        del changed[0]['screenshotCapture']
        with self.assertRaises(ValueError):
            validate_runs(changed, 'remotePoseClock')


if __name__ == '__main__':
    unittest.main()
