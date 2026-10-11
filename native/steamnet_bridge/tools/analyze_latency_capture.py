"""Offline capture evidence, not a latency improvement or live acceptance gate."""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path
import struct

from inspect_game_relay_frames import frames, summarize
from verify_pair_results import require


def generation_summary(path, source, incoming):
    # Validate the preflight and envelope before interpreting any captured bytes.
    wire = summarize(path, source, incoming)
    groups = {}
    for index, data in enumerate(frames(path)):
        if index < (6 if incoming else 5):
            continue
        inner = data[36:] if data[4] == 15 else data
        if inner[4] != 0xAE:
            continue
        require(len(inner) >= 56, 'short generation header')
        floor, epoch, total, offset = struct.unpack_from('<iIii', inner, 8)
        require(0 < floor <= 65535 and epoch != 0 and 0 < total <= 1 << 20,
                'invalid generation identity or size')
        require(0 <= offset < total and offset % 1100 == 0
                and len(inner) == 56 + min(1100, total - offset), 'invalid generation chunk')
        # Include the session identity and origin binding; equal floor numbers in
        # different sessions must never collapse into one snapshot.
        scope = data[8:32].hex() if data[4] == 15 else 'bare'
        key = (scope, floor, epoch, total, inner[24:56].hex())
        group = groups.setdefault(key, dict(parts={}, packets=0, wireBytes=0,
                                            duplicateWireBytes=0, firstPacket=index,
                                            lastPacket=index, firstCompletePacket=None))
        group['packets'] += 1
        group['wireBytes'] += len(data)
        group['lastPacket'] = index
        if offset in group['parts']:
            require(group['parts'][offset] == inner[56:], 'conflicting duplicate generation chunk')
            group['duplicateWireBytes'] += len(data)
        else:
            group['parts'][offset] = inner[56:]
        if len(group['parts']) == math.ceil(total / 1100) and group['firstCompletePacket'] is None:
            payload = b''.join(group['parts'][n] for n in sorted(group['parts']))
            require(hashlib.sha256(payload).hexdigest() == key[4], 'generation digest mismatch')
            group['firstCompletePacket'] = index
    result = []
    for key, group in groups.items():
        parts = group.pop('parts')
        result.append(dict(floor=key[1], epoch=key[2], totalBytes=key[3],
                           digest=key[4], uniqueChunks=len(parts),
                           expectedChunks=math.ceil(key[3] / 1100),
                           duplicatePackets=group['packets'] - len(parts),
                           completeDigestVerified=group['firstCompletePacket'] is not None,
                           **group))
    return dict(captureSha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                gamePackets=wire['gamePackets'], gameBytes=wire['gameBytes'], snapshots=result)


def distribution(values):
    values = sorted(values)
    if not values:
        return dict(count=0)
    def percentile(q):
        return values[max(0, math.ceil(len(values) * q) - 1)]
    return dict(count=len(values), p50=percentile(.5), p95=percentile(.95),
                p99=percentile(.99), maximum=values[-1],
                over50=sum(x > 50 for x in values), over100=sum(x > 100 for x in values))


def frame_summary(path):
    groups = {'startupFrames': [], 'loadingFlagTrue': [], 'otherNotProvenCombat': []}
    with path.open(encoding='utf-8-sig', newline='') as stream:
        for row in csv.DictReader(stream, delimiter='\t'):
            delta = float(row['deltaMs'])
            require(math.isfinite(delta) and delta >= 0, 'invalid frame delta')
            require(row['loading'] in ('True', 'False'), 'invalid loading flag')
            key = ('startupFrames' if int(row['frame']) <= 10 else
                   'loadingFlagTrue' if row['loading'] == 'True' else 'otherNotProvenCombat')
            groups[key].append(delta)
    return {key: distribution(values) for key, values in groups.items()}


def analyze(root, game_root):
    result = dict(scope='offline capture analysis; packet indices are not timestamps; '
                  'loading=False is not proof of combat; no cross-process clock subtraction',
                  relayRoot=str(root.resolve()), gameRoot=str(game_root.resolve()), roles={})
    for index, role in enumerate(('A', 'B')):
        result['roles'][role] = dict(
            input=generation_summary(root / role / 'input.frames', index, True),
            output=generation_summary(root / role / 'output.frames', 1 - index, False),
            frames=frame_summary(game_root / role / 'frame-times.tsv'))
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('relay_root', type=Path)
    parser.add_argument('game_root', type=Path)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    report = analyze(args.relay_root, args.game_root)
    # Never replace previous evidence, including a previous failed analysis.
    with args.output.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps(report, indent=2))
