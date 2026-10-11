"""Read-only diagnostics for roll traces, including incomplete or rejected trials."""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path
import re

from verify_pair_results import require


PREDICTION = re.compile(
    r'COMBAT-RESPONSE roll direction=\(([^,]+), ([^)]+)\) clearanceSquared=(\S+) '
    r'horizon=(\S+) nativeTravel=(\S+)')
META = ('frame', 'tick', 'frequency', 'seconds', 'floor', 'trial', 'stage', 'kind',
        'timeScale', 'rolling', 'directionX', 'directionY')


def predictions(text):
    result = []
    for match in PREDICTION.finditer(text):
        x, y, score, horizon = map(float, match.groups()[:4])
        travel = list(map(float, match[5].split(',')))
        require(len(travel) == 33 and horizon > 0
                and all(math.isfinite(v) for v in (x, y, score, horizon, *travel)),
                'invalid roll prediction')
        result.append(dict(direction=(x, y), score=score, horizon=horizon, travel=travel))
    return result


def snapshots(rows):
    result = []
    previous_tick, previous_frame, previous_seconds = -1, -1, -1
    frequency = None
    for source in rows:
        row = dict(source)
        for key in ('frame', 'tick', 'frequency', 'floor', 'trial', 'rolling', 'id'):
            row[key] = int(row[key])
        for key in ('seconds', 'timeScale', 'directionX', 'directionY', 'x', 'y',
                    'velocityX', 'velocityY'):
            row[key] = float(row[key])
            require(math.isfinite(row[key]), 'nonfinite roll trace')
        require(row['frame'] >= 0 and row['tick'] >= 0 and row['frequency'] > 0
                and row['seconds'] >= 0 and row['timeScale'] >= 0
                and row['rolling'] in (0, 1) and row['floor'] in (1, 2)
                and 0 <= row['trial'] < 4
                and row['kind'] in ('idle', 'roll')
                and row['stage'] in ('selected', 'requested', 'frame', 'ended', 'rejected')
                and row['entity'] in ('player', 'projectile'), 'invalid roll trace state')
        require(frequency in (None, row['frequency']), 'mixed roll trace clock frequency')
        frequency = row['frequency']
        if not result or row['tick'] != result[-1]['tick']:
            require(row['tick'] > previous_tick and row['frame'] >= previous_frame
                    and row['seconds'] >= previous_seconds, 'roll trace clock regressed')
            result.append({**{key: row[key] for key in META}, 'entities': {}})
            previous_tick, previous_frame, previous_seconds = row['tick'], row['frame'], row['seconds']
        snapshot = result[-1]
        require(all(row[key] == snapshot[key] for key in META), 'mixed roll snapshot metadata')
        identity = row['entity'], row['id']
        require(identity not in result[-1]['entities'], 'duplicate roll trace entity')
        snapshot['entities'][identity] = row
    require(result, 'empty roll trace')
    for snapshot in result:
        players = [row for (kind, _), row in snapshot['entities'].items() if kind == 'player']
        require(len(players) == 1, 'roll snapshot must contain one player')
        snapshot['player'] = players[0]
    return result


def distance(a, b):
    return math.hypot(a[0] - b[0], a[1] - b[1])


