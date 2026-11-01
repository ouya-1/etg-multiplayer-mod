"""#371/#202 KEYBULLET-VIS 分析器回归：合成输入只验判据，不冒充原生产品证据。

正控：4 个 host 实例（2 GUID × normal + phantom-request），A/B 同 wire，wire=0 合法，
B 侧控制器 formState 全冻结在 0 也不影响 A 相位判定。
负控：缺 A/B、缺 formState=3、ARM 缺失、纯 0 自比、normal 自然 phantom、请求被拒、
同端同 wire 多实例、B alpha 漂移 / shader 改 / height 错、cap / read-error / unknown、
fresh out 覆盖拒、gzip 魔数、tick 回绕。计数不是通过率，断言只看 status/证据内容。
"""
import gzip
import hashlib
import importlib.util
import io
import json
import os
import tempfile
import unittest
from unittest import mock
from pathlib import Path

PATH = Path(__file__).resolve().parent / 'analyze_keybullet_visual.py'
SPEC = importlib.util.spec_from_file_location('keybullet_visual', str(PATH))
A = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(A)

GA = A.GUID_A
GB = A.GUID_B

# 临时根只落在本 worktree 的 build/ 下；绝不 mkdir SystemTemp。
# 由 checker 用 ETGM_KEYBULLET_TEST_TMP_ROOT 指定，默认 <worktree>/build。
TMP_ROOT_ENV = 'ETGM_KEYBULLET_TEST_TMP_ROOT'
WORKTREE_ROOT = Path(__file__).resolve().parent.parent


def _tmp_root():
    override = os.environ.get(TMP_ROOT_ENV)
    return Path(override) if override else WORKTREE_ROOT / 'build'

FIELDS = {
    'bodyShader': 'Shader', 'bodyAlpha': '100', 'height': '0.00',
    'overrideMaterial': '0', 'bodyEnabled': '1', 'bodyActive': '1',
    'shadowAlpha': '100', 'shadowEnabled': '1', 'shadowActive': '1',
    'shadowSprite': '1', 'phantom': '0', 'force': '0', 'prevent': '0',
    'clip': 'idle', 'clipFrame': '0', 'playing': '1',
    'fadeApplied': '0', 'fadeElapsed': '0.000', 'fadeMisses': '0',
    'formAdapter': 'keybullet', 'formState': '0',
}


