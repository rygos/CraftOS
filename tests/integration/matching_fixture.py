from base64 import b64encode
from datetime import timedelta
from decimal import Decimal, ROUND_HALF_UP
from xml.etree import ElementTree as ET

from goods_fixture import GoodsWorkshop
from movement_fixture import uid


def invoice_xml(template, today, reference, number, lines, seller='Förde Kabeltechnik'):
    ns = {'cbc': 'urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2',
          'cac': 'urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2'}
    bill = ET.fromstring(template)

    def set_text(root, field, value):
        root.find(field, ns).text = str(value)

    set_text(bill, 'cbc:ID', number)
    set_text(bill, 'cac:OrderReference/cbc:ID', reference)
    for section, party in [('Supplier', seller), ('Customer', 'Elbwerk Elektrotechnik')]:
        set_text(bill, 'cac:Accounting' + section + 'Party//cbc:RegistrationName', party)
    address = bill.find('cac:AccountingSupplierParty//cac:PostalAddress', ns)
    set_text(address, 'cbc:StreetName', 'Steg 7')
    set_text(address, 'cbc:CityName', 'Kiel')
    set_text(address, 'cbc:PostalZone', '24103')
    set_text(bill, 'cac:PaymentMeans/cac:PayeeFinancialAccount/cbc:Name', seller)
    set_text(bill, 'cac:PaymentMeans/cbc:PaymentID', number)
    set_text(bill, 'cbc:IssueDate', today)
    set_text(bill, 'cbc:DueDate', today + timedelta(days=14))
    set_text(bill, 'cac:Delivery/cbc:ActualDeliveryDate', today)
    for tag in ('cbc:Note', 'cac:OrderReference/cbc:SalesOrderID'):
        node = bill.find(tag, ns)
        if node is not None:
            (bill if tag.startswith('cbc:') else bill.find('cac:OrderReference', ns)).remove(node)
    entries = bill.findall('cac:InvoiceLine', ns)
    for entry in entries:
        bill.remove(entry)
    net = Decimal('0.00')
    for position, title, quantity, price in lines:
        row = ET.fromstring(ET.tostring(entries[0]))
        amount = (Decimal(price) * Decimal(quantity)).quantize(Decimal('.01'), ROUND_HALF_UP)
        net += amount
        set_text(row, 'cbc:ID', position)
        set_text(row, 'cbc:LineExtensionAmount', amount)
        set_text(row, 'cac:Item/cbc:Name', title)
        set_text(row, 'cac:Item/cac:ClassifiedTaxCategory/cbc:Percent', 19)
        set_text(row, 'cac:Price/cbc:PriceAmount', price)
        for tag, count in [('cbc:InvoicedQuantity', quantity), ('cac:Price/cbc:BaseQuantity', 1)]:
            row.find(tag, ns).set('unitCode', 'C62')
            set_text(row, tag, count)
        bill.append(row)
    tax = (net * Decimal('0.19')).quantize(Decimal('.01'), ROUND_HALF_UP)
    total = bill.find('cac:TaxTotal', ns)
    for extra in total.findall('cac:TaxSubtotal', ns)[1:]:
        total.remove(extra)
    set_text(total, 'cbc:TaxAmount', tax)
    set_text(total, 'cac:TaxSubtotal/cbc:TaxAmount', tax)
    set_text(total, 'cac:TaxSubtotal/cbc:TaxableAmount', net)
    set_text(total, 'cac:TaxSubtotal/cac:TaxCategory/cbc:Percent', 19)
    for tag, amount in [('LineExtensionAmount', net), ('TaxExclusiveAmount', net),
                        ('TaxInclusiveAmount', net + tax), ('PayableAmount', net + tax)]:
        set_text(bill, 'cac:LegalMonetaryTotal/cbc:' + tag, amount)
    return ET.tostring(bill, encoding='utf-8')


