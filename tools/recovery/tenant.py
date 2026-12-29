"""An explicitly scoped, encrypted business data export. Never replays sessions or events."""
import json
from decimal import Decimal
from uuid import UUID

from . import tenant_m36
from .source import sql
from .vault import RecoveryError, Vault, check, digest, encode, pack, private_directory, strict_json, unpack, write_file
from .tenant_numbers import (ASSEMBLY, CRM, assembly_history, assembly_structure, crm_history,
                             crm_structure, identifier, keyed, natural)

# Platform accounts, login material, delivery queues and incomplete drafts do not transfer.
POST_CRM_TABLES = (
    'tenancy.tenant', 'tenancy.membership', 'tenancy.company_group', 'tenancy.company',
    'tenancy.company_profile', 'tenancy.branch', 'tenancy.department', 'tenancy.team',
    'tenancy.company_access', 'tenancy.company_module', 'tenancy.letterhead', 'tenancy.number_series',
    'tenancy.number_edition', 'tenancy.company_document', 'tenancy.audit',
    'identity.permission_version', 'identity.permission_role', 'identity.member_policy',
    'identity.permission_audit',
    'crm.customer', 'crm.contact', 'crm.customer_contact', 'crm.customer_merge', 'crm.import_link', 'crm.change_log',
    'crm.address', 'crm.selected_address', 'crm.customer_party',
    'crm.property', 'crm.structure_node', 'crm.property_assignment',
    # Business-number history and floors transfer; technical property request receipts do not.
    'crm.number_series_edition', 'crm.number_series_floor', 'crm.customer_number_claim', 'crm.property_number_claim',
    'crm.conversation_note', 'crm.price_group', 'crm.group_selection', 'crm.customer_rate',
    'crm.opportunity', 'crm.customer_rating', 'inventory.stock_account', 'inventory.stock_policy', 'inventory.stock_entry',
    'inventory.warehouse', 'inventory.storage_location', 'inventory.storage_bin', 'inventory.warehouse_grant', 'inventory.bin_permit', 'inventory.material_safety',
    'inventory.tracking_rule', 'inventory.entry_price', 'inventory.material_order', 'inventory.material_return', 'inventory.material_hold', 'inventory.stock_count',
    'personnel.employee', 'personnel.employee_revision',
    'scheduling.appointment', 'scheduling.test_envelope',
    'scheduling.resource_pool', 'scheduling.allocation', 'scheduling.resource_use', 'scheduling.weather_report',
    'purchasing.supplier', 'purchasing.supplier_revision', 'purchasing.supplier_review', 'purchasing.supplier_contract', 'purchasing.authority_level', 'purchasing.purchase_demand', 'purchasing.purchase_order', 'purchasing.purchase_origin', 'purchasing.purchase_step', 'purchasing.purchase_envelope', 'purchasing.delivery_promise', 'purchasing.goods_receipt', 'purchasing.goods_decision', 'purchasing.supplier_claim', 'purchasing.claim_step', 'purchasing.invoice_match', 'billing.company_rule', 'billing.recipient_route', 'billing.invoice_step', 'billing.issued_invoice', 'billing.dispatch_attempt', 'billing.test_envelope', 'billing.payment_entry', 'billing.electronic_copy', 'billing.incoming_invoice', 'billing.purchase_handoff', 'billing.payment_activity', 'sales.cost_policy', 'sales.calculation', 'sales.estimate', 'sales.quote_revision', 'sales.quote_release', 'sales.quote_decision', 'sales.gaeb_draft', 'projects.customer_order', 'projects.order_origin', 'projects.order_series', 'projects.number_assignment', 'projects.order_letter', 'projects.contract_entry', 'projects.order_deed', 'communication.customer_message', 'communication.internal_task', 'communication.task_completion',
    'catalog.manufacturer', 'catalog.article_group', 'catalog.feature', 'catalog.product',
    'catalog.feature_value', 'catalog.supplier_number', 'catalog.variant', 'catalog.substitute',
    'catalog.tracking_label', 'catalog.change_log', 'documents.article_file',
    'catalog.price_basis', 'catalog.pack_unit', 'catalog.price_import', 'catalog.price_edition',
    'catalog.assembly_head', 'catalog.assembly_version', 'catalog.assembly_part', 'catalog.time_sample',
    'projects.project', 'projects.project_revision', 'documents.document_record', 'documents.file_version', 'documents.file_index', 'documents.review_notice', 'documents.recognized_text',
    'documents.form_edition', 'documents.form_field',
    'assets.equipment', 'assets.spare_position', 'assets.component_change',
)
PRE_CRM_TABLES = tuple(table for table in POST_CRM_TABLES if table not in CRM)
TABLES = POST_CRM_TABLES + ASSEMBLY
TRANSFER = 'tenant.cot'
OLD_PROFILE = 'crm-assembly-ledger-1'
PROFILE = 'crm-assembly-m36-ledger-1'


