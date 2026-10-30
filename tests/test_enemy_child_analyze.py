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
        # 主机：a(100) → b(50) → a(30) → b(60) → a(760)；客机只有一个 b episode（190）。
        # 核心不变量：一个客机 episode 只能证明一次主机切换，所以整槽必须 FAIL。
        # 归属给谁由「离哪次切换更近」决定（190 离 180 的 b 比离 100 的 b 近），
        # 所以被判 MISSED 的是前一次、后一次才是 OBSERVED——旧断言写死了相反的分类。
        h = [obs(0), obs(100, 'b'), obs(150), obs(180, 'b'), obs(240), obs(1000)]
        c = [obs(10), obs(160), obs(190, 'b'), obs(250), obs(1010)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertIn('b', r['missed'])
        observed_b = [e for e in r['switchEvidence'] if e['clip'] == 'b' and e['verdict'] == 'OBSERVED']
        self.assertEqual(len(observed_b), 1)

    def test_shadow_episode_cannot_be_reused_or_admitted_as_d2(self):
        h = [obs(0, sid=1), obs(100, 'b', sid=2), obs(150, sid=1), obs(180, 'b', sid=2),
             obs(240, sid=1), obs(1000, sid=1)]
        c = [obs(10, sid=1), obs(160, sid=1), obs(190, 'b', sid=2), obs(250, sid=1), obs(1010, sid=1)]
        info = {('g', 'S', 'a'): {'frames': 1, 'loops': False, 'sids': [1]},
                ('g', 'S', 'b'): {'frames': 1, 'loops': False, 'sids': [2]}}
        r = analyze.compare('g', 'S', h, c, info)
        # 同样是「一个客机 episode 不能被两次主机切换共用」：整槽 FAIL，且只有一份 b 观测。
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertIn('b', r['missed'])
        observed_b = [e for e in r['switchEvidence'] if e['clip'] == 'b' and e['verdict'] == 'OBSERVED']
        self.assertEqual(len(observed_b), 1)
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

    def test_short_placeholder_switch_does_not_steal_the_long_episode(self):
        """主机在一次观测间隔内切出 0 ms 的 attack + 31 ms 的 blank，紧跟着 2565 ms 的 attack。
        客机整段一直显示 attack。旧判定把客机 episode 先给那个 0 ms 的切换，于是 2565 ms 那段
        被判成「不可分辨」——但客机明明一直显示着它（native-369c 的 24 条就是这种形状）。"""
        h = [obs(0, 'blank'), obs(938, 'attack'), obs(938, 'blank'), obs(969, 'attack'),
             obs(3533, 'attack'), obs(3534, 'blank')]
        c = [obs(16, 'blank'), obs(985, 'attack'), obs(1001, 'attack'), obs(1017, 'attack'),
             obs(2000, 'attack'), obs(3000, 'attack'), obs(3534, 'blank')]
        r = analyze.compare('g', '0', h, c, {})
        long_attack = [e for e in r['switchEvidence']
                       if e['clip'] == 'attack' and e['hostUntil'] - e['ms'] > 2000]
        self.assertEqual(len(long_attack), 1)
        self.assertEqual(long_attack[0]['verdict'], 'OBSERVED', long_attack[0])
        self.assertEqual(long_attack[0]['clientMs'], 985)


if __name__ == '__main__':
    unittest.main()
