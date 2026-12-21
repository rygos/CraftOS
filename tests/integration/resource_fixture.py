from datetime import datetime, timedelta, timezone
from uuid import uuid4

from schedule_fixture import Schedule


class ResourceLab(Schedule):
    def __init__(self, base, accounts, name='Ressourcen · Hafenbau'):
        super().__init__(base, accounts, name)
        self.pool = self.workshop + '/resources'

    def partner(self):
        company = self.post(self.root + '/organization/companies', {
            'revision': self.call('a', self.root + '/organization')['revision'],
            'name': 'Elbe Fuhrpark', 'seat': 'Lüneburg', 'legalForm': 'KG'})['selected']['id']
        self.partner_id = company
        self.fleet = self.planning + '/companies/' + company + '/resources'
        self.driver = self.post(self.root + '/personnel/companies/' + company + '/employees', {
            'number': 'EF-01', 'details': {'name': 'Kira Heller', 'job': 'Fahrdienst', 'active': True}})

    def resource(self, name, kind, count=1, *, shared=False, path=None, expected=200, account='a'):
        return self.post(path or self.pool, {
            'name': name, 'kind': kind, 'capacity': count, 'sharedWith': [self.company] if shared else []
        }, expected, account)

    def stock(self):
        self.tool = self.resource('Bohrhammer', 'tool', 3)
        self.other_item = self.resource('Montageplatz', 'other', 2)
        self.van = self.resource('Transporter HH 31', 'vehicle')
        self.picks = [self.need(self.van), self.need(self.tool, 2), self.need(self.other_item)]

    @staticmethod
    def need(row, count=1):
        return {'resourceId': row['id'], 'quantity': count}

    @staticmethod
    def window(day, at, minutes=60):
        return {'day': str(day), 'at': at, 'minutes': minutes}

    def work(self, person=None, items=None, *, crew=False, weather=False, partner=False, job=None):
        return {'employeeId': (person or self.lead)['id'], 'branchId': None if partner else self.branch,
                'requirements': {'teamId': self.team if crew else None, 'items': items or [], 'requiredJob': job,
                                 'weather': {'dry': True, 'maxWind': 25, 'minTemperature': 5} if weather else None}}

    def report(self, window, rain=False, age=0, **changes):
        issued = datetime.now(timezone.utc) - timedelta(minutes=age)
        return self.post(self.pool + '/weather', {'window': window, 'branchId': self.branch,
                         'issuedUtc': issued.isoformat().replace('+00:00', 'Z'), 'rain': rain, 'wind': 20, 'temperature': 10} | changes)

    def preview(self, work, first, count=1, interval=60, expected=200, account='a'):
        return self.post(self.pool + '/preview', {'work': work, 'first': first, 'count': count,
                                                  'intervalMinutes': interval}, expected, account)

    def reserve(self, work, window, *, title='Montageeinsatz', key=None, path=None, expected=200, account='a'):
        return self.post((path or self.pool) + '/book', {'work': work, 'window': window, 'title': title,
                         'requestId': key or str(uuid4())}, expected, account)

    def capacity(self, day, at, minutes=60, path=None, account='a'):
        return self.call(account, (path or self.pool) + f'?day={day}&at={at}&minutes={minutes}')
