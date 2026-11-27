"""#1913: run the projectile collection reset slice on the installed ETG Mono, without Unity.

From the checkout: python -I -B tests/test_projectile_floor_capacity.py [GAME_DIRECTORY]
The C# harness uses synthetic high-water marks, not a Unity heap or timing measurement.
"""
import ctypes
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
FILE = 'src/EtgMultiplayerProjectiles.cs'
BASE = '62e325bfb262acefa10ed495a1cea27c7ea7fad2'


def member(text, name):
    return re.search(rf'(?ms)^        private [^\n;]*?\b{name}(?:<T>)?\([^;{{}}]*?\)\s*\{{.*?^        \}}', text)[0]


def probe(template, source, namespace):
    fields = ['scratchLiveProjectiles', 'scratchRemovedProjectiles', 'scratchRemoteProjectileStates', 'removedProjectileIds']
    members = [re.search(rf'(?m)^        private [^\n;]*?\b{field} = [^;]+;', source)[0] for field in fields]
    # Keep the entire region between unchanged subsystem calls, including both sides of
    # the conditional. No reimplementation of candidate or baseline reset behavior.
    reset = member(source, 'ClearProjectileState')
    start = reset.index('pendingProjectiles.Clear();') + len('pendingProjectiles.Clear();')
    end = reset.index('ClearBirthGroupState();', start)
    if 'ResetFloorProjectileList(' in reset[start:end]:
        members.append(member(source, 'ResetFloorProjectileList'))
    members.append('private void ClearProjectileState() {' + reset[start:end] + '}')
    return template.replace('FIXTURE_VERSION', namespace).replace('// PRODUCTION_FIELDS_AND_RESET', '\n'.join(members))


def run_mono(game, exe):
    """Child process hosts only the game's Mono/JIT and core BCL; no game/plugin bootstrap."""
    data = game / 'EtG_Data'
    mono = ctypes.CDLL(str(data / 'Mono/EmbedRuntime/mono.dll'))
    char, ptr, integer = ctypes.c_char_p, ctypes.c_void_p, ctypes.c_int

    def call(name, result, types, *args):
        fn = getattr(mono, name)
        fn.restype, fn.argtypes = result, types
        return fn(*args)

    call('mono_set_assemblies_path', None, [char], str(data / 'Managed').encode())
    domain = call('mono_jit_init_version', ptr, [char, char], b'floor-capacity', b'v2.0.50727')
    if not domain:
        raise RuntimeError('could not initialize game Mono')
    filename = str(exe).encode()
    asm = call('mono_domain_assembly_open', ptr, [ptr, char], domain, filename)
    if not asm:
        raise RuntimeError('could not load capacity probe')
    argv = (char * 2)(filename, None)
    result = call('mono_jit_exec', integer, [ptr, ptr, integer, ctypes.POINTER(char)], domain, asm, 1, argv)
    call('mono_jit_cleanup', None, [ptr], domain)
    return result


def main():
    if sys.argv[1:2] == ['--mono-child']:
        return run_mono(Path(sys.argv[2]), Path(sys.argv[3]))
    game = (Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else
            next(parent for parent in ROOT.parents if (parent / 'EtG_Data/Managed').is_dir()))
    managed = game / 'EtG_Data/Managed'
    for file, method, callee in [('EtgMultiplayerFloors.cs', 'BeginHostFloor', 'ClearEnemies'),
                                 ('EtgMultiplayerFloors.cs', 'AcceptFloorDescriptor', 'ClearEnemies'),
                                 ('EtgMultiplayerMod.cs', 'ClearEnemies', 'ClearProjectileState')]:
        if f'{callee}();' not in member((ROOT / 'src' / file).read_text(encoding='utf-8-sig'), method):
            raise RuntimeError(f'{method} no longer calls {callee}')
    before = subprocess.check_output(['git', '-C', str(ROOT), 'show', BASE + ':' + FILE], encoding='utf-8')
    after = (ROOT / FILE).read_text(encoding='utf-8-sig')
    template = (ROOT / 'tests/ProjectileFloorCapacityTests.cs').read_text(encoding='utf-8')
    csc = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    with tempfile.TemporaryDirectory(prefix='etgm-1913-floor-capacity-') as out:
        out = Path(out)
        print('Private offline output (removed on exit):', out, flush=True)
        sources = []
        for name, text in [('Baseline', before), ('Candidate', after)]:
            path = out / (name + '.cs')
            path.write_text(probe(template, text, name), encoding='utf-8-sig')
            sources.append(str(path))
        driver = out / 'Main.cs'
        driver.write_text('class Entry { static void Main() { foreach (bool burst in new bool[] { false, true }) {'
                          ' new Baseline.FloorCapacityProbe().Measure(false, burst);'
                          ' new Candidate.FloorCapacityProbe().Measure(true, burst); } } }', encoding='utf-8')
        exe = out / 'FloorCapacity.exe'
        subprocess.run([str(csc), '-noconfig', '-nostdlib+', '-nologo', '-langversion:5', '-out:' + str(exe),
                        '-r:' + str(managed / 'mscorlib.dll'), '-r:' + str(managed / 'System.Core.dll'),
                        *sources, str(driver)], check=True)
        subprocess.run([sys.executable, '-I', '-B', __file__, '--mono-child', str(game), str(exe)],
                       check=True, cwd=out, timeout=60)
    print('PASS: floor reset capacity on installed Mono; offline synthetic workload only')
    return 0


if __name__ == '__main__':
    sys.exit(main())
