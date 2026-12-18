"""#368 native evidence analyzer: pairs the host's [enemy-vfx] tx records with the client's
replay records and tallies frame-event VFX on both ends, per GUID and per roster item.

usage: python -I tools/enemy_vfx_analyze.py <host-lines> <client-lines> <inventory.json> <out-prefix> [roster-lines]
<host-lines>/<client-lines> are the [enemy-vfx] lines of each end's etgm_logs (ETGM_ENEMY_VFX_TRACE=1);
<inventory.json> is etg-test-lab/fixtures/enemy-roster/vfx-inventory-368.json; [roster-lines] are the ROSTER lines of
the host's realplay.log. Only reads those files; writes <out-prefix>.json and <out-prefix>.md.

The host forwards frame-event VFX too (tx src=f) and the client yields its own frame events on the replicas
the host covers (frame side=C suppressed=1). A client frame line without suppressed=1 means the client still
called the native PlayVfx/StopVfx itself.
"""
import io
import json
import re
import statistics
import sys
from collections import Counter, defaultdict

LINE = re.compile(r'\[enemy-vfx\] (\S+)(.*)$')
PAIR = re.compile(r'(\w+)=(\S+)')


def parse(path):
    events = []
    with io.open(path, encoding='utf-8', errors='replace') as handle:
        for raw in handle:
            m = LINE.search(raw)
            if not m:
                continue
            fields = dict(PAIR.findall(m.group(2)))
            fields['_type'] = m.group(1)
            fields['_raw'] = raw.rstrip('\n')
            events.append(fields)
    return events


def vec(text):
    if not text:
        return None
    try:
        x, y = text.split(',')
        return float(x), float(y)
    except ValueError:
        return None


def pct(values, q):
    if not values:
        return None
    ordered = sorted(values)
    index = min(len(ordered) - 1, max(0, int(round(q * (len(ordered) - 1)))))
    return ordered[index]


def label_name(label):
    return label.split(':', 1)[1]


