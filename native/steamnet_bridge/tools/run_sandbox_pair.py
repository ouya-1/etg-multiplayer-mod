"""Bounded same-PC Windows Sandbox pair run; preflight by default, --live sends Steam traffic."""
import argparse
import json
from pathlib import Path, PureWindowsPath
import shutil
import subprocess
import uuid

from prepare_pair_jobs import prepare
from run_guest_pair import local_steam
from verify_pair_results import file_hash, package_hashes, read_json, require, verify


def set_arg(values, key, value):
    values[values.index(key) + 1] = str(value)


def commands(package, host_id, guest_id, run_id, host_out, live=False, timeout=90, cycles=1, bulk_datagrams=48):
    # Reuse all established identity/run/timeout/port/cycle/package validation, without weakening VM guards.
    docs = prepare(package, host_id, guest_id, run_id, r"C:\EtgmAgent\tools\sandbox480",
                   live, timeout, cycles=cycles, bulk_datagrams=bulk_datagrams)
    host = docs["host-command.json"]
    set_arg(host["argv"], "--out", host_out)
    set_arg(host["argv"], "--network", "same-PC Windows host")
    host["arguments"] = subprocess.list2cmdline(host["argv"])
    guest_argv = list(host["argv"])
    guest_out = PureWindowsPath(r"C:\EtgmOutput") / run_id / "join"
    for key, value in (("--role", "join"), ("--local-id", guest_id), ("--remote-id", host_id),
                       ("--out", guest_out), ("--network", "same-PC Windows Sandbox default switch")):
        set_arg(guest_argv, key, value)
    guest = {"executable": r"C:\EtgmPair\SteamPairHost.exe", "workingDirectory": r"C:\EtgmPair",
             "sha256": host["sha256"], "arguments": subprocess.list2cmdline(guest_argv),
             "timeoutSeconds": timeout + 30}
    return host, guest


def cli(arguments, timeout=30):
    result = subprocess.run(["wsb.exe"] + arguments + ["--raw"], capture_output=True,
                            encoding="utf-8-sig", errors="replace", timeout=timeout)
    require(result.returncode == 0, "Windows Sandbox CLI failed; no account information is printed")
    return json.loads(result.stdout)


def save(path, value):
    with path.open("x", encoding="utf-8") as stream:
        json.dump(value, stream, indent=2)
        stream.write("\n")


