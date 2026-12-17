"""Exercise cumulative billing on the existing invoice fixture through the public HTTP contract."""
from concurrent.futures import ThreadPoolExecutor
from datetime import timedelta
from subprocess import run
from uuid import uuid4
from xml.etree import ElementTree


def verify_progress(invoices, foreign_area, prepare, command, approve, post, download, require, today, capture):
    def stage(kind, net, file=None):
        balance = file and file['balance']
        descriptions = {'advance': 'Vereinbarte Vorauszahlung für Armaturen und Anschlüsse',
                        'instalment': 'Rohrleitungen verlegt und auf Dichtheit geprüft',
                        'partial': 'Waschplatz im Erdgeschoss abgenommen und gesondert vereinbart',
                        'final': 'Armaturen montiert, Wasseranschlüsse fertiggestellt und abgenommen'}
        return {'kind': kind, 'cumulativeNet': net, 'description': descriptions[kind],
                'previousIds': [item['id'] for item in balance['items']] if balance else [],
                'balanceDigest': balance and balance['digest'], 'confirmed': True}

    def pay(file, amount, reference, index=-1):
        return {'requestId': str(uuid4()), 'invoiceId': file['balance']['items'][index]['id'],
                'reference': reference, 'amount': amount, 'paidOn': today.isoformat(),
                'confirmed': True, 'balanceDigest': file['balance']['digest']}

    def original(file, name):
        item = file['invoices'][0]
        path = invoices + '/invoices/' + item['document']['id'] + '/original'
        data = download(path, item, 'application/pdf' if name.endswith('.pdf') else 'application/xml')
        if capture:
            capture(name, data)
        return data

    def xml(file, name, kind, credit, payable):
        data = original(file, name + '.xml')
        root = ElementTree.fromstring(data)
        ids = [e.findtext('{*}InvoiceDocumentReference/{*}ID') for e in root.findall('{*}BillingReference')]
        require(ids == [r['number'] for r in file['balance']['items'][:-1]] and
                root.findtext('{*}InvoiceTypeCode') == kind and
                root.findtext('.//{*}PrepaidAmount') == credit and root.findtext('.//{*}PayableAmount') == payable and
                root.findtext('.//{*}InvoiceLine/{*}LineExtensionAmount') == file['terms']['totals']['net'] and
                b'BANK-TEST' not in data, 'Cumulative UBL references, credits and current payable for ' + name)
        return root

    draft, basis, *_ = prepare('b2b', manual=True, code='Abschnitt', progress=stage('advance', '200.00'))
    path = '/files/' + draft['id'] + '/payments'
    payments = invoices + path
    post(payments, {'invoiceId': str(uuid4()), 'requestId': str(uuid4()), 'reference': 'VORAB', 'amount': '1.00',
                    'confirmed': True, 'balanceDigest': 'A', 'paidOn': today.isoformat()}, 404)
    advance = command(approve(draft), 'issue')
    first = xml(advance, 'anzahlung', '380', '0.00', '238.00')
    require('Anzahlungsrechnung' in first.findtext('{*}Note') and first.find('.//{*}ActualDeliveryDate') is None and
            first.findtext('{*}InvoicePeriod/{*}StartDate') == first.findtext('{*}InvoicePeriod/{*}EndDate') == today.isoformat(),
            'An advance never asserts that delivery already took place')
    incoming = pay(advance, '100.00', 'bank-test-1')
    post(payments, incoming, 403, 'b')
    post(foreign_area + path, incoming, 404)
    for change in ({'paidOn': (today + timedelta(days=1)).isoformat()}, {'paidOn': (today - timedelta(days=1)).isoformat()},
                   {'amount': '0.00'}, {'amount': '1.011'}, {'confirmed': False}, {'net': '10.00'}):
        post(payments, incoming | change, 400)
    post(payments, incoming | {'amount': '238.01'}, 409)
    with ThreadPoolExecutor(max_workers=2) as pool:
        a, b = list(pool.map(lambda _: post(payments, incoming), range(2)))
    require(a == b == post(payments, incoming) and len(a['balance']['payments']) == 1 and
            a['balance']['openGross'] == '138.00', 'Concurrent and retried receipts create one immutable payment')
    post(payments, incoming | {'reference': 'BANK-TEST-2'}, 409)
    post(payments, pay(a, '5.00', ' BANK-TEST-1 '), 409)
    post(payments, pay(advance, '10.00', 'BANK-TEST-2'), 409)
    progress = stage('instalment', '600.00', a)
    for ids in ([], [str(uuid4())], progress['previousIds'] * 2):
        command(a, 'edit', 409, draft=basis | {'progress': progress | {'previousIds': ids}})
    command(a, 'edit', 409, draft=basis | {'progress': None})
    command(a, 'edit', 400, draft=basis | {'progress': progress, 'months': 1})
    preparing = command(a, 'edit', draft=basis | {'progress': progress})
    approved = approve(preparing)
    paid = post(payments, pay(approved, '138.00', 'BANK-TEST-2'))
    command(approved, 'issue', 409)
    require(paid['balance']['openGross'] == '0.00' and paid['terms']['totals']['payable'] == '614.00',
            'A late receipt blocks the approved stale claim without changing the saved snapshot')
    refreshed = command(paid, 'edit', draft=basis | {'progress': stage('instalment', '600.00', paid)})
    current = approve(refreshed)
    with ThreadPoolExecutor(max_workers=2) as pool:
        issued = list(pool.map(lambda _: command(current, 'issue'), range(2)))
    instalment = command(current, 'issue')
    require(issued[0] == issued[1] == instalment and len(instalment['invoices']) == 2,
            'Simultaneous issuance of an instalment produces one approved successor')
    xml(instalment, 'abschlag', '326', '238.00', '476.00')
    post(payments, pay(instalment, '1.00', 'BANK-TEST-3', 0), 409)
    receipt = pay(instalment, '238.00', 'BANK-TEST-3')
    middle = post(payments, receipt)
    partial = command(command(middle, 'edit', draft=basis | {'progress': stage('partial', '800.00', middle)}), 'issue')
    xml(partial, 'teilrechnung', '326', '476.00', '476.00')
    require(partial['balance']['items'][1]['superseded'] and partial['balance']['items'][1]['openGross'] == '0.00' and
            partial['balance']['openGross'] == '476.00' and partial['terms']['settlement']['creditNet'] == '400.00' and
            partial['terms']['settlement']['creditTax'] == '76.00',
            'Unpaid progress is replaced and only actual receipts are credited with their tax share')
    post(payments, pay(partial, '5.00', 'BANK-TEST-4', 1), 409)
    part_paid = post(payments, pay(partial, '400.00', 'BANK-TEST-4'))
    final_draft = basis | {'progress': stage('final', None, part_paid)}
    final = command(approve(command(part_paid, 'edit', draft=final_draft)), 'issue')
    xml(final, 'schlussrechnung', '380', '0.00', '485.52')
    require(final['terms']['totals']['net'] == '408.00' and final['terms']['settlement']['closedNet'] == '800.00' and
            final['terms']['settlement']['cumulativeNet'] == '1208.00' and final['balance']['paidGross'] == '876.00' and
            final['balance']['openGross'] == '561.52' and final['balance']['separateOpenGross'] == '76.00' and
            len([stop for stop in final['history'] if stop['action'] == 'issue']) == 4,
            'Partial invoice stays independent and outstanding total equals contract gross minus all receipts')
    command(final, 'edit', 409, draft=final_draft)
    paid_partial = post(payments, pay(final, '76.00', 'BANK-TEST-5', 2))
    settled = post(payments, pay(paid_partial, '485.52', 'BANK-TEST-6'))
    require(settled['balance']['openGross'] == '0.00' and settled['balance']['paidGross'] == '1437.52' and
            settled['invoices'] == final['invoices'] and settled['invoices'][-1] == advance['invoices'][0],
            'Later settlement changes no original, historic breakdown, author or signature')

    consumer, template, *_ = prepare('b2c', manual=True, code='Abschnitt-Privat', progress=stage('instalment', '0.50'))
    paid_first = command(consumer, 'issue')
    consumer_path = invoices + '/files/' + consumer['id'] + '/payments'
    post(consumer_path, pay(paid_first, '0.60', 'BANK-TEST-6'), 409)
    other = pay(paid_first, '0.60', 'BANK-TEST-7')
    post(consumer_path, other | {'invoiceId': incoming['invoiceId']}, 404)
    closed = post(consumer_path, other)
    next_stage = stage('final', None, closed)
    command(closed, 'edit', 409, draft=template | {'progress': next_stage | {'previousIds': [incoming['invoiceId']]}})
    complete = command(command(closed, 'edit', draft=template | {'progress': next_stage}), 'issue')
    pdf = original(complete, 'schlussrechnung.pdf')
    text = run(['pdftotext', '-layout', '-', '-'], input=pdf, capture_output=True, check=True, timeout=15).stdout.decode()
    require(all(word in text for word in ('Schlussrechnung', '0,50 EUR', '0,10 EUR', '0,60 EUR', '1.436,92 EUR',
            paid_first['invoices'][0]['document']['number'])) and 'BANK-TEST' not in text,
            'Consumer final shows its predecessor, cent rounding, tax split and payable without internal references')
    require(complete['balance']['openGross'] == '1436.92' and complete['terms']['settlement']['creditGross'] == '0.60',
            'Disjoint invoice accounts cannot import a separate order reference or its payment')
