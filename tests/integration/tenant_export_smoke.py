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

    def with_rows(files, table, rows):
        return files | {table + '.json': encode(rows)}

    def rows(files, table):
        return json.loads(files[table + '.json'])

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

    # Structural closure still applies to historical packages, regardless of
    # their explicitly absent business ledger; never invent missing history.
    legacy_customers = rows(pre_crm, 'crm.customer')
    stage(crm, old_info, with_rows(pre_crm, 'crm.customer',
          legacy_customers + [legacy_customers[0] | {'name': 'Forcierter doppelter Stamm'}]),
          'bad-legacy-duplicate-root', success=False)
    stage(crm, old_info, replace_row(pre_crm, 'crm.property', lambda row: row.update(customer_id=str(uuid4()))),
          'bad-legacy-property-root', success=False)
    stage(assembly, assembly_old_info, replace_row(assembly_old, 'catalog.assembly_version',
          lambda row: row.update(assembly_id=str(uuid4()))),
          'bad-legacy-assembly-version', success=False)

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
    customer_claims = rows(crm_files, CRM[2])
    customer_roots = rows(crm_files, 'crm.customer')
    property_claims = rows(crm_files, CRM[3])
    forged_property = property_claims[0] | {'number': 'UNVERIFIED-ALIAS', 'origin': 'manual',
        'actor_id': customer_roots[0]['creator_id'], 'sequence': None, 'edition': None}
    stage(crm, crm_info, with_rows(crm_files, CRM[3], property_claims + [forged_property]),
          'bad-property-extra-alias', success=False)

    import_index = next(i for i, row in enumerate(customer_claims) if row['origin'] == 'import')
    imported = customer_claims[import_index]
    import_links = rows(crm_files, 'crm.import_link')
    def matching_link(row):
        return row['kind'] == 'customer' and row['customer_id'] == imported['customer_id'] and row['actor_id'] == imported['actor_id']
    assert any(matching_link(row) for row in import_links)
    stage(crm, crm_info, with_rows(crm_files, 'crm.import_link', [row for row in import_links if not matching_link(row)]),
          'bad-crm-import-link', success=False)
    other_actor = str(uuid4())
    forged = replace_row(crm_files, CRM[2], lambda row: row.update(actor_id=other_actor), index=import_index)
    forged = with_rows(forged, 'crm.import_link',
                       [row | {'actor_id': other_actor} if matching_link(row) else row for row in import_links])
    stage(crm, crm_info, forged, 'bad-crm-import-creator', success=False)
    # Even a high enough root revision is not proof of two original import or
    # mixed import/backfill claims for a single root.
    room = with_rows(crm_files, 'crm.customer',
                     [row | {'revision': row['revision'] + 1} if row['id'] == imported['customer_id']
                      else row for row in customer_roots])
    stage(crm, crm_info, with_rows(room, CRM[2], customer_claims + [imported | {'number': 'UNVERIFIED-IMPORT'}]),
          'bad-crm-second-import', success=False)
    stage(crm, crm_info, with_rows(room, CRM[2], customer_claims + [
          imported | {'number': 'UNVERIFIED-LEGACY', 'origin': 'legacy_current', 'actor_id': None}]),
          'bad-crm-import-and-legacy', success=False)
    automatic_index = next(i for i, row in enumerate(customer_claims) if row['origin'] == 'automatic')
    stage(crm, crm_info, replace_row(crm_files, CRM[2], lambda row: row.update(actor_id=str(uuid4())),
                                    index=automatic_index),
          'bad-crm-auto-creator', success=False)
    by_subject = {}
    for claim in customer_claims:
        by_subject.setdefault(claim['customer_id'], []).append(claim)
    manual_id = next(subject for subject, members in by_subject.items()
                     if all(row['origin'] == 'manual' for row in members))
    manual = by_subject[manual_id]
    stage(crm, crm_info, with_rows(crm_files, CRM[2],
                                  [row | {'actor_id': other_actor} if row['customer_id'] == manual_id
                                   else row for row in customer_claims]),
          'bad-crm-manual-creator', success=False)
    limited = with_rows(crm_files, 'crm.customer',
                        [row | {'revision': len(manual)} if row['id'] == manual_id else row for row in customer_roots])
    stage(crm, crm_info, with_rows(limited, CRM[2], customer_claims + [manual[0] | {'number': 'UNVERIFIED-REV'}]),
          'bad-crm-claim-count', success=False)

    # Reformat only the first automatic edition's recorded roots to include
    # a literal leading digit. Those explicit older claims then match the
    # unchanged later pattern at much higher values. Raising the final
    # counter does not repair the impossible intervening edition start.
    editions = rows(crm_files, CRM[0])
    first = next(row for row in editions if row['kind'] == 'customer' and row['revision'] == 1)
    assert first['pattern'] == 'KD-{NR}' and first['mode'] == 'automatic'
    new_pattern = 'KD-9{NR}'
    replacements = {row['customer_id']: new_pattern.replace('{NR}', str(row['sequence']).zfill(first['digits']))
                    for row in customer_claims if row['origin'] == 'automatic' and row['edition'] == 1}
    assert replacements
    changed = with_rows(crm_files, CRM[0],
                        [row | {'pattern': new_pattern} if row == first else row for row in editions])
    changed = with_rows(changed, CRM[2],
                        [row | {'number': replacements[row['customer_id']]} if row['customer_id'] in replacements
                         else row for row in customer_claims])
    changed = with_rows(changed, 'crm.customer',
                        [row | {'number': replacements[row['id']]} if row['id'] in replacements
                         else row for row in customer_roots])
    # Make the final floor larger than all the earlier reformatted numbers.
    changed = with_rows(changed, CRM[1], [row | {'next': 100000} if row['kind'] == 'customer' else row
                                         for row in rows(crm_files, CRM[1])])
    stage(crm, crm_info, changed, 'bad-crm-intervening-edition', success=False)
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
    requests = {}
    for index, row in enumerate(duplicate):
        if row['request_id'] is not None:
            requests.setdefault(row['actor_id'], []).append((index, row['request_id']))
    owner_requests = next(items for items in requests.values() if len(items) >= 2)
    stage(assembly, assembly_info, replace_row(assembly_files, ASSEMBLY[2],
                                              lambda row: row.update(request_id=owner_requests[0][1]),
                                              index=owner_requests[1][0]),
          'bad-assembly-duplicate-request-provenance', success=False)
    stage(assembly, assembly_info, assembly_files | {ASSEMBLY[2] + '.json': encode(duplicate + duplicate[:1])},
          'bad-duplicate-claim', success=False)
    name = ASSEMBLY[1] + '.json'
    stage(assembly, assembly_info, assembly_files | {name: assembly_files[name].replace(b'{"', b'{"next_value":1,"', 1)},
          'bad-duplicate-json-key', success=False)
    stage(assembly, assembly_info, assembly_files | {'catalog.assembly_create_receipt.json': b'[]'},
          'bad-private-assembly', success=False)
    stage(assembly, assembly_info, assembly_files | {f'library/{assembly_tenant}/{uuid4()}/{uuid4()}': b'extra'},
          'bad-orphan-object', success=False)


