"""#148/#149「拟态枪/手（GunHandController）+ shadow」两端相位对照。

票面（#148 / #149 关闭条件第 2 条，两票同文）：「主客双方对同一具的独立子物体相位一致：票面绑定
子物体 `<具>/left hand`:`GunHandController`、`<具>/right hand`:`GunHandController`、
`<具>/shadow`:`tk2dSprite`；触发点用票面原生组件 GunHandController…共 0 个独立子动画。客机在主机
进入该相位后 30 帧或 500ms 内播放同一子物体 clip、frame 差不超过 2；子物体相位不能用根身体 0x10 代替。」

这三个子物体**都不是动画器**（票面「共 0 个独立子动画」），所以 0xD2 子动画通道按定义不覆盖它们，
0x10 又被票面点名禁止代证。它们在这个项目里的「相位」只有一件事可说：**画没画出来**
（枪/手由原生 `GunHandController.Start` 现造，`decompiled/GunHandController.cs:164-211`；
影子由产品按权威端 `ShadowObject.spriteId` + `ToggleShadowVisiblity` 驱动）。

读数只来自两端夹具自己的只读挂点清点（`ROSTER-ATTACH`），不调用任何产品方法：

  ROSTER-ATTACH role=? guid=? key=? tc=? nodes=body=0|1|/<节点>:…:gunDrawn=?…:handDrawn=?|shadow:…:drawn=?

判据（不降低、不换口径）：

  * **状态迁移**（相位变化）逐个对齐：主机侧每一次「画着」三元组 `(枪, 手, 影子)` 的**变化**，
    客机必须在 500 ms 内出现同一个新状态；超过判 LATE，客机全程没出现过该状态判 MISSED。
  * **形状**在各自相位那一刻比：`<具>/gun` 子节点、枪名、手的实体数量必须一致
    （造出来之前两端都没有这两个子对象，那一层不作为差异）。
  * `(枪, 手, 影子)` 三口径都要求**画在屏幕上**：renderer 开着且 `activeInHierarchy`，
    并且本体自己在画（身体不画时手节点开着并不等于画面上有东西 —— 墙拟态隐藏态就是这样）。

退出码：passed=0 failed=1 blocked=2 partial=3。
"""
import argparse
import json
import re
import sys
from pathlib import Path

ATTACH = re.compile(r'ROSTER-ATTACH role=(\S+) guid=(\S+) key=(\S+) tc=(\d+) nodes=(.*)$')
# 节点名有两种：层级路径（`/left hand`）与固定段名（`shooter`）。两者都以 `:` 后接字段。
NODE = re.compile(r'^([^:|]+):(.*)$')
MAX_DELAY_MS = 500


def parse_fields(text):
    out = {}
    for seg in text.split(':'):
        if '=' in seg:
            k, v = seg.split('=', 1)
            out[k] = v
    return out


def read_attach(path):
    """{guid: [ {role, key, tc, body, nodes:{path:fields}, shadow:fields} ]}"""
    rows = {}
    for line in Path(path).read_text(encoding='utf-8', errors='replace').splitlines():
        m = ATTACH.search(line)
        if not m:
            continue
        role, guid, key, tc, blob = m.group(1), m.group(2), m.group(3), int(m.group(4)), m.group(5)
        # `body=` 是第一段（`|` 分隔），后面直接接第一个节点；节点的名字里本来就有冒号
        # （`/left hand:active=…`），所以只能按 `|` 切。
        body = '-'
        if blob.startswith('body='):
            head, _, blob = blob.partition('|')
            body = head[5:]
        nodes, shadow = {}, {}
        for part in blob.split('|'):
            if part.startswith('shadow:'):
                shadow = parse_fields(part)
                continue
            nm = NODE.match(part)
            if not nm:
                continue
            nodes[nm.group(1)] = parse_fields(nm.group(2))
        rows.setdefault(guid, []).append(
            {'role': role, 'key': key, 'tc': tc, 'body': body, 'nodes': nodes, 'shadow': shadow})
    return rows


def drawn(row):
    """这一刻「画着」的三口径：枪、手、影子各一个 bool（本体不画时前两项都不算画着）。"""
    visible = row['body'] == '1'
    return (
        visible and any(f.get('gunDrawn') == '1' for f in row['nodes'].values()),
        visible and any(f.get('handDrawn') == '1' for f in row['nodes'].values()),
        row['shadow'].get('drawn') == '1',
    )


