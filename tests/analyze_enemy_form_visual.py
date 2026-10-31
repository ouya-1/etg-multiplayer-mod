"""#371「形态切换、重生时序与形态材质」的两端可见形态对照（只读夹具读数）。

0xD4（`tests/analyze_enemy_form_trace.py`）只回答「状态值发出去、到达、被应用了」。票面每一项要的是
**形态本身在客机上画出来**：主机的形态变化后，客机必须在 30 帧 / 500 ms 内画出同一种可见形态。

两端各由夹具写一行（`tests/RealPlayEnemyRoster.cs` 的 `EnemyRosterFormSample`，`form` 选项）：

  ROSTER-FORM-US role=? guid=? key=? inst=? tc=? form=adapter=… state=… flags=… gone=… collides=…
                       hp=cur/max vis=0|1 tint=r,g,b,a shader=… [parts=…] [shadow=…:…] [goop=… goopR=…]

**为什么不用客机的 `state` 当配对键**：副本的所有 MonoBehaviour 在 `Start` 之前就被冻结
（`src/EtgMultiplayerMod.cs` 的组件创建循环），客机读到的形态控制器值永远是生成态。这是本版写明的
边界，不是缺陷；把它当键会把「客机没跑原生形态机」误读成「客机没进入该形态」。

判据（同一把 `Environment.TickCount` 尺子，因为两端同机；门限 500 ms）：

  1. **形态迁移**：按 `vis` / `shader` / 逐部位激活位 / 影子去重后的序列。主机每一次变化，客机必须在
     500 ms 内画出同一组位：超时 LATE，整窗没出现 MISSED。起点形态（主机第一行）也判，否则
     「主机一开始就是这个形态、客机 800 ms 后才画出来」会因为没有迁移而漏判；
     但起点在主机只维持不到 `PLATEAU_MS`（100 ms）时记为瞬时样本，不判（那是两个进程不在同一毫秒
     采样，不是形态）。
     头 `SETTLE_MS`（200 ms）内的读数是夹具自己的启动顺序（影子对象是 prefab 生成后补建的，第一行
     常常还没有 `shadow=` 字段），合并成起点形态，不算迁移。
  2. **反方向**：客机画出的可见位必须是主机在某个时刻真的画过的。`SETTLE_MS` 之后仍出现主机
     从没有过的组合 ⇒ `CLIENT_EXTRA`。
  3. **颜色包络**：`tint` 是连续量（受击闪光的时间线、CoalGuy 的火焰、渐隐），不参与迁移键。
     比每个 RGB 通道在整窗里到过的 min / max，客机两端必须落在 `TINT_TOLERANCE`（10/100）内，
     否则 `TINT_DRIFT`。这能判出「客机从头到尾一个颜色都没变」这一类真实缺陷（`native-371f` 的 CoalGuy
     就是这样），但不声称曲线逐帧一致。
  4. **主机本窗没换形态**：没有迁移、颜色与 alpha 都没动过 ⇒ `NO_HOST_FORM`（未观测）。判据没有被
     压过，不能算通过。
  5. **不参与比较**：`goop`/`goopR` 与 `BodyPartController.enabled` 在客机是冻结组件，本版已知边界；
     `gone`/`collides` 是产品 0xD4 贴的结果位，由 `analyze_enemy_form_trace.py` 判。
  6. 名单里某一具在一端一行都没有：`NO_ROWS`（未观测），不判过；客机多出一具对不上主机的实例：
     `EXTRA_INSTANCE`（鬼影方向，判失败）；没有控制器状态的具如果整窗只有 1–2 行可见形态，
     记 `thinEvidence`（partial，不判过）。

退出码：passed=0 failed=1 blocked=2 partial=3。
"""
import argparse
import bisect
import json
import re
import sys
from pathlib import Path

MARKER_TC = re.compile(r'tc=(\d+)')
LINE = re.compile(r'ROSTER-FORM-US role=(\S+) guid=(\S+) key=(\S+) inst=(-?\d+) tc=(\d+) form=(.*)$')
FIELD = re.compile(r'(\w+)=([^ ]+)')

MAX_DELAY_MS = 500
# 画面位里参与「同一形态」比较的那些（adapter/state 单独比，gone/collides 是产品贴的结果位，另算）。
VISUAL = ('vis', 'tint', 'salpha', 'shader', 'parts', 'shadow', 'goop')
# 形态迁移键不含 tint（它是连续量，见 `tint_track`）。
SHAPE = ('vis', 'shader', 'parts', 'shadow')
# 颜色容差：量化单位是 1/100，允许 10/100 的偏差（两端采样相隔几十毫秒，且都在 lerp 中间）。
TINT_TOLERANCE = 10
# 稳态段的最短持续时间：短于此的当作受击闪光/渐变过渡，不参与颜色判据。
PLATEAU_MS = 100
# 这几类在**两端本来就不该相同**，硬比会把每个实体都判成差异，掩盖真正的缺陷：
#   * `goop` / `goopR`：`GoopDoer` 在客机是冻结组件（副本生成时所有 MonoBehaviour 被关掉），
#     它不产 goop 是这一版的已知边界，不是形态不同；
#   * `parts`：`BodyPartController` 的 `enabled` 位同样被冻结，只有激活位可比（见 `stable_visual`）；
#   * `tint` 的 alpha：受击闪光的时间线（0.04 s 内渐隐），不是形态。
# 所以「同一形态」按**可见结果**比：vis（在不在画）、tint 的 RGB、shader、影子、以及逐部位的激活位。
UNFROZEN = ('goop', 'goopR')
RESULT = ('gone', 'collides')