def prepare_internal_series(call, site, require):
    """Use only the already enabled synthetic M36 company and its existing owner."""
    owner = site['actor']
    config = site['route'] + '/configuration'
    current = call(owner, config)
    values = {'prefix': 'PROBE', 'letterheadId': current['letterheads'][0]['id'], 'profile': 'DE-REGEL-2026.1'}
    created = call(owner, config + '/series', method='POST',
                   body=values | {'revision': current['revision'], 'next': 40})
    first = next(s for s in created['series'] if s['prefix'] == 'PROBE')
    path = config + '/series/' + first['id']
    request = {'edition': first['edition'], 'requestId': str(uuid4()), 'date': '2026-04-07',
               'title': 'Interne Probe', 'netCents': 50}
    old = call(owner, path + '/documents', method='POST', body=request)
    rule = {'mode': 'manual', 'separator': '.', 'digits': 4, 'confirmedNext': 100, 'reason': 'Prüfsprung'}
    changed = call(owner, path, method='PUT',
                   body=values | {'revision': old['revision'], 'next': 100, 'numbering': rule})
    active = next(s for s in changed['series'] if s['id'] == first['id'])
    require(old['document']['number'] == 'PROBE-000040' and active['start'] == active['next'] == 100,
            'M36 A has an explicit higher edition start before any allocation in that edition')

    def issue_next():
        body = request | {'edition': active['edition'], 'requestId': str(uuid4()), 'manualNumber': 'PROBE.0100'}
        issued = call(owner, path + '/documents', method='POST', body=body)
        require(issued['document']['number'] == 'PROBE.0100'
                and call(owner, path + '/documents', method='POST', body=body) == issued
                and call(owner, path + '/documents', method='POST', body=request)['document'] == old['document'],
                'M36 B issues once and replays both original requests across the edition boundary')

    return active | {'companyId': current['companyId']}, issue_next


def compare_internal_exports(before, after, series, require):
    def read(root, name):
        return json.loads((root / (name + '.json')).read_bytes())

    def rows(root, table, field='series_id'):
        return [r for r in read(root, 'tenancy.' + table) if r['company_id'] == series['companyId']
                and r[field] == series['id']]

    for root, live in [(before, 100), (after, 101)]:
        scope = read(root, 'scope')
        head, = rows(root, 'number_series', 'id')
        editions = sorted(rows(root, 'number_edition'), key=lambda r: r['revision'])
        docs = sorted(rows(root, 'company_document'), key=lambda r: r['sequence_number'])
        require(scope['profile'] == PROFILE and scope['continuationAuthorized'] is False
                and head['next_number'] == live and [e['next_number'] for e in editions] == [40, 100]
                and editions[-1]['revision'] == series['edition'] and editions[-1]['mode'] == 'manual'
                and [d['snapshot']['Number'] for d in docs] == (['PROBE-000040'] if live == 100
                                                               else ['PROBE-000040', 'PROBE.0100']),
                'Verified M36 archive retains edition start 100 and its own live counter ' + str(live))
    require(rows(before, 'number_edition') == rows(after, 'number_edition')
            and rows(before, 'company_document') == [d for d in docs if d['sequence_number'] == 40]
            and docs[-1]['snapshot']['Edition'] == series['edition'],
            'The two restored exports preserve historical documents and immutable edition rows')
