from uuid import uuid4

from tenancy_smoke import client


def uid():
    return str(uuid4())


def command(sequence, place, kind, quantity, **extra):
    return {'requestId': uid(), 'sequence': sequence, 'kind': kind, 'quantity': str(quantity),
            'placeId': place, 'reason': 'Materialschein ' + str(sequence + 1)} | extra


def destination(account, place, sequence):
    return {'accountId': account, 'placeId': place, 'sequence': sequence}


class Workshop:
    def __init__(self, base, accounts, name='Materialbewegungen', operator=True):
        self.call = client(base, accounts)
        post = self.post
        self.root = '/' + post('', {'name': name, 'requestId': uid()}, 201)['id']
        self.peer = self.call('b')['userId']
        self.call('a', self.root + '/members/' + self.peer + '?revision=1', method='PUT')
        self.member = self.call('a', self.root + '/permissions')['members'][0]['membershipId']
        companies = self.root + '/organization/companies'
        company = post(companies, {'revision': 2, 'name': 'Elbwerk Elektrotechnik',
                                  'legalForm': 'GmbH', 'seat': 'Hamburg'})['selected']['id']
        self.company = company
        self.call('a', companies + '/' + company + '/members/' + self.peer, method='PUT', body={'revision': 3})
        self.allow(0, *(['inventory.stock.post'] if operator else []))
        branch = post(companies + '/' + company + '/branches', {
            'revision': 4, 'code': 'HH', 'name': 'Hamburg'})['selected']['branches'][0]['id']
        self.levels = self.root + '/inventory/companies/' + company + '/levels'
        network = self.levels.removesuffix('/levels') + '/warehouses'

        def site(code, title, kind, label, reference=None):
            place = {'location': 'A', 'locationName': 'Material', 'code': '01', 'name': label}
            path = network + '/' + post(network, {'code': code, 'name': title, 'kind': kind, 'branchId': branch,
                                                  'firstPlace': place, 'assignment': reference})['id']
            return path, self.call('a', path)['places'][0]['id']

        self.main, self.first = site('WERK', 'Werkstatt', 'main', 'Kabeltrommeln')
        self.van, self.mobile = site('BUS-3', 'Servicewagen 3', 'vehicle', 'Materialbox', 'HH-ET 303')
        self.second = post(self.main + '/places', {
            'location': 'A', 'locationName': 'Material', 'code': '02', 'name': 'Rücknahmen'})['id']
        post(self.main + '/access', {'membershipId': self.member, 'revision': 0, 'reason': 'Werkstatt',
                                     'access': 'book' if operator else 'read'})
        self.customer = post(self.root + '/crm/customers', {'requestId': uid(), 'customer': {
            'number': 'K-51', 'kind': 'business', 'name': 'Hafenkontor'}}, 201)['customer']['id']
        self.orders = self.root + '/projects/customers/' + self.customer + '/orders'
        self.order = self.job('AU-207', 'Beleuchtung am Kai')
        self.other = self.job('AU-208', 'Werkstattumbau')
        self.catalog = self.root + '/catalog'
        self.maker = post(self.catalog + '/manufacturers', {'number': 'EL', 'name': 'Elbwerk'})['id']
        self.group = post(self.catalog + '/groups', {'number': 'E', 'name': 'Elektromaterial'})['id']

    def post(self, path, body, expected=200, account='a'):
        return self.call(account, path, method='POST', body=body, expected=expected)

    def allow(self, revision, *rights):
        self.call('a', self.root + '/permissions/members/' + self.peer, method='PUT', body={
            'membershipId': self.member, 'revision': revision, 'roleIds': [], 'deny': [],
            'allow': ['catalog.products.read', 'inventory.stock.read', *rights]})

    def job(self, number, title):
        order = self.post(self.orders, {'companyId': self.company, 'number': number, 'title': title})
        return {'customerId': self.customer, 'orderId': order['id']}

    def article(self, number, name, unit='STK', *, secondary=None, serial=False, batch=False):
        result = self.post(self.catalog + '/products', {'number': number, 'name': name, 'groupId': self.group,
            'manufacturerId': self.maker, 'makerNumber': number, 'features': [], 'suppliers': []})
        policy = {'revision': 0, 'minimum': '2', 'reorder': '4', 'target': '15', 'enabled': True, 'reason': 'Vorrat'}

        def open_at(site, measure):
            return self.post(self.levels, {'requestId': uid(), 'warehouse': site, 'productId': result['product']['id'],
                'variantId': result['variants'][0]['id'], 'unit': measure, 'levels': policy})['id']

        main, van = open_at('WERK', unit), open_at('BUS-3', secondary or unit)
        if serial or batch:
            self.post(self.card(main) + '/tracking', {'revision': 0, 'serial': serial, 'batch': batch,
                                                      'reason': 'Lieferetikett'})
        return main, van

    def card(self, account):
        return self.levels + '/' + account

    def book(self, account, body, expected=200, actor='a'):
        return self.post(self.card(account) + '/movements', body, expected, actor)

    def price(self, account, sequence, amount, revision=0, expected=200):
        path = self.card(account) + '/movements/' + str(sequence) + '/prices'
        return self.post(path, {'revision': revision, 'unitCost': amount, 'reason': 'Lieferschein'}, expected)

    def balance(self, account, actor='a'):
        return self.call(actor, self.card(account))['balance']
