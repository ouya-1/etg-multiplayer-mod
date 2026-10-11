"""Run the diagnostic probe against one Steam host and archive the evidence.

A "host" is a directory holding a steam_api64.dll and the steam_appid.txt that runtime
will resolve.  Two hosts matter to this project, and a saved transcript must say which
one produced it:

    the retail game directory   steam_appid.txt = 311690   the production path
    the SpaceWar test host      steam_appid.txt = 480      the decoupled test path

The probe prints its own checks; this wrapper frames that output with the identity of
the host and of every binary involved (path, size, sha256), so the evidence file is
self-contained and cannot be confused with the other host's run.

Read-only with respect to the game: it starts one short-lived process and writes only
the --out file.

Usage:
    py -3.13 tools/run_probe_host.py --steam-dir DIR [--bridge DLL] [--probe EXE]
                                     [--expect-app-id 480] [--expect-steam-id ID]
                                     [--out FILE]
"""

import argparse
import datetime
import hashlib
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
BRIDGE_ROOT = os.path.dirname(HERE)
DEFAULT_BRIDGE = os.path.join(BRIDGE_ROOT, "build", "x64", "Release", "etgm_steamnet_bridge.dll")
DEFAULT_PROBE = os.path.join(BRIDGE_ROOT, "build", "x64", "Release", "etgm_bridge_probe.exe")


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for block in iter(lambda: handle.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def read_app_id_file(steam_dir):
    path = os.path.join(steam_dir, "steam_appid.txt")
    if not os.path.isfile(path):
        return None
    with open(path, "rb") as handle:
        return handle.read(64).decode("utf-8-sig", "replace").strip()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--steam-dir", required=True,
                        help="directory holding steam_api64.dll and steam_appid.txt")
    parser.add_argument("--bridge", default=DEFAULT_BRIDGE)
    parser.add_argument("--probe", default=DEFAULT_PROBE)
    parser.add_argument("--expect-app-id", type=int, default=None,
                        help="fail before running if steam_appid.txt says something else")
    parser.add_argument("--expect-steam-id", type=int, default=0)
    parser.add_argument("--out", default=None)
    args = parser.parse_args()

    steam_dir = os.path.abspath(args.steam_dir)
    dll = os.path.join(steam_dir, "steam_api64.dll")
    app_id_path = os.path.join(steam_dir, "steam_appid.txt")
    probe = os.path.abspath(args.probe)
    bridge = os.path.abspath(args.bridge)

    for path, what in ((dll, "steam_api64.dll"), (app_id_path, "steam_appid.txt"),
                       (bridge, "bridge dll"), (probe, "probe exe")):
        if not os.path.isfile(path):
            print("missing %s: %s" % (what, path))
            return 6

    app_id_text = read_app_id_file(steam_dir)
    if args.expect_app_id is not None and app_id_text != str(args.expect_app_id):
        print("steam_appid.txt says %r, expected %d" % (app_id_text, args.expect_app_id))
        return 6

    command = [probe, bridge, dll]
    # The probe cross-checks the app id the runtime itself reports, but only when the
    # position of the optional SteamID slot is filled, so pad it with 0 ("no cross-check").
    if args.expect_steam_id or args.expect_app_id is not None:
        command.append(str(args.expect_steam_id))
    if args.expect_app_id is not None:
        command.extend(["--expect-app-id", str(args.expect_app_id)])

    completed = subprocess.run(command, capture_output=True, text=True,
                               encoding="utf-8", errors="replace")
    output = (completed.stdout or "") + (completed.stderr or "")

    lines = []
    lines.append("steam host probe evidence")
    lines.append("utc: %s" % datetime.datetime.utcnow().strftime("%Y-%m-%dT%H:%M:%SZ"))
    lines.append("steam dir: %s" % steam_dir)
    lines.append("steam_appid.txt: %r" % app_id_text)
    for label, path in (("steam_api64.dll", dll), ("bridge dll", bridge), ("probe exe", probe)):
        lines.append("%s: size=%d sha256=%s"
                     % (label, os.path.getsize(path), sha256_file(path)))
    lines.append("command: %s" % " ".join(command))
    lines.append("exit code: %d" % completed.returncode)
    lines.append("--- probe output ---")
    lines.append(output.rstrip("\n"))
    text = "\n".join(lines) + "\n"

    out = args.out
    if not out:
        stamp = datetime.datetime.utcnow().strftime("%Y%m%d-%H%M%S")
        out = os.path.join(BRIDGE_ROOT, "build", "evidence",
                           "probe-host-%s-%s.txt" % (app_id_text or "unknown", stamp))
    out = os.path.abspath(out)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)

    summary = [line for line in output.splitlines() if line.startswith("== summary:")]
    print("evidence: %s" % out)
    print("steam_appid.txt=%r exit=%d %s"
          % (app_id_text, completed.returncode,
             summary[-1] if summary else "(no summary line in the probe output)"))
    return completed.returncode


if __name__ == "__main__":
    sys.exit(main())
