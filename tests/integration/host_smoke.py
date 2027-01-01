#!/usr/bin/env python3
"""Verify built P00-07 binaries with a disposable rootless Podman database."""

import argparse
import contextlib
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time
from urllib.error import HTTPError
from urllib.request import build_opener, ProxyHandler, Request

ROOT = Path(__file__).resolve().parents[2]
OPENER = build_opener(ProxyHandler({}))


def require(condition, label):
    if not condition:
        raise RuntimeError(label)
    print(f'ok - {label}', flush=True)


def run(args, *, check=True, **options):
    return subprocess.run(args, check=check, timeout=120, text=True, **options)


def free_ports(count):
    with contextlib.ExitStack() as stack:
        ports = []
        for _ in range(count):
            sock = stack.enter_context(socket.socket())
            sock.bind(('127.0.0.1', 0))
            ports.append(sock.getsockname()[1])
        return ports


def get(url, *, timeout=3):
    try:
        with OPENER.open(url, timeout=timeout) as response:
            return response.status, response.read()
    except HTTPError as error:
        with error:
            return error.code, error.read()


def password(state, filename):
    return (state / filename).read_text().split('Password=')[1].strip()


def client_env(**values):
    # Client subprocesses never inherit the fixture's database configuration.
    return {key: value for key, value in os.environ.items()
            if key not in ('CRAFTOS_DB_RUNTIME_FILE', 'CRAFTOS_DB_MIGRATION_FILE', 'CRAFTOS_DEDICATED_CALENDARS_FILE')} | values


@contextlib.contextmanager
def browser_process(args, *, interrupt, **options):
    with subprocess.Popen(args, start_new_session=True, **options) as process:
        try:
            yield process
        finally:
            if process.poll() is None:
                with contextlib.suppress(ProcessLookupError):
                    os.killpg(process.pid, interrupt)
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    with contextlib.suppress(ProcessLookupError):
                        os.killpg(process.pid, signal.SIGKILL)
                    process.wait()


def verify_browser(phase, env, accounts=None):
    api_port, web_port = env['CRAFTOS_HTTP_TEST_PORT'], env['CRAFTOS_E2E_WEB_PORT']
    if api_port == web_port:
        raise RuntimeError('Backend and browser ports must differ')
    web_origin = f'http://127.0.0.1:{web_port}'
    # Own the Vite process directly so even a hard Playwright timeout cannot orphan it.
    with browser_process(['node', 'node_modules/vite/bin/vite.js', 'preview', '--port', web_port],
                         interrupt=signal.SIGTERM, cwd=ROOT / 'apps/web',
                         env=client_env(CRAFTOS_DEV_API_TARGET=f'http://127.0.0.1:{api_port}')) as preview:
        deadline = time.monotonic() + 20
        while time.monotonic() < deadline:
            if preview.poll() is not None:
                raise RuntimeError(f'Vite preview exited with {preview.returncode}')
            try:
                if get(web_origin)[0] == 200 and preview.poll() is None:
                    break
            except OSError:
                pass
            time.sleep(.2)
        else:
            raise RuntimeError('Vite preview did not start in time')
        command = ['node', 'node_modules/@playwright/test/cli.js', 'test']
        with browser_process(command, interrupt=signal.SIGINT, cwd=ROOT / 'tests/e2e', env=client_env(
                CRAFTOS_E2E_PHASE=phase, CRAFTOS_E2E_WEB_PORT=web_port,
                CRAFTOS_E2E_ACCOUNTS=str(accounts) if accounts else '')) as browser:
            status = browser.wait(timeout=630 if phase == 'after' else 90)
            if status:
                raise subprocess.CalledProcessError(status, command)


def verify_migrated_browser(host, checkout, env, accounts, log):
    # The HTTP suite and browser suite have independent sign-in limits, but share the migrated data.
    port = str(free_ports(1)[0])
    origin = 'http://127.0.0.1:' + port
    browser_env = env | {'CRAFTOS_HTTP_TEST_PORT': port}
    with browser_process(['dotnet', str(host), '--urls', origin], cwd=checkout, env=browser_env,
                         stdout=log, stderr=subprocess.STDOUT, interrupt=signal.SIGTERM) as server:
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            if server.poll() is not None:
                raise RuntimeError('Browser host stopped unexpectedly')
            try:
                ready = get(origin + '/health/ready') == (200, b'Healthy')
            except OSError:
                ready = False
            if ready:
                verify_browser('after', browser_env, accounts)
                return
            time.sleep(.2)
        raise RuntimeError('Browser host did not become ready')


def verify_account_preparation_host(host, checkout, env, accounts, sql, require, log):
    """A distinct synthetic client fixture owns a fresh process-local sign-in budget.

    The ordinary integration Host and browser suite retain their real independent
    rate windows. Both Hosts use the same migrated disposable database and normal
    runtime settings; no policy, quota, address header or authentication override.
    """
    from account_preparation_smoke import verify_account_preparation
    from tenancy_smoke import client

    port = str(free_ports(1)[0])
    require(port != env['CRAFTOS_HTTP_TEST_PORT'], 'Separate onboarding Host has its own private loopback port')
    origin = 'http://127.0.0.1:' + port
    with browser_process(['dotnet', str(host), '--urls', origin], cwd=checkout,
                         env=env | {'CRAFTOS_HTTP_TEST_PORT': port},
                         stdout=log, stderr=subprocess.STDOUT, interrupt=signal.SIGTERM) as server:
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline and server.poll() is None:
            try:
                ready = get(origin + '/health/ready') == (200, b'Healthy')
            except OSError:
                ready = False
            if ready and server.poll() is None:
                break
            time.sleep(.2)
        else:
            raise RuntimeError('Onboarding Host did not become ready')
        request = client(origin, accounts)
        attempts = 0

        def call(account, path='', **kwargs):
            nonlocal attempts
            if kwargs.get('collection') == 'auth' and kwargs.get('method') == 'POST' and path in ('/activate', '/login'):
                attempts += 1
            return request(account, path, **kwargs)

        started = time.monotonic()
        values = verify_account_preparation(call, sql, require)
        require(attempts == 4, 'Onboarding fixture made exactly four personal sign-in policy requests')
        # Exercise the unchanged real 20-per-minute combined login/activation
        # limiter on this private process, without consuming another suite's budget.
        # Reuse the already-consumed valid code and same synthetic password:
        # this exact request was independently observed to return 401 above.
        invalid = {'code': values[2], 'password': values[0], 'device': 'Montage'}
        for _ in range(20 - attempts):
            request(None, '/activate', collection='auth', method='POST', expected=401, body=invalid)
        request(None, '/activate', collection='auth', method='POST', expected=429, body=invalid)
        require(time.monotonic() - started < 60 and server.poll() is None,
                'Real isolated onboarding Host enforces the unchanged 20-request sign-in window')
        return values


def verify_flutter(env):
    run(['flutter', '--suppress-analytics', 'test', '--no-pub',
         'test/system_connection_test.dart', '--plain-name', 'reads a running local host when explicitly enabled'],
        cwd=ROOT / 'apps/mobile', env=client_env(
            CRAFTOS_LIVE_API='1', CRAFTOS_LIVE_API_PORT=env['CRAFTOS_HTTP_TEST_PORT']))


