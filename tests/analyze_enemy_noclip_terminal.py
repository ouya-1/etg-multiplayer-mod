"""#370 无剪辑终局的**真正生命周期**判据：客机那具 native 对象在主机击杀后 500 ms 内实际失效。

为什么必须有这一条：客机夹具原来的 `ROSTER-ROOT-STATE` 只在 clip/frame/playing/animEnabled/
spriteEnabled 变化时写一行，actor 消失时**没有任何终点行**。于是「最后一行还是 idle」既不是销毁证明，
也不是停止绘制的证明 —— 用 `ROSTER-ROOT-*` 的末行去判「客机那具已经没了」是无效证据。
夹具补了一段只读生命周期 watch（`tests/RealPlayEnemyRoster.cs`，名单选项 `root`）：

  客机 B/realplay.log
    ROSTER-ROOT-LIFE      role=B guid=… label=… key=<id=N|obj=I> wireId=… instance=… tc=…
                          每一具被观察的副本登记一次（native instance id + 缓存的 actor 引用）。
    ROSTER-ROOT-LIFE-BIND role=B guid=… label=… key=… wireId=… instance=… tc=…
                          先以 `obj=` 来源登记（wirId=-1）、随后才在产品表里拿到 wire id 时补的一行。
    ROSTER-ROOT-GONE      role=B guid=… label=… key=… wireId=… instance=… tc=…
                          lastAliveTc=… lastDrawnTc=… polls=…
                          只在 Unity 自己的销毁判据成立时写一次（`(Object)actor == null` /
                          `actor.gameObject == null` / `MissingReferenceException`），不是列表缺项。
    ROSTER-ROOT-LIFE-END  role=B guid=… label=… key=… wireId=… instance=… gone=0|1 polls=…
                          lastAliveTc=… lastDrawnTc=… tc=…
                          观测窗口到期；没有 GONE 的关系在这一行之后判「窗口内未观察到销毁」。

  主机 A/realplay.log
    ROSTER-SPAWN          idx=… guid=… label=…
    ROSTER-DEATH-OWNER    idx=… guid=… role=A wireId=… instance=… method=health|erase tc=…
                          击杀**之前**只读查产品 `enemyStates` 得到的线上 id；读不到写 -1（不猜）。
    ROSTER-KILL           idx=… guid=… tc=… dead=0|1

**身份合同（v2，比 v1 严）**。v1 的身份门被独立核验 refuted，下面的每一条都是那条反例的直接修补：

  * 主机 `spawn.guid == kill.guid == owner.guid`（大小写无关），任一不符 → `IDENTITY_MISMATCH`；
  * `owner.role` 必须是 `A`（权威端），否则 `WRONG_ROLE`；
  * `owner.method` 必须是明确的 `health` / `erase`，其它 → `UNKNOWN_METHOD`；
  * `kill.dead` 必须是 1，否则 `KILL_NOT_DEAD`（没死就没有「死亡终点」可判）；
  * `owner.tc ≤ kill.tc`（`sub_ms` 支持 TickCount 回绕），晚于击杀 → `OWNER_AFTER_KILL`；
  * `spawn`/`kill`/`owner` 每个 idx 只能各一行，多行 → `DUPLICATE_HOST_ROW`（不静默取第一条）；
  * 主机 `wireId < 0` → `NO_WIRE_ID`；**`wireId == 0` 是合法键**（`src/EtgMultiplayerEntityIds.cs`
    明确 0..65535 全部合法且 0 不是哨兵），只有负值才是「未知」；
  * 客机每条 LIFE/GONE/END 的 `role` 必须是 `B`，`guid` 必须等于主机那一具，`wireId` 必须等于主机
    owner 的 wire（`LIFE-BIND` 可以把 `-1` 补成一个值）；任一不符 → `WRONG_CLIENT_ROLE` /
    `CLIENT_IDENTITY_MISMATCH`；
  * **native instance id 只在客机自己的进程内比较**（LIFE ↔ GONE ↔ END）。两端 instance 不可比，
    从不拿来配对；
  * `GONE` 必须 `polls > 0`；`lastAliveTc`/`lastDrawnTc` 不得晚于 `goneTc`，`lastDrawnTc` 不得晚于
    `lastAliveTc`；`LIFE.tc` 不得晚于 `goneTc`；任何一条不成立 → `FIELD_CONFLICT`；
  * `END` 若存在，必须 `gone` 位、`guid`/`wireId`/`instance`、`polls`、`lastAliveTc`/`lastDrawnTc`
    与同一 lifetime 的 `GONE` 完全一致，`END.tc ≥ goneTc`；不符 → `END_INCONSISTENT`；
  * 同一 instance 在上一条 lifetime 还没写 GONE 时又出现 LIFE → `DUPLICATE_LIFETIME`；
    同一 wire 有多条 lifetime → `AMBIGUOUS_WIRE_ID`；没有对应 LIFE 的 GONE → `ORPHAN_GONE`。
    三种都是 fail closed，不挑第一条；
  * `LIFE-BIND` 只应用到**已登记且 guid/instance 一致**的那一具：可以补 `-1`，可以重复同一个值，
    想改成一个不同的 wire → `BIND_CONFLICT`；指向未知 instance 的 bind 被拒绝并记录。

判据本身（三个无死亡剪辑的 GUID，见 `docs/current/issue370-death-stage-20261031.md` §3.1）：

    deltaMs = goneTc − killTc，0 ≤ deltaMs ≤ 500  → OK

观测不足一律 unverifiable（**不是**失败）：
`NO_GONE_IN_WINDOW`（窗口满了也没看到 GONE）、`WINDOW_TOO_SHORT`（窗口在 500 ms 前就结束）、
`NO_LIFECYCLE_END`（既无 GONE 也无 END）。只有 `LATE`（确实观察到失效但晚于 500 ms）算失败。

`erase`（`destroy=erase`）单列，不与正常终局混同：它走另一条原生致死路径，本判据不覆盖它，
`erase`/控制组都不会让整票自动通过。本分析器也不做像素判定：`lastDrawnTc` 只是**读数**，
没有活跃绘制证据时不会写成「画面对上了」（`pixelAcceptance` 恒 false）。

只读两端日志；不跑游戏、不产生产品证据。`productAcceptance=false` 永远成立。

退出码：passed=0 failed=1 blocked=2 partial=3。
"""
import argparse
import json
import re
import sys
from pathlib import Path

