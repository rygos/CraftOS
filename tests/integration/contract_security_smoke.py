"""Retention, substitution, certificate access and payment evidence are separate decisions."""
from json import dumps
from uuid import uuid4


def verify_securities(call, change, permit, require, sql, access, file, original, other, day, version):
    def balance(account='a'):
        return call(account, file)['balance']

    def amounts():
        current = balance()
        return [current[k] for k in ('net', 'retained', 'collected', 'payable', 'releasedUnpaid')]

    rights = [*access, 'projects.contracts.read', 'projects.securities.read']
    permit(*rights)
    hold = {'amount': '1500', 'from': day(-3), 'until': day(45), 'reference': 'Sicherungsabrede / 3'}
    change('b', 403, hold=hold)
    change(expected=400, hold=hold | {'until': day(-5)})
    change(expected=409, hold=hold | {'amount': '11500.01'})
    change(hold=hold)
    change(expected=409, hold=hold)
    retention = balance()['retentions'][0]
    require(amounts() == ['11500.00', '1500.00', '0.00', '10000.00', '0.00'] and
            retention['until'] == day(45) and balance('b') == balance(),
            'A documented retention reduces the payable amount without recording a payment')
    received = {'amount': '10000', 'on': day(0), 'reference': 'Zahlung Z-1'}
    change(expected=400, receipt=received | {'on': day(1)})
    change(expected=409, receipt=received | {'amount': '10000.01'})
    change(receipt=received)
    change(expected=409, receipt=received)
    change(expected=409, draft={'baseId': version['id'], 'title': 'Unzulässige Minderung',
           'reason': 'Falscher Betrag', 'delivery': day(30), 'lines': version['work']['lines'][:1]})
    require(amounts() == ['11500.00', '1500.00', '10000.00', '0.00', '0.00'],
            'A recorded receipt cannot exceed the available sum and a price change cannot drop below accrued amounts')

    guarantee = {'issuer': 'Musterkasse', 'certificate': 'B-415', 'custody': 'Safe 5',
                 'amount': '1500', 'from': day(-12), 'until': day(60), 'wording': 'Synthetische Urkunde\nHalle 16'}
    change('b', 403, guarantee=guarantee)
    for index, values in enumerate(({'until': day(-1)}, {'amount': '1499.99'}, {'from': day(1)},
                                    {'until': day(44)}, {})):
        change(guarantee=guarantee | {'certificate': 'B-' + str(411 + index)} | values)
    change(expected=409, guarantee=guarantee | {'certificate': 'b-415'})
    secure = balance()['guarantees']
    valid = secure[-1]
    path = file + '/deeds/' + valid['id']
    call('b', path, expected=403)
    call('a', path.replace(original, other), expected=404)
    call('a', file + '/deeds/' + str(uuid4()), expected=404)
    deed = call('a', path)
    require(deed['wording'] == guarantee['wording'] and deed['certificate'] == guarantee['certificate'] and
            len(deed['digest']) == 64 and not any(x in dumps(call('a', file)) for x in ('Safe 5', 'B-415', 'Musterkasse'))
            and amounts()[3] == '0.00', 'The guarantee alone releases nothing and its restricted deed is absent from lists')

    release = {'holdId': retention['id'], 'guaranteeId': valid['id'], 'reference': 'Freigabe 9'}
    payout = {'holdId': retention['id'], 'on': day(0), 'reference': 'Zahlung Z-2'}
    change(expected=403, release=release)
    change('b', 403, release=release)
    change(expected=409, payout=payout)
    permit(*rights, 'projects.securities.release')
    change('b', 403, release=release)
    permit(*rights, 'projects.securities.release', 'projects.securities.deeds')
    require(call('b', path) == deed, 'Only the restricted document role sees the certificate text and custody reference')
    for candidate in [None] + [item['id'] for item in secure[:-1]]:
        change('b', 409, release=release | {'guaranteeId': candidate})
    change('b', 404, release=release | {'guaranteeId': str(uuid4())})
    require(amounts()[1:] == ['1500.00', '10000.00', '0.00', '0.00'],
            'Early release, expired, undersized, future and too short guarantees keep the retention in place')
    change('b', release=release)
    change('b', 409, release=release)
    change('b', 403, payout=payout)
    change('b', 409, **{'return': {'guaranteeId': valid['id'], 'reference': 'Zu früh'}})
    permit(*rights, 'projects.securities.release', 'projects.securities.deeds', 'projects.securities.payout')
    change('b', 403, payout=payout)
    require(amounts() == ['11500.00', '0.00', '10000.00', '1500.00', '1500.00'] and
            balance()['guarantees'][-1]['holdId'] == retention['id'] and
            balance()['retentions'][0]['guaranteeId'] == valid['id'],
            'An independent substitution releases the exact amount, without silently treating it as paid')
    change(expected=409, receipt={'amount': '1500', 'on': day(0), 'reference': 'Doppelt'})
    change(expected=409, payout=payout | {'reference': 'Zahlung Z-1'})
    change(expected=400, payout=payout | {'on': day(-1)})
    change(payout=payout)
    change(expected=409, payout=payout)
    paid = balance()['retentions'][0]
    require(amounts() == ['11500.00', '0.00', '11500.00', '0.00', '0.00'] and
            paid['release']['actorId'] == call('b')['userId'] and paid['payout']['actorId'] == call('a')['userId'] and
            paid['payout']['reference'] == payout['reference'] and paid['paidOn'] == day(0),
            'Only a separate receipt for the released hold settles the balance once with attributable evidence')
    unused = {'guaranteeId': secure[0]['id'], 'reference': 'Rückgabe 17'}
    change('b', **{'return': unused})
    change('b', 409, **{'return': unused})
    permit(*rights)
    call('b', path, expected=403)
    require(balance()['guarantees'][0]['returned']['reference'] == unused['reference'] and
            sql('SELECT projects.order_contract_grants_ok(),(SELECT count(*) FROM projects.contract_entry),'
                '(SELECT count(*) FROM projects.order_deed)', role='craftos_host_runtime').stdout.strip() == 't|0|0',
            'Guarantee return is dated and unscoped database sessions see no agreement or deed')
