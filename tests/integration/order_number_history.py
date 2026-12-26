"""Read back a disposable verify_quotes fixture across an upgrade, mode change or physical test restore."""
from subprocess import run
from tempfile import NamedTemporaryFile
from urllib.request import build_opener, ProxyHandler, Request
from uuid import UUID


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