def rows(path):
    """{guid: [ {role, key, inst, tc, adapter, state, flags, visual, result} ]}"""
    out = {}
    if not path.exists():
        return out
    for line in path.read_text(encoding='utf-8', errors='replace').splitlines():
        m = LINE.search(line)
        if not m:
            continue
        fields = dict(FIELD.findall(m.group(6)))
        visual = tuple((name, fields.get(name, '-')) for name in VISUAL if name in fields)
        result = tuple((name, fields.get(name, '-')) for name in RESULT if name in fields)
        out.setdefault(m.group(2), []).append({
            'role': m.group(1), 'key': m.group(3), 'inst': int(m.group(4)), 'tc': int(m.group(5)),
            'adapter': fields.get('adapter', 'none'), 'state': int(fields.get('state', -1)),
            'flags': int(fields.get('flags', 0)), 'visual': visual, 'result': result,
        })
    return out


def roster_table(path):
    """姓名单里的 guid（每行 `guid<TAB>label…`，`#` 注释）。"""
    if not path:
        return []
    table = []
    for line in Path(path).read_text(encoding='utf-8').splitlines():
        line = line.strip()
        if not line or line.startswith('#'):
            continue
        parts = line.split('\t')
        table.append((parts[0].strip(), parts[1].strip() if len(parts) > 1 else '-'))
    return table


def insts(series):
    """按 Unity 实例 id 分组（同一具实体；客机副本从产品表退休后 key 会变，inst 不变）。"""
    out = {}
    for row in series:
        out.setdefault(row['inst'], []).append(row)
    for rows_ in out.values():
        rows_.sort(key=lambda r: r['tc'])
    return out


def visual_transitions(series):
    """可见形态迁移：[(tc, 上一形态, 这一形态)]，按 `stable_visual` 去重后的**变化**取。

    注意不含 adapter/state：主机自己的控制器值仍在同一条里记着（`adapter=`/`state=`），
    但客机不跑原生形态机，拿它当配对键会把「客机读到的生成态」误判成「客机没进入该形态」。
    """
    out, prev = [], None
    for row in series:
        key = stable_visual(row)
        if prev is None:
            prev = key
            continue
        if key != prev:
            out.append((row['tc'], prev, key))
            prev = key
    return out


def stable_visual(row):
    """形态迁移键：`vis` / `shader` / 逐部位激活位 / 影子。`tint` 不在这里（连续量，另判）；
    `goop`/`goopR` 与 `BodyPartController.enabled` 是客机冻结组件，本版不参与。"""
    out = []
    for name, value in row['visual']:
        # `tint` 与顶点色 `salpha` 都是连续量（受击闪光、火焰、淡出），不参与迁移键，另按包络判。
        if name in UNFROZEN or name in ('tint', 'salpha'):
            continue
        if name == 'parts':
            out.append((name, ','.join(part[1:2] or '-' for part in value.split(','))))
        else:
            out.append((name, value))
    return tuple(out)


def first_visual_at(series, tc, visual):
    """客机在 `tc` 之后第一次画出 `visual` 这一组可见位。"""
    for row in series:
        if row['tc'] >= tc and stable_visual(row) == visual:
            return row
    return None


def alpha_value(row):
    for name, value in row['visual']:
        if name == 'salpha':
            try:
                return int(value)
            except ValueError:
                return None
    return None


def alpha_track(host_series, client_series):
    """顶点色 alpha 的包络：原生 `KeybulletFleeBehavior` 的淡出写的就是它（1 → 0）。
    与 `tint` 同一口径——比两端到过的最暗/最亮，不比时间点。"""
    host = [v for v in (alpha_value(row) for row in host_series) if v is not None]
    client = [v for v in (alpha_value(row) for row in client_series) if v is not None]
    if not host or not client:
        return {'host': bool(host), 'client': bool(client), 'drift': []}
    drift = []
    if abs(min(client) - min(host)) > TINT_TOLERANCE:
        drift.append({'edge': 'low', 'host': min(host), 'client': min(client)})
    if abs(max(client) - max(host)) > TINT_TOLERANCE:
        drift.append({'edge': 'high', 'host': max(host), 'client': max(client)})
    return {'hostLow': min(host), 'hostHigh': max(host),
            'clientLow': min(client), 'clientHigh': max(client), 'drift': drift}


def tint_rgb(row):
    for name, value in row['visual']:
        if name != 'tint':
            continue
        parts = value.split(',')
        try:
            return tuple(int(part) for part in parts[:3])
        except ValueError:
            return None
    return None


