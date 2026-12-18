from concurrent.futures import ThreadPoolExecutor

from movement_fixture import Workshop, command, destination, uid


def verify_movements(base, accounts, sql, require):
    shop = Workshop(base, accounts)
    call, post, book, balance = shop.call, shop.post, shop.book, shop.balance
    first, second, van = shop.first, shop.second, shop.mobile
    main, bus = shop.article('K-15', 'Mantelleitung', 'M', batch=True)
    source, target = shop.card(main), shop.card(bus)
    history, value = source + '/journal', source + '/valuation'
    lot = {'batch': 'e-12'}
    check = call('a', history)
    require(check['tracking']['batch'] and check['canChangeTracking'] and not check['items']
            and len(check['destinations']) == 2, 'The same variant at both warehouses has one auditable tracking rule')
    book(main, command(0, first, 'in', 10), 400)
    book(main, command(0, first, 'in', 10, batch=' '), 400)
    opening = command(0, first, 'in', 10, **lot)
    book(main, opening)
    book(main, opening | {'batch': 'E-14'}, 409)
    require(book(main, opening | {'quantity': '10.00', 'batch': 'E-12'})['sequence'] == 1,
            'Normalized receipt replay does not add a second quantity or accept a different batch')
    post(source + '/tracking', {'revision': 1, 'serial': False, 'batch': False, 'reason': 'Ohne Beleg'}, 409)
    book(main, command(1, first, 'in', 15, **lot))
    shop.price(main, 1, '2.50')
    partial = call('a', value)
    require(partial['quantity'] == '25' and partial['total'] is None and partial['missing'] == '15'
            and partial['pricedValue'] == '25.00', 'Missing costs name the uncovered quantity, never a zero total')
    shop.price(main, 2, '3.50')
    shop.price(main, 2, '3.40', expected=409)
    shop.price(main, 2, '3.40', revision=1)
    prices = source + '/movements/2/prices'
    require([p['unitCost'] for p in call('a', prices)] == ['3.4', '3.5'] and call('a', value)['total'] == '76.00'
            and call('a', value + '?day=2000-01-01')['quantity'] == '0',
            'Price revisions preserve the original receipt and the UTC cut-off excludes later quantities')
    call('a', value + '?day=9999-12-31', expected=400)
    call('b', value, expected=403)
    call('b', prices, expected=403)
    post(prices, {'revision': 2, 'unitCost': '20', 'reason': 'Test'}, 403, 'b')
    call('b', history + '?order=AU-207', expected=403)
    call('b', target + '/journal', expected=404)
    move = command(2, first, 'move', 12, target=destination(bus, van, 0), **lot)
    book(main, move | {'target': destination(main, first, 2)}, 400)
    book(main, move | {'target': destination(bus, second, 0)}, 400)
    book(main, move | {'target': destination(bus, van, 1)}, 409)
    book(main, move | {'batch': 'E-14'}, 409)
    book(main, move, 404, 'b')
    require(balance(bus)['sequence'] == 0 and balance(main)['onHand'] == '25',
            'Unreachable, wrong, stale and mismatched places never commit the departure')
    with ThreadPoolExecutor(2) as pool:
        copies = list(pool.map(lambda _: book(main, move), range(2)))
    book(main, move | {'quantity': '11'}, 409)
    require(copies[0] == copies[1] and copies[0]['onHand'] == '13' and balance(bus)['onHand'] == '12'
            and call('a', value)['total'] == '44.20' and call('a', target + '/valuation')['total'] == '31.80',
            'Duplicate transfers debit once and take ten at 2.50 and two at 3.40 to the second warehouse')
    carried = call('a', target + '/journal')
    arrival = next(r for r in carried['items'] if r['entry']['action'] == 'move-in')
    require([part['quantity'] for part in arrival['origins']] == ['10', '2'] and
            carried['labels'] == [{'placeId': van, 'serial': None, 'batch': 'E-12', 'supplierId': None,
                                   'quantity': '12', 'free': '12'}],
            'The receiving site shows both receipt shares and its free batch quantity')
    limited = call('b', history)
    require(len(limited['items']) == 3 and limited['items'][0]['related'] is None and bus not in str(limited),
            'Restricted users see only their own side of a transfer, without the other account identifier')
    shop.price(bus, 1, '1.00', expected=400)
    issue = command(1, van, 'out', 4, order=shop.order, **lot)
    book(bus, issue | {'order': shop.order | {'orderId': uid()}}, 404)
    book(bus, issue)
    book(bus, issue | {'order': shop.other}, 409)
    require(book(bus, issue)['onHand'] == '8' and call('a', target + '/valuation')['total'] == '21.80',
            'Replayed order issue consumes the oldest four units once and leaves the remaining receipt costs')
    rest = command(2, van, 'rest', 2, target=destination(main, second, 3), against=2, unit='M', order=shop.order, **lot)
    book(bus, rest | {'unit': 'STK'}, 400)
    book(bus, rest | {'order': shop.other}, 409)
    book(bus, rest | {'batch': 'E-13'}, 400)
    book(bus, rest | {'quantity': '4.000001'}, 409)
    book(bus, rest)
    book(bus, rest)
    book(bus, rest | {'requestId': uid(), 'quantity': '3', 'target': destination(bus, van, 2)}, 409)
    trace = call('a', history + '?order=au-207')
    require(balance(main)['onHand'] == '15' and balance(bus)['sequence'] == 2 and
            [r['entry']['action'] for r in trace['items']] == ['rest', None] and
            trace['items'][0]['entry']['address']['placeId'] == second and trace['items'][1]['returnable'] == '2'
            and call('a', value)['total'] == '49.20' and call('b', history)['items'][0]['order'] is None,
            'An authorized order returns two to another bin at original cost and caps further returns across sites')
    local = command(4, second, 'move', 2, target=destination(main, first, 4), **lot)
    book(main, local)
    require(balance(main)['onHand'] == '15' and balance(main)['sequence'] == 6 and
            call('a', value)['total'] == '49.20' and book(main, local)['sequence'] == 6,
            'Two linked movements within one account preserve stock and do not duplicate on retry')
    correction = command(6, first, 'in', '0.5', **lot)
    book(main, correction)
    reverse = command(7, first, 'reverse', '0.5', against=7, **lot)
    book(main, reverse, 403, 'b')
    book(main, reverse | {'quantity': '0.6'}, 409)
    book(main, reverse)
    book(main, reverse | {'requestId': uid()}, 409)
    require(call('a', value)['total'] == '49.20' and call('a', history)['items'][0]['entry']['action'] == 'reverse-in',
            'A priced balance survives the matching counter-entry for a mistaken additional receipt')
    verify_request_kind(shop, require)
    verify_holds(shop, main, require)
    verify_labels(shop, sql, require)