def main():
    host_path, client_path, inv_path, out_prefix = sys.argv[1:5]
    roster_status = {}
    if len(sys.argv) > 5:
        for raw in io.open(sys.argv[5], encoding='utf-8', errors='replace'):
            m = re.search(r'ROSTER-(SPAWN|MISS|KILL) idx=(\d+) guid=(\S+)(.*)$', raw)
            if not m:
                continue
            entry = roster_status.setdefault(m.group(3), {'spawned': 0, 'missing': 0, 'dead': None})
            if m.group(1) == 'SPAWN':
                entry['spawned'] += 1
            elif m.group(1) == 'MISS':
                entry['missing'] += 1
            else:
                d = re.search(r'dead=(\d)', m.group(4))
                entry['dead'] = d.group(1) if d else None
    host = parse(host_path)
    client = parse(client_path)
    inventory = json.load(io.open(inv_path, encoding='utf-8'))

    tx = [e for e in host if e['_type'] == 'tx']
    replays = [e for e in client if e['_type'] == 'replay']
    drops = [e for e in client if e['_type'] == 'drop']
    host_frames = [e for e in host if e['_type'] == 'frame']
    client_frames = [e for e in client if e['_type'] == 'frame']
    client_suppressed = [e for e in client_frames if e.get('suppressed') == '1']
    client_native = [e for e in client_frames if e.get('suppressed') != '1']
    skips = [e for e in host if e['_type'] == 'skip']
    summaries = {'host': [e['_raw'] for e in host if e['_type'] == 'host'][-1:],
                 'client': [e['_raw'] for e in client if e['_type'] == 'client'][-1:],
                 'hostHooks': [e['_raw'] for e in host if e['_type'] == 'hooks'][-1:],
                 'clientHooks': [e['_raw'] for e in client if e['_type'] == 'hooks'][-1:],
                 'captureFailed': [e['_raw'] for e in host + client if e['_type'] == 'capture'][:3]}

    def key(e):
        name = e.get('name', '-') if e.get('kind') != 'kill' else '-'
        return (e.get('id'), e.get('kind'), name, e.get('ms'))

    pool = defaultdict(list)
    for r in replays:
        pool[key(r)].append(r)
    drop_pool = defaultdict(list)
    for d in drops:
        drop_pool[(d.get('id'), d.get('kind'), d.get('ms'))].append(d)

    per_guid = defaultdict(lambda: {'tx': Counter(), 'txFrame': Counter(), 'txDying': Counter(),
                                    'paired': Counter(), 'missing': Counter(),
                                    'missingReasons': Counter(), 'lat': [], 'dRel': [],
                                    'liveHost': [], 'liveClient': [], 'names': set(),
                                    'hostFrames': Counter(), 'clientSuppressed': Counter(),
                                    'clientNative': Counter(), 'skips': Counter(), 'examples': []})
    for t in tx:
        g = per_guid[t.get('guid')]
        label = t.get('kind') + ':' + t.get('name', '-')
        g['tx'][label] += 1
        if t.get('src') == 'f':
            g['txFrame'][label] += 1
        if t.get('dying') == '1':
            g['txDying'][label] += 1
        g['names'].add(t.get('name', '-'))
        bucket = pool.get(key(t))
        if bucket:
            r = bucket.pop(0)
            g['paired'][label] += 1
            try:
                g['lat'].append(int(r.get('lat')))
            except (TypeError, ValueError):
                pass
            hr, cr = vec(t.get('rel')), vec(r.get('rel'))
            if hr and cr:
                g['dRel'].append(((hr[0] - cr[0]) ** 2 + (hr[1] - cr[1]) ** 2) ** 0.5)
            if t.get('live') is not None and r.get('live') is not None:
                g['liveHost'].append(int(t['live']))
                g['liveClient'].append(int(r['live']))
            if len(g['examples']) < 2:
                g['examples'].append({'host': t['_raw'][-240:], 'client': r['_raw'][-240:]})
        else:
            g['missing'][label] += 1
            d = drop_pool.get((t.get('id'), t.get('kind'), t.get('ms')))
            g['missingReasons'][d[0].get('reason') if d else 'no-client-line'] += 1
    unexpected = sum(len(v) for v in pool.values())
    for f in host_frames:
        per_guid[f.get('guid')]['hostFrames'][f.get('kind') + ':' + f.get('name', '-')] += 1
    for f in client_suppressed:
        per_guid[f.get('guid')]['clientSuppressed'][f.get('kind') + ':' + f.get('name', '-')] += 1
    for f in client_native:
        per_guid[f.get('guid')]['clientNative'][f.get('kind') + ':' + f.get('name', '-')] += 1
    for s in skips:
        if s.get('guid'):
            per_guid[s.get('guid')]['skips'][s.get('reason') + ':' + s.get('kind', '-') + ':' + s.get('name', '-')
                                             + ':' + s.get('src', '-')] += 1

    rows = []
    for guid, g in sorted(per_guid.items(), key=lambda kv: (-(sum(kv[1]['tx'].values()) + sum(kv[1]['hostFrames'].values())), kv[0] or '')):
        inv = inventory.get(guid, {})
        rows.append({
            'guid': guid, 'name': inv.get('name'), 'issue': inv.get('issue'),
            'tx': dict(g['tx']), 'txFrame': dict(g['txFrame']), 'txDying': dict(g['txDying']),
            'paired': dict(g['paired']), 'missing': dict(g['missing']),
            'missingReasons': dict(g['missingReasons']),
            'latMedian': statistics.median(g['lat']) if g['lat'] else None,
            'latP95': pct(g['lat'], 0.95), 'latMax': max(g['lat']) if g['lat'] else None,
            'dRelMedian': round(statistics.median(g['dRel']), 3) if g['dRel'] else None,
            'dRelMax': round(max(g['dRel']), 3) if g['dRel'] else None,
            'dRelSamples': len(g['dRel']),
            'liveMismatch': sum(1 for a, b in zip(g['liveHost'], g['liveClient']) if a != b),
            'livePairs': len(g['liveHost']),
            'hostFrames': dict(g['hostFrames']), 'clientSuppressed': dict(g['clientSuppressed']),
            'clientNative': dict(g['clientNative']),
            'skips': dict(g['skips']), 'examples': g['examples']})

    # Roster coverage: one line per inventory name, judged only from what the logs show.
    coverage = defaultdict(list)
    for guid, inv in inventory.items():
        g = per_guid.get(guid)
        names = sorted(set(v['name'] for a in inv['animators'] for v in a['vfx'])
                       | set(s for a in inv['animators'] for s in a['shakes']))
        spawn = roster_status.get(guid)
        for name in names or ['(none)']:
            if g is None or name == '(none)':
                verdict = 'NO_NAMED_VFX' if name == '(none)' else 'UNOBSERVED'
                if verdict == 'UNOBSERVED' and roster_status and (spawn is None or spawn['spawned'] == 0):
                    verdict = 'NOT_SPAWNED'
                coverage[inv['issue']].append({'guid': guid, 'enemy': inv['name'], 'name': name, 'verdict': verdict,
                                               'roster': spawn})
                continue

            def count(counter):
                return sum(c for label, c in counter.items() if label_name(label) == name)
            tx_n, tx_f, tx_d = count(g['tx']), count(g['txFrame']), count(g['txDying'])
            paired_n = count(g['paired'])
            hf, cs, cn = count(g['hostFrames']), count(g['clientSuppressed']), count(g['clientNative'])
            if tx_n == 0 and hf == 0:
                verdict = 'UNOBSERVED' if (spawn is None or spawn['spawned'] > 0 or not roster_status) else 'NOT_SPAWNED'
            elif tx_n > 0 and paired_n < tx_n:
                verdict = 'CHANNEL_MISSING'
            elif cn > 0:
                verdict = 'CLIENT_LOCAL'
            elif hf > tx_f:
                verdict = 'FRAME_UNFORWARDED'
            else:
                sources = []
                if tx_n - tx_f > 0:
                    sources.append('behaviour')
                if tx_f > 0:
                    sources.append('frame')
                if tx_d > 0:
                    sources.append('dying')
                verdict = 'CHANNEL_PAIRED(' + '+'.join(sources) + ')'
            coverage[inv['issue']].append({'guid': guid, 'enemy': inv['name'], 'name': name, 'verdict': verdict,
                                           'tx': tx_n, 'txFrame': tx_f, 'txDying': tx_d, 'paired': paired_n,
                                           'hostFrames': hf, 'clientSuppressed': cs, 'clientNative': cn})

    all_lat = [x for g in per_guid.values() for x in g['lat']]
    skip_reasons = Counter((s.get('reason'), s.get('src', '-')) for s in skips)
    verdicts = Counter(i['verdict'].split('(')[0] for items in coverage.values() for i in items)
    result = {
        'hostLog': host_path, 'clientLog': client_path,
        'counts': {'tx': len(tx), 'txFrame': sum(1 for t in tx if t.get('src') == 'f'),
                   'txDying': sum(1 for t in tx if t.get('dying') == '1'),
                   'txChain': sum(1 for t in tx if t.get('chain') not in (None, '0')),
                   'replays': len(replays), 'replaysDying': sum(1 for r in replays if r.get('dying') == '1'),
                   'drops': len(drops), 'dropReasons': dict(Counter(d.get('reason') for d in drops)),
                   'unexpectedReplays': unexpected,
                   'paired': sum(sum(g['paired'].values()) for g in per_guid.values()),
                   'hostFrames': len(host_frames), 'clientSuppressed': len(client_suppressed),
                   'clientNative': len(client_native), 'skips': len(skips),
                   'skipReasons': {'%s/%s' % k: v for k, v in sorted(skip_reasons.items())}},
        'latency': {'median': statistics.median(all_lat) if all_lat else None, 'p95': pct(all_lat, 0.95),
                    'max': max(all_lat) if all_lat else None, 'n': len(all_lat)},
        'verdicts': dict(verdicts),
        'summaries': summaries, 'guids': rows,
        'coverage': {str(k): v for k, v in sorted(coverage.items())}}
    io.open(out_prefix + '.json', 'w', encoding='utf-8').write(json.dumps(result, ensure_ascii=False, indent=1))

    md = ['# #368 enemy VFX native pairing', '',
          'counts: ' + json.dumps(result['counts']), 'latency(ms, same-machine TickCount): ' + json.dumps(result['latency']),
          'verdicts: ' + json.dumps(result['verdicts']), '']
    for label, lines in summaries.items():
        for line in lines:
            md.append('- ' + label + ': `' + line[-320:] + '`')
    md += ['', '| guid | enemy | issue | tx (frame/dying) | paired | missing | lat med/p95/max | dRel med/max (n) | live≠ | host frames | client yielded | client native |',
           '|---|---|---|---|---|---|---|---|---|---|---|---|']
    for r in rows:
        md.append('| %s | %s | %s | %s (%d/%d) | %s | %s | %s/%s/%s | %s/%s (%d) | %d/%d | %s | %s | %s |' % (
            (r['guid'] or '-')[:8], r['name'] or '-', r['issue'] or '-', json.dumps(r['tx']),
            sum(r['txFrame'].values()), sum(r['txDying'].values()), sum(r['paired'].values()),
            json.dumps(r['missingReasons']) if r['missing'] else 0,
            r['latMedian'], r['latP95'], r['latMax'], r['dRelMedian'], r['dRelMax'], r['dRelSamples'],
            r['liveMismatch'], r['livePairs'], json.dumps(r['hostFrames']), json.dumps(r['clientSuppressed']),
            json.dumps(r['clientNative'])))
    md += ['', '## roster coverage', '']
    for issue, items in sorted(coverage.items()):
        md.append('- #%s: ' % issue + '; '.join('%s/%s=%s' % (i['enemy'], i['name'], i['verdict']) for i in items))
    io.open(out_prefix + '.md', 'w', encoding='utf-8').write('\n'.join(md) + '\n')
    print(json.dumps(result['counts']), json.dumps(result['latency']), json.dumps(result['verdicts']))


if __name__ == '__main__':
    main()
