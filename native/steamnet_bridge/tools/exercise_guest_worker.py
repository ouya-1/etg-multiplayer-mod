"""Install the lab desktop worker and run bounded smoke checks, never a live Steam test."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import time

from guest_lab import Lab, PWSH, require_success


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lab-directory", required=True)
    parser.add_argument("--package", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--out-dir", required=True)
    parser.add_argument("--reuse-worker", action="store_true")
    args = parser.parse_args()
    if not re.fullmatch(r"[A-Za-z0-9_-]{1,48}", args.run_id):
        parser.error("invalid run ID")
    out = Path(args.out_dir)
    out.mkdir(parents=True, exist_ok=False)
    tools = Path(__file__).parent
    lab = Lab(args.lab_directory)
    report = {"runId": args.run_id, "status": "STARTED", "liveSteamTest": False, "smoke": {}}
    try:
        if args.reuse_worker:
            for name, remote in (("DesktopWorker.ps1", r"C:\EtgmAgent\DesktopWorker.ps1"),
                                 ("WorkerSmoke.ps1", r"C:\EtgmAgent\tools\WorkerSmoke.ps1")):
                if lab.read(remote) != (tools / name).read_bytes():
                    raise RuntimeError("Existing worker source differs: " + name)
            inspection = require_success(lab.ps((tools / "InspectDesktop.ps1").read_text(encoding="utf-8")))
            info = json.loads(inspection["stdout"])
            if len(info["steam"]) != 1 or len(info["worker"]) != 1:
                raise RuntimeError("Expected existing worker and Steam session")
            report["installed"] = {"steamSessionId": info["steam"][0]["sessionId"], "reused": True}
        else:
            lab.put(tools / "DesktopWorker.ps1", r"C:\EtgmAgent\DesktopWorker.ps1")
            lab.put(tools / "WorkerSmoke.ps1", r"C:\EtgmAgent\tools\WorkerSmoke.ps1")
            installed = require_success(lab.ps((tools / "InstallDesktopWorker.ps1").read_text(encoding="utf-8")))
            report["installed"] = json.loads(installed["stdout"])
            print("WORKER_INSTALLED", installed["stdout"].strip(), flush=True)
        directory = "C:\\EtgmAgent\\tools\\" + args.run_id + "-pair"
        require_success(lab.ps("$null=New-Item -ItemType Directory -Path '" + directory + "'"))
        for file in Path(args.package).iterdir():
            if file.is_file():
                lab.put(file, directory + "\\" + file.name)
        report["guestPackage"] = directory
        inspect = require_success(lab.ps((tools / "InspectDesktop.ps1").read_text(encoding="utf-8")))
        report["inspection"] = json.loads(inspect["stdout"])
        heartbeat = report["inspection"].get("heartbeat", {})
        expected_session = report["installed"]["steamSessionId"]
        if heartbeat.get("sessionId") != expected_session or not heartbeat.get("steamRunning"):
            raise RuntimeError("Worker not confirmed in the Steam desktop session")
        hash_result = require_success(lab.ps("(Get-FileHash -LiteralPath '" + PWSH + "').Hash"))
        pwsh_hash = hash_result["stdout"].strip()
        for mode in ("ok", "fail", "timeout", "badhash"):
            job = {
                "executable": PWSH, "sha256": "0" * 64 if mode == "badhash" else pwsh_hash,
                "workingDirectory": r"C:\EtgmAgent\tools",
                "arguments": subprocess.list2cmdline(["-NoProfile", "-NonInteractive", "-File",
                    r"C:\EtgmAgent\tools\WorkerSmoke.ps1", "-Mode", "ok" if mode == "badhash" else mode]),
                "timeoutSeconds": 5 if mode == "timeout" else 30,
            }
            path = out / (mode + "-job.json")
            path.write_text(json.dumps(job), encoding="utf-8")
            lab.put(path, "C:\\EtgmAgent\\jobs\\" + args.run_id + "-" + mode + ".json")
        deadline = time.monotonic() + 65
        while time.monotonic() < deadline:
            for mode in ("ok", "fail", "timeout", "badhash"):
                if mode in report["smoke"]:
                    continue
                remote = "C:\\EtgmAgent\\results\\" + args.run_id + "-" + mode
                try:
                    data = lab.read(remote + ".json")
                except RuntimeError:
                    continue
                (out / (mode + "-result.json")).write_bytes(data)
                report["smoke"][mode] = json.loads(data)
                if mode != "badhash":
                    for suffix in ("stdout.txt", "stderr.txt"):
                        (out / (mode + "-" + suffix)).write_bytes(lab.read(remote + "." + suffix))
                print("WORKER_SMOKE", mode, report["smoke"][mode]["status"], flush=True)
            if len(report["smoke"]) == 4:
                break
            time.sleep(1)
        expected = {"ok": "EXITED_OK", "fail": "EXITED_ERROR", "timeout": "TIMEOUT", "badhash": "ERROR"}
        for mode, status in expected.items():
            actual = report["smoke"].get(mode, {})
            if actual.get("status") != status or actual.get("sessionId") != expected_session:
                raise RuntimeError("Unexpected smoke result: " + mode)
        if report["smoke"]["ok"].get("exitCode") != 0 or report["smoke"]["fail"].get("exitCode") != 7:
            raise RuntimeError("Exit code not preserved")
        if report["smoke"]["badhash"].get("error") != "Executable hash mismatch":
            raise RuntimeError("Bad hash was not rejected before launch")
        child = re.search(r"CHILD_PID=(\d+)", (out / "timeout-stdout.txt").read_text(encoding="utf-8-sig"))
        if not child:
            raise RuntimeError("Timeout child was not observed")
        check = require_success(lab.ps(
            "try{$p=[Diagnostics.Process]::GetProcessById(" + child[1] + ");"
            "@{exists=$true;name=$p.ProcessName;sessionId=$p.SessionId}|ConvertTo-Json -Compress}"
            "catch [ArgumentException] {'{\"exists\":false}'}"))
        report["timeoutChildAfter"] = json.loads(check["stdout"])
        if report["timeoutChildAfter"]["exists"]:
            raise RuntimeError("Timeout child still exists; inspect exact process before any cleanup")
        original = lab.read("C:\\EtgmAgent\\results\\" + args.run_id + "-ok.json")
        lab.put(out / "ok-job.json", "C:\\EtgmAgent\\jobs\\" + args.run_id + "-ok.json")
        time.sleep(2)
        duplicate = require_success(lab.ps(
            "@(Get-ChildItem -LiteralPath 'C:\\EtgmAgent\\rejected' -Filter '" +
            args.run_id + "-ok-*.json').Count"))
        if duplicate["stdout"].strip() != "1":
            raise RuntimeError("Duplicate task was not quarantined")
        if lab.read("C:\\EtgmAgent\\results\\" + args.run_id + "-ok.json") != original:
            raise RuntimeError("Duplicate task replaced original evidence")
        report["duplicatePreserved"] = True
        report["status"] = "PASS"
        print("WORKER_SMOKE_PASS", directory, flush=True)
    except Exception as error:
        report["status"] = "FAILED"
        report["error"] = str(error)
        raise
    finally:
        lab.close()
        (out / "worker-exercise.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
