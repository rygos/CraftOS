from concurrent.futures import ThreadPoolExecutor

from claim_fixture import change, complaint
from matching_fixture import MatchingWorkshop, example
from movement_fixture import uid


def confirmation(review):
    accounts = [{'position': line['position'], 'packageId': line['account']['target']['packageId']}
                for line in review['lines'] if line.get('account') and line['account']['target']]
    return {'digest': review['digest'], 'orderId': review['orderId'], 'revision': review['revision'],
            'receiptKey': review['receiptKey'], 'confirmed': True, 'accounts': accounts}


def verify_matching(base, accounts, sql, require, template):
    shop = MatchingWorkshop(base, accounts, template)
    call, post = shop.call, shop.post
    original = shop.handoff('RE-207', 12, transfer=False)
    queue = shop.invoices + '/purchases'
    path = queue + '/' + original['id'] + '/match'
    call('a', path, expected=404)
    post(shop.invoices + '/incoming/' + original['id'] + '/transfer',
         {'digest': original['digest'], 'orderReference': shop.reference, 'confirmed': True})
    call('b', path, expected=403)
    call('a', path.replace(shop.company, uid()), expected=403)
    foreign = '/' + post('', {'name': 'Anderer Rechnungsempfang', 'requestId': uid()}, 201, 'b')['id']
    call('a', path.replace(shop.root, foreign), expected=404)
    other = shop.comparison(shop.handoff('RE-208', 12, seller='Anderer Lieferant'))
    missing = shop.comparison(shop.handoff('RE-209', 12, reference='B-0000'))
    mixed = shop.call('a', shop.order_path)['number']
    repeated = shop.comparison(shop.handoff('RE-210', 2, reference=mixed))
    require(call('a', other)['problem'] == 'supplier' and call('a', missing)['problem'] == 'order'
            and call('a', repeated)['lines'][0]['problem'] == 'ambiguous',
            'Original, handoff, supplier, company, exact order and unambiguous article are mandatory')
    first = shop.accept(7, 1, 'blocked', False)
    require(call('a', path)['lines'][0]['available'] == '0', 'Blocked receipts do not cover invoice quantities')
    post(first + '/checks', {'revision': 1, 'decision': 'accepted', 'reason': 'Verpackung erneuert'})
    require(call('a', path)['lines'][0]['available'] == '0', 'Warehouse goods count only with a real posting')
    post(first + '/postings', {'revision': 2, 'batch': 'K-207'})
    held = call('a', path)
    post(path, confirmation(held), 409)
    require(held['lines'][0]['available'] == '7' and held['lines'][0]['problem'] == 'receipt'
            and not held['canConfirm'], 'A partial receipt keeps the intact invoice on hold')
    shop.accept(5, 2)
    review = call('a', path)
    cmd = confirmation(review)
    claim = first + '/claims'
    key = claim + '/' + post(claim, complaint(1))['items'][0]['id']
    post(path, cmd, 409)
    require(call('a', path)['lines'][0]['available'] == '11',
            'An intervening supplier claim changes the balance under the purchase lock')
    post(key + '/steps', change('cancel'))
    shop.reserve()
    balance = shop.balance(shop.construction)
    require(balance['onHand'] == balance['reserved'] == '12' and balance['available'] == '0',
            'All twelve received units are held for the material plan order at the project site')
    item = review['lines'][0]
    shop.allow(1, *shop.read, 'purchasing.claims.read', 'billing.purchases.read', 'billing.incoming.read',
               'billing.invoices.read', 'crm.addresses.read', 'projects.orders.read', 'crm.properties.read')
    require(not call('b', queue)['canCompare'] and call('b', queue)['matched'] is None,
            'Handoff visibility cannot disclose the comparison without cost rights')
    call('b', path, expected=403)
    shop.allow_review(2)
    call('b', path, expected=403)
    post(shop.site + '/access', {'revision': 0, 'access': 'read', 'membershipId': shop.member,
                                 'reason': 'Eingang am Kai prüfen'})
    require(call('b', queue)['canCompare'] and not call('b', path)['canConfirm'],
            'A reviewer can now see the two receipts but cannot post project costs')
    post(path, cmd, 403, 'b')
    before = call('a', shop.file)
    wrong = shop.comparison(shop.handoff('RE-211', 12, '9.75'))
    mismatch = call('a', wrong)
    post(wrong, confirmation(mismatch), 409)
    require(mismatch['lines'][0]['problem'] == 'price' and mismatch['net'] == '117.00'
            and mismatch['lines'][0]['expectedNet'] == '111.00', 'The agreed amount remains visible on a price hold')
    for key, value in [('accounts', []), ('receiptKey', '0' * 64), ('revision', 2), ('orderId', uid()), ('digest', '0' * 64),
                       ('accounts', [{'position': 1, 'packageId': uid()}])]:
        post(path, cmd | {key: value}, 409)
    for extra in ({'confirmed': False}, {'accounts': cmd['accounts'] * 2}, {'net': '1.00'}):
        post(path, cmd | extra, 400)
    require(call('a', shop.file) == before and not call('a', path)['matchedAt'],
            'No failed request writes a comparison or accepts client-supplied amounts')
    with ThreadPoolExecutor(2) as pool:
        copies = list(pool.map(lambda _: post(path, cmd), range(2)))
    confirmed = call('a', path)
    after = call('a', shop.file)
    costs = [v for v in after['values'] if v.get('purchase')]
    require(copies[0] == copies[1] == confirmed == post(path, cmd) and after['revision'] == before['revision'] + 1
            and len(costs) == 1 and not confirmed['canConfirm'] and confirmed['lines'][0]['account']['recorded']
            and [part['quantity'] for part in item['deliveries']] == ['7', '5'],
            'Concurrent confirmations and a retry assign the same two delivery lines and record one cost')
    cost = costs[0]
    evidence = cost['purchase']
    require(cost['amount'] == '111.00' and cost['packageId'] == shop.package and not cost['approvedBy']
            and evidence['orderNumber'] == 'AU-207' and evidence['invoice'] == 'RE-207'
            and evidence['deliveryNotes'] == ['LS-207/1 · 7 STK', 'LS-207/2 · 5 STK'],
            'The automatic cost remains traceable from project to order, invoice and both deliveries')
    revision = after['revision']
    entry = {k: cost[k] for k in ('id', 'packageId', 'stage', 'metric', 'unit', 'source')}
    post(shop.file, {'revision': revision, 'entry': entry | {'amount': '1', 'correction': 'Anderer Betrag'}}, 409)
    release = {'revision': revision, 'approve': cost['id']}
    post(shop.file, release, 403)
    post(shop.file, release, 200, 'b')
    approved = call('a', shop.file)
    total = next(t for t in approved['analysis']['totals'] if t['metric'] == 'cost')
    require(total['actual'] == '111.00' and total['pending'] == 0 and total['planned'] == '120.00'
            and total['difference'] == '-9.00' and approved['revision'] == revision + 1
            and post(path, cmd)['lines'][0]['account']['approved'] and call('a', shop.file) == approved
            and shop.balance(shop.construction) == balance,
            'Second-person approval includes the assigned EUR 111.00 in actual costs exactly once')
    require(call('b', queue)['matched'] == [original['id']], 'The purchase list distinguishes a saved comparison')
    verify_visibility(shop, sql, require)
    verify_replacement(shop, require)
    verify_partial(shop, require)
    verify_unplanned(shop, require)
    verify_split_projects(shop, require)
    example(base, accounts, template)


