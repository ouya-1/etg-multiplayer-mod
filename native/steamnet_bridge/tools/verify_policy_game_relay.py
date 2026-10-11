"""Independent capture audit for policy-preserving real-game relay runs."""
from collections import Counter
import csv
import hashlib
from pathlib import Path
from inspect_game_relay_frames import frames, summarize
from verify_pair_results import read_json, require


def ledger(path, action):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        rows = list(csv.DictReader(stream, delimiter='\t'))
    require(len(rows) <= 500000, 'policy ledger cap')
    for row in rows:
        require(row['action'] in ['sent', 'received', 'dropped'] and row['lane'] in ['0', '1', '2', '3']
                and row['delivery'] in ['Reliable', 'ReliableNoNagle', 'UnreliableNoDelay'], 'invalid policy ledger row')
        require(len(row['sha256']) == 64 and 8 <= int(row['length']) <= 1200, 'invalid game record')
        int(row['sha256'], 16)
        require(row['action'] != 'dropped' or row['delivery'] == 'UnreliableNoDelay', 'reliable drop in ledger')
    return [(int(r['lane']), r['delivery'], int(r['length']), r['sha256']) for r in rows if r['action'] == action]


def verify(root, endpoints):
    root = Path(root)
    result = []
    for k, role in enumerate(['A', 'B']):
        other = ['B', 'A'][k]
        own, remote = endpoints[k], endpoints[1-k]
        p, q = own['policyTransport'], remote['policyTransport']
        require(p['drained'] is True and all(p['finSent']) and all(p['finReceived']) and p['ackSent'] and p['ackReceived'],
                'missing Steam per-lane drain proof')
        for sent_key, received_key in [('reliableSent', 'reliableReceived'), ('sentBytes', 'receivedBytes'), ('sentSha256', 'receivedSha256')]:
            require(len(p[sent_key]) == 4 and p[sent_key] == q[received_key], 'reliable lane count/bytes/hash mismatch')
        sent = ledger(root / role / 'policy-ledger.tsv', 'sent')
        received = ledger(root / other / 'policy-ledger.tsv', 'received')
        dropped = ledger(root / role / 'policy-ledger.tsv', 'dropped')
        require(len(sent) == p['gameSent'] == own['sent'] - 5 and len(received) == q['gameReceived'] == remote['received'] - 5,
                'game ledger/helper counters disagree')
        require(len(dropped) == p['noDelayDropped'], 'SDK drop ledger disagrees')
        require(sum(r[2] for r in sent) == own['sentBytes'] - 72003
                and sum(r[2] for r in received) == remote['receivedBytes'] - 72003, 'game byte ledger disagrees')
        expected, actual = Counter(sent), Counter(received)
        require(not (actual - expected), 'peer delivered unsent/duplicated game payload')
        missing = expected - actual
        require(all(row[1] == 'UnreliableNoDelay' for row in missing), 'reliable payload disappeared')
        for lane in range(4):
            reliable_out = [row for row in sent if row[0] == lane and row[1] != 'UnreliableNoDelay']
            reliable_in = [row for row in received if row[0] == lane and row[1] != 'UnreliableNoDelay']
            require(reliable_out == reliable_in, 'reliable lane payload changed or reordered')
        captured_out = Counter((len(b), hashlib.sha256(b).hexdigest()) for i, b in enumerate(frames(root / role / 'input.frames')) if i >= 6)
        submitted = Counter((r[2], r[3]) for r in sent + dropped)
        require(not (submitted - captured_out), 'Steam ledger contains bytes absent from actual game input')
        require(sum((captured_out - submitted).values()) == own['pausedDrops'] - 1, 'unaccounted game input loss')
        captured_in = Counter((len(b), hashlib.sha256(b).hexdigest()) for i, b in enumerate(frames(root / other / 'output.frames')) if i >= 5)
        require(captured_in == Counter((r[2], r[3]) for r in received), 'received game bytes differ from Steam ledger')
        source = summarize(root / role / 'input.frames', k, incoming=True)
        landed = summarize(root / other / 'output.frames', k)
        require(any(r[1] == 'UnreliableNoDelay' for r in sent) and any(r[1] != 'UnreliableNoDelay' for r in sent),
                'real game did not exercise both delivery kinds')
        result.append(dict(source=role, destination=other, input=source, delivered=landed,
                           noDelayDropped=len(dropped), unreliableNotDelivered=sum(missing.values()),
                           usedLanes=sorted(set(r[0] for r in sent)), reliableLanePayloadsExact=True))
    return result
