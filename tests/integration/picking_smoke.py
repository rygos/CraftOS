from concurrent.futures import ThreadPoolExecutor

from movement_fixture import Workshop, command, destination, uid


def step(shop, revision, quantity, **extra):
    return {'requestId': uid(), 'revision': revision, 'placeId': shop.first, 'order': shop.order,
            'quantity': str(quantity), 'reason': 'Bereitstellung am Kai'} | extra


def verify_picking(base, accounts, sql, require):
    shop = Workshop(base, accounts, 'Kommissionierung')
    main, van = shop.article('K-12', 'Steuerleitung', 'M', batch=True)
    shop.book(main, command(0, shop.first, 'in', 20, batch='X'))
    shop.book(main, command(1, shop.second, 'in', 4, batch='X'))
    shop.price(main, 1, '2.40')
    shop.price(main, 2, '3.50')
    source = shop.card(main)
    path = source + '/reservations'
    post, call = shop.post, shop.call
    request = {'requestId': uid(), 'order': shop.order, 'placeId': shop.first, 'quantity': '12', 'batch': 'X',
               'reason': 'Gebunden für AU-207'}
    held = post(path, request)
    ref = path + '/' + held['id']
    call('b', path, expected=403)
    call('b', ref, expected=403)
    call('a', shop.card(van) + '/reservations/' + held['id'], expected=404)
    call('a', ref + '?before=0', expected=400)
    require(call('a', path + '?order=au-207')['items'] == [held] and not call('a', path + '?order=AU-208')['items']
            and not call('a', path + '?closed=true')['items'] and held['initial'] == '12' and held['picked'] == '0',
            'Only the authorized order and warehouse expose the new reservation and its history')
    shop.allow(1, 'inventory.stock.reserve', 'projects.orders.read', 'crm.customers.read')
    call('b', shop.card(van) + '/reservations', expected=404)
    call('b', shop.card(van) + '/reservations/' + held['id'], expected=404)
    pick = step(shop, 1, 7)
    post(ref + '/pick', pick | {'order': shop.other}, 409)
    post(ref + '/pick', pick | {'placeId': shop.second}, 409)
    post(ref + '/pick', pick | {'quantity': '13'}, 409)
    post(ref + '/pick', pick | {'sequence': 2}, 400)
    post(ref + '/pick', pick | {'requestId': request['requestId']}, 409)
    post(ref + '/issue', step(shop, 1, 1, sequence=2), 409)
    picked = post(ref + '/pick', pick, account='b')
    post(ref + '/pick', pick, 409)
    post(ref + '/pick', step(shop, 1, 1), 409)
    post(ref + '/pick', pick | {'quantity': '6'}, 409, 'b')
    current = shop.balance(main)
    require(post(ref + '/pick', pick, account='b') == picked and picked['picked'] == '7'
            and picked['quantity'] == '12' and current['sequence'] == 2 and current['onHand'] == '24'
            and current['reserved'] == current['available'] == '12',
            'Partial picking is bound to the exact place, actor, revision and order and leaves physical stock unchanged')
    post(ref + '/issue', step(shop, 2, 1, sequence=2), 403, 'b')
    post(ref + '/put-back', step(shop, 2, 8), 409)
    post(ref + '/pick', step(shop, 2, 6), 409)
    shop.book(main, command(2, shop.first, 'out', 9, batch='X'), 409)
    restock = step(shop, 2, 2)
    require(post(ref + '/put-back', restock)['picked'] == '5'
            and post(ref + '/put-back', restock)['revision'] == 3 and shop.balance(main) == current,
            'Putting back two keeps the order allocation, including protection from competing withdrawals')
    issue = step(shop, 3, 4, sequence=2)
    post(ref + '/issue', step(shop, 3, 4), 400)
    post(ref + '/issue', issue | {'sequence': 1}, 409)
    post(ref + '/issue', issue | {'order': shop.other}, 409)
    post(ref + '/issue', issue | {'placeId': shop.second}, 409)
    post(ref + '/issue', issue | {'quantity': '6'}, 409)
    issued = post(ref + '/issue', issue)
    post(ref + '/issue', issue | {'sequence': 3}, 409)
    shop.book(main, command(3, shop.first, 'out', 4, order=shop.order, batch='X', requestId=issue['requestId']), 409)
    current = shop.balance(main)
    require(issued == post(ref + '/issue', issue) and issued['quantity'] == '8' and issued['picked'] == '1'
            and issued['issued'] == '4' and current['reserved'] == '8' and current['onHand'] == '20'
            and current['available'] == '12' and current['sequence'] == 3
            and call('a', source + '/valuation')['total'] == '52.40',
            'One issue reduces the picked and reserved amounts with one stock movement and its exact receipt value')
    free = {'requestId': uid(), 'order': shop.order, 'reason': 'Nicht benötigt', 'quantity': '8', 'revision': 4}
    post(ref + '/release', free, 409)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(ref + '/issue', step(shop, 4, 1, sequence=3), None), range(2)))
    history = call('a', ref)
    rows = call('a', source + '/journal?order=AU-207')['items']
    require(sorted(results) == [200, 409] and [s['action'] for s in history['steps']] ==
            ['issue', 'issue', 'put-back', 'pick', 'reserve'] and history['steps'][3]['actor'] == shop.peer
            and [s['movement'] for s in history['steps']] == [4, 3, None, None, None]
            and sorted(row['entry']['sequence'] for row in rows) == [3, 4] and shop.balance(main)['onHand'] == '19',
            'Concurrent issues commit once and the reservation history links only the two actual order movements')
    done = post(ref + '/release', free | {'revision': 5, 'quantity': '7'})
    post(ref + '/pick', step(shop, 6, 1), 409)
    require(done['issued'] == '5' and done['released'] == '7' and done['picked'] == done['quantity'] == '0'
            and call('a', path + '?closed=true&order=AU-207')['items'] == [done] and not call('a', path)['items']
            and shop.balance(main)['available'] == '19',
            'Only the unpicked remainder can be released and a closed reservation cannot be reopened')
    receipt = command(4, shop.first, 'rest', 2, against=3, target=destination(main, shop.second, 4),
                      order=shop.order, batch='X')
    shop.book(main, receipt, 400)
    shop.book(main, receipt | {'unit': 'M'})
    require(shop.balance(main)['available'] == '21' and call('a', ref)['reservation'] == done,
            'A return against a picked issue adds stock without silently recreating a reservation')
    verify_serial(shop, require)
    verify_pages(shop, require)
    verify_policy(shop, main, sql, require)


