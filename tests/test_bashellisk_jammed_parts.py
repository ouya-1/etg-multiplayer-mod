# -*- coding: UTF-8 -*-
"""#318 jammed-replica-body-parts 分析器的合成回归：只验判据，不充当原生证据。

每个用例都是一段**手写**的 `BASHELLISK-JAM-*` 日志文本（按夹具真实字段拼出），没有任何真实运行
数据。它们证明分析器在「正控 / 缺部件 / root 冒充部件 / 缺材质 / 缺属性 / 隐藏 / 未知 wire /
错 GUID / 错 prefab / 控制组 / 覆盖 shader / 时钟回绕」上给出预期 verdict，不证明游戏里发生过什么。

入口（隔离模式可直接运行，不依赖 CWD 或 sys.path 里的导入）：

    python -I -B -X utf8 tests/test_bashellisk_jammed_parts.py
"""
import importlib.util
import json
import tempfile
from pathlib import Path
import unittest

PATH = Path(__file__).resolve().parent / 'analyze_bashellisk_jammed_parts.py'
SPEC = importlib.util.spec_from_file_location('bashellisk_jammed_parts', str(PATH))
analyzer = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(analyzer)

GUID = 'da797878d215453abba824ff902e21b4'
OTHER_GUID = '00000000000000000000000000000000'
ROOM = 'BashelliskRoom01'
PHANTOM = 'Brave/LitCutoutUberPhantom'
ORIGINAL = 'Brave/LitCutoutUber'
HOST_TC = 100000
CLIENT_TC = 100120


def install_line():
    return ['12.00 BASHELLISK-JAM-INSTALL status=installed owner=com.local.etg.test '
            'configure=AIActor.ConfigureOnPlacement(RoomHandler) start=AIActor.Start '
            'patches=configure:1,startPrefix:1,startPostfix:1 frame=10 tc=1000']


def entry_lines(room=ROOM, admitted=1, wrote=1, start_jammed=1):
    return [
        '12.00 BASHELLISK-JAM-PLACEMENT role=A admitted=%d reason=- scope=forced guid=%s '
        'room=%s roomCategory=BOSS floor=2 currentFloor=2 boss=1 normalEnemy=1 companion=0 '
        'prevent=0 instance=-100 frame=40 tc=2000' % (admitted, GUID, room),
        '12.00 BASHELLISK-JAM-BIND role=A instance=-100 guid=%s room=%s frame=41 tc=2010'
        % (GUID, room),
        '12.00 BASHELLISK-JAM-START-PREFIX role=A instance=-100 parentRoom=%s sameRoom=1 '
        'flagBefore=0 wrote=%d reason=- flagAfter=%d frame=42 tc=2020'
        % (room, wrote, wrote),
        '12.00 BASHELLISK-JAM-START-POSTFIX role=A instance=-100 jammed=%d flag=%d hp=100.0 '
        'hpMax=100.0 alive=1 frame=42 tc=2020' % (start_jammed, start_jammed),
    ]


def host_sample(sample=1, tc=HOST_TC, jammed=1, wire=7, parts=2):
    return ['12.01 BASHELLISK-JAM-HOST-SAMPLE sample=%d tc=%d scope=forced role=A guid=%s '
            'wire=%d actorInstance=-100 jammed=%d flag=1 headBody=%d partsCount=%d'
            % (sample, tc, GUID, wire, jammed, parts + 1, parts)]


def client_sample(sample=1, tc=CLIENT_TC, jammed=1, wire=7, parts=2, actor='-200'):
    return ['12.02 BASHELLISK-JAM-CLIENT-SAMPLE sample=%d tc=%d scope=forced role=B guid=%s '
            'wire=%d actorInstance=%s jammed=%d frameConflict=0 multipleLifetimes=0 partsCount=%d'
            % (sample, tc, GUID, wire, actor, jammed, parts)]


