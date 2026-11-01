# -*- coding: UTF-8 -*-
"""#318 蛇王真实血条只读量具分析器的合成回归：只验契约与分类，不充当原生证据。

每个用例都是**手写**的 `BASHELLISK-BAR-TRACE {json}` 行（按驱动真实写出的字段形状拼出），
没有任何真实运行数据。它们证明分析器在「正常 A/B、wire 0、只 A、只 B、没有 trace、缺字段、
多个目标 actor、错误 controller、重复 healthref、B 缺 frame / 旧 frame、NaN、重复 JSON key、
坏 JSON、坏必填、原生填充动画期间 FillAmount 与 HP 不等、多好样本后出现坏样本、开关关闭」
上给出预期分类，不证明游戏里发生过什么。

入口（隔离模式可直接运行，不依赖 CWD 或 sys.path 里的导入）：

    python -I -B -X utf8 tests/test_bashellisk_bossbar.py
"""
import importlib.util
import json
import tempfile
from pathlib import Path
import unittest

PATH = Path(__file__).resolve().parent / 'analyze_bashellisk_bossbar.py'
SPEC = importlib.util.spec_from_file_location('bashellisk_bossbar', str(PATH))
analyzer = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(analyzer)

GUID = 'da797878d215453abba824ff902e21b4'
OTHER_GUID = '00000000000000000000000000000000'
ROOM = 'BashelliskRoom01'
PREFIX = 'BASHELLISK-BAR-TRACE '


def controller(slot, present='present', duplicate='-', matches='1', cross=(0, 1, 0)):
    return {
        'slot': slot, 'present': present, 'instance': {'bossController': '101',
                                                       'bossController2': '102',
                                                       'bossControllerSide': '103'}[slot],
        'duplicateOf': duplicate, 'enabled': '1', 'activeInHierarchy': '1',
        'gameObjectName': 'BossBar', 'isActive': 'true',
        'haversStatus': 'observed', 'haversCount': '1',
        'targetHealthMatches': matches, 'targetHealthIndexes': '0' if matches != '0' else '-',
        'barSpritesStatus': 'observed', 'barSpritesCount': '3',
        'animating': 'false', 'targetPercent': '0.9',
        'cachedPercentsStatus': 'observed', 'cachedPercents': '0.9,0.9,0.9',
        'barsActiveStatus': 'observed', 'barsActive': 'true,true,true',
    }


def segment(fill='0.9', color='1,1,1,1'):
    return {'index': '0', 'status': 'observed', 'reason': '-', 'gameObjectName': 'Bar0',
            'activeInHierarchy': 'true', 'parentChain': 'active(depth=3)', 'spriteName': 'bar_0',
            'atlasName': 'boss_bar', 'colorStatus': 'observed', 'colorRgba': color,
            'fillAmount': fill, 'opacity': '1', 'isVisible': 'true', 'isEnabled': 'true'}


def wire_frame(status='not-applicable', health='90', maximum='100', age='0.25', key='7'):
    return {'status': status, 'reason': '-' if status == 'not-applicable' else '-',
            'frameKey': key if status == 'observed' else 'missing',
            'frameId': key, 'health': health, 'maximum': maximum, 'flags': '2',
            'roomX': '3', 'roomY': '4', 'bossSequence': '11', 'bossReceivedAt': '12.5',
            'ageSeconds': age, 'framesCount': '1'}


def real_client_frame(status='missing', key='7', frame_id='9', reason=None,
                      health='missing', maximum='missing', age='missing'):
    """驱动真实写出的 B frame 行：status=missing 时仍可能带着已记录的 frameKey/frameId。

    `BashelliskBarWire:2181-2189` 在 frame.id 与本端 wire 不同时写 status=missing、
    reason=frame-id-mismatch:<frame.id>、frameKey=<enemyStates.key>、frameId=<frame.id>，
    health/maximum/ageSeconds 保持 missing。分析器必须以这两个已记录的身份为准。
    """
    if reason is None:
        reason = 'frame-id-mismatch:' + str(frame_id)
    return {'status': status, 'reason': reason, 'frameKey': key, 'frameId': frame_id,
            'health': health, 'maximum': maximum, 'flags': '2',
            'roomX': '3', 'roomY': '4', 'bossSequence': '11', 'bossReceivedAt': '12.5',
            'ageSeconds': age, 'framesCount': '1'}


