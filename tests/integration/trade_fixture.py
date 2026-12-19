from uuid import uuid4

from ids_smoke import prepare_ids


def prepare_trade(call, name):
    data = prepare_ids(call, name)
    catalog = '/' + data['tenantId'] + '/catalog'
    office = data['office']

    def post(path, body):
        return call('a', path, method='POST', body=body)

    view = post(catalog + '/products/find', {'kind': 'internal', 'number': 'V-22'})
    article = view['product']
    standard = view['variants'][0]['id']
    updated = post(catalog + '/products/' + article['id'] + '/variants', {
        'revision': article['revision'], 'code': 'WAND', 'name': 'Wandmontage'})
    variant = next(row['id'] for row in updated['variants'] if row['code'] == 'WAND')
    post(catalog + '/variants/' + variant + '/pricing/basis', {'unit': 'PCE', 'currency': 'EUR'})
    demand = post(office + '/demands', {
        'requestId': str(uuid4()), 'supplierId': data['supplierId'], 'supplierItem': 'IDS-22', 'variantId': standard,
        'quantity': '3', 'unit': 'PCE', 'unitNet': '6.30', 'warehouse': 'HZ-01', 'neededBy': '2030-01-15'})
    order = post(office + '/orders', {'requestId': str(uuid4()), 'orderDate': '2027-01-01',
                                     'demandIds': [demand['demand']['id']]})
    post(office + '/orders/' + order['id'] + '/approvals', {
        'sequence': 1, 'revision': 1, 'net': order['versions'][0]['net'], 'reason': 'Muster für das Testpostfach'})
    return data | {'product': article['id'], 'variant': variant, 'standard': standard,
                   'maker': view['manufacturer']['id'], 'group': view['group']['id'],
                   'order': order['id'], 'number': order['number']}
