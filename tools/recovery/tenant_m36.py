"""Validate the recorded internal M36 series, never allocate or reconstruct numbers."""
from datetime import date
from decimal import Decimal
import re

from .tenant_numbers import identifier, keyed, natural, require, timestamp
from .vault import RecoveryError, strict_json

LIMIT = 1_000_000_000
SCOPE = {'tenant_id': 'uuid', 'company_id': 'uuid'}
# pg_catalog.format_type plus '?' for a nullable column. Check even empty tables.
SCHEMA = {
    'tenant': {'id': 'uuid', 'name': 'character varying(120)', 'revision': 'bigint',
               'creator_id': 'uuid', 'request_id': 'uuid'},
    'company': {'tenant_id': 'uuid', 'id': 'uuid', 'name': 'character varying(120)', 'group_id': 'uuid?'},
    'company_module': SCOPE | {'code': 'character varying(8)', 'enabled': 'boolean'},
    'audit': {'tenant_id': 'uuid', 'revision': 'bigint', 'actor_id': 'uuid', 'action': 'character varying(40)',
              'subject_id': 'uuid?', 'company_id': 'uuid?', 'occurred_at': 'timestamp with time zone'},
    'letterhead': SCOPE | {'id': 'uuid', 'lines': 'character varying(600)'},
    'number_series': SCOPE | {
        'id': 'uuid', 'prefix': 'character varying(16)', 'next_number': 'bigint',
        'letterhead_id': 'uuid', 'profile': 'character varying(32)'},
    'number_edition': SCOPE | {
        'series_id': 'uuid', 'revision': 'bigint', 'next_number': 'bigint', 'letterhead_id': 'uuid',
        'profile': 'character varying(32)', 'evidence': 'character varying(128)', 'review': 'character varying(32)',
        'mode': 'character varying(9)', 'separator': 'character varying(1)', 'digits': 'integer',
        'change_reason': 'character varying(120)?'},
    'company_document': SCOPE | {
        'id': 'uuid', 'series_id': 'uuid', 'request_id': 'uuid', 'sequence_number': 'bigint',
        'document_date': 'date', 'title': 'character varying(120)', 'net_amount': 'numeric(11,2)',
        'tax_amount': 'numeric(11,2)', 'gross_amount': 'numeric(12,2)', 'currency': 'character varying(3)',
        'snapshot': 'jsonb'},
}
OLD_EDITION = SCHEMA['number_edition'].keys() - {'mode', 'separator', 'digits', 'change_reason'}


def check_schema(db, sql):
    actual = sql(db, """
        SELECT jsonb_object_agg(relname, cols) FROM (
          SELECT c.relname, jsonb_object_agg(a.attname, pg_catalog.format_type(a.atttypid, a.atttypmod)
                    || CASE WHEN a.attnotnull THEN '' ELSE '?' END) AS cols
          FROM pg_catalog.pg_class c JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid
          WHERE c.relnamespace = 'tenancy'::regnamespace AND c.relkind = 'r'
            AND c.relname IN ('tenant','company','company_module','audit','letterhead','number_series','number_edition','company_document')
            AND a.attnum > 0 AND NOT a.attisdropped GROUP BY c.relname
        ) AS actual;""")
    require(strict_json(actual) == SCHEMA)


# Immutable RuleVersion values from Tenancy/Jurisdictions. No inference of approval.
RULES = {
    'DE-REGEL-2026.1': ('DE', '2026-01-01', '2026-12-31', 1900, 'UStG-12-1/2026-12-17', 'pending',
                        'Interner Rechenbeleg zum deutschen Regelsteuersatz'),
    'XZ-TEST-2026.1': ('XZ', '2026-01-01', '2026-06-30', 1250, 'P01-11/XZ-A', 'synthetic',
                       'Synthetische Prüfung, erstes Halbjahr'),
    'XZ-TEST-2026.2': ('XZ', '2026-07-01', '2026-12-31', 1500, 'P01-11/XZ-B', 'synthetic',
                       'Synthetische Prüfung, zweites Halbjahr'),
}


def label(value, header=False):
    require(isinstance(value, str) and value == value.strip() and value
            and len(value.encode('utf-16-le')) <= (1200 if header else 240)
            and value.count('\n') <= (5 if header else 0)
            and not re.search(r'[\x00-\x09\x0b-\x1f\x7f-\x9f]', value))


