#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#318 蛇王（Bashellisk）真实血条只读量具的独立复算器（默认关闭的量具）。

本脚本只读两端夹具 `realplay.log` 里量具自己写下的单行
`BASHELLISK-BAR-TRACE {json}`，按契约复算"观察到了什么 / 缺了什么 / 哪里对不上"。
不启动游戏、不联网、不采信驱动自己的任何结论，也不产生像素或产品验收证据。

契约（每一行必须满足）：

  * 前缀唯一，行内只有一个 JSON 对象；重复 JSON key、`NaN`/`Infinity` 字面量、
    非法必填字段一律拒绝；
  * `phase` 必须是 `end-of-frame`——这是量具自己的采样点，**不**证明原生
    `LateUpdate` 在同一帧真的执行过；
  * `role` 必须与所在端一致（A/realplay.log 只允许 role=A，B 只允许 role=B），
    `targetGuid` 必须是本票目标 GUID；
  * `wireId` 要么是 0..65535 的十进制整数（0 合法），要么显式 missing——不能是别的东西；
  * 同一端出现第二个符合目标的 actor、同一 HealthHaver 在控制器里重复登记、
    三个原生 controller 指向同一实例、控制器选择与 `UsesVerticalBossBar` /
    `UsesSecondaryBossBar` 不符，都算身份/登记冲突，不许"择优"藏掉。

判定口径：

  * `blocked`：没有可用 trace 的端、整份输入全缺证、或关键身份/列表读数缺失；
  * `failed`：坏 JSON / 非法必填 / 非法 wire / 身份冲突 / 登记错位 / 两端实际读数互相矛盾；
  * `partial`：两端都有可用读数，但存在 `missing(...)` 证据缺口，且没有任何冲突；
  * `passed`：两端都完整观察到、且没有冲突。它只描述**这份输入**的有限只读分类。

明确不做的事：

  * 不按序号、不按接近的 `tc` 推断两端"同一时刻"，不改用任何延迟阈值；
  * 不比 `FillAmount` 与 HP 比例（原生有 1.5 s 填充动画），因此不会因动画期误判 HP；
  * `productAcceptance` / `pixelAcceptance` / `issueClosureEligible` 恒为 false。

入口：

    python -I -B -X utf8 tests/analyze_bashellisk_bossbar.py <run 目录> --out <全新 JSON 文件>

`<run 目录>` 下读取 `A/realplay.log` 与 `B/realplay.log`。`--out` 指向的文件必须不存在；
脚本不写 `local/`、不写系统临时目录、不创建缓存或临时运行副本。