def shooter_drawn(row):
    """`AIShooter` 那一路的「画着」（没有这条读数时返回 None）。"""
    node = row['nodes'].get('shooter')
    if node is None:
        return None
    return row['body'] == '1' and node.get('gunDrawn') == '1' and node.get('handDrawn') == '1'


def shape(nodes, shadow):
    """节点形状：哪些节点、`gun` 子节点数、枪名、手的实体数量；影子用名字。"""
    return {
        'nodes': {name: (f.get('gun', '-'), f.get('gunKids', '-'), f.get('gunNames', '-'),
                         f.get('handObj', '-'))
                  for name, f in nodes.items()},
        # `AIShooter` 那一路（普通带枪小怪）与 `GunHandController` 是两套武器栈；形状要把两者都算进去，
        # 否则「哪一套造的枪」在两端到底一不一样无法分辨。
        'shooter': tuple(sorted((name, f.get('gun', '-'), f.get('handObj', '-'))
                                for name, f in nodes.items() if name == 'shooter')),
        'shadow': shadow.get('name', '-'),
    }


def state(row):
    """这一刻的完整可见状态：`GunHandController` 三口径 + `AIShooter` 那一路（有则算）。"""
    return drawn(row) + (shooter_drawn(row),)


def aggregate_shape(rows):
    """整个窗口里这一具的子物体结构：每个节点见过的最大 `gun` 子节点数、枪名集合、手的实体数，
    以及影子对象的名字（任一行有就用它）。"""
    nodes = {}
    shadow_name = '-'
    for row in rows:
        if row['shadow'].get('name'):
            shadow_name = row['shadow']['name']
        for name, f in row['nodes'].items():
            slot = nodes.setdefault(name, {'gun': '-', 'gunKids': '0', 'gunNames': set(), 'handObj': '0'})
            slot['gun'] = '1' if ('1' in (slot['gun'], f.get('gun', '0'))) else '0'
            try:
                slot['gunKids'] = str(max(int(slot['gunKids']), int(f.get('gunKids', '0') or 0)))
                slot['handObj'] = str(max(int(slot['handObj']), int(f.get('handObj', '0') or 0)))
            except ValueError:
                pass
            for nm in (f.get('gunNames') or '').split(','):
                if nm and nm != '-':
                    slot['gunNames'].add(nm)
    return {
        'nodes': {name: (v['gun'], v['gunKids'], ','.join(sorted(v['gunNames'])) or '-', v['handObj'])
                  for name, v in nodes.items()},
        'shadow': shadow_name,
    }


def transitions(rows):
    """状态迁移：[(tc, prev_tuple, new_tuple)]，只收状态真的变了的行。

    第一行是**基线**（`from=None`）：它是「我们开始看的时候本来就这样」，不是任何一端造成的
    变化，两端各自的基线时刻也不同，所以不参与 500 ms 配对。"""
    out, prev = [], None
    for row in rows:
        cur = state(row)
        if prev is None:
            prev = cur
            continue
        if cur != prev:
            out.append((row['tc'], prev, cur))
            prev = cur
    return out


def first_at_least(rows, tc, want):
    for row in rows:
        if row['tc'] >= tc and state(row) == want:
            return row['tc']
    return None


