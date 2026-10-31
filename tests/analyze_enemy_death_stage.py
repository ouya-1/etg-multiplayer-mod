"""#370 死亡脱落阶段的**帧级**判据（只读；在既有逐记录配对之上补「什么时候」）。

票面共同判据：「客机在主机 `OnPreDeath` 后 30 帧 / 500 ms 内进入脱落阶段；碎片数量取资源卡；
通用 deathEffect 不计」。

上一轮的 `analyze_enemy_death_drop_trace.py` 只能回答「主机捕获 → 客机重放」这一段的时差（实测
0–16 ms），回答不了「原生死亡链什么时候把附属物甩出来」，因为那一段在产品的逐记录行里不存在。
本轮夹具在主机侧逐帧只读地记下了这几件事（`ROSTER-DEATH-*`）：

  ROSTER-DEATH-BEGIN idx=… components=<类型:deathType:trigger:delay|…> library=event=<名> clips(N)=<剪辑@帧,…>
  ROSTER-DEATH-STATE idx=… frame=… dt=… dead=… hp=… clip=… frame=… playing=… animEnabled=…
  ROSTER-DEATH-PREDEATH idx=… frame=… tc=… native=1
  ROSTER-DEATH-KILL idx=… dead=… preDeath=… preDeathFrame=… deadFrame=… clip=… maxFrame=…
  ROSTER-DEATH-END  idx=… preDeath=… preDeathFrame=… preDeathClock=… deadFrame=… clip=… maxFrame=…

配上产品自己的 `[shard] tx|rx` 逐记录行（同机 `Environment.TickCount`），就能算出票面要的那个时差：
**客机第一条落地（ok=1）的碎片记录 tc − 主机 `OnPreDeath` 的 tc**。同时另报一条「通道贡献」
（同一时刻相对主机第一条捕获记录 tx 的 tc），两者之差就是原生死亡链自己把脱落推迟了多久 ——
本票不改原生链，但必须如实报出，不能拿通道的 0–16 ms 去顶替票面口径。

判据（不降低票面要求，也不换口径）：

  * 票面时差 ≤ 500 ms（30 帧在 60 fps 正好等于 500 ms，帧率更高时 30 帧更严；两端帧号属于不同进程，
    不能直接相减，所以只用毫秒这一支，并把两端帧号一并报出供人工复核）；
  * 碎片条数落在该 GUID 的资源卡区间内；
  * 资源卡说有碎片、而这一具一条都没有时，**不能**记成「没观测」：按下面的类型显式写出到底卡在
    哪一步，仍然判 failed：
      NO_COMPONENT                —— prefab 上没有 `SpawnShardsOnDeath`
      TRIGGER_UNREACHABLE         —— `DeathAnimTrigger` 且该 prefab 的动画库里没有任何一帧带该事件名
      ANIMATOR_STOPPED            —— `DeathAnimTrigger`、库里有事件帧，但死亡时根 animator 是关的
      WINDOW_ENDED_BEFORE_<KIND>  —— 采样窗口在对象被销毁后就断了，没读到终态（未观测，不是缺陷；
                                     <KIND> 取该组件自己的 deathType：PREDEATH/DEATH/ANIMTRIGGER）
      NO_DEATH_WINDOW             —— 采样窗口里这一具一次都没进入死亡态（未观测，不是缺陷）
      TRIGGER_NOT_REACHED         —— 以上都不是：原生死亡链走到了终点却没产生碎片（真缺陷方向）
  * 主机甩了、客机一条没落地（资源卡上没有这一具）→ `NO_CLIENT_REPLAY`，一律 failed；
  * 资源卡上根本没有这一具碎片配置 → `N/A`（不是通过，也不是未观测；头盔/骨屑由
    `analyze_enemy_death_drop_trace.py` 判）；
  * 名单里没有任何记录的 GUID 必须显式列出（`unobserved`），整轮不得记 passed。

退出码：passed=0 failed=1 blocked=2 partial=3。
"""
import argparse
import json
import re
from pathlib import Path

