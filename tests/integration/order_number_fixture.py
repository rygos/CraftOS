"""Disposable companies, manually carried-over order numbers and accepted offers via the normal HTTP handlers."""
from datetime import datetime, timedelta, timezone
from uuid import uuid4

from tenancy_smoke import client


def uid():
    return str(uuid4())


class OrderFixture:
    def __init__(self, base, accounts, recipient):
        self.call = client(base, accounts)
        self.user, self.session = recipient
        self.peer = self.call('b', timeout=20)['userId']
        self.tenant = self.post('', {'name': 'Nummernvergabe ' + uid()[:8], 'requestId': uid()}, 201)['id']
        self.root = '/' + self.tenant
        self.call('a', self.root + '/members/' + self.peer + '?revision=1', method='PUT')
        self.member = self.call('a', self.root + '/permissions')['members'][0]['membershipId']
        self.revision = 0
        self.companies = self.root + '/organization/companies'
        self.north = self.company('Nordlicht')
        self.south = self.company('Südlicht')
        self.change(self.companies + '/' + self.north + '/members/' + self.peer, {}, 'PUT')
        self.customer = self.party('K-01')
        self.other = self.party('K-02')
        self.orders = self.root + '/projects/customers/' + self.customer['id'] + '/orders'
        self.settings = self.root + '/projects/companies/' + self.north + '/order-series'
        self.config = self.companies + '/' + self.north + '/configuration'
        header = self.change(self.config + '/letterheads', {'lines': 'Nordlicht GmbH\nDeich 2\n28195 Bremen'})
        form = self.post(self.root + '/documents/companies/' + self.north + '/templates', {
            'name': 'Angebot', 'brand': 'Nordlicht', 'edition': 0, 'color': 'teal',
            'letterheadId': header['letterheads'][0]['id'], 'body': 'Vielen Dank.\n{{text}}'})
        self.form = {'formId': form['id'], 'edition': 1, 'title': 'Neuer Anschluss', 'message': 'Arbeiten an der Halle.'}

    def post(self, path, body, expected=200, account='a'):
        return self.call(account, path, method='POST', body=body, expected=expected, timeout=20)

    def change(self, path, data, method='POST'):
        rev = self.call('a', self.root)['revision']
        return self.call('a', path, method=method, body={'revision': rev} | data, timeout=15)

    def company(self, name):
        company = self.change(self.companies, {'name': name, 'legalForm': 'GmbH', 'seat': 'Bremen'})['selected']['id']
        self.change(self.companies + '/' + company + '/configuration/modules/M36', {'enabled': True}, 'PUT')
        return company

    def party(self, number):
        return self.post(self.root + '/crm/customers', {'requestId': uid(), 'customer': {
            'number': number, 'kind': 'business', 'name': 'Hafenbau ' + number}}, 201)['customer']

    def permit(self, *rights):
        self.call('a', self.root + '/permissions/members/' + self.peer, method='PUT',
                  body={'membershipId': self.member, 'revision': self.revision, 'roleIds': [],
                        'allow': list(rights), 'deny': []})
        self.revision += 1

    def accepted(self):
        today = datetime.now(timezone.utc).date()
        quotes = self.root + '/sales/quotes'
        line = {'kind': 'fixed', 'selected': True, 'quantity': '2', 'unit': 'H', 'unitNet': '90', 'name': 'Montage'}
        quote = self.post(quotes, {'requestId': uid(), 'companyId': self.north, 'customerId': self.customer['id'],
            'customerRevision': self.customer['revision'], 'issued': today.isoformat(),
            'validUntil': (today + timedelta(days=14)).isoformat(), 'currency': 'EUR', 'german': self.form,
            'variants': [{'name': 'Basis', 'items': [line]}]})
        release = self.post(quotes + '/' + quote['id'] + '/release', {'companyId': self.north, 'revision': 1,
            'customerId': self.customer['id'], 'userId': self.user, 'language': 'de', 'reason': 'Abgestimmt'})
        portal = self.root + '/quotes/' + release['release']['id']
        publication = self.call(None, portal, collection='portal', access=self.session)
        offer = publication['offer']
        variant = offer['variants'][0]
        signed = self.call(None, portal + '/accept', collection='portal', access=self.session, method='POST',
            body={'quoteId': offer['id'], 'revision': 1, 'variantId': variant['id'], 'digest': publication['digest'],
                  'net': variant['net'], 'currency': offer['currency'], 'signedName': 'Alex Muster', 'confirmed': True})
        data = {'revision': 1, 'acceptanceId': signed['acceptance']['id'], 'companyId': self.north}
        return self.root + '/projects/orders/from-quote/' + quote['id'], data

    def preview(self, data, status=200, who='a'):
        return self.post(self.settings + '/preview', data, status, who)

    def configure(self, data, preview, status=200, who='a'):
        return self.call(who, self.settings, method='PUT', body=data | {
            'confirmed': True, 'preview': preview['digest']}, expected=status, timeout=15)

    def series(self):
        return self.call('a', self.settings)
