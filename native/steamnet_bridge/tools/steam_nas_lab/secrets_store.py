"""Current-user DPAPI store; never write plaintext or credentials into the Mod."""
import argparse
import ctypes
from ctypes import wintypes
import getpass
import json
import os
from pathlib import Path

STORE = Path(os.environ['LOCALAPPDATA']) / 'EtgmMultiplayer' / 'SteamNasLab' / 'credentials.dpapi'


class Blob(ctypes.Structure):
    _fields_ = [('size', wintypes.DWORD), ('data', ctypes.POINTER(ctypes.c_byte))]


def crypt(data, protect):
    buffer = ctypes.create_string_buffer(data)
    incoming = Blob(len(data), ctypes.cast(buffer, ctypes.POINTER(ctypes.c_byte)))
    outgoing = Blob()
    if protect:
        ok = ctypes.windll.crypt32.CryptProtectData(ctypes.byref(incoming), 'EtgmSteamLab', None, None, None, 1, ctypes.byref(outgoing))
    else:
        ok = ctypes.windll.crypt32.CryptUnprotectData(ctypes.byref(incoming), None, None, None, None, 1, ctypes.byref(outgoing))
    if not ok:
        raise ctypes.WinError()
    try:
        return ctypes.string_at(outgoing.data, outgoing.size)
    finally:
        ctypes.windll.kernel32.LocalFree(outgoing.data)


def load():
    if not STORE.exists():
        raise FileNotFoundError('NAS credential not configured; run steam-nas.ps1 Credentials')
    value = json.loads(crypt(STORE.read_bytes(), False))
    if set(value) != {'nasPassword'} or not isinstance(value['nasPassword'], str) or not value['nasPassword']:
        raise ValueError('Invalid NAS credential store')
    return value


def save(password, replace=False):
    if not isinstance(password, str) or not password or '\n' in password or '\r' in password:
        raise ValueError('Invalid NAS password')
    STORE.parent.mkdir(parents=True, exist_ok=True)
    # DPAPI current-user encryption; the inherited user-profile ACL is not widened.
    with STORE.open('wb' if replace else 'xb') as f:
        f.write(crypt(json.dumps({'nasPassword': password}).encode('utf-8'), True))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--import-store', type=Path, help='one-time import of a current-user DPAPI blob; copies NAS password only')
    parser.add_argument('--replace', action='store_true')
    args = parser.parse_args()
    if args.import_store:
        password = json.loads(crypt(args.import_store.read_bytes(), False))['nasPassword']
    else:
        password = getpass.getpass('NAS SSH password (hidden): ')
    save(password, args.replace)
    print('NAS_CREDENTIAL_READY (current-user DPAPI; not in project)')


if __name__ == '__main__':
    main()