def part_line(role='host', sample=1, tc=HOST_TC, index=0, prefab=0, wire=7, phantom=1,
              shader=PHANTOM, gradient='0.75', contrast='1.3', fade='0',
              renderer=1, active=1, sprite=1, material='ok', guid=GUID, override='null',
              expected='1', expected_gradient='0.75', has_fade='1'):
    kind = 'HOST-PART' if role == 'host' else 'CLIENT-PART'
    prefab_text = 'missing' if prefab is None or prefab < 0 else str(prefab)
    return ['12.03 BASHELLISK-JAM-%s sample=%d tc=%d role=%s scope=forced root=0 partIndex=%d '
            'bodySprites=%d/%d wire=%d guid=%s actorInstance=%s spriteInstance=-300 prefab=%s '
            'nodeName=EtgmBossPart_7_%d spriteId=12 collection=Bashellisk renderer=%d '
            'active=%d sprite=%d material=%s shader=%s hasGradient=1 hasContrast=1 '
            'hasApplyFade=%s gradient=%s contrast=%s applyFade=%s expectedGradient=%s '
            'expectedContrast=1.3 expectedProperties=%s overrideShader=%s '
            'usesOverrideMaterial=1 phantom=%d bodySpriteIndex=%d ownedByHealthBodySprites=1'
            % (kind, sample, tc, 'A' if role == 'host' else 'B', index, index + 1, index + 3,
               wire, guid, '-100' if role == 'host' else '-200', prefab_text, index,
               renderer, active, sprite, material, shader, has_fade, gradient, contrast, fade,
               expected_gradient, expected, override, phantom, index)]


def root_line(role='host', sample=1, tc=HOST_TC, wire=7, phantom=1, shader=PHANTOM):
    kind = 'HOST-PART' if role == 'host' else 'CLIENT-ROOT'
    return ['12.04 BASHELLISK-JAM-%s sample=%d tc=%d role=%s scope=forced root=1 partIndex=-1 '
            'bodySprites=0/5 wire=%d guid=%s actorInstance=%s spriteInstance=-301 prefab=missing '
            'nodeName=BashelliskRoot spriteId=9 collection=Bashellisk renderer=1 active=1 '
            'sprite=1 material=ok shader=%s hasGradient=1 hasContrast=1 hasApplyFade=1 '
            'gradient=0.75 contrast=1.3 applyFade=0.3 expectedGradient=0.75 expectedContrast=1.3 '
            'expectedProperties=1 overrideShader=null usesOverrideMaterial=1 phantom=%d '
            'bodySpriteIndex=0 ownedByHealthBodySprites=1'
            % (kind, sample, tc, 'A' if role == 'host' else 'B', wire, GUID,
               '-100' if role == 'host' else '-200', shader, phantom)]


def build(host_parts=(), client_parts=(), host_jammed=1, client_jammed=1,
          host_entry=None, host_meta=None, client_meta=None,
          host_sample_kwargs=None, client_sample_kwargs=None):
    """按真实字段拼一对事务：partsCount 永远等于该事务实际写出的部件行数。"""
    host_entry = entry_lines() if host_entry is None else host_entry
    host_sample_kwargs = dict(host_sample_kwargs or {})
    client_sample_kwargs = dict(client_sample_kwargs or {})
    host_sample_kwargs.setdefault('jammed', host_jammed)
    client_sample_kwargs.setdefault('jammed', client_jammed)
    host_sample_kwargs['parts'] = len(host_parts)
    client_sample_kwargs['parts'] = len(client_parts)
    host = install_line() + host_entry
    host += host_sample(**host_sample_kwargs)
    host += root_line('host', phantom=host_jammed, tc=host_sample_kwargs.get('tc', HOST_TC),
                      wire=host_sample_kwargs.get('wire', 7))
    host += host_parts
    if host_meta:
        host += host_meta
    client = client_sample(**client_sample_kwargs)
    client += root_line('client', phantom=client_jammed,
                        tc=client_sample_kwargs.get('tc', CLIENT_TC),
                        wire=client_sample_kwargs.get('wire', 7))
    client += client_parts
    if client_meta:
        client += client_meta
    return host, client


def original_part(role, index, tc):
    return part_line(role, index=index, prefab=index, tc=tc, phantom=0, shader=ORIGINAL,
                     fade='NaN', gradient='1')


def pair(host_count=2, client_count=2, host_jammed=1, client_jammed=1,
         host_extra=None, client_extra=None):
    host_parts = list(host_extra or [])
    client_parts = list(client_extra or [])
    for index in range(host_count):
        host_parts += part_line('host', index=index, prefab=index, phantom=host_jammed) \
            if host_jammed else original_part('host', index, HOST_TC)
    for index in range(client_count):
        client_parts += part_line('client', index=index, prefab=index, tc=CLIENT_TC,
                                  phantom=client_jammed) if client_jammed \
            else original_part('client', index, CLIENT_TC)
    return build(host_parts, client_parts, host_jammed, client_jammed)


