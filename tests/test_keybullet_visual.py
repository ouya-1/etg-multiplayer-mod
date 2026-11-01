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
        self._tmp = tempfile.TemporaryDirectory()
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
