"""Read back a disposable verify_quotes fixture across an upgrade, mode change or physical test restore."""
from subprocess import run
from tempfile import NamedTemporaryFile
from urllib.request import build_opener, ProxyHandler, Request
from uuid import UUID, uuid4


def order_history(base, accounts, call, sql, tenant, company):
    tenant, company = str(UUID(tenant)), str(UUID(company))
    root = '/' + tenant
    routes = root + '/projects/customers/'
    result = {}
    rows = sql(f"""
        SELECT o.customer_id, o.id, o.number, r.order_id IS NOT NULL, l.order_id IS NOT NULL
        FROM projects.customer_order o
        LEFT JOIN projects.order_origin r ON r.tenant_id = o.tenant_id AND r.order_id = o.id
        LEFT JOIN projects.order_letter l ON l.tenant_id = o.tenant_id AND l.order_id = o.id
        WHERE o.tenant_id = '{tenant}' AND o.company_id = '{company}'
        ORDER BY o.id;
        """).stdout.splitlines()
    for row in rows:
        customer, order, number, origin, issued = row.split('|')
        path = routes + customer + '/orders/' + order
        result[path] = call('a', path, timeout=15)
        assert result[path]['number'] == number
        if origin == 't':
            result[path + '/basis'] = call('a', path + '/basis', timeout=15)
        if issued == 't':
            if origin == 't':
                result[path + '/contract'] = call('a', path + '/contract', timeout=15)
            letter = path + '/confirmation'
            result[letter] = call('a', letter, timeout=15)
            assert result[letter]['letter']['number'] == number
            request = Request(base + '/api/v1/tenants' + letter + '/pdf',
                              headers={'Authorization': 'Bearer ' + (accounts / 'a').read_text().strip()})
            with build_opener(ProxyHandler({})).open(request, timeout=20) as response:
                assert response.status == 200 and 'no-store' in response.headers['Cache-Control']
                pdf = response.read()
            with NamedTemporaryFile() as source:
                source.write(pdf)
                source.flush()
                run(['qpdf', '--check', source.name], capture_output=True, check=True, timeout=15)
            text = run(['pdftotext', '-layout', '-', '-'], input=pdf, capture_output=True,
                       check=True, timeout=15).stdout.decode()
            assert number in text
            result[letter + '/pdf'] = text
    return result


def check_history(before, after, require):
    for label, ending in (('accepted quotes', '/basis'), ('contracts', '/contract'),
                          ('confirmations', '/confirmation'), ('rendered PDFs', '/pdf')):
        paths = [key for key in before if key.endswith(ending)]
        require(bool(paths) and all(before[key] == after[key] for key in paths),
                'Original ' + label + ' still match every saved field and reference')
    require(all(value == after[key] for key, value in before.items()),
            'Existing order IDs, customer links, order numbers, dates and document contents remain unchanged')


def verify_order_upgrade(base, accounts, call, sql, require, snapshot):
    tenant, company = str(UUID(snapshot['tenant'])), str(UUID(snapshot['company']))
    settings = '/' + tenant + '/projects/companies/' + company + '/order-series'
    previous = snapshot['before']
    orders = next(key for key in previous if key.endswith('/confirmation')).rsplit('/', 2)[0]
    active = call('a', settings, timeout=20)
    require(active == snapshot['series'] | {'mode': 'automatic'} and active['next'] == 102 and
            active['revision'] == 2, 'The historical automatic series retains its actor, revision, next and reason')

    def switch(mode, pattern, digits, first):
        body = {'revision': call('a', settings)['revision'], 'mode': mode, 'pattern': pattern,
                'digits': digits, 'first': first, 'reason': 'Bestandswechsel'}
        preview = call('a', settings + '/preview', method='POST', body=body)
        assert preview['canApply'] and preview['next'] == first
        return call('a', settings, method='PUT', body=body | {'confirmed': True, 'preview': preview['digest']})

    manual = switch('manual', active['pattern'], active['digits'], active['next'])
    given = {'companyId': company, 'title': 'Manueller Bestand', 'number': 'N-20.12-00319',
             'seriesRevision': manual['revision']}
    saved = call('a', orders, method='POST', body=given)
    require(saved['number'] == given['number'] and call('a', settings)['next'] == 320,
            'A manual prior-year order on the migrated series advances its historical floor')
    changed = switch('automatic', 'TEST-{JJJJ}-{NR}', 4, 325)
    retry = {'companyId': company, 'title': 'Nach Übernahme', 'requestId': str(uuid4()),
             'seriesRevision': changed['revision']}
    issued = call('a', orders, method='POST', body=retry)
    require(issued['number'] == changed['example'] and issued['number'].endswith('-0325') and
            call('a', orders, method='POST', body=given) == saved,
            'An explicitly chosen higher seed and prefix survive a retry of the original manual order')
    after = order_history(base, accounts, call, sql, tenant, company)
    check_history(previous, after, require)
    return dict(settings=settings, orders=orders, given=given, manual=saved, retry=retry, issued=issued,
                after=after, tenant=tenant, company=company, series=call('a', settings))


def verify_upgraded_order_restore(base, accounts, call, sql, require, saved):
    orders = saved['orders']
    series = call('a', saved['settings'], timeout=20)
    require(series == saved['series'] and series['next'] == 326 and
            call('a', orders, method='POST', body=saved['given']) == saved['manual'] and
            call('a', orders, method='POST', body=saved['retry']) == saved['issued'],
            'Restored settings and retries match both originals on the migrated company')
    check_history(saved['after'], order_history(base, accounts, call, sql, saved['tenant'], saved['company']), require)
    new_order = call('a', orders, method='POST', body=saved['retry'] | {'requestId': str(uuid4())})
    require(new_order['number'] == series['example'] and call('a', saved['settings'])['next'] == 327,
            'After restore the first new write continues with 326, without reissuing any historical number')
