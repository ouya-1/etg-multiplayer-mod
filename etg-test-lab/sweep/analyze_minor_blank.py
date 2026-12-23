"""Check native pot breaks by environment ID and report log faults separately."""
import argparse
from collections import Counter
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import read_role, safe, strict_json


def check(root, baseline, require_requests):
    run = strict_json(safe(root / 'run.json').read_text(encoding='utf-8-sig'))
    if run['runnerError'] or run['residualEtgCount']:
        raise ValueError('Invalid run')
    cases = ['none', 'client', 'both', 'host']
    result = {'run': root.name}
    ids, rooms, effects = {}, {}, {}
    for role in ('host', 'client'):
        rows, errors = read_role(root, role)
        if run['roles'][role]['exitCode'] or not any(row['type'] == 'driver_milestone'
                and row['payload']['stage'] == 'scenario_done' for row in rows):
            raise ValueError(f'{role}: incomplete scenario')
        events = [row for row in rows if row['type'].startswith('minor_')]
        rooms[role], = {row['room'] for row in events}
        if {row['floor'] for row in events} != {1}:
            raise ValueError('Wrong floor')
        ready = [row['payload'] for row in events if row['type'] == 'minor_ready']
        ids[role] = [item['id'] for item in ready]
        if ([item['test'] for item in ready] != cases or len(set(ids[role])) != 4
                or any(item['count'] != int(item['test'] in (role, 'both')) for item in ready)):
            raise ValueError(f'{role}: wrong pot setup')
        broken = [row['payload'] for row in events if row['type'] == 'minor_broken']
        shots = [row['payload'] for row in events if row['type'] == 'minor_shot']
        if (broken != [{'test': item['test'], 'id': item['id']} for item in ready]
                or shots != ([] if role == 'host' else [{'id': key, 'result': 'Success'} for key in ids[role]])):
            raise ValueError(f'{role}: expected one client shot and two native breaks per pot')
        start = next((index for index, row in enumerate(events) if row['type'] == 'minor_burst'), len(events))
        rolls = [(row['payload']['id'], row['payload']['count']) for row in events[:start] if row['type'] == 'minor_roll']
        expected = [0, 1, 2, 1] if role == 'host' else [0] * 4
        if baseline:
            expected = [item['count'] for item in ready]
        if rolls != [(key, count) for key, count in zip(ids[role], expected) if count]:
            raise ValueError(f'{role}: incorrect rolls {rolls}')
        result[role] = dict(counts=expected, logErrors=len(errors))
        requests = [row['payload'] for row in events if row['type'] == 'minor_request']
        if require_requests and role == 'host':
            for key in ids[role][1:3]:
                request, = [item for item in requests if item['id'] == key]
                if request['slot'] != 1 or not request['transaction'] or request['answer'] != 1:
                    raise ValueError(f'{role}: missing applied client request for {key}')
        if requests:
            result[role]['requests'] = requests
        if start == len(events):
            continue
        burst = events[start]['payload']
        part = events[start + 1:]
        count = 1 if burst['mode'] == 'down' else 2
        if burst['down'] != (count == 1 and role == 'host') or (not burst['down'] and burst['count'] != 1):
            raise ValueError('Unexpected life or synergy state')
        trials = [row['payload'] for row in part if row['type'] == 'minor_roll']
        hits = sum(item['value'] < count * .01 for item in trials)
        if any(item['count'] != count for item in trials) or (role == 'host' and not hits) or (role == 'client' and trials):
            raise ValueError(f'{role}: wrong contribution or missing natural proc')
        effects[role] = Counter((row['payload']['center'], row['payload']['radius']) for row in part if row['type'] == 'minor_silencer')
        native = sum(row['type'] == 'minor_blank' for row in part)
        if (native != (hits if count == 2 else 0) or part[-1]['type'] != 'minor_end'
                or (role == 'host' and sum(effects[role].values()) != hits)):
            raise ValueError(f'{role}: wrong effect ownership')
        result[role].update(mode=burst['mode'], trials=len(trials), hits=hits, native=native, effects=sum(effects[role].values()))
    if (ids['host'] != ids['client'] or rooms['host'] == rooms['client'] or effects.get('host') != effects.get('client')
            or result['host'].get('mode') != result['client'].get('mode')):
        raise ValueError('Pot identity, split room or effect mismatch')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', action='store_true')
    parser.add_argument('--require-requests', action='store_true')
    parser.add_argument('runs', nargs='+', type=Path)
    args = parser.parse_args()
    for directory in args.runs:
        print(json.dumps(check(directory, args.baseline, args.require_requests)))