def run(host, client, mode='forced'):
    return analyzer.analyze(analyzer.read_rows_text('\n'.join(host), 'A/realplay.log'),
                            analyzer.read_rows_text('\n'.join(client), 'B/realplay.log'), mode)


def codes(report):
    return [error['code'] for error in report['errors']]


class ForcedAcceptanceTests(unittest.TestCase):
    def test_forced_positive_requires_real_parts_on_both_sides(self):
        host, client = pair()
        report = run(host, client)
        self.assertEqual(report['status'], 'passed', report['errors'])
        self.assertGreaterEqual(report['evidence']['hostVisibleParts'], 1)
        self.assertGreaterEqual(report['evidence']['clientVisibleParts'], 1)
        # 分析器永远不替产品/像素/票签字。
        self.assertFalse(report['productAcceptance'])
        self.assertFalse(report['pixelAcceptance'])
        self.assertFalse(report['ticketAutoPass'])

    def test_root_reading_alone_is_not_a_part_positive(self):
        # 两侧 root 都 Jam、部件行数为 0：整条正控必须 blocked，而不是把 root 当部件证据。
        host, client = pair(host_count=0, client_count=0)
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('HOST_NO_VISIBLE_PART', codes(report))
        self.assertIn('CLIENT_NO_VISIBLE_PART', codes(report))

    def test_hidden_parts_do_not_count(self):
        host, client = pair(host_count=0, client_count=0,
                            host_extra=part_line('host', index=0, renderer=0),
                            client_extra=part_line('client', index=0, tc=CLIENT_TC, renderer=0))
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertEqual(report['evidence']['hostVisibleParts'], 0)
        self.assertEqual(report['evidence']['clientVisibleParts'], 0)

    def test_missing_material_blocks(self):
        # 缺材质是读数不足（blocked），不能被当成"已核验的原色"或"已核验的黑化"。
        host, client = pair(host_count=1, client_count=1,
                            client_extra=part_line('client', index=1, tc=CLIENT_TC,
                                                   material='missing'))
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('PART_READING_INCOMPLETE', codes(report))

    def test_missing_properties_block(self):
        host, client = pair(host_count=1, client_count=1,
                            client_extra=part_line('client', index=1, tc=CLIENT_TC,
                                                   has_fade='0'))
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('PART_READING_INCOMPLETE', codes(report))

    def test_wrong_shader_fails(self):
        host, client = pair(host_count=1, client_count=1,
                            client_extra=part_line('client', index=1, tc=CLIENT_TC,
                                                   shader=ORIGINAL))
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('PART_NOT_PHANTOM', codes(report))

    def test_wire_zero_is_a_legal_id(self):
        host, client = build(part_line('host', index=0, wire=0),
                             part_line('client', index=0, tc=CLIENT_TC, wire=0),
                             host_sample_kwargs={'wire': 0},
                             client_sample_kwargs={'wire': 0})
        report = run(host, client)
        self.assertEqual(report['status'], 'passed', report['errors'])
        self.assertEqual(report['evidence']['wire'], 0)

    def test_unknown_wire_blocks(self):
        # wire=-1 是"未知"，不是"另一个合法 id"：这条样本不参与身份判定，整窗 blocked。
        host, client = build(part_line('host', index=0, wire=-1),
                             part_line('client', index=0, tc=CLIENT_TC, wire=-1),
                             host_sample_kwargs={'wire': -1},
                             client_sample_kwargs={'wire': -1})
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('NO_VALID_SAMPLE', codes(report))

    def test_wire_mismatch_fails_closed(self):
        host, client = pair(host_count=1, client_count=1)
        client = [line.replace('wire=7', 'wire=8') if 'CLIENT-SAMPLE' in line else line
                  for line in client]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('WIRE_MISMATCH', codes(report))

    def test_wrong_guid_fails_closed(self):
        host, client = pair(host_count=1, client_count=1)
        client = [line.replace(GUID, OTHER_GUID) for line in client]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('WRONG_GUID', codes(report))

    def test_unknown_prefab_blocks(self):
        host, client = pair(host_count=1, client_count=1,
                            client_extra=part_line('client', index=1, tc=CLIENT_TC, prefab=None))
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('PART_READING_INCOMPLETE', codes(report))

    def test_missing_host_counterpart_fails(self):
        # 客机在同一事务里多报一件 prefab=5 的部件，主机没有对应：这必须判失败，不能靠别帧拼。
        host, client = pair(host_count=1, client_count=1,
                            client_extra=part_line('client', index=1, prefab=5, tc=CLIENT_TC))
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('NO_HOST_COUNTERPART', codes(report))

    def test_clock_wraparound_pairing_still_matches(self):
        # 两端 tick 跨 32 位边界：raw 差值是 -4294967095，按 sub_ms 只差 201 ms，必须仍然配对。
        host, client = build(part_line('host', index=0, tc=2147483547),
                             part_line('client', index=0, tc=-2147483548),
                             host_sample_kwargs={'tc': 2147483547},
                             client_sample_kwargs={'tc': -2147483548})
        report = run(host, client)
        self.assertEqual(report['status'], 'passed', report['errors'])
        self.assertEqual(analyzer.sub_ms(-2147483548, 2147483547), 201)

    def test_out_of_window_pairing_is_not_accepted(self):
        host, client = build(part_line('host', index=0),
                             part_line('client', index=0, tc=HOST_TC + 3000),
                             client_sample_kwargs={'tc': HOST_TC + 3000})
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('NO_HOST_COUNTERPART', codes(report))

    def test_override_shader_is_uncovered_not_passed(self):
        host, client = pair(host_count=1, client_count=0,
                            client_extra=part_line('client', index=0, tc=CLIENT_TC,
                                                   override='Brave/OverridePhantom',
                                                   shader='Brave/OverridePhantom'))
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('UNCOVERED_OVERRIDE_PART', codes(report))

    def test_host_flag_entry_missing_fails(self):
        host, client = build(part_line('host', index=0),
                             part_line('client', index=0, tc=CLIENT_TC),
                             host_entry=[])
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))

    def test_host_placement_wrong_room_fails(self):
        host, client = build(part_line('host', index=0),
                             part_line('client', index=0, tc=CLIENT_TC),
                             host_entry=entry_lines(room='OtherRoom'))
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))

    def test_start_result_not_jammed_fails(self):
        host, client = build(part_line('host', index=0),
                             part_line('client', index=0, tc=CLIENT_TC),
                             host_entry=entry_lines(start_jammed=0))
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))

    def test_client_root_not_jammed_fails(self):
        host, client = pair(client_jammed=0)
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('CLIENT_ROOT_NOT_JAMMED', codes(report))

    def test_missing_input_is_blocked(self):
        report = analyzer.analyze([], [], 'forced')
        self.assertEqual(report['status'], 'blocked')
        self.assertIn('NO_VALID_SAMPLE', codes(report))

    def test_conflicting_sample_tc_fails_closed(self):
        host, client = pair(host_count=1, client_count=1)
        # 同一 sample id 上出现两个不同的 tc：事务身份冲突，不能拼样本。
        host.append(part_line('host', sample=1, tc=HOST_TC + 900, index=0)[0])
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('SAMPLE_TC_CONFLICT', codes(report))

    def test_multiple_lifetimes_fail_closed(self):
        host, client = pair(host_count=1, client_count=1)
        client += client_sample(sample=2, tc=CLIENT_TC + 400, actor='-201',
                                parts=1)
        client += root_line('client', sample=2, tc=CLIENT_TC + 400)
        client += part_line('client', sample=2, tc=CLIENT_TC + 400, index=0)
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('MULTIPLE_LIFETIMES', codes(report))

    def test_truncated_transaction_blocks(self):
        # partsCount 写了 2，但只落了一行：残缺样本不能当完整证据。
        host, client = pair(host_count=1, client_count=2)
        host = [line.replace('partsCount=1', 'partsCount=2') if 'HOST-SAMPLE' in line else line
                for line in host]
        report = run(host, client)
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('PART_COUNT_MISMATCH', codes(report))

    def test_client_sample_frame_conflict_fails_closed(self):
        # 原生 writer 发现同 GUID 第二个 frame 后置 frameConflict=1 仍继续写第一 frame：
        # 该字段不是装饰，必须进判据并 fail closed，且读数里不得丢字段。
        host, client = pair(host_count=1, client_count=1)
        client = [line.replace('frameConflict=0', 'frameConflict=1')
                  if 'CLIENT-SAMPLE' in line else line for line in client]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('FRAME_CONFLICT', codes(report))
        self.assertEqual(report['evidence']['clientFrameConflicts'], ['1'])
        self.assertEqual(report['errors'][0]['detail'][0]['sample'], 1)

    def test_client_sample_multiple_lifetimes_fails_closed(self):
        host, client = pair(host_count=1, client_count=1)
        client = [line.replace('multipleLifetimes=0', 'multipleLifetimes=1')
                  if 'CLIENT-SAMPLE' in line else line for line in client]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('MULTIPLE_LIFETIMES', codes(report))
        self.assertEqual(report['errors'][0]['detail'][0]['sample'], 1)

    def test_host_flag_instance_mismatch_fails(self):
        # 只把 START-PREFIX/POSTFIX 的 instance 换成另一具 actor，其余仍是 -100：
        # flag 链必须与 PLACEMENT/BIND/host SAMPLE 同具 actor，不能各自成链。
        host, client = pair(host_count=1, client_count=1)
        host = [line.replace('instance=-100', 'instance=-999')
                if 'START-PREFIX' in line or 'START-POSTFIX' in line else line
                for line in host]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))
        self.assertIn('startPrefix-instance-mismatch', str(report['errors']))

    def test_host_flag_order_reversed_fails(self):
        # 同五行反向：每种 kind 都在，但次序反了就不是一条链，不能无序 pass。
        host, client = pair(host_count=1, client_count=1)
        host = host[:5][::-1] + host[5:]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))

    def test_host_flag_order_and_instance_combined_fails(self):
        host, client = pair(host_count=1, client_count=1)
        host = [line.replace('instance=-100', 'instance=-999')
                if 'START-PREFIX' in line or 'START-POSTFIX' in line else line
                for line in host]
        host = host[:5][::-1] + host[5:]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))

    def test_client_part_actor_mismatch_fails(self):
        # 只把 CLIENT-PART 的 actorInstance 换成 -999，所属 SAMPLE 仍是 -200：
        # 部件必须与同侧 SAMPLE 同一具 actor，不能只核 role/guid/wire。
        host, client = pair(host_count=1, client_count=1)
        client = [line.replace('actorInstance=-200', 'actorInstance=-999')
                  if 'CLIENT-PART' in line else line for line in client]
        report = run(host, client)
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('PART_ACTOR_MISMATCH', codes(report))


