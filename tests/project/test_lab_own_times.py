from datetime import date
from unittest import TestCase
from unittest.mock import Mock, patch

from tools.test_lab import LabError, ResourceLab, seed_own_times


class LabOwnTimesTests(TestCase):
    def lab(self, members):
        with patch.object(ResourceLab, '__init__', return_value=None):
            lab = ResourceLab()
        lab.root, lab.company, lab.staff = '/north', 'workshop', '/staff'
        lab.member, lab.branch, lab.team = 'crew-account', 'HH', 'Montage Nord'
        accounts = [{'membershipId': member} for member in members]
        lab.call = Mock(return_value={'workplace': {'accounts': accounts}})
        return lab

    def test_owner_outside_crew_and_fixed_example_across_midnight(self):
        for day, members in [(date(2027, 3, 27), ['crew-account', 'owner']),
                             (date(2027, 3, 28), ['owner', 'crew-account'])]:
            with self.subTest(day=day):
                lab = self.lab(members)
                lab.today = day
                seed_own_times(lab)
                lookup, person, sheet = lab.call.call_args_list
                self.assertEqual(lookup.args, ('a', '/staff'))
                self.assertEqual(person.args, ('a', '/staff'))
                self.assertEqual(person.kwargs['body'], {'number': 'NH-217', 'details': {
                    'name': 'Alex Beispiel', 'job': 'Montage', 'active': True, 'branchId': None,
                    'teamId': None, 'membershipId': 'owner', 'changeAccount': True}})
                self.assertEqual(sheet.args, ('a', '/north/time-tracking/companies/workshop/me/timesheets'))
                self.assertEqual(sheet.kwargs['expected'], 201)
                body = sheet.kwargs['body']
                self.assertEqual(set(body), {'requestId', 'start', 'end', 'intervals'})
                self.assertEqual(body['start'], '2026-01-15T07:30:00+01:00')
                self.assertEqual(body['end'], '2026-01-15T12:00:00+01:00')
                self.assertEqual([i['kind'] for i in body['intervals']], ['Travel', 'Work', 'Break', 'Work'])

    def test_unexpected_account_set_stops_before_writing(self):
        for members in (['crew-account'], ['owner', 'other'], ['crew-account', 'owner', 'other']):
            with self.subTest(members=members):
                lab = self.lab(members)
                with self.assertRaises(LabError):
                    seed_own_times(lab)
                lab.call.assert_called_once_with('a', '/staff')
