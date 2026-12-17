"""Customer signatures, staff decisions and portal isolation on the same live quote."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta, timezone
from json import dumps
from secrets import token_urlsafe
from subprocess import DEVNULL, run
from tempfile import NamedTemporaryFile
from uuid import uuid4

from order_conversion_smoke import verify_conversion
from order_document_smoke import verify_order_documents


def verify_approvals(call, post, permit, base_grants, request, quotes, south, sql, require, document, rendered):
    root = quotes.removesuffix('/sales/quotes')
    today = datetime.now(timezone.utc).date()

    def day(delta):
        return (today + timedelta(days=delta)).isoformat()

    def account():
        user = call('a', collection='users', method='POST', expected=201,
                    body={'handle': 'angebot.' + uuid4().hex[:12], 'displayName': 'Angebotsprüfung'})
        code = call('a', '/' + user['id'] + '/activation', collection='users', method='POST')['code']
        login = call(None, '/activate', collection='auth', method='POST',
                     body={'code': code, 'password': token_urlsafe(27), 'device': 'Portal'})
        return user['id'], login['access']

    user, session = account()
    other, outsider = account()

    def portal(path='', body=None, expected=200, token=session, tenant=root):
        return call(None, tenant + '/quotes' + path, collection='portal', access=token,
                    method='GET' if body is None else 'POST', body=body, expected=expected)

    def draft(**overrides):
        return post(quotes, request(**({'issued': day(-1), 'validUntil': day(14)} | overrides)))

    quote = draft()
    company = quote['companyId']
    customer = quote['customer']['id']
    path = quotes + '/' + quote['id']
    args = '?companyId=' + company + '&revision='
    history = path + '/revisions'
    grant = {'userId': user, 'companyId': company, 'customerId': customer, 'revision': 1,
             'reason': 'Preis und Ausführung abgestimmt', 'language': 'de'}

    def revise(revision):
        return {'requestId': str(uuid4()), 'companyId': company, 'baseRevision': revision,
                'validUntil': day(15 + revision), 'reason': 'Neue Frist', 'changes': []}

    def sign(publication, index=0):
        offer = publication['offer']
        variant = offer['variants'][index]
        return {'quoteId': offer['id'], 'revision': offer['revision'], 'variantId': variant['id'],
                'currency': offer['currency'], 'net': variant['net'], 'digest': publication['digest'],
                'signedName': 'Sina Hansen', 'confirmed': True}

    def withdraw(release):
        return {'companyId': company, 'revision': 1, 'releaseId': release, 'reason': 'Abstimmung offen'}

    call('a', root + '/quotes', collection='portal', expected=403)
    require(not portal()['items'] and call('a', path + '/approval' + args + '1')['canRelease'],
            'A draft is visible to the authorized reviewer but absent from the recipient portal')
    portal('/' + quote['id'] + '/accept', {}, 400)
    portal('/' + quote['id'] + '/accept', sign({'offer': quote, 'digest': '0' * 64}), 404)
    post(path + '/release', grant, 403, 'b')
    post(path + '/release', grant | {'reason': ''}, 400)
    post(path + '/release', grant | {'companyId': south}, 404)
    post(path + '/release', grant | {'customerId': str(uuid4())}, 404)
    post(path + '/release', grant | {'userId': str(uuid4())}, 404)
    post(path + '/release', grant | {'userId': call('a')['userId']}, 400)
    post(path + '/release', grant | {'language': 'fr'}, 400)
    post(path + '/release', grant | {'revision': 2}, 404)
    for unavailable in (draft(issued=day(-5), validUntil=day(-2)), draft(issued=day(2))):
        post(quotes + '/' + unavailable['id'] + '/release', grant, 409)
    require(not portal()['items'], 'No decision for a wrong company, account, customer or invalid date')

    released = post(path + '/release', grant)
    rid = released['release']['id']
    link = '/' + rid
    post(path + '/release', grant, 409)
    post(history, revise(1), 409)
    post(path + '/withdraw', withdraw(rid), 403, 'b')
    post(path + '/withdraw', withdraw(str(uuid4())), 404)
    portal(link + '/acceptance', expected=404)
    portal(link, token=outsider, expected=404)
    portal(link, tenant='/' + str(uuid4()), expected=404)
    view = portal(link)
    require(not portal(token=outsider)['items'] and len(portal()['items']) == 1 and
            released['state'] == 'released' and released['canWithdraw'] and not released['canRelease']
            and not call('a', history + '?companyId=' + company)['canRevise'] and
            all(key not in dumps(view) for key in ('assembly', 'actorId', 'estimateId', 'fieldId', 'formId',
                                                   'customerId', 'reason', 'signedName', 'protectedProof')),
            'Only the nominated session sees the immutable public projection without sources or internal reasons')
    result = post(path + '/withdraw', withdraw(rid))
    require(result['state'] == 'withdrawn' and result['release']['withdrawalReason'] == withdraw(rid)['reason']
            and not portal()['items'] and call('a', history + '?companyId=' + company)['canRevise'],
            'Withdrawal removes portal access and unlocks a new revision')
    portal(link, expected=404)
    portal(link + '/accept', sign(view), 404)
    post(path + '/release', grant, 409)
    second = post(history, revise(1))
    post(path + '/release', grant, 409)
    second_grant = grant | {'revision': 2, 'language': 'en'}
    released = post(path + '/release', second_grant)
    rid = released['release']['id']
    link = '/' + rid
    view = portal(link)
    terms = view['offer']
    require(terms['language'] == 'en' and terms['title'] == second['english']['title'] and
            terms['revision'] == 2 and [item['net'] for item in terms['variants']] == ['1251.75', '1640.00'],
            'Second release includes exactly the frozen English alternatives and their original prices')
    accept = link + '/accept'
    body = sign(view, 1) | {'ink': [[{'x': 21, 'y': 80}, {'x': 45, 'y': 20}, {'x': 63, 'y': 100}]]}
    for change, code in [({'userId': other}, 400), ({'confirmed': False}, 400), ({'quoteId': str(uuid4())}, 409),
                         ({'revision': 1}, 409), ({'digest': '0' * 64}, 409), ({'variantId': str(uuid4())}, 400),
                         ({'currency': 'GBP'}, 409), ({'net': '1251.75'}, 409), ({'signedName': ' '}, 400),
                         ({'signedName': 'Sina Hansen ⚙'}, 400),
                         ({'ink': [[{'x': 1, 'y': -1}, {'x': 42, 'y': 13}]]}, 400),
                         ({'ink': [[{'x': 1}, {'x': 42, 'y': 13}]]}, 400)]:
        portal(accept, body | change, code)
    portal(accept, body, 404, outsider)
    require(not portal(link)['accepted'], 'No forged price, stale edition, missing consent or malformed drawing signs a quote')
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda _: portal(accept, body, None), range(2)))
    require(sorted(results) == [200, 409], 'Concurrent customer submissions yield one immutable acceptance')
    portal(accept, body, 409)
    portal(link + '/acceptance', token=outsider, expected=404)
    proof = portal(link + '/acceptance')
    receipt = proof['acceptance']
    internal = path + '/acceptance' + args + '2'
    call('a', path + '/acceptance' + args + '1', expected=404)
    call('b', internal, expected=403)
    portal_pdf = '/portal' + root + '/quotes' + link + '/acceptance/pdf'
    staff_pdf = '/tenants' + path + '/acceptance/pdf' + args + '2'
    document(portal_pdf, None, 404, outsider)
    document(staff_pdf, 'b', 403)
    pdf = document(portal_pdf, None, session=session)
    with NamedTemporaryFile(suffix='.pdf') as source:
        source.write(pdf)
        source.flush()
        run(['qpdf', '--check', source.name], check=True, timeout=15, stdout=DEVNULL)
    text = rendered(pdf)
    require(text == rendered(document(staff_pdf, 'a')) and
            all(word in text for word in ('Acceptance record', 'Sina Hansen', '1,640.00 EUR', 'Comfort',
                                          receipt['id'], 'Revision 2', 'Accepted quotation')) and
            'Draft quotation' not in text and grant['reason'] not in text,
            'Acceptance PDFs match for both parties and include only the selected variant and its proof')
    post(path + '/withdraw', withdraw(rid) | {'revision': 2}, 409)
    post(history, revise(2), 409)
    permit(3, *base_grants, 'sales.quotes.proof')
    require(proof == call('a', internal) == call('b', internal) and proof['offer'] == terms and
            receipt['quoteId'] == quote['id'] and receipt['revision'] == 2 and receipt['userId'] == user and
            receipt['variantId'] == body['variantId'] and receipt['digest'] == view['digest'] and
            receipt['selected'] == [i['id'] for i in second['variants'][1]['items'] if i['selected']] and
            receipt['net'] == '1640.00' and receipt['ink'] == body['ink'] and receipt['signedName'] == body['signedName']
            and receipt['declaration'] == terms['variants'][1]['declaration'] and receipt['acceptedAt'].endswith('Z'),
            'Recipient and authorized office read the same dated signature, exact selected lines and amount')
    require(call('a', path + args + '2')['state'] == 'accepted' and
            call('a', path + args + '1')['state'] == 'withdrawn',
            'Detailed views show separate decisions for the two revisions')
    status = call('a', path + '/approval' + args + '2')
    summary = call('a', quotes + '/overview?companyId=' + company + '&through=' + day(0))
    listing = call('a', quotes + '?companyId=' + company)
    require(status['state'] == 'accepted' and status['canReadProof'] and not status['canWithdraw'] and
            portal()['items'][0]['accepted'] and next(q['state'] for q in listing['items'] if q['id'] == quote['id']) == 'accepted'
            and all(body['signedName'] not in dumps(item) and 'ink' not in dumps(item)
                    for item in (status, listing, summary, portal(link), portal(), call('a', history + '?companyId=' + company))),
            'Lists and history expose state but no signature or evidence data')
    encrypted = sql(f"SELECT protected_proof FROM sales.quote_decision WHERE release_id='{rid}'").stdout.strip()
    require(len(encrypted) > 64 and body['signedName'] not in encrypted and
            sql("SELECT sales.quote_approval_grants_ok()", role='craftos_host_runtime').stdout.strip() == 't' and
            sql("SELECT (SELECT count(*) FROM sales.quote_release),(SELECT count(*) FROM sales.quote_decision)",
                role='craftos_host_runtime').stdout.strip() == '0|0',
            'Only sealed evidence is persisted and unscoped runtime reads expose no releases or outcomes')

    contested = draft()
    contest = quotes + '/' + contested['id']
    opening = post(contest + '/release', grant)['release']['id']
    target = '/' + opening
    confirmation = sign(portal(target))
    with ThreadPoolExecutor(max_workers=2) as pool:
        close = pool.submit(post, contest + '/withdraw', withdraw(opening), None)
        sign_now = pool.submit(portal, target + '/accept', confirmation, None)
        outcomes = (close.result(), sign_now.result())
    require(outcomes in ((200, 409), (200, 404), (409, 200)) and
            sql(f"SELECT count(*) FROM sales.quote_decision WHERE release_id='{opening}'").stdout.strip() == '1',
            'Withdrawal and acceptance compete for the same final decision')
    if outcomes[0] == 200:
        portal(target, expected=404)
    else:
        portal(target + '/acceptance')

    typed = draft()
    simple = '/' + post(quotes + '/' + typed['id'] + '/release', grant)['release']['id']
    typed_proof = portal(simple + '/accept', sign(portal(simple)))
    require(typed_proof == portal(simple + '/acceptance') and typed_proof['acceptance']['ink'] is None and
            typed_proof['acceptance']['signedName'] == 'Sina Hansen',
            'Typed signature is available without drawing')

    parallel = draft()
    candidate = quotes + '/' + parallel['id']
    with ThreadPoolExecutor(max_workers=2) as pool:
        release = pool.submit(post, candidate + '/release', grant, None)
        change = pool.submit(post, candidate + '/revisions', revise(1), None)
        outcomes = (release.result(), change.result())
    require(sorted(outcomes) == [200, 409], 'A new revision and release of its predecessor cannot both win')
    pending = quotes + '/' + draft()['id']
    pending_id = post(pending + '/release', grant)['release']['id']

    basis = verify_conversion(call, post, permit, base_grants, require, sql, quotes, south, second, grant,
                              proof, typed_proof, pending, revise)
    require(portal(link + '/acceptance') == proof, 'A follow-up and transfer preserve the original portal proof')

    verify_order_documents(call, post, permit, base_grants, require, sql, quotes, south, draft, grant, portal,
                           sign, document, rendered, session, outsider)

    def withdraw_without_text():
        call('a', pending + args + '1', expected=404)
        state = call('a', pending + '/approval' + args + '1')
        require(state['canWithdraw'] and state['release']['id'] == pending_id and
                post(pending + '/withdraw', withdraw(pending_id))['state'] == 'withdrawn',
                'A field restriction still allows withdrawing a published copy without revealing its contents')
        portal('/' + pending_id, expected=404)
        call('a', internal, expected=404)
        call('a', basis, expected=404)

    return withdraw_without_text
