import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from analyze_motion_backsteps import analyze as analyze_units


def analyze(rows):
    # Model the producer's F4 export; the CLI test also runs the real TSV reader.
    return analyze_units(tuple(round(n * 10_000) for n in row) for row in rows)


def trace(*steps):
    rows = [(0.0, 0.0, 0.0)]
    for dx, dy in steps:
        t, x, y = rows[-1]
        rows.append((t + 0.05, x + dx, y + dy))
    return rows


class BackstepTests(unittest.TestCase):
    def test_snaps_are_boundaries_on_both_sides(self):
        for dx, dy in [(5, 0), (0, 5), (0.8, 0.8)]:
            for steps in [[(.2, 0), (dx, dy), (-.1, 0), (.2, 0)],
                          [(.2, 0), (-.1, 0), (dx, dy), (.2, 0)]]:
                with self.subTest(steps=steps):
                    self.assertEqual(analyze(trace(*steps)), [])

    def test_real_events_on_both_sides_survive(self):
        rows = trace((.2, 0), (-.1, 0), (.2, 0), (0, -2), (-.3, 0), (.125, 0), (-.3, 0))
        self.assertEqual(analyze(rows), [(0.05, 0.05, -.1), (.25, .05, .125)])

    def test_one_tile_at_decimal_offsets_is_not_a_snap(self):
        for x0, y0, x1, y1 in [(1.2, .1, 2.2, .1), (.1, 1.4, .7, 2.2), (.2, 1.2, .2, 2.2)]:
            rows = [(0., x0 - .125, y0), (.0625, x0, y0), (.125, x1, y1),
                    (.1875, x1 - .125, y1), (.25, x1, y1)]
            with self.subTest(coords=(x0, y0, x1, y1)):
                self.assertEqual(analyze(rows), [(.125, .062, -.125)])
        # One tile in X plus the smallest exported displacement in Y is strictly over the boundary.
        self.assertEqual(analyze(trace((.125, 0), (1., .0001), (-.125, 0), (.125, 0))), [])

    def test_thresholds_and_subpixel_steps(self):
        self.assertEqual(analyze(trace((1, 0), (-.2, 0), (.00001, 0), (1, 0))), [(0.05, 0.05, -.2)])
        self.assertEqual(analyze([(0, 0, 0), (.125, .2, 0), (.375, .1, 0), (.5, .2, 0)]), [])
        self.assertEqual(analyze([(1.7012, 3., 0), (1.7512, 3.2, 0), (2.0012, 3.1, 0), (2.0512, 3.2, 0)]), [])
        self.assertEqual(analyze([(1.7012, 3., 0), (1.7512, 3.2, 0), (2.0011, 3.1999, 0), (2.0512, 3.2, 0)]),
                         [(1.751, .25, -.0001)])
        self.assertEqual(analyze(trace((.1, 0), (-.1, 0))), [])

    def test_cli_reads_ghost_y_not_local_position(self):
        with tempfile.TemporaryDirectory() as tmp:
            base = Path(tmp) / 'run'
            for side, window, height in [('A', 'on', 2), ('B', 'off', 0)]:
                (base / side).mkdir(parents=True)
                rows = trace((.2, 0), (0, height), (-.1, 0), (.2, 0))
                body = 't\tdt\tghostX\tghostY\tlocalX\tlocalY\tdelay\tlate\n'
                body += ''.join(f'{t:.4f}\t0.0500\t{x:.4f}\t{y:.4f}\t0\t10\t0\t0\n' for t, x, y in rows)
                (base / side / f'uinet-motion-{window}.tsv').write_text(body, encoding='utf-8-sig')
            result = subprocess.run([sys.executable, '-I', '-B', str(Path(__file__).with_name('analyze_motion_backsteps.py')), str(base)],
                                    capture_output=True, text=True, check=True)
            self.assertEqual(result.stdout.splitlines(), ['run A on  backsteps=0 maxAmp=0.0000 []',
                             'run B off backsteps=1 maxAmp=0.1000 [(0.1, 0.05, -0.1)]'])
