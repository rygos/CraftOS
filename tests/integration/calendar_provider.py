"""Two local HTTPS authorities with independent credentials, consent, pagination and event stores."""
import contextlib
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import re
import secrets
import ssl
from threading import Event, Thread
from urllib.parse import parse_qs, quote, unquote, urlencode, urlsplit
from http.client import HTTPSConnection
from uuid import UUID, uuid4

from provider_keys import b64, url64


def parameters(raw):
    values = parse_qs(raw, keep_blank_values=True, strict_parsing=True)
    assert all(len(items) == 1 and items[0] for items in values.values())
    return {name: items[0] for name, items in values.items()}


def identifier():
    return secrets.token_urlsafe(32)


class Provider:
    def __init__(self, google, shop, web, port):
        self.google = google
        self.port = port
        self.name = 'google' if google else 'outlook'
        self.origin = f'http://127.0.0.1:{web}'
        self.redirect = f'{self.origin}/calendar-{self.name}.html'
        self.calendar = identifier() + ('@group.calendar.google.com' if google else '=')
        directory = str(uuid4())
        self.profile = {
            'tenant': shop.root[1:], 'company': shop.company, 'owner': shop.call('a')['userId'],
            'connection': str(uuid4()), 'calendarId': self.calendar, 'provider': self.name,
            'origin': self.origin, 'clientSecret': identifier(), 'syntheticPort': port,
            'key': b64(secrets.token_bytes(32)),
            'clientId': identifier() + '.apps.googleusercontent.com' if google else str(uuid4())}
        if google:
            self.authority = '/accounts.google.com/o/oauth2/v2/auth'
            self.token = '/oauth2.googleapis.com/token'
            self.resource = '/www.googleapis.com/calendar/v3/calendars/' + self.calendar
            self.scope = 'https://www.googleapis.com/auth/calendar.app.created'
            self.fields = 'id,etag,status,start,end,transparency'
        else:
            self.profile['directory'] = directory
            self.authority = f'/login.microsoftonline.com/{directory}/oauth2/v2.0/authorize'
            self.token = f'/login.microsoftonline.com/{directory}/oauth2/v2.0/token'
            self.resource = '/graph.microsoft.com/v1.0/me/calendars/' + self.calendar
            self.scope = 'https://graph.microsoft.com/Calendars.ReadWrite offline_access'
            self.fields = 'id,changeKey,start,end,isCancelled,showAs,transactionId'
        self.codes, self.events = {}, {}
        self.posts = self.refreshes = self.pages = self.calls = 0
        self.access = self.refresh = None
        self.sensitive = [self.profile['clientSecret'], self.profile['key'], self.calendar]
        self.mode = ''
        self.started, self.resume = Event(), Event()
        self.stalled, self.finish = Event(), Event()
        self.before_second_page = None

    def authorize(self, url, ca):
        address = urlsplit(url)
        assert address.scheme == 'https' and address.netloc == f'127.0.0.1:{self.port}'
        assert address.path == self.authority
        with contextlib.closing(HTTPSConnection('127.0.0.1', self.port, timeout=4,
                                               context=ssl.create_default_context(cafile=str(ca)))) as client:
            client.request('GET', address.path + '?' + address.query)
            response = client.getresponse()
            assert response.status == 302
            location = response.getheader('Location')
            assert location.startswith(self.redirect + '?')
            return parameters(urlsplit(location).query)

    def issue(self, query):
        challenge, state = query.pop('code_challenge'), query.pop('state')
        assert all(re.fullmatch('[A-Za-z0-9_-]{43}', value) for value in (challenge, state))
        expected = dict(response_type='code', prompt='consent', scope=self.scope,
                        code_challenge_method='S256', redirect_uri=self.redirect, client_id=self.profile['clientId'])
        if self.google:
            expected.update(access_type='offline', include_granted_scopes='false')
        assert query == expected
        code = identifier()
        self.sensitive.extend([code, state])
        self.codes[code] = challenge
        return 302, self.redirect + '?' + urlencode(dict(state=state, code=code))

    def tokens(self, form):
        assert form.pop('client_id') == self.profile['clientId'] and form.pop('client_secret') == self.profile['clientSecret']
        if form.pop('grant_type') == 'authorization_code':
            verifier = form.pop('code_verifier')
            self.sensitive.append(verifier)
            assert self.codes.pop(form.pop('code')) == url64(hashlib.sha256(verifier.encode('ascii')).digest())
            assert form == {'redirect_uri': self.redirect}
        else:
            self.refreshes += 1
            assert form.pop('refresh_token') == self.refresh and form == ({} if self.google else {'scope': self.scope})
            if self.mode == 'expired':
                return 400, {'error': 'invalid_grant'}
        self.access, self.refresh = identifier(), identifier()
        self.sensitive.extend([self.access, self.refresh])
        scope = self.scope if self.google else 'Calendars.ReadWrite'
        if self.mode == 'scope':
            scope += ' Calendars.ReadWrite.Shared'
        return 200, dict(access_token=self.access, refresh_token=self.refresh, token_type='Bearer', scope=scope,
                         expires_in=30 if self.mode == 'short' else 3600)

    def stamp(self, value):
        return {'dateTime': value + ('Z' if self.google else ''), 'timeZone': 'UTC'}

    def version(self):
        return {'etag': '"' + identifier() + '"'} if self.google else {'changeKey': identifier()}

    def event(self, key, start, end, *, cancelled=False, free=False):
        result = dict(id=key, start=self.stamp(start), end=self.stamp(end)) | self.version()
        if self.google:
            result.update(status='cancelled' if cancelled else 'confirmed', transparency='transparent' if free else 'opaque')
        else:
            result.update(isCancelled=cancelled, showAs='free' if free else 'busy')
        self.events[key] = result
        return result

    def create(self, data, query):
        self.posts += 1
        if self.google:
            assert query == {'sendUpdates': 'none', 'fields': self.fields}
            assert data.pop('summary') == 'CraftOS Test' and data.pop('reminders') == {'useDefault': False}
            key = data.pop('id')
            assert re.fullmatch('c[0-9a-f]{32}', key)
        else:
            assert query == {} and data.pop('subject') == 'CraftOS Test' and data.pop('isReminderOn') is False
            transaction = data.pop('transactionId')
            assert str(UUID(transaction)) == transaction
            key = identifier() + '='
        assert set(data) == {'start', 'end'}
        for value in data.values():
            assert set(value) == {'dateTime', 'timeZone'}
            assert value['timeZone'] == ('Europe/Berlin' if self.google else 'UTC')
            assert re.fullmatch(r'2031-05-\d\dT\d\d:\d\d:00' + ('Z' if self.google else ''), value['dateTime'])
        assert key not in self.events
        item = self.event(key, data['start']['dateTime'][:19], data['end']['dateTime'][:19])
        if not self.google:
            item['transactionId'] = transaction
        if self.mode == 'delay':
            self.started.set()
            assert self.resume.wait(8)
        return (0, None) if self.mode == 'lost' else (201, item)

    def page(self, query, path):
        self.pages += 1
        if self.google:
            start, end = query.pop('timeMin'), query.pop('timeMax')
            cursor = query.pop('pageToken', None)
            assert cursor in (None, 'next+/=')
            assert query == dict(singleEvents='true', showDeleted='true', maxResults='128', timeZone='UTC',
                                 fields='nextPageToken,items(' + self.fields + ')')
            items, prop, next_page = 'items', 'nextPageToken', 'next+/='
        else:
            start, end = query.pop('startDateTime'), query.pop('endDateTime')
            cursor = query.pop('$skip', None)
            assert cursor in (None, '1')
            assert query == {'$select': self.fields, '$top': '128'}
            items, prop = 'value', '@odata.nextLink'
            next_page = 'https:/' + path.split('&$skip=')[0] + '&$skip=1'
            if self.mode == 'foreign':
                next_page = next_page.replace('graph.microsoft.com', 'wrong.invalid')
            if self.mode == 'target':
                next_page = next_page.replace(quote(self.calendar, safe=''), 'different')
        assert start.endswith('Z') and end.endswith('Z') and start < end
        if cursor and self.before_second_page:
            self.before_second_page()
        # The first page may be empty. Only the complete view is meaningful.
        if not cursor or self.mode == 'cycle':
            return 200, {items: [], prop: next_page}
        if self.mode == 'incomplete':
            return 503, {}
        if self.mode == 'stall':
            self.stalled.set()
            assert self.finish.wait(15)
            return 0, None
        rows = [r for r in self.events.values() if
                r['start']['dateTime'][:19] < end[:19] and r['end']['dateTime'][:19] > start[:19]]
        return 200, {items: rows}

    def dispatch(self, method, path, headers, body):
        self.calls += 1
        target = urlsplit(path)
        location = unquote(target.path)
        query = parameters(target.query)
        if location == self.authority:
            assert method == 'GET' and 'Authorization' not in headers
            return self.issue(query)
        assert all(key not in headers for key in ('Cookie', 'Referer', 'traceparent', 'baggage'))
        if location == self.token:
            assert method == 'POST' and not query and 'Authorization' not in headers
            assert headers.get_content_type() == 'application/x-www-form-urlencoded'
            return self.tokens(parameters(body.decode()))
        assert self.access and headers.get('Authorization') == 'Bearer ' + self.access
        if not self.google:
            assert headers.get('Prefer') == 'IdType="ImmutableId", outlook.timezone="UTC"'
        if location == self.resource:
            assert method == 'GET'
            if self.mode == 'redirect':
                return 302, f'https://127.0.0.1:{self.port}/forbidden'
            if self.mode == 'denied':
                return 401, {}
            if self.google:
                assert query == {'fields': 'id,summary,timeZone'}
                return 200, dict(id=self.calendar, summary='Other' if self.mode == 'wrong' else 'CraftOS Test', timeZone='UTC')
            assert query == {'$select': 'id,name,canEdit,isDefaultCalendar'}
            return 200, dict(id=self.calendar, name='CraftOS Test', canEdit=True, isDefaultCalendar=self.mode == 'wrong')
        if method == 'POST':
            assert location == self.resource + '/events' and headers.get_content_type() == 'application/json'
            return self.create(json.loads(body), query)
        assert method == 'GET'
        if location == self.resource + ('/events' if self.google else '/calendarView'):
            return self.page(query, path)
        assert location.startswith(self.resource + '/events/') and query == {
            'fields' if self.google else '$select': self.fields}
        event = self.events.get(location.split('/')[-1])
        return (200, event) if event else (404, {})


