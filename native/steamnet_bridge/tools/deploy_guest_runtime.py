"""Deploy an already verified local PS7 runtime through a short-lived NAS loopback server.

Only the generated ZIP is served. No credentials, profiles or Steam files are copied.
Guest curl/tar are native executables; no Windows PowerShell 5.1 bootstrap is used.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shlex
import sys
import zipfile

from guest_lab import Lab, require_success

SERVER = r"""
import http.server, pathlib, sys, time
archive=pathlib.Path(sys.argv[1])
class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path != '/runtime.zip':
            self.send_error(404)
            return
        self.send_response(200)
        self.send_header('Content-Length',str(archive.stat().st_size))
        self.end_headers()
        with archive.open('rb') as source:
            while data:=source.read(1024*1024):
                self.wfile.write(data)
    def log_message(self,*args):
        pass
with http.server.HTTPServer(('127.0.0.1',0),Handler) as server:
    server.timeout=180
    print(server.server_port,flush=True)
    server.handle_request()
"""


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lab-directory", required=True)
    parser.add_argument("--runtime-directory", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--out-dir", required=True)
    args = parser.parse_args()
    if not re.fullmatch(r"[a-zA-Z0-9_-]{1,64}", args.run_id):
        parser.error("invalid run ID")
    runtime = Path(args.runtime_directory).resolve()
    for name in ("pwsh.exe", "pwsh.dll", "pwsh.runtimeconfig.json"):
        if not (runtime / name).is_file():
            parser.error("incomplete PS7 runtime")
    output = Path(args.out_dir)
    output.mkdir(parents=True, exist_ok=False)
    archive = output / "runtime.zip"
    top = "etgm-" + args.run_id
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED, compresslevel=1) as package:
        for file in sorted(runtime.rglob("*")):
            if file.is_file():
                if file.is_symlink():
                    raise ValueError("runtime symlink refused")
                package.write(file, top + "/pwsh/" + file.relative_to(runtime).as_posix())
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    exe_hash = hashlib.sha256((runtime / "pwsh.exe").read_bytes()).hexdigest()
    print("RUNTIME_ARCHIVE", archive.stat().st_size, digest, flush=True)
    lab = Lab(args.lab_directory)
    channel = None
    report = {"runId": args.run_id, "archiveHash": digest, "pwshHash": exe_hash,
              "status": "STARTED", "steps": []}
    try:
        remote = "/tmp/" + top + "-runtime.zip"
        with lab.client.open_sftp() as sftp:
            with sftp.open(remote, "wx") as target, archive.open("rb") as source:
                while block := source.read(1024 * 1024):
                    target.write(block)
            sftp.chmod(remote, 0o600)
        print("NAS_UPLOAD_COMPLETE", flush=True)
        channel = lab.client.get_transport().open_session(timeout=20)
        command = "python3 -u -c " + shlex.quote(SERVER) + " " + shlex.quote(remote)
        channel.exec_command(command)
        stream = channel.makefile("rb")
        port = int(stream.readline().decode().strip())
        guest_zip = "C:\\Windows\\Temp\\" + top + ".zip"
        result = require_success(lab.native(r"C:\Windows\System32\curl.exe", [
            "--fail", "--silent", "--show-error", "--connect-timeout", "10", "--max-time", "120",
            "--output", guest_zip, "http://10.0.2.2:" + str(port) + "/runtime.zip"], timeout=135))
        report["steps"].append({"download": result})
        print("GUEST_DOWNLOAD_COMPLETE", flush=True)
        check = require_success(lab.native(r"C:\Windows\System32\certutil.exe",
                                          ["-hashfile", guest_zip, "SHA256"]))
        hashes = re.findall(r"(?im)^\s*([a-f0-9]{64})\s*$", check["stdout"])
        if hashes != [digest]:
            raise ValueError("guest archive SHA256 mismatch")
        result = require_success(lab.native(r"C:\Windows\System32\tar.exe",
            ["-xf", guest_zip, "-C", r"C:\Windows\Temp"], timeout=120))
        report["steps"].append({"extract": result})
        temporary = "C:\\Windows\\Temp\\" + top + "\\pwsh\\pwsh.exe"
        script = r"""
$target = 'C:\EtgmAgent\tools\pwsh'
if (Test-Path -LiteralPath $target) { throw 'Runtime target exists; inspect instead of overwriting' }
if ((Get-FileHash -LiteralPath (Join-Path $PSHOME 'pwsh.exe')).Hash -ne 'EXPECTED_HASH') {
    throw 'Extracted runtime hash mismatch'
}
$null = New-Item -ItemType Directory -Path 'C:\EtgmAgent\tools' -Force
Copy-Item -LiteralPath $PSHOME -Destination $target -Recurse
@{psVersion=$PSVersionTable.PSVersion.ToString();target=$target;
  sessionId=[Diagnostics.Process]::GetCurrentProcess().SessionId} | ConvertTo-Json -Compress
""".replace("EXPECTED_HASH", exe_hash)
        result = require_success(lab.ps(script, timeout=120, executable=temporary))
        report["steps"].append({"install": result})
        result = require_success(lab.ps("$PSVersionTable.PSVersion.ToString()"))
        report["steps"].append({"verify": result})
        report["status"] = "DEPLOYED"
        print("GUEST_PS7_DEPLOYED", result["stdout"].strip(), flush=True)
    except Exception as error:
        report["status"] = "FAILED"
        report["error"] = str(error)
        raise
    finally:
        if channel is not None:
            # The server also has a hard 180-second lifetime if SSH disconnects.
            channel.close()
        lab.close()
        (output / "deployment.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
