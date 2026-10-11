from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from analyze_response_capture import input_summary, parse_frames, source_at, remote_summary, steady_motion_summary


class ResponseCaptureTests(unittest.TestCase):
    def events(self):
        return [dict(floor=1, trial=0, kind=kind, requestTick=100 + i * 100,
                     sampleTick=110 + i * 100, effectTick=130 + i * 100, frequency=1000,
                     requestFrame=1 + i * 3, sampleFrame=2 + i * 3, effectFrame=3 + i * 3)
                for i, kind in enumerate(('move', 'aim', 'fire', 'roll'))]

    def test_input_phases(self):
        report = input_summary(self.events(), 1, 1)
        self.assertEqual(report['fire']['sampleToEffectMs']['p95'], 20)
        self.assertEqual(report['fire']['requestToEffectMs']['p95'], 30)

    def test_missing_event_rejected(self):
        with self.assertRaisesRegex(ValueError, 'incomplete'):
            input_summary(self.events()[:-1], 1, 1)

    def test_duplicate_rejected(self):
        events = self.events()
        with self.assertRaisesRegex(ValueError, 'duplicate'):
            input_summary(events + events[:1], 1, 1)

    def test_reversed_time_rejected(self):
        events = self.events()
        events[0]['sampleTick'] = 99
        with self.assertRaisesRegex(ValueError, 'timestamp'):
            input_summary(events, 1, 1)

    def test_frame_order_rejected(self):
        events = self.events()
        events[0]['effectFrame'] = 1
        with self.assertRaisesRegex(ValueError, 'frame'):
            input_summary(events, 1, 1)

    def frames(self):
        return [dict(tick=1000 + i * 10, frequency=1000, frame=i, floor=1, trial=0,
                     sequence=i, peer=1, seconds=i / 100, localX=i / 10, localY=0,
                     localAngle=0, appliedAgeMs=25, renderLeadMs=-25, sourceMs=100 + i * 10,
                     netX=i / 10, netY=0,
                     ghostX=i / 10 - .5, ghostY=0, kind='move', visible='True') for i in range(200)]

    def test_remote_fit_detects_known_lag(self):
        data = parse_frames(self.frames())
        report = remote_summary(data, data)
        self.assertEqual(report['fittedFollowingLag']['lagMs'], 50)
        self.assertAlmostEqual(report['ghostPositionErrorUnits']['p50'], .5)
        self.assertAlmostEqual(report['netPositionErrorUnits']['maximum'], 0)

    def test_reset_is_not_interpolated(self):
        data = parse_frames(self.frames())
        data[10]['kind'] = 'reset'
        self.assertIsNone(source_at(data, [r['tick'] for r in data], 1105))

    def test_large_gap_is_not_interpolated(self):
        data = parse_frames(self.frames())
        data[1]['tick'] = 1060
        self.assertIsNone(source_at(data[:2], [1000, 1060], 1020))

    def test_nan_rejected(self):
        data = self.frames()
        data[0]['ghostX'] = float('nan')
        with self.assertRaisesRegex(ValueError, 'nonfinite'):
            parse_frames(data)

    def test_negative_applied_age_rejected(self):
        data = self.frames()
        data[0]['appliedAgeMs'] = -1
        with self.assertRaisesRegex(ValueError, 'sample age'):
            parse_frames(data)

    def test_future_render_time_is_separate_from_applied_age(self):
        data = self.frames()
        data[0]['renderLeadMs'] = 100
        parsed = parse_frames(data)
        self.assertEqual(parsed[0]['appliedAgeMs'], 25)
        self.assertEqual(parsed[0]['renderLeadMs'], 100)

    def test_cross_clock_rejected(self):
        data = parse_frames(self.frames())
        other = parse_frames(self.frames())
        other[0]['frequency'] *= 2
        with self.assertRaisesRegex(ValueError, 'clock'):
            remote_summary(data, other)

    def test_mixed_peer_rejected(self):
        data = self.frames()
        data[1]['peer'] = 2
        with self.assertRaisesRegex(ValueError, 'mixed peer'):
            parse_frames(data)

    def test_pose_sequence_regression_rejected(self):
        data = self.frames()
        data[10]['sequence'] = 8
        with self.assertRaisesRegex(ValueError, 'sequence regressed'):
            parse_frames(data)

    def test_pose_sequence_wrap_accepted(self):
        data = self.frames()
        for i, row in enumerate(data):
            row['sequence'] = (0xfffffff0 + i) & 0xffffffff
        self.assertEqual(len(parse_frames(data)), 200)

    def test_source_time_regression_rejected(self):
        data = self.frames()
        data[10]['sourceMs'] = 1
        with self.assertRaisesRegex(ValueError, 'source time regressed'):
            parse_frames(data)

    def test_new_floor_can_reset_watermarks(self):
        data = self.frames()
        for i, row in enumerate(data[100:]):
            row.update(floor=2, sequence=i, sourceMs=i)
        self.assertEqual(len(parse_frames(data)), 200)

    def test_out_of_range_watermark_rejected(self):
        for key, value in (('sequence', -1), ('sequence', 1 << 32), ('sourceMs', -1)):
            data = self.frames()
            data[0][key] = value
            with self.assertRaisesRegex(ValueError, 'watermark range'):
                parse_frames(data)

    def test_constant_velocity_has_no_velocity_residual(self):
        data = parse_frames(self.frames())
        report = steady_motion_summary(data, data)
        self.assertGreater(report['eligibleFrames'], 100)
        self.assertLess(report['rmsVelocityResidual'], 1e-10)
        self.assertEqual(report['stoppedFrames'], 0)

    def test_velocity_ripple_is_not_hidden_by_small_position_error(self):
        source = parse_frames(self.frames())
        receiver = parse_frames(self.frames())
        for i, row in enumerate(receiver):
            row['ghostX'] += .01 * (1 if i % 2 else -1)
        report = steady_motion_summary(receiver, source)
        self.assertAlmostEqual(report['rmsVelocityResidual'], 2)

    def test_stationary_and_reset_windows_are_excluded(self):
        source = parse_frames(self.frames())
        receiver = parse_frames(self.frames())
        for row in source:
            row['localX'] = 0
        self.assertEqual(steady_motion_summary(receiver, source)['eligibleFrames'], 0)
        source = parse_frames(self.frames())
        for row in source:
            row['kind'] = 'reset'
        self.assertEqual(steady_motion_summary(receiver, source)['eligibleFrames'], 0)

    def test_trial_boundaries_reduce_eligible_motion_windows(self):
        source = parse_frames(self.frames())
        receiver = parse_frames(self.frames())
        before = steady_motion_summary(receiver, source)['eligibleFrames']
        for row in source[100:]:
            row['trial'] = 1
        self.assertLess(steady_motion_summary(receiver, source)['eligibleFrames'], before)

    def test_motion_clock_mismatch_rejected(self):
        source = parse_frames(self.frames())
        receiver = parse_frames(self.frames())
        receiver[0]['frequency'] *= 2
        with self.assertRaisesRegex(ValueError, 'clock'):
            steady_motion_summary(receiver, source)


if __name__ == '__main__':
    unittest.main()
