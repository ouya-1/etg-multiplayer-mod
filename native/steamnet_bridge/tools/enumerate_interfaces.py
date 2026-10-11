"""Ask a Steam runtime which interface versions it actually serves, and which app id it
resolved.

Why this exists: the project vendors interface headers, and a header declares the
version string its build targets.  Which versions the *running* Steam client serves is
not knowable from any header -- it depends on the installed client and on the
steam_api64.dll the host loaded.  Guessing is forbidden by the migration plan, so this
tool measures instead: it asks ISteamClient::GetISteamGenericInterface for a list of
candidate version strings and reports which ones come back non-NULL.

Two hosts matter to this project and the tool must answer for both:

    the retail game directory   steam_appid.txt = 311690   the production path
    the SpaceWar test host      steam_appid.txt = 480      the decoupled test path

They differ in which steam_api64.dll is loaded (the game ships its own, the test host
uses the one from the pinned Steamworks SDK) and in the app id the file names, so the
report starts with the host identity: dll name, size, sha256, the app id file, the app
id the runtime itself reports, and which init entry point answered.

Read-only with respect to Steam state: it calls SteamAPI_Init / Shutdown in its own
short-lived process (exactly what the diagnostic probe host does) and never touches the
game, the mod, or any save data.  It does not use the legacy ISteamNetworking path.

Usage:
    python enumerate_interfaces.py [--steam-dir DIR] [--out FILE]
"""

import argparse
import ctypes
import datetime
import hashlib
import os
import sys

DEFAULT_STEAM_DIR = r"G:\SteamLibrary\steamapps\common\Enter the Gungeon"

# Families worth asking about.  The numbers are deliberately dense around the versions
# this project is considering; the point is to learn the boundary, not to guess a name.
# SteamUtils carries the app id; SteamMatchMaking is what a Lobby check needs on the
# 480 host; the networking families are what the migration itself needs.
FAMILIES = {
    "SteamClient": (15, 20),
    "SteamUser": (18, 24),
    "SteamUtils": (1, 15),
    "SteamMatchMaking": (1, 12),
    "SteamNetworking": (1, 8),
    "SteamNetworkingMessages": (1, 5),
    "SteamNetworkingSockets": (1, 20),
    "SteamNetworkingUtils": (1, 8),
}

UTILS_VERSIONS = ("SteamUtils011", "SteamUtils010", "SteamUtils009")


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


def load(steam_dir):
    if not steam_dir or not os.path.isdir(steam_dir):
        raise SystemExit("steam dir not found: %r" % steam_dir)
    dll = os.path.join(steam_dir, "steam_api64.dll")
    if not os.path.isfile(dll):
        raise SystemExit("steam_api64.dll not found in %r" % steam_dir)

    # SteamAPI_Init locates steam_appid.txt through the working directory, and the
    # runtime resolves its own dependencies from the game directory.
    ctypes.windll.kernel32.SetDllDirectoryW(steam_dir)
    os.chdir(steam_dir)
    try:
        return ctypes.CDLL(dll)
    except OSError as error:
        raise SystemExit("cannot load %s (%s) -- a 64-bit runtime needs a 64-bit "
                         "interpreter, so run this with: py -3.13" % (dll, error))


def init_runtime(lib, out_lines):
    """Initialise through whichever entry point this runtime actually exports.

    The retail runtime exports the classic bool SteamAPI_Init(); the SDK's own
    redistributable exports SteamAPI_InitFlat() instead, because the header form of
    SteamAPI_Init() is inline and therefore lives in the host binary, not in the DLL.
    Both hosts have to work, so try them in order and report which one answered.
    """
    entry = getattr(lib, "SteamAPI_Init", None)
    if entry is not None:
        entry.restype = ctypes.c_bool
        entry.argtypes = []
        if entry():
            out_lines.append("init: SteamAPI_Init() => OK")
            return "SteamAPI_Init"
        out_lines.append("init: SteamAPI_Init() => failed")
    else:
        out_lines.append("init: SteamAPI_Init not exported by this runtime")

    entry = getattr(lib, "SteamAPI_InitFlat", None)
    if entry is not None:
        entry.restype = ctypes.c_int32
        entry.argtypes = [ctypes.c_char_p]
        message = ctypes.create_string_buffer(1024)
        result = entry(message)
        text = message.value.decode("utf-8", "replace")
        if result == 0:
            out_lines.append("init: SteamAPI_InitFlat() => OK (0)")
            return "SteamAPI_InitFlat"
        out_lines.append("init: SteamAPI_InitFlat() => %d %s" % (result, text))
    else:
        out_lines.append("init: SteamAPI_InitFlat not exported by this runtime")

    entry = getattr(lib, "SteamAPI_InitSafe", None)
    if entry is not None:
        entry.restype = ctypes.c_bool
        entry.argtypes = []
        if entry():
            out_lines.append("init: SteamAPI_InitSafe() => OK")
            return "SteamAPI_InitSafe"
        out_lines.append("init: SteamAPI_InitSafe() => failed")
    else:
        out_lines.append("init: SteamAPI_InitSafe not exported by this runtime")

    return None