MAX_DELAY_MS = 500

# #370 §3.1：主机自己在死亡那一帧关掉了根动画器，没有任何死亡剪辑在播的三具。
# 由名字而不是序号指定；调用方可用 --noclip 覆盖。
DEFAULT_NOCLIP = {
    'be0683affb0e41bbb699cb7125fdded6': '205:Mouser',
    '76bc43539fc24648bff4568c75c686d1': '212:Chicken',
    '1386da0f42fb4bcabc5be8feb16a7c38': '212:Snake',
}

SPAWN = re.compile(r'ROSTER-SPAWN idx=(\d+) guid=(\S+) label=(\S+)')
KILL = re.compile(r'ROSTER-KILL idx=(\d+) guid=(\S+) tc=(\d+) dead=(\d)')
OWNER = re.compile(
    r'ROSTER-DEATH-OWNER idx=(\d+) guid=(\S+) role=(\S+) wireId=(-?\d+) instance=(-?\d+) '
    r'method=(\S+) tc=(\d+)')
# 注意：`ROSTER-ROOT-LIFE` 后面必须紧跟 ` role=`，否则会吞掉 `-LIFE-BIND` / `-LIFE-END`。
LIFE = re.compile(
    r'ROSTER-ROOT-LIFE role=(\S+) guid=(\S+) label=(\S+) key=(\S+) wireId=(-?\d+) '
    r'instance=(-?\d+) tc=(\d+)')
LIFE_BIND = re.compile(
    r'ROSTER-ROOT-LIFE-BIND role=(\S+) guid=(\S+) label=(\S+) key=(\S+) wireId=(-?\d+) '
    r'instance=(-?\d+) tc=(\d+)')
GONE = re.compile(
    r'ROSTER-ROOT-GONE role=(\S+) guid=(\S+) label=(\S+) key=(\S+) wireId=(-?\d+) '
    r'instance=(-?\d+) tc=(\d+) lastAliveTc=(-?\d+) lastDrawnTc=(-?\d+) polls=(\d+)')
LIFE_END = re.compile(
    r'ROSTER-ROOT-LIFE-END role=(\S+) guid=(\S+) label=(\S+) key=(\S+) wireId=(-?\d+) '
    r'instance=(-?\d+) gone=(\d) polls=(\d+) lastAliveTc=(-?\d+) lastDrawnTc=(-?\d+) tc=(\d+)')

# 通过只有一种：确实观察到 GONE，且落在 500 ms 以内。
PASS_VERDICTS = ('OK',)
# 失败只有一种：观察到 GONE，但晚于 500 ms。这是产品缺陷方向。
FAIL_VERDICTS = ('LATE',)
# 其余一律是「没观察到 / 配不上 / 自相矛盾」：未核验，不是通过也不是缺陷。
BLOCK_VERDICTS = (
    'NOT_SPAWNED', 'AMBIGUOUS_HOST_ENTRIES', 'DUPLICATE_HOST_ROW', 'IDENTITY_MISMATCH',
    'WRONG_ROLE', 'UNKNOWN_METHOD', 'KILL_NOT_DEAD', 'OWNER_AFTER_KILL', 'NO_WIRE_ID',
    'NO_HOST_KILL', 'NO_CLIENT_WATCH', 'WRONG_CLIENT_ROLE', 'CLIENT_IDENTITY_MISMATCH',
    'AMBIGUOUS_WIRE_ID', 'DUPLICATE_LIFETIME', 'ORPHAN_GONE', 'INSTANCE_MISMATCH',
    'BIND_CONFLICT', 'FIELD_CONFLICT', 'PRECEDES_KILL', 'END_INCONSISTENT',
    'NO_LIFECYCLE_END', 'WINDOW_TOO_SHORT', 'NO_GONE_IN_WINDOW', 'NO_LIFE',
    'NO_LIFE',
)


