"""Prepare host argv and a VM worker job; never submit or execute either."""
import argparse
import json
from pathlib import Path, PureWindowsPath
import re
import subprocess
import sys

from verify_pair_results import package_hashes, require


def steam_id(text):
    require(re.fullmatch(r"[0-9]{17}", text) is not None, "use individual SteamID64, not a login name")
    value = int(text)
    require(value >> 56 == 1 and (value >> 52) & 15 == 1
            and (value >> 32) & 0xFFFFF == 1 and value & 0xFFFFFFFF != 0, "invalid individual SteamID")
    return text


def prepare(package, host_id, guest_id, run_id, guest_directory, live=False, timeout=180, port=27841,
            cycles=1, bulk_datagrams=48):
    steam_id(host_id)
    steam_id(guest_id)
    require(host_id != guest_id, "two distinct SteamIDs required")
    require(re.fullmatch(r"[A-Za-z0-9_-]{1,64}", run_id) is not None, "invalid run ID")
    require(type(timeout) is int and 5 <= timeout <= 1800, "invalid timeout")
    require(type(port) is int and 1 <= port <= 65535, "invalid virtual port")
    require(type(cycles) is int and 1 <= cycles <= 5, "cycle count must be 1..5")
    require(type(bulk_datagrams) is int and 0 <= bulk_datagrams <= 256,
            "bulk datagram count must be 0..256")
    guest = PureWindowsPath(guest_directory)
    trusted = PureWindowsPath(r"C:\EtgmAgent\tools")
    require(guest.is_absolute() and ".." not in guest.parts and trusted in guest.parents
            and not any('"' in p or ":" in p for p in guest.parts[1:]), "guest package must be a child of C:\\EtgmAgent\\tools")
    hashes = package_hashes(package)
    root = Path(package).resolve()
    mode = "live" if live else "preflight"
    host_out = root.parent / (run_id + "-host-" + mode)
    guest_out = PureWindowsPath(r"C:\EtgmAgent\results") / (run_id + "-join-" + mode)

    def args(role, local, remote, output, network):
        values = ["--role", role, "--local-id", local, "--remote-id", remote,
                  "--run-id", run_id, "--out", str(output), "--network", network,
                  "--virtual-port", str(port), "--timeout-seconds", str(timeout),
                  "--cycles", str(cycles), "--bulk-datagrams", str(bulk_datagrams)]
        return values + (["--live"] if live else [])

    host_args = args("host", host_id, guest_id, host_out, "host-LAN")
    guest_args = args("join", guest_id, host_id, guest_out, "user-mode NAT")
    return {
        "host-command.json": {
            "executable": str(root / "SteamPairHost.exe"), "sha256": hashes["SteamPairHost.exe"],
            "workingDirectory": str(root), "argv": host_args,
            "arguments": subprocess.list2cmdline(host_args), "timeoutSeconds": timeout + 30,
        },
        "guest-job.json": {
            "executable": str(guest / "SteamPairHost.exe"), "sha256": hashes["SteamPairHost.exe"],
            "workingDirectory": str(guest), "arguments": subprocess.list2cmdline(guest_args),
            "timeoutSeconds": timeout + 30,
        },
        "plan.json": {
            "schema": 1, "runId": run_id, "mode": mode, "submitted": False, "cycles": cycles,
            "bulkDatagrams": bulk_datagrams,
            "hostResult": str(host_out / "result.json"), "guestResult": str(guest_out / "result.json"),
            "guestPackageDirectory": str(guest),
            "limits": "Preflight READY and worker exit 0 are not live network PASS. Validate both endpoint reports.",
            "prerequisites": [
                "Windows installed; QGA and interactive worker verified",
                "distinct Steam users logged in, both in their worker's nonzero desktop session",
                "identical package copied to guestPackageDirectory and hashes verified",
                "confirm no conflict with a currently running Steam game before live start",
            ],
        },
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", required=True)
    parser.add_argument("--host-id", required=True)
    parser.add_argument("--guest-id", required=True)
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--guest-directory", required=True)
    parser.add_argument("--out-dir", required=True)
    parser.add_argument("--live", action="store_true", help="generate live arguments only; still does not execute")
    parser.add_argument("--timeout-seconds", type=int, default=180)
    parser.add_argument("--virtual-port", type=int, default=27841)
    parser.add_argument("--cycles", type=int, default=1,
                        help="live reconnect cycles: 1..5, both endpoints must agree")
    parser.add_argument("--bulk-datagrams", type=int, default=48,
                        help="tracker/governor bulk phase datagrams per cycle: 0 disables, 0..256")
    args = parser.parse_args()
    try:
        documents = prepare(args.package, args.host_id, args.guest_id, args.run_id,
                            args.guest_directory, args.live, args.timeout_seconds, args.virtual_port,
                            args.cycles, args.bulk_datagrams)
        output = Path(args.out_dir)
        output.mkdir(parents=True, exist_ok=False)
        for name, document in documents.items():
            with (output / name).open("x", encoding="utf-8") as stream:
                json.dump(document, stream, indent=2)
                stream.write("\n")
    except (OSError, ValueError, TypeError) as error:
        print(str(error), file=sys.stderr)
        return 1
    print("STEAM_PAIR_JOBS_PREPARED " + str(output.resolve()) + " submitted=false")
    return 0


if __name__ == "__main__":
    sys.exit(main())
