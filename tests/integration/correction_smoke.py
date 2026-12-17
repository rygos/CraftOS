"""Exercise the immutable chain from original through cancellation to replacement over HTTP."""
from concurrent.futures import ThreadPoolExecutor
from subprocess import run
from xml.etree import ElementTree


def verify_corrections(invoices, foreign, profile, prepare, command, approve, post, call, download, require,
                       today, actor, settled, previous, capture):
    day = today.isoformat()
    policy = {'source': 'Steuervorgabe R7', 'regime': 'regular', 'through': day,
              'requireOrderReference': True, 'replacesRevision': 6}
    post(invoices + '/rules', profile | {'revision': 6, 'effective': day, 'version': 'Satz R7', 'policy': policy,
                                        'approvalRequired': True, 'autoDispatch': False})
    files = invoices + '/files/'
    copies = invoices + '/invoices/'
    reason = 'Korrekturbeleg-431 intern'
    draft, basis, *_ = prepare('b2b', code='Hafenbau', rule=7)
    issued = command(approve(draft), 'issue')

    def request(file, action, amounts=None):
        item = file['invoices'][0]
        body = {'revision': file['revision'], 'digest': file['digest'], 'invoiceId': item['document']['id'],
                'invoiceDigest': item['digest'], 'action': action, 'reason': reason, 'confirmed': True}
        if amounts is not None:
            body['netAmounts'] = amounts
        return body

    def change(file, action, amounts=None, expected=200):
        return post(files + file['id'] + '/correction', request(file, action, amounts), expected)

    def save(file, name):
        item = file['invoices'][0]
        raw = download(copies + item['document']['id'] + '/original', item,
                       'application/xml' if name.endswith('.xml') else 'application/pdf')
        if capture:
            capture(name, raw)
        return raw

    def reference(data, code, target, refs, total):
        tree = ElementTree.fromstring(data)
        kind = 'CreditNote' if code == '381' else 'Invoice'
        require(tree.tag.endswith('}' + kind) and tree.findtext('{*}' + kind + 'TypeCode') == code and
                tree.findtext('{*}ID') == target['number'] and tree.findtext('.//{*}PayableAmount') == total and
                [(r.findtext('{*}ID'), r.findtext('{*}IssueDate')) for r in
                 tree.findall('{*}BillingReference/{*}InvoiceDocumentReference')] ==
                [(r['number'], r['issuedOn']) for r in refs] and reason.encode() not in data,
                'UBL ' + code + ' contains its own number and exact reference dates without the internal reason')
        return tree

    original = issued['invoices'][0]
    source = original['document']
    raw = save(issued, 'ursprung.xml')
    path = files + issued['id']
    url = path + '/correction'
    cancel = request(issued, 'cancel')
    command(issued, 'edit', 409, draft=basis)
    post(url, cancel, 403, 'b')
    post(foreign + '/files/' + issued['id'] + '/correction', cancel, 404)
    for invalid in ({'reason': '  '}, {'confirmed': False}, {'netAmounts': ['9']}, {'action': 'overwrite'},
                    {'invoiceNumber': 'RE-1'}, {'actorId': actor}):
        post(url, cancel | invalid, 400)
    for stale in ({'digest': '0' * 64}, {'revision': 1}, {'invoiceDigest': '0' * 64},
                  {'invoiceId': previous['invoices'][0]['document']['id']}):
        post(url, cancel | stale, 409)
    change(issued, 'replace', ['1100', '6.35'], 409)
    change(settled, 'cancel', expected=409)
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda _: post(url, cancel, None), range(2)))
    pending = call('a', path)
    require(sorted(results) == [200, 409] and pending['status'] == 'draft' and
            pending['corrections']['gross'] == '1437.52' and pending['invoices'] == [original] and
            pending['history'][-1]['actorId'] == actor and pending['history'][-1]['reason'] == reason and
            pending['terms']['correction']['source']['digest'] == original['digest'],
            'Exactly one draft on a concurrent reversal, with immutable references, audit and unchanged claim')
    command(pending, 'edit', 409, draft=basis)
    command(pending, 'issue', 409)
    rejected = command(command(pending, 'submit'), 'reject', account='b')
    back = change(rejected, 'withdraw')
    require(back['status'] == 'issued' and back['invoices'] == [original] and back['terms'] == source['terms'] and
            back['history'][-1]['action'] == 'withdraw', 'Withdrawal restores the issued version without a new number')
    reviewed = approve(change(back, 'cancel'))
    with ThreadPoolExecutor(max_workers=2) as pool:
        list(pool.map(lambda _: command(reviewed, 'issue'), range(2)))
    cancelled = command(reviewed, 'issue')
    credit = cancelled['invoices'][0]['document']
    require(cancelled['status'] == 'cancelled' and len(cancelled['invoices']) == 2 and
            cancelled['corrections']['activeId'] is None and cancelled['corrections']['gross'] == '0.00' and
            cancelled['corrections']['entries'][-1]['tax'] == '-229.52' and credit['number'] != source['number'] and
            credit['approval'] == reviewed['approval'] and credit['approval'] != source['approval'],
            'A reviewed full cancellation reverses the tax and claim once even when issuance is retried')
    post(url, cancel, 409)
    change(cancelled, 'cancel', expected=409)
    change(cancelled, 'withdraw', expected=409)
    command(cancelled, 'edit', 409, draft=basis)
    post(copies + source['id'] + '/dispatch', {'confirmed': True, 'digest': original['digest']}, 409)
    post(copies + source['id'] + '/formats', {'confirmed': True, 'profile': 'zugferd-2.5.2-en16931',
                                               'digest': original['digest']}, 409)
    post(copies + credit['id'] + '/formats', {'confirmed': True, 'profile': 'zugferd-2.5.2-en16931',
                                               'digest': cancelled['invoices'][0]['digest']}, 400)
    tree = reference(save(cancelled, 'storno.xml'), '381', credit, [source], '1437.52')
    require([e.text for e in tree.findall('.//{*}CreditedQuantity')] == ['3', '0.125'] and
            not tree.findall('.//{*}InvoiceLine'), 'Positive quantities belong to the reversing CreditNote')
    for amounts in (['1.00'], ['1201.65', '6.35'], ['0', '1'], ['-1', '1'], ['1.234', '2'], ['1e3', '1']):
        change(cancelled, 'replace', amounts, 400)
    replacement = change(cancelled, 'replace', ['1093.65', '6.35'])
    require(replacement['terms']['order'] == source['terms']['order'] and
            replacement['terms']['totals']['gross'] == '1309.00' and replacement['corrections']['gross'] == '0.00',
            'Changed line amounts do not rewrite the order or post the new claim before issuance')
    command(replacement, 'issue', 409)
    final = command(approve(replacement), 'issue')
    new = final['invoices'][0]['document']
    data = reference(save(final, 'korrektur.xml'), '384', new, [source, credit], '1309.00')
    require([e.text for e in data.findall('{*}InvoiceLine/{*}LineExtensionAmount')] == ['1093.65', '6.35'] and
            [e['runningGross'] for e in final['corrections']['entries']] == ['1437.52', '0.00', '1309.00'] and
            final['corrections']['activeId'] == new['id'] and final['corrections']['net'] == '1100.00' and
            final['corrections']['tax'] == '209.00' and final['invoices'][-1] == original and
            original['digest'] == new['terms']['correction']['source']['digest'] and
            raw == download(copies + source['id'] + '/original', original, 'application/xml') and
            call('b', path)['corrections'] == final['corrections'],
            'The reviewed replacement claims EUR 1309 while the original is byte-identical and the chain is readable')
    post(url, request(cancelled, 'replace', ['1093.65', '6.35']), 409)
    command(final, 'edit', 409, draft=basis)
    post(url, request(final, 'cancel') | {'invoiceId': source['id'], 'invoiceDigest': original['digest']}, 409)
    further = command(approve(change(final, 'cancel')), 'issue')
    require(further['corrections']['gross'] == '0.00' and
            further['invoices'][0]['document']['terms']['correction']['source']['id'] == new['id'],
            'A later reversal references only the last replacement, leaving every older link intact')

    # An obsolete date rule must not prevent reversing a historic invoice or justify re-issuing stale terms.
    old = command(approve(change(previous, 'cancel')), 'issue')
    command(change(old, 'replace', ['1000', '6.35']), 'submit', 409)
    private, *_ = prepare('b2c', code='Stornotest', rule=7)
    personal = command(approve(private), 'issue')
    reversed_pdf = command(approve(change(personal, 'cancel')), 'issue')
    adjusted_pdf = command(approve(change(reversed_pdf, 'replace', ['1093.65', '6.35'])), 'issue')
    for file, name, title, amount in ((reversed_pdf, 'storno.pdf', 'Stornorechnung', '-1.437,52'),
                                      (adjusted_pdf, 'korrektur.pdf', 'Korrekturrechnung', '1.309,00')):
        content = save(file, name)
        text = run(['pdftotext', '-layout', '-', '-'], input=content, capture_output=True, check=True, timeout=15).stdout.decode()
        require(all(v in text for v in (title, amount, personal['invoices'][0]['document']['number'],
                file['invoices'][0]['document']['number'])) and reason not in text and
                (('Zahlbar bis' not in text and 'IBAN' not in text and '-229,52' in text) if file is reversed_pdf else
                 reversed_pdf['invoices'][0]['document']['number'] in text), 'Signed amounts and references in ' + name)
