"""Read-only QGA inspection, to run only after the user hands back the installed VM.

No Steam initialization, file upload, installation, restart or account changes.
Credentials are read in memory from the existing local DPAPI store.
"""
import argparse
import base64
import datetime
import importlib
import json
from pathlib import Path
import sys
import time

PS7_CANDIDATES = (
    r"C:\Program Files\PowerShell\7\pwsh.exe",
    r"C:\EtgmAgent\tools\pwsh\pwsh.exe",
)

INSPECT_SCRIPT = r"""
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = 'C:\EtgmAgent'
$result = [ordered]@{
    psVersion = $PSVersionTable.PSVersion.ToString()
    managementSessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId
    managementUser = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    steamProcesses = @(Get-Process -Name steam -ErrorAction SilentlyContinue |
        Select-Object Id,SessionId)
    services = @(Get-Service -Name QEMU-GA,WinDefend,mpssvc,wuauserv -ErrorAction SilentlyContinue |
        Select-Object Name,@{n='status';e={$_.Status.ToString()}},@{n='startType';e={$_.StartType.ToString()}})
}
try { $result.firewall = @(Get-NetFirewallProfile | Select-Object Name,Enabled) }
catch { $result.firewallError = $_.Exception.Message }
try { $result.secureBoot = Confirm-SecureBootUEFI }
catch { $result.secureBootError = $_.Exception.Message }
try { $result.tpm = Get-Tpm | Select-Object TpmPresent,TpmReady,TpmEnabled }
catch { $result.tpmError = $_.Exception.Message }
$task = Get-ScheduledTask -TaskName 'EtgmSteamInteractiveWorker' -ErrorAction SilentlyContinue
if ($task) {
    $result.workerTask = @{
        state = $task.State.ToString()
        userId = $task.Principal.UserId
        logonType = $task.Principal.LogonType.ToString()
        executables = @($task.Actions | ForEach-Object Execute)
    }
}
$heartbeat = Join-Path $root 'heartbeat.json'
if (Test-Path -LiteralPath $heartbeat -PathType Leaf) {
    $h = Get-Content -LiteralPath $heartbeat -Raw | ConvertFrom-Json
    $result.workerHeartbeat = @{
        utc = $h.utc; user = $h.user; sessionId = $h.sessionId; steamRunning = $h.steamRunning
        ageSeconds = ([DateTimeOffset]::UtcNow - [DateTimeOffset]::Parse($h.utc)).TotalSeconds
    }
}
$result.agentDirectories = @('jobs','running','completed','results','tools','packages') |
    ForEach-Object { @{ name=$_; exists=(Test-Path -LiteralPath (Join-Path $root $_) -PathType Container) } }
$result | ConvertTo-Json -Depth 8 -Compress
"""


def run_native(qga, executable, arguments, timeout=45):
    proc = qga({"execute": "guest-exec", "arguments": {
        "path": executable, "arg": arguments, "capture-output": True}})
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = qga({"execute": "guest-exec-status", "arguments": {"pid": proc["pid"]}})
        if result.get("exited"):
            return {
                "pid": proc["pid"], "exitCode": result.get("exitcode"),
                "stdout": base64.b64decode(result.get("out-data", "")).decode("utf-8-sig", "replace"),
                "stderr": base64.b64decode(result.get("err-data", "")).decode("utf-8-sig", "replace"),
            }
        time.sleep(0.5)
    # Do not kill an unknown/reused guest PID. Record the exact unfinished command.
    return {"pid": proc["pid"], "pending": True, "executable": executable}


def inspect(qga):
    report = {
        "schema": 1, "status": "BLOCKED", "steamInitialized": False, "networkTestRun": False,
        "scope": "read-only guest inspection, not desktop worker or Steam identity acceptance",
        "startedUtc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
    }
    qga({"execute": "guest-ping"})
    info = qga({"execute": "guest-info"})
    supported = {item["name"] for item in info.get("supported_commands", []) if item.get("enabled")}
    report["qgaVersion"] = info.get("version")
    report["supportedCommands"] = sorted(supported)
    for command, key in (("guest-get-osinfo", "os"), ("guest-get-users", "users"),
                         ("guest-network-get-interfaces", "interfaces")):
        if command in supported:
            try:
                report[key] = qga({"execute": command})
            except Exception as error:
                report[key + "Error"] = str(error)
    if not {"guest-exec", "guest-exec-status"} <= supported:
        report["detail"] = "QGA guest-exec/status not supported or enabled"
        return report

    probes = []
    report["ps7Probes"] = probes
    for path in PS7_CANDIDATES:
        try:
            probe = run_native(qga, path, ["-NoProfile", "-NonInteractive", "-Command",
                "[Console]::Write($PSVersionTable.PSVersion.Major)"])
        except Exception as error:
            probes.append({"path": path, "error": str(error)})
            continue
        probes.append({"path": path, "result": probe})
        if probe.get("pending"):
            report["detail"] = "PS7 version probe is still running; inspect guest PID before retrying"
            return report
        if probe.get("exitCode") != 0 or not probe.get("stdout", "").strip().isdigit():
            continue
        if int(probe["stdout"].strip()) < 7:
            continue
        report["ps7Path"] = path
        encoded = base64.b64encode(INSPECT_SCRIPT.encode("utf-16-le")).decode("ascii")
        result = run_native(qga, path, ["-NoProfile", "-NonInteractive", "-EncodedCommand", encoded], timeout=90)
        report["inspectionCommand"] = result
        if result.get("pending") or result.get("exitCode") != 0:
            report["detail"] = "read-only PS7 inspection did not finish successfully"
            return report
        report["observations"] = json.loads(result["stdout"])
        report["status"] = "INSPECTED"
        report["detail"] = "Review observations; no worker execution, Steam identity or network acceptance yet"
        return report
    report["detail"] = "No verified guest PowerShell 7 found; no 5.1 fallback or installation attempted"
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--inspect", action="store_true", help="explicitly permit read-only NAS/QGA requests")
    parser.add_argument("--lab-directory", help="optional bundled helper directory; omit normally")
    parser.add_argument("--out-dir", required=True, help="new local inspection directory")
    args = parser.parse_args()
    if not args.inspect:
        parser.error("no connection made; add --inspect only after the user hands back the VM")
    out = Path(args.out_dir)
    out.mkdir(parents=True, exist_ok=False)
    client = None
    try:
        bundled = Path(__file__).resolve().parent / 'steam_nas_lab'
        if args.lab_directory is not None and Path(args.lab_directory).resolve() != bundled:
            raise ValueError('External lab directories are no longer used; omit --lab-directory')
        from steam_nas_lab import nasctl, secrets_store as store
        if nasctl.HOST != "192.168.5.4" or nasctl.DOMAIN != "etgm-steam-win11":
            raise ValueError("existing NAS helper target changed; confirm target before inspecting")
        password = store.load()["nasPassword"]
        client = nasctl.connect(password)
        report = inspect(lambda request: nasctl.qga(client, password, request))
    except Exception as error:
        report = {"schema": 1, "status": "BLOCKED", "detail": str(error),
                  "steamInitialized": False, "networkTestRun": False}
    finally:
        if client is not None:
            client.close()
    with (out / "inspection.json").open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2, ensure_ascii=True)
        stream.write("\n")
    print("STEAM_GUEST " + report["status"] + " " + str(out.resolve() / "inspection.json"))
    return 0 if report["status"] == "INSPECTED" else 2


if __name__ == "__main__":
    sys.exit(main())