def sub_ms(later, earlier):
    """`Environment.TickCount` 是 32 位回绕的；差值按模减去，不把回绕读成 40 亿毫秒。"""
    if later is None or earlier is None:
        return None
    return ((later - earlier + 0x80000000) & 0xFFFFFFFF) - 0x80000000


def _same(value, expected):
    return value is not None and expected is not None and value.lower() == expected.lower()


# ---------------------------------------------------------------- host side

def host_rows(text):
    """按 idx 收**列表**：重复行不覆盖，留给判定阶段 fail closed。"""
    spawns, kills, owners = {}, {}, {}
    for line in text.splitlines():
        m = SPAWN.search(line)
        if m:
            spawns.setdefault(int(m.group(1)), []).append(
                {'guid': m.group(2), 'label': m.group(3)})
            continue
        m = KILL.search(line)
        if m:
            kills.setdefault(int(m.group(1)), []).append(
                {'guid': m.group(2), 'tc': int(m.group(3)), 'dead': m.group(4) == '1'})
            continue
        m = OWNER.search(line)
        if m:
            owners.setdefault(int(m.group(1)), []).append(
                {'guid': m.group(2), 'role': m.group(3), 'wireId': int(m.group(4)),
                 'instance': int(m.group(5)), 'method': m.group(6), 'tc': int(m.group(7))})
    return spawns, kills, owners


# -------------------------------------------------------------- client side

class _Lifetime(object):
    """一具客机副本的一次生命：LIFE → (LIFE-BIND) → GONE → LIFE-END。"""

    def __init__(self, row):
        self.instance = row['instance']
        self.life = row
        self.binds = []
        self.gone = None
        self.end = None
        self.conflicts = []
        self.rejected_binds = []

    @property
    def guid(self):
        return self.life['guid']

    @property
    def label(self):
        return self.life['label']

    @property
    def open(self):
        return self.gone is None

    def wire(self):
        """这一具自己的 wire id；`LIFE-BIND` 只能把 -1 补成值，不能改成另一个值。"""
        if self.life['wireId'] >= 0:
            return self.life['wireId']
        for bind in self.binds:
            if bind['wireId'] >= 0:
                return bind['wireId']
        return -1


def client_rows(text):
    """按**文件顺序**（单进程单调）构造 lifetime；不静默丢重复/冲突行。"""
    lifetimes = []
    open_by_instance = {}
    orphan_gones = []
    rejected = []
    for line in text.splitlines():
        m = LIFE_BIND.search(line)
        if m:
            row = {'guid': m.group(2), 'label': m.group(3), 'key': m.group(4),
                   'wireId': int(m.group(5)), 'instance': int(m.group(6)), 'tc': int(m.group(7)),
                   'role': m.group(1)}
            life = open_by_instance.get(row['instance'])
            if life is None:
                # 未知 instance：拒绝了并留证，不猜它是哪一具。
                rejected.append({'kind': 'unknown-instance', 'row': row})
                continue
            bind = row
            if not _same(bind['guid'], life.guid):
                life.rejected_binds.append({'kind': 'guid-mismatch', 'row': bind})
                continue
            # 次序一律走 sub_ms：`Environment.TickCount` 会回绕，直接比原始 tc 会把合法的
            # 「LIFE tc=0xFFFFFF00 → BIND tc=0x10」误判成 bind 早于 LIFE。窗口远小于半量程。
            gap = sub_ms(bind['tc'], life.life['tc'])
            if gap is None or gap < 0:
                life.rejected_binds.append({'kind': 'bind-before-life', 'row': bind})
                continue
            current = life.wire()
            if bind['wireId'] < 0:
                life.rejected_binds.append({'kind': 'unknown-wire', 'row': bind})
                continue
            if current >= 0 and bind['wireId'] != current:
                # 想改绑成另一个 wire：身份冲突，整具 fail closed。
                life.conflicts.append({'kind': 'bind-conflict', 'row': bind,
                                       'expected': current})
                life.binds.append(bind)
                continue
            if life.gone is not None and sub_ms(bind['tc'], life.gone['tc']) > 0:
                # GONE 之后才来的 bind 属于下一具（夹具会在 id 复用时重新登记 LIFE）。
                life.rejected_binds.append({'kind': 'bind-after-gone', 'row': bind})
                continue
            life.binds.append(bind)
            continue
        m = LIFE_END.search(line)
        if m:
            row = {'guid': m.group(2), 'label': m.group(3), 'key': m.group(4),
                   'wireId': int(m.group(5)), 'instance': int(m.group(6)),
                   'gone': m.group(7) == '1', 'polls': int(m.group(8)),
                   'lastAliveTc': int(m.group(9)), 'lastDrawnTc': int(m.group(10)),
                   'tc': int(m.group(11)), 'role': m.group(1)}
            life = _latest_for(lifetimes, row['instance'])
            if life is None:
                rejected.append({'kind': 'end-without-life', 'row': row})
                continue
            if life.end is not None:
                if _same_end(life.end, row):
                    continue                        # 完全相同的重复行：无害
                life.conflicts.append({'kind': 'duplicate-end', 'row': row})
                continue
            life.end = row
            continue
        m = GONE.search(line)
        if m:
            row = {'guid': m.group(2), 'label': m.group(3), 'key': m.group(4),
                   'wireId': int(m.group(5)), 'instance': int(m.group(6)),
                   'tc': int(m.group(7)), 'lastAliveTc': int(m.group(8)),
                   'lastDrawnTc': int(m.group(9)), 'polls': int(m.group(10)),
                   'role': m.group(1)}
            life = open_by_instance.get(row['instance'])
            if life is None:
                orphan_gones.append(row)
                continue
            if life.gone is not None:
                if life.gone == row:
                    continue                        # 完全相同的重复行：无害
                life.conflicts.append({'kind': 'duplicate-gone', 'row': row})
                continue
            life.gone = row
            if open_by_instance.get(row['instance']) is life:
                del open_by_instance[row['instance']]
            continue
        m = LIFE.search(line)
        if m:
            row = {'guid': m.group(2), 'label': m.group(3), 'key': m.group(4),
                   'wireId': int(m.group(5)), 'instance': int(m.group(6)), 'tc': int(m.group(7)),
                   'role': m.group(1)}
            previous = open_by_instance.get(row['instance'])
            if previous is not None:
                # 上一条 lifetime 还没写 GONE 就又登记一次：无法唯一归属，fail closed。
                previous.conflicts.append({'kind': 'duplicate-lifetime', 'row': row})
                continue
            life = _Lifetime(row)
            lifetimes.append(life)
            open_by_instance[row['instance']] = life
            continue
    return {'lifetimes': lifetimes, 'orphanGones': orphan_gones, 'rejected': rejected}


