from datetime import datetime
from unittest import TestCase
from unittest.mock import Mock, patch

from tools.test_lab import LabError, Staffing, seed_period


class LabPeriodTests(TestCase):
    def fixture(self, month, members=('peer', 'owner'), *, queued=False):
        with patch.object(Staffing, '__init__', return_value=None):
            lab = Staffing()
        lab.root, lab.company, lab.staff = '/lab', 'werk', '/staff'
        lab.branch, lab.team, lab.member = 'HH', 'crew', 'peer'
        lab.allow = Mock()
        lab.call = Mock(side_effect=[
            {'workplace': {'accounts': [{'membershipId': value} for value in members]}},
            {}, {}, {'id': 'sheet'}, {'month': month, 'preview': 'ready', 'items': [], 'blocked': None},
            {'items': [{'id': 'old'}] if queued else [], 'canDecide': True},
        ])
        return lab

    def test_last_closed_berlin_month_and_offset_on_recorded_day(self):
        for now, month, offset in [
                ('2026-12-31T22:59:59+00:00', '2026-11', '+01:00'),
                ('2026-12-31T23:00:00+00:00', '2026-12', '+01:00'),
                ('2027-03-31T22:00:00+00:00', '2027-03', '+01:00'),
                ('2027-10-31T23:00:00+00:00', '2027-10', '+02:00'),
                ('2028-02-29T23:00:00+00:00', '2028-02', '+01:00')]:
            with self.subTest(now=now):
                lab = self.fixture(month)
                self.assertEqual(seed_period(lab, datetime.fromisoformat(now)), month)
                lab.allow.assert_called_once_with('timetracking.self.read', 'timetracking.periods.read',
                                                  'timetracking.periods.decide')
                _, applicant, reviewer, record, own, queue = lab.call.call_args_list
                for action, member in ((applicant, 'owner'), (reviewer, 'peer')):
                    details = action.kwargs['body']['details']
                    self.assertEqual((details['branchId'], details['membershipId']), ('HH', member))
                    self.assertTrue(details['active'] and details['changeAccount'])
                scope = '/lab/time-tracking/companies/werk'
                self.assertEqual(record.args, ('a', scope + '/me/timesheets'))
                body = record.kwargs['body']
                self.assertEqual(body['intervals'], [
                    {'kind': kind, 'start': f'{month}-15T{start}:00{offset}', 'end': f'{month}-15T{end}:00{offset}'}
                    for kind, start, end in [('Work', '08:00', '10:00'), ('Break', '10:00', '10:15'),
                                              ('Travel', '10:20', '10:50')]])
                self.assertEqual(own.args, ('a', scope + '/me/periods/' + month))
                self.assertEqual(queue.args, ('b', scope + '/periods'))

    def test_unexpected_members_stop_before_writing(self):
        for members in [('peer',), ('owner', 'other'), ('peer', 'peer'), ('peer', None), ('peer', 'owner', 'x')]:
            with self.subTest(members=members):
                lab = self.fixture('2026-12', members)
                with self.assertRaises(LabError):
                    seed_period(lab, datetime.fromisoformat('2027-01-01T00:00:00+00:00'))
                lab.call.assert_called_once_with('a', '/staff')
                lab.allow.assert_not_called()

    def test_wrong_month_or_existing_submission_prevents_readiness(self):
        for lab in [self.fixture('2027-01'), self.fixture('2026-12', queued=True)]:
            with self.assertRaises(LabError):
                seed_period(lab, datetime.fromisoformat('2027-01-01T00:00:00+00:00'))
