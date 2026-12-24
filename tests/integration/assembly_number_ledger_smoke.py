"""Assembly number ledger module-only fixture (not registered in host_smoke yet).

Run against a fresh disposable catalog DB, with the same restricted runtime
role used by host_smoke. seed_legacy() must run before migration 4;
verify_ledger() after it. This is not a product endpoint or writer test.
"""
from select import select
from uuid import UUID

ROLE = 'craftos_host_runtime'
ACTOR = UUID(int=0x368001)
MEMBER = UUID(int=0x368002)
OTHER_MEMBER = UUID(int=0x368003)
LEGACY_TENANT = UUID(int=0x368011)
OTHER_TENANT = UUID(int=0x368012)
LEGACY_HEAD = UUID(int=0x368021)
LEGACY_VERSION = UUID(int=0x368022)


def ident(n):
    return UUID(int=0x368100 + n)


def uuid(value):
    return f"'{value}'::uuid" if value is not None else 'NULL'


def nullable(value):
    return str(value) if value is not None else 'NULL'


def scoped(tenant, statement, *, mode='allocate', scope='measure', member=MEMBER):
    # All identifiers and data here are fixed synthetic fixture values.
    return f"""
        BEGIN ISOLATION LEVEL REPEATABLE READ;
        SET LOCAL craftos.tenant_id='{tenant}';
        SET LOCAL craftos.actor_id='{ACTOR}';
        SET LOCAL craftos.membership_id='{member}';
        SET LOCAL craftos.operation='catalog.edit';
        SET LOCAL craftos.assembly_scope='{scope}';
        SET LOCAL craftos.assembly_numbers='{mode}';
        {statement}
        COMMIT;
    """


def valid(sql, tenant, statement, label, **scope):
    result = sql(scoped(tenant, statement, **scope), role=ROLE)
    if result.returncode:
        raise RuntimeError(label)
    print(label, flush=True)
    return result.stdout.splitlines()


def check(sql, tenant, predicate, label, **scope):
    result = sql(scoped(tenant, f"SELECT ({predicate}) IS TRUE;", **scope), role=ROLE)
    if result.returncode or 't' not in result.stdout.splitlines():
        raise RuntimeError(label + ': predicate false')
    print(label, flush=True)


def denied(sql, tenant, statement, label, expected, **scope):
    result = sql(scoped(tenant, statement, **scope), role=ROLE, allow_error=True)
    if result.returncode == 0 or expected not in result.stderr:
        raise RuntimeError(label + ': expected exact denial')
    print(label, flush=True)


def head(tenant, root, version, number, claim=None, *, old=False):
    marker_col = '' if old else ',number_claim_id'
    marker_val = '' if old else ',' + uuid(claim)
    return f"""
        INSERT INTO catalog.assembly_head(tenant_id,id,number,unit,kind,variant_id,actor_id,occurred_at{marker_col})
            VALUES ({uuid(tenant)},{uuid(root)},'{number}','STK','service',NULL,{uuid(ACTOR)},clock_timestamp(){marker_val});
        INSERT INTO catalog.assembly_version(tenant_id,id,assembly_id,revision,name,reason,rule,actor_id,occurred_at)
            VALUES ({uuid(tenant)},{uuid(version)},{uuid(root)},1,'Prüfleistung','Synthetische Prüfung','assembly-v1',
                {uuid(ACTOR)},clock_timestamp());
        INSERT INTO catalog.time_sample(tenant_id,edition_id,position,quantity,minutes)
            VALUES ({uuid(tenant)},{uuid(version)},1,1,15);
    """


def seed_legacy(sql):
    valid(sql, LEGACY_TENANT, head(LEGACY_TENANT, LEGACY_HEAD, LEGACY_VERSION, 'BG/12', old=True),
          'Legacy assembly created before ledger migration')


def edition(tenant, revision, previous, mode, first, history, fence, floor, next_floor):
    return f"""
        INSERT INTO catalog.assembly_number_edition(tenant_id,revision,previous_revision,mode,pattern,digits,
            requested_first,historical_maximum,prior_fence,fence_revision,prior_floor,next_floor,actor_id,membership_id,reason,occurred_at)
        VALUES ({uuid(tenant)},{revision},{nullable(previous)},'{mode}','BG/{{NR}}',1,
            {nullable(first)},{nullable(history)},{fence},{fence+1},{floor},{next_floor},
            {uuid(ACTOR)},{uuid(MEMBER)},'Synthetische Einstellung',clock_timestamp());
    """


