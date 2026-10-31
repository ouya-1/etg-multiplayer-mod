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

    def test_sub_sample_switch_is_classified_not_credited(self):
        """宿主只存在 16 ms（= 一个观测间隔）的切换、客机两端观测都拍不到它：判定仍是 FAIL，
        但必须单列成 subSampleSwitches，而不是混进「客机没跟上」。"""
        h = [obs(0, 'a'), obs(100, 'b'), obs(116, 'a'), obs(1000, 'a')]
        c = [obs(10, 'a'), obs(110, 'a'), obs(1010, 'a')]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['subSampleSwitches'], 1, r['switchEvidence'])
        self.assertEqual(r['heldWholeSpan'], 0)
        self.assertEqual(r['missed'], ['b'])

    def test_client_holding_the_whole_span_is_not_a_miss(self):
        """297 ms 的切换：客机在这整段里的每次观测都显示着该 clip。仍然不算「独立观测到」，
        但必须记为 clientHeldWholeSpan，不许写进 missed / appliedNotObserved。"""
        h = [obs(0, 'a'), obs(100, 'b'), obs(397, 'a'), obs(2000, 'a')]
        c = [obs(10, 'a'), obs(110, 'b'), obs(200, 'b'), obs(397, 'a'), obs(2010, 'a')]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'PAIRED')
        self.assertEqual(r['heldWholeSpan'], 0)  # 这次被独立观测到了，不是「够不着」
        self.assertEqual(r['subSampleSwitches'], 0)

        # native-369k 的形状：主机 a → b(0 ms) → a(16 ms) → b(297 ms)；客机从第一个 b 起一路显示 b。
        # 0 ms 那次先认领了客机唯一的 b episode，于是 297 ms 那段只能记成「整段都在显示」。
        h2 = [obs(0, 'a'), obs(1000, 'b'), obs(1000, 'a'), obs(1016, 'b'), obs(1313, 'a')]
        c2 = [obs(10, 'a'), obs(1000, 'b'), obs(1020, 'b'), obs(1100, 'b'), obs(1313, 'a'), obs(2000, 'a')]
        r2 = analyze.compare('g', '0', h2, c2, {})
        self.assertNotEqual(r2['verdict'], 'PAIRED')
        span = [e for e in r2['switchEvidence'] if e['clip'] == 'b' and e['hostUntil'] - e['ms'] == 297]
        self.assertEqual(len(span), 1, r2['switchEvidence'])
        self.assertTrue(span[0]['clientHeldWholeSpan'], span[0])
        self.assertNotIn('b', r2['missed'])
        self.assertNotIn('b', r2['appliedNotObserved'])
        self.assertEqual(r2['heldWholeSpan'], 1)

    def test_zero_length_switch_is_never_credited_as_held(self):
        """零时长切换没有区间：即使紧邻的客机观测显示该 clip，也只能算 subSampleSwitches。"""
        h = [obs(0, 'a'), obs(100, 'b'), obs(100, 'a'), obs(1000, 'a')]
        c = [obs(10, 'a'), obs(100, 'a'), obs(1010, 'a')]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['heldWholeSpan'], 0)
        self.assertEqual(r['subSampleSwitches'], 1)


