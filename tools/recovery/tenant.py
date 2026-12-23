"""An explicitly scoped, encrypted business data export. Never replays sessions or events."""
import json
from uuid import UUID

from .source import sql
from .vault import Vault, check, digest, encode, pack, private_directory, unpack, write_file

# Platform accounts, login material, delivery queues and incomplete drafts do not transfer.
TABLES = (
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
TRANSFER = 'tenant.cot'


def transfer_vault(directory, key, site, tenant):
    check(str(UUID(site)) == site and str(UUID(tenant)) == tenant, 'Installation und Mandant eindeutig angeben.')
    return Vault(directory, key, {'installation': site, 'anchor': tenant})


def field(table):
    return 'id' if table == 'tenancy.tenant' else 'tenant_id'


def validate(manifest, files, transfer):
    tenant = transfer.settings['anchor']
    check(manifest['format'] == 'tenant-1' and manifest['tenant'] == tenant
          and manifest['site'] == transfer.settings['installation'], 'Falscher Mandantenkontext.')
    names = {table + '.json' for table in TABLES}
    check(names <= files.keys(), 'Unvollständige Mandantendaten.')
    documents = set()
    library = {}
    versions = {}
    recognition = []
    for table in TABLES:
        rows = json.loads(files[table + '.json'])
        check(isinstance(rows, list) and all(row[field(table)] == tenant for row in rows),
              'Fremder Mandant in den Fachdaten.')
        if table == 'scheduling.appointment':
            check(not any(row['private_member_id'] for row in rows), 'Privattermin im Mandantenexport.')
        if table == 'tenancy.tenant':
            check(len(rows) == 1, 'Mandantenstamm fehlt.')
        if table == 'tenancy.company_document':
            documents = {f"documents/{tenant}/{row['company_id']}/{row['id']}" for row in rows}
        if table == 'documents.file_version':
            check(all(row['state'] == 'ready' for row in rows), 'Ungeprüfte Version im Mandantenexport.')
            library = {f"library/{tenant}/{row['document_id']}/{row['id']}": row['digest'] for row in rows}
            versions = {row['id']: row for row in rows}
        if table == 'documents.recognized_text':
            recognition = rows
        if table == 'documents.document_record':
            check(not any(row['incoming'] for row in rows), 'Unveröffentlichte Folgefassung im Export.')
    for row in versions.values():
        if row['parent_id'] is not None:
            parent = versions.get(row['parent_id'])
            check(parent and parent['document_id'] == row['document_id'] and parent['version'] < row['version'],
                  'Vorgängerfassung fehlt im Export.')
    check(all(r['version_id'] in versions and versions[r['version_id']]['digest'] == r['digest']
              for r in recognition), 'OCR-Ergebnis ohne passendes Original.')
    check(all(key in files and digest(files[key]) == checksum for key, checksum in library.items()),
          'Unvollständige Dokumentablage im Mandantenexport.')
    check(all(name.rpartition('/')[0] in documents for name in files.keys() - names - library.keys()),
          'Datei ohne zugehörigen Mandantenbeleg.')


def tenant_data(db, manifest, files, transfer):
    tenant = transfer.settings['anchor']
    check(tenant in manifest['tenants'], 'Mandant nicht im Sicherungssatz.')
    entries = {}
    for table in TABLES:
        released = {
            'scheduling.appointment': " AND private_member_id IS NULL",
            'documents.file_version': " AND state='ready'",
            'documents.document_record': """ AND EXISTS (SELECT 1 FROM documents.file_version v
                WHERE v.tenant_id=t.tenant_id AND v.document_id=t.id AND v.state='ready')""",
        }.get(table, '')
        rows = sql(db, f"""SELECT coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text COLLATE "C"), '[]')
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
    info = {'format': 'tenant-1', 'site': manifest['site'], 'tenant': tenant, 'snapshot': manifest['snapshot']}
    validate(info, entries, transfer)
    return pack(info, entries)


def stage(transfer, destination):
    info, files = unpack(transfer.open(TRANSFER)[0])
    validate(info, files, transfer)
    check(destination.absolute() == destination.resolve(), 'Verknüpftes Ziel nicht erlaubt.')
    destination.mkdir(mode=0o700)
    private_directory(destination)
    for name, data in files.items():
        target = destination / name
        target.parent.mkdir(parents=True, exist_ok=True)
        write_file(target, data)
    write_file(destination / 'scope.json', encode(info))
    return {'result': 'staged', 'files': len(files), 'snapshot': info['snapshot']}
