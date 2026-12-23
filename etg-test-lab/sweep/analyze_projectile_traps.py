"""Match timed trap projectiles by network ID and detect extra local bodies."""
import argparse
from collections import Counter
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import ROLES, read_role, safe, strict_json


def check(root, baseline):
    run = strict_json(safe(root / 'run.json').read_text(encoding='utf-8-sig'))
    if run['runnerError'] or run['residualEtgCount'] != 0:
        raise ValueError('Invalid run')
    shots, setups, errors = {}, {}, {}
    for role in ROLES:
        rows, faults = read_role(root, role)
        errors[role] = len(faults)
        if run['roles'][role]['exitCode'] != 0 or not any(row['type'] == 'driver_milestone'
                and row['payload']['stage'] == 'scenario_done' for row in rows):
            raise ValueError(f'{role}: incomplete scenario')
        events = [row for row in rows if row['type'].startswith('trap_')]
        if {row['floor'] for row in events} != {1}:
            raise ValueError(f'{role}: wrong floor')
        setups[role] = [row['payload'] for row in events if row['type'] == 'trap_ready']
        lanes = {item['muzzle'].split('|')[1] for item in setups[role]}
        if len(lanes) != 2 or any(item['delay'] <= .8 for item in setups[role]):
            raise ValueError(f'{role}: need two lanes with intervals longer than the turret window')
        end, = [row['payload'] for row in events if row['type'] == 'trap_end']
        shots[role] = {}
        for row in events:
            if row['type'] != 'trap_shot':
                continue
            shot = row['payload']
            key = shot['id']
            if not key or key in shots[role] or shot['native'] != (role == 'host'):
                raise ValueError(f'{role}: wrong identity or native origin {shot}')
            shots[role][key] = (shot['template'], shot['module'], shot['variant'], shot['position'].split('|')[1])
        counts = Counter(shot[-1] for shot in shots[role].values())
        total = len(shots[role])
        if (counts.keys() != lanes or min(counts.values()) < 3 or end['remaining']
                or end['hostShots' if role == 'host' else 'replicas'] != total):
            raise ValueError(f'{role}: missing volleys or incomplete drain: {counts} {end}')
        extra = [row['payload'] for row in events if row['type'] == 'trap_extra']
        overlaps = [row['payload'] for row in events if row['type'] == 'trap_overlap']
        if role == 'client' and baseline:
            local = {item['instance'] for item in extra if item['playerCollision']}
            if not overlaps or not local:
                raise ValueError('No reproduction of a duplicate local projectile')
            for item in overlaps:
                lane = shots[role][item['id']][-1]
                if item['instance'] not in local or any(item[field].split('|')[1] != lane for field in ('local', 'replica')):
                    raise ValueError(f'Unmatched local and network bodies: {item}')
        elif extra or overlaps or (role == 'client' and end['suppressed'] != total):
            raise ValueError(f'{role}: local extras={len(extra)}, overlaps={len(overlaps)}, {end}')
    if setups['host'] != setups['client'] or shots['host'] != shots['client']:
        raise ValueError('Trap layout, shot ID, resource or lane mismatch')
    return dict(run=root.name, matched=total, extras=len(extra), overlaps=len(overlaps),
                suppressed=end['suppressed'], logErrors=errors)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', action='store_true')
    parser.add_argument('runs', nargs='+', type=Path)
    args = parser.parse_args()
    for directory in args.runs:
        print(json.dumps(check(directory, args.baseline)))