def check_document(row, edition, prefix, lines):
    snap = row['snapshot']
    require(type(snap) is dict and set(snap) == set(
        'Id Edition Sequence Number DocumentDate Company Letterhead Title NetCents TaxCents GrossCents Profile Rounding'.split()))
    sequence = natural(row['sequence_number'], 1, LIMIT - 1)
    number = prefix + edition['separator'] + str(sequence).zfill(edition['digits'])
    label(row['title'])
    label(snap['Company'])  # A later rename must not rewrite the historical issuer.
    require(snap['Id'] == row['id'] and natural(snap['Edition']) == edition['revision']
            and natural(snap['Sequence']) == sequence and snap['Number'] == number
            and snap['Letterhead'] == lines and snap['Title'] == row['title']
            and snap['Rounding'] == 'cent-away-from-zero-v1' and row['currency'] == 'EUR')
    country, start, end, rate, evidence, review, purpose = RULES[edition['profile']]
    day = row['document_date']
    require(day == snap['DocumentDate'] and day == date.fromisoformat(day).isoformat() and start <= day <= end)
    profile = snap['Profile']
    require(isinstance(profile, dict) and natural(profile['StandardRateBasisPoints']) == rate and profile == {
        'Country': country, 'Version': edition['profile'], 'From': start, 'Until': end,
        'StandardRateBasisPoints': rate, 'Currency': 'EUR', 'Evidence': evidence, 'Review': review, 'Purpose': purpose})
    net = natural(snap['NetCents'], 1, 99_999_999_999)
    tax = (net * rate + 5000) // 10000
    require(natural(snap['TaxCents'], 0) == tax and natural(snap['GrossCents']) == net + tax)
    for field, cents in [('net_amount', net), ('tax_amount', tax), ('gross_amount', net + tax)]:
        amount = row[field]
        if type(amount) is Decimal:
            # numeric(12,2) at most. Even zero can carry an extreme exponent and compare equal.
            require(amount.is_finite() and -2 <= amount.adjusted() <= 9)
        require(type(amount) in (int, Decimal) and amount == Decimal(cents).scaleb(-2))
    return sequence


def history(data, *, legacy=False):
    try:
        if legacy:
            return _legacy(data)
        _history(data)
    except (KeyError, ValueError, TypeError) as error:
        raise RecoveryError('Ungültige Rechenbeleg-Historie im Mandantenexport.') from error


def _legacy(data):
    # Only recorded references and the old D6 format. Never infer intervening issues or a start.
    issues = keyed((r for r in data['tenancy.audit'] if r.get('action') == 'document.issued'),
                   lambda r: (identifier(r['company_id']), identifier(r['subject_id'])))
    if not issues and not any(data['tenancy.' + t] for t in ('number_series', 'number_edition', 'company_document')):
        return
    identifier(data['tenancy.tenant'][0]['id'])
    companies = keyed(data['tenancy.company'], lambda r: identifier(r['id']))

    def key(row):
        return identifier(row['company_id']), identifier(row['id'])

    headers = keyed(data['tenancy.letterhead'], key)
    series = keyed(data['tenancy.number_series'], key)
    keyed(series.values(), lambda r: (r['company_id'], r['prefix']))
    for (company, _), head in series.items():
        require(company in companies and (company, identifier(head['letterhead_id'])) in headers
                and re.fullmatch('[A-Z][A-Z0-9-]{0,15}', head['prefix']))
        natural(head['next_number'], 1, LIMIT)
    editions = keyed(data['tenancy.number_edition'], lambda r: natural(r['revision']))
    covered = set()
    for row in editions.values():
        require(row.keys() == OLD_EDITION)
        scope = identifier(row['company_id']), identifier(row['series_id'])
        require((scope[0], identifier(row['letterhead_id'])) in headers
                and natural(row['next_number'], 1, LIMIT - 1) <= series[scope]['next_number'])
        covered.add(scope)
    require(covered == series.keys())
    documents = keyed(data['tenancy.company_document'], key)
    require(issues.keys() <= documents.keys())
    keyed(documents.values(), lambda r: (r['company_id'], identifier(r['request_id'])))
    keyed(documents.values(), lambda r: (r['company_id'], r['series_id'], r['sequence_number']))
    for (company, doc_id), row in documents.items():
        scope = company, identifier(row['series_id'])
        head, snap = series[scope], row['snapshot']
        sequence = natural(row['sequence_number'], 1, LIMIT - 1)
        edition = editions[natural(snap['Edition'])]
        require(scope == (edition['company_id'], edition['series_id'])
                and edition['next_number'] <= sequence < head['next_number']
                and snap['Id'] == doc_id and natural(snap['Sequence']) == sequence
                and snap['Number'] == head['prefix'] + '-' + str(sequence).zfill(6))


