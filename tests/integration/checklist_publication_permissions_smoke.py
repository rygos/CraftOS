"""Assignment only, through the existing member editor on a disposable migrated Host."""
from uuid import uuid4


def verify_publication_permissions(call, require, personal, login, admin, member, legacy):
    right = 'fieldservice.checklists.publish'
    access = personal['access']

    def request(path, method='GET', body=None, expected=200):
        return call(None, path, method=method, body=body, expected=expected, access=access)

    existing = call('a', legacy)
    row = next(m for m in existing['members'] if m['userId'] == member)
    data = {'revision': existing['revision'], 'membershipId': row['membershipId'],
            'roleIds': [], 'allow': [], 'deny': []}
    for choice in ('allow', 'deny'):
        target = legacy + '/members/' + member
        call('a', target, method='PUT', body=data | {choice: [right]}, expected=403)
        request(target, 'PUT', data | {choice: [right]}, 403)
    require(call('a', legacy) == existing, 'Local administration and personal non-admin leave publication unchanged')

    tenant = request('', 'POST', {'name': 'Unterlagen', 'requestId': str(uuid4())}, 201)
    root = '/' + tenant['id']
    membership = root + '/members/' + member
    request(membership + '?revision=1', 'PUT')
    matrix = root + '/permissions'
    roles = matrix + '/roles'
    target = matrix + '/members/' + member
    role = {'revision': 0, 'name': 'Büro', 'permissions': ['groups.edit']}
    request(roles, 'POST', role | {'permissions': [right]}, 400)
    initial = request(roles, 'POST', role)
    rid = initial['roles'][0]['id']
    request(roles + '/' + rid, 'PUT', role | {'revision': 1, 'permissions': ['groups.edit', right]}, 400)
    row, = initial['members']
    require(row['userId'] == member and not any(row[k] for k in ('allow', 'deny', 'roleIds', 'effective')),
            'No publication by default, owner absent, role creation and update reject publication')
    ordinary = {'roleIds': [rid], 'membershipId': row['membershipId'],
                'allow': ['tenant.rename'], 'deny': ['crm.customers.read']}
    saved = request(target, 'PUT', ordinary | {'revision': 1})
    grant = ordinary | {'allow': [right, 'tenant.rename']}
    request(matrix + '/members/' + admin, 'PUT', grant | {'revision': 2}, 404)
    request(target, 'PUT', grant | {'revision': 2, 'deny': [right]}, 400)
    request(target, 'PUT', grant | {'revision': 2, 'membershipId': data['membershipId']}, 409)
    require(request(matrix) == saved, 'Self assignment, conflicting choices and stale membership leave all rights intact')
    assigned = request(target, 'PUT', grant | {'revision': 2})
    expected = saved['members'][0] | grant
    require(assigned == saved | {'revision': 3, 'members': [expected]}
            and expected['effective'] == ['groups.edit', 'tenant.rename'],
            'Only explicit Allow changes, existing roles, Deny and effective rights preserved')

    second = call(None, '/login', collection='auth', method='POST', body=login)
    access = second['access']
    request(target, 'PUT', ordinary | {'revision': 2}, 409)
    require(request(matrix) == assigned, 'Fresh personal login reads the assignment after a rejected stale removal')
    blocked = request(target, 'PUT', ordinary | {'revision': 3, 'deny': ordinary['deny'] + [right]})
    require(blocked['members'] == [saved['members'][0] | {'deny': ordinary['deny'] + [right]}],
            'Personal block preserves all other choices')
    request(target, 'PUT', grant | {'revision': 4})
    request(target, 'PUT', ordinary | {'revision': 5})
    require(request(matrix) == saved | {'revision': 6}, 'Explicit removal restores exactly the previous choices')
    removed, added = request(root + '/audit/permissions')['items'][:2]
    require(all(event['actorId'] == admin and event['targetId'] == member and event['action'] == 'permissions.assigned'
                for event in (added, removed)) and added['rights'] == grant and removed['rights'] == ordinary,
            'Member assignment and removal are attributable in the existing audit history')
    request(target, 'PUT', grant | {'revision': 6})
    request(membership + '?revision=2', 'DELETE')
    request(membership + '?revision=3', 'PUT')
    request(target, 'PUT', grant | {'revision': 7}, 409)
    replacement, = request(matrix)['members']
    require(replacement['membershipId'] != row['membershipId'] and replacement == row | {
        'membershipId': replacement['membershipId']}, 'No re-entry inheritance or stale assignment')
    call(None, '/' + second['sessionId'], collection='sessions', method='DELETE', access=access, expected=204)
    return access
