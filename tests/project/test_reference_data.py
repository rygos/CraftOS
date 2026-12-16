"""Exercise the synthetic reference dataset through its public CLI."""

import json
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
import subprocess
import sys
import unittest
import uuid

ROOT = Path(__file__).resolve().parents[2]
GENERATOR = ROOT / 'tests/performance/reference.py'
PROFILES = ('solo', 'small', 'medium', 'large', 'group')


def run_cli(*args):
    return subprocess.run([sys.executable, '-B', str(GENERATOR), *args], cwd=ROOT,
                          capture_output=True, text=True, check=False)


class ReferenceDataTests(unittest.TestCase):
    def test_isolated_repeatable_demo_per_profile(self):
        all_ids = set()
        for profile in PROFILES:
            with self.subTest(profile=profile):
                result = run_cli('demo', profile)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(result.stdout, run_cli('demo', profile).stdout)
                demo = json.loads(result.stdout)
                self.assertTrue(demo['synthetic'])
                self.assertEqual(demo['profile'], profile)
                tenant = demo['tenant']['id']
                ids = [tenant]
                for name in ('companies', 'branches', 'teams', 'employees', 'customers', 'products',
                             'quotations', 'orders', 'invoices', 'payments'):
                    self.assertTrue(demo[name])
                    for row in demo[name]:
                        self.assertEqual(row['tenantId'], tenant)
                        ids.append(row['id'])
                self.assertTrue(all(uuid.UUID(key).version == 5 for key in ids))
                self.assertEqual(len(ids), len(set(ids)))
                self.assertTrue(all_ids.isdisjoint(ids))
                all_ids.update(ids)
                if profile == 'solo':
                    self.assertEqual(len(demo['employees']), 1)
                if profile == 'medium':
                    self.assertGreater(len(demo['teams']), 1)
                if profile in ('large', 'group'):
                    self.assertGreater(len(demo['companies']), 1)
                    for company in demo['companies']:
                        self.assertGreater(sum(b['companyId'] == company['id'] for b in demo['branches']), 1)

    def test_unknown_profile_is_never_an_input_path_or_production_tenant(self):
        for profile in ('production', '../../outside'):
            result = run_cli('demo', profile)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn('invalid choice', result.stderr)
            self.assertEqual(result.stdout, '')

    def test_company_scoped_sales_chain_and_rounding(self):
        for key in PROFILES:
            data = json.loads(run_cli('demo', key).stdout)
            index = {name: {row['id']: row for row in rows}
                     for name, rows in data.items() if isinstance(rows, list)}
            for customer in data['customers']:
                self.assertTrue(customer['email'].endswith('.invalid'))
            for quote in data['quotations']:
                self.assertIn(quote['customerId'], index['customers'])
                net = index['products'][quote['productId']]['unitNetCents'] * quote['quantity']
                tax = (Decimal(net) * Decimal('0.19')).quantize(Decimal(1), ROUND_HALF_UP)
                self.assertEqual((quote['netCents'], quote['taxCents'], quote['grossCents']), (net, tax, net + tax))
            for order in data['orders']:
                team = index['teams'][order['teamId']]
                self.assertEqual(index['employees'][order['employeeId']]['teamId'], team['id'])
                self.assertEqual(index['branches'][team['branchId']]['companyId'], team['companyId'])
                self.assertIn(team['companyId'], index['companies'])
                self.assertEqual(order['companyId'], team['companyId'])
                quote = index['quotations'][order['quotationId']]
                self.assertEqual(quote['state'], 'accepted')
                self.assertEqual(quote['companyId'], order['companyId'])
            for invoice in data['invoices']:
                order = index['orders'][invoice['orderId']]
                self.assertEqual(order['state'], 'completed')
                self.assertEqual(invoice['companyId'], order['companyId'])
                self.assertEqual(invoice['grossCents'], index['quotations'][order['quotationId']]['grossCents'])
            for payment in data['payments']:
                invoice = index['invoices'][payment['invoiceId']]
                self.assertEqual(payment['companyId'], invoice['companyId'])
                self.assertEqual(payment['amountCents'], invoice['grossCents'])

    def test_reference_profiles_cover_all_sizes_and_targets(self):
        result = run_cli('profile', 'solo')
        self.assertEqual(result.returncode, 0, result.stderr)
        for key, bounds in zip(PROFILES, [(1, 5), (5, 25), (25, 250), (250, 2000), (3000, 10000)]):
            profile = json.loads(run_cli('profile', key).stdout)
            self.assertTrue(bounds[0] <= profile['users'] <= bounds[1])
            self.assertTrue(1 <= profile['concurrent'] <= profile['users'])
            for field in ('tps', 'products', 'orders', 'vcpu', 'ram_gib'):
                self.assertGreater(profile[field], 0)
            self.assertEqual(profile['users'], len(json.loads(run_cli('demo', key).stdout)['employees']))
            self.assertEqual(profile['targetsMs'], {'apiP95Below': 500, 'searchP95Below': 1000, 'pageReadyBy': 2000})
        self.assertGreaterEqual(profile['products'], 2_000_000)

    def test_pgbench_summary_separates_scripts_and_rejects_bad_samples(self):
        summary = ROOT / 'tests/performance/summarize.py'

        def summarize(log):
            return subprocess.run([sys.executable, '-B', str(summary)], input=log, text=True,
                                  capture_output=True, check=False)

        samples = ''.join(f'0 {i} {i * 1000} 0 1700000000 0 0\n' for i in range(1, 21))
        search = '1 1 8000 1 1700000000 0 0\n'
        result = summarize(samples + search)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(result.stdout), {'detail': {'count': 20, 'p95Ms': 19},
                                                     'search': {'count': 1, 'p95Ms': 8}})
        for bad in ('', samples, samples + search + '0 1 failed 0 1 0 0\n', samples + search + '0 1 10 2 1 0 0\n'):
            self.assertNotEqual(summarize(bad).returncode, 0)
