from uuid import uuid4

from tenancy_smoke import client


class Staffing:
    def __init__(self, base, accounts, name='Einsatzplanung · Nordhafen', *, company_name='Nordhafen Gebäudetechnik'):
        self.call = client(base, accounts)
        self.root = '/' + self.post('', {'name': name, 'requestId': str(uuid4())}, 201)['id']
        self.peer = self.call('b')['userId']
        self.call('a', self.root + '/members/' + self.peer + '?revision=1', method='PUT')
        self.permissions = self.root + '/permissions'
        self.member = self.call('a', self.permissions)['members'][0]['membershipId']
        companies = self.root + '/organization/companies'
        self.company = self.post(companies, {'revision': 2, 'name': company_name,
                                            'legalForm': 'GmbH', 'seat': 'Hamburg'})['selected']['id']
        self.organization = companies + '/' + self.company
        self.call('a', self.organization + '/members/' + self.peer, method='PUT', body={'revision': 3})
        self.branch = self.post(self.organization + '/branches', {
            'revision': 4, 'code': 'HH', 'name': 'Hamburg'})['selected']['branches'][0]['id']
        self.other = self.post(self.organization + '/branches', {
            'revision': 5, 'code': 'KI', 'name': 'Kiel'})['selected']['branches'][1]['id']
        department = self.post(self.organization + '/departments', {
            'revision': 6, 'name': 'Kundendienst', 'branchId': self.branch})['selected']['departments'][0]['id']
        self.team = self.post(self.organization + '/teams', {
            'revision': 7, 'name': 'Montage Nord', 'departmentId': department})['selected']['teams'][0]['id']
        self.staff = self.root + '/personnel/companies/' + self.company + '/employees'

    def post(self, path, body, expected=200, account='a'):
        return self.call(account, path, method='POST', body=body, expected=expected)

    def allow(self, *rights):
        revision = self.call('a', self.permissions)['revision']
        self.call('a', self.permissions + '/members/' + self.peer, method='PUT', body={
            'membershipId': self.member, 'revision': revision, 'roleIds': [], 'allow': list(rights), 'deny': []})

    def add(self, number, name, job, **fields):
        details = {'name': name, 'job': job, 'active': True, 'branchId': self.branch, 'teamId': self.team} | fields
        return self.post(self.staff, {'number': number, 'details': details})

    def crew(self):
        self.lead = self.add('NH-012', 'Mira Thiel', 'Elektromeisterin', membershipId=self.member, changeAccount=True)
        self.second = self.add('NH-024', 'Joris Brandt', 'Anlagenmechaniker')
        self.third = self.add('NH-031', 'Alva Hansen', 'Kundendienst', branchId=self.other, teamId=None)
