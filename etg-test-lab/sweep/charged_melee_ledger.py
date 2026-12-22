"""Standalone oracle for one charged-melee attack, not an NDJSON decoder.

grade(attack, owner, remote) accepts normalized evidence from one complete case.
Every row carries caseId, actorSlot, gun, operationId, hand and local frame.
Frames need only be monotone within each peer/ledger. Do not manufacture rows
from flags, a template, idle pose or an empty log. Native geometry and remote
view each require a complete census: drawable is the independently observed
number of distinct drawable body parts on that peer, not a boolean or a copy
of the other peer's count. asset is the independently resolved body identity.
An unproved render batch cannot substitute for multiple expected parts.
A clear is a post-End absence observation, not receipt of End. supply rows
through the end of the observation window, including any later reappearance.

A: native birth/geometry/bind/retire use instance+borrowGen; receiver uses wire.
B: fire is the actual fired variant, frame is an observed held swing clip/frame;
vfx/audio/impact carry an occurrence number and a matched logical emitter (not
a cross-machine Unity InstanceID). summary counts cover all source occurrences
in the completed attack window, including conditional effects. Empty/missing
observations are not a negative-control witness. See fixtures for row shapes.
"""
from collections import Counter


class Bad(ValueError):
    pass


def need(ok, code):
    if not ok:
        raise Bad(code)


def integer(row, key, low=0, high=2147483647):
    v = row.get(key)
    need(type(v) is int and low <= v <= high, 'INVALID_' + key)
    return v


def name(row, key):
    v = row.get(key)
    need(type(v) is str and v.strip(), 'INVALID_' + key)
    return v


def flag(row, key):
    v = row.get(key)
    need(type(v) is bool, 'INVALID_' + key)
    return v


def scope(r):
    need(type(r) is dict, 'INVALID_ROW')
    hand = name(r, 'hand')
    need(hand in ('main', 'off'), 'INVALID_HAND')
    return (name(r, 'caseId'), integer(r, 'actorSlot', 0, 3),
            integer(r, 'gun'), integer(r, 'operationId', 1, 4294967295), hand)


def native(r):
    i = integer(r, 'instance', -2147483648)
    need(i != 0, 'INVALID_INSTANCE')
    return i, integer(r, 'borrowGen', 1)


def wire(r):
    return integer(r, 'wire', 1, 4294967295)


BODY = ('birth', 'geometry', 'bind', 'retire', 'view', 'end', 'clear')
SWING = ('fire', 'swing', 'vfx', 'audio', 'impact', 'summary')


def rows(stream, kinds, key):
    need(type(stream) is list, 'INVALID_STREAM')
    last = -1
    for r in stream:
        need(type(r) is dict, 'INVALID_ROW')
        kind = name(r, 'kind')
        need(kind in BODY + SWING, 'UNKNOWN_ROW')
        if kind not in kinds:
            continue
        need(scope(r) == key, 'WRONG_OPERATION_OR_HAND')
        f = integer(r, 'frame')
        need(f >= last, 'OUT_OF_ORDER')
        last = f
        yield kind, f, r


def body(key, owner, remote):
    bodies, wires, gens, live_instances = {}, {}, set(), set()
    for k, f, r in rows(owner, BODY, key):
        need(k in ('birth', 'geometry', 'bind', 'retire'), 'WRONG_SIDE')
        n = native(r)
        if k == 'birth':
            need(n not in bodies and n[1] not in gens, 'DUPLICATE_BIRTH')
            need(n[0] not in live_instances, 'OVERLAPPING_NATIVE_BORROW')
            gens.add(n[1])
            live_instances.add(n[0])
            bodies[n] = dict(geometry=None, wire=None, retired=False)
            continue
        need(n in bodies and not bodies[n]['retired'], 'UNPROVEN_BIRTH')
        b = bodies[n]
        if k == 'geometry':
            need(flag(r, 'complete'), 'GEOMETRY_UNPROVEN')
            count = integer(r, 'drawable')
            asset = name(r, 'asset') if count else None
            need(count or ('asset' in r and r['asset'] is None), 'GEOMETRY_CONFLICT')
            census = (asset, count)
            need(b['geometry'] is None or b['geometry'] == census, 'GEOMETRY_CONFLICT')
            b['geometry'] = census
        elif k == 'bind':
            w = wire(r)
            need(b['wire'] is None and w not in wires, 'AMBIGUOUS_BINDING')
            wires[w] = n
            b['wire'] = w
        else:
            b['retired'] = True
            live_instances.remove(n[0])
    need(bodies and all(b['retired'] and b['wire'] and b['geometry'] is not None
                       for b in bodies.values()), 'BODY_EVIDENCE_INCOMPLETE')
    states = {w: [False, None, False, None] for w in wires}
    for k, f, r in rows(remote, BODY, key):
        w = wire(r)
        need(w in wires, 'UNKNOWN_WIRE')
        s = states[w]
        if k == 'view':
            need(s[1] is None, 'BODY_RESURRECTED')
            # A decoder must emit a view of an actual live object, not absence.
            need(flag(r, 'alive'), 'NO_LIVE_WITNESS')
            obj = integer(r, 'object', -2147483648)
            need(obj != 0 and (s[3] is None or obj == s[3]), 'DUPLICATE_BODY')
            need(not any(w2 != w and s2[3] == obj and s2[1] is None
                         for w2, s2 in states.items()), 'BODY_OBJECT_ALIAS')
            s[3] = obj
            asset, expected_count = bodies[wires[w]]['geometry']
            need(flag(r, 'complete'), 'REMOTE_GEOMETRY_UNPROVEN')
            observed_count = integer(r, 'drawable')
            drawn = flag(r, 'drawing')
            need(drawn == (observed_count > 0), 'VISIBLE_BODY_MISMATCH')
            need(observed_count == expected_count, 'DRAWABLE_PART_COUNT_MISMATCH')
            if drawn:
                need(not flag(r, 'fallback') and name(r, 'asset') == asset,
                     'WRONG_VISIBLE_BODY')
            s[0] = True
        elif k == 'end':
            need(s[0] and s[1] is None, 'UNPAIRED_END')
            s[1] = f
        elif k == 'clear':
            need(s[1] is not None and f > s[1] and not flag(r, 'alive')
                 and not flag(r, 'drawing'), 'NO_POST_END_CLEAR')
            s[2] = True
        else:
            raise Bad('WRONG_SIDE')
    need(all(s[2] for s in states.values()), 'BODY_TERMINAL_UNPROVEN')


