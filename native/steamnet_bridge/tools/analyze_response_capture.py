"""Read-only native-binding/remote-presentation evidence for same-PC isolated runs."""
import argparse
from bisect import bisect_left
import csv
import hashlib
import json
import math
from pathlib import Path

from analyze_latency_capture import distribution
from verify_pair_results import require

KINDS = ('move', 'aim', 'fire', 'roll')


def rows(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        return list(csv.DictReader(stream, delimiter='\t'))


def input_summary(events, floors=2, trials=8):
    expected = {(f, t, k) for f in range(1, floors + 1) for t in range(trials) for k in KINDS}
    seen, frequencies = set(), set()
    values = {k: {'requestToSampleMs': [], 'sampleToEffectMs': [], 'requestToEffectMs': [],
                  'sampleToEffectFrames': []} for k in KINDS}
    previous = 0
    for row in events:
        key = (int(row['floor']), int(row['trial']), row['kind'])
        require(key in expected and key not in seen, 'unexpected or duplicate input event')
        seen.add(key)
        request, sample, effect, frequency = [int(row[n]) for n in
                                            ('requestTick', 'sampleTick', 'effectTick', 'frequency')]
        rf, sf, ef = [int(row[n]) for n in ('requestFrame', 'sampleFrame', 'effectFrame')]
        require(0 < previous + 1 <= request <= sample <= effect and frequency > 0,
                'invalid input timestamp ordering')
        require(0 <= rf <= sf <= ef, 'invalid input frame ordering')
        previous = effect
        frequencies.add(frequency)
        group = values[key[2]]
        group['requestToSampleMs'].append(1000 * (sample - request) / frequency)
        group['sampleToEffectMs'].append(1000 * (effect - sample) / frequency)
        group['requestToEffectMs'].append(1000 * (effect - request) / frequency)
        group['sampleToEffectFrames'].append(ef - sf)
    require(seen == expected, 'incomplete native input events')
    require(len(frequencies) == 1, 'inconsistent input clock frequency')
    return {kind: {name: distribution(data) for name, data in group.items()} for kind, group in values.items()}


def parse_frames(data):
    result, previous = [], 0
    frequencies, peers = set(), set()
    require(0 < len(data) <= 30000, 'missing or excessive frame rows')
    for row in data:
        item = {key: int(row[key]) for key in ('tick', 'frequency', 'frame', 'floor', 'trial', 'sequence', 'peer', 'sourceMs')}
        item.update({key: float(row[key]) for key in
                     ('seconds', 'localX', 'localY', 'localAngle', 'appliedAgeMs', 'renderLeadMs', 'netX', 'netY', 'ghostX', 'ghostY')})
        require(all(math.isfinite(v) for v in item.values()), 'nonfinite frame field')
        require(item['tick'] > previous and item['frequency'] > 0 and item['appliedAgeMs'] >= 0,
                'invalid frame clock or sample age')
        require(0 <= item['sequence'] <= 0xffffffff and 0 <= item['sourceMs'] <= 0xffffffffffffffff,
                'invalid pose watermark range')
        if result and item['floor'] == result[-1]['floor']:
            prior = result[-1]
            require((item['sequence'] - prior['sequence']) & 0xffffffff < 0x80000000,
                    'accepted pose sequence regressed')
            require(item['sourceMs'] >= prior['sourceMs'], 'accepted source time regressed')
        require(row['visible'] in ('True', 'False'), 'invalid visibility')
        require(row['kind'] in (*KINDS, 'idle', 'reset', 'settle'), 'unknown frame stage')
        item['kind'], item['visible'] = row['kind'], row['visible'] == 'True'
        result.append(item)
        previous = item['tick']
        frequencies.add(item['frequency'])
        peers.add(item['peer'])
    require(len(frequencies) == len(peers) == 1, 'mixed peer or clock in frame rows')
    return result


def source_at(source, ticks, tick):
    right = bisect_left(ticks, tick)
    if right == 0 or right == len(source):
        return None
    a, b = source[right - 1], source[right]
    if ((a['floor'], a['trial']) != (b['floor'], b['trial'])
            or a['kind'] in ('reset', 'settle') or b['kind'] in ('reset', 'settle')
            or b['tick'] - a['tick'] > a['frequency'] * .05):
        return None
    alpha = (tick - a['tick']) / (b['tick'] - a['tick'])
    return (a['localX'] + alpha * (b['localX'] - a['localX']),
            a['localY'] + alpha * (b['localY'] - a['localY']), a['floor'])


def remote_summary(receiver, source):
    require(receiver[0]['frequency'] == source[0]['frequency'], 'cross-process clock frequency differs')
    ticks = [r['tick'] for r in source]
    net_errors, ghost_errors, active_age, render_lead, frame_ms = [], [], [], [], []
    fitted = {lag: [] for lag in range(0, 251, 5)}
    invisible = 0
    for i, row in enumerate(receiver):
        if i and row['floor'] == receiver[i - 1]['floor']:
            frame_ms.append(1000 * (row['tick'] - receiver[i - 1]['tick']) / row['frequency'])
        truth = source_at(source, ticks, row['tick'])
        if truth is None or truth[2] != row['floor']:
            continue
        invisible += not row['visible']
        active_age.append(row['appliedAgeMs'])
        render_lead.append(row['renderLeadMs'])
        net_errors.append(math.hypot(row['netX'] - truth[0], row['netY'] - truth[1]))
        ghost_errors.append(math.hypot(row['ghostX'] - truth[0], row['ghostY'] - truth[1]))
        candidates = [source_at(source, ticks, row['tick'] - lag * row['frequency'] / 1000) for lag in fitted]
        # Use an identical cohort at every lag, excluding resets and long source frame gaps.
        if any(p is None or p[2] != row['floor'] for p in candidates):
            continue
        for lag, position in zip(fitted, candidates):
            fitted[lag].append((row['ghostX'] - position[0]) ** 2 + (row['ghostY'] - position[1]) ** 2)
    require(len(ghost_errors) >= 100, 'insufficient aligned remote frames')
    fits = [dict(lagMs=lag, count=len(errors), rmseUnits=math.sqrt(sum(errors) / len(errors)))
            for lag, errors in fitted.items() if errors]
    return dict(alignedFrames=len(ghost_errors), invisibleFrames=invisible,
                appliedAgeMs=distribution(active_age), renderLeadMs=distribution(render_lead),
                acceptedSequenceChanges=sum(a['sequence'] != b['sequence'] for a, b in zip(receiver, receiver[1:])),
                sameFloorWatermarksMonotonic=True,
                netPositionErrorUnits=distribution(net_errors),
                ghostPositionErrorUnits=distribution(ghost_errors), observedFrameMs=distribution(frame_ms),
                fittedFollowingLag=min(fits, key=lambda f: f['rmseUnits']) if fits else None,
                lagFit= fits)


def steady_motion_summary(receiver, source):
    require(receiver[0]['frequency'] == source[0]['frequency'], 'cross-process clock frequency differs')
    ticks = [r['tick'] for r in source]
    residuals, speeds = [], []
    for previous, row in zip(receiver, receiver[1:]):
        dt = (row['tick'] - previous['tick']) / row['frequency']
        if not 0 < dt <= .05 or previous['floor'] != row['floor'] or not (row['visible'] and previous['visible']):
            continue
        half_window = row['frequency'] * .1
        begin, end = row['tick'] - half_window, row['tick'] + half_window
        positions = [source_at(source, ticks, t) for t in (begin, row['tick'], end)]
        if any(p is None or p[2] != row['floor'] for p in positions):
            continue
        segment = source[max(0, bisect_left(ticks, begin) - 1):bisect_left(ticks, end) + 1]
        if (len({(r['floor'], r['trial']) for r in segment}) != 1
                or any(r['kind'] in ('reset', 'settle') for r in segment)
                or any(b['tick'] - a['tick'] > row['frequency'] * .05 for a, b in zip(segment, segment[1:]))):
            continue
        a, middle, b = positions
        left = ((middle[0] - a[0]) / .1, (middle[1] - a[1]) / .1)
        right = ((b[0] - middle[0]) / .1, (b[1] - middle[1]) / .1)
        scale = max(math.hypot(*left), math.hypot(*right))
        if scale < 1 or math.hypot(left[0] - right[0], left[1] - right[1]) > .2 * scale:
            continue
        expected = ((b[0] - a[0]) / .2, (b[1] - a[1]) / .2)
        actual = ((row['ghostX'] - previous['ghostX']) / dt, (row['ghostY'] - previous['ghostY']) / dt)
        residuals.append(math.hypot(actual[0] - expected[0], actual[1] - expected[1]))
        speeds.append(math.hypot(*actual))
    return dict(eligibleFrames=len(residuals), velocityResidualUnitsPerSecond=distribution(residuals) if residuals else None,
                rmsVelocityResidual=math.sqrt(sum(v * v for v in residuals) / len(residuals)) if residuals else None,
                stoppedFrames=sum(speed < .01 for speed in speeds),
                definition='200ms source window; speed >=1 unit/s; half-window velocities agree within 20%; '
                           'no reset, trial transition, or >50ms source/receiver gap; not perceived-smoothness proof')


def analyze(relay_root):
    report = json.loads((relay_root / 'relay-run.json').read_text(encoding='utf-8-sig'))
    require(report['status'] == 'PASS' and report.get('responseObservationVerified') is True
            and report.get('samePhysicalPc') is True and report.get('productPolicyDeliveryVerified') is True,
            'successful same-PC policy-preserving response run required')
    game = Path(report['gameEvidence'])
    result = json.loads((game / 'result.json').read_text(encoding='utf-8-sig'))
    require(result['status'] == 'PASS' and result['response'] is True
            and result['roles'] == ['A', 'B'] and result['floorCount'] == 2, 'wrong game scope')
    frames, inputs, hashes = {}, {}, {}
    for role in ('A', 'B'):
        folder = game / role
        require((folder / 'done.txt').read_text().strip() == 'PASS isolated real play', 'game did not pass')
        proof = json.loads((folder / 'response-result.json').read_text())
        require(proof.get('schema') == 2 and proof['completed'] == proof['expected'] == 64
                and proof['hardwareLatencyMeasured'] is False,
                'incomplete response manifest')
        inputs[role] = input_summary(rows(folder / 'response-events.tsv'))
        frames[role] = parse_frames(rows(folder / 'response-frames.tsv'))
        require(proof['rows'] == len(frames[role]), 'frame manifest count mismatch')
        for name in ('response-events.tsv', 'response-frames.tsv', 'response-result.json'):
            hashes[role + '/' + name] = hashlib.sha256((folder / name).read_bytes()).hexdigest()
    analysis = dict(schema=2, scope='same-PC virtual device binding to native effects and LateUpdate pose; not hardware/display latency',
                relay=str(relay_root), game=str(game), generationScheduler=report['generationScheduler'],
                seed=report['seed'], productHash=result['productHash'], fixtureHashes=json.loads(
                    (game / 'source-hashes.json').read_text(encoding='utf-8-sig')),
                evidenceHashes=hashes, input=inputs,
                remote={role: remote_summary(frames[role], frames[other])
                        for role, other in (('A', 'B'), ('B', 'A'))},
                limitations=['Source pose interpolated only across <=50ms same-trial non-reset frames.',
                             'Applied age is time since a new sequence was applied, not end-to-end sample age.',
                             'Render lead is signed source-derived render time minus local frame time.',
                             'Following lag is a descriptive fit, not network one-way latency.',
                             'No combat, 311690, WAN, hardware-to-photon, or four-account claim.'])
    from audit_run_controls import audit as audit_controls, validate_values as control_values
    controls = audit_controls(game, result, report)
    require(controls == report.get('runControls'), 'run control evidence changed after relay audit')
    analysis.update(control_values(result), runControls=controls)
    if 'remotePoseClock' in report:
        require(report['remotePoseClock'] in ('source', 'arrival')
                and result.get('remotePoseClock') == report['remotePoseClock'], 'remote pose clock mismatch')
        analysis['remotePoseClock'] = report['remotePoseClock']
        analysis['steadyMotion'] = {role: steady_motion_summary(frames[role], frames[other])
                                    for role, other in (('A', 'B'), ('B', 'A'))}
    if 'platformIsolationVersion' in result or 'platformIsolationVerified' in report:
        from audit_game_isolation import audit
        require(report.get('platformIsolationVerified') is True, 'relay did not verify platform isolation')
        analysis['isolation'] = audit(game, result)
    if 'graphicsThreading' in result or 'graphicsThreading' in report:
        from audit_native_graphics import audit as audit_graphics
        require(result.get('graphicsThreading') == report.get('graphicsThreading'), 'graphics mode mismatch')
        graphics = {role: audit_graphics(game / role, result['graphicsThreading']) for role in ('A', 'B')}
        require(graphics == report.get('graphics'), 'graphics evidence changed after relay audit')
        analysis['graphicsThreading'] = result['graphicsThreading']
        analysis['graphicsIdentity'] = {role: graphics[role]['runtime'] for role in ('A', 'B')}
        analysis['graphics'] = graphics
    if 'screenshotCapture' in result or 'screenshotCapture' in report:
        from audit_desktop_capture import audit as audit_capture
        require(result.get('screenshotCapture') == report.get('screenshotCapture'), 'capture mode mismatch')
        captures = {role: audit_capture(game / role, result['screenshotCapture']) for role in ('A', 'B')}
        require(captures == report.get('captures'), 'capture evidence changed after relay audit')
        analysis['screenshotCapture'] = result['screenshotCapture']
        analysis['captures'] = captures
    return analysis


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('relay', type=Path)
    parser.add_argument('--out', required=True, type=Path)
    args = parser.parse_args()
    result = analyze(args.relay.resolve())
    with args.out.open('x', encoding='utf-8') as stream:
        json.dump(result, stream, indent=2)
    print('RESPONSE_ANALYSIS', args.out)