def transfer_vault(directory, key, site, tenant):
    check(str(UUID(site)) == site and str(UUID(tenant)) == tenant, 'Installation und Mandant eindeutig angeben.')
    return Vault(directory, key, {'installation': site, 'anchor': tenant})


def field(table):
    return 'id' if table == 'tenancy.tenant' else 'tenant_id'


def validate(manifest, files, transfer):
    tenant = transfer.settings['anchor']
    check(manifest['tenant'] == tenant and manifest['site'] == transfer.settings['installation'],
          'Falscher Mandantenkontext.')
    check(type(manifest['snapshot']) in (int, float) and 0 <= manifest['snapshot'] <= 2**53-1, 'Ungültiger Exportzeitpunkt.')
    names = {name for name in files if '/' not in name}
    core = {'format', 'site', 'tenant', 'snapshot'}
    if manifest['format'] == 'tenant-2':
        check(set(manifest) == core | {'profile'} and manifest['profile'] in (OLD_PROFILE, PROFILE),
              'Unbekanntes Mandantenexport-Profil.')
        tables, history = TABLES, manifest['profile']
    else:
        check(manifest['format'] == 'tenant-1' and set(manifest) == core,
              'Unbekanntes Mandantenexport-Format.')
        # These are observed structural sets, not evidence of which application
        # released an archive. No fallback from an incomplete current profile.
        if names == {table + '.json' for table in PRE_CRM_TABLES}:
            tables, history = PRE_CRM_TABLES, 'legacy-without-crm-ledger'
        else:
            tables, history = POST_CRM_TABLES, 'legacy-with-crm-ledger'
    check(names == {table + '.json' for table in tables},
          'Unvollständige oder fremde Mandantendaten.')
    data = {}
    for table in tables:
        internal = history == PROFILE and table == 'tenancy.company_document'
        try:
            rows = strict_json(files[table + '.json'])
            check(isinstance(rows, list) and all(isinstance(row, dict) and row[field(table)] == tenant for row in rows),
                  'Fremder Mandant in den Fachdaten.')
            check(len({encode(row) for row in rows}) == len(rows), 'Doppelte Fachdaten.')
            if internal:
                # Strict keys, Unicode and finite values above. Preserve original decimal tokens for cents.
                rows = json.loads(files[table + '.json'], parse_float=Decimal)
        except (ValueError, ArithmeticError, RecursionError, KeyError) as error:
            if not internal:
                raise
            raise RecoveryError('Ungültige Rechenbeleg-Daten im Mandantenexport.') from error
        data[table] = rows
    check(len(data['tenancy.tenant']) == 1, 'Mandantenstamm fehlt.')
    check(not any(row['private_member_id'] for row in data['scheduling.appointment']),
          'Privattermin im Mandantenexport.')
    tenant_m36.history(data, legacy=history != PROFILE)
    crm = crm_structure(data)
    assembly = assembly_structure(data)
    if tables != PRE_CRM_TABLES:
        crm_history(data, crm)
    if tables == TABLES:
        check(all('request_id' not in row and 'request_digest' not in row for row in data['crm.customer']),
              'Technische Kundenquittierung im Geschäftsexport.')
        assembly_history(data, assembly)
    else:
        check(all('number_claim_id' not in row for row in data['catalog.assembly_head']),
              'Unbekannte Vergabemarkierung im historischen Profil.')

    documents = set(keyed(data['tenancy.company_document'],
                          lambda row: f"documents/{tenant}/{identifier(row['company_id'])}/{identifier(row['id'])}"))
    records = keyed(data['documents.document_record'], lambda row: identifier(row['id']))
    check(all(row['incoming'] is False and 'mobile_reservation_id' not in row for row in records.values()),
          'Unveröffentlichte oder unbekannte Dokumentfassung im Export.')
    versions = keyed(data['documents.file_version'], lambda row: identifier(row['id']))
    keyed(versions.values(), lambda row: (row['document_id'], row['version']))
    library = {}
    for row in versions.values():
        check(row['state'] == 'ready' and identifier(row['document_id']) in records,
              'Ungeprüfte Version oder fehlender Dokumentstamm im Mandantenexport.')
        natural(row['version'])
        if row['parent_id'] is not None:
            parent = versions.get(identifier(row['parent_id']))
            check(parent and parent['document_id'] == row['document_id'] and parent['version'] < row['version'],
                  'Vorgängerfassung fehlt im Export.')
        else:
            check(row['version'] == 1, 'Erstfassung fehlt im Export.')
        library[f"library/{tenant}/{row['document_id']}/{row['id']}"] = row['digest']
    check({row['document_id'] for row in versions.values()} == set(records),
          'Dokumentstamm ohne freigegebene Fassung.')
    for row in keyed(data['documents.recognized_text'], lambda row: row['version_id']).values():
        check(row['version_id'] in versions and versions[row['version_id']]['digest'] == row['digest'],
              'OCR-Ergebnis ohne passendes Original.')
    check(all(row['version_id'] in versions for row in
              keyed(data['documents.file_index'], lambda row: row['version_id']).values()),
          'Suchindex ohne passendes Original.')
    # The historical format included notices even for a not-ready root. They
    # are inspection-only, never evidence of a complete document closure.
    if tables == TABLES:
        check(all(row['document_id'] in records for row in
                  keyed(data['documents.review_notice'], lambda row: identifier(row['id'])).values()),
              'Prüfhinweis ohne freigegebenen Dokumentstamm.')
    check(all(key in files and digest(files[key]) == checksum for key, checksum in library.items()),
          'Unvollständige Dokumentablage im Mandantenexport.')
    check(all(name.rpartition('/')[0] in documents for name in files.keys() - names - library.keys()),
          'Datei ohne zugehörigen Mandantenbeleg.')
    return history


