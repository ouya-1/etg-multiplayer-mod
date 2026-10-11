"""Materialise the SpaceWar (AppID 480) Steam test host from the pinned Steamworks SDK.

Why this exists: the migration needs a second Steam environment whose app id is not the
game's, so the Steam network layer can be exercised without any EtG content and without
touching the retail install (decision m00933/m00934: keep 311690 working exactly as it
does today, run the Sockets/Lobby/P2P capability checks under 480).  The host is one
directory:

    testhost480/steam_api64.dll   -- the runtime from the pinned SDK, verified by hash
    testhost480/steam_appid.txt   -- "480", the app id that runtime resolves
    testhost480/HOST.txt          -- manifest: what was written, from where, verified how

The retail game directory is never modified: it keeps its own steam_api64.dll and its
311690 steam_appid.txt, and a host process chooses between the two by loading one dll
or the other.

Read/write scope: writes only inside --out-dir; reads the SDK zip (treated as read-only)
and nothing else.

Usage:
    py -3.13 tools/prepare_testhost480.py [--zip ZIP] [--out-dir DIR] [--app-id 480]
"""

import argparse
import datetime
import hashlib
import os
import sys
import zipfile

DEFAULT_SDK_ZIP = (
    r"G:\SteamLibrary\steamapps\common\Enter the Gungeon\官方 SDK\steamworks_sdk_165.zip"
)
# Pinned so a substituted or re-downloaded archive cannot silently change the host.
SDK_ZIP_SHA256 = "8c42792e09100988e31e3dc069de2eb1bc60702a0445bb37298ba0c54067c202"
DLL_MEMBER = "sdk/redistributable_bin/win64/steam_api64.dll"
DLL_SHA256 = "e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d"
DLL_SIZE = 319128

DEFAULT_OUT_DIR = os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "testhost480"
)


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for block in iter(lambda: handle.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def sha256_bytes(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--zip", default=DEFAULT_SDK_ZIP, help="pinned Steamworks SDK zip")
    parser.add_argument("--out-dir", default=DEFAULT_OUT_DIR)
    parser.add_argument("--app-id", type=int, default=480)
    args = parser.parse_args()

    if not os.path.isfile(args.zip):
        print("SDK zip not found: %s" % args.zip)
        return 2

    zip_digest = sha256_file(args.zip)
    if zip_digest != SDK_ZIP_SHA256:
        print("SDK zip hash mismatch:\n  expected %s\n  actual   %s"
              % (SDK_ZIP_SHA256, zip_digest))
        return 3

    with zipfile.ZipFile(args.zip) as archive:
        try:
            data = archive.read(DLL_MEMBER)
        except KeyError:
            print("member not present in zip: %s" % DLL_MEMBER)
            return 4

    digest = sha256_bytes(data)
    if digest != DLL_SHA256 or len(data) != DLL_SIZE:
        print("runtime dll mismatch:\n  expected size=%d sha256=%s\n  actual   size=%d sha256=%s"
              % (DLL_SIZE, DLL_SHA256, len(data), digest))
        return 5

    out_dir = os.path.abspath(args.out_dir)
    os.makedirs(out_dir, exist_ok=True)

    dll_path = os.path.join(out_dir, "steam_api64.dll")
    with open(dll_path, "wb") as handle:
        handle.write(data)

    app_id_path = os.path.join(out_dir, "steam_appid.txt")
    with open(app_id_path, "w", encoding="ascii", newline="\n") as handle:
        handle.write("%d\n" % args.app_id)

    now = datetime.datetime.utcnow().strftime("%Y-%m-%dT%H:%M:%SZ")
    manifest = [
        "SpaceWar (AppID %d) Steam test host" % args.app_id,
        "",
        "generated utc      : %s" % now,
        "generator          : tools/prepare_testhost480.py",
        "source archive     : %s" % args.zip,
        "source archive size: %d" % os.path.getsize(args.zip),
        "source archive hash: sha256 %s" % zip_digest,
        "archive member     : %s" % DLL_MEMBER,
        "",
        "steam_api64.dll    : size %d sha256 %s" % (len(data), digest),
        "steam_appid.txt    : %r" % ("%d\n" % args.app_id),
        "",
        "This directory is a separate Steam environment, not the game install.  The game",
        "keeps its own steam_api64.dll and its 311690 steam_appid.txt; a host process",
        "picks between the two by loading one dll or the other.  Regenerate with the",
        "script above after any SDK change; do not edit these files by hand.",
    ]
    manifest_path = os.path.join(out_dir, "HOST.txt")
    with open(manifest_path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(manifest) + "\n")

    print("test host ready: %s" % out_dir)
    print("  steam_api64.dll : size=%d sha256=%s" % (len(data), digest))
    print("  steam_appid.txt : %r" % ("%d\n" % args.app_id))
    print("  HOST.txt        : %s" % manifest_path)
    return 0


if __name__ == "__main__":
    sys.exit(main())