@contextlib.contextmanager
def serve(keys, port, providers):
    errors = []

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def do_GET(self):
            try:
                provider = next(p for p in providers if self.path.startswith(
                    ('/accounts.google.com/', '/www.googleapis.com/', '/oauth2.googleapis.com/') if p.google else
                    ('/login.microsoftonline.com/', '/graph.microsoft.com/')))
                size = int(self.headers.get('Content-Length', '0'))
                assert 0 <= size <= 16384
                status, result = provider.dispatch(self.command, self.path, self.headers, self.rfile.read(size))
            except Exception as error:
                trace = error.__traceback__
                while trace.tb_next is not None:
                    trace = trace.tb_next
                errors.append((type(error).__name__, trace.tb_lineno))
                status, result = 400, {}
            if not status:
                self.close_connection = True
                return
            self.send_response(status)
            if status == 302:
                self.send_header('Location', result)
                data = b''
            else:
                self.send_header('Content-Type', 'application/json')
                data = json.dumps(result).encode()
            self.send_header('Content-Length', str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        do_POST = do_GET

    with ThreadingHTTPServer(('127.0.0.1', port), Handler) as server:
        server.socket = keys.ssl.wrap_socket(server.socket, server_side=True)
        worker = Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            yield
        finally:
            server.shutdown()
            worker.join(timeout=5)
            if errors:
                raise RuntimeError(f'Unexpected calendar provider request at {errors[0]}')