class TicketVerdictTests(unittest.TestCase):
    """票面口径 verdictTicket：严格口径 verdict 原样保留，两者分开断言。
    合成序列按原生的逐帧观测（16 ms 一跳）铺满，观测间隔估计才与实机一致。"""

    @staticmethod
    def run_of(spans, offset=0, step=16):
        """spans = [(start, end, clip)]：每 step ms 一条观测，覆盖 [start, end)。"""
        out = []
        for start, end, clip in spans:
            t = start
            while t < end:
                out.append(obs(t + offset, clip))
                t += step
        return out

    def test_sub_interval_transient_is_exempt_not_gating(self):
        # 主机 b 只可见 16 ms（一个观测间隔），客机任何观测都拍不到：严格 FAIL，票面 PASS 并单列。
        h = self.run_of([(0, 96, 'a'), (96, 112, 'b'), (112, 1008, 'a')])
        c = self.run_of([(0, 1008, 'a')], offset=4)
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['verdictTicket'], 'PASS', r)
        self.assertEqual(r['ticketExempt'], ['b@96+16:SUB_INTERVAL'])
        self.assertEqual(r['ticketGating'], [])

    def test_longer_unseen_occurrence_gates(self):
        # 主机 b 可见 96 ms，客机从没显示过：客机相位缺失，票面也 FAIL。
        h = self.run_of([(0, 96, 'a'), (96, 192, 'b'), (192, 1008, 'a')])
        c = self.run_of([(0, 1008, 'a')], offset=4)
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdictTicket'], 'FAIL', r)
        self.assertEqual(r['ticketExempt'], [])
        self.assertTrue(any(x.startswith('b@96+96') for x in r['ticketGating']), r['ticketGating'])

    def test_applied_but_never_shown_longer_occurrence_gates(self):
        # 客机 rx 应用了 b，但 96 ms 里一次都没显示：rx 不能代替画面。
        h = self.run_of([(0, 96, 'a'), (96, 192, 'b'), (192, 1008, 'a')])
        c = self.run_of([(0, 1008, 'a')], offset=4)
        r = analyze.compare('g', '0', h, c, {}, [(100, 'b', 'play', 0)])
        self.assertEqual(r['verdict'], 'PAIRED_PARTIAL')
        self.assertEqual(r['verdictTicket'], 'FAIL', r)

    def test_same_tick_rewind_is_not_a_frame_gap(self):
        # native-369q Spectre 的形状：主机在 tick 1016 把播放头压回 0，两端都在该毫秒记下「应用前」12
        # 与「应用后」0。同刻两张快照排不出先后，所以 1016 的客机 12 / 0 都能配到同刻的主机行，取最小差 0。
        # 旧夹具的客机在 1016 之后还留着 12（到 1024），那次 PASS 实际靠 1008 的更老主机行——跨时标，
        # 按票面口径不算（见 test_previous_tick_rewind_is_not_excused）。
        h = [obs(t, frame=12) for t in range(0, 1016, 16)] + [obs(1016, frame=12), obs(1016, frame=0)] + \
            [obs(t, frame=0) for t in range(1032, 2000, 16)]
        c = [obs(t, frame=12) for t in range(0, 1016, 16)] + [obs(1016, frame=12), obs(1016, frame=0)] + \
            [obs(t, frame=0) for t in range(1032, 2000, 16)]
        h.sort()
        c.sort()
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['frameDiff']['max'], 12)  # 严格口径仍按行序，剩下同毫秒的那种样本
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['frameDiffTicket']['max'], 0, r['frameDiffTicket'])
        self.assertEqual(r['verdictTicket'], 'PASS', r)

    def test_previous_tick_grant_is_not_a_leniency(self):
        """负控：客机在 T 落后 3 帧，只有 T-16 的那条主机行与客机同帧。旧 v6 把 [T-16, T] 无条件并进
        候选，用早 16 ms 的主机行把差降到 0 判 PASS；票面口径只认同刻，这条必须还是 3 → FAIL。"""
        h = [obs(0, frame=0), obs(16, frame=1), obs(32, frame=2), obs(48, frame=3)]
        c = [obs(48, frame=0), obs(64, frame=1), obs(80, frame=2)]
        info = {('g', '0', 'a'): {'frames': 12, 'loops': False}}
        r = analyze.compare('g', '0', h, c, info)
        self.assertEqual(r['frameDiffTicket']['max'], 3, r['frameDiffTicket'])
        self.assertEqual(r['verdictTicket'], 'FAIL')

    def test_previous_tick_rewind_is_not_excused(self):
        """旧 rewind 夹具（主机 1016 只写 0、客机到 1024 还写 12）在 v6 上靠 1008 的老主机行判 PASS。
        那是跨时标豁免：客机 1024 的那一刻，主机 16 ms 前已经是 0，差 12 不能被一条更老的行抹掉。
        诚实结论是 FAIL——不为了保住绿的预期去放宽口径。"""
        h = [obs(t, frame=12) for t in range(0, 1016, 16)] + [obs(t, frame=0) for t in range(1016, 2000, 16)]
        c = [obs(t, frame=12) for t in range(0, 1032, 16)] + [obs(1016, frame=0)] + \
            [obs(t, frame=0) for t in range(1032, 2000, 16)]
        c.sort()
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['frameDiffTicket']['max'], 12, r['frameDiffTicket'])
        self.assertEqual(r['verdictTicket'], 'FAIL')

    def test_sustained_three_frame_lag_still_fails(self):
        # 负控：客机持续落后 3 帧（跨越好几个 tick），一个 tick 的容差救不了。
        h = [obs(i * 16, frame=i // 4 + 3) for i in range(40)]
        c = [obs(i * 16, frame=i // 4) for i in range(40)]
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdictTicket'], 'FAIL', r['frameDiffTicket'])
        self.assertGreater(r['frameDiffTicket']['max'], 2)

    def test_sustained_three_frame_lag_under_fast_advance_fails(self):
        """执行确认过的反例（child-v6-counterexample-run2）：主机每 16 ms 推进 1 帧、
        客机固定落后 3 帧，客机从 48 ms 才开始观测。旧 v6 把「前一 tick 的主机行」也算进
        [T-16, T] 候选，把实际持续的 3 帧差降成 2，票面判 PASS——必须仍然是 FAIL。"""
        h = [obs(t, frame=t // 16) for t in range(0, 112, 16)]
        c = [obs(t, frame=(t - 48) // 16) for t in range(48, 112, 16)]
        info = {('g', '0', 'a'): {'frames': 12, 'loops': False}}
        r = analyze.compare('g', '0', h, c, info)
        self.assertEqual(r['verdict'], 'FAIL')
        self.assertEqual(r['verdictTicket'], 'FAIL', r['frameDiffTicket'])
        self.assertEqual(r['frameDiffTicket']['max'], 3, r['frameDiffTicket'])
        self.assertEqual(r['frameDiffTicket']['compared'], 4)

    def test_lag_two_under_fast_advance_is_still_within(self):
        # 正控：同样的快推进，客机只落后 2 帧——票面口径仍应 PASS；同时读数必须如实是 2，
        # 不许再像 v6 那样靠前一 tick 的主机行把 2 压成 1（那正是被修掉的跨时标宽限）。
        h = [obs(t, frame=t // 16) for t in range(0, 112, 16)]
        c = [obs(t, frame=(t - 32) // 16) for t in range(32, 112, 16)]
        info = {('g', '0', 'a'): {'frames': 12, 'loops': False}}
        r = analyze.compare('g', '0', h, c, info)
        self.assertEqual(r['frameDiffTicket']['max'], 2, r['frameDiffTicket'])
        self.assertEqual(r['verdictTicket'], 'PASS', r)

    def test_host_age_32ms_without_same_tick_is_not_a_grant(self):
        """守卫（v6 与修后同值，因为 v6 的窗口也只有 16 ms）：客机观测前最近的主机行老了 32 ms 时，
        它既不是同刻等价候选，也不能靠「年龄」申请任何宽限；没有同刻就只走严格回退。"""
        h = [obs(0, frame=0), obs(16, frame=1), obs(48, frame=3)]
        c = [obs(48, frame=0), obs(64, frame=1), obs(80, frame=2)]
        info = {('g', '0', 'a'): {'frames': 12, 'loops': False}}
        r = analyze.compare('g', '0', h, c, info)
        # 48 ms 的客机样本与 48 ms 的主机行同刻，差 3；其余样本按严格回退。
        self.assertGreater(r['frameDiffTicket']['max'], 2, r['frameDiffTicket'])
        self.assertEqual(r['verdictTicket'], 'FAIL')

    def test_host_age_32ms_is_not_dropped_from_strict_fallback(self):
        """没有同刻主机行时，票面口径的候选就退化为严格配对那条（最近的不晚于客机的主机行），
        即使它老了 32 ms 也不丢弃、也不向前预测：读数必须与严格口径逐项一致。"""
        h = [obs(0, frame=0), obs(16, frame=1), obs(96, frame=2)]
        c = [obs(48, frame=0), obs(64, frame=0), obs(80, frame=1)]
        info = {('g', '0', 'a'): {'frames': 12, 'loops': False}}
        r = analyze.compare('g', '0', h, c, info)
        # 48/64 ms 两条配对到 16 ms 的主机行（年龄 32/48 ms），80 ms 超出 50 ms 配对窗不配。
        self.assertEqual(r['frameDiffTicket']['compared'], 2, r['frameDiffTicket'])
        self.assertEqual(r['frameDiffTicket']['max'], 1, r['frameDiffTicket'])
        self.assertEqual(r['frameDiffTicket']['max'], r['frameDiff']['max'])
        self.assertEqual(r['frameDiffTicket']['compared'], r['frameDiff']['compared'])

    def test_late_switch_gates_ticket(self):
        h = self.run_of([(0, 608, 'a'), (608, 2000, 'b')])
        c = self.run_of([(0, 1200, 'a'), (1200, 2000, 'b')], offset=4)
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['verdictTicket'], 'FAIL')

    def test_slower_cadence_widens_exemption(self):
        # 每 2 帧观测（≈33 ms）：主机 31 ms 的切换落在两次观测之间，任何一端都拍不到。
        h = self.run_of([(0, 990, 'a')], step=33) + [obs(990, 'b')] + self.run_of([(1021, 2000, 'a')], step=33)
        c = self.run_of([(0, 2000, 'a')], offset=5, step=33)
        r = analyze.compare('g', '0', h, c, {})
        self.assertGreaterEqual(r['obsIntervalMs'], 31)
        self.assertEqual(r['verdictTicket'], 'PASS', r)

    def test_exemption_never_exceeds_pairing_window(self):
        # 观测稀到 100 ms 一跳：60 ms 的切换不许靠「观测间隔」豁免，宁可判 FAIL。
        h = self.run_of([(0, 1000, 'a')], step=100) + [obs(1000, 'b')] + self.run_of([(1060, 3000, 'a')], step=100)
        c = self.run_of([(0, 3000, 'a')], offset=5, step=100)
        r = analyze.compare('g', '0', h, c, {})
        self.assertEqual(r['obsIntervalMs'], analyze.PAIR_MS)
        self.assertEqual(r['verdictTicket'], 'FAIL', r)

    def test_shadow_slot_is_never_ticket_admitted(self):
        info = {('g', 'S', 'a'): {'frames': 1, 'loops': False, 'sids': [1]}}
        r = analyze.compare('g', 'S', [obs(0), obs(1000)], [obs(10), obs(1010)], info)
        self.assertEqual(r['verdictTicket'], 'LEGACY_SHADOW_ONLY')


if __name__ == '__main__':
    unittest.main()