class MatchingWorkshop(GoodsWorkshop):
    article = 'Montageschiene 25 mm'

    def __init__(self, base, accounts, template, name='Einkauf · Rechnungsabgleich'):
        super().__init__(base, accounts, name)
        self.template = template
        self.invoices = self.root + '/billing/companies/' + self.company
        self.file = self.root + '/projects/customers/' + self.customer + '/projects/' + self.project['projectId'] + '/file'
        owner = self.call('a')['userId']
        site = self.post(self.root + '/crm/customers/' + self.customer + '/properties',
                         {'number': 'S-12', 'name': 'Speicher am Kai'})['property']['id']
        self.change(leaderId=owner)
        self.change(order={'orderId': self.order['orderId'], 'responsibleId': owner})
        self.change(site={'propertyId': site, 'readers': []})
        state = self.change(package={'title': 'Montage der Kabelwege', 'orderId': self.order['orderId'],
                                     'siteId': site, 'trade': 'Elektro', 'responsibleId': owner,
                                     'start': '2027-03-01', 'end': '2027-09-01', 'done': False})
        self.package = state['packages'][0]['id']
        self.change(entry={'packageId': self.package, 'stage': 'plan', 'metric': 'cost',
                           'unit': 'EUR', 'amount': '120', 'source': 'Kostenansatz für AU-207'})
        self.change(entry={'packageId': self.package, 'stage': 'plan', 'metric': 'material',
                           'material': self.article, 'amount': '12', 'unit': 'STK', 'source': 'Materialplan für AU-207'})
        plan = self.call('a', self.buy + '/projects/' + self.customer + '/' + self.project['projectId'])
        demand = self.post(self.buy + '/demands', {'requestId': uid(), 'supplierId': self.supplier,
            'supplierItem': 'MS-25', 'variantId': self.variant, 'unitNet': '9.25', 'neededBy': self.due,
            'project': self.project | {'planId': plan['items'][0]['id'], 'projectRevision': plan['revision']},
            'releasePlan': True})['demand']['id']
        self.path = self.order_goods([demand])
        self.delivery = self.path + '/deliveries/' + demand
        self.reference = self.call('a', self.path)['number']

    def change(self, **changes):
        state = self.call('a', self.file)
        return self.post(self.file, {'revision': state['revision']} | changes)

    def accept(self, quantity, line, decision='accepted', book=True, delivery=None, place=None):
        arrivals = (delivery or self.delivery) + '/receipts'
        data = self.post(arrivals, self.receipt(place or self.gate, quantity, line, 'LS-207'))
        lot = next(row for row in data['receipts'] if row['slipLine'] == line)
        path = arrivals + '/' + lot['id']
        self.post(path + '/checks', {'revision': 0, 'decision': decision, 'reason': 'Sichtprüfung am Kai'})
        if book:
            self.post(path + '/postings', {'revision': 1, 'batch': 'K-207'})
        return path

    def handoff(self, number, quantity, price='9.25', seller='Förde Kabeltechnik', reference=None, lines=None,
                transfer=True):
        xml = invoice_xml(self.template, self.today, reference or self.reference, number,
                          lines or [('1', self.article, quantity, price)], seller)
        inbox = self.invoices + '/incoming'
        data = self.post(inbox, {'format': 'ubl', 'original': b64encode(xml).decode(), 'confirmed': True})
        if data['inspection']['status'] != 'checked':
            raise ValueError(data['inspection']['reason'])
        if not transfer:
            return data
        return self.post(inbox + '/' + data['id'] + '/transfer', {'digest': data['digest'],
            'orderReference': reference or self.reference, 'confirmed': True})

    def shared_invoice(self):
        projects = self.root + '/projects/customers/' + self.customer + '/projects'
        project = self.post(projects, {'companyId': self.company, 'number': 'PR-53', 'name': 'Werkstatt am Hafen'})
        second = projects + '/' + project['id'] + '/file'

        def adjust(**changes):
            return self.post(second, {'revision': self.call('a', second)['revision']} | changes)

        owner = self.call('a')['userId']
        site = self.post(self.root + '/crm/customers/' + self.customer + '/properties',
                         {'number': 'S-53', 'name': 'Nordhalle'})['property']['id']
        adjust(leaderId=owner)
        adjust(order={'orderId': self.other['orderId'], 'responsibleId': owner})
        adjust(site={'propertyId': site, 'readers': []})
        adjust(package={'title': 'Stromversorgung der Ladeplätze', 'orderId': self.other['orderId'], 'siteId': site,
                        'trade': 'Elektro', 'responsibleId': owner, 'start': '2027-03-01', 'end': '2027-09-01',
                        'done': False})
        network = self.levels.removesuffix('/levels') + '/warehouses'
        branch = self.call('a', self.main)['warehouse']['branch']['id']
        dock = self.post(network, {'code': 'HALLE', 'name': 'Baustelle Nordhalle', 'kind': 'site',
            'branchId': branch, 'assignment': 'PR-53',
            'firstPlace': {'location': 'EG', 'locationName': 'Erdgeschoss', 'code': '01', 'name': 'Rampe'}})
        gate = self.call('a', network + '/' + dock['id'])['places'][0]['id']
        product = self.post(self.catalog + '/products', {'number': 'M-44', 'name': 'Sicherung 16 A',
            'groupId': self.group, 'manufacturerId': self.maker, 'makerNumber': 'M-44', 'features': [],
            'suppliers': [{'supplier': 'FK', 'number': 'S-44'}]})
        variant = product['variants'][0]['id']
        policy = {'revision': 0, 'minimum': '2', 'reorder': '4', 'target': '15', 'enabled': True, 'reason': 'Vorrat'}
        self.post(self.levels, {'requestId': uid(), 'warehouse': 'HALLE', 'productId': product['product']['id'],
                                'variantId': variant, 'unit': 'STK', 'levels': policy})
        demand = self.post(self.buy + '/demands', {'requestId': uid(), 'supplierId': self.supplier,
            'supplierItem': 'S-44', 'variantId': variant, 'unitNet': '2.50', 'unit': 'STK', 'quantity': '5',
            'neededBy': self.due, 'project': {'customerId': self.customer, 'projectId': project['id']}})['demand']['id']
        first = self.demand(2, project=True)
        order = self.order_goods([first, demand])
        self.accept(2, 7, delivery=order + '/deliveries/' + first)
        receipt = self.accept(5, 8, book=False, delivery=order + '/deliveries/' + demand, place=gate)
        self.post(receipt + '/postings', {'revision': 1})
        lines = [('1', self.article, 2, '9.25'), ('2', 'S-44', 5, '2.50')]
        source = self.handoff('RE-219', 1, reference=self.call('a', order)['number'], lines=lines)
        return self.comparison(source), second, adjust

    def reserve(self):
        return self.post(self.card(self.construction) + '/reservations', {
            'requestId': uid(), 'order': self.order, 'placeId': self.gate, 'quantity': '12', 'batch': 'K-207',
            'reason': 'Montage der Kabelwege · AU-207'})

    def comparison(self, transfer):
        return self.invoices + '/purchases/' + transfer['incomingId'] + '/match'

    def allow_review(self, revision):
        self.allow(revision, *self.read, 'purchasing.claims.read', 'billing.purchases.read', 'billing.incoming.read',
                   'billing.invoices.read', 'crm.addresses.read',
                   'projects.costs.read', 'projects.orders.read', 'crm.properties.read', 'projects.values.approve')


def example(base, accounts, template, name='Elektro · Auftragsprüfung 207'):
    shop = MatchingWorkshop(base, accounts, template, name)
    shop.accept(7, 1)
    shop.accept(5, 2)
    shop.reserve()
    wrong = shop.handoff('RE-207-B', 12, '9.75')
    right = shop.handoff('RE-207-A', 12)
    shop.allow_review(1)
    shop.post(shop.site + '/access', {'revision': 0, 'access': 'read', 'membershipId': shop.member,
                                      'reason': 'Eingang am Kai prüfen'})
    return shop, right, wrong
