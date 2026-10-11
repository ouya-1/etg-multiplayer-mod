"""Revalidate native response evidence and reject uncontrolled comparisons."""
import argparse
import hashlib
import json
from pathlib import Path
import re

from analyze_response_capture import analyze
from audit_run_controls import CONTROL_KEYS, validate_values
from verify_pair_results import read_json, require


def collect(path):
    saved = read_json(path)
    current = analyze(Path(saved['relay']))
    require(saved == current, 'response evidence changed after analysis')
    game = Path(current['game'])
    result = read_json(game / 'result.json')
    mode = current['generationScheduler']
    require(result['generationScheduler'] == mode and mode in ('legacy', 'bounded'), 'scheduler mismatch')
    for role in ('A', 'B'):
        runtime = game / role
        require(hashlib.sha256((runtime / 'BepInEx/plugins/EtgMultiplayerMod.dll').read_bytes()).hexdigest().upper()
                == current['productHash'], 'runtime product mismatch')
        config = (runtime / 'BepInEx/config/com.local.etg.multiplayer.cfg').read_text(encoding='utf-8-sig')
        require(re.findall(r'^BoundedGenerationBroadcast\s*=\s*(true|false)\s*$', config, re.M)
                == ['true' if mode == 'bounded' else 'false'], 'actual config mismatch')
        if 'remotePoseClock' in current:
            require(re.findall(r'^RemotePlayerArrivalExtrapolation\s*=\s*(true|false)\s*$', config, re.M)
                    == ['true' if current['remotePoseClock'] == 'arrival' else 'false'],
                    'actual remote pose config mismatch')
    current.update(audit=str(path), saveBefore=read_json(game / 'save-before.json'), window=result['windowGrid'])
    return current


def validate_runs(runs, axis='generationScheduler'):
    require(axis in ('generationScheduler', 'remotePoseClock'), 'unknown comparison axis')
    modes = ('legacy', 'bounded') if axis == 'generationScheduler' else ('source', 'arrival')
    require(len({r['game'] for r in runs}) == len(runs), 'duplicate run is not repeated sampling')
    require(all(r.get(axis) in modes for r in runs), 'missing or invalid comparison mode')
    require(len(runs) >= 4 and all(sum(r[axis] == mode for r in runs) >= 2
                                 for mode in modes), 'need repeated baseline and candidate')
    for run in runs:
        validate_values(run)
        require(isinstance(run.get('graphicsIdentity'), dict) and bool(run['graphicsIdentity']),
                'missing or invalid graphics comparison control: graphicsIdentity')
    keys = ('seed', 'productHash', 'fixtureHashes', 'saveBefore', 'window') + CONTROL_KEYS + ('graphicsIdentity',)
    if axis == 'remotePoseClock':
        keys += ('generationScheduler',)
    elif any('remotePoseClock' in r for r in runs):
        require(all('remotePoseClock' in r for r in runs), 'missing remote pose clock')
        keys += ('remotePoseClock',)
    for key in keys:
        require(all(r[key] == runs[0][key] for r in runs), 'uncontrolled difference: ' + key)
    return dict(scope='Same-PC native virtual bindings and remote LateUpdate poses; no hardware or WAN claim.',
                controlledKeys=keys, runs=runs)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('audits', nargs='+', type=Path)
    parser.add_argument('--out', required=True, type=Path)
    parser.add_argument('--axis', choices=('generationScheduler', 'remotePoseClock'), default='generationScheduler')
    args = parser.parse_args()
    report = validate_runs([collect(path) for path in args.audits], args.axis)
    with args.out.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, indent=2)
    print('RESPONSE_COMPARISON', args.out)