def snapshot(side='A', wire='7', actor='bound', matches='1', registration='registered',
             cross='single', choice=None, frame=None, fill='0.9', extra=None):
    if choice is None:
        choice = 'bossController'
    if frame is None:
        frame = wire_frame('not-applicable' if side == 'A' else 'observed', key=str(wire))
    row = {
        'schema': 1, 'issue': 318, 'phase': 'end-of-frame', 'role': side,
        'scope': 'control', 'sample': 1, 'frame': 120, 'tc': 100000,
        'room': ROOM, 'targetRoom': ROOM, 'roomMatch': 'match',
        'targetGuid': GUID, 'enemyStatesStatus': 'observed', 'enemyStatesCount': '4',
        'enemyStatesNullValues': '0', 'targetActorMatches': matches,
        'actorStatus': actor, 'actorReason': '-', 'actorGuid': GUID if actor == 'bound' else 'missing',
        'actorInstance': '5001' if actor == 'bound' else 'missing',
        'actorRoom': ROOM if actor == 'bound' else 'missing',
        'actorParentRoom': ROOM if actor == 'bound' else 'missing',
        'wireStatus': 'observed', 'wireId': wire, 'wireIdSource': 'enemyStates.key',
        'stateWireId': '0', 'stateWireIdSource': 'state.wireId',
        'wireTableKey': str(wire), 'healthStatus': 'observed' if actor == 'bound' else 'missing(actor-healthHaver)',
        'healthInstance': '9001' if actor == 'bound' else 'missing',
        'actorIsBlackPhantom': '0', 'actorForceBlackPhantom': '0',
        'currentHealth': '90', 'maximumHealth': '100', 'isAlive': '1',
        'usesVerticalBossBar': '0', 'usesSecondaryBossBar': '0',
        'uiRootStatus': 'present', 'controllerChoice': choice, 'controllerChoiceReason': 'primary',
        'registrationStatus': registration, 'registrationReason': '-',
        'registrationIndex': '0' if registration == 'registered' else 'missing',
        'crossControllerStatus': cross, 'crossControllerDetail': '-',
        'barIndex': '0', 'barSpritesStatus': 'observed', 'barSpritesCount': '3',
        'barIndexInRange': '1', 'selectedBarStatus': 'observed', 'selectedBar': segment(fill=fill),
        'controllers': [controller(slot,
                                   present='present' if slot == choice else 'missing',
                                   matches=matches if slot == choice and matches != '0' else '0')
                        for slot in analyzer.CONTROLLER_SLOTS],
        'wireFrame': frame, 'fillEqualsHp': 'unknown(native-1.5s-animation)',
    }
    if extra:
        row.update(extra)
    return row


def line(value, raw=False):
    return PREFIX + (value if raw else json.dumps(value, ensure_ascii=False))


class Workspace(object):
    def __init__(self):
        self._temp = tempfile.TemporaryDirectory(prefix='bossbar-test-')
        self.root = Path(self._temp.name)
        for side in analyzer.SIDES:
            (self.root / side).mkdir(parents=True, exist_ok=True)

    def write(self, side, rows):
        text = '\n'.join(rows) + '\n'
        (self.root / side / 'realplay.log').write_text(text, encoding='utf-8')

    def cleanup(self):
        self._temp.cleanup()


