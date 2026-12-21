"""Exercise electronic originals, import diagnostics and the purchase handoff using only synthetic ledger entries."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from pathlib import Path
from subprocess import DEVNULL, run
from tempfile import TemporaryDirectory
from xml.etree import ElementTree

from document_scanner import MARKER


def verify_electronic(invoices, receiving, mixed, authority, personal, pdf, call, post, download, require,
                      actor, grant, capture):
    item = mixed['invoices'][0]
    doc = item['document']
    url = invoices + '/invoices/' + doc['id']
    data = download(url + '/original', item, 'application/xml')
    profile = 'zugferd-2.5.2-en16931'
    request = {'digest': item['digest'], 'profile': profile, 'confirmed': True}
    call('a', url + '/zugferd', expected=404)
    post(url + '/formats', request, 403, 'b')
    post(url + '/formats', request | {'digest': '0' * 64}, 409)
    for change in ({'profile': 'zugferd-unsupported'}, {'confirmed': False}, {'number': 'Umschreiben'}):
        post(url + '/formats', request | change, 400)
    for other in (authority, personal):
        post(invoices + '/invoices/' + other['document']['id'] + '/formats',
             request | {'digest': other['digest']}, 400)
    before = call('a', invoices)['lastSequence']
    with ThreadPoolExecutor(max_workers=2) as pool:
        a, b = pool.map(lambda _: post(url + '/formats', request), range(2))
    state = call('a', invoices + '/files/' + mixed['id'])
    require(a == b == post(url + '/formats', request) == state['invoices'][0]['hybrid'] and a['profile'] == profile and a['generatedBy'] == actor and
            state['invoices'][0]['document'] == doc and call('a', invoices)['lastSequence'] == before and
            data == download(url + '/original', item, 'application/xml'),
            'Concurrent hybrid requests leave one copy, the same numbered invoice and unchanged UBL bytes')
    hybrid = download(url + '/zugferd', item | {'digest': a['digest']}, 'application/pdf')
    call('a', receiving + '/invoices/' + doc['id'] + '/zugferd', expected=404)

    def unpack(content):
        with TemporaryDirectory() as folder:
            source = Path(folder) / 'hybrid.pdf'
            source.write_bytes(content)
            run(['qpdf', '--check', source], check=True, timeout=15, stdout=DEVNULL)
            target = Path(folder) / 'check.xml'
            run(['pdfdetach', '-savefile', 'factur-x.xml', '-o', target, source], check=True, timeout=15)
            return target.read_bytes()

    xml = unpack(hybrid)
    tree = ElementTree.fromstring(xml)
    visible = run(['pdftotext', '-layout', '-', '-'], input=hybrid, check=True, timeout=15, capture_output=True).stdout.decode()
    require(sha256(xml).hexdigest().upper() == a['xmlDigest'] and
            tree.findtext('{*}ExchangedDocument/{*}ID') == doc['number'] and
            tree.findtext('.//{*}GrandTotalAmount') == tree.findtext('.//{*}DuePayableAmount') == '173.21' and
            [n.text for n in tree.findall('.//{*}CalculatedAmount')] == ['3.51', '19.10'] and
            all(word in visible for word in ('Muster Mischsatz', doc['number'], '173,21', 'Fachbuch Bauphysik',
                                             '50,10', '100,50', '3,51', '19,10', 'BEST-41', 'factur-x.xml')) and
            all(hidden not in xml.decode() and hidden not in visible for hidden in
                (actor, doc['id'], doc['terms']['tax']['selection']['reason'], doc['terms']['rule']['evidence'])),
            'PDF text, extracted CII, both VAT groups and application amounts agree without internal reasons or IDs')
    if capture:
        capture('zugferd.pdf', hybrid)
        capture('zugferd-cii.xml', xml)
        for file in call('a', invoices)['items']:
            for record in call('a', invoices + '/files/' + file['id'])['invoices']:
                if record['document']['terms']['route']['kind'] != 'b2b' or record['document']['id'] == doc['id']:
                    continue
                route = invoices + '/invoices/' + record['document']['id']
                label = 'hybrid-' + str(record['document']['sequence'])
                result = post(route + '/formats', request | {'digest': record['digest']})
                alternate = download(route + '/zugferd', record | {'digest': result['digest']}, 'application/pdf')
                capture(label + '.pdf', alternate)
                capture(label + '-cii.xml', unpack(alternate))

    def message(content, kind='ubl'):
        return {'format': kind, 'original': b64encode(content).decode(), 'confirmed': True}

    def archive(prefix, content, media, detail):
        item = {'document': {'number': detail['id'].replace('-', '')}, 'digest': detail['digest']}
        require(download(prefix + '/' + detail['id'] + '/original', item, media) == content,
                'Authorized download returns a byte-identical archived ' + detail['format'])

    local = invoices + '/incoming'
    inbox = receiving + '/incoming'
    post(local, message(MARKER), 400)
    post(local, message(data) | {'confirmed': False}, 400)
    post(local, message(data, 'other'), 400)
    post(local, message(data, 'zugferd'), 400)
    post(local, message(hybrid), 400)
    post(local, message(data), 403, 'b')
    call('b', local, expected=403)
    call('b', invoices + '/purchases', expected=403)
    require(not call('a', local)['items'], 'Refused formats, scanner findings and unauthorized imports leave no archive')
    received = post(inbox, message(hybrid, 'zugferd'))
    check = received['inspection']
    bill = check['invoice']
    require(check['status'] == 'checked' and check['profile'] == profile and received['digest'] == a['digest'] and
            received['xmlDigest'] == a['xmlDigest'] and received['size'] == len(hybrid) and
            bill['number'] == doc['number'] and bill['buyer']['name'] == 'Muster Mischsatz' and
            bill['seller']['name'] == 'Dockbau GmbH' and bill['orderReference'] == 'BEST-41' and
            bill['payable'] == '173.21' and bill['lines'][1]['name'] == 'Wartung am Prüfstand' and
            [g['tax'] for g in bill['groups']] == ['3.51', '19.10'] and received == call('a', inbox + '/' + received['id']),
            'Incoming Factur-X is displayed as checked fields and related to an immutable report and original')
    archive(inbox, hybrid, 'application/pdf', received)
    call('a', local + '/' + received['id'], expected=404)
    call('a', local + '/' + received['id'] + '/original', expected=404)
    duplicate = post(inbox, message(data))
    require(duplicate['inspection']['reason'] == 'duplicate' and len(call('a', inbox)['items']) == 2,
            'Another format of the same supplier invoice is held back even with a different digest')
    transfer = {'digest': duplicate['digest'], 'orderReference': 'BEST-41', 'confirmed': True}
    post(inbox + '/' + duplicate['id'] + '/transfer', transfer, 409)

    def invalid(content, reason, kind='ubl'):
        detail = post(local, message(content, kind))
        report = detail['inspection']
        require(report['status'] == 'rejected' and report['reason'] == reason and report['invoice'] is None,
                'No invoice projection or handoff for a rejected original with reason ' + reason)
        post(local + '/' + detail['id'] + '/transfer', transfer | {'digest': detail['digest']}, 409)
        return detail

    invalid(data, 'receiver')
    invalid(pdf, 'container', 'zugferd')
    invalid(data.replace(b'xrechnung_3.0', b'xrechnung_9.0'), 'profile')
    invalid(data.replace(b'173.21', b'174.21'), 'amount')
    invalid(data.replace(b'ABT-42', b''), 'required')
    malformed = b'<Invoice><Unvollstaendig>'
    archive(local, malformed, 'application/octet-stream', invalid(malformed, 'syntax'))
    require(not call('a', invoices + '/purchases')['items'], 'Rejected files produce no purchase references')

    other_data = data.replace(b'Dockbau GmbH', b'Kieler Haustechnik GmbH').replace(b'Muster Mischsatz', b'Dockbau GmbH')
    with ThreadPoolExecutor(max_workers=2) as pool:
        first, again = pool.map(lambda _: post(local, message(other_data)), range(2))
    report = first['inspection']
    require(first == again and report['profile'] == 'xrechnung-3.0.2-ubl' and report['status'] == 'checked' and
            report['invoice']['gross'] == '173.21' and report['invoice']['paymentReference'] == doc['number'] and
            first['xmlDigest'] == first['digest'], 'Repeated UBL uploads archive one original with its diagnostic')
    archive(local, other_data, 'application/xml', first)
    path = local + '/' + first['id']
    call('b', path, expected=403)
    grant(2, ['billing.incoming.read'])
    require(call('b', path) == first, 'An assigned reader sees the report independently of the archive permission')
    call('b', path + '/original', expected=403)
    transfer['digest'] = first['digest']
    post(path + '/transfer', transfer, 403, 'b')
    post(path + '/transfer', transfer | {'confirmed': False}, 400)
    post(path + '/transfer', transfer | {'orderReference': 'BEST-42'}, 409)
    post(path + '/transfer', transfer | {'digest': 'A' * 64}, 409)
    with ThreadPoolExecutor(max_workers=2) as pool:
        one, two = pool.map(lambda _: post(path + '/transfer', transfer), range(2))
    grant(3, ['billing.purchases.read'])
    queue = call('b', invoices + '/purchases')['items']
    call('b', path, expected=403)
    require(one == two == call('a', path)['transfer'] and queue == [one] and
            one['digest'] == first['digest'] and one['orderReference'] == 'BEST-41' and one['gross'] == '173.21' and
            'iban' not in one and 'original' not in one and 'invoice' not in one and
            not call('a', receiving + '/purchases')['items'] and
            sum(1 for row in call('a', local)['items'] if row['transferred']) == 1,
            'One minimal purchase reference, with a separate read permission, identifies the checked original')
    return data