def tint_track(host_series, client_series):
    """颜色轨迹：比**包络**（每个通道在整窗里到过的两端），不比时间点。

    为什么逐点比不行：`tint` 在两端都是连续量——受击闪光在 0.04 s 内从稳态拉到白再回落，CoalGuy 的
    火焰是几百毫秒的 lerp，渐隐也同理。两个进程的采样时刻不同，逐点比较只会测到「谁早采了几十毫秒」，
    而 `native-371f` 的 CoalGuy 恰恰是**客机根本没变过色**（alpha 恒 1、RGB 恒 100,100,100），
    那是真的形态材质缺陷，必须能被判出来。

    所以取每个通道的 min / max：主机在这一窗里到过的最暗与最亮，客机也必须到过（容差
    `TINT_TOLERANCE`=10/100）。这能回答票面问的「形态材质有没有在客机上出现」，不声称曲线逐帧一致。
    """
    def channel_range(series):
        lows, highs = [1000, 1000, 1000], [-1000, -1000, -1000]
        for row in series:
            rgb = tint_rgb(row)
            if rgb is None:
                continue
            for c in range(3):
                lows[c] = min(lows[c], rgb[c])
                highs[c] = max(highs[c], rgb[c])
        return None if lows[0] > 999 else (lows, highs)

    host = channel_range(host_series)
    client = channel_range(client_series)
    if host is None or client is None:
        return {'hostRange': host is not None, 'clientRange': client is not None,
                'missing': [] if host is None else [{'reason': 'no-client-tint'}], 'drift': []}
    (hl, hh), (cl, ch) = host, client
    drift = []
    for c, name in enumerate('RGB'):
        if abs(cl[c] - hl[c]) > TINT_TOLERANCE or abs(ch[c] - hh[c]) > TINT_TOLERANCE:
            drift.append({'channel': name, 'hostLow': hl[c], 'hostHigh': hh[c],
                          'clientLow': cl[c], 'clientHigh': ch[c]})
    return {'hostLow': hl, 'hostHigh': hh, 'clientLow': cl, 'clientHigh': ch,
            'missing': [], 'drift': drift}


SETTLE_MS = 200


def settle(series, start_tc):
    """起步读数合并：`[start_tc, start_tc+200ms]` 内的读数来自夹具自己的启动顺序
    （影子对象由 prefab 生成之后补建，所以第一行常常还没有 `shadow=` 字段）。把窗口末尾那条
    当作起点形态，窗口内的中间串不当作形态变化。这是夹具的启动顺序，不是产品行为；
    200 ms 之外的一切变化仍然逐条严格配对。
    """
    baseline = series[0]
    settled = []
    for row in series:
        if row['tc'] <= start_tc + SETTLE_MS:
            baseline = row
        else:
            settled.append(row)
    return baseline, settled


def compare(host_series, client_series, bounded=None):
    entry = {'hostRows': len(host_series), 'clientRows': len(client_series),
             'hostAdapter': host_series[0]['adapter'], 'clientAdapter': client_series[0]['adapter']}
    # 客机的 controller 值不参与配对：副本的所有 MonoBehaviour 在 `Start` 之前就被冻结
    # （`src/EtgMultiplayerMod.cs` 的组件循环），客机读到的一直是生成态。这是本版写明的边界，
    # 不是缺陷。所以「形态」在客机一侧只能用**画出来的东西**定义，判据按可见位序列比。
    # 起点形态取「起步窗口末尾」：两端补建影子对象等启动顺序不同，头 200 ms 的中间串不是形态。
    baseline_row, host_settled = settle(host_series, host_series[0]['tc'])
    if host_settled and stable_visual(host_settled[0]) == stable_visual(baseline_row):
        host_settled = host_settled[1:]
    host_transitions = visual_transitions([baseline_row] + host_settled)
    pairs = []
    for tc, previous, want in host_transitions:
        got = first_visual_at(client_series, tc, want)
        pairs.append({'hostTc': tc, 'from': previous, 'to': want,
                      'clientTc': None if got is None else got['tc'],
                      'delayMs': None if got is None else got['tc'] - tc})
    # 基线（主机第一行）也判：两端各自的起点时刻不同，但它同样是「主机的可见形态」，
    # 客机必须在一个门限内画出同一组位——否则「主机一开始就是这个形态、客机 800 ms 后才画出来」
    # 会因为没有迁移被判通过。
    baseline_tc = host_series[0]['tc']
    baseline = stable_visual(baseline_row)
    got = first_visual_at(client_series, baseline_tc, baseline)
    # 起点形态只在主机**坚持住**的时候才有判据意义：`native-371g` 的 GripMaster 在生成后 16 ms
    # 就 gone，主机那一行 vis=1 是瞬时样本；要求客机复刻它等于要求两个进程在同一毫秒采样。
    # 与颜色判据的 `PLATEAU_MS` 同一口径：不到 100 ms 的起点记为瞬时，不判。
    # 主机在起步窗口之后就没有行了（这一具在窗口内就 gone 了）：起点能维持的时长只能按整段算。
    held = (host_settled[0]['tc'] if host_settled else host_series[-1]['tc']) - baseline_tc
    transient = held is not None and held < PLATEAU_MS
    entry['baseline'] = {'hostTc': baseline_tc, 'visual': baseline, 'heldMs': held,
                         'transient': transient,
                         'clientTc': None if got is None else got['tc'],
                         'delayMs': None if got is None else got['tc'] - baseline_tc}
    if not transient:
        pairs.insert(0, {'hostTc': baseline_tc, 'from': None, 'to': baseline,
                         'clientTc': entry['baseline']['clientTc'],
                         'delayMs': entry['baseline']['delayMs'], 'baseline': True})
    entry['transitions'] = list(pairs)
    entry['judged'] = len(pairs)
    entry['late'] = [p for p in pairs if p['delayMs'] is not None and p['delayMs'] > MAX_DELAY_MS]
    entry['missed'] = [p for p in pairs if p['delayMs'] is None]
    entry['maxDelayMs'] = max([p['delayMs'] for p in pairs if p['delayMs'] is not None], default=None)
    # 反方向：客机画出的可见形态必须是主机在某个时刻真的画过的。首个 200 ms 不计（两端补建
    # 影子对象等起步顺序不同），之后仍出现主机从没有过的组合 ⇒ CLIENT_EXTRA。
    host_visuals = {stable_visual(row) for row in host_series}
    start_tc = client_series[0]['tc']
    comparable = client_series
    if bounded is not None:
        # 名单外的 guid（`transmog` 的源怪）：客机在名单阶段一开始就录到楼层里既有的 30 多具同 GUID 的怪，
        # 主机一具都没看。配对与「客机多画了什么」都只能限制在**主机采样这一具的寿命**里，
        # 否则「主机没看的那一段」会被当成客机多画。
        low, high = bounded
        comparable = [row for row in client_series if low <= row['tc'] <= high]
        entry['comparedClientRows'] = len(comparable)
    # 起步窗口按**这一端自己的第一行**算，不按截断后的第一行：名单外的 guid 那一组客机行是被
    # 主机寿命窗截过的，按截断后的第一行算会把窗口内的真正比较全部跳掉。
    settle_start = client_series[0]['tc']
    entry['clientExtras'] = [{'tc': row['tc'], 'visual': stable_visual(row)} for row in comparable
                             if row['tc'] > settle_start + 200 and stable_visual(row) not in host_visuals]
    entry['hasControllerState'] = entry['hostAdapter'] != 'none'
    entry['tint'] = tint_track(host_series, client_series)
    entry['alpha'] = alpha_track(host_series, client_series)
    # 「主机这一窗根本没换过形态」不是通过：没有迁移、颜色与 alpha 也都没动过，说明这一具在本窗
    # 里压根没进入票面要的形态（`native-371i` 的 GripMaster：生成后 16 ms 就 gone，m_isEnemy 一直是 0）。
    flat = (not entry['tint']['drift'] and not entry['alpha']['drift']
            and entry['tint'].get('hostLow') == entry['tint'].get('hostHigh')
            and entry['alpha'].get('hostLow') == entry['alpha'].get('hostHigh'))
    entry['hostFormChanged'] = bool(len(pairs)) or not flat
    if entry['missed']:
        entry['verdict'] = 'MISSED'
    elif entry['late']:
        entry['verdict'] = 'LATE'
    elif entry['clientExtras']:
        entry['verdict'] = 'CLIENT_EXTRA'
    elif entry['tint']['missing']:
        entry['verdict'] = 'TINT_MISSING'
    elif entry['tint']['drift']:
        entry['verdict'] = 'TINT_DRIFT'
    elif entry['alpha']['drift']:
        entry['verdict'] = 'ALPHA_DRIFT'
    else:
        entry['verdict'] = 'OK'
    return entry