def verify_request_kind(shop, require):
    account, _ = shop.article('K-91', 'Kabeltülle')
    path = shop.card(account) + '/reservations'
    receipt = command(0, shop.first, 'in', 10)
    shop.book(account, receipt)
    reserve = {'requestId': uid(), 'placeId': shop.first, 'order': shop.order, 'quantity': '2', 'reason': 'Einsatz'}
    hold = shop.post(path, reserve)
    shop.book(account, command(1, shop.first, 'out', 1, requestId=reserve['requestId']), 409)
    shop.post(path, reserve | {'requestId': receipt['requestId']}, 409)
    shop.post(path + '/' + hold['id'] + '/release', {'requestId': receipt['requestId'], 'order': shop.order,
              'revision': 1, 'quantity': '1', 'reason': 'Freigabe'}, 409)
    stock = shop.balance(account)
    trace = shop.call('a', shop.card(account) + '/journal?order=AU-207')
    require(stock['sequence'] == 1 and stock['available'] == '8' and not trace['items'],
            'A movement and an unrelated reservation never share an order by reusing the same request')


def verify_holds(shop, main, require):
    card = shop.card(main)
    path = card + '/reservations'
    request = {'order': shop.order, 'placeId': shop.first, 'quantity': '9', 'batch': 'E-12', 'reason': 'Bereitstellen'}
    shop.post(path, request | {'requestId': uid()}, 403, 'b')
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: shop.post(path, request | {'requestId': uid()}, None), range(2)))
    current = shop.balance(main)
    require(sorted(results) == [200, 409] and current['onHand'] == '15' and current['reserved'] == '9'
            and current['available'] == '6' and shop.balance(main, 'b')['available'] == '6',
            'Of two concurrent reservations for nine of fifteen only one commits, including for restricted readers')
    shop.book(main, command(8, shop.first, 'out', 7, batch='E-12'), 409)
    shop.book(main, command(8, shop.first, 'move', 7, batch='E-12', target=destination(main, shop.second, 8)), 409)
    smaller = request | {'requestId': uid(), 'quantity': '3'}
    held = shop.post(path, smaller)
    shop.post(path, smaller | {'order': shop.other}, 409)
    require(shop.post(path, smaller) == held and shop.call('a', card + '/proposal')['suggested'] == '12',
            'Holds affect replenishment without debiting physical stock and are tied to the originating order')
    free = path + '/' + held['id'] + '/release'
    change = {'revision': 1, 'requestId': uid(), 'quantity': '2', 'order': shop.order, 'reason': 'Teillieferung'}
    shop.post(free, change | {'order': shop.other}, 409)
    shop.post(free, change | {'quantity': '4'}, 409)
    leftover = shop.post(free, change)
    require(leftover['quantity'] == '1' and shop.post(free, change) == leftover and
            shop.balance(main)['available'] == '5', 'A partial release is bounded, auditable and repeatable')


