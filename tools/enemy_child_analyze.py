"""#369 native evidence analyzer: compares the host's and the client's observed child animators, slot by slot.

usage: python -I tools/enemy_child_analyze.py <host-lines> <client-lines> <inventory.json> <out-prefix> [roster-lines]
<host-lines>/<client-lines> are the [enemy-child] lines of each end's etgm_logs (ETGM_ENEMY_CHILD_TRACE=1);
<inventory.json> is etg-test-lab/fixtures/enemy-roster/child-inventory-369.json (guid -> name, issue); [roster-lines] are
the ROSTER lines of the host's realplay.log. Only reads those files; writes <out-prefix>.json and <out-prefix>.md.

What each end logs (EtgMultiplayerEnemyChildAnimator.cs):
  table guid= slots= excluded= paths=a|b   the slot table this end built from the prefab
  ent  id= guid= slots= excluded= ms=   a new entity (actor) took this wire id on this end
  tx   id= slot= seq= clip= frame= flags= ms=   host: a record whose clip or flags changed was sent
  rx   id= slot= seq= clip= frame= flags= result= ms=   client: such a record was applied
  obs  id= slot= clip= frame= play= vis= flip= sid= ms=   every 6 frames, what the child really shows
       (slot S is the actor's animated ShadowObject, which 0x10's shadow field paints by sprite id)
  clipinfo guid= slot= clip= frames= fps= wrap= sids=   first time an end shows a clip in a slot
Both ends run on one machine, so ms (Environment.TickCount) is one clock.

Acceptance (#369): the client's child clip matches the host's, a clip switch shows on the client within 30 frames
or 500 ms, and the frame difference is at most 2. Measured here as:
  switch delay  for every host clip change seen in obs, the first client obs showing that occurrence of the clip
                (slot S: a client sprite id that belongs to that clip); switches before the client had the entity
                are counted apart; the search ends 50 ms after the next host clip, never at a later recurrence.
                A transient with a successful rx but no independent obs is APPLIED_NOT_OBSERVED; an incomplete
                500 ms window before the entity disappears is CENSORED. Neither is a visual pass.
                tx->rx latency of the same seq is reported separately (the channel itself)
  frame diff    each client obs against the host's last obs at or before it (at most 50 ms earlier), same clip,
                cyclic distance for looping clips (slot S: the nearest frame of the host clip with that sprite id)
  clip mismatch paired obs on different clips, except from 50 ms before to 500 ms after a host switch (the host's
                own obs cadence trails its switch by up to one interval)

`verdict` is the strict reading (every switch independently observed, frame difference against the host's last obs).
`verdictTicket` is the sub-tickets' own wording ("the client plays the same child clip within 30 frames or 500 ms of
the host entering the phase, frame difference at most 2; failure: the client's phase is missing or over threshold"):
  - a host occurrence visible for no longer than one observation interval (max of 16 ms and the slower end's median
    obs cadence, capped at the 50 ms pairing window) cannot be confirmed by any sampling on either end, so it is
    removed from the host sequence and listed in `ticketExempt`; identical neighbours are merged and the remaining
    occurrences are matched again with the same rules: each must be OBSERVED within 500 ms;
  - Environment.TickCount advances in ~15.6 ms steps and both ends read the same counter, so samples inside one
    tick cannot be ordered: a client obs is compared with the host obs at the SAME tick only, smallest difference
    kept (`frameDiffTicket`). When no host obs shares the tick, the nearest earlier host obs is used exactly as
    in strict pairing (`frameDiff`): a host sample 16 ms earlier is not ordering ambiguity and cannot lower the
    difference; a sustained 3-frame lag still fails;
  - CENSORED occurrences that would gate leave the slot UNVERIFIED; the shadow slot S stays LEGACY_SHADOW_ONLY.
"""
import io
import json
import re
import sys
from collections import Counter, defaultdict

LINE = re.compile(r'\[enemy-child\] (\S+)(.*)$')
PAIR = re.compile(r'(\w+)=(\S+)')
PAIR_MS = 50
SWITCH_MS = 500
# 一次切换在宿主上可见的时长不超过一个观测间隔（60 fps 下 16 ms）时，它落在两次观测之间就是
# 物理上不可独立拍到的；这类由 `subSampleSwitches` 单列，不冒充「客机没跟上」。
SWITCH_SAMPLE_MS = 16
SEARCH_MS = 3000
LOOPS = ('Loop', 'LoopFidget', 'RandomLoop')


