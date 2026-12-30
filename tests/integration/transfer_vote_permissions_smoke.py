"""Only the individual permission editor. No vote or transfer endpoint."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4


def verify_transfer_permissions(call, sql, require, hold_writes, wait_for_queued, personal,
                                admin, member, legacy_path, expired_binding):
    rights = ['timetracking.transfer.' + recipient + '.' + side + '.vote'
              for recipient in ('payroll', 'projects') for side in ('original', 'new')]
    access = personal['access']

    def direct(path, body, expected=200, bearer=access):
        return call(None, path, access=bearer, method='PUT', body=body, expected=expected)

    # Legacy tenant: the dev administrator may still edit ordinary rights, never these four.
    tenant = legacy_path.split('/')[1]
    existing = call('a', '/' + tenant + '/permissions')
    current = next(row for row in existing['members'] if row['userId'] == member)
    require(current['membershipId'] != expired_binding, 'Use the actual replacement membership')
    data = {'revision': existing['revision'], 'membershipId': current['membershipId'],
            'roleIds': [], 'allow': [], 'deny': []}
    for right in rights:
        for disposition in ('allow', 'deny'):
            attempted = data | {disposition: [right]}
            call('a', legacy_path, method='PUT', body=attempted, expected=403)
            direct(legacy_path, attempted, expected=403)
    require(call('a', '/' + tenant + '/permissions') == existing,
            'Neither a development administrator nor a signed-in non-administrator changes transfer rights')

    view = call(None, access=access, method='POST', expected=201,
                body={'name': 'Übergaberechte', 'requestId': str(uuid4())})
    tenant = view['id']
    path = '/' + tenant
    call(None, path + '/members/' + member + '?revision=1', access=access, method='PUT')
    matrix = path + '/permissions'
    roles = matrix + '/roles'
    role = {'name': 'Fachrolle', 'revision': 0, 'permissions': ['groups.edit']}
    for right in rights:
        call(None, roles, access=access, method='POST', body=role | {'permissions': [right]}, expected=400)
    created = call(None, roles, access=access, method='POST', body=role)
    rid = created['roles'][0]['id']
    for right in rights:
        direct(roles + '/' + rid, role | {'revision': 1, 'permissions': ['groups.edit', right]}, 400)
    row, = created['members']
    require(row['userId'] == member and row['effective'] == [] and created['revision'] == 1,
            'No creator, default or role assignment of any transfer permission')
    token = call(None, path + '/tokens', access=access, method='POST', body={'name': 'Probe', 'hours': 1})['secret']
    target = matrix + '/members/' + member
    data = data | {'revision': 1, 'membershipId': row['membershipId'], 'roleIds': [rid]}
    request = data | {'allow': [rights[0]]}
    direct(target, request, 403, token)
    direct(matrix + '/members/' + admin, request, 404)
    direct(target, request | {'membershipId': current['membershipId']}, 409)
    direct(target, request | {'deny': [rights[0]]}, 400)

    # Simulate an imported invalid role in this disposable fixture, then restore it.
    where = f"WHERE tenant_id='{tenant}' AND id='{rid}'"
    try:
        sql(f"UPDATE identity.permission_role SET permissions=array_append(permissions,'{rights[1]}') {where}")
        for revision, right in enumerate(rights, 1):
            saved = direct(target, data | {'revision': revision, 'allow': [right], 'deny': [rights[revision % 4]]})
            require(saved['revision'] == revision + 1 and saved['roles'] == created['roles']
                    and saved['members'][0]['effective'] == ['groups.edit', right],
                    'Direct Allow without Deny only, independent of imported role: ' + right)
    finally:
        sql(f"UPDATE identity.permission_role SET permissions=ARRAY['groups.edit'] {where}")

    direct(target, request, 409)
    removed = direct(target, data | {'revision': 5})
    require(removed['revision'] == 6 and removed['members'][0]['effective'] == ['groups.edit'],
            'Replacement revokes the direct vote choice without changing a legacy role')
    with ThreadPoolExecutor(max_workers=1) as pool:
        with hold_writes(tenant=tenant):
            waiting = pool.submit(direct, target, request | {'revision': 6}, None)
            wait_for_queued(1)
            call(None, '/' + personal['sessionId'], collection='sessions', method='DELETE', access=access, expected=204)
        require(waiting.result() == 401, 'Session revoked during tenant lock wait prevents the queued grant')
    direct(target, request | {'revision': 6}, 401)
    require(sql(f"SELECT revision FROM identity.permission_version WHERE tenant_id='{tenant}'").stdout.strip() == '6'
            and sql(f"SELECT count(*) FROM identity.permission_audit WHERE tenant_id='{tenant}' "
                    f"AND actor_id='{admin}' AND target_id='{member}' AND action='permissions.assigned'").stdout.strip() == '5',
            'Only committed personal assignments increment the revision and produce assignment audit rows')
    return token
