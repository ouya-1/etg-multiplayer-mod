"""#366: count short-lived reversals (back-steps) of the remote body in UiCapture motion traces.

Reads <run>/<A|B>/uinet-motion-<on|off>.tsv written by tests/RealPlayUiNetCapture.cs (columns t, dt, ghostX, ...).
A back-step is a run of frames moving against the surrounding direction that lasts < 0.25 s and is bracketed by
motion in the same direction on both sides; commanded turn-arounds last a whole 0.9 s segment and are not counted.
Steps above 1 tile (snaps) and below 1e-4 tile are ignored. Usage: python -I analyze_motion_backsteps.py <run-dir>...
"""
import sys, os, glob
def load(p):
    rows = []
    with open(p, encoding='utf-8') as f:
        next(f)
        for line in f:
            c = line.rstrip('\n').split('\t')
            rows.append((float(c[0]), float(c[2])))
    return rows
def analyze(rows, eps=1e-4):
    segs = []  # (sign, t0, t1, dx)
    for (t0, x0), (t1, x1) in zip(rows, rows[1:]):
        d = x1 - x0
        if abs(d) < eps or abs(d) > 1.0: continue
        s = 1 if d > 0 else -1
        if segs and segs[-1][0] == s:
            a = segs[-1]; segs[-1] = (s, a[1], t1, a[3] + d)
        else:
            segs.append((s, t0, t1, d))
    events = []
    for i in range(1, len(segs) - 1):
        s, t0, t1, d = segs[i]
        if segs[i-1][0] == segs[i+1][0] != s and t1 - t0 < 0.25:
            events.append((round(t0, 3), round(t1 - t0, 3), round(d, 4)))
    return events
for run in sys.argv[1:]:
    for side in ('A', 'B'):
        for w in ('on', 'off'):
            p = os.path.join(run, side, 'uinet-motion-%s.tsv' % w)
            if not os.path.exists(p): continue
            ev = analyze(load(p))
            amp = max((abs(e[2]) for e in ev), default=0)
            print('%s %s %-3s backsteps=%d maxAmp=%.4f %s' % (os.path.basename(run), side, w, len(ev), amp, ev[:6]))
