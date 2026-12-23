"""A separate lab tenant. Only the normal local API can issue the two members' grants."""

from contextlib import contextmanager
from secrets import token_urlsafe
from uuid import uuid4

TENANT = 'Warnwerk · Arbeitszeitwarnungen'
DAY = '2025-02-03'
READ = 'timetracking.self.read'
SELF = [READ, 'timetracking.self.evaluate', 'timetracking.self.submit']
REVIEW = [READ, 'timetracking.warnings.read', 'timetracking.warnings.acknowledge',
          'personnel.staff.read', 'personnel.staff.edit', 'personnel.workmodels.read', 'personnel.workmodels.edit']


@contextmanager
def setup_owner(call, users):
    # The development manifest continues to contain exactly the two interactive accounts.
    # Use the ordinary local invitation flow once. No third access file, command or log.
    row = call('a', collection='users', method='POST', expected=201,
               body={'handle': 'warnwerk.setup', 'displayName': 'Warnwerk Einrichtung'})
    if not row['id'] or row['id'] in users:
        raise RuntimeError('Expected a separate synthetic owner')
    path = '/' + row['id']
    try:
        invitation = call('a', path + '/activation', collection='users', method='POST')
        session = call(None, '/activate', collection='auth', method='POST', body={
            'code': invitation['code'], 'password': token_urlsafe(32), 'device': 'Warnwerk Einrichtung'})
        yield lambda route, **kw: call(None, route, access=session['access'], **kw)
    finally:
        # Normal suspension also revokes the setup session, including on partial failure.
        disabled = call('a', path, collection='users', method='PUT', body={
            'revision': row['revision'], 'displayName': row['displayName'], 'enabled': False})
        if disabled['id'] != row['id'] or disabled['enabled']:
            raise RuntimeError('Expected a retired lab owner')


def member_ids(rows, users):
    ids = {row['userId']: row['membershipId'] for row in rows}
    if (len(rows) != 2 or set(ids) != set(users) or len(set(ids.values())) != 2 or not all(ids.values())):
        raise RuntimeError('Expected exactly the two distinct interactive memberships')
    return ids


def seed_warning_review(call):
    worker, reviewer = users = (call('a')['userId'], call('b')['userId'])
    if worker == reviewer or not all(users):
        raise RuntimeError('Expected two distinct lab accounts')

    with setup_owner(call, users) as owner:
        tenant = owner('', method='POST', expected=201, body={'name': TENANT, 'requestId': str(uuid4())})
        root = '/' + tenant['id']
        for user in users:
            tenant = owner(f"{root}/members/{user}?revision={tenant['revision']}", method='PUT')
        permissions = root + '/permissions'
        members = member_ids(owner(permissions)['members'], users)

        def allow(user, rights):
            state = owner(permissions)
            if member_ids(state['members'], users) != members:
                raise RuntimeError('Unexpected change to lab memberships')
            updated = owner(permissions + '/members/' + user, method='PUT', body={
                'membershipId': members[user], 'revision': state['revision'], 'roleIds': [], 'allow': rights, 'deny': []})
            item, = [row for row in updated['members'] if row['userId'] == user]
            if item['roleIds'] or item['deny'] or set(item['effective']) != set(rights):
                raise RuntimeError('Unexpected lab permissions')

        companies = root + '/organization/companies'
        state = owner(companies, method='POST', body={
            'revision': tenant['revision'], 'name': 'Warnwerk Montage', 'legalForm': 'GmbH', 'seat': 'Hamburg'})
        company = state['selected']['id']
        org = companies + '/' + company
        for user in users:
            state = owner(org + '/members/' + user, method='PUT', body={'revision': state['revision']})
        branch, = owner(org + '/branches', method='POST', body={
            'revision': state['revision'], 'code': 'HH', 'name': 'Hamburg'})['selected']['branches']

        staff = f'{root}/personnel/companies/{company}'

        def add(user, number, name, job):
            return owner(staff + '/employees', method='POST', body={'number': number, 'details': {
                'name': name, 'job': job, 'branchId': branch['id'], 'teamId': None, 'active': True,
                'membershipId': members[user], 'changeAccount': True}})

        person = add(worker, 'WA-01', 'Eli Beispiel', 'Montage')
        add(reviewer, 'WA-02', 'Noa Beispiel', 'Personal')
        models = staff + '/work-models'
        profile = owner(models, method='POST', body={
            'name': 'Montagewoche', 'maximumShiftMinutes': 110, 'minimumRestMinutes': 600,
            'creditWork': True, 'creditTravel': False, 'creditBreak': False,
            'targets': dict(monday=110, tuesday=0, wednesday=0, thursday=0, friday=0, saturday=0, sunday=0)})
        owner(f"{staff}/employees/{person['id']}/work-assignments", method='POST', body={
            'modelId': profile['id'], 'modelRevision': 1, 'from': DAY, 'untilExclusive': '2025-02-04'})
        # Keep the first revision pinned until the user explicitly changes the assignment.
        owner(models + '/' + profile['id'], method='POST', body={
            'revision': 1, 'details': profile['details'] | {'maximumShiftMinutes': 115}})

        scope = f'{root}/time-tracking/companies/{company}'
        period = scope + '/me/periods/2025-02'
        allow(worker, [READ, 'timetracking.self.write'])
        try:
            hours = {'start': DAY + 'T09:00:00+01:00', 'end': DAY + 'T11:00:00+01:00'}
            call('a', scope + '/me/timesheets', method='POST', expected=201,
                 body={'requestId': str(uuid4()), **hours, 'intervals': [{'kind': 'Work', **hours}]})
        finally:
            allow(worker, SELF)

        # Establish a fixed comparison month via the actual independent approval flow.
        month = call('a', period)
        request = call('a', period, method='POST', expected=201,
                       body={'requestId': str(uuid4()), 'preview': month['preview']})
        allow(reviewer, [READ, 'timetracking.periods.read', 'timetracking.periods.decide'])
        try:
            call('b', f"{scope}/periods/{request['id']}/decision", method='POST', expected=201,
                 body={'requestId': str(uuid4()), 'approved': True})
        finally:
            allow(reviewer, REVIEW)
        owner(scope + '/work-warnings/' + DAY, expected=403)

    day = call('a', scope + '/me/work-days/' + DAY)
    shift, = day['shifts']
    warning, = shift['warnings']
    entry, = call('b', scope + '/work-warnings/' + DAY)['items']
    approved, = call('a', period)['items']
    if (any(call(actor, root)['canManage'] for actor in ('a', 'b')) or not approved['decision']['approved']
            or entry['warning'] != warning or warning['kind'] != 'MaximumPerShift' or warning['acknowledged']
            or warning['actualTicks'] != '72000000000' or warning['limitTicks'] != '66000000000'):
        raise RuntimeError('Expected a fresh warning with two independent lab memberships')