class ControlModeTests(unittest.TestCase):
    def test_control_passes_with_real_original_parts(self):
        host, client = pair(host_jammed=0, client_jammed=0)
        report = run(host, client, 'control')
        self.assertEqual(report['status'], 'passed', report['errors'])

    def test_control_cannot_pass_on_default_state_without_parts(self):
        host, client = pair(host_jammed=0, client_jammed=0, host_count=0, client_count=0)
        report = run(host, client, 'control')
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('CONTROL_NO_ACTUAL_PART', codes(report))

    def test_control_rejects_jammed_side(self):
        host, client = pair(host_jammed=1, client_jammed=0)
        report = run(host, client, 'control')
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('CONTROL_JAMMED', codes(report))

    def test_control_rejects_phantom_part(self):
        host, client = pair(host_jammed=0, client_jammed=0, host_count=1, client_count=0,
                            client_extra=part_line('client', index=0, tc=CLIENT_TC))
        report = run(host, client, 'control')
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('PART_NOT_ORIGINAL', codes(report))

    def test_control_part_from_other_guid_fails(self):
        host, client = pair(host_jammed=0, client_jammed=0, host_count=1, client_count=0,
                            client_extra=original_part('client', 0, CLIENT_TC))
        client = [line.replace(GUID, OTHER_GUID) if 'CLIENT-PART' in line else line
                  for line in client]
        report = run(host, client, 'control')
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('WRONG_PART_GUID', codes(report))


