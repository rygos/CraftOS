"""Rehearse a real database, object and host recovery on a disposable installation."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import time
import sys
import tempfile
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]


def verify_recovery(source, app, sql, require, sites, period_scope, crm_number_scope):
    sys.path.insert(0, str(ROOT / 'tools'))
    try:
        from recovery.source import (Objects, command, database, verify_feedback_history, PORTAL_INERT, PORTAL_LEGACY,
                                     FEEDBACK_TABLES, FEEDBACK_TABLES_GATE, FEEDBACK_TABLES_CURRENT, PORTAL_BASE_TABLES,
                                     application_id, application_profile_marker, restore_profile)
        from recovery.vault import (Vault, RecoveryError, digest, encode, pack, write_file, read_file,
                                    PORTAL_PROFILE_CURRENT, PORTAL_MIGRATIONS_CURRENT,
                                    PORTAL_PROFILE_MARKER, PORTAL_PROFILE_MARKER_BYTES)
    finally:
        sys.path.pop(0)
    tenant = sites[0]['tenant']
    store = Objects(source)
    library = {path: store.get(path) for path in store.list() if path.startswith('library/')}
    released = set(sql("""SELECT 'library/' || tenant_id || '/' || document_id || '/' || id
                          FROM documents.file_version WHERE state='ready'""").stdout.splitlines())
    require(len(released) >= 10 and set(library) == released,
            'Every released original and version reached S3 and no blocked file was published')
    attachments = {}
    for site in sites:
        path = f"documents/{site['tenant']}/{site['company']}/{site['document']['id']}/nachweis.bin"
        value = b'CraftOS - synthetischer Lieferschein\x00\xff' + site['row']['seat'].encode()
        store.put(path, value)
        attachments[path] = value
    key, attachment = next(iter(attachments.items()))
    checksums = {path: hashlib.sha256(value).hexdigest() for path, value in attachments.items()}
    require(len(attachments) == 3 and all(store.get(path) == value for path, value in attachments.items()),
            'Identically named files are bound to different tenant, company and receipt records in S3')
    extra = source / '.craftos-dev/recovery-config'
    extra.mkdir(mode=0o700)
    write_file(extra / 'site.json', encode({'edition': 'local'}))
    with tempfile.TemporaryDirectory(prefix='craftos-recovery-') as name:
        work = Path(name)
        vault_path = work / 'vault'
        keys = work / 'keys'
        for folder in (vault_path, keys):
            folder.mkdir(mode=0o700)
        key_path = keys / 'aes'
        config = work / 'policy.json'
        settings = {'installation': str(uuid4()), 'anchor': tenant, 'attachments': checksums,
                    'configuration': ['site.json'], 'intervalSeconds': 600, 'rpoSeconds': 900, 'rtoSeconds': 14400, 'keep': 2}
        write_file(config, encode(settings))

        def operation(action, *args, success=True, offline=False):
            cmd = [sys.executable, '-B', str(ROOT / 'tools/backup.py'), action, '--key', str(key_path),
                   '--policy', str(config), '--vault', str(vault_path), '--application', str(app), '--source',
                   str(work / 'offline' if offline else source), *map(str, args)]
            result = subprocess.run(cmd, capture_output=True, timeout=240, text=True)
            if success and result.returncode:
                raise RuntimeError(f'{action} failed: {result.stderr[:220]}')
            if not success:
                if result.returncode != 1 or result.stdout:
                    raise RuntimeError(f'{action} should fail closed')
                return result.stderr.strip()
            return json.loads(result.stdout)

        operation('keygen')
        operation('keygen', success=False)
        require(key_path.stat().st_mode & 0o777 == 0o600, 'Backup key is private and cannot be overwritten by keygen')
        operation('status', success=False)
        operation('snapshot', '--vault', work / 'missing', success=False)
        operation('snapshot', '--vault', keys, success=False)
        invalid = work / 'invalid.json'
        write_file(invalid, encode(settings | {'attachments': {key + '.missing': checksums[key]}}))
        operation('snapshot', '--policy', invalid, success=False)
        operation('status', success=False)
        require(not list(vault_path.glob('*.cob')), 'Unavailable destination and missing attachment never publish a set')
        sample = next(iter(library))
        try:
            store.put(sample, b'Changed disposable file')
            operation('snapshot', success=False)
            require(not list(vault_path.glob('*.cob')), 'Changed document content cannot become a recovery set')
        finally:
            store.put(sample, library[sample])
        # Real isolated predecessor profile rejection and same-name wrong
        # FK drift, with the exact current fixture constraint restored.
        def rejected_feedback(profile):
            try:
                verify_feedback_history(database(source), profile)
            except RecoveryError:
                return
            raise RuntimeError('Feedback structural drift was accepted')
        rejected_feedback(PORTAL_LEGACY)
        rejected_feedback(PORTAL_INERT)
        def feedback_fk(action):
            return """BEGIN; ALTER TABLE portal.feedback_receipt DROP CONSTRAINT fk_feedback_receipt_rating;
                ALTER TABLE portal.feedback_receipt ADD CONSTRAINT fk_feedback_receipt_rating
                    FOREIGN KEY (tenant_id, grant_id, rating_origin, recorded_at)
                    REFERENCES portal.case_rating (tenant_id, grant_id, feedback_origin, submitted_at)
                    ON DELETE """ + action + " DEFERRABLE INITIALLY DEFERRED; COMMIT;"
        try:
            sql(feedback_fk('CASCADE'))
            rejected_feedback(PORTAL_PROFILE_CURRENT)
        finally:
            sql(feedback_fk('RESTRICT'))
        def gate_fk(action):
            return """BEGIN; ALTER TABLE portal.feedback_release_gate DROP CONSTRAINT fk_feedback_gate_release;
                ALTER TABLE portal.feedback_release_gate ADD CONSTRAINT fk_feedback_gate_release
                    FOREIGN KEY (tenant_id, grant_id, company_id, customer_id, order_id, active)
                    REFERENCES portal.case_grant (tenant_id, id, company_id, customer_id, order_id, feedback_release_active)
                    ON UPDATE """ + action + " ON DELETE RESTRICT; COMMIT;"
        try:
            sql(gate_fk('NO ACTION'))
            rejected_feedback(PORTAL_PROFILE_CURRENT)
        finally:
            sql(gate_fk('CASCADE'))
        require(True, 'Release gate requires the exact canonical revocation cascade')
        # Exact safe reversible drift probes on this disposable database.
        for change, reset in (
            ('ALTER TABLE portal.feedback_receipt DISABLE TRIGGER ALL',
             'ALTER TABLE portal.feedback_receipt ENABLE TRIGGER ALL'),
            ('ALTER TABLE portal.feedback_invitation NO FORCE ROW LEVEL SECURITY',
             'ALTER TABLE portal.feedback_invitation FORCE ROW LEVEL SECURITY'),
            ('ALTER TABLE portal.feedback_release_gate NO FORCE ROW LEVEL SECURITY',
             'ALTER TABLE portal.feedback_release_gate FORCE ROW LEVEL SECURITY'),
            ('ALTER TABLE portal.feedback_terminal_claim NO FORCE ROW LEVEL SECURITY',
             'ALTER TABLE portal.feedback_terminal_claim FORCE ROW LEVEL SECURITY'),
            ('ALTER TABLE portal.feedback_terminal_claim ALTER CONSTRAINT fk_feedback_terminal_successor DEFERRABLE INITIALLY IMMEDIATE',
             'ALTER TABLE portal.feedback_terminal_claim ALTER CONSTRAINT fk_feedback_terminal_successor DEFERRABLE INITIALLY DEFERRED'),
            ("ALTER TABLE portal.case_rating ALTER COLUMN feedback_origin SET DEFAULT 'feedback-link'",
             "ALTER TABLE portal.case_rating ALTER COLUMN feedback_origin SET DEFAULT 'account-session'"),
            ('ALTER TABLE portal.feedback_receipt ADD COLUMN unexpected text',
             'ALTER TABLE portal.feedback_receipt DROP COLUMN unexpected'),
            ('ALTER TABLE portal.feedback_invitation DROP CONSTRAINT ck_feedback_invitation_digest',
             'ALTER TABLE portal.feedback_invitation ADD CONSTRAINT ck_feedback_invitation_digest CHECK (octet_length(digest)=32)'),
        ):
            try:
                sql(change)
                rejected_feedback(PORTAL_PROFILE_CURRENT)
            finally:
                sql(reset)
        verify_feedback_history(database(source), PORTAL_PROFILE_CURRENT)
        # PostgreSQL may put whitespace at the edges of its deparsed CASE.
        # The exact expression is permitted; a different condition is not.
        original_expression = """ALTER TABLE portal.feedback_receipt ALTER COLUMN rating_origin
            SET EXPRESSION AS (CASE WHEN outcome = 'stars' THEN 'feedback-link'::text END)"""
        sql(original_expression)
        verify_feedback_history(database(source), PORTAL_PROFILE_CURRENT)
        try:
            sql(original_expression.replace("outcome = 'stars'", "outcome = 'skip'"))
            rejected_feedback(PORTAL_PROFILE_CURRENT)
        finally:
            sql(original_expression)
        verify_feedback_history(database(source), PORTAL_PROFILE_CURRENT)
        require(True, 'Exact generated receipt origin is accepted and altered expression rejected')
        require(application_profile_marker(app)
                and read_file(app / PORTAL_PROFILE_MARKER, limit=1024) == PORTAL_PROFILE_MARKER_BYTES,
                'Actual built and copied Host carries the exact current recovery marker')
        capture = operation('snapshot')
        identifier = capture['set']
        path = vault_path / identifier
        raw = path.read_bytes()
        operation('status', success=False)
        require(capture['result'] == 'pending' and attachment not in raw and tenant.encode() not in raw
                and path.stat().st_mode & 0o777 == 0o600,
                'Encrypted set is pending until an isolated restore has actually passed')
        vault = Vault(vault_path, key_path, settings)
        manifest, files, fingerprint = vault.load(identifier)
        require(type(manifest['format']) is int and manifest['format'] == 2
                and manifest['portal_profile'] == PORTAL_PROFILE_CURRENT
                and manifest['portal_migrations'] == list(PORTAL_MIGRATIONS_CURRENT)
                and manifest['application'] == application_id(app)
                and restore_profile(manifest, app) == PORTAL_PROFILE_CURRENT
                and {name for name in manifest['rows'] if name.startswith('portal.')} == PORTAL_BASE_TABLES | FEEDBACK_TABLES_CURRENT
                and fingerprint == digest(raw),
                'Genuine current encrypted snapshot binds the exact format-2 profile, five migrations, inventory and built Host')
        for calendar_table in ('scheduling.calendar_link', 'scheduling.calendar_outbox',
                               'time_tracking.mobile_attendance_conflict_claim', 'time_tracking.mobile_attendance_receipt',
                               'crm.number_series_edition', 'crm.number_series_floor', 'crm.customer_number_claim',
                               'crm.property_number_claim', 'crm.property_create_receipt'):
            count = int(sql(f'SELECT count(*) FROM {calendar_table}').stdout.strip())
            require(int(manifest['rows'][calendar_table].split('|')[0]) == count, 'Recovery includes the exact row count for ' + calendar_table)
        require(files['objects/' + key] == attachment and files['config/extra/site.json'] == encode({'edition': 'local'})
                and len(manifest['tenants']) >= 2 and 'identity.privacy_receipt' in manifest['rows']
                and all(manifest['rows'][table] == '0|' + digest(b'[]') for table in FEEDBACK_TABLES_CURRENT)
                and int(manifest['rows']['identity.offline_revision'].split('|')[0]) >= 3
                and all('time_tracking.' + table in manifest['rows'] for table in ('stamp_case', 'stamp_event', 'stamp_resolution'))
                and all(int(manifest['rows']['crm.' + table].split('|')[0]) > 0
                        for table in ('customer', 'contact', 'customer_contact', 'customer_merge', 'import_link', 'change_log',
                                      'address', 'selected_address', 'customer_party',
                                      'property', 'structure_node', 'property_assignment', 'conversation_note',
                                      'price_group', 'group_selection', 'customer_rate', 'opportunity',
                                      'customer_rating', 'credit_permission', 'number_series_edition', 'number_series_floor', 'customer_number_claim',
                                      'property_number_claim', 'property_create_receipt'))
                and all(int(manifest['rows'][table].split('|')[0]) > 0
                        for table in ('inventory.stock_account', 'inventory.stock_policy', 'inventory.stock_entry',
                                      'inventory.warehouse', 'inventory.storage_location', 'inventory.storage_bin', 'inventory.warehouse_grant', 'inventory.bin_permit', 'inventory.material_safety',
                                      'inventory.tracking_rule', 'inventory.entry_price', 'inventory.material_order', 'inventory.material_return', 'inventory.material_hold', 'inventory.stock_count',
                                      'personnel.employee', 'personnel.employee_revision', 'personnel.employee_qualification',
                                      'personnel.qualification_kind', 'personnel.qualification_assignment',
                                      'personnel.absence_period', 'personnel.absence_detail',
                                      'personnel.work_model', 'personnel.work_assignment',
                                      'time_tracking.timesheet', 'time_tracking.time_entry', 'time_tracking.allocation',
                                      'time_tracking.correction', 'time_tracking.correction_decision',
                                      'time_tracking.correction_conflict', 'time_tracking.correction_withdrawal', 'time_tracking.period_submission',
                                      'time_tracking.period_source', 'time_tracking.period_conflict',
                                      'time_tracking.period_decision', 'time_tracking.period_withdrawal',
                                      'time_tracking.period_projection', 'time_tracking.period_delivery',
                                      'time_tracking.period_attempt', 'time_tracking.period_ack',
                                      'time_tracking.period_transfer_seal_pin', 'time_tracking.period_transfer_approval_pin',
                                      'time_tracking.period_transfer_receipt_pin',
                                      'time_tracking.mobile_attendance_conflict_claim', 'time_tracking.mobile_attendance_receipt',
                                      'payroll.inbox_position', 'payroll.period_receipt',
                                      'projects.inbox_position', 'projects.period_receipt',
                                      'time_tracking.warning_acknowledgement',
                                      'scheduling.appointment', 'scheduling.test_envelope',
                                      'scheduling.resource_pool', 'scheduling.allocation', 'scheduling.resource_use', 'scheduling.weather_report',
                                      'scheduling.mobile_order_assignment',
                                      'purchasing.supplier', 'purchasing.supplier_revision', 'purchasing.supplier_review', 'purchasing.supplier_contract', 'purchasing.authority_level', 'purchasing.purchase_demand', 'purchasing.purchase_order', 'purchasing.purchase_origin', 'purchasing.purchase_step', 'purchasing.purchase_envelope', 'purchasing.delivery_promise', 'purchasing.goods_receipt', 'purchasing.goods_decision', 'purchasing.supplier_claim', 'purchasing.claim_step', 'purchasing.invoice_match', 'billing.company_rule', 'billing.recipient_route', 'billing.invoice_step', 'billing.issued_invoice', 'billing.dispatch_attempt', 'billing.test_envelope', 'billing.payment_entry', 'billing.electronic_copy', 'billing.incoming_invoice', 'billing.purchase_handoff', 'billing.payment_activity', 'sales.cost_policy', 'sales.calculation', 'sales.estimate', 'sales.quote_revision', 'sales.quote_release', 'sales.quote_decision', 'sales.gaeb_draft', 'projects.customer_order', 'projects.order_origin', 'projects.order_series', 'projects.number_assignment', 'projects.order_letter', 'projects.contract_entry', 'projects.order_deed', 'communication.customer_message', 'communication.internal_task', 'communication.task_completion',
                                      'portal.case_grant', 'portal.case_rating', 'portal.order_confirmation',
                                      'catalog.manufacturer', 'catalog.article_group', 'catalog.feature', 'catalog.product',
                                      'catalog.feature_value', 'catalog.supplier_number', 'catalog.variant', 'catalog.substitute',
                                      'catalog.tracking_label', 'catalog.change_log', 'documents.article_file',
                                      'catalog.price_basis', 'catalog.pack_unit', 'catalog.price_import', 'catalog.price_edition',
                                      'catalog.assembly_head', 'catalog.assembly_version', 'catalog.assembly_part', 'catalog.time_sample',
                                      'projects.project', 'projects.project_revision', 'documents.document_record', 'documents.file_version', 'documents.quarantine', 'documents.file_index', 'documents.review_notice', 'documents.recognized_text',
                                      'documents.form_edition', 'documents.form_field', 'documents.search_segment',
                                      'assets.equipment', 'assets.spare_position', 'assets.component_change')),
                'Set contains object, necessary configuration, multiple tenants and populated CRM, catalog, media and asset tables')
        from period_recovery_smoke import verify_period_restore
        verify_period_restore(command, database(source), files['database.dump'], work, app,
                              source / '.craftos-dev/host-runtime.conn', source / '.craftos-dev/accounts',
                              period_scope, require, crm_number_scope=crm_number_scope)
        write_file(path, raw[:-1] + bytes([raw[-1] ^ 1]), replace=True)
        operation('drill', success=False)
        write_file(path, raw, replace=True)
        vault.seal(identifier, pack(manifest, {k: v for k, v in files.items() if k != 'database.dump'}), replace=True)
        operation('drill', success=False)
        write_file(path, raw, replace=True)
        # Authenticated malformed copies of this synthetic snapshot. Never
        # re-tag the valid original archive or publish one of these as latest.
        bad_path = work / 'invalid-profile-vault'
        bad_path.mkdir(mode=0o700)
        bad_vault = Vault(bad_path, key_path, settings)
        legacy_rows = {name: value for name, value in manifest['rows'].items() if name not in FEEDBACK_TABLES_CURRENT}
        prior_rows = legacy_rows | {name: manifest['rows'][name] for name in FEEDBACK_TABLES}
        gate_rows = legacy_rows | {name: manifest['rows'][name] for name in FEEDBACK_TABLES_GATE}
        invalid_inventory = 'Sicherungsinventar ist ungültig oder unvollständig.'
        invalid_portal = 'Portal-Inventar entspricht nicht exakt dem Sicherungsprofil.'
        nonempty = 'Inaktive Feedback-Historie im Sicherungsinventar ist nicht leer.'
        invalid_manifest = 'Unbekanntes oder unvollständiges Portal-Sicherungsprofil.'
        wrong_app = 'Hostversion stimmt nicht.'

        def reject_original(kind, expected, application=app):
            target = work / ('invalid-profile-' + kind)
            error = operation('restore', '--application', application, '--destination', target, success=False)
            require(error == expected and not target.exists() and not target.is_symlink(),
                    'Invalid actual archive/application pair is rejected before target creation: ' + kind)

        def reject_copy(kind, changes, expected, application=app):
            target = work / ('invalid-profile-' + kind)
            bad_identifier = f'{time.time_ns():020d}-{uuid4().hex}.cob'
            # Every case is a separate intentionally invalid test archive.
            # The original identifier, ciphertext and latest pointer are not touched.
            bad_vault.seal(bad_identifier, pack(changes | {'set': bad_identifier}, files))
            test_file = bad_path / bad_identifier
            try:
                error = operation('restore', '--vault', bad_path, '--archive', bad_identifier,
                                  '--application', application, '--destination', target, success=False)
                require(error == expected and not target.exists() and not target.is_symlink()
                        and not (bad_path / (bad_identifier + '.ok')).exists(),
                        'Invalid authenticated feedback profile is rejected before target creation: ' + kind)
            finally:
                test_file.unlink()

        malformed_profiles = {
            'all-private-missing': (legacy_rows, invalid_portal),
            'prior-three-only': (prior_rows, invalid_portal),
            'gate-four-only': (gate_rows, invalid_portal),
            'empty': ({}, invalid_inventory),
            'missing-predecessor': ({name: value for name, value in legacy_rows.items() if name != 'portal.case_rating'}, invalid_inventory),
            'missing-current': ({name: value for name, value in manifest['rows'].items() if name != 'portal.case_rating'}, invalid_inventory),
            'bogus-name': (legacy_rows | {'outside.bad': '0|' + '0' * 64}, invalid_inventory),
            'malformed-name': (legacy_rows | {'portal.bad.name': '0|' + '0' * 64}, invalid_inventory),
            'malformed-value': (legacy_rows | {'portal.case_rating': '01|' + '0' * 64}, invalid_inventory),
            'wrong-fingerprint': (legacy_rows | {'portal.case_rating': '0|' + 'g' * 64}, invalid_inventory),
            'nonstring-value': (legacy_rows | {'portal.case_rating': 0}, invalid_inventory),
            'unexpected-portal': (manifest['rows'] | {'portal.unexpected': '0|' + digest(b'[]')}, invalid_portal),
            'nonempty-private-receipt': (manifest['rows'] | {'portal.feedback_receipt': '1|' + '0' * 64}, nonempty),
            'wrong-empty-private-invitation': (manifest['rows'] | {'portal.feedback_invitation': '0|' + '0' * 64}, nonempty),
            'nonempty-private-gate': (manifest['rows'] | {'portal.feedback_release_gate': '1|' + '0' * 64}, nonempty),
            'nonempty-private-terminal': (manifest['rows'] | {'portal.feedback_terminal_claim': '1|' + '0' * 64}, nonempty),
        }
        for table in sorted(FEEDBACK_TABLES_CURRENT):
            malformed_profiles['partial-' + table.removeprefix('portal.')] = (
                {name: value for name, value in manifest['rows'].items() if name != table}, invalid_portal)
        for kind, (rows, message) in malformed_profiles.items():
            reject_copy(kind, manifest | {'rows': rows}, message)
        reject_copy('missing-profile', {k: v for k, v in manifest.items() if k != 'portal_profile'}, invalid_manifest)
        reject_copy('missing-migrations', {k: v for k, v in manifest.items() if k != 'portal_migrations'}, invalid_manifest)
        reject_copy('wrong-profile', manifest | {'portal_profile': PORTAL_INERT}, invalid_manifest)
        reject_copy('wrong-migrations', manifest | {'portal_migrations': list(reversed(PORTAL_MIGRATIONS_CURRENT))}, invalid_manifest)
        reject_copy('short-migrations', manifest | {'portal_migrations': list(PORTAL_MIGRATIONS_CURRENT[:-1])}, invalid_manifest)
        invalid_legacy = {k: v for k, v in manifest.items() if k not in ('portal_profile', 'portal_migrations')} | {'format': 1}
        for kind, rows in (('current', manifest['rows']), ('no-private', legacy_rows), ('prior-three', prior_rows)):
            reject_copy('format1-current-app-' + kind, invalid_legacy | {'rows': rows},
                        'Eine neue Anwendung erfordert das authentifizierte Format 2.')

        # Copy only the exact top-level application identity files. This is
        # a private non-runnable hash fixture, not a rebuilt or substitute release.
        app_copy = work / 'profile-artifact-copy'
        app_copy.mkdir(mode=0o700)
        for artifact in app.iterdir():
            if artifact.suffix in ('.dll', '.json'):
                shutil.copyfile(artifact, app_copy / artifact.name)
        marker = app_copy / PORTAL_PROFILE_MARKER
        require(application_id(app_copy) == manifest['application']
                and read_file(marker, limit=1024) == PORTAL_PROFILE_MARKER_BYTES,
                'Private identity-file copy binds the exact actual built Host and profile bytes')
        marker.unlink()
        missing_hash = application_id(app_copy)
        require(missing_hash != manifest['application'], 'Removing the sole marker changes application identity')
        reject_original('removed-marker-hash', wrong_app, app_copy)
        reject_copy('removed-marker-matching-hash', manifest | {'application': missing_hash},
                    'Anwendungsmarkierung und Format-2-Profil stimmen nicht.', app_copy)
        reject_copy('unsupported-four-table-format1', invalid_legacy | {'rows': gate_rows, 'application': missing_hash},
                    'Unbekanntes oder unvollständiges historisches Feedback-Inventar.', app_copy)
        write_file(marker, PORTAL_PROFILE_MARKER_BYTES + b' ')
        changed_hash = application_id(app_copy)
        require(changed_hash not in (manifest['application'], missing_hash),
                'Changing only the marker bytes changes application identity')
        reject_original('changed-marker-hash', wrong_app, app_copy)
        reject_copy('changed-marker-matching-hash', manifest | {'application': changed_hash},
                    'Anwendungsprofilmarkierung ist ungültig.', app_copy)
        write_file(marker, PORTAL_PROFILE_MARKER_BYTES, replace=True)
        require(application_id(app_copy) == manifest['application']
                and application_id(app) == manifest['application'] and application_profile_marker(app)
                and path.read_bytes() == raw and vault.latest() == identifier and not list(bad_path.iterdir()),
                'All deliberately malformed copies are isolated and cleaned; original application and archive remain byte-exact')
        foreign = work / 'foreign.json'
        write_file(foreign, encode(settings | {'anchor': str(uuid4())}))
        operation('drill', '--policy', foreign, success=False)
        operation('restore', '--destination', source, success=False)
        require(not (vault_path / (identifier + '.ok')).exists(),
                'Damaged, incomplete and wrong-scope sets and reuse of a running target have no restore proof')
        result = operation('drill', offline=True)
        require(result['result'] == 'verified' and result['objects'] == 3 + len(library) and result['tenants'] == len(manifest['tenants'])
                and result['tables'] == len(manifest['rows']) and result['dataAgeSeconds'] <= 900
                and result['recoverySeconds'] <= 14400, 'Offline restore verifies all tables, tenants, binary objects and Host')
        print('Recovery metrics:', json.dumps({k: result[k] for k in ('tables', 'tenants', 'objects', 'dataAgeSeconds',
                                                                     'recoverySeconds')}, sort_keys=True))
        require(operation('status', offline=True)['result'] == 'verified' and operation('tick')['result'] == 'not-due',
                'Authenticated proof and interval prevent a duplicate scheduled backup')
        operation('status', '--policy', foreign, success=False)
        operation('status', '--policy', invalid, success=False)
        with vault.lock():
            operation('snapshot', success=False)
        require(operation('status')['set'] == identifier, 'Parallel operation does not overwrite the current proof')
        tight = work / 'tight.json'
        write_file(tight, encode(settings | {'rtoSeconds': 1}))
        operation('status', '--policy', tight, success=False)
        damaged = dict(manifest)
        damaged['snapshot'] = time.time() - 901
        vault.seal(identifier, pack(damaged, files), replace=True)
        operation('status', success=False)
        write_file(path, raw, replace=True)
        operation('drill', '--application', work / 'no-host', success=False)
        operation('status', success=False)
        require(not (vault_path / (identifier + '.ok')).exists(), 'Failed repeat drill invalidates the previous proof')
        operation('drill', offline=True)
        recheck = work / 'short.json'
        write_file(recheck, encode(settings | {'intervalSeconds': 1}))
        second = operation('tick', '--policy', recheck)
        third = operation('tick', '--policy', recheck)
        require(second['set'] != third['set'] and not path.exists() and not (vault_path / (identifier + '.ok')).exists()
                and {p.name for p in vault_path.glob('*.cob')} == {second['set'], third['set']}
                and vault.verified(second['set']) and operation('status')['set'] == third['set'],
                'Scheduled backup verifies each generation before keeping exactly the two newest verified sets')
        out = work / 'export'
        out.mkdir(mode=0o700)
        key_out = keys / 'transfer'
        operation('keygen', '--key', key_out)
        options = ['--destination', out, '--transfer-key', key_out]
        operation('export', *options, '--tenant', str(uuid4()), success=False)
        operation('export', *options, '--tenant', tenant, '--transfer-key', key_path, success=False)
        require(operation('export', *options, '--tenant', tenant, offline=True)['result'] == 'exported'
                and attachment not in (out / 'tenant.cot').read_bytes(), 'Single tenant export requires a separate key')
        staged = work / 'staging'
        args = ['--vault', out, '--key', key_out, '--destination', staged, '--installation', settings['installation']]
        operation('stage', *args, '--tenant', str(uuid4()), success=False)
        operation('stage', *args, '--tenant', tenant, '--key', key_path, success=False)
        require(not staged.exists(), 'Wrong context or key cannot create a recovery directory')
        result = operation('stage', *args, '--tenant', tenant, offline=True)
        for table in staged.glob('*.json'):
            if table.name == 'scope.json':
                continue
            field = 'id' if table.name == 'tenancy.tenant.json' else 'tenant_id'
            assert all(row[field] == tenant for row in json.loads(table.read_bytes()))
        require(result['result'] == 'staged' and (staged / key).read_bytes() == attachment
                and not list(staged.glob('time_tracking.*.json'))
                and not list(staged.glob('payroll.*.json'))
                and not (staged / 'projects.period_receipt.json').exists()
                and not (staged / 'projects.inbox_position.json').exists()
                and not list(staged.glob('personnel.absence_*.json'))
                and not list(staged.glob('personnel.work_*.json'))
                and not (staged / 'identity.access_grant.json').exists()
                and not (staged / 'identity.offline_revision.json').exists()
                and not (staged / 'identity.account.json').exists() and not (staged / 'keys').exists()
                and not list(staged.glob('portal.*.json'))
                and all((staged / ('crm.' + name + '.json')).exists() for name in ('number_series_edition', 'number_series_floor', 'customer_number_claim', 'property_number_claim'))
                and not (staged / 'crm.property_create_receipt.json').exists(),
                'Staging restores only scoped business rows and files, excluding credentials and platform accounts')
        present = {path.relative_to(staged).as_posix(): path.read_bytes()
                   for path in (staged / 'documents').rglob('*') if path.is_file()}
        entitled = {path: value for path, value in attachments.items() if path.startswith(f'documents/{tenant}/')}
        require(present == entitled and len(entitled) == 2, 'The exported tenant gets its two exact files and no foreign object')
        require(not (staged / 'library').exists(), 'No objects from another document library appear in this export')
        second_out = work / 'files-export'
        second_out.mkdir(mode=0o700)
        second_stage = work / 'files-stage'
        office = sql("""SELECT r.tenant_id FROM documents.recognized_text r WHERE EXISTS
            (SELECT 1 FROM documents.document_record d WHERE r.tenant_id = d.tenant_id AND d.incoming)
            ORDER BY r.version_id LIMIT 1""").stdout.strip()
        operation('export', '--destination', second_out, '--transfer-key', key_out, '--tenant', office, offline=True)
        operation('stage', '--vault', second_out, '--key', key_out, '--destination', second_stage, '--installation',
                  settings['installation'], '--tenant', office, offline=True)
        exported = {p.relative_to(second_stage).as_posix(): p.read_bytes()
                    for p in (second_stage / 'library').rglob('*') if p.is_file()}
        expected = {key: value for key, value in library.items() if key.startswith(f'library/{office}/')}
        ocr = json.loads((second_stage / 'documents.recognized_text.json').read_bytes())
        records = json.loads((second_stage / 'documents.document_record.json').read_bytes())
        require(records and not any(r['incoming'] for r in records),
                'Tenant transfer omits the lock of a non-exported private replacement')
        require(len(ocr) >= 2 and all(r['tenant_id'] == office for r in ocr)
                and any('HALLE' in r['content'] for r in ocr) and len(expected) >= 5 and len(expected) < len(library)
                and exported == expected and not (second_stage / 'documents.quarantine.json').exists()
                and not (second_stage / 'documents.search_segment.json').exists()
                and not list(second_stage.glob('portal.*.json'))
                and all(v['state'] == 'ready' for v in json.loads((second_stage / 'documents.file_version.json').read_bytes())),
                'The document tenant receives its exact ready versions without quarantine bytes')
        operation('stage', *args, '--tenant', tenant, success=False)
        path = vault_path / third['set']
        raw = path.read_bytes()
        write_file(path, raw[:-2], replace=True)
        operation('status', success=False)
        require(store.get(key) == attachment, 'Post-verification damage invalidates status and leaves the source intact')
        sql("UPDATE craftos_host.capability SET version=2 WHERE key='foundation'")
        try:
            unavailable = operation('snapshot')['set']
        finally:
            sql("UPDATE craftos_host.capability SET version=1 WHERE key='foundation'")
        error = operation('drill', success=False, offline=True)
        operation('status', success=False)
        require('HTTP 503' in error and not (vault_path / (unavailable + '.ok')).exists(),
                'An intact archive whose restored Host fails readiness never receives a successful proof')
