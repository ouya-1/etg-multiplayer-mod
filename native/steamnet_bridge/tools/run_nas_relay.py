"""NAS VM relay-only runner. --live required; deliberately has no Unity launch option.
B IPC uses an ephemeral NAS loopback reverse SSH forward via QEMU user-mode NAT.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import time
import uuid
from datetime import datetime, timezone

from guest_lab import Lab, require_success
from nas_spool import NasSpool
from nas_forward import request_forward
from live_snapshot import read_snapshot
from run_game_relay import LocalBridge
from run_guest_pair import local_steam
from verify_pair_results import file_hash, require, RUNTIME_HASH

TOOLS = Path(__file__).resolve().parent
PROJECT = TOOLS.parents[2]
NAMES = ['SteamGameRelay.exe', 'steam_api64.dll', 'steam_appid.txt',
         'etgm_steamnet_bridge.dll', 'etgm_steamnet_bridge.dll.build.txt']


def save(path, value):
    with Path(path).open('x', encoding='utf-8') as f:
        json.dump(value, f, indent=2)


def verify_package(package):
    hashes = json.loads((package / 'package.json').read_text(encoding='utf-8'))
    require(set(hashes) == set(NAMES), 'wrong relay manifest')
    for name in NAMES:
        require(file_hash(package / name) == hashes[name], 'relay package mismatch: ' + name)
    require(hashes['steam_api64.dll'] == RUNTIME_HASH and
            (package / 'steam_appid.txt').read_text().strip() == '480', 'wrong Steam runtime/AppID')
    return hashes


def compile_agent(out):
    source = PROJECT / 'native/steamnet_bridge/managed/NasSpoolAgent.cs'
    shutil.copyfile(source, out / source.name)
    exe = out / 'NasSpoolAgent.exe'
    compiler = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    result = subprocess.run([str(compiler), '-nologo', '-codepage:65001', '-langversion:5', '-platform:x64',
                             '-reference:System.Web.Extensions.dll', '-out:' + str(exe), str(out / source.name)], capture_output=True)
    (out / 'compile.log').write_bytes(result.stdout + result.stderr)
    require(result.returncode == 0, 'NAS adapter build failed')
    return exe


def run(package, lab_directory=None, live=False):
    package = Path(package).resolve()
    hashes = verify_package(package)
    if not live:
        print('NAS_RELAY_PREFLIGHT: package verified; no connection, Steam initialization or Unity')
        return 0
    out = PROJECT / 'build/next-round' / ('nas-relay-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f'))
    out.mkdir()
    run_id = str(uuid.uuid4())
    job_id = 'nas-relay-' + uuid.uuid4().hex
    remote = 'C:\\EtgmAgent\\tools\\' + job_id
    remote_b = remote + '\\B'
    report = dict(status='STARTED', runId=run_id, utc=datetime.now(timezone.utc).isoformat(),
                  steamEndpointsSamePhysicalPc=False, unityPlacement='not launched; intended local',
                  gameNativeSnsVerified=False, productVerified=False, realGameOverSteamVerified=False,
                  scope='relay-only reliable baseline; not four-lane gameplay acceptance', packageHashes=hashes,
                  guestDirectory=remote, jobId=job_id, cleanupPending=True)
    lab = spool = process = forward_client = None
    port = None
    submitted = False
    bridges, samples, streams = [], [], []
    worker = None
    try:
        host = local_steam()
        require(host['runningAppIds'] == [], 'host Steam busy')
        exe = compile_agent(out)
        shutil.copytree(package, out / 'package')
        for name in ('run_nas_relay.py', 'nas_spool.py', 'nas_forward.py', 'live_snapshot.py', 'run_game_relay.py', 'guest_lab.py'):
            shutil.copyfile(TOOLS / name, out / name)
        shutil.copytree(TOOLS / 'steam_nas_lab', out / 'steam_nas_lab', ignore=shutil.ignore_patterns('__pycache__'))
        lab = Lab(lab_directory)
        guest = json.loads(require_success(lab.ps((TOOLS / 'InspectDesktop.ps1').read_text(encoding='utf-8')))['stdout'])
        require(len(guest['steam']) == 1, 'expected one guest Steam desktop')
        steam = guest['steam'][0]
        require(steam['runningAppIds'] == [] and steam['sessionId'] > 0 and
                steam['expectedSteamId'] != host['expectedSteamId'], 'guest busy or same identity')
        require(guest['heartbeat']['sessionId'] == steam['sessionId'] and guest['heartbeat']['steamRunning'], 'guest worker/session mismatch')
        # Read actual scheduled entry and compare the deployed worker to the reviewed tree-kill implementation.
        probe = r"""$s=New-Object -ComObject 'Schedule.Service';$s.Connect();$t=$s.GetFolder('\').GetTask('EtgmSteamInteractiveWorker');$a=$t.Definition.Actions.Item(1);@{exe=$a.Path;args=$a.Arguments;queued=@(Get-ChildItem 'C:\EtgmAgent\jobs' -Filter '*.json').Count;running=@(Get-ChildItem 'C:\EtgmAgent\running' -Filter '*.json').Count}|ConvertTo-Json -Compress"""
        info = json.loads(require_success(lab.ps(probe))['stdout'])
        require(info['queued'] == 0 and info['running'] == 0, 'guest worker busy')
        import re
        match = re.search(r'-File\s+"([^"\r\n]+)"', info['args'], re.I)
        if match is None:
            match = re.search(r'-File\s+([^\s"\r\n]+)', info['args'], re.I)
        require(match is not None, 'unrecognized worker entry')
        worker_path = match.group(1)
        require(worker_path.lower().startswith('c:\\etgmagent\\'), 'worker outside lab')
        worker_bytes = lab.read(worker_path)
        require(hashlib.sha256(worker_bytes).hexdigest() == file_hash(TOOLS / 'DesktopWorker.ps1'), 'unreviewed guest worker; not replacing it')
        report['workerSourceSha256'] = hashlib.sha256(worker_bytes).hexdigest()
        # Disk hash is not a loaded-script attestation. Supervisor Job Object owns cleanup independently.
        report['workerRuntimeSourceAttested'] = False
        report['supervisorLifetime'] = 'OS KILL_ON_JOB_CLOSE inherited by child before launch'
        require(info['exe'].lower() == r'c:\etgmagent\tools\pwsh\pwsh.exe', 'unexpected worker executable')
        heartbeat = json.loads(lab.read(r'C:\EtgmAgent\heartbeat.json'))
        age = (datetime.now(timezone.utc) - datetime.fromisoformat(heartbeat['utc'].replace('Z', '+00:00'))).total_seconds()
        require(-5 <= age < 20 and heartbeat['sessionId'] == steam['sessionId'], 'stale or wrong worker heartbeat')
        report['readiness'] = dict(hostIdle=True, guestIdle=True, identitiesDifferent=True, desktopSession=steam['sessionId'])
        require_success(lab.ps("$null=New-Item -ItemType Directory -Path '" + remote + "';$null=New-Item -ItemType Directory -Path '" + remote_b + "'"))
        for name in NAMES + ['package.json']:
            lab.put(out / 'package' / name, remote + '\\' + name)
        lab.put(exe, remote + '\\NasSpoolAgent.exe')
        actual = json.loads(require_success(lab.ps("@(Get-ChildItem '" + remote + "' -File | ForEach-Object {@{name=$_.Name;hash=(Get-FileHash $_.FullName).Hash.ToLowerInvariant()}})|ConvertTo-Json -Compress"))['stdout'])
        actual = {x['name']: x['hash'] for x in actual}
        require(all(actual[n] == h for n, h in hashes.items()) and actual['NasSpoolAgent.exe'] == file_hash(exe), 'guest upload mismatch')
        common = dict(runId=run_id, timeout=120, virtualPort=27849, preservePolicy=False)
        host_config = dict(common, role='host', localId=host['expectedSteamId'], remoteId=steam['expectedSteamId'], ipc=str(out / 'A'))
        guest_config = dict(common, role='join', localId=steam['expectedSteamId'], remoteId=host['expectedSteamId'], ipc=remote_b)
        save(out / 'host.json', host_config)
        save(out / 'join.json', guest_config)
        lab.put(out / 'join.json', remote + '\\join.json')
        forward_client = lab.nas.connect(lab.password)
        port = request_forward(forward_client)
        token = secrets.token_hex(32)
        agent_config = dict(runId=run_id, token=token, port=port, timeout=150, directory=remote_b,
                            relay=remote + '\\SteamGameRelay.exe', relayHash=hashes['SteamGameRelay.exe'], relayConfig=remote + '\\join.json')
        private = out / 'ephemeral-agent.json'
        try:
            save(private, agent_config)
            lab.put(private, remote + '\\ephemeral-agent.json')
        finally:
            private.unlink(missing_ok=True)
        save(out / 'guest-job.json', dict(executable=remote + '\\NasSpoolAgent.exe', workingDirectory=remote,
             sha256=file_hash(exe), arguments='"' + remote + '\\ephemeral-agent.json"', timeoutSeconds=180))
        for i, role in enumerate(('A', 'B')):
            (out / role).mkdir()
            bridges.append(LocalBridge(out / role, i))
            s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            s.bind(('127.0.0.1', 18177 + i)); s.setblocking(False); samples.append(s)
        for name in ('host-stdout.txt', 'host-stderr.txt'):
            streams.append((out / name).open('xb'))
        process = subprocess.Popen([str(out / 'package/SteamGameRelay.exe'), str(out / 'host.json')],
                                   cwd=str(out / 'package'), stdout=streams[0], stderr=streams[1])
        lab.put(out / 'guest-job.json', 'C:\\EtgmAgent\\jobs\\' + job_id + '.json')
        submitted = True
        channel = forward_client.get_transport().accept(30)
        require(channel is not None, 'VM did not connect to reverse SSH forward')
        spool = NasSpool(channel, out / 'B', run_id, token)
        del token, agent_config

        def pump():
            for bridge in bridges:
                bridge.tick()
            spool.tick()
            require(process.poll() is None or process.returncode == 0, 'host relay failed')

        def wait(predicate, seconds=30):
            until = time.monotonic() + seconds
            while True:
                pump()
                if predicate():
                    return
                require(time.monotonic() < until, 'NAS relay wait timeout')
                time.sleep(.002)

        wait(lambda: all((out / r / 'ready').exists() for r in ('A', 'B')), 45)

        def exchange(payloads):
            for i, payload in enumerate(payloads):
                samples[i].sendto(payload, ('127.0.0.1', 19177 + i))
            landed = [None, None]
            def received():
                for i in range(2):
                    if landed[i] is None:
                        try: landed[i] = samples[i].recvfrom(65535)
                        except BlockingIOError: pass
                return all(x is not None for x in landed)
            wait(received)
            for i in range(2):
                require(landed[i] == (payloads[1-i], ('127.0.0.1', 19177+i)), 'cross-Steam payload/source mismatch')

        for size in (1, 1199, 1200, 4096, 65507):
            exchange([bytes((n + i * 31) % 256 for n in range(size)) for i in range(2)])
        report['payloadSizesVerified'] = [1, 1199, 1200, 4096, 65507]
        for role in ('A', 'B'):
            (out / role / 'pause').touch(exist_ok=False)
        wait(lambda: all((out / r / 'paused').exists() for r in ('A', 'B')))
        for i in range(2):
            samples[i].sendto(b'NEGATIVE-CONTROL', ('127.0.0.1', 19177+i))
        wait(lambda: all(b.sent == 6 for b in bridges) and spool.sent == (out / 'B/input.frames').stat().st_size)
        # Never QGA-read a live relay snapshot: its long-lived file handle prevents atomic rename.
        until = time.monotonic() + 20
        while True:
            pump()
            a = read_snapshot(out / 'A/status.json')
            b = spool.remote_status
            if a and b and a['pausedDrops'] == b['pausedDrops'] == 1 and a['inputCount'] == b['inputCount'] == 6:
                break
            require(time.monotonic() < until, 'negative control not consumed under relay pause')
            time.sleep(.05)
        save(out / 'pause-consumption.json', dict(A=a, B=b))
        for s in samples:
            try:
                s.recvfrom(65535)
                raise ValueError('payload bypassed Steam pause gate')
            except BlockingIOError:
                pass
        for role in ('A', 'B'):
            (out / role / 'pause').unlink()
        wait(lambda: all(not (out / r / 'paused').exists() for r in ('A', 'B')))
        exchange([b'RESUME-A', b'RESUME-B'])
        report['preflightGateBlocked'] = report['resumeVerified'] = True
        report['workload'] = 'nas-relay-v1: five sizes, consumed pause negative, resumed positive'
        for role in ('A', 'B'):
            (out / role / 'stop').touch(exist_ok=False)
        wait(lambda: spool.complete is not None and process.poll() is not None)
        report['ipcReconciliation'] = spool.complete
        for name in ('result.json', 'timing.tsv', 'nas-result.json'):
            (out / 'B' / name).write_bytes(lab.read(remote_b + '\\' + name))
        endpoints = [json.loads((out / r / 'result.json').read_text()) for r in ('A', 'B')]
        for i, endpoint in enumerate(endpoints):
            require(endpoint['status'] == 'PASS' and endpoint['cleanupOk'] and endpoint['peerVerified']
                    and endpoint['identityMatched'] and endpoint['runtimeAppId'] == 480, 'Steam endpoint failed')
            require(endpoint['sentSha256'] == endpoints[1-i]['receivedSha256'] and endpoint['sent'] == endpoints[1-i]['received'], 'Steam reconciliation mismatch')
            require(endpoint['inputCount'] == endpoint['sent'] + endpoint['pausedDrops'] == bridges[i].sent
                    and endpoint['received'] == bridges[i].received == 6 and endpoint['pausedDrops'] == 1, 'bridge consumption mismatch')
        report['endpoints'] = endpoints
        report['status'] = 'PASS'
    except Exception as error:
        report['status'] = 'FAIL'
        report['error'] = str(error)
    finally:
        cleanup_errors = []
        def cleanup(label, action):
            try:
                action()
            except Exception as error:
                cleanup_errors.append(label + ': ' + str(error))
        if spool:
            cleanup('spool close', spool.close)
        # Closing the dedicated SSH connection retracts its forwarding; never wait for cancel global-request.
        if forward_client:
            cleanup('forward connection close', forward_client.close)
        if process and process.poll() is None:
            cleanup('host terminate', process.kill)
            cleanup('host exit wait', lambda: process.wait(timeout=10))
        for s in samples + streams:
            cleanup('local stream/socket close', s.close)
        for bridge in bridges:
            cleanup('local bridge close', bridge.close)
        if lab:
            def collect_worker():
                if not submitted:
                    return
                until = time.monotonic() + 45
                while time.monotonic() < until:
                    try:
                        data = lab.read('C:\\EtgmAgent\\results\\' + job_id + '.json')
                    except RuntimeError:
                        time.sleep(.5)
                        continue
                    worker = json.loads(data)
                    (out / 'guest-worker-result.json').write_bytes(data)
                    for suffix in ('stdout.txt', 'stderr.txt'):
                        (out / ('guest-' + suffix)).write_bytes(lab.read('C:\\EtgmAgent\\results\\' + job_id + '.' + suffix))
                    require(worker['status'] == 'EXITED_OK' and worker['exitCode'] == 0, 'guest adapter did not exit cleanly')
                    return
                raise TimeoutError('guest cleanup not confirmed; worker still owns task')
            cleanup('worker evidence', collect_worker)
            def remote_cleanup():
                script = "$p='" + remote + "\\ephemeral-agent.json';if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p -Force};if(Test-Path -LiteralPath $p){throw 'NAS capability deletion failed'};"
                # Only the unstarted job owned by this run can be retracted.
                script += "$q='C:\\EtgmAgent\\jobs\\" + job_id + ".json';if(Test-Path -LiteralPath $q){Remove-Item -LiteralPath $q -Force};"
                script += "$owned=@(Get-Process -ErrorAction Stop | Where-Object { $_.ProcessName -in @('NasSpoolAgent','SteamGameRelay') -and $_.Path -and $_.Path.StartsWith('" + remote + "\\',[StringComparison]::OrdinalIgnoreCase) });if($owned.Count){throw 'NAS owned process still running'};Write-Output 'NAS_CLEANUP_OK'"
                result = require_success(lab.ps(script))
                require(result['stdout'].strip() == 'NAS_CLEANUP_OK', 'remote cleanup receipt missing')
                report['capabilityRemoved'] = report['remoteOwnedProcessesExited'] = True
            cleanup('remote capability/process check', remote_cleanup)
            cleanup('management connection close', lab.close)
        report['cleanupPending'] = bool(cleanup_errors)
        if cleanup_errors:
            report['status'] = 'FAIL'
            report['cleanupErrors'] = cleanup_errors
        save(out / 'relay-run.json', report)
        print('NAS_RELAY', report['status'], str(out), flush=True)
    return 0 if report['status'] == 'PASS' else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--package', default=str(PROJECT / 'tools/steam-nas/relay-package'))
    parser.add_argument('--lab-directory', help='optional bundled helper directory; omit normally')
    parser.add_argument('--live', action='store_true')
    args = parser.parse_args()
    return run(args.package, args.lab_directory, args.live)


if __name__ == '__main__':
    raise SystemExit(main())
