"""Credential-free CLI for the Mod-bundled NAS/QGA lab (no external code import)."""
import argparse
import base64
import importlib
import json
from pathlib import Path, PureWindowsPath
import sys
import uuid

from inspect_steam_guest import run_native

PWSH = r"C:\EtgmAgent\tools\pwsh\pwsh.exe"


BUNDLED_LAB = Path(__file__).resolve().parent / 'steam_nas_lab'


class Lab:
    def __init__(self, directory=None):
        if directory is not None and Path(directory).resolve() != BUNDLED_LAB:
            raise ValueError('External lab directories are no longer used; omit --lab-directory')
        from steam_nas_lab import nasctl, secrets_store
        self.nas = nasctl
        if self.nas.HOST != "192.168.5.4" or self.nas.DOMAIN != "etgm-steam-win11":
            raise ValueError("Unexpected lab target")
        self.password = secrets_store.load()["nasPassword"]
        self.client = self.nas.connect(self.password)

    def close(self):
        self.client.close()

    def qga(self, request):
        return self.nas.qga(self.client, self.password, request)

    def native(self, executable, arguments, timeout=90):
        return run_native(self.qga, executable, arguments, timeout)

    def ps(self, script, timeout=90, executable=PWSH):
        prefix = (
            "$ErrorActionPreference='Stop';"
            "$PSModuleAutoLoadingPreference='None';"
            "Import-Module Microsoft.PowerShell.Management,Microsoft.PowerShell.Utility,"
            "Microsoft.PowerShell.Security;"
            "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false);"
            "if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required'};"
        )
        encoded = base64.b64encode((prefix + script).encode("utf-16-le")).decode()
        return self.native(executable, ["-NoProfile", "-NonInteractive", "-EncodedCommand", encoded], timeout)

    def put(self, source, destination):
        # QGA does not support exclusive-open modes. Publish with a no-replace move.
        temporary = destination + ".upload-" + uuid.uuid4().hex
        handle = self.qga({"execute": "guest-file-open",
                           "arguments": {"path": temporary, "mode": "wb"}})
        try:
            with Path(source).open("rb") as stream:
                while data := stream.read(49152):
                    result = self.qga({"execute": "guest-file-write", "arguments": {
                        "handle": handle, "buf-b64": base64.b64encode(data).decode()}})
                    if result["count"] != len(data):
                        raise OSError("Short guest write")
            self.qga({"execute": "guest-file-flush", "arguments": {"handle": handle}})
        finally:
            self.qga({"execute": "guest-file-close", "arguments": {"handle": handle}})
        quote = lambda text: "'" + text.replace("'", "''") + "'"
        require_success(self.ps("[IO.File]::Move(" + quote(temporary) + "," + quote(destination) + ")"))

    def read(self, path):
        handle = self.qga({"execute": "guest-file-open", "arguments": {"path": path, "mode": "rb"}})
        data = bytearray()
        try:
            while True:
                block = self.qga({"execute": "guest-file-read", "arguments": {"handle": handle, "count": 49152}})
                data.extend(base64.b64decode(block.get("buf-b64", "")))
                if block.get("eof"):
                    return bytes(data)
                if not block.get("count"):
                    raise OSError("Zero-length guest read before EOF")
        finally:
            self.qga({"execute": "guest-file-close", "arguments": {"handle": handle}})


def require_success(result):
    if result.get("pending") or result.get("exitCode") != 0:
        raise RuntimeError(json.dumps(result, ensure_ascii=True))
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lab-directory", help="optional bundled helper directory; omit normally")
    sub = parser.add_subparsers(dest="operation", required=True)
    ps = sub.add_parser("ps")
    ps.add_argument("--script", required=True)
    ps.add_argument("--timeout", type=int, default=90)
    get = sub.add_parser("get")
    get.add_argument("--remote", required=True)
    get.add_argument("--out", required=True)
    put = sub.add_parser("put")
    put.add_argument("--local", required=True)
    put.add_argument("--remote", required=True)
    stage = sub.add_parser("stage")
    stage.add_argument("--package", required=True)
    stage.add_argument("--directory", required=True)
    args = parser.parse_args()
    lab = Lab(args.lab_directory)
    try:
        if args.operation == "ps":
            result = lab.ps(Path(args.script).read_text(encoding="utf-8-sig"), args.timeout)
            print(json.dumps(result, ensure_ascii=True))
            return 0 if result.get("exitCode") == 0 and not result.get("pending") else 2
        if args.operation == "get":
            data = lab.read(args.remote)
            with Path(args.out).open("xb") as stream:
                stream.write(data)
            print("GUEST_FILE_RECEIVED", args.out, len(data))
        if args.operation == "put":
            lab.put(args.local, args.remote)
            print("GUEST_FILE_SENT", args.remote)
        if args.operation == "stage":
            from verify_pair_results import package_hashes
            hashes = package_hashes(args.package)
            directory = PureWindowsPath(args.directory)
            if (not directory.is_absolute() or ".." in directory.parts or
                    PureWindowsPath(r"C:\EtgmAgent\tools") not in directory.parents):
                raise ValueError("Stage target must be a new child of C:\\EtgmAgent\\tools")
            require_success(lab.ps("$null=New-Item -ItemType Directory -Path '" +
                                   str(directory).replace("'", "''") + "'"))
            for name in list(hashes) + ["package.json"]:
                lab.put(Path(args.package) / name, str(directory / name))
            print("GUEST_PACKAGE_STAGED", str(directory))
    finally:
        lab.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