def verify_partial(shop, require):
    post, call = shop.post, shop.call
    stock = shop.demand(8)
    order = shop.order_goods([stock])
    delivery = order + '/deliveries/' + stock
    reference = call('a', order)['number']
    receipt = shop.accept(8, 3, delivery=delivery, place=shop.first)
    claims = receipt + '/claims'
    key = claims + '/' + post(claims, complaint(2))['items'][0]['id']
    post(key + '/returns', {'reference': 'RS-213'})
    before = call('a', shop.file)
    full = shop.comparison(shop.handoff('RE-212', 8, reference=reference))
    review = call('a', full)
    require(review['lines'][0]['problem'] == 'receipt' and review['lines'][0]['available'] == '6',
            'A supplier return removes only its original quantity from eligible receipts')
    post(full, confirmation(review), 409)
    candidates = [shop.comparison(shop.handoff(number, 4, reference=reference)) for number in ('RE-213', 'RE-214')]
    requests = [confirmation(call('a', path)) for path in candidates]
    with ThreadPoolExecutor(2) as pool:
        status = list(pool.map(lambda p: post(*p, expected=None), zip(candidates, requests)))
    require(sorted(status) == [200, 409], 'Competing invoices cannot consume the same warehouse receipt twice')
    final = shop.comparison(shop.handoff('RE-215', 2, reference=reference))
    remaining = call('a', final)
    line = remaining['lines'][0]
    saved = post(final, confirmation(remaining))
    require(line['available'] == '2' and line['invoiced'] == '4' and line['deliveries'][0]['quantity'] == '2'
            and saved['matchedAt'] and not saved['lines'][0]['account'] and call('a', shop.file) == before,
            'Two partial warehouse invoices exhaust six remaining items without a project charge')