def verify(checkout, artifacts, env, *, browser, flutter, providers, configuration='Release',
           recovery=False, invoice_samples=None, gaeb_samples=None):
    state = checkout / '.craftos-dev'
    db_port, web_port = env['CRAFTOS_POSTGRES_PORT'], env['CRAFTOS_HTTP_TEST_PORT']
    host = artifacts / 'Web' / 'CraftOS.Host.dll'
    migrator = artifacts / 'Migrator' / 'CraftOS.Host.Migrator.dll'
    bootstrap_password = (state / 'postgres-password').read_text().strip()
    runtime_file, migration_file = state / 'host-runtime.conn', state / 'host-migration.conn'
    env = env | {'CRAFTOS_DB_RUNTIME_FILE': str(runtime_file), 'CRAFTOS_DB_MIGRATION_FILE': str(migration_file)}

    def sql(statement, role='postgres', *, allow_error=False):
        key = bootstrap_password if role == 'postgres' else password(state, runtime_file.name)
        result = run(['psql', '-X', '-w', '-h', '127.0.0.1', '-p', db_port, '-d', 'craftos',
                      '-U', role, '-v', 'ON_ERROR_STOP=1', '-Atc', statement],
                     env={'PGPASSWORD': key, 'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'},
                     capture_output=True, check=not allow_error)
        return result

    def migrate(expected=0):
        result = run(['dotnet', str(migrator)], env=env, capture_output=True, check=False)
        if result.returncode != expected:
            state_code = re.search(r'SQLSTATE [A-Z0-9]{5}', result.stderr)
            detail = state_code.group() if state_code else 'no SQLSTATE'
            raise RuntimeError(f'Migrator exit {result.returncode}, expected {expected} ({detail})')
        require(all(value not in result.stdout + result.stderr for value in (
            bootstrap_password, password(state, runtime_file.name), password(state, migration_file.name))),
            'Migrator output contains no database secret')
        return result

    base = f'http://127.0.0.1:{web_port}'
    web_env = env.copy()
    del web_env['CRAFTOS_DB_MIGRATION_FILE']
    web_env.pop('CRAFTOS_EXTERNAL_PROVIDERS_FILE', None)
    web_env.pop('CRAFTOS_DEDICATED_CALENDARS_FILE', None)
    web_env.pop('CRAFTOS_COMPANY_ENTITLEMENTS', None)
    web_env['ASPNETCORE_ENVIRONMENT'] = 'Development'
    from tenancy_smoke import client, verify_tenancy
    accounts = state / 'accounts'
    run([sys.executable, '-B', str(checkout / 'tools/dev_accounts.py')])
    web_env['CRAFTOS_DEV_ACCOUNTS'] = str(accounts / 'accounts.json')
    web_env['CRAFTOS_DEMO_CREDIT'] = 'synthetic-v1'
    # An opt-in flag alone must not enable the development adapter outside Development.
    for mode, manifest in [('Production', web_env['CRAFTOS_DEV_ACCOUNTS']), ('Development', '')]:
        disabled = web_env | {'DOTNET_ENVIRONMENT': mode, 'ASPNETCORE_ENVIRONMENT': mode, 'CRAFTOS_DEV_ACCOUNTS': manifest}
        with browser_process(['dotnet', str(host), '--urls', base], cwd=checkout, env=disabled,
                             interrupt=signal.SIGTERM, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as probe:
            for _ in range(60):
                if probe.poll() is not None:
                    raise RuntimeError('Test host stopped unexpectedly')
                try:
                    if get(base + '/health/live')[0] == 200:
                        break
                except OSError:
                    pass
                time.sleep(.2)
            else:
                raise RuntimeError('Test host did not start')
            request = Request(base + '/api/v1/tenants', headers={'Authorization': 'Bearer ' + (accounts / 'a').read_text().strip()})
            require(get(request)[0] == 401, f'Local accounts unavailable in {mode} without both opt-ins')
    web_env['DOTNET_ENVIRONMENT'] = 'Development'
    if browser:
        web_env['CRAFTOS_PASSKEY_ORIGIN'] = 'http://localhost:' + env['CRAFTOS_E2E_WEB_PORT']
    # The ASP.NET process sees only the runtime connection setting.
    with (checkout / 'host.log').open('w+') as log:
        with subprocess.Popen(['dotnet', str(host), '--urls', base], cwd=checkout,
                              env=web_env | {'Billing__TestInterruptDelivery': 'true'},
                              stdout=log, stderr=subprocess.STDOUT) as process:
            try:
                for _ in range(60):
                    if process.poll() is not None:
                        break
                    try:
                        if get(base + '/health/live')[0] == 200:
                            break
                    except OSError:
                        pass
                    time.sleep(.2)
                else:
                    raise RuntimeError('Kestrel did not start in time')
                require(process.poll() is None and get(base + '/health/live') == (200, b'Healthy'), 'Kestrel liveness does not require the schema')
                require(get(base + '/health/ready') == (503, b'Unhealthy'), 'Unmigrated database is not ready and error response is minimal')
                require(sql("SELECT to_regclass('craftos_host.capability') IS NULL").stdout.strip() == 't', 'Starting the host never migrates automatically')
                require(json.loads(get(base + '/api/v1/system/info')[1]) == {'product': 'CraftOS', 'apiVersion': 'v1'}, 'Versioned system API responds over HTTP')
                # The first document is generated cold from the full route graph.
                # A separate bounded wait avoids conflating that work with health/API readiness.
                spec = json.loads(get(base + '/openapi/v1.json', timeout=10)[1])
                require(spec['openapi'].startswith('3.1.') and '/api/v1/system/info' in spec['paths'], 'OpenAPI v1 documents system API')
                crm = '/api/v1/tenants/{tenantId}/crm/'
                require(all(crm + route in spec['paths'] for route in (
                    'customers', 'customers/search', 'customers/{id}', 'customers/{id}/archive', 'contacts/search',
                    'contacts/{id}')), 'OpenAPI includes customer and shared contact operations')
                scheduling = '/api/v1/tenants/{tenantId}/scheduling'
                require(all(scheduling + path in spec['paths'] for path in (
                    '/access', '/companies/{companyId}/routes/preview',
                    '/companies/{companyId}/appointments', '/companies/{companyId}/appointments/{id}',
                    '/companies/{companyId}/appointments/{id}/move')),
                    'OpenAPI includes recurring appointments and individual exceptions')
                require(all(scheduling + path in spec['paths'] for path in (
                    '/resources/access', '/companies/{companyId}/resources',
                    '/companies/{companyId}/resources/{id}/share', '/companies/{companyId}/resources/weather',
                    '/companies/{companyId}/resources/preview', '/companies/{companyId}/resources/book')),
                    'OpenAPI includes capacity, shared resources and confirmed assignments')
                mobile = scheduling + '/companies/{companyId}/mobile-orders'
                require('get' in spec['paths'][mobile + '/customers/{customerId}/projects/{projectId}'] and
                        'post' in spec['paths'][mobile + '/appointments/{appointmentId}/employees/{employeeId}'],
                        'OpenAPI separates personal mobile reads and explicit assignment changes')
                times = '/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/me/timesheets'
                require({'get', 'post'} <= spec['paths'][times].keys() and 'get' in spec['paths'][times + '/{id}'],
                        'OpenAPI includes personal time recording, list and detail')
                require('get' in spec['paths'][times + '/{id}/activities'] and
                        {'get', 'post'} <= spec['paths'][times + '/{id}/allocations'].keys(),
                        'OpenAPI includes task choices and own work allocations')
                corrections = times.removesuffix('/me/timesheets') + '/corrections'
                require({'get', 'post'} <= spec['paths'][times + '/{id}/corrections'].keys() and
                        'post' in spec['paths'][times + '/{id}/corrections/{correctionId}/withdraw'] and
                        'get' in spec['paths'][corrections] and 'post' in spec['paths'][corrections + '/{id}/decision'],
                        'OpenAPI separates own correction history and requests from the review queue and decision')
                require('get' in spec['paths'][times.removesuffix('/timesheets') + '/work-days/{day}'],
                        'OpenAPI includes own daily evaluation')
                warnings = times.removesuffix('/me/timesheets') + '/work-warnings/{day}'
                require('get' in spec['paths'][warnings] and 'post' in spec['paths'][warnings + '/acknowledgements'],
                        'OpenAPI separates branch warning review and acknowledgement from personal evaluation')
                handoffs = times.removesuffix('/me/timesheets') + '/handoffs/'
                require(all('get' in spec['paths'][handoffs + target] and
                            'post' in spec['paths'][handoffs + target + '/{id}'] for target in ('payroll', 'projects')),
                        'Each recipient has an explicit queue and receive operation')
                periods = times.removesuffix('/me/timesheets') + '/periods'
                require({'get', 'post'} <= spec['paths'][times.removesuffix('/timesheets') + '/periods/{month}'].keys()
                        and 'post' in spec['paths'][times.removesuffix('/timesheets') + '/periods/{id}/withdraw']
                        and 'get' in spec['paths'][periods] and 'post' in spec['paths'][periods + '/{id}/decision'],
                        'OpenAPI covers personal Berlin months and separate period review')
                personnel = '/api/v1/tenants/{tenantId}/personnel'
                work_assignments = personnel + '/companies/{companyId}/employees/{employeeId}/work-assignments'
                for path in (personnel + '/companies/{companyId}/work-models', work_assignments):
                    require({'get', 'post'} <= spec['paths'][path].keys() and
                            'post' in spec['paths'][path + '/{id}'], 'OpenAPI lists work model history and append operations')
                require('post' in spec['paths'][work_assignments + '/{id}/revoke'],
                        'OpenAPI includes assignment revocation')
                require(all(personnel + path in spec['paths'] for path in (
                    '/access', '/companies/{companyId}/employees', '/companies/{companyId}/employees/{id}',
                    '/companies/{companyId}/qualification-types', '/companies/{companyId}/qualification-types/{id}',
                    '/companies/{companyId}/employees/{employeeId}/absences',
                    '/companies/{companyId}/employees/{employeeId}/absences/{id}',
                    '/companies/{companyId}/employees/{employeeId}/absences/{id}/revoke',
                    '/companies/{companyId}/employees/{employeeId}/qualifications',
                    '/companies/{companyId}/employees/{employeeId}/qualifications/{id}',
                    '/companies/{companyId}/employees/{employeeId}/qualifications/{id}/revoke')),
                    'OpenAPI includes personnel directory, permissions and revisions')
                purchasing = '/api/v1/tenants/{tenantId}/purchasing'
                require(all(purchasing + path in spec['paths'] for path in (
                    '/suppliers', '/suppliers/{id}', '/suppliers/{id}/article',
                    '/companies/{companyId}/suppliers/{id}', '/companies/{companyId}/suppliers/{id}/reviews',
                    '/companies/{companyId}/suppliers/{id}/agreements')), 'OpenAPI includes supplier management')
                require(all(purchasing + path in spec['paths'] for path in (
                    '/access',
                    '/companies/{companyId}/board',
                    '/companies/{companyId}/demands',
                    '/companies/{companyId}/orders',
                    '/companies/{companyId}/limit',
                    '/companies/{companyId}/projects',
                    '/companies/{companyId}/projects/{customerId}/{projectId}',
                    '/companies/{companyId}/orders/{id}',
                    '/companies/{companyId}/orders/{id}/revisions',
                    '/companies/{companyId}/orders/{id}/approvals',
                    '/companies/{companyId}/orders/{id}/transmissions',
                    '/companies/{companyId}/orders/{id}/verification',
                    '/companies/{companyId}/orders/{id}/replies',
                    '/companies/{companyId}/deliveries',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/dates',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts/{receiptId}/checks',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts/{receiptId}/postings',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts/{receiptId}/claims',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts/{receiptId}/claims/{claimId}/returns',
                    '/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts/{receiptId}/claims/{claimId}/steps')),
                    'OpenAPI includes purchasing, test delivery, goods reception and supplier complaints')
                inventory = '/api/v1/tenants/{tenantId}/inventory'
                levels = inventory + '/companies/{companyId}/levels'
                require(inventory + '/access' in spec['paths'] and all(levels + path in spec['paths'] for path in (
                    '', '/{id}', '/{id}/policies', '/{id}/movements', '/{id}/proposal', '/{id}/demands')),
                    'OpenAPI includes inventory thresholds, movements and proposals')
                require(all(levels + '/{id}/' + path in spec['paths'] for path in (
                    'journal', 'tracking', 'valuation', 'movements/{sequence}/prices',
                    'reservations', 'reservations/{reservationId}', 'reservations/{reservationId}/release',
                    'reservations/{reservationId}/pick', 'reservations/{reservationId}/put-back',
                    'reservations/{reservationId}/issue')),
                    'OpenAPI includes material journal, stock valuation, labels and reservations')
                warehouses = inventory + '/companies/{companyId}/warehouses'
                require(all(warehouses + path in spec['paths'] for path in (
                    '', '/{warehouseId}', '/{warehouseId}/places', '/{warehouseId}/access',
                    '/{warehouseId}/places/{placeId}/permits')) and all(levels + path in spec['paths']
                    for path in ('/{id}/safety', '/{id}/safety/decisions')),
                    'OpenAPI includes warehouse access, locations and material safety')
                billing = '/api/v1/tenants/{tenantId}/billing/companies/{companyId}'
                require(all(billing + path in spec['paths'] for path in ('', '/rules', '/customers/{customerId}/recipient',
                        '/customers/{customerId}/orders/{orderId}', '/customers/{customerId}/orders/{orderId}/draft-rules-v1',
                        '/files', '/files/{id}', '/files/{id}/run', '/files/{id}/payments',
                        '/files/{id}/correction', '/invoices/{invoiceId}/dispatch', '/invoices/{invoiceId}/original', '/invoices/{invoiceId}/receipt',
                        '/invoices/{invoiceId}/account', '/invoices/{invoiceId}/account/qr',
                        '/invoices/{invoiceId}/account/test-reply', '/invoices/{invoiceId}/account/confirm',
                        '/invoices/{invoiceId}/formats', '/invoices/{invoiceId}/zugferd', '/incoming', '/incoming/{id}',
                        '/incoming/{id}/original', '/incoming/{id}/transfer', '/purchases')),
                        'OpenAPI includes the full billing, delivery and schedule API')
                addresses = crm + 'customers/{customerId}/addresses'
                require(all(addresses + path in spec['paths'] for path in ('', '/{addressId}', '/selection')),
                        'OpenAPI includes typed addresses and commercial parties')
                require(crm + 'customers/{customerId}/activity' in spec['paths'] and
                        '/api/v1/portal/{tenantId}/cases/{grantId}/rating' in spec['paths'] and
                        '/api/v1/portal/{tenantId}/quotes/{releaseId}/accept' in spec['paths'] and
                        '/api/v1/portal/{tenantId}/quotes/{releaseId}/acceptance' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/quotes/{id}/release' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/projects/customers/{customerId}/projects/{projectId}/file' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/communication/customers/{customerId}/messages/{id}/tasks' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/communication/customers/{customerId}/tasks' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/projects/companies/{companyId}/order-series' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/projects/customers/{customerId}/orders/{orderId}/confirmation' in spec['paths'] and
                        '/api/v1/portal/{tenantId}/cases/{grantId}/confirmation/pdf' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/projects/orders/from-quote/{quoteId}' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/projects/customers/{customerId}/orders/{orderId}/basis' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/quotes/{id}/withdraw' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/quotes/{id}/acceptance' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/catalog/products/search' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/catalog/variants/{variantId}/pricing/compare' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/catalog/pricing/imports' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/catalog/assemblies/{id}/resolve' in spec['paths'] and
                        {'get','put'} <= spec['paths']['/api/v1/tenants/{tenantId}/catalog/number-series/assembly'].keys() and
                        'post' in spec['paths']['/api/v1/tenants/{tenantId}/catalog/number-series/assembly/preview'] and
                        '/api/v1/tenants/{tenantId}/documents/{id}/content' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/documents/reminders' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/search' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/preview' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/calculations' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/estimates' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/quotes' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/quotes/{id}/pdf' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/sales/quotes/{id}/revisions' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/commit' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/datanorm/preview' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/datanorm/commit' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/eldanorm/preview' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/eldanorm/commit' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/bmecat/preview' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/bmecat/commit' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/trade/products/{productId}' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/trade/products/{productId}/requests' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/trade/products/{productId}/demands' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/trade/companies/{companyId}/orders/{orderId}/edi' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/trade/companies/{companyId}/orders/{orderId}/edi/dispatch' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/trade/companies/{companyId}/orders/{orderId}/edi/answer' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}/ids/{id}/demands' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}/inquiries/options' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}/inquiries' in spec['paths'] and
                        '/api/v1/ids/return/{token}' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/transfers/export' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/documents/companies/{companyId}/templates/{id}/pdf' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/documents/{id}/versions/{versionId}/ocr' in spec['paths'] and
                        '/api/v1/tenants/{tenantId}/assets/equipment/{equipmentId}/positions/{positionId}/assign' in spec['paths'],
                        'Activity history and released-case feedback have separate OpenAPI operations')
                require(crm + 'customers/{customerId}/properties' in spec['paths'] and all(
                    crm + 'properties/{propertyId}' + route in spec['paths'] for route in (
                        '', '/archive', '/nodes', '/nodes/{nodeId}', '/relations')), 'OpenAPI includes the property hierarchy')
                require(all(set(spec['paths'][f'/api/v1/tenants{path}']) >= operations for path, operations in (
                    ('', {'get', 'post'}), ('/{id}', {'get', 'put'}), ('/{id}/members/{userId}', {'put', 'delete'})
                )), 'OpenAPI includes all tenancy operations')
                require(all(set(spec['paths'][f'/api/v1/users{path}']) >= operations for path, operations in (
                    ('', {'get', 'post'}), ('/me', {'get', 'put'}), ('/{userId}', {'put'})
                )), 'OpenAPI includes directory administration and profile operations')
                require(all(set(spec['paths']['/api/v1' + path]) >= operations for path, operations in (
                    ('/auth/login', {'post'}), ('/auth/activate', {'post'}), ('/users/{userId}/activation', {'post'}),
                    ('/sessions', {'get'}), ('/sessions/renew', {'post'}), ('/sessions/{sessionId}', {'delete'}),
                    ('/tenants/{tenantId}/tokens', {'get', 'post'}), ('/tenants/{tenantId}/tokens/{tokenId}', {'delete'}),
                    ('/tenants/{tenantId}/tokens/{tokenId}/rotate', {'post'})
                )), 'OpenAPI includes account activation, sign-in, session management and API grants')
                offline = '/api/v1/tenants/{tenantId}/identity/companies/{companyId}/offline-access'
                require('get' in spec['paths'][offline] and all('post' in spec['paths'][offline + '/{deviceId}/' + action]
                        for action in ('authorizations', 'revocations')), 'OpenAPI includes personal device grants')
                require('get' in spec['paths']['/api/v1/factors'] and
                        all('post' in spec['paths']['/api/v1' + path] for path in (
                            '/auth/recover', '/auth/passkeys/start', '/auth/passkeys/finish',
                            '/factors/totp/start', '/factors/totp/enable', '/factors/totp/disable',
                            '/factors/passkeys/start', '/factors/passkeys', '/factors/passkeys/{id}/remove')),
                        'OpenAPI includes second-factor setup, recovery and passkeys')
                require(all(set(spec['paths']['/api/v1' + path]) >= operations for path, operations in (
                    ('/network-policy', {'get', 'put'}), ('/tenants/{tenantId}/permissions', {'get'}),
                    ('/tenants/{tenantId}/permissions/roles', {'post'}),
                    ('/tenants/{tenantId}/permissions/roles/{roleId}', {'put'}),
                    ('/tenants/{tenantId}/permissions/members/{userId}', {'put'})
                )), 'OpenAPI includes network admission and tenant permission administration')
                require(all(set(spec['paths']['/api/v1' + path]) == {'get'} for path in (
                    '/audit/{source}', '/tenants/{tenantId}/audit/{source}')), 'Audit endpoints are read-only')
                directory = '/api/v1/tenants/{tenantId}/organization'
                require(all(set(spec['paths'][directory + path]) >= operations for path, operations in (
                    ('', {'get'}), ('/groups', {'post'}), ('/groups/{groupId}', {'put'}),
                    ('/companies', {'post'}), ('/companies/{companyId}', {'get', 'put'}),
                    ('/companies/{companyId}/branches', {'post'}), ('/companies/{companyId}/branches/{branchId}', {'put'}),
                    ('/companies/{companyId}/departments', {'post'}), ('/companies/{companyId}/departments/{departmentId}', {'put'}),
                    ('/companies/{companyId}/teams', {'post'}), ('/companies/{companyId}/teams/{teamId}', {'put'}),
                    ('/companies/{companyId}/members/{userId}', {'put', 'delete'}),
                    ('/companies/{companyId}/members/{userId}/fields', {'put'}),
                    ('/companies/{companyId}/fields/{field}', {'put'}),
                    ('/companies/{companyId}/export', {'get'}), ('/search', {'post'})
                )), 'OpenAPI includes group, company, access, branch, department and team operations')
                require(all(set(spec['paths']['/api/v1/tenants/{tenantId}/privacy/' + action]) == {'post'}
                            for action in ('disclose', 'erase')), 'Privacy actions require POST bodies')
                setup = '/api/v1/tenants/{tenantId}/setup'
                require(all(set(spec['paths'][setup + path]) == ops for path, ops in (
                    ('', {'get'}), ('/company', {'put'}), ('/branch', {'put'}), ('/complete', {'post'})
                )), 'OpenAPI includes the resumable setup flow')
                settings = directory + '/companies/{companyId}/configuration'
                require(all(set(spec['paths'][settings + path]) == operations for path, operations in (
                    ('', {'get'}), ('/modules/{module}', {'put'}), ('/letterheads', {'post'}), ('/series', {'post'}),
                    ('/series/{seriesId}', {'put'}), ('/series/{seriesId}/documents', {'get', 'post'}),
                    ('/archive/{documentId}', {'get'})
                )), 'OpenAPI includes company configuration and issued document queries')
                if browser:
                    verify_browser('before', env)
                lock_client = [shutil.which('psql') or 'psql', '-X', '-w', '-qAt', '-h', '127.0.0.1', '-p', db_port, '-d', 'craftos', '-U', 'postgres']
                with subprocess.Popen(lock_client, env={'PGPASSWORD': bootstrap_password, 'PGCONNECT_TIMEOUT': '5'},
                                      stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as locker:
                    assert locker.stdin is not None and locker.stdout is not None
                    try:
                        locker.stdin.write("SET lock_timeout = '4s'; SELECT pg_advisory_lock(147546112, 7); SELECT 'locked';\n")
                        locker.stdin.flush()
                        if locker.stdout.readline().strip() or locker.stdout.readline().strip() != 'locked':
                            raise RuntimeError('Failed to reserve test migration lock')
                        migrate(2)
                        require(sql("SELECT to_regclass('craftos_host.capability') IS NULL").stdout.strip() == 't',
                                'A second migrator stops without creating the schema table')
                    finally:
                        locker.stdin.close()
                sql('CREATE TABLE craftos_host.capability (test int)')
                failed = migrate(1)
                require('42P07' in failed.stderr, 'A genuine duplicate-table DDL error aborts the migration')
                history = sql("SELECT to_regclass('craftos_host.__ef_migrations_history') IS NULL").stdout.strip()
                require(history == 't' or sql('SELECT count(*) FROM craftos_host.__ef_migrations_history').stdout.strip() == '0',
                        'Failed DDL is not recorded as applied')
                sql('DROP TABLE craftos_host.capability')
                sql('CREATE TABLE tenancy.outbox (test int)')
                partial = migrate(1)
                require('42P07' in partial.stderr and sql("SELECT to_regclass('tenancy.tenant') IS NULL").stdout.strip() == 't',
                        'Failed module migration rolls back its own tables')
                require(sql('SELECT "MigrationId" FROM craftos_host.__ef_migrations_history').stdout.strip().endswith('InitialHostFoundation')
                        and get(base + '/health/ready')[0] == 503, 'Host alone migrated is not ready')
                sql('DROP TABLE tenancy.outbox')
                # A disposable DDL collision stops only the new catalog migration, leaving
                # the actual old three EF migrations committed for an upgrade fixture.
                sql("CREATE FUNCTION catalog.assembly_number_pattern_ok(text, integer) RETURNS boolean LANGUAGE sql AS 'SELECT false'")
                blocked = migrate(1)
                require('42723' in blocked.stderr and sql("SELECT count(*) FROM catalog.__ef_migrations_history").stdout.strip() == '3',
                        'Assembly ledger upgrade rolls back on real duplicate-function DDL and preserves old migrations')
                tenancy_before = sql('SELECT "MigrationId" FROM tenancy.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                identity_before = sql('SELECT "MigrationId" FROM identity.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                sql('DROP FUNCTION catalog.assembly_number_pattern_ok(text, integer)')
                from assembly_number_ledger_smoke import seed_legacy, verify_ledger, verify_rr_stale
                seed_legacy(sql)
                first = migrate()
                require('InitialHostFoundation' not in first.stdout, 'Recovery skips the applied host migration')
                second = migrate()
                require('schema current' in second.stdout, 'The same migration is idempotent on a second invocation')
                require(sql('SELECT count(*) FROM craftos_host.__ef_migrations_history').stdout.strip() == '1', 'Host schema history contains one recorded migration')
                journal = sql('SELECT "MigrationId" FROM tenancy.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                require([entry.split('_', 1)[1] for entry in journal] == ['InitialTenancy', 'Organization', 'OrganizationUnits', 'MembershipBinding', 'CompanyFields', 'TenantAuditView', 'CompanySettings', 'SetupWizard', 'PublicationRead', 'InternalNumbering']
                        and journal == tenancy_before and all(entry not in first.stdout for entry in journal),
                        'Tenancy migration has its own idempotent journal')
                users = sql('SELECT "MigrationId" FROM identity.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                require([entry.split('_', 1)[1] for entry in users] == ['InitialIdentity', 'LoginAccess', 'PermissionPolicies', 'LoginFactors', 'IdentityAuditView', 'PersonalPrivacy', 'OfflineDevices', 'AdministrativeDisplayNames', 'PersonalSessionGenerations', 'PeriodTransferVoteProof', 'PermissionVersionGuard']
                        and users[:-2] == identity_before and all(entry not in first.stdout for entry in identity_before)
                        and all(entry in first.stdout for entry in users[-2:]),
                        'Identity preserves early generations and applies the proof and revision guard after TimeTracking')
                require(sql("""SELECT count(*) FROM pg_class WHERE relnamespace = 'identity'::regnamespace
                            AND relname IN ('account','account_audit') AND relrowsecurity
                            AND relforcerowsecurity AND relowner = 'craftos_identity_owner'::regrole""").stdout.strip() == '2',
                        'Platform accounts and audit enforce row security and separate ownership')
                require(sql("""SELECT count(*) FROM pg_class WHERE relnamespace = 'tenancy'::regnamespace
                            AND relname IN ('tenant','membership','audit','outbox') AND relrowsecurity
                            AND relforcerowsecurity AND relowner = 'craftos_tenancy_owner'::regrole""").stdout.strip() == '4',
                        'Tenancy tables have a separate owner and forced row security')
                require(get(base + '/health/ready') == (200, b'Healthy'), 'Readiness verifies migration and runtime login without restarting')
                crm_history = sql('SELECT "MigrationId" FROM crm.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                require([entry.split('_', 1)[1] for entry in crm_history] == ['CustomerDirectory', 'CustomerAddresses', 'PropertyDirectory', 'CustomerActivity', 'CustomerConsolidation', 'CrmNumberSeries'],
                        'CRM records its own migration history')
                catalog_history = sql('SELECT "MigrationId" FROM catalog.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                require([entry.split('_', 1)[1] for entry in catalog_history] == ['ProductDirectory', 'PriceEditions', 'AssemblyVersions', 'AssemblyNumberLedger'],
                        'Catalog migration history preserves the initial directory, pricing and assemblies')
                for module, expected in (('sales', ['CalculationLedger', 'QuoteDrafts', 'QuoteHistory', 'QuoteApprovals', 'GaebDrafts']), ('projects', ['CustomerOrders', 'ProjectDirectory', 'AcceptedOrders', 'OrderDocuments', 'ProjectWork', 'Schedules', 'OrderContracts', 'ProjectInspections', 'ProjectsPeriodReceipts']),
                                         ('payroll', ['PayrollPeriodReceipts']),
                                         ('personnel', ['EmployeeDirectory', 'EmployeeQualifications', 'QualificationDirectory', 'AbsenceDirectory', 'WorkModels', 'WarningRules', 'TransferWorkplaceHead']),
                                         ('scheduling', ['AppointmentCalendar', 'ResourcePlanning', 'MobileOrderAssignments']),
                                         ('time_tracking', ['InitialTimeTracking', 'OwnTimesheets', 'OwnAllocations', 'TimeCorrections', 'MonthlyPeriods', 'PeriodWithdrawal', 'CorrectionWithdrawal', 'WarningAcknowledgements', 'PeriodHandoffs', 'StampJournal', 'MobileAttendanceReceipts', 'PeriodTransferMetadataPins', 'PeriodTransferVoteJournal', 'PeriodTransferProofReferences']),
                                         ('inventory', ['StockLevels', 'Warehouses', 'MaterialJournal', 'ReservationPicking', 'StockCounts']),
                                         ('purchasing', ['SupplierDirectory', 'PurchaseOrders', 'StockCoverage', 'GoodsReceipts',
                                                         'SupplierReturns', 'TradeReplySupplier', 'InvoiceMatching']),
                                         ('billing', ['InvoiceLedger', 'ProgressInvoices', 'ElectronicInvoices', 'InvoiceCorrections', 'InvoiceAccounts']),
                                         ('communication', ['CustomerMessages', 'InternalTasks']),
                                         ('portal', ['ReleasedCases', 'OrderPost']),
                                         ('documents', ['VariantMedia', 'DocumentStorage', 'DocumentVersions', 'DocumentTemplates', 'DocumentSearch', 'TemplateLogo']),
                                         ('assets', ['EquipmentComponents'])):
                    names = sql(f'SELECT "MigrationId" FROM {module}.__ef_migrations_history ORDER BY "MigrationId"').stdout.splitlines()
                    if module == 'scheduling':
                        # This SQL-only migration must leave both provider tables empty on first installation.
                        calendar_id = '20261223071500_DedicatedCalendars'
                        preview_id = '20261230010000_DispatchPreview'
                        require(names[-2:] == [calendar_id, preview_id] and sql(
                            'SELECT NOT EXISTS(SELECT FROM scheduling.calendar_link) '
                            'AND NOT EXISTS(SELECT FROM scheduling.calendar_outbox)').stdout.strip() == 't',
                            'Calendar storage follows mobile assignments without granting access or queuing appointments')
                        expected = [*expected, 'DedicatedCalendars', 'DispatchPreview']
                    require([m.split('_', 1)[1] for m in names] == expected, module + ' tracks its own schema')
                require(sql("SET ROLE craftos_time_tracking_owner; SELECT time_tracking.period_transfer_vote_journal_grants_ok()").stdout.strip().splitlines()[-1] == 't',
                        'Migrator applied exact inert TimeTracking journal and column references as its own owner')
                require(sql("SET ROLE craftos_identity_owner; SELECT identity.period_transfer_vote_proof_grants_ok()").stdout.strip().splitlines()[-1] == 't',
                        'Post-TimeTracking Identity migration binds exactly the two approved composite foreign keys')
                require(sql("SELECT to_regclass('personnel.transfer_workplace_source_contract') IS NULL").stdout.strip() == 't',
                        'Workplace source contract comparison is not retained as a business table')
                require(sql("SELECT count(*) FROM identity.period_transfer_vote_proof").stdout.strip() == '0',
                        'New proof table is inert and admits no runtime operation')
                sql((ROOT / 'tests/integration/first_admin_reservation.sql').read_text(encoding='utf-8'))
                require(sql("SELECT to_regclass('identity.installation_bootstrap_claim') IS NULL "
                            "AND to_regclass('identity.installation_bootstrap_audit') IS NULL "
                            "AND to_regprocedure('identity.record_bootstrap_reservation()') IS NULL").stdout.strip() == 't',
                        'Synthetic first-admin reservation and append-only audit rolled back completely')
                sql('ALTER TABLE crm.contact NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness rejects missing CRM contact isolation')
                sql('ALTER TABLE crm.contact FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'CRM isolation recovers without restarting')
                run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env)
                require(get(base + '/health/ready')[0] == 200, 'Bootstrap also succeeds after all migrations')
                sql('ALTER TABLE inventory.stock_entry NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness rejects missing stock movement isolation')
                sql('ALTER TABLE inventory.stock_entry FORCE ROW LEVEL SECURITY')
                sql('GRANT UPDATE(minimum) ON inventory.stock_policy TO craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects editable stock limits')
                sql('REVOKE UPDATE(minimum) ON inventory.stock_policy FROM craftos_host_runtime')
                sql('ALTER TABLE inventory.warehouse_grant NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness rejects missing warehouse grant isolation')
                sql('ALTER TABLE inventory.warehouse_grant FORCE ROW LEVEL SECURITY')
                sql('GRANT UPDATE(approved) ON inventory.material_safety TO craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects editable safety history')
                sql('REVOKE UPDATE(approved) ON inventory.material_safety FROM craftos_host_runtime')
                sql('ALTER TABLE personnel.employee_revision NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness rejects missing personnel isolation')
                sql('ALTER TABLE personnel.employee_revision FORCE ROW LEVEL SECURITY')
                sql('ALTER TABLE purchasing.supplier_contract NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects unprotected supplier agreements')
                sql('ALTER TABLE purchasing.supplier_contract FORCE ROW LEVEL SECURITY')
                sql('GRANT UPDATE(status) ON purchasing.purchase_step TO craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects editable purchase history')
                sql('REVOKE UPDATE(status) ON purchasing.purchase_step FROM craftos_host_runtime')
                sql('GRANT UPDATE(status) ON purchasing.goods_decision TO craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects editable inspection history')
                sql('REVOKE UPDATE(status) ON purchasing.goods_decision FROM craftos_host_runtime')
                sql('GRANT UPDATE(net) ON purchasing.claim_step TO craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects editable supplier credits')
                sql('REVOKE UPDATE(net) ON purchasing.claim_step FROM craftos_host_runtime')
                sql('GRANT UPDATE(content) ON purchasing.invoice_match TO craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects editable purchase matches')
                sql('REVOKE UPDATE(content) ON purchasing.invoice_match FROM craftos_host_runtime')
                sql('ALTER TABLE billing.incoming_invoice NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects unprotected incoming invoices')
                sql('ALTER TABLE billing.incoming_invoice FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'Incoming invoice isolation recovers without restarting')
                sql('ALTER TABLE billing.payment_activity NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects unprotected payment activity')
                sql('ALTER TABLE billing.payment_activity FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'Payment activity isolation recovers without restarting')
                sql('ALTER TABLE sales.gaeb_draft NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects unprotected GAEB drafts')
                sql('ALTER TABLE sales.gaeb_draft FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'GAEB draft isolation recovers without restarting')
                sql('ALTER TABLE billing.payment_entry NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects unprotected invoice payments')
                sql('ALTER TABLE billing.payment_entry FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'Payment isolation recovers without restarting')
                sql('ALTER TABLE billing.issued_invoice NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects unprotected invoice originals')
                sql('ALTER TABLE billing.issued_invoice FORCE ROW LEVEL SECURITY')
                from permission_guard_smoke import verify_permission_guard, verify_permission_readiness
                verify_permission_guard(sql, require)
                verify_permission_readiness(sql, lambda: get(base + '/health/ready')[0], require)
                sql('ALTER TABLE identity.account NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness detects missing account row security')
                sql('ALTER TABLE identity.account FORCE ROW LEVEL SECURITY')
                for table, trigger in (('identity.account', 'account_display_name_guard'),
                        ('identity.privacy_receipt', 'privacy_receipt_stamp'),
                        ('identity.privacy_receipt', 'privacy_profile_reset')):
                    sql(f'ALTER TABLE {table} DISABLE TRIGGER {trigger}')
                    try:
                        require(get(base + '/health/ready')[0] == 503, 'Readiness rejects disabled identity name/receipt guard')
                    finally:
                        sql(f'ALTER TABLE {table} ENABLE TRIGGER {trigger}')
                require(get(base + '/health/ready')[0] == 200, 'Identity guard readiness recovers without restart')
                sql('GRANT DELETE ON identity.privacy_receipt TO craftos_host_runtime')
                try:
                    require(get(base + '/health/ready')[0] == 503, 'Readiness rejects broadened privacy receipt grants')
                finally:
                    sql('REVOKE DELETE ON identity.privacy_receipt FROM craftos_host_runtime')
                require(get(base + '/health/ready')[0] == 200, 'Privacy receipt grant readiness recovers')

                require(get(base + '/api/v1/tenants')[0] == 401, 'No tenant data without an authenticated account')
                sql('ALTER TABLE tenancy.membership NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Tenancy requires forced RLS even on the module owner')
                sql('ALTER TABLE tenancy.membership FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'Readiness recovers after restoring forced RLS')
                sql('ALTER TABLE tenancy.company_profile NO FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 503, 'Readiness rejects missing company isolation')
                sql('ALTER TABLE tenancy.company_profile FORCE ROW LEVEL SECURITY')
                require(get(base + '/health/ready')[0] == 200, 'Company isolation recovers without restarting')

                @contextlib.contextmanager
                def hold_writes(staff=None, *, payroll_series=False, project_plan=False, project=False, crm_number_series=False, tenant=None):
                    # Queue the actual HTTP writer, then the reader, in a known order.
                    query = "SELECT count(*) FROM (SELECT id FROM tenancy.tenant FOR UPDATE) rows;"
                    if tenant is not None:
                        if staff is not None or any((payroll_series, project_plan, project, crm_number_series)) or not re.fullmatch(
                                '[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}', tenant):
                            raise ValueError('Expected one exact synthetic tenant UUID')
                        query = f"SELECT count(*) FROM (SELECT id FROM tenancy.tenant WHERE id='{tenant}' FOR UPDATE) rows;"
                    elif staff is not None:
                        if crm_number_series:
                            if payroll_series or project_plan or project or not re.fullmatch('[a-f0-9]{32}/(customer|property)', staff):
                                raise ValueError('Expected one CRM tenant/number type key')
                        elif not re.fullmatch('[a-f0-9]{32}(/[a-f0-9]{32}){1,2}', staff):
                            raise ValueError('Expected a tenant/company or tenant/company/employee key')
                        if (project_plan or project) and staff.count('/') != 1:
                            raise ValueError('Expected a tenant/project key')
                        if payroll_series and (project_plan or project):
                            raise ValueError('Expected one lock namespace')
                        locking = ('craftos.crm.number-series' if crm_number_series else
                                   'payroll.period_receive' if payroll_series else
                                   'craftos.project_plan' if project_plan or project else
                                   'craftos.time_tracking' if staff.count('/') == 2 else 'craftos.personnel')
                        query = f"SELECT 1 FROM pg_advisory_xact_lock(hashtext('{locking}'), hashtext('{staff}'));"
                    with subprocess.Popen(lock_client, env={'PGPASSWORD': bootstrap_password, 'PGCONNECT_TIMEOUT': '5'},
                                          stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as holder:
                        assert holder.stdin is not None and holder.stdout is not None
                        try:
                            holder.stdin.write("BEGIN; SET LOCAL lock_timeout = '3s'; " + query + "\n")
                            holder.stdin.flush()
                            if holder.stdout.readline().strip() != ('2' if staff is None and tenant is None else '1'):
                                raise RuntimeError('Could not hold test lock')
                            yield
                        finally:
                            holder.stdin.close()

                login_values = verify_tenancy(base, accounts, sql, require, hold_writes)
                login_values += verify_account_preparation_host(host, checkout, web_env, accounts, sql, require, log)
                from settings_smoke import verify_settings
                verify_settings(base, accounts, sql, require, host, web_env, checkout, get, browser_process, free_ports)
                from setup_smoke import verify_setup
                verify_setup(base, accounts, sql, require)
                from privacy_smoke import verify_privacy
                login_values += verify_privacy(base, accounts, sql, require)
                from isolation_smoke import verify_isolation
                sites = verify_isolation(base, accounts, sql, require)
                from crm_smoke import verify_customers
                verify_customers(base, accounts, sql, require)
                from addresses_smoke import verify_addresses
                verify_addresses(base, accounts, sql, require)
                from properties_smoke import verify_properties
                verify_properties(base, accounts, sql, require)
                from activities_smoke import verify_activities
                # Reuse both personal portal sessions across the independent tenant fixtures.
                recipients, activity_values = verify_activities(base, accounts, sql, require)
                login_values += activity_values
                from catalog_smoke import verify_catalog
                verify_catalog(base, accounts, sql, require)
                from pricing_smoke import verify_pricing
                verify_pricing(base, accounts, sql, require)
                from assemblies_smoke import verify_assemblies
                verify_assemblies(base, accounts, sql, require)
                verify_ledger(sql)

                @contextlib.contextmanager
                def open_assembly_runtime():
                    args = ['psql', '-X', '-w', '-qAt', '-h', '127.0.0.1', '-p', db_port, '-d', 'craftos',
                            '-U', 'craftos_host_runtime', '-v', 'ON_ERROR_STOP=1']
                    with subprocess.Popen(args, env={'PGPASSWORD': password(state, runtime_file.name),
                            'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'}, stdin=subprocess.PIPE,
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True) as peer:
                        try:
                            yield peer
                        finally:
                            if peer.poll() is None:
                                peer.terminate()
                                peer.wait(timeout=5)

                verify_rr_stale(sql, open_assembly_runtime)
                from assembly_number_rollback_smoke import verify_assembly_rollback
                verify_assembly_rollback(sql, run, ROOT, state, db_port, bootstrap_password,
                                         password(state, runtime_file.name), configuration, env, require)
                from assembly_number_writer_smoke import verify_assembly_number_writer
                from assembly_number_configuration_smoke import verify_assembly_number_configuration
                assembly_number_scope = verify_assembly_number_writer(base, accounts, sql, require)
                verify_assembly_number_configuration(base, accounts, sql, require)
                from search_smoke import verify_search
                verify_search(base, accounts, sql, require)
                from transfers_smoke import verify_transfers
                verify_transfers(base, accounts, sql, require)
                from crm_number_series_smoke import verify_crm_number_series
                crm_number_scope = verify_crm_number_series(base, accounts, sql, require, hold_writes)
                from datanorm_smoke import verify_datanorm
                verify_datanorm(base, accounts, require)
                from calculations_smoke import verify_calculations
                verify_calculations(base, accounts, sql, require)
                from quotes_smoke import verify_quotes
                from draft_rules_smoke import verify_draft_rules
                draft_case = verify_draft_rules(base, accounts, require, recipients[0], sql, hold_writes, browser=browser)
                verify_project_document = verify_quotes(base, accounts, sql, require, recipients,
                    capture=invoice_samples.__setitem__ if invoice_samples is not None else None)
                verify_project_document()
                from gaeb_smoke import verify_gaeb
                verify_gaeb(base, accounts, sql, require,
                            capture=gaeb_samples.__setitem__ if gaeb_samples is not None else None)
                from schedule_smoke import verify_schedule
                verify_schedule(base, accounts, sql, require)
                from inspections_smoke import verify_inspections
                verify_inspections(base, accounts, sql, require)
                from contract_smoke import verify_contracts
                verify_contracts(base, accounts, sql, require, recipients)
                from billing_smoke import verify_billing
                template = verify_billing(base, accounts, sql, require,
                                          capture=invoice_samples.__setitem__ if invoice_samples is not None else None)
                from suppliers_smoke import verify_suppliers
                verify_suppliers(base, accounts, sql, require)
                from purchase_orders_smoke import verify_purchases
                verify_purchases(base, accounts, sql, require)
                from ids_smoke import verify_ids
                ids_values = verify_ids(base, accounts, require)
                from inquiry_smoke import verify_inquiries
                inquiry_values = verify_inquiries(base, accounts, require)
                from trade_smoke import verify_trade
                trade_values = verify_trade(base, accounts, require)
                from inventory_smoke import verify_inventory
                verify_inventory(base, accounts, sql, require)
                from warehouse_smoke import verify_warehouses
                verify_warehouses(base, accounts, sql, require)
                from movement_smoke import verify_movements
                verify_movements(base, accounts, sql, require)
                from picking_smoke import verify_picking
                verify_picking(base, accounts, sql, require)
                from goods_smoke import verify_goods
                verify_goods(base, accounts, sql, require)
                from count_smoke import verify_counts
                verify_counts(base, accounts, sql, require)
                from claim_smoke import verify_claims
                verify_claims(base, accounts, sql, require)
                from employees_smoke import verify_employees
                verify_employees(base, accounts, sql, require)
                from own_times_smoke import verify_own_times
                verify_own_times(base, accounts, sql, require, hold_writes)
                from own_allocations_smoke import verify_own_allocations
                verify_own_allocations(base, accounts, sql, require, hold_writes)
                from assigned_orders import verify_assigned_orders
                login_values += verify_assigned_orders(base, accounts, web_env, require, configuration)
                from time_corrections_smoke import verify_corrections
                verify_corrections(base, accounts, sql, require, hold_writes)
                from time_periods_smoke import verify_periods
                verify_periods(base, accounts, sql, require, hold_writes)
                from period_handoffs_smoke import verify_handoffs
                period_scope, handoff_values = verify_handoffs(base, accounts, sql, require, hold_writes)
                login_values += handoff_values
                from work_models_smoke import verify_work_models
                verify_work_models(base, accounts, sql, require)
                from work_warnings_smoke import verify_work_warnings
                verify_work_warnings(base, accounts, sql, require, hold_writes)
                from calendar_smoke import verify_calendar
                verify_calendar(base, accounts, sql, require)
                from board_smoke import verify_board
                verify_board(base, accounts, sql, require)
                from route_preview_smoke import verify_route_preview
                verify_route_preview(base, accounts, sql, require)
                from resources_smoke import verify_resources
                verify_resources(base, accounts, sql, require)
                from qualification_smoke import verify_qualifications
                verify_qualifications(base, accounts, sql, require)
                from qualification_directory_smoke import verify_qualification_directory
                verify_qualification_directory(base, accounts, sql, require)
                from absence_smoke import verify_absences
                verify_absences(base, accounts, sql, require)
                from matching_smoke import verify_matching
                verify_matching(base, accounts, sql, require, template)
                from refill_smoke import verify_refills
                verify_refills(base, accounts, require)
                from templates_smoke import verify_templates
                verify_templates(base, accounts, sql, require)
                from documents_smoke import verify_documents
                verify_documents(base, accounts, sql, require, web_env['CRAFTOS_CLAMD_SOCKET'])
                from offline_access_smoke import verify_offline_access
                login_values += verify_offline_access(base, accounts, sql, require, hold_writes)
                # This Host shares 20 sign-ins per IP per minute. Let the offline access
                # window expire before attendance (12) and mobile orders (3). Never retry a 429.
                deadline = time.monotonic() + 61
                while (remaining := deadline - time.monotonic()) > 0:
                    time.sleep(remaining)
                from mobile_attendance_claim_smoke import verify_mobile_attendance
                login_values += verify_mobile_attendance(base, accounts, sql, require, hold_writes)
                from versions_smoke import verify_versions
                verify_versions(base, accounts, sql, require, web_env['CRAFTOS_DOCUMENT_PROCESSOR_SOCKET'],
                                web_env['CRAFTOS_CLAMD_SOCKET'])
                from mobile_orders_smoke import verify_mobile_orders
                login_values += verify_mobile_orders(base, accounts, sql, require, hold_writes)
                if providers:
                    from dedicated_calendar_smoke import verify_dedicated_calendars
                    verify_dedicated_calendars(host, web_env, sql, require, browser, free_ports, browser_process)
                if recovery:
                    from recovery_smoke import verify_recovery
                    verify_recovery(checkout, artifacts / 'Web', sql, require, sites, period_scope,
                                    crm_number_scope, assembly_number_scope, client(base, accounts))
                require(get(base + '/api/v1/auth/providers') == (200, b'[]'),
                        'External identities are unavailable without an explicit provider configuration')
                if browser:
                    with tempfile.TemporaryDirectory(prefix='craftos-e2e-accounts-') as browser_dir:
                        for user in ('a', 'b'):
                            shutil.copy(accounts / user, browser_dir)
                        login_values += (draft_case['password'],)
                        fixture = Path(browser_dir) / 'quote.json'
                        fixture.touch(mode=0o600, exist_ok=False)
                        fixture.write_text(json.dumps(draft_case), encoding='utf-8')
                        verify_migrated_browser(host, checkout, web_env, browser_dir, log)
                if providers:
                    from providers_smoke import verify_providers
                    verify_providers(host, web_env, sql, require, browser, free_ports, browser_process, verify_browser)
                if flutter:
                    verify_flutter(env)
                role = 'craftos_host_runtime'
                for statement in ('CREATE TABLE craftos_host.forbidden(id int)',
                                  'SET ROLE craftos_payroll_owner',
                                  'SELECT * FROM payroll.__ef_migrations_history',
                                  'SELECT * FROM time_tracking.period_source',
                                  'UPDATE time_tracking.period_delivery SET version = version',
                                  'DELETE FROM time_tracking.period_projection',
                                  'UPDATE time_tracking.period_attempt SET expires_at = expires_at',
                                  'DELETE FROM time_tracking.period_ack',
                                  'SELECT * FROM time_tracking.period_transfer_seal_pin',
                                  'SELECT * FROM time_tracking.period_transfer_approval_pin',
                                  'SELECT * FROM time_tracking.period_transfer_receipt_pin',
                                  'UPDATE time_tracking.period_transfer_seal_pin SET payload_key=payload_key',
                                  'DELETE FROM time_tracking.period_transfer_approval_pin',
                                  'DELETE FROM time_tracking.period_transfer_receipt_pin',
                                  'SELECT * FROM time_tracking.period_transfer_id',
                                  'SELECT * FROM time_tracking.period_transfer_request',
                                  'SELECT * FROM time_tracking.period_transfer_vote',
                                  'SELECT * FROM time_tracking.period_transfer_recheck_intent',
                                  'SELECT * FROM identity.period_transfer_vote_proof',
                                  'SELECT membership_id FROM personnel.transfer_workplace_head',
                                  'DELETE FROM identity.personal_session_generation',
                                  'DELETE FROM payroll.inbox_position',
                                  'UPDATE payroll.period_receipt SET work = work',
                                  'DELETE FROM projects.inbox_position',
                                  'DELETE FROM projects.period_receipt',
                                  'SET ROLE craftos_personnel_owner',
                                  'SELECT * FROM personnel.__ef_migrations_history',
                                  'UPDATE personnel.employee SET actor_id = actor_id',
                                  'DELETE FROM personnel.employee',
                                  'UPDATE personnel.employee_revision SET actor_id = actor_id',
                                  'DELETE FROM personnel.employee_revision',
                                  'SET ROLE craftos_scheduling_owner',
                                  'SELECT * FROM scheduling.__ef_migrations_history',
                                  'UPDATE scheduling.appointment SET actor_id = actor_id',
                                  'DELETE FROM scheduling.appointment',
                                  'UPDATE scheduling.test_envelope SET actor_id = actor_id',
                                  'DELETE FROM scheduling.test_envelope',
                                  'UPDATE scheduling.resource_pool SET actor_id = actor_id',
                                  'DELETE FROM scheduling.resource_pool',
                                  'UPDATE scheduling.allocation SET actor_id = actor_id',
                                  'DELETE FROM scheduling.allocation',
                                  'UPDATE scheduling.resource_use SET actor_id = actor_id',
                                  'DELETE FROM scheduling.resource_use',
                                  'UPDATE scheduling.weather_report SET actor_id = actor_id',
                                  'DELETE FROM scheduling.weather_report',
                                  'SET ROLE craftos_tenancy_owner',
                                  'SELECT * FROM tenancy.__ef_migrations_history',
                                  'SET ROLE craftos_crm_owner',
                                  'SELECT * FROM crm.__ef_migrations_history',
                                  'SELECT * FROM crm.change_log',
                                  'UPDATE projects.customer_order SET title = title',
                                  'UPDATE projects.order_origin SET revision = revision',
                                  'DELETE FROM projects.order_origin',
                                  'UPDATE projects.order_series SET first = first',
                                  'DELETE FROM projects.number_assignment',
                                  'UPDATE projects.order_letter SET digest = digest',
                                  'UPDATE projects.contract_entry SET content = content',
                                  'UPDATE projects.order_deed SET content = content',
                                  'DELETE FROM portal.order_confirmation',
                                  'SELECT * FROM inventory.__ef_migrations_history',
                                  'SELECT * FROM purchasing.__ef_migrations_history',
                                  'SELECT * FROM billing.__ef_migrations_history',
                                  'UPDATE billing.company_rule SET content = content',
                                  'UPDATE billing.recipient_route SET content = content',
                                  'UPDATE billing.invoice_step SET status = status',
                                  'UPDATE inventory.stock_account SET actor_id = actor_id',
                                  'DELETE FROM inventory.stock_account',
                                  'UPDATE inventory.stock_policy SET actor_id = actor_id',
                                  'DELETE FROM inventory.stock_policy',
                                  'UPDATE inventory.stock_entry SET actor_id = actor_id',
                                  'DELETE FROM inventory.stock_entry',
                                  'UPDATE inventory.warehouse SET actor_id = actor_id',
                                  'DELETE FROM inventory.warehouse',
                                  'UPDATE inventory.storage_location SET actor_id = actor_id',
                                  'DELETE FROM inventory.storage_location',
                                  'UPDATE inventory.storage_bin SET actor_id = actor_id',
                                  'DELETE FROM inventory.storage_bin',
                                  'UPDATE inventory.warehouse_grant SET actor_id = actor_id',
                                  'DELETE FROM inventory.warehouse_grant',
                                  'UPDATE inventory.bin_permit SET actor_id = actor_id',
                                  'DELETE FROM inventory.bin_permit',
                                  'UPDATE inventory.material_safety SET actor_id = actor_id',
                                  'DELETE FROM inventory.material_safety',
                                  'UPDATE inventory.tracking_rule SET actor_id = actor_id',
                                  'DELETE FROM inventory.tracking_rule',
                                  'UPDATE inventory.entry_price SET actor_id = actor_id',
                                  'DELETE FROM inventory.entry_price',
                                  'UPDATE inventory.material_order SET actor_id = actor_id',
                                  'DELETE FROM inventory.material_order',
                                  'UPDATE inventory.material_return SET actor_id = actor_id',
                                  'DELETE FROM inventory.material_return',
                                  'UPDATE inventory.material_hold SET actor_id = actor_id',
                                  'DELETE FROM inventory.material_hold',
                                  'UPDATE inventory.stock_count SET actor_id = actor_id',
                                  'DELETE FROM inventory.stock_count',
                                  'UPDATE purchasing.supplier SET actor_id = actor_id',
                                  'DELETE FROM purchasing.supplier',
                                  'UPDATE purchasing.supplier_revision SET actor_id = actor_id',
                                  'DELETE FROM purchasing.supplier_revision',
                                  'UPDATE purchasing.supplier_review SET actor_id = actor_id',
                                  'DELETE FROM purchasing.supplier_review',
                                  'UPDATE purchasing.supplier_contract SET actor_id = actor_id',
                                  'DELETE FROM purchasing.supplier_contract',
                                  'UPDATE purchasing.authority_level SET actor_id = actor_id',
                                  'DELETE FROM purchasing.authority_level',
                                  'UPDATE purchasing.purchase_demand SET actor_id = actor_id',
                                  'DELETE FROM purchasing.purchase_demand',
                                  'UPDATE purchasing.purchase_order SET actor_id = actor_id',
                                  'DELETE FROM purchasing.purchase_order',
                                  'UPDATE purchasing.purchase_origin SET actor_id = actor_id',
                                  'DELETE FROM purchasing.purchase_origin',
                                  'UPDATE purchasing.purchase_step SET actor_id = actor_id',
                                  'DELETE FROM purchasing.purchase_step',
                                  'UPDATE purchasing.purchase_envelope SET actor_id = actor_id',
                                  'DELETE FROM purchasing.purchase_envelope',
                                  'UPDATE purchasing.delivery_promise SET actor_id = actor_id',
                                  'DELETE FROM purchasing.delivery_promise',
                                  'UPDATE purchasing.goods_receipt SET actor_id = actor_id',
                                  'DELETE FROM purchasing.goods_receipt',
                                  'UPDATE purchasing.goods_decision SET actor_id = actor_id',
                                  'DELETE FROM purchasing.goods_decision',
                                  'UPDATE purchasing.supplier_claim SET actor_id = actor_id',
                                  'DELETE FROM purchasing.supplier_claim',
                                  'UPDATE purchasing.claim_step SET actor_id = actor_id',
                                  'DELETE FROM purchasing.claim_step',
                                  'UPDATE purchasing.invoice_match SET content = content',
                                  'DELETE FROM purchasing.invoice_match',
                                  'UPDATE billing.issued_invoice SET original = original',
                                  'DELETE FROM billing.issued_invoice',
                                  'UPDATE billing.dispatch_attempt SET status = status',
                                  'DELETE FROM billing.test_envelope',
                                  'UPDATE billing.payment_entry SET amount = amount',
                                  'DELETE FROM billing.payment_entry',
                                  'UPDATE billing.electronic_copy SET original = original',
                                  'DELETE FROM billing.electronic_copy',
                                  'UPDATE billing.incoming_invoice SET status = status',
                                  'DELETE FROM billing.incoming_invoice',
                                  'UPDATE billing.purchase_handoff SET digest = digest',
                                  'DELETE FROM billing.purchase_handoff',
                                  'UPDATE billing.payment_activity SET content = content',
                                  'DELETE FROM billing.payment_activity',
                                  'UPDATE sales.cost_policy SET wage = wage',
                                  'DELETE FROM sales.estimate',
                                  'UPDATE sales.calculation SET detail = detail',
                                  'UPDATE sales.quote_revision SET title = title',
                                  'DELETE FROM sales.quote_revision',
                                  'UPDATE sales.quote_release SET reason = reason',
                                  'DELETE FROM sales.quote_release',
                                  'UPDATE sales.quote_decision SET protected_proof = NULL',
                                  'DELETE FROM sales.quote_decision',
                                  'UPDATE sales.gaeb_draft SET content = NULL',
                                  'DELETE FROM sales.gaeb_draft',
                                  'DELETE FROM communication.customer_message',
                                  'UPDATE communication.internal_task SET title = title',
                                  'DELETE FROM communication.task_completion',
                                  'UPDATE portal.case_rating SET score = score',
                                  'UPDATE catalog.product SET number = number',
                                  'UPDATE catalog.price_edition SET amount = amount',
                                  'UPDATE catalog.assembly_part SET quantity = quantity',
                                  'UPDATE catalog.time_sample SET minutes = minutes',
                                  'DELETE FROM catalog.assembly_version',
                                  'UPDATE catalog.pack_unit SET factor = factor',
                                  'DELETE FROM catalog.price_import',
                                  'DELETE FROM catalog.substitute',
                                  'SELECT * FROM catalog.change_log',
                                  'UPDATE documents.article_file SET content = content',
                                  'UPDATE projects.project SET number = number',
                                  'UPDATE projects.project_revision SET content = content',
                                  'UPDATE documents.document_record SET title = title',
                                  'UPDATE documents.file_version SET digest = digest',
                                  'UPDATE documents.form_edition SET body = body',
                                  'UPDATE documents.form_field SET value = value',
                                  'UPDATE documents.search_segment SET content = content',
                                  'DELETE FROM documents.search_segment',
                                  'DELETE FROM documents.form_field',
                                  'UPDATE documents.file_version SET parent_id = parent_id',
                                  'UPDATE documents.recognized_text SET content = content',
                                  'DELETE FROM documents.recognized_text',
                                  'UPDATE documents.file_index SET subject = subject',
                                  'UPDATE documents.review_notice SET due_on = due_on',
                                  'DELETE FROM documents.quarantine',
                                  'UPDATE assets.equipment SET name = name',
                                  'DELETE FROM assets.component_change',
                                  'DELETE FROM crm.conversation_note',
                                  'SELECT * FROM portal.__ef_migrations_history',
                                  'SET ROLE craftos_communication_owner',
                                  'DELETE FROM crm.customer',
                                  'UPDATE crm.contact SET id = id',
                                  'UPDATE crm.customer_merge SET target_id = target_id',
                                  'DELETE FROM crm.import_link',
                                  'SET ROLE craftos_identity_owner',
                                  'SELECT * FROM identity.__ef_migrations_history',
                                  'UPDATE identity.account SET handle = \'invalid\'',
                                  'DELETE FROM identity.account',
                                  'SELECT * FROM identity.account_audit',
                                  'UPDATE tenancy.audit SET revision = 99',
                                  'DELETE FROM tenancy.outbox',
                                  'UPDATE craftos_host.capability SET version=999',
                                  'SELECT * FROM craftos_host.__ef_migrations_history',
                                  'SET ROLE craftos_host_owner'):
                    result = sql(statement, role, allow_error=True)
                    require(result.returncode != 0 and 'permission denied' in result.stderr, f'Runtime denies {statement.split()[0:2]}')
                require(sql('SELECT count(*) FROM identity.personal_session_generation', role).stdout.strip() == '0',
                        'Unscoped runtime cannot list personal session generations')
                # The approved inert bridge checks expose only exact catalog booleans.
                for guard, owner in (('time_tracking.period_transfer_vote_journal_structure_ok()', 'craftos_time_tracking_owner'),
                                     ('time_tracking.period_transfer_vote_journal_grants_ok()', 'craftos_time_tracking_owner'),
                                     ('identity.period_transfer_vote_proof_grants_ok()', 'craftos_identity_owner')):
                    require(sql(f'SELECT {guard}', role).stdout.strip() == 't',
                            'Runtime can call exact metadata-only transfer readiness check')
                    for alter, undo in (
                        (f'REVOKE EXECUTE ON FUNCTION {guard} FROM craftos_host_runtime',
                         f'GRANT EXECUTE ON FUNCTION {guard} TO craftos_host_runtime'),
                        (f'GRANT EXECUTE ON FUNCTION {guard} TO craftos_host_runtime WITH GRANT OPTION',
                         f'REVOKE GRANT OPTION FOR EXECUTE ON FUNCTION {guard} FROM craftos_host_runtime'),
                        (f'GRANT EXECUTE ON FUNCTION {guard} TO PUBLIC',
                         f'REVOKE EXECUTE ON FUNCTION {guard} FROM PUBLIC')):
                        sql(f'SET ROLE {owner}; {alter}; RESET ROLE')
                        try:
                            require(get(base + '/health/ready')[0] == 503, 'Readiness rejects drift in exact transfer check EXECUTE')
                            rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                           capture_output=True, check=False)
                            require(rejected.returncode == 1, 'Bootstrap rejects drift in exact transfer check EXECUTE')
                        finally:
                            sql(f'SET ROLE {owner}; {undo}; RESET ROLE')
                        require(sql(f'SELECT {guard}', role).stdout.strip() == 't'
                                and get(base + '/health/ready')[0] == 200,
                                'Exact runtime boolean readiness recovers with its original grant')
                # The two prerequisite checks retain their existing contract.
                for table, privilege in (('identity.personal_session_generation', 'DELETE'),
                                         ('personnel.transfer_workplace_head', 'SELECT (membership_id)')):
                    sql(f'GRANT {privilege} ON {table} TO craftos_host_runtime')
                    try:
                        require(get(base + '/health/ready')[0] == 503, f'Readiness rejects excess rights on {table}')
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1, f'Bootstrap rejects excess rights on {table}')
                    finally:
                        sql(f'REVOKE {privilege} ON {table} FROM craftos_host_runtime')
                # Existing bootstrap administrator assumes exactly the
                # respective module owner for its strict bootstrap guard checks.
                for table, target, privilege in (
                        ('time_tracking.period_transfer_vote', 'craftos_identity_owner', 'SELECT (vote_id)'),
                        ('time_tracking.period_transfer_recheck_intent', 'craftos_identity_owner', 'REFERENCES (actor_workplace_key)'),
                        ('identity.period_transfer_vote_proof', 'craftos_host_runtime', 'SELECT (vote_id)')):
                    sql(f'GRANT {privilege} ON {table} TO {target}')
                    try:
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1 and get(base + '/health/ready')[0] == 503,
                                'Bootstrap and readiness reject unexpected inert transfer privilege')
                    finally:
                        sql(f'REVOKE {privilege} ON {table} FROM {target}')
                run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env)
                # Actual bootstrap DDL in a single disposable Host DB
                # transaction: rename both watched names without dropping
                # any row, guard, constraint or migration history. A failed
                # bootstrap closes the psql session and rolls the names back.
                # This detects the dual-missing case even when the ordinary
                # runtime check cannot see its former table/guard names.
                bootstrap_contract = (checkout / 'infrastructure/docker/host-roles.sql').read_text()
                for schema, table, guard, message in (
                        ('identity', 'personal_session_generation', 'personal_session_generation_grants_ok',
                         'Existing personal session generation grants differ'),
                        ('personnel', 'transfer_workplace_head', 'transfer_workplace_head_grants_ok',
                         'Existing transfer workplace head grants differ'),
                        ('time_tracking', 'period_transfer_vote', 'period_transfer_vote_journal_grants_ok',
                         'Existing inert transfer journal differs'),
                        ('identity', 'period_transfer_vote_proof', 'period_transfer_vote_proof_grants_ok',
                         'Existing inert transfer proof differs')):
                    drift = sql(f"BEGIN; ALTER TABLE {schema}.{table} RENAME TO qa_missing_{table}; "
                                f"ALTER FUNCTION {schema}.{guard}() RENAME TO qa_missing_{guard};\n"
                                + bootstrap_contract + "\nROLLBACK;", allow_error=True)
                    require(drift.returncode != 0 and message in drift.stderr,
                            'Bootstrap rejects recorded migration even when watched table and guard names are both missing')
                    require(sql(f"SELECT to_regclass('{schema}.{table}') IS NOT NULL "
                                f"AND to_regprocedure('{schema}.{guard}()') IS NOT NULL "
                                f"AND to_regclass('{schema}.qa_missing_{table}') IS NULL "
                                f"AND to_regprocedure('{schema}.qa_missing_{guard}()') IS NULL").stdout.strip() == 't',
                            'Disposable drift rolls back both exact names with no history removal')
                run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env)
                require(sql("SELECT tableowner FROM pg_tables WHERE schemaname='craftos_host' AND tablename='capability'").stdout.strip() == 'craftos_host_owner',
                        'Migrated objects belong to NOLOGIN owner')
                sql('GRANT CREATE ON SCHEMA craftos_host TO craftos_host_runtime')
                require(get(base + '/health/ready') == (503, b'Unhealthy'), 'Overprivileged runtime role makes readiness fail')
                sql('REVOKE CREATE ON SCHEMA craftos_host FROM craftos_host_runtime')
                for table, privilege in (('audit', 'UPDATE (revision)'), ('outbox', 'DELETE'), ('tenant', 'UPDATE (creator_id)'),
                                         ('audit_timeline', 'UPDATE'),
                                         ('company_access', 'UPDATE (user_id)'), ('branch', 'UPDATE (company_id)'),
                                         ('company_module', 'UPDATE (code)'), ('letterhead', 'DELETE'),
                                         ('number_series', 'UPDATE (prefix)'), ('number_edition', 'UPDATE (profile)'),
                                         ('company_document', 'UPDATE (net_amount)'),
                                         ('setup_draft', 'UPDATE (actor_id)'), ('setup_draft', 'DELETE'),
                                         ('department', 'UPDATE (company_id)'), ('team', 'DELETE')):
                    sql(f'GRANT {privilege} ON tenancy.{table} TO craftos_host_runtime')
                    try:
                        require(get(base + '/health/ready')[0] == 503, f'Readiness rejects excess rights on tenancy.{table}')
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1, f'Bootstrap rejects excess rights on tenancy.{table}')
                    finally:
                        sql(f'REVOKE {privilege} ON tenancy.{table} FROM craftos_host_runtime')
                for table, privilege in (('account', 'UPDATE (handle)'), ('account_audit', 'SELECT'),
                                         ('audit_timeline', 'UPDATE'),
                                         ('access_grant', 'UPDATE (user_id)'), ('access_audit', 'SELECT'),
                                         ('privacy_receipt', 'UPDATE (scope)'), ('privacy_hold', 'INSERT'),
                                         ('permission_role', 'UPDATE (id)'), ('member_policy', 'UPDATE (user_id)'),
                                         ('permission_audit', 'SELECT'), ('network_policy', 'INSERT'), ('network_audit', 'SELECT'),
                                         ('second_factor', 'UPDATE (protected_key)'), ('passkey', 'UPDATE (user_id)'),
                                         ('factor_use', 'UPDATE (expires_at)'),
                                         ('login_key', 'UPDATE (user_id)')):
                    sql(f'GRANT {privilege} ON identity.{table} TO craftos_host_runtime')
                    try:
                        require(get(base + '/health/ready')[0] == 503, f'Readiness rejects excess rights on identity.{table}')
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1, f'Bootstrap rejects excess rights on identity.{table}')
                    finally:
                        sql(f'REVOKE {privilege} ON identity.{table} FROM craftos_host_runtime')
                for table, privilege in (('customer', 'UPDATE (request_id)'), ('contact', 'DELETE'),
                                         ('address', 'UPDATE (customer_id)'), ('selected_address', 'UPDATE (kind)'),
                                         ('customer_party', 'UPDATE (role)'),
                                         ('property', 'UPDATE (customer_id)'), ('structure_node', 'UPDATE (parent_id)'),
                                         ('property_assignment', 'UPDATE (since)'),
                                         ('opportunity', 'UPDATE (customer_id)'), ('customer_rate', 'DELETE'),
                                         ('customer_timeline', 'UPDATE (action)'), ('credit_permission', 'UPDATE (id)'),
                                         ('customer_merge', 'UPDATE (target_id)'), ('import_link', 'DELETE'),
                                         ('customer_contact', 'UPDATE (contact_id)'), ('change_log', 'SELECT (subject_id)'),
                                         ('customer_number_claim', 'UPDATE'), ('property_number_claim', 'DELETE'),
                                         ('number_series_edition', 'UPDATE'), ('number_series_floor', 'UPDATE (kind)'),
                                         ('property_create_receipt', 'DELETE')):
                    sql(f'GRANT {privilege} ON crm.{table} TO craftos_host_runtime')
                    try:
                        require(get(base + '/health/ready')[0] == 503, f'Readiness rejects excess rights on crm.{table}')
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1, f'Bootstrap rejects excess rights on crm.{table}')
                    finally:
                        sql(f'REVOKE {privilege} ON crm.{table} FROM craftos_host_runtime')
                sql('ALTER POLICY claim_read ON crm.customer_number_claim USING (false)')
                try:
                    require(get(base + '/health/ready')[0] == 503, 'Readiness rejects semantic drift of existing CRM number claim policy')
                    rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                   capture_output=True, check=False)
                    require(rejected.returncode == 1, 'Bootstrap rejects semantic drift of CRM number claim policy')
                finally:
                    sql('ALTER POLICY claim_read ON crm.customer_number_claim USING (true)')
                require(get(base + '/health/ready') == (200, b'Healthy'), 'CRM number claim policy restored to exact protected definition')
                sql('ALTER POLICY assembly_number_read ON catalog.assembly_number_claim USING (false)')
                try:
                    require(get(base + '/health/ready')[0] == 503, 'Readiness rejects assembly number policy semantic drift')
                    rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                   capture_output=True, check=False)
                    require(rejected.returncode == 1, 'Bootstrap rejects assembly number policy semantic drift')
                finally:
                    sql('ALTER POLICY assembly_number_read ON catalog.assembly_number_claim USING (true)')
                require(get(base + '/health/ready') == (200, b'Healthy'), 'Exact assembly number policy restored')
                for table in ('inventory.stock_account', 'inventory.stock_policy', 'inventory.stock_entry',
                              'inventory.warehouse', 'inventory.storage_location', 'inventory.storage_bin', 'inventory.warehouse_grant', 'inventory.bin_permit', 'inventory.material_safety',
                              'inventory.tracking_rule', 'inventory.entry_price', 'inventory.material_order', 'inventory.material_return', 'inventory.material_hold', 'inventory.stock_count',
                              'personnel.employee', 'personnel.employee_revision',
                              'time_tracking.period_projection', 'time_tracking.period_delivery',
                              'time_tracking.period_attempt', 'time_tracking.period_ack',
                              'time_tracking.period_transfer_seal_pin', 'time_tracking.period_transfer_approval_pin', 'time_tracking.period_transfer_receipt_pin',
                              'payroll.inbox_position', 'payroll.period_receipt',
                              'projects.inbox_position', 'projects.period_receipt',
                              'scheduling.appointment', 'scheduling.test_envelope',
                              'scheduling.resource_pool', 'scheduling.allocation', 'scheduling.resource_use', 'scheduling.weather_report',
                              'scheduling.mobile_order_assignment', 'scheduling.calendar_link', 'scheduling.calendar_outbox',
                              'purchasing.supplier', 'purchasing.supplier_revision', 'purchasing.supplier_review', 'purchasing.supplier_contract', 'purchasing.authority_level', 'purchasing.purchase_demand', 'purchasing.purchase_order', 'purchasing.purchase_origin', 'purchasing.purchase_step', 'purchasing.purchase_envelope', 'purchasing.delivery_promise', 'purchasing.goods_receipt', 'purchasing.goods_decision', 'purchasing.supplier_claim', 'purchasing.claim_step', 'purchasing.invoice_match', 'billing.company_rule', 'billing.recipient_route', 'billing.invoice_step', 'billing.issued_invoice', 'billing.dispatch_attempt', 'billing.test_envelope', 'billing.payment_entry', 'billing.electronic_copy', 'billing.incoming_invoice', 'billing.purchase_handoff', 'billing.payment_activity', 'sales.cost_policy', 'sales.calculation', 'sales.estimate', 'sales.quote_revision', 'sales.quote_release', 'sales.quote_decision', 'sales.gaeb_draft', 'projects.customer_order', 'projects.order_origin', 'projects.order_series', 'projects.number_assignment', 'projects.order_letter', 'projects.contract_entry', 'projects.order_deed', 'communication.customer_message', 'communication.internal_task', 'communication.task_completion',
                              'portal.case_grant', 'portal.case_rating', 'portal.order_confirmation',
                              'catalog.manufacturer', 'catalog.article_group', 'catalog.feature', 'catalog.product',
                              'catalog.feature_value', 'catalog.supplier_number', 'catalog.variant', 'catalog.substitute',
                              'catalog.tracking_label', 'catalog.change_log', 'documents.article_file',
                              'catalog.price_basis', 'catalog.pack_unit', 'catalog.price_import', 'catalog.price_edition',
                              'catalog.assembly_head', 'catalog.assembly_version', 'catalog.assembly_part', 'catalog.time_sample',
                              'catalog.assembly_number_edition', 'catalog.assembly_number_floor', 'catalog.assembly_number_claim', 'catalog.assembly_create_receipt',
                              'projects.project', 'projects.project_revision', 'documents.document_record', 'documents.file_version', 'documents.quarantine', 'documents.file_index', 'documents.review_notice', 'documents.recognized_text',
                              'documents.form_edition', 'documents.form_field', 'documents.search_segment',
                              'assets.equipment', 'assets.spare_position', 'assets.component_change'):
                    sql(f'GRANT DELETE ON {table} TO craftos_host_runtime')
                    try:
                        require(get(base + '/health/ready')[0] == 503, f'Readiness rejects excess rights on {table}')
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1, f'Bootstrap rejects excess rights on {table}')
                    finally:
                        sql(f'REVOKE DELETE ON {table} FROM craftos_host_runtime')
                for table, privilege in (('capability', 'UPDATE (version)'), ('__ef_migrations_history', 'SELECT')):
                    sql(f'GRANT {privilege} ON craftos_host.{table} TO craftos_host_runtime')
                    try:
                        require(get(base + '/health/ready') == (503, b'Unhealthy'),
                                f'Readiness rejects an unexpected {privilege} grant on {table}')
                        rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                       capture_output=True, check=False)
                        require(rejected.returncode == 1, 'Existing unexpected grants cause bootstrap to fail closed')
                    finally:
                        sql(f'REVOKE {privilege} ON craftos_host.{table} FROM craftos_host_runtime')
                sql('CREATE ROLE craftos_test_extra NOLOGIN; '
                    'GRANT USAGE ON SCHEMA craftos_host TO craftos_test_extra; '
                    'GRANT SELECT ON craftos_host.__ef_migrations_history TO craftos_test_extra; '
                    'GRANT craftos_test_extra TO craftos_host_runtime WITH INHERIT FALSE, SET TRUE, ADMIN FALSE')
                try:
                    require(get(base + '/health/ready') == (503, b'Unhealthy'),
                            'Readiness rejects assumable role memberships even without inherited rights')
                    rejected = run([sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')], env=env,
                                   capture_output=True, check=False)
                    require(rejected.returncode == 1, 'Bootstrap also rejects unexpected role memberships')
                finally:
                    sql('REVOKE craftos_test_extra FROM craftos_host_runtime')
                require(get(base + '/health/ready') == (200, b'Healthy'), 'Readiness recovers when the unexpected membership is revoked')
                sql("UPDATE craftos_host.capability SET version=2 WHERE key='foundation'")
                require(get(base + '/health/ready') == (503, b'Unhealthy') and get(base + '/health/live') == (200, b'Healthy'),
                        'Incompatible schema is unhealthy without affecting liveness')
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait(timeout=5)
        log.seek(0)
        text = log.read()
        require(all((accounts / user).read_text().strip() not in text for user in ('a', 'b')) and
                'Musterbetrieb' not in text, 'Host log excludes account credentials and tenant names')
        require(all(value not in text for value in ('Muster Zentrale', 'Abrechnung Halle Nord', 'DE79000000001234567890',
                                                  '04011000-1234512345-06', 'rechnung@example.invalid',
                                                  'BANK-TEST-', 'bank-test-', 'Abschnitt-Privat',
                                                  'UStTG-AB-463', 'Prüfgrund-4321', 'Steuerliste-A40',
                                                  'Korrekturbeleg-431 intern')),
                'Host log excludes invoice text, account details, routing IDs and recipient information')
        require(all(value not in text for value in trade_values),
                'Host log excludes trade tickets, tenant, purchase reference and product details')
        require(all(value not in text for value in inquiry_values),
                'Host log excludes the inquiry tenant, supplier article and quote reference')
        require(all(value not in text for value in ids_values),
                'Host log excludes the IDS callback token, tenant name and cart notice')
        require(all(value not in text for value in login_values),
                'Host log excludes test passwords, activation codes, sessions and API values')
        require(f'Content root path: {host.parent}' in text, 'Host loads its artifact configuration from a different working directory')
        require(all(value not in text for value in (bootstrap_password, password(state, runtime_file.name), password(state, migration_file.name))),
                'No database secret in Host log')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--configuration', default='Release', choices=('Debug', 'Release'))
    parser.add_argument('--browser', action='store_true', help='Exercise the built React app in Chromium')
    parser.add_argument('--providers', action='store_true', help='Exercise local OpenID Connect, SAML and LDAPS providers')
    parser.add_argument('--recovery', action='store_true', help='Exercise encrypted backup and isolated disaster recovery')
    parser.add_argument('--flutter', action='store_true', help='Run the Flutter client against the migrated host')
    parser.add_argument('--invoice-samples', type=Path, help='Write only synthetic test invoices to a new directory')
    parser.add_argument('--gaeb-samples', type=Path, help='Write only synthetic GAEB exports to a new directory')
    args = parser.parse_args()
    invoices = {} if args.invoice_samples else None
    schedules = {} if args.gaeb_samples else None
    targets = [directory.resolve() for directory in (args.gaeb_samples, args.invoice_samples) if directory]
    if len(set(targets)) != len(targets) or any(t.exists() for t in targets):
        parser.error('Choose separate new directories for synthetic samples.')
    if args.recovery:
        run([sys.executable, '-I', '-B', str(ROOT / 'tests/integration/test_tenant_m36.py')])
    if args.browser:
        from local_lab_smoke import verify_lab
        verify_lab()
    # Both programs live under different project folders, not a shared output directory.
    with tempfile.TemporaryDirectory(prefix='craftos-host-smoke-') as name:
        checkout = Path(name).resolve()
        for name in ('tools/dev.py', 'tools/dev_accounts.py', 'tools/bootstrap_host_db.py', 'infrastructure/docker/compose.dev.yaml',
                     'infrastructure/docker/host-roles.sql'):
            target = checkout / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / name, target)
        artifacts = checkout / 'artifacts'
        for project in ('Web', 'Migrator'):
            shutil.copytree(ROOT / 'src/Host' / project / 'bin' / args.configuration / 'net10.0', artifacts / project)
        project = 'craftos-dev-' + hashlib.sha256(os.fsencode(checkout)).hexdigest()[:16]
        keys = ('CRAFTOS_POSTGRES_PORT', 'CRAFTOS_VALKEY_PORT', 'CRAFTOS_S3_PORT', 'CRAFTOS_HTTP_TEST_PORT')
        if args.browser:
            keys += ('CRAFTOS_E2E_WEB_PORT',)
        env = os.environ | dict(zip(keys, map(str, free_ports(len(keys)))))
        cli = [sys.executable, '-B', str(checkout / 'tools/dev.py')]
        try:
            run([*cli, 'up'], env=env)
            bootstrap = [sys.executable, '-B', str(checkout / 'tools/bootstrap_host_db.py')]
            run(bootstrap, env=env)
            snapshots = {(checkout / '.craftos-dev' / name): (checkout / '.craftos-dev' / name).read_bytes()
                         for name in ('host-runtime.conn', 'host-migration.conn')}
            container = run(['podman', 'ps', '-q', '--filter', f'label=com.docker.compose.project={project}',
                             '--filter', 'label=com.docker.compose.service=postgres'], capture_output=True).stdout.strip()
            require(bool(container) and '\n' not in container, 'Resolved the disposable PostgreSQL container')
            db_admin = ['podman', 'exec', '--user', 'postgres', container, 'psql', '-X', '-qAt', '-w',
                        '-v', 'ON_ERROR_STOP=1', '-U', 'postgres', '-d', 'craftos', '-c']
            run([*db_admin, 'ALTER ROLE postgres IN DATABASE craftos SET log_min_duration_statement = 0'])
            require(run([*db_admin, 'SHOW log_min_duration_statement'], capture_output=True).stdout.strip() == '0',
                    'Server statement-duration logging is enabled for the bootstrap login')
            with tempfile.TemporaryDirectory(dir=checkout) as capture:
                # Exercise the real bootstrap with normal local execution, but observe
                # the data piped to psql through a narrowly scoped test shim.
                bindir = Path(capture)
                real_podman = shutil.which('podman')
                if not real_podman:
                    raise RuntimeError('Podman is unavailable')
                shim = bindir / 'podman'
                shim.write_text(f'#!{sys.executable}\n'
                                'import pathlib, subprocess, sys\n'
                                'args = sys.argv[1:]\n'
                                'if args[1:3] == ["exec", "-i"]:\n'
                                '    data = sys.stdin.buffer.read()\n'
                                f'    pathlib.Path({str(bindir / "sql")!r}).write_bytes(data)\n'
                                f'    sys.exit(subprocess.run([{real_podman!r}, *args], input=data).returncode)\n'
                                f'sys.exit(subprocess.run([{real_podman!r}, *args]).returncode)\n')
                shim.chmod(0o700)
                run(bootstrap, env=env | {'PATH': f'{bindir}{os.pathsep}{env.get("PATH", "")}'})
                sql_sent = (bindir / 'sql').read_text()
                keys = [password(checkout / '.craftos-dev', name) for name in ('host-runtime.conn', 'host-migration.conn')]
                require('SCRAM-SHA-256$' in sql_sent and all(key not in sql_sent for key in keys),
                        'Bootstrap passes SCRAM verifiers, not cleartext passwords, to PostgreSQL')
                server_logs = run(['podman', 'logs', container], capture_output=True)
                server_text = server_logs.stdout + server_logs.stderr
                require('statement: SHOW log_min_duration_statement' in server_text
                        and all(key not in server_text for key in keys)
                        and 'PASSWORD \'SCRAM-SHA-256$' not in server_text,
                        'PostgreSQL duration logging exposes neither passwords nor bootstrap verifiers')
            run([*db_admin, 'ALTER ROLE postgres IN DATABASE craftos RESET log_min_duration_statement'])
            require(all(path.read_bytes() == value and path.stat().st_mode & 0o777 == 0o600 for path, value in snapshots.items()),
                    'Local bootstrap preserves separate private connection files')
            from document_scanner import scanner
            from document_processor import processor
            with scanner(checkout, env) as scan, processor() as processing:
                verify(checkout, artifacts, env | scan | processing, configuration=args.configuration,
                       browser=args.browser, flutter=args.flutter,
                       providers=args.providers, recovery=args.recovery, invoice_samples=invoices, gaeb_samples=schedules)
            for directory, samples in ((args.invoice_samples, invoices), (args.gaeb_samples, schedules)):
                if directory is None:
                    continue
                directory.mkdir(mode=0o700)
                for filename, content in samples.items():
                    with (directory / filename).open('xb') as sample:
                        sample.write(content)
        finally:
            test_error = sys.exc_info()[1]
            try:
                run([*cli, 'down'], env=env)
                labels = ['--filter', f'label=com.docker.compose.project={project}']
                volumes = run(['podman', 'volume', 'ls', '-q', *labels], capture_output=True).stdout.splitlines()
                if not set(volumes) <= {f'{project}_pgdata', f'{project}_s3data'}:
                    raise RuntimeError('Unexpected volumes; no data deleted')
                if volumes:
                    run(['podman', 'volume', 'rm', *volumes])
                require(not run(['podman', 'volume', 'ls', '-q', *labels], capture_output=True).stdout.strip(),
                        'Disposable integration volumes removed')
            except Exception as cleanup_error:
                print(f'Cleanup for {project} failed: {cleanup_error}', file=sys.stderr)
                if test_error is None:
                    raise


if __name__ == '__main__':
    main()
