#!/usr/bin/env python3
"""#242 boss-animation evidence: turn the client's 20 Hz boss-room burst into numbers.

Inputs: <dir>/index.tsv (RealPlayProbe.BossShotsTick) and the B_*.png frames it names.

Per consecutive pair the script reports
  * whether the boss rectangle changed at all (pixels that differ by more than THRESHOLD),
  * how many pixels changed inside it and in the whole frame minus the fixture's clock overlay,
and per wall-clock second
  * distinct frames (crop and whole frame) -- 20/s when the picture really animates,
  * how many of that second's pairs were completely identical.
It also names the longest run of identical consecutive crops. Nothing here decides product
acceptance; it only measures whether the boss pixels changed.
"""
import hashlib
import io
import json
import os
import sys

import numpy as np
from PIL import Image

THRESHOLD = 12
CLOCK_BOX = (780, 0, 960, 40)   # the fixture's own HH:MM:SS.mmm overlay (top-right)
HUD_BOX = (0, 430, 960, 540)    # ammo/health band at the bottom


def load_rows(directory):
    with io.open(os.path.join(directory, 'index.tsv'), encoding='utf-8') as handle:
        lines = [line.rstrip('\n') for line in handle if line.strip()]
    head = lines[0].split('\t')
    rows = []
    for line in lines[1:]:
        cells = line.split('\t')
        if len(cells) != len(head):
            continue
        rows.append(dict(zip(head, cells)))
    return rows


def numeric(row, key, default=-1.0):
    try:
        return float(row[key])
    except (KeyError, ValueError):
        return default


def row_box(row):
    x0, y0, x1, y1 = (numeric(row, 'sx'), numeric(row, 'sy'), numeric(row, 'sw'), numeric(row, 'sh'))
    if min(x0, y0, x1, y1) < 0 or x1 - x0 < 8 or y1 - y0 < 8:
        return None
    return (x0, y0, x1, y1)


def to_image_box(box, width, height, pad=8):
    """index.tsv holds WorldToScreenPoint pixels (origin bottom-left); PIL rows start at the top."""
    x0, y0, x1, y1 = box
    left = int(max(0, min(width - 1, x0 - pad)))
    right = int(max(0, min(width, x1 + pad)))
    top = int(max(0, min(height - 1, height - y1 - pad)))
    bottom = int(max(0, min(height, height - y0 + pad)))
    if right - left < 8 or bottom - top < 8:
        return None
    return (left, top, right, bottom)


