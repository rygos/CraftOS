"""Fixed, non-sensitive diagnostics for the disposable assembly restore smoke test."""
import re

_GUARDS = (
    ('catalog-runtime', 'catalog.runtime_grants_ok()'),
    ('catalog-pricing', 'catalog.pricing_grants_ok()'),
    ('catalog-assemblies', 'catalog.assemblies_grants_ok()'),
    ('assembly-ledger', 'catalog.assembly_number_ledger_ok()'),
    ('crm-number-series', 'crm.number_series_grants_ok()'),
    ('period-transfer', 'time_tracking.period_transfer_metadata_grants_ok()'),
)
_RUNTIME = 'SET ROLE craftos_host_runtime; SET search_path=pg_catalog; '
_HEX = re.compile(r'[0-9a-f]{64}')
_CATEGORIES = ('policy', 'constraint', 'column', 'index', 'trigger', 'function')
# Test-only, fixed metadata projection of the ledger digest. Do not execute or
# parse a definition fetched from the restored database. Never return hashes,
# object names or SQL errors in the CI diagnostic.
_CATEGORY_SQL = """SELECT split_part(k,'/',1), encode(sha256(convert_to(
    string_agg(k || '=' || v,E'\\n' ORDER BY k COLLATE "C"),'UTF8')),'hex')
            FROM (
                SELECT 'policy/'||c.relname||'/'||p.polname AS k,
                    concat_ws('|',p.polcmd,p.polpermissive,
                        (SELECT string_agg(coalesce(r.rolname,'PUBLIC'),',' ORDER BY coalesce(r.rolname,'PUBLIC') COLLATE "C")
                         FROM unnest(p.polroles) AS roles(role_id) LEFT JOIN pg_roles r ON r.oid=roles.role_id),
                        coalesce(pg_get_expr(p.polqual,p.polrelid,false),'-'),
                        coalesce(pg_get_expr(p.polwithcheck,p.polrelid,false),'-')) AS v
                FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                WHERE c.relnamespace='catalog'::regnamespace
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt')
                UNION ALL
                SELECT 'constraint/'||c.relname||'/'||q.conname,
                    concat_ws('|',q.convalidated,q.condeferrable,q.condeferred,pg_get_constraintdef(q.oid,false))
                FROM pg_constraint q JOIN pg_class c ON c.oid=q.conrelid
                WHERE c.relnamespace='catalog'::regnamespace
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR ((c.relname='assembly_head' OR c.relname='assembly_version') AND q.conname LIKE 'assembly_number_%'))
                UNION ALL
                SELECT 'column/'||c.relname||'/'||a.attname,
                    concat_ws('|',a.attnotnull,format_type(a.atttypid,a.atttypmod),a.attidentity,a.attgenerated,
                        coalesce(pg_get_expr(d.adbin,d.adrelid,false),'-'),coalesce(coll.collname,'-'))
                FROM pg_attribute a JOIN pg_class c ON c.oid=a.attrelid
                LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                LEFT JOIN pg_collation coll ON coll.oid=a.attcollation
                WHERE c.relnamespace='catalog'::regnamespace AND a.attnum>0 AND NOT a.attisdropped
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR (c.relname='assembly_head' AND a.attname='number_claim_id'))
                UNION ALL
                SELECT 'index/'||c.relname||'/'||i.relname,concat_ws('|',x.indisvalid,x.indisready,pg_get_indexdef(i.oid))
                FROM pg_index x JOIN pg_class c ON c.oid=x.indrelid JOIN pg_class i ON i.oid=x.indexrelid
                WHERE c.relnamespace='catalog'::regnamespace
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR ((c.relname='assembly_head' OR c.relname='assembly_version') AND i.relname LIKE 'assembly_number_%'))
                UNION ALL
                SELECT 'trigger/'||c.relname||'/'||t.tgname,concat_ws('|',t.tgenabled,pg_get_triggerdef(t.oid,false))
                FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid
                WHERE c.relnamespace='catalog'::regnamespace AND NOT t.tgisinternal
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR (c.relname='assembly_head' AND t.tgname LIKE 'assembly_number_%'))
                UNION ALL
                SELECT 'function/'||p.proname||'/'||pg_get_function_identity_arguments(p.oid),
                    concat_ws('|',r.rolname,p.provolatile,p.prosecdef,p.proisstrict,
                        array_to_string(p.proconfig,','),pg_get_functiondef(p.oid))
                FROM pg_proc p JOIN pg_roles r ON r.oid=p.proowner
                WHERE p.pronamespace='catalog'::regnamespace AND
                     (p.proname='assembly_number_pattern_ok' OR p.proname='assembly_number_format'
                      OR p.proname='assembly_number_exact' OR p.proname='require_assembly_number_claim'
                      OR p.proname='guard_assembly_number_floor' OR p.proname='advance_assembly_number_floor'
                      OR p.proname='assembly_number_ledger_digest')
            ) AS definitions
GROUP BY split_part(k,'/',1)"""


