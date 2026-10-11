"""Recheck recorded native progression and isolation; no gameplay or save writes."""
import argparse
from bisect import bisect_right
from configparser import ConfigParser
import csv
import json
import math
from pathlib import Path
import re

from analyze_latency_capture import distribution
from audit_game_isolation import audit as audit_isolation
from audit_run_controls import audit as audit_controls, validate_values as control_values
from verify_pair_results import file_hash, read_json, require
from verify_policy_game_relay import verify as verify_policy


def validate_progression(proof, log, role):
    for key in ('passed', 'fullRun', 'nativeVictory', 'endingEntered', 'nativeGunVerified'):
        require(proof.get(key) is True, 'incomplete native progression: ' + key)
    require(proof.get('godMode') is False, 'invulnerability mode is not native combat')
    for key, value in (('floors', 5), ('bossRooms', 5), ('nativeTransitions', 4),
                       ('fixtureWarps', 0), ('directFloorLoads', 0),
                       ('enhancementApplications', 1), ('testGunId', 338)):
        require(type(proof.get(key)) is int and proof[key] == value,
                'invalid progression counter: ' + key)
    for key in ('shots', 'contacts', 'clearedCombatRooms'):
        require(type(proof.get(key)) is int and proof[key] > 0, 'missing combat activity: ' + key)
    require(type(proof.get('moved')) in (int, float) and math.isfinite(proof['moved'])
            and proof['moved'] > 5, 'missing native movement')
    if role == 'A':
        for key in ('enemyShots', 'nativeDeaths'):
            require(type(proof.get(key)) is int and proof[key] > 0, 'missing host combat: ' + key)
    floors = re.findall(r'^\d+\.\d+ READY native floor (\d+)$', log, re.M)
    require(floors == ['1', '2', '3', '4', '5'], 'missing, duplicate, or reordered floor readiness')
    transitions = re.findall(r'^\d+\.\d+ READY COMBAT native elevator actually changes floor$', log, re.M)
    bosses = re.findall(r'^\d+\.\d+ CHECK True COMBAT live native boss observed before clear$', log, re.M)
    require(len(transitions) == 4 and len(bosses) == 5, 'native elevator/boss log count mismatch')
    progression = re.findall(r'^\d+\.\d+ (READY native floor \d+'
                             r'|READY COMBAT native elevator actually changes floor'
                             r'|CHECK True COMBAT live native boss observed before clear)$', log, re.M)
    expected = []
    for floor in range(1, 6):
        expected.extend((f'READY native floor {floor}', 'CHECK True COMBAT live native boss observed before clear'))
        if floor < 5:
            expected.append('READY COMBAT native elevator actually changes floor')
    require(progression == expected, 'native floor, boss, and elevator sequence mismatch')
    outcomes = re.findall(r'^\d+\.\d+ FULLRUN native result isDeath=(True|False) isVictory=(True|False)$', log, re.M)
    require(outcomes == [('False', 'True')], 'missing, duplicate, or non-victory native settlement')
    ending_positions = []
    for stage in ('FULLRUN native Dragun death bridge', 'FULLRUN native ending scene',
                  'FULLRUN native clockhair', 'FULLRUN native victory summary', 'fullrun-victory'):
        matches = list(re.finditer(r'^\d+\.\d+ READY ' + re.escape(stage) + '$', log, re.M))
        require(len(matches) == 1,
                'missing or repeated native ending stage: ' + stage)
        ending_positions.append(matches[0].start())
    victory_position = re.search(r'^\d+\.\d+ FULLRUN native result isDeath=False isVictory=True$', log, re.M).start()
    last_boss = list(re.finditer(r'^\d+\.\d+ CHECK True COMBAT live native boss observed before clear$', log, re.M))[-1].start()
    ordered = [last_boss] + ending_positions[:3] + [victory_position] + ending_positions[3:]
    require(all(a < b for a, b in zip(ordered, ordered[1:])), 'native ending sequence mismatch')
    require(len(re.findall(r'^\d+\.\d+ FULLRUN enhanced health=100 gun=338 ', log, re.M)) == 1,
            'missing or repeated initial enhancement')
    return dict(floors=5, bossRooms=5, nativeTransitions=4, nativeVictoryCallbacks=1,
                shots=proof['shots'], contacts=proof['contacts'], moved=proof['moved'])


