"""Exercise invoice preparation, checked recipients, approval, periods and local receipts over HTTP."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta
from hashlib import sha256
from subprocess import DEVNULL, run
from tempfile import NamedTemporaryFile
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4
from xml.etree import ElementTree
from zoneinfo import ZoneInfo

from tenancy_smoke import client


def verify_billing(base, accounts, sql, require, *, interrupted=True, capture=None):
    call = client(base, accounts)
    today = datetime.now(ZoneInfo('Europe/Berlin')).date()
    current_month = today.replace(day=1)
    first = (current_month - timedelta(days=1)).replace(day=1)
    address = {'kind': 'billing', 'street': 'Dockstraße 7', 'city': 'Kiel', 'postalCode': '24103', 'country': 'DE'}

    def uid():
        return str(uuid4())

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def download(path, item, media):
        auth = (accounts / 'a').read_text().strip()
        request = Request(base + '/api/v1/tenants' + path, headers={'Authorization': 'Bearer ' + auth})
        with build_opener(ProxyHandler({})).open(request, timeout=10) as response:
            data = response.read()
            require(response.status == 200 and response.headers.get_content_type() == media and
                    response.headers.get('Cache-Control') == 'private, no-store' and
                    response.headers.get('X-Content-Type-Options') == 'nosniff' and
                    response.headers.get('Content-Security-Policy') == "sandbox; default-src 'none'" and
                    item['document']['number'] in response.headers['Content-Disposition'] and
                    sha256(data).hexdigest().upper() == item['digest'], 'Download matches the immutable invoice')
            return data

    actor, peer = (call(name)['userId'] for name in ('a', 'b'))
    root = '/' + post('', {'name': 'Abrechnung am Hafen', 'requestId': uid()}, 201)['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    directory = root + '/organization/companies'
    company = post(directory, {'revision': 2, 'name': 'Dockbau GmbH', 'legalForm': 'GmbH', 'seat': 'Kiel'})['selected']['id']
    area = root + '/billing'
    invoices = area + '/companies/' + company
    files = invoices + '/files'
    buyers = root + '/crm/customers'
    call('b', area, expected=403)
    call('a', area + '/companies/' + uid(), expected=403)
    require(call('a', root + '/workspace')['invoices'] and not call('b', root + '/workspace')['invoices'],
            'The menu shows the billing workspace only with the required permissions')
    permissions = ['crm.customers.read', 'crm.addresses.read', 'projects.orders.read', 'projects.contracts.read',
                   'billing.invoices.read', 'billing.invoices.approve']
    call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
         'revision': 0, 'roleIds': [], 'allow': permissions, 'deny': []})
    call('b', invoices, expected=403)
    call('a', directory + '/' + company + '/members/' + peer, method='PUT', body={'revision': 3})
    rights = call('b', area)['rights']
    require(rights['approve'] and not rights['issue'] and not rights['dispatch'] and not rights['edit'],
            'Reviewer has neither editing nor issuance nor delivery capabilities')
    profile = {'revision': 0, 'effective': first.isoformat(), 'version': 'Satz A', 'street': 'Kai 19',
               'postalCode': '24103', 'city': 'Kiel', 'vatId': 'DE123456789', 'contact': 'Jule Muster',
               'phone': '+49 431 000000', 'email': 'rechnung@example.invalid', 'iban': 'DE79000000001234567890',
               'taxBasisPoints': 700, 'paymentDays': 10, 'approvalRequired': True, 'autoDispatch': True,
               'confirmed': True, 'evidence': 'Testvorgabe A'}
    rules = invoices + '/rules'
    post(rules, profile, 403, 'b')
    for delta in ({'iban': 'DE78000000001234567890'}, {'vatId': ''}, {'confirmed': False}, {'taxBasisPoints': 0}):
        post(rules, profile | delta, 400)
    post(rules, profile)
    post(rules, profile, 409)
    profile = profile | {'revision': 1, 'effective': current_month.isoformat(), 'version': 'Satz B',
                         'taxBasisPoints': 1900, 'paymentDays': 14}
    post(rules, profile)

    def create_customer(number, kind='business'):
        return post(buyers, {'requestId': uid(), 'customer': {
            'number': number, 'kind': kind, 'name': 'Muster ' + number}}, 201)['customer']['id']

    def order(customer, label, positions):
        prefix = root + '/projects/customers/' + customer + '/orders'
        entry = post(prefix, {'companyId': company, 'title': label, 'requestId': uid()})
        path = prefix + '/' + entry['id'] + '/contract'
        lines = positions or [{'name': 'Armatur & Anschluss', 'quantity': '3', 'unit': 'Stk', 'net': '1201.65'},
                 {'name': 'Rohr', 'quantity': '0.125', 'unit': 'm', 'net': '6.35'}]
        version = post(path, {'revision': 0, 'base': {'reference': 'Vertrag ' + label, 'delivery': first.isoformat(),
                                                   'confirmed': True, 'lines': lines}})['versions'][0]
        return entry, version

    def prepare(kind, *, plan=False, linked=False, manual=False, code=None, progress=None,
                rule=None, tax=None, positions=None):
        label = code or ('Plan' if plan else 'Manuell' if manual else kind.upper())
        customer = create_customer(label, 'private' if kind == 'b2c' else 'business')
        recipient = create_customer('Zentrale') if linked else customer
        endpoint = invoices + '/customers/' + customer
        target = endpoint + '/recipient'
        if linked:
            call('a', buyers + '/' + customer + '/addresses/selection', method='PUT',
                 body={'revision': 1, 'addresses': [], 'parties': [{'role': 'recipient', 'partyId': recipient}]})
        call('a', target, expected=400)
        path = buyers + '/' + recipient + '/addresses'
        dest = post(path, {'revision': 1, 'address': address})['addresses'][0]['id']
        call('a', path + '/selection', method='PUT', body={'revision': 2, 'parties': [],
             'addresses': [{'kind': 'billing', 'addressId': dest}]})
        entry, version = order(customer, label, positions)
        load = endpoint + '/orders/' + entry['id']
        source = call('a', load)
        party = source['recipient']['party']
        require(party['recipientId'] == recipient and party['addressId'] == dest and not source['recipient']['current'] and
                source['order']['contractId'] == version['id'], 'Contract and selected CRM billing party determine the draft')
        reference = '04011000-1234512345-06' if kind == 'b2g' else 'ABT-42'
        route = {key: party[key] for key in ('recipientId', 'customerRevision', 'recipientRevision', 'addressId')}
        route.update(revision=0, kind=kind, email=label.lower() + '@example.invalid', buyerReference=reference,
                     vendorNumber='LIE-17', evidence='Abgleich beim Testkunden', confirmed=True)
        post(target, route, 403, 'b')
        post(target, route | {'confirmed': False}, 400)
        post(target, route | {'addressId': uid()}, 409)
        post(target, route | {'kind': 'b2b' if kind == 'b2c' else 'b2c'}, 400)
        if kind == 'b2g':
            post(target, route | {'buyerReference': None}, 400)
            post(target, route | {'buyerReference': '04011000-1234512345-07'}, 400)
        draft = {'customerId': customer, 'orderId': entry['id'], 'contractId': version['id'], 'recipientRevision': 1,
                 'serviceDate': (first if plan else today).isoformat(), 'ruleRevision': 1 if plan else 3 if manual else 2,
                 'subject': 'Arbeiten ' + label, 'orderReference': 'BEST-41', 'note': 'Werft <Nord>', 'propertyService': kind == 'b2c',
                 'months': 1 if plan else 0, 'until': current_month.isoformat() if plan else None}
        if rule is not None:
            draft['ruleRevision'] = rule
        if tax is not None:
            draft['tax'] = tax
        if progress:
            draft['progress'] = progress
        request = {'requestId': uid(), 'draft': draft}
        post(files, request, 409)
        verified = post(target, route)
        require(verified['verifiedBy'] == actor and call('a', load)['recipient']['current'],
                'Recipient verification is explicit and bound to the exact CRM snapshot')
        post(files, request, 403, 'b')
        post(files, request | {'draft': draft | {'contractId': uid()}}, 409)
        post(files, request | {'draft': draft | {'customerId': uid()}}, 404)
        post(files, request | {'draft': draft | {'recipientRevision': 0}}, 409)
        post(files, request | {'draft': draft | {'net': '1.00'}}, 400)
        file = post(files, request)
        require(file == post(files, request) and call('a', load)['fileId'] == file['id'],
                'Repeated preparation and order lookup return the identical draft')
        post(files, request | {'draft': draft | {'subject': 'Neu'}}, 409)
        post(files, request | {'requestId': uid()}, 409)
        return file, draft, path, dest

    def command(file, action, expected=200, account='a', **values):
        return post(files + '/' + file['id'], {'revision': file['revision'], 'digest': file['digest'], 'action': action,
                    'confirmed': True, 'reason': 'Prüfung ' + action} | values, expected, account)

    def approve(file):
        submitted = command(file, 'submit')
        command(submitted, 'approve', 403)
        approved = command(submitted, 'approve', account='b')
        require(approved['approval']['actorId'] == peer and approved['approval']['revision'] == submitted['revision'] and
                approved['approval']['digest'] == submitted['digest'], 'An independent reviewer signs the submitted revision')
        command(approved, 'issue', 403, 'b')
        return approved

    def deliver(item, name):
        record = item['document']
        url = invoices + '/invoices/' + record['id']
        dispatch = {'confirmed': True, 'digest': item['digest']}
        post(url + '/dispatch', dispatch, 403, 'b')
        post(url + '/dispatch', dispatch | {'digest': '0' * 64}, 409)
        if interrupted:
            require(item['receipt'] is None and item['attempts'][-1]['status'] == 'unavailable',
                    'Simulated outage before delivery preserves a recoverable, unconfirmed invoice')
            call('a', url + '/receipt', expected=404)
            item = post(url + '/dispatch', dispatch)
            require(item['attempts'][-1]['status'] == 'receipt_pending' and item['receipt'] is not None,
                    'Lost acknowledgement leaves one durable copy in the test mailbox')
        receipt = item['receipt']
        with ThreadPoolExecutor(max_workers=2) as pool:
            result = list(pool.map(lambda _: post(url + '/dispatch', dispatch), range(2)))
        require(result[0] == result[1] == post(url + '/dispatch', dispatch) and
                result[0]['receipt'] == receipt and result[0]['attempts'][-1]['status'] == 'received' and
                len(result[0]['attempts']) == (3 if interrupted else 1) and
                all(set(a) == {'attempt', 'actorId', 'occurredAt', 'status'} for a in result[0]['attempts']),
                'Concurrent retries recover the same receipt and record no customer or invoice data in attempts')
        route = record['terms']['route']
        destination = route['buyerReference'] if route['kind'] == 'b2g' else route['email']
        require(receipt['destination'] == destination and receipt['channel'] == route['channel'],
                'Test receipt contains exactly the verified destination and channel')
        media = 'application/pdf' if item['format'] == 'pdf' else 'application/xml'
        data = download(url + '/original', item, media)
        require(data == download(url + '/receipt', item, media), 'Received bytes match the unchanged original')
        if capture:
            capture(name, data)
        return data

    file, draft, path, dest = prepare('b2b', linked=True)
    command(file, 'issue', 409)
    post(invoices + '/invoices/' + file['id'] + '/dispatch', {'confirmed': True, 'digest': file['digest']}, 404)
    rejected = command(command(file, 'submit'), 'reject', account='b')
    command(rejected, 'issue', 409)
    original = approve(command(rejected, 'edit', draft=draft))
    edited = command(original, 'edit', draft=draft | {'subject': 'Abrechnung Halle Nord'})
    require(not edited['approval'] and edited['digest'] != original['digest'], 'Edit invalidates the previous decision')
    command(original, 'issue', 409)
    command(edited, 'issue', 409)
    approved = approve(edited)
    with ThreadPoolExecutor(max_workers=2) as pool:
        a, b = list(pool.map(lambda _: command(approved, 'issue'), range(2)))
    final = command(approved, 'issue')
    item = final['invoices'][0]
    record = item['document']
    require(len(final['invoices']) == 1 and a['invoices'][0]['digest'] == b['invoices'][0]['digest'] == item['digest'] and
            final['status'] == 'issued' and record['number'].endswith('-000001') and
            record['terms']['totals'] == {'net': '1208.00', 'tax': '229.52', 'gross': '1437.52',
                                          'payable': '1437.52', 'rate': '19'} and
            record['approval'] == approved['approval'] and record['issuedBy'] == actor and
            record['dueOn'] == (today + timedelta(days=14)).isoformat(), 'One authorized original and exact amounts on replay')
    command(final, 'edit', 409, draft=draft)
    xml = deliver(item, 'betrieb.xml')
    tree = ElementTree.fromstring(xml)
    require(tree.findtext('{*}ID') == record['number'] and tree.findtext('{*}BuyerReference') == 'ABT-42' and
            tree.findtext('.//{*}AccountingCustomerParty//{*}RegistrationName') == 'Muster Zentrale' and
            tree.findtext('.//{*}AccountingSupplierParty//{*}CompanyID') == 'DE123456789' and
            tree.findtext('.//{*}PayableAmount') == '1437.52' and tree.findtext('.//{*}TaxAmount') == '229.52' and
            [e.text for e in tree.findall('.//{*}BaseQuantity')] == ['3', '0.125'] and
            tree.findtext('.//{*}ActualDeliveryDate') == today.isoformat() and
            tree.findtext('.//{*}Item/{*}Name') == 'Armatur & Anschluss',
            'B2B UBL contains the linked recipient, invoice ID, amounts, service date and exact price base')
    public, *_ = prepare('b2g')
    authority = command(approve(public), 'issue')['invoices'][0]
    bund = ElementTree.fromstring(deliver(authority, 'bund.xml'))
    require(bund.findtext('{*}BuyerReference') == '04011000-1234512345-06' and
            bund.findtext('.//{*}OrderReference/{*}ID') == 'BEST-41' and
            bund.findtext('.//{*}AccountingSupplierParty//{*}PartyIdentification/{*}ID') == 'LIE-17',
            'Public recipient uses the checked routing ID, purchase order and supplier reference')
    private, *_ = prepare('b2c')
    personal = command(approve(private), 'issue')['invoices'][0]
    pdf = deliver(personal, 'privat.pdf')
    with NamedTemporaryFile() as document:
        document.write(pdf)
        document.flush()
        run(['qpdf', '--check', document.name], check=True, timeout=15, stdout=DEVNULL)
    text = run(['pdftotext', '-layout', '-', '-'], input=pdf, capture_output=True, check=True, timeout=15).stdout.decode()
    require(all(word in text for word in ('Muster B2C', 'Dockbau GmbH', 'DE123456789', '1.437,52', '229,52',
            'zwei Jahre', '19 %', 'Armatur & Anschluss', 'Dockstraße 7', personal['document']['number'])),
            'Consumer PDF prints address, tax, gross amount, line items and retention information')

    plan, *_ = prepare('b2b', plan=True)
    active = command(approve(plan), 'issue')
    paused = command(active, 'pause')
    trigger = files + '/' + plan['id'] + '/run'

    def process(state, expected=200, account='a'):
        return post(trigger, {'revision': state['revision'], 'digest': state['digest'], 'confirmed': True},
                    expected, account)

    process(active, 409)
    process(paused, 409)
    require(not call('a', files + '/' + plan['id'])['invoices'], 'No invoices issued for a paused plan')
    active = command(paused, 'resume')
    process(active, 403, 'b')
    with ThreadPoolExecutor(max_workers=2) as pool:
        list(pool.map(lambda _: process(active), range(2)))
    settled = process(active)
    cycles = sorted(settled['invoices'], key=lambda x: x['document']['sequence'])
    require(len(cycles) == 2 and settled['nextDate'] is None and
            [entry['document']['terms']['serviceDate'] for entry in cycles] == [first.isoformat(), current_month.isoformat()] and
            [entry['document']['terms']['rule']['version'] for entry in cycles] == ['Satz A', 'Satz B'] and
            [entry['document']['terms']['totals']['gross'] for entry in cycles] == ['1292.56', '1437.52'],
            'Two scheduled dates use their own rule and rate exactly once, including after a retry')
    for index, cycle in enumerate(cycles):
        deliver(cycle, f'plan-{index + 1}.xml')

    post(rules, profile | {'revision': 2, 'autoDispatch': False, 'approvalRequired': False})
    manual, _, path, dest = prepare('b2b', linked=False, manual=True)
    note = command(manual, 'issue')['invoices'][0]
    require(not note['attempts'] and note['receipt'] is None, 'Manual rule produces no unsolicited test delivery')
    call('a', path + '/' + dest, method='PUT', body={'revision': 3, 'address': address | {'street': 'Änderung 10'}})
    changed = post(invoices + '/invoices/' + note['document']['id'] + '/dispatch',
                   {'confirmed': True, 'digest': note['digest']})
    require(not changed['receipt'] and changed['attempts'][0]['status'] == 'route_changed',
            'A changed customer address blocks delivery even after the original has been issued')
    summary = call('a', invoices)
    require(summary['lastSequence'] == 6 and len(summary['items']) == 5 and
            sql(f"SELECT count(*) FROM billing.test_envelope WHERE tenant_id = '{root[1:]}'").stdout.strip() == '5',
            'One numbering series, six immutable invoices, five delivery receipts and no duplicate')
    foreign = '/' + post('', {'requestId': uid(), 'name': 'Andere Abrechnung'}, 201)['id']
    call('a', foreign + '/billing/companies/' + company + '/files/' + file['id'], expected=403)
    other = post(foreign + '/organization/companies', {'revision': 1, 'name': 'Muster Mischsatz',
                 'legalForm': 'GmbH', 'seat': 'Kiel'})['selected']['id']
    foreign_area = foreign + '/billing/companies/' + other
    call('a', foreign_area + '/files/' + file['id'], expected=404)
    call('a', foreign_area + '/invoices/' + record['id'] + '/original', expected=404)
    call('a', foreign_area + '/customers/' + draft['customerId'] + '/orders/' + draft['orderId'], expected=404)
    require(call('a', foreign_area)['lastSequence'] == 0, 'Unrelated tenant cannot access invoice, order or numbering')
    call('a', invoices + '/files/' + uid(), expected=404)

    from progress_smoke import verify_progress
    verify_progress(invoices, foreign_area, prepare, command, approve, post, download, require, today, capture)
    def edit_without_tax_rights():
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': 1, 'roleIds': [], 'allow': permissions + ['billing.rules.manage', 'billing.invoices.edit'],
             'deny': []})
        return call('b', area)['rights']

    from tax_smoke import verify_tax
    mixed = verify_tax(invoices, profile, prepare, command, post, call, download, require, today, actor,
                       edit_without_tax_rights, capture)

    def grant(revision, extra):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': revision, 'roleIds': [], 'allow': permissions + extra, 'deny': []})

    from electronic_smoke import verify_electronic
    template = verify_electronic(invoices, foreign_area, mixed, authority, personal, pdf, call, post, download, require,
                                 actor, grant, capture)

    from correction_smoke import verify_corrections
    verify_corrections(invoices, foreign_area, profile, prepare, command, approve, post, call, download, require,
                       today, actor, settled, final, capture)

    from payment_smoke import verify_payments
    verify_payments(invoices, foreign_area, prepare, command, approve, post, call, download, require,
                    today, actor, address, final, capture)
    return template
