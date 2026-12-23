#!/usr/bin/env python3
"""Disposable standard-runner synthetic onboarding diagnostic; no product edits."""
import contextlib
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

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/'tests/integration'))
sys.path.insert(0, str(ROOT/'tools'))
from bootstrap_host_db import provision_sql
from dev_accounts import issue
from host_smoke import browser_process, free_ports, get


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
        time.sleep(.2)
    raise RuntimeError('Private process not ready')


def instrument(path):
    source=path.read_text()
    # Instrument the actual tests in the QA checkout only. Never log response
    # bodies, access tokens, form values, URLs with query strings, or raw DOM.
    start = source.index('  await page.goto(')
    hooks='''  page.on('response', r => {
    const path = new URL(r.url()).pathname.replace(/[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}/gi, '<id>');
    if (path.startsWith('/api/v1/tenants') || path === '/api/v1/users/me')
      console.log('qa response', r.status(), path);
  });
  page.on('requestfailed', r => {
    const path = new URL(r.url()).pathname.replace(/[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}/gi, '<id>');
    if (path.startsWith('/api/v1/tenants') || path === '/api/v1/users/me')
      console.log('qa requestfailed', path, /^net::ERR_[A-Z_]+$/.test(r.failure()?.errorText ?? '') ? r.failure()?.errorText : 'other');
  });
  page.on('pageerror', e => {
    // Error class and bounded common React categories, not arbitrary messages.
    const kind = /maximum update depth/i.test(e.message) ? 'update-depth' :
      /render/i.test(e.message) ? 'render' : /undefined|null/i.test(e.message) ? 'missing-data' : 'other';
    console.log('qa pageerror', e.name, kind, e.message.match(/Minified React error #\d+/)?.[0] ?? '');
  });
'''
    source=source[:start]+hooks+source[start:]
    lines=source.splitlines(keepends=True)
    # Add a numeric original source line marker before each top-level awaited
    # action. Multi-line expressions continue as in the actual test.
    out=[]
    for i,line in enumerate(lines,1):
        if line.startswith('  await ') or line.startswith('  expect(await '):
            out.append(f"  console.log('qa checkpoint {path.stem}:{i}');\n")
        out.append(line)
    out.append('''\ntest.afterEach(async ({page},info) => {\n  if (info.status !== 'passed') {\n    try {\n      const flags = await Promise.race([page.evaluate(() => ({\n        busy: Array.from(document.querySelectorAll('button')).filter(b => b.disabled).length,\n        result: Array.from(document.querySelectorAll('button')).some(b => b.textContent?.trim() === 'Gesellschaft öffnen'),\n        resultDisabled: Array.from(document.querySelectorAll('button')).some(b => b.textContent?.trim() === 'Gesellschaft öffnen' && b.disabled),\n        checklist: !!document.querySelector('[aria-label="Ersteinrichtungs-Checkliste"]'),\n        checklistLoading: document.body.textContent?.includes('Einrichtungsstand wird geprüft') ?? false,\n        loadSuccess: document.body.textContent?.includes('Einrichtung geladen.') ?? false,\n        alertCount: document.querySelectorAll('[role=alert]').length\n      })),new Promise(resolve=>setTimeout(()=>resolve('page-unresponsive'),2000))]);\n      console.log('qa end state',JSON.stringify(flags));\n    } catch { console.log('qa end state unavailable'); }\n  }\n});\n''')
    path.write_text(''.join(out))


def main():
    image=re.search(r'image: (docker\.io/library/postgres@sha256:[0-9a-f]{64})',
                    (ROOT/'infrastructure/docker/compose.dev.yaml').read_text()).group(1)
    name='craftos-onboard-qa-'+uuid4().hex[:12]
    with tempfile.TemporaryDirectory(prefix='craftos-onboard-qa-') as name_dir:
        work=Path(name_dir); state=work/'state'; state.mkdir(mode=0o700)
        pwd=work/'postgres.pwd'
        with os.fdopen(os.open(pwd,os.O_CREAT|os.O_EXCL|os.O_WRONLY,0o600),'w') as stream:
            stream.write(secrets.token_hex(32)+'\n')
        # Unique container, private credentials, loopback-only random DB port;
        # use existing pinned repository image, no extra external services.
        try:
            run(['docker','run','--rm','-d','--name',name,'--label','craftos.qa=onboarding',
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
            sql('BEGIN;\n'+provision_sql(state,pgport)+'\nCOMMIT;'); issue(state/'accounts')
            env={key:os.environ[key] for key in ('PATH','HOME','DOTNET_ROOT','DOTNET_CLI_HOME') if key in os.environ}
            env['DOTNET_CLI_TELEMETRY_OPTOUT']='1'
            host=ROOT/'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
            migrator=ROOT/'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
            run(['dotnet',migrator],env=env|{'CRAFTOS_DB_MIGRATION_FILE':str(state/'host-migration.conn')},timeout=300)
            sql('BEGIN;\n'+provision_sql(state,pgport)+'\nCOMMIT;'); require(True,'Actual fresh repository migrations')
            origin=f'http://127.0.0.1:{hostport}'; web=f'http://127.0.0.1:{webport}'
            serverenv=env|{'CRAFTOS_DB_RUNTIME_FILE':str(state/'host-runtime.conn'),'DOTNET_ENVIRONMENT':'Development',
                           'ASPNETCORE_ENVIRONMENT':'Development','CRAFTOS_DEV_ACCOUNTS':str(state/'accounts/accounts.json'),
                           'CRAFTOS_DEMO_CREDIT':'synthetic-v1','CRAFTOS_PASSKEY_ORIGIN':f'http://localhost:{webport}'}
            with (work/'host.log').open('w') as hostlog, browser_process(['dotnet',str(host),'--urls',origin], interrupt=signal.SIGTERM,
                    cwd=work,env=serverenv,stdout=hostlog,stderr=subprocess.STDOUT) as server:
                ready(server,origin+'/health/ready'); require(True,'Actual Kestrel ready')
                with (work/'vite.log').open('w') as vite, browser_process(['node','node_modules/vite/bin/vite.js','preview','--port',str(webport)],
                    interrupt=signal.SIGTERM,cwd=ROOT/'apps/web',env=env|{'CRAFTOS_DEV_API_TARGET':origin},stdout=vite,stderr=subprocess.STDOUT) as preview:
                    ready(preview,web); require(True,'Actual Vite preview ready')
                    path=ROOT/'tests/e2e'
                    for spec in ('setup.spec.ts','onboarding.spec.ts'):instrument(path/spec)
                    with browser_process(['node','node_modules/@playwright/test/cli.js','test','setup.spec.ts','onboarding.spec.ts'],
                         interrupt=signal.SIGINT,cwd=path,env=env|{'CRAFTOS_E2E_PHASE':'after','CRAFTOS_E2E_WEB_PORT':str(webport),
                            'CRAFTOS_E2E_ACCOUNTS':str(state/'accounts')}) as browser:
                        status=browser.wait(timeout=150)
                    require(status==0,'Both actual hosted browser scenarios')
        finally:
            run(['docker','rm','-f',name],check=False)
            check=run(['docker','container','inspect',name],check=False)
            require(check.returncode!=0,'Disposable database container removed')

if __name__=='__main__':main()
