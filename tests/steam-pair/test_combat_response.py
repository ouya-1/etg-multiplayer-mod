from copy import deepcopy
import csv
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from analyze_combat_response import analyze_runtime, summarize


class CombatResponseTests(unittest.TestCase):
    def data(self):
        events, frames = [], []
        for floor in (1, 2):
            base, frame = floor * 100000, floor * 1000
            for trial in range(4):
                for i, kind in enumerate(('move', 'aim', 'fire', 'roll')):
                    slot = trial * 4 + i
                    request = base + slot * 1000 + 100
                    events.append(dict(floor=floor, trial=trial, kind=kind,
                                       requestTick=request, sampleTick=request + 10, effectTick=request + 20,
                                       requestFrame=frame + slot * 2 + 1, sampleFrame=frame + slot * 2 + 1,
                                       effectFrame=frame + slot * 2 + 1, frequency=1000000,
                                       requestEnemies=1, effectEnemies=1))
            for i in range(35):
                frames.append(dict(tick=base + i * 500, frequency=1000000, frame=frame + i,
                                   floor=floor, trial=min(4, i // 8), kind='idle', enemies=1,
                                   nonLocalProjectiles=5, enemyShots=floor * 100 + i,
                                   knockbackSquared=0, health=90, pending=0))
        return events, frames

    def test_native_events_and_separate_load(self):
        events, frames = self.data()
        result = summarize(events, frames, 'A')
        self.assertEqual(result['completed'], 32)
        self.assertFalse(result['hardwareLatencyMeasured'])
        self.assertEqual(result['input']['move']['requestToEffectMs']['count'], 8)
        self.assertEqual(result['load']['1']['nativeEnemyShotDelta'], 34)
        self.assertEqual(result['load']['2']['nonLocalProjectiles']['p95'], 5)

    def test_incomplete_duplicate_or_bad_sample_clock(self):
        events, frames = self.data()
        bad_clock = deepcopy(events)
        bad_clock[0]['sampleTick'] = bad_clock[0]['requestTick'] - 1
        for changed in (events[:-1], events + events[:1], bad_clock):
            with self.subTest(count=len(changed)), self.assertRaises(ValueError):
                summarize(changed, frames, 'A')

    def test_not_live_or_outside_recorded_window(self):
        events, frames = self.data()
        for key, value in (('requestEnemies', 0), ('effectEnemies', 0),
                           ('requestFrame', 1), ('frequency', 1)):
            changed = deepcopy(events)
            changed[0][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                summarize(changed, frames, 'A')
        with self.assertRaisesRegex(ValueError, 'recorded combat window'):
            summarize(events, frames[1:], 'A')

    def test_knockback_and_invalid_frames(self):
        events, frames = self.data()
        for edits in (dict(kind='move', pending=1, knockbackSquared=1),
                      dict(pending=1), dict(pending=2), dict(knockbackSquared=float('nan')),
                      dict(health=0), dict(enemies=0), dict(tick=0), dict(frame=-1),
                      dict(nonLocalProjectiles=-1), dict(floor=3), dict(frequency=1)):
            changed = deepcopy(frames)
            changed[1].update(edits)
            with self.subTest(edits=edits), self.assertRaises(ValueError):
                summarize(events, changed, 'A')

    def test_idle_knockback_is_not_counted_as_input_effect(self):
        events, frames = self.data()
        frames[0]['knockbackSquared'] = 2
        self.assertEqual(summarize(events, frames, 'A')['completed'], 32)

    def test_native_travel_is_recorded_without_rewriting_move_or_roll(self):
        events, frames = self.data()
        for frame in frames:
            frame.update(travelAllowed=1, moveX=1, moveY=0)
        self.assertEqual(summarize(events, frames, 'A')['load']['1']['nativeTravelMovingFrames'], 35)
        for edits in (dict(kind='move'), dict(kind='roll'), dict(travelAllowed=2),
                      dict(moveX=float('nan')), dict(moveY=float('inf')), dict(moveX=1.1)):
            changed = deepcopy(frames)
            changed[0].update(edits)
            with self.subTest(edits=edits), self.assertRaisesRegex(ValueError, 'native travel evidence'):
                summarize(events, changed, 'A')
        for key in ('travelAllowed', 'moveX', 'moveY'):
            changed = deepcopy(frames)
            del changed[1][key]
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, 'missing or mixed'):
                summarize(events, changed, 'A')

    def test_enemy_attacks_cannot_be_replaced_by_projectile_counts(self):
        events, frames = self.data()
        for frame in frames:
            frame['enemyShots'] = 1
        with self.assertRaisesRegex(ValueError, 'native enemies did not attack'):
            summarize(events, frames, 'A')
        self.assertEqual(summarize(events, frames, 'B')['completed'], 32)
        for frame in frames:
            frame['nonLocalProjectiles'] = 0
        with self.assertRaisesRegex(ValueError, 'no nonlocal projectile load'):
            summarize(events, frames, 'B')

    def test_runtime_receipt_and_actual_row_count(self):
        events, frames = self.data()
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            proof = dict(schema=1, passed=True, completed=32, expected=32, rows=len(frames),
                         inputSource='InControl.DeviceBindingSource', hardwareLatencyMeasured=False)
            receipt = root / 'combat-response-result.json'
            receipt.write_text(json.dumps(proof))
            for name, data in (('events', events), ('frames', frames)):
                with (root / f'combat-response-{name}.tsv').open('w', newline='') as stream:
                    writer = csv.DictWriter(stream, fieldnames=data[0].keys(), delimiter='\t')
                    writer.writeheader()
                    writer.writerows(data)
            self.assertEqual(len(analyze_runtime(root, 'A')['evidenceHashes']), 3)
            for edits in (dict(passed=False), dict(completed=31), dict(rows=1),
                          dict(inputSource='forcedInput'), dict(hardwareLatencyMeasured=True),
                          dict(travelMode='forced-input'), dict(travelMode='native-bindings')):
                receipt.write_text(json.dumps(dict(proof, **edits)))
                with self.subTest(edits=edits), self.assertRaises(ValueError):
                    analyze_runtime(root, 'A')
            for frame in frames:
                frame.update(travelAllowed=1, moveX=0, moveY=-1)
            with (root / 'combat-response-frames.tsv').open('w', newline='') as stream:
                writer = csv.DictWriter(stream, fieldnames=frames[0].keys(), delimiter='\t')
                writer.writeheader()
                writer.writerows(frames)
            receipt.write_text(json.dumps(dict(proof, travelMode='native-bindings')))
            self.assertEqual(analyze_runtime(root, 'A')['load']['2']['nativeTravelMovingFrames'], 35)
            receipt.write_text(json.dumps(proof))
            with self.assertRaisesRegex(ValueError, 'native travel receipt mismatch'):
                analyze_runtime(root, 'A')
