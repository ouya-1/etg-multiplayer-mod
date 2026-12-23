"""Report observed Bullat animation transitions and exact snapshot matches, not a desktop verdict."""
import argparse
from collections import Counter
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import read_role, safe, strict_json


def observe(root, role):
    rows, errors = read_role(root, role)
    targets = [row['payload'] for row in rows if row['type'] == 'reg4_target']
    if len(targets) != 1 or targets[0]['guid'] != '2feb50a6a40f4f50982e89fd276f6f15':
        raise ValueError(f'{role}: no unique Bullat binding')
    target = targets[0]
    events = [row for row in rows if row['type'] == 'bat_route']
    if not events or not any(row['type'] == 'driver_milestone' and row['payload']['stage'] == 'scenario_done'
                             for row in rows):
        raise ValueError(f'{role}: incomplete observation')
    first = events[0]['payload']
    identity = first['route'], first['arenaBase'], target['wire']
    expected_room = role == 'client' or first['route'] == 'same'
    poses = {}
    jumps = []
    advances = entries = idle = in_view = 0
    previous = None
    for event in events:
        body = event['payload']
        if (event['floor'] != 1 or body['sameRoom'] != expected_room or body['object'] != target['object']
                or (body['route'], body['arenaBase'], body['wire']) != identity):
            raise ValueError(f"{role}: changed room or binding at {event['seq']}")
        sequence = body['sample']
        if sequence and (role == 'host' or body['positionSeq'] == sequence):
            pose = body['netX'], body['netY'], body['wireClip'], body['wireFrame']
            if poses.setdefault(sequence, pose) != pose:
                raise ValueError(f'{role}: conflicting poses for sample {sequence}')
        if body.get('clip') != 'idle' or not body['visible']:
            previous = None
            continue
        if (body['wrap'] != 'Loop' or not body['sameCollection'] or body['spriteId'] != body['expectedId']
                or body['frames'] != 6 or body['fps'] != 10):
            raise ValueError(f"{role}: unexpected idle pose at {event['seq']}")
        idle += 1
        in_view += body['inView']
        if previous is not None:
            if event['frame'] != previous['frame'] + 1:
                raise ValueError(f"{role}: missing Unity frame before {event['frame']}")
            prior = previous['payload']
            entries += body['inView'] and not prior['inView']
            if body['spriteId'] != prior['spriteId']:
                advances += 1
                if (prior['currentFrame'] + 1) % body['frames'] != body['currentFrame']:
                    jumps.append((event['frame'], sequence, prior['currentFrame'], body['currentFrame'],
                                  body['simMs'] - prior['simMs']))
        previous = event
    if not idle or not advances:
        raise ValueError(f'{role}: no observed idle animation progress')
    motion = dict(start=[first['x'], first['y']], clips=Counter(row['payload'].get('clip', 'unbound') for row in events))
    if role == 'host':
        states = [row['payload'] for row in events if row['payload'].get('clip') == 'idle' and row['payload']['visible']]
        bounds = [row['payload'] for row in rows if row['type'] == 'bat_ai' and 'expectedMin' in row['payload']]
        motion.update(paths=sum(state['hasPath'] for state in states), speed=max(state['velocity'] for state in states),
                      moving=sum(state['hasPath'] and state['engaged'] and not state['preventMovement']
                                 and state['velocity'] > 0 and state['targetDistance'] is not None for state in states),
                      remoteBoundsChanges=len(bounds), matchingChanges=sum(
                          state['min'] == state['expectedMin'] and state['max'] == state['expectedMax'] for state in bounds))
    return identity, poses, dict(motion, room=events[0]['room'], idle=idle, inView=in_view, entries=entries,
                                 changes=advances, jumps=jumps, samples=len(poses), logErrors=len(errors))


def compare(root):
    run = strict_json(safe(root / 'run.json').read_text(encoding='utf-8-sig'))
    if run['runnerError'] or run['residualEtgCount'] or any(run['roles'][role]['exitCode'] != 0 for role in ('host', 'client')):
        raise ValueError('Incomplete duo')
    binding, host, authority = observe(root, 'host')
    other, client, replica = observe(root, 'client')
    common = host.keys() & client.keys()
    if binding != other or not common:
        raise ValueError('No common binding and snapshot')
    return dict(run=root.name, binding=binding, host=authority, client=replica, paired=len(common),
                distinctXY=len({host[seq][:2] for seq in common}),
                mismatches=sorted(seq for seq in common if host[seq] != client[seq]))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--require-motion', action='store_true')
    parser.add_argument('runs', nargs='+', type=Path)
    args = parser.parse_args()
    for directory in args.runs:
        result = compare(directory)
        print(json.dumps(result, ensure_ascii=False))
        if args.require_motion and (result['mismatches'] or result['distinctXY'] < 2 or not result['host']['moving']
                or (result['binding'][0] != 'same' and not result['host']['matchingChanges'])):
            raise SystemExit(f'{directory}: no confirmed movement or disagreeing snapshots')
