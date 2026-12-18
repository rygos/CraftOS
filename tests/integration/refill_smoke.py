from concurrent.futures import ThreadPoolExecutor

from movement_fixture import Workshop, command, destination, uid


def proposal(shop, target, warehouse=None, actor='a'):
    rows = shop.call(actor, warehouse or shop.van)['items']
    return next(row['refill'] for row in rows if row['stock']['id'] == target)


def move(shop, source, target, amount, **more):
    sender, receiver = shop.balance(source), shop.balance(target)
    revisions = {'source': sender['limits']['revision'], 'target': receiver['limits']['revision']}
    end = destination(target, shop.mobile, receiver['sequence']) | {'refill': revisions}
    return command(sender['sequence'], shop.first, 'move', amount, target=end, unit=sender['unit'], **more)


def policy(shop, account, **changes):
    old = shop.balance(account)['limits']
    data = {k: old[k] for k in ('revision', 'minimum', 'reorder', 'target', 'enabled')}
    shop.post(shop.card(account) + '/policies', data | {'reason': 'Tourenplanung'} | changes)


def verify_refills(base, accounts, require):
    shop = Workshop(base, accounts, 'Nachfüllung')
    book, balance, post = shop.book, shop.balance, shop.post
    source, target = shop.article('S-31', 'Stockschraube')
    book(source, command(0, shop.first, 'in', 11))
    book(target, command(0, shop.mobile, 'in', 15))
    require(proposal(shop, target) is None and proposal(shop, source, shop.main) is None,
            'No refill at target level or for an ordinary main warehouse')
    book(target, command(1, shop.mobile, 'out', 7))
    before = balance(source), balance(target)
    advice = proposal(shop, target)
    require(advice == proposal(shop, target) and advice['missing'] == '7' and advice['status'] == 'ready'
            and advice['source'] == {'accountId': source, 'warehouse': 'WERK', 'name': 'Werkstatt', 'sequence': 1,
                                     'revision': 1, 'supply': '9', 'quantity': '7'}
            and before == (balance(source), balance(target)),
            'A vehicle above reorder but below target automatically proposes seven without booking either side')
    shop.call('b', shop.van, expected=404)
    grant = {'membershipId': shop.member, 'revision': 0, 'access': 'read', 'reason': 'Materialliste'}
    post(shop.van + '/access', grant)
    read = proposal(shop, target, actor='b')
    full = move(shop, source, target, 7)
    book(source, full, 403, 'b')
    require(read['status'] == 'restricted' and read['source'] is None, 'Read-only vehicle has no booking proposal')
    post(shop.van + '/access', grant | {'access': 'book', 'revision': 1})
    require(proposal(shop, target, actor='b') == advice, 'Both booking grants reveal the usable source')
    post(shop.main + '/access', grant | {'revision': 1})
    no_source = proposal(shop, target, actor='b')
    book(source, full, 403, 'b')
    post(shop.main + '/access', grant | {'revision': 2, 'access': 'none'})
    book(source, full, 404, 'b')
    current = shop.call('b', shop.van)
    require(no_source == {'missing': '7', 'status': 'unavailable', 'source': None}
            and proposal(shop, target, actor='b') == no_source and source not in str(current)
            and 'WERK' not in str(current) and before == (balance(source), balance(target)),
            'Missing or read-only sources cannot disclose another account or debit stock')
    post(shop.main + '/access', grant | {'revision': 3, 'access': 'book'})
    shop.allow(1)
    book(source, full, 403, 'b')
    require(proposal(shop, target, actor='b')['status'] == 'restricted',
            'A warehouse grant never replaces general posting permission')
    book(source, full | {'quantity': '8'}, 409)
    book(source, full | {'target': full['target'] | {'refill': {'source': 0, 'target': 1}}}, 400)
    policy(shop, target, target='16')
    book(source, full, 409)
    revision = move(shop, source, target, 8)
    policy(shop, source, minimum='3')
    book(source, revision, 409)
    revision = move(shop, source, target, 8)
    reserve = shop.card(source) + '/reservations'
    hold = post(reserve, {'order': shop.order, 'placeId': shop.first, 'quantity': '3',
                          'reason': 'Für die Montage', 'requestId': uid()})
    book(source, revision, 409)
    current = proposal(shop, target)
    require(current['status'] == 'partial' and current['missing'] == '8' and current['source']['quantity'] == '5'
            and current['source']['supply'] == '5', 'The source minimum and active reservations limit the partial refill')
    partial = move(shop, source, target, 5)
    with ThreadPoolExecutor(2) as pool:
        copies = list(pool.map(lambda _: book(source, partial), range(2)))
    journal = shop.call('a', shop.card(target) + '/journal')['items']
    row = next(item for item in journal if item['accountId'] == target and item['entry']['action'] == 'move-in')
    require(copies[0] == copies[1] and balance(source)['available'] == '3' and balance(target)['onHand'] == '13'
            and proposal(shop, target)['source'] is None and row['entry']['action'] == 'move-in'
            and row['related']['warehouse'] == 'WERK' and row['origins'][0]['quantity'] == '5',
            'Duplicate confirmations produce one linked transfer with both balances and origin intact')
    post(reserve + '/' + hold['id'] + '/release', {'revision': 1, 'requestId': uid(), 'quantity': '3',
                                                    'order': shop.order, 'reason': 'Umgeplant'})
    require(proposal(shop, target)['source']['quantity'] == '3', 'Releasing a hold makes the remaining quantity available')
    second = move(shop, source, target, 3)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: book(source, second | {'requestId': uid()}, None), range(2)))
    require(sorted(results) == [200, 409] and balance(target)['available'] == '16' and proposal(shop, target) is None,
            'Two independent submissions cannot exceed the target and the completed suggestion disappears')
    post(shop.card(target) + '/reservations', {'order': shop.other, 'placeId': shop.mobile,
        'quantity': '2', 'reason': 'Vor Ort gebraucht', 'requestId': uid()})
    require(proposal(shop, target)['missing'] == '2', 'A vehicle reservation reduces its available quantity')
    policy(shop, target, enabled=False)
    require(proposal(shop, target) is None, 'A paused target policy produces no suggestion')
    check_labels(shop, require)
    check_site(shop, require)


