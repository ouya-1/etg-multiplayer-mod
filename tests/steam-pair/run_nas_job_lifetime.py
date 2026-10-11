"""Local supervisor job regression; kills only its owned fixture parent, never a game/service."""
import ctypes
from ctypes import wintypes
from datetime import datetime
import json
import os
from pathlib import Path
import subprocess
import time

PROJECT = Path(__file__).resolve().parents[2]
out = PROJECT / 'build/next-round' / ('nas-job-lifetime-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f'))
out.mkdir()
compiler = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
exe = out / 'LifetimeTests.exe'
result = subprocess.run([str(compiler), '-nologo', '-platform:x64', '-langversion:5', '-reference:System.Web.Extensions.dll',
                         '-main:NasJobLifetimeTests', '-out:' + str(exe), str(Path(__file__).with_suffix('.cs').with_name('NasJobLifetimeTests.cs')),
                         str(PROJECT / 'native/steamnet_bridge/managed/NasSpoolAgent.cs')], capture_output=True)
(out / 'compile.log').write_bytes(result.stdout + result.stderr)
if result.returncode:
    raise RuntimeError('lifetime fixture build failed')
kernel = ctypes.WinDLL('kernel32', use_last_error=True)
kernel.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
kernel.OpenProcess.restype = wintypes.HANDLE
kernel.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel.CloseHandle.argtypes = [wintypes.HANDLE]
process = subprocess.Popen([str(exe)], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
handle = None
try:
    # Fixture has an absolute 60s bound even if the startup line is missing.
    line = process.stdout.readline().strip()
    if not line.isdigit():
        raise RuntimeError('job binding failed: ' + process.stderr.read().decode(errors='replace'))
    child = int(line)
    handle = kernel.OpenProcess(0x100000, False, child)  # SYNCHRONIZE only
    if not handle or kernel.WaitForSingleObject(handle, 0) != 258:
        raise RuntimeError('fixture child not live before parent termination')
    process.kill()  # only the parent; no tree-kill API here
    process.wait(timeout=10)
    status = kernel.WaitForSingleObject(handle, 10000)
    report = dict(scope='local fixture only; no Steam/Unity', parentKilled=True, inheritedChildExited=status == 0)
    (out / 'result.json').write_text(json.dumps(report, indent=2))
    if status != 0:
        raise RuntimeError('child survived supervisor termination')
    print('NAS_JOB_LIFETIME PASS', out)
finally:
    if process.poll() is None:
        process.kill(); process.wait(timeout=10)
    if handle:
        kernel.CloseHandle(handle)
    process.stdout.close(); process.stderr.close()