def run(root, sandbox_id, run_id, live=False, timeout=90, cycles=1, bulk_datagrams=48):
    tools = Path(__file__).resolve().parent
    root = Path(root).resolve()
    allowed = tools.parents[2] / "build" / "next-round"
    require(root != allowed and allowed in root.parents, "Sandbox evidence root is outside build/next-round")
    uuid.UUID(sandbox_id)
    # Validate run_id before it is used in any path; prepare validates the full contract later.
    import re
    require(re.fullmatch(r"[A-Za-z0-9_-]{1,64}", run_id) is not None, "invalid run ID")
    require(root.joinpath("input", "sandbox-marker.txt").read_text().strip() == root.name, "wrong sandbox marker")
    prep = read_json(root / "preparation.json")
    require(prep.get("readOnlyInput") == str(root / "input") and prep.get("writableOutput") == str(root / "output"),
            "sandbox mapping differs from the prepared root")
    package = root / "input" / "package"
    hashes = package_hashes(package)
    out = root / "runs" / run_id
    out.mkdir(parents=True, exist_ok=False)
    tool_hashes = {}
    for name in ("run_sandbox_pair.py", "Sandbox480Pair.ps1", "Sandbox480Status.ps1"):
        shutil.copyfile(tools / name, out / name)
        tool_hashes[name] = file_hash(out / name)
    report = {"runId": run_id, "live": live, "status": "STARTED", "samePhysicalPc": True,
              "productVerified": False, "sandboxId": sandbox_id, "toolHashes": tool_hashes}
    host_process = None
    guest_process = None
    try:
        environments = cli(["list"])["WindowsSandboxEnvironments"]
        require(any(e.get("Id") == sandbox_id for e in environments), "selected sandbox is not running")
        result = cli(["exec", "--id", sandbox_id, "--run-as", "ExistingLogin", "--command",
                      r"powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\EtgmInput\Sandbox480Status.ps1"])
        require(result.get("ExitCode") == 0, "guest readiness command failed")
        ready = read_json(root / "output" / "steam-readiness.json")
        require(ready.get("sandboxMarker") == root.name, "CLI targeted a different sandbox mapping")
        require(ready.get("status") == "READY_FOR_PAIR" and ready.get("hasActiveAccount") is True
                and ready.get("sameSession") is True and ready.get("runningAppIds") == [],
                "sandbox Steam update/login is incomplete or another app is running")
        host_state = local_steam()
        require(host_state["runningAppIds"] == [], "host has another Steam app running; leaving it untouched")
        host_command, guest_job = commands(package, host_state["expectedSteamId"], ready["expectedSteamId"],
                                          run_id, out / "host", live, timeout, cycles, bulk_datagrams)
        require(not (root / "output" / run_id).exists(), "preserving existing guest evidence")
        save(out / "host-command.json", host_command)
        save(out / "guest-job.json", guest_job)
        jobs = root / "input" / "jobs"
        jobs.mkdir(exist_ok=True)
        save(jobs / (run_id + ".json"), guest_job)
        launcher = root / "input" / "Sandbox480Pair.ps1"
        if launcher.exists():
            require(file_hash(launcher) == file_hash(tools / "Sandbox480Pair.ps1"),
                    "mapped launcher differs from reviewed source; preserving it")
        else:
            shutil.copyfile(tools / "Sandbox480Pair.ps1", launcher)
        # Reports contain runtime SteamIDs for binding verification, never login credentials; stdout stays redacted.
        with (out / "host-stdout.txt").open("xb") as stdout, (out / "host-stderr.txt").open("xb") as stderr:
            host_process = subprocess.Popen([host_command["executable"]] + host_command["argv"],
                cwd=host_command["workingDirectory"], stdout=stdout, stderr=stderr,
                creationflags=subprocess.CREATE_NO_WINDOW)
            report["hostPid"] = host_process.pid
            command = (r"powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\EtgmInput\Sandbox480Pair.ps1 -RunId "
                       + run_id)
            guest_process = subprocess.Popen(["wsb.exe", "exec", "--id", sandbox_id, "--run-as", "ExistingLogin",
                "--command", command, "--raw"], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
            guest_stdout, guest_stderr = guest_process.communicate(timeout=timeout + 50)
            (out / "guest-cli-stdout.txt").write_bytes(guest_stdout)
            (out / "guest-cli-stderr.txt").write_bytes(guest_stderr)
            require(guest_process.returncode == 0 and json.loads(guest_stdout.decode("utf-8-sig")).get("ExitCode") == 0,
                    "guest pair command failed; inspect local evidence")
            host_process.wait(timeout=20)
            report["hostExitCode"] = host_process.returncode
        worker = read_json(root / "output" / run_id / "worker-result.json")
        require(worker.get("status") == "EXITED_OK" and worker.get("exitCode") == 0, "guest test process did not pass")
        require(host_process.returncode == 0, "host test process did not pass")
        host_report = read_json(out / "host" / "result.json")
        join_report = read_json(root / "output" / run_id / "join" / "result.json")
        report["endpoints"] = {"host": host_report, "join": join_report}
        if live:
            report["verification"] = verify(host_report, join_report, run_id, hashes)
            report["status"] = "PASS"
        else:
            for endpoint in (host_report, join_report):
                require(endpoint.get("status") == "READY" and endpoint.get("live") is False
                        and endpoint.get("cleanupOk") is True, "preflight was not ready")
            report["status"] = "READY"
    except Exception as error:
        report["status"] = "BLOCKED_OR_FAILED"
        report["errorType"] = type(error).__name__
        report["error"] = str(error)
    finally:
        # The guest launcher has its own watchdog. Never stop Steam or dispose the user's sandbox here.
        for process in (host_process, guest_process):
            if process is not None and process.poll() is None:
                process.kill()
                process.wait(timeout=10)
        save(out / "pair-run.json", report)
    print("SANDBOX_PAIR", report["status"], "live=" + str(live), "evidence=" + str(out))
    return 0 if report["status"] in ("READY", "PASS") else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sandbox-root", required=True)
    parser.add_argument("--sandbox-id", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--live", action="store_true")
    parser.add_argument("--timeout", type=int, default=90)
    parser.add_argument("--cycles", type=int, default=1)
    parser.add_argument("--bulk-datagrams", type=int, default=48)
    args = parser.parse_args()
    raise SystemExit(run(args.sandbox_root, args.sandbox_id, args.run_id, args.live,
                         args.timeout, args.cycles, args.bulk_datagrams))