def _query(query, name, statement):
    try:
        return query(name, statement)
    except Exception:
        # The command wrapper may include local paths or server errors.
        return None


def _boolean(value):
    return {'t': 'true', 'f': 'false', '': 'null'}.get(value, 'error')


def _compare_hashes(left, right):
    if not all(isinstance(value, str) and _HEX.fullmatch(value) for value in (left, right)):
        return 'error'
    return 'same' if left == right else 'different'


def _categories(value):
    if not isinstance(value, str):
        return {}
    result = {}
    for row in value.splitlines():
        fields = row.split('|')
        if (len(fields) != 2 or fields[0] not in _CATEGORIES or fields[0] in result
                or not _HEX.fullmatch(fields[1])):
            return {}
        result[fields[0]] = fields[1]
    return result if set(result) == set(_CATEGORIES) else {}

# Fixed public identifiers from the migration, including PG18's generated
# names for explicitly NOT NULL columns. No unexpected database name is printed.
_CONSTRAINT_KEYS = (
    'assembly_number_edition/assembly_number_edition_tenant_id_not_null',
    'assembly_number_edition/assembly_number_edition_revision_not_null',
    'assembly_number_edition/assembly_number_edition_mode_not_null',
    'assembly_number_edition/assembly_number_edition_pattern_not_null',
    'assembly_number_edition/assembly_number_edition_digits_not_null',
    'assembly_number_edition/assembly_number_edition_prior_fence_not_null',
    'assembly_number_edition/assembly_number_edition_fence_revision_not_null',
    'assembly_number_edition/assembly_number_edition_prior_floor_not_null',
    'assembly_number_edition/assembly_number_edition_next_floor_not_null',
    'assembly_number_edition/assembly_number_edition_actor_id_not_null',
    'assembly_number_edition/assembly_number_edition_membership_id_not_null',
    'assembly_number_edition/assembly_number_edition_reason_not_null',
    'assembly_number_edition/assembly_number_edition_occurred_at_not_null',
    'assembly_number_edition/assembly_number_edition_pk',
    'assembly_number_edition/assembly_number_edition_fence',
    'assembly_number_edition/assembly_number_edition_prior_fk',
    'assembly_number_edition/assembly_number_edition_chain',
    'assembly_number_edition/assembly_number_edition_mode',
    'assembly_number_edition/assembly_number_edition_reason',
    'assembly_number_edition/assembly_number_edition_pattern',
    'assembly_number_edition/assembly_number_edition_range',
    'assembly_number_edition/assembly_number_edition_scope',
    'assembly_number_floor/assembly_number_floor_tenant_id_not_null',
    'assembly_number_floor/assembly_number_floor_fence_revision_not_null',
    'assembly_number_floor/assembly_number_floor_next_value_not_null',
    'assembly_number_floor/assembly_number_floor_pk',
    'assembly_number_floor/assembly_number_floor_edition_fk',
    'assembly_number_floor/assembly_number_floor_range',
    'assembly_number_claim/assembly_number_claim_tenant_id_not_null',
    'assembly_number_claim/assembly_number_claim_id_not_null',
    'assembly_number_claim/assembly_number_claim_head_id_not_null',
    'assembly_number_claim/assembly_number_claim_number_not_null',
    'assembly_number_claim/assembly_number_claim_kind_not_null',
    'assembly_number_claim/assembly_number_claim_actor_id_not_null',
    'assembly_number_claim/assembly_number_claim_membership_id_not_null',
    'assembly_number_claim/assembly_number_claim_first_version_id_not_null',
    'assembly_number_claim/assembly_number_claim_first_revision_not_null',
    'assembly_number_claim/assembly_number_claim_origin_not_null',
    'assembly_number_claim/assembly_number_claim_prior_fence_not_null',
    'assembly_number_claim/assembly_number_claim_fence_revision_not_null',
    'assembly_number_claim/assembly_number_claim_prior_floor_not_null',
    'assembly_number_claim/assembly_number_claim_next_floor_not_null',
    'assembly_number_claim/assembly_number_claim_occurred_at_not_null',
    'assembly_number_claim/assembly_number_claim_pk',
    'assembly_number_claim/assembly_number_claim_head_unique',
    'assembly_number_claim/assembly_number_claim_number_unique',
    'assembly_number_claim/assembly_number_claim_fence',
    'assembly_number_claim/assembly_number_claim_auto_sequence',
    'assembly_number_claim/assembly_number_claim_head_pin',
    'assembly_number_claim/assembly_number_claim_receipt_pin',
    'assembly_number_claim/assembly_number_claim_head_fk',
    'assembly_number_claim/assembly_number_claim_first_fk',
    'assembly_number_claim/assembly_number_claim_edition_fk',
    'assembly_number_claim/assembly_number_claim_kind',
    'assembly_number_claim/assembly_number_claim_first',
    'assembly_number_claim/assembly_number_claim_origin',
    'assembly_number_claim/assembly_number_claim_range',
    'assembly_number_claim/assembly_number_claim_scope',
    'assembly_create_receipt/assembly_create_receipt_tenant_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_actor_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_membership_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_request_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_claim_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_head_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_first_version_id_not_null',
    'assembly_create_receipt/assembly_create_receipt_kind_not_null',
    'assembly_create_receipt/assembly_create_receipt_digest_not_null',
    'assembly_create_receipt/assembly_number_receipt_pk',
    'assembly_create_receipt/assembly_number_receipt_exact',
    'assembly_create_receipt/assembly_number_receipt_claim_fk',
    'assembly_create_receipt/assembly_number_receipt_digest',
    'assembly_number_claim/assembly_number_claim_receipt_fk',
    'assembly_head/assembly_number_head_marker',
    'assembly_head/assembly_number_head_pin',
    'assembly_head/assembly_number_head_claim_fk',
    'assembly_version/assembly_number_version_pin',
)
_CONSTRAINT_FIELDS = ('definition', 'flags', 'keys', 'actions')
_CONSTRAINT_SQL = """WITH constraints AS (
    SELECT c.relname || '/' || q.conname AS k,
        jsonb_build_array(pg_get_constraintdef(q.oid,false)) AS definition,
        jsonb_build_array(q.contype,q.convalidated,q.condeferrable,q.condeferred,q.conenforced,
                          q.connoinherit,q.conislocal,q.coninhcount) AS flags,
        jsonb_build_array(q.conkey,q.confrelid::regclass::text,q.confkey) AS keys,
        jsonb_build_array(q.confupdtype,q.confdeltype,q.confmatchtype,q.confdelsetcols) AS actions
    FROM pg_constraint q JOIN pg_class c ON c.oid=q.conrelid
    WHERE c.relnamespace='catalog'::regnamespace
      AND (c.relname IN ('assembly_number_edition','assembly_number_floor',
                         'assembly_number_claim','assembly_create_receipt')
           OR (c.relname IN ('assembly_head','assembly_version') AND q.conname LIKE 'assembly_number_%'))
), known AS (
    SELECT * FROM constraints WHERE k IN (""" + ','.join("'" + key + "'" for key in _CONSTRAINT_KEYS) + """)
)
SELECT k, encode(sha256(convert_to(definition::text,'UTF8')),'hex'),
          encode(sha256(convert_to(flags::text,'UTF8')),'hex'),
          encode(sha256(convert_to(keys::text,'UTF8')),'hex'),
          encode(sha256(convert_to(actions::text,'UTF8')),'hex')
FROM known
UNION ALL
SELECT 'unknown', count(*)::text, '-', '-', '-'
FROM constraints WHERE k NOT IN (SELECT k FROM known)"""


