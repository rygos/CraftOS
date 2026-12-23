"""Paired catalog writer fixture, intentionally not registered in shared Host smoke.

Normal HTTP Create/Revise routes and actual runtime PostgreSQL. The only
direct configuration insertion is a synthetic test setup; the production
configuration authority/API remains unimplemented.
"""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_assembly_number_writer(base, accounts, sql, require):
    call = client(base, accounts)
    owner = call('a')['userId']
    peer = call('b')['userId']
    tenant = call('a', method='POST', expected=201,
                  body={'requestId': str(uuid4()), 'name': 'Nummernkreis Baugruppen'})['id']
    root = '/' + tenant
    endpoint = root + '/catalog/assemblies'
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    # The tenant/member IDs below come solely from this synthetic fixture.
    owner_member = sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{tenant}' AND user_id='{owner}'").stdout.strip()

    def post(body, expected=200, actor='a'):
        return call(actor, endpoint, method='POST', body=body, expected=expected)

    def revise(view, body, expected=200, actor='a'):
        return call(actor, endpoint + '/' + view['item']['id'] + '/versions',
                    method='POST', body=body, expected=expected)

    def permission(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={
            'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [],
            'allow': ['catalog.products.read', 'catalog.assemblies.read', *grants], 'deny': []})

    def floor():
        return sql(f"""SELECT coalesce(settings_revision,0),fence_revision,next_value
            FROM catalog.assembly_number_floor WHERE tenant_id='{tenant}'""").stdout.strip()

    def counts():
        return sql(f"""SELECT (SELECT count(*) FROM catalog.assembly_head WHERE tenant_id='{tenant}'),
            (SELECT count(*) FROM catalog.assembly_number_claim WHERE tenant_id='{tenant}'),
            (SELECT count(*) FROM catalog.assembly_create_receipt WHERE tenant_id='{tenant}')""").stdout.strip()

    service = {'kind': 'service', 'unit': 'STK', 'contents': {
        'name': 'Montage', 'reason': 'Muster', 'samples': [{'quantity': '2', 'minutes': '30'}]}}
    legacy = post(service | {'number': 'BG/5'})
    require(legacy['item']['number'] == 'BG/5' and floor() == '0|1|1' and counts() == '1|1|0',
            'Original manual request creates exact ledger without invented request receipt')
    manual = service | {'number': ' bg/6 ', 'requestId': str(uuid4())}
    original = post(manual)
    same = post(manual | {'number': 'BG/6'})
    require(same == original and floor() == '0|2|1' and counts() == '2|2|1',
            'Manual request identity recovers original normalized response without duplicate')
    post(manual | {'contents': service['contents'] | {'reason': 'Anderer Inhalt'}}, 409)
    changed = revise(original, {'revision': 1, 'contents': service['contents'] | {
        'name': 'Neue Montage', 'samples': [{'quantity': '2', 'minutes': '40'}]}})
    require(changed['item']['revision'] == 2 and post(manual) == original and floor() == '0|2|1',
            'Revision does not advance the floor; replay still returns first edition')

    # Synthetic scoped DB configuration only. No app endpoint/authority claim.
    sql(f"""BEGIN ISOLATION LEVEL REPEATABLE READ;
        SET LOCAL craftos.tenant_id='{tenant}'; SET LOCAL craftos.actor_id='{owner}';
        SET LOCAL craftos.membership_id='{owner_member}'; SET LOCAL craftos.operation='catalog.edit';
        SET LOCAL craftos.assembly_scope='read'; SET LOCAL craftos.assembly_numbers='config';
        INSERT INTO catalog.assembly_number_edition(tenant_id,revision,previous_revision,mode,pattern,digits,
            requested_first,historical_maximum,prior_fence,fence_revision,prior_floor,next_floor,actor_id,membership_id,reason,occurred_at)
        VALUES ('{tenant}',1,NULL,'automatic','BG/{{NR}}',1,1,6,2,3,1,7,'{owner}','{owner_member}','Synthetische Einstellung',clock_timestamp());
        COMMIT;""", role='craftos_host_runtime')
    require(floor() == '1|3|7' and post(manual) == original,
            'Previous manual receipt survives later configuration without renumbering')

    auto = service | {'number': None, 'requestId': str(uuid4()), 'numberSeriesRevision': 1}
    post(auto | {'numberSeriesRevision': None}, 409)
    post(auto | {'numberSeriesRevision': 0}, 409)
    post(auto | {'requestId': None}, 400)
    post(auto | {'number': 'BG/7'}, 400)
    fresh = post(auto)
    require(fresh['item']['number'] == 'BG/7' and post(auto) == fresh and floor() == '1|4|8' and counts() == '3|3|2',
            'Automatic request allocates exact historical successor and one protected receipt')
    post(auto | {'contents': service['contents'] | {'name': 'Andere Leistung'}}, 409)

    def bundle(kind, request_id, child=None):
        return {'number': None, 'requestId': request_id, 'numberSeriesRevision': 1,
                'kind': kind, 'unit': 'STK', 'contents': {'name': 'Satz', 'reason': 'Muster',
                    'parts': [{'quantity': '1', 'childEditionId': child or fresh['item']['editionId']}]}}

    # Same actor/request, different subtype or digest cannot adopt or make a
    # second receipt. Current subtype authorization is checked before replay.
    post(bundle('kit', auto['requestId']), 409)
    post(bundle('kit', str(uuid4()), str(uuid4())), 404)
    require(floor() == '1|4|8' and counts() == '3|3|2', 'Failed graph and cross-subtype request roll back every effect')
    permission(0, 'catalog.assemblies.edit')
    post(auto | {'requestId': str(uuid4())}, 403, 'b')
    kit_request = bundle('kit', str(uuid4()))
    kit = post(kit_request, actor='b')
    package = post(bundle('package', str(uuid4()), kit['item']['editionId']), actor='b')
    require(kit['item']['number'] == 'BG/8' and package['item']['number'] == 'BG/9' and
            floor() == '1|6|10' and counts() == '5|5|4',
            'Compose-only kit and package consume the same tenant number series')
    permission(1, 'catalog.installation.edit')
    post(kit_request, 403, 'b')
    measured = post(auto | {'requestId': str(uuid4())}, actor='b')
    require(measured['item']['number'] == 'BG/10' and floor() == '1|7|11',
            'Measure-only service uses the same series, lost compose right denies old replay')
    permission(2)
    post(auto | {'requestId': str(uuid4())}, 403, 'b')

    retry = auto | {'requestId': str(uuid4())}
    with ThreadPoolExecutor(2) as pool:
        statuses = list(pool.map(lambda _: post(retry, None), range(2)))
    require(all(status in (200, 409) for status in statuses) and 200 in statuses,
            'Concurrent identical request has a winner; old snapshot may conflict')
    replay = post(retry)
    require(replay['item']['number'] == 'BG/11' and floor() == '1|8|12' and counts() == '7|7|6',
            'Fresh exact retry recovers one original receipt after RR race')

    distinct = [auto | {'requestId': str(uuid4())} for _ in range(2)]
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda request: post(request, None), distinct))
    require(all(status in (200, 409) for status in results) and 200 in results,
            'RR distinct request race never acknowledges stale protected allocation')
    final = [post(request)['item']['number'] for request in distinct]
    require(set(final) == {'BG/12', 'BG/13'} and floor() == '1|10|14' and counts() == '9|9|8',
            'Fresh authorized distinct retries recover both exact unique allocations without floor gaps')
    return endpoint, retry, replay
