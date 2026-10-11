"""Read-only native input observations during enhanced, live boss combat."""
import hashlib
import json
import math

from analyze_response_capture import KINDS, input_summary, rows
from analyze_latency_capture import distribution
from verify_pair_results import require


def summarize(events, frames, role):
    require(role in ('A', 'B'), 'unknown combat response role')
    summary = input_summary(events, trials=4)
    require(0 < len(frames) <= 12000, 'missing or excessive combat response frames')
    floors = {1: [], 2: []}
    previous_tick, previous_frame = 0, -1
    frequencies = set()
    travel_keys = {'travelAllowed', 'moveX', 'moveY'}
    travel_recorded = bool(travel_keys.intersection(frames[0]))
    for row in frames:
        require(travel_keys.intersection(row) == (travel_keys if travel_recorded else set()),
                'missing or mixed native travel evidence')
        item = {key: int(row[key]) for key in (
            'tick', 'frequency', 'frame', 'floor', 'trial', 'enemies', 'nonLocalProjectiles', 'enemyShots', 'pending')}
        item.update({key: float(row[key]) for key in ('knockbackSquared', 'health')})
        require(all(math.isfinite(value) for value in item.values()), 'nonfinite combat response frame')
        require(item['floor'] in floors and 0 <= item['trial'] <= 4
                and row['kind'] in (*KINDS, 'idle'), 'invalid combat response frame stage')
        require(item['tick'] > previous_tick and item['frame'] > previous_frame and item['frequency'] > 0,
                'invalid combat response clock')
        require(item['enemies'] > 0 and item['health'] > 0
                and item['nonLocalProjectiles'] >= 0 and item['enemyShots'] >= 0,
                'combat response missing live load')
        require(item['pending'] in (0, 1) and item['knockbackSquared'] >= 0
                and (item['pending'] == 0 or (row['kind'] != 'idle' and item['knockbackSquared'] == 0)),
                'combat response pending input confounded by knockback')
        if travel_recorded:
            allowed = int(row['travelAllowed'])
            move_x, move_y = float(row['moveX']), float(row['moveY'])
            require(allowed in (0, 1) and math.isfinite(move_x) and math.isfinite(move_y)
                    and abs(move_x) <= 1 and abs(move_y) <= 1
                    and (allowed == 0 or row['kind'] in ('idle', 'aim', 'fire')),
                    'invalid or confounded native travel evidence')
            item['nativeTravelMoving'] = int(allowed == 1 and move_x * move_x + move_y * move_y > .01)
        if floors[2]:
            require(item['floor'] == 2, 'combat response floor regressed')
        floors[item['floor']].append(item)
        previous_tick, previous_frame = item['tick'], item['frame']
        frequencies.add(item['frequency'])
    require(len(frequencies) == 1, 'mixed combat response clock frequency')
    load = {}
    for floor, data in floors.items():
        require(len(data) >= 2, 'missing boss combat response window')
        shots = [row['enemyShots'] for row in data]
        require(all(a <= b for a, b in zip(shots, shots[1:])), 'enemy shot count regressed')
        if role == 'A':
            require(shots[-1] > shots[0], 'native enemies did not attack during measured window')
        require(max(row['nonLocalProjectiles'] for row in data) > 0, 'no nonlocal projectile load observed')
        for event in events:
            if int(event['floor']) != floor:
                continue
            require(int(event['requestEnemies']) > 0 and int(event['effectEnemies']) > 0,
                    'input event outside live combat')
            require(int(event['frequency']) in frequencies
                    and data[0]['tick'] <= int(event['requestTick']) <= int(event['effectTick']) <= data[-1]['tick']
                    and data[0]['frame'] <= int(event['requestFrame']) <= int(event['effectFrame']) <= data[-1]['frame'],
                    'input event outside recorded combat window')
        load[str(floor)] = dict(
            frames=len(data), enemies=distribution([row['enemies'] for row in data]),
            nonLocalProjectiles=distribution([row['nonLocalProjectiles'] for row in data]),
            nativeEnemyShotDelta=shots[-1] - shots[0],
            observedFrameMs=distribution([
                1000 * (b['tick'] - a['tick']) / a['frequency'] for a, b in zip(data, data[1:])]))
        if travel_recorded:
            load[str(floor)]['nativeTravelMovingFrames'] = sum(row['nativeTravelMoving'] for row in data)
    return dict(input=summary, load=load, completed=len(events), hardwareLatencyMeasured=False,
                boundary='Native binding request/sample/effect during first two enhanced boss fights; '
                         'projectile counts include nonlocal friendly or unowned projectiles; '
                         'host native enemy attacks separately verified. Not hardware-to-photon latency.')


def analyze_runtime(runtime, role):
    proof = json.loads((runtime / 'combat-response-result.json').read_text(encoding='utf-8-sig'))
    require(proof.get('schema') == 1 and proof.get('passed') is True
            and type(proof.get('completed')) is int and proof['completed'] == 32
            and proof.get('expected') == 32 and proof.get('hardwareLatencyMeasured') is False
            and proof.get('inputSource') == 'InControl.DeviceBindingSource', 'combat response result incomplete')
    events = rows(runtime / 'combat-response-events.tsv')
    frames = rows(runtime / 'combat-response-frames.tsv')
    travel_mode = proof.get('travelMode')
    require(travel_mode in (None, 'native-bindings')
            and bool(frames) and ('travelAllowed' in frames[0]) == (travel_mode == 'native-bindings'),
            'native travel receipt mismatch')
    require(type(proof.get('rows')) is int and proof['rows'] == len(frames), 'combat response row count mismatch')
    summary = summarize(events, frames, role)
    summary['evidenceHashes'] = {
        name: hashlib.sha256((runtime / name).read_bytes()).hexdigest() for name in (
            'combat-response-result.json', 'combat-response-events.tsv', 'combat-response-frames.tsv')}
    return summary
