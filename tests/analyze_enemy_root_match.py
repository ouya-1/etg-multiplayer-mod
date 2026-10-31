"""#370 判据第 1 条的逐 GUID 复算：客机副本根动画器是否在 30 帧 / 500 ms 内与主机的死亡相位对上。

票面（各子票关闭条件第 1 条）：「主机按 GUID 强制生成…客机在主机进入该相位后 30 帧或 500 ms 内
对应 clip 名一致，frame 差不超过 2。」

两条输入都是只读读数，各由一端自己的夹具写出：

  主机 A/realplay.log
    ROSTER-SPAWN       idx=… guid=… label=… name=…
    ROSTER-DEATH-PREDEATH idx=… frame=… dt=… tc=…          原生 `HealthHaver.OnPreDeath` 的时标
    ROSTER-DEATH-STATE idx=… frame=… dt=… tc=… dead=… hp=… clip=… frame=… playing=… animEnabled=…
                                                           主机自己根动画器的逐变化采样
  客机 B/realplay.log
    ROSTER-ROOT-STATE role=B guid=… label=… id=… frame=… tc=… clip=… frameIndex=… playing=…
                      animEnabled=… spriteEnabled=…
                                                           客机副本根动画器的逐变化采样（`root` 选项）

为什么必须有这一条读数：碎片通道（0x1B）只回答「几条碎片什么时候重放」，子动画通道（#369）按定义
只覆盖根以外的子动画器 —— 票面又明确禁止拿根通道自述或子物体代证。产品把 0x10 的姿态直接贴进副本，
没有任何只读出口，所以这一条只能由客机夹具自己对副本根动画器采样。

判据（不降低、不换口径）：

  * 「进入该相位」= 主机那具自己的 `OnPreDeath` 时标（同机 `Environment.TickCount`，两端同机才可减）；
  * 「对应 clip」= 主机在 `OnPreDeath` **之后**第一次进入的那条死亡剪辑名（按主机自己的采样）；
  * 「以内」= 客机第一次出现同名剪辑的 `tc` − 主机第一次出现该剪辑的 `tc` ≤ 500 ms（严格大于判 LATE）；
  * 「frame 差不超过 2」= 那一刻客机帧号与主机帧号之差 ≤ 2；
  * 客机整段没有出现该剪辑 → `NO_CLIENT_CLIP`（真缺陷方向，不用「没观测」顶替）；
  * 名单里没有主机死亡相的 GUID → `NO_HOST_PHASE`（未观测，不是通过）。

退出码：passed=0 failed=1 blocked=2 partial=3。
"""
import argparse
import json
import re
import sys
from pathlib import Path

SPAWN = re.compile(r'ROSTER-SPAWN idx=(\d+) guid=(\S+) label=(\S+)')
PRE = re.compile(r'ROSTER-DEATH-PREDEATH idx=(\d+) frame=(\d+) dt=(\S+) tc=(\d+)')
HSTATE = re.compile(
    r'ROSTER-DEATH-STATE idx=(\d+) frame=(\d+) dt=(\S+) tc=(\d+) dead=(\d) hp=(\S+) '
    r'clip=(\S*) frame=(-?\d+) playing=(\d) animEnabled=(\d)')
ROOT = re.compile(
    r'ROSTER-ROOT-STATE role=(\S+) guid=(\S+) label=(\S+) (?:id|slot|obj)=(\S+) live=\d+ '
    r'frame=(\d+) tc=(\d+) clip=(\S*) frameIndex=(-?\d+) playing=(\d) animEnabled=(\d) '
    r'spriteEnabled=(\d)')

MAX_DELAY_MS = 500
MAX_FRAME_DIFF = 2
# 客机那一行与主机那一行不是同一帧写的；允许用稍晚的主机采样做对照，避免把采样节奏当成相位差。
PAIR_SLACK_MS = 40


