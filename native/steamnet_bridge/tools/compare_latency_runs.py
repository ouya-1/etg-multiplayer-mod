"""Compare recorded run metrics without attributing changes to the scheduler."""
import argparse
import csv
import json
from pathlib import Path
import re

from analyze_latency_capture import distribution
from verify_pair_results import read_json, require


def collect(path):
    audit = read_json(path)
    root, game = Path(audit['relayRoot']).resolve(), Path(audit['gameRoot']).resolve()
    relay, result = read_json(root / 'relay-run.json'), read_json(game / 'result.json')
    require(relay['status'] == result['status'] == 'PASS', 'failed run must not be hidden in a passing comparison')
    mode = result['generationScheduler']
    require(mode in ('legacy', 'bounded') and relay['generationScheduler'] == mode, 'scheduler mismatch')
    require(relay.get('preservePolicy') is True and relay.get('realGameOverSteamVerified') is True,
            'missing live policy delivery')
    require(result['seed'] == relay['seed'], 'seed mismatch')
    game_ref, relay_ref = relay.get('gameEvidence'), result.get('relayRoot')
    if game_ref:
        require(Path(game_ref).resolve() == game, 'gameEvidence does not match audit game root')
    if relay_ref:
        require(Path(relay_ref).resolve() == root, 'relayRoot does not match audit relay root')
    row = dict(audit=str(path), game=str(game), relay=str(root), mode=mode, seed=result['seed'],
               gameRelayRootsVerified=bool(game_ref and relay_ref), runnerCommit=result.get('candidateCommit'),
               saveBefore=read_json(game / 'save-before.json'), window=result['windowGrid'], roles={})
    for role in ('A', 'B'):
        runtime = game / role
        config = (runtime / 'BepInEx/config/com.local.etg.multiplayer.cfg').read_text(encoding='utf-8-sig')
        require(re.findall(r'^BoundedGenerationBroadcast\s*=\s*(true|false)\s*$', config, re.M)
                == ['true' if mode == 'bounded' else 'false'], 'actual config mismatch')
        pending, ping, backlog = [], [], []
        with (root / role / 'timing.tsv').open(encoding='utf-8-sig', newline='') as stream:
            for sample in csv.DictReader(stream, delimiter='\t'):
                ipc = int(sample['ipcBacklogBytes'])
                require(ipc >= 0, 'invalid ipcBacklogBytes')
                backlog.append(ipc)
                # With no availability column, older captures cannot establish SDK readings.
                if 'realtimeOk' not in sample:
                    continue
                flag = sample['realtimeOk']
                require(flag in ('0', '1'), 'invalid realtimeOk')
                if flag == '1':
                    reliable, ms = int(sample['pendingReliable']), int(sample['steamPingMs'])
                    require(reliable >= 0, 'invalid pendingReliable')
                    require(ms >= -1, 'invalid steamPingMs')
                    pending.append(reliable)
                    if ms >= 0:
                        ping.append(ms)
        stats = dict(pendingReliable=distribution(pending), ipcBacklogBytes=distribution(backlog),
                     steamPingMs=distribution(ping), samples=len(backlog),
                     unavailableSdkSamples=len(backlog) - len(pending), unavailablePingSamples=len(backlog) - len(ping))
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
    for key in ('game', 'relay'):
        require(len({Path(r[key]) for r in rows}) == len(rows), f'duplicate {key} run is not repeated sampling')
    require(len(rows) >= 4 and all(sum(r['mode'] == mode for r in rows) >= 2
                                for mode in ('legacy', 'bounded')), 'need repeated baseline and candidate')
    keys = ['seed', 'saveBefore', 'window']
    for key in keys:
        require(all(r[key] == rows[0][key] for r in rows), 'uncontrolled difference: ' + key)
    return dict(scope='recorded game/relay observations; product and fixture identity unverified; '
                      'scheduler effect not established; no native311690, WAN, combat completion or input latency claim',
                controlledKeys=keys, runs=rows)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('audits', nargs='+', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    report = compare(args.audits)
    with args.output.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, indent=2)
    print(report['scope'])
    for run in report['runs']:
        a = run['roles']['A']
        print(run['mode'], Path(run['game']).name, 'bytes', a['gameBytes'],
              'generation', a['generationPackets'], 'pendingPeak', a['timing']['pendingReliable'].get('maximum', 'N/A'))
