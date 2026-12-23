"""Actual disposable number-ledger export and authenticated staging regressions."""
import json
from uuid import UUID, uuid4

from recovery.source import sql
from recovery.tenant import ASSEMBLY, CRM, PROFILE, TABLES, PRE_CRM_TABLES, POST_CRM_TABLES, tenant_data
from recovery.vault import Vault, encode, pack, unpack


def verify_number_exports(work, db, manifest, object_files, key, crm_scope, assembly_scope, operation, require):
    installation = manifest['site']
    crm_tenant = str(UUID(crm_scope['tenant'][1:]))
    assembly_tenant = str(UUID(assembly_scope[0].split('/')[1]))

    def actual(tenant, label):
        path = work / ('number-export-' + label)
        path.mkdir(mode=0o700)
        transfer = Vault(path, key, {'installation': installation, 'anchor': tenant})
        payload = tenant_data(db, manifest, object_files, transfer)
        info, files = unpack(payload)
        require(info['format'] == 'tenant-2' and info['profile'] == PROFILE and
                len({name for name in files if '/' not in name}) == 142 == len(TABLES),
                'New profile has precisely 142 scoped business table files')
        return transfer, info, files

    def stage(transfer, info, files, label, *, success=True, expected='staged'):
        archive = pack(info, files)
        transfer.seal('tenant.cot', archive, replace=True)
        target = work / ('number-profile-stage-' + label)
        args = ['--vault', transfer.path, '--key', key, '--destination', target,
                '--installation', installation, '--tenant', info['tenant']]
        result = operation('stage', *args, success=success, offline=True)
        if not success:
            require(not target.exists(), 'Invalid authenticated package never creates its inspection directory')
            return
        scope = json.loads((target / 'scope.json').read_bytes())
        require(result['result'] == expected and scope['format'] == info['format']
                and scope['continuationAuthorized'] is False and
                scope['inspectionOnly'] == (expected == 'inspected'),
                'Staging does not authorize continuation or retag a historical package')
        expected_files = files
        if expected == 'inspected':
            expected_files = files | {'crm.customer.json': encode([
                {k: v for k, v in row.items() if k not in ('request_id', 'request_digest')}
                for row in json.loads(files['crm.customer.json'])])}
            require(scope['inspectionRedactions'] == ['crm.customer.request_id', 'crm.customer.request_digest']
                    and all('request_id' not in row and 'request_digest' not in row
                            for row in json.loads((target / 'crm.customer.json').read_bytes())),
                    'Historical inspection omits replay-only fields from derived files')
        else:
            require(scope['inspectionRedactions'] == [], 'Current package is already free of private replay fields')
        require(all((target / name).read_bytes() == value for name, value in expected_files.items())
                and transfer.open('tenant.cot')[0] == archive,
                'Recorded business and object bytes survive inspection without rewriting the archive')
        return scope

    def assert_rows(info, files, tables):
        for table in tables:
            actual_rows = json.loads(files[table + '.json'])
            expected_rows = json.loads(sql(db, f"""SELECT coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text COLLATE "C"),'[]')
                    FROM {table} t WHERE tenant_id='{info['tenant']}'::uuid"""))
            require(actual_rows and actual_rows == expected_rows,
                    'Protected portable ledger equals actual recorded PostgreSQL rows')
        require('catalog.assembly_create_receipt.json' not in files and
                'crm.property_create_receipt.json' not in files, 'Private idempotency receipts never travel')

    crm, crm_info, crm_files = actual(crm_tenant, 'crm')
    assert_rows(crm_info, crm_files, CRM)
    require(all('request_id' not in row and 'request_digest' not in row
                for row in json.loads(crm_files['crm.customer.json'])),
            'New portable format excludes private customer request replay fields')
    stage(crm, crm_info, crm_files, 'crm-current')
    assembly, assembly_info, assembly_files = actual(assembly_tenant, 'assembly')
    assert_rows(assembly_info, assembly_files, ASSEMBLY)
    stage(assembly, assembly_info, assembly_files, 'assembly-current')

    def replace_row(files, table, function, index=0):
        name = table + '.json'
        rows = json.loads(files[name])
        assert rows
        function(rows[index])
        return files | {name: encode(rows)}

    def legacy(info, files):
        result = {name: value for name, value in files.items() if name not in {t + '.json' for t in ASSEMBLY}}
        heads = json.loads(result['catalog.assembly_head.json'])
        for row in heads:
            row.pop('number_claim_id')
        result['catalog.assembly_head.json'] = encode(heads)
        return {key: value for key, value in (info | {'format': 'tenant-1'}).items() if key != 'profile'}, result

    # Synthetic historical structural projections, not a reconstruction of a
    # lost real archive or a claim that the old application emitted this data.
    old_info, post_crm = legacy(crm_info, crm_files)
    # The historical exporter copied full customer rows, including replay
    # fields. Preserve their original bytes only in this synthetic V1
    # inspection fixture; the new exporter never emits them.
    post_crm['crm.customer.json'] = sql(db, f"""SELECT coalesce(jsonb_agg(to_jsonb(t)
        ORDER BY to_jsonb(t)::text COLLATE "C"),'[]') FROM crm.customer t
        WHERE tenant_id='{crm_tenant}'::uuid""").encode()
    require(len({name for name in post_crm if '/' not in name}) == 139 == len(POST_CRM_TABLES),
            'Historical post-CRM profile has exactly 139 table files')
    post_scope = stage(crm, old_info, post_crm, 'legacy-post', expected='inspected')
    require(post_scope['recordedHistory'] == 'legacy-with-crm-ledger',
            'Post-CRM historical package is labelled as inspection, not complete continuation evidence')
    pre_crm = {name: value for name, value in post_crm.items() if name not in {t + '.json' for t in CRM}}
    require(len({name for name in pre_crm if '/' not in name}) == 135 == len(PRE_CRM_TABLES),
            'Historical pre-CRM profile has exactly 135 table files')
    pre_scope = stage(crm, old_info, pre_crm, 'legacy-pre', expected='inspected')
    require(pre_scope['recordedHistory'] == 'legacy-without-crm-ledger',
            'Pre-CRM historical package never invents missing history')
    assembly_old_info, assembly_old = legacy(assembly_info, assembly_files)
    stage(assembly, assembly_old_info, assembly_old, 'legacy-assembly', expected='inspected')

    # Each altered package is authenticated with the synthetic transfer key.
    # This proves structural/semantic denial, not merely rejection of bad AES tags.
    for index, name in enumerate(CRM):
        bad = {k: v for k, v in crm_files.items() if k != name + '.json'}
        stage(crm, crm_info, bad, f'bad-crm-missing-{index}', success=False)
    stage(crm, old_info, post_crm | {'catalog.assembly_head.json':
                                   encode([{'tenant_id': crm_tenant, 'number_claim_id': None}])},
          'bad-legacy-marker', success=False)
    stage(crm, old_info, {k: v for k, v in post_crm.items() if k != CRM[0] + '.json'},
          'bad-legacy-partial', success=False)
    stage(crm, crm_info, replace_row(crm_files, CRM[2], lambda row: row.update(customer_id=str(uuid4()))),
          'bad-crm-subject', success=False)
    stage(crm, crm_info, replace_row(crm_files, CRM[1], lambda row: row.update(next=1)),
          'bad-crm-floor', success=False)
    stage(crm, crm_info, crm_files | {'crm.customer.json': post_crm['crm.customer.json']},
          'bad-private-customer-fields', success=False)
    stage(crm, crm_info, crm_files | {'crm.property_create_receipt.json': b'[]'},
          'bad-private-crm', success=False)
    stage(assembly, assembly_info | {'profile': 'unknown'}, assembly_files, 'bad-profile', success=False)
    stage(assembly, assembly_info, {k: v for k, v in assembly_files.items() if k != ASSEMBLY[0] + '.json'},
          'bad-assembly-missing', success=False)
    stage(assembly, assembly_info, replace_row(assembly_files, 'catalog.assembly_head',
                                              lambda row: row.pop('number_claim_id')),
          'bad-assembly-marker', success=False)
    stage(assembly, assembly_info, replace_row(assembly_files, ASSEMBLY[2],
                                              lambda row: row.update(first_version_id=str(uuid4()))),
          'bad-assembly-version', success=False)
    stage(assembly, assembly_info, replace_row(assembly_files, ASSEMBLY[2],
                                              lambda row: row.update(prior_fence=900)),
          'bad-assembly-fence', success=False)
    stage(assembly, assembly_info, replace_row(assembly_files, ASSEMBLY[0],
                                              lambda row: row.update(historical_maximum=999999999999)),
          'bad-assembly-history', success=False)
    stage(assembly, assembly_info, replace_row(assembly_files, ASSEMBLY[1],
                                              lambda row: row.update(next_value=1)),
          'bad-assembly-floor', success=False)
    stage(assembly, assembly_info, replace_row(assembly_files, ASSEMBLY[2],
                                              lambda row: row.update(tenant_id=str(uuid4()))),
          'bad-foreign-claim', success=False)
    duplicate = json.loads(assembly_files[ASSEMBLY[2] + '.json'])
    stage(assembly, assembly_info, assembly_files | {ASSEMBLY[2] + '.json': encode(duplicate + duplicate[:1])},
          'bad-duplicate-claim', success=False)
    name = ASSEMBLY[1] + '.json'
    stage(assembly, assembly_info, assembly_files | {name: assembly_files[name].replace(b'{"', b'{"next_value":1,"', 1)},
          'bad-duplicate-json-key', success=False)
    stage(assembly, assembly_info, assembly_files | {'catalog.assembly_create_receipt.json': b'[]'},
          'bad-private-assembly', success=False)
    stage(assembly, assembly_info, assembly_files | {f'library/{assembly_tenant}/{uuid4()}/{uuid4()}': b'extra'},
          'bad-orphan-object', success=False)
