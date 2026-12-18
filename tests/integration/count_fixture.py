from movement_fixture import Workshop, command, uid


class CountWorkshop(Workshop):
    review = ('inventory.counts.read', 'inventory.counts.approve', 'inventory.stock.post')

    def __init__(self, base, accounts, name='Inventur'):
        super().__init__(base, accounts, name)
        self.counts = self.main + '/counts'
        self.part, self.other_part = self.article('D-40', 'Rohrschelle 40 mm')
        self.book(self.part, command(0, self.first, 'in', 24))
        self.book(self.part, command(1, self.second, 'in', 5))
        self.barcode = '2090000000535'
        self.tag = self.label(self.part, self.barcode, 'INV:D-40')

    def label(self, account, barcode, qr, **marks):
        variant = self.balance(account)['article']['variantId']
        return self.post(self.catalog + '/variants/' + variant + '/labels', {
            'barcode': barcode, 'qr': qr} | marks)

    def scan(self, code=None, place=None, kind='barcode', actor='a'):
        scan = {'placeId': place or self.first, 'kind': kind, 'code': code or self.barcode}
        tag = self.post(self.counts + '/scan', scan, account=actor)
        return tag, scan

    def entry(self, amount, code=None, place=None, kind='barcode', actor='a', **extra):
        tag, scan = self.scan(code, place, kind, actor)
        return {key: tag[key] for key in ('accountId', 'labelId', 'sequence', 'tracking')} | {
            'scan': scan, 'requestId': uid(), 'quantity': str(amount), 'reason': 'Zählung am Regal'} | extra


def repeat(revision, sequence, amount):
    return {'requestId': uid(), 'revision': revision, 'sequence': sequence,
            'quantity': str(amount), 'reason': 'Unabhängig nachgezählt'}


def review(revision, decision='approve'):
    return {'requestId': uid(), 'revision': revision, 'decision': decision,
            'reason': 'Lagerbeleg abgeglichen'}
