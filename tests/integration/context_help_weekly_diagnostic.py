#!/usr/bin/env python3
"""Disposable standard public runner, exact product, no secret/log/artifact output."""
from datetime import datetime
import json
import os
from pathlib import Path
import re
import secrets
import signal
import subprocess
import sys
import tempfile
import time
from uuid import uuid4
from zoneinfo import ZoneInfo

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT/'tools'), str(ROOT/'tests/integration')]
from bootstrap_host_db import provision_sql
from dev_accounts import issue
from host_smoke import browser_process, free_ports, get
from test_lab import seed_corrections, seed_period, seed_week
from staffing_fixture import Staffing
from lab_warning_review import seed_warning_review
from tenancy_smoke import client

def require(condition, label):
    if not condition: raise RuntimeError(label)
    print('ok - '+label, flush=True)

def run(command, *, data=None, env=None, cwd=None, check=True, timeout=180):
    result = subprocess.run([str(x) for x in command], input=data, text=True, capture_output=True,
                            env=env, cwd=cwd, timeout=timeout)
    if check and result.returncode != 0:
        raise RuntimeError(f'{Path(str(command[0])).name} failed ({result.returncode})')
    return result

def ready(process, path):
    end=time.monotonic()+35
    while time.monotonic()<end and process.poll() is None:
        try:
            if get(path)[0]==200: return
        except OSError: pass
        time.sleep(.3)
    raise RuntimeError('Private process not ready')

def seed_browser_models(base, accounts):
    # The precise fixture state used by work_models_smoke.py for the browser:
    # same personnel, own mixed intervals, no model assignment on January 18.
    shop = Staffing(base, accounts, 'Zeitplanung · Wochenmodell', company_name='Testwerk')
    shop.crew()
    shop.allow('timetracking.self.read','timetracking.self.evaluate','timetracking.self.write')
    def at(clock): return '2027-01-18T'+clock+':00Z'
    shop.post(shop.root+'/time-tracking/companies/'+shop.company+'/me/timesheets',
        {'requestId':str(uuid4()), 'start':at('08:00'), 'end':at('11:00'),
         'intervals':[{'kind':kind,'start':at(a),'end':at(b)} for kind,a,b in (
                       ('Travel','08:05','08:35'),('Break','08:35','08:50'),('Work','09:00','10:30'))]},201,'b')
    shop.allow('timetracking.self.read','timetracking.self.evaluate')

def instruments(path):
    source=path.read_text()
    anchor="  const version = hr.getByRole('combobox', { name: 'Modellversion', exact: true });"
    if source.count(anchor)!=1: raise RuntimeError('Pinned selector anchor changed')
    probe="""  const oldPartial = hr.getByLabel('Modellversion');
  await expect(oldPartial).toHaveCount(2);
  let strict = false;
  try { await oldPartial.selectOption({ label: 'Montagsmodell · Version 2' }); }
  catch (error) { strict = /strict mode violation/i.test(String(error)); }
  if (!strict) throw new Error('Expected old locator strict failure');
  console.log('qa old partial count=2 strict violation, select not mutated');
"""
    path.write_text(source.replace(anchor,probe+anchor,1))