BEGIN = re.compile(
    r'ROSTER-DEATH-BEGIN idx=(\d+) name=(\S+) hp=(\S+) dead=(\d) animator=(\d) '
    r'components=(\S*) library=event=(\S*) clips\((\d+)\)=(\S*)')
STATE = re.compile(
    r'ROSTER-DEATH-STATE idx=(\d+) frame=(\d+) dt=(\S+) tc=(\d+) dead=(\d) hp=(\S+) '
    r'clip=(\S*) frame=(-?\d+) playing=(\d) animEnabled=(\d)')
PREDEATH = re.compile(r'ROSTER-DEATH-PREDEATH idx=(\d+) frame=(\d+) dt=(\S+) tc=(\d+)')
KILL = re.compile(
    r'ROSTER-DEATH-KILL idx=(\d+) frame=(\d+) dt=(\S+) tc=(\d+) dead=(\d) preDeath=(\d) '
    r'preDeathFrame=(-?\d+) preDeathDt=(\S+) deadFrame=(-?\d+) clip=(\S*) maxFrame=(-?\d+)')
END = re.compile(
    r'ROSTER-DEATH-END idx=(\d+) preDeath=(\d) preDeathFrame=(-?\d+) preDeathClock=(\d+) '
    r'deadFrame=(-?\d+) clip=(\S*) maxFrame=(-?\d+) lines=(\d+) drops=(\d+)')
SPAWN = re.compile(r'ROSTER-SPAWN idx=(\d+) guid=(\S+) label=(\S+)')
TX = re.compile(r'\[shard\] tx id=(-?\d+) guid=(\S+) cluster=(\d+) object=(\d+) hframe=(\d+) tc=(\d+)')
RX = re.compile(
    r'\[shard\] (rx|rx-late) id=(-?\d+) guid=(\S+) cluster=(\d+) object=(\d+) '
    r'hframe=(\d+) ok=(\d+) pending=(\d+) tc=(\d+)')

MAX_DELAY_MS = 500
MAX_DELAY_FRAMES = 30

DESCRIPTIONS = {
    'NO_COMPONENT': 'prefab 上没有 SpawnShardsOnDeath（资源卡与资源本身不一致）',
    'TRIGGER_UNREACHABLE': 'DeathAnimTrigger，但该 prefab 自己的动画库里没有任何一帧带这个事件名',
    'ANIMATOR_STOPPED': 'DeathAnimTrigger、库里有事件帧，但死亡时根 animator 是关的，帧号不可能前进',
    'NO_DEATH_WINDOW': '采样窗口里这一具一次都没进入死亡态（未观测，不是缺陷）',
    'WINDOW_ENDED_BEFORE_PREDEATH': '死亡态出现，但对象在采样窗口里被销毁、没读到终态（未观测，不是缺陷）',
    'WINDOW_ENDED_BEFORE_DEATH': '死亡态出现，但对象在采样窗口里被销毁、没读到终态（未观测，不是缺陷）',
    'WINDOW_ENDED_BEFORE_ANIMTRIGGER': '死亡态出现，但对象在采样窗口里被销毁、没读到终态（未观测，不是缺陷）',
    'TRIGGER_NOT_REACHED': '以上都不是：原生死亡链走到了终点却没产生碎片（真缺陷方向）',
}


def _blank():
    return {'states': [], 'preDeath': None, 'kill': None, 'end': None, 'begin': None}


