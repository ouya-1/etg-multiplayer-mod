"""Bounded local/guest pair run. Defaults to loader preflight; --live enables real Steam traffic."""
import argparse
import json
from pathlib import Path
import subprocess
import time
import winreg

from deploy_guest_package import deploy
from guest_lab import Lab, require_success
from prepare_pair_jobs import prepare
from verify_pair_results import package_hashes, read_json, verify


def local_steam():
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam\ActiveProcess") as key:
        account = winreg.QueryValueEx(key, "ActiveUser")[0]
        pid = winreg.QueryValueEx(key, "pid")[0]
    if not account or not pid:
        raise ValueError("Local Steam does not expose an active user/process")
    running = []
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam\Apps") as apps:
        index = 0
        while True:
            try:
                name = winreg.EnumKey(apps, index)
            except OSError:
                break
            index += 1
            with winreg.OpenKey(apps, name) as key:
                try:
                    if winreg.QueryValueEx(key, "Running")[0]:
                        running.append(name)
                except FileNotFoundError:
                    pass
    return {"expectedSteamId": str(76561197960265728 + account), "pid": pid, "runningAppIds": running}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lab-directory", required=True)
    parser.add_argument("--package", required=True)
    parser.add_argument("--guest-directory", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--out-dir", required=True)
    parser.add_argument("--timeout", type=int, default=90)
    parser.add_argument("--cycles", type=int, default=1, help="live reconnect cycles: 1..5")
    parser.add_argument("--bulk-datagrams", type=int, default=48,
                        help="tracker/governor bulk phase datagrams per cycle: 0 disables, 0..256")
    parser.add_argument("--deploy", action="store_true",
                        help="upload the whole package to the guest directory before the run")
    parser.add_argument("--live", action="store_true")
    args = parser.parse_args()
    hashes = package_hashes(args.package)
    host = local_steam()
    lab = Lab(args.lab_directory)
    process = None
    output = Path(args.out_dir)
    output.mkdir(parents=True, exist_ok=False)
    report = {"runId": args.run_id, "live": args.live, "status": "STARTED"}
    try:
        state = require_success(lab.ps((Path(__file__).parent / "InspectDesktop.ps1").read_text(encoding="utf-8")))
        guest = json.loads(state["stdout"])
        if len(guest["steam"]) != 1:
            raise ValueError("Expected exactly one guest Steam desktop")
        steam = guest["steam"][0]
        heartbeat = guest.get("heartbeat", {})
        if heartbeat.get("sessionId") != steam["sessionId"] or not heartbeat.get("steamRunning"):
            raise ValueError("Worker/Steam desktop mismatch")
        if host["runningAppIds"] or steam["runningAppIds"]:
            raise ValueError("Another Steam app is running; do not interrupt it")
        report["readiness"] = {"host": host, "guest": guest}
        documents = prepare(args.package, host["expectedSteamId"], steam["expectedSteamId"],
                            args.run_id, args.guest_directory, args.live, args.timeout,
                            cycles=args.cycles, bulk_datagrams=args.bulk_datagrams)
        for name, document in documents.items():
            (output / name).write_text(json.dumps(document, indent=2) + "\n", encoding="utf-8")
        if args.deploy:
            report["deploy"] = deploy(lab, args.package, args.guest_directory)
        for name, expected in hashes.items():
            actual = require_success(lab.ps("(Get-FileHash -LiteralPath '" +
                args.guest_directory.replace("'", "''") + "\\" + name + "').Hash"))
            if actual["stdout"].strip().lower() != expected:
                raise ValueError("Guest package differs: " + name)
        command = documents["host-command.json"]
        if Path(documents["plan.json"]["hostResult"]).parent.exists():
            raise ValueError("Existing host result directory")
        with (output / "host-stdout.txt").open("xb") as stdout, (output / "host-stderr.txt").open("xb") as stderr:
            process = subprocess.Popen([command["executable"]] + command["argv"], cwd=command["workingDirectory"],
                stdout=stdout, stderr=stderr, creationflags=subprocess.CREATE_NO_WINDOW)
            report["hostPid"] = process.pid
            job_id = args.run_id + "-pair"
            lab.put(output / "guest-job.json", "C:\\EtgmAgent\\jobs\\" + job_id + ".json")
            print("PAIR_STARTED", args.run_id, "live=" + str(args.live), flush=True)
            deadline = time.monotonic() + args.timeout + 50
            worker = None
            while time.monotonic() < deadline:
                if worker is None:
                    try:
                        data = lab.read("C:\\EtgmAgent\\results\\" + job_id + ".json")
                    except RuntimeError:
                        pass
                    else:
                        (output / "guest-worker-result.json").write_bytes(data)
                        worker = json.loads(data)
                        print("GUEST_COMMAND_FINISHED", worker.get("status"), worker.get("exitCode"), flush=True)
                if process.poll() is not None and worker is not None:
                    break
                time.sleep(1)
            if process.poll() is None:
                process.kill()
                process.wait(timeout=10)
                raise TimeoutError("Local pair watchdog expired")
            if worker is None:
                raise TimeoutError("No final guest worker report")
            report["hostExitCode"] = process.returncode
            report["worker"] = worker
        for suffix in ("stdout.txt", "stderr.txt"):
            (output / ("guest-" + suffix)).write_bytes(lab.read("C:\\EtgmAgent\\results\\" + job_id + "." + suffix))
        plan = documents["plan.json"]
        guest_result = lab.read(plan["guestResult"])
        (output / "join-result.json").write_bytes(guest_result)
        (output / "join-events.jsonl").write_bytes(lab.read(plan["guestResult"].rsplit("\\", 1)[0] + "\\events.jsonl"))
        host_report = read_json(plan["hostResult"])
        join_report = json.loads(guest_result)
        report["endpoints"] = {"host": host_report, "join": join_report}
        if process.returncode != 0 or worker.get("status") != "EXITED_OK" or worker.get("exitCode") != 0:
            raise ValueError("One or both endpoint commands failed; inspect reports")
        if args.live:
            report["verification"] = verify(host_report, join_report, args.run_id, hashes)
            report["status"] = "PASS"
        else:
            for endpoint in (host_report, join_report):
                if endpoint.get("status") != "READY" or endpoint.get("live") is not False or not endpoint.get("cleanupOk"):
                    raise ValueError("Preflight not ready")
            report["status"] = "READY"
        print("PAIR_RESULT", report["status"], flush=True)
    except Exception as error:
        report["status"] = "FAILED"
        report["error"] = str(error)
        print("PAIR_RESULT FAILED", str(error), flush=True)
    finally:
        if process is not None and process.poll() is None:
            process.kill()
            process.wait(timeout=10)
        lab.close()
        (output / "pair-run.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return 0 if report["status"] in ("READY", "PASS") else 1


if __name__ == "__main__":
    raise SystemExit(main())
