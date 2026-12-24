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
    return ' '.join(fields)
