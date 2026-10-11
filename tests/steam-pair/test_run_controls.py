"""Only temporary synthetic metadata; never starts Steam, Unity or a game runner."""
from contextlib import ExitStack
from copy import deepcopy
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native/steamnet_bridge/tools'))
from audit_run_controls import (CONTROL_KEYS, MARKERS, audit, runner_arguments,
                                validate_graphics_request, validate_launch, validate_values)
from audit_native_graphics import audit as audit_graphics
import analyze_response_capture
import analyze_fullrun_capture
import run_game_relay


class RunControlTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='etgm-controls-unit-')
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.game = self.root / 'synthetic-metadata-not-a-game'
        self.game.mkdir()
        self.controls = dict(graphicsThreading='default', graphicsBackend='native', cameraView='room',
                             screenshotCapture='window', perfCounters=True)
        self.record = dict(self.controls, status='PASS', productHash='UNIT-ONLY', response=True,
                           roles=['A', 'B'], floorCount=2, remotePoseClock='source')
        self.report = dict(self.controls, gameResult=deepcopy(self.record), gameEvidence=str(self.game))
        self.launch = dict(arguments=[item for key, marker in MARKERS.items()
                                      for item in (marker, self.controls[key])] + ['-etgm-perf'])
        self.graphics = dict(requested='default', backendRequested='native', multithreaded=True,
                             deviceType='Direct3D11', deviceName='unit device',
                             deviceVersion='unit D3D11', unityVersion='unit version')
        self.put(self.game / 'result.json', self.record)
        for role in ('A', 'B'):
            self.put(self.game / role / 'launch.json', self.launch)
            self.put(self.game / role / 'graphics-runtime.json', self.graphics)
            (self.game / role / 'player.log').write_text('GfxDevice: creating device client; threaded=1\n')

    def put(self, path, value):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(value), encoding='utf-8')

    def test_runner_arguments_preserve_all_controls(self):
        self.assertEqual(runner_arguments(self.controls), [
            '-GraphicsThreading', 'default', '-GraphicsBackend', 'native',
            '-CameraView', 'room', '-ScreenshotCapture', 'window', '-PerfCounters'])
        self.assertNotIn('-PerfCounters', runner_arguments(dict(self.controls, perfCounters=False)))
        self.assertEqual(validate_launch(self.launch, self.controls), self.controls)

    def test_relay_actual_prefix_forwards_controls_before_any_resource_access(self):
        class StopBeforeResources(Exception):
            pass
        for perf in (False, True):
            controls = dict(self.controls, perfCounters=perf)
            captured = None
            with patch.object(run_game_relay, 'Path', side_effect=StopBeforeResources), \
                    patch.object(run_game_relay.subprocess, 'Popen', side_effect=AssertionError('no launch allowed')), \
                    patch.object(run_game_relay, 'cli', side_effect=AssertionError('no sandbox access allowed')):
                try:
                    run_game_relay.run(None, None, None, graphics_backend='native', camera_view='room',
                                       perf_counters=perf, graphics_threading='default', screenshot_capture='window')
                except StopBeforeResources as error:
                    trace = error.__traceback__
                    while trace:
                        if trace.tb_frame.f_code is run_game_relay.run.__code__:
                            captured = dict(trace.tb_frame.f_locals)
                            break
                        trace = trace.tb_next
            self.assertIsNotNone(captured)
            self.assertEqual(captured['run_controls'], controls)
            self.assertEqual(captured['comparison'], ['-GenerationScheduler', 'bounded', '-Seed', '892748981',
                                                      '-RemotePoseClock', 'source'] + runner_arguments(controls))

    def test_values_missing_and_invalid_are_not_defaulted(self):
        for key in CONTROL_KEYS:
            bad = dict(self.controls)
            del bad[key]
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, key):
                validate_values(bad)
        for bad in (0, 1, 'true', None):
            with self.subTest(perf=bad), self.assertRaisesRegex(ValueError, 'perfCounters'):
                runner_arguments(dict(self.controls, perfCounters=bad))

    def test_launch_missing_duplicate_wrong_and_case_shadow_are_rejected(self):
        for key, marker in MARKERS.items():
            for kind in ('missing', 'duplicate', 'case-shadow', 'wrong', 'no-value'):
                launch = deepcopy(self.launch)
                args = launch['arguments']
                index = args.index(marker)
                if kind == 'missing':
                    del args[index:index + 2]
                elif kind == 'duplicate':
                    args.extend((marker, self.controls[key]))
                elif kind == 'case-shadow':
                    args.extend((marker.upper(), self.controls[key]))
                elif kind == 'wrong':
                    args[index + 1] = 'wrong'
                else:
                    args[:] = args[:index] + args[index + 2:] + [marker]
                with self.subTest(key=key, kind=kind), self.assertRaisesRegex(ValueError, key):
                    validate_launch(launch, self.controls)

    def test_perf_flag_is_exactly_zero_or_one_not_truthy_metadata(self):
        for args in (self.launch['arguments'][:-1], self.launch['arguments'] + ['-etgm-perf'],
                     self.launch['arguments'] + ['-ETGM-PERF']):
            with self.subTest(args=args), self.assertRaisesRegex(ValueError, 'perfCounters'):
                validate_launch(dict(arguments=args), self.controls)
        disabled = dict(self.controls, perfCounters=False)
        validate_launch(dict(arguments=self.launch['arguments'][:-1]), disabled)
        with self.assertRaisesRegex(ValueError, 'perfCounters'):
            validate_launch(self.launch, disabled)

    def test_graphics_request_is_not_inferred_from_device_name(self):
        for key, value in (('requested', 'single'), ('backendRequested', 'glcore'),
                           ('backendRequested', None)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate_graphics_request(dict(self.graphics, **{key: value}), self.controls)

    def test_actual_audit_reads_both_roles_and_hashes_receipts(self):
        result = audit(self.game, self.record, self.report)
        self.assertEqual(result['controls'], self.controls)
        self.assertEqual(set(result['roles']), {'A', 'B'})
        self.assertEqual(len(result['auditorSha256']), 64)
        for role in ('A', 'B'):
            original = self.game / role / 'launch.json'
            self.put(original, dict(arguments=self.launch['arguments'][:-1]))
            with self.subTest(role=role), self.assertRaisesRegex(ValueError, 'perfCounters'):
                audit(self.game, self.record, self.report)
            self.put(original, self.launch)
            self.put(self.game / role / 'graphics-runtime.json', dict(self.graphics, backendRequested='glcore'))
            with self.subTest(role=role), self.assertRaisesRegex(ValueError, 'graphicsBackend'):
                audit(self.game, self.record, self.report)
            self.put(self.game / role / 'graphics-runtime.json', self.graphics)

    def test_report_and_on_disk_result_must_match(self):
        for key in CONTROL_KEYS:
            report = deepcopy(self.report)
            del report[key]
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, key):
                audit(self.game, self.record, report)
        report = dict(self.report, cameraView='native')
        with self.assertRaisesRegex(ValueError, 'cameraView'):
            audit(self.game, self.record, report)
        with self.assertRaisesRegex(ValueError, 'snapshot'):
            audit(self.game, self.record, dict(self.report, gameResult={}))
        for bad in (1, 'true'):
            report = deepcopy(self.report)
            report['gameResult']['perfCounters'] = bad
            with self.subTest(snapshot=bad), self.assertRaisesRegex(ValueError, 'snapshot'):
                audit(self.game, self.record, report)
            self.put(self.game / 'result.json', dict(self.record, perfCounters=bad))
            with self.subTest(on_disk=bad), self.assertRaisesRegex(ValueError, 'perfCounters'):
                audit(self.game, self.record, self.report)
        self.put(self.game / 'result.json', dict(self.record, perfCounters=False))
        with self.assertRaisesRegex(ValueError, 'result changed'):
            audit(self.game, self.record, self.report)

    def response_fixture(self):
        # Only the analysis/metadata path is exercised. Input/pose mathematics
        # have their own tests; no samples or victory evidence are manufactured.
        self.report.update(status='PASS', responseObservationVerified=True, samePhysicalPc=True,
                           productPolicyDeliveryVerified=True, generationScheduler='bounded',
                           seed=1, remotePoseClock='source')
        self.report['runControls'] = audit(self.game, self.record, self.report)
        self.report['graphics'] = {role: audit_graphics(self.game / role, 'default') for role in ('A', 'B')}
        self.report['captures'] = {role: {'unit': True} for role in ('A', 'B')}
        self.put(self.root / 'relay-run.json', self.report)
        self.put(self.game / 'source-hashes.json', {'unit': 'not-real-fixture-evidence'})
        for role in ('A', 'B'):
            folder = self.game / role
            (folder / 'done.txt').write_text('PASS isolated real play')
            self.put(folder / 'response-result.json', dict(schema=2, completed=64, expected=64,
                                                         rows=0, hardwareLatencyMeasured=False))
            for name in ('response-events.tsv', 'response-frames.tsv'):
                (folder / name).write_text('unit-only\n')

    def test_response_analyzer_propagates_reaudited_controls_not_just_report_fields(self):
        self.response_fixture()
        with ExitStack() as stack:
            for method in ('rows', 'parse_frames'):
                stack.enter_context(patch.object(analyze_response_capture, method, return_value=[]))
            for method in ('input_summary', 'remote_summary', 'steady_motion_summary'):
                stack.enter_context(patch.object(analyze_response_capture, method, return_value={}))
            stack.enter_context(patch('audit_desktop_capture.audit', return_value={'unit': True}))
            result = analyze_response_capture.analyze(self.root)
            self.assertEqual({key: result.get(key, '<missing>') for key in CONTROL_KEYS}, self.controls)
            self.assertEqual(result['runControls'], self.report['runControls'])
            self.put(self.game / 'B' / 'launch.json', dict(arguments=self.launch['arguments'][:-1]))
            with self.assertRaisesRegex(ValueError, 'perfCounters'):
                analyze_response_capture.analyze(self.root)

    def test_fullrun_analyzer_invokes_control_audit_before_progression_acceptance(self):
        record = dict(self.record, response=False, failure='', combat=False, round2=False, fullRun=True,
                      differentCharacters=True, launched=2, floorCount=5, relayRoot=str(self.root),
                      faultCheckCompleted=True, faultCheckError='')
        report = dict(self.report, status='PASS', samePhysicalPc=True, productPolicyDeliveryVerified=True,
                      fullRunProgressionVerified=True, realGameOverSteamVerified=True,
                      platformIsolationVerified=True, gameResult=deepcopy(record))
        del report['cameraView']
        self.put(self.game / 'result.json', record)
        self.put(self.root / 'relay-run.json', report)
        with patch.object(analyze_fullrun_capture, 'verify_fixture_inputs', return_value={}):
            with self.assertRaisesRegex(ValueError, 'cameraView'):
                analyze_fullrun_capture.analyze(self.root)


if __name__ == '__main__':
    unittest.main()
