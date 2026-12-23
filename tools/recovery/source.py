"""Consistent, read-only capture of a rootless CraftOS development installation."""
import contextlib
import json
import os
import re
import subprocess
import tempfile
import time
from urllib.parse import quote
from xml.etree import ElementTree

from .vault import LIMIT, check, digest, encode, pack, private_directory, read_file

PODMAN = ['podman', '--remote=false']
SCHEMAS = ('craftos_host', 'tenancy', 'identity', 'crm', 'sales', 'billing', 'inventory', 'personnel', 'scheduling', 'time_tracking', 'payroll', 'purchasing', 'projects', 'communication', 'portal', 'catalog', 'documents', 'assets')


def command(args, *, data=None, env=None, timeout=90):
    completed = subprocess.run(args, input=data, capture_output=True, timeout=timeout, env=env)
    check(completed.returncode == 0, 'Dienstaufruf fehlgeschlagen: ' + args[0])
    return completed.stdout


def project(root):
    return 'craftos-dev-' + digest(os.fsencode(root.resolve()))[:16]


def container(root, service):
    match = command([*PODMAN, 'ps', '-q', '--filter', 'label=com.docker.compose.project=' + project(root),
                     '--filter', 'label=com.docker.compose.service=' + service]).decode().strip()
    check(re.fullmatch('[a-f0-9]{12,64}', match), 'Lokaler Dienst fehlt oder ist nicht eindeutig.')
    return match


def port(instance, number):
    value = command([*PODMAN, 'port', instance, str(number) + '/tcp']).decode().strip()
    found = re.fullmatch(r'127\.0\.0\.1:(\d{1,5})', value)
    check(found, 'Dienst ist nicht ausschließlich lokal erreichbar.')
    return found[1]


def database(root):
    return [*PODMAN, 'exec', '-i', '--user', 'postgres', container(root, 'postgres')]


def sql(db, text):
    return command([*db, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres',
                    '-d', 'craftos', '-f', '-'], data=text.encode()).decode().strip()


