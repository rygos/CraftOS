from concurrent.futures import ThreadPoolExecutor
from datetime import timedelta

from goods_fixture import GoodsWorkshop
from movement_fixture import command, uid


def verify_goods(base, accounts, sql, require):
    shop = GoodsWorkshop(base, accounts)
    call, post = shop.call, shop.post
    site, stock = shop.project_path, shop.stock_path
    screen = shop.buy + '/deliveries'
    receive, inspect = 'purchasing.receipts.receive', 'purchasing.receipts.inspect'
    due = call('a', screen + '?late=true')
    require(len(due['items']) == 2 and all(r['late'] and r['expectedOn'] == shop.due for r in due['items'])
            and {r['destination'] for r in due['items']} == {'PR-52', 'WERK'},
            'Delivery monitor distinguishes overdue site and stock lines from the same order')
    call('b', screen, expected=403)
    call('a', screen + '?after=' + shop.project_line, expected=400)
    call('a', screen + '?late=true&complete=true', expected=400)
    call('a', site.replace(shop.company, uid()), expected=403)
    call('a', site.replace(shop.project_line, uid()), expected=404)
    foreign = '/' + post('', {'name': 'Fremder Warenempfang', 'requestId': uid()}, 201, 'b')['id']
    call('a', site.replace(shop.root, foreign), expected=404)
    shop.allow(1, *shop.read)
    eta = {'revision': 0, 'expectedOn': (shop.today + timedelta(days=3)).isoformat(), 'reason': 'Schriftliche Zusage'}
    post(stock + '/dates', eta, 403, 'b')
    post(stock + '/dates', eta | {'reason': ''}, 400)
    changed = post(stock + '/dates', eta)
    post(stock + '/dates', eta, 409)
    require(changed['demand']['neededBy'] == shop.due and changed['expectedOn'] == eta['expectedOn']
            and [r['demandId'] for r in call('a', screen + '?late=true')['items']] == [shop.project_line]
            and call('a', screen)['items'][1]['remaining'] == '8',
            'A revised promise leaves the original need date intact and moves only one deadline')
    order = call('a', shop.order_path)
    reply = {'sequence': 3, 'revision': 1, 'supplierId': shop.supplier,
             'reference': order['transmission']['reference'], 'decision': 'declined', 'message': 'Rückfrage'}
    arrivals = site + '/receipts'
    receipt = shop.receipt(shop.gate, 5, 1)
    post(arrivals, receipt, 403, 'b')
    shop.allow(2, *shop.read, receive, inspect, 'inventory.stock.post')
    post(arrivals, receipt, 404, 'b')
    post(stock + '/receipts', shop.receipt(shop.first, 2, 1), 403, 'b')
    for wrong in (shop.first, shop.second, shop.mobile, uid()):
        post(arrivals, receipt | {'placeId': wrong}, 404)
    for wrong in ({'arrivedOn': '1900-01-01'}, {'arrivedOn': eta['expectedOn']}, {'slip': ''}, {'slipLine': 0},
                  {'quantity': '-1'}, {'quantity': '0'}, {'quantity': '1.0000001'}, {'postingId': uid()}):
        post(arrivals, receipt | wrong, 400)
    post(arrivals, receipt | {'quantity': '12.1'}, 409)
    with ThreadPoolExecutor(2) as pool:
        copies = list(pool.map(lambda _: post(arrivals, receipt), range(2)))
    first = copies[0]
    lot = first['receipts'][0]
    require(copies[1] == first and len(first['receipts']) == 1 and first['remaining'] == '7'
            and first['checking'] == '5' and lot['status'] == 'review' and 'postingId' not in lot
            and lot['placeId'] == shop.gate and shop.balance(shop.construction)['onHand'] == '0',
            'Concurrent retries retain one actual partial delivery without posting unexamined goods')
    post(arrivals, receipt | {'quantity': '6'}, 409)
    post(stock + '/receipts', shop.receipt(shop.first, 3, 1), 409)
    post(shop.order_path + '/replies', reply, 409)
    guarded = call('b', site)
    require(guarded['restricted'] and not guarded['receipts'] and not guarded['places']
            and 'LS-520' not in str(guarded) and shop.gate not in str(guarded),
            'An order reader without site access sees the remaining quantity but no receipt or place details')
    access = shop.site + '/access'
    grant = {'revision': 0, 'membershipId': shop.member, 'access': 'read', 'reason': 'Sichtprüfung'}
    post(access, grant)
    checks = arrivals + '/' + lot['id'] + '/checks'
    postings = arrivals + '/' + lot['id'] + '/postings'
    decision = {'revision': 0, 'decision': 'blocked', 'reason': 'Beschädigte Umverpackung'}
    transfer = {'revision': 2, 'batch': 'K-540'}
    post(checks, decision, 403, 'b')
    post(stock + '/receipts/' + lot['id'] + '/checks', decision, 404)
    post(postings, transfer | {'revision': 0}, 409)
    post(access, grant | {'access': 'book', 'revision': 1})
    shop.allow(3, *shop.read, inspect)
    blocked = post(checks, decision, account='b')
    post(checks, decision, 409)
    post(postings, transfer | {'revision': 1}, 409)
    post(checks, decision | {'revision': 1, 'decision': 'posted'}, 400)
    require(blocked['blocked'] == '5' and blocked['checking'] == '0' and blocked['remaining'] == '7'
            and blocked['receipts'][0]['checks'][0]['actor'] == shop.peer
            and shop.balance(shop.construction)['available'] == '0',
            'Blocked goods cannot be transferred and remain unavailable at the authorized site')
    approval = decision | {'revision': 1, 'decision': 'accepted', 'reason': 'Ware unversehrt'}
    approved = post(checks, approval, account='b')
    post(checks, decision | {'revision': 2}, 409)
    post(postings, transfer, 403, 'b')
    post(postings, {'revision': 2}, 400)
    post(postings, transfer | {'quantity': '55'}, 400)
    require(approved['accepted'] == '5' and approved['blocked'] == '0' and not approved['receipts'][0]['posting']
            and [v['status'] for v in approved['receipts'][0]['checks']] == ['accepted', 'blocked']
            and shop.balance(shop.construction)['available'] == '0',
            'The quality history remains intact and release alone never changes inventory')
    post(access, grant | {'access': 'none', 'revision': 2})
    shop.allow(4, *shop.read, receive, 'inventory.stock.post')
    post(postings, transfer, 404, 'b')
    with ThreadPoolExecutor(2) as pool:
        bookings = list(pool.map(lambda _: post(postings, transfer), range(2)))
    proof = bookings[0]['receipts'][0]['posting']
    post(postings, transfer | {'batch': 'FREMD'}, 409)
    shop.book(shop.construction, command(1, shop.gate, 'reverse', 5, against=1, batch='K-540'), 400)
    journal = call('a', shop.card(shop.construction) + '/journal')['items']
    require(bookings[0] == bookings[1] and proof['sequence'] == 1 and proof['batch'] == 'K-540'
            and len(journal) == 1 and journal[0]['entry']['batch'] == proof['batch'] and not journal[0]['reversible']
            and shop.balance(shop.construction)['available'] == '5' and shop.balance(shop.work)['onHand'] == '0',
            'The stock transfer is retryable, correctly labeled and counted exactly once on the construction site')
    with ThreadPoolExecutor(2) as pool:
        statuses = list(pool.map(lambda line: post(arrivals, shop.receipt(shop.gate, 7, line), None), (2, 3)))
    require(sorted(statuses) == [200, 409] and call('a', site)['remaining'] == '0'
            and not call('a', screen + '?late=true')['items'],
            'Competing final deliveries cannot exceed the remaining amount or leave a stale overdue position')
    complete = call('a', screen + '?complete=true')['items']
    require(len(complete) == 1 and complete[0]['remaining'] == '0' and not complete[0]['late'],
            'The full delivery stays reachable for inspection even after leaving the backlog')
    post(site + '/dates', eta, 409)
    last = next(r for r in call('a', site)['receipts'] if r['id'] != lot['id'])
    rejection = {'revision': 0, 'decision': 'rejected', 'reason': 'Falsche Bauform'}
    reject_path = arrivals + '/' + last['id'] + '/checks'
    post(reject_path, rejection, 403, 'b')
    returned = post(reject_path, rejection)
    post(reject_path, approval, 409)
    require(returned['remaining'] == returned['rejected'] == '7'
            and call('a', screen + '?late=true')['items'][0]['remaining'] == '7'
            and not call('a', screen + '?complete=true')['items'],
            'Rejected parts reopen the original deadline and do not duplicate inventory')
    post(shop.order_path + '/replies', reply | {'decision': 'confirmed'})
    proposal = shop.card(shop.work) + '/proposal'
    require(call('a', proposal)['incoming'] == '8', 'A confirmed line covers only its warehouse')
    delivery = post(stock + '/receipts', shop.receipt(shop.first, 3, 4))
    row = stock + '/receipts/' + delivery['receipts'][0]['id']
    post(row + '/checks', decision)
    plan = call('a', proposal)
    require(plan['stock']['available'] == '0' and plan['incoming'] == plan['projected'] == '5',
            'Checking and blocked quantities are excluded even from projected coverage')
    post(row + '/checks', approval)
    require(call('a', proposal)['incoming'] == '8', 'Approved goods waiting for transfer cover demand only once')
    post(row + '/postings', transfer)
    plan = call('b', proposal)
    require(plan['stock']['available'] == '3' and plan['incoming'] == '5' and plan['projected'] == '8',
            'Posted material moves from incoming to available without double coverage')
    blank = shop.demand(1)
    draft = shop.order_goods([blank], send=False)
    call('a', draft + '/deliveries/' + blank, expected=409)
    post(draft + '/deliveries/' + blank + '/receipts', shop.receipt(shop.first, 1, 5), 409)
    more = [shop.demand(1) for _ in range(24)]
    shop.order_goods(more)
    first = call('a', screen)
    second = call('a', screen + '?date=' + first['nextDate'] + '&after=' + first['next'])
    require(len(first['items']) == 25 and len(second['items']) == 1 and not second['next']
            and {v['demandId'] for v in first['items'] + second['items']} == {shop.project_line, shop.stock_line, *more},
            'A deadline cursor visits all 26 lines including ties without exposing a draft')
    positions = {v['demandId']: v['position'] for v in first['items'] + second['items']}
    require(positions[shop.project_line] == 1 and positions[shop.stock_line] == 2 and
            [positions[key] for key in more] == list(range(1, 25)),
            'Identical items at the same destination retain their distinct order line numbers across pages')
    context = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','purchasing.orders',true);
        SELECT count(*) FROM purchasing.goods_receipt;
        ROLLBACK;"""
    attempt = sql(context, role='craftos_host_runtime')
    require(attempt.stdout.splitlines()[-2] == '0', 'Order access without a receipt mode cannot disclose delivery notes')
