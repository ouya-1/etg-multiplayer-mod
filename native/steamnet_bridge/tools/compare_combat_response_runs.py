"""Compare independently revalidated native input samples under enhanced combat."""
import argparse
import json
from pathlib import Path

from analyze_fullrun_capture import analyze
from compare_response_runs import validate_runs
from verify_pair_results import read_json, require


def collect(path):
    saved = read_json(path)
    current = analyze(Path(saved['relay']))
    require(saved == current, 'full-run evidence changed after analysis')
    require(current.get('combatResponse') is True, 'enhanced native input observation required')
    game = Path(current['game'])
    result = read_json(game / 'result.json')
    current.update(audit=str(path), saveBefore=read_json(game / 'save-before.json'), window=result['windowGrid'])
    return current


def compare(runs):
    require(all(run.get('combatResponse') is True for run in runs), 'combat response mode required in every run')
    report = validate_runs(runs, 'remotePoseClock')
    require([run['remotePoseClock'] for run in runs] == ['source', 'arrival', 'arrival', 'source'],
            'provide four runs in baseline/candidate/candidate/baseline order')
    report['scope'] = ('Same-PC Steam480 enhanced native binding blocks in the first two boss fights. '
                       'Complete five-floor progression, isolation and four-lane audits are prerequisites. '
                       'Live combat load is observed, not frame-identical replay; inspect each load distribution. '
                       'No hardware-to-photon, remote rendering, or WAN inference from these input samples.')
    return report


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('audits', nargs=4, type=Path)
    parser.add_argument('--out', required=True, type=Path)
    args = parser.parse_args()
    report = compare([collect(path) for path in args.audits])
    with args.out.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, indent=2)
    print('COMBAT_RESPONSE_COMPARISON', args.out)
