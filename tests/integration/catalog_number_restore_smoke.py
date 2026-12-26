"""Synthetic upgrade and pg_dump/pg_restore observations for isolated development hosts."""
from uuid import UUID

from catalog_number_series_smoke import KINDS, automatic, confirmed, csv_file, setting, uid
from tenancy_smoke import client


def prepare_directory_upgrade(base, accounts):
    """Call on the previous host before the directory ledger migration."""
    call = client(base, accounts)
    root = '/' + call('a', method='POST', expected=201, timeout=20,
                      body={'name': 'Alter Katalog', 'requestId': uid()})['id']

    def post(path, body):
        return call('a', root + path, method='POST', body=body, timeout=20)

    maker = post('/catalog/manufacturers', {'number': 'H-000012', 'name': 'Historischer Hersteller'})
    group = post('/catalog/groups', {'number': 'G-000023', 'name': 'Historische Gruppe'})
    product = post('/catalog/products', {'name': 'Historischer Artikel', 'number': 'A-000042',
                   'manufacturerId': maker['id'], 'groupId': group['id'], 'makerNumber': 'A-982348',
                   'suppliers': [{'supplier': 'ALT', 'number': 'A-900001'}]})
    external = post('/catalog/products', {'name': 'Andere Breite', 'number': 'A-000000789',
                    'manufacturerId': maker['id'], 'groupId': group['id'], 'makerNumber': 'A-982345'})
    data = csv_file('A-000052;Importartikel;H-000021;Importhersteller;SKU-1;G-000025;Importgruppe')
    report = post('/transfers/commit', confirmed(data, post('/transfers/preview', data)))
    if not report['committed'] or report['counts']['created'] != 1:
        raise RuntimeError('Expected previous-version confirmed catalog import')
    return dict(root=root, maker=maker, group=group, product=product, external=external)


def verify_directory_prerequisites(sql, migrate, require, old):
    """Only on the isolated previous-host fixture with the old process stopped. Keep all keys unique."""
    tenant = UUID(old['root'][1:])
    product = UUID(old['product']['product']['id'])
    clean = ("SELECT to_regclass('catalog.directory_series_floor') IS NULL "
             "AND (SELECT count(*) FROM catalog.__ef_migrations_history)=3 "
             "AND (SELECT count(*) FROM catalog.product)=3 "
             f"AND EXISTS (SELECT 1 FROM catalog.product WHERE tenant_id='{tenant}' AND id='{product}' "
             "AND number='A-000042' AND name='Historischer Artikel')")
    if sql(clean).stdout.strip() != 't':
        raise RuntimeError('Expected the disposable three-product pre-upgrade fixture')
    for index in ('ux_product_number', 'ux_product_maker', 'ux_manufacturer_number', 'ux_article_group_number'):
        # Rename and restore the object. No keys are dropped at any point.
        sql(f'ALTER INDEX catalog.{index} RENAME TO held_directory_fixture_index')
        try:
            result = migrate(expected=1)
            require('SQLSTATE P0001' in result.stderr and sql(clean).stdout.strip() == 't',
                    index + ' is mandatory before trusting the historical reservations')
        finally:
            sql(f'ALTER INDEX catalog.held_directory_fixture_index RENAME TO {index}')
    # Validate a pre-existing installation against the same authored baseline as a clean one.
    defaults = 'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_catalog_owner IN SCHEMA catalog '
    sql(defaults + 'GRANT EXECUTE ON FUNCTIONS TO craftos_crm_owner')
    try:
        result = migrate(expected=1)
        require('SQLSTATE P0001' in result.stderr and sql(clean).stdout.strip() == 't',
                'Unexpected routine defaults block the migration without adopting an installation-specific reference')
    finally:
        sql(defaults + 'REVOKE EXECUTE ON FUNCTIONS FROM craftos_crm_owner')


