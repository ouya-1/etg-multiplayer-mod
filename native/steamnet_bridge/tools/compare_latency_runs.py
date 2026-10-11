"""Summarize controlled runs without turning performance observations into PASS gates."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re

from analyze_latency_capture import distribution
from verify_pair_results import read_json, require


def collect(path):
    audit = read_json(path)
    root, game = Path(audit['relayRoot']), Path(audit['gameRoot'])
    relay, result = read_json(root / 'relay-run.json'), read_json(game / 'result.json')
    require(relay['status'] == result['status'] == 'PASS', 'failed run must not be hidden in a passing comparison')
    mode = result['generationScheduler']
    require(mode in ('legacy', 'bounded') and relay['generationScheduler'] == mode, 'scheduler mismatch')
    require(relay.get('preservePolicy') is True and relay.get('realGameOverSteamVerified') is True,
            'missing live policy delivery')
    require(result['seed'] == relay['seed'], 'seed mismatch')
    row = dict(audit=str(path), game=str(game), relay=str(root), mode=mode, seed=result['seed'],
               productHash=result['productHash'], sourceHashes=read_json(game / 'source-hashes.json'),
               saveBefore=read_json(game / 'save-before.json'), window=result['windowGrid'], roles={})
    for role in ('A', 'B'):
        runtime = game / role
        require(hashlib.sha256((runtime / 'BepInEx/plugins/EtgMultiplayerMod.dll').read_bytes()).hexdigest().upper()
                == result['productHash'], 'runtime product mismatch')
        config = (runtime / 'BepInEx/config/com.local.etg.multiplayer.cfg').read_text(encoding='utf-8-sig')
        require(re.findall(r'^BoundedGenerationBroadcast\s*=\s*(true|false)\s*$', config, re.M)
                == ['true' if mode == 'bounded' else 'false'], 'actual config mismatch')
        with (root / role / 'timing.tsv').open(encoding='utf-8-sig', newline='') as stream:
            timings = list(csv.DictReader(stream, delimiter='\t'))
        stats = {}
        for field in ('pendingReliable', 'ipcBacklogBytes', 'steamPingMs'):
            stats[field] = distribution([float(x[field]) for x in timings])
        # Pair explicit WAIT/READY labels using the game's own monotonic clock.
        waiting, durations = {}, {}
        for line in (runtime / 'realplay.log').read_text(encoding='utf-8-sig').splitlines():
            match = re.fullmatch(r'(\d+(?:\.\d+)?) (WAIT|READY) (.+)', line)
            if not match:
                continue
            seconds, event, label = float(match[1]), match[2], match[3]
            if event == 'WAIT':
                waiting[label] = seconds
            elif label in waiting:
                durations.setdefault(label, []).append(round(seconds - waiting.pop(label), 3))
        snapshots = audit['roles'][role]['input']['snapshots']
        row['roles'][role] = dict(
            timing=stats, waitsSeconds=durations, frames=audit['roles'][role]['frames'],
            gameBytes=audit['roles'][role]['input']['gameBytes'],
            generationPackets=sum(x['packets'] for x in snapshots),
            generationWireBytes=sum(x['wireBytes'] for x in snapshots),
            duplicateWireBytes=sum(x['duplicateWireBytes'] for x in snapshots))
    return row


def compare(paths):
    rows = [collect(path) for path in paths]
    require(len({r['game'] for r in rows}) == len(rows), 'duplicate run is not repeated sampling')
    require(len(rows) >= 4 and all(sum(r['mode'] == mode for r in rows) >= 2
                                for mode in ('legacy', 'bounded')), 'need repeated baseline and candidate')
    for key in ('seed', 'productHash', 'sourceHashes', 'saveBefore', 'window'):
        require(all(r[key] == rows[0][key] for r in rows), 'uncontrolled difference: ' + key)
    return dict(scope='same-PC Steam480 R2; no native311690, WAN, combat completion or input latency claim',
                controlledKeys=['seed', 'productHash', 'sourceHashes', 'saveBefore', 'window'],
                runs=rows)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('audits', nargs='+', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    report = compare(args.audits)
    with args.output.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, indent=2)
    for run in report['runs']:
        a = run['roles']['A']
        print(run['mode'], Path(run['game']).name, 'bytes', a['gameBytes'],
              'generation', a['generationPackets'], 'pendingPeak', a['timing']['pendingReliable']['maximum'])
