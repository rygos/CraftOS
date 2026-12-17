"""Convert only the accepted edition, with no second order on retries or concurrent requests."""
from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import uuid4


def verify_conversion(call, post, permit, base_grants, require, sql, quotes, south, second, grant,
                      proof, typed_proof, pending, revise):
    root = quotes.removesuffix('/sales/quotes')
    receipt = proof['acceptance']
    published = proof['offer']
    party = second['customer']
    company = second['companyId']
    approved = quotes + '/' + second['id']
    history = approved + '/revisions'
    orders = root + '/projects/customers/' + party['id'] + '/orders'
    target = root + '/projects/orders/from-quote/'
    path = target + second['id']
    query = '?companyId=' + company + '&revision='
    data = {'revision': 2, 'acceptanceId': receipt['id'], 'companyId': company}
    call('b', path + query + '2', expected=403)
    post(path, data, 403, 'b')
    post(path, data | {'net': '10.00'}, 400)
    post(path, data | {'customerId': party['id']}, 400)
    post(path, data | {'companyId': south}, 404)
    post(path, data | {'revision': 1}, 409)
    post(path, data | {'acceptanceId': typed_proof['acceptance']['id']}, 409)
    post(target + pending.split('/')[-1], data | {'revision': 1}, 409)
    call('a', path + query + '0', expected=400)
    call('a', path + query + '3', expected=404)
    call('a', path.replace(root, '/' + str(uuid4())) + query + '2', expected=404)
    require(call('a', history + '?companyId=' + company)['canFollowUp'] and
            sql(f"SELECT count(*) FROM projects.order_origin WHERE company_id='{company}'").stdout.strip() == '0',
            'Pending, withdrawn, unknown, mismatched and out-of-scope quotations create no contract links')

    last_line = second['variants'][1]['items'][-1]
    follow_up = revise(2) | {'internalFollowUp': True, 'reason': 'Möglicher Zusatzaufwand',
                            'changes': [{'itemId': last_line['id'], 'quantity': '9', 'selected': True}]}
    overview = quotes + '/overview?companyId=' + company + '&through=' + second['issued']
    before = call('a', overview)
    newer = post(history, follow_up)
    post(approved + '/release', grant | {'revision': 3}, 409)
    post(history, revise(3) | {'internalFollowUp': True}, 409)
    post(path, data | {'revision': 3}, 409)
    state = call('a', approved + '/approval' + query + '3')
    after = call('a', overview)
    require(before['active'] == after['active'] and after['recent'][0]['acceptedRevision'] == 2 and
            after['recent'][0]['id'] == second['id'] and newer['acceptedRevision'] == 2,
            'A follow-up does not reopen a closed quotation in dashboard metrics')
    require(newer['revision'] == 3 and newer['state'] == 'draft' and newer['variants'][1]['net'] == '2200.00' and
            post(history, follow_up) == newer and state['state'] == 'draft' and not state['canRelease'] and
            state['acceptedRevision'] == 2 and not state['canReadOrder'] and
            call('a', history + '?companyId=' + company)['acceptedRevision'] == 2,
            'An explicit later draft is possible without changing or superseding the accepted second edition')

    preview = call('a', path + query + '2')
    terms = preview['terms']
    choice = published['variants'][1]
    require(preview['canCreate'] and preview['order'] is None and preview['convertedBy'] is None and
            all(terms[key] == receipt[key] for key in ('quoteId', 'revision', 'releaseId', 'acceptedAt', 'digest',
                'companyId', 'customerId', 'language', 'variantId', 'variant', 'currency', 'net')) and
            terms['acceptanceId'] == receipt['id'] and terms['net'] == '1640.00' and terms['variant'] == 'Comfort' and
            terms['addresses'] == party['addresses'] and terms['addresses'][0]['street'] == 'Am Speicher 17' and
            terms['customerName'] == party['name'] and terms['customerNumber'] == party['number'] and
            terms['customerRevision'] == party['revision'] and terms['packages'] == choice['packages'] and
            all(terms[key] == published[key] for key in ('header', 'company', 'issued', 'validUntil', 'recipient',
                                                       'title', 'introduction')) and
            terms['items'] == [{k: v for k, v in i.items() if k != 'selected'} for i in choice['items'] if i['selected']]
            and [i['name'] for i in terms['items']] == ['Planning', 'Connection service', 'Rework'] and
            all(key not in dumps(preview) for key in ('signedName', '"ink"', 'userId', 'assembly', 'estimateId',
                                                      'Fitting kit', 'Cover', 'protectedProof', 'declaration')),
            'Conversion copies the signed selection, exact terms, dates, party and address without signature data')

    other = post(orders, {'companyId': company, 'number': 'au-000001', 'title': 'Vorhandener Auftrag'})
    call('a', orders + '/' + other['id'] + '/basis', expected=404)
    with ThreadPoolExecutor(max_workers=2) as pool:
        first, retry = pool.map(lambda _: post(path, data), range(2))
    order = first['order']
    original = orders + '/' + order['id']
    basis = original + '/basis'
    require(first == retry == post(path, data) == call('a', path + query + '2') == call('a', basis) and
            first['terms'] == terms and not first['canCreate'] and first['convertedBy'] == call('a')['userId'] and
            order['number'] == 'AU-000002' and order['fromQuote'] and order['title'] == published['title'] and
            order['companyId'] == company and order['customerId'] == party['id'] and call('a', original) == order,
            'Concurrent creation and retries return one identical order, skipping an existing company number')
    feed = call('a', root + '/crm/customers/' + party['id'] + '/activity')
    events = [e for e in feed['events'] if e['id'] == order['id']]
    require(len(events) == 1 and events[0]['kind'] == 'order' and events[0]['title'].startswith('AU-000002 · ') and
            events[0]['at'] == order['occurredAt'] and events[0]['companyId'] == company,
            'Customer history exposes exactly one matching order at the audited transfer time')
    call('a', basis.replace(party['id'], str(uuid4())), expected=404)
    call('b', basis, expected=403)
    permit(4, *base_grants, 'projects.orders.read')
    post(path, data, 403, 'b')
    call('b', approved + '/acceptance' + query + '2', expected=403)
    permitted = call('b', approved + '/approval' + query + '2')
    require(call('b', basis) == first and permitted['canReadOrder'] and not permitted['canReadProof'] and
            permitted['release'] is None, 'Order readers see the agreed basis without release account or signature')
    typed = typed_proof['acceptance']
    second_path = target + typed['quoteId']
    second_input = {'companyId': company, 'revision': 1, 'acceptanceId': typed['id']}
    require(not call('b', second_path + query + '1')['canCreate'], 'Readers have a preview without the creation action')
    post(second_path, second_input, 403, 'b')
    permit(5, *base_grants, 'projects.orders.read', 'projects.orders.edit')
    created = post(second_path, second_input, 200, 'b')
    require(created['order']['number'] == 'AU-000003' and created['terms']['net'] == '1251.75' and
            created['convertedBy'] == call('b')['userId'] and created == post(second_path, second_input),
            'A delegated employee can transfer a typed acceptance and retries preserve the original actor')
    permit(6, 'crm.customers.read', 'crm.addresses.read', 'projects.orders.read')
    call('b', basis, expected=403)
    require('fromQuote' not in call('b', original), 'A revoked sales permission hides the basis on the order')
    require(sql(f"SELECT count(*) FROM projects.order_origin WHERE company_id='{company}'").stdout.strip() == '2' and
            sql(f"SELECT count(*) FROM projects.order_origin WHERE order_id='{order['id']}' AND revision=2 "
                f"AND acceptance_id='{receipt['id']}' AND quote_id='{second['id']}' "
                f"AND digest='{receipt['digest']}' AND customer_id='{party['id']}'").stdout.strip() == '1' and
            sql('SELECT projects.order_origin_grants_ok(),count(*) FROM projects.order_origin',
                role='craftos_host_runtime').stdout.strip() == 't|0',
            'Exactly two unique origins exist in this company and unscoped runtime reads return none')
    return basis
