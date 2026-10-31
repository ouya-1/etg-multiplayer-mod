"""#369 同 tick 证据量具回归：合成数据只测量具的读取/配对/边界，不充当产品证据。

全部用显式 importlib 按路径加载（不靠 cwd、不靠 sys.path），`python -I -B -m unittest` 可直接跑。
任何断言都不把合成数据当成验收：量具只复述现役 v7 的判据并保留原行。
"""
import gzip
import importlib.util
import io
import json
import os
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.join(os.path.dirname(HERE), 'tools')


def _load(name, filename):
    spec = importlib.util.spec_from_file_location(name, os.path.join(TOOLS, filename))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


evidence = _load('enemy_child_tick_evidence', 'enemy_child_tick_evidence.py')
analyze = _load('enemy_child_analyze_under_test', 'enemy_child_analyze.py')

GUID = '56f5a0f2'
WIRE = 63


def line(kind, **fields):
    parts = ['[enemy-child] ' + kind]
    for key, value in fields.items():
        if value is None:
            continue
        parts.append('%s=%s' % (key, value))
    return ' '.join(parts) + '\n'


def make_trace(rows, start_clock=12, ms0=1000):
    """rows: list of (kind, dict). Returns text with a plausible timestamp prefix per line."""
    out = []
    for index, (kind, fields) in enumerate(rows):
        out.append('%02d:%02d:%02d.%03d %s' % (
            12, 0, index // 50, index % 1000,
            line(kind, **fields)))
    return ''.join(out)


