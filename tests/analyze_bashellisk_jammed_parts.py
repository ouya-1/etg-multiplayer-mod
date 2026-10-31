#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#318 jammed-replica-body-parts：原生强制黑化与真实部件材质的独立复算器。

本脚本只读两端夹具自己写下的 `BASHELLISK-JAM-*` 事务日志，独立复算判据，不采信驱动写的
任何 verdict，也不启动游戏、不联网、不产生产品证据。`productAcceptance` / `pixelAcceptance` /
`ticketAutoPass` 恒为 false。

输入（两端各自的 realplay.log，由夹具的 #318 量具按 0.25 s 事务写出）：

  主机 A/realplay.log
    BASHELLISK-JAM-INSTALL       status=installed owner=… patches=…
    BASHELLISK-JAM-PLACEMENT     role=A admitted=1|0 reason=… guid=… room=… floor=… tc=…
    BASHELLISK-JAM-BIND          instance=… guid=… room=… tc=…
    BASHELLISK-JAM-START-PREFIX  instance=… flagBefore=0 wrote=1 flagAfter=1 tc=…
    BASHELLISK-JAM-START-POSTFIX instance=… jammed=1 flag=1 hp=… alive=1 tc=…
    BASHELLISK-JAM-HOST-SAMPLE   sample=<id> tc=<ms> scope=… guid=… wire=… partsCount=… jammed=…
    BASHELLISK-JAM-HOST-PART     sample=<id> tc=<ms> root=0|1 partIndex=<i> … shader=… applyFade=…

  客机 B/realplay.log
    BASHELLISK-JAM-CLIENT-SAMPLE sample=<id> tc=<ms> scope=… guid=… wire=… actorInstance=… jammed=…
    BASHELLISK-JAM-CLIENT-PART   sample=<id> tc=<ms> root=0|1 partIndex=<i> …（字段同主机）
    BASHELLISK-JAM-CLIENT-ROOT   sample=<id> tc=<ms> root=1 …

「有效样本」= 带 guid/wire/partsCount 的 SAMPLE 行。actor 还没建出来的早期样本（`partsCount=missing`
且没有 wire）只计入 `unboundSamples`，既不参与身份判定，也不冒充读数。

判据（`--mode forced`）：

  * 主机必须由**真实 flag 入口**进入：一条 admitted=1 的 PLACEMENT（room=BashelliskRoom01）→
    一条 BIND → 一条写出 flag 的 START-PREFIX（wrote=1, flagAfter=1）→ 一条该 instance 的
    START-POSTFIX 结果为 jammed=1（`StartresultJam`）；
  * 双方都要有**真实 Jam 的样本**：主机至少一个有效样本 jammed=1，客机同样；
  * 双方都必须至少有**一个可见的实际部件**（root 行单列，不能充当部件 positive）；只有 root
    行的样本不算；
  * 每个被判可见的部件，自身 shader 必须是本轮支持的标准幻影 shader、有限的 expected
    properties、`_ApplyFade==0`，且主机在同一 wire / partIndex / prefab 上存在一个时间关联窗
    内的对应部件（窗只用于关联，不伪装成 #318 时延验收门）；
  * 没有任何有效样本 → `blocked`；身份冲突 fail closed → `failed`。

判据（`--mode control`）：

  * 实际两端都不 Jam（只要出现 jammed=1 的有效样本就失败）；
  * 部件在场且不是幻影材质；控制组不靠"天然 curse=0"或黑背景取胜——没有真实部件读数就 blocked。

输出：`--out` 指向一个**全新文件**（拒绝覆盖已有证据），JSON 含各实际值、来源文件 + 原始行号、
口径、错误与 `status` = `passed|failed|blocked`。