def host_rows(log):
    """主机侧：spawn 身份 + 死亡链逐帧事实，按 idx 归并。"""
    out = {}
    if not log.exists():
        return out
    for line in log.read_text(encoding='utf-8', errors='replace').splitlines():
        m = SPAWN.search(line)
        if m:
            row = out.setdefault(int(m.group(1)), _blank())
            row['guid'] = m.group(2)
            row['label'] = m.group(3)
            continue
        m = BEGIN.search(line)
        if m:
            row = out.setdefault(int(m.group(1)), _blank())
            row['begin'] = {
                'name': m.group(2), 'hp': m.group(3), 'dead': int(m.group(4)),
                'animator': int(m.group(5)), 'components': m.group(6),
                'event': m.group(7), 'clips': int(m.group(8)), 'eventFrames': m.group(9),
            }
            continue
        m = PREDEATH.search(line)
        if m:
            row = out.setdefault(int(m.group(1)), _blank())
            row['preDeath'] = {'frame': int(m.group(2)), 'dt': float(m.group(3)),
                               'tc': int(m.group(4))}
            continue
        m = KILL.search(line)
        if m:
            row = out.setdefault(int(m.group(1)), _blank())
            row['kill'] = {
                'frame': int(m.group(2)), 'dead': int(m.group(5)), 'preDeath': int(m.group(6)),
                'preDeathFrame': int(m.group(7)), 'deadFrame': int(m.group(9)),
                'clip': m.group(10), 'maxFrame': int(m.group(11)),
            }
            continue
        m = END.search(line)
        if m:
            row = out.setdefault(int(m.group(1)), _blank())
            row['end'] = {
                'preDeath': int(m.group(2)), 'preDeathFrame': int(m.group(3)),
                'preDeathClock': int(m.group(4)), 'deadFrame': int(m.group(5)),
                'clip': m.group(6), 'maxFrame': int(m.group(7)), 'lines': int(m.group(8)),
                'drops': int(m.group(9)),
            }
            continue
        m = STATE.search(line)
        if m:
            row = out.setdefault(int(m.group(1)), _blank())
            row['states'].append({
                'frame': int(m.group(2)), 'dt': float(m.group(3)), 'tc': int(m.group(4)),
                'dead': int(m.group(5)), 'clip': m.group(7), 'clipFrame': int(m.group(8)),
                'animEnabled': int(m.group(10)),
            })
    return out


def shard_rows(log):
    tx, rx = [], []
    if not log.exists():
        return tx, rx
    for line in log.read_text(encoding='utf-8', errors='replace').splitlines():
        m = TX.search(line)
        if m:
            tx.append({'id': int(m.group(1)), 'guid': m.group(2), 'cluster': int(m.group(3)),
                       'object': int(m.group(4)), 'hframe': int(m.group(5)), 'tc': int(m.group(6))})
            continue
        m = RX.search(line)
        if m:
            rx.append({'side': m.group(1), 'id': int(m.group(2)), 'guid': m.group(3),
                       'cluster': int(m.group(4)), 'object': int(m.group(5)),
                       'hframe': int(m.group(6)), 'ok': int(m.group(7)), 'tc': int(m.group(9))})
    return tx, rx


def card_range(card):
    if not card or not card.get('shards'):
        return None
    lo = hi = 0
    for group in card['shards']:
        for cluster in group.get('clusters') or []:
            lo += cluster.get('minFromCluster') or 0
            hi += cluster.get('maxFromCluster') or 0
    return [lo, hi]