def base_rows(host_obs, client_obs, extra=()):
    """Build both ends' text: table/ent on each end, clipinfo on the host, then the observations."""
    host = [('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'Spectre%20Copy#0|Spectre%20Copy#1'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'slots': '2', 'excluded': '-', 'ms': 900}),
            ('clipinfo', {'guid': GUID, 'slot': '0', 'clip': 'teleport_out', 'frames': 12,
                          'fps': 30, 'wrap': 'Once', 'sids': '14,50'})]
    host += [('obs', dict({'id': WIRE, 'slot': '0', 'play': 0, 'vis': 1, 'flip': 0}, **row))
             for row in host_obs]
    client = [('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'Spectre%20Copy#0|Spectre%20Copy#1'}),
              ('ent', {'id': WIRE, 'guid': GUID, 'slots': '2', 'excluded': '-', 'ms': 900}),
              ('clipinfo', {'guid': GUID, 'slot': '0', 'clip': 'teleport_out', 'frames': 12,
                            'fps': 30, 'wrap': 'Once', 'sids': '14,50'})]
    client += [('obs', dict({'id': WIRE, 'slot': '0', 'play': 0, 'vis': 1, 'flip': 0}, **row))
               for row in client_obs]
    return make_trace(host + list(extra)), make_trace(client)


class ReaderTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix='tick-evidence-')

    def tearDown(self):
        for name in os.listdir(self.dir):
            os.remove(os.path.join(self.dir, name))
        os.rmdir(self.dir)

    def write(self, name, data):
        path = os.path.join(self.dir, name)
        with open(path, 'wb') as handle:
            handle.write(data if isinstance(data, bytes) else data.encode('utf-8'))
        return path

    def test_raw_ordinal_and_text_survive_strict_read(self):
        text = make_trace([('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 3, 'ms': 1000}),
                           ('tx', {'id': WIRE, 'slot': '0', 'seq': 7, 'clip': 'a', 'frame': 4, 'ms': 1001})])
        path = self.write('trace.log', text)
        source = evidence.load_events(path)
        self.assertEqual(source['mode'], 'text')
        self.assertEqual(source['lines'], 2)
        first = source['events'][0]
        self.assertEqual(first['ordinal'], 1)
        self.assertEqual(first['type'], 'obs')
        self.assertEqual(first['fields']['frame'], '3')
        self.assertEqual(first['ms'], 1000)
        self.assertTrue(first['text'].endswith('frame=3 ms=1000'), first['text'])
        self.assertNotIn('\n', first['text'])

    def test_gzip_and_text_read_the_same_events(self):
        text = make_trace([('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 3, 'ms': 1000})])
        plain = evidence.load_events(self.write('trace.log', text))
        packed = evidence.load_events(self.write('trace.gz', gzip.compress(text.encode('utf-8'))))
        self.assertEqual(plain['mode'], 'text')
        self.assertEqual(packed['mode'], 'gzip')
        self.assertEqual([e['fields'] for e in plain['events']], [e['fields'] for e in packed['events']])
        self.assertEqual([e['ordinal'] for e in plain['events']], [e['ordinal'] for e in packed['events']])
        self.assertEqual(plain['sha256'], packed['sha256']) if False else None  # bytes differ by design

    def test_invalid_utf8_is_blocked_not_replaced(self):
        path = self.write('bad.log', b'12:00:00.000 [enemy-child] obs id=63 frame=\xff\xfe\n')
        with self.assertRaises(evidence.Blocked) as caught:
            evidence.load_events(path)
        self.assertIn('UTF-8', str(caught.exception))

    def test_oversize_input_is_blocked_by_the_byte_budget(self):
        path = self.write('big.log', 'x' * 4096)
        with self.assertRaises(evidence.Blocked) as caught:
            evidence.load_events(path, max_bytes=1024)
        self.assertIn('byte budget', str(caught.exception))

    def test_oversize_line_and_line_count_are_blocked(self):
        path = self.write('long.log', 'x' * 500 + '\n')
        with self.assertRaises(evidence.Blocked):
            evidence.load_events(path, max_line_chars=100)
        path = self.write('many.log', 'a\n' * 20)
        with self.assertRaises(evidence.Blocked) as caught:
            evidence.load_events(path, max_lines=10)
        self.assertIn('line budget', str(caught.exception))

    def test_truncated_gzip_is_blocked(self):
        text = make_trace([('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 3, 'ms': 1000})] * 50)
        data = gzip.compress(text.encode('utf-8'))
        path = self.write('cut.gz', data[:len(data) // 2])
        with self.assertRaises(evidence.Blocked) as caught:
            evidence.load_events(path)
        self.assertIn('gzip', str(caught.exception))

    def test_no_decompressed_copy_is_left_behind(self):
        text = make_trace([('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 3, 'ms': 1000})])
        self.write('trace.gz', gzip.compress(text.encode('utf-8')))
        before = sorted(os.listdir(self.dir))
        evidence.load_events(os.path.join(self.dir, 'trace.gz'))
        self.assertEqual(sorted(os.listdir(self.dir)), before)


class PairingTests(unittest.TestCase):
    """按现役 v7 的逐 client 行配对：同 tick 才是等价候选，早一 tick 只是严格回退。"""

    def compare(self, host_obs, client_obs, info=None, slot='0'):
        host_text, client_text = base_rows(host_obs, client_obs)
        host = evidence.load_events(_write_temp(host_text))
        client = evidence.load_events(_write_temp(client_text))
        info = info if info is not None else {
            (GUID, '0', 'teleport_out'): {'frames': 12, 'loops': False, 'sids': [14, 50],
                                          'wrap': 'Once', 'loopStart': 0}}
        return evidence.analyze_events(analyze, host['events'], client['events'], info, GUID, WIRE, slot)

    def test_same_tick_rows_keep_raw_order_and_each_client_row_keeps_its_own_value(self):
        """实机形状：同 ms 主机两行都是 f0，客机原行先 f12 后 f0 → 逐 client 行 12/0。

        逐 client 行取的是「该行自己与同 tick 主机行」的最小差（行 12 只能配到主机 0 → 12），
        不是「对这个 tick 的所有客机行取最小」（那才会是 0，等于把失败样本抹掉）。
        """
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 5000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 5000}])
        self.assertEqual(result['status'], 'OK')
        self.assertEqual(result['compared'], [0, 12], result['compared'])
        self.assertEqual(result['maxDiff'], 12)
        self.assertEqual(len(result['overTwo']), 1)
        failure = result['overTwo'][0]
        self.assertEqual(failure['countedDiff'], 12)
        self.assertEqual(failure['hostSameTickFramesInRawOrder'], [0, 0])
        self.assertEqual(failure['clientSameTickFramesInRawOrder'], [12, 0])
        self.assertTrue(failure['hasHostRowAtThisTick'])
        self.assertFalse(failure['countedDiffIsStrictFallback'])

    def test_sorted_client_order_would_give_zero_but_raw_order_is_preserved(self):
        """配对走排序后的序列（f0 先），raw 样本仍按文件顺序逐字保留；量具不重排原行。

        这是「同 ms 排序会抹掉失败样本」的直接对照：排序后的第一条客机行是 f0（差 0），
        原文件里第一条是 f12（差 12）；报告必须两者都留，且 raw 序就是 f12 在前。
        """
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 5000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 5000}])
        self.assertEqual(result['compared'], [0, 12], result['compared'])
        failure = result['overTwo'][0]
        self.assertEqual(failure['clientSameTickFramesInRawOrder'], [12, 0])
        self.assertEqual(failure['clientRow']['frame'], 12)
        self.assertEqual([row['ordinal'] for row in failure['sameTickClientRows']],
                         sorted(row['ordinal'] for row in failure['sameTickClientRows']),
                         'sameTickClientRows 必须按原行序，不能按 frame 重排')
        self.assertLess(failure['clientRow']['ordinal'],
                        failure['sameTickClientRows'][1]['ordinal'])
        frames_by_ordinal = [row['frame'] for row in sorted(failure['sameTickClientRows'],
                                                           key=lambda r: r['ordinal'])]
        self.assertEqual(frames_by_ordinal, [12, 0])

    def test_every_client_row_is_paired_independently(self):
        """两条客机行同 tick 时各自取同 tick 最小；不互相遮蔽，也不抽一个 tick 最小值。"""
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 5000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 5000}])
        self.assertEqual(result['compared'], [0, 12], result['compared'])
        self.assertEqual(result['overTwo'][0]['countedDiff'], 12)

    def test_earlier_tick_host_row_cannot_lower_a_same_tick_row(self):
        """早 16 ms 的主机 f12 不算同 tick：客机行 12 只和同 tick 的主机 0 比 → 仍然是 12。

        这正是「早一 tick 的主机行把差压低」的负控：旧 v6 会拿 4984 的 f12 把 12 抹成 0。
        """
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 4984},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 5000}])
        self.assertEqual(result['compared'], [12])
        failure = result['overTwo'][0]
        self.assertEqual(failure['hostSameTickFramesInRawOrder'], [0])
        self.assertNotIn(12, failure['hostSameTickFramesInRawOrder'])
        self.assertFalse(failure['countedDiffIsStrictFallback'])

    def test_strict_fallback_is_used_only_when_no_host_row_shares_the_tick(self):
        """没有同 tick 主机行时，v7 按最近的不晚于客机的主机行计（严格回退），并标明它是回退。"""
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 4984}],
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 5000}])
        self.assertEqual(result['compared'], [0], result['compared'])
        self.assertFalse(result['overTwo'])
        self.assertFalse(result['mismatches'])

    def test_strict_fallback_does_not_become_a_same_tick_candidate(self):
        """回退行的差值是 v7 的真实读数，但必须标成 fallback，不能伪装成同 tick 证据。"""
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 4980}],
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}])
        self.assertEqual(result['compared'], [12], result['compared'])
        failure = result['overTwo'][0]
        self.assertTrue(failure['countedDiffIsStrictFallback'])
        self.assertFalse(failure['hasHostRowAtThisTick'])
        self.assertEqual(failure['hostSameTickFramesInRawOrder'], [])
        self.assertEqual(failure['strictFallbackHostRow']['frame'], 12)

    def test_no_comparable_host_row_is_a_ticket_mismatch_and_stays_unfilled(self):
        """客机报的 clip 同 tick 主机没有、且不在切换窗内：记 mismatch，不补 0、不当成通过。"""
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 1000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 2000},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 3000}],
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 1010},
             {'clip': 'teleport_out', 'frame': 0, 'ms': 2010},
             {'clip': 'other_clip', 'frame': 0, 'ms': 3000}])
        self.assertEqual(len(result['mismatches']), 1, result['mismatches'])
        record = result['mismatches'][0]
        self.assertEqual(record['tickMs'], 3000)
        self.assertIsNone(record['countedDiff'])
        self.assertIsNone(record['strictFallbackHostRow'])
        self.assertNotIn(3000, [row['tickMs'] for row in result['overTwo']])

    def test_two_slots_are_targeted_independently(self):
        host = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 0, 'ms': 5000}),
            ('obs', {'id': WIRE, 'slot': '1', 'clip': 'teleport_out', 'frame': 5, 'ms': 5000})])
        client = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 5000}),
            ('obs', {'id': WIRE, 'slot': '1', 'clip': 'teleport_out', 'frame': 5, 'ms': 5000})])
        host_source = evidence.load_events(_write_temp(host))
        client_source = evidence.load_events(_write_temp(client))
        zero = evidence.analyze_events(analyze, host_source['events'], client_source['events'], {},
                                       GUID, WIRE, '0')
        one = evidence.analyze_events(analyze, host_source['events'], client_source['events'], {},
                                      GUID, WIRE, '1')
        self.assertEqual(zero['compared'], [12])
        self.assertEqual(one['compared'], [0])
        self.assertEqual(zero['hostOwner'][2][:8], GUID)

    def test_tx_and_rx_rows_at_the_tick_keep_raw_order_and_have_no_frame_on_rx(self):
        host_text = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 0, 'ms': 5000}),
            ('tx', {'id': WIRE, 'slot': '0', 'seq': 5457, 'clip': 'teleport_out', 'frame': 0,
                    'flags': 17, 'ms': 5000})])
        client_text = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 5000}),
            ('rx', {'id': WIRE, 'slot': '0', 'seq': 5457, 'clip': 'teleport_out', 'result': 'play',
                    'ms': 5000})])
        host_source = evidence.load_events(_write_temp(host_text))
        client_source = evidence.load_events(_write_temp(client_text))
        channel = evidence._channel_rows(client_source['events'], WIRE, '0', 5000)
        self.assertEqual(len(channel), 1)
        self.assertEqual(channel[0]['type'], 'rx')
        self.assertEqual(channel[0]['seq'], 5457)
        self.assertIsNone(channel[0]['frame'], '该 rx 行没有 frame 字段，量具不得补 0')
        self.assertEqual(channel[0]['ordinal'], 4)
        self.assertTrue(channel[0]['text'].endswith('result=play ms=5000'))
        window = evidence._window_rows(client_source['events'], WIRE, '0', GUID, 5000, 32)
        self.assertEqual([row['type'] for row in window], ['obs', 'rx'])

    def test_ambiguous_owner_is_unverifiable(self):
        """同 wire 同 guid 两个 owner 起点：不挑方便的那个，直接 UNVERIFIABLE。"""
        host_text = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 4000}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 0, 'ms': 3000}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 0, 'ms': 5000})])
        client_text = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 5000})])
        host_source = evidence.load_events(_write_temp(host_text))
        client_source = evidence.load_events(_write_temp(client_text))
        result = evidence.analyze_events(analyze, host_source['events'], client_source['events'], {},
                                        GUID, WIRE, '0')
        self.assertEqual(result['status'], 'UNVERIFIABLE')
        self.assertTrue(any('ambiguous host owner' in reason for reason in result['reasons']),
                        result['reasons'])
        self.assertEqual(result['overTwo'], [])

    def test_missing_client_owner_is_unverifiable_not_a_global_pass(self):
        host_text, client_text = base_rows(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}], [])
        host_source = evidence.load_events(_write_temp(host_text))
        client_source = evidence.load_events(_write_temp(client_text))
        result = evidence.analyze_events(analyze, host_source['events'], client_source['events'], {},
                                        GUID, WIRE, '0')
        self.assertEqual(result['status'], 'UNVERIFIABLE')
        self.assertFalse(result['compared'])

    def test_missing_seq_and_generation_stay_none_in_the_raw_row(self):
        result = self.compare(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 12, 'ms': 5000}])
        row = result['overTwo'][0]['clientRow']
        self.assertIsNone(row['seq'], 'obs 没有 seq 字段时是 None，不是 0')
        self.assertIsNone(row['generation'], '缺 gen 时不补 0')
        self.assertEqual(row['frame'], 12)

    def test_unknown_seq_does_not_establish_preapply(self):
        """同 seq 的 rx 只说明通道应用了该记录；obs 行没有 seq，不能据此断言这一帧就是 preapply。"""
        host_text = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 0, 'ms': 5000}),
            ('tx', {'id': WIRE, 'slot': '0', 'seq': 5457, 'clip': 'teleport_out', 'frame': 0, 'ms': 5000})])
        client_text = make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 5000}),
            ('rx', {'id': WIRE, 'slot': '0', 'seq': 5457, 'clip': 'teleport_out', 'result': 'play',
                    'ms': 5000})])
        report = evidence.build_report(_write_temp(host_text), _write_temp(client_text),
                                       _write_temp('{}'), GUID, WIRE, ['0'],
                                       os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertFalse(report['preapplyClaim'])
        self.assertFalse(report['acceptance'])
        self.assertFalse(report['productAcceptance'])
        failure = report['slotRows'][0]['tickFrameFailures'][0]
        self.assertIsNone(failure['clientRow']['seq'])
        joined = ' '.join(failure['notes'])
        self.assertIn('not proof this row was preapply', joined)
        self.assertIn('channel fact', joined)


def _write_temp(text):
    handle = tempfile.NamedTemporaryFile('wb', suffix='.log', delete=False)
    handle.write(text.encode('utf-8'))
    handle.close()
    _KEEP.append(handle.name)
    return handle.name


_KEEP = []


def tearDownModule():
    for path in _KEEP:
        try:
            os.remove(path)
        except OSError:
            pass


class ReportTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix='tick-report-')

    def tearDown(self):
        for name in os.listdir(self.dir):
            os.remove(os.path.join(self.dir, name))
        os.rmdir(self.dir)

    def write(self, name, data):
        path = os.path.join(self.dir, name)
        with open(path, 'wb') as handle:
            handle.write(data if isinstance(data, bytes) else data.encode('utf-8'))
        return path

    def test_report_is_diagnostic_and_quotes_the_analyzer_verdict(self):
        host = self.write('host.log', make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('clipinfo', {'guid': GUID, 'slot': '0', 'clip': 'teleport_out', 'frames': 12, 'wrap': 'Once'}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 1000}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 1016}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 0, 'ms': 5000})]))
        client = self.write('client.log', make_trace([
            ('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('clipinfo', {'guid': GUID, 'slot': '0', 'clip': 'teleport_out', 'frames': 12, 'wrap': 'Once'}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 1000}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 1016}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'teleport_out', 'frame': 12, 'ms': 5000})]))
        report = evidence.build_report(host, client, self.write('inv.json', '{}'), GUID, WIRE, ['0'],
                                        os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertEqual(report['status'], 'OK')
        self.assertFalse(report['acceptance'])
        self.assertFalse(report['nativeExecution'])
        self.assertFalse(report['pixelAcceptance'])
        self.assertFalse(report['productAcceptance'])
        self.assertIn('no PASS/FAIL of its own', report['boundary'])
        row = report['slotRows'][0]
        self.assertIn(row['currentV7Ticket']['verdictTicket'], ('FAIL', 'PAIRED_PARTIAL', 'NO_CLIENT'))
        # 值必须来自 analyzer 自己：直接把同一 compare() 的结果拿来比对。
        module = analyze
        host_events = evidence.load_events(host)['events']
        client_events = evidence.load_events(client)['events']
        flat_host = evidence.for_analyzer(host_events)
        flat_client = evidence.for_analyzer(client_events)
        direct = module.compare(GUID, '0', module.observations(flat_host, module.entities(flat_host))[(( WIRE, 900, GUID), '0')],
                                module.observations(flat_client, module.entities(flat_client))[((WIRE, 900, GUID), '0')], {})
        self.assertEqual(row['currentV7Ticket']['frameDiffTicket'], direct['frameDiffTicket'])
        self.assertEqual(row['currentV7Ticket']['verdictTicket'], direct['verdictTicket'])

    def test_fresh_output_refuses_to_overwrite(self):
        out = self.write('report.json', '{"old": true}\n')
        with self.assertRaises(evidence.Blocked) as caught:
            evidence.write_fresh(out, {'new': True})
        self.assertIn('refusing to overwrite', str(caught.exception))
        with open(out, encoding='utf-8') as handle:
            self.assertEqual(json.load(handle), {'old': True}, '拒覆盖时旧文件必须原样保留')

    def test_output_cannot_be_an_input(self):
        host = self.write('host.log', make_trace([('obs', {'id': WIRE, 'slot': '0', 'ms': 1000})]))
        client = self.write('client.log', make_trace([('obs', {'id': WIRE, 'slot': '0', 'ms': 1000})]))
        inventory = self.write('inv.json', '{}')
        code = evidence.main([host, client, inventory, '--out', host, '--guid-tag', GUID,
                              '--wire', str(WIRE), '--slots', '0'])
        self.assertEqual(code, 2)
        with open(host, encoding='utf-8') as handle:
            self.assertIn('enemy-child', handle.read(), '输入文件不得被输出覆盖')

    def test_failure_does_not_leave_a_success_looking_output(self):
        host = self.write('host.log', make_trace([('obs', {'id': WIRE, 'slot': '0', 'ms': 1000})]))
        client = self.write('bad.log', b'\xff\xfe not utf8\n')
        inventory = self.write('inv.json', '{}')
        out = os.path.join(self.dir, 'never.json')
        code = evidence.main([host, client, inventory, '--out', out, '--guid-tag', GUID,
                              '--wire', str(WIRE), '--slots', '0'])
        self.assertEqual(code, 1)
        self.assertFalse(os.path.exists(out), 'BLOCKED 不得留下看似成功的输出')

    def test_blocked_when_no_slot_matches(self):
        host = self.write('host.log', make_trace([
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000})]))
        client = self.write('client.log', make_trace([
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000})]))
        report = evidence.build_report(host, client, self.write('inv.json', '{}'), GUID, WIRE, ['7'],
                                        os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertEqual(report['status'], 'BLOCKED')
        self.assertEqual(report['slotRows'][0]['status'], 'UNVERIFIABLE')

    def test_no_aligned_samples_cannot_pass(self):
        """没有可对齐样本（客机没有任何 obs）：量具只能 UNVERIFIABLE/BLOCKED，不能是 OK 通过。"""
        host = self.write('host.log', make_trace([
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000})]))
        client = self.write('client.log', make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 900})]))
        report = evidence.build_report(host, client, self.write('inv.json', '{}'), GUID, WIRE, ['0'],
                                        os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertIn(report['status'], ('BLOCKED', 'PARTIAL'))
        self.assertNotEqual(report['slotRows'][0].get('currentV7Ticket', {}).get('verdictTicket'), 'PASS')

    def test_old_v6_cross_tick_green_is_still_a_v7_fail(self):
        """旧 v6 靠跨 tick 主机行判绿的形状，在新量具里仍报现役 v7 的 FAIL。"""
        host_rows, client_rows = [], []
        for t in range(1000, 5000, 16):
            host_rows.append({'clip': 'a', 'frame': (t - 1000) // 16, 'ms': t})
        for t in range(1000, 5000, 16):
            client_rows.append({'clip': 'a', 'frame': max(0, (t - 1000) // 16 - 3), 'ms': t + 8})
        host = self.write('host.log', make_trace(
            [('ent', {'id': WIRE, 'guid': GUID, 'ms': 900})]
            + [('obs', dict({'id': WIRE, 'slot': '0'}, **row)) for row in host_rows]))
        client = self.write('client.log', make_trace(
            [('ent', {'id': WIRE, 'guid': GUID, 'ms': 900})]
            + [('obs', dict({'id': WIRE, 'slot': '0'}, **row)) for row in client_rows]))
        report = evidence.build_report(host, client, self.write('inv.json', '{}'), GUID, WIRE, ['0'],
                                        os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertEqual(report['status'], 'OK')
        row = report['slotRows'][0]
        self.assertEqual(row['currentV7Ticket']['verdictTicket'], 'FAIL')
        self.assertTrue(row['recomputed']['matchesV7'])
        self.assertGreater(row['currentV7Ticket']['frameDiffTicket']['max'], 2)

    def test_analyzer_identity_is_hashed(self):
        with open(os.path.join(TOOLS, 'enemy_child_analyze.py'), 'rb') as handle:
            expected = evidence.digest_bytes(handle.read())
        module, identity = evidence.load_analyzer(os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertEqual(identity['sha256'], expected)
        self.assertEqual(identity['bytes'], os.path.getsize(os.path.join(TOOLS, 'enemy_child_analyze.py')))
        self.assertTrue(callable(module.compare))


class MissingEvidenceTests(unittest.TestCase):
    """Zero compared plus zero mismatch is missing evidence, never an OK pairing."""

    TOOL = os.path.join(TOOLS, 'enemy_child_analyze.py')

    def build(self, host_text, client_text, slots=('0',)):
        return evidence.build_report(_write_temp(host_text), _write_temp(client_text),
                                     _write_temp('{}'), GUID, WIRE, list(slots), self.TOOL)

    def never_aligned(self):
        """Both series exist, but every client row is more than PAIR_MS after the host row."""
        host = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 0}),
                           ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 100})])
        client = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 0}),
                             ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000})])
        return host, client

    def test_series_that_never_align_is_unverifiable_not_ok(self):
        host, client = self.never_aligned()
        flat = evidence.analyze_events(analyze, evidence.load_events(_write_temp(host))['events'],
                                       evidence.load_events(_write_temp(client))['events'],
                                       {}, GUID, WIRE, '0')
        self.assertEqual(flat['status'], 'UNVERIFIABLE', flat.get('reasons'))
        self.assertEqual(flat['compared'], [])
        self.assertIsNone(flat['maxDiff'])
        report = self.build(host, client)
        self.assertEqual(report['status'], 'BLOCKED')
        row = report['slotRows'][0]
        self.assertEqual(row['status'], 'UNVERIFIABLE')
        self.assertEqual(row['recomputed']['comparedRows'], 0)
        self.assertEqual(row['recomputed']['v7ComparedRows'], 0)
        self.assertIsNone(row['recomputed']['maxDiff'])
        self.assertIsNone(row['recomputed']['v7MaxDiff'])
        self.assertTrue(row['recomputed']['matchesV7'],
                        'a 0/None self-comparison stays true; it must not be rewritten to false')
        self.assertEqual(row['currentV7Ticket']['frameDiffTicket'].get('compared'), 0)

    def test_all_host_rows_after_client_is_unverifiable(self):
        host = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 0}),
                           ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 5000})])
        client = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 0}),
                             ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000})])
        report = self.build(host, client)
        self.assertEqual(report['status'], 'BLOCKED')
        self.assertEqual(report['slotRows'][0]['status'], 'UNVERIFIABLE')

    def test_cli_does_not_exit_zero_on_zero_alignment(self):
        host, client = self.never_aligned()
        tmp = tempfile.TemporaryDirectory(prefix='tick-blocked-')
        self.addCleanup(tmp.cleanup)
        out = os.path.join(tmp.name, 'report.json')
        code = evidence.main([_write_temp(host), _write_temp(client), _write_temp('{}'),
                              '--out', out, '--guid-tag', GUID, '--wire', str(WIRE), '--slots', '0'])
        self.assertEqual(code, 1)
        if os.path.exists(out):
            with open(out, encoding='utf-8') as handle:
                self.assertEqual(json.load(handle)['status'], 'BLOCKED',
                                 'no output may look like a successful report')

    def test_one_slot_without_evidence_makes_the_report_partial(self):
        clipinfo = [('clipinfo', {'guid': GUID, 'slot': slot, 'clip': 'a', 'frames': 12, 'fps': 30,
                                  'wrap': 'Once', 'sids': '14,50'}) for slot in ('0', '1')]
        host = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'slots': '2', 'ms': 0})] + clipinfo + [
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000}),
            ('obs', {'id': WIRE, 'slot': '1', 'clip': 'a', 'frame': 0, 'ms': 100})])
        client = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'slots': '2', 'ms': 0})] + clipinfo + [
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000}),
            ('obs', {'id': WIRE, 'slot': '1', 'clip': 'a', 'frame': 0, 'ms': 1000})])
        report = self.build(host, client, slots=('0', '1'))
        self.assertEqual(report['status'], 'PARTIAL', report.get('blocks'))
        slots = {row['slot']: row for row in report['slotRows']}
        self.assertEqual(slots['0']['status'], 'OK')
        self.assertEqual(slots['1']['status'], 'UNVERIFIABLE')
        self.assertGreater(slots['0']['recomputed']['comparedRows'], 0)
        self.assertEqual(slots['1']['recomputed']['comparedRows'], 0)

    def test_pure_mismatch_is_reported_as_failure_evidence(self):
        clipinfo = [('clipinfo', {'guid': GUID, 'slot': '0', 'clip': clip, 'frames': 12, 'fps': 30,
                                  'wrap': 'Once', 'sids': '14,50'}) for clip in ('a', 'b')]
        host = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 0})] + clipinfo + [
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 1, 'ms': 5000})])
        client = make_trace([('ent', {'id': WIRE, 'guid': GUID, 'ms': 0})] + clipinfo + [
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'b', 'frame': 0, 'ms': 5050})])
        report = self.build(host, client)
        self.assertEqual(report['status'], 'OK', report.get('blocks'))
        row = report['slotRows'][0]
        self.assertEqual(row['status'], 'OK', row.get('reasons'))
        self.assertEqual(row['recomputed']['comparedRows'], 0)
        self.assertGreaterEqual(row['recomputed']['ticketMismatchRows'], 1)
        self.assertTrue(row['tickMismatchRows'])


