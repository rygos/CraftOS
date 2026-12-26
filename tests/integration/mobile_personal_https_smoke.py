#!/usr/bin/env python3
"""Opt-in developer QA: fresh PostgreSQL, actual Kestrel TLS and mobile client.

Only synthetic inputs; no installed trust changes, no production service or database.
This developer harness is not a prerequisite for the container-only test lab.
"""
import argparse
import contextlib
import json
import os
from hashlib import sha256
from pathlib import Path
import re
import secrets
import shutil
import signal
import socket
import ssl
import subprocess
import sys
import tempfile
import time
from urllib.request import build_opener, HTTPSHandler, ProxyHandler
from uuid import UUID, uuid4

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
import tenancy_smoke
from bootstrap_host_db import provision_sql
from dev_accounts import issue
from resource_fixture import ResourceLab
from mobile_orders_smoke import READ, ASSIGN
from factors_smoke import totp


def require(condition, label):
    if not condition:
        raise RuntimeError(label)
    print('ok - ' + label, flush=True)


def free_port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]


def run(args, *, env=None, data=None, check=True, timeout=180):
    # Never include subprocess input, credentials or arbitrary response text in exceptions.
    result = subprocess.run([str(x) for x in args], env=env, input=data,
                            capture_output=True, text=True, timeout=timeout)
    if check and result.returncode:
        raise RuntimeError(f'{Path(str(args[0])).name} failed ({result.returncode})')
    return result


