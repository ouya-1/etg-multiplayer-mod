import json
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

TOOLS = Path(__file__).resolve().parents[2] / 'native/steamnet_bridge/tools'
sys.path.insert(0, str(TOOLS))
from compare_latency_runs import collect, compare


def write_run(root, mode, timing, *, linked=True, **result_fields):
    game, relay = root / 'game', root / 'relay'
    game.mkdir(parents=True)
    relay.mkdir()
    common = dict(status='PASS', seed=1, generationScheduler=mode)
    game_result = dict(common, windowGrid={}, **result_fields)
    relay_result = dict(common, preservePolicy=True, realGameOverSteamVerified=True,
                        samePhysicalPc=False, gameMode='combat')
    if linked:
        game_result['relayRoot'], relay_result['gameEvidence'] = str(relay), str(game)
    (game / 'result.json').write_text(json.dumps(game_result))
    (relay / 'relay-run.json').write_text(json.dumps(relay_result))
    (game / 'save-before.json').write_text('[]')
    roles = {}
    for role in ('A', 'B'):
        config = game / role / 'BepInEx/config'
        config.mkdir(parents=True)
        (config / 'com.local.etg.multiplayer.cfg').write_text(
            'BoundedGenerationBroadcast = ' + ('true' if mode == 'bounded' else 'false'))
        (game / role / 'realplay.log').write_text('')
        (relay / role).mkdir()
        (relay / role / 'timing.tsv').write_text(timing)
        roles[role] = dict(frames={}, input=dict(gameBytes=0, snapshots=[]))
    audit = root / 'audit.json'
    audit.write_text(json.dumps(dict(gameRoot=str(game), relayRoot=str(relay), roles=roles)))
    return audit


