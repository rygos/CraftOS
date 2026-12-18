from concurrent.futures import ThreadPoolExecutor

from count_fixture import CountWorkshop, repeat, review
from movement_fixture import command, uid


def verify_counts(base, accounts, sql, require):
    shop = CountWorkshop(base, accounts)
    post, call, path = shop.post, shop.call, shop.counts
    tag, scan = shop.scan()
    require(tag['labelId'] == shop.tag['id'] and tag['article']['number'] == 'D-40'
            and tag['accountId'] == shop.part and tag['placeId'] == shop.first and tag['sequence'] == 2
            and 'expected' not in tag and shop.scan('INV:D-40', kind='qr')[0] == tag,
            'Barcode and QR identify the same bin article without disclosing a target quantity')
    post(path + '/scan', scan | {'code': 'UNKNOWN'}, 404)
    post(path + '/scan', scan | {'placeId': shop.mobile}, 404)
    post(path + '/scan', scan | {'kind': 'url'}, 400)
    post(path + '/scan', scan | {'code': '  '}, 400)
    call('b', path, expected=403)
    post(path + '/scan', scan, 403, 'b')
    call('a', path.replace(shop.company, uid()), expected=403)
    shop.allow(1, *shop.review)
    call('b', shop.van + '/counts', expected=404)
    post(path + '/scan', scan, 403, 'b')
    request = shop.entry(22)
    post(path, request, 403, 'b')
    post(path, request | {'scan': None}, 400)
    post(path, request | {'expected': '22'}, 400)
    post(path, request | {'labelId': uid()}, 409)
    post(path, request | {'accountId': shop.other_part}, 409)
    post(path, request | {'sequence': 1}, 409)
    post(path, request | {'serial': 'FREE'}, 400)
    post(path, request | {'quantity': '-1'}, 400)
    post(path, request | {'scan': scan | {'placeId': shop.mobile}}, 404)
    with ThreadPoolExecutor(max_workers=2) as pool:
        copies = list(pool.map(lambda _: post(path, request), range(2)))
    first = copies[0]
    row = first['row']
    ref = path + '/' + row['id']
    require(copies[1] == first and not row['closed'] and row['latest']['expected'] == '24'
            and row['latest']['counted'] == '22' and row['latest']['difference'] == '-2'
            and first['canRecount'] and first['participated'] and not first['canReview']
            and not call('b', ref)['canRecount'] and call('b', ref)['canReview']
            and shop.balance(shop.part)['onHand'] == '29',
            'Concurrent submissions create one pending difference for the selected bin and never alter stock')
    post(path, request | {'quantity': '23'}, 409)
    post(path, request | {'requestId': uid()}, 409)
    call('a', shop.van + '/counts/' + row['id'], expected=404)
    call('a', ref + '?before=1', expected=400)
    post(ref + '/reviews', review(1), 403)
    post(ref + '/recounts', repeat(1, 2, 20), 403, 'b')
    shop.book(shop.part, command(2, shop.first, 'in', 3))
    require(call('b', ref)['stale'] and call('a', ref)['currentSequence'] == 3,
            'An intervening delivery invalidates the proposed difference')
    post(ref + '/reviews', review(1), 409, 'b')
    post(ref + '/recounts', repeat(1, 2, 20), 409)
    recount = repeat(1, 3, 26)
    revised = post(ref + '/recounts', recount)
    require(post(ref + '/recounts', recount) == revised and revised['history'][1] == row['latest']
            and revised['history'][0]['expected'] == '27' and revised['history'][0]['difference'] == '-1'
            and not revised['stale'] and shop.balance(shop.part)['onHand'] == '32',
            'A new count keeps the original evidence and compares against the updated physical stock')
    post(ref + '/reviews', review(1), 409, 'b')
    post(ref + '/reviews', review(2, 'post'), 400, 'b')
    decision = review(2)
    with ThreadPoolExecutor(max_workers=2) as pool:
        copies = list(pool.map(lambda _: post(ref + '/reviews', decision, account='b'), range(2)))
    latest = copies[0]['row']['latest']
    card = shop.card(shop.part)
    trace = call('a', card + '/journal')['items'][0]
    require(copies[0] == copies[1] and copies[0]['row']['closed'] and latest['posting'] == 4
            and trace['entry']['sequence'] == 4 and trace['entry']['kind'] == 'out' and trace['entry']['quantity'] == '1'
            and not trace['reversible'] and row['id'] in trace['entry']['reason']
            and trace['entry']['address']['placeId'] == shop.first and trace['origins'][0]['sequence'] == 1
            and shop.balance(shop.part)['onHand'] == '31' and post(path, request)['row']['closed'],
            'Independent approval posts the shortage exactly once to the journal with the correct FIFO origin')
    post(ref + '/reviews', decision | {'decision': 'reject'}, 409, 'b')
    post(ref + '/reviews', decision | {'requestId': uid()}, 409, 'b')
    post(ref + '/recounts', repeat(3, 4, 25), 409)
    shop.book(shop.part, command(4, shop.first, 'reverse', 1, against=4), 400)
    exact = post(path, shop.entry(5, place=shop.second))
    require(exact['row']['closed'] and exact['row']['latest']['difference'] == '0'
            and exact['row']['latest']['posting'] is None and not call('a', path)['items'],
            'An exact count in the second bin closes without a movement')
    plus = post(path, shop.entry(7, place=shop.second))['row']
    post(path + '/' + plus['id'] + '/reviews', review(1), account='b')
    added = call('a', card + '/journal')['items'][0]
    require(shop.balance(shop.part)['onHand'] == '33' and added['entry']['kind'] == 'in'
            and added['entry']['quantity'] == '2' and added['entry']['address']['placeId'] == shop.second,
            'An approved surplus adds two pieces only to the bin that was counted')

    reserved = post(card + '/reservations', {'requestId': uid(), 'order': shop.order, 'placeId': shop.first,
                    'quantity': '20', 'reason': 'Vorbereitung'})
    shortage = post(path, shop.entry(19))['row']
    reviews = path + '/' + shortage['id'] + '/reviews'
    post(reviews, review(1), 409, 'b')
    rejected = post(reviews, review(1, 'reject'), account='b')
    require(rejected['row']['closed'] and rejected['row']['latest']['posting'] is None
            and reserved['quantity'] == '20' and shop.balance(shop.part)['sequence'] == 5
            and shop.balance(shop.part)['available'] == '13',
            'Reserved stock survives a failed adjustment and rejection leaves the physical quantity unchanged')
    verify_count_labels(shop, require)
    verify_count_history(shop, require)
    context = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','inventory.read',true);
        SELECT count(*) FROM inventory.stock_count;
        ROLLBACK;"""
    attempt = sql(context, role='craftos_host_runtime')
    require(attempt.stdout.splitlines()[-2] == '0', 'Generic stock access does not expose a count history through SQL')


def verify_count_labels(shop, require):
    post, call, path = shop.post, shop.call, shop.counts
    meter, _ = shop.article('S-17', 'Prüfgerät', serial=True, batch=True)
    shop.label(meter, '530088', 'INV:17', serial='S-77', batch='A-10')
    shop.book(meter, command(0, shop.first, 'in', 1, serial='S-77', batch='A-10'))
    entry = shop.entry(0, '530088')
    post(path, entry | {'quantity': '0.5'}, 400)
    post(path, entry | {'serial': 'S-78'}, 409)
    post(path, entry | {'batch': 'A-11'}, 409)
    post(path, shop.entry(1, '530088', shop.second), 409)
    row = post(path, entry)['row']
    result = post(path + '/' + row['id'] + '/reviews', review(1), account='b')
    missing = call('a', shop.card(meter) + '/journal')['items'][0]['entry']
    require(result['row']['latest']['posting'] == 2 and missing['serial'] == 'S-77'
            and missing['batch'] == 'A-10' and shop.balance(meter)['onHand'] == '0',
            'A missing device is debited as a whole unit with the scanned lot and serial')
    cable, _ = shop.article('K-13', 'Kabel', 'M', batch=True)
    shop.label(cable, '530013', 'INV:13')
    for index, batch in enumerate(('A', 'B')):
        shop.book(cable, command(index, shop.first, 'in', '4.125', batch=batch))
    entry = shop.entry('4.375', '530013')
    post(path, entry, 400)
    change = post(path, entry | {'batch': 'a'})['row']
    post(path + '/' + change['id'] + '/reviews', review(1), account='b')
    require(change['latest']['expected'] == '4.125' and change['latest']['difference'] == '0.25'
            and shop.balance(cable)['onHand'] == '8.5', 'A manual lot after an unmarked scan isolates the other lot')
    raw, _ = shop.article('W-13', 'Winkel')
    shop.label(raw, '530014', 'INV:14')
    recorded = post(path, shop.entry('1', '530014'))['row']
    post(shop.card(raw) + '/tracking', {'revision': 0, 'serial': True, 'batch': False, 'reason': 'Neue Kennzeichnung'})
    ref = path + '/' + recorded['id']
    post(ref + '/reviews', review(1), 409, 'b')
    post(ref + '/recounts', repeat(1, 0, 1), 409)
    closed = post(ref + '/reviews', review(1, 'reject'), account='b')
    require(closed['row']['closed'] and shop.balance(raw)['sequence'] == 0,
            'A changed tracking rule requires a fresh scan instead of applying an untagged difference')


def verify_count_history(shop, require):
    call, post, path = shop.call, shop.post, shop.counts
    for _ in range(20):
        post(path, shop.entry(7, place=shop.second))
    page = call('a', path + '?closed=true')
    more = call('a', path + '?closed=true&after=' + page['next'])
    require(len(page['items']) == 25 and len(more['items']) == 2 and not more['next']
            and len({r['id'] for r in page['items'] + more['items']}) == 27,
            'The completed count list contains every closed count exactly once across two pages')
    start = post(path, shop.entry(25))['row']
    ref = path + '/' + start['id']
    for number in range(1, 26):
        post(ref + '/recounts', repeat(number, 5, 25))
    last = call('a', ref)
    past = call('a', ref + '?before=' + str(last['earlier']))
    require(len(last['history']) == 25 and past['history'] == [start['latest']] and past['earlier'] is None,
            'History pagination retains the original count after 25 recounts')
    shop.allow(2, *shop.review, 'inventory.counts.record')
    post(ref + '/recounts', repeat(26, 5, 24), account='b')
    post(ref + '/reviews', review(27), 403, 'a')
    post(ref + '/reviews', review(27), 403, 'b')
    resolved = post(ref + '/recounts', repeat(27, 5, 26))
    require(resolved['row']['closed'] and shop.balance(shop.part)['sequence'] == 5,
            'Neither original counter nor later counter can approve their own difference')