class SyntheticRealShapeTests(unittest.TestCase):
    """Spectre 形状的整份报告：两 slot 各自失败，证据保留 hidden vis=0 行。"""

    def test_two_slots_fail_with_their_own_evidence_and_hidden_vis_zero_rows_kept(self):
        tick = 663627203
        prefix = [('table', {'guid': GUID, 'slots': '2', 'excluded': '-', 'paths': 'a|b'}),
                  ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
                  ('clipinfo', {'guid': GUID, 'slot': '0', 'clip': 'teleport_out', 'frames': 13,
                                'wrap': 'Once', 'sids': '14,50'}),
                  ('clipinfo', {'guid': GUID, 'slot': '1', 'clip': 'teleport_out', 'frames': 13,
                                'wrap': 'Once', 'sids': '14,50'})]

        def obs(slot, frame, play, sid, ms, vis=0):
            return ('obs', {'id': WIRE, 'slot': slot, 'clip': 'teleport_out', 'frame': frame,
                            'play': play, 'vis': vis, 'sid': sid, 'ms': ms})

        host_rows = []
        client_rows = []
        for slot in ('0', '1'):
            for offset in (16,):  # 回拨前只剩 16 ms 那一行 f12，tick 本身主机没有 f12
                host_rows.append(obs(slot, 12, 0, 14, tick - 32 + offset))
            for offset in (0, 16, 32):
                client_rows.append(obs(slot, 12, 0, 14, tick - 32 + offset))
            # 合成原行序：客机在该 tick 先记 f12，主机才发 tx 并记 f0；同端先 12 后 0 不证明具体应用因果。
            client_rows.append(obs(slot, 12, 0, 14, tick))
            host_rows.append(('tx', {'id': WIRE, 'slot': slot, 'seq': 5457, 'clip': 'teleport_out',
                                     'frame': 0, 'flags': 17, 'ms': tick}))
            host_rows.append(obs(slot, 0, 1, 50, tick))
            host_rows.append(obs(slot, 0, 1, 50, tick))
            client_rows.append(obs(slot, 0, 0, 50, tick))
            for offset in (16, 32):
                host_rows.append(obs(slot, 0, 1, 50, tick + offset))
                client_rows.append(obs(slot, 0, 0, 50, tick + offset))
        # 每一端各自按时间稳定排序（同 ms 保持上面的写入顺序），模拟真实日志的交错。
        host_rows.sort(key=lambda row: row[1]['ms'])
        client_rows.sort(key=lambda row: row[1]['ms'])
        client_prefix = [row for row in prefix if row[0] != 'clipinfo']
        host = _write_temp(make_trace(prefix + host_rows))
        client = _write_temp(make_trace(client_prefix + client_rows))
        inventory = _write_temp(json.dumps({
            GUID + 'f4e0d3b1a2c9': {'name': 'Spectre', 'issue': 369}}))
        report = evidence.build_report(host, client, inventory, GUID, WIRE, ['0', '1'],
                                        os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertEqual(report['filter']['slots'], ['0', '1'])
        self.assertEqual(report['unverifiableSlots'], [], report.get('blocks'))
        slots = {row['slot']: row for row in report['slotRows']}
        self.assertEqual(set(slots), {'0', '1'})
        for slot in ('0', '1'):
            row = slots[slot]
            self.assertEqual(row['status'], 'OK', row.get('reasons'))
            self.assertEqual(row['currentV7Ticket']['verdictTicket'], 'FAIL')
            self.assertGreater(row['currentV7Ticket']['frameDiffTicket']['max'], 2)
            self.assertTrue(row['recomputed']['matchesV7'])
            failure = [f for f in row['tickFrameFailures'] if f['countedDiff'] == 12][0]
            self.assertEqual(failure['tickMs'], tick)
            self.assertEqual(failure['hostSameTickFramesInRawOrder'], [0, 0])
            self.assertEqual(failure['clientSameTickFramesInRawOrder'], [12, 12, 0],
                             '同端原行先 12 后 0，不证明具体应用因果')
            self.assertEqual(failure['countedDiff'], 12)
            self.assertGreater(failure['hiddenVisZeroInTick'], 0, '隐藏 vis=0 的观测行必须保留')
            self.assertTrue(any(r['vis'] == 0 for r in failure['sameTickClientRows']))
            self.assertEqual(len(failure['clientChannel']), 0, '没有 rx 时不得凭空造出一条')
            self.assertEqual([r['seq'] for r in failure['hostChannel']], [5457])
            self.assertIsNone(failure['clientRow']['seq'])

    def test_available_slots_are_reported_for_the_target_wire_and_guid(self):
        """owner 键是 (wire, start, guid)；漏掉这一层会让可用 slot 恒为空。"""
        host_text, client_text = base_rows(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}])
        report = evidence.build_report(_write_temp(host_text), _write_temp(client_text),
                                       _write_temp('{}'), GUID, WIRE, ['0'],
                                       os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertEqual(report['availableSlots'], ['0'], report['availableSlots'])
        self.assertEqual(report['otherOwnerCount'], 0)

    def test_available_slots_exclude_other_wires(self):
        host_text, client_text = base_rows(
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}],
            [{'clip': 'teleport_out', 'frame': 0, 'ms': 5000}])
        host_text = host_text.replace('id=%d' % WIRE, 'id=%d' % (WIRE + 1), 1)
        report = evidence.build_report(_write_temp(host_text), _write_temp(client_text),
                                       _write_temp('{}'), GUID, WIRE, ['0'],
                                       os.path.join(TOOLS, 'enemy_child_analyze.py'))
        self.assertNotIn(WIRE + 1, [int(s) for s in report['availableSlots'] if s.isdigit()])
        self.assertLessEqual(report['otherOwnerCount'], 1)

    def test_report_does_not_claim_a_per_tick_minimum(self):
        """明确断言：报告不提供「对两端取 min」或「删掉被后行替代的样本」的任何字段。"""
        host = _write_temp(make_trace([
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 0, 'ms': 1000})]))
        client = _write_temp(make_trace([
            ('ent', {'id': WIRE, 'guid': GUID, 'ms': 900}),
            ('obs', {'id': WIRE, 'slot': '0', 'clip': 'a', 'frame': 12, 'ms': 1000})]))
        report = evidence.build_report(host, client, _write_temp('{}'), GUID, WIRE, ['0'],
                                        os.path.join(TOOLS, 'enemy_child_analyze.py'))
        text = json.dumps(report, ensure_ascii=False)
        for forbidden in ('perTickMin', 'minOfBothEnds', 'dropReplacedSamples', 'preapply=true',
                          '"pass": true'):
            self.assertNotIn(forbidden, text)
        self.assertFalse(report['preapplyClaim'])


