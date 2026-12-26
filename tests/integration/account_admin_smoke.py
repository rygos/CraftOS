"""Opt-in #411. Run only on fresh local synthetic resources created by Lab."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from datetime import datetime
import hashlib
import os
import secrets
from select import select
import subprocess
import time
from uuid import uuid4

from factors_smoke import totp
from identity_install_lab import Lab, fresh_step


def check(ok, label):
    if not ok:
        raise AssertionError(label)
    print("ok - " + label, flush=True)


def digest(value):
    return hashlib.sha256(value.encode()).hexdigest().upper()


def start(lab):
    lab.bootstrap()
    lab.migrate()
    check('schema current' in lab.migrate() and lab.sql(
        'SELECT count(*) FROM identity.account_administration') == '0',
        'Fresh migrations and their replay assign no account permission')


def seed(lab):
    # Test data only. No production assignment/import path is introduced.
    uid, operator = str(uuid4()), str(uuid4())
    name = 'test.' + secrets.token_hex(5)
    code = 'ac_' + secrets.token_hex(32)
    lab.protect(code)
    lab.sql(f"""BEGIN;
        INSERT INTO identity.account(id,handle,display_name,theme,density,enabled,revision)
            VALUES ('{uid}','{name}','Testperson','light','standard',true,1);
        INSERT INTO identity.account_audit(user_id,revision,actor_id,action,occurred_at)
            VALUES ('{uid}',1,'{operator}','account.created',now());
        INSERT INTO identity.login_key(user_id,code_digest,activate_before,revision)
            VALUES ('{uid}','{digest(code)}',now()+interval '15 minutes',1);
        COMMIT;""")
    return dict(id=uid, handle=name, displayName='Testperson', revision=1, enabled=True), code


def assign(lab, user):
    # This isolated superuser fixture represents an independent prior decision,
    # never a grant the web role, administrator or test request can make.
    decision = str(uuid4())
    lab.sql(f"""INSERT INTO identity.account_administration
        (user_id,decision_id,operator_id,granted_at,server_id,database_oid,marker_oid)
        VALUES ('{user['id']}','{decision}','{uuid4()}',clock_timestamp(),(pg_control_system()).system_identifier,
          (SELECT oid FROM pg_database WHERE datname=current_database()),'identity.account_administration'::regclass)""")
    return decision


def activate(lab, api, code):
    password = secrets.token_urlsafe(27)
    lab.protect(password)
    session = api('/auth/activate', 'POST', dict(code=code, password=password, device='Testgerät'))
    lab.protect(session['access'])
    return password, session


def enroll(lab, api, user, code):
    password, session = activate(lab, api, code)
    token = session['access']
    setup = api('/factors/totp/start', 'POST', dict(password=password), token)
    lab.protect(setup['key'], setup['state'])
    recovery = api('/factors/totp/enable', 'POST', dict(
        state=setup['state'], code=totp(setup['key'], fresh_step() - 1)), token)
    lab.protect(recovery['code'])
    return dict(user=user, password=password, key=setup['key'], recovery=recovery['code'], original=session)


def login(lab, api, person, *, rollback=False):
    data = dict(handle=person['user']['handle'], password=person['password'], device='Kontoverwaltung')
    api('/auth/login', 'POST', data, expected=401)
    data['code'] = totp(person['key'], fresh_step())
    if rollback:
        lab.sql('ALTER TABLE identity.account_admin_proof ADD CONSTRAINT test_reject CHECK(false) NOT VALID')
        api('/auth/login', 'POST', data, expected=503)
        lab.sql('ALTER TABLE identity.account_admin_proof DROP CONSTRAINT test_reject')
        check(lab.sql("""SELECT (SELECT count(*) FROM identity.account_admin_proof),
                       (SELECT count(*) FROM identity.access_grant)""") == '0|1',
              'Proof failure rolls back the new session, audit and consumed TOTP step')
    grant = api('/auth/login', 'POST', data)
    lab.protect(grant['access'])
    api('/auth/login', 'POST', data, expected=401)
    return grant


def admin(lab, api, *, rollback=False):
    person = enroll(lab, api, *seed(lab))
    person['decision'] = assign(lab, person['user'])
    api('/users', access=person['original']['access'], expected=403)
    grant = login(lab, api, person, rollback=rollback)
    token = grant['access']
    profile = api('/users/me', access=token)
    check(profile.get('canAdministerAccounts') is True and not profile['canManageUsers']
          and 'accountAdministrationUntil' in profile and
          (datetime.fromisoformat(grant['expiresAt']) -
           datetime.fromisoformat(profile['accountAdministrationUntil'])).total_seconds() == 25 * 60,
          'An explicit assignment plus a fresh password and TOTP authorizes only account administration for five minutes')
    return person | dict(grant=grant, token=token)


def change(api, token, user, *, name=None, active=True, expected=200):
    return api('/users/' + user['id'], 'PUT', dict(revision=user['revision'],
               displayName=name or user['displayName'], enabled=active), token, expected)


def create(api, token, handle='test.invited', expected=201):
    return api('/users', 'POST', dict(handle=handle, displayName='Test Einladung'), token, expected)


def invite(lab, api, token, user, expected=200):
    result = api('/users/' + user['id'] + '/activation', 'POST', access=token, expected=expected)
    if expected == 200:
        lab.protect(result['code'])
        return result['code']


def lifecycle():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            manager = admin(lab, api, rollback=True)
            token = manager['token']
            users = api('/users', access=token)
            check(len(users['accounts']) == 1 and not users['hasMore'], 'The directory uses the existing paged account view')
            target = create(api, token)
            create(api, token, expected=409)
            create(api, token, 'dev-rejected', expected=400)
            uid = target['id']
            check(api('/users?search=Invited&offset=0', access=token)['accounts'] == [target] and
                  lab.sql('SELECT count(*) FROM tenancy.membership') == '0',
                  'Account creation neither creates membership nor delegates authority')
            before = target
            target = change(api, token, target, name='Neuer Anzeigename')
            change(api, token, before, name='Veraltet', expected=409)
            check(target['handle'] == before['handle'] and target['revision'] == 2,
                  'A revision-checked rename keeps the login handle stable')
            old = invite(lab, api, token, target)
            current = invite(lab, api, token, target)
            api('/auth/activate', 'POST', dict(code=old, password=secrets.token_urlsafe(27), device='Test'), expected=401)
            check(old != current and lab.sql(f"""SELECT code_digest FROM identity.login_key
                    WHERE user_id = '{uid}'""") == digest(current), 'A new initial invitation replaces only an unused code')
            password, grant = activate(lab, api, current)
            invite(lab, api, token, target, 409)
            invite(lab, api, token, manager['user'], 409)
            api('/users', access=grant['access'], expected=403)
            api('/sessions/' + grant['sessionId'], 'DELETE', access=token, expected=404)
            check(len(api('/sessions', access=token)) == 2,
                  'Another account’s grant is absent from the personal session list and cannot be revoked individually')
            target = change(api, token, target, active=False)
            api('/users/me', access=grant['access'], expected=401)
            invite(lab, api, token, target, 409)
            target = change(api, token, target)
            api('/users/me', access=grant['access'], expected=401)
            new_grant = api('/auth/login', 'POST', dict(handle=target['handle'], password=password, device='Test'))
            lab.protect(new_grant['access'])
            check(api('/users/me', access=new_grant['access'])['account'] == target,
                  'Suspension retires the session, re-enabling preserves the password and never revives old access')
            check(lab.sql(f"""SELECT string_agg(action,',' ORDER BY revision) FROM identity.account_audit
                      WHERE user_id='{uid}' AND actor_id='{manager['user']['id']}'""")
                  == 'account.created,account.renamed,account.suspended,account.enabled',
                  'Account audit binds the exact actor, subject and revisions')


def connection(lab, *, maintenance=False):
    role = 'craftos_host_migrator' if maintenance else 'craftos_host_runtime'
    source = lab.migration_file if maintenance else lab.runtime_file
    file = lab.work / (role + '.pass')
    if not file.exists():
        password = source.read_text().split('Password=')[1].split(';')[0]
        with os.fdopen(os.open(file, os.O_CREAT | os.O_WRONLY | os.O_EXCL, 0o600), 'w') as stream:
            stream.write(f'127.0.0.1:{lab.pgport}:craftos:{role}:{password}\n')
    return lab.pg_env | dict(PGUSER=role, PGPASSFILE=str(file))


def role_sql(lab, sql, *, maintenance=False, refused=False):
    command = 'SET ROLE craftos_identity_owner;\n' + sql if maintenance else sql
    result = subprocess.run([*lab._psql, 'craftos', '-v', 'VERBOSITY=verbose'], cwd=lab.work, input=command.encode(),
        env=connection(lab, maintenance=maintenance), capture_output=True, timeout=15)
    lab._check_output(result.stdout + result.stderr)
    if refused:
        state = '42501' if refused is True else refused
        if result.returncode != 3 or state.encode() + b':' not in result.stderr:
            raise AssertionError('Expected PostgreSQL rejection ' + state)
        return
    if result.returncode:
        raise AssertionError('Scoped PostgreSQL operation was unexpectedly denied')
    return result.stdout.decode().strip()


def withdraw(manager, request=None, approver=None, decision=None):
    return f"""SELECT identity.withdraw_account_administration('{manager['user']['id']}',
        '{decision or manager['decision']}','{request or uuid4()}','{approver or uuid4()}');"""


@contextmanager
def maintenance_lock(lab):
    process = subprocess.Popen([*lab._psql, 'craftos'], cwd=lab.work, env=connection(lab, maintenance=True),
        stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, start_new_session=True)
    try:
        def execute(command, expected):
            process.stdin.write(command.encode() + b'\n')
            process.stdin.flush()
            if not select([process.stdout], [], [], 12)[0] or os.read(process.stdout.fileno(), 1024) != expected:
                raise RuntimeError('Maintenance transaction did not reach its expected state')
        execute("""BEGIN; SET LOCAL ROLE craftos_identity_owner;
                DO $$ BEGIN PERFORM pg_advisory_xact_lock(147546112, 411); END $$; SELECT 'held';""", b'held\n')
        yield execute
    finally:
        if process.poll() is None:
            process.stdin.close()
            process.wait(12)
        process.stdout.close()


def wait_for_lock(lab):
    deadline = time.monotonic() + 10
    while time.monotonic() < deadline:
        if lab.sql("""SELECT EXISTS (SELECT FROM pg_locks WHERE locktype='advisory'
                   AND classid=147546112 AND objid=411 AND NOT granted)""") == 't':
            return
        time.sleep(.025)
    raise TimeoutError('No account-management lock waiter')


def withdrawal():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            manager = admin(lab, api)
            token = manager['token']
            uid = manager['user']['id']
            role_sql(lab, withdraw(manager), maintenance=True, refused='23514')
            change(api, token, manager['user'], active=False, expected=409)
            check(api('/users/me', access=token).get('canAdministerAccounts'),
                  'The last eligible administrator cannot be withdrawn or self-suspended')
            second = admin(lab, api)
            role_sql(lab, withdraw(manager, approver=uid), maintenance=True, refused=True)
            role_sql(lab, withdraw(manager), refused=True)
            check(role_sql(lab, withdraw(manager, decision=uuid4()), maintenance=True) == 'f',
                  'Runtime calls, mismatched decisions and self-approved withdrawal cannot change permission')
            lab.sql("""ALTER TABLE identity.access_audit ADD CONSTRAINT test_reject
                       CHECK (action <> 'account-admin.withdrawn') NOT VALID""")
            role_sql(lab, withdraw(manager), maintenance=True, refused='23514')
            lab.sql('ALTER TABLE identity.access_audit DROP CONSTRAINT test_reject')
            check(api('/users/me', access=token).get('canAdministerAccounts') is True,
                  'Withdrawal and its audit are one transaction')
            request = uuid4()
            with ThreadPoolExecutor(max_workers=1) as pool, maintenance_lock(lab) as execute:
                action = pool.submit(create, api, token, 'test.waiting', None)
                wait_for_lock(lab)
                execute(withdraw(manager, request), b't\n')
                execute("COMMIT; SELECT 'committed';", b'committed\n')
                check(action.result(timeout=12) == 403 and lab.sql(
                    "SELECT count(*) FROM identity.account WHERE handle='test.waiting'") == '0',
                    'An already authenticated writer rechecks withdrawal after waiting and writes nothing')
            api('/users', access=token, expected=403)
            invite(lab, api, token, second['user'], 403)
            change(api, token, second['user'], active=False, expected=403)
            check('canAdministerAccounts' not in api('/users/me', access=token) and
                role_sql(lab, withdraw(manager), maintenance=True) == 'f' and lab.sql(f"""
                      SELECT count(*) FROM identity.access_audit e JOIN identity.account_administration a
                      ON e.id=a.withdrawal_id AND e.user_id=a.user_id AND e.actor_id=a.withdrawn_by
                      WHERE e.id='{request}' AND e.action='account-admin.withdrawn'""") == '1',
                  'Withdrawal is durable, audited once and leaves ordinary personal access')
            role_sql(lab, withdraw(second), maintenance=True, refused='23514')
            check(len(api('/users', access=second['token'])['accounts']) == 2,
                  'The successor remains eligible and the withdrawn administrator does not count as a replacement')


def competing_suspensions():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            a, b = admin(lab, api), admin(lab, api)
            with ThreadPoolExecutor(max_workers=2) as pool:
                one = pool.submit(change, api, a['token'], b['user'], active=False, expected=None)
                two = pool.submit(change, api, b['token'], a['user'], active=False, expected=None)
                statuses = sorted([one.result(timeout=12), two.result(timeout=12)])
            check(statuses in ([200, 401], [200, 403]) and lab.sql("""SELECT
                  (SELECT count(*) FROM identity.account WHERE enabled),
                  (SELECT count(*) FROM identity.account_audit WHERE action='account.suspended'),
                  (SELECT count(*) FROM identity.access_grant g JOIN identity.account a ON a.id=g.user_id
                   WHERE NOT a.enabled AND g.revoked_at IS NULL)""") == '1|1|0',
                  'Concurrent mutual suspension leaves one eligible administrator and no live grant for the loser')
            survivor = a if one.result() == 200 else b
            role_sql(lab, withdraw(survivor), maintenance=True, refused='23514')
            check(len(api('/users', access=survivor['token'])['accounts']) == 2,
                  'A suspended administrator cannot justify withdrawing the remaining one')


def scope():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            manager = admin(lab, api)
            token, uid = manager['token'], manager['user']['id']
            peer, code = seed(lab)
            _, activated = activate(lab, api, code)
            plain = activated['access']
            check('canAdministerAccounts' not in api('/users/me', access=plain),
                  'An activated ordinary account has no account-administration hint')
            api('/users', access=plain, expected=403)
            create(api, plain, expected=403)
            change(api, plain, manager['user'], expected=403)
            invite(lab, api, plain, manager['user'], 403)
            for field in ('canManageUsers', 'canAdministerAccounts', 'roleIds', 'operatorId'):
                api('/users', 'POST', dict(handle='test.invalid', displayName='Test') | {field: True}, token, 400)
                for target in (uid, peer['id']):
                    api('/users/' + target, 'PUT', dict(revision=1, displayName='Test', enabled=True)
                        | {field: True}, token, 400)
            api('/users/me', 'PUT', dict(revision=1, displayName='Test', theme='light', density='standard'), token, 403)
            check(lab.sql('SELECT count(*) FROM identity.account_administration') == '1',
                  'No self or third-party assignment through profile, creation or edit input')
            for path in ('/audit/accounts', '/audit/access', '/audit/network', '/network-policy'):
                api(path, access=token, expected=403)
            api('/network-policy', 'PUT', dict(revision=0, allow=[], deny=[]), token, 403)
            check(role_sql(lab, 'SELECT count(*) FROM identity.audit_timeline') == '0',
                  'Network policy and the audit timeline remain closed')
            company = api('/tenants', 'POST', dict(requestId=str(uuid4()), name='Testbetrieb'), plain, 201)
            path = '/tenants/' + company['id']
            api(path, access=token, expected=404)
            api(path + '/members/' + uid + '?revision=1', 'PUT', access=token, expected=404)
            api(path + '/permissions', access=token, expected=404)
            api(path + '/permissions/roles', 'POST',
                dict(revision=0, name='Test', permissions=['tenant.rename']), token, 404)
            api(path + '/audit/changes', access=token, expected=404)
            issued = api(path + '/tokens', 'POST', dict(name='Lesen', hours=1), plain)
            lab.protect(issued['secret'])
            api(path + '/tokens', access=token, expected=404)
            api(path + '/tokens/' + issued['token']['id'], 'DELETE', access=token, expected=404)
            check(api(path, access=issued['secret'])['id'] == company['id'] and
                  lab.sql(f"SELECT count(*) FROM tenancy.membership WHERE user_id='{uid}'") == '0',
                  'No foreign tenant, membership, permission, audit or API-token access')
            api('/users', access=issued['secret'], expected=403)
            api('/users/' + uid + '/activation', 'POST', access=issued['secret'], expected=403)
            # Even a real personal API token of this very administrator never carries the proof.
            own = api('/tenants', 'POST', dict(requestId=str(uuid4()), name='Eigenes Testprojekt'), token, 201)
            personal = api('/tenants/' + own['id'] + '/tokens', 'POST', dict(name='Test', hours=1), token)
            lab.protect(personal['secret'])
            api('/users', access=personal['secret'], expected=403)
            check(api('/tenants/' + own['id'], access=personal['secret'])['id'] == own['id'],
                  'The explicitly created tenant retains its ordinary API scope without any platform authority')
            own_id, session = manager['grant']['sessionId'], manager['original']['sessionId']
            proof = digest(token)
            sql_scope = f"""BEGIN; SET LOCAL craftos.actor_id='{uid}'; SET LOCAL craftos.user_admin='no';
                SET LOCAL craftos.account_session='{own_id}'; SET LOCAL craftos.account_digest='{proof}';
                SET LOCAL craftos.account_operation='list';"""
            check(role_sql(lab,sql_scope + f"""SELECT identity.account_admin_current(),
                    (SELECT count(*) FROM identity.account), (SELECT count(*) FROM identity.audit_timeline),
                    (SELECT count(*) FROM identity.login_key WHERE user_id='{peer['id']}'),
                    (SELECT count(*) FROM identity.access_grant WHERE user_id='{peer['id']}'),
                    (SELECT count(*) FROM identity.second_factor WHERE user_id='{peer['id']}'); ROLLBACK;""") == 't|2|0|0|0|0',
                  'The precise SQL proof permits directory reads without disclosing keys, factors, grants or audit')
            check(role_sql(lab,sql_scope + f"""SET LOCAL craftos.account_session='{session}';
                  SELECT identity.account_admin_current(); ROLLBACK;""") == 'f',
                  'Mixing the session id of another grant with a valid digest cannot satisfy MFA')
            for query in ("SELECT * FROM identity.account_administration",
                          "SELECT * FROM identity.account_admin_proof",
                          "UPDATE identity.account_administration SET revoked_at=now()",
                          "INSERT INTO identity.account_administration DEFAULT VALUES",
                          "DELETE FROM identity.account_administration",
                          "INSERT INTO identity.account_admin_proof DEFAULT VALUES"):
                role_sql(lab, sql_scope + query, refused=True)
            role_sql(lab, sql_scope + f"SELECT identity.record_account_proof('{session}'); COMMIT")
            check(lab.sql("SELECT count(*) FROM identity.account_admin_proof") == '1',
                  'Runtime has no direct permission write and cannot stamp an old activation session')
            change(api, token, peer, active=False)
            api(path, access=issued['secret'], expected=401)
            api('/users/me', access=plain, expected=401)
            check(lab.sql(f"SELECT count(*) FROM tenancy.membership WHERE user_id='{peer['id']}'") == '1',
                  'Suspension retires the subject’s API tokens as well as sessions, preserving memberships')


def rollback_and_expiry():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            manager = admin(lab, api)
            token = manager['token']
            user = create(api, token)
            pending = invite(lab, api, token, user)
            lab.sql("""ALTER TABLE identity.access_audit ADD CONSTRAINT test_reject
                       CHECK (action <> 'login.invited') NOT VALID""")
            invite(lab, api, token, user, 503)
            lab.sql('ALTER TABLE identity.access_audit DROP CONSTRAINT test_reject')
            check(lab.sql(f"""SELECT code_digest FROM identity.login_key
                               WHERE user_id = '{user['id']}'""") == digest(pending),
                  'Invitation audit failure preserves the previous unused activation')
            _, first = activate(lab, api, pending)
            lab.sql("""ALTER TABLE identity.account_audit ADD CONSTRAINT test_reject
                       CHECK (action <> 'account.suspended') NOT VALID""")
            change(api, token, user, active=False, expected=503)
            lab.sql('ALTER TABLE identity.account_audit DROP CONSTRAINT test_reject')
            check(api('/users/me', access=first['access'])['account'] == user,
                  'Suspension audit failure rolls back revocation, status, name and revision')
            other = create(api, token, 'test.awaiting')
            old = invite(lab, api, token, other)
            blocked = change(api, token, other, active=False)
            change(api, token, blocked, active=True)
            api('/auth/activate', 'POST', dict(code=old, password=secrets.token_urlsafe(27), device='Test'), expected=401)
            check(lab.sql(f"SELECT count(*) FROM identity.login_key WHERE user_id='{other['id']}'") == '0',
                  'Suspension invalidates pending activation permanently')
            api('/auth/recover', 'POST', dict(handle=manager['user']['handle'], password=manager['password'],
                    recoveryCode=manager['recovery']), expected=409)
            check(api('/factors', access=token)['totpEnabled'],
                  'Recovery cannot remove the mandatory factor of an assigned administrator')
            uid = manager['user']['id']
            role_sql(lab, f"""BEGIN; SET LOCAL craftos.actor_id='{uid}';
                DELETE FROM identity.second_factor WHERE user_id='{uid}'; COMMIT;""")
            check(api('/factors', access=token)['totpEnabled'], 'The runtime role cannot delete an assigned factor')
            # Isolate all timing changes to the throwaway database.
            sid = manager['grant']['sessionId']
            lab.sql(f"""BEGIN;
                UPDATE identity.access_grant SET issued_at=now()-interval '5 minutes 1 second' WHERE id='{sid}';
                UPDATE identity.account_admin_proof SET verified_at=now()-interval '5 minutes 1 second'
                    WHERE session_id='{sid}'; COMMIT;""")
            check('canAdministerAccounts' not in api('/users/me', access=token),
                  'The administrative proof expires before the ordinary personal session')
            api('/users', access=token, expected=403)
            create(api, token, 'test.expired', expected=403)
            change(api, token, user, active=False, expected=403)
            invite(lab, api, token, other, 403)
            check(lab.sql("SELECT count(*) FROM identity.account WHERE handle='test.expired'") == '0',
                  'All four administrative paths deny an expired proof')


def renewal_and_restore():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            first, second = admin(lab, api), admin(lab, api)
            token = first['token']
            renewed = api('/sessions/renew', 'POST', access=token)
            lab.protect(renewed['access'])
            api('/users', access=token, expected=401)
            api('/users', access=renewed['access'], expected=403)
            check('canAdministerAccounts' not in api('/users/me', access=renewed['access']),
                  'Rotating the personal session secret cannot carry or refresh the existing MFA proof')
            token = second['token']
        with lab.server() as api:
            check(api('/users/me', access=token).get('canAdministerAccounts') is True,
                  'The same unexpired verified session survives a Host-only restart')
            api('/users', access=token)
        dump = lab.dump()
        with Lab() as other:
            other.bootstrap()
            other.restore(dump)
            check('schema current' in other.migrate() and other.sql(
                'SELECT count(*) FROM identity.account_administration') == '2',
                'Database restore preserves decisions without adding an administrator')
            with other.server() as api:
                api('/users', access=token, expected=403)
                check('canAdministerAccounts' not in api('/users/me', access=token) and other.sql(
                    'SELECT count(*) FROM identity.account_administration a WHERE identity.assignment_live(a)') == '0',
                    'A copied session cannot carry administrative access into a different database')
        lab.restart_db()
        with lab.server() as api:
            api('/users', access=token, expected=403)
            check('canAdministerAccounts' not in api('/users/me', access=token),
                  'Restarting PostgreSQL invalidates administrative proof without losing the account')


def eligibility():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            user, invitation = seed(lab)
            password, original = activate(lab, api, invitation)
            assign(lab, user)
            grant = api('/auth/login', 'POST', dict(handle=user['handle'], password=password, device='Test'))
            lab.protect(grant['access'])
            for session in (original, grant):
                api('/users', access=session['access'], expected=403)
                check('canAdministerAccounts' not in api('/users/me', access=session['access']),
                      'An assignment without a fresh verified MFA login cannot authorize account management')
            regular = enroll(lab, api, *seed(lab))
            personal = login(lab, api, regular)
            api('/users', access=personal['access'], expected=403)
            check(lab.sql('SELECT count(*) FROM identity.account_admin_proof') == '0',
                  'Verified MFA alone never assigns or records administrative authority')
            subject = regular['user']['id']
            role_sql(lab, f"""INSERT INTO identity.account_administration
                (user_id,decision_id,operator_id,granted_at,server_id,database_oid,marker_oid)
                VALUES ('{subject}','{uuid4()}','{uuid4()}',clock_timestamp(),(pg_control_system()).system_identifier,
                    (SELECT oid FROM pg_database WHERE datname=current_database()),
                    'identity.account_administration'::regclass)""", maintenance=True, refused=True)
            manager = admin(lab, api)
            role_sql(lab, withdraw(manager), maintenance=True, refused='23514')
            check(lab.sql('SELECT count(*) FROM identity.account_administration') == '2',
                  'Maintenance cannot assign another administrator or count a password-only replacement')
            uid, token = manager['user']['id'], manager['token']
            # The synthetic owner changes only the disposable factor row.
            lab.sql(f"UPDATE identity.second_factor SET protected_key=protected_key || decode('00','hex') WHERE user_id='{uid}'")
            api('/users', access=token, expected=403)
            check('canAdministerAccounts' not in api('/users/me', access=token),
                  'Replacing a factor invalidates existing proof even with the same active personal session')
            lab.sql('ALTER POLICY management_read ON identity.account_administration USING (false)')
            check(api.request('/health/ready')[0] == 503 and lab.sql(
                'SELECT identity.account_admin_development()') == 'f',
                'Missing assignment visibility fails readiness and does not restore development access')


def first_administrator():
    # Optional joint exercise only in a checkout containing the preceding stage.
    from first_admin_smoke import provision, activate as activate_first, enroll as enroll_first
    with Lab() as lab:
        request, code = provision(lab)
        password = secrets.token_urlsafe(27)
        with lab.server() as api:
            session = activate_first(lab, api, code, password)
            check(lab.sql("""SELECT a.user_id=f.user_id AND a.operator_id=f.operator_id AND
                    a.decision_id=f.decision_id AND a.granted_at=f.issued_at
                    FROM identity.first_administrator f CROSS JOIN identity.account_administration a""") == 't',
                  'The independently authorized first decision is preserved exactly once')
            grant, recovery = enroll_first(lab, api, request, session, password)
            token = grant['access']
            check(api('/users/me', access=token).get('canAdministerAccounts') is True,
                  'Only the new verified login opens the initial directory')
            target = create(api, token)
            target = change(api, token, target, name='Neuer Anzeigename')
            invite(lab, api, token, target)
            change(api, token, target, active=False)
            check(lab.sql('SELECT count(*) FROM tenancy.membership') == '0',
                  'The command through account lifecycle grants no tenant rights')
            second = admin(lab, api)
            invite(lab, api, second['token'], dict(id=request['userId']), 409)
            api('/auth/recover', 'POST', dict(handle=request['handle'], password=password,
                                              recoveryCode=recovery), expected=409)
            manager = dict(user=dict(id=request['userId']), decision=request['decisionId'])
            check(role_sql(lab, withdraw(manager), maintenance=True) == 't',
                  'An independent maintenance withdrawal retires the original decision')
            api('/users', access=token, expected=403)
        check('schema current' in lab.migrate() and lab.sql(
            'SELECT count(*) FROM identity.account_administration WHERE revoked_at IS NOT NULL') == '1',
            'Migration replay does not restore the withdrawn initial right')


def browser():
    with Lab() as lab:
        start(lab)
        with lab.server() as api:
            manager = enroll(lab, api, *seed(lab))
            assign(lab, manager['user'])
            lab.browser(api, 'account_admin_browser.mjs', key=manager['key'],
                        handle=manager['user']['handle'], password=manager['password'])
        check(lab.sql("""SELECT enabled,revision,display_name,
                 (SELECT count(*) FROM tenancy.membership),
                 (SELECT count(*) FROM identity.account_administration),
                 (SELECT count(*) FROM identity.access_audit WHERE action='login.invited')
                 FROM identity.account WHERE handle='test.browser'""") == 't|3|Geändertes Testkonto|0|1|2',
              'Chromium: MFA login, directory, create, invite, suspend, rename, enable and hide secrets at expiry')


if __name__ == '__main__':
    if not __debug__:
        raise RuntimeError('Assertions required')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--browser', action='store_true', help='Also exercise the built web client via Chromium')
    parser.add_argument('--with-first-admin', action='store_true', help='Also exercise the preceding stage if integrated')
    options = parser.parse_args()
    lifecycle()
    eligibility()
    scope()
    rollback_and_expiry()
    withdrawal()
    competing_suspensions()
    renewal_and_restore()
    if options.browser:
        browser()
    if options.with_first_admin:
        first_administrator()