def parse(path):
    events = []
    with io.open(path, encoding='utf-8', errors='replace') as handle:
        for raw in handle:
            m = LINE.search(raw)
            if not m:
                continue
            fields = dict(PAIR.findall(m.group(2)))
            fields['_type'] = m.group(1)
            events.append(fields)
    return events


def num(fields, key, default=None):
    try:
        return int(fields[key])
    except (KeyError, ValueError):
        return default


def entities(events):
    """id -> [(start_ms, guid)] in log order."""
    table = defaultdict(list)
    for e in events:
        if e['_type'] == 'ent':
            table[num(e, 'id')].append((num(e, 'ms', 0), e.get('guid', '-')))
    return table


def owner_at(table, wid, ms):
    found = None
    for start, guid in table.get(wid, []):
        if start <= ms + 1:
            found = (start, guid)
    return found


def observations(events, table):
    """((id, start_ms, guid), slot) -> [(ms, clip, frame, play, vis, sid)]."""
    obs = defaultdict(list)
    for e in events:
        if e['_type'] != 'obs':
            continue
        wid, ms = num(e, 'id'), num(e, 'ms', 0)
        owner = owner_at(table, wid, ms)
        if owner is None:
            continue
        obs[((wid, owner[0], owner[1]), e.get('slot'))].append(
            (ms, e.get('clip', '-'), num(e, 'frame', -1), num(e, 'play', 0), num(e, 'vis', 0), num(e, 'sid', -1),
             num(e, 'gen', 0)))
    for series in obs.values():
        series.sort()
    return obs


def cyclic(a, b, length, loops):
    d = abs(a - b)
    if loops and length:
        d = min(d, length - d)
    return d


def pct(values, q):
    if not values:
        return None
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, max(0, int(round(q * (len(ordered) - 1)))))]


def cadence(series):
    """Median step between consecutive distinct obs timestamps of one end (its observation interval)."""
    stamps = sorted(set(s[0] for s in series))
    return pct([b - a for a, b in zip(stamps, stamps[1:]) if b > a], 0.5) or 0