def _constraint_rows(value):
    if not isinstance(value, str) or len(value) > 40000:
        return None
    known, unknown = {}, None
    for row in value.splitlines():
        parts = row.split('|')
        if len(parts) != 5:
            return None
        key, *values = parts
        if key == 'unknown':
            if unknown is not None or not re.fullmatch(r'[0-9]{1,9}', values[0]) or values[1:] != ['-'] * 3:
                return None
            unknown = int(values[0])
        elif key in _CONSTRAINT_KEYS and key not in known and all(_HEX.fullmatch(v) for v in values):
            known[key] = values
        else:
            return None
    return (known, unknown) if unknown is not None else None


# One fixed, public CHECK from the migration. Display only reconstructed tokens
# if the complete expression matches the known public predicate. Parentheses
# and casts are retained for diagnosis, never used to approve readiness.
_RANGE_KEY = 'assembly_number_edition/assembly_number_edition_range'
_RANGE_SQL = """SELECT pg_get_constraintdef(q.oid,false)
FROM pg_constraint q JOIN pg_class c ON c.oid=q.conrelid
WHERE c.relnamespace='catalog'::regnamespace
  AND c.relname='assembly_number_edition'
  AND q.conname='assembly_number_edition_range' AND q.contype='c'"""
_RANGE_TOKEN = re.compile(r"\s*(CHECK|prior_floor|next_floor|requested_first|historical_maximum|AND|OR|IS|NULL|>=|<=|\(|\)|::(?:bigint|integer|numeric)|'?(?:1000000000000|999999999999|1)'?)")
_RANGE_EXPECTED = (
    "CHECK prior_floor >= 1 AND prior_floor <= 1000000000000 AND "
    "next_floor >= prior_floor AND next_floor <= 1000000000000 AND "
    "requested_first IS NULL OR requested_first >= prior_floor AND requested_first <= 999999999999 AND "
    "historical_maximum IS NULL OR historical_maximum >= 1 AND historical_maximum <= 999999999999"
).split()


