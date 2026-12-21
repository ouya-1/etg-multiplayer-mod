"""Check split-room charm outcomes by authority binding, separately from log errors."""
import argparse
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import read_role, safe, strict_json


def observe(root, role):
    rows, errors = read_role(root, role)
    if not any(row['type'] == 'driver_milestone' and row['payload']['stage'] == 'scenario_done' for row in rows):
        raise ValueError(f'{role}: incomplete scenario')
    states = [row['payload'] for row in rows if row['type'] == 'charm_state']
    if not states:
        raise ValueError(f'{role}: no observed targets')
    case, arena, room = states[0]['case'], states[0]['arena'], states[0]['room']
    if case not in ('sniper-entry', 'sniper', 'sniper-stowed', 'yellow') or not room or not arena:
        raise ValueError(f'{role}: missing case or room')
    if any(row['floor'] != 1 or row['room'] != room or row['payload']['arena'] != arena or row['payload']['case'] != case
           for row in rows if row['type'] == 'charm_state'):
        raise ValueError(f'{role}: changed room or case')
    first = {state['wire'] for state in states if state['wave'] == 1}
    second = {state['wire'] for state in states if state['wave'] == 2} - first
    if len(first) != 2 or len(second) != (0 if case == 'sniper-entry' else 2):
        raise ValueError(f'{role}: incomplete batches')
    engaged = [state for state in states if state['bound'] and state['engaged']]
    if {state['wire'] for state in engaged} != first | second:
        raise ValueError(f'{role}: missing engagement')
    host = role == 'host'
    charmed = {state['wire'] for state in engaged if state['tint'] and not state['players']
               and (not host or state['enemies'])}
    hostile = {state['wire'] for state in engaged if not state['tint'] and state['players']}
    problems = []
    if case == 'yellow':
        target = charmed & first
        gone = {state['wire'] for state in states if state['wave'] == 1 and not state['bound'] and not state['exists']}
        if len(target) != 1 or not any(state['wire'] in target and not state['combat'] and state['wave'] == 1 for state in states):
            problems.append('no first-wave charm through clear')
        if gone != first:
            problems.append('first batch still present')
        if charmed & second or not second <= hostile:
            problems.append('second batch not hostile')
        if host:
            if not any(row['type'] == 'charm_tentacle' and row['payload']['sprite'] == 'kthuliber_tentacles_010'
                       and row['payload']['offscreenUpdate'] for row in rows):
                problems.append('missing native erase frame')
        elif not any(state['entries'] == 2 and state['wave'] == 2 for state in states) or not all(state['yellow'] for state in states):
            problems.append('missing second combat entry or item')
    else:
        snipers = {state['wire'] for state in engaged if state['sniper']}
        eligible = first if case == 'sniper-entry' else second
        if any(state['synergy'] != (not host and (case == 'sniper-entry' or state['wave'] == 2)) for state in states):
            problems.append('incorrect synergy control')
        if not host and any((state['synergy'] and state['gun'] != 49) or (case == 'sniper-stowed' and not state['wolf']) for state in states):
            problems.append('incorrect equipment')
        if len(snipers & eligible) != 1 or charmed != snipers & eligible or not ((first | second) - charmed) <= hostile:
            problems.append('wrong permanent charm target')
    return (case, arena, sorted(first), sorted(second)), dict(room=room, charmed=sorted(charmed),
                                                              problems=problems, logErrors=len(errors))


def compare(root):
    run = strict_json(safe(root / 'run.json').read_text(encoding='utf-8-sig'))
    if run['runnerError'] or run['residualEtgCount'] or any(run['roles'][role]['exitCode'] != 0 for role in ('host', 'client')):
        raise ValueError('Incomplete duo')
    identity, host = observe(root, 'host')
    other, client = observe(root, 'client')
    if identity != other or host['room'] == client['room'] or host['charmed'] != client['charmed']:
        raise ValueError('Not a split-room pair with matching bindings and targets')
    return dict(run=root.name, identity=identity, host=host, client=client)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('runs', nargs='+', type=Path)
    results = [compare(directory) for directory in parser.parse_args().runs]
    for result in results:
        print(json.dumps(result, ensure_ascii=False))
    sys.exit(int(any(result[role]['problems'] for result in results for role in ('host', 'client'))))
