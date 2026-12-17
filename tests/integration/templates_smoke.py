"""Company templates, field permissions, letterheads and real PDF layout through the host."""
from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
import subprocess
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4

from tenancy_smoke import client


def verify_templates(base, accounts, sql, require, output=None):
    call = client(base, accounts)
    peer = call('b')['userId']
    tid = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Vorlagentest'})['id']
    root = '/' + tid
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    companies = root + '/organization/companies'

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def change(path, data, method='POST'):
        revision = call('a', root)['revision']
        return call('a', path, method=method, body={'revision': revision} | data)

    def create(name, seat):
        return change(companies, {'name': name, 'legalForm': 'GmbH', 'seat': seat})['selected']['id']

    def permit(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': revision, 'roleIds': [], 'allow': list(grants), 'deny': []})

    def config(company):
        return companies + '/' + company + '/configuration'

    def forms(company):
        return root + '/documents/companies/' + company + '/templates'

    def print_pdf(path, values, account='a'):
        request = Request(base + '/api/v1/tenants' + path + '/pdf', data=json.dumps(values).encode(),
                          headers={'Authorization': 'Bearer ' + (accounts / account).read_text().strip(),
                                   'Content-Type': 'application/json'})
        with build_opener(ProxyHandler({})).open(request, timeout=12) as response:
            assert response.headers.get_content_disposition() == 'attachment'
            assert 'no-store' in response.headers['Cache-Control']
            assert response.headers.get_content_type() == 'application/pdf'
            data = response.read()
        assert data.startswith(b'%PDF-') and data.rstrip().endswith(b'%%EOF')
        return data

    def inspect(data, *command):
        return subprocess.run(command, input=data, capture_output=True, check=True, timeout=10).stdout.decode()

    def text(data):
        return inspect(data, 'pdftotext', '-layout', '-', '-')

    north = create('Nordlicht Ausbau GmbH', 'Bremen')
    south = create('Südwerk GmbH', 'Freiburg')
    a, b = forms(north), forms(south)
    require(not call('a', a)['enabled'], 'Templates wait for explicit M36 activation in this company')
    for company in (north, south):
        change(config(company) + '/modules/M36', {'enabled': True}, 'PUT')
    head_a = change(config(north) + '/letterheads', {'lines': 'Nordlicht Ausbau GmbH\nAm Deich 7\n28195 Bremen'})['letterheads'][0]
    head_b = change(config(south) + '/letterheads', {'lines': 'Südwerk GmbH\nWeiherweg 4\n79098 Freiburg'})['letterheads'][0]
    require(call('a', a)['headers'] == [head_a] and call('a', b)['headers'] == [head_b],
            'Only the current company can supply a letterhead')
    field = {'code': 'service', 'edition': 0, 'label': 'Servicekontakt', 'value': 'Durchwahl Nord 284', 'access': 'released'}
    post(a + '/fields', field | {'code': 'intern.frei'}, 400)
    post(a + '/fields', field | {'access': 'public'}, 400)
    option = post(a + '/fields', field)
    post(a + '/fields', field, 409)
    require(option['code'] == 'SERVICE' and option['edition'] == 1, 'Published company fields have stable codes and editions')
    post(b + '/fields', field | {'value': 'Durchwahl Süd 370'})
    draft = {'name': 'Terminbestätigung', 'brand': 'Nordlicht', 'letterheadId': head_a['id'], 'color': 'teal',
             'edition': 0, 'body': 'Guten Tag,\n\n{{text}}\n\nIhr Kontakt · {{feld.SERVICE}}\n\nMit freundlichen Grüßen\n{{firma}}'}
    post(a, draft | {'letterheadId': head_b['id']}, 404)
    for invalid in ({'body': '{{intern}}'}, {'body': '{{feld.GEHEIM}}'}, {'body': '{{firma'}, {'color': 'red'},
                    {'brand': '   '}, {'letterhead': 'Eigene Zeilen'}):
        post(a, draft | invalid, 400)
    first = post(a, draft)
    other = post(b, draft | {'brand': 'Südwerk', 'letterheadId': head_b['id'], 'color': 'brick'})
    path = a + '/' + first['id']
    opposite = b + '/' + other['id']
    call('a', a + '/' + other['id'], expected=404)
    call('a', b + '/' + first['id'], expected=404)
    values = {'edition': 1, 'recipient': 'Werkstatt am Hafen\nFrau Lea Hansen\nWerftstraße 12\n24103 Kiel',
              'subject': 'Bestätigung der Abnahme', 'date': '2026-12-17',
              'message': 'wir bestätigen die gemeinsame Abnahme am 21. Dezember um 14 Uhr.\nDer Treffpunkt ist Halle 2.'}
    for key in ('recipient', 'subject', 'date', 'message'):
        post(path + '/pdf', {k: v for k, v in values.items() if k != key}, 400)
    for invalid in ({'message': ' '}, {'letterheadId': head_b['id']}, {'seat': 'Test'}, {'date': '1800-01-01'}):
        post(path + '/pdf', values | invalid, 400)
    require(post(b + '/' + first['id'] + '/pdf', values, None) == 404,
            'No final output from missing input, internal fields, arbitrary headers or another company')
    left, right = print_pdf(path, values), print_pdf(opposite, values)
    if output:
        (Path(output) / 'north.pdf').write_bytes(left)
        (Path(output) / 'south.pdf').write_bytes(right)
    one, two = text(left), text(right)
    require(all(word in one and word not in two for word in ('Nordlicht', 'Am Deich 7', 'Durchwahl Nord 284'))
            and all(word in two and word not in one for word in ('Südwerk', 'Weiherweg 4', 'Durchwahl Süd 370')),
            'Two independent PDF letters use the correct brand, letterhead and company field')
    require(all(term in one and term in two for term in ('17.12.2026', 'Werftstraße 12', 'Bestätigung der Abnahme',
            'Treffpunkt ist Halle 2.', 'Seite 1')) and '{{' not in one and '{{' not in two,
            'Poppler reads the German recipient, subject, message and footer with placeholders resolved')
    fonts = inspect(left, 'pdffonts', '-').splitlines()[2:]
    require('A4' in inspect(left, 'pdfinfo', '-') and len(fonts) == 2 and
            all('DejaVuSans' in row.replace(' ', '') and row.split()[-5:-2] == ['yes', 'yes', 'yes'] for row in fonts),
            'The PDF is A4 and contains a readable DejaVu Sans font')
    more = print_pdf(path, values | {'message': '\n'.join(f'Arbeitsschritt {i}' for i in range(110))})
    report = text(more)
    require('Seite 2' in report and 'Arbeitsschritt 109' in report and report.count('Am Deich 7') >= 2,
            'Multi-page output repeats the brand and retains the last line')
    if output:
        (Path(output) / 'long.pdf').write_bytes(more)
    legal = post(a, draft | {'name': 'Unternehmensform', 'body': 'Rechtsform {{rechtsform}}\nSitz {{sitz}}'})
    legal_path = a + '/' + legal['id']
    read, print_right, restricted = 'documents.templates.read', 'documents.templates.print', 'documents.templates.fields'
    call('b', a, expected=403)
    permit(0, read)
    call('b', a, expected=404)
    change(companies + '/' + north + '/members/' + peer + '/fields', {'legalForm': 'hidden', 'seat': 'read'}, 'PUT')
    visible = call('b', a)
    require(not visible['headers'] and not visible['fields'] and not visible['manage'] and not visible['print']
            and [i['id'] for i in visible['items']] == [first['id']],
            'Read-only members see no header register, field values or template using a hidden profile field')
    post(path + '/pdf', values, 403, 'b')
    post(a, draft, 403, 'b')
    post(a + '/fields', field, 403, 'b')
    permit(1, read, print_right)
    call('b', legal_path, expected=404)
    post(legal_path + '/pdf', values, 404, 'b')
    call('b', b, expected=404)
    require('Durchwahl Nord 284' in text(print_pdf(path, values, 'b')), 'A permitted member may print a released field')
    limited = post(a + '/fields', option | {'access': 'restricted', 'value': 'Service vor Ort 416'})
    require(not call('b', a)['items'], 'The latest field restriction hides forms referencing an earlier edition')
    call('b', path, expected=404)
    post(path + '/pdf', values, 404, 'b')
    permit(2, read, print_right, restricted)
    allowed = text(print_pdf(path, values, 'b'))
    require('Service vor Ort 416' in allowed and 'Durchwahl Nord 284' not in allowed,
            'Explicit field permission enables only the current value')
    change(companies + '/' + north + '/members/' + peer + '/fields', {'legalForm': 'read', 'seat': 'read'}, 'PUT')
    static_values = {k: v for k, v in values.items() if k != 'message'}
    detail = text(print_pdf(legal_path, static_values, 'b'))
    require('Rechtsform GmbH' in detail and 'Sitz Bremen' in detail,
            'Both projected profile fields are resolved when the company grant allows them')
    post(legal_path + '/pdf', values, 400, 'b')
    post(a + '/fields', limited | {'access': 'blocked'})
    post(path + '/pdf', values, 404, 'b')
    post(path + '/pdf', values, 404)
    require(not call('a', path)['available'] and call('b', a)['items'][0]['id'] == legal['id'],
            'Withdrawing a field prevents printing even for the template owner')
    revision = draft | {'id': first['id'], 'edition': 1, 'body': 'Neue Bestätigung\n{{text}}'}
    with ThreadPoolExecutor(2) as pool:
        status = sorted(pool.map(lambda _: post(a, revision, None), range(2)))
    post(path + '/pdf', values, 409)
    require(status == [200, 409] and 'Neue Bestätigung' in text(print_pdf(path, values | {'edition': 2}))
            and call('a', path)['edition'] == 2, 'Concurrent publication creates one edition and invalidates stale requests')
    change(config(north) + '/modules/M36', {'enabled': False}, 'PUT')
    post(path + '/pdf', values | {'edition': 2}, 403)
    require(not call('a', a)['items'] and call('a', opposite)['edition'] == 1,
            'Turning off the template module is company-specific and applies immediately')
    other_tenant = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Zweites Büro'})['id']
    call('a', opposite.replace(tid, other_tenant), expected=404)
    require(sql("SELECT count(*) FROM documents.form_field", role='craftos_host_runtime').stdout.splitlines()[-1] == '0',
            'No template field is readable outside a tenant and company scope')
