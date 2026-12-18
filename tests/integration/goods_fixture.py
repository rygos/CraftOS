from datetime import date, timedelta

from movement_fixture import Workshop, uid


class GoodsWorkshop(Workshop):
    read = ('purchasing.suppliers.read', 'purchasing.agreements.read', 'purchasing.orders.read',
            'purchasing.receipts.read', 'projects.directory.read', 'crm.customers.read')

    def __init__(self, base, accounts, name='Wareneingang'):
        super().__init__(base, accounts, name, operator=False)
        call, post = self.call, self.post
        self.buy = self.root + '/purchasing/companies/' + self.company
        self.today = date.fromisoformat(call('a', self.root + '/purchasing/access')['today'])
        self.due = (self.today - timedelta(days=2)).isoformat()
        self.ordered = (self.today - timedelta(days=10)).isoformat()
        branch = call('a', self.main)['warehouse']['branch']['id']
        site = post(self.root + '/projects/customers/' + self.customer + '/projects', {
            'companyId': self.company, 'number': 'PR-52', 'name': 'Speicher am Kai'})
        self.project = {'customerId': self.customer, 'projectId': site['id']}
        first = {'location': 'EG', 'locationName': 'Erdgeschoss', 'code': '01', 'name': 'Anlieferung'}
        network = self.levels.removesuffix('/levels') + '/warehouses'
        self.site = network + '/' + post(network, {'code': 'KAI', 'name': 'Baustelle Speicher', 'kind': 'site',
            'branchId': branch, 'assignment': 'PR-52', 'firstPlace': first})['id']
        self.gate = call('a', self.site)['places'][0]['id']
        self.supplier = post(self.root + '/purchasing/suppliers', {'number': 'FK', 'details': {
            'name': 'Förde Kabeltechnik', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
            'country': 'de', 'active': True}})['id']
        product = post(self.catalog + '/products', {'number': 'M-25', 'name': 'Montageschiene 25 mm',
            'groupId': self.group, 'manufacturerId': self.maker, 'makerNumber': 'M-25', 'features': [],
            'suppliers': [{'supplier': 'FK', 'number': 'MS-25'}]})
        self.variant = product['variants'][0]['id']
        policy = {'revision': 0, 'minimum': '2', 'reorder': '4', 'target': '15', 'enabled': True, 'reason': 'Meldebestand'}
        self.work, self.construction = [post(self.levels, {'requestId': uid(), 'warehouse': code,
            'productId': product['product']['id'], 'variantId': self.variant, 'unit': 'STK', 'levels': policy})['id']
            for code in ('WERK', 'KAI')]
        post(self.card(self.work) + '/tracking', {'revision': 0, 'serial': False, 'batch': True, 'reason': 'Rückverfolgung'})
        self.project_line = self.demand(12, project=True)
        self.stock_line = self.demand(8)
        self.order_path = self.order_goods([self.project_line, self.stock_line])
        self.project_path, self.stock_path = [self.order_path + '/deliveries/' + key
                                             for key in (self.project_line, self.stock_line)]

    def demand(self, quantity, project=False, due=None):
        target = {'project': self.project} if project else {'warehouse': 'WERK'}
        return self.post(self.buy + '/demands', {'requestId': uid(), 'supplierId': self.supplier,
            'supplierItem': 'MS-25', 'variantId': self.variant, 'unitNet': '9.25', 'unit': 'STK',
            'quantity': str(quantity), 'neededBy': due or self.due} | target)['demand']['id']

    def order_goods(self, demands, send=True):
        orders = self.buy + '/orders'
        draft = self.post(orders, {'requestId': uid(), 'orderDate': self.ordered, 'demandIds': demands})
        path = orders + '/' + draft['id']
        if send:
            self.post(path + '/approvals', {'sequence': 1, 'revision': 1, 'net': draft['versions'][0]['net'],
                                             'reason': 'Material und Preise geprüft'})
            self.post(path + '/transmissions', {'sequence': 2, 'revision': 1,
                                                'supplierId': self.supplier, 'confirmed': True})
        return path

    def receipt(self, place, quantity, position, slip='LS-520'):
        return {'requestId': uid(), 'placeId': place, 'slip': slip, 'slipLine': position,
                'arrivedOn': self.today.isoformat(), 'quantity': str(quantity)}
