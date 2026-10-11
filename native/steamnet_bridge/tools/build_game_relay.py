"""Build-only: freeze an independent 480 relay package, never touch the installed game."""
import json
import os
from pathlib import Path
import shutil
import subprocess
from datetime import datetime
from verify_pair_results import file_hash, package_hashes

PROJECT = Path(__file__).resolve().parents[3]
SOURCES = [
    'src/EtgMultiplayerTransport.cs', 'src/EtgMultiplayerProtocol.cs',
    'src/EtgMultiplayerReliableStream.cs', 'src/EtgMultiplayerTransportPolicy.cs',
    'src/EtgMultiplayerWorkScheduler.cs', 'src/EtgMultiplayerBaselineTransfer.cs',
    'src/EtgMultiplayerSteamSocketsNative.cs', 'src/EtgMultiplayerSteamSocketsTransport.cs',
    'native/steamnet_bridge/managed/SteamPairSession.cs',
    'native/steamnet_bridge/managed/SteamPairHost.cs',
    'native/steamnet_bridge/managed/SteamGameRelay.cs',
    'native/steamnet_bridge/managed/PolicyGameRelay.cs']

def build(base_package):
    package_hashes(base_package)
    root = PROJECT / 'build' / 'next-round' / ('game-relay-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f'))
    package, inputs = root / 'package', root / 'inputs'
    package.mkdir(parents=True); inputs.mkdir()
    manifest = {}
    for relative in SOURCES:
        src = PROJECT / relative
        dst = inputs / src.name
        shutil.copyfile(src, dst)
        assert file_hash(src) == file_hash(dst)
        manifest[relative] = file_hash(dst)
    for name in ['steam_api64.dll', 'steam_appid.txt', 'etgm_steamnet_bridge.dll', 'etgm_steamnet_bridge.dll.build.txt']:
        shutil.copyfile(Path(base_package) / name, package / name)
    compiler = str(Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe')
    args = [compiler, '-nologo', '-codepage:65001', '-langversion:5', '-platform:x64', '-target:exe',
            '-reference:System.Web.Extensions.dll', '-main:EtgMultiplayer.SteamPair.GameRelay',
            '-out:' + str(package / 'SteamGameRelay.exe')] + [str(inputs / Path(p).name) for p in SOURCES]
    result = subprocess.run(args, capture_output=True)
    (root / 'compile.log').write_bytes(result.stdout + result.stderr)
    if result.returncode:
        print(result.stdout.decode('gb18030', errors='replace').encode('ascii',errors='backslashreplace').decode()); raise RuntimeError('relay build failed: ' + str(root))
    (root / 'inputs.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')
    names = ['SteamGameRelay.exe', 'steam_api64.dll', 'steam_appid.txt', 'etgm_steamnet_bridge.dll', 'etgm_steamnet_bridge.dll.build.txt']
    (package / 'package.json').write_text(json.dumps({n: file_hash(package / n) for n in names}, indent=2), encoding='utf-8')
    print('GAME_RELAY_PACKAGE', package)
    return package

if __name__ == '__main__':
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base-package', required=True)
    build(parser.parse_args().base_package)
