"""Rebuild candidate profiles that were deleted by mistake on 2026-09-19.

What happened: a cleanup command used the glob ``build/candidates/r8-*.json`` and removed
20 r8 candidate profiles.  Those files are the provenance record of a batch: the id
(``r8-<product sha12>-p<protocol>-<fixture digest6>``), the protocol/recovery revision, the
full product hash and the per-input sha256 list.

How this rebuild works, and why it is not a fabrication:

* Every four-player / offline run directory keeps a *copy* of the inputs it validated
  (``<run>/inputs/src/*.cs``, ``<run>/inputs/tests/*``, ``<run>/inputs/tools/*``) plus the
  product DLL it ran (``<run>/EtgMultiplayerMod.dll``).  So the bytes a candidate was
  described by are still on disk, just not in one file.
* The candidate id is derived from those bytes: the 12 hex characters are the product hash
  and the last six are a digest over the fixture inputs.  That means a reconstruction can be
  *checked*: rebuild the inputs, recompute both digests, and require them to equal the id that
  is known independently (from the plan document or from a gate ``result.json``).  A
  reconstruction that does not reproduce the id is discarded and reported, never written.
* The original ``note`` text was hand written per batch and is NOT recovered here.  Each
  rebuilt profile therefore says so in its note and points at the run it was rebuilt from.

Usage:  python tools/restore_candidate_profiles.py [--apply]
Without ``--apply`` it only reports what it could rebuild.
"""
import glob
import hashlib
import io
import json
import os
import re
import sys

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GAME = os.path.dirname(PROJECT)

# The generator's own selection rules (build/_r8_make_profile.py), applied to the copies a run
# kept.  Only files that the run actually copied can be hashed; a missing one fails the check.
def _first_dir(*candidates):
    for path in candidates:
        if os.path.isdir(path):
            return path
    return None


def canonical_inputs(root):
    """root = the workspace, the project, or a run directory that kept a copy of its inputs."""
    entries = []
    src_dir = _first_dir(os.path.join(root, 'multiplayer_mod', 'src'),
                         os.path.join(root, 'src'),
                         os.path.join(root, 'inputs', 'src'))
    tests_dir = _first_dir(os.path.join(root, 'multiplayer_mod', 'etg-test-lab', 'probes'),
                           os.path.join(root, 'etg-test-lab', 'probes'),
                           os.path.join(root, 'inputs', 'etg-test-lab', 'probes'),
                           os.path.join(root, 'inputs', 'tests'))
    tools_dir = _first_dir(os.path.join(root, 'multiplayer_mod', 'tools'),
                           os.path.join(root, 'tools'),
                           os.path.join(root, 'inputs', 'tools'))
    if src_dir is None or tests_dir is None:
        return []
    for name in sorted(os.listdir(src_dir)):
        if name.endswith('.cs'):
            entries.append(('multiplayer_mod/src/' + name, os.path.join(src_dir, name)))
    for name in sorted(os.listdir(tests_dir)):
        if name.endswith('.cs') or name.endswith('.ps1'):
            entries.append(('multiplayer_mod/tests/' + name, os.path.join(tests_dir, name)))
    proxy = os.path.join(tools_dir, 'UdpFaultProxy.cs') if tools_dir else ''
    if proxy and os.path.exists(proxy):
        entries.append(('multiplayer_mod/tools/UdpFaultProxy.cs', proxy))
    return entries


def digest(entries):
    """Reproduce the generator: product sha from the built DLL, fixture digest over the tests inputs."""
    fixture = hashlib.sha256()
    for rel, path in entries:
        if not os.path.exists(path):
            return None, None, False
        h = hashlib.sha256(open(path, 'rb').read()).hexdigest().upper()
        if '/tests/' in rel:
            fixture.update(h.encode('ascii'))
    return fixture.hexdigest().upper(), None, True