def _latest_for(lifetimes, instance):
    for life in reversed(lifetimes):
        if life.instance == instance:
            return life
    return None


def _same_end(a, b):
    return (a['gone'] == b['gone'] and a['polls'] == b['polls']
            and a['lastAliveTc'] == b['lastAliveTc'] and a['lastDrawnTc'] == b['lastDrawnTc']
            and a['wireId'] == b['wireId'] and a['guid'].lower() == b['guid'].lower()
            and a['tc'] == b['tc'])


def _index_wire(client):
    """lifetime → wire 索引。同一 wire 上多条 → 判定阶段 fail closed。"""
    by_wire = {}
    for life in client['lifetimes']:
        wire = life.wire()
        if wire < 0:
            continue
        by_wire.setdefault(wire, []).append(life)
    return by_wire


# ---------------------------------------------------------------- criterion

def _client_identity_problem(life, guid, wire, expected_role):
    """客机这一具自己的身份：role / guid / wire 必须与主机那一具一致。

    **不比较** native instance：那是各进程自己的编号。
    """
    rows = [('life', life.life)]
    if life.gone is not None:
        rows.append(('gone', life.gone))
    if life.end is not None:
        rows.append(('end', life.end))
    for kind, row in rows:
        if not _same(row['role'], expected_role):
            return 'WRONG_CLIENT_ROLE', {'kind': kind, 'role': row['role']}
        if not _same(row['guid'], guid):
            return 'CLIENT_IDENTITY_MISMATCH', {'kind': kind, 'guid': row['guid']}
        # 只有**初始 LIFE** 允许 `wireId=-1`（等 LIFE-BIND 补上）。GONE 与 LIFE-END 是终点证据，
        # 必须带确定的 wire 且等于主机 owner 的 wire：拿 -1 蒙混会让「同一 instance 的 LIFE(wire7)
        # + GONE(wire=-1)」被当成配对成功。
        if row['wireId'] < 0:
            if kind == 'life':
                continue
            return 'CLIENT_IDENTITY_MISMATCH', {'kind': kind, 'wireId': row['wireId'],
                                                'reason': 'terminal-row-without-wire'}
        if row['wireId'] != wire:
            return 'CLIENT_IDENTITY_MISMATCH', {'kind': kind, 'wireId': row['wireId']}
    return None, None


