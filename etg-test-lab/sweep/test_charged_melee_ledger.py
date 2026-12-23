import unittest
from copy import deepcopy

from charged_melee_ledger import grade


def fixture(visible=False):
    op = dict(caseId='case-a', actorSlot=0, gun=17, operationId=83, hand='main')
    n = dict(instance=-200, borrowGen=3)
    def row(kind, frame, **p):
        return dict(op, kind=kind, frame=frame, **p)
    owner = [row('birth', 1, **n),
             row('geometry', 2, **n, complete=True, drawable=int(visible),
                 asset='native-body' if visible else None),
             row('bind', 2, **n, wire=5), row('retire', 10, **n)]
    remote = [row('view', 4, wire=5, object=-44, alive=True, drawing=visible,
                  complete=True, drawable=int(visible),
                  asset='native-body' if visible else None, fallback=False),
              row('end', 8, wire=5), row('clear', 9, wire=5, alive=False, drawing=False)]
    attack = [row('swing', 3, clip='charged_punch', clipFrame=2, held=True,
                  phase='swing', drawing=True),
              row('audio', 3, occurrence=1, event='charge_release', emitter='main/grip',
                  posted=True, loop=False),
              row('vfx', 4, occurrence=1, effect='charge_shine', emitter='main/tip', drawing=True),
              row('impact', 5, occurrence=1, variant='heavy', target='enemy:2', pool='heavyImpact'),
              row('summary', 12, complete=True, audioCount=1, vfxCount=1, impactCount=1)]
    fired = row('fire', 1, variant='heavy', attackClip='charged_punch',
                idleClip='resting', enemyImpactPool='heavyImpact')
    return op, owner + [fired] + deepcopy(attack), remote + deepcopy(attack)


def find(stream, kind):
    return next(r for r in stream if r['kind'] == kind)