def tables(db):
    schemas = ", ".join(f"'{schema}'" for schema in SCHEMAS)
    result = sql(db, f"""
        SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
        WHERE n.nspname IN ({schemas}) AND c.relkind='r' ORDER BY 1;
    """).splitlines()
    check({'tenancy.tenant', 'tenancy.company_document', 'identity.account', 'identity.privacy_receipt',
           'identity.offline_revision',
           'crm.customer', 'crm.contact', 'crm.customer_contact', 'crm.customer_merge', 'crm.import_link', 'crm.change_log',
           'crm.address', 'crm.selected_address', 'crm.customer_party',
           'crm.property', 'crm.structure_node', 'crm.property_assignment',
           'crm.number_series_edition', 'crm.number_series_floor', 'crm.customer_number_claim', 'crm.property_number_claim', 'crm.property_create_receipt',
           'crm.conversation_note', 'crm.price_group', 'crm.group_selection', 'crm.customer_rate',
           'crm.opportunity', 'crm.customer_rating', 'crm.credit_permission', 'inventory.stock_account', 'inventory.stock_policy', 'inventory.stock_entry',
           'inventory.warehouse', 'inventory.storage_location', 'inventory.storage_bin', 'inventory.warehouse_grant', 'inventory.bin_permit', 'inventory.material_safety',
           'inventory.tracking_rule', 'inventory.entry_price', 'inventory.material_order', 'inventory.material_return', 'inventory.material_hold', 'inventory.stock_count',
           'personnel.employee', 'personnel.employee_revision',
           'time_tracking.timesheet', 'time_tracking.time_entry', 'time_tracking.stamp_case',
           'time_tracking.stamp_event', 'time_tracking.stamp_resolution',
           'time_tracking.mobile_attendance_conflict_claim', 'time_tracking.mobile_attendance_receipt',
           'time_tracking.period_submission', 'time_tracking.period_source', 'time_tracking.period_decision',
           'time_tracking.period_projection', 'time_tracking.period_delivery', 'time_tracking.period_attempt',
           'time_tracking.period_ack', 'time_tracking.period_transfer_seal_pin',
           'time_tracking.period_transfer_approval_pin', 'time_tracking.period_transfer_receipt_pin', 'payroll.inbox_position', 'payroll.period_receipt',
           'projects.inbox_position', 'projects.period_receipt',
           'scheduling.appointment', 'scheduling.test_envelope',
           'scheduling.resource_pool', 'scheduling.allocation', 'scheduling.resource_use', 'scheduling.weather_report',
           'scheduling.mobile_order_assignment', 'scheduling.calendar_link', 'scheduling.calendar_outbox',
           'purchasing.supplier', 'purchasing.supplier_revision', 'purchasing.supplier_review', 'purchasing.supplier_contract', 'purchasing.authority_level', 'purchasing.purchase_demand', 'purchasing.purchase_order', 'purchasing.purchase_origin', 'purchasing.purchase_step', 'purchasing.purchase_envelope', 'purchasing.delivery_promise', 'purchasing.goods_receipt', 'purchasing.goods_decision', 'purchasing.supplier_claim', 'purchasing.claim_step', 'purchasing.invoice_match', 'billing.company_rule', 'billing.recipient_route', 'billing.invoice_step', 'billing.issued_invoice', 'billing.dispatch_attempt', 'billing.test_envelope', 'billing.payment_entry', 'billing.electronic_copy', 'billing.incoming_invoice', 'billing.purchase_handoff', 'billing.payment_activity', 'sales.cost_policy', 'sales.calculation', 'sales.estimate', 'sales.quote_revision', 'sales.quote_release', 'sales.quote_decision', 'sales.gaeb_draft', 'projects.customer_order', 'projects.order_origin', 'projects.order_series', 'projects.number_assignment', 'projects.order_letter', 'projects.contract_entry', 'projects.order_deed',
           'communication.customer_message', 'communication.internal_task', 'communication.task_completion', 'portal.case_grant', 'portal.case_rating', 'portal.order_confirmation',
           'catalog.manufacturer', 'catalog.article_group', 'catalog.feature', 'catalog.product',
           'catalog.feature_value', 'catalog.supplier_number', 'catalog.variant', 'catalog.substitute',
           'catalog.tracking_label', 'catalog.change_log', 'documents.article_file',
           'catalog.price_basis', 'catalog.pack_unit', 'catalog.price_import', 'catalog.price_edition',
           'catalog.assembly_head', 'catalog.assembly_version', 'catalog.assembly_part', 'catalog.time_sample',
           'projects.project', 'projects.project_revision', 'documents.document_record', 'documents.file_version', 'documents.quarantine', 'documents.file_index', 'documents.review_notice', 'documents.recognized_text',
           'documents.form_edition', 'documents.form_field', 'documents.search_segment',
           'documents.mobile_media_reservation', 'documents.mobile_media_receipt',
           'assets.equipment', 'assets.spare_position', 'assets.component_change',
           'craftos_host.capability'} <= set(result)
          and all(name.partition('.')[0] in SCHEMAS and re.fullmatch(r'[a-z_][a-z0-9_]*', name.partition('.')[2])
                  for name in result),
          'Unerwartetes oder unvollständiges Datenbankschema.')
    check(sql(db, """
        SET ROLE craftos_documents_owner;
        SELECT documents.mobile_media_private_ok();
        RESET ROLE;
    """) == 't', 'Geschützter Medienvertrag der Sicherung weicht ab.')
    return result


