from copy import deepcopy
import csv
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from analyze_combat_roll_motion import analyze, predictions, summarize


class CombatRollMotionTests(unittest.TestCase):
    def data(self):
        rows = []
        for slot, (stage, elapsed) in enumerate((('selected', 0), ('requested', .1),
                                                ('frame', .5), ('ended', 1))):
            meta = dict(frame=slot + 1, tick=int(1000 + elapsed * 1000), frequency=1000,
                        seconds=elapsed + 10, floor=1, trial=0, stage=stage, kind='idle',
                        timeScale=1, rolling=int(stage in ('requested', 'frame')),
                        directionX=1, directionY=0)
            rows.extend((
                dict(meta, entity='player', id=-1, x=elapsed, y=0, velocityX=1, velocityY=0),
                dict(meta, entity='projectile', id=2, x=3 - elapsed, y=0, velocityX=-1, velocityY=0)))
        return rows, [dict(direction=(1, 0), score=1, horizon=1, travel=[i / 32 for i in range(33)])]

    def test_constant_motion_and_no_acceptance_claim(self):
        rows, choices = self.data()
        result = summarize(rows, choices)
        self.assertTrue(result['notAcceptanceEvidence'])
        self.assertNotIn('passed', result)
        roll = result['rolls'][0]
        self.assertEqual(roll['terminalStage'], 'ended')
        self.assertEqual(roll['selectedProjectiles'], 1)
        self.assertEqual(roll['newlyObservedProjectiles'], 0)
        self.assertEqual(roll['maxPlayerCurveResidualBeforeTimeScaleChange']['distance'], 0)
        self.assertEqual(roll['maxSelectedProjectileLinearResidualBeforeTimeScaleChange']['distance'], 0)
        self.assertEqual(roll['closestObservedCentreDistance']['selected']['distance'], 1)
        self.assertIsNone(roll['closestObservedCentreDistance']['newlyObserved'])

    def test_newly_observed_is_separate_from_prediction_residual(self):
        rows, choices = self.data()
        extra = dict(rows[5], id=3, x=.51)
        rows.insert(6, extra)
        roll = summarize(rows, choices)['rolls'][0]
        self.assertEqual(roll['newlyObservedProjectiles'], 1)
        self.assertAlmostEqual(roll['closestObservedCentreDistance']['newlyObserved']['distance'], .01)
        self.assertEqual(roll['maxSelectedProjectileLinearResidualBeforeTimeScaleChange']['distance'], 0)

    def test_changed_trajectories_have_separate_residuals(self):
        rows, choices = self.data()
        rows[4]['y'] = .25
        rows[5]['y'] = .75
        roll = summarize(rows, choices)['rolls'][0]
        self.assertEqual(roll['maxPlayerCurveResidualBeforeTimeScaleChange']['distance'], .25)
        self.assertEqual(roll['maxSelectedProjectileLinearResidualBeforeTimeScaleChange']['distance'], .75)

    def test_freeze_and_later_resumption_do_not_extend_prediction_clock(self):
        rows, choices = self.data()
        rows[4]['timeScale'] = rows[5]['timeScale'] = 0
        rows[4]['x'] = rows[6]['x'] = 20
        rows[5]['x'] = rows[7]['x'] = 30
        roll = summarize(rows, choices)['rolls'][0]
        self.assertEqual(roll['maxPlayerCurveResidualBeforeTimeScaleChange']['distance'], 0)
        self.assertEqual(roll['maxSelectedProjectileLinearResidualBeforeTimeScaleChange']['distance'], 0)

    def test_rejected_and_partial_traces_remain_diagnostic(self):
        rows, choices = self.data()
        rows = rows[:6]
        for row in rows[-2:]:
            row['stage'] = 'rejected'
            row['timeScale'] = 0
        self.assertEqual(summarize(rows, choices)['rolls'][0]['terminalStage'], 'rejected')
        self.assertFalse(summarize(rows[:2], choices)['rolls'][0]['requestObserved'])

    def test_missing_player_duplicate_entity_and_mixed_snapshot_rejected(self):
        rows, choices = self.data()
        mixed = deepcopy(rows)
        mixed[1]['rolling'] = 1
        for changed in (rows[1:], rows[:2] + rows[1:2] + rows[2:], mixed):
            with self.subTest(rows=changed), self.assertRaises(ValueError):
                summarize(changed, choices)

    def test_invalid_values_clock_and_selection_rejected(self):
        rows, choices = self.data()
        for edit in (dict(x=float('nan')), dict(velocityX=float('inf')), dict(frequency=0),
                     dict(floor=3), dict(stage='other'), dict(kind='move'), dict(timeScale=-1),
                     dict(rolling=2), dict(entity='unknown')):
            changed = deepcopy(rows)
            changed[0].update(edit)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                summarize(changed, choices)
        for edit in (dict(tick=1), dict(frame=0), dict(seconds=0), dict(frequency=2000),
                     dict(trial=1), dict(directionY=1)):
            changed = deepcopy(rows)
            changed[2].update(edit)
            changed[3].update(edit)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                summarize(changed, choices)
        with self.assertRaisesRegex(ValueError, 'missing selection'):
            summarize(rows[2:], choices)
        with self.assertRaisesRegex(ValueError, 'count mismatch'):
            summarize(rows, [])

    def test_terminal_sequence_and_request_checks(self):
        rows, choices = self.data()
        for stage in ('ended', 'rejected', 'selected'):
            changed = deepcopy(rows)
            for row in changed[2:4]:
                row['stage'] = stage
            with self.subTest(stage=stage), self.assertRaises(ValueError):
                summarize(changed, choices)
        changed = deepcopy(rows)
        for row in changed[4:6]:
            row['stage'] = 'requested'
        with self.assertRaisesRegex(ValueError, 'duplicate roll request'):
            summarize(changed, choices)
        for row in rows[2:4]:
            row['stage'] = 'frame'
        with self.assertRaisesRegex(ValueError, 'ended without request'):
            summarize(rows, choices)

    def test_horizon_not_extrapolated(self):
        rows, choices = self.data()
        choices[0]['horizon'] = .5
        choices[0]['travel'] = [i / 64 for i in range(33)]
        rows[6]['x'] = 20
        rows[7]['x'] = 30
        roll = summarize(rows, choices)['rolls'][0]
        self.assertEqual(roll['maxPlayerCurveResidualBeforeTimeScaleChange']['distance'], 0)
        self.assertEqual(roll['maxSelectedProjectileLinearResidualBeforeTimeScaleChange']['distance'], 0)

    def test_parser_hashes_and_no_file_edits(self):
        rows, choices = self.data()
        text = ('10.00 COMBAT-RESPONSE roll direction=(1.0, 0.0) clearanceSquared=1 horizon=1 nativeTravel='
                + ','.join(str(x) for x in choices[0]['travel']) + '\n')
        self.assertEqual(predictions(text), choices)
        with self.assertRaises(ValueError):
            predictions(text.replace('horizon=1', 'horizon=nan'))
        with self.assertRaises(ValueError):
            predictions(text.replace('nativeTravel=', 'nativeTravel=1,'))
        with tempfile.TemporaryDirectory() as folder:
            runtime = Path(folder)
            trace = runtime / 'combat-response-roll-motion.tsv'
            with trace.open('w', newline='', encoding='utf-8') as stream:
                writer = csv.DictWriter(stream, fieldnames=rows[0].keys(), delimiter='\t')
                writer.writeheader()
                writer.writerows(rows)
            log = runtime / 'realplay.log'
            log.write_text(text, encoding='utf-8')
            before = {path: path.read_bytes() for path in (trace, log)}
            result = analyze(runtime)
            json.dumps(result, allow_nan=False)
            self.assertEqual(len(result['hashes']), 2)
            self.assertEqual(before, {path: path.read_bytes() for path in (trace, log)})


if __name__ == '__main__':
    unittest.main()