def _history(data):
    tenant, = data['tenancy.tenant']
    identifier(tenant['id'])
    identifier(tenant['request_id'])
    label(tenant['name'])
    creator = identifier(tenant['creator_id'])
    last_revision = natural(tenant['revision'])
    companies = keyed(data['tenancy.company'], lambda row: identifier(row['id']))
    groups = keyed(data['tenancy.company_group'], lambda row: identifier(row['id']))
    for company in companies.values():
        label(company['name'])
        require(company['group_id'] is None or identifier(company['group_id']) in groups)
    for name, columns in SCHEMA.items():
        for row in data['tenancy.' + name]:
            require(row.keys() == columns.keys())
            if 'company_id' in row and not (name == 'audit' and row['company_id'] is None):
                require(identifier(row['company_id']) in companies)
    modules = keyed(data['tenancy.company_module'], lambda r: (r['company_id'], r['code']))
    for row in modules.values():
        require(isinstance(row['code'], str) and type(row['enabled']) is bool)

    def key(row):
        return row['company_id'], identifier(row['id'])

    headers = keyed(data['tenancy.letterhead'], key)
    series = keyed(data['tenancy.number_series'], key)
    editions = keyed(data['tenancy.number_edition'], lambda row: natural(row['revision']))
    documents = keyed(data['tenancy.company_document'], key)
    keyed(documents.values(), lambda r: (r['company_id'], identifier(r['request_id'])))
    prefixes = set()
    for row in series.values():
        prefix = row['prefix']
        require(isinstance(prefix, str) and re.fullmatch('[A-Z][A-Z0-9-]{0,15}', prefix)
                and (row['company_id'], prefix) not in prefixes)
        prefixes.add((row['company_id'], prefix))
        natural(row['next_number'], 1, LIMIT)

    # Only recorded tenant revisions order events. Neither wall time nor the
    # highest document number says which edition was in force or where it began.
    audit = keyed(data['tenancy.audit'], lambda r: natural(r['revision'], 1, last_revision))
    require(len(audit) == last_revision and audit[1]['action'] == 'tenant.created'
            and audit[1]['actor_id'] == creator)
    active, floors, available, enabled = {}, {}, {}, {}
    issuers = {}
    for revision, event in sorted(audit.items()):
        action, company = event['action'], event['company_id']
        require(isinstance(action, str) and 1 <= len(action) <= 40)
        identifier(event['actor_id'])
        timestamp(event['occurred_at'])
        subject = identifier(event['subject_id'], optional=True)
        if action in ('company.created', 'company.updated'):
            require(company and event['actor_id'] == creator and (action == 'company.created') == (company not in issuers))
            # The audit has no previous name. Bind snapshots within each naming
            # interval, but only the current one to today's company record.
            issuers[company] = None
            continue
        if action in ('module.M36.enabled', 'module.M36.disabled'):
            state = action == 'module.M36.enabled'
            require(company in issuers and event['actor_id'] == creator and subject is None
                    and enabled.get(company, False) != state)
            enabled[company] = state
            continue
        if action not in ('letterhead.created', 'series.created', 'series.updated', 'document.issued'):
            continue
        require(event['actor_id'] == creator and enabled.get(company) and subject)
        scope = company, subject
        if action == 'letterhead.created':
            lines = headers.pop(scope)['lines']
            label(lines, header=True)
            available[scope] = lines
        elif action == 'document.issued':
            row = documents.pop(scope)
            scope = company, identifier(row['series_id'])
            edition = active[scope]
            sequence = check_document(row, edition, series[scope]['prefix'], available[company, edition['letterhead_id']])
            issuer = row['snapshot']['Company']
            require(issuers[company] in (None, issuer))
            issuers[company] = issuer
            require(sequence >= floors[scope] if edition['mode'] == 'manual' else sequence == floors[scope])
            floors[scope] = sequence + 1
        else:
            row = editions.pop(revision)
            require((company, subject) == (row['company_id'], row['series_id']) and scope in series
                    and (action == 'series.created') == (scope not in active)
                    and (company, row['letterhead_id']) in available)
            start = natural(row['next_number'], 1, LIMIT - 1)
            require(start >= floors.get(scope, 1) and row['mode'] in ('automatic', 'manual')
                    and row['separator'] in ('-', '.'))
            natural(row['digits'], 1, 9)
            require((row['evidence'], row['review']) == RULES[row['profile']][4:6])
            if row['change_reason'] is None:
                require((row['mode'], row['separator'], row['digits']) == ('automatic', '-', 6)
                        and (scope not in active or active[scope]['change_reason'] is None))
            else:
                label(row['change_reason'])
            active[scope], floors[scope] = row, start

    require(issuers.keys() == companies.keys())
    for company, issuer in issuers.items():
        require(issuer is None or issuer == companies[company]['name'])
    require(enabled == {company: row['enabled'] for (company, code), row in modules.items() if code == 'M36'})
    require(not headers and not documents and not editions and active.keys() == series.keys())
    for scope, row in series.items():
        require(row['next_number'] == floors[scope] and row['profile'] == active[scope]['profile']
                and row['letterhead_id'] == active[scope]['letterhead_id'])
