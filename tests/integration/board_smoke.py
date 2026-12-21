from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import uuid4

from schedule_fixture import Schedule


def verify_board(base, accounts, sql, require):
    shop = Schedule(base, accounts, 'Plantafel · Holstenweg')
    call, move, calendar = shop.call, shop.move, shop.calendar
    day = '2031-02-10'
    week = calendar + '?from=' + day + '&days=7'
    local = ('scheduling.dispatch.read', 'scheduling.dispatch.edit')
    central = local + ('scheduling.dispatch.central',)
    first, = shop.book(shop.plan('Mischer einstellen', day, '08:15', employeeId=shop.second['id']))
    other, = shop.book(shop.plan('Kabel legen', day, '09:00', employeeId=shop.third['id'], branchId=shop.other))
    cross, = shop.book(shop.plan('Verteilung warten', day, '12:00', employeeId=shop.second['id'], branchId=shop.other))
    shop.book(shop.plan('Fremde Baustelle', day, '13:00', employeeId=shop.third['id']))
    path = calendar + '/' + first['id']
    call(None, path, expected=401)
    call('b', path, expected=403)
    call('a', path.replace(shop.company, str(uuid4())), expected=403)
    require(not call('b', shop.root + '/workspace')['board'], 'Planning board needs dispatch access')
    shop.allow('scheduling.dispatch.read')
    require(call('b', shop.root + '/workspace')['board'], 'Site dispatcher can open the shared planning board')
    move(first, day, '11:00', expected=403, account='b')
    shop.allow(*local)
    limited = call('b', week)
    require([e['id'] for e in limited['entries']] == [first['id']] and len(limited['people']) == 2 and
            len(limited['branches']) == 1 and not any(s in dumps(limited) for s in (
                'Kiel', shop.other, shop.third['id'], 'Fremde Baustelle', 'Verteilung warten')),
            'A local branch sees no foreign destination, home site, people or booking count')
    for hidden in [other, cross]:
        call('b', calendar + '/' + hidden['id'], expected=404)
        move(hidden, day, '14:00', account='b', expected=404)
        shop.revise(hidden, 404, 'b', at='14:00')
    move(first, day, '10:00', account='b', expected=400, branchId=shop.other)
    move(first, day, '11:00', account='b', expected=403, employeeId=shop.third['id'])
    shop.book(shop.plan('Fremdziel', day, '14:00', employeeId=shop.second['id'], branchId=shop.other),
              account='b', expected=400)
    shop.allow(*central)
    view = call('b', week)
    require(len(view['branches']) == 2 and len(view['entries']) == 4 and len(view['people']) == 3,
            'Central dispatch sees both sites of this authorized company')
    move(first, day, '12:10', account='b', expected=409)
    move(first, '2031-03-30', '02:30', account='b', expected=400)
    moved = move(first, '2031-02-11', '10:15', account='b', branchId=shop.other)
    move(first, '2031-02-12', '14:00', account='b', expected=409)
    current = call('b', path)
    require(current == moved and current['revision'] == 2 and current['plan']['branchId'] == shop.other and
            current['employeeId'] == shop.second['id'] and current['plan']['at'] == '10:15',
            'Conflicting move returns no replacement and lookup yields the current assignment')
    for query in ('2031-02-11&days=1', day + '&days=7', '2031-02-01&days=28'):
        require(moved in call('b', calendar + '?from=' + query)['entries'], 'Board move is durable for ' + query)
    shop.allow(*local)
    call('b', path, expected=404)
    move(moved, day, '18:00', account='b', expected=404, branchId=shop.branch)
    require(moved['id'] not in dumps(call('b', week)), 'Removing central access hides the new destination immediately')
    race, = shop.book(shop.plan('Montageeinsatz', day, '16:00', employeeId=shop.second['id']))
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda at: move(race, day, at, expected=None), ['17:00', '18:00']))
    require(sorted(results) == [200, 409] and call('a', calendar + '/' + race['id'])['revision'] == 2,
            'Only one concurrent board revision succeeds')
    shop.book(shop.plan('Aufmaß am Speicher', shop.today, '08:30', employeeId=shop.lead['id']))
