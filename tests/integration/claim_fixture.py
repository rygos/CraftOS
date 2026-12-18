from goods_fixture import GoodsWorkshop
from movement_fixture import uid


def complaint(amount, reason='Zinkschicht beschädigt'):
    return {'requestId': uid(), 'quantity': str(amount), 'reason': reason}


def change(action, revision=0, **extra):
    return {'requestId': uid(), 'revision': revision, 'action': action, 'reason': 'Mit Rückschein abgeglichen'} | extra


class ClaimWorkshop(GoodsWorkshop):
    view = (*GoodsWorkshop.read, 'purchasing.claims.read')
    write = (*view, 'purchasing.claims.edit', 'purchasing.claims.return')

    def receive(self, quantity, line, site=False):
        target = self.project_path if site else self.stock_path
        body = self.receipt(self.gate if site else self.first, quantity, line, 'LS-540')
        file = self.post(target + '/receipts', body)
        receipt = next(v for v in file['receipts'] if v['slipLine'] == line)
        return target + '/receipts/' + receipt['id']

    def decide(self, receipt, decision, revision=0):
        self.post(receipt + '/checks', {'revision': revision, 'decision': decision, 'reason': 'Ware geprüft'})

    def accept(self, receipt, revision=1, **labels):
        self.decide(receipt, 'accepted', revision - 1)
        self.post(receipt + '/postings', {'revision': revision} | labels)

    def grant(self, revision, level='book'):
        self.post(self.main + '/access', {'revision': revision, 'access': level,
                                         'membershipId': self.member, 'reason': 'Reklamation prüfen'})
