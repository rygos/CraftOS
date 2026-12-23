"""Future real configuration-route integration fixture, not registered yet.

The eventual Host adapter must expose only the existing creator authority.
Use synthetic accounts and the same ordinary catalog Create path.
"""
from uuid import uuid4

from tenancy_smoke import client


def verify_assembly_number_configuration(base, accounts, sql, require):
    call = client(base, accounts)
    peer = call('b')['userId']
    tenant = call('a', method='POST', expected=201,
                  body={'requestId': str(uuid4()), 'name': 'Konfiguration Baugruppen'})['id']
    root = '/' + tenant
    series = root + '/catalog/number-series/assembly'
    assemblies = root + '/catalog/assemblies'

    def state():
        return sql(f"""SELECT coalesce(settings_revision,0),fence_revision,next_value
            FROM catalog.assembly_number_floor WHERE tenant_id='{tenant}'""").stdout.strip()

    def edition_count():
        return sql(f"SELECT count(*) FROM catalog.assembly_number_edition WHERE tenant_id='{tenant}'").stdout.strip()

    def preview(body, expected=200, actor='a'):
        return call(actor, series + '/preview', method='POST', body=body, expected=expected)

    def commit(body, token, reason='Start', expected=200, actor='a'):
        return call(actor, series, method='PUT', body=body | {'previewToken': token, 'reason': reason}, expected=expected)

    service = {'kind': 'service', 'unit': 'STK', 'contents': {
        'name': 'Montage', 'reason': 'Muster', 'samples': [{'quantity': '2', 'minutes': '30'}]}}

    owner_view = call('a', series)
    require(owner_view['kind'] == 'assembly' and owner_view['mode'] == 'manual' and owner_view['revision'] == 0
            and owner_view['canChange'] and owner_view['next'] == 1 and not state() and edition_count() == '0',
            'Tenant creator sees configuration defaults without creating persisted settings')
    require(call('b', series, expected=None) in (403, 404),
            'Foreign tenant account cannot read another tenant number configuration')
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    call('a', root + '/permissions/members/' + peer, method='PUT', body={
        'membershipId': member['membershipId'], 'revision': 0, 'roleIds': [],
        'allow': ['catalog.products.read', 'catalog.assemblies.read', 'catalog.assemblies.edit',
                  'catalog.installation.edit'], 'deny': []})
    member_view = call('b', series)
    require(member_view['mode'] == 'manual' and member_view['revision'] == 0 and not member_view['canChange']
            and all(member_view.get(field) is None for field in ('pattern', 'digits', 'next', 'example')),
            'Ordinary editor with both subtype rights sees only creation mode and revision')
    proposal = {'revision': 0, 'mode': 'automatic', 'pattern': 'bg/{nr}', 'digits': 1, 'first': 1}
    preview(proposal, 403, 'b')
    commit(proposal, 'F'*64, expected=403, actor='b')
    require(not state() and edition_count() == '0', 'Denied member configuration did not create any ledger state')

    legacy = call('a', assemblies, method='POST', body=service | {'number': 'BG/7'})
    require(legacy['item']['number'] == 'BG/7' and state() == '0|1|1', 'Manual legacy value remains reserved')
    original = preview(proposal)
    require(original['minimum'] == 8 and original['next'] == 8 and original['example'] == 'BG/8'
            and len(original['token']) == 64 and state() == '0|1|1' and edition_count() == '0',
            'Preview uses actual legacy maximum without reserving or advancing anything')
    call('a', assemblies, method='POST', body=service | {'number': 'SPECIAL/A'})
    require(state() == '0|2|1', 'Unrelated manual value changes only write fence')
    commit(proposal, original['token'], expected=409)
    require(edition_count() == '0' and state() == '0|2|1', 'Old preview conflicts even at unchanged numeric floor')
    current = preview(proposal)
    require(current['next'] == original['next'] and current['token'] != original['token'],
            'Fresh preview has same proposed number but exact changed fence proof')
    commit(proposal, '0'*64, expected=409)
    commit(proposal | {'pattern': 'ALT/{NR}'}, current['token'], expected=409)
    commit(proposal, current['token'], reason=' ', expected=400)
    configured = commit(proposal, current['token'])
    require(configured['revision'] == 1 and configured['pattern'] == 'BG/{NR}' and configured['mode'] == 'automatic'
            and configured['next'] == 8 and configured['example'] == 'BG/8' and state() == '1|3|8',
            'Only exact current creator preview commits versioned canonical settings')
    commit(proposal, current['token'], expected=409)
    allocated = call('a', assemblies, method='POST', body=service | {
        'number': None, 'requestId': str(uuid4()), 'numberSeriesRevision': 1})
    require(allocated['item']['number'] == 'BG/8' and state() == '1|4|9',
            'Actual Create adopts the newly configured exact successor')

    manual = {'revision': 1, 'mode': 'manual', 'pattern': 'ALT/{NR}', 'digits': 1, 'first': None}
    manual_view = commit(manual, preview(manual)['token'], reason='Manueller Nummernkreis')
    require(manual_view['next'] == 9 and state() == '2|5|9', 'Manual mode preserves old protected floor')
    call('a', assemblies, method='POST', body=service | {'number': 'ALT/15'})
    require(state() == '2|6|16', 'Exact manual high number advances future allocation floor')
    auto_again = {'revision': 2, 'mode': 'automatic', 'pattern': 'BG/{NR}', 'digits': 1, 'first': None}
    preview(auto_again | {'first': 15}, 409)
    result = commit(auto_again, preview(auto_again)['token'], reason='Automatik erneut')
    require(result['next'] == 16 and result['example'] == 'BG/16' and state() == '3|7|16' and edition_count() == '3',
            'Muster and mode change cannot reuse any lower sequence; all three settings editions retained')
    status = call('b', series)
    require(status['revision'] == 3 and status['mode'] == 'automatic' and not status['canChange']
            and status.get('next') is None,
            'Ordinary current subtype editor sees revised mode, not administrative state')
    reasons = sql(f"""SELECT reason FROM catalog.assembly_number_edition
        WHERE tenant_id='{tenant}' ORDER BY revision""").stdout.splitlines()
    require(reasons == ['Start', 'Manueller Nummernkreis', 'Automatik erneut'],
            'Original settings reasons remain append-only')