def write_private(path, value):
    with os.fdopen(os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
        stream.write(value)


@contextlib.contextmanager
def postgres_cluster(pg, data, port, log, env, admin, *, startup_timeout=30):
    # Own the foreground postmaster from creation, not pg_ctl's detached
    # child: even a readiness timeout before postmaster.pid exists has a
    # specific process to stop. Never signal a PID read from an arbitrary file.
    command = [pg/'postgres', '-D', data, '-c', 'listen_addresses=127.0.0.1',
               '-c', 'unix_socket_directories=', '-p', str(port),
               '-c', 'shared_buffers=32MB', '-c', 'max_connections=100',
               '-c', 'dynamic_shared_memory_type=mmap']
    with log.open('w') as stream:
        process = subprocess.Popen([str(x) for x in command], env=env,
                                   stdout=stream, stderr=subprocess.STDOUT,
                                   start_new_session=True)
        try:
            end = time.monotonic() + startup_timeout
            while time.monotonic() < end and process.poll() is None:
                # Probe using the per-run random admin value: a differently
                # bound local PostgreSQL cannot satisfy this readiness check.
                try:
                    probe = run([pg/'psql', '-X', '-q', '-w', '-h', '127.0.0.1',
                                 '-p', str(port), '-U', 'postgres', '-d', 'postgres', '-Atc', 'SELECT 1'],
                                env=env | {'PGPASSWORD': admin, 'PGCONNECT_TIMEOUT': '1'}, check=False, timeout=3)
                    if probe.returncode == 0 and probe.stdout.strip() == '1' and process.poll() is None:
                        break
                except subprocess.TimeoutExpired:
                    pass
                time.sleep(.1)
            else:
                raise TimeoutError('Disposable PostgreSQL did not reach readiness')
            yield
        finally:
            if process.poll() is None:
                # Immediate shutdown is intentional for the disposable cluster.
                # SIGQUIT asks the owned postmaster to terminate its children;
                # the private process group is only a final bounded fallback.
                process.send_signal(signal.SIGQUIT)
                try:
                    process.wait(12)
                except subprocess.TimeoutExpired:
                    with contextlib.suppress(ProcessLookupError):
                        os.killpg(process.pid, signal.SIGKILL)
                    process.wait()
            status = run([pg/'pg_ctl', '-D', data, 'status'], env=env, check=False)
            require(status.returncode == 3, 'Disposable PostgreSQL cluster stopped')


def seed(base, accounts, *, walkthrough=False):
    shop = ResourceLab(base, accounts, 'Synthetische TLS-Montage')
    call, post = shop.call, shop.post
    owner = call('a')['userId']
    protected = []

    def enroll(number, rights):
        handle = 'mobile.' + uuid4().hex[:12]
        user = call('a', collection='users', method='POST', expected=201,
                    body={'handle': handle, 'displayName': 'Test ' + number})['id']
        code = call('a', '/' + user + '/activation', collection='users', method='POST')['code']
        phrase = secrets.token_urlsafe(28)
        access = call(None, '/activate', collection='auth', method='POST', body={
            'code': code, 'password': phrase, 'device': 'Testsetup'})['access']
        protected.extend((code, phrase, access))
        call('a', shop.root + '/members/' + user + f"?revision={call('a', shop.root)['revision']}", method='PUT')
        call('a', shop.organization + '/members/' + user, method='PUT',
             body={'revision': call('a', shop.organization)['revision']})
        member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == user)
        call('a', shop.permissions + '/members/' + user, method='PUT', body={
            'membershipId': member, 'revision': call('a', shop.permissions)['revision'],
            'roleIds': [], 'allow': list(rights), 'deny': []})
        person = shop.add(number, 'Test ' + number, 'Montage', changeAccount=True, membershipId=member)
        return user, handle, phrase, access, person

    user, handle, password, access, person = enroll('TLS-1', READ)
    manager, _, _, dispatch, _ = enroll('TLS-2', ASSIGN)
    foreign, mfa_handle, mfa_password, outsider_access, outsider = enroll('TLS-3', READ)
    customers = shop.root + '/crm/customers'
    customer = post(customers, {'requestId': str(uuid4()), 'customer': {
        'number': 'TLS-TEST', 'kind': 'business', 'name': 'Synthetischer Montagebetrieb'}}, 201)['customer']['id']
    prefix = customers.replace('/crm/customers', '/projects/customers/') + customer
    project = post(prefix + '/projects', {'companyId': shop.company, 'number': 'P-TLS', 'name': 'Testwerk'})['id']
    file = prefix + '/projects/' + project + '/file'
    state = call('a', file)

    def change(**values):
        nonlocal state
        state = post(file, {'revision': state['revision']} | values)

    change(phase={'title': 'Montage'})

    def task(number, responsible):
        site = post(customers + '/' + customer + '/properties', {'number': number, 'name': 'Testhalle ' + number})['property']['id']
        order = post(prefix + '/orders', {'companyId': shop.company, 'number': 'A-LIVE-' + number,
                                        'title': 'Montage'})['id']
        change(order={'orderId': order, 'responsibleId': owner})
        change(site={'propertyId': site, 'readers': []})
        change(package={'title': 'Testwerk ' + number, 'trade': 'Bau', 'orderId': order, 'siteId': site,
                        'responsibleId': owner, 'start': '2031-02-01', 'end': '2031-02-28', 'done': False})
        package = next(p['id'] for p in state['packages'] if p['siteId'] == site)
        change(task={'kind': 'task', 'title': 'Montage', 'phaseId': state['schedule']['phases'][0]['id'],
                     'packageId': package, 'responsibleId': responsible, 'earliest': '2031-02-01',
                     'days': 1, 'predecessors': [], 'steps': [], 'done': False})
        task_id = next(t['task']['id'] for t in state['schedule']['items'] if t['task']['packageId'] == package)
        return {'taskId': task_id, 'packageId': package, 'orderId': order, 'siteId': site}

    own, other = task('OWN', user), task('FOREIGN', foreign)
    slot = '2031-02-03'
    one = shop.reserve(shop.work(person), shop.window(slot, '08:00'))
    two = shop.reserve(shop.work(outsider), shop.window(slot, '09:00'))
    mobile = shop.workshop + '/mobile-orders'

    def send(row, employee, refs, account, *, revision=0, expected=200):
        url = mobile + '/appointments/' + row['id'] + '/employees/' + employee['id']
        grant = {'requestId': str(uuid4()), 'revision': revision, 'branchId': shop.branch, 'withdraw': False,
                 'link': refs | {'allocationRevision': row['revision'], 'teamId': None, 'userId': account,
                                 'customerId': customer, 'projectId': project, 'projectRevision': state['revision']}}
        result = call(None, url, access=dispatch, method='POST', body=grant, expected=expected)
        if expected == 200:
            require(result == {'revision': revision + 1, 'withdrawn': False},
                    'Actual same-company and same-branch explicit assignment')
        else:
            require(expected == 409, 'Stale booking revision cannot be relinked')
        return url

    def verify_moved_visit():
        # A disposable third booking exercises the real revision transition before
        # the two equal-looking assignments for the MainApp walkthrough exist.
        row = shop.reserve(shop.work(person), shop.window(slot, '12:00'))
        target = send(row, person, own, user)
        current, = call(None, mobile, access=access)['items']
        prefix = mobile + '/' + current['assignmentId']
        old = prefix + '/labels-v2'
        v1 = call(None, prefix + '/labels-v1', access=access)
        require(set(current) == {'assignmentId', 'assignmentRevision', 'orderNumber'} and
                set(v1) == {'schemaVersion', 'projectRevision', 'assignment', 'customer', 'site'} and
                call(None, old, access=access) == v1 | {'schemaVersion': 2, 'visitStart': '2031-02-03T12:00:00+01:00'},
                'Only the explicitly selected HTTPS v2 visit adds its exact planned Berlin start')

        invalid = (old + '?', old + '?after=' + current['assignmentId'], old + '/', prefix + '/LABELS-v2',
                   mobile + '/' + UUID(current['assignmentId']).hex + '/labels-v2')
        require(all(call(None, path, access=access, expected=404) is None for path in invalid) and
                call(None, old, access=access, body={}, expected=404) is None and
                call(None, old, access=access, method='HEAD', expected=None) == 405 and
                call(None, old, access=dispatch, expected=403) is None and
                call(None, old, access=outsider_access, expected=404) is None and
                call(None, old, expected=401) is None,
                'Exact HTTPS target, no body or query, own personal session only')

        def rights(granted):
            permissions = call('a', shop.permissions)
            member, = (m for m in permissions['members'] if m['userId'] == user)
            call('a', shop.permissions + '/members/' + user, method='PUT', body={
                'membershipId': member['membershipId'], 'revision': permissions['revision'],
                'roleIds': [], 'allow': list(granted), 'deny': []})

        for right in READ:
            rights(r for r in READ if r != right)
            require(call(None, old, access=access, expected=403) is None,
                    'Each individual missing personal, CRM or project right denies the visit')
        rights(READ)
        moved = shop.move(row, slot, '13:00')
        require(call(None, old, access=access, expected=404) is None and
                call(None, mobile, access=access) == {'items': [], 'next': None},
                'A moved booking hides the old visit until explicit reassignment')
        send(row, person, own, user, revision=1, expected=409)
        send(moved, person, own, user, revision=1)
        new, = call(None, mobile, access=access)['items']
        new_path = mobile + '/' + new['assignmentId'] + '/labels-v2'
        visit = call(None, new_path, access=access)
        require(new_path != old and new['assignmentRevision'] == 2 and
                visit['assignment']['allocationRevision'] == moved['revision'] and
                visit['assignment']['assignmentId'] == new['assignmentId'] and
                visit['visitStart'] == '2031-02-03T13:00:00+01:00' and
                call(None, old, access=access, expected=404) is None,
                'Only the explicitly linked new booking revision shows the changed visit')
        shop.revise(moved, status='cancelled')
        require(call(None, new_path, access=access, expected=404) is None and
                call(None, target, access=dispatch, method='POST', body={
                    'requestId': str(uuid4()), 'revision': 2, 'branchId': shop.branch, 'withdraw': True
                }) == {'revision': 3, 'withdrawn': True}, 'Cancelled visit stays unavailable')

    if walkthrough:
        verify_moved_visit()
    own_url = send(one, person, own, user)
    send(two, outsider, other, foreign)
    visit_url = None
    withdrawn_row = None
    if walkthrough:
        first, = call(None, mobile, access=access)['items']
        visit = shop.reserve(shop.work(person), shop.window(slot, '10:00'))
        visit_url = send(visit, person, own, user)
    own_rows = call(None, mobile, access=access)['items']
    other_rows = call(None, mobile, access=outsider_access)['items']
    expected_count = 2 if walkthrough else 1
    require([(r['orderNumber'], r['assignmentRevision']) for r in own_rows] == [('A-LIVE-OWN', 1)] * expected_count and
            len({r['assignmentId'] for r in own_rows}) == expected_count and
            [r['orderNumber'] for r in other_rows] == ['A-LIVE-FOREIGN'], 'Separate actual personal scopes')
    if walkthrough:
        # Fixture-only ground truth. The list has no visit time to sort by.
        withdrawn_row, = (i for i, row in enumerate(own_rows, 1) if row['assignmentId'] != first['assignmentId'])
    factor = call(None, '/totp/start', collection='factors', access=outsider_access, method='POST',
                  body={'password': mfa_password})
    if int(time.time()) % 30 >= 28:
        time.sleep(2.1)
    code = totp(factor['key'], int(time.time()) // 30 - 1)
    recovery = call(None, '/totp/enable', collection='factors', access=outsider_access, method='POST',
                    body={'state': factor['state'], 'code': code})['code']
    protected.extend((factor['key'], factor['state'], recovery))
    require(call(None, collection='factors', access=outsider_access)['totpEnabled'],
            'Real synthetic account TOTP enrollment with valid prior-step proof')
    return (dict(handle=handle, password=password, tenant=shop.root[1:], company=shop.company,
                 withdrawnRow=withdrawn_row, foreignAssignment=other_rows[0]['assignmentId'],
                 mfaHandle=mfa_handle, mfaPassword=mfa_password),
            user, own_url, dispatch, shop.branch, protected, factor['key'], visit_url)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--pg-bin', type=Path, required=True)
    parser.add_argument('--pg-share', type=Path, required=True)
    parser.add_argument('--pg-lib', type=Path)
    parser.add_argument('--cleanup-only', action='store_true', help='Exercise normal and timed-out private PostgreSQL startup only')
    parser.add_argument('--walkthrough', action='store_true', help='First open two equal-looking visits through MainApp')
    parser.add_argument('--first-use', action='store_true', help='Synthetic isolated first registration, no usable queue')
    args = parser.parse_args()
    if sum((args.cleanup_only, args.walkthrough, args.first_use)) > 1:
        parser.error('Choose one of cleanup, visit walkthrough or first use')
    pg = args.pg_bin.resolve()
    dotnet, flutter = shutil.which('dotnet'), shutil.which('flutter')
    if not args.cleanup_only and (not dotnet or not flutter):
        raise RuntimeError('Built host/migrator and pinned Flutter developer tooling required')
    host = ROOT / 'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
    migrator = ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
    if not args.cleanup_only and (not host.is_file() or not migrator.is_file()):
        raise RuntimeError('Build the Host and Migrator in Release first')
    with tempfile.TemporaryDirectory(prefix='craftos-mobile-https-') as name:
        work = Path(name)
        state = work / 'state'; state.mkdir(mode=0o700)
        admin = secrets.token_hex(32)
        pwd = work / 'postgres.pwd'; write_private(pwd, admin + '\n')
        pgport, provisionport, hostport = free_port(), free_port(), free_port()
        require(len({pgport, provisionport, hostport}) == 3, 'Distinct disposable loopback ports')
        pgenv = {k: os.environ[k] for k in ('PATH', 'HOME', 'LC_ALL') if k in os.environ}
        pgenv['PGCONNECT_TIMEOUT'] = '5'
        if args.pg_lib:
            pgenv['LD_LIBRARY_PATH'] = str(args.pg_lib.resolve())
        run([pg/'initdb', '-U', 'postgres', '-D', work/'data', '-L', args.pg_share.resolve(),
             '--no-locale', '-E', 'UTF8', '--auth-local=reject', '--auth-host=scram-sha-256', '--pwfile='+str(pwd)], env=pgenv)
        if args.cleanup_only:
            with postgres_cluster(pg, work/'data', pgport, work/'postgres.log', pgenv, admin):
                require(True, 'Private PostgreSQL reached authenticated readiness')
            try:
                with postgres_cluster(pg, work/'data', pgport, work/'postgres-timeout.log', pgenv, admin,
                                      startup_timeout=0):
                    raise RuntimeError('Expected startup deadline')
            except TimeoutError:
                require(True, 'Readiness timeout before startup still stops the owned PostgreSQL process')
            return
        with postgres_cluster(pg, work/'data', pgport, work/'postgres.log', pgenv, admin):
            def sql(statement, db='craftos'):
                return run([pg/'psql', '-h', '127.0.0.1', '-p', str(pgport), '-U', 'postgres', '-d', db,
                            '-X', '-q', '-w', '-v', 'ON_ERROR_STOP=1', '-At', '-f', '-'],
                           env=pgenv | {'PGPASSWORD': admin}, data=statement).stdout.strip()
            sql('CREATE DATABASE craftos', 'postgres')
            sql('BEGIN;\n' + provision_sql(state, pgport) + '\nCOMMIT;')
            issue(state/'accounts')
            env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if k in os.environ}
            env['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
            run([dotnet, migrator], env=env | {'CRAFTOS_DB_MIGRATION_FILE': str(state/'host-migration.conn')})
            sql('BEGIN;\n' + provision_sql(state, pgport) + '\nCOMMIT;')
            require(True, 'Repository bootstrap and actual full migrations on private database')
            # Public synthetic CA and locally generated leaf, trusted only in this test.
            ca, ca_key = work/'ca.pem', work/'ca.key'
            leaf, leaf_key, csr = work/'leaf.pem', work/'leaf.key', work/'leaf.csr'
            run(['openssl','req','-x509','-newkey','rsa:2048','-nodes','-days','1','-subj','/CN=CraftOS Synthetic QA CA',
                 '-addext','basicConstraints=critical,CA:TRUE','-keyout',ca_key,'-out',ca])
            run(['openssl','req','-newkey','rsa:2048','-nodes','-subj','/CN=localhost','-keyout',leaf_key,'-out',csr])
            ext = work/'leaf.ext'; ext.write_text('subjectAltName=IP:127.0.0.1\nbasicConstraints=critical,CA:FALSE\nextendedKeyUsage=serverAuth\n')
            run(['openssl','x509','-req','-in',csr,'-CA',ca,'-CAkey',ca_key,'-CAcreateserial','-days','1','-extfile',ext,'-out',leaf])
            tls = ssl.create_default_context(cafile=str(ca))
            tenancy_smoke.build_opener = lambda *_: build_opener(ProxyHandler({}), HTTPSHandler(context=tls))
            opener = build_opener(ProxyHandler({}), HTTPSHandler(context=tls))

            @contextlib.contextmanager
            def server(port, setup=False):
                origin = f'https://127.0.0.1:{port}'; logfile = work/('setup.log' if setup else 'host.log')
                settings = env | {'CRAFTOS_DB_RUNTIME_FILE': str(state/'host-runtime.conn'),
                    'DOTNET_ENVIRONMENT': 'Development' if setup else 'Production',
                    'ASPNETCORE_ENVIRONMENT': 'Development' if setup else 'Production',
                    'ASPNETCORE_Kestrel__Certificates__Default__Path': str(leaf),
                    'ASPNETCORE_Kestrel__Certificates__Default__KeyPath': str(leaf_key)}
                if setup:
                    settings['CRAFTOS_DEV_ACCOUNTS'] = str(state/'accounts/accounts.json')
                with logfile.open('w') as output:
                    proc = subprocess.Popen([dotnet,str(host),'--urls',origin], cwd=work, env=settings,
                                            stdout=output, stderr=subprocess.STDOUT, start_new_session=True)
                    try:
                        end = time.monotonic()+30
                        while time.monotonic() < end and proc.poll() is None:
                            try:
                                with opener.open(origin+'/health/ready',timeout=3) as response:
                                    if response.read()==b'Healthy': break
                            except OSError: pass
                            time.sleep(.15)
                        else: raise RuntimeError('Actual local Kestrel TLS readiness failed')
                        yield origin
                    finally:
                        if proc.poll() is None:
                            os.killpg(proc.pid, signal.SIGTERM)
                            try: proc.wait(8)
                            except subprocess.TimeoutExpired:
                                os.killpg(proc.pid, signal.SIGKILL); proc.wait()

            with server(provisionport, setup=True) as base:
                data, user, withdraw_url, dispatch, branch, protected, mfa_key, visit_url = seed(
                    base, state/'accounts', walkthrough=args.walkthrough)
            with server(hostport) as base:
                require(True, 'Actual Production-mode Kestrel TLS host, no development-account configuration')
                client = tenancy_smoke.client(base, state/'accounts')
                require(client('a', expected=None) == 401, 'Local development token denied by production-mode host')
                data |= dict(origin=base, ca=str(ca))
                config = work/'mobile.json'; write_private(config, json.dumps(data))
                # Flutter reads only the explicit private fixture path, not credentials through argv/environment.
                flutterenv = {k: os.environ[k] for k in ('PATH','HOME','PUB_CACHE','CI','BOT','FLUTTER_SUPPRESS_ANALYTICS') if k in os.environ}
                flutterenv['CRAFTOS_LIVE_MOBILE_FILE'] = str(config)
                if args.walkthrough:
                    flutterenv['CRAFTOS_LIVE_VISITS'] = '1'
                if args.first_use:
                    flutterenv['CRAFTOS_LIVE_FIRST_USE'] = '1'
                    require(sql('SELECT count(*) FROM identity.offline_revision;') == '0',
                            'No existing registrations before the synthetic first-use test')
                if args.walkthrough or args.first_use:
                    own_logins = (f"SELECT id FROM identity.access_grant WHERE user_id='{UUID(user)}' "
                                  "AND tenant_id IS NULL AND revoked_at IS NULL;")
                    previous = set(sql(own_logins).splitlines())
                with (work/'flutter.log').open('w') as output:
                    process = subprocess.Popen([flutter,'--suppress-analytics','test','--no-pub','--reporter','expanded',
                        'test/personal_session_live_test.dart'], cwd=ROOT/'apps/mobile', env=flutterenv,
                        stdout=output, stderr=subprocess.STDOUT, start_new_session=True)
                    try:
                        end = time.monotonic()+120; pending = {'withdraw','logout','expire','mfa',
                                                             'labels-own','labels-withdrawn','labels-mfa'}
                        if args.walkthrough:
                            pending.update({'visits-reviewed', 'directory-read', 'visits-logout'})
                        if args.first_use:
                            pending.update({'first-use-sealed', 'first-use-logout'})
                        while process.poll() is None and time.monotonic()<end:
                            for name in sorted(pending):
                                request = work/(name+'.request')
                                if not request.exists(): continue
                                if name == 'first-use-sealed':
                                    active = set(sql(own_logins).splitlines())
                                    if ('first-use-logout' not in pending or len(active - previous) != 1 or
                                            not previous <= active):
                                        raise RuntimeError('Unexpected registration session')
                                    issuer, = active - previous
                                    row = sql(f"""SELECT concat_ws('/', session_id, device_id, request_id,
                                        lower(key_digest), (extract(epoch from recorded_at)*1000000)::bigint,
                                        (extract(epoch from expires_at)*1000000)::bigint)
                                        FROM identity.offline_revision
                                        WHERE tenant_id='{UUID(data['tenant'])}' AND company_id='{UUID(data['company'])}'
                                          AND user_id='{UUID(user)}' AND session_id='{UUID(issuer)}'
                                          AND revision=1 AND recorded_at <= now() AND expires_at > now();""")
                                    require(bool(row) and request.read_bytes() == sha256(row.encode('ascii')).hexdigest().encode('ascii')
                                            and sql('SELECT count(*) FROM identity.offline_revision;') == '1',
                                            'One exact personal revision-one record matches the sealed client evidence')
                                elif name == 'first-use-logout':
                                    require(not request.read_bytes() and 'first-use-sealed' not in pending
                                            and set(sql(own_logins).splitlines()) == previous and
                                            sql("""SELECT (SELECT count(*) FROM identity.offline_revision) = 1
                                                AND NOT EXISTS (SELECT FROM time_tracking.mobile_attendance_receipt)
                                                AND NOT EXISTS (SELECT FROM time_tracking.mobile_attendance_conflict_claim);""") == 't',
                                            'Original personal session ended with no second issuance or attendance operation')
                                elif 'first-use-logout' in pending:
                                    raise RuntimeError('Expected the sealed first-use test first')
                                elif name == 'visits-reviewed':
                                    active = set(sql(own_logins).splitlines())
                                    if (request.read_bytes() or 'visits-logout' not in pending or
                                            len(active - previous) != 1 or not previous <= active):
                                        raise RuntimeError('Unexpected visit session')
                                    result = client(None, visit_url, access=dispatch, method='POST', body={
                                        'requestId': str(uuid4()), 'revision': 1, 'branchId': branch, 'withdraw': True})
                                    require(result == {'revision': 2, 'withdrawn': True},
                                            'MainApp checked both exact Berlin starts before a single withdrawal')
                                elif name == 'directory-read':
                                    # This fresh fixture has no device grants or attendance entries.
                                    # The ordinary personal order scope suffices for the existing read.
                                    require(not request.read_bytes() and 'visits-reviewed' not in pending
                                            and 'visits-logout' in pending and set(sql(own_logins).splitlines()) == active
                                            and sql("""SELECT NOT EXISTS (SELECT FROM identity.offline_revision)
                                                AND NOT EXISTS (SELECT FROM time_tracking.mobile_attendance_receipt)
                                                AND NOT EXISTS (SELECT FROM time_tracking.mobile_attendance_conflict_claim);""") == 't',
                                            'MainApp read its empty device directory without issuance or attendance receipts')
                                elif name == 'visits-logout':
                                    wait = time.monotonic() + 5
                                    while time.monotonic() < wait and set(sql(own_logins).splitlines()) != previous:
                                        time.sleep(.05)
                                    require(not request.read_bytes() and 'directory-read' not in pending
                                            and set(sql(own_logins).splitlines()) == previous,
                                            'MainApp refreshed the surviving visit and logged out')
                                elif 'visits-logout' in pending:
                                    raise RuntimeError('Expected the interactive visit test first')
                                elif name in ('labels-own', 'labels-withdrawn', 'labels-mfa'):
                                    # Fixed, empty proof markers only. Original
                                    # live fixture actions and trust are unchanged.
                                    correct_order = (name == 'labels-own' and 'withdraw' in pending or
                                        name == 'labels-withdrawn' and 'withdraw' not in pending and 'logout' in pending or
                                        name == 'labels-mfa' and 'mfa' not in pending and 'logout' not in pending
                                        and 'expire' not in pending)
                                    require(correct_order and request.read_bytes() == b'', {
                                        'labels-own': 'Actual scoped TLS labels and visit start with foreign denial verified',
                                        'labels-withdrawn': 'Actual withdrawn assignment labels and visit denial verified',
                                        'labels-mfa': 'Actual second personal TLS assignment labels and visit start verified',
                                    }[name])
                                elif name=='withdraw':
                                    result = client(None, withdraw_url, access=dispatch, method='POST', body={
                                        'requestId': str(uuid4()), 'revision':1,'branchId':branch,'withdraw':True})
                                    require(result=={'revision':2,'withdrawn':True},'Actual server-side assignment withdrawal')
                                elif name=='mfa':
                                    write_private(work/'mfa.code', totp(mfa_key, int(time.time()) // 30))
                                else:
                                    raw = request.read_text().strip()
                                    if not raw: continue
                                    session = str(UUID(raw))
                                    scope = f"id='{session}' AND user_id='{UUID(user)}' AND tenant_id IS NULL"
                                    if name=='logout':
                                        require(sql(f'SELECT count(*) FROM identity.access_grant WHERE {scope} AND revoked_at IS NOT NULL;')=='1',
                                                'Actual server-side personal logout revocation')
                                    else:
                                        require(sql(f"UPDATE identity.access_grant SET issued_at=now()-interval '2 minutes', expires_at=now()-interval '1 minute' WHERE {scope} AND revoked_at IS NULL RETURNING 1;")=='1',
                                                'Simulated server expiry of exactly one disposable real session')
                                (work/(name+'.done')).touch(); pending.remove(name)
                            time.sleep(.03)
                        if process.poll() is None: raise RuntimeError('Flutter QA timed out')
                        if process.returncode or pending:
                            # Only the test framework's coarse status and fixed labels, not response bodies.
                            print('Flutter QA exit:', process.returncode, 'remaining steps:', ','.join(sorted(pending)), flush=True)
                        require(process.returncode==0 and not pending, 'Actual Flutter→Kestrel personal HTTPS, scope, TOTP, withdrawal, logout and simulated server expiry')
                    finally:
                        if process.poll() is None:
                            os.killpg(process.pid, signal.SIGTERM)
                            try: process.wait(8)
                            except subprocess.TimeoutExpired:
                                os.killpg(process.pid, signal.SIGKILL); process.wait()
                logs = '\n'.join((work/f).read_text() for f in ('setup.log','host.log','flutter.log'))
                protected += [admin] + [(state/f).read_text().split('Password=')[1].strip() for f in ('host-runtime.conn','host-migration.conn')] + [(state/'accounts'/a).read_text().strip() for a in ('a','b')]
                require(not any(value in logs for value in protected) and not re.search(r'(?:ss_|ac_)[0-9a-f]{64}', logs),
                        'No known synthetic account passwords, access or activation values in test/server logs')


if __name__ == '__main__':
    main()
