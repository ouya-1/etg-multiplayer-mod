"""Opt-in same-PC game traffic relay through two real AppID 480 Steam identities."""
import argparse
import hashlib
import json
from pathlib import Path, PureWindowsPath
import shutil
import socket
import struct
import subprocess
import time
import uuid
from datetime import datetime
from run_sandbox_pair import cli
from run_guest_pair import local_steam
from verify_pair_results import read_json, require, file_hash, RUNTIME_HASH
from verify_policy_game_relay import verify as verify_policy_capture
from audit_run_controls import audit as audit_controls, runner_arguments as control_arguments, validate_values

PROJECT = Path(__file__).resolve().parents[3]
MAX_FILE = 256 * 1024 * 1024
HOST_PWSH = Path(r'C:\Program Files\WindowsApps\Microsoft.PowerShell_7.6.6.0_x64__8wekyb3d8bbwe\pwsh.exe')
VERSION_CHECK = 'if ($PSVersionTable.PSVersion.Major -lt 7) { exit 1 }; exit 0'


def save(path, value):
    with Path(path).open('x', encoding='utf-8') as f:
        json.dump(value, f, indent=2)


def endpoint_configs(host_id, guest_id, run_id, out, timeout, preserve_policy):
    common = dict(runId=run_id, timeout=timeout, virtualPort=27849, preservePolicy=preserve_policy)
    return (
        dict(common, role='host', localId=host_id, remoteId=guest_id, ipc=str(out / 'A')),
        dict(common, role='join', localId=guest_id, remoteId=host_id,
             ipc='C:\\EtgmOutput\\' + out.name + '\\B'),
    )


def guest_command(pwsh, *arguments):
    require(PureWindowsPath(pwsh).name.lower() == 'pwsh.exe' and not any(c in pwsh for c in '"\r\n'),
            'guest PowerShell must be pwsh.exe; no Windows PowerShell fallback')
    return subprocess.list2cmdline([pwsh, '-NoProfile', *arguments])


class LocalBridge:
    """One predeclared loopback game endpoint; no route to the other game exists here."""
    def __init__(self, path, index):
        self.path = path
        self.game = ('127.0.0.1', 18177 + index)
        self.sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 4 * 1024 * 1024)
        self.sock.bind(('127.0.0.1', 19177 + index))
        self.sock.setblocking(False)
        self.input = (path / 'input.frames').open('xb', buffering=0)
        self.output = None
        self.sent = self.received = self.connection_resets = 0
        self.sent_hash = hashlib.sha256()
        self.received_hash = hashlib.sha256()

    def tick(self):
        for _ in range(512):
            try:
                data, source = self.sock.recvfrom(65535)
            except BlockingIOError:
                break
            except ConnectionResetError:
                self.connection_resets += 1
                continue
            require(source == self.game, 'unexpected UDP source; possible bypass or port collision')
            require(0 < len(data) <= 65507 and self.input.tell() + len(data) + 4 <= MAX_FILE, 'IPC input cap')
            self.input.write(struct.pack('<i', len(data)) + data)
            self.sent += 1
            self.sent_hash.update(data)
        if self.output is None and (self.path / 'output.frames').exists():
            self.output = (self.path / 'output.frames').open('rb', buffering=0)
        if self.output is None:
            return
        for _ in range(512):
            pos = self.output.tell()
            size = self.output.read(4)
            if len(size) < 4:
                self.output.seek(pos)
                break
            count, = struct.unpack('<i', size)
            require(0 < count <= 65507 and pos + count + 4 <= MAX_FILE, 'invalid IPC output frame')
            data = self.output.read(count)
            if len(data) != count:
                self.output.seek(pos)
                break
            self.sock.sendto(data, self.game)
            self.received += 1
            self.received_hash.update(data)

    def close(self):
        self.input.close()
        if self.output:
            self.output.close()
        self.sock.close()


def comparison_arguments(generation_scheduler, seed, remote_pose_clock=None):
    require(generation_scheduler in ('bounded', 'legacy'), 'invalid generation scheduler')
    require(type(seed) is int and 1 <= seed <= 2147483647, 'invalid comparison seed')
    args = ['-GenerationScheduler', generation_scheduler, '-Seed', str(seed)]
    if remote_pose_clock is not None:
        require(remote_pose_clock in ('source', 'arrival'), 'invalid remote pose clock')
        args += ['-RemotePoseClock', remote_pose_clock]
    return args


