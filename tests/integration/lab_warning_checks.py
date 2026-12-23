"""Exercise Warnwerk via the actual lab web origin and two separate interactive accounts."""

import json
import os
from pathlib import Path
import subprocess
from uuid import uuid4


def inspect_warnings(call, tenant, worker, reviewer, address, first, browser):
    root = '/' + tenant
    for access in (worker, reviewer):
        if call(None, root, access=access)['canManage']:
            raise RuntimeError('Warnwerk needs two non-owner accounts')
        call(None, root + '/permissions', access=access, expected=403)
    company, = call(None, root + '/organization/search', method='POST', body={'query': ''}, access=worker)['items']
    staff = root + '/personnel/companies/' + company['id']
    employees = call(None, staff + '/employees', access=reviewer)['employees']
    people = {row['number']: row for row in employees}
    if (len(employees) != 2 or set(people) != {'WA-01', 'WA-02'} or not all(row['active'] for row in employees)
            or not people['WA-01']['branchId'] or people['WA-01']['branchId'] != people['WA-02']['branchId']):
        raise RuntimeError('Expected two active people in the same branch')
    links = f"{staff}/employees/{people['WA-01']['id']}/work-assignments"
    link, = call(None, links, access=reviewer)
    scope = root + '/time-tracking/companies/' + company['id']
    day = scope + '/me/work-days/2025-02-03'
    queue = scope + '/work-warnings/2025-02-03'
    action = queue + '/acknowledgements'
    month = scope + '/me/periods/2025-02'
    page = call(None, scope + '/me/timesheets', access=worker)
    row, = page['items']
    detail = scope + '/me/timesheets/' + row['id']
    sheet = call(None, detail, access=worker)
    approved = call(None, month, access=worker)
    entry, = approved['items']
    if (page['canRecord'] or not page.get('canEvaluateDay') or page.get('canReviewWarnings') or page['next']
            or sheet['start'] != '2025-02-03T08:00:00Z' or sheet['end'] != '2025-02-03T10:00:00Z'
            or approved['blocked'] != 'Unchanged' or not entry['decision']['approved']
            or entry['submission']['version'] != 1 or entry['submission']['report'] != approved['current']
            or approved['current']['totalsTicks'] != {'work': '72000000000', 'travel': '0', 'break': '0', 'gaps': '0'}):
        raise RuntimeError('Expected the original two hours and approved first month')
    call(None, links, access=worker, expected=403)
    call(None, queue, access=worker, expected=403)
    call(None, day, access=reviewer, expected=403)
    call(None, scope + '/periods', access=reviewer, expected=403)
    call(None, detail, access=reviewer, expected=404)

    def check(version, acknowledged):
        view = call(None, day, access=worker)
        shift, = view['shifts']
        warning, = shift['warnings']
        review = call(None, queue, access=reviewer)
        item, = review['items']
        if (view['model']['assignmentId'] != link['id'] or view['model']['assignmentRevision'] != version
                or view['model']['modelRevision'] != version or shift['sheetId'] != sheet['id']
                or warning['kind'] != 'MaximumPerShift' or warning['acknowledged'] is not acknowledged
                or warning['actualTicks'] != '72000000000' or not warning['reference']
                or warning['limitTicks'] != ('66000000000' if version == 1 else '69000000000')
                or not review['canAcknowledge'] or review['next'] or item['warning'] != warning
                or set(item) != {'subject', 'warning'} or call(None, detail, access=worker) != sheet
                or call(None, month, access=worker) != approved):
            raise RuntimeError('Unexpected warning revision, personal hours or approved monthly reference')
        return item

    initial = check(1, False)
    if not first:
        return  # The fresh second start must have the original unacknowledged revision.
    request = {'requestId': str(uuid4()), 'subject': initial['subject'], 'reference': initial['warning']['reference']}
    call(None, action, method='POST', body=request, access=worker, expected=403)
    if browser:
        # No access values in arguments, environment, reports or logs.
        result = subprocess.run(['node', 'lab-warning-review.ts'], cwd=Path(__file__).resolve().parents[1] / 'e2e',
                                input=json.dumps(dict(address=address, worker=worker, reviewer=reviewer)),
                                text=True, timeout=120, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                env={key: os.environ[key] for key in ('HOME', 'PATH', 'PLAYWRIGHT_BROWSERS_PATH')
                                     if key in os.environ})
        if result.returncode:
            raise RuntimeError(f'Warnwerk Chromium failed at step {result.returncode}')
    else:
        call(None, action, method='POST', body=request, access=reviewer, expected=201)
        call(None, action, method='POST', body=request, access=reviewer)
        if check(1, True)['warning']['reference'] != request['reference']:
            raise RuntimeError('Confirmation changed the warning reference')
        call(None, links + '/' + link['id'], method='POST', access=reviewer,
             body={'revision': 1, 'details': link['details'] | {'modelRevision': 2}})
    call(None, action, method='POST', body=request, access=reviewer, expected=409)
    if check(2, False)['warning']['reference'] == request['reference']:
        raise RuntimeError('A new assignment must create a new open warning')