def combat_frame_summary(combat, frames):
    """Use only frame intervals enclosed by adjacent, same-room active-fight samples."""
    times, previous, seen = [], -1, set()
    for row in combat:
        second = float(row['seconds'])
        require(math.isfinite(second) and second > previous, 'invalid combat clock')
        require(int(row['floor']) in range(1, 6) and int(row['enemies']) >= 0, 'invalid combat scope')
        require(row['phase'] in ('walk', 'fight', 'walk-to-roll', 'cross-pit', 'board-elevator', 'ending-exit'),
                'unknown combat phase')
        seen.add(int(row['floor']))
        times.append(second)
        previous = second
    require(seen == {1, 2, 3, 4, 5}, 'combat trace missing a floor')
    values, outside, previous = [], 0, -1
    for row in frames:
        second, delta = float(row['seconds']), float(row['deltaMs'])
        require(math.isfinite(second) and math.isfinite(delta) and second >= previous and delta >= 0,
                'invalid frame timing')
        require(row['loading'] in ('True', 'False'), 'invalid loading flag')
        previous = second
        right = bisect_right(times, second)
        if row['loading'] == 'True' or right == 0 or right == len(times):
            outside += 1
            continue
        a, b = combat[right - 1], combat[right]
        enclosed = second - delta / 1000 >= times[right - 1]
        same_room = (a['floor'], a['room'], a['phase']) == (b['floor'], b['room'], b['phase'])
        if (enclosed and same_room and a['phase'] == 'fight' and int(a['enemies']) > 0
                and int(b['enemies']) > 0 and times[right] - times[right - 1] <= .75):
            values.append(delta)
        else:
            outside += 1
    require(bool(values), 'no bounded active-combat frame windows')
    return dict(activeFightBracketMs=distribution(values), excludedFrames=outside,
                method='Frame interval enclosed by <=750ms adjacent same-room fight samples, both enemies>0; '
                       'loading excluded. Sampled combat attribution, not exact per-frame enemy state.')


