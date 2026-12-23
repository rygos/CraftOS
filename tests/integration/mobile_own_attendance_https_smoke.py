#!/usr/bin/env python3
"""Opt-in developer QA: actual Flutter canonical delivery against Kestrel TLS.

Uses the existing private PostgreSQL harness and regular personal activation.
Only the test holds a temporary synthetic software signing key and uses its
own live session; no product signing or credential fallback is installed.
"""
import argparse
import contextlib
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import signal
import ssl
import subprocess
import tempfile
import time
from urllib.request import build_opener, HTTPSHandler, ProxyHandler
from uuid import UUID, uuid4

import tenancy_smoke
from mobile_personal_https_smoke import (ROOT, free_port, issue, postgres_cluster,
                                       provision_sql, require, run, write_private)
from offline_access_smoke import READ
from staffing_fixture import Staffing


def seed(base, accounts):
    shop = Staffing(base, accounts, 'Synthetische mobile Anwesenheit')
    call = shop.call
    handle = 'attendance.' + uuid4().hex[:12]
    user = call('a', collection='users', method='POST', expected=201,
                body={'handle': handle, 'displayName': 'Synthetische Montage'})['id']
    code = call('a', '/' + user + '/activation', collection='users', method='POST')['code']
    password = secrets.token_urlsafe(28)
    activated = call(None, '/activate', collection='auth', method='POST', body={
        'code': code, 'password': password, 'device': 'Synthetische Einrichtung'})['access']
    rev = call('a', shop.root)['revision']
    call('a', shop.root + '/members/' + user + f'?revision={rev}', method='PUT')
    call('a', shop.organization + '/members/' + user, method='PUT',
         body={'revision': call('a', shop.organization)['revision']})
    shop.peer = user
    shop.member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == user)
    shop.allow(*READ, 'timetracking.self.read', 'timetracking.self.write')
    shop.add('LIVE-359', 'Synthetische Monteurin', 'Montage', changeAccount=True, membershipId=shop.member)
    return (dict(handle=handle, password=password, tenant=shop.root[1:], company=shop.company,
                 user=user, membership=shop.member), [code, password, activated])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--pg-bin', type=Path, required=True)
    parser.add_argument('--pg-share', type=Path, required=True)
    parser.add_argument('--pg-lib', type=Path)
    args = parser.parse_args()
    pg = args.pg_bin.resolve()
    dotnet, flutter = shutil.which('dotnet'), shutil.which('flutter')
    host = ROOT / 'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
    migrator = ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
    if not dotnet or not flutter or not host.is_file() or not migrator.is_file():
        raise RuntimeError('Built Host/Migrator and pinned Flutter developer tooling required')
    with tempfile.TemporaryDirectory(prefix='craftos-attendance-https-') as name:
        work = Path(name); state = work/'state'; state.mkdir(mode=0o700)
        admin = secrets.token_hex(32)
        pwd = work/'postgres.pwd'; write_private(pwd, admin+'\n')
        pgport, setupport, hostport = free_port(), free_port(), free_port()
        require(len({pgport, setupport, hostport}) == 3, 'Distinct disposable loopback ports')
        pgenv = {k: os.environ[k] for k in ('PATH','HOME','LC_ALL') if k in os.environ}
        pgenv['PGCONNECT_TIMEOUT'] = '5'
        if args.pg_lib: pgenv['LD_LIBRARY_PATH'] = str(args.pg_lib.resolve())
        run([pg/'initdb','-U','postgres','-D',work/'data','-L',args.pg_share.resolve(),'--no-locale','-E','UTF8',
             '--auth-local=reject','--auth-host=scram-sha-256','--pwfile='+str(pwd)],env=pgenv)
        with postgres_cluster(pg,work/'data',pgport,work/'postgres.log',pgenv,admin):
            def sql(statement, db='craftos'):
                return run([pg/'psql','-h','127.0.0.1','-p',str(pgport),'-U','postgres','-d',db,'-X','-q','-w',
                            '-v','ON_ERROR_STOP=1','-At','-f','-'],env=pgenv|{'PGPASSWORD':admin},data=statement).stdout.strip()
            sql('CREATE DATABASE craftos', 'postgres')
            sql('BEGIN;\n'+provision_sql(state,pgport)+'\nCOMMIT;')
            issue(state/'accounts')
            env = {k: os.environ[k] for k in ('PATH','HOME','DOTNET_ROOT','DOTNET_CLI_HOME') if k in os.environ}
            env['DOTNET_CLI_TELEMETRY_OPTOUT']='1'
            run([dotnet,migrator],env=env|{'CRAFTOS_DB_MIGRATION_FILE':str(state/'host-migration.conn')})
            sql('BEGIN;\n'+provision_sql(state,pgport)+'\nCOMMIT;')
            require(True,'Actual full repository bootstrap and Host migration on disposable PostgreSQL')
            ca, ca_key = work/'ca.pem',work/'ca.key'
            leaf, leaf_key, csr = work/'leaf.pem',work/'leaf.key',work/'leaf.csr'
            run(['openssl','req','-x509','-newkey','rsa:2048','-nodes','-days','1','-subj','/CN=CraftOS Synthetic Attendance QA CA',
                 '-addext','basicConstraints=critical,CA:TRUE','-keyout',ca_key,'-out',ca])
            run(['openssl','req','-newkey','rsa:2048','-nodes','-subj','/CN=localhost','-keyout',leaf_key,'-out',csr])
            ext = work/'leaf.ext'; ext.write_text('subjectAltName=IP:127.0.0.1\nbasicConstraints=critical,CA:FALSE\nextendedKeyUsage=serverAuth\n')
            run(['openssl','x509','-req','-in',csr,'-CA',ca,'-CAkey',ca_key,'-CAcreateserial','-days','1','-extfile',ext,'-out',leaf])
            tls=ssl.create_default_context(cafile=str(ca))
            tenancy_smoke.build_opener=lambda *_:build_opener(ProxyHandler({}),HTTPSHandler(context=tls))
            opener=build_opener(ProxyHandler({}),HTTPSHandler(context=tls))

            @contextlib.contextmanager
            def server(port, setup=False):
                origin=f'https://127.0.0.1:{port}'; logfile=work/('setup.log' if setup else 'host.log')
                settings=env|{'CRAFTOS_DB_RUNTIME_FILE':str(state/'host-runtime.conn'),
                     'DOTNET_ENVIRONMENT':'Development' if setup else 'Production',
                     'ASPNETCORE_ENVIRONMENT':'Development' if setup else 'Production',
                     'ASPNETCORE_Kestrel__Certificates__Default__Path':str(leaf),
                     'ASPNETCORE_Kestrel__Certificates__Default__KeyPath':str(leaf_key)}
                if setup: settings['CRAFTOS_DEV_ACCOUNTS']=str(state/'accounts/accounts.json')
                with logfile.open('w') as output:
                    proc=subprocess.Popen([dotnet,str(host),'--urls',origin],cwd=work,env=settings,
                                          stdout=output,stderr=subprocess.STDOUT,start_new_session=True)
                    try:
                        end=time.monotonic()+30
                        while time.monotonic()<end and proc.poll() is None:
                            try:
                                with opener.open(origin+'/health/ready',timeout=3) as response:
                                    if response.read()==b'Healthy':break
                            except OSError:pass
                            time.sleep(.15)
                        else: raise RuntimeError('Actual local Kestrel TLS readiness failed')
                        yield origin
                    finally:
                        if proc.poll() is None:
                            os.killpg(proc.pid,signal.SIGTERM)
                            try:proc.wait(8)
                            except subprocess.TimeoutExpired:os.killpg(proc.pid,signal.SIGKILL);proc.wait()

            with server(setupport,setup=True) as base:
                data, protected = seed(base,state/'accounts')
            with server(hostport) as base:
                require(True,'Actual Production-mode Kestrel HTTPS without development-account configuration')
                client=tenancy_smoke.client(base,state/'accounts')
                require(client('a',expected=None)==401,'Old synthetic development token rejected')
                data|=dict(origin=base,ca=str(ca))
                config=work/'attendance.json';write_private(config,json.dumps(data))
                flutterenv={k:os.environ[k] for k in ('PATH','HOME','PUB_CACHE','CI','BOT','FLUTTER_SUPPRESS_ANALYTICS') if k in os.environ}
                flutterenv['CRAFTOS_LIVE_ATTENDANCE_FILE']=str(config)
                with (work/'flutter.log').open('w') as output:
                    process=subprocess.Popen([flutter,'--suppress-analytics','test','--no-pub','--reporter','expanded',
                        'test/own_attendance_live_test.dart'],cwd=ROOT/'apps/mobile',env=flutterenv,
                        stdout=output,stderr=subprocess.STDOUT,start_new_session=True)
                    try:
                        result=process.wait(120)
                        if result:
                            # Only coarse test failure metadata, never raw request/response data.
                            for line in (work/'flutter.log').read_text().splitlines():
                                if any(mark in line for mark in ('Expected:', 'Actual:', 'FormatException','test/own_attendance_live_test.dart:','actual Kestrel TLS')):
                                    line=re.sub(r'(?:ss_|ac_)[0-9a-f]{64}','[redacted]',line)
                                    for value in protected:line=line.replace(value,'[redacted]')
                                    print(line[:180],flush=True)
                        require(result==0,'Actual Flutter canonical signatures, applied/replay/conflict/409 and sole personal grant authority/replay/renewal/401 against Kestrel HTTPS')
                    finally:
                        if process.poll() is None:
                            os.killpg(process.pid,signal.SIGTERM)
                            try:process.wait(8)
                            except subprocess.TimeoutExpired:os.killpg(process.pid,signal.SIGKILL);process.wait()
                bound=f"tenant_id='{UUID(data['tenant'])}' AND company_id='{UUID(data['company'])}'"
                require(sql(f'SELECT count(*), count(timesheet_id), count(*) FILTER (WHERE timesheet_id IS NULL) FROM time_tracking.mobile_attendance_receipt WHERE {bound};')=='2|1|1' and
                        sql(f'SELECT count(*) FROM time_tracking.mobile_attendance_conflict_claim WHERE {bound};')=='1',
                        'Actual database retains exactly one applied and one terminal conflict receipt, no duplicate or denied write')
                own = bound + f" AND user_id='{UUID(data['user'])}' AND membership_id='{UUID(data['membership'])}'"
                require(sql(f"SELECT count(*), count(DISTINCT device_id), count(*) FILTER (WHERE expires_at IS NULL), count(DISTINCT session_id) FROM identity.offline_revision WHERE {own};")=='4|2|1|3',
                        'Actual two device histories: exact replay adds no revision; renewed device has two issuing personal sessions')
                # The second device is the only one with two non-revoked grant
                # entries. Its original personal login was retired locally,
                # while the current login was actually revoked by the test.
                require(sql(f"""SELECT count(*) FILTER (WHERE r.revision=1 AND g.revoked_at IS NULL),
                    count(*) FILTER (WHERE r.revision=2 AND g.revoked_at IS NOT NULL)
                    FROM identity.offline_revision r JOIN identity.access_grant g ON g.id=r.session_id
                    WHERE r.device_id IN (SELECT device_id FROM identity.offline_revision WHERE {own}
                        GROUP BY device_id HAVING count(*)=2 AND bool_and(expires_at IS NOT NULL))
                    AND r.user_id='{UUID(data['user'])}' AND r.tenant_id='{UUID(data['tenant'])}'
                    AND r.company_id='{UUID(data['company'])}' AND r.membership_id='{UUID(data['membership'])}';""")=='1|1',
                        'Actual original issuing login not silently revoked; current exact personal session is revoked')
                logs='\n'.join((work/f).read_text() for f in ('setup.log','host.log','flutter.log'))
                protected += [admin]+[(state/f).read_text().split('Password=')[1].strip() for f in ('host-runtime.conn','host-migration.conn')]+[(state/'accounts'/a).read_text().strip() for a in ('a','b')]
                require(not any(value in logs for value in protected) and not re.search(r'(?:ss_|ac_)[0-9a-f]{64}',logs),
                        'No known synthetic password, access or activation values in test/server logs')


if __name__=='__main__':
    main()
