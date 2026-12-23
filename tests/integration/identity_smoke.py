"""Exercise the platform directory and self-service profiles with two synthetic identities."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4


def verify_users(call, sql, require):
    def users(actor, path='', **kwargs):
        return call(actor, path, collection='users', **kwargs)

    users(None, '/me', expected=401)
    me = users('a', '/me')
    other = users('b', '/me')
    owner = me['account']
    member = other['account']
    first, second = owner['id'], member['id']
    require(me['canManageUsers'] and not other['canManageUsers'] and first != second
            and first == call('a')['userId'] and second == call('b')['userId'],
            'Explicit platform administration is separate from owning a tenant')
    users('b', expected=403)
    users('b', method='POST', body={'handle': 'fremd', 'displayName': 'Unzulässig'}, expected=403)
    users('b', '/' + first, method='PUT', body={'revision': owner['revision'], 'displayName': 'Fremd', 'enabled': False}, expected=403)
    users('b', '/me', method='PUT', body={'revision': 1, 'displayName': 'Fremd', 'theme': 'dark', 'density': 'compact', 'canManageUsers': True}, expected=400)
    users('a', '/' + first, method='PUT', body={'revision': owner['revision'], 'displayName': 'Test', 'enabled': False}, expected=409)
    require(users('a', '/me') == me and users('b', '/me') == other,
            'Rejected changes cannot alter either account or remove the current administrator')

    # Global account names are never free self-profile inputs, including for
    # a platform administrator. Old clients may send the unchanged value.
    initial_profile = {'revision': member['revision'], 'displayName': member['displayName'],
                       'theme': 'dark', 'density': 'compact'}
    users('b', '/me', method='PUT', body=initial_profile | {'displayName': 'Unzulässiger Eigenname'}, expected=403)
    users('a', '/me', method='PUT', body={'revision': owner['revision'], 'displayName': 'Eigenname Admin',
          'theme': me['theme'], 'density': me['density']}, expected=403)
    require(users('a', '/me') == me and users('b', '/me') == other,
            'No personal profile route can rename an account or advance its revision')
    users('b', '/' + second, method='PUT', body={'revision': member['revision'], 'displayName': 'Eigenname',
          'enabled': True}, expected=403)

    renamed = users('a', '/' + second, method='PUT', body={'revision': member['revision'],
                  'displayName': '  Alex Büro  ', 'enabled': True})
    require(renamed['displayName'] == 'Alex Büro' and renamed['handle'] == member['handle']
            and renamed['revision'] == member['revision'] + 1 and users('b', '/me')['account'] == renamed
            and sql(f"SELECT count(*) FROM identity.account_audit WHERE user_id='{second}' AND actor_id='{first}' "
                    f"AND revision={renamed['revision']} AND action='account.renamed'").stdout.strip() == '1',
            'Only platform administration renames the account with exact audit and unchanged login handle')
    users('b', '/me', method='PUT', body=initial_profile, expected=409)
    profile = {'revision': renamed['revision'], 'displayName': renamed['displayName'], 'theme': 'dark', 'density': 'compact'}
    users('b', '/me', method='PUT', body=profile | {'theme': 'invalid'}, expected=400)
    users('b', '/me', method='PUT', body=profile | {'displayName': ' '}, expected=400)
    users('b', '/me', method='PUT', body=profile | {'density': 'hidden'}, expected=400)
    personal = users('b', '/me', method='PUT', body=profile)
    member = personal['account']
    users('b', '/me', method='PUT', body=profile, expected=409)
    require(member['displayName'] == 'Alex Büro' and personal['theme'] == 'dark' and personal['density'] == 'compact'
            and users('a', '/me') == me and users('b', '/me')['account'] == member,
            'Unchanged legacy name is compatible; only personal display preferences change')
    # A new client omits the optional name; no global rename is implicit.
    preference = users('b', '/me', method='PUT', body={'revision': member['revision'], 'theme': 'light', 'density': 'standard'})
    member = preference['account']
    require(member['displayName'] == renamed['displayName'] and member['handle'] == renamed['handle']
            and preference['theme'] == 'light' and preference['density'] == 'standard',
            'Personal preference updates without a name remain supported')
    data = {'handle': 'Service.West', 'displayName': 'Service West'}
    users('a', method='POST', body=data | {'handle': 'dev-test'}, expected=400)
    users('a', method='POST', body=data | {'handle': 'x'}, expected=400)
    created = users('a', method='POST', body=data, expected=201)
    users('a', method='POST', body=data | {'handle': 'service.WEST'}, expected=409)
    found = users('a', '?search=WeSt')
    require(created['handle'] == 'service.west' and found == {'accounts': [created], 'hasMore': False}
            and sql(f"SELECT count(*) FROM tenancy.membership WHERE user_id='{created['id']}'").stdout.strip() == '0',
            'Directory creation provides a unique normalized handle and no implicit membership')
    users('a', '?offset=-1', expected=400)
    require('theme' not in created and 'density' not in found['accounts'][0],
            'The directory never publishes individual display preferences')
    for index in range(26):
        users('a', method='POST', expected=201, body={'handle': f'test-page-{index:02}', 'displayName': 'Liste'})
    page = users('a', '?search=test-page-')
    last = users('a', '?search=test-page-&offset=25')
    require(page['hasMore'] and not last['hasMore'] and len(page['accounts']) == 25
            and [u['handle'] for u in page['accounts'] + last['accounts']] == [f'test-page-{i:02}' for i in range(26)],
            'Filtered pages return all 26 matching accounts without omissions or repeats')
    users('a', '/' + str(uuid4()), method='PUT', body={'displayName': 'Test', 'enabled': True, 'revision': 1}, expected=404)

    def update(name):
        return users('a', '/' + created['id'], method='PUT', expected=None,
                     body={'displayName': name, 'enabled': True, 'revision': 1})

    with ThreadPoolExecutor(max_workers=2) as pool:
        require(sorted(pool.map(update, ['Service Rot', 'Service Blau'])) == [200, 409],
                'Concurrent platform updates advance the revision only once')
    current = users('a', '?search=service.west')['accounts'][0]
    require(current['revision'] == 2, 'The account revision is independent of tenant state')
    # Earlier fixtures may have valid suspension history. Reject only a future audit insert.
    suspension_count = sql("SELECT count(*) FROM identity.account_audit WHERE action = 'account.suspended'").stdout
    sql("ALTER TABLE identity.account_audit ADD CONSTRAINT test_rollback CHECK (action <> 'account.suspended') NOT VALID")
    try:
        users('a', '/' + current['id'], method='PUT', expected=503,
              body={'displayName': current['displayName'], 'revision': current['revision'], 'enabled': False})
        require(users('a', '?search=service.west')['accounts'] == [current]
                and sql("SELECT count(*) FROM identity.account_audit WHERE action = 'account.suspended'").stdout == suspension_count,
                'An audit failure rolls back the suspension, revision and new audit entry')
    finally:
        sql('ALTER TABLE identity.account_audit DROP CONSTRAINT test_rollback')
    tenant = call('a', method='POST', body={'name': 'Innenhof', 'requestId': str(uuid4())}, expected=201)
    membership = f"/{tenant['id']}/members/"
    call('a', membership + created['id'] + '?revision=1', method='PUT')

    def switch(enabled, row):
        return users('a', '/' + row['id'], method='PUT',
                     body={'displayName': row['displayName'], 'revision': row['revision'], 'enabled': enabled})

    before = call('b')
    disabled = switch(False, member)
    require(not disabled['enabled'], 'The platform can suspend another account')
    call('b', expected=401)
    users('b', '/me', expected=401)
    call('a', membership + second + '?revision=2', method='PUT', expected=400)
    require(users('a', '?search=alex')['accounts'] == [disabled],
            'Local manifest synchronization never reactivates a disabled account')
    enabled = switch(True, disabled)
    require(enabled['enabled'] and call('b') == before and users('b', '/me')['account'] == enabled,
            'Reactivation restores only the existing profile and memberships')
    users('b', '/me', method='PUT', body={'revision': enabled['revision'], 'theme': 'system', 'density': 'standard', 'displayName': 'Alex Büro'})

    role = 'craftos_host_runtime'
    require(sql('SELECT count(*) FROM identity.account', role).stdout.strip() == '0'
            and sql('SELECT * FROM identity.account_audit', role, allow_error=True).returncode != 0,
            'An unscoped connection cannot list accounts or read the platform audit')
    scope = f"BEGIN; SET LOCAL craftos.actor_id = '{second}'; "
    require(sql(scope + 'SELECT id FROM identity.account; ROLLBACK', role).stdout.splitlines() ==
            ['BEGIN', 'SET', second, 'ROLLBACK'], 'PostgreSQL limits a personal profile to the active user')
    direct = scope + "SET LOCAL craftos.user_admin = 'no'; "
    before_name = users('b', '/me')
    for marker in ('', f"SET LOCAL craftos.profile_privacy_case = '{uuid4()}'; "):
        for changed_name in ('Unzulässiger SQL-Name', 'Persönliches Konto'):
            require(sql(direct + marker + f"UPDATE identity.account SET display_name='{changed_name}' WHERE id='{second}'; ROLLBACK",
                        role, allow_error=True).returncode != 0,
                    'Ordinary directly scoped SQL cannot rename, even with fabricated privacy marker')
    require(users('b', '/me') == before_name,
            'Rejected direct SQL preserves the account and revision')

    require(sql("SELECT count(*) FROM identity.account a WHERE revision <> "
                "(SELECT count(*) FROM identity.account_audit h WHERE h.user_id=a.id)").stdout.strip() == '0',
            'Committed account revisions and platform audit entries match')