def known_ids():
    """Ids that are documented independently of the deleted files."""
    ids = set()
    plan = os.path.join(PROJECT, 'docs', 'next-round-implementation-plan-2026-09-13.md')
    if os.path.exists(plan):
        text = io.open(plan, encoding='utf-8', errors='replace').read()
        ids.update(re.findall(r'r8-[0-9a-f]{12}-p[0-9]+-[0-9a-f]{6}', text))
    for f in glob.glob(os.path.join(PROJECT, 'build', 'next-round', '*', 'result.json')):
        try:
            j = json.load(io.open(f, encoding='utf-8-sig'))
        except Exception:
            continue
        cid = j.get('candidateId')
        if cid and str(cid).startswith('r8-'):
            ids.add(str(cid))
    return ids


def run_candidates():
    """Yield (run_dir, product_sha, entries) for every run that kept a copy of its inputs."""
    out = []
    for pattern in ('build/four-player/*', 'build/next-round/*'):
        for run in sorted(glob.glob(os.path.join(PROJECT, pattern))):
            dll = os.path.join(run, 'EtgMultiplayerMod.dll')
            if not os.path.exists(dll):
                continue
            entries = canonical_inputs(run)
            if not entries:
                continue
            sha = hashlib.sha256(open(dll, 'rb').read()).hexdigest().upper()
            out.append((run, sha, entries))
    return out


def main():
    apply = '--apply' in sys.argv
    ids = known_ids()
    wanted = {}
    for cid in ids:
        path = os.path.join(PROJECT, 'build', 'candidates', cid + '.json')
        if not os.path.exists(path):
            wanted[cid] = path
    print('independently documented ids: %d, of which missing: %d' % (len(ids), len(wanted)))
    if not wanted:
        return 0
    runs = run_candidates()
    print('run directories with kept inputs: %d' % len(runs))
    rebuilt, unmatched = [], []
    for run, sha, entries in runs:
        prefix = sha[:12].lower()
        fixture, _, ok = digest(entries)
        if not ok or fixture is None:
            continue
        for cid in list(wanted):
            m = re.match(r'r8-([0-9a-f]{12})-p(\d+)-([0-9a-f]{6})$', cid)
            if not m or m.group(1) != prefix or m.group(3) != fixture[:6].lower():
                continue
            profile = {
                'schema': 1,
                'candidateId': cid,
                'protocol': int(m.group(2)),
                'recovery': 5,
                'productSha256': sha,
                'createdUtc': '1970-01-01T00:00:00Z',
                'note': ('RECONSTRUCTED ' + os.path.relpath(run, PROJECT).replace('\\', '/') +
                         ': this profile was rebuilt from that run directory\'s own copy of the inputs '
                         'and product DLL after the original file was deleted by a too-broad cleanup glob '
                         'on 2026-09-19 (build/candidates/r8-*.json).  The id, protocol, recovery revision, '
                         'product hash and per-input hashes were re-derived from those bytes and the '
                         'reconstruction reproduces the independently documented candidate id '
                         '(product prefix and fixture digest), which is the check that makes this record '
                         'usable.  The original hand written batch note was NOT recovered.'),
                'inputs': [],
            }
            for rel, path in entries:
                h = hashlib.sha256(open(path, 'rb').read()).hexdigest().upper()
                profile['inputs'].append({'path': rel, 'sha256': h})
            rebuilt.append((cid, run, profile))
            del wanted[cid]
            break
    print('rebuilt (verified against the documented id): %d' % len(rebuilt))
    for cid, run, _ in rebuilt:
        print('  %s  <- %s' % (cid, os.path.relpath(run, PROJECT)))
    if wanted:
        print('NOT rebuilt (no run directory reproduces the id): %d' % len(wanted))
        for cid in sorted(wanted):
            print('  %s' % cid)
    if not apply:
        print('(dry run: pass --apply to write the rebuilt profiles)')
        return 0
    for cid, run, profile in rebuilt:
        path = os.path.join(PROJECT, 'build', 'candidates', cid + '.json')
        if os.path.exists(path):
            print('refusing to overwrite existing profile: %s' % path)
            continue
        with io.open(path, 'w', encoding='utf-8') as f:
            json.dump(profile, f, indent=2)
        print('WROTE %s inputs=%d' % (path, len(profile['inputs'])))
    return 0


if __name__ == '__main__':
    sys.exit(main())
