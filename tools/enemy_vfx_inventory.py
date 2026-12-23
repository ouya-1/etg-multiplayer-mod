"""Named-VFX inventory for the data-driven enemy roster (#368).

For each child ticket number, finds the ticket's enemy family in the 2026-10-16 discovery publish receipt,
every GUID of that family in the discovery matrix, and every AIAnimator configuration on that GUID's card:
its OtherVFX names (and whether each pool has an anchor transform), OtherScreenShake names, whether it has
a ChildAnimator, and ForceKillVfxOnPreDeath. Writes one JSON file.

Inputs are the local discovery artifacts <repo>/docs/current/enemy-presentation-discovery-20261016-matrix.json
(about 21 MB, a raw audit library that is not committed) and -publish-receipt.json from the same run, so <repo>
is the checkout that still holds them.

usage: python -I tools/enemy_vfx_inventory.py <repo> <out.json> <ticket> [<ticket> ...]
The #368 fixture etg-test-lab/fixtures/enemy-roster/vfx-inventory-368.json was produced byte-for-byte with the 38
tickets listed in etg-test-lab/fixtures/enemy-roster/README.md.
"""
import io
import json
import sys


def walk(node, found):
    if isinstance(node, dict):
        if node.get('class') == 'AIAnimator' and isinstance(node.get('configuration'), dict):
            found.append(node)
        for value in node.values():
            walk(value, found)
    elif isinstance(node, list):
        for value in node:
            walk(value, found)


def main():
    repo, out = sys.argv[1], sys.argv[2]
    tickets = [int(n) for n in sys.argv[3:]]
    receipt = json.load(io.open(repo + '/docs/current/enemy-presentation-discovery-20261016-publish-receipt.json',
                                encoding='utf-8'))
    matrix = json.load(io.open(repo + '/docs/current/enemy-presentation-discovery-20261016-matrix.json',
                               encoding='utf-8'))
    by_number = {i['number']: i for i in receipt['issues'] if i.get('number')}
    families = {}
    for row in matrix['registry']:
        families.setdefault(row.get('family'), []).append(row)
    inventory = {}
    for ticket in tickets:
        issue = by_number.get(ticket)
        if issue is None:
            continue
        for row in families.get(issue['family'], []):
            found = []
            walk(row, found)
            animators = []
            seen = set()
            for node in found:
                key = (node.get('path'), node.get('pathId'))
                if key in seen:
                    continue
                seen.add(key)
                config = node['configuration']
                vfx = [{'name': e.get('name'),
                        'anchored': bool(e.get('anchorTransform')
                                         and str(e['anchorTransform'].get('m_PathID')) != '0')}
                       for e in (config.get('OtherVFX') or [])]
                shakes = [e.get('name') for e in (config.get('OtherScreenShake') or [])]
                child = config.get('ChildAnimator') or {}
                animators.append({'path': node.get('path'), 'vfx': vfx, 'shakes': shakes,
                                  'hasChild': str(child.get('m_PathID', '0')) != '0',
                                  'forceKill': config.get('ForceKillVfxOnPreDeath')})
            inventory[row['guid']] = {'issue': ticket, 'family': issue['family'], 'name': row['name'],
                                      'classification': row.get('classification'), 'animators': animators}
    io.open(out, 'w', encoding='utf-8').write(json.dumps(inventory, ensure_ascii=False, indent=1))
    names = sum(len(set(x['name'] for a in v['animators'] for x in a['vfx'])
                    | set(s for a in v['animators'] for s in a['shakes'])) for v in inventory.values())
    print('guids', len(inventory), 'named entries', names)


if __name__ == '__main__':
    main()