class ParserAndCliTests(unittest.TestCase):
    def test_sub_ms_wraps_on_32_bit_boundary(self):
        self.assertEqual(analyzer.sub_ms(-200, 200), -400)
        self.assertEqual(analyzer.sub_ms(200, -200), 400)
        self.assertNotEqual(analyzer.sub_ms(2147483000, -2147483000), 0)

    def test_part_verdict_uses_shared_rule_shape(self):
        row = analyzer.read_rows_text('\n'.join(part_line('client', tc=CLIENT_TC)))[0]
        self.assertEqual(analyzer.part_verdict(row, True), ('ok', 'phantom'))
        self.assertEqual(analyzer.part_verdict(row, False)[0], 'failed')

    def test_cli_refuses_to_overwrite_existing_evidence(self):
        with tempfile.TemporaryDirectory() as directory:
            target = Path(directory) / 'report.json'
            target.write_text('{}', encoding='utf-8')
            original = analyzer.sys.argv
            analyzer.sys.argv = ['analyze_bashellisk_jammed_parts.py', directory,
                                 '--mode', 'forced', '--out', str(target)]
            try:
                with self.assertRaises(SystemExit) as caught:
                    analyzer.main()
                self.assertEqual(caught.exception.code, 2)
            finally:
                analyzer.sys.argv = original
            self.assertEqual(target.read_text(encoding='utf-8'), '{}')

    def test_missing_input_exit_code_is_blocked(self):
        with tempfile.TemporaryDirectory() as directory:
            target = Path(directory) / 'report.json'
            original = analyzer.sys.argv
            analyzer.sys.argv = ['analyze_bashellisk_jammed_parts.py', directory,
                                 '--mode', 'forced', '--out', str(target)]
            try:
                code = analyzer.main()
            finally:
                analyzer.sys.argv = original
            self.assertEqual(code, 2)
            report = json.loads(target.read_text(encoding='utf-8'))
            self.assertEqual(report['status'], 'blocked')
            self.assertEqual(report['errors'][0]['code'], 'MISSING_INPUT')


