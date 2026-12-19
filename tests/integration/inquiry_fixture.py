from uuid import uuid4

from ids_smoke import prepare_ids


def prepare_inquiries(call, name):
    data = prepare_ids(call, name)
    root = '/' + data['tenantId']
    catalog = root + '/catalog'

    def post(path, body):
        return call('a', path, method='POST', body=body)

    third = post(root + '/purchasing/suppliers', {
        'number': 'WH', 'details': {'name': 'Werfthandel', 'street': 'Am Kai 4', 'city': 'Kiel',
                                    'postalCode': '24103', 'country': 'DE', 'active': True}})
    product = post(catalog + '/products/find', {'kind': 'internal', 'number': 'K-15'})
    article = product['product']
    variant = product['variants'][0]['id']
    call('a', catalog + '/products/' + article['id'], method='PUT', body={
        'revision': article['revision'], 'name': article['name'], 'features': [],
        'addSuppliers': [{'supplier': 'KL', 'number': 'KL-CU15'}, {'supplier': 'WH', 'number': 'WH-15'},
                         {'supplier': 'ALT', 'number': 'ALT-15'}, {'supplier': 'FREMD', 'number': 'F-15'}]})
    post(catalog + '/variants/' + variant + '/pricing/packs', {'code': 'BUND', 'factor': '5'})
    demand = post(data['office'] + '/demands', {
        'requestId': str(uuid4()), 'supplierId': data['supplierId'], 'supplierItem': 'IDS-15', 'variantId': variant,
        'quantity': '12', 'unit': 'MTR', 'unitNet': '3.60', 'warehouse': 'HZ-01', 'neededBy': '2030-01-15'})
    return data | {'third': third['id'], 'product': article['id'], 'variant': variant, 'demand': demand['demand']['id']}