def verify_unplanned(shop, require):
    post, call = shop.post, shop.call
    demand = shop.demand(2, project=True)
    order = shop.order_goods([demand])
    reference = call('a', order)['number']
    shop.accept(2, 4, delivery=order + '/deliveries/' + demand)
    mixed = shop.comparison(shop.handoff('RE-216', 1, reference=reference,
                                         lines=[('1', shop.article, 1, '9.25'), ('2', 'Kabeltrommel', 1, '1.00')]))
    partial = call('a', mixed)
    require(partial['lines'][1]['problem'] == 'article' and not partial['canConfirm'],
            'An unrelated second invoice line prevents confirmation of the entire invoice')
    path = shop.comparison(shop.handoff('RE-217', 2, reference=reference))
    offered = call('a', path)
    account = offered['lines'][0]['account']
    require(not account['target'] and [opt['packageId'] for opt in account['options']] == [shop.package],
            'A demand without a released plan needs an explicit order-linked work package')
    chosen = {'position': 1, 'packageId': shop.package}
    cmd = confirmation(offered)
    post(path, cmd, 409)
    post(path, cmd | {'accounts': [chosen | {'packageId': uid()}]}, 409)
    entry = {'packageId': shop.package, 'stage': 'actual', 'metric': 'cost', 'unit': 'EUR', 'amount': '1',
             'source': 'Bestellung ' + reference + ' · Pos. 1 · Rechnung RE-217'}
    state = shop.change(entry=entry)
    manual = next(v for v in state['values'] if v['source'] == entry['source'])
    post(path, cmd | {'accounts': [chosen]}, 409)
    pending = call('a', path)
    require(pending['matchedAt'] and pending['canConfirm'] and not pending['lines'][0]['account']['recorded']
            and call('a', shop.file) == state, 'A conflicting project source leaves a retryable assignment')
    shop.change(entry=entry | {'id': manual['id'], 'source': 'Interne Prüfung', 'correction': 'Falsche Herkunft'})
    saved = post(path, confirmation(pending))
    require(saved['lines'][0]['account']['recorded'] and saved['lines'][0]['account']['target']['orderNumber'] == 'AU-207',
            'The selected package determines the customer order using current project data')


def verify_visibility(shop, sql, require):
    context = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','purchasing.orders',true), set_config('craftos.goods_mode','deliveries',true);
        SELECT count(*) FROM purchasing.invoice_match;
        SELECT set_config('craftos.match_mode','compare',true);
        SELECT count(*) FROM purchasing.invoice_match;
        SELECT set_config('craftos.company_id','{uid()}',true);
        SELECT count(*) FROM purchasing.invoice_match;
        ROLLBACK;"""
    attempt = sql(context, role='craftos_host_runtime')
    require(attempt.stdout.splitlines()[-6:-1:2] == ['0', '1', '0'],
            'The runtime role can read comparison data only within the company and a comparison operation')


def verify_replacement(shop, require):
    post, call = shop.post, shop.call
    stock = shop.demand(4)
    order = shop.order_goods([stock])
    delivery = order + '/deliveries/' + stock
    first = shop.accept(2, 5, delivery=delivery, place=shop.first)
    path = shop.comparison(shop.handoff('RE-218', 2, reference=call('a', order)['number']))
    before = call('a', path)
    claims = first + '/claims'
    key = claims + '/' + post(claims, complaint(2))['items'][0]['id']
    post(key + '/returns', {'reference': 'RS-218'})
    shop.accept(2, 6, delivery=delivery, place=shop.first)
    post(path, confirmation(before), 409)
    replacement = call('a', path)
    require(replacement['canConfirm'] and before['receiptKey'] != replacement['receiptKey']
            and post(path, confirmation(replacement))['lines'][0]['deliveries'][0]['slipLine'] == 6,
            'A same-quantity replacement delivery needs a fresh review before its receipt can be consumed')


def verify_split_projects(shop, require):
    path, second, adjust = shop.shared_invoice()
    comparison = shop.call('a', path)
    choices = [{'position': line['position'], 'packageId': line['account']['options'][0]['packageId']}
               for line in comparison['lines']]
    cmd = confirmation(comparison) | {'accounts': choices}
    entry = {'packageId': choices[1]['packageId'], 'stage': 'actual', 'metric': 'cost', 'unit': 'EUR', 'amount': '1',
             'source': f"Bestellung {comparison['orderNumber']} · Pos. {choices[1]['position']} · Rechnung RE-219"}
    state = adjust(entry=entry)
    shop.post(path, cmd, 409)
    pending = shop.call('a', path)
    first = shop.call('a', shop.file)
    require(pending['matchedAt'] and [line['account']['recorded'] for line in pending['lines']] == [True, False]
            and shop.call('a', second) == state, 'A partial transfer keeps the first project and marks the second open')
    manual = next(v for v in state['values'] if v['source'] == entry['source'])
    adjust(entry=entry | {'id': manual['id'], 'source': 'Interne Prüfung', 'correction': 'Falsche Herkunft'})
    result = shop.post(path, confirmation(pending))
    final = shop.call('a', second)
    values = [v for file in (first, final) for v in file['values'] if (v.get('purchase') or {}).get('invoice') == 'RE-219']
    require(result == shop.post(path, cmd) and all(line['account']['recorded'] for line in result['lines'])
            and shop.call('a', shop.file) == first and shop.call('a', second) == final
            and [(v['purchase']['orderNumber'], v['amount']) for v in values] == [('AU-207', '18.50'), ('AU-208', '12.50')],
            'Resuming two orders assigns each cost once and leaves the first project revision untouched')
