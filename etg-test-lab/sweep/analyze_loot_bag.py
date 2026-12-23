"""Reconcile Loot Bag damage, coin terminals and both wallets independently of log faults."""
import argparse
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sweep_gates import ROLES, read_role, safe, strict_json


CASES = ('host-self', 'host-peer', 'host-expire', 'host-both', 'client-both', 'client-self', 'client-peer')


def check(root):
    run = strict_json(safe(root / 'run.json').read_text(encoding='utf-8-sig'))
    if run['runnerError'] or run['residualEtgCount'] != 0:
        raise ValueError('Invalid run')
    balances, coins, faults = {}, {}, {}
    for role in ROLES:
        rows, errors = read_role(root, role)
        faults[role] = len(errors)
        if run['roles'][role]['exitCode'] != 0 or not any(row['type'] == 'driver_milestone'
                and row['payload']['stage'] == 'scenario_done' for row in rows):
            raise ValueError(f'{role}: incomplete scenario')
        balances[role], coins[role] = {}, {}
        for row in rows:
            if row['type'] not in ('bag_balance', 'bag_coin'):
                continue
            item = row['payload']
            test = item['test']
            if test not in CASES or row['floor'] != 1:
                raise ValueError(f'{role}: unexpected case {test}')
            if row['type'] == 'bag_coin':
                if item['id'] in coins[role] or (role == 'host' and item['amount'] <= 0):
                    raise ValueError(f'{role}: duplicate or invalid coin {item}')
                coins[role][item['id']] = item
                continue
            key = test, item['stage']
            if key in balances[role] or item['held'] != (test.startswith(role) or test.endswith('both')):
                raise ValueError(f'{role}: unexpected setup {item}')
            if item['seq'] or item['total'] or (item['stage'] != 'hit' and (item['pending'] or item['live'])):
                raise ValueError(f'{role}: team income or unsettled balance {item}')
            balances[role][key] = item
    if coins['host'].keys() != coins['client'].keys():
        raise ValueError('Mismatched coin IDs')
    wallets = {'host': 100, 'client': 80}
    cases = {}
    for test in CASES:
        owner, mode = test.split('-')
        slot = ROLES.index(owner)
        before = {role: balances[role][test, 'before'] for role in ROLES}
        after = {role: balances[role][test, 'after'] for role in ROLES}
        debit = wallets[owner] - balances[owner][test, 'hit']['wallet']
        returned = [0, 0]
        count = expired = 0
        for key, coin in coins['host'].items():
            if coin['test'] != test:
                continue
            other = coins['client'][key]
            if coin['owner'] != slot or coin['test'] != other['test'] or coin['phase'] != other['phase']:
                raise ValueError(f'{test}: inconsistent coin {key}')
            if coin['phase'] == 'Expired':
                expired += coin['amount']
            elif coin['phase'] == 'Collected' and coin['collector'] in (0, 1):
                count += 1
                returned[coin['collector']] += coin['amount']
            else:
                raise ValueError(f'{test}: unknown terminal {coin}')
        witnessed = {'expire': expired, 'self': returned[slot], 'peer': returned[1 - slot], 'both': returned[1 - slot]}
        if not witnessed[mode] or sum(returned) + expired != debit:
            raise ValueError(f'{test}: debit={debit}, recovered by slot={returned}, expired={expired}')
        if (after['host']['returned'] - before['host']['returned'] != count
                or after['client']['applied'] - before['client']['applied'] != count * slot):
            raise ValueError(f'{test}: wrong number of personal credits')
        for role in ROLES:
            if before[role]['wallet'] != wallets[role]:
                raise ValueError(f'{test}: wallet changed between rounds for {role}')
            if role == owner:
                wallets[role] += sum(returned) - debit
            if after[role]['wallet'] != wallets[role]:
                raise ValueError(f'{test}: {role} expected {wallets[role]}, got {after[role]["wallet"]}')
        cases[test] = dict(debit=debit, self=returned[slot], peer=returned[1 - slot], expired=expired)
    return dict(run=root.name, cases=cases, wallets=wallets, coins=len(coins['host']), logErrors=faults)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('runs', nargs='+', type=Path)
    for directory in parser.parse_args().runs:
        print(json.dumps(check(directory)))
