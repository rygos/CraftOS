"""Cross-module P03 acceptance with one real accepted edition, contract, invoice and UBL download."""
from hashlib import sha256
from uuid import uuid4
from xml.etree import ElementTree


def verify_quote_invoice(call, post, require, root, order, version, proof, document):
    billing = root + '/billing'
    today = call('a', billing)['today']
    company = billing + '/companies/' + order['companyId']
    customer = company + '/customers/' + order['customerId']
    files = company + '/files'
    profile = {'revision': 0, 'effective': today, 'version': 'Freigabe Musterrechnung', 'street': 'Kajenweg 22',
               'postalCode': '28195', 'city': 'Bremen', 'vatId': 'DE123456789', 'contact': 'Anja Nord',
               'phone': '+49 421 000000', 'email': 'rechnung@example.invalid', 'iban': 'DE79000000001234567890',
               'taxBasisPoints': 1900, 'paymentDays': 14, 'approvalRequired': False, 'autoDispatch': False,
               'confirmed': True, 'evidence': 'Testvorgabe für diese Gesellschaft'}
    post(company + '/rules', profile)
    source = call('a', customer + '/orders/' + order['id'])
    party = source['recipient']['party']
    route = {key: party[key] for key in ('recipientId', 'customerRevision', 'recipientRevision', 'addressId')}
    route.update(revision=0, kind='b2b', email='rechnung@kunde.example.invalid', buyerReference='BAU-539',
                 vendorNumber='LIE-17', evidence='Testanschrift bestätigt', confirmed=True)
    post(customer + '/recipient', route)
    draft = {'customerId': order['customerId'], 'orderId': order['id'], 'contractId': version['id'],
             'recipientRevision': 1, 'ruleRevision': 1, 'serviceDate': today, 'months': 0,
             'subject': order['title'], 'orderReference': 'BAU-539', 'propertyService': False}
    request = {'requestId': str(uuid4()), 'draft': draft}
    post(files, request | {'draft': draft | {'net': '1.00'}}, 400)
    post(files, request | {'draft': draft | {'contractId': str(uuid4())}}, 409)
    prepared = post(files, request)
    command = {'revision': prepared['revision'], 'digest': prepared['digest'], 'action': 'issue',
               'confirmed': True, 'reason': 'Leistung und Vertrag abgeglichen'}
    origin = files + '/' + prepared['id']
    post(origin, command, 403, 'b')
    issued, = post(origin, command)['invoices']
    record = issued['document']
    terms = record['terms']
    source_order = terms['order']
    require(source_order['lines'][0]['unit'] == 'PAU' and source_order['lines'][0]['unitCode'] == 'LS',
            'A calculation transferred as a quoted lump sum reaches billing with its standard unit code')
    receipt = proof['acceptance']
    accepted = next(v for v in proof['offer']['variants'] if v['id'] == receipt['variantId'])
    lines = [{k: row[k] for k in ('name', 'quantity', 'unit', 'net')} for row in accepted['items'] if row['selected']]
    require(source_order['orderId'] == order['id'] and source_order['number'] == order['number']
            and source_order['contractId'] == version['id'] and source_order['net'] == receipt['net'] == '1251.75'
            and lines == version['work']['lines'] == [{k: row[k] for k in lines[0]} for row in source_order['lines']]
            and terms['route']['party']['customerId'] == order['customerId']
            and terms['totals'] == {'net': '1251.75', 'tax': '237.83', 'gross': '1489.58',
                                    'payable': '1489.58', 'rate': '19'},
            'P03 acceptance follows the same portal variant through order, contract, selected lines and invoice totals')
    xml = document('/tenants' + company + '/invoices/' + record['id'] + '/original', 'a', xml=True)
    root_element = ElementTree.fromstring(xml)
    rows = root_element.findall('{*}InvoiceLine')
    require(sha256(xml).hexdigest().upper() == issued['digest'] and root_element.findtext('{*}ID') == record['number']
            and root_element.findtext('.//{*}PayableAmount') == '1489.58'
            and root_element.findtext('.//{*}TaxAmount') == '237.83'
            and root_element.findtext('.//{*}AccountingCustomerParty//{*}StreetName') == 'Am Speicher 17'
            and [r.findtext('{*}Item/{*}Name') for r in rows] == [line['name'] for line in lines]
            and [r.findtext('{*}LineExtensionAmount') for r in rows] == [line['net'] for line in lines]
            and [r.findtext('{*}InvoicedQuantity') for r in rows] == [line['quantity'] for line in lines]
            and [r.find('{*}InvoicedQuantity').attrib['unitCode'] for r in rows] ==
                [line['unitCode'] for line in source_order['lines']],
            'P03 download preserves all accepted quantities, units, position values, billing address and amount due')
