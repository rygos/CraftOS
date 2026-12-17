"""Exercise dated billing policies and compare synthetic tax cases to fixed, independently computed totals."""
from datetime import timedelta
from subprocess import run
from xml.etree import ElementTree


def verify_tax(invoices, profile, prepare, command, post, call, download, require, today, actor,
               edit_without_tax_rights, capture):
    day = today.isoformat()
    tomorrow = (today + timedelta(days=1)).isoformat()
    afterward = (today + timedelta(days=2)).isoformat()
    rules = invoices + '/rules'
    window = {'source': 'Steuerliste-A40', 'regime': 'regular', 'through': day, 'requireOrderReference': True}
    config = profile | {'revision': 3, 'version': 'Inland R4', 'effective': day, 'policy': window,
                        'approvalRequired': False, 'autoDispatch': False}
    before, _, *_ = prepare('b2b', code='Vorwechsel', manual=True)
    for change in ({'source': ' '}, {'regime': 'small'}, {'through': (today - timedelta(days=1)).isoformat()}):
        post(rules, config | {'policy': window | change}, 400)
    post(rules, config, 403, 'b')
    rule = post(rules, config)
    require(rule['verifiedBy'] == actor and rule['revision'] == 4 and rule['policy']['source'] == window['source'],
            'A dated policy carries the company revision, owner, validity and internal source')
    command(before, 'issue', 409)

    def tax(mode, rates, costs=(), **evidence):
        return {'mode': mode, 'confirmed': True, 'reason': 'Prüfgrund-4321',
                'lines': [{'position': i + 1, 'basisPoints': rate, 'cost': costs[i] if costs else 'other'}
                          for i, rate in enumerate(rates)]} | evidence

    def line(name, net):
        return {'name': name, 'quantity': '1', 'unit': 'Pauschale', 'net': net}

    def original(file, name):
        item = file['invoices'][0]
        path = invoices + '/invoices/' + item['document']['id'] + '/original'
        data = download(path, item, 'application/pdf' if name.endswith('.pdf') else 'application/xml')
        if capture:
            capture(name, data)
        return data

    def xml(file, name):
        data = original(file, name + '.xml')
        require(all(marker.encode() not in data for marker in ('Prüfgrund-4321', 'UStTG-AB-463', 'Steuerliste-A40')),
                'Internal tax assessment and certificate stay off the public invoice ' + name)
        return ElementTree.fromstring(data)

    def zero(file, name, category, text):
        issued = command(file, 'issue')
        document = xml(issued, name)
        group = document.find('.//{*}TaxSubtotal')
        require(len(document.findall('.//{*}TaxSubtotal')) == 1 and
                group.findtext('{*}TaxCategory/{*}ID') == category and
                text in group.findtext('{*}TaxCategory/{*}TaxExemptionReason') and
                group.findtext('{*}TaxAmount') == '0.00' and group.findtext('{*}TaxableAmount') == '1208.00' and
                document.findtext('.//{*}PayableAmount') == '1208.00' and
                all(row.findtext('{*}ID') == category and row.findtext('{*}Percent') == '0'
                    for row in document.findall('.//{*}ClassifiedTaxCategory')),
                'Distinct legal notice, tax breakdown and all line codes agree for ' + name)
        return document

    mixed = tax('regular', [700, 1900, 700])
    order = [line('Fachbuch Bauphysik', '20.05'), line('Wartung am Prüfstand', '100.50'),
             line('Fachbuch Heizung', '30.05')]
    draft, basis, *_ = prepare('b2b', code='Mischsatz', tax=mixed, rule=4, positions=order)
    command(draft, 'edit', 400, draft=basis | {'orderReference': ' '})
    command(draft, 'edit', 400, reason=None, draft=basis | {'tax': None})
    command(draft, 'edit', 409, draft=basis | {'serviceDate': tomorrow})
    for change in ({'reason': ' '}, {'confirmed': False}, {'lines': mixed['lines'][:2]},
                   {'lines': mixed['lines'][:2] + mixed['lines'][:1]}, {'mode': 'none'}, {'mode': 'exempt'},
                   {'exemption': 'unzulässig'}, {'lines': [None] * 3}):
        command(draft, 'edit', 400, draft=basis | {'tax': mixed | change})
    first = command(draft, 'issue')
    mixed_bytes = original(first, 'mischsatz.xml')
    original_xml = ElementTree.fromstring(mixed_bytes)
    groups = original_xml.findall('.//{*}TaxSubtotal')
    require([(r.findtext('{*}TaxCategory/{*}Percent'), r.findtext('{*}TaxableAmount'), r.findtext('{*}TaxAmount'))
             for r in groups] == [('7', '50.10', '3.51'), ('19', '100.50', '19.10')] and
            [r.findtext('{*}Percent') for r in original_xml.findall('.//{*}ClassifiedTaxCategory')] == ['7', '19', '7'] and
            original_xml.findtext('.//{*}PayableAmount') == '173.21' and first['terms']['tax']['checkedBy'] == actor and
            first['terms']['tax']['selection']['reason'] == mixed['reason'] and first['terms']['totals']['tax'] == '22.61',
            'Rounding once per VAT group gives 3.51 plus 19.10, with unchanged order and internal assessment')

    exemption = tax('exempt', [0], exemption='§ 4 Nr. 12 Buchstabe a UStG')
    free, source, *_ = prepare('b2b', code='Befreit', tax=exemption, rule=4,
                               positions=[line('Raummiete für die Werkstatt', '1208.00')])
    for change in ({'exemption': '§ 19 UStG'}, {'exemption': ' '}, {'exemption': None}, {'mode': 'small', 'exemption': None},
                   {'lines': tax('regular', [700])['lines']}):
        command(free, 'edit', 400, draft=source | {'tax': exemption | change})
    zero(free, 'befreiung', 'E', exemption['exemption'])

    proof = {'vatId': 'DE991111111', 'certificate': 'UStTG-AB-463', 'from': day, 'through': tomorrow,
             'recipientChecked': True}
    for mode, clause, description in (('construction', 'Nr. 4', 'Bau einer Innenwand'),
                                      ('cleaning', 'Nr. 8', 'Gebäudereinigung')):
        selection = tax(mode, [0], reverse=proof)
        file, source, *_ = prepare('b2b', code=mode, tax=selection, rule=4, positions=[line(description, '1208.00')])
        for bad in (None, proof | {'recipientChecked': False}, proof | {'vatId': profile['vatId']},
                    proof | {'through': (today - timedelta(days=1)).isoformat()}, proof | {'certificate': ''}):
            command(file, 'edit', 400, draft=source | {'tax': selection | {'reverse': bad}})
        doc = zero(file, mode, 'AE', 'Steuerschuldnerschaft des Leistungsempfängers')
        require(clause in doc.findtext('.//{*}TaxExemptionReason') and
                doc.findtext('.//{*}TaxExemptionReasonCode') == 'VATEX-EU-AE' and
                doc.findtext('.//{*}AccountingCustomerParty//{*}CompanyID') == proof['vatId'],
                'Domestic reverse charge identifies the checked recipient and service type ' + mode)

    costs = tax('regular', [1900] * 3, ['labor', 'material', 'other'])
    private, basis, *_ = prepare('b2c', code='Arbeitskosten', tax=costs, rule=4,
                                positions=[line('Montage', '400.00'), line('Bauteile', '650.00'), line('Sonstiges', '158.00')])
    command(private, 'edit', 400, draft=basis | {'tax': tax('construction', [0] * 3, reverse=proof)})
    ordinary = command(private, 'edit', reason='Neuer Nachweis angefordert', draft=basis | {'tax': None})
    private = command(ordinary, 'edit', draft=basis | {'subject': 'Montage und Material im Gästehaus', 'note': None})
    require([r['tax']['mode'] for r in private['history']] == ['regular', 'default', 'regular'] and
            [r['tax']['laborPositions'] for r in private['history']] == [[1], [], [1]] and
            private['history'][1]['reason'] == 'Neuer Nachweis angefordert' and
            all(r['actorId'] == actor and r['tax']['ruleRevision'] == 4 for r in private['history']),
            'Editing a manual assessment leaves its reason, rule and marked labor rows in the audit history')
    consumer = command(private, 'issue')
    data = original(consumer, 'arbeitskosten.pdf')
    text = run(['pdftotext', '-layout', '-', '-'], input=data, capture_output=True, check=True, timeout=15).stdout.decode()
    require(consumer['terms']['tax']['labor'] == {'net': '400.00', 'tax': '76.00', 'gross': '476.00', 'positions': [1]} and
            all(value in text for value in ('§ 35a EStG', 'Positionen 1', '476,00 EUR', '1.437,52 EUR')) and
            'Prüfgrund-4321' not in text and 'Steuerliste-A40' not in text,
            'Only explicit labor is reported in the PDF, excluding material and unclassified costs')

    following = config | {'revision': 4, 'version': 'Inland R5', 'effective': tomorrow, 'taxBasisPoints': 700,
                          'policy': window | {'through': tomorrow, 'requireOrderReference': False}}
    post(rules, following | {'effective': day}, 409)
    post(rules, following | {'version': rule['version']}, 409)
    post(rules, following | {'policy': None}, 409)
    post(rules, following)
    advance, basis, *_ = prepare('b2b', code='Stichtag', rule=4, progress={
        'kind': 'advance', 'cumulativeNet': '100.00', 'description': 'Vorauszahlung',
        'previousIds': [], 'confirmed': True})
    due = basis | {'ruleRevision': 5, 'serviceDate': tomorrow, 'orderReference': None}
    command(advance, 'edit', 409, draft=due | {'serviceDate': afterward})
    changed = command(advance, 'edit', draft=due)
    result = command(changed, 'issue')
    require(advance['terms']['totals']['payable'] == '119.00' and result['terms']['totals']['payable'] == '107.00' and
            result['invoices'][0]['document']['terms']['rule']['revision'] == 5,
            'The cutoff changes required order reference and applicable rate without fallback across an expiry')

    replacement = config | {'revision': 5, 'version': 'Klein R6', 'taxBasisPoints': 0,
                            'policy': window | {'regime': 'small', 'replacesRevision': 4}}
    post(rules, replacement | {'policy': window | {'regime': 'small', 'replacesRevision': 5}}, 409)
    post(rules, replacement)
    small, source, *_ = prepare('b2b', code='Kleinbetrieb', rule=6, tax=tax('small', [0, 0]))
    command(small, 'edit', 400, draft=source | {'tax': None})
    command(small, 'edit', 400, draft=source | {'tax': tax('regular', [1900, 1900])})
    rights = edit_without_tax_rights()
    require(rights['configure'] and rights['edit'] and not rights['assessTax'] and not rights['publishTaxRules'],
            'General invoice configuration and editing do not grant publication or tax assessment')
    command(small, 'edit', 403, 'b', draft=source)
    command(small, 'edit', 403, 'b', draft=source | {'tax': None})
    post(rules, replacement | {'revision': 6}, 403, 'b')
    zero(small, 'kleinbetrieb', 'E', 'Steuerbefreiung für Kleinunternehmer nach § 19 UStG')
    historic = call('a', invoices + '/files/' + first['id'])
    require(historic == first and historic['terms']['rule']['revision'] == 4 and
            original(historic, 'mischsatz.xml') == mixed_bytes, 'Stored tax rule, decision and bytes remain unchanged after correction')
    return first
