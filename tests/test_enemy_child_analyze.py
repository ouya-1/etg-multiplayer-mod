"""#369 分析器回归：合成观测数据只测试判据，不充当原生产品证据。"""
import importlib.util
from pathlib import Path
import unittest

PATH = Path(__file__).resolve().parents[1] / 'tools' / 'enemy_child_analyze.py'
SPEC = importlib.util.spec_from_file_location('child_analyze', str(PATH))
analyze = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(analyze)


def obs(ms, clip='a', frame=0, sid=1):
    return ms, clip, frame, 1, 1, sid


class ChildAnalysisTests(unittest.TestCase):
    def test_transient_rx_is_not_a_visual_pass(self):
        h = [obs(0), obs(100, 'blank'), obs(150), obs(1700, 'blank'), obs(1800)]
        c = [obs(10), obs(170), obs(1710, 'blank'), obs(1810)]
        r = analyze.compare('g', '0', h, c, {}, [(115, 'blank', 'play')])
        self.assertEqual(r['verdict'], 'PAIRED_PARTIAL')
        self.assertEqual(r['appliedNotObserved'], ['blank'])
        self.assertLessEqual(r['delayMs']['max'], 10)

    def test_neighbor_recurrence_cannot_share_one_client_episode(self):
        h = [obs(0), obs(100, 'b'), obs(150), obs(180, 'b'), obs(240), obs(1000)]
        c = [obs(10), obs(160), obs(190, 'b'), obs(250), obs(1010)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertNotEqual(r['verdict'], 'PAIRED')
        self.assertIn('b', r['ambiguousEpisode'])

    def test_shadow_episode_cannot_be_reused_or_admitted_as_d2(self):
        h = [obs(0, sid=1), obs(100, 'b', sid=2), obs(150, sid=1), obs(180, 'b', sid=2),
             obs(240, sid=1), obs(1000, sid=1)]
        c = [obs(10, sid=1), obs(160, sid=1), obs(190, 'b', sid=2), obs(250, sid=1), obs(1010, sid=1)]
        info = {('g', 'S', 'a'): {'frames': 1, 'loops': False, 'sids': [1]},
                ('g', 'S', 'b'): {'frames': 1, 'loops': False, 'sids': [2]}}
        r = analyze.compare('g', 'S', h, c, info)
        self.assertNotEqual(r['verdict'], 'PAIRED')
        self.assertIn('b', r['ambiguousEpisode'])
        steady = analyze.compare('g', 'S', [obs(0), obs(1000)], [obs(10), obs(1010)], info)
        self.assertEqual(steady['verdict'], 'LEGACY_SHADOW_ONLY')

    def test_same_clip_generation_switch_is_observed(self):
        h = [obs(0) + (0,), obs(100) + (1,), obs(1000) + (1,)]
        c = [obs(10) + (0,), obs(110) + (1,), obs(1010) + (1,)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['switches'], 2)
        self.assertEqual(r['verdict'], 'PAIRED')

    def test_wrong_generation_is_not_the_same_clip_episode(self):
        h = [obs(0) + (0,), obs(100) + (1,), obs(1000) + (1,)]
        c = [obs(10) + (0,), obs(110) + (0,), obs(1010) + (0,)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')

    def test_censored_terminal_switch_is_not_a_pass(self):
        h = [obs(0), obs(2900), obs(3000, 'b'), obs(3070, 'b')]
        c = [obs(10), obs(2910), obs(3020)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'PAIRED_PARTIAL')
        self.assertEqual(r['censored'], ['b'])

    def test_missing_persistent_clip_fails(self):
        h = [obs(0), obs(600, 'b'), obs(3500, 'b')]
        c = [obs(10), obs(610), obs(3510)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['missed'], ['b'])

    def test_delay_above_500_fails(self):
        h = [obs(0), obs(600, 'b'), obs(2000, 'b')]
        c = [obs(10), obs(610), obs(1200, 'b'), obs(2010, 'b')]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['delayMs']['max'], 600)

    def test_all_frame_differences_must_meet_two(self):
        h = [obs(i * 100) for i in range(21)]
        c = [obs(i * 100 + 10, frame=3 if i == 19 else 0) for i in range(21)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['frameDiff']['withinTwo'], 20)
        self.assertEqual(r['verdict'], 'FAIL')

    def test_pingpong_endpoints_are_not_neighbors(self):
        h = [obs(0, frame=4), obs(100, frame=4)]
        c = [obs(10), obs(110)]
        info = {('g', '0', 'a'): {'frames': 5, 'loops': False, 'wrap': 'PingPong'}}
        r = analyze.compare('g', '0', h, c, info)
        self.assertEqual(r['frameDiff']['max'], 4)
        self.assertEqual(r['verdict'], 'FAIL')

    def test_loop_section_only_wraps_suffix(self):
        h = [obs(0, frame=9), obs(100, frame=9)]
        c = [obs(10, frame=4), obs(110, frame=4)]
        info = {('g', '0', 'a'): {'frames': 10, 'loops': False, 'wrap': 'LoopSection', 'loopStart': 4}}
        r = analyze.compare('g', '0', h, c, info)
        self.assertEqual(r['frameDiff']['max'], 1)
        self.assertEqual(r['verdict'], 'PAIRED')

    def test_unknown_clip_rx_is_not_accepted(self):
        h = [obs(0), obs(100, 'b'), obs(150), obs(1000)]
        c = [obs(10), obs(170), obs(1010)]
        r = analyze.compare('g', '0', h, c, {}, [(110, 'b', 'unknownClip')])
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['missed'], ['b'])

    def test_future_host_samples_do_not_pair(self):
        h = [obs(0), obs(90, frame=8), obs(200)]
        c = [obs(10), obs(70, frame=8), obs(210)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['frameDiff']['compared'], 2)
        self.assertEqual(r['frameDiff']['max'], 0)


if __name__ == '__main__':
    unittest.main()