def verify_labels(shop, sql, require):
    main, van = shop.article('S-7', 'Messadapter', serial=True, batch=True)
    first, mobile = shop.first, shop.mobile
    trace = shop.card(main) + '/journal'
    labels = {'serial': 'S-712', 'batch': 'PR-07'}
    book, call = shop.book, shop.call
    book(main, command(0, first, 'in', 1, serial='S-712'), 400)
    book(main, command(0, first, 'in', 1, batch='PR-07'), 400)
    book(main, command(0, first, 'in', 2, **labels), 400)
    book(main, command(0, first, 'in', 1, **labels))
    book(main, command(1, first, 'out', 1, serial='S-712', batch='PR-08'), 409)
    book(main, command(1, first, 'move', 1, target=destination(van, mobile, 0), **labels))
    book(main, command(2, first, 'in', 1, serial='s-712', batch='NEU'), 409, 'b')
    book(van, command(1, mobile, 'out', 1, order=shop.order, **labels))
    rows = call('a', trace + '?order=AU-207')['items']
    route = call('a', trace + '?serial=s-712&batch=pr-07')['items']
    require(len(rows) == 1 and rows[0]['entry']['serial'] == 'S-712' and rows[0]['order']['orderId'] == shop.order['orderId']
            and len(route) == 4 and {r['warehouse'] for r in route} == {'WERK', 'BUS-3'}
            and {r['entry']['action'] for r in route} == {None, 'move-out', 'move-in'}
            and all(r['entry']['batch'] == 'PR-07' for r in route)
            and not call('a', trace + '?serial=s-712&batch=pr-08')['items'],
            'An order traces by both tags through transfer to the receipt and a hidden serial cannot be duplicated')
    book(van, command(2, mobile, 'reverse', 1, against=2, order=shop.order, **labels))
    book(van, command(3, mobile, 'rest', 1, against=2, target=destination(main, first, 2),
                      order=shop.order, unit='STK', **labels), 409)
    require(shop.balance(van)['onHand'] == '1' and shop.balance(main)['onHand'] == '0',
            'An already reversed order issue cannot be returned as usable residual material')
    wrong, different = shop.article('U-2', 'Andere Einheit', 'M', secondary='STK')
    book(wrong, command(0, first, 'in', 1))
    book(wrong, command(1, first, 'move', 1, target=destination(different, mobile, 0)), 400)
    book(wrong, command(1, first, 'move', 1, target=destination(van, mobile, 3)), 400)
    require(shop.balance(wrong)['onHand'] == '1', 'A mismatched unit or variant never becomes a destination')
    for index in range(1, 26):
        book(wrong, command(index, first, 'in', 1))
    path = shop.card(wrong) + '/journal'
    recent = call('a', path)
    older = call('a', path + '?before=' + recent['next'])
    require(len(recent['items']) == 25 and older['next'] is None and len(older['items']) == 1 and
            older['items'][0]['entry']['sequence'] == 1, 'A cursor returns earlier movements once without a page gap')
    session = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','inventory.read',true);
        SELECT 'prices=' || count(*) FROM inventory.entry_price;
        SELECT 'orders=' || count(*) FROM inventory.material_order;
        SELECT 'holds=' || count(*) FROM inventory.material_hold;
        SELECT 'reserved=' || sum(delta) FROM inventory.material_hold; ROLLBACK;"""
    checks = sql(session, role='craftos_host_runtime').stdout.splitlines()
    require('prices=0' in checks and 'orders=0' in checks and 'holds=4' in checks and 'reserved=12.000000' in checks,
            'Database policies isolate entry prices and order links from ordinary stock access')
    shop.allow(1, 'inventory.valuation.read')
    require(call('b', shop.card(main) + '/valuation')['total'] == '0.00',
            'A separate read permission allows valuation but not changes')
    shop.post(shop.card(main) + '/movements/1/prices', {'revision': 0, 'unitCost': '3', 'reason': 'Test'}, 403, 'b')
    hidden, origin = shop.article('H-20', 'Verdeckte Herkunft')
    book(origin, command(0, mobile, 'in', 2))
    shop.price(origin, 1, '3.555')
    book(origin, command(1, mobile, 'move', 2, target=destination(hidden, first, 0)))
    local = shop.card(hidden) + '/valuation'
    limited = call('b', local)
    require(call('a', local)['total'] == '7.11' and limited['total'] is None and limited['missing'] == '2'
            and origin not in str(limited) and 'BUS-3' not in str(limited),
            'Restricted access cannot reveal price or identity from the sending warehouse')
    book(hidden, command(1, first, 'out', 2, order=shop.order))
    original = command(2, first, 'rest', '1.5', against=2, unit='STK', order=shop.order)
    choices = [destination(hidden, shop.second, 2), destination(origin, mobile, 2)]
    with ThreadPoolExecutor(2) as pool:
        attempts = list(pool.map(lambda dest: book(hidden, original | {'requestId': uid(), 'target': dest}, None), choices))
    require(sorted(attempts) == [200, 409] and
            {shop.balance(hidden)['onHand'], shop.balance(origin)['onHand']} == {'0', '1.5'},
            'Concurrent returns to different sites share one remaining quantity on the original issue')