def compare(guid, slot, hseries, cseries, info, crx=()):
    """Switch delays, frame differences and mismatches of one slot."""
    shadow = slot == 'S'

    def generation(sample):
        return sample[6] if len(sample) > 6 else 0

    def shows(clip, gen, sample):
        if not shadow:
            return sample[1] == clip and generation(sample) == gen
        sids = info.get((guid, slot, clip), {}).get('sids')
        return sample[5] in sids if sids else sample[1] == clip

    switches = []
    last = None
    for sample in hseries:
        key = (sample[1], generation(sample))
        if key != last:
            switches.append((sample[0], sample[1], generation(sample)))
            last = key
    # 一个客机 clip episode 只能证明一次主机 episode；同名快切不能重复借用下一次的观测。
    client_episode, episode, last = [], -1, None
    for sample in cseries:
        key = (sample[5],) if shadow else (sample[1], generation(sample))
        if key != last:
            episode += 1
            last = key
        client_episode.append(episode)
    client_from = cseries[0][0] if cseries else None

    def match(switch_list):
        """Credit each host occurrence in `switch_list` with a client obs (one client episode per occurrence)."""
        # 同一个 clip / generation 可能在一次观测间隔内被主机切了两次（例如 0 ms 的占位切换紧跟着
        # 真正的长切换）。原先按「先到先得」认领，短的那次会把客机 episode 抢走，紧跟着的长 episode
        # 就判成「不可分辨」——但客机那段时间其实一直显示着这个 clip（native-369c/369d 的 24 条都是这样）。
        # 改成「最近的同 clip 切换优先」：只有当本切换比任何更晚的同 clip 切换都更靠近这次观测时，才认领。
        same_key_later = [None] * len(switch_list)
        for i in range(len(switch_list) - 1, -1, -1):
            best = None
            for j in range(i + 1, len(switch_list)):
                if switch_list[j][1] != switch_list[i][1] or switch_list[j][2] != switch_list[i][2]:
                    continue
                best = switch_list[j][0]
                break
            same_key_later[i] = best
        consumed = set()
        out = {'delays': [], 'missed': [], 'preClient': 0, 'appliedNotObserved': [], 'censored': [],
               'ambiguous': [], 'evidence': []}
        for index, (ms, clip, gen) in enumerate(switch_list):
            if client_from is not None and ms < client_from - PAIR_MS:
                out['preClient'] += 1
                continue
            until = switch_list[index + 1][0] if index + 1 < len(switch_list) else hseries[-1][0]
            search_end = min(ms + SEARCH_MS, until + PAIR_MS)
            hit = None
            for ci, sample in enumerate(cseries):
                if sample[0] < ms - PAIR_MS:
                    continue
                if sample[0] > search_end:
                    break
                if shows(clip, gen, sample) and client_episode[ci] not in consumed:
                    # 归属到「离这次观测最近」的同 clip 切换。等距时（同一毫秒内的 0 ms 占位切换
                    # 紧跟真正的切换，观测也正好落在这一毫秒）归**后**一个：占位切换没有可见时长，
                    # 前一个也可以说没落地，但只有后一个能解释「客机从这里起一直是这个 clip」。
                    # 旧规则要求严格更近，等距就把观测留给了前一条，于是后面整段被判「不可分辨」
                    # （native-369k 的 b1770e0f/72/0 就是这样：两端明明一直一致）。
                    later = same_key_later[index]
                    if later is not None and abs(sample[0] - later) <= abs(sample[0] - ms):
                        continue  # 这次观测离后一个同 clip 切换同样近或更近，归它
                    hit = sample[0]
                    consumed.add(client_episode[ci])
                    break
            verdict = 'OBSERVED'
            if hit is not None:
                delay = max(0, hit - ms)
                out['delays'].append(delay)
                if delay > SWITCH_MS:
                    verdict = 'LATE'
            elif until - ms <= 250 and any(ms - PAIR_MS <= rx[0] <= search_end and rx[1] == clip
                                           and rx[2] in ('play', 'replay', 'hold', 'keep', 'nudge', 'clear')
                                           and (rx[3] if len(rx) > 3 else 0) == gen for rx in crx):
                out['appliedNotObserved'].append(clip)
                verdict = 'APPLIED_NOT_OBSERVED'
            elif any(ms - PAIR_MS <= sample[0] <= search_end and shows(clip, gen, sample)
                                    and client_episode[ci] in consumed for ci, sample in enumerate(cseries)):
                out['ambiguous'].append(clip)
                verdict = 'REUSED_EPISODE_UNVERIFIED'
            elif cseries and cseries[-1][0] < ms + SWITCH_MS and hseries[-1][0] < ms + SWITCH_MS:
                out['censored'].append(clip)
                verdict = 'CENSORED'
            else:
                out['missed'].append(clip)
                verdict = 'MISSED'
            # 一个切换宿主只存在一个采样间隔、而客机在这整段里的每一次观测都显示着它：
            # 客机的画面全程正确，只是「进入该 clip 的那一帧」在任何一个独立证据流里都看不见
            # （宿主自己的 obs 间隔同样是 15–16 ms，客体两端的观测都要拍到它才算数）。
            # 这不是「客机没跟上」，也不是「本通道没覆盖」，所以单列，不算进 miss/applied。
            # 但它也不等于一次被独立观测到的切换：门限照旧不放松，只是把「为什么够不着」记清楚。
            # 零时长的切换没有「区间」可言，不假装客机守住了它（那种只进 subSampleSwitches）。
            covered = verdict != 'OBSERVED' and until > ms and until - ms <= SWITCH_MS and any(
                ms <= s[0] <= until and shows(clip, gen, s) for s in cseries)
            out['evidence'].append({'ms': ms, 'clip': clip, 'generation': gen, 'hostUntil': until,
                                    'clientMs': hit, 'verdict': verdict, 'clientHeldWholeSpan': covered})
        return out

    strict = match(switches)
    delays, missed, pre_client = strict['delays'], strict['missed'], strict['preClient']
    applied_unobserved, censored = strict['appliedNotObserved'], strict['censored']
    ambiguous, switch_evidence = strict['ambiguous'], strict['evidence']
    switch_times = [ms for ms, _, _ in switches]

    def frame_distance(host, sample):
        if sample[1] != host[1] or generation(sample) != generation(host):
            return None
        meta = info.get((guid, slot, host[1]), {})
        frames, loops = meta.get('frames', 0), meta.get('loops', False)
        if meta.get('wrap') == 'LoopSection':
            start = meta.get('loopStart', 0)
            if host[2] >= start and sample[2] >= start:
                frames -= start
                loops = True
        return cyclic(host[2], sample[2], frames, loops)

    diffs, mismatches, samples, paired = [], 0, [], 0
    tick_diffs, tick_mismatches = [], 0
    hi = 0
    for sample in cseries:
        cms = sample[0]
        while hi + 1 < len(hseries) and hseries[hi + 1][0] <= cms:
            hi += 1
        if not hseries or hseries[hi][0] > cms or cms - hseries[hi][0] > PAIR_MS:
            continue
        host = hseries[hi]
        paired += 1
        recent = any(-PAIR_MS <= cms - t <= SWITCH_MS for t in switch_times)
        if not shadow:
            # 票面口径：两端读同一个 Environment.TickCount（约 15.6 ms 一跳），同一跳里的行序排不出先后；
            # 只有 TickCount 与客机样本完全相同的主机观测算等价候选，取同 clip 的最小帧差。
            # 前一个 tick 的主机样本明明早 16 ms，不属于排序歧义，不能借它把差压低；没有同刻主机观测时
            # 候选只剩严格配对的那条（最近的不晚于客机的主机观测），那是 strict 口径，不是 16 ms 内证据。
            lo = hi
            while lo > 0 and hseries[lo - 1][0] == cms:
                lo -= 1
            near = [d for d in (frame_distance(h, sample) for h in hseries[lo:hi + 1]) if d is not None]
            if near:
                tick_diffs.append(min(near))
            elif not recent:
                tick_mismatches += 1
        meta = info.get((guid, slot, host[1]), {})
        frames, loops = meta.get('frames', 0), meta.get('loops', False)
        if meta.get('wrap') == 'LoopSection':
            start = meta.get('loopStart', 0)
            if host[2] >= start and sample[2] >= start:
                frames -= start
                loops = True
        if shadow:
            sids = meta.get('sids') or []
            if sample[5] == host[5]:
                diffs.append(0)
                continue
            where = [f for f, sid in enumerate(sids) if sid == sample[5]]
            if where:
                diffs.append(min(cyclic(host[2], f, frames, loops) for f in where))
                continue
        elif sample[1] == host[1] and generation(sample) == generation(host):
            diffs.append(cyclic(host[2], sample[2], frames, loops))
            continue
        if not recent:
            mismatches += 1
            if len(samples) < 6:
                samples.append('%d:%s/%s' % (cms, host[1], sample[1] if not shadow else 'sid%d' % sample[5]))
    within = sum(1 for d in diffs if d <= 2)
    verdict = 'NO_CLIENT'
    if cseries:
        ok_switch = not missed and all(d <= SWITCH_MS for d in delays)
        ok_frames = bool(diffs) and within == len(diffs)
        if ok_switch and ok_frames and mismatches == 0:
            verdict = 'PAIRED_PARTIAL' if applied_unobserved or censored or ambiguous else 'PAIRED'
        else:
            verdict = 'FAIL'
    if shadow and verdict == 'PAIRED':
        verdict = 'LEGACY_SHADOW_ONLY'  # 根0x10贴片观察，不是0xD2子动画准入
    # 票面口径的切换门：宿主可见不超过一个观测间隔的切换任何一端都拍不到——把它从主机切换序列里
    # 拿掉（单列 ticketExempt），前后相同的 clip/代次合并成一次，再按同一套认领规则重配一遍；
    # 剩下的每一次都必须 500 ms 内被客机独立观测到（CENSORED 记未核验，其余一律判红）。末段不按短切换处理。
    # 观测间隔取两端中位步长，但不超过配对窗 50 ms：观测太稀时宁可判不了，也不把更长的切换豁免掉。
    interval = min(PAIR_MS, max(SWITCH_SAMPLE_MS, cadence(hseries), cadence(cseries)))
    kept, exempt = [], []
    for index, (ms, clip, gen) in enumerate(switches):
        if index + 1 < len(switches) and switches[index + 1][0] - ms <= interval:
            exempt.append({'ms': ms, 'clip': clip, 'generation': gen, 'hostUntil': switches[index + 1][0],
                           'verdict': 'SUB_INTERVAL'})
            continue
        if kept and kept[-1][1] == clip and kept[-1][2] == gen:
            continue
        kept.append((ms, clip, gen))
    ticket = match(kept)
    gating, unverified = [], []
    for e in ticket['evidence']:
        if e['verdict'] == 'OBSERVED':
            continue
        (unverified if e['verdict'] == 'CENSORED' else gating).append(e)
    tick_within = sum(1 for d in tick_diffs if d <= 2)
    verdict_ticket = 'NO_CLIENT'
    if cseries:
        if shadow:
            verdict_ticket = 'LEGACY_SHADOW_ONLY'
        elif gating or tick_mismatches or not tick_diffs or tick_within != len(tick_diffs):
            verdict_ticket = 'FAIL'
        elif unverified:
            verdict_ticket = 'UNVERIFIED'
        else:
            verdict_ticket = 'PASS'

    def brief(events):
        return ['%s@%d+%d:%s' % (e['clip'], e['ms'], e['hostUntil'] - e['ms'], e['verdict']) for e in events]
    return {'clips': sorted(set(c for _, c, _ in switches)), 'switches': len(switches), 'preClientSwitches': pre_client,
            'missed': missed[:8], 'appliedNotObserved': applied_unobserved, 'censored': censored, 'ambiguousEpisode': ambiguous,
            'heldWholeSpan': sum(1 for e in switch_evidence if e['clientHeldWholeSpan']),
            'subSampleSwitches': sum(1 for e in switch_evidence
                                     if e['verdict'] != 'OBSERVED' and not e['clientHeldWholeSpan']
                                     and e['hostUntil'] - e['ms'] <= SWITCH_SAMPLE_MS),
            'switchEvidence': switch_evidence,
            'delayMs': {'max': max(delays) if delays else None, 'p95': pct(delays, 0.95), 'median': pct(delays, 0.5)},
            'pairedObs': paired,
            'frameDiff': {'max': max(diffs) if diffs else None, 'withinTwo': within, 'compared': len(diffs)},
            'clipMismatch': mismatches, 'mismatchSamples': samples, 'verdict': verdict,
            'obsIntervalMs': interval, 'ticketExempt': brief(exempt), 'ticketGating': brief(gating),
            'ticketUnverified': brief(unverified), 'ticketMismatch': tick_mismatches,
            'frameDiffTicket': {'max': max(tick_diffs) if tick_diffs else None, 'withinTwo': tick_within,
                                'compared': len(tick_diffs)},
            'verdictTicket': verdict_ticket}