def claim(tenant, root, version, allocation, number, origin, revision, sequence, request,
          fence, floor, next_floor, *, receipt=True):
    command = f"""
        INSERT INTO catalog.assembly_number_claim(tenant_id,id,head_id,number,kind,actor_id,membership_id,
            first_version_id,origin,settings_revision,sequence_value,request_id,prior_fence,fence_revision,
            prior_floor,next_floor,occurred_at)
        VALUES ({uuid(tenant)},{uuid(allocation)},{uuid(root)},'{number}','service',{uuid(ACTOR)},{uuid(MEMBER)},
            {uuid(version)},'{origin}',{nullable(revision)},{nullable(sequence)},{uuid(request)},{fence},{fence+1},
            {floor},{next_floor},clock_timestamp());
    """
    if request is not None and receipt:
        command += f"""
            INSERT INTO catalog.assembly_create_receipt(tenant_id,actor_id,membership_id,request_id,claim_id,
                head_id,first_version_id,kind,digest)
            VALUES ({uuid(tenant)},{uuid(ACTOR)},{uuid(MEMBER)},{uuid(request)},{uuid(allocation)},{uuid(root)},
                {uuid(version)},'service',decode(repeat('ab',32),'hex'));
        """
    return command


def create(tenant, n, number, origin, revision, sequence, request, fence, floor, next_floor, **options):
    root, version, allocation = ident(n), ident(n+1), ident(n+2)
    return head(tenant, root, version, number, allocation) + claim(
        tenant, root, version, allocation, number, origin, revision, sequence, request, fence, floor, next_floor, **options)


def floor_is(sql, tenant, revision, fence, next_value, message):
    check(sql, tenant, f"""EXISTS(SELECT 1 FROM catalog.assembly_number_floor
        WHERE tenant_id={uuid(tenant)} AND settings_revision IS NOT DISTINCT FROM {nullable(revision)}::bigint
            AND fence_revision={fence} AND next_value={next_value})""", message, mode='read', scope='read')


