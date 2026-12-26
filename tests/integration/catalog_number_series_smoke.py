"""Exercise directory numbering through the public host and a real disposable PostgreSQL database."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from io import BytesIO
import json
from pathlib import Path
from subprocess import PIPE, Popen
from time import monotonic
from uuid import UUID, uuid4
from xml.sax.saxutils import escape
from zipfile import ZipFile

from tenancy_smoke import client
from trade_smoke import eldanorm

KINDS = ('manufacturer', 'group', 'product')
HEADERS = 'Nummer;Name;Hersteller;Herstellername;Herstellerartikel;Gruppe;Gruppenname\r\n'
SAMPLES = Path(__file__).resolve().parents[2] / 'apps/web/public/vorlagen'


def uid():
    return str(uuid4())


def csv_file(*rows):
    data = HEADERS + ''.join(row + '\r\n' for row in rows)
    return {'profile': 'catalog', 'format': 'csv', 'content': b64encode(data.encode()).decode()}


def article_file(kind, row):
    columns = HEADERS.strip().split(';')
    if kind == 'json':
        data = json.dumps([dict(zip(columns, row, strict=True))], ensure_ascii=False).encode()
    elif kind == 'xlsx':
        # An independent, text-only SpreadsheetML fixture, without using the application's exporter.
        book = BytesIO()
        office = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
        package = 'http://schemas.openxmlformats.org/package/2006'
        main = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
        mime = 'application/vnd.openxmlformats-officedocument.spreadsheetml'
        with ZipFile(book, 'w') as archive:
            archive.writestr('[Content_Types].xml', f'<Types xmlns="{package}/content-types">'
                             '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
                             '<Default Extension="xml" ContentType="application/xml"/>'
                             f'<Override PartName="/xl/workbook.xml" ContentType="{mime}.sheet.main+xml"/>'
                             f'<Override PartName="/xl/worksheets/sheet1.xml" ContentType="{mime}.worksheet+xml"/></Types>')
            for path, relation, target in [('_rels/.rels', 'officeDocument', 'xl/workbook.xml'),
                                           ('xl/_rels/workbook.xml.rels', 'worksheet', 'worksheets/sheet1.xml')]:
                archive.writestr(path, f'<Relationships xmlns="{package}/relationships">'
                                 f'<Relationship Id="r1" Type="{office}/{relation}" Target="{target}"/></Relationships>')
            archive.writestr('xl/workbook.xml', f'<workbook xmlns="{main}" xmlns:r="{office}">'
                             '<sheets><sheet name="Artikel" sheetId="1" r:id="r1"/></sheets></workbook>')
            sheet = ''
            for index, values in enumerate([columns, row], 1):
                cells = ''.join(f'<c r="{c}{index}" t="inlineStr"><is><t>{escape(v)}</t></is></c>'
                                for c, v in zip('ABCDEFG', values, strict=True))
                sheet += f'<row r="{index}">{cells}</row>'
            archive.writestr('xl/worksheets/sheet1.xml',
                             f'<worksheet xmlns="{main}"><sheetData>{sheet}</sheetData></worksheet>')
        data = book.getvalue()
    else:
        raise ValueError('Unrecognized fixture format')
    return {'profile': 'catalog', 'format': kind, 'content': b64encode(data).decode()}


def setting(revision=0, mask='X-{NR}', width=4, start=None, mode='automatic'):
    return {'revision': revision, 'mode': mode, 'pattern': mask, 'digits': width, 'first': start,
            'reason': 'Synthetische Übernahme'}


def confirmed(file, plan):
    return {'file': file, 'ticket': plan['ticket'], 'confirmed': True}


def automatic(name, revision=1):
    return {'name': name, 'number': None, 'requestId': uid(), 'settingsRevision': revision}


@contextmanager
def hold_query(lock_client, lock_env, query):
    """Use the host harness's test-only psql command and credentials without logging either."""
    with Popen(lock_client, env=lock_env, stdin=PIPE, stdout=PIPE, text=True) as holder:
        try:
            holder.stdin.write("BEGIN; SET LOCAL lock_timeout='3s'; SELECT pg_backend_pid(); " + query + ";\n")
            holder.stdin.flush()
            pid = int(holder.stdout.readline())
            if holder.stdout.readline().strip() != '1':
                raise RuntimeError('Could not hold directory lock')
            yield pid
        finally:
            holder.stdin.close()


def directory_lock(lock_client, lock_env, tenant, kind):
    if kind not in KINDS:
        raise ValueError('Unknown directory')
    key = UUID(tenant).hex + '/' + kind
    return hold_query(lock_client, lock_env, "SELECT 1 FROM pg_advisory_xact_lock("
                      f"hashtext('craftos.catalog.directory'),hashtext('{key}'))")


def await_writers(sql, tenant, kind, count):
    key = UUID(tenant).hex + '/' + kind
    deadline = monotonic() + 4
    while monotonic() < deadline:
        blocked = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted AND "
                      "classid=hashtext('craftos.catalog.directory')::oid AND "
                      f"objid=hashtext('{key}')::oid AND objsubid=2").stdout.strip()
        if int(blocked) >= count:
            return
    raise RuntimeError('Expected directory writers did not queue at their database lock')


def await_row_locks(sql, holder, count):
    deadline = monotonic() + 4
    while monotonic() < deadline:
        waiting = sql(f"WITH RECURSIVE blocked(pid) AS (SELECT {holder}::integer UNION "
                      "SELECT a.pid FROM pg_stat_activity a JOIN blocked b ON b.pid=ANY(pg_blocking_pids(a.pid)) "
                      "WHERE a.usename='craftos_host_runtime') SELECT count(*)-1 FROM blocked").stdout.strip()
        if int(waiting) >= count:
            return
    raise RuntimeError('Expected replay and edit to wait for the same product')


