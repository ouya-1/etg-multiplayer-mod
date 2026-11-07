"""Compare recorded Baby Dragun poses; reports observations, never issue acceptance."""
import argparse
import collections
import json
import math
import pathlib
import re
import statistics
import urllib.parse

parser = argparse.ArgumentParser()
parser.add_argument('--run', required=True)
parser.add_argument('--out', required=True)
args = parser.parse_args()
root = pathlib.Path(args.run)
roles = {}
errors = []

for role in ('A', 'B'):
    path = root / role / 'realplay.log'
    rows, absent, stages = [], [], []
    if not path.is_file():
        errors.append(f'{role}: missing {path.name}')
    else:
        for line_number, line in enumerate(path.open(encoding='utf-8-sig', errors='replace'), 1):
            if 'BOSS-FIXTURE ADVDRAGUN-HOST ' in line:
                stages.append({'line': line_number, 'text': line.strip()})
            if 'BABY613-SAMPLE ' not in line and 'BABY613-ABSENT ' not in line:
                continue
            tokens = re.findall(r'(\w+)=([^\s]+)', line)
            meta = {k: v for k, v in tokens if k not in ('part', 'tx', 'missingPart')}
            try:
                if meta['role'] != role:
                    raise ValueError('role mismatch')
                meta = {k: (v if k == 'role' else int(v)) for k, v in meta.items()}
                meta['line'] = line_number
                if 'BABY613-ABSENT ' in line:
                    absent.append(meta)
                    continue
                parts, tx = {}, {}
                for kind, value in tokens:
                    if kind not in ('part', 'tx'):
                        continue
                    cells = value.split(',')
                    expected = 18 if kind == 'part' else 10
                    if len(cells) != expected:
                        raise ValueError(f'{kind} has {len(cells)} columns, expected {expected}')
                    numeric_end = 15 if kind == 'part' else 10
                    parsed = [float(v) for v in cells[:numeric_end]]
                    if not all(math.isfinite(v) for v in parsed):
                        raise ValueError('nonfinite numeric field')
                    parsed += [urllib.parse.unquote(v) for v in cells[numeric_end:]]
                    table = parts if kind == 'part' else tx
                    index = int(parsed[0])
                    if index in table:
                        raise ValueError('duplicate part index')
                    table[index] = parsed
                if len(parts) != meta['count'] or (role == 'A' and len(tx) != meta['count']):
                    raise ValueError('missing declared part')
                meta['parts'], meta['tx'] = parts, tx
                rows.append(meta)
            except (ValueError, KeyError) as error:
                errors.append(f'{role}:{line_number}: {error}')
    grouped = collections.defaultdict(list)
    for row in rows:
        grouped[(row['instance'], row['companion'], row['owner'], row['seq'])].append(row)
    intervals = [b['tick'] - a['tick'] for a, b in zip(rows, rows[1:])
                 if b['tick'] > a['tick']]
    missing_material = collections.Counter()
    for row in rows:
        for part in row['parts'].values():
            for field, value in zip(('shader', 'texture', 'materialName'), part[15:18]):
                if value == 'MISSING':
                    missing_material[field] += 1
    if missing_material:
        errors.append(f'{role}: MISSING material fields {dict(missing_material)}')
    roles[role] = {'rows': rows, 'grouped': grouped, 'absent': absent, 'stages': stages,
                   'missing_material': dict(missing_material), 'intervals': intervals, 'path': str(path)}

