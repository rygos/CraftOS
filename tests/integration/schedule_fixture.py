from datetime import datetime
from uuid import uuid4
from zoneinfo import ZoneInfo

from staffing_fixture import Staffing


class Schedule(Staffing):
    def __init__(self, base, accounts, name='Kalender · Elbbogen'):
        super().__init__(base, accounts, name)
        self.crew()
        self.planning = self.root + '/scheduling'
        self.workshop = self.planning + '/companies/' + self.company
        self.calendar = self.workshop + '/appointments'
        self.today = datetime.now(ZoneInfo('Europe/Berlin')).date()

    def plan(self, title, day, at='09:00', **fields):
        return {'title': title, 'day': str(day), 'at': at, 'minutes': 60, 'zone': 'Europe/Berlin',
                'status': 'planned', 'branchId': self.branch, 'private': False} | fields

    def book(self, plan, count=1, weeks=1, *, account='a', expected=200, request_id=None):
        data = {'requestId': request_id or str(uuid4()), 'plan': plan, 'count': count, 'everyWeeks': weeks}
        return self.post(self.calendar, data, expected, account)

    def revise(self, row, expected=200, account='a', **changes):
        return self.post(self.calendar + '/' + row['id'],
                         {'revision': row['revision'], 'plan': row['plan'] | changes}, expected, account)

    def contact(self):
        data = {'name': 'Elbbogen Wohnen', 'number': 'EW-15', 'kind': 'business', 'contacts': [
            {'name': 'Frau Altmann', 'email': 'altmann@example.test'},
            {'name': 'Herr Berg', 'phone': '040 442211'},
            {'name': 'Büro', 'email': 'service@unavailable.test'}]}
        customer = self.post(self.root + '/crm/customers',
                             {'customer': data, 'requestId': str(uuid4())}, 201)
        return {c['name']: {'customerId': customer['customer']['id'], 'contactId': c['id'],
                            'revision': c['revision'], 'enabled': True} for c in customer['contacts']}

    def move(self, row, day, at, *, account='a', expected=200, **details):
        request = {'revision': row['revision'], 'day': str(day), 'at': at,
                   'employeeId': row['employeeId'], 'branchId': row['plan']['branchId']} | details
        return self.post(self.calendar + '/' + row['id'] + '/move', request, expected, account)