def verify_directory_access(sql, require, runtime):
    """Compare PostgreSQL's ACL entries with the approved inventory independently of readiness."""
    owner = 'craftos_catalog_owner'
    matrix = {
        'directory_series_edition': {
            'SELECT': 'tenant_id kind revision mode pattern digits',
            'INSERT': 'tenant_id kind revision mode pattern digits previous_next start_floor actor_id membership_id reason'},
        'directory_series_floor': {
            'SELECT': 'tenant_id kind revision next', 'INSERT': 'tenant_id kind next', 'UPDATE': 'revision next'},
        'directory_number_assignment': {
            'INSERT': 'tenant_id kind number product_id manufacturer_id group_id origin edition sequence actor_id membership_id'},
        'directory_create_receipt': {
            'SELECT': 'tenant_id kind request_id subject_id digest',
            'INSERT': 'tenant_id kind request_id subject_id actor_id membership_id digest'}
    }
    expected = sorted(f'{table}|{column}|{op}|{owner}|{runtime}|f'
                      for table, ops in matrix.items() for op, names in ops.items() for column in names.split())
    actual = sql("""
        SELECT c.relname, a.attname, g.privilege_type, g.grantor::regrole, g.grantee::regrole, g.is_grantable
        FROM pg_class c JOIN pg_attribute a ON a.attrelid=c.oid CROSS JOIN LATERAL aclexplode(a.attacl) g
        WHERE c.relnamespace='catalog'::regnamespace AND c.relname IN
            ('directory_series_edition','directory_series_floor','directory_number_assignment','directory_create_receipt')
    """, runtime).stdout.splitlines()
    require(sorted(actual) == expected and len(expected) == 49,
            'The owner granted runtime exactly 15 reads, 32 inserts and two updates on individual columns')
    routines = ['directory_expression(text,integer)', 'directory_maximum(uuid,text,text,integer)',
                'directory_definition_ok()', 'runtime_grants_ok()', 'original_runtime_grants_ok()']
    actual = sql("""
        SELECT p.oid::regprocedure, p.proowner::regrole, p.prosecdef, g.privilege_type,
               g.grantor::regrole, g.grantee::regrole, g.is_grantable
        FROM pg_proc p CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) g
        WHERE p.pronamespace='catalog'::regnamespace AND g.grantee<>p.proowner AND
            (starts_with(p.proname,'directory_') OR p.proname IN ('record_directory_number',
                'install_directory_edition','runtime_grants_ok','original_runtime_grants_ok'))
    """, runtime).stdout.splitlines()
    require(sorted(actual) == sorted(f'catalog.{f}|{owner}|f|EXECUTE|{owner}|{runtime}|f' for f in routines),
            'Only the four invoker functions and the preserved original check grant runtime execution')
    require(sql("""
        SELECT NOT has_database_privilege(current_database(),'CREATE,TEMPORARY')
            AND NOT EXISTS (SELECT FROM pg_namespace WHERE has_schema_privilege(oid,'CREATE'))
            AND NOT EXISTS (SELECT FROM pg_class WHERE relkind IN ('r','p','v','f')
                            AND has_table_privilege(oid,'TRIGGER'))
    """, runtime).stdout.strip() == 't', 'Runtime cannot add trigger paths or create temporary relations')


def verify_directory_protection(sql, require):
    """Each change is isolated in a transaction on the disposable database."""
    other = 'craftos_crm_owner'
    runtime = 'craftos_host_runtime'
    verify_directory_access(sql, require, runtime)
    original = 'catalog.directory_expression(text,integer)'
    cases = {
        'changed table owner': f'ALTER TABLE catalog.directory_series_floor OWNER TO {other}',
        'changed trigger owner': f'ALTER FUNCTION catalog.record_directory_number() OWNER TO {other}',
        'changed readiness owner': f'ALTER FUNCTION catalog.runtime_grants_ok() OWNER TO {other}',
        'same trigger count, different category':
            'CREATE OR REPLACE TRIGGER directory_group_record AFTER INSERT ON catalog.article_group '
            "FOR EACH ROW EXECUTE FUNCTION catalog.record_directory_number('product')",
        'unrelated table reader': f'GRANT SELECT ON catalog.directory_series_edition TO {other}',
        'unrelated receipt column': f'GRANT SELECT(digest) ON catalog.directory_create_receipt TO {other}',
        'unrelated assignment column': f'GRANT INSERT(number) ON catalog.directory_number_assignment TO {other}',
        'public floor column': 'GRANT SELECT(next) ON catalog.directory_series_floor TO PUBLIC',
        'same column count, different grantee':
            f'REVOKE SELECT(kind) ON catalog.directory_series_edition FROM {runtime}; '
            'GRANT SELECT(kind) ON catalog.directory_series_edition TO PUBLIC',
        'column delegation': f'GRANT SELECT(next) ON catalog.directory_series_floor TO {runtime} WITH GRANT OPTION',
        'additional column grantor':
            f'GRANT SELECT(next) ON catalog.directory_series_floor TO {runtime} WITH GRANT OPTION; '
            f'SET LOCAL ROLE {runtime}; GRANT SELECT(next) ON catalog.directory_series_floor TO {other}; RESET ROLE',
        'same routine count, different grantee':
            f'REVOKE EXECUTE ON FUNCTION {original} FROM {runtime}; GRANT EXECUTE ON FUNCTION {original} TO PUBLIC',
        'routine delegation': f'GRANT EXECUTE ON FUNCTION {original} TO {runtime} WITH GRANT OPTION',
        'public definition check': 'GRANT EXECUTE ON FUNCTION catalog.directory_definition_ok() TO PUBLIC',
        'unrelated readiness check': f'GRANT EXECUTE ON FUNCTION catalog.runtime_grants_ok() TO {other}',
        'unrelated trigger routine': f'GRANT EXECUTE ON FUNCTION catalog.record_directory_number() TO {other}',
        'runtime trigger routine': f'GRANT EXECUTE ON FUNCTION catalog.install_directory_edition() TO {runtime}',
        'future tables': 'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_catalog_owner IN SCHEMA catalog '
                         f'GRANT SELECT ON TABLES TO {other}',
        'future routines': 'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_catalog_owner GRANT EXECUTE ON FUNCTIONS TO PUBLIC',
        'additional trigger': 'CREATE TRIGGER another_record AFTER INSERT ON catalog.product '
                              "FOR EACH ROW EXECUTE FUNCTION catalog.record_directory_number('product')",
        'trigger in another schema': 'CREATE TEMP TABLE outside_directory (id integer); '
                                     'CREATE TRIGGER outside_record AFTER INSERT ON outside_directory '
                                     "FOR EACH ROW EXECUTE FUNCTION catalog.record_directory_number('product')",
        'additional signature': 'CREATE FUNCTION catalog.directory_expression(text) RETURNS text LANGUAGE sql RETURN $1',
        'strict maximum': 'ALTER FUNCTION catalog.directory_maximum(uuid,text,text,integer) STRICT',
        'changed definition check': 'CREATE OR REPLACE FUNCTION catalog.directory_definition_ok() RETURNS boolean '
                                    'LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog RETURN true',
        'changed previous check': 'CREATE OR REPLACE FUNCTION catalog.original_runtime_grants_ok() RETURNS boolean '
                                  'LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog RETURN true',
        'changed trigger implementation': 'ALTER FUNCTION catalog.record_directory_number() SET search_path=pg_temp'
    }
    check = 'SELECT catalog.runtime_grants_ok()'
    for label, ddl in cases.items():
        observed = sql('BEGIN; ' + ddl + '; ' + check + '; ROLLBACK;').stdout.strip()
        require(observed == 'f', 'Directory protection rejects ' + label)
    require(sql(check, runtime).stdout.strip() == 't', 'All rolled-back changes preserve the original runtime contract')


