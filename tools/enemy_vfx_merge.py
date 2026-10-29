"""Merges the roster coverage of several enemy_vfx_analyze.py results (same candidate) into one verdict per
inventory item, keeping the strongest verdict seen in any run (CHANNEL_PAIRED > CHANNEL_MISSING/CLIENT_LOCAL/
FRAME_UNFORWARDED > UNOBSERVED > NOT_SPAWNED/NO_NAMED_VFX) and the run it came from.

usage: python -I tools/enemy_vfx_merge.py <run1.json> [<run2.json> ...] <out.json>
"""
import io
import json
import sys

runs = sys.argv[1:-1]
out = sys.argv[-1]
rank = {'CHANNEL_PAIRED': 3, 'CHANNEL_MISSING': 2, 'CLIENT_LOCAL': 2, 'FRAME_UNFORWARDED': 2, 'UNOBSERVED': 1,
        'NOT_SPAWNED': 0, 'NO_NAMED_VFX': 0}
merged = {}
for run in runs:
    cov = json.load(io.open(run, encoding='utf-8'))['coverage']
    for issue, items in cov.items():
        for i in items:
            key = (int(issue), i['enemy'], i['name'])
            base = i['verdict'].split('(')[0]
            prev = merged.get(key)
            if prev is None or rank[base] > rank[prev['base']]:
                merged[key] = {'base': base, 'verdict': i['verdict'], 'run': run.split('-pairs')[0], 'item': i}
rows = []
for (issue, enemy, name), v in sorted(merged.items()):
    rows.append({'issue': issue, 'enemy': enemy, 'name': name, 'verdict': v['verdict'], 'run': v['run'],
                 'tx': v['item'].get('tx'), 'paired': v['item'].get('paired'), 'txFrame': v['item'].get('txFrame'),
                 'hostFrames': v['item'].get('hostFrames'), 'clientSuppressed': v['item'].get('clientSuppressed'),
                 'clientNative': v['item'].get('clientNative')})
io.open(out, 'w', encoding='utf-8').write(json.dumps(rows, ensure_ascii=False, indent=1))
from collections import Counter
print(Counter(r['verdict'].split('(')[0] for r in rows))
for r in rows:
    if not r['verdict'].startswith('CHANNEL_PAIRED'):
        print(r['issue'], r['enemy'], r['name'], r['verdict'])
