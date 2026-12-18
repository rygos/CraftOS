from concurrent.futures import ThreadPoolExecutor

from claim_fixture import ClaimWorkshop, change, complaint
from movement_fixture import command, uid


def verify_claims(base, accounts, sql, require):
    shop = ClaimWorkshop(base, accounts, 'Lieferantenretoure')
    post, call, work = shop.post, shop.call, shop.work
    shop.book(work, command(0, shop.first, 'in', 4, batch='CH-54'))
    shop.price(work, 1, '2')
    lot = shop.receive(6, 1)
    path = lot + '/claims'
    post(path, complaint(1), 409)
    shop.decide(lot, 'blocked')
    post(path, complaint(1), 409)
    shop.decide(lot, 'accepted', 1)
    post(path, complaint(1), 409)
    post(lot + '/postings', {'revision': 2, 'batch': 'CH-54'})
    shop.price(work, 2, '9')
    source = shop.card(work)
    valuation = source + '/valuation'
    first = call('a', path)
    require(first['available'] == '6' and first['stocked'] and not first['items'] and
            call('a', valuation)['total'] == '62.00', 'An approved stock line is returnable only after its actual receipt')
    shop.allow(1, *shop.read)
    call('b', path, expected=403)
    call('a', path.replace(shop.company, uid()), expected=403)
    call('a', path.replace(shop.stock_line, shop.project_line), expected=404)
    call('a', path.replace(shop.stock_path, shop.project_path), expected=404)
    foreign = '/' + post('', {'name': 'Fremder Einkauf', 'requestId': uid()}, 201, 'b')['id']
    call('a', path.replace(shop.root, foreign), expected=404)
    shop.allow(2, *shop.write)
    require(not any(call('b', path)['rights'].values()), 'Read-only warehouse access prevents all claim mutations')
    post(path, complaint(1), 403, 'b')
    shop.grant(1)
    shop.allow(3, *shop.view)
    post(path, complaint(1), 403, 'b')
    for invalid in [complaint(0), complaint(-1), complaint(1, ' '), complaint(1) | {'postingId': uid()}]:
        post(path, invalid, 400)
    post(path, complaint('6.000001'), 409)
    request = complaint(2)
    with ThreadPoolExecutor(2) as pool:
        copies = list(pool.map(lambda _: post(path, request), range(2)))
    row = copies[0]['items'][0]
    key = path + '/' + row['id']
    post(path, request | {'quantity': '1'}, 409)
    post(path, complaint(5), 409)
    require(copies[0] == copies[1] and len(copies[0]['items']) == 1 and copies[0]['open'] == '2'
            and copies[0]['available'] == '4' and shop.balance(work)['onHand'] == '10' and 'postingId' not in row,
            'Concurrent claim retries consume two of six received units exactly once without changing inventory')
    post(key + '/steps', change('credit', reference='GS-540', net='18'), 409)
    ship = {'reference': 'RS-540'}
    post(key + '/returns', ship | {'quantity': '4'}, 400)
    post(key + '/returns', ship, 403, 'b')
    shop.allow(4, *shop.write)
    post(key + '/returns', ship, 403, 'b')
    with ThreadPoolExecutor(2) as pool:
        sent = list(pool.map(lambda _: post(key + '/returns', ship), range(2)))
    proof = sent[0]['items'][0]['dispatch']
    trace = call('a', source + '/journal')['items'][0]
    require(sent[0] == sent[1] and proof['sequence'] == 3 and 'RS-540' in proof['reference']
            and sent[0]['returned'] == '2' and sent[0]['open'] == '0' and sent[0]['available'] == '4'
            and trace['entry']['quantity'] == '2' and trace['entry']['batch'] == 'CH-54'
            and trace['entry']['address']['placeId'] == shop.first and not trace['reversible']
            and trace['origins'][0]['sequence'] == 2 and shop.balance(work)['onHand'] == '8'
            and call('a', valuation)['total'] == '44.00' and call('a', shop.stock_path)['remaining'] == '2',
            'A partial return removes the exact supplier receipt once, preserving older same-batch stock and its cost')
    post(key + '/returns', {'reference': 'OTHER'}, 409)
    post(key + '/steps', change('cancel'), 409)
    shop.book(work, command(3, shop.first, 'reverse', 2, against=3, batch='CH-54'), 400)
    check_credit(shop, key, require)
    check_shortage(shop, path, valuation, require)
    check_rejected(shop, path, require)
    check_race(shop, require)
    check_serial(base, accounts, require)
    context = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','purchasing.orders',true), set_config('craftos.goods_mode','deliveries',true);
        SELECT count(*) FROM purchasing.supplier_claim;
        SELECT count(*) FROM purchasing.claim_step;
        ROLLBACK;"""
    attempt = sql(context, role='craftos_host_runtime')
    require(attempt.stdout.splitlines()[-3:-1] == ['0', '0'], 'Generic receipt queries cannot read claim or credit data')


def check_credit(shop, key, require):
    post = shop.post
    path = key + '/steps'
    credit = change('credit', reference='GS-540', net='18.5')
    post(path, credit, 403, 'b')
    proposal = post(path, credit)
    row = proposal['items'][0]
    require(post(path, credit) == proposal and row['history'][0]['net'] == '18.50' and
            row['status'] == 'review' and not row['canReview'], 'A credit has its own pending, repeatable approval step')
    post(path, credit | {'net': '18.51'}, 409)
    post(path, change('approve', 1), 403)
    post(path, change('decline', 1), 403)
    post(path, change('approve', 1), 403, 'b')
    shop.allow(5, *shop.view, 'purchasing.claims.approve')
    post(path, change('approve', 1, net='45'), 400, 'b')
    refusal = post(path, change('decline', 1), account='b')
    require(refusal['items'][0]['status'] == 'declined', 'A different reviewer can decline the submitted credit')
    post(path, credit | {'requestId': uid(), 'revision': 2, 'net': '18'})
    post(path, change('approve', 1), 409, 'b')
    approval = change('approve', 3)
    with ThreadPoolExecutor(2) as pool:
        approvals = list(pool.map(lambda _: post(path, approval, account='b'), range(2)))
    final = approvals[0]['items'][0]
    require(approvals[0] == approvals[1] and final['status'] == 'approved'
            and [s['action'] for s in final['history']] == ['approve', 'credit', 'decline', 'credit']
            and final['history'][1]['net'] == '18.00' and shop.balance(shop.work)['onHand'] == '8',
            'Independent credit approval binds the revised amount and causes no second debit')
    post(path, change('approve', 4), 409, 'b')


def check_shortage(shop, path, valuation, require):
    post, call, work = shop.post, shop.call, shop.work
    reserve = shop.card(work) + '/reservations'
    hold = post(reserve, {'order': shop.order, 'placeId': shop.first, 'quantity': '7', 'batch': 'CH-54',
                          'reason': 'Für die Montage', 'requestId': uid()})
    current = post(path, complaint(4))['items'][0]
    key = path + '/' + current['id']
    post(key + '/returns', {'reference': 'RS-541'}, 409)
    require(shop.balance(work)['reserved'] == '7' and call('a', path)['open'] == '4',
            'A failed return preserves reservations and the original open complaint')
    post(reserve + '/' + hold['id'] + '/release', {'revision': 1, 'requestId': uid(), 'quantity': '7',
                                                  'order': shop.order, 'reason': 'Neu disponiert'})
    shop.book(work, command(3, shop.first, 'out', 5, batch='CH-54'))
    require(call('a', valuation)['total'] == '27.00', 'Ordinary withdrawals after a return still use FIFO')
    shop.book(work, command(4, shop.first, 'in', 10, batch='CH-54'))
    post(key + '/returns', {'reference': 'RS-541'}, 409)
    cancel = change('cancel')
    withdrawn = post(key + '/steps', cancel)
    post(key + '/returns', {'reference': 'RS-541'}, 409)
    require(post(key + '/steps', cancel) == withdrawn and withdrawn['available'] == '4' and
            withdrawn['items'][0]['status'] == 'cancelled' and shop.balance(work)['onHand'] == '13',
            'A newer receipt of the same batch cannot replace depleted origin stock and cancellation frees the claim')
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(path, complaint(3), None), range(2)))
    sheet = call('a', path)
    require(sorted(results) == [200, 409] and sheet['open'] == '3' and sheet['available'] == '1',
            'Competing partial complaints cannot exceed the remaining receipt quantity')
    next_key = path + '/' + sheet['items'][0]['id']
    post(next_key + '/returns', {'reference': 'RS-542'})
    post(next_key + '/steps', change('credit', reference='GS-540', net='27'), 409)
    require(shop.balance(work)['onHand'] == '10' and call('a', path)['returned'] == '5',
            'The last three original pieces can be returned without recycling an approved supplier credit')


def check_rejected(shop, original, require):
    post = shop.post
    rejected = shop.receive(2, 2)
    shop.decide(rejected, 'rejected')
    path = rejected + '/claims'
    first = post(path, complaint(2))
    suffix = '/' + first['items'][0]['id']
    post(original + suffix + '/returns', {'reference': 'RS-543'}, 404)
    result = post(path + suffix + '/returns', {'reference': 'RS-543'})
    post(path + suffix + '/returns', {'reference': 'RS-999'}, 409)
    require(post(path + suffix + '/returns', {'reference': 'RS-543'}) == result and not first['stocked']
            and not result['items'][0]['dispatch']['sequence'] and result['returned'] == '2'
            and shop.balance(shop.work)['sequence'] == 6 and shop.call('a', shop.stock_path)['remaining'] == '2',
            'Rejected goods are sent back with proof but without a stock entry or a second backlog')
    post(path, complaint(1), 409)
    post(path + suffix + '/steps', change('credit', 1, reference='GS-544', net='18.5'))


def check_race(shop, require):
    lot = shop.receive(4, 3, site=True)
    shop.accept(lot, batch='KAI-54')
    path = lot + '/claims'
    shop.call('b', path, expected=404)
    key = path + '/' + shop.post(path, complaint(3))['items'][0]['id']
    attempts = [('/returns', {'reference': 'RS-545'}), ('/steps', change('cancel'))]
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda v: shop.post(key + v[0], v[1], None), attempts))
    actual = shop.call('a', path)['items'][0]['status']
    stock = shop.balance(shop.construction)['onHand']
    require(sorted(results) == [200, 409] and ((actual, stock) == ('returned', '1') if results[0] == 200
            else (actual, stock) == ('cancelled', '4')),
            'A cancellation racing a stock return can never win together with the departure')


def check_serial(base, accounts, require):
    shop = ClaimWorkshop(base, accounts, 'Geräteretoure')
    card = shop.card(shop.work)
    shop.post(card + '/tracking', {'revision': 1, 'batch': True, 'serial': True, 'reason': 'Geräteprüfung'})
    lot = shop.receive(1, 1)
    shop.accept(lot, serial='SN-54', batch='G-54')
    path = lot + '/claims'
    shop.post(path, complaint('0.5'), 400)
    row = shop.post(path, complaint(1))['items'][0]
    key = path + '/' + row['id']
    shop.allow(1, *shop.write, 'inventory.stock.post')
    shop.grant(1)
    proof = shop.post(key + '/returns', {'reference': 'GR-54'}, account='b')['items'][0]['dispatch']
    entry = shop.call('a', card + '/journal')['items'][0]['entry']
    require(proof['actor'] == shop.peer and entry['serial'] == 'SN-54' and entry['batch'] == 'G-54'
            and shop.balance(shop.work)['onHand'] == '0',
            'A delegated return can only remove the complete serial at the receipt bin')
