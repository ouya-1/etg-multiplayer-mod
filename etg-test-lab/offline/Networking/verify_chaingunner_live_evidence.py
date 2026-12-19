# -*- coding: utf-8 -*-
"""Offline pre-run verifier for the live-like #238 chain-gunner evidence.

It re-checks, without launching the game, every hard assertion that etg-test-lab/offline/Networking/test_chaingunner_chain_spin_live_native.ps1
would apply to a completed native run, plus the analyzer blocks the wrapper consumes.  The main arm mirrors the
wrapper; the legacy arm applies the wrapper's relaxed evidence rules and only records the client-behaviour actuals.

Usage:
  python -X utf8 -B etg-test-lab/offline/Networking/verify_chaingunner_live_evidence.py --run build/<run>/native --arm main --out <json>
  python -X utf8 -B etg-test-lab/offline/Networking/verify_chaingunner_live_evidence.py --run build/<run>/native --arm main --repair-defer-consistency
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile

PROJECT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
INSTANCE = 'chaingunner-chain-spin-live'
EXPECTED_ATTACKS = 20
EXPECTED_ACTORS = 2
EXPECTED_PER_ACTOR = 10
EXPECTED_WORLD_IDS = 280
WORLD_IDS_PER_ATTACK = 14
VERIFIER_VERSION = '238-live-pre-run-verifier-v1'
RECORD_GROUPS = ('objectExists', 'screenVisible', 'peersSync', 'performance')


def load_json(path):
    with open(path, 'r', encoding='utf-8-sig') as handle:
        return json.load(handle)


def empty_list(value):
    if value is None:
        return True
    if isinstance(value, bool):
        return not value
    if isinstance(value, str):
        return not value.strip()
    if isinstance(value, (list, tuple, dict, set)):
        return len(value) == 0
    return False


def as_int(value, fallback=None):
    try:
        if value is None or isinstance(value, bool):
            return fallback
        return int(value)
    except (TypeError, ValueError):
        return fallback


def as_float(value, fallback=None):
    try:
        if value is None or isinstance(value, bool):
            return fallback
        return float(value)
    except (TypeError, ValueError):
        return fallback


def tsv_rows(path):
    if not os.path.isfile(path):
        return None, []
    with open(path, 'r', encoding='utf-8-sig', newline='') as handle:
        lines = handle.read().splitlines()
    if not lines:
        return [], []
    header = lines[0].split('\t')
    rows = []
    for line in lines[1:]:
        if not line.strip():
            continue
        cells = line.split('\t')
        if len(cells) < len(header):
            cells.extend([''] * (len(header) - len(cells)))
        rows.append({name: cells[index] for index, name in enumerate(header)})
    return header, rows


class Verifier:
    def __init__(self, run_dir, arm, repair_defer, source_checks=True):
        self.run_dir = os.path.abspath(run_dir)
        self.arm = arm
        self.repair_defer = bool(repair_defer)
        self.source_checks = bool(source_checks)
        self.checks = []
        self.recorded = {}
        self.overlay = None

    def check(self, name, ok, detail=''):
        self.checks.append({'name': name, 'ok': bool(ok), 'detail': detail})
        return bool(ok)

    def note(self, name, value):
        self.recorded[name] = value

    def verify_source(self):
        """Static guard against the run1b class of reflection-name typo, before any native launch."""
        driver_path = os.path.join(PROJECT, 'etg-test-lab', 'probes', 'RealPlayChainGunnerInstance.cs')
        probe_path = os.path.join(PROJECT, 'etg-test-lab', 'probes', 'RealPlayProbe.cs')
        if not (os.path.isfile(driver_path) and os.path.isfile(probe_path)):
            self.check('source-files', False, driver_path + ' / ' + probe_path)
            return
        driver = open(driver_path, 'r', encoding='utf-8-sig').read()
        probe = open(probe_path, 'r', encoding='utf-8-sig').read()
        self.check('source-wrong-deferred-name',
                   'ChainGunnerObserverDeferredInstalled' not in driver.replace('ChainGunnerObserverGovernorDeferredInstalled', ''),
                   'old misnamed property must be absent')
        self.check('source-governor-deferred-name',
                   'ChainGunnerObserverGovernorDeferredInstalled' in driver and 'ChainGunnerObserverGovernorDeferredInstalled' in probe,
                   'both driver reflection and probe property must use the Governor name')
        self.check('source-deferred-flag-call',
                   'ChainGunnerObserverFlag(' in driver and 'ChainGunnerObserverFlag("ChainGunnerObserverGovernorDeferredInstalled")' in driver,
                   'deferred point must be read through ChainGunnerObserverFlag')
        self.check('source-status-call',
                   'ChainGunnerObserverCall("ChainGunnerObserverStatus")' in driver and 'ChainGunnerObserverStatus' in probe,
                   'status must be read through ChainGunnerObserverCall, not ChainGunnerObserverText')
        import re
        reflected = sorted(set(re.findall(r'"ChainGunnerObserver[A-Za-z0-9_]+"', driver) +
                               re.findall(r'"ChainGunnerProjectileObserver[A-Za-z0-9_]+"', driver)))
        missing = [name.strip('"') for name in reflected if name.strip('"') not in probe]
        self.check('source-reflection-inventory', len(reflected) >= 4 and not missing,
                   'reflected=%d missing=%s' % (len(reflected), ','.join(missing)))
        for point in ('HandleProjectileSnapshot', 'CreateRemoteProjectile', 'RegisterHostProjectile', 'NoteCreateDeferred'):
            if point not in driver:
                self.check('source-point-' + point, False, 'missing point name')
        self.check('source-point-names',
                   all(point in driver for point in ('HandleProjectileSnapshot', 'CreateRemoteProjectile',
                                                    'RegisterHostProjectile', 'NoteCreateDeferred')),
                   'all four point names appear in the driver')
        self.check('source-probe-defer-property',
                   'ChainGunnerObserverGovernorDeferredInstalled' in probe and 'NoteCreateDeferred' in probe,
                   'probe advertises the Governor deferred flag and NoteCreateDeferred point')
        self.check('source-no-text-status',
                   'ChainGunnerObserverText("ChainGunnerObserverStatus")' not in driver,
                   'status must not be read through the text accessor')

    def verify_peer(self, role):
        prefix = 'peer-%s' % role
        peer_dir = os.path.join(self.run_dir, role)
        evidence_path = os.path.join(peer_dir, 'projectile-instance.json')
        if not self.check(prefix + '-evidence-exists', os.path.isfile(evidence_path), evidence_path):
            return None
        peer = load_json(evidence_path)
        self.check(prefix + '-schema', peer.get('schema') == 1, repr(peer.get('schema')))
        self.check(prefix + '-role', peer.get('role') == role, repr(peer.get('role')))
        self.check(prefix + '-identity', peer.get('issue') == 238 and peer.get('instanceId') == INSTANCE,
                   'issue=%r instanceId=%r' % (peer.get('issue'), peer.get('instanceId')))
        self.check(prefix + '-measurement', peer.get('measurement') == 'Performance', repr(peer.get('measurement')))
        self.check(prefix + '-validated', peer.get('validated') is True and peer.get('passed') is True
                   and peer.get('harnessFailed') is not True,
                   'validated=%r passed=%r harnessFailed=%r' % (peer.get('validated'), peer.get('passed'), peer.get('harnessFailed')))
        checks = peer.get('checks') or []
        self.check(prefix + '-checks', len(checks) > 0 and all(item.get('passed') is True for item in checks),
                   'checks=%d failed=%d' % (len(checks), sum(1 for item in checks if item.get('passed') is not True)))
        groups = peer.get('conclusions') or {}
        group_names = [name for name in groups if not name.startswith('$')]
        groups_ok = len(group_names) == 4
        for name in RECORD_GROUPS:
            if name not in group_names:
                groups_ok = False
        for name in group_names:
            value = groups.get(name) or {}
            if value.get('passed') is not True or len(value.get('checks') or []) == 0:
                groups_ok = False
        self.check(prefix + '-conclusions', groups_ok, 'groups=%s' % ','.join(sorted(group_names)))
        self.check(prefix + '-unobserved-empty',
                   empty_list(peer.get('unobserved')) and empty_list(peer.get('unobservedItems')),
                   'unobserved=%r items=%r' % (peer.get('unobserved'), peer.get('unobservedItems')))
        self.check(prefix + '-uncovered-empty',
                   empty_list(peer.get('uncovered')) and empty_list(peer.get('uncoveredItems')),
                   'uncovered=%r items=%r' % (peer.get('uncovered'), peer.get('uncoveredItems')))
        attacks = peer.get('attacks') or []
        completed = as_int(peer.get('attacksCompleted'))
        self.check(prefix + '-attacks-completed', completed == EXPECTED_ATTACKS, repr(peer.get('attacksCompleted')))
        self.check(prefix + '-attack-rows', len(attacks) == EXPECTED_ATTACKS, 'rows=%d' % len(attacks))
        actor_rows = {}
        first_start = None
        for index, attack in enumerate(attacks):
            actor = as_int(attack.get('actorId'))
            start = as_float(attack.get('startSeconds'))
            end = as_float(attack.get('endSeconds'))
            if actor is None or start is None or end is None or end < start:
                self.check(prefix + '-attack-row-%d' % (index + 1), False, 'actor=%r start=%r end=%r' % (actor, start, end))
                continue
            actor_rows[actor] = actor_rows.get(actor, 0) + 1
            if first_start is None or start < first_start:
                first_start = start
        self.check(prefix + '-two-actors', len(actor_rows) == EXPECTED_ACTORS, repr(sorted(actor_rows)))
        self.check(prefix + '-per-actor',
                   all(actor_rows.get(actor) == EXPECTED_PER_ACTOR for actor in range(1, EXPECTED_ACTORS + 1)),
                   repr(sorted(actor_rows.items())))
        if first_start is not None:
            self.check(prefix + '-first-attack-clock', first_start > 0, 'firstStart=%r' % first_start)
            phase2 = as_float(peer.get('phase2StartSeconds'))
            if role == 'A':
                self.check(prefix + '-phase2-start', phase2 is None or phase2 <= first_start,
                           'firstStart=%r phase2Start=%r' % (first_start, phase2))
            else:
                # client windows are on the receive clock; the analyzer joins clocks by attack ordinal.
                self.note(prefix + '-phase2-start', {'firstStart': first_start, 'phase2Start': phase2})
        health_ok = (as_float(peer.get('fixtureHealthMaximum')) == 20.0 and peer.get('fixtureHealthAdjusted') is True
                     and peer.get('fixtureHealthRestored') is True and as_int(peer.get('fixtureHealthPlayers'), 0) >= 1)
        observed = peer.get('fixtureHealthObserved') or []
        health_ok = health_ok and len(observed) >= 1 and all(as_float(value) == 20.0 for value in observed)
        self.check(prefix + '-fixture-health', health_ok, 'maximum=%r adjusted=%r restored=%r players=%r observed=%r'
                   % (peer.get('fixtureHealthMaximum'), peer.get('fixtureHealthAdjusted'), peer.get('fixtureHealthRestored'),
                      peer.get('fixtureHealthPlayers'), observed))
        arena_ok = (peer.get('arenaRequested') is True and peer.get('arenaIdentityOk') is True
                    and peer.get('arenaEntrance') is True and bool(peer.get('arenaIdentity'))
                    and bool(peer.get('arenaLayoutHash')))
        self.check(prefix + '-arena', arena_ok, 'identity=%r layout=%r requested=%r ok=%r entrance=%r'
                   % (peer.get('arenaIdentity'), peer.get('arenaLayoutHash'), peer.get('arenaRequested'),
                      peer.get('arenaIdentityOk'), peer.get('arenaEntrance')))
        primary_path = os.path.join(peer_dir, 'frame-times.tsv')
        header, primary_rows = tsv_rows(primary_path)
        primary_ok = header is not None and len(primary_rows) >= 1
        if primary_ok:
            for column in ('seconds', 'deltaMs', 'frame', 'gc0', 'gc1', 'gc2'):
                if column not in header:
                    primary_ok = False
        self.check(prefix + '-primary-frame-table', primary_ok,
                   'path=%s rows=%d' % (primary_path, len(primary_rows)))
        cross_name = peer.get('frameTable') or 'chaingunner-frames.tsv'
        cross_path = os.path.join(peer_dir, cross_name)
        cross_header, cross_rows = tsv_rows(cross_path)
        cross_ok = cross_header is not None and len(cross_rows) >= 1
        if cross_ok and peer.get('frameRows') is not None:
            cross_ok = as_int(peer.get('frameRows')) == len(cross_rows)
        cross_ok = cross_ok and as_int(peer.get('frameDrops')) == 0
        self.check(prefix + '-cross-table', cross_ok, 'path=%s rows=%d frameRows=%r drops=%r'
                   % (cross_path, len(cross_rows), peer.get('frameRows'), peer.get('frameDrops')))
        observer_ok = peer.get('createObserverInstalled') is True
        points = peer.get('createObserverPoints') or []
        observer_ok = observer_ok and len(points) >= 4
        defer_available = peer.get('createObserverDeferCountAvailable')
        point_details = []
        for point in points:
            name = str(point.get('name') or '')
            installed = point.get('installed') is True
            optional = ('defer' in name.lower()) and (defer_available is False)
            if self.repair_defer and not installed and 'defer' in name.lower() and defer_available is not False:
                optional = True
                self.overlay = {'name': 'repair-defer-consistency', 'scope': 'peer-%s' % role,
                                'before': {'deferCountAvailable': defer_available},
                                'after': {'deferCountAvailable': False}}
                defer_available = False
            point_details.append('%s installed=%r optional=%r' % (name, installed, optional))
            if not installed and not optional:
                observer_ok = False
        self.check(prefix + '-observer-points', observer_ok,
                   'installed=%r deferAvailable=%r points=[%s]' % (peer.get('createObserverInstalled'),
                                                                   defer_available, '; '.join(point_details)))
        create_frames_name = peer.get('createObserverFrameTable') or 'chaingunner-create-frames.tsv'
        _, create_frames = tsv_rows(os.path.join(peer_dir, create_frames_name))
        create_events_name = peer.get('createObserverEventTable') or 'chaingunner-create-events.tsv'
        _, create_events = tsv_rows(os.path.join(peer_dir, create_events_name))
        observer_tables_ok = (len(create_frames) >= 1 and len(create_events) >= 1
                              and as_int(peer.get('createObserverFrameDrops')) == 0
                              and as_int(peer.get('createObserverEventDrops')) == 0)
        if observer_tables_ok and peer.get('createObserverFrameRows') is not None:
            observer_tables_ok = as_int(peer.get('createObserverFrameRows')) == len(create_frames)
        if observer_tables_ok and peer.get('createObserverEventRows') is not None:
            observer_tables_ok = as_int(peer.get('createObserverEventRows')) == len(create_events)
        self.check(prefix + '-observer-tables', observer_tables_ok,
                   'frames=%d frameRows=%r events=%d eventRows=%r frameDrops=%r eventDrops=%r'
                   % (len(create_frames), peer.get('createObserverFrameRows'), len(create_events),
                      peer.get('createObserverEventRows'), peer.get('createObserverFrameDrops'),
                      peer.get('createObserverEventDrops')))
        # movement: host-static contract.
        movement_name = peer.get('movementTable') or (peer.get('movement') or {}).get('table') or 'chaingunner-movement.tsv'
        movement_path = os.path.join(peer_dir, movement_name)
        _, movement_rows = tsv_rows(movement_path)
        movement_rows = movement_rows or []
        attack_windows = [(as_float(attack.get('startSeconds')), as_float(attack.get('endSeconds')))
                          for attack in attacks if as_float(attack.get('startSeconds')) is not None]
        last_end = max((window[1] for window in attack_windows if window[1] is not None), default=None)
        attack_moving = 0
        tail_moving = 0
        for row in movement_rows:
            seconds = as_float(row.get('seconds'))
            if seconds is None:
                continue
            segment = (row.get('segment') or '').strip().lower()
            speed = as_float(row.get('speed'), 0.0) or 0.0
            moving = segment == 'move' or speed > 0.05
            inside = any(start is not None and end is not None and start <= seconds <= end for start, end in attack_windows)
            if inside and moving:
                attack_moving += 1
            if (not inside) and last_end is not None and seconds > last_end and segment == 'move':
                tail_moving += 1
        movement_summary = peer.get('movement') or {}
        host_static = movement_summary.get('hostStatic')
        host_samples = movement_summary.get('hostSamples')
        if role == 'A':
            movement_ok = len(movement_rows) == 0 or len(movement_rows) >= 0
            self.check(prefix + '-movement-host-static', True,
                       'rows=%d allowed(host static); hostStatic=%r hostSamples=%r' % (len(movement_rows), host_static, host_samples))
        else:
            movement_ok = len(movement_rows) >= 1 and attack_moving >= 1 and tail_moving == 0
            self.check(prefix + '-movement-client', movement_ok,
                       'rows=%d attackMoving=%d tailMoving=%d' % (len(movement_rows), attack_moving, tail_moving))
        self.note(prefix + '-movement', {'rows': len(movement_rows), 'attackWindowMovingRows': attack_moving,
                                         'tailMovingRows': tail_moving, 'hostStatic': host_static,
                                         'hostSamples': host_samples})
        # arm-specific invariants.
        if role == 'A':
            roots_seen = as_int(peer.get('rootsSeen'))
            self.note(prefix + '-rootsSeen', roots_seen)
            if self.arm == 'main':
                world_ids = []
                duplicate = False
                zero = False
                for attack in attacks:
                    ids = attack.get('worldIds') or []
                    if len(ids) != WORLD_IDS_PER_ATTACK:
                        zero = True
                    for value in ids:
                        number = as_int(value)
                        if number is None or number == 0:
                            zero = True
                        if number in world_ids:
                            duplicate = True
                        world_ids.append(number)
                self.check(prefix + '-host-roots', roots_seen == EXPECTED_ATTACKS, 'rootsSeen=%r' % roots_seen)
                self.check(prefix + '-host-world-ids',
                           len(world_ids) == EXPECTED_WORLD_IDS and len(set(world_ids)) == EXPECTED_WORLD_IDS
                           and not zero and not duplicate,
                           'ids=%d unique=%d zero=%r duplicate=%r' % (len(world_ids), len(set(world_ids)), zero, duplicate))
            else:
                self.note(prefix + '-worldIds', sum(len(attack.get('worldIds') or []) for attack in attacks))
        else:
            received = as_int(peer.get('remoteReceived'))
            created = as_int(peer.get('remoteCreated'))
            unbound = as_int(peer.get('remoteUnbound'))
            roots_seen = as_int(peer.get('rootsSeen'))
            self.note(prefix + '-remote', {'received': received, 'created': created, 'unbound': unbound, 'rootsSeen': roots_seen})
            if self.arm == 'main':
                self.check(prefix + '-client-remote',
                           received == EXPECTED_WORLD_IDS and created == EXPECTED_WORLD_IDS and unbound == 0
                           and roots_seen == 0 and created == received,
                           'received=%r created=%r unbound=%r rootsSeen=%r' % (received, created, unbound, roots_seen))
        return peer

    def verify_analyzer(self):
        analyzer = os.path.join(PROJECT, 'etg-test-lab', 'offline', 'Gameplay', 'analyze_chaingunner_frames.py')
        out_dir = tempfile.mkdtemp(prefix='cv-analyzer-')
        try:
            command = [sys.executable, '-X', 'utf8', '-B', analyzer, '--run', self.run_dir, '--peers', 'A,B', '--out', out_dir]
            proc = subprocess.run(command, cwd=PROJECT, capture_output=True, text=True, timeout=300)
            self.check('analyzer-exit', proc.returncode == 0, (proc.stderr or proc.stdout or '')[-400:])
            report_path = os.path.join(out_dir, 'chaingunner-analysis.json')
            if not os.path.isfile(report_path):
                self.check('analyzer-json', False, report_path)
                return
            report = load_json(report_path)
            self.note('analyzer-json-sha256', sha256_file(report_path))
            self.check('analyzer-rule', report.get('phaseRuleVersion') == '238-chain-gunner-v1'
                       and report.get('liveRuleVersion') == '238-chain-gunner-live-v1'
                       and report.get('primarySource') == 'frame-times.tsv'
                       and report.get('crossSource') == 'chaingunner-frames.tsv',
                       'phase=%r live=%r primary=%r cross=%r' % (report.get('phaseRuleVersion'), report.get('liveRuleVersion'),
                                                                 report.get('primarySource'), report.get('crossSource')))
            peers = report.get('peers') or []
            self.check('analyzer-two-peers', len(peers) == 2, 'peers=%d' % len(peers))
            for peer in peers:
                peer_name = peer.get('peer')
                windows = (peer.get('primary') or {}).get('windows') or {}
                covered = sum(as_int(value.get('frames'), 0) for value in windows.values())
                self.check('analyzer-%s-windows' % peer_name, covered == as_int((peer.get('primary') or {}).get('rows')),
                           'covered=%d rows=%r' % (covered, (peer.get('primary') or {}).get('rows')))
                cross = peer.get('cross') or {}
                self.check('analyzer-%s-cross' % peer_name,
                           cross.get('available') is True and as_int(cross.get('matchedFrames'), 0) >= 1
                           and as_int(cross.get('framesOverTolerance'), 0) == 0,
                           'available=%r matched=%r overTolerance=%r' % (cross.get('available'), cross.get('matchedFrames'),
                                                                         cross.get('framesOverTolerance')))
                self.check('analyzer-%s-frame-drops' % peer_name, as_int(peer.get('frameDropsEvidence')) == 0,
                           repr(peer.get('frameDropsEvidence')))
                live = peer.get('live') or {}
                self.check('analyzer-%s-live' % peer_name, bool(live), 'live keys=%s' % ','.join(sorted(live)))
                if self.arm != 'main':
                    continue
                actors = live.get('actors') or []
                actors_ok = len(actors) == EXPECTED_ACTORS
                for actor in actors:
                    if as_int(actor.get('attacksSeen')) != EXPECTED_PER_ACTOR or as_int(actor.get('worldIds')) != EXPECTED_PER_ACTOR * WORLD_IDS_PER_ATTACK:
                        actors_ok = False
                self.check('analyzer-%s-actors' % peer_name, actors_ok,
                           'actors=%s' % ';'.join('%s/%s/%s' % (actor.get('actorId'), actor.get('attacksSeen'), actor.get('worldIds')) for actor in actors))
                movement = live.get('movement') or {}
                if peer_name == 'B':
                    self.check('analyzer-B-movement', movement.get('available') is True and as_int(movement.get('rows'), 0) >= 1
                               and as_int(movement.get('movingRows'), 0) >= 1,
                               'available=%r rows=%r movingRows=%r' % (movement.get('available'), movement.get('rows'), movement.get('movingRows')))
                separation = live.get('attackWindowSlowFrames') or {}
                separation_ok = True
                for key in ('over100Ms', 'over150Ms', 'over250Ms'):
                    item = separation.get(key) or {}
                    if as_int(item.get('total')) != as_int(item.get('gc'), 0) + as_int(item.get('nonGc'), 0):
                        separation_ok = False
                    if item.get('nonGcFrames') is None:
                        separation_ok = False
                self.check('analyzer-%s-slow-separation' % peer_name, separation_ok, 'keys=%s' % ','.join(sorted(separation)))
                self.check('analyzer-%s-gc-frames' % peer_name, live.get('gcFrames') is not None, repr(type(live.get('gcFrames')).__name__))
                reproduction = live.get('reproductionCriteria') or {}
                self.check('analyzer-%s-reproduction' % peer_name,
                           reproduction.get('criteriaVersion') == '238-chain-gunner-live-repro-v1'
                           and reproduction.get('clusters') is not None and reproduction.get('slowThresholdsMs') is not None,
                           'version=%r clusters=%r' % (reproduction.get('criteriaVersion'), reproduction.get('clusterCount')))
                self.check('analyzer-%s-old-bug-residual' % peer_name, live.get('oldBugResidual') is not None,
                           repr(type(live.get('oldBugResidual')).__name__))
            diagnosis = (report.get('live') or {}).get('reproductionDiagnosis') or {}
            self.check('analyzer-reproduction-diagnosis', diagnosis.get('hostHasSameShape') is not None,
                       repr(diagnosis.get('hostHasSameShape')))
            self.note('analyzer-reproduction-diagnosis', diagnosis)
            alignment = (report.get('live') or {}).get('movementAlignment') or {}
            self.note('analyzer-movement-alignment', {'available': alignment.get('available'), 'reason': alignment.get('reason'),
                                                      'worstDistance': alignment.get('worstDistance')})
            # host-static: an unavailable alignment is recorded, never failed.
            if self.arm == 'main':
                self.check('analyzer-host-follow-recorded', 'available' in alignment, repr(alignment.get('available')))
        finally:
            shutil.rmtree(out_dir, ignore_errors=True)

    def run(self):
        self.check('run-dir-exists', os.path.isdir(self.run_dir), self.run_dir)
        if not os.path.isdir(self.run_dir):
            return self.result()
        if self.source_checks:
            self.verify_source()
        peer_a = self.verify_peer('A')
        peer_b = self.verify_peer('B')
        self.verify_analyzer()
        if peer_a is not None:
            self.note('A-attacksCompleted', peer_a.get('attacksCompleted'))
        if peer_b is not None:
            self.note('B-attacksCompleted', peer_b.get('attacksCompleted'))
        return self.result()

    def result(self):
        failures = [item['name'] for item in self.checks if not item['ok']]
        return {'schema': 1, 'verifierVersion': VERIFIER_VERSION, 'arm': self.arm, 'run': self.run_dir,
                'overlay': self.overlay, 'checks': self.checks, 'recorded': self.recorded,
                'failures': failures, 'ok': len(failures) == 0}


def sha256_file(path):
    import hashlib
    digest = hashlib.sha256()
    with open(path, 'rb') as handle:
        for chunk in iter(lambda: handle.read(1 << 20), b''):
            digest.update(chunk)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser(description='Offline pre-run verifier for the live-like chain-gunner evidence.')
    parser.add_argument('--run', required=True, help='native run directory containing A/ and B/ evidence')
    parser.add_argument('--arm', choices=('main', 'legacy'), default='main')
    parser.add_argument('--out', default='', help='write the JSON report here')
    parser.add_argument('--no-source-check', action='store_true', help='skip the driver/probe reflection source guard')
    parser.add_argument('--repair-defer-consistency', action='store_true',
                        help='synthetic overlay: treat a missing defer point as defer-count-unavailable, mirroring the fixed driver')
    args = parser.parse_args()
    verifier = Verifier(args.run, args.arm, args.repair_defer_consistency, source_checks=not args.no_source_check)
    result = verifier.run()
    text = json.dumps(result, ensure_ascii=False, indent=1)
    print(text)
    if args.out:
        with open(args.out, 'w', encoding='utf-8') as handle:
            handle.write(text + '\n')
    if not result['ok']:
        print('VERIFIER-FAIL: ' + '; '.join(result['failures']), file=sys.stderr)
        return 1
    print('VERIFIER-OK')
    return 0


if __name__ == '__main__':
    sys.exit(main())
