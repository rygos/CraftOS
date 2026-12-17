"""Check order numbering, issue and separate portal delivery against the live API."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from subprocess import DEVNULL, run
from tempfile import NamedTemporaryFile
from uuid import uuid4

from quote_to_invoice_smoke import verify_quote_invoice


def verify_order_documents(call, post, permit, base_grants, require, sql, quotes, south, draft, grant, portal,
                           sign, document, rendered, session, outsider):
    root = quotes.removesuffix('/sales/quotes')
    company, customer = grant['companyId'], grant['customerId']
    orders = root + '/projects/customers/' + customer + '/orders'
    settings = root + '/projects/companies/' + company + '/order-series'
    configuration = {'revision': 0, 'pattern': 'bw-{JJJJ}-{NR}', 'digits': 4, 'first': 75, 'reason': 'Aufträge Bau'}

    def configure(data, expected=200, account='a'):
        return call(account, settings, method='PUT', body=configuration | data, expected=expected)

    before = call('a', settings)
    configure({}, 403, 'b')
    for invalid in ({'pattern': 'KW-{XX}'}, {'pattern': 'A-{nr}-{NR}'}, {'digits': 0}, {'reason': ''}):
        configure(invalid, 400)
    configure({'first': 3}, 409)
    require(before == call('a', settings) and before['next'] == 4 and before['example'] == 'AU-000004' and
            call('a', settings.replace(company, south))['next'] == 1,
            'Invalid, decreasing and unauthorized number settings leave both company sequences unchanged')
    changed = configure({})
    configure({}, 409)
    peer = call('b', settings)
    require(changed['next'] == 75 and changed['revision'] == 1 and changed['canChange'] and
            not peer['canChange'] and peer['reason'] is None and peer['changedBy'] is None,
            'Readers can see the number format without internal change details or configuration rights')

    quote = draft()
    rid = '/' + post(quotes + '/' + quote['id'] + '/release', grant)['release']['id']
    proof = portal(rid + '/accept', sign(portal(rid)))
    accepted = root + '/projects/orders/from-quote/' + quote['id']
    data = {'revision': 1, 'companyId': company, 'acceptanceId': proof['acceptance']['id']}
    direct = {'companyId': company, 'title': 'Raumteiler', 'requestId': str(uuid4())}
    post(orders, {'companyId': company, 'title': 'Andere', 'number': 'A-7'}, 409)
    with ThreadPoolExecutor(max_workers=2) as pool:
        left = pool.submit(post, accepted, data)
        right = pool.submit(post, orders, direct)
        offer, other = left.result()['order'], right.result()
    post(orders, direct | {'title': 'Neue Räume'}, 409)
    require(post(orders, direct) == other and post(accepted, data)['order'] == offer and
            sorted(int(i['number'].split('-')[-1]) for i in [offer, other]) == [75, 76] and
            all(i['number'].startswith('BW-' + str(datetime.fromisoformat(i['occurredAt']).year) + '-00')
                for i in [offer, other]) and call('a', settings)['next'] == 77,
            'Simultaneous direct and accepted orders get distinct consecutive company numbers, stable on retries')
    updated = configure({'revision': 1, 'pattern': 'N-{JJ}.{MM}-{NR}', 'digits': 5, 'first': 100})
    final = post(orders, direct | {'requestId': str(uuid4())})
    require(final['number'].startswith('N-') and final['number'].endswith('-00100') and updated['revision'] == 2 and
            call('a', settings.replace(company, south))['revision'] == 0,
            'Format changes affect only future orders in the configured company')

    permit(7, *base_grants, 'projects.orders.read', 'portal.cases.share')
    for order in (other, offer):
        path = orders + '/' + order['id'] + '/confirmation'
        preview = call('a', path)
        issue = {'digest': preview['digest']}
        post(path, {'digest': 'F' * 64}, 409)
        post(path, issue, 403, 'b')
        post(path, issue | {'title': 'Fehler'}, 400)
        call('a', path.replace(customer, str(uuid4())), expected=404)
        document('/tenants' + path + '/pdf', 'a', 404)
        require(not call('b', path)['canIssue'] and preview['canIssue'] and preview['issuedAt'] is None and
                preview['letter']['number'] == order['number'], 'Only the checked original edition can be issued')
        with ThreadPoolExecutor(max_workers=2) as pool:
            issued, retry = pool.map(lambda _: post(path, issue), range(2))
        copy = document('/tenants' + path + '/pdf', 'a')
        with NamedTemporaryFile() as source:
            source.write(copy)
            source.flush()
            run(['qpdf', '--check', source.name], check=True, timeout=15, stdout=DEVNULL)
        text = rendered(copy)
        require(issued == retry == call('a', path) and issued['issuedAt'] and not issued['canIssue'] and
                issued['letter'] == preview['letter'] and issued['canSend'] and not call('b', path)['canSend'] and
                text == rendered(document('/tenants' + path + '/pdf', 'b')) and
                all(i in text for i in [order['number'], 'Auftragsbestätigung', 'Am Speicher 17', order['title']]),
                'Both confirmation PDFs retain the original number, recipient, order date and title after reconfiguration')
        if order == other:
            require(issued['letter']['net'] is None and 'ohne Preisangaben' in text and 'EUR' not in text,
                    'A direct order does not invent a quotation price')
    require('1.251,75 EUR' in text and 'Sina Hansen' not in text and 'Stand 1' in text and
            issued['letter']['net'] == '1251.75' and issued['letter']['quoteRevision'] == 1,
            'Issued offer-based confirmation shows accepted lines and amount without the signature')

    contract = orders + '/' + offer['id'] + '/contract'
    initial = {'delivery': '2027-02-27', 'reference': 'Annahme zur Montage', 'confirmed': True}
    call('b', contract, expected=403)
    post(contract, {'revision': 0, 'base': initial | {'lines': []}}, 400)
    version = post(contract, {'revision': 0, 'base': initial})['versions'][0]
    agreed = version['work']
    accepted_lines = [{k: row[k] for k in ('name', 'quantity', 'unit', 'net')}
                      for row in issued['letter']['lines']]
    require(agreed['currency'] == 'EUR' and agreed['net'] == '1251.75' and agreed['lines'] == accepted_lines and
            agreed['delivery'] == initial['delivery'],
            'A linked contract takes every accepted line and the total exclusively from the original offer')

    verify_quote_invoice(call, post, require, root, offer, version, proof, document)

    grants = root + '/portal/customers/' + customer + '/orders/' + offer['id'] + '/grants'
    link = post(grants, {'userId': grant['userId'], 'label': 'Montage am Hafen'})
    share = grants + '/' + link['id']
    target = share + '/confirmation'
    deliver = issue | {'userId': link['userId'], 'confirmed': True}
    customer_pdf = '/portal' + root + '/cases/' + link['id'] + '/confirmation/pdf'
    document(customer_pdf, None, 404, session)
    post(target, deliver, 403, 'b')
    post(target, deliver | {'confirmed': False}, 400)
    post(target, deliver | {'digest': '0' * 64}, 409)
    post(target, deliver | {'userId': str(uuid4())}, 404)
    document(customer_pdf, None, 404, session)
    sent = post(target, deliver)
    portal_list = call(None, root + '/cases', collection='portal', access=session)
    require(sent['confirmationSentAt'] and sent == post(target, deliver) == call('a', grants)[0] and
            portal_list['items'][0]['confirmation'] and rendered(document(customer_pdf, None, 200, session)) == text,
            'Only explicit delivery to the intended grant publishes the same confirmed contents once')
    document(customer_pdf, None, 404, outsider)
    call('a', share, method='DELETE', expected=204)
    post(target, deliver, 404)
    document(customer_pdf, None, 404, session)
    require(call('a', grants) == [] and sql('SELECT projects.order_documents_grants_ok(),'
            'portal.confirmation_grants_ok(),(SELECT count(*) FROM projects.order_letter),'
            '(SELECT count(*) FROM portal.order_confirmation)', role='craftos_host_runtime').stdout.strip() == 't|t|0|0',
            'Withdrawal and a different portal account deny copies, and unscoped SQL exposes no confirmations')