def verify_ledger(sql):
    check(sql, LEGACY_TENANT, 'catalog.assembly_number_ledger_ok()', 'Exact number ledger readiness')
    check(sql, LEGACY_TENANT, f"""EXISTS(SELECT 1 FROM catalog.assembly_head
        WHERE tenant_id={uuid(LEGACY_TENANT)} AND id={uuid(LEGACY_HEAD)}
            AND number_claim_id IS NULL AND number='BG/12')""", 'Legacy head untouched')
    denied(sql, LEGACY_TENANT, claim(LEGACY_TENANT, LEGACY_HEAD, LEGACY_VERSION, ident(0), 'BG/12',
        'manual', None, None, None, 0, 1, 1), 'Cannot retroactively claim legacy markerless root', 'assembly_number_claim_head_fk')

    # Exercise exact range CHECK boundaries using a separate synthetic tenant.
    # Bad inputs must reach the named constraint, not a later state trigger.
    boundary_tenant = ident(90)
    maximum = 999999999999
    exhausted = maximum + 1
    for label, first, history, prior, next_value in (
        ('prior below minimum', None, None, 0, 1),
        ('prior above exhausted', None, None, exhausted + 1, exhausted + 1),
        ('next below prior', None, None, 1, 0),
        ('next above exhausted', None, None, 1, exhausted + 1),
        ('requested below prior', 0, None, 1, 1),
        ('requested above maximum', exhausted, None, 1, exhausted),
        ('history below minimum', None, 0, 1, 1),
        ('history above maximum', None, exhausted, 1, 1),
    ):
        denied(sql, boundary_tenant, edition(boundary_tenant, 1, None, 'automatic',
            first, history, 0, prior, next_value),
            'Edition rejects ' + label, 'assembly_number_edition_range',
            mode='config', scope='read')

    # Accept both outer floor limits and the largest requested/history number.
    # Keep the boundary rehearsal private to this transaction; no extra fixtures
    # or changes to the populated ledger enter the later full backup.
    boundary = valid(sql, boundary_tenant, f"""
        SAVEPOINT edition_boundary;
        {edition(boundary_tenant, 1, None, 'automatic', maximum, None, 0, 1, maximum)}
        SET LOCAL craftos.assembly_numbers='allocate';
        SET LOCAL craftos.assembly_scope='measure';
        {create(boundary_tenant, 91, 'BG/999999999999', 'automatic', 1, maximum, ident(94), 1, maximum, exhausted)}
        SET CONSTRAINTS ALL IMMEDIATE;
        SET LOCAL craftos.assembly_numbers='config';
        SET LOCAL craftos.assembly_scope='read';
        {edition(boundary_tenant, 2, 1, 'manual', None, maximum, 2, exhausted, exhausted)}
        SET CONSTRAINTS ALL IMMEDIATE;
        SELECT EXISTS(SELECT 1 FROM catalog.assembly_number_edition
            WHERE tenant_id={uuid(boundary_tenant)} AND revision=2
                AND prior_floor={exhausted} AND next_floor={exhausted}
                AND requested_first IS NULL AND historical_maximum={maximum});
        ROLLBACK TO SAVEPOINT edition_boundary;
        RELEASE SAVEPOINT edition_boundary;
    """, 'Edition accepts exact floor limits and maximum sequence without persistent fixtures',
        mode='config', scope='read')
    if 't' not in boundary:
        raise RuntimeError('Expected accepted exact range boundaries')
    check(sql, boundary_tenant, 'NOT EXISTS(SELECT 1 FROM catalog.assembly_number_edition) '
        'AND NOT EXISTS(SELECT 1 FROM catalog.assembly_number_floor)',
        'Boundary rehearsal rolls back editions and floor', mode='read', scope='read')
    check(sql, boundary_tenant, 'NOT EXISTS(SELECT 1 FROM catalog.assembly_number_claim) '
        'AND NOT EXISTS(SELECT 1 FROM catalog.assembly_create_receipt) '
        'AND NOT EXISTS(SELECT 1 FROM catalog.assembly_head) '
        'AND NOT EXISTS(SELECT 1 FROM catalog.assembly_version)',
        'Boundary rehearsal rolls back claim, receipt, head and version')

    # SQL grammar parity with the canonical pure rules, including adjacent digit literals.
    check(sql, LEGACY_TENANT, """(
        SELECT count(*)=480 AND bool_and(catalog.assembly_number_exact(p,d,catalog.assembly_number_format(p,d,n))=n)
        FROM (VALUES ('{NR}'),('BG/{NR}'),('X9{NR}22'),('{NR}01'),('A{NR}_7')) AS patterns(p)
        CROSS JOIN generate_series(1,12) AS widths(d)
        CROSS JOIN (VALUES (1::bigint),(9),(10),(99),(100),(999),(1000),(999999999999)) AS numbers(n)
    ) AND catalog.assembly_number_exact('BG/{NR}',3,'BG/0001') IS NULL
      AND catalog.assembly_number_exact('BG/{NR}',3,'BG/１２３') IS NULL
      AND catalog.assembly_number_pattern_ok(repeat('A',36)||'{NR}',12)
      AND NOT catalog.assembly_number_pattern_ok(repeat('A',37)||'{NR}',1)
      AND NOT catalog.assembly_number_pattern_ok('{NR}{NR}',1)
      AND catalog.assembly_number_format('{NR}',1,1000000000000) IS NULL""",
      'SQL canonical format and 480 exact round trips')

    denied(sql, LEGACY_TENANT, edition(LEGACY_TENANT,1,None,'manual',1,11,0,1,12),
        'Configuration cannot fabricate a smaller historical maximum', 'assembly number history changed',
        mode='config', scope='read')
    valid(sql, LEGACY_TENANT, edition(LEGACY_TENANT,1,None,'manual',1,12,0,1,13),
        'Configure actual historical maximum (12) advances floor to 13', mode='config', scope='read')
    floor_is(sql, LEGACY_TENANT, 1, 1, 13, 'Initial configured floor and fence exact')
    valid(sql, LEGACY_TENANT, create(LEGACY_TENANT,10,'BG/0013','manual',1,None,None,1,13,13),
        'Unrelated manual number commits and advances the fence only')
    floor_is(sql, LEGACY_TENANT, 1, 2, 13, 'Manual nonmatching number cannot consume canonical sequence')
    denied(sql, LEGACY_TENANT, create(LEGACY_TENANT,20,'BG/30','manual',1,None,None,2,13,13),
        'Exact manual high number cannot leave a smaller floor', 'assembly next value invalid')
    floor_is(sql, LEGACY_TENANT, 1, 2, 13, 'Rejected manual allocation rolls back floor')
    denied(sql, LEGACY_TENANT, edition(LEGACY_TENANT,2,1,'automatic',12,12,2,13,13),
        'Configuration cannot reduce protected floor', 'assembly_number_edition_range', mode='config', scope='read')
    valid(sql, LEGACY_TENANT, edition(LEGACY_TENANT,2,1,'automatic',None,12,2,13,13),
        'Automatic mode preserves prior high-water mark', mode='config', scope='read')
    floor_is(sql, LEGACY_TENANT, 2, 3, 13, 'Mode change advances write fence')

    denied(sql, LEGACY_TENANT, f"""UPDATE catalog.assembly_number_floor SET next_value=999,
        fence_revision=4 WHERE tenant_id={uuid(LEGACY_TENANT)};""",
        'Direct in-scope floor update denied', 'assembly floor requires nested ledger transition')
    denied(sql, OTHER_TENANT, f"""INSERT INTO catalog.assembly_number_floor(tenant_id,settings_revision,fence_revision,next_value)
        VALUES ({uuid(OTHER_TENANT)},NULL,1,1);""",
        'Direct first-floor insertion denied', 'assembly floor requires nested ledger transition')
    denied(sql, LEGACY_TENANT, head(LEGACY_TENANT,ident(30),ident(31),'OTHER',None),
        'New head without claim denied', 'assembly number claim required')
    denied(sql, LEGACY_TENANT, head(LEGACY_TENANT,ident(30),ident(31),'OTHER',ident(32)),
        'Unmatched head marker cannot commit', 'assembly_number_head_claim_fk')
    denied(sql, LEGACY_TENANT, create(LEGACY_TENANT,30,'BG/99','automatic',2,99,ident(33),3,13,100),
        'Automatic claim must use exact current floor', 'assembly automatic assignment invalid')
    denied(sql, LEGACY_TENANT, create(LEGACY_TENANT,30,'BG/13','automatic',2,13,ident(33),3,13,14,receipt=False),
        'Automatic claim without matching receipt rolls back', 'assembly_number_claim_receipt_fk')
    floor_is(sql, LEGACY_TENANT, 2, 3, 13, 'Missing receipt and invalid claims leave floor unchanged')
    # Fence 3 is occupied by a configuration edition, not a claim. Use the
    # current revision/sequence/floor so only the stale prior fence differs.
    # This reaches the AFTER INSERT state guard, not claim's immediate UNIQUE.
    denied(sql, LEGACY_TENANT, create(LEGACY_TENANT,30,'BG/13','automatic',2,13,ident(33),2,13,14),
        'Stale prior fence cannot publish through floor transition', 'assembly number state changed')
    floor_is(sql, LEGACY_TENANT, 2, 3, 13, 'Stale prior fence leaves current floor unchanged')
    check(sql, LEGACY_TENANT, f"""NOT EXISTS(SELECT 1 FROM catalog.assembly_head WHERE id={uuid(ident(30))})
        AND NOT EXISTS(SELECT 1 FROM catalog.assembly_version WHERE id={uuid(ident(31))})
        AND NOT EXISTS(SELECT 1 FROM catalog.assembly_number_claim WHERE id={uuid(ident(32))})
        AND NOT EXISTS(SELECT 1 FROM catalog.assembly_create_receipt WHERE request_id={uuid(ident(33))})""",
        'Stale prior fence leaves no head, edition, claim or receipt')
    valid(sql, LEGACY_TENANT, create(LEGACY_TENANT,30,'BG/13','automatic',2,13,ident(33),3,13,14),
        'Exact automatic claim and original version receipt commit atomically')
    floor_is(sql, LEGACY_TENANT, 2, 4, 14, 'Automatic claim advances fence and floor once')
    valid(sql, LEGACY_TENANT, f"""INSERT INTO catalog.assembly_version(tenant_id,id,assembly_id,revision,name,reason,rule,actor_id,occurred_at)
        VALUES ({uuid(LEGACY_TENANT)},{uuid(ident(34))},{uuid(ident(30))},2,'Neue Prüfleistung','Revision','assembly-v1',
            {uuid(ACTOR)},clock_timestamp());
        INSERT INTO catalog.time_sample(tenant_id,edition_id,position,quantity,minutes)
            VALUES ({uuid(LEGACY_TENANT)},{uuid(ident(34))},1,1,25);""",
        'Later edition does not consume any new number')
    floor_is(sql, LEGACY_TENANT, 2, 4, 14, 'Revision leaves original floor and fence unchanged')
    check(sql, LEGACY_TENANT, f"""EXISTS(SELECT 1 FROM catalog.assembly_create_receipt r
        JOIN catalog.assembly_number_claim c ON r.tenant_id=c.tenant_id AND r.claim_id=c.id
        WHERE r.request_id={uuid(ident(33))} AND r.first_version_id={uuid(ident(31))}
            AND c.sequence_value=13 AND c.head_id={uuid(ident(30))})""",
        'Receipt is bound to the exact first edition and claim')
    check(sql, LEGACY_TENANT, 'NOT EXISTS(SELECT 1 FROM catalog.assembly_create_receipt)',
        'Wrong membership cannot read receipts', member=OTHER_MEMBER)
    check(sql, LEGACY_TENANT, 'NOT EXISTS(SELECT 1 FROM catalog.assembly_create_receipt)',
        'Generic assembly read cannot read private receipts', mode='read', scope='read')
    check(sql, OTHER_TENANT, 'NOT EXISTS(SELECT 1 FROM catalog.assembly_number_claim)',
        'Different tenant cannot read claims')
    denied(sql, LEGACY_TENANT, create(LEGACY_TENANT,40,'BG/14','automatic',2,14,ident(43),3,13,15),
        'Previously used claim fence cannot publish', 'assembly_number_claim_fence')
    floor_is(sql, LEGACY_TENANT, 2, 4, 14, 'Duplicate claim fence leaves current floor unchanged')
    check(sql, LEGACY_TENANT, f"""NOT EXISTS(SELECT 1 FROM catalog.assembly_head WHERE id={uuid(ident(40))})
        AND NOT EXISTS(SELECT 1 FROM catalog.assembly_version WHERE id={uuid(ident(41))})
        AND NOT EXISTS(SELECT 1 FROM catalog.assembly_number_claim WHERE id={uuid(ident(42))})
        AND NOT EXISTS(SELECT 1 FROM catalog.assembly_create_receipt WHERE request_id={uuid(ident(43))})""",
        'Duplicate claim fence leaves no head, edition, claim or receipt')
    denied(sql, LEGACY_TENANT, create(LEGACY_TENANT,40,'BG/14','automatic',2,14,ident(43),4,14,15),
        'Compose scope cannot create service head', 'row-level security', scope='compose')
    denied(sql, LEGACY_TENANT, head(LEGACY_TENANT,ident(40),ident(41),'BG/14',ident(42)),
        'Configuration read scope cannot create head', 'row-level security', mode='config', scope='read')

    valid(sql, OTHER_TENANT, create(OTHER_TENANT,50,'BG/13','manual',None,None,None,0,1,1),
        'Different tenant legacy manual can use identical number independently')
    floor_is(sql, OTHER_TENANT, None, 1, 1, 'Unconfigured manual still has mandatory write fence')
    denied(sql, OTHER_TENANT, f"DELETE FROM catalog.assembly_number_claim WHERE id={uuid(ident(52))};",
        'Runtime cannot delete protected number history', 'permission denied')

    # Controlled temporary schema drift, rollback before inspecting restored metadata.
    result = sql("""BEGIN;
        ALTER POLICY assembly_number_read ON catalog.assembly_number_claim USING (false);
        SELECT catalog.assembly_number_ledger_ok() IS FALSE;
        ROLLBACK;""")
    if result.returncode or 't' not in result.stdout.splitlines():
        raise RuntimeError('Same-name policy drift not detected')
    check(sql, LEGACY_TENANT, 'catalog.assembly_number_ledger_ok()', 'Semantic readiness restored after drift rollback')