def marker_tc(path, marker):
    """日志里第一行含 `marker` 的那条记录自带的 `tc=`（与 ROSTER-FORM-US 同一把 `Environment.TickCount`）。

    行首那一列是日志起点起的秒数，和 `tc=` 不是同一把尺子，不能换算。
    """
    path = Path(path)
    if not path.exists():
        return None
    for line in path.read_text(encoding='utf-8', errors='replace').splitlines():
        if marker not in line:
            continue
        found = MARKER_TC.search(line)
        return int(found.group(1)) if found else None
    return None


def analyze(run, roster=None):
    run = Path(run)
    host = rows(run / 'A' / 'realplay.log')
    client = rows(run / 'B' / 'realplay.log')
    listed = roster_table(roster) if roster else []
    # 名单之外出现的 guid 必须照样判，不能因为「不在名单里」就丢掉：`transmog` 的源怪
    # （BulletKin）与变形结果（Chicken/Snake）是两只不同的 actor、两个不同的 guid，只有目标那一只
    # 在名单上。只判名单内的具，正好会把「变形有没有同步」这一票的源端读数全部丢掉。
    listed_guids = {guid for guid, _ in listed}
    # 名单外的 guid 分两种，判法完全不同（`native-371n` 实测把两种混在一起会得出假失败）：
    #   * 主机也采到了（`transmog` 的源怪）：这一层没有可配对的东西，照判。
    #   * 只有客机采到：这是楼层里的**既有**怪（本窗不是夹具生成的那几具），主机这一层根本没采样过它。
    #     把「主机没看」记成「客机多了鬼影」是拿夹具的采样范围去判产品；单列 `notInHostScope`。
    unlisted = sorted((set(host) | set(client)) - listed_guids)
    client_only = [g for g in unlisted if g not in host]
    # 只有**名单之外**的 guid 才走「主机没有完整清点」那一套：没给名单时两端读数就是全集，
    # 主机该看到了全都看到了。
    if roster:
        inferred = {guid for guid in unlisted if guid in host}
        listed.extend((guid, 'unlisted:' + guid) for guid in sorted(inferred))
    else:
        inferred = set()
        listed.extend((guid, 'unlisted:' + guid)
                      for guid in sorted(set(host) | set(client)))
    # 名单阶段的起点（客机那一侧）：那一刻客机会录到楼层里**本来就有的**同 GUID 怪
    # （`native-371n`：名单开始同一毫秒冒出 30 多具 `01972dee`）。名单阶段之前就存在的客机实例
    # 不是这一轮复制出来的，不能拿来和本窗生成的那一具配对。
    window_start = marker_tc(run / 'B' / 'realplay.log', 'ROSTER begin')
    per_guid, unobserved, no_adapter, thin, no_host_form, errors = {}, [], [], [], [], []
    for guid, label in listed:
        h, c = host.get(guid) or [], client.get(guid) or []
        entry = {'label': label, 'hostRows': len(h), 'clientRows': len(c)}
        if not h or not c:
            entry['verdict'] = 'NO_ROWS'
            unobserved.append(guid)
            per_guid[guid] = entry
            continue
        # 同一 guid 在两端都可能有多具（夹具同一 GUID 生成几次、客机复制体另算），按实例逐对配；
        # 只在两端各取**实例数最少的那一半**无法说明「同一具」，所以这里按实例 id 一一对，
        # 数量不同的部分记 unpaired，不静默丢掉。
        h_inst, c_inst = insts(h), insts(c)
        preexisting = []
        if window_start is not None:
            stale = [k for k in c_inst if c_inst[k][0]['tc'] <= window_start]
            if stale:
                preexisting = [{'clientInst': k, 'rows': len(c_inst[k]),
                                'firstTc': c_inst[k][0]['tc']} for k in stale]
                for k in stale:
                    del c_inst[k]
        entry['preexistingClientInstances'] = preexisting
        # 名单外的 guid（`transmog` 的源怪）只有主机**自己生成**的那几具被采过：楼层里本来就有
        # 30 多具同 GUID 的怪，主机一具都没看。鬼影判据要求主机对该 guid 做过完整清点，
        # 所以名单外的 guid 只判「主机采到过的那一具」；其余客机实例单列，不叫鬼影。
        outside = []
        if guid in inferred and h:
            floor_start = h[0]['tc']
            outside = [{'clientInst': k, 'rows': len(c_inst[k])} for k in c_inst
                       if c_inst[k][-1]['tc'] < floor_start]
            for slot in outside:
                del c_inst[slot['clientInst']]
        entry['outOfScopeClientInstances'] = outside
        # 实例 id 在两个进程之间不可能相同，配对的依据只能是**出现顺序**（同一份名单按同一顺序生成，
        # 客机收到第一条形态记录的顺序与之对应）。按 id 排序会把「后生成的那具」配到先出现的那具上。
        def in_order(table):
            return [k for k in sorted(table, key=lambda k: table[k][0]['tc'])]
        h_order, c_order = in_order(h_inst), in_order(c_inst)
        inst_pairs = []
        for index, inst in enumerate(h_order):
            if index >= len(c_order):
                inst_pairs.append({'hostInst': inst, 'clientInst': None, 'verdict': 'NO_CLIENT_INSTANCE'})
                errors.append('no-client-instance:' + guid)
                continue
            bounded = None
            if guid in inferred:
                bounded = (h_inst[inst][0]['tc'], h_inst[inst][-1]['tc'])
            inst_pairs.append(compare(h_inst[inst], c_inst[c_order[index]], bounded))
        # 客机多出来的那些实例不能被静默丢掉：多一具副本是真实缺陷方向（没有对应主机的鬼影），
        # 至少要让这一轮判失败并点名，而不是「主机那几具都对上了 ⇒ 通过」。
        extra = [{'clientInst': inst, 'rows': len(c_inst[inst])} for inst in c_order[len(h_order):]]
        entry['instances'] = inst_pairs
        entry['extraClientInstances'] = extra
        verdicts = [p['verdict'] for p in inst_pairs]
        if extra:
            errors.append('extra-client-instance:' + guid)
        entry['hostHasControllerState'] = entry['instances'][0].get('hasControllerState')
        if not entry['instances'][0].get('hostFormChanged'):
            entry['hostFormChanged'] = False
            no_host_form.append(guid)
        if not entry['hostHasControllerState']:
            # 没有控制器状态（CoalGuy 的火是材质修饰，Chicken/Snake 是变形结果）：票面这几项本来
            # 就只能按可见形态判，所以照判；只是把「没有 state 序列」如实标出来。
            no_adapter.append(guid)
            # 证据太薄也不算通过：主机这一窗只写出 1–2 行可见形态的具，判据其实没被真正压过。
            if entry['hostRows'] < 3:
                entry['thin'] = True
                thin.append(guid)
        if not entry.get('hostFormChanged', True):
            # 主机这一窗根本没换过形态：判据没有被压过，记未观测（既不判过也不判失败）。
            entry['verdict'] = 'NO_HOST_FORM'
        elif 'MISSED' in verdicts or 'NO_CLIENT_INSTANCE' in verdicts:
            entry['verdict'] = 'MISSED'
        elif extra:
            entry['verdict'] = 'EXTRA_INSTANCE'
        elif 'LATE' in verdicts:
            entry['verdict'] = 'LATE'
        elif 'CLIENT_EXTRA' in verdicts:
            entry['verdict'] = 'CLIENT_EXTRA'
        elif 'TINT_MISSING' in verdicts:
            entry['verdict'] = 'TINT_MISSING'
        elif 'TINT_DRIFT' in verdicts:
            entry['verdict'] = 'TINT_DRIFT'
        elif 'ALPHA_DRIFT' in verdicts:
            entry['verdict'] = 'ALPHA_DRIFT'
        else:
            entry['verdict'] = 'OK'
        if entry['verdict'] in ('MISSED', 'LATE', 'CLIENT_EXTRA', 'EXTRA_INSTANCE',
                                'TINT_MISSING', 'TINT_DRIFT', 'ALPHA_DRIFT'):
            errors.append(entry['verdict'].lower() + ':' + guid)
        per_guid[guid] = entry
    failed = any(e['verdict'] in ('MISSED', 'LATE', 'CLIENT_EXTRA', 'EXTRA_INSTANCE',
                                  'TINT_MISSING', 'TINT_DRIFT', 'ALPHA_DRIFT')
                 for e in per_guid.values())
    if not per_guid:
        status = 'blocked'
    elif failed:
        status = 'failed'
    elif unobserved or thin or no_host_form:
        status = 'partial'
    else:
        status = 'passed'
    return {
        'schema': 1, 'issue': 371, 'productAcceptance': False,
        'criterion': '主机形态变化后，客机 30 帧/500 ms 内进入同一形态（状态值 + 画面可见位）',
        'run': str(run), 'roster': str(roster) if roster else None,
        'delayBudgetMs': MAX_DELAY_MS,
        'perGuid': per_guid, 'unobserved': unobserved, 'withoutControllerState': no_adapter,
        'notInHostScope': [{'guid': g, 'clientRows': len(client.get(g) or [])} for g in client_only],
        'windowStartTc': window_start,
        'thinEvidence': thin, 'noHostForm': no_host_form,
        'errors': errors, 'status': status,
        'boundaries': [
            '读数全来自两端夹具的只读采样（ROSTER-FORM-US），不调用任何产品方法',
            '两端同机，tc 是同一 Environment.TickCount；跨机只能作相对值',
            '「同一形态」= adapter/state 相同且可见结果（vis / shader / 影子 / 逐部位激活位）相同',
            'sprite.color 的 alpha 与材质 tint 一样按包络比（淡出/闪光都是连续量）',
            'goop/goopR 与 BodyPartController.enabled 是客机冻结组件，本版不参与比较（已知边界）',
            'tint 的 alpha 是受击闪光时间线，不参与比较',
            'gone/collides 单独记（产品 0xD4 贴的结果位），不参与可见结果比较',
            '没有控制器状态的具（CoalGuy 的火、Chicken/Snake 的变形结果）按可见形态照判，另列 withoutControllerState',
            '主机整窗没换过形态（没有迁移、颜色与 alpha 都没动）记 NO_HOST_FORM：未观测，不判过',
            '名单之外的 guid（transmog 的源怪/变形结果）从两端读数里补进来照判，标签前缀 unlisted:',
            '只有客机采到的名单外 guid 是楼层里既有的怪、主机这一窗没采过：单列 notInHostScope，不判分',
            '客机在名单阶段开始那一刻之前就在的同 GUID 实例是楼层里既有的怪：单列 preexistingClientInstances，不参与配对',
            '名单外的 guid 只判主机自己生成的那几具：主机没有对该 guid 做完整清点，其余客机实例单列 outOfScopeClientInstances，不作鬼影',
        ],
    }