class BossBarCase(unittest.TestCase):
    def setUp(self):
        self.space = Workspace()

    def tearDown(self):
        self.space.cleanup()

    def run_both(self, host_rows, client_rows):
        self.space.write('A', host_rows)
        self.space.write('B', client_rows)
        return self.analyze()

    def analyze(self):
        readings = {side: analyzer.read_side(self.space.root, side) for side in analyzer.SIDES}
        return analyzer.analyze(self.space.root, readings)

    # ---- 正常 A/B -------------------------------------------------------
    def test_well_formed_both_sides_pass(self):
        report = self.run_both([line(snapshot('A'))], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'passed')
        self.assertEqual(report['evidence']['usableSamples'], {'A': 1, 'B': 1})
        self.assertFalse(report['productAcceptance'])
        self.assertFalse(report['pixelAcceptance'])
        self.assertFalse(report['issueClosureEligible'])

    def test_wire_zero_is_a_legal_identity(self):
        report = self.run_both([line(snapshot('A', wire=0))], [line(snapshot('B', wire=0))])
        self.assertEqual(report['status'], 'passed')
        self.assertEqual(report['evidence']['wires'], {'A': [0], 'B': [0]})
        self.assertEqual(report['observations']['B'][0]['wire']['tableKey'], '0')
        self.assertEqual(report['sides']['B']['latest']['wireId'], 0)

    # ---- wire 来自实际 enemyStates key ----------------------------------
    def test_wire_is_the_actual_key_not_the_state_field(self):
        # state.wireId 仍是默认 0，真 wire 是表键 7：量具/复算器必须按 key 认身份。
        report = self.run_both([line(snapshot('A', wire=7))], [line(snapshot('B', wire=7))])
        self.assertEqual(report['status'], 'passed')
        self.assertEqual(report['observations']['A'][0]['wire']['wireId'], 7)
        self.assertEqual(report['observations']['A'][0]['wire']['tableKey'], '7')

    def test_wire_source_state_field_is_failed(self):
        report = self.run_both([line(snapshot('A', extra={'wireIdSource': 'state.wireId'}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('WIRE_SOURCE_INVALID', [item['code'] for item in report['errors']])

    def test_wire_table_key_mismatch_is_failed(self):
        report = self.run_both([line(snapshot('A', extra={'wireTableKey': '9'}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('WIRE_TABLE_KEY_MISMATCH', [item['code'] for item in report['errors']])

    def test_wire_table_key_missing_stays_missing(self):
        report = self.run_both([line(snapshot('A', extra={'wireTableKey': 'missing'}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'blocked')
        self.assertIn('WIRE_MISSING', [item['code'] for item in report['errors']])

    def test_client_frame_from_another_wire_is_failed(self):
        # 同 HP 但 frameKey/frameId 是别实体的 key：不能借来当这条 wire 的 frame。
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=wire_frame('observed', key='9')))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('FRAME_IDENTITY_MISMATCH', [item['code'] for item in report['errors']])

    def test_client_frame_delta_is_reported_as_fact(self):
        report = self.run_both([line(snapshot('A'))], [line(snapshot('B'))])
        delta = report['evidence']['latestFrameActorHp']['B']
        self.assertEqual(delta['status'], 'observed')
        self.assertEqual(delta['delta'], 0.0)
        self.assertEqual(report['evidence']['latestFrameActorHp']['A']['status'], 'not-applicable')

    # ---- 只有一端 / 没有 trace -----------------------------------------
    def test_only_host_is_blocked(self):
        self.space.write('A', [line(snapshot('A'))])
        report = self.analyze()
        self.assertEqual(report['status'], 'blocked')
        self.assertIn('NO_TRACE_SIDE',
                      [item['code'] for item in report['missing']['B']])

    def test_only_client_is_blocked(self):
        self.space.write('B', [line(snapshot('B'))])
        report = self.analyze()
        self.assertEqual(report['status'], 'blocked')

    def test_no_trace_at_all_is_blocked_not_pass(self):
        self.space.write('A', ['12.00 unrelated line'])
        self.space.write('B', ['12.00 BASHELLISK-JAM-HOST-SAMPLE sample=1 tc=1'])
        report = self.analyze()
        self.assertEqual(report['status'], 'blocked')
        self.assertEqual(report['errors'][0]['code'], 'NO_USABLE_TRACE')

    # ---- 缺字段 / 缺列表 / 多 actor ------------------------------------
    def test_missing_required_field_is_failed_not_blocked(self):
        broken = snapshot('A')
        del broken['selectedBar']
        report = self.run_both([line(broken)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertEqual(report['errors'][0]['code'], 'INVALID_REQUIRED')

    def test_missing_controllers_list_is_failed(self):
        broken = snapshot('A')
        del broken['controllers']
        report = self.run_both([line(broken)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertEqual(report['errors'][0]['code'], 'INVALID_REQUIRED')

    def test_multiple_target_actors_is_failed(self):
        report = self.run_both(
            [line(snapshot('A', actor='conflict', matches='2'))],
            [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('MULTIPLE_TARGET_ACTORS', [item['code'] for item in report['errors']])

    # ---- 错误 controller / 重复 healthref -------------------------------
    def test_wrong_controller_for_secondary_bar_is_failed(self):
        report = self.run_both([line(snapshot('A', extra={'usesSecondaryBossBar': '1'}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('CONTROLLER_CHOICE_MISMATCH', [item['code'] for item in report['errors']])

    def test_vertical_bar_selects_side_controller(self):
        report = self.run_both(
            [line(snapshot('A', choice='bossControllerSide',
                           extra={'usesVerticalBossBar': '1'}))],
            [line(snapshot('B', choice='bossControllerSide',
                           extra={'usesVerticalBossBar': '1'}))])
        self.assertEqual(report['status'], 'passed')

    def test_duplicate_health_reference_is_failed(self):
        report = self.run_both([line(snapshot('A', registration='duplicate', cross='duplicate'))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('DUPLICATE_HEALTH_REFERENCE', [item['code'] for item in report['errors']])

    def test_duplicate_controller_instance_is_failed(self):
        rows = snapshot('A')
        rows['controllers'][1] = controller('bossController2', present='present', matches='0')
        rows['controllers'][1]['instance'] = '101'
        rows['controllers'][1]['duplicateOf'] = 'bossController'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('DUPLICATE_CONTROLLER_INSTANCE',
                      [item['code'] for item in report['errors']])

    def test_negative_duplicate_controller_instance_is_failed(self):
        # Unity 可发负实例 id：两个在场 controller 同为 -1 是真重复。
        rows = snapshot('A')
        rows['controllers'][0]['instance'] = '-1'
        rows['controllers'][1] = controller('bossController2', present='present', matches='0')
        rows['controllers'][1]['instance'] = '-1'
        rows['controllers'][1]['duplicateOf'] = 'bossController'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('DUPLICATE_CONTROLLER_INSTANCE', [item['code'] for item in report['errors']])

    def test_negative_distinct_instances_are_not_duplicates(self):
        rows = snapshot('A')
        rows['controllers'][1] = controller('bossController2', present='present', matches='0')
        rows['controllers'][1]['instance'] = '-2'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'passed')

    def test_unselected_negative_instances_do_not_duplicate(self):
        # 两个未选 controller 同负实例：分析器自己按数值判定，不靠驱动 duplicateOf。
        rows = snapshot('A')
        rows['controllers'][1] = controller('bossController2', matches='0')
        rows['controllers'][1]['instance'] = '-7'
        rows['controllers'][2] = controller('bossControllerSide', matches='0')
        rows['controllers'][2]['instance'] = '-7'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('DUPLICATE_CONTROLLER_INSTANCE', [item['code'] for item in report['errors']])

    def test_unselected_positive_instances_with_dash_claim_stay_clean(self):
        # 同正数但驱动没标 duplicateOf 反而是反控：两侧读数不同就不是重复，标 '-' 也不矛盾。
        rows = snapshot('A')
        rows['controllers'][1] = controller('bossController2', matches='0')
        rows['controllers'][1]['instance'] = '202'
        rows['controllers'][2] = controller('bossControllerSide', matches='0')
        rows['controllers'][2]['instance'] = '203'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'passed')

    def test_duplicate_claim_with_different_instances_is_inconsistent(self):
        rows = snapshot('A')
        rows['controllers'][1] = controller('bossController2', matches='0')
        rows['controllers'][1]['instance'] = '102'
        rows['controllers'][1]['duplicateOf'] = 'bossController'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('CONTROLLER_DUPLICATE_CLAIM_INCONSISTENT',
                      [item['code'] for item in report['errors']])

    def test_registration_in_unselected_controller_is_failed(self):
        rows = snapshot('A')
        rows['controllers'][0] = controller('bossController', present='present', matches='0')
        rows['controllers'][1] = controller('bossController2', present='present', matches='1')
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('HEALTH_REGISTERED_ELSEWHERE',
                      [item['code'] for item in report['errors']])

    def test_health_registered_in_two_controllers_is_failed(self):
        rows = snapshot('A')
        rows['controllers'][1] = controller('bossController2', present='present', matches='1')
        rows['crossControllerStatus'] = 'duplicate'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('HEALTH_REGISTERED_IN_MULTIPLE_CONTROLLERS',
                      [item['code'] for item in report['errors']])

    def test_chosen_controller_absent_is_failed(self):
        rows = snapshot('A')
        rows['controllers'][0]['present'] = 'missing'
        report = self.run_both([line(rows)], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('CONTROLLER_SLOT_ABSENT', [item['code'] for item in report['errors']])

    # ---- B 缺 frame / 旧 frame -----------------------------------------
    def test_client_missing_frame_is_blocked(self):
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=wire_frame('missing')))])
        self.assertEqual(report['status'], 'blocked')
        self.assertIn('FRAME_MISSING', [item['code'] for item in report['errors']])

    # ---- 真实形状：status=missing 但已记录错绑的 frameKey/frameId -------------
    def test_real_shape_bad_frame_id_is_failed_not_partial(self):
        # 好 B 在前、真实坏 B 在后：旧分析器只记 FRAME_MISSING，结果降成 partial。
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B')), line(snapshot('B', frame=real_client_frame()))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('FRAME_IDENTITY_MISMATCH', [item['code'] for item in report['errors']])

    def test_real_shape_bad_then_good_cannot_wash_green(self):
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=real_client_frame())), line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('FRAME_IDENTITY_MISMATCH', [item['code'] for item in report['errors']])

    def test_real_shape_bad_only_client_is_failed(self):
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=real_client_frame()))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('FRAME_IDENTITY_MISMATCH', [item['code'] for item in report['errors']])

    def test_real_shape_non_numeric_frame_id_is_invalid(self):
        # 驱动显式 frame-id-mismatch: 而 id 不是合法 wire：身份非法，不是缺证。
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=real_client_frame(frame_id='junk')))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('FRAME_IDENTITY_INVALID', [item['code'] for item in report['errors']])

    def test_real_shape_missing_fields_alone_stay_blocked(self):
        # 真正没 frame（默认 missing/missing、无 key/id、reason 不是错绑）仍是缺证。
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=real_client_frame(
                                   key='missing', frame_id='missing', reason='no-frame-for-wire',
                                   health='missing', maximum='missing')) )])
        self.assertEqual(report['status'], 'blocked')
        self.assertIn('FRAME_MISSING', [item['code'] for item in report['errors']])

    def test_real_shape_unreadable_field_without_misbinding_is_missing(self):
        # 有字段读不到但不是错绑：legal wire0 的 frame 缺 age/HP，不能猜也不能补 0。
        report = self.run_both([line(snapshot('A', wire=0))],
                               [line(snapshot('B', wire=0, frame=wire_frame('observed', key='0', age='missing'))),
                                line(snapshot('B', wire=0))])
        self.assertEqual(report['status'], 'partial')
        self.assertIn('FRAME_AGE_MISSING', [item['code'] for item in report['errors']])

    def test_client_old_frame_is_preserved_as_age_not_judged(self):
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=wire_frame('observed', age='42.5')))])
        self.assertEqual(report['status'], 'passed')
        latest = report['sides']['B']['latest']
        self.assertEqual(latest['frameStatus'], 'observed')

    def test_host_frame_not_applicable_violation_fails(self):
        report = self.run_both([line(snapshot('A', frame=wire_frame('observed')))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('HOST_FRAME_NOT_APPLICABLE_VIOLATION',
                      [item['code'] for item in report['errors']])

    # ---- NaN / 重复 key / 坏 JSON / 坏必填 -----------------------------
    def test_nan_literal_is_rejected(self):
        report = self.run_both([line('{"schema":1,"issue":318,"phase":"end-of-frame",'
                                     '"role":"A","scope":"control","sample":1,"frame":1,'
                                     '"tc":1,"selectedBar":{},"wireFrame":{},"controllers":[],'
                                     '"currentHealth":NaN}', raw=True)],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('INVALID_JSON', [item['code'] for item in report['errors']])

    def test_duplicate_json_key_is_rejected(self):
        payload = json.dumps(snapshot('A'))[:-1] + ',"sample":2}'
        report = self.run_both([PREFIX + payload], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('INVALID_JSON', [item['code'] for item in report['errors']])

    def test_bad_json_is_rejected(self):
        report = self.run_both([PREFIX + '{"schema":1,"issue":318'], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('INVALID_JSON', [item['code'] for item in report['errors']])

    def test_bad_required_value_is_rejected(self):
        report = self.run_both([line(snapshot('A', extra={'phase': 'update'}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertEqual(report['errors'][0]['code'], 'INVALID_REQUIRED')

    def test_wire_out_of_range_is_rejected(self):
        report = self.run_both([line(snapshot('A', wire=70000))], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertEqual(report['errors'][0]['code'], 'INVALID_REQUIRED')

    def test_role_mismatch_is_rejected(self):
        report = self.run_both([line(snapshot('B'))], [line(snapshot('A'))])
        self.assertEqual(report['status'], 'failed')
        self.assertEqual(report['errors'][0]['code'], 'INVALID_REQUIRED')

    def test_wrong_target_guid_fails(self):
        report = self.run_both([line(snapshot('A', extra={'targetGuid': OTHER_GUID}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('TARGET_GUID_MISMATCH', [item['code'] for item in report['errors']])

    # ---- 颜色：真 Color 四数 0..1，junk/三数/nan/inf/超界不能伪装 observed ----
    def test_color_four_finite_unit_numbers_is_accepted(self):
        report = self.run_both([line(snapshot('A', extra={'selectedBar': segment(color='0.5,0.25,1,0.75')}))],
                               [line(snapshot('B'))])
        self.assertEqual(report['status'], 'passed')

    def test_color_junk_is_failed_not_observed(self):
        for junk in ('RGBA(1,1,1,1)', 'junk', '1,1,1', 'nan,0,0,1', 'inf,0,0,1', '1,1,1,2', '1,1,1,-0.5'):
            with self.subTest(color=junk):
                rows = snapshot('A')
                rows['selectedBar'] = segment(color=junk)
                report = self.run_both([line(rows)], [line(snapshot('B'))])
                self.assertEqual(report['status'], 'failed')
                self.assertIn('BAR_COLOR_VALUE_INVALID',
                              [item['code'] for item in report['errors']])

    def test_color_missing_stays_missing(self):
        rows = snapshot('A')
        rows['selectedBar'] = segment(color='missing(member:Color)')
        rows['selectedBar']['colorStatus'] = 'missing(member:Color)'
        report = self.run_both([line(rows), line(snapshot('A'))], [line(snapshot('B'))])
        self.assertEqual(report['status'], 'partial')
        self.assertIn('BAR_COLOR_MISSING', [item['code'] for item in report['errors']])

    # ---- 原生填充动画：FillAmount 不参与 HP 判定 ------------------------
    def test_native_fill_animation_is_not_judged_as_hp(self):
        rows = snapshot('B', fill='0.35')
        rows['controllers'][0]['animating'] = 'true'
        rows['controllers'][0]['targetPercent'] = '0.9'
        rows['selectedBar']['fillAmount'] = '0.35'
        rows['currentHealth'] = '90'
        report = self.run_both([line(snapshot('A'))], [line(rows)])
        self.assertEqual(report['status'], 'passed')
        observations = report['observations']['B']
        self.assertEqual(observations[0]['actor']['guid'], GUID)

    def test_host_health_equals_frame_health_but_no_atomic_claim(self):
        report = self.run_both([line(snapshot('A'))],
                               [line(snapshot('B', frame=wire_frame('observed', health='80')))])
        delta = report['evidence']['latestFrameActorHp']['B']
        self.assertEqual(delta['delta'], 10.0)
        self.assertEqual(report['status'], 'passed')

    # ---- 多好样本后坏样本不能洗绿 ---------------------------------------
    def test_good_samples_then_bad_sample_does_not_wash_green(self):
        rows = [line(snapshot('A')), line(snapshot('A')),
                line(snapshot('A', actor='conflict', matches='2'))]
        report = self.run_both(rows, [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')
        self.assertIn('MULTIPLE_TARGET_ACTORS', [item['code'] for item in report['errors']])

    def test_good_samples_then_invalid_line_does_not_wash_green(self):
        rows = [line(snapshot('A')), PREFIX + '{bad json']
        report = self.run_both(rows, [line(snapshot('B'))])
        self.assertEqual(report['status'], 'failed')

    # ---- 开关关闭：没有 trace 行 ---------------------------------------
    def test_switch_off_produces_no_trace_and_never_passes(self):
        self.space.write('A', ['12.00 BASHELLISK-BEGIN role=A product=x room=BashelliskRoom01'])
        self.space.write('B', ['12.00 BASHELLISK-BEGIN role=B product=x room=BashelliskRoom01'])
        report = self.analyze()
        self.assertEqual(report['status'], 'blocked')
        self.assertEqual(report['sides']['A']['traceLines'], 0)

    # ---- CLI：全新 --out / 已存在拒绝 --------------------------------
    def test_cli_negative_duplicate_instance_writes_json(self):
        # 公开 CLI：重复实例的 detail 曾是 set，json.dumps 抛 TypeError；现在必须是可序列化列表。
        rows = snapshot("A")
        rows["controllers"][1] = controller("bossController2", present="present", matches="0")
        rows["controllers"][1]["instance"] = "101"
        rows["controllers"][1]["duplicateOf"] = "bossController"
        self.space.write("A", [line(rows)])
        self.space.write("B", [line(snapshot("B"))])
        out = self.space.root / "duplicate-report.json"
        try:
            code = analyzer.main([str(self.space.root), "--out", str(out)])
            self.assertEqual(code, 1)
            report = json.loads(out.read_text(encoding="utf-8"))
            self.assertEqual(report["status"], "failed")
            self.assertIn("DUPLICATE_CONTROLLER_INSTANCE",
                          [item["code"] for item in report["errors"]])
        finally:
            if out.exists():
                out.unlink()

    def test_cli_writes_new_file_and_refuses_existing_out(self):
        self.space.write('A', [line(snapshot('A'))])
        self.space.write('B', [line(snapshot('B'))])
        # --out 落在本次合成工作目录内：分析器本身不写 local/ 或系统临时目录。
        out = self.space.root / 'report.json'
        try:
            code = analyzer.main([str(self.space.root), '--out', str(out)])
            self.assertEqual(code, 0)
            report = json.loads(out.read_text(encoding='utf-8'))
            self.assertEqual(report['status'], 'passed')
            again = analyzer.main([str(self.space.root), '--out', str(out)])
            self.assertEqual(again, 2)
        finally:
            if out.exists():
                out.unlink()


if __name__ == '__main__':
    unittest.main(verbosity=2)