def analyze(run, roster=None):
    run = Path(run)
    host = read_attach(run / 'A' / 'realplay.log')
    client = read_attach(run / 'B' / 'realplay.log')
    wanted = [g for g in host if g in client]
    missing = []
    if roster:
        listed = [line.split('\t')[0].strip() for line in
                  Path(roster).read_text(encoding='utf-8').splitlines()
                  if line.strip() and not line.startswith('#')]
        wanted = [g for g in listed if g in host and g in client]
        # 名单里点了名、但某一端一行挂点都没有的具，**不能**从评估里悄悄消失 —— 那等于
        # 「客机没观测到」被读成「客机一致」。它们记成未观测（partial），不判过也不判失败。
        missing = [g for g in listed if not (g in host and g in client)]
    per_guid, unobserved, errors = {}, [], []
    for guid in missing:
        per_guid[guid] = {'hostRows': len(host.get(guid) or []),
                          'clientRows': len(client.get(guid) or []),
                          'verdict': 'NO_ATTACH_ROWS', 'shapeMatch': False,
                          'late': 0, 'missed': 0, 'transitions': []}
        unobserved.append(guid)
    for guid in wanted:
        h_rows, c_rows = host[guid], client[guid]
        entry = {'hostRows': len(h_rows), 'clientRows': len(c_rows)}
        pairs = []
        for tc, previous, want in transitions(h_rows):
            got = first_at_least(c_rows, tc, want)
            pairs.append({'hostTc': tc, 'from': previous, 'to': want,
                          'clientTc': got, 'delayMs': None if got is None else got - tc})
        entry['transitions'] = pairs
        late = [p for p in pairs if p['delayMs'] is not None and p['delayMs'] > MAX_DELAY_MS]
        missed = [p for p in pairs if p['delayMs'] is None]
        entry['late'] = len(late)
        entry['missed'] = len(missed)
        entry['maxDelayMs'] = max([p['delayMs'] for p in pairs if p['delayMs'] is not None], default=None)
        if late:
            errors.append('late:%s:%sms' % (guid, max(p['delayMs'] for p in late)))
        if missed:
            errors.append('missed:%s:%d' % (guid, len(missed)))
        # 相位：主机第一次「这一具自己的枪被造出来且画着」。
        # 哪条武器栈存在就用哪条：有 `GunHandController` 就用它（拟态一族），否则用 `AIShooter`
        # （普通带枪小怪）；两条都没有的具（没枪的小怪、`AngryBook`）没有可对齐的相位。
        uses_ghc = any(name.startswith('/') for name in h_rows[0]['nodes'])
        uses_shooter = 'shooter' in h_rows[0]['nodes']
        if uses_ghc:
            gun_of = lambda r: drawn(r)[0]
        elif uses_shooter:
            gun_of = lambda r: r['body'] == '1' and r['nodes']['shooter'].get('gunDrawn') == '1'
        else:
            gun_of = lambda r: False
        entry['weaponPath'] = 'gunhand' if uses_ghc else ('shooter' if uses_shooter else 'none')
        h_phase = next((r['tc'] for r in h_rows if gun_of(r)), None)
        c_phase = next((r['tc'] for r in c_rows if gun_of(r)), None)
        entry['hostGunDrawnTc'] = h_phase
        entry['clientGunDrawnTc'] = c_phase
        entry['phaseDelayMs'] = None if (h_phase is None or c_phase is None) else c_phase - h_phase
        # 相位本身也吃 500 ms 门限：主机第一行就已经在画时，`transitions()` 里那一条被当作基线排除了，
        # 若只看迁移，这一具会「没有迁移 ⇒ 没有超时 ⇒ 通过」——那正是票面禁止的宽松。所以单独判。
        entry['phaseLate'] = entry['phaseDelayMs'] is not None and entry['phaseDelayMs'] > MAX_DELAY_MS
        if entry['phaseLate']:
            errors.append('phase-late:%s:%sms' % (guid, entry['phaseDelayMs']))

        # 形状按**整个窗口**取并集再比，而不是取某一刻：`shadow` 对象是 prefab 在生成后补建的，
        # 枪/手是 `Start` 造出来的，两端各自「第一次看到它」的时刻本来就不同（`-370aq` 实测：
        # 主机第一行还没有 `shadow:` 那一段）。并集回答的才是「同一个子物体、同样的结构」。
        h_shape = aggregate_shape(h_rows)
        c_shape = aggregate_shape(c_rows)
        entry['hostShape'] = h_shape
        entry['clientShape'] = c_shape
        entry['shapeMatch'] = h_shape == c_shape
        if not entry['shapeMatch']:
            errors.append('shape:' + guid)
        if h_phase is None:
            # 主机自己从来没把枪画出来（例如墙拟态这一跑全程隐藏）：这一具在本轮没有可对齐的相位，
            # 记「未观测」，既不算通过也不算失败。
            entry['verdict'] = 'NO_HOST_PHASE'
            unobserved.append(guid)
        elif entry['phaseLate']:
            # 相位本身超时比「某一次迁移没跟上」更靠前：客机第一次追上枪就已经晚了 800 ms 的情况，
            # 后面那次「关掉」当然也跟不上，但根因是第一次就慢。
            entry['verdict'] = 'LATE'
        elif missed:
            entry['verdict'] = 'MISSED'
        elif late:
            entry['verdict'] = 'LATE'
        elif not entry['shapeMatch']:
            entry['verdict'] = 'SHAPE'
        else:
            entry['verdict'] = 'OK'
        per_guid[guid] = entry
    failed = any(e['verdict'] in ('MISSED', 'LATE', 'SHAPE') for e in per_guid.values())
    if not per_guid:
        status = 'blocked'
    else:
        status = 'failed' if failed else ('partial' if unobserved else 'passed')
    return {
        'schema': 1, 'issue': 149,
        'criterion': '主客双方对同一具的独立子物体（GunHandController 的枪/手、shadow）相位与可见结果一致',
        'productAcceptance': False,
        'run': str(run), 'roster': str(roster) if roster else None,
        'delayBudgetMs': MAX_DELAY_MS,
        'perGuid': per_guid, 'unobserved': unobserved, 'errors': errors, 'status': status,
        'boundaries': [
            '读数全来自两端夹具的只读挂点清点（ROSTER-ATTACH），不调用任何产品方法',
            '「画着」= renderer.enabled && activeInHierarchy，且本体自己在画（身体不画时手节点开着不算）',
            '判据是「主机每一次三元组状态变化，客机都在 500 ms 内出现同一个新状态」',
            '两端同机，tc 是同一 Environment.TickCount；跨机只能作相对值',
            '本票子物体不是动画器（票面「共 0 个独立子动画」），因此不参与 0xD2 的 clip/帧判定',
        ],
    }


