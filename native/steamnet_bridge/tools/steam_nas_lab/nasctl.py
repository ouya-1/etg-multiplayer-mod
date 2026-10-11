"""Bundled, host-key-pinned NAS SSH/QGA operations. No password in argv or reports."""
import json
from pathlib import Path
import shlex
import time
import paramiko

ROOT = Path(__file__).resolve().parent
CONFIG = json.loads((ROOT / 'nas.json').read_text(encoding='utf-8'))
HOST, USER, DOMAIN, PORT = (CONFIG[n] for n in ('host', 'user', 'domain', 'port'))


def connect(password):
    if HOST != '192.168.5.4' or DOMAIN != 'etgm-steam-win11' or PORT != 22:
        raise ValueError('Unexpected NAS lab target')
    client = paramiko.SSHClient()
    client.load_host_keys(str(ROOT / 'known_hosts'))
    client.set_missing_host_key_policy(paramiko.RejectPolicy())
    try:
        client.connect(HOST, port=PORT, username=USER, password=password,
                       look_for_keys=False, allow_agent=False, timeout=20, auth_timeout=20, banner_timeout=20)
        client.get_transport().set_keepalive(20)
        return client
    except BaseException:
        client.close()
        raise


def execute(client, password, command, sudo=False, timeout=1800):
    if sudo:
        command = "sudo -S -p '' -- sh -c " + shlex.quote(command)
    stdin, stdout, stderr = client.exec_command(command, timeout=timeout)
    try:
        if sudo:
            stdin.write(password + '\n'); stdin.flush()
        stdin.channel.shutdown_write()
        channel = stdout.channel
        output, errors = bytearray(), bytearray()
        started = time.monotonic()
        while True:
            while channel.recv_ready():
                output.extend(channel.recv(65536))
            while channel.recv_stderr_ready():
                errors.extend(channel.recv_stderr(65536))
            if len(output) + len(errors) > 8 * 1024 * 1024:
                raise ValueError('NAS management output cap')
            if channel.exit_status_ready() and not channel.recv_ready() and not channel.recv_stderr_ready():
                break
            if time.monotonic() - started > timeout:
                raise TimeoutError('NAS command exceeded timeout')
            time.sleep(.01)
        return dict(exit=channel.recv_exit_status(), stdout=output.decode('utf-8', 'replace'), stderr=errors.decode('utf-8', 'replace'))
    finally:
        stdin.close(); stdout.close(); stderr.close()
        stdin.channel.close()


def qga(client, password, request):
    result = execute(client, password, 'virsh qemu-agent-command ' + shlex.quote(DOMAIN) + ' ' +
                     shlex.quote(json.dumps(request)), sudo=True, timeout=60)
    if result['exit']:
        raise RuntimeError('NAS QGA command failed: ' + result['stderr'])
    response = json.loads(result['stdout'])
    if 'error' in response:
        raise RuntimeError(response['error'])
    return response['return']