@contextlib.contextmanager
def barrier(db, names):
    # SHARE remains compatible with pg_dump, but stops changes in all captured business tables.
    with subprocess.Popen([*db, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres', '-d', 'craftos'],
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True) as session:
        try:
            session.stdin.write("BEGIN; SET LOCAL lock_timeout='5s'; SET LOCAL idle_in_transaction_session_timeout='180s'; "
                                + "LOCK TABLE " + ','.join(names) + " IN SHARE MODE; SELECT 'locked';\n")
            session.stdin.flush()
            check(session.stdout.readline().strip() == 'locked', 'Schreibsperre nicht verfügbar.')
            yield
            session.stdin.write("SELECT 'held'; ROLLBACK;\n")
            session.stdin.flush()
            check(session.stdout.readline().strip() == 'held', 'Schreibsperre nicht durchgehend gehalten.')
        finally:
            session.stdin.close()
            try:
                session.wait(timeout=10)
            except subprocess.TimeoutExpired:
                session.kill()
                session.wait()


def fingerprints(db, names):
    statements = ["SET TIME ZONE 'UTC';"]
    for name in names:
        statements.append(f"""SELECT count(*), encode(sha256(convert_to(coalesce(
            jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text COLLATE "C")::text, '[]'), 'UTF8')), 'hex')
            FROM {name} t;""")
    return dict(zip(names, sql(db, '\n'.join(statements)).splitlines(), strict=True))


def valid_key(key):
    return (0 < len(key.encode()) <= 1024 and '\\' not in key and not set(key.split('/')) & {'', '.', '..'}
            and all(c.isprintable() for c in key))


class Objects:
    def __init__(self, root):
        state = root / '.craftos-dev'
        private_directory(state)
        info = json.loads(read_file(state / 's3.json'))['identities'][0]['credentials'][0]
        check(info['accessKey'] == 'craftos-dev' and re.fullmatch('[0-9a-f]{64}', info['secretKey']),
              'Ungültige lokale Objektspeicherkonfiguration.')
        self.auth = ('user = "craftos-dev:' + info['secretKey'] + '"\n').encode()
        self.base = 'http://127.0.0.1:' + port(container(root, 's3'), 8333) + '/craftos-dev/'

    def request(self, suffix, options=()):
        return command(['curl', '-q', '--noproxy', '*', '--silent', '--fail', '--globoff', '--max-time', '20',
                        '--max-filesize', str(LIMIT), '--aws-sigv4', 'aws:amz:us-east-1:s3', '--config', '-',
                        *options, self.base + suffix], data=self.auth, timeout=25)

    def list(self):
        entries = {}
        page = ''
        tokens = set()
        while True:
            result = ElementTree.fromstring(self.request('?list-type=2' + page))
            check(result.tag.split('}')[-1] == 'ListBucketResult', 'Objektliste fehlt.')
            for row in result.findall('{*}Contents'):
                key = row.findtext('{*}Key')
                size = int(row.findtext('{*}Size'))
                check(valid_key(key) and key not in entries and size >= 0, 'Ungültiger oder doppelter Objektname.')
                entries[key] = (size, row.findtext('{*}ETag'))
            check(len(entries) <= 10000 and sum(item[0] for item in entries.values()) <= LIMIT, 'Objektlimit überschritten.')
            if result.findtext('{*}IsTruncated') == 'false':
                return entries
            token = result.findtext('{*}NextContinuationToken')
            check(token and token not in tokens and len(tokens) < 10000 and result.findtext('{*}IsTruncated') == 'true', 'Objektliste unvollständig.')
            tokens.add(token)
            page = '&continuation-token=' + quote(token, safe='')

    def get(self, key):
        check(valid_key(key), 'Ungültiger Objektname.')
        return self.request(quote(key, safe='/'))

    def put(self, key, data):
        check(valid_key(key), 'Ungültiger Objektname.')
        with tempfile.NamedTemporaryFile() as temp:
            temp.write(data)
            temp.flush()
            self.request(quote(key, safe='/'), ['-X', 'PUT', '-H', 'Expect:', '--data-binary', '@' + temp.name])


def verify_library(db, files):
    expected = sql(db, """SELECT 'objects/library/' || tenant_id || '/' || document_id || '/' || id, digest
        FROM documents.file_version WHERE state = 'ready' ORDER BY tenant_id, document_id, id;""")
    for row in expected.splitlines():
        key, checksum = row.split('|')
        check(key in files and digest(files[key]) == checksum, 'Freigegebene Dokumentversion fehlt oder weicht ab.')
    # A private reservation may have written its exact original before commit.
    # Preserve it if present, even while pending or rejected; never publish,
    # manufacture or silently discard any object. Only ready requires an object.
    # Compare quarantine bytes inside PostgreSQL without exposing them as rows.
    private = sql(db, """SELECT r.object_path,r.size,r.digest,v.state,
            CASE WHEN q.version_id IS NULL THEN 'missing'
                 WHEN q.content IS NULL THEN 'cleared'
                 WHEN octet_length(q.content)=r.size
                      AND encode(sha256(q.content),'hex')=r.digest THEN 'exact'
                 ELSE 'different' END
        FROM documents.mobile_media_reservation r
        JOIN documents.file_version v ON (v.tenant_id,v.document_id,v.id)=(r.tenant_id,r.document_id,r.version_id)
        LEFT JOIN documents.quarantine q ON (q.tenant_id,q.version_id)=(v.tenant_id,v.id)
        ORDER BY r.tenant_id,r.link_id;""")
    for row in private.splitlines():
        path, size, checksum, state, quarantine = row.split('|')
        check(state in ('pending', 'unavailable', 'ready', 'rejected')
              and quarantine in ('exact', 'cleared')
              and (state not in ('pending', 'unavailable') or quarantine == 'exact')
              and (state != 'ready' or quarantine == 'cleared'),
              'Privates Medienoriginal fehlt oder die Quarantäne weicht ab.')
        key = 'objects/' + path
        check(state != 'ready' or key in files, 'Privates freigegebenes Medienoriginal fehlt.')
        if key in files:
            check(len(files[key]) == int(size) and digest(files[key]) == checksum,
                  'Privates Medienobjekt weicht vom reservierten Original ab.')


def configuration(root, app, settings):
    state = root / '.craftos-dev'
    private_directory(state)
    keys = state / 'identity-keys'
    check(keys.is_dir() and not keys.is_symlink(), 'Schlüsselbund fehlt.')
    files = {'config/appsettings.json': read_file(app / 'appsettings.json'), 'config/policy.json': encode(settings)}
    for entry in keys.iterdir():
        check(re.fullmatch(r'[A-Za-z0-9_.-]+\.xml', entry.name), 'Unbekannter Eintrag im Schlüsselbund.')
        files['keys/' + entry.name] = read_file(entry)
    check(any(name.startswith('keys/key-') for name in files) and all(files.values()), 'Schlüsselbund oder Einstellungen fehlen.')
    if settings['configuration']:
        extra = state / 'recovery-config'
        private_directory(extra)
        for name in settings['configuration']:
            files['config/extra/' + name] = read_file(extra / name, private=True)
    check(all(files.values()), 'Leere Konfigurationsdatei.')
    return files


def application_id(app):
    files = sorted(path for path in app.iterdir() if path.suffix in ('.dll', '.json'))
    check((app / 'CraftOS.Host.dll') in files, 'Host fehlt.')
    return digest(encode({path.name: digest(read_file(path)) for path in files}))


def capture(vault, root, app):
    settings = vault.settings
    name = vault.start()
    release = application_id(app)
    db = database(root)
    source = Objects(root)
    names = tables(db)
    with barrier(db, names):
        snapshot = time.time()
        check(application_id(app) == release, 'Anwendungswechsel während der Sicherung.')
        tenants = sql(db, 'SELECT id FROM tenancy.tenant ORDER BY id;').splitlines()
        check(settings['anchor'] in tenants, 'Ankermandant fehlt in der Quelle.')
        files = configuration(root, app, settings)
        listing = source.list()
        for key, (size, _) in listing.items():
            value = source.get(key)
            check(len(value) == size, 'Objektgröße stimmt nicht.')
            files['objects/' + key] = value
        documents = set(sql(db, "SELECT 'documents/'||tenant_id||'/'||company_id||'/'||id FROM tenancy.company_document;").splitlines())
        for key, checksum in settings['attachments'].items():
            check(key in listing and key.rpartition('/')[0] in documents and digest(files['objects/' + key]) == checksum,
                  'Zuordnung oder Prüfsumme einer benötigten Belegdatei fehlt.')
        verify_library(db, files)
        rows = fingerprints(db, names)
        dump = command([*db, 'pg_dump', '-Fc', '--lock-wait-timeout=5000', '-w', '-U', 'postgres', '-d', 'craftos',
                        *['--schema=' + schema for schema in SCHEMAS]])
        check(dump.startswith(b'PGDMP') and tables(db) == names, 'Datenbanksicherung unvollständig.')
        files['database.dump'] = dump
        check(source.list() == listing and all(source.get(key) == files['objects/' + key] for key in listing),
              'Objektbestand hat sich geändert.')
        check(configuration(root, app, settings) == {k: v for k, v in files.items() if k.startswith(('keys/', 'config/'))},
              'Konfiguration hat sich geändert.')
    check(application_id(app) == release, 'Anwendungswechsel während der Sicherung.')
    manifest = {'format': 1, 'set': name, 'snapshot': snapshot, 'site': settings['installation'],
                'tenants': tenants, 'rows': rows, 'application': release}
    vault.seal(name, pack(manifest, files))
    vault.load(name)
    return name