class TestLedger(unittest.TestCase):
    def bad(self, data, ledger):
        res = grade(*data)
        self.assertEqual(res['grade'], 'RED')
        self.assertEqual(res[ledger]['grade'], 'RED', res)

    def test_complete_hidden_and_visible(self):
        for visible in (True, False):
            result = grade(*fixture(visible))
            self.assertEqual(result['grade'], 'GREEN', result)

    def test_white_shell(self):
        data = fixture()
        find(data[2], 'view')['drawing'] = True
        self.bad(data, 'A')

    def test_visible_lost_or_substituted(self):
        for prop, value in [('drawing', False), ('fallback', True), ('asset', 'white')]:
            data = fixture(True)
            find(data[2], 'view')[prop] = value
            self.bad(data, 'A')

    def test_missing_independent_geometry(self):
        op, o, r = fixture()
        self.bad((op, [x for x in o if x['kind'] != 'geometry'], r), 'A')

    def test_only_shell(self):
        op, o, r = fixture()
        result = grade(op, o, [x for x in r if x['kind'] in ('view', 'end', 'clear')])
        self.assertEqual((result['A']['grade'], result['B']['grade'], result['grade']),
                         ('GREEN', 'RED', 'RED'))

    def test_idle_foreign_or_unheld(self):
        for prop, value in [('phase', 'idle'), ('hand', 'off'), ('operationId', 82),
                            ('held', False), ('drawing', False), ('clip', 'idle')]:
            data = fixture()
            find(data[2], 'swing')[prop] = value
            self.bad(data, 'B')

    def test_charge_tier(self):
        for prop, value in [('pool', 'baseImpact'), ('variant', 'basic')]:
            data = fixture()
            find(data[2], 'impact')[prop] = value
            self.bad(data, 'B')

    def test_both_peers_wrong_vs_actual_variant(self):
        data = fixture()
        for stream in data[1:]:
            find(stream, 'impact')['pool'] = 'first-tier-impact'
        self.bad(data, 'B')
        data = fixture()
        for stream in data[1:]:
            find(stream, 'swing')['clip'] = 'resting'
        self.bad(data, 'B')

    def test_live_object_alias(self):
        op, o, r = fixture()
        rs = [dict(x, wire=6) for x in r if x['kind'] in ('view', 'end', 'clear')]
        os = [dict(x, instance=-201, borrowGen=4) for x in o
              if x['kind'] in ('birth', 'geometry', 'bind', 'retire')]
        find(os, 'bind')['wire'] = 6
        o = sorted(os + o, key=lambda x: x['frame'])
        r = sorted(rs + r, key=lambda x: x['frame'])
        self.bad((op, o, r), 'A')
        find(rs, 'view')['object'] = -47
        self.assertEqual(grade(op, o, r)['grade'], 'GREEN')

    def reborrow(self, next_birth):
        op, owner, remote = fixture(True)
        # Same native instance, genuinely distinct remote objects and wires.
        for k in ('birth', 'geometry', 'bind', 'retire'):
            row = dict(find(owner, k), borrowGen=4)
            row['frame'] += next_birth - 1
            if k == 'bind':
                row['wire'] = 6
            owner.append(row)
        for k in ('view', 'end', 'clear'):
            row = dict(find(remote, k), wire=6)
            row['frame'] += next_birth - 1
            if k == 'view':
                row['object'] = -47
            remote.append(row)
        return op, sorted(owner, key=lambda x: x['frame']), sorted(remote, key=lambda x: x['frame'])

    def test_overlapping_native_generations(self):
        result = grade(*self.reborrow(1))
        self.assertEqual(result['A']['issues'], ['OVERLAPPING_NATIVE_BORROW'])
        self.assertEqual((result['A']['grade'], result['B']['grade'], result['grade']),
                         ('RED', 'GREEN', 'RED'))

    def test_retired_then_reborrowed(self):
        result = grade(*self.reborrow(11))  # first retirement at 10
        self.assertEqual((result['A']['grade'], result['B']['grade'], result['grade']),
                         ('GREEN', 'GREEN', 'GREEN'), result)

    def test_independent_drawable_cardinality(self):
        for drawn in (1, 2, 3):
            with self.subTest(drawn=drawn):
                data = fixture(True)
                find(data[1], 'geometry')['drawable'] = 2
                find(data[2], 'view')['drawable'] = drawn
                result = grade(*data)
                expected = 'GREEN' if drawn == 2 else 'RED'
                self.assertEqual((result['A']['grade'], result['B']['grade'], result['grade']),
                                 (expected, 'GREEN', expected), result)
                if drawn != 2:
                    self.assertIn('DRAWABLE_PART_COUNT_MISMATCH', result['A']['issues'])

    def test_remote_census_must_be_complete_and_typed(self):
        for changes in ({'complete': False}, {'drawable': None}, {'drawable': True},
                        {'drawable': []}, {'drawable': 2, 'drawing': False}):
            with self.subTest(changes=changes):
                data = fixture(True)
                find(data[1], 'geometry')['drawable'] = 2
                find(data[2], 'view').update(drawable=2)
                find(data[2], 'view').update(changes)
                self.bad(data, 'A')

    def test_base_variant_positive(self):
        op, o, r = fixture()
        fire = find(o, 'fire')
        fire.update(variant='base', attackClip='ordinary_punch', enemyImpactPool='baseImpact')
        for stream in (o, r):
            find(stream, 'swing')['clip'] = 'ordinary_punch'
            find(stream, 'impact').update(variant='base', pool='baseImpact')
        self.assertEqual(grade(op, o, r)['grade'], 'GREEN')

    def test_conditional_vfx(self):
        op, o, r = fixture()
        def without(s):
            find(s, 'summary')['vfxCount'] = 0
            return [x for x in s if x['kind'] != 'vfx']
        self.bad((op, o, without(r)), 'B')
        self.assertEqual(grade(op, without(o), without(r))['grade'], 'GREEN')

    def test_audio_emitter(self):
        for prop, value in [('emitter', 'off/grip'), ('posted', False), ('event', 'other')]:
            data = fixture()
            find(data[2], 'audio')[prop] = value
            self.bad(data, 'B')

    def test_revived_or_unretired(self):
        op, o, r = fixture()
        self.bad((op, o, r + [dict(r[0], frame=13)]), 'A')
        self.bad((op, o, [x for x in r if x['kind'] != 'end']), 'A')
        self.bad((op, o, [x for x in r if x['kind'] != 'clear']), 'A')

    def test_no_unknown_bind_or_reborrow(self):
        for kind, prop, val in [('bind', 'borrowGen', 4), ('geometry', 'instance', 3)]:
            data = fixture()
            find(data[1], kind)[prop] = val
            self.bad(data, 'A')
        data = fixture()
        find(data[2], 'view')['wire'] = 7
        self.bad(data, 'A')

    def test_malformed_fails_closed(self):
        for wrong in [None, [], {}, True, 1.0, '2']:
            for side, kind, field, ledger in [(1, 'bind', 'borrowGen', 'A'),
                    (2, 'view', 'object', 'A'), (2, 'swing', 'clipFrame', 'B')]:
                data = fixture()
                find(data[side], kind)[field] = wrong
                self.bad(data, ledger)
        self.assertEqual(grade({}, None, [{}])['grade'], 'RED')


if __name__ == '__main__':
    unittest.main()