退出码：passed=0 failed=1 blocked=2（partial 与 failed 同为 1，避免脚本把缺口当通过）。
"""
import argparse
import json
import math
import sys
from pathlib import Path

TARGET_GUID = 'da797878d215453abba824ff902e21b4'
PREFIX = 'BASHELLISK-BAR-TRACE '
PHASE = 'end-of-frame'
SCHEMA = 1
ISSUE = 318
MAX_WIRE = 65535
SIDES = ('A', 'B')
CONTROLLER_SLOTS = ('bossController', 'bossController2', 'bossControllerSide')
REQUIRED_INTS = ('schema', 'issue', 'sample', 'frame', 'tc')
REQUIRED_STRINGS = ('phase', 'role', 'scope', 'targetGuid', 'actorStatus',
                    'healthStatus', 'registrationStatus', 'controllerChoice')
REQUIRED_OBJECTS = ('selectedBar', 'wireFrame')
REQUIRED_LISTS = ('controllers',)


class Invalid(Exception):
    """输入行违反契约：不是"缺读数"，而是这条证据不可用。"""


def _pairs(pairs):
    seen = {}
    for key, value in pairs:
        if key in seen:
            raise Invalid('duplicate-key:' + str(key))
        seen[key] = value
    return seen


def _constant(text):
    raise Invalid('non-finite-literal:' + text)


def parse_payload(payload):
    return json.loads(payload, object_pairs_hook=_pairs, parse_constant=_constant)


def as_instance(value):
    """controller 实例 id：合法非零 int（含负数）。读不到或不合法返回 None，不是 0。"""
    if is_missing(value):
        return None
    if isinstance(value, bool):
        return None
    if isinstance(value, int):
        instance = value
    elif isinstance(value, float) and value.is_integer():
        instance = int(value)
    elif isinstance(value, str) and value.strip().lstrip('-').isdigit():
        instance = int(value.strip(), 10)
    else:
        return None
    return None if instance == 0 else instance


def is_color_rgba(value):
    """真 Color 输出：恰 4 个逗号分隔、有限、0..1 的数值。"""
    if not isinstance(value, str):
        return False
    parts = value.split(',')
    if len(parts) != 4:
        return False
    numbers = []
    for part in parts:
        token = part.strip()
        if not token:
            return False
        try:
            number = float(token)
        except ValueError:
            return False
        if not math.isfinite(number) or number < 0.0 or number > 1.0:
            return False
        numbers.append(number)
    return len(numbers) == 4


def is_missing(value):
    """量具把读不到的字段写成 `missing(...)` / `not-applicable(...)` 字符串。"""
    if value is None:
        return True
    if isinstance(value, str):
        return value.startswith('missing') or value.startswith('not-applicable')
    return False


def as_wire(value):
    """0..65535 合法；显式 missing 返回 None；其它一律 Invalid。"""
    if is_missing(value):
        return None
    if isinstance(value, bool):
        raise Invalid('wire-not-int')
    if isinstance(value, int):
        wire = value
    elif isinstance(value, float) and value.is_integer():
        wire = int(value)
    elif isinstance(value, str) and value.strip().isdigit():
        wire = int(value.strip(), 10)
    else:
        raise Invalid('wire-not-int')
    if wire < 0 or wire > MAX_WIRE:
        raise Invalid('wire-out-of-range:%d' % wire)
    return wire


def as_number(value):
    if is_missing(value):
        return None
    if isinstance(value, bool):
        return None
    if isinstance(value, (int, float)):
        return float(value) if math.isfinite(value) else None
    if isinstance(value, str):
        try:
            number = float(value)
        except ValueError:
            return None
        return number if math.isfinite(number) else None
    return None


def label(side, line):
    return {'side': side, 'file': side + '/realplay.log', 'line': line}


def read_side(run_dir, side):
    """按原行号读入该端的 trace 行；同时保留解析失败的行作为最小证据。"""
    path = Path(run_dir) / side / 'realplay.log'
    result = {'path': str(path), 'exists': path.is_file(), 'rows': [], 'invalid': []}
    if not result['exists']:
        return result
    text = path.read_text(encoding='utf-8', errors='replace')
    for index, raw in enumerate(text.splitlines(), start=1):
        line = raw.strip()
        position = line.find(PREFIX)
        if position < 0:
            continue
        payload = line[position + len(PREFIX):].strip()
        try:
            snapshot = parse_payload(payload)
        except Invalid as error:
            result['invalid'].append({'code': 'INVALID_JSON', 'detail': str(error),
                                      **label(side, index)})
            continue
        except ValueError as error:
            result['invalid'].append({'code': 'INVALID_JSON', 'detail': str(error),
                                      **label(side, index)})
            continue
        if not isinstance(snapshot, dict):
            result['invalid'].append({'code': 'INVALID_JSON', 'detail': 'not-an-object',
                                      **label(side, index)})
            continue
        try:
            validate(snapshot, side)
        except Invalid as error:
            result['invalid'].append({'code': 'INVALID_REQUIRED', 'detail': str(error),
                                      **label(side, index)})
            continue
        result['rows'].append({'line': index, 'snapshot': snapshot})
    return result


def validate(snapshot, side):
    for name in REQUIRED_INTS:
        value = snapshot.get(name)
        if not isinstance(value, int) or isinstance(value, bool):
            raise Invalid('field:' + name + ':not-int')
    for name in REQUIRED_STRINGS:
        if not isinstance(snapshot.get(name), str):
            raise Invalid('field:' + name + ':not-string')
    for name in REQUIRED_OBJECTS:
        if not isinstance(snapshot.get(name), dict):
            raise Invalid('field:' + name + ':not-object')
    for name in REQUIRED_LISTS:
        if not isinstance(snapshot.get(name), list):
            raise Invalid('field:' + name + ':not-list')
    if snapshot['schema'] != SCHEMA:
        raise Invalid('field:schema:%r' % snapshot['schema'])
    if snapshot['issue'] != ISSUE:
        raise Invalid('field:issue:%r' % snapshot['issue'])
    if snapshot['phase'] != PHASE:
        raise Invalid('field:phase:%r' % snapshot['phase'])
    if snapshot['role'] != side:
        raise Invalid('field:role:%r-not-this-side' % snapshot['role'])
    if snapshot['scope'] not in ('forced', 'control'):
        raise Invalid('field:scope:%r' % snapshot['scope'])
    as_wire(snapshot.get('wireId'))


def evaluate_side(side, reading):
    """单端分类：完整观察、缺证、异常、登记错位，以及最新 frame 与 actor HP 的一手读数。"""
    report = {
        'side': side, 'file': reading['path'], 'fileExists': reading['exists'],
        'traceLines': len(reading['rows']), 'invalidLines': len(reading['invalid']),
        'observations': [], 'missing': [], 'anomalies': [], 'registration': [],
        'usable': 0, 'latest': None, 'latestFrameActorHp': {'status': 'missing(no-sample)'},
    }
    if not reading['exists']:
        report['missing'].append({'code': 'NO_TRACE_SIDE', 'detail': 'realplay.log missing',
                                  **label(side, 0)})
        return report
    if not reading['rows']:
        report['missing'].append({'code': 'NO_TRACE_SIDE', 'detail': 'no BASHELLISK-BAR-TRACE line',
                                  **label(side, 0)})
        return report
    for row in reading['rows']:
        snapshot = row['snapshot']
        line = row['line']
        entry = {'sample': snapshot['sample'], 'frame': snapshot['frame'], 'tc': snapshot['tc'],
                 'scope': snapshot['scope']}
        usable = True
        if snapshot['targetGuid'] != TARGET_GUID:
            if is_missing(snapshot['targetGuid']):
                # 目标 GUID 读不到是缺证，不是"读到了别的 GUID"。
                report['missing'].append({'code': 'TARGET_GUID_MISSING',
                                          'detail': snapshot['targetGuid'],
                                          **entry, **label(side, line)})
            else:
                report['anomalies'].append({'code': 'TARGET_GUID_MISMATCH',
                                            'detail': snapshot['targetGuid'],
                                            **entry, **label(side, line)})
            usable = False
        room_match = snapshot.get('roomMatch')
        if room_match == 'mismatch':
            report['anomalies'].append({'code': 'ROOM_MISMATCH',
                                        'detail': '%s!=%s' % (snapshot.get('room'), snapshot.get('targetRoom')),
                                        **entry, **label(side, line)})
            usable = False
        elif is_missing(room_match):
            report['missing'].append({'code': 'ROOM_MATCH_MISSING', **entry, **label(side, line)})
        actor_status = snapshot['actorStatus']
        actor_detail = {'actorStatus': actor_status,
                        'targetActorMatches': snapshot.get('targetActorMatches'),
                        'actorReason': snapshot.get('actorReason')}
        if actor_status == 'conflict' or _count(snapshot.get('targetActorMatches')) > 1:
            report['anomalies'].append({'code': 'MULTIPLE_TARGET_ACTORS',
                                        'detail': actor_detail, **entry, **label(side, line)})
            usable = False
        elif actor_status == 'bound':
            report['observations'].append({'actor': {'guid': snapshot.get('actorGuid'),
                                                     'instance': snapshot.get('actorInstance'),
                                                     'parentRoom': snapshot.get('actorParentRoom'),
                                                     'blackPhantom': snapshot.get('actorIsBlackPhantom'),
                                                     'forceBlackPhantom': snapshot.get('actorForceBlackPhantom')},
                                            'wire': {'status': snapshot.get('wireStatus'),
                                                     'wireId': snapshot.get('wireId'),
                                                     'tableKey': snapshot.get('wireTableKey')},
                                            **entry, **label(side, line)})
        else:
            report['missing'].append({'code': 'ACTOR_MISSING', 'detail': actor_detail,
                                      **entry, **label(side, line)})
            usable = False
        if actor_status in ('bound', 'observed'):
            # wire 身份必须是实际匹配到的 enemyStates key：表键有效且等于 wireId，来源必须写
            # enemyStates.key。缺证据保缺证；来源错或数值矛盾是 hard failed，不降格、不择优。
            absent = [name for name, value in (('wireId', snapshot.get('wireId')),
                                               ('wireTableKey', snapshot.get('wireTableKey')),
                                               ('wireIdSource', snapshot.get('wireIdSource')))
                      if is_missing(value)]
            if absent:
                report['missing'].append({'code': 'WIRE_MISSING', 'detail': absent,
                                          **entry, **label(side, line)})
                usable = False
            else:
                try:
                    wire_value = as_wire(snapshot.get('wireId'))
                    table_key = as_wire(snapshot.get('wireTableKey'))
                except Invalid as error:
                    report['anomalies'].append({'code': 'WIRE_TABLE_KEY_INVALID',
                                                'detail': str(error),
                                                **entry, **label(side, line)})
                    usable = False
                else:
                    if snapshot.get('wireIdSource') != 'enemyStates.key':
                        report['anomalies'].append({'code': 'WIRE_SOURCE_INVALID',
                                                    'detail': snapshot.get('wireIdSource'),
                                                    **entry, **label(side, line)})
                        usable = False
                    if wire_value is None or table_key is None or wire_value != table_key:
                        report['anomalies'].append({
                            'code': 'WIRE_TABLE_KEY_MISMATCH',
                            'detail': {'wireId': snapshot.get('wireId'),
                                       'wireTableKey': snapshot.get('wireTableKey')},
                            **entry, **label(side, line)})
                        usable = False
        health_status = snapshot['healthStatus']
        if health_status == 'observed':
            if is_missing(snapshot.get('currentHealth')) or is_missing(snapshot.get('maximumHealth')):
                # 声称 observed 却没有可用 HP 是自相矛盾：不能降格成"缺证"。
                report['anomalies'].append({'code': 'HP_STATUS_VALUE_CONFLICT',
                                            'detail': {'current': snapshot.get('currentHealth'),
                                                       'maximum': snapshot.get('maximumHealth')},
                                            **entry, **label(side, line)})
                usable = False
        elif not is_missing(health_status) and health_status != 'observed':
            report['anomalies'].append({'code': 'HEALTH_STATUS_INVALID',
                                        'detail': health_status, **entry, **label(side, line)})
        else:
            report['missing'].append({'code': 'HEALTH_MISSING', 'detail': health_status,
                                      **entry, **label(side, line)})
        selected = snapshot.get('selectedBar') or {}
        for name in ('fillAmount', 'opacity'):
            if is_missing(selected.get(name)):
                report['missing'].append({'code': 'BAR_FIELD_MISSING', 'field': name,
                                          **entry, **label(side, line)})
        if is_missing(selected.get('colorRgba')) or selected.get('colorStatus') != 'observed':
            report['missing'].append({'code': 'BAR_COLOR_MISSING',
                                      'detail': selected.get('colorStatus'),
                                      **entry, **label(side, line)})
        elif not is_color_rgba(selected.get('colorRgba')):
            # 声称 observed 却不是一个真 Color 的四数读数（RGBA(...)/垃圾/三数/nan/inf/超界）
            # 是自相矛盾，不能降格成缺证。
            report['anomalies'].append({'code': 'BAR_COLOR_VALUE_INVALID',
                                        'detail': selected.get('colorRgba'),
                                        **entry, **label(side, line)})
            usable = False
        if is_missing(snapshot.get('barSpritesCount')):
            report['missing'].append({'code': 'BAR_SPRITES_MISSING', **entry, **label(side, line)})
        if not snapshot.get('controllers'):
            report['missing'].append({'code': 'CONTROLLER_SLOTS_MISSING', **entry, **label(side, line)})
        derived_dupes = _derived_duplicates(snapshot)
        if derived_dupes:
            # 分析器自己从在场槽位的 instance 读数去重，不采信驱动 duplicateOf 汇总。
            report['anomalies'].append({'code': 'DUPLICATE_CONTROLLER_INSTANCE',
                                        'detail': sorted(derived_dupes),
                                        **entry, **label(side, line)})
            usable = False
        for slot in snapshot.get('controllers') or []:
            if not isinstance(slot, dict):
                report['anomalies'].append({'code': 'CONTROLLER_SLOT_INVALID',
                                            'detail': 'not-object', **entry, **label(side, line)})
                continue
            claimed = slot.get('duplicateOf')
            if slot.get('present') == 'present' and claimed not in (None, '-', 'missing'):
                pair = tuple(sorted((str(slot.get('slot')), str(claimed))))
                if pair not in derived_dupes:
                    # 声称重复但两侧 instance 读数并不相同：矛盾，不能当成"没有重复"。
                    report['anomalies'].append({'code': 'CONTROLLER_DUPLICATE_CLAIM_INCONSISTENT',
                                                'detail': '%s duplicateOf %s' % (slot.get('slot'), claimed),
                                                **entry, **label(side, line)})
                    usable = False
            matches = _count(slot.get('targetHealthMatches'))
            if matches > 1:
                report['anomalies'].append({'code': 'DUPLICATE_HEALTH_REFERENCE',
                                            'detail': {'slot': slot.get('slot'), 'matches': matches},
                                            **entry, **label(side, line)})
                usable = False
            elif slot.get('present') == 'present' and is_missing(slot.get('targetHealthMatches')):
                # 槽位在场但登记表读不到：这是缺证，不能当作"没有登记"。
                report['missing'].append({'code': 'HAVERS_MISSING',
                                          'detail': {'slot': slot.get('slot'),
                                                     'haversStatus': slot.get('haversStatus')},
                                          **entry, **label(side, line)})
        registration_status = snapshot['registrationStatus']
        cross = snapshot.get('crossControllerStatus')
        choice = snapshot.get('controllerChoice')
        derived = _derived_registration(snapshot)
        # 选中的槽位必须真的在场：选到空 controller 不能当成"读到了这本血条"。
        chosen = [slot for slot in (snapshot.get('controllers') or [])
                  if isinstance(slot, dict) and slot.get('slot') == choice] if not is_missing(choice) else []
        chosen_absent = (not is_missing(choice)) and (not chosen or chosen[0].get('present') != 'present')
        if chosen_absent:
            report['registration'].append({'code': 'CONTROLLER_SLOT_ABSENT',
                                           'detail': {'slot': choice,
                                                      'present': None if not chosen
                                                      else chosen[0].get('present')},
                                           **entry, **label(side, line)})
            usable = False
            derived = None
        if registration_status == 'duplicate':
            # 驱动自己在选中的 controller 里数到同一个 HealthHaver 被登记多次：fail closed。
            report['anomalies'].append({'code': 'DUPLICATE_HEALTH_REFERENCE',
                                        'detail': snapshot.get('registrationReason'),
                                        **entry, **label(side, line)})
            usable = False
        if derived is not None:
            # 登记以三个 controller 自己的 `m_healthHavers` 命中数为准；驱动写的汇总与它不符时
            # 记为登记错位，不采信任一方的"看起来正常"。
            claimed = {'single': 1, 'unregistered': 0, 'duplicate': 2}.get(cross)
            if claimed is not None and claimed != len(derived['hits']):
                report['registration'].append({
                    'code': 'REGISTRATION_CLAIM_INCONSISTENT',
                    'detail': {'claimed': cross, 'derived': derived['hits']},
                    **entry, **label(side, line)})
            if len(derived['hits']) > 1:
                report['registration'].append({'code': 'HEALTH_REGISTERED_IN_MULTIPLE_CONTROLLERS',
                                               'detail': {'derived': derived['hits'],
                                                          'controllers': snapshot.get('crossControllerDetail')},
                                               **entry, **label(side, line)})
                usable = False
            elif not derived['hits']:
                report['registration'].append({'code': 'HEALTH_NOT_REGISTERED',
                                               'detail': {'registration': registration_status,
                                                          'crossController': cross,
                                                          'derived': derived},
                                               **entry, **label(side, line)})
                usable = False
            elif not is_missing(choice) and choice in CONTROLLER_SLOTS and derived['hits'] != [choice]:
                # 命中的是别的槽位：选中的那个不是"这本血条真正注册的地方"。
                report['registration'].append({'code': 'HEALTH_REGISTERED_ELSEWHERE',
                                               'detail': {'chosen': choice,
                                                          'derived': derived['hits']},
                                               **entry, **label(side, line)})
                usable = False
        elif registration_status == 'unregistered' or cross == 'unregistered':
            report['registration'].append({'code': 'HEALTH_NOT_REGISTERED',
                                           'detail': {'registration': registration_status,
                                                      'crossController': cross},
                                           **entry, **label(side, line)})
            usable = False
        elif cross == 'duplicate':
            report['registration'].append({'code': 'HEALTH_REGISTERED_IN_MULTIPLE_CONTROLLERS',
                                           'detail': snapshot.get('crossControllerDetail'),
                                           **entry, **label(side, line)})
            usable = False
        elif is_missing(registration_status) or is_missing(cross):
            report['missing'].append({'code': 'REGISTRATION_MISSING',
                                      'detail': {'registration': registration_status,
                                                 'crossController': cross},
                                      **entry, **label(side, line)})
            usable = False
        if not is_missing(choice) and choice not in CONTROLLER_SLOTS:
            report['registration'].append({'code': 'CONTROLLER_SLOT_UNKNOWN', 'detail': choice,
                                           **entry, **label(side, line)})
            usable = False
        expected = _expected_controller(snapshot)
        if expected and not is_missing(choice) and choice != expected:
            report['registration'].append({'code': 'CONTROLLER_CHOICE_MISMATCH',
                                           'detail': 'chose %s expected %s' % (choice, expected),
                                           **entry, **label(side, line)})
            usable = False
        elif not is_missing(choice):
            # 选中的槽位必须真的存在：不能选到一个空 controller 还当成"读到了血条"。
            chosen = [slot for slot in (snapshot.get('controllers') or [])
                      if isinstance(slot, dict) and slot.get('slot') == choice]
            if not chosen or chosen[0].get('present') != 'present':
                report['registration'].append({'code': 'CONTROLLER_SLOT_ABSENT',
                                               'detail': {'slot': choice,
                                                          'present': None if not chosen
                                                          else chosen[0].get('present')},
                                               **entry, **label(side, line)})
                usable = False
        frame_row = snapshot.get('wireFrame') or {}
        frame_status = frame_row.get('status')
        if side == 'A':
            if frame_status != 'not-applicable':
                report['anomalies'].append({'code': 'HOST_FRAME_NOT_APPLICABLE_VIOLATION',
                                            'detail': frame_status, **entry, **label(side, line)})
                usable = False
        else:
            # 消费端身份检查：任何 B 样本只要已经记录了 frameKey/frameId，就必须与本端真 wire
            # 相符，而不管 wireFrame.status 是 observed 还是 missing。驱动在 status=missing 时
            # 也会把错绑的 key/id 原样写出（reason=frame-id-mismatch:<frame.id>，
            # frameKey=<enemyStates.key>，frameId=<frame.id>），只认 observed 会漏掉真实形状。
            recorded = {name: frame_row.get(name) for name in ('frameKey', 'frameId')}
            present = {name: value for name, value in recorded.items() if not is_missing(value)}
            reason_text = frame_row.get('reason')
            reason_text = reason_text if isinstance(reason_text, str) else ''
            identity_invalid = None
            if reason_text.startswith('frame-id-mismatch:'):
                # 驱动显式说 frame.id 与 wire 不同；只有 id 本身不是合法 wire 格式才是 INVALID。
                claimed = reason_text[len('frame-id-mismatch:'):].strip()
                if claimed and not is_missing(claimed):
                    try:
                        as_wire(claimed)
                    except Invalid as error:
                        identity_invalid = {'reason': reason_text, 'error': str(error), **recorded}
            if identity_invalid is not None:
                report['anomalies'].append({'code': 'FRAME_IDENTITY_INVALID',
                                            'detail': identity_invalid, **entry, **label(side, line)})
                usable = False
            elif present:
                try:
                    wire_own = as_wire(snapshot.get('wireId'))
                    recorded_wires = {name: as_wire(value) for name, value in present.items()}
                except Invalid as error:
                    report['anomalies'].append({'code': 'FRAME_IDENTITY_INVALID',
                                                'detail': {'error': str(error), **recorded},
                                                **entry, **label(side, line)})
                    usable = False
                else:
                    # 真 wire 自己读不到是缺证（前面已记 WIRE_MISSING），不据此硬判矛盾。
                    if wire_own is not None and any(value != wire_own for value in recorded_wires.values()):
                        report['anomalies'].append({
                            'code': 'FRAME_IDENTITY_MISMATCH',
                            'detail': {'wireId': snapshot.get('wireId'), **recorded},
                            **entry, **label(side, line)})
                        usable = False
            if frame_status == 'observed':
                if is_missing(frame_row.get('health')) or is_missing(frame_row.get('maximum')):
                    report['missing'].append({'code': 'FRAME_HP_MISSING',
                                              'detail': {'health': frame_row.get('health'),
                                                         'maximum': frame_row.get('maximum')},
                                              **entry, **label(side, line)})
                if is_missing(frame_row.get('ageSeconds')):
                    report['missing'].append({'code': 'FRAME_AGE_MISSING', **entry, **label(side, line)})
                    usable = False
                absent = [name for name in ('frameKey', 'frameId') if is_missing(frame_row.get(name))]
                if absent:
                    report['missing'].append({'code': 'FRAME_IDENTITY_MISSING', 'detail': absent,
                                              **entry, **label(side, line)})
                    usable = False
            elif frame_status == 'not-applicable':
                report['anomalies'].append({'code': 'CLIENT_FRAME_NOT_APPLICABLE',
                                            'detail': frame_status, **entry, **label(side, line)})
                usable = False
            else:
                report['missing'].append({'code': 'FRAME_MISSING', 'detail': frame_status,
                                          **entry, **label(side, line)})
                usable = False
        if usable:
            report['usable'] += 1
        report['latest'] = {'sample': snapshot['sample'], 'frame': snapshot['frame'],
                            'tc': snapshot['tc'], 'line': line,
                            'wireId': snapshot.get('wireId'),
                            'registration': registration_status,
                            'frameStatus': frame_status}
        report['latestFrameActorHp'] = _frame_actor_delta(side, snapshot, line)
    if report['latest'] is None:
        report['missing'].append({'code': 'NO_USABLE_SAMPLE', **label(side, 0)})
    return report


def _derived_duplicates(snapshot):
    """从三个在场 controller 自己的 instance 数值去重，不采信驱动写的 duplicateOf 汇总。

    只比较合法非零实例 id（负数合法）；任一侧读不到就跳过，不把"读不到"当成相同。
    返回 {(slotA, slotB), ...}，槽位名按字典序。
    """
    seen = {}
    pairs = set()
    for slot in snapshot.get('controllers') or []:
        if not isinstance(slot, dict) or slot.get('present') != 'present':
            continue
        instance = as_instance(slot.get('instance'))
        if instance is None:
            continue
        if instance in seen:
            pairs.add(tuple(sorted((seen[instance], str(slot.get('slot'))))))
        else:
            seen[instance] = str(slot.get('slot'))
    return pairs


def _derived_registration(snapshot):
    """从三个 controller 自己的 `targetHealthMatches` 推出实际登记槽位。

    任何一个在场槽位读不到（`missing(...)`）就返回 None：那是缺证，不能当作 0 得出"没登记"。
    """
    slots = snapshot.get('controllers') or []
    if not slots or snapshot.get('uiRootStatus') != 'present':
        # 没有 UI root 时三个槽位都读不到：这是缺证，不是"没有登记"。
        return None
    present = []
    hits = []
    for slot in slots:
        if not isinstance(slot, dict) or slot.get('present') != 'present':
            continue
        value = slot.get('targetHealthMatches')
        if is_missing(value):
            return None
        present.append(slot.get('slot'))
        if _count(value) > 0:
            hits.append(slot.get('slot'))
    return {'present': present, 'hits': hits}


def _expected_controller(snapshot):
    """`UsesVerticalBossBar` / `UsesSecondaryBossBar` 决定命中哪个原生 controller。"""
    vertical = snapshot.get('usesVerticalBossBar')
    secondary = snapshot.get('usesSecondaryBossBar')
    if is_missing(vertical) or is_missing(secondary):
        return None
    if vertical == '1':
        return 'bossControllerSide'
    if secondary == '1':
        return 'bossController2'
    return 'bossController'


def _frame_actor_delta(side, snapshot, line):
    """最新 frame 的 health 与同一端 actor 当前 HP 的差；只报事实，不当同刻因果。"""
    if side == 'A':
        return {'status': 'not-applicable', 'reason': 'host-has-no-incoming-frame'}
    frame = snapshot.get('wireFrame') or {}
    if frame.get('status') != 'observed':
        return {'status': 'missing', 'reason': 'frame:' + str(frame.get('status')), **label(side, line)}
    frame_health = as_number(frame.get('health'))
    actor_health = as_number(snapshot.get('currentHealth'))
    if frame_health is None or actor_health is None:
        return {'status': 'missing', 'reason': 'non-finite-or-absent-hp', **label(side, line)}
    return {'status': 'observed', 'frameHealth': frame_health, 'actorCurrentHealth': actor_health,
            'delta': actor_health - frame_health, **label(side, line)}


def _count(value):
    if isinstance(value, bool):
        return 0
    if isinstance(value, int):
        return value
    if isinstance(value, str) and value.strip().isdigit():
        return int(value.strip(), 10)
    return 0


def compare_sides(report, sides):
    """两端实际读数的一致性：只比较契约字段，不按序号/近 tc 拼"同一时刻"。"""
    if not all(sides[side]['usable'] > 0 for side in SIDES):
        return
    wires = {}
    for side in SIDES:
        values = set()
        for entry in sides[side]['observations']:
            try:
                wire = as_wire(entry['wire']['wireId'])
            except Invalid:
                continue
            if wire is not None:
                values.add(wire)
        wires[side] = sorted(values)
    if wires['A'] and wires['B'] and wires['A'] != wires['B']:
        report['anomalies'].append({'code': 'WIRE_MISMATCH',
                                    'detail': 'A=%s B=%s' % (wires['A'], wires['B'])})
    report['evidence']['wires'] = wires
    scopes = {side: sorted({entry['scope'] for entry in sides[side]['observations']}) for side in SIDES}
    report['evidence']['scopes'] = scopes


def analyze(run_dir, readings):
    report = {
        'schema': 1, 'issue': ISSUE, 'kind': 'bashellisk-bossbar-readonly',
        'productAcceptance': False, 'pixelAcceptance': False, 'issueClosureEligible': False,
        'status': 'blocked', 'sides': {}, 'observations': {}, 'missing': {}, 'anomalies': [],
        'registration': {}, 'evidence': {}, 'boundaries': [
            '只读两端夹具日志的 BASHELLISK-BAR-TRACE 单行 JSON；不启动游戏、不产生产品证据',
            'phase=end-of-frame 只标记量具自己的采样点，不证明原生 LateUpdate 在本帧执行',
            'FillAmount 与 HP 比例不作比较（原生有 1.5 s 填充动画）',
            '不按序号或接近的 tc 推断两端同一时刻，也不设延迟阈值',
            'missing(...) 是缺证，不是 0；缺证的端一律不能算通过',
        ],
    }
    sides = {}
    for side in SIDES:
        sides[side] = evaluate_side(side, readings[side])
        report['sides'][side] = {name: sides[side][name] for name in
                                 ('side', 'file', 'fileExists', 'traceLines', 'invalidLines',
                                  'usable', 'latest', 'latestFrameActorHp')}
        report['observations'][side] = sides[side]['observations']
        report['missing'][side] = sides[side]['missing']
        report['registration'][side] = sides[side]['registration']
        report['anomalies'].extend(sides[side]['anomalies'])
    for side in SIDES:
        report['anomalies'].extend(readings[side]['invalid'])
    compare_sides(report, sides)
    report['evidence']['latestFrameActorHp'] = {side: sides[side]['latestFrameActorHp'] for side in SIDES}
    report['evidence']['usableSamples'] = {side: sides[side]['usable'] for side in SIDES}
    # 坏 JSON / 非法必填 / 身份冲突 / 登记错位优先：这类输入不能被降格成"缺证 blocked"。
    findings = list(report['anomalies'])
    for side in SIDES:
        findings.extend(sides[side]['registration'])
    hard = [item for item in findings if item['code'] in HARD_CODES]
    if hard:
        report['status'] = 'failed'
        report['errors'] = hard
        return report
    if not any(sides[side]['usable'] for side in SIDES):
        report['errors'] = [{'code': 'NO_USABLE_TRACE', 'detail':
                             {side: sides[side]['traceLines'] for side in SIDES}}]
        report['status'] = 'blocked'
        return report
    # 任一端没有任何可用样本就是 blocked：这一端等于没读到，不能算"两侧都观察到了"。
    unread = [side for side in SIDES if not sides[side]['usable']]
    if unread:
        reasons = []
        for side in unread:
            for item in sides[side]['missing']:
                reasons.append({**item, 'code': item['code']})
            if not sides[side]['missing']:
                reasons.append({'code': 'NO_USABLE_SAMPLE', **label(side, 0)})
        report['status'] = 'blocked'
        report['errors'] = ([{'code': 'SIDE_NOT_READ', 'side': side, 'detail': reasons}
                             for side in unread] + reasons)
        return report
    soft = [item for side in SIDES for item in sides[side]['missing']]
    if soft:
        report['status'] = 'partial'
        report['errors'] = [{'code': 'PARTIAL_EVIDENCE', 'detail': item['code'], **item}
                            for item in soft]
        return report
    report['status'] = 'passed'
    report['errors'] = []
    return report


# 这些异常让整份输入不可用（不是"缺读数"，而是读数自相矛盾或登记错位）。
HARD_CODES = frozenset((
    'INVALID_JSON', 'INVALID_REQUIRED', 'TARGET_GUID_MISMATCH', 'ROOM_MISMATCH',
    'MULTIPLE_TARGET_ACTORS', 'DUPLICATE_HEALTH_REFERENCE', 'DUPLICATE_CONTROLLER_INSTANCE',
    'CONTROLLER_SLOT_UNKNOWN', 'CONTROLLER_CHOICE_MISMATCH', 'CONTROLLER_SLOT_ABSENT',
    'HEALTH_STATUS_INVALID', 'HP_STATUS_VALUE_CONFLICT',
    'HOST_FRAME_NOT_APPLICABLE_VIOLATION', 'CLIENT_FRAME_NOT_APPLICABLE', 'WIRE_MISMATCH',
    'WIRE_TABLE_KEY_INVALID', 'WIRE_TABLE_KEY_MISMATCH', 'WIRE_SOURCE_INVALID',
    'FRAME_IDENTITY_INVALID', 'FRAME_IDENTITY_MISMATCH', 'BAR_COLOR_VALUE_INVALID',
    'CONTROLLER_DUPLICATE_CLAIM_INCONSISTENT',
    'HEALTH_NOT_REGISTERED', 'HEALTH_REGISTERED_IN_MULTIPLE_CONTROLLERS',
    'HEALTH_REGISTERED_ELSEWHERE', 'REGISTRATION_CLAIM_INCONSISTENT',
))


def main(argv=None):
    parser = argparse.ArgumentParser(description='Recompute the #318 Bashellisk boss bar trace (read-only).')
    parser.add_argument('run_directory', help='run directory containing A/ and B/ realplay.log')
    parser.add_argument('--out', required=True, help='new JSON file; must not exist')
    args = parser.parse_args(argv)
    out = Path(args.out)
    if out.exists():
        sys.stderr.write('refuse: --out already exists: %s\n' % out)
        return 2
    if not Path(args.run_directory).is_dir():
        sys.stderr.write('refuse: run directory missing: %s\n' % args.run_directory)
        return 2
    try:
        readings = {side: read_side(args.run_directory, side) for side in SIDES}
        report = analyze(args.run_directory, readings)
    except Invalid as error:
        report = {'schema': 1, 'issue': ISSUE, 'status': 'failed', 'productAcceptance': False,
                  'pixelAcceptance': False, 'issueClosureEligible': False,
                  'errors': [{'code': 'INVALID_INPUT', 'detail': str(error)}]}
    out.write_text(json.dumps(report, ensure_ascii=False, indent=2, allow_nan=False) + '\n',
                   encoding='utf-8')
    print('status=%s out=%s' % (report['status'], out))
    return {'passed': 0, 'failed': 1, 'partial': 1, 'blocked': 2}.get(report['status'], 2)


if __name__ == '__main__':
    sys.exit(main())