退出码：passed=0 failed=1 blocked=2。
"""
import argparse
import json
import math
import re
import sys
from pathlib import Path

TARGET_GUID = 'da797878d215453abba824ff902e21b4'
TARGET_ROOM = 'BashelliskRoom01'
STANDARD_SHADER = 'Brave/LitCutoutUberPhantom'
# 关联窗只回答"两侧读的是同一次事务邻域"，不是 #318 的时延验收门。
PAIR_WINDOW_MS = 500
PARAMETER_TOLERANCE = 0.0001
MAX_WIRE = 65535
# 夹具对空 actor 写 0，缺失字段读作空串：两者都不是"唯一实例"，而是无法核身份。
MISSING_INSTANCES = frozenset(('', '0', 'missing'))
# 这些错误只说明读数不足，不能升级成 failed。
BLOCKED_ONLY_CODES = frozenset(('NO_VALID_SAMPLE', 'SAMPLE_INSTANCE_MISSING'))

FIELD = re.compile(r'([A-Za-z][A-Za-z0-9_]*)=([^\s]*)')


def sub_ms(later, earlier):
    """Environment.TickCount 是 32 位有符号并在边界回绕；所有比较都走差值。"""
    value = (later - earlier) & 0xFFFFFFFF
    if value >= 0x80000000:
        value -= 0x100000000
    return value


def parse_line(text):
    return dict(FIELD.findall(text))


def read_rows(path):
    """按原行号读入 BASHELLISK-JAM-* 行；行号 1 基，供来源标注。"""
    return read_rows_text(Path(path).read_text(encoding='utf-8', errors='replace'), str(path))


def read_rows_text(text, source='<memory>'):
    rows = []
    for index, raw in enumerate(text.splitlines(), start=1):
        line = raw.strip()
        if 'BASHELLISK-JAM-' not in line:
            continue
        marker = line.split('BASHELLISK-JAM-', 1)[1]
        head = marker.split(None, 1)
        rows.append({'kind': head[0], 'fields': parse_line(head[1] if len(head) > 1 else ''),
                     'line': index, 'file': source, 'text': line})
    return rows


def as_int(value, default=None):
    try:
        return int(value, 10)
    except (TypeError, ValueError):
        return default


def as_float(value, default=None):
    if value is None:
        return default
    try:
        result = float(value)
    except ValueError:
        return default
    return result if math.isfinite(result) else None


def label(row):
    return {'file': row['file'], 'line': row['line']}


def transactions(rows, prefix):
    """把 SAMPLE 与逐部件行按 sample id 归组；同一 sample 只允许一个 tc。"""
    sets = {}
    order = []
    conflicts = []
    for row in rows:
        if not row['kind'].startswith(prefix):
            continue
        sample = as_int(row['fields'].get('sample'))
        if sample is None:
            continue
        tc = as_int(row['fields'].get('tc'))
        entry = sets.get(sample)
        if entry is None:
            entry = sets[sample] = {'sample': sample, 'tc': tc, 'sampleRow': None,
                                    'root': None, 'parts': [], 'extra': []}
            order.append(sample)
        if entry['tc'] is not None and tc is not None and entry['tc'] != tc:
            conflicts.append({'sample': sample, 'tc': entry['tc'], 'rowTc': tc, **label(row)})
        kind = row['kind']
        if kind == prefix + '-SAMPLE':
            entry['sampleRow'] = row
        elif kind in (prefix + '-PART', prefix + '-ROOT'):
            if row['fields'].get('root') == '1':
                entry['root'] = row
            else:
                entry['parts'].append(row)
        else:
            # 其它同前缀行（如 CLIENT-VERDICT）只入账，绝不当作部件读数。
            entry['extra'].append(row)
    return [sets[sample] for sample in order], conflicts


def sample_identity(entry):
    """有效样本：必须有 guid/wire 与一个数字 partsCount；否则只算 unbound，不参与身份判定。

    原生 frameConflict / multipleLifetimes 字段原样保留：它们是 writer 自己观测到的身份冲突
    （同一 GUID 出现多个 frame 时写 1 但继续写第一 frame），所以进判据，绝不丢弃。
    """
    row = entry['sampleRow']
    if row is None:
        return None
    fields = row['fields']
    wire = as_int(fields.get('wire'))
    count = as_int(fields.get('partsCount'))
    guid = (fields.get('guid') or '').lower()
    if wire is None or wire < 0 or count is None or not guid:
        return None
    return {'sample': entry['sample'], 'guid': guid, 'wire': wire, 'instance': fields.get('actorInstance', ''), 'tc': as_int(fields.get('tc')),
            'scope': fields.get('scope', ''), 'jammed': fields.get('jammed', ''),
            'partsCount': count,
            'frameConflict': fields.get('frameConflict', ''),
            'multipleLifetimes': fields.get('multipleLifetimes', ''), **label(row)}


def instance_missing(value):
    return value is None or value.strip() in MISSING_INSTANCES


def part_verdict(row, expect_phantom):
    """单个部件判据；与夹具 Unityfree 的 BashelliskPartCriteria.JudgePart 同一口径。"""
    fields = row['fields']
    if as_int(fields.get('wire'), -1) < 0:
        return 'blocked', 'wire-unknown'
    if as_int(fields.get('wire'), -1) > MAX_WIRE:
        return 'blocked', 'wire-out-of-range'
    prefab = as_int(fields.get('prefab'), -1)
    if prefab < 0:
        return 'blocked', 'missing-prefab'
    if fields.get('sprite') != '1':
        return 'blocked', 'no-sprite'
    if fields.get('material') != 'ok':
        return 'blocked', 'missing-material'
    if fields.get('renderer') != '1' or fields.get('active') != '1':
        return 'hidden', 'hidden'
    shader = fields.get('shader', '')
    override = fields.get('overrideShader', 'null')
    if not expect_phantom:
        if fields.get('phantom') == '1' or shader == STANDARD_SHADER:
            return 'failed', 'phantom-in-control'
        return 'ok', 'original'
    if fields.get('phantom') != '1':
        return 'failed', 'not-phantom'
    if override != 'null':
        # 本轮只判标准幻影 shader 的参数语义；override 记为 uncovered，不冒充正控。
        if shader == override:
            return 'uncovered', 'override-shader-parameters'
        return 'failed', 'override-shader-not-applied:' + shader
    if shader != STANDARD_SHADER:
        return 'failed', 'wrong-shader:' + shader
    for flag, name in (('hasGradient', 'gradient'), ('hasContrast', 'contrast'),
                       ('hasApplyFade', 'applyFade')):
        if fields.get(flag) != '1':
            return 'blocked', 'missing-properties'
        if as_float(fields.get(name)) is None:
            return 'blocked', 'non-finite-properties'
    if fields.get('expectedProperties') != '1':
        return 'blocked', 'missing-expected-properties'
    expected_gradient = as_float(fields.get('expectedGradient'))
    expected_contrast = as_float(fields.get('expectedContrast'))
    if expected_gradient is None or expected_contrast is None:
        return 'blocked', 'non-finite-expected-properties'
    if as_float(fields.get('applyFade')) != 0.0:
        return 'failed', 'apply-fade:' + fields.get('applyFade', '?')
    if abs(as_float(fields.get('gradient')) - expected_gradient) > PARAMETER_TOLERANCE or \
            abs(as_float(fields.get('contrast')) - expected_contrast) > PARAMETER_TOLERANCE:
        return 'failed', 'parameter-mismatch'
    return 'ok', 'phantom'


def part_identity(part, side, identity, report):
    """部件行的身份：role/guid/actorInstance 都必须与所属 SAMPLE 同侧同源。

    返回 'ok' | 'failed'（身份冲突）| 'blocked'（读不到 instance，不能当唯一空值放行）。
    native instance 只在同一进程内有意义，因此只和同侧 SAMPLE 比，绝不跨 A/B 比较。
    """
    expected_role = 'A' if side == 'host' else 'B'
    ok = True
    if part['role'] != expected_role:
        report['errors'].append({'code': 'WRONG_PART_ROLE', 'side': side,
                                 'detail': 'role=%s expected=%s %s'
                                           % (part['role'], expected_role, label(part['row']))})
        ok = False
    if part['guid'] != TARGET_GUID:
        report['errors'].append({'code': 'WRONG_PART_GUID', 'side': side,
                                 'detail': 'guid=%s %s' % (part['guid'], label(part['row']))})
        ok = False
    if instance_missing(part['actorInstance']) or instance_missing(identity['instance']):
        report['errors'].append({'code': 'PART_INSTANCE_MISSING', 'side': side,
                                 'detail': 'part actorInstance=%r sample actorInstance=%r %s'
                                           % (part['actorInstance'], identity['instance'],
                                              label(part['row']))})
        return 'failed' if not ok else 'blocked'
    if part['actorInstance'] != identity['instance']:
        report['errors'].append({'code': 'PART_ACTOR_MISMATCH', 'side': side,
                                 'detail': 'part actorInstance=%s sample actorInstance=%s %s'
                                           % (part['actorInstance'], identity['instance'],
                                              label(part['row']))})
        return 'failed'
    return 'ok' if ok else 'failed'


def judge_samples(report, side, entries, expect_phantom, only_jammed):
    """对选定的样本做部件判据；root 行永不入选。

    only_jammed=True 时只看 jammed=1 的样本（forced），False 时只看 jammed=0 的样本（control）。
    返回 (可见部件列表, failed, blocked, 参与判定的样本数)。
    """
    wanted = '1' if only_jammed else '0'
    ok_parts = []
    failed = blocked = False
    used = 0
    for entry in entries:
        identity = sample_identity(entry)
        if identity is None or identity['jammed'] != wanted:
            continue
        used += 1
        if identity['partsCount'] != len(entry['parts']):
            # 事务不完整（例如日志被截断成半行）：残缺样本不能当完整读数。
            report['errors'].append({'code': 'PART_COUNT_MISMATCH', 'side': side,
                                     'detail': 'sample=%s partsCount=%s rows=%d'
                                               % (entry['sample'], identity['partsCount'],
                                                  len(entry['parts']))})
            blocked = True
            # 残缺事务的其余行也不进正控：只读它完整的部分会把半截样本洗成通过。
            continue
        for row in entry['parts']:
            fields = row['fields']
            part = {'row': row, 'wire': as_int(fields.get('wire'), -1),
                    'partIndex': as_int(fields.get('partIndex'), -1),
                    'prefab': as_int(fields.get('prefab'), -1),
                    'role': fields.get('role', ''),
                    'actorInstance': fields.get('actorInstance', ''),
                    'guid': (fields.get('guid') or '').lower()}
            part['verdict'], part['reason'] = part_verdict(row, expect_phantom)
            identity_verdict = part_identity(part, side, identity, report)
            if identity_verdict == 'failed':
                failed = True
                continue
            if identity_verdict == 'blocked':
                # 部件读不到同侧 actor instance：读数不足，不能当唯一空字符串放行。
                blocked = True
                continue
            if part['wire'] != identity['wire']:
                # 部件行与它所属 sample 的 wire 不一致：这是身份冲突，不是"另一个部件的读数"。
                report['errors'].append({'code': 'PART_WIRE_MISMATCH', 'side': side,
                                         'detail': 'sample wire=%s part wire=%s partIndex=%s %s'
                                                   % (identity['wire'], part['wire'],
                                                      part['partIndex'], label(row))})
                failed = True
                continue
            if part['verdict'] == 'hidden':
                # 隐藏部件既不是正控证据也不是负控证据。
                continue
            if part['verdict'] in ('ok', 'uncovered'):
                ok_parts.append(part)
                continue
            if part['verdict'] == 'failed':
                failed = True
                report['errors'].append(
                    {'code': 'PART_NOT_PHANTOM' if expect_phantom else 'PART_NOT_ORIGINAL',
                     'side': side,
                     'detail': 'partIndex=%s reason=%s %s'
                               % (part['partIndex'], part['reason'], label(row))})
                continue
            blocked = True
            report['errors'].append({'code': 'PART_READING_INCOMPLETE', 'side': side,
                                     'detail': 'partIndex=%s reason=%s %s'
                                               % (part['partIndex'], part['reason'], label(row))})
    covered = [part for part in ok_parts if part['verdict'] == 'ok']
    if ok_parts and not covered:
        # 一具可见部件全部落在 override 语义下：本轮不覆盖，只能 blocked。
        blocked = True
        report['errors'].append({'code': 'UNCOVERED_OVERRIDE_PART', 'side': side,
                                 'detail': 'visible=%d' % len(ok_parts)})
    return covered, failed, blocked, used


FLAG_STAGE_KINDS = {
    'install': 'INSTALL', 'placement': 'PLACEMENT', 'bind': 'BIND',
    'startPrefix': 'START-PREFIX', 'startPostfix': 'START-POSTFIX'}
FLAG_STAGE_ORDER = ('install', 'placement', 'bind', 'startPrefix', 'startPostfix')


def host_flag_evidence(host_rows, host_identities=()):
    """真实 flag 入口必须是**同一具 actor 的一条有序链**，不是"每种 kind 最后一行都在"就算数：

        INSTALL(status=installed) → admitted PLACEMENT(role=A, 本票 GUID/room, 本具 instance)
        → BIND(同 instance) → START-PREFIX(wrote=1, flagAfter=1, 同 instance)
        → START-POSTFIX(jammed=1, 同 instance)

    r3 之前按"第一条 admitted PLACEMENT/BIND"选链：早楼层同 GUID 另一具 instance 的链会抢走本具
    stage，再把本具 START-PREFIX/POSTFIX 接到后面报 mismatch。这里先由**完整有效 HOST-SAMPLE
    集合**锚定本具 instance（同侧可读 instance 必须唯一），再在同一个 INSTALL…UNINSTALL 窗口里按
    原行序与 32 位模差 tc 找本具那条链。另一具更早楼层的完整/不完整链因此抢不走本具 stage；
    同一 instance 出现多条 admitted PLACEMENT 属多寿命歧义，fail closed。黑化正例还必须是
    **flag 写入之后**的 jammed=1 有效样本：Start 之前的样本（jammed=0 或已 jammed）不冒充本次
    START 的结果。观察器的 PLACEMENT status=conflict 行只记杂项（可能含其它 guid），不是改绑定，
    原样留证但不进链；真实的 frameConflict/multipleLifetimes 仍由 check_identities 拒收。
    返回 (evidence, missing_steps, blocked_steps)：missing 是失败级缺链，blocked 是读数不足。
    """
    def instance_of(row):
        return row['fields'].get('instance', '')

    def role_guid_room(row):
        fields = row['fields']
        return fields.get('role') == 'A' \
            and (fields.get('guid') or '').lower() == TARGET_GUID \
            and fields.get('room') == TARGET_ROOM

    def admitted_placement(row):
        return row['kind'] == 'PLACEMENT' and row['fields'].get('admitted') == '1' \
            and role_guid_room(row)

    def bound_bind(row):
        return row['kind'] == 'BIND' and role_guid_room(row)

    def wrote_prefix(row):
        fields = row['fields']
        return row['kind'] == 'START-PREFIX' and fields.get('role') == 'A' \
            and fields.get('wrote') == '1' and fields.get('flagAfter') == '1'

    def jammed_postfix(row):
        fields = row['fields']
        return row['kind'] == 'START-POSTFIX' and fields.get('role') == 'A' \
            and fields.get('jammed') == '1'

    checks = {'placement': admitted_placement, 'bind': bound_bind,
              'startPrefix': wrote_prefix, 'startPostfix': jammed_postfix}
    stage_order = ('placement', 'bind', 'startPrefix', 'startPostfix')

    missing_steps = []
    blocked_steps = []

    # 1) 完整有效 HOST-SAMPLE 集合 → 唯一可读 instance 锚点。
    identities = [item for item in host_identities if item]
    readable = [item for item in identities if not instance_missing(item.get('instance'))]
    if len(readable) != len(identities):
        blocked_steps.append('host-sample-instance-missing')
    distinct = sorted({item['instance'] for item in readable})
    anchor = None
    if len(distinct) > 1:
        # 同一侧多具有效样本 instance：无法唯一锚定，不能挑一具洗绿。
        missing_steps.append('host-sample-instance-ambiguous:' + ','.join(distinct))
    elif len(distinct) == 1:
        anchor = distinct[0]
    else:
        blocked_steps.append('host-sample-instance-missing')

    # 2) INSTALL…UNINSTALL 窗口同时绑定阶段与实际 SAMPLE，不能只给阶段划窗口。
    stage_kinds = frozenset(FLAG_STAGE_KINDS.values())
    windows = []
    current = None
    for row in host_rows:
        kind = row['kind']
        if kind == 'INSTALL':
            if current is not None:
                current['end'] = row
            current = None
            if row['fields'].get('status') == 'installed':
                current = {'install': row, 'rows': [], 'sampleKeys': set(), 'end': None}
                windows.append(current)
            continue
        if kind == 'UNINSTALL':
            if current is not None:
                current['end'] = row
            current = None
            continue
        if current is not None:
            if kind in stage_kinds:
                current['rows'].append(row)
            elif kind == 'HOST-SAMPLE':
                current['sampleKeys'].add((row['file'], row['line']))

    def pick_chain(window, anchor_instance):
        """在同一个窗口里顺行接链；本具 placement 之后出现异具 BIND 即视为重绑定。"""
        picked = {}
        last_tc = as_int(window['install']['fields'].get('tc'))
        position = 0
        reason = None
        for stage in stage_order:
            found = None
            while position < len(window['rows']):
                row = window['rows'][position]
                position += 1
                if 'placement' in picked and row['kind'] == 'BIND' \
                        and instance_of(row) != anchor_instance:
                    reason = 'host-rebind-after-placement:%s' % row['line']
                    break
                if not checks[stage](row) or instance_of(row) != anchor_instance:
                    continue
                tc = as_int(row['fields'].get('tc'))
                if last_tc is not None and tc is not None and sub_ms(tc, last_tc) < 0:
                    # tc 倒退：这条不能接在链尾，继续找同 stage 的下一条。
                    continue
                found = row
                if tc is not None:
                    last_tc = tc
                break
            if reason is not None or found is None:
                break
            picked[stage] = found
        return picked, reason

    selected = {}
    chosen_window = None
    anchor_placements = []
    foreign_placements = []
    conflicts = []
    if anchor is not None:
        for window in windows:
            for row in window['rows']:
                if row['kind'] == 'PLACEMENT' and row['fields'].get('status') == 'conflict':
                    # 观察器的杂项冲突行（可能含其它 guid）：留证，但不是改绑定，不进链。
                    conflicts.append({'instance': instance_of(row), **label(row)})
                if not admitted_placement(row):
                    continue
                if instance_of(row) == anchor:
                    anchor_placements.append((window, row))
                else:
                    foreign_placements.append({'instance': instance_of(row), **label(row)})
    if len(anchor_placements) > 1:
        # 同一 instance 多条 admitted PLACEMENT：同实例多寿命歧义，不能挑其中一条。
        missing_steps.append('host-placement-multiple-lifetimes:%s' % anchor)
    elif len(anchor_placements) == 1:
        chosen_window, _ = anchor_placements[0]
        selected, rebind = pick_chain(chosen_window, anchor)
        if rebind is not None:
            missing_steps.append(rebind)

    detail_scope = [chosen_window] if chosen_window is not None else windows
    if anchor is None:
        for stage in stage_order:
            missing_steps.append(stage)
    else:
        for stage in stage_order:
            if stage in selected:
                continue
            missing_steps.append(stage)
            foreign = sorted({instance_of(row)
                              for window in detail_scope for row in window['rows']
                              if checks[stage](row)
                              and not instance_missing(instance_of(row))
                              and instance_of(row) != anchor})
            if foreign:
                # 本具链没接上、日志里却有同 role/guid/room 的异具行：显式记 mismatch，不吞证据。
                missing_steps.append('%s-instance-mismatch:%s' % (stage, ','.join(foreign)))
    if anchor is not None and not windows:
        missing_steps.append('install')

    evidence = {}
    if chosen_window is not None:
        install_row = chosen_window['install']
        evidence['install'] = dict(install_row['fields'], **label(install_row))
    for name in stage_order:
        row = selected.get(name)
        if row is not None:
            evidence[name] = dict(row['fields'], **label(row))
    evidence['instance'] = anchor
    evidence['sampleInstances'] = distinct
    if foreign_placements:
        evidence['foreignPlacements'] = foreign_placements[:8]
    if conflicts:
        evidence['placementConflicts'] = conflicts[:8]
    anchor_samples = [item for item in readable if item['instance'] == anchor]
    if anchor_samples:
        evidence['samples'] = [{'sample': item['sample'], 'tc': item.get('tc'),
                                'jammed': item.get('jammed'),
                                'file': item.get('file'), 'line': item.get('line')}
                               for item in anchor_samples]

    prefix = selected.get('startPrefix')
    if prefix is not None:
        fields = prefix['fields']
        if fields.get('flagBefore') not in (None, '0'):
            missing_steps.append('start-prefix-flag-already-set')
        if fields.get('sameRoom') != '1':
            missing_steps.append('start-prefix-room:%s'
                                 % (fields.get('sameRoom') or 'missing'))
    postfix = selected.get('startPostfix')
    if prefix is not None and postfix is not None:
        postfix_fields = postfix['fields']
        if postfix_fields.get('flag') not in (None, '1'):
            missing_steps.append('start-postfix-flag-not-written')
        if prefix['fields'].get('tc') is not None and postfix_fields.get('tc') is not None \
                and sub_ms(as_int(postfix_fields['tc']),
                           as_int(prefix['fields']['tc'])) < 0:
            missing_steps.append('start-postfix-before-prefix')

    # 3) 正例必须在本安装窗口内、原生 POSTFIX 之后；不能用下次安装的样本证明上次 START。
    if anchor is not None and anchor_samples:
        jammed = [item for item in anchor_samples if item.get('jammed') == '1']
        if not jammed:
            blocked_steps.append('host-sample-instance-not-jammed:%s' % anchor)
        if chosen_window is not None:
            in_window = [item for item in jammed
                         if (item.get('file'), item.get('line')) in chosen_window['sampleKeys']]
            outside = [item for item in jammed if item not in in_window]
            if outside:
                missing_steps.append('host-sample-outside-install-window:%s' % anchor)
                evidence['samplesOutsideInstallWindow'] = [
                    {'sample': item['sample'], 'tc': item.get('tc'), 'line': item.get('line')}
                    for item in outside]
            end = chosen_window['end']
            evidence['installWindow'] = {'begin': label(chosen_window['install']),
                                         'end': label(end) if end is not None else None}
            bind = selected.get('bind')
            if bind is not None:
                rebound_samples = [item for item in in_window
                                   if any(row['kind'] == 'BIND' and instance_of(row) != anchor
                                          and bind['line'] < row['line'] < item['line']
                                          for row in chosen_window['rows'])]
                if rebound_samples:
                    missing_steps.append('host-rebind-before-sample:%s' % anchor)
                    evidence['samplesAfterRebind'] = [
                        {'sample': item['sample'], 'tc': item.get('tc'), 'line': item.get('line')}
                        for item in rebound_samples]
            if prefix is not None and postfix is not None:
                prefix_tc = as_int(prefix['fields'].get('tc'))
                postfix_tc = as_int(postfix['fields'].get('tc'))
                end_tc = as_int(end['fields'].get('tc')) if end is not None else None
                if prefix_tc is None or postfix_tc is None:
                    blocked_steps.append('host-start-time-missing:%s' % anchor)
                else:
                    # sample_identity 已解析 tc，保持同帧相等与 32 位回绕，不再二次解析 int。
                    after = [item for item in in_window
                             if item.get('tc') is not None and item['line'] > postfix['line']
                             and sub_ms(item['tc'], prefix_tc) >= 0
                             and sub_ms(item['tc'], postfix_tc) >= 0
                             and (end_tc is None or sub_ms(end_tc, item['tc']) >= 0)]
                    before = [item for item in in_window if item not in after]
                    if after:
                        evidence['positiveSample'] = {'sample': after[0]['sample'],
                                                      'tc': after[0]['tc'], 'line': after[0]['line']}
                    else:
                        blocked_steps.append('host-sample-not-jammed-after-start:%s' % anchor)
                    if before:
                        # 包含 PREFIX 后但 POSTFIX 前的读数；只留证，不能冒充本次原生完成结果。
                        evidence['samplesBeforeFlagWrite'] = [
                            {'sample': item['sample'], 'tc': item.get('tc'), 'line': item.get('line')}
                            for item in before]
    return evidence, missing_steps, blocked_steps

def check_identities(report, host_sets, client_sets):
    """有效样本的身份：guid 必须是本票目标，wire 唯一，instance 必须可读且唯一。

    原生 writer 观测到的 frameConflict / multipleLifetimes 都进判据并 fail closed：writer 在
    发现第二个同 GUID frame 后仍保留第一 frame 继续写样本，所以这两字段不是无效装饰。
    缺 actorInstance 只说明读数不足（blocked），不能把"所有缺失实例都是同一个空串"当成一致。
    """
    problems = False
    for side, sets in (('host', host_sets), ('client', client_sets)):
        identities = [item for item in (sample_identity(entry) for entry in sets) if item]
        report['evidence'][side + 'Samples'] = len(identities)
        report['evidence'][side + 'UnboundSamples'] = len(sets) - len(identities)
        report['evidence'][side + 'FrameConflicts'] = sorted(
            {item['frameConflict'] for item in identities})
        report['evidence'][side + 'MultipleLifetimes'] = sorted(
            {item['multipleLifetimes'] for item in identities})
        if not identities:
            report['errors'].append({'code': 'NO_VALID_SAMPLE', 'side': side, 'detail': 'valid=0'})
            problems = True
            continue
        guids = {item['guid'] for item in identities}
        wires = {item['wire'] for item in identities}
        instances = {item['instance'] for item in identities}
        flagged_conflict = [item for item in identities if item['frameConflict'] == '1']
        flagged_lifetimes = [item for item in identities if item['multipleLifetimes'] == '1']
        if flagged_conflict:
            report['errors'].append(
                {'code': 'FRAME_CONFLICT', 'side': side,
                 'detail': [{'sample': item['sample'], **label(item)} for item in flagged_conflict]})
            problems = True
        if flagged_lifetimes:
            report['errors'].append(
                {'code': 'MULTIPLE_LIFETIMES', 'side': side,
                 'detail': [{'sample': item['sample'], **label(item)}
                            for item in flagged_lifetimes]})
            problems = True
        if guids - {TARGET_GUID}:
            report['errors'].append({'code': 'WRONG_GUID', 'side': side, 'detail': sorted(guids)})
            problems = True
        if len(wires) > 1:
            report['errors'].append({'code': 'AMBIGUOUS_WIRE', 'side': side, 'detail': sorted(wires)})
            problems = True
        missing_instance = [item for item in identities if instance_missing(item['instance'])]
        readable = [item['instance'] for item in identities if not instance_missing(item['instance'])]
        if missing_instance:
            # 读不到 instance 的样本不参与"唯一性"判定，但整侧只能算读数不足。
            report['errors'].append(
                {'code': 'SAMPLE_INSTANCE_MISSING', 'side': side,
                 'detail': [{'sample': item['sample'], 'instance': item['instance'], **label(item)}
                            for item in missing_instance]})
            problems = True
        if len(set(readable)) > 1:
            # native instance id 只在同一进程内可比；同一侧出现第二具 lifetime 即身份冲突。
            report['errors'].append({'code': 'MULTIPLE_LIFETIMES', 'side': side,
                                     'detail': sorted(readable)})
            problems = True
        report['evidence'][side + 'Wires'] = sorted(wires)
        report['evidence'][side + 'Instances'] = sorted(readable)
    host_wires = report['evidence'].get('hostWires') or []
    client_wires = report['evidence'].get('clientWires') or []
    if host_wires and client_wires and set(host_wires) != set(client_wires):
        report['errors'].append({'code': 'WIRE_MISMATCH',
                                 'detail': 'host=%s client=%s' % (host_wires, client_wires)})
        problems = True
    if host_wires:
        report['evidence']['wire'] = host_wires[0]
    report['evidence']['guid'] = TARGET_GUID
    return problems


def pair_counterparts(report, host_parts, client_parts):
    """每个客机可见部件都要在同 wire / partIndex / prefab 上找到主机对应部件（窗只做关联）。"""
    unmatched = []
    for part in client_parts:
        match = None
        for candidate in host_parts:
            if candidate['wire'] != part['wire'] or candidate['partIndex'] != part['partIndex'] \
                    or candidate['prefab'] != part['prefab']:
                continue
            host_tc = as_int(candidate['row']['fields'].get('tc'))
            client_tc = as_int(part['row']['fields'].get('tc'))
            if host_tc is None or client_tc is None:
                continue
            if abs(sub_ms(client_tc, host_tc)) <= PAIR_WINDOW_MS:
                match = candidate
                break
        if match is None:
            unmatched.append({'partIndex': part['partIndex'], 'prefab': part['prefab'],
                              'wire': part['wire'], **label(part['row'])})
    if unmatched:
        report['errors'].append({'code': 'NO_HOST_COUNTERPART', 'detail': unmatched[:8]})
    return bool(unmatched)


def analyze(host_rows, client_rows, mode):
    report = {
        'schema': 1, 'issue': 318, 'mode': mode, 'productAcceptance': False,
        'pixelAcceptance': False, 'ticketAutoPass': False,
        'boundaries': [
            '只读两端夹具日志的 BASHELLISK-JAM-* 事务行；不启动游戏、不产生产品证据',
            '配对窗（±%d ms）只用于关联两侧同一部件，不当作 #318 时延验收门' % PAIR_WINDOW_MS,
            'root 单列，不能充作部件 positive',
            '没有有效 sample 一律 blocked，不是通过',
            'overrideShader 的参数语义本轮不覆盖，记为 uncovered',
            'renderer/active 只是读数，不是像素证明',
        ],
        'errors': [], 'evidence': {},
    }
    host_sets, host_conflicts = transactions(host_rows, 'HOST')
    client_sets, client_conflicts = transactions(client_rows, 'CLIENT')
    if host_conflicts or client_conflicts:
        report['errors'].append({'code': 'SAMPLE_TC_CONFLICT',
                                 'detail': host_conflicts + client_conflicts})
        report['status'] = 'failed'
        return report
    if check_identities(report, host_sets, client_sets):
        # 身份读不到（没有有效样本 / instance 缺失）是 blocked；读到但不一致是 failed。
        conflicting = [error['code'] for error in report['errors']
                       if error['code'] not in BLOCKED_ONLY_CODES]
        report['status'] = 'failed' if conflicting else 'blocked'
        return report

    if mode == 'control':
        return analyze_control(report, host_sets, client_sets)
    return analyze_forced(report, host_rows, host_sets, client_sets)


def analyze_control(report, host_sets, client_sets):
    jammed_sides = []
    for side, sets in (('host', host_sets), ('client', client_sets)):
        values = {item['jammed'] for item in (sample_identity(entry) for entry in sets) if item}
        report['evidence'][side + 'JamStates'] = sorted(values)
        if '1' in values:
            jammed_sides.append(side)
    if jammed_sides:
        report['errors'].append({'code': 'CONTROL_JAMMED', 'detail': jammed_sides})
        report['status'] = 'failed'
        return report
    host_parts, host_failed, host_blocked, host_used = judge_samples(
        report, 'host', host_sets, False, False)
    client_parts, client_failed, client_blocked, client_used = judge_samples(
        report, 'client', client_sets, False, False)
    report['evidence']['hostControlSamples'] = host_used
    report['evidence']['clientControlSamples'] = client_used
    report['evidence']['hostVisibleParts'] = len(host_parts)
    report['evidence']['clientVisibleParts'] = len(client_parts)
    for side, parts in (('host', host_parts), ('client', client_parts)):
        if not parts:
            report['errors'].append({'code': 'CONTROL_NO_ACTUAL_PART', 'side': side,
                                     'detail': '没有可见部件读数，控制组不能靠默认状态取胜'})
    if host_failed or client_failed:
        report['status'] = 'failed'
    elif host_blocked or client_blocked or not host_parts or not client_parts:
        report['status'] = 'blocked'
    else:
        report['status'] = 'passed'
    return report


def analyze_forced(report, host_rows, host_sets, client_sets):
    host_identities = [item for item in (sample_identity(entry) for entry in host_sets) if item]
    evidence, missing_steps, blocked_steps = host_flag_evidence(
        host_rows, host_identities)
    report['evidence']['hostFlag'] = evidence
    hard = False
    if missing_steps:
        report['errors'].append({'code': 'HOST_FLAG_ENTRY_INCOMPLETE', 'detail': missing_steps})
        hard = True
    if blocked_steps:
        report['errors'].append({'code': 'HOST_FLAG_ENTRY_UNREADABLE', 'detail': blocked_steps})
    for side, sets in (('host', host_sets), ('client', client_sets)):
        values = {item['jammed'] for item in (sample_identity(entry) for entry in sets) if item}
        report['evidence'][side + 'JamStates'] = sorted(values)
        code = 'HOST_ROOT_NOT_JAMMED' if side == 'host' else 'CLIENT_ROOT_NOT_JAMMED'
        if '1' not in values:
            report['errors'].append({'code': code, 'detail': sorted(values)})
            hard = True

    host_parts, host_failed, host_blocked, host_used = judge_samples(
        report, 'host', host_sets, True, True)
    client_parts, client_failed, client_blocked, client_used = judge_samples(
        report, 'client', client_sets, True, True)
    report['evidence']['hostJammedSamples'] = host_used
    report['evidence']['clientJammedSamples'] = client_used
    report['evidence']['hostVisibleParts'] = len(host_parts)
    report['evidence']['clientVisibleParts'] = len(client_parts)

    # root 行单列，绝不能充作部件 positive：两侧都必须有至少一个可见实际部件。
    if not host_parts:
        report['errors'].append({'code': 'HOST_NO_VISIBLE_PART',
                                 'detail': '主机没有可见的真实部件读数；root 行不算部件 positive'})
    if not client_parts:
        report['errors'].append({'code': 'CLIENT_NO_VISIBLE_PART',
                                 'detail': '客机没有可见的真实部件读数；root 行不算部件 positive'})
    # 只有两侧都拿得出可见部件时才谈"配对"：一侧没有读数属于 blocked，不是配对失败。
    unmatched = pair_counterparts(report, host_parts, client_parts) \
        if host_parts and client_parts else False

    if hard or host_failed or client_failed or unmatched:
        report['status'] = 'failed'
    elif host_blocked or client_blocked or blocked_steps \
            or not host_parts or not client_parts:
        report['status'] = 'blocked'
    else:
        report['status'] = 'passed'
    return report


def load(run):
    run = Path(run)
    host = run / 'A' / 'realplay.log'
    client = run / 'B' / 'realplay.log'
    absent = [str(path) for path in (host, client) if not path.exists()]
    if absent:
        return None, None, absent
    return read_rows(host), read_rows(client), []


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run', nargs='?', help='run directory holding A/realplay.log and B/realplay.log')
    parser.add_argument('--mode', choices=('forced', 'control'), required=False)
    parser.add_argument('--out', help='write the report to this NEW file (never overwrites)')
    args = parser.parse_args()
    if not args.run:
        parser.error('run directory is required')
    if not args.mode:
        parser.error('--mode forced|control is required')
    if not args.out:
        parser.error('--out is required (a fresh evidence file)')
    out = Path(args.out)
    if out.exists():
        parser.error('--out must be a new file; refusing to overwrite ' + str(out))
    host_rows, client_rows, absent = load(args.run)
    if absent:
        report = {'schema': 1, 'issue': 318, 'mode': args.mode, 'status': 'blocked',
                  'productAcceptance': False, 'pixelAcceptance': False, 'ticketAutoPass': False,
                  'errors': [{'code': 'MISSING_INPUT', 'detail': absent}], 'evidence': {}}
    else:
        report = analyze(host_rows, client_rows, args.mode)
    report['run'] = str(args.run)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(report, ensure_ascii=False, indent=1), encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    print('status', report['status'], 'mode', report['mode'],
          'errors', len(report.get('errors', [])))
    return dict(passed=0, failed=1, blocked=2)[report['status']]


if __name__ == '__main__':
    raise SystemExit(main())