def vis(role, guid, inst, wire, tc, **kw):
    values = dict(FIELDS)
    for key, value in kw.items():
        values[key] = str(value)
    parts = ['KEYBULLET-VIS', 'role=' + role, 'guid=' + guid, 'inst=%d' % inst,
             'wire=%d' % wire, 'tc=%d' % tc, 'frameCount=%d' % (tc // 10)]
    parts.extend('%s=%s' % (key, values[key]) for key in FIELDS)
    parts.extend('%s=%s' % (key, values[key]) for key in values if key not in FIELDS)
    return ' '.join(parts)


DEFAULTS = {
    'arm_a': 1, 'arm_b': 1, 'form3': True, 'normal_phantom': 0, 'gate': 'ACCEPTED',
    'host_normal_alpha': (100, 100, 80, 60, 40), 'host_req_alpha': (100, 100, 100, 100, 100),
    'client_normal_alpha': (100, 100, 80, 60, 40), 'client_req_alpha': (100, 100, 100, 100, 100),
    'client_shader': 'Shader', 'client_height': '0.00',
    'client_fade_applied': '0', 'client_fade_elapsed': '0.000',
    'client_form_state': 0, 'client_phantom_req': 1, 'client_phantom_normal': 0,
    'b_offset': 100, 'b_extra_inst': False, 'wire_zero': False, 'wire_unknown': False,
    'cap': False, 'read_error': False, 'wrap': False, 'request_missing': False,
    'extra_a': (), 'extra_b': (),
}


def _wire(guid, wire, kind, opt):
    if opt['wire_zero'] and guid == GB and kind == 'request':
        return 0
    if opt['wire_unknown'] and guid == GA and kind == 'request':
        return -1
    return wire


def build(**over):
    opt = dict(DEFAULTS)
    opt.update(over)
    states = [0, 3, 3, 3, 3] if opt['form3'] else [0, 1, 2, 1, 0]
    a = ['KEYBULLET-VIS-ARM role=A env=1 guidA=1 guidB=1 form=1 on=%d tc=1' % opt['arm_a']]
    b = ['KEYBULLET-VIS-ARM role=B env=1 guidA=1 guidB=1 form=1 on=%d tc=1' % opt['arm_b']]
    if opt['cap']:
        a.append('KEYBULLET-VIS-CAP role=A guid=%s inst=12 reason=rows max=1200 '
                 'lines=1200 dropped=3 tc=9' % GA)
    binds = [(GA, 11, 1, 'normal'), (GA, 12, 2, 'request'),
             (GB, 21, 3, 'normal'), (GB, 22, 4, 'request')]
    if opt['request_missing']:
        binds = [item for item in binds if item[3] != 'request']
    for guid, inst, wire, kind in binds:
        if kind != 'request':
            continue
        after = 1 if opt['gate'] == 'ACCEPTED' else 0
        a.append('PHANTOM-REQUEST role=A guid=%s inst=%d where=spawn req=1 gate=%s '
                 'before=0 after=%d actorGuid=%s tc=900' % (guid, inst, opt['gate'], after, guid))
    host_alpha = {'normal': opt['host_normal_alpha'], 'request': opt['host_req_alpha']}
    for guid, inst, wire, kind in binds:
        base = 1000 if kind == 'normal' else 2000
        w = _wire(guid, wire, kind, opt)
        phantom = opt['normal_phantom'] if kind == 'normal' else 1
        for index in range(5):
            a.append(vis('A', guid, inst, w, base + 50 * index, formState=states[index],
                         phantom=phantom, bodyAlpha=host_alpha[kind][index], playing=1))
    client_alpha = {'normal': opt['client_normal_alpha'], 'request': opt['client_req_alpha']}
    for guid, inst, wire, kind in binds:
        base = 1000 if kind == 'normal' else 2000
        w = _wire(guid, wire, kind, opt)
        phantom = (opt['client_phantom_normal'] if kind == 'normal'
                   else opt['client_phantom_req'])
        extra = opt['b_extra_inst'] and kind == 'request'
        for index in range(5):
            kw = dict(formState=opt['client_form_state'], phantom=phantom,
                      bodyShader=opt['client_shader'], height=opt['client_height'],
                      bodyAlpha=client_alpha[kind][index], playing=1,
                      fadeApplied=opt['client_fade_applied'],
                      fadeElapsed=opt['client_fade_elapsed'])
            b.append(vis('B', guid, inst + opt['b_offset'], w, base + 50 * index + 10, **kw))
            if extra:
                b.append(vis('B', guid, inst + opt['b_offset'] + 1, w,
                             base + 50 * index + 10, **kw))
    if opt['read_error']:
        a.append(vis('A', GA, 11, 1, 1000, formState=3, phantom=0, bodyAlpha=100,
                     playing=1, **{'read-error': 'NullReferenceException'}))
    if opt['wrap']:
        a.append(vis('A', GA, 11, 1, 4294967290, formState=3, phantom=0, bodyAlpha=100, playing=1))
        a.append(vis('A', GA, 11, 1, 100, formState=3, phantom=0, bodyAlpha=100, playing=1))
    a.extend(opt['extra_a'])
    b.extend(opt['extra_b'])
    return a, b


def write_run(root, a, b, gzip_b=False):
    (root / 'A').mkdir(parents=True, exist_ok=True)
    (root / 'B').mkdir(parents=True, exist_ok=True)
    (root / 'A' / 'realplay.log').write_text('\n'.join(a) + '\n', encoding='utf-8')
    data = ('\n'.join(b) + '\n').encode('utf-8')
    if gzip_b:
        data = gzip.compress(data)
    (root / 'B' / 'realplay.log').write_bytes(data)


class KeybulletVisualTests(unittest.TestCase):
    def setUp(self):
        root = _tmp_root()
        # 只建 checker 指定的仓内根；不落到 SystemTemp。
        root.mkdir(parents=True, exist_ok=True)
        self._tmp = tempfile.TemporaryDirectory(dir=str(root))
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)

    def case(self, out=None, gzip_b=False, **over):
        a, b = build(**over)
        write_run(self.root, a, b, gzip_b=gzip_b)
        return A.analyze(self.root, out)

    def detail(self, result):
        return {'errors': result['errors'], 'failures': result['failures'][:6],
                'missing': result['missing'][:6]}

    # ---- 正控 -------------------------------------------------------------
    def test_four_host_instances_pass(self):
        result = self.case()
        self.assertEqual(result['status'], 'passed', self.detail(result))
        self.assertEqual(len(result['groups']), 2)
        self.assertEqual(result['summary']['hostInstances'], 4)
        self.assertEqual(
            sum(1 for pair in result['pairs'] if pair.get('group') == 'request'), 10)
        self.assertFalse(result['productAcceptance'])
        self.assertFalse(result['pixelAcceptance'])
        self.assertFalse(result['ticketAutoPass'])

    def test_wire_zero_is_a_legal_identity(self):
        # wire 0 是合法值，不能像 wire=-1 那样被当成 unknown。
        a, b = build(wire_zero=True)
        parsed = A.parse('A', a)
        self.assertIn(0, [row['wire'] for row in parsed['rows']])
        result = self.case(wire_zero=True)
        self.assertEqual(result['status'], 'passed', self.detail(result))

    def test_client_frozen_formstate_does_not_drive_phase(self):
        # B 端控制器整个冻结在 formState=9：A 的相位判定仍必须成立。
        result = self.case(client_form_state=9)
        self.assertEqual(result['status'], 'passed', self.detail(result))
        self.assertTrue(all(phase['requestNativeForm3'] for phase in result['phases']))

    def test_client_instance_ids_are_not_compared_cross_end(self):
        result = self.case(b_offset=0)
        self.assertEqual(result['status'], 'passed', self.detail(result))

    def test_gzip_magic_is_read_in_memory(self):
        result = self.case(gzip_b=True)
        self.assertEqual(result['status'], 'passed', self.detail(result))
        self.assertTrue(result['manifest']['inputs'][1]['gzip'])

    # ---- 缺证：不许变成通过 ------------------------------------------------
    def test_missing_a_log_is_blocked(self):
        a, b = build()
        write_run(self.root, a, b)
        (self.root / 'A' / 'realplay.log').unlink()
        self.assertEqual(A.analyze(self.root)['status'], 'blocked')

    def test_missing_b_log_is_blocked(self):
        a, b = build()
        write_run(self.root, a, b)
        (self.root / 'B' / 'realplay.log').unlink()
        self.assertEqual(A.analyze(self.root)['status'], 'blocked')

    def test_missing_arm_is_blocked(self):
        a, b = build(arm_b=0)
        write_run(self.root, a, b)
        self.assertEqual(A.analyze(self.root)['status'], 'blocked')

    def test_missing_native_form3_is_partial_not_passed(self):
        result = self.case(form3=False)
        self.assertEqual(result['status'], 'partial', self.detail(result))
        self.assertIn('normal-native-form3:' + GA, result['missing'])

    def test_pure_zero_alpha_is_not_a_pass(self):
        zero = (0, 0, 0, 0, 0)
        result = self.case(host_normal_alpha=zero, host_req_alpha=zero,
                           client_normal_alpha=zero, client_req_alpha=zero)
        self.assertEqual(result['status'], 'partial', self.detail(result))
        self.assertIn('normal-alpha-flat:' + GA, result['missing'])

    # ---- 身份 / 请求 / 卫生 -------------------------------------------------
    def test_normal_natural_phantom_is_blocked(self):
        result = self.case(normal_phantom=1)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('normal-natural-phantom:')
                            for item in result['errors']))

    def test_rejected_request_is_blocked(self):
        result = self.case(gate='REJECTED:not-healthy')
        self.assertEqual(result['status'], 'blocked', self.detail(result))

    def test_missing_request_group_is_blocked(self):
        result = self.case(request_missing=True)
        self.assertEqual(result['status'], 'blocked', self.detail(result))

    def test_b_same_wire_multi_instance_is_blocked(self):
        result = self.case(b_extra_inst=True)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('b-identity-wire-multi-inst:')
                            for item in result['errors']))

    def test_a_same_wire_multi_instance_is_blocked(self):
        clash = vis('A', GB, 99, 2, 3000, formState=3, phantom=1, playing=1)
        result = self.case(extra_a=(clash,))
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('a-identity-wire-multi-inst:')
                            for item in result['errors']))

    def test_cap_is_blocked(self):
        result = self.case(cap=True)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(result['cap'])

    def test_read_error_is_blocked(self):
        result = self.case(read_error=True)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('read-error:') for item in result['errors']))

    def test_unknown_wire_is_blocked(self):
        result = self.case(wire_unknown=True)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertIn('a-wire-unknown:' + GA, result['errors'])

    def test_tick_wrap_is_blocked(self):
        result = self.case(wrap=True)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('tick-wrap:A:') for item in result['errors']))

    # ---- 守卫表现：必须 failed ---------------------------------------------
    def test_client_alpha_drift_fails(self):
        result = self.case(client_req_alpha=(100, 100, 80, 80, 80))
        self.assertEqual(result['status'], 'failed', self.detail(result))
        self.assertTrue(any('alpha-drift' in item for item in result['failures']))

    def test_client_shader_change_fails(self):
        result = self.case(client_shader='WrongShader')
        self.assertEqual(result['status'], 'failed', self.detail(result))
        self.assertTrue(any('phantom-or-shader-mismatch' in item
                            for item in result['failures']))

    def test_client_height_miss_fails(self):
        result = self.case(client_height='0.50')
        self.assertEqual(result['status'], 'failed', self.detail(result))
        self.assertTrue(any('height-diff' in item for item in result['failures']))

    def test_every_host_sample_is_listed_even_when_failing(self):
        result = self.case(client_shader='WrongShader')
        listed = [pair for pair in result['pairs'] if pair.get('group') == 'request']
        self.assertEqual(len(listed), 10)
        self.assertTrue(all(pair['issues'] for pair in listed))

    def test_normal_control_requires_client_decline(self):
        result = self.case(client_normal_alpha=(100, 100, 100, 100, 100))
        self.assertEqual(result['status'], 'failed', self.detail(result))
        self.assertTrue(any('client-alpha' in item for item in result['failures']))

    def test_missing_fade_elapsed_is_blocked(self):
        result = self.case(client_fade_elapsed='-')
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('fade-elapsed-unknown:') for item in result['errors']))

    def test_absent_fade_elapsed_field_is_blocked(self):
        a, b = build()
        b = [line.replace(' fadeElapsed=0.000', '') for line in b]
        write_run(self.root, a, b)
        self.assertEqual(A.analyze(self.root)['status'], 'blocked')

    def test_invalid_fade_elapsed_is_blocked(self):
        for value in ('invalid', 'nan', 'inf'):
            with self.subTest(value=value):
                result = self.case(client_fade_elapsed=value)
                self.assertEqual(result['status'], 'blocked', self.detail(result))

    def test_nonfinite_height_is_blocked(self):
        for value in ('nan', 'inf', '-inf'):
            with self.subTest(value=value):
                result = self.case(client_height=value)
                self.assertEqual(result['status'], 'blocked', self.detail(result))

    def test_interleaved_bad_shader_has_independent_evidence(self):
        bad = vis('B', GA, 112, 2, 2055, phantom=1, bodyShader='WrongShader')
        result = self.case(extra_b=(bad,))
        self.assertEqual(result['status'], 'failed', self.detail(result))
        rows = [row for row in result['pairs']
                if row.get('group') == 'request-client-audit' and row.get('clientTc') == 2055]
        self.assertEqual(len(rows), 1)
        self.assertIn('phantom-or-shader-mismatch', rows[0]['issues'])
        self.assertIsInstance(rows[0]['clientOrdinal'], int)

    def test_interleaved_nonphantom_is_not_skipped(self):
        bad = vis('B', GA, 112, 2, 2055, phantom=0)
        result = self.case(extra_b=(bad,))
        self.assertEqual(result['status'], 'failed', self.detail(result))
        self.assertTrue(any(row.get('clientTc') == 2055 and row['issues']
                            for row in result['pairs']))

    def test_decline_outside_disappearing_phase_is_partial(self):
        alpha = (100, 40, 40, 40, 40)
        a, b = build(host_normal_alpha=alpha, client_normal_alpha=alpha)
        a = [line.replace('formState=3', 'formState=0')
             if ' wire=1 ' in line and ' tc=1050 ' in line
             or ' wire=3 ' in line and ' tc=1050 ' in line else line for line in a]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'partial', self.detail(result))
        self.assertTrue(all(row['normalNativeForm3'] for row in result['phases']))
        self.assertIn('normal-alpha-flat:' + GA, result['missing'])

    def test_phantom_fade_metadata_before_phase_can_be_unknown(self):
        a, b = build()
        b = [line.replace('fadeApplied=0', 'fadeApplied=-').replace('fadeElapsed=0.000', 'fadeElapsed=-')
             if ' tc=2010 ' in line else line for line in b]
        write_run(self.root, a, b)
        self.assertEqual(A.analyze(self.root)['status'], 'passed')

    def test_request_actor_guid_mismatch_is_blocked(self):
        a, b = build()
        a = [line.replace('actorGuid=' + GA, 'actorGuid=' + GB) for line in a]
        write_run(self.root, a, b)
        self.assertEqual(A.analyze(self.root)['status'], 'blocked')

    def test_truncated_gzip_is_blocked_and_raw_identity_retained(self):
        for raw in (b'\x1f\x8b', gzip.compress(b'valid text\n')[:-4]):
            with self.subTest(bytes=len(raw)):
                a, b = build()
                write_run(self.root, a, b)
                (self.root / 'B' / 'realplay.log').write_bytes(raw)
                out = self.root / ('broken-%d.json' % len(raw))
                result = A.analyze(self.root, out)
                self.assertEqual(result['status'], 'blocked', self.detail(result))
                self.assertEqual(result['manifest']['inputs'][1]['sha256'], hashlib.sha256(raw).hexdigest())
                self.assertTrue(result['manifest']['inputs'][1]['identityComplete'])
                self.assertEqual(json.loads(out.read_text(encoding='utf-8'))['status'], 'blocked')

    def test_byte_cap_stops_read_and_does_not_claim_full_hash(self):
        stream = io.BytesIO(b'x' * 256)
        with mock.patch.object(A, 'MAX_BYTES', 64), mock.patch.object(Path, 'open', return_value=stream):
            result = A.read_log(Path('owned-synthetic.log'))
            self.assertTrue(result['error'].startswith('bytes-over-cap:'))
            self.assertEqual(result['observedBytes'], 65)
            self.assertFalse(result['identityComplete'])
            self.assertIsNone(result['sha256'])
            self.assertEqual(result['prefixSha256'], hashlib.sha256(b'x' * 65).hexdigest())

    def test_gzip_expansion_cap_is_checked_with_bounded_read(self):
        a, b = build()
        write_run(self.root, a, b)
        path = self.root / 'B' / 'realplay.log'
        path.write_bytes(gzip.compress(b'x' * 256))
        with mock.patch.object(A, 'MAX_BYTES', 64):
            result = A.read_log(path)
        self.assertTrue(result['error'].startswith('decompressed-over-cap:'))
        self.assertTrue(result['identityComplete'])
        self.assertEqual(result['sha256'], hashlib.sha256(path.read_bytes()).hexdigest())

    def test_strict_utf8_and_line_caps_are_not_silent(self):
        a, b = build()
        write_run(self.root, a, b)
        path = self.root / 'B' / 'realplay.log'
        path.write_bytes(b'\xff\xfe')
        self.assertTrue(A.read_log(path)['error'].startswith('utf8-strict:'))
        path.write_text('x' * 9 + '\n', encoding='utf-8')
        with mock.patch.object(A, 'MAX_LINE', 8):
            self.assertTrue(A.read_log(path)['error'].startswith('line-over-cap:'))
        path.write_text('one\ntwo\nthree\n', encoding='utf-8')
        with mock.patch.object(A, 'MAX_LINES', 2):
            self.assertTrue(A.read_log(path)['error'].startswith('lines-over-cap:'))

    # ---- 启动缺证：显式三连才可放行 ---------------------------------------
    def set_fields(self, line, **values):
        """按字段名精确替换值；不改行内其他读数，也不新增/删字段。"""
        parts = line.split(' ')
        for index, part in enumerate(parts):
            name, sep, _ = part.partition('=')
            if sep and name in values:
                parts[index] = name + '=' + str(values[name])
        return ' '.join(parts)

    def startup(self, line):
        return self.set_fields(line, clip='-', clipFrame='-', playing='-')

    def pending_b_row(self, b):
        """把 B 首条 request 行（实际 tc=2010）挪到 tc=2050 并改成显式三连。

        A 该刻的 request 样本才是 formState=3；tc=2010 时 A 仍停在 formState=0。
        只改这一条，后续具名样本原样保留。
        """
        index = self.select_line(b, role='B', guid=GA, wire=2, tc=2010)
        b[index] = self.set_fields(b[index], tc=2050, frameCount=205,
                                   clip='-', clipFrame='-', playing='-')
        moved = self.tokens(b[index])
        self.assertEqual(moved.get('tc'), '2050')
        self.assertEqual(moved.get('frameCount'), '205')
        self.assertEqual((moved.get('clip'), moved.get('clipFrame'),
                          moved.get('playing')), ('-', '-', '-'))
        return b

    def tokens(self, line):
        """把一行拆成精确 name=value token；不做子串匹配，也不受尾空格影响。"""
        values = {}
        for part in line.split(' '):
            name, sep, value = part.partition('=')
            if sep:
                values[name] = value
        return values

    def select_lines(self, lines, **exact):
        wanted = {name: str(value) for name, value in exact.items()}
        return [index for index, line in enumerate(lines)
                if all(self.tokens(line).get(name) == value
                       for name, value in wanted.items())]

    def select_line(self, lines, **exact):
        """精确 token 必须唯一命中；0 或 >1 都说明测试输入写错。"""
        hits = self.select_lines(lines, **exact)
        self.assertEqual(len(hits), 1, (exact, hits))
        return hits[0]

    def test_explicit_startup_triple_both_ends_is_kept_as_diagnostic(self):
        # 两端同时给出显式 clip=- clipFrame=- playing=-：不是合格相位样本，也不是坏值。
        # A 取 formState=0 的起始行；formState=3 的行归 test_a_form3_unknown_playing_is_always_blocked。
        a, b = build()
        a = [self.startup(line) if (' tc=1000 ' in line and ' wire=1 ' in line) else line
             for line in a]
        b = [self.startup(line) if (' tc=1010 ' in line and ' wire=1 ' in line) else line
             for line in b]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'passed', self.detail(result))
        self.assertIn('startupMissing', result)
        startup = result.get('startupMissing') or []
        self.assertEqual(len(startup), 2, startup)
        self.assertEqual({item['source'] for item in startup}, {'A', 'B'})
        self.assertEqual({item['wire'] for item in startup}, {1})
        for item in startup:
            for name in ('source', 'ordinal', 'guid', 'inst', 'wire', 'tc'):
                self.assertIn(name, item)
        # 豁免行仍完整留在 manifest 里，不删行、不补 0。
        self.assertTrue(any(row['fields'].get('playing') == '-'
                            for row in result['manifest']['rows']))

    def test_startup_triple_after_named_clip_is_blocked(self):
        # 同一 (guid, inst) 先出现具名 clip，之后再 playing=- 是缺证，不是「尚未播放」。
        a, b = build()
        b = [self.startup(line) if (' tc=2060 ' in line and ' wire=2 ' in line) else line
             for line in b]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertIn('startupRejected', result)
        rejected = result.get('startupRejected') or []
        self.assertTrue(any(item['reason'] == 'after-named-clip'
                            and item['source'] == 'B' for item in rejected), rejected)
        self.assertFalse(any(item.get('source') == 'B'
                             for item in result.get('startupMissing') or []))
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))

    # ---- 已观测 playing=1 之后的三连未知：不得再当「尚未播放」 -----------------
    def observed_playing_then_startup(self, lines, side, guid, inst, first_tc, wire=1):
        """同一 (side, guid, inst) 先给一行 playing=1，再在其后插显式三连未知。

        两行都插在该实例首条具名 VIS 之前，前置行的 clip 仍是 '-'，所以不设置
        clip_seen；能拒收后一行的本端历史只能是 playing_seen。
        """
        index = self.select_line(lines, role=side, guid=guid, inst=inst,
                                 wire=wire, tc=first_tc)
        original = lines[index]
        self.assertEqual(self.tokens(original).get('clip'), 'idle')
        before = vis(side, guid, inst, wire, 100, clip='-', clipFrame='0',
                     playing=1, formState=0)
        triple = self.startup(vis(side, guid, inst, wire, 200, formState=0))
        lines[index:index] = [before, triple]
        seen = self.tokens(before)
        self.assertEqual((seen.get('tc'), seen.get('frameCount'), seen.get('clip'),
                          seen.get('clipFrame'), seen.get('playing'),
                          seen.get('formState')), ('100', '10', '-', '0', '1', '0'))
        blocked = self.tokens(triple)
        self.assertEqual((blocked.get('tc'), blocked.get('clip'), blocked.get('clipFrame'),
                          blocked.get('playing')), ('200', '-', '-', '-'))
        # 只换值，不增删字段：字段形状（name 集合与个数）与原有 VIS 行一致。
        self.assertEqual(len(blocked), len(self.tokens(original)))
        self.assertEqual(set(blocked), set(self.tokens(original)))
        # 两行都唯一命中，且仍在首条具名 VIS 之前。
        self.assertEqual(self.select_lines(lines, role=side, guid=guid, inst=inst,
                                           wire=wire, tc=200), [index + 1])
        self.assertEqual(self.select_lines(lines, role=side, guid=guid, inst=inst,
                                           wire=wire, tc=first_tc), [index + 2])
        return lines

    def test_a_startup_triple_after_observed_playing_is_blocked(self):
        # A 端先真实观测到 playing=1（clip 仍未知），随后 tc=200 的显式三连未知
        # 不是「尚未播放」，而是 after-playing；后段完整具名样本原样保留。
        a, b = build()
        a = self.observed_playing_then_startup(a, 'A', GA, 11, 1000)
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        rejected = result.get('startupRejected') or []
        after_playing = [item for item in rejected if item['reason'] == 'after-playing']
        # 本端实例历史不外溢：同 wire 的另一实例与 B 侧都不出现 after-playing。
        self.assertEqual([(item['source'], item['inst'], item['tc'])
                          for item in after_playing], [('A', 11, 200)])
        target = after_playing[0]
        self.assertEqual((target['guid'], target['inst'], target['tc'], target['reason']),
                         (GA, 11, 200, 'after-playing'))
        for name in ('source', 'ordinal', 'guid', 'inst', 'wire', 'tc', 'role', 'reason'):
            self.assertIn(name, target)
        self.assertFalse(any(item['source'] == 'A' and item['inst'] == 11
                             and item['tc'] == 200
                             for item in result.get('startupMissing') or []))
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))

    def test_b_startup_triple_after_observed_playing_is_blocked(self):
        # 同一判据在 B 端显式 pending 前也成立：先 playing=1，后三连未知即拒收。
        a, b = build()
        b = self.observed_playing_then_startup(b, 'B', GA, 111, 1010)
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        rejected = result.get('startupRejected') or []
        after_playing = [item for item in rejected if item['reason'] == 'after-playing']
        self.assertEqual([(item['source'], item['inst'], item['tc'])
                          for item in after_playing], [('B', 111, 200)])
        target = after_playing[0]
        self.assertEqual((target['guid'], target['inst'], target['tc'], target['reason']),
                         (GA, 111, 200, 'after-playing'))
        for name in ('source', 'ordinal', 'guid', 'inst', 'wire', 'tc', 'role', 'reason'):
            self.assertIn(name, target)
        self.assertFalse(any(item['source'] == 'B' and item['inst'] == 111
                             and item['tc'] == 200
                             for item in result.get('startupMissing') or []))
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))

    def test_missing_playing_field_is_still_blocked(self):
        # 整字段缺失不是显式 sentinel：不许借启动豁免洗过去。
        a, b = build()
        b = [line.replace(' playing=1', '') for line in b]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))

    def test_invalid_playing_value_is_still_blocked(self):
        for value in ('raw', 'nan', '2'):
            with self.subTest(value=value):
                a, b = build()
                b = [self.set_fields(line, playing=value) for line in b]
                write_run(self.root, a, b)
                result = A.analyze(self.root)
                self.assertEqual(result['status'], 'blocked', self.detail(result))

    def test_named_clip_with_unknown_playing_is_still_blocked(self):
        # 具名 clip 却 playing 未知：三连不成立，全局 blocked。
        a, b = build()
        b = [self.set_fields(line, playing='-') for line in b]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))

    def test_a_form3_unknown_playing_is_always_blocked(self):
        # A 的 formState=3 上 playing 未知 = 相位内缺证，永远拒收。
        # 取 GA/wire2 的首条 request 样本 tc=2000：该 (guid, inst) 之前没有具名 clip，
        # 所以拒收原因只能是 a-formstate3，而不是 after-named-clip。
        a, b = build()
        index = self.select_line(a, role='A', guid=GA, wire=2, tc=2000)
        a[index] = self.set_fields(a[index], formState=3, clip='-', clipFrame='-', playing='-')
        selected = self.tokens(a[index])
        self.assertEqual(selected.get('formState'), '3')
        self.assertEqual((selected.get('clip'), selected.get('clipFrame'),
                          selected.get('playing')), ('-', '-', '-'))
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        rejected = result.get('startupRejected') or []
        self.assertTrue(any(item['source'] == 'A' and item['reason'] == 'a-formstate3'
                            for item in rejected), rejected)
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))

    def test_b_pending_inside_live_a_form3_is_blocked_and_not_washed(self):
        # B 显式 pending 落在 A 实际 form3 连续段内：稍后有好样本也不能洗绿。
        # B 首条 request 实际 tc=2010；挪到 2050 后 A 该刻确为 formState=3、playing=1，
        # 且此前 (guid, inst) 没有具名 clip，不会被 after-named-clip 抢先拒收。
        a, b = build()
        b = self.pending_b_row(b)
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        rejected = result.get('startupRejected') or []
        self.assertTrue(any(item['source'] == 'B' and item['reason'] == 'b-pending-live-form3'
                            for item in rejected), rejected)
        self.assertTrue(any(item.endswith(':playing') for item in result['errors']))
        # 后面的好样本仍在，但 status 没有被洗绿。
        self.assertTrue(result['phases'])

    def test_b_pending_outside_live_form3_is_only_diagnostic(self):
        # A 的 request 侧整段不在 form3：B 的 pending 不落在活跃段，只记 diagnostic。
        a, b = build()
        b = self.pending_b_row(b)
        target = self.select_lines(a, role='A', guid=GA, wire=2)
        self.assertEqual(len(target), 5, target)
        for index in target:
            a[index] = self.set_fields(a[index], formState=0)
        touched = [self.tokens(a[index]).get('formState') for index in target]
        self.assertEqual(touched, ['0'] * 5, touched)
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'partial', self.detail(result))
        self.assertTrue(result.get('startupMissing'), result['errors'])
        self.assertFalse(any(item.get('reason') == 'b-pending-live-form3'
                             for item in result.get('startupRejected') or []))

    # ---- B wire=-1 是未绑定，不是共同实体 ID ------------------------------
    def test_unbound_b_rows_are_not_merged_into_one_instance(self):
        # 两个同 GUID 不同本地 inst 的 B 都 wire=-1，且随后才真实绑定：不许冒冲突。
        a, b = build()
        b = list(b) + [vis('B', GA, 912, -1, 2010, phantom=1),
                       vis('B', GA, 913, -1, 2010, phantom=1)]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'passed', self.detail(result))
        self.assertFalse(any(item.startswith('b-identity-wire-multi-inst:')
                             for item in result['errors']), result['errors'])
        self.assertIn('unboundClient', result)
        unbound = result.get('unboundClient') or []
        self.assertEqual(len(unbound), 2, unbound)
        self.assertEqual({item['inst'] for item in unbound}, {912, 913})
        self.assertTrue(all(item['wire'] == -1 for item in unbound))
        self.assertTrue(all(item['paired'] is False for item in unbound))
        self.assertTrue(all(name in item for item in unbound
                            for name in ('source', 'ordinal', 'guid', 'inst', 'wire', 'tc')))
        # 未绑定个体不进跨端配对（不借用本地 inst 配）。
        self.assertFalse(any(pair.get('wire') == -1 and pair.get('matched')
                             for pair in result['pairs']))
        self.assertEqual(result['summary']['clientUnboundInstances'], 2)

    def test_unbound_b_row_is_not_treated_as_wire_zero(self):
        # wire=-1 不许当 0；0 是合法真实 wire，两者不能合并。
        a, b = build(wire_zero=True)
        b = list(b) + [vis('B', GB, 922, -1, 1010, phantom=0)]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'passed', self.detail(result))
        # 身份 wire 只在 parse 的行上；manifest 的 vis.fields 里没有 wire 这个键，
        # 不能拿 fields 冒充身份证据。
        parsed_b = A.parse('B', b)['rows']
        by_ordinal = {row['ordinal']: row for row in parsed_b}
        wire0_rows = [row for row in parsed_b
                      if row['guid'] == GB and row['wire'] == 0]
        self.assertTrue(wire0_rows, [(row['guid'], row['wire']) for row in parsed_b])
        # 真实 wire0 配对确实发生：顶层 pair['wire']==0 且全部 matched。
        wire0_pairs = [pair for pair in result['pairs']
                       if pair.get('group') == 'request' and pair.get('guid') == GB
                       and pair.get('wire') == 0]
        self.assertTrue(wire0_pairs, [(pair.get('group'), pair.get('guid'),
                                       pair.get('wire'), pair.get('matched'))
                                      for pair in result['pairs']])
        self.assertTrue(all(pair['matched'] is True for pair in wire0_pairs))
        # clientOrdinal 必须回到真实 B 行，且那行本身 wire==0：不是借用本地 inst。
        for pair in wire0_pairs:
            client = by_ordinal[pair['clientOrdinal']]
            self.assertEqual(client['wire'], 0)
            self.assertEqual(client['guid'], GB)
            self.assertEqual(client['tc'], pair['clientTc'])
            self.assertEqual(client['inst'], 122)
        unbound = result.get('unboundClient') or []
        self.assertEqual(len(unbound), 1, unbound)
        item = unbound[0]
        self.assertEqual(item['source'], 'B')
        self.assertEqual(item['guid'], GB)
        self.assertEqual(item['inst'], 922)
        self.assertEqual(item['wire'], -1)
        self.assertEqual(item['tc'], 1010)
        self.assertIs(item['paired'], False)
        self.assertEqual(result['summary']['clientUnboundInstances'], 1)
        self.assertFalse(any(item.startswith('b-identity-wire-multi-inst:')
                             for item in result['errors']), result['errors'])
        self.assertFalse(any(pair.get('wire') == -1 and pair.get('matched')
                             for pair in result['pairs']))

    def test_wire_zero_multi_instance_is_still_blocked(self):
        a, b = build(wire_zero=True)
        b = list(b) + [vis('B', GB, 923, 0, 1010, phantom=0)]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertEqual(result['status'], 'blocked', self.detail(result))
        self.assertTrue(any(item.startswith('b-identity-wire-multi-inst:' + GB + ':0')
                            for item in result['errors']), result['errors'])

    def test_unbound_b_without_real_pairing_never_passes(self):
        # 只有未知 B、没有真实对应：最多 partial，绝不 passed。
        a, _ = build()
        b = ['KEYBULLET-VIS-ARM role=B env=1 guidA=1 guidB=1 form=1 on=1 tc=1',
             vis('B', GA, 912, -1, 3010, phantom=1)]
        write_run(self.root, a, b)
        result = A.analyze(self.root)
        self.assertNotEqual(result['status'], 'passed', self.detail(result))
        self.assertIn(result['status'], ('blocked', 'partial'), self.detail(result))
        self.assertTrue(result.get('unboundClient'))

    # ---- fresh out ---------------------------------------------------------
    def test_existing_out_path_is_refused(self):
        a, b = build()
        write_run(self.root, a, b)
        out = self.root / 'report.json'
        out.write_text('sentinel', encoding='utf-8')
        result = A.analyze(self.root, out)
        self.assertEqual(result['status'], 'blocked')
        self.assertTrue(result['writeRefused'])
        self.assertEqual(out.read_text(encoding='utf-8'), 'sentinel')

    def test_out_may_not_be_an_input(self):
        a, b = build()
        write_run(self.root, a, b)
        out = self.root / 'A' / 'realplay.log'
        before = out.read_text(encoding='utf-8')
        result = A.analyze(self.root, out)
        self.assertEqual(result['status'], 'blocked')
        self.assertTrue(result['writeRefused'])
        self.assertEqual(out.read_text(encoding='utf-8'), before)

    def test_fresh_out_is_written(self):
        a, b = build()
        write_run(self.root, a, b)
        out = self.root / 'report.json'
        result = A.analyze(self.root, out)
        self.assertEqual(result['status'], 'passed', self.detail(result))
        self.assertTrue(out.exists())
        self.assertIn('"status": "passed"', out.read_text(encoding='utf-8'))

    def test_exit_codes_match_status(self):
        self.assertEqual(A.EXIT, {'passed': 0, 'failed': 1, 'blocked': 2, 'partial': 3})


if __name__ == '__main__':
    unittest.main()
