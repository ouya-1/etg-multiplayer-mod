"""#370 把「票面时差」与资源本身的死亡剪辑时长摆在一起（只读、纯算术）。

做法：从主机 `realplay.log` 取每一条的 `ROSTER-SPAWN`（prefab 名）与 `ROSTER-DEATH-END`（真正播的
死亡剪辑名），再从 `enemies_base_001` 直读这一具自己的动画库里那个剪辑的帧数与 fps，算出它的时长
与事件帧时刻；最后把分析器给出的「客机第一条落地 − 主机 OnPreDeath」摆上同一行。

这样每一个超过 500 ms 的条目，都能回答「是通道慢，还是原生死亡链本来就要这么久」——
不是推断：`OnDeathBehavior.deathType=Death` 的触发点在 `HealthHaver.FinalizeDeath`（死亡剪辑播完），
`DeathAnimTrigger` 的触发点在剪辑里那一帧，两者都不由本项目的通道决定。
"""
import json
import re
import sys
from pathlib import Path

import UnityPy

ASSET = r"G:/SteamLibrary/steamapps/common/Enter the Gungeon/EtG_Data/StreamingAssets/Assets/enemies_base_001"
SPAWN = re.compile(r'ROSTER-SPAWN idx=(\d+) guid=(\S+) label=(\S+) name=(\S+)')
END = re.compile(r'ROSTER-DEATH-END idx=(\d+) .*?clip=(\S+) maxFrame=(-?\d+)')


def _components(go):
    comps = {}
    for e in go.m_Component:
        comp = e.component.deref()
        if comp is None or comp.type.name != "MonoBehaviour":
            continue
        try:
            cls = comp.read().m_Script.read().m_ClassName
        except Exception:
            continue
        comps.setdefault(cls, comp)
    return comps


def clip_table():
    """按 prefab 建索引：这一具 prefab（含子物体）上所有 `tk2dSpriteAnimator` 引用的动画库，
    库里的每个剪辑按名字查时长；`SpawnShardsOnDeath` 的 triggerName 用来标出事件帧时刻。

    不能按名字在全 bundle 里查：同名剪辑在不同库里帧数/fps 不同（`die` 在本包里既有 13 帧 @12fps
    也有 9 帧 @8fps），按名字取第一个会把 A 的时长按到 B 头上。
    """
    env = UnityPy.load(ASSET)
    by_pid = {r.path_id: r for r in env.objects}
    clip_cache = {}

    def library_clips(path_id):
        if path_id in clip_cache:
            return clip_cache[path_id]
        lib = by_pid.get(path_id)
        out = {}
        if lib is not None:
            try:
                libd = lib.read_typetree()
            except Exception:
                libd = None
            for clip in (libd or {}).get('clips') or []:
                frames = clip.get('frames') or []
                fps = clip.get('fps') or 0
                out[clip.get('name')] = {
                    'frames': len(frames), 'fps': fps,
                    'lengthMs': (len(frames) / fps * 1000.0) if fps else None,
                }
        clip_cache[path_id] = out
        return out

    def animator_libraries(go):
        """这一具 GameObject 及其全部子物体的 tk2dSpriteAnimator 引用的库（按层级顺序）。"""
        libs, stack = [], [go.m_Component]
        while stack:
            components = stack.pop(0)
            for e in components:
                comp = e.component.deref()
                if comp is None or comp.type.name != "MonoBehaviour":
                    continue
                try:
                    cls = comp.read().m_Script.read().m_ClassName
                except Exception:
                    continue
                if cls == 'tk2dSpriteAnimator':
                    ref = (comp.read_typetree().get('library') or {}).get('m_PathID')
                    if ref:
                        libs.append(ref)
                elif cls in ('Transform', 'RectTransform'):
                    tree = comp.read_typetree()
                    for child in tree.get('m_Children') or []:
                        sub = by_pid.get(child.get('m_PathID'))
                        if sub is None:
                            continue
                        try:
                            stack.append(sub.read().m_Component)
                        except Exception:
                            pass
        return libs

    facts = {}
    for reader in env.objects:
        if reader.type.name != "GameObject":
            continue
        go = reader.read()
        comps = _components(go)
        if 'SpawnShardsOnDeath' not in comps or go.m_Name in facts:
            continue
        d = comps['SpawnShardsOnDeath'].read_typetree()
        trigger = d.get('triggerName') or ''
        clips = {}
        for lib_pid in animator_libraries(go):
            for name, info in library_clips(lib_pid).items():
                if name in clips:
                    continue
                event = None
                if trigger and info['fps']:
                    lib = by_pid.get(lib_pid)
                    libd = lib.read_typetree() if lib is not None else {}
                    for clip in (libd or {}).get('clips') or []:
                        if clip.get('name') != name:
                            continue
                        for i, f in enumerate(clip.get('frames') or []):
                            if f.get('triggerEvent') and f.get('eventInfo') == trigger:
                                event = i / info['fps'] * 1000.0
                                break
                        break
                clips[name] = dict(info, eventAtMs=event)
        facts[go.m_Name] = {'deathType': d.get('deathType'), 'trigger': trigger, 'clips': clips}
    return facts