def _criterion(guid, label, index, kill, owner, client, by_wire, max_ms):
    entry = {'guid': guid, 'label': label, 'index': index, 'productAcceptance': False,
             'pixelAcceptance': False,
             'killTc': kill['tc'], 'killDead': kill['dead'],
             'ownerWireId': owner['wireId'], 'ownerInstance': owner['instance'],
             'ownerRole': owner['role'], 'ownerMethod': owner['method'],
             'ownerTc': owner['tc']}
    wire = owner['wireId']

    lives = by_wire.get(wire) or []
    entry['clientWatchedWireIds'] = sorted(by_wire)
    same_guid_wires = sorted({
        life.wire() for life in client['lifetimes']
        if _same(life.guid, guid) and life.wire() >= 0 and life.wire() != wire})
    if not lives:
        entry['verdict'] = 'NO_CLIENT_WATCH'
        entry['note'] = '客机没有同一 wireId 的生命周期登记；同 GUID 的另一具不顶替'
        if same_guid_wires:
            entry['sameGuidWireIds'] = same_guid_wires
        return entry
    if len(lives) > 1:
        entry['verdict'] = 'AMBIGUOUS_WIRE_ID'
        entry['instances'] = sorted({life.instance for life in lives})
        entry['note'] = '同一 wireId 上有多条 lifetime，配对不唯一；不挑第一条'
        return entry
    life = lives[0]
    entry['clientInstance'] = life.instance
    entry['clientLifeTc'] = life.life['tc']
    entry['clientLabel'] = life.label
    if life.conflicts:
        kinds = sorted({item['kind'] for item in life.conflicts})
        entry['verdict'] = 'BIND_CONFLICT' if kinds == ['bind-conflict'] else 'DUPLICATE_LIFETIME'
        entry['conflicts'] = kinds
        entry['note'] = '这一具的登记/绑定行自相矛盾，fail closed'
        return entry
    if life.rejected_binds:
        entry['rejectedBinds'] = [item['kind'] for item in life.rejected_binds]
    verdict, detail = _client_identity_problem(life, guid, wire, 'B')
    if verdict is not None:
        entry['verdict'] = verdict
        entry.update(detail)
        entry['note'] = '客机这一具的身份（role/guid/wire）与主机那一具不一致'
        return entry

    gone = life.gone
    end = life.end
    if end is not None:
        entry['lifeEndTc'] = end['tc']
        entry['observationBracketMs'] = sub_ms(end['tc'], kill['tc'])
    if gone is None:
        entry['polls'] = end['polls'] if end is not None else None
        entry['lastAliveTc'] = end['lastAliveTc'] if end is not None else None
        entry['lastDrawnTc'] = end['lastDrawnTc'] if end is not None else None
        if end is None:
            entry['verdict'] = 'NO_LIFECYCLE_END'
            entry['note'] = ('这具副本有 LIFE 但没有 GONE 也没有 LIFE-END：观测窗口没有合法收尾，'
                             '不能判通过也不能判缺陷')
            return entry
        bracket = entry['observationBracketMs']
        if end['polls'] <= 0:
            entry['verdict'] = 'FIELD_CONFLICT'
            entry['note'] = 'END 的 polls=0：一帧都没轮询到，不能当「没消失」'
            return entry
        if bracket is not None and bracket < max_ms:
            entry['verdict'] = 'WINDOW_TOO_SHORT'
            entry['note'] = '窗口在判据到达前就结束了（%sms < %sms）' % (bracket, max_ms)
            return entry
        entry['verdict'] = 'NO_GONE_IN_WINDOW'
        entry['note'] = '窗口已满 %sms 仍未观察到对象失效：未核验（不判通过）' % bracket
        return entry

    entry['goneTc'] = gone['tc']
    entry['polls'] = gone['polls']
    entry['lastAliveTc'] = gone['lastAliveTc']
    entry['lastDrawnTc'] = gone['lastDrawnTc']
    entry['deltaMs'] = sub_ms(gone['tc'], kill['tc'])
    entry['drawnEvidence'] = 'seen' if gone['lastDrawnTc'] >= 0 else 'none'

    # ---- GONE 自身的可信度
    if gone['polls'] <= 0:
        entry['verdict'] = 'FIELD_CONFLICT'
        entry['note'] = 'GONE 的 polls=0：没有轮询证据就写终点行，不可信'
        return entry
    if sub_ms(gone['tc'], life.life['tc']) is None or sub_ms(gone['tc'], life.life['tc']) < 0:
        entry['verdict'] = 'FIELD_CONFLICT'
        entry['note'] = 'LIFE 的时标晚于 GONE，这一对行自相矛盾'
        return entry
    if gone['lastAliveTc'] >= 0 and sub_ms(gone['tc'], gone['lastAliveTc']) < 0:
        entry['verdict'] = 'FIELD_CONFLICT'
        entry['note'] = 'GONE 的 lastAliveTc 晚于 goneTc，这一行自相矛盾'
        return entry
    if gone['lastDrawnTc'] >= 0 and sub_ms(gone['tc'], gone['lastDrawnTc']) < 0:
        entry['verdict'] = 'FIELD_CONFLICT'
        entry['note'] = 'GONE 的 lastDrawnTc 晚于 goneTc，这一行自相矛盾'
        return entry
    if (gone['lastAliveTc'] >= 0 and gone['lastDrawnTc'] >= 0
            and sub_ms(gone['lastAliveTc'], gone['lastDrawnTc']) < 0):
        entry['verdict'] = 'FIELD_CONFLICT'
        entry['note'] = 'lastDrawnTc 晚于 lastAliveTc：绘制不可能发生在失效之后'
        return entry
    if gone['lastAliveTc'] < 0:
        entry['verdict'] = 'FIELD_CONFLICT'
        entry['note'] = 'polls>0 却没有 lastAliveTc，这一行自相矛盾'
        return entry

    # ---- LIFE-END 若存在，必须与同一次 lifetime 的 GONE 逐字段一致
    if end is not None:
        if not end['gone']:
            entry['verdict'] = 'END_INCONSISTENT'
            entry['note'] = '有 GONE，但 END 的 gone=0'
            return entry
        if (end['instance'] != life.instance or end['wireId'] != wire
                or not _same(end['guid'], guid)):
            entry['verdict'] = 'END_INCONSISTENT'
            entry['note'] = 'END 的身份（instance/wireId/guid）与这一具不一致'
            return entry
        if (end['polls'] != gone['polls'] or end['lastAliveTc'] != gone['lastAliveTc']
                or end['lastDrawnTc'] != gone['lastDrawnTc']):
            entry['verdict'] = 'END_INCONSISTENT'
            entry['note'] = 'END 的 polls/lastAliveTc/lastDrawnTc 与 GONE 不一致'
            return entry
        if sub_ms(end['tc'], gone['tc']) < 0:
            entry['verdict'] = 'END_INCONSISTENT'
            entry['note'] = 'END 时标早于 GONE'
            return entry

    # ---- 与主机击杀的关系
    if entry['deltaMs'] < 0:
        entry['verdict'] = 'PRECEDES_KILL'
        entry['note'] = '对象失效早于主机击杀时标，配对的不是同一次死亡'
        return entry
    if entry['deltaMs'] > max_ms:
        entry['verdict'] = 'LATE'
        return entry
    entry['verdict'] = 'OK'
    return entry