class HostFlagChainAnchorTests(unittest.TestCase):
    """#318 host_flag_evidence：真实链必须按完整有效样本锚定同一具 actor。

    r3 实现按"第一条 admitted PLACEMENT/BIND"选链，早楼层同 GUID 另一具 instance 的完整链会抢走
    本具 stage，再把本具 START 接到后面报 mismatch。以下只用合成的 BASHELLISK-JAM-* 行，不充当
    原生证据。
    """

    def floor_chain(self, instance, floor, tc, start_jammed=1):
        return [
            '12.00 BASHELLISK-JAM-PLACEMENT role=A admitted=1 reason=- scope=forced guid=%s '
            'room=%s roomCategory=BOSS floor=%d currentFloor=%d boss=1 normalEnemy=1 '
            'companion=0 prevent=0 instance=%s frame=%d tc=%d'
            % (GUID, ROOM, floor, floor, instance, tc // 10, tc),
            '12.00 BASHELLISK-JAM-BIND role=A instance=%s guid=%s room=%s frame=%d tc=%d'
            % (instance, GUID, ROOM, tc // 10 + 1, tc + 10),
            '12.00 BASHELLISK-JAM-START-PREFIX role=A instance=%s parentRoom=%s sameRoom=1 '
            'flagBefore=0 wrote=1 reason=- flagAfter=1 frame=%d tc=%d'
            % (instance, ROOM, tc // 10 + 2, tc + 20),
            '12.00 BASHELLISK-JAM-START-POSTFIX role=A instance=%s jammed=%d flag=%d '
            'hp=100.0 hpMax=100.0 alive=1 frame=%d tc=%d'
            % (instance, start_jammed, start_jammed, tc // 10 + 2, tc + 20),
        ]

    def anchored_host(self, chains):
        host = install_line()
        for chain in chains:
            host += chain
        host += host_sample(sample=1, tc=HOST_TC, jammed=1, parts=1)
        host += part_line('host', index=0, tc=HOST_TC)
        return host

    def client_side(self, tc=CLIENT_TC):
        return client_sample(sample=1, tc=tc, jammed=1, parts=1) \
            + part_line('client', index=0, tc=tc)

    def test_two_floor_foreign_chain_does_not_steal_anchor(self):
        # 早楼层另一具 instance 有完整 START 链、本具链在后：必须按样本锚定本具，而不是取首条链。
        host = self.anchored_host([self.floor_chain('-90', 1, 1100),
                                   self.floor_chain('-100', 2, 2000)])
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'passed', report['errors'])
        flag = report['evidence']['hostFlag']
        self.assertEqual(flag['instance'], '-100')
        self.assertEqual(flag['placement']['instance'], '-100')
        self.assertEqual(flag['bind']['instance'], '-100')
        self.assertEqual(flag['startPrefix']['instance'], '-100')
        self.assertEqual(flag['startPostfix']['instance'], '-100')
        self.assertEqual(flag['placement']['currentFloor'], '2')
        # 异具行原样留证，既不被丢掉也不被当成本具链。
        self.assertEqual(flag['foreignPlacements'][0]['instance'], '-90')

    def test_only_foreign_chain_is_not_accepted(self):
        # 有效样本锚定 -100，日志里只有 -90 的链：不能拿异具链冒充本具入口。
        host = self.anchored_host([self.floor_chain('-90', 1, 1100)])
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))
        self.assertEqual(report['evidence']['hostFlag']['instance'], '-100')
        self.assertNotIn('bind', report['evidence']['hostFlag'])
        self.assertIn('bind-instance-mismatch:-90', str(report['errors']))

    def test_reversed_anchor_chain_fails(self):
        chain = self.floor_chain('-100', 2, 2000)
        host = self.anchored_host([self.floor_chain('-90', 1, 1100), chain[::-1]])
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))
        self.assertIn('bind', report['errors'][0]['detail'])

    def test_rebind_after_placement_fails(self):
        chain = self.floor_chain('-100', 2, 2000)
        chain[1] = chain[1].replace('instance=-100', 'instance=-999')
        host = self.anchored_host([chain])
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('host-rebind-after-placement', str(report['errors']))
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))

    def test_chain_cannot_span_install_window(self):
        chain = self.floor_chain('-100', 2, 2000)
        host = install_line() + chain[:2] + [
            '12.00 BASHELLISK-JAM-UNINSTALL status=done previous=-100 frame=50 tc=2100'] \
            + install_line() + chain[2:] \
            + host_sample(sample=1, tc=HOST_TC, jammed=1, parts=1) \
            + part_line('host', index=0, tc=HOST_TC)
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('HOST_FLAG_ENTRY_INCOMPLETE', codes(report))
        self.assertIn('startPrefix', report['errors'][0]['detail'])

    def test_same_instance_multiple_placements_fail_closed(self):
        # 同一 instance 出现两条 admitted PLACEMENT：多寿命歧义，不能挑一条洗绿。
        host = self.anchored_host([self.floor_chain('-100', 2, 2000),
                                   self.floor_chain('-100', 2, 3000)])
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('host-placement-multiple-lifetimes', str(report['errors']))

    def test_host_sample_multiple_instances_fail_closed(self):
        second = host_sample(sample=2, tc=HOST_TC + 400, jammed=1, parts=0)[0]
        second = second.replace('actorInstance=-100', 'actorInstance=-101')
        host = install_line() + self.floor_chain('-100', 2, 2000) \
            + host_sample(sample=1, tc=HOST_TC, jammed=1, parts=0) + [second]
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('MULTIPLE_LIFETIMES', codes(report))

    def test_host_sample_missing_instance_blocks(self):
        sample = host_sample(sample=1, tc=HOST_TC, jammed=1, parts=0)[0]
        sample = sample.replace('actorInstance=-100', 'actorInstance=missing')
        host = install_line() + self.floor_chain('-100', 2, 2000) + [sample]
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('SAMPLE_INSTANCE_MISSING', codes(report))

    def test_pre_start_unjammed_sample_is_not_the_positive(self):
        # Start 之前的 jammed=0 样本不是黑化正例；Start 之后的 jammed=1 样本才是。
        host = install_line() + self.floor_chain('-100', 2, 2000) \
            + host_sample(sample=1, tc=1000, jammed=0, parts=0) \
            + host_sample(sample=2, tc=HOST_TC, jammed=1, parts=1) \
            + part_line('host', sample=2, index=0, tc=HOST_TC)
        report = run(host, self.client_side())
        self.assertEqual(report['status'], 'passed', report['errors'])
        self.assertEqual(report['evidence']['hostFlag']['positiveSample']['sample'], 2)
        self.assertEqual(report['evidence']['hostJammedSamples'], 1)

    def test_only_pre_start_jammed_sample_blocks(self):
        # 唯一一条 jammed=1 样本落在 flag 写入之前：本次 START 没有真实正例，只能 blocked。
        host = install_line() + self.floor_chain('-100', 2, 2000) \
            + host_sample(sample=1, tc=1000, jammed=1, parts=1) \
            + part_line('host', index=0, tc=1000)
        report = run(host, self.client_side(tc=1000))
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('host-sample-not-jammed-after-start:-100', str(report['errors']))
        self.assertEqual(report['evidence']['hostFlag']['samplesBeforeFlagWrite'][0]['sample'], 1)
        self.assertFalse(report['productAcceptance'])
        self.assertFalse(report['pixelAcceptance'])
        self.assertFalse(report['ticketAutoPass'])