def self_test():
    checks = passed = 0

    def check(cond, name):
        nonlocal checks, passed
        checks += 1
        if cond:
            passed += 1
        else:
            print('SELF-TEST FAIL ' + name)

    m = ATTACH.search('ROSTER-ATTACH role=A guid=g1 key=host tc=100 nodes=body=1|/left hand:'
                      'active=1:enabled=1:gun=1:gunKids=1:gunNames=Magnum(Clone):gunDrawn=1:'
                      'handObj=1:handDrawn=1|shadow:active=1:name=shadow:sid=115:drawn=1')
    check(m is not None, 'attach line parses')
    tmp = Path('build/_selftest_gunhand')
    (tmp / 'A').mkdir(parents=True, exist_ok=True)
    (tmp / 'B').mkdir(parents=True, exist_ok=True)
    base = ('{role} ROSTER-ATTACH role={r} guid=g1 key=k tc={tc} nodes=body={b}|/left hand:active=1:'
            'enabled=1:gun=1:gunKids=1:gunNames=Magnum(Clone):gunDrawn={g}:handObj=1:handDrawn={h}|'
            'shadow:active=1:name=shadow:sid=115:drawn={s}\n')

    def write(a_rows, b_rows):
        (tmp / 'A' / 'realplay.log').write_text(''.join(a_rows), encoding='utf-8')
        (tmp / 'B' / 'realplay.log').write_text(''.join(b_rows), encoding='utf-8')

    row = lambda role, r, tc, b, g, h, s: base.format(role=role, r=r, tc=tc, b=b, g=g, h=h, s=s)
    # 主机 1000 造枪画着 → 客机 1200 跟上；主机 2000 关掉 → 客机 2050 跟上。
    write([row('A', 'A', 1000, 1, 0, 0, 1), row('A', 'A', 1100, 1, 1, 1, 1),
           row('A', 'A', 2000, 1, 0, 0, 1)],
          [row('B', 'B', 1010, 1, 0, 0, 1), row('B', 'B', 1200, 1, 1, 1, 1),
           row('B', 'B', 2050, 1, 0, 0, 1)])
    report = analyze(tmp)
    check(report['perGuid']['g1']['phaseDelayMs'] == 100, 'phase delay measured from the host row')
    check(report['perGuid']['g1']['maxDelayMs'] == 100, 'both transitions paired')
    check(report['status'] == 'passed', 'within 500ms passes')
    # 主机第一行就已经在画（基线即相位）：只看迁移会漏判，必须由 phaseDelayMs 自己判 LATE。
    write([row('A', 'A', 1000, 1, 1, 1, 1), row('A', 'A', 1100, 1, 0, 0, 1)],
          [row('B', 'B', 1010, 1, 0, 0, 1), row('B', 'B', 1800, 1, 1, 1, 1)])
    check(analyze(tmp)['perGuid']['g1']['verdict'] == 'LATE',
          'a late first appearance is LATE even when the host baseline already draws')
    # 客机迟 700 ms
    write([row('A', 'A', 1000, 1, 0, 0, 1), row('A', 'A', 1100, 1, 1, 1, 1)],
          [row('B', 'B', 1010, 1, 0, 0, 1), row('B', 'B', 1900, 1, 1, 1, 1)])
    check(analyze(tmp)['perGuid']['g1']['verdict'] == 'LATE', 'past 500ms is LATE')
    # 客机从来画不出来
    write([row('A', 'A', 1000, 1, 0, 0, 1), row('A', 'A', 1100, 1, 1, 1, 1)],
          [row('B', 'B', 1010, 1, 0, 0, 1)])
    check(analyze(tmp)['perGuid']['g1']['verdict'] == 'MISSED', 'a client that never draws is MISSED')
    # 形状不同：客机多一个 gun 子节点
    write([row('A', 'A', 1100, 1, 1, 1, 1)],
          [row('B', 'B', 1110, 1, 1, 1, 1).replace('gunKids=1', 'gunKids=2')])
    check(analyze(tmp)['perGuid']['g1']['shapeMatch'] is False,
          'a different shape is not the same child object')
    # 主机全程没画枪（隐藏态）：未观测，不是通过也不是失败
    write([row('A', 'A', 1000, 0, 1, 1, 0)], [row('B', 'B', 1010, 0, 1, 1, 0)])
    report = analyze(tmp)
    check(report['perGuid']['g1']['verdict'] == 'NO_HOST_PHASE', 'a host that never draws is unobserved')
    check(report['status'] == 'partial', 'unobserved is partial, never passed')
    # 名单里点名、但客机一行挂点都没有：不能悄悄消失，记未观测
    write([row('A', 'A', 1100, 1, 1, 1, 1)], [])
    roster = tmp / 'roster.tsv'
    roster.write_text('g1' + chr(9) + 'label' + chr(10), encoding='utf-8')
    report = analyze(tmp, roster)
    check(report['perGuid']['g1']['verdict'] == 'NO_ATTACH_ROWS',
          'a roster entry with no attach rows is unobserved, not skipped')
    check(report['status'] == 'partial', 'missing rows make it partial, never passed')
    roster.unlink()
    # 一行读数都没有
    write([], [])
    check(analyze(tmp)['status'] == 'blocked', 'no readings at all is blocked, never passed')
    for child in (tmp / 'A' / 'realplay.log', tmp / 'B' / 'realplay.log'):
        child.unlink()
    for directory in (tmp / 'A', tmp / 'B', tmp):
        directory.rmdir()
    print('GUNHAND-SELF-TEST checks=%d passed=%d' % (checks, passed))
    return 0 if checks == passed else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run', nargs='?')
    parser.add_argument('--roster')
    parser.add_argument('--out')
    parser.add_argument('--self-test', action='store_true')
    args = parser.parse_args()
    if args.self_test:
        return self_test()
    if not args.run:
        parser.error('run or --self-test required')
    report = analyze(args.run, args.roster)
    text = json.dumps(report, ensure_ascii=False, indent=1)
    if args.out:
        Path(args.out).write_text(text, encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    print('%-10s %7s %9s %8s %6s %6s %8s %s' % (
        'guid', 'rows', 'phase', 'maxDelay', 'late', 'missed', 'shape', 'verdict'))
    for guid, e in report['perGuid'].items():
        print('%-10s %7s %9s %8s %6s %6s %8s %s' % (
            guid[:10], e['hostRows'], e.get('phaseDelayMs', '-'), e.get('maxDelayMs', '-'),
            e['late'], e['missed'], 'ok' if e['shapeMatch'] else 'DIFF', e['verdict']))
    print('status', report['status'], 'errors', len(report['errors']))
    return dict(passed=0, failed=1, blocked=2, partial=3)[report['status']]


if __name__ == '__main__':
    raise SystemExit(main())