def host_rows(path):
    spawn, pre, states = {}, {}, {}
    for line in Path(path).read_text(encoding='utf-8', errors='replace').splitlines():
        m = SPAWN.search(line)
        if m:
            spawn[int(m.group(1))] = {'guid': m.group(2), 'label': m.group(3)}
            continue
        m = PRE.search(line)
        if m:
            pre[int(m.group(1))] = {'frame': int(m.group(2)), 'tc': int(m.group(4))}
            continue
        m = HSTATE.search(line)
        if m:
            states.setdefault(int(m.group(1)), []).append({
                'frame': int(m.group(2)), 'tc': int(m.group(4)), 'dead': m.group(5) == '1',
                'clip': m.group(7), 'frameIndex': int(m.group(8)),
                'playing': m.group(9) == '1', 'animEnabled': m.group(10) == '1'})
    return spawn, pre, states


def client_rows(path):
    rows = {}
    for line in Path(path).read_text(encoding='utf-8', errors='replace').splitlines():
        m = ROOT.search(line)
        if not m:
            continue
        rows.setdefault(m.group(2), []).append({
            'role': m.group(1), 'slot': m.group(4), 'frame': int(m.group(5)), 'tc': int(m.group(6)),
            'clip': m.group(7), 'frameIndex': int(m.group(8)), 'playing': m.group(9) == '1',
            'animEnabled': m.group(10) == '1', 'spriteEnabled': m.group(11) == '1'})
    return rows


def death_phase(host_states, pre):
    """主机在 `OnPreDeath` 之后第一次进入的剪辑：它的名字、第一次出现它的那一行、以及当时的帧号。"""
    if pre is None:
        return None
    after = [row for row in (host_states or []) if row['tc'] >= pre['tc'] and row['clip'] not in ('-', '')]
    if not after:
        return None
    # 主机自己**没有**播任何死亡剪辑（native-370u 的 Chicken：死亡那一帧还在 `hit_right`、
    # `animEnabled=0`，下一行就已经销毁）。这是权威端的事实，不是客机缺陷：没有相位可对，
    # 判据第 1 条在这一具上不成立 —— 明确写出，不用「客机没出现剪辑」去顶替。
    presented = [row for row in after if row['dead'] and row['playing'] and row['animEnabled']]
    if not presented:
        return {'clip': None, 'tc': pre['tc'], 'frameIndex': -1, 'frame': -1,
                'animEnabled': False, 'playing': False}
    # 同一毫秒里产品可能先写一行「死亡前的最后一帧」再写「死亡剪辑第 0 帧」（实测死灵书：
    # frame=34138 charge 与 frame=34139 die 的 tc 全是 646372484）。同一时标优先取**已死**的那一行，
    # 否则会把「死亡前那一帧的剪辑」当成相位。
    same = [row for row in after if row['tc'] == after[0]['tc']]
    dead = [row for row in same if row['dead']]
    first = dead[-1] if dead else same[-1]
    return {'clip': first['clip'], 'tc': first['tc'], 'frameIndex': first['frameIndex'],
            'frame': first['frame'], 'animEnabled': first['animEnabled'], 'playing': first['playing']}


def match(host_clip, client_series, host_series):
    """客机第一次出现同名剪辑的一行，以及那一刻它与主机帧号之差。"""
    candidates = [row for row in client_series or []
                  if row['clip'] == host_clip['clip'] and row['tc'] >= host_clip['tc'] - PAIR_SLACK_MS]
    if not candidates:
        return None
    first = min(candidates, key=lambda row: row['tc'])
    # 对照帧号取「不晚于客机这一行」的最后一条主机采样（同一剪辑内）。两边只差一个采样间隔，
    # 但取更早的那一条是**更严**的一侧：主机在这期间只会往前走，客机落后多少就照实报多少。
    reference = None
    for row in host_series or []:
        if row['clip'] != host_clip['clip'] or row['tc'] > first['tc']:
            continue
        reference = row
    if reference is None:
        for row in host_series or []:
            if row['clip'] != host_clip['clip'] or row['tc'] > first['tc'] + PAIR_SLACK_MS:
                continue
            reference = row              # 客机比主机第一条同名采样还早：用主机在该窗口内最早的一条
            break
    if reference is None:
        reference = host_clip
    return {'client': first, 'hostFrameIndex': reference['frameIndex'],
            'frameDiff': abs(first['frameIndex'] - reference['frameIndex'])}


