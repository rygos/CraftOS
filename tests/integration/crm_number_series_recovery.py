"""Full backup continuity check inside the existing disposable restored receipt Host."""
from uuid import UUID, uuid4


TABLES = ('crm.number_series_edition', 'crm.number_series_floor', 'crm.customer_number_claim',
          'crm.property_number_claim', 'crm.property_create_receipt')


def verify_crm_number_restore(call, query, restored_name, scope, require):
    root = '/' + str(UUID(scope['tenant'][1:]))
    tid = root[1:]

    def content(name):
        return tuple(query(name, f"""SELECT count(*), coalesce(encode(sha256(convert_to(string_agg(to_jsonb(r)::text, ''
                      ORDER BY to_jsonb(r)::text COLLATE "C"),'UTF8')),'hex'),'') FROM {table} r WHERE tenant_id='{tid}'::uuid""")
                     for table in TABLES)

    original = content('craftos')
    require(all(int(item.split('|')[0]) > 0 for item in original) and content(restored_name) == original,
            'Restored exact CRM editions, floors, historical claims and property request receipts match original tenant')
    series = root + '/crm/number-series/'
    customers = root + '/crm/customers'
    properties = customers + '/' + str(UUID(scope['propertyCustomerId'])) + '/properties'
    customer_body = {'requestId': str(UUID(scope['customerRequest'])), 'customer': {
        'number': None, 'kind': 'private', 'name': 'Synthetischer Kunde', 'contacts': None}}
    property_body = {'requestId': str(UUID(scope['propertyRequest'])), 'number': None, 'name': 'Neues Objekt'}
    before = [call('a', series + kind)['next'] for kind in ('customer', 'property')]
    require(before == [scope['customerNext'], scope['propertyNext']], 'Restored independent CRM number floors match actual pre-backup state')
    customer = call('a', customers, method='POST', body=customer_body, expected=201)
    prop = call('a', properties, method='POST', body=property_body)
    require(customer['customer']['id'] == scope['customerId'] and customer['numberImmutable']
            and prop['property']['id'] == scope['propertyId'] and
            [call('a', series + kind)['next'] for kind in ('customer', 'property')] == before,
            'Restored exact customer and property response-loss replays do not allocate another number')
    next_customer = call('a', customers, method='POST', body=customer_body | {'requestId': str(uuid4())}, expected=201)
    next_property = call('a', properties, method='POST', body=property_body | {'requestId': str(uuid4())})
    require(next_customer['customer']['number'] == f'KD-{before[0]:04}' and next_property['property']['number'] == f'OB-{before[1]:04}',
            'Restored Host allocates exact next unused customer and property numbers')
    require(content('craftos') == original, 'All restored CRM operations leave source database unchanged')
