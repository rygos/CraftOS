"""Read-only route preview with synthetic local stop labels on the migrated host."""

from uuid import UUID, uuid4

from staffing_fixture import Staffing


def verify_route_preview(base, accounts, sql, require):
    shop = Staffing(base, accounts, 'Plantafel · Routenprüfung')
    second = shop.post(shop.root + '/organization/companies', {
        'revision': shop.call('a', shop.root + '/organization')['revision'],
        'name': 'Zweiter Betrieb', 'seat': 'Kiel', 'legalForm': 'KG'})['selected']['id']
    company = shop.root + '/scheduling/companies/' + shop.company
    preview = company + '/routes/preview'
    day = '2031-04-17'
    calendar = company + '/appointments'
    shop.post(calendar, {'requestId': str(uuid4()), 'count': 1, 'everyWeeks': 1, 'plan': {
        'title': 'Unveränderter Kalendereintrag', 'day': day, 'at': '08:00', 'minutes': 60,
        'zone': 'Europe/Berlin', 'status': 'planned', 'private': False}})

    def state():
        tenant = UUID(shop.root[1:])
        counts = sql(f"""SELECT (SELECT count(*) FROM scheduling.appointment WHERE tenant_id='{tenant}'),
            (SELECT count(*) FROM scheduling.allocation WHERE tenant_id='{tenant}'),
            (SELECT count(*) FROM scheduling.resource_use WHERE tenant_id='{tenant}');""")
        return shop.call('a', calendar + '?from=' + day + '&days=1'), counts.stdout.strip()

    def stop(label, start, end, minutes=15):
        return {'stop': label, 'earliestStart': start, 'latestEnd': end, 'serviceMinutes': minutes}

    def check(body, status=200):
        return shop.post(preview, body, status, 'b')

    stops = [stop('A', '08:00', '08:30'), stop('B', '08:30', '09:45'), stop('C', '08:30', '09:45')]
    legs = [{'from': a, 'to': b, 'minutes': n} for (a, b), n in
            [('AB', 30), ('AC', 5), ('BA', 25), ('BC', 20), ('CA', 25), ('CB', 10)]]
    body = {'day': day, 'stops': stops, 'legs': legs}
    before = state()
    shop.allow('scheduling.personal.read')
    check(body, 403)
    shop.allow('scheduling.dispatch.read')
    shop.post(preview.replace(shop.company, second), body, 403, 'b')

    def visit(label, start, end, travel, wait=0):
        return {'stop': label, 'startUtc': f'{day}T{start}:00+00:00', 'endUtc': f'{day}T{end}:00+00:00',
                'travelMinutes': travel, 'waitMinutes': wait}

    first = visit('A', '06:00', '06:15', 0)
    require(check(body) == {'source': 'manual', 'plan': {'travelMinutes': 15, 'waitMinutes': 10, 'visits': [
        first, visit('C', '06:30', '06:45', 5, 10), visit('B', '06:55', '07:10', 10)]}},
        'Dispatch read on the selected company allows only a manual proposal with separate waiting time')
    tight = {'source': 'manual', 'plan': {'travelMinutes': 50, 'waitMinutes': 0, 'visits': [
        first, visit('B', '06:45', '07:00', 30), visit('C', '07:20', '07:35', 20)]}}
    require(check(body | {'stops': [stops[0], stops[1] | {'latestEnd': '09:00'}, stops[2]]}) == tight,
            'Tighter deadline requires the longer sequence ending B exactly at 09:00 Berlin time')
    for bad in (legs[:-1], legs + [legs[0]], legs[:-1] + [legs[0]], legs[:-1] + [legs[-1] | {'minutes': -1}],
                legs[:-1] + [{'from': 'C', 'to': 'B'}], legs[:-1] + [legs[-1] | {'minutes': None}],
                legs[:-1] + [legs[-1] | {'unreachable': True}]):
        check(body | {'legs': bad}, 400)
    check(body | {'stops': [stops[0], stops[0], stops[2]]}, 400)
    check(body | {'stops': [stops[0] | {'serviceMinutes': 0}, *stops[1:]]}, 400)
    closed = [{'from': 'A', 'to': to, 'unreachable': True} for to in ('B', 'C')]
    require(check(body | {'legs': [legs[0], closed[1], *legs[2:]]}) == tight and
            check(body | {'legs': closed + legs[2:]}) == {'source': 'manual', 'plan': None},
            'An explicitly unreachable leg rules out only paths using it, never returning a partial route')
    for change in ('2031-03-30', '2031-10-26'):
        check(body | {'day': change, 'stops': [stop('A', '02:15', '04:00'), *stops[1:]]}, 400)
    require(before[1] == '1|0|0' and before == state(),
            'Route previews and rejections leave the calendar, its revisions and resource bookings unchanged')