def analyze(run, roster=None):
    run = Path(run)
    spawn, pre, host_states = host_rows(run / 'A' / 'realplay.log')
    client = client_rows(run / 'B' / 'realplay.log')
    by_guid = {}
    for idx, body in spawn.items():
        by_guid.setdefault(body['guid'], {'index': idx, 'label': body['label']})
    wanted = list(by_guid)
    if roster:
        wanted = [line.split('\t')[0].strip() for line in Path(roster).read_text(encoding='utf-8').splitlines()
                  if line.strip() and not line.startswith('#')]
    per_guid, unobserved, errors, no_death_clip = {}, [], [], []
    for guid in wanted:
        body = by_guid.get(guid)
        entry = {'index': body['index'] if body else None,
                 'label': body['label'] if body else '-', 'verdict': None}
        if body is None:
            entry['verdict'] = 'NOT_SPAWNED'
            unobserved.append(guid)
            per_guid[guid] = entry
            continue
        phase = death_phase(host_states.get(body['index']), pre.get(body['index']))
        if phase is None:
            entry['verdict'] = 'NO_HOST_PHASE'
            unobserved.append(guid)
            per_guid[guid] = entry
            continue
        entry['hostPreDeathTc'] = pre[body['index']]['tc']
        if phase['clip'] is None:
            entry['verdict'] = 'NO_HOST_DEATH_CLIP'
            entry['note'] = '主机 OnPreDeath 之后没有任何在播的死亡剪辑（权威端自己就不播），本判据不适用'
            no_death_clip.append(guid)
            per_guid[guid] = entry
            continue
        entry['hostClip'] = phase['clip']
        entry['hostClipTc'] = phase['tc']
        entry['hostFrame'] = phase['frameIndex']
        entry['hostAnimatorOn'] = phase['animEnabled']
        pair = match(phase, client.get(guid), host_states.get(body['index']))
        if pair is None:
            entry['verdict'] = 'NO_CLIENT_CLIP'
            entry['clientClips'] = sorted({row['clip'] for row in client.get(guid) or []})[:12]
            errors.append('no-client-clip:' + guid + ':' + phase['clip'])
            per_guid[guid] = entry
            continue
        entry['clientTc'] = pair['client']['tc']
        entry['clientFrame'] = pair['client']['frameIndex']
        entry['clientAnimatorOn'] = pair['client']['animEnabled']
        entry['clientSpriteOn'] = pair['client']['spriteEnabled']
        entry['delayMs'] = pair['client']['tc'] - phase['tc']
        entry['delayVsPreDeathMs'] = pair['client']['tc'] - pre[body['index']]['tc']
        entry['frameDiff'] = pair['frameDiff']
        if entry['delayMs'] > MAX_DELAY_MS:
            entry['verdict'] = 'LATE'
            errors.append('late:%s:%sms' % (guid, entry['delayMs']))
        elif entry['frameDiff'] > MAX_FRAME_DIFF:
            entry['verdict'] = 'FRAME_DIFF'
            errors.append('frame-diff:%s:%s' % (guid, entry['frameDiff']))
        elif not (pair['client']['animEnabled'] and pair['client']['spriteEnabled']):
            entry['verdict'] = 'NOT_VISIBLE'
            errors.append('not-visible:' + guid)
        else:
            entry['verdict'] = 'OK'
        per_guid[guid] = entry
    failed = any(entry['verdict'] in ('NO_CLIENT_CLIP', 'LATE', 'FRAME_DIFF', 'NOT_VISIBLE')
                 for entry in per_guid.values())
    status = 'failed' if failed else ('partial' if (unobserved or no_death_clip) else 'passed')
    return {
        'schema': 1, 'issue': 370,
        'criterion': '客机在主机进入该相位后 30 帧或 500 ms 内对应 clip 名一致，frame 差不超过 2',
        'productAcceptance': False,
        'run': str(run), 'roster': str(roster) if roster else None,
        'observed': len(wanted) - len(unobserved), 'unobserved': unobserved,
        'noHostDeathClip': no_death_clip,
        'delayBudget': {'maxMs': MAX_DELAY_MS, 'maxFrames': 30, 'pairSlackMs': PAIR_SLACK_MS},
        'boundaries': [
            '主机相位时标来自夹具在原生 OnPreDeath 上只记时标的委托；客机读数来自客机夹具对副本根动画器的只读采样',
            '两端同机，Environment.TickCount 可直接相减；跨机只能作相对值',
            '「对应 clip」取主机 OnPreDeath 之后第一次进入的剪辑名，客机必须出现同名剪辑才算对上',
            'frame 差取客机该行与不晚于它的最后一条主机采样的帧号之差',
        ],
        'perGuid': per_guid, 'errors': errors, 'status': status,
    }