def _observation(guid, label, index, kill, owner, by_wire, kind):
    """控制组 / erase：只列观测，不套 500 ms 判据，也不让整票自动通过。"""
    entry = {'guid': guid, 'label': label, 'index': index, 'productAcceptance': False,
             'pixelAcceptance': False, 'kind': kind,
             'killTc': kill['tc'], 'ownerWireId': owner['wireId'],
             'ownerMethod': owner['method'], 'observationOnly': True}
    wire = owner['wireId']
    lives = (by_wire.get(wire) or []) if wire >= 0 else []
    if len(lives) == 1:
        life = lives[0]
        entry['clientInstance'] = life.instance
        entry['observedGone'] = life.gone is not None
        if life.gone is not None:
            entry['goneTc'] = life.gone['tc']
            entry['deltaMs'] = sub_ms(life.gone['tc'], kill['tc'])
            entry['lastAliveTc'] = life.gone['lastAliveTc']
            entry['lastDrawnTc'] = life.gone['lastDrawnTc']
            entry['polls'] = life.gone['polls']
        if life.end is not None:
            entry['lifeEndTc'] = life.end['tc']
            entry['observationBracketMs'] = sub_ms(life.end['tc'], kill['tc'])
    elif len(lives) > 1:
        entry['observedGone'] = None
        entry['note'] = '同一 wireId 上有多条 lifetime（只列观测，不配对）'
    else:
        entry['observedGone'] = None
        entry['note'] = ('没有 wire id，无法与客机副本配对' if wire < 0
                         else '客机没有同一 wireId 的 LIFE')
    entry['verdict'] = 'METHOD_ERASE' if kind == 'erase' else 'CONTROL'
    return entry