def summarize(rows, choices):
    groups = []
    seen = set()
    for snapshot in snapshots(rows):
        identity = snapshot['floor'], snapshot['trial']
        if snapshot['stage'] == 'selected':
            require(identity not in seen, 'duplicate roll selection')
            seen.add(identity)
            groups.append([snapshot])
        else:
            require(groups and identity == (groups[-1][0]['floor'], groups[-1][0]['trial']),
                    'roll trace missing selection')
            require(groups[-1][-1]['stage'] not in ('ended', 'rejected'), 'roll trace after terminal stage')
            groups[-1].append(snapshot)
    require(len(groups) == len(choices), 'roll prediction/selection count mismatch')
    rolls = []
    for group, choice in zip(groups, choices):
        start = group[0]
        direction = start['directionX'], start['directionY']
        require(direction == tuple(choice['direction']) and math.isclose(math.hypot(*direction), 1),
                'roll prediction direction mismatch')
        initial = {identity: row for identity, row in start['entities'].items()
                   if identity[0] == 'projectile'}
        player = start['player']
        newly_observed = set()
        closest = {'selected': None, 'newlyObserved': None}
        player_error = projectile_error = None
        unit_time_prefix = True
        requested = 0
        for snapshot in group:
            require(snapshot['player']['id'] == player['id']
                    and (snapshot['directionX'], snapshot['directionY']) == direction,
                    'roll player or direction changed')
            elapsed = (snapshot['tick'] - start['tick']) / start['frequency']
            requested += int(snapshot['stage'] == 'requested')
            unit_time_prefix &= snapshot['timeScale'] == 1
            actual = snapshot['player']['x'], snapshot['player']['y']
            if unit_time_prefix and elapsed <= choice['horizon']:
                position = elapsed / choice['horizon'] * 32
                index = min(31, int(position))
                fraction = position - index
                travel = choice['travel'][index] * (1 - fraction) + choice['travel'][index + 1] * fraction
                expected = player['x'] + direction[0] * travel, player['y'] + direction[1] * travel
                error = dict(distance=distance(actual, expected), secondsAfterSelection=elapsed)
                if player_error is None or error['distance'] > player_error['distance']:
                    player_error = error
            for identity, projectile in snapshot['entities'].items():
                if identity[0] != 'projectile':
                    continue
                known = identity in initial
                category = 'selected' if known else 'newlyObserved'
                if not known:
                    newly_observed.add(identity)
                point = projectile['x'], projectile['y']
                observation = dict(id=identity[1], distance=distance(actual, point),
                                   secondsAfterSelection=elapsed, stage=snapshot['stage'],
                                   timeScale=snapshot['timeScale'], rolling=snapshot['rolling'])
                if closest[category] is None or observation['distance'] < closest[category]['distance']:
                    closest[category] = observation
                if known and unit_time_prefix and elapsed <= choice['horizon']:
                    origin = initial[identity]
                    expected = (origin['x'] + origin['velocityX'] * elapsed,
                                origin['y'] + origin['velocityY'] * elapsed)
                    error = dict(id=identity[1], distance=distance(point, expected),
                                 secondsAfterSelection=elapsed)
                    if projectile_error is None or error['distance'] > projectile_error['distance']:
                        projectile_error = error
        require(requested <= 1, 'duplicate roll request')
        require(group[-1]['stage'] != 'ended' or requested == 1, 'roll ended without request')
        rolls.append(dict(
            floor=start['floor'], trial=start['trial'], snapshots=len(group),
            terminalStage=group[-1]['stage'], requestObserved=bool(requested),
            selectedProjectiles=len(initial), newlyObservedProjectiles=len(newly_observed),
            closestObservedCentreDistance=closest,
            maxPlayerCurveResidualBeforeTimeScaleChange=player_error,
            maxSelectedProjectileLinearResidualBeforeTimeScaleChange=projectile_error))
    return dict(schema=1, notAcceptanceEvidence=True, rolls=rolls,
                boundary='Diagnostic partial traces, not experiment PASS or collision/causation proof. '
                         'Newly observed does not prove newly spawned. Residuals use wall clock only '
                         'within the unit-time-scale prefix and logged prediction horizon. '
                         'The selection snapshot follows scoring/logging, so residuals are approximations. '
                         'Traced nonlocal collidesWithPlayer projectiles are not necessarily enemy-owned. '
                         'Snapshots may miss between-frame intersections; no collider extents are inferred.')


def analyze(runtime):
    trace, log = runtime / 'combat-response-roll-motion.tsv', runtime / 'realplay.log'
    with trace.open(encoding='utf-8-sig', newline='') as stream:
        result = summarize(list(csv.DictReader(stream, delimiter='\t')),
                           predictions(log.read_text(encoding='utf-8-sig')))
    result['hashes'] = {path.name: hashlib.sha256(path.read_bytes()).hexdigest() for path in (trace, log)}
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('runtime', type=Path)
    print(json.dumps(analyze(parser.parse_args().runtime), indent=2))
