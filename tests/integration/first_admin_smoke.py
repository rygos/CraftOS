"""Opt-in #411. Run only on fresh local synthetic resources created by Lab."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
import argparse
import fcntl
import hashlib
import json
import os
import re
import secrets
from select import select
import subprocess
import termios
import time
from uuid import uuid4

from factors_smoke import totp
from identity_install_lab import Lab, fresh_step


def check(ok, label):
    if not ok:
        raise AssertionError(label)
    print("ok - " + label, flush=True)


def decision(lab):
    facts = lab.sql("""SELECT (pg_control_system()).system_identifier,
        (SELECT oid FROM pg_database WHERE datname=current_database()),
        (extract(epoch FROM pg_postmaster_start_time())*1000000)::bigint""")
    server, database, postmaster = map(int, facts.split('|'))
    return dict(purpose='craftos.first-admin.v1', installationId=str(uuid4()), decisionId=str(uuid4()),
                operatorId=str(uuid4()), userId=str(uuid4()), handle='test.first', displayName='Test Erstanlage',
                caSha256=hashlib.sha256((lab.work / 'ca.pem').read_bytes()).hexdigest(),
                serverId=server, databaseOid=database, postmasterMicros=postmaster,
                expiresAt=(datetime.now(timezone.utc) + timedelta(minutes=4)).isoformat().replace('+00:00', 'Z'))


def authorize(lab, data):
    raw = json.dumps(data).encode()
    file = lab.state / 'approval.json'
    with os.fdopen(os.open(file, os.O_CREAT | os.O_WRONLY | os.O_EXCL, 0o600), 'wb') as stream:
        stream.write(raw)
    lab.bootstrap(witness='craftos_first_' + hashlib.sha256(raw).hexdigest()[:48])
    return file


def controlling_terminal():
    os.setsid()
    fcntl.ioctl(0, termios.TIOCSCTTY, 0)


@contextmanager
def command(lab, approval, *, env=None, args=('first-admin',), terminal=True):
    # The protected terminal is separate from captured diagnostics. Neither
    # credentials nor HTTP bodies are included in subprocess failures.
    master, slave = os.openpty()
    try:
        os.fchmod(slave, 0o600)
        child = subprocess.Popen([lab.dotnet, lab.migrator, *args], cwd=lab.work,
            env=lab.migration_env | {'CRAFTOS_FIRST_ADMIN_FILE': str(approval)} | (env or {}),
            stdin=slave if terminal else subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
            preexec_fn=controlling_terminal if terminal else None, umask=0o077)
        try:
            def finish():
                stdout, stderr = child.communicate(timeout=90)
                lab._check_output(stdout + stderr)
                output = os.read(master, 2048) if select([master], [], [], 0)[0] else b''
                codes = re.findall(rb'ac_[0-9a-f]{64}', output)
                if child.returncode != 0:
                    if codes:
                        raise AssertionError('Credential delivered on failure')
                    return child.returncode, None
                if len(codes) != 1:
                    raise AssertionError('Expected exactly one terminal delivery')
                code = codes[0].decode()
                lab.protect(code)
                return 0, code
            yield finish
        finally:
            if child.poll() is None:
                child.kill()
                child.wait(10)
            child.stdout.close()
            child.stderr.close()
    finally:
        os.close(slave)
        os.close(master)


def invoke(lab, approval, **options):
    with command(lab, approval, **options) as finish:
        return finish()


def release(lab):
    lab.close_witness()
    lab.sql('GRANT CONNECT ON DATABASE craftos TO craftos_host_runtime;')


def provision(lab):
    request = decision(lab)
    file = authorize(lab, request)
    result, code = invoke(lab, file)
    check(result == 0 and code, 'First administrator issued once on the protected terminal')
    release(lab)
    return request, code


def activate(lab, api, code, phrase):
    input_data = dict(code=code, password=phrase, device='Testgerät')
    lab.protect(phrase)
    api('/auth/activate', 'POST', input_data | dict(password='short'), expected=400)
    api('/auth/activate', 'POST', input_data | dict(code='ac_' + secrets.token_hex(32)), expected=401)
    def exchange(_):
        return api.request('/api/v1/auth/activate', 'POST', input_data)
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(exchange, range(2)))
    check(sorted(status for status, _ in results) == [200, 401], 'Concurrent exchange consumes exactly one code')
    session = json.loads(next(body for status, body in results if status == 200))
    lab.protect(session['access'])
    check(session.get('enrollmentOnly') and session['absoluteEnd'] == session['expiresAt']
          and lab.sql("""SELECT count(*) FROM identity.access_grant g JOIN identity.first_administrator f
                         ON f.user_id = g.user_id AND g.expires_at=f.expires_at AND g.absolute_end=f.expires_at""") == '1',
          'First session is limited to enrollment within the original deadline')
    return session


def enroll(lab, api, account, session, password):
    token = session['access']
    login = dict(handle=account['handle'], password=password, device='Testgerät')
    api('/auth/login', 'POST', login, expected=401)
    check(not api('/factors', access=token)['totpEnabled'], 'The original session may read its own enrollment')
    for path, method in [('/users/me', 'GET'), ('/users', 'GET'), ('/users', 'POST'), ('/sessions', 'GET'),
                         ('/tenants', 'GET'), ('/tenants', 'POST'), ('/sessions/renew', 'POST'),
                         ('/sessions/' + str(uuid4()), 'DELETE'), ('/factors/passkeys/start', 'POST'),
                         ('/factors/totp/disable', 'POST'), ('/users/' + account['userId'] + '/activation', 'POST')]:
        api(path, method, {} if method == 'POST' else None, token, 403)
    check(lab.sql('SELECT count(*) FROM tenancy.membership') == '0',
          'Enrollment cannot read the directory, create tenants, renew, manage passkeys or issue codes')
    api('/factors/totp/start', 'POST', dict(password=secrets.token_urlsafe(27)), token, 401)
    setup = api('/factors/totp/start', 'POST', dict(password=password), token)
    lab.protect(setup['key'], setup['state'])
    confirm = dict(state=setup['state'], code='abc')
    api('/factors/totp/enable', 'POST', confirm, token, 401)
    check(lab.sql('SELECT count(*) FROM identity.first_confirmation') == '0', 'Invalid MFA leaves no confirmation')
    lab.sql("""ALTER TABLE identity.first_confirmation ADD CONSTRAINT test_reject CHECK(false) NOT VALID""")
    confirm['code'] = totp(setup['key'], fresh_step() - 1)
    api('/factors/totp/enable', 'POST', confirm, token, 503)
    check(lab.sql("""SELECT (SELECT count(*) FROM identity.second_factor),
        (SELECT count(*) FROM identity.factor_use), (SELECT count(*) FROM identity.access_audit WHERE action='totp.enabled'),
        (SELECT count(*) FROM identity.access_grant WHERE revoked_at IS NULL)""") == '0|0|0|1',
        'Failure writing the confirmation rolls back MFA, replay protection, audit and session retirement')
    lab.sql('ALTER TABLE identity.first_confirmation DROP CONSTRAINT test_reject')
    confirm['code'] = totp(setup['key'], fresh_step() - 1)
    recovery = api('/factors/totp/enable', 'POST', confirm, token)
    lab.protect(recovery['code'])
    api('/factors', access=token, expected=401)
    api('/factors/totp/enable', 'POST', confirm, token, 401)
    api('/auth/login', 'POST', login, expected=401)
    grant = api('/auth/login', 'POST', login | dict(code=totp(setup['key'], int(time.time()) // 30)))
    lab.protect(grant['access'])
    check(set(grant) == {'access', 'sessionId', 'expiresAt', 'absoluteEnd'} and
          lab.sql('SELECT session_id FROM identity.first_confirmation') == session['sessionId'],
          'Only a fresh password and TOTP login succeeds, with the original session retired')
    profile = api('/users/me', access=grant['access'])
    check(profile['account']['id'] == account['userId'] and not profile['canManageUsers']
          and lab.sql('SELECT count(*) FROM tenancy.membership') == '0',
          'Stable first identity without the development platform flag or automatic tenant rights')
    return grant, recovery['code']


def lifecycle():
    with Lab() as lab:
        request, code = provision(lab)
        password = secrets.token_urlsafe(27)
        with lab.server() as api:
            session = activate(lab, api, code, password)
        with lab.server() as api:
            check(not api('/factors', access=session['access'])['totpEnabled'],
                  'After a Host restart only the original unexpired enrollment session can continue')
            grant, recovery = enroll(lab, api, request, session, password)
            combined = lab.sql("SELECT to_regclass('identity.account_administration') IS NOT NULL") == 't'
            api('/users', access=grant['access'], expected=200 if combined else 403)
        lab.restart_db()
        with lab.server() as api:
            check(api('/users/me', access=grant['access'])['account']['id'] == request['userId'],
                  'Confirmed personal identity survives a database and Host restart')
        dump = lab.dump()
        with Lab() as other:
            other.bootstrap()
            other.restore(dump)
            check('schema current' in other.migrate(), 'Database-only restore is current under normal migrations')
            with other.server() as api:
                api('/users/me', access=grant['access'], expected=401)
                api('/auth/activate', 'POST', dict(code=code, password=password, device='Test'), expected=401)
                api('/auth/recover', 'POST', dict(handle=request['handle'], password=password,
                                                  recoveryCode=recovery), expected=401)
            check(other.sql('''SELECT (SELECT count(*) FROM identity.second_factor),
                (SELECT count(*) FROM identity.access_grant WHERE revoked_at IS NULL),
                (SELECT count(*) FROM identity.access_audit WHERE action = 'factors.recovered')''') == '1|1|0',
                  'Recovery cannot alter a restored factor, session or audit')
            check(other.sql('SELECT user_id FROM identity.first_administrator') == request['userId'],
                  'Restored installation preserves the claim and isolates the original access')


def no_accounts(lab):
    return lab.sql("""SELECT NOT EXISTS (SELECT FROM pg_class WHERE relnamespace='identity'::regnamespace)""") == 't'


def boundary():
    with Lab() as lab:
        data = decision(lab)
        approval = authorize(lab, data)
        original = approval.read_bytes()
        for options in [dict(terminal=False), dict(args=('first-admin', '--password')),
                        dict(args=('first-admin', '--reset')), dict(args=()),
                        dict(env={'DOTNET_ENVIRONMENT': 'Development'}),
                        dict(env={'SSH_TTY': '/dev/pts/0'}), dict(env={'PGHOST': 'localhost'}),
                        dict(env={'CRAFTOS_DEV_ACCOUNTS': str(lab.work / 'absent')}),
                        dict(env={'CRAFTOS_DB_MIGRATION_FILE': str(lab.runtime_file)})]:
            assert invoke(lab, approval, **options)[0] == 1
        check(no_accounts(lab), 'Private terminal, fixed arguments, Production profile and migration role required')
        approval.chmod(0o644)
        assert invoke(lab, approval)[0] == 1
        approval.chmod(0o600)
        ca = lab.work / 'ca.pem'
        original_ca = ca.read_bytes()
        ca.chmod(0o644)
        assert invoke(lab, approval)[0] == 1
        ca.chmod(0o600)
        ca.write_bytes(original_ca + b'\n')
        assert invoke(lab, approval)[0] == 1
        ca.write_bytes(original_ca)
        check(no_accounts(lab), 'The database CA must be private and byte-for-byte bound to the decision')
        link = lab.state / 'reference'
        link.symlink_to(approval)
        assert invoke(lab, link)[0] == 1
        link.unlink()
        os.link(approval, link)
        assert invoke(lab, approval)[0] == 1
        link.unlink()
        os.mkfifo(link, 0o600)
        assert invoke(lab, link)[0] == 1
        check(no_accounts(lab), 'Public, symlink, hardlink and FIFO inputs fail before migration')
        for change in (dict(userId=str(uuid4())), dict(installationId=str(uuid4())), dict(handle='dev-unapproved'),
                       dict(displayName='Different'), dict(purpose='restore'), dict(unexpected=True),
                       dict(decisionId=data['userId']), dict(expiresAt='2000-01-01T00:00:00Z')):
            approval.write_bytes(json.dumps(data | change).encode())
            assert invoke(lab, approval)[0] == 1
        approval.write_bytes(original + b' ')
        assert invoke(lab, approval)[0] == 1
        approval.write_bytes(original)
        check(no_accounts(lab), 'Changed decision bytes, identity, scope and expired evidence are rejected')
        lab.close_witness()
        check(invoke(lab, approval)[0] == 1 and no_accounts(lab),
              'Exact protected bytes without a live independent bootstrap grant nothing')

    with Lab() as lab:
        lab.bootstrap()
        approval = authorize(lab, decision(lab))
        check(invoke(lab, approval)[0] == 1 and no_accounts(lab),
              'Replaying bootstrap against an empty existing schema fails even when xmin was refreshed')

    with Lab() as lab:
        approval = authorize(lab, decision(lab))
        lab.sql('CREATE TABLE tenancy.simulated_restore (id integer)')
        check(invoke(lab, approval)[0] == 1 and no_accounts(lab),
              'An existing object in another module prevents all migrations and provisioning')

    with Lab() as lab:
        approval = authorize(lab, decision(lab))
        lab.sql('SELECT lo_create(0)')
        check(invoke(lab, approval)[0] == 1 and no_accounts(lab),
              'Storage outside the schema tables prevents provisioning on a non-empty database')

    with Lab() as lab:
        approval = authorize(lab, decision(lab))
        lab.sql('GRANT CONNECT ON DATABASE craftos TO craftos_host_runtime')
        check(invoke(lab, approval)[0] == 1 and no_accounts(lab),
              'Runtime quarantine is required before the one-time maintenance phase')


def simultaneous():
    with Lab() as lab:
        data = decision(lab)
        file = authorize(lab, data)
        with command(lab, file) as one, command(lab, file) as two:
            results = [one(), two()]
        check(sorted(rc for rc, _ in results) in ([0, 1], [0, 2]), 'Two local commands have a single successful claimant')
        code = next(code for rc, code in results if rc == 0)
        check(invoke(lab, file)[0] == 1, 'No implicit retry, new secret, reset or reactivation after a lost response')
        uid, operator = data['userId'], data['operatorId']
        evidence = lab.sql("""SELECT f.installation_id,f.decision_id,f.user_id,f.operator_id,
            f.expires_at=f.issued_at+interval '15 minutes', k.activate_before=f.expires_at,
            k.password_hash IS NULL, k.code_digest, a.actor_id, a.action, e.actor_id, e.action
            FROM identity.first_administrator f JOIN identity.login_key k USING(user_id)
            JOIN identity.account_audit a USING(user_id) JOIN identity.access_audit e USING(user_id)
            WHERE e.action='login.invited'""")
        check(evidence.split('|') == [data['installationId'], data['decisionId'], uid, operator, 't', 't', 't',
              hashlib.sha256(code.encode()).hexdigest().upper(), operator, 'account.initialized', operator, 'login.invited'],
              'One exact operator, stable user, 15-minute digest and matching account/access audit')
        rows = lab._run(lab.pg / 'pg_dump', '-Fp', '--data-only', '-w', '-d', 'craftos', env=lab.pg_env)
        check(code.encode() not in rows, 'Plain database export contains no activation secret')
        check(lab.sql("""SELECT NOT has_table_privilege('craftos_host_runtime','identity.first_administrator',
                      'INSERT,UPDATE,DELETE,TRUNCATE') AND NOT has_any_column_privilege('craftos_host_runtime',
                      'identity.first_administrator','INSERT,UPDATE') AND NOT has_column_privilege(
                      'craftos_host_runtime','identity.first_administrator','operator_id','SELECT')""") == 't',
              'Runtime cannot issue or change a claim or read the approving identity')
        check(lab.sql('SET ROLE craftos_host_runtime; SELECT count(*) FROM identity.audit_timeline') == '0',
              'The owner-side consistency check never exposes the original audit through the timeline view')
        release(lab)
        check('schema current' in lab.migrate(), 'Normal migration is idempotent and never reissues the code')
        dump = lab.dump()
        with Lab() as other:
            other.bootstrap()
            other.restore(dump)
            copied = other.state / 'approval.json'
            copied.write_bytes(file.read_bytes())
            copied.chmod(0o600)
            check(invoke(other, copied)[0] == 1, 'Pending restore cannot run the command even with copied private input')
            with other.server() as api:
                api('/auth/activate', 'POST', dict(code=code, password=secrets.token_urlsafe(27), device='Test'), expected=401)
            check(other.sql('SELECT password_hash IS NULL FROM identity.login_key') == 't',
                  'A copied, still-valid activation cannot establish a password on an isolated restore')
        lab.restart_db()
        with lab.server() as api:
            api('/auth/activate', 'POST', dict(code=code, password=secrets.token_urlsafe(27), device='Test'), expected=401)
        check(invoke(lab, file)[0] == 1 and lab.sql('SELECT count(*) FROM identity.account') == '1',
              'Interrupted installation cannot silently reset its pending account after a database restart')


def damaged_claim():
    with Lab() as lab:
        data, code = provision(lab)
        password = secrets.token_urlsafe(27)
        lab.protect(password)
        body = dict(code=code, password=password, device='Test')
        with lab.server() as api:
            substitute = 'ac_' + secrets.token_hex(32)
            lab.protect(substitute)
            lab.sql(f"UPDATE identity.login_key SET code_digest='{hashlib.sha256(substitute.encode()).hexdigest().upper()}'")
            api('/auth/activate', 'POST', body | dict(code=substitute), expected=401)
            lab.sql(f"UPDATE identity.login_key SET code_digest='{hashlib.sha256(code.encode()).hexdigest().upper()}'")
            check(lab.sql('SELECT password_hash IS NULL FROM identity.login_key') == 't',
                  'A substituted activation digest cannot replace the original operator decision')
            lab.sql("ALTER POLICY initial_read ON identity.first_administrator USING (false)")
            check(api.request('/health/ready')[0] == 503 and
                  api('/auth/activate', 'POST', body, expected=None) == 401,
                  'Hidden provenance fails readiness and cannot yield an ordinary account')
            lab.sql("ALTER POLICY initial_read ON identity.first_administrator USING (true)")
            lab.sql("UPDATE identity.account_audit SET action='account.created'")
            check(api.request('/health/ready')[0] == 503 and
                  api('/auth/activate', 'POST', body, expected=None) == 401,
                  'Missing original account audit blocks all activation')
            lab.sql("UPDATE identity.account_audit SET action='account.initialized'")
            lab.sql("""UPDATE identity.first_administrator SET issued_at=now()-interval '14 minutes',
                     expires_at=now()+interval '1 minute';
                     UPDATE identity.login_key SET activate_before=(SELECT expires_at FROM identity.first_administrator)""")
            session = api('/auth/activate', 'POST', body)
            lab.protect(session['access'])
            setup = api('/factors/totp/start', 'POST', dict(password=password), session['access'])
            lab.protect(setup['key'], setup['state'])
            check(setup['expiresAt'] == session['absoluteEnd'],
                  'Late enrollment cannot show or use a deadline beyond the original fifteen minutes')
            lab.sql('DELETE FROM identity.first_administrator')
            check(api.request('/health/ready')[0] == 503 and
                  api('/users/me', access=session['access'], expected=None) == 401 and
                  api('/auth/login', 'POST', dict(handle=data['handle'], password=password, device='Test'),
                      expected=None) == 401, 'A partial restore cannot promote an enrollment session')


def development_collision():
    with Lab() as lab:
        data, _ = provision(lab)
        manifest = lab.state / 'synthetic.json'
        ids = [data['userId'], str(uuid4())]
        values = [secrets.token_hex(32) for _ in ids]
        lab.protect(*values)
        manifest.write_text(json.dumps([dict(id=uid, digest=hashlib.sha256(token.encode()).hexdigest(),
            expires=(datetime.now(timezone.utc) + timedelta(minutes=5)).isoformat(), canManageUsers=True)
            for uid, token in zip(ids, values)]))
        manifest.chmod(0o600)
        lab.env.update(DOTNET_ENVIRONMENT='Development', ASPNETCORE_ENVIRONMENT='Development',
                       CRAFTOS_DEV_ACCOUNTS=str(manifest))
        with lab.server() as api:
            for token in values:
                api('/users', access=token, expected=401)
        check(lab.sql("""SELECT (SELECT count(*) FROM identity.account),
                           (SELECT count(*) FROM identity.account_audit)""") == '1|1',
              'Development credentials cannot impersonate the initial account or register on a claimed database')


def expired():
    with Lab() as lab:
        _, code = provision(lab)
        lab.sql("""UPDATE identity.login_key SET activate_before=now()-interval '1 second';
            UPDATE identity.first_administrator SET issued_at=now()-interval '16 minutes',
                expires_at=now()-interval '1 minute'""")
        with lab.server() as api:
            api('/auth/activate', 'POST', dict(code=code, password=secrets.token_urlsafe(27), device='Test'), expected=401)
        check(lab.sql("""SELECT password_hash IS NULL AND (SELECT count(*) FROM identity.access_grant)=0
                      FROM identity.login_key""") == 't', 'Expiry creates neither credentials nor a session')


def failed_claim():
    with Lab() as lab:
        data = decision(lab)
        file = authorize(lab, data)
        marker = 'craftos_first_' + hashlib.sha256(file.read_bytes()).hexdigest()[:48]
        # Hold the original bootstrap connection. As soon as Identity DDL
        # commits, fail just the final INSERT, after EF saved both audit rows.
        barrier = f"""DO $wait$ BEGIN
            FOR i IN 1..1200 LOOP
                EXIT WHEN EXISTS (SELECT FROM pg_class WHERE relnamespace = 'identity'::regnamespace
                                  AND relname = 'first_administrator');
                PERFORM pg_sleep(0.025);
            END LOOP;
        END $wait$;
        ALTER TABLE identity.first_administrator ADD CONSTRAINT test_reject CHECK(false) NOT VALID;
        COMMIT; BEGIN; LOCK TABLE {marker} IN ACCESS SHARE MODE; SELECT 'armed';
        """.encode()
        witness = lab._witness
        with command(lab, file) as finish:
            witness.stdin.write(barrier)
            witness.stdin.flush()
            if not select([witness.stdout], [], [], 40)[0] or os.read(witness.stdout.fileno(), 6) != b'armed\n':
                raise RuntimeError('Synthetic claim constraint not applied')
            check(finish()[0] == 1 and 'test_reject' in (lab.work / 'postgres.log').read_text(),
                  'The actual command reaches and fails the final claim insert without delivering a secret')
        check(lab.sql("""SELECT (SELECT count(*) FROM identity.account), (SELECT count(*) FROM identity.account_audit),
          (SELECT count(*) FROM identity.login_key), (SELECT count(*) FROM identity.access_audit),
          (SELECT count(*) FROM identity.first_administrator)""") == '0|0|0|0|0',
          'Claim failure rolls account, invitation, both audit rows and installation record back together')
        lab.sql('ALTER TABLE identity.first_administrator DROP CONSTRAINT test_reject')
        check(invoke(lab, file)[0] == 1 and 'schema current' in lab.migrate()
              and lab.sql('SELECT count(*) FROM identity.account') == '0',
              'A migrated but unclaimed database is never treated as pristine again')


def browser():
    with Lab() as lab:
        data, code = provision(lab)
        with lab.server() as api:
            lab.browser(api, 'first_admin_browser.mjs', code=code, handle=data['handle'])
        check(lab.sql("""SELECT count(*) FROM identity.access_grant WHERE revoked_at IS NULL""") == '1'
              and lab.sql('SELECT count(*) FROM identity.first_confirmation') == '1',
              'Chromium: protected activation, TOTP, recovery display and fresh sign-in against the real HTTPS Host')


if __name__ == '__main__':
    if not __debug__:
        raise RuntimeError('Assertions required')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--browser', action='store_true', help='Also exercise the built web client via Chromium')
    options = parser.parse_args()
    boundary()
    failed_claim()
    simultaneous()
    damaged_claim()
    development_collision()
    expired()
    lifecycle()
    if options.browser:
        browser()