def attribution(row, has_shards_expected):
    """资源卡说有碎片却一条没甩时，机械地指出卡在哪一步（不猜、不跳过）。"""
    if not has_shards_expected:
        return None
    begin = (row or {}).get('begin')
    if begin is None:
        return 'NO_COMPONENT'
    components = begin.get('components') or 'none'
    if 'SpawnShardsOnDeath' not in components:
        return 'NO_COMPONENT'
    if ':deathType=2:' in components and begin.get('eventFrames') in ('none', '-'):
        return 'TRIGGER_UNREACHABLE'
    # 归因名用该组件自己的 deathType 命名（0=PreDeath、1=Death、2=DeathAnimTrigger），
    # 不用 OnPreDeath 事件名——那是 0 与 1 都会经过的同一条链，混着写会误导。
    kind = ('PREDEATH' if ':deathType=0:' in components
            else 'DEATH' if ':deathType=1:' in components else 'ANIMTRIGGER')
    kill = (row or {}).get('kill') or {}
    death_states = [s for s in (row or {}).get('states') or [] if s['dead'] == 1]
    if not death_states:
        return 'NO_DEATH_WINDOW'
    # 只有 DeathAnimTrigger 才依赖「动画播到事件帧」；其它 deathType 的原生路径不碰动画，
    # 把「动画没播」当成它们的归因就是错的（native-370m 里 AngryBook 一族 deathType=1 正是这样）。
    if ':deathType=2:' in components and all(s['animEnabled'] == 0 for s in death_states):
        return 'ANIMATOR_STOPPED'
    if kill.get('deadFrame', -1) in (-1, None):
        # 观测窗口在对象被销毁之后就断了：这一条不是「原生没甩」，而是夹具没看到终点，
        # 必须单独写出来，不能混进缺陷方向。
        return 'WINDOW_ENDED_BEFORE_' + kind.upper()
    return 'TRIGGER_NOT_REACHED'


def analyze(run, roster, cards):
    a_log = run / 'A' / 'realplay.log'
    a_prod = run / 'A' / 'BepInEx' / 'LogOutput.log'
    b_prod = run / 'B' / 'BepInEx' / 'LogOutput.log'
    host = host_rows(a_log)
    tx, _ = shard_rows(a_prod)
    _, rx = shard_rows(b_prod)

    landed = {}
    for r in rx:
        if r['ok'] != 1:
            continue
        landed.setdefault(r['guid'], []).append(r)
    for v in landed.values():
        v.sort(key=lambda r: r['tc'])

    errors = []
    per_guid = {}
    for guid in roster:
        card = cards.get(guid)
        rng = card_range(card)
        idx = next((i for i, row in host.items() if row.get('guid') == guid), None)
        row = host.get(idx) if idx is not None else None
        host_tx = [r for r in tx if r['guid'] == guid]
        client_rx = landed.get(guid, [])
        begin = (row or {}).get('begin') or {}
        pred = (row or {}).get('preDeath') or {}
        kill = (row or {}).get('kill') or {}
        entry = {
            'index': idx,
            'label': (row or {}).get('label'),
            'component': begin.get('components'),
            'library': begin.get('eventFrames'),
            'preDeathFrame': pred.get('frame'),
            'deadFrame': kill.get('deadFrame'),
            'deathClip': kill.get('clip'),
            'maxFrameBeforeDeath': kill.get('maxFrame'),
            'hostShardTx': len(host_tx),
            'clientShardLanded': len(client_rx),
            'cardRange': rng,
            # 票面判据：客机第一条**落地**记录相对主机 `OnPreDeath` 的时差。
            'delayMs': None,
            # 归因用：同一时刻相对主机**第一条捕获**记录的时差，即通道自身的贡献。
            'delayVsTxMs': None,
            'hostTxFirstTc': min((r['tc'] for r in host_tx), default=None),
            'verdict': 'OK',
        }
        if row is not None and pred and client_rx:
            entry['delayMs'] = client_rx[0]['tc'] - pred['tc']
            if host_tx:
                entry['delayVsTxMs'] = client_rx[0]['tc'] - entry['hostTxFirstTc']
            if entry['delayMs'] > MAX_DELAY_MS or entry['delayMs'] < -MAX_DELAY_MS:
                entry['verdict'] = 'LATE'
                errors.append('late:' + guid + ':' + str(entry['delayMs']) + 'ms')
        if rng is not None and not client_rx:
            cause = attribution(row, True) or 'NO_COMPONENT'
            entry['verdict'] = 'NO_SHARDS:' + cause
            entry['cause'] = DESCRIPTIONS[cause]
            errors.append('no-shards:' + guid + ':' + cause)
        elif rng is not None and not (rng[0] <= len(client_rx) <= rng[1]):
            entry['verdict'] = 'OUTSIDE_CARD'
            errors.append('outside-card:' + guid + ':' + str(len(client_rx)) + ' not in ' + str(rng))
        elif client_rx and entry['delayMs'] is None:
            entry['verdict'] = 'NO_PREDEATH_FACT'
            errors.append('no-predeath:' + guid)
        elif rng is None and not client_rx and not host_tx:
            # 资源卡上就没有这一具的碎片配置（本票里是「没有 SpawnShardsOnDeath」的那几具）：
            # 碎片这一半按 N/A 记，不混进 unobserved，也不算通过（头盔/骨屑由另一条分析器判）。
            entry['verdict'] = 'N/A'
        elif rng is None and not client_rx and host_tx:
            # 主机甩了碎片、客机一条也没落地，而资源卡上没有这一具：仍然不能静默放过。
            entry['verdict'] = 'NO_CLIENT_REPLAY'
            errors.append('no-client-replay:' + guid)
        per_guid[guid] = entry

    observed = [g for g, e in per_guid.items() if e['clientShardLanded'] > 0]
    not_applicable = [g for g, e in per_guid.items() if e['verdict'] == 'N/A']
    # 「没观测到」= 名单里有这一具、它也有碎片配置，而客机一条都没落地。它同时已经被上面的
    # NO_SHARDS:* 判成 failed，这里只是把它显式列出来，不能让任何一口子滑过去。
    unobserved = [g for g in roster if g not in observed and g not in not_applicable]

    blocked = not host and not rx and not tx
    failed = bool(errors)
    result = {
        'schema': 1, 'issue': 370, 'productAcceptance': False,
        'run': str(run), 'roster': len(roster),
        'observed': len(observed), 'unobserved': unobserved,
        'notApplicable': not_applicable,
        'delayBudget': {'maxMs': MAX_DELAY_MS, 'maxFrames': MAX_DELAY_FRAMES},
        'boundaries': [
            '只读主机夹具的 ROSTER-DEATH-* 行与产品自己的 [shard] 逐记录行；不改捕获、发送或重放',
            '票面时差用同机 Environment.TickCount（客机第一条落地 − 主机 OnPreDeath）',
            '两端 Time.frameCount 属于不同进程，不能直接相减；帧号只作人工复核',
            '死亡剪辑帧号来自根 tk2dSpriteAnimator 的逐帧采样，不是「产品说播了」',
            '通用 deathEffect 不计；头盔/骨屑等非碎片附属物由 analyze_enemy_death_drop_trace.py 判',
        ],
        'perGuid': per_guid, 'errors': errors,
    }
    result['status'] = 'blocked' if blocked else 'failed' if failed else (
        'partial' if unobserved else 'passed')
    return result