def main():
    image=re.search(r'image: (docker\.io/library/postgres@sha256:[0-9a-f]{64})',
                    (ROOT/'infrastructure/docker/compose.dev.yaml').read_text()).group(1)
    name='craftos-week-help-qa-'+uuid4().hex[:12]
    with tempfile.TemporaryDirectory(prefix='craftos-week-help-qa-') as name_dir:
        work=Path(name_dir); state=work/'state'; state.mkdir(mode=0o700)
        pwd=work/'postgres.pwd'
        with os.fdopen(os.open(pwd,os.O_CREAT|os.O_EXCL|os.O_WRONLY,0o600),'w') as stream:
            stream.write(secrets.token_hex(32)+'\n')
        try:
            run(['docker','run','--rm','-d','--name',name,'--label','craftos.qa=weekly-help',
                 '--security-opt','no-new-privileges:true','-p','127.0.0.1::5432',
                 '--mount',f'type=bind,src={pwd},dst=/run/craftos-postgres-password,readonly',
                 '-e','POSTGRES_DB=craftos','-e','POSTGRES_USER=postgres',
                 '-e','POSTGRES_PASSWORD_FILE=/run/craftos-postgres-password',
                 '-e','POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 --auth-local=peer',image],timeout=300)
            port=run(['docker','port',name,'5432/tcp']).stdout.strip()
            require(re.fullmatch(r'127\.0\.0\.1:[0-9]{1,5}',port),'Private loopback PostgreSQL')
            pgport=int(port.rsplit(':',1)[1]); hostport,webport=free_ports(2)
            require(len({pgport,hostport,webport})==3,'Distinct disposable ports')
            def sql(statement, check=True):
                return run(['docker','exec','-i','--user','postgres',name,'psql','-X','-q','-w','-U','postgres','-d','craftos','-v','ON_ERROR_STOP=1','-At','-f','-'],data=statement,check=check,timeout=30)
            end=time.monotonic()+60
            while time.monotonic()<end:
                probe=sql('SELECT 1;',check=False)
                if probe.returncode==0 and probe.stdout.strip()=='1':break
                time.sleep(.3)
            else: raise RuntimeError('Private PostgreSQL not ready')
            sql('BEGIN;\n'+provision_sql(state,pgport)+'\nCOMMIT;'); accounts=state/'accounts'; issue(accounts)
            env={key:os.environ[key] for key in ('PATH','HOME','DOTNET_ROOT','DOTNET_CLI_HOME','PLAYWRIGHT_BROWSERS_PATH') if key in os.environ}
            env['DOTNET_CLI_TELEMETRY_OPTOUT']='1'
            host=ROOT/'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
            migrator=ROOT/'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
            run(['dotnet',migrator],env=env|{'CRAFTOS_DB_MIGRATION_FILE':str(state/'host-migration.conn')},timeout=300)
            sql('BEGIN;\n'+provision_sql(state,pgport)+'\nCOMMIT;'); require(True,'Actual fresh repository migrations')
            origin=f'http://127.0.0.1:{hostport}'; web=f'http://127.0.0.1:{webport}'
            serverenv=env|{'CRAFTOS_DB_RUNTIME_FILE':str(state/'host-runtime.conn'),'DOTNET_ENVIRONMENT':'Development',
                           'ASPNETCORE_ENVIRONMENT':'Development','CRAFTOS_DEV_ACCOUNTS':str(accounts/'accounts.json'),
                           'CRAFTOS_DEMO_CREDIT':'synthetic-v1','CRAFTOS_PASSKEY_ORIGIN':f'http://localhost:{webport}'}
            with (work/'host.log').open('w') as hostlog, browser_process(['dotnet',str(host),'--urls',origin], interrupt=signal.SIGTERM,
                    cwd=work,env=serverenv,stdout=hostlog,stderr=subprocess.STDOUT) as server:
                ready(server,origin+'/health/ready'); require(True,'Actual Kestrel ready')
                seed_corrections(Staffing(origin,accounts,'Zeitwerk · Vier Augen',company_name='Zeitwerk Montage'))
                month=seed_period(Staffing(origin,accounts,'Monatswerk · Monatsfreigabe',company_name='Monatswerk Montage'),
                                  datetime.now(ZoneInfo('Europe/Berlin')))
                seed_week(Staffing(origin,accounts,'Wochenwerk · Wochenmodell',company_name='Wochenwerk Montage'))
                seed_warning_review(client(origin,accounts))
                seed_browser_models(origin,accounts)
                require(True,'Actual repository lab fixtures and browser model fixture')
                with (work/'vite.log').open('w') as vite, browser_process(['node','node_modules/vite/bin/vite.js','preview','--port',str(webport)],
                    interrupt=signal.SIGTERM,cwd=ROOT/'apps/web',env=env|{'CRAFTOS_DEV_API_TARGET':origin},stdout=vite,stderr=subprocess.STDOUT) as preview:
                    ready(preview,web); require(True,'Actual Vite preview ready')
                    path=ROOT/'tests/e2e'
                    instruments(path/'lab-corrections.ts')
                    owner=(accounts/'a').read_text().strip(); reviewer=(accounts/'b').read_text().strip()
                    require(owner!=reviewer,'Two separately issued synthetic accounts')
                    result=run(['node','lab-corrections.ts'],cwd=path,env=env,check=False,timeout=120,
                        data=json.dumps(dict(address=web+'/mandanten',owner=owner,reviewer=reviewer,month=month)))
                    require('qa old partial count=2 strict violation, select not mutated' in result.stdout,
                            'Observed old partial Playwright selector strict violation with exactly two accessible controls')
                    require(result.returncode==0,'Actual correction, month and weekly reassignment after exact selector (stage '+str(result.returncode)+')')
                    result=run(['node','lab-warning-review.ts'],cwd=path,env=env,check=False,timeout=120,
                        data=json.dumps(dict(address=web+'/mandanten',worker=owner,reviewer=reviewer)))
                    require(result.returncode==0,'Actual warning acknowledgement, reassignment, new warning and unchanged month (stage '+str(result.returncode)+')')
                    result=run(['node','node_modules/@playwright/test/cli.js','test','work-models.spec.ts','permissions.spec.ts'],
                        cwd=path,env=env|{'CRAFTOS_E2E_PHASE':'after','CRAFTOS_E2E_WEB_PORT':str(webport),
                        'CRAFTOS_E2E_ACCOUNTS':str(accounts)},check=False,timeout=180)
                    require(result.returncode==0 and re.search(r'\b2 passed\b',result.stdout) is not None,
                            'Two actual weekly-model and permissions browser cases including help, keyboard, mobile and Axe')
        finally:
            run(['docker','rm','-f',name],check=False)
            check=run(['docker','container','inspect',name],check=False)
            require(check.returncode!=0,'Disposable database container removed')

if __name__=='__main__':main()