class LegacyParserParityTests(unittest.TestCase):
    """parse_line 的切分必须与现役 v7 的 raw LINE/PAIR regexp 完全一致。

    每个用例把同一条原始行写进临时文件，直接交给旧 `analyze.parse` 读，再与
    `evidence.parse_line` + `for_analyzer` 的视图逐字段比较。合成行只测量具的读取行为；
    旧 parse 保真也不代表产品或任意日志缺证可以 pass。
    """

    def _write_bytes(self, text):
        tmp = tempfile.TemporaryDirectory(prefix='tick-legacy-')
        self.addCleanup(tmp.cleanup)
        path = os.path.join(tmp.name, 'legacy.log')
        with open(path, 'wb') as handle:
            handle.write(text.encode('utf-8'))
        return path

    def _assert_parity(self, raw_lines):
        legacy = analyze.parse(self._write_bytes(''.join(raw_lines)))
        events = [evidence.parse_line(raw, index + 1) for index, raw in enumerate(raw_lines)]
        self.assertNotIn(None, events, '这些用例的每一行都应被现役 v7 regexp 命中')
        self.assertEqual(len(events), len(legacy), '旧 regexp 与本量具必须得到同样多的 [enemy-child] 行')
        for event, legacy_fields in zip(events, legacy):
            self.assertEqual(evidence.for_analyzer([event])[0], legacy_fields)
            self.assertEqual(event['type'], legacy_fields['_type'])
            self.assertEqual(event['text'], raw_lines[event['ordinal'] - 1].rstrip('\r\n'))
        return events, legacy

    def test_tabs_separate_fields_instead_of_being_swallowed(self):
        raw = ['12:00:00.000 [enemy-child] obs\tid=63\tslot=0\tclip=teleport_out\tframe=12\tms=1000\n']
        events, legacy = self._assert_parity(raw)
        self.assertEqual(events[0]['fields']['id'], '63')
        self.assertEqual(events[0]['fields']['slot'], '0')
        self.assertEqual(events[0]['fields']['clip'], 'teleport_out')
        self.assertEqual(events[0]['fields']['ms'], '1000')
        self.assertEqual(events[0]['ms'], 1000)
        self.assertEqual(legacy[0]['id'], '63')

    def test_vertical_tab_and_form_feed_are_separators(self):
        raw = ['[enemy-child] obs\x0bid=63\x0cslot=0 clip=teleport_out\n',
               '[enemy-child] obs id=63\x0bslot=1\x0cms=1000\n']
        events, legacy = self._assert_parity(raw)
        self.assertEqual(events[0]['fields'], {'id': '63', 'slot': '0', 'clip': 'teleport_out'})
        self.assertEqual(events[1]['fields'], {'id': '63', 'slot': '1', 'ms': '1000'})
        self.assertEqual(len(legacy), 2)

    def test_mixed_whitespace_and_double_spaces(self):
        raw = ['[enemy-child] obs  id=63   slot=0\tms=1000\r\n']
        events, legacy = self._assert_parity(raw)
        self.assertEqual(events[0]['fields'], {'id': '63', 'slot': '0', 'ms': '1000'})
        self.assertEqual(events[0]['text'], '[enemy-child] obs  id=63   slot=0\tms=1000')
        self.assertEqual(len(legacy), 1)
        # v7 的 LINE 要求 marker 后立刻是 `\S+`；marker 后多一个空格时整行都不匹配。
        self.assertIsNone(evidence.parse_line('[enemy-child]  obs id=63\n', 1))
        self.assertEqual(analyze.parse(self._write_bytes('[enemy-child]  obs id=63\n')), [])

    def test_unicode_keys_and_values_containing_equals(self):
        raw = ['[enemy-child] obs id=63 帧=12 clip=a=b side=left\n']
        events, legacy = self._assert_parity(raw)
        self.assertEqual(events[0]['fields']['帧'], '12')
        self.assertEqual(events[0]['fields']['clip'], 'a=b')
        self.assertEqual(events[0]['fields']['side'], 'left')
        self.assertEqual(legacy[0]['clip'], 'a=b')

    def test_empty_value_and_duplicate_keys_keep_regexp_semantics(self):
        raw = ['[enemy-child] obs id=63 play= slot=0 id=64 vis=\n']
        events, legacy = self._assert_parity(raw)
        self.assertEqual(events[0]['fields']['id'], '64')
        self.assertNotIn('play', events[0]['fields'])
        self.assertNotIn('vis', events[0]['fields'])
        self.assertNotIn('play', legacy[0])
        self.assertEqual(legacy[0]['id'], '64')


if __name__ == '__main__':
    unittest.main()
