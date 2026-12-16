#!/usr/bin/env python3
"""Deterministic, offline CraftOS demo exports. No connection or import options."""

import argparse
from dataclasses import asdict, dataclass
import json
from uuid import NAMESPACE_URL, uuid5


@dataclass(frozen=True)
class Profile:
    title: str
    companies: int
    branches_per_company: int
    teams_per_branch: int
    users: int
    concurrent: int
    tps: int
    products: int
    orders: int
    vcpu: int
    ram_gib: int


PROFILES = {
    'solo': Profile('Heizungsbau Funkenfeld', 1, 1, 1, 1, 1, 1, 5_000, 500, 2, 4),
    'small': Profile('Quellbogen SHK', 1, 1, 2, 12, 4, 2, 50_000, 5_000, 4, 8),
    'medium': Profile('Musterwärme Montagetechnik', 1, 2, 3, 100, 20, 10, 250_000, 50_000, 8, 16),
    'large': Profile('Kreislauf Haustechnik', 3, 2, 3, 1000, 100, 50, 1_000_000, 200_000, 16, 64),
    'group': Profile('Verbund Nordbogen', 5, 3, 2, 5000, 250, 125, 3_000_000, 500_000, 32, 128),
}


def demo(key):
    profile = PROFILES[key]
    namespace = uuid5(NAMESPACE_URL, f'https://craftos.invalid/demo/v1/{key}')
    tenant_id = str(namespace)
    data: dict[str, list[dict]] = {}

    def add(kind, **fields):
        rows = data.setdefault(kind, [])
        row = {'id': str(uuid5(namespace, f'{kind}/{len(rows) + 1}')), 'tenantId': tenant_id, **fields}
        rows.append(row)
        return row['id']

    for number in range(1, profile.companies + 1):
        company = add('companies', name=f'{profile.title} DEMO {number}')
        for site in ('Nord', 'Süd', 'West')[:profile.branches_per_company]:
            branch = add('branches', companyId=company, name=f'Werkstatt {site}')
            for trade in ('Heizung', 'Sanitär', 'Kundendienst')[:profile.teams_per_branch]:
                add('teams', companyId=company, branchId=branch, name=trade)
    for i in range(profile.users):
        team = data['teams'][i % len(data['teams'])]
        add('employees', teamId=team['id'], name=f'Demo-Fachkraft {i + 1:04}', trade=team['name'])
    for name, price in [('Thermostatventil DN 15', 2450), ('Heizkreispumpe', 29800),
                        ('Ausdehnungsgefäß 25 l', 8290), ('Rohrschelle 22 mm', 145)]:
        add('products', name=name, unit='Stück', unitNetCents=price, currency='EUR')
    for i, team in enumerate(data['teams']):
        for j, customer_type in enumerate(('Privathaushalt', 'Hausverwaltung', 'Bäckerei', 'Bauträger')):
            index = 4 * i + j + 1
            customer = add('customers', name=f'Demo-{customer_type} {index}', email=f'kunde{index}@{key}.invalid')
            product = data['products'][j]
            accounting = {'companyId': team['companyId'], 'currency': 'EUR'}
            quantity = (3, 1, 1, 12)[j]
            net = product['unitNetCents'] * quantity
            # Positive EUR-cent examples only: 19% VAT, commercial rounding per line.
            tax = (net * 19 + 50) // 100
            quote = add('quotations', **accounting, customerId=customer, productId=product['id'],
                        quantity=quantity, netCents=net, taxCents=tax, grossCents=net + tax,
                        state='open' if j == 3 else 'accepted', date='2026-01-05')
            if j == 3:
                continue
            order = add('orders', **accounting, quotationId=quote, teamId=team['id'],
                        employeeId=data['employees'][i]['id'], state='scheduled' if j == 2 else 'completed',
                        date='2026-01-08')
            if j == 2:
                continue
            invoice = add('invoices', **accounting, orderId=order, grossCents=net + tax,
                          number=f'DEMO-2026-{index:05}', date='2026-01-09')
            if j == 0:
                add('payments', **accounting, invoiceId=invoice, amountCents=net + tax, date='2026-01-16')
    return {'version': 1, 'profile': key, 'synthetic': True,
            'tenant': {'id': tenant_id, 'name': f'DEMO · {profile.title}'}, **data}


def load_profile(key):
    return {'version': 1, 'profile': key, **asdict(PROFILES[key]),
            'targetsMs': {'apiP95Below': 500, 'searchP95Below': 1000, 'pageReadyBy': 2000}}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['demo', 'profile'])
    parser.add_argument('profile', choices=PROFILES)
    args = parser.parse_args()
    export = demo if args.action == 'demo' else load_profile
    print(json.dumps(export(args.profile), ensure_ascii=False, indent=2))
