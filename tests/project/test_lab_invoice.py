from datetime import date
from unittest import TestCase
from unittest.mock import Mock, call

from tools.test_lab import LabError, seed_invoice_source


class LabInvoiceTests(TestCase):
    def setUp(self):
        self.addresses = '/elb/crm/customers/buyer/addresses'
        self.billing = '/elb/billing/companies/shop'
        self.source = self.billing + '/customers/buyer/orders/lights'
        self.shop = Mock(root='/elb', customer='buyer', company='shop', today=date(2027, 1, 4),
                         orders='/elb/projects/customers/buyer/orders', order={'orderId': 'lights'})
        self.book = {'revision': 4, 'addresses': [], 'parties': []}
        self.party = {'recipientId': 'buyer', 'customerRevision': 6, 'recipientRevision': 6, 'addressId': 'dock'}
        self.order = {'number': 'AU-207', 'contractId': 'contract', 'net': '120.00'}
        self.initial = {'fileId': None, 'order': self.order, 'recipient': {'party': self.party, 'current': False}}
        self.ready = {**self.initial, 'recipient': {'party': self.party, 'current': True}}
        self.shop.call.side_effect = [self.book, None, self.initial, self.ready]
        self.shop.post.side_effect = [{'revision': 5, 'addresses': [{'id': 'dock'}]},
                                      {'versions': [{'id': 'contract'}]}, {}, {}]

    def test_prepares_existing_order_and_verified_recipient_without_saving_a_file(self):
        seed_invoice_source(self.shop)
        self.assertEqual(self.shop.call.call_args_list, [
            call('a', self.addresses),
            call('a', self.addresses + '/selection', method='PUT', body={
                'revision': 5, 'parties': [], 'addresses': [{'kind': 'billing', 'addressId': 'dock'}]}),
            call('a', self.source), call('a', self.source)])
        self.assertEqual([c.args[0] for c in self.shop.post.call_args_list], [
            self.addresses, self.shop.orders + '/lights/contract', self.billing + '/rules',
            self.billing + '/customers/buyer/recipient'])
        address, contract, rule, route = [c.args[1] for c in self.shop.post.call_args_list]
        self.assertEqual([address['revision'], contract['revision'], rule['revision'], route['revision']], [4, 0, 0, 0])
        self.assertEqual(contract['base']['delivery'], rule['effective'])
        self.assertEqual(rule['effective'], '2027-01-04')
        self.assertEqual([(line['quantity'], line['net']) for line in contract['base']['lines']],
                         [('2', '100.00'), ('1', '20.00')])
        self.assertEqual(rule['taxBasisPoints'], 1900)
        self.assertTrue(rule['approvalRequired'])
        self.assertFalse(rule['autoDispatch'])
        self.assertEqual({key: route[key] for key in self.party}, self.party)
        self.assertEqual(route['buyerReference'], 'KAI-207')
        self.assertTrue(all(row['email'].endswith('@example.invalid') for row in (rule, route)))

    def test_existing_addresses_or_parties_are_never_replaced(self):
        for key in ('addresses', 'parties'):
            with self.subTest(key=key), self.assertRaises(LabError):
                self.shop.call.side_effect = [{**self.book, key: ['existing']}]
                seed_invoice_source(self.shop)
        self.shop.post.assert_not_called()

    def test_existing_file_or_wrong_recipient_stops_before_confirmation(self):
        for change in ({'fileId': 'existing'}, {'recipient': {'party': {**self.party, 'recipientId': 'other'}}}):
            with self.subTest(change=change):
                self.shop.call.side_effect = [self.book, None, {**self.initial, **change}]
                self.shop.post.side_effect = [{'revision': 5, 'addresses': [{'id': 'dock'}]},
                                              {'versions': [{'id': 'contract'}]}, {}]
                with self.assertRaises(LabError):
                    seed_invoice_source(self.shop)
                self.assertEqual(self.shop.post.call_args.args[0], self.billing + '/rules')

    def test_unconfirmed_source_does_not_pass_readiness(self):
        self.ready['recipient']['current'] = False
        with self.assertRaises(LabError):
            seed_invoice_source(self.shop)