def verify_directory_upgrade(base, accounts, sql, require, old):
    """Call after applying the new migration to the previous database."""
    call = client(base, accounts)
    root = old['root']
    catalog = root + '/catalog'
    series = catalog + '/number-series'
    for key in ('product', 'external'):
        actual = call('a', catalog + '/products/' + old[key]['product']['id'], timeout=20)
        require(actual == old[key], 'Existing ' + key + ' has an equivalent product view after migration')
    require(sql(f"SELECT count(*) FROM catalog.directory_number_assignment WHERE tenant_id='{root[1:]}'")
            .stdout.strip() == '0', 'No assignment or invented historical author was backfilled')
    for kind, prefix, minimum in zip(KINDS, ('H', 'G', 'A'), (22, 26, 53), strict=True):
        target = series + '/' + kind
        request = setting(mask=prefix + '-{NR}', width=6, start=1)
        plan = call('a', target + '/preview', method='POST', body=request, timeout=20)
        require(plan['next'] == plan['minimum'] == minimum, kind + ' accounts for previously imported originals')
        data = request | {'confirmed': True, 'expectedNext': 1}
        call('a', target, method='PUT', body=data, expected=409, timeout=20)
        call('a', target, method='PUT', body=data | {'first': minimum}, timeout=20)
    return prepare_directory_restore(base, accounts, require, root)


def prepare_directory_restore(base, accounts, require, root):
    """Return only synthetic request IDs and views, never account credentials or protected tickets."""
    call = client(base, accounts)
    catalog = root + '/catalog'
    requests = {}
    responses = {}
    for kind in KINDS:
        request = automatic('Erste Vergabe')
        if kind == 'product':
            request |= {'manufacturerId': responses['manufacturer']['id'],
                        'groupId': responses['group']['id'], 'makerNumber': 'NEU-1'}
        requests[kind] = request
        responses[kind] = call('a', catalog + '/' + kind + 's', method='POST', body=request, timeout=20)
    numbers = tuple(item.get('product', item)['number'] for item in responses.values())
    require(numbers == ('H-000022', 'G-000026', 'A-000053'), 'Automatic assignment starts after each historical maximum')
    file = csv_file('A-000080;Anschluss;H-000050;Stahlwerk;ALT-080;G-000060;Kupplungen')
    pre = call('a', root + '/transfers/preview', method='POST', body=file, timeout=20)
    report = call('a', root + '/transfers/commit', method='POST', body=confirmed(file, pre), timeout=20)
    require(report['counts']['created'] == 1, 'Post-upgrade confirmed import is present before backup')
    return dict(root=root, requests=requests, responses=responses, states=call('a', catalog + '/number-series'))


def verify_directory_restore(base, accounts, sql, require, saved):
    """Call after restoring the full database into a new isolated PostgreSQL instance."""
    call = client(base, accounts)
    catalog = saved['root'] + '/catalog'
    require(sql('SELECT catalog.runtime_grants_ok()', 'craftos_host_runtime').stdout.strip() == 't' and
            sql('SELECT count(tenant_id) FROM catalog.directory_series_floor', 'craftos_host_runtime')
            .stdout.strip() == '0', 'Restored schema retains runtime grants and forced isolation')
    for kind in KINDS:
        current = call('a', catalog + '/' + kind + 's', method='POST', body=saved['requests'][kind], timeout=20)
        require(current == saved['responses'][kind], kind + ' replay survives process and database replacement')
    require(call('a', catalog + '/number-series') == saved['states'], 'Restored retries consume no new sequence')
    for kind, number in zip(KINDS, ('H-000051', 'G-000061', 'A-000081'), strict=True):
        body = saved['requests'][kind] | {'requestId': uid()}
        if kind == 'product':
            body['makerNumber'] = 'NEU-2'
        new = call('a', catalog + '/' + kind + 's', method='POST', body=body, timeout=20)
        require(new.get('product', new)['number'] == number, kind + ' continues above the confirmed imported key')