def verify_rr_stale(sql, open_runtime):
    """Exact two-transaction stale snapshots, supplied isolated psql process.

    open_runtime() is a context manager for a new restricted runtime
    psql -X -qAt -v ON_ERROR_STOP=1 with text stdin/stdout/stderr pipes.
    Its caller owns cleanup/timeouts; no credentials obtained here.
    """
    tenant = UUID(int=0x368013)

    def stale_snapshot(winner, contender, expected):
        with open_runtime() as held:
            assert held.stdin is not None and held.stdout is not None
            initial = scoped(tenant, "SELECT 'rr-ready:'||count(*) FROM catalog.assembly_number_floor;")
            # Leave the old RepeatableRead snapshot open before the new transaction enters.
            held.stdin.write(initial.replace('COMMIT;', '') + '\n')
            held.stdin.flush()
            if not select([held.stdout], [], [], 5)[0] or held.stdout.readline().strip() not in ('rr-ready:0', 'rr-ready:1'):
                raise RuntimeError('No actual old floor snapshot')
            valid(sql, tenant, winner, 'Independent transaction commits protected settings transition',
                  mode='config', scope='read')
            _, stderr = held.communicate(contender + '\nCOMMIT;\n', timeout=10)
            if held.returncode == 0 or expected not in stderr:
                raise RuntimeError('Stale transaction did not roll back for the expected reason')
        print('Actual older RepeatableRead transaction rejected after committed competing settings', flush=True)

    # Two distinct source tables share the fence; this deliberately avoids an
    # earlier duplicate claim-fence index violation hiding the floor race.
    stale_snapshot(edition(tenant,1,None,'manual',1,None,0,1,1),
        create(tenant,70,'OTHER/A','manual',None,None,None,0,1,1), 'assembly_number_floor_pk')
    floor_is(sql, tenant, 1, 1, 1, 'First floor creation race retains only actual winner')
    check(sql, tenant, f"NOT EXISTS(SELECT 1 FROM catalog.assembly_head WHERE id={uuid(ident(70))})",
        'First-floor losing head/first edition fully rolled back')
    stale_snapshot(edition(tenant,2,1,'manual',None,None,1,1,1),
        create(tenant,80,'OTHER/B','manual',1,None,None,1,1,1), 'could not serialize access')
    floor_is(sql, tenant, 2, 2, 1, 'Existing floor stale snapshot retains only actual winner')
    check(sql, tenant, f"NOT EXISTS(SELECT 1 FROM catalog.assembly_head WHERE id={uuid(ident(80))})",
        'Stale floor losing head/first edition fully rolled back')
    valid(sql, tenant, create(tenant,80,'OTHER/B','manual',2,None,None,2,1,1),
        'Fresh scoped attempt succeeds against exact current settings')
    floor_is(sql, tenant, 2, 3, 1, 'Nonmatching manual still supplies required write fence')


def verify_restored_ledger(sql):
    """Call only against a genuine restored NEW disposable database."""
    check(sql, LEGACY_TENANT, 'catalog.assembly_number_ledger_ok()', 'Restored exact semantic ledger readiness')
    check(sql, LEGACY_TENANT, f"""EXISTS(SELECT 1 FROM catalog.assembly_head
        WHERE id={uuid(LEGACY_HEAD)} AND number='BG/12' AND number_claim_id IS NULL)""",
        'Restored legacy root remains unchanged')
    floor_is(sql, LEGACY_TENANT, 2, 4, 14, 'Restored protected high-water mark and fence exact')
    check(sql, LEGACY_TENANT, f"""EXISTS(SELECT 1 FROM catalog.assembly_create_receipt
        WHERE request_id={uuid(ident(33))} AND first_version_id={uuid(ident(31))}
            AND digest=decode(repeat('ab',32),'hex'))""", 'Restored original edition receipt exact')
    check(sql, LEGACY_TENANT, 'NOT EXISTS(SELECT 1 FROM catalog.assembly_create_receipt)',
        'Restored generic assembly scope cannot read private receipt', mode='read', scope='read')