def _range_shape(value):
    if not isinstance(value, str) or not 1 <= len(value) <= 1024:
        return 'unexpected'
    tokens, flat, depth, position = [], [], 0, 0
    while position < len(value):
        match = _RANGE_TOKEN.match(value, position)
        if not match:
            return 'unexpected'
        token = match.group(1)
        position = match.end()
        if token.startswith("'") != token.endswith("'"):
            return 'unexpected'
        tokens.append(token)
        if token == '(':
            depth += 1
        elif token == ')':
            depth -= 1
            if depth < 0:
                return 'unexpected'
        elif token.startswith('::'):
            # No casts on column names or other expressions.
            if not flat or flat[-1] not in ('1', '999999999999', '1000000000000'):
                return 'unexpected'
        else:
            flat.append(token.strip("'"))
    if depth or flat != _RANGE_EXPECTED or tokens[:2] != ['CHECK', '('] or tokens[-1] != ')':
        return 'unexpected'
    return ' '.join(tokens)


def _constraint_differences(query, source, restored):
    left, right = (_constraint_rows(_query(query, name, _RUNTIME + _CONSTRAINT_SQL))
                   for name in (source, restored))
    if left is None or right is None:
        return ['constraint-details=error']
    before, after = left[0], right[0]
    fields = [f'constraint-unknown-count={left[1]}/{right[1]}']
    for key in _CONSTRAINT_KEYS:
        if key not in before and key not in after:
            continue
        if key not in before:
            fields.append(f'constraint:{key}=extra')
        elif key not in after:
            fields.append(f'constraint:{key}=missing')
        else:
            differences = [field for field, a, b in zip(_CONSTRAINT_FIELDS, before[key], after[key]) if a != b]
            if differences:
                fields.append(f'constraint:{key}=' + ','.join(differences))
                if key == _RANGE_KEY and 'definition' in differences:
                    for label, name in (('source', source), ('restored', restored)):
                        shape = _range_shape(_query(query, name, _RUNTIME + _RANGE_SQL))
                        fields.append(f'edition-range-{label}=[{shape}]')
    return fields


def assembly_restore_diagnostic(query, source, restored):
    fields = []
    for label, fn in _GUARDS:
        before = _boolean(_query(query, source, _RUNTIME + 'SELECT ' + fn))
        after = _boolean(_query(query, restored, _RUNTIME + 'SELECT ' + fn))
        fields.append(f'{label}={before}/{after}')
    function = 'SELECT catalog.assembly_number_ledger_ok()'
    fields.append('assembly-privileged-view=' + _boolean(_query(query, source, function))
                  + '/' + _boolean(_query(query, restored, function)))
    statement = _RUNTIME + 'SELECT catalog.assembly_number_ledger_digest()'
    left, right = (_query(query, name, statement) for name in (source, restored))
    fields.append('assembly-digest=' + _compare_hashes(left, right))
    left, right = (_categories(_query(query, name, _RUNTIME + _CATEGORY_SQL)) for name in (source, restored))
    for label in _CATEGORIES:
        fields.append(f'digest-{label}=' + _compare_hashes(left.get(label), right.get(label)))
    if _compare_hashes(left.get('constraint'), right.get('constraint')) == 'different':
        fields.extend(_constraint_differences(query, source, restored))
    return ' '.join(fields)
