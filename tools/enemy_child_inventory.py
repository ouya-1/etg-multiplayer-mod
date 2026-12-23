"""Child-animator inventory for the data-driven enemy roster (#369).

For each child ticket number, finds the ticket's enemy family in the 2026-10-16 discovery publish receipt, every
GUID of that family in the discovery matrix, and the GUID card's child animators: every non-root tk2dSpriteAnimator
(and, beside it, whether an AIAnimator on the same path is the root AIAnimator's ChildAnimator), in hierarchy order.
Writes one JSON file keyed by GUID.

Inputs are the local discovery artifacts <repo>/docs/current/enemy-presentation-discovery-20261016-matrix.json
(about 21 MB, a raw audit library that is not committed) and -publish-receipt.json from the same run, so <repo>
is the checkout that still holds them.

usage: python -I tools/enemy_child_inventory.py <repo> <out.json> <ticket> [<ticket> ...]
The #369 fixture etg-test-lab/fixtures/enemy-roster/child-inventory-369.json was produced byte-for-byte with the 23
tickets listed in etg-test-lab/fixtures/enemy-roster/README.md.
"""
import io
import json
import sys


def main():
    repo, out = sys.argv[1], sys.argv[2]
    tickets = [int(n) for n in sys.argv[3:]]
    receipt = json.load(io.open(repo + '/docs/current/enemy-presentation-discovery-20261016-publish-receipt.json',
                                encoding='utf-8'))
    matrix = json.load(io.open(repo + '/docs/current/enemy-presentation-discovery-20261016-matrix.json',
                               encoding='utf-8'))
    by_number = {i['number']: i for i in receipt['issues'] if i.get('number')}
    families = {}
    for row in list(matrix['registry']) + list(matrix.get('extraActors') or []):
        families.setdefault(row.get('family'), []).append(row)
    inventory = {}
    for ticket in tickets:
        issue = by_number.get(ticket)
        if issue is None:
            continue
        for row in families.get(issue['family'], []):
            card = row.get('card') or {}
            root = None
            for node in card.get('hierarchy') or []:
                if node.get('class') == 'AIAnimator' and '/' not in (node.get('path') or ''):
                    root = node
                    break
            chained = set()
            link = ((root or {}).get('configuration') or {}).get('ChildAnimator') or {}
            nodes = list(card.get('childAnimators') or [])
            while str(link.get('m_PathID', '0')) != '0':
                target = next((n for n in nodes if n.get('class') == 'AIAnimator'
                               and str(n.get('pathId')) == str(link.get('m_PathID'))), None)
                if target is None or target.get('pathId') in chained:
                    break
                chained.add(target.get('pathId'))
                link = (target.get('configuration') or {}).get('ChildAnimator') or {}
            children = []
            for node in nodes:
                if node.get('class') != 'tk2dSpriteAnimator':
                    continue
                path = node.get('path')
                ai = next((n for n in nodes if n.get('class') == 'AIAnimator' and n.get('path') == path), None)
                entry = {'path': path, 'aiAnimator': ai is not None,
                         'inChildChain': ai is not None and ai.get('pathId') in chained}
                if ai is not None:
                    config = ai.get('configuration') or {}
                    entry['idle'] = (config.get('IdleAnimation') or {}).get('Prefix')
                    entry['other'] = [o.get('name') + ':' + ((o.get('anim') or {}).get('Prefix') or '')
                                      for o in config.get('OtherAnimations') or []]
                children.append(entry)
            inventory[row['guid']] = {'issue': ticket, 'family': issue['family'], 'name': row['name'],
                                      'classification': row.get('classification'), 'children': children}
    io.open(out, 'w', encoding='utf-8').write(json.dumps(inventory, ensure_ascii=False, indent=1))
    print('guids', len(inventory), 'child animators', sum(len(v['children']) for v in inventory.values()))


if __name__ == '__main__':
    main()