def verify_catalog_number_series(base, accounts, sql, require, lock_client, lock_env):
    verify_directory_protection(sql, require)
    call = client(base, accounts)

    def send(path, body, expected=200, account='a', method='POST'):
        return call(account, path, method=method, body=body, expected=expected, timeout=16)

    def tenant(account='a'):
        return '/' + send('', {'requestId': uid(), 'name': 'Synthetische Katalognummern'}, 201, account)['id']

    root, other = tenant(), tenant('b')
    tid = root[1:]
    catalog = root + '/catalog'
    series = catalog + '/number-series'
    directories = {kind: catalog + '/' + kind + 's' for kind in KINDS}
    makers, groups, products = (directories[k] for k in KINDS)
    transfer = root + '/transfers'

    def states(account='a'):
        return {s['kind']: s for s in call(account, series)}

    def numbers():
        current = states()
        return tuple(current[k]['next'] for k in KINDS)

    def config(kind, body, expected=200, account='a', path=series):
        return send(path + '/' + kind, body, expected, account, 'PUT')

    def check(kind, body, expected=200, account='a'):
        return send(series + '/' + kind + '/preview', body, expected, account)

    def apply(kind, body):
        result = check(kind, body)
        return config(kind, body | {'expectedNext': result['currentNext'], 'first': result['next'], 'confirmed': True})

    call(None, series, expected=401)
    call('b', series, expected=404)
    require(set(states()) == set(KINDS) and all(s['canChange'] and s['revision'] == 0 and
            s['mode'] == 'manual' and s['example'] is None for s in states().values()),
            'Only three independent internal directories start in compatible manual mode')
    for bad in [setting(mask='{NR}{NR}'), setting(mask='A-.*{NR}'), setting(mask='-X{NR}'),
                setting(mask='A' * 37 + '{NR}'), setting(width=13), setting(width=0), setting(start=0),
                setting(mode='other'), setting() | {'tenantId': other[1:]}]:
        check('product', bad, 400)
    check('variant', setting(), 400)
    legacy = {'number': 'x-0020', 'name': 'Original'}
    maker, group = (send(path, legacy) for path in (makers, groups))
    common = {'manufacturerId': maker['id'], 'groupId': group['id']}
    original = send(products, common | legacy | {'makerNumber': 'X-8010',
        'suppliers': [{'supplier': 'NW', 'number': 'X-9010'}]})
    for path in (makers, groups):
        send(path, legacy, 409)
        send(path, {'name': 'Ohne Nummer'}, 400)
    send(products, common | legacy | {'makerNumber': 'ZZ'}, 409)
    send(products, common | {'name': 'Fehlt', 'makerNumber': 'ZZ'}, 400)
    send(products, common | {'name': 'Extra Null', 'number': 'X-00900', 'makerNumber': 'X-8020'})
    send(catalog + '/variants/' + original['variants'][0]['id'] + '/labels',
         {'barcode': 'X-9020', 'qr': 'X-9021', 'serial': 'X-9022', 'batch': 'X-9023'})
    send(products + '/' + original['product']['id'] + '/variants',
         {'revision': 1, 'code': 'X-9030', 'name': 'Ausführung'})
    require(original['product']['number'] == maker['number'] == group['number'] == 'X-0020',
            'Original number is unique by type, with unchanged normalization and separate external keys')

    # Two actual company contexts with different access share the existing tenant product indexes.
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    org = root + '/organization/companies'
    company = {'legalForm': 'GmbH', 'seat': 'Kiel'}
    first = send(org, company | {'name': 'Nord', 'revision': 2})['selected']['id']
    second = send(org, company | {'name': 'Süd', 'revision': 3})['selected']['id']
    send(org + '/' + second + '/members/' + peer + '/fields',
         {'legalForm': 'hidden', 'seat': 'edit', 'revision': 4}, method='PUT')
    call('b', org + '/' + first, expected=404)
    require(call('b', org + '/' + second)['selected']['id'] == second, 'Peer only has access to the second company')
    matrix = root + '/permissions'
    member = call('a', matrix)['members'][0]['membershipId']

    def permit(revision, *rights):
        send(matrix + '/members/' + peer, {'membershipId': member, 'revision': revision, 'roleIds': [],
             'allow': list(rights), 'deny': []}, method='PUT')

    permit(0, 'catalog.products.read')
    require(all(not s['canChange'] for s in states('b').values()), 'A catalog reader cannot administer any counter')
    send(groups, legacy, 403, 'b')
    permit(1, 'catalog.products.read', 'catalog.products.edit')
    for kind in KINDS:
        check(kind, setting(), 403, 'b')
        config(kind, setting(), 403, 'b')
        lower = setting(mask='x-{nr}', start=1)
        plan = check(kind, lower)
        require(plan['next'] == plan['minimum'] == 21 and plan['currentNext'] == 1 and
                plan['example'] == 'X-0021' and states()[kind]['revision'] == 0,
                kind + ' preview honors exact originals only and reserves nothing')
        config(kind, lower, 400)
        unsafe = lower | {'confirmed': True, 'expectedNext': 1}
        config(kind, unsafe, 409)
        safe = unsafe | {'first': 21}
        config(kind, safe | {'reason': ' '}, 400)
        config(kind, safe | {'expectedNext': 20}, 409)
        config(kind, safe)
        config(kind, safe, 409)
        check(kind, lower, 409)
    require(numbers() == (21, 21, 21), 'Only the owner can explicitly confirm a safe nondecreasing start')

    # Concurrency, lost responses, input changes and a rollback after the root insert.
    originals = {}
    for kind, path in directories.items():
        data = automatic('Erste Vergabe')
        if kind == 'product':
            data |= common | {'makerNumber': 'EX-21'}
        for error in [{'requestId': None}, {'settingsRevision': None}, {'number': ''},
                      {'number': 'X-0021'}, {'requestId': str(UUID(int=0))}]:
            send(path, data | error, 400)
        send(path, data | {'settingsRevision': 0}, 409)
        with ThreadPoolExecutor(4) as pool:
            replies = list(pool.map(lambda _: send(path, data), range(4)))
        item = replies[0].get('product', replies[0])
        originals[kind] = (data, item)
        require(len({x.get('product', x)['id'] for x in replies}) == 1 and item['number'] == 'X-0021'
                and states()[kind]['next'] == 22, kind + ' allocates once across four simultaneous retries')
        send(path, data | {'name': 'Andere Eingabe'}, 409)
        send(path, data, 409, 'b')
    failed = common | automatic('Kollision') | {'makerNumber': 'EX-22'}
    send(products, failed | {'suppliers': original['suppliers']}, 409)
    send(products, failed | {'makerNumber': 'EX-21'}, 409)
    send(products, failed | {'groupId': uid()}, 404)
    require(numbers() == (22, 22, 22), 'Failed references, maker and supplier collisions roll back all counters')
    repaired = send(products, failed)
    require(repaired['product']['number'] == 'X-0022', 'Rolled back request can be corrected without consuming a number')

    def create(i):
        return send(products, common | automatic('Parallel ' + str(i)) | {'makerNumber': 'EXT-' + str(i)},
                    account='ab'[i % 2])['product']

    with ThreadPoolExecutor(8) as pool:
        rows = list(pool.map(create, range(20)))
    require(sorted(row['number'] for row in rows) == [f'X-{n:04}' for n in range(23, 43)] and
            len({row['id'] for row in rows}) == 20 and numbers() == (22, 22, 43),
            'Two independent editors allocate 20 consecutive products across company boundaries')
    changed = send(products + '/' + repaired['product']['id'], {'revision': 1, 'name': 'Aktueller Name'}, method='PUT')
    send(products + '/' + repaired['product']['id'], {'revision': 2, 'name': 'Neu', 'number': 'Z-1000'}, 400, method='PUT')
    require(send(products, failed) == changed and changed['product']['number'] == 'X-0022',
            'Lost-response retry returns the original identity and current view after later edits')
    with ThreadPoolExecutor(2) as pool:
        with hold_query(lock_client, lock_env, "SELECT 1 FROM catalog.product "
                        f"WHERE tenant_id='{tid}' AND id='{repaired['product']['id']}' FOR UPDATE") as pid:
            body = {'revision': 2, 'name': 'Neue Fassung', 'addSuppliers': [{'supplier': 'NW', 'number': 'NEW-22'}]}
            updating = pool.submit(send, products + '/' + repaired['product']['id'], body, method='PUT')
            await_row_locks(sql, pid, 1)
            replay = pool.submit(send, products, failed)
            await_row_locks(sql, pid, 2)
        require(replay.result() == updating.result() and replay.result()['suppliers'] == body['addSuppliers'],
                'Replay queued behind an update reads a consistent product revision and supplier details')

    # A ticket binds exactly the original file, counts, configured editions and both sides of each floor.
    preview, commit = transfer + '/preview', transfer + '/commit'
    file = csv_file('X-0100;Originalbogen;X-0200;Nordwerk;X-9100;X-0300;Bögen',
                    'X-0099;Anderer Bogen;X-0201;Südwerk;X-9100;X-0300;Bögen')
    send(preview, file, 403, 'b')
    review = send(preview, file)
    counters = review['catalogContinuations']
    require([(r['kind'], r['revision'], r['currentNext'], r['proposedNext']) for r in counters] ==
            [('manufacturer', 1, 22, 202), ('group', 1, 22, 301), ('product', 1, 43, 101)]
            and numbers() == (22, 22, 43), 'Confirmed-file preview protects three independent continuations without writes')
    stale = confirmed(file, review)
    send(commit, stale | {'confirmed': False}, 400)
    send(commit, stale | {'ticket': stale['ticket'] + 'X'}, 409)
    send(commit, stale | {'file': csv_file('X-0100;Anders;X-0200;Nordwerk;X-9100;X-0300;Bögen')}, 409)
    create(20)
    send(commit, stale, 409)
    fresh = send(preview, file)
    next_group = apply('group', setting(revision=1))
    require(next_group['revision'] == 2 and next_group['next'] == 22,
            'Changing only a group edition keeps its current floor')
    send(commit, confirmed(file, fresh), 409)
    require(numbers() == (22, 22, 44), 'An intervening number or edition invalidates unchanged file counts')
    command = confirmed(file, send(preview, file))
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: send(commit, command, None), range(2)))
    require(sorted(results) == [200, 409] and numbers() == (202, 301, 101),
            'Two concurrent confirmations write one complete set of products, manufacturers and groups')
    repeat = send(preview, file)
    require(repeat['counts']['matched'] == 2 and repeat['counts']['created'] == 0 and
            send(commit, confirmed(file, repeat))['committed'] and numbers() == (202, 301, 101),
            'Reimport matches the original manufacturer pairs without replacing or renumbering rows')

    def find(number, expected=200):
        return send(products + '/find', {'kind': 'internal', 'number': number}, expected)

    imported = find('X-0100')
    require(imported['makerNumber'] == 'X-9100' and imported['manufacturer']['number'] == 'X-0200' and
            imported['group']['number'] == 'X-0300' and find('X-0099')['manufacturer']['number'] == 'X-0201',
            'Original product, group and manufacturer identities survive confirmed import')
    for conflict in ['X-0100;Geändert;X-0200;Nordwerk;X-9100;X-0300;Bögen',
                     'X-0700;Originalbogen;X-0200;Nordwerk;X-9100;X-0300;Bögen',
                     'X-0700;Neu;X-0200;Falscher Name;X-9200;X-0300;Bögen']:
        bad = send(preview, csv_file('X-0600;Neu;X-0600;Westwerk;X-9500;X-0600;Rohre', conflict))
        require(not bad['ticket'] and bad['issues'] and numbers() == (202, 301, 101),
                'A conflicting key, external identity or directory blocks the entire file')
    find('X-0600', 404)
    require(find('X-0100') == imported, 'Rejected import leaves the original product unchanged')

    # Supplier feeds keep their established original internal key. Only newly created products
    # move this counter. A price update that resolves an external supplier number never does.
    address = {'name': 'Nordwerk', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
               'country': 'de', 'email': 'lager@example.invalid', 'active': True}
    supplier = send(root + '/purchasing/suppliers', {'number': 'NW', 'details': address})
    terms = common | {'supplierId': supplier['id'], 'validFrom': '2026-12-19'}
    v4 = (SAMPLES / 'datanorm-4.001').read_bytes()
    xml = (SAMPLES / 'bmecat-12.xml').read_bytes()
    for profile, data, key, maker_number, expected_next in [
        ('datanorm', v4.replace(b'DN-401', b'X-0401').replace(b'DN-402', b'X-0402'), 'X-0401', 'X-0401', 403),
        ('eldanorm', eldanorm().replace(b'EL-12 ', b'X-0500'), 'X-0500', 'DS-12', 501),
        ('bmecat', xml.replace(b'BM-210', b'X-0610').replace(b'BM-211', b'X-0611')
         .replace(b'EV-210', b'X-8800'), 'X-0610', 'X-8800', 612)
    ]:
        feed = transfer + '/' + profile
        source = terms | {'content': b64encode(data).decode()}
        if profile == 'datanorm':
            source['listDiscount'] = '5'
        before = numbers()
        proposed = send(feed + '/preview', source)
        require(proposed['ticket'] and proposed['review']['numberContinuation'] ==
                {'kind': 'product', 'revision': 1, 'currentNext': before[2], 'proposedNext': expected_next} and
                before == numbers(), profile + ' protects an exact product continuation in the existing review')
        create(expected_next)
        send(feed + '/commit', confirmed(source, proposed), 409)
        find(key, 404)
        fresh = send(feed + '/preview', source)
        result = send(feed + '/commit', confirmed(source, fresh))
        found = find(key)
        require(result['committed'] and found['makerNumber'] == maker_number and
                found['suppliers'] == [{'supplier': 'NW', 'number': key}] and numbers() == (202, 301, expected_next)
                and not send(feed + '/preview', source)['ticket'], profile + ' preserves all identities exactly once')
    only_price = b'\n'.join([v4.splitlines()[0], b'A;N;X-9010;00;Preis;;2;0;STK;100;;100;;'])
    source = terms | {'content': b64encode(only_price).decode()}
    feed = transfer + '/datanorm'
    proposed = send(feed + '/preview', source)
    require(proposed['ticket'] and 'numberContinuation' not in proposed['review'] and
            send(feed + '/commit', confirmed(source, proposed))['committed'] and
            find('X-0020')['makerNumber'] == 'X-8010' and numbers() == (202, 301, 612),
            'Price-only external supplier number X-9010 never advances the internal counter')

    # A full transaction started before a configuration commits must see a conflict, even if the
    # only changed series belongs to a referenced (not newly inserted) manufacturer.
    race = csv_file('X-0680;Rohling;X-0020;Original;EX-RACE;X-0020;Original')
    ticket = confirmed(race, send(preview, race))
    change = setting(1, start=202) | {'confirmed': True, 'expectedNext': 202}
    with ThreadPoolExecutor(2) as pool:
        with directory_lock(lock_client, lock_env, tid, 'manufacturer'):
            transaction = pool.submit(config, 'manufacturer', change)
            await_writers(sql, tid, 'manufacturer', 1)
            importing = pool.submit(send, commit, ticket, None)
            await_writers(sql, tid, 'manufacturer', 2)
        require(transaction.result()['revision'] == 2 and importing.result() == 409 and numbers() == (202, 301, 612),
                'A queued serializable import cannot use stale evidence for a referenced manufacturer')
    find('X-0680', 404)
    with directory_lock(lock_client, lock_env, tid, 'product'):
        send(products, common | automatic('Gesperrt') | {'makerNumber': 'LOCK'}, 409)
        require(send(makers, automatic('Frei', 2))['number'] == 'X-0202' and numbers() == (203, 301, 612),
                'An occupied product counter fails closed on timeout while another type remains usable')
    with hold_query(lock_client, lock_env, "SELECT 1 FROM catalog.directory_series_floor "
                    f"WHERE tenant_id='{tid}' AND kind='product' FOR UPDATE"):
        save = send(products, common | automatic('Zeilensperre') | {'makerNumber': 'BLOCKED'}, None)
        require(save == 409, 'A trigger blocked on a floor row maps its wrapped timeout to conflict')
        send(commit, confirmed(race, send(preview, race)), 409)
    require(numbers() == (203, 301, 612), 'Timed-out import and insert leave all original floors untouched')
    find('X-0680', 404)

    # Manual is an explicit choice for each type. Changed masks and over-padding must never lower a floor.
    for kind in KINDS:
        revision = states()[kind]['revision']
        before = states()[kind]['next']
        manual = apply(kind, setting(revision=revision, mode='manual'))
        data, item = originals[kind]
        retry = send(directories[kind], data)
        require(manual['next'] == before and retry.get('product', retry)['id'] == item['id'],
                kind + ' retries remain idempotent after a mode change')
        values = {'name': 'Manuell'}
        if kind == 'product':
            values |= common | {'makerNumber': 'MANUAL'}
        send(directories[kind], values, 400)
        for previous in ['X-0020', 'X-0021']:
            send(directories[kind], values | {'number': previous}, 409)
        send(directories[kind], values | {'number': 'X-0800'})
        plan = check(kind, setting(revision + 1, 'Y.{NR}/2', 2, 1))
        require(plan['next'] == plan['minimum'] == 801 and plan['example'] == 'Y.801/2',
                kind + ' manual allocation advances the next automatic number, even across a new pattern')
        apply(kind, setting(revision + 1, 'Y.{NR}/2', 2))
        value = automatic('Neues Muster', revision + 2)
        if kind == 'product':
            value |= common | {'makerNumber': 'FORM'}
        result = send(directories[kind], value)
        require(result.get('product', result)['number'] == 'Y.801/2', kind + ' automatically resumes without a reset')
    require(numbers() == (802, 802, 802) and find('X-0100') == imported, 'Neither mode nor mask changes historical items')

    # Distinct tenant and unconfigured series. A first configuration racing an old proof with no
    # continuation must also be detected when the corresponding floor row did not exist at preview.
    other_catalog = other + '/catalog'
    other_series = other_catalog + '/number-series'
    other_transfer = other + '/transfers'
    other_file = csv_file('X-0020;Produkt;X-0020;Original;EX-99;X-0020;Original')
    old = send(other_transfer + '/preview', other_file, account='b')
    require(old['ticket'] and not old.get('catalogContinuations'), 'Unconfigured legacy preview has no new proof fields')
    first_config = setting(start=10) | {'confirmed': True, 'expectedNext': 1}
    with ThreadPoolExecutor(2) as pool:
        with directory_lock(lock_client, lock_env, other[1:], 'manufacturer'):
            transaction = pool.submit(config, 'manufacturer', first_config, 200, 'b', other_series)
            await_writers(sql, other[1:], 'manufacturer', 1)
            importing = pool.submit(send, other_transfer + '/commit', confirmed(other_file, old), None, 'b')
            await_writers(sql, other[1:], 'manufacturer', 2)
        require(transaction.result()['revision'] == 1 and importing.result() == 409,
                'A first configuration invalidates an already queued legacy import')
    fresh = send(other_transfer + '/preview', other_file, account='b')
    require(send(other_transfer + '/commit', confirmed(other_file, fresh), account='b')['counts']['created'] == 1
            and numbers() == (802, 802, 802), 'A separate tenant can import identical internal numbers')
    last = 999999999999
    config('group', setting(mask='{NR}', width=12, start=last) | {'confirmed': True, 'expectedNext': 1},
           account='b', path=other_series)
    command = automatic('Letzte Gruppe')
    final = send(other_catalog + '/groups', command, account='b')
    send(other_catalog + '/groups', automatic('Erschöpft'), 409, 'b')
    require(final['number'] == str(last) and send(other_catalog + '/groups', command, account='b') == final,
            'Last legal sequence succeeds once and replays after exhaustion without wrapping')
    exhausted = setting(1, '{NR}', 12, last + 1, 'manual') | {'confirmed': True, 'expectedNext': last + 1}
    config('group', exhausted, account='b', path=other_series)
    send(other_catalog + '/groups', {'number': 'FREI', 'name': 'Manuell'}, account='b')
    config('group', exhausted | {'revision': 2, 'mode': 'automatic', 'first': 1}, 409, 'b', other_series)
    require(numbers() == (802, 802, 802), 'Unrelated tenant exhaustion is isolated and irreversible')

    # Exercise the actual runtime role rather than simulating authorization with owner SQL.
    owner = call('a')['userId']
    membership = sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{tid}' AND user_id='{owner}'").stdout.strip()
    runtime = 'craftos_host_runtime'

    def scope(action='direct', actor=owner, member_id=membership, target=tid):
        context = (('tenant_id', target), ('actor_id', actor), ('membership_id', member_id),
                   ('operation', 'catalog.edit'), ('directory_action', action))
        return 'BEGIN; ' + ''.join(f"SET LOCAL craftos.{key}='{item}'; " for key, item in context if item is not None)

    def value(statement, role=runtime):
        return sql(statement, role).stdout.strip().splitlines()[-1]

    def denied(statement, expected='42501'):
        # With ON_ERROR_STOP, only a SQL script error exits psql with code 3.
        # A connection, syntax or constraint error must never pass as an RLS denial.
        result = sql('\\set VERBOSITY sqlstate\n' + statement + '; ROLLBACK;', runtime, allow_error=True)
        return result.returncode == 3 and result.stderr.rstrip().endswith(' ' + expected)

    maximum = f"SELECT catalog.directory_maximum('{tid}','product','X-{{NR}}',4)"
    nil = str(UUID(int=0))
    # Each statement uses a fresh runtime session. None omits that setting entirely.
    for field in ('actor', 'member_id', 'target'):
        for label, item in (('absent', None), ('empty', ''), ('nil', nil), ('invalid', 'not-a-uuid')):
            require(denied(scope('configure', **{field: item}) + maximum),
                    f'Configure requires a valid {field} context ({label})')
    require(denied(scope('configure', target=other[1:]) + maximum) and
            denied(scope('configure', target=nil) + f"SELECT catalog.directory_maximum('{nil}','product','X-{{NR}}',4)") and
            denied(scope('configure') + "SELECT catalog.directory_maximum(NULL,'product','X-{NR}',4)"),
            'Configure requires the exact nonempty tenant')
    require(value(scope('configure') + maximum) == '800',
            'Configure reads the current tenant maximum for the original mask')
    for field, args in (('category', "NULL,'X-{NR}',4"), ('mask', "'product',NULL,4"),
                        ('width', "'product','X-{NR}',NULL")):
        nullable = f"SELECT catalog.directory_maximum('{tid}',{args}) IS NULL"
        require(value(scope('configure') + nullable) == 't',
                f'Configure preserves NULL {field} in a valid scope')
        require(denied(scope('configure', actor=None) + nullable) and
                denied(scope('configure') + f"SELECT catalog.directory_maximum(NULL,{args})"),
                f'NULL {field} cannot bypass actor or tenant validation')

    require(value('SELECT count(tenant_id) FROM catalog.directory_series_floor') == '0' and
            value(scope(actor='') + 'SELECT count(tenant_id) FROM catalog.directory_series_floor') == '0' and
            value(scope(member_id='') + 'SELECT count(tenant_id) FROM catalog.directory_series_edition') == '0' and
            value(scope('') + 'SELECT count(tenant_id) FROM catalog.directory_series_floor') == '0' and
            value(scope() + f"SELECT count(tenant_id) FROM catalog.directory_series_floor WHERE tenant_id='{other[1:]}'") == '0'
            and value(scope() + 'SELECT count(tenant_id) FROM catalog.directory_series_floor') == '3',
            'Forced RLS requires the current tenant, actor, membership and action for all three floors')
    def bound(request=failed['requestId'], kind='product', **context):
        return (scope(**context) + f"SET LOCAL craftos.directory_kind='{kind}'; "
                f"SET LOCAL craftos.directory_request='{request}'; ")

    receipts = 'SELECT count(request_id) FROM catalog.directory_create_receipt'
    require(value(bound() + receipts) == '1' and
            value(bound() + "SELECT subject_id FROM catalog.directory_create_receipt") == repaired['product']['id'] and
            all(value(context + receipts) == '0' for context in (
                scope(), bound(request=''), bound(request=uid()), bound(kind=''), bound(kind='manufacturer'),
                bound(actor=peer), bound(member_id=uid()), bound(target=other[1:]),
                bound(action='import'), bound(action='feed'))) and
            send(products, failed)['product']['id'] == repaired['product']['id'],
            'Only the exact direct request, type, actor, membership and tenant expose one receipt and replay its ID')
    require(all(denied(scope() + query) for query in [
        'SELECT reason FROM catalog.directory_series_edition', 'SELECT number FROM catalog.directory_number_assignment',
        'SELECT actor_id FROM catalog.directory_create_receipt', 'DELETE FROM catalog.directory_series_floor',
        'UPDATE catalog.directory_number_assignment SET number=number',
        'UPDATE catalog.directory_series_edition SET pattern=pattern',
        'UPDATE catalog.directory_create_receipt SET digest=digest',
        'UPDATE catalog.product SET number=number', 'UPDATE catalog.manufacturer SET number=number',
        'UPDATE catalog.article_group SET number=number',
        'DELETE FROM catalog.product', 'DELETE FROM catalog.manufacturer', 'DELETE FROM catalog.article_group']),
        'Runtime cannot list history, read change reasons, alter claims, rename roots or remove originals')
    require(all(value(scope(action) + "SELECT next FROM catalog.directory_series_floor WHERE kind='product' FOR UPDATE")
                == '802' for action in ('import', 'feed')) and
            all(denied(scope(action) + f"UPDATE catalog.directory_series_floor SET {change} WHERE kind='product'")
                for action in ('import', 'feed') for change in ('next=1', 'next=900', 'revision=revision')) and
            all(value(scope(action) + "WITH changed AS (UPDATE catalog.directory_series_floor SET next=900 "
                      "WHERE kind='product' RETURNING next) SELECT count(*) FROM changed") == '0'
                for action in ('direct', 'configure')) and numbers() == (802, 802, 802),
            'Import and feed can lock the current floor, but no direct statement can advance or rewind it')
    require(denied(scope() + "INSERT INTO catalog.directory_number_assignment "
                   "(tenant_id,kind,number,product_id,origin,actor_id,membership_id) "
                   f"VALUES ('{tid}','product','FORGED','{imported['product']['id']}','manual','{owner}','{membership}')") and
            denied(scope() + "INSERT INTO catalog.directory_create_receipt "
                   "(tenant_id,kind,request_id,subject_id,actor_id,membership_id,digest) "
                   f"VALUES ('{tid}','product','{uid()}','{imported['product']['id']}','{owner}','{membership}',repeat('F',64))"),
            'Even an in-scope writer cannot fabricate assignments or invent receipts')
    raw = ("INSERT INTO catalog.manufacturer(tenant_id,id,number,name) "
           f"VALUES ('{tid}','{uid()}','Y.809/2','Falsch')")
    attempt = uid()
    valid = f"SET LOCAL craftos.directory_digest='{'A' * 64}'; " + raw.replace('Y.809/2', 'Y.802/2')
    require(denied(bound(attempt, 'product') + valid) and
            value(bound(attempt, 'manufacturer') + valid + '; ' + receipts) == '1' and
            numbers() == (802, 802, 802),
            'The same rolled-back trigger insert requires the exact receipt type before recording a retry')
    require(denied(scope('') + raw) and denied(scope('feed') + raw) and
            denied(bound(attempt, 'manufacturer') +
                   f"SET LOCAL craftos.directory_digest='{'A' * 64}'; " + raw, '40001') and
            denied(scope('configure') + f"SELECT catalog.directory_maximum('{other[1:]}','product','X-{{NR}}',4)"),
            'Missing scope, wrong path, skipped automatic number and foreign maximum are rejected')
    require(value("SELECT catalog.runtime_grants_ok()") == 't' and all(
        value('BEGIN; ' + ddl + '; SELECT catalog.runtime_grants_ok()', 'postgres') == 'f' for ddl in [
            'GRANT SELECT(reason) ON catalog.directory_series_edition TO craftos_host_runtime',
            'REVOKE INSERT(digest) ON catalog.directory_create_receipt FROM craftos_host_runtime',
            'REVOKE EXECUTE ON FUNCTION catalog.directory_maximum(uuid,text,text,integer) FROM craftos_host_runtime',
            'ALTER TABLE catalog.directory_series_edition ALTER COLUMN occurred_at SET DEFAULT now()',
            'ALTER TABLE catalog.directory_number_assignment ALTER COLUMN subject_id DROP EXPRESSION',
            'ALTER POLICY receipt_read ON catalog.directory_create_receipt USING (true)',
            'ALTER POLICY receipt_request ON catalog.directory_create_receipt USING (true)',
            'ALTER POLICY receipt_request ON catalog.directory_create_receipt WITH CHECK (true)',
            'ALTER TRIGGER directory_product_record ON catalog.product RENAME TO changed_record',
            'ALTER TABLE catalog.directory_series_edition NO FORCE ROW LEVEL SECURITY'
        ]) and value("SELECT catalog.runtime_grants_ok()") == 't',
        'Readiness detects extra and missing privileges, weakened RLS or a changed trigger in rolled-back transactions')
    require(value(f"SELECT count(*) FROM catalog.directory_number_assignment WHERE tenant_id='{tid}' "
                  "AND origin='feed'", 'postgres') == '5' and
            value(f"SELECT count(*) FROM catalog.directory_number_assignment WHERE tenant_id='{tid}' "
                  "AND origin='import'", 'postgres') == '5' and
            value(f"SELECT count(*) FROM catalog.directory_series_edition WHERE tenant_id='{tid}' "
                  "AND length(reason)>0", 'postgres') == '11' and numbers() == (802, 802, 802),
            'All original imported rows have one immutable claim and each setting has an attributable edition')

    peer_request = automatic('Erneute Mitgliedschaft', states()['manufacturer']['revision'])
    first = send(makers, peer_request, account='b')
    require(send(makers, peer_request, account='b') == first, 'An authorized editor can retry their own request')
    path = root + '/members/' + peer + '?revision='
    removed = call('a', path + str(call('a', root)['revision']), method='DELETE')
    send(makers, peer_request, 404, 'b')
    call('a', path + str(removed['revision']), method='PUT')
    current = call('a', matrix)
    replacement = current['members'][0]
    require(replacement['membershipId'] != member, 'Rejoining issues a new membership')
    member = replacement['membershipId']
    permit(current['revision'], 'catalog.products.read', 'catalog.products.edit')
    send(makers, peer_request, 409, 'b')
    require(numbers() == (803, 802, 802), 'A new membership cannot use another membership’s original receipt')

    # A serializable writer reads the catalog and rewrites an unchanged matched row while the
    # HTTP import waits with its older snapshot. PostgreSQL then detects a dependency cycle on
    # insertion. Replaying a fully verified, unchanged proof once must create exactly one row.
    def concurrent_write(existing):
        transaction = scope().replace('BEGIN;', 'BEGIN ISOLATION LEVEL SERIALIZABLE;')
        sql(transaction + f"SELECT count(*) FROM catalog.product WHERE tenant_id='{tid}'; "
            f"UPDATE catalog.product SET name=name WHERE tenant_id='{tid}' AND number='{existing}'; COMMIT;", runtime)

    def overlap(path, file, kind, existing, rename=None):
        proof = confirmed(file, send(path + '/preview', file))
        with ThreadPoolExecutor(1) as pool:
            with directory_lock(lock_client, lock_env, tid, kind):
                result = pool.submit(send, path + '/commit', proof, 409 if rename else 200)
                await_writers(sql, tid, kind, 1)
                concurrent_write(existing)
                if rename:
                    subject = find(existing)['product']
                    send(products + '/' + subject['id'], {'revision': subject['revision'], 'name': rename}, method='PUT')
            report = result.result()
            if not rename:
                require(report['committed'], kind + ' import retries an aborted serializable write after revalidation')
        send(path + '/commit', proof, 409)

    overlap(transfer, csv_file('X-0100;Originalbogen;X-0200;Nordwerk;X-9100;X-0300;Bögen',
                              'Y.900/2;Weitere Übernahme;X-0200;Nordwerk;EX-900;X-0300;Bögen'), 'manufacturer', 'X-0100')
    require(find('Y.900/2')['makerNumber'] == 'EX-900' and numbers() == (803, 802, 901),
            'Retried CSV stores one article and advances its floor once')
    data = v4.replace(b'DN-401', b'X-0401').replace(b'DN-402', b'Y.951/2')
    overlap(transfer + '/datanorm', terms | {'content': b64encode(data).decode(), 'listDiscount': '5'},
            'product', 'X-0401')
    require(find('Y.951/2')['suppliers'] == [{'supplier': 'NW', 'number': 'Y.951/2'}]
            and numbers() == (803, 802, 952), 'Retried DATANORM stores the original supplier number and a single floor')
    overlap(transfer, csv_file('X-0100;Originalbogen;X-0200;Nordwerk;X-9100;X-0300;Bögen',
                              'Y.980/2;Nicht übernehmen;X-0200;Nordwerk;EX-980;X-0300;Bögen'),
            'manufacturer', 'X-0100', rename='Geprüfter neuer Name')
    find('Y.980/2', 404)
    require(find('X-0100')['product']['name'] == 'Geprüfter neuer Name' and numbers() == (803, 802, 952),
            'A changed matched article invalidates the retried proof without creating the other row or advancing the floor')

    # Queue another lock holder directly behind the first HTTP attempt. Once the first
    # transaction aborts, its single retry must also take the lock and encounter a new conflict.
    retry_file = csv_file('Y.900/2;Weitere Übernahme;X-0200;Nordwerk;EX-900;X-0300;Bögen',
                          'Y.990/2;Zweifacher Abbruch;X-0200;Nordwerk;EX-990;X-0300;Bögen')
    proof = confirmed(retry_file, send(preview, retry_file))

    def block_retry():
        with directory_lock(lock_client, lock_env, tid, 'manufacturer'):
            await_writers(sql, tid, 'manufacturer', 1)
            concurrent_write('Y.900/2')

    with ThreadPoolExecutor(2) as pool:
        with directory_lock(lock_client, lock_env, tid, 'manufacturer'):
            writing = pool.submit(send, commit, proof, None)
            await_writers(sql, tid, 'manufacturer', 1)
            waiter = pool.submit(block_retry)
            await_writers(sql, tid, 'manufacturer', 2)
            concurrent_write('Y.900/2')
        waiter.result()
        require(writing.result() == 409 and numbers() == (803, 802, 952),
                'Two forced serialization failures exhaust the single retry without advancing any floor')
    find('Y.990/2', 404)
    require(send(commit, proof)['counts']['created'] == 1 and numbers() == (803, 802, 991),
            'The same evidence remains valid for an explicit new request after two complete rollbacks')

    for kind in ('json', 'xlsx'):
        target = tenant()
        directory, files = target + '/catalog', target + '/transfers'
        path = directory + '/number-series'
        for category, prefix, start in [('manufacturer', 'H', 11), ('product', 'P', 21)]:
            config(category, setting(mask=prefix + '-{NR}', start=start) | {'expectedNext': 1, 'confirmed': True},
                   path=path)
        row = ['P-0200', 'Bogen & Stück', 'H-0120', 'Hütte', 'P-9999', 'G-0070', 'Bögen']
        original_file = article_file(kind, row)
        initial = send(files + '/preview', original_file)
        expected = [{'kind': 'manufacturer', 'revision': 1, 'currentNext': 11, 'proposedNext': 121},
                    {'kind': 'product', 'revision': 1, 'currentNext': 21, 'proposedNext': 201}]
        require(initial['catalogContinuations'] == expected and initial['counts']['created'] == 1,
                kind + ' preview binds just the two configured series and ignores the external SKU')
        stale = confirmed(original_file, initial)
        send(files + '/commit', stale | {'file': article_file(kind, row[:-1] + ['Andere Gruppe'])}, 409)
        if kind == 'json':
            send(directory + '/manufacturers', automatic('Zwischenstand'))
            expected[0]['currentNext'] = 12
        else:
            config('product', setting(revision=1, mask='P-{NR}', start=21) |
                   {'expectedNext': 21, 'confirmed': True}, path=path)
            expected[1]['revision'] = 2
        send(files + '/commit', stale, 409)
        lookup = {'kind': 'internal', 'number': row[0]}
        send(directory + '/products/find', lookup, 404)
        latest = send(files + '/preview', original_file)
        require(latest['counts'] == initial['counts'] and latest['catalogContinuations'] == expected,
                kind + ' rejects modified bytes and a stale counter or edition without partial creation')
        valid = confirmed(original_file, latest)
        outcome = send(files + '/commit', valid)
        send(files + '/commit', valid, 409)
        saved = send(directory + '/products/find', lookup)
        require(outcome['committed'] and outcome['catalogContinuations'] == expected and
                [saved['product']['number'], saved['product']['name'], saved['manufacturer']['number'],
                 saved['manufacturer']['name'], saved['makerNumber'], saved['group']['number'], saved['group']['name']] == row
                and {s['kind']: s['next'] for s in call('a', path)} == {'manufacturer': 121, 'product': 201, 'group': 1},
                kind + ' confirms the original pair once and advances only the two configured counters')