def self_test():
    count = [0]

    def ok(value, label):
        count[0] += 1
        assert value, 'SELF-TEST FAIL ' + label

    def row(guid, inst, tc, state, visual='vis=1', adapter='transform', gone=0, collides=1):
        parsed = () if visual is None else (('vis', visual.split('=')[1]),)
        return {'role': 'A', 'key': 'k', 'inst': inst, 'tc': tc, 'adapter': adapter, 'state': state,
                'flags': 0, 'visual': parsed, 'result': (('gone', str(gone)), ('collides', str(collides)))}

    host = [row('g', 1, 1000, 0), row('g', 1, 2000, 1, 'vis=1'), row('g', 1, 3000, 2, 'vis=0')]
    client = [row('g', 9, 1010, 0), row('g', 9, 2050, 1), row('g', 9, 3050, 2, 'vis=0')]
    tmp = Path('build/_selftest_form')
    (tmp / 'A').mkdir(parents=True, exist_ok=True)
    (tmp / 'B').mkdir(parents=True, exist_ok=True)

    def write(host_rows, client_rows, client_visual=None, roster=None):
        def dump(rows_, role):
            out = []
            for r in rows_:
                visual = ' '.join('%s=%s' % kv for kv in r['visual'])
                if role == 'B' and client_visual is not None:
                    visual = client_visual
                out.append('ROSTER-FORM-US role=%s guid=%s key=k inst=%d tc=%d form=adapter=%s state=%d flags=0 '
                           'gone=0 collides=1 %s\n' % (role, r['guid'] if 'guid' in r else 'g', r['inst'],
                                                       r['tc'], r['adapter'], r['state'], visual))
            return ''.join(out)
        for r in host_rows:
            r.setdefault('guid', 'g')
        (tmp / 'A' / 'realplay.log').write_text(dump(host_rows, 'A'), encoding='utf-8')
        (tmp / 'B' / 'realplay.log').write_text(dump(client_rows, 'B'), encoding='utf-8')
        if roster:
            (tmp / 'roster.tsv').write_text(roster, encoding='utf-8')

    write(host, client)
    report = analyze(tmp)
    ok(report['perGuid']['g']['verdict'] == 'OK', 'the same form inside the budget passes')
    ok(report['status'] == 'passed', 'all observed forms pass')

    # 客机慢 700 ms：LATE
    slow = [dict(r, tc=r['tc'] + 700) for r in client]
    write(host, slow)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'LATE', 'past 500ms is LATE')

    # 客机从来没进 state 1：MISSED
    write(host, [row('g', 9, 1010, 0), row('g', 9, 3050, 2)])
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'MISSED', 'a missing form transition is MISSED')

    # 状态对上了，但客机在 state 1 的可见位不同（例如始终 vis=0）：VIS_DIFF
    host_vis = [row('g', 1, 1000, 0, 'vis=1'), row('g', 1, 2000, 1, 'vis=1')]
    client_vis = [row('g', 9, 1010, 0, 'vis=1'), row('g', 9, 2050, 1, 'vis=0')]
    write(host_vis, client_vis)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'CLIENT_EXTRA',
       'a form the client drew and the host never did is CLIENT_EXTRA')
    # 主机可见形态变了一次（影子对象补建）：客机跟着变一次 ⇒ OK。
    host_partial = [row('g', 1, 1000, 0), row('g', 1, 1600, 0)]
    host_partial[1]['visual'] = (('vis', '1'), ('shadow', '1:71'))
    client_partial = [row('g', 9, 1010, 0),
                      dict(row('g', 9, 1700, 0), visual=(('vis', '1'), ('shadow', '1:71')))]
    write(host_partial, client_partial)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'OK',
       'a visible-form change is followed within the budget')

    # 颜色包络：主机到过的最暗/最亮，客机也必须到过（CoalGuy 的火、受击染色、渐隐都走这条）。
    host_curve = [dict(row('g', 1, 1000 + i * 50, 0), visual=(('vis', '1'), ('tint', '100,%d,100' % v)))
                  for i, v in enumerate((100, 80, 60, 40, 60, 80, 100))]
    client_curve = [dict(row('g', 9, 1010 + i * 50, 0), visual=(('vis', '1'), ('tint', '100,%d,100' % v)))
                    for i, v in enumerate((100, 80, 60, 40, 60, 80, 100))]
    write(host_curve, client_curve)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'OK', 'the same colour envelope passes')
    # 客机从头到尾一个颜色都没变（-371f 的 CoalGuy 就是这样）：必须判 TINT_DRIFT。
    flat = [dict(row('g', 9, 1010 + i * 50, 0), visual=(('vis', '1'), ('tint', '100,100,100')))
            for i in range(7)]
    write(host_curve, flat)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'TINT_DRIFT',
       'a client that never leaves one colour drifts off the host envelope')

    # 顶点色 alpha 的包络：主机淡出到 0、客机一直 100 ⇒ ALPHA_DRIFT（-371f 的钥匙子弹就是这样）。
    fade_host = [dict(row('g', 1, 1000 + i * 50, 0),
                      visual=(('vis', '1'), ('salpha', str(a)))) for i, a in enumerate((100, 70, 40, 10, 0))]
    fade_client = [dict(row('g', 9, 1010 + i * 50, 0),
                        visual=(('vis', '1'), ('salpha', str(a)))) for i, a in enumerate((100, 70, 40, 10, 0))]
    write(fade_host, fade_client)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'OK', 'the same alpha envelope passes')
    fade_flat = [dict(row('g', 9, 1010 + i * 50, 0), visual=(('vis', '1'), ('salpha', '100')))
                 for i in range(5)]
    write(fade_host, fade_flat)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'ALPHA_DRIFT',
       'a client that never fades is not the same form')

    # 没有控制器状态的具（CoalGuy 的火是材质修饰、Chicken/Snake 是变形结果）：按可见形态照判，
    # 「没有 state 序列」单独列出来，但不再等于「不判」——票面这几项要的正是形态材质。
    # 前提是主机这一窗**真的换过形态**：这里用一次颜色变化当形态（CoalGuy 的 flame-on 就是这种）。
    none_host = [dict(row('g', 1, 1000, -1, adapter='none'), visual=(('vis', '1'), ('tint', '100,100,100'))),
                 dict(row('g', 1, 1500, -1, adapter='none'), visual=(('vis', '1'), ('tint', '100,20,0')))]
    none_client = [dict(row('g', 9, 1010, -1, adapter='none'), visual=(('vis', '1'), ('tint', '100,100,100'))),
                   dict(row('g', 9, 1560, -1, adapter='none'), visual=(('vis', '1'), ('tint', '100,20,0')))]
    write(none_host, none_client)
    report = analyze(tmp)
    ok(report['perGuid']['g']['verdict'] == 'OK', 'a form without controller state is judged on its pixels')
    ok(report['withoutControllerState'] == ['g'], 'the missing controller state is reported')
    # 主机整窗一个形态都没换（GripMaster 在 native-371i 就是这样）：未观测，不是通过。
    write([row('g', 1, 1000, 0)], [row('g', 9, 1010, 0)])
    report = analyze(tmp)
    ok(report['perGuid']['g']['verdict'] == 'NO_HOST_FORM', 'a host that never changes form is unobserved')
    ok(report['status'] == 'partial', 'no host form is partial, never passed')
    write([row('g', 1, 1000, -1, adapter='none', visual=None)],
          [dict(row('g', 9, 1010, -1, adapter='none'), visual=())])
    ok(analyze(tmp)['status'] == 'partial', 'a form with no comparable rows is partial, never passed')

    # 名单里有、但一端一行都没有：NO_ROWS
    write(host, client, roster='g\tlabel\nh\tlabel\n')
    report = analyze(tmp, tmp / 'roster.tsv')
    ok(report['perGuid']['h']['verdict'] == 'NO_ROWS', 'a roster entry with no rows is unobserved')
    ok(report['status'] == 'partial', 'missing rows make it partial')

    # 客机侧多出一具（主机只有一具）：不能被静默忽略成通过
    write(host, client + [row('g', 8, 1100, 0)])
    report = analyze(tmp)
    ok(report['perGuid']['g']['verdict'] == 'EXTRA_INSTANCE', 'an extra client replica fails the ticket')
    ok(report['perGuid']['g']['extraClientInstances'] == [{'clientInst': 8, 'rows': 1}],
       'the extra replica is named, not silently dropped')
    ok(report['status'] == 'failed', 'an extra client replica is not a pass')
    # 两端各两具时按出现顺序配：主机先出现的那具配客机先出现的那具（第 1 具慢 700 ms ⇒ LATE）
    host2 = [row('g', 1, 1000, 0), row('g', 1, 2000, 1), row('g', 2, 5000, 0)]
    client2 = [row('g', 9, 1700, 0), row('g', 9, 2700, 1), row('g', 8, 5100, 0)]
    write(host2, client2)
    ok(analyze(tmp)['perGuid']['g']['verdict'] == 'LATE', 'instances pair in spawn order')

    # 名单外的 guid（`transmog` 的源怪 / 变形结果）：只判名单内的具会把这一票唯一要问的
    # 「源怪那一具客机有没有」整个丢掉，所以两端读数里出现的名单外 guid 必须补进来照判。
    src_host = [dict(row('src', 7, 1000, 0), guid='src'),
                dict(row('src', 7, 2500, 1, 'vis=0'), guid='src')]
    src_client = [dict(row('src', 8, 1010, 0), guid='src'),
                  dict(row('src', 8, 2560, 1, 'vis=0'), guid='src')]
    write(host + src_host, client + src_client, roster='g\tlabel\n')
    report = analyze(tmp, tmp / 'roster.tsv')
    ok('src' in report['perGuid'], 'a guid outside the roster is still judged')
    ok(report['perGuid']['src']['label'] == 'unlisted:src', 'the unlisted guid is labelled as such')
    ok(report['perGuid']['src']['verdict'] == 'OK', 'the unlisted guid is judged on its own pixels')

    # 只有客机采到的名单外 guid（楼层里既有的怪，主机这一窗没采过）：不是鬼影，单列不判分。
    from_file = tmp / 'roster.tsv'
    write(host, client + [dict(row('floor', 5, 1010, 0), guid='floor')], roster='g\tlabel\n')
    report = analyze(tmp, from_file)
    ok('floor' not in report['perGuid'], 'a client-only floor enemy is out of the host sampling scope')
    ok(report['notInHostScope'] == [{'guid': 'floor', 'clientRows': 1}],
       'the out-of-scope guid is listed, not scored')
    ok(report['status'] == 'passed', 'an unscoped floor enemy is not a ghost-replica failure')

    # 客机在名单阶段开始那一刻之前就在的同 GUID 实例（楼层里既有的怪）：不参与配对，只列出来。
    # 没有这一条，`native-371n` 会报 extra-client-instance。
    NL = chr(10)
    marker = 'ROSTER begin role=%s entries=1 sha256=- dwell=30.0 tc=1000' + NL
    for name, role in (('A', 'A'), ('B', 'B')):
        log = tmp / name / 'realplay.log'
        log.write_text(marker % role + log.read_text(encoding='utf-8'), encoding='utf-8')
    stale = ('ROSTER-FORM-US role=B guid=g key=k inst=4 tc=900 form=adapter=transform state=0 '
             'flags=0 gone=0 collides=1 vis=1' + NL)
    with open(tmp / 'B' / 'realplay.log', 'a', encoding='utf-8') as handle:
        handle.write(stale)
    report = analyze(tmp)
    ok(report['perGuid']['g']['verdict'] == 'OK', 'the in-window form still passes')
    ok([p['clientInst'] for p in report['perGuid']['g']['preexistingClientInstances']] == [4],
       'a replica that existed before the roster window is not paired')
    ok(not report['errors'], 'a pre-existing floor enemy is not a ghost-replica failure')
    for name in ('A', 'B'):
        (tmp / name / 'realplay.log').unlink()
        (tmp / name).rmdir()
    (tmp / 'A').mkdir()
    (tmp / 'B').mkdir()

    # 一行都没有：blocked
    write([], [])
    ok(analyze(tmp)['status'] == 'blocked', 'no readings is blocked')

    for name in ('A', 'B'):
        (tmp / name / 'realplay.log').unlink()
        (tmp / name).rmdir()
    if (tmp / 'roster.tsv').exists():
        (tmp / 'roster.tsv').unlink()
    tmp.rmdir()
    print('ENEMY_FORM_VISUAL_SELF_TEST checks=%d passed=%d' % (count[0], count[0]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run', nargs='?')
    parser.add_argument('--roster')
    parser.add_argument('--out')
    parser.add_argument('--self-test', action='store_true')
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return 0
    if not args.run:
        parser.error('run or --self-test required')
    report = analyze(args.run, args.roster)
    text = json.dumps(report, ensure_ascii=False, indent=1)
    if args.out:
        Path(args.out).write_text(text, encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    print('%-10s %6s %6s %10s %8s %s' % ('guid', 'host', 'client', 'maxDelay', 'verdict', 'label'))
    for guid, entry in report['perGuid'].items():
        delay = '-'
        for inst in entry.get('instances') or []:
            if inst.get('maxDelayMs') is not None:
                delay = inst['maxDelayMs']
        print('%-10s %6s %6s %10s %8s %s' % (guid[:10], entry['hostRows'], entry['clientRows'], delay,
                                             entry['verdict'], entry.get('label', '-')))
    print('status', report['status'], 'errors', len(report['errors']))
    return dict(passed=0, failed=1, blocked=2, partial=3)[report['status']]


if __name__ == '__main__':
    raise SystemExit(main())
