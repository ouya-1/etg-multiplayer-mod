"""Read-only audit of captured game datagrams; never starts Steam or fabricates runtime evidence."""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import struct
from verify_pair_results import read_json, require


def frames(path):
    require(path.stat().st_size <= 256 * 1024 * 1024, 'IPC capture exceeds cap')
    with path.open('rb') as stream:
        while header := stream.read(4):
            require(len(header) == 4, 'truncated frame header')
            size, = struct.unpack('<i', header)
            require(0 < size <= 65507, 'invalid frame size')
            data = stream.read(size)
            require(len(data) == size, 'truncated frame body')
            yield data


def summarize(path, source, incoming=False):
    raw = hashlib.sha256()
    game_hash = hashlib.sha256()
    types, floors = Counter(), Counter()
    count = game_count = game_bytes = 0
    skip = 6 if incoming else 5
    sizes = [1, 1199, 1200, 4096, 65507]
    for data in frames(path):
        raw.update(data)
        if count < 5:
            size = sizes[count]
            require(data == bytes((i + source * 31) % 256 for i in range(size)), 'wrong preflight prefix')
        elif incoming and count == 5:
            require(data == b'NEGATIVE-CONTROL', 'missing preflight pause probe')
        else:
            require(8 <= len(data) <= 1200 and data[:4] == b'ETGM', 'not a genuine game-wire-shaped datagram')
            kind = data[4]
            if kind == 15:
                require(len(data) >= 44 and data[36:40] == b'ETGM'
                        and struct.unpack_from('<H', data, 32)[0] == len(data) - 36, 'bad game envelope')
                floors[str(struct.unpack_from('<H', data, 6)[0])] += 1
                kind = data[40]
            types[f'0x{kind:02x}'] += 1
            game_count += 1
            game_bytes += len(data)
            game_hash.update(struct.pack('<i', len(data)) + data)
        count += 1
    require(count > skip, 'only preflight traffic, no game data')
    return dict(totalPackets=count, streamSha256=raw.hexdigest(), gamePackets=game_count, gameBytes=game_bytes,
                framedGameSha256=game_hash.hexdigest(), messageTypes=dict(sorted(types.items())), envelopeFloors=dict(floors))


def inspect(root):
    root = Path(root)
    run = read_json(root / 'relay-run.json')
    require(run.get('status') == 'PASS' and run.get('realGameOverSteamVerified') is True,
            'complete live-game run must pass before this supplemental audit')
    result = {'scope': 'captured actual game payloads; excludes five preflight deliveries per direction', 'directions': []}
    for k, role in enumerate(['A', 'B']):
        other = ['B', 'A'][k]
        sender = read_json(root / role / 'result.json')
        receiver = read_json(root / other / 'result.json')
        sent = summarize(root / role / 'input.frames', k, incoming=True)
        landed = summarize(root / other / 'output.frames', k)
        require(sent['totalPackets'] == sender['inputCount'] and landed['totalPackets'] == sender['sent'] == receiver['received'],
                'capture/helper datagram ledger mismatch')
        require(landed['streamSha256'] == sender['sentSha256'] == receiver['receivedSha256'], 'capture/helper stream hash mismatch')
        # The paused sender discards input, so the far side must be an exact ordered subsequence.
        source = iter(frames(root / role / 'input.frames'))
        dropped = 0
        for received in frames(root / other / 'output.frames'):
            for attempted in source:
                if attempted == received:
                    break
                dropped += 1
            else:
                raise ValueError('delivered datagram absent or reordered relative to game input')
        dropped += sum(1 for _ in source)
        require(dropped == sender['pausedDrops'], 'unaccounted datagram loss outside pause gates')
        guard = read_json(Path(run['gameEvidence']) / role / 'relay-guard.json')
        require(guard['sentAttempts'] == sent['gamePackets'], 'actual game send attempts differ from captured input')
        result['directions'].append(dict(source=role, destination=other, input=sent, delivered=landed,
                                         pausedGameDrops=dropped - 1, exactOrderedPayloadMatch=True))
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('relay_root')
    args = parser.parse_args()
    print(json.dumps(inspect(args.relay_root), indent=2))
