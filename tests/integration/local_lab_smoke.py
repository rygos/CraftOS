"""Start the actual interactive lab twice and verify the published web origin."""

import argparse
import json
import os
import re
import shlex
import signal
import subprocess
import tempfile
import time
from pathlib import Path
from urllib.request import ProxyHandler, build_opener
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
CUSTOMERS = {'Elbwerk · Einkauf und Lager': 'Hafenkontor', 'Nordhafen · Einsatzplanung': 'Elbbogen Wohnen'}
CORRECTIONS = 'Zeitwerk · Vier Augen'
PERIODS = 'Monatswerk · Monatsfreigabe'
WEEK = 'Wochenwerk · Wochenmodell'
WARNINGS = 'Warnwerk · Arbeitszeitwarnungen'


def lab_timing(output):
    matches = re.findall(r'^Testlabor · Build ([0-9]{1,6}) s · Start bis Bereitschaft ([0-9]{1,6}) s$',
                         output, re.MULTILINE)
    if len(matches) != 1:
        raise RuntimeError('Expected one lab timing summary')
    build, startup = matches[0]
    return int(build), int(startup)


# Fixed test.sh-generated failure messages only. The temporary subprocess
# output can otherwise contain personal test access or application log data.
# Never reproduce an output line, file path, container name or command.
LAB_START_FAILURES = {
    'CraftOS: Bitte als normaler Linux-Benutzer starten.': 'environment',
    'CraftOS: find fehlt.': 'environment',
    'CraftOS: tar fehlt.': 'environment',
    'CraftOS: mktemp fehlt.': 'environment',
    'CraftOS: awk fehlt.': 'environment',
    'CraftOS: Rootless Podman oder lokales Docker ab Version 28 mit BuildKit erforderlich.': 'engine',
    'CraftOS: Öffentliche CA-Datei prüfen.': 'build-trust',
    'CraftOS: Container-Build fehlgeschlagen. Paketquellen und Speicherplatz prüfen.': 'application-build',
    'CraftOS: Prüfsumme der lokalen Karte stimmt nicht.': 'routing-integrity',
    'CraftOS: Prüfsumme der OSRM-Karte stimmt nicht.': 'routing-integrity',
    'CraftOS: OSRM-Build fehlgeschlagen.': 'routing-build',
    'CraftOS: PostgreSQL-Image prüfen.': 'database-image',
    'CraftOS: Das PostgreSQL-Image konnte nicht geladen werden. Bitte Netzwerk, Zugriff auf Docker Hub und freien Speicherplatz prüfen.': 'database-image',
    'CraftOS: Kein eindeutiger lokaler Web-Port.': 'local-port',
    'CraftOS: Datenbankeinrichtung fehlgeschlagen.': 'database-setup',
    'CraftOS: Datum des Prüfeinsatzes fehlt.': 'test-seed',
    'CraftOS: Monat der Zeitprüfung fehlt.': 'test-seed',
    'CraftOS: Ein Testdienst wurde unerwartet beendet.': 'test-service',
}


def lab_start_failure(output, returncode):
    stages = set()
    for line in output[-65536:].splitlines():
        if line in LAB_START_FAILURES:
            stages.add(LAB_START_FAILURES[line])
            continue
        service = re.fullmatch(r'CraftOS: Start von craftos-lab-[a-z0-9]{10}-(pg|app|osrm) fehlgeschlagen\.', line)
        if service:
            stages.add({'pg': 'database-start', 'app': 'application-start', 'osrm': 'routing-start'}[service[1]])
    stage = next(iter(stages)) if len(stages) == 1 else 'unknown'
    code = returncode if type(returncode) is int and -255 <= returncode <= 255 else 'unknown'
    cause = routing_failure_cause(output) if stage == 'routing-build' else None
    suffix = f', routing_phase={cause}' if cause else ''
    return f'Lab stopped before readiness (exit={code}, stage={stage}{suffix})'


def routing_failure_cause(output):
    # Only the launcher-normalized marker is considered; never report raw logs.
    candidates = [line for line in output[-65536:].splitlines()
                  if line.startswith('CraftOS-Lab-RoutingCause:')]
    if len(candidates) != 1:
        return None
    match = re.fullmatch(r'CraftOS-Lab-RoutingCause: (prepare\.(?:setup|index|install|sources|download|verify|headers)|compile\.(?:extract|configure|ninja|verify))', candidates[0])
    return match[1] if match else None


# Only exact, fixed launcher phases; no captured output, arguments or paths.
LAB_PHASES = frozenset({
    'engine', 'application-build', 'routing-integrity', 'routing-build',
    'database-image', 'database-start', 'routing-start', 'application-start',
    'routing-readiness', 'database-setup', 'test-seed', 'test-metadata',
})


