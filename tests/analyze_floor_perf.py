"""#367: per-floor GC / frame-time / live-heap summary of a native floor-progression run.

Reads <native>/<role>/frame-times.tsv (seconds, deltaMs, loading, gc0, heapBytes) and player.log /
realplay.log of each role, prints one JSON object. Floors are the non-loading segments between
loading frames; segments shorter than 20 s (the arrival tail of the last floor) are dropped.
The post-GC heap minimum per minute approximates the live set; the GC frame duration is the
frame in which gc0 advanced. No product state is read; the numbers only describe this run.
Usage: python -I analyze_floor_perf.py <native-dir> [<native-dir> ...]
"""
import csv
import json
import re
import sys
from pathlib import Path


def pct(xs, p):
    xs = sorted(xs)
    if not xs:
        return None
    return xs[min(len(xs) - 1, max(0, int(round(p / 100.0 * (len(xs) - 1)))))]


def role_summary(role_dir):
    rows = list(csv.DictReader(open(role_dir / 'frame-times.tsv', encoding='utf-8'), delimiter='\t'))
    floors, cur, loading = [], None, True
    live, gc_frames = {}, {}
    prev_gc = None
    for r in rows:
        t, dms, gc, heap = float(r['seconds']), float(r['deltaMs']), int(r['gc0']), int(r['heapBytes'])
        if r['loading'] == 'True':
            loading = True
            prev_gc = gc
            continue
        if prev_gc is not None and gc != prev_gc:
            minute = int(t // 60)
            live[minute] = min(live.get(minute, heap), heap)
            gc_frames.setdefault(int(t // 120) * 2, []).append(dms)
        prev_gc = gc
        if loading:
            cur = {'t0': t, 'gc0': gc, 'frames': [], 'heap': 0}
            floors.append(cur)
            loading = False
        cur['frames'].append(dms)
        cur['t1'], cur['gc1'], cur['heap'] = t, gc, max(cur['heap'], heap)
    segments = []
    for f in floors:
        d, dur = f['frames'][1:], f['t1'] - f['t0']
        if dur < 20 or not d:
            continue
        segments.append({'t': [round(f['t0']), round(f['t1'])], 'seconds': round(dur), 'gc': f['gc1'] - f['gc0'],
                         'gcPerMin': round((f['gc1'] - f['gc0']) / dur * 60, 1),
                         'p50': round(pct(d, 50), 1), 'p95': round(pct(d, 95), 1), 'p99': round(pct(d, 99), 1),
                         'max': round(max(d), 1), 'over50': sum(1 for x in d if x > 50),
                         'over100': sum(1 for x in d if x > 100), 'heapMaxMB': round(f['heap'] / 1048576.0)})
    log = (role_dir / 'player.log').read_text(encoding='utf-8', errors='replace')
    realplay = (role_dir / 'realplay.log').read_text(encoding='utf-8', errors='replace')
    return {
        'segments': segments,
        'liveHeapMBByMinute': {str(k): round(v / 1048576.0) for k, v in sorted(live.items())},
        'gcFrameMsBy2Min': {str(k): round(sum(v) / len(v)) for k, v in sorted(gc_frames.items())},
        'stackOverflows': log.count('StackOverflowException'),
        'reflectSeenPrune': re.findall(r'REFLECT-SEEN-PRUNE (before=\d+ pruned=\d+ kept=\d+ totalPruned=\d+)', log),
        'heapComposition': re.findall(r'HEAP-COMPOSITION (phase=\w+ floor=\d+) role=\w+ (heapMB=\d+).*?(objects=\d+).*?(renderers=\d+) (animators=\d+)', realplay),
        'progressionPass': 'PROGRESSION PASS' in realplay,
    }


def main():
    out = {}
    for arg in sys.argv[1:]:
        native = Path(arg)
        result = {}
        case = native.parent / 'case-result.json'
        if case.exists():
            c = json.loads(case.read_text(encoding='utf-8-sig'))
            result['status'] = c.get('status')
            result['productSha256'] = c.get('productSha256')
            result['runSeed'] = c.get('runSeed')
        for role in ('A', 'B'):
            if (native / role / 'frame-times.tsv').exists():
                result[role] = role_summary(native / role)
        out[str(native)] = result
    sys.stdout.reconfigure(encoding='utf-8')
    print(json.dumps(out, ensure_ascii=False, indent=1))


if __name__ == '__main__':
    main()
