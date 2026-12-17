"""Exercise configured identity providers over loopback, without external traffic or real accounts."""
import contextlib
from http.client import HTTPConnection
from http.cookies import SimpleCookie
import json
import os
from pathlib import Path
import signal
import subprocess
import tempfile
import time
from urllib.parse import urlencode

from provider_directory import directory
from provider_keys import ProviderKeys
from provider_sso import TestIssuers, serve


def check_sign_in(port, origin, issuers, user, password, require):
    issued = []

    def request(path, data=None, *, expected=200, cookie=None, form=False, source=origin, session=None):
        headers = {'Origin': source}
        if cookie:
            headers['Cookie'] = cookie
        if session:
            headers['Authorization'] = 'Bearer ' + session
        body = None
        if data is not None:
            headers['Content-Type'] = 'application/x-www-form-urlencoded' if form else 'application/json'
            body = (urlencode(data) if form else json.dumps(data)).encode()
        with contextlib.closing(HTTPConnection('127.0.0.1', port, timeout=12)) as client:
            client.request('GET' if data is None else 'POST', '/api/v1/' + path, body=body, headers=headers)
            response = client.getresponse()
            raw = response.read()
            if response.status != expected or response.getheader('Cache-Control') != 'no-store':
                raise RuntimeError(f'{path} expected {expected}, got {response.status}')
            cookies = SimpleCookie()
            for item in response.headers.get_all('Set-Cookie') or []:
                cookies.load(item)
            return json.loads(raw) if raw and expected == 200 else None, cookies, response.getheader('Location')

    def check_session(result, kind):
        issued.append(result['access'])
        profile, _, _ = request('users/me', session=result['access'])
        require(profile['account']['id'] == user and not profile['canManageUsers'],
                f'{kind} creates a personal session for the mapped account without administrative attributes')

    options, _, _ = request('auth/providers')
    require([option['kind'] for option in options] == ['oidc', 'saml', 'ldap', 'ad']
            and all(set(option) == {'id', 'kind', 'name'} for option in options),
            'Provider discovery exposes only the intended choices')
    request('auth/sso/start', {'provider': 'unknown'}, expected=401)
    for kind in ('ldap', 'ad'):
        data = {'provider': kind, 'login': 'aktiv.' + kind, 'password': password, 'device': 'Test'}
        request('auth/directory', data | {'password': ''}, expected=401)
        request('auth/directory', data | {'login': 'gesperrt.' + kind}, expected=401)
        result, _, _ = request('auth/directory', data)
        check_session(result, kind)

    for kind, cases in (('oidc', ('iss', 'aud', 'sub', 'nonce', 'other-key')),
                        ('saml', ('unsigned', 'expired', 'unrelated', 'other-key'))):
        for mode in ('ok', *cases):
            start, cookies, _ = request('auth/sso/start', {'provider': kind})
            auth = cookies['__Host-craftos-correlation']
            if not auth['secure'] or not auth['httponly'] or auth['samesite'].lower() != 'none':
                raise RuntimeError('Missing browser correlation constraints')
            correlation = auth.key + '=' + auth.value
            fields = issuers.respond(start['url'], mode)
            callback = 'auth/sso/return/' + kind
            if mode != 'ok':
                request(callback, fields, form=True, cookie=correlation, source=issuers.front, expected=401)
                continue
            request(callback, fields, form=True, source=issuers.front, expected=401)
            _, cookies, redirect = request(callback, fields, form=True, cookie=correlation, source=issuers.front, expected=302)
            ticket = cookies['__Host-craftos-pending']
            require(redirect == origin + '/mandanten#sso' and ticket['secure'] and ticket['httponly']
                    and ticket['samesite'].lower() == 'strict', f'{kind} returns only a short-lived HttpOnly handoff')
            payload = {'device': 'Werkstatt'}
            token = ticket.key + '=' + ticket.value
            result, _, _ = request('auth/sso/finish', payload, cookie=token)
            check_session(result, kind)
            request('auth/sso/finish', payload, cookie=token, expected=401)
            if kind == 'saml':
                request(callback, fields, form=True, cookie=correlation, source=issuers.front, expected=401)
            issued.extend([ticket.value, auth.value])
    return issued