def run(root, sandbox_id, package, live=False, game=False, combat=False, preserve_policy=False, guest_pwsh='pwsh.exe',
        generation_scheduler='bounded', seed=892748981, response=False, full_run=False, remote_pose_clock='source',
        combat_response=False, graphics_threading='default', screenshot_capture='unity',
        graphics_backend='native', camera_view='native', perf_counters=False):
    if game:
        # Block the OUTER request before filesystem, Steam, Sandbox or sockets.
        # The inner runner's refusal is too late after starting the relay.
        # No flag or claimed isolation receipt can bypass this safety boundary.
        raise RuntimeError('NATIVE_STORAGE_ISOLATION_UNVERIFIED: native Analytics still uses the formal persistent directory; gameplay and startup probes remain blocked.')
    comparison = comparison_arguments(generation_scheduler, seed, remote_pose_clock)
    run_controls = validate_values(dict(graphicsThreading=graphics_threading, graphicsBackend=graphics_backend,
                                        cameraView=camera_view, perfCounters=perf_counters,
                                        screenshotCapture=screenshot_capture))
    comparison += control_arguments(run_controls)
    root, package = Path(root).resolve(), Path(package).resolve()
    require(PROJECT / 'build' / 'next-round' in root.parents, 'sandbox root outside evidence tree')
    require(root.joinpath('input', 'sandbox-marker.txt').read_text().strip() == root.name, 'wrong sandbox marker')
    prep = read_json(root / 'preparation.json')
    require(prep.get('readOnlyInput') == str(root / 'input') and prep.get('writableOutput') == str(root / 'output'),
            'sandbox mapping differs from prepared root')
    require(file_hash(root / 'input' / 'Sandbox480Status.ps1') == file_hash(Path(__file__).parent / 'Sandbox480Status.ps1'),
            'mapped readiness script differs from reviewed source')
    uuid.UUID(sandbox_id)
    names = ['SteamGameRelay.exe', 'steam_api64.dll', 'steam_appid.txt', 'etgm_steamnet_bridge.dll', 'etgm_steamnet_bridge.dll.build.txt']
    hashes = read_json(package / 'package.json')
    require(set(hashes) == set(names), 'wrong relay package')
    for name in names:
        require(file_hash(package / name) == hashes[name], 'package mismatch: ' + name)
    require(hashes['steam_api64.dll'] == RUNTIME_HASH and (package / 'steam_appid.txt').read_text().strip() == '480', 'wrong runtime/AppID')
    require(not game or live, '--game requires --live')
    require(not combat or game, '--combat requires --game')
    require(not response or (game and not combat), '--response requires non-combat --game')
    require(not full_run or (game and not combat and not response),
            '--full-run requires --game without --combat/--response')
    require(not combat_response or full_run, '--combat-response requires --full-run')
    if response:
        comparison.append('-Response')
    if combat_response:
        comparison.append('-CombatResponse')
    require(not preserve_policy or game, '--preserve-policy requires --game')
    if not live:
        print('RELAY_PREFLIGHT package verified; no Steam initialization or game launch')
        return 0
    environments = cli(['list'])['WindowsSandboxEnvironments']
    require(any(e['Id'] == sandbox_id for e in environments), 'sandbox not running')
    require(HOST_PWSH.is_file(), 'verified host PowerShell 7 runtime missing')
    version = subprocess.run([str(HOST_PWSH), '-NoProfile', '-Command', VERSION_CHECK], capture_output=True)
    require(version.returncode == 0, 'host PowerShell 7 version check failed')
    version = cli(['exec', '--id', sandbox_id, '--run-as', 'ExistingLogin', '--command',
                   guest_command(guest_pwsh, '-Command', VERSION_CHECK)])
    require(version.get('ExitCode') == 0, 'guest PowerShell 7 unavailable; supply --guest-pwsh, never fall back to 5.1')
    result = cli(['exec', '--id', sandbox_id, '--run-as', 'ExistingLogin', '--command',
                  guest_command(guest_pwsh, '-ExecutionPolicy', 'Bypass', '-File', r'C:\EtgmInput\Sandbox480Status.ps1')])
    require(result.get('ExitCode') == 0, 'readiness command failed')
    ready = read_json(root / 'output' / 'steam-readiness.json')
    require(ready.get('sandboxMarker') == root.name and ready.get('status') == 'READY_FOR_PAIR', 'guest not ready')
    host = local_steam()
    require(host['runningAppIds'] == [] and host['expectedSteamId'] != ready['expectedSteamId'], 'host busy or same account')
    run_name = 'relay-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f')
    run_id = str(uuid.uuid4())
    src = root / 'input' / run_name
    out = root / 'output' / run_name
    src.mkdir()
    out.mkdir()
    shutil.copytree(package, src / 'package')
    for name in ['SandboxGameRelay.ps1', 'run_game_relay.py', 'verify_policy_game_relay.py',
                 'inspect_game_relay_frames.py', 'audit_run_controls.py']:
        shutil.copyfile(Path(__file__).parent / name, src / name)
    save(out / 'relay-owned.json', {'runId': run_id, 'packageHashes': hashes, 'game': game})
    for role in ['A', 'B']:
        (out / role).mkdir()
    host_cfg, guest_cfg = endpoint_configs(host['expectedSteamId'], ready['expectedSteamId'], run_id,
                                         out, 1800 if full_run else 1500 if combat else 540 if game else 100, preserve_policy)
    save(src / 'host.json', host_cfg)
    save(src / 'join.json', guest_cfg)
    bridges, processes, streams, samples = [], [], [], []
    report = {'status': 'STARTED', 'runId': run_id, 'samePhysicalPc': True, 'gameRequested': game, 'preservePolicy': preserve_policy, 'gameMode': 'full-run' if full_run else 'combat' if combat else 'r2', 'combatProgressionVerified': False,
              'gameNativeSnsVerified': False, 'productVerified': False, 'realGameOverSteamVerified': False,
              'delivery': 'four-lane product policy game transport' if preserve_policy else 'single-lane reliable tunnel',
              'packageHashes': hashes}
    report.update(run_controls)
    game_proc = None
    endpoint_results = {}
    result_read_retries = 0
    try:
        for index, role in enumerate(['A', 'B']):
            bridges.append(LocalBridge(out / role, index))
        for index in range(2):
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.bind(('127.0.0.1', 18177 + index))
            s.setblocking(False)
            samples.append(s)
        for name in ['host-stdout.txt', 'host-stderr.txt', 'guest-cli-stdout.txt', 'guest-cli-stderr.txt']:
            streams.append((out / name).open('xb'))
        host_proc = subprocess.Popen([str(src / 'package' / 'SteamGameRelay.exe'), str(src / 'host.json')],
            cwd=str(src / 'package'), stdout=streams[0], stderr=streams[1])
        processes.append(host_proc)
        command = guest_command(guest_pwsh, '-ExecutionPolicy', 'Bypass', '-File',
                                f'C:/EtgmInput/{run_name}/SandboxGameRelay.ps1', '-RunName', run_name)
        guest_proc = subprocess.Popen(['wsb.exe', 'exec', '--id', sandbox_id, '--run-as', 'ExistingLogin', '--command', command, '--raw'],
            stdout=streams[2], stderr=streams[3])
        processes.append(guest_proc)

        def pump():
            nonlocal result_read_retries
            for bridge in bridges:
                bridge.tick()
            for role in ['A', 'B']:
                if role in endpoint_results:
                    continue
                try:
                    endpoint_results[role] = read_json(out / role / 'result.json')
                except FileNotFoundError:
                    continue
                except PermissionError:
                    # The mapped guest can briefly expose the renamed file before it is readable.
                    # The enclosing wait still has its normal deadline; malformed JSON is never retried.
                    result_read_retries += 1
                    continue
                require(endpoint_results[role]['status'] == 'PASS', 'relay failed: ' + role)

        def wait(predicate, seconds=30):
            until = time.monotonic() + seconds
            while not predicate():
                pump()
                require(time.monotonic() < until, 'relay wait timeout')
                time.sleep(.002)
            pump()

        wait(lambda: all((out / r / 'ready').exists() for r in ['A', 'B']), 45)
        for role in ['A', 'B']:
            require((out / role / 'policy-ledger.tsv').exists() is preserve_policy,
                    'relay policy mode mismatch before game launch: ' + role)
        for size in [1, 1199, 1200, 4096, 65507]:
            payloads = [bytes((i + k * 31) % 256 for i in range(size)) for k in range(2)]
            for k in range(2):
                samples[k].sendto(payloads[k], ('127.0.0.1', 19177 + k))
            landed = [None, None]

            def received():
                for k in range(2):
                    if landed[k] is None:
                        try:
                            landed[k] = samples[k].recvfrom(65535)
                        except BlockingIOError:
                            pass
                return all(x is not None for x in landed)

            wait(received)
            for k in range(2):
                require(landed[k] == (payloads[1-k], ('127.0.0.1', 19177+k)), 'cross-Steam payload/source mismatch')
        report['payloadSizesVerified'] = [1, 1199, 1200, 4096, 65507]
        for r in ['A', 'B']:
            (out / r / 'pause').touch(exist_ok=False)
        wait(lambda: all((out / r / 'paused').exists() for r in ['A', 'B']))
        for k in range(2):
            samples[k].sendto(b'NEGATIVE-CONTROL', ('127.0.0.1', 19177+k))
        until = time.monotonic() + 1.2
        while time.monotonic() < until:
            pump()
            for s in samples:
                try:
                    s.recvfrom(65535)
                    raise RuntimeError('payload bypassed Steam relay gate')
                except BlockingIOError:
                    pass
            time.sleep(.002)
        for r in ['A', 'B']:
            (out / r / 'pause').unlink()
        wait(lambda: all(not (out / r / 'paused').exists() for r in ['A', 'B']))
        report['preflightGateBlocked'] = True
        for s in samples:
            s.close()
        samples.clear()
        if game:
            game_stdout = (out / 'game-runner.txt').open('xb')
            streams.append(game_stdout)
            game_proc = subprocess.Popen([str(HOST_PWSH), '-NoProfile', '-File', str(PROJECT / 'etg-test-lab' / 'probes' / 'run_real_play_probe.ps1'),
                '-LaunchGame', '-RoleCount', '2', '-FloorCount', '5' if full_run else '2', '-DifferentCharacters',
                '-FullRun' if full_run else '-Combat' if combat else '-Round2',
                '-TimeoutSeconds', '1500' if full_run else '1200' if combat else '360', '-RelayRoot', str(out)] + comparison, stdout=game_stdout, stderr=subprocess.STDOUT)
            wait(lambda: game_proc.poll() is not None, 1620 if full_run else 1320 if combat else 480)
            report['gameExitCode'] = game_proc.returncode
            game_stdout.flush()
            text = (out / 'game-runner.txt').read_text(encoding='utf-8-sig', errors='replace')
            paths = [line[4:].strip() for line in text.splitlines() if line.startswith('RUN ')]
            require(len(paths) == 1, 'missing game evidence root')
            report['gameEvidence'] = paths[0]
            result = read_json(Path(paths[0]) / 'result.json')
            report['gameResult'] = result
            report['generationScheduler'] = generation_scheduler
            report['remotePoseClock'] = remote_pose_clock
            report['seed'] = seed
            require(result.get('generationScheduler') == generation_scheduler and result.get('seed') == seed,
                    'game comparison configuration mismatch')
            require(result.get('remotePoseClock') == remote_pose_clock, 'game remote pose clock mismatch')
            require(game_proc.returncode == 0, 'real game runner failed; inspect game-runner.txt')
            require(result['status'] == 'PASS' and result.get('relayRoot') == str(out), 'game result missing relay scope')
            report['runControls'] = audit_controls(Path(paths[0]), result, report)
            require(result.get('platformIsolationVersion') == 1 and result.get('isolationOnly') is False,
                    'game missing early platform isolation or only checked startup')
            report['platformIsolationVerified'] = True
            require(result.get('launched') == 2 and result.get('roles') == ['A', 'B']
                    and result.get('floorCount') == (5 if full_run else 2)
                    and result.get('round2') is (not combat and not full_run) and result.get('combat', False) is combat
                    and result.get('fullRun', False) is full_run
                    and result.get('differentCharacters') is True
                    and result.get('faultCheckCompleted') is True, 'incomplete real game scope/cleanup')
            guards = []
            for k, role in enumerate(['A', 'B']):
                runtime = Path(paths[0]) / role
                guard = read_json(runtime / 'relay-guard.json')
                launch = read_json(runtime / 'launch.json')
                require(guard.get('role') == role and guard.get('gateVerified') is True and guard.get('violations') == 0
                        and guard.get('sentAttempts', 0) > 0 and guard.get('received', 0) > 0
                        and guard.get('relayPort') == 19177 + k, 'missing real game no-bypass/gate evidence')
                require(launch.get('productHash') == result.get('productHash')
                        == file_hash(runtime / 'BepInEx' / 'plugins' / 'EtgMultiplayerMod.dll').upper(), 'game product hash mismatch')
                if response:
                    observed = read_json(runtime / 'response-result.json')
                    require(result.get('response') is True and observed.get('completed') == 64
                            and observed.get('expected') == 64 and observed.get('rows', 0) > 0
                            and observed.get('hardwareLatencyMeasured') is False,
                            'native input/remote observation evidence incomplete')
                require(result.get('combatResponse', False) is combat_response,
                        'combat response configuration mismatch')
                from audit_native_graphics import audit as audit_graphics
                report.setdefault('graphics', {})[role] = audit_graphics(runtime, graphics_threading)
                from audit_desktop_capture import audit as audit_capture
                report.setdefault('captures', {})[role] = audit_capture(runtime, screenshot_capture)
                if combat_response:
                    from analyze_combat_response import analyze_runtime
                    report.setdefault('combatResponse', {})[role] = analyze_runtime(runtime, role)
                if combat or full_run:
                    played = read_json(runtime / 'combat-result.json')
                    floors = 5 if full_run else 2
                    require(played.get('passed') is True and played.get('floors') == floors and played.get('bossRooms') == floors
                            and played.get('nativeTransitions') == floors - 1 and played.get('shots', 0) > 0
                            and played.get('contacts', 0) > 0 and played.get('godMode') is False
                            and played.get('fixtureWarps') == 0 and played.get('directFloorLoads') == 0,
                            'combat progression evidence incomplete')
                    if full_run:
                        require(played.get('fullRun') is True and played.get('nativeVictory') is True
                                and played.get('endingEntered') is True and played.get('enhancementApplications') == 1
                                and played.get('nativeGunVerified') is True and played.get('testGunId') == 338,
                                'full-run native victory/enhancement evidence incomplete')
                        if role == 'B':
                            require(played.get('testGunId') == read_json(Path(paths[0]) / 'A' / 'combat-result.json').get('testGunId'),
                                    'full-run native gun differs between peers')
                    if role == 'A':
                        require(played.get('enemyShots', 0) > 0 and played.get('nativeDeaths', 0) > 0,
                                'native enemies did not attack and die')
                guards.append(guard)
            report['gameGuards'] = guards
        # Both game processes have exited; empty their last queued datagrams before EOF.
        for _ in range(8):
            before = [b.sent for b in bridges]
            pump()
            if before == [b.sent for b in bridges]:
                break
        else:
            raise ValueError('game UDP input did not settle before stop')
        for r in ['A', 'B']:
            (out / r / 'stop').touch(exist_ok=False)
        if preserve_policy:
            wait(lambda: all((out / r / 'drained').exists() for r in ['A', 'B']), 45)
            for r in ['A', 'B']:
                (out / r / 'close').touch(exist_ok=False)
        wait(lambda: len(endpoint_results) == 2, 30)
        for p in processes:
            require(p.wait(timeout=25) == 0, 'relay launcher exit error')
        guest_cli = read_json(out / 'guest-cli-stdout.txt')
        require(guest_cli.get('ExitCode') == 0, 'sandbox execution exit error')
        worker = read_json(out / 'worker-result.json')
        require(worker.get('status') == 'EXITED_OK' and worker.get('exitCode') == 0, 'guest worker incomplete')
        endpoints = [endpoint_results[r] for r in ['A', 'B']]
        for k, e in enumerate(endpoints):
            other = endpoints[1-k]
            require(e['status'] == 'PASS' and e['cleanupOk'] is True and e['identityMatched'] is True and e['runtimeAppId'] == 480, 'endpoint failed')
            if not preserve_policy:
                require(e['sent'] == other['received'] and e['sentBytes'] == other['receivedBytes'] and e['sentSha256'] == other['receivedSha256'], 'Steam cross-endpoint ledger/hash mismatch')
            no_delay_drops = e['policyTransport']['noDelayDropped'] if preserve_policy else 0
            require(e['sent'] + e['pausedDrops'] + no_delay_drops == e['inputCount'], 'relay input not fully accounted')
            require(e['inputCount'] == bridges[k].sent and e['received'] == bridges[k].received, 'IPC/UDP ledger mismatch')
            require(e['receivedSha256'] == bridges[k].received_hash.hexdigest() and e['pausedDrops'] > 0, 'IPC payload mismatch or no gate evidence')
        if preserve_policy:
            report['policyCaptureAudit'] = verify_policy_capture(out, endpoints)
        report['localUdp'] = [dict(sent=b.sent, received=b.received, connectionResets=b.connection_resets) for b in bridges]
        report['endpoints'] = endpoints
        report['productPolicyDeliveryVerified'] = preserve_policy
        report['combatProgressionVerified'] = combat
        report['fullRunProgressionVerified'] = full_run
        report['responseObservationVerified'] = response
        report['combatResponseObservationVerified'] = combat_response
        report['realGameOverSteamVerified'] = game
        report['status'] = 'PASS'
    except Exception as error:
        report['status'] = 'FAIL'
        report['error'] = str(error)
        report['errorType'] = type(error).__name__
    finally:
        # Let the owned game runner perform save/process cleanup; never kill it behind its finally block.
        if game_proc is not None and game_proc.poll() is None:
            try:
                game_proc.wait(timeout=1720 if full_run else 1400 if combat else 520)
            except subprocess.TimeoutExpired:
                report['gameCleanupPending'] = True
        for r in ['A', 'B']:
            (out / r / 'stop').touch(exist_ok=True)
        if preserve_policy:
            for r in ['A', 'B']:
                (out / r / 'close').touch(exist_ok=True)
        for p in processes:
            try:
                p.wait(timeout=25)
            except subprocess.TimeoutExpired:
                p.kill()
                p.wait(timeout=10)
        for s in samples:
            s.close()
        for b in bridges:
            b.close()
        for s in streams:
            s.close()
        report['resultReadRetries'] = result_read_retries
        save(out / 'relay-run.json', report)
    print('GAME_RELAY', report['status'], out)
    return 0 if report['status'] == 'PASS' else 1

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sandbox-root', required=True)
    parser.add_argument('--sandbox-id', required=True)
    parser.add_argument('--package', required=True)
    parser.add_argument('--live', action='store_true')
    parser.add_argument('--game', action='store_true')
    parser.add_argument('--combat', action='store_true')
    parser.add_argument('--response', action='store_true')
    parser.add_argument('--full-run', action='store_true')
    parser.add_argument('--combat-response', action='store_true')
    parser.add_argument('--preserve-policy', action='store_true')
    parser.add_argument('--guest-pwsh', default='pwsh.exe', help='PowerShell 7 executable inside the existing sandbox')
    parser.add_argument('--generation-scheduler', choices=('bounded', 'legacy'), default='bounded')
    parser.add_argument('--remote-pose-clock', choices=('source', 'arrival'), default='source')
    parser.add_argument('--graphics-threading', choices=('default', 'single'), default='default')
    parser.add_argument('--graphics-backend', choices=('native', 'glcore'), default='native')
    parser.add_argument('--camera-view', choices=('native', 'room'), default='native')
    parser.add_argument('--perf-counters', action='store_true')
    parser.add_argument('--screenshot-capture', choices=('unity', 'desktop', 'window'), default='unity')
    parser.add_argument('--seed', type=int, default=892748981)
    a = parser.parse_args()
    raise SystemExit(run(a.sandbox_root, a.sandbox_id, a.package, a.live, a.game, a.combat, a.preserve_policy, a.guest_pwsh,
                         a.generation_scheduler, a.seed, a.response, a.full_run, a.remote_pose_clock, a.combat_response,
                         a.graphics_threading, a.screenshot_capture, a.graphics_backend, a.camera_view, a.perf_counters))