def table(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        return list(csv.DictReader(stream, delimiter='\t'))


def verify_fixture_inputs(game):
    manifest = read_json(game / 'source-hashes.json')
    required = {'run_real_play_probe.ps1', 'RealPlayProbe.cs', 'RealPlayCombat.cs', 'RealPlayFullRun.cs',
                'ProbeSaveIsolationPatcher.cs', 'ProbePlatformIsolationPatcher.cs'}
    require(isinstance(manifest, dict) and required.issubset(manifest), 'incomplete frozen fixture manifest')
    inputs = (game / 'inputs').resolve()
    require({path.name for path in inputs.iterdir()} == set(manifest), 'frozen fixture file set mismatch')
    for name, digest in manifest.items():
        path = (inputs / name).resolve()
        require(path.parent == inputs and path.is_file(), 'invalid frozen fixture path')
        require(isinstance(digest, str) and file_hash(path).upper() == digest,
                'frozen fixture hash mismatch: ' + name)
    return manifest


def verify_runtime_config(text, record):
    require(record.get('generationScheduler') in ('bounded', 'legacy')
            and record.get('remotePoseClock') in ('source', 'arrival'), 'unknown runtime mode')
    config = ConfigParser(interpolation=None)
    config.read_string(text)
    for key, enabled in (('BoundedGenerationBroadcast', record['generationScheduler'] == 'bounded'),
                         ('RemotePlayerArrivalExtrapolation', record['remotePoseClock'] == 'arrival')):
        require(config.get('Network', key, fallback='').lower() == ('true' if enabled else 'false'),
                'runtime configuration mismatch: ' + key)


def analyze(relay):
    report = read_json(relay / 'relay-run.json')
    require(report.get('status') == 'PASS'
            and all(report.get(key) is True for key in (
                'samePhysicalPc', 'productPolicyDeliveryVerified', 'fullRunProgressionVerified',
                'realGameOverSteamVerified', 'platformIsolationVerified')),
            'successful same-PC policy-preserving full run required')
    game = Path(report['gameEvidence'])
    record = read_json(game / 'result.json')
    require(record == report['gameResult'], 'game result changed after relay audit')
    require(record.get('status') == 'PASS' and record.get('failure') == ''
            and record.get('fullRun') is True and record.get('response') is False
            and record.get('combat') is False and record.get('round2') is False
            and record.get('differentCharacters') is True and record.get('launched') == 2
            and record.get('roles') == ['A', 'B'] and record.get('floorCount') == 5
            and Path(record['relayRoot']).resolve() == relay.resolve(), 'wrong full-run scope')
    require(record.get('faultCheckCompleted') is True and record.get('faultCheckError') == '',
            'incomplete process fault audit')
    fixture_hashes = verify_fixture_inputs(game)
    controls = audit_controls(game, record, report)
    require(controls == report.get('runControls'), 'run control evidence changed after relay audit')
    combat_response = record.get('combatResponse', False)
    require(type(combat_response) is bool
            and report.get('combatResponseObservationVerified', False) is combat_response,
            'combat response mode or verification mismatch')
    if combat_response:
        require('RealPlayCombatResponse.cs' in fixture_hashes, 'missing frozen combat response source')
    endpoints = [read_json(relay / role / 'result.json') for role in ('A', 'B')]
    require(endpoints == report['endpoints'], 'endpoint result changed after relay audit')
    for endpoint, role in zip(endpoints, ('host', 'join')):
        require(endpoint.get('role') == role and endpoint.get('status') == 'PASS'
                and endpoint.get('cleanupOk') is True and endpoint.get('identityMatched') is True
                and endpoint.get('runtimeAppId') == 480, 'endpoint cleanup or identity gate missing')
    worker = read_json(relay / 'worker-result.json')
    require(worker.get('status') == 'EXITED_OK' and worker.get('exitCode') == 0, 'guest worker did not exit')
    policy = verify_policy(relay, endpoints)
    require(policy == report['policyCaptureAudit'], 'policy capture changed after relay audit')
    roles, hashes = {}, {}
    graphics_identity = {}
    for role in ('A', 'B'):
        folder = game / role
        require((folder / 'done.txt').read_text().strip() == 'PASS isolated real play', 'game did not finish')
        require(file_hash(folder / 'BepInEx/plugins/EtgMultiplayerMod.dll').upper() == record['productHash'],
                'runtime product hash mismatch')
        config = folder / 'BepInEx/config/com.local.etg.multiplayer.cfg'
        verify_runtime_config(config.read_text(encoding='utf-8-sig'), record)
        hashes[role + '/config'] = file_hash(config)
        guard = read_json(folder / 'relay-guard.json')
        require(guard.get('role') == role and guard.get('gateVerified') is True
                and guard.get('violations') == 0 and guard.get('sentAttempts', 0) > 0
                and guard.get('received', 0) > 0, 'missing relay no-bypass evidence')
        roles[role] = validate_progression(read_json(folder / 'combat-result.json'),
                                          (folder / 'realplay.log').read_text(encoding='utf-8-sig'), role)
        roles[role]['frames'] = combat_frame_summary(table(folder / 'combat.tsv'), table(folder / 'frame-times.tsv'))
        from audit_native_graphics import audit as audit_graphics
        graphics = audit_graphics(folder, record['graphicsThreading'])
        require(graphics == report.get('graphics', {}).get(role), 'graphics evidence changed after relay audit')
        roles[role]['graphics'] = graphics
        graphics_identity[role] = graphics['runtime']
        from audit_desktop_capture import audit as audit_capture
        require(record.get('screenshotCapture') == report.get('screenshotCapture'), 'capture mode mismatch')
        captures = audit_capture(folder, record['screenshotCapture'])
        require(captures == report.get('captures', {}).get(role), 'capture evidence changed after relay audit')
        roles[role]['captures'] = captures
        if combat_response:
            from analyze_combat_response import analyze_runtime
            observed = analyze_runtime(folder, role)
            require(observed == report.get('combatResponse', {}).get(role), 'combat response evidence changed')
            roles[role]['combatResponse'] = observed
        for name in ('combat-result.json', 'combat.tsv', 'realplay.log', 'frame-times.tsv',
                     'relay-guard.json', 'done.txt'):
            hashes[role + '/' + name] = file_hash(folder / name)
        for floor in range(1, 6):
            for kind in ('floor', 'generated-objects', 'objects'):
                path = game / f'{role}-{kind}{floor}.tsv'
                require(path.read_bytes() == (game / f'A-{kind}{floor}.tsv').read_bytes(),
                        'cross-peer native floor evidence differs')
                hashes[path.name] = file_hash(path)
    return dict(schema=1, scope='Recorded isolated Steam480 same-PC two-account native five-floor run.',
                relay=str(relay), game=str(game), productHash=record['productHash'],
                remotePoseClock=record['remotePoseClock'], generationScheduler=record['generationScheduler'],
                seed=record['seed'], combatResponse=combat_response,
                **control_values(record), graphicsIdentity=graphics_identity, runControls=controls,
                roles=roles, policy=policy, isolation=audit_isolation(game, record),
                fixtureHashes=fixture_hashes, evidenceHashes=hashes,
                limitations=['A single native victory callback per role is observed; this does not prove '
                             'exactly-once semantics for every game event.',
                             'Save/process cleanup is the recorded runner PASS, not independent historical memory attestation.',
                             'General combat driver uses forced actions; its frame times are not input latency. '
                             'Only optional, separately audited combatResponse binding blocks measure native input response.',
                             'No WAN, four-account, retail AppID311690, or hardware-to-photon claim.'])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('relay', type=Path)
    parser.add_argument('--out', required=True, type=Path)
    args = parser.parse_args()
    result = analyze(args.relay.resolve())
    with args.out.open('x', encoding='utf-8') as stream:
        json.dump(result, stream, indent=2)
    print('FULLRUN_ANALYSIS', args.out)
