"""Candidate active Format 2 contract. No production dispatch or Host marker.

These predicates handle only the active portal revision. They do not open
archives, authenticate callers, authorize staff or issue a recovery proof.
The caller must retain Vault.load's authenticated envelope, site, file and
policy checks, plus the full installation's barriers and fingerprint checks.
"""
import math
import os
from pathlib import Path
import re
import stat
from uuid import UUID

from .source import REQUIRED_TABLES, SCHEMAS, application_id, fingerprints, sql, valid_table_name
from .vault import PORTAL_PROFILE_MARKER, SET_NAME, RecoveryError, check, digest, encode, read_file


ACTIVE_PROFILE = 'portal-active-feedback-access-v1'
ACTIVE_MIGRATIONS = (
    '20261217041948_ReleasedCases',
    '20261217144052_OrderPost',
    '20261225120000_FeedbackLinkHistory',
    '20261226001000_FeedbackDerivedReleaseGate',
    '20261226002000_FeedbackInvitationRevisions',
    '20261226013500_FeedbackAccess',
)
ACTIVE_MARKER = encode({
    'format': 2, 'portal_profile': ACTIVE_PROFILE, 'portal_migrations': list(ACTIVE_MIGRATIONS),
}) + b'\n'
ACTIVE_TABLES = frozenset('portal.' + table for table in (
    '__ef_migrations_history', 'case_grant', 'case_rating', 'order_confirmation',
    'feedback_release_gate', 'feedback_invitation', 'feedback_terminal_claim',
    'feedback_receipt', 'feedback_revocation',
))
_FIELDS = frozenset({
    'format', 'set', 'snapshot', 'site', 'tenants', 'rows', 'application',
    'portal_profile', 'portal_migrations',
})
_ROW = re.compile(r'(0|[1-9][0-9]{0,18})\|([a-f0-9]{64})')
_EMPTY = digest(b'[]')


def _identifier(value):
    if type(value) is not str:
        return False
    try:
        parsed = UUID(value)
    except ValueError:
        return False
    return bool(parsed.int) and str(parsed) == value


def _row_count(value):
    match = _ROW.fullmatch(value) if type(value) is str else None
    check(match, 'Ungültiger Zeilenfingerabdruck.')
    count = int(match[1])
    check(count <= 2**63 - 1 and (count == 0) == (match[2] == _EMPTY),
          'Unstimmiger Zeilenfingerabdruck.')
    return count


def _check_tables(names):
    check(all(valid_table_name(name) for name in names) and len(names) == len(set(names))
          and REQUIRED_TABLES <= set(names)
          and {name for name in names if name.startswith('portal.')} == ACTIVE_TABLES,
          'Unvollständiges oder unerwartetes Sicherungsinventar.')


def check_active_inventory(rows, tenant_count):
    """Reject impossible metadata before target creation. Rows still require SQL validation."""
    check(type(rows) is dict, 'Sicherungsinventar fehlt.')
    _check_tables(rows)
    counts = {name: _row_count(value) for name, value in rows.items()}
    grants = counts['portal.case_grant']
    gates = counts['portal.feedback_release_gate']
    invitations = counts['portal.feedback_invitation']
    claims = counts['portal.feedback_terminal_claim']
    receipts = counts['portal.feedback_receipt']
    revocations = counts['portal.feedback_revocation']
    # Each gate starts one chain. Every subsequent revision accounts for
    # one superseded claim. Withdrawal after stars/skip is an annotation,
    # so it can add one revocation but never another terminal decision.
    replaced = invitations - gates
    withdrawn = claims - replaced - receipts
    check(counts['tenancy.tenant'] == tenant_count
          and counts['portal.__ef_migrations_history'] == len(ACTIVE_MIGRATIONS)
          and counts['portal.case_rating'] <= grants and counts['portal.order_confirmation'] <= grants
          and gates <= grants and (gates == 0) == (invitations == 0)
          and 0 <= replaced <= claims <= invitations
          and 0 <= withdrawn <= revocations <= withdrawn + receipts,
          'Anzahlen der aktiven Portalhistorie sind widersprüchlich.')


def validate_active_manifest(manifest):
    """Validate this exact full-manifest shape only. Never reinterpret an inactive set."""
    check(type(manifest) is dict and manifest.keys() == _FIELDS
          and type(manifest['format']) is int and manifest['format'] == 2
          and manifest['portal_profile'] == ACTIVE_PROFILE
          and type(manifest['portal_migrations']) is list
          and manifest['portal_migrations'] == list(ACTIVE_MIGRATIONS),
          'Unbekanntes aktives Portalprofil.')
    stamp = manifest['snapshot']
    tenants = manifest['tenants']
    check(type(manifest['set']) is str and SET_NAME.fullmatch(manifest['set'])
          and (type(stamp) is int or (type(stamp) is float and math.isfinite(stamp))) and stamp > 0
          and _identifier(manifest['site']) and type(tenants) is list and tenants
          and all(_identifier(tenant) for tenant in tenants) and tenants == sorted(set(tenants))
          and type(manifest['application']) is str and re.fullmatch('[0-9a-f]{64}', manifest['application']),
          'Ungültiges aktives Vollsicherungsmanifest.')
    check_active_inventory(manifest['rows'], len(tenants))


def active_restore_profile(manifest, app):
    """Only for an authenticated full manifest. Must precede any target creation."""
    validate_active_manifest(manifest)
    try:
        info = app.lstat()
        check(app.absolute() == app.resolve() and stat.S_ISDIR(info.st_mode)
              and info.st_uid == os.getuid(), 'Ungültiges Anwendungsverzeichnis.')
        # The existing application digest covers the marker AND all release files.
        check(application_id(app) == manifest['application'], 'Hostversion stimmt nicht.')
        check(read_file(app / PORTAL_PROFILE_MARKER, limit=1024) == ACTIVE_MARKER,
              'Aktive Anwendungsmarkierung stimmt nicht.')
    except OSError:
        raise RecoveryError('Anwendungsprofil nicht lesbar.') from None
    return ACTIVE_PROFILE


def _operator_sql():
    # Fixed sibling source, never a path or SQL provided by the archive.
    try:
        raw = read_file(Path(__file__).with_name('feedback_active.sql'), limit=65536)
    except OSError:
        raise RecoveryError('Aktive Portalprüfung fehlt.') from None
    check(digest(raw) == 'c892911e668b8abfaa329027a51ed72583ebee4d230c7645424d1dd41b791983',
          'Aktive Portalprüfung hat sich geändert.')
    return 'BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;\n' + raw.decode() + 'ROLLBACK;\n'


def verify_active_feedback_history(db):
    """Caller holds the capture barrier or exclusively owns the isolated target."""
    check(sql(db, _operator_sql()) == 't', 'Aktive Feedbackhistorie ist widersprüchlich.')


def active_tables(db):
    """Obtain actual table names from the installation, never from archive input."""
    schemas = ', '.join(f"'{name}'" for name in SCHEMAS)
    names = sql(db, f"""
        SELECT n.nspname || '.' || c.relname
        FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
        WHERE n.nspname IN ({schemas}) AND c.relkind='r' ORDER BY 1;
    """).splitlines()
    _check_tables(names)
    verify_active_feedback_history(db)
    return names


def verify_active_restored_rows(db, manifest):
    """Recheck the complete isolated database before Host startup."""
    validate_active_manifest(manifest)
    names = active_tables(db)
    expected = manifest['rows']
    check(set(names) == expected.keys(), 'Wiederhergestelltes Inventar stimmt nicht.')
    check(fingerprints(db, names) == expected, 'Abweichung bei Datenbankzeilen oder Prüfsummen.')
