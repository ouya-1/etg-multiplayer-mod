"""#366: count short horizontal reversals of the remote body in UiCapture motion traces.

A reverse run shorter than 0.25 s counts only when bracketed by motion in the
same direction. A 2D step over one tile breaks continuity. The producer exports
coordinates and elapsed seconds to four decimal places: use those units for
thresholds, not inferred pre-export Unity positions or times.
Usage: python -I analyze_motion_backsteps.py <run-dir>...
"""
import os
import sys
from decimal import Decimal
from itertools import pairwise


UNITS = 10_000  # One tile or one second in the exported F4 columns.


def load(path):
    with open(path, encoding='utf-8-sig') as f:
        next(f)
        for line in f:
            c = line.split('\t')
            yield tuple(int(Decimal(c[i]) * UNITS) for i in (0, 2, 3))  # t, ghostX, ghostY


def analyze(rows):
    events = []
    previous_sign = current_sign = 0
    start = end = dx = 0
    for (t0, x0, y0), (t1, x1, y1) in pairwise(rows):
        step = x1 - x0
        if step * step + (y1 - y0) ** 2 > UNITS ** 2:
            previous_sign = current_sign = 0
            continue
        if step == 0:  # Anything smaller than 1e-4 is zero at the recorded precision.
            continue
        sign = 1 if step > 0 else -1
        if sign != current_sign:
            if sign == previous_sign and end - start < UNITS // 4:
                events.append((round(start / UNITS, 3), round((end - start) / UNITS, 3), dx / UNITS))
            previous_sign, current_sign = current_sign, sign
            start, dx = t0, 0
        end = t1
        dx += step
    return events


if __name__ == '__main__':
    for run in sys.argv[1:]:
        for side in ('A', 'B'):
            for w in ('on', 'off'):
                p = os.path.join(run, side, 'uinet-motion-%s.tsv' % w)
                if not os.path.exists(p):
                    continue
                ev = analyze(load(p))
                amp = max((abs(e[2]) for e in ev), default=0)
                print('%s %s %-3s backsteps=%d maxAmp=%.4f %s' % (os.path.basename(run), side, w, len(ev), amp, ev[:6]))