def main():
    run = Path(sys.argv[1])
    analysis = Path(sys.argv[2])
    out_path = Path(sys.argv[3]) if len(sys.argv) > 3 else None
    log = run / 'A' / 'realplay.log'
    spawn, death = {}, {}
    for line in log.read_text(encoding='utf-8', errors='replace').splitlines():
        m = SPAWN.search(line)
        if m:
            spawn[int(m.group(1))] = {'guid': m.group(2), 'label': m.group(3), 'prefab': m.group(4)}
            continue
        m = END.search(line)
        if m:
            death[int(m.group(1))] = {'clip': m.group(2), 'maxFrame': int(m.group(3))}
    table = clip_table()
    report = json.loads(analysis.read_text(encoding='utf-8'))
    rows = []
    for guid, entry in report['perGuid'].items():
        idx = entry['index']
        body = spawn.get(idx) if idx is not None else None
        prefab = body['prefab'] if body else None
        clip_name = (death.get(idx) or {}).get('clip')
        info = (table.get(prefab) or {}) if prefab else {}
        clip = (info.get('clips') or {}).get(clip_name) if clip_name else None
        rows.append({
            'guid': guid,
            'label': entry['label'],
            'prefab': prefab,
            'deathType': info.get('deathType'),
            'trigger': info.get('trigger'),
            'deathClip': clip_name,
            'clipFrames': (clip or {}).get('frames'),
            'clipFps': (clip or {}).get('fps'),
            'clipLengthMs': (clip or {}).get('lengthMs'),
            'eventAtMs': (clip or {}).get('eventAtMs'),
            'preDeathToClientMs': entry['delayMs'],
            'channelMs': entry.get('delayVsTxMs'),
            'clientShardLanded': entry['clientShardLanded'],
            'verdict': entry['verdict'],
        })
    text = json.dumps({'schema': 1, 'issue': 370, 'run': str(run), 'rows': rows},
                      ensure_ascii=False, indent=1)
    if out_path:
        out_path.write_text(text, encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    print('%-24s %-6s %-14s %8s %9s %9s %8s %s' % (
        'label', 'dType', 'deathClip', 'clipMs', 'eventAtMs', 'pre->rx', 'channel', 'verdict'))
    for r in rows:
        fmt = lambda v, s='': ('-' if v is None else ('%.0f%s' % (v, s)))
        print('%-24s %-6s %-14s %8s %9s %9s %8s %s' % (
            r['label'], r['deathType'], r['deathClip'], fmt(r['clipLengthMs']),
            fmt(r['eventAtMs']), fmt(r['preDeathToClientMs']), fmt(r['channelMs']), r['verdict']))


if __name__ == '__main__':
    main()