def verify_serial(shop, require):
    device, _ = shop.article('G-90', 'Durchgangsprüfer', serial=True, batch=True)
    labels = {'serial': 'G-901', 'batch': 'A-7'}
    shop.book(device, command(0, shop.first, 'in', 1, **labels))
    path = shop.card(device) + '/reservations'
    held = shop.post(path, {'requestId': uid(), 'placeId': shop.first, 'order': shop.order, 'quantity': '1',
                            'reason': 'Prüfung', **labels})
    ref = path + '/' + held['id']
    shop.post(ref + '/pick', step(shop, 1, '0.5'), 400)
    shop.post(ref + '/pick', step(shop, 1, 1))
    shop.post(ref + '/issue', step(shop, 2, '0.5', sequence=1), 400)
    shop.post(ref + '/issue', step(shop, 2, 1, sequence=1))
    rows = shop.call('a', shop.card(device) + '/journal?serial=G-901&batch=A-7&order=AU-207')['items']
    require(len(rows) == 1 and rows[0]['entry']['sequence'] == 2 and shop.balance(device)['available'] == '0',
            'Serialized units stay indivisible and inherit the reserved labels on issue')


def verify_pages(shop, require):
    account, _ = shop.article('D-52', 'Deckenhaken')
    shop.book(account, command(0, shop.first, 'in', 30))
    path = shop.card(account) + '/reservations'
    ids = {shop.post(path, {'requestId': uid(), 'order': shop.other, 'quantity': '1',
                            'placeId': shop.first, 'reason': 'Haken'})['id'] for _ in range(26)}
    first = shop.call('a', path + '?order=AU-208')
    second = shop.call('a', path + '?order=AU-208&after=' + first['next'])
    require(len(first['items']) == 25 and len(second['items']) == 1 and not second['next']
            and {h['id'] for h in first['items'] + second['items']} == ids and shop.balance(account)['available'] == '4',
            'Two order pages cover all 26 independent reservations without losing reserved quantities')
    ref = path + '/' + second['items'][0]['id']
    for revision in range(1, 27):
        action = '/pick' if revision % 2 else '/put-back'
        shop.post(ref + action, step(shop, revision, 1, order=shop.other))
    newest = shop.call('a', ref)
    oldest = shop.call('a', ref + '?before=' + str(newest['earlier']))
    require([s['revision'] for s in newest['steps'] + oldest['steps']] == list(range(27, 0, -1))
            and not oldest['earlier'] and oldest['reservation'] == newest['reservation']
            and newest['reservation']['picked'] == '0' and shop.balance(account)['sequence'] == 1,
            'Reservation history continues at the previous revision without creating physical movements')


def verify_policy(shop, main, sql, require):
    session = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','inventory.manage',true), set_config('craftos.inventory_mode','reserve',true),
               set_config('craftos.inventory_orders','yes',true);
        INSERT INTO inventory.material_hold
            (tenant_id,company_id,account_id,reservation_id,revision,request_id,place_id,delta,picked_delta,
             action,reason,actor_id,occurred_at)
            VALUES ('{shop.root[1:]}','{shop.company}','{main}','{uid()}',1,'{uid()}','{shop.first}',1,0,
                    'reserve','Test','{shop.peer}',CURRENT_TIMESTAMP);
        ROLLBACK;"""
    attempt = sql(session, role='craftos_host_runtime', allow_error=True)
    require(attempt.returncode != 0 and 'row-level security' in attempt.stderr,
            'A runtime write without the reservation capability fails the database policy')