def verify_providers(host, web_env, sql, require, browser, free_ports, browser_process, verify_browser):
    ports = free_ports(5)
    api, web, front, back, ldap = ports
    origin = f'http://localhost:{web}'
    ids = sql("SELECT id FROM identity.account WHERE handle IN ('faktor.test','betrieb.test') ORDER BY handle DESC").stdout.splitlines()
    require(len(ids) == 2, 'Configured test providers target existing platform accounts')
    directory_root = os.getenv('CRAFTOS_TEST_PROVIDER_DIR')
    with tempfile.TemporaryDirectory(prefix='craftos-idp-', dir=directory_root) as name, contextlib.ExitStack() as cleanup:
        root = Path(name)
        keys = ProviderKeys(root, front)
        directories, password = cleanup.enter_context(directory(root, keys, ldap, ids, browser_process))
        issuer = TestIssuers(keys, origin, front, back, ids[0])
        cleanup.enter_context(serve(issuer, front, back))
        config = root / 'providers.json'
        config.write_text(json.dumps({'origin': origin, 'providers': issuer.options + directories}), encoding='utf8')
        config.chmod(0o600)
        env = web_env | {'HOME': str(root), 'SSL_CERT_FILE': str(keys.ca), 'CRAFTOS_EXTERNAL_PROVIDERS_FILE': str(config),
                         'CRAFTOS_HTTP_TEST_PORT': str(api), 'CRAFTOS_E2E_WEB_PORT': str(web)}
        env.pop('CRAFTOS_DEV_ACCOUNTS', None)
        for changes in ({'tokenEndpoint': 'http://127.0.0.1/token'}, {'id': 'ldap'}):
            invalid = [issuer.options[0] | changes, *directories]
            config.write_text(json.dumps({'origin': origin, 'providers': invalid}), encoding='utf8')
            rejected = subprocess.run(['dotnet', str(host), '--urls', f'http://127.0.0.1:{api}'], env=env, cwd=root,
                                      text=True, capture_output=True, timeout=10)
            require(rejected.returncode == 1 and 'invalid private external provider configuration' in rejected.stderr
                    and issuer.secret not in rejected.stderr + rejected.stdout,
                    'Host rejects invalid provider configuration without logging credentials')
        config.write_text(json.dumps({'origin': origin, 'providers': issuer.options + directories}), encoding='utf8')
        with (root / 'provider.log').open('w+') as log:
            with browser_process(['dotnet', str(host), '--urls', f'http://127.0.0.1:{api}'], interrupt=signal.SIGTERM,
                                 env=env, cwd=root, stdout=log, stderr=subprocess.STDOUT) as process:
                for _ in range(60):
                    if process.poll() is not None:
                        raise RuntimeError('Provider test host stopped')
                    try:
                        with contextlib.closing(HTTPConnection('127.0.0.1', api, timeout=2)) as channel:
                            channel.request('GET', '/health/ready')
                            if channel.getresponse().status == 200:
                                break
                    except OSError:
                        pass
                    time.sleep(.2)
                else:
                    raise RuntimeError('Provider host unavailable')
                values = check_sign_in(api, origin, issuer, ids[0], password, require)
                actions = sql("SELECT action FROM identity.access_audit WHERE action LIKE 'external.%' ORDER BY action").stdout.splitlines()
                require(actions == ['external.ad', 'external.ldap', 'external.oidc', 'external.saml'],
                        'Disabled directory accounts and invalid external confirmations create no extra login events')
                if browser:
                    inputs = root / 'browser'
                    inputs.mkdir(mode=0o700)
                    (inputs / 'directory').write_text(password, encoding='utf8')
                    verify_browser('providers', env, inputs)
            log.seek(0)
            output = log.read()
            require(all(v not in output for v in [password, *values, *issuer.sensitive]),
                    'Host log excludes directory passwords, codes, SAML messages, identity tokens, tickets and sessions')
