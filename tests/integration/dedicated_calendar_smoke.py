"""Exercise the actual Scheduling API, PostgreSQL and two TLS providers on loopback only."""
from concurrent.futures import ThreadPoolExecutor
import contextlib
from http.client import HTTPConnection
import json
from pathlib import Path
import secrets
import signal
import subprocess
import tempfile
import time
from uuid import uuid4

from calendar_provider import Provider, b64, identifier, serve
from provider_keys import ProviderKeys
from schedule_fixture import Schedule


DAY = '2031-05-05'


def verify_dedicated_calendars(host, web_env, sql, require, browser, free_ports, browser_process):
    api, web, port = free_ports(3)
    base = f'http://127.0.0.1:{api}'
    accounts = Path(web_env['CRAFTOS_DEV_ACCOUNTS']).parent
    with tempfile.TemporaryDirectory(prefix='craftos-calendars-') as name:
        root = Path(name)
        keys = ProviderKeys(root, port)
        private = root / 'private'
        private.mkdir(mode=0o700)
        config = private / 'profiles.json'
        log = root / 'service.log'
        env = web_env | {'HOME': name, 'SSL_CERT_FILE': str(keys.ca), 'CRAFTOS_HTTP_TEST_PORT': str(api),
                         'DOTNET_ENVIRONMENT': 'Development', 'ASPNETCORE_ENVIRONMENT': 'Development',
                         'CRAFTOS_DEDICATED_CALENDARS_FILE': str(config)}

        @contextlib.contextmanager
        def start(**changes):
            with log.open('a') as output, browser_process(
                    ['dotnet', str(host), '--urls', base], cwd=root, interrupt=signal.SIGTERM,
                    env=env | changes, stdout=output, stderr=subprocess.STDOUT) as process:
                for _ in range(120):
                    if process.poll() is not None:
                        raise RuntimeError('Test calendar host stopped')
                    try:
                        with contextlib.closing(HTTPConnection('127.0.0.1', api, timeout=3)) as client:
                            client.request('GET', '/health/ready')
                            if client.getresponse().status == 200:
                                break
                    except OSError:
                        pass
                    time.sleep(.2)
                else:
                    raise RuntimeError('Test calendar host unavailable')
                yield

        with start(CRAFTOS_DEDICATED_CALENDARS_FILE=''):
            with contextlib.closing(HTTPConnection('127.0.0.1', api, timeout=10)) as client:
                client.request('GET', '/openapi/v1.json')
                paths = json.loads(client.getresponse().read())['paths']
                endpoint = '/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/test-calendars'
                require('get' in paths[endpoint] and all('post' in paths[endpoint + '/{provider}/' + action]
                        for action in ('authorize', 'complete', 'release', 'send/{ticket}', 'poll', 'review', 'revoke')),
                        'OpenAPI separates approval, delivery, lookup, review and disconnection')
            shop = Schedule(base, accounts, 'Kalenderlabor')
            path = shop.workshop + '/test-calendars'
            require(not shop.call('a', path) and 'testCalendars' not in shop.call('a', shop.planning + '/access'),
                    'No provider or login available without a private test configuration')
            google, outlook = providers = [Provider(flag, shop, web, port) for flag in (True, False)]
            shop.allow('scheduling.company.read', 'scheduling.company.edit', 'scheduling.personal.read',
                       'scheduling.personal.edit')
            confirmed = shop.plan('Lokaler Prüfvermerk', DAY, status='confirmed')
            first, pending, shifted, late, control = [
                shop.book(confirmed | {'at': f'{hour:02d}:00'})[0] for hour in (9, 10, 11, 12, 13)]
            if browser:
                shop.book(confirmed | {'at': '17:00', 'title': 'Testfenster'})
            protected = [
                shop.book(confirmed | {'status': 'planned'})[0],
                shop.book(confirmed | {'at': '14:00'}, count=2)[0],
                shop.book(confirmed | {'employeeId': shop.lead['id'], 'at': '15:00'})[0],
                shop.book(confirmed | {'employeeId': shop.lead['id'], 'at': '16:00', 'private': True}, account='b')[0],
                shop.book(confirmed | {'channel': shop.contact()['Frau Altmann']})[0]]

        def configure(items=providers):
            temporary = config.with_suffix('.next')
            temporary.write_text(json.dumps([p.profile for p in items]))
            temporary.chmod(0o600)
            temporary.replace(config)

        def post(p, action, body=None, expected=200, account='a'):
            data = shop.post(path + '/' + p.name + '/' + action, body, expected, account)
            if data and action != 'authorize':
                assert all(value not in json.dumps(data) for value in p.sensitive)
            return data

        def consent(p, status='connected', check=False):
            login = post(p, 'authorize')
            assert set(login) == {'url', 'state'}
            result = p.authorize(login['url'], keys.ca)
            assert result['state'] == login['state']
            if check:
                post(p, 'complete', result | {'state': identifier()}, 403)
                post(p, 'complete', result | {'code': ''}, 400)
                post(p, 'complete', result, 403, 'b')
            response = post(p, 'complete', result)
            if response['status'] != status:
                raise RuntimeError('Unexpected consent result: ' + response['status'])
            post(p, 'complete', result, 403)
            return response

        def release(p, entry, expected=200):
            result = post(p, 'release', {'appointment': entry['id'], 'revision': entry['revision']}, expected)
            return find(result, entry) if expected == 200 else None

        def find(result, entry):
            return next(row for row in result['deliveries'] if row['appointment'] == entry['id'])

        def send(p, row, expected=200):
            return post(p, 'send/' + row['ticket'], expected=expected)

        def poll(p, expected=200):
            return post(p, 'poll', {'from': DAY}, expected)

        def get(p):
            return next(c for c in shop.call('a', path) if c['provider'] == p.name)

        def abandon(p):
            sql(f"""UPDATE scheduling.calendar_link SET state = state || jsonb_build_object(
                'Lease', '{uuid4()}'::text, 'Until', '2000-01-01T00:00:00Z'::text)
                WHERE connection_id='{p.profile["connection"]}'""")

        def shipments():
            return sql("SELECT delivery::text FROM scheduling.calendar_outbox ORDER BY ticket").stdout

        def local():
            return sql(f"""SELECT id, revision, start_utc, end_utc, cancelled
                FROM scheduling.appointment WHERE tenant_id='{shop.root[1:]}' ORDER BY id, revision""").stdout

        configure()
        with serve(keys, port, providers):
            with start():
                shop.call(None, path, expected=401)
                shop.call('b', path, expected=403)
                shop.call('a', path.replace(shop.company, str(uuid4())), expected=403)
                shop.post(path + '/other/authorize', None, 403)
                assert len(shop.call('a', path)) == 2
                assert shop.call('a', shop.planning + '/access')['testCalendars']
                private.chmod(0o750)
                try:
                    shop.call('a', path, expected=503)
                finally:
                    private.chmod(0o700)
                config.chmod(0o644)
                shop.call('a', path, expected=503)
                configure()
                tickets = {}
                for p in providers:
                    p.mode = 'scope'
                    consent(p, 'scope')
                    p.mode = 'wrong'
                    consent(p, 'calendar')
                    p.mode = 'redirect'
                    consent(p, 'reconnect')
                    p.mode = 'short'
                    consent(p, check=True)
                    require(p.posts == 0, f'{p.name} requires exact permissions, S256, one-use state and a dedicated target')
                    for row in protected:
                        release(p, row, 409)
                    release(p, first | {'revision': 2}, 409)
                    row = release(p, first)
                    assert row['status'] == 'pending' and release(p, first) == row
                    tickets[p.name] = row
                    p.mode = 'lost'
                    result = send(p, row)
                    require(p.posts == 1 and p.refreshes == 1 and result['status'] == 'unavailable'
                            and find(result, first)['status'] == 'uncertain',
                            f'{p.name} committed the event, lost its response and kept one uncertain outbox key')
                    p.mode = ''
                before = local()
                saved = shipments()
                seals = sql("SELECT encode(vault,'hex') FROM scheduling.calendar_link ORDER BY provider").stdout
                require(len(set(seals.splitlines())) == 2 and all(value.encode().hex() not in seals
                        for p in providers for value in p.sensitive), 'The two resumable grants use distinct sealed records')
            with start():
                assert saved == shipments()
                assert sql("SELECT encode(vault,'hex') FROM scheduling.calendar_link ORDER BY provider").stdout == seals
                first_event = next(iter(google.events.values()))
                del google.events[first_event['id']]
                unavailable = send(google, tickets['google'])
                assert unavailable['status'] == 'incomplete' and google.posts == 1
                google.events[first_event['id']] = first_event
                ambiguous = identifier()
                outlook.events[ambiguous] = next(iter(outlook.events.values())) | {'id': ambiguous}
                unavailable = send(outlook, tickets['outlook'])
                assert unavailable['status'] == 'incomplete' and outlook.posts == 1
                del outlook.events[ambiguous]
                require(saved == shipments(), 'No Google record or two matching Graph transactions cannot confirm an uncertain send')
                for p in providers:
                    item = tickets[p.name]
                    assert poll(p)['checkedUtc']
                    abandon(p)
                    recovered = send(p, item)
                    assert recovered.get('checkedUtc') is None and recovered.get('from') is None and not recovered['busy']
                    row = find(recovered, first)
                    require(row['status'] == 'delivered' and row['externalId'] in p.events and row['version']
                            and find(send(p, item), first) == row and p.posts == 1,
                            f'{p.name} recovered the same receipt after a process restart without a second create')
                    event = p.events[row['externalId']]
                    event.update(p.version(), start=p.stamp('2031-05-05T05:30:00'), end=p.stamp('2031-05-05T06:30:00'))
                    p.event('series_20310506T070000Z', '2031-05-06T07:00:00', '2031-05-06T08:00:00')
                    p.event('series_20310507T070000Z', '2031-05-07T10:00:00', '2031-05-07T11:00:00')
                    p.event('series_20310508T070000Z', '2031-05-08T07:00:00', '2031-05-08T08:00:00', cancelled=True)
                    p.event('free_20310509T070000Z', '2031-05-09T07:00:00', '2031-05-09T08:00:00', free=True)
                    result = poll(p)
                    changed = find(result, first)
                    assert changed['version'] == row['version'] and changed['externalVersion'] != row['version']
                    assert changed['status'] == 'conflict' and changed['difference'] == 'changed'
                    assert changed['startUtc'] == '2031-05-05T07:00:00Z' and changed['externalStartUtc'] == '2031-05-05T05:30:00Z'
                    require(result['busy'] == [
                        {'startUtc': '2031-05-06T07:00:00Z', 'endUtc': '2031-05-06T08:00:00Z'},
                        {'startUtc': '2031-05-07T10:00:00Z', 'endUtc': '2031-05-07T11:00:00Z'}]
                            and result['from'] == DAY and p.pages >= 2,
                            f'{p.name} shows only occupied occurrences and moved exceptions, preserving both conflict versions')
                    assert find(poll(p), first) == changed
                    p.mode = 'cycle'
                    incomplete = poll(p)
                    assert incomplete['status'] == 'incomplete' and not incomplete['busy'] and not get(p)['busy']
                    p.mode = ''
                    assert find(poll(p), first) == changed
                    release(p, pending)
                saved = shipments()
                previous = {p.name: get(p) for p in providers}
            # Older workers could leave a fresh-looking window next to an abandoned lease.
            # Reproduce that persisted state while the Host is stopped, without waiting 40 seconds.
            for p in providers:
                assert previous[p.name]['busy'] and previous[p.name]['checkedUtc']
                abandon(p)
            with start():
                for p, other in ((google, outlook), (outlook, google)):
                    prior = previous[p.name]
                    calls, other_calls = p.calls, other.calls
                    interrupted_view, untouched = get(p), get(other)
                    require(interrupted_view['status'] == 'unavailable' and not interrupted_view['busy']
                            and interrupted_view.get('checkedUtc') is None and interrupted_view.get('from') is None
                            and interrupted_view['deliveries'] == prior['deliveries'] and p.calls == calls,
                            f'{p.name} hides an abandoned window after restart without losing tickets')
                    restored = poll(p)
                    require(restored['status'] == 'connected' and restored['from'] == DAY
                            and restored['busy'] == prior['busy'] and restored['deliveries'] == prior['deliveries']
                            and p.calls > calls and p.posts == 1 and get(other) == untouched and other.calls == other_calls
                            and shipments() == saved and local() == before,
                            f'{p.name} restores only its own window by explicit lookup without another create')
                # Let the real HttpClient time out on page two. Its caller must outlive the four-second limit.
                google.mode = 'stall'
                try:
                    with contextlib.closing(HTTPConnection('127.0.0.1', api, timeout=12)) as client:
                        client.request('POST', '/api/v1/tenants' + path + '/google/poll',
                                       body=json.dumps({'from': DAY}), headers={'Content-Type': 'application/json',
                                           'Authorization': 'Bearer ' + (accounts / 'a').read_text().strip()})
                        assert google.stalled.wait(5)
                        assert sql(f"""SELECT state->>'Lease' IS NOT NULL AND state->>'Busy' IS NULL
                            AND state->>'From' IS NULL AND state->>'CheckedUtc' IS NULL
                            FROM scheduling.calendar_link WHERE connection_id='{google.profile["connection"]}'""").stdout.strip() == 't'
                        response = client.getresponse()
                        timed_out = json.loads(response.read())
                        require(response.status == 200 and response.getheader('Cache-Control') == 'no-store'
                                and google.stalled.is_set() and timed_out['status'] == 'unavailable'
                                and not timed_out['busy'] and not get(google)['busy'],
                                'A provider timeout on the second page invalidates the entire previous window')
                finally:
                    google.finish.set()
                    google.mode = ''
                state = shipments()
                post(google, 'revoke')
                google.mode = 'short'
                consent(google)
                google.mode = 'expired'
                refreshes = google.refreshes
                denied = poll(google)
                assert denied['status'] == 'revoked' and not denied['busy'] and not denied['deliveries']
                assert google.refreshes == refreshes + 1 and state == shipments()
                poll(google, 403)
                google.mode = ''
                result = consent(google)
                require(shipments() == state and google.posts == 1 and find(result, pending)['status'] == 'pending'
                        and find(result, first)['status'] == 'conflict',
                        'Rejected Google test refresh requires consent again and preserves pending, mapping and conflict')
                for p in providers:
                    old = find(get(p), first)
                    check = {'ticket': old['ticket'], 'observation': old['observation']}
                    post(p, 'review', check | {'observation': str(uuid4())}, 409)
                    assert find(post(p, 'review', check), first)['status'] == 'reviewed'
                    assert find(poll(p), first)['status'] == 'reviewed'
                    del p.events[old['externalId']]
                    gone = find(poll(p), first)
                    require(gone['status'] == 'conflict' and gone['difference'] == 'deleted'
                            and gone['observation'] != old['observation'] and gone['version'] == old['version'],
                            f'{p.name} deletion creates a new conflict and retains the original receipt')
                    post(p, 'review', check, 409)
                    assert find(send(p, gone), first) == gone and p.posts == 1
                item = release(outlook, shifted)
                outlook.mode = 'lost'
                assert find(send(outlook, item), shifted)['status'] == 'uncertain'
                remote = next(e for e in outlook.events.values() if e.get('transactionId') == item['ticket'])
                remote.update(outlook.version(), start=outlook.stamp('2031-06-02T09:00:00'), end=outlook.stamp('2031-06-02T10:00:00'))
                for mode in ('incomplete', 'foreign', 'target', 'cycle', ''):
                    outlook.mode = mode
                    observed = send(outlook, item)
                    assert observed['status'] in ('incomplete', 'unavailable') and not observed['busy']
                    assert find(observed, shifted)['status'] == 'uncertain'
                require(outlook.posts == 2 and local() == before,
                        'Outlook outside original calendarView or incomplete pages never trigger a second create or a reschedule')

                # Rotation decrypts once with the old key and seals the credentials using the new key.
                google.profile['previousKey'] = google.profile['key']
                google.profile['key'] = b64(secrets.token_bytes(32))
                google.sensitive.append(google.profile['key'])
                configure()
                assert poll(google)['status'] == 'connected'
                del google.profile['previousKey']
                configure()
                assert poll(google)['status'] == 'connected'
                saved_id = google.profile['calendarId']
                google.profile['calendarId'] = identifier() + '@group.calendar.google.com'
                configure()
                calls = google.calls
                poll(google, 403)
                assert google.calls == calls
                google.profile['calendarId'] = saved_id
                saved_connection = google.profile['connection']
                google.profile['connection'] = str(uuid4())
                configure()
                post(google, 'authorize', expected=409)
                assert google.calls == calls
                google.profile['connection'] = saved_connection
                configure()
                require(sql("SELECT count(*) FROM scheduling.calendar_link WHERE vault IS NOT NULL").stdout.strip() == '2',
                        'Rotating credentials stay in separate encrypted vaults and calendar rebinding fails before HTTPS')

                row = release(google, late)
                google.mode = 'delay'
                with ThreadPoolExecutor(1) as pool:
                    waiting = pool.submit(send, google, row, 403)
                    try:
                        assert google.started.wait(timeout=5)
                        send(google, row, 409)
                        post(google, 'revoke')
                    finally:
                        google.resume.set()
                    waiting.result(timeout=8)
                assert get(google)['status'] == 'disconnected'
                assert sql("SELECT count(*) FROM scheduling.calendar_link WHERE provider='google' AND vault IS NULL").stdout.strip() == '1'
                send(google, row, 403)
                google.mode = ''
                consent(google)
                require(find(send(google, row), late)['status'] == 'delivered' and google.posts == 2 and local() == before,
                        'An in-flight revocation blocks stale delivery, then a new grant only reads the existing event')
                stale = release(google, control)
                shop.revise(control, at='13:30')
                edited = local()
                assert edited != before
                calls = google.calls
                send(google, stale, 409)
                require(google.calls == calls, 'A stale internal revision cannot cause a network request')
                runtime = 'craftos_host_runtime'
                links = 'scheduling.calendar_link'
                outbox = 'scheduling.calendar_outbox'
                for table in (links, outbox):
                    assert sql(f'SELECT count(*) FROM {table}', runtime).stdout.strip() == '0'
                    assert sql(f'DELETE FROM {table} WHERE false', runtime, allow_error=True).returncode
                    assert sql(f'UPDATE {table} SET actor_id=actor_id WHERE false', runtime, allow_error=True).returncode
                    sql(f'ALTER TABLE {table} NO FORCE ROW LEVEL SECURITY')
                    try:
                        assert sql('SELECT scheduling.calendar_grants_ok()', runtime).stdout.strip() == 'f'
                    finally:
                        sql(f'ALTER TABLE {table} FORCE ROW LEVEL SECURITY')
                    assert sql('SELECT scheduling.calendar_grants_ok()', runtime).stdout.strip() == 't'
                connection = google.profile['connection']
                member = sql(f"SELECT membership_id FROM {links} WHERE connection_id='{connection}'").stdout.strip()
                context = dict(tenant_id=shop.root[1:], company_id=shop.company, actor_id=google.profile['owner'],
                               membership_id=member, calendar_connection=connection, operation='scheduling.calendar.read')

                def visible(**changes):
                    settings = ';'.join(f"SET LOCAL craftos.{key}='{value}'" for key, value in (context | changes).items())
                    query = f'BEGIN;{settings};SELECT count(*) FROM {outbox};ROLLBACK'
                    return int(sql(query, runtime).stdout.splitlines()[-2])

                require(visible() == len(get(google)['deliveries']) and visible(operation='scheduling.edit') == 0 and
                        all(visible(**{name: str(uuid4())}) == 0 for name in context if name != 'operation'),
                        'Forced calendar policies bind tenant, company, account, membership, connection and operation')
                google.mode = 'denied'
                assert poll(google)['status'] == 'revoked'
                assert not get(google)['busy'] and not get(google)['deliveries']
                poll(google, 403)
                google.mode = ''
                if browser:
                    prior = [p.posts for p in providers]
                    consent(google)
                    for p in providers:
                        assert poll(p)['busy'] and find(get(p), first)['status'] == 'conflict'
                    abandon(google)
                    saved = shipments()
                    # Interrupt one real paginated read, allow one, then revoke while page two is in flight.
                    steps = iter(('cycle', 'complete', 'revoke'))

                    def second_page():
                        step = next(steps)
                        google.mode = 'cycle' if step == 'cycle' else ''
                        if step == 'revoke':
                            post(google, 'revoke')

                    google.before_second_page = second_page
                    try:
                        verify_ui(accounts, api, web, keys, port, browser_process, require, recovery=True)
                    finally:
                        google.before_second_page = None
                        google.mode = ''
                    require(next(steps, None) is None and get(google)['status'] == 'disconnected'
                            and get(outlook)['status'] == 'connected' and not get(outlook)['busy']
                            and get(outlook)['from'] == '2031-07-07' and shipments() == saved and local() == edited
                            and [p.posts for p in providers] == prior,
                            'Calendar UI recovery preserves receipts, conflicts, appointments and provider create counts')
                    for p in providers:
                        post(p, 'revoke')
                    verify_ui(accounts, api, web, keys, port, browser_process, require)
                    assert [p.posts for p in providers] == [n + 1 for n in prior]
                for p in providers:
                    post(p, 'revoke')
                assert sql(f'SELECT count(*) FROM {links} WHERE vault IS NOT NULL').stdout.strip() == '0'
                require(local() == edited and all(get(p)['status'] == 'disconnected' for p in providers),
                        'Disconnect erases local grants and prevents publication of busy intervals')
        # Use a real owner account and independently revocable sessions. The
        # ordinary Development fixtures above do not have a session credential.
        with start(CRAFTOS_DEDICATED_CALENDARS_FILE=''):
            admin = shop.call
            handle = 'cal-owner-' + uuid4().hex[:12]
            owner = admin('a', collection='users', method='POST', expected=201,
                          body={'handle': handle, 'displayName': 'Kalenderprüfung'})
            invitation = admin('a', '/' + owner['id'] + '/activation', collection='users', method='POST')['code']
            password = secrets.token_urlsafe(27)
            signed = admin(None, '/activate', collection='auth', method='POST',
                           body={'code': invitation, 'password': password, 'device': 'Kalender'})
            session_dir = private / 'sessions'
            session_dir.mkdir(mode=0o700)
            def use_session(current):
                file = session_dir / 'a'
                file.write_text(current['access'])
                file.chmod(0o600)
            use_session(signed)
            (session_dir / 'b').write_text((accounts / 'b').read_text())
            (session_dir / 'b').chmod(0o600)
            new_shop = Schedule(base, session_dir, 'Testkalender · Sitzungsprüfung')
            fresh = Provider(True, new_shop, web, port)
            fresh.sensitive.extend([invitation, password, signed['access']])
            target = new_shop.workshop + '/test-calendars/google/'
            plan = new_shop.plan('Synthetischer Termin', DAY, status='confirmed')
            separate = [new_shop.book(plan | {'at': f'{hour:02d}:00'})[0] for hour in (9, 10)]

            def login():
                result = admin(None, '/login', collection='auth', method='POST',
                               body={'handle': handle, 'password': password, 'device': 'Zweitsitzung'})
                fresh.sensitive.append(result['access'])
                return result

            second = login()
        configure([fresh])
        with serve(keys, port, [fresh]), start():
            def submit(action, body=None, expected=200):
                return new_shop.post(target + action, body, expected)
            grant = submit('authorize')
            assert submit('complete', fresh.authorize(grant['url'], keys.ca))['status'] == 'connected'

            def interrupted(entry, invalidate, posts):
                row = find(submit('release', {'appointment': entry['id'], 'revision': entry['revision']}), entry)
                fresh.started.clear()
                fresh.resume.clear()
                fresh.mode = 'delay'
                with ThreadPoolExecutor(1) as pool:
                    waiting = pool.submit(submit, 'send/' + row['ticket'], None, 401)
                    try:
                        assert fresh.started.wait(timeout=5)
                        invalidate()
                    finally:
                        fresh.resume.set()
                    waiting.result(timeout=8)
                assert fresh.posts == posts
                assert sql(f"SELECT delivery->>'Status' FROM scheduling.calendar_outbox WHERE ticket='{row['ticket']}'").stdout.strip() == 'uncertain'
                fresh.mode = ''
                # Simulate lease expiry in this disposable database, not another production attempt.
                sql(f"UPDATE scheduling.calendar_link SET state=jsonb_set(state,'{{Until}}','\"2000-01-01T00:00:00Z\"') WHERE connection_id='{fresh.profile['connection']}'")
                return row

            def revoke_session():
                admin(None, '/' + signed['sessionId'], collection='sessions', access=second['access'],
                      method='DELETE', expected=204)

            row = interrupted(separate[0], revoke_session, 1)
            submit('send/' + row['ticket'], expected=401)
            use_session(second)
            assert find(submit('send/' + row['ticket']), separate[0])['status'] == 'delivered'
            assert fresh.posts == 1

            def suspend(enabled, state):
                return admin('a', '/' + owner['id'], collection='users', method='PUT',
                             body={'revision': state['revision'], 'displayName': state['displayName'], 'enabled': enabled})

            disabled = []
            row = interrupted(separate[1], lambda: disabled.append(suspend(False, owner)), 2)
            submit('send/' + row['ticket'], expected=401)
            suspend(True, disabled[0])
            use_session(login())
            assert find(submit('send/' + row['ticket']), separate[1])['status'] == 'delivered'
            assert fresh.posts == 2
            submit('revoke')
            require(True, 'Session revocation and account suspension after provider commit leave one uncertain ticket each; only a newly authenticated lookup can complete the receipt')
        providers.append(fresh)
        snapshot = [json.loads(row) for row in shipments().splitlines()]
        require(any(row['Status'] == 'pending' for row in snapshot) and
                any(row['Status'] == 'uncertain' and row['Ticket'] == item['ticket'] for row in snapshot) and
                any(row['ExternalId'] and row['Observation'] for row in snapshot),
                'Recovery input includes open, uncertain and externally changed deliveries after disconnect')
        stored = sql("SELECT to_jsonb(t)::text FROM scheduling.calendar_link t").stdout + shipments()
        output = log.read_text()
        require(all(v not in output and v not in stored for p in providers for v in p.sensitive)
                and 'Lokaler Prüfvermerk' not in stored and 'Lokaler Prüfvermerk' not in output,
                'Host log and durable scheduling records contain no plaintext credentials or local appointment titles')