def analyze_logs(host_text, client_text, wanted=None, noclip=None, max_ms=MAX_DELAY_MS):
    spawns, kills, owners = host_rows(host_text)
    client = client_rows(client_text)
    by_wire = _index_wire(client)
    if noclip is None:
        noclip = dict(DEFAULT_NOCLIP)
    noclip = {key.lower(): value for key, value in noclip.items()}

    if wanted:
        wanted_list = [guid for guid in wanted]
    else:
        wanted_list = []
        for index in sorted(spawns):
            for row in spawns[index]:
                if row['guid'] not in wanted_list:
                    wanted_list.append(row['guid'])

    per_guid, unobserved, errors, erase, control = {}, [], [], [], []
    host_indexes = {}
    for index, rows in spawns.items():
        for row in rows:
            host_indexes.setdefault(row['guid'].lower(), []).append(index)

    for guid in wanted_list:
        indexes = sorted(set(host_indexes.get(guid.lower(), [])))
        if not indexes:
            per_guid[guid] = {'guid': guid, 'label': '-', 'index': None,
                              'verdict': 'NOT_SPAWNED', 'productAcceptance': False,
                              'pixelAcceptance': False}
            unobserved.append(guid)
            continue
        if len(indexes) > 1:
            per_guid[guid] = {
                'guid': guid, 'label': spawns[indexes[0]][0]['label'], 'indexes': indexes,
                'verdict': 'AMBIGUOUS_HOST_ENTRIES', 'productAcceptance': False,
                'pixelAcceptance': False,
                'note': '同一 GUID 在主机侧生成了多具，本分析器不对多条目做自动归属'}
            unobserved.append(guid)
            continue
        index = indexes[0]
        spawn_list = spawns.get(index) or []
        kill_list = kills.get(index) or []
        owner_list = owners.get(index) or []
        label = spawn_list[0]['label'] if spawn_list else '-'
        kill_row = kill_list[0] if kill_list else None
        owner_row = owner_list[0] if owner_list else None
        # 身份字段先落到每一条出口上，免得「为什么 blocked」只能靠 note 读。
        entry = {'guid': guid, 'label': label, 'index': index,
                 'productAcceptance': False, 'pixelAcceptance': False,
                 'killTc': kill_row['tc'] if kill_row else None,
                 'killDead': kill_row['dead'] if kill_row else None,
                 'ownerWireId': owner_row['wireId'] if owner_row else None,
                 'ownerInstance': owner_row['instance'] if owner_row else None,
                 'ownerRole': owner_row['role'] if owner_row else None,
                 'ownerMethod': owner_row['method'] if owner_row else None,
                 'ownerTc': owner_row['tc'] if owner_row else None}

        def fail(verdict, note, **extra):
            entry['verdict'] = verdict
            entry['note'] = note
            entry.update(extra)
            unobserved.append(guid)
            return entry

        if len(spawn_list) != 1:
            per_guid[guid] = fail('DUPLICATE_HOST_ROW', 'idx 上有 %d 条 ROSTER-SPAWN' % len(spawn_list))
            continue
        if not _same(spawn_list[0]['guid'], guid):
            per_guid[guid] = fail('IDENTITY_MISMATCH',
                                  'spawn.guid 与名单/击杀的 guid 不一致',
                                  spawnGuid=spawn_list[0]['guid'])
            continue
        if len(kill_list) != 1:
            per_guid[guid] = fail('NO_HOST_KILL' if not kill_list else 'DUPLICATE_HOST_ROW',
                                  'idx 上有 %d 条 ROSTER-KILL' % len(kill_list))
            continue
        if len(owner_list) != 1:
            per_guid[guid] = fail('NO_WIRE_ID' if not owner_list else 'DUPLICATE_HOST_ROW',
                                  'idx 上有 %d 条 ROSTER-DEATH-OWNER' % len(owner_list))
            continue
        kill = kill_list[0]
        owner = owner_list[0]
        if not (_same(kill['guid'], guid) and _same(owner['guid'], guid)
                and _same(kill['guid'], owner['guid'])):
            per_guid[guid] = fail('IDENTITY_MISMATCH',
                                  'spawn/kill/owner 的 guid 三者不一致',
                                  killGuid=kill['guid'], ownerGuid=owner['guid'])
            continue
        if not _same(owner['role'], 'A'):
            per_guid[guid] = fail('WRONG_ROLE', 'owner.role 不是权威端 A', ownerRole=owner['role'])
            continue
        method = owner['method'].lower()
        if method not in ('health', 'erase'):
            per_guid[guid] = fail('UNKNOWN_METHOD', 'owner.method 不是 health/erase',
                                  ownerMethod=owner['method'])
            continue
        if not kill['dead']:
            per_guid[guid] = fail('KILL_NOT_DEAD', 'ROSTER-KILL dead=0：没有发生死亡')
            continue
        gap = sub_ms(kill['tc'], owner['tc'])
        if gap is None or gap < 0:
            per_guid[guid] = fail('OWNER_AFTER_KILL', 'owner 的时标晚于击杀（%s ms）' % gap,
                                  ownerTc=owner['tc'])
            continue
        if owner['wireId'] < 0:
            per_guid[guid] = fail('NO_WIRE_ID', '产品表里这一具没有 wire id（显式 -1），不能配对')
            continue
        if method == 'erase':
            entry = _observation(guid, label, index, kill, owner, by_wire, 'erase')
            erase.append(guid)
            per_guid[guid] = entry
            continue
        if guid.lower() not in noclip:
            entry = _observation(guid, label, index, kill, owner, by_wire, 'control')
            control.append(guid)
            per_guid[guid] = entry
            continue
        entry = _criterion(guid, label, index, kill, owner, client, by_wire, max_ms)
        per_guid[guid] = entry
        if entry['verdict'] in FAIL_VERDICTS:
            errors.append('%s:%s' % (entry['verdict'].lower(), guid))

    criterion = [e for e in per_guid.values() if e.get('verdict') in
                 PASS_VERDICTS + FAIL_VERDICTS + BLOCK_VERDICTS]
    failed = any(e['verdict'] in FAIL_VERDICTS for e in criterion)
    blocked_entries = [e for e in criterion if e['verdict'] in BLOCK_VERDICTS]
    if failed:
        status = 'failed'
    elif blocked_entries:
        status = 'blocked'
    elif not criterion:
        status = 'partial'          # 没有无剪辑条目可判：不是通过（空集不能当证据）
    elif unobserved:
        status = 'partial'
    elif erase:
        # erase 走另一条原生致死路径：它单列，绝不让整票自动通过。
        status = 'partial'
    else:
        status = 'passed'
    return {
        'schema': 2, 'issue': 370,
        'criterion': '客机那具 native 对象在主机击杀后 500 ms 内实际失效（Unity 销毁判据），'
                     '按 wireId + 本端 instance + GUID/role 完整绑定',
        'productAcceptance': False,
        'pixelAcceptance': False,
        'ticketAutoPass': False,
        'maxDelayMs': max_ms,
        'noclip': {guid: noclip[guid.lower()] for guid in wanted_list
                   if guid.lower() in noclip},
        'criterionEntries': len(criterion),
        'observed': len(criterion) - len(blocked_entries),
        'unobserved': unobserved,
        'erase': erase,
        'eraseDoesNotPassTicket': True,
        'clientRejectedRows': client['rejected'],
        'clientOrphanGones': client['orphanGones'],
        'control': control,
        'perGuid': per_guid,
        'errors': errors,
        'boundaries': [
            '配对只用 wireId + 客机本端 instance：native instance id 是各进程自己的编号，两端不可比；'
            'GUID 会重复，按 GUID 配会绑错',
            'wire id 0 是合法键（src/EtgMultiplayerEntityIds.cs：0..65535 全部合法，0 不是哨兵）；'
            '只有负值才是「未知」',
            'gone 只来自 Unity 自己的销毁判据（Object == null / gameObject == null / '
            'MissingReferenceException），容器缺项不写 gone',
            '没有 GONE 一律未核验（NO_GONE_IN_WINDOW / WINDOW_TOO_SHORT / NO_LIFECYCLE_END），'
            '不判失败；只有确实观察到 GONE 且晚于 500 ms 才判 LATE',
            'erase（destroy=erase）走另一条原生致死路径，单列，不套本判据，也不让整票自动通过',
            '有死亡剪辑的控制组只列观测，不要求同一个 500 ms，同样不让整票自动通过',
            'lastDrawnTc 只是读数；没有活跃绘制证据时不当作像素通过（pixelAcceptance=false）',
            '同一 wire 多条 lifetime、重复冲突行、未知/冲突 bind 一律 fail closed，不静默取第一条',
            '时标比较全部走 sub_ms，支持 Environment.TickCount 的 32 位回绕',
            '合成用例只验证分析器，不充当原生证据',
        ],
        'status': status,
    }