class HostFlagPostfixWindowTests(unittest.TestCase):
    """r4 两个独立反例：POSTFIX 后且同安装窗口的 SAMPLE 才能证明本次结果。"""

    def client(self, tc=2620):
        return client_sample(tc=tc, parts=1) + part_line('client', tc=tc)

    def host(self, postfix_tc=3000, sample_tc=2500):
        chain = entry_lines()
        chain[-1] = chain[-1].replace('tc=2020', 'tc=%d' % postfix_tc)
        return install_line() + chain + host_sample(tc=sample_tc, parts=1) \
            + part_line('host', tc=sample_tc)

    def test_sample_after_prefix_but_before_postfix_blocks(self):
        report = run(self.host(), self.client())
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertIn('host-sample-not-jammed-after-start', str(report['errors']))
        self.assertNotIn('positiveSample', report['evidence']['hostFlag'])

    def test_sample_after_postfix_time_but_before_postfix_line_blocks(self):
        host = install_line() + entry_lines()[:3] + host_sample(tc=3100, parts=1) \
            + part_line('host', tc=3100) + entry_lines()[3:]
        report = run(host, self.client(tc=3220))
        self.assertEqual(report['status'], 'blocked', report['errors'])
        self.assertNotIn('positiveSample', report['evidence']['hostFlag'])

    def test_sample_in_next_install_window_fails(self):
        host = install_line() + entry_lines() + [
            '12.00 BASHELLISK-JAM-UNINSTALL status=done frame=50 tc=3000',
            install_line()[0].replace('tc=1000', 'tc=4000'),
        ] + host_sample(parts=1) + part_line('host')
        report = run(host, self.client(tc=CLIENT_TC))
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('host-sample-outside-install-window', str(report['errors']))
        self.assertNotIn('positiveSample', report['evidence']['hostFlag'])

    def test_sample_outside_window_cannot_hide_behind_valid_sample(self):
        host = self.host(sample_tc=3100) + [
            '12.00 BASHELLISK-JAM-UNINSTALL status=done frame=50 tc=4000',
        ] + host_sample(sample=2, tc=5000, parts=0)
        report = run(host, self.client(tc=3220))
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('host-sample-outside-install-window', str(report['errors']))

    def test_sample_after_postfix_rebind_fails(self):
        host = install_line() + entry_lines() + [
            entry_lines()[1].replace('instance=-100', 'instance=-999').replace('tc=2010', 'tc=2400'),
        ] + host_sample(tc=3100, parts=1) + part_line('host', tc=3100)
        report = run(host, self.client(tc=3220))
        self.assertEqual(report['status'], 'failed', report['errors'])
        self.assertIn('host-rebind-before-sample', str(report['errors']))

    def test_same_tick_postfix_then_sample_passes(self):
        report = run(self.host(postfix_tc=2500, sample_tc=2500), self.client())
        self.assertEqual(report['status'], 'passed', report['errors'])
        flag = report['evidence']['hostFlag']
        self.assertGreater(flag['positiveSample']['line'], flag['startPostfix']['line'])
        self.assertEqual(flag['positiveSample']['tc'], 2500)
        self.assertFalse(report['productAcceptance'])
        self.assertFalse(report['pixelAcceptance'])
        self.assertFalse(report['ticketAutoPass'])


if __name__ == '__main__':
    unittest.main(verbosity=2)