def verify_ui(accounts, api, web, keys, port, browser_process, require, *, recovery=False):
    import hashlib
    import os
    from cryptography import x509
    from cryptography.hazmat.primitives import serialization
    checkout = Path(__file__).resolve().parents[2]
    cert = x509.load_pem_x509_certificate(keys.cert.read_bytes()).public_key()
    fingerprint = hashlib.sha256(cert.public_bytes(
        serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)).digest()
    browser_env = {key: value for key, value in os.environ.items()
                   if key in ('HOME', 'PATH', 'TMPDIR', 'LANG', 'LD_LIBRARY_PATH', 'PLAYWRIGHT_BROWSERS_PATH')}
    # No server connections, key file or credentials in browser environment or arguments.
    target = f'http://127.0.0.1:{api}'
    with browser_process(['node', 'node_modules/vite/bin/vite.js', 'preview', '--port', str(web), '--strictPort'],
                         interrupt=signal.SIGTERM, cwd=checkout / 'apps/web',
                         stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                         env=browser_env | {'CRAFTOS_DEV_API_TARGET': target}) as vite:
        for _ in range(80):
            if vite.poll() is not None:
                raise RuntimeError('Test calendar preview stopped')
            try:
                with contextlib.closing(HTTPConnection('127.0.0.1', web, timeout=2)) as client:
                    client.request('GET', '/')
                    if client.getresponse().status == 200:
                        break
            except OSError:
                pass
            time.sleep(.2)
        else:
            raise RuntimeError('Test calendar preview unavailable')
        payload = {'address': f'http://127.0.0.1:{web}', 'provider': f'https://127.0.0.1:{port}',
                   'owner': (accounts / 'a').read_text().strip(), 'certificate': b64(fingerprint)}
        if recovery:
            payload['member'] = (accounts / 'b').read_text().strip()
        result = subprocess.run(['node', 'dedicated-calendar.ts'], env=browser_env, cwd=checkout / 'tests/e2e',
                                input=json.dumps(payload), text=True, timeout=100,
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        if result.returncode:
            raise RuntimeError(f'Test calendar browser failed at stage {result.returncode}')
        if recovery:
            require(True, 'Chromium distinguishes missing, partial and empty windows, aborts safely and clears stale scope')
            return
        require(True, 'Both calendar consents, keyboard access, neutral release, conflict review and mobile accessibility')
