"""Run history checks with an existing quote and a second authorized person."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4


def verify_history(call, post, permit, base_grants, quote, payload, quotes, south, pdf, rendered, sql, require):
    company = quote['companyId']
    path = quotes + '/' + quote['id']
    history = path + '/revisions'
    entries = history + '?companyId=' + company
    detail = path + '?companyId=' + company + '&revision='
    basic = quote['variants'][0]
    fixed, kit, pack, cover, service = (row['id'] for row in basic['items'])

    def request(**overrides):
        return {'requestId': str(uuid4()), 'companyId': company, 'baseRevision': 1,
                'validUntil': '2026-04-15', 'reason': 'Wunsch des Bauvereins', 'changes': []} | overrides

    def adjust(key, selected=True, **amounts):
        return {'itemId': key, 'selected': selected} | amounts

    call('a', entries.replace(company, south), expected=404)
    post(history, request(companyId=south), 404)
    call('a', entries + '&before=0', expected=400)
    post(history, request(), 403, 'b')
    for invalid in [request(changes=[adjust(kit, quantity='3')]), request(changes=[adjust(fixed, unitNet='1')]),
                    request(changes=[adjust(pack)]), request(changes=[adjust(cover), adjust(cover)]),
                    request(changes=[adjust(str(uuid4()))]), request(changes=[{'itemId': service}]),
                    request(validUntil=quote['validUntil']), request(reason=' '), request(net='5.00'),
                    request(letters={'issued': '2026-03-05', 'german': payload['german']})]:
        post(history, invalid, 400)
    require(call('a', entries)['current'] == 1 and not call('b', entries)['canRevise']
            and call('b', entries)['items'][0]['reason'] is None,
            'Rejected revisions and missing source access leave the original ledger unchanged')

    # Change one variant, use the same positions and leave the other untouched.
    body = request(changes=[adjust(kit, False), adjust(pack, unitNet='1201.5'),
                            adjust(cover, quantity='2.25', unitNet='20.50'), adjust(service)])
    changed = post(history, body)
    net = changed['variants'][0]
    require(changed['id'] == quote['id'] and changed['revision'] == 2 and net['id'] == basic['id'] and
            [r['id'] for r in net['items']] == [r['id'] for r in basic['items']] and
            net['net'] == '1587.63' and net['packages'][0]['net'] == '1247.63' and
            changed['variants'][1] == quote['variants'][1] and changed['customer'] == quote['customer'] and
            changed['german'] == quote['german'] and changed['english'] == quote['english'],
            'A new revision keeps the same quote and item identities and rounds the new selection per line')
    post(history, request(), 409)
    post(history, body | {'reason': 'Geändert'}, 409)
    post(history, body | {'requestId': payload['requestId']}, 409)
    post(history.replace(quote['id'], str(uuid4())), body, 409)
    require(changed == post(history, body) == call('a', detail + '2') and call('a', detail + '1') == quote,
            'Replaying a revision returns its original contents and conflicts on altered input or quote ID')
    current = call('a', quotes + '?companyId=' + company)
    row = [i for i in current['items'] if i['id'] == quote['id']]
    require(len(row) == 1 and row[0]['revision'] == 2 and row[0]['validUntil'] == '2026-04-15',
            'Quote list contains just one row for the latest revision')
    old = rendered(pdf(quote, 'de'))
    new = rendered(pdf(changed, 'de'))
    english = rendered(pdf(changed, 'en'))
    require('Stand 1' in old and '1.251,75 EUR' in old and 'Stand 2' in new and '1.587,63 EUR' in new
            and 'Revision 2' in english and '1,587.63 EUR' in english and 'Wunsch des Bauvereins' not in new,
            'Each PDF names its own revision and excludes the internal reason')
    permit(2, *base_grants, 'sales.quotes.compose', 'sales.quotes.print', 'documents.templates.print',
           'catalog.products.read', 'catalog.assemblies.read', 'sales.estimates.read')
    contenders = [('a', request(baseRevision=2, validUntil='2026-05-01', reason='Neue Frist')),
                  ('b', request(baseRevision=2, validUntil='2026-05-10', reason='Ausführungsplanung'))]
    with ThreadPoolExecutor(max_workers=2) as pool:
        result = list(pool.map(lambda p: post(history, p[1], None, p[0]), contenders))
    require(sorted(result) == [200, 409], 'Concurrent revisions from two editors have exactly one successor')
    who, winner = contenders[result.index(200)]
    page = call('a', entries)
    prior = call('a', entries + '&before=3')
    latest = post(history, winner, account=who)
    require(page['current'] == 3 and page['canRevise'] and [r['revision'] for r in page['items']] == [3, 2, 1]
            and [r['parentRevision'] for r in page['items']] == [2, 1, None]
            and page['items'][0]['reason'] == winner['reason'] and page['items'][0]['actorId'] == call(who)['userId']
            and page['items'][1]['reason'] == body['reason'] and page['next'] is None
            and prior['items'] == page['items'][1:] and prior['current'] == 3
            and latest['validUntil'] == winner['validUntil'] and post(history, body) == changed,
            'History and replay preserve actor, reason, predecessor and the agreed revision even after another change')
    letters = {'issued': '2026-03-07', 'german': payload['german'] | {'title': 'Anschluss nach Begehung'},
               'english': payload['english'] | {'title': 'Connection after inspection'}}
    post(history, request(baseRevision=3, letters=letters | {'issued': '2026-03-01'}), 400)
    post(history, request(baseRevision=3, letters=letters | {'german': letters['german'] | {'edition': 99}}), 409)
    reissued = post(history, request(baseRevision=3, letters=letters, validUntil='2026-05-30'))
    current_pdf = rendered(pdf(reissued, 'en'))
    require(reissued['revision'] == 4 and 'Connection after inspection' in current_pdf and '07 Mar 2026' in current_pdf
            and 'Revision 4' in current_pdf and rendered(pdf(quote, 'de')) == old and rendered(pdf(changed, 'de')) == new,
            'Reissuing both language editions changes date and subject without changing historical letters')
    check = sql(f"SELECT revision,parent_revision FROM sales.quote_revision WHERE id='{quote['id']}' ORDER BY revision")
    require(check.stdout.splitlines() == ['1|', '2|1', '3|2', '4|3'],
            'Exactly four immutable rows survive the concurrent edit, rejected changes and replay')
    report = call('a', quotes + '/overview?companyId=' + company + '&through=2026-05-25')
    rows = call('a', quotes + '?companyId=' + company)['items']
    require(report['total'] == len(rows) == sum(row['count'] for row in report['days'])
            and report['active'] == len([q for q in rows if q['issued'] <= '2026-05-25' <= q['validUntil']])
            and report['expiring'] == len([q for q in rows if '2026-05-25' <= q['validUntil'] <= '2026-05-31'])
            and report['recent'][0]['id'] == quote['id'] and report['recent'][0]['revision'] == 4
            and set(report['recent'][0]) == set(rows[0]), 'Only the latest quote revision contributes to counts, deadlines and dates')
    return history, body, request(baseRevision=4, validUntil='2026-06-30')
