"""Explicit relay-only proof with Python file opens into the old workspace denied.
Does not rename/delete the user's old directory. Not a kernel-wide filesystem sandbox.
"""
import argparse
import json
from pathlib import Path
import sys

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--live', action='store_true')
args = parser.parse_args()
if not args.live:
    parser.error('--live required; starts two bounded Steam 480 test relays, never Unity')
project = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(project / 'native/steamnet_bridge/tools'))
blocked = []

def audit(event, arguments):
    if event == 'open' and arguments and isinstance(arguments[0], (str, bytes)):
        value = str(arguments[0]).replace('\\', '/').lower()
        if 'workspace_2/' in value:
            blocked.append(value)
            raise PermissionError('Legacy workspace file access forbidden by independence check')

sys.addaudithook(audit)
import run_nas_relay
before = set((project / 'build/next-round').glob('nas-relay-*/relay-run.json'))
code = run_nas_relay.run(project / 'tools/steam-nas/relay-package', live=True)
after = set((project / 'build/next-round').glob('nas-relay-*/relay-run.json')) - before
if len(after) != 1:
    raise RuntimeError('Expected exactly one new NAS run')
result = after.pop()
evidence = dict(scope='Python file-open audit, not kernel-wide tracing', forbiddenLegacyOpens=len(blocked),
                bundledBackend=True, runnerExitCode=code, status='PASS' if code == 0 and not blocked else 'FAIL')
(result.parent / 'independence.json').write_text(json.dumps(evidence, indent=2))
print('NAS_INDEPENDENCE', evidence['status'])
raise SystemExit(0 if evidence['status'] == 'PASS' else 1)
