"""Exercise mode changes on an isolated, migrated PostgreSQL host with its real runtime role."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from uuid import UUID

from order_number_fixture import OrderFixture, uid

MAXIMUM = 999999999999


def simultaneous(*operations):
    with ThreadPoolExecutor(max_workers=len(operations)) as pool:
        futures = [pool.submit(operation) for operation in operations]
        return [future.result() for future in futures]


def verify_order_modes(base, accounts, sql, require, recipient):
    t = OrderFixture(base, accounts, recipient)
    get, post, series = t.call, t.post, t.series
    other = t.orders.replace(t.customer['id'], t.other['id'])
    south = t.settings.replace(t.north, t.south)
    direct = {'companyId': t.north, 'title': 'Stammdatenübernahme'}
    # No order-file importer exists. Use the normal legacy manual entry, never an invented sequence.
    rows = ['AU-000001', 'AU-000032', 'BW.2022-12-060', 'BW.0001-01-098', 'BW.2025-01-0071',
            'BW.0000-01-799', 'BW.2023-13-799', 'BW.2023-00-799', 'BWX2023-12-799', 'BW.2023-12-799X']
    carried = [post(t.orders, direct | {'number': row}) for row in rows]
    post(other, direct | {'number': rows[0]}, 409)
    post(t.orders, direct | {'companyId': t.south, 'number': rows[0]})
    post(t.orders, direct | {'companyId': t.south, 'number': 'BW.2025-01-799'})
    require(series()['mode'] == 'standard' and series()['next'] == 2 and get('a', south)['next'] == 2,
            'Existing direct manual entries keep their IDs and only exact collisions move the default next number')
    body = {'revision': 0, 'mode': 'automatic', 'pattern': 'bw.{JJJJ}-{MM}-{NR}', 'digits': 3,
            'first': 1, 'reason': 'Abgleich mit Altbestand'}
    t.permit('crm.customers.read', 'projects.orders.read')
    t.preview(body, 403, 'b')
    post(t.orders, direct | {'number': 'OFFICE'}, 403, 'b')
    get('b', south, expected=404)
    require(not get('b', t.settings)['canChange'], 'A reader receives no write authority or out-of-company access')
    for invalid in ({'mode': 'legacy'}, {'mode': 'other'}, {'mode': None}, {'pattern': 'A-{NR}-{NR}'},
                    {'pattern': 'B-{JJ}-{JJJJ}-{NR}'}, {'digits': 0}, {'digits': 13}, {'first': 0},
                    {'first': MAXIMUM + 1}, {'reason': '\n'}, {'reason': 'a' * 241}, {'unsafe': True}):
        t.preview(body | invalid, 400)
    low = t.preview(body)
    t.configure(body, low, 409)
    require(not low['canApply'] and low['minimum'] == low['next'] == 99 and t.preview(body) == low and
            series()['revision'] == 0 and series()['next'] == 2,
            'A non-reserving server preview matches only the complete canonical mask, across UTC years and months')
    body |= {'first': 120}
    proposal = t.preview(body)
    get('a', t.settings, method='PUT', body=body, expected=400)
    get('a', t.settings, method='PUT', body=body | {'preview': proposal['digest']}, expected=400)
    for field in ({'first': 121}, {'mode': 'manual'}, {'reason': 'Andere Grundlage'}, {'pattern': 'D-{NR}'},
                  {'digits': 4}):
        t.configure(body | field, proposal, 409)
    t.configure(body, proposal, 403, 'b')
    post(t.orders, direct | {'number': 'FREI'})
    t.configure(body, proposal, 409)
    t.permit('crm.customers.read', 'projects.orders.read', 'projects.orders.configure')
    t.configure(body, t.preview(body), 409, 'b')
    t.permit('crm.customers.read', 'projects.orders.read', 'projects.orders.edit')
    require(series()['revision'] == 0, 'Missing consent, modified data, foreign actor and stale preview never write')
    proposal = t.preview(body)
    save = lambda: get('a', t.settings, method='PUT', expected=None,
                       body=body | {'confirmed': True, 'preview': proposal['digest']})
    require(sorted(simultaneous(save, save)) == [200, 409] and series()['revision'] == 1 and
            series()['next'] == 120 and series()['mode'] == 'automatic' and get('b', t.settings)['reason'] is None,
            'Two confirmed writes to one revision have one winner, with a deliberately selected higher import seed')
    get('a', t.settings, method='PUT', expected=400, body={k: v for k, v in (body | {'revision': 1}).items()
                                                          if k != 'mode'})
    post(t.orders, direct | {'number': 'BLOCK'}, 409)
    post(t.orders, direct | {'requestId': uid(), 'seriesRevision': 0}, 409)
    assert post(t.orders, direct | {'number': rows[0]}) == carried[0]

    path, offer = t.accepted()
    preview = get('a', path + '?companyId=' + t.north + '&revision=1')
    require(preview['numberMode'] == 'automatic' and preview['seriesRevision'] == 1 and not preview['order'],
            'Preparing a signed offer exposes the current mode and revision without issuing a number')
    offer |= {'seriesRevision': 1}
    post(path, offer | {'number': 'FREI-2'}, 409)
    post(path, offer | {'seriesRevision': 0}, 409)
    request = direct | {'requestId': uid(), 'seriesRevision': 1}
    transfer = lambda: post(path, offer)
    create = lambda: post(t.orders, request)
    a, b, c, d = simultaneous(transfer, create, transfer, create)
    issued = [a['order'], b]
    require(a == c and b == d and sorted(int(row['number'][-3:]) for row in issued) == [120, 121] and
            all(row['number'].startswith(datetime.fromisoformat(row['occurredAt']).strftime('BW.%Y-%m-'))
                for row in issued) and series()['next'] == 122,
            'Parallel direct and accepted orders issue consecutive numbers once even with concurrent retries')
    post(other, request, 409)
    post(t.orders, request | {'title': 'Anderer Titel'}, 409)
    for row in issued:
        post(t.orders, direct | {'number': row['number'], 'title': row['title']}, 409)
    post(t.orders, direct | {'number': 'D-9', 'requestId': uid()}, 400)

    manual = body | {'revision': 1, 'mode': 'manual', 'first': 122, 'reason': 'Manuelle Übernahme'}
    first = t.configure(manual, t.preview(manual))
    require(first['mode'] == 'manual' and first['example'] is None and first['revision'] == 2 and
            create() == b and transfer() == a and series()['next'] == 122,
            'Completed retries survive a mode switch without changing their order numbers or original offer terms')
    post(t.orders, direct | {'requestId': uid()}, 400)
    post(t.orders, direct | {'number': 'BAD/NUMBER'}, 400)
    post(t.orders, direct | {'number': 'X' * 33}, 400)
    post(t.orders, direct | {'number': 'Z-1', 'seriesRevision': 1}, 409)
    manual_path, manual_offer = t.accepted()
    manual_offer |= {'seriesRevision': 2}
    check = get('a', manual_path + '?companyId=' + t.north + '&revision=1')
    assert check['numberMode'] == 'manual' and check['seriesRevision'] == 2
    post(manual_path, manual_offer, 400)
    post(manual_path, manual_offer | {'number': '   '}, 400)
    post(manual_path, manual_offer | {'number': 'A/B'}, 400)
    post(manual_path, manual_offer | {'number': b['number']}, 409)
    post(manual_path, manual_offer | {'number': 'M-1'}, 403, 'b')
    given = direct | {'number': 'bw.2024-02-170', 'seriesRevision': 2}
    manual_offer |= {'number': ' BW.2023-04-180 '}
    manual_create = lambda: post(t.orders, given)
    manual_transfer = lambda: post(manual_path, manual_offer)
    x, y, x2, y2 = simultaneous(manual_create, manual_transfer, manual_create, manual_transfer)
    require(x == x2 and y == y2 and x['number'] == 'BW.2024-02-170' and
            y['order']['number'] == 'BW.2023-04-180' and y['terms'] == check['terms'] and series()['next'] == 181,
            'Manual direct and offer entries require explicit unique numbers and keep the signed references on retry')
    post(manual_path, manual_offer | {'number': 'DIFFERENT'}, 409)
    post(t.orders, given | {'title': 'Drift'}, 409)
    post(t.orders, given, 409, 'b')
    post(t.orders, given | {'number': y['order']['number'], 'title': y['order']['title']}, 409)
    count = sql(f"""SELECT count(*),count(a.sequence),count(r.order_id),count(r.sequence)
        FROM projects.number_assignment a LEFT JOIN projects.order_origin r
        ON r.tenant_id=a.tenant_id AND r.order_id=a.order_id
        WHERE a.tenant_id='{t.tenant}' AND a.company_id='{t.north}' AND a.series_revision=2;""").stdout.strip()
    require(count == '2|0|1|0', 'Manual entries record the actual revision without fabricating automatic sequences')

    collision, accept = t.accepted()
    manual_in = given | {'number': 'TOGETHER-1'}
    competing = accept | {'number': 'TOGETHER-1', 'seriesRevision': 2}
    left, right = simultaneous(lambda: post(t.orders, manual_in, None), lambda: post(collision, competing, None))
    require(sorted([left, right]) == [200, 409] and series()['next'] == 181,
            'The same manual number in direct and offer requests has a single winner with no abandoned counter')
    if left == 200:
        post(collision, competing | {'number': 'TOGETHER-2'})
    else:
        post(t.orders, manual_in | {'number': 'TOGETHER-2'})
    old = body | {'revision': 2, 'pattern': 'NEU-{JJ}-{NR}', 'digits': 4, 'first': 170}
    lowest = t.preview(old)
    require(lowest['minimum'] == 181 and not lowest['canApply'],
            'Switching prefixes cannot discard higher numbers entered manually under the previous mask')
    t.configure(old, lowest, 409)
    post(t.orders, given | {'number': 'NEU-23-0214'})
    pending = t.preview(old | {'first': 215})
    post(t.orders, given | {'number': 'NEU-24-0220'}, account='b')
    t.configure(old | {'first': 215}, pending, 409)
    next_body = old | {'first': 240}
    current = t.preview(next_body)
    require(current['minimum'] == 221 and current['canApply'] and current['example'].endswith('-0240'),
            'A carried-over old-year number under the new prefix and a late entry both advance the required floor')
    active = series()
    t.change(t.config + '/modules/M36', {'enabled': False}, 'PUT')
    t.configure(next_body, current, 403)
    t.preview(next_body, 403)
    post(t.orders, given | {'number': 'BLOCKED'}, 403)
    require(series() == active | {'licensed': False, 'canChange': False} and active['next'] == 181,
            'Suspended M36 blocks configuration and new manual issues while preserving previous values')
    t.change(t.config + '/modules/M36', {'enabled': True}, 'PUT')
    first = t.configure(next_body, t.preview(next_body))
    assert first['next'] == 240 and first['revision'] == 3
    post(t.orders, given | {'number': 'OLD-MODE'}, 409)
    assert manual_create() == x and manual_transfer() == y
    next_request = direct | {'seriesRevision': 3, 'requestId': uid()}
    batch = list(simultaneous(*(lambda: post(t.orders, next_request) for _ in range(6))))
    require(all(row == batch[0] for row in batch) and batch[0]['number'].endswith('-0240') and
            series()['next'] == 241 and get('a', south)['next'] == 2,
            'Confirmed reactivation issues exactly the chosen next number once across six retries in one company')
    for row in carried:
        assert get('a', t.orders + '/' + row['id']) == row
    require(get('a', t.orders + '/' + y['order']['id'] + '/basis') == y and
            get('a', t.orders + '/' + a['order']['id'] + '/basis') == a,
            'Both signed bases and all carried-over orders remain unchanged after reactivation')

    limit = next_body | {'pattern': 'X-{NR}', 'revision': 3, 'digits': 12, 'first': MAXIMUM}
    before = t.configure(limit, t.preview(limit))
    last = direct | {'seriesRevision': 4, 'requestId': uid()}
    final = post(t.orders, last)
    post(t.orders, last | {'requestId': uid()}, 409)
    end = series()
    require(before['example'] == final['number'] == 'X-999999999999' and end['next'] == MAXIMUM + 1 and
            end['example'] is None and post(t.orders, last) == final,
            'The last automatic number is usable once, and its retry and the exhausted settings remain readable')
    pending, request = t.accepted()
    prepare = pending + '?companyId=' + t.north + '&revision=1'
    blocked = get('a', prepare)
    post(pending, request | {'seriesRevision': 4}, 409)
    require(blocked.get('numberExhausted') and not blocked['canCreate'] and get('a', prepare) == blocked,
            'An accepted offer shows the exhausted automatic range before a transfer, without consuming it')
    exhausted = limit | {'mode': 'manual', 'revision': 4, 'first': MAXIMUM + 1}
    t.configure(exhausted, t.preview(exhausted))
    resumed = get('a', prepare)
    require(resumed['canCreate'] and 'numberExhausted' not in resumed and resumed['terms'] == blocked['terms']
            and post(pending, request | {'seriesRevision': 5, 'number': 'MANUELL-ENDE'})['terms'] == blocked['terms'],
            'An interrupted transfer remains possible by manual number with the same signed terms')
    post(t.orders, direct | {'number': 'NACH-ENDE', 'seriesRevision': 5})
    repeat = limit | {'revision': 5, 'pattern': 'NEW-{NR}'}
    denied = t.preview(repeat)
    t.configure(repeat, denied, 409)
    require(not denied['canApply'] and denied['minimum'] == MAXIMUM + 1 and series()['mode'] == 'manual',
            'Exhaustion permits explicit manual entries but never an automatic reset through a revised prefix')
    return {'tenant': t.tenant, 'company': t.north, 'settings': t.settings, 'other': south, 'orders': t.orders,
            'current': series(), 'origin': manual_path, 'manual': manual_offer, 'linked': y,
            'last': last, 'final': final, 'carried': carried, 'actor': get('a')['userId']}


def verify_order_restore(call, saved, require):
    def repeat(path, data):
        return call('a', path, method='POST', body=data, timeout=20)

    series = call('a', saved['settings'], timeout=20)
    require(series == saved['current'] and repeat(saved['origin'], saved['manual']) == saved['linked'] and
            repeat(saved['orders'], saved['last']) == saved['final'],
            'Restored exhausted series and both manual and automatic retries keep all original IDs and contents')
    require(all(call('a', saved['orders'] + '/' + row['id']) == row for row in saved['carried']),
            'All pre-configuration manual entries survive the round trip')
    other = call('a', saved['other'])
    company = str(UUID(saved['other'].split('/')[-2]))
    row = repeat(saved['orders'], {'title': 'Fortsetzung', 'companyId': company, 'requestId': uid()})
    require(other['next'] == 2 and row['number'] == other['example'] and call('a', saved['settings']) == series,
            'The second company resumes independently at its last safe number after restore')
