"""Check receivables, dated discounts, reminders and two local payment providers over the real API."""
from base64 import b64decode
from concurrent.futures import ThreadPoolExecutor
from datetime import timedelta
from pathlib import Path
from subprocess import run
from tempfile import TemporaryDirectory
from uuid import uuid4
from xml.etree import ElementTree


def verify_payments(invoices, foreign, prepare, command, approve, post, call, download, require,
                    today, actor, address, cancelled, capture):
    copies = invoices + '/invoices/'
    discount = {'mode': 'discount', 'discountDays': 10, 'discountBasisPoints': 200}
    rates = {'mode': 'instalments', 'instalments': [
        {'days': 7, 'amount': '400.00'}, {'days': 21, 'amount': '400.00'}, {'days': 42, 'amount': '637.52'}]}
    schedule = {'reminderAfter': 2, 'firstAfter': 5, 'secondAfter': 8}

    def day(delta):
        return (today + timedelta(days=delta)).isoformat()

    def issue(code, plan=None, kind='b2b'):
        file, basis, path, dest = prepare(kind, code=code, rule=7)
        if plan:
            file = command(file, 'edit', draft=basis | {'plan': plan})
        issued = command(approve(file), 'issue')
        document = issued['invoices'][0]['document']
        account = copies + document['id'] + '/account'
        view = call('a', account)
        require(view['invoiceNumber'] == document['number'] and view['testMode'] and view['active'] and
                view['revision'] == 0 and view['claim']['gross'] == '1437.52' and view['today'] == day(0) and
                view['plan'] == document['terms'].get('plan'), 'New receivable is linked to its issued snapshot')
        return issued, view, path, dest

    def account(view):
        return copies + view['invoiceId'] + '/account'

    def request(view, action, **data):
        return {'requestId': str(uuid4()), 'action': action, 'revision': view['revision'], 'digest': view['digest'],
                'confirmed': True, 'reason': 'Abgleich im Testbetrieb'} | data

    def change(view, action, expected=200, **data):
        return post(account(view), request(view, action, **data), expected)

    def advance(view, days):
        return change(view, 'simulate', testDate=day(days))

    def bank(view, value, ref, expected=200):
        return change(view, 'collect', expected, amount=value, reference=ref, paidOn=view['today'])

    def blocked_reversal(file):
        item = file['invoices'][0]
        post(invoices + '/files/' + file['id'] + '/correction', {'revision': file['revision'], 'digest': file['digest'],
             'invoiceId': item['document']['id'], 'invoiceDigest': item['digest'], 'action': 'cancel',
             'confirmed': True, 'reason': 'Zahlung schon unterwegs'}, 409)

    def original(file, name):
        item = file['invoices'][0]
        data = download(copies + item['document']['id'] + '/original', item,
                        'application/xml' if name.endswith('.xml') else 'application/pdf')
        if capture:
            capture(name, data)
        return data

    def check_code(view, expected):
        slip = call('a', account(view) + '/qr')
        png = b64decode(slip['png'], validate=True)
        with TemporaryDirectory() as folder:
            path = Path(folder) / 'payment.png'
            path.write_bytes(png)
            qr = run(['zbarimg', '--quiet', '--raw', str(path)], timeout=15, check=True, capture_output=True)
        require(png.startswith(b'\x89PNG') and slip['error'] is None and slip['iban'] == 'DE79000000001234567890' and
                slip['name'] == 'Dockbau GmbH' and slip['amount'] == expected and slip['reference'] == view['invoiceNumber'] and
                qr.stdout.decode().splitlines() == ['BCD', '002', '1', 'SCT', '', slip['name'], slip['iban'],
                                                    'EUR' + expected, '', '', view['invoiceNumber']],
                'Independently decoded EPC QR matches seller, IBAN, current payable amount and invoice reference')

    void = call('a', copies + cancelled['invoices'][0]['document']['id'] + '/account')
    require(void['status'] == 'cancelled' and not void['active'] and void['claim']['open'] == '0.00',
            'A cancelled invoice never remains collectible')
    call('a', account(void) + '/qr', expected=409)
    bank(void, '1.00', 'BANK-VOID', 409)
    change(void, 'remind', 409)

    early, view, *_ = issue('Skontofall', discount)
    order = early['invoices'][0]['document']
    url = account(view)
    raw = original(early, 'skonto.xml')
    xml = ElementTree.fromstring(raw)
    require(xml.findtext('{*}PaymentTerms/{*}Note') == '#SKONTO#TAGE=10#PROZENT=2.00#\n' and
            xml.findtext('{*}DueDate') == order['dueOn'] == day(14) and
            xml.findtext('.//{*}PayableAmount') == '1437.52' and view['claim']['discount'] ==
            {'until': day(10), 'basisPoints': 200, 'basis': '1437.52', 'amount': '28.75',
             'discounted': '1408.77', 'available': True}, 'UBL shows the full claim and structured discount')
    item = early['invoices'][0]
    pdf_info = post(copies + order['id'] + '/formats', {'confirmed': True, 'digest': item['digest'],
                                                        'profile': 'zugferd-2.5.2-en16931'})
    document = download(copies + order['id'] + '/zugferd', item | {'digest': pdf_info['digest']}, 'application/pdf')
    with TemporaryDirectory() as folder:
        source, target = Path(folder) / 'skonto.pdf', Path(folder) / 'terms.xml'
        source.write_bytes(document)
        run(['pdfdetach', '-savefile', 'factur-x.xml', '-o', target, source], check=True, timeout=15)
        cii = target.read_bytes()
    require(ElementTree.fromstring(cii).findtext('.//{*}SpecifiedTradePaymentTerms/{*}Description') ==
            xml.findtext('{*}PaymentTerms/{*}Note'), 'CII and UBL share the exact same discount')
    if capture:
        capture('hybrid-skonto.pdf', document)
        capture('hybrid-skonto-cii.xml', cii)
    check_code(view, '1408.77')
    call('a', foreign + '/invoices/' + view['invoiceId'] + '/account', expected=404)
    for action, extra in [('collect', dict(paidOn=day(0), reference='A', amount='1.00')), ('remind', {}),
                          ('hold', {}), ('schedule', dict(schedule=schedule)), ('simulate', dict(testDate=day(3))),
                          ('terms', dict(plan={'mode': 'standard'})), ('connect', dict(amount='1408.77', channel='online'))]:
        post(url, request(view, action, **extra), 403, 'b')
    for delta in ({'confirmed': False}, {'actorId': actor}, {'iban': 'not permitted'}, {'amount': '2.00'}):
        post(url, request(view, 'hold') | delta, 400)
    bank(view, '1437.53', 'BANK-OVER', 409)
    bank(view, '1.00', 'bank-test-1', 409)
    change(view, 'collect', 400, amount='1.00', paidOn=day(1), reference='DAY')
    view = advance(view, 10)
    incoming = request(view, 'collect', amount='1408.77', reference='Bank-Skonto', paidOn=view['today'])
    with ThreadPoolExecutor(max_workers=2) as pool:
        a, b = list(pool.map(lambda _: post(url, incoming), range(2)))
    require(a == b == post(url, incoming) and a['status'] == 'paid' and a['claim']['open'] == '0.00' and
            a['claim']['discountApplied'] == '28.75' and a['claim']['paid'] == '1408.77' and len(a['history']) == 2 and
            a['history'][-1]['reference'] == 'BANK-SKONTO' and original(early, 'skonto.xml') == raw,
            'Parallel posting on the last eligible day applies a discount once and preserves the original')
    post(url, incoming | {'amount': '16.00'}, 409)
    call('a', url + '/qr', expected=409)
    change(a, 'remind', 409)
    blocked_reversal(early)

    late, view, *_ = issue('Spaetfall', discount, 'b2c')
    pdf = original(late, 'skonto.pdf')
    text = run(['pdftotext', '-layout', '-', '-'], input=pdf, check=True, timeout=15, capture_output=True).stdout.decode()
    require(all(part in text for part in ('2,00 % Skonto', '1.408,77', '28,75', '1.437,52', view['invoiceNumber'],
                                           'DE79000000001234567890', 'Dockbau GmbH')), 'PDF shows all payment data')
    check_code(view, '1408.77')
    view = advance(view, 11)
    check_code(view, '1437.52')
    view = bank(view, '1408.77', 'BANK-LATE')
    require(not view['claim']['discount']['available'] and view['claim']['discountApplied'] == '0.00' and
            view['claim']['open'] == '28.75', 'Discount does not apply to a late entry')
    bank(view, '1.00', 'bank-late', 409)
    change(view, 'terms', 409, plan={'mode': 'standard'})
    change(view, 'schedule', 400, schedule=schedule | {'firstAfter': 2})

    instalment, view, *_ = issue('Ratenfall', rates)
    xml = ElementTree.fromstring(original(instalment, 'raten.xml'))
    require(xml.findtext('{*}DueDate') == day(42) and 'Rate 3 bis ' + day(42) in
            xml.findtext('{*}PaymentTerms/{*}Note') and view['claim']['dueOn'] == day(7),
            'Invoice lists the final due date and the next instalment remains individually visible')
    check_code(view, '400.00')
    view = bank(view, '510.15', 'BANK-RATEN')
    require([r['open'] for r in view['claim']['rates']] == ['0.00', '289.85', '637.52'] and
            view['claim']['open'] == '927.37' and view['claim']['dueOn'] == day(21),
            'A partial receipt reduces the oldest instalments exactly to the cent')
    view = change(view, 'schedule', schedule=schedule)
    change(advance(view, 22), 'remind', 409)
    view = advance(call('a', account(view)), 23)
    held = change(view, 'hold')
    change(held, 'remind', 409)
    change(view, 'remind', 409)
    view = change(held, 'release')
    def overview(file):
        return next(r['payment'] for r in call('a', invoices)['items'] if r['id'] == file['id'])

    require(overview(instalment)['reminderDue'] and overview(instalment)['open'] == '927.37',
            'The list separates the open claim from the original amount without fetching one account per row')
    for stage, amount, offset in [(1, '289.85', 23), (2, '189.85', 26), (3, '169.85', 29)]:
        require(view['nextDate'] == day(offset) and view['nextStage'] == stage,
                'Next collection step matches the configured deadline')
        if stage > 1:
            view = advance(view, offset)
        body = request(view, 'remind')
        view = post(account(view), body)
        notice = view['history'][-1]['notice']
        require(notice['stage'] == stage and notice['dueOn'] == day(21) and notice['amount'] == amount and
                notice['receiptId'] and notice['destination'] == 'ratenfall@example.invalid' and
                view['invoiceNumber'] in notice['subject'] and amount.replace('.', ',') in notice['message'] and
                actor == view['history'][-1]['actorId'] and post(account(view), body) == view,
                'One traceable test delivery collects only the currently overdue balance')
        change(view, 'remind', 409)
        if stage < 3:
            view = bank(view, '100.00' if stage == 1 else '20.00', 'BANK-STUFE-' + str(stage))
    view = bank(view, '169.85', 'BANK-RATE2')
    require(view['nextStage'] == 1 and view['nextDate'] == day(44) and view['claim']['open'] == '637.52',
            'Future instalments have their own collection cycle')
    view = bank(advance(view, 45), '637.52', 'BANK-RATE3')
    change(view, 'remind', 409)
    require(overview(instalment)['status'] == 'paid' and not overview(instalment)['reminderDue'] and
            call('b', invoices + '/files/' + instalment['id'])['account'] == view,
            'List, reviewer and account agree after full payment')
    require(view['status'] == 'paid' and not view['nextDate'] and view['claim']['paid'] == '1437.52',
            'A fully paid invoice stops even an already due reminder')

    fixed, view, path, dest = issue('Vereinbarung')
    unchanged = fixed['invoices'][0]
    change(view, 'terms', 400, plan=rates | {'instalments': rates['instalments'][:2]})
    change(view, 'terms', 400, plan=rates, reason=' ')
    view = change(view, 'terms', plan=rates)
    require(view['history'][0]['actorId'] == actor and view['history'][0]['reason'] and
            view['plan']['instalments'] == rates['instalments'] and
            call('b', invoices + '/files/' + fixed['id'])['invoices'][0] == unchanged,
            'A new agreement has its own reason, actor and snapshot without overwriting the issued original')
    view = change(view, 'terms', plan={'mode': 'standard'})
    view = advance(change(view, 'schedule', schedule=schedule), 16)
    call('a', path + '/' + dest, method='PUT', body={'revision': 3, 'address': address | {'street': 'Neuer Weg 10'}})
    change(view, 'remind', 409)
    require(call('a', account(view)) == view, 'Changed CRM delivery details block sending without a misleading receipt')

    fixed_view = view
    for channel, label in [('online', 'Testshop'), ('till', 'Testkasse')]:
        file, view, *_ = issue(label)
        url = account(view)
        issued_item = file['invoices'][0]
        original_path = copies + issued_item['document']['id'] + '/original'
        issued_bytes = download(original_path, issued_item, 'application/xml')
        change(view, 'connect', 409, channel=channel, amount='140.00')
        change(view, 'connect', 400, channel='other', amount='1437.52')
        view = change(view, 'connect', channel=channel, amount='1437.52')
        blocked_reversal(file)
        bank(view, '12.00', 'BANK-INTENT', 409)
        call('a', url + '/qr', expected=409)

        def reply(state, status):
            return post(url + '/test-reply', {'intentId': state['intent']['id'], 'confirmed': True, 'status': status})

        waiting = reply(view, 'pending')
        post(url + '/confirm', waiting, 403, 'b')
        pending = post(url + '/confirm', waiting)
        require(pending == post(url + '/confirm', waiting) and pending['claim']['paid'] == '0.00' and
                pending['intent'] == view['intent'], 'Pending replies cannot settle a bill or duplicate an entry')
        # A genuine, authenticated confirmation may already be in flight
        # when this synthetic transaction is declined. It was never committed.
        delayed = reply(pending, 'confirmed')
        rejected = post(url + '/confirm', reply(pending, 'declined'))
        require(not rejected['intent'] and rejected['claim']['open'] == '1437.52',
                'A declined test transaction leaves no claim reduction')
        post(url + '/confirm', delayed, 409)
        require(rejected['status'] == 'open' and rejected['claim']['paid'] == '0.00' and
                rejected['history'][-1]['kind'] == 'declined' and
                not any(entry['kind'] == 'receipt' for entry in rejected['history']) and
                call('a', url) == rejected, 'A delayed valid reply cannot settle a declined test intent: ' + channel)
        retry = change(rejected, 'connect', channel=channel, amount='1437.52')
        require(retry['intent']['id'] != delayed['intentId'] and retry['claim']['paid'] == '0.00',
                'The replacement intent has its own identity: ' + channel)
        post(url + '/confirm', delayed, 409)
        require(call('a', url) == retry and retry['status'] == 'open' and
                not any(entry['kind'] == 'receipt' for entry in retry['history']),
                'A delayed valid reply cannot change the replacement intent: ' + channel)
        success = reply(retry, 'confirmed')
        post(url + '/confirm', success | {'amount': '1.00'}, 403)
        post(url + '/confirm', success | {'signature': ''}, 403)
        post(account(fixed_view) + '/confirm', success, 403)
        with ThreadPoolExecutor(max_workers=2) as pool:
            a, b = list(pool.map(lambda _: post(url + '/confirm', success), range(2)))
        require(a == b == post(url + '/confirm', success) and a['status'] == 'paid' and a['claim']['paid'] == '1437.52'
                and a['invoiceNumber'] == success['invoiceNumber'] and a['invoiceNumber'] == file['invoices'][0]['document']['number']
                and a['history'][-1]['channel'] == channel and a['history'][-1]['reference'] == success['reference']
                and sum(1 for entry in a['history'] if entry['kind'] == 'receipt') == 1 and
                success['signature'] not in str(a), 'Single authenticated test receipt linked to the exact bill for ' + channel)
        post(url + '/confirm', delayed, 409)
        final_file = call('a', invoices + '/files/' + file['id'])
        require(call('a', url) == a and final_file['account'] == a and
                final_file['invoices'][0] == issued_item and
                download(original_path, issued_item, 'application/xml') == issued_bytes,
                'A late discarded intent cannot alter the settled account, receipt or invoice original: ' + channel)
