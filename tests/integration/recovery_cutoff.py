"""Functional cutoff sample for #411, using the existing P03 UBL and first isolated restore.

Run via tests/integration/host_smoke.py --recovery. The snapshot timestamp is the
start of the protected capture. The synchronous return of snapshot separates A
and B. This sample makes no completeness, RPO or RTO claim.
"""
from datetime import datetime, timezone
from hashlib import sha256
import json
from uuid import UUID


def prepare_cutoff(source, sql, require):
    # quote_to_invoice_smoke already issued and checked this unique synthetic original.
    # Locate it once in the disposable source. All business reads go through the same API.
    row, = sql("""SELECT tenant_id, company_id, file_id, id, digest FROM billing.issued_invoice
                  WHERE purpose='standard' AND format='ubl'
                    AND content::jsonb #>> '{Terms,OrderReference}' = 'BAU-539'""").stdout.splitlines()
    tenant, company, file_id, first_id, digest = row.split('|')
    area = f'/{tenant}/billing/companies/{company}'
    path = area + '/files/' + file_id
    account = source('a')['userId']

    def original(call, item):
        url = area + '/invoices/' + item['document']['id'] + '/original'
        data = call('a', url, ubl_original=True)
        if not data or sha256(data).hexdigest().upper() != item['digest']:
            raise RuntimeError('Downloaded UBL bytes do not match the issued digest')
        return data

    before = source('a', path)
    first, = before['invoices']
    require(before['status'] == 'issued' and first['document']['id'] == first_id and first['digest'] == digest
            and first['document']['issuedBy'] == account and not before['terms']['rule']['autoDispatch'],
            'Source A is the unique synthetic P03 invoice without automatic delivery')
    expected = original(source, first)

    def after_snapshot(manifest):
        # Only after snapshot returned and the selected archive authenticated. B is a new
        # numbered credit note in the same file. It leaves the original A bytes intact.
        require(tenant in manifest['tenants'], 'Selected set includes the invoice tenant')
        utc = datetime.fromtimestamp(manifest['snapshot'], timezone.utc).isoformat(timespec='microseconds')
        draft = source('a', path + '/correction', method='POST', body={
            'revision': before['revision'], 'digest': before['digest'], 'invoiceId': first_id,
            'invoiceDigest': digest, 'action': 'cancel', 'confirmed': True, 'reason': 'Synthetische Sicherungsprobe'})
        after = source('a', path, method='POST', body={'revision': draft['revision'], 'digest': draft['digest'],
                                                      'action': 'issue', 'confirmed': True})
        second, prior = after['invoices']
        second_id = second['document']['id']
        require(after['status'] == 'cancelled' and prior == first and second_id != first_id
                and second['document']['terms']['correction']['source']['id'] == first_id
                and second['document']['number'] != first['document']['number'] and second['digest'] != digest
                and source('a', path)['invoices'] == [second, first] and original(source, first) == expected,
                'Intact source contains distinct B and unchanged A after capture')
        later = original(source, second)

        def verify_target(target, query, name):
            # The complete file history is unpaginated. A missing download alone cannot prove absence.
            require(target is not source and name.startswith('period_test_') and target('a')['userId'] == account,
                    'Fresh client on the isolated restore has the same synthetic account')
            restored = target('a', path)
            require(restored['status'] == 'issued' and restored['invoices'] == [first]
                    and original(target, first) == expected,
                    'Fresh restored client sees only A in the same file and opens its exact original')
            target('a', area + '/invoices/' + second_id + '/original', expected=404, ubl_original=True)
            require(query(name, f"""SELECT current_database(), id FROM billing.issued_invoice
                                    WHERE id IN ('{UUID(first_id)}', '{UUID(second_id)}')""") == name + '|' + first_id
                    and original(target, first) == expected,
                    'Isolated database contains A alone and archive access remains authorized after B lookup')
            require(source('a', path)['invoices'] == [second, first] and original(source, second) == later,
                    'Source still serves the unchanged B original after the target check')
            print('Recovery cutoff:', json.dumps({'set': manifest['set'], 'snapshotUtc': utc, 'target': name,
                                                  'A': first_id, 'B': second_id,
                                                  'sha256A': digest, 'sha256B': second['digest']}, sort_keys=True))

        return verify_target

    return after_snapshot
