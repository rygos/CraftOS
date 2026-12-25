"""Role precedence, membership lifetime and direct network admission in the isolated host."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from http.client import HTTPConnection
from secrets import token_urlsafe
from urllib.parse import urlsplit
from uuid import uuid4
import json



def verify_feedback_invite_permission(call, require, user, access, password, other):
    """Existing targeted assignment/precedence only; no link endpoint or user data."""
    invite = 'portal.feedback.invite'
    owner = call('a')['userId']
    tenant = call('a', method='POST', expected=201,
                  body={'requestId': str(uuid4()), 'name': 'Synthetische Feedbackrechte'})
    path = '/' + tenant['id']
    members = path + '/members/'
    call('a', members + user + '?revision=1', method='PUT')
    call('a', members + other + '?revision=2', method='PUT')
    matrix = path + '/permissions'
    roles = matrix + '/roles'
    assignments = matrix + '/members/'
    initial = call('a', matrix)
    bindings = {m['userId']: m['membershipId'] for m in initial['members']}
    require(initial['revision'] == 0 and set(bindings) == {user, other}
            and all(not m['effective'] for m in initial['members']),
            'Feedback preparation has no automatic grant, including protected owner directory')
    created = call('a', roles, method='POST',
                   body={'revision': 0, 'name': 'Feedback-Vorbereitung', 'permissions': [invite]})
    role_id = created['roles'][0]['id']
    require(created['roles'][0]['permissions'] == [invite]
            and all(not m['effective'] for m in created['members']),
            'An unassigned feedback-only role does not grant anything')

    def assignment(target, revision, role_ids=(), allow=(), deny=()):
        return call('a', assignments + target, method='PUT',
                    body={'revision': revision, 'membershipId': bindings[target],
                          'roleIds': list(role_ids), 'allow': list(allow), 'deny': list(deny)})

    def effective(view):
        return {m['userId']: m['effective'] for m in view['members']}

    direct = assignment(user, 1, allow=[invite])
    require(effective(direct) == {user: [invite], other: []},
            'A targeted personal feedback grant adds only the exact new permission')
    own = call(None, path + '/privacy/disclose', method='POST', access=access,
               body={'scope': 'tenant', 'password': password})['copy']
    require(own['rights'] == {'roles': [], 'allow': [invite], 'deny': [], 'effective': [invite]}
            and own['membership']['membershipId'] == bindings[user],
            'Current synthetic personal membership resolves only its explicit feedback grant')
    call(None, path, access=access, method='PUT',
         body={'revision': 3, 'name': 'Keine Umbenennung'}, expected=403)
    call(None, path + '/organization/groups', access=access, method='POST',
         body={'revision': 3, 'name': 'Keine Gruppenrechte'}, expected=403)
    via_role = assignment(other, 2, role_ids=[role_id])
    require(effective(via_role) == {user: [invite], other: [invite]},
            'A deliberately assigned feedback-only role grants only this permission')
    denied = assignment(other, 3, role_ids=[role_id], deny=[invite])
    require(effective(denied) == {user: [invite], other: []},
            'Personal deny wins over the explicit feedback role')
    valid = {'revision': 4, 'membershipId': bindings[user], 'roleIds': [], 'allow': [invite], 'deny': []}
    call('a', assignments + owner, method='PUT', body=valid, expected=404)
    call('a', assignments + user, method='PUT', body=valid | {'membershipId': bindings[other]}, expected=409)
    call('a', assignments + user, method='PUT', body=valid | {'allow': ['portal.feedback.Invite']}, expected=400)
    call('b', assignments + user, method='PUT', body=valid, expected=403)
    call('a', members + user + '?revision=3', method='DELETE')
    call('a', members + user + '?revision=4', method='PUT')
    replacement = call('a', matrix)
    new_binding = next(m['membershipId'] for m in replacement['members'] if m['userId'] == user)
    require(new_binding != bindings[user] and effective(replacement) == {user: [], other: []},
            'Replacement membership never inherits the prior feedback grant')
    call('a', assignments + user, method='PUT', body=valid, expected=409)
    own = call(None, path + '/privacy/disclose', method='POST', access=access,
               body={'scope': 'tenant', 'password': password})['copy']
    require(own['membership']['membershipId'] == new_binding
            and own['rights'] == {'roles': [], 'allow': [], 'deny': [], 'effective': []},
            'Current replacement membership remains without feedback rights')


def verify_permissions(base, call, sql, require):
    person = call('a', collection='users', method='POST', expected=201,
                  body={'handle': 'planung.test', 'displayName': 'Planung'})
    uid = person['id']
    code = call('a', '/' + uid + '/activation', collection='users', method='POST')['code']
    login = {'handle': person['handle'], 'password': token_urlsafe(27), 'device': 'Planung'}
    access = call(None, '/activate', collection='auth', method='POST',
                  body={'code': code, 'password': login['password'], 'device': login['device']})['access']
    tenant = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Projektteam'})
    path = '/' + tenant['id']
    other = call('b')['userId']
    members = path + '/members/'
    call('a', members + other + '?revision=1', method='PUT')
    call('a', members + uid + '?revision=2', method='PUT')
    matrix = path + '/permissions'
    roles = matrix + '/roles'
    assignments = matrix + '/members/'
    role = {'revision': 0, 'name': 'Planung', 'permissions': ['tenant.rename']}
    call('b', matrix, expected=403)
    call('b', roles, method='POST', body=role, expected=403)
    call('b', path, method='PUT', body={'revision': 3, 'name': 'Unzulässig'}, expected=403)
    call('a', roles, method='POST', body=role | {'permissions': ['users.manage']}, expected=400)
    initial = call('a', matrix)
    require(initial['revision'] == 0 and {m['userId'] for m in initial['members']} == {uid, other},
            'Role administration excludes the protected tenant owner and unrelated accounts')
    created = call('a', roles, method='POST', body=role)
    rid = created['roles'][0]['id']
    call('a', roles, method='POST', body=role, expected=409)
    bindings = {m['userId']: m['membershipId'] for m in created['members']}
    give = {'membershipId': bindings[other], 'revision': 1, 'roleIds': [rid], 'allow': [], 'deny': []}
    call('a', assignments + str(uuid4()), method='PUT', body=give, expected=404)
    call('a', assignments + uid, method='PUT', body=give | {'membershipId': bindings[uid], 'roleIds': [str(uuid4())]}, expected=400)
    call('a', assignments + other, method='PUT', body=give)
    excepted = give | {'membershipId': bindings[uid], 'revision': 2, 'allow': ['groups.edit'], 'deny': ['tenant.rename']}
    call('a', assignments + uid, method='PUT', body=excepted | {'deny': ['groups.edit']}, expected=400)
    granted = call('a', assignments + uid, method='PUT', body=excepted)
    effective = {m['userId']: m['effective'] for m in granted['members']}
    require(effective == {other: ['tenant.rename'], uid: ['groups.edit']},
            'The same role yields different effective rights for two active members')
    own = call(None, path + '/privacy/disclose', method='POST', access=access, body={
        'scope': 'tenant', 'password': login['password']})['copy']
    require(own['rights'] == {'roles': ['Planung'], 'allow': ['groups.edit'], 'deny': ['tenant.rename'],
                              'effective': ['groups.edit']} and own['membership']['membershipId'] == bindings[uid]
            and other not in str(own) and bindings[other] not in str(own),
            'Disclosure contains only the current membership and effective individual rights')
    renamed = call('b', path, method='PUT', body={'revision': 3, 'name': 'Montage'})
    require(renamed['canRename'] and not renamed['canManage'] and not renamed['members'] and not renamed['memberIdentities'],
            'Delegated renaming does not reveal the member list')
    call(None, path, access=access, method='PUT', body={'revision': 4, 'name': 'Unzulässig'}, expected=403)
    call('b', members + uid + '?revision=4', method='DELETE', expected=403)
    groups = path + '/organization/groups'
    group = {'name': 'West', 'revision': 4}
    call('b', groups, method='POST', body=group, expected=403)
    org = call(None, groups, access=access, method='POST', body=group)
    require(org['revision'] == 5 and org['groups'][0]['name'] == 'West', 'Direct grant permits only group editing')
    call(None, path + '/organization/companies', access=access, method='POST',
         body={'revision': 5, 'name': 'Ost', 'seat': 'Kiel', 'legalForm': 'GmbH'}, expected=403)
    second = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Zweiter Betrieb'})
    peer = '/' + second['id']
    call('a', peer + '/members/' + other + '?revision=1', method='PUT')
    call('b', peer, method='PUT', body={'revision': 2, 'name': 'Unzulässig'}, expected=403)
    second_binding = call('a', peer + '/permissions')['members'][0]['membershipId']
    call('a', peer + '/permissions/members/' + other, method='PUT', body=give | {'revision': 0, 'membershipId': second_binding}, expected=400)

    def revise(name):
        return call('a', roles + '/' + rid, method='PUT', expected=None,
                    body={'name': name, 'permissions': ['groups.edit'], 'revision': 3})

    with ThreadPoolExecutor(max_workers=2) as pool:
        require(sorted(pool.map(revise, ['Nord', 'Süd'])) == [200, 409], 'A role edit commits exactly one revision')
    call('b', path, method='PUT', body={'revision': 5, 'name': 'Entzogen'}, expected=403)
    require(call('b', path)['canEditGroups'], 'Changing the role takes effect on the next request')
    call('a', members + other + '?revision=5', method='DELETE')
    call('a', members + other + '?revision=6', method='PUT')
    call('b', groups, method='POST', body=group | {'revision': 7}, expected=403)
    require(not call('b', path)['canEditGroups'], 'A fresh membership never inherits previous assignments')
    call('a', assignments + other, method='PUT', body=give | {'revision': 4}, expected=409)
    require(not call('b', path)['canEditGroups'], 'A stale administrator form cannot grant rights to a replacement membership')
    call('a', assignments + uid, method='PUT', body={'membershipId': bindings[uid], 'revision': 4, 'roleIds': [], 'allow': [], 'deny': []})
    call(None, groups, access=access, method='POST', body=group | {'revision': 7}, expected=403)
    require(sql(f"SELECT count(*) FROM identity.permission_audit WHERE tenant_id='{tenant['id']}'").stdout.strip() == '5',
            'Only committed role edits and assignments are audited')
    for table in ('permission_role', 'member_policy'):
        require(sql('SELECT count(*) FROM identity.' + table, 'craftos_host_runtime').stdout.strip() == '0',
                'No implicit tenant scope in ' + table)
    sql('ALTER TABLE identity.permission_audit ADD CONSTRAINT test_failure CHECK (revision < 6)')
    try:
        call('a', assignments + uid, method='PUT', body=excepted | {'revision': 5}, expected=503)
        require(call('a', matrix)['revision'] == 5, 'An audit failure rolls back the authorization change')
    finally:
        sql('ALTER TABLE identity.permission_audit DROP CONSTRAINT test_failure')

    verify_feedback_invite_permission(call, require, uid, access, login['password'], other)

    policy = 'network-policy'
    current = call('a', collection=policy)
    call('b', collection=policy, expected=403)
    rules = {'revision': current['revision'], 'allow': ['127.0.0.0/8', '::1/128'], 'deny': ['127.0.0.2/32']}
    call('a', collection=policy, method='PUT', body=rules | {'allow': ['::ffff:127.0.0.1/128']}, expected=400)
    call('b', collection=policy, method='PUT', body=rules, expected=403)
    for invalid in (['127.0.0.1/32'], ['abcd'], ['127.0.0.0/33']):
        call('a', collection=policy, method='PUT', body=rules | {'deny': invalid}, expected=400)

    def from_network(ip, target, payload=None):
        with closing(HTTPConnection(urlsplit(base).netloc, timeout=5, source_address=(ip, 0))) as client:
            headers = {'Content-Type': 'application/json', 'X-Forwarded-For': '127.0.0.1', 'Forwarded': 'for=127.0.0.1'}
            if payload is None:
                headers['Authorization'] = 'Bearer ' + access
            client.request('GET' if payload is None else 'POST', '/api/v1/' + target,
                           None if payload is None else json.dumps(payload), headers)
            with client.getresponse() as response:
                return response.status

    def apply_network(_):
        return call('a', collection=policy, method='PUT', body=rules, expected=None)

    with ThreadPoolExecutor(max_workers=2) as pool:
        require(sorted(pool.map(apply_network, range(2))) == [200, 409], 'A network change commits exactly one revision')
    saved = call('a', collection=policy)
    call('a', collection=policy, method='PUT', body=rules, expected=409)
    require(from_network('127.0.0.2', 'users/me') == 403 and from_network('127.0.0.2', 'auth/login', login) == 403,
            'Excluded loopback peer cannot sign in or use a valid session, irrespective of header values')
    require(from_network('127.0.0.3', 'users/me') == 200 and from_network('127.0.0.3', 'network-policy') == 403,
            'Admitted test network still requires the separate platform permission')
    narrow = call('a', collection=policy, method='PUT',
                  body={'revision': saved['revision'], 'allow': ['127.0.0.1/32'], 'deny': []})
    require(from_network('127.0.0.3', 'users/me') == 403, 'An explicit allow list excludes other addresses')
    call('a', collection=policy, method='PUT', body=current | {'revision': narrow['revision']})
    require(from_network('127.0.0.2', 'users/me') == 200 and
            sql("SELECT count(*) FROM identity.network_audit").stdout.strip() == '3',
            'An authorized administrator can restore network admission with an audit trail')
    return code, access, login['password']
