from pathlib import Path
from configparser import Error as ConfigError
import hashlib
import json
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from analyze_fullrun_capture import (combat_frame_summary, validate_progression,
                                     verify_fixture_inputs, verify_runtime_config)


class FullRunCaptureTests(unittest.TestCase):
    def proof(self):
        return dict(passed=True, fullRun=True, nativeVictory=True, endingEntered=True, nativeGunVerified=True,
                    godMode=False, floors=5, bossRooms=5, nativeTransitions=4, fixtureWarps=0, directFloorLoads=0,
                    enhancementApplications=1, testGunId=338, shots=100, contacts=50, clearedCombatRooms=20,
                    moved=100.5, enemyShots=80, nativeDeaths=20)

    def log(self):
        lines = ['1.00 FULLRUN enhanced health=100 gun=338 name=Mask_Gun']
        for floor in range(1, 6):
            lines += [f'1.00 READY native floor {floor}', '1.00 CHECK True COMBAT live native boss observed before clear']
            if floor < 5:
                lines += ['1.00 READY COMBAT native elevator actually changes floor']
        lines += ['1.00 READY ' + stage for stage in (
            'FULLRUN native Dragun death bridge', 'FULLRUN native ending scene', 'FULLRUN native clockhair')]
        lines += ['1.00 FULLRUN native result isDeath=False isVictory=True',
                  '1.00 READY FULLRUN native victory summary', '1.00 READY fullrun-victory']
        return '\n'.join(lines)

    def test_native_five_floor_run(self):
        self.assertEqual(validate_progression(self.proof(), self.log(), 'A')['nativeVictoryCallbacks'], 1)

    def test_no_duplicate_or_death_settlement(self):
        for outcome in ('False isVictory=True', 'True isVictory=False', 'False isVictory=False'):
            with self.subTest(outcome=outcome), self.assertRaisesRegex(ValueError, 'settlement'):
                validate_progression(self.proof(), self.log() + '\n1.00 FULLRUN native result isDeath=' + outcome, 'A')

    def test_reject_incomplete_or_cheated_manifest(self):
        for key, value in (('floors', 4), ('nativeVictory', False), ('nativeTransitions', 3),
                           ('fixtureWarps', 1), ('directFloorLoads', 1), ('godMode', True),
                           ('enhancementApplications', 2), ('testGunId', 1), ('shots', True),
                           ('moved', float('nan')), ('nativeDeaths', 0)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate_progression(dict(self.proof(), **{key: value}), self.log(), 'A')

    def test_missing_and_repeated_floor_or_ending_stage(self):
        for line in ('1.00 READY native floor 3', '1.00 READY FULLRUN native ending scene',
                     '1.00 CHECK True COMBAT live native boss observed before clear',
                     '1.00 FULLRUN enhanced health=100 gun=338 name=Mask_Gun'):
            for log in (self.log().replace(line, '', 1), self.log() + '\n' + line):
                with self.subTest(line=line), self.assertRaises(ValueError):
                    validate_progression(self.proof(), log, 'A')

    def test_reordered_native_stages(self):
        for a, b in (('READY native floor 2', 'READY native floor 3'),
                     ('READY FULLRUN native clockhair', 'READY FULLRUN native ending scene'),
                     ('READY FULLRUN native victory summary', 'FULLRUN native result isDeath=False isVictory=True')):
            swapped = self.log().replace(a, 'PLACEHOLDER').replace(b, a).replace('PLACEHOLDER', b)
            with self.subTest(a=a), self.assertRaises(ValueError):
                validate_progression(self.proof(), swapped, 'A')
        boss = '1.00 CHECK True COMBAT live native boss observed before clear'
        moved = self.log().replace(boss, '', 1) + '\n' + boss
        with self.assertRaisesRegex(ValueError, 'sequence'):
            validate_progression(self.proof(), moved, 'A')

    def combat(self):
        return [dict(seconds=str(i / 2), floor=str(i // 2 + 1), room='1', phase='fight', enemies='2')
                for i in range(10)]

    def frames(self):
        return [dict(seconds=str(i + .25), deltaMs='20', loading='False') for i in range(5)]

    def test_combat_windows(self):
        result = combat_frame_summary(self.combat(), self.frames())
        self.assertEqual(result['activeFightBracketMs']['count'], 5)
        self.assertEqual(result['activeFightBracketMs']['p99'], 20)

    def test_exclude_loading_room_change_and_unbounded_interval(self):
        for mutation in ('loading', 'room', 'phase', 'enemies', 'interval', 'gap'):
            combat, frames = self.combat(), self.frames()
            if mutation == 'loading':
                frames[0]['loading'] = 'True'
            elif mutation == 'interval':
                frames[0]['deltaMs'] = '300'
            elif mutation == 'gap':
                combat[1]['seconds'] = '.9'
            else:
                combat[1][mutation] = {'room': '2', 'phase': 'walk', 'enemies': '0'}[mutation]
            with self.subTest(mutation=mutation):
                result = combat_frame_summary(combat, frames)
                self.assertEqual(result['activeFightBracketMs']['count'], 4)

    def test_trace_clock_and_coverage(self):
        for combat in (self.combat()[2:], self.combat()[::-1]):
            with self.assertRaises(ValueError):
                combat_frame_summary(combat, self.frames())
        with self.assertRaises(ValueError):
            combat_frame_summary(self.combat(), [dict(seconds='nan', deltaMs='20', loading='False')])

    def test_pit_navigation_is_not_counted_as_combat(self):
        for phase in ('walk-to-roll', 'cross-pit', 'ending-exit', 'board-elevator'):
            combat = self.combat()
            combat[0]['phase'] = combat[1]['phase'] = phase
            with self.subTest(phase=phase):
                result = combat_frame_summary(combat, self.frames())
                self.assertEqual(result['activeFightBracketMs']['count'], 4)

    def test_runtime_config_matches_both_modes(self):
        for scheduler in ('bounded', 'legacy'):
            for clock in ('source', 'arrival'):
                text = ('[Network]\nBoundedGenerationBroadcast = ' + str(scheduler == 'bounded')
                        + '\nRemotePlayerArrivalExtrapolation = ' + str(clock == 'arrival'))
                verify_runtime_config(text, dict(generationScheduler=scheduler, remotePoseClock=clock))

    def test_runtime_config_rejects_missing_wrong_and_duplicate_values(self):
        text = '[Network]\nBoundedGenerationBroadcast = true\nRemotePlayerArrivalExtrapolation = true'
        record = dict(generationScheduler='bounded', remotePoseClock='arrival')
        for changed in (text.replace('true', 'false', 1), text.replace('Extrapolation = true', 'Extrapolation = false'),
                        text.replace('[Network]', '[Other]'), text + '\nBoundedGenerationBroadcast = true',
                        text.replace('true', 'yes')):
            with self.subTest(changed=changed), self.assertRaises((ValueError, ConfigError)):
                verify_runtime_config(changed, record)
        with self.assertRaisesRegex(ValueError, 'unknown runtime mode'):
            verify_runtime_config(text, dict(record, remotePoseClock='unknown'))

    def test_frozen_fixture_contents_are_rehashed(self):
        names = ('run_real_play_probe.ps1', 'RealPlayProbe.cs', 'RealPlayCombat.cs', 'RealPlayFullRun.cs',
                 'ProbeSaveIsolationPatcher.cs', 'ProbePlatformIsolationPatcher.cs')
        with tempfile.TemporaryDirectory() as directory:
            game = Path(directory)
            (game / 'inputs').mkdir()
            manifest = {}
            for name in names:
                data = ('fixture ' + name).encode()
                (game / 'inputs' / name).write_bytes(data)
                manifest[name] = hashlib.sha256(data).hexdigest().upper()
            (game / 'source-hashes.json').write_text(json.dumps(manifest))
            self.assertEqual(verify_fixture_inputs(game), manifest)
            target = game / 'inputs' / 'RealPlayFullRun.cs'
            original = target.read_bytes()
            target.write_bytes(original + b' changed')
            with self.assertRaisesRegex(ValueError, 'hash mismatch'):
                verify_fixture_inputs(game)
            target.write_bytes(original)
            target.unlink()
            with self.assertRaisesRegex(ValueError, 'file set mismatch'):
                verify_fixture_inputs(game)


if __name__ == '__main__':
    unittest.main()