def main():
    directory = sys.argv[1] if len(sys.argv) > 1 else '.'
    rows = load_rows(directory)
    frames, kept, missing = [], [], 0
    for row in rows:
        path = os.path.join(directory, row['png'])
        if not os.path.exists(path) or os.path.getsize(path) == 0:
            missing += 1
            continue
        with Image.open(path) as image:
            frames.append(np.asarray(image.convert('RGB')).astype(np.int16))
        kept.append(row)
    if not kept:
        print('no frames landed in ' + directory)
        return 1
    height, width = frames[0].shape[:2]

    labelled = [b for b in (row_box(r) for r in kept) if b is not None]
    boxes = [b for b in (row_box(r) for r in kept)]
    if not labelled:
        print('WARNING: no boss rectangle in index.tsv; the crop column falls back to the whole '
              'frame minus the clock overlay (which changes every frame, so it cannot show a freeze).')

    overlay = np.ones((height, width), bool)
    overlay[CLOCK_BOX[1]:CLOCK_BOX[3], CLOCK_BOX[0]:CLOCK_BOX[2]] = False
    overlay[HUD_BOX[1]:HUD_BOX[3], HUD_BOX[0]:HUD_BOX[2]] = False

    per_pair = []
    for i in range(len(kept) - 1):
        a, b = frames[i], frames[i + 1]
        diff = np.abs(a - b).sum(axis=2)
        changed = diff > THRESHOLD
        box = boxes[i] if boxes[i] is not None else (boxes[i + 1] if boxes[i + 1] is not None else None)
        image_box = to_image_box(box, width, height) if box is not None else None
        full_px = int((changed & overlay).sum())
        crop_px = full_px if image_box is None else int(
            changed[image_box[1]:image_box[3], image_box[0]:image_box[2]].sum())
        per_pair.append({'index': int(numeric(kept[i], 'index')),
                         'realtime': numeric(kept[i], 'realtime'),
                         'cropPixels': crop_px, 'framePixels': full_px,
                         'cropChanged': crop_px != 0,
                         'box': None if image_box is None else list(image_box)})

    # 验收口径是"每秒不同帧数"与"最长连续相同帧时长"，不是只有相邻帧有没有差异：
    # 同一秒里 A->B->A 会被算成两对 changed，但仍然只有 2 个不同画面。这里按秒把每帧
    # 裁剪区（优先用该秒第一个有效 boss box）和整帧（去掉夹具时钟/HUD）各做一次哈希。
    second_of = [int(numeric(row, 'realtime')) for row in kept]
    by_second = {}
    for i, second in enumerate(second_of):
        by_second.setdefault(second, []).append(i)
    crop_hash = [None] * len(kept)
    full_hash = [None] * len(kept)
    for second, indexes in by_second.items():
        box = None
        for i in indexes:
            if boxes[i] is not None:
                box = to_image_box(boxes[i], width, height)
                if box is not None:
                    break
        for i in indexes:
            if box is not None:
                crop = frames[i][box[1]:box[3], box[0]:box[2]]
            else:
                crop = frames[i]
            crop_hash[i] = hashlib.sha1(np.ascontiguousarray(crop).tobytes()).hexdigest()
            full_hash[i] = hashlib.sha1(np.ascontiguousarray(frames[i][overlay]).tobytes()).hexdigest()
    table = []
    for second in sorted(by_second):
        indexes = by_second[second]
        pairs = [p for p in per_pair if int(p['realtime']) == second]
        table.append({'second': second, 'frames': len(indexes), 'pairs': len(pairs),
                      'distinctCropFrames': len({crop_hash[i] for i in indexes}),
                      'distinctFullFrames': len({full_hash[i] for i in indexes}),
                      'cropChangedPairs': sum(1 for p in pairs if p['cropChanged']),
                      'meanCropPixels': round(float(np.mean([p['cropPixels'] for p in pairs])), 1) if pairs else 0.0,
                      'frameChangedPairs': sum(1 for p in pairs if p['framePixels'] > 0)})

    identical = [p for p in per_pair if p['cropPixels'] == 0]
    longest = current = 0
    longest_end = None
    for i, pair in enumerate(per_pair):
        current = current + 1 if pair['cropPixels'] == 0 else 0
        if current > longest:
            longest, longest_end = current, i
    span = 0.0
    window = None
    if longest_end is not None:
        start = per_pair[longest_end - longest + 1]['realtime']
        end = per_pair[longest_end + 1]['realtime'] if longest_end + 1 < len(per_pair) else per_pair[-1]['realtime']
        span = end - start
        window = [round(start, 2), round(end, 2)]

    states = {}
    for row in kept:
        key = ('timeScale=' + row.get('timeScale', '?') + ' braveDelta~' + row.get('braveDelta', '?')[:6]
               + ' intro=' + row.get('isBossIntro', '?') + ' anim=' + row.get('animEnabled', '?')
               + '/' + row.get('animPlaying', '?') + ' clip=' + row.get('clip', '?')
               + ' boss=' + row.get('bossName', '?') + ' sprite=' + row.get('spriteName', '?'))
        states[key] = states.get(key, 0) + 1

    report = {
        'directory': os.path.abspath(directory),
        'framesLanded': len(kept), 'framesMissing': missing,
        'window': [round(numeric(kept[0], 'realtime'), 3), round(numeric(kept[-1], 'realtime'), 3)],
        'bossBoxFirst': None if boxes[0] is None else [round(v, 1) for v in boxes[0]],
        'bossBoxLast': None if boxes[-1] is None else [round(v, 1) for v in boxes[-1]],
        'pairs': len(per_pair),
        'distinctCropFrames': len(set(crop_hash)),
        'distinctFullFrames': len(set(full_hash)),
        'identicalCropPairs': len(identical),
        'longestIdenticalCropSeconds': round(span, 3),
        'longestIdenticalCropWindow': window,
        'perSecond': table,
        'states': states,
        'detail': per_pair,
    }
    out = os.path.join(directory, 'analyze.json')
    with io.open(out, 'w', encoding='utf-8') as handle:
        handle.write(json.dumps(report, indent=1))
    print('frames=%d missing=%d window=%.2f..%.2f bossBox %s -> %s'
          % (len(kept), missing, report['window'][0], report['window'][1],
             report['bossBoxFirst'], report['bossBoxLast']))
    print('second frames distinctCrop distinctFull pairs cropChanged meanCropPx frameChanged')
    for row in table:
        print('  %d  %3d  %3d  %3d  %3d  %3d/%-3d  %8.1f  %d'
              % (row['second'], row['frames'], row['distinctCropFrames'], row['distinctFullFrames'],
                 row['pairs'], row['cropChangedPairs'], row['pairs'], row['meanCropPixels'],
                 row['frameChangedPairs']))
    print('identical boss-crop pairs=%d/%d longest=%.2fs %s'
          % (len(identical), len(per_pair), span, window))
    for key, count in sorted(states.items(), key=lambda kv: -kv[1])[:12]:
        print('state x%d %s' % (count, key))
    if len(states) > 12:
        print('... %d more state variants in analyze.json' % (len(states) - 12))
    print('wrote ' + out)
    return 0


if __name__ == '__main__':
    sys.exit(main())