def lab_phase(output):
    for line in reversed(output.splitlines()):
        if line.startswith('CraftOS-Lab-Phase: '):
            phase = line.removeprefix('CraftOS-Lab-Phase: ')
            if phase in LAB_PHASES:
                return phase
    return 'unknown'


def lab_tail(log):
    size = os.fstat(log.fileno()).st_size
    return os.pread(log.fileno(), min(size, 65536), max(0, size - 65536)).decode(errors='replace')


def stop_lab(process, *, startup_failed, timeout=60):
    try:
        _stop_lab(process, startup_failed=startup_failed, timeout=timeout)
    except OSError:
        # Keep the original error and avoid OS-dependent paths/arguments in CI.
        raise RuntimeError('Lab shutdown failed; graceful cleanup not verified') from None


def _stop_lab(process, *, startup_failed, timeout):
    # The launcher has its own new session, never the CI runner's process
    # group. During startup Bash may be waiting for an engine child; interrupt
    # that child too to allow the existing label-checked EXIT trap to run.
    if process.poll() is not None:
        return
    try:
        if startup_failed:
            os.killpg(process.pid, signal.SIGINT)
        else:
            process.send_signal(signal.SIGINT)
    except ProcessLookupError:
        pass
    try:
        process.wait(timeout=timeout)
    except subprocess.TimeoutExpired:
        # A wedged engine may prevent graceful cleanup. Stop only the own
        # session's process group; never prune containers or unrelated state.
        try:
            os.killpg(process.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            raise RuntimeError('Lab shutdown timed out; own process could not be reaped') from None
        raise RuntimeError('Lab shutdown timed out; graceful cleanup not verified') from None


def inspect_project_times(call, access, tenant):
    projects = f'/{tenant}/projects'
    project, = call(None, projects + '/overview?term=PR-52', access=access)['items']
    path = f"{projects}/customers/{project['customerId']}/projects/{project['id']}/file"
    record = call(None, path, access=access)
    orders = {row['id']: row['number'] for row in record['orders']}
    times = {group['packageId']: next(m for m in group['measures'] if m['metric'] == 'time')
             for group in record['analysis']['packages']}
    values = {row['id']: row for row in record['values'] if row['metric'] == 'time'}
    expected = {
        ('AU-207', 'Außenleuchten montieren'): ('207-1', '4', '4.5'),
        ('AU-207', 'Lichtsteuerung prüfen'): ('207-2', '2', '1.5'),
        ('AU-208', 'Unterverteilung erneuern'): ('208-1', '6', '5.5'),
    }
    for package in record['packages']:
        position, planned, actual = expected.pop((orders[package['orderId']], package['title']))
        time_row = times[package['id']]
        sources = [values.pop(key) for key in time_row['sources']]
        if (time_row['planned'] != planned or time_row['pending'] != 1 or time_row['actual'] is not None
                or time_row['difference'] is not None
                or any(v['packageId'] != package['id'] or v['approvedAt'] for v in sources)
                or {(v['stage'], v['source'], v['amount']) for v in sources} != {
                    ('plan', 'Plan ' + position, planned), ('actual', 'Rapport ' + position, actual)}):
            raise RuntimeError('Unexpected project hours or source assignment')
    if expected or values:
        raise RuntimeError('Expected exactly three packages with two time sources each')
    return project, orders


def inspect_invoice_draft(call, access, tenant, project, orders, first):
    # Resolve the same seeded order afresh in each disposable database.
    order_id, = [key for key, number in orders.items() if number == 'AU-207']
    company, customer = project['companyId'], project['customerId']
    billing = f'/{tenant}/billing/companies/{company}'
    path = f'{billing}/customers/{customer}/orders/{order_id}'
    source = call(None, path, access=access)
    page = call(None, billing, access=access)
    order, recipient = source['order'], source['recipient']
    rule, = page['rules']
    if (source['fileId'] is not None or page['items'] != [] or page['next'] is not None or page['lastSequence'] != 0
            or order['orderId'] != order_id or order['number'] != 'AU-207' or order['edition'] != 1
            or order['net'] != '120.00' or not recipient['current'] or not recipient['route']
            or recipient['route']['buyerReference'] != 'KAI-207'
            or rule['taxBasisPoints'] != 1900 or not rule['approvalRequired'] or rule['autoDispatch']):
        raise RuntimeError('Expected AU-207 ready for its first draft in a fresh lab')
    if not first:
        return

    draft = {'customerId': customer, 'orderId': order_id, 'contractId': order['contractId'],
             'recipientRevision': recipient['route']['revision'], 'ruleRevision': rule['revision'],
             'serviceDate': order['agreedDate'], 'subject': order['title'], 'months': 0, 'propertyService': False}
    saved = call(None, billing + '/files', access=access, method='POST',
                 body={'requestId': str(uuid4()), 'draft': draft})
    page = call(None, billing, access=access)
    if (not saved['id'] or saved['status'] != 'draft' or saved['revision'] != 1
            or saved['invoices'] != [] or saved['approval'] is not None
            or page['lastSequence'] != 0 or page['next'] is not None or len(page['items']) != 1):
        raise RuntimeError('Expected exactly one unissued draft in the first lab')
    item = page['items'][0]
    if (item['id'] != saved['id'] or item['status'] != 'draft' or item['orderNumber'] != 'AU-207'
            or item['gross'] != '142.80' or item['lastNumber'] is not None
            or call(None, path, access=access)['fileId'] != saved['id']):
        raise RuntimeError('AU-207 did not retain the saved draft')


def inspect_planning_review(call, access, tenant, company, person, first):
    path = f'/{tenant}/personnel/companies/{company}/employees/{person}'
    qualifications = call(None, path + '/qualifications', access=access)
    kind, = qualifications['types']
    assignment, = qualifications['history']
    absence, = call(None, path + '/absences', access=access)
    # The assignment holds the actual seed day, independent of the clock during inspection.
    day = assignment['validFrom']
    if (not kind['active'] or kind['name'] != 'Labormontage' or assignment['qualificationId'] != kind['id']
            or assignment['revoked'] or assignment['validThrough'] != day or absence['revoked']
            or absence['details'] != {'kind': 'school', 'from': day, 'through': day, 'allDay': False,
                                      'startAt': '11:15', 'endAt': '11:45'}):
        raise RuntimeError('Missing fresh qualification or absence')

    calendar = f'/{tenant}/scheduling/companies/{company}/appointments?from={day}&days=1'
    booking, = call(None, calendar, access=access)['entries']
    plan = booking['plan']
    if (booking['employeeId'] != person or booking['revision'] != 1 or plan['title'] != 'Prüfeinsatz Nordhafen'
            or plan['day'] != day or plan['at'] != '11:00' or plan['minutes'] != 60
            or not booking.get('availabilityReview') or booking.get('qualificationReview')):
        raise RuntimeError('Expected only the availability hint on the original booking')

    if first:
        def revoke(resource, entry, expected):
            call(None, f"{path}/{resource}/{entry['id']}/revoke", method='POST', access=access,
                 body={'revision': entry['revision']})
            if call(None, calendar, access=access)['entries'] != [expected]:
                raise RuntimeError('Expected independent review hints without changing the booking')

        both = booking | {'qualificationReview': True}
        revoke('qualifications', assignment, both)
        revoke('absences', absence, {k: v for k, v in both.items() if k != 'availabilityReview'})
    return '.'.join(reversed(day.split('-')))


def inspect_own_allocations(call, access, tenant, path, first):
    peer, = call(None, f'/{tenant}/permissions', access=access)['members']
    rights = {'timetracking.self.read', 'timetracking.self.write', 'timetracking.self.allocate',
              'timetracking.billability.set', 'crm.customers.read', 'crm.properties.read',
              'projects.directory.read', 'projects.orders.read'}
    if peer['roleIds'] or set(peer['allow']) != rights or set(peer['effective']) != rights:
        raise RuntimeError('Expected only individual time allocation permissions in Nordhafen')

    sheet = call(None, path, access=access)
    result = call(None, path + '/allocations', access=access)
    totals = {'assigned': '45000000000', 'billable': '27000000000', 'nonBillable': '18000000000'}
    if (sheet['intervals'] != [{'kind': 'Work', 'start': '2026-01-16T07:00:00Z', 'end': '2026-01-16T09:00:00Z'}]
            or not result['canAllocate'] or result['workTicks'] != '72000000000' or result['totalsTicks'] != totals):
        raise RuntimeError('Expected two hours of work, 75 minutes assigned and 45 billable')

    project, = call(None, f'/{tenant}/projects/overview?term=PR-240', access=access)['items']
    customer, project_id = project['customerId'], project['id']
    file = f'/{tenant}/projects/customers/{customer}/projects/{project_id}/file'
    choices = call(None, f'{path}/activities?customerId={customer}&projectId={project_id}', access=access)
    tasks = {row['title']: row['taskId'] for row in choices['items']}
    entries = [(row['activity']['taskId'], row['activity']['orderNumber'], row['start'], row['end'], row['billable'])
               for row in result['items']]
    if (len(choices['items']) != 2 or call(None, file, access=access)['values']
            or result['projects'] != [{'id': project_id, 'label': 'PR-240 · Hofbeleuchtung', 'totalsTicks': totals}]
            or entries != [(tasks['Montage'], 'AU-240', '2026-01-16T07:00:00Z', '2026-01-16T07:45:00Z', True),
                           (tasks['Prüfung'], 'AU-240', '2026-01-16T07:45:00Z', '2026-01-16T08:15:00Z', False)]):
        raise RuntimeError('Expected two open activities and no project actuals')
    if first:
        call(None, path + '/allocations', access=access, method='POST', expected=201, body={
            'requestId': str(uuid4()), 'customerId': customer, 'projectId': project_id,
            'projectRevision': choices['projectRevision'], 'taskId': tasks['Prüfung'],
            'start': '2026-01-16T09:15:00+01:00', 'end': '2026-01-16T09:30:00+01:00', 'billable': True})
        updated = call(None, path + '/allocations', access=access)
        if (updated['workTicks'] != result['workTicks'] or updated['totalsTicks'] != {
                'assigned': '54000000000', 'billable': '36000000000', 'nonBillable': '18000000000'}
                or call(None, path, access=access) != sheet or call(None, file, access=access)['values']):
            raise RuntimeError('The extra assignment must preserve work and leave project values empty')


def inspect_north(call, access, tenant, first):
    company, = call(None, f'/{tenant}/organization/search', method='POST',
                    body={'query': ''}, access=access)['items']
    staff = f"/{tenant}/personnel/companies/{company['id']}/employees"
    person, = call(None, staff + '?term=NH-217', access=access)['employees']
    if (person['name'] != 'Alex Beispiel' or not person['active']
            or not person['membershipId'] or person['teamId'] is not None):
        raise RuntimeError('Expected an active personal example outside the installation team')
    path = f"/{tenant}/time-tracking/companies/{company['id']}/me/timesheets"
    page = call(None, path, access=access)
    if not page['canRecord'] or not page.get('canViewAllocations') or page['next'] or len(page['items']) != 2:
        raise RuntimeError('Expected two fresh personal recordings with allocation access')
    sheets = {row['start']: path + '/' + row['id'] for row in page['items']}
    sheet = call(None, sheets['2026-01-15T06:30:00Z'], access=access)
    intervals = [(row['kind'], row['start'], row['end']) for row in sheet['intervals']]
    if (intervals != [
            ('Travel', '2026-01-15T06:30:00Z', '2026-01-15T07:00:00Z'),
            ('Work', '2026-01-15T07:00:00Z', '2026-01-15T09:00:00Z'),
            ('Break', '2026-01-15T09:00:00Z', '2026-01-15T09:15:00Z'),
            ('Work', '2026-01-15T09:30:00Z', '2026-01-15T11:00:00Z')]
            or sheet['start'] != intervals[0][1] or sheet['end'] != intervals[-1][2]
            or sheet['totalsTicks'] != {'work': '126000000000', 'travel': '18000000000', 'break': '9000000000'}):
        raise RuntimeError('Unexpected personal time intervals or durations')
    inspect_own_allocations(call, access, tenant, sheets['2026-01-16T07:00:00Z'], first)
    return inspect_planning_review(call, access, tenant, company['id'], person['id'], first)


def time_scope(call, tenant, owner):
    company, = call(None, f'/{tenant}/organization/search', method='POST',
                    body={'query': ''}, access=owner)['items']
    return f"/{tenant}/time-tracking/companies/{company['id']}"


def inspect_week(call, tenant, editor, member, first, browser):
    peer, = call(None, f'/{tenant}/permissions', access=editor)['members']
    rights = {'timetracking.self.read', 'timetracking.self.evaluate'}
    if peer['roleIds'] or set(peer['allow']) != rights or set(peer['effective']) != rights:
        raise RuntimeError('Expected only personal reading and evaluation in Wochenwerk')
    company, = call(None, f'/{tenant}/organization/search', access=editor, method='POST',
                    body={'query': ''})['items']
    staff = f"/{tenant}/personnel/companies/{company['id']}"
    person, = call(None, staff + '/employees?term=WW-01', access=editor)['employees']
    if not person['active'] or person['membershipId'] != peer['membershipId']:
        raise RuntimeError('Expected the second account to own the recording')
    models = staff + '/work-models'
    links = f"{staff}/employees/{person['id']}/work-assignments"
    own = f"/{tenant}/time-tracking/companies/{company['id']}/me"
    day = own + '/work-days/2027-01-18'
    call(None, day, access=editor, expected=403)
    call(None, models, access=member, expected=403)
    call(None, links, access=member, expected=403)
    model, = call(None, models, access=editor)
    link, = call(None, links, access=editor)
    page = call(None, own + '/timesheets', access=member)
    sheet, = page['items']
    detail = f"{own}/timesheets/{sheet['id']}"
    original = call(None, detail, access=member)
    if (page['canRecord'] or not page.get('canEvaluateDay') or page['next']
            or model['revision'] != 1 or link['revision'] != 1 or link['revoked']
            or link['details'] != {'modelId': model['id'], 'modelRevision': 1,
                                   'from': '2027-01-18', 'untilExclusive': '2027-01-19'}):
        raise RuntimeError('Expected one fresh model and a read-only recording')

    def check(version):
        view = call(None, day, access=member)
        applied = view['model']
        shift, = view['shifts']
        if (view['status'] != 'Available' or applied['modelId'] != model['id']
                or applied['assignmentId'] != link['id'] or applied['modelRevision'] != version
                or applied['assignmentRevision'] != version or applied['maximumShiftMinutes'] != 110
                or not applied['creditWork'] or applied['creditTravel'] != (version == 1)
                or applied['creditBreak'] != (version == 2)
                or view['totalsTicks'] != {'work': '54000000000', 'travel': '18000000000', 'break': '9000000000'}
                or view['gapsTicks'] != '27000000000' or view['targetTicks'] != '66000000000'
                or view['creditedTicks'] != ('72000000000' if version == 1 else '63000000000')
                or view['differenceTicks'] != ('6000000000' if version == 1 else '-3000000000')
                or shift['sheetId'] != sheet['id'] or not shift['rulesClear']
                or [w['kind'] for w in shift['warnings']] != (['MaximumPerShift'] if version == 1 else [])):
            raise RuntimeError('Unexpected personal day totals, versions or warning')

    check(1)
    if first and not browser:
        call(None, models + '/' + model['id'], access=editor, method='POST', body={
            'revision': 1, 'details': model['details'] | {'creditTravel': False, 'creditBreak': True}})
        check(1)  # A new model alone must not affect an existing assignment.
        call(None, links + '/' + link['id'], access=editor, method='POST', body={
            'revision': 1, 'details': link['details'] | {'modelRevision': 2}})

    def after_review():
        check(2)
        if call(None, detail, access=member) != original:
            raise RuntimeError('The new assignment changed the personal recording')

    return after_review


def fresh_period(call, tenant, month, owner, reviewer):
    peer, = call(None, f'/{tenant}/permissions', access=owner)['members']
    rights = {'timetracking.self.read', 'timetracking.periods.read', 'timetracking.periods.decide'}
    if peer['roleIds'] or set(peer['allow']) != rights or set(peer['effective']) != rights:
        raise RuntimeError('Expected only the three individual period review permissions')
    scope = time_scope(call, tenant, owner)
    periods = scope + '/periods'
    path = scope + '/me/periods/' + month
    view = call(None, path, access=owner)
    review = call(None, periods, access=reviewer)
    totals = {'work': '72000000000', 'travel': '18000000000', 'break': '9000000000', 'gaps': '3000000000'}
    if (view['month'] != month or view['items'] or not view['preview'] or view['blocked']
            or view['current']['totalsTicks'] != totals or review['items'] or not review['canDecide']):
        raise RuntimeError('Expected an unsubmitted month matching the printed hint')
    return path, periods, view


def approve_period(call, owner, reviewer, path, periods, view):
    receipt = call(None, path, access=owner, method='POST', expected=201,
                   body={'requestId': str(uuid4()), 'preview': view['preview']})
    pending, = call(None, periods, access=reviewer)['items']
    if (call(None, periods, access=owner)['items'] or pending['id'] != receipt['id']
            or pending['report'] != view['current'] or pending['version'] != 1):
        raise RuntimeError('Expected independent review of the original submission')
    call(None, f"{periods}/{receipt['id']}/decision", access=reviewer, method='POST', expected=201,
         body={'requestId': str(uuid4()), 'approved': True})


def inspect_reviews(call, tenant, period_tenant, month, owner, reviewer, address, first, browser):
    path, periods, view = fresh_period(call, period_tenant, month, owner, reviewer)
    scope = time_scope(call, tenant, owner)
    own = scope + '/me/timesheets'
    queue = scope + '/corrections'
    sheet, = call(None, own, access=owner)['items']
    history = f"{own}/{sheet['id']}/corrections"
    pending = call(None, history, access=owner)
    original = pending['original']
    item, = pending['items']
    request = item['request']
    review = call(None, queue, access=reviewer)
    if (pending['version'] != 0 or pending['effective'] != original or item['decision'] is not None
            or original['totalsTicks']['work'] != '72000000000' or original['start'] != '2027-05-04T06:00:00Z'
            or original['end'] != '2027-05-04T08:00:00Z' or request['proposedEnd'] != '2027-05-04T07:30:00Z'
            or request['reason'] != 'Montage früher beendet' or not review['canDecide']
            or review['items'] != [request] or call(None, queue, access=owner)['items']):
        raise RuntimeError('Expected an independent pending 120 to 90 minute correction')
    if not first:
        return  # The second fresh database must have the original pending request again.

    if browser:
        # Only stdin carries credentials. No argv, environment, files or captured browser output.
        result = subprocess.run(['node', 'lab-corrections.ts'], cwd=ROOT / 'tests/e2e', timeout=120,
                                input=json.dumps(dict(address=address, owner=owner, reviewer=reviewer, month=month)),
                                text=True,
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                env={key: os.environ[key] for key in ('HOME', 'PATH', 'PLAYWRIGHT_BROWSERS_PATH')
                                     if key in os.environ})
        if result.returncode:
            stages = {2: 'original request', 3: 'independent approval', 4: 'reopening', 5: 'declined follow-up',
                      6: 'month submission', 7: 'month review', 8: 'approved month after reopening',
                      9: 'weekly model read', 10: 'new weekly version', 11: 'weekly assignment',
                      12: 'reopened day'}
            raise RuntimeError('Lab Chromium failed during ' + stages.get(result.returncode, 'browser setup'))
    else:
        approve_period(call, owner, reviewer, path, periods, view)
        call(None, f"{queue}/{request['id']}/decision", access=reviewer, method='POST', expected=201,
             body={'requestId': str(uuid4()), 'approved': True})

    approved = call(None, path, access=owner)
    entry, = approved['items']
    if (approved['blocked'] != 'Unchanged' or approved['current'] != view['current']
            or entry['submission']['report'] != view['current'] or entry['submission']['version'] != 1
            or not entry['decision']['approved'] or call(None, periods, access=reviewer)['items']):
        raise RuntimeError('Expected an approved first version with unchanged times')
    current = call(None, history, access=owner)
    if (current['version'] != 1 or current['original'] != original
            or current['effective']['totalsTicks']['work'] != '54000000000'
            or current['effective']['end'] != request['proposedEnd']
            or current['items'][-1]['request'] != request
            or [row['decision']['approved'] for row in current['items']] != ([False, True] if browser else [True])
            or call(None, queue, access=reviewer)['items']):
        raise RuntimeError('Expected 90 minutes with unchanged original and completed review')


def lab_access_commands(output, engine):
    # Derive the run independently from the build log, never from the command to execute.
    runs = re.findall(r' tail -f /tmp/craftos-lab\.([a-zA-Z0-9]{10})/build\.log$', output, re.MULTILINE)
    lines = [line for line in output.splitlines() if line.strip().startswith('env -i ')]
    if len(runs) != 1 or len(lines) != 3:
        raise RuntimeError('Expected one local lab profile and three access commands')
    scratch = Path('/tmp/craftos-lab.' + runs[0])
    if scratch.is_symlink() or not scratch.is_dir() or scratch.stat().st_uid != os.geteuid():
        raise RuntimeError('Expected a local lab directory owned by the current user')
    name = 'craftos-lab-' + runs[0].lower()
    runtime = os.environ.get('XDG_RUNTIME_DIR') or f'/run/user/{os.geteuid()}'
    profile = ['env', '-i', 'PATH=' + os.environ['PATH'], 'HOME=' + os.environ['HOME'],
               'XDG_RUNTIME_DIR=' + runtime, f'DOCKER_CONFIG={scratch}/docker', f'REGISTRY_AUTH_FILE={scratch}/auth.json']
    engines = [engine]
    if engine == ['docker']:
        sockets = [Path(f'/run/user/{os.geteuid()}/docker.sock'), Path('/var/run/docker.sock')]
        engines = [['docker', '--host', f'unix://{path}'] for path in sockets if path.is_socket()]
    show, review, renew = map(shlex.split, lines)
    for cli in engines:
        prefix = [*profile, *cli, 'exec', name + '-app', 'python3', '-IB', '/lab/tools/test_lab.py']
        if (show == [*prefix, '--show-access', name] and review == [*prefix, '--show-review-access', name]
                and renew == [*prefix, '--renew-access', name]):
            return name, show, review, renew
    raise RuntimeError('Unexpected local lab access command')


def read_access(command, output):
    result = subprocess.run(command, capture_output=True, text=True, timeout=15)
    access = result.stdout.strip()
    if result.returncode or not re.fullmatch('[a-f0-9]{64}', access) or access in output:
        raise RuntimeError('Expected a private development account')
    return access


def inspect_lab(output, engine, first, browser):
    from tenancy_smoke import client
    if __package__:
        from .lab_warning_checks import inspect_warnings
    else:
        from lab_warning_checks import inspect_warnings

    address = re.search(r'http://127\.0\.0\.1:([0-9]+)/mandanten', output)
    if not address or not 1024 <= int(address[1]) <= 65535:
        raise RuntimeError('Missing loopback URL')
    name, show, review, renew = lab_access_commands(output, engine)
    with build_opener(ProxyHandler({})).open(address[0], timeout=10) as response:
        if response.status != 200 or b'CraftOS' not in response.read():
            raise RuntimeError('No CraftOS web client')
    access = read_access(show, output)
    reviewer = read_access(review, output)
    call = client(address[0].removesuffix('/mandanten'), None)
    rows = call(None, '/choices', access=access)['items']
    expected = CUSTOMERS.keys() | {CORRECTIONS, PERIODS, WEEK, WARNINGS}
    if len(rows) != len(expected) or {row['name'] for row in rows} != expected:
        raise RuntimeError('Expected exactly the fresh demo tenants')
    warning_tenant, = [row['id'] for row in rows if row['name'] == WARNINGS]
    correction_tenant, = [row['id'] for row in rows if row['name'] == CORRECTIONS]
    week_tenant, = [row['id'] for row in rows if row['name'] == WEEK]
    period_tenant, = [row['id'] for row in rows if row['name'] == PERIODS]
    month, = re.findall(r'Eigene Monatszeiten → ([0-9]{4}-(?:0[1-9]|1[0-2]))$', output, re.MULTILINE)
    for row in rows:
        if row['name'] in (CORRECTIONS, PERIODS, WEEK, WARNINGS):
            continue
        result = call(None, '/' + row['id'] + '/search', access=access, method='POST',
                      body={'query': CUSTOMERS[row['name']]})
        if result['customers'] != 1:
            raise RuntimeError('Missing sample customer')
        if row['name'] == 'Elbwerk · Einkauf und Lager':
            project, orders = inspect_project_times(call, access, row['id'])
            inspect_invoice_draft(call, access, row['id'], project, orders, first)
        elif row['name'] == 'Nordhafen · Einsatzplanung':
            if __package__:
                from .local_routing_smoke import inspect_routing
            else:
                from local_routing_smoke import inspect_routing
            inspect_routing(call, access, reviewer, row['id'], first, browser, address[0], lab=(name, show))
            day = inspect_north(call, access, row['id'], first)
            if f'Prüfeinsatz Nordhafen · {day} · 11:00–12:00 Uhr in Berlin' not in output:
                raise RuntimeError('Launcher date does not match the stored booking')
    identity = call(None, access=access)['userId']
    peer = call(None, access=reviewer)['userId']
    if identity == peer:
        raise RuntimeError('Expected two separate lab identities')
    if first:
        call(None, access=access, method='POST', expected=201,
             body={'name': 'Nur im ersten Lauf', 'requestId': str(uuid4())})
        tenants = call(None, '/choices', access=access)['items']
        if len(tenants) != len(expected) + 1:
            raise RuntimeError('Test change did not persist during the first session')
        renewed = read_access(renew, output)
        renewed_peer = read_access(review, output)
        if len({access, reviewer, renewed, renewed_peer}) != 4 or read_access(show, output) != renewed:
            raise RuntimeError('Expected two distinct renewed values')
        if (call(None, access=renewed)['userId'] != identity or call(None, access=renewed_peer)['userId'] != peer
                or call(None, '/choices', access=renewed)['items'] != tenants):
            raise RuntimeError('Renewal must preserve both identities and all current tenants')
        access, reviewer = renewed, renewed_peer
    verify_change = inspect_week(call, week_tenant, access, reviewer, first, browser)
    inspect_reviews(call, correction_tenant, period_tenant, month, access, reviewer, address[0], first, browser)
    if first:
        verify_change()
    inspect_warnings(call, warning_tenant, access, reviewer, address[0], first, browser)
    return name


# The first rootless routing build includes signed snapshot package fetches
# and native compilation. CI measured prepare alone at 1074 s, versus
# previous successful 369–522 s, before compile (~225–254 s).
# Extend only the observed first Podman routing-build phase, not other
# build phases, the second run, or actual service readiness.
class LabReadinessBudget:
    def __init__(self, started, first_routing):
        self.started = started
        self.first_routing = first_routing
        self.deadline = started + 1200
        self.routing_seen = False
        self.startup_seen = False

    def observe(self, now, phase):
        if not self.first_routing or now >= self.deadline:
            return
        if phase == 'routing-build' and not self.routing_seen and not self.startup_seen:
            self.routing_seen = True
            self.deadline = self.started + 1800
        elif phase in {'database-image', 'database-start', 'routing-start', 'application-start',
                       'routing-readiness', 'database-setup', 'test-seed', 'test-metadata'} and not self.startup_seen:
            self.startup_seen = True
            self.deadline = min(self.deadline, now + 600)


def verify_lab(engine_name='podman', *, browser=True):
    if engine_name == 'podman':
        if __package__:
            from .lab_build import BuildObservation
            from .routing_build import RoutingObservation
        else:
            from lab_build import BuildObservation
            from routing_build import RoutingObservation

    engine = ['podman', '--remote=false'] if engine_name == 'podman' else ['docker']
    subprocess.run([*engine, '--version'], check=True)
    for first in (True, False):
        observation = BuildObservation() if engine_name == 'podman' else None
        routing_observation = RoutingObservation() if first and engine_name == 'podman' else None
        with tempfile.TemporaryFile() as log:
            process = subprocess.Popen(
                ['./test.sh', *(['--routing'] if first else []), '--engine', engine_name], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT,
                start_new_session=True)
            failure = None
            ready = False
            try:
                budget = LabReadinessBudget(time.monotonic(), first and engine_name == 'podman')
                while (now := time.monotonic()) < budget.deadline:
                    output = os.pread(log.fileno(), 65536, 0).decode(errors='replace')
                    code = process.poll()
                    if code is not None:
                        # Re-read a bounded tail after exit; the fixed fatal
                        # marker may have arrived after the preceding poll.
                        # Do not poll after exit: cleanup may have removed the
                        # private log. Preserve the last successful observation.
                        if observation:
                            observation.report(first)
                        if routing_observation:
                            routing_observation.failure_report()
                        raise RuntimeError(lab_start_failure(lab_tail(log), code))
                    budget.observe(now, lab_phase(output))
                    if observation:
                        observation.poll(output)
                    if routing_observation:
                        routing_observation.poll(output)
                    if 'Zugang privat halten' in output:
                        ready = True
                        break
                    time.sleep(1)
                else:
                    stage = lab_phase(lab_tail(log))
                    # Existing observers emit only allowlisted step labels and
                    # durations; reports are useful even before successful readiness.
                    if observation:
                        observation.report(first)
                    if routing_observation:
                        routing_observation.failure_report()
                    raise RuntimeError(f'Lab startup timed out (stage={stage})')
                name = inspect_lab(output, engine, first, browser)
                build, startup = lab_timing(output)
            except BaseException as exc:
                failure = exc
                raise
            finally:
                try:
                    stop_lab(process, startup_failed=not ready)
                except RuntimeError as cleanup_error:
                    if failure is None:
                        raise
                    failure.add_note(str(cleanup_error))
        if process.returncode:
            raise RuntimeError('Unexpected lab exit')
        for command, field, names in [
                (['ps', '-a'], 'Names', {name + '-pg', name + '-app', name + '-osrm'}),
                (['network', 'ls'], 'Name', {name})]:
            remaining = subprocess.check_output([*engine, *command, '--format', '{{.' + field + '}}'],
                                                text=True, timeout=30)
            if names.intersection(remaining.splitlines()):
                raise RuntimeError('Lab resources remained after SIGINT')
        print(f'ok - {engine_name} lab, localhost UI, test account, two customers, own times, allocations, planning review, '
              f'{"renewed accounts, extra tenant, correction and month approved, weekly revision 2" if first else "clean restart, pending correction, unsubmitted month, weekly revision 1"}, '
              f'{"warning confirmed and new revision open" if first else "fresh open warning"}, '
              f'{"Chromium, " if browser and first else ""}cleanup, '
              f'build_s={build} startup_s={startup}', flush=True)
        if observation:
            observation.report(first)
        if routing_observation:
            routing_observation.report()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', choices=('podman', 'docker'), default='podman')
    parser.add_argument('--browser', action='store_true', help='Also exercise the lab in the CI Chromium environment')
    args = parser.parse_args()
    verify_lab(args.engine, browser=args.browser)