def bind(lib):
    fns = {}
    lib.SteamAPI_Shutdown.restype = None
    fns["shutdown"] = lib.SteamAPI_Shutdown

    lib.SteamAPI_GetHSteamUser.restype = ctypes.c_int32
    lib.SteamAPI_GetHSteamUser.argtypes = []
    fns["user"] = lib.SteamAPI_GetHSteamUser

    lib.SteamAPI_GetHSteamPipe.restype = ctypes.c_int32
    lib.SteamAPI_GetHSteamPipe.argtypes = []
    fns["pipe"] = lib.SteamAPI_GetHSteamPipe

    lib.SteamClient.restype = ctypes.c_void_p
    lib.SteamClient.argtypes = []
    fns["client"] = lib.SteamClient

    generic = lib.SteamAPI_ISteamClient_GetISteamGenericInterface
    generic.restype = ctypes.c_void_p
    generic.argtypes = [ctypes.c_void_p, ctypes.c_int32, ctypes.c_int32, ctypes.c_char_p]
    fns["generic"] = generic

    # The flat wrappers around the utils vtable exist on both runtimes and are how the
    # app id is read without compiling against a header.
    fns["get_utils"] = getattr(lib, "SteamAPI_ISteamClient_GetISteamUtils", None)
    if fns["get_utils"] is not None:
        fns["get_utils"].restype = ctypes.c_void_p
        fns["get_utils"].argtypes = [ctypes.c_void_p, ctypes.c_int32, ctypes.c_char_p]
    fns["app_id"] = getattr(lib, "SteamAPI_ISteamUtils_GetAppID", None)
    if fns["app_id"] is not None:
        fns["app_id"].restype = ctypes.c_uint32
        fns["app_id"].argtypes = [ctypes.c_void_p]
    return fns


def read_app_id(fns, out_lines):
    client = fns["client"]()
    pipe = fns["pipe"]()
    getter = fns.get("get_utils")
    reader = fns.get("app_id")
    if not client or getter is None or reader is None:
        out_lines.append("app id: the runtime does not expose the utils accessor by name")
        return None

    # Ask for every utils version the runtime serves, not just the newest: the vtable is
    # versioned, and an old runtime answering a new version string would hand back an
    # object whose slots are not what the caller's header says.  Printing each one makes
    # that failure visible instead of silent.
    first = None
    for number in range(1, 16):
        version = "SteamUtils%03d" % number
        utils = getter(client, pipe, version.encode("ascii"))
        if not utils:
            continue
        app_id = reader(utils)
        out_lines.append("app id: %s => %u" % (version, app_id))
        if first is None:
            first = app_id
    if first is None:
        out_lines.append("app id: the runtime served no SteamUtils%03d..015" % 1)
    return first


def enumerate_versions(fns, out_lines):
    user = fns["user"]()
    pipe = fns["pipe"]()
    client = fns["client"]()
    out_lines.append("handles: user=%d pipe=%d client=%#x" % (user, pipe, client or 0))

    if not client:
        raise SystemExit("SteamClient() returned NULL: cannot ask for interfaces")

    found = {}
    for family, (lo, hi) in sorted(FAMILIES.items()):
        served = []
        for number in range(lo, hi + 1):
            name = "%s%03d" % (family, number)
            handle = fns["generic"](client, user, pipe, name.encode("ascii"))
            if handle:
                served.append(name)
        found[family] = served
        out_lines.append("%-24s served: %s"
                         % (family, ", ".join(served) if served else "(none)"))
    return found


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--steam-dir", "--game-dir", dest="steam_dir",
                        default=DEFAULT_STEAM_DIR,
                        help="directory holding steam_api64.dll and steam_appid.txt")
    parser.add_argument("--out", default=None)
    args = parser.parse_args()

    steam_dir = os.path.abspath(args.steam_dir)
    dll = os.path.join(steam_dir, "steam_api64.dll")
    # load() moves the working directory beside the runtime, so an --out given as a
    # relative path would silently resolve somewhere else afterwards.
    out_path = os.path.abspath(args.out) if args.out else None

    lines = []
    lines.append("interface enumeration against the live Steam runtime")
    lines.append("utc: %s" % datetime.datetime.utcnow().strftime("%Y-%m-%dT%H:%M:%SZ"))
    lines.append("steam dir: %s" % steam_dir)
    lines.append("steam_appid.txt: %r" % read_app_id_file(steam_dir))
    if os.path.isfile(dll):
        lines.append("steam_api64.dll: size=%d sha256=%s"
                     % (os.path.getsize(dll), sha256_file(dll)))

    lib = load(steam_dir)
    fns = bind(lib)
    entry = init_runtime(lib, lines)
    if entry is None:
        raise SystemExit("no usable init entry point:\n" + "\n".join(lines))
    lines.append("init entry point: %s" % entry)
    app_id = read_app_id(fns, lines)
    lines.append("runtime app id: %s" % ("(unavailable)" if app_id is None else app_id))
    enumerate_versions(fns, lines)
    fns["shutdown"]()

    text = "\n".join(lines)
    print(text)
    if out_path:
        with open(out_path, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