class ComparisonTests(unittest.TestCase):
    def rows(self):
        return [dict(game=str(i), relay='relay' + str(i), mode=mode, seed=1, saveBefore=[], window={})
                for i, mode in enumerate(('legacy', 'bounded', 'bounded', 'legacy'))]

    def run_rows(self, rows):
        with patch('compare_latency_runs.collect', side_effect=rows):
            return compare(list(range(len(rows))))

    def test_abba_accepted(self):
        self.assertEqual(len(self.run_rows(self.rows())['runs']), 4)

    def test_every_controlled_difference_rejected(self):
        for key in ('seed', 'saveBefore', 'window'):
            rows = self.rows()
            rows[1][key] = 'changed'
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, 'uncontrolled difference'):
                self.run_rows(rows)

    def test_duplicate_is_not_repeat(self):
        rows = self.rows()
        rows[3]['game'] = rows[0]['game']
        with self.assertRaisesRegex(ValueError, 'duplicate game'):
            self.run_rows(rows)

    def test_single_candidate_rejected(self):
        rows = self.rows()
        rows[2]['mode'] = 'legacy'
        with self.assertRaisesRegex(ValueError, 'need repeated'):
            self.run_rows(rows)

    def test_collect_invalid_readings_rejected(self):
        header = 'realtimeOk\tsteamPingMs\tpendingReliable\tipcBacklogBytes\n'
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            path = write_run(root, 'legacy', header)
            for row in ('2\t0\t0\t0', '\t0\t0\t0', '1\t-2\t0\t0', '1\t0\t-1\t0', '0\t0\t0\t-1',
                        '1\tNaN\t0\t0', '1\t0\tNaN\t0', '0\t0\t0\tNaN', '1\tinf\t0\t0',
                        '1\t1.5\t0\t0', '1\t0\t0.75\t0', '0\t0\t0\t2.5'):
                (root / 'relay/A/timing.tsv').write_text(header + row + '\n')
                with self.subTest(row=row), self.assertRaises(ValueError):
                    collect(path)
            # An SDK failure supplies no SDK readings to validate; IPC is independent.
            (root / 'relay/A/timing.tsv').write_text(header + '0\tNaN\t-4\t12\n')
            timing = collect(path)['roles']['A']['timing']
            self.assertEqual(timing['steamPingMs'], {'count': 0})
            self.assertEqual(timing['pendingReliable'], {'count': 0})
            self.assertEqual(timing['ipcBacklogBytes']['maximum'], 12)

    def test_reused_timing_root_is_not_an_independent_run(self):
        with TemporaryDirectory() as tmp:
            base = Path(tmp)
            runs = [write_run(base / str(i), mode, '', linked=False)
                    for i, mode in enumerate(('legacy', 'bounded', 'bounded', 'legacy'))]
            last = json.loads(runs[3].read_text())
            last['relayRoot'] = str(base / '0/game/../relay')
            runs[3].write_text(json.dumps(last))
            with self.assertRaisesRegex(ValueError, 'duplicate relay'):
                compare(runs)

    def test_reported_root_mismatch_is_rejected(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            path = write_run(root, 'legacy', '', linked=False)
            for file, field in (('relay/relay-run.json', 'gameEvidence'), ('game/result.json', 'relayRoot')):
                record = root / file
                original = json.loads(record.read_text())
                record.write_text(json.dumps(dict(original, **{field: str(root / 'different-run')})))
                with self.subTest(field=field), self.assertRaisesRegex(ValueError, field):
                    collect(path)
                record.write_text(json.dumps(original))

    def test_cli_uses_only_available_sdk_samples(self):
        header = 'realtimeOk\tsteamPingMs\tpendingReliable\tipcBacklogBytes\n'
        # No clock, delivery or queue-time columns are needed to compare these three metrics.
        mixed = header + '0\t0\t0\t300\n1\t-1\t200\t7\n1\t0\t0\t9\n1\t45\t4096\t0\n'
        unavailable = header + '0\t0\t0\t800\n0\t0\t0\t32\n'
        no_flag = 'steamPingMs\tpendingReliable\tipcBacklogBytes\n45\t1234\t17\n'
        unknown_ping = header + '1\t-1\t0\t4\n'
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            paths = [write_run(root / 'mixed', 'legacy', mixed, candidateCommit='same'),
                     write_run(root / 'unavailable', 'bounded', unavailable, candidateCommit='same'),
                     write_run(root / 'empty', 'bounded', header),
                     write_run(root / 'no-flag', 'legacy', no_flag, linked=False),
                     write_run(root / 'unknown-ping', 'legacy', unknown_ping)]
            output = root / 'report.json'
            cli = subprocess.run([sys.executable, '-B', str(TOOLS / 'compare_latency_runs.py'),
                                  *paths, '--output', output], capture_output=True, text=True)
            self.assertEqual(cli.returncode, 0, cli.stderr)
            report = json.loads(output.read_text())
        self.assertEqual(report['controlledKeys'], ['seed', 'saveBefore', 'window'])
        self.assertEqual([r['runnerCommit'] for r in report['runs']], ['same', 'same', None, None, None])
        self.assertIn('product and fixture identity unverified', report['scope'])
        self.assertNotRegex(report['scope'], r'same-PC|Steam480|R2')
        self.assertEqual([r['gameRelayRootsVerified'] for r in report['runs']], [True, True, True, False, True])
        self.assertIn('scheduler effect not established', cli.stdout)
        self.assertEqual(cli.stdout.count('pendingPeak N/A'), 3)
        for role in ('A', 'B'):
            mix, off, empty, unknown, no_ping = (run['roles'][role]['timing'] for run in report['runs'])
            self.assertEqual((mix['pendingReliable']['count'], mix['pendingReliable']['p50'],
                              mix['pendingReliable']['maximum']), (3, 200, 4096))
            self.assertEqual((mix['steamPingMs']['count'], mix['steamPingMs']['p50'],
                              mix['steamPingMs']['maximum']), (2, 0, 45))
            self.assertEqual((mix['ipcBacklogBytes']['count'], mix['ipcBacklogBytes']['maximum']), (4, 300))
            for timing, samples, backlog in ((off, 2, 800), (empty, 0, None), (unknown, 1, 17)):
                self.assertEqual(timing['pendingReliable'], {'count': 0})
                self.assertEqual(timing['steamPingMs'], {'count': 0})
                self.assertEqual(timing['ipcBacklogBytes']['count'], samples)
                self.assertEqual(timing['ipcBacklogBytes'].get('maximum'), backlog)
            self.assertEqual((mix['unavailableSdkSamples'], mix['unavailablePingSamples']), (1, 2))
            self.assertEqual(unknown['unavailableSdkSamples'], 1)
            self.assertEqual(no_ping['steamPingMs'], {'count': 0})
            self.assertEqual((no_ping['pendingReliable']['count'], no_ping['pendingReliable']['maximum']), (1, 0))