def tenant_data(db, manifest, files, transfer):
    tenant = transfer.settings['anchor']
    check(tenant in manifest['tenants'], 'Mandant nicht im Sicherungssatz.')
    # A future private-media schema is not covered by this format profile.
    # Refuse the entire export rather than expose even one private root or
    # derived record before its distinct portable filtering is integrated.
    check(sql(db, """SELECT to_regclass('documents.mobile_media_reservation') IS NULL
          AND to_regclass('documents.mobile_media_receipt') IS NULL
          AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE
                table_schema='documents' AND table_name='document_record' AND column_name='mobile_reservation_id');""") == 't',
          'Mandantenexport benötigt ein freigegebenes Medienprofil.')
    tenant_m36.check_schema(db, sql)
    entries = {}
    for table in TABLES:
        released = {
            'scheduling.appointment': " AND private_member_id IS NULL",
            'documents.file_version': " AND state='ready'",
            'documents.review_notice': """ AND EXISTS (SELECT 1 FROM documents.file_version v
                WHERE v.tenant_id=t.tenant_id AND v.document_id=t.document_id AND v.state='ready')""",
            'documents.document_record': """ AND EXISTS (SELECT 1 FROM documents.file_version v
                WHERE v.tenant_id=t.tenant_id AND v.document_id=t.id AND v.state='ready')""",
        }.get(table, '')
        # Customer request replay fields are private technical evidence, not
        # part of the portable protected business claim. Use SQL JSONB removal
        # rather than converting numeric values through Python floats.
        row = "to_jsonb(t) - 'request_id' - 'request_digest'" if table == 'crm.customer' else 'to_jsonb(t)'
        rows = sql(db, f"""SELECT coalesce(jsonb_agg({row} ORDER BY ({row})::text COLLATE "C"), '[]')
                         FROM {table} t WHERE {field(table)} = '{tenant}'::uuid{released};""")
        if table == 'documents.document_record':
            # Pending versions are not part of a tenant transfer. Do not retain their edit lock.
            rows = json.dumps([row | {'incoming': False} for row in json.loads(rows)])
        entries[table + '.json'] = rows.encode()
    for path, data in files.items():
        if path.startswith('objects/documents/' + tenant + '/'):
            entries[path.removeprefix('objects/')] = data
    for row in json.loads(entries['documents.file_version.json']):
        path = f"library/{tenant}/{row['document_id']}/{row['id']}"
        check('objects/' + path in files, 'Freigegebene Dokumentdatei fehlt.')
        entries[path] = files['objects/' + path]
    info = {'format': 'tenant-2', 'profile': PROFILE, 'site': manifest['site'],
            'tenant': tenant, 'snapshot': manifest['snapshot']}
    validate(info, entries, transfer)
    return pack(info, entries)


def stage(transfer, destination):
    info, files = unpack(transfer.open(TRANSFER)[0], strict_manifest=True)
    history = validate(info, files, transfer)
    check(destination.absolute() == destination.resolve(), 'Verknüpftes Ziel nicht erlaubt.')
    destination.mkdir(mode=0o700)
    private_directory(destination)
    inspection = info['format'] == 'tenant-1'
    redactions = ['crm.customer.request_id', 'crm.customer.request_digest'] if inspection else []
    for name, data in files.items():
        if inspection and name == 'crm.customer.json':
            # Validate the authenticated historic archive first, then omit
            # technical replay-only fields from the derived inspection.
            # The original archive is untouched, and this is not a new export.
            data = encode([{key: value for key, value in row.items()
                            if key not in ('request_id', 'request_digest')}
                           for row in strict_json(data)])
        target = destination / name
        target.parent.mkdir(parents=True, exist_ok=True)
        write_file(target, data)
    # Preserve the original format/profile. This is inspection metadata,
    # never active import authority or a number continuation certificate.
    write_file(destination / 'scope.json', encode(info | {'inspectionOnly': inspection,
               'recordedHistory': history, 'continuationAuthorized': False,
               'inspectionRedactions': redactions}))
    return {'result': 'inspected' if inspection else 'staged', 'files': len(files),
            'snapshot': info['snapshot'], 'recordedHistory': history, 'continuationAuthorized': False}