def main():
    host_path, client_path, inv_path, out_prefix = sys.argv[1:5]
    roster = Counter()
    if len(sys.argv) > 5:
        for raw in io.open(sys.argv[5], encoding='utf-8', errors='replace'):
            m = re.search(r'ROSTER-(SPAWN|MISS) idx=\d+ guid=(\S+)', raw)
            if m:
                roster[(m.group(2)[:8], m.group(1))] += 1
    inventory = json.load(io.open(inv_path, encoding='utf-8'))
    names = {g[:8]: v.get('name', '-') for g, v in inventory.items()}
    issues = {g[:8]: v.get('issue') for g, v in inventory.items()}
    host_events = parse(host_path)
    client_events = parse(client_path)
    host_obs = observations(host_events, entities(host_events))
    client_obs = observations(client_events, entities(client_events))
    client_rx = defaultdict(list)
    for e in client_events:
        if e['_type'] == 'rx':
            client_rx[(num(e, 'id'), e.get('slot'))].append((num(e, 'ms', 0), e.get('clip', '-'), e.get('result', '-'), num(e, 'gen', 0)))
    slot_paths, info = {}, {}
    for e in host_events:
        if e['_type'] == 'table' and e.get('paths', '-') != '-':
            slot_paths[e.get('guid')] = e['paths'].split('|')
    for e in host_events + client_events:
        if e['_type'] == 'clipinfo':
            sids = [int(x) for x in e.get('sids', '').split(',') if x.lstrip('-').isdigit()]
            info.setdefault((e.get('guid'), e.get('slot'), e.get('clip')), {
                'frames': num(e, 'frames', 0), 'loops': e.get('wrap', '') in LOOPS, 'sids': sids,
                'wrap': e.get('wrap', ''), 'loopStart': num(e, 'loopStart', 0)})

    per_slot = {}
    for (hkey, slot), hseries in host_obs.items():
        wid, hstart, guid = hkey
        candidates = [k for (k, s) in client_obs if s == slot and k[0] == wid and k[2] == guid
                      and k[1] >= hstart - 2000]
        ckey = min(candidates, key=lambda k: abs(k[1] - hstart)) if candidates else None
        cseries = client_obs.get((ckey, slot), []) if ckey else []
        if slot == 'S':
            path = 'ShadowObject'
        else:
            paths = slot_paths.get(guid, [])
            index = int(slot) if slot is not None and slot.isdigit() else -1
            path = paths[index] if 0 <= index < len(paths) else '-'
        row = compare(guid, slot, hseries, cseries, info, client_rx.get((wid, slot), []))
        row.update({'guid': guid, 'id': wid, 'slot': slot, 'path': path, 'hostObs': len(hseries),
                    'clientObs': len(cseries), 'name': names.get(guid, '-'), 'issue': issues.get(guid)})
        per_slot['%s/%d/%s' % (guid, wid, slot)] = row

    tx = {}
    for e in host_events:
        if e['_type'] == 'tx':
            tx[num(e, 'seq')] = num(e, 'ms', 0)
    latency = []
    results = Counter()
    for e in client_events:
        if e['_type'] == 'rx':
            results[e.get('result', '-')] += 1
            sent = tx.get(num(e, 'seq'))
            if sent is not None:
                latency.append(num(e, 'ms', 0) - sent)
    summary = {
        'hostEvents': Counter(e['_type'] for e in host_events),
        'clientEvents': Counter(e['_type'] for e in client_events),
        'txRxLatencyMs': {'n': len(latency), 'median': pct(latency, 0.5), 'p95': pct(latency, 0.95),
                          'max': max(latency) if latency else None},
        'rxResults': results,
        'verdicts': Counter(r['verdict'] for r in per_slot.values()),
        'verdictsTicket': Counter(r['verdictTicket'] for r in per_slot.values()),
        'roster': {'%s:%s' % k: v for k, v in roster.items()},
    }
    doc = {'analysisVersion': 7,
           'criteria': 'verdict: all paired frame differences <=2; no unobserved switches accepted. '
                       'verdictTicket: sub-ticket wording; sub-interval host transients listed not gating; '
                       'frame difference against same-tick host observations only, nearest earlier host obs '
                       'is the strict fallback',
           'summary': summary, 'slots': per_slot}
    io.open(out_prefix + '.json', 'w', encoding='utf-8').write(json.dumps(doc, ensure_ascii=False, indent=1,
                                                                          default=dict) + '\n')
    lines = ['# #369 child animator pairing', '',
             '- tx->rx latency: %s' % json.dumps(summary['txRxLatencyMs']),
             '- rx results: %s' % json.dumps(results),
             '- verdicts: %s' % json.dumps(summary['verdicts']),
             '- verdicts (ticket wording): %s' % json.dumps(summary['verdictsTicket']), '',
             '| issue | name | guid | id | slot | path | clips | switches | missed | applied-only/censored/ambiguous | delay max '
             '| frame diff max | <=2 | mismatch | verdict | exempt/gating | tick diff max | ticket |',
             '|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|']
    for key in sorted(per_slot, key=lambda k: (str(per_slot[k]['issue']), per_slot[k]['guid'], per_slot[k]['id'],
                                               str(per_slot[k]['slot']))):
        r = per_slot[key]
        lines.append('| %s | %s | %s | %s | %s | %s | %s | %d | %s | %d/%d/%d | %s | %s | %d/%d | %s | %s | %d/%d | %s | %s |' % (
            r['issue'] or '-', r['name'], r['guid'], r['id'], r['slot'], r['path'], ' '.join(r['clips'])[:80],
            r['switches'], ' '.join(r['missed']) or '-', len(r['appliedNotObserved']), len(r['censored']), len(r['ambiguousEpisode']),
            r['delayMs']['max'], r['frameDiff']['max'],
            r['frameDiff']['withinTwo'], r['frameDiff']['compared'],
            ('%d %s' % (r['clipMismatch'], ' '.join(r['mismatchSamples']))).strip(), r['verdict'],
            len(r['ticketExempt']), len(r['ticketGating']), r['frameDiffTicket']['max'], r['verdictTicket']))
    io.open(out_prefix + '.md', 'w', encoding='utf-8').write('\n'.join(lines) + '\n')
    print('slots', len(per_slot), dict(summary['verdicts']), 'ticket', dict(summary['verdictsTicket']))


if __name__ == '__main__':
    main()