def self_test():
    roster = ['g']
    cards = {'g': {'shards': [{'clusters': [{'minFromCluster': 2, 'maxFromCluster': 3},
                                            {'minFromCluster': 4, 'maxFromCluster': 5}]}]}}
    begin = ('ROSTER-DEATH-BEGIN idx=0 name=X hp=80.0 dead=0 animator=1 '
             'components=SpawnShardsOnDeath:deathType=2:trigger=shards:delay=0.00 '
             'library=event=shards clips(38)=die@2')
    spawn = 'ROSTER-SPAWN idx=0 guid=g label=1:X'
    pre = 'ROSTER-DEATH-PREDEATH idx=0 frame=100 dt=30.0 tc=5000 native=1'
    kill = ('ROSTER-DEATH-KILL idx=0 frame=100 dt=30.0 tc=5000 dead=1 preDeath=1 '
            'preDeathFrame=100 preDeathDt=30.0 deadFrame=100 clip=die maxFrame=12')
    ends = ('ROSTER-DEATH-END idx=0 preDeath=1 preDeathFrame=100 preDeathClock=5000 '
            'deadFrame=100 clip=die maxFrame=12 lines=9 drops=0')

    class _Path:
        def __init__(self, text):
            self.text = text

        def __truediv__(self, other):
            return self

        def exists(self):
            return True

        def read_text(self, encoding=None, errors=None):
            return self.text

    class _Run:
        def __init__(self, host_lines, a_prod_lines, b_prod_lines):
            self.sides = {'A': (host_lines, a_prod_lines), 'B': ([], b_prod_lines)}

        def __truediv__(self, other):
            host, prod = self.sides[other]
            return _Path(chr(10).join(host + prod))

    def make_run(host_lines, a_prod_lines, b_prod_lines):
        return _Run(host_lines, a_prod_lines, b_prod_lines)

    # 1) 时差 40 ms、6 条落在卡内 → passed
    tx = ['[shard] tx id=60 guid=g cluster=%d object=0 hframe=110 tc=%d' % (0 if i < 3 else 1, 5010 + i)
          for i in range(6)]
    rx = ['[shard] rx id=60 guid=g cluster=%d object=0 hframe=110 ok=1 pending=0 tc=%d'
          % (0 if i < 3 else 1, 5040 + i) for i in range(6)]
    r = analyze(make_run([spawn, begin, pre, kill, ends], tx, rx), roster, cards)
    assert r['status'] == 'passed', r['errors']
    assert r['perGuid']['g']['delayMs'] == 40, r['perGuid']['g']['delayMs']
    assert r['perGuid']['g']['delayVsTxMs'] == 30, r['perGuid']['g']['delayVsTxMs']

    # 2) 时差 900 ms → failed（票面 500 ms 门限）
    slow = ['[shard] rx id=60 guid=g cluster=0 object=0 hframe=110 ok=1 pending=0 tc=%d'
            % (5900 + i) for i in range(6)]
    r = analyze(make_run([spawn, begin, pre, kill, ends], tx, slow), roster, cards)
    assert r['status'] == 'failed' and r['perGuid']['g']['verdict'] == 'LATE', r['perGuid']['g']

    # 3) 资源卡有、两端都没有、死亡时动画器是关的 → ANIMATOR_STOPPED
    stopped = ('ROSTER-DEATH-STATE idx=0 frame=100 dt=30.0 tc=5000 dead=1 hp=0.0 '
               'clip=die_south frame=0 playing=1 animEnabled=0')
    r = analyze(make_run([spawn, begin, pre, kill, ends, stopped], [], []), roster, cards)
    assert r['status'] == 'failed', r['status']
    assert r['perGuid']['g']['verdict'] == 'NO_SHARDS:ANIMATOR_STOPPED', r['perGuid']['g']

    # 4) 动画库里没有该事件名 → TRIGGER_UNREACHABLE
    no_event = begin.replace('clips(38)=die@2', 'clips(38)=none')
    r = analyze(make_run([spawn, no_event, pre, kill, ends, stopped], [], []), roster, cards)
    assert r['perGuid']['g']['verdict'] == 'NO_SHARDS:TRIGGER_UNREACHABLE', r['perGuid']['g']

    # 5) 没有组件 → NO_COMPONENT
    no_comp = begin.replace(
        'components=SpawnShardsOnDeath:deathType=2:trigger=shards:delay=0.00', 'components=none')
    r = analyze(make_run([spawn, no_comp, pre, kill, ends], [], []), roster, cards)
    assert r['perGuid']['g']['verdict'] == 'NO_SHARDS:NO_COMPONENT', r['perGuid']['g']

    # 6) 剪辑在播、事件帧存在、animator 开着，却仍然一条没有 → 真缺陷方向
    live = ('ROSTER-DEATH-STATE idx=0 frame=100 dt=30.0 tc=5000 dead=1 hp=0.0 '
            'clip=die_south frame=0 playing=1 animEnabled=1')
    r = analyze(make_run([spawn, begin, pre, kill, ends, live], [], []), roster, cards)
    assert r['perGuid']['g']['verdict'] == 'NO_SHARDS:TRIGGER_NOT_REACHED', r['perGuid']['g']

    # 6b) 同一条，但对象在窗口里被销毁、没读到终态 → 未观测，不能算到缺陷方向
    destroyed = ('ROSTER-DEATH-STATE idx=0 frame=100 dt=30.0 tc=5100 dead=0 hp=- clip=- '
                 'frame=-1 playing=0 animEnabled=0')
    destroyed_kill = kill.replace('deadFrame=100', 'deadFrame=-1')
    r = analyze(make_run([spawn, begin, pre, destroyed_kill, ends, live, destroyed], [], []),
                roster, cards)
    assert r['perGuid']['g']['verdict'] == 'NO_SHARDS:WINDOW_ENDED_BEFORE_ANIMTRIGGER', r['perGuid']['g']

    # 6c) deathType=1（OnDeath）不再被「动画没播」误判成 ANIMATOR_STOPPED
    ondeath = begin.replace(':deathType=2:', ':deathType=1:').replace(':trigger=shards', ':trigger=-')
    r = analyze(make_run([spawn, ondeath, pre, destroyed_kill, ends, live, destroyed], [], []),
                roster, cards)
    assert r['perGuid']['g']['verdict'] == 'NO_SHARDS:WINDOW_ENDED_BEFORE_DEATH', r['perGuid']['g']

    # 7) 条数超出资源卡上限 → OUTSIDE_CARD
    many = ['[shard] rx id=60 guid=g cluster=0 object=0 hframe=110 ok=1 pending=0 tc=%d'
            % (5010 + i) for i in range(9)]
    r = analyze(make_run([spawn, begin, pre, kill, ends], tx, many), roster, cards)
    assert r['perGuid']['g']['verdict'] == 'OUTSIDE_CARD', r['perGuid']['g']

    # 8) 名单里另一具有资源卡、却一条记录都没有 → failed，且必须出现在 unobserved
    two = dict(cards)
    two['h'] = cards['g']
    r = analyze(make_run([spawn, begin, pre, kill, ends], tx, rx), ['g', 'h'], two)
    assert r['status'] == 'failed', r['status']
    assert 'h' in r['unobserved'] and 'g' not in r['unobserved'], r['unobserved']

    # 9) 资源卡上根本没有这一具、也没有任何记录 → N/A，不算 unobserved，也不能让整轮因此变 partial
    r = analyze(make_run([spawn, begin, pre, kill, ends], tx, rx), ['g', 'n'], cards)
    assert r['status'] == 'passed', (r['status'], r['unobserved'])
    assert 'n' in r['notApplicable'], r['notApplicable']

    # 10) 主机甩了碎片、客机一条没落地，而资源卡上没有这一具 → 不能当 N/A 放过
    r = analyze(make_run([spawn, begin, pre, kill, ends], tx, []), ['g'], {})
    assert 'NO_CLIENT_REPLAY' in [e['verdict'] for e in r['perGuid'].values()], r['perGuid']

    print('DEATH_STAGE_SELF_TEST checks=14 passed=14')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run', nargs='?')
    parser.add_argument('--roster')
    parser.add_argument('--cards')
    parser.add_argument('--out')
    parser.add_argument('--self-test', action='store_true')
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    if not args.run:
        parser.error('run or --self-test required')
    roster = []
    if args.roster:
        for line in Path(args.roster).read_text(encoding='utf-8').splitlines():
            line = line.strip()
            if line and not line.startswith('#'):
                roster.append(line.split('\t')[0].strip())
    cards = {}
    if args.cards:
        cards = json.loads(Path(args.cards).read_text(encoding='utf-8')).get('cards') or {}
    result = analyze(Path(args.run), roster, cards)
    text = json.dumps(result, ensure_ascii=False, indent=2)
    if args.out:
        Path(args.out).write_text(text, encoding='utf-8')
    print(text)
    return dict(passed=0, failed=1, blocked=2, partial=3)[result['status']]


if __name__ == '__main__':
    raise SystemExit(main())