def self_test():
    checks, passed = 0, 0

    def check(condition, name):
        nonlocal checks, passed
        checks += 1
        if condition:
            passed += 1
        else:
            print('SELF-TEST FAIL ' + name)

    base = {'index': 0, 'label': 'X'}
    host_ok = [{'frame': 10, 'tc': 500, 'dead': False, 'clip': 'idle', 'frameIndex': 3,
                'playing': True, 'animEnabled': True},
               {'frame': 12, 'tc': 600, 'dead': True, 'clip': 'die', 'frameIndex': 0,
                'playing': True, 'animEnabled': True},
               {'frame': 13, 'tc': 620, 'dead': True, 'clip': 'die', 'frameIndex': 1,
                'playing': True, 'animEnabled': True}]
    pre = {'frame': 11, 'tc': 600}
    phase = death_phase(host_ok, pre)
    check(phase['clip'] == 'die' and phase['tc'] == 600, 'phase takes the first post-predeath clip')
    check(death_phase(host_ok, None) is None, 'no predeath -> no phase')
    check(death_phase([{'frame': 1, 'tc': 1, 'dead': False, 'clip': '-', 'frameIndex': -1,
                        'playing': False, 'animEnabled': False}], pre) is None, 'dash clip is not a phase')

    client_ok = [{'role': 'B', 'id': 1, 'frame': 90, 'tc': 610, 'clip': 'die', 'frameIndex': 1,
                  'playing': True, 'animEnabled': True, 'spriteEnabled': True}]
    pair = match(phase, client_ok, host_ok)
    check(pair is not None and pair['client']['tc'] == 610, 'client row matched by clip name')
    check(pair['frameDiff'] == 1, 'frame diff uses the last host row not later than the client')
    check(match(phase, [{'role': 'B', 'slot': 'id=1', 'frame': 9, 'tc': 700, 'clip': 'idle',
                         'frameIndex': 0, 'playing': True, 'animEnabled': True,
                         'spriteEnabled': True}], host_ok) is None, 'wrong clip is not a match')
    check(match(phase, [], host_ok) is None, 'no client rows is not a match')

    tmp = Path('build/_selftest_enemy_root_match')
    (tmp / 'A').mkdir(parents=True, exist_ok=True)
    (tmp / 'B').mkdir(parents=True, exist_ok=True)
    (tmp / 'A' / 'realplay.log').write_text(
        'ROSTER-SPAWN idx=0 guid=g1 label=1:X name=X\n'
        'ROSTER-DEATH-PREDEATH idx=0 frame=11 dt=1.0 tc=600\n'
        'ROSTER-DEATH-STATE idx=0 frame=12 dt=1.1 tc=600 dead=1 hp=0.0 clip=die frame=0 playing=1 animEnabled=1\n',
        encoding='utf-8')
    (tmp / 'B' / 'realplay.log').write_text(
        'ROSTER-ROOT-STATE role=B guid=g1 label=1:X id=1 live=1 frame=90 tc=610 clip=die frameIndex=0 '
        'playing=1 animEnabled=1 spriteEnabled=1\n', encoding='utf-8')
    report = analyze(tmp)
    check(report['status'] == 'passed' and report['perGuid']['g1']['delayMs'] == 10, 'happy path passes')
    (tmp / 'B' / 'realplay.log').write_text(
        'ROSTER-ROOT-STATE role=B guid=g1 label=1:X id=1 live=1 frame=90 tc=1600 clip=die frameIndex=0 '
        'playing=1 animEnabled=1 spriteEnabled=1\n', encoding='utf-8')
    check(analyze(tmp)['perGuid']['g1']['verdict'] == 'LATE', 'past 500ms is LATE')
    (tmp / 'B' / 'realplay.log').write_text(
        'ROSTER-ROOT-STATE role=B guid=g1 label=1:X id=1 live=1 frame=90 tc=610 clip=idle frameIndex=0 '
        'playing=1 animEnabled=1 spriteEnabled=1\n', encoding='utf-8')
    late = analyze(tmp)['perGuid']['g1']
    check(late['verdict'] == 'NO_CLIENT_CLIP', 'a client that never shows the clip is a defect, not N/A')
    (tmp / 'B' / 'realplay.log').write_text(
        'ROSTER-ROOT-STATE role=B guid=g1 label=1:X id=1 live=1 frame=90 tc=610 clip=die frameIndex=5 '
        'playing=0 animEnabled=0 spriteEnabled=0\n', encoding='utf-8')
    check(analyze(tmp)['perGuid']['g1']['verdict'] == 'FRAME_DIFF', 'frame diff beyond 2 fails first')
    (tmp / 'A' / 'realplay.log').write_text('ROSTER-SPAWN idx=0 guid=g1 label=1:X name=X\n', encoding='utf-8')
    check(analyze(tmp)['status'] == 'partial'
          and analyze(tmp)['perGuid']['g1']['verdict'] == 'NO_HOST_PHASE', 'no host phase is unobserved')
    (tmp / 'A' / 'realplay.log').write_text(
        'ROSTER-SPAWN idx=0 guid=g1 label=1:X name=X\n'
        'ROSTER-DEATH-PREDEATH idx=0 frame=11 dt=1.0 tc=600\n'
        'ROSTER-DEATH-STATE idx=0 frame=11 dt=1.0 tc=600 dead=1 hp=0.0 clip=hit frame=0 '
        'playing=1 animEnabled=0\n', encoding='utf-8')
    check(analyze(tmp)['perGuid']['g1']['verdict'] == 'NO_HOST_DEATH_CLIP',
          'a host that plays no death clip is not a client defect')
    (tmp / 'A' / 'realplay.log').write_text(
        'ROSTER-SPAWN idx=0 guid=g1 label=1:X name=X\n'
        'ROSTER-DEATH-PREDEATH idx=0 frame=11 dt=1.0 tc=600\n'
        'ROSTER-DEATH-STATE idx=0 frame=10 dt=1.0 tc=600 dead=0 hp=40.0 clip=charge frame=0 '
        'playing=1 animEnabled=1\n'
        'ROSTER-DEATH-STATE idx=0 frame=11 dt=1.0 tc=600 dead=1 hp=0.0 clip=die frame=0 '
        'playing=1 animEnabled=1\n', encoding='utf-8')
    check(analyze(tmp)['perGuid']['g1'].get('hostClip') == 'die',
          'same-millisecond rows prefer the dead row')
    for child in (tmp / 'A' / 'realplay.log', tmp / 'B' / 'realplay.log'):
        child.unlink()
    for directory in (tmp / 'A', tmp / 'B', tmp):
        directory.rmdir()
    print('ROOT-MATCH-SELF-TEST checks=%d passed=%d' % (checks, passed))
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
    print('%-26s %-6s %-14s %8s %8s %6s %6s %s' % (
        'label', 'pre->die', 'hostClip', 'delay', 'pre->rx', 'frame', 'diff', 'verdict'))
    for guid, entry in report['perGuid'].items():
        print('%-26s %-6s %-14s %8s %8s %6s %6s %s' % (
            entry['label'], entry.get('hostPreDeathTc', '-'), entry.get('hostClip', '-'),
            entry.get('delayMs', '-'), entry.get('delayVsPreDeathMs', '-'),
            entry.get('clientFrame', '-'), entry.get('frameDiff', '-'), entry['verdict']))
    print('status', report['status'], 'unobserved', len(report['unobserved']))
    return dict(passed=0, failed=1, blocked=2, partial=3)[report['status']]


if __name__ == '__main__':
    raise SystemExit(main())