def read_roster(path):
    guids = []
    for line in Path(path).read_text(encoding='utf-8', errors='replace').splitlines():
        line = line.strip()
        if not line or line.startswith('#'):
            continue
        guids.append(line.split('\t')[0].strip())
    return guids


def analyze(run, roster=None, noclip=None):
    run = Path(run)
    host_path = run / 'A' / 'realplay.log'
    client_path = run / 'B' / 'realplay.log'
    missing = [str(path) for path in (host_path, client_path) if not path.exists()]
    if missing:
        return {'schema': 2, 'issue': 370, 'productAcceptance': False,
                'pixelAcceptance': False, 'ticketAutoPass': False,
                'criterion': 'missing input', 'perGuid': {}, 'errors': ['missing:' + ','.join(missing)],
                'erase': [], 'control': [], 'unobserved': [], 'criterionEntries': 0,
                'boundaries': [], 'status': 'blocked'}
    wanted = read_roster(roster) if roster else None
    report = analyze_logs(host_path.read_text(encoding='utf-8', errors='replace'),
                          client_path.read_text(encoding='utf-8', errors='replace'),
                          wanted=wanted, noclip=noclip)
    report['run'] = str(run)
    report['roster'] = str(roster) if roster else None
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run', nargs='?', help='run directory holding A/realplay.log and B/realplay.log')
    parser.add_argument('--roster', help='roster TSV the run used')
    parser.add_argument('--noclip', help='comma separated guid[:label] of bodies with no death clip')
    parser.add_argument('--out')
    args = parser.parse_args()
    if not args.run:
        parser.error('run or --roster required')
    noclip = None
    if args.noclip:
        noclip = {}
        for item in args.noclip.split(','):
            item = item.strip()
            if not item:
                continue
            guid, _, label = item.partition(':')
            noclip[guid.strip().lower()] = label.strip() or guid.strip()
    report = analyze(args.run, args.roster, noclip)
    text = json.dumps(report, ensure_ascii=False, indent=1)
    if args.out:
        Path(args.out).write_text(text, encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    print('%-34s %-22s %8s %8s %8s %8s %6s %s' % (
        'guid', 'label', 'killTc', 'goneTc', 'deltaMs', 'bracket', 'polls', 'verdict'))
    for guid, entry in report['perGuid'].items():
        print('%-34s %-22s %8s %8s %8s %8s %6s %s' % (
            guid, entry.get('label', '-'), entry.get('killTc', '-'), entry.get('goneTc', '-'),
            entry.get('deltaMs', '-'), entry.get('observationBracketMs', '-'),
            entry.get('polls', '-'), entry['verdict']))
    print('status', report['status'], 'criterion', report.get('criterionEntries', 0),
          'erase', len(report.get('erase', [])), 'control', len(report.get('control', [])))
    return dict(passed=0, failed=1, blocked=2, partial=3)[report['status']]


if __name__ == '__main__':
    raise SystemExit(main())
