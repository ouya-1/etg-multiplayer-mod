"""Separate SDK estimates from IPC counters; never interpret unavailable samples as zero."""
import argparse
import csv
import json
import math
from pathlib import Path

from analyze_latency_capture import distribution
from verify_pair_results import file_hash, read_json, require


def timing_summary(rows):
    parsed = []
    fields = ('steamPingMs', 'realtimeOk', 'steamQueueUsec', 'pendingReliable',
              'sentUnacked', 'ipcBacklogBytes', 'sent', 'received')
    for row in rows:
        item = {field: int(row[field]) for field in fields}
        item['seconds'] = float(row['seconds'])
        require(math.isfinite(item['seconds']) and item['seconds'] >= 0,
                'invalid transport clock')
        require(item['realtimeOk'] in (0, 1), 'invalid SDK availability flag')
        require(item['steamPingMs'] >= -1 and -1 <= item['steamQueueUsec'] < (1 << 63) - 1,
                'invalid SDK estimate')
        require(all(item[field] >= 0 for field in fields[3:]), 'negative transport counter')
        if parsed:
            prior = parsed[-1]
            require(item['seconds'] > prior['seconds'], 'transport clock did not advance')
            require(all(item[field] >= prior[field] for field in ('sent', 'received')),
                    'transport delivery counter regressed')
        parsed.append(item)
    require(parsed, 'missing transport timing samples')
    valid = [row for row in parsed if row['realtimeOk'] == 1]
    ping = [row['steamPingMs'] for row in valid if row['steamPingMs'] >= 0]
    queue = [row['steamQueueUsec'] / 1000 for row in valid if row['steamQueueUsec'] >= 0]
    return dict(samples=len(parsed), unavailableSdkSamples=len(parsed) - len(valid),
                unavailablePingSamples=len(parsed) - len(ping),
                unavailableQueueSamples=len(parsed) - len(queue),
                sdkRttMs=distribution(ping), sdkWorstLaneQueueEstimateMs=distribution(queue),
                pendingReliableBytes=distribution([row['pendingReliable'] for row in valid]),
                sentUnackedBytes=distribution([row['sentUnacked'] for row in valid]),
                ipcBacklogBytes=distribution([row['ipcBacklogBytes'] for row in parsed]))


def analyze(root):
    relay = read_json(root / 'relay-run.json')
    require(relay.get('status') == 'PASS' and relay.get('realGameOverSteamVerified') is True,
            'transport timing requires a passed real-game relay')
    require(relay.get('samePhysicalPc') is True and relay.get('preservePolicy') is True,
            'unsupported transport timing scope')
    result = dict(relayRoot=str(root.resolve()), roles={}, limits=[
        'Same-physical-PC Steam480 helper transport, not native311690 or WAN validation.',
        'SDK RTT is not game heartbeat RTT, input latency, or source-to-render delay.',
        'Queue time is the SDK worst reported lane estimate, not a measured packet residence time.',
        'Unavailable SDK samples are counted separately; valid integer RTT zero is retained.',
        'IPC backlog is bytes, not a duration; samples cover the complete helper lifetime.'])
    for role in ('A', 'B'):
        path = root / role / 'timing.tsv'
        with path.open(encoding='utf-8-sig', newline='') as stream:
            result['roles'][role] = dict(timing=timing_summary(csv.DictReader(stream, delimiter='\t')),
                                        captureSha256=file_hash(path))
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('relay_root', type=Path)
    parser.add_argument('--out', required=True, type=Path)
    args = parser.parse_args()
    report = analyze(args.relay_root)
    with args.out.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps(report, indent=2))