def swing(key, owner, remote):
    def collect(stream, source, fired):
        frames, effects, counts = set(), {}, Counter()
        closed = False
        for k, f, r in rows(stream, SWING, key):
            need(not closed, 'AFTER_SWING_WINDOW')
            if k == 'fire':
                need(source and fired is None, 'DUPLICATE_OR_FOREIGN_FIRE')
                # Independent descriptor from the actual fired variant, never
                # DefaultModule's first charged tier or the receiver's selection.
                attack_clip = name(r, 'attackClip')
                need(attack_clip != name(r, 'idleClip'), 'AMBIGUOUS_SWING_CLIP')
                pool = r.get('enemyImpactPool')
                need('enemyImpactPool' in r and (pool is None or
                     (type(pool) is str and pool.strip())), 'INVALID_IMPACT_POOL')
                fired = name(r, 'variant'), attack_clip, pool
                continue
            need(fired is not None, 'FIRED_VARIANT_UNPROVEN')
            if k == 'swing':
                need(flag(r, 'held') and flag(r, 'drawing') and
                     name(r, 'phase') == 'swing' and name(r, 'clip') == fired[1],
                     'NOT_HELD_SWING')
                frames.add((fired[1], integer(r, 'clipFrame')))
            elif k == 'summary':
                closed = flag(r, 'complete')
                need(closed and all(integer(r, t+'Count') == counts[t]
                                    for t in ('audio', 'vfx', 'impact')), 'INCOMPLETE_CENSUS')
            else:
                token = k, integer(r, 'occurrence', 1)
                need(token not in effects, 'DUPLICATE_EFFECT')
                if k == 'impact':
                    need(name(r, 'variant') == fired[0] and name(r, 'pool') == fired[2],
                         'WRONG_IMPACT_VARIANT')
                    signature = (fired[0], fired[2], name(r, 'target'))
                elif k == 'audio':
                    need(flag(r, 'posted') and not flag(r, 'loop'), 'NO_ONESHOT_POST')
                    signature = name(r, 'event'), name(r, 'emitter')
                else:
                    need(flag(r, 'drawing'), 'NO_VFX_WITNESS')
                    signature = name(r, 'effect'), name(r, 'emitter')
                effects[token] = signature
                counts[k] += 1
        need(closed and frames and counts['audio'], 'SWING_EVIDENCE_INCOMPLETE')
        return fired, frames, effects

    fired, expected, effects = collect(owner, True, None)
    _, observed, replay = collect(remote, False, fired)
    need(observed <= expected and bool(observed), 'WRONG_SWING_FRAME')
    need(replay == effects, 'OPERATION_EFFECT_MISMATCH')


def grade(attack, owner, remote):
    """Return separate A/B verdicts; incomplete/malformed normalized evidence fails closed."""
    result = {}
    for label, check in (('A', body), ('B', swing)):
        try:
            check(scope(attack), owner, remote)
            result[label] = {'grade': 'GREEN', 'issues': []}
        except Bad as e:
            result[label] = {'grade': 'RED', 'issues': [str(e)]}
    result['grade'] = 'GREEN' if all(x['grade'] == 'GREEN' for x in result.values()) else 'RED'
    return result