pairs = []
fields = ('x', 'y', 'z', 'angle', 'scaleX', 'scaleY', 'height')
max_delta = dict.fromkeys(fields, 0.0)
max_native_delta = dict.fromkeys(fields, 0.0)
exact_differences = collections.Counter()
native_exact_differences = collections.Counter()
material_differences = []
native_examples = []
common = sorted(set(roles['A']['grouped']) & set(roles['B']['grouped']))
for identity in common:
    a, b = min(((a, b) for a in roles['A']['grouped'][identity]
               for b in roles['B']['grouped'][identity]),
              key=lambda pair: abs(pair[1]['tick'] - pair[0]['tick']))
    deltas = dict.fromkeys(fields, 0.0)
    native_deltas = dict.fromkeys(fields, 0.0)
    if a['rootActive'] != b['rootActive']:
        native_exact_differences['rootActive'] += 1
    if set(a['tx']) != set(b['parts']):
        errors.append(f'{identity}: part set differs')
        continue
    for index in sorted(a['tx']):
        sent, drawn, native = a['tx'][index], b['parts'][index], a['parts'][index]
        if sent[1] != drawn[1]:
            exact_differences['spriteId'] += 1
        if sent[9] != drawn[9]:
            exact_differences['visibleFlipFlags'] += 1
        for field, offset in (('spriteId', 1), ('visibleFlipFlags', 9)):
            if native[offset] != drawn[offset]:
                native_exact_differences[field] += 1
        for field, offset in zip(fields, range(2, 9)):
            delta = abs(sent[offset] - drawn[offset])
            native_delta = abs(native[offset] - drawn[offset])
            if field == 'angle':
                delta = abs((sent[offset] - drawn[offset] + 180.0) % 360.0 - 180.0)
                native_delta = abs((native[offset] - drawn[offset] + 180.0) % 360.0 - 180.0)
            deltas[field] = max(deltas[field], delta)
            max_delta[field] = max(max_delta[field], delta)
            native_deltas[field] = max(native_deltas[field], native_delta)
            max_native_delta[field] = max(max_native_delta[field], native_delta)
        if native[2:9] != drawn[2:9] and len(native_examples) < 5:
            native_examples.append({'identity': identity, 'part': index, 'lineA': a['line'], 'lineB': b['line'],
                                    'deltaTick_ms': b['tick'] - a['tick'], 'source': native[2:9],
                                    'cached': sent[2:9], 'client': drawn[2:9]})
        # Actual source material/RGBA vs actual client, not the transmitted pose.
        for field, offset in (('layer', 10), ('r', 11), ('g', 12), ('b', 13), ('a', 14),
                              ('shader', 15), ('texture', 16), ('materialName', 17)):
            if native[offset] != drawn[offset]:
                exact_differences[field] += 1
                if len(material_differences) < 30:
                    material_differences.append({'identity': identity, 'part': index, 'field': field,
                                                 'source': native[offset], 'client': drawn[offset]})
    pairs.append({'instance': identity[0], 'companion': identity[1], 'owner': identity[2],
                  'seqA': a['seq'], 'seqB': b['seq'], 'deltaSeq': b['seq'] - a['seq'],
                  'tickA': a['tick'], 'tickB': b['tick'], 'deltaTick_ms': b['tick'] - a['tick'],
                  'frameA': a['frame'], 'frameB': b['frame'], 'lineA': a['line'], 'lineB': b['line'],
                  'count': a['count'], 'rootActiveA': a['rootActive'], 'rootActiveB': b['rootActive'],
                  'oldProxyB': b['oldProxy'], 'maxPoseDelta': deltas,
                  'maxNativeObservationDelta': native_deltas})

summary = {
    'scope': 'raw observations only; no automatic product/issue acceptance; no WINDOW used',
    'poseSemantics': 'maxPoseDelta: A cached native snapshot vs B drawn; maxNativeObservationDelta: A actual vs B actual at their observation times, not same tick',
    'roles': {role: {'log': value['path'], 'samples': len(value['rows']),
                     'sequences': len(value['grouped']), 'absent': value['absent'],
                     'stages': value['stages'], 'missingMaterialFields': value['missing_material'],
                     'interval_ms': {'median': statistics.median(value['intervals']) if value['intervals'] else None,
                                     'min': min(value['intervals'], default=None),
                                     'max': max(value['intervals'], default=None)}}
              for role, value in roles.items()},
    'strictPairs': len(pairs), 'maxPoseDelta': max_delta if pairs else None,
    'maxNativeObservationDelta': max_native_delta if pairs else None,
    'nativeObservationExactDifferences': dict(native_exact_differences),
    'nativeObservationExamples': native_examples,
    'exactDifferences': dict(exact_differences), 'materialDifferenceExamples': material_differences,
    'errors': errors, 'pairs': pairs,
}
pathlib.Path(args.out).write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps({k: v for k, v in summary.items() if k != 'pairs'}, ensure_ascii=False, indent=2))
raise SystemExit(0 if pairs and not errors else 2)
