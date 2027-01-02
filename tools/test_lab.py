"""Container entry point for the disposable lab. No host development profile."""

import contextlib
from datetime import datetime, time as clock, timedelta
import fcntl
import http.client
import os
from pathlib import Path
import subprocess
import sys
import time
from uuid import uuid4
from zoneinfo import ZoneInfo

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT / 'tools'), str(ROOT / 'tests/integration')]
import bootstrap_host_db
import dev_accounts
from goods_fixture import GoodsWorkshop
from lab_warning_review import seed_warning_review
from movement_fixture import command
from resource_fixture import ResourceLab
from staffing_fixture import Staffing

STATE = Path('/tmp/lab')
BASE = 'http://127.0.0.1:5180'


class LabError(Exception):
    pass


def local_access(action, run):
    if not run or run != os.environ.get('CRAFTOS_LAB_RUN') or not (STATE / 'ready').is_file():
        raise LabError('Dieser Laborlauf ist nicht bereit.')
    accounts = STATE / 'accounts'
    # The ready file is stable while issue() replaces both values and finally the manifest.
    with (STATE / 'ready').open('rb') as ready:
        try:
            fcntl.flock(ready, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            raise LabError('Testzugang wird gerade bearbeitet. Bitte anschließend anzeigen.') from None
        if not all((accounts / name).is_file() for name in ('a', 'b', 'accounts.json')):
            raise LabError('Testkonten dieses Laborlaufs fehlen.')
        pending = STATE / 'renewing'
        if action == '--renew-access':
            pending.touch(mode=0o600)
            dev_accounts.issue(accounts)
            pending.unlink()
        elif pending.exists():
            raise LabError('Erneuerung unvollständig. Bitte den Befehl mit --renew-access wiederholen.')
        # Only the explicitly invoked, local exec command returns a value.
        account = 'b' if action == '--show-review-access' else 'a'
        print((accounts / account).read_text().strip(), flush=True)


@contextlib.contextmanager
def server(args, cwd, env, port):
    with subprocess.Popen(args, cwd=cwd, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as process:
        try:
            deadline = time.monotonic() + 90
            while process.poll() is None and time.monotonic() < deadline:
                try:
                    with contextlib.closing(http.client.HTTPConnection('127.0.0.1', port, timeout=4)) as client:
                        client.request('GET', '/health/ready')
                        if client.getresponse().status == 200:
                            break
                except (OSError, http.client.HTTPException):
                    pass
                time.sleep(.25)
            else:
                raise LabError(f'Dienst auf Port {port} wurde nicht bereit.')
            yield process
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()


def seed_duties(lab):
    berlin = ZoneInfo('Europe/Berlin')
    # The resource page opens on the current Berlin date, even if midnight passed during startup.
    for day in (lab.today, lab.today + timedelta(days=1)):
        for person, branch, kind, start, minutes, title in (
            (lab.lead, lab.branch, 'standby', '10:00', 30, 'Bereitschaft vor der Übergabe'),
            (lab.second, lab.branch, 'standby', '10:30', 30, 'Bereitschaft nach der Übergabe'),
            (lab.third, lab.other, 'emergency', '10:00', 20, 'Notdienst Kiel vor der Lücke'),
            (lab.third, lab.other, 'emergency', '10:40', 20, 'Notdienst Kiel nach der Lücke'),
        ):
            work = lab.work(person=person)
            work['branchId'] = branch
            work['requirements']['dutyType'] = kind
            lab.reserve(work, lab.window(day, start, minutes), title=title)

        gaps = lab.capacity(day, '10:00')['dutyGaps']
        if not gaps or gaps['standby'] or len(gaps['emergency']) != 1:
            raise LabError('Die Dienstabdeckung in Nordhafen stimmt nicht.')
        gap = gaps['emergency'][0]
        if (datetime.fromisoformat(gap['startUtc']) != datetime.combine(day, clock(10, 20), berlin)
                or datetime.fromisoformat(gap['endUtc']) != datetime.combine(day, clock(10, 40), berlin)):
            raise LabError('Die Notdienstlücke in Nordhafen stimmt nicht.')


def seed_own_times(lab):
    # Staffing links account b to the crew. Only a remains in this two-account lab.
    accounts = lab.call('a', lab.staff)['workplace']['accounts']
    members = {row['membershipId'] for row in accounts}
    if len(members) != 2 or lab.member not in members:
        raise LabError('Das eigene Testkonto in Nordhafen ist nicht eindeutig.')
    owner, = members - {lab.member}
    alex = lab.add('NH-217', 'Alex Beispiel', 'Montage', branchId=None, teamId=None,
                   membershipId=owner, changeAccount=True)

    # The list includes all dates. Keep the example independent of startup and local midnight.
    def at(hhmm):
        return f'2026-01-15T{hhmm}:00+01:00'

    intervals = [{'kind': kind, 'start': at(start), 'end': at(end)} for kind, start, end in (
        ('Travel', '07:30', '08:00'), ('Work', '08:00', '10:00'),
        ('Break', '10:00', '10:15'), ('Work', '10:30', '12:00'))]
    lab.post(f'{lab.root}/time-tracking/companies/{lab.company}/me/timesheets', {
        'requestId': str(uuid4()), 'start': intervals[0]['start'], 'end': intervals[-1]['end'],
        'intervals': intervals}, expected=201, account='a')
    return alex


def seed_own_allocations(lab, customer):
    day = '2026-01-16'
    actor = lab.call('a')['userId']
    prefix = f'{lab.root}/projects/customers/{customer}'
    project = lab.post(prefix + '/projects', {
        'companyId': lab.company, 'number': 'PR-240', 'name': 'Hofbeleuchtung'})['id']
    order = lab.post(prefix + '/orders', {
        'companyId': lab.company, 'number': 'AU-240', 'title': 'Beleuchtung erneuern'})
    site = lab.post(f'{lab.root}/crm/customers/{customer}/properties', {
        'number': '240', 'name': 'Innenhof'})['property']
    path = f'{prefix}/projects/{project}/file'
    record = lab.call('a', path)

    def change(**fields):
        nonlocal record
        record = lab.post(path, {'revision': record['revision'], **fields})

    change(leaderId=actor)
    change(phase={'title': 'Installation'})
    change(order={'orderId': order['id'], 'responsibleId': actor})
    change(site={'propertyId': site['id'], 'readers': []})
    change(package={'title': 'Hofleuchten', 'trade': 'Elektro', 'orderId': order['id'], 'siteId': site['id'],
                    'responsibleId': actor, 'start': day, 'end': day, 'done': False})
    parts = [('Montage', '08:00', '08:45', True), ('Prüfung', '08:45', '09:15', False)]
    for title, *_ in parts:
        change(task={'kind': 'task', 'title': title, 'phaseId': record['schedule']['phases'][0]['id'],
                     'packageId': record['packages'][0]['id'], 'responsibleId': actor, 'earliest': day,
                     'days': 1, 'predecessors': [], 'steps': [], 'done': False})

    def at(hhmm):
        return f'{day}T{hhmm}:00+01:00'

    times = f'{lab.root}/time-tracking/companies/{lab.company}/me/timesheets'
    work = {'start': at('08:00'), 'end': at('10:00')}
    sheet = lab.post(times, {'requestId': str(uuid4()), **work, 'intervals': [{'kind': 'Work', **work}]}, 201)
    detail = f"{times}/{sheet['id']}"
    choices = lab.call('a', f'{detail}/activities?customerId={customer}&projectId={project}')
    tasks = {item['title']: item['taskId'] for item in choices['items']}
    for title, start, end, billable in parts:
        lab.post(detail + '/allocations', {
            'requestId': str(uuid4()), 'customerId': customer, 'projectId': project,
            'projectRevision': choices['projectRevision'], 'taskId': tasks[title],
            'start': at(start), 'end': at(end), 'billable': billable}, 201)

    # Alex uses the existing owner account. Only the second lab member needs explicit permissions.
    lab.allow('timetracking.self.read', 'timetracking.self.write', 'timetracking.self.allocate',
              'timetracking.billability.set', 'crm.customers.read', 'crm.properties.read',
              'projects.directory.read', 'projects.orders.read')
    peer = lab.call('b', times)
    if not peer['canRecord'] or not peer.get('canViewAllocations') or peer['items']:
        raise LabError('Das zweite Testkonto benötigt eine eigene, leere Zeitansicht.')


def seed_planning_review(lab, alex):
    # Count from the original Berlin seed date even if setup crosses midnight.
    day = (lab.today + timedelta(days=7)).isoformat()
    person = lab.staff + '/' + alex['id']
    kinds = lab.staff.removesuffix('/employees') + '/qualification-types'
    kind = lab.post(kinds, {'name': 'Labormontage'})
    lab.post(person + '/qualifications', {
        'qualificationId': kind['id'], 'kindRevision': kind['revision'], 'validFrom': day, 'validThrough': day})
    work = lab.work(alex) | {'branchId': None}
    work['requirements']['requiredQualificationId'] = kind['id']
    booking = lab.reserve(work, lab.window(day, '11:00'), title='Prüfeinsatz Nordhafen')

    # Only the later HR change should flag the existing booking for review.
    lab.post(person + '/absences', {
        'kind': 'school', 'allDay': False, 'from': day, 'through': day, 'startAt': '11:15', 'endAt': '11:45'})
    current = lab.call('a', lab.calendar + '/' + booking['id'])
    if current != booking | {'availabilityReview': True} or current['plan']['day'] != day:
        raise LabError('Der Prüfeinsatz in Nordhafen zeigt nicht den erwarteten Verfügbarkeitshinweis.')
    return datetime.fromisoformat(current['plan']['day']).strftime('%d.%m.%Y')


def seed_project_times(shop):
    actor = shop.call('a')['userId']
    path = f"{shop.root}/projects/customers/{shop.customer}/projects/{shop.project['projectId']}/file"
    record = shop.call('a', path)

    def change(**fields):
        nonlocal record
        record = shop.post(path, {'revision': record['revision'], **fields})

    change(leaderId=actor)
    for order, number, site, packages in (
        (shop.order, '207', 'Kaifassade', (
            ('Außenleuchten montieren', '4', '4.5'),
            ('Lichtsteuerung prüfen', '2', '1.5'))),
        (shop.other, '208', 'Werkstatt', (
            ('Unterverteilung erneuern', '6', '5.5'),)),
    ):
        location = shop.post(f'{shop.root}/crm/customers/{shop.customer}/properties',
                             {'number': number, 'name': site})['property']
        change(order={'orderId': order['orderId'], 'responsibleId': actor})
        change(site={'propertyId': location['id'], 'readers': []})
        for position, (title, planned, actual) in enumerate(packages, 1):
            change(package={'orderId': order['orderId'], 'siteId': location['id'], 'title': title,
                            'trade': 'Elektro', 'responsibleId': actor, 'done': False,
                            'start': shop.today.isoformat(), 'end': (shop.today + timedelta(days=1)).isoformat()})
            package = next(row for row in record['packages'] if row['title'] == title)
            # A second authorized reviewer is not part of this lab.
            for stage, amount, source in (('plan', planned, 'Plan'), ('actual', actual, 'Rapport')):
                change(entry={'packageId': package['id'], 'metric': 'time', 'unit': 'H',
                              'stage': stage, 'amount': amount, 'source': f'{source} {number}-{position}'})


def seed_invoice_source(shop):
    """Prepare AU-207 for the existing order picker. Only the user saves a draft."""
    addresses = f'{shop.root}/crm/customers/{shop.customer}/addresses'
    book = shop.call('a', addresses)
    if book['addresses'] or book['parties']:
        raise LabError('Für die Laborrechnung wird ein leeres Adressbuch benötigt.')
    book = shop.post(addresses, {'revision': book['revision'], 'address': {
        'kind': 'billing', 'street': 'Testkai 7', 'postalCode': '20457', 'city': 'Hamburg', 'country': 'DE'}})
    address = book['addresses'][0]['id']
    shop.call('a', addresses + '/selection', method='PUT', body={'revision': book['revision'], 'parties': [],
              'addresses': [{'kind': 'billing', 'addressId': address}]})

    order = shop.order['orderId']
    today = shop.today.isoformat()
    lines = [{'name': 'Außenleuchten montieren', 'quantity': '2', 'unit': 'Stk', 'net': '100.00'},
             {'name': 'Lichtsteuerung prüfen', 'quantity': '1', 'unit': 'Stk', 'net': '20.00'}]
    contract = shop.post(f'{shop.orders}/{order}/contract', {'revision': 0, 'base': {
        'reference': 'Laborauftrag AU-207', 'delivery': today, 'lines': lines, 'confirmed': True}})
    billing = f'{shop.root}/billing/companies/{shop.company}'
    shop.post(billing + '/rules', {
        'revision': 0, 'effective': today, 'version': 'Labor Inland', 'street': 'Testkai 1',
        'postalCode': '20457', 'city': 'Hamburg', 'vatId': 'DE123456789', 'contact': 'Testbüro',
        'phone': '+49 40 000000', 'email': 'elbwerk@example.invalid', 'iban': 'DE79000000001234567890',
        'taxBasisPoints': 1900, 'paymentDays': 14, 'approvalRequired': True, 'autoDispatch': False,
        'confirmed': True, 'evidence': 'Synthetische Laborvorgabe'})

    customer = f'{billing}/customers/{shop.customer}'
    path = f'{customer}/orders/{order}'
    source = shop.call('a', path)
    party = source['recipient']['party']
    if (source['fileId'] is not None or source['order']['contractId'] != contract['versions'][0]['id']
            or party['recipientId'] != shop.customer or party['addressId'] != address):
        raise LabError('Die Rechnungsgrundlage für AU-207 stimmt nicht.')
    route = {key: party[key] for key in ('recipientId', 'customerRevision', 'recipientRevision', 'addressId')}
    shop.post(customer + '/recipient', route | {
        'revision': 0, 'kind': 'b2b', 'email': 'hafenkontor@example.invalid', 'buyerReference': 'KAI-207',
        'evidence': 'Laboranschrift abgeglichen', 'confirmed': True})
    ready = shop.call('a', path)
    if (not ready['recipient']['current'] or ready['fileId'] is not None
            or ready['order']['number'] != 'AU-207' or ready['order']['net'] != '120.00'):
        raise LabError('AU-207 ist nicht für einen ersten Rechnungsentwurf bereit.')


def owner_membership(lab):
    # Use the same two ephemeral accounts, with independent memberships in this tenant.
    accounts = lab.call('a', lab.staff)['workplace']['accounts']
    members = {row['membershipId'] for row in accounts}
    if len(accounts) != 2 or len(members) != 2 or not all(members) or lab.member not in members:
        raise LabError('Die Testkonten für die Zeitprüfung sind nicht eindeutig.')
    owner, = members - {lab.member}
    return owner


def seed_period(lab, now):
    owner = owner_membership(lab)
    lab.add('MW-01', 'Sam Beispiel', 'Montage', membershipId=owner, changeAccount=True)
    lab.add('MW-02', 'Lou Beispiel', 'Monatsprüfung', membershipId=lab.member, changeAccount=True)
    lab.allow('timetracking.self.read', 'timetracking.periods.read', 'timetracking.periods.decide')

    berlin = ZoneInfo('Europe/Berlin')
    last_day = now.astimezone(berlin).date().replace(day=1) - timedelta(days=1)
    day = last_day.replace(day=15)

    def at(hour, minute=0):
        return datetime.combine(day, clock(hour, minute), berlin).isoformat()

    scope = f'{lab.root}/time-tracking/companies/{lab.company}'
    intervals = [{'kind': 'Work', 'start': at(8), 'end': at(10)},
                 {'kind': 'Break', 'start': at(10), 'end': at(10, 15)},
                 {'kind': 'Travel', 'start': at(10, 20), 'end': at(10, 50)}]
    lab.post(scope + '/me/timesheets', {'requestId': str(uuid4()), 'start': at(8), 'end': at(10, 50),
                                       'intervals': intervals}, 201)
    period = lab.call('a', scope + '/me/periods/' + day.strftime('%Y-%m'))
    queue = lab.call('b', scope + '/periods')
    if (period['month'] != day.strftime('%Y-%m') or period['items'] or not period['preview']
            or period['blocked'] or queue['items'] or not queue['canDecide']):
        raise LabError('Die Monatsfreigabe ist nicht bereit.')
    return period['month']


def seed_week(lab):
    owner_membership(lab)  # Only the two lab accounts, and only the member has a personal record.
    person = lab.add('WW-01', 'Kim Beispiel', 'Montage', membershipId=lab.member, changeAccount=True)
    models = lab.staff.removesuffix('/employees') + '/work-models'
    model = lab.post(models, {
        'name': 'Montagsmodell',
        'targets': dict(monday=110, tuesday=0, wednesday=0, thursday=0, friday=0, saturday=0, sunday=0),
        'creditWork': True, 'creditTravel': True, 'creditBreak': False,
        'maximumShiftMinutes': 110, 'minimumRestMinutes': 600})
    lab.post(f"{lab.staff}/{person['id']}/work-assignments", {
        'modelId': model['id'], 'modelRevision': model['revision'],
        'from': '2027-01-18', 'untilExclusive': '2027-01-19'})

    def at(hhmm):
        return '2027-01-18T' + hhmm + ':00+01:00'

    own = f'{lab.root}/time-tracking/companies/{lab.company}/me'
    lab.allow('timetracking.self.read', 'timetracking.self.write')
    try:
        lab.post(own + '/timesheets', {
            'requestId': str(uuid4()), 'start': at('08:00'), 'end': at('11:00'),
            'intervals': [{'kind': kind, 'start': at(start), 'end': at(end)} for kind, start, end in (
                ('Work', '08:00', '09:30'), ('Break', '09:30', '09:45'), ('Travel', '10:30', '11:00'))]},
            201, account='b')
    finally:
        lab.allow('timetracking.self.read', 'timetracking.self.evaluate')
    day = lab.call('b', own + '/work-days/2027-01-18')
    if day['status'] != 'Available' or day['creditedTicks'] != '72000000000' or day['differenceTicks'] != '6000000000':
        raise LabError('Das Montagsmodell ist nicht auswertbar.')


def seed_corrections(lab):
    owner = owner_membership(lab)
    lab.add('ZW-01', 'Robin Beispiel', 'Montage', membershipId=owner, changeAccount=True)
    lab.add('ZW-02', 'Kim Beispiel', 'Zeitprüfung', membershipId=lab.member, changeAccount=True)
    lab.allow('timetracking.self.read', 'timetracking.corrections.read', 'timetracking.corrections.decide')

    scope = f'{lab.root}/time-tracking/companies/{lab.company}'
    times = scope + '/me/timesheets'
    work = {'start': '2027-05-04T08:00:00+02:00', 'end': '2027-05-04T10:00:00+02:00'}
    sheet = lab.post(times, {'requestId': str(uuid4()), **work, 'intervals': [{'kind': 'Work', **work}]}, 201)
    request = lab.post(f"{times}/{sheet['id']}/corrections", {
        'requestId': str(uuid4()), 'baseVersion': 0, 'end': '2027-05-04T09:30:00+02:00',
        'reason': 'Montage früher beendet'}, 201)
    queue = lab.call('b', scope + '/corrections')
    if (not queue['canDecide'] or [item['id'] for item in queue['items']] != [request['id']]
            or lab.call('a', scope + '/corrections')['items']):
        raise LabError('Die getrennte Zeitprüfung in Zeitwerk ist nicht bereit.')


def seed(base, accounts):
    print('Beispieldaten über die lokale API anlegen')
    shop = GoodsWorkshop(base, accounts, 'Elbwerk · Einkauf und Lager')
    cable, _ = shop.article('K-15', 'Mantelleitung', 'M')
    shop.book(cable, command(0, shop.first, 'in', 25))
    shop.price(cable, 1, '2.50')
    seed_project_times(shop)
    seed_invoice_source(shop)

    lab = ResourceLab(base, accounts, 'Nordhafen · Einsatzplanung')
    alex = seed_own_times(lab)
    contacts = lab.contact()
    seed_own_allocations(lab, contacts['Frau Altmann']['customerId'])
    lab.stock()
    lab.reserve(lab.work(items=lab.picks, crew=True), lab.window(lab.today, '09:00'), title='Montage am Hafen')
    lab.book(lab.plan('Wartung in Kiel', lab.today, '14:00', employeeId=lab.third['id'], branchId=lab.other))
    seed_duties(lab)
    review_day = seed_planning_review(lab, alex)
    if (shop.balance(cable)['onHand'] != '25' or len(shop.call('a', shop.buy + '/deliveries')['items']) != 2
            or not lab.capacity(lab.today, '09:00')['reservations']):
        raise LabError('Die Beispieldaten sind unvollständig.')
    seed_corrections(Staffing(base, accounts, 'Zeitwerk · Vier Augen', company_name='Zeitwerk Montage'))
    month = seed_period(Staffing(base, accounts, 'Monatswerk · Monatsfreigabe', company_name='Monatswerk Montage'),
                        datetime.now(ZoneInfo('Europe/Berlin')))
    seed_week(Staffing(base, accounts, 'Wochenwerk · Wochenmodell', company_name='Wochenwerk Montage'))
    seed_warning_review(lab.call)
    return review_day, month


def main():
    os.umask(0o077)
    STATE.mkdir(mode=0o700)
    # The launcher pipes this file directly into the disposable database's psql.
    with (STATE / 'roles.sql').open('x') as stream:
        stream.write(bootstrap_host_db.provision_sql(STATE, '5432'))
    (STATE / 'prepared').touch()
    for _ in range(120):
        if (STATE / 'start').exists():
            break
        time.sleep(1)
    else:
        raise LabError('Datenbankeinrichtung nicht bestätigt.')
    (STATE / 'roles.sql').unlink()
    env = dict(HOME=str(STATE), PATH=os.environ['PATH'], DOTNET_CLI_TELEMETRY_OPTOUT='1',
               DOTNET_NOLOGO='1', DOTNET_PROCESSOR_COUNT='4', LANG='C.UTF-8')
    print('Datenbank migrieren')
    migration = STATE / 'host-migration.conn'
    subprocess.run(['dotnet', '/lab/migrator/CraftOS.Host.Migrator.dll'], check=True, timeout=180,
                   env=env | {'CRAFTOS_DB_MIGRATION_FILE': str(migration)},
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    migration.unlink()
    accounts = STATE / 'accounts'
    dev_accounts.issue(accounts)
    backend = ['dotnet', '/lab/host/CraftOS.Host.dll', '--urls', BASE]
    runtime = env | dict(DOTNET_ENVIRONMENT='Development', ASPNETCORE_ENVIRONMENT='Development',
                         CRAFTOS_DB_RUNTIME_FILE=str(STATE / 'host-runtime.conn'),
                         CRAFTOS_DEV_ACCOUNTS=str(accounts / 'accounts.json'))
    if os.environ.get('Routing__Profile') == 'monaco-2026-01':
        runtime['Routing__Profile'] = 'monaco-2026-01'
    # Load the project's Vite proxy without writing a bundled config into the read-only image.
    frontend = ['node', '--input-type=module', '-e',
                'import { preview } from "vite"; await preview({configLoader:"runner", preview:{host:"0.0.0.0"}})']
    print('Backend starten')
    with server(backend, ROOT, runtime, 5180) as api:
        review_day, month = seed(BASE, accounts)
        print('Weboberfläche starten')
        with server(frontend, ROOT / 'apps/web', env | {'CRAFTOS_DEV_API_TARGET': BASE}, 4173) as web:
            # Publish the stored date together with readiness, before access can be renewed.
            (STATE / 'review-day').write_text(review_day)
            (STATE / 'period-month').write_text(month)
            (STATE / 'ready').touch()
            while api.poll() is None and web.poll() is None:
                time.sleep(1)
            raise LabError('Ein Dienst wurde unerwartet beendet.')


if __name__ == '__main__':
    try:
        if len(sys.argv) == 1:
            main()
        elif len(sys.argv) == 3 and sys.argv[1] in ('--show-access', '--show-review-access', '--renew-access'):
            local_access(sys.argv[1], sys.argv[2])
        else:
            raise LabError('Unbekannter Laborbefehl.')
    except LabError as error:
        sys.exit(str(error))
    except Exception as error:
        # Never send subprocess output, HTTP payloads or credentials to the container log.
        sys.exit(f'Letzter Laborschritt fehlgeschlagen ({type(error).__name__}).')