def check_labels(shop, require):
    source, target = shop.article('S-32', 'Messgerät', serial=True, batch=True)
    policy(shop, source, minimum='0')
    policy(shop, target, minimum='0', reorder='0', target='1')
    shop.book(source, command(0, shop.first, 'in', 1, serial='Z-12', batch='A-2'))
    planned = move(shop, source, target, 1, serial='Z-12', batch='A-2')
    shop.book(source, planned | {'serial': 'Z-13'}, 409)
    shop.book(source, planned | {'batch': 'B-3'}, 409)
    shop.book(source, planned | {'quantity': '0.5'}, 400)
    safety = shop.card(source) + '/safety'
    shop.post(safety, {'number': 'TEST-55', 'name': 'Prüfartikel', 'revision': 0, 'reason': 'Prüfung',
                       'reference': 'Testblatt 55', 'information': 'Synthetischer Freigabetest'})
    shop.book(source, planned, 409)
    shop.post(safety + '/decisions', {'revision': 1, 'approve': True, 'reason': 'Testfreigabe'})
    require(proposal(shop, target)['status'] == 'safety', 'An approved article still needs a permitted target bin')
    permit = shop.van + '/places/' + shop.mobile + '/permits'
    allow = {'allowed': True, 'reason': 'Testplatz', 'revision': 0}
    shop.post(permit, allow)
    require(proposal(shop, target)['source']['quantity'] == '1', 'A permitted bin makes the serialized unit eligible')
    shop.post(permit, allow | {'revision': 1, 'allowed': False})
    shop.book(source, planned, 409)
    shop.post(permit, allow | {'revision': 2})
    shop.book(source, planned)
    journal = shop.call('a', shop.card(target) + '/journal')['items']
    line = next(row['entry'] for row in journal if row['accountId'] == target and row['entry']['action'] == 'move-in')
    require(line['serial'] == 'Z-12' and line['batch'] == 'A-2' and line['address']['permitRevision'] == 3,
            'Recheck permissions on confirmation and transfer the original serial with its batch')


def check_site(shop, require):
    source, van = shop.article('S-33', 'Dichtband', 'M', secondary='STK')
    shop.book(source, command(0, shop.first, 'in', 22))
    require(proposal(shop, van)['source'] is None, 'A different unit does not supply the vehicle')
    network = shop.main.rsplit('/', 1)[0]
    branch = shop.call('a', shop.main)['warehouse']['branch']['id']
    description = {'branchId': branch, 'firstPlace': {'location': 'A', 'locationName': 'Material',
                                                       'code': '01', 'name': 'Bereitstellung'}}
    article = shop.balance(source)['article']
    account = {'productId': article['productId'], 'variantId': article['variantId'], 'unit': 'M',
               'levels': {'revision': 0, 'minimum': '0', 'reorder': '1', 'target': '25', 'enabled': True,
                          'reason': 'Ausbau'}}
    def add(code, name, kind, assignment=None):
        path = network + '/' + shop.post(network, description | {'code': code, 'name': name, 'kind': kind,
                                                                 'assignment': assignment})['id']
        place = shop.call('a', path)['places'][0]['id']
        item = shop.post(shop.levels, account | {'requestId': uid(), 'warehouse': code})['id']
        return path, place, item
    site, gate, target = add('KAI', 'Speicher', 'site', 'PR-207')
    outside, shelf, goods = add('DEPOT', 'Nachschub', 'outside')
    shop.book(goods, command(0, shelf, 'in', 30))
    result = proposal(shop, target, site)
    require(result['source']['warehouse'] == 'DEPOT' and result['source']['quantity'] == '25',
            'The most complete stock source supplies a site with matching variant and unit')
    transfer = move(shop, goods, target, 25)
    shop.book(goods, transfer | {'placeId': shelf, 'target': transfer['target'] | {'placeId': gate}})
    require(proposal(shop, target, site) is None and shop.balance(target)['onHand'] == '25',
            'A site refill posts to the selected destination only after confirmation')
